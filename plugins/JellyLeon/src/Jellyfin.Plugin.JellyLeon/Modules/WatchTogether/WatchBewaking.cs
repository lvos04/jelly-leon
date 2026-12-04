using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

internal sealed partial class WatchBewaking(Func<ISyncPlayManager?> manager, ISessionManager sessies, IServiceProvider diensten,
    IModuleSwitches schakelaars, WatchTogetherModule module, Outbox outbox, TimeProvider klok,
    ILogger<WatchBewaking> log) : BackgroundService, IHealthBron
{
    private readonly Lock _slot = new();
    private string? _vorigeStatus;

    public (bool Actief, string Status) Meet()
    {
        var actief = manager() is WatchDecorator;
        lock (_slot)
        {
            var status = "healthy";
            if (!actief)
            {
                status = ZonderDecorator();
                if (_vorigeStatus != status)
                {
                    try
                    {
                        outbox.Meld(module.Slug, "media.watchgroup.degraded", "module", module.Slug,
                            new JsonObject { ["reason"] = "decorator_inactive" });
                    }
                    catch (JlException)
                    {
                        // Blijf de uitval melden. De volgende peiling probeert het event opnieuw.
                        log.LogWarning("Watch Together kan de waarschuwing nog niet in de outbox bewaren.");
                        return (false, "down");
                    }
                }
            }

            _vorigeStatus = status;
            return (actief, status);
        }
    }

    // Zonder decorator zijn privé-groepen niet af te dwingen: down als gasten of kinderen zijn ingesteld, anders degraded.
    private string ZonderDecorator()
    {
        try
        {
            return schakelaars.HeeftGasten || diensten.GetRequiredService<IUserManager>().GetUsers().Any(u => diensten.GetRequiredService<KidPolicy>().IsKid(u)) ? "down" : "degraded";
        }
        catch (JlException)
        {
            return "down";
        }
    }

    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        if (schakelaars.IsAan(module.Slug))
        {
            var (actief, status) = Meet();
            yield return ConnectorService.Check("watch_together", status, nu, new JsonObject { ["decorator_active"] = actief });
            yield return MediaGuardKoppeling(nu);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var decorator = manager() as WatchDecorator; // Laat upstream zich als eerste op SessionEnded abonneren.
        void SessieEinde(object? sender, SessionEventArgs args) => decorator?.ControleerSessies(args.SessionInfo);

        sessies.SessionEnded += SessieEinde;
        // B03-026: elke seconde de volgers bewaken; het volgen stopt zo binnen 1 s na het einde van de controlerende sessie (eis 15 s).
        var volg = diensten.GetRequiredService<FollowController>();
        volg.VolgerVerloren += MeldVolgerVerloren;
        using var volgTik = klok.CreateTimer(_ => Stap(volg.Tik), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        // B03-025 route 1: elke seconde, zodat een groep ten hoogste LaggardGraceSeconds + 2 s stilstaat.
        using var haper = klok.CreateTimer(_ => Stap(() => decorator?.HaperTik()), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), klok);
            do
            {
                // B03-023: geen enkele fout mag de lus stoppen; de volgende tik probeert het opnieuw.
                Stap(() =>
                {
                    module.Start(klok.GetUtcNow());
                    decorator?.ControleerSessies(null);
                });
                IReadOnlyList<(Guid Kind, bool Kijktijd)> weg = [];
                Stap(() => weg = decorator?.BewaakKinderen() ?? []);
                foreach (var (kind, kijktijd) in weg)
                {
                    // Het kind is al uit de groep; een melding kan dat nooit tegenhouden.
                    try
                    {
                        var melder = diensten.GetRequiredService<InviteNotifier>();
                        await (kijktijd ? melder.MeldBuitenToegangstijd(kind, stoppingToken) : melder.MeldUitGroep(kind, stoppingToken)).ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // Een gemiste melding mag de bewaking niet stoppen.
                    catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
                    {
                        log.LogWarning("Watch Together kon een kind niet melden dat het uit de groep is gehaald ({Soort}).", fout.GetType().Name);
                    }
                }

                Stap(() =>
                {
                    if (schakelaars.IsAan(module.Slug))
                    {
                        Meet();
                        MeldStarts();
                    }
                });
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        finally
        {
            volg.VolgerVerloren -= MeldVolgerVerloren;
            sessies.SessionEnded -= SessieEinde;
        }
    }

    private void Stap(Action werk)
    {
        try
        {
            werk();
        }
#pragma warning disable CA1031 // De bewaking mag nooit stoppen door één mislukte stap (B03-023).
        catch (Exception fout)
#pragma warning restore CA1031
        {
            log.LogWarning("Watch Together kon een bewakingsstap niet uitvoeren ({Soort}).", fout.GetType().Name);
        }
    }
}
