using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>Module Subtitles, subfase 3A (B03-040): inventaris, track_key, NL-status, dekking; alleen lezen.</summary>
public sealed class SubtitlesTests : IDisposable
{
    private static readonly Guid _bib = Guid.Parse("5a5a5a5a-1111-4222-8333-444444444444");
    private readonly Harnas _h = new();
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("11111111-2222-4333-8444-555555555555") };
    private readonly string _media;

    public SubtitlesTests()
    {
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
        _h.Gebruikers.Setup(g => g.GetUserById(_kijker.Id)).Returns(_kijker);
        _h.Bibliotheek.Setup(b => b.GetVirtualFolders()).Returns([new() { ItemId = _bib.ToString(), Name = "Films", Locations = [_media] }]);
    }

    public void Dispose() => _h.Dispose();

    private static MediaStream Ingebed(int index, string taal, string codec = "subrip", string? titel = null) =>
        new() { Type = MediaStreamType.Subtitle, Index = index, Codec = codec, Language = taal, Title = titel };

    private static MediaStream Extern(int index, string pad, string taal) =>
        new() { Type = MediaStreamType.Subtitle, Index = index, Codec = "srt", Language = taal, IsExternal = true, Path = pad };

    private Movie Film(string naam, IReadOnlyList<MediaStream> stromen)
    {
        var film = new Movie { Id = Guid.NewGuid(), Name = naam, Path = Path.Combine(_media, naam + ".mkv") };
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.Is<MediaBrowser.Controller.Persistence.MediaStreamQuery>(q => q.ItemId == film.Id))).Returns(stromen);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(film.Id, _kijker)).Returns(film);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(film)).Returns([new Folder { Id = _bib }]);
        return film;
    }

    private Task<Antwoord> Item(Guid id) => _h.Roep("subtitles.item", pad: new() { ["itemId"] = id.ToString() });

    [Fact]
    public void TrackKey_BlijftGelijkAlsExternSpoorErbijKomtOfVerdwijnt()
    {
        var srt = Path.Combine(_media, "Film.nl.srt");
        File.WriteAllText(srt, "1\n00:00:01,000 --> 00:00:02,000\nHallo\n");
        // Zonder extern spoor: audio op 1, ondertitels op 2 en 3. Met extern spoor zet Jellyfin dat vooraan en schuiven de indexen op.
        var zonder = OndertitelInventaris.Sporen([Ingebed(2, "eng"), Ingebed(3, "nld", titel: "Commentaar")], [_media]);
        var met = OndertitelInventaris.Sporen([Extern(0, srt, "nld"), Ingebed(3, "eng"), Ingebed(4, "nld", titel: "Commentaar")], [_media]);

        Assert.Equal(zonder.Select(s => s.TrackKey), met.Where(s => s.Herkomst == "ingebed").Select(s => s.TrackKey));
        Assert.NotEqual(zonder[0].StreamIndex, met[1].StreamIndex);
        Assert.Matches("^ext:[0-9a-f]{64}$", met[0].TrackKey);
        Assert.Equal("extern_media", met[0].Herkomst);
        Assert.Contains("commentary", met[2].Vlaggen);

        var weer = OndertitelInventaris.Sporen([Ingebed(2, "eng"), Ingebed(3, "nld", titel: "Commentaar")], [_media]);
        Assert.Equal(zonder.Select(s => s.TrackKey), weer.Select(s => s.TrackKey));
    }

    [Fact]
    public async Task Sintel_MetIngebedNl_IsMenselijkAanwezig()
    {
        // Sintel (open film) heeft ingebedde tekstondertitels in een tiental talen, waaronder Nederlands.
        var sintel = Film("Sintel", [Ingebed(2, "eng"), Ingebed(3, "deu"), Ingebed(4, "nld", codec: "ass"), Ingebed(5, "fra")]);

        var antwoord = await Item(sintel.Id);

        Assert.True(antwoord.Status == 200, antwoord.Json?.ToJsonString());
        Assert.Equal("menselijk_aanwezig", antwoord.Json!["nl_status"]!.GetValue<string>());
        Assert.Equal(4, antwoord.Json["tracks"]!.AsArray().Count);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleItemStatus", antwoord.Json));
        Assert.Equal(4, _h.Dienst<SubtitlesModule>().TrackKeys(sintel.Id).Count);
    }

    [Fact]
    public async Task ItemZonderNl_WachtOpMediaGuardOfWachtrij()
    {
        var film = Film("Zonder", [Ingebed(2, "eng"), Ingebed(3, "deu")]);

        var antwoord = await Item(film.Id);

        Assert.Contains(antwoord.Json!["nl_status"]!.GetValue<string>(), new[] { "in_wachtrij", "wacht_op_mediaguard" });
        // De beslisregel zelf (S-G3-07): zonder MediaGuard-meting en een oud item is de wachttijd voorbij.
        var oud = DateTimeOffset.UnixEpoch;
        var nu = _h.Klok.Nu;
        string Uitkomst(IReadOnlyList<Spoor> sporen) => Beslisregels.Beslis(new BeslisInvoer(sporen, Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MgOndertitels.Zonder(Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MgStatus.Onbekend, "x"), [], oud), nu).Status;
        Assert.Equal("in_wachtrij", Uitkomst(OndertitelInventaris.Sporen([Ingebed(2, "eng")], [])));
        Assert.Equal("niet_mogelijk", Uitkomst(OndertitelInventaris.Sporen([Ingebed(2, "eng", codec: "PGSSUB")], [])));
        Assert.Equal("menselijk_aanwezig", Uitkomst(OndertitelInventaris.Sporen([Ingebed(2, "nl-BE")], [])));
    }

    [Fact]
    public async Task Negatief_ZonderBibliotheekrecht_Is404()
    {
        var verborgen = Guid.NewGuid();
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(verborgen, _kijker)).Returns((Video?)null);

        Assert.Equal(404, (await Item(verborgen)).Status);
        Assert.Equal(404, (await Item(Guid.NewGuid())).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.item", pad: new() { ["itemId"] = "geen-guid" })).Status);
        Assert.Empty(_h.Dienst<SubtitlesModule>().TrackKeys(verborgen));
    }

    [Fact]
    public async Task ModuleUit_RoutesZijnWeg()
    {
        _h.Schakelaars.Zet("subtitles", false);
        Assert.Equal(404, (await _h.Roep("subtitles.coverage")).Status);
        Assert.Equal(404, (await Item(Guid.NewGuid())).Status);
    }

    [Fact]
    public async Task Negatief_VolledigeInventaris_SchrijftNietsBuitenDataMap()
    {
        var srt = Path.Combine(_media, "Sintel.nl.srt");
        await File.WriteAllTextAsync(srt, "1\n00:00:01,000 --> 00:00:02,000\nHallo\n", TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_media, "Sintel.mkv"), [1, 2, 3], TestContext.Current.CancellationToken);
        var sintel = Film("Sintel", [Extern(0, srt, "nld"), Ingebed(3, "eng")]);
        var zonder = Film("Zonder", [Ingebed(2, "eng")]);
        _h.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([sintel, zonder]);
        var dataMap = Path.Combine(_h.Map, "data", "jelly-leon", "subtitles");
        // Eerst één aanroep zodat de kern van de plugin (audit, outbox) zijn eigen opslag al heeft; daarna telt elke wijziging.
        Assert.Equal(404, (await Item(Guid.NewGuid())).Status);
        var voor = Bestanden(dataMap);
        Assert.NotEmpty(voor);

        var antwoord = await _h.Roep("subtitles.coverage", query: "limit=10");

        Assert.Equal(200, antwoord.Status);
        Assert.Equal(voor, Bestanden(dataMap));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleCoverage", antwoord.Json!));
        var rij = antwoord.Json!["items"]![0]!;
        Assert.Equal(2, rij["items_total"]!.GetValue<int>());
        Assert.Equal(1, rij["nl_menselijk"]!.GetValue<int>());
        Assert.Null(antwoord.Json["next_cursor"]);
        Assert.Equal(2, _h.Dienst<SubtitlesModule>().TrackKeys(sintel.Id).Count);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    [InlineData("cursor=-1")]
    [InlineData("library_id=geen")]
    public async Task Dekking_OngeldigeParameters_Zijn422(string query) =>
        Assert.Equal(422, (await _h.Roep("subtitles.coverage", query: query)).Status);

    [Fact]
    public void Analyzer_KentAlleenDeRefreshUitzonderingVoorSubtitles()
    {
        var map = AppContext.BaseDirectory;
        while (map is not null && !File.Exists(Path.Combine(map, "JellyLeon.AnalyzerUitzonderingen.txt")))
        {
            map = Path.GetDirectoryName(map);
        }

        Assert.NotNull(map);
        // Sinds B03-047 (S-G3-08) precies één: de refresh in ValidationOnly van de publicatie; verder niets.
        var regels = File.ReadAllLines(Path.Combine(map, "JellyLeon.AnalyzerUitzonderingen.txt")).Where(r => !r.StartsWith('#') && r.Contains("Subtitles", StringComparison.Ordinal));
        Assert.Equal(["JL0001 MediaBrowser.Controller.Providers.IProviderManager.QueueRefresh Jellyfin.Plugin.JellyLeon.Modules.Subtitles.JellyfinPublicatieServer"], regels);
    }

    // Alles onder de tijdelijke root (media, data, cache) met grootte en mtime, behalve de eigen datamap van de module.
    private SortedDictionary<string, (long, DateTime)> Bestanden(string dataMap) => new(
        Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories)
            .Where(p => !p.StartsWith(dataMap + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToDictionary(p => p, p => (new FileInfo(p).Length, File.GetLastWriteTimeUtc(p))),
        StringComparer.Ordinal);
}
