using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>
/// Correcties, meldingen en de overslaan-voorkeur per gebruiker (B03-075; BOUWPLAN F6.4.5 en F6.5.4 routes 2 tot en met 6 en 17).
/// <c>corrections</c> is alleen-toevoegen: triggers weigeren elk wissen en elke wijziging, behalve het pseudonimiseren van de
/// auteur bij een verwijderd account. Voorkeuren staan uitsluitend in <c>preferences</c> van segments.db, nooit in een
/// instelling van de server.
/// </summary>
internal sealed partial class SegmentsModule
{
    public const string GecorrigeerdEvent = "media.segment.corrected";
    public const string ReviewEvent = "media.segment.review_requested";

    internal static string[] Bewerkingen => ["confirm", "reject", "adjust", "add", "delete", "retype", "mark_protected", "unmark_protected"];
    internal static string[] Meldsoorten => ["wrong_start", "wrong_end", "not_a_segment", "missing", "skipped_content"];
    internal static string[] Voorkeurtypen => ["intro", "recap", "credits", "preview", "commercial"];
    internal static string[] Voorkeuracties => ["ask", "skip", "none", "default"];

    // Een kinderprofiel mag alleen kiezen voor vragen, niets tonen of de standaard (F6.7): nooit automatisch overslaan.
    internal static string[] KindVoorkeuracties => ["ask", "none", "default"];

    private const string CorrectieSchema = """
        CREATE TABLE corrections(id TEXT PRIMARY KEY, item TEXT NOT NULL, volgnr INTEGER NOT NULL, op TEXT NOT NULL, doel TEXT,
            voor TEXT NOT NULL, na TEXT NOT NULL, auteur TEXT NOT NULL, notitie TEXT, gemaakt INTEGER NOT NULL, UNIQUE(item, volgnr));
        CREATE TRIGGER corrections_nooit_wissen BEFORE DELETE ON corrections BEGIN SELECT RAISE(ABORT, 'corrections_append_only'); END;
        CREATE TRIGGER corrections_alleen_pseudoniem BEFORE UPDATE ON corrections
            WHEN NEW.id IS NOT OLD.id OR NEW.item IS NOT OLD.item OR NEW.volgnr IS NOT OLD.volgnr OR NEW.op IS NOT OLD.op
                OR NEW.doel IS NOT OLD.doel OR NEW.voor IS NOT OLD.voor OR NEW.na IS NOT OLD.na OR NEW.notitie IS NOT OLD.notitie
                OR NEW.gemaakt IS NOT OLD.gemaakt OR substr(NEW.auteur, 1, 8) <> 'deleted:'
            BEGIN SELECT RAISE(ABORT, 'corrections_append_only'); END;
        CREATE TABLE reports(id TEXT PRIMARY KEY, gebruiker TEXT NOT NULL, item TEXT NOT NULL, serie TEXT NOT NULL, soort TEXT NOT NULL,
            segment TEXT, positie REAL NOT NULL, gemaakt INTEGER NOT NULL, afgehandeld INTEGER);
        CREATE INDEX reports_gebruiker ON reports(gebruiker, gemaakt);
        CREATE INDEX reports_item ON reports(item);
        CREATE TABLE preferences(gebruiker TEXT PRIMARY KEY, acties TEXT NOT NULL, bijgewerkt INTEGER NOT NULL);
        CREATE TABLE reviewmelding(serie TEXT PRIMARY KEY, tijd INTEGER NOT NULL);
        """;

    /// <summary>Een gecontroleerd correctieverzoek (route 2); tijden in ticks.</summary>
    internal sealed record Correctieverzoek(string Op, Guid? SegmentId, MediaSegmentType? Type, long? Start, long? Einde, string? Notitie);

    /// <summary>Eén regel uit het correctielog (route 4).</summary>
    internal sealed record Correctieregel(Guid Id, long Volgnr, string Op, Guid? Doel, SegmentItem Voor, SegmentItem Na, string Auteur, string? Notitie, DateTimeOffset Gemaakt, Guid? OngedaanDoor);

    /// <summary>Een open punt voor de reviewlijst (route 6).</summary>
    internal sealed record Reviewpunt(Guid ItemId, Guid? Serie, int? Seizoen, int? Aflevering, string Reden, string Samenvatting, DateTimeOffset? Gemaakt);

