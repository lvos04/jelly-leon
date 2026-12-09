using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// De planner zoals hij nu is (B03-018, stand na ronde 3; ADR-0035): de regels, de leesfoutonderbreker, de cgroup-marge,
/// de sessiebron, de standaardwerker (er is geen werker) en de beheerroute <c>GET /media/v1/planner</c>. Sinds S-G1-36
/// ook de ene wachtrij, het uitvoeren van hooguit één zware taak, de grensmeting met stoppen, de noodstop en "onbekend op
/// de NAS" (beide met een nagebootste bron), de onderbreker uit werkerfouten, de achterstand en <c>POST /media/v1/planner/nu</c>.
/// </summary>
public sealed class PlannerTests : IDisposable
{
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private static readonly DateTimeOffset _nacht = new(2026, 11, 11, 23, 30, 0, TimeSpan.Zero);
    // De testmappen zijn geen alleen-lezen mount; Quality levert alleen dan scans (S-G3-01, getoetst in QualityFundamentTests).
    private readonly Harnas _h = new(extraDiensten: d => d.AddSingleton(sp => new QualityModule(
        sp.GetRequiredService<Jellyfin.Plugin.JellyLeon.Core.Storage.JlPaths>(), sp.GetRequiredService<Jellyfin.Plugin.JellyLeon.Core.Secrets.SecretStore>(),
        sp.GetRequiredService<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>(), sp.GetRequiredService<Jellyfin.Plugin.JellyLeon.Core.Connector.IMediaMappen>())
    {
        Mount = _ => MountCheck.Uitkomst.AlleenLezen,
    }));
    private readonly StilleKlok _klok = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Een stand waarin alles in orde is: 's nachts, niemand kijkt al 11 minuten, MediaGuard gemeten en vrij.</summary>
    private static PlannerStand InOrde() => new(
        _nacht,
        new TimeOnly(23, 30),
        0,
        0,
        _nacht.AddMinutes(-11),
        MgStatus.Ok,
        false,
        new BudgetBesluit("cpu", false, "gpu_niet_voor_batch_tot_d08"),
        MountCheck.Uitkomst.AlleenLezen,
        true,
        false,
        2L * 1024 * 1024 * 1024);

    private static PlannerStand Verstoor(string reden) => reden switch
    {
        "leesfouten" => InOrde() with { LeesfoutenOpen = true },
        "media_schrijfbaar" => InOrde() with { Media = MountCheck.Uitkomst.Schrijfbaar },
        "media_onbekend" => InOrde() with { Media = MountCheck.Uitkomst.Onbekend },
        "mediaguard_gepauzeerd" => InOrde() with { MediaGuardGepauzeerd = true },
        "mediaguard_geweigerd" => InOrde() with { MediaGuard = MgStatus.Geweigerd },
        "mediaguard_onbereikbaar" => InOrde() with { MediaGuard = MgStatus.Onbereikbaar },
        "mediaguard_onbekend" => InOrde() with { MediaGuard = MgStatus.Onbekend },
        "software_transcode" => InOrde() with { SoftwareTranscodes = 1 },
        "actieve_sessie" => InOrde() with { Sessies = 1 },
        "wacht_na_kijken" => InOrde() with { RustSinds = _nacht.AddMinutes(-9) },
        "werker_niet_beschikbaar" => InOrde() with { WerkerKlaar = false },
        "mediaguard_lanes_onbekend" => InOrde() with { Budget = new BudgetBesluit("geen", false, "mediaguard_lanes_onbekend") },
        "mediaguard_cpu_bezig" => InOrde() with { Budget = new BudgetBesluit("geen", false, "mediaguard_cpu_bezig") },
        "buiten_venster" => InOrde() with { LokaleTijd = new TimeOnly(12, 0) },
        "mediaguard_noodstop" => InOrde() with { MediaGuardNoodstop = true },
        _ => throw new ArgumentOutOfRangeException(nameof(reden), reden, "onbekende reden in de test"),
    };

    [Fact]
    public void Regels_AllesInOrde_ZwaarEnLichtMogen()
    {
        // Tegenproef voor alle tests hieronder: zonder verstoring is het besluit "vrij".
        var besluit = PlannerRegels.Beslis(InOrde());
        Assert.True(besluit.Zwaar);
        Assert.True(besluit.Licht);
        Assert.Equal("vrij", besluit.Reden);
        Assert.Empty(besluit.Redenen);
    }

    [Fact]
    public void Regels_ZonderWerker_GeenZwaarWerkWelLicht()
    {
        var besluit = PlannerRegels.Beslis(InOrde() with { WerkerKlaar = false });
        Assert.False(besluit.Zwaar);
        Assert.True(besluit.Licht);
        Assert.Equal("werker_niet_beschikbaar", besluit.Reden);
        Assert.Equal(["werker_niet_beschikbaar"], besluit.Redenen);
        Assert.False(PlannerRegels.Mag(besluit, Kostenklasse.Zwaar));

        // Ook een beheerder die "nu analyseren" vraagt, krijgt zonder werker niets.
        Assert.False(PlannerRegels.Beslis(InOrde() with { WerkerKlaar = false }, beheerderNu: true).Zwaar);
    }

    [Theory]
    [InlineData("leesfouten")]
    [InlineData("media_schrijfbaar")]
    [InlineData("media_onbekend")]
    [InlineData("mediaguard_gepauzeerd")]
    [InlineData("mediaguard_geweigerd")]
    [InlineData("mediaguard_onbereikbaar")]
    [InlineData("mediaguard_onbekend")]
    [InlineData("software_transcode")]
    [InlineData("actieve_sessie")]
    [InlineData("wacht_na_kijken")]
    [InlineData("mediaguard_noodstop")]
    public void Regels_StilstandVoorAlBatchwerk(string reden)
    {
        var besluit = PlannerRegels.Beslis(Verstoor(reden));
        Assert.False(besluit.Zwaar);
        Assert.False(besluit.Licht);
        Assert.Equal(reden, besluit.Reden);
        Assert.Equal([reden], besluit.Redenen);
        Assert.True(PlannerRegels.Mag(besluit, Kostenklasse.Geen));
        Assert.False(PlannerRegels.Mag(besluit, Kostenklasse.CpuLicht));
    }

    [Theory]
    [InlineData("werker_niet_beschikbaar")]
    [InlineData("mediaguard_lanes_onbekend")]
    [InlineData("mediaguard_cpu_bezig")]
    [InlineData("buiten_venster")]
    public void Regels_AlleenZwaarWerkStaatStil(string reden)
    {
        var besluit = PlannerRegels.Beslis(Verstoor(reden));
        Assert.False(besluit.Zwaar);
        Assert.True(besluit.Licht);
        Assert.Equal([reden], besluit.Redenen);
        Assert.True(PlannerRegels.Mag(besluit, Kostenklasse.CpuLicht));
    }

    [Fact]
    public void Regels_OnbekendIsNooitInOrde_AlleRedenenTellen()
    {
        var stand = InOrde() with
        {
            MediaGuard = MgStatus.Onbekend,
            Media = MountCheck.Uitkomst.Onbekend,
            WerkerKlaar = false,
            CgroupMargeBytes = null,
            LokaleTijd = new TimeOnly(12, 0),
        };
        var besluit = PlannerRegels.Beslis(stand);
        Assert.False(besluit.Zwaar);
        Assert.False(besluit.Licht);
        Assert.Equal(["media_onbekend", "mediaguard_onbekend", "werker_niet_beschikbaar", "buiten_venster"], besluit.Redenen);
        Assert.Equal("media_onbekend", besluit.Reden);
    }

    [Fact]
    public void Regels_HervatPasNaTienMinutenZonderKijken()
    {
        Assert.Equal(10, PlannerRegels.HervatNaMinuten);
        var bijna = InOrde() with { RustSinds = _nacht - TimeSpan.FromMinutes(10) + TimeSpan.FromTicks(1) };
        Assert.Equal(["wacht_na_kijken"], PlannerRegels.Beslis(bijna).Redenen);
        Assert.True(PlannerRegels.Beslis(InOrde() with { RustSinds = _nacht.AddMinutes(-10) }).Zwaar);
    }

    [Fact]
    public void Regels_NachtvensterVan23Tot7UurLokaleTijd()
    {
        Assert.False(PlannerRegels.InVenster(new TimeOnly(22, 59, 59)));
        Assert.True(PlannerRegels.InVenster(new TimeOnly(23, 0)));
        Assert.True(PlannerRegels.InVenster(new TimeOnly(0, 0)));
        Assert.True(PlannerRegels.InVenster(new TimeOnly(6, 59, 59)));
        Assert.False(PlannerRegels.InVenster(new TimeOnly(7, 0)));
    }

    [Fact]
    public void Regels_BeheerderNu_AlleenMetGenoegMargeEnZonderSoftwareTranscode()
    {
        var kijkt = InOrde() with { Sessies = 1, LokaleTijd = new TimeOnly(12, 0) };
        Assert.Equal(["actieve_sessie", "buiten_venster"], PlannerRegels.Beslis(kijkt).Redenen);
        Assert.Equal(["marge_onbekend"], PlannerRegels.Beslis(kijkt with { CgroupMargeBytes = null }, beheerderNu: true).Redenen);
        Assert.Equal(["marge_te_klein"], PlannerRegels.Beslis(kijkt with { CgroupMargeBytes = PlannerRegels.BeheerMargeBytes - 1 }, beheerderNu: true).Redenen);

        var genoeg = PlannerRegels.Beslis(kijkt with { CgroupMargeBytes = PlannerRegels.BeheerMargeBytes }, beheerderNu: true);
        Assert.True(genoeg.Zwaar);
        Assert.Equal("beheerder_nu", genoeg.Reden);

        var software = PlannerRegels.Beslis(kijkt with { CgroupMargeBytes = PlannerRegels.BeheerMargeBytes, SoftwareTranscodes = 1 }, beheerderNu: true);
        Assert.False(software.Zwaar);
        Assert.Equal(["software_transcode"], software.Redenen);
    }

    [Fact]
    public void Regels_DezelfdeStandGeeftAltijdHetzelfdeBesluit()
    {
        var stand = Verstoor("mediaguard_cpu_bezig");
        var een = PlannerRegels.Beslis(stand);
        var twee = PlannerRegels.Beslis(stand);
        Assert.Equal((een.Zwaar, een.Licht, een.Reden), (twee.Zwaar, twee.Licht, twee.Reden));
        Assert.Equal(een.Redenen, twee.Redenen);
    }

    [Fact]
    public void Regels_KostenklassenEnGrenzen()
    {
        Assert.Equal(Kostenklasse.Geen, PlannerRegels.Kosten("quality.inventory"));
        Assert.Equal(Kostenklasse.CpuLicht, PlannerRegels.Kosten("rec.rebuild"));
        Assert.Equal(Kostenklasse.CpuLicht, PlannerRegels.Kosten("segments.align"));
        Assert.Equal(Kostenklasse.Zwaar, PlannerRegels.Kosten("quality.scan"));
        Assert.Equal(Kostenklasse.Zwaar, PlannerRegels.Kosten("onbekend.type"));
        Assert.Equal(1, PlannerRegels.MaxZwareTaken);
        Assert.Equal(2, PlannerRegels.MaxThreads);
        Assert.Equal(1024L * 1024 * 1024, PlannerRegels.MaxBatchBytes);
        Assert.Equal(5, PlannerRegels.PauzeBinnenSeconden);
        Assert.Equal(1024L * 1024 * 1024, PlannerRegels.BeheerMargeBytes);
    }

