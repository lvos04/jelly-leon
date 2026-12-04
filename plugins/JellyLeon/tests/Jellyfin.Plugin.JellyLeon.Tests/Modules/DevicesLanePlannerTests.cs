using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-03 (B03-063, B03-004 aanvulling F5 delen 1, 3 en 4; JLT-44): de laneplanner. Simulatie van de topologieën
/// two_gpu (met een echte en een afwezige of defecte node), a310_only, uhd770_only en none met synthetische nodes en een
/// nagebootste /proc. Negatief: (a) node weg, (b) alles vol = upstream zonder weigering, (c) planner weg (in
/// DevicesLaneSocketTests), (d) AV1 nooit op een node zonder AV1-encode.
/// </summary>
public sealed class DevicesLanePlannerTests : IDisposable
{
    private const string A310 = "/dev/dri/renderD129";
    private const string Uhd = "/dev/dri/renderD128";

    private readonly Harnas _h = new();
    private readonly string _proc = Directory.CreateTempSubdirectory("jl-proc-").FullName;
    private readonly List<string> _lopend = [];
    private IReadOnlyList<Lanekandidaat> _nodes = [];
    private MgBeeld _mg = Mg(0);
    private bool _aan = true;
    private int? _dv;

    public DevicesLanePlannerTests()
    {
        Planner = new LanePlanner(() => _nodes, () => _mg, () => _aan, () => _lopend, _ => _dv, () => _h.Dienst<Outbox>(), _h.Klok,
            NullLogger.Instance)
        {
            ProcMap = _proc,
        };
    }

    private LanePlanner Planner { get; }

    public void Dispose()
    {
        Planner.Dispose();
        _h.Dispose();
        Directory.Delete(_proc, true);
    }

    private static MgBeeld Mg(int? gpu) =>
        new(MgStatus.Ok, "gemeten", null, true, [new MgLane("gpu", gpu, 2, false), new MgLane("cpu", 0, 2, false)], false, true, "jellyfin");

    private static Dictionary<string, (int, string)> Cap(int max) =>
        BudgetBeslisser.Werkklassen.ToDictionary(k => k, _ => (max, "measured"), StringComparer.Ordinal);

    private static Lanekandidaat A310Node(int max = 4, bool gezond = true) => new("0000:03:00.0", A310, "a310_class", gezond, true, true, Cap(max));

    private static Lanekandidaat UhdNode(int max = 4, bool gezond = true)
    {
        var cap = Cap(max);
        cap["enc_av1_1080"] = (0, "measured");
        cap["enc_av1_2160"] = (0, "measured");
        return new("0000:00:02.0", Uhd, "uhd770_class", gezond, false, false, cap);
    }

    private static LaneVerzoek V(string sleutel, string klasse = "enc_h264_1080", bool av1 = false, string kind = "live", string tonemap = "none") =>
        new(sleutel, kind, Uhd, klasse, av1, tonemap);

    private List<JsonNode> Events(string type) =>
        [.. _h.Dienst<Outbox>().Lees(0, 100).Events.Where(e => (string?)e["event_type"] == type)];

    [Fact]
    public void TwoGpu_LiveKiestDeMinstBezetteNodeEnVerdeelt()
    {
        _nodes = [A310Node(), UhdNode()];
        _mg = Mg(1); // MediaGuard encodeert op de A310: plafond daar de helft (BG-27 a).
        Assert.Equal(Uhd, Planner.Kies(V("s1"))); // A310: (1/4) / 0,5 = 0,5 tegen UHD 1/4.
        Assert.Equal(Uhd, Planner.Kies(V("s2"))); // 0,5 tegen 0,5: gelijk, dan op node-ID.
        Assert.Equal(A310, Planner.Kies(V("s3"))); // 0,5 tegen 0,75.
    }

    [Fact]
    public void Spoelen_HoudtDeNode()
    {
        _nodes = [A310Node(), UhdNode()];
        var eerste = Planner.Kies(V("job"));
        for (var i = 0; i < 3; i++)
        {
            Planner.Kies(V("ander" + i));
        }

        Assert.Equal(eerste, Planner.Kies(V("job")));
        Assert.Equal(eerste, Planner.Kies(V("job")));
    }

    /// <summary>Negatief (d): AV1-uitvoer nooit op een node zonder AV1-encode, ook niet als die leeg is en de A310 vol.</summary>
    [Fact]
    public void Av1_NooitOpEenNodeZonderAv1Encode()
    {
        _nodes = [A310Node(max: 1), UhdNode()];
        Assert.Equal(A310, Planner.Kies(V("a", "enc_av1_1080", av1: true)));
        Assert.Null(Planner.Kies(V("b", "enc_av1_1080", av1: true)));
        Assert.Single(Events("media.gpu_lane.saturated"));
        // Ook een AV1-werkklasse zonder de vlag gaat niet naar de UHD 770.
        Assert.False(LanePlanner.Geschikt(UhdNode(), "enc_av1_1080", false, false, false));
    }

