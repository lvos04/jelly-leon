using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// De serverzijdige correctie voor stock-clients (B03-068, C4a, ADR-0050): op precies twee upstream-acties
/// (<c>MediaInfoController.GetPostedPlaybackInfo</c> en <c>OpenLiveStream</c>) zet het filter vóór de actie het
/// queryargument <c>enableDirectPlay</c> op <c>false</c>, en alleen voor een apparaat met <c>server_correction</c> en een
/// actieve weigerregel die op de mediabron past. Upstream kiest dan zelf Direct Stream of transcode (UG-F5-8, UG-F5-11).
/// Nooit ruimer (I1), nooit voor een API-sleutel of de MediaGuard-afspeeltest (I4), en bij elke fout ongewijzigd (I5).
/// </summary>
internal static class ServerCorrectie
{
    /// <summary>Het argument dat het filter zet; upstream laat een niet-leeg queryargument winnen van de body.</summary>
    public const string Argument = "enableDirectPlay";

    /// <summary>De doelacties (volledige controllernaam plus methode). Elke andere actie gaat ongewijzigd door.</summary>
    public static readonly IReadOnlySet<string> Doelacties = new HashSet<string>(StringComparer.Ordinal)
    {
        "Jellyfin.Api.Controllers.MediaInfoController.GetPostedPlaybackInfo",
        "Jellyfin.Api.Controllers.MediaInfoController.OpenLiveStream",
    };

    /// <summary>
    /// De container zoals de client hem in de item-DTO ziet (upstream DtoService): bij een lijst ("mov,mp4,m4a,...") de
    /// bestandsextensie als die in de lijst staat, anders de eerste naam. Van het pad wordt alleen de extensie gelezen.
    /// </summary>
    public static string? Container(string? container, string? pad)
    {
        var namen = container?.Split(',');
        if (namen is not { Length: > 1 })
        {
            return container;
        }

        var extensie = Path.GetExtension(pad ?? string.Empty).TrimStart('.');
        return namen.FirstOrDefault(n => extensie.Length > 0 && string.Equals(n, extensie, StringComparison.OrdinalIgnoreCase)) ?? namen[0];
    }

    /// <summary>De velden die het filter uit de body leest, via de openbare JSON-vorm van de DTO (de plugin kent Jellyfin.Api niet).</summary>
    public static (string? Profiel, int? Audio, int? Ondertitel, string? BronId, Guid? ItemId) LeesBody(object? dto)
    {
        if (dto is null)
        {
            return default;
        }

        var json = JsonSerializer.SerializeToElement(dto, dto.GetType());
        JsonElement? Veld(string naam) => json.TryGetProperty(naam, out var w) && w.ValueKind != JsonValueKind.Null ? w : null;
        string? Profiel() => Veld("DeviceProfile") is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("Name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        return (Profiel(), Veld("AudioStreamIndex")?.GetInt32(), Veld("SubtitleStreamIndex")?.GetInt32(), Veld("MediaSourceId")?.GetString(),
            Veld("ItemId") is { ValueKind: JsonValueKind.String } i && Guid.TryParse(i.GetString(), out var g) ? g : null);
    }
}

/// <summary>Registreert het filter (ADR-0050: de enige klasse met <c>Configure&lt;MvcOptions&gt;</c> voor C4a).</summary>
internal static class ServerCorrectieRegistratie
{
    public static void Registreer(IServiceCollection diensten) =>
        diensten.Configure<MvcOptions>(o => o.Filters.Add<ServerCorrectieFilter>());
}

/// <summary>
/// Het globale actionfilter. Standaardpad (geen apparaat met <c>server_correction</c>): één vergelijking op de actienaam,
/// één schakelaar en een gecachte telling; geen sessiecontrole, geen databasevraag per verzoek.
/// </summary>
internal sealed class ServerCorrectieFilter(IServiceProvider diensten, ILogger<ServerCorrectieFilter> log) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is ControllerActionDescriptor actie
            && ServerCorrectie.Doelacties.Contains(actie.ControllerTypeInfo.FullName + "." + actie.MethodInfo.Name))
        {
            try
            {
                if (await MoetCorrigeren(context.HttpContext.Request, context.ActionArguments).ConfigureAwait(false))
                {
                    context.ActionArguments[ServerCorrectie.Argument] = false;
                    log.LogInformation("JL-SERVERCORRECTIE Direct Play uit actie={Actie}", actie.MethodInfo.Name);
                }
            }
            catch (Exception fout)
            {
                // I5: een fout in de correctie laat het verzoek ongewijzigd (geen titel, geen apparaat in de log).
                log.LogWarning("JL-SERVERCORRECTIE overgeslagen fout={Fout}", fout.GetType().Name);
            }
        }

        await next().ConfigureAwait(false);
    }

    /// <summary>Of Direct Play voor dit verzoek uit moet. Alleen lezen; gooit bij een fout (het filter vangt die).</summary>
    internal async Task<bool> MoetCorrigeren(HttpRequest verzoek, IDictionary<string, object?> argumenten)
    {
        if (!diensten.GetRequiredService<IModuleSwitches>().IsAan(DevicesModule.ModuleSlug))
        {
            return false;
        }

        var module = diensten.GetRequiredService<DevicesModule>();
        if (!module.HeeftServerCorrectie())
        {
            return false;
        }

        var body = ServerCorrectie.LeesBody(Arg<object>("playbackInfoDto") ?? Arg<object>("openLiveStreamDto"));
        if (string.Equals(body.Profiel, DevicesModule.MediaGuardProfiel, StringComparison.Ordinal))
        {
            return false;
        }

        var sessie = await diensten.GetRequiredService<ISessionAuthenticator>().AuthenticeerAsync(verzoek).ConfigureAwait(false);
        if (sessie.GebruikerId is null || sessie.ApparaatId is null)
        {
            return false; // API-sleutel of geen apparaat: altijd uitgesloten.
        }

        var scopes = module.CorrectieScopes(sessie.ApparaatId);
        if (scopes.Count == 0 || (Arg<Guid?>("itemId") ?? body.ItemId) is not { } itemId
            || diensten.GetRequiredService<ILibraryManager>().GetItemById(itemId) is not { } item)
        {
            return false;
        }

        var audio = Arg<int?>("audioStreamIndex") ?? body.Audio;
        var ondertitel = Arg<int?>("subtitleStreamIndex") ?? body.Ondertitel;
        var bronId = Arg<string>("mediaSourceId") ?? body.BronId;
        foreach (var bron in diensten.GetRequiredService<IMediaSourceManager>().GetStaticMediaSources(item, false))
        {
            if (bronId is not null && !string.Equals(bron.Id, bronId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var combinatie = Combinatie.Van(ServerCorrectie.Container(bron.Container, bron.Path), bron.MediaStreams, audio, ondertitel);
            if (scopes.Any(s => Combinatie.Valt(s, combinatie)))
            {
                return true;
            }
        }

        return false;

        T? Arg<T>(string naam) => argumenten.TryGetValue(naam, out var w) && w is T t ? t : default;
    }
}
