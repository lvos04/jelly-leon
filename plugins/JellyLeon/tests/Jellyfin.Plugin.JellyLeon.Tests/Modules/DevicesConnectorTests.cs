using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Configuration;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-18 (B03-069 serverdeel, JLT-48 deel Hub): connector-items device, playback_stats en gpu_lane per apparaatklasse en rol, group_by=device
/// geeft de Hub 403, en het Android TV-rapport uit de logmap wordt alleen-lezend en alleen binnen het opruimvenster gelezen (health-check
/// clientlog.reports). Alleen nagebootste sessies, een tijdelijke logmap en de Hub-simulator.
/// </summary>
public sealed class DevicesConnectorTests : IDisposable
{
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private static readonly Dictionary<string, string> _schema = new() { ["device"] = "DeviceItem", ["playback_stats"] = "PlaybackStatsItem", ["gpu_lane"] = "GpuLaneItem" };
    private static readonly Guid _gebruiker = Guid.Parse("31313131-3434-4565-8787-909090909092");
    private const string Rapport = "---\nclient: Jellyfin for Android TV\nclient_version: 0.19.10\nclient_repository: https://github.com/jellyfin/jellyfin-androidtv\n"
        + "type: media_capabilities_report\nformat: markdown\n---\n\n- Device model: Woonkamer-tv\n";

    private readonly ServerConfiguration _config = new() { AllowClientLogUpload = true, LogFileRetentionDays = 3 };
    private readonly string _logmap;
    private readonly Harnas _h;

    public DevicesConnectorTests()
    {
        _logmap = Directory.CreateTempSubdirectory("jl-logmap-").FullName;
        var paden = new Mock<IApplicationPaths>();
        paden.SetupGet(p => p.LogDirectoryPath).Returns(_logmap);
        var config = new Mock<IServerConfigurationManager>();
        config.SetupGet(c => c.Configuration).Returns(_config);
        config.SetupGet(c => c.CommonApplicationPaths).Returns(paden.Object);
        _h = new Harnas(extraDiensten: d => d.AddSingleton(config.Object));
        _h.Schakelaars.Zet("devices", true);
        _h.Koppel();
    }

    public void Dispose()
    {
        _h.Dispose();
        Directory.Delete(_logmap, true);
    }

    private string Token => _h.Hub.Token(_h.Klok.Nu);

    private DevicesModule Module => _h.Dienst<DevicesModule>();

    private void Speel(string apparaat, string client, string sessie, string methode, bool hardware = false)
    {
        Module.RegistreerStart([_gebruiker], apparaat, sessie, methode, hardware, _h.Klok.Nu);
        Module.RegistreerWaarneming(_gebruiker, apparaat, client, "1.0", sessie, "item-" + sessie,
            new Waarneming(methode, Combinatie.Leeg, string.Empty, hardware, null, methode != "transcode", methode == "transcode"), _h.Klok.Nu);
    }

    private void ZetRol(string apparaat, string rol) => ZetRol(_h, apparaat, rol);

    private static void ZetRol(Harnas h, string apparaat, string rol)
    {
        using var v = new SqliteConnection("Data Source=" + h.Dienst<JlPaths>().ModuleDb("devices") + ";Pooling=False");
        v.Open();
        using var opdracht = v.CreateCommand();
        opdracht.CommandText = "UPDATE device_profile SET rol = $r WHERE apparaat = $a";
        opdracht.Parameters.AddWithValue("$r", rol);
        opdracht.Parameters.AddWithValue("$a", h.Dienst<DevicesModule>().ApparaatPseudoniem(apparaat));
        Assert.Equal(1, opdracht.ExecuteNonQuery());
    }

    // Rol blijft de rol die RegistreerWaarneming oplevert (unknown: een stock-app stuurt geen proberapport); alleen met `rol` wordt hij gezet.
    private void AndroidTv(Harnas? h = null, string? rol = null)
    {
        h ??= _h;
        var module = h.Dienst<DevicesModule>();
        module.RegistreerStart([_gebruiker], "tv", "sessie-tv", "direct_play", false, h.Klok.Nu);
        module.RegistreerWaarneming(_gebruiker, "tv", "Android TV", "1.0", "sessie-tv", "item-tv", new Waarneming("direct_play", Combinatie.Leeg, string.Empty, false, null, true, false), h.Klok.Nu);
        if (rol is not null)
        {
            ZetRol(h, "tv", rol);
        }
    }

