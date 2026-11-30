using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon;

/// <summary>
/// Spike F5-S2 (b) en (e) (S-G2-34, ADR-0039). Alleen in de proefbouw SpikeF5S2 (tools/jelly-leon/bouw_spike_f5s2.sh) en
/// per deel nog achter een eigen schakelaar met precies de waarde "1". De gewone analyzer weigert de regels die met
/// "in de gewone bouw" gemarkeerd zijn (test GewoneBouwWeigertDeSpikeF5S2Proef).
/// </summary>
public sealed class SpikeF5S2Registrator : IPluginServiceRegistrator
{
    /// <summary>Spike (b): een globaal MVC-actionfilter dat de antwoorden van de PlaybackInfo-route waarneemt.</summary>
    public const string ActionFilterSchakelaar = "JELLYLEON_SPIKE_ACTIONFILTER";

    /// <summary>Spike (e): het videogeheugen per ffmpeg-proces uit DRM-fdinfo lezen.</summary>
    public const string FdinfoSchakelaar = "JELLYLEON_SPIKE_FDINFO";

    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        if (Environment.GetEnvironmentVariable(ActionFilterSchakelaar) == "1")
        {
            serviceCollection.Configure<MvcOptions>(o => o.Filters.Add<PlaybackInfoWaarnemer>()); // JL0001 in de gewone bouw
        }

        if (Environment.GetEnvironmentVariable(FdinfoSchakelaar) == "1")
        {
            serviceCollection.AddHostedService<FdinfoLezer>();
        }
    }
}

/// <summary>
/// Neemt het antwoord van elke serveractie waar en reageert alleen op een <see cref="PlaybackInfoResponse"/>: één logregel
/// en één antwoordkop (bewijs dat het filter het antwoord vóór het schrijven kan aanvullen). De body blijft ongewijzigd.
/// </summary>
internal sealed class PlaybackInfoWaarnemer(ILogger<PlaybackInfoWaarnemer> log) : IAsyncActionFilter // JL0001 in de gewone bouw
{
    public const string Kop = "X-JellyLeon-Spike-ActionFilter";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var na = await next().ConfigureAwait(false);
        if (na.Result is ObjectResult { Value: PlaybackInfoResponse antwoord })
        {
            var aantal = antwoord.MediaSources.Count; // JL0001 in de gewone bouw
            na.HttpContext.Response.Headers[Kop] = "mediasources=" + aantal;
            log.LogInformation("JL-SPIKE-F5S2-B PlaybackInfo waargenomen methode={Methode} mediabronnen={Aantal}", na.HttpContext.Request.Method, aantal);
        }
    }
}

/// <summary>
/// Leest elke twee seconden de DRM-fdinfo van elk ffmpeg-proces dat deze server (als dezelfde gebruiker) ziet en logt de
/// regels die met "drm-" beginnen. Lezen alleen; een weigering of een verdwenen proces komt als type in de log.
/// </summary>
internal sealed class FdinfoLezer(ILogger<FdinfoLezer> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var klok = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await klok.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            foreach (var proces in Directory.EnumerateDirectories("/proc").Select(Path.GetFileName).Where(n => n is not null && n.All(char.IsAsciiDigit)))
            {
                Lees(proces!);
            }
        }
    }

    private void Lees(string pid)
    {
        try
        {
            if (File.ReadAllText($"/proc/{pid}/comm").Trim() != "ffmpeg")
            {
                return;
            }

            var gezien = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fd in Directory.EnumerateFileSystemEntries($"/proc/{pid}/fd"))
            {
                if (new FileInfo(fd).LinkTarget is not { } doel || !doel.StartsWith("/dev/dri/", StringComparison.Ordinal))
                {
                    continue;
                }

                var regels = File.ReadAllLines($"/proc/{pid}/fdinfo/{Path.GetFileName(fd)}").Where(r => r.StartsWith("drm-", StringComparison.Ordinal)).ToArray();
                var client = regels.FirstOrDefault(r => r.StartsWith("drm-client-id:", StringComparison.Ordinal)) ?? fd;
                if (gezien.Add(client))
                {
                    log.LogInformation("JL-SPIKE-F5S2-E fdinfo pid={Pid} node={Node} {Regels}", pid, doel, string.Join(" | ", regels));
                }
            }
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            log.LogInformation("JL-SPIKE-F5S2-E geweigerd pid={Pid} fout={Fout}", pid, fout.GetType().Name);
        }
    }
}
