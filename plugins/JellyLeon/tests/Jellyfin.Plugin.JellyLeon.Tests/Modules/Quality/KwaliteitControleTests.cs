using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-11 (B03-051): triggers, planning, verwerking van de werkeruitkomst en de routes Q2, Q3, Q4 en Q7 van Quality, met een
/// nagebouwde bibliotheekbron en opgenomen werkeruitvoer. Geen proces, geen mediabestand wordt geopend.
/// </summary>
public sealed class KwaliteitControleTests : IDisposable
{
    private readonly Harnas _h;
    private readonly NepBron _bron = new();
    private readonly string _map;
    private readonly Guid _bib = Guid.NewGuid();
    private Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst _mount = Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst.AlleenLezen;

    public KwaliteitControleTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IKwaliteitBron>(_bron));
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        _h.Media.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityModule>().Mount = _ => _mount; // niet afhankelijk van een beschrijfbare /tmp
        _bron.Mappen.Add(_map);
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        // Zoals de host: de dienst volgt de bibliotheek en de uitkomsten van de planner.
        _h.Dienst<QualityDienst>().StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose() => _h.Dispose();

    private static JsonObject Fixture(string naam) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", naam + ".json")))!.AsObject();

    // De werker meldt de echte grootte van het bestand; de opgenomen uitvoer komt van een ander (groter) bestand.
    private static JsonObject Voor(BatchTaak taak, string naam)
    {
        var f = Fixture(naam);
        f["vingerafdruk"]!["grootte"] = new FileInfo(taak.Bron).Length;
        return f;
    }

    private KwaliteitItem Maak(string naam = "film.mkv", params KwaliteitSpoor[] sporen)
    {
        var pad = Path.Combine(_map, naam);
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, sporen.Length > 0 ? sporen : [new("video", "h264", "eng"), new("audio", "ac3", "eng")]);
        _bron.Items.Add(item);
        return item;
    }

    private Task<Antwoord> Scan(KwaliteitItem item, string? body = "{\"level\":\"1.5\",\"reason\":\"handmatig\"}") =>
        _h.Roep("quality.scan", body, ["Idempotency-Key: " + Guid.NewGuid()], new() { ["itemId"] = item.Id.ToString("N") });

    private BatchTaak Neem()
    {
        Assert.True(_h.Dienst<BatchWachtrij>().ProbeerNeem(out var taak));
        return taak!;
    }

    private void Klaar(BatchTaak taak, string fixture) => _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, Voor(taak, fixture), null);

    private async Task<JsonArray> Bevindingen(KwaliteitItem item)
    {
        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        Assert.Equal(200, q2.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityItem", q2.Json));
        return q2.Json!["findings"]!.AsArray();
    }

    [Fact]
    public async Task Q7_PlantEenSteekproef_EnDeUitkomstStaatInQ2Q3Q4()
    {
        var item = Maak();

        var antwoord = await Scan(item);
        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityScanTaak", antwoord.Json));
        var taak = Neem();
        Assert.Equal((QualityModule.SampleJob, item.Pad), (taak.JobType, taak.Bron));
        Klaar(taak, "afgekapt-70pct");

        var lijst = await Bevindingen(item);
        var vondst = Assert.Single(lijst, b => (string)b!["type"]! == "truncated")!;
        Assert.Equal(("hoog", "open"), ((string)vondst["severity"]!, (string)vondst["status"]!));
        var q3 = await _h.Roep("quality.findings", query: "severity=hoog&type=truncated");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityBevindingen", q3.Json));
        Assert.Single(q3.Json!["items"]!.AsArray());
        var q4 = await _h.Roep("quality.finding", pad: new() { ["findingId"] = (string)vondst["finding_id"]! });
        Assert.Equal(200, q4.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityFinding", q4.Json));
        Assert.True(q4.Kop.ContainsKey("ETag"));
        Assert.Equal(404, (await _h.Roep("quality.finding", pad: new() { ["findingId"] = Guid.NewGuid().ToString() })).Status);
    }

    [Fact]
    public async Task HogeBevinding_VraagtEenTweedeRun_EnWordtGeverifieerd()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");

        var verificatie = Neem();
        Assert.Equal(QualityModule.VerifyJob, verificatie.JobType);
        Klaar(verificatie, "afgekapt-70pct");

        var vondst = Assert.Single(await Bevindingen(item), b => (string)b!["type"]! == "truncated")!;
        Assert.Equal("geverifieerd", (string)vondst["status"]!);
        Assert.Equal((true, 2L), (vondst["verification"]!["reproduced"]!.GetValue<bool>(), vondst["verification"]!["runs"]!.GetValue<long>()));
    }

    [Fact]
    public async Task NietReproduceerbareBevinding_WordtEenAanwijzingMetReden()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");

        var tweede = Neem();
        var f = Voor(tweede, "referentie");
        f["vingerafdruk"]!["sha256"] = Fixture("afgekapt-70pct")["vingerafdruk"]!["sha256"]!.DeepClone();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(tweede, f, null);

        var vondst = Assert.Single(await Bevindingen(item), b => (string)b!["severity"]! == "aanwijzing")!;
        Assert.Equal(("truncated", "not_reproducible"), ((string)vondst["type"]!, (string)vondst["reason_code"]!));
        Assert.False(vondst["verification"]!["reproduced"]!.GetValue<bool>());
    }

    [Fact]
    public async Task GezondBestand_GeeftGeenHoogOfMiddel_EnGeenVerificatie()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "referentie");

        Assert.DoesNotContain(await Bevindingen(item), b => (string)b!["severity"]! is "hoog" or "middel");
        Assert.False(_h.Dienst<BatchWachtrij>().ProbeerNeem(out _));
    }

    [Fact]
    public async Task BestandVerdwijntTijdensDeControle_GeeftOnbekend_ZonderCrash()
    {
        var item = Maak();
        await Scan(item);
        var taak = Neem();
        File.Delete(item.Pad);

        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, null, "not_found");

        var vondst = Assert.Single(await Bevindingen(item))!;
        Assert.Equal(("onbekend", "file_vanished", "not_checkable"), ((string)vondst["severity"]!, (string)vondst["reason_code"]!, (string)vondst["type"]!));
        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        Assert.False(q2.Json!["coverage"]!["level1_5"]!.GetValue<bool>());
    }

    [Fact]
    public async Task EenSteekproef_KrijgtNooitHetLabelVolledig()
    {
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "referentie");

        var q2 = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });

        var label = (string)q2.Json!["coverage"]!["label"]!;
        Assert.Equal("steekproef, geen volledige controle", label);
        Assert.DoesNotContain("volledig gecontroleerd", q2.Json.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        Assert.False(q2.Json["coverage"]!["level2"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Q7_AlsGewoneGebruiker_Geeft403_EnPlantNiets()
    {
        var item = Maak();
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);

        foreach (var route in new[] { "quality.item", "quality.findings", "quality.finding", "quality.scan" })
        {
            var antwoord = route == "quality.scan"
                ? await Scan(item)
                : await _h.Roep(route, pad: new() { ["itemId"] = item.Id.ToString("N"), ["findingId"] = Guid.NewGuid().ToString() });
            Assert.Equal(403, antwoord.Status);
        }

        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
    }

    [Fact]
    public async Task Q7_FoutpadenKrijgenHunCodes()
    {
        var item = Maak();

        Assert.Equal(202, (await Scan(item)).Status);
        var dubbel = await Scan(item);
        Assert.Equal((409, "scan_already_queued"), (dubbel.Status, dubbel.Reden));
        Assert.Equal(422, (await Scan(item, "{\"level\":\"7\"}")).Status);
        Assert.Equal(422, (await Scan(item, "{\"level\":\"1\",\"reason\":\"altijd\"}")).Status);
        Assert.Equal(202, (await Scan(item, "{\"level\":\"2\"}")).Status); // S-G3-12: niveau 2 op verzoek
        Assert.Equal((409, "scan_already_queued"), ((await Scan(item, "{\"level\":\"2\"}")).Status, (await Scan(item, "{\"level\":\"2\"}")).Reden));
        Assert.Equal(501, (await Scan(item, "{\"level\":\"3\"}")).Status);
        var onbekend = new KwaliteitItem(Guid.NewGuid(), _bib, "/x", []);
        Assert.Equal(404, (await Scan(onbekend)).Status);
        Assert.Equal(404, (await _h.Roep("quality.item", pad: new() { ["itemId"] = onbekend.Id.ToString("N") })).Status);
    }

    [Fact]
    public async Task Q7_Na50AanvragenInEenUur_Geeft429()
    {
        for (var i = 0; i < QualityModule.AanvraagLimiet; i++)
        {
            Assert.Equal(202, (await Scan(Maak("f" + i + ".mkv"))).Status);
        }

        var teveel = await Scan(Maak("extra.mkv"));
        Assert.Equal(429, teveel.Status);
        Assert.True(teveel.Kop.ContainsKey("Retry-After"));
        _h.Klok.Nu = _h.Klok.Nu.AddHours(1).AddSeconds(1);
        Assert.Equal(202, (await Scan(_bron.Items[^1])).Status);
    }

    [Fact]
    public async Task Q7_Niveau0LooptDirectEnVindtOntbrekendeAudio()
    {
        var item = Maak("stom.mkv", new KwaliteitSpoor("video", "h264", "eng"));

        var antwoord = await Scan(item, "{\"level\":\"0\"}");

        Assert.Equal(202, antwoord.Status);
        var vondst = Assert.Single(await Bevindingen(item))!;
        Assert.Equal(("no_audio_track", "hoog"), ((string)vondst["type"]!, (string)vondst["severity"]!));
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
    }

    [Fact]
    public async Task TriggerToegevoegd_PlantNiveau0EnEenSteekproef_GebundeldPerTik()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();
        File.SetLastWriteTimeUtc(item.Pad, _h.Klok.Nu.UtcDateTime.AddDays(-3)); // geen nieuw bestand: geen niveau 2 (BG-23)

        _bron.Meld(item.Id, KwaliteitGebeurtenis.Toegevoegd);
        _bron.Meld(item.Id, KwaliteitGebeurtenis.Toegevoegd);
        dienst.Verwerk();

        Assert.Equal(1, _h.Dienst<BatchWachtrij>().Aantal);
        Assert.Equal(QualityModule.SampleJob, Neem().JobType);
        Assert.True((await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["coverage"]!["level0"]!.GetValue<bool>());
        await dienst.StopAsync(CancellationToken.None);
        Assert.Equal(0, _bron.Abonnees);
    }

    [Fact]
    public async Task TriggerGewijzigd_PlantAlleenAlsHetBestandNogNietGecontroleerdIs()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "referentie");

        _bron.Meld(item.Id, KwaliteitGebeurtenis.Gewijzigd);
        dienst.Verwerk();
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);

        File.WriteAllBytes(item.Pad, [1, 2, 3, 4, 5, 6]);
        _bron.Meld(item.Id, KwaliteitGebeurtenis.Gewijzigd);
        dienst.Verwerk();
        Assert.Equal(1, _h.Dienst<BatchWachtrij>().Aantal);
    }

    [Fact]
    public async Task TriggerVerwijderd_LaatBevindingenVervallen()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");

        _bron.Meld(item.Id, KwaliteitGebeurtenis.Verwijderd);

        Assert.All(await Bevindingen(item), b => Assert.Equal("vervallen", (string)b!["status"]!));
    }

    [Fact]
    public async Task NaDeBibliotheekscan_KrijgtElkItemNiveau0_EnWordtDeRijGevuld()
    {
        var item = Maak();
        var taak = _h.Diensten.GetServices<MediaBrowser.Controller.Library.ILibraryPostScanTask>().OfType<KwaliteitNaScan>().Single();

        await taak.Run(new Progress<double>(), CancellationToken.None);

        Assert.True((await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["coverage"]!["level0"]!.GetValue<bool>());
    }

    [Fact]
    public async Task MediaGuardVervanging_LaatOudeBevindingenVervallen_EnPlantMetPrioriteit()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();
        await Scan(item);
        Klaar(Neem(), "afgekapt-70pct");
        _h.Dienst<BatchWachtrij>().ProbeerNeem(out _);

        dienst.VerwerkVervangen(Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MediaGuardClient.BestandSleutel(item.Pad));

        Assert.Contains(await Bevindingen(item), b => (string)b!["status"]! == "vervallen");
        var taak = Neem();
        Assert.Equal((QualityModule.SampleJob, QualityDienst.PrioriteitVervangen), (taak.JobType, taak.Prioriteit));
        taak = Neem(); // S-G3-12: een door MediaGuard vervangen bestand krijgt ook de volledige controle (geen vrijgavecontrole bekend)
        Assert.Equal((QualityModule.FullJob, QualityDienst.PrioriteitVervangen, 0.0), (taak.JobType, taak.Prioriteit, taak.Van));
    }

    [Fact]
    public void MediaGuardVrijgave_TeltAlleenNaDeLaatsteWijziging()
    {
        var item = Maak();
        var mtime = new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);
        File.SetLastWriteTimeUtc(item.Pad, mtime.UtcDateTime);

        Assert.True(QualityDienst.NaLaatsteWijziging(mtime.AddMinutes(1), item.Pad)); // niveau 2 vervalt: MediaGuard decodeerde al volledig
        Assert.False(QualityDienst.NaLaatsteWijziging(mtime.AddMinutes(-1), item.Pad)); // bestand daarna nog gewijzigd
        Assert.False(QualityDienst.NaLaatsteWijziging(null, item.Pad)); // geen doorstane vrijgave bekend
        Assert.False(QualityDienst.NaLaatsteWijziging(mtime.AddMinutes(1), item.Pad + ".weg"));
    }

    // ---- Niveau 2 (S-G3-12, B03-052) ----
    private void KlaarV2(BatchTaak taak, string fixture, Action<JsonObject>? pas = null)
    {
        var f = Voor(taak, fixture);
        pas?.Invoke(f);
        _h.Dienst<BatchWachtrij>().MeldAfgerond(taak, f, null);
    }

    private static void EersteBrok(JsonObject f)
    {
        f["volledig"]!["laatste"] = false;
        f["volledig"]!["tot_s"] = 600.0;
        f["staart"] = null;
    }

    [Fact]
    public async Task Q7Niveau2_DecodeertVolledig_EnDeGelokaliseerdeFoutIsGeverifieerd()
    {
        var item = Maak();
        Assert.Equal(202, (await Scan(item, "{\"level\":\"2\"}")).Status);
        var taak = Neem();
        Assert.Equal((QualityModule.FullJob, 0.0), (taak.JobType, taak.Van));

        KlaarV2(taak, "v2-beschadigd-midden");

        var vondst = Assert.Single(await Bevindingen(item), b => (string)b!["type"]! == "decode_error")!;
        Assert.Equal(("hoog", "geverifieerd", "2", "quality.full"), ((string)vondst["severity"]!, (string)vondst["status"]!, (string)vondst["coverage_level"]!, (string)vondst["detector"]!["name"]!));
        Assert.True(vondst["ranges"]![0]!["localized"]!.GetValue<bool>());
        var dekking = (await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["coverage"]!;
        Assert.Equal((true, "volledig"), (dekking["level2"]!.GetValue<bool>(), (string)dekking["label"]!));
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal); // geen tweede run voor niveau 2: de lokalisatie reproduceerde de fout al
    }

    [Fact]
    public async Task Niveau2_InBrokkenVanTienMinuten_MetCheckpoint_EnNaEenHerstartVerderVanafHetCheckpoint()
    {
        var item = Maak();
        await Scan(item, "{\"level\":\"2\"}");
        KlaarV2(Neem(), "v2-beschadigd-midden", EersteBrok);

        var cp = _h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad);
        Assert.Equal((600.0, 1), (cp!.Value.Van, cp.Value.Brokken.Count));
        Assert.Empty(await Bevindingen(item)); // pas na het laatste brok

        // "Herstart": de rij is leeg, de eerste tik plant vanaf het checkpoint.
        Assert.Equal(600.0, Neem().Van);
        _h.Dienst<QualityDienst>().Verwerk();
        var tweede = Neem();
        Assert.Equal((QualityModule.FullJob, 600.0), (tweede.JobType, tweede.Van));

        KlaarV2(tweede, "v2-referentie"); // zelfde vingerafdruk: de beschadiging zit buiten de gelezen kop en staart
        Assert.Null(_h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad));
        Assert.Contains(await Bevindingen(item), b => (string)b!["type"]! == "decode_error"); // uit het eerste brok
    }

    [Fact]
    public async Task Niveau2_BestandVeranderdTussenTweeBrokken_BegintOpnieuw()
    {
        var item = Maak();
        await Scan(item, "{\"level\":\"2\"}");
        KlaarV2(Neem(), "v2-beschadigd-midden", EersteBrok);

        KlaarV2(Neem(), "v2-referentie", f => f["vingerafdruk"]!["sha256"] = new string('0', 64)); // het bestand is tussendoor veranderd

        Assert.Null(_h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad));
        var opnieuw = Neem();
        Assert.Equal((QualityModule.FullJob, 0.0), (opnieuw.JobType, opnieuw.Van));
        Assert.Empty(await Bevindingen(item));
    }

    [Fact]
    public async Task Niveau2_MislukteWerker_GeeftNietTeControleren_EnWistHetCheckpoint()
    {
        var item = Maak();
        await Scan(item, "{\"level\":\"2\"}");
        KlaarV2(Neem(), "v2-beschadigd-midden", EersteBrok);

        _h.Dienst<BatchWachtrij>().MeldAfgerond(Neem(), null, "media_decode_failed");

        Assert.Null(_h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad));
        Assert.Contains(await Bevindingen(item), b => (string)b!["type"]! == "not_checkable");
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
    }

    [Fact]
    public async Task Niveau2_BrokZonderFoutregelMetExitcode_IsNietTeControleren_NooitGroen()
    {
        var item = Maak();
        await Scan(item, "{\"level\":\"2\"}");
        KlaarV2(Neem(), "v2-referentie", f => f["volledig"]!["exitcode"] = 137); // ffmpeg gedood (OOM/SIGKILL) zonder foutregel

        Assert.Null(_h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad));
        var onbekend = Assert.Single(await Bevindingen(item), b => (string)b!["type"]! == "not_checkable")!;
        Assert.Equal("media_decode_failed", (string)onbekend["reason_code"]!);
        var dekking = (await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") })).Json!["coverage"]!;
        Assert.False(dekking["level2"]!.GetValue<bool>());
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
    }

    [Fact]
    public async Task Niveau2_GeweigerdVolgendBrok_WordtDeVolgendeTikOpnieuwGepland()
    {
        var item = Maak();
        await Scan(item, "{\"level\":\"2\"}");
        var eerste = Neem();
        _h.Dienst<QualityDienst>().Verwerk(); // de eenmalige hervatting na de start is voorbij

        _h.Schakelaars.Zet(QualityModule.ModuleSlug, false); // de rij weigert het volgende brok (module inactief)
        KlaarV2(eerste, "v2-beschadigd-midden", EersteBrok);
        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
        Assert.Equal(600.0, _h.Dienst<QualityModule>().Checkpoint(item.Id, item.Pad)!.Value.Van);

        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityDienst>().Verwerk();
        var tweede = Neem();
        Assert.Equal((QualityModule.FullJob, 600.0), (tweede.JobType, tweede.Van));
    }

    [Fact]
    public void TriggerToegevoegd_NieuwBestand_KrijgtOokNiveau2_OudBestandNiet()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var nieuw = Maak("nieuw.mkv");
        File.SetLastWriteTimeUtc(nieuw.Pad, _h.Klok.Nu.UtcDateTime.AddHours(-23));
        var oud = Maak("oud.mkv");
        File.SetLastWriteTimeUtc(oud.Pad, _h.Klok.Nu.UtcDateTime.AddHours(-25));
        var gewijzigd = Maak("gewijzigd.mkv");
        File.SetLastWriteTimeUtc(gewijzigd.Pad, _h.Klok.Nu.UtcDateTime.AddHours(-1));

        _bron.Meld(nieuw.Id, KwaliteitGebeurtenis.Toegevoegd);
        _bron.Meld(oud.Id, KwaliteitGebeurtenis.Toegevoegd);
        _bron.Meld(gewijzigd.Id, KwaliteitGebeurtenis.Gewijzigd);
        dienst.Verwerk();

        var rij = _h.Dienst<BatchWachtrij>();
        Assert.True(rij.Bevat(QualityModule.FullJob, nieuw.Pad));
        Assert.False(rij.Bevat(QualityModule.FullJob, oud.Pad));
        Assert.False(rij.Bevat(QualityModule.FullJob, gewijzigd.Pad)); // alleen ItemAdded (en MediaGuard en Q7), geen bibliotheekbrede pas (BG-23)
        Assert.True(rij.Bevat(QualityModule.SampleJob, oud.Pad));
    }

    [Fact]
    public async Task SchrijfbareMount_PlantNiets_NietViaQ7NietViaTriggersNietNaDeScanNietBijVervanging()
    {
        _mount = Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst.Schrijfbaar;
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();

        Assert.Equal(409, (await Scan(item)).Status);
        _bron.Meld(item.Id, KwaliteitGebeurtenis.Toegevoegd);
        dienst.Verwerk();
        dienst.NaScan(CancellationToken.None);
        dienst.VerwerkVervangen(Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MediaGuardClient.BestandSleutel(item.Pad));

        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
        _mount = Jellyfin.Plugin.JellyLeon.Core.Media.MountCheck.Uitkomst.AlleenLezen;
        Assert.Equal(202, (await Scan(item)).Status);
    }

    [Fact]
    public async Task PasZonderAntwoord_GeeftNietTeControleren_EnEenMislukteVerificatieLaatGeenWeesAchter()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var item = Maak();
        await Scan(item);
        var eerste = Neem();
        _h.Dienst<BatchWachtrij>().MeldAfgerond(eerste, null, "worker_failed");
        Assert.Contains(await Bevindingen(item), b => (string)b!["reason_code"]! == "worker_failed");

        await Scan(item, "{\"level\":\"1.5\"}");
        Klaar(Neem(), "afgekapt-70pct");
        Assert.Equal(1, dienst.VerificatieOpen);
        _h.Dienst<BatchWachtrij>().MeldAfgerond(Neem(), null, "media_read_failed");

        Assert.Equal(0, dienst.VerificatieOpen);
    }

    [Fact]
    public async Task MediaGuardVervangingen_WordenSerieel_VerwerktZonderParallelleBibliotheekrondes()
    {
        var dienst = _h.Dienst<QualityDienst>();
        var a = Maak("a.mkv");
        var b = Maak("b.mkv");
        var sleutel = (KwaliteitItem i) => Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MediaGuardClient.BestandSleutel(i.Pad);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(n => Task.Run(() => dienst.VerwerkVervangen(sleutel(n % 2 == 0 ? a : b)))));

        Assert.Equal(1, _bron.MeesteTegelijk);
        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(QualityModule.SampleJob, a.Pad));
        Assert.True(_h.Dienst<BatchWachtrij>().Bevat(QualityModule.SampleJob, b.Pad));
    }

    [Fact]
    public async Task ModuleUit_PlantGeenTriggers()
    {
        var dienst = _h.Dienst<QualityDienst>();
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, false);
        var item = Maak();

        _bron.Meld(item.Id, KwaliteitGebeurtenis.Toegevoegd);
        dienst.Verwerk();

        Assert.Equal(0, _h.Dienst<BatchWachtrij>().Aantal);
    }

    internal sealed class NepBron : IKwaliteitBron
    {
        private readonly List<Action<Guid, KwaliteitGebeurtenis>> _abonnees = [];

        public List<KwaliteitItem> Items { get; } = [];

        public List<string> Mappen { get; } = [];

        public int Abonnees => _abonnees.Count;

        public void Meld(Guid id, KwaliteitGebeurtenis wat) => _abonnees.ToList().ForEach(a => a(id, wat));

        KwaliteitItem? IKwaliteitBron.Item(Guid id) => Items.FirstOrDefault(i => i.Id == id);

        public KwaliteitItem? ItemVanPad(string pad) => Items.FirstOrDefault(i => i.Pad == pad);

        public IReadOnlyList<string> ToegestaneMappen() => Mappen;

        public bool Toegestaan(Guid bibliotheek) => Items.Any(i => i.Bibliotheek == bibliotheek);

        public int Lopend;
        public int MeesteTegelijk;

        IEnumerable<KwaliteitItem> IKwaliteitBron.Items()
        {
            var nu = Interlocked.Increment(ref Lopend);
            int oud;
            while (nu > (oud = Volatile.Read(ref MeesteTegelijk)) && Interlocked.CompareExchange(ref MeesteTegelijk, nu, oud) != oud)
            {
            }

            Thread.Sleep(30);
            var lijst = Items.ToList();
            Interlocked.Decrement(ref Lopend);
            return lijst;
        }

        public void Volg(Action<Guid, KwaliteitGebeurtenis> signaal) => _abonnees.Add(signaal);

        public void LaatLos(Action<Guid, KwaliteitGebeurtenis> signaal) => _abonnees.Remove(signaal);
    }
}
