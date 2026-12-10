using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Routes van module Subtitles (F3.5.2, routes 1, 11 en 13). Module uit = 404 (Z-19).</summary>
[Route("media/v1/subtitles")]
public sealed class SubtitlesController(IServiceProvider diensten) : ControllerBase
{
    private OndertitelInventaris Inventaris => diensten.GetRequiredService<OndertitelInventaris>();

    private PublicatieDienst Publicatie => diensten.GetRequiredService<PublicatieDienst>();

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>
    /// NL-status en sporen van één item dat de aanvrager mag zien; anders 404 (ook voor een kind). Met de vertalingen (een gebruiker alleen
    /// de gepubliceerde), de motorstand (<c>onbekend</c> als de controle faalt) en wat de aanvrager mag (aanvragen en bewerken: ondertitelbeheerder).
    /// </summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>De status per item.</returns>
    [HttpGet("items/{itemId}")]
    [JlRoute("subtitles.item")]
    public async Task<IActionResult> Item([FromRoute] string itemId)
    {
        var sessie = JlContext.Van(HttpContext).Sessie;
        if (!Guid.TryParse(itemId, out var id) || sessie?.GebruikerId is not Guid gebruiker)
        {
            throw Fouten.NietGevonden();
        }

        var json = Inventaris.Item(id, gebruiker, Nu);
        var module = diensten.GetRequiredService<SubtitlesModule>();
        var beheer = sessie.MagOndertitelBeheer;
        json["translations"] = new JsonArray([.. module.Vertalingen(id).Where(v => v.Revisie > 0 && (beheer || module.VoorGebruiker(v))).Select(v => (JsonNode)v.Samenvatting())]);
        json["engine"] = await MotorStand().ConfigureAwait(false);
        json["permissions"] = new JsonObject { ["can_request"] = beheer, ["can_edit"] = beheer };
        return JlResult.Ok(json);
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

    /// <summary>Publicatiestand van de gesynchroniseerde kopieën (beheerder, B03-047): beleid, refreshmodus, tellingen en wachtenden.</summary>
    /// <returns>De publicatiestand.</returns>
    [HttpGet("publication")]
    [JlRoute("subtitles.publication")]
    public IActionResult PublicatieStand() => JlResult.Ok(Publicatie.Status());

    /// <summary>Beheeractie op de publicatie: alles depubliceren, één wachtende kopie vrijgeven of de stroomonderbreker opheffen.</summary>
    /// <returns>De publicatiestand na de actie.</returns>
    [HttpPost("publication")]
    [JlRoute("subtitles.publication.action")]
    public async Task<IActionResult> PublicatieActie()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var actie = lezer.Tekst("action", true, 20);
        var id = lezer.Tekst("translation_id", actie == "release", 32);
        if (actie is not ("depublish_all" or "release" or "unfreeze"))
        {
            lezer.Fout("action", "invalid_action", "Gebruik depublish_all, release of unfreeze.");
        }

        if (id is not null && (actie != "release" || id.Length != 32 || !id.All(char.IsAsciiHexDigitLower)))
        {
            lezer.Fout("translation_id", "invalid_id", "Alleen bij release: 32 hexadecimale tekens.");
        }

        lezer.Klaar();
        return JlResult.Ok(actie switch
        {
            "depublish_all" => await Publicatie.DepubliceerAlles(HttpContext.RequestAborted).ConfigureAwait(false),
            "release" => Publicatie.GeefVrij(id!),
            _ => Publicatie.Ontdooi(),
        });
    }

    /// <summary>De motorstand in de woorden van B03 (<c>uit</c>, <c>klaar</c>, <c>degraded</c>); <c>onbekend</c> als de controle zelf faalt.</summary>
    private async Task<string> MotorStand()
    {
        try
        {
            var status = await diensten.GetRequiredService<IMtVertaalClient>().StatusAsync(HttpContext.RequestAborted).ConfigureAwait(false);
            return status.Stand switch { "beschikbaar" => "klaar", "uit" => "uit", _ => "degraded" };
        }
        catch (Exception fout) when (fout is not OperationCanceledException)
        {
            return "onbekend";
        }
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
