using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Subtitles;

/// <summary>
/// Publicatie van gesynchroniseerde kopieën (B03-047, JLT-24, S-G3-08) met een nagebootste server: hoofdkopieën met revisies,
/// publicatie in de interne metadatamap, padbewaking, beleid hold voor onthouden spoorkeuzes, depubliceren met controles,
/// stroomonderbreker en terugzetproef. De server houdt een eigen UserData-tabel bij om te tonen dat er niets in verandert.
/// </summary>
public sealed class PublicatieTests : IDisposable
{
    private const string Srt = "1\n00:00:01,000 --> 00:00:02,000\nHallo\n";
    private readonly NepServer _server;
    private readonly Harnas _h;
    private readonly string _media;

    public PublicatieTests()
    {
        _server = new NepServer();
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IPublicatieServer>(_server));
        _media = Path.Combine(_h.Map, "media");
        _server.MetadataWortel = Path.Combine(_h.Map, "data", "metadata");
        Directory.CreateDirectory(_media);
        _h.Media.Mappen.Add(_media);
        _h.Koppel();
        _h.Schakelaars.Zet("subtitles", true);
    }

    public void Dispose() => _h.Dispose();

    private SubtitlesModule Module => _h.Dienst<SubtitlesModule>();

    private PublicatieDienst Dienst => _h.Dienst<PublicatieDienst>();

    private static string Sha(string tekst) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tekst)));

    private static string[] Sleutel() => ["Idempotency-Key: " + Guid.NewGuid().ToString("D")];

    /// <summary>Een video in de mediamap met een item in de nagebootste server; geeft het videopad.</summary>
    private string Video(string naam, Guid? id = null, string? metadataMap = null)
    {
        var pad = Path.Combine(_media, naam + ".mkv");
        File.WriteAllText(pad, "video");
        var itemId = id ?? Guid.NewGuid();
        var n = itemId.ToString("N");
        _server.Items[pad] = new PublicatieItem(itemId, metadataMap ?? Path.Combine(_server.MetadataWortel, "library", n[..2], n), naam, 0, 2, 0);
        _server.UserData[itemId] = new Rij(itemId, 0, false, 0);
        return pad;
    }

    /// <summary>De werker levert een gesynchroniseerde kopie (cache + antwoord); de module neemt haar over als hoofdkopie.</summary>
    private string Kopie(string video, string ondertitelNaam, string inhoud = Srt, bool nl = true)
    {
        var ondertitel = Path.Combine(_media, ondertitelNaam);
        File.WriteAllText(ondertitel, inhoud);
        if (nl)
        {
            Module.NeemOp(new BatchTaak(1, SubtitlesModule.ModuleSlug, SubtitlesModule.InventarisJob, 1, ondertitel, "F3"),
                new JsonObject { ["taal"] = "nl", ["zekerheid"] = 0.99, ["nl_aandeel"] = 1.0, ["cues"] = 1, ["tekens"] = 150 }, _h.Klok.Nu);
        }

        var cache = Path.Combine(_h.Map, "cache", "jelly-leon", "sync", SubtitlesModule.CacheSleutel(video), SubtitlesModule.CacheSleutel(ondertitel) + ".srt");
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        File.WriteAllText(cache, inhoud);
        Assert.True(Module.NeemKopieOp(video, ondertitel, Sha(inhoud), _h.Klok.Nu));
        return SubtitlesModule.KopieId(video, ondertitel);
    }

    private string Gepubliceerd(string video, string taal = "nl") =>
        Path.Combine(_server.Items[video].MetadataMap, _server.Items[video].VideoNaam + ".Gesynchroniseerd." + taal + ".srt");

    private Task Ronde() => Dienst.Controleer(TestContext.Current.CancellationToken);

    private int BestandenInMedia() => Directory.EnumerateFiles(_media, "*", SearchOption.AllDirectories).Count();

    [Fact]
    public async Task TweedePublicatieOverschrijftNiets_NaamEnPlaatsKloppen()
    {
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();

        var doel = Gepubliceerd(video);
        Assert.Equal(Srt, await File.ReadAllTextAsync(doel, TestContext.Current.CancellationToken));
        Assert.StartsWith(_server.MetadataWortel + "/library/", doel, StringComparison.Ordinal);
        Assert.Equal("gepubliceerd", Module.KopieVan(id)!.Status);
        Assert.Equal([_server.Items[video].Id], _server.Ververst);
        var eersteTijd = File.GetLastWriteTimeUtc(doel);

        // Tweede kopie met dezelfde naam (andere bron, andere inhoud): nooit overschrijven.
        var tweede = Kopie(video, "Film.de.srt", Srt + "\n2\n00:00:03,000 --> 00:00:04,000\nAnders\n");
        await Ronde();
        await Ronde();
        Assert.Equal(Srt, await File.ReadAllTextAsync(doel, TestContext.Current.CancellationToken));
        Assert.Equal(eersteTijd, File.GetLastWriteTimeUtc(doel));
        Assert.Equal(("storage_blocked", "naam_bezet"), (Module.KopieVan(tweede)!.Status, Module.KopieVan(tweede)!.Reden));
        Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(doel)!));
        Assert.Single(_server.Ververst);
    }

    [Fact]
    public async Task HoofdkopieKrijgtRevisies_ZelfdeInhoudGeenNieuweRevisie()
    {
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        var eerste = Module.KopieVan(id)!;
        Assert.Equal(1, eerste.Revisie);
        Assert.Equal(Srt, Encoding.UTF8.GetString(Module.Hoofdkopie(eerste)!));
        Assert.True(File.Exists(Path.Combine(Module.KopieMap, id, "r001.srt")));

        var cache = Path.Combine(_h.Map, "cache", "jelly-leon", "sync", SubtitlesModule.CacheSleutel(video), SubtitlesModule.CacheSleutel(Path.Combine(_media, "Film.en.srt")) + ".srt");
        Assert.False(Module.NeemKopieOp(video, Path.Combine(_media, "Film.en.srt"), Sha(Srt), _h.Klok.Nu));
        await File.WriteAllTextAsync(cache, Srt + " ", TestContext.Current.CancellationToken);
        Assert.False(Module.NeemKopieOp(video, Path.Combine(_media, "Film.en.srt"), Sha(Srt), _h.Klok.Nu)); // sha klopt niet met de cache
        Assert.True(Module.NeemKopieOp(video, Path.Combine(_media, "Film.en.srt"), Sha(Srt + " "), _h.Klok.Nu));
        Assert.Equal(2, Module.KopieVan(id)!.Revisie);
        Assert.True(Module.IsRevisie(id, Sha(Srt)));
        Assert.True(Module.IsRevisie(id, Sha(Srt + " ")));

        // Een beschadigde hoofdkopie wordt niet gepubliceerd.
        await File.WriteAllTextAsync(Path.Combine(Module.KopieMap, id, "r002.srt"), "kapot", TestContext.Current.CancellationToken);
        await Ronde();
        Assert.False(File.Exists(Gepubliceerd(video)));
        Assert.Equal("hoofdkopie_beschadigd", Module.KopieVan(id)!.Reden);
    }

    [Fact]
    public async Task A_VideonaamOfKoppelingBuitenHetMetadatapad_Geweigerd()
    {
        var bibs = new[] { _media };
        var map = Path.Combine(_server.MetadataWortel, "library", "ab", "abcd");
        foreach (var naam in new[] { "../Film.Gesynchroniseerd.nl.srt", "sub/Film.srt", ".verborgen.srt", "a\\b.srt", string.Empty })
        {
            Assert.Null(MetadataPublicatie.Doel(map, naam, bibs));
            Assert.Equal(MetadataPublicatie.Uitkomst.Geblokkeerd, MetadataPublicatie.Schrijf(map, naam, "x"u8, bibs));
        }

        // Een koppeling in het metadatapad die naar buiten wijst.
        var buiten = Path.Combine(_h.Map, "buiten");
        Directory.CreateDirectory(buiten);
        Directory.CreateDirectory(Path.Combine(_server.MetadataWortel, "library", "cd"));
        var koppeling = Path.Combine(_server.MetadataWortel, "library", "cd", "cdef");
        Directory.CreateSymbolicLink(koppeling, buiten);
        Assert.Equal(MetadataPublicatie.Uitkomst.Geblokkeerd, MetadataPublicatie.Schrijf(koppeling, "Film.Gesynchroniseerd.nl.srt", "x"u8, bibs));
        Assert.Empty(Directory.EnumerateFileSystemEntries(buiten));

        // Ook via de dienst: een item met een koppeling als metadatamap en een item met een ontsnappende videonaam.
        var video = Video("Film", metadataMap: koppeling);
        var id = Kopie(video, "Film.en.srt");
        var ontsnapt = Video("Ander");
        _server.Items[ontsnapt] = _server.Items[ontsnapt] with { VideoNaam = "../../Ander" };
        var id2 = Kopie(ontsnapt, "Ander.en.srt");
        await Ronde();
        Assert.Equal("storage_blocked", Module.KopieVan(id)!.Status);
        Assert.Equal("storage_blocked", Module.KopieVan(id2)!.Status);
        Assert.Empty(Directory.EnumerateFileSystemEntries(buiten));
        Assert.Empty(_server.Ververst);
    }

    [Fact]
    public async Task B_MetadatapadInMediamap_StorageBlocked_OokMetSaveSubtitlesWithMedia()
    {
        _h.Media.Schrijvend.Add("SaveSubtitlesWithMedia");
        var inMedia = Video("Film", metadataMap: Path.Combine(_media, "metadata"));
        var id = Kopie(inMedia, "Film.en.srt");
        var gewoon = Video("Ander");
        Kopie(gewoon, "Ander.en.srt");
        var voor = BestandenInMedia();

        await Ronde();

        Assert.Equal(("storage_blocked", "metadatapad"), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Reden));
        Assert.Equal(voor, BestandenInMedia());
        Assert.False(Directory.Exists(Path.Combine(_media, "metadata")));
        Assert.True(File.Exists(Gepubliceerd(gewoon)));
        Assert.Null(MetadataPublicatie.Doel(_media, "Film.Gesynchroniseerd.nl.srt", [_media]));
        Assert.Null(MetadataPublicatie.Doel(Path.Combine(_media, "a"), "Film.Gesynchroniseerd.nl.srt", [_media]));
    }

    [Fact]
    public async Task C_BijHold_PublicerenEnDepublicerenVeranderenGeenUserDataRij()
    {
        var video = Video("Film");
        _server.UserData[_server.Items[video].Id] = new Rij(_server.Items[video].Id, 123_450_000, true, 3);
        var id = Kopie(video, "Film.en.srt");
        var voor = _server.UserData.Values.ToList();

        await Ronde();
        Assert.Equal("gepubliceerd", Module.KopieVan(id)!.Status);
        await Dienst.DepubliceerAlles(TestContext.Current.CancellationToken);

        Assert.Equal("gedepubliceerd", Module.KopieVan(id)!.Status);
        Assert.Equal(voor, _server.UserData.Values.ToList());
        Assert.Equal(0, _server.UserDataSchrijfacties);
        Assert.Equal(SelectionGuard.Hold, (await _h.Roep("subtitles.publication")).Json!["remembered_selection_policy"]!.GetValue<string>());
    }

    [Fact]
    public async Task E_HardeEis_VoortgangTijdensDePublicatieBlijftVolledigBehouden()
    {
        var video = Video("Film");
        var item = _server.Items[video].Id;
        _server.UserData[item] = new Rij(item, 10_000_000, false, 1);
        // De voortgangsmelding komt binnen terwijl de refresh van de publicatie loopt.
        _server.BijVerversen = id => _server.UserData[id] = new Rij(id, 987_650_000, true, 2);
        Kopie(video, "Film.en.srt");

        await Ronde();

        Assert.Equal(new Rij(item, 987_650_000, true, 2), _server.UserData[item]);
        Assert.Equal(0, _server.UserDataSchrijfacties);
    }

    [Fact]
    public async Task F_HoldMetSchade_GeenPublicatieWachtOpBeheerder_NulGewijzigdeRijen()
    {
        var video = Video("Film");
        var item = _server.Items[video].Id;
        _server.Keuzes[item] = [1, null, -1]; // audio-index 1 onthouden: na een nieuw extern spoor wijst 1 naar een ander spoor
        var id = Kopie(video, "Film.en.srt");
        var voor = _server.UserData.Values.ToList();

        await Ronde();

        Assert.Equal(("wacht_op_beheerder", "spoorkeuze_zou_verschuiven"), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Reden));
        Assert.False(File.Exists(Gepubliceerd(video)));
        Assert.Equal(voor, _server.UserData.Values.ToList());
        Assert.Empty(_server.Ververst);
        var stand = await _h.Roep("subtitles.publication");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitlePublicatie", stand.Json!));
        Assert.Equal(id, stand.Json!["waiting"]![0]!["translation_id"]!.GetValue<string>());

        // Index vóór de invoegplek (een extern spoor uit de mediamap) en geen keuze (-1) zijn geen schade.
        Assert.False(SelectionGuard.Schade([0, -1, null], 1, 3));
        Assert.True(SelectionGuard.Schade([1], 1, 3));
        Assert.False(SelectionGuard.Schade([3], 1, 3));

        // De beheerder geeft vrij (stock-gedrag geaccepteerd); er wordt nog steeds niets teruggezet in gebruikersgegevens.
        var vrij = await _h.Roep("subtitles.publication.action", "{\"action\":\"release\",\"translation_id\":\"" + id + "\"}", Sleutel());
        Assert.Equal(200, vrij.Status);
        await Ronde();
        Assert.True(File.Exists(Gepubliceerd(video)));
        Assert.Equal(voor, _server.UserData.Values.ToList());
        Assert.Equal(409, (await _h.Roep("subtitles.publication.action", "{\"action\":\"release\",\"translation_id\":\"" + id + "\"}", Sleutel())).Status);
        Assert.Equal(422, (await _h.Roep("subtitles.publication.action", "{\"action\":\"reset\"}", Sleutel())).Status);
    }

    [Fact]
    public async Task G_BestandZonderTokenOfMetAfwijkendeSha_NietVerwijderdEnIncident()
    {
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();
        var doel = Gepubliceerd(video);
        await File.WriteAllTextAsync(doel, "door iemand anders gewijzigd", TestContext.Current.CancellationToken);

        await Dienst.DepubliceerAlles(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(doel));
        Assert.Equal("gepubliceerd", Module.KopieVan(id)!.Status);
        Assert.Equal("verwijderen_geweigerd_sha256", Dienst.Stand.Incident);
        var check = Assert.Single(_h.Diensten.GetServices<IHealthBron>().OfType<SubtitlesHealthBron>().Single().Checks(_h.Klok.Nu), c => c["name"]!.GetValue<string>() == "subtitles.store");
        Assert.Equal("degraded", check["status"]!.GetValue<string>());

        // Zonder markeringstoken in de naam: ook met de juiste inhoud niets verwijderd.
        var zonderToken = Path.Combine(Path.GetDirectoryName(doel)!, "Film.nl.srt");
        await File.WriteAllTextAsync(zonderToken, Srt, TestContext.Current.CancellationToken);
        Module.ZetGepubliceerd(id, _server.Items[video].Id, Path.GetDirectoryName(doel)!, "Film.nl.srt", Sha(Srt), 0, _h.Klok.Nu);
        Module.ZetStaat("incident", null);
        await Dienst.DepubliceerAlles(TestContext.Current.CancellationToken);
        Assert.True(File.Exists(zonderToken));
        Assert.Equal("verwijderen_geweigerd_pad", Dienst.Stand.Incident);
    }

    [Fact]
    public async Task H_TerugzetproefBackupVanSubtitlesDbGeeftDezelfdeInhoud()
    {
        var video = Video("Film");
        Kopie(video, "Film.en.srt");
        Kopie(Video("Ander"), "Ander.en.srt", Srt + "x");
        await Ronde();
        var db = _h.Dienst<JlPaths>().ModuleDb(SubtitlesModule.ModuleSlug);
        var voor = Inhoud(db);

        // Een volgende schemamigratie maakt eerst een gecontroleerde kopie van subtitles.db (F3.4.7).
        var volgende = new JlDatabase(_h.Dienst<JlPaths>(), db, [Jellyfin.Plugin.JellyLeon.Core.Modules.ModuleBasis.InstellingenTabel, .. SubtitlesModule.Migraties,
            "ALTER TABLE kopie ADD COLUMN proef INTEGER;"]);
        volgende.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM kopie"));
        var kopie = Assert.Single(volgende.Kopieen());

        // Terugzetten: de kopie op de plek van de database.
        SqliteConnection.ClearAllPools();
        File.Copy(kopie, db, overwrite: true);
        File.Delete(db + "-wal");
        File.Delete(db + "-shm");
        var na = Inhoud(db);
        Assert.Equal((voor.Kopie, voor.Revisies, voor.Sporen), (na.Kopie, na.Revisies, na.Sporen));
        Assert.Equal(voor.Kopieen, na.Kopieen);
        Assert.Equal(2, na.Kopieen.Count);
        foreach (var (id, revisie, sha) in na.Kopieen)
        {
            Assert.Equal(sha, Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Module.HoofdkopiePad(id, revisie), TestContext.Current.CancellationToken))));
        }
    }

    private static (long Kopie, long Revisies, long Sporen, List<(string Id, int Revisie, string Sha)> Kopieen) Inhoud(string db)
    {
        using var v = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        v.Open();
        long Tel(string tabel)
        {
            using var c = v.CreateCommand();
            c.CommandText = "SELECT COUNT(*) FROM " + tabel;
            return (long)c.ExecuteScalar()!;
        }

        using var lijst = v.CreateCommand();
        lijst.CommandText = "SELECT id, revisie, sha256 FROM kopie ORDER BY id";
        var kopieen = new List<(string, int, string)>();
        using (var r = lijst.ExecuteReader())
        {
            while (r.Read())
            {
                kopieen.Add((r.GetString(0), r.GetInt32(1), r.GetString(2)));
            }
        }

        return (Tel("kopie"), Tel("kopie_revisie"), Tel("sporen"), kopieen);
    }

    [Fact]
    public async Task I_MediaGuardVervangingMetMeerDanVijfProcentWezen_StroomonderbrekerNulVerwijderdIncident()
    {
        var videos = Enumerable.Range(0, 20).Select(i => Video("Film" + i)).ToList();
        foreach (var video in videos)
        {
            Kopie(video, Path.GetFileNameWithoutExtension(video) + ".en.srt");
        }

        await Ronde();
        var bestanden = videos.Select(v => Gepubliceerd(v)).ToList();
        Assert.All(bestanden, b => Assert.True(File.Exists(b)));

        // MediaGuard vervangt twee bestanden; Jellyfin maakt nieuwe items: 2 van de 20 (10 %) wees.
        foreach (var video in videos.Take(2))
        {
            _server.Weg.Add(_server.Items[video].Id);
        }

        await Ronde();

        Assert.All(bestanden, b => Assert.True(File.Exists(b)));
        Assert.Equal((true, "stroomonderbreker_wezen"), Dienst.Stand);
        var stand = (await _h.Roep("subtitles.publication")).Json!;
        Assert.True(stand["frozen"]!.GetValue<bool>());
        Assert.Equal(20, stand["published_files"]!.GetValue<int>());

        // Na controle heft de beheerder de onderbreker op; met één wees op twintig wordt er opnieuw gekoppeld.
        _server.Weg.Remove(_server.Items[videos[1]].Id);
        var oud = Gepubliceerd(videos[0]);
        var nieuwId = Guid.NewGuid();
        var n = nieuwId.ToString("N");
        _server.Items[videos[0]] = _server.Items[videos[0]] with { Id = nieuwId, MetadataMap = Path.Combine(_server.MetadataWortel, "library", n[..2], n) };
        Assert.Equal(200, (await _h.Roep("subtitles.publication.action", "{\"action\":\"unfreeze\"}", Sleutel())).Status);
        await Ronde();
        Assert.False(File.Exists(oud));
        Assert.True(File.Exists(Gepubliceerd(videos[0])));
        Assert.Equal((false, null), Dienst.Stand);
    }

    [Fact]
    public async Task J_NaAllesDepublicerenGeenKopieMeerEnReadbackLeeg_HoofdkopieenBlijven()
    {
        var videos = new[] { Video("Film"), Video("Ander") };
        foreach (var video in videos)
        {
            Kopie(video, Path.GetFileNameWithoutExtension(video) + ".en.srt");
        }

        await Ronde();
        var antwoord = await _h.Roep("subtitles.publication.action", "{\"action\":\"depublish_all\"}", Sleutel());

        Assert.Equal(200, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "SubtitlePublicatie", antwoord.Json!));
        Assert.Equal(0, antwoord.Json!["published_files"]!.GetValue<int>());
        Assert.All(videos, v => Assert.False(File.Exists(Gepubliceerd(v))));
        Assert.Empty(Directory.EnumerateFiles(_server.MetadataWortel, "*.Gesynchroniseerd.*", SearchOption.AllDirectories));
        Assert.All(Module.Kopieen(), k => Assert.NotNull(Module.Hoofdkopie(k)));
        Assert.All(Module.Kopieen(), k => Assert.Equal("gedepubliceerd", k.Status));
    }

    [Fact]
    public async Task ModuleUitViaDeBeheerroute_DepubliceertAlles()
    {
        var video = Video("Film");
        Kopie(video, "Film.en.srt");
        await Ronde();
        Assert.True(File.Exists(Gepubliceerd(video)));
        var lijst = await _h.Roep("modules.list");

        var uit = await _h.Roep("modules.put", "{\"enabled\":false}", [.. Sleutel(), "If-Match: " + lijst.Kop["ETag"]], new() { ["slug"] = "subtitles" });

        Assert.Equal(200, uit.Status);
        Assert.False(_h.Schakelaars.IsAan("subtitles"));
        Assert.False(File.Exists(Gepubliceerd(video)));
        Assert.NotNull(Module.Hoofdkopie(Module.Kopieen().Single()));
    }

    [Fact]
    public async Task GepubliceerdeNaamDraagtDeMarkeringEnNooitEenVlag_OokAlHeeftDeBronEenVlagInDeNaam()
    {
        // S-G4-13: stock leest .default., .forced. en .sdh. in de bestandsnaam als vlag; de publicatienaam bevat die nooit.
        var video = Video("Film");
        var id = Kopie(video, "Film.nl.default.forced.sdh.srt");
        await Ronde();

        var doel = Gepubliceerd(video);
        Assert.True(File.Exists(doel));
        Assert.Equal("Film.Gesynchroniseerd.nl.srt", Path.GetFileName(doel));
        foreach (var vlag in new[] { ".default.", ".forced.", ".sdh.", ".cc.", ".hi." })
        {
            Assert.DoesNotContain(vlag, Path.GetFileName(doel), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal("gepubliceerd", Module.KopieVan(id)!.Status);
    }

    [Fact]
    public async Task MenselijkeNlKomtLater_KopieVerborgenEnHoofdkopieBewaard()
    {
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();
        Assert.True(File.Exists(Gepubliceerd(video)));

        _server.Items[video] = _server.Items[video] with { MenselijkeNl = 1 };
        await Ronde();

        Assert.False(File.Exists(Gepubliceerd(video)));
        Assert.Equal("vervangen_door_menselijk", Module.KopieVan(id)!.Status);
        Assert.NotNull(Module.Hoofdkopie(Module.KopieVan(id)!));
    }

    [Fact]
    public void Configuratieroute_WeigertResetEnRemap_StandaardHold()
    {
        Assert.Equal("hold", new PluginConfiguration().RememberedSelectionPolicy);
        Assert.Equal("hold", JsonSerializer.Deserialize<PluginConfiguration>("{\"RememberedSelectionPolicy\":\"hold\"}")!.RememberedSelectionPolicy);
        foreach (var waarde in new[] { "\"reset\"", "\"remap\"", "null", "1" })
        {
            Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<PluginConfiguration>("{\"RememberedSelectionPolicy\":" + waarde + "}"));
        }
    }

    [Fact]
    public async Task R2_LegeBibliotheeklijstOfMetadatawortelInMediamap_StorageBlocked()
    {
        // De bibliotheek is nog niet geladen (lege lijst) en de metadatawortel ligt in de mediamap: fail-closed.
        _server.MetadataWortel = Path.Combine(_media, "metadata");
        _h.Media.Mappen.Clear();
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        var voor = BestandenInMedia();

        await Ronde();

        Assert.Equal(("te_publiceren", "bibliotheek_onbekend"), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Reden));
        Assert.Equal(voor, BestandenInMedia());
        Assert.Null(MetadataPublicatie.Doel(Path.Combine(_h.Map, "elders"), "Film.Gesynchroniseerd.nl.srt", []));
        Assert.True(MetadataPublicatie.InBibliotheek(_media, [_media]));
        Assert.True(MetadataPublicatie.InBibliotheek(Path.Combine(_media, "metadata"), [_media]));
        Assert.True(MetadataPublicatie.InBibliotheek(Path.Combine(_h.Map, "elders"), []));
        Assert.False(MetadataPublicatie.InBibliotheek(Path.Combine(_h.Map, "elders"), [_media]));

        // Ook met een bekende bibliotheek blijft een metadatawortel in de mediamap geblokkeerd.
        _h.Media.Mappen.Add(_media);
        await Ronde();
        Assert.Equal(("storage_blocked", "metadatapad"), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Reden));
        Assert.Equal(voor, BestandenInMedia());
    }

    [Fact]
    public async Task RV2_LegeLijstBijStart_HerstelZichNiet()
    {
        // Eerste ronde vóór GetVirtualFolders: lege lijst. Daarna geladen: zonder handmatige reset gepubliceerd.
        _h.Media.Mappen.Clear();
        var video = Video("Film");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();
        Assert.Equal(("te_publiceren", "bibliotheek_onbekend"), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Reden));

        _h.Media.Mappen.Add(_media);
        await Ronde();
        await Ronde();
        Assert.Equal("gepubliceerd", Module.KopieVan(id)!.Status);
        Assert.True(File.Exists(Gepubliceerd(video)));
    }

    [Fact]
    public async Task RV2_NaMenselijkeNl_NieuweRevisieWordtWeerGepubliceerd()
    {
        var video = Video("Film");
        var ondertitel = Path.Combine(_media, "Film.en.srt");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();
        var doel = Gepubliceerd(video);
        _server.Items[video] = _server.Items[video] with { MenselijkeNl = 1 };
        await Ronde();
        Assert.False(File.Exists(doel));

        // De werker levert daarna een nieuwe revisie: BG-19c blijft gelden, geen bestand.
        var cache = Path.Combine(_h.Map, "cache", "jelly-leon", "sync", SubtitlesModule.CacheSleutel(video), SubtitlesModule.CacheSleutel(ondertitel) + ".srt");
        var r2 = Srt + "\n2\n00:00:03,000 --> 00:00:04,000\nTwee\n";
        await File.WriteAllTextAsync(cache, r2, TestContext.Current.CancellationToken);
        Assert.True(Module.NeemKopieOp(video, ondertitel, Sha(r2), _h.Klok.Nu));
        await Ronde();
        Assert.False(File.Exists(doel));
        Assert.Equal(("vervangen_door_menselijk", 2), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Revisie));
    }

    [Fact]
    public async Task R2_NieuweRevisieVervangtDePublicatie_EnOntloopt19cNiet()
    {
        var video = Video("Film");
        var ondertitel = Path.Combine(_media, "Film.en.srt");
        var id = Kopie(video, "Film.en.srt");
        await Ronde();
        var doel = Gepubliceerd(video);
        var cache = Path.Combine(_h.Map, "cache", "jelly-leon", "sync", SubtitlesModule.CacheSleutel(video), SubtitlesModule.CacheSleutel(ondertitel) + ".srt");

        // Revisie 2: de oude publicatie gaat veilig weg (sha = gepubliceerd) en r2 komt ervoor in de plaats.
        var r2 = Srt + "\n2\n00:00:03,000 --> 00:00:04,000\nTwee\n";
        await File.WriteAllTextAsync(cache, r2, TestContext.Current.CancellationToken);
        Assert.True(Module.NeemKopieOp(video, ondertitel, Sha(r2), _h.Klok.Nu));
        await Ronde();
        Assert.Equal(r2, await File.ReadAllTextAsync(doel, TestContext.Current.CancellationToken));
        Assert.Equal(("gepubliceerd", 2, Sha(r2)), (Module.KopieVan(id)!.Status, Module.KopieVan(id)!.Revisie, Module.KopieVan(id)!.GepubliceerdSha));

        // Revisie 3 terwijl de spoorkeuze zou verschuiven: r2 blijft staan, maar BG-19c verbergt haar nog steeds.
        var r3 = r2 + "\n3\n00:00:05,000 --> 00:00:06,000\nDrie\n";
        await File.WriteAllTextAsync(cache, r3, TestContext.Current.CancellationToken);
        Assert.True(Module.NeemKopieOp(video, ondertitel, Sha(r3), _h.Klok.Nu));
        _server.Keuzes[_server.Items[video].Id] = [1];
        await Ronde();
        Assert.Equal("wacht_op_beheerder", Module.KopieVan(id)!.Status);
        Assert.Equal(r2, await File.ReadAllTextAsync(doel, TestContext.Current.CancellationToken));
        _server.Items[video] = _server.Items[video] with { MenselijkeNl = 1 };
        await Ronde();
        Assert.False(File.Exists(doel));
        Assert.Equal("vervangen_door_menselijk", Module.KopieVan(id)!.Status);
        Assert.Null(Module.KopieVan(id)!.Map);
    }

    [Fact]
    public async Task R2_VervangsignalenBijDeStroomonderbreker_NaOntdooienVerwerkt()
    {
        var videos = Enumerable.Range(0, 20).Select(i => Video("Film" + i)).ToList();
        foreach (var video in videos)
        {
            Kopie(video, Path.GetFileNameWithoutExtension(video) + ".en.srt");
        }

        await Ronde();

        // MediaGuard vervangt 2 van de 20 op hetzelfde pad (zelfde item, andere inhoud): 10 % > 5 %, bevriezen.
        foreach (var video in videos.Take(2))
        {
            await File.WriteAllTextAsync(video, "vervangen video", TestContext.Current.CancellationToken);
        }

        Dienst.OpVervangen(Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MediaGuardClient.BestandSleutel(videos[0]));
        Dienst.OpVervangen(Jellyfin.Plugin.JellyLeon.Core.MediaGuard.MediaGuardClient.BestandSleutel(videos[1]));
        await Ronde();
        Assert.True(Dienst.Stand.Bevroren);
        Assert.All(videos, v => Assert.True(File.Exists(Gepubliceerd(v))));

        Assert.Equal(200, (await _h.Roep("subtitles.publication.action", "{\"action\":\"unfreeze\"}", Sleutel())).Status);
        await Ronde();

        Assert.Equal((false, null), Dienst.Stand);
        Assert.All(videos.Take(2), v => Assert.False(File.Exists(Gepubliceerd(v))));
        Assert.All(videos.Take(2), v => Assert.Equal(("opnieuw_synchroniseren", "opnieuw_koppelen"), (Module.Kopieen().Single(k => k.Video == v).Status, Module.Kopieen().Single(k => k.Video == v).Reden)));
        Assert.All(videos.Skip(2), v => Assert.True(File.Exists(Gepubliceerd(v))));
        Assert.Null(Module.Staat("vervangen"));
    }

    [Fact]
    public void R2_VerversBouwtAlleenValidationOnlyZonderVervangen()
    {
        MediaBrowser.Controller.Providers.MetadataRefreshOptions? opties = null;
        var providers = new Moq.Mock<MediaBrowser.Controller.Providers.IProviderManager>();
        providers.Setup(p => p.QueueRefresh(Moq.It.IsAny<Guid>(), Moq.It.IsAny<MediaBrowser.Controller.Providers.MetadataRefreshOptions>(), Moq.It.IsAny<MediaBrowser.Controller.Providers.RefreshPriority>()))
            .Callback<Guid, MediaBrowser.Controller.Providers.MetadataRefreshOptions, MediaBrowser.Controller.Providers.RefreshPriority>((_, o, _) => opties = o);
        var server = new JellyfinPublicatieServer(Moq.Mock.Of<MediaBrowser.Controller.Library.ILibraryManager>(), Moq.Mock.Of<MediaBrowser.Controller.Library.IMediaSourceManager>(),
            Moq.Mock.Of<MediaBrowser.Controller.Library.IUserManager>(), Moq.Mock.Of<MediaBrowser.Controller.Library.IUserDataManager>(), providers.Object,
            Moq.Mock.Of<MediaBrowser.Model.IO.IFileSystem>(), Moq.Mock.Of<MediaBrowser.Controller.IServerApplicationPaths>());

        server.Ververs(Guid.NewGuid());

        Assert.NotNull(opties);
        Assert.Equal(MediaBrowser.Controller.Providers.MetadataRefreshMode.ValidationOnly, opties.MetadataRefreshMode);
        Assert.Equal(MediaBrowser.Controller.Providers.MetadataRefreshMode.ValidationOnly, opties.ImageRefreshMode);
        Assert.False(opties.ReplaceAllMetadata);
        Assert.False(opties.ReplaceAllImages);
        providers.Verify(p => p.QueueRefresh(Moq.It.IsAny<Guid>(), Moq.It.IsAny<MediaBrowser.Controller.Providers.MetadataRefreshOptions>(), Moq.It.IsAny<MediaBrowser.Controller.Providers.RefreshPriority>()), Moq.Times.Once);
    }

    [Fact]
    public void R2_ConverterSchrijftAltijdHold()
    {
        var oud = new PluginConfiguration { RememberedSelectionPolicy = "remap" };
        var json = JsonSerializer.Serialize(oud);
        Assert.Contains("\"RememberedSelectionPolicy\":\"hold\"", json, StringComparison.Ordinal);
        Assert.Equal("hold", JsonSerializer.Deserialize<PluginConfiguration>(json)!.RememberedSelectionPolicy);
    }

    internal sealed record Rij(Guid Item, long Positie, bool Gezien, int KeerAfgespeeld);

    private sealed class NepServer : IPublicatieServer
    {
        public string MetadataWortel { get; set; } = string.Empty;

        public Dictionary<string, PublicatieItem> Items { get; } = new(StringComparer.Ordinal);

        public HashSet<Guid> Weg { get; } = [];

        public Dictionary<Guid, List<int?>> Keuzes { get; } = [];

        public Dictionary<Guid, Rij> UserData { get; } = [];

        public List<Guid> Ververst { get; } = [];

        public Action<Guid>? BijVerversen { get; set; }

        /// <summary>Gets het aantal schrijfacties van de plugin in UserData: de interface heeft er geen, dus altijd 0.</summary>
        public int UserDataSchrijfacties => 0;

        public PublicatieItem? Item(string videoPad) => Items.TryGetValue(videoPad, out var item) && !Weg.Contains(item.Id) ? item : null;

        public bool Bestaat(Guid item) => !Weg.Contains(item) && Items.Values.Any(i => i.Id == item);

        public IReadOnlyList<int?> OnthoudenKeuzes(Guid item) => Keuzes.GetValueOrDefault(item) ?? [];

        public void Ververs(Guid item)
        {
            Ververst.Add(item);
            BijVerversen?.Invoke(item);
        }
    }
}
