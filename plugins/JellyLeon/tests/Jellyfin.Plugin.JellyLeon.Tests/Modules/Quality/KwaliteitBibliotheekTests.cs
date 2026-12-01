using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-11 (BG-24): de echte bibliotheeklezer van Quality op een nagebouwde server. Alleen films, series, muziekvideo's en collecties
/// worden gecontroleerd; een item in een bibliotheek met home video's, foto's of gemengde inhoud krijgt geen taak.
/// </summary>
public sealed class KwaliteitBibliotheekTests : IDisposable
{
    private readonly Harnas _h = new();
    private readonly string _map;
    private readonly List<VirtualFolderInfo> _mappen = [];
    private readonly List<BaseItem> _videos = [];

    public KwaliteitBibliotheekTests()
    {
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media")).FullName;
        _h.Media.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityModule>().Mount = _ => Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst.AlleenLezen;
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        _h.Dienst<QualityDienst>().StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose() => _h.Dispose();

    private Movie Bibliotheek(CollectionType? type, string naam)
    {
        var map = Directory.CreateDirectory(Path.Combine(_map, naam)).FullName;
        var bib = new CollectionFolder { Id = Guid.NewGuid(), CollectionType = type };
        var video = new Movie { Id = Guid.NewGuid(), Path = Path.Combine(map, "a.mkv") };
        File.WriteAllBytes(video.Path, [1, 2, 3]);
        _mappen.Add(new VirtualFolderInfo { ItemId = bib.Id.ToString("N"), Locations = [map], CollectionType = Omgezet(type) });
        _h.Bibliotheek.Setup(b => b.GetVirtualFolders()).Returns(_mappen);
        _videos.Add(video);
        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<MediaBrowser.Controller.Entities.InternalItemsQuery>())).Returns(_videos);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(video.Id)).Returns(video);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(video)).Returns([bib]);
        _h.Bronnen.Setup(m => m.GetMediaStreams(video.Id)).Returns([new MediaStream { Type = MediaStreamType.Video, Codec = "h264", Language = "eng" }, new MediaStream { Type = MediaStreamType.Audio, Codec = "ac3", Language = "eng" }]);
        return video;
    }

    private static CollectionTypeOptions? Omgezet(CollectionType? t) => t switch
    {
        CollectionType.movies => CollectionTypeOptions.movies,
        CollectionType.homevideos => CollectionTypeOptions.homevideos,
        CollectionType.music => CollectionTypeOptions.music,
        null => null,
        _ => CollectionTypeOptions.movies,
    };

    [Fact]
    public void FilmEnSerieBibliotheek_WordtGelezen_MetSporenZonderTitelOfPad()
    {
        var film = Bibliotheek(CollectionType.movies, "films");
        var bron = _h.Dienst<IKwaliteitBron>();

        var item = bron.Item(film.Id);

        Assert.NotNull(item);
        Assert.Equal(["video", "audio"], item.Sporen.Select(s => s.Soort));
        Assert.Contains(bron.Items(), i => i.Id == film.Id);
    }

    [Theory]
    [InlineData(CollectionType.homevideos)]
    [InlineData(CollectionType.music)]
    [InlineData(null)]
    public async Task ItemInHomeVideoGemengdOfOnbekendeBibliotheek_KrijgtGeenTaak(CollectionType? type)
    {
        var video = Bibliotheek(type, "uit");
        var bron = _h.Dienst<IKwaliteitBron>();
        var dienst = _h.Dienst<QualityDienst>();

        _h.Bibliotheek.Raise(b => b.ItemAdded += null, this, new ItemChangeEventArgs { Item = video });
        dienst.Verwerk();
        await _h.Roep("quality.scan", "{\"level\":\"1.5\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = video.Id.ToString("N") });
        dienst.NaScan(CancellationToken.None);

        Assert.Null(bron.Item(video.Id));
        Assert.DoesNotContain(bron.Items(), i => i.Id == video.Id);
        Assert.Empty(bron.ToegestaneMappen());
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
        Assert.Equal(404, (await _h.Roep("quality.scan", "{\"level\":\"1.5\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = video.Id.ToString("N") })).Status);
    }

    [Fact]
    public void ItemAdded_VanEenFilmbibliotheek_PlantEenSteekproef()
    {
        var film = Bibliotheek(CollectionType.movies, "films");
        var dienst = _h.Dienst<QualityDienst>();

        _h.Bibliotheek.Raise(b => b.ItemAdded += null, this, new ItemChangeEventArgs { Item = film });
        dienst.Verwerk();

        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(QualityModule.SampleJob, film.Path));
    }

    [Theory]
    [InlineData(CollectionType.homevideos, false)]
    [InlineData(CollectionType.movies, true)]
    public void Batchtaken_BevattenAlleenToegestaneBibliotheken(CollectionType type, bool verwacht)
    {
        var video = Bibliotheek(type, "b");

        var module = new QualityModule(_h.Dienst<JlPaths>(), _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Secrets.SecretStore>(), _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>(), _h.Media)
        {
            Mount = _ => Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst.AlleenLezen,
            Bibliotheek = _h.Dienst<IKwaliteitBron>(),
        };

        var taken = module.BatchTaken([_map]);

        Assert.Equal(verwacht, taken.Any(t => t.Bron == video.Path));
    }

    [Fact]
    public void Batchtaken_GemengdeBovenmap_LevertAlleenBestandenOnderEenToegestaneBibliotheek()
    {
        // BG-24: /media is zelf een bibliotheek met home video's; alleen /media/films is een filmbibliotheek.
        var film = Bibliotheek(CollectionType.movies, "films");
        var home = Bibliotheek(CollectionType.homevideos, "home");
        var module = _h.Dienst<QualityModule>();

        var taken = module.BatchTaken([_map, Path.GetDirectoryName(film.Path)!]).ToList();

        Assert.Contains(taken, t => t.Bron == film.Path);
        Assert.DoesNotContain(taken, t => t.Bron == home.Path);
        Assert.Equal(taken.Count, taken.Select(t => (t.JobType, t.Bron)).Distinct().Count());
    }
}
