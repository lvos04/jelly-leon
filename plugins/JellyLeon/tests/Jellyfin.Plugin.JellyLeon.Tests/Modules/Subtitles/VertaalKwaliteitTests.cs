using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>De deterministische kwaliteitsscore, het besluit en de kalibratie (S-P5-105, BG-20), en de woordenlijst in de pijplijn (S-P5-106).</summary>
public sealed class VertaalKwaliteitTests : IDisposable
{
    private static readonly SrtCue[] Bron =
    [
        new("00:00:01,000 --> 00:00:03,000", "Where are you going?"),
        new("00:00:04,000 --> 00:00:06,000", "I have 3 apples."),
        new("00:00:07,000 --> 00:00:09,000", "Good night."),
    ];

    private static readonly SrtCue[] Goed =
    [
        new("00:00:01,000 --> 00:00:03,000", "Waar ga je heen?"),
        new("00:00:04,000 --> 00:00:06,000", "Ik heb 3 appels."),
        new("00:00:07,000 --> 00:00:09,000", "Welterusten."),
    ];

    private readonly string _map = Path.Combine(Path.GetTempPath(), "jl-kalibratie-" + Guid.NewGuid().ToString("N"));

    public VertaalKwaliteitTests() => Directory.CreateDirectory(_map);

    public void Dispose() => Directory.Delete(_map, true);