    private string Schrijf(string naam, string inhoud, TimeSpan leeftijd)
    {
        var pad = Path.Combine(_logmap, naam);
        File.WriteAllText(pad, inhoud);
        File.SetLastWriteTimeUtc(pad, (_h.Klok.Nu - leeftijd).UtcDateTime);
        return pad;
    }

    // Lijst, inhoud (SHA-256), grootte en wijzigtijd van elk bestand in de logmap.
    private List<string> Afdruk() => Directory.EnumerateFileSystemEntries(_logmap).Order(StringComparer.Ordinal)
        .Select(p => p + "|" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) + "|" + new FileInfo(p).Length + "|" + File.GetLastWriteTimeUtc(p).Ticks)
        .ToList();

    private JsonObject Check() =>
        Assert.Single(_h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["checks"]!.AsArray(), c => (string?)c!["name"] == ClientLogRapporten.CheckNaam)!.AsObject();

    [Fact]
    public async Task Schema_DrieItemtypenAlleenAantallenKlassenEnOndoorzichtigeIds()
    {
        Speel("TV Woonkamer van Leon", "Android TV", "sessie-1", "transcode", hardware: true);
        Speel("Telefoon van Leon", "Jellyfin Android", "sessie-2", "direct_play");
        Speel("Laptop Zolder", "Jellyfin Web", "sessie-3", "direct_stream");
        Speel("Tweede tv", "Android TV", "sessie-4", "direct_play");
        ZetRol("TV Woonkamer van Leon", "stock_native");
        ZetRol("Tweede tv", "stock_native");

        foreach (var (type, schema) in _schema)
        {
            var antwoord = await _h.RoepHub("connector.items", Token, query: "type=" + type);
            Assert.Equal(200, antwoord.Status);
            Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ItemsPagina", antwoord.Json));
            var items = antwoord.Json!["items"]!.AsArray();
            Assert.NotEmpty(items);
            foreach (var item in items)
            {
                // Exacte veldenset (V-046): het schema heeft additionalProperties false en alle velden verplicht.
                Assert.Empty(SchemaControle.Afwijkingen(_openapi, schema, item));
                Assert.Equal(_openapi["components"]!["schemas"]![schema]!["required"]!.AsArray().Select(r => (string)r!).Order(), item!.AsObject().Select(p => p.Key).Order());
            }

            var tekst = antwoord.Json.ToJsonString();
            foreach (var verboden in new[] { "Woonkamer", "Leon", "Telefoon", "Laptop", "Zolder", "Tweede", "Android", "Jellyfin", "sessie-", "item-", _gebruiker.ToString("N"), _gebruiker.ToString("D"), _h.Map, _logmap })
            {
                Assert.DoesNotContain(verboden, tekst, StringComparison.OrdinalIgnoreCase);
            }

            // Geen tijdstip per apparaat: alleen observed_at, gelijk aan het moment van de aanvraag.
            Assert.All(items, i => Assert.Equal(antwoord.Json["observed_at"]!.GetValue<string>(), (string)i!["observed_at"]!));
        }

        var apparaten = (await _h.RoepHub("connector.items", Token, query: "type=device")).Json!["items"]!.AsArray();
        Assert.Equal(
            ["browser|unknown|1", "mobile|unknown|1", "tv|stock_native|2"],
            apparaten.Select(a => $"{a!["device_class"]}|{a["role"]}|{a["devices"]}"));
        Assert.Equal(apparaten.Count, apparaten.Select(a => (string)a!["id"]!).Distinct().Count());

        var stats = (await _h.RoepHub("connector.items", Token, query: "type=playback_stats")).Json!["items"]!.AsArray();
        var tv = Assert.Single(stats, s => (string?)s!["device_class"] == "tv")!;
        Assert.Equal((2L, 1L, 1L, 1L), (tv["sessies"]!.GetValue<long>(), tv["transcodes"]!.GetValue<long>(), tv["hardware_transcodes"]!.GetValue<long>(), tv["direct_play"]!.GetValue<long>()));
        Assert.Equal(4, stats.Sum(s => s!["sessies"]!.GetValue<long>()));

        // Na 24 uur valt het venster leeg: geen spoor in de tijd.
        _h.Klok.Nu = _h.Klok.Nu.AddHours(25);
        Assert.Empty(Module.Items("playback_stats", _h.Klok.Nu));
    }

    [Fact]
    public async Task A_ZonderPin401NotLinked_B_RolKind403()
    {
        using var zonderPin = new Harnas();
        zonderPin.Schakelaars.Zet("devices", true);
        foreach (var type in _schema.Keys)
        {
            var geweigerd = await zonderPin.RoepHub("connector.items", zonderPin.Hub.Token(zonderPin.Klok.Nu), query: "type=" + type);
            Assert.Equal((401, "unauthorized", "not_linked"), (geweigerd.Status, geweigerd.Code, geweigerd.Reden));

            var kind = await _h.RoepHub("connector.items", _h.Hub.Token(_h.Klok.Nu, "kind"), query: "type=" + type);
            Assert.Equal((403, "forbidden", "role_kind"), (kind.Status, kind.Code, kind.Reden));
        }
    }

    [Theory]
    [InlineData("type=device&group_by=device")]
    [InlineData("type=playback_stats&group_by=device")]
    [InlineData("type=gpu_lane&group_by=device")]
    [InlineData("type=playback_stats&group_by=DEVICE")]
    [InlineData("type=playback_stats&group_by=role&group_by=device")]
    [InlineData("type=onbekend&group_by=device")]
    public async Task C_GroupByDevice403VoorDeHub(string query)
    {
        Speel("TV Woonkamer", "Android TV", "sessie-1", "direct_play");
        var antwoord = await _h.RoepHub("connector.items", Token, query: query);
        Assert.Equal((403, "forbidden", "group_by_device"), (antwoord.Status, antwoord.Code, antwoord.Reden));
        Assert.Null(antwoord.Json!["items"]);

        var ander = await _h.RoepHub("connector.items", Token, query: "type=device&group_by=client");
        Assert.Equal((422, "validation_error"), (ander.Status, ander.Code));
    }

    [Fact]
    public async Task D_UploadUitIsUnavailableEnNooitGezond()
    {
        AndroidTv();
        Schrijf("upload_Android TV_0.19.10_20261111095000_a.log", Rapport, TimeSpan.FromHours(1));
        Assert.Equal("healthy", (string?)Check()["status"]);

        _config.AllowClientLogUpload = false;
        var check = Check();
        Assert.Equal("unknown", (string?)check["status"]);
        Assert.NotEqual("healthy", (string?)check["status"]);
        Assert.Equal(("unavailable", "upload_uit", "rapport niet beschikbaar"), ((string?)check["detail"]!["state"], (string?)check["detail"]!["reason"], (string?)check["detail"]!["message"]));
        Assert.NotEqual("healthy", (string?)_h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["status"]);

        var status = await _h.Roep("devices.status");
        Assert.Equal(200, status.Status);
        Assert.Equal(("unavailable", "rapport niet beschikbaar"), ((string?)status.Json!["client_report"]!["state"], (string?)status.Json["client_report"]!["message"]));

        // Zonder serverinstellingen ook nooit gezond.
        using var zonder = new Harnas();
        zonder.Schakelaars.Zet("devices", true);
        AndroidTv(zonder);

        var onbekend = Assert.Single(zonder.Dienst<ConnectorService>().Health(zonder.Klok.Nu)["checks"]!.AsArray(), c => (string?)c!["name"] == ClientLogRapporten.CheckNaam)!;
        Assert.Equal(("unknown", "instellingen_onbekend"), ((string?)onbekend["status"], (string?)onbekend["detail"]!["reason"]));

        // Module uit: geen check.
        _h.Schakelaars.Zet("devices", false);
        Assert.DoesNotContain(_h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["checks"]!.AsArray(), c => (string?)c!["name"] == ClientLogRapporten.CheckNaam);
    }

    [Fact]
    public void E_RapportBuitenHetOpruimvensterWordtNietGelezenEnGeeftGeenFout()
    {
        AndroidTv();
        // Geldig rapport, maar ouder dan LogFileRetentionDays (3): telt niet mee, dus is niet gelezen.
        Schrijf("upload_Android TV_0.19.10_20261107000000_b.log", Rapport, TimeSpan.FromDays(4));
        var stand = _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu);
        Assert.Equal(("unavailable", "geen_rapport_in_venster", 0), ((string?)stand["state"], (string?)stand["reason"], stand["reports"]!.GetValue<int>()));
        Assert.Equal("healthy", (string?)Check()["status"]); // geen handmatige upload is geen storing (geen vals Hub-incident)

        // Een ander logbestand of een upload zonder rapportkop telt niet; een rapport binnen het venster wel.
        Schrijf("log_20261111.log", Rapport, TimeSpan.FromMinutes(5));
        Schrijf("upload_Jellyfin Web_10.11.0_20261111095500_c.log", "gewone clientlog\n", TimeSpan.FromMinutes(5));
        Assert.Equal(0, _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu)["reports"]!.GetValue<int>());
        Schrijf("upload_Android TV_0.19.10_20261111095900_d.log", Rapport.Replace("\n", "\r\n", StringComparison.Ordinal), TimeSpan.FromDays(2));
        Assert.Equal(1, _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu)["reports"]!.GetValue<int>());

        // Een kleiner venster (instelling van de server) laat het rapport weer buiten beschouwing.
        _config.LogFileRetentionDays = 1;
        Assert.Equal("geen_rapport_in_venster", (string?)_h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu)["reason"]);

        // Logmap weg: onleesbaar (null), niet "geen rapport".
        Assert.Null(ClientLogRapporten.Tel(Path.Combine(_logmap, "bestaat-niet"), _h.Klok.Nu.UtcDateTime));
        Assert.Null(ClientLogRapporten.Tel(null, _h.Klok.Nu.UtcDateTime));
    }

    [Fact]
    public void ExtremeBewaartermijnGeeftGeenFout()
    {
        AndroidTv();
        foreach (var dagen in new[] { int.MaxValue, int.MinValue, -5 })
        {
            _config.LogFileRetentionDays = dagen;
            var stand = _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu);
            Assert.NotNull(stand["state"]);
            Assert.NotNull(_h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["status"]);
        }
    }

    [Fact]
    public void B1_TotaalstandBlijftHealthyZonderRapport_MaarUploadUitMetAndroidTvIsUnknown()
    {
        // media_mount hangt van het echte mountinfo af en is in de test unknown; daarom: de totaalstand is gelijk aan de slechtste van alle ANDERE checks.
        string[] rang = ["healthy", "unknown", "degraded", "down"];
        string Andere() => _h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["checks"]!.AsArray().Where(c => (string?)c!["name"] != ClientLogRapporten.CheckNaam)
            .Select(c => (string)c!["status"]!).MaxBy(x => Array.IndexOf(rang, x))!;
        string Totaal() => (string)_h.Dienst<ConnectorService>().Health(_h.Klok.Nu)["status"]!;

        // (1) Zonder Android TV-apparaat en zonder rapport, upload aan of uit: healthy, detail not_applicable.
        foreach (var upload in new[] { true, false })
        {
            _config.AllowClientLogUpload = upload;
            Assert.Equal(("healthy", "not_applicable"), ((string?)Check()["status"], (string?)Check()["detail"]!["state"]));
            Assert.Equal(Andere(), Totaal());
        }

        // (2) Met stock Android TV en upload uit: unknown + unavailable, nooit healthy.
        AndroidTv();
        _config.AllowClientLogUpload = false;
        Assert.Equal(("unknown", "unavailable"), ((string?)Check()["status"], (string?)Check()["detail"]!["state"]));
        Assert.NotEqual("healthy", (string?)Check()["status"]);

        // (3) Met stock Android TV, upload aan, geen recent rapport: unavailable maar de totaalstand blijft healthy.
        _config.AllowClientLogUpload = true;
        var check = Check();
        Assert.Equal(("healthy", "unavailable", "rapport niet beschikbaar"), ((string?)check["status"], (string?)check["detail"]!["state"], (string?)check["detail"]!["message"]));
        Assert.Equal(Andere(), Totaal());
    }

    [Fact]
    public void AndroidTvMetJellyLeonRolIsNietVanToepassing()
    {
        AndroidTv(rol: "jelly_leon_app");
        _config.AllowClientLogUpload = false;
        Assert.Equal(("healthy", "not_applicable", "geen_android_tv"), ((string?)Check()["status"], (string?)Check()["detail"]!["state"], (string?)Check()["detail"]!["reason"]));
    }

    [Fact]
    public async Task OnbereikbareDevicesDbGeeftUnknownEnGeenFout()
    {
        AndroidTv();
        Assert.Equal(200, (await _h.Roep("devices.status")).Status);
        await File.WriteAllTextAsync(_h.Dienst<JlPaths>().ModuleDb("devices"), "geen sqlite", TestContext.Current.CancellationToken);
        var check = Check();
        Assert.Equal(("unknown", "unavailable", "opslag_onbeschikbaar"), ((string?)check["status"], (string?)check["detail"]!["state"], (string?)check["detail"]!["reason"]));
        Assert.Equal(503, (await _h.Roep("devices.status")).Status); // nette storage_unavailable, geen onbehandelde fout
    }

    [Fact]
    public void ClientnaamMetIosAlsDeelstringIsGeenMobiel()
    {
        Speel("a1", "studios", "s1", "direct_play");
        Speel("a2", "Kodios", "s2", "direct_play");
        Speel("a3", "Jellyfin iOS", "s3", "direct_play");
        Speel("a4", "Swiftfin-ios", "s4", "direct_play");
        Speel("a5", "Jellyfin Mobile (iOS)", "s5", "direct_play");
        Speel("a6", "Swiftfin.ios", "s6", "direct_play");
        var klassen = Module.Items("device", _h.Klok.Nu).ToDictionary(i => (string)i["device_class"]!, i => i["devices"]!.GetValue<long>());
        Assert.Equal(4, klassen["mobile"]);
        Assert.Equal(2, klassen["other"]);
    }

    [Fact]
    public async Task F_LogmapNaDeTestByteGelijk()
    {
        AndroidTv();
        Schrijf("upload_Android TV_0.19.10_20261111095000_a.log", Rapport, TimeSpan.FromHours(1));
        Schrijf("upload_Android TV_0.19.10_20261107000000_b.log", Rapport, TimeSpan.FromDays(4));
        Schrijf("log_20261111.log", "serverlog\n", TimeSpan.FromMinutes(1));
        Schrijf("upload_Jellyfin Web_10.11.0_20261111095500_c.log", "gewone clientlog\n", TimeSpan.FromMinutes(1));
        var voor = Afdruk();

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(1, _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu)["reports"]!.GetValue<int>());
            Assert.Equal(200, (await _h.RoepHub("connector.health", Token)).Status);
            Assert.Equal(200, (await _h.Roep("devices.status")).Status);
        }

        // Ook terwijl de server een rapport nog open heeft om te schrijven: lezen mag, niets blokkeert of verandert.
        await using (new FileStream(Path.Combine(_logmap, "upload_Android TV_0.19.10_20261111095000_a.log"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            Assert.Equal(1, _h.Dienst<ClientLogRapporten>().Stand(_h.Klok.Nu)["reports"]!.GetValue<int>());
        }

        Assert.Equal(voor, Afdruk());
    }

    [Fact]
    public async Task ProposeApplyRollback_Geven501()
    {
        foreach (var route in new[] { "connector.propose", "connector.apply", "connector.rollback" })
        {
            var antwoord = await _h.RoepHub(route, Token, body: "{}");
            Assert.Equal((501, "capability_unavailable"), (antwoord.Status, antwoord.Code));
        }
    }
}
