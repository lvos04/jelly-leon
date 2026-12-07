using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Beeld;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>B03-073 / JLT-51 (serverdeel): aftiteling, post-credit-bescherming en grensregels op synthetische beeldpassen.</summary>
public sealed class AftitelingTests
{
    private const double Duur = 1320;

    /// <summary>Een beeldpas als 2-fps-reeks: per stuk (tot, klasse); scènewissels op de opgegeven tijden.</summary>
    private static Beeldinvoer Pas(double van, double tot, (double Tot, char Klasse)[] stukken, params double[] wissels)
    {
        var beelden = new List<Beeldmonster>();
        var stuk = 0;
        for (var t = van; t < tot; t += .5)
        {
            while (stukken[stuk].Tot <= t)
            {
                stuk++;
            }

            beelden.Add(new Beeldmonster(t, stukken[stuk].Klasse));
        }

        return new Beeldinvoer(van - 15, beelden.ToArray(), [(van, tot)], wissels);
    }

    private static bool Raakt((double Van, double Tot) a, (double Van, double Tot) b) => Math.Min(a.Tot, b.Tot) - Math.Max(a.Van, b.Van) >= .1;

    /// <summary>De grensregel van F6.3.4: geen Outro raakt een scène en elke Outro eindigt minstens 2,0 s vóór de scène erna.</summary>
    private static bool Grensregel(Aftitelinguitkomst uit, params (double Van, double Tot)[] scenes) =>
        scenes.All(s => uit.Outros.All(o => !Raakt(o, s) && (o.Van >= s.Tot || o.Tot <= s.Van - 2.0)));

    [Fact]
    public void PostCreditSceneNaLangeZwartePauzeValtInGeenSegment()
    {
        var pas = Pas(1185, Duur, [(1200, 'I'), (1260, 'A'), (1275, 'Z'), (1310, 'I'), (Duur, 'Z')], 1200, 1275);
        var uit = Aftiteling.Detecteer(pas, Duur);
        var outro = Assert.Single(uit.Outros);
        Assert.Equal(1200, outro.Van);
        Assert.Equal(1259.5, outro.Tot);
        Assert.True(Grensregel(uit, (1275, 1310)));
        Assert.Contains(uit.Beschermd, b => b.Van <= 1275 && b.Tot >= 1310);

        // Een audio-recap in de scène vervalt; een Preview mag (geen overslaanbare bescherming) en Unknown bestaat niet.
        var (vakken, beschermd) = SegmentDienst.Combineer(
            [new AudioSegment(Guid.Empty, MediaSegmentType.Recap, 1280, 1300, .85, 2), new AudioSegment(Guid.Empty, MediaSegmentType.Intro, 60, 90, .9, 3)],
            uit, Duur);
        Assert.DoesNotContain(vakken, v => v.Type is MediaSegmentType.Recap or MediaSegmentType.Unknown);
        Assert.Equal([MediaSegmentType.Intro, MediaSegmentType.Outro], vakken.Select(v => v.Type));
        Assert.All(vakken.Where(v => v.Type != MediaSegmentType.Preview), v =>
            Assert.DoesNotContain(beschermd, b => Math.Min(b[1], v.Einde) > Math.Max(b[0], v.Start)));
    }

    [Fact]
    public void MidCreditSceneTussenTweeAftitelingblokkenValtInGeenSegment()
    {
        var pas = Pas(1135, Duur, [(1150, 'I'), (1200, 'A'), (1230, 'I'), (1290, 'A'), (Duur, 'Z')], 1150, 1200, 1230);
        var uit = Aftiteling.Detecteer(pas, Duur);
        Assert.Equal(2, uit.Outros.Count);
        Assert.Equal((1150.0, 1198.0), uit.Outros[0]);
        Assert.Equal((1230.0, Duur - 1.0), uit.Outros[1]);
        Assert.True(Grensregel(uit, (1200, 1230)));
        Assert.Equal((1198.0, 1230.0), Assert.Single(uit.Beschermd));
    }

