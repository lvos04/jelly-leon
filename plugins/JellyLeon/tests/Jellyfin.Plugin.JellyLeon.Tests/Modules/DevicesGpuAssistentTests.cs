using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// F5-S3 (B03-062): de hardwareversnelling-assistent met een nagebootste sysfs, een nagebootste werker, een
/// MediaGuard-simulator met verzoeklog en een configuratiebeheer dat <c>encoding.xml</c> schrijft zoals de server.
/// </summary>
public sealed class DevicesGpuAssistentTests : IDisposable
{
    private const string Slot = "0000:00:02.0";
    private const string Pad = "/dev/dri/renderD128";
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Live _live = new();
    private readonly NepWerker _werker = new();
    private readonly MgSimulator _mg = new();
    private readonly Mock<IConfigurationManager> _config = new(MockBehavior.Strict);
    private readonly string _map;
    private readonly Harnas _h;

    public DevicesGpuAssistentTests()
    {
        _map = Directory.CreateTempSubdirectory("jl-gpu-").FullName;
        Directory.CreateDirectory(Path.Combine(_map, "config"));
        SchrijfBestand(Serialiseer(new EncodingOptions { EncoderAppPathDisplay = "/usr/lib/jellyfin-ffmpeg/ffmpeg" }));
        // Zoals de server: deserialiseren en opslaan; het weergavepad schrijft de draaiende server zelf (U3).
        _config.Setup(c => c.SaveConfiguration("encoding", It.IsAny<object>())).Callback<string, object>((_, o) =>
        {
            ((EncodingOptions)o).EncoderAppPathDisplay = "/ander/pad/ffmpeg";
            SchrijfBestand(Serialiseer((EncodingOptions)o));
        });
        var xml = new Mock<IXmlSerializer>(MockBehavior.Strict);
        xml.Setup(x => x.DeserializeFromBytes(It.IsAny<Type>(), It.IsAny<byte[]>()))
            .Returns<Type, byte[]>((t, b) => new XmlSerializer(t).Deserialize(XmlReader.Create(new MemoryStream(b)))!);
        var paden = new Mock<IApplicationPaths>();
        paden.SetupGet(p => p.ConfigurationDirectoryPath).Returns(Path.Combine(_map, "config"));
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<ILiveBron>(_live);
            d.AddSingleton<IWerker>(_werker);
            d.AddSingleton<IMediaGuardVervoer>(_mg);
            d.AddSingleton(new EncodingAssistantApplier(_config.Object, xml.Object, paden.Object));
        });
        _h.Schakelaars.Zet("devices", true);
        Sysfs(("renderD128", Slot, "8086:aaaa"));
        Assistent.MgWachttijd = TimeSpan.FromMilliseconds(40);
        Assistent.MgInterval = TimeSpan.FromMilliseconds(10);
    }

    private string EncodingPad => Path.Combine(_map, "config", "encoding.xml");

    private GpuAssistent Assistent => _h.Dienst<GpuAssistent>();

    private static EncodingOptions? Opties(byte[] xml) => new XmlSerializer(typeof(EncodingOptions)).Deserialize(XmlReader.Create(new MemoryStream(xml))) as EncodingOptions;

    private byte[] Bestand() => File.ReadAllBytes(EncodingPad);

    private void SchrijfBestand(byte[] xml) => File.WriteAllBytes(EncodingPad, xml);

    public void Dispose()
    {
        _h.Dispose();
        Directory.Delete(_map, true);
    }

    private static string[] Sleutel(string? ifMatch = null) =>
        ifMatch is null ? ["Idempotency-Key: " + Guid.NewGuid()] : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    private static byte[] Serialiseer(EncodingOptions opties)
    {
        using var stroom = new MemoryStream();
        using (var schrijver = XmlWriter.Create(stroom, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
        {
            new XmlSerializer(typeof(EncodingOptions)).Serialize(schrijver, opties);
        }

        return stroom.ToArray();
    }

    /// <summary>Een nagebootste sysfs: per node een uevent en het apparaatbestand (synthetische waarden, geen NAS-gegevens).</summary>
    private void Sysfs(params (string Naam, string Slot, string Id)[] nodes)
    {
        var drm = Path.Combine(_map, "drm" + Guid.NewGuid().ToString("N")[..6]);
        var dev = Path.Combine(_map, "dev" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dev);
        foreach (var (naam, slot, id) in nodes)
        {
            Directory.CreateDirectory(Path.Combine(drm, naam, "device"));
            File.WriteAllText(Path.Combine(drm, naam, "device", "uevent"), $"DRIVER=i915\nPCI_CLASS=30000\nPCI_ID={id.ToUpperInvariant()}\nPCI_SLOT_NAME={slot}\n");
            File.WriteAllText(Path.Combine(dev, naam), string.Empty);
        }

        Directory.CreateDirectory(drm);
        Assistent.DrmMap = drm;
        Assistent.DevMap = dev;
    }

    private static string Toewijzing(string topologie, params (string Slot, string Pad, string Rol)[] nodes) => new JsonObject
    {
        ["topology"] = topologie,
        ["nodes"] = new JsonArray([.. nodes.Select(n => (JsonNode)new JsonObject { ["node_id"] = n.Slot, ["pci_slot"] = n.Slot, ["render_node"] = n.Pad, ["role"] = n.Rol })]),
        ["confirm_d08"] = true,
    }.ToJsonString();

    private async Task<Antwoord> Bevestig(string topologie, params (string Slot, string Pad, string Rol)[] nodes)
    {
        var etag = (await _h.Roep("transcode.capabilities")).Kop["ETag"];
        return await _h.Roep("transcode.mapping", Toewijzing(topologie, nodes), Sleutel(etag));
    }

    private async Task<JsonObject> Plan(string modus = "hardware", bool meten = false, string mg = "require_paused")
    {
        var start = await _h.Roep("transcode.plan", $$"""{"mode":"{{modus}}","run_benchmarks":{{(meten ? "true" : "false")}},"mg_mode":"{{mg}}"}""", Sleutel());
        Assert.Equal(202, start.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "TranscodeTaakId", start.Json));
        await Assistent.Lopend!;
        var taak = await _h.Roep("transcode.plan.get", pad: new() { ["jobId"] = start.Json!["job_id"]!.GetValue<string>() });
        Assert.Equal(200, taak.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "TranscodeTaak", taak.Json));
        return taak.Json!.AsObject();
    }

    private Task<Antwoord> PasToe(JsonObject voorstel) => _h.Roep("transcode.apply", new JsonObject
    {
        ["proposal_id"] = voorstel["proposal_id"]!.GetValue<string>(),
        ["preview_hash"] = voorstel["preview_hash"]!.GetValue<string>(),
    }.ToJsonString(), Sleutel());

    [Fact]
    public async Task Detectie_LeestSysfsEnZonderBevestigingIsDeTopologieOnbekend()
    {
        var antwoord = await _h.Roep("transcode.capabilities");

        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Capabilities", antwoord.Json));
        Assert.Equal("unknown", antwoord.Json!["topology"]!.GetValue<string>());
        var node = antwoord.Json["nodes"]![0]!;
        Assert.Equal(Slot, node["node_id"]!.GetValue<string>());
        Assert.Equal(Pad, node["render_node"]!.GetValue<string>());
        Assert.Equal("8086", node["pci"]!["vendor"]!.GetValue<string>());
        Assert.Equal("i915", node["driver"]!.GetValue<string>());
        Assert.False(node["d08_confirmed"]!.GetValue<bool>());
        Assert.Equal("unknown", node["class"]!.GetValue<string>());
        // Ongemeten: 1 voor 2160p en OpenCL, 2 voor de rest, met het label.
        var capaciteit = node["capacity"]!.AsArray().ToDictionary(c => c!["work_class"]!.GetValue<string>(), c => c!);
        Assert.Equal(12, capaciteit.Count);
        Assert.All(capaciteit.Values, c => Assert.Equal("default_unmeasured", c!["source"]!.GetValue<string>()));
        Assert.Equal(2, capaciteit["enc_h264_1080"]!["max_concurrent"]!.GetValue<int>());
        Assert.Equal(1, capaciteit["enc_h264_2160"]!["max_concurrent"]!.GetValue<int>());
        Assert.Equal(1, capaciteit["tm_ocl_1080"]!["max_concurrent"]!.GetValue<int>());
        Assert.Equal("none_stock_image", antwoord.Json["enforcement"]!.GetValue<string>());
    }

    [Fact]
    public void Topologie_VolgtUitDeBevestigdeRollen()
    {
        Assert.Equal("none", GpuDetectie.Topologie(0, []));
        Assert.Equal("unknown", GpuDetectie.Topologie(2, []));
        Assert.Equal("two_gpu", GpuDetectie.Topologie(2, ["a310_class", "uhd770_class"]));
        Assert.Equal("a310_only", GpuDetectie.Topologie(1, ["a310_class"]));
        Assert.Equal("uhd770_only", GpuDetectie.Topologie(1, ["uhd770_class"]));
        Assert.Equal("single_other", GpuDetectie.Topologie(1, ["other"]));
        Assert.Equal("unknown", GpuDetectie.Topologie(2, ["a310_class", "a310_class"]));
        var intel = new GpuApparaat(Slot, Pad, "8086", "aaaa", "i915");
        Assert.Equal("dg2_like", GpuDetectie.Klasse(intel, 2));
        Assert.Equal("adl_like", GpuDetectie.Klasse(intel, 0));
        Assert.Equal("unknown", GpuDetectie.Klasse(intel, null));
        Assert.Equal("other", GpuDetectie.Klasse(intel with { Vendor = "1002" }, 2));
    }

    [Fact]
    public async Task Detectie_ZonderApparaatOfZonderUeventTeltDeNodeNiet()
    {
        Sysfs();
        Assert.Equal("none", (await _h.Roep("transcode.capabilities")).Json!["topology"]!.GetValue<string>());
        Sysfs(("renderD128", Slot, "8086:aaaa"));
        File.Delete(Path.Combine(Assistent.DevMap, "renderD128"));
        Assert.Empty(Assistent.Nodes());
    }

    [Fact]
    public async Task Toewijzing_TweeKaartenGeeftTwoGpuEnEenAnderPadMaaktDeBevestigingOngeldig()
    {
        Sysfs(("renderD128", Slot, "8086:aaaa"), ("renderD129", "0000:03:00.0", "8086:bbbb"));
        var d128 = "/dev/dri/renderD128";
        var d129 = "/dev/dri/renderD129";

        var antwoord = await Bevestig("two_gpu", (Slot, d128, "uhd770_class"), ("0000:03:00.0", d129, "a310_class"));

        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Capabilities", antwoord.Json));
        Assert.Equal("two_gpu", antwoord.Json!["topology"]!.GetValue<string>());
        Assert.Equal(2, antwoord.Json["lanes"]!.AsArray().Count);

        // Andere nummering na een herstart: slot en pad kloppen niet meer, dus niet bevestigd (F5.3.4).
        Sysfs(("renderD129", Slot, "8086:aaaa"), ("renderD128", "0000:03:00.0", "8086:bbbb"));
        var na = await _h.Roep("transcode.capabilities");
        Assert.Equal("unknown", na.Json!["topology"]!.GetValue<string>());
        Assert.All(na.Json["nodes"]!.AsArray(), n => Assert.False(n!["d08_confirmed"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Toewijzing_WeigertOnzichtbareNodeVerkeerdeTopologieZonderBevestigingOfIfMatch()
    {
        var pad = "/dev/dri/renderD128";
        var etag = (await _h.Roep("transcode.capabilities")).Kop["ETag"];

        Assert.Equal("node_mismatch", (await _h.Roep("transcode.mapping", Toewijzing("single_other", (Slot, "/dev/dri/renderD129", "other")), Sleutel(etag))).Reden);
        Assert.Equal(422, (await _h.Roep("transcode.mapping", Toewijzing("two_gpu", (Slot, pad, "other")), Sleutel(etag))).Status);
        Assert.Equal(422, (await _h.Roep("transcode.mapping", Toewijzing("single_other", (Slot, pad, "anders")), Sleutel(etag))).Status);
        Assert.Equal(422, (await _h.Roep("transcode.mapping", Toewijzing("single_other", (Slot, pad, "other")).Replace("\"confirm_d08\":true", "\"confirm_d08\":false", StringComparison.Ordinal), Sleutel(etag))).Status);
        Assert.Equal(428, (await _h.Roep("transcode.mapping", Toewijzing("single_other", (Slot, pad, "other")), Sleutel())).Status);
        Assert.Equal(412, (await _h.Roep("transcode.mapping", Toewijzing("single_other", (Slot, pad, "other")), Sleutel("\"oud\""))).Status);
        Assert.Empty(_h.Dienst<DevicesModule>().GpuToewijzingen());
    }

    [Fact]
    public async Task ZonderD08_WordtNietsToegepast()
    {
        var voor = Bestand();
        var taak = await Plan();
        var voorstel = taak["proposal"]!.AsObject();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "SetupProposal", voorstel));
        Assert.False(voorstel["d08_confirmed"]!.GetValue<bool>());
        Assert.True(voorstel["d08_required"]!.GetValue<bool>());

        var antwoord = await PasToe(voorstel);

        Assert.Equal(409, antwoord.Status);
        Assert.Equal("d08_unconfirmed", antwoord.Reden);
        Assert.Equal(voor, Bestand());
        _config.Verify(c => c.SaveConfiguration(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public async Task Voorstel_ZetQsvMetExplicietApparaatEnSluitHetWeergavepadUit()
    {
        var pad = "/dev/dri/renderD128";
        Assert.Equal(200, (await Bevestig("single_other", (Slot, pad, "other"))).Status);

        var voorstel = (await Plan())["proposal"]!.AsObject();
        var diff = voorstel["diff"]!.AsObject();

        Assert.True(voorstel["d08_confirmed"]!.GetValue<bool>());
        Assert.Equal("single_other", voorstel["topology"]!.GetValue<string>());
        Assert.Equal("qsv", diff["HardwareAccelerationType"]!["after"]!.GetValue<string>());
        Assert.Equal("none", diff["HardwareAccelerationType"]!["before"]!.GetValue<string>());
        Assert.Equal(pad, diff["QsvDevice"]!["after"]!.GetValue<string>());
        Assert.False(diff.ContainsKey("VaapiDevice")); // de standaard is al renderD128
        Assert.False(diff.ContainsKey("EncoderAppPathDisplay"));
        // Ongemeten en onbekende klasse: alleen H.264; geen AV1, geen low-power zonder proef.
        Assert.False(diff.ContainsKey("AllowAv1Encoding") && diff["AllowAv1Encoding"]!["after"]!.GetValue<string>() == "true");
        Assert.Equal("false", diff.ContainsKey("EnableIntelLowPowerH264HwEncoder") ? diff["EnableIntelLowPowerH264HwEncoder"]!["after"]!.GetValue<string>() : "false");
        Assert.Contains("capaciteit_ongemeten", voorstel["warnings"]!.AsArray().Select(w => w!.GetValue<string>()));
        Assert.Equal("none", voorstel["benchmark_label"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToepassenEnTerugzetten_BackupTeruglezenEnByteGelijkZonderWeergavepad()
    {
        var origineel = Bestand();
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        var voorstel = (await Plan())["proposal"]!.AsObject();

        var toegepast = await PasToe(voorstel);

        Assert.Equal(200, toegepast.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "TranscodeToegepast", toegepast.Json));
        Assert.True(toegepast.Json!["readback"]!["equal"]!.GetValue<bool>());
        var na = Opties(Bestand());
        Assert.Equal(MediaBrowser.Model.Entities.HardwareAccelerationType.qsv, na!.HardwareAccelerationType);
        Assert.Equal("/dev/dri/renderD128", na.QsvDevice);
        // Hetzelfde voorstel twee keer toepassen kan niet.
        Assert.Equal("preview_outdated", (await PasToe(voorstel)).Reden);

        var terug = await _h.Roep("transcode.revert", new JsonObject { ["backup_id"] = toegepast.Json["backup_id"]!.GetValue<string>() }.ToJsonString(), Sleutel());

        Assert.Equal(200, terug.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "TranscodeTeruggezet", terug.Json));
        Assert.True(terug.Json!["readback"]!["byte_equal"]!.GetValue<bool>());
        var nu = Bestand();
        Assert.NotEqual(origineel, nu); // het weergavepad verschilt (de server schreef het zelf)
        Assert.Equal(GpuAssistent.Masker(origineel), GpuAssistent.Masker(nu));
        Assert.Equal(404, (await _h.Roep("transcode.revert", """{"backup_id":"b_onbekend"}""", Sleutel())).Status);
        var events = _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 100).Events
            .Where(e => e["event_type"]?.GetValue<string>() == "media.gpu_lane.configured").ToList();
        Assert.Equal(3, events.Count); // toewijzing, toepassen, terugzetten
    }

    [Fact]
    public async Task Toepassen_EenGewijzigdBestandOfEenLopendeTranscodeHoudtTegen()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        var voorstel = (await Plan())["proposal"]!.AsObject();

        _live.Beeld = new LiveBeeld(1, 0);
        Assert.Equal("active_sessions", (await PasToe(voorstel)).Reden);
        _live.Beeld = null; // onbekend telt als bezet
        Assert.Equal("active_sessions", (await PasToe(voorstel)).Reden);

        _live.Beeld = new LiveBeeld(0, 0);
        SchrijfBestand(Serialiseer(new EncodingOptions { EncoderAppPathDisplay = "/x", EnableThrottling = true }));
        Assert.Equal("preview_outdated", (await PasToe(voorstel)).Reden);
        Assert.Equal("preview_outdated", (await _h.Roep("transcode.apply", """{"proposal_id":"p_x","preview_hash":"00"}""", Sleutel())).Reden);
        _config.Verify(c => c.SaveConfiguration(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public async Task GewoneGebruiker_Krijgt403OpToepassenPlanTerugzettenEnToewijzing()
    {
        _h.Sessies.Wie = new SessieIdentiteit(Guid.Parse("21212121-3434-4565-8787-909090909091"), false, false);

        Assert.Equal(403, (await _h.Roep("transcode.apply", """{"proposal_id":"p_x","preview_hash":"00"}""", Sleutel())).Status);
        Assert.Equal(403, (await _h.Roep("transcode.plan", """{"mode":"hardware","run_benchmarks":false}""", Sleutel())).Status);
        Assert.Equal(403, (await _h.Roep("transcode.revert", """{"backup_id":"b_x"}""", Sleutel())).Status);
        Assert.Equal(403, (await _h.Roep("transcode.capabilities")).Status);
        _config.Verify(c => c.SaveConfiguration(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
    }

    [Fact]
    public async Task Meting_StapsgewijsTotHetGrootsteAantalBoven12KeerRealtime()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        _mg.GpuRunning = 0;
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);
        _werker.Capaciteit = k => k switch { "enc_h264_1080" => 3, "enc_av1_1080" => 0, _ => 1 };

        var taak = await Plan(meten: true);

        Assert.Equal("done", taak["state"]!.GetValue<string>());
        Assert.Equal("measured", taak["proposal"]!["benchmark_label"]!.GetValue<string>());
        Assert.All(_werker.Verzoeken, v => Assert.Equal("/dev/dri/renderD128", v["node"]!.GetValue<string>()));
        Assert.Equal([1, 2, 3, 4], _werker.Verzoeken.Where(v => v["werkklasse"]!.GetValue<string>() == "enc_h264_1080").Select(v => v["streams"]!.GetValue<int>()));
        Assert.DoesNotContain(_werker.Verzoeken, v => v["werkklasse"]!.GetValue<string>().StartsWith("decode_", StringComparison.Ordinal));
        var capaciteit = (await _h.Roep("transcode.capabilities")).Json!["nodes"]![0]!["capacity"]!.AsArray().ToDictionary(c => c!["work_class"]!.GetValue<string>(), c => c!);
        Assert.Equal(3, capaciteit["enc_h264_1080"]!["max_concurrent"]!.GetValue<int>());
        Assert.Equal("measured", capaciteit["enc_h264_1080"]!["source"]!.GetValue<string>());
        Assert.Equal(1, capaciteit["enc_h264_1080"]!["max_concurrent_when_mg_active"]!.GetValue<int>()); // BG-27 a: de helft, naar beneden
        Assert.Equal("default_unmeasured", capaciteit["decode_1080"]!["source"]!.GetValue<string>());
        Assert.Equal("adl_like", (await _h.Roep("transcode.capabilities")).Json!["nodes"]![0]!["class"]!.GetValue<string>());
    }

    [Fact]
    public async Task Meting_BezetteMediaGuardBaanLaatDeNodeOngemetenEnBedientMediaGuardNooit()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        _mg.GpuRunning = 1;
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);

        var taak = await Plan(meten: true);

        Assert.Equal("done", taak["state"]!.GetValue<string>());
        Assert.Empty(_werker.Verzoeken);
        Assert.Contains("mediaguard_bezig_node_ongemeten", taak["proposal"]!["warnings"]!.AsArray().Select(w => w!.GetValue<string>()));
        Assert.All(_mg.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("/app/control", StringComparison.Ordinal));
        Assert.NotEmpty(_mg.Verzoeken);
    }

    [Fact]
    public async Task Meting_WachtAlleenLezendOpDeGebruikerEnToontDeMediaGuardLink()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        _mg.GpuRunning = 1;
        var client = _h.Dienst<MediaGuardClient>();
        await client.VerversAsync(TestContext.Current.CancellationToken);
        Assistent.MgWachttijd = TimeSpan.FromSeconds(20);
        Assistent.MgInterval = TimeSpan.FromMilliseconds(20);

        var start = await _h.Roep("transcode.plan", """{"mode":"hardware","run_benchmarks":true}""", Sleutel());
        var id = start.Json!["job_id"]!.GetValue<string>();
        JsonNode? wacht = null;
        for (var i = 0; i < 200 && wacht?["state"]?.GetValue<string>() != "waiting_for_mediaguard"; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            wacht = (await _h.Roep("transcode.plan.get", pad: new() { ["jobId"] = id })).Json;
        }

        Assert.Equal("waiting_for_mediaguard", wacht!["state"]!.GetValue<string>());
        Assert.Equal("handmatig_in_mediaguard", wacht["action"]!["kind"]!.GetValue<string>());
        Assert.Empty(_werker.Verzoeken);
        Assert.Equal(409, (await _h.Roep("transcode.plan", """{"mode":"hardware","run_benchmarks":false}""", Sleutel())).Status);

        // De gebruiker pauzeerde MediaGuard zelf: de poller ziet een lege baan, dan pas meten.
        _mg.GpuRunning = 0;
        await client.VerversAsync(TestContext.Current.CancellationToken);
        await Assistent.Lopend!;

        Assert.NotEmpty(_werker.Verzoeken);
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("/app/control", StringComparison.Ordinal));
        Assert.All(_mg.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Meting_MetMediaGuardLastKrijgtHetLabel()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        _mg.GpuRunning = 1;
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);

        var taak = await Plan(meten: true, mg: "label_with_mg_load");

        Assert.Equal("measured_with_mg_load", taak["proposal"]!["benchmark_label"]!.GetValue<string>());
        Assert.All(_h.Dienst<DevicesModule>().GpuCapaciteiten(), c => Assert.Equal("measured_with_mg_load", c.Bron));
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("/app/control", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Meting_ZonderWerkerBlijftAllesOngemetenEnEenSessieBreektAf()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        _mg.GpuRunning = 0;
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);
        _werker.Afwezig = true;

        var taak = await Plan(meten: true);
        Assert.Contains("werker_niet_beschikbaar_ongemeten", taak["proposal"]!["warnings"]!.AsArray().Select(w => w!.GetValue<string>()));
        Assert.Empty(_h.Dienst<DevicesModule>().GpuCapaciteiten());

        _live.Beeld = new LiveBeeld(0, 1);
        Assert.Equal("active_sessions", (await _h.Roep("transcode.plan", """{"mode":"hardware","run_benchmarks":true}""", Sleutel())).Reden);
    }

    [Fact]
    public async Task SoftwareTerugval_ZetHardwareversnellingUit()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, "/dev/dri/renderD128", "other"))).Status);
        SchrijfBestand(Serialiseer(new EncodingOptions { HardwareAccelerationType = MediaBrowser.Model.Entities.HardwareAccelerationType.qsv, EnableHardwareEncoding = true }));
        Sysfs(); // alle GPU's uitgevallen

        var voorstel = (await Plan("software_fallback"))["proposal"]!.AsObject();

        Assert.Equal("none", voorstel["diff"]!["HardwareAccelerationType"]!["after"]!.GetValue<string>());
        Assert.Equal("false", voorstel["diff"]!["EnableHardwareEncoding"]!["after"]!.GetValue<string>());
        Assert.Equal(200, (await PasToe(voorstel)).Status);
    }

    [Fact]
    public async Task ModuleUit_GeeftDeRoutesNiet()
    {
        _h.Schakelaars.Zet("devices", false);
        Assert.Equal(404, (await _h.Roep("transcode.capabilities")).Status);
    }

    private sealed class Live : ILiveBron
    {
        public LiveBeeld? Beeld { get; set; } = new(0, 0);

        public LiveBeeld? Lees() => Beeld;
    }

    /// <summary>Een werker die per werkklasse een vaste capaciteit haalt en elk verzoek vastlegt.</summary>
    private sealed class NepWerker : IWerker
    {
        public List<JsonObject> Verzoeken { get; } = [];

        public Func<string, int> Capaciteit { get; set; } = _ => 2;

        public bool Afwezig { get; set; }

        public bool Klaar => !Afwezig;

        public string Stand => Afwezig ? "afwezig" : "klaar";

        public string Reden => string.Empty;

        public DateTimeOffset? PauzeBevestigdOp => null;

        public Task<bool> PauzeerAsync(CancellationToken annulering) => Task.FromResult(false);

        public Task<bool> HervatAsync(CancellationToken annulering) => Task.FromResult(false);

        public Task<JsonObject?> VoerUitAsync(JsonObject verzoek, CancellationToken annulering)
        {
            if (Afwezig)
            {
                return Task.FromResult<JsonObject?>(null);
            }

            lock (Verzoeken)
            {
                Verzoeken.Add(verzoek.DeepClone().AsObject());
            }

            var n = verzoek["streams"]!.GetValue<int>();
            var gehaald = n <= Capaciteit(verzoek["werkklasse"]!.GetValue<string>());
            var streams = new JsonArray([.. Enumerable.Range(0, n).Select(_ => (JsonNode)new JsonObject { ["exitcode"] = 0, ["speed"] = gehaald ? 2.0 : 1.0, ["fps"] = 60.0, ["cpu_s"] = 0.5 })]);
            return Task.FromResult<JsonObject?>(new JsonObject { ["klaar"] = new JsonObject { ["gehaald"] = gehaald, ["streams"] = streams, ["duur_s"] = 5.0 } });
        }
    }

    /// <summary>MediaGuard-simulator met verzoeklog: alleen de routes van de witte lijst, met een instelbare GPU-baan.</summary>
    /// <summary>S-G4-04 (B03-064): E14 toont de MediaGuard-bezetting (bekend/onbekend) en het G7-conflict, met de lane op degraded.</summary>
    [Fact]
    public async Task Capabilities_ToontBezettingEnConflictVanMediaGuard()
    {
        Assert.Equal(200, (await Bevestig("single_other", (Slot, Pad, "other"))).Status);
        _mg.GpuRunning = 1;
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);
        var e14 = (await _h.Roep("transcode.capabilities")).Json!;
        Assert.Equal("known", (string?)e14["mediaguard"]!["occupancy"]);
        Assert.Equal("none", (string?)e14["mediaguard"]!["conflict"]);
        Assert.Equal("ok", (string?)e14["lanes"]![0]!["state"]);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Capabilities", e14));

        // Dezelfde node als UHD 770-klasse bevestigd terwijl MediaGuard hem gebruikt: conflict en degraded.
        Assert.Equal(200, (await Bevestig("uhd770_only", (Slot, Pad, "uhd770_class"))).Status);
        e14 = (await _h.Roep("transcode.capabilities")).Json!;
        Assert.Equal("conflict", (string?)e14["mediaguard"]!["conflict"]);
        Assert.Equal("degraded", (string?)e14["lanes"]![0]!["state"]);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Capabilities", e14));

        // Onbereikbaar: bezetting en conflict eerlijk onbekend.
        _mg.Bereikbaar = false;
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await _h.Dienst<MediaGuardClient>().VerversAsync(TestContext.Current.CancellationToken);
        e14 = (await _h.Roep("transcode.capabilities")).Json!;
        Assert.Equal("unknown", (string?)e14["mediaguard"]!["occupancy"]);
        Assert.Equal("unknown", (string?)e14["mediaguard"]!["conflict"]);
        Assert.False(e14["mediaguard"]!["reachable"]!.GetValue<bool>());
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Capabilities", e14));
    }

    private sealed class MgSimulator : IMediaGuardVervoer
    {
        public int GpuRunning { get; set; }

        /// <summary>Gets or sets de render-node die MediaGuard volgens <c>encoding/capabilities</c> gebruikt (S-G4-04, G7).</summary>
        public string RenderNode { get; set; } = "/dev/dri/renderD128";

        public bool Bereikbaar { get; set; } = true;

        public List<string> Verzoeken { get; } = [];

        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            lock (Verzoeken)
            {
                Verzoeken.Add(route.Methode + " " + route.Pad);
            }

            if (!Bereikbaar)
            {
                return Task.FromException<MgAntwoord>(new IOException("verbinding geweigerd"));
            }

            var body = route.Id switch
            {
                "auth.me" => """{"role":"viewer"}""",
                "app.status" => $$$"""{"encoder":{"reachable":true,"lanes":[{"lane":"gpu","running":{{{GpuRunning}}},"slots":1,"paused":false},{"lane":"cpu","running":0,"slots":2,"paused":false}]}}""",
                "mediaserver.status" => """{"kind":"jellyfin","connected":true,"hold":{"active":false}}""",
                "encoding.capabilities" => $$$"""{"available":true,"capabilities":{"render_node":{"path":"{{{RenderNode}}}"},"lanes":{"gpu":{"enabled":true}} }}""",
                "encoding.resources" => """{"encoder_reachable":true,"desired":{"cpu_workers":2,"gpu_workers":1}}""",
                _ => MgF6Antwoorden.Standaard(route) ?? throw new InvalidOperationException("Onverwachte MediaGuard-route: " + route.Id),
            };
            return Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body)));
        }
    }
}
