using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>
/// De mt-client (S-P5-102) en de vertaaltaak <c>subtitle.translate</c> (S-P5-104) tegen een NAGEBOOTSTE motor (<see cref="NepMt"/>,
/// mock; niet getoetst tegen de echte mt-app uit S-P5-103). Vertalen staat standaard uit; de bron wordt alleen gelezen; het geheim lekt nergens.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class VertalingTests : IDisposable
{
    private const string Srt = "1\n00:00:01,000 --> 00:00:02,000\nHello world.\n\n2\n00:00:03,000 --> 00:00:04,000\n<i>I am going home.</i>\n\n"
        + "3\n00:00:05,000 --> 00:00:06,000\n- Yes.\n- No.\n";

    private readonly NepMt _mt = new();
    private readonly LogVangerMt _log = new();
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly Harnas _h;
    private readonly string _media;
    private readonly string _ondertitel;
    private readonly Guid _item = Guid.Parse("7a7a7a7a-1111-4222-8333-444444444446");

    public VertalingTests()
    {
        _h = new Harnas(extraDiensten: d =>
        {
            d.AddSingleton<IModelAppVervoer>(_mt);
            d.AddSingleton<ILoggerProvider>(_log);
            d.AddSingleton<IKwaliteitBron>(_bron);
        });
        _media = Path.Combine(_h.Map, "media");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _ondertitel = Path.Combine(_media, "Film.en.srt");
        File.WriteAllText(_ondertitel, Srt);
        _bron.Items.Add(new KwaliteitItem(_item, Guid.NewGuid(), Path.Combine(_media, "Film.mkv"), [],
            [new KwaliteitOndertitel("ext:engels", "eng", false, true, "text", _ondertitel), new KwaliteitOndertitel("emb:2", "eng", false, false, "image", null)]));
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
    }

    public void Dispose() => _h.Dispose();

    private SubtitlesModule Module => _h.Dienst<SubtitlesModule>();

    private MtVertaalClient Client => _h.Dienst<MtVertaalClient>();

    private void ZetAan(string url = "http://10.0.0.5:8080/", string engine = "mt_app", bool geheim = true)
    {
        _h.Schakelaars.Vertaling = new TranslationOptions { TranslationEnabled = true, AttributionAccepted = true, Engine = engine, EngineUrl = url, EngineModelSha256 = NepMt.ArtefactSha };
        if (geheim)
        {
            Client.ZetGeheim(NepMt.Geheim);
        }
    }

    private Task<Antwoord> VraagVertaling(string body = """{"mode":"translate"}""") =>
        _h.Roep("subtitles.jobs", body, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = _item.ToString("N") });

    private BatchTaak Taak => new(1, SubtitlesModule.ModuleSlug, SubtitlesModule.VertaalJob, 1, _ondertitel, "F3");

    [Fact]
    public async Task StandaardUit_Taak501_EnGeenEnkelVerzoekNaarDeMotor()
    {
        Assert.Equal("none", new PluginConfiguration().Translation.Engine);
        Assert.False(new PluginConfiguration().Translation.TranslationEnabled);
        var antwoord = await VraagVertaling();
        Assert.Equal((501, "capability_unavailable"), (antwoord.Status, antwoord.Code));
        Assert.Equal("vertalen_uit", antwoord.Json!["details"]!["reason"]!.GetValue<string>());
        Assert.Empty(_mt.Verzoeken);
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);

        var stand = await _h.Roep("subtitles.engine");
        Assert.Equal(200, stand.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleMotor", stand.Json!));
        Assert.Equal(("uit", "uit", false), (stand.Json!["state"]!.GetValue<string>(), stand.Json["availability"]!.GetValue<string>(), stand.Json["secret_set"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Synchroniseren_BlijftWerken_AlsVertalenUitStaat()
    {
        // (a) van JLT-27: vertalen uit raakt de sync niet; die blijft een gewoon jobtype van de module.
        Assert.True(_h.Dienst<BatchWachtrij>().Voeg(SubtitlesModule.ModuleSlug, SubtitlesModule.SyncJob, 1, _ondertitel));
        Assert.Equal(501, (await VraagVertaling()).Status);
    }

    [Fact]
    public async Task MotorWeg_503MetRetryAfter_NooitGesimuleerdSucces()
    {
        ZetAan();
        _mt.Stand = "weg";
        var weg = await VraagVertaling();
        Assert.Equal((503, "engine_unavailable"), (weg.Status, weg.Code));
        Assert.Equal("60", weg.Kop["Retry-After"]);

        _mt.Stand = "bezig";
        var bezig = await VraagVertaling();
        Assert.Equal(503, bezig.Status);
        Assert.Equal("30", bezig.Kop["Retry-After"]); // de waarde van de motor, niet ingekort

        Module.PlanVertaling(_item, _ondertitel, "nl");
        var taak = await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.Equal("engine_unavailable", taak["fout"]!.GetValue<string>());
        Assert.Null(taak["klaar"]);
        Assert.False(Directory.Exists(Module.VertaalMap) && Directory.EnumerateFiles(Module.VertaalMap, "*", SearchOption.AllDirectories).Any());
        Assert.Equal(0, _mt.Batches);
    }

    [Theory]
    [InlineData("http://203.0.113.7:8080/", "adres_geweigerd")]
    [InlineData("http://100.64.0.1:8080/", "adres_geweigerd")]
    [InlineData("http://169.254.169.254/", "adres_geweigerd")]
    [InlineData("http://[::ffff:203.0.113.7]/", "adres_geweigerd")]
    [InlineData("http://10.0.0.5/?q=1", "adres_ongeldig")]
    public async Task OngeldigAdres_Geweigerd_ZonderVerzoek(string url, string reden)
    {
        ZetAan(url);
        var antwoord = await VraagVertaling();
        Assert.Equal((501, reden), (antwoord.Status, antwoord.Json!["details"]!["reason"]!.GetValue<string>()));
        Assert.Empty(_mt.Verzoeken);
    }

    [Fact]
    public async Task Omleiding_Geweigerd()
    {
        ZetAan();
        _mt.Stand = "omleiding";
        var antwoord = await VraagVertaling();
        Assert.Equal((501, "doorverwijzing"), (antwoord.Status, antwoord.Json!["details"]!["reason"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("CC-BY-NC-4.0", null, "model_licentie")]
    [InlineData("CC-BY-NC-SA-4.0", null, "model_licentie")]
    [InlineData("GPL-3.0", null, "model_licentie")]
    [InlineData("CC-BY-4.0", "cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd", "model_sha256_afwijkend")]
    public async Task VerkeerdModel_Geweigerd_MotorNietGebruikt(string licentie, string? sha, string reden)
    {
        ZetAan();
        _mt.Licentie = licentie;
        _mt.Sha = sha ?? NepMt.ArtefactSha;
        var status = await Client.StatusAsync(TestContext.Current.CancellationToken);
        Assert.Equal(("geweigerd", reden), (status.Stand, status.Reden));
        Assert.Equal(501, (await VraagVertaling()).Status);
        Assert.Equal(0, _mt.Batches);
    }

    [Fact]
    public async Task ExperimenteleRoute_ZonderGemetenBudget_501()
    {
        ZetAan(engine: "ollama");
        Assert.Equal("experimentele_route_uit", (await VraagVertaling()).Json!["details"]!["reason"]!.GetValue<string>());
        _h.Schakelaars.Vertaling!.EnableExperimentalLlmRoute = true;
        var antwoord = await VraagVertaling();
        Assert.Equal((501, "geen_gemeten_budget"), (antwoord.Status, antwoord.Json!["details"]!["reason"]!.GetValue<string>()));
        Assert.Empty(_mt.Verzoeken);
    }

    [Fact]
    public async Task ZonderGeheimOfMetEenAnderGeheim_NietBeschikbaar()
    {
        ZetAan(geheim: false);
        Assert.Equal(("uit", "geen_geheim"), ((await Client.StatusAsync(TestContext.Current.CancellationToken)).Stand, (await Client.StatusAsync(TestContext.Current.CancellationToken)).Reden));
        Client.ZetGeheim("een-ander-geheim-dat-niet-klopt");
        Assert.Equal(("geweigerd", "geheim_geweigerd"), ((await Client.StatusAsync(TestContext.Current.CancellationToken)).Stand, (await Client.StatusAsync(TestContext.Current.CancellationToken)).Reden));
        Assert.Throws<Jellyfin.Plugin.JellyLeon.Core.Errors.JlException>(() => Client.ZetGeheim("kort"));
        Assert.Throws<Jellyfin.Plugin.JellyLeon.Core.Errors.JlException>(() => Client.ZetGeheim("met spatie 0123456789"));
    }

    [Fact]
    public async Task Vertaling_InEigenOpslag_HerkomstMachinevertaling_BronOnaangeroerd_Idempotent()
    {
        ZetAan();
        var bronVoor = SHA256.HashData(await File.ReadAllBytesAsync(_ondertitel, TestContext.Current.CancellationToken));
        var tijdVoor = File.GetLastWriteTimeUtc(_ondertitel);
        var mediaVoor = Directory.EnumerateFileSystemEntries(_media, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();

        var antwoord = await VraagVertaling();
        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleTaak", antwoord.Json!));
        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(SubtitlesModule.VertaalJob, _ondertitel));
        Assert.Equal(409, (await VraagVertaling()).Status); // job_already_queued

        var klaar = await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.Equal(1, klaar["klaar"]!["revision"]!.GetValue<int>());
        var vertaling = Assert.Single(Module.Vertalingen(_item));
        Assert.Equal(("machinevertaling", "klaar", "nep-en-nl", 1), (vertaling.Herkomst, vertaling.Taak, vertaling.ModelId, vertaling.Revisie));
        Assert.Equal(("te_beoordelen", "kalibratie_niet_toegestaan"), (vertaling.Status, vertaling.Beslis)); // BG-20: zonder kalibratie nooit vanzelf gepubliceerd
        var uit = Encoding.UTF8.GetString(Module.VertaalInhoud(vertaling)!);
        Assert.Equal("1\n00:00:01,000 --> 00:00:02,000\nHallo wereld.\n\n2\n00:00:03,000 --> 00:00:04,000\n<i>Ik ben ga naar huis.</i>\n\n3\n00:00:05,000 --> 00:00:06,000\n- Ja.\n- Nee.\n\n", uit);
        Assert.StartsWith(Path.Combine(_h.Map, "data"), Module.VertalingPad(vertaling.Id, 1), StringComparison.Ordinal);

        // Geen schrijfactie op de mediamap: zelfde bestanden, zelfde inhoud en tijd van de bron.
        Assert.Equal(bronVoor, SHA256.HashData(await File.ReadAllBytesAsync(_ondertitel, TestContext.Current.CancellationToken)));
        Assert.Equal(tijdVoor, File.GetLastWriteTimeUtc(_ondertitel));
        Assert.Equal(mediaVoor, Directory.EnumerateFileSystemEntries(_media, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList());

        // Idempotent op de bron-hash: nog een keer = geen nieuwe revisie en geen nieuwe vertaalronde.
        var batches = _mt.Batches;
        var opnieuw = await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.True(opnieuw["klaar"]!["unchanged"]!.GetValue<bool>());
        Assert.Equal(batches, _mt.Batches);
        Assert.Equal(1, Module.VertalingVan(vertaling.Id)!.Revisie);

        // Een gewijzigde bron: een nieuwe revisie; de oude blijft bewaard.
        await File.WriteAllTextAsync(_ondertitel, Srt.Replace("Hello world.", "Hello.", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.Equal(2, Module.VertalingVan(vertaling.Id)!.Revisie);
        Assert.True(File.Exists(Module.VertalingPad(vertaling.Id, 1)));

        var stand = await _h.Roep("subtitles.job", pad: new() { ["jobId"] = antwoord.Json!["job_id"]!.GetValue<string>() });
        Assert.Equal(200, stand.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleTaakStand", stand.Json!));
        Assert.Equal("done", stand.Json!["status"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("extra")]
    [InlineData("ander_id")]
    [InlineData("leeg")]
    [InlineData("volgorde")]
    [InlineData("extra_veld")]
    [InlineData("te_lang")]
    public async Task KapotAntwoordVanDeMotor_TaakMislukt_NietsBewaard(string soort)
    {
        ZetAan();
        _mt.Vervalsing = segmenten =>
        {
            switch (soort)
            {
                case "extra": segmenten.Add(new JsonObject { ["id"] = "s99", ["text"] = "x" }); break;
                case "ander_id": segmenten[0]!["id"] = "s77"; break;
                case "leeg": segmenten[0]!["text"] = string.Empty; break;
                case "volgorde": var eerste = segmenten[0]!.DeepClone(); segmenten.RemoveAt(0); segmenten.Add(eerste); break;
                case "extra_veld": segmenten[0]!["score"] = 1; break;
                default: segmenten[1]!["text"] = new string('x', 500); break;
            }
        };
        Module.PlanVertaling(_item, _ondertitel, "nl");
        var taak = await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.Equal("vertaling_ongeldig", taak["fout"]!.GetValue<string>());
        var vertaling = Assert.Single(Module.Vertalingen(_item));
        Assert.Equal((0, "mislukt", "concept"), (vertaling.Revisie, vertaling.Taak, vertaling.Status));
        Assert.False(Directory.Exists(Module.VertaalMap) && Directory.EnumerateFiles(Module.VertaalMap, "*", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public void Batches_HooguitVijfhonderdTwaalfSegmentenEnOnderEenMiB()
    {
        var veel = Enumerable.Range(0, 1300).Select(i => new MtSegment("s" + i, "Hello world")).ToList();
        Assert.Equal([512, 512, 276], MtVertaalClient.Batches(veel).Select(b => b!.Count));
        var groot = Enumerable.Range(0, 40).Select(i => new MtSegment("s" + i, new string('a', 5000))).ToList();
        Assert.All(MtVertaalClient.Batches(groot), b => Assert.True(b!.Sum(s => s.Tekst.Length * 6 + 64) <= MtVertaalClient.MaxVerzoekBytes));
        Assert.Null(MtVertaalClient.Batches([new MtSegment("s0", new string('a', 200_000))]).Single());
    }

    [Theory]
    [InlineData("""{"mode":"sync_copy"}""")]
    [InlineData("""{"mode":"translate","target_language":"de"}""")]
    [InlineData("""{"mode":"translate","onbekend":1}""")]
    [InlineData("""{"mode":"translate","priority":"urgent"}""")]
    public async Task OngeldigVerzoek_422(string body)
    {
        ZetAan();
        Assert.Equal(422, (await VraagVertaling(body)).Status);
    }

    [Fact]
    public async Task BronKeuze_BeeldondertitelEnOnbekendSpoor()
    {
        ZetAan();
        var beeld = await VraagVertaling("""{"mode":"translate","source_track_key":"emb:2"}""");
        Assert.Equal(422, beeld.Status);
        Assert.Contains("source_is_image_subtitle", beeld.Json!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(404, (await VraagVertaling("""{"mode":"translate","source_track_key":"bestaat-niet"}""")).Status);
    }

    [Fact]
    public async Task Geheim_LektNergens_NietInConfigNietInAntwoordNietInLogNietInDeDatabases()
    {
        ZetAan(geheim: false);
        var zet = await _h.Roep("subtitles.engine.secret", "{\"secret\":\"" + NepMt.Geheim + "\"}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(200, zet.Status);
        Assert.Equal((true, NepMt.Geheim[^4..]), (zet.Json!["secret_set"]!.GetValue<bool>(), zet.Json["secret_last4"]!.GetValue<string>()));
        Assert.DoesNotContain(NepMt.Geheim, zet.Json.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("klaar", zet.Json["state"]!.GetValue<string>());

        // Alleen in de geheimenmap, als 0600.
        var bestand = Directory.EnumerateFiles(Path.Combine(_h.Map, "data"), MtVertaalClient.GeheimNaam, SearchOption.AllDirectories).Single();
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(bestand));

        // Een fout met een ongeldig geheim noemt de waarde niet.
        var fout = await _h.Roep("subtitles.engine.secret", "{\"secret\":\"kort\"}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(422, fout.Status);
        Assert.DoesNotContain("kort\"", fout.Json!.ToJsonString().Replace("\"secret\"", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

        // Gebruik: status, vertaling en de motorstand.
        var antwoord = await VraagVertaling();
        Assert.Equal(202, antwoord.Status);
        await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        var stand = await _h.Roep("subtitles.engine");
        Assert.DoesNotContain(NepMt.Geheim, stand.Json!.ToJsonString(), StringComparison.Ordinal);
        Assert.All(_mt.Verzoeken.Where(v => v.Pad != "/readyz"), v => Assert.Equal(NepMt.Geheim, v.Geheim)); // alleen in de Authorization-kop
        Assert.All(_mt.Verzoeken.Where(v => v.Json is not null), v => Assert.DoesNotContain(NepMt.Geheim, Encoding.UTF8.GetString(v.Json!), StringComparison.Ordinal));

        // Pluginconfiguratie (de XML van GET /Plugins/{id}/Configuration) heeft geen veld voor het geheim.
        using var xml = new StringWriter();
        new XmlSerializer(typeof(PluginConfiguration)).Serialize(xml, new PluginConfiguration { Translation = _h.Schakelaars.Vertaling! });
        Assert.DoesNotContain(NepMt.Geheim, xml.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret", xml.ToString(), StringComparison.OrdinalIgnoreCase);

        // Log en elk ander bestand (databases, idempotentie, export) bevatten de waarde niet.
        Assert.DoesNotContain(_log.Regels, r => r.Contains(NepMt.Geheim, StringComparison.Ordinal));
        var waarde = Encoding.UTF8.GetBytes(NepMt.Geheim);
        var andere = Directory.EnumerateFiles(_h.Map, "*", SearchOption.AllDirectories).Where(p => p != bestand).ToList();
        Assert.NotEmpty(andere);
        Assert.All(andere, p => Assert.True(File.ReadAllBytes(p).AsSpan().IndexOf(waarde) < 0, p));
    }

    [Fact]
    public void Migratie_IsAlleenToevoegend()
    {
        Assert.Contains("CREATE TABLE vertaling(", SubtitlesModule.Migraties[^3], StringComparison.Ordinal);
        foreach (var migratie in SubtitlesModule.Migraties[^3..])
        {
            Assert.DoesNotContain("DROP", migratie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DELETE", migratie, StringComparison.OrdinalIgnoreCase);
        }

        // S-P5-105/106: alleen kolommen en tabellen erbij; de ene UPDATE zet de oude taakstatus over naar de nieuwe kolom.
        var opdrachten = SubtitlesModule.Migraties[^2].Split(';').Select(o => o.Trim()).Where(o => o.Length > 0).ToList();
        Assert.All(opdrachten, o => Assert.True(
            o.StartsWith("ALTER TABLE ", StringComparison.Ordinal) && o.Contains(" ADD COLUMN ", StringComparison.Ordinal)
            || o.StartsWith("CREATE TABLE ", StringComparison.Ordinal) || o.StartsWith("UPDATE vertaling SET taak", StringComparison.Ordinal), o));
        Assert.Single(opdrachten, o => o.StartsWith("UPDATE", StringComparison.Ordinal));

        // JL-P5-B ronde 2: idem; de ene UPDATE zet alleen de vervallen tussenstatus goedgekeurd terug naar te_beoordelen.
        var ronde2 = SubtitlesModule.Migraties[^1].Split(';').Select(o => o.Trim()).Where(o => o.Length > 0).ToList();
        Assert.All(ronde2, o => Assert.True(
            o.StartsWith("ALTER TABLE ", StringComparison.Ordinal) && o.Contains(" ADD COLUMN ", StringComparison.Ordinal)
            || o.StartsWith("CREATE TABLE ", StringComparison.Ordinal) || o == "UPDATE vertaling SET status = 'te_beoordelen' WHERE status = 'goedgekeurd'", o));
        Assert.Single(ronde2, o => o.StartsWith("UPDATE", StringComparison.Ordinal));
    }

    [Fact]
    public void SecretStore_WeigertNogSteedsMediaguardNamen_MtGeheimIsEenEigenNaam()
    {
        _h.Dienst<SecretStore>().Schrijf(MtVertaalClient.GeheimNaam, Encoding.ASCII.GetBytes(NepMt.Geheim));
        Assert.Equal(NepMt.Geheim, Encoding.ASCII.GetString(_h.Dienst<SecretStore>().Lees(MtVertaalClient.GeheimNaam)!));
    }

    [Fact]
    public void OpenApi_VertaalAanvraag_Is202MetSchema_En501BijUit()
    {
        // B1 (audit N5): de code geeft 202 (ingepland) en 501 (vertalen uit); het document noemt beide en geen 200.
        var post = OpenApiBouwer.Bouw()["paths"]!["/media/v1/subtitles/items/{itemId}/jobs"]!["post"]!["responses"]!.AsObject();
        Assert.Equal("#/components/schemas/SubtitleTaak", post["202"]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>());
        Assert.True(post.ContainsKey("501"));
        Assert.False(post.ContainsKey("200"));
    }

    [Fact]
    public async Task Motorroutes_Geven403ZonderPersoonlijkeBeheerderssessie_GeheimBlijftOngewijzigd()
    {
        // B5 (audit N5): het geheim van de motor alleen voor een persoonlijke beheerderssessie; geen gewone gebruiker, geen
        // API-sleutel van de server (SessieBeheerder): 403. De stand (route 12) mag een gebruiker lezen, maar alleen state (BL8); een
        // API-sleutel niet. De Hub: 401 (zoals bij de overnameroutes).
        var routes = RouteTable.Alle.Where(r => r.Id is "subtitles.engine" or "subtitles.engine.secret").ToList();
        Assert.Equal(2, routes.Count);
        Assert.Equal(JlAuth.OndertitelGebruiker, routes.Single(r => r.Id == "subtitles.engine").Auth);
        Assert.Equal(JlAuth.PersoonlijkeBeheerder, routes.Single(r => r.Id == "subtitles.engine.secret").Auth);
        var body = "{\"secret\":\"" + NepMt.Geheim + "\"}";
        foreach (var route in routes)
        {
            foreach (var sessie in new[] { new SessieIdentiteit(Guid.NewGuid(), false, false), new SessieIdentiteit(null, true, false) })
            {
                _h.Sessies.Wie = sessie;
                var antwoord = await _h.Roep(route.Id, route.Methode == "PUT" ? body : null, ["Idempotency-Key: " + Guid.NewGuid()]);
                if (route.Id == "subtitles.engine" && sessie.GebruikerId is not null)
                {
                    Assert.Equal(200, antwoord.Status);
                    Assert.Equal(["state"], antwoord.Json!.AsObject().Select(p => p.Key));
                    Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitleMotor", antwoord.Json));
                    continue;
                }

                Assert.Equal((route.Id, 403), (route.Id, antwoord.Status));
            }

            _h.Sessies.Wie = null;
            var hub = await _h.RoepHub(route.Id, _h.Hub.Token(_h.Klok.Nu, "admin"), route.Methode == "PUT" ? body : null);
            Assert.Equal((route.Id, 401), (route.Id, hub.Status)); // de Hub heeft hier geen route: een geldig Hub-token opent niets
        }

        Assert.False(Client.Geheim.Ingesteld);
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, false);
        Assert.Equal(200, (await _h.Roep("subtitles.engine")).Status);
        Assert.Equal(200, (await _h.Roep("subtitles.engine.secret", body, ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        Assert.True(Client.Geheim.Ingesteld);
    }

    [Fact]
    public async Task SegmentLangerDanDuizendTekens_GeweigerdMetEigenReden_GeenVerzoekNaarDeMotor()
    {
        // B2 (audit N5): de mt-app weigert langer dan MAX_TEXT = 1000 tekens; de plugin weigert vooraf met segment_te_lang.
        ZetAan();
        await File.WriteAllTextAsync(_ondertitel, "1\n00:00:01,000 --> 00:00:09,000\n" + string.Join(' ', Enumerable.Repeat("Hello", 220)) + "\n", TestContext.Current.CancellationToken);
        Module.PlanVertaling(_item, _ondertitel, "nl");
        var taak = await Module.VoerZelfUitAsync(Taak, TestContext.Current.CancellationToken)!;
        Assert.Equal("vertaling_ongeldig", taak["fout"]!.GetValue<string>());
        Assert.Equal("vertaling_ongeldig:segment_te_lang", Assert.Single(Module.Vertalingen(_item)).Reden);
        Assert.Equal(0, _mt.Batches);
    }

    [Theory]
    [InlineData("language_pair_unsupported", "capability_unavailable", "geweigerd", "taalpaar_niet_ondersteund")]
    [InlineData("validation_error", "vertaling_ongeldig", "beschikbaar", "verzoek_afgewezen")]
    [InlineData(null, "vertaling_ongeldig", "beschikbaar", "verzoek_afgewezen")]
    public async Task Motor422_LeestDeEchteCode(string? code, string fout, string stand, string reden)
    {
        // B2 (audit N5): niet elke 422 is een niet-ondersteund taalpaar.
        ZetAan();
        var vervoer = new Motor422(_mt, code);
        var client = new MtVertaalClient(vervoer, _h.Dienst<SecretStore>(), _h.Schakelaars);
        var uitkomst = await client.VertaalAsync([new MtSegment("s0", "Hello")], "en", "nl", TestContext.Current.CancellationToken);
        Assert.Equal((fout, stand, reden), (uitkomst.Fout, uitkomst.Status.Stand, uitkomst.Status.Reden));
    }

    [Fact]
    public async Task BatchAntwoordZonderRevisie_Ongeldig()
    {
        // K4 (audit N5): revision is verplicht in het batchantwoord (S-P5-103 BatchResponse).
        ZetAan();
        var status = await Client.StatusAsync(TestContext.Current.CancellationToken);
        var batch = new[] { new MtSegment("s0", "Hello") };
        byte[] Antwoord(string? revisie) => Encoding.UTF8.GetBytes(new JsonObject
        {
            ["model_id"] = status.ModelId,
            ["revision"] = revisie,
            ["segments"] = new JsonArray(new JsonObject { ["id"] = "s0", ["text"] = "Hallo" }),
        }.ToJsonString());
        Assert.NotNull(MtVertaalClient.Lees(Antwoord(status.Revisie), batch, status));
        Assert.Null(MtVertaalClient.Lees(Antwoord(null), batch, status));
        Assert.Null(MtVertaalClient.Lees(Antwoord("r2"), batch, status));
        var zonder = JsonNode.Parse(Antwoord(status.Revisie))!.AsObject();
        zonder.Remove("revision");
        Assert.Null(MtVertaalClient.Lees(Encoding.UTF8.GetBytes(zonder.ToJsonString()), batch, status));
    }

    /// <summary>MOCK: de nagebootste motor, maar elke batch geeft 422 met de opgegeven <c>code</c> (S-P5-103 <c>Error</c>).</summary>
    private sealed class Motor422(NepMt mt, string? code) : IModelAppVervoer
    {
        public Task<ModelAppAntwoord> StuurAsync(ModelAppVerzoek verzoek, System.Threading.CancellationToken annulering) =>
            verzoek.Pad == "/translate/v1/batch"
                ? Task.FromResult(new ModelAppAntwoord(422, code is null ? [] : Encoding.UTF8.GetBytes(new JsonObject { ["code"] = code, ["message"] = "x", ["details"] = new JsonObject(), ["trace_id"] = "t" }.ToJsonString()), null, null))
                : mt.StuurAsync(verzoek, annulering);
    }
}
