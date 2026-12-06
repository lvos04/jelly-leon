using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>
/// Correctieroutes, review, meldingen en voorkeur per gebruiker (S-G4-15, B03-075; BG-33a, BG-33b) met tijdelijke SQLite en de
/// echte pipeline. Negatieve gevallen (a) tot en met (j) uit de opdracht staan bij de testnaam.
/// </summary>
public sealed class SegmentCorrectieTests : IDisposable
{
    private const long S = TimeSpan.TicksPerSecond;
    private readonly Mock<IDisplayPreferencesManager> _weergave = new(MockBehavior.Strict);
    private readonly Harnas _h;
    private readonly Guid _bib = Guid.NewGuid();
    private readonly Guid _serie = Guid.NewGuid();
    private readonly Guid _redacteur = Guid.NewGuid();
    private readonly Guid _kijker = Guid.NewGuid();
    private readonly Guid _kind = Guid.NewGuid();
    private readonly Guid _beheerder = Guid.NewGuid();
    private readonly Dictionary<Guid, User> _accounts = [];

    public SegmentCorrectieTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton(_weergave.Object));
        _h.Schakelaars.Zet("segments", true);
        foreach (var id in new[] { _redacteur, _kijker, _kind, _beheerder })
        {
            var account = new User("fixture", "fixture", "fixture") { Id = id };
            _accounts[id] = account;
            _h.Gebruikers.Setup(g => g.GetUserById(id)).Returns(account);
        }

        _h.Schakelaars.Editors.Add(_redacteur);
        Als(_redacteur);
    }

    private SegmentsModule Module => _h.Dienst<SegmentsModule>();

    public void Dispose() => _h.Dispose();

    private void Als(Guid gebruiker, bool beheerder = false, bool kind = false) => _h.Sessies.Wie = new SessieIdentiteit(gebruiker, beheerder, kind);

    /// <summary>Een geanalyseerde aflevering met een intro en aftiteling, zichtbaar voor de opgegeven accounts.</summary>
    private SegmentItem Aflevering(int ep, params Guid[] zichtbaar)
    {
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, ep, 1200 * S, 12345, SegmentGegevens.Hash("cor-" + ep),
            [new(MediaSegmentType.Intro, 10 * S, 40 * S, "detected", .9), new(MediaSegmentType.Outro, 1100 * S, 1190 * S, "detected", .9)]);
        Module.BewaarAnalyse(item);
        var video = new Episode { Id = item.ItemId, SeriesId = _serie, RunTimeTicks = item.Duur, DateModified = new DateTime(12345, DateTimeKind.Utc) };
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(video)).Returns([new Folder { Id = _bib }]);
        foreach (var g in zichtbaar.Length > 0 ? zichtbaar : [_redacteur, _beheerder, _kind, _kijker])
        {
            _h.Bibliotheek.Setup(b => b.GetItemById<Video>(item.ItemId, _accounts[g])).Returns(video);
        }

        return Module.Vind(item.ItemId)!;
    }

    private static Dictionary<string, string> Pad(SegmentItem item, Guid? correctie = null)
    {
        var pad = new Dictionary<string, string> { ["itemId"] = item.ItemId.ToString() };
        if (correctie is Guid c)
        {
            pad["correctionId"] = c.ToString();
        }

        return pad;
    }

    private string Etag(SegmentItem item) => SegmentsModule.ItemEtag(Module.Vind(item.ItemId)!);

    private static string[] Kop(string etag, string? sleutel = null) => ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid().ToString("D")), "If-Match: " + etag];

    private Task<Antwoord> Corrigeer(SegmentItem item, JsonObject body, string? etag = null, string? sleutel = null) =>
        _h.Roep("segments.correct", body.ToJsonString(), Kop(etag ?? Etag(item), sleutel), Pad(item));

    private Task<Antwoord> MaakOngedaan(SegmentItem item, Guid correctie, string? etag = null) =>
        _h.Roep("segments.undo", "{}", Kop(etag ?? Etag(item)), Pad(item, correctie));

    private Task<Antwoord> Meld(SegmentItem item, string soort = "wrong_start") =>
        _h.Roep("segments.report", new JsonObject { ["kind"] = soort, ["position_s"] = 12.5 }.ToJsonString(), ["Idempotency-Key: " + Guid.NewGuid().ToString("D")], Pad(item));

    private static JsonObject Op(string op, Guid? segment = null, string? type = null, double? start = null, double? einde = null)
    {
        var body = new JsonObject { ["op"] = op };
        if (segment is Guid s)
        {
            body["segment_id"] = s.ToString();
        }

        if (type is not null)
        {
            body["type"] = type;
        }

        if (start is double a && einde is double b)
        {
            body["start_s"] = a;
            body["end_s"] = b;
        }

        return body;
    }

    private Guid Vak(SegmentItem item, MediaSegmentType type) => SegmentsModule.SegmentId(item.ItemId, Module.Vind(item.ItemId)!.Kandidaten.First(k => k.Type == type));

    private long Rijen(string tabel) => MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM " + tabel));

    private T MetDb<T>(Func<SqliteConnection, T> werk)
    {
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("segments") + ";Pooling=False");
        v.Open();
        return werk(v);
    }

    private static Guid Correctie(Antwoord a) => Guid.Parse(a.Json!["correction_id"]!.GetValue<string>());

    [Fact]
    public async Task ElkeBewerkingSlaagtVoorEenRedacteurEnKomtInHetAlleenToevoegenLog()
    {
        var item = Aflevering(1);
        var stappen = new Func<JsonObject>[]
        {
            () => Op("confirm", Vak(item, MediaSegmentType.Intro)),
            () => Op("retype", Vak(item, MediaSegmentType.Intro), "recap"),
            () => Op("adjust", Vak(item, MediaSegmentType.Recap), start: 12, einde: 42),
            () => Op("add", type: "preview", start: 1192, einde: 1198),
            () => Op("mark_protected", start: 1195, einde: 1199), // een preview mag een beschermde scène raken
            () => Op("unmark_protected", start: 1195, einde: 1199),
            () => Op("reject", Vak(item, MediaSegmentType.Outro)),
            () => Op("delete", Vak(item, MediaSegmentType.Preview)),
        };
        foreach (var stap in stappen)
        {
            var body = stap();
            var antwoord = await Corrigeer(item, body);
            Assert.True(antwoord.Status == 200, body["op"] + ": " + antwoord.Json);
            Assert.Equal(Etag(item), antwoord.Kop["ETag"]);
            Assert.Equal("off", antwoord.Json!["propagation"]!["mode"]!.GetValue<string>());
        }

        var nu = Module.Vind(item.ItemId)!;
        Assert.Equal([new Tijdvak(MediaSegmentType.Recap, 12 * S, 42 * S, "manual", 1)], nu.Kandidaten);
        Assert.Single(nu.Afgewezen!);
        Assert.Null(nu.Beschermd);
        Assert.True(nu.Bevestigd);
        Assert.Equal(8, Rijen("corrections"));

        var log = await _h.Roep("segments.history", pad: Pad(item), query: "limit=5");
        Assert.Equal(200, log.Status);
        Assert.Equal(5, log.Json!["items"]!.AsArray().Count);
        Assert.Equal("delete", log.Json["items"]![0]!["op"]!.GetValue<string>());
        Assert.False(log.Json["items"]![0]!.AsObject().ContainsKey("author")); // de auteur ziet alleen een beheerder
        var rest = await _h.Roep("segments.history", pad: Pad(item), query: "cursor=" + log.Json["next_cursor"]!.GetValue<string>());
        Assert.Equal(3, rest.Json!["items"]!.AsArray().Count);
        Assert.Null(rest.Json["next_cursor"]);

        var events = _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 50).Events
            .Where(e => e["event_type"]!.GetValue<string>() == SegmentsModule.GecorrigeerdEvent).ToList();
        Assert.Equal(8, events.Count);
        Assert.All(events, e => Assert.Equal("user", e["actor"]!["type"]!.GetValue<string>()));
        Assert.All(events, e => Assert.DoesNotContain(_redacteur.ToString("N"), e.ToJsonString(), StringComparison.OrdinalIgnoreCase));
        Assert.All(events, e => Assert.DoesNotContain(_redacteur.ToString("D"), e.ToJsonString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OngedaanMakenHerstelExactDeVorigeVersieEnWeigertBijEenLatereCorrectie()
    {
        var item = Aflevering(1);
        var voor = SegmentsModule.Schrijf(Module.Vind(item.ItemId));
        var eerste = Correctie(await Corrigeer(item, Op("mark_protected", start: 1105, einde: 1110)));
        var tussen = SegmentsModule.Schrijf(Module.Vind(item.ItemId));
        Assert.NotEqual(voor, tussen);
        var tweede = Correctie(await Corrigeer(item, Op("adjust", Vak(item, MediaSegmentType.Intro), start: 5, einde: 35)));

        var geweigerd = await MaakOngedaan(item, eerste);
        Assert.Equal(409, geweigerd.Status);
        Assert.Equal("later_correction_exists", geweigerd.Reden);

        var terug = await MaakOngedaan(item, tweede);
        Assert.Equal(200, terug.Status);
        Assert.Equal(tussen, SegmentsModule.Schrijf(Module.Vind(item.ItemId)));
        Assert.Equal(409, (await MaakOngedaan(item, tweede)).Status); // al ongedaan
        Assert.Equal(422, (await MaakOngedaan(item, Correctie(terug))).Status); // een herstelactie zelf niet
        Assert.Equal(200, (await MaakOngedaan(item, eerste)).Status);
        Assert.Equal(voor, SegmentsModule.Schrijf(Module.Vind(item.ItemId)));
        Assert.Equal(SegmentsModule.ItemEtag(item), Etag(item));
        Assert.Equal(404, (await MaakOngedaan(item, Guid.NewGuid())).Status);

        var log = await _h.Roep("segments.history", pad: Pad(item));
        Assert.Equal(4, log.Json!["items"]!.AsArray().Count);
        Assert.Equal(Correctie(terug).ToString(), log.Json["items"]!.AsArray().Single(r => r!["correction_id"]!.GetValue<string>() == tweede.ToString())!["undone_by"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_GeenRedacteurKrijgt403OpElkeRedacteursrouteEnNietsVerandert()
    {
        var item = Aflevering(1, _redacteur, _kijker);
        var correctie = Correctie(await Corrigeer(item, Op("confirm", Vak(item, MediaSegmentType.Intro))));
        var voor = SegmentsModule.Schrijf(Module.Vind(item.ItemId));
        Als(_kijker);
        foreach (var antwoord in new[]
        {
            await Corrigeer(item, Op("delete", Vak(item, MediaSegmentType.Intro))), await MaakOngedaan(item, correctie),
            await _h.Roep("segments.history", pad: Pad(item)), await _h.Roep("segments.review"),
            await _h.Roep("segments.item", pad: Pad(item), query: "view=candidate"),
        })
        {
            Assert.Equal(403, antwoord.Status);
            Assert.Equal("not_editor", antwoord.Reden);
        }

        Assert.Equal(voor, SegmentsModule.Schrijf(Module.Vind(item.ItemId)));
        Assert.Equal(1, Rijen("corrections"));
        Assert.Equal(200, (await _h.Roep("segments.item", pad: Pad(item))).Status); // de gepubliceerde set blijft leesbaar
    }

    [Fact]
    public async Task B_KindOpDeRedacteurslijstOfMetBeheerdersvlagIsNooitRedacteur()
    {
        var item = Aflevering(1, _kind);
        _h.Schakelaars.Editors.Add(_kind);
        foreach (var beheerder in new[] { false, true })
        {
            Als(_kind, beheerder, kind: true);
            var antwoord = await Corrigeer(item, Op("delete", Vak(item, MediaSegmentType.Intro)));
            Assert.Equal(403, antwoord.Status);
            Assert.Equal("not_editor", antwoord.Reden);
            Assert.Equal("not_editor", (await _h.Roep("segments.review")).Reden);
        }

        Assert.Equal(0, Rijen("corrections"));
        Assert.Equal(2, Module.Vind(item.ItemId)!.Kandidaten.Length);
    }

    [Fact]
    public async Task C_ItemBuitenDeBibliotheekrechtenGeeft404EnStaatNietInDeReview()
    {
        var zichtbaar = Aflevering(1, _redacteur);
        var verborgen = Aflevering(2, _kijker);
        Assert.Equal(404, (await Corrigeer(verborgen, Op("delete", Vak(verborgen, MediaSegmentType.Intro)))).Status);
        Assert.Equal(404, (await _h.Roep("segments.history", pad: Pad(verborgen))).Status);
        Assert.Equal(404, (await MaakOngedaan(verborgen, Guid.NewGuid())).Status);
        Assert.Equal(404, (await Meld(verborgen)).Status);
        Assert.Equal(0, Rijen("corrections") + Rijen("reports"));

        Als(_kijker);
        Assert.Equal(202, (await Meld(verborgen, "missing")).Status);
        Als(_redacteur);
        Module.BewaarDetectie(zichtbaar.ItemId, [new(MediaSegmentType.Intro, 10 * S, 40 * S, "detected", .5)]);
        var review = await _h.Roep("segments.review");
        Assert.Equal(200, review.Status);
        var items = review.Json!["items"]!.AsArray().Select(p => p!["item_id"]!.GetValue<string>()).ToList();
        Assert.Contains(zichtbaar.ItemId.ToString(), items);
        Assert.DoesNotContain(verborgen.ItemId.ToString(), items);
    }

    [Fact]
    public async Task D_VerouderdeEtagGeeft412EnNietsIsGewijzigd()
    {
        var item = Aflevering(1);
        var oud = Etag(item);
        Assert.Equal(200, (await Corrigeer(item, Op("confirm", Vak(item, MediaSegmentType.Intro)))).Status);
        var voor = SegmentsModule.Schrijf(Module.Vind(item.ItemId));
        var mislukt = await Corrigeer(item, Op("delete", Vak(item, MediaSegmentType.Outro)), oud);
        Assert.Equal(412, mislukt.Status);
        Assert.Equal(Etag(item), mislukt.Json!["details"]!["huidige_etag"]!.GetValue<string>());
        Assert.Equal(voor, SegmentsModule.Schrijf(Module.Vind(item.ItemId)));
        Assert.Equal(1, Rijen("corrections"));
        Assert.Equal(412, (await MaakOngedaan(item, Guid.NewGuid(), oud)).Status);
        Assert.Equal(428, (await _h.Roep("segments.correct", Op("confirm").ToJsonString(), ["Idempotency-Key: " + Guid.NewGuid().ToString("D")], Pad(item))).Status);
    }

    [Fact]
    public async Task E_DezelfdeIdempotencyKeyTweeKeerGeeftHetzelfdeAntwoordEnEenCorrectie()
    {
        var item = Aflevering(1);
        var sleutel = Guid.NewGuid().ToString("D");
        var etag = Etag(item);
        var body = Op("adjust", Vak(item, MediaSegmentType.Intro), start: 11, einde: 41);
        var eerste = await Corrigeer(item, body, etag, sleutel);
        var tweede = await Corrigeer(item, body, etag, sleutel);
        Assert.Equal(200, eerste.Status);
        Assert.Equal(eerste.Status, tweede.Status);
        Assert.Equal(eerste.Json!.ToJsonString(), tweede.Json!.ToJsonString());
        Assert.Equal(1, Rijen("corrections"));
        Assert.Single(_h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 50).Events, e => e["event_type"]!.GetValue<string>() == SegmentsModule.GecorrigeerdEvent);
    }

    [Fact]
    public async Task F_De21steMeldingOpEenDagGeeft429MetRetryAfterEnDeDagErnaWeer202()
    {
        var item = Aflevering(1, _kijker);
        Als(_kijker);
        var voor = SegmentsModule.Schrijf(Module.Vind(item.ItemId));
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(202, (await Meld(item)).Status);
            _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        }

        var te = await Meld(item);
        Assert.Equal(429, te.Status);
        Assert.Equal((86400 - (20 * 60)).ToString(System.Globalization.CultureInfo.InvariantCulture), te.Kop["Retry-After"]);
        Assert.Equal(20, Rijen("reports"));
        Assert.Equal(voor, SegmentsModule.Schrijf(Module.Vind(item.ItemId))); // een melding wijzigt geen segment

        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(86400 - (20 * 60));
        Assert.Equal(202, (await Meld(item)).Status);
        _h.Schakelaars.Meldingen = (0, 30);
        Assert.Equal(429, (await Meld(item)).Status);

        // Gebundeld: hooguit één reviewevent per serie per uur, alleen aantallen.
        var review = _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 100).Events
            .Where(e => e["event_type"]!.GetValue<string>() == SegmentsModule.ReviewEvent).ToList();
        Assert.Equal(2, review.Count);
        Assert.Equal(1, review[0]!["payload"]!["reasons"]!["report"]!.GetValue<int>());
    }

    [Fact]
    public async Task G_MeldingVanEenKinderprofielGeeft403KidProfile()
    {
        var item = Aflevering(1, _kind);
        Als(_kind, kind: true);
        var antwoord = await Meld(item);
        Assert.Equal(403, antwoord.Status);
        Assert.Equal("kid_profile", antwoord.Reden);
        Assert.Equal(0, Rijen("reports"));
    }

    [Fact]
    public async Task H_VoorkeurIsAlleenVanDeEigenGebruiker()
    {
        Als(_kijker);
        var leeg = await _h.Roep("segments.preferences.get");
        Assert.Equal(200, leeg.Status);
        Assert.Equal("default", leeg.Json!["actions"]!["intro"]!.GetValue<string>());
        var zet = await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["intro"] = "skip" } }.ToJsonString(), Kop(leeg.Kop["ETag"]));
        Assert.Equal(200, zet.Status);
        Assert.Equal("skip", zet.Json!["actions"]!["intro"]!.GetValue<string>());
        Assert.Equal("default", zet.Json["actions"]!["credits"]!.GetValue<string>());

        // Een ander account leest en zet alleen zijn eigen rij; een gebruikersveld of ander pad bestaat niet.
        Als(_redacteur);
        var ander = await _h.Roep("segments.preferences.get");
        Assert.Equal("default", ander.Json!["actions"]!["intro"]!.GetValue<string>());
        var poging = new JsonObject { ["user"] = _kijker.ToString(), ["actions"] = new JsonObject { ["intro"] = "none" } }.ToJsonString();
        Assert.Equal(422, (await _h.Roep("segments.preferences.put", poging, Kop(ander.Kop["ETag"]))).Status);
        Assert.Equal(412, (await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject() }.ToJsonString(), Kop(zet.Kop["ETag"]))).Status);
        Als(_kijker);
        Assert.Equal("skip", (await _h.Roep("segments.preferences.get")).Json!["actions"]!["intro"]!.GetValue<string>());

        Assert.Equal(428, (await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject() }.ToJsonString(), ["Idempotency-Key: " + Guid.NewGuid().ToString("D")])).Status);
        Assert.Equal(422, (await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["intro"] = "altijd" } }.ToJsonString(), Kop(zet.Kop["ETag"]))).Status);

        // Een kinderprofiel mag alleen strenger: vragen of niets tonen, nooit automatisch overslaan.
        Als(_kind, kind: true);
        var kind = await _h.Roep("segments.preferences.get");
        var overslaan = await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["credits"] = "skip" } }.ToJsonString(), Kop(kind.Kop["ETag"]));
        Assert.Equal(403, overslaan.Status);
        Assert.Equal("kid_profile", overslaan.Reden);
        Assert.Equal(200, (await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["credits"] = "ask" } }.ToJsonString(), Kop(kind.Kop["ETag"]))).Status);
        Assert.Equal(2, Rijen("preferences"));
    }

    [Fact]
    public async Task I_NaVerwijderenVanEenGebruikerStaatGeenEnkeleGuidMeerInSegmentsDb()
    {
        var item = Aflevering(1);
        var correctie = Correctie(await Corrigeer(item, Op("confirm", Vak(item, MediaSegmentType.Intro))));
        Assert.Equal(202, (await Meld(item)).Status);
        var leeg = await _h.Roep("segments.preferences.get");
        Assert.Equal(200, (await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["recap"] = "ask" } }.ToJsonString(), Kop(leeg.Kop["ETag"]))).Status);
        var privacy = _h.Dienst<PrivacyService>();
        Assert.True(privacy.TelGebruiker(_redacteur) >= 3);

        privacy.VerwijderGebruiker(_redacteur);

        Assert.Equal(0, Module.TelGebruiker(_redacteur));
        Assert.Equal(1, Rijen("corrections")); // de correctie blijft, de auteur wordt een pseudoniem
        Assert.StartsWith("deleted:", MetDb(v => (string)JlDatabase.Scalar(v, "SELECT auteur FROM corrections")!), StringComparison.Ordinal);
        Assert.Equal(0, Rijen("reports") + Rijen("preferences"));
        var gevonden = MetDb(v =>
        {
            var tabellen = JlDatabase.Rijen(v, "SELECT name FROM sqlite_master WHERE type='table'").Select(r => (string)r[0]!).ToList();
            return tabellen.Sum(t =>
            {
                var kolommen = JlDatabase.Rijen(v, "SELECT name FROM pragma_table_info($t)", ("$t", t)).Select(r => (string)r[0]!).ToList();
                var waar = string.Join(" OR ", kolommen.Select(k => "instr(lower(CAST(\"" + k + "\" AS TEXT)), $n) > 0 OR instr(lower(CAST(\"" + k + "\" AS TEXT)), $d) > 0"));
                return JlDatabase.Getal(v, "SELECT count(*) FROM \"" + t + "\" WHERE " + waar, ("$n", _redacteur.ToString("N")), ("$d", _redacteur.ToString("D")));
            });
        });
        Assert.Equal(0, gevonden);
        var map = Path.GetDirectoryName(_h.Dienst<JlPaths>().ModuleDb("segments"))!;
        foreach (var bestand in Directory.GetFiles(map, "segments.db*"))
        {
            var inhoud = Encoding.ASCII.GetString(await File.ReadAllBytesAsync(bestand, TestContext.Current.CancellationToken)).ToLowerInvariant();
            Assert.DoesNotContain(_redacteur.ToString("N"), inhoud, StringComparison.Ordinal);
            Assert.DoesNotContain(_redacteur.ToString("D"), inhoud, StringComparison.Ordinal);
        }

        Als(_beheerder, beheerder: true);
        var log = await _h.Roep("segments.history", pad: Pad(item));
        Assert.StartsWith("deleted:", log.Json!["items"]![0]!["author"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(correctie.ToString(), log.Json["items"]![0]!["correction_id"]!.GetValue<string>());
    }

    [Fact]
    public async Task J_EenVoorkeurZettenRaaktDisplayPreferencesEnHetAccountNiet()
    {
        Als(_kijker);
        var leeg = await _h.Roep("segments.preferences.get");
        var zet = await _h.Roep("segments.preferences.put", new JsonObject { ["actions"] = new JsonObject { ["intro"] = "skip", ["recap"] = "none" } }.ToJsonString(), Kop(leeg.Kop["ETag"]));
        Assert.Equal(200, zet.Status);
        _weergave.VerifyNoOtherCalls();
        _h.Gebruikers.Verify(g => g.UpdateUserAsync(It.IsAny<User>()), Times.Never);
        Assert.Equal(1, Rijen("preferences"));
        Assert.Equal("skip", MetDb(v => (string)JlDatabase.Scalar(v, "SELECT json_extract(acties,'$.intro') FROM preferences")!));
    }

    [Fact]
    public void CorrectionsIsAlleenToevoegenOokVoorDirecteSql()
    {
        var item = Aflevering(1);
        Module.Corrigeer(item.ItemId, new SegmentsModule.Correctieverzoek("confirm", Vak(item, MediaSegmentType.Intro), null, null, null, null), Etag(item), _redacteur, _h.Klok.Nu);
        foreach (var sql in new[] { "DELETE FROM corrections", "UPDATE corrections SET na='[]'", "UPDATE corrections SET auteur='iemand'" })
        {
            var fout = Assert.Throws<SqliteException>(() => MetDb(v => JlDatabase.Voer(v, sql)));
            Assert.Contains("corrections_append_only", fout.Message, StringComparison.Ordinal);
        }

        Assert.Equal(1, MetDb(v => JlDatabase.Voer(v, "UPDATE corrections SET auteur='deleted:x'")));
        Assert.Equal(1, Rijen("corrections"));
    }

    [Fact]
    public async Task NieuweSegmentenBlijvenSchaduwTotDrieAfleveringenBevestigdZijn_BG33b()
    {
        var bevestigd = new[] { Aflevering(1), Aflevering(2), Aflevering(3) };
        var nieuw = Aflevering(4);
        for (var i = 0; i < bevestigd.Length; i++)
        {
            var fout = Assert.Throws<JlException>(() => Module.LegPublicatieVast(_bib, _serie, "published", Module.Versie, null, "beheer", _h.Klok.Nu));
            Assert.Equal("qc_sample_incomplete", fout.Details["reason"]!.GetValue<string>());
            Assert.Empty(Module.Gepubliceerd(nieuw.ItemId)); // schaduw
            await Corrigeer(bevestigd[i], Op("confirm", Vak(bevestigd[i], MediaSegmentType.Intro)));
            Assert.False(Module.Vind(bevestigd[i].ItemId)!.Bevestigd); // de aftiteling is nog afgeleid
            await Corrigeer(bevestigd[i], Op("confirm", Vak(bevestigd[i], MediaSegmentType.Outro)));
            Assert.True(Module.Vind(bevestigd[i].ItemId)!.Bevestigd);
        }

        Module.LegPublicatieVast(_bib, _serie, "published", Module.Versie, null, "beheer", _h.Klok.Nu);
        Assert.Equal(2, Module.Gepubliceerd(nieuw.ItemId).Length);
    }

    [Fact]
    public async Task OngeldigeBewerkingenGeven422Of501EnModuleUitGeeft404()
    {
        var item = Aflevering(1);
        await Corrigeer(item, Op("confirm", Vak(item, MediaSegmentType.Intro)));
        var overlap = await Corrigeer(item, Op("mark_protected", start: 20, einde: 25));
        Assert.Equal(422, overlap.Status);
        Assert.Equal(422, (await Corrigeer(item, Op("delete", Guid.NewGuid()))).Status);
        Assert.Equal(422, (await Corrigeer(item, Op("add", type: "intro", start: 50, einde: 51))).Status); // te kort (regel 6)
        Assert.Equal(422, (await Corrigeer(item, Op("onzin"))).Status);
        Assert.Equal(422, (await Corrigeer(item, Op("unmark_protected", start: 1, einde: 2))).Status);
        var variant = Op("confirm", Vak(item, MediaSegmentType.Outro));
        variant["scope"] = "variant";
        Assert.Equal(501, (await Corrigeer(item, variant)).Status);
        Assert.Equal(1, Rijen("corrections"));

        _h.Schakelaars.Zet("segments", false);
        foreach (var antwoord in new[]
        {
            await Corrigeer(item, Op("confirm", Guid.NewGuid()), "\"x\""), await MaakOngedaan(item, Guid.NewGuid(), "\"x\""),
            await _h.Roep("segments.history", pad: Pad(item)), await Meld(item), await _h.Roep("segments.review"),
            await _h.Roep("segments.preferences.get"), await _h.Roep("segments.preferences.put", "{\"actions\":{}}", Kop("\"x\"")),
        })
        {
            Assert.Equal(404, antwoord.Status);
        }
    }

    [Fact]
    public async Task ReviewToontOpenMeldingenEnFiltertOpReden()
    {
        var item = Aflevering(1, _redacteur, _kijker);
        Als(_kijker);
        Assert.Equal(202, (await Meld(item, "not_a_segment")).Status);
        Als(_redacteur);
        var review = await _h.Roep("segments.review", query: "reason=report");
        var punt = Assert.Single(review.Json!["items"]!.AsArray());
        Assert.Equal("report", punt!["reason"]!.GetValue<string>());
        Assert.Equal(_serie.ToString(), punt["series_id"]!.GetValue<string>());
        Assert.Equal(422, (await _h.Roep("segments.review", query: "reason=onzin")).Status);

        // Een correctie handelt de open meldingen van het item af.
        await Corrigeer(item, Op("confirm", Vak(item, MediaSegmentType.Intro)));
        Assert.Empty((await _h.Roep("segments.review", query: "reason=report")).Json!["items"]!.AsArray());
        Assert.Throws<JlException>(() => Module.Corrigeer(Guid.NewGuid(), new SegmentsModule.Correctieverzoek("confirm", null, null, null, null, null), "\"x\"", _redacteur, _h.Klok.Nu));
    }
}
