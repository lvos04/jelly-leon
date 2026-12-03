using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// Module Quality (F4, prototype van golf 1): bewaart bevindingen over mediabestanden (alleen een code en een
/// ondoorzichtige verwijzing) en wie een bevinding heeft onderdrukt. Wijzigt nooit een mediabestand of de bibliotheek.
/// Fundament (B03-050, QC-0): eigen <c>quality.db</c> met versietabel <c>qc_schema</c> en forward-only migraties (kopie vóór
/// elke migratie in <see cref="JlDatabase"/>); een schrijfbare mediamount geeft <c>down</c>, een mislukte migratie
/// <c>degraded</c>, en in beide gevallen levert de module geen enkele scan.
/// </summary>
internal sealed partial class QualityModule : ModuleBasis, IBatchBron, ITaakKosten
{
    public const string ModuleSlug = "quality";
    public const string ScanJob = "quality.scan";
    public const string StructureJob = "quality.structure";
    public const string SampleJob = "quality.sample";
    public const string VerifyJob = "quality.verify";
    public const string FullJob = "quality.full_pass";

    /// <summary>Het jobtype van niveau 3 (B03-054): lichte tekstmetingen uit de F3-toolkit, alleen door de planner toegelaten (geen eigen wachtrijtaak).</summary>
    public const string ContrastJob = "quality.dialogue_contrast";

