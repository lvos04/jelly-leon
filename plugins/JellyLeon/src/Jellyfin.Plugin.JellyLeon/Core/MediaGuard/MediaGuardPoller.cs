using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>
/// De ene poller van de viewerclient: bij de start en daarna elke <see cref="MediaGuardClient.PollSeconds"/> seconden
/// één ronde. Zonder weg naar MediaGuard meet hij één keer ("onbekend") en stopt; er loopt dan geen timer.
/// </summary>
internal sealed class MediaGuardPoller : BackgroundService
{
    private readonly MediaGuardClient _client;
    private readonly TimeProvider _klok;
    private readonly Func<bool> _ondertitels;

    /// <summary>Maakt de poller; <paramref name="ondertitelsNodig"/> zegt of module Subtitles aan staat (dan leest elke ronde ook de ondertitelroutes).</summary>
    public MediaGuardPoller(MediaGuardClient client, TimeProvider klok, Func<bool>? ondertitelsNodig = null)
    {
        _client = client;
        _klok = klok;
        _ondertitels = ondertitelsNodig ?? (() => false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _client.VerversAsync(stoppingToken, _ondertitels()).ConfigureAwait(false);
            if (!_client.HeeftVervoer)
            {
                return;
            }

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(MediaGuardClient.PollSeconds), _klok);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await _client.VerversAsync(stoppingToken, _ondertitels()).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // De server stopt.
        }
    }
}
