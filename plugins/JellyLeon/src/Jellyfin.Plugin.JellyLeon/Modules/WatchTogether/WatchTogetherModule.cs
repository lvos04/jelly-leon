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

    /// <summary>BG-11 (genomen 2026-11-27, optie 1): een nieuwe groep is standaard alleen voor het huishouden zichtbaar.</summary>
    public const string StandaardZichtbaarheid = "huishouden";
    public const int MaxUitnodigingenPerUur = 20;

    /// <summary>Het connector-itemtype voor de Hub (B03-029): alleen aantallen.</summary>
    public const string StatsType = "watch_together_stats";

    private static readonly string[] _blokkadeRedenen = ["kid_vpn_mix", "not_invited"];
    private static readonly string[] _degradedRedenen = ["laggard", "follower_lost"];
    private const int AuditBewaarDagen = 180;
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

    /// <summary>De levende stand (decorator, sessies, volgers) voor de Hub-items; ingesteld door de registratie. Zonder bron blijft de stand onbekend.</summary>
    internal Func<WatchLive>? Live { get; set; }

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
            // B03-022 (S-G3-17): alleen toevoegend. Uitnodigingen met de twee gebruikers-ID's (verwijderd bij UserDeleted),
            // audit met HMAC's (bij UserDeleted ingekort tot verwijderd-<hmac8>).
            """
            ALTER TABLE wt_group_meta ADD COLUMN laggard_grace_s INTEGER NOT NULL DEFAULT 10;
            CREATE TABLE wt_invite(
                invite_id TEXT PRIMARY KEY, group_id TEXT NOT NULL, uitnodiger TEXT NOT NULL, genodigde TEXT NOT NULL,
                status TEXT NOT NULL, aangemaakt INTEGER NOT NULL, verloopt INTEGER NOT NULL
            );
            CREATE INDEX wt_invite_genodigde ON wt_invite(genodigde, group_id);
            CREATE INDEX wt_invite_uitnodiger ON wt_invite(uitnodiger, aangemaakt);
            CREATE TABLE wt_audit(
                id INTEGER PRIMARY KEY AUTOINCREMENT, tijd INTEGER NOT NULL, actie TEXT NOT NULL, group_id TEXT NOT NULL,
                actor TEXT, doel TEXT, waarde TEXT
            );
            CREATE INDEX wt_audit_tijd ON wt_audit(tijd);
            """,
        ]);
    }

    public override string Slug => ModuleSlug;
    protected override bool HadVersielozeExport => true;
    public string Naam => "Watch Together";
    public IReadOnlyList<string> ItemTypes => [StatsType];
    public IReadOnlyList<string> EventTypes => ["media.watchgroup.started", "media.watchgroup.ended", "media.watchgroup.degraded", "media.watchgroup.blocked"];
    public IReadOnlyList<string> JobTypes => [];
    public IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens =>
        [
            new(Slug, "wt_group_meta", "HMAC van eigenaar-ID", "Eigenaarschap van een SyncPlay-groep", "Standaard 6 uur na einde", "verwijzing naar de eigenaar wissen"),
            new(Slug, "wt_metric_agg", "HMAC van gebruikers-ID", "Aantallen en tijden van de afspeeldrift per venster van 10 s", "30 dagen, daarna daggemiddelden 180 dagen (zonder HMAC)", "rijen met de HMAC wissen"),
            new(Slug, "wt_metric_dag", "geen", "Daggemiddelden van de afspeeldrift per groep, zonder gebruiker", "180 dagen", "geen persoonsgegevens: vervalt met de termijn"),
            new(Slug, "wt_invite", "gebruikers-ID van uitnodiger en genodigde", "Openstaande en afgehandelde uitnodigingen voor een groep", "Tot de vervaltijd + 24 uur", "rijen van en aan dat account wissen"),
            new(Slug, "wt_audit", "HMAC van actor en doel", "Wie zichtbaarheid zette, uitnodigde, introk of een deelnemer verwijderde", "180 dagen", "HMAC inkorten tot verwijderd-<hmac8>"),
            new(Slug, "configuratie", "GuestUserIds", "Gastinstelling voor de zelftest", "Tot verwijdering van instelling of account", "account uit de gastenlijst wissen"),
            new(Slug, "configuratie", "KidGuardians", "Verzorgers per kind: met wie een kind samen kijkt (B03-023)", "Tot verwijdering van instelling of account", "account als kind en als verzorger uit de lijst wissen"),
        ];

    /// <summary>
    /// B03-029: één item met alleen aantallen. Is de decorator-status niet te bepalen (geen bron of een fout), dan staat er <c>unknown</c>
    /// en nooit een goede status. De p95-drift is de 95e percentiel van de p95-waarden van de vensters van de laatste 24 uur
    /// (nearest-rank); zonder vensters <c>null</c>. <c>laggard_events_24h</c> telt de bufferingen die de vensters melden.
    /// </summary>
    public IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu)
    {
        WatchLive? live = null;
        try
        {
            live = Live?.Invoke();
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException)
        {
            // Onbekend, geen gesimuleerd succes: de status hieronder wordt unknown.
        }

        var (p95, haperingen) = Drift24u(nu);
        var groepen = live?.Groepen ?? [];
        return
        [
            new JsonObject
            {
                ["id"] = StatsType, // één item per server; het ID is de vaste naam, nooit een groep of gebruiker
                ["type"] = StatsType,
                ["observed_at"] = Outbox.Iso(nu),
                ["active_groups"] = Actief().Count,
                ["participants"] = groepen.Sum(g => g.Deelnemers),
                ["followers"] = groepen.Sum(g => g.Volgers),
                ["vpn_participants"] = groepen.Sum(g => g.Vpn),
                ["external_participants"] = groepen.Sum(g => g.Extern),
                ["transcoding_participants"] = groepen.Sum(g => g.Transcoderend),
                ["p95_drift_ms_24h"] = p95,
                ["laggard_events_24h"] = haperingen,
                ["decorator_active"] = live?.DecoratorActief ?? false,
                ["decorator_status"] = live?.DecoratorStatus ?? "unknown",
            },
        ];
    }

    /// <summary>Het p95 van de venster-p95's en de som van de bufferingen over de laatste 24 uur.</summary>
    private (long? P95, long Haperingen) Drift24u(DateTimeOffset nu) => !_db.Bestaat ? (null, 0) : _db.Met(v =>
    {
        var grens = nu.AddHours(-24).ToUnixTimeSeconds();
        var waarden = JlDatabase.Rijen(v, "SELECT drift_p95 FROM wt_metric_agg WHERE ontvangen >= $g ORDER BY drift_p95", ("$g", grens)).Select(r => (long)r[0]!).ToList();
        var haperingen = JlDatabase.Getal(v, "SELECT COALESCE(SUM(buffer_events), 0) FROM wt_metric_agg WHERE ontvangen >= $g", ("$g", grens));
        return (waarden.Count == 0 ? (long?)null : waarden[(int)Math.Ceiling(waarden.Count * 0.95) - 1], haperingen);
    });

    /// <summary>
    /// <c>media.watchgroup.started</c>: de groep heeft twee of meer deelnemers. Het event-ID volgt uit de groep, zodat een tweede melding
    /// voor dezelfde groep door de outbox wordt ontdubbeld. Alleen aantallen en de zichtbaarheid.
    /// </summary>
    internal void MeldStart(WatchGroepStand stand) => _outbox.Meld(Slug, "media.watchgroup.started", "watch_group", GroepRef(stand.Groep),
        new JsonObject
        {
            ["participants"] = stand.Deelnemers,
            ["followers"] = stand.Volgers,
            ["vpn"] = stand.Vpn,
            ["external"] = stand.Extern,
            ["visibility"] = LeesMeta(stand.Groep, Guid.Empty).Zichtbaarheid,
        }, vasteEventId: VastId("wt-start", stand.Groep.ToString("N")));

    /// <summary>
    /// <c>media.watchgroup.blocked</c>: een join is geweigerd (<c>kid_vpn_mix</c> bij de kinderregel, <c>not_invited</c> bij zichtbaarheid of uitnodiging).
    /// Ontdubbeld per groep, reden en tijdvak van 5 minuten, zodat herhaald proberen de outbox niet vult. Nooit een gebruiker of sessie.
    /// </summary>
    internal void MeldBlokkade(Guid groep, string reden, DateTimeOffset nu)
    {
        if (!_blokkadeRedenen.Contains(reden))
        {
            throw new ArgumentException("Onbekende blokkaderedenen worden geweigerd.", nameof(reden));
        }

        _outbox.Meld(Slug, "media.watchgroup.blocked", "watch_group", GroepRef(groep), new JsonObject { ["reason"] = reden },
            vasteEventId: VastId("wt-blocked", $"{groep:N}|{reden}|{nu.ToUnixTimeSeconds() / 300}"));
    }

    /// <summary><c>media.watchgroup.degraded</c> voor een groep: <c>laggard</c> (haperbeleid toegepast, waarde = wachttijd in s) of <c>follower_lost</c>.</summary>
    internal void MeldDegraded(Guid groep, string reden, long waarde)
    {
        if (!_degradedRedenen.Contains(reden))
        {
            throw new ArgumentException("Onbekende degraded-redenen worden geweigerd.", nameof(reden));
        }

        _outbox.Meld(Slug, "media.watchgroup.degraded", "watch_group", GroepRef(groep), new JsonObject { ["reason"] = reden, ["value"] = waarde });
    }

    private string GroepRef(Guid groep) => "o_" + _geheimen.OpaakId(Slug, groep.ToString("N"));

    private static Guid VastId(string soort, string sleutel) => new(SHA256.HashData(Encoding.UTF8.GetBytes(soort + "|" + sleutel))[..16]);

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
        // B03-025: een nieuwe groep krijgt het haperbeleid van de server (BG-13: standaard wachten).
        var (beleid, wachttijd) = _instellingen.Haperbeleid;
        JlDatabase.Voer(v, "INSERT OR IGNORE INTO wt_group_meta(group_id, owner, created_at, visibility, laggard_policy, laggard_grace_s) VALUES($id,$e,$t,$z,$b,$w)",
            ("$id", groep.ToString("N")), ("$e", eigenaar is Guid id ? Pseudoniem(id) : null), ("$t", nu.ToUnixTimeSeconds()), ("$z", StandaardZichtbaarheid),
            ("$b", beleid), ("$w", wachttijd));
        _gestart = true;
    });

    public IReadOnlyList<Guid> Actief() => !_db.Bestaat ? [] : _db.Met(v =>
        JlDatabase.Rijen(v, "SELECT group_id FROM wt_group_meta WHERE ended_at IS NULL").Select(r => Guid.Parse((string)r[0]!)).ToList());

    /// <summary>De metadata van een lopende groep; zonder rij (groep van vóór het aanzetten) de standaard van BG-11.</summary>
    public WatchMeta LeesMeta(Guid groep, Guid gebruiker) => !_db.Bestaat ? Meta(null, groep, gebruiker) : _db.Met(v => Meta(v, groep, gebruiker));

    /// <summary>E3: zet zichtbaarheid en haperbeleid als If-Match past (anders 412 met de huidige ETag).</summary>
    public WatchMeta ZetMeta(Guid groep, Guid actor, string ifMatch, string zichtbaarheid, string beleid, int wachttijd, DateTimeOffset nu) => _db.Transactioneel(v =>
    {
        var huidig = Meta(v, groep, actor);
        if (!string.Equals(huidig.Etag, ifMatch, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(huidig.Etag);
        }

        JlDatabase.Voer(v, "INSERT OR IGNORE INTO wt_group_meta(group_id, owner, created_at, visibility) VALUES($id,NULL,$t,$z)",
            ("$id", groep.ToString("N")), ("$t", nu.ToUnixTimeSeconds()), ("$z", StandaardZichtbaarheid));
        JlDatabase.Voer(v, "UPDATE wt_group_meta SET visibility=$z, laggard_policy=$b, laggard_grace_s=$w WHERE group_id=$id",
            ("$z", zichtbaarheid), ("$b", beleid), ("$w", wachttijd), ("$id", groep.ToString("N")));
        Audit(v, "visibility_set", groep, actor, null, zichtbaarheid, nu);
        return Meta(v, groep, actor);
    });

    private WatchMeta Meta(Microsoft.Data.Sqlite.SqliteConnection? v, Guid groep, Guid gebruiker)
    {
        var rij = v is null ? null : JlDatabase.Rijen(v,
            "SELECT visibility, laggard_policy, owner, laggard_grace_s FROM wt_group_meta WHERE group_id=$id AND ended_at IS NULL",
            ("$id", groep.ToString("N"))).SingleOrDefault();
        var zichtbaarheid = (string?)rij?[0] ?? StandaardZichtbaarheid;
        var beleid = (string?)rij?[1] ?? _instellingen.Haperbeleid.Beleid;
        var eigenaar = (string?)rij?[2];
        var wachttijd = (int)((long?)rij?[3] ?? _instellingen.Haperbeleid.Wachttijd);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{groep:N}\n{zichtbaarheid}\n{beleid}\n{wachttijd}\n{eigenaar}"));
        var isEigenaar = eigenaar is not null && _geheimen.Lees(Zout) is { } zout && eigenaar == Pseudoniem(gebruiker, zout);
        return new WatchMeta(zichtbaarheid, beleid, wachttijd, isEigenaar, "\"w/" + Convert.ToHexStringLower(hash) + "\"");
    }

    /// <summary>Waar als de gebruiker voor deze groep een openstaande, niet verlopen uitnodiging heeft.</summary>
    public bool HeeftOpenUitnodiging(Guid groep, Guid gebruiker, DateTimeOffset nu) => _db.Bestaat && _db.Met(v =>
        JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite WHERE group_id=$g AND genodigde=$u AND status='open' AND verloopt > $nu",
            ("$g", groep.ToString("N")), ("$u", gebruiker.ToString("N")), ("$nu", nu.ToUnixTimeSeconds())) > 0);

    /// <summary>E4: maakt per genodigde één openstaande uitnodiging (een bestaande blijft staan, zonder tweede melding).</summary>
    /// <returns>Per genodigde de uitnodiging en of die nieuw is.</returns>
    public IReadOnlyList<(WatchUitnodiging Uitnodiging, bool Nieuw)> Nodig(Guid groep, Guid uitnodiger, IReadOnlyList<Guid> genodigden, int minuten, DateTimeOffset nu) => _db.Transactioneel(v =>
    {
        var t = nu.ToUnixTimeSeconds();
        var bestaand = genodigden.Select(g => Lees(v, "group_id=$g AND genodigde=$u AND status='open' AND verloopt > $nu",
            ("$g", groep.ToString("N")), ("$u", g.ToString("N")), ("$nu", t)).FirstOrDefault()).ToList();
        var nieuw = bestaand.Count(b => b is null);
        var recent = JlDatabase.Rijen(v, "SELECT aangemaakt FROM wt_invite WHERE uitnodiger=$u AND aangemaakt > $grens ORDER BY aangemaakt",
            ("$u", uitnodiger.ToString("N")), ("$grens", t - 3600)).Select(r => (long)r[0]!).ToList();
        if (nieuw > 0 && recent.Count + nieuw > MaxUitnodigingenPerUur)
        {
            // Na de oudste uitnodiging binnen het uur komt er weer ruimte (bij een batch groter dan de limiet een uur).
            throw Fouten.TeVeelVerzoeken(recent.Count == 0 ? 3600 : (int)Math.Max(1, recent[0] + 3600 - t));
        }

        var uit = new List<(WatchUitnodiging, bool)>();
        for (var i = 0; i < genodigden.Count; i++)
        {
            if (bestaand[i] is { } oud)
            {
                uit.Add((oud, false));
                continue;
            }

            var id = Guid.NewGuid();
            JlDatabase.Voer(v, "INSERT INTO wt_invite(invite_id, group_id, uitnodiger, genodigde, status, aangemaakt, verloopt) VALUES($i,$g,$van,$aan,'open',$t,$v)",
                ("$i", id.ToString("N")), ("$g", groep.ToString("N")), ("$van", uitnodiger.ToString("N")), ("$aan", genodigden[i].ToString("N")),
                ("$t", t), ("$v", t + (minuten * 60L)));
            Audit(v, "invite_created", groep, uitnodiger, genodigden[i], null, nu);
            uit.Add((new WatchUitnodiging(id, groep, uitnodiger, genodigden[i], "open", nu.AddMinutes(minuten)), true));
        }

        return (IReadOnlyList<(WatchUitnodiging, bool)>)uit;
    });

    /// <summary>Eén uitnodiging met de status zoals de gebruiker hem ziet (open na de vervaltijd = verlopen).</summary>
    public WatchUitnodiging? Uitnodiging(Guid id, DateTimeOffset nu) => !_db.Bestaat ? null : _db.Met(v =>
        Lees(v, "invite_id=$i", ("$i", id.ToString("N"))).Select(u => Actueel(u, nu)).FirstOrDefault());

    /// <summary>E6: de uitnodigingen aan deze gebruiker, nieuwste eerst.</summary>
    public IReadOnlyList<WatchUitnodiging> Uitnodigingen(Guid genodigde, DateTimeOffset nu) => !_db.Bestaat ? [] : _db.Met(v =>
        Lees(v, "genodigde=$u ORDER BY aangemaakt DESC, invite_id", ("$u", genodigde.ToString("N"))).Select(u => Actueel(u, nu)).ToList());

    /// <summary>Zet een openstaande, niet verlopen uitnodiging op een eindstatus. Geeft de status daarna.</summary>
    public string ZetStatus(Guid id, string status, Guid actor, string? auditActie, DateTimeOffset nu) => _db.Transactioneel(v =>
    {
        var gewijzigd = JlDatabase.Voer(v, "UPDATE wt_invite SET status=$s WHERE invite_id=$i AND status='open' AND verloopt > $nu",
            ("$s", status), ("$i", id.ToString("N")), ("$nu", nu.ToUnixTimeSeconds()));
        var na = Lees(v, "invite_id=$i", ("$i", id.ToString("N"))).Single();
        if (gewijzigd > 0 && auditActie is not null)
        {
            Audit(v, auditActie, na.Groep, actor, na.Genodigde, null, nu);
        }

        return Actueel(na, nu).Status;
    });

    /// <summary>Een upstream-Join door de genodigde geldt als accepteren.</summary>
    public void Accepteer(Guid groep, Guid gebruiker, DateTimeOffset nu) => _db.Met(v => JlDatabase.Voer(v,
        "UPDATE wt_invite SET status='geaccepteerd' WHERE group_id=$g AND genodigde=$u AND status='open' AND verloopt > $nu",
        ("$g", groep.ToString("N")), ("$u", gebruiker.ToString("N")), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>E8: trekt openstaande uitnodigingen van de deelnemer in en legt de verwijdering vast, vóór de upstream-LeaveGroup.</summary>
    public void NoteerVerwijdering(Guid groep, Guid actor, Guid deelnemer, DateTimeOffset nu) => _db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "UPDATE wt_invite SET status='ingetrokken' WHERE group_id=$g AND genodigde=$u AND status='open'",
            ("$g", groep.ToString("N")), ("$u", deelnemer.ToString("N")));
        Audit(v, "participant_removed", groep, actor, deelnemer, null, nu);
    });

    /// <summary>Waar als de module deze groep als beëindigd kent.</summary>
    public bool IsBeeindigd(Guid groep) => _db.Bestaat && _db.Met(v =>
        JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_group_meta WHERE group_id=$g AND ended_at IS NOT NULL", ("$g", groep.ToString("N"))) > 0);

    /// <summary>Het deelnemer-ID uit E8/E9: de eerste 16 tekens van de HMAC van het account (geen gebruikers-ID naar buiten).</summary>
    public string DeelnemerId(Guid gebruiker) => Pseudoniem(gebruiker)[..16];

    private static IEnumerable<WatchUitnodiging> Lees(Microsoft.Data.Sqlite.SqliteConnection v, string waar, params (string, object?)[] parameters) =>
        JlDatabase.Rijen(v, "SELECT invite_id, group_id, uitnodiger, genodigde, status, verloopt FROM wt_invite WHERE " + waar, parameters)
            .Select(r => new WatchUitnodiging(Guid.Parse((string)r[0]!), Guid.Parse((string)r[1]!), Guid.Parse((string)r[2]!), Guid.Parse((string)r[3]!),
                (string)r[4]!, DateTimeOffset.FromUnixTimeSeconds((long)r[5]!)));

    private static WatchUitnodiging Actueel(WatchUitnodiging u, DateTimeOffset nu) =>
        u.Status == "open" && u.Verloopt <= nu ? u with { Status = "verlopen" } : u;

    private void Audit(Microsoft.Data.Sqlite.SqliteConnection v, string actie, Guid groep, Guid actor, Guid? doel, string? waarde, DateTimeOffset nu) =>
        JlDatabase.Voer(v, "INSERT INTO wt_audit(tijd, actie, group_id, actor, doel, waarde) VALUES($t,$a,$g,$actor,$doel,$w)",
            ("$t", nu.ToUnixTimeSeconds()), ("$a", actie), ("$g", groep.ToString("N")), ("$actor", AuditPseudoniem(actor)),
            ("$doel", doel is Guid d ? AuditPseudoniem(d) : null), ("$w", waarde));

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
            JlDatabase.Voer(v, "DELETE FROM wt_invite WHERE verloopt <= $grens", ("$grens", nu.AddHours(-24).ToUnixTimeSeconds()));
            JlDatabase.Voer(v, "DELETE FROM wt_audit WHERE tijd < $grens", ("$grens", nu.AddDays(-AuditBewaarDagen).ToUnixTimeSeconds()));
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
        _instellingen.VerwijderVerzorger(gebruiker);
        if (!_db.Bestaat)
        {
            return 0;
        }

        const string UitnodigingSql = "DELETE FROM wt_invite WHERE uitnodiger=$g OR genodigde=$g";
        var id = gebruiker.ToString("N");
        var zout = _geheimen.Lees(Zout);
        return _db.Transactioneel(v =>
        {
            _db.OntkoppelInKopieen("wt_invite", UitnodigingSql, id);
            var aantal = JlDatabase.Voer(v, UitnodigingSql, ("$g", id));
            if (zout is null)
            {
                return aantal;
            }

            const string Sql = "UPDATE wt_group_meta SET owner=NULL WHERE owner=$g";
            const string MetingSql = "DELETE FROM wt_metric_agg WHERE lid=$g";
            // Audit blijft 180 dagen bestaan, maar zonder koppeling: de volledige HMAC wordt verwijderd-<hmac8>.
            const string AuditSql = "UPDATE wt_audit SET actor=CASE WHEN actor=$g THEN 'verwijderd-'||substr($g,1,8) ELSE actor END, "
                + "doel=CASE WHEN doel=$g THEN 'verwijderd-'||substr($g,1,8) ELSE doel END WHERE actor=$g OR doel=$g";
            var eigenaar = Pseudoniem(gebruiker, zout);
            _db.OntkoppelInKopieen("wt_group_meta", Sql, eigenaar);
            _db.OntkoppelInKopieen("wt_metric_agg", MetingSql, eigenaar);
            var auditor = AuditPseudoniem(gebruiker, zout);
            _db.OntkoppelInKopieen("wt_audit", AuditSql, auditor);
            return aantal + JlDatabase.Voer(v, Sql, ("$g", eigenaar)) + JlDatabase.Voer(v, MetingSql, ("$g", eigenaar)) + JlDatabase.Voer(v, AuditSql, ("$g", auditor));
        });
    }

    public int TelGebruiker(Guid gebruiker) => !_db.Bestaat ? 0 : _db.Met(v =>
    {
        var id = gebruiker.ToString("N");
        var aantal = (int)JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite WHERE uitnodiger=$g OR genodigde=$g", ("$g", id));
        if (_geheimen.Lees(Zout) is not { } zout)
        {
            return aantal;
        }

        var p = Pseudoniem(gebruiker, zout);
        return aantal + (int)(JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_group_meta WHERE owner=$e", ("$e", p))
            + JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_metric_agg WHERE lid=$e", ("$e", p))
            + JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_audit WHERE actor=$e OR doel=$e", ("$e", AuditPseudoniem(gebruiker, zout))));
    });

    public JsonObject Wis() => _db.Met(v =>
    {
        var aantal = JlDatabase.Voer(v, "DELETE FROM wt_group_meta");
        var metingen = JlDatabase.Voer(v, "DELETE FROM wt_metric_agg");
        var dagen = JlDatabase.Voer(v, "DELETE FROM wt_metric_dag");
        var uitnodigingen = JlDatabase.Voer(v, "DELETE FROM wt_invite");
        var audit = JlDatabase.Voer(v, "DELETE FROM wt_audit");
        lock (_tempo)
        {
            _tempo.Clear();
        }

        _outbox.VerwijderModule(Slug);
        _geheimen.Verwijder(Zout);
        JlDatabase.Voer(v, "PRAGMA wal_checkpoint(TRUNCATE)");
        return new JsonObject { ["deleted"] = new JsonObject { ["wt_group_meta"] = aantal, ["wt_metric_agg"] = metingen, ["wt_metric_dag"] = dagen, ["wt_invite"] = uitnodigingen, ["wt_audit"] = audit }, ["secret_removed"] = true };
    });

    private string Pseudoniem(Guid id) => Pseudoniem(id, _geheimen.LeesOfMaak(Zout, 32));

    private static string Pseudoniem(Guid id, byte[] zout) => Convert.ToHexStringLower(HMACSHA256.HashData(zout, id.ToByteArray()));

    // Eigen doellabel: een auditregel (ook verwijderd-<hmac8>) is niet terug te koppelen aan de participant_id van E9.
    private string AuditPseudoniem(Guid id) => AuditPseudoniem(id, _geheimen.LeesOfMaak(Zout, 32));

    private static string AuditPseudoniem(Guid id, byte[] zout) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(zout, (byte[])[.. "wt-audit\n"u8, .. id.ToByteArray()]));
}

