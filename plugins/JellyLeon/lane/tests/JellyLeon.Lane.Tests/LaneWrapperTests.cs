using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace JellyLeon.Lane.Tests;

/// <summary>
/// B03-063, ADR-0049: de lanewrapper. Golden files per nodeklasse door de echte wrapper (execv naar een printer die zijn
/// argumenten met NUL gescheiden teruggeeft), de socketvraag met echte unix-sockets, en de negatieve gevallen (a) tot en met (e)
/// van S-G4-02 voor zover ze de wrapper raken. De socket hoort bij de test; de wrapper krijgt zijn paden via de runtimeconfig
/// van de JIT-testbouw (AppContext), nooit via de omgeving.
/// </summary>
public sealed class LaneWrapperTests : IDisposable
{
    private const string Node = "/dev/dri/renderD129";
    private const string Geldig = "{\"v\":2,\"node\":\"/dev/dri/renderD129\",\"lane_id\":\"a310\"}\n";

    private static readonly JsonElement[] Golden = LeesGolden();

    private readonly string _map = Directory.CreateTempSubdirectory("jl-lane-test-").FullName;

    public void Dispose() => Directory.Delete(_map, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ------------------------------------------------------------------ golden files

    [Fact]
    public void Golden_DektElkeNodeklasseEnDeNegatieveGevallen()
    {
        var klassen = Golden.Select(g => g.GetProperty("klasse").GetString()).ToHashSet();
        foreach (var k in new[] { "vaapi=", "drm=", "qsv=…@va", "opencl=…@va", "-hwaccel_device", "-filter_hw_device", "leeg apparaat",
                     "probe zonder invoer", "geen nodepad", "geen rendernode", "negatief (d)", "negatief (e)", "byte-gelijk", "negatief antwoord" })
        {
            Assert.Contains(k, klassen);
        }

        // Ondergrens (V-005): minder gevallen dan vastgelegd is een fout, geen schone run.
        Assert.True(Golden.Length >= 21, $"golden: {Golden.Length} gevallen");
        Assert.Equal(Golden.Length, Golden.Select(g => g.GetProperty("naam").GetString()).Distinct().Count());
    }

    [Fact]
    public void Golden_ArgumentlogicaPerGeval()
    {
        foreach (var g in Golden)
        {
            var naam = g.GetProperty("naam").GetString();
            var argv = Bytes(g.GetProperty("argv"));
            var socket = g.GetProperty("socket_verwacht").GetBoolean();
            Assert.True(socket == Argumenten.Herschrijfbaar(argv, out var standaard), naam);
            var antwoord = g.GetProperty("antwoord").ValueKind == JsonValueKind.String ? g.GetProperty("antwoord").GetString()! : null;
            var uit = socket && antwoord is not null && Argumenten.GeldigAntwoord(antwoord)
                ? Argumenten.Herschrijf(argv, Encoding.ASCII.GetBytes(antwoord))
                : argv;
            Assert.True(Gelijk(Bytes(g.GetProperty("verwacht")), uit), naam);
            if (socket)
            {
                Assert.StartsWith("/dev/dri/renderD", standaard, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>Elk golden geval door de echte wrapper: byte-gelijke regel na execv, exit 0, socket alleen als verwacht.</summary>
    [Fact]
    public async Task Golden_DoorDeEchteWrapper()
    {
        foreach (var g in Golden)
        {
            var naam = g.GetProperty("naam").GetString()!;
            var antwoord = g.GetProperty("antwoord");
            using var sim = new Socketsim(Path.Combine(_map, naam + ".sock"),
                "{\"v\":2,\"node\":" + antwoord.GetRawText() + "}\n");
            var argv = Bytes(g.GetProperty("argv"));
            var (exit, uit) = await DraaiAsync(sim.Pad, argv);
            Assert.True(exit == 0, naam + ": exit " + exit);
            Assert.True(Gelijk(Bytes(g.GetProperty("verwacht")), uit), naam);
            Assert.True(g.GetProperty("socket_verwacht").GetBoolean() == (sim.Verbindingen > 0), naam + ": socketvraag");
        }
    }

    /// <summary>Negatief (e): een shellteken wordt niet uitgevoerd; de wrapper start ffmpeg zonder shell (execv).</summary>
    [Fact]
    public async Task Shellteken_WordtNietUitgevoerd()
    {
        var merk = Path.Combine(_map, "uitgevoerd");
        byte[][] argv = A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "x.mkv", "-metadata", $"title=$(touch {merk});`touch {merk}`|touch {merk}&", "/cache/transcodes/abc.m3u8");
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), Geldig);
        var (exit, uit) = await DraaiAsync(sim.Pad, argv);
        Assert.Equal(0, exit);
        Assert.False(File.Exists(merk));
        Assert.Equal("vaapi=va:" + Node, Encoding.ASCII.GetString(uit[1]));
        Assert.True(Gelijk(argv.Skip(2).ToArray(), uit.Skip(2).ToArray()));
    }

    // ------------------------------------------------------------------ socketvraag (in het proces)

    [Fact]
    public void Socketvraag_GeldigAntwoordGeeftDeNode()
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), Geldig);
        Assert.Equal(Node, Vraag(sim.Pad));
        var verzoek = JsonNode.Parse(sim.Verzoeken.Single())!;
        Assert.Equal(2, (int)verzoek["v"]!);
        Assert.Equal("0f1e2d3c", (string?)verzoek["job_key"]);
        Assert.Equal("live", (string?)verzoek["kind"]);
        Assert.Equal("/dev/dri/renderD128", (string?)verzoek["default_node"]);
        Assert.Equal(64, ((string?)verzoek["argv_digest"])!.Length);
    }

    /// <summary>Negatief (b): socket weg.</summary>
    [Fact]
    public void Socketvraag_SocketWeg_GeeftNull()
    {
        Assert.Null(Vraag(Path.Combine(_map, "geen.sock")));
    }

    [Fact]
    public void Socketvraag_SocketZwijgt_GeeftNullNaDeTimeout()
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), null);
        var klok = Stopwatch.StartNew();
        Assert.Null(Vraag(sim.Pad));
        Assert.InRange(klok.ElapsedMilliseconds, Program.TimeoutMs - 5, 1000);
    }

    /// <summary>Negatief (c) en review S-G4-01 (Program.cs:250): een misvormd antwoord geeft null, nooit een uitzondering.</summary>
    [Theory]
    [InlineData("{niet-json\n")]
    [InlineData("{\"v\":2.5,\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":99999999999,\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":\"2\",\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":3,\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":2,\"node\":129}\n")]
    [InlineData("{\"v\":2,\"node\":{\"pad\":\"/dev/dri/renderD129\"}}\n")]
    [InlineData("{\"v\":2,\"node\":[\"/dev/dri/renderD129\"]}\n")]
    [InlineData("{\"v\":2,\"node\":null}\n")]
    [InlineData("{\"v\":2,\"node\":\"/dev/dri/card0\"}\n")]
    [InlineData("{\"v\":2,\"node\":\"/dev/dri/renderD129/../card0\"}\n")]
    [InlineData("{\"v\":2,\"node\":\"/dev/dri/renderD12345\"}\n")]
    [InlineData("{\"v\":2,\"node\":\"/dev/dri/renderD\"}\n")]
    [InlineData("[2,\"/dev/dri/renderD129\"]\n")]
    [InlineData("\n")]
    [InlineData("")]
    public void Socketvraag_MisvormdAntwoord_GeeftNull(string antwoord)
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), antwoord);
        Assert.Null(Vraag(sim.Pad));
        Assert.Equal(1, sim.Verbindingen);
    }

    [Fact]
    public void Socketvraag_TeLangAntwoordZonderRegeleinde_GeeftNull()
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), "{\"v\":2,\"node\":\"/dev/dri/renderD129\",\"x\":\"" + new string('x', 8000) + "\"}\n");
        Assert.Null(Vraag(sim.Pad));
    }

    /// <summary>
    /// SO_PEERCRED: alleen een socket van de eigen gebruiker (die van de server) telt. De kernel geeft de echte uid van de
    /// simulator; met een andere verwachte uid valt het geldige antwoord weg.
    /// </summary>
    [Fact]
    public void Socketvraag_SocketVanEenAndereGebruiker_GeeftNull()
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), Geldig);
        Assert.Equal(Node, Vraag(sim.Pad));
        Assert.Null(Socketvraag.VraagNode(sim.Pad, Job, "/dev/dri/renderD128", Program.TimeoutMs, Exec.EigenUid() + 1));
    }

    /// <summary>Negatief (d): een nodepad op een andere plek (waarde van een andere optie, invoer) wordt niet herschreven.</summary>
    [Fact]
    public void Herschrijf_RaaktAlleenHetNodepadNaDeVlag()
    {
        byte[][] argv = A("-metadata", "comment=/dev/dri/renderD128", "-i", "/dev/dri/renderD128", "-init_hw_device", "vaapi=va@dr",
            "-init_hw_device", "drm=dr:/dev/dri/renderD128", "-hwaccel_device", "/dev/dri/renderD128", "-user_agent", "-hwaccel_device", "uit.m3u8");
        var uit = Argumenten.Herschrijf(argv, Encoding.ASCII.GetBytes(Node));
        Assert.Equal(
            new[] { "-metadata", "comment=/dev/dri/renderD128", "-i", "/dev/dri/renderD128", "-init_hw_device", "vaapi=va@dr",
                "-init_hw_device", "drm=dr:" + Node, "-hwaccel_device", Node, "-user_agent", "-hwaccel_device", "uit.m3u8" },
            uit.Select(Encoding.ASCII.GetString));
    }

    /// <summary>Review S-G4-01 (IsNode): card0 en andere paden onder /dev/dri zijn geen nodepad; zonder rendernode geen socket.</summary>
    [Fact]
    public void Herschrijfbaar_Card0IsGeenNodepad()
    {
        Assert.False(Argumenten.Herschrijfbaar(A("-init_hw_device", "drm=dr:/dev/dri/card0", "-i", "x", "u.m3u8"), out _));
        Assert.False(Argumenten.Herschrijfbaar(A("-hwaccel_device", "/dev/dri/card1", "-i", "x", "u.m3u8"), out _));
        Assert.False(Argumenten.Herschrijfbaar(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128x", "-i", "x", "u.m3u8"), out _));
        Assert.True(Argumenten.Herschrijfbaar(A("-init_hw_device", "drm=dr:/dev/dri/renderD128", "-i", "x", "u.m3u8"), out var node));
        Assert.Equal("/dev/dri/renderD128", node);
    }

    [Theory]
    [InlineData("/cache/transcodes/0f1e2d3c.m3u8", "0f1e2d3c", "live")]
    [InlineData("/cache/transcodes/0f1e2d3c.mkv", "0f1e2d3c", "live")]
    [InlineData("/cache/transcodes/0f1e2d3c.mp4", "0f1e2d3c", "live")]
    [InlineData("/cache/transcodes/zonder", "zonder", "other")]
    [InlineData("pipe:1", "pipe:1", "other")]
    public void Verzoek_JobKeyIsDeStamVanHetUitvoerpad(string uitvoer, string jobKey, string kind)
    {
        var verzoek = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "x", uitvoer), "/dev/dri/renderD128"))!;
        Assert.Equal(jobKey, (string?)verzoek["job_key"]);
        Assert.Equal(kind, (string?)verzoek["kind"]);
    }

    [Theory]
    [InlineData("/cache/trickplay/320/img_%08d.jpg", 42, "320/img_%08d#42")]
    [InlineData("/cache/keyframes/abc.png", 42, "keyframes/abc#42")]
    [InlineData("/tmp/een//%08d.jpg", 99, "een/%08d#99")]
    [InlineData("%08d.jpg", 7, "%08d#7")]
    [InlineData("/%08d.jpg", 7, "%08d#7")]
    public void Verzoek_BatchJobKeyNeemtOuderEnPidMee(string uitvoer, int pid, string verwacht)
    {
        var verzoek = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "x", uitvoer), "/dev/dri/renderD128", pid))!;
        Assert.Equal(verwacht, (string?)verzoek["job_key"]);
        Assert.Equal("batch", (string?)verzoek["kind"]);
    }

    [Fact]
    public void Verzoek_TweeBatchProcessenOpZelfdePadKrijgenEigenJobKeyEnLengteGrens()
    {
        var v1 = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "a.mkv", "/cache/trickplay/320/%08d.jpg"), "/dev/dri/renderD128", 101))!;
        var v2 = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "b.mkv", "/cache/trickplay/320/%08d.jpg"), "/dev/dri/renderD128", 102))!;
        Assert.NotEqual((string?)v1["job_key"], (string?)v2["job_key"]);

        var langPad = "/tmp/" + new string('a', 300) + "/%08d.jpg";
        var vLang = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "c.mkv", langPad), "/dev/dri/renderD128", 555))!;
        var sleutel = (string?)vLang["job_key"];
        Assert.NotNull(sleutel);
        Assert.Equal(256, sleutel!.Length);
        Assert.EndsWith("/%08d#555", sleutel, StringComparison.Ordinal);
    }

    [Fact]
    public void Verzoek_TrickplayUitVerschillendeMappenKrijgtGeenGedeeldeJobKey()
    {
        var v1 = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "a.mkv", "/tmp/guid-1111/%08d.jpg"), "/dev/dri/renderD128"))!;
        var v2 = JsonNode.Parse(Socketvraag.Verzoek(A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "b.mkv", "/tmp/guid-2222/%08d.jpg"), "/dev/dri/renderD128"))!;
        Assert.Equal("batch", (string?)v1["kind"]);
        Assert.Equal("batch", (string?)v2["kind"]);
        Assert.NotEqual((string?)v1["job_key"], (string?)v2["job_key"]);
        Assert.Contains("guid-1111", (string?)v1["job_key"], StringComparison.Ordinal);
        Assert.Contains("guid-2222", (string?)v2["job_key"], StringComparison.Ordinal);
    }

    /// <summary>S-G4-03: de needs (BOUWPLAN F5.5.3) uit echte serverregels; AV1 alleen bij een av1-hardware-encoder.</summary>
    [Theory]
    [InlineData("-codec:v:0", "h264_vaapi", "-vf", "hwupload=extra_hw_frames=64,scale_vaapi=w=1280:h=720", false, false, "none", 720, "enc_h264_1080")]
    [InlineData("-codec:v:0", "hevc_qsv", "-vf", "setparams=color_primaries=bt2020,vpp_qsv=tonemap=1:format=nv12:async_depth=2", false, true, "vpp", 0, "tm_vpp_2160")]
    [InlineData("-codec:v:0", "h264_qsv", "-vf", "scale_vaapi=w=3840:h=2160,tonemap_vaapi=format=nv12:p=bt709:t=bt709:m=bt709:extra_hw_frames=32", false, false, "vpp", 2160, "tm_vpp_2160")]
    [InlineData("-codec:v:0", "h264_vaapi", "-vf", "hwmap=derive_device=opencl,tonemap_opencl=format=nv12:tonemap=bt2390:h=1080", false, false, "opencl", 1080, "tm_ocl_1080")]
    [InlineData("-codec:v:0", "av1_qsv", "-vf", "vpp_qsv=w=1920:h=1080:format=nv12", true, false, "none", 1080, "enc_av1_1080")]
    [InlineData("-codec:v:0", "libx264", "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", false, false, "none", 0, "decode_2160")]
    [InlineData("-c:v", "av1_vaapi", "-metadata", "title=h=1080 tonemap_opencl", true, false, "none", 0, "enc_av1_2160")]
    public void Behoefte_UitDeServerregel(string encVlag, string encoder, string fVlag, string filter, bool av1, bool hevc, string tonemap, int hoogte, string klasse)
    {
        var argv = A("-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "x", encVlag, encoder, fVlag, filter, "/cache/transcodes/a.m3u8");
        Assert.Equal((av1, hevc, tonemap, hoogte, klasse), Argumenten.Behoefte(argv));
        var needs = JsonNode.Parse(Socketvraag.Verzoek(argv, "/dev/dri/renderD128"))!["needs"]!;
        Assert.Equal(klasse, (string?)needs["work_class"]);
        Assert.Equal(av1, (bool)needs["av1_encode"]!);
        Assert.Equal(tonemap, (string?)needs["tonemap"]);
    }

    // ------------------------------------------------------------------ de echte wrapper (execv)

    /// <summary>Negatief (b) via de wrapper: zonder socket de ongewijzigde regel en exit 0.</summary>
    [Fact]
    public async Task Wrapper_SocketWeg_OngewijzigdeRegel()
    {
        var (exit, uit) = await DraaiAsync(Path.Combine(_map, "geen.sock"), Job);
        Assert.Equal(0, exit);
        Assert.True(Gelijk(Job, uit));
    }

    /// <summary>Negatief (c) via de wrapper: v = 2.5 gaf in de spike exit 134 (FormatException); nu de ongewijzigde regel.</summary>
    [Theory]
    [InlineData("{\"v\":2.5,\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":99999999999,\"node\":\"/dev/dri/renderD129\"}\n")]
    [InlineData("{\"v\":2,\"node\":129}\n")]
    public async Task Wrapper_MisvormdAntwoord_OngewijzigdeRegel(string antwoord)
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), antwoord);
        var (exit, uit) = await DraaiAsync(sim.Pad, Job);
        Assert.Equal(0, exit);
        Assert.True(Gelijk(Job, uit));
        Assert.Equal(1, sim.Verbindingen);
    }

    [Fact]
    public async Task Wrapper_GeldigAntwoord_HerschrijftAlleenHetNodepad()
    {
        using var sim = new Socketsim(Path.Combine(_map, "s.sock"), Geldig);
        var (exit, uit) = await DraaiAsync(sim.Pad, Job);
        Assert.Equal(0, exit);
        Assert.Equal("vaapi=va:" + Node + ",driver=iHD", Encoding.ASCII.GetString(uit[1]));
        Assert.True(Gelijk(Job.Skip(2).ToArray(), uit.Skip(2).ToArray()));
    }

    // ------------------------------------------------------------------ hulp

    private static readonly byte[][] Job = A("-init_hw_device", "vaapi=va:/dev/dri/renderD128,driver=iHD", "-i", "file:/media/a.mkv", "-y", "/cache/transcodes/0f1e2d3c.m3u8");

    private static string? Vraag(string pad) => Socketvraag.VraagNode(pad, Job, "/dev/dri/renderD128", Program.TimeoutMs, Exec.EigenUid());

    private static byte[][] A(params string[] argv) => argv.Select(Encoding.UTF8.GetBytes).ToArray();

    private static bool Gelijk(byte[][] a, byte[][] b) => a.Length == b.Length && a.Zip(b).All(p => p.First.AsSpan().SequenceEqual(p.Second));

    private static JsonElement[] LeesGolden()
    {
        // Een losse surrogaat kan System.Text.Json niet als tekst teruggeven: \udcXX wordt hier U+F7XX (privégebied).
        var tekst = Regex.Replace(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lane_golden.json")), @"\\u[dD][cC]([89a-fA-F][0-9a-fA-F])", @"\uf7$1");
        using var doc = JsonDocument.Parse(tekst);
        Assert.Equal("jelly-leon/lane-golden/1", doc.RootElement.GetProperty("schema").GetString());
        return doc.RootElement.GetProperty("gevallen").EnumerateArray().Select(e => e.Clone()).ToArray();
    }

    /// <summary>Ongeldige UTF-8 staat in de golden file als surrogaat \udcXX (Python surrogateescape): één ruwe byte.</summary>
    private static byte[][] Bytes(JsonElement lijst) => lijst.EnumerateArray().Select(e =>
    {
        var uit = new List<byte>();
        var tekst = e.GetString()!;
        for (var i = 0; i < tekst.Length; i++)
        {
            if (tekst[i] is >= '\uf780' and <= '\uf7ff')
            {
                uit.Add((byte)(tekst[i] - 0xf700));
            }
            else
            {
                var lengte = char.IsHighSurrogate(tekst[i]) ? 2 : 1;
                uit.AddRange(Encoding.UTF8.GetBytes(tekst.Substring(i, lengte)));
                i += lengte - 1;
            }
        }

        return uit.ToArray();
    }).ToArray();

    /// <summary>
    /// Start de echte wrapper (apphost van de JIT-testbouw) in een eigen kopie met een runtimeconfig die ffmpeg naar een printer
    /// en de socket naar <paramref name="socket"/> zet. De printer geeft zijn argumenten met NUL gescheiden terug.
    /// </summary>
    private async Task<(int Exit, byte[][] Argv)> DraaiAsync(string socket, byte[][] argv)
    {
        var bron = AppContext.BaseDirectory;
        var map = Directory.CreateDirectory(Path.Combine(_map, Guid.NewGuid().ToString("N"))).FullName;
        foreach (var naam in new[] { "jl-ffmpeg-lane", "jl-ffmpeg-lane.dll", "jl-ffmpeg-lane.deps.json" })
        {
            File.Copy(Path.Combine(bron, naam), Path.Combine(map, naam));
        }

        var printer = Path.Combine(map, "printer");
        await File.WriteAllTextAsync(printer, "#!/bin/sh\nprintf '%s\\0' \"$@\"\n", Ct);
        File.SetUnixFileMode(printer, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(bron, "jl-ffmpeg-lane.runtimeconfig.json"), Ct))!;
        config["runtimeOptions"]!["configProperties"] = new JsonObject { ["JellyLeon.Lane.Ffmpeg"] = printer, ["JellyLeon.Lane.Socket"] = socket };
        await File.WriteAllTextAsync(Path.Combine(map, "jl-ffmpeg-lane.runtimeconfig.json"), config.ToJsonString(), Ct);

        // ProcessStartInfo kent alleen tekst; xargs -0 geeft de ruwe bytes (ook ongeldige UTF-8) ongewijzigd door aan execve.
        var lijstBestand = Path.Combine(map, "argv");
        await File.WriteAllBytesAsync(lijstBestand, argv.SelectMany(a => a.Append((byte)0)).ToArray(), Ct);
        var start = new ProcessStartInfo("xargs") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in new[] { "-0", "-a", lijstBestand, Path.Combine(map, "jl-ffmpeg-lane") })
        {
            start.ArgumentList.Add(a);
        }

        using var proces = Process.Start(start)!;
        using var uit = new MemoryStream();
        await proces.StandardOutput.BaseStream.CopyToAsync(uit, Ct);
        await proces.WaitForExitAsync(Ct);
        var bytes = uit.ToArray();
        var lijst = new List<byte[]>();
        var begin = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == 0)
            {
                lijst.Add(bytes[begin..i]);
                begin = i + 1;
            }
        }

        return (proces.ExitCode, lijst.ToArray());
    }

    /// <summary>Een unix-socket die elk verzoek met <c>antwoord</c> beantwoordt (null = zwijgen tot de wrapper ophangt).</summary>
    private sealed class Socketsim : IDisposable
    {
        private readonly Socket _luister = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        private readonly Thread _draad;
        private int _verbindingen;

        public Socketsim(string pad, string? antwoord)
        {
            Pad = pad;
            _luister.Bind(new UnixDomainSocketEndPoint(pad));
            _luister.Listen(8);
            _draad = new Thread(() => Lus(antwoord)) { IsBackground = true };
            _draad.Start();
        }

        public string Pad { get; }

        public int Verbindingen => Volatile.Read(ref _verbindingen);

        public ConcurrentQueue<string> Verzoeken { get; } = new();

        public void Dispose()
        {
            _luister.Dispose();
            _draad.Join(2000);
        }

        private void Lus(string? antwoord)
        {
            while (true)
            {
                Socket verbinding;
                try
                {
                    verbinding = _luister.Accept();
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException)
                {
                    return;
                }

                using (verbinding)
                {
                    Interlocked.Increment(ref _verbindingen);
                    var buffer = new byte[65536];
                    var n = 0;
                    try
                    {
                        verbinding.ReceiveTimeout = 2000;
                        while (Array.IndexOf(buffer, (byte)'\n', 0, n) < 0)
                        {
                            var stuk = verbinding.Receive(buffer, n, buffer.Length - n, SocketFlags.None);
                            if (stuk == 0)
                            {
                                break;
                            }

                            n += stuk;
                        }

                        Verzoeken.Enqueue(Encoding.UTF8.GetString(buffer, 0, n).TrimEnd('\n'));
                        if (antwoord is null)
                        {
                            _ = verbinding.Receive(buffer);
                        }
                        else
                        {
                            verbinding.Send(Encoding.UTF8.GetBytes(antwoord));
                        }
                    }
                    catch (SocketException)
                    {
                    }
                }
            }
        }
    }
}
