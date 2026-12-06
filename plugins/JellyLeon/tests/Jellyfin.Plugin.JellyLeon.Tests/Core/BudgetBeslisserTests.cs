using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// De budgetbeslisser (B03-018 deel d, S-G1-38): de regels G1–G10 elk met een eigen test (regel-ID in de naam), de
/// topologie als uitdrukkelijke stand, de live-bezetting uit module Devices en de reserveringen per sessiesleutel.
/// </summary>
public sealed class BudgetBeslisserTests : IDisposable
{
    private static readonly DateTimeOffset _nu = new(2026, 11, 11, 23, 30, 0, TimeSpan.Zero);
    private static readonly LiveBeeld _leeg = new(0, 0);
    private readonly Harnas _h = new();

    public void Dispose() => _h.Dispose();

    private static MgBeeld Gemeten(params MgLane[] lanes) =>
        new(MgStatus.Ok, "gemeten", _nu, true, lanes, false, true, "emby");

    private static MgBeeld Vrij() => Gemeten(new MgLane("gpu", 0, 1, false), new MgLane("cpu", 0, 2, false));

    private static BudgetBeslisser Beslisser(GpuTopologie topologie, Dictionary<string, int>? capaciteit = null, Outbox? outbox = null) =>
        new(new Live(_leeg), outbox, () => topologie) { GemetenCapaciteit = capaciteit ?? new Dictionary<string, int>() };

    private List<JsonNode> Events() => _h.Dienst<Outbox>().Lees(0, 100).Events;

    [Theory]
    [InlineData("Onbekend", "onbekend")]
    [InlineData("TwoGpu", "two_gpu")]
    [InlineData("A310Only", "a310_only")]
    [InlineData("Uhd770Only", "uhd770_only")]
    [InlineData("SingleOther", "single_other")]
    [InlineData("None", "none")]
    public void Topologie_HeeftEenVastWoordPerStand(string topologie, string woord) =>
        Assert.Equal(woord, BudgetBeslisser.Naam(Enum.Parse<GpuTopologie>(topologie)));

    [Theory]
    [InlineData(0, "none")]
    [InlineData(1, "single_other")]
    [InlineData(2, "onbekend")]
    [InlineData(3, "onbekend")]
    [InlineData(-1, "onbekend")]
    public void Topologie_UitRenderNodes_TweeKaartenPasNaD08(int nodes, string woord) =>
        Assert.Equal(woord, BudgetBeslisser.Naam(BudgetBeslisser.Bepaal(nodes)));

    [Fact]
    public void Topologie_StandIsDeVastgesteldeWaarde()
    {
        Assert.Equal("single_other", Beslisser(GpuTopologie.SingleOther).Status(Vrij(), _nu)["topologie"]!.GetValue<string>());
        Assert.Equal(["gpu"], BudgetBeslisser.Nodes(GpuTopologie.SingleOther).Select(n => n.Id));
        Assert.Equal(["a310_class", "uhd770_class"], BudgetBeslisser.Nodes(GpuTopologie.TwoGpu).Select(n => n.Id));
        Assert.Empty(BudgetBeslisser.Nodes(GpuTopologie.None));
        Assert.Empty(BudgetBeslisser.Nodes(GpuTopologie.Onbekend));

        // single_other: AV1-encode niet bevestigd (dus nee) en MediaGuard kan dezelfde kaart gebruiken.
        Assert.Equal(new GpuNode("gpu", false, true), BudgetBeslisser.Nodes(GpuTopologie.SingleOther)[0]);
    }

    [Fact]
    public void Regels_TabelBevatG1TotEnMetG10InVolgorde()
    {
        Assert.Equal(Enumerable.Range(1, 10).Select(i => "G" + i), BudgetBeslisser.Regels.Select(r => r.Id));
        Assert.All(BudgetBeslisser.Regels, r => Assert.False(string.IsNullOrWhiteSpace(r.Regel) || string.IsNullOrWhiteSpace(r.Uitvoering)));
    }

