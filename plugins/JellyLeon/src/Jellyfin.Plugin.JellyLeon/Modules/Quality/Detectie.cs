using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Media;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Eén bevinding van een detector, nog niet opgeslagen. Dedupe op (item, <see cref="Sleutel"/>).</summary>
internal sealed record Bevinding(string Type, string Categorie, string Ernst, string Niveau, string? LogBron, string? Reden, IReadOnlyList<(double Van, double Tot)> Bereiken, JsonObject Metingen)
{
    /// <summary>Gets de dedupesleutel: het type plus de reden (twee soorten "onbekend" op één item blijven apart).</summary>
    public string Sleutel => Type + ":" + (Reden ?? string.Empty);

    /// <summary>Gets a value indicating whether de ernst een tweede, onafhankelijke run vraagt (BOUWPLAN F4.3.3).</summary>
    public bool VraagtVerificatie => Ernst is "hoog" or "middel";
}

/// <summary>Een logregel met een voorvoegsel dat de parser niet kent: nooit stil "0 bevindingen" (BOUWPLAN F4.3.3, §3.7).</summary>
internal sealed class OnbekendVoorvoegselException : Exception
{
    public OnbekendVoorvoegselException()
        : base("Onbekend voorvoegsel in de foutregels van de werker.")
    {
    }
}

/// <summary>
/// De detectie van niveau 0 (inventaris), niveau 1 (structuur) en niveau 1,5 (steekproef). Zuivere functies op de ruwe
/// feiten: de werker beslist niets, deze klasse maakt er bevindingen van (B03-051). Geen toegang tot bestand of server.
/// </summary>
internal static partial class Detectie
{
    public const string Versie = "1";

    /// <summary>De naam van de dekking van de steekproef: nooit "volledig" en nooit "in orde".</summary>
    public const string SteekproefLabel = "steekproef, geen volledige controle";

    /// <summary>Hoeveel seconden de laatste pakkettijd onder de containerduur mag liggen voordat het bestand als afgekapt geldt.</summary>
    public const double StaartMarge = 2.0;

    private static readonly HashSet<string> _demuxers = new(StringComparer.Ordinal)
    {
        "matroska", "webm", "mov", "mp4", "m4a", "3gp", "3g2", "mj2", "mpegts", "mpeg", "avi", "flv", "asf", "ogg", "wav", "mp3", "ivf", "mxf", "rm", "nut", "mpegtsraw",
    };

    private static readonly HashSet<string> _uitvoer = new(StringComparer.Ordinal) { "null", "vost", "aost", "out", "Parsed_null_0" };

    [GeneratedRegex(@"^\[(?<naam>[^@\]]+?)(?: @ 0x[0-9a-f]+)?\]")]
    private static partial Regex Voorvoegsel();

    [GeneratedRegex(@"ended prematurely|truncated|unexpected end", RegexOptions.IgnoreCase)]
    private static partial Regex Afgekapt();

    /// <summary>
    /// Wie schreef een foutregel: <c>demuxer</c>, <c>decoder</c> of <c>output</c>. <paramref name="vanProbe"/>: de regel komt van ffprobe, dat
    /// alleen demuxt. Een onbekend voorvoegsel geeft <see cref="OnbekendVoorvoegselException"/>.
    /// </summary>
    public static string LogBron(string regel, bool vanProbe)
    {
        if (regel.StartsWith("<media>:", StringComparison.Ordinal))
        {
            return "demuxer";
        }

        var m = Voorvoegsel().Match(regel);
        if (!m.Success)
        {
            throw new OnbekendVoorvoegselException();
        }

        var naam = m.Groups["naam"].Value;
        if (naam.StartsWith("in#", StringComparison.Ordinal))
        {
            return "demuxer";
        }

        if (naam.StartsWith("out#", StringComparison.Ordinal) || naam.StartsWith("vost#", StringComparison.Ordinal) || naam.StartsWith("aost#", StringComparison.Ordinal)
            || _uitvoer.Contains(naam))
        {
            return "output";
        }

        if (naam.StartsWith("vist#", StringComparison.Ordinal) || naam.StartsWith("aist#", StringComparison.Ordinal) || naam.StartsWith("ist#", StringComparison.Ordinal))
        {
            return vanProbe ? "demuxer" : "decoder";
        }

        var delen = naam.Split(',');
        if (vanProbe || delen.Any(_demuxers.Contains))
        {
            return "demuxer";
        }

        // Alles met een codecnaam (h264, hevc, aac, ac3, ...) tijdens het decoderen is de decoder; een andere naam is onbekend.
        return delen.All(d => Regex.IsMatch(d, "^[a-z0-9_]+$", RegexOptions.None, TimeSpan.FromSeconds(1))) ? "decoder" : throw new OnbekendVoorvoegselException();
    }

