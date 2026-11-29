using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>Een bibliotheekitem zoals F2 het herkent: ID, presentatiesleutel en gesorteerde provider-ID's (<c>Tmdb=1;Imdb=tt2</c>).</summary>
internal sealed record ItemRef(Guid Id, string? Presentatie, string Providers);

/// <summary>Eén feedbackregel van een gebruiker (B03-035).</summary>
internal sealed record Feedback(string Id, Guid Item, string Soort, string Bereik, string Genre, DateTimeOffset Gemaakt);

/// <summary>
/// F2-3 (B03-033): eigen opslag <c>recommendations.db</c> onder <c>jelly-leon/recommendations/</c>. Schrijft nooit in
/// Jellyfin-tabellen, kijkgegevens, afspeellijsten, collecties, NFO's of media: alleen in dit bestand, de eigen
/// exports en de eigen antwoordcache. De enige schrijfactie daarbuiten is <see cref="ProviderOrderService"/>.
/// </summary>
internal sealed partial class RecommendationsModule : ModuleBasis
{
    public const string ModuleSlug = "recommendations";
    public const string DegradedEvent = "media.recommender.degraded";
    internal const int SchemaVersie = 4;

    // Alleen voorwaartse migraties; elke nieuwe versie een nieuwe regel met bijbehorende forward-schematest.
    internal static readonly string[] Migraties =
    [
        """
        CREATE TABLE rec_model_meta(sleutel TEXT PRIMARY KEY, waarde TEXT NOT NULL);
        INSERT INTO rec_model_meta VALUES('schema_version', '1');
        CREATE TABLE rec_user_settings(gebruiker TEXT PRIMARY KEY, inhoud TEXT NOT NULL, gewijzigd INTEGER NOT NULL);
        CREATE TABLE rec_feedback(gebruiker TEXT NOT NULL, item TEXT NOT NULL, soort TEXT NOT NULL, presentatie TEXT,
            providers TEXT NOT NULL, gemaakt INTEGER NOT NULL, wees_sinds INTEGER, PRIMARY KEY(gebruiker, item, soort));
        CREATE TABLE rec_onboarding(gebruiker TEXT NOT NULL, soort TEXT NOT NULL, waarde TEXT NOT NULL, presentatie TEXT,
            providers TEXT NOT NULL, gemaakt INTEGER NOT NULL, wees_sinds INTEGER, PRIMARY KEY(gebruiker, soort, waarde));
        CREATE TABLE rec_interaction(gebruiker TEXT NOT NULL, item TEXT NOT NULL, tijd INTEGER NOT NULL, fractie INTEGER NOT NULL, reden TEXT NOT NULL);
        CREATE TABLE rec_config_backup(bibliotheek TEXT NOT NULL, type TEXT NOT NULL, opties TEXT, gemaakt INTEGER NOT NULL, PRIMARY KEY(bibliotheek, type));
        CREATE TABLE rec_status(id INTEGER PRIMARY KEY CHECK(id = 1), orphan_surge INTEGER);
        INSERT INTO rec_status VALUES(1, NULL);
        """,
        // B03-034: nachtelijke momentopname van wat opt-in-delers keken (alleen volwassenen; niet in een export).
        """
        CREATE TABLE rec_household(gebruiker TEXT NOT NULL, item TEXT NOT NULL, PRIMARY KEY(gebruiker, item));
        UPDATE rec_model_meta SET waarde='2' WHERE sleutel='schema_version';
        """,
        // B03-035: feedback krijgt een eigen ID (DELETE /feedback/{id}) en een bereik (item, serie, collectie of genre).
        """
        CREATE TABLE rec_feedback_nieuw(id TEXT NOT NULL UNIQUE, gebruiker TEXT NOT NULL, item TEXT NOT NULL, soort TEXT NOT NULL,
            bereik TEXT NOT NULL DEFAULT 'item', genre TEXT NOT NULL DEFAULT '', presentatie TEXT, providers TEXT NOT NULL,
            gemaakt INTEGER NOT NULL, wees_sinds INTEGER, PRIMARY KEY(gebruiker, item, soort, bereik, genre));
        INSERT INTO rec_feedback_nieuw(id, gebruiker, item, soort, presentatie, providers, gemaakt, wees_sinds)
            SELECT lower(hex(randomblob(16))), gebruiker, item, soort, presentatie, providers, gemaakt, wees_sinds FROM rec_feedback;
        DROP TABLE rec_feedback;
        ALTER TABLE rec_feedback_nieuw RENAME TO rec_feedback;
        UPDATE rec_model_meta SET waarde='3' WHERE sleutel='schema_version';
        """,
        // B03-035: evaluatieruns, alleen aggregaten (geen gebruikers-ID's of items).
        """
        CREATE TABLE rec_eval_run(id TEXT PRIMARY KEY, dataset TEXT NOT NULL, aangevraagd INTEGER NOT NULL, klaar INTEGER,
            staat TEXT NOT NULL, gebruikers INTEGER, ndcg10 REAL, recall10 REAL, baseline_ndcg10 REAL, claim TEXT);
        UPDATE rec_model_meta SET waarde='4' WHERE sleutel='schema_version';
        """,
    ];

