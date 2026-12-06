using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-04 (B03-064, JLT-45): het gedeelde GPU-budget met MediaGuard, alleen lezend. Keten: een MediaGuard-simulator (vol,
/// leeg, gepauzeerd, onbereikbaar, andere node; antwoorden mét titels en gebruikersnamen) → de echte viewerclient → de
/// laneplanner. Negatief: (a) alles vol, (b) onbereikbaar, (c) andere node, (d) logscan. (e) en (f) staan in
/// MediaGuardTests (rol hoger dan viewer, koppelstatus hooguit 1× per uur). Alleen simulatie: geen echte MediaGuard of GPU.
/// </summary>
public sealed class DevicesGpuBudgetTests : IDisposable
{
    private const string A310 = "/dev/dri/renderD129";
    private const string Uhd = "/dev/dri/renderD128";
    private const string Titel = "Geheime-Titel-4404";
    private const string Gebruiker = "Uniek-gebruiker-4405";

    private readonly Harnas _h = new();
    private readonly BudgetSim _sim = new();
    private readonly MediaGuardClient _client;
    private readonly BudgetBeslisser _budget = new();
    private readonly LogVanger _log = new();
    private readonly string _proc = Directory.CreateTempSubdirectory("jl-proc-").FullName;
    private IReadOnlyList<Lanekandidaat> _nodes = [];

    public DevicesGpuBudgetTests()
    {
        _client = new MediaGuardClient(_sim, _h.Klok);
        Planner = new LanePlanner(() => _nodes, () => _client.Beeld, () => true, () => [], _ => null, () => _h.Dienst<Outbox>(), _h.Klok, _log)
        {
            ProcMap = _proc,
            Budget = () => _budget,
        };
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private LanePlanner Planner { get; }

    public void Dispose()
    {
        Planner.Dispose();
        _client.Dispose();
        _h.Dispose();
        Directory.Delete(_proc, true);
    }

    private static Dictionary<string, (int, string)> Cap(int max) =>
        BudgetBeslisser.Werkklassen.ToDictionary(k => k, _ => (max, "measured"), StringComparer.Ordinal);

    private static Lanekandidaat A310Node(int max = 4) => new("0000:03:00.0", A310, "a310_class", true, true, true, Cap(max));

    private static Lanekandidaat UhdNode(int max = 4) => new("0000:00:02.0", Uhd, "uhd770_class", true, false, false, Cap(max));

    private static LaneVerzoek V(string sleutel, string kind = "live") => new(sleutel, kind, Uhd, "enc_h264_1080", false, "none");

    private List<JsonNode> Events(string type) =>
        [.. _h.Dienst<Outbox>().Lees(0, 100).Events.Where(e => (string?)e["event_type"] == type)];

    private async Task Scenario(string naam)
    {
        _sim.Zet(naam);
        await _client.VerversAsync(Ct);
    }

    /// <summary>
    /// Kern van JLT-45: in elk scenario en elke topologie nooit een sessie naar een node boven zijn (MediaGuard-)plafond
    /// zolang een geschikte node ruimte heeft; null (upstream) alleen als elke geschikte node vol is. Nooit een uitzondering.
    /// </summary>
    [Theory]
    [InlineData("vol", "two_gpu")]
    [InlineData("leeg", "two_gpu")]
    [InlineData("gepauzeerd", "two_gpu")]
    [InlineData("onbereikbaar", "two_gpu")]
    [InlineData("andere_node", "two_gpu")]
    [InlineData("vol", "a310_only")]
    [InlineData("leeg", "a310_only")]
    [InlineData("onbereikbaar", "a310_only")]
    public async Task Simulatie_NooitBovenCapaciteitZolangEenGeschikteNodeRuimteHeeft(string scenario, string topologie)
    {
        _nodes = topologie == "two_gpu" ? [A310Node(), UhdNode()] : [A310Node()];
        await Scenario(scenario);
        var beeld = _client.Beeld;
        var mgBezig = beeld.Status != MgStatus.Ok || beeld.Lanes.First(l => l.Lane == "gpu").Running != 0;
        var effectief = LanePlanner.MetConflict(_nodes, beeld);
        int Plafond(Lanekandidaat n) => n.MgNode && mgBezig ? GpuAssistent.MetMg(4, "measured") : 4;
        var teller = effectief.ToDictionary(n => n.RenderNode, _ => 0, StringComparer.Ordinal);

        for (var i = 0; i < 12; i++)
        {
            var keuze = Planner.Kies(V("s" + i));
            if (keuze is null)
            {
                Assert.All(effectief, n => Assert.True(teller[n.RenderNode] >= Plafond(n), $"{scenario}: upstream terwijl {n.Rol} ruimte had"));
                continue;
            }

            teller[keuze]++;
            var node = effectief.Single(n => n.RenderNode == keuze);
            Assert.True(teller[keuze] <= Plafond(node), $"{scenario}: {node.Rol} boven zijn plafond");
        }

        // Alles wat er paste, is ook gebruikt: geen onnodige upstream.
        Assert.Equal(effectief.Sum(Plafond), teller.Values.Sum());
    }

    [Fact]
    public async Task G1_LiveVoorMediaGuardVoorBatch_BatchNooitOpDeMediaGuardNodeEnNietBijEenCpuTranscode()
    {
        _nodes = [A310Node(), UhdNode()];
        await Scenario("vol");
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(Uhd, Planner.Kies(V("b" + i, kind: "batch")));
        }

        Assert.Null(Planner.Kies(V("b5", kind: "batch")));
        Assert.Equal(A310, Planner.Kies(V("live"))); // live mag wel op de MediaGuard-node, tot de helft

        // Punt 6: de live-kant gaat naar de ene budgetbeslisser; zolang een software-transcode loopt staat de batch stil.
        Assert.Equal("live_cpu_bezig", BudgetBeslisser.VoorBatch(new LiveBeeld(0, 1), _client.Beeld).Reden);
    }

    /// <summary>Negatief (a): alle nodes vol → upstreamgedrag, één event zonder titels of namen, 0 geweigerde starts.</summary>
    [Fact]
    public async Task A_AllesVol_UpstreamEnEenEventZonderTitels()
    {
        _nodes = [A310Node(max: 2), UhdNode(max: 2)];
        await Scenario("vol");
        var keuzes = Enumerable.Range(0, 8).Select(i => Planner.Kies(V("s" + i))).ToList();

        Assert.Equal(3, keuzes.Count(k => k is not null)); // UHD 2 + A310 1 (de helft)
        Assert.Equal(5, keuzes.Count(k => k is null)); // upstream: de server start de sessie zelf, niets geweigerd
        var e = Assert.Single(Events("media.gpu_lane.saturated"));
        Assert.Equal(["action", "topology", "work_class"], e["payload"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.Equal("upstream", (string?)e["payload"]!["action"]);
        Assert.All(_sim.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
    }

    /// <summary>Negatief (b): MediaGuard onbereikbaar → bezetting onbekend; de A310-klasse is alleen overloop en afspelen werkt.</summary>
    [Fact]
    public async Task B_Onbereikbaar_BezettingOnbekendA310AlleenOverloop()
    {
        _nodes = [A310Node(), UhdNode()];
        await Scenario("onbereikbaar");
        Assert.Equal(MgStatus.Onbereikbaar, _client.Beeld.Status);

        var keuzes = Enumerable.Range(0, 7).Select(i => Planner.Kies(V("s" + i))).ToList();
        Assert.Equal([Uhd, Uhd, Uhd, Uhd, A310, A310, null], keuzes);
        Assert.Null(Planner.Kies(V("trickplay", kind: "batch"))); // UHD vol, A310 nooit voor batch bij onbekend
        Assert.Equal("onbekend", _budget.Status(_client.Beeld, _h.Klok.Nu)["conflict"]!.GetValue<string>());
    }

    /// <summary>Negatief (c): MediaGuard gebruikt een andere node dan bevestigd → degraded en één <c>media.gpu_budget.conflict</c>.</summary>
    [Fact]
    public async Task C_AndereNode_DegradedEnEenConflictEvent()
    {
        _nodes = [A310Node(), UhdNode()];
        await Scenario("andere_node");
        var gezondheid = new BudgetHealthBron(_budget, _client, _h.Dienst<ModuleRegistry>());

        Planner.Controleer();
        Planner.Controleer();

        Assert.Equal("conflict", _budget.Conflict);
        var check = Assert.Single(gezondheid.Checks(_h.Klok.Nu));
        Assert.Equal("degraded", (string?)check["status"]);
        var e = Assert.Single(Events("media.gpu_budget.conflict"));
        Assert.Equal("""{"node_class":"uhd770_class","kind":"same_node"}""", e["payload"]!.ToJsonString());

        // De node die MediaGuard echt gebruikt telt als MediaGuard-node: geen batch, live hooguit de helft.
        for (var i = 0; i < 4; i++)
        {
            Assert.NotEqual(Uhd, Planner.Kies(V("b" + i, kind: "batch")));
        }

        // Terug naar de bevestigde node: geen conflict meer; een nieuw conflict geeft een nieuw event.
        _sim.RenderNode = A310;
        _client.VernieuwMogelijkheden();
        await _client.VerversAsync(Ct);
        Planner.Controleer();
        Assert.Equal("geen", _budget.Conflict);
        Assert.Equal("healthy", (string?)Assert.Single(gezondheid.Checks(_h.Klok.Nu))["status"]);
        _sim.RenderNode = Uhd;
        _client.VernieuwMogelijkheden();
        await _client.VerversAsync(Ct);
        Planner.Controleer();
        Assert.Equal(2, Events("media.gpu_budget.conflict").Count);
    }

    [Theory]
    [InlineData(false, null, "geen")]
    [InlineData(true, null, "onbekend")]
    [InlineData(true, "/dev/dri/renderD130", "conflict")] // niet-bevestigde node: ook conflict (B03-064 acceptatie)
    [InlineData(true, A310, "geen")]
    [InlineData(true, Uhd, "conflict")]
    public void G7_DeConflictregel(bool gpuAan, string? pad, string stand)
    {
        var beeld = new MgBeeld(MgStatus.Ok, "gemeten", null, true, [], null, null, null, Mogelijkheden: new MgMogelijkheden(true, pad, gpuAan, DateTimeOffset.UnixEpoch));
        Assert.Equal(stand, LanePlanner.Conflict([A310Node(), UhdNode()], beeld).Stand);
        Assert.Equal("onbekend", LanePlanner.Conflict([], beeld).Stand);
        Assert.Equal("onbekend", LanePlanner.Conflict([A310Node()], beeld with { Status = MgStatus.Onbereikbaar }).Stand);
        Assert.Equal("onbekend", LanePlanner.Conflict([A310Node()], beeld with { Mogelijkheden = null }).Stand);
    }

    [Fact]
    public async Task G7_NietBevestigdeNode_ConflictZonderNodeEnMetNodeClassUnknown()
    {
        _nodes = [A310Node(), UhdNode()];
        _sim.RenderNode = "/dev/dri/renderD130";
        await Scenario("leeg");

        Planner.Controleer();

        Assert.Equal("conflict", _budget.Conflict);
        var e = Assert.Single(Events("media.gpu_budget.conflict"));
        Assert.Equal("""{"node_class":"unknown","kind":"same_node"}""", e["payload"]!.ToJsonString());
        Assert.Same(_nodes, LanePlanner.MetConflict(_nodes, _client.Beeld)); // geen bekende node om als MediaGuard-node te markeren
    }

    [Fact]
    public async Task G8_NietGekoppeld_EenConflictEventMetKindNotLinked()
    {
        _nodes = [A310Node(), UhdNode()];
        _sim.Soort = "emby";
        await Scenario("leeg");

        Planner.Controleer();
        Planner.Controleer();

        var e = Assert.Single(Events("media.gpu_budget.conflict"));
        Assert.Equal("""{"node_class":"a310_class","kind":"not_linked"}""", e["payload"]!.ToJsonString());

        // Onbereikbaar tussendoor is geen herstel: na terugkeer geen tweede event voor dezelfde stand.
        await Scenario("onbereikbaar");
        Planner.Controleer();
        _sim.Soort = "emby";
        await Scenario("leeg");
        Planner.Controleer();
        Assert.Single(Events("media.gpu_budget.conflict"));
    }

    /// <summary>
    /// Negatief (d): geen titel of gebruikersnaam uit MediaGuard in logs, databases (onder andere devices.db), events,
    /// status of health, na alle scenario's. Ook geen sleutelachtige tekst uit het antwoord.
    /// </summary>
    [Fact]
    public async Task D_Logscan_GeenTitelOfGebruikersnaamUitMediaGuard()
    {
        _nodes = [A310Node(max: 1), UhdNode(max: 1)];
        _sim.Soort = "emby";
        foreach (var scenario in new[] { "vol", "leeg", "gepauzeerd", "andere_node", "onbereikbaar", "vol" })
        {
            _client.VernieuwMogelijkheden();
            await Scenario(scenario);
            Planner.Controleer();
            for (var i = 0; i < 4; i++)
            {
                Planner.Kies(V(scenario + i));
                Planner.Kies(V(scenario + "b" + i, kind: "batch"));
            }
        }

        var gezondheid = new BudgetHealthBron(_budget, _client, _h.Dienst<ModuleRegistry>());
        var teksten = new List<string>(_log.Regels)
        {
            string.Join('\n', _h.Dienst<Outbox>().Lees(0, 1000).Events.Select(e => e.ToJsonString())),
            _budget.Status(_client.Beeld, _h.Klok.Nu).ToJsonString(),
            string.Join('\n', gezondheid.Checks(_h.Klok.Nu).Select(c => c.ToJsonString())),
            System.Text.Json.JsonSerializer.Serialize(_client.Beeld),
        };
        foreach (var bestand in Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories))
        {
            teksten.Add(Encoding.UTF8.GetString(await File.ReadAllBytesAsync(bestand, Ct)));
        }

        Assert.NotEmpty(Events("media.gpu_budget.conflict"));
        foreach (var merk in new[] { Titel, Gebruiker, "mgk_", "192.0.2." })
        {
            Assert.All(teksten, t => Assert.DoesNotContain(merk, t, StringComparison.Ordinal));
        }

        Assert.All(_sim.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
        Assert.DoesNotContain(_sim.Verzoeken, v => v.Contains("/app/control", StringComparison.Ordinal));
    }

    /// <summary>Een MediaGuard-simulator in de vorm van 1.3.3, met titels, gebruikersnamen en een sleutelachtige tekst in elk antwoord.</summary>
    private sealed class BudgetSim : IMediaGuardVervoer
    {
        private string _scenario = "leeg";

        public ConcurrentQueue<string> Verzoeken { get; } = new();

        public string RenderNode { get; set; } = A310;

        public string Soort { get; set; } = "jellyfin";

        public bool Beschikbaar => true;

        public void Zet(string scenario)
        {
            _scenario = scenario;
            if (scenario == "andere_node")
            {
                RenderNode = Uhd;
            }
        }

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            Verzoeken.Enqueue(route.Methode + " " + route.Pad);
            if (_scenario == "onbereikbaar")
            {
                return Task.FromException<MgAntwoord>(new IOException("verbinding geweigerd"));
            }

            var (running, paused) = _scenario switch { "vol" or "andere_node" => (1, false), "gepauzeerd" => (0, true), _ => (0, false) };
            var body = route.Id switch
            {
                "auth.me" => $$"""{"role":"viewer","name":"{{Gebruiker}}","key":"mgk_nietecht"}""",
                "app.status" => $$"""
                    {"encoder":{"reachable":true,"lanes":[
                      {"lane":"gpu","running":{{running}},"slots":1,"paused":{{(paused ? "true" : "false")}},"reason_nl":"{{Titel}} voor {{Gebruiker}}","running_items":[{"title":"{{Titel}}"}]},
                      {"lane":"cpu","running":0,"slots":2,"paused":false,"reason_nl":"{{Titel}}"}]},
                     "sessions":[{"user":"{{Gebruiker}}","item":"{{Titel}}"}],"attention":"{{Titel}}","downloads":[{"name":"{{Titel}}"}]}
                    """,
                "mediaserver.status" => $$"""
                    {"kind":"{{Soort}}","url":"http://mediaserver.invalid:8096","connected":true,"hold":{"active":false,"reason":"{{Gebruiker}} kijkt {{Titel}}"},
                     "sessions":[{"user":"{{Gebruiker}}","item":"{{Titel}}","client":"192.0.2.44"}]}
                    """,
                "encoding.resources" => $$"""
                    {"desired":{"cpu_percent":50,"cpu_workers":2,"gpu_workers":1,"quiet_start":"23:00","quiet_end":"07:00"},
                     "encoder_reachable":true,"cpu_percent":40,"source_nl":"{{Titel}}","sync_nl":"{{Gebruiker}}"}
                    """,
                "encoding.capabilities" => $$$"""
                    {"available":true,"capabilities":{"devices":[{"node":"{{{RenderNode}}}","naam":"{{{Titel}}}"}],
                     "render_node":{"path":"{{{RenderNode}}}","present":true,"rw":true},
                     "lanes":{"gpu":{"enabled":true,"reason":"{{{Gebruiker}}}"},"cpu":{"enabled":true,"reason":"{{{Titel}}}"}} }}
                    """,
                _ => MgF6Antwoorden.Standaard(route) ?? throw new InvalidOperationException("Onverwachte MediaGuard-route: " + route.Id),
            };
            return Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body)));
        }
    }

    private sealed class LogVanger : ILogger
    {
        public ConcurrentQueue<string> Regels { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Regels.Enqueue(formatter(state, exception) + exception);
    }
}
