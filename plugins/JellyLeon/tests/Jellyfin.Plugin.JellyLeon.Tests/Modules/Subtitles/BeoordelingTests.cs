using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>
/// Beoordeling, correctie, woordenlijst, instellingen, events en connector-items van de machinevertaling (S-P5-105, S-P5-106, S-P5-107),
/// tegen de nagebootste motor (<see cref="NepMt"/>). Niets wordt vanzelf gepubliceerd (BG-20); geen schrijfactie op de mediamap.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class BeoordelingTests : IDisposable
{
    private const string Srt = "1\n00:00:01,000 --> 00:00:02,000\nHello world.\n\n2\n00:00:03,000 --> 00:00:04,000\n<i>I am going home.</i>\n\n"
        + "3\n00:00:05,000 --> 00:00:06,000\n- Yes.\n- No.\n";

    private readonly NepMt _mt = new();
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly Harnas _h;
    private readonly string _media;
    private readonly string _ondertitel;
    private readonly Guid _item = Guid.Parse("7a7a7a7a-1111-4222-8333-444444444447");
    private readonly Guid _beheerder = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private readonly Movie _film;
    private bool _depubliceerFaalt;

    public BeoordelingTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IModelAppVervoer>(_mt);
            d.AddSingleton<IKwaliteitBron>(_bron);
            // BL3: een depublicatie die (op verzoek van de test) mislukt; anders de echte publicatiedienst.
            d.AddSingleton<IVertaalDepublicatie>(sp => new SchakelDepublicatie(sp.GetRequiredService<PublicatieDienst>(), () => _depubliceerFaalt));
        });
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _ondertitel = Path.Combine(_media, "Film.en.srt");
        File.WriteAllText(_ondertitel, Srt);
        _bron.Items.Add(new KwaliteitItem(_item, Guid.NewGuid(), Path.Combine(_media, "Film.mkv"), [],
            [new KwaliteitOndertitel("ext:engels", "eng", false, true, "text", _ondertitel)]));
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
        _h.Schakelaars.Vertaling = new TranslationOptions { TranslationEnabled = true, AttributionAccepted = true, Engine = "mt_app", EngineUrl = "http://10.0.0.5:8080/", EngineModelSha256 = NepMt.ArtefactSha };
        _h.Dienst<MtVertaalClient>().ZetGeheim(NepMt.Geheim);
        _film = new Movie { Id = _item, Name = "Film", Path = Path.Combine(_media, "Film.mkv") };
        _h.Bronnen.Setup(b => b.GetMediaStreams(It.IsAny<MediaBrowser.Controller.Persistence.MediaStreamQuery>())).Returns([]);
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(It.IsAny<BaseItem>())).Returns([]);
    }

    public void Dispose() => _h.Dispose();

    private SubtitlesModule Module => _h.Dienst<SubtitlesModule>();

    private static string[] Kop(string? etag) => etag is null ? ["Idempotency-Key: " + Guid.NewGuid()] : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag];

    private async Task<Vertaling> Vertaal()
    {
        var aanvraag = await _h.Roep("subtitles.jobs", """{"mode":"translate"}""", Kop(null), new() { ["itemId"] = _item.ToString("N") });
        Assert.Equal(202, aanvraag.Status);
        await Module.VoerZelfUitAsync(new BatchTaak(1, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, _ondertitel, "F3"), TestContext.Current.CancellationToken)!;
        return Assert.Single(Module.Vertalingen(_item));
    }

    private Task<Antwoord> Detail(Vertaling v) => _h.Roep("subtitles.translation", pad: new() { ["translationId"] = v.Id });

    private Task<Antwoord> Beoordeel(Vertaling v, string besluit, string? etag = null, int? revisie = null) =>
        _h.Roep("subtitles.translation.review", new JsonObject { ["decision"] = besluit, ["revision"] = revisie }.ToJsonString(), Kop(etag ?? v.Etag), new() { ["translationId"] = v.Id });

    private Task<Antwoord> Corrigeer(Vertaling v, string body, string? etag = null) =>
        _h.Roep("subtitles.translation.cues.patch", body, Kop(etag ?? v.Etag), new() { ["translationId"] = v.Id });

    private List<JsonNode> Events(string type) => [.. _h.Dienst<Outbox>().Lees(0, 500).Events.Where(e => (string?)e["event_type"] == type)];

    private List<string> MediaInhoud() => [.. Directory.EnumerateFileSystemEntries(_media, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    /// <summary>Een account dat het item wel of niet mag zien (bibliotheekrecht van de server, nagebootst).</summary>
    private User Account(string naam, bool zietItem = true, Guid? id = null)
    {
        var account = new User(naam, "lokaal", "lokaal") { Id = id ?? Guid.NewGuid() };
        _h.Gebruikers.Setup(g => g.GetUserById(account.Id)).Returns(account);
        _h.Bibliotheek.Setup(b => b.GetItemById<Video>(_item, account)).Returns(zietItem ? _film : null);
        return account;
    }

    private void Als(User account, bool ondertitelbeheer = false, bool kind = false) =>
        _h.Sessies.Wie = new SessieIdentiteit(account.Id, false, kind, IsOndertitelBeheerder: ondertitelbeheer);

    private void AlsBeheerder() => _h.Sessies.Wie = new SessieIdentiteit(_beheerder, true, false);

    private Task<Antwoord> Feedback(Vertaling v, string body, string? sleutel = null) =>
        _h.Roep("subtitles.translation.feedback", body, ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid().ToString())], new() { ["translationId"] = v.Id });

    private Task<JsonObject> Draai(int nummer) =>
        Module.VoerZelfUitAsync(new BatchTaak(nummer, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, _ondertitel, "F3"), TestContext.Current.CancellationToken)!;

    [Fact]
    public async Task NaVertaling_TeBeoordelen_NietsGepubliceerd_PubliceerAlleenNaGoedkeuring()
    {
        var media = MediaInhoud();
        var v = await Vertaal();
        Assert.Equal(("te_beoordelen", "kalibratie_niet_toegestaan", 1), (v.Status, v.Beslis, v.Revisie));
        Assert.Null(Module.KopieVan(v.Id)); // BG-20: zonder beoordeling geen publicatie
        Assert.Single(Events("media.subtitle.translated"));
        Assert.Single(Events("media.subtitle.review_requested"));

        var detail = await Detail(v);
        Assert.Equal(200, detail.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertaling", detail.Json!));
        Assert.Equal(v.Etag, detail.Kop["ETag"]);
        Assert.Equal("AutoPublish mag aan: nee, kalibratie geen", detail.Json!["qc"]!["calibration"]!["text"]!.GetValue<string>());

        // BK3: de vervallen tussenstap publish bestaat niet meer; approve keurt goed én publiceert in één stap (B03 F3.5.2 route 8).
        Assert.Equal(422, (await Beoordeel(v, "publish")).Status);
        Assert.Null(Module.KopieVan(v.Id));

        var gepubliceerd = await Beoordeel(v, "approve");
        Assert.Equal(200, gepubliceerd.Status);
        Assert.Equal("gepubliceerd", gepubliceerd.Json!["status"]!.GetValue<string>());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertaling", gepubliceerd.Json!));
        Assert.Equal("gepubliceerd", Module.VertalingVan(v.Id)!.Status);
        Assert.Equal("te_publiceren", Module.KopieVan(v.Id)!.Status);
        Assert.Equal(media, MediaInhoud()); // de publicatie loopt via de metadatamap, nooit de mediamap

        var lijst = await _h.Roep("subtitles.translations", query: "status=gepubliceerd");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertalingen", lijst.Json!));
        Assert.Single(lijst.Json!["items"]!.AsArray());
        Assert.Equal(422, (await _h.Roep("subtitles.translations", query: "status=klaar")).Status);
        Assert.Equal(422, (await _h.Roep("subtitles.translations", query: "status=goedgekeurd")).Status);

        // BK2: filter op item.
        Assert.Single((await _h.Roep("subtitles.translations", query: "item_id=" + _item.ToString("D"))).Json!["items"]!.AsArray());
        Assert.Empty((await _h.Roep("subtitles.translations", query: "item_id=" + Guid.NewGuid().ToString("D"))).Json!["items"]!.AsArray());
        Assert.Equal(422, (await _h.Roep("subtitles.translations", query: "item_id=geen")).Status);
    }

    [Fact]
    public async Task Goedkeuren_VultHetVertaalgeheugen_DeVolgendeVertalingGebruiktHet()
    {
        var v = await Vertaal();
        Assert.Equal(200, (await Beoordeel(v, "approve")).Status);
        var batches = _mt.Batches;

        // Een tweede item met dezelfde zinnen: wat goedgekeurd is komt uit het geheugen, niet opnieuw uit de motor.
        var ander = Path.Combine(_media, "Ander.en.srt");
        await File.WriteAllTextAsync(ander, "1\n00:00:01,000 --> 00:00:02,000\nHello world.\n", TestContext.Current.CancellationToken);
        var item = Guid.NewGuid();
        _bron.Items.Add(new KwaliteitItem(item, Guid.NewGuid(), Path.Combine(_media, "Ander.mkv"), [], [new KwaliteitOndertitel("ext:ander", "eng", false, true, "text", ander)]));
        Module.PlanVertaling(item, ander, "nl", Path.Combine(_media, "Ander.mkv"));
        await Module.VoerZelfUitAsync(new BatchTaak(2, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, ander, "F3"), TestContext.Current.CancellationToken)!;
        Assert.Equal(batches, _mt.Batches);
        var tweede = Assert.Single(Module.Vertalingen(item));
        Assert.Contains("Hallo wereld.", Encoding.UTF8.GetString(Module.VertaalInhoud(tweede)!), StringComparison.Ordinal);

        // BK4 route 6: de cue komt uit het geheugen (from_memory); in de eerste vertaling niet.
        var cues = await _h.Roep("subtitles.translation.cues", pad: new() { ["translationId"] = tweede.Id });
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleCues", cues.Json!));
        Assert.True(cues.Json!["items"]![0]!["from_memory"]!.GetValue<bool>());
        var eerste = await _h.Roep("subtitles.translation.cues", pad: new() { ["translationId"] = v.Id });
        Assert.All(eerste.Json!["items"]!.AsArray(), c => Assert.False(c!["from_memory"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Correctie_NieuweRevisie_IfMatchEnRevisieNooitStilVerlies()
    {
        var v = await Vertaal();
        var cues = await _h.Roep("subtitles.translation.cues", pad: new() { ["translationId"] = v.Id });
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleCues", cues.Json!));
        Assert.Equal("Hello world.", cues.Json!["items"]![0]!["source_text"]!.GetValue<string>());

        const string Body = """{"revision":1,"changes":[{"cue_id":"c0001","text":"Hallo <script>x</script> wereld."}]}""";
        var oud = await Corrigeer(v, Body, "\"r0\"");
        Assert.Equal(412, oud.Status);
        Assert.Equal(1, Module.VertalingVan(v.Id)!.Revisie);
        var botsing = await Corrigeer(v, Body.Replace("\"revision\":1", "\"revision\":7", StringComparison.Ordinal));
        Assert.Equal((409, "revision_conflict"), (botsing.Status, botsing.Reden));
        Assert.Equal(1, botsing.Json!["details"]!["current_revision"]!.GetValue<int>());
        Assert.Equal(428, (await _h.Roep("subtitles.translation.cues.patch", Body, Kop(null), new() { ["translationId"] = v.Id })).Status);

        var goed = await Corrigeer(v, Body);
        Assert.Equal(200, goed.Status);
        var na = Module.VertalingVan(v.Id)!;
        Assert.Equal(na.Etag, goed.Kop["ETag"]);
        Assert.StartsWith("\"r2-v", na.Etag, StringComparison.Ordinal);
        Assert.Equal(2, na.Revisie);
        var tekst = Encoding.UTF8.GetString(Module.VertaalInhoud(na)!);
        Assert.Contains("Hallo ‹script›x‹/script› wereld.", tekst, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", tekst, StringComparison.Ordinal);
        Assert.True(File.Exists(Module.VertalingPad(v.Id, 1))); // de oude revisie blijft
        var revisies = goed.Json!["revisions"]!.AsArray();
        Assert.Equal(("correctie", "user:" + _beheerder.ToString("N")), (revisies[0]!["kind"]!.GetValue<string>(), revisies[0]!["author"]!.GetValue<string>()));
        Assert.Single(Events("media.subtitle.corrected"));

        // Ongeldige tijden: 422 en geen revisie erbij.
        var tijden = await Corrigeer(na, """{"revision":2,"changes":[{"cue_id":"c0001","start_ms":5000,"end_ms":4000}]}""");
        Assert.Equal(422, tijden.Status);
        Assert.Equal(2, Module.VertalingVan(v.Id)!.Revisie);
        Assert.Equal(422, (await Corrigeer(na, """{"revision":2,"changes":[{"cue_id":"c0099","text":"x"}]}""")).Status);

        // Een menselijke revisie wordt niet door een nieuwe machinevertaling vervangen, ook niet bij een gewijzigde bron.
        await File.WriteAllTextAsync(_ondertitel, Srt.Replace("Hello world.", "Hello.", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        await Module.VoerZelfUitAsync(new BatchTaak(3, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, _ondertitel, "F3"), TestContext.Current.CancellationToken)!;
        Assert.Equal(2, Module.VertalingVan(v.Id)!.Revisie);

        // Herstel van revisie 1 = een nieuwe revisie 3 met de inhoud van 1.
        na = Module.VertalingVan(v.Id)!;
        var herstel = await Beoordeel(na, "restore", revisie: 1);
        Assert.Equal(200, herstel.Status);
        var drie = Module.VertalingVan(v.Id)!;
        Assert.Equal(3, drie.Revisie);
        Assert.Equal(Module.RevisieInhoud(v.Id, 1), Module.VertaalInhoud(drie));
        Assert.Equal("herstel", herstel.Json!["revisions"]![0]!["kind"]!.GetValue<string>());
        Assert.Equal(404, (await Beoordeel(drie, "restore", revisie: 3)).Status);
        Assert.Equal(404, (await Beoordeel(drie, "restore", revisie: 9)).Status);
    }

    [Fact]
    public async Task Afkeuren_EnVerbergen_EnGoedkeurenMetBlokkade()
    {
        var v = await Vertaal();
        // Een correctie die een cue leegmaakt: blokkade lege_cues, afgekeurd; goedkeuren kan dan niet.
        var leeg = await Corrigeer(v, """{"revision":1,"changes":[{"cue_id":"c0001","text":""}]}""");
        Assert.Equal(200, leeg.Status);
        var na = Module.VertalingVan(v.Id)!;
        Assert.Equal(("afgekeurd", "lege_cues"), (na.Status, na.Beslis));
        var blok = await Beoordeel(na, "approve");
        Assert.Equal(422, blok.Status);
        var fouten = blok.Json!["details"]!["fouten"]!.AsArray();
        Assert.Equal("quality_blocked", fouten[0]!["code"]!.GetValue<string>());
        Assert.Contains(fouten, f => (string?)f!["veld"] == "blockers" && (string?)f["code"] == "lege_cues");
        Assert.Contains(Events("media.subtitle.rejected"), e => e["payload"]!["blockers"]!.AsArray().Any(b => (string?)b == "lege_cues"));

        var verborgen = await Beoordeel(na, "hide");
        Assert.Equal("verborgen", verborgen.Json!["status"]!.GetValue<string>());
        var afgekeurd = await Beoordeel(Module.VertalingVan(v.Id)!, "reject");
        Assert.Equal("afgekeurd", afgekeurd.Json!["status"]!.GetValue<string>());
        Assert.Equal(422, (await Beoordeel(na, "verwijder")).Status);
    }

    [Fact]
    public async Task Rollen_GebruikerOndertitelbeheerderEnKind()
    {
        // BK4, BL7, BL8 (S-P5-107 (e)): een gebruiker ziet alleen gepubliceerd en de motorstand; een ondertitelbeheerder beoordeelt en
        // corrigeert (alleen items die hij mag zien); een kind krijgt overal 404.
        var v = await Vertaal();
        var pad = new Dictionary<string, string> { ["translationId"] = v.Id };
        var glossary = new Dictionary<string, string> { ["scope"] = "server", ["scopeId"] = "default" };
        var item = new Dictionary<string, string> { ["itemId"] = _item.ToString("N") };

        Als(Account("gewoon"));
        foreach (var (route, body, kop) in new (string, string?, string[]?)[]
        {
            ("subtitles.translations", null, null), ("subtitles.translation.cues", null, null), ("subtitles.translation.srt", null, null),
            ("subtitles.translation.review", """{"decision":"approve"}""", Kop(v.Etag)), ("subtitles.translation.cues.patch", """{"changes":[]}""", Kop(v.Etag)),
            ("subtitles.glossary", null, null), ("subtitles.glossary.put", """{"terms":[]}""", Kop("\"g0\"")), ("subtitles.jobs", """{"mode":"translate"}""", Kop(null)),
        })
        {
            var antwoord = await _h.Roep(route, body, kop, route.StartsWith("subtitles.glossary", StringComparison.Ordinal) ? glossary : route == "subtitles.jobs" ? item : pad);
            Assert.Equal((route, 403, "subtitle_management_required"), (route, antwoord.Status, antwoord.Reden));
        }

        Assert.Equal(403, (await _h.Roep("subtitles.settings.get")).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.settings.put", "{}", Kop("\"s0\""))).Status);
        Assert.Equal(404, (await Detail(v)).Status); // te beoordelen: voor een gebruiker niet zichtbaar
        var motor = await _h.Roep("subtitles.engine");
        Assert.Equal(200, motor.Status);
        Assert.Equal(["state"], motor.Json!.AsObject().Select(p => p.Key));

        // Een ondertitelbeheerder zonder beheerrecht: lijst, cues en correctie, alleen voor zichtbare items; auteurs zichtbaar.
        Als(Account("beheer"), ondertitelbeheer: true);
        Assert.Single((await _h.Roep("subtitles.translations")).Json!["items"]!.AsArray());
        var cues = await _h.Roep("subtitles.translation.cues", pad: pad);
        Assert.Equal(200, cues.Status);
        Assert.All(cues.Json!["items"]!.AsArray(), c => Assert.NotNull(c!["flags"]));
        var correctie = await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":"Dit is een hele lange regel die echt veel te lang is voor een ondertitel."}]}""");
        Assert.Equal(200, correctie.Status);
        Assert.StartsWith("user:", correctie.Json!["revisions"]![0]!["author"]!.GetValue<string>(), StringComparison.Ordinal);
        var vlaggen = (await _h.Roep("subtitles.translation.cues", pad: pad)).Json!["items"]![0]!["flags"]!.AsArray().Select(f => f!.GetValue<string>());
        Assert.Contains("regel_te_lang", vlaggen);
        Assert.Equal(["state"], (await _h.Roep("subtitles.engine")).Json!.AsObject().Select(p => p.Key));

        Als(Account("blind", zietItem: false), ondertitelbeheer: true);
        Assert.Empty((await _h.Roep("subtitles.translations")).Json!["items"]!.AsArray());
        Assert.Equal(404, (await Detail(v)).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.translation.cues", pad: pad)).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.jobs", """{"mode":"translate"}""", Kop(null), item)).Status);

        // Gepubliceerd: de gebruiker ziet de vertaling, zonder auteurs.
        AlsBeheerder();
        Assert.Equal(200, (await Beoordeel(Module.VertalingVan(v.Id)!, "approve")).Status);
        Als(Account("gewoon2"));
        var detail = await Detail(v);
        Assert.Equal(200, detail.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertaling", detail.Json!));
        Assert.All(detail.Json!["revisions"]!.AsArray(), r => Assert.False(r!.AsObject().ContainsKey("author")));

        // BL7: een kind krijgt 404 op elke ondertitelroute, ook als het item zichtbaar is.
        Als(Account("kind"), ondertitelbeheer: true, kind: true);
        Assert.Equal(404, (await _h.Roep("subtitles.item", pad: item)).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.engine")).Status);
        Assert.Equal(404, (await Detail(v)).Status);
        Assert.Equal(404, (await Feedback(v, """{"rating":"slecht"}""")).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.translations")).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.translation.cues", pad: pad)).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.jobs", """{"mode":"translate"}""", Kop(null), item)).Status);
        Assert.Equal("gepubliceerd", Module.VertalingVan(v.Id)!.Status);
    }

    [Fact]
    public async Task Itemroute_ToontVertalingenMotorEnRechten()
    {
        // BK2: route 1 met echte translations, engine en permissions.
        Account("beheerder", id: _beheerder);
        var v = await Vertaal();
        var item = new Dictionary<string, string> { ["itemId"] = _item.ToString("N") };
        var beheer = await _h.Roep("subtitles.item", pad: item);
        Assert.Equal(200, beheer.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleItemStatus", beheer.Json!));
        var samenvatting = Assert.Single(beheer.Json!["translations"]!.AsArray())!;
        Assert.Equal((v.Id, "te_beoordelen", 1), (samenvatting["translation_id"]!.GetValue<string>(), samenvatting["status"]!.GetValue<string>(), samenvatting["revision"]!.GetValue<int>()));
        Assert.Equal("klaar", beheer.Json!["engine"]!.GetValue<string>());
        Assert.True(beheer.Json!["permissions"]!["can_request"]!.GetValue<bool>() && beheer.Json!["permissions"]!["can_edit"]!.GetValue<bool>());

        Als(Account("gewoon"));
        var gebruiker = await _h.Roep("subtitles.item", pad: item);
        Assert.Empty(gebruiker.Json!["translations"]!.AsArray());
        Assert.False(gebruiker.Json!["permissions"]!["can_request"]!.GetValue<bool>() || gebruiker.Json!["permissions"]!["can_edit"]!.GetValue<bool>());

        AlsBeheerder();
        Assert.Equal(200, (await Beoordeel(v, "approve")).Status);
        _mt.Stand = "weg";
        _h.Klok.Nu += MotorStandCache.Ttl; // N1: de stand is tot 30 s oud
        Als(Account("gewoon2"));
        var na = await _h.Roep("subtitles.item", pad: item);
        Assert.Equal("gepubliceerd", Assert.Single(na.Json!["translations"]!.AsArray())!["status"]!.GetValue<string>());
        Assert.Equal("degraded", na.Json!["engine"]!.GetValue<string>());
    }

    [Fact]
    public async Task Itemroute_HangendeMotor_AntwoordtBinnenEenSecondeEnControleertHooguitEens()
    {
        // N1: een hangende motor houdt route 1 en route 12 (gebruiker) niet op; verversen geeft geen extra verkeer naar de motor.
        var los = new TaskCompletionSource();
        _mt.VoorStatus = () => los.Task;
        Als(Account("gewoon"));
        var item = new Dictionary<string, string> { ["itemId"] = _item.ToString("N") };
        var klok = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 3; i++)
        {
            var antwoord = await _h.Roep("subtitles.item", pad: item);
            Assert.Equal((200, "onbekend"), (antwoord.Status, antwoord.Json!["engine"]!.GetValue<string>()));
        }

        Assert.Equal("degraded", (await _h.Roep("subtitles.engine")).Json!["state"]!.GetValue<string>());
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(6), "vier verzoeken mogen samen hooguit ±4 × 1 s wachten: " + klok.Elapsed);
        Assert.Single(_mt.Verzoeken, v => v.Pad == "/readyz");

        // De motor komt terug: dezelfde controle geeft de stand; pas na 30 s een nieuwe controle.
        los.SetResult();
        Assert.Equal("klaar", (await _h.Roep("subtitles.item", pad: item)).Json!["engine"]!.GetValue<string>());
        Assert.Single(_mt.Verzoeken, v => v.Pad == "/readyz");
        _h.Klok.Nu += MotorStandCache.Ttl;
        Assert.Equal("klaar", (await _h.Roep("subtitles.item", pad: item)).Json!["engine"]!.GetValue<string>());
        Assert.Equal(2, _mt.Verzoeken.Count(v => v.Pad == "/readyz"));
    }

    [Fact]
    public async Task Feedback_DrempelZetEenKeerTerugNaarTeBeoordelen()
    {
        // BK1 (S-P5-107 (g)): één stem per gebruiker; bij FeedbackReviewThreshold (2) keer slecht één keer te_beoordelen en één event.
        var v = await Vertaal();
        Assert.Equal(200, (await Beoordeel(v, "approve")).Status);
        v = Module.VertalingVan(v.Id)!;
        var (een, twee, drie) = (Account("een"), Account("twee"), Account("drie"));
        int Drempelmeldingen() => Events("media.subtitle.review_requested").Count(e => (string?)e["payload"]!["reason_code"] == "feedback_drempel");

        Als(een);
        Assert.Equal(422, (await Feedback(v, """{"rating":"matig"}""")).Status);
        Assert.Equal(422, (await Feedback(v, """{"rating":"slecht","reasons":["saai"]}""")).Status);
        var eerste = await Feedback(v, """{"rating":"slecht","reasons":["namen","te_snel"]}""");
        Assert.Equal(200, eerste.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleFeedback", eerste.Json!));
        Assert.Equal((0, 1), (eerste.Json!["votes"]!["goed"]!.GetValue<int>(), eerste.Json!["votes"]!["slecht"]!.GetValue<int>()));
        Assert.Equal(1, (await Feedback(v, """{"rating":"slecht"}""")).Json!["votes"]!["slecht"]!.GetValue<int>()); // vervangt, telt niet dubbel
        Assert.Equal("gepubliceerd", Module.VertalingVan(v.Id)!.Status);

        Als(twee);
        Assert.Equal(2, (await Feedback(v, """{"rating":"slecht","reasons":["fout_vertaald"]}""")).Json!["votes"]!["slecht"]!.GetValue<int>());
        var terug = Module.VertalingVan(v.Id)!;
        Assert.Equal(("te_beoordelen", "feedback_drempel"), (terug.Status, terug.Beslis));
        Assert.NotEqual(v.Etag, terug.Etag);
        Assert.Equal(1, Drempelmeldingen());

        Als(drie);
        Assert.Equal(200, (await Detail(v)).Status); // nog online tot de beheerder besluit: zichtbaar en te beoordelen
        Assert.Equal(3, (await Feedback(v, """{"rating":"slecht"}""")).Json!["votes"]!["slecht"]!.GetValue<int>());
        Als(een);
        var omgezet = await Feedback(v, """{"rating":"goed"}""");
        Assert.Equal((1, 2), (omgezet.Json!["votes"]!["goed"]!.GetValue<int>(), omgezet.Json!["votes"]!["slecht"]!.GetValue<int>()));
        Assert.Equal(1, Drempelmeldingen()); // één keer, niet per stem

        // Idempotentie en grootte op de nieuwe route.
        var sleutel = Guid.NewGuid().ToString();
        Assert.Equal(200, (await Feedback(v, """{"rating":"goed"}""", sleutel)).Status);
        var hergebruik = await Feedback(v, """{"rating":"slecht"}""", sleutel);
        Assert.Equal((422, "idempotency_key_reused"), (hergebruik.Status, hergebruik.Code));
        var groot = await _h.Roep("subtitles.translation.feedback", kop: ["Idempotency-Key: " + Guid.NewGuid()], pad: new() { ["translationId"] = v.Id },
            ruw: Encoding.UTF8.GetBytes("{\"rating\":\"goed\",\"x\":\"" + new string('a', Fouten.MaxBodyBytes) + "\"}"));
        Assert.Equal(413, groot.Status);

        // Bij verwijderen van het account verdwijnt de stem (privacyregister).
        Assert.True(Module.TelGebruiker(een.Id) >= 1);
        Assert.True(Module.VerwijderGebruiker(een.Id) >= 1);
        Assert.Equal(0, Module.TelGebruiker(een.Id)); // telt ook vertaling_feedback
    }

    [Fact]
    public async Task VerouderdeEtag_GeeftAltijd412_OokTussenTweeSchrijvers()
    {
        // BL1: de ETag telt ook beoordelingen; de controle zit in de schrijftransactie.
        var v = await Vertaal();
        var oud = v.Etag;
        Assert.Equal(200, (await Beoordeel(v, "reject")).Status);
        Assert.Equal(412, (await Beoordeel(v, "approve", oud)).Status);
        Assert.Equal("afgekeurd", Module.VertalingVan(v.Id)!.Status);
        Assert.Null(Module.KopieVan(v.Id));

        var nu = Module.VertalingVan(v.Id)!;
        Assert.Equal(200, (await Corrigeer(nu, """{"changes":[{"cue_id":"c0001","text":"Een."}]}""")).Status);
        Assert.Equal(412, (await Corrigeer(nu, """{"changes":[{"cue_id":"c0001","text":"Twee."}]}""")).Status);

        // Twee schrijvers die allebei de controle in de controller passeren: de tweede faalt in de transactie (412), niets verloren.
        nu = Module.VertalingVan(v.Id)!;
        var a = Module.Corrigeer(nu, [new CueWijziging(0, "Drie.", null, null)], 0);
        var b = Module.Corrigeer(nu, [new CueWijziging(0, "Vier.", null, null)], 0);
        Module.SchrijfRevisie(nu, a, _beheerder);
        Assert.Equal(412, Assert.Throws<JlException>(() => Module.SchrijfRevisie(nu, b, _beheerder)).Status);
        Assert.Equal(412, Assert.Throws<JlException>(() => Module.Beoordeel(nu, "hide", _beheerder)).Status);
        Assert.Contains("Drie.", Encoding.UTF8.GetString(Module.VertaalInhoud(Module.VertalingVan(v.Id)!)!), StringComparison.Ordinal);

        // En tegelijk via HTTP: precies één wint.
        nu = Module.VertalingVan(v.Id)!;
        var beide = await Task.WhenAll(Corrigeer(nu, """{"changes":[{"cue_id":"c0001","text":"Vijf."}]}"""), Corrigeer(nu, """{"changes":[{"cue_id":"c0001","text":"Zes."}]}"""));
        Assert.Equal([200, 412], beide.Select(x => x.Status).Order());
    }

    [Fact]
    public async Task CorrectieTijdensVertaling_MachineOverschrijftNiets()
    {
        // BL2: een menselijke correctie terwijl de machinevertaling loopt; de machine slaat niets op (unchanged).
        var v = await Vertaal();
        await File.WriteAllTextAsync(_ondertitel, Srt.Replace("Hello world.", "Hello.", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var bereikt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var poort = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _mt.VoorBatch = async () =>
        {
            bereikt.TrySetResult();
            await poort.Task;
        };
        var loopt = Draai(5);
        await bereikt.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        _mt.VoorBatch = null;
        Assert.Equal(200, (await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":"Hoi wereld."}]}""")).Status);
        poort.SetResult();
        var uitkomst = await loopt;

        Assert.True(uitkomst["klaar"]!["unchanged"]!.GetValue<bool>());
        var na = Module.VertalingVan(v.Id)!;
        Assert.Equal((2, "klaar"), (na.Revisie, na.Taak));
        Assert.Contains("Hoi wereld.", Encoding.UTF8.GetString(Module.VertaalInhoud(na)!), StringComparison.Ordinal);
        Assert.Null(Module.RevisieInhoud(v.Id, 3));
        Assert.Single(Events("media.subtitle.translated"));
    }

    [Fact]
    public async Task VijfentwintigMachinerevisies_DeMenselijkeBlijft()
    {
        // BL6: 25 machinerevisies, een correctie, dan 25 nieuwe machineruns: de menselijke revisie blijft de huidige, alle bestanden blijven.
        var v = await Vertaal();
        for (var i = 2; i <= 25; i++)
        {
            await File.WriteAllTextAsync(_ondertitel, Srt.Replace("Hello world.", "Hello world " + i + ".", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await Draai(i);
        }

        var machine = Module.VertalingVan(v.Id)!;
        Assert.Equal(25, machine.Revisie);
        Assert.Equal(200, (await Corrigeer(machine, """{"changes":[{"cue_id":"c0001","text":"Menselijk."}]}""")).Status);
        var mens = Module.VertalingVan(v.Id)!;
        for (var i = 26; i <= 50; i++)
        {
            await File.WriteAllTextAsync(_ondertitel, Srt.Replace("Hello world.", "Hello world " + i + ".", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            Assert.True((await Draai(i))["klaar"]!["unchanged"]!.GetValue<bool>());
        }

        var na = Module.VertalingVan(v.Id)!;
        Assert.Equal((26, mens.Sha256), (na.Revisie, na.Sha256));
        Assert.Contains("Menselijk.", Encoding.UTF8.GetString(Module.VertaalInhoud(na)!), StringComparison.Ordinal);
        Assert.All(Enumerable.Range(1, 26), r => Assert.NotNull(Module.RevisieInhoud(v.Id, r)));
    }

    [Fact]
    public async Task MisluktDepubliceren_SchrijftNiets_EnMisluktePublicatieLaatGeenGepubliceerdAchter()
    {
        // BL3: afkeuren, verbergen en een correctie die afgekeurd uitkomt depubliceren eerst; lukt dat niet, dan 409 en niets veranderd.
        var v = await Vertaal();
        Assert.Equal(200, (await Beoordeel(v, "approve")).Status);
        v = Module.VertalingVan(v.Id)!;
        _depubliceerFaalt = true;
        Assert.Equal((409, "depublish_failed"), Uit(await Beoordeel(v, "reject")));
        Assert.Equal((409, "depublish_failed"), Uit(await Beoordeel(v, "hide")));
        Assert.Equal((409, "depublish_failed"), Uit(await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":""}]}""")));
        var ongewijzigd = Module.VertalingVan(v.Id)!;
        Assert.Equal(("gepubliceerd", 1, v.Etag), (ongewijzigd.Status, ongewijzigd.Revisie, ongewijzigd.Etag));
        Assert.Contains(Events("media.subtitle.depublished"), e => (int?)e["payload"]!["failed"] == 1);

        _depubliceerFaalt = false;
        Assert.Equal(200, (await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":""}]}""")).Status);
        Assert.Equal("afgekeurd", Module.VertalingVan(v.Id)!.Status);

        // K4: lukt het klaarzetten van de hoofdkopie niet, dan blijft de vertaling niet als gepubliceerd achter.
        var w = await VertaalAnder();
        Directory.CreateDirectory(Module.HoofdkopiePad(w.Id, 1)); // een map op de plek van het bestand: schrijven mislukt
        Assert.NotEqual(200, (await Beoordeel(w, "approve")).Status);
        var nog = Module.VertalingVan(w.Id)!;
        Assert.Equal(("te_beoordelen", w.Etag), (nog.Status, nog.Etag));
        Assert.Null(Module.KopieVan(w.Id));

        static (int, string?) Uit(Antwoord a) => (a.Status, a.Reden);
    }

    [Fact]
    public async Task Events_HebbenEenEntiteitDieDeHubAanvaardt()
    {
        // BL4: elke uitgaande entity-ID is o_…, een UUID of een vaste dienstnaam; nooit "engine" of "item".
        var v = await Vertaal();
        Assert.Equal(200, (await Beoordeel(v, "approve")).Status);
        Assert.Equal(200, (await Beoordeel(Module.VertalingVan(v.Id)!, "reject")).Status);
        Assert.Equal(200, (await Corrigeer(Module.VertalingVan(v.Id)!, """{"changes":[{"cue_id":"c0001","text":"Hoi."}]}""")).Status);
        Module.MeldMotor("onbereikbaar", "mt_app");
        var alle = _h.Dienst<Outbox>().Lees(0, 500).Events.Where(e => ((string?)e["event_type"])!.StartsWith("media.subtitle", StringComparison.Ordinal)).ToList();
        Assert.Contains(alle, e => (string?)e["event_type"] == "media.subtitle.depublished");
        Assert.Contains(alle, e => (string?)e["event_type"] == "media.subtitle_engine.changed");
        var geldig = new Regex("^(o_[0-9a-f]{32}|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|core|worker|quality|devices|media|jelly-leon)$", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.All(alle, e => Assert.Matches(geldig, e["entity"]!["id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Woordenlijstvoorstel_UitHerhaaldeCorrectie_PasNaBevestiging()
    {
        // BL6 / S-P5-106: twee keer dezelfde naam terug naar de bron = een voorstel; de pijplijn gebruikt het pas na PUT.
        var v = await Vertaal();
        // Het bereik is het kleinste bekende: hier de bibliotheek van het item (geen serie).
        var server = new Dictionary<string, string> { ["scope"] = "library", ["scopeId"] = v.Bibliotheek!.Value.ToString("N") };
        Assert.Equal(200, (await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":"Hallo world."}]}""")).Status);
        Assert.Empty((await _h.Roep("subtitles.glossary", pad: server)).Json!["suggestions"]!.AsArray()); // één keer is geen patroon
        Assert.Equal(200, (await Beoordeel(Module.VertalingVan(v.Id)!, "restore", revisie: 1)).Status);
        Assert.Equal(200, (await Corrigeer(Module.VertalingVan(v.Id)!, """{"changes":[{"cue_id":"c0001","text":"Hallo world."}]}""")).Status);

        var lijst = await _h.Roep("subtitles.glossary", pad: server);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleWoordenlijst", lijst.Json!));
        var voorstel = Assert.Single(lijst.Json!["suggestions"]!.AsArray())!;
        Assert.Equal(("world", "niet_vertalen", 2), (voorstel["source"]!.GetValue<string>(), voorstel["mode"]!.GetValue<string>(), voorstel["count"]!.GetValue<int>()));
        Assert.Empty(lijst.Json!["terms"]!.AsArray()); // niet vanzelf toegepast
        Assert.Equal("world", SubtitlesModule.NieuwDeel("Hallo wereld.", "Hallo world."));
        Assert.Null(SubtitlesModule.NieuwDeel("Hallo wereld.", "Hallo wereld."));

        // Bevestigd via PUT: dan is het een term en geen voorstel meer.
        var gezet = await _h.Roep("subtitles.glossary.put", """{"terms":[{"source":"world","mode":"niet_vertalen"}]}""", Kop(lijst.Kop["ETag"]), server);
        Assert.Equal(200, gezet.Status);
        Assert.Empty(gezet.Json!["suggestions"]!.AsArray());
    }

    [Fact]
    public async Task VerwijderdeGebruiker_StaatNergensMeerInDeBestanden()
    {
        // BL6: na verwijderen staat het account-ID in geen enkel bestand meer (revisie, audit, feedback; ook niet in vrije pagina's of WAL).
        var (beheer, stemmer) = (Account("beheer"), Account("stemmer"));
        var v = await Vertaal();
        Als(beheer, ondertitelbeheer: true);
        Assert.Equal(200, (await Corrigeer(v, """{"changes":[{"cue_id":"c0001","text":"Hoi wereld."}]}""")).Status);
        Assert.Equal(200, (await Beoordeel(Module.VertalingVan(v.Id)!, "approve")).Status);
        Als(stemmer);
        Assert.Equal(200, (await Feedback(v, """{"rating":"slecht","reasons":["namen"]}""")).Status);
        AlsBeheerder();
        Assert.NotEmpty(RuweVindplaatsen(beheer.Id));
        Assert.NotEmpty(RuweVindplaatsen(stemmer.Id));

        var privacy = _h.Dienst<PrivacyService>();
        privacy.VerwijderGebruiker(beheer.Id);
        privacy.VerwijderGebruiker(stemmer.Id);

        Assert.Empty(RuweVindplaatsen(beheer.Id));
        Assert.Empty(RuweVindplaatsen(stemmer.Id));
        Assert.Equal("verwijderde gebruiker", (await Detail(v)).Json!["revisions"]![0]!["author"]!.GetValue<string>());
    }

    [Fact]
    public async Task NieuweRoutes_SleutelHergebruikEnTeGroteBody()
    {
        // BL6: idempotency_key_reused (422) en een body boven 1 MiB (413) op de beoordelings- en correctieroutes.
        var v = await Vertaal();
        var pad = new Dictionary<string, string> { ["translationId"] = v.Id };
        var sleutel = "Idempotency-Key: " + Guid.NewGuid();
        Assert.Equal(200, (await _h.Roep("subtitles.translation.review", """{"decision":"hide"}""", [sleutel, "If-Match: " + v.Etag], pad)).Status);
        var hergebruik = await _h.Roep("subtitles.translation.review", """{"decision":"reject"}""", [sleutel, "If-Match: " + v.Etag], pad);
        Assert.Equal((422, "idempotency_key_reused"), (hergebruik.Status, hergebruik.Code));
        var groot = Encoding.UTF8.GetBytes("{\"changes\":[],\"comment\":\"" + new string('a', Fouten.MaxBodyBytes) + "\"}");
        Assert.Equal(413, (await _h.Roep("subtitles.translation.cues.patch", kop: Kop(Module.VertalingVan(v.Id)!.Etag), pad: pad, ruw: groot)).Status);
        Assert.Equal(413, (await _h.Roep("subtitles.translation.review", kop: Kop(Module.VertalingVan(v.Id)!.Etag), pad: pad, ruw: groot)).Status);
    }

    [Fact]
    public async Task Woordenlijst_BibliotheekOfSerie_AlleenAlsHetBereikZichtbaarIs()
    {
        // N4: een ondertitelbeheerder zonder beheerrecht leest of vervangt alleen de woordenlijst van een bereik dat hij mag zien.
        var bibliotheek = Guid.NewGuid();
        var serie = Guid.NewGuid();
        var account = Account("beheer");
        _h.Bibliotheek.Setup(b => b.GetItemById<BaseItem>(bibliotheek, account)).Returns(_film);
        Als(account, ondertitelbeheer: true);
        var zichtbaar = new Dictionary<string, string> { ["scope"] = "library", ["scopeId"] = bibliotheek.ToString("N") };
        foreach (var verborgen in new[] { new Dictionary<string, string> { ["scope"] = "series", ["scopeId"] = serie.ToString("N") }, new() { ["scope"] = "library", ["scopeId"] = serie.ToString("D") } })
        {
            Assert.Equal(404, (await _h.Roep("subtitles.glossary", pad: verborgen)).Status);
            Assert.Equal(404, (await _h.Roep("subtitles.glossary.put", """{"terms":[]}""", Kop("\"g0\""), verborgen)).Status);
        }

        Assert.Equal(200, (await _h.Roep("subtitles.glossary", pad: zichtbaar)).Status);
        Assert.Equal(200, (await _h.Roep("subtitles.glossary.put", """{"terms":[{"source":"world","mode":"niet_vertalen"}]}""", Kop("\"g0\""), zichtbaar)).Status);
        Assert.Equal(0, Module.Woordenlijst("series", serie.ToString("N")).Revisie);

        // De beheerder ziet elk bereik.
        AlsBeheerder();
        Assert.Equal(200, (await _h.Roep("subtitles.glossary", pad: new() { ["scope"] = "series", ["scopeId"] = serie.ToString("N") })).Status);
    }

    [Fact]
    public async Task Woordenlijst_BeheerMetIfMatch_EnToegepastBijVertalen()
    {
        var server = new Dictionary<string, string> { ["scope"] = "server", ["scopeId"] = "default" };
        Assert.Equal(422, (await _h.Roep("subtitles.glossary", pad: new() { ["scope"] = "film", ["scopeId"] = "default" })).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.glossary", pad: new() { ["scope"] = "series", ["scopeId"] = "..%2Fetc" })).Status);
        Assert.Equal(404, (await _h.Roep("subtitles.glossary", pad: new() { ["scope"] = "server", ["scopeId"] = Guid.NewGuid().ToString("N") })).Status);

        var leeg = await _h.Roep("subtitles.glossary", pad: server);
        Assert.Equal(200, leeg.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleWoordenlijst", leeg.Json!));
        Assert.Equal("\"g0\"", leeg.Kop["ETag"]);

        const string Termen = """{"terms":[{"source":"world","target":"aarde","mode":"vaste_vertaling","case_sensitive":false}]}""";
        Assert.Equal(412, (await _h.Roep("subtitles.glossary.put", Termen, Kop("\"g5\""), server)).Status);
        Assert.Equal(422, (await _h.Roep("subtitles.glossary.put", """{"terms":[{"source":"<b>","target":"x","mode":"vaste_vertaling","case_sensitive":false}]}""", Kop("\"g0\""), server)).Status);
        Assert.Equal(422, (await _h.Roep("subtitles.glossary.put", """{"terms":[{"source":"world","target":null,"mode":"vaste_vertaling","case_sensitive":false}]}""", Kop("\"g0\""), server)).Status);
        var gezet = await _h.Roep("subtitles.glossary.put", Termen, Kop("\"g0\""), server);
        Assert.Equal(200, gezet.Status);
        Assert.Equal("\"g1\"", gezet.Kop["ETag"]);
        Assert.Equal(412, (await _h.Roep("subtitles.glossary.put", Termen, Kop("\"g0\""), server)).Status); // tweede schrijver met oude ETag
        Assert.Equal("aarde", (await _h.Roep("subtitles.glossary", pad: server)).Json!["terms"]![0]!["target"]!.GetValue<string>());

        var v = await Vertaal();
        Assert.Contains("aarde", Encoding.UTF8.GetString(Module.VertaalInhoud(v)!), StringComparison.Ordinal);
        Assert.DoesNotContain(_mt.Verzoeken.Where(r => r.Json is not null), r => Encoding.UTF8.GetString(r.Json!).Contains("world", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Instellingen_StrikteControles_EnKalibratieVoorAutoPublish()
    {
        var get = await _h.Roep("subtitles.settings.get");
        Assert.Equal(200, get.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleInstellingen", get.Json!));
        Assert.False(get.Json!["auto_publish"]!.GetValue<bool>());
        var etag = get.Kop["ETag"];

        JsonObject Body(Action<JsonObject>? pas = null)
        {
            var b = new JsonObject
            {
                ["translation_enabled"] = true, ["engine"] = "mt_app", ["engine_url"] = "http://10.0.0.5:8080/", ["engine_model_sha256"] = NepMt.ArtefactSha,
                ["attribution_accepted"] = true, ["auto_publish"] = false, ["experimental_llm_route"] = false, ["min_quality_score"] = 0.85, ["reject_below_score"] = 0.6,
            };
            pas?.Invoke(b);
            return b;
        }

        async Task<string?> Fout(JsonObject body)
        {
            var a = await _h.Roep("subtitles.settings.put", body.ToJsonString(), Kop(etag));
            Assert.Equal(422, a.Status);
            return a.Json!["details"]!["fouten"]![0]!["code"]!.GetValue<string>();
        }

        Assert.Equal("attribution_required", await Fout(Body(b => b["attribution_accepted"] = false)));
        Assert.Equal("calibration_not_passed", await Fout(Body(b => b["auto_publish"] = true)));
        Assert.NotNull(await Fout(Body(b => b["engine_url"] = "http://203.0.113.9/")));
        Assert.Equal("bereik", await Fout(Body(b => b["min_quality_score"] = 0.99)));
        Assert.Equal("bereik", await Fout(Body(b => b["reject_below_score"] = 0.9)));
        Assert.Equal(412, (await _h.Roep("subtitles.settings.put", Body().ToJsonString(), Kop("\"s0\""))).Status);

        var goed = await _h.Roep("subtitles.settings.put", Body().ToJsonString(), Kop(etag));
        Assert.Equal(200, goed.Status);
        Assert.Equal(0.85, _h.Schakelaars.Vertaling!.MinQualityScore);
        Assert.NotEqual(etag, goed.Kop["ETag"]);

        // Met een kalibratie die het toestaat mag AutoPublish aan; dan publiceert een vertaling boven de drempel zelf.
        Directory.CreateDirectory(Module.KalibratieMap);
        var json = Encoding.UTF8.GetBytes("""{"version":"kal-1","auto_publish_allowed":true}""");
        await File.WriteAllBytesAsync(Path.Combine(Module.KalibratieMap, "kalibratie.json"), json, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Module.KalibratieMap, "kalibratie.json.sha256"), Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(json)), TestContext.Current.CancellationToken);
        var aan = await _h.Roep("subtitles.settings.put", Body(b => { b["auto_publish"] = true; b["min_quality_score"] = 0.5; b["reject_below_score"] = 0.3; }).ToJsonString(), Kop(goed.Kop["ETag"]));
        Assert.Equal(200, aan.Status);
        var v = await Vertaal();
        Assert.Equal(("gepubliceerd", "auto_publish"), (v.Status, v.Beslis));
        Assert.Equal("te_publiceren", Module.KopieVan(v.Id)!.Status);
    }

    [Fact]
    public async Task ConnectorItemsEnEvents_AlleenCodesEnOndoorzichtigeIds()
    {
        var v = await Vertaal();
        Assert.Equal(["subtitle_coverage", "subtitle_translation"], Module.ItemTypes);
        var items = Module.Items("subtitle_translation", _h.Klok.Nu);
        var item = Assert.Single(items);
        Assert.Null(InhoudsBewaker.EersteOvertreding(item));
        Assert.Null(item["item_id"]);
        Assert.StartsWith("o_", item["translation_id"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain(v.Id, item.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_item.ToString("N"), item.ToJsonString(), StringComparison.Ordinal);
        Assert.All(Module.Items("subtitle_coverage", _h.Klok.Nu), c => Assert.Null(InhoudsBewaker.EersteOvertreding(c)));

        await Beoordeel(v, "approve");
        var alle = _h.Dienst<Outbox>().Lees(0, 500).Events.Where(e => ((string?)e["event_type"])!.StartsWith("media.subtitle", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(alle);
        Assert.All(alle, e =>
        {
            Assert.Contains((string?)e["event_type"], SubtitlesModule.VertaalEvents);
            Assert.Null(InhoudsBewaker.EersteOvertreding(e["payload"]));
            Assert.DoesNotContain("Hallo", e.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain(NepMt.Geheim, e.ToJsonString(), StringComparison.Ordinal);
        });

        // De motorstand wordt alleen bij een wijziging gemeld.
        Module.MeldMotor("beschikbaar", "mt_app");
        Module.MeldMotor("beschikbaar", "mt_app");
        Module.MeldMotor("onbereikbaar", "mt_app");
        Assert.Equal(2, Events("media.subtitle_engine.changed").Count(e => (string?)e["payload"]!["engine"] == "mt_app"));
    }

    [Fact]
    public async Task GebruikerVerwijderen_HaaltHetAccountUitRevisiesEnAudit()
    {
        var v = await Vertaal();
        Assert.Equal(200, (await Corrigeer(v, """{"revision":1,"changes":[{"cue_id":"c0001","text":"Hoi wereld."}]}""")).Status);
        Assert.Equal(200, (await Beoordeel(Module.VertalingVan(v.Id)!, "approve")).Status);
        Assert.True(Module.TelGebruiker(_beheerder) >= 2);
        Assert.True(Module.VerwijderGebruiker(_beheerder) >= 2);
        Assert.Equal(0, Module.TelGebruiker(_beheerder));
        var detail = await Detail(v);
        Assert.Equal("verwijderde gebruiker", detail.Json!["revisions"]![0]!["author"]!.GetValue<string>());
    }

    /// <summary>Een tweede item met een eigen bron, vertaald en te beoordelen.</summary>
    private async Task<Vertaling> VertaalAnder()
    {
        var ander = Path.Combine(_media, "Tweede.en.srt");
        await File.WriteAllTextAsync(ander, "1\n00:00:01,000 --> 00:00:02,000\nHello world.\n", TestContext.Current.CancellationToken);
        var item = Guid.NewGuid();
        Module.PlanVertaling(item, ander, "nl", Path.Combine(_media, "Tweede.mkv"));
        await Module.VoerZelfUitAsync(new BatchTaak(99, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, ander, "F3"), TestContext.Current.CancellationToken)!;
        return Assert.Single(Module.Vertalingen(item));
    }

    private List<string> RuweVindplaatsen(Guid gebruiker)
    {
        var vormen = new[] { gebruiker.ToString("N"), gebruiker.ToString("D") };
        var naalden = vormen.Concat(vormen.Select(s => s.ToUpperInvariant())).Append(_h.Dienst<PrivacyService>().Pseudoniem(gebruiker))
            .Select(Encoding.ASCII.GetBytes).Append(gebruiker.ToByteArray()).Append(gebruiker.ToByteArray(bigEndian: true)).ToList();
        var paden = _h.Dienst<JlPaths>();
        var gevonden = new List<string>();
        foreach (var bestand in new[] { paden.DataRoot, paden.CacheRoot }.Where(Directory.Exists).SelectMany(m => Directory.GetFiles(m, "*", SearchOption.AllDirectories)))
        {
            byte[] inhoud;
            using (var stroom = new FileStream(bestand, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                inhoud = new byte[stroom.Length];
                stroom.ReadExactly(inhoud);
            }

            if (naalden.Any(n => inhoud.AsSpan().IndexOf(n) >= 0))
            {
                gevonden.Add(Path.GetFileName(bestand));
            }
        }

        return gevonden;
    }

    /// <summary>De echte depublicatie, of (als de test dat vraagt) een mislukte zonder iets aan te raken.</summary>
    private sealed class SchakelDepublicatie(PublicatieDienst echt, Func<bool> faalt) : IVertaalDepublicatie
    {
        public Task<bool> DepubliceerVertaling(string id, string reden, CancellationToken stop) =>
            faalt() ? Task.FromResult(false) : echt.DepubliceerVertaling(id, reden, stop);
    }
}
