using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>Hoofdstuk- en ondertitelsignalen en hun fusie met de audio-uitkomst (B03-074, JLT-53, JLT-57); alleen synthetische data.</summary>
public sealed class SegmentSignalenTests : IDisposable
{
    private readonly string _map = Path.Combine(Path.GetTempPath(), "jl-sig-" + Guid.NewGuid().ToString("N"));
    private static readonly Guid Ep = Guid.NewGuid();

    public SegmentSignalenTests() => Directory.CreateDirectory(_map);

    public void Dispose() => Directory.Delete(_map, true);

    [Theory]
    [InlineData("Previously on", MediaSegmentType.Recap)]
    [InlineData("Eerder in", MediaSegmentType.Recap)]
    [InlineData("Wat voorafging", MediaSegmentType.Recap)]
    [InlineData("Zenkai no Arasuji", MediaSegmentType.Recap)]
    [InlineData("Next time on", MediaSegmentType.Preview)]
    [InlineData("Yokoku", MediaSegmentType.Preview)]
    [InlineData("Opening", MediaSegmentType.Intro)]
    [InlineData("OP 2", MediaSegmentType.Intro)]
    [InlineData("Opuningu", MediaSegmentType.Intro)]
    [InlineData("Eindtitels", MediaSegmentType.Outro)]
    [InlineData("Ending", MediaSegmentType.Outro)]
    [InlineData("Endingu", MediaSegmentType.Outro)]
    public void HoofdstuknaamGeeftHetType(string naam, MediaSegmentType verwacht) => Assert.Equal(verwacht, HoofdstukSignalen.Type(naam));

    [Theory]
    [InlineData("Chapter 03")]
    [InlineData("Hoofdstuk 3")]
    [InlineData("12")]
    [InlineData("00:04:12")]
    [InlineData("Scene 7")]
    [InlineData("De bakkerij")]
    [InlineData("")]
    [InlineData(null)]
    public void DummyGenummerdeEnOnbekendeNamenGevenNiets(string? naam) => Assert.Null(HoofdstukSignalen.Type(naam));

    private static CueSpoor Spoor(string sleutel, bool extern_, params Cue[] cues) => new(sleutel, "nl", extern_, cues);

    private static System.Collections.Generic.Dictionary<Guid, CueAnalyse> Cues(CueSpoor b) => new() { [Ep] = new CueAnalyse(b, CueSignalen.Bewijs(b, 1200)) };

    private static AudioUitkomst Uitkomst(AudioSegment s, string rol) => new([s], [new AudioFamilie(0, rol, [new AudioLid(s.Id, s.Van, s.Tot)])]);

    [Fact]
    public void RecapZinVersterktEenRecapEnDeGrensBlijftDeAudiogrens()
    {
        var recap = new AudioSegment(Ep, MediaSegmentType.Recap, 0, 40, .6, 2, 0);
        var bron = Spoor("emb:1", false, new Cue(3, 5, "", "Previously on Testserie"));
        var uit = SegmentFusie.Fuseer(Uitkomst(recap, "recap"), Cues(bron));
        var s = Assert.Single(uit.Segmenten);
        Assert.True(s.Zekerheid > .6);
        Assert.Equal((0, 40), (s.Van, s.Tot));
    }

    [Fact]
    public void TerugkerendFragmentOpNulTotEenEnDertigMetDialoogWordtGeenIntro()
    {
        var intro = new AudioSegment(Ep, MediaSegmentType.Intro, 0, 31, .8, 2, 0);
        var dialoog = Spoor("emb:1", false, Enumerable.Range(0, 10).Select(i => new Cue(i * 3.1, i * 3.1 + 3, "", "Dit is een zin.")).ToArray());
        var uit = SegmentFusie.Fuseer(Uitkomst(intro, "intro"), Cues(dialoog));
        Assert.Empty(uit.Segmenten);
        Assert.Contains(uit.Fragmenten, f => f.Id == Ep && f.Van == 0 && f.Tot == 31);
        Assert.Equal("recurring", Assert.Single(uit.Families).Rol);
    }

