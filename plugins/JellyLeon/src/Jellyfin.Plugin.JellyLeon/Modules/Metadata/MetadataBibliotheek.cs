using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.JellyLeon.Modules.Metadata;

/// <summary>
/// Wat de server over één item weet, als waarneming voor metadata.db. <see cref="Absoluut"/> is alleen gevuld als de
/// serie op absolute volgorde staat (Jellyfin zet dan het absolute nummer in IndexNumber).
/// </summary>
internal sealed record Waarneming(Guid Item, string Soort, Guid? Serie, int? Seizoen, int? Aflevering, int? Absoluut, string Volgorde,
    IReadOnlyDictionary<string, string> ExterneIds);

/// <summary>Een film of serie in een bibliotheeksectie, met de externe ID's van de server.</summary>
internal sealed record SectieItem(Guid Item, string Soort, string Naam, IReadOnlyDictionary<string, string> ExterneIds);

/// <summary>
/// De enige plek waar module Metadata de server leest (B03-006): alleen lezen via de publieke server-ABI. Schrijft
/// niets in de bibliotheek, de metadata of de kijkgegevens; de analyzer JL0001 kent hier alleen lezende leden.
/// </summary>
internal sealed class MetadataBibliotheek(ILibraryManager bibliotheek, IUserManager gebruikers, Func<AnimeOptions> leesAnime)
{
    public const int PaginaGrootte = 200;

    /// <summary>De bibliotheeksecties van de anime-overlay (B03-002): anime apart van films en series.</summary>
    public static readonly string[] Secties = ["anime", "movies", "series"];

    public void Volg(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded += signaal;
        bibliotheek.ItemUpdated += signaal;
    }

    public void LaatLos(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded -= signaal;
        bibliotheek.ItemUpdated -= signaal;
    }

    public static Guid? ItemVan(ItemChangeEventArgs e) => e.Item?.Id;

    /// <summary>Leest één item; null als het niet (meer) bestaat of geen film, serie of aflevering is.</summary>
    public Waarneming? Lees(Guid id) => Waarneem(bibliotheek.GetItemById(id));

    /// <summary>Eén pagina van alle films, series en afleveringen (voor de volledige achtergrondscan).</summary>
    public IReadOnlyList<Waarneming> Pagina(int begin) => bibliotheek.GetItemList(new InternalItemsQuery
    {
        IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series, BaseItemKind.Episode],
        Recursive = true,
        StartIndex = begin,
        Limit = PaginaGrootte,
    }).Select(Waarneem).OfType<Waarneming>().ToList();

    /// <summary>
    /// De sectie van een film of serie volgens de ene anime-definitie (F2, alinea 9); een aflevering volgt haar serie.
    /// Alleen een indeling bij het lezen: het item, zijn soort en zijn kijkgegevens blijven ongewijzigd.
    /// </summary>
    public string? Sectie(Guid id)
    {
        var item = bibliotheek.GetItemById(id);
        if (item is Episode ep)
        {
            item = ep.SeriesId == Guid.Empty ? null : bibliotheek.GetItemById(ep.SeriesId);
        }

        var anime = leesAnime();
        return item is Movie or Series ? Sectie(item, AnimeBibliotheekItems(anime).Contains(item.Id), anime) : null;
    }

    /// <summary>
    /// Alle films en series in <paramref name="sectie"/> die de gebruiker mag zien, op sorteernaam. De toegang (bibliotheken,
    /// leeftijdsgrens, geblokkeerde tags) komt van de server zelf via een gebruikersquery. Null = gebruiker onbekend.
    /// </summary>
    // shortcut: filtert de hele zichtbare lijst in het geheugen; bij tienduizenden titels een sectie-index in metadata.db.
    public IReadOnlyList<SectieItem>? InSectie(Guid gebruiker, string sectie)
    {
        if (gebruiker == Guid.Empty || gebruikers.GetUserById(gebruiker) is not { } account)
        {
            return null;
        }

        var anime = leesAnime();
        var animeBibliotheek = AnimeBibliotheekItems(anime);
        return bibliotheek.GetItemList(new InternalItemsQuery(account)
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            Recursive = true,
            OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
        }).Where(i => Sectie(i, animeBibliotheek.Contains(i.Id), anime) == sectie)
            .Select(i => new SectieItem(i.Id, i is Series ? "series" : "movie", i.Name, i.ProviderIds)).ToList();
    }

    private static string Sectie(BaseItem item, bool inAnimeBibliotheek, AnimeOptions anime) =>
        AnimeRegel.Is(inAnimeBibliotheek, item.Genres, anime.GenreNames, item.ProductionLocations) ? "anime"
        : item is Series ? "series" : "movies";

    // Films en series in de als anime gemarkeerde bibliotheken (regel 1 van F2, alinea 9), zoals de aanbevelingen het lezen.
    private HashSet<Guid> AnimeBibliotheekItems(AnimeOptions anime) =>
        (anime.LibraryIds ?? []).SelectMany(map => bibliotheek.GetItemList(new InternalItemsQuery
        {
            ParentId = map,
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            Recursive = true,
        })).Select(i => i.Id).ToHashSet();

    private Waarneming? Waarneem(BaseItem? item)
    {
        var ids = item?.ProviderIds is { } p ? new SortedDictionary<string, string>(p.Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Value.Trim(), StringComparer.Ordinal), StringComparer.Ordinal) : new SortedDictionary<string, string>(StringComparer.Ordinal);
        switch (item)
        {
            case Episode ep:
                var serie = ep.SeriesId == Guid.Empty ? (Guid?)null : ep.SeriesId;
                var volgorde = serie is { } s && bibliotheek.GetItemById(s) is Series sr && !string.IsNullOrEmpty(sr.DisplayOrder) ? sr.DisplayOrder : "aired";
                return string.Equals(volgorde, "absolute", StringComparison.OrdinalIgnoreCase)
                    ? new Waarneming(ep.Id, "episode", serie, null, null, ep.IndexNumber, "absolute", ids)
                    : new Waarneming(ep.Id, "episode", serie, ep.ParentIndexNumber, ep.IndexNumber, null, volgorde, ids);
            case Series sr2:
                return new Waarneming(sr2.Id, "series", null, null, null, null, string.Empty, ids);
            case Movie film:
                return new Waarneming(film.Id, "movie", null, null, null, null, string.Empty, ids);
            default:
                return null;
        }
    }
}
