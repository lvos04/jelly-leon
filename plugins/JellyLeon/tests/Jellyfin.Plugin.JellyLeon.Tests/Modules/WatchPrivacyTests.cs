using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Recommendations;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>B03-022 (JLT-05 deel): zichtbaarheid, uitnodigingen en de rollenmatrix door de decorator heen.</summary>
public sealed class WatchPrivacyTests : IDisposable
{
    private static readonly string[] Rollen = ["eigenaar", "lid", "genodigde", "huishouden", "gast", "verborgen", "beheerder", "kind", "verzorger"];

    // Documentatieadressen (RFC 5737/6598): het nep-netwerk noemt alleen 192.0.2.0/24 lokaal.
    private const string Lan = "192.0.2.10";
    private const string Vpn = "100.64.0.7";
    private const string Extern = "198.51.100.7";

    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Mock<MediaBrowser.Common.Net.INetworkManager> _netwerk = new();
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly Dictionary<string, SessionInfo> _rol = [];
    private readonly List<(string Sessie, Type Soort, Guid Groep, string Data)> _updates = [];
    private readonly List<(string Controller, string Sessie, string Tekst)> _berichten = [];
    private readonly Harnas _h;
    private GroupInfoDto? _groep;

    public WatchPrivacyTests()
    {
        foreach (var rol in Rollen)
        {
            var account = new User(rol, "proef", "proef");
            _accounts[account.Id] = account;
            _rol[rol] = new SessionInfo(_sessies.Object, NullLogger.Instance) { Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = rol, RemoteEndPoint = Lan };
        }

        _accounts[_rol["verborgen"].UserId].SetPermission(PermissionKind.IsHidden, true);
        _accounts[_rol["beheerder"].UserId].SetPermission(PermissionKind.IsAdministrator, true);
        _accounts[_rol["kind"].UserId].MaxParentalRatingScore = 10;
        _sessies.SetupGet(s => s.Sessions).Returns(() => _rol.Values.ToList());
        _sessies.Setup(s => s.SendSyncPlayGroupUpdate(It.IsAny<string>(), It.IsAny<GroupUpdate<string>>(), It.IsAny<CancellationToken>()))
            .Callback((string sessie, GroupUpdate<string> u, CancellationToken _) => _updates.Add((sessie, u.GetType(), u.GroupId, u.Data)))
            .Returns(Task.CompletedTask);
        _sessies.Setup(s => s.SendMessageCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageCommand>(), It.IsAny<CancellationToken>()))
            .Callback((string c, string sessie, MessageCommand m, CancellationToken _) => _berichten.Add((c, sessie, m.Text)))
            .Returns(Task.CompletedTask);

