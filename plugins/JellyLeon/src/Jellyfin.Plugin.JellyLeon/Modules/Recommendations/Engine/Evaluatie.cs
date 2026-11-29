using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;

/// <summary>Uitkomst van een lokale holdout-evaluatie: alleen aggregaten (F2.5.4, F2 §9.4).</summary>
internal sealed record EvaluatieUitkomst(int Gebruikers, double Ndcg10, double Recall10, double PopNdcg10, string Claim);

/// <summary>
/// Offline-evaluatie op de eigen kijkhistorie (dataset <c>local_holdout</c>): één globaal splitmoment T, training alleen
/// vóór T (de engine draait met klok = T en weigert later), holdout = bekeken na T, relevantie binair, NDCG@10 en
/// Recall@10 zoals <c>jl-rec-eval</c>, vergeleken met populariteit (POP) uit dezelfde training. Kandidatenfilter voor
/// beide systemen gelijk: alleen toegankelijke films en series, niet in de eigen training, ontdubbeld, top 10.
/// </summary>
internal static class Evaluatie
{
    internal const int MinimumVoorClaim = 10;

    /// <summary>T: het moment waarop het laatste vijfde van alle gedateerde, bekeken interacties begint (null bij te weinig).</summary>
    public static DateTimeOffset? Splitmoment(IEnumerable<Kijkprofiel> profielen)
    {
        var tijden = profielen.SelectMany(p => p.Toestand).Where(t => t.Bekeken && t.Tijd is not null)
            .Select(t => t.Tijd!.Value).Order().ToArray();
        return tijden.Length < 2 ? null : tijden[Math.Clamp((int)Math.Ceiling(tijden.Length * 0.8), 1, tijden.Length - 1)];
    }

    public static EvaluatieUitkomst Meet(IReadOnlyList<(Kijkprofiel Profiel, IReadOnlyList<Titel> Titels)> deelnemers, CancellationToken stop = default)
    {
        var t = Splitmoment(deelnemers.Select(d => d.Profiel));
        var f2 = new List<(double Ndcg, double Recall)>();
        var pop = new List<double>();
        if (t is { } splits)
        {
            var training = deelnemers.Select(d => d.Profiel.Toestand.Where(x => x.Tijd < splits).ToArray()).ToArray();
            var populair = training.SelectMany(x => x.Where(s => s.Bekeken).Select(s => s.Item).Distinct(StringComparer.Ordinal))
                .CountBy(i => i, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
            var engine = new KlassiekeEngine(new VasteKlok(splits));
            for (var i = 0; i < deelnemers.Count; i++)
            {
                var (profiel, titels) = deelnemers[i];
                var eigen = training[i].Select(x => x.Item).ToHashSet(StringComparer.Ordinal);
                var holdout = profiel.Toestand.Where(x => x.Bekeken && x.Tijd >= splits && profiel.Toegang.Contains(x.Item) && !eigen.Contains(x.Item))
                    .Select(x => x.Item).ToHashSet(StringComparer.Ordinal);
                if (holdout.Count == 0 || !training[i].Any(x => x.Gewicht(splits) > 0))
                {
                    continue;
                }

                // Een schone training: geen feedback, geen huishouden, geen exploratie (zelfde uitkomst bij herhaling).
                var schoon = new Kijkprofiel(profiel.Id, profiel.Toegang, training[i]) { Exploratie = false, Volwassen = profiel.Volwassen };
                var kandidaten = titels.Where(x => x.Soort is "Movie" or "Series" && profiel.Toegang.Contains(x.Id) && !eigen.Contains(x.Id))
                    .Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
                var top = Filter(engine.Rangschik(titels, schoon, 10 + eigen.Count, evaluatie: true, stop: stop).Select(a => a.Item), kandidaten);
                var popTop = Filter(kandidaten.OrderByDescending(id => populair.GetValueOrDefault(id)).ThenBy(id => id, StringComparer.Ordinal), kandidaten);
                f2.Add((Ndcg(top, holdout), Recall(top, holdout)));
                pop.Add(Ndcg(popTop, holdout));
            }
        }

        var n = f2.Count;
        var verschil = f2.Select((x, i) => x.Ndcg - pop[i]).ToArray();
        return new(n, n == 0 ? 0 : f2.Average(x => x.Ndcg), n == 0 ? 0 : f2.Average(x => x.Recall), n == 0 ? 0 : pop.Average(), Claim(verschil));
    }

    public static string[] Filter(IEnumerable<string> ranglijst, HashSet<string> kandidaten) =>
        ranglijst.Where(kandidaten.Contains).Distinct(StringComparer.Ordinal).Take(10).ToArray();

    public static double Ndcg(IReadOnlyList<string> top, HashSet<string> relevant)
    {
        var dcg = top.Select((id, r) => relevant.Contains(id) ? 1 / Math.Log2(r + 2) : 0).Sum();
        var ideaal = Enumerable.Range(0, Math.Min(10, relevant.Count)).Sum(r => 1 / Math.Log2(r + 2));
        return ideaal == 0 ? 0 : dcg / ideaal;
    }

    public static double Recall(IReadOnlyList<string> top, HashSet<string> relevant) =>
        relevant.Count == 0 ? 0 : (double)top.Count(relevant.Contains) / relevant.Count;

    /// <summary>
    /// "aantoonbaar_beter" alleen bij minstens <see cref="MinimumVoorClaim"/> gebruikers en een 95 %-interval van het
    /// gepaarde verschil (bootstrap, 1000 trekkingen, vaste seed) dat volledig boven 0 ligt; anders "niet_aangetoond".
    /// </summary>
    public static string Claim(IReadOnlyList<double> verschil)
    {
        if (verschil.Count < MinimumVoorClaim)
        {
            return "niet_aangetoond";
        }

        var toeval = new Random(20261129);
        var gemiddelden = Enumerable.Range(0, 1000)
            .Select(_ => Enumerable.Range(0, verschil.Count).Average(_ => verschil[toeval.Next(verschil.Count)])).Order().ToArray();
        return gemiddelden[25] > 0 ? "aantoonbaar_beter" : "niet_aangetoond";
    }

    private sealed class VasteKlok(DateTimeOffset nu) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => nu;
    }
}
