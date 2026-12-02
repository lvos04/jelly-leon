using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-11 (B03-051): de beslisregels van niveau 0, 1 en 1,5 op opgenomen uitvoer van de werker (ffprobe en ffmpeg op de
/// QC-0-fixtures). De plugin start zelf niets; deze tests voeren alleen de opgenomen feiten in.
/// </summary>
public sealed class DetectieTests
{
    private static JsonObject Fixture(string naam) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", naam + ".json")))!.AsObject();

    [Fact]
    public void Afgekapt70Procent_GeeftTruncatedHoog()
    {
        var uit = Detectie.Niveau1(Fixture("afgekapt-70pct"));

        var vondst = Assert.Single(uit, b => b.Type == "truncated");
        Assert.Equal(("hoog", "video"), (vondst.Ernst, vondst.Categorie));
        Assert.True(vondst.VraagtVerificatie);
        Assert.True(vondst.Metingen["last_decoded_s"]!.GetValue<double>() < vondst.Metingen["container_s"]!.GetValue<double>() - Detectie.StaartMarge);
    }

    [Fact]
    public void ZonderAudio_GeeftNoAudioTrackHoog()
    {
        var vondst = Assert.Single(Detectie.Niveau1(Fixture("zonder-audio")));

        Assert.Equal(("no_audio_track", "hoog"), (vondst.Type, vondst.Ernst));
    }

    [Fact]
    public void Mp4ZonderMoov_GeeftContainerErrorHoogUitDeDemuxer()
    {
        var vondst = Assert.Single(Detectie.Niveau1(Fixture("mp4-container")));

        Assert.Equal(("container_error", "hoog", "demuxer"), (vondst.Type, vondst.Ernst, vondst.LogBron));
    }

    [Fact]
    public void Mp4Afgekapt_WordtOokAlsAfgekaptHerkend()
    {
        Assert.Contains(Detectie.Niveau1(Fixture("mp4-afgekapt")), b => b.Type is "truncated" or "container_error" && b.Ernst == "hoog");
    }

    [Fact]
    public void BeschadigdMidden_GeeftDecodeErrorMetBereik()
    {
        var vondst = Assert.Single(Detectie.Niveau1(Fixture("beschadigd-midden")), b => b.Type == "decode_error");

        Assert.Equal("decoder", vondst.LogBron);
        Assert.NotEmpty(vondst.Bereiken);
    }

    [Fact]
    public void GezondBestand_GeeftGeenHoogOfMiddel()
    {
        var uit = Detectie.Niveau1(Fixture("referentie"));

        Assert.DoesNotContain(uit, b => b.Ernst is "hoog" or "middel");
    }

    [Fact]
    public void OnbekendVoorvoegselInDeLog_IsEenHarde_Fout()
    {
        var f = Fixture("referentie");
        f["vensters"]![0]!["regels"] = new JsonArray("[bestaatniet-xyz!! @ 0x1] iets");

        Assert.Throws<OnbekendVoorvoegselException>(() => Detectie.Niveau1(f));
    }

    [Theory]
    [InlineData("<media>: Invalid data found when processing input", false, "demuxer")]
    [InlineData("[mov,mp4,m4a,3gp,3g2,mj2 @ 0x5e4f84cd22c0] moov atom not found", true, "demuxer")]
    [InlineData("[h264 @ 0x1234] error while decoding MB 3 4", false, "decoder")]
    [InlineData("[vost#0:0/wrapped_avframe @ 0x1] Error submitting a packet", false, "output")]
    public void LogBron_KentDeDrieBronnen(string regel, bool probe, string verwacht) => Assert.Equal(verwacht, Detectie.LogBron(regel, probe));

    [Fact]
    public void Niveau0_VindtOntbrekendSpoorEnOnbekendeTaal()
    {
        var geen = Detectie.Niveau0([new("video", "h264", "eng")]);
        var und = Detectie.Niveau0([new("video", "h264", null), new("audio", "ac3", "und"), new("subtitle", "subrip", null)]);
        var zonderVideo = Detectie.Niveau0([new("audio", "ac3", "eng")]);

        Assert.Equal(["no_audio_track"], geen.Select(b => b.Type));
        Assert.Equal(["audio_language_unknown", "subtitle_language_unknown"], und.Select(b => b.Reden));
        Assert.All(und, b => Assert.Equal("onbekend", b.Ernst));
        Assert.Contains(zonderVideo, b => b.Type == "container_error" && b.Reden == "no_video_track");
        Assert.Empty(Detectie.Niveau0([new("video", "h264", "eng"), new("audio", "ac3", "eng"), new("subtitle", "subrip", "nld")]));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("0,1,1.5")]
    [InlineData("1,1.5")]
    public void EenSteekproef_IsNooitVolledigGecontroleerd(string niveaus)
    {
        var label = Detectie.Label(niveaus.Split(','));

        Assert.Equal("steekproef, geen volledige controle", label);
        Assert.DoesNotContain("volledig gecontroleerd", label, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("not_found", "file_vanished")]
    [InlineData("media_changed", "file_changed")]
    [InlineData("media_read_failed", "media_read_failed")]
    [InlineData("dependency_unavailable", "toolkit_unavailable")]
    [InlineData("media_decode_failed", "media_decode_failed")]
    [InlineData("iets_anders", "worker_failed")]
    public void MislukteWerker_IsOnbekendMetReden_NooitGroen(string code, string reden)
    {
        var b = Detectie.Niet(code);

        Assert.Equal(("not_checkable", "onbekend", reden), (b.Type, b.Ernst, b.Reden));
    }

    // ---- Niveau 2 (S-G3-12, B03-052): opgenomen feiten van de echte werker (jelly-leon-image, ffmpeg 8.1) op de QC-0-fixtures. ----
    private static IReadOnlyList<Bevinding> V2(string naam)
    {
        var f = Fixture(naam);
        return Detectie.Niveau2(f, [f["volledig"]!.AsObject()]);
    }

    [Fact]
    public void Niveau2_BeschadigdMidden_GeeftEenGelokaliseerdeDecodeErrorBinnenEenSeconde()
    {
        var vondst = Assert.Single(V2("v2-beschadigd-midden"), b => b.Type == "decode_error" && b.Ernst == "hoog");

        Assert.Equal(("video", "decoder", "2"), (vondst.Categorie, vondst.LogBron, vondst.Niveau));
        Assert.True(vondst.Gelokaliseerd);
        Assert.InRange(vondst.Bereiken[0].Van, 32.54 - 1.0, 32.83 + 1.0); // grondwaarheid: de beschadigde pakketten van 32,54-32,83 s
    }

    [Fact]
    public void Niveau2_Referentie_GeeftGeenHoogOfMiddel_EnHetStilleLfeKanaalTeltNiet()
    {
        var uit = V2("v2-referentie");

        Assert.DoesNotContain(uit, b => b.VraagtVerificatie);
        Assert.Contains(uit, b => b.Type == "black_segment" && b.Ernst == "aanwijzing");
        Assert.Contains(uit, b => b.Type == "frozen_segment" && b.Ernst == "aanwijzing");
        Assert.DoesNotContain(uit, b => b.Type is "channel_silent" or "silent_track");
    }

    [Fact]
    public void Niveau2_StilteMetHardeRanden_IsAudioDropoutMiddel_RelatiefAanDeStarttijd()
    {
        var vondst = Assert.Single(V2("v2-stilte"), b => b.Type == "audio_dropout");

        Assert.Equal(("middel", "audio"), (vondst.Ernst, vondst.Categorie));
        Assert.InRange(vondst.Bereiken[0].Van, 24.88 - 0.5, 24.88 + 0.5); // grondwaarheid 24,88-32,97 s (container start op 0,125 s)
        Assert.InRange(vondst.Bereiken[0].Tot, 32.97 - 0.5, 32.97 + 0.5);
    }

    [Fact]
    public void Niveau2_Clipping_IsMiddelAlleenBijAfgeplatteSeconden()
    {
        // Opname: piek 0 dBFS bij RMS -15 tot -19 (crestfactor > 6 dB): zo klinkt ook een luid gemasterde film, dus geen clipping.
        Assert.DoesNotContain(V2("v2-clipping"), b => b.Type == "audio_clipping");

        var f = Fixture("v2-clipping");
        foreach (var seconde in f["volledig"]!["luid"]!.AsArray().Where(l => l![0]!.GetValue<double>() is >= 40 and <= 42.5))
        {
            seconde![2] = -2.0; // afgeplat: RMS vlak onder de piek
        }

        var vondst = Assert.Single(Detectie.Niveau2(f, [f["volledig"]!.AsObject()]), b => b.Type == "audio_clipping");
        Assert.Equal("middel", vondst.Ernst);
        Assert.All(vondst.Bereiken, r => Assert.InRange(r.Van, 40.0 - 1, 43.0));
    }

    [Fact]
    public void Niveau2_InstapFoutenBlijvenAanwijzing_EnAistIsAudio()
    {
        static JsonObject Fout(string regel) => new() { ["t_s"] = 0.0, ["regel"] = regel };
        var f = Fixture("v2-referentie");
        var brok = f["volledig"]!.AsObject();
        brok["lokalisatie"] = new JsonObject { ["video_s"] = null, ["audio_s"] = null, ["regel_prefix"] = "[h264 @ 0x1]" }; // vóór het eerste pakket
        brok["fouten"] = new JsonArray(Fout("[h264 @ 0x1] [error] left block unavailable"), Fout("[h264 @ 0x2] [error] error while decoding MB 0 11"),
            Fout("[aac @ 0x3] [error] Number of bands (50) exceeds limit (42)."));
        var uit = Detectie.Niveau2(f, [brok]);
        Assert.DoesNotContain(uit, b => b.Type == "decode_error" && b.Ernst == "hoog");
        Assert.Contains(uit, b => b.Type == "decode_error" && b.Reden == "stream_start");

        brok["lokalisatie"] = new JsonObject { ["video_s"] = 6.9, ["audio_s"] = 6.8, ["regel_prefix"] = "[aac @ 0x1]" };
        brok["fouten"] = new JsonArray(Fout("[aac @ 0x1] [error] Reserved bit set."),
            Fout("[aist#0:1/aac @ 0x2] [dec:aac @ 0x3] [error] Error submitting packet to decoder: Invalid data found when processing input"));
        var audio = Assert.Single(Detectie.Niveau2(f, [brok]), b => b.Type == "decode_error");
        Assert.Equal(("audio", "hoog", 6.8), (audio.Categorie, audio.Ernst, audio.Bereiken[0].Van));
    }

    [Fact]
    public void Niveau1_HerhaalregelVanFfmpegIsGeenOnbekendVoorvoegsel()
    {
        var f = Fixture("v2-referentie");
        f["staart"]!["regels"] = new JsonArray("[libdav1d @ 0x1] Failed to parse temporal unit.", "    Last message repeated 1 times");
        Assert.DoesNotContain(Detectie.Niveau1(f), b => b.Reden == "log_prefix_unknown");
    }

    [Fact]
    public void Niveau2_AfgekaptEnZonderAudio_KomenUitDeStructuur()
    {
        Assert.Contains(V2("v2-afgekapt"), b => b.Type == "truncated" && b.Ernst == "hoog" && b.Niveau == "2");
        Assert.DoesNotContain(V2("v2-afgekapt"), b => b.Type == "container_error"); // "File ended prematurely" is al de afkapping
        Assert.Contains(V2("v2-zonder-audio"), b => b.Type == "no_audio_track" && b.Niveau == "2");
    }

    [Fact]
    public void Niveau2_StilleKanalen_SilentTrackEnChannelSilent()
    {
        var f = Fixture("v2-referentie");
        var brok = f["volledig"]!.AsObject();
        brok["kanalen"] = new JsonArray(null, null, null, null, null, null);
        Assert.Contains(Detectie.Niveau2(f, [brok]), b => b.Type == "silent_track" && b.Ernst == "hoog");

        brok["kanalen"] = new JsonArray(-3.0, -95.0, -4.0, null, -20.0, -21.0);
        var stil = Assert.Single(Detectie.Niveau2(f, [brok]), b => b.Type == "channel_silent");
        Assert.Equal(("middel", "[1]"), (stil.Ernst, stil.Metingen["channels"]!.ToJsonString()));

        // Over twee brokken: een kanaal dat in één brok geluid geeft, is niet stil.
        var tweede = brok.DeepClone().AsObject();
        tweede["kanalen"] = new JsonArray(-3.0, -12.0, -4.0, null, -20.0, -21.0);
        Assert.DoesNotContain(Detectie.Niveau2(f, [brok, tweede]), b => b.Type == "channel_silent");
    }

    [Fact]
    public void Niveau2_AudioKorterDanBeeld_UitDeStaartVanHetLaatsteBrok()
    {
        var f = Fixture("v2-referentie");
        f["staart"]!["laatste_s"]!["1"] = 50.0;
        var vondst = Assert.Single(Detectie.Niveau2(f, [f["volledig"]!.AsObject()]), b => b.Type == "audio_shorter_than_video");
        Assert.Equal("middel", vondst.Ernst);

        f["staart"]!["laatste_s"]!.AsObject().Remove("1"); // geen audiopakket meer in de laatste 10 s
        Assert.Contains(Detectie.Niveau2(f, [f["volledig"]!.AsObject()]), b => b.Type == "audio_shorter_than_video");

        f["staart"]!["laatste_s"]!["1"] = 61.0; // 1 s korter: binnen de marge
        Assert.DoesNotContain(Detectie.Niveau2(f, [f["volledig"]!.AsObject()]), b => b.Type == "audio_shorter_than_video");
    }

    [Fact]
    public void Niveau2_AudioDecodeerfout_HeeftCategorieAudio_EnEenOnbekendVoorvoegselGooit()
    {
        var f = Fixture("v2-referentie");
        var brok = f["volledig"]!.AsObject();
        brok["fouten"] = new JsonArray(new JsonObject { ["t_s"] = 10.0, ["regel"] = "[aac @ 0x55aa] [error] Number of bands (57) exceeds limit (51)." });
        brok["lokalisatie"] = new JsonObject { ["video_s"] = 11.9, ["audio_s"] = 12.3 };
        var vondst = Assert.Single(Detectie.Niveau2(f, [brok]), b => b.Type == "decode_error");
        Assert.Equal(("audio", "hoog", 12.3), (vondst.Categorie, vondst.Ernst, vondst.Bereiken[0].Van));

        brok["fouten"] = new JsonArray(new JsonObject { ["t_s"] = 10.0, ["regel"] = "zonder voorvoegsel" });
        Assert.Throws<OnbekendVoorvoegselException>(() => Detectie.Niveau2(f, [brok]));
    }

    [Theory]
    [InlineData("5.1(side)", 3)]
    [InlineData("5.1", 3)]
    [InlineData("7.1", 3)]
    [InlineData("2.1", 2)]
    [InlineData("stereo", -1)]
    [InlineData("mono", -1)]
    [InlineData(null, -1)]
    public void Niveau2_LfeKanaal(string? indeling, int plek) => Assert.Equal(plek, Detectie.Lfe(indeling));

    [Fact]
    public void Niveau2_IsVolledig()
    {
        Assert.Equal("volledig", Detectie.Label(["0", "1.5", "2"]));
    }
}
