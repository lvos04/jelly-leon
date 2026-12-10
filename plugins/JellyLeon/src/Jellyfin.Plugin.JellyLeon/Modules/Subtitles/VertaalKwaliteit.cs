using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>De uitkomst van de kwaliteitscontrole van één machinevertaling (F3.3.10, B03-046).</summary>
internal sealed record Kwaliteit(double Score, IReadOnlyDictionary<string, double> Onderdelen, IReadOnlyList<string> Blokkades)
{
    public JsonObject Json() => new()
    {
        ["score"] = Score,
        ["blockers"] = new JsonArray([.. Blokkades.Select(b => (JsonNode)b)]),
        ["components"] = new JsonObject(Onderdelen.Select(o => KeyValuePair.Create(o.Key, (JsonNode?)o.Value))),
    };

    public static Kwaliteit? Uit(string? json)
    {
        if (json is null)
        {
            return null;
        }

        var o = JsonNode.Parse(json)!.AsObject();
        return new Kwaliteit(o["score"]!.GetValue<double>(), o["components"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<double>(), StringComparer.Ordinal),
            [.. o["blockers"]!.AsArray().Select(b => b!.GetValue<string>())]);
    }
}

/// <summary>De kalibratiestand die de plugin leest: versie (null = geen geldige kalibratie) en of AutoPublish aan mag.</summary>
internal sealed record Kalibratie(string? Versie, bool AutoPublishToegestaan)
{
    public static readonly Kalibratie Geen = new(null, false);

    /// <summary>De letterlijke tekst voor de beheerpagina (S-P5-111).</summary>
    public string Tekst => "AutoPublish mag aan: " + (AutoPublishToegestaan ? "ja" : "nee") + ", kalibratie " + (Versie ?? "geen");

    public JsonObject Json() => new() { ["version"] = Versie, ["auto_publish_allowed"] = AutoPublishToegestaan, ["text"] = Tekst };
}

/// <summary>
/// Kwaliteitsscore zonder referentie (F3.3.10): <c>0,25·structuur + 0,25·taal + 0,20·trouw + 0,15·leesbaarheid + 0,15·sync</c>, met harde
/// blokkades vóór de score. Deterministisch: dezelfde bron en vertaling geven altijd dezelfde score. De drempels zijn startwaarden;
/// de kalibratie (B03-046) leest de plugin alleen (<see cref="LeesKalibratie"/>), de meting zelf draait in de testpijplijn.
/// </summary>
internal static partial class VertaalKwaliteit
{
    public const double StandaardMin = 0.80;

    public const double StandaardAfkeur = 0.60;

    internal const int MaxCps = 17;

