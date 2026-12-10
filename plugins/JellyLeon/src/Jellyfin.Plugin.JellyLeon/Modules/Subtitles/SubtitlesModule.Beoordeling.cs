using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Eén cuewijziging uit <c>PATCH …/cues</c> (F3.5.2 route 7); null-velden blijven ongewijzigd.</summary>
internal sealed record CueWijziging(int Index, string? Tekst, int? StartMs, int? EindMs);

/// <summary>
/// Een nieuwe revisie vóór het schrijven: inhoud, kwaliteit en de status die ze krijgt, zodat de aanroeper eerst kan depubliceren (BL3).
/// <see cref="Teksten"/> zijn de cues met een andere zichtbare tekst (bron voor woordenlijstvoorstellen).
/// </summary>
internal sealed record RevisieVoorstel(byte[] Inhoud, string Soort, int Aantal, IReadOnlyCollection<int> Geheugen, IReadOnlyList<SrtCue>? Bron, Kwaliteit Kwaliteit,
    string Status, string Reden, IReadOnlyList<(int Cue, string Oud, string Nieuw)> Teksten);

/// <summary>
/// Beoordeling, correctie, vertaalgeheugen, woordenlijst, events en connector-items van de machinevertaling (S-P5-105 tot en met
/// S-P5-107). Revisies zijn onveranderlijk: elke correctie of elk herstel is een nieuwe revisie met een nieuwe kwaliteitscontrole.
/// Publiceren gaat via de hoofdkopie en <see cref="PublicatieDienst"/> (B03-047), nooit in een mediamap.
/// </summary>
internal sealed partial class SubtitlesModule
{
    /// <summary>De pseudoniem waarmee een verwijderde gebruiker in revisies en audit achterblijft.</summary>
    public const string VerwijderdeGebruiker = "verwijderde_gebruiker";

    /// <summary>De events die de module meldt (F3.5.5); de overige staan nog als gepland in ADR-0051.</summary>
    internal static readonly string[] VertaalEvents =
    [
        "media.subtitle.translated", "media.subtitle.review_requested", "media.subtitle.rejected", "media.subtitle.corrected",
        "media.subtitle.depublished", "media.subtitle_engine.changed",
    ];

    private static readonly string[] _bereiken = ["series", "library", "server"];

