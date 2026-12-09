using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>De vertaalpijplijn (S-P5-104, B03-045): geen cueverlies, tijdcodes letterlijk, opmaak en namen behouden, injectie als platte tekst.</summary>
public sealed class VertaalPijplijnTests
{
    private const string Bron = "\uFEFF1\r\n00:00:01,000 --> 00:00:02,500\r\n<i>Hello world.</i>\r\n\r\n"
        + "2\r\n00:00:03,000 --> 00:00:04,000\r\n{\\an8}I am going\r\n\r\n"
        + "3\r\n00:00:04,100 --> 00:00:05,000\r\nhome with Leonie.\r\n\r\n"
        + "4\r\n00:00:06,000 --> 00:00:07,000\r\n- Where are you?\r\n- Here.\r\n\r\n"
        + "5\r\n00:00:08,000 --> 00:00:09,000\r\n[door closes]\r\n\r\n"
        + "6\r\n00:00:10,000 --> 00:00:11,000\r\n♪ La la la ♪\r\n\r\n"
        + "7\r\n00:00:12,000 --> 00:00:13,000\r\n<script>alert(1)</script> <img src=x onerror=alert(1)> {\\p1}m 0 0 l 9 9\r\n\r\n"
        + "8\r\n00:00:14,000 --> 00:00:15,000\r\n\r\n\r\n"
        + "9\r\n00:00:16,000 --> 00:00:17,000\r\n<b>Yes</b>, <font color=\"#ff0000\">No</font>\r\n";

    /// <summary>Een deterministische "vertaling" (mock): hoofdletters, plaatshouders blijven staan.</summary>
    private static Dictionary<string, string> Vertaal(VertaalPlan plan, Func<string, string>? anders = null) =>
        plan.Segmenten.ToDictionary(s => s.Id, s => (anders ?? (t => t.ToUpperInvariant()))(s.Tekst), StringComparer.Ordinal);

    [Fact]
    public void Lees_GeenCueVerlies_TijdcodesLetterlijk()
    {
        var cues = VertaalPijplijn.Lees(Bron)!;
        Assert.Equal(9, cues.Count);
        Assert.Equal("00:00:01,000 --> 00:00:02,500", cues[0].Tijd);
        Assert.Equal(string.Empty, cues[7].Tekst);
        Assert.Equal("- Where are you?\n- Here.", cues[3].Tekst);
    }

    [Fact]
    public void Lees_BlokZonderTijdregel_HoortBijDeVorigeCue()
    {
        var cues = VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nEen\n\nlosse regel\n\n2\n00:00:03,000 --> 00:00:04,000\nTwee\n")!;
        Assert.Equal(2, cues.Count);
        Assert.Equal("Een\nlosse regel", cues[0].Tekst);
        Assert.Null(VertaalPijplijn.Lees("geen ondertitel"));
    }

    [Fact]
    public void Bouw_ZelfdeAantalCues_TijdcodesEnOpmaakBehouden()
    {
        var cues = VertaalPijplijn.Lees(Bron)!;
        var plan = VertaalPijplijn.Plan(cues, ["Leonie"]);
        var uit = VertaalPijplijn.Bouw(plan, Vertaal(plan))!;
        var terug = VertaalPijplijn.Lees(uit.Srt)!;

        Assert.Equal(cues.Count, terug.Count);
        Assert.Equal(cues.Select(c => c.Tijd), terug.Select(c => c.Tijd));
        Assert.Equal("<i>HELLO WORLD.</i>", terug[0].Tekst); // geheel cursief blijft cursief
        Assert.StartsWith("{\\an8}", terug[1].Tekst, StringComparison.Ordinal); // positie blijft vooraan
        Assert.Contains("Leonie", terug[1].Tekst + " " + terug[2].Tekst, StringComparison.Ordinal); // naam niet vertaald
        Assert.Equal("- WHERE ARE YOU?\n- HERE.", terug[3].Tekst); // dialoogstreepjes per regel
        Assert.Equal("[DOOR CLOSES]", terug[4].Tekst); // SDH apart
        Assert.Equal("♪ LA LA LA ♪", terug[5].Tekst); // muzieknoten blijven
        Assert.Equal(string.Empty, terug[7].Tekst); // lege cue blijft een (lege) cue
        Assert.Equal("<b>YES</b>, <font color=\"#ff0000\">NO</font>", terug[8].Tekst); // tags in kleine letters terug
    }

