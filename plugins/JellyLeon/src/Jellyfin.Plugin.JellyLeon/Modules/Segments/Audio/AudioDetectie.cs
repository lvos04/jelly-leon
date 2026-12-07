using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Jellyfin.Database.Implementations.Enums;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;

/// <summary>Een chromaprint van één aflevering. <paramref name="Factor"/>: oorspronkelijke tijd per seconde afdruktijd.</summary>
internal sealed record Afdruk(uint[] Waarden, double Factor);

/// <summary>Invoer per aflevering uit de bestandspas. <c>Afdrukken[0]</c> is de gewone afdruk (factor 1).</summary>
internal sealed record AudioAflevering(
    Guid Id, int Seizoen, int Aflevering, double Duur, IReadOnlyList<Afdruk> Afdrukken, IReadOnlyList<(double Van, double Tot)> Stilte);

/// <summary>Een gedetecteerd segment in seconden. <paramref name="Leden"/>: afleveringen in de familie of het paar.</summary>
internal sealed record AudioSegment(Guid Id, MediaSegmentType Type, double Van, double Tot, double Zekerheid, int Leden, int Familie = -1);

/// <summary>Een lid van een familie: dit fragment van deze aflevering.</summary>
internal sealed record AudioLid(Guid Id, double Van, double Tot);

/// <summary>
/// Een familie van herhalende fragmenten. <paramref name="Rol"/>: <c>intro</c>, <c>credits</c>, <c>recap</c>, <c>preview</c> of
/// <c>recurring</c> (past op geen enkele regel; blijft intern tot een editor een type kiest).
/// </summary>
internal sealed record AudioFamilie(int Index, string Rol, IReadOnlyList<AudioLid> Leden);

/// <summary>De uitkomst van de engine: de segmenten per aflevering en alle families, ook de ongetypeerde.</summary>
internal sealed record AudioUitkomst(IReadOnlyList<AudioSegment> Segmenten, IReadOnlyList<AudioFamilie> Families)
{
    public static readonly AudioUitkomst Leeg = new([], []);
}

/// <summary>
/// Audiofingerprint-engine van F6 (B03-072, BOUWPLAN F6.3.3 stap 2, 3 en 5): uitlijning met begrensde partners, families
/// met varianten, consensus en de classificatie van intro, recap en preview. Puur rekenwerk op de featurecache: geen
/// bestand, geen tool, geen server. De constanten zijn op de ontwikkelset gekozen (F6.1.5, M7) en niet op de testset.
/// </summary>
internal static class AudioDetectie
{
    public const int MaxPartners = 8;
    private const int Hamming = 8;              // bits verschil per waarde (M7)
    private const int Gat = 3;                  // zoveel niet-passende waarden mag een run overbruggen (M7)
    private const int Sleutelverschuiving = 12; // inverse index op de bovenste 20 bits (M7)
    private const int MinStemmen = 8;
    private const int Diagonalen = 40;
    private const int MaxPerSleutel = 64;       // een sleutel die overal voorkomt (ruis, één toon) stemt niet mee
    private const double MinFragment = 3;       // recap ≥ 3 s, de rest ≥ 5 s (F6.3.3 stap 3)
    private const double MinIntro = 5;
    private const double MaxIntro = 180;
    private const double ZelfdeKnoop = .8;      // IoU waarboven twee vakken in één aflevering hetzelfde lid zijn
    private const double RecapAfstand = 30;     // een recap komt van een andere plek in de eerdere aflevering
    private const double Aansluiting = 1;       // recapdelen met een kleiner gat worden één segment

    /// <summary>Het eind van een run: de laatste waarde reikt <see cref="Chromaprint.Venster"/> waarden verder; 0,5 s naar binnen.</summary>
    internal static readonly double EindCorrectie = (Chromaprint.Venster * Chromaprint.Stap) - .5;

    internal readonly record struct Overeenkomst(int A, double A0, double A1, int B, double B0, double B1);

    internal sealed record Lid(int Aflevering, double Van, double Tot);

    /// <summary>
    /// Detecteert per aflevering van één serie. <paramref name="k"/> begrenst de partners per aflevering (O(n·k));
    /// <c>int.MaxValue</c> vergelijkt alle paren. <paramref name="paar"/> hoort elke partnerkeuze (aflevering, partner).
    /// </summary>
    public static IReadOnlyList<AudioSegment> Detecteer(IReadOnlyList<AudioAflevering> serie, int k = MaxPartners, Action<Guid, Guid>? paar = null) =>
        Analyseer(serie, k, paar).Segmenten;

