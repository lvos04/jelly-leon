using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using MediaBrowser.Model.Session;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// Wat een client kan en wat het scherm doet, zoals bevestigd door een proberapport (B03-067). <c>null</c> bij het scherm
/// betekent onbekend; onbekend telt nooit als bevestigd SDR.
/// </summary>
internal sealed record AfspeelInvoer(
    bool AdviesAan,
    string? VideoBereik,
    int? DvProfiel,
    string? VideoCodec,
    bool? SchermHdr,
    bool ClientTonemapt,
    bool ClientDv,
    bool ClientHdr10,
    bool ClientHlg,
    string? AudioCodec,
    int? AudioKanalen,
    IReadOnlySet<string> Doorgifte,
    int? MaxKanalen,
    string? OndertitelFormaat,
    bool ClientCanvas2d,
    bool ClientLibass);

/// <summary>Een toegepaste regel: een vaste code en een Nederlandse reden.</summary>
internal sealed record AfspeelRegel(string Code, string TekstNl);

/// <summary>
/// De uitkomst van de beslisregels. <c>Video</c>: <c>upstream</c>, <c>direct</c>, <c>direct_dv</c>, <c>hdr10_basis</c>,
/// <c>hlg_basis</c> of <c>tonemap</c> (met <c>Tonemap</c> <c>opencl</c>; nooit <c>vpp</c>). <c>Audio</c>: <c>upstream</c>, <c>direct</c>,
/// <c>passthrough</c>, <c>transcode</c> of <c>downmix</c>. <c>Ondertitel</c>: <c>upstream</c>, <c>geen</c>, <c>extern</c>, <c>client</c>
/// of <c>inbranden</c> (alleen met reden).
/// </summary>
internal sealed record AfspeelBesluit(string Video, string? Tonemap, string Audio, int? KanalenNaar, string Ondertitel, string? InbrandReden, IReadOnlyList<AfspeelRegel> Regels)
{
    /// <summary>Het besluit van een client zonder profieladvies: niets afwijkends, upstream beslist (zoals stock).</summary>
    public static readonly AfspeelBesluit Upstream = new("upstream", null, "upstream", null, "upstream", null, []);
}

/// <summary>
/// B03-067 (BOUWPLAN F5.3.5): beslisregels voor HDR/Dolby Vision, audio en ondertitels. Pure functie van de invoer: geen
/// opslag, geen start of weigering van een afspeelsessie. Zonder profieladvies (stock-native, onbekend, officiële app zonder
/// opt-in) is het besluit altijd <see cref="AfspeelBesluit.Upstream"/>.
/// </summary>
internal static class AfspeelRegels
{
    private static readonly string[] _tekstFormaten = ["srt", "subrip", "vtt", "webvtt", "text", "mov_text", "ttml", "microdvd", "subviewer"];
    private static readonly string[] _assFormaten = ["ass", "ssa"];
    private static readonly string[] _beeldFormaten = ["pgs", "pgssub", "hdmv_pgs_subtitle", "dvdsub", "dvd_subtitle", "vobsub", "dvbsub"];
    private static readonly string[] _doorgifteCodecs = ["ac3", "eac3", "dts", "truehd"];

    public static AfspeelBesluit Beslis(AfspeelInvoer i)
    {
        if (!i.AdviesAan)
        {
            return AfspeelBesluit.Upstream;
        }

        var regels = new List<AfspeelRegel>();
        var (video, tonemap) = Video(i, regels);
        var (audio, kanalen) = Audio(i, regels);
        var (ondertitel, reden) = Ondertitel(i, regels);
        return new AfspeelBesluit(video, tonemap, audio, kanalen, ondertitel, reden, regels);
    }

