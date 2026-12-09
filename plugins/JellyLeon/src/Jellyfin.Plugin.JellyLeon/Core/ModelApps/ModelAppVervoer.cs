using System;
using System.Buffers;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.JellyLeon.Core.ModelApps;

/// <summary>Eén verzoek aan een model-app: methode <c>GET</c> of <c>POST</c>, een vast pad onder het basisadres, optioneel JSON en het geheim.</summary>
internal sealed record ModelAppVerzoek(Uri Basis, string Methode, string Pad, byte[]? Json = null, string? Geheim = null, bool CgnatToegestaan = false);

/// <summary>
/// Het antwoord van een model-app. <see cref="Fout"/> is een vast woord als er geen bruikbaar antwoord kwam: <c>adres_geweigerd</c>,
/// <c>doorverwijzing</c> (een 3xx wordt nooit gevolgd), <c>onbereikbaar</c> (geen verbinding, time-out of te groot antwoord) of
/// <c>verzoek_ongeldig</c>. Nooit een foutmelding van het netwerk: die kan het adres of een kop bevatten.
/// </summary>
internal sealed record ModelAppAntwoord(int Status, byte[] Inhoud, int? RetryAfterSeconden, string? Fout)
{
    public bool Gelukt => Fout is null && Status is >= 200 and < 300;
}

/// <summary>De fabriek voor alle uitgaande verzoeken naar model-apps (ADR-0053); een module maakt nooit zelf een HTTP-client (analyzer JL0001).</summary>
internal interface IModelAppVervoer
{
    /// <summary>Stuurt één verzoek. Gooit nooit voor een netwerkfout; alleen bij annulering door de aanroeper.</summary>
    Task<ModelAppAntwoord> StuurAsync(ModelAppVerzoek verzoek, CancellationToken annulering);
}

/// <summary>
/// De transportklasse voor model-apps (ADR-0053, <c>Regels.NetwerkKlassen</c>). Per verzoek een nieuwe verbinding: de klasse lost de
/// naam zelf op, elk gevonden adres moet door <see cref="LokaalAdres.IpToegestaan"/>, en de client verbindt rechtstreeks met dat ene
/// IP-adres (de kop Host en bij https de servernaam blijven de naam). Zo kan een tweede naamomzetting (DNS-rebinding) geen ander adres
/// geven dan het gecontroleerde. Nooit een redirect, nooit een proxy (ook niet uit de omgeving), geen cookies,
/// vaste tijdgrenzen (5 s verbinden, 15 s voor het hele verzoek) en hooguit 4 MiB antwoord. Logt niets: het geheim staat alleen in
/// de kop Authorization van het verzoek.
/// </summary>
internal sealed class ModelAppVervoer : IModelAppVervoer
{
    public const int MaxAntwoord = 4 * 1024 * 1024;

    public static readonly TimeSpan Verbinden = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan Lezen = TimeSpan.FromSeconds(15);

    private static readonly SearchValues<char> _padVerboden = SearchValues.Create("?#\\@\r\n%");

    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _dns;

    public ModelAppVervoer()
        : this(Dns.GetHostAddressesAsync)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ModelAppVervoer"/> class met een eigen naamomzetting (tests: DNS-rebinding).</summary>
    internal ModelAppVervoer(Func<string, CancellationToken, Task<IPAddress[]>> dns)
    {
        _dns = dns;
    }

    public async Task<ModelAppAntwoord> StuurAsync(ModelAppVerzoek verzoek, CancellationToken annulering)
    {
        ArgumentNullException.ThrowIfNull(verzoek);
        if (verzoek.Methode is not ("GET" or "POST") || !verzoek.Pad.StartsWith('/') || verzoek.Pad.Contains("..", StringComparison.Ordinal)
            || verzoek.Pad.AsSpan().IndexOfAny(_padVerboden) >= 0 || (verzoek.Geheim is { } g && g.Any(c => c < 0x21 || c > 0x7E)))
        {
            return new(0, [], null, "verzoek_ongeldig");
        }

        if (LokaalAdres.Basis(verzoek.Basis.OriginalString, out _, verzoek.CgnatToegestaan) is not { } basis)
        {
            return new(0, [], null, "adres_geweigerd");
        }

        IPAddress doelIp;
        try
        {
            var adressen = IPAddress.TryParse(basis.Host.Trim('[', ']'), out var ip) ? [ip] : await _dns(basis.IdnHost, annulering).ConfigureAwait(false);
            if (adressen.Length == 0 || !adressen.All(a => LokaalAdres.IpToegestaan(a, verzoek.CgnatToegestaan)))
            {
                return new(0, [], null, "adres_geweigerd");
            }

            doelIp = adressen[0].IsIPv4MappedToIPv6 ? adressen[0].MapToIPv4() : adressen[0];
        }
        catch (Exception fout) when (fout is SocketException or ArgumentException || (fout is OperationCanceledException && !annulering.IsCancellationRequested))
        {
            return new(0, [], null, "onbereikbaar");
        }

        var doel = new UriBuilder(new Uri(basis, verzoek.Pad.TrimStart('/'))) { Host = doelIp.AddressFamily == AddressFamily.InterNetworkV6 ? "[" + doelIp + "]" : doelIp.ToString() }.Uri;
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ConnectTimeout = Verbinden,
            PooledConnectionLifetime = TimeSpan.Zero,
        };
        handler.SslOptions.TargetHost = basis.IdnHost;
        using var http = new HttpClient(handler) { Timeout = Lezen, MaxResponseContentBufferSize = MaxAntwoord };
        using var bericht = new HttpRequestMessage(verzoek.Methode == "POST" ? HttpMethod.Post : HttpMethod.Get, doel);
        bericht.Headers.Host = basis.IsDefaultPort ? basis.IdnHost : basis.IdnHost + ":" + basis.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (verzoek.Geheim is { Length: > 0 } geheim)
        {
            bericht.Headers.Authorization = new AuthenticationHeaderValue("Bearer", geheim);
        }

        if (verzoek.Json is { } json)
        {
            bericht.Content = new ByteArrayContent(json);
            bericht.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        try
        {
            using var antwoord = await http.SendAsync(bericht, HttpCompletionOption.ResponseContentRead, annulering).ConfigureAwait(false);
            var status = (int)antwoord.StatusCode;
            if (status is >= 300 and <= 399)
            {
                return new(status, [], null, "doorverwijzing");
            }

            var inhoud = await antwoord.Content.ReadAsByteArrayAsync(annulering).ConfigureAwait(false);
            return new(status, inhoud, WachtSeconden(antwoord.Headers.RetryAfter), null);
        }
        catch (Exception fout) when (fout is HttpRequestException or SocketException or InvalidOperationException
            || (fout is OperationCanceledException && !annulering.IsCancellationRequested))
        {
            return new(0, [], null, "onbereikbaar");
        }
    }

    /// <summary>Retry-After als seconden (minstens 1); nooit ingekort. Null als de kop ontbreekt.</summary>
    private static int? WachtSeconden(RetryConditionHeaderValue? kop) =>
        kop?.Delta is { } d ? Math.Max(1, (int)Math.Ceiling(d.TotalSeconds))
        : kop?.Date is { } datum ? Math.Max(1, (int)Math.Ceiling((datum - DateTimeOffset.UtcNow).TotalSeconds))
        : null;
}