    /// <summary>Zoals <see cref="Detecteer"/>, met ook de families (B03-074): wie hoort bij welk terugkerend fragment.</summary>
    public static AudioUitkomst Analyseer(IReadOnlyList<AudioAflevering> serie, int k = MaxPartners, Action<Guid, Guid>? paar = null)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var n = serie.Count;
        if (n < 2 || k < 1)
        {
            return AudioUitkomst.Leeg;
        }

        var orde = Enumerable.Range(0, n).OrderBy(i => serie[i].Seizoen).ThenBy(i => serie[i].Aflevering).ThenBy(i => serie[i].Id).ToArray();
        var pos = new int[n];
        for (var p = 0; p < n; p++)
        {
            pos[orde[p]] = p;
        }

        var paren = new HashSet<(int, int)>();
        var gevonden = new List<Overeenkomst>();
        var keuze = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray();
        void Kies(int e, int f)
        {
            if (keuze[e].Count >= k || e == f || keuze[e].Contains(f))
            {
                return;
            }

            keuze[e].Add(f);
            paar?.Invoke(serie[e].Id, serie[f].Id);
            if (paren.Add((Math.Min(e, f), Math.Max(e, f))))
            {
                gevonden.AddRange(Lijn(serie, Math.Min(e, f), Math.Max(e, f)));
            }
        }

        // Ronde 1: ±1 en ±2 in het seizoen, dan 2 over de seizoensgrens (dichtstbij in de volgorde).
        for (var e = 0; e < n; e++)
        {
            foreach (var f in Buren(serie, orde, pos, e, 2).Concat(Overgrens(serie, orde, pos, e)))
            {
                Kies(e, f);
            }
        }

        var families = Families(serie, gevonden);
        // Ronde 2: leden van bekende families via de inverse index, dan ±3 en ±4; hooguit k per aflevering.
        var index = InverseIndex(serie, families);
        for (var e = 0; e < n; e++)
        {
            foreach (var familie in Raak(serie[e], index, families, e))
            {
                Kies(e, families[familie].Select(l => l.Aflevering).Where(f => f != e).OrderBy(f => Math.Abs(pos[f] - pos[e])).First());
            }

            foreach (var f in Buren(serie, orde, pos, e, 4))
            {
                Kies(e, f);
            }

            if (k == int.MaxValue)
            {
                foreach (var f in orde)
                {
                    Kies(e, f);
                }
            }
        }

