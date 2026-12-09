using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>
/// Beslisregels "wanneer vertalen" en MediaGuard-leesroutes (B03-043, S-G3-07) tegen een nagebootste MediaGuard achter een
/// nagebootste weg via de Hub. Geen echte MediaGuard en geen echte Hub: Sim-getest.
/// </summary>
public sealed class BeslisregelsTests : IDisposable
{
    private const string Geheim = "mgk_Uniek-operatorsleutel-7731";
    private const string Titel = "Geheime-Titel-4410";
    private static readonly Guid _bib = Guid.Parse("5a5a5a5a-1111-4222-8333-444444444444");
    private readonly NepMg _mg = new();
    private readonly LogVanger _log = new();
    private readonly Harnas _h;
    private readonly User _kijker = new("kijker", "lokaal", "lokaal") { Id = Guid.Parse("11111111-2222-4333-8444-555555555555") };
    private readonly string _media;

    public BeslisregelsTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IMediaGuardVervoer>(_mg);
            d.AddLogging(b => b.AddProvider(_log).SetMinimumLevel(LogLevel.Trace));
        });
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
        _h.Gebruikers.Setup(g => g.GetUserById(_kijker.Id)).Returns(_kijker);
        _h.Bibliotheek.Setup(b => b.GetVirtualFolders()).Returns([new() { ItemId = _bib.ToString(), Name = "Films", Locations = [_media] }]);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private MediaGuardClient Client => _h.Dienst<MediaGuardClient>();

    public void Dispose() => _h.Dispose();

    private static Spoor Eng(string codec = "subrip") => new("k1", 2, codec is "PGSSUB" ? "image" : "text", "eng", [], "ingebed");

    private static Spoor Nl(string herkomst = "ingebed") => new("k2", 3, "text", "nld", [], herkomst);

    private static MgOndertitels Meting(DateTimeOffset nu, string? bron = "bazarr", bool? gewenst = true, params (string Id, DateTimeOffset Op)[] zocht) =>
        new(MgStatus.Ok, "gemeten", nu, gewenst, bron, zocht.ToDictionary(z => z.Id.ToUpperInvariant(), z => z.Op));

    private static Beslissing Beslis(DateTimeOffset nu, IReadOnlyList<Spoor> sporen, MgOndertitels mg, string[]? ids = null, DateTimeOffset? sinds = null, bool kijkt = false, bool vraagt = false) =>
        Beslisregels.Beslis(new BeslisInvoer(sporen, mg, ids ?? ["tt0001"], sinds ?? nu.AddDays(-30), kijkt, vraagt), nu);

    private Movie Film(string naam, IReadOnlyList<MediaStream> stromen, string? provider = "tt0001", DateTime? geplaatst = null)
    {
        var film = new Movie { Id = Guid.NewGuid(), Name = naam, Path = Path.Combine(_media, naam + ".mkv"), DateCreated = geplaatst ?? _h.Klok.Nu.AddDays(-30).UtcDateTime };
        if (provider is not null)
        {
            film.ProviderIds["Imdb"] = provider;
        }

        _h.Bronnen.Setup(b => b.GetMediaStreams(It.Is<MediaBrowser.Controller.Persistence.MediaStreamQuery>(q => q.ItemId == film.Id))).Returns(stromen);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(film.Id, _kijker)).Returns(film);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(film)).Returns([new Folder { Id = _bib }]);
        return film;
    }

    private static MediaStream Ingebed(int index, string taal, string codec = "subrip") =>
        new() { Type = MediaStreamType.Subtitle, Index = index, Codec = codec, Language = taal };

    private async Task<JsonObject> ItemAsync(Guid id)
    {
        var antwoord = await _h.Roep("subtitles.item", pad: new() { ["itemId"] = id.ToString() });
        Assert.True(antwoord.Status == 200, antwoord.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleItemStatus", antwoord.Json!));
        return antwoord.Json!.AsObject();
    }

    [Fact]
    public void Wachttijd_71_uur_is_niet_aan_de_beurt_en_72_uur_wel()
    {
        var nu = _h.Klok.Nu;
        var sporen = new[] { Eng() };

        var net_niet = Beslis(nu, sporen, Meting(nu, zocht: ("tt0001", nu.AddHours(-71))));
        Assert.Equal(("wacht_op_mediaguard", false), (net_niet.Status, net_niet.AanDeBeurt));
        Assert.Equal(nu.AddHours(1), net_niet.WachtTot);
        Assert.Equal(nu.AddHours(-71), net_niet.ZochtOp);

        var precies = Beslis(nu, sporen, Meting(nu, zocht: ("tt0001", nu.AddHours(-72))));
        Assert.Equal(("in_wachtrij", true, null), (precies.Status, precies.AanDeBeurt, precies.WachtTot));

        // De wachttijd is een instelling van 0 tot 720 uur; de standaard is 72 (F5.7).
        Assert.Equal(72, Beslisregels.HumanSearchGraceHours);
    }

    [Fact]
    public void Menselijke_NL_is_nooit_aan_de_beurt_ook_niet_na_de_wachttijd_of_op_verzoek()
    {
        var nu = _h.Klok.Nu;
        var oud = Meting(nu, zocht: ("tt0001", nu.AddDays(-30)));
        foreach (var herkomst in new[] { "ingebed", "extern_media" })
        {
            foreach (var vraagt in new[] { false, true })
            {
                var b = Beslis(nu, [Eng(), Nl(herkomst)], oud, vraagt: vraagt);
                Assert.Equal(("menselijk_aanwezig", false), (b.Status, b.AanDeBeurt));
                Assert.False(b.StartVertaling);
            }
        }

        // Een beeldondertitel in het Nederlands is geen tekst en telt niet als menselijk NL.
        Assert.NotEqual("menselijk_aanwezig", Beslis(nu, [Eng(), Nl() with { Soort = "image" }], oud).Status);
        Assert.Equal("machine_gepubliceerd", Beslis(nu, [Eng(), Nl("jelly_leon_machine")], oud).Status);
    }

    [Fact]
    public void Nederlands_niet_gewenst_volgens_MediaGuard_geeft_niet_mogelijk()
    {
        var nu = _h.Klok.Nu;

        var nee = Beslis(nu, [Eng()], Meting(nu, gewenst: false, zocht: ("tt0001", nu.AddDays(-30))));
        Assert.Equal(("niet_mogelijk", false), (nee.Status, nee.AanDeBeurt));
        Assert.Contains("MediaGuard", nee.Reden, StringComparison.Ordinal);

        // Een ontbrekend veld is niet "nee": alleen een uitdrukkelijk false telt (F3.3.7 regel 3: "niet false").
        Assert.Equal("in_wachtrij", Beslis(nu, [Eng()], Meting(nu, gewenst: null, zocht: ("tt0001", nu.AddDays(-30)))).Status);
    }

    [Fact]
    public void Zonder_ondertitelbron_bij_MediaGuard_heeft_de_menselijke_route_haar_kans_gehad()
    {
        var nu = _h.Klok.Nu;

        var geen_bron = Beslis(nu, [Eng()], Meting(nu, bron: null), sinds: nu.AddHours(-1));
        Assert.Equal(("in_wachtrij", true), (geen_bron.Status, geen_bron.AanDeBeurt));
        Assert.Contains("geen ondertitelbron", geen_bron.Reden, StringComparison.Ordinal);

        // Met een bron, zonder zoekmoment voor dit item: de bibliotheektijd telt.
        var wacht = Beslis(nu, [Eng()], Meting(nu), sinds: nu.AddHours(-10));
        Assert.Equal(("wacht_op_mediaguard", nu.AddHours(62)), (wacht.Status, wacht.WachtTot));
    }

    [Fact]
    public void Zonder_MediaGuard_geldt_72_uur_in_de_bibliotheek_met_MediaGuard_onbekend_in_de_reden()
    {
        var nu = _h.Klok.Nu;
        var onbekend = MgOndertitels.Zonder(MgStatus.Onbereikbaar, "ondertitels_mislukt", nu);

        var wacht = Beslis(nu, [Eng()], onbekend, sinds: nu.AddHours(-71));
        Assert.Equal(("wacht_op_mediaguard", false), (wacht.Status, wacht.AanDeBeurt));
        Assert.StartsWith("MediaGuard: onbekend.", wacht.Reden, StringComparison.Ordinal);

        var klaar = Beslis(nu, [Eng()], onbekend, sinds: nu.AddHours(-72));
        Assert.Equal(("in_wachtrij", true), (klaar.Status, klaar.AanDeBeurt));
        Assert.StartsWith("MediaGuard: onbekend.", klaar.Reden, StringComparison.Ordinal);

        // Onbekend is nooit "NL niet gewenst" en een geweigerde sleutel geeft evenmin een uitspraak.
        Assert.Equal("in_wachtrij", Beslis(nu, [Eng()], MgOndertitels.Zonder(MgStatus.Geweigerd, "rol_niet_viewer", nu), sinds: nu.AddDays(-9)).Status);
    }

    [Fact]
    public void Gebruikersverzoek_slaat_de_wachttijd_over_maar_een_actieve_sessie_en_een_beeldbron_houden_het_tegen()
    {
        var nu = _h.Klok.Nu;
        var vers = Meting(nu, zocht: ("tt0001", nu.AddHours(-1)));

        var verzoek = Beslis(nu, [Eng()], vers, vraagt: true);
        Assert.Equal(("in_wachtrij", true), (verzoek.Status, verzoek.AanDeBeurt));

        var kijkt = Beslis(nu, [Eng()], vers, vraagt: true, kijkt: true);
        Assert.Equal(("in_wachtrij", false), (kijkt.Status, kijkt.AanDeBeurt));
        Assert.Contains("kijken", kijkt.Reden, StringComparison.Ordinal);

        var beeld = Beslis(nu, [Eng("PGSSUB")], vers, vraagt: true);
        Assert.Equal(("niet_mogelijk", false), (beeld.Status, beeld.AanDeBeurt));
    }

    [Fact]
    public void In_P4_start_geen_enkele_uitkomst_een_vertaling()
    {
        var nu = _h.Klok.Nu;
        Assert.False(Beslisregels.TranslationEnabled);
        var aan_de_beurt = Beslis(nu, [Eng()], Meting(nu, bron: null));
        Assert.True(aan_de_beurt.AanDeBeurt);
        Assert.False(aan_de_beurt.StartVertaling);
        // Alleen de taaldetectie uit tekst (S-G3-05) en de sync (S-G3-06); geen vertaaltaak, ook niet na de inventaris.
        Assert.Equal([SubtitlesModule.InventarisJob, SubtitlesModule.SyncJob, SubtitlesModule.VertaalJob], _h.Dienst<SubtitlesModule>().JobTypes);
    }

    [Fact]
    public async Task Het_item_toont_wachttijd_en_bron_uit_MediaGuard_en_dekking_volgt_dezelfde_regel()
    {
        var nu = _h.Klok.Nu;
        var wacht = Film("Wacht", [Ingebed(2, "eng")], geplaatst: nu.AddHours(-71).UtcDateTime);
        var klaar = Film("Klaar", [Ingebed(2, "eng")], "tt0002", nu.AddHours(-80).UtcDateTime);
        var menselijk = Film("Mens", [Ingebed(2, "eng"), Ingebed(3, "nld")], "tt0003");
        await Client.VerversAsync(Ct, ondertitels: true);
        Assert.Equal(MgStatus.Ok, Client.Ondertitels.Status);

        var a = await ItemAsync(wacht.Id);
        Assert.Equal("wacht_op_mediaguard", a["nl_status"]!.GetValue<string>());
        Assert.Equal(nu.AddHours(1).ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), a["wait_until"]!.GetValue<string>()[..19]);
        Assert.Equal("bazarr", a["mediaguard"]!["subtitle_source"]!.GetValue<string>());
        Assert.Equal("gekoppeld", a["mediaguard"]!["state"]!.GetValue<string>());
        Assert.Null(a["mediaguard"]!["searched_at"]); // v1: de wachttijd loopt vanaf DateCreated (provider_id is een intern arr-ID)

        var b = await ItemAsync(klaar.Id);
        Assert.Equal("in_wachtrij", b["nl_status"]!.GetValue<string>());
        Assert.Null(b["wait_until"]);
        Assert.Equal("menselijk_aanwezig", (await ItemAsync(menselijk.Id))["nl_status"]!.GetValue<string>());

        _h.Bibliotheek.Setup(x => x.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([wacht, klaar, menselijk]);
        var dekking = await _h.Roep("subtitles.coverage", query: "limit=10");
        Assert.Equal(200, dekking.Status);
        var rij = dekking.Json!["items"]![0]!;
        Assert.Equal((1, 1, 1), (rij["wacht_op_mg"]!.GetValue<int>(), rij["in_wachtrij"]!.GetValue<int>(), rij["nl_menselijk"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Een_lopende_sessie_op_het_item_houdt_het_in_de_wachtrij_zonder_beurt()
    {
        var nu = _h.Klok.Nu;
        _mg.Missing = [("tt0001", nu.AddDays(-9))];
        var film = Film("Speelt", [Ingebed(2, "eng")]);
        var sessies = Mock.Get(_h.Dienst<ISessionManager>());
        await using var sessie = new SessionInfo(sessies.Object, NullLogger.Instance) { NowPlayingItem = new BaseItemDto { Id = film.Id } };
        sessies.SetupGet(s => s.Sessions).Returns([sessie]);
        await Client.VerversAsync(Ct, ondertitels: true);

        var antwoord = await ItemAsync(film.Id);

        Assert.Equal("in_wachtrij", antwoord["nl_status"]!.GetValue<string>());
        Assert.Contains("kijken", antwoord["reason_nl"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("admin")]
    public async Task Negatief_een_operator_of_adminsleutel_wordt_geweigerd_en_nergens_bewaard(string rol)
    {
        _mg.Rol = rol;
        _mg.Missing = [("tt0001", _h.Klok.Nu.AddDays(-9))];
        var film = Film("Weigert", [Ingebed(2, "eng")]);

        await Client.VerversAsync(Ct, ondertitels: true);
        var antwoord = await ItemAsync(film.Id);
        var health = await _h.RoepHub("connector.health", _h.Hub.Token(_h.Klok.Nu));

        // Alleen de rolcontrole gaat de deur uit; geen enkele ondertitelroute en niets met de operatorgegevens.
        Assert.Equal(["GET /api/v1/auth/me"], _mg.Verzoeken);
        Assert.Equal(MgStatus.Geweigerd, Client.Ondertitels.Status);
        Assert.Equal("sleutel_geweigerd", antwoord["mediaguard"]!["state"]!.GetValue<string>());
        Assert.Equal("onbekend", antwoord["mediaguard"]!["subtitle_source"]!.GetValue<string>());
        Assert.StartsWith("MediaGuard: onbekend.", antwoord["reason_nl"]!.GetValue<string>(), StringComparison.Ordinal);
        var check = Assert.Single(health.Json!["checks"]!.AsArray(), c => c!["name"]!.GetValue<string>() == "subtitles.mediaguard")!;
        Assert.Equal("unknown", check["status"]!.GetValue<string>());
        Assert.Equal("rol_niet_viewer", check["detail"]!["reden"]!.GetValue<string>());

        // De waarde uit het ruwe antwoord staat nergens: niet in de uitkomst, de log of een bestand (database).
        Assert.Contains(Geheim, _mg.AuthMeAntwoord(rol), StringComparison.Ordinal);
        await GeenSpaarWaardeAsync(Geheim, antwoord.ToJsonString() + health.Json!.ToJsonString());
    }

    [Fact]
    public async Task Negatief_401_429_en_tijdslimiet_geven_onbekend_en_een_incident_en_volgen_Retry_After()
    {
        var film = Film("Storing", [Ingebed(2, "eng")], "tt0001");
        _mg.Missing = [("tt0001", _h.Klok.Nu.AddDays(-9))];
        await Client.VerversAsync(Ct, ondertitels: true);
        Assert.Equal(MgStatus.Ok, Client.Ondertitels.Status);
        _mg.Verzoeken.Clear();

        foreach (var (storing, wacht) in new[] { ("401", TimeSpan.FromSeconds(MediaGuardClient.StandaardWachtSeconden)), ("429", TimeSpan.FromSeconds(120)), ("tijdslimiet", TimeSpan.FromSeconds(MediaGuardClient.StandaardWachtSeconden)) })
        {
            // Een nieuwe meting na het uur; de eerste aanroep faalt en zet de client stil.
            _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes + 1);
            _mg.Storing = storing;
            _mg.RetryAfter = storing == "429" ? wacht : null;
            _mg.Verzoeken.Clear();
            await Client.VerversAsync(Ct, ondertitels: true);

            Assert.Equal(MgStatus.Onbereikbaar, Client.Beeld.Status);
            Assert.Equal(MgStatus.Onbereikbaar, Client.Ondertitels.Status);
            Assert.Single(_mg.Verzoeken);

            // Het item blijft gewoon werken (afspelen en de rest van de module): MediaGuard: onbekend, een vaste reden, geen fout.
            var item = await ItemAsync(film.Id);
            Assert.Equal("onbekend", item["mediaguard"]!["subtitle_source"]!.GetValue<string>());
            Assert.Equal("onbekend", item["mediaguard"]!["state"]!.GetValue<string>());

            // Het incident: de check van het contract (§6) is unknown; de Hub maakt er het incident van.
            var health = await _h.RoepHub("connector.health", _h.Hub.Token(_h.Klok.Nu));
            var check = Assert.Single(health.Json!["checks"]!.AsArray(), c => c!["name"]!.GetValue<string>() == "subtitles.mediaguard")!;
            Assert.Equal("unknown", check["status"]!.GetValue<string>());

            // Geen nieuwe poging voordat de wachttijd voorbij is, ook niet op de pollronde.
            _mg.Storing = null;
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(wacht.TotalSeconds - 1);
            await Client.VerversAsync(Ct, ondertitels: true);
            Assert.Single(_mg.Verzoeken);
            Assert.Equal(MgStatus.Onbereikbaar, Client.Beeld.Status);

            // Na de wachttijd probeert hij opnieuw en herstelt zich.
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(1);
            await Client.VerversAsync(Ct, ondertitels: true);
            Assert.Equal(MgStatus.Ok, Client.Beeld.Status);
            Assert.Equal(MgStatus.Ok, Client.Ondertitels.Status);
        }
    }

    [Fact]
    public async Task Retry_After_wordt_volledig_gevolgd_ook_boven_een_uur_en_een_zeer_korte_waarde_telt_als_een_seconde()
    {
        await Client.VerversAsync(Ct, ondertitels: true);
        _mg.Storing = "429";
        _mg.RetryAfter = TimeSpan.FromSeconds(7200);
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes + 1);
        await Client.VerversAsync(Ct, ondertitels: true);
        _mg.Storing = null;
        _mg.Verzoeken.Clear();

        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(7199);
        await Client.VerversAsync(Ct, ondertitels: true);
        Assert.Empty(_mg.Verzoeken);
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(1);
        await Client.VerversAsync(Ct, ondertitels: true);
        Assert.NotEmpty(_mg.Verzoeken);
        Assert.Equal(MgStatus.Ok, Client.Beeld.Status);

        _mg.Storing = "429";
        _mg.RetryAfter = TimeSpan.Zero;
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes + 1);
        await Client.VerversAsync(Ct, ondertitels: true);
        _mg.Storing = null;
        _mg.Verzoeken.Clear();
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(1);
        await Client.VerversAsync(Ct, ondertitels: true);
        Assert.NotEmpty(_mg.Verzoeken);
    }

    [Fact]
    public async Task R1_echte_MediaGuard_vorm_beleid_NL_niet_gewenst_geeft_niet_mogelijk()
    {
        _mg.NlGewenst = false;
        var film = Film("Beleid", [Ingebed(2, "eng")]);
        await Client.VerversAsync(Ct, ondertitels: true);

        Assert.Equal(false, Client.Ondertitels.NlGewenst);
        Assert.Equal("niet_mogelijk", (await ItemAsync(film.Id))["nl_status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Een_geheel_getal_als_provider_id_maakt_geen_koppeling_en_de_werklijst_wordt_niet_gelezen()
    {
        _mg.Missing = [("550", _h.Klok.Nu.AddHours(-1))];
        var film = Film("Arr", [Ingebed(2, "eng")], "550", _h.Klok.Nu.AddHours(-10).UtcDateTime);
        film.ProviderIds["Tmdb"] = "550";
        await Client.VerversAsync(Ct, ondertitels: true);

        var antwoord = await ItemAsync(film.Id);

        Assert.Empty(Client.Ondertitels.ZochtOp);
        Assert.Null(antwoord["mediaguard"]!["searched_at"]);
        Assert.Equal(_h.Klok.Nu.AddHours(62).ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), antwoord["wait_until"]!.GetValue<string>()[..19]);
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("subtitles/missing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Het_verzoeklog_bevat_alleen_GET_routes_van_de_witte_lijst_en_geen_operatorroute()
    {
        _mg.Missing = [("tt0001", _h.Klok.Nu.AddDays(-9))];
        Film("Log", [Ingebed(2, "eng")]);

        await Client.VerversAsync(Ct, ondertitels: true);
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes + 1);
        await Client.VerversAsync(Ct, ondertitels: true);

        var toegestaan = MediaGuardWitteLijst.Alle.Where(r => r.Bruikbaar).Select(r => r.Methode + " " + r.Pad).ToHashSet();
        Assert.Contains("GET /api/v1/policy/effective", _mg.Verzoeken);
        Assert.DoesNotContain("GET /api/v1/mediaserver/subtitles/missing?limit=1000", _mg.Verzoeken); // VERSIE 2
        Assert.All(_mg.Verzoeken, v => Assert.True(
            toegestaan.Contains(v) || v.StartsWith("GET /api/v1/recovery/transactions/", StringComparison.Ordinal), v));
        Assert.All(_mg.Verzoeken, v => Assert.StartsWith("GET /api/v1/", v, StringComparison.Ordinal));
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("subtitles/run", StringComparison.Ordinal) || v.Contains("control", StringComparison.Ordinal)
            || v.Contains("bazarr", StringComparison.OrdinalIgnoreCase) || v.Contains("opensubtitles", StringComparison.OrdinalIgnoreCase));

        // Elke route van de module is een route van de witte lijst; de zoekroute van MediaGuard (operator) staat er niet op.
        Assert.DoesNotContain(MediaGuardWitteLijst.Alle, r => r.Pad.Contains("subtitles/run", StringComparison.Ordinal));
        Assert.True(MediaGuardWitteLijst.Bevat(MediaGuardWitteLijst.PolicyEffective));
        Assert.True(MediaGuardWitteLijst.Bevat(MediaGuardWitteLijst.SubtitlesMissing));
        Assert.False(MediaGuardWitteLijst.Bevat(MediaGuardWitteLijst.SubtitlesMissing with { Pad = "/api/v1/mediaserver/subtitles/run", Methode = "POST" }));
    }

    [Fact]
    public async Task Velden_buiten_de_witte_lijst_staan_nergens_in_de_uitkomst_de_log_of_op_schijf()
    {
        _mg.Missing = [("tt0001", _h.Klok.Nu.AddDays(-9))];
        var film = Film("Velden", [Ingebed(2, "eng")]);
        await Client.VerversAsync(Ct, ondertitels: true);

        var antwoord = await ItemAsync(film.Id);
        _h.Bibliotheek.Setup(x => x.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([film]);
        var dekking = await _h.Roep("subtitles.coverage", query: "limit=10");
        var health = await _h.RoepHub("connector.health", _h.Hub.Token(_h.Klok.Nu));

        Assert.Contains(Titel, _mg.MissingAntwoord(), StringComparison.Ordinal);
        foreach (var waarde in new[] { Titel, "/mnt/geheim/pad", "Uniek-sessions-9981", "Uniek-reason-9982", "mediaserver.invalid" })
        {
            await GeenSpaarWaardeAsync(waarde, antwoord.ToJsonString() + dekking.Json!.ToJsonString() + health.Json!.ToJsonString());
        }
    }

    [Fact]
    public void Het_veldenfilter_van_de_nieuwe_routes_neemt_alleen_de_genoemde_bladeren_over()
    {
        _mg.Missing.Add(("tt1", DateTimeOffset.UnixEpoch));
        var gefilterd = MediaGuardWitteLijst.Filter(JsonNode.Parse(_mg.MissingAntwoord()), MediaGuardWitteLijst.SubtitlesMissing.Velden);
        var rij = gefilterd["items"]![0]!.AsObject();
        Assert.Equal(["instance_id", "key", "media_kind", "provider_id", "searched_at", "source"], rij.Select(p => p.Key).Order(StringComparer.Ordinal).ToList());
        Assert.DoesNotContain("title", rij.Select(p => p.Key));
        Assert.DoesNotContain("path", rij.Select(p => p.Key));
        Assert.Single(MediaGuardWitteLijst.Filter(JsonNode.Parse("""{"config":{"audio":{"nl_subtitles_wanted":false,"andere":"x"}},"geheim":"y"}"""), MediaGuardWitteLijst.PolicyEffective.Velden));
    }

    private async Task GeenSpaarWaardeAsync(string waarde, string uitkomst)
    {
        Assert.DoesNotContain(waarde, uitkomst, StringComparison.Ordinal);
        Assert.DoesNotContain(waarde, string.Join("\n", _log.Regels), StringComparison.Ordinal);
        var bestanden = Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(bestanden);
        foreach (var bestand in bestanden)
        {
            var inhoud = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(bestand, Ct));
            Assert.False(inhoud.Contains(waarde, StringComparison.Ordinal), waarde + " staat in " + bestand);
        }
    }

    /// <summary>Een nagebootste MediaGuard met antwoorden die méér bevatten dan Jelly Leon mag overnemen, plus storingen.</summary>
    private sealed class NepMg : IMediaGuardVervoer
    {
        public string Rol { get; set; } = "viewer";

        public string? Storing { get; set; }

        public bool NlGewenst { get; set; } = true;

        public TimeSpan? RetryAfter { get; set; }

        public List<(string Id, DateTimeOffset Op)> Missing { get; set; } = [];

        public List<string> Verzoeken { get; } = [];

        public bool Beschikbaar => true;

        public string AuthMeAntwoord(string rol) => $$"""{"role":"{{rol}}","name":"{{Geheim}}","key":"{{Geheim}}"}""";

        public string MissingAntwoord() => "{\"items\":[" + string.Join(",", Missing.Select(m =>
            $$"""{"key":"k-{{m.Id}}","instance_id":1,"media_kind":"movie","provider_id":550,"source":"radarr","searched_at":"{{m.Op:O}}","title":"{{Titel}}","path":"/mnt/geheim/pad"}""")) + "]}";

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            Verzoeken.Add(route.Methode + " " + route.Pad);
            switch (Storing)
            {
                case "401":
                    return Task.FromResult(new MgAntwoord(401, Encoding.UTF8.GetBytes("""{"detail":"invalid key"}""")));
                case "429":
                    return Task.FromResult(new MgAntwoord(429, Encoding.UTF8.GetBytes("""{"detail":"slow down"}"""), RetryAfter));
                case "tijdslimiet":
                    return Task.FromException<MgAntwoord>(new TimeoutException("tijdslimiet"));
            }

            var body = route.Id switch
            {
                "auth.me" => AuthMeAntwoord(Rol),
                "app.status" => """{"encoder":{"reachable":true,"lanes":[]}}""",
                "mediaserver.status" => $$"""{"kind":"jellyfin","url":"http://mediaserver.invalid:8096","connected":true,"hold":{"active":false,"reason":"Uniek-reason-9982"},"sessions":[{"user":"Uniek-sessions-9981"}],"subtitles":{"source":"bazarr","nl_wanted":3,"nl_auto":false,"missing":""" + Missing.Count + "}}",
                "policy.effective" => """{"profile_id":"p1","config":{"audio":{"nl_subtitles_wanted":NLG,"andere":"Uniek-reason-9982"}},"trace":[],"chain":["x"],"geheim":"Uniek-sessions-9981"}""".Replace("NLG", NlGewenst ? "true" : "false", StringComparison.Ordinal),
                "mediaserver.subtitles.missing" => MissingAntwoord(),
                _ => MgF6Antwoorden.Standaard(route) ?? throw new InvalidOperationException("Onverwachte route: " + route.Id),
            };
            return Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body)));
        }
    }

    private sealed class LogVanger : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Regels { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Regels.Enqueue(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));
    }
}
