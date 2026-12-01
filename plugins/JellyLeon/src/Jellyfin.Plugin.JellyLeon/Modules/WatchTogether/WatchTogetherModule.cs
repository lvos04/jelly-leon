using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>WT-1 bewaart uitsluitend groepsmetadata. De server beheert de groepen en het afspelen.</summary>
internal sealed class WatchTogetherModule : ModuleOverdracht, IJellyLeonModule
{
    public const string ModuleSlug = "watch";
    private const string Zout = "wt-hmac.key";
    private const int TelemetrieIntervalMs = 10_000;
    private const int TelemetrieBewaarDagen = 30;
    private const int DagBewaarDagen = 180;
    private readonly JlDatabase _db;
    private readonly IModuleSwitches _instellingen;
    private readonly SecretStore _geheimen;
    private readonly Outbox _outbox;
    private readonly Dictionary<string, long> _tempo = new(StringComparer.Ordinal);
    private long _tempoOpruim;
    private bool _gestart;

    public WatchTogetherModule(JlPaths paden, SecretStore geheimen, Outbox outbox, IModuleSwitches instellingen)
    {
        _instellingen = instellingen;
        _geheimen = geheimen;
        _outbox = outbox;
        _db = new JlDatabase(paden, paden.ModuleDb(ModuleSlug),
        [
            """
            CREATE TABLE wt_group_meta(
                group_id TEXT PRIMARY KEY, owner TEXT, created_at INTEGER NOT NULL, ended_at INTEGER,
                detected_by TEXT, event_id TEXT UNIQUE, reported INTEGER NOT NULL DEFAULT 0
            );
            """,
            """
            ALTER TABLE wt_group_meta ADD COLUMN visibility TEXT NOT NULL DEFAULT 'open';
            ALTER TABLE wt_group_meta ADD COLUMN laggard_policy TEXT NOT NULL DEFAULT 'wachten';
            """,
            """
            CREATE TABLE wt_metric_agg(
                lid TEXT NOT NULL, window_id TEXT NOT NULL, group_id TEXT NOT NULL, ontvangen INTEGER NOT NULL,
                window_start INTEGER NOT NULL, window_s INTEGER NOT NULL, samples INTEGER NOT NULL,
                drift_p50 INTEGER NOT NULL, drift_p95 INTEGER NOT NULL, drift_max INTEGER NOT NULL,
                corr_speed INTEGER NOT NULL, corr_skip INTEGER NOT NULL, buffer_events INTEGER NOT NULL,
                player TEXT NOT NULL, seed TEXT NOT NULL, PRIMARY KEY(lid, window_id)
            );
            CREATE INDEX wt_metric_agg_ontvangen ON wt_metric_agg(ontvangen);
            CREATE TABLE wt_metric_dag(
                dag INTEGER NOT NULL, group_id TEXT NOT NULL, vensters INTEGER NOT NULL, som_p50 INTEGER NOT NULL,
                som_p95 INTEGER NOT NULL, max_drift INTEGER NOT NULL, corr_speed INTEGER NOT NULL, corr_skip INTEGER NOT NULL,
                buffer_events INTEGER NOT NULL, PRIMARY KEY(dag, group_id)
            );
            """,
        ]);
    }

    public override string Slug => ModuleSlug;
    protected override bool HadVersielozeExport => true;
    public string Naam => "Watch Together";
    public IReadOnlyList<string> ItemTypes => [];
    public IReadOnlyList<string> EventTypes => ["media.watchgroup.ended", "media.watchgroup.degraded"];
    public IReadOnlyList<string> JobTypes => [];
    public IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens =>
        [
            new(Slug, "wt_group_meta", "HMAC van eigenaar-ID", "Eigenaarschap van een SyncPlay-groep", "Standaard 6 uur na einde", "verwijzing naar de eigenaar wissen"),
            new(Slug, "wt_metric_agg", "HMAC van gebruikers-ID", "Aantallen en tijden van de afspeeldrift per venster van 10 s", "30 dagen, daarna daggemiddelden 180 dagen (zonder HMAC)", "rijen met de HMAC wissen"),
            new(Slug, "wt_metric_dag", "geen", "Daggemiddelden van de afspeeldrift per groep, zonder gebruiker", "180 dagen", "geen persoonsgegevens: vervalt met de termijn"),
            new(Slug, "configuratie", "GuestUserIds", "Gastinstelling voor de zelftest", "Tot verwijdering van instelling of account", "account uit de gastenlijst wissen"),
        ];

