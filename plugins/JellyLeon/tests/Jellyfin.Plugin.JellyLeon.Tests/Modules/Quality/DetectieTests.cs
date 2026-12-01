using System;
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
    [InlineData("iets_anders", "worker_failed")]
    public void MislukteWerker_IsOnbekendMetReden_NooitGroen(string code, string reden)
    {
        var b = Detectie.Niet(code);

        Assert.Equal(("not_checkable", "onbekend", reden), (b.Type, b.Ernst, b.Reden));
    }
}