    /// <summary>De versie van het segmentobject van één item: If-Match van routes 2 en 3 en ETag van de kandidaatweergave.</summary>
    internal static string ItemEtag(SegmentItem item) => "\"" + SegmentGegevens.Hash(Schrijf(item)) + "\"";

    internal static string TypeNaam(MediaSegmentType type) => type == MediaSegmentType.Outro ? "credits" : type.ToString().ToLowerInvariant();

    internal static MediaSegmentType? TypeUitNaam(string? naam) => naam is null ? null : TypeVan(naam);

    /// <summary>Het stabiele ID van een segment in de weergave (route 1): item, type en grenzen.</summary>
    internal static Guid SegmentId(Guid item, Tijdvak s) => Guid.ParseExact(SegmentGegevens.Hash(FormattableString.Invariant($"{item:N}/{TypeNaam(s.Type)}/{s.Start}/{s.Einde}"))[..32], "N");

    private static bool Menselijk(Tijdvak t) => t.Bron is "manual" or "confirmed";

    private static bool Raakt(long a0, long a1, long b0, long b1) => Math.Min(a1, b1) > Math.Max(a0, b0);

    private static string Auteur(Guid gebruiker) => gebruiker.ToString("N");

    private string AuteurPseudoniem(Guid gebruiker) => "deleted:" + _geheimen.OpaakId("segments-author", Auteur(gebruiker));

    /// <summary>De pseudoniem-ID van een account als actor van een event; PrivacyService vervangt hem bij UserDeleted.</summary>
    internal string Actor(Guid gebruiker) => _geheimen.AccountPseudoniem(gebruiker);

