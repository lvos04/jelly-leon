using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;
using Microsoft.Extensions.DependencyInjection;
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

    public BeoordelingTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IModelAppVervoer>(_mt);
            d.AddSingleton<IKwaliteitBron>(_bron);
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

        var teVroeg = await Beoordeel(v, "publish");
        Assert.Equal((409, "not_approved"), (teVroeg.Status, teVroeg.Reden));

        var goed = await Beoordeel(v, "approve");
        Assert.Equal(200, goed.Status);
        Assert.Equal("goedgekeurd", goed.Json!["status"]!.GetValue<string>());
        v = Module.VertalingVan(v.Id)!;
        Assert.Null(Module.KopieVan(v.Id));

        var gepubliceerd = await Beoordeel(v, "publish");
        Assert.Equal(200, gepubliceerd.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertaling", gepubliceerd.Json!));
        Assert.Equal("gepubliceerd", Module.VertalingVan(v.Id)!.Status);
        Assert.Equal("te_publiceren", Module.KopieVan(v.Id)!.Status);
        Assert.Equal(media, MediaInhoud()); // de publicatie loopt via de metadatamap, nooit de mediamap

        var lijst = await _h.Roep("subtitles.translations", query: "status=gepubliceerd");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleVertalingen", lijst.Json!));
        Assert.Single(lijst.Json!["items"]!.AsArray());
        Assert.Equal(422, (await _h.Roep("subtitles.translations", query: "status=klaar")).Status);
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
        Assert.Contains("Hallo wereld.", Encoding.UTF8.GetString(Module.VertaalInhoud(Assert.Single(Module.Vertalingen(item)))!), StringComparison.Ordinal);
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
        Assert.Equal("\"r2\"", goed.Kop["ETag"]);
        var na = Module.VertalingVan(v.Id)!;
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
    public async Task NietBeheerder_KrijgtNergensToegang()
    {
        var v = await Vertaal();
        _h.Sessies.Wie = new Jellyfin.Plugin.JellyLeon.Core.Http.SessieIdentiteit(Guid.NewGuid(), false, false, true, "gewoon");
        var pad = new Dictionary<string, string> { ["translationId"] = v.Id };
        var glossary = new Dictionary<string, string> { ["scope"] = "server", ["scopeId"] = "default" };
        Assert.Equal(403, (await _h.Roep("subtitles.translations")).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.translation", pad: pad)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.translation.cues", pad: pad)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.translation.srt", pad: pad)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.translation.review", """{"decision":"approve"}""", Kop(v.Etag), pad)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.translation.cues.patch", """{"changes":[]}""", Kop(v.Etag), pad)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.glossary", pad: glossary)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.glossary.put", """{"terms":[]}""", Kop("\"g0\""), glossary)).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.settings.get")).Status);
        Assert.Equal(403, (await _h.Roep("subtitles.settings.put", "{}", Kop("\"s0\""))).Status);
        Assert.Equal("te_beoordelen", Module.VertalingVan(v.Id)!.Status);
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
}
