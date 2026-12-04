using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// B03-029: de stand voor de Hub (alleen aantallen), het started-event, het verloren-volger-event en de koppelcontrole met MediaGuard (G8).
/// Niets hiervan noemt een gebruiker, apparaat, titel, pad of IP-adres: het netwerk wordt hier alleen in een klasse omgezet en geteld.
/// </summary>
internal sealed partial class WatchBewaking
{
    private readonly HashSet<Guid> _startGemeld = [];

    /// <summary>
    /// De decorator-status zonder bijwerking (geen event). <c>unknown</c> als hij niet te bepalen is: geen manager, of een dienst die niet te
    /// lezen is. Nooit een goede status zonder dat de decorator aantoonbaar actief is.
    /// </summary>
    /// <returns>Of de decorator actief is en de status.</returns>
    public (bool Actief, string Status) Peil()
    {
        try
        {
            return manager() switch
            {
                null => (false, "unknown"),
                WatchDecorator => (true, "healthy"),
                _ => (false, ZonderDecorator()),
            };
        }
        catch (InvalidOperationException)
        {
            return (false, "unknown");
        }
    }

    /// <summary>De levende stand: per groep het aantal deelnemers, volgers, VPN, extern en transcoderend. Alleen sessies die nu bestaan tellen.</summary>
    /// <returns>De stand; zonder decorator geen groepen.</returns>
    public WatchLive Lees()
    {
        var (actief, status) = Peil();
        return new WatchLive(actief, status, manager() is WatchDecorator decorator ? Stand(decorator) : []);
    }

    private List<WatchGroepStand> Stand(WatchDecorator decorator)
    {
        var huis = diensten.GetRequiredService<WatchHuishouden>();
        var volg = diensten.GetRequiredService<FollowController>();
        var live = sessies.Sessions.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return decorator.AlleLeden().GroupBy(l => l.Groep).Select(g =>
        {
            var sessieLijst = g.Select(l => live.GetValueOrDefault(l.Sessie)).OfType<MediaBrowser.Controller.Session.SessionInfo>().ToList();
            var klassen = sessieLijst.Select(s => huis.Netwerk(s.RemoteEndPoint)).ToList();
            return new WatchGroepStand(g.Key, sessieLijst.Count, volg.Aantal(g.Key), klassen.Count(k => k == "vpn"), klassen.Count(k => k == "extern"),
                sessieLijst.Count(s => s.PlayState?.PlayMethod == PlayMethod.Transcode));
        }).ToList();
    }

    /// <summary>Meldt <c>media.watchgroup.started</c> voor elke groep die twee of meer deelnemers heeft gekregen en nog niet gemeld is.</summary>
    /// <returns>Het aantal nieuwe meldingen.</returns>
    public int MeldStarts()
    {
        if (!schakelaars.IsAan(module.Slug) || manager() is not WatchDecorator decorator)
        {
            return 0;
        }

        var meldingen = 0;
        lock (_startGemeld)
        {
            _startGemeld.IntersectWith(module.Actief());
            foreach (var stand in Stand(decorator).Where(g => g.Deelnemers >= 2 && !_startGemeld.Contains(g.Groep)))
            {
                try
                {
                    module.MeldStart(stand);
                    _startGemeld.Add(stand.Groep);
                    meldingen++;
                }
                catch (JlException)
                {
                    log.LogWarning("Watch Together kan de start van een groep nog niet in de outbox bewaren.");
                }
            }
        }

        return meldingen;
    }

    /// <summary>Meldt <c>media.watchgroup.degraded</c> met reden <c>follower_lost</c>; een mislukte melding stopt de volgbewaking niet.</summary>
    /// <param name="groep">Groeps-ID.</param>
    public void MeldVolgerVerloren(Guid groep)
    {
        if (!schakelaars.IsAan(module.Slug))
        {
            return;
        }

        Stap(() => module.MeldDegraded(groep, "follower_lost", 1));
    }

    // G8 (B03-029): koppelt MediaGuard aan een Jellyfin-server en is die verbonden? De MediaGuard-viewerclient leest dat elk uur (alleen GET);
    // hier alleen het gemeten beeld, nooit een eigen aanroep. Zonder meting of weg naar MediaGuard: unknown, nooit healthy.
    private JsonObject MediaGuardKoppeling(DateTimeOffset nu)
    {
        const string Naam = "watch_together_mediaguard";
        var client = diensten.GetService<MediaGuardClient>();
        if (client is null || !client.HeeftVervoer)
        {
            return ConnectorService.Check(Naam, "unknown", nu, new JsonObject { ["reden"] = "geen_route_via_hub" });
        }

        var beeld = client.Beeld;
        var gemeten = beeld.GemetenOp ?? DateTimeOffset.MinValue.AddYears(2000);
        if (beeld.Status != MgStatus.Ok || beeld.ServerVerbonden is null || beeld.ServerSoort is null)
        {
            return ConnectorService.Check(Naam, "unknown", gemeten, new JsonObject { ["reden"] = beeld.Status == MgStatus.Ok ? "koppeling_onbekend" : beeld.Reden });
        }

        return beeld.ServerVerbonden == true && beeld.ServerSoort == "jellyfin"
            ? ConnectorService.Check(Naam, "healthy", gemeten)
            : ConnectorService.Check(Naam, "degraded", gemeten, new JsonObject { ["reden"] = "mediaguard_niet_aan_deze_server" });
    }
}
