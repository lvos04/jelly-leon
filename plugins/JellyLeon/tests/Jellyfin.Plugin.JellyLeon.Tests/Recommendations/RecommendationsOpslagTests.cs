using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Data.Events.Users;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

/// <summary>B03-033: eigen opslag, vergeten, export en bewaartermijn, wezen en de providervolgorde (JLT-16, JLT-17).</summary>
public sealed class RecommendationsOpslagTests : IDisposable
{
    private static readonly string[] _tabellen = ["rec_user_settings", "rec_feedback", "rec_onboarding", "rec_interaction", "rec_household"];
    private readonly Mock<IUserDataManager> _kijkdata = new(MockBehavior.Strict);
    private readonly Harnas _h;
    private readonly Guid _ik = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private readonly Guid _ander = Guid.Parse("66666666-7777-4888-9999-000000000000");

    public RecommendationsOpslagTests()
    {
        // Strikt: elke aanroep op de kijkdata van Jellyfin laat de test falen (HARDE EIS).
        _h = new Harnas(extraDiensten: d => d.AddSingleton(_kijkdata.Object));
        _h.Schakelaars.Zet(RecommendationsModule.ModuleSlug, true);
    }

    public void Dispose() => _h.Dispose();

    private RecommendationsModule Module => _h.Dienst<RecommendationsModule>();

    private string DbPad => _h.Dienst<JlPaths>().ModuleDb(RecommendationsModule.ModuleSlug);

