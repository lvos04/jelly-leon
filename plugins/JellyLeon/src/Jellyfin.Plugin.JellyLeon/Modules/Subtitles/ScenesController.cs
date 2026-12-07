using System;
using System.Globalization;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Routes van de scènezoeker (B03-008, ADR-0052); horen bij module Subtitles: module uit = 404 (Z-19), niet aangemeld = 401.</summary>
[Route("media/v1")]
public sealed class ScenesController(IServiceProvider diensten) : ControllerBase
{
    private SceneZoeker Zoeker => diensten.GetRequiredService<SceneZoeker>();

    /// <summary>Zoekt in de tekst van bestaande ondertitelsporen; alleen items die de aanvrager mag zien.</summary>
    /// <returns>De treffers met tijdcode per item.</returns>
    [HttpGet("search")]
    [JlRoute("scenes.search")]
    public IActionResult Zoek()
    {
        var gebruiker = JlContext.Van(HttpContext).Sessie?.GebruikerId ?? throw Fouten.NietGevonden();
        var zoek = Request.Query["q"].ToString();
        var lengte = SubtitlesModule.Norm(zoek).Length;
        if (Request.Query["q"].Count != 1 || lengte < SceneZoeker.MinZoek || zoek.Length > SceneZoeker.MaxZoek)
        {
            throw Fouten.Validatie(("q", "length", string.Create(CultureInfo.InvariantCulture, $"Verwacht één zoektekst van {SceneZoeker.MinZoek} tot {SceneZoeker.MaxZoek} tekens.")));
        }

        var start = Geheel("cursor", 0, int.MaxValue, 0);
        var limit = Geheel("limit", 1, SceneZoeker.MaxZoekLimit, 20);
        return JlResult.Ok(Zoeker.Zoek(gebruiker, zoek, start, limit));
    }

    /// <summary>De ondertitelcues met tijdcode van één zichtbaar item; onzichtbaar of onbekend = 404.</summary>
    /// <returns>De cues van het item.</returns>
    [HttpGet("scenes")]
    [JlRoute("scenes.item")]
    public IActionResult Scenes()
    {
        var gebruiker = JlContext.Van(HttpContext).Sessie?.GebruikerId ?? throw Fouten.NietGevonden();
        if (!Guid.TryParse(Request.Query["item_id"].ToString(), out var item) || item == Guid.Empty)
        {
            throw Fouten.NietGevonden();
        }

        var start = Geheel("cursor", 0, int.MaxValue, 0);
        var limit = Geheel("limit", 1, SceneZoeker.MaxCueLimit, 100);
        return JlResult.Ok(Zoeker.Scenes(gebruiker, item, start, limit));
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
