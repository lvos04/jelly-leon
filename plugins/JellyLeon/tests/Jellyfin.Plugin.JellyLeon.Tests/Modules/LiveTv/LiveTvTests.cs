using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.LiveTv;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.LiveTv;

/// <summary>Een nagebootste uitvoerder: telt hoe vaak elke opname gestart is en wat hij daarna meldt.</summary>
internal sealed class NepUitvoerder : IOpnameUitvoerder
{
    public Dictionary<string, int> Starts { get; } = [];

    public Dictionary<string, UitvoerStand> Standen { get; } = [];

    public List<string> Gestopt { get; } = [];

    public void Start(string opnameId, string kanaal, string tuner, string uitvoerPad, DateTimeOffset eind) => Starts[opnameId] = Starts.GetValueOrDefault(opnameId) + 1;

    public UitvoerStand Stand(string opnameId) => Standen.GetValueOrDefault(opnameId) ?? new UitvoerStand(UitvoerSoort.Onbekend);

    public void Stop(string opnameId) => Gestopt.Add(opnameId);
}

/// <summary>Module LiveTv (B03-012): overlap, status en herstel, retentie en quotum, padbeveiliging, beheerrechten en module uit.</summary>
public sealed class LiveTvTests : IDisposable
{
    private static readonly string[] _routes =
    [
        "livetv.status", "livetv.settings.get", "livetv.settings.put", "livetv.overlap", "livetv.recordings.list", "livetv.recordings.create",
        "livetv.recordings.cancel", "livetv.retention.run",
    ];

    private readonly NepUitvoerder _uitvoer = new();
    private readonly Harnas _h;
    private readonly string _media;
    private readonly string _opnamen;