    /// <summary>
    /// Route 2: past één bewerking toe als één transactie. Verouderde ETag = 412 en niets gewijzigd. De publicatiewens van dit
    /// item wordt bijgewerkt (afstemmen=1); de gerichte publicatie onder de eigen provider-ID doet de segmentdienst daarna.
    /// </summary>
    internal (Guid CorrectieId, SegmentItem Item, Doorgifte Doorgifte) Corrigeer(Guid itemId, Correctieverzoek verzoek, string ifMatch, Guid auteur, DateTimeOffset nu, bool variant = false,
        Func<SegmentItem, Audio.AudioAflevering?>? audio = null) => Db.Transactioneel(v =>
    {
        var item = Vind(v, itemId) ?? throw Fouten.Conflict("analysis_pending");
        if (!string.Equals(ifMatch, ItemEtag(item), StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(ItemEtag(item));
        }

        var nieuw = PasToe(item, verzoek);
        // BG-33b: een aflevering telt pas voor de QC-steekproef als elk vak door een mens is gezet of bevestigd.
        nieuw = nieuw with { Bevestigd = item.Bevestigd || nieuw.Kandidaten.All(Menselijk) };
        nieuw.Controleer();
        if (!nieuw.Veilig(nieuw.Kandidaten.Where(Menselijk)))
        {
            throw Fouten.Validatie(("segments", "segment_rule", "Een vak schendt de lengtegrens of raakt een beschermde scène."));
        }

        var id = VoegCorrectieToe(v, itemId, verzoek.Op, null, item, nieuw, auteur, verzoek.Notitie, nu);
        // Een correctie handelt de open meldingen en voorstellen van dit item af (bewaartermijn loopt vanaf nu).
        RuimMeldingen(v, nu, _schakelaars.Meldingen.BewaarDagen);
        JlDatabase.Voer(v, "UPDATE reports SET afgehandeld=$nu WHERE item=$i AND afgehandeld IS NULL", ("$nu", nu.ToUnixTimeSeconds()), ("$i", Id(itemId)));
        JlDatabase.Voer(v, "DELETE FROM voorstellen WHERE item=$i", ("$i", Id(itemId)));
        // Alleen een editor leert het systeem: de nieuwe menselijke grens gaat (scope variant) naar de andere leden van de variant.
        var referentie = nieuw.Kandidaten.Except(item.Kandidaten).Where(Menselijk).ToArray();
        var doorgifte = variant && referentie.Length == 1 ? GeefDoor(v, nieuw, referentie[0], nu, audio)
            : new Doorgifte(variant ? DoorgeefModus : "off", 0, 0, 0);
        return (id, nieuw, doorgifte);
    });

    /// <summary>
    /// Route 3: herstelt exact de versie van vóór de correctie (vakken, afwijzingen, beschermde scènes en bevestiging). Een
    /// latere correctie die nog geldt, of een eerdere herstelactie op dezelfde correctie, geeft 409 <c>later_correction_exists</c>.
    /// </summary>
    internal (Guid CorrectieId, SegmentItem Item) MaakOngedaan(Guid itemId, Guid correctieId, string ifMatch, Guid auteur, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var item = Vind(v, itemId) ?? throw Fouten.NietGevonden();
        if (!string.Equals(ifMatch, ItemEtag(item), StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(ItemEtag(item));
        }

        var log = Log(v, itemId);
        var doel = log.FirstOrDefault(r => r.Id == correctieId) ?? throw Fouten.NietGevonden();
        if (doel.Op == "undo")
        {
            throw Fouten.Validatie(("correction_id", "not_undoable", "Een herstelactie zelf kan niet ongedaan worden gemaakt."));
        }

        var ongedaan = log.Where(r => r.Op == "undo").Select(r => r.Doel).ToHashSet();
        if (ongedaan.Contains(doel.Id) || log.Any(r => r.Volgnr > doel.Volgnr && r.Op != "undo" && !ongedaan.Contains(r.Id)))
        {
            throw Fouten.Conflict("later_correction_exists");
        }

        var hersteld = item with
        {
            Kandidaten = doel.Voor.Kandidaten, Afgewezen = doel.Voor.Afgewezen, Beschermd = doel.Voor.Beschermd, Bevestigd = doel.Voor.Bevestigd,
        };
        hersteld.Controleer();
        var id = VoegCorrectieToe(v, itemId, "undo", correctieId, item, hersteld, auteur, null, nu);
        return (id, hersteld);
    });

    private static Guid VoegCorrectieToe(SqliteConnection v, Guid itemId, string op, Guid? doel, SegmentItem voor, SegmentItem na, Guid auteur, string? notitie, DateTimeOffset nu)
    {
        SchrijfItem(v, na);
        ZetDoel(v, na);
        Verschuif(v);
        var id = Guid.NewGuid();
        JlDatabase.Voer(v, """
            INSERT INTO corrections(id,item,volgnr,op,doel,voor,na,auteur,notitie,gemaakt)
            VALUES($id,$i,(SELECT coalesce(max(volgnr),0)+1 FROM corrections WHERE item=$i),$op,$doel,$voor,$na,$a,$n,$t)
            """, ("$id", Id(id)), ("$i", Id(itemId)), ("$op", op), ("$doel", doel?.ToString("N")), ("$voor", Schrijf(voor)), ("$na", Schrijf(na)),
            ("$a", Auteur(auteur)), ("$n", notitie), ("$t", nu.ToUnixTimeSeconds()));
        return id;
    }

    /// <summary>De bewerking zelf (zonder opslag). Mens gaat voor afgeleid: een handmatig vak vervangt overlappende afgeleide vakken.</summary>
    internal static SegmentItem PasToe(SegmentItem item, Correctieverzoek verzoek)
    {
        Tijdvak Zoek() => verzoek.SegmentId is Guid sid
            ? item.Kandidaten.FirstOrDefault(k => SegmentId(item.ItemId, k) == sid) ?? throw Fouten.Validatie(("segment_id", "unknown_segment", "Dit segment hoort niet bij de huidige versie."))
            : throw Fouten.Validatie(("segment_id", "verplicht", "Deze bewerking vraagt een segment_id."));
        MediaSegmentType Type() => verzoek.Type ?? throw Fouten.Validatie(("type", "verplicht", "Deze bewerking vraagt een type."));
        (long Start, long Einde) Grenzen() => verzoek is { Start: long s, Einde: long e }
            ? (s, e) : throw Fouten.Validatie(("start_s", "verplicht", "Deze bewerking vraagt start_s en end_s."));
        SegmentItem Vervang(Tijdvak? oud, Tijdvak nieuw)
        {
            var rest = item.Kandidaten.Where(k => k != oud && (Menselijk(k) || !Raakt(k.Start, k.Einde, nieuw.Start, nieuw.Einde))).Append(nieuw);
            return item with { Kandidaten = rest.OrderBy(k => k.Start).ToArray() };
        }

        switch (verzoek.Op)
        {
            case "confirm":
                {
                    var s = Zoek();
                    return item with { Kandidaten = item.Kandidaten.Select(k => k == s ? s with { Bron = "confirmed", Zekerheid = 1 } : k).ToArray() };
                }

            case "reject":
                {
                    // Afwijzen onthoudt het vak: een volgende analyse brengt het niet terug (IsAfgewezen).
                    var s = Zoek();
                    return item with { Kandidaten = item.Kandidaten.Where(k => k != s).ToArray(), Afgewezen = [.. item.Afgewezen ?? [], s] };
                }

            case "delete":
                {
                    var s = Zoek();
                    return item with { Kandidaten = item.Kandidaten.Where(k => k != s).ToArray() };
                }

            case "adjust":
                {
                    var s = Zoek();
                    var (start, einde) = Grenzen();
                    return Vervang(s, new Tijdvak(verzoek.Type ?? s.Type, start, einde, "manual", 1));
                }

            case "add":
                {
                    var (start, einde) = Grenzen();
                    return Vervang(null, new Tijdvak(Type(), start, einde, "manual", 1));
                }

            case "retype":
                {
                    var s = Zoek();
                    return Vervang(s, s with { Type = Type(), Bron = "manual", Zekerheid = 1 });
                }

            case "mark_protected":
                {
                    var (start, einde) = Grenzen();
                    if (item.Kandidaten.Any(k => Menselijk(k) && k.Type != MediaSegmentType.Preview && Raakt(k.Start, k.Einde, start, einde)))
                    {
                        throw Fouten.Validatie(("segments", "protected_overlap", "Een handmatig vak raakt deze scène; pas dat vak eerst aan."));
                    }

                    // Een beschermde scène wordt nooit overgeslagen: afgeleide vakken die haar raken vervallen (behalve een preview).
                    return item with
                    {
                        Kandidaten = item.Kandidaten.Where(k => k.Type == MediaSegmentType.Preview || !Raakt(k.Start, k.Einde, start, einde)).ToArray(),
                        Beschermd = [.. item.Beschermd ?? [], [start, einde]],
                    };
                }

            case "unmark_protected":
                {
                    var (start, einde) = Grenzen();
                    var beschermd = item.Beschermd ?? [];
                    if (!beschermd.Any(b => b[0] == start && b[1] == einde))
                    {
                        throw Fouten.Validatie(("start_s", "unknown_protected", "Er is geen beschermde scène met precies deze grenzen."));
                    }

                    var over = beschermd.Where(b => b[0] != start || b[1] != einde).ToArray();
                    return item with { Beschermd = over.Length > 0 ? over : null };
                }

            default:
                throw Fouten.Validatie(("op", "invalid_op", "Onbekende bewerking."));
        }
    }

    /// <summary>Het volledige correctielog van één item, oudste eerst.</summary>
    internal IReadOnlyList<Correctieregel> Log(Guid itemId) => Db.Met(v => Log(v, itemId));

    private static List<Correctieregel> Log(SqliteConnection v, Guid itemId)
    {
        var regels = JlDatabase.Rijen(v, "SELECT id,volgnr,op,doel,voor,na,auteur,notitie,gemaakt FROM corrections WHERE item=$i ORDER BY volgnr", ("$i", Id(itemId)))
            .Select(r => new Correctieregel(Guid.Parse((string)r[0]!), (long)r[1]!, (string)r[2]!, r[3] is string d ? Guid.Parse(d) : null,
                Lees<SegmentItem>(r[4]), Lees<SegmentItem>(r[5]), (string)r[6]!, (string?)r[7], DateTimeOffset.FromUnixTimeSeconds((long)r[8]!), null)).ToList();
        var door = regels.Where(r => r.Op == "undo" && r.Doel.HasValue).ToDictionary(r => r.Doel!.Value, r => r.Id);
        return regels.Select(r => r with { OngedaanDoor = door.TryGetValue(r.Id, out var o) ? o : null }).ToList();
    }

    /// <summary>
    /// Route 5: legt een melding vast zonder een segment te wijzigen. Meer dan <paramref name="perDag"/> in 24 uur: 429 met
    /// Retry-After tot de oudste uit het venster valt. Ruimt eerst verlopen meldingen op (afgehandeld + termijn; open hooguit 180 dagen).
    /// Geeft de melding-ID en of er (hooguit één keer per serie per uur) een reviewevent mag volgen.
    /// </summary>
    internal (Guid Id, bool Melden) Meld(Guid gebruiker, Guid itemId, Guid serie, string soort, Guid? segment, double positie, int perDag, int bewaarDagen, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var t = nu.ToUnixTimeSeconds();
        RuimMeldingen(v, nu, bewaarDagen);
        var venster = JlDatabase.Rijen(v, "SELECT count(*), min(gemaakt) FROM reports WHERE gebruiker=$g AND gemaakt > $van",
            ("$g", Auteur(gebruiker)), ("$van", t - 86400)).Single();
        if ((long)venster[0]! >= perDag)
        {
            var oudste = venster[1] as long? ?? t;
            throw Fouten.TeVeelVerzoeken((int)Math.Max(1, oudste + 86400 - t));
        }

        var id = Guid.NewGuid();
        JlDatabase.Voer(v, "INSERT INTO reports(id,gebruiker,item,serie,soort,segment,positie,gemaakt) VALUES($id,$g,$i,$s,$k,$seg,$p,$t)",
            ("$id", Id(id)), ("$g", Auteur(gebruiker)), ("$i", Id(itemId)), ("$s", Id(serie)), ("$k", soort), ("$seg", segment?.ToString("N")),
            ("$p", positie), ("$t", t));
        var vorige = JlDatabase.Scalar(v, "SELECT tijd FROM reviewmelding WHERE serie=$s", ("$s", Id(serie))) as long?;
        var melden = vorige is null || vorige <= t - 3600;
        if (melden)
        {
            JlDatabase.Voer(v, "INSERT INTO reviewmelding(serie,tijd) VALUES($s,$t) ON CONFLICT(serie) DO UPDATE SET tijd=excluded.tijd", ("$s", Id(serie)), ("$t", t));
        }

        return (id, melden);
    });

