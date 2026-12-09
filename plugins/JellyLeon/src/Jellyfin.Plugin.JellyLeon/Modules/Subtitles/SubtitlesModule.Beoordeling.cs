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

    /// <summary>Alle vertalingen met een filter op de beoordeling, nieuwste eerst.</summary>
    public (IReadOnlyList<Vertaling> Items, int? Volgende) VertalingLijst(string? status, int start, int limiet) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE ($s IS NULL OR status = $s) ORDER BY gewijzigd DESC, id LIMIT $l OFFSET $o",
            ("$s", status), ("$l", limiet + 1), ("$o", start)).Select(Vertaling.Uit).ToList();
        return ((IReadOnlyList<Vertaling>)rijen.Take(limiet).ToList(), rijen.Count > limiet ? start + limiet : (int?)null);
    });

    /// <summary>De revisies van een vertaling (nieuwste eerst), met soort, auteur en score.</summary>
    public JsonArray Revisies(string id) => new([.. Db.Met(v => JlDatabase.Rijen(v,
        "SELECT revisie, soort, auteur, sha256, score, gemaakt FROM vertaling_revisie WHERE id = $i ORDER BY revisie DESC", ("$i", id)))
        .Select(r => (JsonNode)new JsonObject
        {
            ["revision"] = (long)r[0]!,
            ["kind"] = (string)r[1]! switch { "machine" => "machine", "herstel" => "herstel", _ => "correctie" },
            ["author"] = r[2] is string a ? (a == VerwijderdeGebruiker ? "verwijderde gebruiker" : "user:" + a) : null,
            ["sha256"] = (string)r[3]!,
            ["quality_score"] = r[4] as double?,
            ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds((long)r[5]!)),
        })]);

    /// <summary>De bytes van één revisie, alleen als de sha256 klopt met wat bewaard is.</summary>
    public byte[]? RevisieInhoud(string id, int revisie)
    {
        var sha = Db.Met(v => JlDatabase.Scalar(v, "SELECT sha256 FROM vertaling_revisie WHERE id = $i AND revisie = $r", ("$i", id), ("$r", revisie)) as string);
        return sha is null ? null : VertaalInhoud(VertalingVan(id)! with { Revisie = revisie, Sha256 = sha });
    }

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
    /// Een correctie (F3.5.2 route 7): de wijzigingen op de huidige revisie, als nieuwe revisie met nieuwe kwaliteitscontrole. 422 bij
    /// een onbekende cue, een tijdregel in de tekst of tijden die overlappen of omdraaien. Opmaak buiten de toegestane wordt platte tekst.
    /// </summary>
    public (Vertaling Vertaling, int Gewijzigd) Corrigeer(Vertaling vertaling, IReadOnlyList<CueWijziging> wijzigingen, int verschuiving, Guid auteur)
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
        var aantal = verschuiving != 0 ? cues.Count : gewijzigd.Count;
        NieuweRevisie(vertaling, Encoding.UTF8.GetBytes(VertaalPijplijn.Schrijf(uit)), "correctie", auteur, BronCues(vertaling), "correctie", aantal);
        var na = VertalingVan(vertaling.Id)!;
        VulGeheugen(na);
        return (na, aantal);
    }

    /// <summary>
    /// Een beoordeling (F3.5.2 route 8): <c>approve</c> (vult het vertaalgeheugen), <c>publish</c> (alleen na goedkeuring), <c>reject</c>,
    /// <c>hide</c> of <c>restore</c> (een eerdere revisie als nieuwe revisie). Depubliceren bij reject en hide doet de aanroeper.
    /// </summary>
    public Vertaling Beoordeel(Vertaling vertaling, string besluit, int? revisie, Guid wie)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        var auteur = wie.ToString("N");
        switch (besluit)
        {
            case "approve":
                var kwaliteit = Kwaliteit.Uit(vertaling.Qc);
                var opties = Opties;
                if (vertaling.Revisie == 0 || kwaliteit is null || kwaliteit.Blokkades.Count > 0 || kwaliteit.Score < opties.RejectBelowScore)
                {
                    var blokkades = kwaliteit is null ? ["geen_kwaliteitscontrole"] : kwaliteit.Blokkades.Count > 0 ? kwaliteit.Blokkades : (IReadOnlyList<string>)["onder_afkeurgrens"];
                    // Contract 1.3 §5 kent geen eigen code quality_blocked: 422 validation_error met die code en per blokkade een regel onder "blockers".
                    throw Fouten.Validatie([("decision", "quality_blocked", "Deze vertaling kan niet goedgekeurd worden."),
                        .. blokkades.Select(b => ("blockers", b, "Blokkade: " + b))]);
                }

                ZetBeoordeling(vertaling, "goedgekeurd", "beheerder", "goedgekeurd", auteur);
                VulGeheugen(vertaling);
                break;
            case "publish":
                if (vertaling.Status != "gepubliceerd")
                {
                    if (vertaling.Status != "goedgekeurd")
                    {
                        throw Fouten.Conflict("not_approved");
                    }

                    ZetTePubliceren(vertaling);
                    ZetBeoordeling(vertaling, "gepubliceerd", "beheerder", "gepubliceerd", auteur);
                }

                break;
            case "reject":
                ZetBeoordeling(vertaling, "afgekeurd", "beheerder", "afgekeurd", auteur);
                MeldVertaling("media.subtitle.rejected", vertaling.Id, new JsonObject { ["blockers"] = new JsonArray("beheerder") });
                break;
            case "hide":
                ZetBeoordeling(vertaling, "verborgen", "beheerder", "verborgen", auteur);
                break;
            case "restore":
                var inhoud = (revisie is { } r && r != vertaling.Revisie ? RevisieInhoud(vertaling.Id, r) : null) ?? throw Fouten.NietGevonden();
                NieuweRevisie(vertaling, inhoud, "herstel", wie, BronCues(vertaling), "herstel", null);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(besluit));
        }

        return VertalingVan(vertaling.Id)!;
    }

    /// <summary>Of de vertaling een hoofdkopie heeft die (nog) gepubliceerd is of wacht op publicatie.</summary>
    public bool HeeftPublicatie(string id) => KopieVan(id) is { } k && (k.Map is not null || k.Status == "te_publiceren");

    /// <summary>Of een hoofdkopie een machinevertaling is (dan draagt de gepubliceerde naam de markering <c>.Machinevertaling.</c>).</summary>
    public bool IsVertaling(string kopieId) => Db.Met(v => JlDatabase.Getal(v, "SELECT EXISTS(SELECT 1 FROM vertaling WHERE id = $i)", ("$i", kopieId))) != 0;

    /// <summary>Meldt een depublicatie (F3.5.5 <c>depublished</c>): bereik, aantal en mislukt; geen ID van een item.</summary>
    public void MeldDepublicatie(string scope, int aantal, int mislukt) =>
        _outbox?.Meld(ModuleSlug, "media.subtitle.depublished", "subtitle_publication", scope, new JsonObject { ["scope"] = scope, ["count"] = aantal, ["failed"] = mislukt });

    /// <summary>Meldt een gewijzigde motorstand (F3.5.5 <c>media.subtitle_engine.changed</c>), alleen als de stand anders is dan de vorige.</summary>
    public void MeldMotor(string stand, string motor)
    {
        if (_outbox is null || !HeeftDatabase || Staat("motorstand") == stand + "|" + motor)
        {
            return;
        }

        ZetStaat("motorstand", stand + "|" + motor);
        _outbox.Meld(ModuleSlug, "media.subtitle_engine.changed", "subtitle_engine", "engine", new JsonObject { ["state"] = stand, ["engine"] = motor });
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

    /// <summary>Of een bereik met ID geldig is: <c>server/default</c>, of <c>series</c>/<c>library</c> met een GUID.</summary>
    public static string? Bereik(string scope, string scopeId) =>
        !_bereiken.Contains(scope) ? null
        : scope == "server" ? (scopeId == "default" ? "default" : null)
        : Guid.TryParseExact(scopeId, "N", out var g) || Guid.TryParseExact(scopeId, "D", out g) ? g.ToString("N") : null;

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
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "vertaling_audit", $"UPDATE vertaling_audit SET wie='{VerwijderdeGebruiker}' WHERE wie=$g");

    private int TelVertaalGebruiker(Guid gebruiker) => (int)Db.Met(v => JlDatabase.Getal(v,
        "SELECT (SELECT COUNT(*) FROM vertaling_revisie WHERE auteur = $g) + (SELECT COUNT(*) FROM vertaling_audit WHERE wie = $g)", ("$g", gebruiker.ToString("N"))));

    /// <summary>
    /// Schrijft een nieuwe revisie (onveranderlijk), draait de kwaliteitscontrole en zet de beoordeling. Een correctie van een
    /// gepubliceerde vertaling blijft gepubliceerd (opnieuw, via de hoofdkopie) tenzij ze afgekeurd wordt.
    /// </summary>
    private int NieuweRevisie(Vertaling vertaling, byte[] inhoud, string soort, Guid? auteur, IReadOnlyList<SrtCue>? bron, string sleutel, int? gewijzigd,
        Action<SqliteConnection>? extra = null)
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

        var sha = Convert.ToHexStringLower(SHA256.HashData(inhoud));
        var wie = auteur?.ToString("N");
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        var revisie = Db.Transactioneel(v =>
        {
            var nieuw = (int)JlDatabase.Getal(v, "SELECT COALESCE(MAX(revisie), 0) FROM vertaling_revisie WHERE id = $i", ("$i", vertaling.Id)) + 1;
            new InternalWriteScope(_paden).SchrijfAtomisch(VertalingPad(vertaling.Id, nieuw), inhoud);
            JlDatabase.Voer(v, "INSERT INTO vertaling_revisie(id, revisie, sha256, bytes, sleutel, gemaakt, soort, auteur, score) VALUES($i, $r, $h, $n, $s, $t, $k, $a, $q)",
                ("$i", vertaling.Id), ("$r", nieuw), ("$h", sha), ("$n", inhoud.Length), ("$s", sleutel), ("$t", nu), ("$k", soort), ("$a", wie), ("$q", kwaliteit.Score));
            JlDatabase.Voer(v, "UPDATE vertaling SET revisie = $r, sha256 = $h, status = $st, score = $q, qc = $qc, beslis = $b, gewijzigd = $t WHERE id = $i",
                ("$i", vertaling.Id), ("$r", nieuw), ("$h", sha), ("$st", status), ("$q", kwaliteit.Score), ("$qc", kwaliteit.Json().ToJsonString()), ("$b", reden), ("$t", nu));
            extra?.Invoke(v);
            Audit(v, vertaling.Id, soort == "machine" ? "vertaald" : soort, nieuw, wie ?? "systeem");
            return nieuw;
        });

        if (status == "gepubliceerd")
        {
            ZetTePubliceren(VertalingVan(vertaling.Id)!);
        }

        if (soort == "machine")
        {
            MeldVertaling("media.subtitle.translated", vertaling.Id, new JsonObject { ["pair"] = "en-nl", ["score"] = kwaliteit.Score, ["status"] = status, ["revision"] = revisie });
        }
        else
        {
            MeldVertaling("media.subtitle.corrected", vertaling.Id, new JsonObject { ["revision"] = revisie, ["cues_changed"] = gewijzigd ?? doel.Count });
        }

        if (status == "te_beoordelen")
        {
            MeldVertaling("media.subtitle.review_requested", vertaling.Id, new JsonObject { ["score"] = kwaliteit.Score, ["reason_code"] = reden });
        }
        else if (status == "afgekeurd")
        {
            MeldVertaling("media.subtitle.rejected", vertaling.Id, new JsonObject { ["blockers"] = new JsonArray([.. (kwaliteit.Blokkades.Count > 0 ? kwaliteit.Blokkades : [reden]).Select(b => (JsonNode)b)]) });
        }

        return revisie;
    }

    /// <summary>Zet de huidige revisie als hoofdkopie klaar voor publicatie (B03-047); de publicatiedienst schrijft hem in de metadatamap.</summary>
    private void ZetTePubliceren(Vertaling vertaling)
    {
        var inhoud = VertaalInhoud(vertaling) ?? throw Fouten.Conflict("revision_unreadable");
        var video = vertaling.Video ?? throw Fouten.Conflict("video_unknown");
        var sha = vertaling.Sha256!;
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        Db.Transactioneel(v =>
        {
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
        });
        KopieNieuw?.Invoke();
    }

    private void ZetBeoordeling(Vertaling vertaling, string status, string reden, string actie, string wie) => Db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "UPDATE vertaling SET status = $s, beslis = $b, gewijzigd = $t WHERE id = $i",
            ("$i", vertaling.Id), ("$s", status), ("$b", reden), ("$t", _klok.GetUtcNow().ToUnixTimeSeconds()));
        Audit(v, vertaling.Id, actie, vertaling.Revisie, wie);
    });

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

    /// <summary>De cues van een revisie voor de beheerder (F3.5.2 route 6), met de brontekst ernaast.</summary>
    internal JsonArray CueLijst(IReadOnlyList<SrtCue> doel, IReadOnlyList<SrtCue>? bron, int start, int limiet) => new([.. doel.Skip(start).Take(limiet).Select((c, n) =>
    {
        var i = start + n;
        var (van, tot) = Tijden(c.Tijd) ?? (0, 0);
        var zichtbaar = VertaalPijplijn.Zichtbaar(c.Tekst);
        return (JsonNode)new JsonObject
        {
            ["cue_id"] = "c" + (i + 1).ToString("D4", CultureInfo.InvariantCulture),
            ["start_ms"] = van,
            ["end_ms"] = tot,
            ["source_text"] = bron is not null && bron.Count == doel.Count ? bron[i].Tekst : null,
            ["text"] = c.Tekst,
            ["cps"] = tot > van ? Math.Round(zichtbaar.Length * 1000.0 / (tot - van), 1) : null,
            ["lines"] = c.Tekst.Split('\n').Length,
        };
    })]);
}
