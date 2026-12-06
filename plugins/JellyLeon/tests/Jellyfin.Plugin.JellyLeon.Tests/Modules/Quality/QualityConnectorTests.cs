using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G4-14 (B03-058, QC-6): de connectorkant van Quality voor de Hub: items, bewijs, events en health-checks. De Hub alleen via de harnas
/// en met een nagebootste werker en bron; geen echte NAS, MediaGuard of Hub.
/// </summary>
public sealed class QualityConnectorTests : IDisposable
{
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h;
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly string _map;
    private readonly Guid _bib = Guid.NewGuid();

    public QualityConnectorTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IKwaliteitBron>(_bron));
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        _h.Media.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.AlleenLezen;
        _bron.Mappen.Add(_map);
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        _h.Dienst<QualityDienst>().StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        _h.Koppel();
    }

    public void Dispose() => _h.Dispose();

    private string Token => _h.Hub.Token(_h.Klok.Nu);

    private static JsonObject Fixture(string naam) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", naam + ".json")))!.AsObject();

    // Een werkeruitkomst waarin ffmpeg het pad en de titel in de foutregels noemt, zoals een echte uitkomst kan doen.
    private static JsonObject Uitkomst(BatchTaak taak)
    {
        var tekst = Fixture("beschadigd-midden").ToJsonString().Replace("error while decoding MB 0 28, bytestream 86789", "error while decoding MB 0 28 in /srv/Mijn Films/Geheime Titel (2019)/Geheime Titel (2019).mkv", StringComparison.Ordinal);
        var f = JsonNode.Parse(tekst)!.AsObject();
        f["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        return f;
    }

    private BatchTaak Neem()
    {
        Assert.True(_h.Dienst<BatchWachtrij>().ProbeerNeem(out var taak));
        return taak!;
    }

    /// <summary>Scan en verificatie van een beschadigd bestand: één geverifieerde hoge bevinding (decode_error).</summary>
    private async Task<(KwaliteitItem Item, JsonObject Vondst)> GeverifieerdeBevinding()
    {
        var pad = Path.Combine(_map, "Geheime Titel (2019).mkv");
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, [new("video", "h264", "eng"), new("audio", "ac3", "eng")], null, null);
        _bron.Items.Add(item);
        await _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });
        for (var i = 0; i < 2; i++)
        {
            var taak = Neem();
            _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, Uitkomst(taak), null);
        }

        var lokaal = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        return (item, lokaal.Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First(b => (string)b["type"]! == "decode_error"));
    }

    private async Task<JsonObject> HubItem(string type) => (await _h.RoepHub("connector.items", Token, query: "type=" + type)).Json!.AsObject();

    private static IEnumerable<string> Sleutels(JsonNode? knoop) => knoop switch
    {
        JsonObject o => o.SelectMany(p => Sleutels(p.Value).Prepend(p.Key)),
        JsonArray a => a.SelectMany(Sleutels),
        _ => [],
    };

    private void GeenLek(KwaliteitItem item, JsonObject vondst, params JsonNode?[] knopen)
    {
        string[] verbodenSleutels = ["item", "item_id", "title", "titel", "path", "pad", "file", "filename", "bestand", "log_excerpt", "line", "regels", "user", "gebruiker", "device", "apparaat", "image", "thumbnail"];
        string[] verbodenWaarden = [item.Id.ToString("N"), item.Id.ToString("D"), (string)vondst["finding_id"]!, (string)vondst["evidence_id"]!, "Geheime", "Mijn Films", "/srv", ".mkv", "error while decoding", _map, _h.Map];
        foreach (var knoop in knopen)
        {
            Assert.Empty(Sleutels(knoop).Intersect(verbodenSleutels, StringComparer.OrdinalIgnoreCase));
            var tekst = knoop!.ToJsonString();
            foreach (var verboden in verbodenWaarden)
            {
                Assert.DoesNotContain(verboden, tekst, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task Items_AlleenMetPin_DeHubZietOndoorzichtigeIdsAantallenEnCodes()
    {
        var zonderPin = new Harnas(extraDiensten: d => d.AddSingleton<IKwaliteitBron>(_bron));
        zonderPin.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        foreach (var type in new[] { "quality_summary", "quality_finding" })
        {
            var antwoord = await zonderPin.RoepHub("connector.items", zonderPin.Hub.Token(zonderPin.Klok.Nu), query: "type=" + type);
            Assert.Equal((401, "unauthorized", "not_linked"), (antwoord.Status, antwoord.Code, antwoord.Reden));
        }

        zonderPin.Dispose();

        var (item, vondst) = await GeverifieerdeBevinding();
        var bevindingen = await HubItem("quality_finding");
        var samenvatting = await HubItem("quality_summary");
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ItemsPagina", bevindingen));
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ItemsPagina", samenvatting));

        var hub = Assert.Single(bevindingen["items"]!.AsArray())!;
        Assert.Matches("^o_[0-9a-f]{32}$", (string)hub["finding_id"]!);
        Assert.Equal(("decode_error", "hoog"), ((string)hub["type"]!, (string)hub["severity"]!));
        Assert.True(hub["has_evidence"]!.GetValue<bool>());
        Assert.True(hub["verification"]!["reproduced"]!.GetValue<bool>());
        Assert.NotEmpty(hub["ranges"]!.AsArray());
        Assert.True(hub["ranges"]!.AsArray().Count <= 5);

        var totaal = Assert.Single(samenvatting["items"]!.AsArray())!;
        Assert.Equal(1, totaal["open"]!["hoog"]!.GetValue<long>());
        Assert.Equal(0, totaal["open"]!["middel"]!.GetValue<long>());
        Assert.Equal(100, totaal["coverage"]!["level1_5_pct"]!.GetValue<long>());
        Assert.Equal(0, totaal["coverage"]!["level2_pct"]!.GetValue<long>());
        Assert.Equal("niet_gevalideerd_nas", (string)totaal["validation"]!);

        GeenLek(item, vondst, bevindingen, samenvatting);
    }

    [Fact]
    public async Task Bewijs_AlleenMeetwaardenVensterEnDetector_GeenLogfragmentPadOfTitel()
    {
        var (item, vondst) = await GeverifieerdeBevinding();
        var id = (string)(await HubItem("quality_finding"))["items"]![0]!["finding_id"]!;

        var bewijs = await _h.RoepHub("connector.evidence", Token, pad: new() { ["id"] = id });

        Assert.Equal(200, bewijs.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ConnectorBewijs", bewijs.Json));
        Assert.NotEmpty(bewijs.Json!["windows"]!.AsArray());
        Assert.Equal(id, (string)bewijs.Json["id"]!);
        Assert.Equal(Detectie.Versie, (string)bewijs.Json["detector"]!["version"]!);
        Assert.True(bewijs.Json["detector"]!["thresholds"]!["staart_marge_s"]!.GetValue<double>() > 0);
        GeenLek(item, vondst, bewijs.Json);

        // Het lokale bewijs heeft het logfragment wel (alleen de beheerder), dus de grens ligt echt in de connector.
        var lokaal = await _h.Roep("quality.evidence", pad: new() { ["evidenceId"] = (string)vondst["evidence_id"]! });
        Assert.Contains("error while decoding", lokaal.Json!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bewijs_OnbekendOfOnderdrukt_Geeft404ZonderInhoud_EnDeHubZietDeBevindingNietMeer()
    {
        var (_, vondst) = await GeverifieerdeBevinding();
        var id = (string)(await HubItem("quality_finding"))["items"]![0]!["finding_id"]!;

        foreach (var onbekend in new[] { "o_" + new string('0', 32), "x", "../geheim", (string)vondst["finding_id"]!, (string)vondst["evidence_id"]! })
        {
            var antwoord = await _h.RoepHub("connector.evidence", Token, pad: new() { ["id"] = onbekend });
            Assert.Equal((404, "not_found"), (antwoord.Status, antwoord.Code));
            Assert.DoesNotContain("windows", antwoord.Json!.ToJsonString(), StringComparison.Ordinal);
        }

        var feedback = await _h.Roep("quality.feedback", "{\"verdict\":\"onterecht\",\"scope\":\"bestand\"}", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string)vondst["etag"]!], new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal(200, feedback.Status);

        var onderdrukt = await _h.RoepHub("connector.evidence", Token, pad: new() { ["id"] = id });
        Assert.Equal((404, "not_found"), (onderdrukt.Status, onderdrukt.Code));
        Assert.Empty((await HubItem("quality_finding"))["items"]!.AsArray());
        Assert.Equal(0, (await HubItem("quality_summary"))["items"]![0]!["open"]!["hoog"]!.GetValue<long>());
    }

    [Fact]
    public async Task Rol_KindKrijgt403OpItemsEnBewijs_EnProposeApplyRollbackGeven501()
    {
        var kind = _h.Hub.Token(_h.Klok.Nu, "kind");
        var items = await _h.RoepHub("connector.items", kind, query: "type=quality_finding");
        var bewijs = await _h.RoepHub("connector.evidence", kind, pad: new() { ["id"] = "o_" + new string('a', 32) });
        Assert.All(new[] { items, bewijs }, a => Assert.Equal((403, "forbidden", "role_kind"), (a.Status, a.Code, a.Reden)));

        foreach (var route in new[] { "connector.propose", "connector.apply", "connector.rollback" })
        {
            var antwoord = await _h.RoepHub(route, Token, """{"type":"quality_finding"}""", ["Idempotency-Key: " + Guid.NewGuid()]);
            Assert.Equal((501, "capability_unavailable"), (antwoord.Status, antwoord.Code));
        }

        var zonderPin = new Harnas();
        var geen = await zonderPin.RoepHub("connector.evidence", zonderPin.Hub.Token(zonderPin.Klok.Nu), pad: new() { ["id"] = "o_" + new string('a', 32) });
        Assert.Equal((401, "unauthorized", "not_linked"), (geen.Status, geen.Code, geen.Reden));
        zonderPin.Dispose();
    }

    [Fact]
    public async Task Events_DetectedNaVerificatie_DrieSegmentenOntdubbeldEnZonderPadOfItemId()
    {
        var (item, vondst) = await GeverifieerdeBevinding();
        var events = (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray();
        var detected = Assert.Single(events, e => (string)e!["event_type"]! == "media.quality_finding.detected")!;
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Event", detected));
        Assert.Equal(3, ((string)detected["event_type"]!).Split('.').Length);
        Assert.Equal("quality_finding", (string)detected["entity"]!["type"]!);
        Assert.Equal((string)detected["entity"]!["id"]!, (string)detected["payload"]!["finding_id"]!);
        Assert.Matches("^o_[0-9a-f]{32}$", (string)detected["entity"]!["id"]!);
        Assert.True(detected["payload"]!["ranges"]!.AsArray().Count <= 5);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(detected["payload"]!.ToJsonString()) <= JlOutbox.MaxPayloadBytes);
        GeenLek(item, vondst, detected);

        // Dezelfde stand nog eens melden geeft geen tweede event: het event-ID en het source_event_id zijn stabiel.
        var module = _h.Dienst<QualityModule>();
        var lading = (JsonObject)detected["payload"]!.DeepClone();
        module.MeldBevindingEvent("media.quality_finding.detected", (string)vondst["finding_id"]!, "1", lading);
        module.MeldBevindingEvent("media.quality_finding.detected", (string)vondst["finding_id"]!, "1", lading);
        var daarna = (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray();
        Assert.Single(daarna, e => (string)e!["event_type"]! == "media.quality_finding.detected");
        Assert.Equal((string)detected["source_event_id"]!, (string)daarna.First(e => (string)e!["event_type"]! == "media.quality_finding.detected")!["source_event_id"]!);

        // Een nieuwe versie van de stand is wel een nieuw event.
        module.MeldBevindingEvent("media.quality_finding.detected", (string)vondst["finding_id"]!, "2", lading);
        Assert.Equal(2, (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray().Count(e => (string)e!["event_type"]! == "media.quality_finding.detected"));
    }

    [Fact]
    public async Task Events_EenLadingBoven16KiBWordtGeweigerdEnNietIngekort()
    {
        var module = _h.Dienst<QualityModule>();
        var groot = new JsonObject { ["codes"] = new JsonArray(Enumerable.Range(0, 4000).Select(i => (JsonNode)("code_" + i)).ToArray()) };

        Assert.Throws<ArgumentException>(() => module.MeldBevindingEvent("media.quality_finding.detected", Guid.NewGuid().ToString(), "1", groot));

        Assert.Empty((await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Resolved_EenBevindingDieNaEenHerscanVerdwijntGaatMetHowRescanNaarDeHub()
    {
        var (item, _) = await GeverifieerdeBevinding();
        await _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        var schoon = Fixture("referentie");
        var taak = Neem();
        schoon["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, schoon, null);

        var events = (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray();
        var opgelost = Assert.Single(events, e => (string)e!["event_type"]! == "media.quality_finding.resolved")!;
        Assert.Equal("rescan", (string)opgelost["payload"]!["how"]!);
        Assert.Equal((string)opgelost["entity"]!["id"]!, (string)opgelost["payload"]!["finding_id"]!);
    }

    private async Task<int> Aantal(string soort) => (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray().Count(e => (string)e!["event_type"]! == soort);

    [Fact]
    public async Task Onderdrukt_VoorDeVerificatie_GeeftGeenDetected_EnDaarnaGeenResolved()
    {
        var pad = Path.Combine(_map, "Onderdrukt (2020).mkv");
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, [new("video", "h264", "eng"), new("audio", "ac3", "eng")], null, null);
        _bron.Items.Add(item);
        await _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });
        var regel = await _h.Roep("quality.suppression.create", $"{{\"scope\":{{\"kind\":\"bibliotheek\",\"id\":\"{_bib:N}\"}},\"detector\":\"decode_error\",\"params\":{{}}}}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(201, regel.Status);
        var eerste = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(eerste, Uitkomst(eerste), null);
        var tweede = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(tweede, Uitkomst(tweede), null);
        Assert.Equal(0, await Aantal("media.quality_finding.detected"));

        await _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        var schoon = Fixture("referentie");
        var taak = Neem();
        schoon["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, schoon, null);
        Assert.Equal(0, await Aantal("media.quality_finding.resolved"));
    }

    [Fact]
    public async Task Vervallen_NaEenDetected_MeldtResolved_ZonderDetectedNiet()
    {
        var (item, _) = await GeverifieerdeBevinding();
        Assert.Equal(1, await Aantal("media.quality_finding.detected"));

        _h.Dienst<QualityModule>().Vervallen(item.Id, _h.Klok.Nu);
        _h.Dienst<QualityModule>().Vervallen(item.Id, _h.Klok.Nu);

        var events = (await _h.RoepHub("connector.events", Token)).Json!["items"]!.AsArray();
        var opgelost = Assert.Single(events, e => (string)e!["event_type"]! == "media.quality_finding.resolved")!;
        Assert.Equal("file_removed", (string)opgelost["payload"]!["how"]!);
        Assert.Equal((string)opgelost["entity"]!["id"]!, (string)opgelost["payload"]!["finding_id"]!);
    }

    [Fact]
    public async Task Vervallen_ZonderDetected_MeldtGeenResolved()
    {
        var module = _h.Dienst<QualityModule>();
        var item = Guid.NewGuid();
        module.BewaarUitkomst(item, _bib, Path.Combine(_map, "x.mkv"), 4, 0, null, "1", [new Bevinding("truncated", "video", "hoog", "1", "demuxer", null, [], [])], _h.Klok.Nu);

        module.Vervallen(item, _h.Klok.Nu);

        Assert.Equal(0, await Aantal("media.quality_finding.resolved"));
    }

    [Fact]
    public async Task Heropend_NaResolved_KrijgtWeerEenDetected()
    {
        var (item, _) = await GeverifieerdeBevinding();
        _h.Dienst<QualityModule>().Vervallen(item.Id, _h.Klok.Nu);
        Assert.Equal(1, await Aantal("media.quality_finding.resolved"));
        _bron.Items.Add(item);
        await _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });
        var taak = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, Uitkomst(taak), null);

        Assert.Equal(2, await Aantal("media.quality_finding.detected"));
    }

    [Fact]
    public async Task Health_DrieChecksMetLeeftijd_NooitGezondZonderVerseMeting()
    {
        var nu = _h.Klok.Nu;
        var health = await _h.RoepHub("connector.health", Token);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Health", health.Json));
        JsonNode Check(JsonNode json, string naam) => Assert.Single(json["checks"]!.AsArray(), c => (string)c!["name"]! == naam)!;
        foreach (var naam in new[] { "quality_worker", "quality_media_mount", "quality_mediaguard" })
        {
            Assert.True(DateTimeOffset.TryParse((string)Check(health.Json!, naam)["observed_at"]!, out _), naam + " heeft een tijd van de meting");
        }

        // De werker draait in de proef niet: onbekend, nooit gezond. MediaGuard zonder route: ook onbekend.
        Assert.Equal("unknown", (string)Check(health.Json!, "quality_worker")["status"]!);
        Assert.Equal("unknown", (string)Check(health.Json!, "quality_mediaguard")["status"]!);
        Assert.Equal("healthy", (string)Check(health.Json!, "quality_media_mount")["status"]!);

        // Een schrijfbare mediamap is voor Quality "down".
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.Schrijfbaar;
        var schrijfbaar = await _h.RoepHub("connector.health", Token);
        var mount = Check(schrijfbaar.Json!, "quality_media_mount");
        Assert.Equal(("down", "media_mount_writable"), ((string)mount["status"]!, (string)mount["detail"]!["reden"]!));
        Assert.Equal("down", (string)schrijfbaar.Json!["status"]!);

        // Een meting ouder dan 15 minuten telt als onbekend (ook als ze ooit gezond was).
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.AlleenLezen;
        _h.Klok.Nu = nu.AddMinutes(20);
        var later = await _h.RoepHub("connector.health", Token);
        Assert.NotEqual("healthy", (string)Check(later.Json!, "quality_worker")["status"]!);

        // Staat de module uit, dan bestaan de checks niet.
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, false);
        var uit = await _h.RoepHub("connector.health", Token);
        Assert.DoesNotContain(uit.Json!["checks"]!.AsArray(), c => ((string)c!["name"]!).StartsWith("quality_", StringComparison.Ordinal));
    }

    [Fact]
    public void Discover_NoemtDeQualityItemtypenEnBewijsAlleenLezen()
    {
        var discover = _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Connector.ConnectorService>().Discover(_h.Klok.Nu);
        var rechten = discover["permissions"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains("items:quality_finding:read", rechten);
        Assert.Contains("items:quality_summary:read", rechten);
        Assert.Equal(["read"], discover["capabilities"]!.AsArray().Select(c => (string)c!));
    }
}
