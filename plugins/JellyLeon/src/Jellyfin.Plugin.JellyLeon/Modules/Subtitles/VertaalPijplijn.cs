using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Eén cue uit een SRT-bestand: de tijdregel letterlijk zoals in de bron, en de tekst (regels gescheiden door <c>\n</c>).</summary>
internal sealed record SrtCue(string Tijd, string Tekst);

/// <summary>Eén segment voor de vertaalmotor en de cues waar het bij hoort (een samengevoegde zin beslaat hooguit 3 cues).</summary>
internal sealed record VertaalSegment(string Id, string Tekst, IReadOnlyList<(int Cue, int Deel)> Plaatsen, IReadOnlyList<int> Gewichten, IReadOnlyList<string> Plaatshouders);

/// <summary>De voorbereide vertaling van één bestand: de cues met hun delen en de segmenten voor de motor.</summary>
internal sealed record VertaalPlan(IReadOnlyList<SrtCue> Cues, IReadOnlyList<VertaalPijplijn.CueOpbouw> Opbouw, IReadOnlyList<VertaalSegment> Segmenten);

/// <summary>De vertaalde SRT, met het aantal cues dat langer is dan 2 regels van 42 tekens (gemarkeerd, niet ingekort).</summary>
internal sealed record VertaalUitvoer(string Srt, int Cues, int TeLang);

/// <summary>Eén term uit de woordenlijst (F3.5.2 route 10): <c>niet_vertalen</c> houdt de bron, <c>vaste_vertaling</c> zet <see cref="Doel"/>.</summary>
internal sealed record WoordenlijstTerm(string Bron, string? Doel, string Modus, bool Hoofdletters)
{
    public JsonObject Json() => new() { ["source"] = Bron, ["target"] = Doel, ["mode"] = Modus, ["case_sensitive"] = Hoofdletters };
}

/// <summary>
/// De vertaalpijplijn van module Subtitles (B03-045, S-P5-104): lichte tekstverwerking in de plugin, zodat het geheim van de motor
/// nooit naar de werker gaat (ADR-0053). Stappen: SRT lezen (de tijdregels blijven letterlijk), opmaak en namen naar plaatshouders,
/// dialoogregels en SDH-delen als eigen segment, zinnen over hooguit 3 cues of 250 tekens samenvoegen, na de vertaling terugverdelen
/// over dezelfde cues, regels van hooguit 42 tekens op hooguit 2 regels (anders gemarkeerd als <c>te_lang</c>), en elke tekst die geen
/// eigen plaatshouder is als platte tekst neutraliseren (ook toegestane opmaak die de motor zelf toevoegt); een tijdregel in de vertaling
/// maakt het geheel ongeldig. Geen cue gaat verloren; een lege vertaling van een niet-lege cue maakt het
/// geheel ongeldig (null). Schrijft en leest geen bestanden.
/// </summary>
internal static partial class VertaalPijplijn
{
    /// <summary>Verandert bij elke wijziging van de pijplijn; zit in de idempotentiesleutel van een vertaling.</summary>
    public const string Versie = "p5-105.1";

    public const int MaxRegel = 42;

    public const int MaxRegels = 2;

    private const int MaxCuesPerZin = 3;

    private const int MaxZin = 250;

    /// <summary>Eén deel van een cue: een dialoogregel (met streepje), een SDH-regel of de gewone tekst.</summary>
    internal sealed record Deel(string Voorvoegsel, string Tekst, bool Sdh);

    /// <summary>Hoe een cue na de vertaling weer opgebouwd wordt: positie-override, geheel cursief en de delen.</summary>
    internal sealed record CueOpbouw(string Positie, bool Cursief, IReadOnlyList<Deel> Delen);

    [GeneratedRegex(@"^\s*\d{1,2}:\d{2}:\d{2}[,.]\d{1,3}\s*-->\s*\d{1,2}:\d{2}:\d{2}[,.]\d{1,3}", RegexOptions.CultureInvariant)]
    private static partial Regex TijdRegel();

    // De toegestane opmaak: i, b, u, font color en de positie {\an1}..{\an9}. Al het andere tussen < > of { } wordt platte tekst.
    [GeneratedRegex("""<(?:/?[ibu]|font color="#?[0-9A-Za-z]{1,20}"|/font)>|\{\\an[1-9]\}""", RegexOptions.CultureInvariant)]
    private static partial Regex Opmaak();

    [GeneratedRegex(@"⟦(\d{1,3})⟧", RegexOptions.CultureInvariant)]
    private static partial Regex Plaatshouder();