    // Tabellen met een gebruikers-GUID: wissen bij vergeten en bij UserDeleted.
    private static readonly string[] _gebruikersTabellen = ["rec_user_settings", "rec_feedback", "rec_onboarding", "rec_interaction", "rec_household"];
    private readonly JlPaths _paden;
    private readonly SecretStore _geheimen;
    private readonly Core.Outbox.Outbox _outbox;
    private readonly InternalWriteScope _bestanden;

    public RecommendationsModule(JlPaths paden, SecretStore geheimen, Core.Outbox.Outbox outbox)
        : base(paden, ModuleSlug, 365, Migraties, geheimen,
            [
                // rec_interaction en rec_household ontbreken bewust: de beheerexport bevat nooit kijkgedrag. rec_model_meta en
                // rec_status bevatten geen persoonsgegevens en blijven bij wissen staan (anders werkt de stroomonderbreker niet meer).
                new("rec_user_settings", "gebruiker", "inhoud", "gewijzigd"),
                new("rec_feedback", "id", "gebruiker", "item", "soort", "bereik", "genre", "presentatie", "providers", "gemaakt", "wees_sinds"),
                new("rec_onboarding", "gebruiker", "soort", "waarde", "presentatie", "providers", "gemaakt", "wees_sinds"),
                new("rec_config_backup", "bibliotheek", "type", "opties", "gemaakt"),
            ],
            zonderExportWissen: ["rec_interaction", "rec_household"])
    {
        _paden = paden;
        _geheimen = geheimen;
        _outbox = outbox;
        _bestanden = new InternalWriteScope(paden);
    }

    public override string Naam => "Aanbevelingen";

    public override IReadOnlyList<string> ItemTypes => ["recommender_status", "recommender_evaluation"];

    public override IReadOnlyList<string> EventTypes => [RebuiltEvent, DegradedEvent, RecoveredEvent, EvaluatedEvent, ExportedEvent];

    public override IReadOnlyList<string> JobTypes => [];

    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens =>
    [
        new(ModuleSlug, "rec_user_settings", "account-ID met voorkeuren en opt-ins", "aanbevelingen afstemmen", "tot wijziging", "wissen; ook in pre-migratiekopieën"),
        new(ModuleSlug, "rec_feedback", "account-ID met item en soort feedback", "niet-interessant en duim respecteren", "tot ongedaan maken", "wissen; ook in pre-migratiekopieën"),
        new(ModuleSlug, "rec_onboarding", "account-ID met gekozen genres en titels", "koude start", "tot wijziging", "wissen; ook in pre-migratiekopieën"),
        new(ModuleSlug, "rec_interaction", "account-ID met item, tijdstip en fractie (optionele log, standaard uit)", "leren van kijkgedrag", "365 dagen", "wissen; nooit in een export"),
        new(ModuleSlug, "rec_household", "account-ID met bekeken items van volwassenen met opt-in (nachtelijke momentopname)", "huishoudsignalen met k-anonimiteit", "tot de volgende nacht of opt-out", "wissen; nooit in een export; weg zodra huishoudsignalen uit staan"),
        new(ModuleSlug, "antwoordcache", "account-ID met ranglijst", "snelle thuisrij", "cache", "bestand wissen"),
        new(ModuleSlug, "backups", "kopieën en exports met bovenstaande gegevens", "herstel", "hooguit 3 kopieën en 30 dagen", "verdwijnen uiterlijk na 30 dagen of direct via copies/purge"),
    ];

    /// <summary>De map met de exports (consistente kopieën met manifest).</summary>
    internal string BackupDir => Path.Combine(_paden.ModuleDir(ModuleSlug), "backups");

    /// <summary>Het cachebestand met de ranglijst van één gebruiker (ondoorzichtige naam, geen account-ID).</summary>
    internal string CachePad(Guid gebruiker) =>
        Path.Combine(_paden.CacheRoot, ModuleSlug, _geheimen.OpaakId("rec-cache", gebruiker.ToString("N")) + ".json");

