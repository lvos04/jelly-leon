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
    /// <summary>Gets a value indicating whether de bereiken tot op het pakket zijn gelokaliseerd (niveau 2: binnen 1 s), niet alleen een venster.</summary>
    public bool Gelokaliseerd { get; init; }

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
/// De detectie van niveau 0 (inventaris), niveau 1 (structuur), niveau 1,5 (steekproef) en niveau 2 (volledig, B03-052). Zuivere functies op de ruwe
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

    [GeneratedRegex(@"^\s*Last message repeated \d+ times$")]
    private static partial Regex Herhaald();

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
            uit.Add(staartRegels.Any(r => r.Contains("Input/output error", StringComparison.OrdinalIgnoreCase))
                ? new Bevinding("storage_read_error", "opslag", "hoog", "1", "demuxer", null, [], Meting(staartRegels))
                : new Bevinding("container_error", "video", "hoog", "1", staartRegels.Count > 0 ? LogBron(staartRegels[0], true) : "demuxer", null, [], Meting(staartRegels)));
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

    /// <summary>
    /// Niveau 2: onder deze piek (dBFS) is een kanaal digitaal stil. Een gedecodeerd nulsignaal geeft -inf; AC-3/E-AC-3 lekken tot rond
    /// -86 dBFS (T-QC); het stilste echte kanaal in N-QC ligt boven -35 dBFS.
    /// </summary>
    public const double StilDb = -80.0;

    /// <summary>
    /// Niveau 2: clipping is een seconde met een piek vanaf -0,1 dBFS en een RMS vanaf -6 dBFS: een crestfactor van hooguit ~6 dB is
    /// afgeplat. Luid gemasterde films komen tot 0 dBFS met een crestfactor vanaf 8 dB (N-QC); T-QC-clipping ligt meestal op 1-3 dB.
    /// </summary>
    public const double ClipPiekDb = -0.1;

    /// <summary>Zie <see cref="ClipPiekDb"/>.</summary>
    public const double ClipRmsDb = -6.0;

    /// <summary>Niveau 2: zoveel seconden mag het audiospoor eerder eindigen dan het beeld.</summary>
    public const double AudioKorterMarge = 1.5;

    /// <summary>Niveau 2: een harde stilte waarvan de zachte stilte (-50 dB) op hooguit zoveel seconden begint en eindigt, heeft harde randen.</summary>
    public const double RandMarge = 0.15;

    private static readonly HashSet<string> _audioCodecs = new(StringComparer.Ordinal)
    {
        "aac", "aac_fixed", "aac_latm", "ac3", "ac3_fixed", "eac3", "flac", "opus", "libopus", "mp3", "mp3float", "mp2", "mp2float", "vorbis", "dca", "truehd", "mlp", "alac", "wmav2", "wmapro",
    };

    /// <summary>
    /// Niveau 2 (B03-052): de bevindingen van een volledige decode uit de ruwe feiten van alle brokken van één bestand. <paramref name="laatste"/> is het
    /// resultaat van het laatste brok (probe en staart), <paramref name="brokken"/> de <c>volledig</c>-delen van alle brokken op volgorde. Tijden zijn
    /// relatief aan het begin van het bestand (de starttijd van de container eraf). Gooit <see cref="OnbekendVoorvoegselException"/> bij een onbekende logregel.
    /// </summary>
    public static IReadOnlyList<Bevinding> Niveau2(JsonObject laatste, IReadOnlyList<JsonObject> brokken)
    {
        // Structuur (probe en staart) zoals niveau 1; die bevindingen gelden dan ook voor niveau 2.
        var structuur = Niveau1(new JsonObject { ["probe"] = laatste["probe"]!.DeepClone(), ["staart"] = laatste["staart"]?.DeepClone(), ["vensters"] = new JsonArray() });
        var uit = structuur.Select(b => b with { Niveau = "2" }).ToList();
        var probe = laatste["probe"]!.AsObject();
        if (Getal(probe["exitcode"]) != 0 || brokken.Count == 0)
        {
            return uit;
        }

        var start = probe["start_s"]?.GetValue<double>() ?? 0;
        var afgekapt = uit.Any(b => b.Type == "truncated");
        var decode = new List<(double, double)>();
        var decodeAudio = new List<(double, double)>();
        var container = new List<(double, double)>();
        var uitvoer = new List<(double, double)>();
        var begin = new List<(double, double)>();
        var regels = new List<string>();
        var regelsAudio = new List<string>();
        bool gelokaliseerd = false, gelokaliseerdAudio = false; // het eerste bereik is tot op het pakket bekend
        foreach (var brok in brokken)
        {
            var lok = brok["lokalisatie"] as JsonObject;
            var eerste = true;
            var vloer = 0.0;
            var instap = false; // de eerste fout viel in de instap: de regels die direct volgen (nog binnen 0,5 s) horen erbij
            foreach (var fout in brok["fouten"]!.AsArray().Select(f => f!.AsObject()))
            {
                var regel = fout["regel"]!.GetValue<string>();
                var bron = LogBron(regel, false);
                var audio = bron == "decoder" && IsAudio(regel);

                // Alleen de eerste foutregel van een brok is gelokaliseerd. De stats-tijd van de rest is een ondergrens die achter de
                // decoder aanloopt; latere regels in de log liggen niet vóór de eerste, dus nooit vóór de gelokaliseerde tijd.
                var tijd = eerste && lok?[audio ? "audio_s" : "video_s"] is JsonNode t ? t.GetValue<double>() : Math.Max(vloer, fout["t_s"]!.GetValue<double>());
                var gevonden = eerste && lok is not null;
                vloer = eerste ? tijd : vloer;
                eerste = false;
                var bereik = (Math.Round(Math.Max(0, tijd - start), 3), Math.Round(Math.Max(0, tijd - start), 3));
                if (bron == "output")
                {
                    uitvoer.Add(bereik);
                }
                else if (bron == "demuxer")
                {
                    if (!(afgekapt && Afgekapt().IsMatch(regel)))
                    {
                        container.Add(bereik);
                    }
                }
                else if (bereik.Item1 < 0.5 && (gevonden || instap))
                {
                    // Een fout in de eerste halve seconde is de instap in een lopende stroom (TS zonder sleutelbeeld vooraan): alleen een aanwijzing.
                    instap = true;
                    begin.Add(bereik);
                }
                else if (audio)
                {
                    gelokaliseerdAudio = decodeAudio.Count == 0 ? gevonden : gelokaliseerdAudio;
                    decodeAudio.Add(bereik);
                    regelsAudio.Add(regel);
                    continue;
                }
                else
                {
                    gelokaliseerd = decode.Count == 0 ? gevonden : gelokaliseerd;
                    decode.Add(bereik);
                }

                regels.Add(regel);
            }
        }

        if (decode.Count > 0)
        {
            uit.Add(new Bevinding("decode_error", "video", "hoog", "2", "decoder", null, Samen(decode), Meting(regels)) { Gelokaliseerd = gelokaliseerd });
        }

        if (decodeAudio.Count > 0)
        {
            uit.Add(new Bevinding("decode_error", "audio", "hoog", "2", "decoder", "audio", Samen(decodeAudio), Meting(regelsAudio)) { Gelokaliseerd = gelokaliseerdAudio });
        }

        if (container.Count > 0 && !uit.Any(b => b.Type == "container_error"))
        {
            uit.Add(new Bevinding("container_error", "video", "hoog", "2", "demuxer", null, Samen(container), Meting(regels)));
        }

        if (uitvoer.Count > 0)
        {
            uit.Add(new Bevinding("timestamp_irregular", "video", "aanwijzing", "2", "output", null, Samen(uitvoer), Meting(regels)));
        }

        if (begin.Count > 0)
        {
            uit.Add(new Bevinding("decode_error", "video", "aanwijzing", "2", "decoder", "stream_start", Samen(begin), Meting(regels)));
        }

        uit.AddRange(Audio(probe, laatste["staart"] as JsonObject, brokken, start));
        uit.AddRange(Beeld(brokken, start));
        return uit;
    }

    private static bool IsAudio(string regel)
    {
        var naam = Voorvoegsel().Match(regel).Groups["naam"].Value;
        return naam.StartsWith("aist#", StringComparison.Ordinal) || naam.Split(',').Any(_audioCodecs.Contains) || naam.StartsWith("pcm_", StringComparison.Ordinal);
    }

    private static IEnumerable<Bevinding> Audio(JsonObject probe, JsonObject? staart, IReadOnlyList<JsonObject> brokken, double start)
    {
        var spoor = probe["sporen"]!.AsArray().Select(s => s!.AsObject()).FirstOrDefault(s => (string?)s["soort"] == "audio");
        if (spoor is null)
        {
            yield break; // no_audio_track kwam al uit de structuur
        }

        // Per kanaal de hoogste piek over alle brokken (null = -inf). Een kanaal zonder enige piek boven StilDb is stil.
        var pieken = new List<double?>();
        foreach (var brok in brokken)
        {
            var kanalen = brok["kanalen"]!.AsArray().Select(k => k is null ? (double?)null : k.GetValue<double>()).ToList();
            for (var i = 0; i < kanalen.Count; i++)
            {
                if (i == pieken.Count)
                {
                    pieken.Add(kanalen[i]);
                }
                else if (kanalen[i] is double p && (pieken[i] is null || p > pieken[i]))
                {
                    pieken[i] = p;
                }
            }
        }

        var stil = pieken.Select(p => p is not double d || d <= StilDb).ToList();
        if (stil.Count > 0 && stil.All(s => s))
        {
            yield return new Bevinding("silent_track", "audio", "hoog", "2", null, null, [], new JsonObject { ["channels"] = stil.Count });
            yield break;
        }

        var lfe = Lfe((string?)spoor["indeling"]);
        var stilleKanalen = Enumerable.Range(0, stil.Count).Where(i => stil[i] && i != lfe).ToList();
        if (stilleKanalen.Count > 0)
        {
            yield return new Bevinding("channel_silent", "audio", "middel", "2", null, null, [], new JsonObject
            {
                ["channels"] = new JsonArray([.. stilleKanalen.Select(i => (JsonNode?)JsonValue.Create(i))]),
                ["layout"] = (string?)spoor["indeling"],
            });
        }

        // Audio korter dan beeld: de laatste pakkettijd van het eerste audiospoor tegen die van het eerste videospoor (staart van het laatste brok).
        var video = probe["sporen"]!.AsArray().Select(s => s!.AsObject()).FirstOrDefault(s => (string?)s["soort"] == "video");
        if (staart is not null && Getal(staart["exitcode"]) == 0 && video is not null
            && staart["laatste_s"]!.AsObject()[((int)video["index"]!).ToString(CultureInfo.InvariantCulture)] is JsonNode v)
        {
            var videoEinde = v.GetValue<double>();
            var audioEinde = staart["laatste_s"]!.AsObject()[((int)spoor["index"]!).ToString(CultureInfo.InvariantCulture)]?.GetValue<double>();
            if (audioEinde is null || videoEinde - audioEinde > AudioKorterMarge)
            {
                yield return new Bevinding("audio_shorter_than_video", "audio", "middel", "2", null, null,
                    [(Math.Round(Math.Max(0, (audioEinde ?? 0) - start), 3), Math.Round(videoEinde - start, 3))],
                    new JsonObject { ["audio_end_s"] = audioEinde is null ? null : Math.Round(audioEinde.Value - start, 3), ["video_end_s"] = Math.Round(videoEinde - start, 3) });
            }
        }

        // Uitval: digitale stilte (-90 dB) met harde randen (de -50-dB-stilte begint en eindigt op hetzelfde moment) is een gat; met zachte randen een aanwijzing.
        var hard = new List<(double, double)>();
        var zacht = new List<(double, double)>();
        foreach (var brok in brokken)
        {
            var zachte = Paren(brok["stilte_zacht"]);
            foreach (var (a, b) in Paren(brok["stilte_hard"]))
            {
                if (a - start < 0.5)
                {
                    continue; // stilte vanaf het begin is een intro, geen uitval
                }

                var bereik = (Math.Round(a - start, 3), Math.Round(b - start, 3));
                (zachte.Any(z => Math.Abs(z.Van - a) <= RandMarge && Math.Abs(z.Tot - b) <= RandMarge) ? hard : zacht).Add(bereik);
            }
        }

        if (hard.Count > 0)
        {
            yield return new Bevinding("audio_dropout", "audio", "middel", "2", null, null, Samen(hard), []) { Gelokaliseerd = true };
        }
        else if (zacht.Count > 0)
        {
            yield return new Bevinding("audio_dropout", "audio", "aanwijzing", "2", null, "soft_edges", Samen(zacht), []);
        }

        var clip = brokken.SelectMany(b => b["luid"]!.AsArray().Select(l => l!.AsArray()))
            .Where(l => l[1]?.GetValue<double>() >= ClipPiekDb && l[2]?.GetValue<double>() >= ClipRmsDb)
            .Select(l => (Math.Round(l[0]!.GetValue<double>() - start, 3), Math.Round(l[0]!.GetValue<double>() - start + 1, 3))).ToList();
        if (clip.Count > 0)
        {
            yield return new Bevinding("audio_clipping", "audio", "middel", "2", null, null, Samen(clip), new JsonObject { ["seconds"] = clip.Count }) { Gelokaliseerd = true };
        }
    }

    private static IEnumerable<Bevinding> Beeld(IReadOnlyList<JsonObject> brokken, double start)
    {
        // Zwart en stilstaand beeld komen ook in gewone films voor (fade, aftiteling): alleen een aanwijzing.
        var zwart = brokken.SelectMany(b => Paren(b["zwart"])).Select(p => (Math.Round(p.Van - start, 3), Math.Round(p.Tot - start, 3))).ToList();
        var stil = brokken.SelectMany(b => Paren(b["bevroren"])).Select(p => (Math.Round(p.Van - start, 3), Math.Round(p.Tot - start, 3))).ToList();
        if (zwart.Count > 0)
        {
            yield return new Bevinding("black_segment", "video", "aanwijzing", "2", null, null, Samen(zwart), []);
        }

        if (stil.Count > 0)
        {
            yield return new Bevinding("frozen_segment", "video", "aanwijzing", "2", null, null, Samen(stil), []);
        }
    }

    /// <summary>De plaats van het LFE-kanaal in de FFmpeg-volgorde van een indeling, of -1: 2.1 heeft het op 2, de andere .1-indelingen op 3.</summary>
    internal static int Lfe(string? indeling) => indeling is null || !Regex.IsMatch(indeling, @"\.1(\(|$)", RegexOptions.None, TimeSpan.FromSeconds(1)) ? -1
        : indeling.StartsWith("2.1", StringComparison.Ordinal) ? 2 : 3;

    private static List<(double Van, double Tot)> Paren(JsonNode? lijst) =>
        lijst?.AsArray().Select(p => p!.AsArray()).Where(p => p[0] is not null && p[1] is not null).Select(p => (p[0]!.GetValue<double>(), p[1]!.GetValue<double>())).ToList() ?? [];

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
        "media_decode_failed" => Onbekend("media_decode_failed", "video", "1"),
        _ => Onbekend("worker_failed", "video", "1"),
    };

    /// <summary>Een onbekend voorvoegsel is geen stille nul: het item blijft onbekend met een vaste reden.</summary>
    public static Bevinding OnbekendLog() => Onbekend("log_prefix_unknown", "video", "1");

    private static IEnumerable<Bevinding> Vensters(JsonObject resultaat, bool afgekapt)
    {
        var decode = new List<(double, double)>();
        var container = new List<(double, double)>();
        var uitvoer = new List<(double, double)>();
        var opslag = new List<(double, double)>();
        string? decodeBron = null, containerBron = null;
        var regels = new List<string>();
        foreach (var venster in resultaat["vensters"]!.AsArray().Select(v => v!.AsObject()))
        {
            var van = venster["van_s"]!.GetValue<double>();
            var bereik = (van, van + (venster["duur_s"]?.GetValue<double>() ?? 10.0)); // de verificatierun decodeert een venster van 20 s
            foreach (var regel in Regels(venster))
            {
                var bron = LogBron(regel, false);
                if (regel.Contains("Input/output error", StringComparison.OrdinalIgnoreCase))
                {
                    // Een leesfout van de opslag is geen beschadigd beeld: aparte bevinding, ook als de decoder erover klaagt (S-G3-14).
                    opslag.Add(bereik);
                }
                else if (bron == "output")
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

        if (opslag.Count > 0)
        {
            yield return new Bevinding("storage_read_error", "opslag", "hoog", "1.5", "demuxer", null, Samen(opslag), Meting(regels));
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

    // "Last message repeated N times" is de eigen samenvatting van de ffmpeg-log zonder voorvoegsel, geen nieuwe bron.
    private static List<string> Regels(JsonObject deel) =>
        deel["regels"]?.AsArray().Select(r => r!.GetValue<string>()).Where(r => !Herhaald().IsMatch(r)).ToList() ?? [];

    private static JsonObject Meting(IReadOnlyList<string> regels) => new() { ["regels"] = new JsonArray([.. regels.Take(5).Select(r => (JsonNode?)JsonValue.Create(r))]) };

    private static long Getal(JsonNode? node) => node?.GetValue<long>() ?? -1;

    private static bool Onbepaald(string? taal) => string.IsNullOrWhiteSpace(taal) || taal.Equals("und", StringComparison.OrdinalIgnoreCase);

    private static Bevinding Hoog(string type, string categorie, string niveau, string? reden) => new(type, categorie, "hoog", niveau, null, reden, [], []);

    private static Bevinding Onbekend(string reden, string categorie, string niveau) => new("not_checkable", categorie, "onbekend", niveau, null, reden, [], []);
}