    private static (string Video, string? Tonemap) Video(AfspeelInvoer i, List<AfspeelRegel> regels)
    {
        string Meld(string video, string code, string tekst, string? tonemap = null)
        {
            regels.Add(new AfspeelRegel(code, tekst));
            return video + "|" + tonemap;
        }

        var bereik = i.VideoBereik ?? "SDR";
        var dv = i.DvProfiel;
        string keuze;
        if (bereik is "SDR" or "DOVIWithSDR" or "unknown")
        {
            return ("upstream", null);
        }

        if (dv == 7 || bereik == "DOVIWithEL")
        {
            // Geen regel voor DV-profiel 7: geen testbestand met licentie (JLT-47), dus upstream beslist.
            return ("upstream", null);
        }

        var dolby = bereik.StartsWith("DOVI", StringComparison.Ordinal);
        if (dolby && i.ClientDv)
        {
            keuze = Meld("direct_dv", "dv_direct", "Dolby Vision gaat rechtstreeks naar je apparaat, dat dit aankan.");
        }
        else if (dolby && dv == 5)
        {
            // Profiel 5 heeft geen HDR10-basislaag: alleen OpenCL met de RPU, nooit VPP.
            keuze = Meld("tonemap", "dv5_opencl", "Dolby Vision profiel 5 heeft geen HDR10-basislaag; het beeld wordt met OpenCL omgezet.", "opencl");
        }
        else if (dolby && (bereik == "DOVIWithHLG" || dv == 4))
        {
            keuze = i.ClientHlg
                ? Meld("hlg_basis", "dv84_hlg", "De Dolby Vision-laag wordt weggelaten en de HLG-basis gebruikt, die je apparaat aankan.")
                : TonemapAlsScherm(i, regels, "dv84_tonemap", "Je apparaat kan geen Dolby Vision of HLG; het beeld wordt omgezet.");
        }
        else if (dolby)
        {
            // Profiel 8.1 en AV1 profiel 10: HDR10-basislaag waar HDR10 bevestigd is.
            var code = i.VideoCodec == "av1" || dv == 10 ? "av1dv10" : "dv81";
            keuze = i.ClientHdr10
                ? Meld("hdr10_basis", code + "_hdr10", "De Dolby Vision-laag wordt weggelaten en de HDR10-basis gebruikt, die je apparaat aankan.")
                : TonemapAlsScherm(i, regels, code + "_tonemap", "Je apparaat kan geen Dolby Vision of HDR10; het beeld wordt omgezet.");
        }
        else
        {
            var steunt = bereik == "HLG" ? i.ClientHlg : i.ClientHdr10;
            keuze = steunt
                ? "direct|"
                : TonemapAlsScherm(i, regels, "hdr_tonemap", "Je apparaat kan deze HDR niet tonen; het beeld wordt omgezet.");
        }

        var delen = keuze.Split('|');
        // Een HDR-uitvoer naar een bevestigd SDR-scherm krijgt altijd tonemapping, tenzij de client dat zelf doet.
        if (delen[0] is "direct" or "direct_dv" or "hdr10_basis" or "hlg_basis" && i.SchermHdr == false)
        {
            if (i.ClientTonemapt)
            {
                regels.Add(new AfspeelRegel("client_tonemapt", "Je apparaat zet de HDR zelf om naar SDR."));
                return (delen[0], null);
            }

            if (delen[0] != "direct")
            {
                regels.RemoveAt(regels.Count - 1); // de regel van de vervallen keuze
            }

            regels.Add(new AfspeelRegel("scherm_sdr_tonemap", "Je scherm is SDR; het beeld wordt omgezet."));
            return ("tonemap", "opencl");
        }

        return (delen[0], delen.Length > 1 && delen[1].Length > 0 ? delen[1] : null);
    }

    // Tonemapping alleen als het scherm bevestigd SDR is en de client niet zelf tonemapt; anders beslist upstream.
    private static string TonemapAlsScherm(AfspeelInvoer i, List<AfspeelRegel> regels, string code, string tekst)
    {
        if (i.SchermHdr == false && !i.ClientTonemapt)
        {
            regels.Add(new AfspeelRegel(code, tekst));
            return "tonemap|opencl";
        }

        return "upstream|";
    }

