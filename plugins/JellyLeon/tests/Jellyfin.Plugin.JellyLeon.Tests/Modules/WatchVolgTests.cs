using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Recommendations;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>B03-026 (JLT-07 unitdeel, S-G3-20): de volgmodus voor clients zonder SyncPlay, door decorator en routes heen.</summary>
public sealed class WatchVolgTests : IDisposable
{
    private static readonly string[] Rollen = ["eigenaar", "lid", "vreemd", "kind", "verzorger"];
    private static readonly long Seconde = TimeSpan.TicksPerSecond;

    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly Dictionary<string, SessionInfo> _rol = [];
    private readonly List<SessionInfo> _tv = [];
    private readonly List<(string Controller, string Sessie, string Soort, string? Opdracht, long? Positie)> _verzonden = [];
    private readonly Harnas _h;
    private readonly List<(string Soort, Guid[] Items, int Index)> _wachtrijen = [];
    private readonly TimeSpan _pauzeVoor = FollowController.StopPlayPauze;
    private GroupInfoDto? _groep;

    public WatchVolgTests()
    {
        foreach (var rol in Rollen)
        {
            var account = new User(rol, "proef", "proef");
            _accounts[account.Id] = account;
            _rol[rol] = Sessie(account.Id, rol, "app-" + rol);
        }

        _accounts[_rol["kind"].UserId].MaxParentalRatingScore = 10;
        _rol["eigenaar"].NowPlayingItem = new BaseItemDto { Id = Titel }; // de controlerende sessie speelt de titel van de groep (zonder positie)
        _sessies.SetupGet(s => s.Sessions).Returns(() => [.. _rol.Values, .. _tv]);
        _sessies.Setup(s => s.SendSyncPlayGroupUpdate(It.IsAny<string>(), It.IsAny<GroupUpdate<string>>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _sessies.Setup(s => s.SendMessageCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageCommand>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _sessies.Setup(s => s.SendPlayCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<PlayRequest>(), It.IsAny<CancellationToken>()))
            .Callback((string c, string s, PlayRequest r, CancellationToken _) =>
            {
                _verzonden.Add((c, s, "play", r.PlayCommand.ToString(), r.StartPositionTicks));
                _wachtrijen.Add(("play", r.ItemIds.ToArray(), r.StartIndex ?? -1));
            })
            .Returns(Task.CompletedTask);
        _sessies.Setup(s => s.SendPlaystateCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<PlaystateRequest>(), It.IsAny<CancellationToken>()))
            .Callback((string c, string s, PlaystateRequest r, CancellationToken _) => _verzonden.Add((c, s, "playstate", r.Command.ToString(), r.SeekPositionTicks)))
            .Returns(Task.CompletedTask);

        _stock.Setup(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()))
            .Returns((SessionInfo s, NewGroupRequest r, CancellationToken _) =>
                _groep = new GroupInfoDto(Guid.NewGuid(), r.GroupName, GroupStateType.Idle, [s.UserName], DateTime.UnixEpoch));
        _stock.Setup(m => m.GetGroup(It.IsAny<SessionInfo>(), It.IsAny<Guid>())).Returns((SessionInfo _, Guid id) => _groep?.GroupId == id ? _groep : null!);
        _stock.Setup(m => m.ListGroups(It.IsAny<SessionInfo>(), It.IsAny<ListGroupsRequest>())).Returns(() => _groep is null ? [] : [_groep]);
        _stock.Setup(m => m.IsUserActive(It.IsAny<Guid>())).Returns(true);
        _stock.Setup(m => m.HandleRequest(It.IsAny<SessionInfo>(), It.IsAny<IGroupPlaybackRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo _, IGroupPlaybackRequest r, CancellationToken _) =>
            {
                var staat = r is PauseGroupRequest ? GroupStateType.Paused : r is UnpauseGroupRequest ? GroupStateType.Playing : _groep!.State;
                _groep = new GroupInfoDto(_groep!.GroupId, _groep.GroupName, staat, _groep.Participants, _groep.LastUpdatedAt);
            });
        _stock.Setup(m => m.JoinGroup(It.IsAny<SessionInfo>(), It.IsAny<JoinGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, JoinGroupRequest r, CancellationToken _) =>
                _groep = new GroupInfoDto(_groep!.GroupId, _groep.GroupName, _groep.State, [.. _groep.Participants, s.UserName], _groep.LastUpdatedAt));
        _stock.Setup(m => m.LeaveGroup(It.IsAny<SessionInfo>(), It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, LeaveGroupRequest _, CancellationToken _) =>
                _groep = new GroupInfoDto(_groep!.GroupId, _groep.GroupName, _groep.State, [.. _groep.Participants.Where(p => p != s.UserName)], _groep.LastUpdatedAt));
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton(Mock.Of<MediaBrowser.Common.Net.INetworkManager>(n => n.IsInLocalNetwork(It.IsAny<System.Net.IPAddress>()) == true));
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.VerzorgersVan[_rol["kind"].UserId] = [_rol["verzorger"].UserId];
        _h.Schakelaars.Zet("watch", true);
        _ = Volg; // de koppeling met de decorator ontstaat bij het eerste gebruik (in productie door WatchBewaking)
    }