    [GeneratedRegex(@"(\d{1,2}):(\d{2}):(\d{2})[,.](\d{1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex Tijd();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Getal();

    [GeneratedRegex(@"[\p{L}]", RegexOptions.CultureInvariant)]
    private static partial Regex Letter();

    /// <summary>
    /// Scoort een vertaling tegen haar bron. Blokkades: <c>structuurfout</c> (ander aantal cues of andere tijdcodes), <c>lege_cues</c>
    /// (een niet-lege broncue werd leeg), <c>onvertaald</c> (10 % of meer van de cues met letters gelijk aan de bron, de proxy voor
    /// "taal per venster onder 90 % NL") en <c>herkomst</c> (geen machinevertaling).
    /// </summary>
    /// <remarks>shortcut: taal is een proxy (onvertaalde cues), geen taalherkenning per venster; upgraden zodra de taalmeting van B03-041 in-process kan.</remarks>
    /// <param name="bron">De broncues.</param>
    /// <param name="doel">De vertaalde cues.</param>
    /// <param name="herkomst">De herkomst; alleen <c>machinevertaling</c> mag.</param>
    /// <param name="vasteTijden">Of de tijdcodes gelijk moeten zijn (machinerevisie); een correctie mag tijden verschuiven.</param>
    /// <returns>De score met onderdelen en blokkades.</returns>
    public static Kwaliteit Beoordeel(IReadOnlyList<SrtCue> bron, IReadOnlyList<SrtCue> doel, string herkomst, bool vasteTijden = true)
    {
        ArgumentNullException.ThrowIfNull(bron);
        ArgumentNullException.ThrowIfNull(doel);
        var blokkades = new List<string>();
        if (herkomst != SubtitlesModule.Herkomst)
        {
            blokkades.Add("herkomst");
        }

        var gelijk = bron.Count == doel.Count && (!vasteTijden || bron.Zip(doel).All(p => p.First.Tijd == p.Second.Tijd));
        if (!gelijk || bron.Count == 0)
        {
            blokkades.Add("structuurfout");
            return Uitkomst(0, 0, 0, 0, 0, blokkades);
        }

        var paren = bron.Zip(doel, (b, d) => (B: VertaalPijplijn.Zichtbaar(b.Tekst), D: VertaalPijplijn.Zichtbaar(d.Tekst), Ms: Duur(b.Tijd))).ToList();
        if (paren.Any(p => p.B.Length > 0 && p.D.Length == 0))
        {
            blokkades.Add("lege_cues");
        }

        var metTekst = paren.Where(p => Letter().IsMatch(p.B)).ToList();
        var onvertaald = metTekst.Count == 0 ? 0 : metTekst.Count(p => string.Equals(p.B, p.D, StringComparison.OrdinalIgnoreCase)) / (double)metTekst.Count;
        if (onvertaald >= 0.10)
        {
            blokkades.Add("onvertaald");
        }

        var taal = 1 - onvertaald;
        var trouw = metTekst.Count == 0 ? 1 : metTekst.Average(p => Trouw(p.B, p.D));
        // Herhaling (verzonnen tekst): dezelfde vertaling bij verschillende bronzinnen achter elkaar.
        var herhaald = paren.Zip(paren.Skip(1)).Count(p => p.First.D.Length > 0 && p.First.D == p.Second.D && p.First.B != p.Second.B);
        trouw = Math.Max(0, trouw - (paren.Count < 2 ? 0 : herhaald / (double)(paren.Count - 1)));
        var leesbaar = paren.Where(p => p.D.Length > 0).DefaultIfEmpty().Average(p => p.D is null ? 1 : Leesbaar(p.B, p.D, p.Ms));
        // Machinevertaling neemt de tijdcodes letterlijk over (gecontroleerd in structuur): sync is die van de bron.
        return Uitkomst(1, taal, trouw, leesbaar, 1, blokkades);
    }

    /// <summary>Het besluit na de score: <c>afgekeurd</c>, <c>publiceren</c> of <c>te_beoordelen</c>, met een vaste reden.</summary>
    public static (string Status, string Reden) Beslis(Kwaliteit kwaliteit, double min, double afkeur, bool autoPublish, Kalibratie kalibratie)
    {
        ArgumentNullException.ThrowIfNull(kwaliteit);
        ArgumentNullException.ThrowIfNull(kalibratie);
        if (kwaliteit.Blokkades.Count > 0)
        {
            return ("afgekeurd", kwaliteit.Blokkades[0]);
        }

        if (kwaliteit.Score < afkeur)
        {
            return ("afgekeurd", "onder_afkeurgrens");
        }

        if (kwaliteit.Score < min)
        {
            return ("te_beoordelen", "score_band");
        }

        if (!kalibratie.AutoPublishToegestaan)
        {
            return ("te_beoordelen", "kalibratie_niet_toegestaan");
        }

        // BG-20: zonder expliciete AutoPublish (standaard uit) publiceert niets zonder beoordeling.
        return autoPublish ? ("publiceren", "auto_publish") : ("te_beoordelen", "auto_publish_uit");
    }

    /// <summary>
    /// Leest <c>kalibratie.json</c> met <c>kalibratie.json.sha256</c> ernaast. Ontbreekt een van beide, klopt de sha256 niet of is de inhoud
    /// ongeldig, dan is er geen kalibratie en mag AutoPublish niet aan.
    /// </summary>
    public static Kalibratie LeesKalibratie(string map)
    {
        try
        {
            var pad = Path.Combine(map, "kalibratie.json");
            var bestand = new FileInfo(pad);
            var hash = new FileInfo(pad + ".sha256");
            // K2: geen symlink voor de map, het bestand of de hash; de hash hooguit 4 KiB.
            if (new DirectoryInfo(map).LinkTarget is not null || !bestand.Exists || bestand.Length > 64 * 1024 || bestand.LinkTarget is not null
                || !hash.Exists || hash.Length > 4 * 1024 || hash.LinkTarget is not null)
            {
                return Kalibratie.Geen;
            }

            var inhoud = File.ReadAllBytes(pad);
            var verwacht = File.ReadAllText(hash.FullName).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.Equals(verwacht, Convert.ToHexStringLower(SHA256.HashData(inhoud)), StringComparison.Ordinal))
            {
                return Kalibratie.Geen;
            }

            // K1: JSON null, een lijst of een getal is geen kalibratie (geen NullReferenceException).
            if (JsonNode.Parse(inhoud) is not JsonObject o)
            {
                return Kalibratie.Geen;
            }

            var versie = o["version"]?.GetValue<string>();
            return versie is null || !Regex.IsMatch(versie, "^[a-z0-9_.-]{1,64}$") ? Kalibratie.Geen
                : new Kalibratie(versie, o["auto_publish_allowed"]?.GetValue<bool>() == true);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            return Kalibratie.Geen;
        }
    }

    private static Kwaliteit Uitkomst(double structuur, double taal, double trouw, double leesbaar, double sync, List<string> blokkades)
    {
        var onderdelen = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["structuur"] = Rond(structuur),
            ["taal"] = Rond(taal),
            ["trouw"] = Rond(trouw),
            ["leesbaarheid"] = Rond(leesbaar),
            ["sync"] = Rond(sync),
        };
        var score = (0.25 * structuur) + (0.25 * taal) + (0.20 * trouw) + (0.15 * leesbaar) + (0.15 * sync);
        return new Kwaliteit(Rond(score), onderdelen, blokkades);
    }

