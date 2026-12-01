using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Metadata;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Metadata;

/// <summary>
/// Module Metadata (B03-006, serverdeel): externe ID's en afleveringskoppeling met versie en zekerheid, correcties van
/// de beheerder die een metadataverversing overleven. Synthetische testserie zonder echte media (BG-37): het corpus
/// heeft geen serie met absolute nummering.
/// </summary>
public sealed class MetadataTests : IDisposable
{
    private static readonly string[] _leesLeden = ["GetItemById", "GetItemList", "add_ItemAdded", "add_ItemUpdated", "remove_ItemAdded", "remove_ItemUpdated"];
    private readonly TelMediaGuard _mg = new();
    private readonly Mock<IUserDataManager> _kijk = new(MockBehavior.Strict);
    private readonly Dictionary<Guid, UserItemData> _kijkgegevens = [];
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("7a7a7a7a-1111-4222-8333-444444444444") };
    private readonly Harnas _h;
    private readonly Series _serie = new() { Id = Guid.Parse("5e5e5e5e-1111-4222-8333-000000000001"), Name = "Testserie", DisplayOrder = "aired" };
    private readonly Episode _a;
    private readonly Episode _b;
    private readonly Episode _c;

    public MetadataTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IMediaGuardVervoer>(_mg);
            d.AddSingleton(_kijk.Object);
        });
        _h.Koppel();
        _h.Schakelaars.Zet("metadata", true);
        _serie.ProviderIds["AniDB"] = "4242";
        // A is S01E01; B is absoluut aflevering 13 (= S02E01), maar het bestand werd als S01E13 herkend.
        _a = Aflevering("5e5e5e5e-1111-4222-8333-00000000000a", 1, 1, "1001");
        _b = Aflevering("5e5e5e5e-1111-4222-8333-00000000000b", 1, 13, "1013");
        _c = Aflevering("5e5e5e5e-1111-4222-8333-00000000000c", 1, 2, "1002");
        _h.Bibliotheek.Setup(b => b.GetItemById(_serie.Id)).Returns(_serie);
        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery q) => new List<BaseItem> { _serie, _a, _b, _c }.Skip(q.StartIndex ?? 0).Take(q.Limit ?? int.MaxValue).ToList());

        // Kijkgegevens zoals upstream ze bewaart: per gebruiker en item-ID. Alleen lezen is toegestaan (strict mock).
        _kijkgegevens[_a.Id] = new UserItemData { Key = "a", Played = true, PlayCount = 1, PlaybackPositionTicks = 0 };
        _kijkgegevens[_b.Id] = new UserItemData { Key = "b", Played = false, PlaybackPositionTicks = 7_200_000_000 };
        _kijk.Setup(k => k.GetUserData(_kijker, It.IsAny<BaseItem>())).Returns((User _, BaseItem i) => _kijkgegevens.GetValueOrDefault(i.Id));
    }

    public void Dispose() => _h.Dispose();

    private Episode Aflevering(string id, int seizoen, int nummer, string tvdb)
    {
        var ep = new Episode { Id = Guid.Parse(id), SeriesId = _serie.Id, ParentIndexNumber = seizoen, IndexNumber = nummer, Name = "Aflevering " + nummer };
        ep.ProviderIds["Tvdb"] = tvdb;
        _h.Bibliotheek.Setup(b => b.GetItemById(ep.Id)).Returns(ep);
        return ep;
    }

    private static string Sleutel() => "Idempotency-Key: " + Guid.NewGuid();

    private Task<Antwoord> Item(Guid id) => _h.Roep("metadata.item", pad: new() { ["itemId"] = id.ToString() });

    private Task<Antwoord> Corrigeer(Guid id, string body) =>
        _h.Roep("metadata.corrections", body, [Sleutel()], new() { ["itemId"] = id.ToString() });

    private Task<Antwoord> HandelAf(string conflict, string besluit) =>
        _h.Roep("metadata.conflicts.resolve", "{\"decision\":\"" + besluit + "\"}", [Sleutel()], new() { ["conflictId"] = conflict });

    // De metadataverversing van de server: nieuwe nummers op dezelfde items, daarna ItemUpdated (zoals de ProviderManager).
    private void Ververs(string volgorde, Action wijzig)
    {
        _serie.DisplayOrder = volgorde;
        wijzig();
        Signaal(_serie, _a, _b, _c);
    }

    private void Signaal(params BaseItem[] items)
    {
        var scan = _h.Dienst<MetadataScan>();
        scan.Volg();
        foreach (var item in items)
        {
            _h.Bibliotheek.Raise(b => b.ItemUpdated += null, _h.Bibliotheek.Object, new ItemChangeEventArgs { Item = item, UpdateReason = ItemUpdateType.MetadataDownload });
        }

        scan.LaatLos();
    }

    private (bool Gezien, long Positie, int Keer)[] Kijkstand() =>
        [.. new[] { _a, _b, _c }.Select(e => _kijk.Object.GetUserData(_kijker, e) is { } d ? (d.Played, d.PlaybackPositionTicks, d.PlayCount) : (false, 0L, 0))];

    private static (int? Seizoen, int? Aflevering, int? Absoluut) Koppeling(Antwoord a) =>
        (a.Json!["episode"]!["season"]?.GetValue<int>(), a.Json["episode"]!["episode"]?.GetValue<int>(), a.Json["episode"]!["absolute"]?.GetValue<int>());

    [Fact]
    public async Task Acceptatie_S01E01VersusAbsoluutE13_BlijftCorrectGelinktNaMetadataRefresh()
    {
        var scan = _h.Dienst<MetadataScan>();
        Assert.Equal(4, scan.Ronde(() => true));
        var voorKijk = Kijkstand();
        var voorIds = new[] { _a.Id, _b.Id, _c.Id };

        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"absoluut 13 = S02E01"}""")).Status);
        Assert.Equal(200, (await Corrigeer(_a.Id, """{"field":"episode","value":{"season":1,"episode":1,"absolute":1},"reason":"eerste aflevering"}""")).Status);

        // Verversing 1: de serie gaat op absolute volgorde; IndexNumber is nu het absolute nummer.
        Ververs("absolute", () => (_a.ParentIndexNumber, _b.ParentIndexNumber) = (null, null));
        Assert.Equal(4, scan.Wachtend);
        Assert.Equal(4, scan.Ronde(() => true));

        var a = await Item(_a.Id);
        var b = await Item(_b.Id);
        Assert.Equal((1, 1, 1), Koppeling(a));
        Assert.Equal((2, 1, 13), Koppeling(b));
        Assert.Equal("beheerder", b.Json!["episode"]!["source"]!.GetValue<string>());
        Assert.Equal(1.0, b.Json["episode"]!["confidence"]!.GetValue<double>());
        Assert.Equal(13, b.Json["episode"]!["observed"]!["absolute"]!.GetValue<int>());
        Assert.Equal("absolute", b.Json["episode"]!["order"]!.GetValue<string>());
        Assert.Equal(2, b.Json["episode"]!["version"]!.GetValue<long>());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataItem", b.Json));
        Assert.Single(b.Json["conflicts"]!.AsArray());

        // Verversing 2: terug naar de foute herkenning S01E13; de correctie blijft, er komt geen tweede open conflict.
        Ververs("aired", () => (_a.ParentIndexNumber, _b.ParentIndexNumber) = (1, 1));
        scan.Ronde(() => true);
        b = await Item(_b.Id);
        Assert.Equal((2, 1, 13), Koppeling(b));
        Assert.Equal(3, b.Json!["episode"]!["version"]!.GetValue<long>());
        Assert.Single(b.Json["conflicts"]!.AsArray());
        Assert.Equal((1, 1, 1), Koppeling(await Item(_a.Id)));

        // Een identieke verversing maakt geen nieuwe versies.
        Ververs("aired", () => { });
        scan.Ronde(() => true);
        Assert.Equal(3, (await Item(_b.Id)).Json!["episode"]!["version"]!.GetValue<long>());

        // Harde eis: dezelfde items, dezelfde kijkstand, niets geschreven in de server of naar MediaGuard.
        Assert.Equal(voorIds, new[] { _a.Id, _b.Id, _c.Id });
        Assert.Equal(voorKijk, Kijkstand());
        GeenSchrijfactie();
    }

    [Fact]
    public async Task A_CorrectieOverleeftVerversing_OokVoorExternId()
    {
        var scan = _h.Dienst<MetadataScan>();
        scan.Ronde(() => true);
        Assert.Equal(200, (await Corrigeer(_c.Id, """{"field":"provider:Tvdb","value":"9002","reason":"verkeerde match"}""")).Status);

        _c.ProviderIds["Tvdb"] = "1102";
        Assert.Equal(0, scan.Ronde(() => true)); // zonder signaal geen werk: de volledige ronde was er net
        Signaal(_c);
        Assert.Equal(1, scan.Wachtend);
        Assert.Equal(1, scan.Ronde(() => true));

        var c = await Item(_c.Id);
        var tvdb = c.Json!["external_ids"]!.AsArray().Single(i => i!["provider"]!.GetValue<string>() == "Tvdb")!;
        Assert.Equal("9002", tvdb["value"]!.GetValue<string>());
        Assert.Equal("1102", tvdb["observed"]!.GetValue<string>());
        Assert.Equal(2, tvdb["version"]!.GetValue<long>());
        Assert.Equal("beheerder", tvdb["source"]!.GetValue<string>());
        var conflict = c.Json["conflicts"]!.AsArray().Single()!;
        Assert.Equal("provider:Tvdb", conflict["field"]!.GetValue<string>());

        // Het conflict afhandelen met "correctie houden" laat de correctie staan; een nieuwe verversing met dezelfde waarde opent niets.
        var af = await HandelAf(conflict["id"]!.GetValue<string>(), "keep_correction");
        Assert.Equal(200, af.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataConflict", af.Json));
        Assert.Equal(404, (await HandelAf(conflict["id"]!.GetValue<string>(), "keep_correction")).Status);
        scan.Ronde(() => true);
        Assert.Empty((await Item(_c.Id)).Json!["conflicts"]!.AsArray());
        Assert.Equal("9002", (await Item(_c.Id)).Json!["external_ids"]!.AsArray().Single(i => i!["provider"]!.GetValue<string>() == "Tvdb")!["value"]!.GetValue<string>());
        var lijst = await _h.Roep("metadata.conflicts", query: "status=resolved");
        Assert.Equal("keep_correction", lijst.Json!["items"]![0]!["decision"]!.GetValue<string>());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataConflicten", lijst.Json));
    }

    [Fact]
    public async Task B_KijkgegevensVanTestgebruikerVoorEnNaVerversingGelijk()
    {
        var scan = _h.Dienst<MetadataScan>();
        var voor = Kijkstand();
        Assert.Equal((true, 0L, 1), voor[0]);
        Assert.Equal((false, 7_200_000_000L, 0), voor[1]);

        scan.Ronde(() => true);
        await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"absoluut"}""");
        Ververs("absolute", () => _b.ParentIndexNumber = null);
        scan.Ronde(() => true);
        var conflict = (await Item(_b.Id)).Json!["conflicts"]!.AsArray().Single()!["id"]!.GetValue<string>();
        Assert.Equal(200, (await HandelAf(conflict, "accept_observed")).Status);
        Assert.Equal((null, null, 13), Koppeling(await Item(_b.Id)));

        Assert.Equal(voor, Kijkstand());
        _kijk.Verify(k => k.SaveUserData(It.IsAny<User>(), It.IsAny<BaseItem>(), It.IsAny<UserItemData>(), It.IsAny<UserDataSaveReason>(), It.IsAny<CancellationToken>()), Times.Never);
        // De module leest de kijkgegevens niet eens: alle aanroepen kwamen van de test zelf.
        Assert.All(_kijk.Invocations, i => Assert.Equal(nameof(IUserDataManager.GetUserData), i.Method.Name));
        Assert.DoesNotContain(typeof(MetadataModule).Assembly.GetTypes().Where(t => t.Namespace == typeof(MetadataModule).Namespace)
            .SelectMany(t => t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)).SelectMany(c => c.GetParameters()),
            p => p.ParameterType == typeof(IUserDataManager));
        GeenSchrijfactie();
    }

    [Fact]
    public async Task C_NulAanroepenNaarMediaGuard()
    {
        var scan = _h.Dienst<MetadataScan>();
        scan.Ronde(() => true);
        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"absoluut"}""")).Status);
        Ververs("absolute", () => { });
        scan.Ronde(() => true);
        await _h.Roep("metadata.conflicts");

        Assert.Equal(0, _mg.Aanroepen);
        var typen = typeof(MetadataModule).Assembly.GetTypes().Where(t => t.Namespace == typeof(MetadataModule).Namespace).ToList();
        Assert.NotEmpty(typen);
        var velden = typen.SelectMany(t => t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            .SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .Concat(typen.SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)).Select(f => f.FieldType))
            .ToList();
        Assert.NotEmpty(velden);
        Assert.DoesNotContain(velden, v => v == typeof(MediaGuardClient) || v == typeof(IMediaGuardVervoer));
    }

    [Fact]
    public async Task D_NietBeheerder_Krijgt403OpElkeRoute()
    {
        _h.Dienst<MetadataScan>().Ronde(() => true);
        _h.Sessies.Wie = new SessieIdentiteit(_kijker.Id, false, false);
        var routes = new[]
        {
            await Corrigeer(_b.Id, """{"field":"episode","value":{"absolute":13},"reason":"x"}"""),
            await HandelAf("1", "accept_observed"),
            await Item(_b.Id),
            await _h.Roep("metadata.conflicts"),
        };
        Assert.All(routes, r => Assert.Equal(403, r.Status));
        _h.Sessies.Wie = new SessieIdentiteit(_kijker.Id, true, false);
        Assert.Empty((await Item(_b.Id)).Json!["corrections"]!.AsArray());
    }

    [Fact]
    public async Task E_ModuleUit_Geeft404OpAlleRoutes()
    {
        _h.Schakelaars.Zet("metadata", false);
        Assert.Equal(404, (await Item(_b.Id)).Status);
        Assert.Equal(404, (await Corrigeer(_b.Id, """{"field":"episode","value":{"absolute":13},"reason":"x"}""")).Status);
        Assert.Equal(404, (await _h.Roep("metadata.conflicts")).Status);
        Assert.Equal(404, (await HandelAf("1", "accept_observed")).Status);

        // Uit = ook geen achtergrondwerk.
        var scan = _h.Dienst<MetadataScan>();
        Signaal(_b);
        Assert.Equal(0, scan.Wachtend);
        Assert.Equal(0, scan.Ronde(() => true));
    }

    [Fact]
    public async Task TweeBestandenOpEenAflevering_Is409()
    {
        _h.Dienst<MetadataScan>().Ronde(() => true);
        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"x"}""")).Status);

        var dubbel = await Corrigeer(_c.Id, """{"field":"episode","value":{"season":2,"episode":1},"reason":"x"}""");
        Assert.Equal(409, dubbel.Status);
        Assert.Equal("episode_taken", dubbel.Reden);
        Assert.Equal("episode_taken", (await Corrigeer(_c.Id, """{"field":"episode","value":{"absolute":13},"reason":"x"}""")).Reden);
        Assert.Equal("episode_taken", (await Corrigeer(_c.Id, """{"field":"episode","value":{"season":1,"episode":1},"reason":"x"}""")).Reden);
        Assert.Empty((await Item(_c.Id)).Json!["corrections"]!.AsArray());

        // Wissen (value weg) geeft B's plek vrij.
        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","reason":"terug"}""")).Status);
        Assert.Equal(200, (await Corrigeer(_c.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"x"}""")).Status);
        Assert.Equal(404, (await HandelAf("999", "keep_correction")).Status);
    }

    [Fact]
    public async Task VerwijderdItem_BlokkeertDeAfleveringNiet_EnZijnCorrectieBlijftStaan()
    {
        _h.Dienst<MetadataScan>().Ronde(() => true);
        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"x"}""")).Status);

        // Bestand B wordt vervangen: Jellyfin kent B niet meer, het nieuwe bestand D heeft een nieuw item-ID.
        _h.Bibliotheek.Setup(b => b.GetItemById(_b.Id)).Returns((BaseItem?)null);
        var d = Aflevering("5e5e5e5e-1111-4222-8333-00000000000d", 1, 13, "1013");
        Assert.Equal(404, (await Item(_b.Id)).Status);
        Assert.Equal(200, (await Corrigeer(d.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"vervangen bestand"}""")).Status);

        // Niets gewist: de correctie van B staat er nog (wees), naast die van D.
        Assert.Equal("2", _h.Dienst<MetadataModule>().Status(_h.Klok.Nu)["corrections"]!.ToJsonString());
        // Komt B terug, dan telt hij weer mee.
        _h.Bibliotheek.Setup(b => b.GetItemById(_b.Id)).Returns(_b);
        Assert.Equal("episode_taken", (await Corrigeer(_c.Id, """{"field":"episode","value":{"absolute":13},"reason":"x"}""")).Reden);
    }

    [Fact]
    public async Task BotsingTussenNummeringen_WordtHerkend()
    {
        // Eerst seizoen+aflevering (aired): alleen een absoluut nummer is dan niet te toetsen.
        var scan = _h.Dienst<MetadataScan>();
        scan.Ronde(() => true);
        Assert.Equal("episode_numbering", (await Corrigeer(_c.Id, """{"field":"episode","value":{"absolute":14},"reason":"x"}""")).Reden);

        // De serie gaat op absolute volgorde: B is waargenomen als {null, null, 13}, zonder correctie.
        Ververs("absolute", () => (_a.ParentIndexNumber, _b.ParentIndexNumber, _c.ParentIndexNumber) = (null, null, null));
        scan.Ronde(() => true);
        Assert.Equal((null, null, 13), Koppeling(await Item(_b.Id)));

        // {2,1} kan dezelfde aflevering zijn als absoluut 13: niet toetsbaar, dus beide nummeringen vereist.
        var alleenSeizoen = await Corrigeer(_c.Id, """{"field":"episode","value":{"season":2,"episode":1},"reason":"x"}""");
        Assert.Equal(409, alleenSeizoen.Status);
        Assert.Equal("episode_numbering", alleenSeizoen.Reden);
        Assert.Equal("episode_taken", (await Corrigeer(_c.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"x"}""")).Reden);
        Assert.Empty((await Item(_c.Id)).Json!["corrections"]!.AsArray());
        Assert.Equal(200, (await Corrigeer(_c.Id, """{"field":"episode","value":{"season":2,"episode":2,"absolute":14},"reason":"x"}""")).Status);
    }

    [Theory]
    [InlineData("""{"field":"episode","value":{"season":1},"reason":"x"}""")]
    [InlineData("""{"field":"episode","value":{"season":0,"episode":0},"reason":"x"}""")]
    [InlineData("""{"field":"episode","value":{"absolute":"13"},"reason":"x"}""")]
    [InlineData("""{"field":"episode","value":{"absolute":13,"extra":1},"reason":"x"}""")]
    [InlineData("""{"field":"episode","value":[13],"reason":"x"}""")]
    [InlineData("""{"field":"provider:Tv db","value":"1","reason":"x"}""")]
    [InlineData("""{"field":"provider:Tvdb","value":"","reason":"x"}""")]
    [InlineData("""{"field":"provider:Tvdb","value":12,"reason":"x"}""")]
    [InlineData("""{"field":"provider:Tvdb","value":"a\u0001b","reason":"x"}""")]
    [InlineData("""{"field":"titel","value":"x","reason":"x"}""")]
    [InlineData("""{"field":"episode","value":{"absolute":13}}""")]
    [InlineData("""{"field":"episode","value":{"absolute":13},"reason":"x","onbekend":1}""")]
    public async Task OngeldigeCorrectie_Is422(string body)
    {
        var antwoord = await Corrigeer(_c.Id, body);
        Assert.Equal(422, antwoord.Status);
        Assert.Empty((await Item(_c.Id)).Json!["corrections"]!.AsArray());
    }

    [Fact]
    public async Task Negatief_OnbekendItem_FilmEnQuery()
    {
        Assert.Equal(404, (await Item(Guid.NewGuid())).Status);
        Assert.Equal(404, (await _h.Roep("metadata.item", pad: new() { ["itemId"] = "geen-guid" })).Status);
        Assert.Equal(404, (await HandelAf("abc", "keep_correction")).Status);
        Assert.Equal(422, (await HandelAf("1", "weg")).Status);
        Assert.Equal(422, (await _h.Roep("metadata.conflicts", query: "status=alles")).Status);
        Assert.Equal(422, (await _h.Roep("metadata.conflicts", query: "limit=0")).Status);
        Assert.Equal(422, (await _h.Roep("metadata.conflicts", query: "cursor=-1")).Status);
        // Een afleveringskoppeling op een serie (geen aflevering) kan niet.
        Assert.Equal(422, (await Corrigeer(_serie.Id, """{"field":"episode","value":{"absolute":1},"reason":"x"}""")).Status);
        var serie = await Item(_serie.Id);
        Assert.Equal("series", serie.Json!["kind"]!.GetValue<string>());
        Assert.Null(serie.Json["episode"]);
        Assert.Equal("4242", serie.Json["external_ids"]![0]!["value"]!.GetValue<string>());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataItem", serie.Json));
    }

    [Fact]
    public async Task Conflicten_PaginaMetCursor()
    {
        var scan = _h.Dienst<MetadataScan>();
        scan.Ronde(() => true);
        foreach (var e in new[] { _a, _b, _c })
        {
            e.ProviderIds["Tvdb"] = "x" + e.IndexNumber;
        }

        Ververs("aired", () => { });
        scan.Ronde(() => true);
        var eerste = await _h.Roep("metadata.conflicts", query: "limit=2");
        Assert.Equal(2, eerste.Json!["items"]!.AsArray().Count);
        var cursor = eerste.Json["next_cursor"]!.GetValue<string>();
        var tweede = await _h.Roep("metadata.conflicts", query: "limit=2&cursor=" + cursor);
        Assert.Single(tweede.Json!["items"]!.AsArray());
        Assert.Null(tweede.Json["next_cursor"]);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataConflicten", tweede.Json));
        Assert.Equal(0.5, (await Item(_a.Id)).Json!["external_ids"]![0]!["confidence"]!.GetValue<double>());
    }

    [Fact]
    public void Planner_WeigertDanBlijftWachtrijStaan()
    {
        var scan = _h.Dienst<MetadataScan>();
        Assert.Equal(Kostenklasse.CpuLicht, PlannerRegels.Kosten(MetadataScan.JobType));
        scan.Volg();
        _h.Bibliotheek.Raise(b => b.ItemUpdated += null, _h.Bibliotheek.Object, new ItemChangeEventArgs { Item = _b });
        _h.Bibliotheek.Raise(b => b.ItemAdded += null, _h.Bibliotheek.Object, new ItemChangeEventArgs { Item = _a });
        scan.LaatLos();
        Assert.Equal(2, scan.Wachtend);
        _h.Bibliotheek.Raise(b => b.ItemUpdated += null, _h.Bibliotheek.Object, new ItemChangeEventArgs { Item = _c }); // losgelaten: niet meer gevolgd
        Assert.Equal(2, scan.Wachtend);

        Assert.Equal(0, scan.Ronde(() => false));
        Assert.Equal(2, scan.Wachtend);
        var vragen = 0;
        Assert.Equal(1, scan.Ronde(() => ++vragen == 1));
        Assert.Equal(1, scan.Wachtend);
        Assert.True(scan.Ronde(() => true) >= 1);
        Assert.Equal(0, scan.Wachtend);
        GeenSchrijfactie();
    }

    [Fact]
    public async Task GebruikerVerwijderd_AccountWordtVerwijderdTekst()
    {
        _h.Dienst<MetadataScan>().Ronde(() => true);
        Assert.Equal(200, (await Corrigeer(_b.Id, """{"field":"episode","value":{"season":2,"episode":1,"absolute":13},"reason":"x"}""")).Status);
        var module = _h.Dienst<MetadataModule>();
        var beheerder = _h.Sessies.Wie!.GebruikerId!.Value;
        Assert.Equal(1, module.TelGebruiker(beheerder));
        Assert.Equal(1, module.VerwijderGebruiker(beheerder));
        Assert.Equal(0, module.TelGebruiker(beheerder));
        Assert.Single((await Item(_b.Id)).Json!["corrections"]!.AsArray());
    }

    // Alleen lezende leden van de bibliotheek; geen UpdateItemAsync, CreateItem, DeleteItem of iets anders.
    private void GeenSchrijfactie()
    {
        Assert.All(_h.Bibliotheek.Invocations, i => Assert.Contains(i.Method.Name, _leesLeden));
        _kijk.Verify(k => k.SaveUserData(It.IsAny<User>(), It.IsAny<BaseItem>(), It.IsAny<UserItemData>(), It.IsAny<UserDataSaveReason>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, _mg.Aanroepen);
    }

    /// <summary>Een MediaGuard die bereikbaar is en elke aanroep telt.</summary>
    private sealed class TelMediaGuard : IMediaGuardVervoer
    {
        private int _aanroepen;

        public int Aanroepen => _aanroepen;

        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            Interlocked.Increment(ref _aanroepen);
            return Task.FromResult(new MgAntwoord(500, ReadOnlyMemory<byte>.Empty));
        }
    }
}