    [Fact]
    public void LeesfoutBreker_SlaatAanBijDrieVerschillendeBestanden()
    {
        Assert.Equal(3, LeesfoutBreker.Drempel);
        Assert.Equal(60, LeesfoutBreker.VensterMinuten);
        var breker = new LeesfoutBreker();
        Assert.False(breker.Meld("bestand-a", _nacht));
        Assert.False(breker.Meld("bestand-a", _nacht.AddMinutes(1)));
        Assert.False(breker.Meld("bestand-a", _nacht.AddMinutes(2)));
        Assert.False(breker.Meld("bestand-b", _nacht.AddMinutes(3)));
        Assert.False(breker.Open);
        Assert.Equal(2, breker.Status()["bestanden"]!.GetValue<int>());

        Assert.True(breker.Meld("bestand-c", _nacht.AddMinutes(4)));
        Assert.True(breker.Open);
        Assert.False(breker.Meld("bestand-d", _nacht.AddMinutes(5)));
        var status = breker.Status();
        Assert.True(status["open"]!.GetValue<bool>());
        Assert.Equal(3, status["bestanden"]!.GetValue<int>());
        Assert.Equal("2026-11-11T23:34:00Z", status["open_sinds"]!.GetValue<string>());
        Assert.DoesNotContain("bestand-", status.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void LeesfoutBreker_TeltAlleenFoutenBinnenHetUur()
    {
        var breker = new LeesfoutBreker();
        breker.Meld("bestand-a", _nacht);
        breker.Meld("bestand-b", _nacht.AddMinutes(30));
        Assert.False(breker.Meld("bestand-c", _nacht.AddMinutes(60).AddTicks(1)));
        Assert.False(breker.Open);

        var grens = new LeesfoutBreker();
        grens.Meld("bestand-a", _nacht);
        grens.Meld("bestand-b", _nacht.AddMinutes(30));
        Assert.True(grens.Meld("bestand-c", _nacht.AddMinutes(60)));
    }

    [Fact]
    public void LeesfoutBreker_BlijftOpenTotEenBeheerderHerstelt()
    {
        var breker = new LeesfoutBreker();
        breker.Meld("bestand-a", _nacht);
        breker.Meld("bestand-b", _nacht);
        breker.Meld("bestand-c", _nacht);
        Assert.True(breker.Open);
        Assert.False(breker.Meld("bestand-e", _nacht.AddDays(2)));
        Assert.True(breker.Open);

        breker.Herstel();
        Assert.False(breker.Open);
        Assert.Equal(0, breker.Status()["bestanden"]!.GetValue<int>());
        Assert.Null(breker.Status()["open_sinds"]);
        Assert.False(breker.Meld("bestand-a", _nacht.AddDays(2)));
    }

    [Fact]
    public void LeesfoutBreker_MeldtEenEventZonderPadOfSleutel()
    {
        var breker = _h.Dienst<LeesfoutBreker>();
        breker.Meld("vingerafdruk-1", _h.Klok.Nu);
        breker.Meld("vingerafdruk-2", _h.Klok.Nu);
        breker.Meld("vingerafdruk-3", _h.Klok.Nu);
        var events = _h.Dienst<global::Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 10).Events;
        var ev = Assert.Single(events, e => e!["event_type"]!.GetValue<string>() == "media.storage.read_failed");
        Assert.Equal(3, ev!["payload"]!["files"]!.GetValue<int>());
        Assert.True(ev["payload"]!["breaker"]!.GetValue<bool>());
        Assert.DoesNotContain("vingerafdruk-", ev.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CgroupMarge_GrensMinGebruikMetTerugvalOpMemAvailable()
    {
        var map = Directory.CreateTempSubdirectory("jl-cgroup-").FullName;
        try
        {
            var meminfo = Path.Combine(map, "meminfo");
            Assert.Null(CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(meminfo, "MemTotal:       8000 kB\nMemAvailable:   2048 kB\n");
            Assert.Equal(2048L * 1024, CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(Path.Combine(map, "memory.max"), "max\n");
            File.WriteAllText(Path.Combine(map, "memory.current"), "100\n");
            Assert.Equal(2048L * 1024, CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(Path.Combine(map, "memory.max"), "3000\n");
            Assert.Equal(2900L, CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(Path.Combine(map, "memory.current"), "5000\n");
            Assert.Equal(0L, CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(Path.Combine(map, "memory.max"), "onleesbaar\n");
            Assert.Null(CgroupMarge.Lees(map, meminfo));

            File.WriteAllText(Path.Combine(map, "memory.max"), "max\n");
            File.WriteAllText(meminfo, "MemTotal:       8000 kB\n");
            Assert.Null(CgroupMarge.Lees(map, meminfo));
        }
        finally
        {
            Directory.Delete(map, true);
        }
    }

    [Theory]
    [InlineData(true, false, null, true)]
    [InlineData(true, false, "", true)]
    [InlineData(true, false, "none", true)]
    [InlineData(true, false, "qsv", false)]
    [InlineData(true, true, null, false)]
    [InlineData(false, false, null, false)]
    public void ServerSessies_HerkentSoftwareTranscode(bool transcode, bool videoDirect, string? hardware, bool software) =>
        Assert.Equal(software, ServerSessies.IsSoftware(transcode, videoDirect, hardware));

    [Fact]
    public async Task ServerSessies_TeltAlleenAfspelendeSessies()
    {
        var beheer = new Mock<ISessionManager>();
        await using var stil = new SessionInfo(beheer.Object, NullLogger.Instance);
        await using var direct = new SessionInfo(beheer.Object, NullLogger.Instance) { NowPlayingItem = new BaseItemDto() };
        await using var software = new SessionInfo(beheer.Object, NullLogger.Instance)
        {
            NowPlayingItem = new BaseItemDto(),
            TranscodingInfo = new TranscodingInfo { IsVideoDirect = false, HardwareAccelerationType = HardwareAccelerationType.none },
        };
        await using var hardware = new SessionInfo(beheer.Object, NullLogger.Instance)
        {
            NowPlayingItem = new BaseItemDto(),
            TranscodingInfo = new TranscodingInfo { IsVideoDirect = false, HardwareAccelerationType = HardwareAccelerationType.qsv },
        };
        beheer.SetupGet(s => s.Sessions).Returns([stil, direct, software, hardware]);
        using var bron = new ServerSessies(beheer.Object);
        Assert.Equal(new SessieBeeld(3, 1), bron.Lees());
    }

    [Fact]
    public void ServerSessies_GeeftStartEnStopDoorTotDispose()
    {
        var beheer = new Mock<ISessionManager>();
        using var bron = new ServerSessies(beheer.Object);
        var (gestart, gestopt) = (0, 0);
        bron.Gestart += (_, _) => gestart++;
        bron.Gestopt += (_, _) => gestopt++;
        beheer.Raise(s => s.PlaybackStart += null, new PlaybackProgressEventArgs());
        beheer.Raise(s => s.PlaybackStopped += null, new PlaybackStopEventArgs());
        Assert.Equal((1, 1), (gestart, gestopt));

        bron.Dispose();
        beheer.Raise(s => s.PlaybackStart += null, new PlaybackProgressEventArgs());
        Assert.Equal((1, 1), (gestart, gestopt));
    }

    [Fact]
    public async Task GeenWerker_IsNooitKlaarEnDoetNiets()
    {
        var werker = new GeenWerker();
        Assert.False(werker.Klaar);
        Assert.Equal("afwezig", werker.Stand);
        Assert.Equal("werker_niet_beschikbaar", werker.Reden);
        Assert.Null(werker.PauzeBevestigdOp);
        Assert.False(await werker.PauzeerAsync(Ct));
        Assert.False(await werker.HervatAsync(Ct));
    }

    [Fact]
    public void BatchPlanner_StandaardregistratieHeeftDeBewakerZonderWerkerEnStaatStil()
    {
        Assert.IsType<WerkerBewaker>(_h.Dienst<IWerker>());
        var planner = _h.Dienst<BatchPlanner>();
        Assert.False(planner.Mag(Kostenklasse.Zwaar));
        Assert.False(planner.Mag(Kostenklasse.Zwaar, beheerderNu: true));
        Assert.True(planner.Mag(Kostenklasse.Geen));

        var status = planner.Status();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", JsonNode.Parse(status.ToJsonString())));
        Assert.False(status["zwaar_toegestaan"]!.GetValue<bool>());
        Assert.Contains("werker_niet_beschikbaar", status["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal("afwezig", status["werker"]!.GetValue<string>());
        Assert.Equal("geen_module_met_jobs", status["werker_reden"]!.GetValue<string>());
        Assert.Equal("onbekend", status["mediaguard"]!.GetValue<string>());
        // De topologie volgt de render-nodes van deze machine (geen vaste waarde); Devices staat uit, dus live is onbekend.
        Assert.Equal(BudgetBeslisser.Naam(_h.Dienst<BudgetBeslisser>().Topologie), status["budget"]!["topologie"]!.GetValue<string>());
        Assert.Equal("geen", status["budget"]!["batch_node"]!.GetValue<string>());
        Assert.Equal("live_onbekend", status["budget"]!["reden"]!.GetValue<string>());
    }

    [Fact]
    public void BatchPlanner_ZonderWerkerStartNietsEnSeintAlleenPauze()
    {
        var werker = new TelWerker();
        var sessies = new NepSessieBron();
        using var planner = Planner(werker, sessies);
        for (var i = 0; i < 5; i++)
        {
            planner.Tik();
        }

        Assert.Equal(0, werker.Hervat);
        Assert.Equal(5, werker.Pauzeer);
        Assert.False(planner.Status()["zwaar_toegestaan"]!.GetValue<bool>());
    }

    [Fact]
    public void BatchPlanner_MislukteMeting_SeintPauzeEnNooitHervat()
    {
        // Fail-closed (R-TECH-1, R-VEILIG-1): een ronde die niet kan meten is "niet beslist". Ook een werker die klaar is,
        // krijgt dan het pauzesein en nooit een hervat-sein.
        var werker = new TelWerker { Klaar = true };
        var sessies = new NepSessieBron { Fout = new IOException("meting mislukt") };
        using var planner = Planner(werker, sessies);
        planner.Tik();
        _klok.Nu = _klok.Nu.AddSeconds(BatchPlanner.TikSeconden);
        planner.Tik();

        Assert.Equal(0, werker.Hervat);
        Assert.Equal(2, werker.Pauzeer);

        // Het moment van het eerste pauzeverzoek blijft staan; een volgende mislukte ronde verschuift het niet.
        sessies.Fout = null;
        Assert.Equal("2026-11-11T10:00:00.000Z", planner.Status()["pauze_gevraagd_op"]!.GetValue<string>());
    }

    [Fact]
    public void BatchPlanner_ZonderMediamappen_IsDeMediamapOnbekend()
    {
        // Geen enkele mediamap is geen bewijs van "alleen lezen" (R-TECH-2): onbekend is nooit in orde.
        Assert.Empty(_h.Media.Paden());
        using var planner = Planner(new TelWerker { Klaar = true }, new NepSessieBron());
        Assert.Equal(MountCheck.Uitkomst.Onbekend, planner.Meet().Media);
        var status = planner.Status();
        Assert.Equal("onbekend", status["media_mount"]!.GetValue<string>());
        Assert.Contains("media_onbekend", status["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
    }

    [Theory]
    [InlineData("\"reachable\":false,", false, false, true)]
    [InlineData("", false, null, true)]
    [InlineData("\"reachable\":true,", true, true, true)]
    [InlineData("\"reachable\":true,", false, true, false)]
    public async Task BatchPlanner_EncoderNietBereikbaarOfLaneGepauzeerd_TeltAlsGepauzeerd(string bereikbaar, bool lanePauze, bool? encoderBereikbaar, bool verwacht)
    {
        // R-TECH-2: MediaGuard is gemeten (ok), maar de encoder is niet aantoonbaar bereikbaar of een lane staat stil.
        var app = "{\"encoder\":{" + bereikbaar + "\"lanes\":[{\"lane\":\"cpu\",\"running\":0,\"slots\":2,\"paused\":" + (lanePauze ? "true" : "false") + "}]}}";
        using var mg = new MediaGuardClient(new VasteMediaGuard(app), _klok);
        await mg.VerversAsync(Ct);
        Assert.Equal((MgStatus.Ok, encoderBereikbaar), (mg.Beeld.Status, mg.Beeld.EncoderBereikbaar));
        Assert.False(mg.Beeld.KijkpauzeActief);

        using var planner = Planner(new TelWerker { Klaar = true }, new NepSessieBron(), mg);
        Assert.Equal(verwacht, planner.Meet().MediaGuardGepauzeerd);
        var status = planner.Status();
        Assert.Equal("ok", status["mediaguard"]!.GetValue<string>());
        Assert.Equal(verwacht, status["redenen"]!.AsArray().Select(r => r!.GetValue<string>()).Contains("mediaguard_gepauzeerd"));
    }

    [Fact]
    public async Task BatchPlanner_PauzeertMeteenBijElkeKijksessie()
    {
        var werker = new TelWerker();
        var sessies = new NepSessieBron();
        using var planner = Planner(werker, sessies);
        await planner.StartAsync(Ct);
        Assert.Equal(TimeSpan.FromSeconds(BatchPlanner.TikSeconden), _klok.Periode);
        try
        {
            _klok.Nu = _klok.Nu.AddMinutes(1);
            sessies.Start();
            Assert.Equal(1, werker.Pauzeer);
            var status = planner.Status();
            Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", JsonNode.Parse(status.ToJsonString())));
            Assert.Equal("2026-11-11T10:01:00.000Z", status["laatste_sessiestart"]!.GetValue<string>());
            Assert.Equal("2026-11-11T10:01:00.000Z", status["pauze_gevraagd_op"]!.GetValue<string>());
            Assert.Equal("2026-11-11T10:01:00Z", status["rust_sinds"]!.GetValue<string>());

            // Zolang er gekeken wordt, schuift de rusttijd mee; na het stoppen begint hij te lopen.
            sessies.Beeld = new SessieBeeld(1, 0);
            _klok.Nu = _klok.Nu.AddMinutes(5);
            Assert.Equal("2026-11-11T10:06:00Z", planner.Status()["rust_sinds"]!.GetValue<string>());
            Assert.Contains("actieve_sessie", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
            sessies.Beeld = new SessieBeeld(0, 0);
            _klok.Nu = _klok.Nu.AddMinutes(1);
            sessies.Stop();
            _klok.Nu = _klok.Nu.AddMinutes(1);
            Assert.Equal("2026-11-11T10:07:00Z", planner.Status()["rust_sinds"]!.GetValue<string>());
        }
        finally
        {
            await planner.StopAsync(Ct);
        }

        // Na het stoppen luistert de planner niet meer naar sessies.
        sessies.Start();
        Assert.Equal(1, werker.Pauzeer);
        Assert.Equal(0, werker.Hervat);
    }

    [Fact]
    public async Task Route_PlannerStatus_AlleenVoorEenBeheerder()
    {
        var spec = RouteTable.Zoek("planner.status");
        Assert.Equal(("GET", "/media/v1/planner", JlAuth.SessieBeheerder, JlIdem.Geen), (spec.Methode, spec.Pad, spec.Auth, spec.Idempotentie));
        Assert.Single(RouteTable.Alle, r => r.Pad == "/media/v1/planner");

        var ok = await _h.Roep("planner.status");
        Assert.Equal(200, ok.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", ok.Json));
        Assert.False(ok.Json!["zwaar_toegestaan"]!.GetValue<bool>());

        _h.Sessies.Wie = null;
        var anoniem = await _h.Roep("planner.status");
        Assert.Equal(401, anoniem.Status);
        Assert.Equal("unauthorized", anoniem.Code);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Fout", anoniem.Json));

        // Een Hub-token is geen beheerdersbewijs voor /media/v1 (R-VEILIG-2): de Hub is gekoppeld en het token is geldig
        // (tegenproef op een Hub-route), toch geeft het zonder sessie 401 en met een gewone sessie 403.
        _h.Koppel();
        Assert.Equal(200, (await _h.RoepHub("connector.health", _h.Hub.Token(_h.Klok.Nu, "admin"))).Status);
        var hubZonderSessie = await _h.Roep("planner.status", kop: ["Authorization: Bearer " + _h.Hub.Token(_h.Klok.Nu, "admin")]);
        Assert.Equal((401, "unauthorized"), (hubZonderSessie.Status, hubZonderSessie.Code));
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Fout", hubZonderSessie.Json));

        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);
        var hubMetGewoneSessie = await _h.Roep("planner.status", kop: ["Authorization: Bearer " + _h.Hub.Token(_h.Klok.Nu, "admin")]);
        Assert.Equal((403, "forbidden", "admin_required"), (hubMetGewoneSessie.Status, hubMetGewoneSessie.Code, hubMetGewoneSessie.Reden));
        Assert.DoesNotContain("zwaar_toegestaan", hubMetGewoneSessie.Json!.ToJsonString(), StringComparison.Ordinal);

        var gewoon = await _h.Roep("planner.status");
        Assert.Equal(403, gewoon.Status);
        Assert.Equal(("forbidden", "admin_required"), (gewoon.Code, gewoon.Reden));
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Fout", gewoon.Json));
        Assert.DoesNotContain("zwaar_toegestaan", gewoon.Json!.ToJsonString(), StringComparison.Ordinal);

        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, true);
        var kind = await _h.Roep("planner.status");
        Assert.Equal(403, kind.Status);
        Assert.Equal("kid_profile", kind.Reden);
    }

    private BatchPlanner Planner(IWerker werker, ISessieBron sessies, MediaGuardClient? mediaGuard = null, BatchWachtrij? rij = null, LeesfoutBreker? breker = null) => new(
        sessies,
        mediaGuard ?? _h.Dienst<MediaGuardClient>(),
        _h.Media,
        werker,
        breker ?? new LeesfoutBreker(),
        new BudgetBeslisser(new VasteLive()),
        rij ?? new BatchWachtrij(_h.Dienst<ModuleRegistry>()),
        _h.Schakelaars,
        _klok,
        NullLogger<BatchPlanner>.Instance);

    [Fact]
    public void Regels_GrenzenVanAlHetBatchwerk()
    {
        // "Twee threads" is twee kernen tegelijk aan het rekenen (CPU-tijd per seconde), met 0,2 meetmarge.
        Assert.Null(PlannerRegels.Overschrijding(null, 0, 19, "idle", 2));
        Assert.Null(PlannerRegels.Overschrijding(2.2, PlannerRegels.MaxBatchBytes, 19, "idle", 2));
        Assert.Equal("threads_boven_grens", PlannerRegels.Overschrijding(2.21, 0, 19, "idle", 2));
        Assert.Equal("threads_boven_grens", PlannerRegels.Overschrijding(3.0, 0, 19, "idle", 2));
        Assert.Equal("geheugen_boven_grens", PlannerRegels.Overschrijding(1.0, PlannerRegels.MaxBatchBytes + 1, 19, "idle", 2));
        Assert.Equal("grenzen_niet_gezet", PlannerRegels.Overschrijding(1.0, 0, 0, "idle", 2));
        Assert.Equal("grenzen_niet_gezet", PlannerRegels.Overschrijding(1.0, 0, 19, "best_effort", 2));
        Assert.Equal("grenzen_niet_gezet", PlannerRegels.Overschrijding(1.0, 0, 19, "idle", 3));
    }

    [Fact]
    public void Regels_OnbekendOpDeNasStaatStil_AlleenEenGemarkeerdeOntwikkelmachineNiet()
    {
        Assert.True(PlannerRegels.OpDeNas(_ => null));
        Assert.True(PlannerRegels.OpDeNas(_ => "0"));
        Assert.True(PlannerRegels.OpDeNas(_ => "ja"));
        Assert.False(PlannerRegels.OpDeNas(n => n == PlannerRegels.OntwikkelVlag ? "1" : null));

        var onbekend = Verstoor("mediaguard_onbekend");
        Assert.True(onbekend.OpDeNas);
        Assert.Equal(["mediaguard_onbekend"], PlannerRegels.Beslis(onbekend).Redenen);
        Assert.True(PlannerRegels.Beslis(onbekend with { OpDeNas = false }).Zwaar);

        // Geweigerd en onbereikbaar blijven overal stilstand, ook op een ontwikkelmachine.
        Assert.Equal(["mediaguard_geweigerd"], PlannerRegels.Beslis(Verstoor("mediaguard_geweigerd") with { OpDeNas = false }).Redenen);
        Assert.Equal(["mediaguard_onbereikbaar"], PlannerRegels.Beslis(Verstoor("mediaguard_onbereikbaar") with { OpDeNas = false }).Redenen);
    }

    [Fact]
    public void Regels_EenVensterbeleidUitDeConfiguratie()
    {
        Assert.Equal(PlannerVenster.Standaard, PlannerVenster.Uit(null));
        Assert.Equal(PlannerVenster.Standaard, PlannerVenster.Uit(new PlannerOptions()));
        Assert.Equal(PlannerVenster.Standaard, PlannerVenster.Uit(new PlannerOptions { WindowStartHour = 24 }));
        Assert.Equal(PlannerVenster.Standaard, PlannerVenster.Uit(new PlannerOptions { WindowEndHour = -1 }));
        var dag = PlannerVenster.Uit(new PlannerOptions { WindowStartHour = 9, WindowEndHour = 17 });
        Assert.Equal("09:00-17:00", dag.Tekst);
        Assert.True(dag.Bevat(new TimeOnly(9, 0)));
        Assert.False(dag.Bevat(new TimeOnly(17, 0)));
        Assert.True(new PlannerVenster(3, 3, true).Bevat(new TimeOnly(12, 0)));

        var stand = InOrde() with { Venster = dag };
        Assert.Equal(["buiten_venster"], PlannerRegels.Beslis(stand).Redenen);
        Assert.True(PlannerRegels.Beslis(stand with { Venster = dag with { AlleenVenster = false } }).Zwaar);

        // Het venster schakelt nooit de kijkpauze uit.
        var heleDag = stand with { Venster = new PlannerVenster(0, 0, false), Sessies = 1 };
        Assert.Equal(["actieve_sessie"], PlannerRegels.Beslis(heleDag).Redenen);
    }

    [Fact]
    public void Wachtrij_EenRijVoorAlleModules_HoogstePrioriteitEerst()
    {
        var (rij, _) = TweeModules();
        Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv"));
        Assert.True(rij.Voeg("nep", NepBatchModule.Job, 5, "/media/b.mkv"));
        Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 5, "/media/c.mkv"));
        Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv"));
        Assert.Equal(3, rij.Aantal);

        // Alleen het eigen zware jobtype van een actieve module, met een absoluut pad.
        Assert.False(rij.Voeg("nep", QualityModule.ScanJob, 0, "/media/x.mkv"));
        Assert.False(rij.Voeg("quality", "quality.inventory", 0, "/media/x.mkv"));
        Assert.False(rij.Voeg("quality", QualityModule.ScanJob, 0, "media/x.mkv"));
        Assert.False(rij.Voeg("onbekend", QualityModule.ScanJob, 0, "/media/x.mkv"));

        var volgorde = new List<string>();
        while (rij.ProbeerNeem(out var taak))
        {
            volgorde.Add(taak!.Bron);
        }

        Assert.Equal(["/media/b.mkv", "/media/c.mkv", "/media/a.mkv"], volgorde);
    }

    [Fact]
    public void Wachtrij_HeeftEenGrensEnLaatTakenVanEenUitgezetteModuleVallen()
    {
        var (rij, schakelaars) = TweeModules();
        for (var i = 0; i < BatchWachtrij.Max; i++)
        {
            Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/" + i));
        }

        Assert.False(rij.Voeg("nep", NepBatchModule.Job, 0, "/media/een-te-veel"));
        Assert.Equal(BatchWachtrij.Max, rij.Aantal);

        schakelaars.Zet("quality", false);
        Assert.False(rij.ProbeerNeem(out _));
        Assert.Equal(0, rij.Aantal);

        // De kenmerkendienst vraagt via de afnemer; zonder actieve module met die afnemer komt er niets in de rij.
        Assert.False(rij.VraagAan("/media/f.mkv", "F4"));
        Assert.True(rij.VraagAan("/media/f.mkv", "F6"));
        Assert.True(rij.ProbeerNeem(out var taak));
        Assert.Equal(("nep", NepBatchModule.Job, "F6"), (taak!.Module, taak.JobType, taak.Afnemer));
    }

    [Fact]
    public void QualityModule_LevertEenScanPerVideobestand()
    {
        var map = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(Path.Combine(map, "serie", "s01"));
        File.WriteAllText(Path.Combine(map, "film.MKV"), "x");
        File.WriteAllText(Path.Combine(map, "serie", "s01", "e01.mp4"), "x");
        File.WriteAllText(Path.Combine(map, "serie", "poster.jpg"), "x");
        var taken = _h.Dienst<QualityModule>().BatchTaken([map, Path.Combine(_h.Map, "weg")]).ToList();
        Assert.Equal(
            [Path.Combine(map, "film.MKV"), Path.Combine(map, "serie", "s01", "e01.mp4")],
            taken.Select(t => t.Bron));
        Assert.All(taken, t => Assert.Equal((QualityModule.ScanJob, 0), (t.JobType, t.Prioriteit)));
    }

    [Fact]
    public void BatchPlanner_TweeZwareTakenVanTweeModulesNooitTegelijk()
    {
        var (rij, _) = TweeModules();
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false); // op de NAS houdt mg_auth_missing F6 tegen
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        rij.Voeg("nep", NepBatchModule.Job, 0, "/media/b.mkv");
        for (var i = 0; i < 5; i++)
        {
            planner.Tik();
        }

        Assert.Single(werker.Verzoeken);
        Assert.Equal(1, werker.MeesteTegelijk);
        Assert.Equal("quality", planner.Status()["wachtrij"]!["lopend"]!["module"]!.GetValue<string>());

        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 30.0 } });
        planner.Tik();
        planner.Tik();
        Assert.Equal(2, werker.Verzoeken.Count);
        Assert.Equal(1, werker.MeesteTegelijk);
        Assert.Equal(("bestandspas", "/media/b.mkv", "F6"), werker.Laatste());
    }

    [Fact]
    public void BatchPlanner_TekstTaakStuurtAlleenTaakEnBron_EnGeeftHetResultaatAanDeModule()
    {
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("subtitles", true);
        var module = _h.Dienst<SubtitlesModule>();
        var rij = new BatchWachtrij(new ModuleRegistry([module], schakelaars));
        var pad = Path.Combine(_h.Map, "film.srt");
        File.WriteAllText(pad, "1\n00:00:01,000 --> 00:00:02,000\nHallo\n");
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false);
        rij.Voeg("subtitles", SubtitlesModule.InventarisJob, 0, pad);
        for (var i = 0; i < 3; i++)
        {
            planner.Tik();
        }

        var verzoek = Assert.Single(werker.Verzoeken);
        Assert.Equal(["taak", "bron"], verzoek.Select(k => k.Key));
        Assert.Equal((SubtitlesModule.InventarisJob, pad), (verzoek["taak"]!.GetValue<string>(), verzoek["bron"]!.GetValue<string>()));

        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["cues"] = 1, ["taal"] = "nl", ["zekerheid"] = 0.97, ["nl_aandeel"] = 1.0 } });
        planner.Tik();
        planner.Tik();
        Assert.DoesNotContain(pad, module.BatchTaken([_h.Map]).Select(t => t.Bron));
    }

    [Fact]
    public void BatchPlanner_SyncStuurtVideoEnOndertitel_EnGeeftDeUitkomstAanDeModule()
    {
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("subtitles", true);
        var module = _h.Dienst<SubtitlesModule>();
        var rij = new BatchWachtrij(new ModuleRegistry([module], schakelaars));
        var video = Path.Combine(_h.Map, "film.mkv");
        var pad = Path.Combine(_h.Map, "film.nl.srt");
        File.WriteAllText(video, "video");
        File.WriteAllText(pad, "1\n00:00:01,000 --> 00:00:02,000\nHallo\n");
        Assert.Contains(module.BatchTaken([_h.Map]), t => t.JobType == SubtitlesModule.SyncJob && t.Bron == pad);
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false);
        Assert.True(rij.Voeg("subtitles", SubtitlesModule.SyncJob, 0, pad));
        for (var i = 0; i < 3; i++)
        {
            planner.Tik();
        }

        var verzoek = Assert.Single(werker.Verzoeken);
        Assert.Equal(new JsonObject { ["taak"] = SubtitlesModule.SyncJob, ["bron"] = video, ["ondertitel"] = pad }.ToJsonString(), verzoek.ToJsonString());

        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["uitkomst"] = "andere_versie", ["reden"] = "vensters_wijken_af", ["rest_ms"] = 900 } });
        planner.Tik();
        planner.Tik();
        Assert.DoesNotContain(module.BatchTaken([_h.Map]), t => t.JobType == SubtitlesModule.SyncJob);
    }

    [Fact]
    public void BatchPlanner_Vertaaltaak_VoertDeModuleZelfUit_DeWerkerKrijgtNietsEnGeenGeheim()
    {
        // S-P5-104 (ADR-0053): subtitle.translate loopt via de ene planner (vensters, rustbudget, pauze), maar nooit via de werker.
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("subtitles", true);
        var module = _h.Dienst<SubtitlesModule>();
        var rij = new BatchWachtrij(new ModuleRegistry([module], schakelaars));
        var pad = Path.Combine(_h.Map, "film.en.srt");
        File.WriteAllText(pad, "1\n00:00:01,000 --> 00:00:02,000\nHello\n");
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false);
        var id = module.PlanVertaling(Guid.NewGuid(), pad, "nl");
        Assert.True(rij.Voeg("subtitles", SubtitlesModule.VertaalJob, 1, pad));
        Assert.False(rij.VraagAan(pad, "F3")); // de kenmerkendienst kiest nooit de vertaaltaak
        for (var i = 0; i < 4; i++)
        {
            planner.Tik();
        }

        // De module leest de bron asynchroon; wacht tot de taak is afgerond.
        Assert.True(SpinWait.SpinUntil(() => module.VertalingVan(id)!.Taak != "ingepland", TimeSpan.FromSeconds(10)));
        Assert.Empty(werker.Verzoeken);
        Assert.Equal(0, rij.Aantal);
        var vertaling = module.VertalingVan(id)!;
        Assert.Equal(("mislukt", "concept", 0), (vertaling.Taak, vertaling.Status, vertaling.Revisie)); // vertalen staat standaard uit: geen gesimuleerd succes
        Assert.StartsWith("capability_unavailable", vertaling.Reden, StringComparison.Ordinal);
    }

    [Fact]
    public void BatchPlanner_KijksessieStoptEenZelfUitgevoerdeTaak_EnZetHaarTerugInDeWachtrij()
    {
        // B3 (audit N5): regel G6a geldt ook voor een taak die de module zelf uitvoert (subtitle.translate): de kijksessie annuleert
        // haar (geen volgende batch naar de motor) en de taak komt opnieuw in de wachtrij, niet als mislukt.
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("nep", true);
        var module = new ZelfModule();
        var rij = new BatchWachtrij(new ModuleRegistry([module], schakelaars));
        var sessies = new NepSessieBron();
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, sessies: sessies, opDeNas: false);
        Assert.True(rij.Voeg("nep", NepBatchModule.Job, 1, "/media/nep.mkv"));
        planner.Tik();
        Assert.True(module.Gestart.Wait(TimeSpan.FromSeconds(10), Ct));
        Assert.Equal(0, rij.Aantal);

        sessies.Start();

        Assert.True(SpinWait.SpinUntil(() => rij.Aantal == 1, TimeSpan.FromSeconds(10)));
        Assert.True(module.Geannuleerd);
        Assert.Empty(werker.Verzoeken);
    }

    [Fact]
    public void BatchPlanner_BeeldpasStuurtAlleenDeVasteVormMetStaartbegin()
    {
        var (rij, _) = TweeModules();
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false); // op de NAS houdt mg_auth_missing F6 nog tegen

        // Een beeldpas vraagt een staartbegin; elk ander jobtype weigert er een (S-G2-44).
        Assert.False(rij.Voeg("nep", BatchTaak.BeeldJob, 0, "/media/a.mkv"));
        Assert.False(rij.Voeg("nep", BatchTaak.BeeldJob, 0, "/media/a.mkv", -1));
        Assert.False(rij.Voeg("nep", BatchTaak.BeeldJob, 0, "/media/a.mkv", double.NaN));
        Assert.False(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv", 10));
        Assert.False(rij.Voeg("quality", BatchTaak.BeeldJob, 0, "/media/a.mkv", 10)); // niet het jobtype van die module
        Assert.False(rij.Voeg("nep", BatchTaak.StaartJob, 0, "/media/a.mkv"));
        Assert.True(rij.VraagBeeldAan("/media/a.mkv", 1122.0, BatchTaak.BeeldJob));
        planner.Tik();
        var verzoek = Assert.Single(werker.Verzoeken);
        Assert.Equal("""{"taak":"beeldpas","bron":"/media/a.mkv","van_s":1122,"fase":"vensters"}""", verzoek.ToJsonString());
    }

    [Fact]
    public void BatchPlanner_SlaatEenBestandDatMediaGuardEncodeertOver_EnPaktHetLaterAlsnog()
    {
        var (rij, _) = TweeModules();
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false);
        var mg = _h.Dienst<MediaGuardClient>();
        mg.ZetBeeld(VrijBeeld() with { InEncode = [MediaGuardClient.BestandSleutel("/data/media/a.mkv")] });
        Assert.True(rij.Voeg("nep", NepBatchModule.Job, 5, "/media/a.mkv"));
        Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/b.mkv"));

        planner.Tik();
        Assert.Equal("/media/b.mkv", Assert.Single(werker.Verzoeken)["bron"]!.GetValue<string>());
        Assert.Equal(1, planner.Status()["mediaguard_in_encode"]!.GetValue<int>());

        // MediaGuard is klaar met het bestand: nu mag de analyse het lezen.
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 3.0 } });
        mg.ZetBeeld(VrijBeeld() with { InEncode = [] });
        planner.Tik();
        planner.Tik();
        Assert.Equal(("bestandspas", "/media/a.mkv", "F6"), werker.Laatste());
    }

    [Fact]
    public void BatchPlanner_OpDeNasHoudtMgAuthMissingF6Tegen_EnDeNoodstopAlHetWerk()
    {
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("quality", true);
        schakelaars.Zet("segments", true);
        var rij = new BatchWachtrij(new ModuleRegistry([_h.Dienst<QualityModule>(), _h.Dienst<SegmentsModule>()], schakelaars));
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij); // op de NAS
        Assert.True(rij.Voeg("segments", BatchTaak.StaartJob, 0, "/media/a.mkv", 1122.0));
        Assert.True(rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/b.mkv"));

        foreach (var job in new[] { "segments.audio", BatchTaak.StaartJob, BatchTaak.BeeldJob, "segments.align", "segments.classify" })
        {
            Assert.Equal("mg_auth_missing", planner.Reden(job));
        }

        Assert.Null(planner.Reden(QualityModule.ScanJob));
        planner.Tik();
        Assert.Equal("/media/b.mkv", Assert.Single(werker.Verzoeken)["bron"]!.GetValue<string>());

        // De taaktypen van F6 met hun schatting per codecklasse, binnen de grenzen, en wat ze tegenhoudt.
        var status = planner.Status();
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "Planner", JsonNode.Parse(status.ToJsonString())));
        var taken = status["taaktypen"]!.AsArray().Select(t => t!.AsObject()).Where(t => t["module"]!.GetValue<string>() == "segments").ToList();
        Assert.Equal(["segments.audio", BatchTaak.StaartJob, BatchTaak.BeeldJob, "segments.align", "segments.classify"], taken.Select(t => t["jobtype"]!.GetValue<string>()));
        Assert.All(taken, t => Assert.Equal(("segments", "mg_auth_missing", "schatting", -1), (t["module"]!.GetValue<string>(), t["tegengehouden"]!.GetValue<string>(), t["soort"]!.GetValue<string>(), t["prioriteit"]!.GetValue<int>())));
        Assert.All(_h.Dienst<SegmentsModule>().Kosten, k => Assert.Null(PlannerRegels.KostenAfwijking(k)));

        // De noodstop van MediaGuard houdt ook het werk van andere modules tegen.
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 3.0 } });
        _h.Dienst<MediaGuardClient>().ZetBeeld(VrijBeeld() with { Noodstop = true });
        Assert.Equal("mediaguard_noodstop", planner.Reden(QualityModule.ScanJob));
        Assert.False(planner.Mag("segments.align"));
    }

    [Fact]
    public void Scenezoeker_PlaybackStartPauzeertDeIndexbouw()
    {
        // B03-008 (S-G4-49): de scèneindex is licht werk van de ene planner; een kijksessie zet hem meteen stil.
        Assert.Equal(Kostenklasse.CpuLicht, PlannerRegels.Kosten(SceneZoeker.Job));
        _h.Schakelaars.Zet("subtitles", true);
        var film = new MediaBrowser.Controller.Entities.Movies.Movie { Id = Guid.NewGuid(), Name = "Film", Path = Path.Combine(_h.Map, "film.mkv"), RunTimeTicks = TimeSpan.FromMinutes(5).Ticks };
        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<MediaBrowser.Controller.Entities.InternalItemsQuery>())).Returns([film]);
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.IsAny<MediaBrowser.Controller.Persistence.MediaStreamQuery>())).Returns([]);
        var sessies = new NepSessieBron();
        var rij = new BatchWachtrij(new ModuleRegistry([], _h.Schakelaars));
        using var planner = Vrij(new RijWerker(), rij, sessies: sessies);
        var zoeker = _h.Dienst<SceneZoeker>();
        Assert.True(planner.Mag(SceneZoeker.Job));

        sessies.Beeld = new(1, 0);
        sessies.Start();

        Assert.False(planner.Mag(SceneZoeker.Job));
        Assert.Equal("actieve_sessie", planner.Reden(SceneZoeker.Job));
        Assert.Equal((0, true), zoeker.Bouw(() => planner.Mag(SceneZoeker.Job), Ct));
        Assert.Null(_h.Dienst<SubtitlesModule>().SceneAantal(film.Id));

        // Na het kijken eerst de wachttijd van tien minuten; daarna indexeert de bouw het item (zonder ondertitelspoor: 0 cues).
        sessies.Beeld = new(0, 0);
        sessies.Stop();
        Assert.Equal("wacht_na_kijken", planner.Reden(SceneZoeker.Job));
        Assert.Equal((0, true), zoeker.Bouw(() => planner.Mag(SceneZoeker.Job), Ct));
        _klok.Nu = _klok.Nu.AddMinutes(PlannerRegels.HervatNaMinuten + 1);
        Assert.Equal((1, false), zoeker.Bouw(() => planner.Mag(SceneZoeker.Job), Ct));
        Assert.Equal(0, _h.Dienst<SubtitlesModule>().SceneAantal(film.Id));
    }

    [Fact]
    public void BatchPlanner_DeBeeldpasLooptInTweeFasen_StaartDanVensters()
    {
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("segments", true);
        var rij = new BatchWachtrij(new ModuleRegistry([_h.Dienst<SegmentsModule>()], schakelaars));
        var werker = new RijWerker();
        using var planner = Vrij(werker, rij, opDeNas: false);
        Assert.False(rij.Voeg("segments", BatchTaak.StaartJob, 0, "/media/a.mkv")); // zonder staartbegin
        Assert.True(rij.Voeg("segments", BatchTaak.StaartJob, 0, "/media/a.mkv", 1122.0));

        planner.Tik();
        Assert.Equal("""{"taak":"beeldpas","bron":"/media/a.mkv","van_s":1122,"fase":"staart"}""", Assert.Single(werker.Verzoeken).ToJsonString());
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 2.0 } });
        planner.Tik();
        planner.Tik();
        Assert.Equal(2, werker.Verzoeken.Count);
        Assert.Equal("""{"taak":"beeldpas","bron":"/media/a.mkv","van_s":1122,"fase":"vensters"}""", werker.Verzoeken[1].ToJsonString());
    }

    [Theory]
    [InlineData(3, "h264_1080p", 100L * 1024 * 1024, "threads")]
    [InlineData(0, "h264_1080p", 100L * 1024 * 1024, "threads")]
    [InlineData(2, "h264_1080p", (200L * 1024 * 1024) + 1, "geheugen")]
    [InlineData(2, "hevc10_4k", 768L * 1024 * 1024, null)]
    [InlineData(2, "hevc10_4k", (768L * 1024 * 1024) + 1, "geheugen")]
    public void BatchWachtrij_WeigertEenTaakBovenDeKostengrens(int threads, string codec, long geheugen, string? afwijking)
    {
        var kosten = new TaakKosten(NepBatchModule.Job, threads, -1, [new(codec, geheugen, 0.5)]);
        Assert.Equal(afwijking, PlannerRegels.KostenAfwijking(kosten));
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("nep", true);
        var rij = new BatchWachtrij(new ModuleRegistry([new NepBatchModule { Kosten = [kosten] }], schakelaars));
        Assert.Equal(afwijking is null, rij.Voeg("nep", NepBatchModule.Job, 0, "/media/a.mkv"));
    }

    [Theory]
    [InlineData(6.0, 1000L, 19, "idle", 2, "threads_boven_grens")]
    [InlineData(2.0, 1024L * 1024 * 1024 + 1, 19, "idle", 2, "geheugen_boven_grens")]
    [InlineData(2.0, 1000L, 10, "idle", 2, "grenzen_niet_gezet")]
    [InlineData(4.0, 1024L * 1024 * 1024, 19, "idle", 2, null)]
    public void BatchPlanner_TaakBovenDeGrensWordtGestopt(double cpuNaTweeSeconden, long rss, int nice, string ionice, int affiniteit, string? reden)
    {
        var werker = new RijWerker();
        var breker = new LeesfoutBreker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij, breker);
        var meldingen = new List<string?>();
        rij.Afgerond += (_, _, fout) => meldingen.Add(fout);
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        werker.Meting = Meting(0, 100, rss, nice, ionice, affiniteit);
        planner.Tik();
        Assert.Single(werker.Verzoeken);
        werker.Meting = Meting(cpuNaTweeSeconden, 102, rss, nice, ionice, affiniteit);
        planner.Tik();

        var wachtrij = planner.Status()["wachtrij"]!;
        if (reden is null)
        {
            // Tegenproef: precies twee kernen en precies 1 GiB is binnen de grens.
            Assert.Equal(0, werker.Afgebroken);
            Assert.Equal(2.0, wachtrij["meting"]!["kernen_bezig"]!.GetValue<double>());
            return;
        }

        Assert.Equal(1, werker.Afgebroken);
        Assert.Equal(reden, wachtrij["laatste_afbraak"]!.GetValue<string>());
        Assert.Equal(1, wachtrij["afgebroken"]!.GetValue<int>());

        // De afgebroken taak eindigt met een fout van de tool: geen leesfout, en niet opnieuw in de rij.
        werker.Rond(new JsonObject { ["fout"] = "media_read_failed", ["sleutel"] = new string('a', 64) });
        Assert.Null(planner.Status()["wachtrij"]!["lopend"]);
        Assert.Equal(0, rij.Aantal);
        Assert.Equal(0, breker.Status()["bestanden"]!.GetValue<int>());
        // Ook een door de planner gestopte pas wordt gemeld, zodat de module het item op "niet te controleren" zet.
        Assert.Equal(["worker_failed"], meldingen);
    }

    [Fact]
    public void BatchPlanner_LeesfoutenUitDeWerkerOpenenDeOnderbreker_DecodeerfoutenNiet()
    {
        var werker = new RijWerker();
        var breker = new LeesfoutBreker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij, breker);
        for (var i = 0; i < 4; i++)
        {
            rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/" + i + ".mkv");
        }

        planner.Tik();
        werker.Rond(new JsonObject { ["fout"] = "media_decode_failed", ["reden"] = "decodeerfout", ["sleutel"] = new string('0', 64) });
        for (var i = 1; i <= 3; i++)
        {
            planner.Tik();
            werker.Rond(new JsonObject { ["fout"] = "media_read_failed", ["sleutel"] = new string((char)('0' + i), 64) });
        }

        Assert.True(breker.Open);
        Assert.Equal(3, breker.Status()["bestanden"]!.GetValue<int>());
        var pauzes = werker.Pauzeer;
        planner.Tik();
        Assert.Equal(4, werker.Verzoeken.Count);
        Assert.True(werker.Pauzeer > pauzes);
        Assert.Contains("leesfouten", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal("media_read_failed", planner.Status()["wachtrij"]!["laatste_fout"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(null, "geen_antwoord")]
    [InlineData("media_changed", "media_changed")]
    [InlineData("/media/films/titel.mkv", "onbekend")] // nooit een pad of vrije tekst naar de beheerroute
    public void BatchPlanner_LaatsteFoutIsAlleenEenVastWoord(string? code, string woord) =>
        Assert.Equal(woord, BatchPlanner.FoutWoord(code));

    [Fact]
    public void BatchPlanner_WerkerOpPauzeZetDeTaakTerug_AchterstandIsEenSchatting()
    {
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij);
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/b.mkv");
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/c.mkv");
        var achterstand = planner.Status()["achterstand"]!.AsArray().Single()!;
        Assert.Equal(("quality", 3, "schatting"), (achterstand["module"]!.GetValue<string>(), achterstand["wachtend"]!.GetValue<int>(), achterstand["soort"]!.GetValue<string>()));
        Assert.Null(achterstand["seconden"]);

        planner.Tik();
        werker.Rond(new JsonObject { ["fout"] = "worker_unavailable" });
        Assert.Equal(3, rij.Aantal);

        planner.Tik();
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 40.0 } });
        var na = planner.Status();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", JsonNode.Parse(na.ToJsonString())));
        Assert.Equal(80, na["achterstand"]![0]!["seconden"]!.GetValue<long>());
        Assert.Equal(1, na["wachtrij"]!["klaar"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(true, "Onbekend", null, "mediaguard_onbekend")]
    [InlineData(false, "Onbekend", null, null)]
    [InlineData(false, "Ok", true, "mediaguard_noodstop")]
    [InlineData(true, "Ok", false, null)]
    [InlineData(true, "Geweigerd", null, "mediaguard_geweigerd")]
    [InlineData(false, "Geweigerd", null, "mediaguard_geweigerd")]
    [InlineData(true, "Onbereikbaar", null, "mediaguard_onbereikbaar")]
    [InlineData(false, "Onbereikbaar", null, "mediaguard_onbereikbaar")]
    public void BatchPlanner_OnbekendOpDeNasOfNoodstop_StartGeenBatch(bool opDeNas, string mgStatus, bool? noodstop, string? reden)
    {
        var status = Enum.Parse<MgStatus>(mgStatus);
        // Nagebootste bron: het beeld van de viewerclient wordt gezet zoals een meting het zou geven.
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        var mg = _h.Dienst<MediaGuardClient>();
        using var planner = Vrij(werker, rij, opDeNas: opDeNas);
        mg.ZetBeeld(status == MgStatus.Ok ? VrijBeeld() with { Noodstop = noodstop } : MgBeeld.Zonder(status, "geen_route_via_hub", _klok.Nu));
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        planner.Tik();
        if (reden is null)
        {
            Assert.Single(werker.Verzoeken);
            return;
        }

        Assert.Empty(werker.Verzoeken);
        Assert.Equal(1, werker.Pauzeer);
        Assert.Contains(reden, planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        var fout = Assert.Throws<JlException>(() => planner.NuAnalyseren());
        Assert.Equal((409, "conflict", reden), (fout.Status, fout.Code, fout.Details!["reason"]!.GetValue<string>()));
        Assert.Empty(werker.Verzoeken);
    }

    /// <summary>
    /// Budget G6 (S-G1-38): de gesimuleerde MediaGuard meldt de GPU-lane (in two_gpu de A310) bezet. Welk bestand hij
    /// encodeert is onbekend, dus start de planner 0 batchtaken, ook niet via planner.nu. Komt de lane vrij, dan wel.
    /// </summary>
    [Fact]
    public void BatchPlanner_G6_MediaGuardOpDeGpuLane_NulBatchtaken()
    {
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        var mg = _h.Dienst<MediaGuardClient>();
        using var planner = Vrij(werker, rij);
        mg.ZetBeeld(VrijBeeld() with { Lanes = [new MgLane("gpu", 1, 1, false), new MgLane("cpu", 0, 2, false)] });
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        planner.Tik();
        Assert.Empty(werker.Verzoeken);
        Assert.Contains("mediaguard_bestand_onbekend", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal("geen", planner.Status()["budget"]!["batch_node"]!.GetValue<string>());
        var fout = Assert.Throws<JlException>(() => planner.NuAnalyseren());
        Assert.Equal((409, "mediaguard_bestand_onbekend"), (fout.Status, fout.Details!["reason"]!.GetValue<string>()));
        Assert.Empty(werker.Verzoeken);

        mg.ZetBeeld(VrijBeeld() with { Lanes = [new MgLane("gpu", 0, 1, false), new MgLane("cpu", 0, 2, false)] });
        planner.Tik();
        Assert.Single(werker.Verzoeken);
    }

    /// <summary>
    /// ADR-0034 punt 9 met de echte viewerclient uit de registratie: zonder weg naar MediaGuard meet hij "onbekend"
    /// (<c>geen_route_via_hub</c>) en start de planner op de NAS geen batch, ook niet via planner.nu.
    /// </summary>
    [Fact]
    public async Task BatchPlanner_DeStandaardViewerclientZonderWegNaarMediaGuard_GeenBatch()
    {
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        var mg = _h.Dienst<MediaGuardClient>();
        Assert.IsType<GeenMediaGuardVervoer>(_h.Dienst<IMediaGuardVervoer>());
        using var planner = Vrij(werker, rij);
        await mg.VerversAsync(TestContext.Current.CancellationToken);
        Assert.Equal((MgStatus.Onbekend, "geen_route_via_hub"), (mg.Beeld.Status, mg.Beeld.Reden));
        Assert.Empty(mg.Aanroepen);

        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        planner.Tik();

        Assert.Empty(werker.Verzoeken);
        Assert.Contains("mediaguard_onbekend", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal("geen", BudgetBeslisser.VoorBatch(new LiveBeeld(0, 0), mg.Beeld).BatchNode);
        var fout = Assert.Throws<JlException>(() => planner.NuAnalyseren());
        Assert.Equal((409, "mediaguard_onbekend"), (fout.Status, fout.Details!["reason"]!.GetValue<string>()));
        Assert.Empty(werker.Verzoeken);
    }

    [Fact]
    public void BatchPlanner_KijkpauzeIsNietUitTeZetten_GeenInstellingOfRoute()
    {
        // Geen instelling van de planner of de plugin noemt de pauze; geen route buiten status en "nu".
        foreach (var type in new[] { typeof(PlannerOptions), typeof(PluginConfiguration) })
        {
            Assert.DoesNotContain(type.GetProperties(), p => p.Name.Contains("Pauze", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Pause", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(["planner.nu", "planner.status"], RouteTable.Alle.Where(r => r.Pad.StartsWith("/media/v1/planner", StringComparison.Ordinal)).Select(r => r.Id).Order(StringComparer.Ordinal));

        // Met elk venster, ook "altijd en overal", pauzeert een kijksessie meteen een lopende taak.
        foreach (var opties in new[] { new PlannerOptions(), new PlannerOptions { WindowOnly = false }, new PlannerOptions { WindowStartHour = 0, WindowEndHour = 0, WindowOnly = false } })
        {
            _h.Schakelaars.Planner = opties;
            var werker = new RijWerker();
            var sessies = new NepSessieBron();
            var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
            using var planner = Vrij(werker, rij, sessies: sessies);
            rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
            planner.Tik();
            Assert.Single(werker.Verzoeken);
            var pauzes = werker.Pauzeer;
            sessies.Start();
            Assert.Equal(pauzes + 1, werker.Pauzeer);
            sessies.Beeld = new SessieBeeld(1, 0);
            planner.Tik();
            Assert.Equal(pauzes + 2, werker.Pauzeer);
        }
    }

    [Fact]
    public void BatchPlanner_BeheerderNu_AlleenMetMarge_TijdensCpuTranscodeGeweigerd()
    {
        var werker = new RijWerker();
        var sessies = new NepSessieBron { Beeld = new SessieBeeld(1, 1) };
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        var map = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(map);
        File.WriteAllText(Path.Combine(map, "a.mkv"), "x");
        File.WriteAllText(Path.Combine(map, "b.mkv"), "x");
        _h.Media.Mappen.Add(map);
        var marge = PlannerRegels.BeheerMargeBytes;
        using var planner = Vrij(werker, rij, sessies: sessies, marge: () => marge);

        // Tijdens een software-transcode: 409 met de reden, geen taak, geen vlag.
        var fout = Assert.Throws<JlException>(() => planner.NuAnalyseren());
        Assert.Equal((409, "software_transcode"), (fout.Status, fout.Details!["reason"]!.GetValue<string>()));
        Assert.Empty(werker.Verzoeken);
        Assert.False(planner.Status()["wachtrij"]!["beheerder_nu"]!.GetValue<bool>());

        // Zonder transcode en met genoeg marge: de wachtrij vult zich uit de modules en de eerste taak start, ook bij een kijksessie.
        sessies.Beeld = new SessieBeeld(1, 0);
        var status = planner.NuAnalyseren();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", JsonNode.Parse(status.ToJsonString())));
        Assert.True(status["wachtrij"]!["beheerder_nu"]!.GetValue<bool>());
        Assert.Single(werker.Verzoeken);
        var pauzes = werker.Pauzeer;
        sessies.Start();
        Assert.Equal(pauzes, werker.Pauzeer);

        // Zakt de marge onder 1 GiB, dan pauzeert de volgende sessie of tik alsnog.
        marge = PlannerRegels.BeheerMargeBytes - 1;
        sessies.Start();
        Assert.Equal(pauzes + 1, werker.Pauzeer);

        // De vlag geldt tot de wachtrij leeg is.
        marge = PlannerRegels.BeheerMargeBytes;
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 1.0 } });
        planner.Tik();
        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 1.0 } });
        planner.Tik();
        Assert.Equal(2, werker.Verzoeken.Count);
        Assert.False(planner.Status()["wachtrij"]!["beheerder_nu"]!.GetValue<bool>());
        Assert.Contains("actieve_sessie", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
    }

    [Fact]
    public async Task Route_PlannerNu_AlleenVoorEenBeheerderMetSleutel_ZonderWerker409()
    {
        var spec = RouteTable.Zoek("planner.nu");
        Assert.Equal(("POST", "/media/v1/planner/nu", JlAuth.SessieBeheerder, JlIdem.Verplicht), (spec.Methode, spec.Pad, spec.Auth, spec.Idempotentie));

        var geweigerd = await _h.Roep("planner.nu", kop: ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal((409, "conflict"), (geweigerd.Status, geweigerd.Code));
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Fout", geweigerd.Json));

        var zonderSleutel = await _h.Roep("planner.nu");
        Assert.Equal(400, zonderSleutel.Status);

        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);
        var gewoon = await _h.Roep("planner.nu", kop: ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal((403, "forbidden"), (gewoon.Status, gewoon.Code));

        _h.Sessies.Wie = null;
        Assert.Equal(401, (await _h.Roep("planner.nu", kop: ["Idempotency-Key: " + Guid.NewGuid()])).Status);
    }

    [Fact]
    public void BatchPlanner_VensterUitDeConfiguratieInDeStatus()
    {
        _h.Schakelaars.Planner = new PlannerOptions { WindowStartHour = 1, WindowEndHour = 2 };
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij);
        rij.Voeg("quality", QualityModule.ScanJob, 0, "/media/a.mkv");
        planner.Tik();
        Assert.Empty(werker.Verzoeken);
        var status = planner.Status();
        Assert.Equal("01:00-02:00", status["grenzen"]!["venster"]!.GetValue<string>());
        Assert.False(status["nachtvenster"]!.GetValue<bool>());
        Assert.Equal(["buiten_venster"], status["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
    }

    private static readonly string[] _qualityZwaar = ["quality.structure", "quality.sample", "quality.full_pass", "quality.verify", "quality.readback"];

    private IReadOnlyList<TaakKosten> QualityKosten() => ((ITaakKosten)_h.Dienst<QualityModule>()).Kosten;

    /// <summary>S-G3-02 (B03-053): de zeven jobtypes met een kostenklasse en een schatting per codec en resolutie, binnen de grenzen.</summary>
    [Fact]
    public void Quality_ZevenJobtypesBijDePlanner_MetKostenPerCodecEnResolutie()
    {
        var module = _h.Dienst<QualityModule>();
        string[] zeven = ["quality.inventory", "quality.structure", "quality.sample", "quality.full_pass", "quality.dialogue_contrast", "quality.verify", "quality.readback"];
        Assert.Equal(zeven.Order(StringComparer.Ordinal), QualityKosten().Select(k => k.JobType).Order(StringComparer.Ordinal));
        Assert.Equal([QualityModule.ScanJob, .. zeven], module.JobTypes); // quality.scan blijft; de eerste zware blijft quality.scan voor VraagAan

        Assert.All(QualityKosten(), k =>
        {
            Assert.Null(PlannerRegels.KostenAfwijking(k));
            Assert.Equal(["h264_1080p", "hevc10_4k"], k.PerCodec.Select(c => c.Codecklasse));
            Assert.True(k.PerCodec[1].GeheugenBytes >= k.PerCodec[0].GeheugenBytes && k.PerCodec[1].CpuSPerMediaS >= k.PerCodec[0].CpuSPerMediaS);
        });
        Assert.Equal(Kostenklasse.Geen, PlannerRegels.Kosten("quality.inventory"));
        Assert.Equal(Kostenklasse.CpuLicht, PlannerRegels.Kosten("quality.dialogue_contrast"));
        Assert.All(_qualityZwaar, j => Assert.Equal(Kostenklasse.Zwaar, PlannerRegels.Kosten(j)));

        // Een bijna-zwaar jobtype met een schatting boven de grens wordt geweigerd (negatief).
        var teGroot = new TaakKosten("quality.sample", 2, 0, [new("hevc10_4k", PlannerRegels.Max4kBytes + 1, 1.0)]);
        Assert.Equal("geheugen", PlannerRegels.KostenAfwijking(teGroot));

        // De wachtrij neemt de zware jobtypes aan; inventory (kost niets) en dialogue_contrast (licht, in het serverproces) niet.
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        _h.Schakelaars.Zet("quality", true);
        Assert.All(_qualityZwaar, j => Assert.True(rij.Voeg("quality", j, 0, "/media/" + j + ".mkv")));
        Assert.False(rij.Voeg("quality", "quality.inventory", 0, "/media/a.mkv"));
        Assert.False(rij.Voeg("quality", "quality.dialogue_contrast", 0, "/media/a.mkv"));

        // Ze staan in de taaktypen van de planner (schema Planner), zonder iets wat ze tegenhoudt.
        var werker = new RijWerker();
        using var planner = Vrij(werker, new BatchWachtrij(_h.Dienst<ModuleRegistry>()));
        var status = planner.Status();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Planner", JsonNode.Parse(status.ToJsonString())));
        var taken = status["taaktypen"]!.AsArray().Select(t => t!.AsObject()).Where(t => t["module"]!.GetValue<string>() == "quality").ToList();
        Assert.Equal(7, taken.Count);
        Assert.All(taken, t => Assert.Null(t["tegengehouden"]));
    }

    [Fact]
    public void Quality_VolgordeVanVoorrang_GoedkopeNiveausEerstEnReadbackVoorop()
    {
        var kosten = QualityKosten().ToDictionary(k => k.JobType);
        Assert.True(kosten["quality.structure"].Prioriteit > kosten["quality.full_pass"].Prioriteit);
        Assert.True(kosten["quality.sample"].Prioriteit > kosten["quality.full_pass"].Prioriteit);
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        _h.Schakelaars.Zet("quality", true);
        foreach (var job in new[] { "quality.full_pass", "quality.verify", "quality.sample", "quality.structure", "quality.readback" })
        {
            Assert.True(rij.Voeg("quality", job, kosten[job].Prioriteit, "/media/" + job + ".mkv"));
        }

        var volgorde = new List<string>();
        while (rij.ProbeerNeem(out var taak))
        {
            volgorde.Add(taak!.JobType);
        }

        // Gelijke prioriteit: de oudste eerst (sample vóór structure).
        Assert.Equal(["quality.readback", "quality.sample", "quality.structure", "quality.verify", "quality.full_pass"], volgorde);
    }

    [Fact]
    public void Quality_VolledigeControle_WordtBijPlaybackStartGepauzeerdEnAfgebroken_EnHetzelfdeBrokKomtTerug()
    {
        // S-G3-12 negatief (c): een brok van niveau 2 blijft niet 10 min gepauzeerd staan; na het pauzesein volgt afbreken
        // (geen achterblijvend ffmpeg-proces) en later hetzelfde brok vanaf het checkpoint. Geen uitkomst naar de module.
        var werker = new RijWerker();
        var sessies = new NepSessieBron();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij, sessies: sessies);
        var uitkomsten = 0;
        rij.Afgerond += (_, _, _) => uitkomsten++;
        Assert.False(rij.Voeg("quality", "quality.sample", 2, "/media/a.mkv", 600)); // alleen niveau 2 en de beeldpas krijgen een begin
        Assert.True(rij.Voeg("quality", "quality.full_pass", 3, "/media/b.mkv", 600));
        planner.Tik();
        var verzoek = Assert.Single(werker.Verzoeken);
        Assert.Equal(("kwaliteit", "2", 600.0, 4), (verzoek["taak"]!.GetValue<string>(), verzoek["niveau"]!.GetValue<string>(), verzoek["van_s"]!.GetValue<double>(), verzoek.Count));

        var pauzes = werker.Pauzeer;
        sessies.Start();
        Assert.Equal((pauzes + 1, 1), (werker.Pauzeer, werker.Afgebroken));
        var status = planner.Status();
        var pauze = DateTimeOffset.Parse(status["pauze_gevraagd_op"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange((pauze - _klok.Nu).TotalSeconds, -PlannerRegels.PauzeBinnenSeconden, 0);

        werker.Rond(new JsonObject { ["fout"] = "media_decode_failed", ["reden"] = "tool_gestopt" });
        Assert.Equal(0, uitkomsten);
        Assert.True(rij.ProbeerNeem(out var terug));
        Assert.Equal(("quality.full_pass", "/media/b.mkv", 600.0), (terug!.JobType, terug.Bron, terug.Van));
    }

    [Fact]
    public void Quality_SteekproefBijPlaybackStart_WordtAlleenGepauzeerd()
    {
        var werker = new RijWerker();
        var sessies = new NepSessieBron();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij, sessies: sessies);
        Assert.True(rij.Voeg("quality", "quality.sample", 2, "/media/a.mkv"));
        planner.Tik();
        Assert.Single(werker.Verzoeken);
        Assert.Equal(3, werker.Verzoeken[0].Count); // niveau 1,5 zonder van_s

        sessies.Start();

        Assert.Equal(0, werker.Afgebroken);
    }

    [Fact]
    public void Quality_PauzeBinnenVijfSecondenNaPlaybackStart_EnHervatPasNaTienMinutenRust()
    {
        var werker = new RijWerker();
        var sessies = new NepSessieBron();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        using var planner = Vrij(werker, rij, sessies: sessies);
        Assert.True(rij.Voeg("quality", "quality.structure", 2, "/media/a.mkv"));
        Assert.True(rij.Voeg("quality", "quality.full_pass", 0, "/media/b.mkv"));
        planner.Tik();
        Assert.Single(werker.Verzoeken);

        // PlaybackStart: het pauzesein gaat in dezelfde tik van de klok uit (grens 5 s), voor de hele procesgroep via de werker.
        var pauzes = werker.Pauzeer;
        sessies.Start();
        Assert.Equal(pauzes + 1, werker.Pauzeer);
        var status = planner.Status();
        var start = DateTimeOffset.Parse(status["laatste_sessiestart"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        var pauze = DateTimeOffset.Parse(status["pauze_gevraagd_op"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange((pauze - start).TotalSeconds, 0, PlannerRegels.PauzeBinnenSeconden);

        werker.Rond(new JsonObject { ["klaar"] = new JsonObject { ["duur_s"] = 1.0 } });
        sessies.Beeld = new SessieBeeld(1, 0);
        planner.Tik();
        Assert.Single(werker.Verzoeken); // zolang er gekeken wordt start er niets
        Assert.Contains("actieve_sessie", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));

        sessies.Beeld = new SessieBeeld(0, 0);
        sessies.Stop();
        _klok.Nu = _klok.Nu.AddMinutes(PlannerRegels.HervatNaMinuten).AddTicks(-1);
        planner.Tik();
        Assert.Single(werker.Verzoeken); // net geen 10 minuten rust
        Assert.Contains("wacht_na_kijken", planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));

        _klok.Nu = _klok.Nu.AddTicks(1);
        planner.Tik();
        Assert.Equal(2, werker.Verzoeken.Count);
        Assert.Equal(("kwaliteit", "/media/b.mkv", "2"), (werker.Verzoeken[^1]["taak"]!.GetValue<string>(), werker.Verzoeken[^1]["bron"]!.GetValue<string>(), werker.Verzoeken[^1]["niveau"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("cpu_baan")]
    [InlineData("noodstop")]
    [InlineData("mediaguard_onbekend")]
    public void Quality_MediaGuardBezetNoodstopOfOnbekend_GeenEnkeleNieuweZwareTaak(string geval)
    {
        var werker = new RijWerker();
        var rij = new BatchWachtrij(_h.Dienst<ModuleRegistry>());
        var mg = _h.Dienst<MediaGuardClient>();
        using var planner = Vrij(werker, rij); // op de NAS
        foreach (var job in _qualityZwaar)
        {
            Assert.True(rij.Voeg("quality", job, 0, "/media/" + job + ".mkv"));
        }

        var (beeld, reden) = geval switch
        {
            "cpu_baan" => (VrijBeeld() with { Lanes = [new MgLane("cpu", 1, 2, false)] }, "mediaguard_cpu_bezig"),
            "noodstop" => (VrijBeeld() with { Noodstop = true }, "mediaguard_noodstop"),
            _ => (MgBeeld.Zonder(MgStatus.Onbekend, "geen_route_via_hub", _klok.Nu), "mediaguard_onbekend"),
        };
        mg.ZetBeeld(beeld);
        planner.Tik();
        Assert.Empty(werker.Verzoeken);
        Assert.Equal(_qualityZwaar.Length, rij.Aantal);
        Assert.All(_qualityZwaar, j => Assert.Equal(reden, planner.Reden(j)));
        Assert.Contains(reden, planner.Status()["redenen"]!.AsArray().Select(r => r!.GetValue<string>()));
        var fout = Assert.Throws<JlException>(() => planner.NuAnalyseren());
        Assert.Equal((409, reden), (fout.Status, fout.Details!["reason"]!.GetValue<string>()));
        Assert.Empty(werker.Verzoeken);

        // Noodstop: ook het lichte jobtype staat stil; een bezette CPU-baan of onbekende MediaGuard houdt alleen zwaar werk tegen waar de beslisser dat bepaalt.
        Assert.Equal(geval != "noodstop" && geval != "mediaguard_onbekend", planner.Mag("quality.dialogue_contrast"));

        // Tegenproef: met een vrije MediaGuard start de eerste taak wel.
        mg.ZetBeeld(VrijBeeld());
        planner.Tik();
        Assert.Single(werker.Verzoeken);
    }

    private static JsonObject Meting(double cpu, double tijd, long rss, int nice, string ionice, int affiniteit) => new()
    {
        ["processen"] = 3,
        ["threads"] = 9,
        ["rss_bytes"] = rss,
        ["cpu_s"] = cpu,
        ["tijd_s"] = tijd,
        ["nice"] = nice,
        ["ionice"] = ionice,
        ["kernen"] = affiniteit,
    };

    private MgBeeld VrijBeeld() => new(MgStatus.Ok, "ok", _klok.Nu, true, [new MgLane("cpu", 0, 2, false)], false, true, "emby");

    /// <summary>Quality en een tweede module met een eigen zwaar jobtype, beide aan, in een eigen register.</summary>
    private (BatchWachtrij Rij, NepSchakelaars Schakelaars) TweeModules()
    {
        var schakelaars = new NepSchakelaars();
        schakelaars.Zet("quality", true);
        schakelaars.Zet("nep", true);
        return (new BatchWachtrij(new ModuleRegistry([_h.Dienst<QualityModule>(), new NepBatchModule()], schakelaars)), schakelaars);
    }

    /// <summary>Een planner waarvoor alles in orde is: 's nachts, al 11 minuten niemand, MediaGuard vrij, media alleen-lezen.</summary>
    private BatchPlanner Vrij(RijWerker werker, BatchWachtrij rij, LeesfoutBreker? breker = null, NepSessieBron? sessies = null, bool opDeNas = true, Func<long?>? marge = null)
    {
        _h.Schakelaars.Zet("quality", true);
        _klok.Nu = new DateTimeOffset(2026, 11, 11, 23, 0, 0, TimeSpan.Zero);
        var mg = _h.Dienst<MediaGuardClient>();
        mg.ZetBeeld(VrijBeeld());
        if (_h.Media.Mappen.Count == 0)
        {
            _h.Media.Mappen.Add(_h.Map);
        }

        var planner = new BatchPlanner(sessies ?? new NepSessieBron(), mg, _h.Media, werker, breker ?? new LeesfoutBreker(), new BudgetBeslisser(new VasteLive()), rij, _h.Schakelaars, _klok, NullLogger<BatchPlanner>.Instance)
        {
            Mount = _ => MountCheck.Uitkomst.AlleenLezen,
            OpDeNas = opDeNas,
            Marge = marge ?? (() => 2L * 1024 * 1024 * 1024),
        };
        _klok.Nu = _klok.Nu.AddMinutes(11);

        // Abonneert op sessiestarts; de timer van de stille klok gaat nooit vanzelf af.
        planner.StartAsync(Ct).GetAwaiter().GetResult();
        return planner;
    }

    /// <summary>Een klok in UTC waarvan de timer nooit vanzelf afgaat: de test roept <see cref="BatchPlanner.Tik"/> zelf aan.</summary>
    private sealed class StilleKlok : TimeProvider
    {
        public DateTimeOffset Nu { get; set; } = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

        public TimeSpan? Periode { get; private set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Nu;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Periode = period;
            return new StilleTimer();
        }

        private sealed class StilleTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    /// <summary>Een werker die alleen telt welke seinen hij krijgt; standaard niet klaar.</summary>
    private sealed class TelWerker : IWerker
    {
        public int Pauzeer { get; private set; }

        public int Hervat { get; private set; }

        public bool Klaar { get; init; }

        public string Stand => Klaar ? "klaar" : "afwezig";

        public string Reden => Klaar ? "geen" : "werker_niet_beschikbaar";

        public DateTimeOffset? PauzeBevestigdOp => null;

        public Task<bool> PauzeerAsync(CancellationToken annulering)
        {
            Pauzeer++;
            return Task.FromResult(false);
        }

        public Task<bool> HervatAsync(CancellationToken annulering)
        {
            Hervat++;
            return Task.FromResult(false);
        }
    }

    /// <summary>Een werker die klaar is, taken aanneemt tot de test ze afrondt, en een vaste meting geeft.</summary>
    private sealed class RijWerker : IWerker
    {
        private TaskCompletionSource<JsonObject?>? _open;
        private int _tegelijk;

        public List<JsonObject> Verzoeken { get; } = [];

        public int MeesteTegelijk { get; private set; }

        public int Pauzeer { get; private set; }

        public int Afgebroken { get; private set; }

        public JsonObject? Meting { get; set; }

        public bool Klaar => true;

        public string Stand => "klaar";

        public string Reden => "ok";

        public DateTimeOffset? PauzeBevestigdOp => null;

        public Task<bool> PauzeerAsync(CancellationToken annulering)
        {
            Pauzeer++;
            return Task.FromResult(true);
        }

        public Task<bool> HervatAsync(CancellationToken annulering) => Task.FromResult(true);

        public Task<JsonObject?> VoerUitAsync(JsonObject verzoek, CancellationToken annulering)
        {
            Verzoeken.Add(verzoek);
            MeesteTegelijk = Math.Max(MeesteTegelijk, ++_tegelijk);
            _open = new TaskCompletionSource<JsonObject?>();
            return _open.Task;
        }

        public Task<JsonObject?> MeetAsync(CancellationToken annulering) => Task.FromResult(Meting?.DeepClone().AsObject());

        public Task<bool> BreekAfAsync(CancellationToken annulering)
        {
            Afgebroken++;
            return Task.FromResult(true);
        }

        public (string Taak, string Bron, string Afnemer) Laatste() =>
            (Verzoeken[^1]["taak"]!.GetValue<string>(), Verzoeken[^1]["bron"]!.GetValue<string>(), Verzoeken[^1]["afnemer"]!.GetValue<string>());

        public void Rond(JsonObject antwoord)
        {
            _tegelijk--;
            var open = _open!;
            _open = null;
            open.SetResult(antwoord);
        }
    }

    /// <summary>Een tweede module met een eigen zwaar jobtype (afnemer F6), om "één rij voor alle modules" te bewijzen.</summary>
    private sealed class NepBatchModule : IJellyLeonModule, IBatchBron, ITaakKosten
    {
        public const string Job = "segments.nep";

        public IReadOnlyList<TaakKosten> Kosten { get; init; } = [];

        public string Slug => "nep";

        public string Naam => "Nep";

        public IReadOnlyList<string> ItemTypes => [];

        public IReadOnlyList<string> EventTypes => [];

        public IReadOnlyList<string> JobTypes => [Job, BatchTaak.BeeldJob];

        public IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens => [];

        public IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen) => [new(Job, 1, "/media/nep.mkv")];

        public IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];

        public int VerwijderGebruiker(Guid gebruiker) => 0;

        public int TelGebruiker(Guid gebruiker) => 0;

        public void WisSporen()
        {
        }

        public void ControleerOpslag()
        {
        }

        public JsonObject Exporteer() => [];

        public JsonObject ImporteerVoorbeeld(JsonObject bundel, string aanvrager, DateTimeOffset nu) => [];

        public JsonObject Importeer(string previewHash, string aanvrager, DateTimeOffset nu) => [];
    }

    /// <summary>Een module die haar taak zelf uitvoert (zoals subtitle.translate) en wacht tot de planner haar annuleert.</summary>
    private sealed class ZelfModule : IJellyLeonModule, IBatchBron, ITaakKosten, IBatchUitkomst
    {
        public ManualResetEventSlim Gestart { get; } = new();

        public bool Geannuleerd { get; private set; }

        public IReadOnlyList<TaakKosten> Kosten => [];

        public string Slug => "nep";

        public string Naam => "Nep";

        public IReadOnlyList<string> ItemTypes => [];

        public IReadOnlyList<string> EventTypes => [];

        public IReadOnlyList<string> JobTypes => [NepBatchModule.Job];

        public IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens => [];

        public IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen) => [];

        public void NeemOp(BatchTaak taak, JsonObject klaar, DateTimeOffset nu)
        {
        }

        public async Task<JsonObject>? VoerZelfUitAsync(BatchTaak taak, CancellationToken annulering)
        {
            Gestart.Set();
            try
            {
                await Task.Delay(Timeout.Infinite, annulering).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Geannuleerd = true;
                throw;
            }

            return new JsonObject { ["klaar"] = new JsonObject() };
        }

        public IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];

        public int VerwijderGebruiker(Guid gebruiker) => 0;

        public int TelGebruiker(Guid gebruiker) => 0;

        public void WisSporen()
        {
        }

        public void ControleerOpslag()
        {
        }

        public JsonObject Exporteer() => [];

        public JsonObject ImporteerVoorbeeld(JsonObject bundel, string aanvrager, DateTimeOffset nu) => [];

        public JsonObject Importeer(string previewHash, string aanvrager, DateTimeOffset nu) => [];
    }

    /// <summary>Een live-bron zonder transcodes: de beslisser kent de bezetting en die is leeg.</summary>
    private sealed class VasteLive : ILiveBron
    {
        public LiveBeeld? Lees() => new(0, 0);
    }

    private sealed class NepSessieBron : ISessieBron
    {
        public event EventHandler? Gestart;

        public event EventHandler? Gestopt;

        public SessieBeeld Beeld { get; set; } = new(0, 0);

        /// <summary>Gets or sets een fout die <see cref="Lees"/> gooit (een mislukte meting).</summary>
        public Exception? Fout { get; set; }

        public SessieBeeld Lees() => Fout is null ? Beeld : throw Fout;

        public void Start() => Gestart?.Invoke(this, EventArgs.Empty);

        public void Stop() => Gestopt?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Een MediaGuard met rol viewer, zonder kijkpauze, en een vast antwoord op <c>/app/status</c>.</summary>
    private sealed class VasteMediaGuard(string app) : IMediaGuardVervoer
    {
        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            var body = route.Id switch
            {
                "auth.me" => "{\"role\":\"viewer\"}",
                "mediaserver.status" => "{\"kind\":\"emby\",\"connected\":true,\"hold\":{\"active\":false}}",
                "app.status" => app,
                _ => MgF6Antwoorden.Standaard(route) ?? throw new InvalidOperationException("onverwachte route in de test: " + route.Id),
            };
            return Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body)));
        }
    }
}
