using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.TV;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Leest de bibliotheek voor F2, altijd door de bril van één gebruiker: kandidaten alleen via
/// <c>InternalItemsQuery(user)</c> plus <see cref="BaseItem.IsVisibleStandalone"/> als tweede slot (B03-034).
/// Zonder <paramref name="profielen"/> (of zonder veilige opslag) staan de huishoudsignalen uit; pas bij gebruik opgehaald,
/// zodat SimilarProvider bij de serverstart nooit op de eigen opslag faalt (anders schakelt de server de plugin uit).
/// B03-039: de momentopname per gebruiker (zicht en kijkprofiel) blijft bewaard tot een bibliotheek- of gebruikerswijziging
/// of een herberekening; een kijkwijziging leest alleen het kijkprofiel opnieuw. Gebruikers met hetzelfde zicht delen één
/// kopie (titels, items en kenmerken), zodat het geheugen niet met het aantal gebruikers groeit.
/// </summary>
internal sealed class AanbevelingsBibliotheek(ILibraryManager bibliotheek, IUserDataManager gebruikersdata,
    ITVSeriesManager series, TimeProvider klok, Func<AnimeOptions> leesAnime, Func<AanbevelingsProfielen?>? profielen = null,
    IUserManager? gebruikers = null)
{
    private readonly ConcurrentDictionary<Guid, Bewaard> _bewaard = new();
    private readonly ConcurrentDictionary<Guid, long> _kijkversie = new();
    private readonly ConcurrentDictionary<string, Zicht> _gedeeld = new(StringComparer.Ordinal);
    private long _versie;
    private int _gekoppeld;
    private string? _anime;

    public bool SimilarIngesteld(BaseItem bron)
    {
        var opties = bibliotheek.GetLibraryOptions(bron).GetTypeOptions(bron.GetType().Name);
        var volgorde = opties?.SimilarItemProviderOrder is { Length: > 0 } expliciet ? expliciet : opties?.SimilarItemProviders;
        return volgorde?.Contains(SimilarProvider.ProviderNaam, StringComparer.OrdinalIgnoreCase) == true;
    }

    /// <summary>Alle films en series (zonder gebruiker) als herkenning voor het afstemmen; alleen lezen.</summary>
    /// <summary>De film-, serie- en gemengde bibliotheken (ID en soort) voor het providervolgorde-overzicht.</summary>
    internal static IEnumerable<(Guid Id, string Soort)> Mappen(ILibraryManager bibliotheek)
    {
        foreach (var map in bibliotheek.GetVirtualFolders(false) ?? [])
        {
            var soort = map.CollectionType switch
            {
                CollectionTypeOptions.movies => "movies", CollectionTypeOptions.tvshows => "tvshows", null => "mixed", _ => null,
            };
            if (soort is not null && Guid.TryParse(map.ItemId, out var id))
            {
                yield return (id, soort);
            }
        }
    }

    public IReadOnlyList<ItemRef> Index() => bibliotheek.GetItemList(new InternalItemsQuery
    {
        IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series], Recursive = true,
        EnableTotalRecordCount = false, DtoOptions = new DtoOptions(false) { EnableImages = false },
    }).Select(Herkenning).ToArray();

    internal static ItemRef Herkenning(BaseItem item) => new(item.Id, item.PresentationUniqueKey,
        string.Join(';', item.ProviderIds.Where(p => !string.IsNullOrEmpty(p.Value))
            .Select(p => p.Key.ToLowerInvariant() + "=" + p.Value).Order(StringComparer.Ordinal)));

    public void Volg(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded += signaal;
        bibliotheek.ItemRemoved += signaal;
    }

    public void LaatLos(EventHandler<ItemChangeEventArgs> signaal)
    {
        bibliotheek.ItemAdded -= signaal;
        bibliotheek.ItemRemoved -= signaal;
    }

    public IReadOnlyList<BaseItem> Similar(BaseItem bron, SimilarItemsQuery vraag, CancellationToken stop)
    {
        if (vraag.User is not { } gebruiker) { return []; }
        var opname = Opname(gebruiker, stop);
        var bronId = bron.Id.ToString("N");
        if (!opname.Items.ContainsKey(bronId)) { return []; }
        return opname.Similar(bronId, vraag.Limit ?? 20, vraag.ExcludeItemIds.Select(id => id.ToString("N")).ToHashSet())
            .Select(r => opname.Items[r.Item]).ToArray();
    }

    public IReadOnlyList<Aanbeveling> VoorGebruiker(User gebruiker, CancellationToken stop) => Opname(gebruiker, stop).Rangschik();

    /// <summary>Wat deze gebruiker mag zien en de bijbehorende ranglijsten; zie <see cref="AanbevelingsOpname"/>.</summary>
    internal AanbevelingsOpname Opname(User gebruiker, CancellationToken stop)
    {
        var (zicht, profiel) = Bewaarde(gebruiker, stop);
        var regels = profielen?.Invoke();
        return new(zicht.Titels, zicht.Items, regels is null ? profiel : regels.Verrijk(gebruiker, regels.Eigen(gebruiker, profiel, zicht.Titels)),
            klok, stop, zicht.KenmerkenVoor);
    }

    /// <summary>Vergeet alle bewaarde momentopnamen (herberekening); de volgende vraag leest opnieuw.</summary>
    internal void Vergeet() => Ongeldig();

    /// <summary>Nachtelijke momentopname: per deler de items die hij zelf mag zien en bekeken heeft. Alleen lezen.</summary>
    internal IReadOnlyDictionary<Guid, IReadOnlyCollection<string>> HuishoudKijkgedrag(IEnumerable<User> delers, CancellationToken stop) =>
        delers.ToDictionary(d => d.Id, d => (IReadOnlyCollection<string>)Bewaarde(d, stop).Profiel.Toestand
            .Where(t => t.Bekeken).Select(t => t.Item).ToArray());

    private (Zicht Zicht, Kijkprofiel Profiel) Bewaarde(User gebruiker, CancellationToken stop)
    {
        Koppel();
        var anime = leesAnime();
        // Op inhoud vergeleken: zonder animeblok geeft de configuratie bij elke vraag een nieuw object.
        var animeSleutel = string.Join(',', anime.LibraryIds ?? []) + "|" + string.Join(',', anime.GenreNames ?? []);
        if (Interlocked.Exchange(ref _anime, animeSleutel) is { } vorige && vorige != animeSleutel) { Ongeldig(); }
        // Versies vóór het lezen: een wijziging tijdens het lezen maakt het resultaat bij de volgende vraag ongeldig.
        var versie = Interlocked.Read(ref _versie);
        var kijk = _kijkversie.GetValueOrDefault(gebruiker.Id);
        _bewaard.TryGetValue(gebruiker.Id, out var oud);
        var zicht = oud is not null && oud.Versie == versie ? oud.Zicht : Deel(versie, LeesZicht(gebruiker, anime, stop));
        var profiel = oud is not null && ReferenceEquals(oud.Zicht, zicht) && oud.Kijkversie == kijk ? oud.Profiel : LeesProfiel(gebruiker, zicht, stop);
        _bewaard[gebruiker.Id] = new(versie, kijk, zicht, profiel);
        return (zicht, profiel);
    }

    private void Koppel()
    {
        if (Interlocked.Exchange(ref _gekoppeld, 1) == 1) { return; }
        bibliotheek.ItemAdded += (_, _) => Ongeldig();
        bibliotheek.ItemRemoved += (_, _) => Ongeldig();
        bibliotheek.ItemUpdated += (_, _) => Ongeldig();
        gebruikersdata.UserDataSaved += (_, e) => _kijkversie.AddOrUpdate(e.UserId, 1, (_, v) => v + 1);
        if (gebruikers is not null) { gebruikers.OnUserUpdated += (_, _) => Ongeldig(); }
    }

    private void Ongeldig()
    {
        Interlocked.Increment(ref _versie);
        _bewaard.Clear();
        _gedeeld.Clear();
    }

    /// <summary>Gebruikers met precies hetzelfde zicht (ID's, collecties en anime) krijgen dezelfde gedeelde kopie.</summary>
    private Zicht Deel(long versie, Zicht nieuw)
    {
        var tekst = new StringBuilder();
        foreach (var t in nieuw.Titels)
        {
            tekst.Append(t.Id).Append(t.AnimeBibliotheek ? '+' : '-').AppendJoin(',', t.Collecties).Append(';');
        }

        tekst.Append('|').AppendJoin(',', nieuw.TvMappen.Select(m => m.Id.ToString("N")));
        // Met de versie in de sleutel kan een lezing van vóór een wijziging nooit gedeeld worden met een latere vraag.
        var sleutel = versie + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tekst.ToString())));
        return _gedeeld.GetOrAdd(sleutel, nieuw);
    }

    private Zicht LeesZicht(User gebruiker, AnimeOptions anime, CancellationToken stop)
    {
        var items = new Dictionary<string, BaseItem>(StringComparer.Ordinal);
        var titels = new List<Titel>();
        var tvMappen = new List<BaseItem>();
        var animeItems = new HashSet<Guid>();
        var verzamelingen = new Dictionary<Guid, List<string>>();
        foreach (var map in bibliotheek.GetVirtualFolders(false))
        {
            stop.ThrowIfCancellationRequested();
            if (map.CollectionType is not (CollectionTypeOptions.movies or CollectionTypeOptions.tvshows or CollectionTypeOptions.boxsets)
                || !Guid.TryParse(map.ItemId, out var id)
                || bibliotheek.GetItemById<CollectionFolder>(id, gebruiker) is not { } zichtbaar)
            {
                continue;
            }

            if (map.CollectionType == CollectionTypeOptions.tvshows) { tvMappen.Add(zichtbaar); }
            var selectie = new InternalItemsQuery(gebruiker)
            {
                ParentId = id, Recursive = true,
                IncludeItemTypes = map.CollectionType == CollectionTypeOptions.boxsets ? [BaseItemKind.BoxSet]
                    : [BaseItemKind.Movie, BaseItemKind.Series, BaseItemKind.BoxSet],
                EnableTotalRecordCount = false, DtoOptions = new DtoOptions(true) { EnableImages = false },
            };
            foreach (var item in bibliotheek.GetItemList(selectie, false))
            {
                stop.ThrowIfCancellationRequested();
                if (item is BoxSet groep)
                {
                    foreach (var lid in groep.GetLinkedChildren(gebruiker))
                    {
                        if (!verzamelingen.TryGetValue(lid.Id, out var lijst)) { verzamelingen[lid.Id] = lijst = []; }
                        lijst.Add(groep.Id.ToString("N"));
                    }
                }
                else if (item is Movie or Series && map.CollectionType != CollectionTypeOptions.boxsets && item.IsVisibleStandalone(gebruiker))
                {
                    items.TryAdd(item.Id.ToString("N"), item);
                    if (anime.LibraryIds?.Contains(id) == true) { animeItems.Add(item.Id); }
                }
            }
        }

        stop.ThrowIfCancellationRequested();
        var betrokkenen = bibliotheek.GetPeopleByItems(items.Values.Select(item => item.Id).ToArray());
        foreach (var (sleutel, item) in items)
        {
            stop.ThrowIfCancellationRequested();
            var personen = betrokkenen.GetValueOrDefault(item.Id) ?? [];
            IEnumerable<string> groepen = verzamelingen.GetValueOrDefault(item.Id) ?? [];
            if (item is Movie { CollectionName.Length: > 0 } film) { groepen = groepen.Append(film.CollectionName); }
            titels.Add(new(sleutel, item is Series ? "Series" : "Movie")
            {
                Genres = item.Genres, Tags = item.Tags, Studios = item.Studios,
                Regisseurs = personen.Where(p => p.IsType(PersonKind.Director)).Select(p => p.Name).ToArray(),
                Schrijvers = personen.Where(p => p.IsType(PersonKind.Writer)).Select(p => p.Name).ToArray(),
                Acteurs = personen.Where(p => p.IsType(PersonKind.Actor)).OrderBy(p => p.SortOrder ?? int.MaxValue)
                    .ThenBy(p => p.Name, StringComparer.Ordinal).Take(5).Select(p => p.Name).ToArray(),
                Collecties = groepen.Distinct(StringComparer.Ordinal).ToArray(),
                Serie = item is Series ? sleutel : null, Jaar = item.ProductionYear,
                Keur = item.OfficialRating, Waardering = item.CommunityRating, Landen = item.ProductionLocations,
                Toegevoegd = DateTime.SpecifyKind(item.DateCreated, DateTimeKind.Utc),
                AnimeBibliotheek = animeItems.Contains(item.Id),
                AnimeGenres = anime.GenreNames ?? ["Anime"],
            });
        }

        return new(titels, items, tvMappen);
    }

    private Kijkprofiel LeesProfiel(User gebruiker, Zicht zicht, CancellationToken stop)
    {
        var (items, tvMappen) = (zicht.Items, zicht.TvMappen);
        stop.ThrowIfCancellationRequested();
        var toestanden = gebruikersdata.GetUserDataBatch(items.Values.ToArray(), gebruiker);
        var eigen = new List<Kijktoestand>();
        foreach (var item in items.Values)
        {
            stop.ThrowIfCancellationRequested();
            var data = toestanden.GetValueOrDefault(item.Id);
            var voltooid = item is Series && gebruikersdata.GetUserDataDto(item, gebruiker)?.Played == true;
            if (data is null && !voltooid) { continue; }
            var toestand = new Kijktoestand(item.Id.ToString("N"),
                data?.LastPlayedDate is { } tijd ? DateTime.SpecifyKind(tijd, DateTimeKind.Utc) : null,
                voltooid || data?.Played == true, data?.IsFavorite == true, data?.Rating, data?.Likes,
                item.RunTimeTicks is > 0 ? (double)(data?.PlaybackPositionTicks ?? 0) / item.RunTimeTicks.Value : 0);
            if (toestand.Bekeken || toestand.Favoriet || toestand.Rating.HasValue || toestand.Fractie > 0) { eigen.Add(toestand); }
        }

        var volgende = tvMappen.Count == 0 ? [] : series.GetNextUp(new NextUpQuery { User = gebruiker }, [.. tvMappen], new DtoOptions())
            .Items.OfType<Episode>().Select(a => a.SeriesId.ToString("N")).ToHashSet();
        return new Kijkprofiel(gebruiker.Id.ToString("N"), items.Keys.ToHashSet(), [.. eigen]) { Volgende = volgende };
    }

    private sealed record Bewaard(long Versie, long Kijkversie, Zicht Zicht, Kijkprofiel Profiel);

    /// <summary>Wat één gebruiker mag zien; de kenmerken per soort worden één keer berekend en daarna hergebruikt.</summary>
    private sealed record Zicht(List<Titel> Titels, Dictionary<string, BaseItem> Items, List<BaseItem> TvMappen)
    {
        private readonly ConcurrentDictionary<string, Lazy<Kenmerken>> _kenmerken = new(StringComparer.Ordinal);

        /// <summary>Kenmerken over alle titels (<c>null</c>) of over één soort, zoals de engine ze zelf zou berekenen.</summary>
        public Kenmerken KenmerkenVoor(string? soort) => _kenmerken.GetOrAdd(soort ?? string.Empty, _ =>
            new(() => new Kenmerken(soort is null ? Titels : Titels.Where(t => t.Soort == soort)))).Value;
    }
}
