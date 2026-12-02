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

/// <summary>Ondertitelsync (B03-042, werkertaak subtitle.sync): koppeling aan de video, uitkomst per extern spoor in subtitles.db en op de itemroute.</summary>
public sealed class SyncTests : IDisposable
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly Guid _bib = Guid.Parse("5a5a5a5a-1111-4222-8333-444444444445");
    private readonly Harnas _h = new();
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("11111111-2222-4333-8444-555555555555") };
    private readonly string _media;

    public SyncTests()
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

    private string Bestand(string naam, string inhoud = "1\n00:00:01,000 --> 00:00:02,000\nHallo\n")
    {
        var pad = Path.Combine(_media, naam);
        Directory.CreateDirectory(Path.GetDirectoryName(pad)!);
        File.WriteAllText(pad, inhoud);
        return pad;
    }

    private static JsonObject Klaar(string uitkomst, string? reden = null, int? rest = 40, string? sha = null) => new()
    {
        ["uitkomst"] = uitkomst,
        ["reden"] = reden,
        ["rest_ms"] = rest,
        ["offset_ms"] = -2440,
        ["score"] = 10436.0,
        ["kopie"] = sha is null ? null : new JsonObject { ["sleutel"] = "x", ["sha256"] = sha, ["bytes"] = 10 },
    };

    private void Meld(string pad, JsonObject klaar) =>
        Module.NeemOp(new BatchTaak(1, SubtitlesModule.ModuleSlug, SubtitlesModule.SyncJob, 1, pad, "F3"), klaar, _h.Klok.Nu);

    private System.Collections.Generic.List<string> SyncTaken() =>
        Module.BatchTaken([_media]).Where(t => t.JobType == SubtitlesModule.SyncJob).Select(t => Path.GetRelativePath(_media, t.Bron)).ToList();

    private async Task<JsonNode> Item(string pad)
    {
        var film = new Movie { Id = Guid.NewGuid(), Name = "Film", Path = Path.Combine(_media, "Film.mkv") };
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.Is<MediaBrowser.Controller.Persistence.MediaStreamQuery>(q => q.ItemId == film.Id)))
            .Returns([new MediaStream { Type = MediaStreamType.Subtitle, Index = 0, Codec = "srt", Language = "nld", IsExternal = true, Path = pad }]);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(film.Id, _kijker)).Returns(film);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(film)).Returns([new Folder { Id = _bib }]);
        var antwoord = await _h.Roep("subtitles.item", pad: new() { ["itemId"] = film.Id.ToString() });
        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleItemStatus", antwoord.Json!));
        return antwoord.Json!["tracks"]![0]!;
    }

    [Fact]
    public void VideoBij_KoppeltOpNaamInDezelfdeMap_LangsteNaamWint()
    {
        var map = new[] { "/m/Film.mkv", "/m/Film.Director.mkv", "/m/Film.nl.srt", "/m/Film.Director.nl.srt", "/m/Ander.mp4", "/m/s/Film.mkv" };
        Assert.Equal("/m/Film.mkv", SubtitlesModule.VideoBij("/m/Film.nl.srt", map));
        Assert.Equal("/m/Film.Director.mkv", SubtitlesModule.VideoBij("/m/Film.Director.nl.srt", map));
        Assert.Null(SubtitlesModule.VideoBij("/m/Filmpje.srt", map)); // geen punt na de naam
        Assert.Null(SubtitlesModule.VideoBij("/m/Ander.mp4.srt", ["/m/Ander.jpg"])); // geen video
        Assert.Null(SubtitlesModule.VideoBij("/m/t/Film.nl.srt", map)); // andere map
    }

    [Fact]
    public void BatchTaken_EenSyncPerTekstbestandMetVideo_NietVoorWebVtt_EnOpnieuwNaWijziging()
    {
        Bestand("Film.mkv", "video");
        var srt = Bestand("Film.nl.srt");
        Bestand("Film.en.ass");
        Bestand("Film.nl.vtt");
        Bestand("Los.srt");
        Bestand(Path.Combine("s01", "E01.mp4"), "video");
        Bestand(Path.Combine("s01", "E01.srt"));

        Assert.Equal(["Film.en.ass", "Film.nl.srt", Path.Combine("s01", "E01.srt")], SyncTaken().Order(StringComparer.Ordinal));

        Meld(srt, Klaar("gesynchroniseerd", sha: Sha));
        Assert.DoesNotContain("Film.nl.srt", SyncTaken());

        File.WriteAllText(srt, "gewijzigd, dus een andere track_key");
        Assert.Contains("Film.nl.srt", SyncTaken());

        Meld(srt, Klaar("niet_te_synchroniseren", "score_niet_positief"));
        Assert.DoesNotContain("Film.nl.srt", SyncTaken());
        File.WriteAllText(Path.Combine(_media, "Film.mkv"), "een andere video");
        File.SetLastWriteTimeUtc(Path.Combine(_media, "Film.mkv"), DateTime.UtcNow.AddMinutes(1));
        Assert.Contains("Film.nl.srt", SyncTaken()); // de uitkomst hoort bij deze video
    }

    [Fact]
    public void Verzoek_BevatVideoEnOndertitel_EnAlleenVoorDeSync()
    {
        var video = Bestand("Film.mkv", "video");
        var srt = Bestand("Film.nl.srt");
        var verzoek = Module.Verzoek(new BatchTaak(1, SubtitlesModule.ModuleSlug, SubtitlesModule.SyncJob, 1, srt, "F3"));
        Assert.Equal(new JsonObject { ["taak"] = "subtitle.sync", ["bron"] = video, ["ondertitel"] = srt }.ToJsonString(), verzoek!.ToJsonString());
        Assert.Null(Module.Verzoek(new BatchTaak(2, SubtitlesModule.ModuleSlug, SubtitlesModule.InventarisJob, 1, srt, "F3")));
        File.Delete(video);
        Assert.Null(Module.Verzoek(new BatchTaak(3, SubtitlesModule.ModuleSlug, SubtitlesModule.SyncJob, 1, srt, "F3")));
    }

    [Theory]
    [InlineData("gesynchroniseerd", null, 40, "geaccepteerd")]
    [InlineData("niet_te_synchroniseren", "te_weinig_cues", null, "niet_te_synchroniseren")]
    [InlineData("geweigerd", "spoor_zonder_spraak", null, "niet_te_synchroniseren")]
    [InlineData("andere_versie", "vensters_wijken_af", 2200, "andere_versie")]
    [InlineData("te_beoordelen", "vermoedelijke_knip", 5000, "vermoedelijke_knip")]
    [InlineData("te_beoordelen", "kruiscontrole", 60, "niet_te_synchroniseren")]
    public async Task Uitkomst_StaatOpDeItemroute_AlsSyncVerdictEnRestfout(string uitkomst, string? reden, int? rest, string oordeel)
    {
        Bestand("Film.mkv", "video");
        var srt = Bestand("Film.nl.srt");
        Assert.Equal("niet_gemeten", (await Item(srt))["sync_verdict"]!.GetValue<string>());

        Meld(srt, Klaar(uitkomst, reden, rest, uitkomst == "gesynchroniseerd" ? Sha : null));

        var spoor = await Item(srt);
        Assert.Equal(oordeel, spoor["sync_verdict"]!.GetValue<string>());
        Assert.Equal(rest, spoor["sync_residual_ms"]?.GetValue<int>());
    }

    [Fact]
    public async Task Negatief_OngeldigWerkerantwoord_WordtNietBewaard()
    {
        Bestand("Film.mkv", "video");
        var srt = Bestand("Film.nl.srt");
        Meld(srt, Klaar("gepubliceerd"));                                     // onbekende uitkomst
        Meld(srt, Klaar("niet_te_synchroniseren", "Vrije tekst <script>"));   // vrije reden
        Meld(srt, Klaar("andere_versie", "x", -5));                            // negatieve restfout
        Meld(srt, Klaar("gesynchroniseerd"));                                  // geaccepteerd zonder kopie
        Meld(srt, Klaar("andere_versie", "x", sha: Sha));                      // kopie bij een afgekeurde sync
        Meld(srt, Klaar("gesynchroniseerd", sha: "ABC"));                      // geen sha256
        Meld(srt, new JsonObject { ["uitkomst"] = 5 });
        Module.NeemOp(new BatchTaak(2, SubtitlesModule.ModuleSlug, SubtitlesModule.InventarisJob, 1, srt, "F3"), Klaar("gesynchroniseerd", sha: Sha), _h.Klok.Nu);

        Assert.Equal("niet_gemeten", (await Item(srt))["sync_verdict"]!.GetValue<string>());
        Assert.Contains("Film.nl.srt", SyncTaken());
    }

    [Fact]
    public void Negatief_ZonderVideo_GeenUitkomstBewaard()
    {
        var srt = Bestand("Los.nl.srt");
        Meld(srt, Klaar("gesynchroniseerd", sha: Sha));
        var spoor = Assert.Single(Module.MetSync([new Spoor(OndertitelInventaris.ExternSleutel(srt), 0, "text", "nld", [], "extern")]));
        Assert.Null(spoor.Sync);
    }
}