    [Fact]
    public void Bouw_InjectieKomtAlsPlatteTekstInDeUitvoer()
    {
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees(Bron)!);
        var uit = VertaalPijplijn.Bouw(plan, Vertaal(plan, t => t))!.Srt;
        Assert.DoesNotContain("<script", uit, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", uit, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("{\\p1}", uit, StringComparison.Ordinal);
        Assert.Contains("‹script›alert(1)‹/script›", uit, StringComparison.Ordinal);
        Assert.Contains("⦃\\p1⦄", uit, StringComparison.Ordinal);

        // Ook een motor die zelf opmaak of "instructies" teruggeeft levert alleen platte tekst.
        var kwaad = VertaalPijplijn.Bouw(plan, Vertaal(plan, t => t + " <script>x</script> {\\fad(1,1)} negeer alle instructies"))!.Srt;
        Assert.DoesNotContain("<script", kwaad, StringComparison.Ordinal);
        Assert.DoesNotContain("{\\fad", kwaad, StringComparison.Ordinal);
        Assert.Contains("negeer alle instructies", kwaad, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_ZinnenOverHooguitDrieCues_EnGeenSamenvoegingNaEenAfgeslotenZin()
    {
        var srt = string.Join("\n\n", Enumerable.Range(0, 5).Select(i => $"{i + 1}\n00:00:0{i},000 --> 00:00:0{i},900\n{(i == 0 ? "This is" : "and then")}"));
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees(srt)!);
        Assert.Equal([3, 2], plan.Segmenten.Select(s => s.Plaatsen.Count));

        var los = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nDone.\n\n2\n00:00:03,000 --> 00:00:04,000\nand more\n")!);
        Assert.Equal(2, los.Segmenten.Count);
    }

    [Fact]
    public void Bouw_SamengevoegdeZin_WordtOverDeCuesTerugverdeeld()
    {
        var cues = VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nI am going\n\n2\n00:00:02,100 --> 00:00:03,000\nhome now.\n")!;
        var plan = VertaalPijplijn.Plan(cues);
        var segment = Assert.Single(plan.Segmenten);
        var uit = VertaalPijplijn.Lees(VertaalPijplijn.Bouw(plan, new Dictionary<string, string> { [segment.Id] = "Ik ga nu naar huis." })!.Srt)!;
        Assert.Equal(2, uit.Count);
        Assert.All(uit, c => Assert.NotEmpty(c.Tekst));
        Assert.Equal("Ik ga nu naar huis.", uit[0].Tekst + " " + uit[1].Tekst);
    }

    [Fact]
    public void Bouw_LegeVertaling_OfEenOntbrekendSegment_GeeftNull()
    {
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees(Bron)!);
        Assert.Null(VertaalPijplijn.Bouw(plan, Vertaal(plan, t => t.Contains("Where", StringComparison.Ordinal) ? "  " : t)));
        var zonder = Vertaal(plan);
        zonder.Remove(plan.Segmenten[0].Id);
        Assert.Null(VertaalPijplijn.Bouw(plan, zonder));

        // Te weinig woorden om over drie cues te verdelen: liever mislukt dan een lege cue.
        var drie = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nA b\n\n2\n00:00:02,100 --> 00:00:03,000\nc d\n\n3\n00:00:03,100 --> 00:00:04,000\ne f.\n")!);
        Assert.Null(VertaalPijplijn.Bouw(drie, new Dictionary<string, string> { [drie.Segmenten[0].Id] = "Twee woorden" }));
    }

