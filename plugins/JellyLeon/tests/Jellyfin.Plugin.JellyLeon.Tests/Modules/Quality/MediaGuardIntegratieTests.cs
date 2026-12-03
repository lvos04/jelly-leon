using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-15 (B03-056, JLT-37, EX06, EX16): Quality en MediaGuard: alleen lezen, geen dubbel werk, herstel als deeplink. Het echte HTTP-vervoer
/// praat met een simulator op loopback die elk verzoek telt; "0 muterende aanroepen" wordt aan de kant van de simulator vastgesteld.
/// </summary>
public sealed class MediaGuardIntegratieTests : IDisposable
{
    private readonly MediaGuardSimulator _sim = new();
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly Harnas _h;
    private readonly string _map;
    private readonly Guid _bib = Guid.NewGuid();
    private IMgKandidaten _kandidaten = new GeenMgKandidaten();

    public MediaGuardIntegratieTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IKwaliteitBron>(_bron);
            d.AddSingleton<IMediaGuardVervoer>(_sim);
            d.AddSingleton<IMgKandidaten>(_ => new SpiegelKandidaten(() => _kandidaten));
        });
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        _h.Media.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Schakelaars.MediaGuardDeeplink = "https://mediaguard.local/beheer?x=1";
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.AlleenLezen;
        _bron.Mappen.Add(_map);
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        _h.Dienst<QualityDienst>().StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _h.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private MediaGuardClient Client => _h.Dienst<MediaGuardClient>();

    private sealed class SpiegelKandidaten : IMgKandidaten
    {
        private readonly Func<IMgKandidaten> _echte;

        public SpiegelKandidaten(Func<IMgKandidaten> echte) => _echte = echte;

        public Task<System.Collections.Generic.IReadOnlyList<MgKandidaat>> ZoekAsync(Guid item, CancellationToken annulering) => _echte().ZoekAsync(item, annulering);
    }

    private sealed class VasteKandidaten : IMgKandidaten
    {
        private readonly MgKandidaat[] _lijst;

        public VasteKandidaten(params MgKandidaat[] lijst) => _lijst = lijst;

        public Task<System.Collections.Generic.IReadOnlyList<MgKandidaat>> ZoekAsync(Guid item, CancellationToken annulering) => Task.FromResult<System.Collections.Generic.IReadOnlyList<MgKandidaat>>(_lijst);
    }

    private KwaliteitItem Maak(string naam = "film.mkv")
    {
        var pad = Path.Combine(_map, naam);
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, [new("video", "h264", "eng"), new("audio", "ac3", "eng")], null, null);
        _bron.Items.Add(item);
        return item;
    }

    private Task<Antwoord> Scan(KwaliteitItem item) =>
        _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });

    private void Klaar(string fixture)
    {
        Assert.True(_h.Dienst<BatchWachtrij>().ProbeerNeem(out var taak));
        var f = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", fixture + ".json")))!.AsObject();
        f["vingerafdruk"]!["grootte"] = new FileInfo(taak!.Bron).Length;
        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, f, null);
    }

    /// <summary>Een afgekapt bestand: scan en verificatie geven één geverifieerde bevinding.</summary>
    private async Task<(KwaliteitItem Item, JsonObject Vondst)> Bevinding(string naam = "film.mkv")
    {
        var item = Maak(naam);
        await Scan(item);
        Klaar("afgekapt-70pct");
        Klaar("afgekapt-70pct");
        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        return (item, q2.Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First(b => (string)b["type"]! == "truncated"));
    }

    private Task<Antwoord> Verzoek(KwaliteitItem item, params JsonObject[] vondsten) =>
        _h.Roep(
            "mediaguard.request",
            new JsonObject { ["kind"] = "quality_repair", ["item_id"] = item.Id.ToString("N"), ["finding_ids"] = new JsonArray([.. vondsten.Select(v => (JsonNode)(string)v["finding_id"]!)]) }.ToJsonString(),
            ["Idempotency-Key: " + Guid.NewGuid()]);

    [Fact]
    public async Task De_hele_reeks_geeft_aan_MediaGuard_nul_muterende_aanroepen_en_de_verboden_velden_blijven_buiten_uitkomst_log_en_schijf()
    {
        _h.Schakelaars.Zet("devices", true);
        await Client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, Client.Beeld.Status);
        var (item, vondst) = await Bevinding();
        Assert.Equal(202, (await Verzoek(item, vondst)).Status);
        Assert.Equal(200, (await _h.Roep("quality.repair_requests")).Status);

        // Aan de kant van de simulator: alleen GET, alleen routes van de witte lijst, en niets verder dan de leesroutes.
        var gezien = _sim.Verzoeken.ToList();
        Assert.NotEmpty(gezien);
        Assert.All(gezien, v => Assert.StartsWith("GET /api/v1/", v, StringComparison.Ordinal));
        Assert.Equal(0, _sim.Aantal(v => !v.StartsWith("GET ", StringComparison.Ordinal)));
        Assert.All(gezien, v => Assert.Contains(MediaGuardWitteLijst.Alle.Select(r => r.Pad.Split('?')[0]), pad => pad == v[4..].Split('?')[0]));

        // Geen verboden veld, ook niet de titel of de sleutel, in de uitkomst of in een bestand van de plugin.
        var uitkomst = JsonSerializer.Serialize(Client.Beeld) + (await _h.Roep("quality.repair_requests")).Json!.ToJsonString();
        foreach (var waarde in MediaGuardSimulator.Verboden.Append(MediaGuardSimulator.Merk))
        {
            Assert.DoesNotContain(waarde, uitkomst, StringComparison.Ordinal);
            foreach (var bestand in Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories))
            {
                Assert.DoesNotContain(waarde, Encoding.Latin1.GetString(await File.ReadAllBytesAsync(bestand, Ct)), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task Een_sleutel_met_rol_operator_wordt_geweigerd_en_er_gaat_geen_tweede_verzoek_uit()
    {
        _sim.Rol = "operator";
        await Client.VerversAsync(Ct);

        Assert.Equal(MgStatus.Geweigerd, Client.Beeld.Status);
        Assert.Equal("rol_niet_viewer", Client.Beeld.Reden);
        Assert.Equal(["GET /api/v1/auth/me"], _sim.Verzoeken.ToArray());
    }

    [Fact]
    public async Task Een_401_geeft_unknown_met_reden_sleutel_geweigerd_en_geen_enkele_route_tijdens_de_wachttijd()
    {
        _h.Koppel();
        _h.Schakelaars.Zet("quality", true);
        _sim.Storing = 401;
        await Client.VerversAsync(Ct);

        Assert.Equal(MgStatus.Onbereikbaar, Client.Beeld.Status);
        Assert.Equal("sleutel_geweigerd", Client.Beeld.Reden);
        var health = await _h.RoepHub("connector.health", _h.Hub.Token(_h.Klok.Nu));
        var check = health.Json!["checks"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "mediaguard")!;
        Assert.Equal("unknown", check["status"]!.GetValue<string>());
        Assert.Equal("sleutel_geweigerd", check["detail"]!["reden"]!.GetValue<string>());

        _sim.Storing = 0;
        await Client.VerversAsync(Ct);
        Assert.Single(_sim.Verzoeken); // binnen de wachttijd (60 s) gaat er niets meer uit
        Assert.Equal("sleutel_geweigerd", Client.Beeld.Reden);

        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.StandaardWachtSeconden + 1);
        await Client.VerversAsync(Ct);
        Assert.Equal(MgStatus.Ok, Client.Beeld.Status);
    }

    [Fact]
    public async Task Een_429_wordt_gevolgd_geen_aanroep_voor_Retry_After_voorbij_is()
    {
        _sim.Storing = 429;
        _sim.RetryAfter = TimeSpan.FromSeconds(120);
        await Client.VerversAsync(Ct);
        _sim.Storing = 0;
        var na429 = _sim.Verzoeken.Count;

        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(119);
        await Client.VerversAsync(Ct);
        Assert.Equal(na429, _sim.Verzoeken.Count);

        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(2);
        await Client.VerversAsync(Ct);
        Assert.True(_sim.Verzoeken.Count > na429);
        Assert.Equal(MgStatus.Ok, Client.Beeld.Status);
    }

    [Fact]
    public async Task Een_noodstop_geeft_409_emergency_stop_active_op_een_scan_en_op_een_herstelverzoek()
    {
        var (item, vondst) = await Bevinding();
        _sim.Noodstop = true;
        await Client.VerversAsync(Ct);
        Assert.True(Client.Beeld.Noodstop);

        var scan = await Scan(Maak("tweede.mkv"));
        Assert.Equal(409, scan.Status);
        Assert.Equal("emergency_stop_active", scan.Reden);
        var herstel = await Verzoek(item, vondst);
        Assert.Equal(409, herstel.Status);
        Assert.Equal("emergency_stop_active", herstel.Reden);
        Assert.Empty((await _h.Roep("quality.repair_requests")).Json!["items"]!.AsArray());
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("192.168.1.1", true)]
    [InlineData("::1", true)]
    [InlineData("[fd12:3456::1]", true)]
    [InlineData("::ffff:192.168.1.1", true)]
    [InlineData("mediaguard", true)]
    [InlineData("mg.local", true)]
    [InlineData("172.15.0.1", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.0.2.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("mediaguard.example.com", false)]
    [InlineData("", false)]
    public void Alleen_prive_ula_loopback_en_lokale_namen_zijn_toegestaan(string host, bool verwacht) =>
        Assert.Equal(verwacht, MediaGuardAdres.Toegestaan(host));

    [Theory]
    [InlineData("http://192.168.1.5:8000/", "http://192.168.1.5:8000/")]
    [InlineData("https://mediaguard.local/beheer?x=1#y", "https://mediaguard.local/beheer")]
    [InlineData("http://8.8.8.8/", null)]
    [InlineData("https://mediaguard.example.com/", null)]
    [InlineData("ftp://192.168.1.5/", null)]
    [InlineData("http://gebruiker:wachtwoord@192.168.1.5/", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("niet een adres", null)]
    [InlineData(null, null)]
    public void Een_deeplink_wijst_alleen_naar_een_toegestaan_adres(string? basis, string? verwacht) =>
        Assert.Equal(verwacht, MediaGuardAdres.Deeplink(basis));

    [Fact]
    public async Task Een_redirect_of_ander_antwoord_dan_200_geeft_geen_inhoud_en_er_wordt_niets_gevolgd()
    {
        _sim.Storing = 302;
        using var client = new MediaGuardClient(_sim, _h.Klok);

        Assert.Null(await client.LeesAsync(MediaGuardWitteLijst.AuthMe, Ct));

        Assert.Equal(["GET /api/v1/auth/me"], _sim.Verzoeken.ToArray());
    }

    [Fact]
    public async Task Een_route_buiten_de_witte_lijst_of_een_muterende_route_bereikt_de_simulator_nooit()
    {
        using var client = new MediaGuardClient(_sim, _h.Klok);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(new MgRoute("wanted.search", "POST", "/api/v1/wanted/1/search", ["x"]), Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(MediaGuardWitteLijst.AuthMe with { Methode = "DELETE" }, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LeesAsync(new MgRoute("app.control", "GET", "/api/v1/app/control", ["x"]), Ct));
        Assert.Empty(_sim.Verzoeken);
    }

    [Fact]
    public void Koppelen_vraagt_minstens_twee_sleutels_van_precies_een_kandidaat_en_anders_geen_actie()
    {
        Assert.Equal(7, MgKoppeling.Bepaal([new(7, ["tvdb_id", "season_episode"]), new(8, ["tvdb_id"])]).Gekoppeld!.Id);
        Assert.Equal("ambiguous_mg_item", MgKoppeling.Bepaal([new(7, ["tvdb_id", "season_episode"]), new(8, ["tmdb_id", "path_suffix"])]).Reden);
        Assert.Equal("ambiguous_mg_item", MgKoppeling.Bepaal([new(7, ["tvdb_id"])]).Reden);
        Assert.Equal("ambiguous_mg_item", MgKoppeling.Bepaal([new(7, ["tvdb_id", "tvdb_id"])]).Reden); // dezelfde sleutel telt een keer
        Assert.Equal("no_matching_mg_item", MgKoppeling.Bepaal([]).Reden);
    }

    [Fact]
    public async Task Een_herstelverzoek_is_altijd_handmatig_in_MediaGuard_met_deeplink_en_zonder_uitvoering()
    {
        var (item, vondst) = await Bevinding();
        await Client.VerversAsync(Ct);
        var voorVerzoek = _sim.Verzoeken.Count;

        var antwoord = await Verzoek(item, vondst);

        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "MediaGuardVerzoekAntwoord", antwoord.Json));
        var j = antwoord.Json!;
        Assert.Equal("handmatig_in_mediaguard", (string)j["state"]!);
        Assert.False((bool)j["route"]!["available"]!);
        Assert.Equal("contract_not_allowed", (string)j["route"]!["reason_code"]!);
        Assert.Equal("https://mediaguard.local/beheer", (string)j["deeplink"]!); // zonder query
        Assert.False((bool)j["suggestion"]!["ai_may_propose"]!);
        Assert.False((bool)j["suggestion"]!["preselected"]!);
        Assert.Null(j["mediaguard_context"]!["mg_item"]);
        Assert.Equal(voorVerzoek, _sim.Verzoeken.Count); // het verzoek zelf vraagt niets aan MediaGuard

        var lijst = await _h.Roep("quality.repair_requests");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityHerstelverzoeken", lijst.Json));
        var rij = Assert.Single(lijst.Json!["items"]!.AsArray())!;
        Assert.Equal((string)j["request_id"]!, (string)rij["request_id"]!);
        Assert.DoesNotContain(item.Pad, lijst.Json.ToJsonString(), StringComparison.Ordinal);
        var nu = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal("herstel_aangevraagd", (string)nu.Json!["status"]!);
        Assert.Empty((await _h.Roep("quality.repair_requests", query: "state=readback_ok")).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Een_dubbelzinnige_koppeling_geeft_ambiguous_mg_item_en_geen_koppeling()
    {
        var (item, vondst) = await Bevinding();
        await Client.VerversAsync(Ct);
        _kandidaten = new VasteKandidaten(new MgKandidaat(1, ["tvdb_id", "season_episode"]), new MgKandidaat(2, ["tvdb_id", "path_suffix"]));

        var antwoord = await Verzoek(item, vondst);

        Assert.Equal(202, antwoord.Status);
        Assert.Equal("ambiguous_mg_item", (string)antwoord.Json!["route"]!["reason_code"]!);
        Assert.Null(antwoord.Json["mediaguard_context"]!["mg_item"]);
        Assert.Equal("handmatig_in_mediaguard", (string)antwoord.Json["state"]!);
        Assert.Equal(0, _sim.Aantal(v => !v.StartsWith("GET ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Een_eenduidige_koppeling_komt_in_de_context_maar_verandert_de_toestand_niet()
    {
        var (item, vondst) = await Bevinding();
        await Client.VerversAsync(Ct);
        _kandidaten = new VasteKandidaten(new MgKandidaat(5, ["tvdb_id", "season_episode"]));

        var antwoord = await Verzoek(item, vondst);

        Assert.Equal(5, (int)antwoord.Json!["mediaguard_context"]!["mg_item"]!["id"]!);
        Assert.Equal("contract_not_allowed", (string)antwoord.Json["route"]!["reason_code"]!);
        Assert.Equal("handmatig_in_mediaguard", (string)antwoord.Json["state"]!);
    }

    [Fact]
    public async Task Een_bevinding_die_nog_niet_geverifieerd_is_geeft_409_en_een_onbereikbare_MediaGuard_503()
    {
        await Client.VerversAsync(Ct);
        var item = Maak();
        await Scan(item);
        Klaar("afgekapt-70pct"); // alleen de eerste run: de verificatie loopt nog
        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        var open = q2.Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First();
        Assert.Equal("open", (string)open["status"]!);

        var te_vroeg = await Verzoek(item, open);
        Assert.Equal(409, te_vroeg.Status);
        Assert.Equal("finding_not_verified", te_vroeg.Reden);

        // Met een weg naar MediaGuard die niet antwoordt: geen context, dus geen verzoek.
        _sim.Storing = 500;
        await Client.VerversAsync(Ct);
        var (item2, vondst2) = await Bevinding("ander.mkv");
        var zonder = await Verzoek(item2, vondst2);
        Assert.Equal(503, zonder.Status);
        Assert.Empty((await _h.Roep("quality.repair_requests")).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Verkeerde_invoer_en_het_zesde_verzoek_per_dag_worden_geweigerd()
    {
        await Client.VerversAsync(Ct);
        var (item, vondst) = await Bevinding();
        string[] kop = ["Idempotency-Key: " + Guid.NewGuid()];
        Assert.Equal(422, (await _h.Roep("mediaguard.request", "{\"kind\":\"request\",\"item_id\":\"" + item.Id.ToString("N") + "\",\"finding_ids\":[\"" + (string)vondst["finding_id"]! + "\"]}", kop)).Status);
        Assert.Equal(422, (await _h.Roep("mediaguard.request", "{\"kind\":\"quality_repair\",\"item_id\":\"" + item.Id.ToString("N") + "\",\"finding_ids\":[]}", ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        Assert.Equal(422, (await _h.Roep("mediaguard.request", "{\"kind\":\"quality_repair\",\"item_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"finding_ids\":[\"" + (string)vondst["finding_id"]! + "\"]}", ["Idempotency-Key: " + Guid.NewGuid()])).Status);

        for (var i = 0; i < QualityModule.HerstelPerDag; i++)
        {
            var (ander, bevinding) = i == 0 ? (item, vondst) : await Bevinding("film" + i + ".mkv");
            Assert.Equal(202, (await Verzoek(ander, bevinding)).Status);
        }

        var (laatste, laatsteVondst) = await Bevinding("zesde.mkv");
        var zesde = await Verzoek(laatste, laatsteVondst);
        Assert.Equal(429, zesde.Status);
        Assert.Equal(QualityModule.HerstelPerDag, ((JsonArray)(await _h.Roep("quality.repair_requests")).Json!["items"]!).Count);

        _h.Klok.Nu = _h.Klok.Nu.AddHours(25);
        Assert.Equal(202, (await Verzoek(laatste, laatsteVondst)).Status);
    }

    [Fact]
    public async Task Zonder_vervoer_geeft_een_herstelverzoek_503_hub_not_linked_en_verandert_de_bevinding_niet()
    {
        await Client.VerversAsync(Ct);
        var (item, vondst) = await Bevinding();
        _sim.Beschikbaar = false;

        var antwoord = await Verzoek(item, vondst);

        Assert.Equal(503, antwoord.Status);
        Assert.Equal("dependency_unavailable", antwoord.Code);
        Assert.Equal("hub_not_linked", antwoord.Reden);
        Assert.Empty((await _h.Roep("quality.repair_requests")).Json!["items"]!.AsArray());
        var nu = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal("geverifieerd", (string)nu.Json!["status"]!);
    }

    [Fact]
    public async Task Een_bevinding_op_herstel_aangevraagd_wordt_bij_een_nieuwe_scan_weer_heropend_en_kan_opnieuw_een_verzoek_krijgen()
    {
        await Client.VerversAsync(Ct);
        var (item, vondst) = await Bevinding();
        Assert.Equal(202, (await Verzoek(item, vondst)).Status);
        Assert.Equal(409, (await Verzoek(item, vondst)).Status);

        await Scan(item);
        Klaar("afgekapt-70pct"); // het bestand is nog steeds afgekapt
        var nu = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal("heropend", (string)nu.Json!["status"]!);
        Assert.Equal(202, (await Verzoek(item, vondst)).Status);
    }

    [Fact]
    public async Task Een_bevinding_op_herstel_aangevraagd_vervalt_als_het_bestand_vervangen_is()
    {
        await Client.VerversAsync(Ct);
        var (item, vondst) = await Bevinding();
        Assert.Equal(202, (await Verzoek(item, vondst)).Status);

        _h.Dienst<QualityModule>().Vervallen(item.Id, _h.Klok.Nu);

        var nu = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal("vervallen", (string)nu.Json!["status"]!);
    }
}
