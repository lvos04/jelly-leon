using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// De ene MediaGuard-viewerclient (B03-009, ADR-0034) tegen een nagebootste MediaGuard achter een nagebootste weg via
/// de Hub: alleen rol viewer, alleen routes en velden van de witte lijst, alleen lezen, niets bewaren. Geen echte
/// MediaGuard en geen echte Hub.
/// </summary>
public sealed class MediaGuardTests : IDisposable
{
    private const string Merk = "Geheime-Titel-9917";

    /// <summary>Elk verboden veld van <c>mediaserver/status</c> met een eigen, unieke waarde (ADR-0034 punt 5).</summary>
    private static readonly Dictionary<string, string> _verboden = new(StringComparer.Ordinal)
    {
        ["sessions"] = "Uniek-sessions-5101",
        ["hold.reason"] = "Uniek-hold-reason-5102",
        ["actions"] = "Uniek-actions-5103",
        ["tests"] = "Uniek-tests-5104",
        ["last"] = "Uniek-last-5105",
    };
    private readonly Harnas _h = new();

    /// <summary>De leesroutes van F6 na <c>app/status</c> in elke ronde (S-G4-17).</summary>
    private static readonly string[] F6Verzoeken =
    [
        "GET /api/v1/status", "GET /api/v1/encoding/jobs?status=running&limit=50", "GET /api/v1/encoding/jobs?status=verifying&limit=50",
        "GET /api/v1/encoding/jobs?status=handing_off&limit=50", "GET /api/v1/events/recent?limit=100",
    ];

    /// <summary>De budgetroutes van B03-064 (S-G4-04) in de eerste ronde: bronnen (elke 5 min) en mogelijkheden (bij de start).</summary>
    private static readonly string[] BudgetVerzoeken = ["GET /api/v1/encoding/resources", "GET /api/v1/encoding/capabilities"];

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Zonder_weg_naar_MediaGuard_blijft_de_status_onbekend_en_gaat_er_niets_de_deur_uit()
    {
        using var client = new MediaGuardClient(new GeenMediaGuardVervoer(), _h.Klok);
        Assert.Equal((MgStatus.Onbekend, "nog_niet_gemeten"), (client.Beeld.Status, client.Beeld.Reden));

        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Onbekend, "geen_route_via_hub"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.Empty(client.Aanroepen);
        Assert.False(client.HeeftVervoer);
    }

    [Fact]
    public async Task De_standaardregistratie_heeft_geen_weg_naar_MediaGuard()
    {
        Assert.IsType<GeenMediaGuardVervoer>(_h.Dienst<IMediaGuardVervoer>());
        var client = _h.Dienst<MediaGuardClient>();
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Onbekend, client.Beeld.Status);

        // De poller meet één keer en stopt dan: zonder weg loopt er geen timer.
        using var poller = new MediaGuardPoller(client, _h.Klok);
        await poller.StartAsync(Ct);
        await poller.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(poller.ExecuteTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Viewer_leest_alleen_de_velden_van_de_witte_lijst()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);

        var beeld = client.Beeld;
        Assert.Equal((MgStatus.Ok, "gemeten"), (beeld.Status, beeld.Reden));
        Assert.Equal(_h.Klok.Nu, beeld.GemetenOp);
        Assert.True(beeld.EncoderBereikbaar);
        Assert.Equal([new MgLane("gpu", 1, 1, false), new MgLane("cpu", 0, 2, true)], beeld.Lanes);
        Assert.True(beeld.KijkpauzeActief);
        Assert.True(beeld.ServerVerbonden);
        Assert.Equal("emby", beeld.ServerSoort);
        Assert.Equal(["GET /api/v1/auth/me", "GET /api/v1/mediaserver/status", "GET /api/v1/app/status", .. F6Verzoeken, .. BudgetVerzoeken], mg.Verzoeken);

        // Niets van wat MediaGuard over kijkers of titels zegt komt in het beeld terecht.
        var tekst = JsonSerializer.Serialize(beeld);
        Assert.DoesNotContain(Merk, tekst, StringComparison.Ordinal);
        Assert.DoesNotContain("192.0.2.", tekst, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Het_ritme_is_rol_en_koppeling_elk_uur_en_de_lanes_elke_ronde()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        for (var ronde = 0; ronde < 3; ronde++)
        {
            await client.VerversAsync(Ct);
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        }

        Assert.Equal(1, client.Aanroepen["auth.me"]);
        Assert.Equal(1, client.Aanroepen["mediaserver.status"]);
        Assert.Equal(3, client.Aanroepen["app.status"]);

        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes);
        await client.VerversAsync(Ct);

        Assert.Equal(2, client.Aanroepen["auth.me"]);
        Assert.Equal(2, client.Aanroepen["mediaserver.status"]);
        Assert.Equal(4, client.Aanroepen["app.status"]);
        Assert.All(mg.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
        Assert.Equal(2, client.Aanroepen["encoding.resources"]); // bij de start en weer na 5 min (hier na een uur), niet elke ronde
        Assert.Equal(1, client.Aanroepen["encoding.capabilities"]); // alleen bij de start
        Assert.Equal(10, client.Aanroepen.Count); // plus noodstop, drie jobstatussen en events (F6) en de twee budgetroutes (S-G4-04)
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("admin")]
    [InlineData("Viewer")]
    [InlineData("VIEWER")]
    [InlineData(" viewer")]
    [InlineData("viewer ")]
    [InlineData("viewer\\u0000")]
    [InlineData("")]
    public async Task Een_andere_rol_dan_viewer_is_fail_closed(string rol)
    {
        var mg = new NepMediaGuard { Rol = rol };
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(30);
        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Geweigerd, "rol_niet_viewer"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.Empty(client.Beeld.Lanes);
        Assert.Equal(["GET /api/v1/auth/me"], mg.Verzoeken);

        // S-G4-04 (e): een sleutel met een hogere rol dan viewer levert niets op: geen budgetroute, niets bewaard.
        Assert.Null(client.Beeld.Bronnen);
        Assert.Null(client.Beeld.Mogelijkheden);
        Assert.Null(client.Beeld.ServerSoort);

        // Na een uur wordt alleen de rol opnieuw gevraagd; is die dan viewer, dan mag de rest weer.
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(30);
        mg.Rol = "viewer";
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
    }