    internal static string Id(Guid id) => id.ToString("N");

    /// <summary>Connector (A-HUB): het geaggregeerde statusobject en de laatste 20 evaluatieruns (alleen aggregaten).</summary>
    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => type == "recommender_status"
        ? [Statusobject(nu, voorHub: true)]
        : Evaluaties(20, voorHub: true).Select(e => { e["observed_at"] = Core.Outbox.Outbox.Iso(nu); return e; }).ToList();

    /// <summary>"Vergeten" en UserDeleted: alleen F2-gegevens van deze gebruiker, ook in kopieën en de cache.</summary>
    public override int VerwijderGebruiker(Guid gebruiker) => Vergeet(gebruiker).Values.Sum();

    public IReadOnlyDictionary<string, int> Vergeet(Guid gebruiker)
    {
        var aantallen = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (Db.Bestaat)
        {
            // Zoals Devices en Quality: ook in kopieën, en een beheerexport met het pseudoniem van deze gebruiker verdwijnt.
            // Eén transactie per tabel; een onderbroken vergeten maakt een herhaling gewoon af.
            foreach (var tabel in _gebruikersTabellen)
            {
                aantallen[tabel] = Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, tabel, "DELETE FROM " + tabel + " WHERE gebruiker=$g");
            }
        }

        lock (_feedbackTempo)
        {
            _feedbackTempo.Remove(gebruiker);
        }

        var cache = CachePad(gebruiker);
        aantallen["antwoordcache"] = File.Exists(cache) ? 1 : 0;
        if (File.Exists(cache))
        {
            _bestanden.Verwijder(cache);
        }

