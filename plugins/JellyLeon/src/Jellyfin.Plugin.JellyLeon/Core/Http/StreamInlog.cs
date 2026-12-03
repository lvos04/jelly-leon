using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Core.Http;

/// <summary>
/// Inlog op de statische stream- en ondertitelroutes (B03-010, ADR-0042, S-G3-10). Upstream 12.4 levert die zes acties
/// zonder <c>[Authorize]</c>; met de schakelaar aan eist het <see cref="StreamInlogFilter"/> daar het standaardbeleid van de
/// server. Standaard uit: dan wordt er niets geregistreerd en gedraagt de server zich als stock.
/// </summary>
internal static class StreamInlog
{
    /// <summary>De schakelaar (omgevingsvariabele van de container). Alleen de exacte waarde "1" vraagt het filter aan.</summary>
    public const string Schakelaar = "JELLYLEON_STREAMINLOG";

    /// <summary>
    /// Of de clienttest van S-G3-10 met het filter aan in orde is (alle gemeten stock-clients spelen af). Zonder een
    /// clienttest in orde blijft het filter uit, ook als de schakelaar aan staat (B03-010, acceptatie). Een test bindt deze waarde aan
    /// het rapport <c>docs/platform-v2/test-evidence/s-g3-10-clienttest.json</c>.
    /// </summary>
    public const bool ClienttestInOrde = false;

    /// <summary>De uitkomst van de clienttest in één regel, zoals de zelftest hem toont.</summary>
    public const string ClienttestUitkomst =
        "wijziging uit: Android TV-app breekt (S-G3-10, 2026-12-03, Sim-getest: hervatproef met het filter aan 0/3 voor de officiële app en voor de Jelly Leon-build, filter uit 3/3; het afspelen springt na ongeveer 3 s terug naar het hervatpunt)";

    /// <summary>De groep "stream" (video en audio) en "ondertitel", per doelactie (volledige controllernaam plus methode).</summary>
    public static readonly IReadOnlyDictionary<string, string> Doelacties = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Jellyfin.Api.Controllers.VideosController.GetVideoStream"] = "stream",
        ["Jellyfin.Api.Controllers.VideosController.GetVideoStreamByContainer"] = "stream",
        ["Jellyfin.Api.Controllers.AudioController.GetAudioStream"] = "stream",
        ["Jellyfin.Api.Controllers.AudioController.GetAudioStreamByContainer"] = "stream",
        ["Jellyfin.Api.Controllers.SubtitleController.GetSubtitle"] = "ondertitel",
        ["Jellyfin.Api.Controllers.SubtitleController.GetSubtitleWithTicks"] = "ondertitel",
    };

    /// <summary>Alleen "1" vraagt het filter aan; elke andere waarde (ook leeg) laat het uit.</summary>
    public static bool IsAangevraagd(Func<string, string?> omgeving) => omgeving(Schakelaar) == "1";
}

/// <summary>De stand van het filter in dit proces: aangevraagd, actief (geregistreerd) en of het al een verzoek zag.</summary>
internal sealed class StreamInlogStand(bool aangevraagd, bool actief)
{
    private int _waargenomen;

    /// <summary>Gets a value indicating whether de schakelaar aan staat.</summary>
    public bool Aangevraagd { get; } = aangevraagd;

    /// <summary>Gets a value indicating whether het filter in de MVC-pijplijn is opgenomen (schakelaar aan en clienttest in orde).</summary>
    public bool Actief { get; } = actief;

    /// <summary>Gets a value indicating whether het filter sinds de start minstens één MVC-verzoek heeft beoordeeld.</summary>
    public bool Waargenomen => Volatile.Read(ref _waargenomen) == 1;

    /// <summary>Markeert dat het filter in de pijplijn draait.</summary>
    public void Neem() => Volatile.Write(ref _waargenomen, 1);
}

/// <summary>
/// Registreert het filter (ADR-0042 besluit 2: de enige klasse met <c>Configure&lt;MvcOptions&gt;</c>, en alleen
/// <c>Filters.Add&lt;StreamInlogFilter&gt;()</c>). Schakelaar uit of clienttest niet in orde: geen filter.
/// </summary>
internal static class StreamInlogRegistratie
{
    public static void Registreer(IServiceCollection diensten, Func<string, string?> omgeving)
        => Registreer(diensten, omgeving, StreamInlog.ClienttestInOrde);

    /// <summary>Zoals <see cref="Registreer(IServiceCollection, Func{string, string?})"/>, met de clienttestuitkomst als parameter (tests).</summary>
    internal static void Registreer(IServiceCollection diensten, Func<string, string?> omgeving, bool clienttestInOrde)
    {
        var aangevraagd = StreamInlog.IsAangevraagd(omgeving);
        var actief = aangevraagd && clienttestInOrde;
        diensten.AddSingleton(new StreamInlogStand(aangevraagd, actief));
        diensten.AddSingleton<StreamInlogZelftest>();
        if (actief)
        {
            diensten.Configure<MvcOptions>(o => o.Filters.Add<StreamInlogFilter>());
        }
    }
}

