using System;
using System.Net;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>
/// Welk MediaGuard-adres Jelly Leon accepteert (plan F4.10.1): loopback, RFC 1918 (10/8, 172.16/12, 192.168/16) of ULA (fc00::/7), of een
/// lokale naam zonder punt, of op .local, .lan of .home.arpa. Een openbaar adres niet. Jelly Leon heeft zelf geen netwerkclient (ADR-0032);
/// deze controle geldt voor het adres in de deeplink en is het toetsmiddel voor elk toekomstig vervoer.
/// shortcut: een naam wordt niet opgelost (geen DNS in de plugin); wie een vervoer met een naam bouwt, controleert het IP per verbinding (ADR-0032).
/// </summary>
internal static class MediaGuardAdres
{
    private static readonly string[] _lokaleEindes = [".local", ".lan", ".home.arpa"];

    /// <summary>Waar als <paramref name="host"/> een toegestaan IP-adres of een lokale naam is.</summary>
    public static bool Toegestaan(string host)
    {
        host = host.Trim('[', ']');
        if (IPAddress.TryParse(host, out var adres))
        {
            return LokaalAdres.IpToegestaan(adres); // de ene adresregel (ADR-0053), ook voor model-apps
        }

        return host.Length > 0 && (!host.Contains('.', StringComparison.Ordinal) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || Array.Exists(_lokaleEindes, e => host.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>De deeplink-basis zonder query of fragment, of <c>null</c> als het geen http(s)-adres op een toegestane host is (of gebruikersgegevens bevat).</summary>
    public static string? Deeplink(string? basis) =>
        Uri.TryCreate(basis, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0 && Toegestaan(uri.Host)
            ? uri.GetLeftPart(UriPartial.Path)
            : null;
}