    [Fact]
    public void G1_LiveGaatVoorMediaGuardEnDatGaatVoorBatch()
    {
        // Live onbekend (Devices uit) gedraagt zich als bezet; een CPU-transcode van live gaat voor batch.
        Assert.Equal(new BudgetBesluit("geen", false, "live_onbekend"), BudgetBeslisser.VoorBatch(null, Vrij()));
        Assert.Equal(new BudgetBesluit("geen", false, "live_cpu_bezig"), BudgetBeslisser.VoorBatch(new LiveBeeld(0, 1), Vrij()));

        // MediaGuard-AV1 op de CPU gaat voor batch.
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_cpu_bezig"), BudgetBeslisser.VoorBatch(_leeg, Gemeten(new MgLane("gpu", 0, 1, false), new MgLane("cpu", 1, 2, false))));

        // Een hardwaretranscode van live houdt batch niet van de CPU (de pauze bij elke sessie is van de planner, G6a).
        Assert.Equal(new BudgetBesluit("cpu", false, "gpu_niet_voor_batch_tot_d08"), BudgetBeslisser.VoorBatch(new LiveBeeld(2, 0), Vrij()));

        // Live telt de MediaGuard-plekken mee: MediaGuard op de enige node laat geen ruimte voor live-sturing.
        var budget = Beslisser(GpuTopologie.SingleOther, new() { ["gpu"] = 1 });
        Assert.Equal(new LiveKeuze(null, "alle_nodes_vol"), budget.KiesLive("s1", "enc_h264_1080", Gemeten(new MgLane("gpu", 1, 1, false), new MgLane("cpu", 0, 2, false)), _nu));
    }

    [Fact]
    public void G2_GeenVasteRolPerKaart_RouteringVolgtGemetenRuimte()
    {
        // Met meer gemeten ruimte op de A310-klasse gaat H.264 daarheen; geen vaste regel "UHD 770 eerst".
        var budget = Beslisser(GpuTopologie.TwoGpu, new() { ["a310_class"] = 4, ["uhd770_class"] = 1 });
        Assert.Equal(new LiveKeuze("a310_class", "ruimte"), budget.KiesLive("s1", "enc_h264_1080", Vrij(), _nu));
        var omgekeerd = Beslisser(GpuTopologie.TwoGpu, new() { ["a310_class"] = 1, ["uhd770_class"] = 4 });
        Assert.Equal(new LiveKeuze("uhd770_class", "ruimte"), omgekeerd.KiesLive("s1", "enc_h264_1080", Vrij(), _nu));

        // Zonder meting stuurt de beslisser niet: upstreamgedrag, geen reservering.
        var ongemeten = Beslisser(GpuTopologie.TwoGpu);
        Assert.Equal(new LiveKeuze(null, "capaciteit_ongemeten"), ongemeten.KiesLive("s1", "enc_h264_1080", Vrij(), _nu));
        Assert.Empty(ongemeten.Reserveringen(_nu));
    }

    [Fact]
    public void G3_PlekbudgetTeltMediaGuardEnLiveOpDeNode()
    {
        var budget = Beslisser(GpuTopologie.A310Only, new() { ["a310_class"] = 3 });
        var mg = Gemeten(new MgLane("gpu", 1, 1, false), new MgLane("cpu", 0, 2, false));
        Assert.Equal("a310_class", budget.KiesLive("s1", "enc_hevc_1080", mg, _nu).Node);
        Assert.Equal("a310_class", budget.KiesLive("s2", "enc_hevc_1080", mg, _nu).Node);

        // 1 MediaGuard-plek + 2 live = 3 = de capaciteit: de derde sessie past niet meer.
        Assert.Equal(new LiveKeuze(null, "alle_nodes_vol"), budget.KiesLive("s3", "enc_hevc_1080", mg, _nu));
        var lane = Assert.Single(budget.Lanes(mg, _nu), l => l["id"]!.GetValue<string>() == "a310_class");
        Assert.Equal((2, 1, 3, "full"), (lane["live"]!.GetValue<int>(), lane["mediaguard"]!.GetValue<int>(), lane["capaciteit"]!.GetValue<int>(), lane["stand"]!.GetValue<string>()));
    }

