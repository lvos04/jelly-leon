using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-44 (B03-029, B03-022, B03-023; JLT-05 deel beheer, JLT-09 deel): de routes achter de beheerpagina Watch Together.
/// Een gewone gebruiker krijgt overal 403; opruimen doet niets zonder bevestiging en raakt nooit gebruikers; opslaan wijzigt geen UserPolicy.
/// </summary>
public sealed class WatchBeheerPaginaTests : IDisposable
{
    private readonly Mock<ISyncPlayManager> _stock = new();
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly Harnas _h;
    private readonly User _beheerder = Maak("beheerder");
    private readonly User _kind = Maak("kind");
    private readonly User _gewoon = Maak("gewoon");

    public WatchBeheerPaginaTests()
    {
        foreach (var u in new[] { _beheerder, _kind, _gewoon })
        {
            _accounts[u.Id] = u;
        }

        _beheerder.SetPermission(PermissionKind.IsAdministrator, true);
        _kind.SyncPlayAccess = SyncPlayUserAccessType.JoinGroups;
        _kind.MaxParentalRatingScore = 10;
        _sessies.SetupGet(s => s.Sessions).Returns(() => []);
        _h = new Harnas(extraDiensten: d => d.AddSingleton(_sessies.Object));
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Zet("watch", true);
        Beheer();
    }

    public void Dispose() => _h.Dispose();

    private static User Maak(string naam) => new(naam, "proef", "proef");

    private void Beheer() => _h.Sessies.Wie = new SessieIdentiteit(_beheerder.Id, true, false, true, "beheerder");

    private void Gewoon() => _h.Sessies.Wie = new SessieIdentiteit(_gewoon.Id, false, false, true, "gewoon");

    private static string[] Idem() => ["Idempotency-Key: " + Guid.NewGuid()];

    private static string Afdruk(User u) =>
        $"{u.Id}|{u.SyncPlayAccess}|{u.RemoteClientBitrateLimit}|{string.Join(',', u.Permissions.OrderBy(p => p.Kind).Select(p => p.Kind + "=" + p.Value))}";

    private JlDatabase Db() => new(_h.Dienst<JlPaths>(), _h.Dienst<JlPaths>().ModuleDb(WatchTogetherModule.ModuleSlug), []);

