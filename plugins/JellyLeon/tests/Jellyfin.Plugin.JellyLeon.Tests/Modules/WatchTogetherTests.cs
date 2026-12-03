using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Events.Users;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

public sealed class WatchTogetherTests : IDisposable
{
    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<string, GroupInfoDto> _groepen = [];
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly Harnas _h;
    private readonly SessionInfo _lid;
    private readonly SessionInfo _kijker;

    public WatchTogetherTests()
    {
        _lid = Sessie("Lid");
        _kijker = Sessie("Kijker");
        _sessies.SetupGet(s => s.Sessions).Returns([_lid, _kijker]);
        _stock.Setup(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()))
            .Returns((SessionInfo s, NewGroupRequest r, CancellationToken _) =>
                _groepen[s.Id] = new GroupInfoDto(Guid.NewGuid(), r.GroupName, GroupStateType.Idle, [s.UserName], DateTime.UnixEpoch));
        _stock.Setup(m => m.GetGroup(It.IsAny<SessionInfo>(), It.IsAny<Guid>())).Returns((SessionInfo _, Guid id) =>
            _groepen.Values.FirstOrDefault(g => g.GroupId == id)!);
        _stock.Setup(m => m.ListGroups(It.IsAny<SessionInfo>(), It.IsAny<ListGroupsRequest>())).Returns(() => _groepen.Values.ToList());
        _stock.Setup(m => m.IsUserActive(It.IsAny<Guid>())).Returns((Guid id) => id == _lid.UserId && _groepen.ContainsKey(_lid.Id));
        _stock.Setup(m => m.LeaveGroup(It.IsAny<SessionInfo>(), It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, LeaveGroupRequest _, CancellationToken _) => _groepen.Remove(s.Id));
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Zet("watch", true);
    }

    public void Dispose() => _h.Dispose();
    private ISyncPlayManager Manager => _h.Dienst<ISyncPlayManager>();
    private WatchTogetherModule Module => _h.Dienst<WatchTogetherModule>();
    private IEnumerable<string?> Redenen => _h.Dienst<Outbox>().Lees(0, 200).Events
        .Where(e => (string?)e["event_type"] == "media.watchgroup.ended").Select(e => (string?)e["payload"]!["detected_by"]);

    private SessionInfo Sessie(string naam)
    {
        // Volwassen huishoudaccount: ziet een groep met de standaardzichtbaarheid huishouden (BG-11).
        var account = new User(naam, "proef", "proef");
        _accounts[account.Id] = account;
        return new(_sessies.Object, NullLogger.Instance) { Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = naam };
    }
    private void MeldAan(SessionInfo s, bool beheer = false, bool recht = true) => _h.Sessies.Wie = new SessieIdentiteit(s.UserId, beheer, false, recht);
    private GroupInfoDto Nieuw() => Manager.NewGroup(_lid, new NewGroupRequest("Proefgroep"), CancellationToken.None);
    private Task<Antwoord> Diagnose(Guid id) => _h.Roep("watch.diagnostics", pad: new() { ["id"] = id.ToString() });

    [Fact]
    public async Task NietLidZietDezelfde404AlsBijEenOnbekendeGroep()
    {
        var groep = Nieuw();
        MeldAan(_kijker);
        var lijst = await _h.Roep("watch.groups");
        Assert.Equal(200, lijst.Status);
        Assert.False((bool)Assert.Single(lijst.Json!["items"]!.AsArray())!["is_member"]!);
        var bekend = await Diagnose(groep.GroupId);
        var onbekend = await Diagnose(Guid.NewGuid());
        Assert.Equal(404, bekend.Status);
        Assert.Equal(onbekend.Status, bekend.Status);
        foreach (var veld in new[] { "code", "message", "details" })
        {
            Assert.Equal(onbekend.Json![veld]!.ToJsonString(), bekend.Json![veld]!.ToJsonString());
        }

        MeldAan(_lid);
        Assert.Equal(200, (await Diagnose(groep.GroupId)).Status);
        MeldAan(_kijker, beheer: true);
        Assert.Equal(200, (await Diagnose(groep.GroupId)).Status);
        MeldAan(_kijker, recht: false);
        Assert.Equal(403, (await _h.Roep("watch.groups")).Status);
        Assert.Equal(403, (await _h.Roep("watch.purge")).Status);
    }

    [Fact]
    public async Task DeEtagHoortBijDeGroepsmetadataEnVerandertNaOntkoppeling()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        var pagina = await _h.Roep("watch.groups");
        var item = Assert.Single(pagina.Json!["items"]!.AsArray())!;
        Assert.True((bool)item["is_owner"]!);
        Assert.Equal("huishouden", (string?)item["visibility"]);
        var etag = (string?)item["etag"];
        Assert.False(string.IsNullOrEmpty(etag));
        Assert.Equal(etag, Module.LeesMeta(groep.GroupId, _kijker.UserId).Etag);
        Module.VerwijderGebruiker(_lid.UserId);
        Assert.NotEqual(etag, Module.LeesMeta(groep.GroupId, _lid.UserId).Etag);
    }

    [Fact]
    public void TweedeNewGroupSessieEindeEnHerstartRuimenElkeGroepOp()
    {
        var eerste = Nieuw();
        var tweede = Nieuw();
        Assert.Equal([tweede.GroupId], Module.Actief());
        Assert.Equal(["reconcile"], Redenen);
        _groepen.Remove(_lid.Id); // De interne LeaveGroup van upstream gaat buiten de decorator om.
        ((WatchDecorator)Manager).ControleerSessies(_lid);
        Assert.Empty(Module.Actief());
        var laatste = Nieuw();
        var herstart = new WatchTogetherModule(_h.Dienst<JlPaths>(), _h.Dienst<SecretStore>(), _h.Dienst<Outbox>(), _h.Schakelaars);
        herstart.Start(_h.Klok.Nu);
        herstart.Start(_h.Klok.Nu);
        Assert.Empty(herstart.Actief());
        Assert.Equal(["reconcile", "session_ended", "startup"], Redenen);
        Assert.NotEqual(eerste.GroupId, laatste.GroupId);
    }

    [Fact]
    public async Task VijftigGesimuleerdeGroepswisselsSessiesEnHerstartsHebbenGeenWeesmetadata()
    {
        var peiling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _sessies.SetupGet(s => s.Sessions).Returns(() => { peiling.TrySetResult(); return [_lid, _kijker]; });
        EventHandler<SessionEventArgs>? einde = null;
        _sessies.SetupAdd(s => s.SessionEnded += It.IsAny<EventHandler<SessionEventArgs>>())
            .Callback<EventHandler<SessionEventArgs>>(handler => einde = handler);
        // De drie detectiepaden krijgen elk hun eigen meetmoment. De laatste proef geeft de echte 30s-timer een tik.
        var klok = new Mock<TimeProvider> { CallBase = true };
        klok.Setup(k => k.GetUtcNow()).Returns(() => _h.Klok.Nu);
        Action? tik = null;
        klok.Setup(k => k.CreateTimer(It.IsAny<TimerCallback>(), It.IsAny<object?>(), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30)))
            .Returns((TimerCallback callback, object? staat, TimeSpan _, TimeSpan _) =>
            {
                tik = () => callback(staat);
                return Mock.Of<ITimer>();
            });
        using var bewaking = ActivatorUtilities.CreateInstance<WatchBewaking>(_h.Diensten, klok.Object);
        await bewaking.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await peiling.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            for (var i = 0; i < 50; i++)
            {
                Nieuw();
                var tweede = Nieuw();
                Assert.Equal([tweede.GroupId], Module.Actief());
                _groepen.Remove(_lid.Id);
                einde!(_sessies.Object, new SessionEventArgs { SessionInfo = _lid });
                Assert.Empty(Module.Actief());
                Nieuw();
                _groepen.Clear();
                var herstart = new WatchTogetherModule(_h.Dienst<JlPaths>(), _h.Dienst<SecretStore>(), _h.Dienst<Outbox>(), _h.Schakelaars);
                herstart.Start(_h.Klok.Nu);
                Assert.Empty(herstart.Actief());
            }

            Assert.Equal(Enumerable.Range(0, 50).SelectMany(_ => new[] { "reconcile", "session_ended", "startup" }), Redenen);

            var zonderEindmelding = Nieuw();
            _groepen.Remove(_lid.Id);
            peiling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.NotNull(tik);
            tik();
            await peiling.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.False(((WatchDecorator)Manager).IsLid(zonderEindmelding.GroupId, _lid.UserId));
            Assert.Empty(Module.Actief());
            einde!(_sessies.Object, new SessionEventArgs { SessionInfo = _lid });
            Assert.Equal(151, Redenen.Count());
            Assert.Equal("reconcile", Redenen.Last());
        }
        finally
        {
            await bewaking.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void GeweigerdeJoinVerleentGeenLidmaatschapEnEenGemisteSessieWordtHersteld()
    {
        var groep = Nieuw();
        var join = new JoinGroupRequest(groep.GroupId);
        _stock.Setup(m => m.JoinGroup(_kijker, join, CancellationToken.None));
        Manager.JoinGroup(_kijker, join, CancellationToken.None);
        Assert.False(((WatchDecorator)Manager).IsLid(groep.GroupId, _kijker.UserId));
        Assert.Equal([groep.GroupId], Module.Actief());
        _groepen.Remove(_lid.Id);
        ((WatchDecorator)Manager).ControleerSessies(null);
        Assert.Empty(Module.Actief());
        Assert.Equal(["reconcile"], Redenen);
    }

    [Fact]
    public async Task BevestigdeJoinGeeftLidmaatschapTotDeEigenSessieVertrekt()
    {
        var groep = Nieuw();
        var join = new JoinGroupRequest(groep.GroupId);
        _stock.Setup(m => m.JoinGroup(_kijker, join, CancellationToken.None)).Callback(() =>
        {
            _groepen[_lid.Id] = new GroupInfoDto(groep.GroupId, groep.GroupName, groep.State, [_lid.UserName, _kijker.UserName], groep.LastUpdatedAt);
        });
        Manager.JoinGroup(_kijker, join, CancellationToken.None);
        MeldAan(_kijker);
        Assert.Equal(200, (await Diagnose(groep.GroupId)).Status);
        Manager.LeaveGroup(_kijker, new LeaveGroupRequest(), CancellationToken.None);
        Assert.Equal(404, (await Diagnose(groep.GroupId)).Status);
        Assert.Equal([groep.GroupId], Module.Actief());
    }

    [Fact]
    public async Task GelijktijdigeNewGroupVoorEenSessieBehoudtEenActieveGroep()
    {
        var groepen = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Nieuw, TestContext.Current.CancellationToken)));
        var actief = Assert.Single(Module.Actief());
        Assert.Contains(groepen, g => g.GroupId == actief);
        Assert.Equal(3, Redenen.Count(r => r == "reconcile"));
        Assert.Equal(actief, Assert.Single(Manager.ListGroups(_lid, new ListGroupsRequest())).GroupId);
    }

    [Fact]
    public void VerlopenGroepenWordenNaDeIngesteldeBewaartermijnOpgeruimd()
    {
        _h.Schakelaars.GroepBewaarUren = 2;
        var eerste = Nieuw();
        var tweede = Nieuw();
        var pad = _h.Dienst<JlPaths>().ModuleDb(Module.Slug);
        var eigen = new JlDatabase(_h.Dienst<JlPaths>(), pad, []);
        long Aantal(Guid id) => eigen.Met(v => JlDatabase.Getal(v, "SELECT count(*) FROM wt_group_meta WHERE group_id=$id", ("$id", id.ToString("N"))));
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddHours(2).AddSeconds(-1));
        Assert.Equal(1, Aantal(eerste.GroupId));
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddHours(2));
        Assert.Equal(0, Aantal(eerste.GroupId));
        Assert.Equal(1, Aantal(tweede.GroupId));
        Assert.Single(Redenen);
    }

    [Fact]
    public async Task ModuleUitGeeftUpstreamObjectenEnOpentGeenModuledatabase()
    {
        _h.Schakelaars.Zet("watch", false);
        var groep = Nieuw();
        Assert.Same(_groepen[_lid.Id], groep);
        Assert.Same(groep, Assert.Single(Manager.ListGroups(_lid, new ListGroupsRequest())));
        Assert.Same(groep, Manager.GetGroup(_lid, groep.GroupId));
        Assert.True(Manager.IsUserActive(_lid.UserId));
        var join = new JoinGroupRequest(groep.GroupId);
        var speel = Mock.Of<IGroupPlaybackRequest>();
        _stock.Setup(m => m.JoinGroup(_kijker, join, CancellationToken.None));
        _stock.Setup(m => m.HandleRequest(_lid, speel, CancellationToken.None));
        Manager.JoinGroup(_kijker, join, CancellationToken.None);
        Manager.HandleRequest(_lid, speel, CancellationToken.None);
        Manager.LeaveGroup(_lid, new LeaveGroupRequest(), CancellationToken.None);
        _stock.Verify(m => m.HandleRequest(_lid, speel, CancellationToken.None), Times.Once);
        Assert.Empty(_groepen);
        Assert.False(File.Exists(_h.Dienst<JlPaths>().ModuleDb(Module.Slug)));
        Assert.Equal(404, (await _h.Roep("watch.capabilities")).Status);
        _h.Sessies.Wie = null;
        Assert.Equal(401, (await _h.Roep("watch.capabilities")).Status);
    }

    [Theory]
    [InlineData(true, "down")]
    [InlineData(false, "degraded")]
    public async Task InactieveDecoratorGeeftWerkelijkeConnectorstatusEnEenEvent(bool gast, string status)
    {
        using var h = new Harnas(extraDiensten: diensten => diensten.AddSingleton(_stock.Object));
        h.Schakelaars.Zet("watch", true);
        if (gast)
        {
            h.Schakelaars.Gasten.Add(_kijker.UserId);
        }
        h.Gebruikers.Setup(g => g.GetUsers()).Returns([]);
        h.Koppel();
        var health = await h.RoepHub("connector.health", h.Hub.Token(h.Klok.Nu));
        var check = Assert.Single(health.Json!["checks"]!.AsArray(), c => (string?)c!["name"] == "watch_together")!;
        Assert.Equal(status, (string?)check["status"]);
        if (gast)
        {
            Assert.Equal("down", (string?)health.Json["status"]);
        }

        var cap = await h.Roep("watch.capabilities");
        Assert.False((bool)cap.Json!["decorator_active"]!);
        Assert.False((bool)cap.Json["features"]!["privacy"]!);
        Assert.Equal("uit", (string?)cap.Json["features"]!["laggard_policy"]); // B03-025: zonder decorator geen route 1
        Assert.Equal(status, (string?)cap.Json["health"]);
        Assert.Single(h.Dienst<Outbox>().Lees(0, 20).Events, e => (string?)e["event_type"] == "media.watchgroup.degraded");
    }

    [Fact]
    public void OokZonderGastenVereistEenKinderprofielEenActieveDecorator()
    {
        using var h = new Harnas(extraDiensten: diensten => diensten.AddSingleton(_stock.Object));
        var kind = new User("proefkind", "proef", "proef") { MaxParentalRatingScore = 10 };
        h.Gebruikers.Setup(g => g.GetUsers()).Returns([kind]);
        h.Gebruikers.Setup(g => g.GetUserById(kind.Id)).Returns(kind);
        Assert.Equal((false, "down"), h.Dienst<WatchBewaking>().Meet());
    }

    private string Venster() => Guid.NewGuid().ToString();

    private static string TelemetrieBody(Guid groep, string venster, string start = "2026-11-11T09:59:50Z", string extra = "", int p95 = 40) =>
        $$"""{"group_id":"{{groep}}","window_id":"{{venster}}","window_started_at":"{{start}}","window_s":10,"samples":10,"drift_ms":{"p50":12,"p95":{{p95}},"max":55},"corrections":{"speed":1,"skip":0},"buffer_events":2,"player":"htmlvideoplayer","settings_seed":"wt-1"{{extra}}}""";

    private Task<Antwoord> Telemetrie(Guid groep, string? venster = null, string? body = null, string? sleutel = null)
    {
        venster ??= Venster();
        return _h.Roep("watch.telemetry", body ?? TelemetrieBody(groep, venster), ["Idempotency-Key: " + (sleutel ?? venster)]);
    }

    private long Metingen(string tabel = "wt_metric_agg") => File.Exists(_h.Dienst<JlPaths>().ModuleDb(Module.Slug))
        ? new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), []).Met(v => JlDatabase.Getal(v, "SELECT count(*) FROM " + tabel))
        : 0;

    [Fact]
    public async Task HerhaaldeWindowIdGeeft204ZonderTweedeRij()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        var venster = Venster();
        var eerste = await Telemetrie(groep.GroupId, venster);
        Assert.Equal(204, eerste.Status);
        Assert.Equal(1, Metingen());
        // Een herhaling binnen 10 s is geen nieuwe melding maar hetzelfde antwoord, ook zonder tweede telling.
        var opnieuw = await Telemetrie(groep.GroupId, venster);
        Assert.Equal(204, opnieuw.Status);
        Assert.Equal("true", opnieuw.Kop["Idempotent-Replay"]);
        Assert.Equal(1, Metingen());
        // Dezelfde sleutel met een ander lichaam is geen herhaling.
        Assert.Equal(422, (await Telemetrie(groep.GroupId, venster, TelemetrieBody(groep.GroupId, venster, p95: 41))).Status);
        Assert.Equal(1, Metingen());
    }

    [Fact]
    public async Task TweedeMeldingBinnenTienSecondenGeeftRateLimitedPerGebruikerOngeachtDeviceId()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        Assert.Equal(204, (await Telemetrie(groep.GroupId)).Status);
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(9);
        var venster = Venster();
        var geweigerd = await Telemetrie(groep.GroupId, venster);
        Assert.Equal(429, geweigerd.Status);
        Assert.Equal("rate_limited", geweigerd.Code);
        Assert.Equal("1", geweigerd.Kop["Retry-After"]);
        Assert.Equal(1, Metingen());
        // V-049: dezelfde gebruiker met een ander DeviceId (de client kiest die zelf) omzeilt de grens niet.
        _h.Sessies.Wie = new SessieIdentiteit(_lid.UserId, false, false, true, ApparaatId: "tweede-apparaat");
        Assert.Equal(429, (await Telemetrie(groep.GroupId)).Status);
        Assert.Equal(1, Metingen());
        // Een 429 wordt niet onder de sleutel bewaard: na het interval slaagt hetzelfde window_id.
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(1);
        var later = await Telemetrie(groep.GroupId, venster);
        Assert.Equal(204, later.Status);
        Assert.False(later.Kop.ContainsKey("Idempotent-Replay"));
        Assert.Equal(2, Metingen());
    }

    [Fact]
    public async Task NietLidEnOnbekendeGroepGevenDezelfde404ZonderRij()
    {
        var groep = Nieuw();
        MeldAan(_kijker);
        var bekend = await Telemetrie(groep.GroupId);
        var onbekend = await Telemetrie(Guid.NewGuid());
        Assert.Equal(404, bekend.Status);
        foreach (var veld in new[] { "code", "message", "details" })
        {
            Assert.Equal(onbekend.Json![veld]!.ToJsonString(), bekend.Json![veld]!.ToJsonString());
        }

        MeldAan(_kijker, beheer: true);
        Assert.Equal(404, (await Telemetrie(groep.GroupId)).Status);
        Assert.Equal(0, Metingen());
        _h.Schakelaars.Zet("watch", false);
        MeldAan(_lid);
        Assert.Equal(404, (await Telemetrie(groep.GroupId)).Status);
    }

    [Fact]
    public async Task TeGrootLichaamWordtGeweigerdVoorVerwerking()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        var groot = new byte[1024 * 1024 + 1];
        Array.Fill(groot, (byte)' ');
        foreach (var chunked in new[] { false, true })
        {
            var antwoord = await _h.Roep("watch.telemetry", ruw: groot, chunked: chunked, kop: ["Idempotency-Key: " + Guid.NewGuid()]);
            Assert.Equal(413, antwoord.Status);
        }

        Assert.Equal(0, Metingen());
    }

    [Theory]
    [InlineData("""{"group_id":"x"}""")]
    [InlineData("""{"zomaar":1}""")]
    public async Task OnvolledigeOfOnbekendeVeldenGeven422(string body)
    {
        MeldAan(_lid);
        Assert.Equal(422, (await _h.Roep("watch.telemetry", body, ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        Assert.Equal(0, Metingen());
    }

    [Fact]
    public async Task OngeldigeWaardenGeven422EnNiets()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        // Extra veld (zoals een titel), verkeerde volgorde, tijd ver buiten nu en een sleutel die niet de window_id is.
        var gevallen = new (Func<string, string> Body, bool EigenSleutel)[]
        {
            (w => TelemetrieBody(groep.GroupId, w, extra: ",\"title\":\"Geheime film\""), false),
            (w => TelemetrieBody(groep.GroupId, w, p95: 5), false),
            (w => TelemetrieBody(groep.GroupId, w, start: "2026-10-01T00:00:00Z"), false),
            (w => TelemetrieBody(groep.GroupId, w), true),
            (w => TelemetrieBody(groep.GroupId, w, start: "2026-11-11T09:59:50"), false),
            (w => TelemetrieBody(groep.GroupId, w, start: "11/11/2026 09:59:50 +00:00"), false),
        };
        foreach (var (body, eigenSleutel) in gevallen)
        {
            var w = Venster();
            Assert.Equal(422, (await Telemetrie(groep.GroupId, w, body(w), eigenSleutel ? Venster() : null)).Status);
        }

        Assert.Equal(0, Metingen());
    }

    [Fact]
    public async Task OpgeslagenMetingBevatAlleenAantallenTijdenEnVasteWoorden()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        Assert.Equal(204, (await Telemetrie(groep.GroupId)).Status);
        var db = new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), []);
        var rij = db.Met(v => JlDatabase.Rijen(v, "SELECT * FROM wt_metric_agg").Single());
        Assert.Equal(15, rij.Length);
        var bytes = await File.ReadAllBytesAsync(_h.Dienst<JlPaths>().ModuleDb(Module.Slug), TestContext.Current.CancellationToken);
        foreach (var naam in new[] { _lid.UserName, _lid.UserId.ToString("N"), _lid.UserId.ToString("D"), "Proefgroep" })
        {
            Assert.True(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(naam)) < 0, naam);
        }

        Assert.Equal(2, Module.TelGebruiker(_lid.UserId));
    }

    [Fact]
    public async Task MetingenVerdwijnenBijVerwijderenVanDeGebruikerEnBijPurge()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        Assert.Equal(204, (await Telemetrie(groep.GroupId)).Status);
        Assert.Equal(2, Module.TelGebruiker(_lid.UserId));
        await _h.Dienst<IEventConsumer<UserDeletedEventArgs>>().OnEvent(new UserDeletedEventArgs(new User("Lid", "proef", "proef") { Id = _lid.UserId }));
        Assert.Equal(0, Module.TelGebruiker(_lid.UserId));
        Assert.Equal(0, Metingen());
        MeldAan(_lid);
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(10);
        Assert.Equal(204, (await Telemetrie(groep.GroupId)).Status);
        MeldAan(_kijker, beheer: true);
        var wis = await _h.Roep("watch.purge", """{"confirm":"WISSEN"}""", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(1, (int)wis.Json!["deleted"]!["wt_metric_agg"]!);
        Assert.Equal(0, Metingen());
    }

    [Fact]
    public async Task RuweVensterenBlijven30DagenDaarnaDaggemiddeldenTot180Dagen()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        Assert.Equal(204, (await Telemetrie(groep.GroupId)).Status);
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddDays(30).AddSeconds(-1));
        Assert.Equal(1, Metingen());
        Assert.Equal(0, Metingen("wt_metric_dag"));
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddDays(30).AddSeconds(1));
        Assert.Equal(0, Metingen());
        Assert.Equal(1, Metingen("wt_metric_dag"));
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddDays(179));
        Assert.Equal(1, Metingen("wt_metric_dag"));
        Module.VerzendEnRuimOp(_h.Klok.Nu.AddDays(182));
        Assert.Equal(0, Metingen("wt_metric_dag"));
    }

    [Fact]
    public async Task CapabilitiesMeldenTelemetrieEnSyncSeedUitDeInstelling()
    {
        MeldAan(_lid);
        var aan = (await _h.Roep("watch.capabilities")).Json!["features"]!;
        Assert.True((bool)aan["telemetry"]!);
        Assert.True((bool)aan["sync_seed"]!);
        Assert.Equal("plugin", (string?)aan["laggard_policy"]);
        _h.Schakelaars.SyncSeedAan = false;
        var uit = (await _h.Roep("watch.capabilities")).Json!["features"]!;
        Assert.False((bool)uit["sync_seed"]!);
        Assert.True((bool)uit["telemetry"]!);
    }

    [Fact]
    public async Task DiagnoseGeeftExactDeVeldenVanHetGepubliceerdeSchema()
    {
        var groep = Nieuw();
        MeldAan(_lid);
        var antwoord = await Diagnose(groep.GroupId);
        Assert.Equal(200, antwoord.Status);
        var schema = OpenApiBouwer.Bouw()["components"]!["schemas"]!["WatchDiagnose"]!;
        Assert.Equal(schema["required"]!.AsArray().Select(n => (string)n!).Order(), antwoord.Json!.AsObject().Select(p => p.Key).Order());
        var deelnemer = Assert.Single(antwoord.Json["participants"]!.AsArray())!.AsObject();
        var item = schema["properties"]!["participants"]!["items"]!;
        Assert.Equal(item["required"]!.AsArray().Select(n => (string)n!).Order(), deelnemer.Select(p => p.Key).Order());
        Assert.Equal(item["properties"]!.AsObject().Select(p => p.Key).Order(), deelnemer.Select(p => p.Key).Order());
    }

    [Fact]
    public async Task UserDeletedEnPurgeBewarenKijkgegevensEnMediaGuardVoortgang()
    {
        var bewakers = new[] { ("jellyfin.db", "CREATE TABLE UserData(Played INTEGER, Position INTEGER); INSERT INTO UserData VALUES(1,1900)"),
            ("mediaguard.db", "CREATE TABLE Jobs(Voortgang INTEGER); INSERT INTO Jobs VALUES(62)") };
        var paden = bewakers.Select(x => Path.Combine(_h.Map, x.Item1)).ToArray();
        for (var i = 0; i < paden.Length; i++)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paden[i], Pooling = false }.ToString());
            await db.OpenAsync(TestContext.Current.CancellationToken);
            JlDatabase.Voer(db, bewakers[i].Item2);
        }

        string[] Hashes() => paden.Select(p => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)))).ToArray();
        var vooraf = Hashes();
        _h.Schakelaars.Gasten.Add(_lid.UserId);
        var groep = Nieuw();
        Assert.Equal(1, Module.TelGebruiker(_lid.UserId));
        await _h.Dienst<IEventConsumer<UserDeletedEventArgs>>().OnEvent(new UserDeletedEventArgs(new User("Lid", "proef", "proef") { Id = _lid.UserId }));
        Assert.Equal(0, Module.TelGebruiker(_lid.UserId));
        Assert.Empty(_h.Schakelaars.Gasten);
        Assert.False(Module.LeesMeta(groep.GroupId, _lid.UserId).Eigenaar);
        var bytes = await File.ReadAllBytesAsync(_h.Dienst<JlPaths>().ModuleDb(Module.Slug), TestContext.Current.CancellationToken);
        Assert.False(bytes.AsSpan().IndexOf(_lid.UserId.ToByteArray()) >= 0);
        foreach (var vorm in new[] { "N", "D" })
        {
            Assert.False(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(_lid.UserId.ToString(vorm))) >= 0);
        }

        MeldAan(_kijker, beheer: true);
        const string body = """{"confirm":"WISSEN"}""";
        Assert.Equal(400, (await _h.Roep("watch.purge", body)).Status);
        var kop = new[] { "Idempotency-Key: " + Guid.NewGuid() };
        var wis = await _h.Roep("watch.purge", body, kop);
        Assert.Equal(202, wis.Status);
        Assert.Equal(1, (int)wis.Json!["deleted"]!["wt_group_meta"]!);
        Assert.Null(_h.Dienst<SecretStore>().Lees("wt-hmac.key"));
        var opnieuw = await _h.Roep("watch.purge", body, kop);
        Assert.Equal(wis.Json.ToJsonString(), opnieuw.Json!.ToJsonString());
        Assert.Equal("true", opnieuw.Kop["Idempotent-Replay"]);
        Assert.Equal(vooraf, Hashes());
    }
}
