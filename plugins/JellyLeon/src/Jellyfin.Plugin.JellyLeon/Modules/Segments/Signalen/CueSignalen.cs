using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;

/// <summary>Eén ondertitelcue in seconden.</summary>
internal readonly record struct Cue(double Van, double Tot, string Stijl, string Tekst);

/// <summary>Een ondertitelspoor met zijn stabiele sleutel (ingebed: <c>emb:</c>, extern: <c>ext:</c> met pad-hash).</summary>
internal sealed record CueSpoor(string Sleutel, string? Taal, bool Extern, IReadOnlyList<Cue> Cues);

internal enum BewijsSoort
{
    RecapZin,
    PreviewZin,
    Muziek,
    OpStijl,
    EdStijl,
    Aftiteling,
}

/// <summary>Een stuk ondertitelbewijs. Altijd zwak: ondertitels kunnen verschoven zijn en bepalen nooit zelf een grens.</summary>
internal readonly record struct CueBewijs(BewijsSoort Soort, double Van, double Tot);

/// <summary>
/// Ondertitelcues als signaal (B03-074, F6.3.3 stap 1): recapzinnen, ♪-dichtheid, ASS-stijlnamen OP en ED en aftitelingcues.
/// Leest alleen de cues uit de featurecache van de bestandspas (S-G1-34) en, als reserve, een extern .srt-bestand
/// (alleen lezen, begrensd, nooit een tool). Een machinevertaling van F3 telt nooit mee.
/// </summary>
internal static class CueSignalen
{
    public const int MaxSporen = 16;
    public const int MaxCues = 20_000;
    public const int MaxTekst = 500;
    public const long MaxSrtBytes = 2L * 1024 * 1024;

    private const RegexOptions Opties = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    private static readonly Regex _recap = new(
        @"previously\s+on\b|last\s+time\s+on\b|eerder\s+in\b|wat\s+voorafging|in\s+de\s+vorige\s+aflevering|vorige\s+keer\s+in\b|zuvor\s+bei\b|bisher\s+bei\b|précédemment|precedemment|anteriormente|en\s+los\s+capítulos\s+anteriores", Opties);

    private static readonly Regex _preview = new(
        @"next\s+time\s+on\b|coming\s+up\s+next|volgende\s+keer\s+in\b|volgende\s+week\s+in\b|nächstes\s+mal\b|la\s+prochaine\s+fois|próximamente|proximamente", Opties);

    private static readonly Regex _aftiteling = new(
        @"regie\b|directed\s+by|geschreven\s+door|written\s+by|produced\s+by|executive\s+producer|muziek\s+van|music\s+by|met\s+in\s+de\s+hoofdrollen|starring|ondertiteling\s+door|subtitles?\s+by|vertaling\s+door|translated\s+by", Opties);

    private static readonly Regex _stijl = new(@"^(?<soort>op|opening|ed|ending)(?:[ _\-.]?\d{1,2})?(?:[ _\-.][a-z]{2,8})?$", Opties);

