using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>Status van de module (alleen aantallen), met de stand van het Android TV-rapport ("rapport niet beschikbaar").</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("devices.status")]
    public IActionResult Status()
    {
        var nu = Klok.GetUtcNow();
        var status = Module.Status(nu);
        status["client_report"] = ((ClientLogRapporten)_diensten.GetService(typeof(ClientLogRapporten))!).Stand(nu);
        return JlResult.Ok(status);
    }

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
        return JlResult.Ok(Module.Zelf(apparaat, wie.IsKid, Klok.GetUtcNow()), Module.ProfielEtag(apparaat));
    }

    /// <summary>
    /// Het profieladvies voor het eigen apparaat (E1), met ETag. Rol uit <c>role</c> of de laatste probe; een onbekende rol telt
    /// als stock en krijgt geen advies. Geen 304: een 3xx-antwoord weigert de plugin altijd (R-HARDE-EIS-20), dus de client
    /// vergelijkt de ETag zelf.
    /// </summary>
    /// <returns>Het advies.</returns>
    [HttpGet("self/advice")]
    [JlRoute("devices.self.advice")]
    public IActionResult Advies()
    {
        var wie = JlContext.Van(HttpContext).Sessie!;
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        string? Query(string naam, int max)
        {
            var waarde = Request.Query[naam].ToString();
            if (waarde.Length > max)
            {
                throw Fouten.Validatie((naam, "lengte", $"Hooguit {max} tekens."));
            }

            return waarde.Length == 0 ? null : waarde;
        }

        var (advies, etag) = Module.Advies(apparaat, Query("role", 32), Query("client_version", 64));
        return JlResult.Ok(advies, etag);
    }

    /// <summary>Een proberapport van het eigen apparaat (E2): schema-geldig, hooguit 64 KiB, één per minuut.</summary>
    /// <returns>202 met de ID van het rapport.</returns>
    [HttpPut("self/probe")]
    [JlRoute("devices.self.probe")]
    public IActionResult Probe()
    {
        var context = JlContext.Van(HttpContext);
        var wie = context.Sessie!;
        ProbeRapport.Controleer(context.Body);
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        var (id, afgeleid) = Module.SlaProbeOp(wie.GebruikerId!.Value, apparaat, context.Body!, Klok.GetUtcNow());
        return new JlResult(202, new JsonObject { ["probe_id"] = id, ["derived_rules"] = afgeleid });
    }

    /// <summary>De opt-in voor profieladvies op het eigen apparaat (E8b); niet voor een kinderprofiel. If-Match is de ETag van E6.</summary>
    /// <returns>De nieuwe stand met ETag.</returns>
    [HttpPut("self/correction")]
    [JlRoute("devices.self.correction")]
    public IActionResult Correctie()
    {
        var context = JlContext.Van(HttpContext);
        var wie = context.Sessie!;
        if (wie.IsKid)
        {
            throw Fouten.Verboden("kid_profile");
        }

        var lezer = new BodyLezer(context.Body);
        var aan = lezer.Bool("client_advice", true);
        lezer.Klaar();
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        var (stand, etag) = Module.ZetCorrectie(wie.GebruikerId!.Value, apparaat, aan!.Value, context.IfMatch!, Klok.GetUtcNow());
        return JlResult.Ok(stand, etag);
    }

    /// <summary>
    /// Een beslissing over een regel van het eigen apparaat (E7): bevestigen of afwijzen; niet voor een kinderprofiel. Een
    /// verruimende regel bevestigen vraagt een gelukte testsessie (<c>test_play_session_id</c>). If-Match is de ETag van de regel.
    /// </summary>
    /// <param name="ruleId">De ID van de regel.</param>
    /// <returns>De regel met ETag.</returns>
    [HttpPost("self/rules/{ruleId}/decision")]
    [JlRoute("devices.self.rule.decision")]
    public IActionResult BesluitZelf([FromRoute] string ruleId)
    {
        var context = JlContext.Van(HttpContext);
        var wie = context.Sessie!;
        if (wie.IsKid)
        {
            throw Fouten.Verboden("kid_profile");
        }

        var lezer = new BodyLezer(context.Body);
        var besluit = Keuze(lezer, "decision", ["confirm", "reject"]);
        var test = lezer.Tekst("test_play_session_id", false, 128);
        lezer.Klaar();
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        var (regel, etag) = Module.Beslis(Module.ApparaatPseudoniem(apparaat), RegelId(ruleId), besluit, "user", wie.GebruikerId!.Value, test, null, context.IfMatch!, Klok.GetUtcNow());
        return JlResult.Ok(regel, etag);
    }

    /// <summary>"Vergeet dit apparaat" (E8): wist alle gegevens van het eigen apparaat in deze module; niet voor een kinderprofiel.</summary>
    /// <returns>Het aantal gewiste rijen.</returns>
    [HttpPost("self/reset")]
    [JlRoute("devices.self.reset")]
    public IActionResult Vergeet()
    {
        var context = JlContext.Van(HttpContext);
        var wie = context.Sessie!;
        if (wie.IsKid)
        {
            throw Fouten.Verboden("kid_profile");
        }

        var lezer = new BodyLezer(context.Body);
        if (lezer.Bool("confirm", true) is false)
        {
            lezer.Fout("confirm", "bevestiging", "Bevestig met true.");
        }

        lezer.Klaar();
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        return JlResult.Ok(new JsonObject { ["deleted_rows"] = Module.VergeetApparaat(apparaat) });
    }

    /// <summary>De DV-afspeelbevestigingen van MediaGuard (alleen gelezen) voor de beheerderspagina Apparaten; <c>onbekend</c> zonder MediaGuard.</summary>
    /// <returns>De status en de ketens.</returns>
    [HttpGet("mediaguard-dv")]
    [JlRoute("devices.mediaguard_dv")]
    public async Task<IActionResult> MediaGuardDv()
    {
        var antwoord = await Module.MediaGuardDvAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        antwoord["deeplink"] = MediaGuardAdres.Deeplink(_diensten.GetRequiredService<IModuleSwitches>().MediaGuardDeeplink);
        return JlResult.Ok(antwoord);
    }

    /// <summary>Een apparaat met zijn regels voor de beheerder (E10), op pseudoniem.</summary>
    /// <param name="deviceId">Het pseudoniem van het apparaat.</param>
    /// <returns>Het apparaat met ETag.</returns>
    [HttpGet("{deviceId}")]
    [JlRoute("devices.detail")]
    public IActionResult Detail([FromRoute] string deviceId)
    {
        var apparaat = ApparaatId(deviceId);
        return JlResult.Ok(Module.Beheerdetail(apparaat, Klok.GetUtcNow()), Module.ProfielEtagVan(apparaat));
    }

    /// <summary>Een beslissing van een beheerder over een regel (E11): bevestigen, afwijzen of intrekken. If-Match is de ETag van de regel.</summary>
    /// <param name="deviceId">Het pseudoniem van het apparaat.</param>
    /// <param name="ruleId">De ID van de regel.</param>
    /// <returns>De regel met ETag.</returns>
    [HttpPost("{deviceId}/rules/{ruleId}/decision")]
    [JlRoute("devices.rule.decision")]
    public IActionResult Besluit([FromRoute] string deviceId, [FromRoute] string ruleId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var besluit = Keuze(lezer, "decision", ["confirm", "reject", "revoke"]);
        var reden = lezer.Tekst("reason", false, 200);
        var test = lezer.Tekst("test_play_session_id", false, 128);
        lezer.Klaar();
        var (regel, etag) = Module.Beslis(ApparaatId(deviceId), RegelId(ruleId), besluit, "admin", context.Sessie!.GebruikerId!.Value, test, reden, context.IfMatch!, Klok.GetUtcNow());
        return JlResult.Ok(regel, etag);
    }

    /// <summary>
    /// De opt-in van een apparaat door een beheerder (E12, B03-068): <c>client_advice</c> en/of <c>server_correction</c>.
    /// <c>server_correction</c> alleen voor een stock-client (409 <c>not_stock_client</c>) en nooit voor de MediaGuard-afspeeltest
    /// (409 <c>device_excluded</c>). If-Match is de ETag van E10.
    /// </summary>
    /// <param name="deviceId">Het pseudoniem van het apparaat.</param>
    /// <returns>De nieuwe stand met de toegepaste regels en ETag.</returns>
    [HttpPut("{deviceId}/correction")]
    [JlRoute("devices.correction")]
    public IActionResult BeheerCorrectie([FromRoute] string deviceId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var advies = lezer.Bool("client_advice", false);
        var correctie = lezer.Bool("server_correction", false);
        if (advies is null && correctie is null)
        {
            lezer.Fout("server_correction", "verplicht", "Geef client_advice of server_correction.");
        }

        lezer.Klaar();
        var (stand, etag) = Module.ZetBeheerCorrectie(ApparaatId(deviceId), advies, correctie, context.IfMatch!, Klok.GetUtcNow());
        return JlResult.Ok(stand, etag);
    }

    private static string Keuze(BodyLezer lezer, string naam, string[] toegestaan)
    {
        var waarde = lezer.Tekst(naam, true, 16);
        if (waarde is not null && !toegestaan.Contains(waarde, StringComparer.Ordinal))
        {
            lezer.Fout(naam, "enum", "Kies uit " + string.Join(", ", toegestaan) + ".");
        }

        return waarde ?? string.Empty;
    }

    private static string ApparaatId(string id) => DevicesModule.IsApparaatId(id) ? id : throw Fouten.NietGevonden();

    private static string RegelId(string id) => DevicesModule.IsRegelId(id) ? id : throw Fouten.NietGevonden();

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

    /// <summary>
    /// "Alles van F5 verwijderen" (B03-068, F5.4.3): als de opruimactie, en daarna ook de GPU-toewijzing, de capaciteit en de
    /// back-up van encoding.xml. Meldt welke restanten bewust blijven.
    /// </summary>
    /// <returns>Het aantal rijen per tabel, of de wijziging is toegepast en de restanten.</returns>
    [HttpPost("data/remove-all")]
    [JlRoute("devices.remove_all")]
    public IActionResult WisAlles() => ModuleRoutes.Wis(Module, HttpContext, Klok, Module.WisAlles);
}
