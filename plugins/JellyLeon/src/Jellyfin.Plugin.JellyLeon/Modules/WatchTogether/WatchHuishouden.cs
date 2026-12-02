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
internal sealed class WatchHuishouden(IServiceProvider diensten, IModuleSwitches schakelaars, TimeProvider klok)
{
    /// <summary>
    /// B03-023: mag <paramref name="ander"/> met dit kind in één groep (en ziet het kind zijn naam)? Alleen het kind zelf, een
    /// ingestelde verzorger die zelf volwaardig huishoudlid is, of een volwassen beheerder. Geen verzorgers ingesteld = alleen beheerders.
    /// </summary>
    /// <param name="kind">Gebruikers-ID van het kind.</param>
    /// <param name="ander">Het andere account, of null als het niet te lezen is (dan nee).</param>
    /// <returns>Waar als het mag.</returns>
    public bool MagBijKind(Guid kind, WatchAccount? ander) => ander is not null && (ander.Id == kind
        || (ander.IsHuishouden && schakelaars.Verzorgers(kind).Contains(ander.Id))
        || (ander.IsBeheerder && !ander.IsKind && !ander.IsUitgeschakeld));

    /// <summary>
    /// De netwerkklasse van een sessie: lan, vpn of extern. VPN (100.64.0.0/10 en het Tailscale-bereik fd7a:115c:a1e0::/48) telt
    /// nooit als lokaal; een ander ULA-adres (fc00::/7), een onleesbaar adres of een ontbrekende netwerkdienst telt als extern
    /// (fail-closed, F1.4.4, besluit regisseur S-G3-18).
    /// </summary>
    /// <param name="adres">SessionInfo.RemoteEndPoint.</param>
    /// <returns>lan, vpn of extern.</returns>
    public string Netwerk(string? adres)
    {
        if (!IPAddress.TryParse(adres, out var ip))
        {
            if (!IPEndPoint.TryParse(adres ?? string.Empty, out var eind))
            {
                return "extern";
            }

            ip = eind.Address;
        }

        ip = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
        if (Vpn.Contains(ip) || VpnV6.Contains(ip))
        {
            return "vpn";
        }

        if (Ula.Contains(ip))
        {
            return "extern";
        }

        try
        {
            return diensten.GetService<INetworkManager>()?.IsInLocalNetwork(ip) == true ? "lan" : "extern";
        }
        catch (Exception fout) when (fout is InvalidOperationException or ArgumentException)
        {
            return "extern";
        }
    }

    /// <summary>
    /// Waar als het account toegangstijden heeft en het nu daarbuiten is (dezelfde regel als upstream IsParentalScheduleAllowed,
    /// maar met de klok van de module). Een onleesbaar account geldt als buiten de toegangstijd (fail-closed).
    /// </summary>
    /// <param name="id">Gebruikers-ID.</param>
    /// <returns>Waar als het account nu buiten zijn toegangstijden valt.</returns>
    public bool BuitenToegangstijd(Guid id)
    {
        try
        {
            if (diensten.GetRequiredService<IUserManager>().GetUserById(id) is not { } gebruiker)
            {
                return true;
            }

            var nu = klok.GetLocalNow();
            var uur = nu.TimeOfDay.TotalHours;
            return gebruiker.AccessSchedules.Count > 0
                && !gebruiker.AccessSchedules.Any(s => s.DayOfWeek.Contains(nu.DayOfWeek) && uur >= s.StartHour && uur <= s.EndHour);
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>
    /// Waar als dit account elk item mag zien, met dezelfde controle als de upstream-wachtrijcontrole (Group.HasAccessToQueue,
    /// UG-F1-2): leeftijdsgrens, geblokkeerde tags en bibliotheken. Onbekend item of account = nee.
    /// </summary>
    /// <param name="id">Gebruikers-ID.</param>
    /// <param name="items">Item-ID's van de wachtrij.</param>
    /// <returns>Waar als alle items voor dit account zichtbaar zijn.</returns>
    public bool MagAlleItems(Guid id, IReadOnlyList<Guid> items)
    {
        try
        {
            var bibliotheek = diensten.GetRequiredService<ILibraryManager>();
            return diensten.GetRequiredService<IUserManager>().GetUserById(id) is { } gebruiker
                && items.All(i => bibliotheek.GetItemById(i) is { } item && item.IsVisibleStandalone(gebruiker));
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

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

    // Het IPv6-bereik van Tailscale; de rest van fc00::/7 (ULA) is voor een kind nooit lokaal.
    private static readonly IPNetwork VpnV6 = IPNetwork.Parse("fd7a:115c:a1e0::/48");

    private static readonly IPNetwork Ula = IPNetwork.Parse("fc00::/7");

    private static bool OverlaptVpn(string subnet) =>
        IPNetwork.TryParse(subnet, out var net) && new[] { Vpn, VpnV6 }.Any(v => v.Contains(net.BaseAddress) || net.Contains(v.BaseAddress));

    private WatchAccount Maak(Jellyfin.Database.Implementations.Entities.User gebruiker)
    {
        var kindbeleid = diensten.GetService<KidPolicy>();
        var kind = kindbeleid?.IsKid(gebruiker) ?? KidPolicy.Signalen(gebruiker).SteltKindVoor;
        return new WatchAccount(gebruiker.Id, gebruiker.Username, gebruiker.HasPermission(PermissionKind.IsAdministrator), kind,
            schakelaars.IsGast(gebruiker.Id), gebruiker.HasPermission(PermissionKind.IsHidden), gebruiker.HasPermission(PermissionKind.IsDisabled),
            gebruiker.SyncPlayAccess.ToString(), gebruiker.HasPermission(PermissionKind.EnableRemoteAccess), gebruiker.RemoteClientBitrateLimit);
    }
}
