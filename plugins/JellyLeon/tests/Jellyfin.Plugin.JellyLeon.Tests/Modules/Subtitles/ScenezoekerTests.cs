using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>
/// Scènezoeker B03-008, serverdeel (S-G4-49): zoeken in de tekst van bestaande ondertitelsporen met tijdcode, alleen voor
/// items die de aangemelde gebruiker mag zien (EX36). De pauze door een kijksessie staat in <c>PlannerTests</c>
/// (<c>Scenezoeker_PlaybackStartPauzeertDeIndexbouw</c>).
/// </summary>
public sealed class ScenezoekerTests : IDisposable
{
    private static readonly Guid _bib = Guid.Parse("5a5a5a5a-1111-4222-8333-444444444444");
    private readonly Harnas _h = new();
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("11111111-2222-4333-8444-555555555555") };
    private readonly User _kind = new("kind", "lokaal", "lokaal") { Id = Guid.Parse("22222222-3333-4444-8555-666666666666") };
    private readonly User _zonderRecht = new("gast", "lokaal", "lokaal") { Id = Guid.Parse("33333333-4444-4555-8666-777777777777") };
    private readonly string _media;
    private readonly List<BaseItem> _videos = [];

    public ScenezoekerTests()
    {
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
        foreach (var u in new[] { _kijker, _kind, _zonderRecht })
        {
            _h.Gebruikers.Setup(g => g.GetUserById(u.Id)).Returns(u);
        }

        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>())).Returns(() => _videos);
        Als(_kijker, isKid: false);
    }

    public void Dispose() => _h.Dispose();

    private void Als(User gebruiker, bool isKid) => _h.Sessies.Wie = new(gebruiker.Id, false, isKid);

    /// <summary>Een film met een (leeg) mediabestand; zichtbaar voor de gegeven gebruikers (de ene rechtencontrole van Jellyfin).</summary>
    private Movie Film(string naam, IReadOnlyList<MediaStream> stromen, params User[] zichtbaarVoor)
    {
        var pad = Path.Combine(_media, naam + ".mkv");
        File.WriteAllBytes(pad, [1, 2, 3]);
        var film = new Movie { Id = Guid.NewGuid(), Name = naam, Path = pad, RunTimeTicks = TimeSpan.FromMinutes(10).Ticks };
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.Is<MediaBrowser.Controller.Persistence.MediaStreamQuery>(q => q.ItemId == film.Id))).Returns(stromen.ToList());
        foreach (var u in new[] { _kijker, _kind, _zonderRecht })
        {
            _h.Bibliotheek.Setup(b => b.GetItemById<Video>(film.Id, u)).Returns(zichtbaarVoor.Contains(u) ? film : null);
        }

        _videos.Add(film);
        return film;
    }

    /// <summary>Een extern ondertitelspoor: het corpusbestand <c>en.srt</c> naast de film.</summary>
    private MediaStream Corpus(string naam)
    {
        var doel = Path.Combine(_media, naam + ".en.srt");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "corpus-en.srt"), doel);
        return new MediaStream { Type = MediaStreamType.Subtitle, Index = 0, Codec = "srt", Language = "eng", IsExternal = true, Path = doel };
    }

    private static MediaStream Ingebed() => new() { Type = MediaStreamType.Subtitle, Index = 2, Codec = "subrip", Language = "nld" };

    /// <summary>De featurecache van de bestandspas (S-G1-34) met één ingebed cuespoor, zoals de werker hem schrijft.</summary>
    private void Bestandspas(Movie film, params (double Van, double Tot, string Tekst)[] cues)
    {
        var info = new FileInfo(film.Path);
        var doel = _h.Dienst<Bestandskenmerken>().Cachebestand(film.Path);
        Directory.CreateDirectory(doel.DirectoryName!);
        var spoor = new JsonObject
        {
            ["spoorsleutel"] = "emb:2:subrip:nld",
            ["machinevertaling"] = false,
            ["taal"] = "nl",
            ["cues"] = new JsonArray(cues.Select(c => (JsonNode)new JsonArray(c.Van, c.Tot, string.Empty, c.Tekst)).ToArray()),
        };
        File.WriteAllText(doel.FullName, new JsonObject
        {
            ["versie"] = Bestandskenmerken.Versie,
            ["sleutel"] = Bestandskenmerken.Sleutel(film.Path),
            ["grootte"] = info.Length,
            ["mtime_ns"] = (info.LastWriteTimeUtc - DateTime.UnixEpoch).Ticks * 100,
            ["kenmerken"] = new JsonObject { ["cues"] = new JsonArray(spoor) },
        }.ToJsonString());
    }

    private (int, bool) Bouw() => _h.Dienst<SceneZoeker>().Bouw(() => true, TestContext.Current.CancellationToken);

    private Task<Antwoord> Zoek(string q, string extra = "") => _h.Roep("scenes.search", query: "q=" + Uri.EscapeDataString(q) + extra);

    private Task<Antwoord> Scenes(Guid item, string extra = "") => _h.Roep("scenes.item", query: "item_id=" + item + extra);

    [Fact]
    public async Task Positief_ZinUitCorpusspoor_GeeftItemMetTijdcodeVanDieCue()
    {
        var film = Film("Testfilm", [Corpus("Testfilm")], _kijker);
        Assert.Equal((1, false), Bouw());

        // Regel 2 van en.srt: 00:01:08,000 --> 00:01:11,000; hoofdletters en witruimte tellen niet.
        var antwoord = await Zoek("the OLD man  walked slowly");

        Assert.True(antwoord.Status == 200, antwoord.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SceneSearch", antwoord.Json!));
        Assert.Equal(1, antwoord.Json!["total"]!.GetValue<int>());
        var item = antwoord.Json["items"]![0]!;
        Assert.Equal(film.Id.ToString(), item["item_id"]!.GetValue<string>());
        Assert.Equal("ondertiteltekst", item["reason"]!.GetValue<string>());
        var treffer = Assert.Single(item["hits"]!.AsArray())!;
        Assert.Equal(68_000, treffer["start_ms"]!.GetValue<long>());
        Assert.Equal(71_000, treffer["end_ms"]!.GetValue<long>());
        Assert.Equal("The old man walked slowly along the path to the village.", treffer["text"]!.GetValue<string>());
        Assert.Matches("^ext:[0-9a-f]{64}$", treffer["track_key"]!.GetValue<string>());
    }

    [Fact]
    public async Task Positief_IngebedSpoorUitDeBestandspas_EnScenesGeeftDeCuesMetTijdcode()
    {
        var film = Film("Sintel", [Ingebed()], _kijker);
        Bestandspas(film, (12.5, 14.0, "<i>Hallo daar, Sintel!</i>"), (20.0, 22.25, "Waar is de draak?"), (30.0, 31.0, "{\\an8}   "));
        Bouw();

        var zoek = await Zoek("SINTEL");
        var treffer = Assert.Single(zoek.Json!["items"]![0]!["hits"]!.AsArray())!;
        Assert.Equal((12_500L, "Hallo daar, Sintel!", "emb:2:subrip:nld"), (treffer["start_ms"]!.GetValue<long>(), treffer["text"]!.GetValue<string>(), treffer["track_key"]!.GetValue<string>()));

        var scenes = await Scenes(film.Id, "&limit=1");
        Assert.True(scenes.Status == 200, scenes.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SceneCues", scenes.Json!));
        Assert.Equal("geindexeerd", scenes.Json!["state"]!.GetValue<string>());
        Assert.Equal(2, scenes.Json["cues_total"]!.GetValue<int>()); // de lege cue (alleen een etiket) is geen tekst
        Assert.Equal(12_500, scenes.Json["cues"]![0]!["start_ms"]!.GetValue<long>());
        Assert.Equal("1", scenes.Json["next_cursor"]!.GetValue<string>());
        var tweede = await Scenes(film.Id, "&limit=1&cursor=1");
        Assert.Equal((20_000L, 22_250L), (tweede.Json!["cues"]![0]!["start_ms"]!.GetValue<long>(), tweede.Json["cues"]![0]!["end_ms"]!.GetValue<long>()));
    }

    [Fact]
    public async Task Negatief_a_ItemZonderOndertitelspoor_GeenResultaatEnGeenVerzonnenTekst()
    {
        var zonder = Film("Stil", [], _kijker);
        var wachtend = Film("Wachtend", [Ingebed()], _kijker); // ingebed spoor, maar de bestandspas is er nog niet
        Bouw();

        Assert.Equal(0, (await Zoek("the old man")).Json!["total"]!.GetValue<int>());
        var stil = await Scenes(zonder.Id);
        Assert.Equal(("geen_tekstspoor", 0), (stil.Json!["state"]!.GetValue<string>(), stil.Json["cues"]!.AsArray().Count));
        var wacht = await Scenes(wachtend.Id);
        Assert.Equal(("nog_niet_geindexeerd", 0), (wacht.Json!["state"]!.GetValue<string>(), wacht.Json["cues"]!.AsArray().Count));
        Assert.Null(_h.Dienst<SubtitlesModule>().SceneAantal(wachtend.Id));
    }

    [Fact]
    public async Task Negatief_b_KindEnGebruikerZonderRecht_ZienHetItemNiet_OokNietViaScenesOfAantallen()
    {
        var volwassen = Film("Volwassen", [Corpus("Volwassen")], _kijker); // ouderlijk toezicht: niet voor het kind
        var kinderfilm = Film("Kinderfilm", [Corpus("Kinderfilm")], _kijker, _kind);
        Bouw();

        Assert.Equal(2, (await Zoek("old man")).Json!["total"]!.GetValue<int>());

        Als(_kind, isKid: true);
        var kind = await Zoek("old man");
        Assert.Equal(1, kind.Json!["total"]!.GetValue<int>());
        Assert.Equal(kinderfilm.Id.ToString(), Assert.Single(kind.Json["items"]!.AsArray())!["item_id"]!.GetValue<string>());
        Assert.DoesNotContain(volwassen.Id.ToString(), kind.Json.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(404, (await Scenes(volwassen.Id)).Status);
        Assert.Equal(200, (await Scenes(kinderfilm.Id)).Status);

        Als(_zonderRecht, isKid: false);
        var gast = await Zoek("old man");
        Assert.Equal(0, gast.Json!["total"]!.GetValue<int>());
        Assert.Empty(gast.Json["items"]!.AsArray());
        foreach (var id in new[] { volwassen.Id, kinderfilm.Id })
        {
            var verborgen = await Scenes(id);
            var onbekend = await Scenes(Guid.NewGuid());
            Assert.Equal((404, "not_found"), (verborgen.Status, verborgen.Code));
            Assert.Equal((onbekend.Status, onbekend.Code), (verborgen.Status, verborgen.Code));
        }
    }

    [Fact]
    public async Task Negatief_c_TermAlleenInVerborgenItem_GeeftExactHetzelfdeAntwoordAlsGeenTreffer()
    {
        var verborgen = Film("Verborgen", [Ingebed()]);
        Bestandspas(verborgen, (5.0, 6.0, "Het geheime woord is zeppelinvaart."));
        Film("Zichtbaar", [Corpus("Zichtbaar")], _kijker);
        Bouw();

        var alleenVerborgen = await Zoek("zeppelinvaart");
        var nergens = await Zoek("qwxyzvlm");

        Assert.Equal(200, alleenVerborgen.Status);
        Assert.Equal(nergens.Status, alleenVerborgen.Status);
        Assert.Equal(nergens.Json!.ToJsonString(), alleenVerborgen.Json!.ToJsonString());
        Assert.Equal(0, alleenVerborgen.Json["total"]!.GetValue<int>());
        // Ook de beheerder (zonder bibliotheekrecht op dit item) ziet niets: rechten gaan via de gebruiker, niet via de rol.
        _h.Sessies.Wie = new(_kijker.Id, true, false);
        Assert.Equal(nergens.Json.ToJsonString(), (await Zoek("zeppelinvaart")).Json!.ToJsonString());
        Assert.Equal(404, (await Scenes(verborgen.Id)).Status);
    }

    [Fact]
    public async Task Negatief_d_ModuleUitIs404_NietAangemeldIs401()
    {
        var film = Film("Testfilm", [Corpus("Testfilm")], _kijker);
        Bouw();

        _h.Sessies.Wie = null;
        Assert.Equal(401, (await Zoek("old man")).Status);
        Assert.Equal(401, (await Scenes(film.Id)).Status);

        Als(_kijker, isKid: false);
        _h.Schakelaars.Zet("subtitles", false);
        var zoek = await Zoek("old man");
        Assert.Equal((404, "not_found"), (zoek.Status, zoek.Code));
        Assert.Equal((404, "not_found"), ((await Scenes(film.Id)).Status, (await Scenes(film.Id)).Code));
        // Met de module uit bouwt de index ook niet verder.
        Assert.True(Bouw().Item2);
    }

    [Theory]
    [InlineData("q=a")]
    [InlineData("q=%20%20")]
    [InlineData("")]
    [InlineData("q=old&limit=0")]
    [InlineData("q=old&limit=51")]
    [InlineData("q=old&cursor=-1")]
    [InlineData("q=old&q=man")]
    public async Task Zoek_OngeldigeParameters_Zijn422(string query) =>
        Assert.Equal(422, (await _h.Roep("scenes.search", query: query)).Status);

    [Fact]
    public async Task Zoektekens_ZijnGeenPatroon_EnHerindexNaWijziging()
    {
        var film = Film("Testfilm", [Corpus("Testfilm")], _kijker);
        Assert.Equal((1, false), Bouw());
        Assert.Equal(0, (await Zoek("%_%")).Json!["total"]!.GetValue<int>());
        Assert.Equal((0, false), Bouw()); // ongewijzigd: niet opnieuw gelezen, wel bewaard
        Assert.Equal(1, (await Zoek("old man")).Json!["total"]!.GetValue<int>());

        // Het item verdwijnt uit de bibliotheek: na een volledige ronde staat het niet meer in de index.
        _videos.Clear();
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(5);
        Bouw();
        Assert.Null(_h.Dienst<SubtitlesModule>().SceneAantal(film.Id));
    }

    [Fact]
    public void Routes_HorenBijModuleSubtitles_EnBinnen1MiB()
    {
        foreach (var id in new[] { "scenes.search", "scenes.item" })
        {
            var route = RouteTable.Zoek(id);
            Assert.Equal(("GET", "subtitles", JlAuth.GebruikersSessie), (route.Methode, route.Module, route.Auth));
            Assert.True(route.MaxBytes <= Jellyfin.Plugin.JellyLeon.Core.Errors.Fouten.MaxBodyBytes);
        }
    }
}
