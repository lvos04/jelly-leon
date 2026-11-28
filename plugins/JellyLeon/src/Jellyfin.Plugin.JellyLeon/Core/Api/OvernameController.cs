using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Overname;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Core.Api;

/// <summary>
/// Beheerroutes van de overname-assistent (ADR-0036). Elke route vraagt een persoonlijke beheerderssessie; de Hub en de
/// AI hebben hier geen route. Het doeladres is altijd de eigen installatie en komt nooit uit een verzoek.
/// </summary>
[Route("media/v1/overname")]
public sealed partial class OvernameController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    /// <summary>Initializes a new instance of the <see cref="OvernameController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public OvernameController(IServiceProvider services)
    {
        _diensten = services;
    }

    private OvernameDienst Dienst => (OvernameDienst)_diensten.GetService(typeof(OvernameDienst))!;

    /// <summary>Huidige stap, instellingen (zonder sleutelwaarden), lopende run en de runs met hun akkoord.</summary>
    /// <returns>De stand van de assistent.</returns>
    [HttpGet("")]
    [JlRoute("overname.stand")]
    public IActionResult Stand() => JlResult.Ok(Dienst.Stand());

    /// <summary>Rapport met afhandellijst per gebruiker van één run, met het opgeslagen akkoord.</summary>
    /// <param name="id">De run-ID uit de stand.</param>
    /// <returns>De run.</returns>
    [HttpGet("runs/{id}")]
    [JlRoute("overname.run")]
    public IActionResult Run([FromRoute] string id) => JlResult.Ok(Dienst.Run(id));

    /// <summary>Emby-adres, padvertalingen en gebruikerskoppelingen opslaan.</summary>
    /// <returns>De nieuwe stand.</returns>
    [HttpPut("instellingen")]
    [JlRoute("overname.instellingen")]
    public IActionResult Instellingen()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var url = lezer.Tekst("emby_url", true, 2048);
        var paden = Koppelingen(lezer, "paden", 50, 1024, true);
        var gebruikers = Koppelingen(lezer, "gebruikers", 500, 512, false);
        if (url is not null && !EmbyAdresGeldig(url))
        {
            lezer.Fout("emby_url", "adres", "Verwacht een http- of https-adres zonder gebruikersnaam, query of fragment.");
        }

        lezer.Klaar();
        return JlResult.Ok(Dienst.ZetInstellingen(url!, paden, gebruikers));
    }

    /// <summary>De Emby-sleutel en de Jelly Leon-sleutel in de geheimenmap zetten; teruglezen toont alleen of ze zijn ingesteld.</summary>
    /// <returns>De nieuwe stand.</returns>
    [HttpPut("sleutels")]
    [JlRoute("overname.sleutels")]
    public IActionResult Sleutels()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var emby = Sleutel(lezer, "emby_api_key");
        var jl = Sleutel(lezer, "jelly_leon_api_key");
        if (emby is null && jl is null)
        {
            lezer.Fout("emby_api_key", "verplicht", "Geef minstens één sleutel.");
        }

        lezer.Klaar();
        return JlResult.Ok(Dienst.ZetSleutels(emby, jl));
    }

    /// <summary>Inventaris (D07) lezen en daarna het blijvende exportarchief maken.</summary>
    /// <returns>De stand met de gestarte stap.</returns>
    [HttpPost("inventaris")]
    [JlRoute("overname.inventaris")]
    public IActionResult Inventaris() => JlResult.Ok(Dienst.Start("inventaris", EigenAdres()));

    /// <summary>Droge proefrun: beide mediaservers worden alleen gelezen.</summary>
    /// <returns>De stand met de gestarte stap.</returns>
    [HttpPost("proefrun")]
    [JlRoute("overname.proefrun")]
    public IActionResult Proefrun() => JlResult.Ok(Dienst.Start("proefrun", EigenAdres()));

    /// <summary>Laatste delta voorbereiden: een nieuwe droge proefrun na een overzetting.</summary>
    /// <returns>De stand met de gestarte stap.</returns>
    [HttpPost("delta")]
    [JlRoute("overname.delta")]
    public IActionResult Delta() => JlResult.Ok(Dienst.Start("delta", EigenAdres()));

    /// <summary>Akkoord op elk verschil van een run opslaan (plan bij een proefrun, overstap bij een vóór/na-rapport).</summary>
    /// <param name="id">De run-ID.</param>
    /// <returns>De run met het opgeslagen akkoord.</returns>
    [HttpPost("runs/{id}/akkoord")]
    [JlRoute("overname.akkoord")]
    public async Task<IActionResult> Akkoord([FromRoute] string id)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var verschillen = new List<string>();
        switch (lezer.Node("verschillen", true))
        {
            case JsonArray lijst:
                foreach (var v in lijst)
                {
                    if (v is JsonValue w && w.GetValueKind() == JsonValueKind.String && VerschilId().IsMatch(w.GetValue<string>()))
                    {
                        verschillen.Add(w.GetValue<string>());
                    }
                    else
                    {
                        lezer.Fout("verschillen", "patroon", "Verwacht verschil-ID's zoals V-0123456789ab.");
                        break;
                    }
                }

                break;
            case null:
                break;
            default:
                lezer.Fout("verschillen", "type", "Verwacht een lijst.");
                break;
        }

        lezer.Klaar();
        var sessie = context.Sessie!;
        var door = sessie.Gebruikersnaam ?? "beheerder " + sessie.GebruikerId!.Value.ToString("N", CultureInfo.InvariantCulture);
        return JlResult.Ok(await Dienst.GeefAkkoordAsync(id, verschillen, door).ConfigureAwait(false));
    }

    /// <summary>Overzetten na volledig akkoord op het plan van de gekozen proefrun.</summary>
    /// <returns>De stand met de gestarte stap.</returns>
    [HttpPost("overzetten")]
    [JlRoute("overname.overzetten")]
    public IActionResult Overzetten()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var run = lezer.Tekst("run", true, 64);
        lezer.Klaar();
        return JlResult.Ok(Dienst.Start("overzetten", EigenAdres(), run));
    }

    internal static bool EmbyAdresGeldig(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
        && uri.Host.Length > 0 && !url.Any(char.IsControl);

    [GeneratedRegex("^V-[0-9a-f]{12}$")]
    private static partial Regex VerschilId();

    [GeneratedRegex("^[A-Za-z0-9._~-]{16,256}$")]
    private static partial Regex SleutelVorm();

    private static string? Sleutel(BodyLezer lezer, string veld)
    {
        var waarde = lezer.Tekst(veld, false, 256);
        if (waarde is not null && !SleutelVorm().IsMatch(waarde))
        {
            // De waarde zelf komt nooit in de foutmelding.
            lezer.Fout(veld, "vorm", "Verwacht een API-sleutel van 16 tot 256 letters, cijfers of . _ ~ -.");
            return null;
        }

        return waarde;
    }

    /// <summary>Een lijst "links=rechts" zoals de tool die vraagt (--pad, --gebruiker); bij paden beide kanten absoluut.</summary>
    private static List<string> Koppelingen(BodyLezer lezer, string veld, int max, int lengte, bool paden)
    {
        var uit = new List<string>();
        switch (lezer.Node(veld, false))
        {
            case null:
                break;
            case JsonArray lijst when lijst.Count <= max:
                foreach (var item in lijst)
                {
                    var tekst = item is JsonValue w && w.GetValueKind() == JsonValueKind.String ? w.GetValue<string>() : null;
                    var deel = tekst?.Split('=', 2);
                    var goed = tekst is not null && tekst.Length <= lengte && deel!.Length == 2 && deel[0].Trim().Length > 0
                        && deel[1].Trim().Length > 0 && !tekst.Any(char.IsControl) && (!paden || (deel[0].StartsWith('/') && deel[1].StartsWith('/')));
                    if (!goed)
                    {
                        lezer.Fout(veld, "koppeling", paden ? "Verwacht <emby-pad>=<jelly-leon-pad>, beide absoluut." : "Verwacht <emby-naam>=<jelly-leon-naam>.");
                        return uit;
                    }

                    uit.Add(tekst!);
                }

                break;
            default:
                lezer.Fout(veld, "lijst", $"Verwacht een lijst van hoogstens {max} koppelingen.");
                break;
        }

        return uit;
    }

    // Het doel is altijd deze server zelf: de lokale poort van dit verzoek, nooit een adres uit Emby of uit het verzoek.
    // shortcut: gaat uit van http zonder basis-URL op die poort (allinone-image); bij een ingestelde BaseUrl of alleen https uitbreiden.
    private string EigenAdres()
    {
        var poort = HttpContext.Connection.LocalPort;
        return "http://127.0.0.1:" + (poort > 0 ? poort : 8096).ToString(CultureInfo.InvariantCulture);
    }
}
