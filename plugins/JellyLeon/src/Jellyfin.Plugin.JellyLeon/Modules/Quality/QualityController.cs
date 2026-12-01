using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Routes van module Quality. Export en opruimen blijven beschikbaar na het uitzetten.</summary>
[Route("media/v1/quality")]
public sealed class QualityController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    private QualityModule Module => (QualityModule)_diensten.GetService(typeof(QualityModule))!;

    private TimeProvider Klok => (TimeProvider)_diensten.GetService(typeof(TimeProvider))!;

    /// <summary>Initializes a new instance of the <see cref="QualityController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public QualityController(IServiceProvider services)
    {
        _diensten = services;
    }

    /// <summary>Status van de module (alleen aantallen).</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("quality.status")]
    public IActionResult Status() => ModuleRoutes.Status(Module, Klok.GetUtcNow());

    /// <summary>De instellingen van de module, met ETag.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("settings")]
    [JlRoute("quality.settings.get")]
    public IActionResult Instellingen() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de instellingen (If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("settings")]
    [JlRoute("quality.settings.put")]
    public IActionResult InstellingenZet() => ModuleRoutes.SchrijfInstellingen(Module, JlContext.Van(HttpContext));

    /// <summary>De configuratie van de module (Q13), met ETag.</summary>
    /// <returns>De configuratie.</returns>
    [HttpGet("config")]
    [JlRoute("quality.config.get")]
    public IActionResult Configuratie() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de configuratie (Q13; If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe configuratie.</returns>
    [HttpPut("config")]
    [JlRoute("quality.config.put")]
    public IActionResult ConfiguratieZet() => ModuleRoutes.SchrijfInstellingen(Module, JlContext.Van(HttpContext));

    /// <summary>Exporteert de eigen tabellen met gepseudonimiseerde accountverwijzingen.</summary>
    /// <returns>De opgeslagen JSON met de SHA-256 als ETag.</returns>
    [HttpGet("export")]
    [JlRoute("quality.export")]
    public IActionResult Export() => ModuleRoutes.Export(Module, HttpContext, Klok);

    /// <summary>Toont of wist de rijen van deze module na verificatie van de beheerexport.</summary>
    /// <returns>Het aantal rijen per tabel en of de wijziging is toegepast.</returns>
    [HttpPost("data/purge")]
    [JlRoute("quality.purge")]
    public IActionResult Wis() => ModuleRoutes.Wis(Module, HttpContext, Klok);

    private static readonly string[] _ernsten = ["hoog", "middel", "aanwijzing", "onbekend"];
    private static readonly string[] _statussen = ["open", "geverifieerd", "bevestigd", "onterecht", "herstel_aangevraagd", "opgelost", "vervallen", "heropend"];
    private static readonly string[] _categorieen = ["video", "audio", "taal", "ondertitel", "opslag"];
    private static readonly string[] _types =
    [
        "decode_error", "truncated", "container_error", "no_audio_track", "silent_track", "audio_dropout", "audio_clipping", "channel_silent", "audio_shorter_than_video",
        "subtitle_language_mismatch", "audio_language_mismatch", "dialogue_missing_in_default_track", "subtitle_offset", "subtitle_framerate_drift", "subtitle_wrong_version",
        "audio_policy_mediaguard", "storage_read_error", "black_segment", "frozen_segment", "timestamp_irregular", "not_checkable",
    ];

    private DateTimeOffset Nu => Klok.GetUtcNow();

    /// <summary>De dekking en de bevindingen van één item (Q2, alleen beheerders). Het label van een steekproef is nooit "volledig".</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>Dekking en bevindingen.</returns>
    [HttpGet("items/{itemId}")]
    [JlRoute("quality.item")]
    public IActionResult Item([FromRoute] string itemId)
    {
        var id = ItemId(itemId);
        var bevindingen = Module.BevindingenVan(id);
        if (bevindingen.Count == 0 && _diensten.GetRequiredService<IKwaliteitBron>().Item(id) is null)
        {
            throw Fouten.NietGevonden();
        }

        return JlResult.Ok(new JsonObject { ["item_id"] = id.ToString("N"), ["coverage"] = Module.Dekking(id), ["findings"] = bevindingen });
    }

    /// <summary>Bevindingen met filters en een cursor (Q3, alleen beheerders).</summary>
    /// <returns>Een pagina bevindingen.</returns>
    [HttpGet("findings")]
    [JlRoute("quality.findings")]
    public IActionResult Bevindingen()
    {
        var bib = Optioneel("libraryId", null);
        var (items, volgende) = Module.Lijst(
            Optioneel("severity", _ernsten), Optioneel("type", _types), Optioneel("status", _statussen), Optioneel("category", _categorieen),
            bib is null ? null : Guid.TryParse(bib, out var g) ? g : throw Fouten.Validatie(("libraryId", "uuid", "Verwacht een bibliotheek-ID.")),
            Geheel("cursor", 0, int.MaxValue, 0), Geheel("limit", 1, 200, 50));
        return JlResult.Ok(new JsonObject { ["items"] = items, ["next_cursor"] = volgende });
    }

    /// <summary>Eén bevinding met ETag (Q4, alleen beheerders).</summary>
    /// <param name="findingId">De bevinding.</param>
    /// <returns>De bevinding.</returns>
    [HttpGet("findings/{findingId}")]
    [JlRoute("quality.finding")]
    public IActionResult BevindingOphalen([FromRoute] string findingId)
    {
        var vondst = Guid.TryParse(findingId, out var id) ? Module.VindBevinding(id) : null;
        return vondst is null ? throw Fouten.NietGevonden() : JlResult.Ok(vondst, (string)vondst["etag"]!);
    }

    /// <summary>Plant een controle van één item op een niveau (Q7, alleen beheerders; 50 per uur).</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>202 met de taak.</returns>
    [HttpPost("items/{itemId}/scan")]
    [JlRoute("quality.scan")]
    public IActionResult Scan([FromRoute] string itemId)
    {
        var id = ItemId(itemId);
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var niveau = lezer.Tekst("level", true, 8);
        var reden = lezer.Tekst("reason", false, 16);
        if (niveau is not null && niveau is not ("0" or "1" or "1.5" or "2" or "3"))
        {
            lezer.Fout("level", "enum", "Verwacht 0, 1, 1.5, 2 of 3.");
        }

        if (reden is not null && reden is not ("handmatig" or "melding"))
        {
            lezer.Fout("reason", "enum", "Verwacht handmatig of melding.");
        }

        lezer.Klaar();
        if (niveau is "3")
        {
            throw Fouten.NietBeschikbaar("quality.level_" + niveau); // niveau 3 (GPU-steekproef) komt later; niveau 2 sinds S-G3-12
        }

        var item = _diensten.GetRequiredService<IKwaliteitBron>().Item(id) ?? throw Fouten.NietGevonden();
        var (aantal, oudste) = Module.AanvragenSinds(Nu);
        if (aantal >= QualityModule.AanvraagLimiet)
        {
            throw Fouten.TeVeelVerzoeken((int)Math.Max(1, (oudste!.Value.AddHours(1) - Nu).TotalSeconds));
        }

        var uitkomst = _diensten.GetRequiredService<QualityDienst>().Plan(item, niveau!, QualityDienst.PrioriteitNieuw);
        if (uitkomst.Stand == "bestond")
        {
            throw Fouten.Conflict("scan_already_queued");
        }

        if (uitkomst.Stand == "geweigerd")
        {
            throw Fouten.Conflict("queue_unavailable");
        }

        Module.NieuweAanvraag(Nu);
        var job = new byte[16];
        BitConverter.GetBytes(uitkomst.JobId ?? 0).CopyTo(job, 8);
        return new JlResult(202, new JsonObject
        {
            ["job_id"] = (uitkomst.Stand == "direct" ? Guid.NewGuid() : new Guid(job)).ToString("D"),
            ["position"] = uitkomst.Positie,
            ["eta_s"] = uitkomst.Stand == "direct" ? 0 : null,
        });
    }

    private static Guid ItemId(string tekst) => Guid.TryParse(tekst, out var id) && id != Guid.Empty ? id : throw Fouten.NietGevonden();

    private string? Optioneel(string naam, string[]? toegestaan)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return null;
        }

        var tekst = waarde.ToString();
        return toegestaan is null || toegestaan.Contains(tekst, StringComparer.Ordinal) ? tekst
            : throw Fouten.Validatie((naam, "enum", "Verwacht een van: " + string.Join(", ", toegestaan) + "."));
    }

    private int Geheel(string naam, int min, int max, int standaard)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return standaard;
        }

        return int.TryParse(waarde.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var getal) && getal >= min && getal <= max ? getal
            : throw Fouten.Validatie((naam, "range", string.Create(CultureInfo.InvariantCulture, $"Verwacht een geheel getal van {min} tot {max}.")));
    }
}
