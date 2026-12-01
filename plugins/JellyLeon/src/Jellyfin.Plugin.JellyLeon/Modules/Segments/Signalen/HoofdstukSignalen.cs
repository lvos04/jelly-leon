using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Jellyfin.Database.Implementations.Enums;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;

/// <summary>
/// Hoofdstuknamen als signaal (B03-074, F6.3.3 stap 1): patronen in het Nederlands, Engels en Japans in Latijns schrift.
/// Een dummynaam ("Hoofdstuk 3", "Chapter 03", alleen een nummer of een tijd) en een naam zonder bekend patroon geven niets.
/// Alleen de naam telt; de tijden komen uit de hoofdstukken zelf.
/// </summary>
internal static class HoofdstukSignalen
{
    private const RegexOptions Opties = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    private const int MaxNaam = 120;

    private static readonly Regex _dummy = new(
        @"^(?:(?:chapter|chapitre|capitulo|capítulo|hoofdstuk|kapitel|kapittel|scene|scène|scena|escena|part|deel|track|title|titel|episode|aflevering|section|sectie)\s*[-_#.:]?\s*\d+|\d+|\d{1,2}:\d{2}(?::\d{2})?|untitled|unknown|onbekend|chapter|hoofdstuk)$", Opties);

    // Een cijfer of nummer achteraan ("OP 2", "Intro 1") hoort bij de naam; de rest van de naam blijft exact.
    private static readonly Regex _nummer = new(@"[\s\-_#.:]*(?:\d{1,2}|ii|iii|iv)$", Opties);

    private static readonly Regex _recap = new(
        @"^(?:previously(?:\s+on\b.*)?|recap|the story so far|last time(?:\s+on\b.*)?|eerder(?:\s+in\b.*)?|samenvatting|wat voorafging|vorige keer|in de vorige aflevering|voorgaande|zuvor(?:\s+bei\b.*)?|bisher(?:\s+bei\b.*)?|précédemment|precedemment|anteriormente|resumen|zenkai(?:\s+no)?\s+arasuji|zenkai\s+made\s+no\s+arasuji|arasuji)$", Opties);

    private static readonly Regex _preview = new(
        @"^(?:next\s+time(?:\s+on\b.*)?|next\s+on\b.*|coming\s+up(?:\s+next)?|preview|volgende\s+keer(?:\s+.*)?|volgende\s+week|volgende\s+aflevering|vooruitblik|nächstes\s+mal|la\s+prochaine\s+fois|à\s+suivre|a\s+suivre|próximamente|proximamente|yokoku)$", Opties);

    private static readonly Regex _intro = new(
        @"^(?:intro(?:duction)?|introductie|opening(?:\s+credits|\s+titles|\s+sequence|\s+theme)?|title\s+sequence|main\s+titles|theme(?:\s+song)?|titelmuziek|titelsong|openingsleader|opu(?:n)?ingu|op)$", Opties);

    private static readonly Regex _outro = new(
        @"^(?:credits|end\s+credits|closing\s+credits|ending(?:\s+credits|\s+sequence)?|outro|aftiteling|eindtitels|eindgeneriek|slotcredits|closing(?:\s+theme)?|endingu|ed)$", Opties);

    /// <summary>Het type dat een hoofdstuknaam aanwijst, of null bij een dummy-, genummerde of onbekende naam.</summary>
    public static MediaSegmentType? Type(string? naam)
    {
        if (string.IsNullOrWhiteSpace(naam))
        {
            return null;
        }

        var schoon = Regex.Replace(naam.Normalize(System.Text.NormalizationForm.FormC).Trim().Trim('[', ']', '(', ')', '"', '\''), @"\s+", " ",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        if (schoon.Length is 0 or > MaxNaam || _dummy.IsMatch(schoon))
        {
            return null;
        }

        var stam = _nummer.Replace(schoon, string.Empty);
        foreach (var kandidaat in new[] { schoon, stam })
        {
            if (kandidaat.Length > 0)
            {
                // De volgorde telt: "opening credits" is intro, "credits" alleen is outro.
                if (_recap.IsMatch(kandidaat))
                {
                    return MediaSegmentType.Recap;
                }

                if (_preview.IsMatch(kandidaat))
                {
                    return MediaSegmentType.Preview;
                }

                if (_intro.IsMatch(kandidaat))
                {
                    return MediaSegmentType.Intro;
                }

                if (_outro.IsMatch(kandidaat))
                {
                    return MediaSegmentType.Outro;
                }
            }
        }

        return null;
    }
}
