using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>
/// De audiofingerprint-engine (B03-072) op de ontwikkelset en op synthetische afdrukken. De bevroren testset meet het
/// harnas (JLT-50); hier staat hij bewust niet in.
/// </summary>
public sealed class AudioDetectieTests
{
    // 12 s toon met roze ruis: ffmpeg -f chromaprint, eenmaal -fp_format base64 en eenmaal raw (little-endian uint32).
    private const string Gecomprimeerd = "AQAAS0mUJEsiZQmD44dx4ICBC6Dww9CPHxBh4jjAwzhgHAcOCwcMAPiAA9fx4zgOHAB84YCPA8bhH8DhwwcO_IdxmAcppLXSCuGkEcNJK6Y41xkHjRXHiG2tElYJZ4SwEg";
    private const string Ruw = "93nNMff5zTF3+U0xV/lNMVf5TzFX+U8xV/lNMVf5TTF3+U0xd/lNMXd5TzF3eU8xX3lPMV95TTN/eU0zfXvNM337zTF9+80xX/vNMX/5zTF/+U0x//lNMf/5TTH3+U8x1/lPMdd5TzHXeU8x93lPMfd5TTH3ec0x93nNMff5zTFX+c0xV/lNMVf5TTF3+U0xd/lNMXf5TTF3+U0xd/lNMXf5TSN3+U0jd/lPI3f5TyN3WU8hd3lPMXd7TzF3e00xd3vNMXd7zTF3ec0xd3nNMXd5zTF3ec0xV/nPMVf5TzFX+U8xd/lPM3f5TTN3+U0zV/lNM1f5TzN3+U0xd/lNMXf5TTF3+U8xV/lNMXfZTTF32U0xd/lNMXf5TTF3+08zV/tPM1f7TTN3+U0x";

