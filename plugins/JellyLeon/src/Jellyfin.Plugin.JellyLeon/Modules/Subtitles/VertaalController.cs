using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// De vertaalroutes van module Subtitles (F3.5.2 routes 2, 3 en 12; S-P5-102, S-P5-104). Vertalen staat standaard uit: dan 501
/// <c>capability_unavailable</c>; een onbereikbare motor geeft 503 <c>engine_unavailable</c> met <c>Retry-After</c>. Module uit = 404.
/// </summary>
[Route("media/v1/subtitles")]
public sealed class VertaalController(IServiceProvider diensten) : ControllerBase
{
    private static readonly string[] _engels = ["en", "eng"];

    private MtVertaalClient Motor => diensten.GetRequiredService<MtVertaalClient>();

    private SubtitlesModule Module => diensten.GetRequiredService<SubtitlesModule>();

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>Vraagt een machinevertaling aan (route 2). Alleen <c>translate</c> naar <c>nl</c>, uit een extern Engels SRT-bestand.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>202 met de taak.</returns>
    [HttpPost("items/{itemId}/jobs")]
    [JlRoute("subtitles.jobs")]
    public async Task<IActionResult> Taak([FromRoute] string itemId)
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var modus = lezer.Tekst("mode", true, 16);
        var doel = lezer.Tekst("target_language", false, 8) ?? "nl";
        var bronSleutel = lezer.Node("source_track_key", false) is { } n && n.GetValueKind() != System.Text.Json.JsonValueKind.Null ? lezer.Tekst("source_track_key", false, 512) : null;
        var prioriteit = lezer.Tekst("priority", false, 8) ?? "normal";
        _ = lezer.Bool("skip_human_grace", false); // publiceren gebeurt alleen na beoordeling (S-P5-105, BG-20); menselijke voorrang blijft
        if (modus is not null && modus != "translate")
        {
            // sync_copy loopt in deze stap alleen via de planner (B03-042), nog niet als aanvraag.
            lezer.Fout("mode", "unsupported", "Alleen translate kan hier aangevraagd worden.");
        }

        if (doel != "nl")
        {
            lezer.Fout("target_language", "const", "Verwacht nl.");
        }

        if (prioriteit is not ("normal" or "high"))
        {
            lezer.Fout("priority", "enum", "Verwacht normal of high.");
        }

        lezer.Klaar();
        if (!Guid.TryParse(itemId, out var id) || !MagZien(id))
        {
            throw Fouten.NietGevonden();
        }

        // Eerst de motor: vertalen uit of geen geldige motor = 501, onbereikbaar = 503 met Retry-After. Nooit een gesimuleerd succes.
        var status = await Motor.StatusAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        if (!status.Beschikbaar)
        {
            throw status.Fout();
        }

        var item = diensten.GetRequiredService<IKwaliteitBron>().Item(id) ?? throw Fouten.NietGevonden();
        var sporen = item.Ondertitels ?? [];
        var bron = bronSleutel is null
            ? sporen.Where(s => s.Soort == "text" && s.Pad is not null && !s.Forced && s.Taal is { } t && _engels.Contains(t, StringComparer.OrdinalIgnoreCase)
                    && s.Pad.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.Standaard).ThenBy(s => s.Sleutel, StringComparer.Ordinal).FirstOrDefault()
            : sporen.FirstOrDefault(s => s.Sleutel == bronSleutel) ?? throw Fouten.NietGevonden();
        if (bron is null)
        {
            throw Fouten.Validatie(("source_track_key", "no_text_source", "Geen extern Engels SRT-bestand bij dit item."));
        }

        if (bron.Soort == "image")
        {
            throw Fouten.Validatie(("source_track_key", "source_is_image_subtitle", "Een beeldondertitel kan niet vertaald worden."));
        }

        if (bron.Soort != "text" || bron.Pad is null || !bron.Pad.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
        {
            throw Fouten.Validatie(("source_track_key", "no_text_source", "Alleen een extern SRT-bestand kan vertaald worden."));
        }

        if (bron.Taal is not { } taal || !_engels.Contains(taal, StringComparer.OrdinalIgnoreCase))
        {
            throw Fouten.Validatie(("source_track_key", "language_pair_unsupported", "Alleen Engels naar Nederlands."));
        }

        var rij = diensten.GetRequiredService<BatchWachtrij>();
        if (rij.Bevat(SubtitlesModule.VertaalJob, bron.Pad))
        {
            throw Fouten.Conflict("job_already_queued");
        }

        var vertaling = Module.PlanVertaling(item.Id, bron.Pad, doel, item.Pad, item.Bibliotheek, item.Serie);
        if (!rij.Voeg(SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, prioriteit == "high" ? 2 : 1, bron.Pad))
        {
            throw Fouten.Conflict("queue_unavailable");
        }

        var taak = Guid.ParseExact(vertaling, "N").ToString("D");
        return new JlResult(202, new JsonObject
        {
            ["job_id"] = taak,
            ["status"] = "queued",
            ["position"] = rij.Aantal,
            ["links"] = new JsonObject { ["job"] = "/media/v1/subtitles/jobs/" + taak },
        });
    }

