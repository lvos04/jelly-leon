using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Momentopname voor één gebruiker. <see cref="Items"/> bevat uitsluitend items die deze gebruiker mag zien; alle
/// uitkomsten komen daaruit, zodat een verborgen item zich gedraagt als een onbestaand item.
/// </summary>
internal sealed class AanbevelingsOpname(List<Titel> titels, Dictionary<string, BaseItem> items, Kijkprofiel profiel,
    TimeProvider klok, CancellationToken stop, Func<string?, Kenmerken>? voorberekend = null)
{
    public IReadOnlyList<Titel> Titels => titels;

    public IReadOnlyDictionary<string, BaseItem> Items => items;

    public Kijkprofiel Profiel => profiel;

    public bool Warm => profiel.Toestand.Any(t => t.Gewicht(klok.GetUtcNow()) > 0);

    public bool IsZichtbaar(Guid item) => items.ContainsKey(item.ToString("N"));

    public IReadOnlyList<Aanbeveling> Rangschik(int limiet = 10) => new KlassiekeEngine(klok).Rangschik(titels, profiel, limiet, stop: stop, kenmerken: voorberekend?.Invoke(null));

    public IReadOnlyList<Aanbeveling> Similar(string bron, int limiet, HashSet<string> uitgesloten)
    {
        var soort = items[bron] is MediaBrowser.Controller.Entities.TV.Series ? "Series" : "Movie";
        return new KlassiekeEngine(klok).Rangschik(titels.Where(t => t.Soort == soort), profiel with { NietInteressant = [.. profiel.NietInteressant, .. uitgesloten] },
            Math.Min(limiet, titels.Count), bron, stop: stop, kenmerken: voorberekend?.Invoke(soort));
    }

    /// <summary>Is dit item door eigen "Niet interessant" uitgesloten (item, serie, collectie of genre)?</summary>
    public bool DoorFeedbackUitgesloten(Guid item)
    {
        var id = item.ToString("N");
        var titel = titels.First(t => t.Id == id);
        var kenmerken = new Kenmerken([titel]).Vectoren[id].Keys;
        return profiel.NietInteressant.Contains(id) || titel.Collecties.Any(profiel.NietInteressant.Contains) || kenmerken.Any(profiel.NietTermen.Contains);
    }

    /// <summary>De redenen voor een zichtbaar item, of null als het nu niet in de eigen ranglijst kan staan.</summary>
    public Aanbeveling? Waarom(Guid item)
    {
        var id = item.ToString("N");
        return Rangschik(titels.Count).FirstOrDefault(r => r.Item == id);
    }

    /// <summary>Keuzes voor de koude start: genres met aantallen en items, gespreid over genres en typen.</summary>
    public (IReadOnlyList<(string Genre, int Aantal)> Genres, IReadOnlyList<Titel> Titels) Onboarding(int limiet)
    {
        var genres = titels.SelectMany(t => t.Genres.Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count()))
            .OrderByDescending(g => g.Item2).ThenBy(g => g.Key, StringComparer.Ordinal).Take(20).ToArray();
        var perGroep = titels.GroupBy(t => (t.QuotumType, t.Genres.FirstOrDefault() ?? string.Empty))
            .OrderBy(g => g.Key.QuotumType, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal)
            .Select(g => new Queue<Titel>(g.OrderByDescending(t => t.Waardering ?? 0).ThenBy(t => t.Id, StringComparer.Ordinal))).ToList();
        var keuze = new List<Titel>();
        while (keuze.Count < limiet && perGroep.Any(q => q.Count > 0))
        {
            foreach (var groep in perGroep.Where(q => q.Count > 0))
            {
                if (keuze.Count == limiet) { break; }
                keuze.Add(groep.Dequeue());
            }
        }

        return (genres, keuze);
    }
}