    [GeneratedRegex(@"^\s*\d{1,6}\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex CueNummer();

    // Een tijdregel waar dan ook in een vertaalde regel (K2): de motor mag geen cuestructuur injecteren.
    [GeneratedRegex(@"\d{1,2}:\d{2}:\d{2}[,.]\d{1,3}\s*-->", RegexOptions.CultureInvariant)]
    private static partial Regex TijdInTekst();

    [GeneratedRegex(@"^\{\\an[1-9]\}", RegexOptions.CultureInvariant)]
    private static partial Regex Positie();

    [GeneratedRegex(@"^\s*(?:\[[^\[\]]*\]|\([^()]*\))\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SdhRegel();

    /// <summary>
    /// Leest SRT (UTF-8, met of zonder BOM, CRLF of LF). Elke regel die op een tijdregel past start een nieuwe cue, ook zonder lege regel
    /// ervoor (K3); een nummerregel direct boven een tijdregel is het cuenummer. Overige tekst hoort bij de cue erboven, niets valt weg.
    /// Null zonder cues.
    /// </summary>
    public static IReadOnlyList<SrtCue>? Lees(string srt)
    {
        ArgumentNullException.ThrowIfNull(srt);
        var cues = new List<(string Tijd, List<string> Regels)>();
        var vooraf = new List<string>();
        var regels = srt.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = 0; i < regels.Length; i++)
        {
            var regel = regels[i].TrimEnd();
            var huidig = cues.Count > 0 ? cues[^1].Regels : vooraf;
            if (TijdRegel().IsMatch(regel))
            {
                if (i > 0 && huidig.Count > 0 && CueNummer().IsMatch(regels[i - 1]))
                {
                    huidig.RemoveAt(huidig.Count - 1);
                }

                cues.Add((regel.Trim(), []));
            }
            else if (regel.Trim().Length > 0)
            {
                huidig.Add(regel);
            }
        }

        return cues.Count == 0 ? null : cues.Select(c => new SrtCue(c.Tijd, string.Join('\n', c.Regels))).ToList();
    }

    /// <summary>Schrijft SRT met UTF-8-tekst, LF en doorlopende nummers; de tijdregels letterlijk.</summary>
    public static string Schrijf(IReadOnlyList<SrtCue> cues)
    {
        ArgumentNullException.ThrowIfNull(cues);
        var uit = new StringBuilder();
        for (var i = 0; i < cues.Count; i++)
        {
            uit.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append('\n').Append(cues[i].Tijd).Append('\n');
            if (cues[i].Tekst.Length > 0)
            {
                uit.Append(cues[i].Tekst).Append('\n');
            }

            uit.Append('\n');
        }

        return uit.ToString();
    }

    /// <summary>De sleutel van een bronsegment in het vertaalgeheugen (exacte overeenkomst van de bronzin, met de plaatshouders).</summary>
    public static string GeheugenSleutel(string bron, string doelTaal) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(doelTaal + "\n" + bron)));

    /// <summary>
    /// Maakt plaatshouders, delen en segmenten. <paramref name="namen"/> worden niet vertaald (hele woorden, hoofdlettergevoelig); de
    /// <paramref name="termen"/> uit de woordenlijst worden plaatshouders met de bron (<c>niet_vertalen</c>) of de vaste vertaling.
    /// </summary>
    public static VertaalPlan Plan(IReadOnlyList<SrtCue> cues, IReadOnlyCollection<string>? namen = null, IReadOnlyList<WoordenlijstTerm>? termen = null)
    {
        ArgumentNullException.ThrowIfNull(cues);
        var namenLijst = (namen ?? []).Where(n => n.Trim().Length >= 2).Select(n => n.Trim()).Distinct(StringComparer.Ordinal)
            .Select(n => new WoordenlijstTerm(n, null, "niet_vertalen", true))
            .Concat(termen ?? []).Where(t => t.Bron.Length >= 2).OrderByDescending(n => n.Bron.Length).ToList();
        var opbouw = cues.Select(c => Ontleed(c.Tekst)).ToList();
        var segmenten = new List<VertaalSegment>();

        for (var i = 0; i < opbouw.Count; i++)
        {
            var delen = opbouw[i].Delen;
            if (delen.Count == 1 && !delen[0].Sdh && delen[0].Voorvoegsel.Length == 0 && delen[0].Tekst.Length > 0)
            {
                // Zinssamenvoeging: alleen gewone cues van één deel, hooguit 3 cues of 250 tekens.
                var groep = new List<int> { i };
                var lengte = delen[0].Tekst.Length;
                while (groep.Count < MaxCuesPerZin && i + 1 < opbouw.Count && !Afgesloten(opbouw[i].Delen[0].Tekst)
                    && opbouw[i + 1].Delen is [{ Sdh: false, Voorvoegsel.Length: 0 } volgende] && Vervolg(volgende.Tekst)
                    && opbouw[i + 1].Cursief == opbouw[groep[0]].Cursief && lengte + volgende.Tekst.Length + 1 <= MaxZin)
                {
                    i++;
                    groep.Add(i);
                    lengte += volgende.Tekst.Length + 1;
                }

                segmenten.Add(Segment(segmenten.Count, groep.Select(c => (c, 0)).ToList(), groep.Select(c => opbouw[c].Delen[0].Tekst).ToList(), namenLijst));
                continue;
            }

            for (var d = 0; d < delen.Count; d++)
            {
                if (delen[d].Tekst.Length > 0)
                {
                    segmenten.Add(Segment(segmenten.Count, [(i, d)], [delen[d].Tekst], namenLijst));
                }
            }
        }

        return new VertaalPlan(cues, opbouw, segmenten);
    }

    /// <summary>
    /// Bouwt de vertaalde SRT uit de vertaalde segmenten (ID naar tekst). Null als een segment ontbreekt, een niet-lege cue leeg zou
    /// worden of het aantal cues verandert. Tijdcodes blijven letterlijk; tekst die geen eigen plaatshouder is wordt platte tekst.
    /// </summary>
    public static VertaalUitvoer? Bouw(VertaalPlan plan, IReadOnlyDictionary<string, string> vertaald)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(vertaald);
        var delen = plan.Opbouw.Select(o => o.Delen.Select(d => d.Tekst.Length == 0 ? string.Empty : (string?)null).ToArray()).ToList();
        foreach (var segment in plan.Segmenten)
        {
            if (!vertaald.TryGetValue(segment.Id, out var tekst))
            {
                return null;
            }

            if (TijdInTekst().IsMatch(tekst))
            {
                // K2: een tijdregel in de vertaling wordt geweigerd (geen extra cue met een vrije tijdcode).
                return null;
            }

            // K1: ook toegestane opmaak uit het motorantwoord wordt platte tekst; alleen de eigen plaatshouders worden weer opmaak.
            var schoon = HerstelPlaatshouders(Plat(Ruimte(tekst)), segment.Plaatshouders);

            var stukken = Verdeel(schoon, segment.Gewichten);
            if (stukken is null)
            {
                return null;
            }

            for (var k = 0; k < segment.Plaatsen.Count; k++)
            {
                delen[segment.Plaatsen[k].Cue][segment.Plaatsen[k].Deel] = stukken[k];
            }
        }

        var uit = new List<SrtCue>(plan.Cues.Count);
        var teLang = 0;
        for (var i = 0; i < plan.Cues.Count; i++)
        {
            var opbouw = plan.Opbouw[i];
            // Elke niet-lege brondeel heeft een niet-lege vertaling; anders is het geheel ongeldig (geen tekstverlies, niets gepubliceerd).
            if (delen[i].Where((d, n) => d is null || (Zichtbaar(opbouw.Delen[n].Tekst).Length > 0 && Zichtbaar(d).Length == 0)).Any())
            {
                return null;
            }

            var regels = new List<string>();
            for (var d = 0; d < opbouw.Delen.Count; d++)
            {
                var tekst = delen[i][d]!;
                regels.AddRange(Breek(opbouw.Delen[d].Voorvoegsel + tekst));
            }

            regels.RemoveAll(r => r.Length == 0);
            if (regels.Count > MaxRegels || regels.Any(r => Zichtbaar(r).Length > MaxRegel))
            {
                teLang++;
            }

            var inhoud = string.Join('\n', regels);
            if (opbouw.Cursief && inhoud.Length > 0)
            {
                inhoud = "<i>" + inhoud + "</i>";
            }

            uit.Add(new SrtCue(plan.Cues[i].Tijd, opbouw.Positie + inhoud));
        }

        return uit.Count == plan.Cues.Count ? new VertaalUitvoer(Schrijf(uit), uit.Count, teLang) : null;
    }