    private static SqliteConnection Open(string pad)
    {
        var v = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = pad, Pooling = false }.ToString());
        v.Open();
        return v;
    }

    private static (int, string?) Code(Antwoord a) => (a.Status, a.Code);

    private static long Getal(string pad, string sql)
    {
        using var v = Open(pad);
        using var c = v.CreateCommand();
        c.CommandText = sql;
        return (long)c.ExecuteScalar()!;
    }

    private static void Voer(string pad, string sql)
    {
        using var v = Open(pad);
        using var c = v.CreateCommand();
        c.CommandText = sql;
        c.ExecuteNonQuery();
    }

    private static string Hash(string pad) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(pad)));

    private static ItemRef Titel(int n, string? providers = null) =>
        new(new Guid(n, 0, 0, new byte[8]), "pres-" + n, providers ?? "tmdb=" + n);

    // Vult alle vijf gebruikerstabellen en de cache voor een gebruiker.
    private void Vul(Guid gebruiker)
    {
        _ = Module.Status(_h.Klok.Nu);
        var id = gebruiker.ToString("N");
        Module.BewaarFeedback(gebruiker, Titel(1), "not_interested", _h.Klok.Nu);
        Voer(DbPad, $"INSERT INTO rec_user_settings VALUES('{id}', '{{\"opt_in\":true}}', 1);"
            + $"INSERT INTO rec_onboarding VALUES('{id}', 'genre', 'Drama', NULL, '', 1, NULL);"
            + $"INSERT INTO rec_interaction VALUES('{id}', 'x', 1, 50, 'play');"
            + $"INSERT INTO rec_household VALUES('{id}', 'x');");
        _h.Dienst<InternalWriteScope>().SchrijfAtomisch(Module.CachePad(gebruiker), "[]"u8);
    }

    [Fact]
    public void Schema_VoorwaartsMetAlleTabellen()
    {
        _ = Module.Status(_h.Klok.Nu);
        // De eerste migratie is de gedeelde instellingentabel van ModuleBasis.
        Assert.Equal(RecommendationsModule.SchemaVersie + 1, Getal(DbPad, "PRAGMA user_version"));
        Assert.Equal(RecommendationsModule.SchemaVersie, (long)Module.Status(_h.Klok.Nu)["schema_version"]!);
        foreach (var tabel in _tabellen.Concat(["rec_model_meta", "rec_config_backup", "rec_status", "rec_eval_run"]))
        {
            Assert.Equal(1, Getal(DbPad, $"SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='{tabel}'"));
        }

        Assert.Equal(1, Getal(DbPad, "SELECT COUNT(*) FROM rec_model_meta WHERE sleutel='schema_version' AND waarde='4'"));
        Assert.Equal(3, Getal(DbPad, "SELECT COUNT(*) FROM pragma_table_info('rec_feedback') WHERE name IN ('id', 'bereik', 'genre')"));
    }

    [Fact]
    public void Migratie3_GeeftBestaandeFeedbackEenEigenIdEnBereikItem()
    {
        // Een database op schemaversie 2 met één feedbackregel (zoals B03-034 hem achterliet).
        var paden = _h.Dienst<JlPaths>();
        new JlDatabase(paden, DbPad, [ModuleBasis.InstellingenTabel, RecommendationsModule.Migraties[0], RecommendationsModule.Migraties[1]]).Met(v => 0);
        Voer(DbPad, "INSERT INTO rec_feedback VALUES('" + _ik.ToString("N") + "', '" + _ander.ToString("N") + "', 'not_interested', 'p', 'tmdb=1', 5, NULL);");

        _ = Module.Status(_h.Klok.Nu);

        Assert.Equal(1, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback WHERE length(id)=32 AND bereik='item' AND genre='' AND gemaakt=5"));
        Assert.Single(Module.EigenFeedback(_ik));
    }

    [Fact]
    public void Migratie_MaaktKopieMetHashEnLaatOrigineelHeelBijFout()
    {
        var paden = _h.Dienst<JlPaths>();
        var pad = paden.ModuleDb("migratieproef");
        new JlDatabase(paden, pad, ["CREATE TABLE t(a INTEGER); INSERT INTO t VALUES(7);"]).Met(v => 0);
        var voor = Hash(pad);

        var fout = new JlDatabase(paden, pad, ["CREATE TABLE t(a INTEGER); INSERT INTO t VALUES(7);", "CREATE TABLE t(b INTEGER);"]);
        Assert.ThrowsAny<Exception>(() => fout.Met(v => 0));
        Assert.Equal(voor, Hash(pad));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(pad)!, "*.migratie*"));

        var goed = new JlDatabase(paden, pad, ["CREATE TABLE t(a INTEGER); INSERT INTO t VALUES(7);", "CREATE TABLE u(b INTEGER);"]);
        goed.Met(v => 0);
        Assert.Equal(2, Getal(pad, "PRAGMA user_version"));
        Assert.Equal(7, Getal(pad, "SELECT a FROM t"));
        var kopie = goed.Kopieen()[0];
        var regel = File.ReadAllText(kopie + ".sha256");
        Assert.Equal(Hash(kopie) + "  " + Path.GetFileName(kopie) + "\n", regel);
        Assert.Equal(7, Getal(kopie, "SELECT a FROM t"));
    }

    [Fact]
    public async Task Vergeten_WistAlleenEigenF2RijenEnCache_ModuleUitGeeft404()
    {
        Vul(_ik);
        Vul(_ander);
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false);
        var kop = new[] { "Idempotency-Key: " + Guid.NewGuid() };

        // Zonder of met een verkeerde bevestiging wordt niets gewist.
        Assert.Equal((422, "validation_error"), Code(await _h.Roep("recommendations.forget", kop: ["Idempotency-Key: " + Guid.NewGuid()])));
        Assert.Equal((422, "validation_error"), Code(await _h.Roep("recommendations.forget", "{\"confirm\":\"wis\"}", ["Idempotency-Key: " + Guid.NewGuid()])));
        Assert.Equal(6, Module.TelGebruiker(_ik));

        var antwoord = await _h.Roep("recommendations.forget", "{\"confirm\":\"WIS\",\"userId\":\"" + _ander + "\"}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(422, antwoord.Status);
        Assert.Equal(6, Module.TelGebruiker(_ander));
        antwoord = await _h.Roep("recommendations.forget", "{\"confirm\":\"WIS\"}", kop);

        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecVergeten", antwoord.Json!));
        Assert.All(new[] { "feedback", "onboarding", "settings", "interactions", "household", "cache_entries" }, t => Assert.Equal(1, (int)antwoord.Json!["deleted"]![t]!));
        Assert.True((bool)antwoord.Json!["jellyfin_history_untouched"]!);
        Assert.Equal(0, Module.TelGebruiker(_ik));
        Assert.Equal(6, Module.TelGebruiker(_ander));
        Assert.False(File.Exists(Module.CachePad(_ik)));
        _kijkdata.VerifyNoOtherCalls();

        _h.Schakelaars.Zet(RecommendationsModule.ModuleSlug, false);
        var uit = await _h.Roep("recommendations.forget", "{\"confirm\":\"WIS\"}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(404, uit.Status);
        Assert.Equal("not_found", uit.Code);
    }

    [Fact]
    public async Task UserDeleted_WistAlleF2Gegevens()
    {
        Vul(_ik);
        Assert.Equal(6, Module.TelGebruiker(_ik));

        await _h.Dienst<IEventConsumer<UserDeletedEventArgs>>().OnEvent(new UserDeletedEventArgs(new User("ik", "proef", "proef") { Id = _ik }));

        Assert.Equal(0, Module.TelGebruiker(_ik));
        _kijkdata.VerifyNoOtherCalls();
    }

    [Fact]
    public void Export_ZonderInteractiesMetManifest_EnHerstelGeeftDezelfdeGegevens()
    {
        Vul(_ik);
        var voor = Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback") + Getal(DbPad, "SELECT COUNT(*) FROM rec_user_settings");

        var manifest = Module.MaakExport(_h.Klok.Nu);

        var bestand = Path.Combine(Module.BackupDir, (string)manifest["file"]!);
        Assert.Equal(Hash(bestand), (string)manifest["sha256"]!);
        Assert.False((bool)manifest["include_interactions"]!);
        Assert.Equal(0, Getal(bestand, "SELECT COUNT(*) FROM rec_interaction"));
        Assert.Equal(0, Getal(bestand, "SELECT COUNT(*) FROM rec_household"));
        Assert.Equal(1, (long)manifest["counts"]!["rec_feedback"]!);
        Assert.Equal(Hash(bestand), JsonNode.Parse(File.ReadAllText(bestand + ".json"))!["sha256"]!.GetValue<string>());

        // Herstel: module uit, bestand terugzetten. Feedback en instellingen zijn gelijk; de interactielog niet mee.
        _h.Schakelaars.Zet(RecommendationsModule.ModuleSlug, false);
        File.Copy(bestand, DbPad, true);
        Assert.Equal(voor, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback") + Getal(DbPad, "SELECT COUNT(*) FROM rec_user_settings"));
        Assert.Equal(1, Getal(DbPad, "SELECT COUNT(*) FROM rec_user_settings WHERE inhoud='{\"opt_in\":true}'"));
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_interaction"));
    }

    [Fact]
    public async Task Bewaartermijn_ExportsVerlopenNa30DagenEnKopieenNuWissen()
    {
        _ = Module.Status(_h.Klok.Nu);
        Module.MaakExport(_h.Klok.Nu);
        _h.Klok.Nu = _h.Klok.Nu.AddDays(20);
        Module.MaakExport(_h.Klok.Nu);
        Assert.Equal(2, Module.Exports().Count);

        _h.Klok.Nu = _h.Klok.Nu.AddDays(11);
        Assert.Equal(1, (int)Module.RuimOp(_h.Klok.Nu, alles: false)["exports"]!);
        Assert.Single(Module.Exports());

        _h.Sessies.Wie = new SessieIdentiteit(_ik, true, false);
        var wis = await _h.Roep("recommendations.copies.purge", kop: ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(200, wis.Status);
        Assert.Equal(1, (int)wis.Json!["exports"]!);
        Assert.Empty(Module.Exports());
        Assert.Empty(Directory.EnumerateFiles(Module.BackupDir));
    }

    [Fact]
    public void Afstemmen_KoppeltOpProviderIdOpnieuwAan()
    {
        Module.BewaarFeedback(_ik, Titel(1, "imdb=tt1;tmdb=1"), "not_interested", _h.Klok.Nu);
        var nieuw = new ItemRef(Guid.NewGuid(), "andere-sleutel", "imdb=tt1;tmdb=1");

        var uitkomst = Module.Afstemmen([nieuw, Titel(2)], _h.Klok.Nu);

        Assert.Equal(1, (int)uitkomst["reattached"]!);
        Assert.Equal(1, Getal(DbPad, $"SELECT COUNT(*) FROM rec_feedback WHERE item='{nieuw.Id:N}' AND wees_sinds IS NULL"));
    }

    [Fact]
    public void Afstemmen_OntkoppeldeBibliotheekBevriestZonderWezen()
    {
        for (var i = 1; i <= 60; i++)
        {
            Module.BewaarFeedback(_ik, Titel(i), "thumb_down", _h.Klok.Nu);
        }

        // De bibliotheek is tijdelijk weg: alle 60 titels ontbreken tegelijk (> 50 en > 5 %).
        var uitkomst = Module.Afstemmen([], _h.Klok.Nu);

        Assert.True((bool)uitkomst["frozen"]!);
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback WHERE wees_sinds IS NOT NULL"));
        Assert.Equal(60, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback"));
        var status = Module.Status(_h.Klok.Nu);
        Assert.Equal("degraded", (string)status["health"]!);
        Assert.Equal("orphan_surge", (string)status["reason"]!);
        var melding = Assert.Single(_h.Dienst<JlOutbox>().Lees(0, 100).Events, e => (string?)e["event_type"] == RecommendationsModule.DegradedEvent);
        Assert.Equal(60, (int)melding["payload"]!["orphan_candidates"]!);

        // Terug in de bibliotheek: geen wezen, de bevriezing vervalt.
        Assert.False((bool)Module.Afstemmen([.. Enumerable.Range(1, 60).Select(i => Titel(i))], _h.Klok.Nu)["frozen"]!);
        Assert.NotEqual("degraded", (string?)Module.Status(_h.Klok.Nu)["health"]);

        // Echt weg en bevestigd door de beheerder: pas dan wees, nog steeds zonder wissen.
        Module.Afstemmen([], _h.Klok.Nu);
        Module.BevestigWezen();
        Assert.Equal(60, (int)Module.Afstemmen([], _h.Klok.Nu)["orphaned"]!);
        Assert.Equal(60, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback"));
    }

    [Fact]
    public void ProviderVolgorde_ZetBovenaanEnHerstelGeeftByteGelijkeTypeOptions()
    {
        var (dienst, bibliotheek, map) = Proefmap(
        [
            new TypeOptions { Type = "Movie", SimilarItemProviders = ["Lokaal", "Jelly Leon"], SimilarItemProviderOrder = ["Lokaal", "Jelly Leon"] },
            new TypeOptions { Type = "Book" },
        ]);
        var film = JsonSerializer.Serialize(map.GetLibraryOptions().GetTypeOptions("Movie"));
        var boek = JsonSerializer.Serialize(map.GetLibraryOptions().GetTypeOptions("Book"));

        var bovenaan = dienst.ZetBovenaan(bibliotheek, "Movie");
        var serie = dienst.ZetBovenaan(bibliotheek, "Series");
        dienst.ZetBovenaan(bibliotheek, "Movie");

        Assert.True((bool)bovenaan["first"]!);
        Assert.Equal(["Jelly Leon", "Lokaal"], map.GetLibraryOptions().GetTypeOptions("Movie")!.SimilarItemProviderOrder);
        Assert.Equal(["Jelly Leon"], map.GetLibraryOptions().GetTypeOptions("Series")!.SimilarItemProviderOrder);
        Assert.True((bool)serie["first"]!);
        Assert.Equal(boek, JsonSerializer.Serialize(map.GetLibraryOptions().GetTypeOptions("Book")));

        var terug = dienst.VerwijderenVoorbereiden();

        Assert.Equal(2, terug["restored"]!.AsArray().Count);
        Assert.Empty(terug["pending"]!.AsArray());
        Assert.Equal(film, JsonSerializer.Serialize(map.GetLibraryOptions().GetTypeOptions("Movie")));
        Assert.Null(map.GetLibraryOptions().GetTypeOptions("Series"));
        Assert.Equal(boek, JsonSerializer.Serialize(map.GetLibraryOptions().GetTypeOptions("Book")));
        Assert.Empty(Module.AlleOpties());
        Assert.True(File.Exists(Path.Combine(Module.BackupDir, (string)terug["export"]!["file"]!)));
        _kijkdata.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProviderVolgorde_RouteVraagtBeheerderEnGeldigType()
    {
        var (_, bibliotheek, _) = Proefmap([]);
        var kop = new[] { "Idempotency-Key: " + Guid.NewGuid() };
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false);
        Assert.Equal(403, (await _h.Roep("recommendations.provider_order", $"{{\"library_id\":\"{bibliotheek}\",\"type\":\"Movie\"}}", kop)).Status);

        _h.Sessies.Wie = new SessieIdentiteit(_ik, true, false);
        Assert.Equal(422, (await _h.Roep("recommendations.provider_order", $"{{\"library_id\":\"{bibliotheek}\",\"type\":\"Book\"}}", ["Idempotency-Key: " + Guid.NewGuid()])).Status);
        var goed = await _h.Roep("recommendations.provider_order", $"{{\"library_id\":\"{bibliotheek}\",\"type\":\"Movie\"}}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(200, goed.Status);
        Assert.True((bool)goed.Json!["first"]!);
    }

    // R-VEILIG-1: de beheerexport bevat het exportpseudoniem; vergeten en UserDeleted ruimen hem op (zoals Devices en Quality).
    [Fact]
    public async Task Vergeten_WistBeheerexportMetPseudoniemVanDeGebruiker()
    {
        Vul(_ik);
        _h.Sessies.Wie = new SessieIdentiteit(_ander, true, false);
        Assert.Equal(200, (await _h.Roep("recommendations.export")).Status);
        var pad = Path.Combine(_h.Dienst<JlPaths>().ModuleDir(RecommendationsModule.ModuleSlug), "beheerexport.json");
        Assert.True(File.Exists(pad));

        Module.Vergeet(_ik);

        Assert.False(File.Exists(pad));
        Assert.Equal(0, Module.TelGebruiker(_ik));
    }

    [Fact]
    public async Task Beheerwis_WistOokDeInteractielog()
    {
        Vul(_ik);
        _h.Sessies.Wie = new SessieIdentiteit(_ander, true, false);
        Assert.Equal(200, (await _h.Roep("recommendations.export")).Status);
        var export = Path.Combine(_h.Dienst<JlPaths>().ModuleDir(RecommendationsModule.ModuleSlug), "beheerexport.json");
        Assert.DoesNotContain("rec_interaction", await File.ReadAllTextAsync(export, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.DoesNotContain("rec_household", await File.ReadAllTextAsync(export, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(export, TestContext.Current.CancellationToken)));

        var wis = await _h.Roep("recommendations.purge", new JsonObject { ["export_sha256"] = sha }.ToJsonString(), ["Idempotency-Key: " + Guid.NewGuid()], query: "dry_run=false");

        Assert.Equal(200, wis.Status);
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_feedback"));
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_interaction"));
        Assert.Equal(0, Getal(DbPad, "SELECT COUNT(*) FROM rec_household"));
    }

    private (ProviderOrderService Dienst, Guid Bibliotheek, CollectionFolder Map) Proefmap(TypeOptions[] typen)
    {
        CollectionFolder.XmlSerializer ??= Mock.Of<IXmlSerializer>();
        var id = Guid.NewGuid();
        var map = new CollectionFolder { Id = id, Path = Path.Combine(_h.Map, "bibliotheek-" + id.ToString("N")) };
        CollectionFolder.SaveLibraryOptions(map.Path, new LibraryOptions { TypeOptions = typen });
        _h.Bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(id)).Returns(map);
        return (_h.Dienst<ProviderOrderService>(), id, map);
    }
}