    public IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];
    protected override Herstelplan LeesHerstel(BodyLezer lezer) => new(new JsonObject(), () =>
    {
        if (_db.Bestaat)
        {
            // Ook bij een lege overdracht wordt de bestaande Watch-database vóór bevestiging veiliggesteld.
            _db.MetImportkopie(_ => { }, _ => 0);
        }
    });

    public void ControleerOpslag() => _db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_group_meta"));
    public void WisSporen()
    {
        if (_db.Bestaat)
        {
            _db.WisSporen();
        }
    }

    // Dezelfde DB-vergrendeling ordent opstarten, gebruikersverwijdering, periodieke controles en purge.
    public void Start(DateTimeOffset nu)
    {
        if (!_db.Bestaat)
        {
            return;
        }

        _db.Met(v =>
        {
            if (!_gestart)
            {
                JlDatabase.Voer(v, "UPDATE wt_group_meta SET ended_at=$t, detected_by='startup', event_id=lower(hex(randomblob(16))) WHERE ended_at IS NULL", ("$t", nu.ToUnixTimeSeconds()));
                _gestart = true;
            }
        });
        VerzendEnRuimOp(nu);
    }

    public void Noteer(Guid groep, Guid? eigenaar, DateTimeOffset nu) => _db.Met(v =>
    {
        JlDatabase.Voer(v, "INSERT OR IGNORE INTO wt_group_meta(group_id, owner, created_at) VALUES($id,$e,$t)",
            ("$id", groep.ToString("N")), ("$e", eigenaar is Guid id ? Pseudoniem(id) : null), ("$t", nu.ToUnixTimeSeconds()));
        _gestart = true;
    });

    public IReadOnlyList<Guid> Actief() => !_db.Bestaat ? [] : _db.Met(v =>
        JlDatabase.Rijen(v, "SELECT group_id FROM wt_group_meta WHERE ended_at IS NULL").Select(r => Guid.Parse((string)r[0]!)).ToList());

    public (string Zichtbaarheid, bool Eigenaar, string Etag) LeesMeta(Guid groep, Guid gebruiker)
    {
        var rij = !_db.Bestaat ? null : _db.Met(v => JlDatabase.Rijen(v,
            "SELECT visibility, laggard_policy, owner FROM wt_group_meta WHERE group_id=$id AND ended_at IS NULL",
            ("$id", groep.ToString("N"))).SingleOrDefault());
        var zichtbaarheid = (string?)rij?[0] ?? "open";
        var beleid = (string?)rij?[1] ?? "wachten";
        var eigenaar = (string?)rij?[2];
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{groep:N}\n{zichtbaarheid}\n{beleid}\n{eigenaar}"));
        var isEigenaar = eigenaar is not null && _geheimen.Lees(Zout) is { } zout && eigenaar == Pseudoniem(gebruiker, zout);
        return (zichtbaarheid, isEigenaar, "\"w/" + Convert.ToHexStringLower(hash) + "\"");
    }

    public void Beeindig(Guid groep, string reden, DateTimeOffset nu) => _db.Met(v =>
        JlDatabase.Voer(v, "UPDATE wt_group_meta SET ended_at=$t, detected_by=$r, event_id=$event WHERE group_id=$id AND ended_at IS NULL",
            ("$t", nu.ToUnixTimeSeconds()), ("$r", reden), ("$event", Guid.NewGuid().ToString("N")), ("$id", groep.ToString("N"))));

    public void VerzendEnRuimOp(DateTimeOffset nu)
    {
        if (!_db.Bestaat)
        {
            return;
        }

        _db.Met(v =>
        {
            foreach (var rij in JlDatabase.Rijen(v, "SELECT group_id, ended_at-created_at, detected_by, event_id FROM wt_group_meta WHERE ended_at IS NOT NULL AND reported=0"))
            {
                var id = (string)rij[0]!;
                _outbox.Meld(Slug, "media.watchgroup.ended", "watch_group", "o_" + _geheimen.OpaakId(Slug, id),
                    new JsonObject { ["duration_s"] = Math.Max(0, (long)rij[1]!), ["detected_by"] = (string)rij[2]! },
                    vasteEventId: Guid.Parse((string)rij[3]!));
                JlDatabase.Voer(v, "UPDATE wt_group_meta SET reported=1 WHERE group_id=$id", ("$id", id));
            }

            JlDatabase.Voer(v, "DELETE FROM wt_group_meta WHERE reported=1 AND ended_at <= $grens", ("$grens", nu.AddHours(-_instellingen.GroepBewaarUren).ToUnixTimeSeconds()));
            RuimMetingenOp(v, nu);
        });
    }

    /// <summary>E10: bewaart één venster en dwingt hooguit één per 10 s per gebruiker af (de sleutel is de HMAC van het account; geen DeviceId of header, V-049).</summary>
    public void MeldTelemetrie(Guid gebruiker, WatchTelemetrie t, DateTimeOffset nu)
    {
        var lid = Pseudoniem(gebruiker);
        var sleutel = lid;
        var ms = nu.ToUnixTimeMilliseconds();
        lock (_tempo)
        {
            if (_tempo.TryGetValue(sleutel, out var vorige) && ms - vorige < TelemetrieIntervalMs)
            {
                throw Fouten.TeVeelVerzoeken((int)Math.Ceiling((TelemetrieIntervalMs - (ms - vorige)) / 1000.0));
            }

            // Verlopen sleutels hooguit eens per interval opruimen, zodat de teller niet groeit en een verzoek niet O(n) kost.
            if (ms - _tempoOpruim >= TelemetrieIntervalMs)
            {
                foreach (var oud in _tempo.Where(p => ms - p.Value >= TelemetrieIntervalMs).Select(p => p.Key).ToArray())
                {
                    _tempo.Remove(oud);
                }

                _tempoOpruim = ms;
            }

            _tempo[sleutel] = ms;
        }

        try
        {
            _db.Met(v => JlDatabase.Voer(v, """
                INSERT OR IGNORE INTO wt_metric_agg(lid, window_id, group_id, ontvangen, window_start, window_s, samples, drift_p50, drift_p95, drift_max,
                    corr_speed, corr_skip, buffer_events, player, seed)
                VALUES($l,$w,$g,$nu,$ws,$s,$n,$p50,$p95,$max,$cs,$ck,$b,$pl,$z)
                """, ("$l", lid), ("$w", t.Venster.ToString("N")), ("$g", t.Groep.ToString("N")), ("$nu", nu.ToUnixTimeSeconds()),
                ("$ws", t.Start.ToUnixTimeSeconds()), ("$s", t.VensterS), ("$n", t.Samples), ("$p50", t.P50), ("$p95", t.P95), ("$max", t.Max),
                ("$cs", t.Snelheid), ("$ck", t.Sprong), ("$b", t.Buffer), ("$pl", t.Speler), ("$z", t.Zaad)));
        }
        catch
        {
            lock (_tempo)
            {
                _tempo.Remove(sleutel);
            }

            throw;
        }
    }

    // Ruwe vensters 30 dagen, daarna per dag en groep zonder HMAC (180 dagen); F1.4.1.
    private static void RuimMetingenOp(Microsoft.Data.Sqlite.SqliteConnection v, DateTimeOffset nu)
    {
        var grens = nu.AddDays(-TelemetrieBewaarDagen).ToUnixTimeSeconds();
        JlDatabase.Voer(v, """
            INSERT INTO wt_metric_dag(dag, group_id, vensters, som_p50, som_p95, max_drift, corr_speed, corr_skip, buffer_events)
            SELECT ontvangen/86400, group_id, count(*), sum(drift_p50), sum(drift_p95), max(drift_max), sum(corr_speed), sum(corr_skip), sum(buffer_events)
            FROM wt_metric_agg WHERE ontvangen < $g GROUP BY ontvangen/86400, group_id
            ON CONFLICT(dag, group_id) DO UPDATE SET vensters=vensters+excluded.vensters, som_p50=som_p50+excluded.som_p50,
                som_p95=som_p95+excluded.som_p95, max_drift=max(max_drift, excluded.max_drift), corr_speed=corr_speed+excluded.corr_speed,
                corr_skip=corr_skip+excluded.corr_skip, buffer_events=buffer_events+excluded.buffer_events
            """, ("$g", grens));
        JlDatabase.Voer(v, "DELETE FROM wt_metric_agg WHERE ontvangen < $g", ("$g", grens));
        JlDatabase.Voer(v, "DELETE FROM wt_metric_dag WHERE dag < $d", ("$d", nu.AddDays(-DagBewaarDagen).ToUnixTimeSeconds() / 86400));
    }

    public int VerwijderGebruiker(Guid gebruiker)
    {
        _instellingen.VerwijderGast(gebruiker);
        return !_db.Bestaat || _geheimen.Lees(Zout) is null ? 0 : _db.Transactioneel(v =>
        {
            const string Sql = "UPDATE wt_group_meta SET owner=NULL WHERE owner=$g";
            const string MetingSql = "DELETE FROM wt_metric_agg WHERE lid=$g";
            var eigenaar = Pseudoniem(gebruiker);
            _db.OntkoppelInKopieen("wt_group_meta", Sql, eigenaar);
            _db.OntkoppelInKopieen("wt_metric_agg", MetingSql, eigenaar);
            return JlDatabase.Voer(v, Sql, ("$g", eigenaar)) + JlDatabase.Voer(v, MetingSql, ("$g", eigenaar));
        });
    }

    public int TelGebruiker(Guid gebruiker) => !_db.Bestaat ? 0 : _db.Met(v =>
        _geheimen.Lees(Zout) is null ? 0 : (int)(JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_group_meta WHERE owner=$e", ("$e", Pseudoniem(gebruiker)))
            + JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_metric_agg WHERE lid=$e", ("$e", Pseudoniem(gebruiker)))));

    public JsonObject Wis() => _db.Met(v =>
    {
        var aantal = JlDatabase.Voer(v, "DELETE FROM wt_group_meta");
        var metingen = JlDatabase.Voer(v, "DELETE FROM wt_metric_agg");
        var dagen = JlDatabase.Voer(v, "DELETE FROM wt_metric_dag");
        lock (_tempo)
        {
            _tempo.Clear();
        }

        _outbox.VerwijderModule(Slug);
        _geheimen.Verwijder(Zout);
        JlDatabase.Voer(v, "PRAGMA wal_checkpoint(TRUNCATE)");
        return new JsonObject { ["deleted"] = new JsonObject { ["wt_group_meta"] = aantal, ["wt_metric_agg"] = metingen, ["wt_metric_dag"] = dagen }, ["secret_removed"] = true };
    });

    private string Pseudoniem(Guid id) => Pseudoniem(id, _geheimen.LeesOfMaak(Zout, 32));

    private static string Pseudoniem(Guid id, byte[] zout) => Convert.ToHexStringLower(HMACSHA256.HashData(zout, id.ToByteArray()));
}

/// <summary>Eén telemetrievenster: alleen aantallen, tijden en vaste woorden.</summary>
internal sealed record WatchTelemetrie(Guid Groep, Guid Venster, DateTimeOffset Start, int VensterS, int Samples, int P50, int P95, int Max,
    int Snelheid, int Sprong, int Buffer, string Speler, string Zaad);