    [Fact]
    public void Uhd770Only_Av1GeeftUpstreamZonderEvent()
    {
        _nodes = [UhdNode()];
        Assert.Null(Planner.Kies(V("a", "enc_av1_1080", av1: true)));
        Assert.Empty(Events("media.gpu_lane.saturated"));
        Assert.Equal(Uhd, Planner.Kies(V("b")));
    }

    /// <summary>Negatief (b): alles vol = upstreamgedrag (null), één saturated-event per werkklasse en 0 geweigerde starts.</summary>
    [Fact]
    public void AllesVol_UpstreamEnEenEventPerWerkklasse()
    {
        _nodes = [A310Node(max: 1), UhdNode(max: 1)];
        _mg = Mg(0);
        Assert.NotNull(Planner.Kies(V("s1")));
        Assert.NotNull(Planner.Kies(V("s2")));
        for (var i = 0; i < 5; i++)
        {
            // null is geen weigering: de wrapper geeft de regel van de server ongewijzigd door.
            Assert.Null(Planner.Kies(V("vol" + i)));
        }

        var e = Assert.Single(Events("media.gpu_lane.saturated"));
        Assert.Equal("enc_h264_1080", (string?)e["payload"]!["work_class"]);
        Assert.Equal("upstream", (string?)e["payload"]!["action"]);
        Assert.Equal("two_gpu", (string?)e["payload"]!["topology"]);
    }

