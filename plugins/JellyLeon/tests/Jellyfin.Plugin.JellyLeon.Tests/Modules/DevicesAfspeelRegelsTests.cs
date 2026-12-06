using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Model.Session;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>S-G4-08 (B03-067, serverdeel): HDR/DV-, audio- en ondertitelregels en de uitleg "Waarom?" (E5), met negatief a t/m d.</summary>
public sealed class DevicesAfspeelRegelsTests : IDisposable
{
    private const string Rapport = """
        {"suite_version":"1.0","client":{"name":"Jelly Leon Web","version":"2.1.0","role":"ROL","layout":"tv"},
         "results":[{"config":{"type":"media-source","content_type":"video/mp4; codecs=\"hvc1\"","transfer_function":"pq"},"supported":true,"smooth":true,"power_efficient":null,"method":"mediaCapabilities"}],
         "display":{"dynamic_range_high":false},"audio":{"max_channel_count":2,"passthrough":[]},"subtitles":{"canvas2d":false,"libass":false},
         "measured_at":"2026-11-30T10:00:00Z"}
        """;

    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _ik = Guid.Parse("51515151-3434-4565-8787-909090909095");

    public DevicesAfspeelRegelsTests()
    {
        _h.Schakelaars.Zet("devices", true);
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false, ApparaatId: "tv-slaapkamer-1");
    }

    public void Dispose() => _h.Dispose();

    private DevicesModule Module => _h.Dienst<DevicesModule>();

    private static string[] Sleutel(string? ifMatch = null) => ifMatch is null ? ["Idempotency-Key: " + Guid.NewGuid()] : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    private static AfspeelInvoer Invoer(string? bereik = "HDR10", int? dv = null, string? codec = "hevc", bool? scherm = false, bool tonemapt = false, bool clientDv = false,
        bool hdr10 = false, bool hlg = false, string? audio = null, int? kanalen = null, string[]? doorgifte = null, int? max = null, string? ondertitel = null, bool canvas = false, bool libass = false) =>
        new(true, bereik, dv, codec, scherm, tonemapt, clientDv, hdr10, hlg, audio, kanalen, (doorgifte ?? []).ToHashSet(), max, ondertitel, canvas, libass);

    private static IEnumerable<bool> Bools => [false, true];

    // a: profiel 5 krijgt nooit VPP, bij elke client en elk scherm; zonder DV-client altijd OpenCL.
    [Fact]
    public void Dv5_KrijgtNooitVppEnZonderDvClientOpenCl()
    {
        var geteld = 0;
        foreach (var scherm in new bool?[] { null, false, true })
            foreach (var dv in Bools)
                foreach (var h10 in Bools)
                    foreach (var hlg in Bools)
                        foreach (var tm in Bools)
                        {
                            var b = AfspeelRegels.Beslis(Invoer("DOVI", 5, "hevc", scherm, tm, dv, h10, hlg));
                            geteld++;
                            Assert.NotEqual("vpp", b.Tonemap);
                            Assert.DoesNotContain("vpp", b.Regels.Select(r => r.Code));
                            var verwacht = dv && (scherm != false || tm) ? "direct_dv" : "tonemap";
                            Assert.Equal(verwacht, b.Video);
                            if (verwacht == "tonemap")
                            {
                                Assert.Equal("opencl", b.Tonemap);
                                Assert.Contains(b.Regels, r => r.Code == (dv ? "scherm_sdr_tonemap" : "dv5_opencl"));
                                Assert.DoesNotContain(b.Regels, r => r.Code == "dv_direct");
                            }
                        }

        Assert.Equal(48, geteld);
    }

    // b: geen HDR-uitvoer naar een bevestigd SDR-scherm zonder client-tonemapping.
    [Theory]
    [InlineData("HDR10", null, true, false, false)]
    [InlineData("HDR10Plus", null, true, false, false)]
    [InlineData("HLG", null, false, true, false)]
    [InlineData("DOVIWithHDR10", 8, true, false, true)]
    [InlineData("DOVIWithHLG", 8, false, true, true)]
    [InlineData("DOVIWithHDR10", 10, true, false, true)]
    public void HdrNaarBevestigdSdrScherm_KrijgtAltijdTonemapping(string bereik, int? dv, bool hdr10, bool hlg, bool clientDv)
    {
        foreach (var dvClient in clientDv ? Bools : [false])
            foreach (var h10 in hdr10 ? Bools : [false])
                foreach (var h in hlg ? Bools : [false])
                {
                    var b = AfspeelRegels.Beslis(Invoer(bereik, dv, dv == 10 ? "av1" : "hevc", scherm: false, tonemapt: false, clientDv: dvClient, hdr10: h10, hlg: h));
                    Assert.Equal("tonemap", b.Video);
                    Assert.Equal("opencl", b.Tonemap);
                }

        // De client die zelf tonemapt krijgt de HDR zonder servertonemapping.
        var zelf = AfspeelRegels.Beslis(Invoer(bereik, dv, dv == 10 ? "av1" : "hevc", scherm: false, tonemapt: true, hdr10: true, hlg: true));
        Assert.NotEqual("tonemap", zelf.Video);
        Assert.Contains(zelf.Regels, r => r.Code == "client_tonemapt");
    }

    [Fact]
    public void Tonemapping_AlleenBijBevestigdSdrScherm()
    {
        // Scherm onbekend of HDR: een HDR10-bron zonder client-HDR10 krijgt geen servertonemapping van de regels.
        Assert.Equal("upstream", AfspeelRegels.Beslis(Invoer("HDR10", scherm: null)).Video);
        Assert.Equal("upstream", AfspeelRegels.Beslis(Invoer("HDR10", scherm: true)).Video);
        Assert.Equal("direct", AfspeelRegels.Beslis(Invoer("HDR10", scherm: true, hdr10: true)).Video);
    }

    [Fact]
    public void DvProfielen_KiezenDeJuisteBasislaag()
    {
        Assert.Equal("direct_dv", AfspeelRegels.Beslis(Invoer("DOVIWithHDR10", 8, clientDv: true, scherm: true)).Video);
        var p81 = AfspeelRegels.Beslis(Invoer("DOVIWithHDR10", 8, hdr10: true, scherm: true));
        Assert.Equal("hdr10_basis", p81.Video);
        Assert.Contains(p81.Regels, r => r.Code == "dv81_hdr10");
        var p84 = AfspeelRegels.Beslis(Invoer("DOVIWithHLG", 8, hlg: true, scherm: true));
        Assert.Equal("hlg_basis", p84.Video);
        var av1 = AfspeelRegels.Beslis(Invoer("DOVIWithHDR10", 10, "av1", hdr10: true, scherm: true));
        Assert.Equal("hdr10_basis", av1.Video);
        Assert.Contains(av1.Regels, r => r.Code == "av1dv10_hdr10");
        // 8.1 zonder bevestigde HDR10 en met SDR-scherm: tonemapping.
        Assert.Equal("tonemap", AfspeelRegels.Beslis(Invoer("DOVIWithHDR10", 8, scherm: false)).Video);
        // Profiel 7: geen testbestand met licentie, dus geen regel.
        Assert.Equal("upstream", AfspeelRegels.Beslis(Invoer("DOVIWithEL", 7, scherm: false)).Video);
        Assert.Empty(AfspeelRegels.Beslis(Invoer("SDR", scherm: false)).Regels);
    }

    [Fact]
    public void Audio_DoorgifteAlleenNaBevestiging_AndersKanalenBehoudenOfDownmix()
    {
        Assert.Equal("passthrough", AfspeelRegels.Beslis(Invoer(null, audio: "eac3", kanalen: 6, doorgifte: ["eac3"], max: 2)).Audio);
        var zonder = AfspeelRegels.Beslis(Invoer(null, audio: "eac3", kanalen: 6, max: 8));
        Assert.Equal(("transcode", 6), (zonder.Audio, zonder.KanalenNaar));
        var down = AfspeelRegels.Beslis(Invoer(null, audio: "truehd", kanalen: 8, max: 2));
        Assert.Equal(("downmix", 2), (down.Audio, down.KanalenNaar));
        Assert.Contains(down.Regels, r => r.Code == "audio_downmix" && r.TekstNl.Contains("8 naar 2", StringComparison.Ordinal));
        // Geen gemeten maximum: niets aannemen.
        Assert.Equal("upstream", AfspeelRegels.Beslis(Invoer(null, audio: "dts", kanalen: 6, max: null)).Audio);
        // Doorgifte van een andere codec telt niet.
        Assert.Equal("transcode", AfspeelRegels.Beslis(Invoer(null, audio: "dts", kanalen: 6, doorgifte: ["eac3"], max: 6)).Audio);
    }

    // c: tekstondertitels worden 0 keer ingebrand, bij elke client; Sintel (10 SRT) en ToS (NL en EN) op het corpus.
    [Fact]
    public void Tekstondertitels_NooitIngebrand()
    {
        var geteld = 0;
        foreach (var formaat in new[] { "subrip", "srt", "vtt", "webvtt", "mov_text", "text" })
            foreach (var canvas in Bools)
                foreach (var libass in Bools)
                {
                    geteld++;
                    var b = AfspeelRegels.Beslis(Invoer(null, ondertitel: formaat, canvas: canvas, libass: libass));
                    Assert.Equal("extern", b.Ondertitel);
                    Assert.Null(b.InbrandReden);
                }

        Assert.Equal(24, geteld);
        var sintel = Enumerable.Range(1, 10).Select(_ => AfspeelRegels.Beslis(Invoer(null, ondertitel: "subrip"))).ToList();
        Assert.All(sintel, b => Assert.NotEqual("inbranden", b.Ondertitel));
        Assert.All(new[] { "subrip", "subrip" }, f => Assert.Equal("extern", AfspeelRegels.Beslis(Invoer(null, ondertitel: f)).Ondertitel));
    }

    [Fact]
    public void AssEnPgs_ClientWaarMogelijk_InbrandenAlsLaatsteStapMetNederlandseReden()
    {
        Assert.Equal("client", AfspeelRegels.Beslis(Invoer(null, ondertitel: "ass", libass: true)).Ondertitel);
        Assert.Equal("client", AfspeelRegels.Beslis(Invoer(null, ondertitel: "hdmv_pgs_subtitle", canvas: true)).Ondertitel);
        foreach (var f in new[] { "ass", "ssa", "pgssub", "dvd_subtitle" })
        {
            var b = AfspeelRegels.Beslis(Invoer(null, ondertitel: f));
            Assert.Equal("inbranden", b.Ondertitel);
            Assert.Contains("ingebrand", b.InbrandReden, StringComparison.Ordinal);
        }
    }

    // d: zonder profieladvies is het besluit exact dat van stock, voor elke invoer.
    [Fact]
    public void ZonderAdvies_IsElkBesluitUpstream()
    {
        foreach (var bereik in new[] { "SDR", "HDR10", "HLG", "DOVI", "DOVIWithHDR10", "DOVIWithHLG" })
            foreach (var scherm in new bool?[] { null, false, true })
                foreach (var ondertitel in new[] { null, "subrip", "ass", "hdmv_pgs_subtitle" })
                {
                    var invoer = Invoer(bereik, 5, scherm: scherm, audio: "eac3", kanalen: 8, max: 2, ondertitel: ondertitel) with { AdviesAan = false };
                    Assert.Same(AfspeelBesluit.Upstream, AfspeelRegels.Beslis(invoer));
                }

        Assert.Empty(AfspeelBesluit.Upstream.Regels);
    }

    [Theory]
    [InlineData("stock_native")]
    [InlineData("official_app_serverweb")]
    [InlineData("unknown")]
    public async Task StockEnOfficieleAppZonderOptIn_KrijgenGeenAdviesGeenOptiesGeenRegels(string rol)
    {
        var probe = await _h.Roep("devices.self.probe", Rapport.Replace("ROL", rol, StringComparison.Ordinal), Sleutel());
        Assert.Equal(202, probe.Status);
        var advies = await _h.Roep("devices.self.advice");
        Assert.False((bool)advies.Json!["advice_active"]!);
        Assert.Empty(advies.Json["options"]!.AsObject());
        Assert.Empty(advies.Json["rules"]!.AsArray());

        Registreer("ps-d", "transcode", false, "VideoRangeTypeNotSupported", Combinatie("DOVI", 5));
        var uitleg = Module.Uitleg("ps-d", "tv-slaapkamer-1", _ik, false);
        Assert.Empty(uitleg["applied_rules"]!.AsArray());
        Assert.Empty(uitleg["rules_nl"]!.AsArray());
    }

    [Fact]
    public async Task Uitleg_AdviesAan_GeeftRegelsMetNederlandseRedenEnDebuggegevens()
    {
        var rapport = Rapport.Replace("ROL", "jelly_leon_web", StringComparison.Ordinal);
        await _h.Roep("devices.self.probe", rapport, Sleutel());
        var lane = new Lanetoewijzing("0000:03:00.0", "a310_class", "enc_hevc_2160", true, _h.Klok.Nu, _h.Klok.Nu, true);
        Registreer("ps-1", "transcode", true, "VideoRangeTypeNotSupported,AudioChannelsNotSupported", Combinatie("DOVI", 5), lane, audioDirect: false, kanalenNaar: 2, bitrate: 8000);
        var uit = await _h.Roep("playback.outcomes", """{"play_session_id":"ps-1","item_id":"i","method":"Transcode","outcome":"ok","bitrate_test_kbps":42000}""", Sleutel());
        Assert.Equal(202, uit.Status);

        var antwoord = await _h.Roep("playback.explain", pad: new() { ["playSessionId"] = "ps-1" });
        Assert.Equal(200, antwoord.Status);
        var u = antwoord.Json!;
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "AfspeelUitleg", u));
        Assert.Equal("jelly_leon_web", (string?)u["role"]);
        Assert.Equal(2, u["reasons_nl"]!.AsArray().Count);
        Assert.Contains("dv5_opencl", u["applied_rules"]!.AsArray().Select(r => (string?)r));
        Assert.Equal("a310_class", (string?)u["hardware"]!["lane_role"]);
        Assert.Equal("enc_hevc_2160", (string?)u["hardware"]!["work_class"]);
        Assert.Equal("planned", (string?)u["hardware"]!["routing"]);
        Assert.Equal(42000, u["bandwidth"]!["bitrate_test_kbps"]!.GetValue<int>());
        Assert.Equal(8000, u["bandwidth"]!["max_streaming_bitrate"]!.GetValue<int>());
        Assert.Equal("dolby_vision_converted", (string?)u["quality_label"]!["code"]);
        Assert.False((bool)u["feedback_requested"]!);
    }

    [Fact]
    public void Label_AlleenBijAfwijking_FeedbackAlleenBijMislukt()
    {
        // BG-29 a: origineel = geen label.
        Registreer("ps-o", "direct_play", false, string.Empty, Combinatie("SDR", null));
        var oorspronkelijk = Module.Uitleg("ps-o", "tv-slaapkamer-1", _ik, false);
        Assert.Null(oorspronkelijk["quality_label"]);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "AfspeelUitleg", oorspronkelijk));
        // Alleen het geluid omgezet: wel een label.
        Registreer("ps-g", "transcode", false, "AudioChannelsNotSupported", Combinatie("SDR", null), videoDirect: true, audioDirect: false, kanalenNaar: 2);
        Assert.Equal("audio_downmix", (string?)Module.Uitleg("ps-g", "tv-slaapkamer-1", _ik, false)["quality_label"]!["code"]);
        // Ingebrand: label met reden.
        Registreer("ps-b", "transcode", false, "SubtitleCodecNotSupported", Combinatie("SDR", null, "ass"));
        var b = Module.Uitleg("ps-b", "tv-slaapkamer-1", _ik, false);
        Assert.Equal("subtitle_burned_in", (string?)b["quality_label"]!["code"]);
        Assert.Equal("Encode", (string?)b["subtitle"]!["delivery"]);
        Assert.NotNull(b["subtitle"]!["burn_in_reason"]);
        // BG-29 b: feedback alleen als het afspelen mislukte.
        Assert.False((bool)b["feedback_requested"]!);
        Module.MeldClientUitkomst(_ik, "tv-slaapkamer-1", new ClientUitkomst("ps-b", "i", "transcode", "decode_error", null, null, null, null), _h.Klok.Nu);
        Assert.True((bool)Module.Uitleg("ps-b", "tv-slaapkamer-1", _ik, false)["feedback_requested"]!);
    }

    [Fact]
    public void ElkeUpstreamRedenHeeftEenEigenNederlandseTekst()
    {
        var namen = Enum.GetNames<TranscodeReason>().Where(n => n != "None").ToList();
        Assert.NotEmpty(namen);
        var neutraal = AfspeelRegels.RedenNl("OnbekendeReden");
        Assert.All(namen, n => Assert.NotEqual(neutraal, AfspeelRegels.RedenNl(n)));
    }

    private static string Combinatie(string bereik, int? dv, string? ondertitel = null) =>
        new JsonObject
        {
            ["container"] = "mkv",
            ["video_codec"] = "hevc",
            ["video_profile"] = null,
            ["video_range"] = bereik,
            ["dv_profile"] = dv,
            ["audio_codec"] = "eac3",
            ["audio_channels"] = 6,
            ["subtitle_format"] = ondertitel,
            ["max_height"] = 2160
        }.ToJsonString();

    private void Registreer(string sessie, string methode, bool hardware, string redenen, string combinatie, Lanetoewijzing? lane = null, bool videoDirect = false, bool audioDirect = true, int? kanalenNaar = null, long? bitrate = null) =>
        Module.RegistreerWaarneming(_ik, "tv-slaapkamer-1", "Jelly Leon Web", "2.1.0", sessie, "item-1",
            new Waarneming(methode, combinatie, redenen, hardware, methode == "transcode" ? (hardware ? "qsv" : "none") : null, methode != "transcode" || videoDirect, methode == "transcode",
                audioDirect, kanalenNaar, bitrate), _h.Klok.Nu, lane);
}
