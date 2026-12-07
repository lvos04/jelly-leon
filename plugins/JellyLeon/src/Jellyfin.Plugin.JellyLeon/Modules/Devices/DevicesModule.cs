using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// Module Devices (F5, prototype van golf 1): houdt per afspeelsessie bij hoe er is afgespeeld (direct of
/// omgezet). Leest alleen de officiële sessiegebeurtenissen van de server en schrijft uitsluitend in het eigen
/// SQLite-bestand; nooit in de bibliotheek, de kijkgeschiedenis of de gebruikersgegevens.
/// </summary>
internal sealed partial class DevicesModule : ModuleBasis
{
    public const string ModuleSlug = "devices";
    private const int StandaardDagen = 30;

    // Apparaatklasse uit de clientnaam van de server (vaste woorden; de clientnaam zelf gaat nooit naar de Hub). Volgorde telt: tv vóór mobiel.
    internal const string KlasseSql = """
        CASE
          WHEN d.client IS NULL OR d.client = 'onbekend' THEN 'unknown'
          WHEN lower(d.client) LIKE '%android tv%' OR lower(d.client) LIKE '%androidtv%' OR lower(d.client) LIKE '%tvos%' OR lower(d.client) LIKE '%fire tv%'
            OR lower(d.client) LIKE '%webos%' OR lower(d.client) LIKE '%tizen%' OR lower(d.client) LIKE '%roku%' THEN 'tv'
          WHEN lower(d.client) LIKE '%web%' THEN 'browser'
          WHEN lower(d.client) LIKE '%android%' OR ' ' || replace(replace(replace(replace(replace(lower(d.client), '-', ' '), '_', ' '), '(', ' '), ')', ' '), '.', ' ') || ' ' LIKE '% ios %' OR lower(d.client) LIKE '%iphone%' OR lower(d.client) LIKE '%ipad%' THEN 'mobile'
          WHEN lower(d.client) LIKE '%media player%' OR lower(d.client) LIKE '%desktop%' THEN 'desktop'
          ELSE 'other'
        END
        """;

    private const string RolSql = "CASE WHEN d.rol IN ('jelly_leon_web', 'jelly_leon_app', 'official_app_serverweb', 'stock_native') THEN d.rol ELSE 'unknown' END";
    private static readonly string[] _migraties =
    [
        "CREATE TABLE playback_sessions(sessie TEXT NOT NULL, gebruiker TEXT NOT NULL, apparaat TEXT NOT NULL, methode TEXT NOT NULL, "
        + "hardware INTEGER NOT NULL, gestart INTEGER NOT NULL, gestopt INTEGER, PRIMARY KEY(sessie, gebruiker));"
        + "CREATE INDEX playback_sessions_gestart ON playback_sessions(gestart);",
        Migratie2,
        Migratie3,
        Migratie4,
        Migratie5,
        Migratie6,
        Migratie7,
    ];

    private readonly SecretStore _geheimen;
    private readonly Core.Outbox.Outbox _outbox;
    private readonly BudgetBeslisser _budget;
    private readonly MediaGuardClient _mediaGuard;
    private readonly TimeProvider _klok;

    public DevicesModule(JlPaths paden, SecretStore geheimen, Core.Outbox.Outbox outbox, BudgetBeslisser budget, MediaGuardClient mediaGuard, TimeProvider klok)
        : base(paden, ModuleSlug, StandaardDagen, _migraties, geheimen,
            [new("playback_sessions", "sessie", "gebruiker", "apparaat", "methode", "hardware", "gestart", "gestopt")],
            RuimVerlopenSessiesOp, zonderExportWissen: ["playback_outcome", "outcome_aggregate", "playback_capability", "device_profile", "learned_rule", "rule_decision"])
    {
        _geheimen = geheimen;
        _outbox = outbox;
        _budget = budget;
        _mediaGuard = mediaGuard;
        _klok = klok;
    }

    public override string Naam => "Apparaten en afspelen";

    public override IReadOnlyList<string> ItemTypes { get; } = ["playback_stats", "device", "gpu_lane"];

    public override IReadOnlyList<string> EventTypes { get; } = ["media.transcode.started", "media.transcode.stopped", "media.gpu_lane.saturated", "media.gpu_lane.configured", "media.gpu_budget.conflict", "media.playback_attempt.failed", "media.device_profile.correction_changed", "media.device_profile.proposed", "media.device_profile.confirmed", "media.device_profile.revoked"];