    [Fact]
    public void TekstOverBeeldMetGemisteRegelsIsEenOutroEnDeSceneErnaHoudtDeMarge()
    {
        // Besluit 2026-11-30 (ADR-0022): klasse T; overig beeld tot TekstGat (2,0 s) tussen twee T-beelden hoort bij het blok.
        var pas = Pas(1185, Duur, [(1200, 'I'), (1210, 'T'), (1211, 'I'), (1230, 'T'), (1231.5, 'I'), (1260, 'T'), (1300, 'I'), (Duur, 'Z')], 1200);
        var uit = Aftiteling.Detecteer(pas, Duur);
        Assert.Equal((1200.0, 1257.5), Assert.Single(uit.Outros));
        Assert.True(Grensregel(uit, (1260, 1300)));
        Assert.Contains(uit.Beschermd, b => b.Van <= 1260 && b.Tot >= 1300);
    }

    [Fact]
    public void OverigBeeldLangerDanHetTekstgatOfNaEenKaartBreektHetBlok()
    {
        // 2,5 s overig beeld tussen twee T-stukken: twee blokken, de tussenscène valt in geen Outro.
        var pas = Pas(1185, Duur, [(1200, 'I'), (1230, 'T'), (1232.5, 'I'), (1260, 'T'), (Duur, 'Z')], 1200);
        var uit = Aftiteling.Detecteer(pas, Duur);
        Assert.Equal(2, uit.Outros.Count);
        Assert.Equal((1200.0, 1227.5), uit.Outros[0]);
        Assert.True(Grensregel(uit, (1230, 1232.5)));

        // Na een kaart (A) overbrugt overig beeld niets, ook niet kort vóór tekst over beeld.
        var kaart = Aftiteling.Detecteer(Pas(1185, Duur, [(1200, 'I'), (1230, 'A'), (1231, 'I'), (1260, 'T'), (Duur, 'Z')], 1200, 1231), Duur);
        Assert.Equal(2, kaart.Outros.Count);
        Assert.True(Grensregel(kaart, (1230, 1231)));

        // De overbrugging draagt: twee T-stukken van 5 en 7 s met 1 s overig beeld ertussen geven samen één Outro; elk stuk
        // alleen is korter dan MinOutro.
        Assert.Single(Aftiteling.Detecteer(Pas(1185, Duur, [(1200, 'I'), (1205, 'T'), (1206, 'I'), (1213, 'T'), (1250, 'I'), (Duur, 'Z')], 1200), Duur).Outros);
        Assert.Empty(Aftiteling.Detecteer(Pas(1185, Duur, [(1200, 'I'), (1205, 'T'), (1250, 'I'), (Duur, 'Z')], 1200), Duur).Outros);
    }

    [Fact]
    public void SceneDirectNaDeAftitelingHoudtDeMargeEnZonderMargeFaaltDeGrenstest()
    {
        // Geen scènewissel gevonden: de scène begint ten vroegste direct na het laatste aftitelingbeeld (1259,5 s).
        var pas = Pas(1185, Duur, [(1200, 'I'), (1260, 'A'), (1300, 'I'), (Duur, 'Z')], 1200);
        Assert.True(Grensregel(Aftiteling.Detecteer(pas, Duur), (1260, 1300)));
        Assert.Equal(1257.5, Aftiteling.Detecteer(pas, Duur).Outros[0].Tot);

        // Mutatiebewijs: met PostCreditGuardSeconds = 0 faalt dezelfde grenstest.
        Assert.False(Grensregel(Aftiteling.Detecteer(pas, Duur, guard: 0), (1260, 1300)));
    }

    [Fact]
    public void ZwartTotHetEindeGeeftEofMargeEnGeenBescherming()
    {
        var pas = Pas(1185, Duur, [(1200, 'I'), (1300, 'A'), (Duur, 'Z')], 1200);
        var uit = Aftiteling.Detecteer(pas, Duur);
        Assert.Equal((1200.0, Duur - Aftiteling.OutroEofGuardSeconds), Assert.Single(uit.Outros));
        Assert.Empty(uit.Beschermd);
    }

