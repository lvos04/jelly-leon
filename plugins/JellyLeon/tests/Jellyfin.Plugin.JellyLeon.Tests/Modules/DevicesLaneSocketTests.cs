using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// B03-063, ADR-0049 (S-G4-02): de socketdienst van de lanewrapper in de module Devices. Echte unix-sockets in een eigen map
/// van 0700 (dezelfde controle als /run/jelly-leon); SO_PEERCRED geeft de echte uid van de testclient.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class DevicesLaneSocketTests : IDisposable
{
    /// <summary>Precies de regel die de wrapper stuurt (jl-ffmpeg-lane, Socketvraag.Verzoek).</summary>
    private const string WrapperVerzoek = "{\"v\":2,\"job_key\":\"0f1e2d3c\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\",\"argv_digest\":\"ab\"}\n";

    private readonly string _map = Directory.CreateTempSubdirectory("jl-lane-").FullName;
    private readonly ConcurrentQueue<LaneVerzoek> _gevraagd = new();

    public void Dispose() => Directory.Delete(_map, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Pad => Path.Combine(_map, "lane.sock");

    [Fact]
    public async Task EigenGebruiker_KrijgtDeKeuzeVanDePlanner()
    {
        using var dienst = await StartAsync(EigenUid());
        Assert.True(dienst.Luistert);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Pad));

        var antwoord = JsonNode.Parse(await VraagAsync(WrapperVerzoek))!;
        Assert.Equal(2, (int)antwoord["v"]!);
        Assert.Equal("/dev/dri/renderD129", (string?)antwoord["node"]);
        Assert.Equal(new LaneVerzoek("0f1e2d3c", "live", "/dev/dri/renderD128"), Assert.Single(_gevraagd));
    }

    /// <summary>Negatief (a): een proces met een andere uid krijgt geen antwoord (de dienst verwacht hier een andere uid dan de kernel meldt).</summary>
    [Fact]
    public async Task AndereUid_KrijgtGeenAntwoord()
    {
        using var dienst = await StartAsync((uint.Parse(EigenUid(), System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(dienst.Luistert);
        Assert.Equal(string.Empty, await VraagAsync(WrapperVerzoek));
        Assert.Empty(_gevraagd);
    }

    /// <summary>Negatief (c) aan de kant van de dienst: een misvormd verzoek krijgt geen antwoord en bereikt de planner niet.</summary>
    [Theory]
    [InlineData("{niet-json\n")]
    [InlineData("{\"v\":2.5,\"job_key\":\"a\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":99999999999,\"job_key\":\"a\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":\"2\",\"job_key\":\"a\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":2,\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":2,\"job_key\":\"\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":2,\"job_key\":7,\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":2,\"job_key\":\"a\",\"kind\":\"alles\",\"default_node\":\"/dev/dri/renderD128\"}\n")]
    [InlineData("{\"v\":2,\"job_key\":\"a\",\"kind\":\"live\",\"default_node\":\"/dev/dri/card0\"}\n")]
    [InlineData("{\"v\":2,\"job_key\":\"a\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\\n\"}\n")]
    [InlineData("[2]\n")]
    [InlineData("\n")]
    public async Task MisvormdVerzoek_KrijgtGeenAntwoord(string verzoek)
    {
        using var dienst = await StartAsync(EigenUid());
        Assert.Equal(string.Empty, await VraagAsync(verzoek));
        Assert.Empty(_gevraagd);
    }

    [Fact]
    public async Task TeLangVerzoekZonderRegeleinde_KrijgtGeenAntwoord()
    {
        using var dienst = await StartAsync(EigenUid());
        Assert.Equal(string.Empty, await VraagAsync(new string('x', LaneSocket.MaxRegel + 10)));
        Assert.Empty(_gevraagd);
    }

    [Fact]
    public async Task VerzoekZonderRegeleinde_SluitNaDeLeestijd()
    {
        using var dienst = await StartAsync(EigenUid());
        var klok = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(string.Empty, await VraagAsync("{\"v\":2", sluitSchrijven: false));
        Assert.InRange(klok.ElapsedMilliseconds, 900, 4000);
    }

    /// <summary>Alleen een rendernode gaat terug; elk ander antwoord van de planner wordt null (upstreamgedrag).</summary>
    [Theory]
    [InlineData("/dev/dri/card0")]
    [InlineData("/etc/passwd")]
    [InlineData("/dev/dri/renderD129 ")]
    [InlineData(null)]
    public async Task OngeldigeKeuze_WordtNull(string? keuze)
    {
        using var dienst = await StartAsync(EigenUid(), _ => keuze);
        var antwoord = JsonNode.Parse(await VraagAsync(WrapperVerzoek))!.AsObject();
        Assert.True(antwoord.ContainsKey("node"));
        Assert.Null(antwoord["node"]);
    }

    [Theory]
    [InlineData("run_map_rechten")]
    [InlineData("run_map_ontbreekt")]
    public async Task OnveiligeMap_StartNiet(string reden)
    {
        using var dienst = new LaneSocket(NullLogger<LaneSocket>.Instance, Pad, () => reden, EigenUid, Kies);
        await dienst.StartAsync(Ct);
        Assert.False(dienst.Luistert);
        Assert.False(File.Exists(Pad));
    }

    /// <summary>De echte mapcontrole: een map die voor de groep toegankelijk is (niet precies 0700) houdt de dienst tegen.</summary>
    [Fact]
    public async Task EchteMapcontrole_WeigertEenMapDieNietPrecies0700Is()
    {
        File.SetUnixFileMode(_map, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        using var dienst = await StartAsync(EigenUid());
        Assert.False(dienst.Luistert);
    }

    [Fact]
    public async Task OudeSocketVanEenVorigeStart_WordtVervangen()
    {
        await File.WriteAllTextAsync(Pad, "oud", Ct);
        using var dienst = await StartAsync(EigenUid());
        Assert.True(dienst.Luistert);
        Assert.Equal("/dev/dri/renderD129", (string?)JsonNode.Parse(await VraagAsync(WrapperVerzoek))!["node"]);

        await dienst.StopAsync(Ct);
        Assert.False(File.Exists(Pad));
    }

    [Fact]
    public async Task KoppelingOpHetSocketpad_StartNietEnVolgtHaarNiet()
    {
        var doel = Path.Combine(_map, "doel");
        await File.WriteAllTextAsync(doel, "blijft", Ct);
        File.CreateSymbolicLink(Pad, doel);
        using var dienst = await StartAsync(EigenUid());
        Assert.False(dienst.Luistert);
        Assert.Equal("blijft", await File.ReadAllTextAsync(doel, Ct));
    }

    [Fact]
    public async Task VeelVerbindingenTegelijk_KrijgenElkEenAntwoord()
    {
        using var dienst = await StartAsync(EigenUid());
        var antwoorden = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => VraagAsync(WrapperVerzoek)));
        Assert.All(antwoorden, a => Assert.Equal("/dev/dri/renderD129", (string?)JsonNode.Parse(a)!["node"]));
    }

    [Fact]
    public void Ontleed_AccepteertOnbekendeVeldenEnElkeSoort()
    {
        Assert.Equal(new LaneVerzoek("k", "batch", "/dev/dri/renderD9999"),
            LaneSocket.Ontleed("{\"v\":2,\"job_key\":\"k\",\"kind\":\"batch\",\"default_node\":\"/dev/dri/renderD9999\",\"needs\":{\"av1_encode\":true}}"u8));
        Assert.Null(LaneSocket.Ontleed("{\"v\":2,\"job_key\":\"k\",\"kind\":\"batch\",\"default_node\":\"/dev/dri/renderD10000\"}"u8));
        Assert.Null(LaneSocket.Ontleed(Encoding.UTF8.GetBytes("{\"v\":2,\"job_key\":\"" + new string('k', 257) + "\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD1\"}")));
    }

    /// <summary>S-G4-03 negatief (c): een planner die faalt geeft null (upstream), de dienst blijft antwoorden.</summary>
    [Fact]
    public async Task FalendePlanner_GeeftUpstreamEnDeDienstBlijftLuisteren()
    {
        using var dienst = await StartAsync(EigenUid(), _ => throw new InvalidOperationException("proef"));
        for (var i = 0; i < 2; i++)
        {
            var antwoord = JsonNode.Parse(await VraagAsync(WrapperVerzoek))!.AsObject();
            Assert.True(antwoord.ContainsKey("node"));
            Assert.Null(antwoord["node"]);
        }

        Assert.True(dienst.Luistert);
    }

    /// <summary>S-G4-03: needs alleen als geheel; een onvolledig of ongeldig needs-object valt terug op een verzoek zonder needs.</summary>
    [Fact]
    public void Ontleed_NeedsAlleenAlsGeheel()
    {
        Assert.Equal(new LaneVerzoek("k", "live", "/dev/dri/renderD128", "enc_av1_1080", true, "none"),
            LaneSocket.Ontleed("{\"v\":2,\"job_key\":\"k\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\",\"needs\":{\"av1_encode\":true,\"hevc_encode\":false,\"tonemap\":\"none\",\"height\":1080,\"work_class\":\"enc_av1_1080\"}}"u8));
        Assert.Equal(new LaneVerzoek("k", "live", "/dev/dri/renderD128"),
            LaneSocket.Ontleed("{\"v\":2,\"job_key\":\"k\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\",\"needs\":{\"av1_encode\":true,\"tonemap\":\"none\",\"work_class\":\"enc_av1_9999\"}}"u8));
        Assert.Equal(new LaneVerzoek("k", "live", "/dev/dri/renderD128"),
            LaneSocket.Ontleed("{\"v\":2,\"job_key\":\"k\",\"kind\":\"live\",\"default_node\":\"/dev/dri/renderD128\",\"needs\":{\"av1_encode\":\"ja\",\"tonemap\":7,\"work_class\":\"enc_av1_1080\"}}"u8));
    }

    [Fact]
    public async Task Trickplay_ViaSocketEnPlannerVerdeeltOverNodesEnTeltApart()
    {
        var cap = BudgetBeslisser.Werkklassen.ToDictionary(k => k, _ => (1, "measured"), StringComparer.Ordinal);
        IReadOnlyList<Lanekandidaat> nodes =
        [
            new("0000:00:02.0", "/dev/dri/renderD128", "uhd770_class", true, false, false, cap),
            new("0000:03:00.0", "/dev/dri/renderD129", "a310_class", true, true, true, cap),
        ];
        using var h = new Harnas();
        var mg = new MgBeeld(MgStatus.Ok, "gemeten", null, true, [new MgLane("gpu", 0, 2, false)], false, true, "jellyfin");
        using var planner = new LanePlanner(() => nodes, () => mg, () => true, () => [], _ => null, () => null, h.Klok, NullLogger.Instance);
        using var dienst = new LaneSocket(NullLogger<LaneSocket>.Instance, Pad, () => JlPaths.RunMapFout(_map), EigenUid, planner.Kies);
        await dienst.StartAsync(Ct);

        static string BatchVerzoek(string jobKey) =>
            "{\"v\":2,\"job_key\":\"" + jobKey + "\",\"kind\":\"batch\",\"default_node\":\"/dev/dri/renderD128\",\"needs\":{\"av1_encode\":false,\"hevc_encode\":false,\"tonemap\":\"none\",\"height\":720,\"work_class\":\"enc_h264_1080\"}}\n";

        var n1 = (string?)JsonNode.Parse(await VraagAsync(BatchVerzoek("g1/%08d#101")))!["node"];
        var n2 = (string?)JsonNode.Parse(await VraagAsync(BatchVerzoek("g2/%08d#102")))!["node"];
        var n3 = (string?)JsonNode.Parse(await VraagAsync(BatchVerzoek("g3/%08d#103")))!["node"];

        Assert.NotNull(n1);
        Assert.NotNull(n2);
        Assert.NotEqual(n1, n2);
        Assert.Null(n3); // Alles vol: BG-28 a geeft null zonder weigering.
        Assert.Equal(2, planner.Lopend().Sum(l => l.Aantal));
    }

    private string? Kies(LaneVerzoek verzoek)
    {
        _gevraagd.Enqueue(verzoek);
        return "/dev/dri/renderD129";
    }

    private async Task<LaneSocket> StartAsync(string uid, Func<LaneVerzoek, string?>? keuze = null)
    {
        var dienst = new LaneSocket(NullLogger<LaneSocket>.Instance, Pad, () => JlPaths.RunMapFout(_map), () => uid, keuze ?? Kies);
        await dienst.StartAsync(Ct);
        return dienst;
    }

    /// <summary>Verbindt, stuurt <paramref name="verzoek"/> en leest tot de dienst sluit (hooguit 5 s).</summary>
    private async Task<string> VraagAsync(string verzoek, bool sluitSchrijven = true)
    {
        using var tijd = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        tijd.CancelAfter(TimeSpan.FromSeconds(5));
        using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await s.ConnectAsync(new UnixDomainSocketEndPoint(Pad), tijd.Token);
        try
        {
            await s.SendAsync(Encoding.UTF8.GetBytes(verzoek), SocketFlags.None, tijd.Token);
            if (sluitSchrijven)
            {
                s.Shutdown(SocketShutdown.Send);
            }
        }
        catch (SocketException)
        {
            // De dienst sloot al (te lang verzoek): er komt geen antwoord.
        }

        var uit = new MemoryStream();
        var buffer = new byte[1024];
        try
        {
            int n;
            while ((n = await s.ReceiveAsync(buffer, SocketFlags.None, tijd.Token)) > 0)
            {
                await uit.WriteAsync(buffer.AsMemory(0, n), tijd.Token);
            }
        }
        catch (SocketException)
        {
            // Verbinding verbroken zonder antwoord.
        }

        return Encoding.UTF8.GetString(uit.ToArray());
    }

    private static string EigenUid() =>
        File.ReadAllLines("/proc/self/status").First(l => l.StartsWith("Uid:", StringComparison.Ordinal)).Split('\t', StringSplitOptions.RemoveEmptyEntries)[1];
}
