using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-07 (B03-068, JLT-46 serverdeel): de serverzijdige correctie voor stock-clients. Standaard NO-GO (niets gewijzigd),
/// opt-in per apparaat alleen door een beheerder (E12), alleen beperkend en alleen voor het gekozen apparaat, de vaste
/// uitsluiting van de MediaGuard-afspeeltest en API-sleutels, fail-safe bij een fout, en "alles van F5 verwijderen".
/// </summary>
public sealed class ServerCorrectieTests : IDisposable
{
    private const string Apparaat = "stock-tv-1";
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _ik = Guid.Parse("71717171-3434-4565-8787-909090909096");
    private readonly Guid _beheerder = Guid.Parse("81818181-3434-4565-8787-909090909097");
    private readonly Guid _item = Guid.Parse("91919191-3434-4565-8787-909090909098");

    public ServerCorrectieTests()
    {
        _h.Schakelaars.Zet("devices", true);
        Ik();
        var film = new Movie { Id = _item };
        _h.Bibliotheek.Setup(b => b.GetItemById(_item)).Returns(film);
        _h.Bronnen.Setup(b => b.GetStaticMediaSources(film, false, null)).Returns(() => Bronnen);
    }

    private List<MediaSourceInfo> Bronnen { get; set; } = [Bron("hevc", "smpte2084")];

    private DevicesModule Module => _h.Dienst<DevicesModule>();

    public void Dispose() => _h.Dispose();

