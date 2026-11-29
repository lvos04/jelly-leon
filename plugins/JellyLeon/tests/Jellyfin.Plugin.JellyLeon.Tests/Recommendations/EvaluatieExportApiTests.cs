using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Data.Sqlite;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

/// <summary>
/// B03-035 (F2.5.4, F2.5.5): evaluatie, export, wezen opruimen en het wissen van de herhaalsleutels bij vergeten.
/// Alleen een Jellyfin-beheerder; een export bevat alleen eigen F2-gegevens; opruimen raakt nooit kijkgeschiedenis.
/// </summary>
public sealed class EvaluatieExportApiTests : IDisposable
{
    private readonly ProefHuis _huis = new();

    public void Dispose() => _huis.Dispose();

    private static string[] Sleutel(Guid? sleutel = null) => ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid())];

    private static (int, string?) Code(Antwoord a) => (a.Status, a.Code);

    private RecommendationsModule Module => _huis.Module;

    private string DbPad => _huis.H.Dienst<JlPaths>().ModuleDb(RecommendationsModule.ModuleSlug);

    private static long Getal(string pad, string sql, params (string, object)[] waarden)
    {
        using var v = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = pad, Pooling = false }.ToString());
        v.Open();
        using var c = v.CreateCommand();
        c.CommandText = sql;
        foreach (var (naam, waarde) in waarden)
        {
            c.Parameters.AddWithValue(naam, waarde);
        }

        return (long)c.ExecuteScalar()!;
    }

    private Task<Antwoord> Evalueer(User wie, string body = "{\"dataset\":\"local_holdout\"}", bool beheerder = true) =>
        _huis.Roep(wie, "recommendations.evaluate", body, Sleutel(), beheerder: beheerder);

    /// <summary>Drie volwassenen, een kind en een opt-out met elk drie vroege en twee late titels.</summary>
    private User Kijkers()
    {
        var films = Enumerable.Range(0, 12).Select(i => _huis.Film("F" + i, genres: [i % 2 == 0 ? "Drama" : "Comedy"])).ToArray();
        User? eerste = null;
        foreach (var (naam, n) in new[] { ("a", 0), ("b", 1), ("c", 2), ("kind", 3), ("uit", 4) })
        {
            var gebruiker = _huis.Gebruiker(naam, kind: naam == "kind");
            eerste ??= gebruiker;
            var eigen = Enumerable.Range(0, 5).Select(i => films[(n + i) % films.Length]).ToArray();
            _huis.Kijk(gebruiker, eigen);
            for (var i = 0; i < eigen.Length; i++)
            {
                _huis.Tijden[(gebruiker.Id, eigen[i].Id)] = new DateTime(2026, 11, i < 3 ? 1 + i : 20 + i, 12, 0, 0, DateTimeKind.Utc);
            }

            if (naam == "uit")
            {
                Module.WijzigKeuzes(gebruiker.Id, Module.LeesKeuzes(gebruiker.Id).Etag, k => k with { EvaluatieUit = true }, _huis.H.Klok.Nu);
            }
        }

        return eerste!;
    }

    [Fact]
    public async Task Evalueer_AlleenBeheerderMetToestemming_EenTegelijkEnEenPerUur_AlleenAggregaten()
    {
        var beheer = Kijkers();
        var gewoon = _huis.Gebruiker("gewoon");

        Assert.Equal((403, "forbidden"), Code(await Evalueer(gewoon, beheerder: false)));
        Assert.Equal((403, "forbidden"), Code(await Evalueer(beheer)));
        _huis.Evaluatie.LocalHistoryConsent = true;
        var dml = await Evalueer(beheer, "{\"dataset\":\"d_ml\"}");
        Assert.Equal((422, "validation_error"), Code(dml));
        Assert.Equal((422, "validation_error"), Code(await Evalueer(beheer, "{}")));

        var taak = await Evalueer(beheer);
        Assert.True(taak.Status == 202, taak.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecEvaluatieTaak", taak.Json!));
        var run = (string)taak.Json!["run_id"]!;
        var bezig = await Evalueer(beheer);
        Assert.Equal((409, "conflict", "evaluation_running"), (bezig.Status, bezig.Code, bezig.Reden));

        // Geen licht werk toegestaan: de run blijft wachten. Daarna rekent de ronde hem uit.
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: false);
        Assert.NotNull(Module.WachtendeEvaluatie());
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        Assert.Null(Module.WachtendeEvaluatie());

        var status = await _huis.Roep(beheer, "recommendations.status", beheerder: true);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecStatus", status.Json!));
        var laatste = status.Json!["last_evaluation"]!;
        Assert.Equal((run, 3L, "niet_aangetoond"), ((string)laatste["run_id"]!, (long)laatste["users"]!, (string)laatste["claim"]!));
        Assert.Equal("pop", (string)laatste["baseline_best"]!["name"]!);

        // Binnen het uur 429, daarna weer 202.
        var teVroeg = await Evalueer(beheer);
        Assert.Equal((429, "rate_limited"), Code(teVroeg));
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddHours(1);
        Assert.Equal(202, (await Evalueer(beheer)).Status);

        var melding = Assert.Single(_huis.H.Dienst<JlOutbox>().Lees(0, 500).Events, e => (string?)e["event_type"] == RecommendationsModule.EvaluatedEvent);
        var payload = melding["payload"]!.AsObject();
        Assert.Null(RecommendationsModule.EventAfwijking(RecommendationsModule.EvaluatedEvent, payload));
        Assert.Null(InhoudsBewaker.EersteOvertreding(payload));
        Assert.Equal("3-10", (string)payload["users_bucket"]!);
        Assert.DoesNotContain(beheer.Id.ToString("N"), melding.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Evaluatie_OokZonderToestemmingBijUitvoerenNooit_EnHubItemZonderGuids()
    {
        var beheer = Kijkers();
        _huis.Evaluatie.LocalHistoryConsent = true;
        Assert.Equal(202, (await Evalueer(beheer)).Status);
        // Toestemming ingetrokken voor de ronde: de run mislukt zonder te meten.
        _huis.Evaluatie.LocalHistoryConsent = false;
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        Assert.Null(Module.WachtendeEvaluatie());
        Assert.Empty(Module.Evaluaties(5, voorHub: false));

        _huis.Evaluatie.LocalHistoryConsent = true;
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddHours(1);
        Assert.Equal(202, (await Evalueer(beheer)).Status);
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);

        var zonderPin = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu), query: "type=recommender_evaluation");
        Assert.Equal((401, "unauthorized", "not_linked"), (zonderPin.Status, zonderPin.Code, zonderPin.Reden));
        _huis.H.Koppel();
        Assert.Equal((403, "forbidden"), Code(await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu, "kind"), query: "type=recommender_evaluation")));

        var items = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu), query: "type=recommender_evaluation");
        Assert.True(items.Status == 200, items.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "ItemsPagina", items.Json!));
        var item = Assert.Single(items.Json!["items"]!.AsArray())!;
        Assert.Equal(3L, (long)item["users"]!);
        Assert.Null(InhoudsBewaker.EersteOvertreding(item));
        Assert.DoesNotContain(beheer.Id.ToString("N"), items.Json.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        // Een Hub-token is geen Jellyfin-sessie: evaluatie en exports niet via de Hub (ook niet met admin-rol).
        _huis.H.Sessies.Wie = null;
        foreach (var route in new[] { "recommendations.evaluate", "recommendations.export.create", "recommendations.exports", "recommendations.orphans.cleanup" })
        {
            Assert.Equal((401, "unauthorized"), Code(await _huis.H.RoepHub(route, _huis.H.Hub.Token(_huis.H.Klok.Nu, "admin"), query: "userId=" + beheer.Id)));
        }
    }

    [Fact]
    public async Task Export_AlleenBeheerder_ZonderInteracties_SchijfVolGeeft503()
    {
        var beheer = _huis.Gebruiker("beheer");
        var gewoon = _huis.Gebruiker("gewoon");
        var kind = _huis.Gebruiker("kind", kind: true);
        var film = _huis.Film("Geheime titel");
        _huis.Kijk(beheer, film);
        Module.BewaarFeedback(beheer.Id, new ItemRef(film.Id, "p", "tmdb=1"), "thumb_down", _huis.H.Klok.Nu);

        foreach (var wie in new[] { gewoon, kind })
        {
            Assert.Equal((403, "forbidden"), Code(await _huis.Roep(wie, "recommendations.export.create", "{}", Sleutel())));
            Assert.Equal((403, "forbidden"), Code(await _huis.Roep(wie, "recommendations.exports")));
        }

        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(beheer, "recommendations.export.create", "{\"include_interactions\":true}", Sleutel(), beheerder: true)));

        Module.VrijeRuimte = _ => 0;
        var vol = await _huis.Roep(beheer, "recommendations.export.create", "{}", Sleutel(), beheerder: true);
        Assert.Equal((503, "storage_unavailable", "insufficient_space"), (vol.Status, vol.Code, vol.Reden));
        Assert.Empty(Module.Exports());
        Module.VrijeRuimte = Schijfruimte.Vrij;

        var taak = await _huis.Roep(beheer, "recommendations.export.create", "{\"include_interactions\":false}", Sleutel(), beheerder: true);
        Assert.True(taak.Status == 202, taak.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecExportTaak", taak.Json!));
        var lijst = await _huis.Roep(beheer, "recommendations.exports", beheerder: true);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecExports", lijst.Json!));
        var export = Assert.Single(lijst.Json!.AsArray())!;
        Assert.Equal((string)taak.Json!["export_id"]!, (string)export["export_id"]!);
        var bestand = Path.Combine(Module.BackupDir, Path.GetFileName((string)export["path"]!));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(bestand, TestContext.Current.CancellationToken))), (string)export["sha256"]!);
        Assert.Equal(new FileInfo(bestand).Length, (long)export["bytes"]!);
        Assert.Equal(0, Getal(bestand, "SELECT COUNT(*) FROM rec_interaction"));
        Assert.Equal(0, Getal(bestand, "SELECT COUNT(*) FROM rec_household"));
        Assert.Equal(1, Getal(bestand, "SELECT COUNT(*) FROM rec_feedback"));
    }

    [Fact]
    public async Task WezenOpruimen_EistVerseExport_RespecteertBevriezing_WistAlleenOudeWezen()
    {
        var beheer = _huis.Gebruiker("beheer");
        var ander = _huis.Gebruiker("ander");
        var ok = Enumerable.Range(1, 20).Select(i => new ItemRef(Guid.NewGuid(), "p" + i, "tmdb=" + i)).ToArray();
        foreach (var item in ok)
        {
            Module.BewaarFeedback(ander.Id, item, "thumb_down", _huis.H.Klok.Nu);
        }

        var weg = new ItemRef(Guid.NewGuid(), "weg", "tmdb=999");
        Module.BewaarFeedback(beheer.Id, weg, "not_interested", _huis.H.Klok.Nu);
        var cleanup = (string body) => _huis.Roep(beheer, "recommendations.orphans.cleanup", body, Sleutel(), beheerder: true);

        Assert.Equal((403, "forbidden"), Code(await _huis.Roep(ander, "recommendations.orphans.cleanup", "{\"export_id\":\"x\"}", Sleutel())));
        Assert.Equal((422, "validation_error"), Code(await cleanup("{}")));
        var geen = await cleanup("{\"export_id\":\"bestaat-niet\"}");
        Assert.Equal((409, "conflict", "export_required"), (geen.Status, geen.Code, geen.Reden));

        // Eén van 21 titels weg (onder de 5 %): wees, maar niet gewist.
        Assert.Equal(1, (int)Module.Afstemmen(ok, _huis.H.Klok.Nu)["orphaned"]!);
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddMinutes(1);
        var oud = Path.GetFileNameWithoutExtension((string)Module.MaakExport(_huis.H.Klok.Nu)["file"]!);
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddHours(25);
        var verlopen = await cleanup("{\"export_id\":\"" + oud + "\"}");
        Assert.Equal((409, "conflict", "export_required"), (verlopen.Status, verlopen.Code, verlopen.Reden));

        // Een gewijzigd exportbestand telt niet als export.
        var vers = Path.GetFileNameWithoutExtension((string)Module.MaakExport(_huis.H.Klok.Nu)["file"]!);
        var versPad = Path.Combine(Module.BackupDir, vers + ".db");
        var origineel = await File.ReadAllBytesAsync(versPad, TestContext.Current.CancellationToken);
        await File.AppendAllTextAsync(versPad, "x", TestContext.Current.CancellationToken);
        Assert.Equal("export_required", (await cleanup("{\"export_id\":\"" + vers + "\"}")).Reden);
        await File.WriteAllBytesAsync(versPad, origineel, TestContext.Current.CancellationToken);

        // Een wees die na de export ontstond, blijft staan.
        var later = ok[0];
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddMinutes(1);
        Assert.Equal(1, (int)Module.Afstemmen(ok.Skip(1).ToArray(), _huis.H.Klok.Nu)["orphaned"]!);

        var gewist = await cleanup("{\"export_id\":\"" + vers + "\"}");
        Assert.True(gewist.Status == 200, gewist.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecWezenOpgeruimd", gewist.Json!));
        Assert.Equal(1, (int)gewist.Json!["deleted"]!);
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback WHERE item=$i", ("$i", weg.Id.ToString("N"))));
        Assert.Equal(1, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback WHERE item=$i AND wees_sinds IS NOT NULL", ("$i", later.Id.ToString("N"))));
        Assert.Equal(19, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback WHERE wees_sinds IS NULL"));
        Assert.Equal(1, Getal(versPad, "SELECT COUNT(*) FROM rec_feedback WHERE item=$i", ("$i", weg.Id.ToString("N"))));
    }

    [Fact]
    public async Task WezenOpruimen_TijdensOrphanSurge409_NaBevestigingWel()
    {
        var beheer = _huis.Gebruiker("beheer");
        var a = new ItemRef(Guid.NewGuid(), "a", "tmdb=1");
        var b = new ItemRef(Guid.NewGuid(), "b", "tmdb=2");
        Module.BewaarFeedback(beheer.Id, a, "thumb_down", _huis.H.Klok.Nu);
        Module.BewaarFeedback(beheer.Id, b, "thumb_down", _huis.H.Klok.Nu);
        Assert.True((bool)Module.Afstemmen([a], _huis.H.Klok.Nu)["frozen"]!);
        var export = Path.GetFileNameWithoutExtension((string)Module.MaakExport(_huis.H.Klok.Nu)["file"]!);
        var body = "{\"export_id\":\"" + export + "\"}";

        var bevroren = await _huis.Roep(beheer, "recommendations.orphans.cleanup", body, Sleutel(), beheerder: true);
        Assert.Equal((409, "conflict", "orphan_surge_frozen"), (bevroren.Status, bevroren.Code, bevroren.Reden));
        Assert.Equal(2, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback"));

        Module.BevestigWezen();
        Assert.Equal(1, (int)Module.Afstemmen([a], _huis.H.Klok.Nu)["orphaned"]!);
        var gewist = await _huis.Roep(beheer, "recommendations.orphans.cleanup", body, Sleutel(), beheerder: true);
        Assert.Equal((200, 1), (gewist.Status, (int)gewist.Json!["deleted"]!));
        Assert.Equal(1, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback"));
    }

    [Fact]
    public async Task KopieenWissen_GeeftHetTotaal()
    {
        var beheer = _huis.Gebruiker("beheer");
        _ = Module.Status(_huis.H.Klok.Nu);
        Module.MaakExport(_huis.H.Klok.Nu);
        var wis = await _huis.Roep(beheer, "recommendations.copies.purge", kop: Sleutel(), beheerder: true);
        Assert.Equal(200, wis.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecKopieenGewist", wis.Json!));
        Assert.Equal((int)wis.Json!["copies"]! + (int)wis.Json["exports"]!, (int)wis.Json["deleted"]!);
        Assert.Equal(1, (int)wis.Json["exports"]!);
    }

    [Fact]
    public async Task Vergeten_WistDeHerhaalsleutels_ReplayGeeftGeenGewisteFeedback()
    {
        var film = _huis.Film("Geheime titel");
        var ik = _huis.Gebruiker("ik");
        var ander = _huis.Gebruiker("ander");
        var body = new JsonObject { ["item_id"] = film.Id.ToString(), ["kind"] = "not_interested" }.ToJsonString();
        var sleutel = Guid.NewGuid();
        var andereSleutel = Guid.NewGuid();
        Assert.Equal(201, (await _huis.Roep(ik, "recommendations.feedback.post", body, Sleutel(sleutel))).Status);
        Assert.Equal(201, (await _huis.Roep(ander, "recommendations.feedback.post", body, Sleutel(andereSleutel))).Status);
        var kern = _huis.H.Dienst<JlPaths>().CoreDb;
        Assert.Equal(2, Getal(kern, "SELECT COUNT(*) FROM idempotentie WHERE instr(body, $i) > 0", ("$i", film.Id.ToString())));

        var weg = await _huis.Roep(ik, "recommendations.forget", "{\"confirm\":\"WIS\"}", Sleutel());
        Assert.Equal(200, weg.Status);

        // Alleen de rijen van deze gebruiker weg; die van de ander blijven (en blijven herhaalbaar).
        Assert.Equal(1, Getal(kern, "SELECT COUNT(*) FROM idempotentie WHERE instr(body, $i) > 0", ("$i", film.Id.ToString())));
        var replay = await _huis.Roep(ik, "recommendations.feedback.post", body, Sleutel(sleutel));
        Assert.Equal(201, replay.Status);
        Assert.Null(replay.Kop.GetValueOrDefault("Idempotent-Replay"));
        var andere = await _huis.Roep(ander, "recommendations.feedback.post", body, Sleutel(andereSleutel));
        Assert.Equal("true", andere.Kop.GetValueOrDefault("Idempotent-Replay"));
    }
}