    private static readonly string[] _migraties =
    [
        "CREATE TABLE findings(id INTEGER PRIMARY KEY AUTOINCREMENT, item TEXT NOT NULL, code TEXT NOT NULL, ernst TEXT NOT NULL, gemaakt INTEGER NOT NULL, UNIQUE(item, code));"
        + "CREATE TABLE suppressions(item TEXT NOT NULL, code TEXT NOT NULL, gebruiker TEXT NOT NULL, gemaakt INTEGER NOT NULL, PRIMARY KEY(item, code));"
        + "CREATE TABLE scans(id INTEGER PRIMARY KEY AUTOINCREMENT, klaar INTEGER NOT NULL, bestanden INTEGER NOT NULL, bevindingen INTEGER NOT NULL);",

        // Versie 3 (B03-050): de versietabel. Elke latere migratie voegt hier haar eigen rij toe; nooit terug.
        "CREATE TABLE qc_schema(versie INTEGER PRIMARY KEY, toegepast INTEGER NOT NULL);"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(1, 0), (2, 0), (3, CAST(strftime('%s', 'now') AS INTEGER));",

        // Versie 4 (B03-051): bevindingen met ernst en status, de dekking per bestand en het aantal handmatige aanvragen (limiet 50 per uur).
        // Alleen het item-ID en de hash van het pad; nooit een pad of een titel. Dedupe op (item, type plus reden).
        "CREATE TABLE qc_findings(id INTEGER PRIMARY KEY AUTOINCREMENT, finding_id TEXT NOT NULL UNIQUE, item_id TEXT NOT NULL, bibliotheek TEXT NOT NULL,"
        + " sleutel TEXT NOT NULL, type TEXT NOT NULL, categorie TEXT NOT NULL, ernst TEXT NOT NULL, status TEXT NOT NULL, niveau TEXT NOT NULL, log_bron TEXT, reden TEXT,"
        + " bereiken TEXT NOT NULL, metingen TEXT NOT NULL, vingerafdruk TEXT, runs INTEGER NOT NULL, gereproduceerd INTEGER NOT NULL, gemaakt INTEGER NOT NULL, bijgewerkt INTEGER NOT NULL,"
        + " UNIQUE(item_id, sleutel));"
        + "CREATE INDEX qc_findings_item ON qc_findings(item_id);"
        + "CREATE TABLE qc_file(item_id TEXT PRIMARY KEY, pad_sleutel TEXT NOT NULL, grootte INTEGER NOT NULL, mtime INTEGER NOT NULL, vingerafdruk TEXT, niveaus TEXT NOT NULL, laatst INTEGER NOT NULL);"
        + "CREATE TABLE qc_aanvragen(id INTEGER PRIMARY KEY AUTOINCREMENT, gemaakt INTEGER NOT NULL);"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(4, CAST(strftime('%s', 'now') AS INTEGER));",

        // Versie 5 (B03-052): het checkpoint van de volledige controle (niveau 2) per item: het volgende brok en de ruwe feiten tot nu toe.
        "CREATE TABLE qc_checkpoint(item_id TEXT PRIMARY KEY, pad_sleutel TEXT NOT NULL, grootte INTEGER NOT NULL, mtime INTEGER NOT NULL, vingerafdruk TEXT NOT NULL,"
        + " van REAL NOT NULL, brokken TEXT NOT NULL, bijgewerkt INTEGER NOT NULL);"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(5, CAST(strftime('%s', 'now') AS INTEGER));",

        // Versie 6 (B03-055): bewijs per bevinding (zonder pad of titel), feedback, onderdrukkingsregels (bestand, serie of bibliotheek) en de precisie per detector.
        "ALTER TABLE qc_findings ADD COLUMN bewijs_id TEXT;"
        + "ALTER TABLE qc_findings ADD COLUMN bewijs TEXT;"
        + "ALTER TABLE qc_findings ADD COLUMN ernst_oorspronkelijk TEXT;"
        + "ALTER TABLE qc_findings ADD COLUMN serie TEXT;"
        + "CREATE TABLE qc_regels(regel_id TEXT PRIMARY KEY, bereik TEXT NOT NULL, doel TEXT NOT NULL, detector TEXT NOT NULL, params TEXT NOT NULL, gebruiker TEXT NOT NULL, gemaakt INTEGER NOT NULL, UNIQUE(bereik, doel, detector));"
        + "CREATE TABLE qc_feedback(finding_id TEXT PRIMARY KEY, detector TEXT NOT NULL, uitkomst TEXT NOT NULL, bereik TEXT NOT NULL, gebruiker TEXT NOT NULL, gemaakt INTEGER NOT NULL);"
        + "CREATE TABLE qc_detector(detector TEXT PRIMARY KEY, bevestigd INTEGER NOT NULL, onterecht INTEGER NOT NULL, verlaagd INTEGER NOT NULL, bijgewerkt INTEGER NOT NULL);"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(6, CAST(strftime('%s', 'now') AS INTEGER));",

        // Versie 7 (B03-055 ronde 2b): waar een onderdrukkingsregel vandaan komt en wanneer een detector verlaagd werd; alleen een regel uit feedback verdwijnt als het laatste "onterecht" wordt ingetrokken.
        "ALTER TABLE qc_regels ADD COLUMN bron TEXT NOT NULL DEFAULT 'handmatig';"
        + "ALTER TABLE qc_detector ADD COLUMN verlaagd_op INTEGER;"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(7, CAST(strftime('%s', 'now') AS INTEGER));",

        // Versie 8 (B03-056): herstelverzoeken. Alleen ID's en een toestand; nooit een pad, een titel of een MediaGuard-ID.
        "CREATE TABLE qc_herstel(id INTEGER PRIMARY KEY AUTOINCREMENT, request_id TEXT NOT NULL UNIQUE, item_id TEXT NOT NULL, finding_ids TEXT NOT NULL, state TEXT NOT NULL,"
        + " reason_code TEXT NOT NULL, gemaakt INTEGER NOT NULL, bijgewerkt INTEGER NOT NULL);"
        + "INSERT INTO qc_schema(versie, toegepast) VALUES(8, CAST(strftime('%s', 'now') AS INTEGER));",
    ];

    private static readonly string[] _ernst = ["info", "waarschuwing", "fout"];
    private readonly SecretStore _geheimen;
    private readonly Core.Outbox.Outbox _outbox;
    private readonly IMediaMappen _media;

    private const int MaxDiepte = 16;
    private static readonly HashSet<string> _video = new(StringComparer.OrdinalIgnoreCase) { ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".ts", ".m2ts", ".webm", ".wmv", ".mpg", ".mpeg" };

