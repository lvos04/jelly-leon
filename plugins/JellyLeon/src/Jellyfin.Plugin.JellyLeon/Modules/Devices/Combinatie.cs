using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Session;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// De combinatiesleutel van een uitkomst (F5.5.1 <c>Combination</c>): alleen formaatkenmerken, nooit een titel, pad of ID.
/// Vaste veldvolgorde, zodat dezelfde combinatie altijd dezelfde tekst is.
/// </summary>
internal static class Combinatie
{
    public static readonly string Leeg = Sleutel(null, null, null, null, null, null, null, null, null);

    private static readonly string[] _bereiken = ["SDR", "HDR10", "HDR10Plus", "HLG", "DOVI", "DOVIWithHDR10", "DOVIWithHLG", "DOVIWithSDR", "DOVIWithEL", "unknown"];

    /// <summary>Uit de mediastromen van de bron, met de gekozen audio- en ondertitelstroom als die bekend zijn.</summary>
    public static string Van(string? container, IReadOnlyList<MediaStream>? stromen, int? audioIndex, int? ondertitelIndex)
    {
        stromen ??= [];
        var video = stromen.FirstOrDefault(s => s.Type == MediaStreamType.Video);
        var audio = stromen.FirstOrDefault(s => s.Type == MediaStreamType.Audio && s.Index == audioIndex)
            ?? stromen.FirstOrDefault(s => s.Type == MediaStreamType.Audio && s.IsDefault)
            ?? stromen.FirstOrDefault(s => s.Type == MediaStreamType.Audio);
        var ondertitel = ondertitelIndex is >= 0 ? stromen.FirstOrDefault(s => s.Type == MediaStreamType.Subtitle && s.Index == ondertitelIndex) : null;
        string? bereik = null;
        if (video is not null)
        {
            bereik = video.VideoRangeType.ToString();
            bereik = _bereiken.Contains(bereik, StringComparer.Ordinal) ? bereik : "unknown";
        }

        return Sleutel(Woord(container?.Split(',')[0]), Woord(video?.Codec), Woord(video?.Profile), bereik, video?.DvProfile,
            Woord(audio?.Codec), audio?.Channels is >= 1 and <= 16 ? audio.Channels : null, Woord(ondertitel?.Codec), video?.Height);
    }

    /// <summary>De combinatie uit een clientmelding; strikt (onbekende velden en verkeerde typen geven 422).</summary>
    public static string? Lees(BodyLezer bovenliggend, JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node is not JsonObject obj)
        {
            bovenliggend.Fout("combination", "type", "Verwacht een object.");
            return null;
        }

        var lezer = new BodyLezer(obj);
        var bereik = lezer.Tekst("video_range", false, 16);
        if (bereik is not null && !_bereiken.Contains(bereik, StringComparer.Ordinal))
        {
            lezer.Fout("video_range", "enum", "Onbekend videobereik.");
        }

        var sleutel = Sleutel(Woord(lezer.Tekst("container", false, 32)), Woord(lezer.Tekst("video_codec", false, 32)), Woord(lezer.Tekst("video_profile", false, 48)),
            bereik, lezer.Geheel("dv_profile", false, 0, 10), Woord(lezer.Tekst("audio_codec", false, 32)), lezer.Geheel("audio_channels", false, 1, 16),
            Woord(lezer.Tekst("subtitle_format", false, 32)), lezer.Geheel("max_height", false, 1, 8640));
        lezer.Klaar();
        return sleutel;
    }

    /// <summary>Een regelscope met alleen een videobereik of een audiocodec (de rest leeg = elke waarde).</summary>
    public static string Scope(string? videoBereik = null, string? audioCodec = null) =>
        Sleutel(null, null, null, videoBereik, null, audioCodec, null, null, null);

    /// <summary>Of een combinatie binnen een scope valt: elk gevuld veld van de scope is gelijk.</summary>
    public static bool Valt(string scope, string combinatie)
    {
        var s = (JsonObject)JsonNode.Parse(scope)!;
        var c = (JsonObject)JsonNode.Parse(combinatie)!;
        return s.All(p => p.Value is null || JsonNode.DeepEquals(p.Value, c[p.Key]));
    }

    /// <summary>De upstream-redenen als vaste namen, gesorteerd en met komma's.</summary>
    public static string Redenen(TranscodeReason redenen) => string.Join(',', Enum.GetValues<TranscodeReason>()
        .Where(r => r != 0 && redenen.HasFlag(r)).Select(r => r.ToString()).Order(StringComparer.Ordinal));

    private static string Sleutel(string? container, string? videoCodec, string? profiel, string? bereik, int? dv, string? audioCodec, int? kanalen, string? ondertitel, int? hoogte) =>
        new JsonObject
        {
            ["container"] = container,
            ["video_codec"] = videoCodec,
            ["video_profile"] = profiel,
            ["video_range"] = bereik,
            ["dv_profile"] = dv,
            ["audio_codec"] = audioCodec,
            ["audio_channels"] = kanalen,
            ["subtitle_format"] = ondertitel,
            ["max_height"] = hoogte,
        }.ToJsonString(new JsonSerializerOptions());

    // Alleen korte, gewone woorden: een codecnaam, nooit vrije tekst die een titel kan bevatten.
    private static string? Woord(string? waarde)
    {
        if (string.IsNullOrWhiteSpace(waarde))
        {
            return null;
        }

        var woord = waarde.Trim().ToLowerInvariant();
        return woord.Length <= 48 && woord.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '+') ? woord : "anders";
    }
}