    /// <summary>Negatief (a): node weg (niet meer zichtbaar) -> de volgende sessie, ook dezelfde job_key, start direct elders.</summary>
    [Fact]
    public void NodeWeg_VolgendeSessieDirectOpEenAndereNode()
    {
        _nodes = [A310Node(), UhdNode()];
        _mg = Mg(0);
        var sleutel = "job";
        var eerste = Planner.Kies(V(sleutel));
        _nodes = [.. _nodes.Where(n => n.RenderNode != eerste)];
        var klok = System.Diagnostics.Stopwatch.StartNew();
        var tweede = Planner.Kies(V(sleutel));
        Assert.NotNull(tweede);
        Assert.NotEqual(eerste, tweede);
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(15));
        // Geen herstartlus: daarna blijft de job op de nieuwe node.
        Assert.Equal(tweede, Planner.Kies(V(sleutel)));
    }

    [Fact]
    public void TwoGpu_DefecteNodeKrijgtGeenNieuweSessies()
    {
        _nodes = [A310Node(gezond: false), UhdNode()];
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(Uhd, Planner.Kies(V("s" + i)));
        }

        Assert.Null(Planner.Kies(V("s5")));
    }

    [Fact]
    public void A310Only_MetMediaGuardHooguitDeHelftEnGeenBatch()
    {
        _nodes = [A310Node(max: 4)];
        _mg = Mg(1);
        Assert.Equal(A310, Planner.Kies(V("s1")));
        Assert.Equal(A310, Planner.Kies(V("s2")));
        Assert.Null(Planner.Kies(V("s3")));
        Assert.Null(Planner.Kies(V("trickplay", kind: "batch")));
        _mg = Mg(0);
        Assert.Equal(A310, Planner.Kies(V("trickplay2", kind: "batch")));
    }

    [Fact]
    public void Batch_NooitNaarDeNodeWaaropMediaGuardEncodeert()
    {
        _nodes = [A310Node(), UhdNode()];
        _mg = new MgBeeld(MgStatus.Onbekend, "onbekend", null, null, [], null, null, null); // onbekend = encodeert
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(Uhd, Planner.Kies(V("b" + i, kind: "batch")));
        }

        Assert.Null(Planner.Kies(V("b5", kind: "batch")));
    }

    [Fact]
    public void None_ZonderNodesAltijdUpstream()
    {
        _nodes = [];
        Assert.Null(Planner.Kies(V("s1")));
        Assert.Empty(Events("media.gpu_lane.saturated"));
    }

    [Fact]
    public void ZonderNeedsOfMetDevicesUit_Upstream()
    {
        _nodes = [A310Node(), UhdNode()];
        Assert.Null(Planner.Kies(new LaneVerzoek("s1", "live", Uhd)));
        _aan = false;
        Assert.Null(Planner.Kies(V("s2")));
    }

    [Fact]
    public void VppTonemappingNooitVoorDvProfiel5()
    {
        _nodes = [A310Node(), UhdNode()];
        _dv = 5;
        Assert.Null(Planner.Kies(V("dv5", "tm_vpp_2160", tonemap: "vpp")));
        Assert.NotNull(Planner.Kies(V("dv5-ocl", "tm_ocl_2160", tonemap: "opencl")));
        _dv = 8;
        Assert.NotNull(Planner.Kies(V("dv8", "tm_vpp_2160", tonemap: "vpp")));
    }

    /// <summary>Bezetting uit de afstemming: een ffmpeg die de planner niet koos telt mee; zonder levend proces vervalt hij na 10 min.</summary>
    [Fact]
    public void Afstemming_ProcEnTranscodeManager()
    {
        _nodes = [A310Node(max: 1), UhdNode(max: 1)];
        _mg = Mg(0);
        Proces(4242, "/usr/lib/jellyfin-ffmpeg/ffmpeg", "-init_hw_device", "vaapi=va:" + A310 + ",driver=iHD", "-i", "x", "/cache/transcodes/vreemd.m3u8");
        Proces(4243, "/usr/bin/sh", "-c", "-hwaccel_device", Uhd, "/cache/transcodes/geen.m3u8");
        Planner.Stem();
        Assert.Equal(("0000:03:00.0", "onbekend", 1), Assert.Single(Planner.Lopend()));
        Assert.Equal(Uhd, Planner.Kies(V("s1")));
        Assert.Null(Planner.Kies(V("s2")));

        // s1 leeft volgens ITranscodeManager; het vreemde proces stopt. Na 10 s telt s1 alleen nog als levend.
        _lopend.Add("s1");
        Directory.Delete(Path.Combine(_proc, "4242"), true);
        _h.Klok.Nu += TimeSpan.FromSeconds(11);
        Planner.Stem();
        Assert.Equal(A310, Planner.Kies(V("s3")));

        // Een gepauzeerde sessie houdt haar node 10 min vast, daarna vervalt de toewijzing.
        _lopend.Clear();
        _h.Klok.Nu += TimeSpan.FromSeconds(11);
        Planner.Stem();
        Assert.Equal("0000:00:02.0", Planner.Toewijzing("s1")!.NodeId);
        _h.Klok.Nu += TimeSpan.FromMinutes(11);
        Planner.Stem();
        Assert.Null(Planner.Toewijzing("s1"));
    }

    [Fact]
    public void Nodepad_AlleenOpDeHerschrijfplekken()
    {
        Assert.Equal(A310, LanePlanner.Nodepad(["ffmpeg", "-init_hw_device", "drm=dr:" + A310, "-i", "x"]));
        Assert.Equal(A310, LanePlanner.Nodepad(["ffmpeg", "-hwaccel_device", A310]));
        Assert.Null(LanePlanner.Nodepad(["ffmpeg", "-init_hw_device", "vaapi=va@dr", "-metadata", A310]));
        Assert.Null(LanePlanner.Nodepad(["ffmpeg", "-init_hw_device", "vaapi=va:/dev/dri/card0"]));
    }

    [Fact]
    public void Capabilities_ToontNodeEnWerkklasse()
    {
        _nodes = [A310Node(), UhdNode()];
        Planner.Kies(V("s1", "enc_hevc_2160"));
        var c = new JsonObject
        {
            ["enforcement"] = "none_stock_image",
            ["lanes"] = new JsonArray(new JsonObject { ["node_id"] = "0000:00:02.0", ["live_running"] = 0 }, new JsonObject { ["node_id"] = "0000:03:00.0", ["live_running"] = 0 }),
        };
        Planner.VulAan(c);
        Assert.Equal("none_stock_image", (string?)c["enforcement"]);
        Assert.Equal(1, (int)c["lanes"]![0]!["live_running"]!);
        Assert.Equal(1, (int)c["lanes"]![0]!["work_classes"]!["enc_hevc_2160"]!);
        Assert.Equal(0, (int)c["lanes"]![1]!["live_running"]!);

        Planner.ServerFfmpeg = LanePlanner.WrapperPad;
        Planner.SocketLuistert(true);
        Planner.VulAan(c);
        Assert.Equal("wrapper", (string?)c["enforcement"]);
        Planner.SocketLuistert(false);
        Planner.VulAan(c);
        Assert.Equal("none_stock_image", (string?)c["enforcement"]);
    }

    private void Proces(int pid, params string[] argv)
    {
        var map = Directory.CreateDirectory(Path.Combine(_proc, pid.ToString(System.Globalization.CultureInfo.InvariantCulture))).FullName;
        File.WriteAllText(Path.Combine(map, "cmdline"), string.Join('\0', argv) + "\0");
    }
}
