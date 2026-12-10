using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-11 (B03-029 serverdeel, JLT-09 deel connector en events): <c>watch_together_stats</c>, de events started en blocked (en degraded voor
/// groepen) en de koppelcontrole met MediaGuard (G8), door de echte registratie en de Hub-routes heen. Alleen nagebootste sessies en
/// simulators; geen echte NAS, Hub of MediaGuard.
/// </summary>
public sealed class WatchConnectorTests : IDisposable
{
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private static readonly string[] _rollen = ["eigenaar", "lid", "vpn", "extern", "gast", "kind"];
    private static readonly string[] _statsSleutels = ["id", "type", "observed_at", "active_groups", "participants", "followers", "vpn_participants", "external_participants",
        "transcoding_participants", "p95_drift_ms_24h", "laggard_events_24h", "decorator_active", "decorator_status"];

    // Documentatieadressen (RFC 5737/6598): het nepnetwerk noemt alleen 192.0.2.0/24 lokaal.
    private static readonly Dictionary<string, string> _adres = new() { ["vpn"] = "100.64.0.7", ["extern"] = "198.51.100.7" };

    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly Dictionary<string, SessionInfo> _rol = [];
    private readonly Harnas _h;
    private GroupInfoDto? _groep;

    public WatchConnectorTests()
    {
        foreach (var rol in _rollen)
        {
            var account = new User("naam_" + rol, "proef", "proef");
            _accounts[account.Id] = account;
            _rol[rol] = new SessionInfo(_sessies.Object, NullLogger.Instance)
            {
                Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = "naam_" + rol, RemoteEndPoint = _adres.GetValueOrDefault(rol, "192.0.2.10"),
            };
        }

        _accounts[_rol["kind"].UserId].MaxParentalRatingScore = 10;
        _sessies.SetupGet(s => s.Sessions).Returns(() => _rol.Values.ToList());
        _sessies.Setup(s => s.SendSyncPlayGroupUpdate(It.IsAny<string>(), It.IsAny<GroupUpdate<string>>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _stock.Setup(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()))
            .Returns((SessionInfo s, NewGroupRequest r, CancellationToken _) => _groep = new GroupInfoDto(Guid.NewGuid(), r.GroupName, GroupStateType.Idle, [s.UserName], DateTime.UnixEpoch));
        _stock.Setup(m => m.GetGroup(It.IsAny<SessionInfo>(), It.IsAny<Guid>())).Returns((SessionInfo _, Guid id) => _groep?.GroupId == id ? _groep : null!);
        _stock.Setup(m => m.ListGroups(It.IsAny<SessionInfo>(), It.IsAny<ListGroupsRequest>())).Returns(() => _groep is null ? [] : [_groep]);
        _stock.Setup(m => m.IsUserActive(It.IsAny<Guid>())).Returns(true);
        _stock.Setup(m => m.JoinGroup(It.IsAny<SessionInfo>(), It.IsAny<JoinGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, JoinGroupRequest r, CancellationToken _) =>
                _groep = new GroupInfoDto(_groep!.GroupId, _groep.GroupName, _groep.State, [.. _groep.Participants, s.UserName], _groep.LastUpdatedAt));
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton(Mock.Of<MediaBrowser.Common.Net.INetworkManager>(n =>
                n.IsInLocalNetwork(It.Is<System.Net.IPAddress>(ip => ip.ToString().StartsWith("192.0.2.", StringComparison.Ordinal))) == true));
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
            services.AddSingleton<IMediaGuardVervoer>(new MediaGuardSimulator());
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Zet("watch", true);
        _h.Koppel();
    }

    public void Dispose() => _h.Dispose();

    private WatchTogetherModule Module => _h.Dienst<WatchTogetherModule>();
    private WatchBewaking Bewaking => _h.Dienst<WatchBewaking>();
    private ISyncPlayManager Manager => _h.Dienst<ISyncPlayManager>();
    private string Token => _h.Hub.Token(_h.Klok.Nu);
    private List<JsonNode> Events() => _h.Dienst<JlOutbox>().Lees(0, 500).Events;
    private List<JsonNode> Events(string soort) => Events().Where(e => (string?)e["event_type"] == soort).ToList();

    private GroupInfoDto Groep(params string[] leden)
    {
        var groep = Manager.NewGroup(_rol["eigenaar"], new NewGroupRequest("Filmavond"), CancellationToken.None);
        foreach (var lid in leden)
        {
            Manager.JoinGroup(_rol[lid], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        }

        return groep;
    }

    private async Task<JsonObject> StatsItem()
    {
        var antwoord = await _h.RoepHub("connector.items", Token, query: "type=watch_together_stats");
        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ItemsPagina", antwoord.Json));
        var item = Assert.Single(antwoord.Json!["items"]!.AsArray())!.AsObject();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "WatchTogetherStatsItem", item));
        return item;
    }

    private static IEnumerable<string> Sleutels(JsonNode? knoop) => knoop switch
    {
        JsonObject o => o.SelectMany(p => Sleutels(p.Value).Prepend(p.Key)),
        JsonArray a => a.SelectMany(Sleutels),
        _ => [],
    };

    // Geen veld met een naam, titel, pad, IP-adres of chattekst: de sleutels zijn een vaste lijst en de waarden getallen of vaste woorden.
    private void GeenLek(JsonNode knoop)
    {
        string[] verbodenSleutels = ["name", "naam", "display_name", "user", "gebruiker", "device", "apparaat", "title", "titel", "path", "pad", "file", "ip", "address", "adres", "remote_end_point", "message", "text", "chat", "group_id", "session_id", "user_id"];
        Assert.Empty(Sleutels(knoop).Intersect(verbodenSleutels, StringComparer.OrdinalIgnoreCase));
        var tekst = knoop.ToJsonString();
        foreach (var verboden in _rollen.Select(r => "naam_" + r).Concat(_adres.Values).Concat(["Filmavond", _h.Map, _rol["eigenaar"].Id]))
        {
            Assert.DoesNotContain(verboden, tekst, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotMatch(@"\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}", tekst);
    }

    [Fact]
    public async Task StatsItem_ToontAlleenAantallenPerGroepEnNetwerkklasse()
    {
        Assert.Equal(["watch_together_stats"], Module.ItemTypes);
        var leeg = await StatsItem();
        Assert.Equal(0, leeg["active_groups"]!.GetValue<long>());
        Assert.Null(leeg["p95_drift_ms_24h"]);
        Assert.True(leeg["decorator_active"]!.GetValue<bool>());
        Assert.Equal("healthy", (string)leeg["decorator_status"]!);

        var groep = Groep("lid", "vpn", "extern");
        _rol["lid"].PlayState.PlayMethod = PlayMethod.Transcode;
        var item = await StatsItem();
        Assert.Equal(_statsSleutels.Order(), item.Select(p => p.Key).Order());
        Assert.Equal(1, item["active_groups"]!.GetValue<long>());
        Assert.Equal(4, item["participants"]!.GetValue<long>());
        Assert.Equal(1, item["vpn_participants"]!.GetValue<long>());
        Assert.Equal(1, item["external_participants"]!.GetValue<long>());
        Assert.Equal(1, item["transcoding_participants"]!.GetValue<long>());
        Assert.Equal(0, item["followers"]!.GetValue<long>());
        GeenLek(item);
        Assert.Equal(groep.GroupId, Assert.Single(_h.Dienst<ISyncPlayManager>().ListGroups(_rol["eigenaar"], new ListGroupsRequest())).GroupId);

        // Een sessie die weg is telt niet meer mee.
        _rol.Remove("extern");
        Assert.Equal(3, (await StatsItem())["participants"]!.GetValue<long>());
    }

    [Fact]
    public async Task P95DriftEnHaperingen_AlleenUitDeLaatste24Uur()
    {
        var groep = Groep("lid");
        var basis = _h.Klok.Nu;
        var gebruiker = _rol["lid"].UserId;
        // Eerst het oude venster (de snelheidslimiet van 10 s per gebruiker kijkt naar de volgorde), daarna 20 vensters met p95 10, 20, ... 200 ms.
        Module.MeldTelemetrie(gebruiker, Venster(groep.GroupId, basis.AddDays(-2), 9999, 5), basis.AddDays(-2));
        for (var i = 1; i <= 20; i++)
        {
            var nu = basis.AddSeconds(i * 11);
            Module.MeldTelemetrie(gebruiker, Venster(groep.GroupId, nu, i * 10, 1), nu);
        }

        _h.Klok.Nu = basis.AddSeconds(21 * 11);
        var item = await StatsItem();
        Assert.Equal(190, item["p95_drift_ms_24h"]!.GetValue<long>()); // nearest-rank p95 van 20 waarden
        Assert.Equal(20, item["laggard_events_24h"]!.GetValue<long>());

        _h.Klok.Nu = basis.AddHours(30);
        var oud = await StatsItem();
        Assert.Null(oud["p95_drift_ms_24h"]);
        Assert.Equal(0, oud["laggard_events_24h"]!.GetValue<long>());
    }

    private static WatchTelemetrie Venster(Guid groep, DateTimeOffset start, int p95, int buffer) =>
        new(groep, Guid.NewGuid(), start, 10, 10, p95, p95, p95, 0, 0, buffer, "htmlvideoplayer", "wt-1");

    [Fact]
    public async Task ZonderPinIs401NotLinkedEnRolKindIs403()
    {
        using var zonderPin = new Harnas();
        zonderPin.Schakelaars.Zet("watch", true);
        var geweigerd = await zonderPin.RoepHub("connector.items", zonderPin.Hub.Token(zonderPin.Klok.Nu), query: "type=watch_together_stats");
        Assert.Equal((401, "unauthorized", "not_linked"), (geweigerd.Status, geweigerd.Code, geweigerd.Reden));

        var kind = await _h.RoepHub("connector.items", _h.Hub.Token(_h.Klok.Nu, "kind"), query: "type=watch_together_stats");
        Assert.Equal((403, "forbidden", "role_kind"), (kind.Status, kind.Code, kind.Reden));
        var events = await _h.RoepHub("connector.events", _h.Hub.Token(_h.Klok.Nu, "kind"));
        Assert.Equal((403, "forbidden", "role_kind"), (events.Status, events.Code, events.Reden));
    }

    [Fact]
    public async Task ModuleUit_HetItemtypeBestaatNiet()
    {
        _h.Schakelaars.Zet("watch", false);
        var antwoord = await _h.RoepHub("connector.items", Token, query: "type=watch_together_stats");
        Assert.Equal(422, antwoord.Status);
    }

    [Fact]
    public async Task DecoratorStatusOnbekend_IsUnknownEnNooitEenGoedeStatus()
    {
        // Geen ISyncPlayManager te vinden: de status is niet te bepalen.
        using var zonder = new Harnas();
        zonder.Schakelaars.Zet("watch", true);
        zonder.Koppel();
        Assert.Equal((false, "unknown"), zonder.Dienst<WatchBewaking>().Peil());
        var item = Assert.Single(zonder.Dienst<WatchTogetherModule>().Items("watch_together_stats", zonder.Klok.Nu));
        Assert.Equal((false, "unknown"), (item["decorator_active"]!.GetValue<bool>(), (string)item["decorator_status"]!));

        // Een decorator-loze manager met een onleesbare gebruikerslijst: ook unknown (niet "degraded" en zeker niet "healthy").
        using var stock = new Harnas(extraDiensten: d => d.AddSingleton(_stock.Object));
        stock.Gebruikers.Setup(g => g.GetUsers()).Throws(new InvalidOperationException("niet te lezen"));
        Assert.Equal((false, "unknown"), stock.Dienst<WatchBewaking>().Peil());

        // Zonder levende bron voor de stand blijft de status eveneens unknown.
        Module.Live = null;
        var zonderBron = Assert.Single(Module.Items("watch_together_stats", _h.Klok.Nu));
        Assert.Equal("unknown", (string)zonderBron["decorator_status"]!);
        Module.Live = () => throw new InvalidOperationException("stand niet te lezen");
        Assert.Equal("unknown", (string)Assert.Single(Module.Items("watch_together_stats", _h.Klok.Nu))["decorator_status"]!);
        Assert.Equal(await Task.FromResult(false), (await StatsItem())["decorator_active"]!.GetValue<bool>());
    }

    [Fact]
    public async Task DecoratorInactief_ZonderGastenIsDegradedMetGastenIsDown()
    {
        using var h = new Harnas(extraDiensten: d => d.AddSingleton(_stock.Object));
        h.Gebruikers.Setup(g => g.GetUsers()).Returns([]);
        Assert.Equal((false, "degraded"), h.Dienst<WatchBewaking>().Peil());
        h.Schakelaars.Gasten.Add(Guid.NewGuid());
        Assert.Equal((false, "down"), h.Dienst<WatchBewaking>().Peil());
        Assert.Empty(h.Dienst<JlOutbox>().Lees(0, 10).Events); // Peil meldt niets: alleen Meet doet dat
        await Task.CompletedTask;
    }

    [Fact]
    public void Started_EenKeerPerGroepMetAlleenAantallen()
    {
        Groep();
        Assert.Equal(0, Bewaking.MeldStarts()); // één deelnemer is geen start
        Assert.Empty(Events("media.watchgroup.started"));

        Manager.JoinGroup(_rol["lid"], new JoinGroupRequest(_groep!.GroupId), CancellationToken.None);
        Manager.JoinGroup(_rol["vpn"], new JoinGroupRequest(_groep.GroupId), CancellationToken.None);
        Assert.Equal(1, Bewaking.MeldStarts());
        Assert.Equal(0, Bewaking.MeldStarts());
        var gestart = Assert.Single(Events("media.watchgroup.started"));
        Assert.Equal(["external", "followers", "participants", "visibility", "vpn"], ((JsonObject)gestart["payload"]!).Select(p => p.Key).Order());
        Assert.Equal((3, 0, 1, 0, "huishouden"), (gestart["payload"]!["participants"]!.GetValue<int>(), gestart["payload"]!["followers"]!.GetValue<int>(),
            gestart["payload"]!["vpn"]!.GetValue<int>(), gestart["payload"]!["external"]!.GetValue<int>(), (string)gestart["payload"]!["visibility"]!));
        Assert.Equal((("watch_group"), "internal", "system"), (((string)gestart["entity"]!["type"]!), (string)gestart["classification"]!, (string)gestart["actor"]!["type"]!));
        Assert.Matches("^o_[0-9a-f]{32}$", (string)gestart["entity"]!["id"]!);
        GeenLek(gestart);

        // Ook na een herstart van de bewaking (nieuw exemplaar, lege geheugenlijst) volgt geen tweede event voor dezelfde groep.
        using var nieuw = ActivatorUtilities.CreateInstance<WatchBewaking>(_h.Diensten);
        Assert.Equal(1, nieuw.MeldStarts());
        Assert.Single(Events("media.watchgroup.started"));
    }

    [Fact]
    public void Blocked_NietUitgenodigdEnKindregelMetReden_NooitMetGebruiker()
    {
        var groep = Groep("lid");
        var etag = Module.LeesMeta(groep.GroupId, _rol["eigenaar"].UserId).Etag;
        Module.ZetMeta(groep.GroupId, _rol["eigenaar"].UserId, etag, "prive", "wachten", 10, _h.Klok.Nu);

        Manager.JoinGroup(_rol["gast"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Manager.JoinGroup(_rol["gast"], new JoinGroupRequest(groep.GroupId), CancellationToken.None); // herhaald proberen: één event
        Manager.JoinGroup(_rol["gast"], new JoinGroupRequest(Guid.NewGuid()), CancellationToken.None); // onbekende groep: geen event
        var geweigerd = Assert.Single(Events("media.watchgroup.blocked"));
        Assert.Equal("not_invited", (string)geweigerd["payload"]!["reason"]!);
        Assert.Equal(["reason"], ((JsonObject)geweigerd["payload"]!).Select(p => p.Key));
        GeenLek(geweigerd);

        // Een kind komt niet in een groep met iemand die niet bij het kind mag (kinderregel).
        _h.Schakelaars.Zet("watch", true);
        Manager.JoinGroup(_rol["kind"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Equal(["kid_vpn_mix", "not_invited"], Events("media.watchgroup.blocked").Select(e => (string)e["payload"]!["reason"]!).Order());

        // Een nieuw tijdvak van 5 minuten meldt dezelfde reden opnieuw.
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(6);
        Module.MeldBlokkade(groep.GroupId, "not_invited", _h.Klok.Nu);
        Module.MeldBlokkade(groep.GroupId, "not_invited", _h.Klok.Nu.AddMinutes(1));
        Assert.Equal(3, Events("media.watchgroup.blocked").Count);
        Assert.DoesNotContain(_rol["gast"].UserId.ToString("N"), string.Join(' ', Events().Select(e => e.ToJsonString())), StringComparison.Ordinal);
    }

    [Fact]
    public void Degraded_LaggardEnVolgerVerlorenMetAlleenRedenEnWaarde()
    {
        var groep = Groep("lid");
        Module.MeldDegraded(groep.GroupId, "laggard", 10);
        Bewaking.MeldVolgerVerloren(groep.GroupId);
        var events = Events("media.watchgroup.degraded");
        Assert.Equal([("laggard", 10L), ("follower_lost", 1L)], events.Select(e => ((string)e["payload"]!["reason"]!, e["payload"]!["value"]!.GetValue<long>())));
        Assert.All(events, e =>
        {
            Assert.Equal(["reason", "value"], ((JsonObject)e["payload"]!).Select(p => p.Key).Order());
            Assert.Matches("^o_[0-9a-f]{32}$", (string)e["entity"]!["id"]!);
            GeenLek(e);
        });
        Assert.Throws<ArgumentException>(() => Module.MeldDegraded(groep.GroupId, "Jan Jansen", 1));
        Assert.Throws<ArgumentException>(() => Module.MeldBlokkade(groep.GroupId, "198.51.100.7", 1 == 1 ? _h.Klok.Nu : default));

        _h.Schakelaars.Zet("watch", false);
        Bewaking.MeldVolgerVerloren(groep.GroupId); // module uit: geen event
        Assert.Equal(2, Events("media.watchgroup.degraded").Count);
    }

    [Fact]
    public async Task VolgerVerloren_GaatViaDeBewakingAlsDegradedEventNaarDeOutbox()
    {
        var groep = Groep("lid");
        var volg = _h.Dienst<FollowController>();
        var eigenaar = _rol["eigenaar"].UserId;
        var tv = new SessionInfo(_sessies.Object, NullLogger.Instance)
        {
            Id = Guid.NewGuid().ToString("N"), UserId = eigenaar, UserName = "naam_tv", DeviceId = "tv-1", RemoteEndPoint = "192.0.2.10",
            Capabilities = new ClientCapabilities { SupportsMediaControl = true }, SessionControllers = [Mock.Of<ISessionController>(c => c.SupportsMediaControl == true)],
        };
        _rol["tv"] = tv;
        await Bewaking.StartAsync(CancellationToken.None);
        try
        {
            // Sinds .NET 10 draait BackgroundService heel ExecuteAsync via Task.Run: wacht tot de bewaking zelf op VolgerVerloren is geabonneerd.
            var abonnees = typeof(FollowController).GetField(nameof(FollowController.VolgerVerloren), BindingFlags.Instance | BindingFlags.NonPublic)!;
            var uiterlijk = DateTime.UtcNow.AddSeconds(30);
            while (abonnees.GetValue(volg) is null)
            {
                Assert.True(DateTime.UtcNow < uiterlijk, "De bewaking abonneerde zich niet op VolgerVerloren.");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            volg.Koppel(groep.GroupId, tv.Id, eigenaar, null);
            Assert.Equal(1, (await StatsItem())["followers"]!.GetValue<long>());
            volg.Ontkoppel(groep.GroupId, tv.Id, eigenaar, true);
            Assert.Empty(Events("media.watchgroup.degraded")); // een bewuste ontkoppeling is geen verlies
            volg.Koppel(groep.GroupId, tv.Id, eigenaar, null);
            _rol.Remove("eigenaar");
            volg.Tik();
            Assert.Equal("follower_lost", (string)Assert.Single(Events("media.watchgroup.degraded"))["payload"]!["reason"]!);
        }
        finally
        {
            await Bewaking.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void OutboxWeigertEenEventMetEenVerbodenVeld_EnDeTestZietDeWeigering()
    {
        var outbox = _h.Dienst<JlOutbox>();
        var voor = Events().Count;
        var verboden = new (string Veld, JsonNode Waarde)[]
        {
            ("participants", "Jan Jansen"), // naam
            ("title", "De Film (2019)"), // titel
            ("path", "/srv/Mijn Films/film.mkv"), // pad
            ("remote", "198.51.100.7"), // IP-adres
            ("message", "Kijk eens naar dit!"), // chattekst
            ("198.51.100.7", 1), // IP-adres als veldnaam
            ("Naam Gebruiker", 1), // veldnaam met een naam
            ("user", Guid.NewGuid().ToString("D")), // ruw ID
        };
        foreach (var (veld, waarde) in verboden)
        {
            var fout = Assert.Throws<ArgumentException>(() => outbox.Meld("watch", "media.watchgroup.started", "watch_group", "o_" + new string('a', 32),
                new JsonObject { ["participants"] = 2, [veld] = waarde }));
            Assert.Contains("verboden", fout.Message, StringComparison.Ordinal);
        }

        Assert.Equal(voor, Events().Count); // niets is bewaard
        Assert.Throws<ArgumentException>(() => outbox.Meld("watch", "media.watchgroup.started", "watch_group", "Anna's groep", new JsonObject { ["participants"] = 2 }));
    }

    [Fact]
    public void Eventnamen_HebbenPreciesDrieSegmenten()
    {
        var namen = Module.EventTypes;
        Assert.Equal(["media.watchgroup.blocked", "media.watchgroup.degraded", "media.watchgroup.ended", "media.watchgroup.started"], namen.Order());
        Assert.All(namen, n => Assert.Matches(@"^media\.[a-z0-9_]+\.[a-z0-9_]+$", n));
        Assert.All(namen, n => Assert.Equal(3, n.Split('.').Length));
        foreach (var fout in new[] { "media.watchgroup", "media.watchgroup.started.extra", "watchgroup.started", "media.watch.group.started", "media..started" })
        {
            Assert.Throws<ArgumentException>(() => JlOutbox.Envelop(fout, "watch_group", "o_" + new string('a', 32), new JsonObject(), _h.Klok.Nu));
        }

        // Elk event dat de module werkelijk meldt, heeft een naam uit de lijst.
        Groep("lid", "vpn");
        Bewaking.MeldStarts();
        Assert.All(Events(), e => Assert.Contains((string)e["event_type"]!, namen));
    }

    [Fact]
    public async Task MediaGuardKoppeling_UurlijksViaDeViewerclientEnNooitGroenZonderMeting()
    {
        var sim = (MediaGuardSimulator)_h.Dienst<IMediaGuardVervoer>();
        var client = _h.Dienst<MediaGuardClient>();
        Assert.Equal(60, MediaGuardClient.LinkCheckMinutes);

        // Nog geen meting: onbekend, nooit gezond.
        Assert.Equal("unknown", (string)(await Check())["status"]!);

        // De simulator meldt een Emby-doel: MediaGuard hangt niet aan deze server.
        await client.VerversAsync(CancellationToken.None, false);
        var ander = await Check();
        Assert.Equal(("degraded", "mediaguard_niet_aan_deze_server"), ((string)ander["status"]!, (string)ander["detail"]!["reden"]!));
        Assert.DoesNotContain("emby", ander.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        // Binnen het uur geen tweede statusaanroep; na een uur wel. Alleen GET.
        Assert.Equal(1, sim.Aantal(v => v == "GET /api/v1/mediaserver/status"));
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(5);
        await client.VerversAsync(CancellationToken.None, false);
        Assert.Equal(1, sim.Aantal(v => v == "GET /api/v1/mediaserver/status"));
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(61);
        await client.VerversAsync(CancellationToken.None, false);
        Assert.Equal(2, sim.Aantal(v => v == "GET /api/v1/mediaserver/status"));
        Assert.All(sim.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));

        // Gekoppeld aan een Jellyfin-server: gezond.
        client.ZetBeeld(new MgBeeld(MgStatus.Ok, "gemeten", _h.Klok.Nu, true, [], false, true, "jellyfin"));
        Assert.Equal("healthy", (string)(await Check())["status"]!);

        // Een meting zonder koppelstand, een onbereikbare MediaGuard en een verouderde meting zijn alle drie unknown.
        client.ZetBeeld(new MgBeeld(MgStatus.Ok, "gemeten", _h.Klok.Nu, true, [], false, null, null));
        Assert.Equal("unknown", (string)(await Check())["status"]!);
        client.ZetBeeld(MgBeeld.Zonder(MgStatus.Onbereikbaar, "app_status_mislukt", _h.Klok.Nu));
        Assert.Equal("unknown", (string)(await Check())["status"]!);
        client.ZetBeeld(new MgBeeld(MgStatus.Ok, "gemeten", _h.Klok.Nu.AddMinutes(-20), true, [], false, true, "jellyfin"));
        var oud = await Check();
        Assert.Equal(("unknown", "meting_verouderd"), ((string)oud["status"]!, (string)oud["detail"]!["reden"]!));

        // Zonder weg naar MediaGuard: unknown met een vaste reden.
        sim.Beschikbaar = false;
        var geenWeg = await Check();
        Assert.Equal(("unknown", "geen_route_via_hub"), ((string)geenWeg["status"]!, (string)geenWeg["detail"]!["reden"]!));
    }

    private async Task<JsonObject> Check()
    {
        var health = await _h.RoepHub("connector.health", Token);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Health", health.Json));
        return Assert.Single(health.Json!["checks"]!.AsArray(), c => (string?)c!["name"] == "watch_together_mediaguard")!.AsObject();
    }

    [Fact]
    public async Task EventsViaDeHub_ZijnSchemaGeldigEnZonderPersoonsgegevens()
    {
        var groep = Groep("lid", "vpn");
        Bewaking.MeldStarts();
        Module.MeldDegraded(groep.GroupId, "laggard", 8);
        var etag = Module.LeesMeta(groep.GroupId, _rol["eigenaar"].UserId).Etag;
        Module.ZetMeta(groep.GroupId, _rol["eigenaar"].UserId, etag, "prive", "wachten", 10, _h.Klok.Nu);
        Manager.JoinGroup(_rol["gast"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);

        var antwoord = await _h.RoepHub("connector.events", Token);
        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "EventsPagina", antwoord.Json));
        var watch = antwoord.Json!["items"]!.AsArray().Where(e => ((string)e!["event_type"]!).StartsWith("media.watchgroup.", StringComparison.Ordinal)).ToList();
        Assert.Equal(["blocked", "degraded", "started"], watch.Select(e => ((string)e!["event_type"]!)["media.watchgroup.".Length..]).Order());
        Assert.All(watch, e => GeenLek(e!));
        Assert.All(watch, e => Assert.Matches(@"^[a-z0-9_]+(\.[a-z0-9_]+){2}$", (string)e!["event_type"]!));
        Assert.True(File.Exists(_h.Dienst<JlPaths>().ModuleDb(Module.Slug)));
    }
}