/// <summary>
/// Eist op precies de zes doelacties dezelfde controle als een kale <c>[Authorize]</c>: het standaardbeleid van de server via
/// <see cref="IPolicyEvaluator"/>, zoals de autorisatiemiddleware dat doet. Zonder geldige aanmelding 401, aangemeld maar
/// geweigerd 403, een onbekende uitkomst 401 (fail-closed). Een uitzondering in de beoordeling loopt door naar de server
/// (500, de actie draait niet). Elke andere actie gaat ongewijzigd door; het filter opent niets en wijzigt geen antwoord.
/// </summary>
internal sealed class StreamInlogFilter(
    IAuthorizationPolicyProvider beleid,
    IPolicyEvaluator beoordelaar,
    StreamInlogStand stand,
    ILogger<StreamInlogFilter> log) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        stand.Neem();
        if (context.ActionDescriptor is not ControllerActionDescriptor actie
            || !StreamInlog.Doelacties.ContainsKey(actie.ControllerTypeInfo.FullName + "." + actie.MethodInfo.Name))
        {
            return;
        }

        var standaard = await beleid.GetDefaultPolicyAsync().ConfigureAwait(false);
        var aanmelding = await beoordelaar.AuthenticateAsync(standaard, context.HttpContext).ConfigureAwait(false);
        var uitkomst = await beoordelaar.AuthorizeAsync(standaard, aanmelding, context.HttpContext, context.HttpContext).ConfigureAwait(false);
        if (uitkomst.Succeeded)
        {
            return;
        }

        var schemas = standaard.AuthenticationSchemes.ToArray();
        context.Result = uitkomst.Forbidden && !uitkomst.Challenged ? new ForbidResult(schemas) : new ChallengeResult(schemas);
        log.LogInformation("JL-STREAMINLOG geweigerd actie={Actie} uitkomst={Uitkomst}", actie.MethodInfo.Name, context.Result.GetType().Name);
    }
}

/// <summary>De uitslag van de zelftest. Waarden per routegroep: "geweigerd", "niet_geweigerd" of "onbekend".</summary>
internal sealed record StreamInlogUitslag(
    string StreamRoutes,
    string OndertitelRoutes,
    string AfbeeldingRoutes,
    bool Aangevraagd,
    bool Actief,
    bool ClienttestInOrde,
    string Clienttest,
    IReadOnlyList<string> OntbrekendeActies)
{
    /// <summary>Gets a value indicating whether anonieme stream-, ondertitel- én afbeeldingsroutes worden geweigerd (B03-027).</summary>
    public bool AnoniemGeweigerd => StreamRoutes == "geweigerd" && OndertitelRoutes == "geweigerd" && AfbeeldingRoutes == "geweigerd";
}

/// <summary>
/// Zelftest (S-G3-10 bouwpunt 3; S-G3-17 toont haar in E16, S-G3-23 gebruikt haar voor <c>vpn_gasten</c>): meldt of anonieme
/// stream-, ondertitel- en afbeeldingsroutes worden geweigerd. "geweigerd" alleen als het filter actief is, in de pijplijn
/// draait en elke doelactie van de groep in de routetabel van de server staat; een ontbrekende of hernoemde actie geeft
/// "onbekend". Afbeeldingen vallen buiten B03-010 (ADR-0042) en zijn dus altijd "niet_geweigerd". Alleen lezen.
/// </summary>
internal sealed class StreamInlogZelftest(StreamInlogStand stand, IActionDescriptorCollectionProvider acties)
{
    public StreamInlogUitslag Meet()
    {
        var aanwezig = acties.ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Select(a => a.ControllerTypeInfo.FullName + "." + a.MethodInfo.Name)
            .ToHashSet(StringComparer.Ordinal);
        var ontbrekend = StreamInlog.Doelacties.Keys.Where(k => !aanwezig.Contains(k)).Order(StringComparer.Ordinal).ToList();
        return new StreamInlogUitslag(
            Groep("stream", ontbrekend),
            Groep("ondertitel", ontbrekend),
            "niet_geweigerd",
            stand.Aangevraagd,
            stand.Actief,
            StreamInlog.ClienttestInOrde,
            StreamInlog.ClienttestUitkomst,
            ontbrekend);
    }

    private string Groep(string groep, List<string> ontbrekend)
    {
        if (!stand.Actief)
        {
            return "niet_geweigerd";
        }

        return stand.Waargenomen && !ontbrekend.Any(a => StreamInlog.Doelacties[a] == groep) ? "geweigerd" : "onbekend";
    }
}