    private static (string Audio, int? Kanalen) Audio(AfspeelInvoer i, List<AfspeelRegel> regels)
    {
        var codec = i.AudioCodec?.ToLowerInvariant();
        if (codec is null)
        {
            return ("upstream", null);
        }

        if (_doorgifteCodecs.Contains(codec, StringComparer.Ordinal) && i.Doorgifte.Contains(codec))
        {
            regels.Add(new AfspeelRegel("audio_doorgifte", "Je apparaat heeft doorgifte van dit geluid bevestigd; het geluid blijft ongewijzigd."));
            return ("passthrough", i.AudioKanalen);
        }

        if (i.MaxKanalen is not { } max || i.AudioKanalen is not { } kanalen)
        {
            // Geen gemeten maximum: niets aannemen, upstream beslist.
            return ("upstream", null);
        }

        if (kanalen <= max)
        {
            regels.Add(new AfspeelRegel("audio_kanalen_behouden", $"Het geluid wordt omgezet met behoud van alle {kanalen} kanalen."));
            return (_doorgifteCodecs.Contains(codec, StringComparer.Ordinal) ? "transcode" : "direct", kanalen);
        }

        regels.Add(new AfspeelRegel("audio_downmix", $"Je apparaat speelt hooguit {max} kanalen; het geluid wordt van {kanalen} naar {max} kanalen omgezet."));
        return ("downmix", max);
    }

    private static (string Ondertitel, string? Reden) Ondertitel(AfspeelInvoer i, List<AfspeelRegel> regels)
    {
        var formaat = i.OndertitelFormaat?.ToLowerInvariant();
        if (formaat is null)
        {
            return ("geen", null);
        }

        if (_tekstFormaten.Contains(formaat, StringComparer.Ordinal))
        {
            regels.Add(new AfspeelRegel("ondertitel_extern", "Tekstondertitels komen los van het beeld; ze worden nooit ingebrand."));
            return ("extern", null);
        }

        var ass = _assFormaten.Contains(formaat, StringComparer.Ordinal);
        if (!ass && !_beeldFormaten.Contains(formaat, StringComparer.Ordinal))
        {
            return ("upstream", null);
        }

        if (ass ? i.ClientLibass : i.ClientCanvas2d)
        {
            regels.Add(new AfspeelRegel("ondertitel_client", "Je apparaat toont deze ondertitels zelf, zonder ze in het beeld te branden."));
            return ("client", null);
        }

        var reden = ass
            ? "Je apparaat kan geen ASS-ondertitels tonen; ze worden als laatste stap ingebrand."
            : "Je apparaat kan geen beeldondertitels (PGS of VobSub) tonen; ze worden als laatste stap ingebrand.";
        regels.Add(new AfspeelRegel("ondertitel_inbranden", reden));
        return ("inbranden", reden);
    }

    /// <summary>Uit de gemeten combinatie, het laatste proberapport (of niets) en de opt-in-stand.</summary>
    public static AfspeelInvoer Invoer(bool adviesAan, JsonObject combinatie, JsonObject? rapport)
    {
        var resultaten = (rapport?["results"] as JsonArray ?? []).OfType<JsonObject>().Where(r => (bool?)r["supported"] == true)
            .Select(r => r["config"] as JsonObject ?? []).ToList();
        bool Steunt(Func<JsonObject, bool> past) => resultaten.Any(past);
        var doorgifte = (rapport?["audio"]?["passthrough"] as JsonArray ?? []).Select(p => ((string?)p)?.ToLowerInvariant()).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new AfspeelInvoer(
            adviesAan,
            (string?)combinatie["video_range"],
            (int?)combinatie["dv_profile"],
            (string?)combinatie["video_codec"],
            (bool?)rapport?["display"]?["dynamic_range_high"],
            ClientTonemapt: false, // shortcut: het proberapport kent geen tonemapveld; pas aan zodra een client dit bevestigt
            Steunt(c => ((string?)c["content_type"] ?? string.Empty).Contains("dvh", StringComparison.OrdinalIgnoreCase)
                || ((string?)c["content_type"] ?? string.Empty).Contains("dav1", StringComparison.OrdinalIgnoreCase)),
            Steunt(c => (string?)c["transfer_function"] == "pq"),
            Steunt(c => (string?)c["transfer_function"] == "hlg"),
            (string?)combinatie["audio_codec"],
            (int?)combinatie["audio_channels"],
            doorgifte,
            (int?)rapport?["audio"]?["max_channel_count"],
            (string?)combinatie["subtitle_format"],
            (bool?)rapport?["subtitles"]?["canvas2d"] == true,
            (bool?)rapport?["subtitles"]?["libass"] == true);
    }