    [GeneratedRegex(@"(\d{1,2}):(\d{2}):(\d{2})[,.](\d{1,3})\s*-->\s*(\d{1,2}):(\d{2}):(\d{2})[,.](\d{1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex TijdRegel();

    [GeneratedRegex(@"\d{1,2}:\d{2}:\d{2}[,.]\d{1,3}\s*-->", RegexOptions.CultureInvariant)]
    private static partial Regex TijdInTekst();

    /// <summary>
    /// De vertalingen met een filter op beoordeling en item, nieuwste eerst. Met <paramref name="zichtbaar"/> (een ondertitelbeheerder zonder
    /// beheerrecht) alleen vertalingen van items die die gebruiker mag zien.
    /// </summary>
    public (IReadOnlyList<Vertaling> Items, int? Volgende) VertalingLijst(string? status, Guid? item, Func<Vertaling, bool>? zichtbaar, int start, int limiet)
    {
        // shortcut: met een zichtbaarheidsfilter worden alle treffers gelezen en in het geheugen gepagineerd; upgraden als een bibliotheek
        // duizenden vertalingen krijgt (dan een itemfilter per gebruiker in SQL).
        var alle = Db.Met(v => JlDatabase.Rijen(v,
            $"SELECT {VertalingKolommen} FROM vertaling WHERE ($s IS NULL OR status = $s) AND ($it IS NULL OR item = $it) ORDER BY gewijzigd DESC, id LIMIT $l OFFSET $o",
            ("$s", status), ("$it", item?.ToString("N")), ("$l", zichtbaar is null ? limiet + 1 : -1), ("$o", zichtbaar is null ? start : 0))).Select(Vertaling.Uit);
        var rijen = (zichtbaar is null ? alle : alle.Where(zichtbaar).Skip(start)).Take(limiet + 1).ToList();
        return (rijen.Take(limiet).ToList(), rijen.Count > limiet ? start + limiet : null);
    }

    /// <summary>De revisies van een vertaling (nieuwste eerst), met soort en score; de auteur alleen voor een ondertitelbeheerder (B03 route 5).</summary>
    public JsonArray Revisies(string id, bool metAuteur = true) => new([.. Db.Met(v => JlDatabase.Rijen(v,
        "SELECT revisie, soort, auteur, sha256, score, gemaakt FROM vertaling_revisie WHERE id = $i ORDER BY revisie DESC", ("$i", id)))
        .Select(r =>
        {
            var json = new JsonObject
            {
                ["revision"] = (long)r[0]!,
                ["kind"] = (string)r[1]! switch { "machine" => "machine", "herstel" => "herstel", _ => "correctie" },
                ["sha256"] = (string)r[3]!,
                ["quality_score"] = r[4] as double?,
                ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds((long)r[5]!)),
            };
            if (metAuteur)
            {
                json["author"] = r[2] is string a ? (a == VerwijderdeGebruiker ? "verwijderde gebruiker" : "user:" + a) : null;
            }

            return (JsonNode)json;
        })]);

    /// <summary>De bytes van één revisie, alleen als de sha256 klopt met wat bewaard is.</summary>
    public byte[]? RevisieInhoud(string id, int revisie)
    {
        var sha = Db.Met(v => JlDatabase.Scalar(v, "SELECT sha256 FROM vertaling_revisie WHERE id = $i AND revisie = $r", ("$i", id), ("$r", revisie)) as string);
        return sha is null ? null : VertaalInhoud(VertalingVan(id)! with { Revisie = revisie, Sha256 = sha });
    }

    /// <summary>De cue-indexen van een revisie die uit het vertaalgeheugen komen (route 6 <c>from_memory</c>).</summary>
    public IReadOnlySet<int> GeheugenCues(string id, int revisie) =>
        Db.Met(v => JlDatabase.Scalar(v, "SELECT geheugen FROM vertaling_revisie WHERE id = $i AND revisie = $r", ("$i", id), ("$r", revisie))) is string json
            ? JsonNode.Parse(json)!.AsArray().Select(n => n!.GetValue<int>()).ToHashSet()
            : new HashSet<int>();

    /// <summary>De broncues (alleen gelezen); null als het bronbestand weg of onleesbaar is.</summary>
    public IReadOnlyList<SrtCue>? BronCues(Vertaling vertaling)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        try
        {
            var info = new FileInfo(vertaling.Ondertitel);
            return !info.Exists || info.Length > MaxBron || info.LinkTarget is not null ? null
                : VertaalPijplijn.Lees(new UTF8Encoding(false, false).GetString(File.ReadAllBytes(vertaling.Ondertitel)));
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Een correctie (F3.5.2 route 7) als voorstel: de wijzigingen op de huidige revisie met nieuwe kwaliteitscontrole, nog niet geschreven
    /// (de aanroeper depubliceert eerst als de uitkomst <c>afgekeurd</c> is, BL3). 422 bij een onbekende cue, een tijdregel in de tekst of
    /// tijden die overlappen of omdraaien. Opmaak buiten de toegestane wordt platte tekst.
    /// </summary>
    public RevisieVoorstel Corrigeer(Vertaling vertaling, IReadOnlyList<CueWijziging> wijzigingen, int verschuiving)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        ArgumentNullException.ThrowIfNull(wijzigingen);
        var cues = (VertaalInhoud(vertaling) is { } inhoud ? VertaalPijplijn.Lees(Encoding.UTF8.GetString(inhoud)) : null)?.ToList()
            ?? throw Fouten.Conflict("revision_unreadable");
        var tijden = cues.Select(c => Tijden(c.Tijd)).ToList();
        if (tijden.Any(t => t is null))
        {
            throw Fouten.Conflict("revision_unreadable");
        }

        var nieuw = tijden.Select(t => (Start: t!.Value.Start + verschuiving, Eind: t.Value.Eind + verschuiving)).ToList();
        var teksten = cues.Select(c => c.Tekst).ToList();
        var gewijzigd = new HashSet<int>();
        foreach (var w in wijzigingen)
        {
            if (w.Index < 0 || w.Index >= cues.Count)
            {
                throw Fouten.Validatie(("changes", "unknown_cue", "Onbekende cue."));
            }

            if (w.Tekst is { } tekst)
            {
                if (TijdInTekst().IsMatch(tekst) || tekst.Contains('\0', StringComparison.Ordinal))
                {
                    throw Fouten.Validatie(("changes", "invalid_text", "Een tijdregel of nulteken in de tekst wordt geweigerd."));
                }

                teksten[w.Index] = VertaalPijplijn.Neutraliseer(string.Join('\n', tekst.Replace("\r", string.Empty, StringComparison.Ordinal)
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
            }

            nieuw[w.Index] = (w.StartMs ?? nieuw[w.Index].Start, w.EindMs ?? nieuw[w.Index].Eind);
            gewijzigd.Add(w.Index);
        }

        for (var i = 0; i < nieuw.Count; i++)
        {
            if (nieuw[i].Start < 0 || nieuw[i].Eind <= nieuw[i].Start || (i > 0 && nieuw[i].Start < nieuw[i - 1].Eind))
            {
                throw Fouten.Validatie(("changes", "invalid_times", "Overlappende, omgedraaide of negatieve tijden."));
            }
        }

        var uit = cues.Select((c, i) => new SrtCue(Tijd(nieuw[i].Start, nieuw[i].Eind), teksten[i])).ToList();
        var anders = Enumerable.Range(0, cues.Count).Where(i => !string.Equals(teksten[i], cues[i].Tekst, StringComparison.Ordinal))
            .Select(i => (i, VertaalPijplijn.Zichtbaar(cues[i].Tekst), VertaalPijplijn.Zichtbaar(teksten[i]))).ToList();
        // Een cue met een andere tekst komt niet meer uit het geheugen; alleen een tijdwijziging laat de herkomst staan.
        var geheugen = GeheugenCues(vertaling.Id, vertaling.Revisie).Except(anders.Select(a => a.i)).ToList();
        return Voorstel(vertaling, Encoding.UTF8.GetBytes(VertaalPijplijn.Schrijf(uit)), "correctie", verschuiving != 0 ? cues.Count : gewijzigd.Count, geheugen,
            BronCues(vertaling), anders);
    }

    /// <summary>Herstel (route 8 <c>restore</c>) als voorstel: een eerdere revisie als nieuwe revisie, met de geheugenherkomst van die revisie.</summary>
    public RevisieVoorstel Herstel(Vertaling vertaling, int revisie)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        var inhoud = (revisie != vertaling.Revisie ? RevisieInhoud(vertaling.Id, revisie) : null) ?? throw Fouten.NietGevonden();
        return Voorstel(vertaling, inhoud, "herstel", VertaalPijplijn.Lees(Encoding.UTF8.GetString(inhoud))?.Count ?? 0, [.. GeheugenCues(vertaling.Id, revisie)],
            BronCues(vertaling), []);
    }

    /// <summary>
    /// Schrijft een menselijk voorstel (correctie of herstel) als nieuwe revisie. 412 als revisie of beoordeling intussen veranderd is (BL1: de
    /// controle zit in de schrijftransactie). Na een correctie leert het vertaalgeheugen de nieuwe tekst.
    /// </summary>
    public Vertaling SchrijfRevisie(Vertaling vertaling, RevisieVoorstel voorstel, Guid auteur)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        ArgumentNullException.ThrowIfNull(voorstel);
        Schrijf(vertaling, voorstel, auteur, voorstel.Soort, null);
        var na = VertalingVan(vertaling.Id)!;
        if (voorstel.Soort == "correctie")
        {
            VulGeheugen(na);
        }

        return na;
    }

    /// <summary>
    /// Een beoordeling (F3.5.2 route 8) van de huidige revisie: <c>approve</c> keurt goed én publiceert in één transactie (422 bij een blokkade
    /// of onder de afkeurgrens; vult het vertaalgeheugen), <c>reject</c> of <c>hide</c>. Depubliceren bij reject en hide doet de aanroeper
    /// vóór deze stap; 412 als de vertaling intussen veranderd is (BL1).
    /// </summary>
    public Vertaling Beoordeel(Vertaling vertaling, string besluit, Guid wie)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        var status = besluit switch
        {
            "approve" => "gepubliceerd",
            "reject" => "afgekeurd",
            "hide" => "verborgen",
            _ => throw new ArgumentOutOfRangeException(nameof(besluit)),
        };
        byte[]? inhoud = null;
        if (besluit == "approve")
        {
            var kwaliteit = Kwaliteit.Uit(vertaling.Qc);
            if (vertaling.Revisie == 0 || kwaliteit is null || kwaliteit.Blokkades.Count > 0 || kwaliteit.Score < Opties.RejectBelowScore)
            {
                var blokkades = kwaliteit is null ? ["geen_kwaliteitscontrole"] : kwaliteit.Blokkades.Count > 0 ? kwaliteit.Blokkades : (IReadOnlyList<string>)["onder_afkeurgrens"];
                // Contract 1.3 §5 kent geen eigen code quality_blocked: 422 validation_error met die code en per blokkade een regel onder "blockers".
                throw Fouten.Validatie([("decision", "quality_blocked", "Deze vertaling kan niet goedgekeurd worden."),
                    .. blokkades.Select(b => ("blockers", b, "Blokkade: " + b))]);
            }

            _ = vertaling.Video ?? throw Fouten.Conflict("video_unknown");
            inhoud = VertaalInhoud(vertaling) ?? throw Fouten.Conflict("revision_unreadable");
        }

        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        Db.Transactioneel(v =>
        {
            Claim(v, vertaling, mens: true);
            JlDatabase.Voer(v, "UPDATE vertaling SET status = $s, beslis = 'beheerder', gewijzigd = $t WHERE id = $i", ("$i", vertaling.Id), ("$s", status), ("$t", nu));
            if (inhoud is not null)
            {
                SchrijfKopie(v, vertaling, inhoud, vertaling.Sha256!, nu);
                // De stemmen zijn met deze goedkeuring verwerkt: de feedbackdrempel telt daarna opnieuw (en er blijft geen account-ID achter).
                JlDatabase.Voer(v, "DELETE FROM vertaling_feedback WHERE id = $i", ("$i", vertaling.Id));
            }

            Audit(v, vertaling.Id, besluit == "approve" ? "goedgekeurd" : status, vertaling.Revisie, wie.ToString("N"));
        });

        if (inhoud is not null)
        {
            KopieNieuw?.Invoke();
            VulGeheugen(vertaling);
        }
        else if (besluit == "reject")
        {
            MeldVertaling("media.subtitle.rejected", vertaling.Id, new JsonObject { ["blockers"] = new JsonArray("beheerder") });
        }

        return VertalingVan(vertaling.Id)!;
    }

