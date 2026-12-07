using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>Leest IDs, mediaduur en hoofdstukken via de publieke server-ABI. Opent geen mediabestand.</summary>
internal sealed class SegmentBibliotheek(ILibraryManager bibliotheek, IUserManager gebruikers, IChapterRepository hoofdstukken)
{
    public void Volg(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded += signaal;
        bibliotheek.ItemRemoved += signaal;
        bibliotheek.ItemUpdated += signaal;
    }

    public void LaatLos(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded -= signaal;
        bibliotheek.ItemRemoved -= signaal;
        bibliotheek.ItemUpdated -= signaal;
    }

    internal static Guid? SerieVan(BaseItem item) => item is Episode ep && ep.SeriesId != Guid.Empty ? ep.SeriesId : null;

    internal static long DuurVanItem(BaseItem item) => item.RunTimeTicks ?? 0;

    public Video? Video(Guid id) => bibliotheek.GetItemById<Video>(id);

    public Video Zichtbaar(Guid id, Guid gebruiker)
    {
        var account = gebruiker == Guid.Empty ? null : gebruikers.GetUserById(gebruiker);
        if (account is null)
        {
            throw Fouten.NietGevonden();
        }

        return bibliotheek.GetItemById<Video>(id, account) ?? throw Fouten.NietGevonden();
    }

    /// <summary>Of de gebruiker het item mag zien (zonder uitzondering).</summary>
    public bool Mag(Guid id, Guid gebruiker) => gebruiker != Guid.Empty && gebruikers.GetUserById(gebruiker) is { } account
        && bibliotheek.GetItemById<Video>(id, account) is not null;

    public IReadOnlyList<Guid> Bibliotheken(BaseItem item) => bibliotheek.GetCollectionFolders(item).Select(f => f.Id).ToList();

    /// <summary>Het mediapad voor de bestandspas (alleen lezen; de pas schrijft niets in de mediamap).</summary>
    public static string? Pad(Video video) => string.IsNullOrEmpty(video.Path) ? null : video.Path;

    public bool Past(Video video, SegmentItem item) => Bibliotheken(video).Contains(item.Bibliotheek) &&
        SerieVan(video) == item.Serie && video.RunTimeTicks == item.Duur && video.DateModified.Ticks == item.Mtime;

    public static bool TeLezen(Video video, Guid bib, SegmentsModule module)
    {
        if (module.Modus(bib, SerieVan(video)) == "disabled")
        {
            return false;
        }

        var oud = module.Vind(video.Id);
        return oud is null || oud.Wees || oud.Mtime != video.DateModified.Ticks || (!oud.Heruitlijnen && oud.Duur != DuurVanItem(video)) || (oud.Heruitlijnen && !oud.Bevestigd &&
            !oud.Kandidaten.Any(k => k.Bron is "manual" or "confirmed"));
    }

    /// <summary>Route 10: lost het bereik op tot bibliotheek, serie, seizoen of item; onbekend of zonder bibliotheek = 404.</summary>
    public SegmentsModule.Analysebereik Bereik(string soort, Guid id)
    {
        var item = bibliotheek.GetItemById(id) ?? throw Fouten.NietGevonden();
        if (soort == "library")
        {
            return bibliotheek.GetVirtualFolders().Any(f => Guid.TryParse(f.ItemId, out var b) && b == id)
                ? new(soort, id, id, null, null, null) : throw Fouten.NietGevonden();
        }

        var bibs = Bibliotheken(item);
        var bib = bibs.Count > 0 ? bibs[0] : Guid.Empty;
        return (soort, item, bib) switch
        {
            (_, _, var b) when b == Guid.Empty => throw Fouten.NietGevonden(),
            ("series", Series, _) => new(soort, id, bib, id, null, null),
            ("season", Season s, _) when s.SeriesId != Guid.Empty => new(soort, id, bib, s.SeriesId, s.IndexNumber, null),
            ("item", Video v, _) => new(soort, id, bib, SerieVan(v), null, id),
            _ => throw Fouten.NietGevonden(),
        };
    }

    public string[] Mappen(Guid bib) => bibliotheek.GetVirtualFolders().Where(f => Guid.TryParse(f.ItemId, out var id) && id == bib)
        .SelectMany(f => f.Locations).Distinct(StringComparer.Ordinal).ToArray();

    public static MountCheck.Uitkomst Mount(IReadOnlyList<string> paden)
    {
        var uitkomsten = paden.Select(MountCheck.BeoordeelBibliotheek).ToArray();
        return uitkomsten.Contains(MountCheck.Uitkomst.Schrijfbaar) ? MountCheck.Uitkomst.Schrijfbaar :
            uitkomsten.Length > 0 && uitkomsten.All(u => u == MountCheck.Uitkomst.AlleenLezen) ? MountCheck.Uitkomst.AlleenLezen : MountCheck.Uitkomst.Onbekend;
    }

    public IEnumerable<Video> Videos(Guid bib)
    {
        for (var begin = 0; ; begin += 128)
        {
            var pagina = bibliotheek.GetItemList(new InternalItemsQuery
            {
                ParentId = bib, Recursive = true, MediaTypes = [MediaType.Video], StartIndex = begin, Limit = 128,
            });
            foreach (var item in pagina.OfType<Video>())
            {
                yield return item;
            }

            if (pagina.Count < 128)
            {
                yield break;
            }
        }
    }

    public SegmentItem? Lees(Video video, Guid bib)
    {
        var duur = video.RunTimeTicks ?? 0;
        if (duur <= 0)
        {
            return null;
        }

        var vakken = SegmentGegevens.UitHoofdstukken(hoofdstukken.GetChapters(video.Id).Select(h => (h.StartPositionTicks, h.Name)), duur);
        var externeIds = video.ProviderIds.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value).ToArray();
        var herkomst = externeIds.Length == 0 ? null : SegmentGegevens.Hash(SegmentsModule.Schrijf(externeIds));
        return new SegmentItem(video.Id, bib, SerieVan(video), video.ParentIndexNumber, video.IndexNumber, duur,
            video.DateModified.Ticks, herkomst, vakken);
    }
}
