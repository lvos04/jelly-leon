using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.JellyLeon.Core.Media;

/// <summary>Een spoor zoals Jellyfin het kent (alleen soort, codec en taal; geen titel, geen pad).</summary>
internal sealed record KwaliteitSpoor(string Soort, string? Codec, string? Taal);

/// <summary>
/// Een ondertitelspoor van een video (ingebed of extern) voor F4 niveau 3. <c>Soort</c>: <c>text</c>, <c>image</c> (beeldondertitel) of <c>webvtt</c> (buiten v1, E-002).
/// <c>Pad</c> is alleen gevuld bij een extern spoor en verlaat de module nooit (alleen naar de werker).
/// </summary>
internal sealed record KwaliteitOndertitel(string Sleutel, string? Taal, bool Forced, bool Standaard, string Soort, string? Pad);

/// <summary>Een videobestand in een bibliotheek die gescand mag worden; <c>Pad</c> verlaat de module nooit (alleen naar de werker).</summary>
internal sealed record KwaliteitItem(Guid Id, Guid Bibliotheek, string Pad, IReadOnlyList<KwaliteitSpoor> Sporen, IReadOnlyList<KwaliteitOndertitel>? Ondertitels = null, Guid? Serie = null);

/// <summary>Wat er met een item gebeurde, voor de triggers van module Quality.</summary>
internal enum KwaliteitGebeurtenis
{
    /// <summary>ItemAdded.</summary>
    Toegevoegd,

    /// <summary>ItemUpdated.</summary>
    Gewijzigd,

    /// <summary>ItemRemoved.</summary>
    Verwijderd,
}

/// <summary>
/// De enige plek waar module Quality de server leest (B03-051). Alleen lezen; geeft nooit een item van een bibliotheek
/// die niet gescand mag worden (BG-24: home video's, foto's en gemengde inhoud).
/// </summary>
internal interface IKwaliteitBron
{
    /// <summary>Leest één videoitem; null als het niet bestaat, geen bestand heeft of in een uitgesloten bibliotheek staat.</summary>
    KwaliteitItem? Item(Guid id);

    /// <summary>Zoekt het item van een mediapad (alleen een toegestane bibliotheek).</summary>
    KwaliteitItem? ItemVanPad(string pad);

    /// <summary>De mediamappen van de bibliotheken die gescand mogen worden.</summary>
    IReadOnlyList<string> ToegestaneMappen();

    /// <summary>Of een bibliotheek (ID als N-tekst) gescand mag worden.</summary>
    bool Toegestaan(Guid bibliotheek);

    /// <summary>De videoitems van de toegestane bibliotheken, per pagina gelezen.</summary>
    IEnumerable<KwaliteitItem> Items();

    /// <summary>Volgt ItemAdded, ItemUpdated en ItemRemoved; het ID van het item en wat er gebeurde.</summary>
    void Volg(Action<Guid, KwaliteitGebeurtenis> signaal);

    /// <summary>Stopt het volgen.</summary>
    void LaatLos(Action<Guid, KwaliteitGebeurtenis> signaal);
}

/// <summary>Leest de bibliotheek via de officiële server-API (ILibraryManager, IMediaSourceManager); schrijft niets.</summary>
internal sealed class KwaliteitBron(ILibraryManager bibliotheek, IMediaSourceManager bronnen) : IKwaliteitBron
{
    private const int Pagina = 128;

    private readonly Dictionary<Action<Guid, KwaliteitGebeurtenis>, (EventHandler<ItemChangeEventArgs> Toe, EventHandler<ItemChangeEventArgs> Weg, EventHandler<ItemChangeEventArgs> Wijzig)> _abonnementen = [];

    /// <summary>
    /// BG-24: alleen films, series, muziekvideo's en collecties. Home video's (met foto's), gemengde inhoud, boeken en een bibliotheek
    /// zonder type worden niet gescand.
    /// </summary>
    public static bool TypeToegestaan(CollectionTypeOptions? type) =>
        type is CollectionTypeOptions.movies or CollectionTypeOptions.tvshows or CollectionTypeOptions.musicvideos or CollectionTypeOptions.boxsets;

