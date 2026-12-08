using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.LiveTv;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.LiveTv;

/// <summary>De instellingen van de DVR-laag; bewaard in livetv.db.</summary>
internal sealed record DvrInstellingen(string? OpnamePad, int QuotaMb, int MinVrijMb, int RetentieDagen, int GpuSlots, IReadOnlyList<TunerInstelling> Tuners, string? GidsUrl);

/// <summary>
/// Module LiveTv (B03-012, serverdeel): overlapdetectie vóór het plannen, status per opname met veilig hervatten na een herstart,
/// en bewaartermijn/quotum voor een eigen opnamemap buiten de mediamappen. Upstream Live TV (tuners, gids, planner) blijft
/// ongewijzigd; deze module houdt alleen een eigen administratie en grenzen. Zij haalt nooit een tuner- of gidsadres op.
/// </summary>
internal sealed class LiveTvModule : ModuleBasis
{
    public const string ModuleSlug = "livetv";

    private const string Schema = """
        CREATE TABLE dvr(id INTEGER PRIMARY KEY CHECK(id = 1), opnamepad TEXT, quota_mb INTEGER NOT NULL, min_vrij_mb INTEGER NOT NULL,
            retentie_dagen INTEGER NOT NULL, gpu_slots INTEGER NOT NULL, tuners TEXT NOT NULL, gids_url TEXT, versie INTEGER NOT NULL);
        CREATE TABLE opnamen(id TEXT PRIMARY KEY, titel TEXT NOT NULL, kanaal TEXT NOT NULL, tuner TEXT NOT NULL, start INTEGER NOT NULL,
            eind INTEGER NOT NULL, transcode INTEGER NOT NULL, status TEXT NOT NULL, reden TEXT, bestand TEXT, bytes INTEGER NOT NULL,
            gemaakt INTEGER NOT NULL, bijgewerkt INTEGER NOT NULL);
        CREATE INDEX opnamen_status ON opnamen(status, start);
        """;

    private readonly IMediaMappen _media;
    private readonly ILiveTvManager? _liveTv;
    private readonly ILogger<LiveTvModule>? _log;

    // Eén proces, één livetv.db: dit slot maakt controleren (overlap, quotum) en invoegen één ondeelbare stap.
    private readonly object _planSlot = new();

    public LiveTvModule(JlPaths paden, SecretStore geheimen, IMediaMappen media, ILiveTvManager? liveTv = null, ILogger<LiveTvModule>? log = null)
        : base(paden, ModuleSlug, 365, [Schema], geheimen,
            [
                new("dvr", "id", "opnamepad", "quota_mb", "min_vrij_mb", "retentie_dagen", "gpu_slots", "tuners", "gids_url", "versie"),
                new("opnamen", "id", "titel", "kanaal", "tuner", "start", "eind", "transcode", "status", "reden", "bestand", "bytes", "gemaakt", "bijgewerkt"),
            ])
    {
        _media = media;
        _liveTv = liveTv;
        _log = log;
    }

    public override string Naam => "Live-tv en DVR";

    public override IReadOnlyList<string> ItemTypes => [];

    public override IReadOnlyList<string> EventTypes => [];