    public LiveTvTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IOpnameUitvoerder>(_uitvoer));
        _h.Koppel();
        _h.Schakelaars.Zet("livetv", true);
        _media = Path.Combine(_h.Map, "media");
        _opnamen = Path.Combine(_h.Map, "opnamen");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
    }

    public void Dispose() => _h.Dispose();

    private static string[] Idem(string? ifMatch = null) => ifMatch is null ? ["Idempotency-Key: " + Guid.NewGuid()] : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    private static string Instellingen(string? pad, int quotaMb = 100, int gpu = 0, int retentie = 14, string tuners = """[{"id":"t1","max_concurrent":1}]""") =>
        $$"""{"recording_path":{{(pad is null ? "null" : "\"" + pad + "\"")}},"quota_mb":{{quotaMb}},"min_free_mb":0,"retention_days":{{retentie}},"gpu_lane_slots":{{gpu}},"tuners":{{tuners}}}""";

    private async Task<Antwoord> Zet(string? pad, int quotaMb = 100, int gpu = 0, int retentie = 14, string tuners = """[{"id":"t1","max_concurrent":1}]""")
    {
        var huidig = await _h.Roep("livetv.settings.get");
        return await _h.Roep("livetv.settings.put", Instellingen(pad, quotaMb, gpu, retentie, tuners), Idem(huidig.Kop["ETag"]));
    }

    private string Opname(string kanaal, int startMin, int duurMin, bool transcode = false, string tuner = "t1") =>
        $$"""{"title":"Programma","channel_id":"{{kanaal}}","tuner_id":"{{tuner}}","start":"{{_h.Klok.Nu.AddMinutes(startMin):yyyy-MM-ddTHH:mm:ssZ}}","end":"{{_h.Klok.Nu.AddMinutes(startMin + duurMin):yyyy-MM-ddTHH:mm:ssZ}}","transcode":{{(transcode ? "true" : "false")}}}""";

    private Task<Antwoord> Plan(string body) => _h.Roep("livetv.recordings.create", body, Idem());

    [Fact]
    public async Task TweeOverlappendeOpnamenOpEenTuner_MeldenVoorafDeBeperking()
    {
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        var eerste = await Plan(Opname("kanaal-a", 5, 60));
        Assert.Equal(200, eerste.Status);

        var vooraf = await _h.Roep("livetv.overlap", Opname("kanaal-b", 30, 60), Idem());
        Assert.Equal(200, vooraf.Status);
        Assert.True(vooraf.Json!["overlap"]!.GetValue<bool>());
        Assert.Equal(eerste.Json!["id"]!.GetValue<string>(), vooraf.Json["conflicts"]![0]!["id"]!.GetValue<string>());
        Assert.Equal("tuner_capacity", vooraf.Json["constraints"]![0]!["code"]!.GetValue<string>());

        var tweede = await Plan(Opname("kanaal-b", 30, 60));
        Assert.Equal((409, "conflict", "recording_overlap"), (tweede.Status, tweede.Code, tweede.Reden));
        Assert.Single((await _h.Roep("livetv.recordings.list")).Json!["items"]!.AsArray());

        // Zelfde kanaal deelt de tuner; na afloop van de eerste kan een ander kanaal wel.
        Assert.False((await _h.Roep("livetv.overlap", Opname("kanaal-a", 30, 60), Idem())).Json!["overlap"]!.GetValue<bool>());
        Assert.False((await _h.Roep("livetv.overlap", Opname("kanaal-b", 70, 30), Idem())).Json!["overlap"]!.GetValue<bool>());
    }

    [Fact]
    public async Task GpuLane_IsEenBeperkteCapaciteit()
    {
        Assert.Equal(200, (await Zet(_opnamen, gpu: 1, tuners: """[{"id":"t1","max_concurrent":2}]""")).Status);
        Assert.Equal(200, (await Plan(Opname("a", 5, 60, true))).Status);
        var vooraf = await _h.Roep("livetv.overlap", Opname("b", 10, 30, true), Idem());
        Assert.Equal("gpu_lane_capacity", vooraf.Json!["constraints"]![0]!["code"]!.GetValue<string>());
        Assert.False((await _h.Roep("livetv.overlap", Opname("b", 10, 30, false), Idem())).Json!["overlap"]!.GetValue<bool>());
    }

    [Fact]
    public async Task HerstartTijdensOpname_HervatZonderDubbeleOfVerlorenOpname()
    {
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        var id = (await Plan(Opname("a", 5, 60))).Json!["id"]!.GetValue<string>();
        var gemist = (await Plan(Opname("a", 100, 10))).Json!["id"]!.GetValue<string>();
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(10);
        var planner = _h.Dienst<OpnamePlanner>();
        planner.Verwerk(_h.Klok.Nu);
        planner.Verwerk(_h.Klok.Nu);
        Assert.Equal(1, _uitvoer.Starts[id]);
        Assert.Equal("bezig", (await _h.Roep("livetv.recordings.list", query: "status=bezig")).Json!["items"]![0]!["status"]!.GetValue<string>());

        // Herstart op dezelfde opslag met een uitvoerder die niets weet: één keer opnieuw aanbieden, daarna niets meer.
        var tweede = new NepUitvoerder();
        using var h2 = new Harnas(extraDiensten: d => d.AddSingleton<IOpnameUitvoerder>(tweede), map: _h.Map);
        h2.Koppel();
        h2.Schakelaars.Zet("livetv", true);
        h2.Media.Mappen.Add(_media);
        h2.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        h2.Dienst<OpnamePlanner>().Verwerk(h2.Klok.Nu);
        h2.Dienst<OpnamePlanner>().Verwerk(h2.Klok.Nu);
        Assert.Equal(1, tweede.Starts[id]);
        Assert.Single(tweede.Starts);
        Assert.Equal(2, (await h2.Roep("livetv.recordings.list")).Json!["items"]!.AsArray().Count);

        // De opname klaar melden: voltooid met bestand in de opnamemap. Een gemiste (niet gestarte) opname wordt zichtbaar mislukt.
        var bestand = Path.Combine(_opnamen, id + ".ts");
        await File.WriteAllTextAsync(bestand, "x", TestContext.Current.CancellationToken);
        tweede.Standen[id] = new UitvoerStand(UitvoerSoort.Klaar, bestand, 1);
        h2.Klok.Nu = h2.Klok.Nu.AddHours(3);
        h2.Dienst<OpnamePlanner>().Verwerk(h2.Klok.Nu);
        var lijst = (await h2.Roep("livetv.recordings.list")).Json!["items"]!.AsArray().ToDictionary(o => o!["id"]!.GetValue<string>(), o => o!["status"]!.GetValue<string>());
        Assert.Equal("voltooid", lijst[id]);
        Assert.Equal("mislukt", lijst[gemist]);
    }

    [Fact]
    public async Task Retentie_RuimtAlleenVerlopenEigenBestandenOp()
    {
        Assert.Equal(200, (await Zet(_opnamen, retentie: 2)).Status);
        var oud = (await Plan(Opname("a", 1, 10))).Json!["id"]!.GetValue<string>();
        var vers = (await Plan(Opname("a", 3000, 10))).Json!["id"]!.GetValue<string>();
        var planner = _h.Dienst<OpnamePlanner>();
        var module = _h.Dienst<LiveTvModule>();
        var buiten = Path.Combine(_h.Map, "elders.ts");
        await File.WriteAllTextAsync(buiten, "x", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_opnamen, oud + ".ts"), "x", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_opnamen, vers + ".ts"), "x", TestContext.Current.CancellationToken);
        var nu = _h.Klok.Nu;
        Assert.True(module.Zet(oud, "gepland", "bezig", nu));
        Assert.True(module.Zet(oud, "bezig", "voltooid", nu, null, Path.Combine(_opnamen, oud + ".ts"), 1));
        Assert.True(module.Zet(vers, "gepland", "bezig", nu));
        Assert.True(module.Zet(vers, "bezig", "voltooid", nu, null, Path.Combine(_opnamen, vers + ".ts"), 1));

        _h.Klok.Nu = nu.AddDays(3);
        // Voor "vers" moet het einde binnen de termijn liggen: het ligt ruim later dan 'oud'.
        var uitkomst = (await _h.Roep("livetv.retention.run", "{}", Idem())).Json!;
        Assert.Equal(1, uitkomst["expired"]!.GetValue<int>());
        Assert.False(File.Exists(Path.Combine(_opnamen, oud + ".ts")));
        Assert.True(File.Exists(Path.Combine(_opnamen, vers + ".ts")));
        Assert.True(File.Exists(buiten));
        Assert.Equal("vervallen", module.Zoek(oud)!.Status);

        // Een bestand buiten de opnamemap wordt nooit verwijderd, ook niet als de administratie ernaar wijst.
        var id3 = (await Plan(Opname("a", 3010, 10))).Json!["id"]!.GetValue<string>();
        Assert.True(module.Zet(id3, "gepland", "bezig", nu));
        Assert.True(module.Zet(id3, "bezig", "voltooid", nu, null, buiten, 1));
        _h.Klok.Nu = nu.AddDays(30);
        Assert.Equal(1, planner.RuimOp(_h.Klok.Nu)["refused"]!.GetValue<int>());
        Assert.True(File.Exists(buiten));
    }

    [Fact]
    public async Task Negatief_A_OpnamepadInMediamapOfViaKoppeling_WordtGeweigerdZonderTeSchrijven()
    {
        var inMedia = Path.Combine(_media, "dvr");
        var weigering = await Zet(inMedia);
        Assert.Equal((422, "validation_error"), (weigering.Status, weigering.Code));
        Assert.Equal("in_media_folder", weigering.Json!["details"]!["fouten"]![0]!["code"]!.GetValue<string>());
        Assert.False(Directory.Exists(inMedia));

        var koppeling = Path.Combine(_h.Map, "schijnmap");
        Directory.CreateSymbolicLink(koppeling, _media);
        Assert.Equal(422, (await Zet(Path.Combine(koppeling, "dvr"))).Status);
        Assert.False(Directory.Exists(Path.Combine(_media, "dvr")));

        var boven = await Zet(_h.Map);
        Assert.Equal("contains_media_folder", boven.Json!["details"]!["fouten"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(422, (await Zet("relatief/pad")).Status);
        Assert.Null((await _h.Roep("livetv.settings.get")).Json!["recording_path"]);

        // Een mediamap die pas later in de bibliotheek komt, blokkeert ook een al bewaard pad bij het plannen.
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        _h.Media.Mappen.Add(_opnamen);
        Assert.Equal(422, (await Plan(Opname("a", 5, 10))).Status);
        Assert.Empty((await _h.Roep("livetv.recordings.list")).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Negatief_A2_KoppelingPlusDubbelePunt_Geeft422ZonderIetsAanTeMaken()
    {
        Directory.CreateDirectory(Path.Combine(_media, "sub"));
        var koppeling = Path.Combine(_h.Map, "link");
        Directory.CreateSymbolicLink(koppeling, Path.Combine(_media, "sub"));
        var antwoord = await Zet(koppeling + "/../dvr");
        Assert.Equal(422, antwoord.Status);
        Assert.Equal("invalid_path", antwoord.Json!["details"]!["fouten"]![0]!["code"]!.GetValue<string>());
        Assert.False(Directory.Exists(Path.Combine(_media, "dvr")));
        Assert.False(Directory.Exists(Path.Combine(_h.Map, "dvr")));
        Assert.Null((await _h.Roep("livetv.settings.get")).Json!["recording_path"]);
    }

    [Fact]
    public async Task VerouderdeIfMatch_Geeft412EnMaaktGeenMapAan()
    {
        var antwoord = await _h.Roep("livetv.settings.put", Instellingen(_opnamen), Idem("\"verouderd\""));
        Assert.Equal(412, antwoord.Status);
        Assert.False(Directory.Exists(_opnamen));
    }

    [Fact]
    public async Task GelijktijdigPlannenOpEenTuner_SlaagtPreciesEenKeer()
    {
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        var module = _h.Diensten.GetRequiredService<LiveTvModule>();
        var nu = _h.Klok.Nu;
        for (var ronde = 0; ronde < 20; ronde++)
        {
            var start = nu.AddHours(ronde * 3 + 1);
            using var poort = new System.Threading.Barrier(2);
            var taken = new[] { "a", "b" }.Select(k => Task.Run(() =>
            {
                poort.SignalAndWait();
                try
                {
                    module.Plan(new Opname(string.Empty, "P", k, "t1", start, start.AddHours(1), false, "gepland"), nu);
                    return (string?)null;
                }
                catch (Jellyfin.Plugin.JellyLeon.Core.Errors.JlException fout)
                {
                    return fout.Status + ":" + fout.Details["reason"]!.GetValue<string>();
                }
            }, TestContext.Current.CancellationToken)).ToArray();
            var uitkomst = await Task.WhenAll(taken);
            Assert.Equal(1, uitkomst.Count(u => u is null));
            Assert.Equal(1, uitkomst.Count(u => u == "409:recording_overlap"));
        }

        Assert.Equal(20, (await _h.Roep("livetv.recordings.list")).Json!["items"]!.AsArray().Count);
    }

    [Fact]
    public async Task Negatief_B_QuotumVol_GeeftGeenNieuweOpnameEnEenDuidelijkeCode()
    {
        Assert.Equal(200, (await Zet(_opnamen, quotaMb: 1)).Status);
        Directory.CreateDirectory(_opnamen);
        await File.WriteAllBytesAsync(Path.Combine(_opnamen, "oud.ts"), new byte[2 * 1048576], TestContext.Current.CancellationToken);
        var antwoord = await Plan(Opname("a", 5, 10));
        Assert.Equal((409, "conflict", "recording_quota_full"), (antwoord.Status, antwoord.Code, antwoord.Reden));
        Assert.Empty((await _h.Roep("livetv.recordings.list")).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Negatief_C_NietBeheerderEnKind_Krijgen403OpAlleRoutes()
    {
        foreach (var wie in new[] { new SessieIdentiteit(Guid.NewGuid(), false, false), new SessieIdentiteit(Guid.NewGuid(), true, true) })
        {
            _h.Sessies.Wie = wie;
            foreach (var id in _routes)
            {
                var pad = id == "livetv.recordings.cancel" ? new Dictionary<string, string> { ["recordingId"] = Guid.NewGuid().ToString() } : null;
                Assert.Equal(403, (await _h.Roep(id, id.Contains("put", StringComparison.Ordinal) ? Instellingen(_opnamen) : "{}", Idem("\"x\""), pad)).Status);
            }
        }

        Assert.False(Directory.Exists(_opnamen));
    }

    [Fact]
    public async Task Negatief_D_ModuleUit_Geeft404OpAlleRoutes_EnPlannerDoetNiets()
    {
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        var id = (await Plan(Opname("a", 5, 60))).Json!["id"]!.GetValue<string>();
        _h.Schakelaars.Zet("livetv", false);
        foreach (var route in _routes)
        {
            var pad = route == "livetv.recordings.cancel" ? new Dictionary<string, string> { ["recordingId"] = id } : null;
            Assert.Equal(404, (await _h.Roep(route, "{}", Idem("\"x\""), pad)).Status);
        }

        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(10);
        _h.Dienst<OpnamePlanner>().Tik();
        Assert.Empty(_uitvoer.Starts);
    }

    [Fact]
    public async Task Instellingen_ToetsenEtagEnAdressen()
    {
        Assert.Equal(412, (await _h.Roep("livetv.settings.put", Instellingen(_opnamen), Idem("\"fout\""))).Status);
        foreach (var url in new[] { "http://127.0.0.1:80", "http://localhost/x", "http://169.254.169.254/", "ftp://tuner.lan/", "http://u:p@tuner.lan/", "http://[::1]/" })
        {
            Assert.False(DvrRegels.AdresToegestaan(url), url);
            var antwoord = await Zet(_opnamen, tuners: $$"""[{"id":"t1","max_concurrent":1,"url":"{{url}}"}]""");
            Assert.Equal(422, antwoord.Status);
        }

        Assert.True(DvrRegels.AdresToegestaan("http://192.0.2.7:80/lineup.json"));
        Assert.Equal(200, (await Zet(_opnamen, tuners: """[{"id":"t1","max_concurrent":1,"url":"http://192.0.2.7"}]""")).Status);
    }

    [Fact]
    public async Task Annuleren_StoptEenLopendeOpname()
    {
        Assert.Equal(200, (await Zet(_opnamen)).Status);
        var id = (await Plan(Opname("a", 5, 60))).Json!["id"]!.GetValue<string>();
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(10);
        _h.Dienst<OpnamePlanner>().Verwerk(_h.Klok.Nu);
        var pad = new Dictionary<string, string> { ["recordingId"] = id };
        Assert.Equal("gestopt", (await _h.Roep("livetv.recordings.cancel", "{}", Idem(), pad)).Json!["status"]!.GetValue<string>());
        Assert.Equal([id], _uitvoer.Gestopt);
        Assert.Equal(409, (await _h.Roep("livetv.recordings.cancel", "{}", Idem(), pad)).Status);
    }
}
