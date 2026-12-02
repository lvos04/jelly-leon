using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Media;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// Het bewijs per bevinding en de vensters van de verificatierun (S-G3-14, B03-055). Zuivere functies; het bewijs bevat nooit een pad, een
/// titel of ondertiteltekst: alleen tijdvensters, meetwaarden, een geschoond logfragment, versies, drempels, hashes en een spoorsleutel.
/// </summary>
internal static partial class Detectie
{
    /// <summary>Het venster van de verificatierun is plus en min deze marge rond de grove tijd van de bevinding (de werker decodeert 20 s).</summary>
    public const double VerificatieMarge = 10.0;

    /// <summary>Hoeveel vensters één verificatie hooguit decodeert (kosten: elk venster is één werkertaak met één thread).</summary>
    public const int MaxVerificatieVensters = 3;

    private static readonly string[] FfmpegWoorden = ["Input/output", "N/A", "I/O"];

    private const int MaxLogRegels = 40;
    private const int MaxLogLengte = 300;

    // Elk token met een / of \ (pad, UNC, URL) en alles erna op de regel: een pad kan spaties, haakjes en een apostrof bevatten.
    [GeneratedRegex(@"[^\s'""]*[/\\][^\r\n]*")]
    private static partial Regex PadVorm();

    // Een kale bestandsnaam met een media- of ondertitelextensie, met de woorden ervoor tot een scheidingsteken (: [ ] of aanhalingsteken).
    [GeneratedRegex(@"(?:[^\s:\[\]'""]+\s)*[^\s:\[\]'""]*\.(?:mkv|mp4|m4v|avi|mov|ts|m2ts|webm|wmv|mpg|mpeg|srt|ass|ssa|sub|vtt|idx|sup)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BestandsnaamVorm();

    /// <summary>De drempels die de detectoren gebruiken, voor in het bewijs (zodat een bevinding later te herleiden is).</summary>
    public static JsonObject Drempels() => new()
    {
        ["staart_marge_s"] = StaartMarge,
        ["stil_db"] = StilDb,
        ["clip_piek_db"] = ClipPiekDb,
        ["clip_rms_db"] = ClipRmsDb,
        ["audio_korter_marge_s"] = AudioKorterMarge,
        ["rand_marge_s"] = RandMarge,
    };

    /// <summary>Haalt elk pad uit een logregel en kort af: de werker doet dit al, dit is de tweede grendel vóór het bewaren.</summary>
    internal static string Schoon(string regel)
    {
        // Bekende ffmpeg-woorden met een / zijn geen pad; ze krijgen een tijdelijk teken zodat PadVorm ze laat staan.
        foreach (var woord in FfmpegWoorden)
        {
            regel = regel.Replace(woord, woord.Replace('/', '\u0001'), StringComparison.Ordinal);
        }

        var tekst = BestandsnaamVorm().Replace(PadVorm().Replace(regel, "<media>"), "<media>").Replace('\u0001', '/');
        return tekst.Length > MaxLogLengte ? tekst[..MaxLogLengte] : tekst;
    }

    /// <summary>
    /// De begintijden (seconden) van de vensters die de verificatierun moet decoderen: per bereik van een bevinding de grove tijd min 10 s
    /// (en nooit onder 0), dubbele samengenomen, hooguit <see cref="MaxVerificatieVensters"/>. Een bevinding zonder bereik (structuur) vraagt
    /// alleen de probe en de staart, dus het venster 0 volstaat.
    /// </summary>
    public static IReadOnlyList<double> VerificatieVensters(IEnumerable<Bevinding> bevindingen)
    {
        var starten = bevindingen.SelectMany(b => b.Bereiken.Count == 0 ? [0.0] : b.Bereiken.Select(r => Math.Max(0, Math.Round(((r.Van + r.Tot) / 2) - VerificatieMarge, 3))))
            .Distinct().Order().Take(MaxVerificatieVensters).ToList();
        return starten.Count == 0 ? [0.0] : starten;
    }

    /// <summary>
    /// Het bewijs van één bevinding uit de ruwe feiten van de run die haar vond. <paramref name="vingerafdruk"/> is <c>grootte:sha256</c> van de
    /// vingerafdruk van de werker. Geen pad, geen titel, geen ondertiteltekst.
    /// </summary>
    public static JsonObject Bewijs(Bevinding b, JsonObject klaar, string? vingerafdruk)
    {
        var probe = klaar["probe"]?.AsObject() ?? [];
        var logs = b.Metingen["regels"] is JsonArray regels ? regels.Select(r => r?.GetValue<string>()).OfType<string>().Take(MaxLogRegels).ToList() : [];
        var venstersJson = new JsonArray([.. b.Bereiken.Select(r => (JsonNode)new JsonObject { ["start_s"] = r.Van, ["end_s"] = r.Tot })]);
        var gereedschap = klaar["gereedschap"] as JsonObject;
        var sporen = probe["sporen"] is JsonArray s ? s.Select(x => x!.AsObject()).ToList() : [];
        var soort = b.Categorie switch { "video" => "video", "ondertitel" => "subtitle", _ => "audio" };
        return new JsonObject
        {
            ["windows"] = venstersJson,
            ["measurements"] = Veilig(b.Metingen),
            ["log_excerpt"] = new JsonArray([.. logs.Select(l => (JsonNode)new JsonObject { ["t_s"] = null, ["source"] = LogBronVeilig(l, b.LogBron), ["line"] = Schoon(l) })]),
            ["ffmpeg_version"] = gereedschap?["ffmpeg"]?.GetValue<string>(),
            ["tool_versions"] = gereedschap?.DeepClone(),
            ["detector"] = new JsonObject { ["name"] = "quality." + b.Niveau, ["version"] = Versie, ["thresholds"] = Drempels() },
            ["probe_sha256"] = ProbeHash(probe),
            ["file_fingerprint"] = vingerafdruk,
            ["track_keys"] = new JsonArray([.. sporen.Where(x => (string?)x["soort"] == soort)
                .Select(x => (JsonNode)StreamKey.Ingebed(x["index"]!.GetValue<int>(), (string?)x["codec"], (string?)x["taal"], x["kanalen"]?.GetValue<int>(), null))]),
            ["bytes_read"] = klaar["gelezen_bytes"]?["totaal"]?.GetValue<long>() ?? 0,
        };
    }

    private static string LogBronVeilig(string regel, string? terugval)
    {
        try
        {
            return LogBron(regel, false);
        }
        catch (OnbekendVoorvoegselException)
        {
            return terugval ?? "decoder";
        }
    }

    // De metingen blijven wat de detector erin zette, maar de logregels erin gaan nog eens door de padgrendel.
    internal static JsonObject Veilig(JsonObject metingen)
    {
        var kopie = (JsonObject)metingen.DeepClone();
        if (kopie["regels"] is JsonArray r)
        {
            kopie["regels"] = new JsonArray([.. r.Select(x => (JsonNode?)JsonValue.Create(Schoon(x?.GetValue<string>() ?? string.Empty)))]);
        }

        return kopie;
    }

    private static string ProbeHash(JsonObject probe)
    {
        var stabiel = new JsonObject { ["duur_s"] = probe["duur_s"]?.DeepClone(), ["start_s"] = probe["start_s"]?.DeepClone(), ["sporen"] = probe["sporen"]?.DeepClone() };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stabiel.ToJsonString())));
    }

    /// <summary>Een stabiel, niet terug te rekenen ID voor het bewijs van een bevinding.</summary>
    internal static Guid BewijsId(string findingId) => new(SHA256.HashData(Encoding.UTF8.GetBytes("bewijs|" + findingId))[..16]);
}
