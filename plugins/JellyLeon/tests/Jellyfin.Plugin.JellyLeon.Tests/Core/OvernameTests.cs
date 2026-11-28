using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Overname;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// Overname-assistent (ADR-0036, S-P40-82): 403 op elke route voor wie geen persoonlijke beheerder is, de vaste melding per
/// exitcode, stop na exitcode 9, geen overzetting zonder volledig akkoord en nooit een sleutelwaarde in antwoord, log of
/// procesargument. De tool zelf is hier nagebootst; de echte keten draait in tools/emby-overname/e2e/assistent.py.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("linux")]
public sealed class OvernameTests : IDisposable
{
    // Synthetische testwaarden, geen echte sleutels. gitleaks:allow
    private const string EmbyWaarde = "proefsleutel-emby-0123456789abcdef";
    private const string JlWaarde = "proefsleutel-jelly-leon-fedcba9876543210";

    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly NepTool _tool = new();
    private readonly LogVanger _log = new();
    private readonly Harnas _h;

    public OvernameTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IOvernameProces>(_tool);
            d.AddLogging(b => b.AddProvider(_log));
        });
        _tool.Werkmap = _h.Dienst<JlPaths>().OvernameDir;
        _h.Koppel();
        _h.Sessies.Wie = new SessieIdentiteit(Guid.Parse("11111111-2222-4333-8444-555555555555"), true, false, Gebruikersnaam: "beheerder-proef");
    }

    public void Dispose() => _h.Dispose();

    private static string[] Sleutel() => ["Idempotency-Key: " + Guid.NewGuid()];

    private static Dictionary<string, string> Pad(string id) => new() { ["id"] = id };

    private static (int, string?) Reden(Antwoord a) => (a.Status, a.Reden);

    private OvernameDienst Dienst => _h.Dienst<OvernameDienst>();

    [Fact]
    public async Task ElkeOvernameroute_Geeft403ZonderPersoonlijkeBeheerderssessie()
    {
        var routes = RouteTable.Alle.Where(r => r.Id.StartsWith("overname.", StringComparison.Ordinal)).ToList();
        Assert.Equal(9, routes.Count);
        Assert.All(routes, r => Assert.Equal(JlAuth.PersoonlijkeBeheerder, r.Auth));
        Assert.All(routes, r => Assert.StartsWith("/media/v1/overname", r.Pad, StringComparison.Ordinal));
        var wie = new (SessieIdentiteit Sessie, string Reden)[]
        {
            (new SessieIdentiteit(Guid.NewGuid(), false, false), "admin_required"),
            (new SessieIdentiteit(Guid.NewGuid(), true, true), "kid_profile"),
            (new SessieIdentiteit(null, true, false), "admin_required"),
        };
        foreach (var route in routes)
        {
            foreach (var (sessie, reden) in wie)
            {
                _h.Sessies.Wie = sessie;
                var antwoord = await _h.Roep(route.Id, "{}", Sleutel(), Pad("20261128T100000000000Z-proefrun"));
                Assert.Equal((route.Id, 403, reden), (route.Id, antwoord.Status, antwoord.Reden));
            }
        }

        Assert.Empty(_tool.Aanroepen);
        Assert.False(Directory.Exists(_h.Dienst<JlPaths>().OvernameDir));

        // De Hub heeft geen route: een geldig Hub-token opent niets.
        _h.Sessies.Wie = null;
        Assert.Equal(401, (await _h.RoepHub("overname.stand", _h.Hub.Token(_h.Klok.Nu, "admin"))).Status);
    }

    [Theory]
    [InlineData(0, "Stap voltooid. Bekijk de uitkomst.")]
    [InlineData(1, "De tool stopte onverwacht. Controleer de stand van de run.")]
    [InlineData(42, "De tool stopte onverwacht. Controleer de stand van de run.")]
    [InlineData(2, "De invoer is ongeldig. Controleer de ingevulde velden.")]
    [InlineData(3, "Het akkoord ontbreekt, is onvolledig of hoort bij een ander rapport. Open het juiste rapport en bevestig elk verschil.")]
    [InlineData(4, "Het plan is gewijzigd. Start een nieuwe proefrun en beoordeel het nieuwe plan.")]
    [InlineData(5, "De verbinding met een mediaserver is mislukt. Controleer de verbinding en de stand van de run voordat u hervat.")]
    [InlineData(6, "De controle is mislukt. Bekijk de open punten in het rapport. De overstap is geblokkeerd.")]
    [InlineData(7, "Een sleutel ontbreekt of het sleutelbestand is onvoldoende afgeschermd. Controleer de sleutelinstellingen.")]
    [InlineData(8, "De tool heeft een verzoek buiten de toegestane routes geweigerd. De run is gestopt.")]
    [InlineData(9, "Overname gestopt. Het doel is niet bevestigd als Jellyfin of is gelijk aan de bron. Er is niets in de mediaservers geschreven. Controleer de doelinstelling.")]
    [InlineData(137, "Run onderbroken. Controleer de stand van de run voordat u hervat.")]
    [InlineData(null, "Run onderbroken. Controleer de stand van de run voordat u hervat.")]
    public void Exitcode_GeeftDeVasteNederlandseMelding(int? code, string melding) =>
        Assert.Equal(melding, OvernameProces.Melding(code));

    [Fact]
    public async Task Exitcode9_StoptDeReeksEnSchrijftNiets()
    {
        await Instellen();
        _tool.Antwoord["proefrun"] = (9, null);
        var start = await _h.Roep("overname.proefrun", null, Sleutel());
        Assert.Equal(200, start.Status);
        await Dienst.Lopend;
        var stand = (await _h.Roep("overname.stand")).Json!;
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "OvernameStand", stand));
        Assert.Equal(9, (int?)stand["laatste"]!["exitcode"]);
        Assert.Equal(OvernameProces.Melding(9), (string?)stand["laatste"]!["melding"]);
        Assert.Null(stand["mag"]!["overzetten"]);
        Assert.False((bool?)stand["mag"]!["delta"]);

        // Geen delta, geen overzetting en geen automatische herhaling.
        var delta = await _h.Roep("overname.delta", null, Sleutel());
        Assert.Equal((409, "doel_niet_bevestigd"), (delta.Status, delta.Reden));
        var over = await _h.Roep("overname.overzetten", "{\"run\":\"20261128T100000000000Z-proefrun\"}", Sleutel());
        Assert.Equal((409, "doel_niet_bevestigd"), (over.Status, over.Reden));
        Assert.Equal(["proefrun"], _tool.Aanroepen.Select(a => a[0]));
        Assert.Equal(["assistent.json"], Directory.EnumerateFileSystemEntries(_tool.Werkmap).Select(Path.GetFileName));

        // Na een mislukte inventaris volgt geen export.
        _tool.Antwoord["inventaris"] = (9, null);
        Assert.Equal(200, (await _h.Roep("overname.inventaris", null, Sleutel())).Status);
        await Dienst.Lopend;
        Assert.Equal(["proefrun", "inventaris"], _tool.Aanroepen.Select(a => a[0]));
    }

    /// <summary>R-HARDE-EIS-1: de sluiting na exitcode 9 blijft dicht na een andere stap en gaat pas open na een geslaagde proefrun.</summary>
    [Fact]
    public async Task Exitcode9_BlijftDichtNaEenAndereStap_TotEenNieuweProefrunSlaagt()
    {
        await Instellen();
        _tool.Rapport("proefrun", ["V-00000000000a"]);
        Assert.Equal(200, (await _h.Roep("overname.proefrun", null, Sleutel())).Status);
        await Dienst.Lopend;
        var a = (string)(await _h.Roep("overname.stand")).Json!["laatste"]!["run"]!;
        Assert.Equal(200, (await _h.Roep("overname.akkoord", "{\"verschillen\":[\"V-00000000000a\"]}", Sleutel(), Pad(a))).Status);

        _tool.Antwoord["proefrun"] = (9, null);
        Assert.Equal(200, (await _h.Roep("overname.proefrun", null, Sleutel())).Status);
        await Dienst.Lopend;
        _tool.Antwoord["inventaris"] = (5, null);
        Assert.Equal(200, (await _h.Roep("overname.inventaris", null, Sleutel())).Status);
        await Dienst.Lopend;

        var stand = (await _h.Roep("overname.stand")).Json!;
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "OvernameStand", stand));
        Assert.True((bool?)stand["doel_gestopt"]);
        Assert.Null(stand["mag"]!["overzetten"]);
        var over = await _h.Roep("overname.overzetten", "{\"run\":\"" + a + "\"}", Sleutel());
        Assert.Equal((409, "doel_niet_bevestigd"), (over.Status, over.Reden));
        Assert.Equal(["proefrun", "proefrun", "inventaris"], _tool.Aanroepen.Select(x => x[0]));

        // Een nieuwe geslaagde proefrun heft de sluiting op; overzetten vraagt dan een akkoord op die nieuwe proefrun.
        _tool.Antwoord.Remove("proefrun");
        Assert.Equal(200, (await _h.Roep("overname.proefrun", null, Sleutel())).Status);
        await Dienst.Lopend;
        stand = (await _h.Roep("overname.stand")).Json!;
        Assert.False((bool?)stand["doel_gestopt"]);
        Assert.Null(stand["mag"]!["overzetten"]);
        Assert.Equal((409, "akkoord_onvolledig"), Reden(await _h.Roep("overname.overzetten", "{\"run\":\"" + a + "\"}", Sleutel())));
    }

    [Fact]
    public async Task Overzetten_ZonderVolledigAkkoord_WordtGeweigerdEnStartGeenProces()
    {
        await Instellen();
        _tool.Rapport("proefrun", ["V-00000000000a", "V-00000000000b"]);
        Assert.Equal(200, (await _h.Roep("overname.proefrun", null, Sleutel())).Status);
        await Dienst.Lopend;
        var stand = (await _h.Roep("overname.stand")).Json!;
        var run = (string)stand["laatste"]!["run"]!;
        Assert.Matches(OvernameDienst.RunId(), run);
        Assert.Null(stand["mag"]!["overzetten"]);

        // Lezen: het rapport met de afhandellijst per gebruiker.
        var lees = await _h.Roep("overname.run", pad: Pad(run));
        Assert.Equal(200, lees.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "OvernameRun", lees.Json));
        Assert.Equal("Anna", (string?)lees.Json!["rapport"]!["toestand"]!["gebruikers"]![0]!["emby_naam"]);
        Assert.False((bool?)lees.Json["akkoord_volledig"]);
        Assert.Equal(404, (await _h.Roep("overname.run", pad: Pad("../secrets"))).Status);

        var aanroepen = _tool.Aanroepen.Count;
        var half = await _h.Roep("overname.akkoord", "{\"verschillen\":[\"V-00000000000a\"]}", Sleutel(), Pad(run));
        Assert.Equal(422, half.Status);
        Assert.Equal("akkoord_onvolledig", (string?)half.Json!["details"]!["fouten"]![0]!["code"]);
        var vreemd = await _h.Roep("overname.akkoord", "{\"verschillen\":[\"V-00000000000a\",\"V-00000000000b\",\"V-00000000000c\"]}", Sleutel(), Pad(run));
        Assert.Equal(422, vreemd.Status);
        Assert.False(File.Exists(Path.Combine(_tool.Werkmap, "runs", run, "akkoord.json")));
        var over = await _h.Roep("overname.overzetten", "{\"run\":\"" + run + "\"}", Sleutel());
        Assert.Equal((409, "akkoord_onvolledig"), (over.Status, over.Reden));
        Assert.Equal(aanroepen, _tool.Aanroepen.Count);

        // Volledig akkoord: de server vult wie en wanneer; daarna start de overzetting met dat akkoordbestand. De pagina zet
        // de run-ID in kleine letters in het pad (ADR-0032); de server zet hem terug.
        var akkoord = await _h.Roep("overname.akkoord", "{\"verschillen\":[\"V-00000000000b\",\"V-00000000000a\"]}", Sleutel(), Pad(run.ToLowerInvariant()));
        Assert.Equal(200, akkoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "OvernameRun", akkoord.Json));
        Assert.True((bool?)akkoord.Json!["akkoord_volledig"]);
        Assert.Equal(run, (string?)akkoord.Json["id"]);
        var opgeslagen = JsonNode.Parse((await File.ReadAllTextAsync(Path.Combine(_tool.Werkmap, "runs", run, "akkoord.json"), TestContext.Current.CancellationToken)))!;
        Assert.Equal("jelly-leon/emby-overname-akkoord/1", (string?)opgeslagen["schema"]);
        Assert.Equal("plan", (string?)opgeslagen["soort"]);
        Assert.Equal("beheerder-proef", (string?)opgeslagen["akkoord_door"]);
        Assert.Equal(new string('c', 64), (string?)opgeslagen["plan_sha256"]);
        Assert.Equal(_h.Klok.Nu, DateTimeOffset.Parse((string)opgeslagen["datum"]!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(run, (string?)(await _h.Roep("overname.stand")).Json!["mag"]!["overzetten"]);

        _tool.Rapport("overzetting", ["V-00000000000d"]);
        Assert.Equal(200, (await _h.Roep("overname.overzetten", "{\"run\":\"" + run + "\"}", Sleutel())).Status);
        await Dienst.Lopend;
        var args = _tool.Aanroepen[^1];
        Assert.Equal("overzetten", args[0]);
        Assert.Contains("--akkoord=" + Path.Combine(_tool.Werkmap, "runs", run, "akkoord.json"), args);
        Assert.Contains("--jl-url=http://127.0.0.1:8096", args);
        Assert.Contains("--werkmap=" + _tool.Werkmap, args);
        Assert.Contains("--pad=/mnt/emby=/data/media", args);

        // Eindrapport: akkoord-controle van de tool beslist over de overstap.
        var eind = (string)(await _h.Roep("overname.stand")).Json!["laatste"]!["run"]!;
        Assert.False((bool?)(await _h.Roep("overname.stand")).Json!["overstap_toegestaan"]);
        Assert.True((bool?)(await _h.Roep("overname.stand")).Json!["mag"]!["delta"]);
        var cut = await _h.Roep("overname.akkoord", "{\"verschillen\":[\"V-00000000000d\"]}", Sleutel(), Pad(eind));
        Assert.Equal(200, cut.Status);
        Assert.Equal("akkoord-controle", _tool.Aanroepen[^1][0]);
        Assert.True((bool?)cut.Json!["controle"]!["overstap_toegestaan"]);
        Assert.True((bool?)(await _h.Roep("overname.stand")).Json!["overstap_toegestaan"]);
    }

    [Fact]
    public async Task Sleutels_KomenNooitInAntwoordLogOfProcesargument()
    {
        var antwoord = await _h.Roep("overname.sleutels", new JsonObject { ["emby_api_key"] = EmbyWaarde, ["jelly_leon_api_key"] = JlWaarde }.ToJsonString(), Sleutel());
        Assert.Equal(200, antwoord.Status);
        Assert.True((bool?)antwoord.Json!["sleutels"]!["emby"]);
        Assert.True((bool?)antwoord.Json!["sleutels"]!["jelly_leon"]);
        var map = _h.Dienst<JlPaths>().SecretsDir;
        var bestand = Path.Combine(map, OvernameDienst.EmbySleutel);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(bestand));
        Assert.Equal(EmbyWaarde, (await File.ReadAllTextAsync(bestand, TestContext.Current.CancellationToken)));

        var fout = await _h.Roep("overname.sleutels", "{\"emby_api_key\":\"te kort " + EmbyWaarde + "\"}", Sleutel());
        Assert.Equal(422, fout.Status);
        await Instellen(sleutels: false);
        _tool.Rapport("proefrun", []);
        await _h.Roep("overname.proefrun", null, Sleutel());
        await Dienst.Lopend;
        var args = string.Join('\n', _tool.Aanroepen.SelectMany(a => a));
        Assert.Contains("--emby-sleutel-bestand=" + bestand, args, StringComparison.Ordinal);
        Assert.Contains("--jl-sleutel-bestand=" + Path.Combine(map, OvernameDienst.JlSleutel), args, StringComparison.Ordinal);

        var alles = new[]
        {
            antwoord.Json!.ToJsonString(), fout.Json!.ToJsonString(), (await _h.Roep("overname.stand")).Json!.ToJsonString(), args,
            string.Join('\n', _log.Regels), string.Join('\n', Directory.EnumerateFiles(_tool.Werkmap, "*", SearchOption.AllDirectories).Select(File.ReadAllText)),
        };
        Assert.NotEmpty(_log.Regels);
        foreach (var tekst in alles)
        {
            Assert.DoesNotContain(EmbyWaarde, tekst, StringComparison.Ordinal);
            Assert.DoesNotContain(JlWaarde, tekst, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TweedeStart_TerwijlEenRunLoopt_Geeft409EnToontDeLopendeRun()
    {
        await Instellen();
        _tool.Rem = new TaskCompletionSource();
        Assert.Equal(200, (await _h.Roep("overname.proefrun", null, Sleutel())).Status);
        var tweede = await _h.Roep("overname.inventaris", null, Sleutel());
        Assert.Equal((409, "overname_bezig"), (tweede.Status, tweede.Reden));
        var stand = (await _h.Roep("overname.stand")).Json!;
        Assert.Equal("proefrun", (string?)stand["bezig"]!["stap"]);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "OvernameStand", stand));
        _tool.Rem.SetResult();
        await Dienst.Lopend;
        Assert.Null((await _h.Roep("overname.stand")).Json!["bezig"]);
        Assert.Single(_tool.Aanroepen);
    }

    [Fact]
    public async Task Instellingen_WeigertOngeldigeInvoerEnDelta_VraagtEenOverzetting()
    {
        foreach (var body in new[]
        {
            "{\"emby_url\":\"ftp://emby:8096\"}",
            "{\"emby_url\":\"http://gebruiker:geheim@emby:8096\"}",
            "{\"emby_url\":\"http://emby:8096/?api_key=x\"}",
            "{\"emby_url\":\"http://emby:8096\",\"paden\":[\"relatief=/data\"]}",
            "{\"emby_url\":\"http://emby:8096\",\"gebruikers\":[\"zonder-is-teken\"]}",
            "{\"emby_url\":\"http://emby:8096\",\"jl_url\":\"http://elders:8096\"}",
        })
        {
            Assert.Equal((body, 422), (body, (await _h.Roep("overname.instellingen", body, Sleutel())).Status));
        }

        await Instellen();
        var delta = await _h.Roep("overname.delta", null, Sleutel());
        Assert.Equal((409, "geen_overzetting"), (delta.Status, delta.Reden));
        Assert.Empty(_tool.Aanroepen);
    }

    [Fact]
    public async Task Processtarter_ArgumentlijstZonderShellVasteWerkmapEnTijdslimiet()
    {
        var werkmap = Directory.CreateDirectory(Path.Combine(_h.Map, "proces")).FullName;
        const string Script = "printf '%s\\n' \"$@\" > args.txt; pwd > cwd.txt; env > env.txt; echo ruis >&2; echo '{\"eerste\":1}'; echo '{\"soort\":\"proefrun\"}'; exit 3";
        var proces = new OvernameProces(werkmap, "/bin/sh", ["-c", Script, "sh"]);
        string[] gevaarlijk = ["proefrun", "--pad=/a b=/c; touch geraakt", "$(touch geraakt)", "`touch geraakt`"];
        var uitkomst = await proces.DraaiAsync(gevaarlijk, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal(3, uitkomst.Exitcode);
        Assert.Equal("{\"soort\":\"proefrun\"}", uitkomst.Slotregel);
        Assert.Equal(gevaarlijk, (await File.ReadAllLinesAsync(Path.Combine(werkmap, "args.txt"), TestContext.Current.CancellationToken)));
        Assert.False(File.Exists(Path.Combine(werkmap, "geraakt")));
        Assert.Equal(werkmap, (await File.ReadAllTextAsync(Path.Combine(werkmap, "cwd.txt"), TestContext.Current.CancellationToken)).Trim());
        var omgeving = (await File.ReadAllLinesAsync(Path.Combine(werkmap, "env.txt"), TestContext.Current.CancellationToken)).Select(r => r.Split('=')[0]).Where(n => n is not ("PWD" or "SHLVL" or "_" or "OLDPWD")).Order();
        Assert.Equal(["LANG", "PATH"], omgeving);

        var traag = new OvernameProces(werkmap, "/bin/sh", ["-c", "sleep 60 & echo $! > kind.txt; wait", "sh"]);
        var klok = Stopwatch.StartNew();
        var gestopt = await traag.DraaiAsync([], TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        Assert.Null(gestopt.Exitcode);
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(30));
        var kind = int.Parse((await File.ReadAllTextAsync(Path.Combine(werkmap, "kind.txt"), TestContext.Current.CancellationToken)).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(SpinWait.SpinUntil(() => Dood(kind), TimeSpan.FromSeconds(10)), "het kindproces leeft nog");
    }

    // Zonder init die wezen opruimt (CI-runner) blijft een gedood kind als zombie in /proc staan; dat telt als gestopt.
    private static bool Dood(int pid)
    {
        try
        {
            var stat = File.ReadAllText("/proc/" + pid + "/stat");
            return stat[(stat.LastIndexOf(')') + 2)..].StartsWith('Z');
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private async Task Instellen(bool sleutels = true)
    {
        var body = "{\"emby_url\":\"http://emby.proef:8096\",\"paden\":[\"/mnt/emby=/data/media\"],\"gebruikers\":[\"beheerder=jlbeheer\"]}";
        Assert.Equal(200, (await _h.Roep("overname.instellingen", body, Sleutel())).Status);
        if (sleutels)
        {
            Assert.Equal(200, (await _h.Roep("overname.sleutels", new JsonObject { ["emby_api_key"] = EmbyWaarde, ["jelly_leon_api_key"] = JlWaarde }.ToJsonString(), Sleutel())).Status);
        }
    }

    /// <summary>Bootst de overnametool na: legt de argumenten vast en schrijft een run met rapport zoals de tool.</summary>
    private sealed class NepTool : IOvernameProces
    {
        private int _teller;

        public string Werkmap { get; set; } = string.Empty;

        public List<string[]> Aanroepen { get; } = [];

        public Dictionary<string, (int Code, string? Slot)> Antwoord { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string[]> Verschillen { get; } = new(StringComparer.Ordinal);

        public TaskCompletionSource? Rem { get; set; }

        public void Rapport(string soort, string[] verschillen) => Verschillen[soort] = verschillen;

        public async Task<ProcesUitkomst> DraaiAsync(IReadOnlyList<string> argumenten, TimeSpan tijdslimiet, CancellationToken annulering)
        {
            lock (Aanroepen)
            {
                Aanroepen.Add([.. argumenten]);
            }

            if (Rem is not null)
            {
                await Rem.Task;
            }

            var commando = argumenten[0];
            if (Antwoord.TryGetValue(commando, out var vast))
            {
                return new ProcesUitkomst(vast.Code, vast.Slot);
            }

            var soort = commando == "overzetten" ? "overzetting" : commando;
            if (commando == "akkoord-controle")
            {
                return new ProcesUitkomst(0, "{\"overstap_toegestaan\":true,\"problemen\":[]}");
            }

            var map = Path.Combine(Werkmap, "runs", $"20261128T1000{Interlocked.Increment(ref _teller):00}000000Z-{soort}");
            Directory.CreateDirectory(map);
            var rapport = new JsonObject
            {
                ["schema"] = "jelly-leon/emby-overname-rapport/1",
                ["soort"] = soort,
                ["inhoud_sha256"] = new string('b', 64),
                ["plan_sha256"] = new string('c', 64),
                ["toestand"] = new JsonObject { ["gebruikers"] = new JsonArray(new JsonObject { ["emby_naam"] = "Anna", ["afhandellijst"] = new JsonArray() }) },
                ["akkoord"] = new JsonObject { ["verschillen"] = new JsonArray(Verschillen.GetValueOrDefault(soort, []).Select(v => (JsonNode)v).ToArray()) },
            };
            await File.WriteAllTextAsync(Path.Combine(map, "rapport.json"), rapport.ToJsonString(), annulering);
            return new ProcesUitkomst(0, new JsonObject { ["soort"] = soort, ["map"] = map }.ToJsonString());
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
            Regels.Enqueue(formatter(state, exception));
    }
}
