using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;

/// <summary>
/// Referentie-audio-uitlijning (S-G4-40, B03-075): zoekt het menselijk bevestigde vak van een referentie-aflevering op zijn
/// afdrukwaarden terug in een andere aflevering, over de hele duur van die aflevering en los van de gedetecteerde families.
/// Puur rekenwerk op de featurecache: O(vak × aflevering) per afdrukpaar, het vak hooguit <see cref="MaxVak"/> seconden.
/// </summary>
internal static class ReferentieUitlijning
{
    /// <summary>
    /// Minimale overeenkomst: het aandeel niet-stille waarden van het vak dat past (Hamming ≤ 8 van 32 bits, met één waarde
    /// rasterspeling). Gekalibreerd op de ontwikkelset (F6.1.5, S-G4-40 deel 3): echte kopieën 0,88–1,00, plekken zonder het
    /// fragment hooguit 0,41 (een vak van 5 s); de drempel ligt midden in die kloof.
    /// </summary>
    public const double MinOvereenkomst = .65;

    /// <summary>
    /// Uniciteit: de beste niet-overlappende tweede plek mag hooguit dit deel van de beste halen, anders is de plek dubbelzinnig
    /// (gedeelde muziek, het fragment ook als inhoud) en wordt er niets doorgegeven. Ontwikkelset: tweede plek hooguit 0,32 × de beste.
    /// </summary>
    public const double MaxTweede = .5;

    /// <summary>Langste vak dat wordt uitgelijnd (de lengtegrens van een intro, F6.3.4); een langer vak wordt niet doorgegeven.</summary>
    public const double MaxVak = 180;

    private const int Hamming = 8;           // zelfde bitgrens als de engine (M7)
    private const int Speling = 1;           // het chromaprint-raster (0,124 s) valt per codering anders: buurwaarde telt mee
    private const double MinVak = 3;         // zoveel seconden niet-stille afdruk is nodig voor een uitspraak (F6.3.3 stap 3)

    /// <summary>
    /// Het best passende tijdvak in <paramref name="doel"/> voor <c>[van, tot]</c> (s) van <paramref name="bron"/>, met de
    /// overeenkomst (0–1) als zekerheid; null als het vak te kort of te lang is, geen plek <see cref="MinOvereenkomst"/> haalt
    /// of een tweede, niet-overlappende plek meer dan <see cref="MaxTweede"/> van de beste haalt.
    /// Elk afdrukpaar met minstens één gewone afdruk telt (snelheidsvarianten 25/23,976, zoals de engine).
    /// </summary>
    public static (double Van, double Tot, double Zekerheid)? Zoek(AudioAflevering bron, double van, double tot, AudioAflevering doel)
    {
        ArgumentNullException.ThrowIfNull(bron);
        ArgumentNullException.ThrowIfNull(doel);
        if (!(tot - van >= MinVak) || tot - van > MaxVak || van < 0)
        {
            return null;
        }

        var plekken = new List<(double Van, double Tot, double Zekerheid)>();
        foreach (var b in bron.Afdrukken)
        {
            foreach (var d in doel.Afdrukken)
            {
                if (b.Factor != 1 && d.Factor != 1)
                {
                    continue;
                }

                plekken.AddRange(Lijn(bron, b, van, tot, doel, d));
            }
        }

        if (plekken.Count == 0)
        {
            return null;
        }

        var beste = plekken.MaxBy(p => p.Zekerheid);
        var tweede = plekken.Where(p => p.Tot <= beste.Van || p.Van >= beste.Tot).Select(p => p.Zekerheid).DefaultIfEmpty(0).Max();
        return beste.Zekerheid >= MinOvereenkomst && tweede <= MaxTweede * beste.Zekerheid ? beste : null;
    }

    /// <summary>De beste plek en de beste plek die daar niet mee overlapt (voor de uniciteit), per afdrukpaar.</summary>
    private static IEnumerable<(double Van, double Tot, double Zekerheid)> Lijn(AudioAflevering bron, Afdruk b, double van, double tot, AudioAflevering doel, Afdruk d)
    {
        // Alleen waarden die geheel binnen het vak vallen: een waarde vat Venster waarden verder samen.
        var i0 = (int)Math.Ceiling(van / b.Factor / Chromaprint.Stap);
        var i1 = Math.Min(b.Waarden.Length, (int)Math.Floor(tot / b.Factor / Chromaprint.Stap) - Chromaprint.Venster + 1);
        var stilB = AudioDetectie.Masker(b, bron.Stilte);
        var telbaar = 0;
        for (var i = i0; i < i1; i++)
        {
            telbaar += stilB[i] ? 0 : 1;
        }

        if (telbaar * Chromaprint.Stap * b.Factor < MinVak || i1 - i0 > d.Waarden.Length)
        {
            yield break;
        }

        var stilD = AudioDetectie.Masker(d, doel.Stilte);
        var lengte = i1 - i0;
        var aantal = new int[d.Waarden.Length - lengte + 1];
        for (var j = 0; j < aantal.Length; j++)
        {
            for (var k = 0; k < lengte; k++)
            {
                aantal[j] += !stilB[i0 + k] && Past(b.Waarden[i0 + k], d.Waarden, stilD, j + k) ? 1 : 0;
            }
        }

        var besteJ = Array.IndexOf(aantal, aantal.Max()); // bij gelijke stand wint de vroegste plek
        var tweedeJ = -1;
        for (var j = 0; j < aantal.Length; j++)
        {
            if (Math.Abs(j - besteJ) >= lengte && (tweedeJ < 0 || aantal[j] > aantal[tweedeJ]))
            {
                tweedeJ = j;
            }
        }

        foreach (var j in tweedeJ < 0 ? [besteJ] : new[] { besteJ, tweedeJ })
        {
            if (aantal[j] == 0)
            {
                continue;
            }

            // Waarde i0 ligt op j; het vak begint (i0·Stap − van/factor) afdruktijd ervoor.
            var start = ((j * Chromaprint.Stap) - ((i0 * Chromaprint.Stap) - (van / b.Factor))) * d.Factor;
            var einde = start + ((tot - van) / b.Factor * d.Factor);
            yield return (Math.Max(0, start), Math.Min(doel.Duur, einde), Math.Round((double)aantal[j] / telbaar, 3));
        }
    }

    /// <summary>Past de waarde op plek <paramref name="j"/> of een directe buur (rasterspeling), stilte nooit.</summary>
    private static bool Past(uint waarde, uint[] doel, bool[] stil, int j)
    {
        for (var x = Math.Max(0, j - Speling); x <= Math.Min(doel.Length - 1, j + Speling); x++)
        {
            if (!stil[x] && BitOperations.PopCount(waarde ^ doel[x]) <= Hamming)
            {
                return true;
            }
        }

        return false;
    }
}