    public void Dispose()
    {
        FollowController.StopPlayPauze = _pauzeVoor;
        _h.Dispose();
    }

    private ISyncPlayManager Manager => _h.Dienst<ISyncPlayManager>();
    private FollowController Volg => _h.Dienst<FollowController>();
    private Guid Id(string rol) => _rol[rol].UserId;

    private SessionInfo Sessie(Guid account, string naam, string apparaat, bool bediening = false)
    {
        var s = new SessionInfo(_sessies.Object, NullLogger.Instance)
        {
            Id = Guid.NewGuid().ToString("N"), UserId = account, UserName = naam, DeviceId = apparaat, DeviceName = apparaat, Client = "Proefclient", RemoteEndPoint = "192.0.2.10",
        };
        if (bediening)
        {
            s.Capabilities = new ClientCapabilities { SupportsMediaControl = true };
            s.SessionControllers = [Mock.Of<ISessionController>(c => c.SupportsMediaControl == true)];
        }

        return s;
    }

    private SessionInfo Tv(string rol, bool bediening = true)
    {
        var s = Sessie(Id(rol), rol, "tv-" + rol + _tv.Count, bediening);
        _tv.Add(s);
        return s;
    }

    private void MeldAan(string rol) =>
        _h.Sessies.Wie = new SessieIdentiteit(Id(rol), false, rol == "kind", true, rol, _rol[rol].DeviceId);