/// <summary>De Jelly Leon-metadata van een groep zoals één gebruiker hem ziet.</summary>
internal sealed record WatchMeta(string Zichtbaarheid, string Beleid, int Wachttijd, bool Eigenaar, string Etag);

/// <summary>Eén uitnodiging (E4–E7). Status: open, geaccepteerd, afgewezen, verlopen of ingetrokken.</summary>
internal sealed record WatchUitnodiging(Guid Id, Guid Groep, Guid Uitnodiger, Guid Genodigde, string Status, DateTimeOffset Verloopt);

/// <summary>Eén telemetrievenster: alleen aantallen, tijden en vaste woorden.</summary>
internal sealed record WatchTelemetrie(Guid Groep, Guid Venster, DateTimeOffset Start, int VensterS, int Samples, int P50, int P95, int Max,
    int Snelheid, int Sprong, int Buffer, string Speler, string Zaad);

/// <summary>De levende stand van één groep: alleen aantallen.</summary>
internal sealed record WatchGroepStand(Guid Groep, int Deelnemers, int Volgers, int Vpn, int Extern, int Transcoderend);

/// <summary>De levende stand van Watch Together voor de Hub-items en het started-event.</summary>
internal sealed record WatchLive(bool DecoratorActief, string DecoratorStatus, IReadOnlyList<WatchGroepStand> Groepen);
