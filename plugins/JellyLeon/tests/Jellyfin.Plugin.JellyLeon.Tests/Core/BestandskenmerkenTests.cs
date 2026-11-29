using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// De dienst voor bestandskenmerken (S-G1-34): leest alleen de featurecache van de werker en stat van het mediabestand,
/// vraagt een pas aan als de invoer ontbreekt of niet meer klopt, en start zelf nooit een tool.
/// </summary>
public sealed class BestandskenmerkenTests : IDisposable
{
    private readonly string _map = Directory.CreateTempSubdirectory("jl-bestandspas-").FullName;
    private readonly TelAanvragen _rij = new();

    public void Dispose() => Directory.Delete(_map, true);

    private string Cache => Path.Combine(_map, "cache");

    private Bestandskenmerken Dienst() => new(Cache, _rij);

    private string Media(string naam = "film.mkv")
    {
        var pad = Path.Combine(_map, "media", naam);
        Directory.CreateDirectory(Path.GetDirectoryName(pad)!);
        File.WriteAllBytes(pad, new byte[1234]);
        return pad;
    }

    /// <summary>Schrijft een invoer zoals de werker (jl_werker.bestandspas.schrijf_cache) dat doet.</summary>
    private void Invoer(string media, Action<JsonObject>? pas = null)
    {
        var info = new FileInfo(media);
        var invoer = new JsonObject
        {
            ["versie"] = Bestandskenmerken.Versie,
            ["sleutel"] = Bestandskenmerken.Sleutel(media),
            ["grootte"] = info.Length,
            ["mtime_ns"] = ((info.LastWriteTimeUtc - DateTime.UnixEpoch).Ticks * 100) + 37,
            ["kop_hash"] = new string('a', 64),
            ["kop_bytes"] = 1234,
            ["audiospoor"] = 0,
            ["kenmerken"] = new JsonObject { ["audio"] = new JsonObject { ["chromaprint"] = "AQAA" }, ["cues"] = new JsonArray(), ["beeld"] = null },
        };
        pas?.Invoke(invoer);
        Directory.CreateDirectory(Cache);
        File.WriteAllText(Path.Combine(Cache, Bestandskenmerken.Sleutel(media) + ".json"), invoer.ToJsonString());
    }

    [Fact]
    public void SleutelIsGelijkAanDieVanDeWerker()
    {
        // Zelfde vector als test_sleutel_is_gelijk_aan_die_van_de_plugin in tools/analysewerker.
        Assert.Equal("da52cd46f4edfccde1bdf5c63516c04d001124e5bb367f1912881797dcc67fe8", Bestandskenmerken.Sleutel("/media/films/Één film (2020)/film.mkv"));
    }

    [Fact]
    public void GeldigeInvoerGeeftDeKenmerkenZonderAanvraag()
    {
        var media = Media();
        Invoer(media);
        var uit = Dienst().Vraag(media, "F6");
        Assert.Equal("beschikbaar", uit.Stand);
        Assert.Equal("AQAA", uit.Kenmerken!["audio"]!["chromaprint"]!.GetValue<string>());
        Assert.Equal(0, _rij.Aantal);
    }