    [Fact]
    public void GecomprimeerdeAfdrukIsGelijkAanDeRuweUitvoerVanFfmpeg()
    {
        var ruw = Convert.FromBase64String(Ruw);
        var verwacht = Enumerable.Range(0, ruw.Length / 4).Select(i => BitConverter.ToUInt32(ruw, i * 4)).ToArray();
        Assert.Equal(verwacht, Chromaprint.Decodeer(Gecomprimeerd));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AQAA")]
    [InlineData("!!!")]
    [InlineData("AQAAS0mUJEsiZQmD")]
    public void BeschadigdeAfdrukGeeftGeenWaarden(string? tekst) => Assert.Empty(Chromaprint.Decodeer(tekst));

    private sealed record Label(string Soort, double Start, double Eind);

    private static (Dictionary<string, List<AudioAflevering>> Series, Dictionary<Guid, List<Label>> Labels) Ontwikkelset()
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "f6-ontwikkelset.json")))!;
        var series = new Dictionary<string, List<AudioAflevering>>();
        var labels = new Dictionary<Guid, List<Label>>();
        foreach (var a in json["afleveringen"]!.AsArray().Select(a => a!.AsObject()))
        {
            var id = Guid.NewGuid();
            var kenmerken = new JsonObject
            {
                ["audio"] = new JsonObject
                {
                    ["chromaprint"] = a["chromaprint"]!.DeepClone(), ["chromaprint_varianten"] = a["varianten"]!.DeepClone(),
                    ["stilte"] = a["stilte"]!.DeepClone(),
                },
            };
            var aflevering = AudioInvoer.Lees(id, (int)a["seizoen"]!, (int)a["aflevering"]!, (double)a["duur_s"]!, kenmerken)!;
            Assert.Equal(3, aflevering.Afdrukken.Count);
            series.TryAdd((string)a["serie"]!, []);
            series[(string)a["serie"]!].Add(aflevering);
            labels[id] = a["grondwaarheid"]!.AsArray().Select(g => new Label((string)g!["label"]!, (double)g["start"]!, (double)g["eind"]!)).ToList();
        }

        return (series, labels);
    }

    private static double Overlap(double a0, double a1, double b0, double b1) => Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));

    [Fact]
    public void OntwikkelsetVindtIntrosOpenRecapEnGeenIntroInColdOpenOfZonderIntro()
    {
        var (series, labels) = Ontwikkelset();
        var gevonden = series.Values.SelectMany(s => AudioDetectie.Detecteer(s)).ToList();
        var perId = series.Values.SelectMany(s => s).ToDictionary(a => a.Id);
        foreach (var (id, eigen) in labels)
        {
            var aflevering = perId[id];
            var intros = gevonden.Where(g => g.Id == id && g.Type == MediaSegmentType.Intro).ToList();
            // Negatief geval (S02E02 zonder intro) en cold opens: geen intro.
            foreach (var koud in eigen.Where(l => l.Soort == "cold_open"))
            {
                Assert.DoesNotContain(intros, i => Overlap(i.Van, i.Tot, koud.Start, koud.Eind) > 1);
            }

            if (!eigen.Any(l => l.Soort is "intro" or "opening"))
            {
                Assert.Empty(intros);
            }

            // Een intro of OP die in minstens twee afleveringen voorkomt: binnen 1,5 s aan beide grenzen.
            var nieuweOp = aflevering.Aflevering == 3 && eigen.Any(l => l.Soort == "opening");
            foreach (var label in eigen.Where(l => l.Soort is "intro" or "opening" && !nieuweOp))
            {
                var treffer = Assert.Single(intros, i => Overlap(i.Van, i.Tot, label.Start, label.Eind) > 0);
                Assert.InRange(treffer.Van - label.Start, -1.5, 1.5);
                Assert.InRange(treffer.Tot - label.Eind, -1.5, 1.5);
            }

            // Aftiteling en post-credit worden hier nooit als intro, recap of preview gemeld.
            foreach (var staart in eigen.Where(l => l.Soort is "aftiteling" or "ending" or "post_credit"))
            {
                Assert.DoesNotContain(gevonden, g => g.Id == id && Overlap(g.Van, g.Tot, staart.Start, staart.Eind) > 1.5);
            }
        }

        // De recap van Testserie S01E02 (0–15 s, inhoud van E01) met IoU ≥ 0,5; E01 heeft geen recap.
        var e02 = series["B03_Testserie"].Single(a => a.Seizoen == 1 && a.Aflevering == 2);
        var recap = Assert.Single(gevonden, g => g.Id == e02.Id && g.Type == MediaSegmentType.Recap);
        Assert.True(Overlap(recap.Van, recap.Tot, 0, 15) / (Math.Max(recap.Tot, 15) - Math.Min(recap.Van, 0)) >= .5);
        var e01 = series["B03_Testserie"].Single(a => a.Seizoen == 1 && a.Aflevering == 1);
        Assert.DoesNotContain(gevonden, g => g.Id == e01.Id && g.Type == MediaSegmentType.Recap);
    }

    // --- synthetische afdrukken -----------------------------------------------------------------------------------------

    private static uint[] Willekeurig(Random rng, int aantal) => Enumerable.Range(0, aantal).Select(_ => (uint)rng.NextInt64(0, 1L << 32)).ToArray();

    /// <summary>Kopie met per waarde hooguit <paramref name="bits"/> omgedraaide bits (hergecodeerde audio).</summary>
    private static uint[] Ruis(Random rng, uint[] bron, int bits) =>
        bron.Select(w => Enumerable.Range(0, rng.Next(bits + 1)).Aggregate(w, (x, _) => x ^ (1u << rng.Next(32)))).ToArray();

    private static int Items(double seconden) => (int)Math.Round(seconden / Chromaprint.Stap);

    /// <summary>
    /// Plakt gedeelde inhoud zoals chromaprint haar ziet: de laatste <see cref="Chromaprint.Venster"/> waarden van een
    /// fragment vatten ook de inhoud erna samen en passen dus niet meer.
    /// </summary>
    private static void Plak(uint[] bron, int van, uint[] doel, int plek, int lengte) =>
        Array.Copy(bron, van, doel, plek, lengte - Chromaprint.Venster);

    /// <summary>Een serie van <paramref name="aantal"/> afleveringen: eigen inhoud, intro X, vanaf E9 nieuwe OP Y, aftiteling Z.</summary>
    private static List<AudioAflevering> Serie(int aantal, int seed, Func<int, int>? introPositie = null, double lengte = 300)
    {
        var rng = new Random(seed);
        var x = Willekeurig(rng, Items(20));
        var y = Willekeurig(rng, Items(25));
        var z = Willekeurig(rng, Items(40));
        var serie = new List<AudioAflevering>();
        for (var e = 1; e <= aantal; e++)
        {
            var waarden = Willekeurig(rng, Items(lengte));
            var plek = Items(introPositie?.Invoke(e) ?? (30 + (e * 7)));
            var intro = e >= 9 ? y : x;
            Plak(Ruis(rng, intro, 2), 0, waarden, plek, intro.Length);
            Plak(Ruis(rng, z, 2), 0, waarden, waarden.Length - z.Length, z.Length);
            serie.Add(new AudioAflevering(Guid.NewGuid(), 1, e, waarden.Length * Chromaprint.Stap, [new Afdruk(waarden, 1)], []));
        }

        return serie;
    }

    private static string[] Vorm(IEnumerable<AudioSegment> segmenten, IReadOnlyList<AudioAflevering> serie) => segmenten
        .Select(s => $"{serie.Single(a => a.Id == s.Id).Aflevering}:{s.Type}:{s.Van:F1}-{s.Tot:F1}").Order().ToArray();

    [Fact]
    public void BegrensdePartnersVindenDezelfdeFamiliesAlsAlleParen()
    {
        var serie = Serie(14, 72);
        var keuzes = new List<(Guid, Guid)>();
        var begrensd = AudioDetectie.Detecteer(serie, AudioDetectie.MaxPartners, (a, b) => keuzes.Add((a, b)));
        var alle = AudioDetectie.Detecteer(serie, int.MaxValue);
        Assert.Equal(Vorm(alle, serie), Vorm(begrensd, serie));
        Assert.All(keuzes.GroupBy(k => k.Item1), g => Assert.InRange(g.Count(), 1, AudioDetectie.MaxPartners));
        Assert.True(keuzes.Select(k => (Min(k.Item1, k.Item2), Max(k.Item1, k.Item2))).Distinct().Count() < 14 * 13 / 2);
        // Twee families: X in E1–E8 en de nieuwe OP Y in E9–E14 als aparte variant.
        Assert.Equal(14, begrensd.Count(s => s.Type == MediaSegmentType.Intro));
        Assert.Equal(8, begrensd.Single(s => s.Id == serie[0].Id).Leden);
        Assert.Equal(6, begrensd.Single(s => s.Id == serie[13].Id).Leden);
    }

    private static Guid Min(Guid a, Guid b) => a.CompareTo(b) < 0 ? a : b;

    private static Guid Max(Guid a, Guid b) => a.CompareTo(b) < 0 ? b : a;

    [Fact]
    public void IntroBuitenHetZoekvenster()
    {
        // Elke intro op een andere plek, de late na 11 min in een aflevering van 22 min.
        var serie = Serie(6, 7, e => e == 4 ? 661 : 40 + (e * 20), 1320);
        var intro = AudioDetectie.Detecteer(serie).Single(s => s.Id == serie[3].Id && s.Type == MediaSegmentType.Intro);
        Assert.InRange(intro.Van, 661 - 1.5, 661 + 1.5);
        Assert.InRange(intro.Tot, 681 - 1.5, 681 + 1.5);
    }

    [Fact]
    public void ZonderIntroGeenIntroEnStilteTeltNietAlsOvereenkomst()
    {
        var rng = new Random(3);
        // In elke aflevering hetzelfde blok: zo ziet stilte er in de afdruk uit (overal gelijk).
        var stil = Willekeurig(new Random(9), Items(30));
        var serie = Enumerable.Range(1, 4).Select(e =>
        {
            var waarden = Willekeurig(rng, Items(200));
            Plak(stil, 0, waarden, Items(50), stil.Length);
            return new AudioAflevering(Guid.NewGuid(), 1, e, 200, [new Afdruk(waarden, 1)], [(50, 80)]);
        }).ToList();
        Assert.Empty(AudioDetectie.Detecteer(serie));
        // Zonder stiltekaart is dezelfde constante waarde wél een "intro": het masker doet ertoe.
        Assert.NotEmpty(AudioDetectie.Detecteer(serie.Select(a => a with { Stilte = [] }).ToList()));
    }

    [Fact]
    public void PalVersneldeAfleveringViaDeSnelheidsvariant()
    {
        const double Pal = 42295.0 / 44100; // oorspronkelijke tijd per seconde van de vertraagde afdruk
        var serie = Serie(4, 11);
        var rng = new Random(5);
        var bron = serie[1].Afdrukken[0].Waarden;
        // E2 als PAL-versie: de gewone afdruk past nergens meer; de vertraagde variant is de oorspronkelijke afdruk.
        var pal = serie[1] with
        {
            Duur = serie[1].Duur * Pal,
            Afdrukken = [new Afdruk(Willekeurig(rng, (int)(bron.Length * Pal)), 1), new Afdruk(Ruis(rng, bron, 2), Pal)],
        };
        serie[1] = pal;
        var intro = AudioDetectie.Detecteer(serie).Single(s => s.Id == pal.Id && s.Type == MediaSegmentType.Intro);
        Assert.InRange(intro.Van, (44 * Pal) - 1.5, (44 * Pal) + 1.5);
        Assert.InRange(intro.Tot, (64 * Pal) - 1.5, (64 * Pal) + 1.5);
        Assert.DoesNotContain(AudioDetectie.Detecteer([serie[0], serie[1] with { Afdrukken = [pal.Afdrukken[0]] }, serie[2]]),
            s => s.Id == pal.Id);
    }

    [Fact]
    public void RecapIsInhoudVanDeVorigeAanHetBeginEnPreviewInhoudVanDeVolgendeInDeStaart()
    {
        var serie = Serie(3, 21);
        var e1 = serie[0].Afdrukken[0].Waarden;
        var e2 = (uint[])serie[1].Afdrukken[0].Waarden.Clone();
        var e3 = (uint[])serie[2].Afdrukken[0].Waarden.Clone();
        Plak(e1, Items(150), e2, 0, Items(20));                         // recap: E1 150–170 s op E2 0–20 s
        Plak(e3, Items(200), e2, e2.Length - Items(40) - Items(12), Items(12)); // preview van E3 200–212 s vóór de aftiteling van E2
        serie[1] = serie[1] with { Afdrukken = [new Afdruk(e2, 1)] };
        var gevonden = AudioDetectie.Detecteer(serie);
        var recap = Assert.Single(gevonden, s => s.Type == MediaSegmentType.Recap);
        Assert.Equal(serie[1].Id, recap.Id);
        Assert.InRange(recap.Van, 0, 1);
        Assert.InRange(recap.Tot, 19, 21);
        var preview = Assert.Single(gevonden, s => s.Type == MediaSegmentType.Preview);
        Assert.Equal(serie[1].Id, preview.Id);
        Assert.InRange(preview.Van, serie[1].Duur - 52 - 1, serie[1].Duur - 52 + 1);
    }

    [Fact]
    public void GedeeldeInhoudWordtGeenIntroEnElkeAfleveringKrijgtHooguitEenIntro()
    {
        // Deel 3: inhoud die ook in een of twee andere afleveringen terugkomt (C1 in E2/E4, C2 in E1/E3/E5) is geen intro.
        var serie = Serie(6, 42);
        var rng = new Random(8);
        var c1 = Willekeurig(rng, Items(25));
        var c2 = Willekeurig(rng, Items(30));
        var plekken = new Dictionary<int, (uint[] Blok, double Van)> { [1] = (c2, 110), [2] = (c1, 150), [3] = (c2, 140), [4] = (c1, 200), [5] = (c2, 170) };
        foreach (var (e, (blok, van)) in plekken)
        {
            var waarden = (uint[])serie[e - 1].Afdrukken[0].Waarden.Clone();
            Plak(Ruis(rng, blok, 2), 0, waarden, Items(van), blok.Length);
            serie[e - 1] = serie[e - 1] with { Afdrukken = [new Afdruk(waarden, 1)] };
        }

        var gevonden = AudioDetectie.Detecteer(serie);
        foreach (var a in serie)
        {
            var intro = Assert.Single(gevonden, s => s.Id == a.Id && s.Type == MediaSegmentType.Intro);
            Assert.InRange(intro.Van, 30 + (a.Aflevering * 7) - 1.5, 30 + (a.Aflevering * 7) + 1.5);
            Assert.Equal(6, intro.Leden);
            if (plekken.TryGetValue(a.Aflevering, out var p))
            {
                Assert.DoesNotContain(gevonden, s => s.Id == a.Id && Overlap(s.Van, s.Tot, p.Van, p.Van + 20) > 0);
            }
        }
    }

    [Fact]
    public void HooguitEenRecapblokPerAflevering()
    {
        // Twee losse stukken uit E1 in de kop van E2 (0–20 s en 24–32 s, gat 4 s): alleen het langste blijft recap.
        var serie = Serie(3, 23);
        var e1 = serie[0].Afdrukken[0].Waarden;
        var e2 = (uint[])serie[1].Afdrukken[0].Waarden.Clone();
        Plak(e1, Items(150), e2, 0, Items(20));
        Plak(e1, Items(200), e2, Items(24), Items(8));
        serie[1] = serie[1] with { Afdrukken = [new Afdruk(e2, 1)] };
        var recap = Assert.Single(AudioDetectie.Detecteer(serie), s => s.Type == MediaSegmentType.Recap);
        Assert.Equal(serie[1].Id, recap.Id);
        Assert.InRange(recap.Van, 0, 1);
        Assert.InRange(recap.Tot, 19, 21);
    }
}