    /// <summary>Schrijft <c>kalibratie.json</c> met een kloppende <c>.sha256</c> ernaast.</summary>
    private byte[] Schrijf(byte[] json)
    {
        File.WriteAllBytes(Path.Combine(_map, "kalibratie.json"), json);
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), Convert.ToHexStringLower(SHA256.HashData(json)));
        return json;
    }

    [Fact]
    public void AutoPublish_StaatStandaardUit_MetDeStartdrempels()
    {
        var o = new PluginConfiguration().Translation;
        Assert.False(o.AutoPublish);
        Assert.False(o.AttributionAccepted);
        Assert.Equal((0.80, 0.60), (o.MinQualityScore, o.RejectBelowScore));
    }

    [Fact]
    public void Score_IsDeterministisch_EnGewogenVolgensF3310()
    {
        var a = VertaalKwaliteit.Beoordeel(Bron, Goed, SubtitlesModule.Herkomst);
        var b = VertaalKwaliteit.Beoordeel(Bron, Goed, SubtitlesModule.Herkomst);
        Assert.Equal(a.Json().ToJsonString(), b.Json().ToJsonString());
        Assert.Empty(a.Blokkades);
        var o = a.Onderdelen;
        Assert.Equal(Math.Round((0.25 * o["structuur"]) + (0.25 * o["taal"]) + (0.20 * o["trouw"]) + (0.15 * o["leesbaarheid"]) + (0.15 * o["sync"]), 4), a.Score);
        Assert.True(a.Score >= VertaalKwaliteit.StandaardMin, a.Json().ToJsonString());
        Assert.Equal(a.Score, Kwaliteit.Uit(a.Json().ToJsonString())!.Score);
    }

    [Fact]
    public void Blokkades_GaanVoorDeScore()
    {
        Assert.Contains("herkomst", VertaalKwaliteit.Beoordeel(Bron, Goed, "mens").Blokkades);
        Assert.Contains("structuurfout", VertaalKwaliteit.Beoordeel(Bron, Goed[..2], SubtitlesModule.Herkomst).Blokkades);
        Assert.Contains("structuurfout", VertaalKwaliteit.Beoordeel(Bron, [Goed[0] with { Tijd = "00:00:01,500 --> 00:00:03,000" }, Goed[1], Goed[2]], SubtitlesModule.Herkomst).Blokkades);
        Assert.Empty(VertaalKwaliteit.Beoordeel(Bron, [Goed[0] with { Tijd = "00:00:01,500 --> 00:00:03,000" }, Goed[1], Goed[2]], SubtitlesModule.Herkomst, vasteTijden: false).Blokkades);
        Assert.Contains("lege_cues", VertaalKwaliteit.Beoordeel(Bron, [Goed[0], Goed[1] with { Tekst = string.Empty }, Goed[2]], SubtitlesModule.Herkomst).Blokkades);
        Assert.Contains("onvertaald", VertaalKwaliteit.Beoordeel(Bron, [Goed[0], Goed[1], Bron[2]], SubtitlesModule.Herkomst).Blokkades);
        Assert.Contains("structuurfout", VertaalKwaliteit.Beoordeel([], [], SubtitlesModule.Herkomst).Blokkades);
    }

    [Fact]
    public void Trouw_DaaltBijVerlorenGetallenEnHerhaling()
    {
        var goed = VertaalKwaliteit.Beoordeel(Bron, Goed, SubtitlesModule.Herkomst).Onderdelen["trouw"];
        var getal = VertaalKwaliteit.Beoordeel(Bron, [Goed[0], Goed[1] with { Tekst = "Ik heb appels." }, Goed[2]], SubtitlesModule.Herkomst).Onderdelen["trouw"];
        var herhaald = VertaalKwaliteit.Beoordeel(Bron, [Goed[0], Goed[0] with { Tijd = Goed[1].Tijd }, Goed[2]], SubtitlesModule.Herkomst).Onderdelen["trouw"];
        Assert.True(getal < goed);
        Assert.True(herhaald < goed);
    }

    [Theory]
    [InlineData(0.90, false, true, "te_beoordelen", "auto_publish_uit")]
    [InlineData(0.90, true, true, "publiceren", "auto_publish")]
    [InlineData(0.90, true, false, "te_beoordelen", "kalibratie_niet_toegestaan")]
    [InlineData(0.70, true, true, "te_beoordelen", "score_band")]
    [InlineData(0.50, true, true, "afgekeurd", "onder_afkeurgrens")]
    public void Beslis_VolgtDeBanden(double score, bool autoPublish, bool gekalibreerd, string status, string reden)
    {
        var k = new Kwaliteit(score, new System.Collections.Generic.Dictionary<string, double>(), []);
        var kalibratie = gekalibreerd ? new Kalibratie("k1", true) : Kalibratie.Geen;
        Assert.Equal((status, reden), VertaalKwaliteit.Beslis(k, VertaalKwaliteit.StandaardMin, VertaalKwaliteit.StandaardAfkeur, autoPublish, kalibratie));
    }

    [Fact]
    public void Beslis_EenBlokkadeKeurtAf_OokBijHogeScoreEnAutoPublish()
    {
        var k = new Kwaliteit(0.99, new System.Collections.Generic.Dictionary<string, double>(), ["lege_cues"]);
        Assert.Equal(("afgekeurd", "lege_cues"), VertaalKwaliteit.Beslis(k, 0.8, 0.6, true, new Kalibratie("k1", true)));
    }

    [Fact]
    public void Kalibratie_AlleenMetKloppendeSha256()
    {
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map)); // ontbreekt
        var json = Encoding.UTF8.GetBytes("""{"version":"kal-2026.1","auto_publish_allowed":true}""");
        File.WriteAllBytes(Path.Combine(_map, "kalibratie.json"), json);
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map)); // geen sha256
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), new string('0', 64));
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map)); // sha256 klopt niet
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), Convert.ToHexStringLower(SHA256.HashData(json)) + "  kalibratie.json\n");
        var k = VertaalKwaliteit.LeesKalibratie(_map);
        Assert.Equal(new Kalibratie("kal-2026.1", true), k);
        Assert.Equal("AutoPublish mag aan: ja, kalibratie kal-2026.1", k.Tekst);

        var nee = Encoding.UTF8.GetBytes("""{"version":"kal-2026.2","auto_publish_allowed":false}""");
        File.WriteAllBytes(Path.Combine(_map, "kalibratie.json"), nee);
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), Convert.ToHexStringLower(SHA256.HashData(nee)));
        Assert.Equal("AutoPublish mag aan: nee, kalibratie kal-2026.2", VertaalKwaliteit.LeesKalibratie(_map).Tekst);

        var vreemd = Encoding.UTF8.GetBytes("""{"version":"<b>","auto_publish_allowed":true}""");
        File.WriteAllBytes(Path.Combine(_map, "kalibratie.json"), vreemd);
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), Convert.ToHexStringLower(SHA256.HashData(vreemd)));
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map));
    }

    [Fact]
    public void Kalibratie_JsonNullMetKloppendeSha256_IsGeenKalibratie()
    {
        // N2/K1: geen NullReferenceException (eerder 500 op settings), gewoon geen kalibratie.
        foreach (var tekst in new[] { "null", "[]", "42" })
        {
            Schrijf(Encoding.UTF8.GetBytes(tekst));
            Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map));
        }
    }

    [Fact]
    public void Kalibratie_Sha256GroterDan4KiB_IsGeenKalibratie()
    {
        // N2/K2: de hash klopt in de eerste 64 tekens, maar het bestand is groter dan 4 KiB.
        var json = Schrijf(Encoding.UTF8.GetBytes("""{"version":"kal-2026.1","auto_publish_allowed":true}"""));
        Assert.Equal("kal-2026.1", VertaalKwaliteit.LeesKalibratie(_map).Versie);
        File.WriteAllText(Path.Combine(_map, "kalibratie.json.sha256"), Convert.ToHexStringLower(SHA256.HashData(json)) + " " + new string('x', 4 * 1024));
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map));
    }

    [Fact]
    public void Kalibratie_SymlinkOpMapOfSha256_IsGeenKalibratie()
    {
        // N2/K2: een geldige kalibratie achter een symlink van de map of van de hash telt niet.
        var json = Schrijf(Encoding.UTF8.GetBytes("""{"version":"kal-2026.1","auto_publish_allowed":true}"""));
        var link = _map + "-link";
        Directory.CreateSymbolicLink(link, _map);
        try
        {
            Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(link));
        }
        finally
        {
            Directory.Delete(link);
        }

        var echteHash = Path.Combine(_map, "echt.sha256");
        File.WriteAllText(echteHash, Convert.ToHexStringLower(SHA256.HashData(json)));
        File.Delete(Path.Combine(_map, "kalibratie.json.sha256"));
        File.CreateSymbolicLink(Path.Combine(_map, "kalibratie.json.sha256"), echteHash);
        Assert.Equal(Kalibratie.Geen, VertaalKwaliteit.LeesKalibratie(_map));
    }

    [Fact]
    public void Woordenlijst_InDePijplijn_VasteVertalingEnNietVertalen()
    {
        var cues = VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:03,000\nLeon rides to Winterfell. winterfell!\n")!;
        WoordenlijstTerm[] termen = [new("Winterfell", "Winterveld", "vaste_vertaling", false), new("Leon", null, "niet_vertalen", true)];
        var plan = VertaalPijplijn.Plan(cues, null, termen);
        var segment = Assert.Single(plan.Segmenten);
        Assert.DoesNotContain("Winterfell", segment.Tekst, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Leon", segment.Tekst, StringComparison.Ordinal);
        var uit = VertaalPijplijn.Bouw(plan, new System.Collections.Generic.Dictionary<string, string> { [segment.Id] = segment.Tekst.ToUpperInvariant() })!.Srt;
        Assert.Contains("Leon RIDES TO Winterveld. Winterveld!", uit, StringComparison.Ordinal);

        // Hoofdlettergevoelig: "leon" telt niet; een woorddeel ook niet.
        var deel = VertaalPijplijn.Plan(VertaalPijplijn.Lees("1\n00:00:01,000 --> 00:00:03,000\nleon Leonardo\n")!, null, termen);
        Assert.Empty(Assert.Single(deel.Segmenten).Plaatshouders);
    }
}
