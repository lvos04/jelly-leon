using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon;

/// <summary>
/// Spike streamroutes zonder inlog (S-G3-09, B03-010, ADR-0041). Alleen in de proefbouw SpikeStreamInlog
/// (tools/jelly-leon/bouw_spike_streaminlog.sh) en daar nog achter een schakelaar met precies de waarde "1". De gewone
/// analyzer weigert de regels die met "in de gewone bouw" gemarkeerd zijn.
/// </summary>
public sealed class SpikeStreamInlogRegistrator : IPluginServiceRegistrator
{
    /// <summary>De schakelaar (omgevingsvariabele); elke andere waarde dan "1" laat de server ongewijzigd.</summary>
    public const string Schakelaar = "JELLYLEON_SPIKE_STREAMINLOG";

    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        if (Environment.GetEnvironmentVariable(Schakelaar) == "1")
        {
            serviceCollection.Configure<MvcOptions>(o => o.Filters.Add<StreamInlogFilter>()); // JL0001 in de gewone bouw
        }
    }
}

/// <summary>
/// Eist op precies zes upstream-acties (statische video-, audio- en ondertitelstream) dezelfde controle als een kale
/// <c>[Authorize]</c>: het standaardbeleid van de server via <see cref="IPolicyEvaluator"/>, zoals de
/// autorisatiemiddleware dat doet. Zonder geldige aanmelding 401 (challenge van de server), aangemeld maar geweigerd 403.
/// Elke andere actie gaat ongewijzigd door; het filter opent niets.
/// </summary>
internal sealed class StreamInlogFilter( // JL0001 in de gewone bouw
    IAuthorizationPolicyProvider beleid,
    IPolicyEvaluator beoordelaar,
    ILogger<StreamInlogFilter> log) : IAsyncAuthorizationFilter
{
    /// <summary>Volledige typenaam van de controller plus methodenaam; HEAD-routes delen de methode met GET.</summary>
    internal static readonly HashSet<string> Doelacties = new(StringComparer.Ordinal)
    {
        "Jellyfin.Api.Controllers.VideosController.GetVideoStream",
        "Jellyfin.Api.Controllers.VideosController.GetVideoStreamByContainer",
        "Jellyfin.Api.Controllers.AudioController.GetAudioStream",
        "Jellyfin.Api.Controllers.AudioController.GetAudioStreamByContainer",
        "Jellyfin.Api.Controllers.SubtitleController.GetSubtitle",
        "Jellyfin.Api.Controllers.SubtitleController.GetSubtitleWithTicks",
    };

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor actie
            || !Doelacties.Contains(actie.ControllerTypeInfo.FullName + "." + actie.MethodInfo.Name)) // JL0001 in de gewone bouw
        {
            return;
        }

        var standaard = await beleid.GetDefaultPolicyAsync().ConfigureAwait(false); // JL0001 in de gewone bouw
        var aanmelding = await beoordelaar.AuthenticateAsync(standaard, context.HttpContext).ConfigureAwait(false); // JL0001 in de gewone bouw
        var uitkomst = await beoordelaar.AuthorizeAsync(standaard, aanmelding, context.HttpContext, context.HttpContext).ConfigureAwait(false); // JL0001 in de gewone bouw
        var schemas = standaard.AuthenticationSchemes.ToArray(); // JL0001 in de gewone bouw
        if (uitkomst.Challenged) // JL0001 in de gewone bouw
        {
            context.Result = new ChallengeResult(schemas);
        }
        else if (uitkomst.Forbidden) // JL0001 in de gewone bouw
        {
            context.Result = new ForbidResult(schemas);
        }
        else if (!uitkomst.Succeeded) // JL0001 in de gewone bouw
        {
            context.Result = new ChallengeResult(schemas); // fail-closed bij een onbekende uitkomst
        }

        if (context.Result is not null)
        {
            log.LogInformation("JL-SPIKE-STREAMINLOG geweigerd actie={Actie} uitkomst={Uitkomst}", actie.MethodInfo.Name, context.Result.GetType().Name); // JL0001 in de gewone bouw
        }
    }
}
