using System;
using System.Globalization;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Routes van module Subtitles (F3.5.2, routes 1 en 11): alleen lezen. Module uit = 404 (Z-19).</summary>
[Route("media/v1/subtitles")]
public sealed class SubtitlesController(IServiceProvider diensten) : ControllerBase
{
    private OndertitelInventaris Inventaris => diensten.GetRequiredService<OndertitelInventaris>();

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>NL-status en sporen van één item dat de aanvrager mag zien; anders 404.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>De status per item.</returns>
    [HttpGet("items/{itemId}")]
    [JlRoute("subtitles.item")]
    public IActionResult Item([FromRoute] string itemId)
    {
        if (!Guid.TryParse(itemId, out var id) || JlContext.Van(HttpContext).Sessie?.GebruikerId is not Guid gebruiker)
        {
            throw Fouten.NietGevonden();
        }

        return JlResult.Ok(Inventaris.Item(id, gebruiker, Nu));
    }

    /// <summary>NL-dekking per bibliotheek na een volledige inventaris (beheerder).</summary>
    /// <returns>De tellingen per bibliotheek.</returns>
    [HttpGet("coverage")]
    [JlRoute("subtitles.coverage")]
    public IActionResult Dekking()
    {
        Guid? bib = null;
        if (Request.Query.TryGetValue("library_id", out var b))
        {
            bib = Guid.TryParse(b.ToString(), out var g) && g != Guid.Empty ? g
                : throw Fouten.Validatie(("library_id", "uuid", "Verwacht een bibliotheek-ID."));
        }

        var start = Geheel("cursor", 0, int.MaxValue, 0);
        var limit = Geheel("limit", 1, OndertitelInventaris.MaxLimit, 50);
        return JlResult.Ok(Inventaris.Dekking(bib, start, limit, Nu));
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
