using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>Taal uit de tekst (B03-041, werkertaak subtitle.inventory): bewaard per extern spoor en gebruikt door de NL-status.</summary>
public sealed class TekstTaalTests : IDisposable
{
    private static readonly Guid _bib = Guid.Parse("5a5a5a5a-1111-4222-8333-444444444444");
    private readonly Harnas _h = new();
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("11111111-2222-4333-8444-555555555555") };
    private readonly string _media;

    public TekstTaalTests()
    {
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
        _h.Gebruikers.Setup(g => g.GetUserById(_kijker.Id)).Returns(_kijker);
    }

    public void Dispose() => _h.Dispose();

    private SubtitlesModule Module => _h.Dienst<SubtitlesModule>();

    private static JsonObject Klaar(string taal = "nl", double zekerheid = 0.99, double nl = 1.0, int cues = 26) =>
        new() { ["cues"] = cues, ["taal"] = taal, ["zekerheid"] = zekerheid, ["nl_aandeel"] = nl };

    private string Bestand(string naam, string inhoud = "1\n00:00:01,000 --> 00:00:02,000\nHallo\n")
    {
        var pad = Path.Combine(_media, naam);
        File.WriteAllText(pad, inhoud);
        return pad;
    }

    private void Meld(string pad, JsonObject klaar) => Module.NeemOp(new BatchTaak(1, SubtitlesModule.ModuleSlug, SubtitlesModule.InventarisJob, 1, pad, "F3"), klaar, _h.Klok.Nu);

    private async Task<(Movie Film, JsonNode Antwoord)> Item(string pad, string tag)
    {
        var film = new Movie { Id = Guid.NewGuid(), Name = "Film", Path = Path.Combine(_media, "Film.mkv") };
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.Is<MediaBrowser.Controller.Persistence.MediaStreamQuery>(q => q.ItemId == film.Id)))
            .Returns([new MediaStream { Type = MediaStreamType.Subtitle, Index = 0, Codec = "srt", Language = tag, IsExternal = true, Path = pad }]);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(film.Id, _kijker)).Returns(film);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(film)).Returns([new Folder { Id = _bib }]);
        var antwoord = await _h.Roep("subtitles.item", pad: new() { ["itemId"] = film.Id.ToString() });
        Assert.Equal(200, antwoord.Status);
        return (film, antwoord.Json!);
    }

    [Fact]
    public async Task VerkeerdGetagdNl_WordtAlsNlHerkend_EnGeeftEenSignaalVoorF4()
    {
        var pad = Bestand("Film.srt");
        var (_, voor) = await Item(pad, "und");
        Assert.NotEqual("menselijk_aanwezig", voor["nl_status"]!.GetValue<string>());
        Assert.Null(voor["tracks"]![0]!["language_detected"]);

        Meld(pad, Klaar());
        var (film, na) = await Item(pad, "und");

        Assert.Equal("menselijk_aanwezig", na["nl_status"]!.GetValue<string>());
        Assert.Equal("nl", na["tracks"]![0]!["language_detected"]!.GetValue<string>());
        Assert.Equal(0.99, na["tracks"]![0]!["language_confidence"]!.GetValue<double>());
        Assert.Equal("tekst_nl_tag_anders", Assert.Single(Module.Signalen(film.Id)).Value);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleItemStatus", na));
    }

    [Fact]
    public async Task Negatief_EngelseTekstMetUndTag_BlijftZonderNl_ZonderSignaal()
    {
        var pad = Bestand("Film.srt");
        Meld(pad, Klaar("en", 0.98, 0.0));

        var (film, antwoord) = await Item(pad, "und");

        Assert.NotEqual("menselijk_aanwezig", antwoord["nl_status"]!.GetValue<string>());
        Assert.Equal("en", antwoord["tracks"]![0]!["language_detected"]!.GetValue<string>());
        Assert.Empty(Module.Signalen(film.Id));
    }

    [Fact]
    public async Task NlTagMetAndereTekst_GeeftEenSignaal_MaarVerandertDeStatusNiet()
    {
        var pad = Bestand("Film.srt");
        Meld(pad, Klaar("en", 0.98, 0.0));

        var (film, antwoord) = await Item(pad, "nld");

        Assert.Equal("menselijk_aanwezig", antwoord["nl_status"]!.GetValue<string>());
        Assert.Equal("tag_nl_tekst_anders", Assert.Single(Module.Signalen(film.Id)).Value);
    }

    [Theory]
    [InlineData("<script>", 0.9, 1.0, 26)]
    [InlineData("nl", 1.5, 1.0, 26)]
    [InlineData("nl", 0.9, -0.1, 26)]
    [InlineData("nl", 0.9, 1.0, 0)]
    [InlineData("n", 0.9, 1.0, 26)]
    public async Task Negatief_OngeldigWerkerantwoord_WordtNietBewaard(string taal, double zekerheid, double nl, int cues)
    {
        var pad = Bestand("Film.srt");
        Meld(pad, Klaar(taal, zekerheid, nl, cues));
        Module.NeemOp(new BatchTaak(2, SubtitlesModule.ModuleSlug, "quality.scan", 1, pad, "F4"), Klaar(), _h.Klok.Nu);
        Module.NeemOp(new BatchTaak(3, SubtitlesModule.ModuleSlug, SubtitlesModule.InventarisJob, 1, pad, "F3"), new JsonObject { ["taal"] = 5 }, _h.Klok.Nu);

        var (_, antwoord) = await Item(pad, "und");

        Assert.Null(antwoord["tracks"]![0]!["language_detected"]);
        Assert.Single(Module.BatchTaken([_media]));
    }

    [Fact]
    public void BatchTaken_AlleenTekstbestanden_NietAlGemeten_EnOpnieuwNaWijziging()
    {
        var srt = Bestand("a.srt");
        Bestand("b.VTT"); // WebVTT: in v1 niet ondersteund, dus geen taak
        Bestand("c.ass");
        Bestand("film.mkv");
        Bestand("poster.jpg");
        Directory.CreateDirectory(Path.Combine(_media, "s01"));
        Bestand(Path.Combine("s01", "d.ssa"));

        var taken = Module.BatchTaken([_media, Path.Combine(_h.Map, "weg")]).ToList();
        Assert.Equal(["a.srt", "c.ass", Path.Combine("s01", "d.ssa")], taken.Select(t => Path.GetRelativePath(_media, t.Bron)).Order(StringComparer.Ordinal));
        Assert.All(taken, t => Assert.Equal(SubtitlesModule.InventarisJob, t.JobType));

        Meld(srt, Klaar());
        Assert.DoesNotContain(srt, Module.BatchTaken([_media]).Select(t => t.Bron));

        File.WriteAllText(srt, "gewijzigd, dus een andere track_key");
        Assert.Contains(srt, Module.BatchTaken([_media]).Select(t => t.Bron));
    }

    [Fact]
    public void Kosten_BlijvenBinnenDeGrenzenVanDePlanner()
    {
        Assert.Equal(Module.JobTypes, Module.Kosten.Select(k => k.JobType));
        Assert.All(Module.Kosten, k => Assert.Null(PlannerRegels.KostenAfwijking(k)));
        Assert.Equal([SubtitlesModule.InventarisJob, SubtitlesModule.SyncJob, SubtitlesModule.VertaalJob], Module.JobTypes);
        Assert.True(PlannerRegels.IsTekstTaak(SubtitlesModule.InventarisJob));
        Assert.True(PlannerRegels.IsTekstTaak(SubtitlesModule.SyncJob));
        Assert.False(PlannerRegels.IsTekstTaak("quality.scan"));
    }
}