    /// <summary>Het gebundelde reviewevent van een serie (F6.5.5): alleen aantallen per reden, geen titels of namen.</summary>
    internal void MeldReview(Guid serie, Guid actor)
    {
        var redenen = new JsonObject { ["report"] = (int)Db.Met(v => JlDatabase.Getal(v, "SELECT count(*) FROM reports WHERE serie=$s AND afgehandeld IS NULL", ("$s", Id(serie)))) };
        foreach (var reden in Selectie(null, serie).SelectMany(Redenen).GroupBy(r => r, StringComparer.Ordinal))
        {
            redenen[reden.Key] = reden.Count();
        }

        Meld(ReviewEvent, "media_series", Opaak("series", serie), new JsonObject
        {
            ["count"] = redenen.Sum(r => r.Value!.GetValue<int>()), ["reasons"] = redenen,
        }, Actor(actor));
    }

    /// <summary>Route 6: open punten per item (redenen uit de analyse en open meldingen). Zichtbaarheid filtert de route.</summary>
    internal IReadOnlyList<Reviewpunt> Review(Guid? bibliotheek, Guid? serie, DateTimeOffset nu) => Db.Met(v =>
    {
        RuimMeldingen(v, nu, _schakelaars.Meldingen.BewaarDagen);
        var items = Selectie(v, bibliotheek, serie);
        var punten = items.SelectMany(i => Redenen(i).Select(r => new Reviewpunt(i.ItemId, i.Serie, i.Seizoen, i.Aflevering, r, r, null))).ToList();
        // Doorgegeven grenzen als voorstel en botsingen met menselijk werk (F6.3.7).
        foreach (var i in items)
        {
            foreach (var groep in Voorstellen(v, i.ItemId).GroupBy(p => p.Soort))
            {
                punten.Add(new Reviewpunt(i.ItemId, i.Serie, i.Seizoen, i.Aflevering, groep.Key,
                    groep.Count().ToString(CultureInfo.InvariantCulture) + (groep.Key == "conflict" ? " botsing(en) met menselijk werk" : " voorstel(len) uit een bevestigde grens"),
                    groep.Min(p => p.Gemaakt)));
            }
        }

        var perItem = items.ToDictionary(i => i.ItemId);
        foreach (var r in JlDatabase.Rijen(v, "SELECT item, serie, count(*), min(gemaakt) FROM reports WHERE afgehandeld IS NULL AND ($s IS NULL OR serie=$s) GROUP BY item, serie ORDER BY item",
            ("$s", serie?.ToString("N"))))
        {
            var id = Guid.Parse((string)r[0]!);
            var bekend = perItem.GetValueOrDefault(id);
            if (bibliotheek.HasValue && bekend is null)
            {
                continue; // zonder analyse is de bibliotheek van het item hier niet bekend
            }

            var s = Guid.Parse((string)r[1]!);
            punten.Add(new Reviewpunt(id, bekend?.Serie ?? (s == id ? null : s), bekend?.Seizoen, bekend?.Aflevering, "report",
                ((long)r[2]!).ToString(CultureInfo.InvariantCulture) + " melding(en)", DateTimeOffset.FromUnixTimeSeconds((long)r[3]!)));
        }

        return punten.OrderBy(p => p.ItemId).ThenBy(p => p.Reden, StringComparer.Ordinal).ToList();
    });

