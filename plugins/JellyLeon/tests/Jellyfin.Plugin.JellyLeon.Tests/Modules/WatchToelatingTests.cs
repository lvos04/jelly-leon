using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-09 (B03-025 rest, JLT-04 unitdeel): diagnose per deelnemer, alleen-lezen voorspelling en capaciteitsadvies (E19) met een
/// nagebootste planner (vol, leeg) en MediaGuard (vol, leeg, onbereikbaar). Negatief: (a) een stock-client wordt nooit geweigerd,
/// (b) zonder de opt-in blokkeren wordt niets tegengehouden, (c) MediaGuard onbereikbaar geeft "onbekend" en geen weigering,
/// (d) de voorspelling start geen ffmpeg, (e) hervatten binnen de houdtijd houdt dezelfde lane, erna is ze vrij.
/// </summary>
public sealed class WatchToelatingTests : IDisposable
{
    private const string A310 = "/dev/dri/renderD129";
    private const string Uhd = "/dev/dri/renderD128";

    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<string, GroupInfoDto> _groepen = [];
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly List<SessionInfo> _alle = [];
    private readonly List<string> _jobs = [];
    private readonly Harnas _h;
    private readonly Guid _film = Guid.NewGuid();
    private readonly Dictionary<Guid, MediaSourceInfo[]?> _bronnen = [];
    private IReadOnlyList<Lanekandidaat> _nodes = [];
    private MgBeeld _mg = Mg(0);
    private LanePlanner _planner = null!;

