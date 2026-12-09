using System;
using System.Net;

namespace Jellyfin.Plugin.JellyLeon.Core.ModelApps;

/// <summary>
/// De ene adresregel voor verkeer naar een dienst in huis (ADR-0053, S-P5-100): loopback, RFC 1918 (10/8, 172.16/12,
/// 192.168/16) of ULA (fc00::/7). Al het andere wordt geweigerd: openbare adressen, CGNAT 100.64/10 (behalve met de vlag
/// voor embeddings), link-local (169.254/16 met het metadata-adres, fe80::/10), 0.0.0.0/8, :: en multicast. Een IPv4-adres
/// in IPv6 (<c>::ffff:a.b.c.d</c>) telt als dat IPv4-adres. De MediaGuard-deeplink (<c>MediaGuardAdres</c>) gebruikt dezelfde regel.
/// </summary>
internal static class LokaalAdres
{
    /// <summary>Waar als <paramref name="adres"/> loopback, RFC 1918 of ULA is (of CGNAT met <paramref name="cgnatToegestaan"/>).</summary>
    public static bool IpToegestaan(IPAddress adres, bool cgnatToegestaan = false)
    {
        ArgumentNullException.ThrowIfNull(adres);
        if (adres.IsIPv4MappedToIPv6)
        {
            adres = adres.MapToIPv4();
        }

        var b = adres.GetAddressBytes();
        if (b.Length == 4)
        {
            return b[0] == 127 || b[0] == 10 || (b[0] == 172 && (b[1] & 0xF0) == 16) || (b[0] == 192 && b[1] == 168)
                || (cgnatToegestaan && b[0] == 100 && (b[1] & 0xC0) == 64);
        }

        // IPv6: alleen ::1 en fc00::/7. :: (onbepaald), fe80::/10, multicast, 6to4/NAT64 en de rest vallen af.
        return adres.Equals(IPAddress.IPv6Loopback) || (b.Length == 16 && (b[0] & 0xFE) == 0xFC);
    }

    /// <summary>
    /// Het basisadres van een model-app: alleen <c>http</c> of <c>https</c>, zonder gebruikersgegevens, query of fragment. Een host
    /// die een IP-adres is, moet al hier door <see cref="IpToegestaan"/> (System.Uri zet decimale, octale en hexadecimale
    /// schrijfwijzen eerst om). Een naam wordt pas per verbinding opgelost en gecontroleerd (<see cref="ModelAppVervoer"/>).
    /// </summary>
    /// <param name="url">Het ingestelde adres.</param>
    /// <param name="reden">Bij null: <c>adres_ontbreekt</c>, <c>adres_ongeldig</c> of <c>adres_geweigerd</c>.</param>
    /// <param name="cgnatToegestaan">Alleen embeddings met de vlag <c>Embeddings.AllowCgnatRange</c>.</param>
    /// <returns>Het basisadres, of null.</returns>
    public static Uri? Basis(string? url, out string reden, bool cgnatToegestaan = false)
    {
        reden = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            reden = "adres_ontbreekt";
            return null;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0
            || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.Host.Length == 0)
        {
            reden = "adres_ongeldig";
            return null;
        }

        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
        {
            if (!IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) || !IpToegestaan(ip, cgnatToegestaan))
            {
                reden = "adres_geweigerd";
                return null;
            }
        }
        else if (uri.HostNameType != UriHostNameType.Dns)
        {
            reden = "adres_ongeldig";
            return null;
        }

        return new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }
}