    public KwaliteitItem? Item(Guid id)
    {
        try
        {
            return bibliotheek.GetItemById<Video>(id) is { } video ? Maak(video) : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public KwaliteitItem? ItemVanPad(string pad)
    {
        try
        {
            return bibliotheek.FindByPath(pad, false) is Video video ? Maak(video) : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> ToegestaneMappen() => Bibliotheken().SelectMany(f => f.Locations ?? []).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.Ordinal).ToList();

    public bool Toegestaan(Guid id) => Bibliotheken().Any(f => Guid.TryParse(f.ItemId, out var b) && b == id);

    public IEnumerable<KwaliteitItem> Items()
    {
        foreach (var map in Bibliotheken().Where(f => Guid.TryParse(f.ItemId, out _)))
        {
            var bib = Guid.Parse(map.ItemId);
            for (var begin = 0; ; begin += Pagina)
            {
                var pagina = bibliotheek.GetItemList(new InternalItemsQuery { ParentId = bib, Recursive = true, MediaTypes = [MediaType.Video], StartIndex = begin, Limit = Pagina });
                foreach (var video in pagina.OfType<Video>())
                {
                    if (Maak(video) is { } item)
                    {
                        yield return item;
                    }
                }

                if (pagina.Count < Pagina)
                {
                    break;
                }
            }
        }
    }

    public void Volg(Action<Guid, KwaliteitGebeurtenis> signaal)
    {
        EventHandler<ItemChangeEventArgs> Naar(KwaliteitGebeurtenis wat) => (_, e) =>
        {
            if (e.Item is Video video)
            {
                signaal(video.Id, wat);
            }
        };

        var abonnement = (Naar(KwaliteitGebeurtenis.Toegevoegd), Naar(KwaliteitGebeurtenis.Verwijderd), Naar(KwaliteitGebeurtenis.Gewijzigd));
        lock (_abonnementen)
        {
            _abonnementen[signaal] = abonnement;
        }

        bibliotheek.ItemAdded += abonnement.Item1;
        bibliotheek.ItemRemoved += abonnement.Item2;
        bibliotheek.ItemUpdated += abonnement.Item3;
    }

    public void LaatLos(Action<Guid, KwaliteitGebeurtenis> signaal)
    {
        lock (_abonnementen)
        {
            if (!_abonnementen.Remove(signaal, out var a))
            {
                return;
            }

            bibliotheek.ItemAdded -= a.Toe;
            bibliotheek.ItemRemoved -= a.Weg;
            bibliotheek.ItemUpdated -= a.Wijzig;
        }
    }

    private List<VirtualFolderInfo> Bibliotheken()
    {
        try
        {
            return bibliotheek.GetVirtualFolders().Where(f => TypeToegestaan(f.CollectionType)).ToList();
        }
        catch (InvalidOperationException)
        {
            // De bibliotheek is nog niet klaar met opstarten: dan is er niets om te scannen.
            return [];
        }
    }

    private KwaliteitItem? Maak(Video video)
    {
        if (string.IsNullOrEmpty(video.Path) || video.IsVirtualItem)
        {
            return null;
        }

        var bib = bibliotheek.GetCollectionFolders(video).FirstOrDefault();
        if (bib is not CollectionFolder map || !TypeToegestaan(map.CollectionType is { } t ? Naar(t) : null))
        {
            return null;
        }

        var stromen = bronnen.GetMediaStreams(video.Id);
        var sporen = stromen
            .Where(s => !s.IsExternal)
            .Select(s => new KwaliteitSpoor(s.Type.ToString().ToLowerInvariant(), s.Codec, s.Language))
            .ToList();

        return new KwaliteitItem(video.Id, bib.Id, video.Path, sporen, Jellyfin.Plugin.JellyLeon.Modules.Subtitles.OndertitelInventaris.KwaliteitOndertitels(stromen),
            video is MediaBrowser.Controller.Entities.TV.Episode { SeriesId: var serie } && serie != Guid.Empty ? serie : null);
    }

    private static CollectionTypeOptions? Naar(CollectionType type) => type switch
    {
        CollectionType.movies => CollectionTypeOptions.movies,
        CollectionType.tvshows => CollectionTypeOptions.tvshows,
        CollectionType.musicvideos => CollectionTypeOptions.musicvideos,
        CollectionType.boxsets => CollectionTypeOptions.boxsets,
        CollectionType.homevideos => CollectionTypeOptions.homevideos,
        _ => null, // alles anders (muziek, boeken, onbekend) wordt niet gescand
    };
}
