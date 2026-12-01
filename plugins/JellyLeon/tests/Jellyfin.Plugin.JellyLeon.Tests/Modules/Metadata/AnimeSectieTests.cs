using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Metadata;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Metadata;

/// <summary>
/// Universele bibliotheek (B03-002, serverdeel): de anime-overlay deelt films en series in als anime, movies of series met
/// de ene anime-definitie van F2 (alinea 9). Synthetische items zonder echte media (BG-37). Harde eis: items worden nooit
/// samengevoegd of gesplitst en de kijkgegevens blijven per item gelijk.
/// </summary>
public sealed class AnimeSectieTests : IDisposable
{
    private static readonly string[] _leesLeden = ["GetItemById", "GetItemList", "add_ItemAdded", "add_ItemUpdated", "remove_ItemAdded", "remove_ItemUpdated"];
    private static readonly Guid _animeMap = Guid.Parse("a0a0a0a0-1111-4222-8333-0000000000a0");
    private readonly Mock<IUserDataManager> _kijk = new(MockBehavior.Strict);
    private readonly Dictionary<(Guid Gebruiker, Guid Item), UserItemData> _kijkgegevens = [];
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("7a7a7a7a-1111-4222-8333-444444444444") };
    private readonly User _tweede = new("tweede", "lokaal", "lokaal") { Id = Guid.Parse("7a7a7a7a-1111-4222-8333-555555555555") };
    private readonly AnimeOptions _anime = new() { LibraryIds = [_animeMap], GenreNames = ["Anime"] };
    private readonly List<InternalItemsQuery> _gebruikersvragen = [];
    private readonly Harnas _h;

    // Zelfde titel: een anime-serie met absolute afleveringen en een gewone film.
    private readonly Series _animeSerie = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000001"), Name = "Proeftitel", DisplayOrder = "absolute", Genres = ["Anime", "Actie"] };
    private readonly Movie _film = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000002"), Name = "Proeftitel", Genres = ["Drama"] };
    private readonly Episode _ep1;
    private readonly Episode _ep13;

    // Randgevallen van de F2-regel.
    private readonly Movie _animatieBelgie = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000003"), Name = "Animatie uit België", Genres = ["Animatie"], ProductionLocations = ["Belgium"] };
    private readonly Movie _animatieJapan = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000004"), Name = "Animatie uit Japan", Genres = ["Animation"], ProductionLocations = ["Japan"] };
    private readonly Movie _uitAnimeMap = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000005"), Name = "Film in de animemap", Genres = ["Drama"] };
    private readonly Series _serie = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000006"), Name = "Gewone serie", DisplayOrder = "aired", Genres = ["Drama"] };
    private readonly Movie _verborgen = new() { Id = Guid.Parse("5e5e5e5e-2222-4222-8333-000000000007"), Name = "Niet voor de kijker", Genres = ["Anime"] };

    public AnimeSectieTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton(_kijk.Object);
            d.AddSingleton<Func<AnimeOptions>>(() => _anime);
        });
        _h.Koppel();
        _h.Schakelaars.Zet("metadata", true);
        _animeSerie.ProviderIds["AniDB"] = "4242";
        _film.ProviderIds["Tmdb"] = "1001";
        _ep1 = Aflevering("5e5e5e5e-2222-4222-8333-0000000000e1", 1);
        _ep13 = Aflevering("5e5e5e5e-2222-4222-8333-0000000000ed", 13);
        foreach (var item in Alle)
        {
            _h.Bibliotheek.Setup(b => b.GetItemById(item.Id)).Returns(item);
        }

        // Zoals de server: een gebruikersquery geeft alleen wat die gebruiker mag zien; de animemap bevat één film.
        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>())).Returns((InternalItemsQuery q) =>
        {
            if (q.User is not null)
            {
                _gebruikersvragen.Add(q);
                return [.. Titels.Where(t => t != _verborgen || q.User.Id != _kijker.Id).OrderBy(t => t.Name, StringComparer.Ordinal)];
            }

            return q.ParentId == _animeMap ? [_uitAnimeMap, _verborgen]
                : [.. Alle.Skip(q.StartIndex ?? 0).Take(q.Limit ?? int.MaxValue)];
        });
        _h.Gebruikers.Setup(g => g.GetUserById(_kijker.Id)).Returns(_kijker);
        _h.Gebruikers.Setup(g => g.GetUserById(_tweede.Id)).Returns(_tweede);
        _h.Gebruikers.Setup(g => g.GetUserById(It.Is<Guid>(id => id != _kijker.Id && id != _tweede.Id))).Returns((User?)null);
        _h.Sessies.Wie = new SessieIdentiteit(_kijker.Id, false, false);

        // Kijkgegevens zoals upstream ze bewaart: per gebruiker en item-ID; alleen lezen (strict mock).
        Zet(_kijker, _film, new() { Key = "film", Played = true, PlayCount = 2, IsFavorite = true });
        Zet(_kijker, _ep13, new() { Key = "ep13", Played = false, PlaybackPositionTicks = 7_200_000_000 });
        Zet(_tweede, _ep1, new() { Key = "ep1", Played = true, PlayCount = 1, Rating = 8 });
        Zet(_tweede, _film, new() { Key = "film2", Played = false, PlaybackPositionTicks = 15_000_000, Likes = true });
        _kijk.Setup(k => k.GetUserData(It.IsAny<User>(), It.IsAny<BaseItem>()))
            .Returns((User u, BaseItem i) => _kijkgegevens.GetValueOrDefault((u.Id, i.Id)));
    }

    private BaseItem[] Titels => [_animeSerie, _film, _animatieBelgie, _animatieJapan, _uitAnimeMap, _serie, _verborgen];

    private BaseItem[] Alle => [.. Titels, _ep1, _ep13];

    public void Dispose() => _h.Dispose();

    private Episode Aflevering(string id, int absoluut)
    {
        var ep = new Episode { Id = Guid.Parse(id), SeriesId = _animeSerie.Id, IndexNumber = absoluut, Name = "Aflevering " + absoluut };
        ep.ProviderIds["AniDB"] = "e" + absoluut;
        return ep;
    }

    private void Zet(User u, BaseItem i, UserItemData d) => _kijkgegevens[(u.Id, i.Id)] = d;

    private Task<Antwoord> Sectie(string sectie, string? query = null) =>
        _h.Roep("metadata.sections", pad: new() { ["section"] = sectie }, query: query);

    private async Task<Antwoord> Item(Guid id)
    {
        var wie = _h.Sessies.Wie;
        _h.Sessies.Wie = new SessieIdentiteit(Guid.Parse("11111111-2222-4333-8444-555555555555"), true, false);
        try
        {
            return await _h.Roep("metadata.item", pad: new() { ["itemId"] = id.ToString() });
        }
        finally
        {
            _h.Sessies.Wie = wie;
        }
    }

    private static Guid[] Ids(Antwoord a) => [.. a.Json!["items"]!.AsArray().Select(i => i!["item_id"]!.GetValue<Guid>())];

    // Alle kijkgegevens per (gebruiker, item), via de publieke leesroute van de server, voor elke gebruiker en elk item.
    private Dictionary<(Guid, Guid), (bool, long, int, bool, double?, bool?)> Kijkstand() =>
        (from u in new[] { _kijker, _tweede }
         from i in Alle
         let d = _kijk.Object.GetUserData(u, i)
         select ((u.Id, i.Id), d is null ? (false, 0L, 0, false, (double?)null, (bool?)null) : (d.Played, d.PlaybackPositionTicks, d.PlayCount, d.IsFavorite, d.Rating, d.Likes)))
        .ToDictionary(x => x.Item1, x => x.Item2);

    // De volledige bibliotheekscan van de server zoals de plugin hem ziet: ItemUpdated voor elk item, daarna de volledige ronde.
    private int VolledigeScan()
    {
        var scan = _h.Dienst<MetadataScan>();
        scan.Volg();
        foreach (var item in Alle)
        {
            _h.Bibliotheek.Raise(b => b.ItemUpdated += null, _h.Bibliotheek.Object, new ItemChangeEventArgs { Item = item, UpdateReason = ItemUpdateType.MetadataImport });
        }

        scan.LaatLos();
        return scan.Ronde(() => true);
    }

    private void GeenSchrijfactie()
    {
        Assert.All(_h.Bibliotheek.Invocations, i => Assert.Contains(i.Method.Name, _leesLeden));
        Assert.All(_h.Gebruikers.Invocations, i => Assert.Equal(nameof(IUserManager.GetUserById), i.Method.Name));
        _kijk.Verify(k => k.SaveUserData(It.IsAny<User>(), It.IsAny<BaseItem>(), It.IsAny<UserItemData>(), It.IsAny<UserDataSaveReason>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.All(_kijk.Invocations, i => Assert.Equal(nameof(IUserDataManager.GetUserData), i.Method.Name));
    }

    [Fact]
    public async Task Acceptatie_AnimeMetAbsoluteAfleveringenEnFilmMetZelfdeTitel_BlijvenAparteItems()
    {
        // Elk item één keer uit de signalen en één keer uit de volledige ronde.
        Assert.Equal(2 * Alle.Length, VolledigeScan());

        var anime = await Sectie("anime");
        var films = await Sectie("movies");
        Assert.Equal(200, anime.Status);
        Assert.Contains(_animeSerie.Id, Ids(anime));
        Assert.DoesNotContain(_film.Id, Ids(anime));
        Assert.Contains(_film.Id, Ids(films));
        Assert.DoesNotContain(_animeSerie.Id, Ids(films));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataSectie", anime.Json));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataSectie", films.Json));

        // Twee items, elk met de eigen soort, sectie en externe ID's; de afleveringen blijven bij de serie, met hun absolute nummer.
        var serie = await Item(_animeSerie.Id);
        var film = await Item(_film.Id);
        Assert.Equal(("series", "anime", "4242"), (serie.Json!["kind"]!.GetValue<string>(), serie.Json["section"]!.GetValue<string>(), serie.Json["external_ids"]![0]!["value"]!.GetValue<string>()));
        Assert.Equal(("movie", "movies", "1001"), (film.Json!["kind"]!.GetValue<string>(), film.Json["section"]!.GetValue<string>(), film.Json["external_ids"]![0]!["value"]!.GetValue<string>()));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MetadataItem", serie.Json));
        var ep13 = await Item(_ep13.Id);
        Assert.Equal("anime", ep13.Json!["section"]!.GetValue<string>());
        Assert.Equal(13, ep13.Json["episode"]!["absolute"]!.GetValue<int>());
        Assert.Equal(1, (await Item(_ep1.Id)).Json!["episode"]!["absolute"]!.GetValue<int>());
        Assert.Equal(2, anime.Json!["items"]!.AsArray().Concat(films.Json!["items"]!.AsArray()).Count(i => i!["name"]!.GetValue<string>() == "Proeftitel"));
        GeenSchrijfactie();
    }

    [Fact]
    public async Task A_FilmEnAnimeMetZelfdeTitel_KijkgegevensStaanElkOpHetEigenItem()
    {
        var voor = Kijkstand();
        VolledigeScan();
        await Sectie("anime");
        await Sectie("movies");

        var na = Kijkstand();
        Assert.Equal(voor, na);
        Assert.Equal((true, 0L, 2, true, (double?)null, (bool?)null), na[(_kijker.Id, _film.Id)]);
        Assert.Equal((false, 0L, 0, false, (double?)null, (bool?)null), na[(_kijker.Id, _animeSerie.Id)]);
        Assert.Equal((false, 7_200_000_000L, 0, false, (double?)null, (bool?)null), na[(_kijker.Id, _ep13.Id)]);
        Assert.Equal((true, 0L, 1, false, 8.0, (bool?)true), na[(_tweede.Id, _ep1.Id)]); // upstream leidt Likes af uit Rating
        Assert.NotEqual(_film.Id, _animeSerie.Id);
        GeenSchrijfactie();
    }

    [Fact]
    public async Task B_UserDataVanDeTestgebruikersVoorEnNaEenVolledigeBibliotheekscanGelijk()
    {
        var voor = Kijkstand();
        var itemsVoor = Alle.Select(i => (i.Id, i.GetType(), i.Name)).ToArray();
        Assert.Equal(Alle.Length * 2, voor.Count);
        Assert.Equal(4, voor.Values.Count(v => v != default((bool, long, int, bool, double?, bool?))));

        // Twee volledige scans met de overlay ertussen; daarna ook de afleveringen opvragen.
        VolledigeScan();
        foreach (var s in MetadataBibliotheek.Secties)
        {
            Assert.Equal(200, (await Sectie(s)).Status);
        }

        VolledigeScan();
        foreach (var item in Alle)
        {
            Assert.Equal(200, (await Item(item.Id)).Status);
        }

        Assert.Equal(voor, Kijkstand());
        Assert.Equal(itemsVoor, Alle.Select(i => (i.Id, i.GetType(), i.Name)).ToArray());
        GeenSchrijfactie();
    }

    [Fact]
    public async Task C_ItemDatVolgensF2GeenAnimeIs_VerandertNietVanSoort()
    {
        VolledigeScan();
        var belgie = await Item(_animatieBelgie.Id);
        Assert.Equal(("movie", "movies"), (belgie.Json!["kind"]!.GetValue<string>(), belgie.Json["section"]!.GetValue<string>()));
        var serie = await Item(_serie.Id);
        Assert.Equal(("series", "series"), (serie.Json!["kind"]!.GetValue<string>(), serie.Json["section"]!.GetValue<string>()));
        Assert.Equal([_serie.Id], Ids(await Sectie("series")));
        Assert.Contains(_animatieBelgie.Id, Ids(await Sectie("movies")));
        Assert.IsType<Movie>(_animatieBelgie);

        // Regel 1 (animemap) en regel 3 (Animatie + Japan) maken wel anime; dat verandert alleen de sectie, niet het item.
        var anime = Ids(await Sectie("anime"));
        Assert.Equal([_animatieJapan.Id, _uitAnimeMap.Id, _animeSerie.Id], anime);
        Assert.Equal(("movie", "anime"), ((await Item(_uitAnimeMap.Id)).Json!["kind"]!.GetValue<string>(), (await Item(_uitAnimeMap.Id)).Json!["section"]!.GetValue<string>()));
        GeenSchrijfactie();
    }

    [Theory]
    [InlineData(false, new[] { "Anime" }, new string[0])]
    [InlineData(false, new[] { "anime" }, new string[0])]
    [InlineData(false, new[] { "Animatie" }, new[] { "Japan" })]
    [InlineData(false, new[] { "Animation" }, new[] { "japan" })]
    [InlineData(false, new[] { "Animatie" }, new[] { "Belgium" })]
    [InlineData(false, new[] { "Drama" }, new[] { "Japan" })]
    [InlineData(true, new[] { "Drama" }, new string[0])]
    [InlineData(false, new string[0], new string[0])]
    public async Task EenDefinitie_SectieVolgtDeAnimeRegelVanDeAanbevelingen(bool inAnimeMap, string[] genres, string[] landen)
    {
        var item = new Movie { Id = Guid.NewGuid(), Name = "Geval", Genres = genres, ProductionLocations = landen };
        _h.Bibliotheek.Setup(b => b.GetItemById(item.Id)).Returns(item);
        _h.Bibliotheek.Setup(b => b.GetItemList(It.Is<InternalItemsQuery>(q => q.ParentId == _animeMap))).Returns(inAnimeMap ? [item] : []);
        var titel = new Titel(item.Id.ToString("N"), "Movie") { Genres = genres, Landen = landen, AnimeBibliotheek = inAnimeMap, AnimeGenres = _anime.GenreNames };

        var sectie = (await Item(item.Id)).Json!["section"]!.GetValue<string>();
        Assert.Equal(titel.Anime ? "anime" : "movies", sectie);
    }

    [Fact]
    public async Task Toegang_AlleenZichtbareItems_EnDeQueryDraagtDeGebruiker()
    {
        Assert.DoesNotContain(_verborgen.Id, Ids(await Sectie("anime")));
        Assert.All(_gebruikersvragen, q => Assert.Equal(_kijker.Id, q.User!.Id));
        _h.Sessies.Wie = new SessieIdentiteit(_tweede.Id, false, false);
        Assert.Contains(_verborgen.Id, Ids(await Sectie("anime")));

        // Onbekend account: 403; niet aangemeld: 401; module uit: 404; onbekende sectie: 404; ongeldige pagina: 422.
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);
        Assert.Equal(403, (await Sectie("anime")).Status);
        _h.Sessies.Wie = null;
        Assert.Equal(401, (await Sectie("anime")).Status);
        _h.Sessies.Wie = new SessieIdentiteit(_kijker.Id, false, false);
        Assert.Equal(404, (await Sectie("muziek")).Status);
        Assert.Equal(422, (await Sectie("anime", "limit=0")).Status);
        Assert.Equal(422, (await Sectie("anime", "cursor=-1")).Status);
        _h.Schakelaars.Zet("metadata", false);
        Assert.Equal(404, (await Sectie("anime")).Status);
        Assert.Equal(404, (await Item(_film.Id)).Status);
    }

    [Fact]
    public async Task Pagina_MetCursor_EnCorrectieVanDeBeheerderInDeExterneIds()
    {
        var eerste = await Sectie("anime", "limit=2");
        Assert.Equal(2, eerste.Json!["items"]!.AsArray().Count);
        var tweede = await Sectie("anime", "limit=2&cursor=" + eerste.Json["next_cursor"]!.GetValue<string>());
        Assert.Equal([_animeSerie.Id], Ids(tweede));
        Assert.Null(tweede.Json!["next_cursor"]);

        var wie = _h.Sessies.Wie;
        _h.Sessies.Wie = new SessieIdentiteit(Guid.Parse("11111111-2222-4333-8444-555555555555"), true, false);
        Assert.Equal(200, (await _h.Roep("metadata.corrections", """{"field":"provider:AniDB","value":"4343","reason":"verkeerde match"}""",
            ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = _animeSerie.Id.ToString() })).Status);
        _h.Sessies.Wie = wie;
        var serie = (await Sectie("anime")).Json!["items"]!.AsArray().Single(i => i!["item_id"]!.GetValue<Guid>() == _animeSerie.Id)!;
        Assert.Equal("4343", serie["external_ids"]!["AniDB"]!.GetValue<string>());
        Assert.Equal("4242", _animeSerie.ProviderIds["AniDB"]); // de server is niet aangeraakt
        GeenSchrijfactie();
    }

    [Fact]
    public async Task Pagina_CursorBijIntMax_GeeftGeenNegatieveVolgendeCursor()
    {
        var a = await Sectie("anime", "cursor=2147483647&limit=50");
        Assert.Equal(200, a.Status);
        Assert.Empty(a.Json!["items"]!.AsArray());
        Assert.Null(a.Json["next_cursor"]);
    }

    [Fact]
    public async Task ExterneIds_CorrectieMetAndereHoofdletters_GeeftEenSleutel()
    {
        var wie = _h.Sessies.Wie;
        _h.Sessies.Wie = new SessieIdentiteit(Guid.Parse("11111111-2222-4333-8444-555555555555"), true, false);
        Assert.Equal(200, (await _h.Roep("metadata.corrections", """{"field":"provider:anidb","value":"4343","reason":"verkeerde match"}""",
            ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = _animeSerie.Id.ToString() })).Status);
        _h.Sessies.Wie = wie;
        var serie = (await Sectie("anime")).Json!["items"]!.AsArray().Single(i => i!["item_id"]!.GetValue<Guid>() == _animeSerie.Id)!;
        var ids = serie["external_ids"]!.AsObject();
        Assert.Equal("4343", Assert.Single(ids, kv => string.Equals(kv.Key, "anidb", StringComparison.OrdinalIgnoreCase)).Value!.GetValue<string>());
        Assert.Equal("4242", _animeSerie.ProviderIds["AniDB"]);
        GeenSchrijfactie();
    }
}