    [Fact]
    public void G4_EersteEenAndereGeschikteNode_NooitAppControl()
    {
        // De A310-klasse is vol door MediaGuard: live gaat naar de andere node, MediaGuard wordt niet gepauzeerd.
        var budget = Beslisser(GpuTopologie.TwoGpu, new() { ["a310_class"] = 2, ["uhd770_class"] = 1 });
        var mg = Gemeten(new MgLane("gpu", 2, 2, false), new MgLane("cpu", 0, 2, false));
        Assert.Equal(new LiveKeuze("uhd770_class", "ruimte"), budget.KiesLive("s1", "enc_h264_1080", mg, _nu));

        // Er is geen weg naar MediaGuard in de beslisser, en de witte lijst kent geen bedieningsroute.
        var velden = typeof(BudgetBeslisser).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.DoesNotContain(velden, v => v.FieldType == typeof(MediaGuardClient) || v.FieldType == typeof(IMediaGuardVervoer));
        Assert.DoesNotContain(MediaGuardWitteLijst.Alle, r => r.Pad.Contains("/app/control", StringComparison.Ordinal));
        Assert.All(MediaGuardWitteLijst.Alle, r => Assert.True(r.Methode == "GET" || r.Id == "audio.inspect"));
    }

    [Fact]
    public void G5_AlleNodesVol_UpstreamPlusEenEvent_NooitEenWeigering()
    {
        var budget = Beslisser(GpuTopologie.SingleOther, new() { ["gpu"] = 1 }, _h.Dienst<Outbox>());
        Assert.Equal("gpu", budget.KiesLive("s1", "enc_h264_1080", Vrij(), _nu).Node);

        // Vol: geen uitzondering en geen weigering, maar null (upstream) met de reden; één event per werkklasse.
        Assert.Equal(new LiveKeuze(null, "alle_nodes_vol"), budget.KiesLive("s2", "enc_h264_1080", Vrij(), _nu));
        Assert.Equal(new LiveKeuze(null, "alle_nodes_vol"), budget.KiesLive("s3", "enc_h264_1080", Vrij(), _nu));
        var ev = Assert.Single(Events());
        Assert.Equal("media.gpu_lane.saturated", ev["event_type"]!.GetValue<string>());
        Assert.Equal(new JsonObject { ["work_class"] = "enc_h264_1080", ["topology"] = "single_other", ["action"] = "upstream" }.ToJsonString(), ev["payload"]!.ToJsonString());
        Assert.Equal(1, budget.Status(Vrij(), _nu)["verzadigd"]!.GetValue<int>());

        // Na weer ruimte en opnieuw vol: een nieuw event.
        budget.GeefVrij("s1");
        Assert.Equal("gpu", budget.KiesLive("s4", "enc_h264_1080", Vrij(), _nu).Node);
        Assert.Null(budget.KiesLive("s5", "enc_h264_1080", Vrij(), _nu).Node);
        Assert.Equal(2, Events().Count);
        Assert.Contains("media.gpu_lane.saturated", _h.Dienst<DevicesModule>().EventTypes);
    }

    [Fact]
    public void G5_Av1NooitOpEenNodeZonderAv1Encode()
    {
        // single_other: AV1-encode niet bevestigd, dus geen sturing van AV1 (upstreamgedrag, geen event).
        var enkel = Beslisser(GpuTopologie.SingleOther, new() { ["gpu"] = 4 }, _h.Dienst<Outbox>());
        Assert.Equal(new LiveKeuze(null, "geen_geschikte_node"), enkel.KiesLive("s1", "enc_av1_2160", Vrij(), _nu));
        Assert.Equal(new LiveKeuze(null, "geen_geschikte_node"), Beslisser(GpuTopologie.Uhd770Only, new() { ["uhd770_class"] = 4 }).KiesLive("s1", "enc_av1_1080", Vrij(), _nu));
        Assert.Equal("a310_class", Beslisser(GpuTopologie.TwoGpu, new() { ["a310_class"] = 1, ["uhd770_class"] = 9 }).KiesLive("s1", "enc_av1_1080", Vrij(), _nu).Node);
        Assert.Equal(new LiveKeuze(null, "werkklasse_onbekend"), enkel.KiesLive("s1", "iets", Vrij(), _nu));
        Assert.Equal(new LiveKeuze(null, "geen_nodes"), Beslisser(GpuTopologie.None).KiesLive("s1", "enc_h264_1080", Vrij(), _nu));
        Assert.Empty(Events());
    }

