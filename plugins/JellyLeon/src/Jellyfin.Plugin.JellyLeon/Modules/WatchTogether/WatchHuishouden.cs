using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>Eén Jellyfin-account zoals Watch Together het ziet: alleen gelezen, nooit gewijzigd (de module wijzigt geen UserPolicy).</summary>
internal sealed record WatchAccount(Guid Id, string Naam, bool IsBeheerder, bool IsKind, bool IsGast, bool IsVerborgen, bool IsUitgeschakeld,
    string SyncPlay, bool OpAfstand, int? BitrateOpAfstand)
{
    /// <summary>Gets a value indicating whether dit een niet-verborgen huishoudgebruiker is (BG-11: geen gast, geen kind, niet verborgen).</summary>
    public bool IsHuishouden => !IsKind && !IsGast && !IsVerborgen && !IsUitgeschakeld;
}

/// <summary>Netwerkinstellingen van de server zoals E16 ze toont.</summary>
internal sealed record WatchNetwerk(bool OpAfstand, string Filter, bool VpnInLan);

/// <summary>Leest gebruikers voor de zichtbaarheid (B03-022). Bij twijfel geldt een account niet als huishouden (fail-closed).</summary>
internal sealed class WatchHuishouden(IServiceProvider diensten, IModuleSwitches schakelaars)
{
    /// <summary>Het account, of null als het niet bestaat of niet te beoordelen is.</summary>
    /// <param name="id">Gebruikers-ID.</param>
    /// <returns>Het account of null.</returns>
    public WatchAccount? Lees(Guid id)
    {
        try
        {
            var gebruiker = diensten.GetRequiredService<IUserManager>().GetUserById(id);
            return gebruiker is null ? null : Maak(gebruiker);
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Alle accounts voor de alleen-lezen rechtencontrole (E16).</summary>
    /// <returns>De accounts op naam gesorteerd.</returns>
    public IReadOnlyList<WatchAccount> Alle() =>
        diensten.GetRequiredService<IUserManager>().GetUsers().Select(Maak).OrderBy(a => a.Naam, StringComparer.Ordinal).ToList();

    /// <summary>De netwerkinstellingen van de server voor E16 (alleen gelezen), of null als ze niet te lezen zijn.</summary>
    /// <returns>Externe toegang, soort IP-filter en of het VPN-bereik als lokaal netwerk telt.</returns>
    public WatchNetwerk? Netwerk()
    {
        if (diensten.GetService<IConfigurationManager>() is not { } configuratie)
        {
            return null;
        }

        try
        {
            var netwerk = configuratie.GetNetworkConfiguration();
            var filter = netwerk.RemoteIPFilter.Length == 0 ? "leeg" : netwerk.IsRemoteIPFilterBlacklist ? "blocklist" : "allowlist";
            return new WatchNetwerk(netwerk.EnableRemoteAccess, filter, netwerk.LocalNetworkSubnets.Any(OverlaptVpn));
        }
        catch (Exception fout) when (fout is InvalidOperationException or ArgumentException or System.IO.IOException)
        {
            return null;
        }
    }

    // Gedeelde adresruimte uit RFC 6598 (o.a. Tailscale): VPN mag nooit als lokaal netwerk tellen.
    private static readonly IPNetwork Vpn = new(new IPAddress([100, 64, 0, 0]), 10);

    private static bool OverlaptVpn(string subnet) =>
        IPNetwork.TryParse(subnet, out var net) && (Vpn.Contains(net.BaseAddress) || net.Contains(Vpn.BaseAddress));

    private WatchAccount Maak(Jellyfin.Database.Implementations.Entities.User gebruiker)
    {
        var kindbeleid = diensten.GetService<KidPolicy>();
        var kind = kindbeleid?.IsKid(gebruiker) ?? KidPolicy.Signalen(gebruiker).SteltKindVoor;
        return new WatchAccount(gebruiker.Id, gebruiker.Username, gebruiker.HasPermission(PermissionKind.IsAdministrator), kind,
            schakelaars.IsGast(gebruiker.Id), gebruiker.HasPermission(PermissionKind.IsHidden), gebruiker.HasPermission(PermissionKind.IsDisabled),
            gebruiker.SyncPlayAccess.ToString(), gebruiker.HasPermission(PermissionKind.EnableRemoteAccess), gebruiker.RemoteClientBitrateLimit);
    }
}