    public WatchToelatingTests()
    {
        _sessies.SetupGet(s => s.Sessions).Returns(() => _alle);
        _sessies.Setup(s => s.SendSyncPlayGroupUpdate(It.IsAny<string>(), It.IsAny<GroupUpdate<string>>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _stock.Setup(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()))
            .Returns((SessionInfo s, NewGroupRequest r, CancellationToken _) =>
                _groepen[s.Id] = new GroupInfoDto(Guid.NewGuid(), r.GroupName, GroupStateType.Idle, [s.UserName], DateTime.UnixEpoch));
        _stock.Setup(m => m.JoinGroup(It.IsAny<SessionInfo>(), It.IsAny<JoinGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, JoinGroupRequest r, CancellationToken _) =>
            {
                var sleutel = _groepen.First(x => x.Value.GroupId == r.GroupId).Key;
                var g = _groepen[sleutel];
                _groepen[sleutel] = new GroupInfoDto(g.GroupId, g.GroupName, g.State, [.. g.Participants, s.UserName], g.LastUpdatedAt);
            });
        _stock.Setup(m => m.GetGroup(It.IsAny<SessionInfo>(), It.IsAny<Guid>())).Returns((SessionInfo _, Guid id) =>
            _groepen.Values.FirstOrDefault(g => g.GroupId == id)!);
        _stock.Setup(m => m.ListGroups(It.IsAny<SessionInfo>(), It.IsAny<ListGroupsRequest>())).Returns(() => _groepen.Values.ToList());
        _stock.Setup(m => m.IsUserActive(It.IsAny<Guid>())).Returns(true);
        _stock.Setup(m => m.HandleRequest(It.IsAny<SessionInfo>(), It.IsAny<IGroupPlaybackRequest>(), It.IsAny<CancellationToken>()));
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton(Mock.Of<MediaBrowser.Common.Net.INetworkManager>(n => n.IsInLocalNetwork(It.IsAny<System.Net.IPAddress>()) == true));
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
            services.AddSingleton(sp => new WatchToelating(
                (item, _) => _bronnen.TryGetValue(item, out var b) ? b : [Bron("mp4", "h264")], Mock.Of<ITranscoderSupport>(t => t.CanEncodeToAudioCodec(It.IsAny<string>()) == true),
                NullLogger<WatchToelating>.Instance, sp.GetRequiredService<IModuleSwitches>(), () => _planner,
                ids => ids.Select(i => "job-" + i), () => sp.GetService<ISyncPlayManager>() as WatchDecorator,
                sp.GetRequiredService<TimeProvider>(), () => _alle));
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Zet("watch", true);
        _planner = new LanePlanner(() => _nodes, () => _mg, () => true, () => _jobs, _ => null, () => _h.Dienst<Outbox>(), _h.Klok, NullLogger.Instance);
    }

    public void Dispose()
    {
        _planner.Dispose();
        _h.Dispose();
    }

    private WatchToelating Toelating => _h.Dienst<WatchToelating>();
    private WatchDecorator Decorator => (WatchDecorator)_h.Dienst<ISyncPlayManager>();

    private static MgBeeld Mg(int? gpu) =>
        new(MgStatus.Ok, "gemeten", null, true, [new MgLane("gpu", gpu, 2, false), new MgLane("cpu", 0, 2, false)], false, true, "jellyfin");

    private static Dictionary<string, (int, string)> Cap(int max) =>
        BudgetBeslisser.Werkklassen.ToDictionary(k => k, _ => (max, "measured"), StringComparer.Ordinal);

    private static Lanekandidaat Node(string id, string pad, bool mg, int max) => new(id, pad, mg ? "a310_class" : "uhd770_class", true, mg, mg, Cap(max));

    private static LaneVerzoek V(string sleutel) => new(sleutel, "live", Uhd, "enc_h264_1080", false, "none");

    private static MediaSourceInfo Bron(string container, string video) => new()
    {
        Id = "bron", Container = container, Protocol = MediaProtocol.File, SupportsDirectPlay = true, SupportsTranscoding = true, SupportsDirectStream = true,
        MediaStreams =
        [
            new MediaStream { Type = MediaStreamType.Video, Index = 0, Codec = video, Width = 1920, Height = 1080, BitRate = 4_000_000, IsDefault = true, Profile = "High", Level = 40, BitDepth = 8 },
            new MediaStream { Type = MediaStreamType.Audio, Index = 1, Codec = "aac", Channels = 2, IsDefault = true, BitRate = 128_000 },
        ],
    };

    private static DeviceProfile Profiel(string container, string video) => new()
    {
        MaxStreamingBitrate = 120_000_000,
        DirectPlayProfiles = [new DirectPlayProfile { Container = container, Type = DlnaProfileType.Video, VideoCodec = video, AudioCodec = "aac" }],
        TranscodingProfiles = [new TranscodingProfile { Container = "ts", Type = DlnaProfileType.Video, VideoCodec = "h264", AudioCodec = "aac", Protocol = MediaStreamProtocol.hls, Context = EncodingContext.Streaming }],
    };

    private SessionInfo Sessie(string naam, DeviceProfile? profiel)
    {
        var account = new User(naam, "proef", "proef");
        _accounts[account.Id] = account;
        var s = new SessionInfo(_sessies.Object, NullLogger.Instance)
        {
            Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = naam, DeviceId = "app-" + naam, DeviceName = "app-" + naam, Client = "Proefclient", RemoteEndPoint = "192.0.2.10",
            Capabilities = profiel is null ? null : new ClientCapabilities { DeviceProfile = profiel },
        };
        _alle.Add(s);
        return s;
    }

    /// <summary>Een groep van n sessies (eerste is eigenaar); de eerste n-t spelen direct af (mp4/h264), de rest alleen mkv: omzetten.</summary>
    private GroupInfoDto Groep(int n, int omzetten, bool start = true)
    {
        var sessies = Enumerable.Range(0, n).Select(i => Sessie("lid" + i, i < n - omzetten ? Profiel("mp4", "h264") : Profiel("mkv", "hevc"))).ToList();
        Toelating.StartAsync(CancellationToken.None).GetAwaiter().GetResult(); // in productie door de host
        var groep = Decorator.NewGroup(sessies[0], new NewGroupRequest("Proefgroep"), CancellationToken.None);
        foreach (var s in sessies.Skip(1))
        {
            Decorator.JoinGroup(s, new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        }

        if (start)
        {
            Decorator.HandleRequest(sessies[0], new PlayGroupRequest([_film], 0, 0), CancellationToken.None);
        }

        _h.Sessies.Wie = new SessieIdentiteit(sessies[0].UserId, false, false, true);
        return groep;
    }

    private Task<Antwoord> Vraag(GroupInfoDto g, string? query = null) => _h.Roep("watch.admission", pad: new() { ["groupId"] = g.GroupId.ToString() }, query: query);

    [Fact]
    public async Task AdviesNoemtOmzettenVanTotaalEnCapaciteitMetReden()
    {
        _nodes = [Node("a", A310, true, 1)];
        var antwoord = await Vraag(Groep(3, 2));
        Assert.Equal(200, antwoord.Status);
        var j = antwoord.Json!;
        Assert.Equal(3, (int)j["participants"]!);
        Assert.Equal(1, (int)j["prediction"]!["direct_play"]!);
        Assert.Equal(2, (int)j["prediction"]!["transcode"]!);
        Assert.Equal(1, (int)j["capacity"]!["free_live_slots"]!);
        Assert.Equal("vol", (string?)j["capacity"]!["status"]);
        Assert.StartsWith("2 van 3 moeten omzetten; capaciteit 1.", (string?)j["advice_nl"]);
        Assert.Contains("Reden:", (string?)j["advice_nl"]);
        Assert.Equal("waarschuwen", (string?)j["mode"]);
        Assert.False((bool)j["blocked"]!);
    }

    [Fact]
    public async Task PlannerLeegGeeftOkEnPlannerVolGeeftVol()
    {
        _nodes = [Node("a", A310, true, 4), Node("u", Uhd, false, 4)];
        var groep = Groep(3, 2);
        var leeg = (await Vraag(groep)).Json!;
        Assert.Equal(8, (int)leeg["capacity"]!["free_live_slots"]!);
        Assert.Equal("ok", (string?)leeg["capacity"]!["status"]);
        for (var i = 0; i < 8; i++)
        {
            Assert.NotNull(_planner.Kies(V("job" + i)));
        }

        var vol = (await Vraag(groep)).Json!;
        Assert.Equal(0, (int)vol["capacity"]!["free_live_slots"]!);
        Assert.Equal("vol", (string?)vol["capacity"]!["status"]);
        Assert.Equal(2, (int)vol["prediction"]!["transcode"]!);
    }

    [Fact]
    public async Task MediaGuardVolVerlaagtDeCapaciteitEnLeegNiet()
    {
        _nodes = [Node("a", A310, true, 4)];
        var groep = Groep(2, 1);
        _mg = Mg(0);
        Assert.Equal(4, (int)(await Vraag(groep)).Json!["capacity"]!["free_live_slots"]!);
        _mg = Mg(2);
        Assert.Equal(GpuAssistent.MetMg(4, "measured"), (int)(await Vraag(groep)).Json!["capacity"]!["free_live_slots"]!);
    }

    /// <summary>Negatief (c): MediaGuard onbereikbaar geeft "onbekend" en nooit een weigering, ook niet met blokkeren.</summary>
    [Fact]
    public async Task MediaGuardOnbereikbaarGeeftOnbekendEnBlokkeertNooit()
    {
        _nodes = [Node("a", A310, true, 1)];
        _mg = MgBeeld.Zonder(MgStatus.Onbekend, "geen weg");
        _h.Schakelaars.Toelating = ("blokkeren", 8, 30);
        var j = (await Vraag(Groep(3, 3))).Json!;
        Assert.Equal("onbekend", (string?)j["capacity"]!["status"]);
        Assert.Null(j["capacity"]!["free_live_slots"]);
        Assert.StartsWith("onbekend", (string?)j["advice_nl"]);
        Assert.False((bool)j["blocked"]!);
    }

    /// <summary>Negatief (a) en (b): zonder opt-in nooit blocked; met opt-in alleen een advies, en Join/HandleRequest worden nooit tegengehouden.</summary>
    [Fact]
    public async Task ZonderOptInBlokkeertNietsEnEenStockClientWordtNooitGeweigerd()
    {
        _nodes = [Node("a", A310, true, 1)];
        var groep = Groep(3, 3);
        Assert.False((bool)(await Vraag(groep)).Json!["blocked"]!);
        _h.Schakelaars.Toelating = ("blokkeren", 8, 30);
        Assert.True((bool)(await Vraag(groep)).Json!["blocked"]!);
        // Een stock-client (zonder profiel, zonder Jelly Leon-web) kan nog altijd joinen en verzoeken doen: de decorator weigert niets.
        var stock = Sessie("stock", null);
        Decorator.JoinGroup(stock, new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Decorator.HandleRequest(stock, new UnpauseGroupRequest(), CancellationToken.None);
        _stock.Verify(m => m.JoinGroup(stock, It.IsAny<JoinGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _stock.Verify(m => m.HandleRequest(stock, It.IsAny<UnpauseGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        var j = (await Vraag(groep)).Json!;
        Assert.Equal(1, (int)j["prediction"]!["unknown"]!);
    }

    /// <summary>Negatief (d): de voorspelling start 0 transcodes en roept nooit de transcodemanager of PlaybackInfo aan.</summary>
    [Fact]
    public async Task VoorspellingStartGeenFfmpeg()
    {
        _nodes = [Node("a", A310, true, 4)];
        var groep = Groep(3, 2);
        var voor = Process.GetProcessesByName("ffmpeg").Length;
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(200, (await Vraag(groep)).Status);
        }

        Assert.Equal(voor, Process.GetProcessesByName("ffmpeg").Length);
        Assert.Empty(_planner.Lopend());
        Mock.Get(_h.Dienst<MediaBrowser.Controller.MediaEncoding.ITranscodeManager>()).VerifyNoOtherCalls();
    }

    [Fact]
    public void ZonderProfielOfBronIsDeVoorspellingOnbekend()
    {
        Assert.Equal("onbekend", Toelating.Voorspel([Bron("mp4", "h264")], _film, null));
        Assert.Equal("onbekend", Toelating.Voorspel(null, _film, Profiel("mp4", "h264")));
        Assert.Equal("direct_play", Toelating.Voorspel([Bron("mp4", "h264")], _film, Profiel("mp4", "h264")));
        Assert.Equal("transcode", Toelating.Voorspel([Bron("mp4", "h264")], _film, Profiel("webm", "vp9")));
    }

    [Theory]
    [InlineData(0, 0, 3, 2, "ok")]
    [InlineData(2, 0, 3, 3, "ok")]
    [InlineData(2, 0, 3, 2, "krap")]
    [InlineData(2, 0, 3, 1, "vol")]
    [InlineData(1, 0, 3, null, "onbekend")]
    public void AdviesStatus(int omzetten, int onbekend, int deelnemers, int? vrij, string verwacht) =>
        Assert.Equal(verwacht, WatchToelating.Advies(omzetten, onbekend, deelnemers, vrij).Status);

    /// <summary>Negatief (e): hervatten binnen GroupPauseLaneHoldMinutes houdt dezelfde lane; na de houdtijd is de lane vrij.</summary>
    [Fact]
    public async Task GroepspauzeHoudtDeLaneVastTotDeHoudtijdVerlopen()
    {
        _nodes = [Node("a", A310, true, 1), Node("u", Uhd, false, 1)];
        var groep = Groep(2, 2);
        var lid = _alle[0];
        var eerste = _planner.Kies(V("job-" + lid.Id));
        Assert.NotNull(eerste);
        // Vul de andere lane; daarna is er niets meer vrij.
        Assert.NotNull(_planner.Kies(V("ander")));
        _h.Klok.Nu += TimeSpan.FromSeconds(30); // de opstartruimte van de toewijzingen is voorbij: zonder hold telt niets meer mee
        Assert.Equal(2, (await Vraag(groep)).Json!["capacity"]!["free_live_slots"]!.GetValue<int>());

        _h.Schakelaars.Toelating = ("waarschuwen", 8, 30);
        Decorator.HandleRequest(lid, new PauseGroupRequest(), CancellationToken.None);
        // Er draait niets meer, maar de lane van het lid blijft gereserveerd.
        Assert.Equal(1, (await Vraag(groep)).Json!["capacity"]!["free_live_slots"]!.GetValue<int>());
        var sleutel = "job-" + lid.Id;
        _h.Klok.Nu += TimeSpan.FromMinutes(11); // voorbij de afstemtijd van 10 min: zonder hold ruimt Stem de toewijzing op
        _planner.Stem();
        Assert.Equal(_nodes.First(n => n.RenderNode == eerste).NodeId, _planner.Toewijzing(sleutel)?.NodeId);
        _h.Klok.Nu += TimeSpan.FromMinutes(9); // 20 min na de pauze
        Assert.Equal(eerste, _planner.Kies(V(sleutel))); // hervatten: dezelfde lane
        Assert.Equal(1, _planner.VrijeLiveSlots());

        _h.Klok.Nu += TimeSpan.FromMinutes(11); // 31 min na de pauze: de hold is verlopen
        _planner.Stem();
        Assert.Null(_planner.Toewijzing(sleutel));
        Assert.Equal(2, _planner.VrijeLiveSlots());
    }

    /// <summary>E19 met item_id: een nieuwe groep zonder huidig item voorspelt het nieuwe item vóór de start, en blokkeert alleen met de opt-in.</summary>
    [Fact]
    public async Task ItemIdVoorspeltHetNieuweItemVoorDeStart()
    {
        _nodes = [Node("a", A310, true, 0)];
        _h.Schakelaars.Toelating = ("blokkeren", 8, 30);
        var groep = Groep(3, 3, start: false);
        var zonder = (await Vraag(groep)).Json!;
        Assert.Equal(3, (int)zonder["prediction"]!["unknown"]!);
        Assert.Equal("onbekend", (string?)zonder["capacity"]!["status"]);
        Assert.False((bool)zonder["blocked"]!);
        var met = (await Vraag(groep, "item_id=" + _film.ToString("N"))).Json!;
        Assert.Equal(3, (int)met["prediction"]!["transcode"]!);
        Assert.Equal(0, (int)met["capacity"]!["free_live_slots"]!);
        Assert.Equal("vol", (string?)met["capacity"]!["status"]);
        Assert.True((bool)met["blocked"]!);
        _h.Schakelaars.Toelating = ("waarschuwen", 8, 30);
        Assert.False((bool)(await Vraag(groep, "item_id=" + _film)).Json!["blocked"]!);
    }

    /// <summary>Een groep die film A kijkt en item_id=B meegeeft, krijgt de voorspelling van B; zonder item_id geldt A.</summary>
    [Fact]
    public async Task ItemIdGaatBovenHetHuidigeItemEnZonderValtTerugOpHuidigItem()
    {
        _nodes = [Node("a", A310, true, 4)];
        var groep = Groep(3, 0); // iedereen mp4/h264; film A (mp4/h264) speelt direct
        var b = Guid.NewGuid();
        _bronnen[b] = [Bron("mkv", "hevc")];
        var nieuw = (await Vraag(groep, "item_id=" + b)).Json!;
        Assert.Equal(3, (int)nieuw["prediction"]!["transcode"]!);
        Assert.Equal(0, (int)nieuw["prediction"]!["direct_play"]!);
        var terugval = (await Vraag(groep)).Json!;
        Assert.Equal(3, (int)terugval["prediction"]!["direct_play"]!);
        Assert.Equal(0, (int)terugval["prediction"]!["transcode"]!);
        // Onbekend item: onbekend, geen weigering. Ongeldige uuid: 422.
        var weg = Guid.NewGuid();
        _bronnen[weg] = null;
        Assert.Equal(3, (int)(await Vraag(groep, "item_id=" + weg)).Json!["prediction"]!["unknown"]!);
        Assert.Equal(422, (await Vraag(groep, "item_id=geen-uuid")).Status);
    }

    [Fact]
    public async Task ZonderDeelnemersIsHetAdviesOnbekendEnNietOk()
    {
        _nodes = [Node("a", A310, true, 4)];
        var groep = new GroupInfoDto(Guid.NewGuid(), "leeg", GroupStateType.Idle, [], DateTime.UnixEpoch);
        var sessie = Sessie("eigenaar", null);
        _groepen[sessie.Id] = groep;
        _h.Sessies.Wie = new SessieIdentiteit(sessie.UserId, false, false, true);
        var j = (await Vraag(groep)).Json!;
        Assert.Equal(0, (int)j["participants"]!);
        Assert.Equal("onbekend", (string?)j["capacity"]!["status"]);
        Assert.StartsWith("onbekend", (string?)j["advice_nl"]);
    }

    [Fact]
    public async Task NulMinutenHoudtNietsVast()
    {
        _nodes = [Node("a", A310, true, 1)];
        var groep = Groep(2, 2);
        _planner.Kies(V("job-" + _alle[0].Id));
        _h.Klok.Nu += TimeSpan.FromSeconds(30);
        _h.Schakelaars.Toelating = ("waarschuwen", 8, 0);
        Decorator.HandleRequest(_alle[0], new PauseGroupRequest(), CancellationToken.None);
        Assert.Equal(1, (await Vraag(groep)).Json!["capacity"]!["free_live_slots"]!.GetValue<int>());
    }

    [Fact]
    public async Task DiagnoseGeeftMethodeRedenHardwareEnLaneAlleenLezen()
    {
        _nodes = [Node("a", A310, true, 4)];
        var groep = Groep(2, 1);
        var s = _alle[1];
        s.PlayState = new PlayerStateInfo { PlayMethod = PlayMethod.Transcode };
        s.NowPlayingItem = new BaseItemDto();
        s.TranscodingInfo = new TranscodingInfo { TranscodeReasons = TranscodeReason.VideoCodecNotSupported, HardwareAccelerationType = HardwareAccelerationType.vaapi };
        _planner.Kies(V("job-" + s.Id));
        var (methode, redenen, versneller, lane) = Toelating.Diagnose(s.Id);
        Assert.Equal("Transcode", methode);
        Assert.Contains("VideoCodecNotSupported", redenen);
        Assert.Equal("vaapi", versneller);
        Assert.Equal("a310_class", lane);
        Assert.Equal(("onbekend", Array.Empty<string>(), "onbekend", "onbekend"), Toelating.Diagnose("onbekend"));

        var diagnose = await _h.Roep("watch.diagnostics", pad: new() { ["id"] = groep.GroupId.ToString() });
        Assert.Equal(200, diagnose.Status);
        var rij = diagnose.Json!["participants"]!.AsArray().First(p => (string?)p!["display_name"] == s.UserName)!;
        Assert.Equal("Transcode", (string?)rij["play_method"]);
        Assert.Equal("vaapi", (string?)rij["hw_accel"]);
        Assert.Equal("VideoCodecNotSupported", (string?)rij["transcode_reasons"]![0]);
    }

    [Fact]
    public async Task CapabilitiesNoemtDeToelatingsinstellingen()
    {
        _h.Schakelaars.Toelating = ("blokkeren", 6, 30);
        Groep(1, 0);
        var j = (await _h.Roep("watch.capabilities")).Json!;
        Assert.Equal("blokkeren", (string?)j["features"]!["admission"]);
        Assert.Equal(6, (int)j["limits"]!["max_participants"]!);
    }

    [Fact]
    public void ConfiguratieKlemtEnStandaardIsWaarschuwen()
    {
        var c = new Jellyfin.Plugin.JellyLeon.Configuration.WatchTogetherOptions();
        Assert.Equal(("waarschuwen", 8, 30), (c.Admission, c.MaxParticipants, c.GroupPauseLaneHoldMinutes));
    }
}