    public override IReadOnlyList<string> JobTypes => [];

    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "opnamen", "titel en kanaal van een geplande of gemaakte opname (kijkvoorkeur, zonder account)", "overlap tonen, status en opruimen van eigen opnamebestanden",
            "tot de beheerder de gegevens wist; bestanden volgen de bewaartermijn", "geen accountkoppeling; wissen van de moduledata verwijdert de regels, niet de bestanden"),
    ];

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];

    public override int VerwijderGebruiker(Guid gebruiker) => 0;

    public override int TelGebruiker(Guid gebruiker) => 0;

    public IReadOnlyList<string> Mediamappen => _media.Paden();

    public override JsonObject Status(DateTimeOffset nu)
    {
        var d = LeesDvr().Waarde;
        return Db.Met(v =>
        {
            var telling = new JsonObject();
            foreach (var s in Statussen)
            {
                telling[s] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM opnamen WHERE status = $s", ("$s", s));
            }

            return new JsonObject
            {
                ["module"] = ModuleSlug,
                ["observed_at"] = Outbox.Iso(nu),
                ["recordings"] = telling,
                ["recording_path_configured"] = d.OpnamePad is not null,
                ["tuners"] = d.Tuners.Count,
                ["gpu_lane_slots"] = d.GpuSlots,
                ["guide"] = new JsonObject { ["source"] = "upstream", ["configured"] = d.GidsUrl is not null },
            };
        });
    }

    public static readonly string[] Statussen = ["gepland", "bezig", "voltooid", "mislukt", "gestopt", "vervallen"];

    private static string DvrEtag(long versie) => "\"livetv-dvr-" + versie.ToString(CultureInfo.InvariantCulture) + "\"";

    public (DvrInstellingen Waarde, string Etag) LeesDvr() => Db.Met(v =>
    {
        var rij = JlDatabase.Rijen(v, "SELECT opnamepad, quota_mb, min_vrij_mb, retentie_dagen, gpu_slots, tuners, gids_url, versie FROM dvr WHERE id = 1").FirstOrDefault();
        if (rij is null)
        {
            return (new DvrInstellingen(null, 10240, 1024, 14, 0, [], null), DvrEtag(0));
        }

        var tuners = (JsonNode.Parse((string)rij[5]!) as JsonArray ?? []).Select(t => new TunerInstelling(
            t!["id"]!.GetValue<string>(), t["max_concurrent"]!.GetValue<int>(), t["url"]?.GetValue<string>())).ToList();
        return (new DvrInstellingen(rij[0] as string, Convert.ToInt32(rij[1], CultureInfo.InvariantCulture), Convert.ToInt32(rij[2], CultureInfo.InvariantCulture),
            Convert.ToInt32(rij[3], CultureInfo.InvariantCulture), Convert.ToInt32(rij[4], CultureInfo.InvariantCulture), tuners, rij[6] as string),
            DvrEtag(Convert.ToInt64(rij[7], CultureInfo.InvariantCulture)));
    });

    /// <summary>
    /// Slaat de instellingen op. Het opnamepad wordt eerst echt getoetst (koppelingen gevolgd) tegen de mediamappen; een pad in, onder of boven
    /// een mediamap is 422 en er wordt niets aangemaakt of geschreven.
    /// </summary>
    public (DvrInstellingen Waarde, string Etag) SchrijfDvr(DvrInstellingen nieuw, string ifMatch)
    {
        // 412 = niets gedaan: eerst de If-Match, want ControleerPad maakt een map en een probebestand aan.
        var huidig = LeesDvr().Etag;
        if (!string.Equals(ifMatch, huidig, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(huidig);
        }

        if (nieuw.OpnamePad is not null)
        {
            ControleerPad(nieuw.OpnamePad, schrijfbaar: true);
            nieuw = nieuw with { OpnamePad = Path.GetFullPath(nieuw.OpnamePad).TrimEnd(Path.DirectorySeparatorChar) };
        }

        var tuners = new JsonArray([.. nieuw.Tuners.Select(t => (JsonNode)new JsonObject { ["id"] = t.Id, ["max_concurrent"] = t.MaxGelijktijdig, ["url"] = t.Url })]);
        Db.Transactioneel(v =>
        {
            var versie = JlDatabase.Getal(v, "SELECT COALESCE((SELECT versie FROM dvr WHERE id = 1), 0)");
            if (!string.Equals(ifMatch, DvrEtag(versie), StringComparison.Ordinal))
            {
                throw Fouten.PreconditieMislukt(DvrEtag(versie));
            }

            JlDatabase.Voer(v, "INSERT INTO dvr(id, opnamepad, quota_mb, min_vrij_mb, retentie_dagen, gpu_slots, tuners, gids_url, versie) VALUES(1, $p, $q, $m, $r, $g, $t, $u, 1) "
                + "ON CONFLICT(id) DO UPDATE SET opnamepad=$p, quota_mb=$q, min_vrij_mb=$m, retentie_dagen=$r, gpu_slots=$g, tuners=$t, gids_url=$u, versie=dvr.versie+1",
                ("$p", nieuw.OpnamePad), ("$q", nieuw.QuotaMb), ("$m", nieuw.MinVrijMb), ("$r", nieuw.RetentieDagen), ("$g", nieuw.GpuSlots),
                ("$t", tuners.ToJsonString()), ("$u", nieuw.GidsUrl));
        });
        return LeesDvr();
    }

    /// <summary>Toetst het pad tegen de mediamappen; bij <paramref name="schrijfbaar"/> maakt het de map aan en bewijst het dat schrijven kan.</summary>
    public void ControleerPad(string pad, bool schrijfbaar)
    {
        var uitslag = Opnamemap.Toets(pad, _media.Paden());
        if (uitslag != Opnamemap.Uitslag.Ok)
        {
            throw Fouten.Validatie(("recording_path", uitslag switch
            {
                Opnamemap.Uitslag.InMediamap => "in_media_folder",
                Opnamemap.Uitslag.BovenMediamap => "contains_media_folder",
                _ => "invalid_path",
            }, "Een opnamemap moet een eigen, schrijfbare map zijn buiten alle mediamappen."));
        }

        if (schrijfbaar && !Opnamemap.ProbeerSchrijfbaar(pad))
        {
            throw Fouten.Validatie(("recording_path", "not_writable", "De opnamemap is niet schrijfbaar."));
        }
    }

    public IReadOnlyList<Opname> Lijst(string? status = null, int limiet = 200) => Db.Met(v => JlDatabase.Rijen(v,
        "SELECT id, titel, kanaal, tuner, start, eind, transcode, status FROM opnamen WHERE ($s IS NULL OR status = $s) ORDER BY start DESC, id LIMIT $l",
        ("$s", status), ("$l", limiet)).Select(Naar).ToList());

    public Opname? Zoek(string id) => Db.Met(v => JlDatabase.Rijen(v,
        "SELECT id, titel, kanaal, tuner, start, eind, transcode, status FROM opnamen WHERE id = $i", ("$i", id)).Select(Naar).FirstOrDefault());

    private static Opname Naar(object?[] r) => new((string)r[0]!, (string)r[1]!, (string)r[2]!, (string)r[3]!,
        DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[4], CultureInfo.InvariantCulture)), DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[5], CultureInfo.InvariantCulture)),
        Convert.ToInt64(r[6], CultureInfo.InvariantCulture) == 1, (string)r[7]!);

    public OverlapUitkomst Overlap(Opname nieuw)
    {
        var d = LeesDvr().Waarde;
        return DvrRegels.ControleerOverlap(nieuw, Lijst(null, 5000).Where(o => DvrRegels.Bezet(o.Status)), d.Tuners, d.GpuSlots);
    }

    /// <summary>
    /// Overlapcontrole inclusief de upstream-timers van Live TV, strikt alleen-lezen (alleen <c>GetTimers</c>). Is Live TV er niet of gooit het een
    /// fout, dan geldt alleen de eigen administratie en volgt een waarschuwing. <paramref name="uitsluitId"/> sluit één timer of opname uit.
    /// </summary>
    public async Task<OverlapUitkomst> OverlapAsync(Opname nieuw, string? uitsluitId, CancellationToken ct)
    {
        var d = LeesDvr().Waarde;
        nieuw = nieuw with { Id = uitsluitId ?? nieuw.Id };
        var upstream = await LeesUpstreamAsync(ct).ConfigureAwait(false);
        return DvrRegels.ControleerOverlap(nieuw, Lijst(null, 5000).Where(o => DvrRegels.Bezet(o.Status)), d.Tuners, d.GpuSlots, upstream);
    }

    // Alleen geplande of lopende timers; de tijd loopt van start min pre-padding tot einde plus post-padding.
    private async Task<IReadOnlyList<Opname>> LeesUpstreamAsync(CancellationToken ct)
    {
        if (_liveTv is null)
        {
            return [];
        }

        try
        {
            var timers = await _liveTv.GetTimers(new TimerQuery(), ct).ConfigureAwait(false);
            return [.. timers.Items.Where(t => t.Status is RecordingStatus.New or RecordingStatus.InProgress or RecordingStatus.ConflictedOk).Select(t => new Opname(
                t.Id ?? string.Empty, t.Name ?? string.Empty, t.ChannelId.ToString("N", CultureInfo.InvariantCulture), string.Empty,
                Utc(t.StartDate).AddSeconds(-Math.Max(0, t.PrePaddingSeconds)), Utc(t.EndDate).AddSeconds(Math.Max(0, t.PostPaddingSeconds)),
                false, t.Status == RecordingStatus.InProgress ? "bezig" : "gepland", "upstream_timer"))];
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log?.LogWarning(e, "Jelly Leon: upstream Live TV-timers niet te lezen; de overlapcontrole gebruikt alleen de eigen opnames.");
            return [];
        }
    }

    private static DateTimeOffset Utc(DateTime t) => new(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime());

    /// <summary>
    /// Plant een opname, of weigert vooraf met niets geschreven: onbekende tuner (422), geen of onveilige opnamemap (422), overlap op beperkte
    /// capaciteit (409, met de conflicterende opnames), quotum of vrije ruimte op (409).
    /// </summary>
    public Opname Plan(Opname nieuw, DateTimeOffset nu)
    {
        lock (_planSlot)
        {
            return PlanOnderSlot(nieuw, nu);
        }
    }

    private Opname PlanOnderSlot(Opname nieuw, DateTimeOffset nu)
    {
        var d = LeesDvr().Waarde;
        if (!d.Tuners.Any(t => t.Id == nieuw.Tuner))
        {
            throw Fouten.Validatie(("tuner_id", "onbekend", "Deze tuner staat niet in de instellingen."));
        }

        if (d.OpnamePad is null)
        {
            throw Fouten.Validatie(("recording_path", "niet_ingesteld", "Stel eerst een opnamemap in."));
        }

        ControleerPad(d.OpnamePad, schrijfbaar: false);
        var uitkomst = Overlap(nieuw);
        if (uitkomst.Overlap)
        {
            throw Fouten.Conflict("recording_overlap", OverlapJson(uitkomst));
        }

        var gebruikt = Opnamemap.Grootte(d.OpnamePad);
        if (gebruikt >= d.QuotaMb * 1048576L)
        {
            throw Fouten.Conflict("recording_quota_full", new JsonObject { ["used_mb"] = gebruikt / 1048576, ["quota_mb"] = d.QuotaMb });
        }

        if (Schijfruimte.Vrij(d.OpnamePad) < d.MinVrijMb * 1048576L)
        {
            throw Fouten.Conflict("recording_disk_full", new JsonObject { ["min_free_mb"] = d.MinVrijMb });
        }

        var id = Guid.NewGuid().ToString("D");
        Db.Met(v => JlDatabase.Voer(v, "INSERT INTO opnamen(id, titel, kanaal, tuner, start, eind, transcode, status, bytes, gemaakt, bijgewerkt) VALUES($i,$t,$k,$u,$s,$e,$x,'gepland',0,$n,$n)",
            ("$i", id), ("$t", nieuw.Titel), ("$k", nieuw.Kanaal), ("$u", nieuw.Tuner), ("$s", nieuw.Start.ToUnixTimeSeconds()), ("$e", nieuw.Eind.ToUnixTimeSeconds()),
            ("$x", nieuw.Transcode ? 1 : 0), ("$n", nu.ToUnixTimeSeconds())));
        return nieuw with { Id = id, Status = "gepland" };
    }

    public static JsonObject OverlapJson(OverlapUitkomst u) => new()
    {
        ["overlap"] = u.Overlap,
        ["conflicts"] = new JsonArray([.. u.Conflicten.Select(c => (JsonNode)Conflict(c))]),
        ["constraints"] = new JsonArray([.. u.Beperkingen.Select(b => (JsonNode)new JsonObject { ["code"] = b.Code, ["tuner_id"] = b.Tuner, ["max"] = b.Max })]),
    };

    // Dezelfde vorm als Beeld plus de bron; een upstream-timer heeft geen plugin-tuner (tuner_id null).
    private static JsonObject Conflict(Opname o)
    {
        var j = Beeld(o);
        j["source"] = o.Bron;
        if (o.Bron != "plugin")
        {
            j["tuner_id"] = null;
        }

        return j;
    }

    public static JsonObject Beeld(Opname o) => new()
    {
        ["id"] = o.Id,
        ["title"] = o.Titel,
        ["channel_id"] = o.Kanaal,
        ["tuner_id"] = o.Tuner,
        ["start"] = Outbox.Iso(o.Start),
        ["end"] = Outbox.Iso(o.Eind),
        ["transcode"] = o.Transcode,
        ["status"] = o.Status,
    };

    /// <summary>Zet de status alleen als de huidige status nog <paramref name="van"/> is (compare-and-set); waar = deze aanroep won.</summary>
    public bool Zet(string id, string van, string naar, DateTimeOffset nu, string? reden = null, string? bestand = null, long bytes = 0) => Db.Met(v =>
        JlDatabase.Voer(v, "UPDATE opnamen SET status=$n, reden=$r, bestand=COALESCE($b, bestand), bytes=MAX(bytes,$y), bijgewerkt=$t WHERE id=$i AND status=$v",
            ("$n", naar), ("$r", reden), ("$b", bestand), ("$y", bytes), ("$t", nu.ToUnixTimeSeconds()), ("$i", id), ("$v", van)) == 1);

    /// <summary>Voltooide opnames met een bestand waarvan de bewaartermijn voorbij is: (id, bestand).</summary>
    public IReadOnlyList<(string Id, string Bestand)> Verlopen(DateTimeOffset nu, int dagen) => Db.Met(v => JlDatabase.Rijen(v,
        "SELECT id, COALESCE(bestand, '') FROM opnamen WHERE status = 'voltooid' AND eind < $g",
        ("$g", nu.AddDays(-dagen).ToUnixTimeSeconds())).Select(r => ((string)r[0]!, (string)r[1]!)).ToList());

    public string? Bestand(string id) => Db.Met(v => JlDatabase.Scalar(v, "SELECT bestand FROM opnamen WHERE id = $i", ("$i", id)) as string);
}