    public override IReadOnlyList<string> JobTypes { get; } = [];

    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "playback_sessions", "account-ID, pseudoniem van apparaat en sessie, afspeelmethode, begin en eind",
            "afspeelstatistiek en diagnose per apparaat", "instelbaar, standaard 30 dagen",
            "afspeelrijen van het account wissen en een lokale beheerexport met diens pseudoniem intrekken"),
        new(ModuleSlug, "device_profile", "pseudoniem van apparaat, clientnaam en -versie, HMAC van de laatste gebruiker, eerst en laatst gezien",
            "uitkomsten per apparaat bundelen en de eigen apparaatpagina", "tot het verwijderen van de gebruiker of een opruimactie; na 365 dagen inactief",
            "apparaatrijen met de HMAC van het account en hun uitkomsten en aggregaten wissen"),
        new(ModuleSlug, "playback_outcome", "pseudoniem van sessie, apparaat en (24 uur) item, HMAC van de gebruiker, combinatiesleutel, methode, redenen en uitkomst",
            "waarnemen hoe afspelen verloopt en uitleg per sessie", "item_id 24 uur, ruwe rij volgens bewaar_dagen (standaard 30), daarna alleen het aggregaat",
            "uitkomstrijen van het account en van diens apparaten wissen"),
        new(ModuleSlug, "outcome_aggregate", "pseudoniem van apparaat, combinatiesleutel, methode, uitkomst, aantal en laatste dag; geen account",
            "afspeelstatistiek over langere tijd zonder ruwe rijen", "365 dagen na de laatste dag",
            "aggregaten van de apparaten van het account wissen"),
        new(ModuleSlug, "playback_capability", "pseudoniem van apparaat, clientversie en het proberapport (alleen media-capabilities en schermkenmerken)",
            "probe-uitkomsten als basis voor het profieladvies", "de laatste 3 per apparaat",
            "proberapporten van de apparaten van het account wissen"),
        new(ModuleSlug, "learned_rule", "pseudoniem van apparaat, combinatie, effect, staat en bron van een geleerde regel; geen account",
            "profieladvies per apparaat (B03-066)", "geen automatisch wissen van bevestigde of afgewezen regels; weg bij 'vergeet dit apparaat', het verwijderen van de gebruiker of een opruimactie",
            "regels van de apparaten van het account wissen"),
        new(ModuleSlug, "rule_decision", "HMAC van de beslisser, pseudoniem van apparaat, rol, tijdstip, besluit en reden",
            "audit van bevestigen, afwijzen, intrekken en automatisch activeren", "365 dagen",
            "beslissingen over de apparaten van het account wissen; elders wordt de beslisser 'verwijderde gebruiker'"),
    ];

    /// <summary>Legt het begin van een afspeelsessie vast. Methode: direct_play, direct_stream of transcode.</summary>
    public void RegistreerStart(IEnumerable<Guid> gebruikers, string apparaatId, string sessieId, string methode, bool hardware, DateTimeOffset nu, Lanetoewijzing? lane = null)
    {
        var sessie = "o_" + _geheimen.OpaakId("sessie", sessieId);
        var apparaat = "o_" + _geheimen.OpaakId("apparaat", apparaatId);
        var nieuw = Db.Met(v =>
        {
            RuimVerlopenSessiesOp(v, nu);
            var rijen = 0;
            foreach (var gebruiker in gebruikers)
            {
                rijen += JlDatabase.Voer(
                    v,
                    "INSERT OR IGNORE INTO playback_sessions(sessie, gebruiker, apparaat, methode, hardware, gestart) VALUES($s, $g, $a, $m, $h, $nu)",
                    ("$s", sessie),
                    ("$g", gebruiker.ToString("N")),
                    ("$a", apparaat),
                    ("$m", methode),
                    ("$h", hardware ? 1 : 0),
                    ("$nu", nu.ToUnixTimeSeconds()));
            }

            return rijen;
        });
        if (nieuw > 0 && methode == "transcode")
        {
            _outbox.Meld(ModuleSlug, "media.transcode.started", "playback_session", sessie, new JsonObject
            {
                ["hardware"] = hardware,
                ["lane_role"] = lane?.Rol,
                ["work_class"] = lane?.Werkklasse,
                ["routing"] = lane is { DoorPlanner: true } ? "planner" : "upstream",
            });
        }
    }

    /// <summary>Legt het einde van een afspeelsessie vast.</summary>
    public void RegistreerStop(string sessieId, DateTimeOffset nu)
    {
        var sessie = "o_" + _geheimen.OpaakId("sessie", sessieId);
        var open = Db.Met(v =>
        {
            var rij = JlDatabase.Rijen(v, "SELECT methode, hardware, gestart FROM playback_sessions WHERE sessie = $s AND gestopt IS NULL LIMIT 1", ("$s", sessie)).FirstOrDefault();
            JlDatabase.Voer(v, "UPDATE playback_sessions SET gestopt = $nu WHERE sessie = $s AND gestopt IS NULL", ("$nu", nu.ToUnixTimeSeconds()), ("$s", sessie));
            return rij;
        });
        if (open is not null && (string)open[0]! == "transcode")
        {
            var duur = Math.Max(0, nu.ToUnixTimeSeconds() - Convert.ToInt64(open[2], CultureInfo.InvariantCulture));
            _outbox.Meld(ModuleSlug, "media.transcode.stopped", "playback_session", sessie, new JsonObject { ["hardware"] = Convert.ToInt64(open[1], CultureInfo.InvariantCulture) == 1, ["duur_s"] = duur });
        }
    }

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu)
    {
        if (type == "gpu_lane")
        {
            // De bezetting komt uit de ene budgetbeslisser: alleen aantallen en vaste woorden per node.
            return _budget.Lanes(_mediaGuard.Beeld, nu, PlannerRegels.OpDeNas(Environment.GetEnvironmentVariable));
        }

        // B03-069: alleen per apparaatklasse en rol; nooit per apparaat, geen naam, account, titel of tijdstip per apparaat.
        var rijen = Db.Met(v => type == "playback_stats"
            ? JlDatabase.Rijen(v, $"""
                SELECT {KlasseSql} AS k, {RolSql} AS r, COUNT(DISTINCT s.sessie), COUNT(DISTINCT CASE WHEN s.gestopt IS NULL THEN s.sessie END),
                  COUNT(DISTINCT CASE WHEN s.methode = 'direct_play' THEN s.sessie END), COUNT(DISTINCT CASE WHEN s.methode = 'direct_stream' THEN s.sessie END),
                  COUNT(DISTINCT CASE WHEN s.methode = 'transcode' THEN s.sessie END), COUNT(DISTINCT CASE WHEN s.methode = 'transcode' AND s.hardware = 1 THEN s.sessie END)
                FROM playback_sessions s LEFT JOIN device_profile d ON d.apparaat = s.apparaat
                WHERE s.gestart >= $s GROUP BY k, r ORDER BY k, r
                """, ("$s", nu.ToUnixTimeSeconds() - 86400))
            : JlDatabase.Rijen(v, $"""
                SELECT {KlasseSql} AS k, {RolSql} AS r, COUNT(*), SUM(COALESCE(d.staat, 'actief') <> 'actief')
                FROM (SELECT apparaat FROM playback_sessions UNION SELECT apparaat FROM device_profile) a
                LEFT JOIN device_profile d ON d.apparaat = a.apparaat GROUP BY k, r ORDER BY k, r
                """));
        return rijen.Select(r =>
        {
            long Getal(int i) => Convert.ToInt64(r[i] ?? 0L, CultureInfo.InvariantCulture);
            var item = new JsonObject
            {
                ["id"] = "o_" + _geheimen.OpaakId(type, (string)r[0]! + "|" + (string)r[1]!),
                ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
                ["device_class"] = (string)r[0]!,
                ["role"] = (string)r[1]!,
            };
            if (type == "playback_stats")
            {
                item["window"] = "24h";
                item["sessies"] = Getal(2);
                item["actief"] = Getal(3);
                item["direct_play"] = Getal(4);
                item["direct_stream"] = Getal(5);
                item["transcodes"] = Getal(6);
                item["hardware_transcodes"] = Getal(7);
            }
            else
            {
                item["devices"] = Getal(2);
                item["inactive"] = Getal(3);
            }

            return item;
        }).ToList();
    }

    /// <summary>Is er een stock Android TV-apparaat bekend (rol stock_native of unknown, zoals ClientRol.IsStock; clientnaam Android TV)? Alleen een ja/nee, nooit per apparaat.</summary>
    public bool HeeftStockAndroidTv() => Db.Met(v => JlDatabase.Getal(v,
        "SELECT COUNT(*) FROM device_profile d WHERE d.rol IN ('stock_native', 'unknown') AND (lower(d.client) LIKE '%android tv%' OR lower(d.client) LIKE '%androidtv%')") > 0);

    public override JsonObject Status(DateTimeOffset nu)
    {
        var telling = Db.Met(v => Telling(v, "alles", 0, nu));
        telling.Remove("id");
        telling["module"] = ModuleSlug;
        telling["bewaar_dagen"] = BewaarDagen();
        return telling;
    }

    public override int VerwijderGebruiker(Guid gebruiker) =>
        Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "playback_sessions", "DELETE FROM playback_sessions WHERE gebruiker=$g")
        + VerwijderHmacRijen(_geheimen.AccountPseudoniem(gebruiker));

    public void RuimVerlopenSessiesOp(DateTimeOffset nu)
    {
        if (Db.Bestaat)
        {
            Db.Met(v => RuimVerlopenSessiesOp(v, nu));
        }
    }

    private static void RuimVerlopenSessiesOp(SqliteConnection v, DateTimeOffset nu)
    {
        JlDatabase.Voer(v, """
            DELETE FROM playback_sessions
            WHERE gestart < $nu - 86400 * COALESCE((SELECT bewaar_dagen FROM instellingen WHERE id=1), $standaard)
            """, ("$nu", nu.ToUnixTimeSeconds()), ("$standaard", StandaardDagen));
        RuimUitkomstenOp(v, nu);
    }

    public override int TelGebruiker(Guid gebruiker) =>
        (int)Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM playback_sessions WHERE gebruiker = $g", ("$g", gebruiker.ToString("N"))))
        + TelHmacRijen(_geheimen.AccountPseudoniem(gebruiker));

    protected override IReadOnlyList<string> ExportTellingen => ["sessies"];

    protected override JsonObject ExportInhoud()
    {
        var export = base.ExportInhoud();
        export["sessies"] = Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(DISTINCT sessie) FROM playback_sessions"));
        export["regels"] = ExportRegels();
        return export;
    }

    /// <summary>Herstel van instellingen en regels; verruimende regels gaan altijd terug naar voorgesteld (I2).</summary>
    protected override Herstelplan LeesHerstel(BodyLezer lezer)
    {
        var regels = LeesImportRegels(lezer);
        var basis = base.LeesHerstel(lezer);
        var aantallen = (JsonObject)basis.Aantallen.DeepClone();
        if (regels.Count > 0)
        {
            // Alleen bij regels: een bundel zonder regels houdt dezelfde tellingen als vóór B03-066.
            aantallen["regels"] = regels.Count;
            aantallen["enable_rules_reset_to_proposed"] = regels.Count(r => r.Soort == Verruimend);
        }
        return new Herstelplan(aantallen, () =>
        {
            basis.PasToe();
            Db.Transactioneel(v => ZetImportRegels(v, regels, _klok.GetUtcNow().ToUnixTimeSeconds()));
        });
    }

    private static JsonObject Telling(Microsoft.Data.Sqlite.SqliteConnection v, string id, long sinds, DateTimeOffset nu)
    {
        long Tel(string waar) => JlDatabase.Getal(v, "SELECT COUNT(DISTINCT sessie) FROM playback_sessions WHERE gestart >= $s AND " + waar, ("$s", sinds));
        return new JsonObject
        {
            ["id"] = id,
            ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
            ["sessies"] = Tel("1 = 1"),
            ["actief"] = Tel("gestopt IS NULL"),
            ["direct_play"] = Tel("methode = 'direct_play'"),
            ["direct_stream"] = Tel("methode = 'direct_stream'"),
            ["transcodes"] = Tel("methode = 'transcode'"),
            ["hardware_transcodes"] = Tel("methode = 'transcode' AND hardware = 1"),
        };
    }
}
