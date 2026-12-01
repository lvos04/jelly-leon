using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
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

/// <summary>
/// De enige plek waar module Metadata de server leest (B03-006): alleen lezen via de publieke server-ABI. Schrijft
/// niets in de bibliotheek, de metadata of de kijkgegevens; de analyzer JL0001 kent hier alleen lezende leden.
/// </summary>
internal sealed class MetadataBibliotheek(ILibraryManager bibliotheek)
{
    public const int PaginaGrootte = 200;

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