    private static readonly Regex _etiket = new(@"<[^>]{0,40}>|\{[^}]{0,200}\}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex _tijd = new(
        @"^\s*(?<u>\d{1,3}):(?<m>\d{2}):(?<s>\d{2})[,.](?<ms>\d{1,3})\s*-->\s*(?<u2>\d{1,3}):(?<m2>\d{2}):(?<s2>\d{2})[,.](?<ms2>\d{1,3})", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>
    /// Leest de cuesporen uit de kenmerken. Een spoor zonder sleutel of zonder een expliciete vlag <c>machinevertaling</c>
    /// (een cache van vóór versie 3) telt niet: liever geen bewijs dan een machinevertaling als bewijs.
    /// </summary>
    public static IReadOnlyList<CueSpoor> Sporen(JsonObject? kenmerken, double duur)
    {
        var uit = new List<CueSpoor>();
        if (kenmerken?["cues"] is not JsonArray sporen || !double.IsFinite(duur) || duur <= 0)
        {
            return uit;
        }

        foreach (var spoor in sporen.OfType<JsonObject>().Take(MaxSporen))
        {
            if (Tekst(spoor["spoorsleutel"]) is not { Length: > 0 } sleutel || spoor["machinevertaling"]?.GetValueKind() != JsonValueKind.False
                || spoor["cues"] is not JsonArray lijst)
            {
                continue;
            }

            var cues = new List<Cue>();
            foreach (var rij in lijst.OfType<JsonArray>().Take(MaxCues))
            {
                if (rij.Count == 4 && Getal(rij[0]) is { } van && Getal(rij[1]) is { } tot && Tekst(rij[2]) is { } stijl && Tekst(rij[3]) is { } tekst
                    && Geldig(van, tot, duur))
                {
                    cues.Add(new Cue(van, tot, stijl, Kort(tekst)));
                }
            }

            uit.Add(new CueSpoor(sleutel, Tekst(spoor["taal"]), false, cues));
        }

        return uit;
    }

    /// <summary>
    /// Leest een extern SRT-bestand (alleen lezen, hoogstens <see cref="MaxSrtBytes"/>, geen koppeling). Een onleesbaar of
    /// misvormd bestand geeft geen spoor en nooit een fout; een machinevertaling van F3 (de eigen bestandsmarkering) ook niet.
    /// </summary>
    public static CueSpoor? LeesExtern(string pad, string? taal, double duur)
    {
        try
        {
            var bestand = new FileInfo(pad);
            if (!bestand.Exists || bestand.LinkTarget is not null || bestand.Length > MaxSrtBytes
                || !string.Equals(bestand.Extension, ".srt", StringComparison.OrdinalIgnoreCase)
                || bestand.Name.Contains(".Machinevertaling.", StringComparison.Ordinal) || !double.IsFinite(duur) || duur <= 0)
            {
                return null;
            }

            using var stroom = bestand.OpenRead();
            using var lezer = new StreamReader(stroom, new UTF8Encoding(false), true);
            var buffer = new char[(int)bestand.Length];
            var gelezen = lezer.ReadBlock(buffer, 0, buffer.Length);
            var cues = LeesSrt(new string(buffer, 0, gelezen), duur);
            return new CueSpoor(Core.Media.StreamKey.Extern(pad, bestand.Length, bestand.LastWriteTimeUtc), taal, true, cues);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Een SRT-tekst als cues. Een blok dat niet te lezen is wordt overgeslagen; de rest blijft.</summary>
    public static IReadOnlyList<Cue> LeesSrt(string tekst, double duur)
    {
        var cues = new List<Cue>();
        var regels = tekst.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = 0; i < regels.Length && cues.Count < MaxCues; i++)
        {
            var m = _tijd.Match(regels[i]);
            if (!m.Success)
            {
                continue;
            }

            var van = Seconden(m, "u", "m", "s", "ms");
            var tot = Seconden(m, "u2", "m2", "s2", "ms2");
            var inhoud = new StringBuilder();
            while (++i < regels.Length && regels[i].Trim().Length > 0)
            {
                inhoud.Append(inhoud.Length > 0 ? "\n" : string.Empty).Append(regels[i].Trim());
            }

            if (Geldig(van, tot, duur))
            {
                cues.Add(new Cue(van, tot, string.Empty, Kort(_etiket.Replace(inhoud.ToString(), string.Empty))));
            }
        }

        return cues;
    }

    /// <summary>
    /// De cuebron: nooit een machinevertaling of leeg spoor; een ingebed spoor gaat voor een extern spoor (een extra extern
    /// bestand verandert de keuze dus niet); dan de taal van de gekozen audio; dan de sleutel.
    /// </summary>
    public static CueSpoor? KiesBron(IEnumerable<CueSpoor> sporen, string? audiotaal) => sporen.Where(s => s.Cues.Count > 0)
        .OrderBy(s => s.Extern)
        .ThenBy(s => !SoortGelijk(s.Taal, audiotaal))
        .ThenBy(s => s.Sleutel, StringComparer.Ordinal)
        .FirstOrDefault();

    /// <summary>De bewijsstukken van één bron. Tijden zijn nooit exact: de aanroeper gebruikt een tolerantie.</summary>
    public static IReadOnlyList<CueBewijs> Bewijs(CueSpoor bron, double duur)
    {
        var uit = new List<CueBewijs>();
        var kop = Math.Min(.25 * duur, 720);
        var staart = duur - Math.Min(.15 * duur, 720);
        foreach (var cue in bron.Cues)
        {
            if (cue.Van < kop && _recap.IsMatch(cue.Tekst))
            {
                uit.Add(new CueBewijs(BewijsSoort.RecapZin, cue.Van, cue.Tot));
            }

            if (cue.Van >= staart && _preview.IsMatch(cue.Tekst))
            {
                uit.Add(new CueBewijs(BewijsSoort.PreviewZin, cue.Van, cue.Tot));
            }

            if (cue.Van >= duur - Math.Min(.25 * duur, 900) && _aftiteling.IsMatch(cue.Tekst))
            {
                uit.Add(new CueBewijs(BewijsSoort.Aftiteling, cue.Van, cue.Tot));
            }
        }

        uit.AddRange(Runs(bron.Cues.Where(IsMuziek).ToList(), 8, 5, BewijsSoort.Muziek));
        foreach (var soort in new[] { ("op", BewijsSoort.OpStijl), ("ed", BewijsSoort.EdStijl) })
        {
            uit.AddRange(Runs(bron.Cues.Where(c => StijlSoort(c.Stijl) == soort.Item1).ToList(), 10, 0, soort.Item2));
        }

        return uit.OrderBy(b => b.Van).ThenBy(b => b.Soort).ToList();
    }

    /// <summary>Het aandeel van [van, tot] dat dialoogcues bedekken (muziek- en OP/ED-cues tellen niet), 0 tot 1.</summary>
    public static double Dialoogdekking(CueSpoor bron, double van, double tot)
    {
        if (tot <= van)
        {
            return 0;
        }

        double gedekt = 0;
        var einde = van;
        foreach (var cue in bron.Cues.Where(c => !IsMuziek(c) && StijlSoort(c.Stijl) is null && c.Tekst.Length > 0 && c.Tot > van && c.Van < tot).OrderBy(c => c.Van))
        {
            var begin = Math.Max(Math.Max(cue.Van, van), einde);
            var eind = Math.Min(cue.Tot, tot);
            if (eind > begin)
            {
                gedekt += eind - begin;
                einde = eind;
            }
        }

        return Math.Min(1, gedekt / (tot - van));
    }

    private static bool IsMuziek(Cue cue) => cue.Tekst.IndexOfAny(['♪', '♫', '♬']) >= 0;

    private static string? StijlSoort(string stijl)
    {
        if (_stijl.Match(stijl.Trim()) is not { Success: true } m)
        {
            return null;
        }

        return m.Groups["soort"].Value.ToLowerInvariant() is "op" or "opening" ? "op" : "ed";
    }

    private static IEnumerable<CueBewijs> Runs(List<Cue> cues, double gat, double minimaal, BewijsSoort soort)
    {
        var runs = new List<CueBewijs>();
        foreach (var cue in cues.OrderBy(c => c.Van))
        {
            if (runs.Count > 0 && cue.Van - runs[^1].Tot <= gat)
            {
                runs[^1] = runs[^1] with { Tot = Math.Max(runs[^1].Tot, cue.Tot) };
            }
            else
            {
                runs.Add(new CueBewijs(soort, cue.Van, cue.Tot));
            }
        }

        return runs.Where(r => r.Tot - r.Van >= minimaal);
    }

    private static bool Geldig(double van, double tot, double duur) =>
        double.IsFinite(van) && double.IsFinite(tot) && van >= 0 && tot > van && tot - van <= 3600 && van < duur + 5;

    private static double Seconden(Match m, string u, string min, string s, string ms) => (int.Parse(m.Groups[u].Value, CultureInfo.InvariantCulture) * 3600)
        + (int.Parse(m.Groups[min].Value, CultureInfo.InvariantCulture) * 60) + int.Parse(m.Groups[s].Value, CultureInfo.InvariantCulture)
        + (int.Parse(m.Groups[ms].Value.PadRight(3, '0'), CultureInfo.InvariantCulture) / 1000.0);

    private static bool SoortGelijk(string? a, string? b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
        string.Equals(Taal(a), Taal(b), StringComparison.Ordinal);

    // Twee- en drieletterige taalcodes (nl/nld/dut) naar één vorm voor de vergelijking.
    private static string Taal(string code) => code.ToLowerInvariant() switch
    {
        "nl" or "nld" or "dut" => "nl", "en" or "eng" => "en", "de" or "deu" or "ger" => "de", "fr" or "fra" or "fre" => "fr",
        "es" or "spa" => "es", "ja" or "jpn" => "ja", var andere => andere,
    };

    /// <summary>Tekst zonder opmaaketiketten (<c>&lt;i&gt;</c>, ASS-<c>{\an8}</c>); ook voor de scèneindex van B03-008.</summary>
    internal static string ZonderEtiket(string tekst) => _etiket.Replace(tekst, string.Empty);

    private static string Kort(string tekst) => tekst.Length > MaxTekst ? tekst[..MaxTekst] : tekst;

    private static string? Tekst(JsonNode? knoop) => knoop?.GetValueKind() == JsonValueKind.String ? knoop.GetValue<string>() : null;

    private static double? Getal(JsonNode? knoop) =>
        knoop?.GetValueKind() == JsonValueKind.Number && knoop.GetValue<double>() is var d && double.IsFinite(d) ? d : null;
}
