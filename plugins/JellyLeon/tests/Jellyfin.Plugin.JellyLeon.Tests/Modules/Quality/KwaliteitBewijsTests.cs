using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-14 (B03-055, JLT-34): bewijs per bevinding (Q5), de verificatierun met een venster, feedback (Q6), onderdrukkingen (Q9), de automatische
/// verlaging van een detector, Q5b en Q8 (501) en export en import (Q12). Geen proces, geen mediabestand wordt geopend.
/// </summary>
public sealed class KwaliteitBewijsTests : IDisposable
{
    private readonly Harnas _h;
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly string _map;
    private readonly Guid _bib = Guid.NewGuid();

    public KwaliteitBewijsTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IKwaliteitBron>(_bron));
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        _h.Media.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.AlleenLezen;
        _bron.Mappen.Add(_map);
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        _h.Dienst<QualityDienst>().StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose() => _h.Dispose();

    private static JsonObject Fixture(string naam) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", naam + ".json")))!.AsObject();

    private static JsonObject Voor(BatchTaak taak, string naam)
    {
        var f = Fixture(naam);
        f["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        return f;
    }

    private static JsonObject VoorMet(BatchTaak taak, string naam, Func<string, string> pas)
    {
        var f = JsonNode.Parse(pas(Fixture(naam).ToJsonString()))!.AsObject();
        f["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        return f;
    }

    // Een werkeruitkomst waarin ffmpeg het pad (met spaties en haakjes) en de titel in de foutregels noemt, zoals een echte uitkomst kan doen.
    private static string MetPad(string json) => json.Replace("error while decoding MB 0 28, bytestream 86789", "error while decoding MB 0 28 in /srv/Mijn Films/Geheime Titel (2019)/Geheime Titel (2019).mkv", StringComparison.Ordinal);

    private KwaliteitItem Maak(string naam = "film.mkv", Guid? serie = null)
    {
        var pad = Path.Combine(_map, naam);
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, [new("video", "h264", "eng"), new("audio", "ac3", "eng")], null, serie);
        _bron.Items.Add(item);
        return item;
    }

    private Task<Antwoord> Scan(KwaliteitItem item) =>
        _h.Roep("quality.scan", "{\"level\":\"1.5\",\"reason\":\"handmatig\"}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });

    private BatchTaak Neem()
    {
        Assert.True(_h.Dienst<BatchWachtrij>().ProbeerNeem(out var taak));
        return taak!;
    }

    private void Klaar(BatchTaak taak, string fixture) => _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, Voor(taak, fixture), null);

    /// <summary>Scan en verificatie van een afgekapt bestand: één geverifieerde hoge bevinding.</summary>
    private async Task<JsonObject> GeverifieerdeBevinding(KwaliteitItem item)
    {
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        Klaar(Neem(), "afgekapt-70pct");
        return await Vondst(item);
    }

    private async Task<JsonObject> Vondst(KwaliteitItem item)
    {
        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        return q2.Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First(b => (string)b["type"]! == "truncated");
    }

    private Task<Antwoord> Feedback(JsonObject vondst, string oordeel, string bereik, string? ifMatch = null, string? sleutel = null) =>
        _h.Roep(
            "quality.feedback",
            $"{{\"verdict\":\"{oordeel}\",\"scope\":\"{bereik}\"}}",
            [.. new[] { "Idempotency-Key: " + (sleutel ?? Guid.NewGuid().ToString()) }, .. ifMatch is null ? [] : new[] { "If-Match: " + ifMatch }],
            new() { ["findingId"] = (string)vondst["finding_id"]! });

    [Fact]
    public async Task Q5_BewijsBevatVensters_Versies_Drempels_Hashes_EnGeenPadOfTitel()
    {
        var item = Maak("Geheime Titel (2019).mkv");
        var vondst = await GeverifieerdeBevinding(item);

        var bewijs = await _h.Roep("quality.evidence", pad: new() { ["evidenceId"] = (string)vondst["evidence_id"]! });

        Assert.Equal(200, bewijs.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityEvidence", bewijs.Json));
        var b = bewijs.Json!;
        Assert.Equal((string)vondst["finding_id"]!, (string)b["finding_id"]!);
        Assert.NotEmpty(b["windows"]!.AsArray());
        Assert.Equal(64, ((string)b["probe_sha256"]!).Length);
        Assert.Contains(":", (string)b["file_fingerprint"]!, StringComparison.Ordinal);
        Assert.True(b["detector"]!["thresholds"]!["staart_marge_s"]!.GetValue<double>() > 0);
        Assert.Equal(Detectie.Versie, (string)b["detector"]!["version"]!);
        Assert.NotNull(b["track_keys"]);
        var tekst = b.ToJsonString() + vondst.ToJsonString();
        Assert.DoesNotContain(item.Pad, tekst, StringComparison.Ordinal);
        Assert.DoesNotContain("Geheime Titel", tekst, StringComparison.Ordinal);
        Assert.DoesNotContain(_map, tekst, StringComparison.Ordinal);
    }

    [Fact]
    public void Schoon_VervangtElkPadInEenLogregel()
    {
        Assert.Equal("[mov] moov atom not found in <media>", Detectie.Schoon("[mov] moov atom not found in /media/films/Film (2020)/film.mkv"));
        Assert.Equal("x <media>", Detectie.Schoon(@"x C:\Users\iemand\film.mkv y")); // liever te veel weg dan een titel lekken
        Assert.Equal(300, Detectie.Schoon(new string('a', 500)).Length);
    }

    [Fact]
    public async Task Q5_AlsGewoneGebruiker_Geeft403()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);

        var antwoord = await _h.Roep("quality.evidence", pad: new() { ["evidenceId"] = (string)vondst["evidence_id"]! });

        Assert.Equal(403, antwoord.Status);
        Assert.DoesNotContain("probe_sha256", antwoord.Json?.ToJsonString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Q5_OnbekendBewijs_Geeft404()
    {
        Assert.Equal(404, (await _h.Roep("quality.evidence", pad: new() { ["evidenceId"] = Guid.NewGuid().ToString() })).Status);
    }

    [Fact]
    public async Task Verificatierun_GebruiktEenVensterRondDeBevinding_MetEenThread()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");

        var tweede = Neem();

        Assert.Equal(QualityModule.VerifyJob, tweede.JobType);
        Assert.NotNull(tweede.Van);
        var bereik = Assert.Single((await Vondst(item))["ranges"]!.AsArray())!;
        var midden = (bereik["start_s"]!.GetValue<double>() + bereik["end_s"]!.GetValue<double>()) / 2;
        Assert.Equal(Math.Max(0, midden - 10), tweede.Van!.Value, 2);
        Assert.Equal("verify", PlannerRegels.KwaliteitNiveau(tweede.JobType));
    }

    [Fact]
    public void Verificatievensters_ZijnPlusEnMinTienSeconde_Begrensd_EnZonderDubbelen()
    {
        var b = new Bevinding("decode_error", "video", "hoog", "1.5", "decoder", null, [(100, 110), (100, 110), (500, 510), (900, 910), (1300, 1310)], []);

        var vensters = Detectie.VerificatieVensters([b]);

        Assert.Equal([95.0, 495.0, 895.0], vensters);
        Assert.Equal([0.0], Detectie.VerificatieVensters([new Bevinding("truncated", "video", "hoog", "1", null, null, [], [])]));
        Assert.Equal([0.0], Detectie.VerificatieVensters([new Bevinding("decode_error", "video", "hoog", "1.5", null, null, [(2, 4)], [])]));
    }

    [Fact]
    public void LeesfoutInEenVenster_IsStorageReadError_EnGeenDecodeError()
    {
        var klaar = Fixture("referentie");
        klaar["vensters"] = new JsonArray(new JsonObject
        {
            ["van_s"] = 40.0,
            ["duur_s"] = 20.0,
            ["exitcode"] = 1,
            ["regels"] = new JsonArray("[h264 @ 0x1] Input/output error"),
        });

        var gevonden = Detectie.Niveau1(klaar);

        var fout = Assert.Single(gevonden, b => b.Type == "storage_read_error");
        Assert.Equal(("opslag", "hoog"), (fout.Categorie, fout.Ernst));
        Assert.Equal((40.0, 60.0), fout.Bereiken[0]);
        Assert.DoesNotContain(gevonden, b => b.Type == "decode_error");
    }

    [Fact]
    public async Task VerificatieMetLeesfout_GeeftStorageReadError()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");

        _h.Dienst<BatchWachtrij>().MeldAfgerond(Neem(), null, "media_read_failed");

        var lijst = (await _h.Roep("quality.findings", query: "type=storage_read_error")).Json!["items"]!.AsArray();
        var fout = Assert.Single(lijst)!;
        Assert.Equal(("hoog", "opslag"), ((string)fout["severity"]!, (string)fout["category"]!));
    }

    [Fact]
    public async Task Feedback_ZonderIfMatch_WordtGeweigerd_EnVeranderdNiets()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);

        var antwoord = await Feedback(vondst, "onterecht", "bestand");

        Assert.Equal(428, antwoord.Status);
        Assert.Empty((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        Assert.Equal("geverifieerd", (string)(await Vondst(item))["status"]!);
    }

    [Fact]
    public async Task Feedback_MetVerouderdeIfMatch_Geeft412()
    {
        var vondst = await GeverifieerdeBevinding(Maak());

        Assert.Equal(412, (await Feedback(vondst, "bevestigd", "bestand", "\"verouderd\"")).Status);
    }

    [Fact]
    public async Task Feedback_HerhaaldeIdempotencyKey_GeeftHetzelfdeAntwoord_EnEenRij()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var sleutel = Guid.NewGuid().ToString();

        var eerste = await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!, sleutel);
        var tweede = await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!, sleutel);

        Assert.Equal(200, eerste.Status);
        Assert.Equal(200, tweede.Status);
        Assert.Equal(eerste.Json!.ToJsonString(), tweede.Json!.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityFinding", eerste.Json));
        Assert.Equal("onterecht", (string)eerste.Json["status"]!);
        Assert.NotNull(eerste.Json["suppression_id"]);
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        var detector = Assert.Single((await _h.Roep("quality.detectors")).Json!["items"]!.AsArray())!;
        Assert.Equal((0, 1), (detector["confirmed"]!.GetValue<int>(), detector["dismissed"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Onderdrukking_VerbergtDeBevinding_EnIsTeruggedraaid()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var antwoord = await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!);
        var regel = (string)antwoord.Json!["suppression_id"]!;

        Assert.Empty((await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["findings"]!.AsArray());
        Assert.Empty((await _h.Roep("quality.findings", query: "type=truncated")).Json!["items"]!.AsArray());
        var zichtbaar = (await _h.Roep("quality.findings", query: "type=truncated&include_suppressed=true")).Json!["items"]!.AsArray();
        Assert.True(Assert.Single(zichtbaar)!["suppressed"]!.GetValue<bool>());

        var weg = await _h.Roep("quality.suppression.delete", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["suppressionId"] = regel });

        Assert.Equal(204, weg.Status);
        Assert.Single((await _h.Roep("quality.findings", query: "type=truncated")).Json!["items"]!.AsArray());
        Assert.Equal(404, (await _h.Roep("quality.suppression.delete", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["suppressionId"] = regel })).Status);
    }

    [Fact]
    public async Task Onderdrukking_VoorEenSerie_VerbergtOokEenAnderBestandVanDieSerie_MaarNietVanEenAndere()
    {
        var serie = Guid.NewGuid();
        var a = Maak("a.mkv", serie);
        var b = Maak("b.mkv", serie);
        var c = Maak("c.mkv", Guid.NewGuid());
        var vondst = await GeverifieerdeBevinding(a);
        await GeverifieerdeBevinding(b);
        await GeverifieerdeBevinding(c);

        Assert.Equal(200, (await Feedback(vondst, "onterecht", "serie", (string)vondst["etag"]!)).Status);

        Assert.Empty((await _h.Roep("quality.item", pad: new() { ["itemId"] = a.Id.ToString("N") })).Json!["findings"]!.AsArray());
        Assert.Empty((await _h.Roep("quality.item", pad: new() { ["itemId"] = b.Id.ToString("N") })).Json!["findings"]!.AsArray());
        Assert.Single((await _h.Roep("quality.item", pad: new() { ["itemId"] = c.Id.ToString("N") })).Json!["findings"]!.AsArray());
    }

    [Fact]
    public async Task Feedback_SerieZonderSerie_Geeft422()
    {
        var vondst = await GeverifieerdeBevinding(Maak());

        Assert.Equal(422, (await Feedback(vondst, "onterecht", "serie", (string)vondst["etag"]!)).Status);
    }

    [Fact]
    public async Task Q9_MaaktEnLijstEenOnderdrukking_ZonderAuteur()
    {
        var item = Maak();
        await GeverifieerdeBevinding(item);
        var body = $"{{\"scope\":{{\"kind\":\"bibliotheek\",\"id\":\"{_bib:N}\"}},\"detector\":\"truncated\",\"params\":{{}}}}";

        var gemaakt = await _h.Roep("quality.suppression.create", body, ["Idempotency-Key: " + Guid.NewGuid()]);
        var lijst = await _h.Roep("quality.suppressions");

        Assert.Equal(201, gemaakt.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityRegel", gemaakt.Json));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityRegels", lijst.Json));
        Assert.DoesNotContain("gebruiker", lijst.Json!.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty((await _h.Roep("quality.findings", query: "type=truncated")).Json!["items"]!.AsArray());
        var onbekend = body.Replace("truncated", "bestaat_niet", StringComparison.Ordinal);
        Assert.Equal(422, (await _h.Roep("quality.suppression.create", onbekend, ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        var metParams = body.Replace("\"params\":{}", "\"params\":{\"drempel\":1}", StringComparison.Ordinal);
        Assert.Equal(422, (await _h.Roep("quality.suppression.create", metParams, ["Idempotency-Key: " + Guid.NewGuid()])).Status); // params worden niet toegepast, dus niet stil aannemen
    }

    [Fact]
    public async Task Q9_VoorEenUitgeslotenBibliotheek_WordtGeweigerd()
    {
        var body = $"{{\"scope\":{{\"kind\":\"bibliotheek\",\"id\":\"{Guid.NewGuid():N}\"}},\"detector\":\"truncated\"}}";

        var antwoord = await _h.Roep("quality.suppression.create", body, ["Idempotency-Key: " + Guid.NewGuid()]);

        Assert.Equal(403, antwoord.Status);
        Assert.Equal("library_excluded", antwoord.Reden);
    }

    [Fact]
    public async Task Q5b_Miniaturen_Geven501_EnVoorEenUitgeslotenBibliotheek403()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var pad = new Dictionary<string, string> { ["findingId"] = (string)vondst["finding_id"]! };

        var uit = await _h.Roep("quality.thumbnails", "{\"count\":2}", ["Idempotency-Key: " + Guid.NewGuid()], pad);

        Assert.Equal(501, uit.Status);
        Assert.Equal("capability_unavailable", uit.Code);

        _bron.Items.Clear(); // de bibliotheek valt buiten BG-24 (bijvoorbeeld home video's)
        var geweigerd = await _h.Roep("quality.thumbnails", "{\"count\":2}", ["Idempotency-Key: " + Guid.NewGuid()], pad);
        Assert.Equal(403, geweigerd.Status);
        Assert.Equal("library_excluded", geweigerd.Reden);
    }

    [Fact]
    public async Task Q8_MeldEenProbleem_Geeft501_ZolangUserReportsUitStaat()
    {
        var item = Maak();

        var antwoord = await _h.Roep("quality.report", "{\"kind\":\"beeld_hapert\",\"position_s\":12}", ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });

        Assert.Equal(501, antwoord.Status);
        Assert.Equal("capability_unavailable", antwoord.Code);
    }

    [Fact]
    public async Task LagePrecisie_NaTwintigLabels_VerlaagtDeDetector_EnDeBeheerderZetHemTerug()
    {
        var module = _h.Dienst<QualityModule>();
        var vondsten = new List<JsonObject>();
        for (var i = 0; i < 21; i++)
        {
            vondsten.Add(await GeverifieerdeBevinding(Maak($"f{i}.mkv")));
        }

        for (var i = 0; i < 19; i++)
        {
            var oordeel = i < 5 ? "bevestigd" : "onterecht";
            module.Beoordeel(Guid.Parse((string)vondsten[i]["finding_id"]!), oordeel, "bestand", (string)vondsten[i]["item_id"]!, Guid.NewGuid(), _h.Klok.Nu);
        }

        var vroeg = Maak("vroeg.mkv"); // vóór de verlaging, nog zonder tweede run: blijft staan en krijgt zijn ernst terug
        await Scan(vroeg);
        Klaar(Neem(), "afgekapt-70pct");
        Neem();
        var voor = Assert.Single((await _h.Roep("quality.detectors")).Json!["items"]!.AsArray())!;
        Assert.False(voor["lowered"]!.GetValue<bool>()); // 19 labels: nog geen oordeel

        module.Beoordeel(Guid.Parse((string)vondsten[19]["finding_id"]!), "onterecht", "bestand", (string)vondsten[19]["item_id"]!, Guid.NewGuid(), _h.Klok.Nu);

        var na = Assert.Single((await _h.Roep("quality.detectors")).Json!["items"]!.AsArray())!;
        Assert.True(na["lowered"]!.GetValue<bool>());
        Assert.Equal(0.25, na["precision"]!.GetValue<double>());
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        var nieuw = Maak("nieuw.mkv");
        await Scan(nieuw);
        Klaar(Neem(), "afgekapt-70pct");
        var aanwijzing = await Vondst(nieuw);
        Assert.Equal(("aanwijzing", "hoog"), ((string)aanwijzing["severity"]!, (string)aanwijzing["severity_original"]!));
        Assert.False(_h.Dienst<BatchWachtrij>().ProbeerNeem(out _)); // een verlaagde detector vraagt geen verificatie meer
        var ongelabeld = vondsten[20]; // in twee runs gereproduceerd, nog zonder label: zakte mee
        Assert.Equal("aanwijzing", (string)(await Vondst(Item(ongelabeld)))["severity"]!);

        var terug = await _h.Roep("quality.detector.reset", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["detector"] = "truncated" });

        Assert.Equal(200, terug.Status);
        Assert.Equal("hoog", (string)(await Vondst(Item(ongelabeld)))["severity"]!); // wel geverifieerd, dus terug
        Assert.Equal("hoog", (string)(await Vondst(vroeg))["severity"]!); // van vóór de verlaging: niet verwijderd, ernst terug
        Assert.True(module.Dekking(vroeg.Id)["level1_5"]!.GetValue<bool>());
        // Wat tijdens de verlaging zonder tweede run binnenkwam wordt niet zomaar hoog: het verdwijnt en komt bij de nieuwe scan opnieuw, met verificatie.
        Assert.DoesNotContain((await _h.Roep("quality.item", pad: new() { ["itemId"] = nieuw.Id.ToString("N") })).Json!["findings"]!.AsArray(), b => (string)b!["type"]! == "truncated");
        Assert.False(module.Dekking(nieuw.Id)["level1_5"]!.GetValue<bool>()); // alleen de dekking van niveau 1 en 1,5 verviel
        await Scan(nieuw);
        Klaar(Neem(), "afgekapt-70pct");
        Assert.Equal(QualityModule.VerifyJob, Neem().JobType);
        Assert.Equal(404, (await _h.Roep("quality.detector.reset", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["detector"] = "truncated" })).Status);
    }

    private KwaliteitItem Item(JsonObject vondst) => _bron.Items.First(i => i.Id.ToString("N") == (string)vondst["item_id"]!);

    [Fact]
    public async Task EenBevindingDieTijdensDeVerlagingNietReproduceerbaarWerd_BlijftEenAanwijzing()
    {
        var module = _h.Dienst<QualityModule>();
        var vondsten = new List<JsonObject>();
        for (var i = 0; i < 20; i++)
        {
            vondsten.Add(await GeverifieerdeBevinding(Maak($"n{i}.mkv")));
        }

        var item = Maak("loopt.mkv");
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct"); // eerste run: hoog, verificatie loopt
        for (var i = 0; i < 20; i++)
        {
            module.Beoordeel(Guid.Parse((string)vondsten[i]["finding_id"]!), i < 5 ? "bevestigd" : "onterecht", "bestand", (string)vondsten[i]["item_id"]!, Guid.NewGuid(), _h.Klok.Nu);
        }

        var tweede = Neem(); // de tweede run vindt niets terug (zelfde bestand, dus dezelfde vingerafdruk): not_reproducible, terwijl de detector verlaagd is
        var sha = (string)Fixture("afgekapt-70pct")["vingerafdruk"]!["sha256"]!;
        _h.Dienst<BatchWachtrij>().MeldAfgerond(tweede, VoorMet(tweede, "referentie", j => j.Replace((string)Fixture("referentie")["vingerafdruk"]!["sha256"]!, sha, StringComparison.Ordinal)), null);

        await _h.Roep("quality.detector.reset", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["detector"] = "truncated" });

        var vondst = (await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First();
        Assert.Equal("aanwijzing", (string)vondst["severity"]!);
        Assert.Equal("not_reproducible", (string)vondst["reason_code"]!);
    }

    [Fact]
    public void Schoon_HaaltElkPadElkeBestandsnaamEnElkeUrlWeg()
    {
        string[] invoer =
        [
            "Error opening input file '/srv/Mijn Films/Geheime Titel.mkv': Invalid data",
            "x /Geheime Titel.mkv: Invalid data",
            "/film.mkv",
            "Movies/Geheime Titel (2020)/x.mkv",
            "Geheime Titel (2020).mkv",
            "geheim.mkv",
            "[mov] cannot open Geheime Titel (2020).mp4: No such file",
            @"C:\Users\Jan\Video's\geheim.mkv",
            @"\\nas\share\Geheime Titel (2019).mkv",
            "http://nas.local/Mijn Films/geheim.mkv",
            "subtitle Geheime Titel.nl.srt failed",
        ];

        foreach (var regel in invoer)
        {
            var schoon = Detectie.Schoon(regel);
            foreach (var woord in new[] { "Geheime", "geheim", "Mijn", "Films", "film", "Jan", "nas", "srv", "http", ".mkv", ".mp4", ".srt", "Titel" })
            {
                Assert.False(schoon.Contains(woord, StringComparison.OrdinalIgnoreCase), $"'{regel}' werd '{schoon}' en bevat nog '{woord}'");
            }
        }

        Assert.Equal("[mov] moov atom not found in <media>", Detectie.Schoon("[mov] moov atom not found in /media/films/Film (2020)/film.mkv"));
        Assert.Equal("[matroska,webm @ 0x55f1269cd0c0] File ended prematurely", Detectie.Schoon("[matroska,webm @ 0x55f1269cd0c0] File ended prematurely"));
    }

    [Fact]
    public async Task Bewijs_Metingen_Outbox_EnExport_BevattenGeenPadEnGeenTitel_OokAlNoemtDeWerkerHetPad()
    {
        var module = _h.Dienst<QualityModule>();
        var item = Maak("Geheime Titel (2019).mkv");
        await Scan(item);
        var eerste = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(eerste, VoorMet(eerste, "beschadigd-midden", MetPad), null);
        var verificatie = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(verificatie, VoorMet(verificatie, "beschadigd-midden", MetPad), null);
        var vondst = (await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["findings"]!.AsArray().Select(b => b!.AsObject()).First(b => (string)b["type"]! == "decode_error");
        await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!);

        var q5 = await _h.Roep("quality.evidence", pad: new() { ["evidenceId"] = (string)vondst["evidence_id"]! });
        var q3 = await _h.Roep("quality.findings", query: "type=decode_error&include_suppressed=true");
        var q4 = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        var events = string.Concat(_h.Dienst<JlOutbox>().Lees(0, 100).Events.Select(e => e.ToJsonString()));
        var export = module.Exporteer().ToJsonString();

        Assert.Contains("error while decoding", q5.Json!.ToJsonString(), StringComparison.Ordinal); // het bewijs is er wel
        foreach (var (naam, tekst) in new[] { ("q2", vondst.ToJsonString()), ("q3", q3.Json!.ToJsonString()), ("q4", q4.Json!.ToJsonString()), ("q5", q5.Json.ToJsonString()), ("outbox", events), ("export", export) })
        {
            foreach (var woord in new[] { "Geheime", "Mijn Films", "/srv", ".mkv" })
            {
                Assert.False(tekst.Contains(woord, StringComparison.Ordinal), $"{naam} bevat '{woord}'");
            }
        }
    }


    [Fact]
    public async Task PrecisieBlijftBoven08_ZakkenDeBevindingenNiet()
    {
        var module = _h.Dienst<QualityModule>();
        for (var i = 0; i < 20; i++)
        {
            var v = await GeverifieerdeBevinding(Maak($"g{i}.mkv"));
            module.Beoordeel(Guid.Parse((string)v["finding_id"]!), i < 17 ? "bevestigd" : "onterecht", "bestand", (string)v["item_id"]!, Guid.NewGuid(), _h.Klok.Nu);
        }

        var detector = Assert.Single((await _h.Roep("quality.detectors")).Json!["items"]!.AsArray())!;
        Assert.False(detector["lowered"]!.GetValue<bool>());
        Assert.Equal(0.85, detector["precision"]!.GetValue<double>());
    }

    [Fact]
    public async Task SchoneBestanden_BlijvenNa_Feedback_ZonderHogeOfMiddelBevindingen()
    {
        var kwaad = Maak("kwaad.mkv");
        var vondst = await GeverifieerdeBevinding(kwaad);
        await Feedback(vondst, "bevestigd", "bestand", (string)vondst["etag"]!);
        var schoon = Maak("schoon.mkv");

        await Scan(schoon);
        Klaar(Neem(), "referentie");

        var q3 = (await _h.Roep("quality.findings", query: "severity=hoog")).Json!["items"]!.AsArray();
        Assert.DoesNotContain(q3, b => (string)b!["item_id"]! == schoon.Id.ToString("N"));
        Assert.DoesNotContain((await _h.Roep("quality.item", pad: new() { ["itemId"] = schoon.Id.ToString("N") })).Json!["findings"]!.AsArray(), b => (string)b!["severity"]! is "hoog" or "middel");
    }

    [Fact]
    public async Task Q12_ExportEnImport_NemenDeOnderdrukkingsregelsMee_ZonderAuteur()
    {
        var module = _h.Dienst<QualityModule>();
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var antwoord = await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!);
        var regel = Guid.Parse((string)antwoord.Json!["suppression_id"]!);
        var export = module.Exporteer();
        Assert.Single(export["regels"]!.AsArray());
        Assert.DoesNotContain("gebruiker", export["regels"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.True(module.VerwijderRegel(regel));

        var voorbeeld = module.ImporteerVoorbeeld((JsonObject)export.DeepClone(), "beheerder", DateTimeOffset.UtcNow);
        Assert.Empty((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray()); // het voorbeeld wijzigt niets
        var klaar = module.Importeer((string)voorbeeld["preview_hash"]!, "beheerder", DateTimeOffset.UtcNow);

        Assert.True(klaar["applied"]!.GetValue<bool>());
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task Accountverwijdering_PseudonimiseertDeAuteursVanFeedbackEnRegels()
    {
        var module = _h.Dienst<QualityModule>();
        var vondst = await GeverifieerdeBevinding(Maak());
        var beheerder = Guid.NewGuid();
        module.Beoordeel(Guid.Parse((string)vondst["finding_id"]!), "onterecht", "bestand", (string)vondst["item_id"]!, beheerder, DateTimeOffset.UtcNow);
        Assert.Equal(2, module.TelGebruiker(beheerder)); // de feedback en de regel

        module.VerwijderGebruiker(beheerder);

        Assert.Equal(0, module.TelGebruiker(beheerder));
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray()); // de regel blijft
    }

    [Fact]
    public async Task EenLeesfoutInDeTweedeRun_WordtStorageReadError_EnDeOorspronkelijkeBevindingBlijftHoog()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        var verificatie = Neem();

        _h.Dienst<BatchWachtrij>().MeldAfgerond(verificatie, VoorMet(verificatie, "afgekapt-70pct", j => j.Replace("[matroska,webm @ 0x5b6b386c2fc0] [error] File ended prematurely", "[matroska,webm @ 0x5b6b386c2fc0] [error] Input/output error", StringComparison.Ordinal)), null);

        var fout = Assert.Single((await _h.Roep("quality.findings", query: "type=storage_read_error")).Json!["items"]!.AsArray())!;
        Assert.Equal("hoog", (string)fout["severity"]!);
        var oorspronkelijk = await Vondst(item);
        Assert.Equal("hoog", (string)oorspronkelijk["severity"]!);
        Assert.NotEqual("not_reproducible", (string?)oorspronkelijk["reason_code"]);
        Assert.Equal(0, _h.Dienst<QualityDienst>().VerificatieOpen);
    }

    [Fact]
    public async Task NieuweBevindingenOpEenBestandMetEenLopendeVerificatie_KrijgenDaarnaAlsnog_EenEigenVerificatie()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct"); // de verificatie van de eerste bevinding staat in de rij
        await Scan(item);
        BatchTaak? lopend = null;
        for (var i = 0; i < 2; i++)
        {
            var taak = Neem();
            if (taak.JobType == QualityModule.VerifyJob)
            {
                lopend = taak;
            }
            else
            {
                Klaar(taak, "beschadigd-midden"); // een tweede run op hetzelfde bestand levert nieuwe bevindingen terwijl de verificatie nog loopt
            }
        }

        Assert.NotNull(lopend);
        Klaar(lopend, "afgekapt-70pct");

        Assert.Equal(QualityModule.VerifyJob, Neem().JobType);
        Assert.Equal(1, _h.Dienst<QualityDienst>().VerificatieOpen);
    }

    [Fact]
    public async Task EenVerifyTaakVoorEenItemDatNietMeerBestaat_LaatGeenMarkeringAchter()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        Assert.Equal(1, _h.Dienst<QualityDienst>().VerificatieOpen);
        var verificatie = Neem();
        _bron.Items.Clear();

        _h.Dienst<BatchWachtrij>().MeldAfgerond(verificatie, null, null);

        Assert.Equal(0, _h.Dienst<QualityDienst>().VerificatieOpen);
    }

    [Fact]
    public async Task OnterechtDatBevestigdWordt_VerwijdertDeOnderdrukkingsregel()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var onterecht = await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!);
        Assert.Equal(200, onterecht.Status);
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        var etag = (string)onterecht.Json!["etag"]!;

        Assert.Equal(200, (await Feedback(vondst, "bevestigd", "bestand", etag)).Status);

        Assert.Empty((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        Assert.Single((await _h.Roep("quality.findings", query: "type=truncated")).Json!["items"]!.AsArray()); // weer zichtbaar
    }

    [Fact]
    public async Task Gebeurtenissen_DragenAlleenOndoorzichtigeVerwijzingen_ZonderRuweGuidOfNotitie()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var antwoord = await _h.Roep("quality.feedback", "{\"verdict\":\"onterecht\",\"scope\":\"bestand\",\"note\":\"geheime notitie\"}", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + (string)vondst["etag"]!], new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal(200, antwoord.Status);
        var regel = Guid.Parse((string)antwoord.Json!["suppression_id"]!);
        await _h.Roep("quality.suppression.delete", null, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["suppressionId"] = regel.ToString() });

        var events = _h.Dienst<JlOutbox>().Lees(0, 100).Events.Where(e => ((string)e["entity"]!["type"]!).StartsWith("quality_finding", StringComparison.Ordinal) || ((string)e["entity"]!["type"]!).StartsWith("quality_suppression", StringComparison.Ordinal)).ToList();

        Assert.Equal(4, events.Count); // detected (na verificatie), dismissed, suppression created, suppression deleted
        foreach (var e in events)
        {
            Assert.Matches("^o_[0-9a-f]{32}$", (string)e["entity"]!["id"]!);
            foreach (var (_, waarde) in e["payload"]!.AsObject().Where(p => p.Key.EndsWith("_ref", StringComparison.Ordinal)))
            {
                Assert.Matches("^o_[0-9a-f]{32}$", (string)waarde!);
            }

            var tekst = e["payload"]!.ToJsonString() + e["entity"]!.ToJsonString();
            Assert.DoesNotMatch("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", tekst);
            Assert.DoesNotContain("notitie", tekst, StringComparison.Ordinal);
            Assert.DoesNotContain((string)vondst["finding_id"]!, tekst, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task OnterechtVoorEenSerie_BlijftNaEenHerscanVerborgen_EnSchoneBestandenBlijvenZonderHogeOfMiddelBevindingen()
    {
        var serie = Guid.NewGuid();
        var kwaad = Maak("a.mkv", serie);
        var schoneSerieAfl = Maak("b.mkv", serie);
        var schoon = new[] { Maak("s1.mkv"), Maak("s2.mkv"), Maak("s3.mkv") };
        var vondst = await GeverifieerdeBevinding(kwaad);
        Assert.Equal(200, (await Feedback(vondst, "onterecht", "serie", (string)vondst["etag"]!)).Status);

        foreach (var f in schoon.Append(schoneSerieAfl))
        {
            await Scan(f);
            Klaar(Neem(), "referentie");
        }

        await Scan(kwaad); // een herscan na het oordeel: dezelfde bevinding komt terug, maar blijft onderdrukt
        Klaar(Neem(), "afgekapt-70pct");

        Assert.Empty((await _h.Roep("quality.findings", query: "type=truncated")).Json!["items"]!.AsArray());
        Assert.Empty((await _h.Roep("quality.findings", query: "severity=hoog")).Json!["items"]!.AsArray());
        Assert.Empty((await _h.Roep("quality.findings", query: "severity=middel")).Json!["items"]!.AsArray());
        foreach (var f in schoon.Append(schoneSerieAfl))
        {
            Assert.DoesNotContain((await _h.Roep("quality.item", pad: new() { ["itemId"] = f.Id.ToString("N") })).Json!["findings"]!.AsArray(), b => (string)b!["severity"]! is "hoog" or "middel");
        }
    }

    [Fact]
    public async Task EenVerifyTaakDieInDeRijWacht_BlijftNaLangerDanDeTtlGeverifieerd()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        var dienst = _h.Dienst<QualityDienst>();

        _h.Klok.Nu = _h.Klok.Nu.AddHours(2); // de taak wacht in de rij (nachtvenster, last): de TTL telt dan niet
        dienst.Verwerk();
        Assert.Equal(1, dienst.VerificatieOpen);
        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(QualityModule.VerifyJob, item.Pad));

        var verificatie = Neem();
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(10); // de TTL telt pas vanaf het moment dat de taak uit de rij is
        dienst.Verwerk();
        Assert.Equal(1, dienst.VerificatieOpen);
        Klaar(verificatie, "afgekapt-70pct");

        Assert.Equal(0, dienst.VerificatieOpen);
        Assert.Equal("hoog", (string)(await Vondst(item))["severity"]!);
    }

    [Fact]
    public async Task EenVerificatieDieVroegEindigt_ZetDeLaterBevindingenOpnieuwInDeRij()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        await Scan(item);
        BatchTaak? lopend = null;
        for (var i = 0; i < 2; i++)
        {
            var taak = Neem();
            if (taak.JobType == QualityModule.VerifyJob)
            {
                lopend = taak;
            }
            else
            {
                Klaar(taak, "beschadigd-midden");
            }
        }

        _h.Dienst<BatchWachtrij>().MeldAfgerond(lopend!, null, "media_read_failed"); // de tweede run strandt op een leesfout

        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(QualityModule.VerifyJob, item.Pad));
        Assert.Equal(1, _h.Dienst<QualityDienst>().VerificatieOpen);
    }

    private int Gebeurtenissen(string op) => _h.Dienst<JlOutbox>().Lees(0, 100).Events.Count(e => (string)e["entity"]!["type"]! == "quality_suppression" && (string?)e["payload"]!["op"] == op);

    [Fact]
    public async Task OnterechtIntrekken_VerwijdertDeRegelPasBijHetLaatsteLabel_EnMeldtDeleted()
    {
        var serie = Guid.NewGuid();
        var a = Maak("a.mkv", serie);
        var b = Maak("b.mkv", serie);
        var va = await GeverifieerdeBevinding(a);
        var vb = await GeverifieerdeBevinding(b);
        var ea = (string)(await Feedback(va, "onterecht", "serie", (string)va["etag"]!)).Json!["etag"]!;
        var eb = (string)(await Feedback(vb, "onterecht", "serie", (string)vb["etag"]!)).Json!["etag"]!;
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());

        var terugA = await Feedback(va, "bevestigd", "serie", ea);

        Assert.Equal(200, terugA.Status);
        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray()); // b is nog onterecht
        Assert.Equal(0, Gebeurtenissen("deleted"));
        Assert.Equal(200, (await Feedback(vb, "bevestigd", "serie", eb)).Status);
        Assert.Empty((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        Assert.Equal(1, Gebeurtenissen("deleted"));
    }

    [Fact]
    public async Task OnterechtIntrekken_LaatEenRegelUitQ9StaanEnMeldtNiets()
    {
        var item = Maak();
        var vondst = await GeverifieerdeBevinding(item);
        var body = $"{{\"scope\":{{\"kind\":\"bestand\",\"id\":\"{item.Id:N}\"}},\"detector\":\"truncated\",\"params\":{{}}}}";
        Assert.Equal(201, (await _h.Roep("quality.suppression.create", body, ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        var etag = (string)(await Feedback(vondst, "onterecht", "bestand", (string)vondst["etag"]!)).Json!["etag"]!;

        Assert.Equal(200, (await Feedback(vondst, "bevestigd", "bestand", etag)).Status);

        Assert.Single((await _h.Roep("quality.suppressions")).Json!["items"]!.AsArray());
        Assert.Equal(0, Gebeurtenissen("deleted"));
    }

    [Fact]
    public void Schoon_LaatBekendeFfmpegWoordenMetEenSlashStaan_EnWistNogsteedsHetPad()
    {
        Assert.Equal("Read error at pos. 1234 (0x4d2): Input/output error", Detectie.Schoon("Read error at pos. 1234 (0x4d2): Input/output error"));
        Assert.Equal("[aac] pts N/A, frame size 1024", Detectie.Schoon("[aac] pts N/A, frame size 1024"));
        Assert.Equal("<media>", Detectie.Schoon("/srv/Mijn Films/Geheime Titel.mkv: Input/output error"));
    }
}