        return aantallen;
    }

    public override int TelGebruiker(Guid gebruiker) =>
        (File.Exists(CachePad(gebruiker)) ? 1 : 0) + (!Db.Bestaat ? 0 : (int)Db.Met(v => _gebruikersTabellen.Sum(t =>
            JlDatabase.Getal(v, "SELECT COUNT(*) FROM " + t + " WHERE gebruiker=$g", ("$g", Id(gebruiker))))));

    public override JsonObject Status(DateTimeOffset nu) => Db.Met(v =>
    {
        var piek = JlDatabase.Scalar(v, "SELECT orphan_surge FROM rec_status WHERE id=1") as long? > 0;
        var wezen = JlDatabase.Getal(v, "SELECT (SELECT COUNT(*) FROM rec_feedback WHERE wees_sinds IS NOT NULL) + (SELECT COUNT(*) FROM rec_onboarding WHERE wees_sinds IS NOT NULL)");
        return new JsonObject
        {
            ["module"] = ModuleSlug,
            ["bewaar_dagen"] = BewaarDagen(),
            ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
            ["schema_version"] = JlDatabase.Getal(v, "PRAGMA user_version") - 1,
            ["health"] = piek ? "degraded" : "healthy",
            ["reason"] = piek ? "orphan_surge" : "ok",
            ["orphans"] = wezen,
            ["copies"] = Db.Kopieen().Count,
            ["exports"] = Exports().Count,
            ["provider_order_backups"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM rec_config_backup"),
        };
    });

    /// <summary>
    /// Koppelt feedback en onboardingtitels opnieuw aan na ItemRemoved/ItemAdded (zelfde provider-ID's of
    /// presentatiesleutel, alleen bij één passend item) en markeert wezen. Wist nooit iets. Raken in één scan meer
    /// dan 5 % of meer dan 50 items tegelijk wees, dan markeert F2 niets, bevriest het en meldt <c>orphan_surge</c>.
    /// </summary>
    internal JsonObject Afstemmen(IReadOnlyCollection<ItemRef> bibliotheek, DateTimeOffset nu)
    {
        var aanwezig = bibliotheek.ToDictionary(i => Id(i.Id), StringComparer.Ordinal);
        var opProvider = Uniek(bibliotheek.Where(i => i.Providers.Length > 0).GroupBy(i => i.Providers, StringComparer.Ordinal));
        var opPresentatie = Uniek(bibliotheek.Where(i => !string.IsNullOrEmpty(i.Presentatie)).GroupBy(i => i.Presentatie!, StringComparer.Ordinal));
        var (gekoppeld, wezen, hersteld, piek) = Db.Transactioneel(v =>
        {
            var verwijzingen = Verwijzingen(v);
            var gekoppeld = 0;
            var vermist = new List<(string Item, string? Presentatie, string Providers)>();
            foreach (var (item, presentatie, providers) in verwijzingen)
            {
                if (aanwezig.ContainsKey(item))
                {
                    continue;
                }

                var nieuw = (providers.Length > 0 && opProvider.TryGetValue(providers, out var p) ? p : null)
                    ?? (!string.IsNullOrEmpty(presentatie) && opPresentatie.TryGetValue(presentatie, out var q) ? q : null);
                if (nieuw is null)
                {
                    vermist.Add((item, presentatie, providers));
                    continue;
                }

                // Bestaat dezelfde feedback al op het nieuwe item, dan blijft de oude rij als wees staan (nooit wissen).
                gekoppeld += JlDatabase.Voer(v, "UPDATE OR IGNORE rec_feedback SET item=$n, wees_sinds=NULL WHERE item=$o", ("$n", Id(nieuw.Id)), ("$o", item));
                gekoppeld += JlDatabase.Voer(v, "UPDATE OR IGNORE rec_onboarding SET waarde=$n, wees_sinds=NULL WHERE soort='titel' AND waarde=$o", ("$n", Id(nieuw.Id)), ("$o", item));
            }

            var hersteld = JlDatabase.Voer(v, "UPDATE rec_feedback SET wees_sinds=NULL WHERE wees_sinds IS NOT NULL AND item IN (SELECT value FROM json_each($a))", ("$a", JsonLijst(aanwezig.Keys)))
                + JlDatabase.Voer(v, "UPDATE rec_onboarding SET wees_sinds=NULL WHERE wees_sinds IS NOT NULL AND soort='titel' AND waarde IN (SELECT value FROM json_each($a))", ("$a", JsonLijst(aanwezig.Keys)));
            var nieuwWees = vermist.Select(m => m.Item).Where(i => !IsWees(v, i)).ToArray();
            var stand = JlDatabase.Scalar(v, "SELECT orphan_surge FROM rec_status WHERE id=1") as long?;
            var bevestigd = stand == Bevestigd;
            if (!bevestigd && OrphanBreaker.MoetBevriezen(verwijzingen.Count, nieuwWees.Length))
            {
                JlDatabase.Voer(v, "UPDATE rec_status SET orphan_surge=COALESCE(orphan_surge, $nu) WHERE id=1", ("$nu", nu.ToUnixTimeSeconds()));
                return (gekoppeld, 0, hersteld, stand is null ? nieuwWees.Length : -1);
            }

            // Bevroren: pas verder na terugkeer van de items (niets meer vermist) of bevestiging door de beheerder.
            if (stand > 0 && vermist.Count > 0)
            {
                return (gekoppeld, 0, hersteld, -1);
            }

            JlDatabase.Voer(v, "UPDATE rec_status SET orphan_surge=NULL WHERE id=1");
            foreach (var item in nieuwWees)
            {
                JlDatabase.Voer(v, "UPDATE rec_feedback SET wees_sinds=$nu WHERE item=$i AND wees_sinds IS NULL", ("$nu", nu.ToUnixTimeSeconds()), ("$i", item));
                JlDatabase.Voer(v, "UPDATE rec_onboarding SET wees_sinds=$nu WHERE soort='titel' AND waarde=$i AND wees_sinds IS NULL", ("$nu", nu.ToUnixTimeSeconds()), ("$i", item));
            }

            return (gekoppeld, nieuwWees.Length, hersteld, 0);
        });
        // Alleen aantallen, geen titels of ID's (F2.4.5, F2.5.5); een overgang wordt één keer gemeld.
        MeldOvergang(nu, piek > 0 ? piek : null);

        return new JsonObject { ["reattached"] = gekoppeld, ["orphaned"] = wezen, ["restored"] = hersteld, ["frozen"] = piek != 0 };
    }

    /// <summary>Beheerder bevestigt na een orphan_surge: het opruimen en markeren gaat bij de volgende scan weer door.</summary>
    internal void BevestigWezen() => Db.Met(v => JlDatabase.Voer(v, "UPDATE rec_status SET orphan_surge=$b WHERE id=1 AND orphan_surge IS NOT NULL", ("$b", Bevestigd)));

    // Stand van rec_status.orphan_surge na bevestiging: de volgende scan markeert zonder stroomonderbreker.
    private const long Bevestigd = -1;

    private static Dictionary<string, ItemRef> Uniek(IEnumerable<IGrouping<string, ItemRef>> groepen) =>
        groepen.Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);

    private static string JsonLijst(IEnumerable<string> waarden) => new JsonArray(waarden.Select(w => (JsonNode)w).ToArray()).ToJsonString();

    private static bool IsWees(SqliteConnection v, string item) => JlDatabase.Getal(v,
        "SELECT EXISTS(SELECT 1 FROM rec_feedback WHERE item=$i AND wees_sinds IS NOT NULL) OR EXISTS(SELECT 1 FROM rec_onboarding WHERE soort='titel' AND waarde=$i AND wees_sinds IS NOT NULL)",
        ("$i", item)) != 0;

    private static List<(string Item, string? Presentatie, string Providers)> Verwijzingen(SqliteConnection v) =>
        JlDatabase.Rijen(v, "SELECT item, MAX(presentatie), MAX(providers) FROM (SELECT item, presentatie, providers FROM rec_feedback "
            + "UNION ALL SELECT waarde, presentatie, providers FROM rec_onboarding WHERE soort='titel') GROUP BY item ORDER BY item")
            .Select(r => ((string)r[0]!, r[1] as string, (string?)r[2] ?? string.Empty)).ToList();

    /// <summary>Legt feedback vast met de herkenning van het item (voor heraankoppelen). Raakt Jellyfin niet; dezelfde feedback twee keer blijft één rij.</summary>
    internal Feedback BewaarFeedback(Guid gebruiker, ItemRef item, string soort, DateTimeOffset nu, string bereik = "item", string genre = "") => Db.Met(v =>
    {
        JlDatabase.Voer(v,
            "INSERT INTO rec_feedback(id, gebruiker, item, soort, bereik, genre, presentatie, providers, gemaakt) VALUES($id, $g, $i, $s, $b, $ge, $p, $r, $nu) "
            + "ON CONFLICT(gebruiker, item, soort, bereik, genre) DO UPDATE SET presentatie=excluded.presentatie, providers=excluded.providers",
            ("$id", Id(Guid.NewGuid())), ("$g", Id(gebruiker)), ("$i", Id(item.Id)), ("$s", soort), ("$b", bereik), ("$ge", genre),
            ("$p", item.Presentatie), ("$r", item.Providers), ("$nu", nu.ToUnixTimeSeconds()));
        return LeesFeedback(v, "WHERE gebruiker=$g AND item=$i AND soort=$s AND bereik=$b AND genre=$ge",
            ("$g", Id(gebruiker)), ("$i", Id(item.Id)), ("$s", soort), ("$b", bereik), ("$ge", genre))[0];
    });

    /// <summary>Alleen de eigen feedback, op ID gesorteerd; <paramref name="na"/> is de cursor (laatste ID van de vorige pagina).</summary>
    internal IReadOnlyList<Feedback> EigenFeedback(Guid gebruiker, string? na = null, int limiet = int.MaxValue, bool zonderWezen = false) => Db.Met(v =>
        LeesFeedback(v, "WHERE gebruiker=$g AND id>$na" + (zonderWezen ? " AND wees_sinds IS NULL" : string.Empty) + " ORDER BY id LIMIT $n",
            ("$g", Id(gebruiker)), ("$na", na ?? string.Empty), ("$n", limiet)));

    /// <summary>Wist één eigen feedbackregel; die van een ander telt als onbestaand (0).</summary>
    internal int WisFeedback(Guid gebruiker, string id) => Db.Met(v =>
        JlDatabase.Voer(v, "DELETE FROM rec_feedback WHERE id=$id AND gebruiker=$g", ("$id", id), ("$g", Id(gebruiker))));

    private static List<Feedback> LeesFeedback(SqliteConnection v, string waar, params (string, object?)[] parameters) =>
        JlDatabase.Rijen(v, "SELECT id, item, soort, bereik, genre, gemaakt FROM rec_feedback " + waar, parameters)
            .Select(r => new Feedback((string)r[0]!, Guid.ParseExact((string)r[1]!, "N"), (string)r[2]!, (string)r[3]!, (string)r[4]!,
                DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[5], CultureInfo.InvariantCulture)))).ToList();

    /// <summary>Vervangt de onboardingkeuzes van één gebruiker in één transactie.</summary>
    internal void ZetOnboarding(Guid gebruiker, IReadOnlyList<string> genres, IReadOnlyList<ItemRef> titels, bool overgeslagen, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "DELETE FROM rec_onboarding WHERE gebruiker=$g", ("$g", Id(gebruiker)));
        var rijen = genres.Select(g => ("genre", g, (string?)null, string.Empty))
            .Concat(titels.Select(t => ("titel", Id(t.Id), t.Presentatie, t.Providers)))
            .Concat(overgeslagen ? [("skipped", "true", (string?)null, string.Empty)] : []);
        foreach (var (soort, waarde, presentatie, providers) in rijen)
        {
            JlDatabase.Voer(v, "INSERT OR IGNORE INTO rec_onboarding(gebruiker, soort, waarde, presentatie, providers, gemaakt) VALUES($g, $s, $w, $p, $r, $nu)",
                ("$g", Id(gebruiker)), ("$s", soort), ("$w", waarde), ("$p", presentatie), ("$r", providers), ("$nu", nu.ToUnixTimeSeconds()));
        }

        return 0;
    });

    /// <summary>De onboardingkeuzes van één gebruiker (titels zonder wezen).</summary>
    internal (string[] Genres, string[] Titels, bool Overgeslagen) LeesOnboarding(Guid gebruiker) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(v, "SELECT soort, waarde FROM rec_onboarding WHERE gebruiker=$g AND wees_sinds IS NULL ORDER BY soort, waarde", ("$g", Id(gebruiker)))
            .Select(r => ((string)r[0]!, (string)r[1]!)).ToList();
        return (rijen.Where(r => r.Item1 == "genre").Select(r => r.Item2).ToArray(),
            rijen.Where(r => r.Item1 == "titel").Select(r => r.Item2).ToArray(), rijen.Any(r => r.Item1 == "skipped"));
    });

    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _feedbackTempo = [];

    /// <summary>Hooguit 60 feedbackverzoeken per minuut per gebruiker (F2.5.1); alleen in het geheugen, zonder titels.</summary>
    internal bool FeedbackToegestaan(Guid gebruiker, DateTimeOffset nu)
    {
        lock (_feedbackTempo)
        {
            foreach (var oud in _feedbackTempo.Where(p => p.Value.All(t => nu - t >= TimeSpan.FromMinutes(1))).Select(p => p.Key).ToArray())
            {
                _feedbackTempo.Remove(oud);
            }

            if (!_feedbackTempo.TryGetValue(gebruiker, out var tijden))
            {
                _feedbackTempo[gebruiker] = tijden = new Queue<DateTimeOffset>();
            }

            while (tijden.Count > 0 && nu - tijden.Peek() >= TimeSpan.FromMinutes(1))
            {
                tijden.Dequeue();
            }

            if (tijden.Count >= 60)
            {
                return false;
            }

            tijden.Enqueue(nu);
            return true;
        }
    }

    /// <summary>Gooit de antwoordcache van één gebruiker weg (na feedback of onboarding).</summary>
    internal void VergeetCache(Guid gebruiker)
    {
        var cache = CachePad(gebruiker);
        if (File.Exists(cache))
        {
            _bestanden.Verwijder(cache);
        }
    }

    internal string? LeesOpties(Guid bibliotheek, string type, out bool bestaat)
    {
        var rij = Db.Met(v => JlDatabase.Rijen(v, "SELECT opties FROM rec_config_backup WHERE bibliotheek=$b AND type=$t",
            ("$b", Id(bibliotheek)), ("$t", type)).FirstOrDefault());
        bestaat = rij is not null;
        return rij?[0] as string;
    }

    /// <summary>Bewaart de vorige TypeOptions (null = ontbrak) vóór de eerste "Zet bovenaan"; een latere klik overschrijft niet.</summary>
    internal void BewaarOpties(Guid bibliotheek, string type, string? opties, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(v,
        "INSERT OR IGNORE INTO rec_config_backup(bibliotheek, type, opties, gemaakt) VALUES($b, $t, $o, $nu)",
        ("$b", Id(bibliotheek)), ("$t", type), ("$o", opties), ("$nu", nu.ToUnixTimeSeconds())));

    internal IReadOnlyList<(Guid Bibliotheek, string Type, string? Opties)> AlleOpties() => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT bibliotheek, type, opties FROM rec_config_backup ORDER BY bibliotheek, type")
            .Select(r => (Guid.ParseExact((string)r[0]!, "N"), (string)r[1]!, r[2] as string)).ToList());

    internal void VergeetOpties(Guid bibliotheek, string type) => Db.Met(v => JlDatabase.Voer(v,
        "DELETE FROM rec_config_backup WHERE bibliotheek=$b AND type=$t", ("$b", Id(bibliotheek)), ("$t", type)));

    internal static string Stempel(DateTimeOffset nu) => nu.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
}
