using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

[System.Runtime.Versioning.SupportedOSPlatform("linux")]
public sealed class OpslagGeheimTests : IDisposable
{
    private readonly Harnas _h = new();

    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpstartAls568_OnveiligeRechtenWordenOokNaGebruikGeweigerd(bool mapTeRuim)
    {
        var opslag = _h.Dienst<SecretStore>();
        await opslag.StartAsync(TestContext.Current.CancellationToken);
        var map = _h.Dienst<JlPaths>().SecretsDir;
        var bestand = Path.Combine(map, "opaque-id.salt");
        var origineel = await File.ReadAllBytesAsync(bestand, TestContext.Current.CancellationToken);
        Assert.Equal(32, origineel.Length);
        Assert.Equal("568", JlPaths.OpslagGebruiker());
        Assert.Equal((UnixFileMode)448, File.GetUnixFileMode(map));
        Assert.Equal((UnixFileMode)384, File.GetUnixFileMode(bestand));
        Assert.Equal("healthy", Assert.Single(opslag.Checks(_h.Klok.Nu))["status"]!.GetValue<string>());
        _ = opslag.OpaakId("test", "eerste");
        var doel = mapTeRuim ? map : bestand;
        var modus = mapTeRuim ? (UnixFileMode)493 : (UnixFileMode)420;
        File.SetUnixFileMode(doel, modus);
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.OpaakId("test", "volgende")).Status);
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.Schrijf("opaque-id.salt", [1])).Status);
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.Verwijder("opaque-id.salt")).Status);
        await opslag.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(modus, File.GetUnixFileMode(doel));
        Assert.Equal(origineel, await File.ReadAllBytesAsync(bestand, TestContext.Current.CancellationToken));
        var health = Assert.Single(opslag.Checks(_h.Klok.Nu));
        Assert.Equal("degraded", (string?)health["status"]);
        Assert.Equal("geheim_niet_beschikbaar", (string?)health["detail"]!["reden"]);
    }

    [Fact]
    public void VreemdeEigenaarMetModus0600_WeigertLezenVervangenEnWissen()
    {
        var dir = Environment.GetEnvironmentVariable("JL_VREEMD_GEHEIM") ?? throw new InvalidOperationException("Eigenaarfixture ontbreekt.");
        var paden = new JlPaths(dir, Path.Combine(_h.Map, "cache"));
        var opslag = new SecretStore(paden);
        var bestand = Path.Combine(paden.SecretsDir, "vreemd.salt");
        Assert.Equal((UnixFileMode)384, File.GetUnixFileMode(bestand));
        Assert.Throws<UnauthorizedAccessException>(() => File.SetUnixFileMode(bestand, (UnixFileMode)384));
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.Lees("vreemd.salt")).Status);
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.Schrijf("vreemd.salt", [1])).Status);
        Assert.Equal(503, Assert.Throws<JlException>(() => opslag.Verwijder("vreemd.salt")).Status);
        Assert.Equal("degraded", (string?)Assert.Single(opslag.Checks(_h.Klok.Nu))["status"]);
        Assert.True(File.Exists(bestand));
    }

    [Fact]
    public async Task GelijktijdigeEersteStart_PubliceertEenVolledigBlijvendGeheim()
    {
        var paden = _h.Dienst<JlPaths>();
        for (var ronde = 0; ronde < 16; ronde++)
        {
            var naam = "testzout-" + ronde.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var taken = Enumerable.Range(0, 4).Select(_ => Task.Run(() => new SecretStore(paden).LeesOfMaak(naam, 32))).ToArray();
            var sleutels = await Task.WhenAll(taken);
            var bewaard = await File.ReadAllBytesAsync(Path.Combine(paden.SecretsDir, naam), TestContext.Current.CancellationToken);
            Assert.Equal(32, bewaard.Length);
            Assert.All(sleutels, s => Assert.True(System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(bewaard, s)));
        }

        Assert.Equal(16, Directory.GetFiles(paden.SecretsDir).Length);
    }

    [Fact]
    public async Task TraagPublicerendeEersteStart_WachtOpHetGeheimVanDeWinnaar()
    {
        // Een ander proces houdt de exclusieve tijdelijke naam langer dan een seconde vast (trage fsync onder belasting).
        var paden = _h.Dienst<JlPaths>();
        _ = new SecretStore(paden).LeesOfMaak("aanloop", 32);
        var pad = Path.Combine(paden.SecretsDir, "traagzout");
        var winnaar = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        Task<byte[]> lezer;
        await using (var stroom = new FileStream(pad + ".tmp", TijdelijkeOpties))
        {
            // De winnaar houdt zijn tijdelijke naam open (FileShare.None) tot na het publiceren.
            await stroom.WriteAsync(winnaar, TestContext.Current.CancellationToken);
            lezer = Task.Run(() => new SecretStore(paden).LeesOfMaak("traagzout", 32));
            await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            File.Move(pad + ".tmp", pad);
        }

        Assert.Equal(winnaar, await lezer);
        Assert.Equal(winnaar, await File.ReadAllBytesAsync(pad, TestContext.Current.CancellationToken));
    }

    private static FileStreamOptions TijdelijkeOpties => new()
    {
        Mode = FileMode.CreateNew,
        Access = FileAccess.Write,
        Share = FileShare.None,
        UnixCreateMode = (UnixFileMode)384,
    };

    [Fact]
    public async Task AchtergeblevenTmpNaCrash_WordtOvergenomenZonderWachten()
    {
        // Een eerste start die stierf tussen het aanmaken van de tijdelijke naam en het publiceren (OOM, container stop).
        var paden = _h.Dienst<JlPaths>();
        var opslag = new SecretStore(paden);
        _ = opslag.LeesOfMaak("aanloop", 32);
        var pad = Path.Combine(paden.SecretsDir, "opaque-id.salt");
        await using (var stroom = new FileStream(pad + ".tmp", TijdelijkeOpties))
        {
            await stroom.WriteAsync(new byte[7], TestContext.Current.CancellationToken);
        }

        var klok = System.Diagnostics.Stopwatch.StartNew();
        await opslag.StartAsync(TestContext.Current.CancellationToken);
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(2), $"StartAsync duurde {klok.Elapsed.TotalSeconds:F1} s");
        var bewaard = await File.ReadAllBytesAsync(pad, TestContext.Current.CancellationToken);
        Assert.Equal(32, bewaard.Length);
        Assert.False(File.Exists(pad + ".tmp"));
        Assert.Equal((UnixFileMode)384, File.GetUnixFileMode(pad));
        Assert.Equal(bewaard, opslag.LeesOfMaak("opaque-id.salt", 32));
        Assert.Equal("healthy", (string?)Assert.Single(opslag.Checks(_h.Klok.Nu))["status"]);
    }

    [Fact]
    public async Task AfgebrokenWinnaar_VerliezerMaaktHetGeheimEnHealthCheckWachtNiet()
    {
        var paden = _h.Dienst<JlPaths>();
        var opslag = new SecretStore(paden);
        await opslag.StartAsync(TestContext.Current.CancellationToken);
        var pad = Path.Combine(paden.SecretsDir, "afgebrokenzout");
        Task<byte[]> lezer;
        await using (var stroom = new FileStream(pad + ".tmp", TijdelijkeOpties))
        {
            // Een levende winnaar: de verliezer neemt niets over en wacht.
            lezer = Task.Run(() => opslag.LeesOfMaak("afgebrokenzout", 32));
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            Assert.False(lezer.IsCompleted);
            Assert.True(File.Exists(pad + ".tmp"));
            var klok = System.Diagnostics.Stopwatch.StartNew();
            // De status zelf is hier "degraded": de controle kan de vastgehouden tijdelijke naam niet openen (bestaand gedrag).
            _ = Assert.Single(opslag.Checks(_h.Klok.Nu));
            Assert.True(klok.Elapsed < TimeSpan.FromSeconds(1), $"Checks wachtte {klok.Elapsed.TotalSeconds:F1} s");

            // De winnaar breekt af en ruimt zijn tijdelijke naam op, zoals SchrijfAtomisch bij een fout.
            File.Delete(pad + ".tmp");
        }

        var sleutel = await lezer;
        Assert.Equal(32, sleutel.Length);
        Assert.Equal(sleutel, await File.ReadAllBytesAsync(pad, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(pad + ".tmp"));
    }

    [Fact]
    public async Task BestandDatTijdensDeControleVerdwijnt_IsGeenOpslagfout()
    {
        // Zo ziet een verliezende eerste start de tijdelijke naam van de winnaar, die hem net publiceert (hernoemt).
        var paden = _h.Dienst<JlPaths>();
        _ = new SecretStore(paden).LeesOfMaak("aanloop", 32);
        var pad = Path.Combine(paden.SecretsDir, "wissel.tmp");
        using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
        var wisselaar = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                File.WriteAllBytes(pad, [1]);
                File.Delete(pad);
            }
        }, TestContext.Current.CancellationToken);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                paden.EisVeiligBestand(pad);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await wisselaar;
        }
    }
}