    /// <summary>
    /// Feedback van een gebruiker (F3.5.2 route 9): één stem per gebruiker, een nieuwe vervangt de oude. Haalt het aantal "slecht" de
    /// drempel (FeedbackReviewThreshold) bij een gepubliceerde vertaling, dan gaat ze één keer terug naar <c>te_beoordelen</c> met één event
    /// <c>review_requested</c> (<c>feedback_drempel</c>). Het gepubliceerde bestand blijft staan tot de beheerder besluit.
    /// </summary>
    public (int Goed, int Slecht) Feedback(Vertaling vertaling, Guid gebruiker, string oordeel, IReadOnlyList<string> redenen)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        ArgumentNullException.ThrowIfNull(redenen);
        var drempel = Math.Clamp(Opties.FeedbackReviewThreshold, 1, 10);
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        var (goed, slecht, terug) = Db.Transactioneel(v =>
        {
            JlDatabase.Voer(v, "INSERT INTO vertaling_feedback(id, gebruiker, oordeel, redenen, gemaakt) VALUES($i, $g, $o, $r, $t) "
                + "ON CONFLICT(id, gebruiker) DO UPDATE SET oordeel = $o, redenen = $r, gemaakt = $t",
                ("$i", vertaling.Id), ("$g", gebruiker.ToString("N")), ("$o", oordeel), ("$r", new JsonArray([.. redenen.Select(r => (JsonNode)r)]).ToJsonString()), ("$t", nu));
            var goed = (int)JlDatabase.Getal(v, "SELECT COUNT(*) FROM vertaling_feedback WHERE id = $i AND oordeel = 'goed'", ("$i", vertaling.Id));
            var slecht = (int)JlDatabase.Getal(v, "SELECT COUNT(*) FROM vertaling_feedback WHERE id = $i AND oordeel = 'slecht'", ("$i", vertaling.Id));
            var terug = oordeel == "slecht" && slecht >= drempel && JlDatabase.Voer(v,
                "UPDATE vertaling SET status = 'te_beoordelen', beslis = 'feedback_drempel', versie = versie + 1, gewijzigd = $t WHERE id = $i AND status = 'gepubliceerd'",
                ("$i", vertaling.Id), ("$t", nu)) == 1;
            if (terug)
            {
                Audit(v, vertaling.Id, "feedback_drempel", vertaling.Revisie, "systeem");
            }

            return (goed, slecht, terug);
        });

