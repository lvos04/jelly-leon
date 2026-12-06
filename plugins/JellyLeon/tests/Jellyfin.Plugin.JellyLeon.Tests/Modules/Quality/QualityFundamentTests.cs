using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Analyzers;
using Jellyfin.Plugin.JellyLeon.Core;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// S-G3-01 (B03-050, QC-0): het fundament van Quality — eigen <c>quality.db</c> met versietabel en kopie vóór elke migratie,
/// mountcontrole zonder schrijfpoging, alleen-lezen afgedwongen door de analyzer, en de routes Q1, Q13 en Q14.
/// </summary>
public sealed class QualityFundamentTests : IDisposable
{
    // De versie-2-stand van quality.db van vóór deze stap (instellingen + de eerste migratie van de module).
    private const string V2 =
        "CREATE TABLE findings(id INTEGER PRIMARY KEY AUTOINCREMENT, item TEXT NOT NULL, code TEXT NOT NULL, ernst TEXT NOT NULL, gemaakt INTEGER NOT NULL, UNIQUE(item, code));"
        + "CREATE TABLE suppressions(item TEXT NOT NULL, code TEXT NOT NULL, gebruiker TEXT NOT NULL, gemaakt INTEGER NOT NULL, PRIMARY KEY(item, code));"
        + "CREATE TABLE scans(id INTEGER PRIMARY KEY AUTOINCREMENT, klaar INTEGER NOT NULL, bestanden INTEGER NOT NULL, bevindingen INTEGER NOT NULL);";

    private readonly Harnas _h;
    private readonly string _media;
    private MountCheck.Uitkomst _mount = MountCheck.Uitkomst.AlleenLezen;

