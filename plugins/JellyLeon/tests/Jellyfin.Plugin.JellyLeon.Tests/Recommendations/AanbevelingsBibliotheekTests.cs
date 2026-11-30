using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Data.Events;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.TV;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

public sealed class AanbevelingsBibliotheekTests
{
    [Fact]
    public async Task AlleenDeGekozenProviderLeestNaDeModulekeuze()
    {
        var film = new Movie { Id = Guid.NewGuid() };
        var serie = new Series { Id = Guid.NewGuid() };
        var type = new TypeOptions { Type = "Movie" };
        var opties = new LibraryOptions { TypeOptions = [type] };
        var bibliotheek = new Mock<ILibraryManager>(MockBehavior.Strict);
        bibliotheek.Setup(b => b.GetLibraryOptions(It.IsAny<BaseItem>())).Returns(opties);
        var adapter = new AanbevelingsBibliotheek(bibliotheek.Object, Mock.Of<IUserDataManager>(), Mock.Of<ITVSeriesManager>(),
            TimeProvider.System, () => new AnimeOptions());
        var lezingen = 0;
        var provider = new SimilarProvider(() => true, adapter.SimilarIngesteld, (_, _, _) => { lezingen++; return [film]; });
        var vraag = new SimilarItemsQuery { User = new User("test", "lokaal", "lokaal"), Limit = 1 };
        Assert.Empty(await provider.GetSimilarItemsAsync(film, vraag, CancellationToken.None));
        type.SimilarItemProviders = ["JELLY LEON"];
        Assert.Single(await provider.GetSimilarItemsAsync(film, vraag, CancellationToken.None));
        type.SimilarItemProviderOrder = ["Local Genre/Tag"];
        Assert.Empty(await provider.GetSimilarItemsAsync(film, vraag, CancellationToken.None));
        type.SimilarItemProviderOrder = ["Jelly Leon", "Local Genre/Tag"];
        Assert.Single(await provider.GetSimilarItemsAsync(film, vraag, CancellationToken.None));
        Assert.Empty(await provider.GetSimilarItemsAsync(serie, vraag, CancellationToken.None));
        Assert.Equal(2, lezingen);
    }

