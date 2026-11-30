using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Data.Sqlite;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>S-G4-05 (B03-065, serverdeel): proberapport (E2), advies met ETag (E1), opt-in (E8b) en rolbepaling.</summary>
public sealed class DevicesProbeAdviesTests : IDisposable
{
    private const string Rapport = """
        {"suite_version":"1.0","client":{"name":"Jelly Leon Web","version":"2.1.0","role":"official_app_serverweb","layout":"tv"},
         "results":[{"config":{"type":"media-source","content_type":"video/mp4; codecs=\"hvc1\"","width":3840,"height":2160,"framerate":23.976,"bitrate":40000000,
           "hdr_metadata_type":"smpteSt2086","color_gamut":"rec2020","transfer_function":"pq"},"supported":true,"smooth":true,"power_efficient":null,"method":"mediaCapabilities"}],
         "display":{"dynamic_range_high":true,"color_gamut":"p3","width_px":3840,"height_px":2160},
         "audio":{"max_channel_count":6,"passthrough":["eac3"]},"subtitles":{"canvas2d":true,"libass":false},
         "measured_at":"2026-11-30T10:00:00Z"}
        """;

    private static readonly System.Text.Json.Nodes.JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _ik = Guid.Parse("41414141-3434-4565-8787-909090909093");