    public QualityFundamentTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton(sp => new QualityModule(
            sp.GetRequiredService<JlPaths>(), sp.GetRequiredService<SecretStore>(), sp.GetRequiredService<JlOutbox>(), sp.GetRequiredService<IMediaMappen>())
        {
            Mount = _ => _mount,
        }));
        _media = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        File.WriteAllBytes(Path.Combine(_media, "film.mkv"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_media, "notitie.txt"), [4]);
        _h.Media.Mappen.Add(_media);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        // Zoals bij de start van de server: de kernopslag (en daarmee de datawortel) bestaat; quality.db nog niet.
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
    }

    public void Dispose() => _h.Dispose();

    private string Pad => _h.Dienst<JlPaths>().ModuleDb(QualityModule.ModuleSlug);

    [Fact]
    public async Task NieuweOpslag_EigenMap0700VersietabelEnStatusVolgensContract()
    {
        var status = await _h.Roep("quality.status");

        Assert.True(status.Status == 200, status.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityStatus", status.Json));
        Assert.Equal(("healthy", true), ((string)status.Json!["state"]!, (bool)status.Json["media_mount"]!["read_only"]!));
        Assert.Null(status.Json["reason_code"]);
        Assert.True(OperatingSystem.IsLinux());
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(Pad)!));
        }

        using var v = Open(Pad);
        Assert.Equal(9, JlDatabase.Getal(v, "PRAGMA user_version"));
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L, 7L, 8L, 9L], JlDatabase.Rijen(v, "SELECT versie FROM qc_schema ORDER BY versie").Select(r => Convert.ToInt64(r[0], System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Migratie2Naar3_MaaktEerstEenGecontroleerdeKopieEnBehoudtDeGegevens()
    {
        MaakV2(extra: "INSERT INTO findings(item, code, ernst, gemaakt) VALUES('o_proef', 'proef', 'info', 1)");
        Assert.Empty(Kopieen());

        var module = _h.Dienst<QualityModule>();
        Assert.Equal("healthy", module.Toestand(_h.Media.Paden()).State);

        var kopie = Assert.Single(Kopieen());
        Assert.Matches(@"quality\.db\.v2\.[0-9]{14}\.bak$", kopie);
        Assert.True(File.Exists(kopie + ".sha256"));
        using (var oud = Open(kopie))
        {
            Assert.Equal(2, JlDatabase.Getal(oud, "PRAGMA user_version"));
            Assert.Equal(1, JlDatabase.Getal(oud, "SELECT COUNT(*) FROM findings"));
        }

        using var nieuw = Open(Pad);
        Assert.Equal(9, JlDatabase.Getal(nieuw, "PRAGMA user_version"));
        Assert.Equal(1, JlDatabase.Getal(nieuw, "SELECT COUNT(*) FROM findings"));
        Assert.Equal(9, JlDatabase.Getal(nieuw, "SELECT COUNT(*) FROM qc_schema"));
    }

    [Fact]
    public async Task MislukteMigratie_GeeftDegradedGeenScansEnLaatOrigineelEnKopieStaan()
    {
        // Een bestaande tabel met dezelfde naam laat migratie 3 mislukken.
        MaakV2(extra: "CREATE TABLE qc_schema(x TEXT); INSERT INTO findings(item, code, ernst, gemaakt) VALUES('o_proef', 'proef', 'info', 1)");

        var status = await _h.Roep("quality.status");

        Assert.Equal(200, status.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityStatus", status.Json));
        Assert.Equal(("degraded", "storage_unavailable"), ((string)status.Json!["state"]!, (string)status.Json["reason_code"]!));
        Assert.Empty(_h.Dienst<QualityModule>().BatchTaken(_h.Media.Paden()).ToList());

        // Elke nieuwe poging maakt eerst weer een kopie; er blijven er hooguit drie staan.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("degraded", (string)(await _h.Roep("quality.status")).Json!["state"]!);
        }

        Assert.InRange(Kopieen().Length, 1, 3);
        Assert.All(Kopieen(), k => Assert.True(File.Exists(k + ".sha256")));
        using var v = Open(Pad);
        Assert.Equal(2, JlDatabase.Getal(v, "PRAGMA user_version"));
        Assert.Equal(1, JlDatabase.Getal(v, "SELECT COUNT(*) FROM findings"));
    }

    [Fact]
    public async Task SchrijfbareMount_GeeftDownEnNulScans_ZonderSchrijfpoging()
    {
        var vooraf = Stand();
        var module = _h.Dienst<QualityModule>();
        Assert.Single(module.BatchTaken(_h.Media.Paden()).ToList());

        _mount = MountCheck.Uitkomst.Schrijfbaar;
        var status = await _h.Roep("quality.status");

        Assert.Equal(200, status.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityStatus", status.Json));
        Assert.Equal(("down", "media_mount_writable", false),
            ((string)status.Json!["state"]!, (string)status.Json["reason_code"]!, (bool)status.Json["media_mount"]!["read_only"]!));
        Assert.Empty(module.BatchTaken(_h.Media.Paden()).ToList());

        _mount = MountCheck.Uitkomst.Onbekend;
        var onbekend = await _h.Roep("quality.status");
        Assert.Equal(("unknown", "media_mount_unknown", "unknown"),
            ((string)onbekend.Json!["state"]!, (string)onbekend.Json["reason_code"]!, (string)onbekend.Json["media_mount"]!["read_only"]!));
        Assert.Empty(module.BatchTaken(_h.Media.Paden()).ToList());
        Assert.Equal(vooraf, Stand());
    }

    [Fact]
    public async Task JellyfinSchrijftZelfInMediamappen_GeeftWaarschuwing()
    {
        _h.Media.Schrijvend.AddRange(["SaveLocalMetadata", "MetadataSavers"]);

        var status = await _h.Roep("quality.status");

        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "QualityStatus", status.Json));
        Assert.Equal(["SaveLocalMetadata", "MetadataSavers"], status.Json!["warnings"]!["jellyfin_writes_to_media"]!.AsArray().Select(o => (string)o!));
    }

    [Fact]
    public void BibliotheekMappen_LeestSchrijvendeOptiesAlleenUitDeBibliotheekApi()
    {
        var bibliotheek = new Mock<ILibraryManager>();
        var uit = new LibraryOptions { SaveLocalMetadata = false, SaveSubtitlesWithMedia = false, SaveTrickplayWithMedia = false, SaveLyricsWithMedia = false, MetadataSavers = [] };
        var aan = new LibraryOptions { SaveLocalMetadata = true, SaveSubtitlesWithMedia = false, SaveTrickplayWithMedia = true, SaveLyricsWithMedia = false, MetadataSavers = ["Nfo"] };
        bibliotheek.Setup(b => b.GetVirtualFolders()).Returns([new VirtualFolderInfo { LibraryOptions = uit }, new VirtualFolderInfo { LibraryOptions = aan }, new VirtualFolderInfo()]);
        Assert.Equal(["SaveLocalMetadata", "SaveTrickplayWithMedia", "MetadataSavers"], new BibliotheekMappen(bibliotheek.Object).SchrijvendeOpties());

        bibliotheek.Setup(b => b.GetVirtualFolders()).Returns([new VirtualFolderInfo { LibraryOptions = uit }]);
        Assert.Empty(new BibliotheekMappen(bibliotheek.Object).SchrijvendeOpties());

        bibliotheek.Setup(b => b.GetVirtualFolders()).Throws<InvalidOperationException>();
        Assert.Empty(new BibliotheekMappen(bibliotheek.Object).SchrijvendeOpties());
        bibliotheek.Verify(b => b.GetVirtualFolders(), Times.Exactly(3));
        bibliotheek.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Q13_ConfigLezenEnZettenMetIfMatchEnIdempotencyKey()
    {
        var lezen = await _h.Roep("quality.config.get");
        Assert.Equal(200, lezen.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "ModuleInstellingen", lezen.Json));
        Assert.Equal(90, (int)lezen.Json!["bewaar_dagen"]!);
        var etag = lezen.Kop["ETag"];

        var zonder = await _h.Roep("quality.config.put", "{\"bewaar_dagen\":30}", ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal((428, "precondition_required"), (zonder.Status, zonder.Code));
        var oud = await _h.Roep("quality.config.put", "{\"bewaar_dagen\":30}", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: \"oud\""]);
        Assert.Equal((412, "precondition_failed"), (oud.Status, oud.Code));
        Assert.Equal(400, (await _h.Roep("quality.config.put", "{\"bewaar_dagen\":30}", ["If-Match: " + etag])).Status);
        Assert.Equal(90, (int)_h.Dienst<QualityModule>().LeesInstellingen().Waarde["bewaar_dagen"]!);

        var gezet = await _h.Roep("quality.config.put", "{\"bewaar_dagen\":30}", ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag]);
        Assert.Equal(200, gezet.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "ModuleInstellingen", gezet.Json));
        Assert.NotEqual(etag, gezet.Kop["ETag"]);
        Assert.Equal(30, (int)(await _h.Roep("quality.config.get")).Json!["bewaar_dagen"]!);
    }

    [Fact]
    public async Task Q14_ZonderVerseExportGeweigerd_MetExportWerktHetVoorbeeld()
    {
        var module = _h.Dienst<QualityModule>();
        module.MeldBevinding(Guid.NewGuid(), "proef", "info", _h.Klok.Nu);
        var zonder = await Wis(new string('0', 64));
        Assert.Equal((409, "export_required"), (zonder.Status, zonder.Reden));

        var export = await _h.Roep("quality.export");
        Assert.Equal(200, export.Status);
        var sha256 = export.Kop["ETag"].Trim('"');
        _h.Klok.Nu = _h.Klok.Nu.AddHours(24).AddSeconds(1);
        Assert.Equal((409, "export_required"), ((await Wis(sha256)).Status, (await Wis(sha256)).Reden));
        _h.Klok.Nu = _h.Klok.Nu.AddHours(-1);

        var voorbeeld = await Wis(sha256, "dry_run=true");
        Assert.Equal(200, voorbeeld.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "ModuleWisResultaat", voorbeeld.Json));
        Assert.False((bool)voorbeeld.Json!["applied"]!);
        Assert.Equal(1L, (long)module.Status(_h.Klok.Nu)["bevindingen"]!);
    }

    [Theory]
    [InlineData("quality.status")]
    [InlineData("quality.config.get")]
    [InlineData("quality.config.put")]
    [InlineData("quality.purge")]
    public async Task NietBeheerder_Krijgt403(string route)
    {
        var etag = _h.Dienst<QualityModule>().LeesInstellingen().Etag;
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);

        var antwoord = await _h.Roep(route, route == "quality.purge" ? "{\"export_sha256\":\"" + new string('0', 64) + "\"}" : "{\"bewaar_dagen\":30}",
            ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + etag], query: route == "quality.purge" ? "dry_run=false" : null);

        Assert.Equal(403, antwoord.Status);
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, false);
        Assert.Equal(90, (int)_h.Dienst<QualityModule>().LeesInstellingen().Waarde["bewaar_dagen"]!);
    }

    [Theory]
    [InlineData("JL0001 MediaBrowser.Controller.Library.IUserDataManager.ResetPlaybackStreamSelections Jellyfin.Plugin.JellyLeon.Modules.Quality.X")]
    [InlineData("JL0002 System.IO.File.Delete Jellyfin.Plugin.JellyLeon.Modules.Quality.X")]
    [InlineData("JL0001 MediaBrowser.Common.Configuration.IConfigurationManager.SaveConfiguration Jellyfin.Plugin.JellyLeon.Modules.Quality.Scan.Y")]
    public async Task Analyzer_QualityKentGeenEnkeleUitzondering(string regel)
    {
        var gevonden = await AnalyzerHarnas.AnalyseerAsync(AnalyzerHarnas.Klasse(Regels.PluginNamespace + ".Modules.Quality", "X", "public void M() { }"), regel, TestContext.Current.CancellationToken);

        var enige = Assert.Single(gevonden);
        Assert.Equal(Regels.OngeldigeUitzondering, enige.Id);
        Assert.Contains("Quality kent geen enkele uitzondering", enige.Tekst, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyzer_SchrijvendeQualityCodeIsEenBouwfout()
    {
        const string Romp = """
            public async System.Threading.Tasks.Task M(ILibraryManager bibliotheek, IProviderManager providers, IUserDataManager gegevens, User gebruiker, BaseItem item)
            {
                await bibliotheek.UpdateItemAsync(item, item, default, CancellationToken.None); //JL0001
                providers.QueueRefresh(Guid.Empty, null!, default); //JL0001
                gegevens.SaveUserData(gebruiker, item, (UserItemData)null!, default, CancellationToken.None); //JL0001
                using var v = new SqliteConnection("Data Source=/config/data/jellyfin.db"); //JL0003
                File.WriteAllText("/media/films/film.nfo", "x"); //JL0002
            }
            """;
        var bron = AnalyzerHarnas.Klasse(Regels.PluginNamespace + ".Modules.Quality", "X", Romp);

        var gevonden = await AnalyzerHarnas.AnalyseerAsync(bron, null, TestContext.Current.CancellationToken);

        var verwacht = bron.Split('\n').Select((tekst, index) => (Regel: index + 1, Tekst: tekst))
            .Where(r => r.Tekst.Contains("//JL", StringComparison.Ordinal))
            .Select(r => (r.Regel, Id: r.Tekst[(r.Tekst.IndexOf("//JL", StringComparison.Ordinal) + 2)..].Trim()))
            .ToList();
        Assert.Equal(5, verwacht.Count);
        foreach (var (regel, id) in verwacht)
        {
            Assert.Contains(gevonden, b => b.Regel == regel && b.Id == id);
        }

        Assert.All(gevonden, b => Assert.Contains(b.Regel, verwacht.Select(v => v.Regel)));
    }

    [Fact]
    public async Task Architectuur_QualityHangtNietAanSchrijvendeServerdienstenEnHeeftGeenUitzondering()
    {
        Type[] verboden = [typeof(IUserDataManager), typeof(IProviderManager), typeof(IItemRepository), typeof(MediaBrowser.Controller.Library.IUserManager), typeof(ILibraryManager)];
        var typen = typeof(QualityModule).Assembly.GetTypes()
            .Where(t => t.Namespace is { } ruimte && (ruimte == typeof(QualityModule).Namespace || ruimte.StartsWith(typeof(QualityModule).Namespace + ".", StringComparison.Ordinal)))
            .ToList();
        Assert.Contains(typeof(QualityController), typen);
        const BindingFlags Alles = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var type in typen)
        {
            var afhankelijk = type.GetFields(Alles).Select(f => f.FieldType)
                .Concat(type.GetProperties(Alles).Select(p => p.PropertyType))
                .Concat(type.GetConstructors(Alles).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType));
            Assert.DoesNotContain(afhankelijk, verboden.Contains);
        }

        var tekst = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, Regels.UitzonderingenBestand), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(".Modules.Quality", tekst, StringComparison.Ordinal);
    }

    private void MaakV2(string extra)
    {
        var db = new JlDatabase(_h.Dienst<JlPaths>(), Pad, [ModuleBasis.InstellingenTabel, V2]);
        db.Met(v => JlDatabase.Voer(v, "INSERT INTO instellingen(id, bewaar_dagen, versie) VALUES(1, 90, 1);" + extra));
        db.Met(v => Assert.Equal(2, JlDatabase.Getal(v, "PRAGMA user_version")));
    }

    private string[] Kopieen() => Directory.GetFiles(Path.GetDirectoryName(Pad)!, "quality.db.v*.bak");

    private List<(string Pad, DateTime Gewijzigd, long Grootte)> Stand() =>
        Directory.EnumerateFileSystemEntries(Path.Combine(_h.Map, "media"), "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(p => (p, File.GetLastWriteTimeUtc(p), File.Exists(p) ? new FileInfo(p).Length : -1))
            .ToList();

    private Task<Antwoord> Wis(string sha256, string query = "dry_run=false") =>
        _h.Roep("quality.purge", new JsonObject { ["export_sha256"] = sha256 }.ToJsonString(), ["Idempotency-Key: " + Guid.NewGuid()], query: query);

    private static SqliteConnection Open(string pad)
    {
        var v = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = pad, Pooling = false }.ToString());
        v.Open();
        return v;
    }
}