    [Fact]
    public void Bibliotheek_LeestAlleenHuidigeToestandVanDeVragerEnBewaartDeKijkgegevens()
    {
        var gebruiker = new User("test", "lokaal", "lokaal") { Id = Guid.NewGuid() };
        var map = new CollectionFolder { Id = Guid.NewGuid() };
        var geweigerd = Guid.NewGuid();
        Movie Film() => new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000 };
        var bron = Film();
        var keuze = Film();
        var uitgesloten = Film();
        var onzichtbaar = Film();
        BaseItem[] toegestaan = [bron, keuze, uitgesloten];
        var eigenData = new UserItemData { Key = "bron", Played = true, IsFavorite = true, Rating = 8, PlaybackPositionTicks = 174,
            AudioStreamIndex = 2, SubtitleStreamIndex = 1, LastPlayedDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var bibliotheek = new Mock<ILibraryManager>(MockBehavior.Strict);
        var gegevens = new Mock<IUserDataManager>(MockBehavior.Strict);
        var tv = new Mock<ITVSeriesManager>(MockBehavior.Strict);
        bibliotheek.Setup(b => b.GetVirtualFolders(false)).Returns([
            new() { ItemId = map.Id.ToString(), CollectionType = CollectionTypeOptions.movies },
            new() { ItemId = geweigerd.ToString(), CollectionType = CollectionTypeOptions.movies },
            new() { ItemId = Guid.NewGuid().ToString(), CollectionType = CollectionTypeOptions.homevideos },
        ]);
        bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(map.Id, gebruiker)).Returns(map);
        bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(geweigerd, gebruiker)).Returns((CollectionFolder?)null);
        bibliotheek.Setup(b => b.GetItemList(It.Is<InternalItemsQuery>(q => q.User == gebruiker && q.ParentId == map.Id
            && q.Recursive && q.IncludeItemTypes.Contains(BaseItemKind.Movie) && q.IncludeItemTypes.Contains(BaseItemKind.Series)), false))
            .Returns(toegestaan);
        bibliotheek.Setup(b => b.GetPeopleByItems(It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(toegestaan.Select(i => i.Id)))))
            .Returns(new Dictionary<Guid, IReadOnlyList<PersonInfo>>());

        gegevens.Setup(g => g.GetUserDataBatch(It.Is<IReadOnlyList<BaseItem>>(rij => rij.SequenceEqual(toegestaan)), gebruiker))
            .Returns(new Dictionary<Guid, UserItemData> { [bron.Id] = eigenData });
        var adapter = new AanbevelingsBibliotheek(bibliotheek.Object, gegevens.Object, tv.Object, TimeProvider.System,
            () => new AnimeOptions());
        var vraag = new SimilarItemsQuery { User = gebruiker, Limit = 8, ExcludeItemIds = [uitgesloten.Id] };
        Assert.Equal([keuze.Id], adapter.Similar(bron, vraag, CancellationToken.None).Select(t => t.Id));
        Assert.Empty(adapter.Similar(onzichtbaar, vraag, CancellationToken.None));
        var home = adapter.VoorGebruiker(gebruiker, CancellationToken.None);
        Assert.Equal(new[] { keuze.Id, uitgesloten.Id }.Order(), home.Select(r => Guid.Parse(r.Item)).Order());
        Assert.True(eigenData.Played && eigenData.IsFavorite);
        Assert.Equal((8.0, 174L, 2, 1), (eigenData.Rating, eigenData.PlaybackPositionTicks, eigenData.AudioStreamIndex, eigenData.SubtitleStreamIndex));
        gegevens.VerifyAll();
        gegevens.VerifyAdd(g => g.UserDataSaved += It.IsAny<EventHandler<UserDataSaveEventArgs>>(), Times.Once());
        gegevens.VerifyNoOtherCalls();
    }

    // B03-039: de momentopname blijft bewaard tot een wijziging; kijkdata leest alleen het profiel opnieuw en een zicht lekt nooit naar een ander.
    [Fact]
    public void Momentopname_BlijftTotEenWijzigingEnLektNietTussenGebruikers()
    {
        var map = new CollectionFolder { Id = Guid.NewGuid() };
        var ik = new User("ik", "lokaal", "lokaal") { Id = Guid.NewGuid() };
        var ook = new User("ook", "lokaal", "lokaal") { Id = Guid.NewGuid() };
        var kind = new User("kind", "lokaal", "lokaal") { Id = Guid.NewGuid() };
        var kindMag = false;
        var anime = new AnimeOptions();
        var open = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000 };
        var grens = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000, Voor = u => u.Id != kind.Id || kindMag };
        var films = new List<BaseItem> { open, grens };
        var bibliotheek = new Mock<ILibraryManager>();
        var gegevens = new Mock<IUserDataManager>();
        var gebruikers = new Mock<IUserManager>();
        bibliotheek.Setup(b => b.GetVirtualFolders(false)).Returns([new() { ItemId = map.Id.ToString(), CollectionType = CollectionTypeOptions.movies }]);
        bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(map.Id, It.IsAny<User>())).Returns(map);
        bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>(), false)).Returns(() => films.ToArray());
        bibliotheek.Setup(b => b.GetPeopleByItems(It.IsAny<IReadOnlyList<Guid>>())).Returns(new Dictionary<Guid, IReadOnlyList<PersonInfo>>());
        gegevens.Setup(g => g.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<User>())).Returns(new Dictionary<Guid, UserItemData>());
        var adapter = new AanbevelingsBibliotheek(bibliotheek.Object, gegevens.Object, Mock.Of<ITVSeriesManager>(), TimeProvider.System,
            () => anime, gebruikers: gebruikers.Object);
        HashSet<string> Ziet(User u) => adapter.Opname(u, CancellationToken.None).Items.Keys.ToHashSet();
        void Lezingen(int zicht, int kijk)
        {
            bibliotheek.Verify(b => b.GetItemList(It.IsAny<InternalItemsQuery>(), false), Times.Exactly(zicht));
            gegevens.Verify(g => g.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<User>()), Times.Exactly(kijk));
        }

        var beide = new HashSet<string> { open.Id.ToString("N"), grens.Id.ToString("N") };
        Assert.Equal(beide, Ziet(ik));
        Assert.Equal(beide, Ziet(ik));
        Lezingen(1, 1);
        Assert.Equal(beide, Ziet(ook));
        Assert.Equal([open.Id.ToString("N")], Ziet(kind));
        Assert.Same(adapter.Opname(ik, CancellationToken.None).Items, adapter.Opname(ook, CancellationToken.None).Items);
        Assert.NotSame(adapter.Opname(ik, CancellationToken.None).Items, adapter.Opname(kind, CancellationToken.None).Items);
        Lezingen(3, 3);

        gegevens.Raise(g => g.UserDataSaved += null, new UserDataSaveEventArgs { UserId = ik.Id });
        Ziet(ik);
        Ziet(ook);
        Lezingen(3, 4);

        kindMag = true;
        Assert.Equal([open.Id.ToString("N")], Ziet(kind));
        gebruikers.Raise(g => g.OnUserUpdated += null, new GenericEventArgs<User>(kind));
        Assert.Equal(beide, Ziet(kind));
        Lezingen(4, 5);

        var nieuw = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000 };
        films.Add(nieuw);
        bibliotheek.Raise(b => b.ItemAdded += null, bibliotheek.Object, new ItemChangeEventArgs { Item = nieuw });
        Assert.Contains(nieuw.Id.ToString("N"), Ziet(ik));
        films.Remove(nieuw);
        bibliotheek.Raise(b => b.ItemUpdated += null, bibliotheek.Object, new ItemChangeEventArgs { Item = nieuw });
        Assert.DoesNotContain(nieuw.Id.ToString("N"), Ziet(ik));
        Lezingen(6, 7);

        adapter.Vergeet();
        Ziet(ik);
        Lezingen(7, 8);
        anime = new AnimeOptions();
        Ziet(ik);
        anime = new AnimeOptions { GenreNames = ["Manga"] };
        Ziet(ik);
        Lezingen(8, 9);
    }

    // B03-034: het tweede slot. Een item dat de query wel geeft maar dat de vrager niet los mag zien, telt nergens mee.
    [Fact]
    public void TweedeSlot_VerborgenItemUitDeQueryGedraagtZichAlsOnbestaand()
    {
        var gebruiker = new User("test", "lokaal", "lokaal") { Id = Guid.NewGuid() };
        var map = new CollectionFolder { Id = Guid.NewGuid() };
        var zichtbaar = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000 };
        var nogEen = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000 };
        var verborgen = new ProefFilm { Id = Guid.NewGuid(), Genres = ["Drama"], RunTimeTicks = 1000, Zichtbaar = false };
        var bibliotheek = new Mock<ILibraryManager>(MockBehavior.Strict);
        var gegevens = new Mock<IUserDataManager>(MockBehavior.Strict);
        bibliotheek.Setup(b => b.GetVirtualFolders(false)).Returns([new() { ItemId = map.Id.ToString(), CollectionType = CollectionTypeOptions.movies }]);
        bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(map.Id, gebruiker)).Returns(map);
        bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>(), false)).Returns([zichtbaar, verborgen, nogEen]);
        bibliotheek.Setup(b => b.GetPeopleByItems(It.Is<IReadOnlyList<Guid>>(ids => !ids.Contains(verborgen.Id))))
            .Returns(new Dictionary<Guid, IReadOnlyList<PersonInfo>>());
        gegevens.Setup(g => g.GetUserDataBatch(It.Is<IReadOnlyList<BaseItem>>(rij => !rij.Contains(verborgen)), gebruiker))
            .Returns(new Dictionary<Guid, UserItemData>());
        var adapter = new AanbevelingsBibliotheek(bibliotheek.Object, gegevens.Object, Mock.Of<ITVSeriesManager>(MockBehavior.Strict),
            TimeProvider.System, () => new AnimeOptions());

        var opname = adapter.Opname(gebruiker, CancellationToken.None);

        Assert.False(opname.IsZichtbaar(verborgen.Id));
        Assert.True(opname.IsZichtbaar(zichtbaar.Id));
        Assert.DoesNotContain(verborgen.Id.ToString("N"), opname.Rangschik(100).Select(r => r.Item));
        Assert.Null(opname.Waarom(verborgen.Id));
        var vraag = new SimilarItemsQuery { User = gebruiker, Limit = 8 };
        Assert.Empty(adapter.Similar(verborgen, vraag, CancellationToken.None));
        Assert.DoesNotContain(verborgen, adapter.Similar(zichtbaar, vraag, CancellationToken.None));
        Assert.DoesNotContain(verborgen.Id.ToString("N"), opname.Onboarding(100).Titels.Select(t => t.Id));
    }
}

/// <summary>Een film met een vaste uitkomst voor het tweede slot (de echte controle leest statische serverdiensten).</summary>
internal sealed class ProefFilm : Movie
{
    public bool Zichtbaar { get; init; } = true;

    /// <summary>Per gebruiker, bijvoorbeeld de leeftijdsgrens van een kinderprofiel.</summary>
    public Func<User, bool>? Voor { get; init; }

    public override bool IsVisibleStandalone(User user) => Zichtbaar && (Voor?.Invoke(user) ?? true);
}

/// <summary>Een serie met een vaste uitkomst voor het tweede slot.</summary>
internal sealed class ProefSerie : Series
{
    public bool Zichtbaar { get; init; } = true;

    public override bool IsVisibleStandalone(User user) => Zichtbaar;
}