    private void Ik(string apparaat = Apparaat) => _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false, ApparaatId: apparaat);

    private void Beheerder() => _h.Sessies.Wie = new SessieIdentiteit(_beheerder, true, false);

    private static MediaSourceInfo Bron(string codec, string? transfer) => new()
    {
        Id = "bron-1",
        Container = "mkv",
        MediaStreams =
        [
            new MediaStream { Type = MediaStreamType.Video, Index = 0, Codec = codec, ColorTransfer = transfer, Height = 2160 },
            new MediaStream { Type = MediaStreamType.Audio, Index = 1, Codec = "eac3", Channels = 6, IsDefault = true },
        ],
    };

    private static string[] Sleutel(string? ifMatch = null) => ifMatch is null
        ? ["Idempotency-Key: " + Guid.NewGuid()]
        : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    /// <summary>Twee mislukte Direct Plays voor mkv/hevc/HDR10 op het eigen apparaat: zonder opt-in alleen een waargenomen regel.</summary>
    private async Task MeldTweeMislukkingen()
    {
        foreach (var sessie in new[] { "s1", "s2" })
        {
            _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
            var body = new JsonObject
            {
                ["play_session_id"] = sessie,
                ["item_id"] = "item-1",
                ["method"] = "DirectPlay",
                ["outcome"] = "decode_error",
                ["first_frame_ms"] = null,
                ["fallback_from"] = null,
                ["combination"] = new JsonObject { ["container"] = "mkv", ["video_codec"] = "hevc", ["video_range"] = "HDR10" },
            }.ToJsonString();
            Assert.Equal(202, (await _h.Roep("playback.outcomes", body, Sleutel())).Status);
        }
    }

    private async Task<Antwoord> ZetCorrectie(string body, string? apparaat = null, string? etag = null)
    {
        var wie = _h.Sessies.Wie;
        Beheerder();
        apparaat ??= Module.ApparaatPseudoniem(Apparaat);
        etag ??= (await _h.Roep("devices.detail", pad: new() { ["deviceId"] = apparaat })).Kop.GetValueOrDefault("ETag") ?? "\"v0\"";
        var antwoord = await _h.Roep("devices.correction", body, Sleutel(etag), new() { ["deviceId"] = apparaat });
        _h.Sessies.Wie = wie;
        return antwoord;
    }

    private async Task Sql(string sql)
    {
        await using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("devices") + ";Pooling=False");
        await v.OpenAsync(TestContext.Current.CancellationToken);
        await using var c = v.CreateCommand();
        c.CommandText = sql;
        await c.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private Task<bool> Corrigeert(object? dto = null, Dictionary<string, object?>? extra = null)
    {
        var argumenten = new Dictionary<string, object?> { ["itemId"] = _item, ["playbackInfoDto"] = dto };
        foreach (var (k, w) in extra ?? [])
        {
            argumenten[k] = w;
        }

        return ActivatorUtilities.CreateInstance<ServerCorrectieFilter>(_h.Diensten).MoetCorrigeren(new DefaultHttpContext().Request, argumenten);
    }

    private sealed class NepDto
    {
        public DeviceProfile? DeviceProfile { get; set; }

        public int? AudioStreamIndex { get; set; }

        public string? MediaSourceId { get; set; }
    }

    [Fact]
    public async Task Standaard_ZonderOptIn_NooitEenCorrectie()
    {
        await MeldTweeMislukkingen();
        Assert.False(Module.HeeftServerCorrectie());
        Assert.False(await Corrigeert());
        var detail = await _h.Roep("devices.self");
        Assert.False((bool)detail.Json!["server_correction"]!);
        Assert.Equal("waargenomen", (string?)detail.Json["rules"]![0]!["state"]);
    }

    [Fact]
    public async Task OptInDoorBeheerder_AlleenHetGekozenApparaatEnAlleenEenPassendeBron()
    {
        await MeldTweeMislukkingen();
        var aan = await ZetCorrectie("""{"server_correction":true}""");
        Assert.Equal(200, aan.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "CorrectieBeheer", aan.Json));
        Assert.True((bool)aan.Json!["server_correction"]!);
        Assert.Single(aan.Json["effective_rules"]!.AsArray());
        var ev = _h.Dienst<JlOutbox>().Lees(0, 100).Events.Single(e => (string?)e!["event_type"] == "media.device_profile.correction_changed");
        Assert.True((bool)ev!["payload"]!["server_correction"]!);

        Assert.True(await Corrigeert());

        // Een ander apparaat (ook van dezelfde gebruiker) blijft ongewijzigd.
        Ik("andere-tv");
        Assert.False(await Corrigeert());
        Ik();

        // Een bron buiten de scope van de regel (H.264 SDR) blijft ongewijzigd.
        Bronnen = [Bron("h264", null)];
        Assert.False(await Corrigeert());
        Bronnen = [Bron("h264", null), Bron("hevc", "smpte2084")];
        Bronnen[1].Id = "bron-2";
        Assert.False(await Corrigeert(extra: new() { ["mediaSourceId"] = "bron-1" }));
        Assert.True(await Corrigeert(new NepDto { MediaSourceId = "bron-2" }));

        // Een containerlijst van upstream: zoals de item-DTO, de extensie als die in de lijst staat, anders de eerste naam.
        Bronnen = [Bron("hevc", "smpte2084")];
        (Bronnen[0].Container, Bronnen[0].Path) = ("webm,mkv", "/media/film.mkv");
        Assert.True(await Corrigeert());
        Bronnen[0].Path = "/media/film.webm";
        Assert.False(await Corrigeert());
        (Bronnen[0].Container, Bronnen[0].Path) = ("mkv,webm", null);
        Assert.True(await Corrigeert());
        Assert.Equal("mp4", ServerCorrectie.Container("mov,mp4,m4a", "/m/a.MP4"));
        Assert.Equal("mov", ServerCorrectie.Container("mov,mp4,m4a", "/m/a.mkv"));
        Assert.Equal("mkv", ServerCorrectie.Container("mkv", "/m/a.mp4"));
        Assert.Null(ServerCorrectie.Container(null, "/m/a.mp4"));

        // Uitzetten: meteen weer ongewijzigd (de cache vervalt).
        Assert.Equal(200, (await ZetCorrectie("""{"server_correction":false}""")).Status);
        Assert.False(await Corrigeert());
    }

    [Fact]
    public async Task VasteUitsluiting_MediaGuardProfielApiSleutelEnModuleUit()
    {
        await MeldTweeMislukkingen();
        Assert.Equal(200, (await ZetCorrectie("""{"server_correction":true}""")).Status);
        Assert.True(await Corrigeert(new NepDto { DeviceProfile = new DeviceProfile { Name = "Ander profiel" } }));

        // I4 (HARDE EIS): de profielnaam van de MediaGuard-afspeeltest, ook met opt-in en een passende regel.
        Assert.False(await Corrigeert(new NepDto { DeviceProfile = new DeviceProfile { Name = DevicesModule.MediaGuardProfiel } }));

        // Een API-sleutel (geen gebruiker, geen apparaat): altijd uitgesloten.
        _h.Sessies.Wie = new SessieIdentiteit(null, true, false);
        Assert.False(await Corrigeert());
        Ik();

        _h.Schakelaars.Zet("devices", false);
        Assert.False(await Corrigeert());
    }

    [Fact]
    public async Task E12_Foutpaden()
    {
        await MeldTweeMislukkingen();
        var pseudoniem = Module.ApparaatPseudoniem(Apparaat);

        // Geen beheerder: 403. Onbekend apparaat: 404. Lege body: 422. Verouderde ETag: 412.
        Assert.Equal(403, (await _h.Roep("devices.correction", """{"server_correction":true}""", Sleutel("\"v0\""), new() { ["deviceId"] = pseudoniem })).Status);
        Assert.Equal(404, (await ZetCorrectie("""{"server_correction":true}""", "o_" + new string('0', 32), "\"v0\"")).Status);
        Assert.Equal(422, (await ZetCorrectie("{}")).Status);
        Assert.Equal(412, (await ZetCorrectie("""{"server_correction":true}""", etag: "\"v999\"")).Status);

        // Een Jelly Leon-client (rol uit de probe) is geen stock-client: 409 not_stock_client.
        await Sql("UPDATE device_profile SET rol = 'jelly_leon_app'");

        var geen = await ZetCorrectie("""{"server_correction":true}""");
        Assert.Equal(409, geen.Status);
        Assert.Equal("not_stock_client", geen.Reden);

        // Een MediaGuard-apparaat: 409 device_excluded, ook voor alleen client_advice.
        await Sql("UPDATE device_profile SET rol = 'unknown', client = 'MediaGuard'");

        var uit = await ZetCorrectie("""{"client_advice":true}""");
        Assert.Equal(409, uit.Status);
        Assert.Equal("device_excluded", uit.Reden);
        Assert.False(await Corrigeert());
    }

    [Fact]
    public async Task Filter_AlleenDeDoelactiesEnBijEenFoutOngewijzigd()
    {
        await MeldTweeMislukkingen();
        Assert.Equal(200, (await ZetCorrectie("""{"server_correction":true}""")).Status);
        var filter = ActivatorUtilities.CreateInstance<ServerCorrectieFilter>(_h.Diensten);

        async Task<IDictionary<string, object?>> Draai(string methode)
        {
            var actie = new ControllerActionDescriptor
            {
                ControllerTypeInfo = typeof(Jellyfin.Api.Controllers.MediaInfoController).GetTypeInfo(),
                MethodInfo = typeof(Jellyfin.Api.Controllers.MediaInfoController).GetMethod(methode)!,
            };
            var http = new DefaultHttpContext { RequestServices = _h.Diensten };
            var context = new ActionExecutingContext(new ActionContext(http, new RouteData(), actie), [], new Dictionary<string, object?> { ["itemId"] = _item }, new object());
            var gelopen = false;
            await filter.OnActionExecutionAsync(context, () =>
            {
                gelopen = true;
                return Task.FromResult(new ActionExecutedContext(context, [], new object()));
            });
            Assert.True(gelopen);
            return context.ActionArguments;
        }

        Assert.Equal(false, (await Draai("GetPostedPlaybackInfo"))[ServerCorrectie.Argument]);
        Assert.Equal(false, (await Draai("OpenLiveStream"))[ServerCorrectie.Argument]);
        Assert.False((await Draai("GetPlaybackInfo")).ContainsKey(ServerCorrectie.Argument));

        // I5: een fout bij het opzoeken laat de argumenten ongewijzigd en de actie loopt.
        _h.Bronnen.Setup(b => b.GetStaticMediaSources(It.IsAny<BaseItem>(), false, null)).Throws(new IOException("weg"));
        Assert.False((await Draai("GetPostedPlaybackInfo")).ContainsKey(ServerCorrectie.Argument));
    }

    [Fact]
    public void Registratie_PreciesEenGlobaalFilter()
    {
        var filters = _h.Dienst<IOptions<MvcOptions>>().Value.Filters.OfType<TypeFilterAttribute>().Where(f => f.ImplementationType == typeof(ServerCorrectieFilter));
        Assert.Single(filters);
    }

    [Fact]
    public async Task AllesVanF5Verwijderen_WistOokGpuTabellenEnNoemtDeRestanten()
    {
        await MeldTweeMislukkingen();
        Assert.Equal(200, (await ZetCorrectie("""{"server_correction":true}""")).Status);
        Module.ZetGpuToewijzingen([new GpuToewijzing("0000:00:02.0", "/dev/dri/renderD128", "planner", _h.Klok.Nu)]);
        Module.BewaarEncodingBackup("b1", [1, 2, 3], new string('a', 64), _h.Klok.Nu);
        Beheerder();
        Assert.Equal(200, (await _h.Roep("devices.export")).Status);
        var export = Path.Combine(_h.Dienst<JlPaths>().ModuleDir("devices"), "beheerexport.json");
        var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(export, TestContext.Current.CancellationToken)));
        var body = new JsonObject { ["export_sha256"] = sha }.ToJsonString();

        var proef = await _h.Roep("devices.remove_all", body, Sleutel());
        Assert.Equal(200, proef.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ModuleWisAllesResultaat", proef.Json));
        Assert.False((bool)proef.Json!["applied"]!);
        Assert.Equal(1, (long)proef.Json["also_removed"]!["gpu_mapping"]!);
        Assert.Single(Module.GpuToewijzingen());

        var echt = await _h.Roep("devices.remove_all", body, Sleutel(), query: "dry_run=false");
        Assert.Equal(200, echt.Status);
        Assert.True((bool)echt.Json!["applied"]!);
        Assert.Equal(DevicesModule.Restanten.Length, echt.Json["remaining"]!.AsArray().Count);
        Assert.Empty(Module.GpuToewijzingen());
        Assert.Null(Module.EncodingBackup("b1"));
        Assert.False(Module.HeeftServerCorrectie());
        Ik();
        Assert.False(await Corrigeert());

        // Zonder (actuele) export: 409 export_required, niets gewist.
        Beheerder();
        var zonder = await _h.Roep("devices.remove_all", new JsonObject { ["export_sha256"] = new string('0', 64) }.ToJsonString(), Sleutel(), query: "dry_run=false");
        Assert.Equal(409, zonder.Status);
    }
}
