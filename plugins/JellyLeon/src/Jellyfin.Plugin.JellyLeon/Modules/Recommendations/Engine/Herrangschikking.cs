using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;

internal static class Herrangschikking
{
    public static List<Aanbeveling> Kies(List<Kandidaat> kandidaten, Dictionary<string, int> voorkeur,
        int limiet, bool exploratie, string gebruiker, DateTimeOffset nu, CancellationToken stop)
    {
        var doel = VerdeelTypen(voorkeur, kandidaten, limiet);
        var aantallen = new Dictionary<string, int>();
        var groepen = new Dictionary<string, int>();
        // B03-039: op score aflopend, zodat Beste vroeg kan stoppen; de overlap wordt pas berekend voor wie nog kan winnen.
        kandidaten.Sort((a, b) => b.Score.CompareTo(a.Score));
        var gekozenVectoren = new List<Compact>();
        var overlap = new Dictionary<Kandidaat, (double Waarde, int Tot)>(ReferenceEqualityComparer.Instance);
        // Zonder bijwerken de overlap tot nu toe: een ondergrens, want de overlap groeit alleen met elke keuze.
        double Overlap(Kandidaat k, bool bijwerken)
        {
            var (waarde, tot) = overlap.GetValueOrDefault(k);
            if (!bijwerken) { return waarde; }
            for (; tot < gekozenVectoren.Count; tot++) { waarde = Math.Max(waarde, Kenmerken.Cosinus(k.Vector, gekozenVectoren[tot])); }
            overlap[k] = (waarde, tot);
            return waarde;
        }

        var uit = new List<Aanbeveling>();
        var dagseed = gebruiker + "/" + nu.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "/";
        var groepenVan = new Dictionary<Kandidaat, string[]>(ReferenceEqualityComparer.Instance);
        foreach (var k in kandidaten) { groepenVan[k] = k.Titel.Serie is null && k.Titel.Collecties.Length == 0 ? [] : Groepen(k.Titel).ToArray(); }
        while (uit.Count < limiet && kandidaten.Count > 0)
        {
            stop.ThrowIfCancellationRequested();
            // Lui gefilterd (B03-039): Beste stopt meestal na de eerste kandidaten in scorevolgorde.
            bool Vrij(Kandidaat k) => groepenVan[k].Length == 0 || groepenVan[k].All(g => groepen.GetValueOrDefault(g) < 2);
            if (!kandidaten.Exists(Vrij)) { break; }
            var openTypen = doel.Where(p => aantallen.GetValueOrDefault(p.Key) < p.Value).Select(p => p.Key).ToHashSet();
            bool InQuotum(Kandidaat k) => Vrij(k) && openTypen.Contains(k.Type);
            Func<Kandidaat, bool> mag = openTypen.Count > 0 && kandidaten.Exists(InQuotum) ? InQuotum : Vrij;
            var ontdek = exploratie && (uit.Count + 1) % 10 == 0;
            var gekozen = ontdek
                ? Loting(kandidaten.Where(mag).ToList(), dagseed)
                : Beste(kandidaten.Where(mag), Overlap);

            Reden[] redenen = ontdek && gekozen.Reden.Code != "exploration" ? [gekozen.Reden, new("exploration")] : [gekozen.Reden];
            uit.Add(new(gekozen.Titel.Id, gekozen.Score, redenen, ontdek));
            kandidaten.RemoveAt(kandidaten.FindIndex(k => ReferenceEquals(k, gekozen)));
            var type = gekozen.Type;
            aantallen[type] = aantallen.GetValueOrDefault(type) + 1;
            foreach (var groep in groepenVan[gekozen]) { groepen[groep] = groepen.GetValueOrDefault(groep) + 1; }
            gekozenVectoren.Add(gekozen.Vector);
        }

        return uit;
    }

    // B03-039: hoogste 0,7 × score − 0,3 × overlap, bij gelijkstand de laagste ID (ordinaal), zonder te sorteren.
    // vrij is op score aflopend en overlap ≥ 0, dus wie met 0,7 × score al onder de beste zit kan niet meer winnen.
    private static Kandidaat Beste(IEnumerable<Kandidaat> vrij, Func<Kandidaat, bool, double> overlap)
    {
        Kandidaat? beste = null;
        var besteWaarde = 0.0;
        foreach (var k in vrij)
        {
            if (beste is null)
            {
                (beste, besteWaarde) = (k, 0.7 * k.Score - 0.3 * overlap(k, true));
                continue;
            }

            if (0.7 * k.Score < besteWaarde) { break; }
            if (0.7 * k.Score - 0.3 * overlap(k, false) < besteWaarde) { continue; }
            var waarde = 0.7 * k.Score - 0.3 * overlap(k, true);
            var vergelijk = waarde.CompareTo(besteWaarde);
            if (vergelijk > 0 || (vergelijk == 0 && string.CompareOrdinal(k.Titel.Id, beste.Titel.Id) < 0))
            {
                (beste, besteWaarde) = (k, waarde);
            }
        }

        return beste!;
    }

    private static IEnumerable<string> Groepen(Titel t)
    {
        if (t.Serie is not null) { yield return "s/" + t.Serie; }
        foreach (var groep in t.Collecties.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.Ordinal))
        {
            yield return "c/" + groep;
        }
    }

    internal static string Lot(string dagseed, string id) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dagseed + id)));

    /// <summary>
    /// Zelfde keuze als MinBy(Lot, ordinaal) maar zonder hexstrings: hoofdletterhex behoudt de bytevolgorde, dus de
    /// kleinste hash in bytes is de kleinste in hex; bij gelijkstand blijft de eerste (B03-039).
    /// </summary>
    internal static Kandidaat Loting(List<Kandidaat> vrij, string dagseed)
    {
        Span<byte> beste = stackalloc byte[32], nu = stackalloc byte[32];
        var voor = Encoding.UTF8.GetBytes(dagseed);
        var buffer = Array.Empty<byte>();
        Kandidaat? gekozen = null;
        foreach (var k in vrij)
        {
            var nodig = voor.Length + Encoding.UTF8.GetMaxByteCount(k.Titel.Id.Length);
            if (buffer.Length < nodig) { buffer = new byte[nodig]; voor.CopyTo(buffer, 0); }
            var lengte = voor.Length + Encoding.UTF8.GetBytes(k.Titel.Id, buffer.AsSpan(voor.Length));
            SHA256.HashData(buffer.AsSpan(0, lengte), nu);
            if (gekozen is null || nu.SequenceCompareTo(beste) < 0)
            {
                gekozen = k;
                nu.CopyTo(beste);
            }
        }

        return gekozen!;
    }

    private static Dictionary<string, int> VerdeelTypen(Dictionary<string, int> voorkeur, List<Kandidaat> kandidaten, int limiet)
    {
        var beschikbaar = kandidaten.Select(k => k.Type).ToHashSet();
        var aandelen = voorkeur.Where(p => beschikbaar.Contains(p.Key))
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(limiet).ToArray();
        var doel = aandelen.ToDictionary(p => p.Key, _ => 1);
        var totaal = aandelen.Sum(p => p.Value);
        for (var plek = doel.Count; totaal > 0 && plek < limiet; plek++)
        {
            var type = aandelen.MaxBy(p => (double)p.Value / totaal * limiet - doel[p.Key]).Key;
            doel[type]++;
        }

        return doel;
    }
}