    [Fact]
    public void MuziekcuesVersterkenEenIntroZonderDeGrensTeVerschuiven()
    {
        var intro = new AudioSegment(Ep, MediaSegmentType.Intro, 60, 90, .7, 2, 0);
        var muziek = Spoor("emb:1", false, new Cue(61, 70, "", "♪ la la ♪"), new Cue(72, 88, "", "♪ la ♪"));
        var uit = SegmentFusie.Fuseer(Uitkomst(intro, "intro"), Cues(muziek));
        var s = Assert.Single(uit.Segmenten);
        Assert.True(s.Zekerheid > .7);
        Assert.Equal((60, 90), (s.Van, s.Tot));
    }

    [Theory]
    [InlineData(2.5, true)]
    [InlineData(-2.5, true)]
    [InlineData(40, false)]
    public void VerschovenOndertitelsVerschuivenNooitEenSegment(double verschuiving, bool versterkt)
    {
        var intro = new AudioSegment(Ep, MediaSegmentType.Intro, 60, 90, .7, 2, 0);
        var bron = Spoor("emb:1", false, new Cue(61 + verschuiving, 70 + verschuiving, "", "♪ la ♪"), new Cue(72 + verschuiving, 88 + verschuiving, "", "♪ la ♪"));
        var uit = SegmentFusie.Fuseer(Uitkomst(intro, "intro"), Cues(bron));
        var s = Assert.Single(uit.Segmenten);
        Assert.Equal((60, 90), (s.Van, s.Tot));
        Assert.Equal(versterkt, s.Zekerheid > .7);
    }

    [Fact]
    public void EenExtraExternSpoorVeranderdeGekozenBronNiet()
    {
        var ingebed = Spoor("emb:2", false, new Cue(1, 2, "", "Hallo"));
        var extern_ = Spoor("ext:abc", true, new Cue(1, 2, "", "Hoi"));
        Assert.Equal("emb:2", CueSignalen.KiesBron([ingebed], "nld")!.Sleutel);
        Assert.Equal("emb:2", CueSignalen.KiesBron([extern_, ingebed], "nld")!.Sleutel);
        Assert.Equal("emb:2", CueSignalen.KiesBron([ingebed, extern_, Spoor("ext:zzz", true, new Cue(1, 2, "", "x"))], null)!.Sleutel);
    }

    [Fact]
    public void MachinevertalingEnSporenZonderSleutelOfVlagTellenNiet()
    {
        static JsonObject S(string? sleutel, bool? machine) => new()
        {
            ["spoorsleutel"] = sleutel, ["machinevertaling"] = machine, ["taal"] = "nl",
            ["cues"] = new JsonArray(new JsonArray(1.0, 3.0, "", "Previously on X")),
        };

        var k = new JsonObject { ["cues"] = new JsonArray(S("emb:1", false), S("emb:2", true), S(null, false), S("emb:4", null)) };
        Assert.Equal(["emb:1"], CueSignalen.Sporen(k, 600).Select(s => s.Sleutel));
    }

    [Fact]
    public void MisvormdeSrtGeeftGeenFoutEnGeenBewijs()
    {
        var pad = Path.Combine(_map, "sintel_nl.srt");
        File.WriteAllBytes(pad, [0xFF, 0xFE, 0x00, 0x31, 0x0A, 0x30, 0x30, 0x3A, 0x3A, 0x2D, 0x2D, 0x3E, 0x0A, 0xC3]);
        var spoor = CueSignalen.LeesExtern(pad, "nl", 600);
        Assert.True(spoor is null || spoor.Cues.Count == 0);
        Assert.Empty(CueSignalen.LeesSrt("1\n99:99:99,999 --> 00:00:01,000\nx\n\nrommel\n\n", 600));
        Assert.Null(CueSignalen.LeesExtern(Path.Combine(_map, "bestaat-niet.srt"), "nl", 600));
    }

    [Fact]
    public void GeldigeSrtGeeftCuesEnEenMachinevertalingVanF3Niet()
    {
        var pad = Path.Combine(_map, "a.nl.srt");
        File.WriteAllText(pad, "1\n00:00:03,000 --> 00:00:05,500\nPreviously on Testserie\n");
        var spoor = CueSignalen.LeesExtern(pad, "nl", 600)!;
        Assert.True(spoor.Extern);
        Assert.Equal(3, Assert.Single(spoor.Cues).Van);
        var machine = Path.Combine(_map, "a.Machinevertaling.nl.srt");
        File.Copy(pad, machine);
        Assert.Null(CueSignalen.LeesExtern(machine, "nl", 600));
    }
}