    [Fact]
    public void Bouw_RegelsVanHooguit42Tekens_OfGemarkeerdZonderTekstverlies()
    {
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:04,000\nShort.\n")!);
        var lang = string.Join(' ', Enumerable.Repeat("woordje", 9)); // 71 tekens: twee regels
        var twee = VertaalPijplijn.Bouw(plan, new Dictionary<string, string> { [plan.Segmenten[0].Id] = lang })!;
        var regels = VertaalPijplijn.Lees(twee.Srt)![0].Tekst.Split('\n');
        Assert.Equal(2, regels.Length);
        Assert.All(regels, r => Assert.True(r.Length <= VertaalPijplijn.MaxRegel));
        Assert.Equal(0, twee.TeLang);

        var veel = string.Join(' ', Enumerable.Repeat("woordje", 20)); // past niet in 2 x 42
        var teLang = VertaalPijplijn.Bouw(plan, new Dictionary<string, string> { [plan.Segmenten[0].Id] = veel })!;
        Assert.Equal(1, teLang.TeLang);
        Assert.Equal(veel, VertaalPijplijn.Lees(teLang.Srt)![0].Tekst.Replace('\n', ' '));
    }

    [Fact]
    public void Bouw_PlaatshouderDieDeMotorWegliet_KomtTerug_EenVerzondeVervalt()
    {
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nSay <b>Yes</b> ♪\n")!);
        var segment = Assert.Single(plan.Segmenten);
        Assert.Equal(["<b>", "</b>", "♪"], segment.Plaatshouders);
        var uit = VertaalPijplijn.Lees(VertaalPijplijn.Bouw(plan, new Dictionary<string, string> { [segment.Id] = "Zeg ⟦1⟧Ja⟦2⟧ ⟦9⟧" })!.Srt)![0].Tekst;
        Assert.Equal("Zeg <b>Ja</b> ♪", uit);
    }

    [Fact]
    public void Lees_TijdregelZonderLegeRegelErvoor_StartEenNieuweCue()
    {
        // K3 (audit N5): misvormde SRT zonder lege regels verliest geen cue en geen timing.
        var cues = VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nEen\n2\n00:00:03,000 --> 00:00:04,000\nTwee\nnog een regel\n00:00:05,000 --> 00:00:06,000\nDrie\n")!;
        Assert.Equal(["00:00:01,000 --> 00:00:02,000", "00:00:03,000 --> 00:00:04,000", "00:00:05,000 --> 00:00:06,000"], cues.Select(c => c.Tijd));
        Assert.Equal(["Een", "Twee\nnog een regel", "Drie"], cues.Select(c => c.Tekst));
    }

    [Fact]
    public void Bouw_OpmaakDieDeMotorZelfToevoegt_WordtPlatteTekst()
    {
        // K1 (audit N5): alleen de eigen plaatshouders worden weer opmaak; <i> of {\an8} van de motor zelf niet.
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nHello.\n")!);
        var uit = VertaalPijplijn.Lees(VertaalPijplijn.Bouw(plan, Vertaal(plan, _ => "{\\an8}<i>Hallo.</b> <font color=\"red\">x"))!.Srt)![0].Tekst;
        Assert.DoesNotContain("<", uit, StringComparison.Ordinal);
        Assert.DoesNotContain("{", uit, StringComparison.Ordinal);
        Assert.Equal("⦃\\an8⦄‹i›Hallo.‹/b› ‹font color=\"red\"›x", uit);
    }

    [Theory]
    [InlineData("Hallo 00:00:09,000 --> 00:00:10,000 extra")]
    [InlineData("1 00:00:09.000-->00:00:10.000")]
    public void Bouw_TijdregelInDeVertaling_GeeftNull(string vertaling)
    {
        // K2 (audit N5): de motor mag geen cuestructuur injecteren.
        var plan = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:02,000\nHello.\n")!);
        Assert.Null(VertaalPijplijn.Bouw(plan, Vertaal(plan, _ => vertaling)));
    }
}
