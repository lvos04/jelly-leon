using System;
using System.Globalization;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Routes van module Devices. Export en opruimen blijven beschikbaar na het uitzetten.</summary>
[Route("media/v1/devices")]
public sealed class DevicesController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    private DevicesModule Module => (DevicesModule)_diensten.GetService(typeof(DevicesModule))!;
    private TimeProvider Klok => (TimeProvider)_diensten.GetService(typeof(TimeProvider))!;

    /// <summary>Initializes a new instance of the <see cref="DevicesController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public DevicesController(IServiceProvider services)
    {
        _diensten = services;
    }

    /// <summary>Status van de module (alleen aantallen).</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("devices.status")]
    public IActionResult Status() => ModuleRoutes.Status(Module, Klok.GetUtcNow());

    /// <summary>De instellingen van de module, met ETag.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("settings")]
    [JlRoute("devices.settings.get")]
    public IActionResult Instellingen() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de instellingen (If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("settings")]
    [JlRoute("devices.settings.put")]
    public IActionResult InstellingenZet() => ModuleRoutes.SchrijfInstellingen(Module, JlContext.Van(HttpContext));

    /// <summary>Het eigen apparaat (DeviceId uit de sessie): client, staat en statistiek; een kind krijgt geen statistiek.</summary>
    /// <returns>Het apparaat.</returns>
    [HttpGet("self")]
    [JlRoute("devices.self")]
    public IActionResult Zelf()
    {
        var wie = JlContext.Van(HttpContext).Sessie!;
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        return JlResult.Ok(Module.Zelf(apparaat, wie.IsKid, Klok.GetUtcNow()));
    }

    /// <summary>De apparaten met hun ratio voor de beheerder (pseudoniemen, geen apparaatnamen).</summary>
    /// <returns>Een pagina apparaten.</returns>
    [HttpGet("")]
    [JlRoute("devices.list")]
    public IActionResult Lijst()
    {
        var limiet = 50;
        if (Request.Query.TryGetValue("limit", out var l)
            && (!int.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out limiet) || limiet is < 1 or > 200))
        {
            throw Fouten.Validatie(("limit", "bereik", "Kies een paginagrootte van 1 tot 200."));
        }

        var cursor = Request.Query["cursor"].ToString();
        if (cursor.Length > 0 && (cursor.Length != 34 || !cursor.StartsWith("o_", StringComparison.Ordinal)))
        {
            throw Fouten.Validatie(("cursor", "formaat", "Gebruik de cursor van de vorige pagina."));
        }

        var staat = Request.Query["state"].ToString();
        if (staat.Length > 0 && staat is not ("actief" or "inactief"))
        {
            throw Fouten.Validatie(("state", "enum", "Kies actief of inactief."));
        }

        return JlResult.Ok(Module.Apparaten(cursor.Length > 0 ? cursor : null, limiet, staat.Length > 0 ? staat : null));
    }

    /// <summary>Exporteert de eigen tabellen met gepseudonimiseerde accountverwijzingen.</summary>
    /// <returns>De opgeslagen JSON met de SHA-256 als ETag.</returns>
    [HttpGet("export")]
    [JlRoute("devices.export")]
    public IActionResult Export() => ModuleRoutes.Export(Module, HttpContext, Klok);

    /// <summary>Toont of wist de rijen van deze module na verificatie van de beheerexport.</summary>
    /// <returns>Het aantal rijen per tabel en of de wijziging is toegepast.</returns>
    [HttpPost("data/purge")]
    [JlRoute("devices.purge")]
    public IActionResult Wis() => ModuleRoutes.Wis(Module, HttpContext, Klok);
}
