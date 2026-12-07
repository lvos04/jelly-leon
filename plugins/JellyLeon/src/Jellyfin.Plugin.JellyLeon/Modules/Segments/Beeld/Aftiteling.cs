using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Beeld;

/// <summary>
/// Eén beeld uit de beeldpas: tijd in seconden en klasse (A = aftiteling op een kaart, T = tekst over beeld, Z = zwart of lege kaart,
/// I = overig).
/// </summary>
internal readonly record struct Beeldmonster(double Tijd, char Klasse);

/// <summary>De kenmerken van de beeldpas van één item (staart vanaf <see cref="Van"/>).</summary>
internal sealed record Beeldinvoer(double Van, Beeldmonster[] Beelden, (double Van, double Tot)[] Vensters, double[] Wissels)
{
    /// <summary>Leest de cache-invoer van <c>jl_werker.beeldpas</c>; null bij een onbruikbare vorm (dan geen Outro).</summary>
    public static Beeldinvoer? Lees(JsonObject? kenmerken)
    {
        try
        {
            if (kenmerken?["van_s"]?.GetValue<double>() is not double van || kenmerken["beelden"] is not JsonArray beelden
                || kenmerken["vensters"] is not JsonArray vensters || kenmerken["scenewissels"] is not JsonArray wissels)
            {
                return null;
            }

            var monsters = beelden.Select(b => new Beeldmonster(b![0]!.GetValue<double>(), b[1]!.GetValue<string>() switch
            {
                "A" => 'A', "T" => 'T', "Z" => 'Z', "I" => 'I', _ => throw new FormatException(),
            })).OrderBy(b => b.Tijd).ToArray();
            return new Beeldinvoer(van, monsters, vensters.Select(v => (v![0]!.GetValue<double>(), v[1]!.GetValue<double>())).ToArray(),
                wissels.Select(w => w![0]!.GetValue<double>()).Order().ToArray());
        }
        catch (Exception fout) when (fout is InvalidOperationException or FormatException or NullReferenceException
            or ArgumentOutOfRangeException or JsonException)
        {
            return null;
        }
    }
}

/// <summary>Een Outro en de beschermde intervallen erna (seconden).</summary>
internal sealed record Aftitelinguitkomst(IReadOnlyList<(double Van, double Tot)> Outros, IReadOnlyList<(double Van, double Tot)> Beschermd);

/// <summary>
/// Aftitelingdetectie en post-credit-bescherming van F6 (S-G2-44, BOUWPLAN F6.3.4; ADR-0022). Puur rekenwerk op de beeldpas.
/// Per aftitelingblok één Outro; een scène na of tussen blokken valt in geen segment en eindigt de Outro minstens
/// <c>PostCreditGuardSeconds</c> ervoor. Alles wat niet zeker zwart is na een Outro is beschermd. Bij twijfel (split screen,
/// beeld buiten de vensters) geen Outro over het onzekere deel. De regels zijn vóór de meting op de ontwikkelset vastgelegd.
/// </summary>
internal static class Aftiteling
{
    public const double PostCreditGuardSeconds = 2.0;
    public const double OutroEofGuardSeconds = 1.0;
    public const double BoundaryInwardMarginSeconds = 0.5;
    public const double MinOutro = 10;
    public const double TekstGat = 2.0;       // overig beeld tussen twee T-beelden, zelfde als de werker (ADR-0022, besluit 2026-11-30)
    private const double Stap = 0.5;          // 2 fps in stap 4b
    private const double ZwartGat = 2.5;      // zwart tussen twee aftitelingbeelden (paginawissel), zelfde als de werker
    private const double EofNabij = 1.5;      // een laatste monster binnen zoveel seconden van het einde telt als "tot het einde gezien"

    /// <summary>De staart die de beeldpas leest: laatste min(15 %, 12 min), films 15 min (F6.3.5); op 1 ms.</summary>
    public static double Staart(double duur, bool film) =>
        Math.Round(Math.Max(0, duur - (film ? 900 : Math.Min(.15 * duur, 720))), 3);