    public QualityModule(JlPaths paden, SecretStore geheimen, Core.Outbox.Outbox outbox, IMediaMappen media)
        : base(paden, ModuleSlug, 90, _migraties, geheimen,
            [
                new("findings", "id", "item", "code", "ernst", "gemaakt"),
                new("suppressions", "item", "code", "gebruiker", "gemaakt"),
                new("scans", "id", "klaar", "bestanden", "bevindingen"),
                new("qc_findings", "id", "finding_id", "item_id", "bibliotheek", "sleutel", "type", "categorie", "ernst", "status", "niveau", "log_bron", "reden", "bereiken", "metingen", "vingerafdruk", "runs", "gereproduceerd", "gemaakt", "bijgewerkt", "bewijs_id", "bewijs", "ernst_oorspronkelijk", "serie"),
                new("qc_file", "item_id", "pad_sleutel", "grootte", "mtime", "vingerafdruk", "niveaus", "laatst"),
                new("qc_aanvragen", "id", "gemaakt"),
                new("qc_checkpoint", "item_id", "pad_sleutel", "grootte", "mtime", "vingerafdruk", "van", "brokken", "bijgewerkt"),
                new("qc_regels", "regel_id", "bereik", "doel", "detector", "params", "gebruiker", "gemaakt", "bron"),
                new("qc_feedback", "finding_id", "detector", "uitkomst", "bereik", "gebruiker", "gemaakt"),
                new("qc_detector", "detector", "bevestigd", "onterecht", "verlaagd", "bijgewerkt", "verlaagd_op"),
                new("qc_herstel", "id", "request_id", "item_id", "finding_ids", "state", "reason_code", "gemaakt", "bijgewerkt"),
            ])
    {
        _geheimen = geheimen;
        _outbox = outbox;
        _media = media;
    }

    /// <summary>Gets de bibliotheekbron voor niveau 0 en de triggers (B03-051); zonder haar (alleen een test) blijft het prototype over.</summary>
    internal IKwaliteitBron? Bibliotheek { get; init; }

    /// <summary>Gets de mountcontrole per mediamap (alleen de mountvlag, nooit een schrijfpoging); alleen een test vervangt haar.</summary>
    internal Func<string, MountCheck.Uitkomst> Mount { get; set; } = MountCheck.BeoordeelBibliotheek;

    public override string Naam => "Kwaliteitscontrole";

    public override IReadOnlyList<string> ItemTypes { get; } = ["quality_summary", "quality_finding"];

    public override IReadOnlyList<string> EventTypes { get; } =
    [
        "media.quality_scan.completed", "media.quality_finding.confirmed", "media.quality_finding.dismissed", "media.quality_suppression.changed",
        "media.quality_repair.requested",
    ];

    /// <summary>Het prototype-jobtype <see cref="ScanJob"/> eerst (de kenmerkendienst vraagt het eerste zware jobtype van de afnemer F4), dan de jobtypes van B03-053.</summary>
    public override IReadOnlyList<string> JobTypes => [ScanJob, .. Kosten.Select(k => k.JobType)];

    private const long MiB = 1024 * 1024;