    [Fact]
    public void G6_A310LaneBezet_GeenBatchEnNooitEenGpu()
    {
        // MediaGuard encodeert op de GPU-lane (in two_gpu de A310-klasse): geen batch, want welk bestand is onbekend.
        var bezet = Gemeten(new MgLane("gpu", 1, 1, false), new MgLane("cpu", 0, 2, false));
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_bestand_onbekend"), Beslisser(GpuTopologie.TwoGpu).VoorBatch(bezet, opDeNas: true));
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_bestand_onbekend"), BudgetBeslisser.VoorBatch(_leeg, Gemeten(new MgLane("gpu", null, 1, false), new MgLane("cpu", 0, 2, false))));

        // In geen enkele stand krijgt batch een GPU-node.
        var beelden = new[] { MgBeeld.Zonder(MgStatus.Onbekend, "x"), Gemeten(), Vrij(), bezet, Gemeten(new MgLane("cpu", 1, 2, false)) };
        foreach (var beeld in beelden)
        {
            foreach (var opDeNas in new[] { true, false })
            {
                var besluit = BudgetBeslisser.VoorBatch(_leeg, beeld, opDeNas);
                Assert.False(besluit.GpuVoorBatch);
                Assert.Contains(besluit.BatchNode, new[] { "cpu", "geen" });
            }
        }
    }

    [Theory]
    [InlineData("Onbekend", true, "mediaguard_niet_gemeten")]
    [InlineData("Geweigerd", true, "mediaguard_niet_gemeten")]
    [InlineData("Onbereikbaar", true, "mediaguard_niet_gemeten")]
    [InlineData("Geweigerd", false, "mediaguard_niet_gemeten")]
    [InlineData("Onbereikbaar", false, "mediaguard_niet_gemeten")]
    public void G6_MediaGuardNietGemeten_GeenBatch(string status, bool opDeNas, string reden)
    {
        var beeld = new MgBeeld(Enum.Parse<MgStatus>(status), "x", _nu, true, [new MgLane("cpu", 0, 2, false)], false, true, "emby");
        Assert.Equal(new BudgetBesluit("geen", false, reden), BudgetBeslisser.VoorBatch(_leeg, beeld, opDeNas));
    }

    [Fact]
    public void G6_OntwikkelmachineZonderMediaGuard_AlleenDeCpu() =>
        Assert.Equal(new BudgetBesluit("cpu", false, "gpu_niet_voor_batch_tot_d08"), BudgetBeslisser.VoorBatch(_leeg, MgBeeld.Zonder(MgStatus.Onbekend, "geen_route_via_hub"), opDeNas: false));

    [Fact]
    public void G6_OnbekendeCpuLane_GeenBatch()
    {
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_lanes_onbekend"), BudgetBeslisser.VoorBatch(_leeg, Gemeten()));
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_lanes_onbekend"), BudgetBeslisser.VoorBatch(_leeg, Gemeten(new MgLane("gpu", 0, 1, false))));
        Assert.Equal(new BudgetBesluit("geen", false, "mediaguard_lanes_onbekend"), BudgetBeslisser.VoorBatch(_leeg, Gemeten(new MgLane("cpu", null, 2, false))));
    }