    /// <summary>Route 17: de voorkeur van precies deze gebruiker; zonder rij overal <c>default</c>.</summary>
    internal (JsonObject Acties, DateTimeOffset? Bijgewerkt, string Etag) Voorkeur(Guid gebruiker) => Db.Met(v => Voorkeur(v, gebruiker));

    private static (JsonObject Acties, DateTimeOffset? Bijgewerkt, string Etag) Voorkeur(SqliteConnection v, Guid gebruiker)
    {
        var rij = JlDatabase.Rijen(v, "SELECT acties, bijgewerkt FROM preferences WHERE gebruiker=$g", ("$g", Auteur(gebruiker))).SingleOrDefault();
        var acties = rij is null ? StandaardVoorkeur() : JsonNode.Parse((string)rij[0]!)!.AsObject();
        var bijgewerkt = rij is null ? (DateTimeOffset?)null : DateTimeOffset.FromUnixTimeSeconds((long)rij[1]!);
        return (acties, bijgewerkt, "\"" + SegmentGegevens.Hash(acties.ToJsonString() + "/" + (rij?[1] ?? 0L))[..32] + "\"");
    }

    internal static JsonObject StandaardVoorkeur() => new(Voorkeurtypen.Select(t => KeyValuePair.Create(t, (JsonNode?)"default")));