    [Fact]
    public async Task Een_viewer_die_later_een_andere_rol_krijgt_wordt_bij_de_uurcontrole_geweigerd()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);

        mg.Rol = "operator";
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes);
        mg.Verzoeken.Clear();
        await client.VerversAsync(Ct);

        Assert.Equal(MgStatus.Geweigerd, client.Beeld.Status);
        Assert.Equal(["GET /api/v1/auth/me"], mg.Verzoeken);
        Assert.Null(client.Beeld.KijkpauzeActief);
    }

    [Theory]
    [InlineData("fout")]
    [InlineData("500")]
    [InlineData("geen_json")]
    [InlineData("te_groot")]
    [InlineData("leeg")]
    public async Task Een_onbruikbaar_antwoord_is_onbereikbaar_en_nooit_ok(string soort)
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);

        mg.Storing = soort;
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);

        Assert.Equal(MgStatus.Onbereikbaar, client.Beeld.Status);
        Assert.Empty(client.Beeld.Lanes);
        Assert.Null(client.Beeld.EncoderBereikbaar);

        // Ook de rolcontrole zelf kan mislukken: dan is er geen uitspraak en wordt ze de volgende ronde opnieuw geprobeerd.
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes);
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Onbereikbaar, client.Beeld.Status);
        mg.Storing = null;
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
    }

    [Fact]
    public void De_routewitte_lijst_bevat_alleen_lezen()
    {
        Assert.All(MediaGuardWitteLijst.Alle, r => Assert.StartsWith("/api/v1/", r.Pad, StringComparison.Ordinal));
        Assert.DoesNotContain(MediaGuardWitteLijst.Alle, r => r.Pad.Contains("control", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["audio.inspect"], MediaGuardWitteLijst.Alle.Where(r => r.Methode != "GET").Select(r => r.Id));
        Assert.Equal("POST", MediaGuardWitteLijst.Alle.Single(r => r.Id == "audio.inspect").Methode);
        Assert.Equal(MediaGuardWitteLijst.Alle.Count, MediaGuardWitteLijst.Alle.Select(r => r.Id).Distinct().Count());
        Assert.Equal(
            ["app.status", "auth.me", "dv.playback_confirmations", "encoding.capabilities", "encoding.jobs.handing_off", "encoding.jobs.running", "encoding.jobs.verifying", "encoding.resources", "events.recent", "mediaserver.status", "mediaserver.subtitles.missing", "policy.effective", "quarantine.list", "recovery.transaction", "status"],
            MediaGuardWitteLijst.Alle.Where(r => r.Bruikbaar).Select(r => r.Id).Order(StringComparer.Ordinal));

        // Een route die er net zo uitziet maar niet het object van de lijst is, telt niet.
        Assert.False(MediaGuardWitteLijst.Bevat(new MgRoute("app.control", "POST", "/api/v1/app/control", ["x"])));
        Assert.False(MediaGuardWitteLijst.Bevat(MediaGuardWitteLijst.AppStatus with { Pad = "/api/v1/app/control" }));
        foreach (var verboden in new[] { "sessions", "reason", "actions", "tests", "last" })
        {
            Assert.DoesNotContain(MediaGuardWitteLijst.Alle.SelectMany(r => r.Velden), v => v.Split('.').Contains(verboden));
        }

        // B03-064 (V-046): precies deze velden voor het GPU-budget, niets over bestanden, titels of kijkers.
        Assert.Equal(["encoder_reachable", "cpu_percent", "desired.cpu_workers", "desired.gpu_workers", "desired.quiet_start", "desired.quiet_end"], MediaGuardWitteLijst.EncodingResources.Velden);
        Assert.Equal(["available", "capabilities.render_node.path", "capabilities.lanes.gpu.enabled"], MediaGuardWitteLijst.EncodingCapabilities.Velden);
        Assert.Equal(["kind", "url", "connected", "hold.active"], MediaGuardWitteLijst.KoppelVelden);
        foreach (var verboden in new[] { "naam", "devices", "reason", "effective", "source_nl", "sync_nl" })
        {
            Assert.DoesNotContain(MediaGuardWitteLijst.EncodingResources.Velden.Concat(MediaGuardWitteLijst.EncodingCapabilities.Velden), v => v.Split('.').Contains(verboden));
        }
    }

    [Fact]
    public async Task F6_leest_noodstop_en_bestanden_in_encode_alleen_als_sleutel()
    {
        var mg = new NepMediaGuard();
        mg.StatusJson = """{"emergency_stop":{"active":true,"reason":"Geheime-Titel-9917"}}""";
        mg.Jobs["running"] = """[{"id":7,"source_path":"/media/series/Geheime-Titel-9917/a.mkv","status":"running","title":"Geheime-Titel-9917"}]""";
        mg.Jobs["handing_off"] = """[{"id":8,"source_path":"/media/b.mkv","status":"handing_off"}]""";
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);

        var beeld = client.Beeld;
        Assert.Equal((MgStatus.Ok, true), (beeld.Status, beeld.Noodstop));
        Assert.True(beeld.Encodeert("/media/series/Geheime-Titel-9917/a.mkv"));
        Assert.True(beeld.Encodeert("/data/media/b.mkv")); // ander koppelpunt, zelfde map en naam: zelfde bestand
        Assert.False(beeld.Encodeert("/media/c.mkv"));
        Assert.All(mg.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
        var tekst = JsonSerializer.Serialize(beeld);
        Assert.DoesNotContain(Merk, tekst, StringComparison.Ordinal);
        Assert.DoesNotContain("/media/", tekst, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"emergency_stop":{}}""")]
    [InlineData("""{"emergency_stop":{"active":"nee"}}""")]
    [InlineData("""{"noodstop":false}""")]
    public async Task Zonder_bruikbare_noodstop_is_MediaGuard_onbereikbaar_dus_geen_batch(string status)
    {
        var mg = new NepMediaGuard { StatusJson = status };
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Onbereikbaar, "status_mislukt"), (client.Beeld.Status, client.Beeld.Reden));
    }

    [Fact]
    public async Task Vrijgave_geeft_checked_at_alleen_bij_doorstane_decode_en_ongewijzigd_voor_een_bekende_sleutel()
    {
        var mg = new NepMediaGuard { Events = """[{"id":3,"topic":"encoding.done","payload":{"transaction_id":2}}]""" };
        using var client = new MediaGuardClient(mg, _h.Klok);
        await client.VerversAsync(Ct); // de eerste ronde legt alleen het beginpunt vast
        mg.Events = """[{"id":3,"topic":"encoding.done","payload":{"transaction_id":2}},{"id":5,"topic":"recovery.committed","payload":{"transaction_id":5}}]""";
        mg.Transacties[5] = """{"final_path":"/media/s/a.mkv"}""";
        await client.VerversAsync(Ct);
        var sleutel = MediaGuardClient.BestandSleutel("/media/s/a.mkv");

        static string Lijst(string status, bool decode, string tweede = "ongewijzigd-sinds-activatie") =>
            "[{\"transaction_id\":5,\"release_check\":{\"status\":\"" + status + "\",\"checked_at\":\"2026-11-11T09:00:00Z\",\"checks\":[{\"name\":\"volledige-decode\",\"passed\":"
            + (decode ? "true" : "false") + "},{\"name\":\"" + tweede + "\",\"passed\":true}]}}]";

        mg.Quarantaine = Lijst("passed", true);
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero), await client.VrijgaveAsync(sleutel, Ct));
        Assert.Contains("GET /api/v1/quarantine?limit=200", mg.Verzoeken);
        Assert.Null(await client.VrijgaveAsync(MediaGuardClient.BestandSleutel("/media/s/onbekend.mkv"), Ct));

        mg.Quarantaine = Lijst("failed", true);
        Assert.Null(await client.VrijgaveAsync(sleutel, Ct));
        mg.Quarantaine = Lijst("passed", false);
        Assert.Null(await client.VrijgaveAsync(sleutel, Ct));
        mg.Quarantaine = Lijst("passed", true, "iets-anders");
        Assert.Null(await client.VrijgaveAsync(sleutel, Ct));
        mg.Quarantaine = "niet-json";
        Assert.Null(await client.VrijgaveAsync(sleutel, Ct));
    }

    [Fact]
    public async Task Recovery_committed_meldt_alleen_nieuwe_vervangingen_als_sleutel_en_herprobeert_een_mislukte()
    {
        var mg = new NepMediaGuard { Events = """[{"id":3,"topic":"recovery.committed","payload":{"transaction_id":1}}]""" };
        mg.Transacties[1] = """{"final_path":"/media/oud.mkv","library_path":"/x"}""";
        using var client = new MediaGuardClient(mg, _h.Klok);
        var gemeld = new List<string>();
        client.Vervangen += gemeld.Add;

        // De eerste ronde legt alleen het beginpunt vast.
        await client.VerversAsync(Ct);
        Assert.Empty(gemeld);

        mg.Events = """
            [{"id":3,"topic":"recovery.committed","payload":{"transaction_id":1}},
             {"id":4,"topic":"encoding.done","payload":{"transaction_id":2,"title":"Geheime-Titel-9917"}},
             {"id":5,"topic":"recovery.committed","payload":{"transaction_id":5}},
             {"id":6,"topic":"recovery.committed","payload":{"transaction_id":6}}]
            """;
        mg.Transacties[5] = """{"final_path":"/media/s/a.mkv"}""";
        await client.VerversAsync(Ct); // transactie 6 bestaat (nog) niet: volgende ronde opnieuw

        Assert.Equal([MediaGuardClient.BestandSleutel("/media/s/a.mkv")], gemeld);
        Assert.Contains("GET /api/v1/recovery/transactions/5", mg.Verzoeken);
        Assert.DoesNotContain("GET /api/v1/recovery/transactions/1", mg.Verzoeken);
        Assert.DoesNotContain("GET /api/v1/recovery/transactions/2", mg.Verzoeken);

        mg.Transacties[6] = """{"final_path":"/media/s/b.mkv"}""";
        await client.VerversAsync(Ct);
        await client.VerversAsync(Ct);
        Assert.Equal([MediaGuardClient.BestandSleutel("/media/s/a.mkv"), MediaGuardClient.BestandSleutel("/media/s/b.mkv")], gemeld);
        Assert.Equal(64, gemeld[0].Length);
    }

    [Fact]
    public async Task Een_transactieroute_bestaat_alleen_met_een_positief_getal_uit_het_sjabloon()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        var sjabloon = MediaGuardWitteLijst.RecoveryTransaction;

        Assert.True(MediaGuardWitteLijst.Bevat(sjabloon.MetId(42)));
        Assert.Equal("/api/v1/recovery/transactions/42", sjabloon.MetId(42).Pad);
        Assert.Throws<ArgumentOutOfRangeException>(() => sjabloon.MetId(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => sjabloon.MetId(42).MetId(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MediaGuardWitteLijst.AppStatus.MetId(1));
        foreach (var pad in new[] { "/api/v1/recovery/transactions/", "/api/v1/recovery/transactions/042", "/api/v1/recovery/transactions/4/../x",
            "/api/v1/recovery/transactions/4?x=1", "/api/v1/recovery/transactions/-4", "/api/v1/recovery/transactions/12345678901234567890" })
        {
            Assert.False(MediaGuardWitteLijst.Bevat(sjabloon.MetId(4) with { Pad = pad }), pad);
        }

        Assert.False(MediaGuardWitteLijst.Bevat(sjabloon.MetId(4) with { Methode = "POST" }));
        Assert.False(MediaGuardWitteLijst.Bevat(sjabloon.MetId(4) with { Velden = ["final_path", "library_path"] }));
        Assert.False(MediaGuardWitteLijst.Bevat(sjabloon.MetId(4) with { Sjabloon = sjabloon with { } }));

        // Het sjabloon zelf (met {id}) wordt nooit aangeroepen.
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(sjabloon, Ct));
        Assert.Empty(mg.Verzoeken);
    }

    [Fact]
    public void Het_veldenfilter_neemt_alleen_bladeren_van_de_witte_lijst_over()
    {
        var ruw = JsonNode.Parse(NepMediaGuard.Mediaserver)!;
        var uit = MediaGuardWitteLijst.Filter(ruw, MediaGuardWitteLijst.MediaserverStatus.Velden);

        Assert.Equal(
            """{"kind":"emby","url":"http://192.0.2.10:8096","connected":true,"hold":{"active":true},"subtitles":{"source":"bazarr","nl_wanted":3,"nl_auto":false,"missing":7}}""",
            uit.ToJsonString());

        // Een object of lijst op de plek van een blad vervalt; een verkeerde vorm geeft een leeg resultaat, geen fout.
        var raar = JsonNode.Parse("""{"kind":{"naam":"x"},"connected":[true],"hold":"nee","subtitles":{"missing":null}}""");
        Assert.Equal("""{"subtitles":{}}""", MediaGuardWitteLijst.Filter(raar, MediaGuardWitteLijst.MediaserverStatus.Velden).ToJsonString());
        Assert.Equal("{}", MediaGuardWitteLijst.Filter(JsonNode.Parse("[1,2]"), MediaGuardWitteLijst.AppStatus.Velden).ToJsonString());
        Assert.Equal("{}", MediaGuardWitteLijst.Filter(null, MediaGuardWitteLijst.AppStatus.Velden).ToJsonString());

        var lanes = MediaGuardWitteLijst.Filter(JsonNode.Parse(NepMediaGuard.App), MediaGuardWitteLijst.AppStatus.Velden);
        Assert.Equal(
            """{"encoder":{"reachable":true,"lanes":[{"lane":"gpu","running":1,"slots":1,"paused":false},{"lane":"cpu","running":0,"slots":2,"paused":true}]}}""",
            lanes.ToJsonString());
    }

    [Fact]
    public async Task Elk_verboden_veld_staat_nergens_niet_in_de_uitkomst_de_log_of_op_schijf()
    {
        var mg = new NepMediaGuard();
        var log = new LogVanger();
        using var h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IMediaGuardVervoer>(mg);
            d.AddLogging(b => b.AddProvider(log).SetMinimumLevel(LogLevel.Trace));
        });
        h.Schakelaars.Zet("devices", true);
        h.Schakelaars.Zet("quality", true);
        h.Koppel();

        // De client uit de registratie van de plugin, met de nagebootste weg: een echte meting, geen gezet beeld.
        var client = h.Dienst<MediaGuardClient>();
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
        Assert.Contains("GET /api/v1/mediaserver/status", mg.Verzoeken);
        var gefilterd = await client.LeesAsync(MediaGuardWitteLijst.MediaserverStatus, Ct);
        var health = await h.RoepHub("connector.health", h.Hub.Token(h.Klok.Nu));
        Assert.Equal(200, health.Status);

        // Het ruwe antwoord bevat elke waarde echt (anders bewijst de zoektocht niets).
        Assert.All(_verboden.Values, w => Assert.Contains(w, NepMediaGuard.Mediaserver, StringComparison.Ordinal));
        var uitkomst = JsonSerializer.Serialize(client.Beeld) + gefilterd!.ToJsonString() + health.Json!.ToJsonString();
        var logtekst = string.Join("\n", log.Regels);
        var bestanden = Directory.EnumerateFiles(h.Map, "*", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(bestanden);
        foreach (var (veld, waarde) in _verboden)
        {
            Assert.False(uitkomst.Contains(waarde, StringComparison.Ordinal), veld + " staat in de uitkomst");
            Assert.False(logtekst.Contains(waarde, StringComparison.Ordinal), veld + " staat in de log");
            foreach (var bestand in bestanden)
            {
                var inhoud = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(bestand, Ct));
                Assert.False(inhoud.Contains(waarde, StringComparison.Ordinal), veld + " staat in " + bestand);
                Assert.DoesNotContain(Merk, inhoud, StringComparison.Ordinal);
                Assert.DoesNotContain("192.0.2.10", inhoud, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain(Merk, uitkomst + logtekst, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Het_tijdschema_is_20_seconden_en_60_minuten_op_een_gestuurde_klok()
    {
        // De vaste waarden van plan §10.5, en de standaard van de instelling gelijk aan de client.
        Assert.Equal((20, 60), (MediaGuardClient.PollSeconds, MediaGuardClient.LinkCheckMinutes));
        Assert.Equal((20, 60), (new MediaGuardOptions().PollSeconds, new MediaGuardOptions().LinkCheckMinutes));

        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        var start = _h.Klok.Nu;
        await client.VerversAsync(Ct);

        // Eén seconde vóór het uur: geen nieuwe rolcontrole.
        _h.Klok.Nu = start.AddMinutes(60).AddSeconds(-1);
        await client.VerversAsync(Ct);
        Assert.Equal((1, 1, 2), (client.Aanroepen["auth.me"], client.Aanroepen["mediaserver.status"], client.Aanroepen["app.status"]));

        // Precies op het uur: rol en koppeling opnieuw.
        _h.Klok.Nu = start.AddMinutes(60);
        await client.VerversAsync(Ct);
        Assert.Equal((2, 2, 3), (client.Aanroepen["auth.me"], client.Aanroepen["mediaserver.status"], client.Aanroepen["app.status"]));
        Assert.Equal(_h.Klok.Nu, client.Beeld.GemetenOp);
    }

    [Theory]
    [InlineData("{\"role\":null}")]
    [InlineData("{\"name\":\"viewer\"}")]
    [InlineData("{\"role\":[\"viewer\"]}")]
    [InlineData("{\"role\":{\"naam\":\"viewer\"}}")]
    [InlineData("{\"role\":1}")]
    [InlineData("{\"role\":true}")]
    [InlineData("{\"rol\":\"viewer\"}")]
    public async Task Een_rol_die_geen_tekst_viewer_is_is_fail_closed(string antwoord)
    {
        var mg = new NepMediaGuard { AuthMe = antwoord };
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Geweigerd, "rol_niet_viewer"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.Equal(["GET /api/v1/auth/me"], mg.Verzoeken);
    }

    public static TheoryData<string> Vreemde_routes() => new()
    {
        "/api/v1/app/status/",
        "/api/v1/app/status?x=1",
        "/API/v1/app/status",
        "/api/v1//app/status",
        "/api/v1/app/status/../control",
        "/api/v1/app/control",
        "/api/v1/app/status#x",
        "/api/v1/app/status%2F",
    };

    [Theory]
    [MemberData(nameof(Vreemde_routes))]
    public async Task Een_route_buiten_de_witte_lijst_wordt_geweigerd_zonder_het_vervoer_aan_te_roepen(string pad)
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        foreach (var route in new[]
        {
            MediaGuardWitteLijst.AppStatus with { Pad = pad },
            MediaGuardWitteLijst.AppStatus with { Pad = pad, Methode = "POST" },
            new MgRoute("app.status", "GET", pad, MediaGuardWitteLijst.AppStatus.Velden),
        })
        {
            Assert.False(MediaGuardWitteLijst.Bevat(route));
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(route, Ct));
        }

        // Ook een waardegelijke kopie van een route van de lijst telt niet: alleen het object van de lijst.
        var kopie = MediaGuardWitteLijst.AppStatus with { };
        Assert.Equal(MediaGuardWitteLijst.AppStatus, kopie);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(kopie, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(MediaGuardWitteLijst.AppStatus with { Methode = "POST" }, Ct));

        Assert.Empty(mg.Verzoeken);
        Assert.Empty(client.Aanroepen);
    }

    [Fact]
    public async Task Een_route_met_een_lege_veldenlijst_is_niet_aan_te_roepen()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        var leeg = MediaGuardWitteLijst.Alle.Where(r => !r.Bruikbaar).ToList();
        Assert.Equal(
            ["audio.inspect"],
            leeg.Select(r => r.Id).Order(StringComparer.Ordinal));
        foreach (var route in leeg)
        {
            Assert.True(MediaGuardWitteLijst.Bevat(route));
            Assert.Empty(route.Velden);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(route, Ct));
        }

        Assert.Empty(mg.Verzoeken);
        Assert.Empty(client.Aanroepen);
    }

    [Fact]
    public async Task Een_antwoord_van_precies_1_MiB_telt_nog_en_een_byte_meer_niet()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        var app = Encoding.UTF8.GetBytes(NepMediaGuard.App);

        // Geldige JSON aangevuld met spaties tot precies de grens.
        var precies = new byte[1024 * 1024];
        Array.Fill(precies, (byte)' ');
        app.CopyTo(precies, 0);
        mg.Vast = precies;
        Assert.NotNull(await client.LeesAsync(MediaGuardWitteLijst.AppStatus, Ct));

        var groter = new byte[(1024 * 1024) + 1];
        Array.Fill(groter, (byte)' ');
        app.CopyTo(groter, 0);
        mg.Vast = groter;
        Assert.Null(await client.LeesAsync(MediaGuardWitteLijst.AppStatus, Ct));
    }

    [Fact]
    public void Er_is_geen_sleutel_geen_adres_en_geen_ander_vervoer_in_Jelly_Leon()
    {
        var assembly = typeof(MediaGuardClient).Assembly;

        // Het enige vervoer in de plugin is "geen vervoer"; er is geen HTTP-vervoer en niets nagebootst.
        Assert.Equal(
            [typeof(GeenMediaGuardVervoer)],
            assembly.GetTypes().Where(t => !t.IsInterface && typeof(IMediaGuardVervoer).IsAssignableFrom(t)));

        // Core/MediaGuard kent geen enkel netwerktype: geen veld, eigenschap, parameter of terugkeertype uit System.Net.
        const BindingFlags Alles = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var typen = assembly.GetTypes().Where(t => t.Namespace == typeof(MediaGuardClient).Namespace).ToList();
        Assert.True(typen.Count >= 8, string.Join(", ", typen.Select(t => t.Name)));
        var gebruikt = typen.SelectMany(t =>
                t.GetFields(Alles).Select(f => f.FieldType)
                    .Concat(t.GetProperties(Alles).Select(p => p.PropertyType))
                    .Concat(t.GetMethods(Alles).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType)))
                    .Concat(t.GetConstructors(Alles).SelectMany(c => c.GetParameters().Select(p => p.ParameterType))))
            .SelectMany(Uitgevouwen)
            .ToList();
        Assert.Contains(typeof(TimeProvider), gebruikt);
        Assert.DoesNotContain(gebruikt, t => t.Namespace?.StartsWith("System.Net", StringComparison.Ordinal) == true);

        // De instellingen van MediaGuard: het ritme en het webadres voor een deeplink (nooit voor een aanroep, zie MediaGuardAdres); geen sleutel of token.
        Assert.Equal(
            ["DeeplinkBasis", "LinkCheckMinutes", "PollSeconds"],
            typeof(MediaGuardOptions).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
        var verdacht = new Regex("key|sleutel|secret|geheim|token|url|uri|adres|address|host|port|endpoint", RegexOptions.IgnoreCase);
        Assert.DoesNotContain(typeof(MediaGuardOptions).GetProperties(), p => verdacht.IsMatch(p.Name));
        Assert.Equal(
            ["MediaGuard"],
            typeof(PluginConfiguration).GetProperties().Where(p => p.Name.Contains("MediaGuard", StringComparison.OrdinalIgnoreCase)).Select(p => p.Name));

        // De geheimenmap weigert elke naam die met mediaguard begint, in elke schrijfwijze, zonder iets aan te maken.
        var geheimen = _h.Dienst<SecretStore>();
        foreach (var naam in new[] { "mediaguard.key", "MediaGuard-key", "MEDIAGUARD", "mediaguard_viewer.json" })
        {
            Assert.Throws<ArgumentException>(() => geheimen.Schrijf(naam, [1, 2, 3]));
            Assert.Throws<ArgumentException>(() => geheimen.Lees(naam));
            Assert.Throws<ArgumentException>(() => geheimen.LeesOfMaak(naam, 32));
        }

        Assert.DoesNotContain(
            Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories),
            b => Path.GetFileName(b).Contains("mediaguard", StringComparison.OrdinalIgnoreCase));

        // De beheerpagina's hebben geen veld voor MediaGuard (geen id, name of data-attribuut met die naam).
        var veld = new Regex("(?:id|name|data-[a-z-]+|for)\\s*=\\s*[\"'][^\"']*mediaguard", RegexOptions.IgnoreCase);
        var paginas = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".html", StringComparison.Ordinal) || n.EndsWith(".js", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(paginas);
        foreach (var naam in paginas)
        {
            using var lezer = new StreamReader(assembly.GetManifestResourceStream(naam)!);
            Assert.False(veld.IsMatch(lezer.ReadToEnd()), naam + " heeft een veld voor MediaGuard");
        }

        static IEnumerable<Type> Uitgevouwen(Type t) => t.IsGenericType
            ? t.GetGenericArguments().SelectMany(Uitgevouwen).Append(t)
            : t.HasElementType ? Uitgevouwen(t.GetElementType()!).Append(t) : [t];
    }

    [Fact]
    public async Task Health_meldt_alleen_vaste_woorden_en_is_eerlijk_over_onbekend()
    {
        _h.Koppel();
        JsonNode Check(Antwoord health) =>
            Assert.Single(health.Json!["checks"]!.AsArray(), c => c!["name"]!.GetValue<string>() == "mediaguard")!;
        string Token() => _h.Hub.Token(_h.Klok.Nu);

        // Geen module met batchwerk: "onbekend" is dan geen probleem en trekt de totaalstatus niet omlaag.
        var leeg = Check(await _h.RoepHub("connector.health", Token()));
        Assert.Equal("healthy", leeg["status"]!.GetValue<string>());
        Assert.Equal("""{"nodig":false,"koppeling":"onbekend","reden":"nog_niet_gemeten"}""", leeg["detail"]!.ToJsonString());

        // Quality heeft batchwerk: zonder MediaGuard-beeld is dat eerlijk "unknown".
        _h.Schakelaars.Zet("quality", true);
        await _h.Dienst<MediaGuardClient>().VerversAsync(Ct);
        var zonderWeg = await _h.RoepHub("connector.health", Token());
        Assert.Equal(200, zonderWeg.Status);
        Assert.Empty(_h.Dienst<MediaGuardClient>().Aanroepen);
        var nodig = Check(zonderWeg);
        Assert.Equal("unknown", nodig["status"]!.GetValue<string>());
        Assert.Equal("""{"nodig":true,"koppeling":"onbekend","reden":"geen_route_via_hub"}""", nodig["detail"]!.ToJsonString());

        // Met een weg: ok → healthy, verkeerde rol → degraded, en een oude meting telt als onbekend.
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        var bron = new MediaGuardHealthBron(client, _h.Dienst<ModuleRegistry>());
        Assert.Equal("unknown", bron.Checks(_h.Klok.Nu).Single()["status"]!.GetValue<string>());
        await client.VerversAsync(Ct);
        var ok = bron.Checks(_h.Klok.Nu).Single();
        Assert.Equal("healthy", ok["status"]!.GetValue<string>());
        Assert.Equal("""{"nodig":true,"koppeling":"ok","reden":"gemeten"}""", ok["detail"]!.ToJsonString());
        Assert.DoesNotContain("gpu", ok.ToJsonString(), StringComparison.Ordinal);

        mg.Rol = "operator";
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.LinkCheckMinutes);
        await client.VerversAsync(Ct);
        var geweigerd = bron.Checks(_h.Klok.Nu).Single();
        Assert.Equal("degraded", geweigerd["status"]!.GetValue<string>());
        Assert.Equal("rol_niet_viewer", geweigerd["detail"]!["reden"]!.GetValue<string>());
    }

    /// <summary>Een nagebootste MediaGuard met antwoorden die méér bevatten dan Jelly Leon mag overnemen.</summary>
    [Fact]
    public async Task Budget_bronnen_en_mogelijkheden_alleen_de_velden_van_de_witte_lijst()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);

        var beeld = client.Beeld;
        Assert.Equal(new MgBronnen(true, 2, 1, 42, "23:00", "07:00", _h.Klok.Nu), beeld.Bronnen);
        Assert.Equal(new MgMogelijkheden(true, "/dev/dri/renderD129", true, _h.Klok.Nu), beeld.Mogelijkheden);
        var tekst = JsonSerializer.Serialize(beeld);
        foreach (var merk in new[] { Merk, "Uniek-sessions-5101", "192.0.2.", "i915", "0x56a6" })
        {
            Assert.DoesNotContain(merk, tekst, StringComparison.Ordinal);
        }

        // Ook rechtstreeks: het gefilterde antwoord heeft precies de velden van de lijst (V-046).
        var r = (await client.LeesAsync(MediaGuardWitteLijst.EncodingResources, Ct))!;
        Assert.Equal(["cpu_percent", "desired", "encoder_reachable"], r.Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["cpu_workers", "gpu_workers", "quiet_end", "quiet_start"], r["desired"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        var c = await client.LeesAsync(MediaGuardWitteLijst.EncodingCapabilities, Ct);
        Assert.Equal("""{"available":true,"capabilities":{"render_node":{"path":"/dev/dri/renderD129"},"lanes":{"gpu":{"enabled":true}}}}""", c!.ToJsonString());
    }

    [Theory]
    [InlineData("/dev/dri/../../etc/passwd", "25:00")]
    [InlineData("Geheime-Titel-9917", "Geheime-Titel-9917")]
    [InlineData("/dev/dri/card0", "7:00")]
    public async Task Budget_een_ongeldig_pad_of_tijdstip_wordt_niet_overgenomen(string pad, string tijd)
    {
        var mg = new NepMediaGuard
        {
            Bronnen = $$"""{"desired":{"cpu_workers":2,"gpu_workers":1,"quiet_start":"{{tijd}}","quiet_end":"07:00"},"encoder_reachable":true,"cpu_percent":1}""",
            Mogelijkheden = $$$"""{"available":true,"capabilities":{"render_node":{"path":"{{{pad}}}"},"lanes":{"gpu":{"enabled":true}} }}""",
        };
        using var client = new MediaGuardClient(mg, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Null(client.Beeld.Bronnen!.StilVan);
        Assert.Null(client.Beeld.Mogelijkheden!.RenderNode);
        Assert.DoesNotContain(Merk, JsonSerializer.Serialize(client.Beeld), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Budget_ritme_bronnen_elke_vijf_minuten_mogelijkheden_bij_de_start_en_na_configuratie()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        // 15 rondes van 20 s = 5 minuten: bronnen alleen bij de start en precies na 5 minuten.
        for (var ronde = 0; ronde <= 15; ronde++)
        {
            await client.VerversAsync(Ct);
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        }

        Assert.Equal(2, client.Aanroepen["encoding.resources"]);
        Assert.Equal(1, client.Aanroepen["encoding.capabilities"]);
        Assert.Equal(16, client.Aanroepen["app.status"]);

        // Na media.gpu_lane.configured: de volgende ronde leest de mogelijkheden één keer opnieuw.
        client.VernieuwMogelijkheden();
        await client.VerversAsync(Ct);
        await client.VerversAsync(Ct);
        Assert.Equal(2, client.Aanroepen["encoding.capabilities"]);
    }

    [Fact]
    public async Task Budget_een_mislukte_budgetroute_verstoort_de_ronde_niet_en_houdt_de_vorige_meting()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        mg.Antwoord["encoding.capabilities"] = new MgAntwoord(500, Encoding.UTF8.GetBytes(Merk));
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
        Assert.Null(client.Beeld.Mogelijkheden);
        var eerste = client.Beeld.Bronnen;
        Assert.NotNull(eerste);

        // Een mislukte meting van de mogelijkheden wordt na 5 minuten herkanst, niet elke ronde.
        mg.Antwoord.Clear();
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);
        Assert.Equal(1, client.Aanroepen["encoding.capabilities"]);
        mg.Antwoord["encoding.resources"] = new MgAntwoord(500, Encoding.UTF8.GetBytes(Merk));
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(MediaGuardClient.BronnenMinuten);
        await client.VerversAsync(Ct);
        Assert.Equal(2, client.Aanroepen["encoding.capabilities"]);
        Assert.NotNull(client.Beeld.Mogelijkheden);
        Assert.Equal(eerste, client.Beeld.Bronnen);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Een_401_of_403_is_fail_closed_en_heet_sleutel_geweigerd(int code)
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        mg.Antwoord["app.status"] = new MgAntwoord(code, Encoding.UTF8.GetBytes("""{"detail":"Rol 'operator' vereist"}"""));

        await client.VerversAsync(Ct);
        Assert.Equal((MgStatus.Onbereikbaar, "sleutel_geweigerd"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.Empty(client.Beeld.Lanes);

        // Tijdens de wachttijd geen enkele aanroep.
        var aantal = mg.Verzoeken.Count;
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);
        Assert.Equal(aantal, mg.Verzoeken.Count);
        Assert.Equal("sleutel_geweigerd", client.Beeld.Reden);

        mg.Antwoord.Clear();
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.StandaardWachtSeconden);
        await client.VerversAsync(Ct);
        Assert.Equal((MgStatus.Ok, "gemeten"), (client.Beeld.Status, client.Beeld.Reden));
    }

    [Fact]
    public async Task Een_429_op_een_budgetroute_stopt_de_hele_ronde_en_volgt_retry_after()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);
        mg.Antwoord["encoding.resources"] = new MgAntwoord(429, ReadOnlyMemory<byte>.Empty, TimeSpan.FromSeconds(300));

        await client.VerversAsync(Ct);
        // V-042: na de 429 vraagt de client in deze ronde niets meer (geen capabilities).
        Assert.Equal("GET /api/v1/encoding/resources", mg.Verzoeken[^1]);
        Assert.False(client.Aanroepen.ContainsKey("encoding.capabilities"));

        var aantal = mg.Verzoeken.Count;
        for (var t = 0; t < 14; t++)
        {
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
            await client.VerversAsync(Ct);
            Assert.Equal((MgStatus.Onbereikbaar, "wacht_op_retry_after"), (client.Beeld.Status, client.Beeld.Reden));
        }

        Assert.Equal(aantal, mg.Verzoeken.Count);
        mg.Antwoord.Clear();
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, client.Beeld.Status);
        Assert.NotNull(client.Beeld.Mogelijkheden);
    }

    [Fact]
    public async Task Koppelstatus_hooguit_een_keer_per_uur_en_zonder_ondertitels_alleen_vier_velden()
    {
        var mg = new NepMediaGuard();
        using var client = new MediaGuardClient(mg, _h.Klok);

        // (f) Twee uur lang elke 20 s een ronde: de koppelstatus alleen bij de start en na een uur.
        for (var ronde = 0; ronde < 360; ronde++)
        {
            await client.VerversAsync(Ct);
            _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        }

        Assert.Equal(2, client.Aanroepen["mediaserver.status"]);
        Assert.Equal(2, mg.Verzoeken.Count(v => v == "GET /api/v1/mediaserver/status"));

        // Alleen kind, url, connected en hold.active; geen sessies, titels, ondertitels of redenen.
        var koppel = await client.LeesAsync(MediaGuardWitteLijst.MediaserverStatus, Ct, MediaGuardWitteLijst.KoppelVelden);
        Assert.Equal("""{"kind":"emby","url":"http://192.0.2.10:8096","connected":true,"hold":{"active":true}}""", koppel!.ToJsonString());

        // Een veldenlijst buiten de route is net zo verboden als een route buiten de lijst.
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(MediaGuardWitteLijst.MediaserverStatus, Ct, ["sessions"]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(MediaGuardWitteLijst.MediaserverStatus, Ct, []));
    }

    private sealed class NepMediaGuard : IMediaGuardVervoer
    {
        public const string Mediaserver = """
            {"kind":"emby","url":"http://192.0.2.10:8096","connected":true,
             "hold":{"active":true,"reason":"Uniek-hold-reason-5102"},
             "sessions":[{"user":"Uniek-sessions-5101","item":"Geheime-Titel-9917","client":"192.0.2.44"}],
             "actions":[{"naam":"Uniek-actions-5103"}],"tests":{"laatste":"Uniek-tests-5104"},"last":{"item":"Uniek-last-5105"},
             "subtitles":{"source":"bazarr","nl_wanted":3,"nl_auto":false,"missing":7,"titels":["Geheime-Titel-9917"]}}
            """;

        public const string App = """
            {"version":"9.9.9","api_key":"Geheime-Titel-9917","encoder":{"reachable":true,"host":"192.0.2.20",
             "lanes":[{"lane":"gpu","running":1,"slots":1,"paused":false,"reason_nl":"Geheime-Titel-9917","job":{"titel":"Geheime-Titel-9917"}},
                      {"lane":"cpu","running":0,"slots":2,"paused":true,"current":"Geheime-Titel-9917"}]}}
            """;

        public string Rol { get; set; } = "viewer";

        /// <summary>Gets or sets het ruwe antwoord van <c>/api/v1/status</c>.</summary>
        public string StatusJson { get; set; } = """{"emergency_stop":{"active":false,"reason":"Geheime-Titel-9917"},"version":"9.9.9","host":"192.0.2.20"}""";

        /// <summary>Gets de jobs per status (ruwe lijst); een ontbrekende status is een lege lijst.</summary>
        public Dictionary<string, string> Jobs { get; } = new(StringComparer.Ordinal);

        /// <summary>Gets or sets de ruwe lijst van <c>events/recent</c>.</summary>
        public string Events { get; set; } = "[]";

        /// <summary>Gets de ruwe vervangtransacties per ID.</summary>
        public Dictionary<long, string> Transacties { get; } = [];

        public string Quarantaine { get; set; } = "[]";

        /// <summary>Gets or sets een vast ruw antwoord op <c>auth/me</c> (voor rollen die geen gewone tekst zijn).</summary>
        public string? AuthMe { get; set; }

        public string? Storing { get; set; }

        /// <summary>Gets een vast antwoord per route-ID (bijvoorbeeld 403 of 429), vóór alle andere regels.</summary>
        public Dictionary<string, MgAntwoord> Antwoord { get; } = new(StringComparer.Ordinal);

        /// <summary>Gets or sets het ruwe antwoord van <c>encoding/resources</c> (vorm van MediaGuard 1.3.3, met titels en namen erin).</summary>
        public string Bronnen { get; set; } = """
            {"desired":{"cpu_percent":50,"cpu_workers":2,"gpu_workers":1,"max_cpu_temp":85,"nice":10,"quiet_start":"23:00","quiet_end":"07:00"},
             "effective":{"cpu_workers":2,"gpu_workers":1,"titel":"Geheime-Titel-9917"},"encoder_reachable":true,"parallel_encodes":3,
             "cpu_percent":42,"engine_cpu_percent":12.5,"in_sync":true,"repushed":false,"cores_total":8,"cores_allowed":4,
             "cores_nl":"Geheime-Titel-9917","sync_nl":"Uniek-sessions-5101","source_nl":"192.0.2.20"}
            """;

        /// <summary>Gets or sets het ruwe antwoord van <c>encoding/capabilities</c> (vorm van MediaGuard 1.3.3).</summary>
        public string Mogelijkheden { get; set; } = """
            {"available":true,"capabilities":{"devices":[{"node":"/dev/dri/renderD129","naam":"Geheime-Titel-9917","pci_device":"0x56a6","kerneldriver":"i915","av1_encode":true,"gebruikt":true}],
             "render_node":{"path":"/dev/dri/renderD129","present":true,"rw":true},
             "lanes":{"cpu":{"enabled":true,"reason":"Uniek-sessions-5101"},"gpu":{"enabled":true,"reason":"Geheime-Titel-9917","state":"ok","severity":"info"}}}}
            """;

        public List<string> Verzoeken { get; } = [];

        /// <summary>Gets or sets een vast ruw antwoord (200) voor elke route.</summary>
        public byte[]? Vast { get; set; }

        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            Verzoeken.Add(route.Methode + " " + route.Pad);
            if (Antwoord.TryGetValue(route.Id, out var vast))
            {
                return Task.FromResult(vast);
            }

            var body = route.Id switch
            {
                "auth.me" => AuthMe ?? "{\"role\":\"" + Rol + "\",\"name\":\"Geheime-Titel-9917\",\"key_id\":\"k1\"}",
                "app.status" => App,
                "mediaserver.status" => Mediaserver,
                "status" => StatusJson,
                "events.recent" => Events,
                "quarantine.list" => Quarantaine,
                "encoding.resources" => Bronnen,
                "encoding.capabilities" => Mogelijkheden,
                "recovery.transaction" => Transacties.GetValueOrDefault(long.Parse(route.Pad[(route.Pad.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture), string.Empty),
                _ when route.Id.StartsWith("encoding.jobs.", StringComparison.Ordinal) => Jobs.GetValueOrDefault(route.Id["encoding.jobs.".Length..], "[]"),
                _ => throw new InvalidOperationException("De client vroeg een route op die niet bruikbaar is: " + route.Id),
            };
            if (body.Length == 0)
            {
                return Task.FromResult(new MgAntwoord(404, Encoding.UTF8.GetBytes("""{"detail":"not found"}""")));
            }

            if (Vast is not null)
            {
                return Task.FromResult(new MgAntwoord(200, Vast));
            }

            return Storing switch
            {
                "fout" => Task.FromException<MgAntwoord>(new IOException("verbinding verbroken")),
                "500" => Task.FromResult(new MgAntwoord(500, Encoding.UTF8.GetBytes(body))),
                "geen_json" => Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes("<html>"))),
                "te_groot" => Task.FromResult(new MgAntwoord(200, new byte[1048577])),
                "leeg" => Task.FromResult(new MgAntwoord(200, ReadOnlyMemory<byte>.Empty)),
                _ => Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body))),
            };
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