    [Fact]
    public async Task GewoneGebruiker_Krijgt403OpE16E17E18EnDeInstellingen_EnDePaginaBevatGeenGegevens()
    {
        Gewoon();
        Assert.Equal(403, (await _h.Roep("watch.rights_check")).Status);
        Assert.Equal(403, (await _h.Roep("watch.overview")).Status);
        Assert.Equal(403, (await _h.Roep("watch.purge", """{"confirm":"WISSEN"}""", Idem())).Status);
        Assert.Equal(403, (await _h.Roep("watch.settings.get")).Status);
        Assert.Equal(403, (await _h.Roep("watch.settings.put", """{"max_participants":5}""", [.. Idem(), "If-Match: \"x\""])).Status);

        // De pagina-HTML is statisch: geen gebruikers-ID, geen naam, geen serverwaarde.
        using var stroom = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.JellyLeon.Configuration.watchPage.html")!;
        var html = await new StreamReader(stroom).ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotMatch(new Regex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}"), html);
        Assert.DoesNotContain(".innerHTML", html, StringComparison.Ordinal);
        foreach (var u in _accounts.Values)
        {
            Assert.DoesNotContain("\"" + u.Username + "\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ModuleUit_GeeftOpAlleBeheerroutes404()
    {
        _h.Schakelaars.Zet("watch", false);
        foreach (var id in new[] { "watch.rights_check", "watch.overview", "watch.settings.get" })
        {
            Assert.Equal(404, (await _h.Roep(id)).Status);
        }
    }

    [Fact]
    public async Task InactieveDecoratorMetKind_GeeftKritiekEnNietsGroens()
    {
        var antwoord = await _h.Roep("watch.rights_check");
        Assert.Equal(200, antwoord.Status);
        Assert.False((bool)antwoord.Json!["decorator"]!["active"]!);
        Assert.NotEqual("healthy", (string?)antwoord.Json["decorator"]!["health"]);
        var kind = antwoord.Json["users"]!.AsArray().Single(u => (string?)u!["display_name"] == "kind")!;
        Assert.Equal(["kritiek"], kind["findings"]!.AsArray().Select(f => (string)f!["severity"]!).ToArray());
        Assert.Equal("niet_te_verifieren", (string?)antwoord.Json["tailscale_acl_precondition"]!["status"]);
    }

    [Fact]
    public async Task Overzicht_ToontAlleenAantallenEnToestanden()
    {
        var antwoord = await _h.Roep("watch.overview");
        Assert.Equal(200, antwoord.Status);
        var json = antwoord.Json!;
        Assert.Equal(0, (int)json["active_groups"]!);
        Assert.Null(json["p95_drift_ms_24h"]);
        Assert.False((bool)json["decorator_active"]!);
        Assert.NotEqual("healthy", (string?)json["decorator_status"]);
        Assert.False(json["id"] is not null || json["type"] is not null);
        WatchPrivacyTests.VolgtSchema(OpenApiBouwer.Bouw()["components"]!["schemas"]!["WatchOverzicht"]!, json, "WatchOverzicht");
    }

    [Fact]
    public async Task OpruimenZonderBevestiging_DoetNiets()
    {
        var module = _h.Dienst<WatchTogetherModule>();
        module.Nodig(Guid.NewGuid(), _beheerder.Id, [_gewoon.Id], 120, _h.Klok.Nu);
        var voor = Db().Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite"));
        Assert.True(voor > 0);
        foreach (var body in new[] { "{}", """{"confirm":"wissen"}""", """{"confirm":"JA"}""", null })
        {
            Assert.Equal(422, (await _h.Roep("watch.purge", body, Idem())).Status);
        }

        Assert.Equal(voor, Db().Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite")));
    }

    [Fact]
    public async Task NaOpruimen_ZijnGebruikersOngewijzigdEnStaatErGeenGebruikersGuidMeerInDeEigenTabellen()
    {
        var module = _h.Dienst<WatchTogetherModule>();
        var groep = Guid.NewGuid();
        module.Nodig(groep, _beheerder.Id, [_gewoon.Id, _kind.Id], 120, _h.Klok.Nu);
        var voor = _accounts.Values.Select(Afdruk).ToList();
        var wis = await _h.Roep("watch.purge", """{"confirm":"WISSEN"}""", Idem());
        Assert.Equal(202, wis.Status);
        Assert.Equal(voor, _accounts.Values.Select(Afdruk).ToList());
        Assert.Equal(3, _accounts.Count);
        _h.Gebruikers.Verify(g => g.UpdateUserAsync(It.IsAny<User>()), Times.Never);
        _h.Gebruikers.Verify(g => g.DeleteUserAsync(It.IsAny<Guid>()), Times.Never);
        Assert.Equal(0, Db().Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM wt_invite")));
        var bytes = await File.ReadAllBytesAsync(_h.Dienst<JlPaths>().ModuleDb(WatchTogetherModule.ModuleSlug), TestContext.Current.CancellationToken);
        foreach (var u in _accounts.Values)
        {
            Assert.False(bytes.AsSpan().IndexOf(u.Id.ToByteArray()) >= 0);
            foreach (var vorm in new[] { "N", "D" })
            {
                Assert.False(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(u.Id.ToString(vorm))) >= 0);
            }
        }
    }

    [Fact]
    public async Task OpslaanVanDeInstellingen_WijzigtGeenUserPolicy_EnVraagEenActueleEtag()
    {
        var voor = _accounts.Values.Select(Afdruk).ToList();
        var lees = await _h.Roep("watch.settings.get");
        Assert.Equal(200, lees.Status);
        var etag = lees.Kop["ETag"];
        WatchPrivacyTests.VolgtSchema(OpenApiBouwer.Bouw()["components"]!["schemas"]!["WatchInstellingen"]!, lees.Json, "WatchInstellingen");

        var body = $$"""{"max_participants":5,"admission":"blokkeren","laggard_policy":"doorgaan_na_wachttijd","laggard_grace_seconds":12,"guest_user_ids":["{{_gewoon.Id}}"],"kid_guardians":[{"kid_user_id":"{{_kind.Id}}","guardian_user_ids":["{{_beheerder.Id}}"]}]}""";
        var ok = await _h.Roep("watch.settings.put", body, [.. Idem(), "If-Match: " + etag]);
        Assert.Equal(200, ok.Status);
        Assert.Equal(5, (int)ok.Json!["max_participants"]!);
        Assert.Equal("blokkeren", (string?)ok.Json["admission"]);
        Assert.Equal(("blokkeren", 5, 30), _h.Schakelaars.Toelating);
        Assert.True(_h.Schakelaars.IsGast(_gewoon.Id));
        Assert.Equal([_beheerder.Id], _h.Schakelaars.Verzorgers(_kind.Id));

        Assert.Equal(voor, _accounts.Values.Select(Afdruk).ToList());
        _h.Gebruikers.Verify(g => g.UpdateUserAsync(It.IsAny<User>()), Times.Never);

        // Verouderde ETag, ontbrekende ETag, ongeldige waarden en onbekende velden: niets verandert.
        var oud = await _h.Roep("watch.settings.put", """{"max_participants":6}""", [.. Idem(), "If-Match: " + etag]);
        Assert.True(oud.Status == 412, oud.Status + " " + oud.Json);
        Assert.Equal(428, (await _h.Roep("watch.settings.put", """{"max_participants":6}""", Idem())).Status);
        var nu = ok.Kop["ETag"];
        foreach (var slecht in new[] { """{"max_participants":99}""", """{"admission":"nee"}""", """{"laggard_grace_seconds":1}""", """{"guest_user_ids":["geen-uuid"]}""", """{"user_policy":{}}""", """{"external_mode":"vpn_gasten"}""" })
        {
            Assert.Equal(422, (await _h.Roep("watch.settings.put", slecht, [.. Idem(), "If-Match: " + nu])).Status);
        }

        Assert.Equal(("blokkeren", 5, 30), _h.Schakelaars.Toelating);
    }
}