    // Lengteverhouding 0,5–2,0; getallen en vraagtekens moeten mee.
    private static double Trouw(string bron, string doel)
    {
        var verhouding = doel.Length / (double)Math.Max(1, bron.Length);
        var punten = verhouding is >= 0.5 and <= 2.0 ? 1.0 : 0.0;
        var getallen = Getal().Matches(bron).Select(m => m.Value).Order(StringComparer.Ordinal).SequenceEqual(Getal().Matches(doel).Select(m => m.Value).Order(StringComparer.Ordinal));
        var vragen = bron.Contains('?', StringComparison.Ordinal) == doel.Contains('?', StringComparison.Ordinal);
        return (punten * 0.6) + (getallen ? 0.2 : 0) + (vragen ? 0.2 : 0);
    }

    // Tekens per seconde, relatief aan de bron: boven max(17, bron) telt als te snel.
    private static double Leesbaar(string bron, string doel, int ms)
    {
        if (ms <= 0)
        {
            return 1;
        }

        var cps = doel.Length * 1000.0 / ms;
        var grens = Math.Max(MaxCps, bron.Length * 1000.0 / ms * 1.1);
        return cps <= grens ? 1 : Math.Max(0, 1 - ((cps - grens) / grens));
    }

    private static int Duur(string tijd)
    {
        var m = Tijd().Matches(tijd);
        return m.Count < 2 ? 0 : Ms(m[1]) - Ms(m[0]);
    }

    private static int Ms(Match m) =>
        (((int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60) + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) * 60
            + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)) * 1000 + int.Parse(m.Groups[4].Value.PadRight(3, '0'), CultureInfo.InvariantCulture);

    private static double Rond(double waarde) => Math.Round(waarde, 4, MidpointRounding.AwayFromZero);
}