        if (terug)
        {
            MeldVertaling("media.subtitle.review_requested", vertaling.Id, new JsonObject { ["score"] = vertaling.Score, ["reason_code"] = "feedback_drempel" });
        }

        return (goed, slecht);
    }

    /// <summary>Of een gewone gebruiker de vertaling mag zien en erover stemmen: gepubliceerd, of nog online terwijl ze opnieuw beoordeeld wordt.</summary>
    public bool VoorGebruiker(Vertaling vertaling) => vertaling is not null && vertaling.Revisie > 0 && (vertaling.Status == "gepubliceerd" || HeeftPublicatie(vertaling.Id));

    /// <summary>Of de vertaling een hoofdkopie heeft die (nog) gepubliceerd is of wacht op publicatie.</summary>
    public bool HeeftPublicatie(string id) => KopieVan(id) is { } k && (k.Map is not null || k.Status == "te_publiceren");

    /// <summary>Of een hoofdkopie een machinevertaling is (dan draagt de gepubliceerde naam de markering <c>.Machinevertaling.</c>).</summary>
    public bool IsVertaling(string kopieId) => Db.Met(v => JlDatabase.Getal(v, "SELECT EXISTS(SELECT 1 FROM vertaling WHERE id = $i)", ("$i", kopieId))) != 0;

    /// <summary>
    /// Meldt een depublicatie (F3.5.5 <c>depublished</c>): bereik, aantal en mislukt; geen ID van een item. De entiteit is de vaste naam
    /// <c>media</c> (BL4: de Hub aanvaardt alleen <c>o_…</c>, een UUID of een vaste dienstnaam).
    /// </summary>
    public void MeldDepublicatie(string scope, int aantal, int mislukt) =>
        _outbox?.Meld(ModuleSlug, "media.subtitle.depublished", "subtitle_publication", "media", new JsonObject { ["scope"] = scope, ["count"] = aantal, ["failed"] = mislukt });

    /// <summary>Meldt een gewijzigde motorstand (F3.5.5 <c>media.subtitle_engine.changed</c>), alleen als de stand anders is dan de vorige.</summary>
    public void MeldMotor(string stand, string motor)
    {
        if (_outbox is null || !HeeftDatabase || Staat("motorstand") == stand + "|" + motor)
        {
            return;
        }

        ZetStaat("motorstand", stand + "|" + motor);
        _outbox.Meld(ModuleSlug, "media.subtitle_engine.changed", "subtitle_engine", "media", new JsonObject { ["state"] = stand, ["engine"] = motor });
    }

    /// <summary>De woordenlijst van één bereik met haar revisie (0 = nog leeg).</summary>
    public (IReadOnlyList<WoordenlijstTerm> Termen, int Revisie) Woordenlijst(string scope, string scopeId)
    {
        var rij = Db.Met(v => JlDatabase.Rijen(v, "SELECT termen, revisie FROM woordenlijst WHERE scope = $s AND scope_id = $i", ("$s", scope), ("$i", scopeId)).FirstOrDefault());
        return rij is null ? ([], 0) : (LeesTermen((string)rij[0]!), (int)(long)rij[1]!);
    }

    /// <summary>Vervangt de woordenlijst van één bereik als <paramref name="verwacht"/> de huidige revisie is; anders null (412).</summary>
    public int? ZetWoordenlijst(string scope, string scopeId, IReadOnlyList<WoordenlijstTerm> termen, int verwacht, Guid wie) => Db.Transactioneel(v =>
    {
        var huidig = (int)JlDatabase.Getal(v, "SELECT COALESCE(MAX(revisie), 0) FROM woordenlijst WHERE scope = $s AND scope_id = $i", ("$s", scope), ("$i", scopeId));
        if (huidig != verwacht)
        {
            return (int?)null;
        }

        var json = new JsonArray([.. termen.Select(t => (JsonNode)t.Json())]).ToJsonString();
        JlDatabase.Voer(v, "INSERT INTO woordenlijst(scope, scope_id, termen, revisie, gewijzigd) VALUES($s, $i, $t, $r, $n) "
            + "ON CONFLICT(scope, scope_id) DO UPDATE SET termen = $t, revisie = $r, gewijzigd = $n",
            ("$s", scope), ("$i", scopeId), ("$t", json), ("$r", huidig + 1), ("$n", _klok.GetUtcNow().ToUnixTimeSeconds()));
        Audit(v, "woordenlijst:" + scope, "woordenlijst", huidig + 1, wie.ToString("N"));
        return huidig + 1;
    });

    /// <summary>
    /// De woordenlijstvoorstellen van één bereik (S-P5-106): bronwoorden die beheerders minstens twee keer in een correctie terugzetten naar de
    /// brontekst, nog niet in de lijst. Alleen een voorstel: de pijplijn gebruikt ze pas na bevestiging via PUT.
    /// </summary>
    public JsonArray Voorstellen(string scope, string scopeId, IReadOnlyList<WoordenlijstTerm> termen) => new([.. Db.Met(v => JlDatabase.Rijen(v,
        "SELECT bron, aantal FROM woordenlijst_voorstel WHERE scope = $s AND scope_id = $i AND aantal >= 2 ORDER BY aantal DESC, bron LIMIT 100",
        ("$s", scope), ("$i", scopeId)))
        .Where(r => termen.All(t => t.Bron != (string)r[0]!))
        .Select(r => (JsonNode)new JsonObject { ["source"] = (string)r[0]!, ["target"] = null, ["mode"] = "niet_vertalen", ["count"] = (long)r[1]! })]);

    /// <summary>
    /// Het nieuwe tekstdeel van een correctie (woorden na gelijk begin en eind, zonder leestekens aan de randen), of null. Deterministisch:
    /// dezelfde correctie geeft altijd hetzelfde voorstel.
    /// </summary>
    internal static string? NieuwDeel(string oud, string nieuw)
    {
        var a = oud.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var b = nieuw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var voor = 0;
        while (voor < a.Length && voor < b.Length && a[voor] == b[voor])
        {
            voor++;
        }

        var na = 0;
        while (na < a.Length - voor && na < b.Length - voor && a[a.Length - 1 - na] == b[b.Length - 1 - na])
        {
            na++;
        }

        var deel = string.Join(' ', b[voor..(b.Length - na)]).Trim(_randtekens);
        return deel.Length is >= 1 and <= 100 && deel.AsSpan().IndexOfAny(_verbodenInDeel) < 0 && !deel.Contains("-->", StringComparison.Ordinal) ? deel : null;
    }

    /// <summary>Of een bereik met ID geldig is: <c>server/default</c>, of <c>series</c>/<c>library</c> met een GUID.</summary>
    public static string? Bereik(string scope, string scopeId) =>
        !_bereiken.Contains(scope) ? null
        : scope == "server" ? (scopeId == "default" ? "default" : null)
        : Guid.TryParseExact(scopeId, "N", out var g) || Guid.TryParseExact(scopeId, "D", out g) ? g.ToString("N") : null;

    private static readonly System.Buffers.SearchValues<char> _verbodenInDeel = System.Buffers.SearchValues.Create("<>{}⟦⟧");

    private static readonly char[] _randtekens = ['.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '-', '♪'];

    private TranslationOptions Opties => _schakelaars?.Vertaling ?? new TranslationOptions();

    private string Opaak(string soort, string id) => "o_" + (_geheimen ?? throw Fouten.GeheimOnbeschikbaar()).OpaakId(soort, id);

    /// <summary>De connector-items (F3.5.6): alleen aantallen, codes en ondoorzichtige ID's; geen tekst, geen titel, geen item-ID.</summary>
    private IReadOnlyList<JsonObject> VertaalItems(string type, DateTimeOffset nu)
    {
        if (!HeeftDatabase)
        {
            return [];
        }

        return type switch
        {
            "subtitle_coverage" => Db.Met(v => JlDatabase.Rijen(v,
                "SELECT bibliotheek, COUNT(*), SUM(status IN ('menselijk_aanwezig', 'machine_gepubliceerd')), SUM(status = 'onbekend'), MAX(gemeten) "
                + "FROM items GROUP BY bibliotheek ORDER BY bibliotheek")).Select(r => new JsonObject
                {
                    ["id"] = Opaak("subtitle_coverage", (string)r[0]!),
                    ["library_id"] = Opaak("library", (string)r[0]!),
                    ["total"] = (long)r[1]!,
                    ["with_nl"] = (long)r[2]!,
                    ["without_nl"] = (long)r[1]! - (long)r[2]! - (long)r[3]!,
                    ["unknown"] = (long)r[3]!,
                    ["measured_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds((long)r[4]!)),
                }).ToList(),
            "subtitle_translation" => Db.Met(v => JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE revisie > 0 ORDER BY id"))
                .Select(Vertaling.Uit).Select(t => new JsonObject
                {
                    ["id"] = Opaak("subtitle_translation", t.Id),
                    ["translation_id"] = Opaak("subtitle_translation", t.Id),
                    ["kind"] = "machine",
                    ["origin"] = "machine_translation",
                    ["status"] = t.Status,
                    ["score"] = t.Score,
                    ["revision"] = t.Revisie,
                    ["updated_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(t.Gewijzigd)),
                }).ToList(),
            _ => [],
        };
    }

    private int VerwijderVertaalGebruiker(Guid gebruiker) =>
        Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "vertaling_revisie", $"UPDATE vertaling_revisie SET auteur='{VerwijderdeGebruiker}' WHERE auteur=$g")
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "vertaling_audit", $"UPDATE vertaling_audit SET wie='{VerwijderdeGebruiker}' WHERE wie=$g")
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "vertaling_feedback", "DELETE FROM vertaling_feedback WHERE gebruiker=$g");

    private int TelVertaalGebruiker(Guid gebruiker) => (int)Db.Met(v => JlDatabase.Getal(v,
        "SELECT (SELECT COUNT(*) FROM vertaling_revisie WHERE auteur = $g) + (SELECT COUNT(*) FROM vertaling_audit WHERE wie = $g) "
        + "+ (SELECT COUNT(*) FROM vertaling_feedback WHERE gebruiker = $g)", ("$g", gebruiker.ToString("N"))));

    /// <summary>Een machinerevisie (VertaalAsync); null als revisie of beoordeling sinds het begin van de taak veranderd is (BL2: niets geschreven).</summary>
    private int? NieuweRevisie(Vertaling vertaling, byte[] inhoud, string soort, Guid? auteur, IReadOnlyList<SrtCue>? bron, string sleutel, int? gewijzigd,
        IReadOnlyCollection<int>? geheugen, Action<SqliteConnection>? extra = null) =>
        Schrijf(vertaling, Voorstel(vertaling, inhoud, soort, gewijzigd ?? 0, geheugen ?? [], bron, []), auteur, sleutel, extra);

    /// <summary>
    /// Kwaliteitscontrole en status van een nieuwe revisie. Een correctie van een gepubliceerde vertaling blijft gepubliceerd (opnieuw, via de
    /// hoofdkopie) tenzij ze afgekeurd wordt; zonder bekende video wordt het te_beoordelen (<c>video_onbekend</c>).
    /// </summary>
    private RevisieVoorstel Voorstel(Vertaling vertaling, byte[] inhoud, string soort, int aantal, IReadOnlyCollection<int> geheugen, IReadOnlyList<SrtCue>? bron,
        IReadOnlyList<(int Cue, string Oud, string Nieuw)> teksten)
    {
        var doel = VertaalPijplijn.Lees(Encoding.UTF8.GetString(inhoud)) ?? [];
        var kwaliteit = bron is null
            ? new Kwaliteit(0, new Dictionary<string, double>(StringComparer.Ordinal), ["bron_onleesbaar"])
            : VertaalKwaliteit.Beoordeel(bron, doel, Herkomst, vasteTijden: soort == "machine");
        var opties = Opties;
        var (besluit, reden) = VertaalKwaliteit.Beslis(kwaliteit, opties.MinQualityScore, opties.RejectBelowScore, opties.AutoPublish, Kalibratie);
        var status = besluit == "publiceren" || (soort != "machine" && vertaling.Status == "gepubliceerd" && besluit != "afgekeurd") ? "gepubliceerd" : besluit;
        if (status == "gepubliceerd" && vertaling.Video is null)
        {
            (status, reden) = ("te_beoordelen", "video_onbekend");
        }

        return new RevisieVoorstel(inhoud, soort, soort == "machine" ? doel.Count : aantal, geheugen, bron, kwaliteit, status, reden, teksten);
    }

    /// <summary>
    /// Schrijft een voorstel als nieuwe, onveranderlijke revisie in één transactie: eerst de claim op revisie en wijzigingsteller (BL1/BL2), dan
    /// het bestand, de revisie, de beoordeling, bij <c>gepubliceerd</c> de hoofdkopie (K4: mislukt die, dan blijft alles ongewijzigd) en bij een
    /// correctie de woordenlijstvoorstellen. Null (machine) of 412 (mens) als de claim mislukt.
    /// </summary>
    private int? Schrijf(Vertaling vertaling, RevisieVoorstel voorstel, Guid? auteur, string sleutel, Action<SqliteConnection>? extra)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(voorstel.Inhoud));
        var wie = auteur?.ToString("N");
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        var kwaliteit = voorstel.Kwaliteit;
        var revisie = Db.Transactioneel(v =>
        {
            if (!Claim(v, vertaling, mens: auteur is not null))
            {
                return (int?)null;
            }

            var nieuw = (int)JlDatabase.Getal(v, "SELECT COALESCE(MAX(revisie), 0) FROM vertaling_revisie WHERE id = $i", ("$i", vertaling.Id)) + 1;
            new InternalWriteScope(_paden).SchrijfAtomisch(VertalingPad(vertaling.Id, nieuw), voorstel.Inhoud);
            JlDatabase.Voer(v, "INSERT INTO vertaling_revisie(id, revisie, sha256, bytes, sleutel, gemaakt, soort, auteur, score, geheugen) "
                + "VALUES($i, $r, $h, $n, $s, $t, $k, $a, $q, $g)",
                ("$i", vertaling.Id), ("$r", nieuw), ("$h", sha), ("$n", voorstel.Inhoud.Length), ("$s", sleutel), ("$t", nu), ("$k", voorstel.Soort), ("$a", wie),
                ("$q", kwaliteit.Score), ("$g", new JsonArray([.. voorstel.Geheugen.Order().Select(c => (JsonNode)c)]).ToJsonString()));
            JlDatabase.Voer(v, "UPDATE vertaling SET revisie = $r, sha256 = $h, status = $st, score = $q, qc = $qc, beslis = $b, gewijzigd = $t WHERE id = $i",
                ("$i", vertaling.Id), ("$r", nieuw), ("$h", sha), ("$st", voorstel.Status), ("$q", kwaliteit.Score), ("$qc", kwaliteit.Json().ToJsonString()),
                ("$b", voorstel.Reden), ("$t", nu));
            extra?.Invoke(v);
            if (voorstel.Status == "gepubliceerd")
            {
                SchrijfKopie(v, vertaling, voorstel.Inhoud, sha, nu);
            }

            if (voorstel.Soort == "correctie")
            {
                LeerVoorstellen(v, vertaling, voorstel);
            }

            Audit(v, vertaling.Id, voorstel.Soort == "machine" ? "vertaald" : voorstel.Soort, nieuw, wie ?? "systeem");
            return nieuw;
        });

        if (revisie is null)
        {
            return null;
        }

        if (voorstel.Status == "gepubliceerd")
        {
            KopieNieuw?.Invoke();
        }

        if (voorstel.Soort == "machine")
        {
            MeldVertaling("media.subtitle.translated", vertaling.Id, new JsonObject { ["pair"] = "en-nl", ["score"] = kwaliteit.Score, ["status"] = voorstel.Status, ["revision"] = revisie });
        }
        else
        {
            MeldVertaling("media.subtitle.corrected", vertaling.Id, new JsonObject { ["revision"] = revisie, ["cues_changed"] = voorstel.Aantal });
        }

        if (voorstel.Status == "te_beoordelen")
        {
            MeldVertaling("media.subtitle.review_requested", vertaling.Id, new JsonObject { ["score"] = kwaliteit.Score, ["reason_code"] = voorstel.Reden });
        }
        else if (voorstel.Status == "afgekeurd")
        {
            MeldVertaling("media.subtitle.rejected", vertaling.Id, new JsonObject { ["blockers"] = new JsonArray([.. (kwaliteit.Blokkades.Count > 0 ? kwaliteit.Blokkades : [voorstel.Reden]).Select(b => (JsonNode)b)]) });
        }

        return revisie;
    }

    /// <summary>
    /// De claim van BL1: verhoogt de wijzigingsteller alleen als revisie en teller nog die van <paramref name="vertaling"/> zijn. Als eerste
    /// schrijfopdracht in de (directe) transactie, dus geserialiseerd. Mislukt de claim: false, of bij een mens 412 met de huidige ETag.
    /// </summary>
    private static bool Claim(SqliteConnection v, Vertaling vertaling, bool mens)
    {
        if (JlDatabase.Voer(v, "UPDATE vertaling SET versie = versie + 1 WHERE id = $i AND versie = $v AND revisie = $r",
            ("$i", vertaling.Id), ("$v", vertaling.Versie), ("$r", vertaling.Revisie)) == 1)
        {
            return true;
        }

        return mens ? throw Fouten.PreconditieMislukt(JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE id = $i", ("$i", vertaling.Id))
            .Select(Vertaling.Uit).FirstOrDefault()?.Etag ?? "\"r0-v0\"") : false;
    }

    /// <summary>Zet de revisie als hoofdkopie klaar voor publicatie (B03-047), binnen de transactie van de aanroeper; de publicatiedienst schrijft hem in de metadatamap.</summary>
    private void SchrijfKopie(SqliteConnection v, Vertaling vertaling, byte[] inhoud, string sha, long nu)
    {
        var video = vertaling.Video ?? throw Fouten.Conflict("video_unknown");
        var vorige = JlDatabase.Rijen(v, "SELECT revisie, sha256 FROM kopie WHERE id = $i", ("$i", vertaling.Id)).FirstOrDefault();
        var revisie = vorige is null ? 1 : (int)(long)vorige[0]! + ((string)vorige[1]! == sha ? 0 : 1);
        if (vorige is null || (string)vorige[1]! != sha)
        {
            new InternalWriteScope(_paden).SchrijfAtomisch(HoofdkopiePad(vertaling.Id, revisie), inhoud);
            JlDatabase.Voer(v, "INSERT INTO kopie_revisie(id, revisie, sha256, bytes, gemaakt) VALUES($i, $r, $h, $n, $t)",
                ("$i", vertaling.Id), ("$r", revisie), ("$h", sha), ("$n", inhoud.Length), ("$t", nu));
        }

        JlDatabase.Voer(v, "INSERT INTO kopie(id, video, ondertitel, bron, taal, revisie, sha256, status, gewijzigd) VALUES($i, $v, $o, $b, $l, $r, $h, 'te_publiceren', $t) "
            + "ON CONFLICT(id) DO UPDATE SET video = $v, bron = $b, revisie = $r, sha256 = $h, vrijgegeven = 0, gewijzigd = $t, "
            + "reden = CASE WHEN kopie.sha256 = $h AND kopie.map IS NOT NULL THEN kopie.reden ELSE NULL END, "
            + "status = CASE WHEN kopie.sha256 = $h AND kopie.map IS NOT NULL THEN kopie.status ELSE 'te_publiceren' END",
            ("$i", vertaling.Id), ("$v", video), ("$o", vertaling.Ondertitel), ("$b", OndertitelInventaris.ExternSleutel(video)), ("$l", vertaling.DoelTaal),
            ("$r", revisie), ("$h", sha), ("$t", nu));
    }

    /// <summary>
    /// Telt per bereik (serie, anders bibliotheek, anders server) het nieuwe tekstdeel van elke gewijzigde cue als dat letterlijk (als heel woord)
    /// in de broncue staat: een beheerder die een naam terugzet naar de bron. Vanaf twee keer verschijnt het als voorstel.
    /// </summary>
    private static void LeerVoorstellen(SqliteConnection v, Vertaling vertaling, RevisieVoorstel voorstel)
    {
        var (scope, scopeId) = vertaling.Serie is { } s ? ("series", s.ToString("N")) : vertaling.Bibliotheek is { } b ? ("library", b.ToString("N")) : ("server", "default");
        foreach (var (cue, oud, nieuw) in voorstel.Teksten)
        {
            if (voorstel.Bron is not { } bron || cue >= bron.Count || NieuwDeel(oud, nieuw) is not { } deel)
            {
                continue;
            }

            var woorden = " " + string.Join(' ', VertaalPijplijn.Zichtbaar(bron[cue].Tekst).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim(_randtekens))) + " ";
            if (woorden.Contains(" " + deel + " ", StringComparison.Ordinal))
            {
                JlDatabase.Voer(v, "INSERT INTO woordenlijst_voorstel(scope, scope_id, bron, aantal) VALUES($s, $i, $b, 1) "
                    + "ON CONFLICT(scope, scope_id, bron) DO UPDATE SET aantal = aantal + 1", ("$s", scope), ("$i", scopeId), ("$b", deel));
            }
        }
    }

    private void Audit(SqliteConnection v, string id, string actie, int revisie, string wie) =>
        JlDatabase.Voer(v, "INSERT INTO vertaling_audit(id, actie, revisie, wie, gemaakt) VALUES($i, $a, $r, $w, $t)",
            ("$i", id), ("$a", actie), ("$r", revisie), ("$w", wie), ("$t", _klok.GetUtcNow().ToUnixTimeSeconds()));

    /// <summary>
    /// Vult het vertaalgeheugen met de huidige revisie: per bronsegment van één cue zonder plaatshouders de zichtbare doeltekst.
    /// shortcut: alleen segmenten van één cue en één deel; samengevoegde zinnen over cues heen leren pas als het geheugen per segment bewaart.
    /// </summary>
    private void VulGeheugen(Vertaling vertaling)
    {
        if (BronCues(vertaling) is not { } bron || (VertaalInhoud(vertaling) is { } inhoud ? VertaalPijplijn.Lees(Encoding.UTF8.GetString(inhoud)) : null) is not { } doel
            || bron.Count != doel.Count)
        {
            return;
        }

        var plan = VertaalPijplijn.Plan(bron, null, Termen(vertaling));
        Db.Transactioneel(v =>
        {
            foreach (var segment in plan.Segmenten.Where(s => s.Plaatsen.Count == 1 && s.Plaatshouders.Count == 0 && plan.Opbouw[s.Plaatsen[0].Cue].Delen.Count == 1))
            {
                var tekst = VertaalPijplijn.Zichtbaar(doel[segment.Plaatsen[0].Cue].Tekst);
                if (tekst.Length > 0 && !string.Equals(tekst, segment.Tekst, StringComparison.Ordinal))
                {
                    JlDatabase.Voer(v, "INSERT INTO vertaalgeheugen(sleutel, doel) VALUES($s, $d) ON CONFLICT(sleutel) DO UPDATE SET doel = $d",
                        ("$s", VertaalPijplijn.GeheugenSleutel(segment.Tekst, vertaling.DoelTaal)), ("$d", tekst));
                }
            }
        });
    }

    /// <summary>De termen voor één vertaling: server, dan bibliotheek, dan serie (een latere gaat voor bij dezelfde bron).</summary>
    private IReadOnlyList<WoordenlijstTerm> Termen(Vertaling vertaling)
    {
        var alle = new Dictionary<string, WoordenlijstTerm>(StringComparer.Ordinal);
        foreach (var (scope, id) in new[] { ("server", "default"), ("library", vertaling.Bibliotheek?.ToString("N")), ("series", vertaling.Serie?.ToString("N")) })
        {
            if (id is not null)
            {
                foreach (var term in Woordenlijst(scope, id).Termen)
                {
                    alle[term.Bron] = term;
                }
            }
        }

        return [.. alle.Values];
    }

    private static IReadOnlyList<WoordenlijstTerm> LeesTermen(string json) => [.. JsonNode.Parse(json)!.AsArray().Select(t => new WoordenlijstTerm(
        t!["source"]!.GetValue<string>(), t["target"]?.GetValue<string>(), t["mode"]!.GetValue<string>(), t["case_sensitive"]!.GetValue<bool>()))];

    private void MeldVertaling(string soort, string id, JsonObject lading)
    {
        if (_outbox is null)
        {
            return;
        }

        lading["translation_id"] = Opaak("subtitle_translation", id);
        _outbox.Meld(ModuleSlug, soort, "subtitle_translation", Opaak("subtitle_translation", id), lading);
    }

    private static (int Start, int Eind)? Tijden(string tijd)
    {
        var m = TijdRegel().Match(tijd);
        return m.Success ? (Ms(m, 1), Ms(m, 5)) : null;
    }

    private static int Ms(Match m, int g) =>
        ((((int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) * 60) + int.Parse(m.Groups[g + 1].Value, CultureInfo.InvariantCulture)) * 60
            + int.Parse(m.Groups[g + 2].Value, CultureInfo.InvariantCulture)) * 1000) + int.Parse(m.Groups[g + 3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture);

    private static string Tijd(int start, int eind) => Stempel(start) + " --> " + Stempel(eind);

    private static string Stempel(int ms) => string.Create(CultureInfo.InvariantCulture, $"{ms / 3600000:D2}:{ms / 60000 % 60:D2}:{ms / 1000 % 60:D2},{ms % 1000:D3}");

    /// <summary>
    /// De cues van een revisie voor de beheerder (F3.5.2 route 6), met de brontekst ernaast, <c>from_memory</c> en <c>flags</c>: <c>lege_cue</c>,
    /// <c>tps_boven_doel</c> (meer dan 17 tekens per seconde), <c>te_veel_regels</c> (meer dan 2), <c>regel_te_lang</c> (meer dan 42 tekens) en
    /// <c>onvertaald</c> (gelijk aan de bron).
    /// </summary>
    internal JsonArray CueLijst(IReadOnlyList<SrtCue> doel, IReadOnlyList<SrtCue>? bron, IReadOnlySet<int> geheugen, int start, int limiet) => new([.. doel.Skip(start).Take(limiet).Select((c, n) =>
    {
        var i = start + n;
        var (van, tot) = Tijden(c.Tijd) ?? (0, 0);
        var zichtbaar = VertaalPijplijn.Zichtbaar(c.Tekst);
        var bronTekst = bron is not null && bron.Count == doel.Count ? bron[i].Tekst : null;
        double? cps = tot > van ? Math.Round(zichtbaar.Length * 1000.0 / (tot - van), 1) : null;
        var regels = c.Tekst.Split('\n');
        var vlaggen = new JsonArray();
        foreach (var (vlag, geldt) in new[]
        {
            ("lege_cue", zichtbaar.Length == 0),
            ("tps_boven_doel", cps > VertaalKwaliteit.MaxCps),
            ("te_veel_regels", regels.Length > 2),
            ("regel_te_lang", regels.Any(r => VertaalPijplijn.Zichtbaar(r).Length > 42)),
            ("onvertaald", zichtbaar.Length > 0 && bronTekst is not null && string.Equals(zichtbaar, VertaalPijplijn.Zichtbaar(bronTekst), StringComparison.OrdinalIgnoreCase)),
        })
        {
            if (geldt)
            {
                vlaggen.Add(vlag);
            }
        }

        return (JsonNode)new JsonObject
        {
            ["cue_id"] = "c" + (i + 1).ToString("D4", CultureInfo.InvariantCulture),
            ["start_ms"] = van,
            ["end_ms"] = tot,
            ["source_text"] = bronTekst,
            ["text"] = c.Tekst,
            ["cps"] = cps,
            ["lines"] = regels.Length,
            ["flags"] = vlaggen,
            ["from_memory"] = geheugen.Contains(i),
        };
    })]);
}