    /// <summary>De stand van één vertaaltaak (route 3).</summary>
    /// <param name="jobId">De taak.</param>
    /// <returns>De taakstatus.</returns>
    [HttpGet("jobs/{jobId}")]
    [JlRoute("subtitles.job")]
    public IActionResult TaakStand([FromRoute] string jobId)
    {
        if (!Guid.TryParse(jobId, out var id) || Module.VertalingVan(id.ToString("N")) is not { } v || !MagZien(v.Item))
        {
            throw Fouten.NietGevonden();
        }

        var fout = v.Taak == "mislukt" ? v.Reden?.Split(':')[0] : null;
        return JlResult.Ok(new JsonObject
        {
            ["job_id"] = id.ToString("D"),
            ["item_id"] = v.Item.ToString("N"),
            ["mode"] = "translate",
            ["status"] = v.Taak switch { "klaar" => "done", "mislukt" => "failed", _ => "queued" },
            ["phase"] = v.Taak == "klaar" ? "qc" : "translate",
            ["progress"] = v.Taak == "klaar" ? 1.0 : 0.0,
            ["result"] = new JsonObject { ["translation_id"] = v.Revisie > 0 ? v.Id : null, ["status"] = v.Revisie > 0 ? v.Status : null },
            ["error"] = fout is null ? null : new JsonObject { ["code"] = fout, ["message"] = v.Reden },
            ["translation"] = v.Json(),
        });
    }

    /// <summary>De stand van de vertaalmotor (route 12): een gebruiker alleen <c>state</c>, de beheerder alles. Het geheim zelf komt nooit terug.</summary>
    /// <returns>De motorstand.</returns>
    [HttpGet("engine")]
    [JlRoute("subtitles.engine")]
    public async Task<IActionResult> Motorstand()
    {
        // BL8 (B03 route 12): een gebruiker (ook een ondertitelbeheerder zonder beheerrecht) ziet alleen de stand; motor, adres en geheimstand alleen de beheerder.
        // N1: alleen de beheerder krijgt een live controle; een gebruiker de gedeelde stand van hooguit 30 s oud (onbekend telt als degraded).
        if (JlContext.Van(HttpContext).Sessie?.IsBeheerder != true)
        {
            var kort = await diensten.GetRequiredService<MotorStandCache>().StandAsync(HttpContext.RequestAborted).ConfigureAwait(false);
            return JlResult.Ok(new JsonObject { ["state"] = kort == "onbekend" ? "degraded" : kort });
        }

        var stand = await Motor.StandAsync(Nu, HttpContext.RequestAborted).ConfigureAwait(false);
        Module.MeldMotor(stand["availability"]!.GetValue<string>(), stand["engine"]!.GetValue<string>());
        return JlResult.Ok(stand);
    }

    /// <summary>Bewaart het geheim van de vertaalmotor in de geheimenmap (0600, atomisch); alleen schrijven, nooit teruglezen.</summary>
    /// <returns>De motorstand.</returns>
    [HttpPut("engine/secret")]
    [JlRoute("subtitles.engine.secret")]
    public async Task<IActionResult> Geheim()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var waarde = lezer.Tekst("secret", true, 512);
        lezer.Klaar();
        Motor.ZetGeheim(waarde!);
        return JlResult.Ok(await Motor.StandAsync(Nu, HttpContext.RequestAborted).ConfigureAwait(false));
    }

    /// <summary>Een ondertitelbeheerder zonder beheerrecht werkt alleen met items die hij mag zien (anders 404, zoals route 1).</summary>
    private bool MagZien(Guid item) => JlContext.Van(HttpContext).Sessie is { } sessie
        && (sessie.IsBeheerder || (sessie.GebruikerId is { } g && diensten.GetRequiredService<OndertitelInventaris>().MagZien(item, g)));
}