    [Fact]
    public void OntbrekendeInvoerGeeftNogNietBeschikbaarEnEenAanvraag()
    {
        var media = Media();
        var dienst = Dienst();
        Assert.Equal(new Kenmerkuitkomst("nog_niet_beschikbaar", null), dienst.Vraag(media, "F3"));
        Assert.Equal(new Kenmerkuitkomst("nog_niet_beschikbaar", null), dienst.Vraag(media, "F4"));
        Assert.Equal([(media, "F3"), (media, "F4")], _rij.Aanvragen);
        Assert.False(Directory.Exists(Cache));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"versie\":\"1\"}")]
    [InlineData("ÿþ")]
    public void BeschadigdeInvoerIsOpnieuwRekenenGeenFout(string inhoud)
    {
        var media = Media();
        Directory.CreateDirectory(Cache);
        File.WriteAllText(Path.Combine(Cache, Bestandskenmerken.Sleutel(media) + ".json"), inhoud);
        Assert.Equal("nog_niet_beschikbaar", Dienst().Vraag(media, "F4").Stand);
        Assert.Equal(1, _rij.Aantal);
    }

    [Fact]
    public void DiepGenesteInvoerIsOokOpnieuwRekenen()
    {
        var media = Media();
        Directory.CreateDirectory(Cache);
        File.WriteAllText(Path.Combine(Cache, Bestandskenmerken.Sleutel(media) + ".json"), new string('[', 5000));
        Assert.Equal("nog_niet_beschikbaar", Dienst().Vraag(media, "F4").Stand);
    }

    [Fact]
    public void AndereMtimeGrootteVersieOfSleutelMaaktDeInvoerOngeldig()
    {
        var media = Media();
        foreach (var verstoor in new Action<JsonObject>[]
        {
            i => i["grootte"] = 1235,
            i => i["mtime_ns"] = i["mtime_ns"]!.GetValue<long>() + 1000,
            i => i["versie"] = Bestandskenmerken.Versie + 1,
            i => i["sleutel"] = Bestandskenmerken.Sleutel(media + "x"),
            i => i["kenmerken"] = "geen object",
            i => i["grootte"] = 1234.5,
        })
        {
            Invoer(media, verstoor);
            Assert.Equal("nog_niet_beschikbaar", Dienst().Vraag(media, "F3").Stand);
        }

        Invoer(media);
        Assert.Equal("beschikbaar", Dienst().Vraag(media, "F3").Stand);
        File.SetLastWriteTimeUtc(media, DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal("nog_niet_beschikbaar", Dienst().Vraag(media, "F3").Stand);
    }

    [Fact]
    public void KoppelingAlsInvoerWordtNietGevolgd()
    {
        var media = Media();
        Invoer(media);
        var echt = Path.Combine(Cache, Bestandskenmerken.Sleutel(media) + ".json");
        File.Move(echt, echt + ".echt");
        File.CreateSymbolicLink(echt, echt + ".echt");
        Assert.Equal("nog_niet_beschikbaar", Dienst().Vraag(media, "F3").Stand);
    }

    [Fact]
    public void OngeldigeVraagWordtGeweigerdZonderAanvraag()
    {
        var dienst = Dienst();
        Assert.Throws<ArgumentException>(() => dienst.Vraag(Media(), "F9"));
        Assert.Throws<ArgumentException>(() => dienst.Vraag("media/film.mkv", "F3"));
        Assert.Equal(new Kenmerkuitkomst("nog_niet_beschikbaar", null), dienst.Vraag(Path.Combine(_map, "weg.mkv"), "F3"));
        Assert.Equal(0, _rij.Aantal);
    }

    [Fact]
    public void DeContainerGeeftDeDienstOpDeCachemapVanJellyLeon()
    {
        using var h = new Harnas();
        var dienst = h.Dienst<Bestandskenmerken>();
        var paden = h.Dienst<JlPaths>();
        var media = Media();
        var cache = Path.Combine(paden.CacheRoot, "bestandspas");
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache, Bestandskenmerken.Sleutel(media) + ".json"), "{");
        Assert.Equal("nog_niet_beschikbaar", dienst.Vraag(media, "F4").Stand);

        // De aanvraag gaat naar de ene wachtrij van de planner (S-G1-36), alleen voor een actieve module met dat jobtype.
        Assert.Equal(0, h.Dienst<BatchWachtrij>().Aantal);
        h.Schakelaars.Zet("quality", true);
        Assert.Equal("nog_niet_beschikbaar", dienst.Vraag(media, "F4").Stand);
        Assert.Equal(1, h.Dienst<BatchWachtrij>().Aantal);
        Assert.Same(h.Dienst<BatchWachtrij>(), h.Dienst<IBestandspasAanvragen>());
    }

    /// <summary>Telt de aanvragen; de wachtrij zelf is getest in <c>BatchWachtrijTests</c>.</summary>
    private sealed class TelAanvragen : IBestandspasAanvragen
    {
        public List<(string Pad, string Afnemer)> Aanvragen { get; } = [];

        public int Aantal => Aanvragen.Count;

        public bool VraagAan(string mediapad, string afnemer)
        {
            Aanvragen.Add((mediapad, afnemer));
            return true;
        }
    }
}