    /// <summary>Nederlandse tekst bij elke upstream-reden (<see cref="TranscodeReason"/>); onbekende namen krijgen een neutrale tekst.</summary>
    public static string RedenNl(string naam) => naam switch
    {
        "ContainerNotSupported" => "Je apparaat kan dit bestandsformaat niet afspelen.",
        "VideoCodecNotSupported" => "Je apparaat kan deze videocodec niet afspelen.",
        "AudioCodecNotSupported" => "Je apparaat kan deze geluidscodec niet afspelen.",
        "SubtitleCodecNotSupported" => "Je apparaat kan deze ondertitels niet zelf tonen.",
        "AudioIsExternal" => "Het geluid zit in een apart bestand.",
        "SecondaryAudioNotSupported" => "Je apparaat kan geen tweede geluidsspoor afspelen.",
        "VideoProfileNotSupported" => "Je apparaat ondersteunt dit videoprofiel niet.",
        "VideoLevelNotSupported" => "Je apparaat ondersteunt dit videoniveau niet.",
        "VideoResolutionNotSupported" => "Je apparaat ondersteunt deze resolutie niet.",
        "VideoBitDepthNotSupported" => "Je apparaat ondersteunt deze kleurdiepte niet.",
        "VideoFramerateNotSupported" => "Je apparaat ondersteunt dit aantal beelden per seconde niet.",
        "RefFramesNotSupported" => "Je apparaat ondersteunt dit aantal referentiebeelden niet.",
        "AnamorphicVideoNotSupported" => "Je apparaat ondersteunt anamorfisch beeld niet.",
        "InterlacedVideoNotSupported" => "Je apparaat ondersteunt interlaced beeld niet.",
        "AudioChannelsNotSupported" => "Je apparaat speelt minder geluidskanalen af dan dit bestand heeft.",
        "AudioProfileNotSupported" => "Je apparaat ondersteunt dit geluidsprofiel niet.",
        "AudioSampleRateNotSupported" => "Je apparaat ondersteunt deze samplefrequentie niet.",
        "AudioBitDepthNotSupported" => "Je apparaat ondersteunt deze geluidsdiepte niet.",
        "AudioBitrateNotSupported" => "Je apparaat ondersteunt deze geluidsbitrate niet.",
        "ContainerBitrateExceedsLimit" => "De bitrate is hoger dan je verbinding of instelling toestaat.",
        "VideoBitrateNotSupported" => "Je apparaat ondersteunt deze videobitrate niet.",
        "VideoRangeTypeNotSupported" => "Je apparaat of scherm ondersteunt dit HDR-formaat niet.",
        "VideoRotationNotSupported" => "Je apparaat ondersteunt de draaiing van dit beeld niet.",
        "UnknownVideoStreamInfo" => "De server kent de eigenschappen van het beeld niet.",
        "UnknownAudioStreamInfo" => "De server kent de eigenschappen van het geluid niet.",
        "VideoCodecTagNotSupported" => "Je apparaat ondersteunt deze videotag niet.",
        "DirectPlayError" => "Rechtstreeks afspelen lukte niet; de server zet het om.",
        "StreamCountExceedsLimit" => "Het aantal streams is hoger dan je apparaat toestaat.",
        "ContainerNotSupportedByStream" => "Het bestandsformaat is niet geschikt voor deze stream.",
        _ => "De server zette het afspelen om.",
    };

    /// <summary>De Nederlandse redenen bij de upstream-namen, in dezelfde volgorde.</summary>
    public static IEnumerable<string> RedenenNl(IEnumerable<string> namen) => namen.Select(RedenNl);

    /// <summary>Of een naam een bekende <see cref="TranscodeReason"/> is (voor de contracttest U10).</summary>
    public static bool IsBekend(string naam) => naam is not "" && Enum.TryParse<TranscodeReason>(naam, out _);
}