    private GroupInfoDto Groep(string eigenaar = "eigenaar", params string[] leden)
    {
        var groep = Manager.NewGroup(_rol[eigenaar], new NewGroupRequest("Filmavond"), CancellationToken.None);
        foreach (var lid in leden)
        {
            Manager.JoinGroup(_rol[lid], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        }

        return groep;
    }

    private Task<Antwoord> Koppel(string rol, Guid groep, SessionInfo tv)
    {
        MeldAan(rol);
        return _h.Roep("watch.followers.add", "{\"session_id\":\"" + tv.Id + "\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.ToString() });
    }

    private static readonly Guid Titel = Guid.NewGuid();

    private void Zet(SessionInfo s, long seconden, bool pauze = false, Guid? titel = null)
    {
        s.NowPlayingItem = new BaseItemDto { Id = titel ?? Titel };
        s.PlayState.PositionTicks = seconden * Seconde;
        s.PlayState.IsPaused = pauze;
        s.LastPlaybackCheckIn = _h.Klok.Nu.UtcDateTime;
    }

    private void Verloop(int seconden) => _h.Klok.Nu = _h.Klok.Nu.AddSeconds(seconden);

    /// <summary>De hoofdregel: een commando gaat nooit met een lege controllingSessionId en nooit via een sessie van een ander account.</summary>
    private void ControleerControllers()
    {
        Assert.All(_verzonden, v =>
        {
            Assert.False(string.IsNullOrEmpty(v.Controller));
            var controller = _rol.Values.Concat(_tv).Single(s => s.Id == v.Controller);
            var doel = _rol.Values.Concat(_tv).Single(s => s.Id == v.Sessie);
            Assert.Equal(controller.UserId, doel.UserId);
        });
        Assert.All(_accounts.Values, a => Assert.DoesNotContain(a.Permissions, p => p.Kind == PermissionKind.EnableRemoteControlOfOtherUsers && p.Value));
    }

    [Fact]
    public async Task VijfActiesWordenGespiegeldMetDeEigenSessieAlsController()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        var antwoord = await Koppel("eigenaar", groep.GroupId, tv);
        Assert.Equal(201, antwoord.Status);
        Assert.Equal("actief", (string?)antwoord.Json!["status"]);
        Assert.Equal(FollowController.Label, (string?)antwoord.Json["label"]);
        Volgt("WatchVolger", antwoord.Json);
        Assert.Equal(1, Volg.Aantal(groep.GroupId));

        var film = Guid.NewGuid();
        Zet(tv, 0);
        Manager.HandleRequest(_rol["lid"], new PlayGroupRequest([film], 0, 30 * Seconde), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new SeekGroupRequest(95 * Seconde), CancellationToken.None);
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None);
        tv.PlayState.IsPaused = true;
        Manager.HandleRequest(_rol["eigenaar"], new UnpauseGroupRequest(), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new NextItemGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new PingGroupRequest(10), CancellationToken.None);

        Assert.Equal(
            [("play", "PlayNow", 30 * Seconde), ("playstate", "Seek", 95 * Seconde), ("playstate", "Pause", null), ("playstate", "Unpause", null), ("playstate", "NextTrack", null)],
            _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());
        Assert.All(_verzonden, v => Assert.Equal((_rol["eigenaar"].Id, tv.Id), (v.Controller, v.Sessie)));
        ControleerControllers();
    }

    [Fact]
    public async Task VolgendeAfleveringGaatAlsPlayVanDeWachtrijEnOpHetLaatsteItemAlsNextTrack()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        FollowController.StopPlayPauze = TimeSpan.Zero;
        var wachtrij = new[] { Guid.NewGuid(), Guid.NewGuid() };
        Zet(tv, 0);
        Manager.HandleRequest(_rol["lid"], new PlayGroupRequest(wachtrij, 0, 10 * Seconde), CancellationToken.None);
        _verzonden.Clear();
        Manager.HandleRequest(_rol["lid"], new NextItemGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Equal([("playstate", "Stop", (long?)null), ("play", "PlayNow", (long?)0L)], _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());
        // androidtv negeert StartIndex: de wachtrij moet bij het volgende item beginnen.
        Assert.Equal([wachtrij[1]], _wachtrijen[^1].Items);
        Assert.Equal(0, _wachtrijen[^1].Index);

        _verzonden.Clear();
        Zet(tv, 0);
        Verloop(20);
        Manager.HandleRequest(_rol["lid"], new NextItemGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Equal([("playstate", "NextTrack", (long?)null)], _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());
        ControleerControllers();
    }

    [Fact]
    public async Task VolgerDieBinnenDePauzeTussenStopEnPlayIsOntkoppeldKrijgtGeenPlay()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        FollowController.StopPlayPauze = TimeSpan.FromMilliseconds(300);
        Zet(tv, 0);
        Manager.HandleRequest(_rol["lid"], new PlayGroupRequest([Guid.NewGuid(), Guid.NewGuid()], 0, 10 * Seconde), CancellationToken.None);
        _verzonden.Clear();
        Manager.HandleRequest(_rol["lid"], new NextItemGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Equal([("playstate", "Stop", (long?)null)], _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());
        MeldAan("eigenaar");
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString(), ["sessionId"] = tv.Id };
        Assert.Equal(200, (await _h.Roep("watch.followers.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad)).Status);
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.Equal([("playstate", "Stop", (long?)null)], _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());
        ControleerControllers();
    }

    [Fact]
    public async Task PauzeOpEenVolgerDieAlPauzeertKrijgtGeenCommandoEnWisselDusNietTerug()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 10, pauze: true);
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None);
        Assert.Empty(_verzonden);
        Verloop(1);
        Volg.Tik();
        Assert.Empty(_verzonden);
        Assert.Equal(1, Volg.Aantal(groep.GroupId));
    }