    public static Aftitelinguitkomst Detecteer(Beeldinvoer invoer, double duur, double guard = PostCreditGuardSeconds, double eofGuard = OutroEofGuardSeconds)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        var b = invoer.Beelden;
        var outros = new List<(double Van, double Tot)>();
        var i = 0;
        while (i < b.Length)
        {
            if (b[i].Klasse is not ('A' or 'T'))
            {
                i++;
                continue;
            }

            // Blok: aftitelingbeelden (A, T), met kort zwart ertussen, zonder gat in de bemonstering. Overig beeld hoort er alleen bij
            // tot TekstGat tussen twee T-beelden (tekst over beeld waarin één meting een regel mist); anders breekt het het blok.
            var eerste = i;
            var laatste = i;
            var overI = false;
            for (var j = i + 1; j < b.Length && Aansluitend(b[j - 1], b[j]); j++)
            {
                var klasse = b[j].Klasse;
                if (klasse == 'Z')
                {
                    continue;
                }

                var gat = b[j].Tijd - b[laatste].Tijd;
                var tekstgat = b[laatste].Klasse == 'T' && gat <= TekstGat;
                if (klasse == 'I')
                {
                    if (!tekstgat)
                    {
                        break;
                    }

                    overI = true;
                    continue;
                }

                if (overI ? !(klasse == 'T' && tekstgat) : gat > ZwartGat)
                {
                    break;
                }

                laatste = j;
                overI = false;
            }

            var start = eerste > 0 && Aansluitend(b[eerste - 1], b[eerste]) && Wissel(invoer, b[eerste - 1].Tijd, b[eerste].Tijd) is double w
                ? w : b[eerste].Tijd + BoundaryInwardMarginSeconds;
            var einde = Einde(invoer, laatste, duur, guard, eofGuard);
            start = Math.Ceiling(start * 100) / 100;
            einde = Math.Floor(Math.Min(einde, duur - eofGuard) * 100) / 100;
            if (einde - start >= MinOutro)
            {
                outros.Add((start, einde));
            }

            i = laatste + 1;
        }

        return new Aftitelinguitkomst(outros, Beschermd(invoer, outros, duur));
    }

    private static bool Aansluitend(Beeldmonster a, Beeldmonster b) => b.Tijd - a.Tijd <= Stap + .01;

    private static double? Wissel(Beeldinvoer invoer, double na, double tot)
    {
        foreach (var w in invoer.Wissels)
        {
            if (w > na && w <= tot)
            {
                return w;
            }
        }

        return null;
    }

    /// <summary>
    /// Het eind van de Outro na het laatste aftitelingbeeld <paramref name="laatste"/>: het aftitelingeinde, maar nooit later
    /// dan het vroegst mogelijke begin van niet-zwart beeld min de marge. Zwart tot het einde: tot het einde (EOF-marge).
    /// </summary>
    private static double Einde(Beeldinvoer invoer, int laatste, double duur, double guard, double eofGuard)
    {
        var b = invoer.Beelden;
        var e = b[laatste].Tijd;
        var volgend = laatste + 1 < b.Length && Aansluitend(b[laatste], b[laatste + 1]) ? laatste + 1 : -1;
        if (volgend < 0)
        {
            // Geen beeld meer bemonsterd: alleen bij het bestandseinde zeker, anders twijfel.
            return e >= duur - EofNabij ? duur - eofGuard : e - guard;
        }

        var aftitelingEinde = Wissel(invoer, e, b[volgend].Tijd) ?? e;
        var k = volgend;
        while (k < b.Length && b[k].Klasse == 'Z')
        {
            if (k + 1 >= b.Length || !Aansluitend(b[k], b[k + 1]))
            {
                // Alleen zwart tot het eind van het venster: tot het bestandseinde gezien, of twijfel daarna.
                return b[k].Tijd >= duur - EofNabij ? duur - eofGuard : Math.Min(aftitelingEinde, b[k].Tijd + Stap - guard);
            }

            k++;
        }

        // Er volgt beeld dat geen zwart is: het begint ten vroegste bij de scènewissel ervoor, of direct na het vorige monster.
        var scene = Wissel(invoer, b[k - 1].Tijd, b[k].Tijd) ?? b[k - 1].Tijd;
        return Math.Min(aftitelingEinde, scene - guard);
    }

    /// <summary>
    /// Beschermd: na elke Outro tot de volgende Outro of het einde, tenzij dat stuk volledig bemonsterd en helemaal zwart is.
    /// </summary>
    private static List<(double Van, double Tot)> Beschermd(Beeldinvoer invoer, List<(double Van, double Tot)> outros, double duur)
    {
        var uit = new List<(double Van, double Tot)>();
        for (var n = 0; n < outros.Count; n++)
        {
            var van = outros[n].Tot;
            var tot = n + 1 < outros.Count ? outros[n + 1].Van : duur;
            if (tot - van <= 0)
            {
                continue;
            }

            var gezien = invoer.Vensters.Any(v => v.Van <= van && v.Tot >= Math.Min(tot, duur - EofNabij));
            var beeld = invoer.Beelden.Any(m => m.Tijd > van && m.Tijd < tot && m.Klasse != 'Z');
            if (beeld || !gezien)
            {
                uit.Add((van, tot));
            }
        }

        return uit;
    }
}