    /// <summary>De tekst zonder opmaak, zoals de kijker hem ziet (voor de regellengte en de controle op lege cues).</summary>
    public static string Zichtbaar(string tekst) => Opmaak().Replace(tekst ?? string.Empty, string.Empty).Replace("\n", " ", StringComparison.Ordinal).Trim();

    /// <summary>Al wat geen toegestane opmaak is wordt platte tekst: <c>&lt;</c>, <c>&gt;</c>, <c>{</c> en <c>}</c> naar gelijkende tekens.</summary>
    internal static string Neutraliseer(string tekst)
    {
        var uit = new StringBuilder(tekst.Length);
        var vorige = 0;
        foreach (Match m in Opmaak().Matches(tekst))
        {
            uit.Append(Plat(tekst.AsSpan(vorige, m.Index - vorige))).Append(m.Value);
            vorige = m.Index + m.Length;
        }

        return uit.Append(Plat(tekst.AsSpan(vorige))).ToString();
    }

    private static string Plat(ReadOnlySpan<char> tekst)
    {
        var uit = new StringBuilder(tekst.Length);
        foreach (var c in tekst)
        {
            uit.Append(c switch { '<' => '‹', '>' => '›', '{' => '⦃', '}' => '⦄', _ => c });
        }

        return uit.ToString();
    }