    [Fact]
    public async Task CorrectieBovenDeToleranceHooguitEenKeerPerVijftienSeconden()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Verloop(16);
        Zet(_rol["eigenaar"], 100);
        Zet(tv, 90);
        Volg.Tik();
        Assert.Equal([("playstate", "Seek", (long?)(100 * Seconde))], _verzonden.Select(v => (v.Soort, v.Opdracht, v.Positie)).ToArray());

        Verloop(1);
        Zet(_rol["eigenaar"], 101);
        Zet(tv, 91);
        Volg.Tik();
        Assert.Single(_verzonden);

        Verloop(15);
        Zet(_rol["eigenaar"], 120);
        Zet(tv, 110);
        Volg.Tik();
        Assert.Equal(2, _verzonden.Count);

        // Binnen de tolerantie (1,5 s) blijft het stil.
        Verloop(15);
        Zet(_rol["eigenaar"], 150);
        Zet(tv, 150);
        tv.PlayState.PositionTicks -= 3 * Seconde / 2;
        Volg.Tik();
        Assert.Equal(2, _verzonden.Count);
        ControleerControllers();
    }

    [Fact]
    public async Task AdvCorrectieSeektNooitInEenAndereTitel()
    {
        // Harde eis: een volger in een andere titel krijgt geen Seek (dat overschrijft de hervatpositie van die titel).
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Verloop(16);
        Zet(_rol["eigenaar"], 2400);
        Zet(tv, 300, titel: Guid.NewGuid());
        Volg.Tik();
        Assert.Empty(_verzonden);
        var info = Assert.Single(Volg.Volgers(groep.GroupId));
        Assert.Equal(("gestopt", "andere_titel"), (info.Status, info.Reden));
    }

    [Fact]
    public async Task GespiegeldeSeekGaatNooitNaarEenVolgerInEenAndereTitel()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(_rol["eigenaar"], 2400);
        Zet(tv, 300, titel: Guid.NewGuid());
        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(2400 * Seconde), CancellationToken.None);
        Assert.Empty(_verzonden);
        Volg.Tik(); // binnen de rustperiode: nog niet stoppen
        Assert.Empty(_verzonden);
        Assert.Equal(1, Volg.Aantal(groep.GroupId));

        // Dezelfde titel: de Seek gaat wel.
        Zet(tv, 300);
        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(2400 * Seconde), CancellationToken.None);
        Assert.Equal("Seek", Assert.Single(_verzonden).Opdracht);
    }

    [Fact]
    public async Task R2SeekZonderTitelBijControllerGaatNietNaarAndereTitel()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        _rol["eigenaar"].NowPlayingItem = null; // de telefoon sloot de speler maar bleef in de groep
        Zet(tv, 300, titel: Guid.NewGuid());
        Verloop(16);
        Volg.Tik();
        var info = Assert.Single(Volg.Volgers(groep.GroupId));
        Assert.Equal(("gestopt", "titel_onbekend"), (info.Status, info.Reden));
        Manager.HandleRequest(_rol["lid"], new SeekGroupRequest(2400 * Seconde), CancellationToken.None);
        Assert.Empty(_verzonden);
    }

    [Fact]
    public async Task R2SeekZonderTitelBijControllerGaatNietBinnenDeRustperiode()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        _rol["eigenaar"].NowPlayingItem = null;
        Zet(tv, 300);
        Manager.HandleRequest(_rol["lid"], new SeekGroupRequest(2400 * Seconde), CancellationToken.None);
        Assert.Empty(_verzonden);
    }

    [Fact]
    public async Task R2UnpauseGaatNietNaarAndereTitel()
    {
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 300, pauze: true, titel: Guid.NewGuid());
        Manager.HandleRequest(_rol["lid"], new UnpauseGroupRequest(), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new PauseGroupRequest(), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new NextItemGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Empty(_verzonden);
        Verloop(6);
        Volg.Tik(); // geen herhaling van een pauzecommando in een andere titel
        Assert.Empty(_verzonden);
    }

    [Fact]
    public async Task R2PauzeTijdensWachtenBereiktVolger()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 10);
        _groep = new GroupInfoDto(_groep!.GroupId, _groep.GroupName, GroupStateType.Waiting, _groep.Participants, _groep.LastUpdatedAt);
        _stock.Setup(m => m.HandleRequest(It.IsAny<SessionInfo>(), It.IsAny<PauseGroupRequest>(), It.IsAny<CancellationToken>())); // upstream: Waiting blijft Waiting
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None);
        Assert.Equal("Pause", Assert.Single(_verzonden).Opdracht);
    }

    [Fact]
    public async Task PauzeDieUpstreamNegeertGaatNietNaarDeVolger()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 10);
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None); // Idle -> Paused: gespiegeld
        Assert.Single(_verzonden);
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None); // Paused -> Paused: genegeerd
        Assert.Single(_verzonden);
    }

    [Fact]
    public async Task WisselgevaarEenHerhalingDanNietSynchroonZonderNogEenCommando()
    {
        // Een client die Pause en Unpause allebei als wisselknop behandelt: de toestand verandert nooit.
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 10);
        Manager.HandleRequest(_rol["eigenaar"], new PauseGroupRequest(), CancellationToken.None);
        Assert.Single(_verzonden);

        Verloop(4);
        Volg.Tik();
        Assert.Single(_verzonden);
        Verloop(1);
        Zet(tv, 15);
        Volg.Tik();
        Assert.Equal(2, _verzonden.Count);
        Verloop(5);
        Volg.Tik();
        Assert.Equal(2, _verzonden.Count);
        var info = Assert.Single(Volg.Volgers(groep.GroupId));
        Assert.Equal(("niet_synchroon", "wisselgevaar"), (info.Status, info.Reden));
        Assert.Equal(0, Volg.Aantal(groep.GroupId));

        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(5 * Seconde), CancellationToken.None);
        Assert.Equal(2, _verzonden.Count);

        MeldAan("eigenaar");
        var diagnose = (await _h.Roep("watch.diagnostics", pad: new() { ["id"] = groep.GroupId.ToString() })).Json!;
        Volgt("WatchDiagnose", diagnose);
        var volger = Assert.Single(diagnose["followers"]!.AsArray())!;
        Assert.Equal(("niet_synchroon", FollowController.Label), ((string?)volger["status"], (string?)volger["label"]));
        ControleerControllers();
    }

    [Fact]
    public async Task EenSessieVanEenAnderAccountOfEenOnbekendeSessieGeeftHetzelfde403()
    {
        // (a) Geen orakel en nooit besturen op andermans sessie.
        var groep = Groep("eigenaar", "lid");
        var vreemd = Tv("vreemd");
        var vanLid = Tv("lid");
        var fout = await Koppel("eigenaar", groep.GroupId, vreemd);
        var onbekend = await _h.Roep("watch.followers.add", "{\"session_id\":\"bestaat-niet\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.GroupId.ToString() });
        var lid = await Koppel("eigenaar", groep.GroupId, vanLid);
        Assert.Equal([403, 403, 403], [fout.Status, onbekend.Status, lid.Status]);
        Assert.True(fout.Code == onbekend.Code && fout.Code == lid.Code);
        Assert.Equal("session_not_own", fout.Reden);
        Assert.Equal(0, Volg.Aantal(groep.GroupId));
        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(Seconde), CancellationToken.None);
        Assert.Empty(_verzonden);
    }

    [Fact]
    public async Task ZonderLidmaatschapSessieZonderBedieningOfAlInDeGroep()
    {
        var groep = Groep();
        var buiten = Tv("lid");
        var zonder = Tv("eigenaar", bediening: false);
        Assert.Equal(404, (await Koppel("lid", groep.GroupId, buiten)).Status); // geen lid van de groep
        var geenBediening = await Koppel("eigenaar", groep.GroupId, zonder);
        Assert.Equal(422, geenBediening.Status);
        Assert.Contains("geen_mediabesturing", geenBediening.Json!.ToJsonString(), StringComparison.Ordinal);
        _rol["eigenaar"].Capabilities = new ClientCapabilities { SupportsMediaControl = true };
        _rol["eigenaar"].SessionControllers = [Mock.Of<ISessionController>(c => c.SupportsMediaControl == true)];
        Assert.Equal(409, (await Koppel("eigenaar", groep.GroupId, _rol["eigenaar"])).Status); // een lidsessie is geen volger
        Assert.Equal(0, Volg.Aantal(groep.GroupId));

        var tv = Tv("eigenaar");
        Assert.Equal(201, (await Koppel("eigenaar", groep.GroupId, tv)).Status);
        Assert.Equal(201, (await Koppel("eigenaar", groep.GroupId, tv)).Status); // dezelfde groep: dezelfde koppeling
        Assert.Equal(1, Volg.Aantal(groep.GroupId));
    }

    [Fact]
    public async Task VerdwijntDeControllerDanStoptHetVolgenZonderLegeControllingSessionId()
    {
        // (b) De stopregel uit de opdracht: nooit terugvallen op een lege ID.
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        var verloren = new List<Guid>();
        Volg.VolgerVerloren += verloren.Add; // S-G4-11: de bewaking maakt hier een degraded-event (follower_lost) van
        _rol.Remove("eigenaar");
        Volg.Tik();
        var info = Assert.Single(Volg.Volgers(groep.GroupId));
        Assert.Equal(("gestopt", "controller_weg"), (info.Status, info.Reden));
        Assert.Equal([groep.GroupId], verloren);
        Manager.HandleRequest(_rol["lid"], new SeekGroupRequest(Seconde), CancellationToken.None);
        Manager.HandleRequest(_rol["lid"], new PauseGroupRequest(), CancellationToken.None);
        Assert.Empty(_verzonden);
        _sessies.Verify(s => s.SendPlaystateCommand(It.Is<string>(c => string.IsNullOrEmpty(c)), It.IsAny<string>(), It.IsAny<PlaystateRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessies.Verify(s => s.SendPlayCommand(It.Is<string>(c => string.IsNullOrEmpty(c)), It.IsAny<string>(), It.IsAny<PlayRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EenMisluktCommandoStoptHetVolgen()
    {
        var groep = Groep();
        var tv = Tv("eigenaar");
        await Koppel("eigenaar", groep.GroupId, tv);
        Zet(tv, 10);
        _sessies.Setup(s => s.SendPlaystateCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<PlaystateRequest>(), It.IsAny<CancellationToken>()))
            .Throws<InvalidOperationException>();
        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(Seconde), CancellationToken.None);
        Assert.Equal("commando_mislukt", Assert.Single(Volg.Volgers(groep.GroupId)).Reden);
    }

    [Fact]
    public async Task VolgbareSessiesToontAlleenEigenSessiesMetBedieningBuitenDeGroep()
    {
        // (d) E11: geen lidsessies, geen sessies zonder bediening, geen sessies van anderen.
        var groep = Groep("eigenaar", "lid");
        var tv = Tv("eigenaar");
        Tv("eigenaar", bediening: false);
        Tv("lid");
        await Koppel("eigenaar", groep.GroupId, tv);
        MeldAan("eigenaar");
        var antwoord = await _h.Roep("watch.followable");
        Assert.Equal(200, antwoord.Status);
        Volgt("WatchVolgbaar", antwoord.Json);
        var item = Assert.Single(antwoord.Json!["items"]!.AsArray())!;
        Assert.Equal((tv.Id, groep.GroupId.ToString()), ((string?)item["session_id"], (string?)item["following_group_id"]));
    }

    [Fact]
    public async Task OntkoppelenDoorDeEigenaarVanDeSessieDeGroepseigenaarEnNietDoorEenAnder()
    {
        var groep = Groep("eigenaar", "lid", "vreemd");
        var tvLid = Tv("lid");
        await Koppel("lid", groep.GroupId, tvLid);
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString(), ["sessionId"] = tvLid.Id };
        MeldAan("vreemd");
        Assert.Equal(404, (await _h.Roep("watch.followers.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad)).Status);
        Assert.Equal(1, Volg.Aantal(groep.GroupId));
        MeldAan("lid");
        var weg = await _h.Roep("watch.followers.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad);
        Assert.Equal((200, "gestopt"), (weg.Status, (string?)weg.Json!["status"]));
        Manager.HandleRequest(_rol["eigenaar"], new SeekGroupRequest(Seconde), CancellationToken.None);
        Assert.Empty(_verzonden);

        await Koppel("lid", groep.GroupId, tvLid);
        MeldAan("eigenaar"); // de groepseigenaar mag een volger van een lid loskoppelen
        Assert.Equal(200, (await _h.Roep("watch.followers.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad)).Status);
    }

    [Fact]
    public async Task GroepenToontHetAantalActieveVolgers()
    {
        var groep = Groep();
        await Koppel("eigenaar", groep.GroupId, Tv("eigenaar"));
        MeldAan("eigenaar");
        var lijst = (await _h.Roep("watch.groups")).Json!;
        Volgt("WatchGroepen", lijst);
        Assert.Equal(1, (int)lijst["items"]![0]!["followers_count"]!);
    }

    [Fact]
    public async Task KindVolgtAlleenAlsLidEnKrijgtNooitEenWachtrijDieHetNietMagZien()
    {
        // (e) De decorator weigert stil wat het kind niet mag zien; dan is er ook niets om naar de volger te spiegelen.
        const string Titel = "Synthetische titel boven de leeftijdsgrens";
        var zwaar = new ProefFilm { Id = Guid.NewGuid(), Name = Titel, Voor = u => u.MaxParentalRatingScore is null };
        var licht = new ProefFilm { Id = Guid.NewGuid(), Name = "Synthetische tekenfilm" };
        _h.Bibliotheek.Setup(b => b.GetItemById(zwaar.Id)).Returns(zwaar);
        _h.Bibliotheek.Setup(b => b.GetItemById(licht.Id)).Returns(licht);
        var groep = Groep("verzorger");
        var tvKind = Tv("kind");
        Assert.Equal(404, (await Koppel("kind", groep.GroupId, tvKind)).Status); // nog geen lid
        Manager.JoinGroup(_rol["kind"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Equal(201, (await Koppel("kind", groep.GroupId, tvKind)).Status);

        Manager.HandleRequest(_rol["verzorger"], new PlayGroupRequest([zwaar.Id], 0, 0), CancellationToken.None);
        Assert.Empty(_verzonden);
        Manager.HandleRequest(_rol["verzorger"], new PlayGroupRequest([licht.Id], 0, 0), CancellationToken.None);
        Assert.Equal(("play", _rol["kind"].Id, tvKind.Id), (_verzonden[0].Soort, _verzonden[0].Controller, _verzonden[0].Sessie));

        // Haalt de kinderbewaking het kind uit de groep, dan stopt ook zijn volger.
        Manager.LeaveGroup(_rol["kind"], new LeaveGroupRequest(), CancellationToken.None);
        Volg.Tik();
        Assert.Equal("controller_weg", Assert.Single(Volg.Volgers(groep.GroupId)).Reden);
        var aantal = _verzonden.Count;
        Manager.HandleRequest(_rol["verzorger"], new SeekGroupRequest(Seconde), CancellationToken.None);
        Assert.Equal(aantal, _verzonden.Count);
        Assert.DoesNotContain(Titel, string.Join("|", _verzonden), StringComparison.Ordinal);
        ControleerControllers();
    }

    [Fact]
    public void RoutesStaanInHetContractEnDeBouwerKentDeSchemas()
    {
        var spec = OpenApiBouwer.Bouw();
        foreach (var route in new[] { "watch.followable", "watch.followers.add", "watch.followers.remove" })
        {
            Assert.NotNull(RouteTable.Zoek(route));
        }

        foreach (var schema in new[] { "WatchVolgbaar", "WatchVolger", "WatchVolgerVerzoek" })
        {
            Assert.NotNull(spec["components"]!["schemas"]![schema]);
        }
    }

    private static void Volgt(string schema, JsonNode? antwoord) =>
        WatchPrivacyTests.VolgtSchema(OpenApiBouwer.Bouw()["components"]!["schemas"]![schema]!, antwoord, schema);
}
