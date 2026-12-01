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
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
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
    private static readonly string[] Rollen = ["eigenaar", "lid", "genodigde", "huishouden", "gast", "verborgen", "beheerder", "kind"];

    private readonly Mock<ISyncPlayManager> _stock = new(MockBehavior.Strict);
    private readonly Mock<ISessionManager> _sessies = new();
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
            _rol[rol] = new SessionInfo(_sessies.Object, NullLogger.Instance) { Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = rol };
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
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_stock.Object, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
        });
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Gasten.Add(_rol["gast"].UserId);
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
    [InlineData("open", "eigenaar,lid,genodigde,huishouden,beheerder")]
    [InlineData("huishouden", "eigenaar,lid,genodigde,huishouden,beheerder")]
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
        foreach (var fout in new[] { """{"visibility":"iedereen"}""", """{"visibility":"open","laggard_grace_seconds":2}""", """{"visibility":"open","laggard_policy":"doorgaan_na_wachttijd"}""" })
        {
            Assert.Equal(422, (await _h.Roep("watch.meta.put", fout, ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string?)goed.Json["etag"]], pad)).Status);
        }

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
        Volgt(OpenApiBouwer.Bouw()["components"]!["schemas"]![schema]!, antwoord, schema);

    private static void Volgt(System.Text.Json.Nodes.JsonNode schema, System.Text.Json.Nodes.JsonNode? waarde, string pad)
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
                Volgt(velden[naam]!, inhoud, pad + "." + naam);
            }
        }
        else if (waarde is System.Text.Json.Nodes.JsonArray rij && schema["items"] is { } item)
        {
            foreach (var element in rij)
            {
                Volgt(item, element, pad + "[]");
            }
        }
    }

    private static string Afdruk(User u) =>
        $"{u.Id}|{u.SyncPlayAccess}|{u.RemoteClientBitrateLimit}|{string.Join(',', u.Permissions.OrderBy(p => p.Kind).Select(p => p.Kind + "=" + p.Value))}";

    private long Audit(string actie) =>
        new JlDatabase(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(Module.Slug), [])
            .Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_audit WHERE actie=$a", ("$a", actie)));
}