    internal (JsonObject Acties, DateTimeOffset? Bijgewerkt, string Etag) ZetVoorkeur(Guid gebruiker, JsonObject acties, string ifMatch, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var huidig = Voorkeur(v, gebruiker);
        if (!string.Equals(ifMatch, huidig.Etag, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(huidig.Etag);
        }

        // Elke seconde een nieuwe ETag: twee schrijvers binnen dezelfde seconde botsen via de bijgewerkt-teller.
        var tijd = Math.Max(nu.ToUnixTimeSeconds(), (huidig.Bijgewerkt?.ToUnixTimeSeconds() ?? 0) + 1);
        JlDatabase.Voer(v, "INSERT INTO preferences(gebruiker,acties,bijgewerkt) VALUES($g,$a,$t) ON CONFLICT(gebruiker) DO UPDATE SET acties=excluded.acties, bijgewerkt=excluded.bijgewerkt",
            ("$g", Auteur(gebruiker)), ("$a", acties.ToJsonString()), ("$t", tijd));
        return Voorkeur(v, gebruiker);
    });

    /// <summary>UserDeleted (F6.4.5): auteur in corrections wordt een pseudoniem, meldingen en voorkeuren gaan weg, ook in de .bak-kopieën.</summary>
    private int VerwijderCorrectiegegevens(SqliteConnection v, Guid gebruiker)
    {
        var account = Auteur(gebruiker);
        var pseudoniem = AuteurPseudoniem(gebruiker).Replace("'", "''", StringComparison.Ordinal);
        var opdrachten = new (string Tabel, string Sql)[]
        {
            ("corrections", "UPDATE corrections SET auteur='" + pseudoniem + "' WHERE auteur=$g"),
            ("reports", "DELETE FROM reports WHERE gebruiker=$g"),
            ("preferences", "DELETE FROM preferences WHERE gebruiker=$g"),
        };
        var aantal = 0;
        foreach (var (tabel, sql) in opdrachten)
        {
            Db.OntkoppelInKopieen(tabel, sql, account);
            aantal += JlDatabase.Voer(v, sql, ("$g", account));
        }

        return aantal;
    }

    private static long TelCorrectiegegevens(SqliteConnection v, Guid gebruiker) => JlDatabase.Getal(v, """
        SELECT (SELECT count(*) FROM corrections WHERE auteur=$g) + (SELECT count(*) FROM reports WHERE gebruiker=$g)
             + (SELECT count(*) FROM preferences WHERE gebruiker=$g)
        """, ("$g", Auteur(gebruiker)));
}
