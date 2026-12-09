using System;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// S-P5-100 (ADR-0053): de ene adresregel voor model-apps en de ene vervoerder. Alle adressen hier zijn loopback, privé of uit de
/// documentatiereeksen (RFC 5737, RFC 3849); er gaat geen verkeer naar buiten. De server is een nagebootste app op 127.0.0.1 (mock).
/// </summary>
public sealed class ModelAppsTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.1.2.3")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.1.10")]
    [InlineData("::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("fc00::1")]
    [InlineData("::ffff:10.0.0.1")]
    public void LokaalAdres_LoopbackRfc1918EnUla_Toegestaan(string adres) => Assert.True(LokaalAdres.IpToegestaan(IPAddress.Parse(adres)));

    [Theory]
    [InlineData("100.64.0.1")] // CGNAT
    [InlineData("100.127.255.254")]
    [InlineData("203.0.113.7")] // openbaar (documentatiereeks)
    [InlineData("198.51.100.20")]
    [InlineData("172.32.0.1")]
    [InlineData("172.15.255.255")]
    [InlineData("169.254.169.254")] // metadata
    [InlineData("169.254.1.1")] // link-local
    [InlineData("fe80::1")]
    [InlineData("::")]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("::ffff:203.0.113.7")] // IPv4 in IPv6 met een openbaar adres
    [InlineData("::ffff:100.64.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("ff02::1")]
    [InlineData("2001:db8::1")]
    [InlineData("64:ff9b::cb00:7107")] // NAT64 naar een openbaar adres
    [InlineData("255.255.255.255")]
    public void LokaalAdres_AlHetAndere_Geweigerd(string adres) => Assert.False(LokaalAdres.IpToegestaan(IPAddress.Parse(adres)));

    [Fact]
    public void LokaalAdres_CgnatAlleenMetDeVlag()
    {
        Assert.True(LokaalAdres.IpToegestaan(IPAddress.Parse("100.64.0.1"), cgnatToegestaan: true));
        Assert.False(LokaalAdres.IpToegestaan(IPAddress.Parse("100.128.0.1"), cgnatToegestaan: true));
    }

    [Theory]
    [InlineData(null, "adres_ontbreekt")]
    [InlineData("", "adres_ontbreekt")]
    [InlineData("ftp://10.0.0.5/", "adres_ongeldig")]
    [InlineData("file:///etc/passwd", "adres_ongeldig")]
    [InlineData("http://gebruiker:wachtwoord@10.0.0.5/", "adres_ongeldig")]
    [InlineData("http://10.0.0.5/?x=1", "adres_ongeldig")]
    [InlineData("http://10.0.0.5/#x", "adres_ongeldig")]
    [InlineData("http://203.0.113.7:8080/", "adres_geweigerd")]
    [InlineData("http://100.64.0.1:8080/", "adres_geweigerd")]
    [InlineData("http://169.254.169.254/", "adres_geweigerd")]
    [InlineData("http://[fe80::1]/", "adres_geweigerd")]
    [InlineData("http://[::]/", "adres_geweigerd")]
    [InlineData("http://0.0.0.0/", "adres_geweigerd")]
    [InlineData("http://[::ffff:203.0.113.7]/", "adres_geweigerd")]
    public void LokaalAdres_Basis_WeigertMetEenVastWoord(string? url, string reden)
    {
        Assert.Null(LokaalAdres.Basis(url, out var gekregen));
        Assert.Equal(reden, gekregen);
    }

    [Fact]
    public void LokaalAdres_Basis_NormaliseertMetAfsluitendeSchuine()
    {
        Assert.Equal("http://10.0.0.5:8080/mt/", LokaalAdres.Basis(" http://10.0.0.5:8080/mt ", out _)!.ToString());
        Assert.Equal("http://mt.lokaal/", LokaalAdres.Basis("http://mt.lokaal", out _)!.ToString()); // een naam: per verbinding gecontroleerd
    }

    [Theory]
    [InlineData("3405803783")] // 203.0.113.7 decimaal
    [InlineData("0xcb007107")] // hexadecimaal
    [InlineData("0313.0.0161.07")] // octaal
    [InlineData("1681915905")] // 100.64.0.1 decimaal
    public async Task Vervoer_AndereSchrijfwijzeVanEenOpenbaarAdres_Geweigerd(string host)
    {
        var uitkomst = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri("http://" + host + ":8080/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("adres_geweigerd", uitkomst.Fout);
    }

    [Fact]
    public async Task Vervoer_Loopback_StuurtHostEnBearerEnLeestHetAntwoord()
    {
        using var app = new NepModelApp(_ => (200, "Content-Type: application/json\r\n", """{"status":"ready"}"""));
        var uitkomst = await new ModelAppVervoer().StuurAsync(
            new ModelAppVerzoek(new Uri($"http://127.0.0.1:{app.Poort}/"), "POST", "/translate/v1/batch", Encoding.UTF8.GetBytes("{}"), NepMt.Geheim), TestContext.Current.CancellationToken);
        Assert.True(uitkomst.Gelukt);
        Assert.Equal("""{"status":"ready"}""", Encoding.UTF8.GetString(uitkomst.Inhoud));
        var verzoek = Assert.Single(app.Verzoeken);
        Assert.StartsWith("POST /translate/v1/batch HTTP/1.1", verzoek, StringComparison.Ordinal);
        Assert.Contains($"Host: 127.0.0.1:{app.Poort}", verzoek, StringComparison.Ordinal);
        Assert.Contains("Authorization: Bearer " + NepMt.Geheim, verzoek, StringComparison.Ordinal);
        Assert.DoesNotContain("Cookie", verzoek, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task Vervoer_Omleiding_WordtNooitGevolgd(int status)
    {
        using var app = new NepModelApp(kop => kop.StartsWith("GET /readyz", StringComparison.Ordinal)
            ? (status, "Location: http://127.0.0.1:1/elders\r\n", string.Empty)
            : (200, string.Empty, "elders"));
        var uitkomst = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri($"http://127.0.0.1:{app.Poort}/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("doorverwijzing", uitkomst.Fout);
        Assert.False(uitkomst.Gelukt);
        Assert.Single(app.Verzoeken); // geen tweede verzoek, ook niet naar dezelfde server
    }

    [Fact]
    public async Task Vervoer_DnsRebinding_TweedeOmzettingNaarOpenbaarAdres_Geweigerd_ZonderVerbinding()
    {
        using var app = new NepModelApp(_ => (200, string.Empty, "ok"));
        var ronde = 0;
        var vervoer = new ModelAppVervoer((naam, _) =>
        {
            Assert.Equal("mt.lokaal", naam);
            return Task.FromResult(Interlocked.Increment(ref ronde) == 1 ? new[] { IPAddress.Loopback } : [IPAddress.Parse("203.0.113.7")]);
        });
        var basis = new Uri($"http://mt.lokaal:{app.Poort}/");

        var eerste = await vervoer.StuurAsync(new ModelAppVerzoek(basis, "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.True(eerste.Gelukt);
        Assert.Contains($"Host: mt.lokaal:{app.Poort}", Assert.Single(app.Verzoeken), StringComparison.Ordinal); // de naam blijft de Host-kop

        var tweede = await vervoer.StuurAsync(new ModelAppVerzoek(basis, "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("adres_geweigerd", tweede.Fout);
        Assert.Single(app.Verzoeken);
    }

    [Theory]
    [InlineData("127.0.0.1", "203.0.113.7")] // één openbaar adres tussen de privé-adressen is genoeg om te weigeren
    [InlineData("::ffff:203.0.113.7")]
    [InlineData("100.64.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData]
    public async Task Vervoer_NaamMetEenNietToegestaanAdres_Geweigerd(params string[] adressen)
    {
        using var app = new NepModelApp(_ => (200, string.Empty, "ok"));
        var vervoer = new ModelAppVervoer((_, _) => Task.FromResult(adressen.Select(IPAddress.Parse).ToArray()));
        var uitkomst = await vervoer.StuurAsync(new ModelAppVerzoek(new Uri($"http://mt.lokaal:{app.Poort}/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("adres_geweigerd", uitkomst.Fout);
        Assert.Empty(app.Verzoeken);
    }

    [Theory]
    [InlineData("PUT", "/readyz", null)]
    [InlineData("GET", "readyz", null)]
    [InlineData("GET", "/translate/../admin", null)]
    [InlineData("GET", "/readyz?x=1", null)]
    [InlineData("GET", "/readyz#x", null)]
    [InlineData("GET", "/a%2f..%2fb", null)]
    [InlineData("GET", "/readyz\r\nHost: elders", null)]
    [InlineData("GET", "/@elders/readyz", null)]
    [InlineData("GET", "/readyz", "geheim\r\nX-Kop: 1")]
    [InlineData("GET", "/readyz", "geheim met spatie")]
    public async Task Vervoer_OngeldigVerzoek_GaatNietDeDeurUit(string methode, string pad, string? geheim)
    {
        using var app = new NepModelApp(_ => (200, string.Empty, "ok"));
        var uitkomst = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri($"http://127.0.0.1:{app.Poort}/"), methode, pad, null, geheim), TestContext.Current.CancellationToken);
        Assert.Equal("verzoek_ongeldig", uitkomst.Fout);
        Assert.Empty(app.Verzoeken);
    }

    [Fact]
    public async Task Vervoer_RetryAfterWordtNietIngekort()
    {
        using var app = new NepModelApp(_ => (503, "Retry-After: 42\r\n", """{"code":"engine_unavailable"}"""));
        var uitkomst = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri($"http://127.0.0.1:{app.Poort}/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal((503, 42, false), (uitkomst.Status, uitkomst.RetryAfterSeconden, uitkomst.Gelukt));
        Assert.Null(uitkomst.Fout);
    }

    [Fact]
    public async Task Vervoer_TeGrootAntwoordEnGeenServer_Onbereikbaar()
    {
        using var app = new NepModelApp(_ => (200, "Content-Length: " + (ModelAppVervoer.MaxAntwoord + 1) + "\r\n", "x"));
        var groot = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri($"http://127.0.0.1:{app.Poort}/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("onbereikbaar", groot.Fout);

        var poort = app.Poort;
        app.Dispose();
        var weg = await new ModelAppVervoer().StuurAsync(new ModelAppVerzoek(new Uri($"http://127.0.0.1:{poort}/"), "GET", "/readyz"), TestContext.Current.CancellationToken);
        Assert.Equal("onbereikbaar", weg.Fout);
    }
}