    /// <summary>
    /// De kostenschatting per jobtype en codecklasse (B03-053, BOUWPLAN F4.3.4 en F4.3.5), een bovengrens: de CPU-seconden per
    /// gedecodeerde mediaseconde komen uit de ontwikkelmachinetabel van F4.3.5 (alleen decode plus signalen, naar boven afgerond,
    /// 4K uit de 4-CPU-run), het geheugen is de geheugenklasse (1080p tot 200 MiB, 4K tot 768 MiB). Prioriteit: hoger gaat
    /// eerder; goedkope niveaus (0, 1, 1,5) vóór niveau 2, en de readback na een MediaGuard-actie vooraan. De prioriteit van het
    /// item zelf (nieuw, melding, Next Up, rest) geeft de aanvrager bij <see cref="BatchWachtrij.Voeg"/> mee.
    /// shortcut: gemeten in QC-2 en het meetslot van S-G3-12 (JLT-36 meting NIET GEMETEN); vervang de waarden dan door de meting.
    /// </summary>
    public IReadOnlyList<TaakKosten> Kosten { get; } =
    [
        new("quality.inventory", 1, 2, [new("h264_1080p", 64 * MiB, 0), new("hevc10_4k", 64 * MiB, 0)]),
        new("quality.structure", 1, 2, [new("h264_1080p", 64 * MiB, 0.001), new("hevc10_4k", 64 * MiB, 0.001)]),
        new("quality.sample", 2, 2, [new("h264_1080p", 200 * MiB, 0.26), new("hevc10_4k", 768 * MiB, 2.3)]),
        new("quality.full_pass", 2, 0, [new("h264_1080p", 200 * MiB, 0.26), new("hevc10_4k", 768 * MiB, 4.0)]),
        new("quality.dialogue_contrast", 1, 0, [new("h264_1080p", 64 * MiB, 0.001), new("hevc10_4k", 64 * MiB, 0.001)]),
        new("quality.verify", 1, 1, [new("h264_1080p", 200 * MiB, 0.15), new("hevc10_4k", 768 * MiB, 2.5)]),
        new("quality.readback", 2, 3, [new("h264_1080p", 200 * MiB, 0.26), new("hevc10_4k", 768 * MiB, 4.0)]),
    ];

    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "suppressions", "account-ID van wie een bevinding heeft onderdrukt", "handmatige onderdrukking toepassen en verantwoorden",
            "regel blijft bewaard, auteur tot accountverwijdering",
            "auteur pseudonimiseren, de onderdrukking behouden en een lokale beheerexport met diens pseudoniem intrekken"),
        new(ModuleSlug, "qc_regels", "account-ID van de beheerder die een onderdrukkingsregel maakte", "regel verantwoorden",
            "regel blijft bewaard, auteur tot accountverwijdering",
            "auteur pseudonimiseren, de regel behouden en een lokale beheerexport met diens pseudoniem intrekken"),
        new(ModuleSlug, "qc_feedback", "account-ID van de beheerder die een bevinding bevestigde of onterecht noemde", "precisie per detector verantwoorden",
            "label blijft bewaard, auteur tot accountverwijdering",
            "auteur pseudonimiseren, het label behouden en een lokale beheerexport met diens pseudoniem intrekken"),
    ];

    /// <summary>
    /// De eerste afnemer van de ene wachtrij (S-G1-36): één <c>quality.scan</c> per videobestand onder de mediamappen,
    /// hooguit <see cref="BatchWachtrij.Max"/>. Een onleesbare map wordt overgeslagen; de diepte is begrensd (een lus via
    /// een koppeling eindigt) en de werker toetst elk pad nog eens op de mediamap. De module zelf start niets.
    /// </summary>
    public IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen)
    {
        if (Toestand(mediamappen).State != "healthy")
        {
            return [];
        }

        // BG-24: met de bibliotheekbron alleen bestanden onder de map van een bibliotheek die gescand mag worden; een bovenmap die ook
        // home video's of gemengde inhoud omvat, telt niet als geheel (per bestand toetsen).
        var toegestaan = Bibliotheek?.ToegestaneMappen();
        var bestanden = mediamappen.SelectMany(map => Bestanden(map, 0)).Distinct(StringComparer.Ordinal)
            .Where(pad => _video.Contains(Path.GetExtension(pad)) && (toegestaan is null || toegestaan.Any(t => Onder(pad, t)))).Take(BatchWachtrij.Max);
        return bestanden.SelectMany(pad => Taken(pad)).Take(BatchWachtrij.Max);
    }

    /// <summary>
    /// De taken van één bestand: het prototype <see cref="ScanJob"/> en, met de bibliotheekbron, de steekproef (niveau 1,5, BG-23) zolang het
    /// bestand er nog niet met dezelfde grootte en mtime op gecontroleerd is.
    /// </summary>
    private IEnumerable<BatchVraag> Taken(string pad)
    {
        yield return new BatchVraag(ScanJob, 0, pad);
        if (Bibliotheek is null)
        {
            yield break;
        }

        var info = new FileInfo(pad);
        if (!info.Exists || !Gecontroleerd(pad, info.Length, new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeSeconds(), "1.5"))
        {
            yield return new BatchVraag(SampleJob, Kosten.First(k => k.JobType == SampleJob).Prioriteit, pad);
        }
    }

    private static bool Onder(string pad, string map) =>
        pad == map || pad.StartsWith(map.TrimEnd('/') + "/", StringComparison.Ordinal);

    /// <summary>Is dit pad een videobestand (op extensie)? Ook voor de koppeling van een ondertitel aan zijn video (S-G3-06).</summary>
    internal static bool IsVideo(string pad) => _video.Contains(Path.GetExtension(pad));

    internal static IEnumerable<string> Bestanden(string map, int diepte)
    {
        List<string> bestanden, mappen;
        try
        {
            bestanden = Directory.EnumerateFiles(map).ToList();
            mappen = diepte < MaxDiepte ? Directory.EnumerateDirectories(map).ToList() : [];
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var bestand in bestanden.Order(StringComparer.Ordinal))
        {
            yield return bestand;
        }

        foreach (var sub in mappen.Order(StringComparer.Ordinal))
        {
            foreach (var bestand in Bestanden(sub, diepte + 1))
            {
                yield return bestand;
            }
        }
    }

    /// <summary>De ondoorzichtige verwijzing naar een bibliotheekitem (niet terug te rekenen).</summary>
    public string ItemVerwijzing(Guid item) => "o_" + _geheimen.OpaakId("item", item.ToString("N"));

    /// <summary>Legt een bevinding vast; dezelfde bevinding op hetzelfde item telt één keer.</summary>
    public bool MeldBevinding(Guid item, string code, string ernst, DateTimeOffset nu)
    {
        if (!_ernst.Contains(ernst, StringComparer.Ordinal) || !Core.Outbox.InhoudsBewaker.VeiligeTekst(code))
        {
            throw new ArgumentException("Een bevinding heeft een vaste code en een ernst uit info, waarschuwing of fout.", nameof(code));
        }

        return Db.Met(v => JlDatabase.Voer(
            v,
            "INSERT OR IGNORE INTO findings(item, code, ernst, gemaakt) VALUES($i, $c, $e, $nu)",
            ("$i", ItemVerwijzing(item)),
            ("$c", code),
            ("$e", ernst),
            ("$nu", nu.ToUnixTimeSeconds()))) > 0;
    }

    /// <summary>Onderdrukt een bevinding namens een account.</summary>
    public void Onderdruk(Guid item, string code, Guid gebruiker, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(
        v,
        "INSERT OR REPLACE INTO suppressions(item, code, gebruiker, gemaakt) VALUES($i, $c, $g, $nu)",
        ("$i", ItemVerwijzing(item)),
        ("$c", code),
        ("$g", gebruiker.ToString("N")),
        ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>Sluit een scan af en meldt het resultaat (alleen aantallen) aan de outbox.</summary>
    public long RondScanAf(int bestanden, int bevindingen, DateTimeOffset nu)
    {
        var grens = nu.ToUnixTimeSeconds() - (BewaarDagen() * 86400L);
        var id = Db.Met(v =>
        {
            JlDatabase.Voer(v, "DELETE FROM scans WHERE klaar < $g", ("$g", grens));
            JlDatabase.Voer(v, "INSERT INTO scans(klaar, bestanden, bevindingen) VALUES($nu, $b, $f)", ("$nu", nu.ToUnixTimeSeconds()), ("$b", bestanden), ("$f", bevindingen));
            return JlDatabase.Getal(v, "SELECT last_insert_rowid()");
        });
        _outbox.Meld(ModuleSlug, "media.quality_scan.completed", "quality_scan", "scan-" + id.ToString(CultureInfo.InvariantCulture), new JsonObject { ["bestanden"] = bestanden, ["bevindingen"] = bevindingen });
        return id;
    }

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu)
    {
        if (type == "quality_summary")
        {
            return [Samenvatting(nu, "totaal")];
        }

        return Db.Met(v => JlDatabase.Rijen(
                v,
                "SELECT f.id, f.item, f.code, f.ernst, f.gemaakt, EXISTS(SELECT 1 FROM suppressions s WHERE s.item = f.item AND s.code = f.code) FROM findings f ORDER BY f.id")
            .Select(r => new JsonObject
            {
                ["id"] = "f-" + Convert.ToInt64(r[0], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
                ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
                ["item"] = (string)r[1]!,
                ["code"] = (string)r[2]!,
                ["ernst"] = (string)r[3]!,
                ["gevonden_op"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[4], CultureInfo.InvariantCulture))),
                ["onderdrukt"] = Convert.ToInt64(r[5], CultureInfo.InvariantCulture) == 1,
            }).ToList());
    }

    /// <summary>
    /// De toestand (QualityStatus.state, F4.5.3): <c>down</c> bij een schrijfbare mediamount, <c>degraded</c> als de eigen
    /// opslag niet opent (zoals na een mislukte migratie; het origineel en de kopie blijven dan staan), <c>unknown</c> als de
    /// mount niet vast te stellen is, anders <c>healthy</c>. Alleen <c>healthy</c> levert scans.
    /// </summary>
    internal (string State, string? Reden, MountCheck.Uitkomst Media) Toestand(IReadOnlyList<string> mediamappen)
    {
        var uitkomsten = mediamappen.Select(Mount).ToList();
        var media = uitkomsten.Contains(MountCheck.Uitkomst.Schrijfbaar) ? MountCheck.Uitkomst.Schrijfbaar
            : uitkomsten.Count > 0 && uitkomsten.All(u => u == MountCheck.Uitkomst.AlleenLezen) ? MountCheck.Uitkomst.AlleenLezen : MountCheck.Uitkomst.Onbekend;
        if (media == MountCheck.Uitkomst.Schrijfbaar)
        {
            return ("down", "media_mount_writable", media);
        }

        try
        {
            ControleerOpslag();
        }
        catch (JlException)
        {
            return ("degraded", "storage_unavailable", media);
        }

        return media == MountCheck.Uitkomst.AlleenLezen ? ("healthy", null, media) : ("unknown", "media_mount_unknown", media);
    }

    public override JsonObject Status(DateTimeOffset nu)
    {
        var (state, reden, media) = Toestand(_media.Paden());
        var status = state == "degraded" ? new JsonObject { ["observed_at"] = Core.Outbox.Outbox.Iso(nu) } : Samenvatting(nu, "status");
        status.Remove("id");
        status["module"] = ModuleSlug;
        if (state != "degraded")
        {
            status["bewaar_dagen"] = BewaarDagen();
        }

        status["state"] = state;
        status["reason_code"] = reden;
        status["media_mount"] = new JsonObject
        {
            ["read_only"] = media switch { MountCheck.Uitkomst.AlleenLezen => true, MountCheck.Uitkomst.Schrijfbaar => false, _ => "unknown" },
            ["checked_at"] = Core.Outbox.Outbox.Iso(nu),
        };
        status["warnings"] = new JsonObject { ["jellyfin_writes_to_media"] = new JsonArray([.. _media.SchrijvendeOpties().Select(o => (JsonNode)o)]) };
        return status;
    }

    public override int VerwijderGebruiker(Guid gebruiker) =>
        Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "suppressions", "UPDATE suppressions SET gebruiker='verwijderd' WHERE gebruiker=$g")
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "qc_regels", "UPDATE qc_regels SET gebruiker='verwijderd' WHERE gebruiker=$g")
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "qc_feedback", "UPDATE qc_feedback SET gebruiker='verwijderd' WHERE gebruiker=$g");

    public override int TelGebruiker(Guid gebruiker) =>
        (int)Db.Met(v => JlDatabase.Getal(
            v,
            "SELECT (SELECT COUNT(*) FROM suppressions WHERE gebruiker = $g) + (SELECT COUNT(*) FROM qc_regels WHERE gebruiker = $g) + (SELECT COUNT(*) FROM qc_feedback WHERE gebruiker = $g)",
            ("$g", gebruiker.ToString("N"))));

    protected override IReadOnlyList<string> ExportTellingen => ["bevindingen", "onderdrukt"];

    protected override JsonObject ExportInhoud()
    {
        var export = base.ExportInhoud();
        export["bevindingen"] = Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM findings"));
        export["onderdrukt"] = Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM suppressions"));
        export["regels"] = ExportRegels();
        return export;
    }

    /// <summary>Herstel van instellingen en onderdrukkingsregels (Q12); alleen toevoegend en met een databasekopie vooraf.</summary>
    protected override Herstelplan LeesHerstel(BodyLezer lezer)
    {
        var regels = LeesImportRegels(lezer);
        var basis = base.LeesHerstel(lezer);
        var aantallen = (JsonObject)basis.Aantallen.DeepClone();
        aantallen["regels"] = regels.Count;
        return new Herstelplan(aantallen, () =>
        {
            basis.PasToe();
            Db.Transactioneel(v => ZetImportRegels(v, regels, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        });
    }

    private JsonObject Samenvatting(DateTimeOffset nu, string id) => Db.Met(v =>
    {
        var perCode = new JsonObject();
        foreach (var rij in JlDatabase.Rijen(v, "SELECT code, COUNT(*) FROM findings GROUP BY code ORDER BY code"))
        {
            perCode[(string)rij[0]!] = Convert.ToInt64(rij[1], CultureInfo.InvariantCulture);
        }

        var laatste = JlDatabase.Scalar(v, "SELECT MAX(klaar) FROM scans");
        return new JsonObject
        {
            ["id"] = id,
            ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
            ["bevindingen"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM findings"),
            ["onderdrukt"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM suppressions"),
            ["per_code"] = perCode,
            ["scans"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM scans"),
            ["laatste_scan"] = laatste is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(laatste, CultureInfo.InvariantCulture))),
        };
    });
}