    /// <summary>Niveau 0: de sporen die Jellyfin al kent, zonder het bestand te openen.</summary>
    public static IReadOnlyList<Bevinding> Niveau0(IReadOnlyList<KwaliteitSpoor> sporen)
    {
        var uit = new List<Bevinding>();
        var video = sporen.Where(s => s.Soort == "video").ToList();
        var audio = sporen.Where(s => s.Soort == "audio").ToList();
        if (video.Count == 0)
        {
            uit.Add(Hoog("container_error", "video", "0", "no_video_track"));
        }

        if (audio.Count == 0)
        {
            uit.Add(Hoog("no_audio_track", "audio", "0", null));
        }
        else if (audio.All(a => Onbepaald(a.Taal)))
        {
            uit.Add(Onbekend("audio_language_unknown", "taal", "0"));
        }

        if (sporen.Any(s => s.Soort == "subtitle" && Onbepaald(s.Taal)))
        {
            uit.Add(Onbekend("subtitle_language_unknown", "ondertitel", "0"));
        }

        return uit;
    }

    /// <summary>
    /// Niveau 1 (en 1,5): maakt bevindingen van de ruwe feiten van de werker (<c>probe</c>, <c>staart</c>, <c>vensters</c>).
    /// Gooit <see cref="OnbekendVoorvoegselException"/> bij een logregel die de parser niet kent.
    /// </summary>
    public static IReadOnlyList<Bevinding> Niveau1(JsonObject resultaat)
    {
        var uit = new List<Bevinding>();
        var probe = resultaat["probe"]!.AsObject();
        var probeRegels = Regels(probe);
        if (probeRegels.Any(r => r.Contains("Permission denied", StringComparison.OrdinalIgnoreCase)))
        {
            uit.Add(Onbekend("permission_denied", "opslag", "1"));
            return uit;
        }

        if (probeRegels.Any(r => r.Contains("Input/output error", StringComparison.OrdinalIgnoreCase)))
        {
            uit.Add(new Bevinding("storage_read_error", "opslag", "hoog", "1", "demuxer", null, [], Meting(probeRegels)));
            return uit;
        }

        if (Getal(probe["exitcode"]) != 0)
        {
            var bron = probeRegels.Count > 0 ? LogBron(probeRegels[0], true) : "demuxer";
            uit.Add(new Bevinding("container_error", "video", "hoog", "1", bron, null, [], Meting(probeRegels)));
            return uit;
        }

        var sporen = probe["sporen"]!.AsArray().Select(s => s!.AsObject()).ToList();
        if (!sporen.Any(s => (string?)s["soort"] == "audio"))
        {
            uit.Add(Hoog("no_audio_track", "audio", "1", null));
        }

        if (!sporen.Any(s => (string?)s["soort"] == "video"))
        {
            uit.Add(Hoog("container_error", "video", "1", "no_video_track"));
        }

        var duur = probe["duur_s"]?.GetValue<double>();
        var staart = resultaat["staart"]?.AsObject();
        if (duur is not > 0 || staart is null)
        {
            uit.Add(Onbekend("duration_unknown", "video", "1"));
            return uit;
        }

        var staartRegels = Regels(staart);
        foreach (var regel in staartRegels)
        {
            _ = LogBron(regel, true);
        }

        var tijden = staart["laatste_s"]!.AsObject().Select(k => (Spoor: k.Key, Tijd: k.Value!.GetValue<double>())).ToList();
        var mediaSporen = sporen.Where(s => (string?)s["soort"] is "video" or "audio").Select(s => ((int)s["index"]!).ToString(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        var laatste = tijden.Where(t => mediaSporen.Contains(t.Spoor)).Select(t => (double?)t.Tijd).Max();
        var afgekapt = Getal(staart["exitcode"]) == 0 && (laatste is null ? duur > 10 : laatste < duur - StaartMarge);
        if (Getal(staart["exitcode"]) != 0)
        {
            uit.Add(new Bevinding("container_error", "video", "hoog", "1", staartRegels.Count > 0 ? LogBron(staartRegels[0], true) : "demuxer", null, [], Meting(staartRegels)));
        }
        else if (afgekapt)
        {
            var metingen = new JsonObject { ["container_s"] = duur, ["last_decoded_s"] = laatste };
            uit.Add(new Bevinding("truncated", "video", "hoog", "1", staartRegels.Any(Afgekapt().IsMatch) ? "demuxer" : null, null,
                [(laatste ?? 0, duur.Value)], metingen));
        }

        uit.AddRange(Vensters(resultaat, afgekapt));
        return uit;
    }

    /// <summary>Het label van het hoogste niveau dat gelopen heeft; de steekproef is nooit "volledig".</summary>
    public static string Label(IEnumerable<string> niveaus)
    {
        var set = niveaus.ToHashSet(StringComparer.Ordinal);
        return set.Contains("2") ? "volledig" : set.Contains("1.5") ? SteekproefLabel : set.Contains("1") ? "structuur" : set.Contains("0") ? "inventaris" : "niet gecontroleerd";
    }

    /// <summary>Een bevinding bij een mislukte werkeropdracht: onbekend, met reden, nooit groen.</summary>
    public static Bevinding Niet(string werkerCode) => werkerCode switch
    {
        "not_found" => Onbekend("file_vanished", "opslag", "1"),
        "media_changed" => Onbekend("file_changed", "opslag", "1"),
        "media_read_failed" => Onbekend("media_read_failed", "opslag", "1"),
        "dependency_unavailable" => Onbekend("toolkit_unavailable", "video", "1"),
        _ => Onbekend("worker_failed", "video", "1"),
    };

    /// <summary>Een onbekend voorvoegsel is geen stille nul: het item blijft onbekend met een vaste reden.</summary>
    public static Bevinding OnbekendLog() => Onbekend("log_prefix_unknown", "video", "1");

    private static IEnumerable<Bevinding> Vensters(JsonObject resultaat, bool afgekapt)
    {
        var decode = new List<(double, double)>();
        var container = new List<(double, double)>();
        var uitvoer = new List<(double, double)>();
        string? decodeBron = null, containerBron = null;
        var regels = new List<string>();
        foreach (var venster in resultaat["vensters"]!.AsArray().Select(v => v!.AsObject()))
        {
            var van = venster["van_s"]!.GetValue<double>();
            var bereik = (van, van + 10.0);
            foreach (var regel in Regels(venster))
            {
                var bron = LogBron(regel, false);
                if (bron == "output")
                {
                    uitvoer.Add(bereik);
                }
                else if (bron == "demuxer" && Afgekapt().IsMatch(regel))
                {
                    // Een afgekapt bestand is al als truncated gemeld; zonder staartuitspraak telt het hier als containerfout.
                    if (!afgekapt)
                    {
                        container.Add(bereik);
                        containerBron = bron;
                    }
                }
                else if (bron == "demuxer")
                {
                    container.Add(bereik);
                    containerBron = bron;
                }
                else
                {
                    decode.Add(bereik);
                    decodeBron = bron;
                }

                regels.Add(regel);
            }
        }

        if (decode.Count > 0)
        {
            yield return new Bevinding("decode_error", "video", "hoog", "1.5", decodeBron, null, Samen(decode), Meting(regels));
        }

        if (container.Count > 0)
        {
            yield return new Bevinding("container_error", "video", "hoog", "1.5", containerBron, null, Samen(container), Meting(regels));
        }

        if (uitvoer.Count > 0)
        {
            yield return new Bevinding("timestamp_irregular", "video", "aanwijzing", "1.5", "output", null, Samen(uitvoer), Meting(regels));
        }
    }

    private static List<(double Van, double Tot)> Samen(IEnumerable<(double Van, double Tot)> bereiken) =>
        [.. bereiken.Distinct().OrderBy(b => b.Van).Take(50)];

    private static List<string> Regels(JsonObject deel) =>
        deel["regels"]?.AsArray().Select(r => r!.GetValue<string>()).ToList() ?? [];

    private static JsonObject Meting(IReadOnlyList<string> regels) => new() { ["regels"] = new JsonArray([.. regels.Take(5).Select(r => (JsonNode?)JsonValue.Create(r))]) };

    private static long Getal(JsonNode? node) => node?.GetValue<long>() ?? -1;

    private static bool Onbepaald(string? taal) => string.IsNullOrWhiteSpace(taal) || taal.Equals("und", StringComparison.OrdinalIgnoreCase);

    private static Bevinding Hoog(string type, string categorie, string niveau, string? reden) => new(type, categorie, "hoog", niveau, null, reden, [], []);

    private static Bevinding Onbekend(string reden, string categorie, string niveau) => new("not_checkable", categorie, "onbekend", niveau, null, reden, [], []);
}