    private static string Ruimte(string tekst) => string.Join(' ', tekst.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Splitst een cue in positie, geheel-cursief en delen (dialoogregels met streepje en SDH-regels apart).</summary>
    private static CueOpbouw Ontleed(string tekst)
    {
        // Een letterlijke ⟦ of ⟧ in de bron mag nooit voor een eigen plaatshouder doorgaan.
        var rest = Neutraliseer(tekst.Replace('⟦', '[').Replace('⟧', ']'));
        var positie = Positie().Match(rest) is { Success: true } p ? p.Value : string.Empty;
        rest = rest[positie.Length..].Trim();
        var cursief = rest.StartsWith("<i>", StringComparison.Ordinal) && rest.EndsWith("</i>", StringComparison.Ordinal)
            && rest.IndexOf("<i>", 3, StringComparison.Ordinal) < 0 && rest.IndexOf("</i>", StringComparison.Ordinal) == rest.Length - 4;
        if (cursief)
        {
            rest = rest[3..^4].Trim();
        }

        var regels = rest.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var dialoog = regels.Length >= 2 && regels.All(r => r.StartsWith('-'));
        var sdh = regels.Any(r => SdhRegel().IsMatch(Zichtbaar(r)));
        if (!dialoog && !sdh)
        {
            return new CueOpbouw(positie, cursief, [new Deel(string.Empty, string.Join(' ', regels), false)]);
        }

        var delen = new List<Deel>();
        var gewoon = new List<string>();
        foreach (var regel in regels)
        {
            if (SdhRegel().IsMatch(Zichtbaar(regel)) || dialoog)
            {
                if (gewoon.Count > 0)
                {
                    delen.Add(new Deel(string.Empty, string.Join(' ', gewoon), false));
                    gewoon.Clear();
                }

                var streep = dialoog ? regel[..(regel.Length - regel[1..].TrimStart().Length)] : string.Empty;
                delen.Add(new Deel(streep, regel[streep.Length..].Trim(), SdhRegel().IsMatch(Zichtbaar(regel[streep.Length..]))));
            }
            else
            {
                gewoon.Add(regel);
            }
        }

        if (gewoon.Count > 0)
        {
            delen.Add(new Deel(string.Empty, string.Join(' ', gewoon), false));
        }

        return new CueOpbouw(positie, cursief, delen);
    }

    /// <summary>Eén segment: opmaak, muzieknoten en namen naar plaatshouders <c>⟦n⟧</c> (per segment genummerd).</summary>
    private static VertaalSegment Segment(int nummer, List<(int, int)> plaatsen, List<string> teksten, List<WoordenlijstTerm> namen)
    {
        var houders = new List<string>();
        string Bescherm(string tekst)
        {
            tekst = Opmaak().Replace(tekst, m => Houder(m.Value));
            for (var plek = tekst.IndexOf('♪', StringComparison.Ordinal); plek >= 0; plek = tekst.IndexOf('♪', StringComparison.Ordinal))
            {
                tekst = tekst[..plek] + Houder("♪") + tekst[(plek + 1)..];
            }
            foreach (var naam in namen)
            {
                var opties = RegexOptions.CultureInvariant | (naam.Hoofdletters ? RegexOptions.None : RegexOptions.IgnoreCase);
                tekst = Regex.Replace(tekst, @"(?<![\p{L}\p{N}⟦])" + Regex.Escape(Neutraliseer(naam.Bron)) + @"(?![\p{L}\p{N}⟧])",
                    m => Houder(naam.Modus == "vaste_vertaling" && naam.Doel is { } doel ? Neutraliseer(doel) : m.Value), opties, TimeSpan.FromSeconds(1));
            }

            return tekst;
        }

        string Houder(string waarde)
        {
            houders.Add(waarde);
            return "⟦" + houders.Count.ToString(CultureInfo.InvariantCulture) + "⟧";
        }

        var beschermd = teksten.Select(Bescherm).ToList();
        return new VertaalSegment("s" + nummer.ToString(CultureInfo.InvariantCulture), string.Join(' ', beschermd), plaatsen,
            beschermd.Select(t => Math.Max(1, t.Length)).ToList(), houders);
    }

    /// <summary>
    /// Zet de plaatshouders terug. Een plaatshouder die de motor wegliet komt achteraan (niets gaat verloren); een onbekende of een
    /// tweede kopie valt weg (de motor mag geen opmaak of naam bijmaken).
    /// </summary>
    private static string HerstelPlaatshouders(string tekst, IReadOnlyList<string> houders)
    {
        var gezien = new HashSet<int>();
        var uit = Plaatshouder().Replace(tekst, m =>
        {
            var n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return n >= 1 && n <= houders.Count && gezien.Add(n) ? houders[n - 1] : string.Empty;
        });
        var ontbrekend = Enumerable.Range(1, houders.Count).Where(n => !gezien.Contains(n)).Select(n => houders[n - 1]).ToList();
        uit = ontbrekend.Count == 0 ? uit : uit.TrimEnd() + " " + string.Join(' ', ontbrekend);
        return Ruimte(uit.Replace("⟦", "[", StringComparison.Ordinal).Replace("⟧", "]", StringComparison.Ordinal));
    }

    /// <summary>Verdeelt een vertaalde zin over de cues naar de verhouding van de bronlengte, op woordgrenzen; null als een cue leeg zou blijven.</summary>
    internal static IReadOnlyList<string>? Verdeel(string tekst, IReadOnlyList<int> gewichten)
    {
        if (gewichten.Count == 1)
        {
            return [tekst];
        }

        var woorden = tekst.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (woorden.Length < gewichten.Count)
        {
            return null;
        }

        var totaal = (double)gewichten.Sum();
        var lengte = (double)woorden.Sum(w => w.Length + 1);
        var uit = new List<string>(gewichten.Count);
        var w = 0;
        var gedaan = 0.0;
        var doel = 0.0;
        for (var c = 0; c < gewichten.Count; c++)
        {
            doel += gewichten[c] / totaal * lengte;
            var stuk = new List<string>();
            var resterendeCues = gewichten.Count - c - 1;
            while (w < woorden.Length - resterendeCues && (stuk.Count == 0 || c == gewichten.Count - 1 || gedaan + ((woorden[w].Length + 1) / 2.0) <= doel))
            {
                gedaan += woorden[w].Length + 1;
                stuk.Add(woorden[w++]);
            }

            uit.Add(string.Join(' ', stuk));
        }

        return uit;
    }

    /// <summary>Breekt een deel in hooguit 2 evenwichtige regels van hooguit 42 zichtbare tekens; past dat niet, dan blijft alle tekst staan (gemarkeerd).</summary>
    internal static IReadOnlyList<string> Breek(string tekst)
    {
        if (Zichtbaar(tekst).Length <= MaxRegel)
        {
            return [tekst];
        }

        var woorden = tekst.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var beste = (Breuk: 1, Langste: int.MaxValue);
        for (var b = 1; b < woorden.Length; b++)
        {
            var langste = Math.Max(Zichtbaar(string.Join(' ', woorden[..b])).Length, Zichtbaar(string.Join(' ', woorden[b..])).Length);
            if (langste < beste.Langste)
            {
                beste = (b, langste);
            }
        }

        return woorden.Length < 2 ? [tekst] : [string.Join(' ', woorden[..beste.Breuk]), string.Join(' ', woorden[beste.Breuk..])];
    }

    private static bool Afgesloten(string tekst)
    {
        var zichtbaar = Zichtbaar(tekst).TrimEnd('"', '\'', '”', '’', ' ');
        return zichtbaar.Length == 0 || ".!?…♪:".Contains(zichtbaar[^1], StringComparison.Ordinal);
    }

    private static bool Vervolg(string tekst)
    {
        var zichtbaar = Zichtbaar(tekst);
        return zichtbaar.StartsWith("...", StringComparison.Ordinal) || zichtbaar.StartsWith('…') || (zichtbaar.Length > 0 && char.IsLower(zichtbaar[0]));
    }
}