    public DevicesProbeAdviesTests()
    {
        _h.Schakelaars.Zet("devices", true);
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false, ApparaatId: "tv-woonkamer-1");
    }

    public void Dispose() => _h.Dispose();

    private static string[] Sleutel(string? ifMatch = null, string? sleutel = null) => ifMatch is null
        ? ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid().ToString())]
        : ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid().ToString()), "If-Match: " + ifMatch];

    private long Getal(string sql)
    {
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("devices") + ";Mode=ReadOnly;Pooling=False");
        v.Open();
        using var c = v.CreateCommand();
        c.CommandText = sql;
        return Convert.ToInt64(c.ExecuteScalar() ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task GeldigRapport_WordtOpgeslagenEnZetDeRol()
    {
        var voor = await _h.Roep("devices.self.advice");
        Assert.Equal(200, voor.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Advies", voor.Json));
        Assert.Equal("unknown", (string?)voor.Json!["role"]);
        Assert.False((bool)voor.Json["advice_active"]!);

        var antwoord = await _h.Roep("devices.self.probe", Rapport, Sleutel());
        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ProbeOntvangen", antwoord.Json));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_capability"));

        var zelf = await _h.Roep("devices.self");
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ApparaatZelf", zelf.Json));
        Assert.Equal("official_app_serverweb", (string?)zelf.Json!["role"]);

        // Officiële app zonder opt-in: geen advies; een gemelde onbekende rol telt als stock.
        var advies = await _h.Roep("devices.self.advice");
        Assert.Equal("official_app_serverweb", (string?)advies.Json!["role"]);
        Assert.False((bool)advies.Json["advice_active"]!);
        var vreemd = await _h.Roep("devices.self.advice", query: "role=hacker");
        Assert.Equal(("unknown", false), ((string?)vreemd.Json!["role"], (bool)vreemd.Json["advice_active"]!));
        // R-TECH-1: een gemelde rol gaat niet vóór de opgeslagen rol; een probe vragen mag wel.
        var web = await _h.Roep("devices.self.advice", query: "role=jelly_leon_web&client_version=2.1.0");
        Assert.Equal((false, false), ((bool)web.Json!["advice_active"]!, (bool)web.Json["probe_requested"]!));
        var nieuw = await _h.Roep("devices.self.advice", query: "role=jelly_leon_web&client_version=2.2.0");
        Assert.True((bool)nieuw.Json!["probe_requested"]!);
        Assert.Equal(422, (await _h.Roep("devices.self.advice", query: "client_version=" + new string('x', 65))).Status);

        // Hooguit één per minuut; daarna gaat het weer, en per apparaat blijven de laatste drie.
        Assert.Equal(429, (await _h.Roep("devices.self.probe", Rapport, Sleutel())).Status);
        for (var i = 0; i < 4; i++)
        {
            _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
            Assert.Equal(202, (await _h.Roep("devices.self.probe", Rapport, Sleutel())).Status);
        }

        Assert.Equal(DevicesModule.ProbesPerApparaat, Getal("SELECT COUNT(*) FROM playback_capability"));
        Assert.Equal(DevicesModule.ProbesPerApparaat + 2, _h.Dienst<DevicesModule>().VerwijderGebruiker(_ik)); // drie probes, het HDR10-voorstel en het profiel
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_capability"));
    }

    [Fact]
    public async Task Advies_EtagIsStabielEnWijzigtNaOptIn_NooitEen3xx()
    {
        await _h.Roep("devices.self.probe", Rapport, Sleutel());
        var eerste = await _h.Roep("devices.self.advice");
        var tweede = await _h.Roep("devices.self.advice", kop: ["If-None-Match: " + eerste.Kop["ETag"]]);
        Assert.Equal(200, tweede.Status);
        Assert.Equal(eerste.Kop["ETag"], tweede.Kop["ETag"]);
        Assert.False(tweede.Kop.ContainsKey("Location"));

        var zelf = await _h.Roep("devices.self");
        var aan = await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel(zelf.Kop["ETag"]));
        Assert.Equal(200, aan.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "CorrectieZelf", aan.Json));
        Assert.Equal(true, (bool?)aan.Json!["client_advice"]);
        Assert.NotEqual(zelf.Kop["ETag"], aan.Kop["ETag"]);

        var derde = await _h.Roep("devices.self.advice", kop: ["If-None-Match: " + eerste.Kop["ETag"]]);
        Assert.Equal(200, derde.Status);
        Assert.NotEqual(eerste.Kop["ETag"], derde.Kop["ETag"]);
        Assert.True((bool)derde.Json!["advice_active"]!);

        var ev = _h.Dienst<JlOutbox>().Lees(0, 100).Events.Single(e => (string?)e!["event_type"] == "media.device_profile.correction_changed");
        Assert.Equal("device", (string?)ev!["entity"]!["type"]);
        Assert.Matches("^o_[0-9a-f]{32}$", (string?)ev["entity"]!["id"]);
    }

    [Fact]
    public async Task Negatief_TokenGrootteJsonKindSleutelEnIfMatch()
    {
        // (a) zonder sessie: 401, ook vóór de bodygrens.
        var wie = _h.Sessies.Wie;
        _h.Sessies.Wie = null;
        Assert.Equal(401, (await _h.Roep("devices.self.probe", Rapport, Sleutel())).Status);
        Assert.Equal(401, (await _h.Roep("devices.self.advice")).Status);
        Assert.Equal(401, (await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel("\"v0\""))).Status);
        _h.Sessies.Wie = wie;

        // (c) groter dan 64 KiB (en groter dan 1 MiB): 413 met details.max_bytes; precies 64 KiB mag door (dan 422).
        foreach (var grootte in new[] { 65_537, (1024 * 1024) + 1 })
        {
            foreach (var chunked in new[] { false, true })
            {
                var groot = await _h.Roep("devices.self.probe", kop: Sleutel(), ruw: new byte[grootte], chunked: chunked);
                Assert.Equal((413, "payload_too_large"), (groot.Status, groot.Code));
                Assert.Equal(65_536, (int?)groot.Json!["details"]!["max_bytes"]);
            }
        }

        var precies = Encoding.UTF8.GetBytes(Rapport.Trim().PadRight(65_536, ' '));
        Assert.Equal(202, (await _h.Roep("devices.self.probe", kop: Sleutel(), ruw: precies)).Status);
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);

        // (d) ongeldige JSON en schemafouten: 422; ook onbekende geneste velden (geen fingerprinting).
        Assert.Equal(422, (await _h.Roep("devices.self.probe", "{niet-json", Sleutel())).Status);
        foreach (var fout in new[]
        {
            Rapport.Replace("\"suite_version\":\"1.0\",", string.Empty, StringComparison.Ordinal),
            Rapport.Replace("\"libass\":false", "\"libass\":false,\"fonts\":[\"Arial\"]", StringComparison.Ordinal),
            Rapport.Replace("\"width\":3840", "\"width\":\"3840\"", StringComparison.Ordinal),
            Rapport.Replace("\"mediaCapabilities\"", "\"gok\"", StringComparison.Ordinal),
            Rapport.Replace("2026-11-30T10:00:00Z", "gisteren", StringComparison.Ordinal),
            Rapport.Replace("\"measured_at\"", "\"user_agent\":\"x\",\"measured_at\"", StringComparison.Ordinal),
        })
        {
            Assert.Equal(422, (await _h.Roep("devices.self.probe", fout, Sleutel())).Status);
        }

        var teVeel = "{\"suite_version\":\"1\",\"measured_at\":\"2026-11-30T10:00:00Z\",\"results\":["
            + string.Join(',', Enumerable.Repeat("{\"config\":{},\"supported\":false,\"method\":\"canPlayType\"}", ProbeRapport.MaxResultaten + 1)) + "]}";
        Assert.Equal(422, (await _h.Roep("devices.self.probe", teVeel, Sleutel())).Status);
        Assert.Equal(422, (await _h.Roep("devices.self.correction", """{"client_advice":"ja"}""", Sleutel("\"v0\""))).Status);

        // (f) ontbrekende Idempotency-Key 400; hergebruikt met een andere body 422; If-Match ontbreekt 428, verkeerd 412.
        Assert.Equal(400, (await _h.Roep("devices.self.probe", Rapport)).Status);
        Assert.Equal(400, (await _h.Roep("devices.self.correction", """{"client_advice":true}""", ["If-Match: \"v0\""])).Status);
        var sleutel = Guid.NewGuid().ToString();
        Assert.Equal(202, (await _h.Roep("devices.self.probe", Rapport, Sleutel(sleutel: sleutel))).Status);
        var herhaald = await _h.Roep("devices.self.probe", Rapport, Sleutel(sleutel: sleutel));
        Assert.Equal((202, "true"), (herhaald.Status, herhaald.Kop["Idempotent-Replay"]));
        Assert.Equal(422, (await _h.Roep("devices.self.probe", Rapport.Replace("1.0", "1.1", StringComparison.Ordinal), Sleutel(sleutel: sleutel))).Status);
        Assert.Equal(428, (await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel())).Status);
        var verkeerd = await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel("\"v999\""));
        Assert.Equal(412, verkeerd.Status);

        // Zonder apparaat-ID: 403; (e) een kind kan de opt-in niet zetten: 403.
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false);
        Assert.Equal(403, (await _h.Roep("devices.self.advice")).Status);
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, true, ApparaatId: "tv-woonkamer-1");
        var zelf = await _h.Roep("devices.self");
        var kind = await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel(zelf.Kop["ETag"]));
        Assert.Equal((403, "kid_profile"), (kind.Status, kind.Reden));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM device_profile WHERE client_advice = 1"));

        // Module uit: 404.
        _h.Sessies.Wie = wie;
        _h.Schakelaars.Zet("devices", false);
        Assert.Equal(404, (await _h.Roep("devices.self.advice")).Status);
    }
}
