using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.LiveTv;

/// <summary>
/// Routes van module LiveTv (B03-012): status, overlapcontrole vóór het plannen, opnames, instellingen (opnamepad, quotum, retentie, tuners,
/// gids) en opruimen. Alleen de persoonlijke beheerder (anders 403); module uit = 404 (Z-19), upstream Live TV blijft dan ongewijzigd.
/// </summary>
[Route("media/v1/livetv")]
public sealed class LiveTvController(IServiceProvider diensten) : ControllerBase
{
    private const int MaxDuurUren = 24;

    private LiveTvModule Module => diensten.GetRequiredService<LiveTvModule>();

    private OpnamePlanner Planner => diensten.GetRequiredService<OpnamePlanner>();

    private JlContext Context => JlContext.Van(HttpContext);

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>De status van de DVR-laag: aantallen per opnamestatus, instellingen in het kort en de gidsbron.</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("livetv.status")]
    public IActionResult Status() => JlResult.Ok(Module.Status(Nu));

    /// <summary>De instellingen met ETag.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("settings")]
    [JlRoute("livetv.settings.get")]
    public IActionResult LeesInstellingen()
    {
        var (waarde, etag) = Module.LeesDvr();
        return JlResult.Ok(Json(waarde), etag);
    }

    /// <summary>Vervangt de instellingen; het opnamepad wordt tegen de mediamappen getoetst voordat er iets wordt bewaard.</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("settings")]
    [JlRoute("livetv.settings.put")]
    public IActionResult SchrijfInstellingen()
    {
        var lezer = new BodyLezer(Context.Body);
        var pad = lezer.Tekst("recording_path", false, 1024);
        var quota = lezer.Geheel("quota_mb", true, 1, 10_000_000);
        var minVrij = lezer.Geheel("min_free_mb", true, 0, 1_000_000);
        var retentie = lezer.Geheel("retention_days", true, 1, 3650);
        var gpu = lezer.Geheel("gpu_lane_slots", true, 0, 16);
        var gids = lezer.Tekst("guide_url", false, 300);
        var tuners = new List<TunerInstelling>();
        if (lezer.Node("tuners", true) is JsonArray lijst)
        {
            if (lijst.Count > 32)
            {
                lezer.Fout("tuners", "bereik", "Hooguit 32 tuners.");
            }

            for (var i = 0; i < Math.Min(lijst.Count, 32); i++)
            {
                if (lijst[i] is not JsonObject o || o.Any(kv => kv.Key is not ("id" or "max_concurrent" or "url")))
                {
                    lezer.Fout($"tuners[{i}]", "type", "Verwacht {id, max_concurrent, url?}.");
                    continue;
                }

                var l = new BodyLezer(o);
                var id = l.Tekst("id", true, 64);
                var max = l.Geheel("max_concurrent", true, 1, 16);
                var url = l.Tekst("url", false, 300);
                try
                {
                    l.Klaar();
                }
                catch (JlException)
                {
                    lezer.Fout($"tuners[{i}]", "ongeldig", "Ongeldige tuner.");
                    continue;
                }

                if (url is not null && !DvrRegels.AdresToegestaan(url))
                {
                    lezer.Fout($"tuners[{i}].url", "adres_niet_toegestaan", "Alleen http(s) zonder inloggegevens en niet naar dit apparaat zelf of een link-local adres.");
                }

                if (tuners.Any(t => t.Id == id))
                {
                    lezer.Fout($"tuners[{i}].id", "dubbel", "Tuner-ID's moeten uniek zijn.");
                }

                tuners.Add(new TunerInstelling(id ?? string.Empty, max ?? 1, url));
            }
        }
        else if (Context.Body?["tuners"] is not null)
        {
            lezer.Fout("tuners", "type", "Verwacht een lijst.");
        }

        if (gids is not null && !DvrRegels.AdresToegestaan(gids))
        {
            lezer.Fout("guide_url", "adres_niet_toegestaan", "Alleen http(s) zonder inloggegevens en niet naar dit apparaat zelf of een link-local adres.");
        }

        lezer.Klaar();
        var (waarde, etag) = Module.SchrijfDvr(new DvrInstellingen(pad, quota!.Value, minVrij!.Value, retentie!.Value, gpu!.Value, tuners, gids), Context.IfMatch!);
        return JlResult.Ok(Json(waarde), etag);
    }

    /// <summary>Controleert vóór het plannen of een voorgenomen opname overlapt op beperkte tuner- of GPU-lanecapaciteit; plant niets.</summary>
    /// <returns>De overlap, de conflicterende opnames en de beperkingen.</returns>
    [HttpPost("overlap-check")]
    [JlRoute("livetv.overlap")]
    public async Task<IActionResult> Overlap()
    {
        var opname = LeesOpname(out var uitsluit, true);
        return JlResult.Ok(LiveTvModule.OverlapJson(await Module.OverlapAsync(opname, uitsluit, HttpContext.RequestAborted).ConfigureAwait(false)));
    }

    /// <summary>Opnames, nieuwste eerst; optioneel gefilterd op status.</summary>
    /// <returns>De opnames.</returns>
    [HttpGet("recordings")]
    [JlRoute("livetv.recordings.list")]
    public IActionResult Opnames()
    {
        var status = Request.Query.TryGetValue("status", out var s) ? s.ToString() : null;
        if (status is not null && !LiveTvModule.Statussen.Contains(status))
        {
            throw Fouten.Validatie(("status", "invalid", "Gebruik gepland, bezig, voltooid, mislukt, gestopt of vervallen."));
        }

        var limiet = 200;
        if (Request.Query.TryGetValue("limit", out var l) && (!int.TryParse(l.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out limiet) || limiet is < 1 or > 500))
        {
            throw Fouten.Validatie(("limit", "range", "Verwacht een geheel getal van 1 tot 500."));
        }

        return JlResult.Ok(new JsonObject { ["items"] = new JsonArray([.. Module.Lijst(status, limiet).Select(o => (JsonNode)LiveTvModule.Beeld(o))]) });
    }

    /// <summary>Plant een opname; geweigerd bij overlap, onveilige of ontbrekende opnamemap, vol quotum of te weinig vrije ruimte.</summary>
    /// <returns>De geplande opname.</returns>
    [HttpPost("recordings")]
    [JlRoute("livetv.recordings.create")]
    public IActionResult Plan() => JlResult.Ok(LiveTvModule.Beeld(Module.Plan(LeesOpname(out _), Nu)));

    /// <summary>Annuleert een geplande of lopende opname.</summary>
    /// <param name="recordingId">De opname.</param>
    /// <returns>De opname met de nieuwe status.</returns>
    [HttpPost("recordings/{recordingId}/cancel")]
    [JlRoute("livetv.recordings.cancel")]
    public IActionResult Annuleer([FromRoute] string recordingId)
    {
        var bestaand = Module.Zoek(recordingId) ?? throw Fouten.NietGevonden();
        if (!Planner.Annuleer(recordingId, Nu))
        {
            throw Fouten.Conflict("not_cancelable", new JsonObject { ["status"] = bestaand.Status });
        }

        return JlResult.Ok(LiveTvModule.Beeld(Module.Zoek(recordingId)!));
    }

    /// <summary>Ruimt nu de verlopen eigen opnamebestanden op (de planner doet dit ook zelf).</summary>
    /// <returns>Aantal opgeruimd en geweigerd.</returns>
    [HttpPost("retention/run")]
    [JlRoute("livetv.retention.run")]
    public IActionResult Opruimen() => JlResult.Ok(Planner.RuimOp(Nu));

    private static JsonObject Json(DvrInstellingen d) => new()
    {
        ["recording_path"] = d.OpnamePad,
        ["quota_mb"] = d.QuotaMb,
        ["min_free_mb"] = d.MinVrijMb,
        ["retention_days"] = d.RetentieDagen,
        ["gpu_lane_slots"] = d.GpuSlots,
        ["tuners"] = new JsonArray([.. d.Tuners.Select(t => (JsonNode)new JsonObject { ["id"] = t.Id, ["max_concurrent"] = t.MaxGelijktijdig, ["url"] = t.Url })]),
        ["guide_url"] = d.GidsUrl,
    };

    private Opname LeesOpname(out string? uitsluit, bool metUitsluiting = false)
    {
        var lezer = new BodyLezer(Context.Body);
        var titel = lezer.Tekst("title", true, 200);
        var kanaal = lezer.Tekst("channel_id", true, 64);
        var tuner = lezer.Tekst("tuner_id", true, 64);
        var start = Tijd(lezer, "start");
        var eind = Tijd(lezer, "end");
        var transcode = lezer.Bool("transcode", false) ?? false;
        if (start is { } s && eind is { } e && (e <= s || e - s > TimeSpan.FromHours(MaxDuurUren)))
        {
            lezer.Fout("end", "bereik", $"Het einde moet na de start liggen en hooguit {MaxDuurUren} uur later.");
        }

        if (eind is { } e2 && e2 <= Nu)
        {
            lezer.Fout("end", "verleden", "De opname ligt in het verleden.");
        }

        uitsluit = metUitsluiting ? lezer.Tekst("exclude_timer_id", false, 64) : null;
        lezer.Klaar();
        return new Opname(string.Empty, titel!, kanaal!, tuner!, start!.Value, eind!.Value, transcode, "gepland");
    }

    private static DateTimeOffset? Tijd(BodyLezer lezer, string naam)
    {
        var tekst = lezer.Tekst(naam, true, 40);
        if (tekst is null)
        {
            return null;
        }

        if (!DateTimeOffset.TryParse(tekst, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t))
        {
            lezer.Fout(naam, "tijd", "Verwacht een ISO-8601-tijd.");
            return null;
        }

        return t;
    }
}