    /// <summary>S-G4-16, JLT-55 (serverdeel), negatief (e): met marge 0 eindigt de Outro op het einde van het bestand, met 1,0 s ervoor.</summary>
    [Fact]
    public void OutroEofGuardSeconds_Marge0EindigtOpBestandseindeEn1SecondeErvoor()
    {
        var pas = Pas(1185, Duur, [(1200, 'I'), (1300, 'A'), (Duur, 'Z')], 1200);
        Assert.Equal(Duur, Assert.Single(Aftiteling.Detecteer(pas, Duur, eofGuard: 0).Outros).Tot);
        Assert.Equal(Duur - 1.0, Assert.Single(Aftiteling.Detecteer(pas, Duur, eofGuard: 1.0).Outros).Tot);
        Assert.Equal(Duur - 1.0, Assert.Single(Aftiteling.Detecteer(pas, Duur).Outros).Tot); // standaard 1,0 s
    }

    [Fact]
    public void TwijfelSplitScreenEnOnbekendBeeldGevenGeenOutroOverHetOnzekereDeel()
    {
        // Split screen (aftiteling naast beeld) is geen egale kaart: klasse I, dus geen Outro.
        Assert.Empty(Aftiteling.Detecteer(Pas(1185, Duur, [(Duur, 'I')]), Duur).Outros);

        // Het venster eindigt in zwart vóór het einde: wat daarna komt is onbekend en beschermd.
        var pas = Pas(1185, 1290, [(1200, 'I'), (1260, 'A'), (1290, 'Z')], 1200);
        var uit = Aftiteling.Detecteer(pas, Duur);
        Assert.True(uit.Outros[0].Tot <= 1290 - 2.0);
        Assert.Equal((uit.Outros[0].Tot, Duur), Assert.Single(uit.Beschermd));

        // Te kort voor een Outro (< 10 s) of een onleesbare pas: niets.
        Assert.Empty(Aftiteling.Detecteer(Pas(1185, Duur, [(1200, 'I'), (1206, 'A'), (Duur, 'I')], 1200), Duur).Outros);
        Assert.Null(Beeldinvoer.Lees(new JsonObject { ["van_s"] = 1.0, ["beelden"] = new JsonArray(new JsonArray(1, "X")),
            ["vensters"] = new JsonArray(), ["scenewissels"] = new JsonArray() }));
    }

    [Fact]
    public void BeeldinvoerLeestDeWerkervormEnStaartVolgtHetBudget()
    {
        var invoer = Beeldinvoer.Lees(JsonNode.Parse("""
            {"van_s":1122.0,"decode":"cpu","sleutelbeelden":[[1122.0,"I"]],"vensters":[[1185.0,1215.0]],
             "beelden":[[1185.5,"A",30.1,2.0,0.95,0.03,"00ff00ff00ff00ff"],[1185.0,"I",80.0,40.0,0.2,0.4,"0000000000000000"],
                        [1186.0,"T",60.0,30.0,0.4,0.2,"0000000000000000",12,11,0.8]],
             "grenzen":[[1182.0,1188.0]],"scenewissels":[[1185.5,15.6]]}
            """)!.AsObject());
        Assert.NotNull(invoer);
        Assert.Equal([1185.0, 1185.5, 1186.0], invoer.Beelden.Select(b => b.Tijd));
        Assert.Equal("IAT", string.Concat(invoer.Beelden.Select(b => b.Klasse)));
        Assert.Equal([1185.5], invoer.Wissels);
        Assert.Equal(1122, Aftiteling.Staart(1320, film: false));
        Assert.Equal(6480, Aftiteling.Staart(7200, film: false));
        Assert.Equal(6300, Aftiteling.Staart(7200, film: true));
        Assert.Equal(0, Aftiteling.Staart(600, film: true));
    }

    [Fact]
    public void Regel6WeigertTeLangeEnBeschermdeVakkenMaarLaatPreviewToe()
    {
        var s = TimeSpan.TicksPerSecond;
        var item = new SegmentItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 1, 1320 * s, 1, null, [], Beschermd: [[1200 * s, 1320 * s]]);
        Assert.True(item.Veilig([new(MediaSegmentType.Intro, 60 * s, 90 * s, "chapter", .9), new(MediaSegmentType.Preview, 1250 * s, 1300 * s, "detected", .9)]));
        Assert.False(item.Veilig([new(MediaSegmentType.Outro, 1150 * s, 1210 * s, "chapter", .9)]));
        Assert.False(item.Veilig([new(MediaSegmentType.Intro, 0, 200 * s, "manual", 1)]));
        Assert.False(item.Veilig([new(MediaSegmentType.Outro, 100 * s, 105 * s, "manual", 1)]));
    }
}