        // Een lege wachtrij: de groep bestaat alleen uit naam, staat en deelnemers.
        _stock.Setup(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()))
            .Returns((SessionInfo s, NewGroupRequest r, CancellationToken _) =>
                _groep = new GroupInfoDto(Guid.NewGuid(), r.GroupName, GroupStateType.Idle, [s.UserName], DateTime.UnixEpoch));
        _stock.Setup(m => m.GetGroup(It.IsAny<SessionInfo>(), It.IsAny<Guid>())).Returns((SessionInfo _, Guid id) => _groep?.GroupId == id ? _groep : null!);
        _stock.Setup(m => m.ListGroups(It.IsAny<SessionInfo>(), It.IsAny<ListGroupsRequest>())).Returns(() => _groep is null ? [] : [_groep]);
        _stock.Setup(m => m.IsUserActive(It.IsAny<Guid>())).Returns(true);
        _stock.Setup(m => m.JoinGroup(It.IsAny<SessionInfo>(), It.IsAny<JoinGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, JoinGroupRequest r, CancellationToken _) =>
            {
                if (_groep?.GroupId != r.GroupId)
                {
                    // Het upstream-antwoord voor een onbekende groep (SyncPlayManager.JoinGroup).
                    _sessies.Object.SendSyncPlayGroupUpdate(s.Id, new SyncPlayGroupDoesNotExistUpdate(Guid.Empty, string.Empty), CancellationToken.None);
                    return;
                }

                _groep = new GroupInfoDto(_groep.GroupId, _groep.GroupName, _groep.State, [.. _groep.Participants, s.UserName], _groep.LastUpdatedAt);
            });
        _stock.Setup(m => m.LeaveGroup(It.IsAny<SessionInfo>(), It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SessionInfo s, LeaveGroupRequest _, CancellationToken _) =>
                _groep = _groep is null ? null : new GroupInfoDto(_groep.GroupId, _groep.GroupName, _groep.State, [.. _groep.Participants.Where(p => p != s.UserName)], _groep.LastUpdatedAt));
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton(_netwerk.Object);
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Gasten.Add(_rol["gast"].UserId);
        _h.Schakelaars.VerzorgersVan[_rol["kind"].UserId] = [_rol["verzorger"].UserId];
        _netwerk.Setup(n => n.IsInLocalNetwork(It.IsAny<System.Net.IPAddress>())).Returns((System.Net.IPAddress ip) => ip.ToString().StartsWith("192.0.2.", StringComparison.Ordinal));
        _h.Schakelaars.Zet("watch", true);
    }

    public void Dispose() => _h.Dispose();

    private ISyncPlayManager Manager => _h.Dienst<ISyncPlayManager>();
    private WatchTogetherModule Module => _h.Dienst<WatchTogetherModule>();
    private Guid Id(string rol) => _rol[rol].UserId;

    private void MeldAan(string rol, bool kind = false) =>
        _h.Sessies.Wie = new SessieIdentiteit(Id(rol), rol == "beheerder", kind || rol == "kind", true, rol);

    /// <summary>Eigenaar maakt de groep, lid joint (huishouden), genodigde krijgt een uitnodiging; daarna de zichtbaarheid.</summary>
    private GroupInfoDto Groep(string zichtbaarheid = WatchTogetherModule.StandaardZichtbaarheid)
    {
        var groep = Manager.NewGroup(_rol["eigenaar"], new NewGroupRequest("Filmavond"), CancellationToken.None);
        Manager.JoinGroup(_rol["lid"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("genodigde")], 120, _h.Klok.Nu);
        if (zichtbaarheid != WatchTogetherModule.StandaardZichtbaarheid)
        {
            var etag = Module.LeesMeta(groep.GroupId, Id("eigenaar")).Etag;
            Module.ZetMeta(groep.GroupId, Id("eigenaar"), etag, zichtbaarheid, "wachten", 10, _h.Klok.Nu);
        }

        return groep;
    }

    private bool Ziet(string rol, Guid groep)
    {
        var lijst = Manager.ListGroups(_rol[rol], new ListGroupsRequest());
        var los = Manager.GetGroup(_rol[rol], groep);
        Assert.Equal(lijst.Count == 1, los is not null);
        return los is not null;
    }

    [Theory]
    // BG-11 (besluit regisseur): ook "open" alleen voor volwaardige huishoudleden; gast, verborgen gebruiker en kind zien niets.
    // B03-023: het kind ziet geen groep van niet-verzorgers; de verzorger is zelf een gewoon huishoudlid.
    [InlineData("open", "eigenaar,lid,genodigde,huishouden,beheerder,verzorger")]
    [InlineData("huishouden", "eigenaar,lid,genodigde,huishouden,beheerder,verzorger")]
    [InlineData("prive", "eigenaar,lid,genodigde")]
    public async Task RollenmatrixLektGeenGroepOfDeelnemersnamen(string zichtbaarheid, string zien)
    {
        var groep = Groep(zichtbaarheid);
        Assert.Equal(["eigenaar", "lid"], Manager.GetGroup(_rol["eigenaar"], groep.GroupId).Participants);
        foreach (var rol in Rollen)
        {
            var verwacht = zien.Split(',').Contains(rol);
            Assert.True(verwacht == Ziet(rol, groep.GroupId), $"{rol} bij {zichtbaarheid}");
            MeldAan(rol);
            var groepen = (await _h.Roep("watch.groups")).Json;
            Volgt("WatchGroepen", groepen);
            var items = groepen!["items"]!.AsArray();
            Assert.Equal(verwacht ? 1 : 0, items.Count);
            if (verwacht)
            {
                Assert.Equal(zichtbaarheid, (string?)items[0]!["visibility"]);
                Assert.Equal(rol == "genodigde", (bool)items[0]!["invited"]!);
            }
            else
            {
                Assert.Equal(404, (await _h.Roep("watch.diagnostics", pad: new() { ["id"] = groep.GroupId.ToString() })).Status);
            }
        }
    }

    [Fact]
    public void StandaardIsHuishoudenEnModuleUitIsUpstream()
    {
        var groep = Groep();
        Assert.Equal("huishouden", Module.LeesMeta(groep.GroupId, Id("lid")).Zichtbaarheid);
        Assert.False(Ziet("gast", groep.GroupId));
        _h.Schakelaars.Zet("watch", false);
        Assert.Same(_groep, Manager.GetGroup(_rol["gast"], groep.GroupId));
        Assert.Same(_groep, Assert.Single(Manager.ListGroups(_rol["gast"], new ListGroupsRequest())));
    }

    [Fact]
    public void JoinOpNietZichtbareGroepGeeftHetzelfdeAntwoordAlsOpEenOnbekendeGroep()
    {
        // (a) Zelfde upstream-update, zelfde inhoud, geen lidmaatschap.
        var groep = Groep("prive");
        Manager.JoinGroup(_rol["huishouden"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Manager.JoinGroup(_rol["huishouden"], new JoinGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Manager.JoinGroup(_rol["gast"], new JoinGroupRequest(Guid.NewGuid()), CancellationToken.None);
        Manager.JoinGroup(_rol["verborgen"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Equal(4, _updates.Count);
        Assert.All(_updates, u => Assert.Equal((typeof(SyncPlayGroupDoesNotExistUpdate), Guid.Empty, string.Empty), (u.Soort, u.Groep, u.Data)));
        _stock.Verify(m => m.JoinGroup(_rol["huishouden"], It.Is<JoinGroupRequest>(r => r.GroupId == groep.GroupId), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(["eigenaar", "lid"], _groep!.Participants);
        Assert.False(((WatchDecorator)Manager).IsLid(groep.GroupId, Id("huishouden")));
    }

    [Fact]
    public async Task JoinDoorDeGenodigdeGeldtAlsAccepteren()
    {
        var groep = Groep("prive");
        Manager.JoinGroup(_rol["genodigde"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Contains("genodigde", _groep!.Participants);
        MeldAan("genodigde");
        var lijst = await _h.Roep("watch.invites.list");
        Assert.Equal("geaccepteerd", (string?)Assert.Single(lijst.Json!["items"]!.AsArray())!["status"]);
        Assert.False(Module.HeeftOpenUitnodiging(groep.GroupId, Id("genodigde"), _h.Klok.Nu));
        Assert.True(Ziet("genodigde", groep.GroupId));
    }

    [Fact]
    public async Task VerlopenOfIngetrokkenUitnodigingGeeftGeenToegang()
    {
        // (b)
        var groep = Groep("prive");
        Assert.True(Ziet("genodigde", groep.GroupId));
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(120);
        Assert.False(Ziet("genodigde", groep.GroupId));
        Manager.JoinGroup(_rol["genodigde"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Equal(typeof(SyncPlayGroupDoesNotExistUpdate), Assert.Single(_updates).Soort);
        MeldAan("genodigde");
        var item = Assert.Single((await _h.Roep("watch.invites.list")).Json!["items"]!.AsArray())!;
        Assert.Equal("verlopen", (string?)item["status"]);
        Volgt("WatchUitnodigingLijst", (await _h.Roep("watch.invites.list")).Json);
        Assert.Null(item["group_name"]);
        var afwijzen = await _h.Roep("watch.invites.decline", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["inviteId"] = (string)item["invite_id"]! });
        Assert.Equal((409, "invite_expired"), (afwijzen.Status, (string?)afwijzen.Json!["details"]!["reason"]));

        var tweede = Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("huishouden")], 120, _h.Klok.Nu).Single().Uitnodiging;
        Assert.True(Ziet("huishouden", groep.GroupId));
        MeldAan("eigenaar");
        var intrekken = await _h.Roep("watch.invites.revoke", kop: ["Idempotency-Key: " + Guid.NewGuid()],
            pad: new() { ["groupId"] = groep.GroupId.ToString(), ["inviteId"] = tweede.Id.ToString() });
        Assert.Equal((200, "ingetrokken"), (intrekken.Status, (string?)intrekken.Json!["status"]));
        Volgt("WatchUitnodigingStatus", intrekken.Json);
        Assert.False(Ziet("huishouden", groep.GroupId));
        MeldAan("huishouden");
        var opnieuw = await _h.Roep("watch.invites.decline", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["inviteId"] = tweede.Id.ToString() });
        Assert.Equal((409, "invite_revoked"), (opnieuw.Status, (string?)opnieuw.Json!["details"]!["reason"]));
    }

    [Fact]
    public async Task VerborgenGastKindZelfEnOnbekendKrijgenDezelfdeGeneriekeReden()
    {
        // (c) Eén reden voor elk geval: geen orakel over het bestaan of de soort van een account.
        var groep = Groep("prive");
        MeldAan("eigenaar");
        var onbekend = Guid.NewGuid();
        var body = $$"""{"user_ids":["{{Id("verborgen")}}","{{onbekend}}","{{Id("gast")}}","{{Id("kind")}}","{{Id("eigenaar")}}","{{Id("huishouden")}}"]}""";
        var antwoord = await _h.Roep("watch.invites.create", body, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.GroupId.ToString() });
        Assert.Equal(201, antwoord.Status);
        Volgt("WatchUitnodigingen", antwoord.Json);
        var uitnodiging = Assert.Single(antwoord.Json!["invites"]!.AsArray())!;
        Assert.Equal((Id("huishouden").ToString(), "open", 1), ((string?)uitnodiging["user_id"], (string?)uitnodiging["status"], (int)uitnodiging["notified_sessions"]!));
        Assert.Equal(Outbox.Iso(_h.Klok.Nu.AddMinutes(120)), (string?)uitnodiging["expires_at"]);
        var overgeslagen = antwoord.Json["skipped"]!.AsArray();
        Assert.Equal(5, overgeslagen.Count);
        Assert.All(overgeslagen, o => Assert.Equal(["user_id", "reason"], o!.AsObject().Select(p => p.Key)));
        Assert.All(overgeslagen, o => Assert.Equal("niet_uitnodigbaar", (string?)o!["reason"]));

        // Hooguit één melding per uitnodiging, als systeembericht (lege controllingSessionId) aan de genodigde.
        var melding = Assert.Single(_berichten);
        Assert.Equal((string.Empty, _rol["huishouden"].Id), (melding.Controller, melding.Sessie));
        Assert.Equal("eigenaar nodigt je uit voor Watch Together. Open SyncPlay om deel te nemen.", melding.Tekst);
        var nogmaals = await _h.Roep("watch.invites.create", $$"""{"user_ids":["{{Id("huishouden")}}"]}""", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.GroupId.ToString() });
        Assert.Equal(0, (int)nogmaals.Json!["invites"]![0]!["notified_sessions"]!);
        Assert.Single(_berichten);
    }

    [Fact]
    public async Task UitnodigenVraagtEenLidOfEigenaarEnGeenKindOfGast()
    {
        var groep = Groep("huishouden");
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString() };
        var body = $$"""{"user_ids":["{{Id("genodigde")}}"]}""";
        MeldAan("kind");
        Assert.Equal("kid_cannot_invite", (string?)(await _h.Roep("watch.invites.create", body, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Json!["details"]!["reason"]);
        MeldAan("gast");
        Assert.Equal("guest_cannot_invite", (string?)(await _h.Roep("watch.invites.create", body, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Json!["details"]!["reason"]);
        MeldAan("huishouden");
        Assert.Equal(404, (await _h.Roep("watch.invites.create", body, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
        MeldAan("lid");
        Assert.Equal(201, (await _h.Roep("watch.invites.create", body, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
        foreach (var fout in new[] { """{"user_ids":[]}""", """{"user_ids":["x"]}""", body[..^1] + ""","expires_in_minutes":4}""", body[..^1] + ""","expires_in_minutes":1441}""" })
        {
            Assert.Equal(422, (await _h.Roep("watch.invites.create", fout, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
        }
    }

    [Fact]
    public async Task MeerDanTwintigUitnodigingenPerUurGeeft429()
    {
        var groep = Groep();
        var extra = Enumerable.Range(0, 21).Select(i => new User("extra" + i, "proef", "proef")).ToList();
        extra.ForEach(u => _accounts[u.Id] = u);
        MeldAan("eigenaar");
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString() };
        string Body(IEnumerable<User> u) => "{\"user_ids\":[" + string.Join(',', u.Select(x => "\"" + x.Id + "\"")) + "]}";
        var teVeel = await _h.Roep("watch.invites.create", Body(extra), ["Idempotency-Key: " + Guid.NewGuid()], pad);
        Assert.Equal(422, teVeel.Status);
        Assert.Equal(201, (await _h.Roep("watch.invites.create", Body(extra.Take(19)), ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
        var limiet = await _h.Roep("watch.invites.create", Body(extra.Skip(19)), ["Idempotency-Key: " + Guid.NewGuid()], pad);
        Assert.Equal(429, limiet.Status);
        _h.Klok.Nu = _h.Klok.Nu.AddHours(1).AddSeconds(1);
        Assert.Equal(201, (await _h.Roep("watch.invites.create", Body(extra.Skip(19)), ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
    }

    [Fact]
    public async Task MetaZonderIfMatchWordtGeweigerdEnAlleenEigenaarOfBeheerderZet()
    {
        // (e)
        var groep = Groep();
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString() };
        const string Body = """{"visibility":"prive"}""";
        MeldAan("eigenaar");
        Assert.Equal(428, (await _h.Roep("watch.meta.put", Body, ["Idempotency-Key: " + Guid.NewGuid()], pad)).Status);
        Assert.Equal("huishouden", Module.LeesMeta(groep.GroupId, Id("eigenaar")).Zichtbaarheid);
        var etag = Module.LeesMeta(groep.GroupId, Id("eigenaar")).Etag;
        Assert.Equal(412, (await _h.Roep("watch.meta.put", Body, ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: \"w/oud\""], pad)).Status);
        MeldAan("lid");
        var lid = await _h.Roep("watch.meta.put", Body, ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag], pad);
        Assert.Equal((403, "not_group_owner"), (lid.Status, (string?)lid.Json!["details"]!["reason"]));
        MeldAan("gast");
        Assert.Equal(404, (await _h.Roep("watch.meta.put", Body, ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag], pad)).Status);
        MeldAan("eigenaar");
        var goed = await _h.Roep("watch.meta.put", """{"visibility":"prive","laggard_grace_seconds":12}""", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag], pad);
        Assert.Equal(200, goed.Status);
        Volgt("WatchMeta", goed.Json);
        Assert.Equal(("prive", "wachten", 12), ((string?)goed.Json!["visibility"], (string?)goed.Json["laggard_policy"], (int)goed.Json["laggard_grace_seconds"]!));
        Assert.NotEqual(etag, (string?)goed.Json["etag"]);
        foreach (var fout in new[] { """{"visibility":"iedereen"}""", """{"visibility":"open","laggard_grace_seconds":2}""", """{"visibility":"prive","laggard_grace_seconds":26}""", """{"visibility":"open","laggard_policy":"pauzeren"}""" })
        {
            Assert.Equal(422, (await _h.Roep("watch.meta.put", fout, ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string?)goed.Json["etag"]], pad)).Status);
        }

        // B03-025: route 1 staat aan zolang de decorator actief is; doorgaan_na_wachttijd is dan per groep te kiezen.
        var door = await _h.Roep("watch.meta.put", """{"visibility":"prive","laggard_policy":"doorgaan_na_wachttijd","laggard_grace_seconds":3}""", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string?)goed.Json["etag"]], pad);
        Assert.Equal(200, door.Status);
        Assert.Equal(("doorgaan_na_wachttijd", 3), ((string?)door.Json!["laggard_policy"], (int)door.Json["laggard_grace_seconds"]!));

        MeldAan("beheerder");
        var beheer = await _h.Roep("watch.meta.put", """{"visibility":"huishouden"}""", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string?)goed.Json["etag"]], pad);
        Assert.Equal(404, beheer.Status); // privé: ook een beheerder ziet de groep niet
    }

    [Fact]
    public async Task OpenMetEenKindInDeGroepWordtGeweigerd()
    {
        // Het kind maakte zelf de groep; een volwassen beheerder probeert haar open te zetten.
        var groep = Manager.NewGroup(_rol["kind"], new NewGroupRequest("Tekenfilm"), CancellationToken.None);
        MeldAan("beheerder");
        var etag = Module.LeesMeta(groep.GroupId, Id("beheerder")).Etag;
        var antwoord = await _h.Roep("watch.meta.put", """{"visibility":"open"}""", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag],
            new() { ["groupId"] = groep.GroupId.ToString() });
        Assert.Equal((422, "huishouden"), (antwoord.Status, Module.LeesMeta(groep.GroupId, Id("beheerder")).Zichtbaarheid));
    }

    [Fact]
    public void OpenLaatGastVerborgenEnKindNietJoinen()
    {
        var groep = Groep("open");
        foreach (var rol in new[] { "gast", "verborgen", "kind" })
        {
            Manager.JoinGroup(_rol[rol], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        }

        Assert.Equal(3, _updates.Count(u => u.Soort == typeof(SyncPlayGroupDoesNotExistUpdate)));
        Assert.Equal(["eigenaar", "lid"], _groep!.Participants);
        Manager.JoinGroup(_rol["huishouden"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.Contains("huishouden", _groep!.Participants);
    }

    /// <summary>Een groep van de verzorger van het kind (B03-023).</summary>
    private GroupInfoDto VerzorgerGroep(string zichtbaarheid = WatchTogetherModule.StandaardZichtbaarheid)
    {
        var groep = Manager.NewGroup(_rol["verzorger"], new NewGroupRequest("Tekenfilm"), CancellationToken.None);
        if (zichtbaarheid != WatchTogetherModule.StandaardZichtbaarheid)
        {
            var etag = Module.LeesMeta(groep.GroupId, Id("verzorger")).Etag;
            Module.ZetMeta(groep.GroupId, Id("verzorger"), etag, zichtbaarheid, "wachten", 10, _h.Klok.Nu);
        }

        return groep;
    }

    private void Join(string rol, Guid groep) => Manager.JoinGroup(_rol[rol], new JoinGroupRequest(groep), CancellationToken.None);

    [Fact]
    public async Task KindZietEnJointAlleenGroepenVanVerzorgersEnBeheerders()
    {
        // (f) Groep van niet-verzorgers: niet zichtbaar, geen namen, join = antwoord van een onbekende groep.
        var vreemd = Groep();
        Assert.False(Ziet("kind", vreemd.GroupId));
        Join("kind", vreemd.GroupId);
        Assert.Equal((typeof(SyncPlayGroupDoesNotExistUpdate), Guid.Empty, string.Empty), (Assert.Single(_updates).Soort, _updates[0].Groep, _updates[0].Data));
        Assert.Equal(["eigenaar", "lid"], _groep!.Participants);
        MeldAan("kind");
        var lijst = (await _h.Roep("watch.groups")).Json!;
        Assert.Empty(lijst["items"]!.AsArray());
        Assert.DoesNotContain("eigenaar", lijst.ToJsonString(), StringComparison.Ordinal);

        // Groep van de verzorger: zichtbaar en joinbaar.
        var eigen = VerzorgerGroep();
        Assert.True(Ziet("kind", eigen.GroupId));
        Join("kind", eigen.GroupId);
        Assert.Equal(["verzorger", "kind"], _groep!.Participants);

        // Met het kind erin ziet en joint een volwassene die niet bij het kind mag de groep niet; een beheerder wel.
        Assert.False(Ziet("huishouden", eigen.GroupId));
        Join("huishouden", eigen.GroupId);
        Assert.DoesNotContain("huishouden", _groep!.Participants);
        Assert.Equal(2, _updates.Count(u => u.Soort == typeof(SyncPlayGroupDoesNotExistUpdate)));
        Assert.True(Ziet("beheerder", eigen.GroupId));
        Join("beheerder", eigen.GroupId);
        Assert.Contains("beheerder", _groep!.Participants);
    }

    [Fact]
    public void ZonderVerzorgersZietHetKindAlleenGroepenVanBeheerders()
    {
        _h.Schakelaars.VerzorgersVan.Clear();
        var verzorger = VerzorgerGroep();
        Assert.False(Ziet("kind", verzorger.GroupId));
        var beheer = Manager.NewGroup(_rol["beheerder"], new NewGroupRequest("Beheer"), CancellationToken.None);
        Assert.True(Ziet("kind", beheer.GroupId));

        // Een verzorger die zelf geen volwaardig huishoudlid meer is (verborgen), telt niet.
        _h.Schakelaars.VerzorgersVan[Id("kind")] = [Id("verborgen")];
        var verborgen = Manager.NewGroup(_rol["verborgen"], new NewGroupRequest("Verborgen"), CancellationToken.None);
        Assert.False(Ziet("kind", verborgen.GroupId));
    }

    [Fact]
    public async Task PriveGroepAlleenMetUitnodigingVanEenVerzorger()
    {
        var groep = VerzorgerGroep("prive");
        var pad = new Dictionary<string, string> { ["groupId"] = groep.GroupId.ToString() };
        Assert.False(Ziet("kind", groep.GroupId));

        // Een open uitnodiging van iemand die niet bij het kind mag (van vóór een wijziging van KidGuardians) telt niet en staat niet in E6.
        var oud = Module.Nodig(groep.GroupId, Id("huishouden"), [Id("kind")], 120, _h.Klok.Nu).Single().Uitnodiging;
        Assert.False(Ziet("kind", groep.GroupId));
        MeldAan("kind");
        Assert.Empty((await _h.Roep("watch.invites.list")).Json!["items"]!.AsArray());
        Module.ZetStatus(oud.Id, "ingetrokken", Id("verzorger"), "invite_revoked", _h.Klok.Nu);

        // E4 door de verzorger: het kind is uitnodigbaar, ziet de groep en kan joinen.
        MeldAan("verzorger");
        var antwoord = await _h.Roep("watch.invites.create", $$"""{"user_ids":["{{Id("kind")}}"]}""", ["Idempotency-Key: " + Guid.NewGuid()], pad);
        Assert.Equal((201, Id("kind").ToString()), (antwoord.Status, (string?)Assert.Single(antwoord.Json!["invites"]!.AsArray())!["user_id"]));
        Assert.True(Ziet("kind", groep.GroupId));
        MeldAan("kind");
        var e6 = (await _h.Roep("watch.invites.list")).Json!;
        Volgt("WatchUitnodigingLijst", e6);
        Assert.Single(e6["items"]!.AsArray());
        Join("kind", groep.GroupId);
        Assert.Contains("kind", _groep!.Participants);
    }

    [Theory]
    [InlineData(Lan, "lan")]
    [InlineData("192.0.2.10:8096", "lan")]
    [InlineData("::ffff:192.0.2.10", "lan")]
    [InlineData(Vpn, "vpn")]
    [InlineData("::ffff:100.64.0.7", "vpn")]
    [InlineData("100.127.255.254", "vpn")]
    [InlineData(Extern, "extern")]
    [InlineData("", "extern")]
    [InlineData(null, "extern")]
    [InlineData("geen-adres", "extern")]
    // Besluit regisseur: Tailscale-IPv6 is VPN, elk ander ULA-adres (fc00::/7) is voor een kind nooit lokaal.
    [InlineData("fd7a:115c:a1e0::7", "vpn")]
    [InlineData("[fd7a:115c:a1e0:ab12::7]:8096", "vpn")]
    [InlineData("fd00::7", "extern")]
    [InlineData("fc00::7", "extern")]
    [InlineData("2001:db8::7", "extern")]
    public void NetwerkklasseIsFailClosed(string? adres, string klasse) =>
        Assert.Equal(klasse, _h.Dienst<WatchHuishouden>().Netwerk(adres));

    [Fact]
    public void KindNooitInEenGroepMetEenVpnOfExterneDeelnemer()
    {
        // (c)
        var groep = VerzorgerGroep();
        foreach (var adres in new[] { Vpn, Extern, "geen-adres" })
        {
            _rol["verzorger"].RemoteEndPoint = adres;
            Assert.False(Ziet("kind", groep.GroupId), adres);
        }

        _rol["verzorger"].RemoteEndPoint = Lan;
        _rol["kind"].RemoteEndPoint = Vpn;
        Assert.False(Ziet("kind", groep.GroupId));
        Join("kind", groep.GroupId);
        Assert.DoesNotContain("kind", _groep!.Participants);
        _rol["kind"].RemoteEndPoint = Lan;
        Join("kind", groep.GroupId);
        Assert.Contains("kind", _groep!.Participants);

        // Met het kind erin komt ook een beheerder via VPN of extern er niet in.
        foreach (var adres in new[] { Vpn, Extern })
        {
            _rol["beheerder"].RemoteEndPoint = adres;
            Assert.False(Ziet("beheerder", groep.GroupId), adres);
            Join("beheerder", groep.GroupId);
            Assert.DoesNotContain("beheerder", _groep!.Participants);
        }

        // Een kapotte netwerkdienst telt als extern.
        _rol["beheerder"].RemoteEndPoint = Lan;
        _netwerk.Setup(n => n.IsInLocalNetwork(It.IsAny<System.Net.IPAddress>())).Throws<InvalidOperationException>();
        Assert.False(Ziet("beheerder", groep.GroupId));
    }

    [Fact]
    public void WachtrijMetEenTitelDieHetKindNietMagZienWordtStilGeweigerd()
    {
        // (a) en (b): dezelfde controle als upstream HasAccessToQueue (UG-F1-2); de weigering stuurt niets, dus ook geen titel.
        const string Titel = "Synthetische titel boven de leeftijdsgrens";
        var zwaar = new ProefFilm { Id = Guid.NewGuid(), Name = Titel, Voor = u => u.MaxParentalRatingScore is null };
        var licht = new ProefFilm { Id = Guid.NewGuid(), Name = "Synthetische tekenfilm" };
        _h.Bibliotheek.Setup(b => b.GetItemById(zwaar.Id)).Returns(zwaar);
        _h.Bibliotheek.Setup(b => b.GetItemById(licht.Id)).Returns(licht);
        _stock.Setup(m => m.HandleRequest(It.IsAny<SessionInfo>(), It.IsAny<IGroupPlaybackRequest>(), It.IsAny<CancellationToken>()));

        // Alleen volwassenen: de plugin laat upstream beslissen.
        Groep();
        var volwassen = new PlayGroupRequest([zwaar.Id], 0, 0);
        Manager.HandleRequest(_rol["eigenaar"], volwassen, CancellationToken.None);
        _stock.Verify(m => m.HandleRequest(_rol["eigenaar"], volwassen, It.IsAny<CancellationToken>()), Times.Once);

        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        _updates.Clear();
        _berichten.Clear();
        IGroupPlaybackRequest[] geweigerd =
        [
            new PlayGroupRequest([zwaar.Id], 0, 0),
            new QueueGroupRequest([licht.Id, zwaar.Id], GroupQueueMode.Queue),
            new QueueGroupRequest([Guid.NewGuid()], GroupQueueMode.QueueNext), // onbekend item = nee
        ];
        foreach (var rol in new[] { "verzorger", "kind" })
        {
            foreach (var verzoek in geweigerd)
            {
                Manager.HandleRequest(_rol[rol], verzoek, CancellationToken.None);
            }
        }

        foreach (var verzoek in geweigerd)
        {
            _stock.Verify(m => m.HandleRequest(It.IsAny<SessionInfo>(), verzoek, It.IsAny<CancellationToken>()), Times.Never);
        }

        Assert.Empty(_updates);
        Assert.Empty(_berichten);

        var goed = new PlayGroupRequest([licht.Id], 0, 0);
        var pauze = new PauseGroupRequest();
        Manager.HandleRequest(_rol["kind"], goed, CancellationToken.None);
        Manager.HandleRequest(_rol["verzorger"], pauze, CancellationToken.None);
        _stock.Verify(m => m.HandleRequest(_rol["kind"], goed, It.IsAny<CancellationToken>()), Times.Once);
        _stock.Verify(m => m.HandleRequest(_rol["verzorger"], pauze, It.IsAny<CancellationToken>()), Times.Once);
        Assert.DoesNotContain(_berichten, b => b.Tekst.Contains(Titel, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BuitenDeToegangstijdVerlaatHetKindDeGroepMetEenMelding()
    {
        // (e) De bewaking roept dit elke 30 s aan: binnen 90 s uit de groep.
        var kind = _accounts[Id("kind")];
        var uur = _h.Klok.GetLocalNow().Hour;
        kind.AccessSchedules.Add(new AccessSchedule(DynamicDayOfWeek.Everyday, uur, uur + 1, kind.Id));
        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        var decorator = (WatchDecorator)Manager;
        Assert.Empty(decorator.BewaakKinderen());
        Assert.True(decorator.IsLid(groep.GroupId, kind.Id));

        _h.Klok.Nu = _h.Klok.Nu.AddHours(2);
        Assert.Equal([(kind.Id, true)], decorator.BewaakKinderen());
        _stock.Verify(m => m.LeaveGroup(_rol["kind"], It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _stock.Verify(m => m.LeaveGroup(_rol["verzorger"], It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(["verzorger"], _groep!.Participants);
        Assert.False(decorator.IsLid(groep.GroupId, kind.Id));
        Assert.Empty(decorator.BewaakKinderen());

        // Buiten de toegangstijd komt het kind er ook niet opnieuw in.
        Assert.False(Ziet("kind", groep.GroupId));
        Join("kind", groep.GroupId);
        Assert.DoesNotContain("kind", _groep!.Participants);

        await _h.Dienst<InviteNotifier>().MeldBuitenToegangstijd(kind.Id, TestContext.Current.CancellationToken);
        var melding = Assert.Single(_berichten);
        Assert.Equal((string.Empty, _rol["kind"].Id), (melding.Controller, melding.Sessie));
        Assert.Equal("Je kijktijd is voorbij. Je bent uit de Watch Together-groep gehaald.", melding.Tekst);

        _h.Schakelaars.Zet("watch", false);
        Assert.Empty(decorator.BewaakKinderen());
    }

    [Fact]
    public async Task InactieveDecoratorGeeftInE16HetAdviesSyncPlayGeenVoorEenKind()
    {
        // (g) Geforceerd inactief: upstream SyncPlayManager zonder decorator.
        using var h = new Harnas(extraDiensten: diensten => diensten.AddSingleton(_stock.Object));
        h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        h.Schakelaars.Zet("watch", true);
        h.Sessies.Wie = new SessieIdentiteit(Id("beheerder"), true, false, true, "beheerder");
        _accounts[Id("kind")].SyncPlayAccess = SyncPlayUserAccessType.JoinGroups;
        var antwoord = await h.Roep("watch.rights_check");
        Assert.Equal(200, antwoord.Status);
        Volgt("WatchRechtencontrole", antwoord.Json);
        Assert.False((bool)antwoord.Json!["decorator"]!["active"]!);
        string[] Codes(string rol) => antwoord.Json["users"]!.AsArray().Single(u => (string?)u!["display_name"] == rol)!["findings"]!.AsArray().Select(f => (string)f!["code"]!).ToArray();
        Assert.Equal(["privacy_inactive_set_syncplay_none"], Codes("kind"));
        Assert.Empty(Codes("huishouden"));

        _accounts[Id("kind")].SyncPlayAccess = SyncPlayUserAccessType.None;
        Assert.Empty((await h.Roep("watch.rights_check")).Json!["users"]!.AsArray().Single(u => (string?)u!["display_name"] == "kind")!["findings"]!.AsArray());
    }

    [Fact]
    public async Task HubRolKindKrijgt403OpElkeConnectorrouteMetWatchAan()
    {
        _h.Koppel();
        Groep();
        foreach (var route in RouteTable.Alle.Where(r => r.Auth == JlAuth.Hub))
        {
            var antwoord = await _h.RoepHub(route.Id, _h.Hub.Token(_h.Klok.Nu, "kind"), pad: Harnas.PadVoor(route));
            Assert.Equal((403, "forbidden", "role_kind"), (antwoord.Status, antwoord.Code, antwoord.Reden));
        }
    }

    [Fact]
    public void UserDeletedHaaltHetAccountUitKidGuardians()
    {
        _h.Schakelaars.VerzorgersVan[Id("lid")] = [Id("verzorger")];
        Module.VerwijderGebruiker(Id("verzorger"));
        Assert.Empty(_h.Schakelaars.Verzorgers(Id("kind")));
        Assert.Empty(_h.Schakelaars.Verzorgers(Id("lid")));
        Module.VerwijderGebruiker(Id("kind"));
        Assert.False(_h.Schakelaars.VerzorgersVan.ContainsKey(Id("kind")));
    }

    // Regressie Adv1 (ronde 2): E7 op een ingetrokken uitnodiging is geen bestaansorakel voor de groep.
    [Fact]
    public async Task AfwijzenVanIngetrokkenUitnodigingVerraadtNietOfDeGroepNogBestaat()
    {
        var groep = Groep("prive");
        var u = Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("huishouden")], 120, _h.Klok.Nu).Single().Uitnodiging;
        Module.ZetStatus(u.Id, "ingetrokken", Id("eigenaar"), "invite_revoked", _h.Klok.Nu);
        Assert.False(Ziet("huishouden", groep.GroupId));
        MeldAan("huishouden");
        var pad = new Dictionary<string, string> { ["inviteId"] = u.Id.ToString() };
        var levend = await _h.Roep("watch.invites.decline", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad);
        Module.Beeindig(groep.GroupId, "reconcile", _h.Klok.Nu);
        _groep = null;
        var weg = await _h.Roep("watch.invites.decline", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: pad);
        Assert.Equal((409, "invite_revoked"), (levend.Status, levend.Reden));
        Assert.Equal((levend.Status, levend.Reden), (weg.Status, weg.Reden));

        // Bij een open uitnodiging is de groep zichtbaar en mag het antwoord wel group_ended zijn.
        var open = Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("genodigde")], 120, _h.Klok.Nu).Single().Uitnodiging;
        MeldAan("genodigde");
        var beeindigd = await _h.Roep("watch.invites.decline", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["inviteId"] = open.Id.ToString() });
        Assert.Equal((409, "group_ended"), (beeindigd.Status, beeindigd.Reden));
    }

    // Regressie Adv2 (ronde 2): na UserDeleted staat de GUID van de genodigde niet meer in het bewaarde E4-antwoord (JLT-65).
    [Fact]
    public async Task UserDeletedWistDeGenodigdeUitBewaardeIdempotentieAntwoorden()
    {
        var groep = Groep("prive");
        MeldAan("eigenaar");
        var antwoord = await _h.Roep("watch.invites.create", $$"""{"user_ids":["{{Id("huishouden")}}"]}""", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.GroupId.ToString() });
        Assert.Equal(201, antwoord.Status);
        var privacy = _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Privacy.PrivacyService>();
        Assert.True(privacy.TelGebruiker(Id("huishouden")) > 0);
        privacy.VerwijderGebruiker(Id("huishouden"));
        Assert.Equal(0, privacy.TelGebruiker(Id("huishouden")));
        var kern = new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().CoreDb, []);
        Assert.Equal(0, kern.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM idempotentie WHERE instr(lower(body), $i) > 0",
            ("$i", Id("huishouden").ToString()))));
    }

    // Regressie Adv3 (ronde 2): een lid krijgt geen uitnodiging, en E8 trekt een open uitnodiging in vóór LeaveGroup.
    [Fact]
    public async Task VerwijderdLidKomtNietTerugViaEenOpenUitnodiging()
    {
        var groep = Groep("prive");
        MeldAan("eigenaar");
        var nodig = await _h.Roep("watch.invites.create", $$"""{"user_ids":["{{Id("lid")}}"]}""", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["groupId"] = groep.GroupId.ToString() });
        Assert.Empty(nodig.Json!["invites"]!.AsArray());
        Assert.Equal("niet_uitnodigbaar", (string?)Assert.Single(nodig.Json["skipped"]!.AsArray())!["reason"]);

        // Een uitnodiging van vóór het lidmaatschap (of uit een race) staat nog open.
        Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("lid")], 120, _h.Klok.Nu);
        Assert.True(Module.HeeftOpenUitnodiging(groep.GroupId, Id("lid"), _h.Klok.Nu));
        ((WatchDecorator)Manager).Verwijder(groep.GroupId, Id("eigenaar"), Id("lid"));
        Assert.False(Module.HeeftOpenUitnodiging(groep.GroupId, Id("lid"), _h.Klok.Nu));
        Manager.JoinGroup(_rol["lid"], new JoinGroupRequest(groep.GroupId), CancellationToken.None);
        Assert.DoesNotContain("lid", _groep!.Participants);
        Assert.Equal(1, Audit("participant_removed"));
    }

    [Fact]
    public void E8ZonderAuditVerwijdertNiemand()
    {
        var groep = Groep("prive");
        Module.Nodig(groep.GroupId, Id("eigenaar"), [Id("huishouden")], 120, _h.Klok.Nu);
        new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), []).Met(v => JlDatabase.Voer(v, "DROP TABLE wt_audit"));
        Assert.ThrowsAny<Exception>(() => ((WatchDecorator)Manager).Verwijder(groep.GroupId, Id("eigenaar"), Id("lid")));
        _stock.Verify(m => m.LeaveGroup(It.IsAny<SessionInfo>(), It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains("lid", _groep!.Participants);
        Assert.True(((WatchDecorator)Manager).IsLid(groep.GroupId, Id("lid")));
    }

    [Fact]
    public async Task EigenaarHaaltDeelnemerViaUpstreamLeaveGroupUitDeGroepMetAudit()
    {
        var groep = Groep();
        MeldAan("eigenaar");
        var diagnose = await _h.Roep("watch.diagnostics", pad: new() { ["id"] = groep.GroupId.ToString() });
        var lid = diagnose.Json!["participants"]!.AsArray().Single(p => (string?)p!["display_name"] == "lid")!;
        var deelnemer = (string)lid["participant_id"]!;
        Assert.Equal(16, deelnemer.Length);
        MeldAan("lid");
        var zelf = await _h.Roep("watch.participants.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["groupId"] = groep.GroupId.ToString(), ["participantId"] = deelnemer });
        Assert.Equal(403, zelf.Status);
        MeldAan("eigenaar");
        var antwoord = await _h.Roep("watch.participants.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["groupId"] = groep.GroupId.ToString(), ["participantId"] = deelnemer });
        Assert.Equal((202, "verwijderd"), (antwoord.Status, (string?)antwoord.Json!["status"]));
        Volgt("WatchDeelnemerVerwijderd", antwoord.Json);
        Volgt("WatchDiagnose", diagnose.Json);
        _stock.Verify(m => m.LeaveGroup(_rol["lid"], It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(["eigenaar"], _groep!.Participants);
        Assert.False(((WatchDecorator)Manager).IsLid(groep.GroupId, Id("lid")));
        Assert.Equal(404, (await _h.Roep("watch.participants.remove", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["groupId"] = groep.GroupId.ToString(), ["participantId"] = deelnemer })).Status);
        Assert.Equal(1, Audit("participant_removed"));
    }

    [Fact]
    public void UserDeletedWistUitnodigingenEnMaaktDeAuditOnherleidbaar()
    {
        var groep = Groep("prive");
        var etag = Module.LeesMeta(groep.GroupId, Id("eigenaar")).Etag;
        Module.ZetMeta(groep.GroupId, Id("eigenaar"), etag, "huishouden", "wachten", 10, _h.Klok.Nu);
        Assert.True(Module.TelGebruiker(Id("genodigde")) > 0);
        var db0 = new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), []);
        var deelnemerIds = Rollen.Select(rol => Module.DeelnemerId(Id(rol))).ToList();
        // Het auditpseudoniem heeft een eigen afleiding: geen enkele auditwaarde begint met een participant_id van E9.
        var voor = db0.Met(v => JlDatabase.Rijen(v, "SELECT actor, doel FROM wt_audit").SelectMany(r => new[] { (string?)r[0], (string?)r[1] }).OfType<string>().ToList());
        Assert.NotEmpty(voor);
        Assert.DoesNotContain(voor, a => deelnemerIds.Any(d => a.StartsWith(d[..8], StringComparison.Ordinal)));
        Assert.True(Module.VerwijderGebruiker(Id("eigenaar")) > 0);
        Module.VerwijderGebruiker(Id("genodigde"));
        Assert.Equal(0, Module.TelGebruiker(Id("eigenaar")));
        Assert.Equal(0, Module.TelGebruiker(Id("genodigde")));
        var db = new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), []);
        Assert.Equal(0, db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite")));
        var actoren = db.Met(v => JlDatabase.Rijen(v, "SELECT actor FROM wt_audit").Select(r => (string?)r[0]).ToList());
        Assert.NotEmpty(actoren);
        Assert.All(actoren, a => Assert.Matches("^verwijderd-[0-9a-f]{8}$", a!));
        Assert.DoesNotContain(actoren, a => deelnemerIds.Any(d => a == "verwijderd-" + d[..8]));
        var gewist = Module.Wis()["deleted"]!.AsObject();
        Assert.True(gewist.ContainsKey("wt_invite") && gewist.ContainsKey("wt_audit"));
    }

    [Fact]
    public async Task RechtencontroleLeestAlleenEnWijzigtGeenUserPolicy()
    {
        _accounts[_rol["kind"].UserId].SyncPlayAccess = SyncPlayUserAccessType.CreateAndJoinGroups;
        _accounts[_rol["gast"].UserId].SetPermission(PermissionKind.EnableRemoteAccess, true);
        var voor = _accounts.Values.Select(Afdruk).ToList();
        MeldAan("beheerder");
        var antwoord = await _h.Roep("watch.rights_check");
        Assert.Equal(200, antwoord.Status);
        Volgt("WatchRechtencontrole", antwoord.Json);
        var gebruikers = antwoord.Json!["users"]!.AsArray();
        string[] Codes(string rol) => gebruikers.Single(u => (string?)u!["display_name"] == rol)!["findings"]!.AsArray().Select(f => (string)f!["code"]!).ToArray();
        Assert.Equal(["kid_can_create_groups"], Codes("kind"));
        Assert.Equal(["guest_remote_without_bitrate_limit"], Codes("gast"));
        Assert.Empty(Codes("huishouden"));
        Assert.Equal("niet_te_verifieren", (string?)antwoord.Json["tailscale_acl_precondition"]!["status"]);
        Assert.True((bool)antwoord.Json["decorator"]!["active"]!);
        Assert.Equal(voor, _accounts.Values.Select(Afdruk).ToList());
        _h.Gebruikers.Verify(g => g.UpdateUserAsync(It.IsAny<User>()), Times.Never);
        MeldAan("lid");
        Assert.Equal(403, (await _h.Roep("watch.rights_check")).Status);
    }

    /// <summary>Het antwoord volgt het gepubliceerde schema: geen onbekende velden, alle verplichte velden, recursief.</summary>
    private static void Volgt(string schema, System.Text.Json.Nodes.JsonNode? antwoord) =>
        VolgtSchema(OpenApiBouwer.Bouw()["components"]!["schemas"]![schema]!, antwoord, schema);

    internal static void VolgtSchema(System.Text.Json.Nodes.JsonNode schema, System.Text.Json.Nodes.JsonNode? waarde, string pad)
    {
        if (waarde is null)
        {
            Assert.True((bool?)schema["nullable"] == true, pad + " is null maar niet nullable");
            return;
        }

        if (schema["enum"] is System.Text.Json.Nodes.JsonArray keuzes && keuzes.Count > 0)
        {
            Assert.Contains(waarde.ToJsonString(), keuzes.Select(k => k!.ToJsonString()));
        }

        if (waarde is System.Text.Json.Nodes.JsonObject o && schema["properties"] is System.Text.Json.Nodes.JsonObject velden)
        {
            Assert.All(schema["required"]?.AsArray().Select(r => (string)r!) ?? [], r => Assert.True(o.ContainsKey(r), pad + "." + r + " ontbreekt"));
            foreach (var (naam, inhoud) in o)
            {
                Assert.True(velden.ContainsKey(naam), pad + "." + naam + " staat niet in het schema");
                VolgtSchema(velden[naam]!, inhoud, pad + "." + naam);
            }
        }
        else if (waarde is System.Text.Json.Nodes.JsonArray rij && schema["items"] is { } item)
        {
            foreach (var element in rij)
            {
                VolgtSchema(item, element, pad + "[]");
            }
        }
    }

    private static string Afdruk(User u) =>
        $"{u.Id}|{u.SyncPlayAccess}|{u.RemoteClientBitrateLimit}|{string.Join(',', u.Permissions.OrderBy(p => p.Kind).Select(p => p.Kind + "=" + p.Value))}";

    private long Audit(string actie) =>
        new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), [])
            .Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_audit WHERE actie=$a", ("$a", actie)));

    // ===== B03-023 ronde 2: de proeven van de tegenspreker, omgekeerd naar het juiste gedrag =====

    [Fact]
    public void VerzorgerDieNaDeJoinNaarVpnOfExternWisseltHaaltHetKindUitDeGroep()
    {
        foreach (var adres in new[] { Vpn, Extern, "fd7a:115c:a1e0::7", "fd00::7" })
        {
            _groep = null;
            _rol["verzorger"].RemoteEndPoint = Lan;
            var groep = VerzorgerGroep();
            Join("kind", groep.GroupId);
            Assert.Equal(["verzorger", "kind"], _groep!.Participants);
            var d = (WatchDecorator)Manager;
            Assert.Empty(d.BewaakKinderen());

            // Zelfde sessie-ID; upstream werkt RemoteEndPoint bij elke aanvraag bij.
            _rol["verzorger"].RemoteEndPoint = adres;
            d.ControleerSessies(null);
            Assert.Equal([(Id("kind"), false)], d.BewaakKinderen());
            Assert.Equal(["verzorger"], _groep!.Participants);
            Assert.False(d.IsLid(groep.GroupId, Id("kind")));
            Manager.LeaveGroup(_rol["verzorger"], new LeaveGroupRequest(), CancellationToken.None);
        }
    }

    [Fact]
    public void KindDatZelfNaarVpnWisseltGaatUitDeGroep()
    {
        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        _rol["kind"].RemoteEndPoint = Vpn;
        Assert.Equal([(Id("kind"), false)], ((WatchDecorator)Manager).BewaakKinderen());
        Assert.Equal(["verzorger"], _groep!.Participants);
    }

    [Fact]
    public void ModuleUitEnAanLaatGeenNietVerzorgerBijHetKind()
    {
        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        Assert.False(Ziet("huishouden", groep.GroupId));

        _h.Schakelaars.Zet("watch", false);
        ((WatchDecorator)Manager).ControleerSessies(null); // de bewaking doet dit elke 30 s; de boekhouding is leeg
        _h.Schakelaars.Zet("watch", true);

        // Onbekende deelnemers tellen als kind (fail-closed).
        Assert.False(Ziet("huishouden", groep.GroupId));
        Join("huishouden", groep.GroupId);
        Assert.Equal(["verzorger", "kind"], _groep!.Participants);

        // Een deelnemer zonder live sessie is niet te beoordelen en telt ook als kind.
        _groep = new GroupInfoDto(_groep.GroupId, _groep.GroupName, _groep.State, ["verzorger", "onbekend"], _groep.LastUpdatedAt);
        Assert.False(Ziet("huishouden", groep.GroupId));

        // Met alleen volwassenen (via hun live sessie te herkennen) blijft de groep gewoon zichtbaar.
        _groep = new GroupInfoDto(_groep.GroupId, _groep.GroupName, _groep.State, ["verzorger"], _groep.LastUpdatedAt);
        Assert.True(Ziet("huishouden", groep.GroupId));
    }

    [Fact]
    public void KindOpVpnOfBuitenDeToegangstijdMaaktGeenGroep()
    {
        foreach (var adres in new[] { Vpn, Extern, "fd00::7" })
        {
            _rol["kind"].RemoteEndPoint = adres;
            Assert.Null(Manager.NewGroup(_rol["kind"], new NewGroupRequest("Kind"), CancellationToken.None));
        }

        _rol["kind"].RemoteEndPoint = Lan;
        var kind = _accounts[Id("kind")];
        var uur = _h.Klok.GetLocalNow().Hour;
        kind.AccessSchedules.Add(new AccessSchedule(DynamicDayOfWeek.Everyday, uur + 2, uur + 3, kind.Id));
        Assert.Null(Manager.NewGroup(_rol["kind"], new NewGroupRequest("Kind"), CancellationToken.None));
        _stock.Verify(m => m.NewGroup(It.IsAny<SessionInfo>(), It.IsAny<NewGroupRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Null(_groep);

        // Een volwassene op VPN mag gewoon een groep maken.
        _rol["huishouden"].RemoteEndPoint = Vpn;
        Assert.NotNull(Manager.NewGroup(_rol["huishouden"], new NewGroupRequest("Volwassen"), CancellationToken.None));
    }

    [Fact]
    public void VerzorgerJointNietBijEenKindDatNaDeNieuweGroepNaarVpnWisselt()
    {
        var groep = Manager.NewGroup(_rol["kind"], new NewGroupRequest("Kind"), CancellationToken.None);
        _rol["kind"].RemoteEndPoint = Vpn;
        Assert.False(Ziet("verzorger", groep.GroupId));
        Join("verzorger", groep.GroupId);
        Assert.Equal(["kind"], _groep!.Participants);

        _rol["kind"].RemoteEndPoint = Lan;
        Join("verzorger", groep.GroupId);
        Assert.Equal(["kind", "verzorger"], _groep!.Participants);
    }

    [Fact]
    public async Task VolwasseneDieKindWordtGaatUitDeGroepVanEenNietVerzorger()
    {
        var groep = Groep(); // eigenaar + lid, geen verzorgers van "lid"
        _accounts[Id("lid")].MaxParentalRatingScore = 10; // BG-03: nu voorgesteld kind
        var d = (WatchDecorator)Manager;
        d.ControleerSessies(null);
        Assert.Equal([(Id("lid"), false)], d.BewaakKinderen());
        Assert.Equal(["eigenaar"], _groep!.Participants);
        Assert.False(d.IsLid(groep.GroupId, Id("lid")));

        await _h.Dienst<InviteNotifier>().MeldUitGroep(Id("lid"), TestContext.Current.CancellationToken);
        Assert.Equal("Je bent uit de Watch Together-groep gehaald.", Assert.Single(_berichten).Tekst);
    }

    [Fact]
    public async Task BewakingBlijftDraaienAlsDeMeldingGooit()
    {
        var kind = _accounts[Id("kind")];
        var uur = _h.Klok.GetLocalNow().Hour;
        kind.AccessSchedules.Add(new AccessSchedule(DynamicDayOfWeek.Everyday, uur, uur + 1, kind.Id));
        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        _h.Klok.Nu = _h.Klok.Nu.AddHours(2);

        // Upstream gooit ResourceNotFoundException als de sessie net verdwenen is (GetSessionToRemoteControl).
        _sessies.Setup(s => s.SendMessageCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageCommand>(), It.IsAny<CancellationToken>()))
            .Throws(new MediaBrowser.Common.Extensions.ResourceNotFoundException("Session not found."));
        Assert.Equal(0, await _h.Dienst<InviteNotifier>().MeldBuitenToegangstijd(kind.Id, TestContext.Current.CancellationToken));

        using var bewaking = ActivatorUtilities.CreateInstance<WatchBewaking>(_h.Diensten);
        await bewaking.StartAsync(TestContext.Current.CancellationToken);
        await WachtOp(() => !((WatchDecorator)Manager).IsLid(groep.GroupId, kind.Id));
        _stock.Verify(m => m.LeaveGroup(_rol["kind"], It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _sessies.Verify(s => s.SendMessageCommand(string.Empty, _rol["kind"].Id, It.IsAny<MessageCommand>(), It.IsAny<CancellationToken>()), Times.AtLeast(2));
        Assert.False(bewaking.ExecuteTask!.IsCompleted);
        await bewaking.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(bewaking.ExecuteTask!.IsFaulted);
    }

    [Fact]
    public async Task HangendeMeldingHoudtHetWeghalenEnHetStoppenNietTegen()
    {
        var kind = _accounts[Id("kind")];
        var uur = _h.Klok.GetLocalNow().Hour;
        kind.AccessSchedules.Add(new AccessSchedule(DynamicDayOfWeek.Everyday, uur, uur + 1, kind.Id));
        var groep = VerzorgerGroep();
        Join("kind", groep.GroupId);
        _h.Klok.Nu = _h.Klok.Nu.AddHours(2);

        // Een websocket die nooit antwoordt en het token negeert.
        var nooit = new TaskCompletionSource();
        _sessies.Setup(s => s.SendMessageCommand(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageCommand>(), It.IsAny<CancellationToken>()))
            .Returns(nooit.Task);
        using var bewaking = ActivatorUtilities.CreateInstance<WatchBewaking>(_h.Diensten);
        await bewaking.StartAsync(TestContext.Current.CancellationToken);
        await WachtOp(() => !((WatchDecorator)Manager).IsLid(groep.GroupId, kind.Id));
        _stock.Verify(m => m.LeaveGroup(_rol["kind"], It.IsAny<LeaveGroupRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        await bewaking.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(bewaking.ExecuteTask!.IsFaulted);
    }

    private static async Task WachtOp(Func<bool> klaar)
    {
        for (var i = 0; i < 200 && !klaar(); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.True(klaar());
    }
}