        return Classificeer(serie, pos, Families(serie, gevonden));
    }

    private static IEnumerable<int> Buren(IReadOnlyList<AudioAflevering> serie, int[] orde, int[] pos, int e, int afstand) =>
        orde.Where(f => f != e && serie[f].Seizoen == serie[e].Seizoen && Math.Abs(pos[f] - pos[e]) <= afstand)
            .OrderBy(f => Math.Abs(pos[f] - pos[e])).ThenBy(f => pos[f]);

    private static IEnumerable<int> Overgrens(IReadOnlyList<AudioAflevering> serie, int[] orde, int[] pos, int e) =>
        orde.Where(f => serie[f].Seizoen != serie[e].Seizoen).OrderBy(f => Math.Abs(pos[f] - pos[e])).ThenBy(f => pos[f]).Take(2);

    /// <summary>
    /// Alle overeenkomsten van een paar: de gewone afdruk van <paramref name="a"/> tegen elke afdruk van <paramref name="b"/>
    /// en de gewone van <paramref name="b"/> tegen de snelheidsvarianten van <paramref name="a"/> (25/23,976 en omgekeerd).
    /// </summary>
    internal static List<Overeenkomst> Lijn(IReadOnlyList<AudioAflevering> serie, int a, int b)
    {
        var uit = new List<Overeenkomst>();
        foreach (var doel in serie[b].Afdrukken)
        {
            uit.AddRange(Lijn(serie, a, serie[a].Afdrukken[0], b, doel));
        }

        foreach (var doel in serie[a].Afdrukken.Skip(1))
        {
            uit.AddRange(Lijn(serie, b, serie[b].Afdrukken[0], a, doel).Select(o => new Overeenkomst(o.B, o.B0, o.B1, o.A, o.A0, o.A1)));
        }

        return uit;
    }

    private static IEnumerable<Overeenkomst> Lijn(IReadOnlyList<AudioAflevering> serie, int a, Afdruk bron, int b, Afdruk doel)
    {
        var x = serie[a];
        var y = serie[b];
        foreach (var (begin, eind, verschuiving) in Runs(bron.Waarden, Masker(bron, x.Stilte), doel.Waarden, Masker(doel, y.Stilte)))
        {
            yield return new Overeenkomst(
                a, begin * Chromaprint.Stap, Math.Min(x.Duur, ((eind + 1) * Chromaprint.Stap) + EindCorrectie),
                b, (begin + verschuiving) * Chromaprint.Stap * doel.Factor,
                Math.Min(y.Duur, (((eind + 1 + verschuiving) * Chromaprint.Stap) + EindCorrectie) * doel.Factor));
        }
    }

    internal static bool[] Masker(Afdruk afdruk, IReadOnlyList<(double Van, double Tot)> stilte)
    {
        var masker = new bool[afdruk.Waarden.Length];
        foreach (var (van, tot) in stilte)
        {
            var begin = Math.Max(0, (int)Math.Ceiling(van / afdruk.Factor / Chromaprint.Stap));
            var einde = Math.Min(masker.Length, (int)Math.Floor(tot / afdruk.Factor / Chromaprint.Stap));
            for (var i = begin; i < einde; i++)
            {
                masker[i] = true;
            }
        }

        return masker;
    }

    /// <summary>
    /// Indexstemmen per verschuiving, daarna per kandidaat-diagonaal de runs met Hamming ≤ 8 en gaten ≤ 3. Stilte stemt
    /// niet en past nooit: een fragment eindigt bij een stilte van meer dan drie waarden.
    /// </summary>
    internal static List<(int Begin, int Eind, int Verschuiving)> Runs(uint[] a, bool[] stilA, uint[] b, bool[] stilB)
    {
        var index = new Dictionary<uint, List<int>>();
        for (var j = 0; j < b.Length; j++)
        {
            if (!stilB[j])
            {
                var sleutel = b[j] >> Sleutelverschuiving;
                if (!index.TryGetValue(sleutel, out var lijst))
                {
                    index[sleutel] = lijst = [];
                }

                lijst.Add(j);
            }
        }

        var stemmen = new Dictionary<int, int>();
        for (var i = 0; i < a.Length; i++)
        {
            if (!stilA[i] && index.TryGetValue(a[i] >> Sleutelverschuiving, out var lijst) && lijst.Count <= MaxPerSleutel)
            {
                foreach (var j in lijst)
                {
                    stemmen[j - i] = stemmen.GetValueOrDefault(j - i) + 1;
                }
            }
        }

        var uit = new List<(int, int, int)>();
        var gehad = new HashSet<int>();
        var minimaal = (int)Math.Ceiling(MinFragment / Chromaprint.Stap);
        foreach (var (verschuiving, aantal) in stemmen.OrderByDescending(s => s.Value).ThenBy(s => s.Key).Take(Diagonalen))
        {
            if (aantal < MinStemmen)
            {
                break;
            }

            // Een buurdiagonaal van een al gescande verschuiving is dezelfde overeenkomst met een afrondingsverschil.
            if (gehad.Contains(verschuiving) || gehad.Contains(verschuiving - 1) || gehad.Contains(verschuiving + 1))
            {
                continue;
            }

            gehad.Add(verschuiving);

            int? begin = null;
            var laatste = 0;
            var mis = 0;
            for (int i = Math.Max(0, -verschuiving), einde = Math.Min(a.Length, b.Length - verschuiving); i <= einde; i++)
            {
                var past = i < einde && !stilA[i] && !stilB[i + verschuiving] && BitOperations.PopCount(a[i] ^ b[i + verschuiving]) <= Hamming;
                if (past)
                {
                    begin ??= i;
                    laatste = i;
                    mis = 0;
                }
                else if (begin.HasValue && (i == einde || ++mis > Gat))
                {
                    if (laatste - begin.Value + 1 >= minimaal)
                    {
                        uit.Add((begin.Value, laatste, verschuiving));
                    }

                    begin = null;
                    mis = 0;
                }
            }
        }

        return uit;
    }

    /// <summary>Knopen (aflevering, vak) verbonden door overeenkomsten; per aflevering de consensus (laatste start, vroegste einde).</summary>
    internal static List<List<Lid>> Families(IReadOnlyList<AudioAflevering> serie, IReadOnlyList<Overeenkomst> overeenkomsten)
    {
        var knopen = new List<Lid>();
        var ouder = new List<int>();
        int Knoop(int e, double van, double tot)
        {
            for (var i = 0; i < knopen.Count; i++)
            {
                if (knopen[i].Aflevering == e && Iou(knopen[i].Van, knopen[i].Tot, van, tot) >= ZelfdeKnoop)
                {
                    return i;
                }
            }

            knopen.Add(new Lid(e, van, tot));
            ouder.Add(ouder.Count);
            return knopen.Count - 1;
        }

        int Wortel(int i)
        {
            while (ouder[i] != i)
            {
                i = ouder[i] = ouder[ouder[i]];
            }

            return i;
        }

        foreach (var o in overeenkomsten)
        {
            var x = Knoop(o.A, o.A0, o.A1);
            var y = Knoop(o.B, o.B0, o.B1);
            ouder[Wortel(x)] = Wortel(y);
        }

        var families = new List<List<Lid>>();
        foreach (var groep in Enumerable.Range(0, knopen.Count).GroupBy(Wortel).OrderBy(g => g.Min()))
        {
            var leden = new List<Lid>();
            foreach (var perAflevering in groep.Select(i => knopen[i]).GroupBy(l => l.Aflevering).OrderBy(g => g.Key))
            {
                // Overlappende knopen van één aflevering zijn één lid; losse plekken blijven aparte leden.
                foreach (var cluster in Clusters(perAflevering.OrderBy(l => l.Van).ToList(), l => l.Van, l => l.Tot))
                {
                    var van = cluster.Max(l => l.Van);
                    var tot = cluster.Min(l => l.Tot);
                    if (tot - van >= MinFragment)
                    {
                        leden.Add(new Lid(perAflevering.Key, van, Math.Min(tot, serie[perAflevering.Key].Duur)));
                    }
                }
            }

            if (leden.Select(l => l.Aflevering).Distinct().Count() >= 2)
            {
                families.Add(leden);
            }
        }

        return families;
    }

    private static IEnumerable<List<T>> Clusters<T>(List<T> gesorteerd, Func<T, double> van, Func<T, double> tot)
    {
        var huidig = new List<T>();
        var einde = double.MinValue;
        foreach (var lid in gesorteerd)
        {
            if (huidig.Count > 0 && van(lid) >= einde)
            {
                yield return huidig;
                huidig = [];
            }

            huidig.Add(lid);
            einde = Math.Max(huidig.Count == 1 ? tot(lid) : einde, tot(lid));
        }

        if (huidig.Count > 0)
        {
            yield return huidig;
        }
    }

    private static Dictionary<uint, HashSet<int>> InverseIndex(IReadOnlyList<AudioAflevering> serie, List<List<Lid>> families)
    {
        var index = new Dictionary<uint, HashSet<int>>();
        for (var f = 0; f < families.Count; f++)
        {
            var lid = families[f][0];
            var waarden = serie[lid.Aflevering].Afdrukken[0].Waarden;
            for (var i = (int)(lid.Van / Chromaprint.Stap); i < Math.Min(waarden.Length, (int)(lid.Tot / Chromaprint.Stap)); i++)
            {
                var sleutel = waarden[i] >> Sleutelverschuiving;
                if (!index.TryGetValue(sleutel, out var set))
                {
                    index[sleutel] = set = [];
                }

                set.Add(f);
            }
        }

        return index;
    }

    private static IEnumerable<int> Raak(AudioAflevering aflevering, Dictionary<uint, HashSet<int>> index, List<List<Lid>> families, int e)
    {
        var treffers = new Dictionary<int, int>();
        var stil = Masker(aflevering.Afdrukken[0], aflevering.Stilte);
        var waarden = aflevering.Afdrukken[0].Waarden;
        for (var i = 0; i < waarden.Length; i++)
        {
            if (!stil[i] && index.TryGetValue(waarden[i] >> Sleutelverschuiving, out var set) && set.Count <= MaxPerSleutel)
            {
                foreach (var f in set)
                {
                    treffers[f] = treffers.GetValueOrDefault(f) + 1;
                }
            }
        }

        return treffers.Where(t => t.Value >= MinStemmen && families[t.Key].All(l => l.Aflevering != e))
            .OrderByDescending(t => t.Value).ThenBy(t => t.Key).Select(t => t.Key);
    }

    private static double Iou(double a0, double a1, double b0, double b1)
    {
        var overlap = Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));
        var unie = (a1 - a0) + (b1 - b0) - overlap;
        return unie > 0 ? overlap / unie : 0;
    }

    private static double Kop(double duur) => Math.Min(.25 * duur, 720);

    private static double Staart(double duur) => duur - Math.Min(.15 * duur, 720);

    private enum Rol
    {
        Intro,
        Recap,
        Preview,
        Aftiteling,
        Terugkerend,
    }

    private sealed record Kandidaat(int Aflevering, Rol Rol, double Van, double Tot, int Familie, int Leden);

    /// <summary>Regels van F6.3.3 stap 5 (eerste versie). Aftiteling en terugkerend blijven intern (Outro volgt in S-G2-44).</summary>
    private static AudioUitkomst Classificeer(IReadOnlyList<AudioAflevering> serie, int[] pos, List<List<Lid>> families)
    {
        var kandidaten = new List<Kandidaat>();
        for (var f = 0; f < families.Count; f++)
        {
            var leden = families[f];
            var aantal = leden.Select(l => l.Aflevering).Distinct().Count();
            var duren = leden.Select(l => l.Tot - l.Van).Order().ToArray();
            var mediaan = duren[duren.Length / 2];
            var gelijk = duren.All(d => Math.Abs(d - mediaan) <= Math.Max(3, .25 * mediaan));
            var intro = gelijk && mediaan is >= MinIntro and <= MaxIntro ? Rol.Intro : Rol.Terugkerend;
            if (leden.Count(l => l.Tot >= Staart(serie[l.Aflevering].Duur)) * 2 > leden.Count)
            {
                kandidaten.AddRange(leden.Select(l => new Kandidaat(l.Aflevering, Rol.Aftiteling, l.Van, l.Tot, f, aantal)));
            }
            else if (leden.Count == 2)
            {
                var (eerder, later) = pos[leden[0].Aflevering] < pos[leden[1].Aflevering] ? (leden[0], leden[1]) : (leden[1], leden[0]);
                if (later.Tot <= Kop(serie[later.Aflevering].Duur) && Math.Abs(eerder.Van - later.Van) > RecapAfstand)
                {
                    // Recap: het begin van de latere aflevering is inhoud van de eerdere.
                    kandidaten.Add(new Kandidaat(later.Aflevering, Rol.Recap, later.Van, later.Tot, f, 2));
                    kandidaten.Add(new Kandidaat(eerder.Aflevering, Rol.Terugkerend, eerder.Van, eerder.Tot, f, 2));
                }
                else if (eerder.Tot >= Staart(serie[eerder.Aflevering].Duur) && pos[later.Aflevering] == pos[eerder.Aflevering] + 1
                    && later.Tot < Staart(serie[later.Aflevering].Duur))
                {
                    // Preview: de staart van deze aflevering is inhoud van de volgende.
                    kandidaten.Add(new Kandidaat(eerder.Aflevering, Rol.Preview, eerder.Van, eerder.Tot, f, 2));
                    kandidaten.Add(new Kandidaat(later.Aflevering, Rol.Terugkerend, later.Van, later.Tot, f, 2));
                }
                else
                {
                    kandidaten.AddRange(leden.Select(l => new Kandidaat(l.Aflevering, intro, l.Van, l.Tot, f, aantal)));
                }
            }
            else
            {
                kandidaten.AddRange(leden.Select(l => new Kandidaat(l.Aflevering, intro, l.Van, l.Tot, f, aantal)));
            }
        }

        kandidaten = EenIntroPerAflevering(kandidaten);

        // Per aflevering wint het langste vak (terugkerende fragmenten het laatst); een introfamilie die daarna in minder dan twee afleveringen overblijft vervalt.
        var gekozen = new List<Kandidaat>();
        foreach (var groep in kandidaten.GroupBy(c => c.Aflevering))
        {
            var hier = new List<Kandidaat>();
            foreach (var c in groep.OrderBy(c => c.Rol == Rol.Terugkerend).ThenByDescending(c => c.Tot - c.Van).ThenBy(c => c.Van))
            {
                if (hier.All(g => Math.Min(c.Tot, g.Tot) <= Math.Max(c.Van, g.Van)))
                {
                    hier.Add(c);
                }
            }

            gekozen.AddRange(hier);
        }

        // Een aflevering telt mee zolang daar een gekozen intro het lid overlapt: een ingekorte variant (S02 met een korter
        // stuk van de intro van S01) verliest in S01 van de langere intro maar komt daar wel voor.
        var introsPer = gekozen.Where(c => c.Rol == Rol.Intro).ToLookup(c => c.Aflevering);
        var over = kandidaten.Where(c => c.Rol == Rol.Intro).GroupBy(c => c.Familie).ToDictionary(g => g.Key, g => g
            .Where(c => introsPer[c.Aflevering].Any(i => Math.Min(c.Tot, i.Tot) > Math.Max(c.Van, i.Van))).Select(c => c.Aflevering).Distinct().Count());
        var uit = new List<AudioSegment>();
        foreach (var groep in gekozen.Where(c => c.Rol != Rol.Intro || over[c.Familie] >= 2).GroupBy(c => c.Aflevering).OrderBy(g => pos[g.Key]))
        {
            var id = serie[groep.Key].Id;
            var hier = new List<AudioSegment>();
            AudioSegment? vorige = null;
            foreach (var c in groep.Where(c => c.Rol is Rol.Intro or Rol.Recap or Rol.Preview).OrderBy(c => c.Van))
            {
                var segment = c.Rol switch
                {
                    Rol.Intro => new AudioSegment(id, MediaSegmentType.Intro, c.Van, c.Tot, Math.Min(.95, .75 + (.05 * over[c.Familie])), over[c.Familie], c.Familie),
                    Rol.Recap => new AudioSegment(id, MediaSegmentType.Recap, c.Van, c.Tot, .85, c.Leden, c.Familie),
                    _ => new AudioSegment(id, MediaSegmentType.Preview, c.Van, c.Tot, .85, c.Leden, c.Familie),
                };
                if (vorige is { Type: MediaSegmentType.Recap } && segment.Type == MediaSegmentType.Recap && segment.Van - vorige.Tot <= Aansluiting)
                {
                    hier[^1] = vorige = vorige with { Tot = segment.Tot };
                    continue;
                }

                hier.Add(segment);
                vorige = segment;
            }

            // Hoogstens één recapblok en één preview per aflevering: het langste (gelijk: het eerste).
            uit.AddRange(hier.Where(s => s.Type == MediaSegmentType.Intro
                || ReferenceEquals(s, hier.Where(h => h.Type == s.Type).MaxBy(h => h.Tot - h.Van))));
        }

        // De rol van een familie: aftiteling als de meeste leden in de staart staan, anders het type van een gepubliceerd segment, anders terugkerend.
        var uitFamilies = new List<AudioFamilie>();
        for (var f = 0; f < families.Count; f++)
        {
            var rol = kandidaten.Any(c => c.Familie == f && c.Rol == Rol.Aftiteling) ? "credits" : uit.FirstOrDefault(s => s.Familie == f)?.Type switch
            {
                MediaSegmentType.Intro => "intro", MediaSegmentType.Recap => "recap", MediaSegmentType.Preview => "preview", _ => "recurring",
            };
            uitFamilies.Add(new AudioFamilie(f, rol, families[f].Select(l => new AudioLid(serie[l.Aflevering].Id, l.Van, l.Tot)).ToList()));
        }

        return new AudioUitkomst(uit, uitFamilies);
    }

    /// <summary>
    /// Hoogstens één intro per aflevering (S-G2-42 deel 3, regels vastgelegd vóór de meting). De introkandidaten van een
    /// aflevering vormen plekken (overlappende vakken). Wint de plek met de grootste herhaling: het hoogste aantal
    /// afleveringen van een familie in die plek. Gelijk: het langste vak, dan de vroegste start. Positie en duur
    /// (5–180 s) zoals F6.3.3 stap 5: overal in de aflevering. Binnen de plek blijven alle kandidaten intro, zodat een
    /// ingekorte variant meetelt; de rest wordt een terugkerend fragment (intern).
    /// </summary>
    private static List<Kandidaat> EenIntroPerAflevering(List<Kandidaat> kandidaten)
    {
        var uit = kandidaten.Where(c => c.Rol != Rol.Intro).ToList();
        foreach (var groep in kandidaten.Where(c => c.Rol == Rol.Intro).GroupBy(c => c.Aflevering))
        {
            var plekken = Clusters(groep.OrderBy(c => c.Van).ToList(), c => c.Van, c => c.Tot).ToList();
            var beste = plekken.OrderByDescending(p => p.Max(c => c.Leden)).ThenByDescending(p => p.Max(c => c.Tot - c.Van))
                .ThenBy(p => p.Min(c => c.Van)).First();
            uit.AddRange(groep.Select(c => beste.Contains(c) ? c : c with { Rol = Rol.Terugkerend }));
        }

        return uit;
    }
}