    [Fact]
    public void G7_ConflictIsOnbekendTotDeLaneplannerHemVaststelt()
    {
        // S-G4-04: capabilities is leesbaar; de stand komt van de laneplanner (DevicesLanePlannerTests), zonder planner "onbekend".
        Assert.True(MediaGuardWitteLijst.Alle.Single(r => r.Id == "encoding.capabilities").Bruikbaar);
        var beslisser = Beslisser(GpuTopologie.SingleOther);
        Assert.Equal("onbekend", beslisser.Status(Vrij(), _nu)["conflict"]!.GetValue<string>());
        beslisser.Conflict = "conflict";
        Assert.Equal("conflict", beslisser.Status(Vrij(), _nu)["conflict"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("jellyfin", true, "gekoppeld")]
    [InlineData("emby", true, "niet_gekoppeld")]
    [InlineData("jellyfin", false, "niet_gekoppeld")]
    [InlineData(null, null, "onbekend")]
    [InlineData(null, true, "onbekend")]
    public void G8_KoppelingMetDezeServer(string? soort, bool? verbonden, string stand)
    {
        var beeld = new MgBeeld(MgStatus.Ok, "gemeten", _nu, true, [], false, verbonden, soort);
        Assert.Equal(stand, BudgetBeslisser.Koppeling(beeld));
        Assert.Equal(stand, Beslisser(GpuTopologie.SingleOther).Status(beeld, _nu)["koppeling"]!.GetValue<string>());
    }

    [Fact]
    public void G9_TranscodeTelemetrieHoortBijDevicesEnDeBeslisserMeldtAlleenAantallen()
    {
        var events = _h.Dienst<DevicesModule>().EventTypes;
        Assert.Contains("media.transcode.started", events);
        Assert.Contains("media.transcode.stopped", events);
        var budget = Beslisser(GpuTopologie.SingleOther);
        budget.Houd("o_ondoorzichtig", "gpu", _nu);
        var tekst = budget.Status(Vrij(), _nu).ToJsonString() + string.Concat(budget.Lanes(Vrij(), _nu).Select(l => l.ToJsonString()));
        Assert.DoesNotContain("o_ondoorzichtig", tekst, StringComparison.Ordinal);
        Assert.All(budget.Lanes(Vrij(), _nu), l => Assert.Null(InhoudsBewaker.EersteOvertreding(l)));
    }

    [Fact]
    public void G10_ZonderHubGeldenDeLokaleRegels()
    {
        // De beslisser hangt niet aan de Hub: geen Hub-type in de constructor, en hetzelfde beeld geeft hetzelfde besluit.
        var parameters = typeof(BudgetBeslisser).GetConstructors().SelectMany(c => c.GetParameters());
        Assert.DoesNotContain(parameters, p => p.ParameterType.Namespace?.Contains(".Core.Hub", StringComparison.Ordinal) == true);
        Assert.Equal(BudgetBeslisser.VoorBatch(_leeg, Vrij()), BudgetBeslisser.VoorBatch(_leeg, Vrij()));
    }

    [Fact]
    public void Reservering_SeekEnHervattenHoudenDezelfdeNode()
    {
        var budget = Beslisser(GpuTopologie.TwoGpu, new() { ["a310_class"] = 3, ["uhd770_class"] = 2 });
        Assert.Equal("a310_class", budget.KiesLive("sessie-a", "enc_h264_1080", Vrij(), _nu).Node);

        // Nu heeft de andere node meer ruimte, maar een seek (zelfde sleutel) houdt de node, ook na 20 minuten pauze.
        Assert.Equal(new LiveKeuze("a310_class", "reservering"), budget.KiesLive("sessie-a", "enc_h264_1080", Vrij(), _nu.AddMinutes(1)));
        Assert.Equal(new LiveKeuze("a310_class", "reservering"), budget.KiesLive("sessie-a", "enc_h264_1080", Vrij(), _nu.AddMinutes(21)));
        Assert.Equal(1, budget.Reserveringen(_nu.AddMinutes(21))["a310_class"]);

        // Na 30 minuten zonder vernieuwen is de reservering weg.
        Assert.Empty(budget.Reserveringen(_nu.AddMinutes(51)));
    }

    [Fact]
    public void Reservering_BlijftDertigMinutenEnVerlengtBijOpnieuwHouden()
    {
        var budget = new BudgetBeslisser();
        Assert.Equal(30, BudgetBeslisser.GroupPauseLaneHoldMinutes);
        budget.Houd("sessie-a", "gpu0", _nu);
        budget.Houd("sessie-b", "gpu0", _nu);
        budget.Houd("sessie-c", "cpu", _nu);
        Assert.Equal(2, budget.Reserveringen(_nu)["gpu0"]);
        Assert.Equal(1, budget.Reserveringen(_nu)["cpu"]);
        Assert.Equal(2, budget.Reserveringen(_nu.AddMinutes(30).AddTicks(-1))["gpu0"]);
        budget.Houd("sessie-a", "gpu0", _nu.AddMinutes(20));
        var later = budget.Reserveringen(_nu.AddMinutes(30));
        Assert.Equal(1, later["gpu0"]);
        Assert.False(later.ContainsKey("cpu"));
        Assert.Empty(budget.Reserveringen(_nu.AddMinutes(50)));
    }

    [Fact]
    public void Reservering_VrijgevenHaaltAlleenDieSessieWeg()
    {
        var budget = new BudgetBeslisser();
        budget.Houd("sessie-a", "gpu0", _nu);
        budget.Houd("sessie-b", "gpu0", _nu);
        budget.GeefVrij("sessie-a");
        budget.GeefVrij("bestaat-niet");
        Assert.Equal(1, budget.Reserveringen(_nu)["gpu0"]);
        budget.GeefVrij("sessie-b");
        Assert.Empty(budget.Reserveringen(_nu));
    }

    [Fact]
    public void Status_NoemtAlleenVasteWoordenEnAantallen()
    {
        var budget = Beslisser(GpuTopologie.SingleOther);
        budget.Houd("ondoorzichtige-sleutel-1", "gpu", _nu);
        var status = budget.Status(Vrij(), _nu);
        Assert.Equal(
            new[] { "topologie", "batch_node", "gpu_voor_batch", "reden", "reserveringen", "hold_minuten", "live", "koppeling", "conflict", "verzadigd" },
            status.Select(p => p.Key).ToArray());
        Assert.Equal(("cpu", false, "gpu_niet_voor_batch_tot_d08"), (status["batch_node"]!.GetValue<string>(), status["gpu_voor_batch"]!.GetValue<bool>(), status["reden"]!.GetValue<string>()));
        Assert.Equal(1, status["reserveringen"]!["gpu"]!.GetValue<int>());
        Assert.Equal(0, status["live"]!["hardware"]!.GetValue<int>());
        Assert.DoesNotContain("ondoorzichtige-sleutel-1", status.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Live_EenBronDieFaaltIsOnbekendDusBezet()
    {
        var budget = new BudgetBeslisser(new Live(null, gooi: true), null, () => GpuTopologie.SingleOther);
        Assert.Null(budget.Live);
        Assert.Equal("live_onbekend", budget.VoorBatch(Vrij(), opDeNas: true).Reden);
        Assert.Equal("live_onbekend", new BudgetBeslisser().VoorBatch(Vrij(), opDeNas: true).Reden);
    }

    [Fact]
    public void Devices_UitIsLiveOnbekend_AanTeltLopendeTranscodes()
    {
        var sessies = new Mock<ISessionManager>();
        var transcodes = new Mock<ITranscodeManager>();
        var hw = Sessie(sessies.Object, "s-hw", new TranscodingInfo { IsVideoDirect = false, HardwareAccelerationType = MediaBrowser.Model.Entities.HardwareAccelerationType.qsv });
        var sw = Sessie(sessies.Object, "s-sw", new TranscodingInfo { IsVideoDirect = false });
        var remux = Sessie(sessies.Object, "s-remux", new TranscodingInfo { IsVideoDirect = true });
        var direct = Sessie(sessies.Object, "s-direct", null);
        var gestopt = Sessie(sessies.Object, "s-gestopt", new TranscodingInfo { IsVideoDirect = false });
        sessies.SetupGet(s => s.Sessions).Returns([hw, sw, remux, direct, gestopt]);
        transcodes.Setup(t => t.GetTranscodingJob("p-hw")).Returns(new TranscodingJob(NullLogger<TranscodingJob>.Instance));
        transcodes.Setup(t => t.GetTranscodingJob("p-sw")).Returns(new TranscodingJob(NullLogger<TranscodingJob>.Instance));
        transcodes.Setup(t => t.GetTranscodingJob("p-remux")).Returns(new TranscodingJob(NullLogger<TranscodingJob>.Instance));
        transcodes.Setup(t => t.GetTranscodingJob("p-gestopt")).Returns(new TranscodingJob(NullLogger<TranscodingJob>.Instance) { HasExited = true });
        using var bron = new DevicesLiveBron(sessies.Object, transcodes.Object, _h.Schakelaars);
        foreach (var sessie in new[] { hw, sw, remux, direct, gestopt })
        {
            sessies.Raise(s => s.PlaybackStart += null, new PlaybackProgressEventArgs { PlaySessionId = "p" + sessie.Id[1..], Session = sessie });
        }

        _h.Schakelaars.Zet("devices", false);
        Assert.Null(bron.Lees());
        _h.Schakelaars.Zet("devices", true);
        Assert.Equal(new LiveBeeld(1, 1), bron.Lees());

        // Na het einde van de software-transcode is de CPU weer vrij; een sessie die de server niet meer kent valt weg.
        sessies.Raise(s => s.PlaybackStopped += null, new PlaybackStopEventArgs { PlaySessionId = "p-sw", Session = sw });
        sessies.SetupGet(s => s.Sessions).Returns([sw]);
        Assert.Equal(new LiveBeeld(0, 0), bron.Lees());
    }

    [Fact]
    public void Devices_StandaardregistratieLevertDeLiveBron()
    {
        var budget = _h.Dienst<BudgetBeslisser>();
        _h.Schakelaars.Zet("devices", false);
        Assert.Null(budget.Live);
        Assert.Equal("live_onbekend", budget.VoorBatch(Vrij(), opDeNas: true).Reden);
        _h.Schakelaars.Zet("devices", true);
        Assert.Equal(_leeg, budget.Live);
    }

    [Fact]
    public void Connector_GpuLaneItemsEnHealthCheckMetAlleenAantallen()
    {
        _h.Schakelaars.Zet("devices", true);
        Assert.Contains("gpu_lane", _h.Dienst<ConnectorService>().ItemTypes());
        var items = _h.Dienst<ConnectorService>().Items("gpu_lane", null, null, _nu)["items"]!.AsArray();
        Assert.Contains(items, i => i!["id"]!.GetValue<string>() == "cpu");
        Assert.All(items, i => Assert.Equal(["id", "observed_at", "topologie", "live", "mediaguard", "capaciteit", "stand"], i!.AsObject().Select(p => p.Key)));

        var check = Assert.Single(_h.Dienst<ConnectorService>().Health(_nu)["checks"]!.AsArray(), c => c!["name"]!.GetValue<string>() == "gpu.lanes")!;
        Assert.Equal("healthy", check["status"]!.GetValue<string>()); // Geen module met batchwerk aan: onbekend is geen probleem.
        Assert.Equal(0, check["detail"]!["live_hardware"]!.GetValue<int>());
        _h.Schakelaars.Zet("devices", false);
        _h.Schakelaars.Zet("quality", true);
        check = Assert.Single(_h.Dienst<ConnectorService>().Health(_nu)["checks"]!.AsArray(), c => c!["name"]!.GetValue<string>() == "gpu.lanes")!;
        Assert.Equal("unknown", check["status"]!.GetValue<string>());
        Assert.Null(check["detail"]!["live_hardware"]);
    }

    /// <summary>
    /// Er is geen andere ingang voor een nodekeuze: geen code buiten <c>Core/Budget</c> noemt een render-node of zet het
    /// apparaat van de server. Een module die dat wel doet laat deze test falen (de tegenproef bewijst dat de zoeker werkt).
    /// </summary>
    [Fact]
    public void GeenAndereIngang_GeenModuleKiestZelfEenNode()
    {
        var bron = Bronmap();
        Assert.Empty(NodekeuzesBuitenBeslisser(bron));

        var proef = Directory.CreateTempSubdirectory("jl-nodekeuze-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(proef, "Modules", "Eigen"));
            Directory.CreateDirectory(Path.Combine(proef, "Core", "Budget"));
            File.WriteAllText(Path.Combine(proef, "Modules", "Eigen", "Kies.cs"), "class K { void M(EncodingOptions o) { o.QsvDevice = \"/dev/dri/renderD129\"; } }");
            File.WriteAllText(Path.Combine(proef, "Core", "Budget", "Toegestaan.cs"), "// /dev/dri");
            Directory.CreateDirectory(Path.Combine(proef, "Modules", "Devices"));
            File.WriteAllText(Path.Combine(proef, "Modules", "Devices", "GpuAssistent.cs"), "// QsvDevice");
            File.WriteAllText(Path.Combine(proef, "Modules", "Devices", "Naast.cs"), "// renderD128");
            Assert.Equal(
                [Path.Combine("Modules", "Devices", "Naast.cs"), Path.Combine("Modules", "Eigen", "Kies.cs")],
                NodekeuzesBuitenBeslisser(proef).Order(StringComparer.Ordinal));
        }
        finally
        {
            Directory.Delete(proef, true);
        }
    }

    // B03-062 (F5.4.2): de GPU-assistent leest de render-nodes uit sysfs en zet na D08 het ene serverapparaat in encoding.xml.
    // Dat is geen live nodekeuze per transcode; die blijft alleen in de beslisser. S-G4-03 (BOUWPLAN F5.3.4): de laneplanner is
    // de ene plek die per transcode een node kiest (via de lanewrapper); hij leest de nodepaden ook terug uit /proc.
    // Precies deze drie bestanden, geen map.
    private static readonly string[] GpuAssistentBestanden =
        [Path.Combine("Modules", "Devices", "GpuDetectie.cs"), Path.Combine("Modules", "Devices", "GpuAssistent.cs"),
            Path.Combine("Modules", "Devices", "LanePlanner.cs")];

    private static List<string> NodekeuzesBuitenBeslisser(string bron) => Directory
        .EnumerateFiles(bron, "*.cs", SearchOption.AllDirectories)
        .Select(p => Path.GetRelativePath(bron, p))
        .Where(p => !p.StartsWith(Path.Combine("Core", "Budget") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !GpuAssistentBestanden.Contains(p, StringComparer.Ordinal)
            && !p.Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin"))
        .Where(p =>
        {
            var tekst = File.ReadAllText(Path.Combine(bron, p));
            return new[] { "/dev/dri", "renderD", "VaapiDevice", "QsvDevice", "hwaccel_device", "KiesLive(" }.Any(w => tekst.Contains(w, StringComparison.Ordinal));
        })
        .ToList();

    private static string Bronmap()
    {
        for (var map = new DirectoryInfo(AppContext.BaseDirectory); map is not null; map = map.Parent)
        {
            var kandidaat = Path.Combine(map.FullName, "plugins", "JellyLeon", "src", "Jellyfin.Plugin.JellyLeon");
            if (Directory.Exists(kandidaat))
            {
                return kandidaat;
            }
        }

        throw new DirectoryNotFoundException("De pluginbron is niet gevonden; de test draait buiten de checkout.");
    }

    private static SessionInfo Sessie(ISessionManager beheer, string id, TranscodingInfo? info) =>
        new(beheer, NullLogger.Instance) { Id = id, TranscodingInfo = info };

    private sealed class Live(LiveBeeld? beeld, bool gooi = false) : ILiveBron
    {
        public LiveBeeld? Lees() => gooi ? throw new InvalidOperationException("meetfout") : beeld;
    }
}
