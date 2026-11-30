using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Data.Sqlite;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-06 (B03-066, JLT-41 serverdeel, JLT-42 deel regels): geleerde profielen per apparaat met bevestiging. De staten,
/// de negatieve proeven (a)–(e), R-TECH-1 en een eigenschapsproef voor invariant I1.
/// </summary>
public sealed class DevicesRegelsTests : IDisposable
{
    private const string Apparaat = "tv-woonkamer-1";
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _ik = Guid.Parse("51515151-3434-4565-8787-909090909094");
    private readonly Guid _beheerder = Guid.Parse("61616161-3434-4565-8787-909090909095");

    public DevicesRegelsTests()
    {
        _h.Schakelaars.Zet("devices", true);
        Ik();
    }

    private DevicesModule Module => _h.Dienst<DevicesModule>();

    public void Dispose() => _h.Dispose();

    private void Ik(bool kind = false, string apparaat = Apparaat) => _h.Sessies.Wie = new SessieIdentiteit(_ik, false, kind, ApparaatId: apparaat);

    private void Beheerder() => _h.Sessies.Wie = new SessieIdentiteit(_beheerder, true, false);

    private void Minuut() => _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);

    private static string[] Sleutel(string? ifMatch = null) => ifMatch is null
        ? ["Idempotency-Key: " + Guid.NewGuid()]
        : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    private long Getal(string sql)
    {
        _ = Module.Status(_h.Klok.Nu);
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("devices") + ";Mode=ReadOnly;Pooling=False");
        v.Open();
        using var c = v.CreateCommand();
        c.CommandText = sql;
        return Convert.ToInt64(c.ExecuteScalar() ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Rapport(string rol = "jelly_leon_web", string versie = "2.1.0", string transfer = "pq", bool hdrScherm = true, string codec = "hvc1", string doorgifte = "\"eac3\"") => $$"""
        {"suite_version":"1.0","client":{"name":"Jelly Leon Web","version":"{{versie}}","role":"{{rol}}","layout":"tv"},
         "results":[{"config":{"type":"media-source","content_type":"video/mp4; codecs=\"{{codec}}\"","width":3840,"height":2160,"framerate":23.976,"bitrate":40000000,
           "hdr_metadata_type":"smpteSt2086","color_gamut":"rec2020","transfer_function":"{{transfer}}"},"supported":true,"smooth":true,"power_efficient":null,"method":"mediaCapabilities"}],
         "display":{"dynamic_range_high":{{(hdrScherm ? "true" : "false")}},"color_gamut":"p3","width_px":3840,"height_px":2160},
         "audio":{"max_channel_count":6,"passthrough":[{{doorgifte}}]},"subtitles":{"canvas2d":true,"libass":false},
         "measured_at":"2026-11-30T10:00:00Z"}
        """;

    private static string Uitkomst(string sessie, string uitkomst, string methode = "DirectPlay", string bereik = "HDR10", string? terugval = null) => new JsonObject
    {
        ["play_session_id"] = sessie,
        ["item_id"] = "item-1",
        ["method"] = methode,
        ["outcome"] = uitkomst,
        ["first_frame_ms"] = null,
        ["fallback_from"] = terugval,
        ["combination"] = new JsonObject { ["container"] = "mkv", ["video_codec"] = "hevc", ["video_range"] = bereik },
    }.ToJsonString();

    private async Task<JsonObject> Probe(string rapport)
    {
        Minuut();
        var antwoord = await _h.Roep("devices.self.probe", rapport, Sleutel());
        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ProbeOntvangen", antwoord.Json));
        return antwoord.Json!.AsObject();
    }

    private async Task<JsonArray> Meld(string sessie, string uitkomst, string methode = "DirectPlay", string bereik = "HDR10", string? terugval = null)
    {
        Minuut();
        var antwoord = await _h.Roep("playback.outcomes", Uitkomst(sessie, uitkomst, methode, bereik, terugval), Sleutel());
        Assert.Equal(202, antwoord.Status);
        return antwoord.Json!["rule_changes"]!.AsArray();
    }

    private async Task<JsonObject> Advies(string? query = null)
    {
        var advies = await _h.Roep("devices.self.advice", query: query);
        Assert.Equal(200, advies.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Advies", advies.Json));
        return advies.Json!.AsObject();
    }

    private async Task<JsonObject> RegelZelf(string id) =>
        (await _h.Roep("devices.self")).Json!["rules"]!.AsArray().Single(r => (string?)r!["rule_id"] == id)!.AsObject();

    private Task<Antwoord> BeslisZelf(JsonNode regel, string besluit, string? test = null) => _h.Roep("devices.self.rule.decision",
        new JsonObject { ["decision"] = besluit, ["test_play_session_id"] = test }.ToJsonString(), Sleutel((string)regel["etag"]!),
        new() { ["ruleId"] = (string)regel["rule_id"]! });

    private Task<Antwoord> BeslisBeheer(string apparaat, JsonNode regel, string besluit, string? test = null, string? etag = null) => _h.Roep("devices.rule.decision",
        new JsonObject { ["decision"] = besluit, ["reason"] = "proef", ["test_play_session_id"] = test }.ToJsonString(), Sleutel(etag ?? (string)regel["etag"]!),
        new() { ["deviceId"] = apparaat, ["ruleId"] = (string)regel["rule_id"]! });

    // I1: zonder menselijke bevestiging nooit een verruimende regel, een optie die aan gaat of Direct Play toegestaan.
    private static void GeenVerruiming(JsonObject advies)
    {
        Assert.DoesNotContain(advies["rules"]!.AsArray(), r => (string?)r!["kind"] == "enable" || (string?)r["effect"]!["direct_play"] == "allow");
        Assert.DoesNotContain(advies["options"]!.AsObject(), p => p.Value is JsonValue w && w.TryGetValue<bool>(out var aan) && aan);
    }

    [Fact]
    public async Task Beperkend_NaDrempelActiefEnInHetAdvies()
    {
        await Probe(Rapport(transfer: "srgb", hdrScherm: false));
        var eerste = await Meld("ps-1", "decode_error");
        Assert.Single(eerste);
        Assert.Equal("waargenomen", (string?)(await RegelZelf((string)eerste[0]!))["state"]);
        Assert.Empty((await Advies())["rules"]!.AsArray());

        // Een terugval van Direct Play telt ook als mislukking; de drempel is 2.
        Assert.Equal(2, DevicesModule.RestrictThreshold);
        var tweede = await Meld("ps-2", "ok", "Transcode", terugval: "DirectPlay");
        Assert.Equal((string?)eerste[0], (string?)tweede[0]);
        var advies = await Advies();
        var regel = Assert.Single(advies["rules"]!.AsArray())!;
        Assert.Equal(("restrict", "actief", "deny", 2L), ((string?)regel["kind"], (string?)regel["state"], (string?)regel["effect"]!["direct_play"], (long)regel["evidence_count"]!));
        Assert.Equal("HDR10", (string?)regel["scope"]!["video_range"]);
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM rule_decision WHERE wat = 'activate' AND rol = 'systeem'"));

        // Een andere combinatie leert niets van deze mislukkingen; een gelukte Direct Play begint de telling opnieuw.
        Assert.Single(await Meld("ps-3", "stall", bereik: "SDR"));
        Assert.Empty(await Meld("ps-4", "ok", bereik: "SDR"));
        Assert.Single((await Advies())["rules"]!.AsArray());
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM learned_rule WHERE staat = 'waargenomen' AND scope LIKE '%\"SDR\"%'"));
    }

    [Fact]
    public async Task OfficieleAppZonderOptIn_KrijgtGeenEnkeleRegel_NaOptInWel()
    {
        // (c) officiële app met serverweb zonder opt-in: ook na de drempel geen regel en geen optie in het advies.
        await Probe(Rapport(rol: "official_app_serverweb"));
        await Meld("ps-1", "decode_error");
        await Meld("ps-2", "decode_error");
        var advies = await Advies();
        Assert.False((bool)advies["advice_active"]!);
        Assert.Empty(advies["rules"]!.AsArray());
        Assert.Empty(advies["options"]!.AsObject());
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM learned_rule WHERE staat = 'actief'"));

        // R-TECH-1: een gemelde rol gaat niet vóór de opgeslagen rol.
        var gemeld = await Advies("role=jelly_leon_web&client_version=2.1.0");
        Assert.False((bool)gemeld["advice_active"]!);
        Assert.Equal("official_app_serverweb", (string?)gemeld["role"]);
        Assert.Empty(gemeld["rules"]!.AsArray());

        var zelf = await _h.Roep("devices.self");
        Assert.Equal(200, (await _h.Roep("devices.self.correction", """{"client_advice":true}""", Sleutel(zelf.Kop["ETag"]))).Status);
        var aan = await Advies();
        Assert.True((bool)aan["advice_active"]!);
        Assert.Equal("restrict", (string?)Assert.Single(aan["rules"]!.AsArray())!["kind"]);
        GeenVerruiming(aan);
    }

    [Fact]
    public async Task Verruimend_VraagtProbeTestsessieEnBevestiging_AfwijzenHerstelt()
    {
        var probe = await Probe(Rapport());
        var voorstel = Assert.Single(probe["derived_rules"]!.AsArray())!;
        Assert.Equal(("enable", "voorgesteld", "probe", true), ((string?)voorstel["kind"], (string?)voorstel["state"], (string?)voorstel["source"], (bool)voorstel["effect"]!["options"]!["supportsHdr10"]!));
        var voor = await Advies();
        Assert.Empty(voor["rules"]!.AsArray());
        GeenVerruiming(voor);

        // Zonder testsessie, met een sessie buiten de scope of een mislukte sessie: 409.
        Assert.Equal((409, "test_session_required"), Paar(await BeslisZelf(voorstel, "confirm")));
        await Meld("ps-sdr", "ok", bereik: "SDR");
        Assert.Equal((409, "test_session_required"), Paar(await BeslisZelf(voorstel, "confirm", "ps-sdr")));
        await Meld("ps-fout", "decode_error");
        Assert.Equal((409, "test_session_required"), Paar(await BeslisZelf(voorstel, "confirm", "ps-fout")));

        // (d) een kind kan niet bevestigen (en niet vergeten).
        Ik(kind: true);
        Assert.Equal((403, "kid_profile"), Paar(await BeslisZelf(voorstel, "confirm", "ps-sdr")));
        Assert.Equal((403, "kid_profile"), Paar(await _h.Roep("devices.self.reset", """{"confirm":true}""", Sleutel())));
        Ik();

        await Meld("ps-test", "ok");
        Assert.Equal(412, (await _h.Roep("devices.self.rule.decision", """{"decision":"confirm","test_play_session_id":"ps-test"}""", Sleutel("\"r999\""),
            new() { ["ruleId"] = (string)voorstel["rule_id"]! })).Status);
        var bevestigd = await BeslisZelf(voorstel, "confirm", "ps-test");
        Assert.Equal(200, bevestigd.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "Regel", bevestigd.Json));
        Assert.Equal(("bevestigd", "user"), ((string?)bevestigd.Json!["state"], (string?)bevestigd.Json["decided_role"]));
        Assert.Equal(bevestigd.Kop["ETag"], (string?)bevestigd.Json["etag"]);
        Assert.Equal((409, "decision_exists"), Paar(await BeslisZelf(bevestigd.Json, "confirm", "ps-test")));

        var na = await Advies();
        var geleverd = Assert.Single(na["rules"]!.AsArray())!;
        Assert.Equal("actief", (string?)geleverd["state"]);
        Assert.True((bool)na["options"]!["supportsHdr10"]!);
        Assert.NotEqual(voor["advice_version"]!.GetValue<long>(), na["advice_version"]!.GetValue<long>());

        // (b) afwijzen: het volgende advies is weer het eerdere profiel; de regel blijft afgewezen, ook na nieuwe probes.
        var afgewezen = await BeslisZelf(geleverd, "reject");
        Assert.Equal(("ingetrokken", 200), ((string?)afgewezen.Json!["state"], afgewezen.Status));
        var terug = await Advies();
        Assert.Empty(terug["rules"]!.AsArray());
        Assert.Empty(terug["options"]!.AsObject());
        Assert.Empty((await Probe(Rapport()))["derived_rules"]!.AsArray());
        Assert.Equal((409, "decision_exists"), Paar(await BeslisZelf(afgewezen.Json, "confirm", "ps-test")));
        Assert.Equal(["confirm", "reject"], Rijen("SELECT wat FROM rule_decision ORDER BY id"));

        var soorten = _h.Dienst<JlOutbox>().Lees(0, 100).Events.Select(e => (string?)e!["event_type"]).ToList();
        Assert.Contains("media.device_profile.proposed", soorten);
        Assert.Contains("media.device_profile.confirmed", soorten);
        Assert.Contains("media.device_profile.revoked", soorten);
    }

    [Fact]
    public async Task Hoofdversie_MaaktBevestigdeVerruimingTeHerbevestigen()
    {
        var voorstel = (await Probe(Rapport()))["derived_rules"]![0]!;
        await Meld("ps-test", "ok");
        Assert.Equal(200, (await BeslisZelf(voorstel, "confirm", "ps-test")).Status);
        Assert.True((bool)(await Advies())["options"]!["supportsHdr10"]!);

        await Probe(Rapport(versie: "3.0.0"));
        var regel = await RegelZelf((string)voorstel["rule_id"]!);
        Assert.Equal("te_herbevestigen", (string?)regel["state"]);
        GeenVerruiming(await Advies());
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM rule_decision WHERE wat = 'reconfirm_required'"));

        // Opnieuw bevestigen vraagt een nieuwe testsessie (na de versiewissel).
        Assert.Equal((409, "test_session_required"), Paar(await BeslisZelf(regel, "confirm", "ps-test")));
        await Meld("ps-test-3", "ok");
        Assert.Equal(200, (await BeslisZelf(regel, "confirm", "ps-test-3")).Status);
        Assert.True((bool)(await Advies())["options"]!["supportsHdr10"]!);
    }

    [Fact]
    public async Task Beheerder_DetailEnBesluit_MetIfMatchEnOnbekendeIds()
    {
        var voorstel = (await Probe(Rapport()))["derived_rules"]![0]!;
        await Meld("ps-test", "ok");
        var apparaat = Module.ApparaatPseudoniem(Apparaat);

        // Een gewone gebruiker kan E10/E11 niet gebruiken.
        Assert.Equal(403, (await _h.Roep("devices.detail", pad: new() { ["deviceId"] = apparaat })).Status);

        Beheerder();
        var detail = await _h.Roep("devices.detail", pad: new() { ["deviceId"] = apparaat });
        Assert.Equal(200, detail.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ApparaatZelf", detail.Json));
        var regel = Assert.Single(detail.Json!["rules"]!.AsArray())!;
        Assert.Equal(404, (await _h.Roep("devices.detail", pad: new() { ["deviceId"] = "o_" + new string('0', 32) })).Status);
        Assert.Equal(404, (await _h.Roep("devices.detail", pad: new() { ["deviceId"] = "geen-id" })).Status);
        Assert.Equal(404, (await BeslisBeheer(apparaat, new JsonObject { ["rule_id"] = "r_" + new string('0', 32), ["etag"] = "\"r1\"" }, "revoke")).Status);
        Assert.Equal(404, (await BeslisBeheer(apparaat, new JsonObject { ["rule_id"] = "x", ["etag"] = "\"r1\"" }, "revoke")).Status);
        Assert.Equal(412, (await BeslisBeheer(apparaat, regel, "confirm", "ps-test", "\"r999\"")).Status);
        Assert.Equal(422, (await BeslisBeheer(apparaat, regel, "toestaan")).Status);

        var bevestigd = await BeslisBeheer(apparaat, regel, "confirm", "ps-test");
        Assert.Equal(("bevestigd", "admin"), ((string?)bevestigd.Json!["state"], (string?)bevestigd.Json["decided_role"]));
        var ingetrokken = await BeslisBeheer(apparaat, bevestigd.Json, "revoke");
        Assert.Equal("ingetrokken", (string?)ingetrokken.Json!["state"]);
        Assert.Equal((409, "decision_exists"), Paar(await BeslisBeheer(apparaat, ingetrokken.Json, "revoke")));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM rule_decision WHERE wat = 'revoke' AND rol = 'admin' AND waarom = 'proef'"));

        Ik();
        Assert.Empty((await Advies())["options"]!.AsObject());
    }

    [Fact]
    public async Task Import_ZetVerruimendTerugNaarVoorgesteld_EnWeigertVerkeerdeRichting()
    {
        await Probe(Rapport());
        var apparaat = Module.ApparaatPseudoniem(Apparaat);
        Beheerder();
        var pad = new Dictionary<string, string> { ["slug"] = "devices" };
        var bundel = (await _h.Roep("modules.export", pad: pad)).Json!.AsObject();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ModuleBundel", bundel));
        var regels = bundel["regels"]!.AsArray();
        var echt = Assert.Single(regels)!.AsObject();
        Assert.Null(echt["decided_role"]);

        // (a) een vervalste export met bevestigde en actieve verruimende regels.
        echt["state"] = "actief";
        echt["source"] = "admin";
        var vals = echt.DeepClone().AsObject();
        vals["rule_id"] = "r_" + new string('a', 32);
        vals["state"] = "bevestigd";
        vals["effect"] = new JsonObject { ["direct_play"] = "allow" };
        regels.Add(vals);
        bundel.Remove("preview_hash"); // de bundel is bewust gewijzigd
        var voorbeeld = await _h.Roep("modules.import.preview", bundel.ToJsonString(), pad: pad);
        Assert.Equal(200, voorbeeld.Status);
        Assert.Contains("\"enable_rules_reset_to_proposed\":2", voorbeeld.Json!.ToJsonString(), StringComparison.Ordinal);
        var toegepast = await _h.Roep("modules.import.apply", $$"""{"preview_hash":"{{voorbeeld.Json["preview_hash"]}}"}""", Sleutel(), pad);
        Assert.Equal(200, toegepast.Status);
        Assert.Equal(2, Getal($"SELECT COUNT(*) FROM learned_rule WHERE apparaat = '{apparaat}' AND staat = 'voorgesteld' AND bron = 'import' AND beslist_rol IS NULL"));
        Assert.Equal(2, Getal("SELECT COUNT(*) FROM rule_decision WHERE wat = 'import'"));
        Ik();
        var advies = await Advies();
        Assert.Empty(advies["rules"]!.AsArray());
        GeenVerruiming(advies);

        // Een beperkende regel die iets verruimt of een verruimende die iets uitzet: 422.
        Beheerder();
        foreach (var (soort, effect) in new[]
        {
            ("restrict", new JsonObject { ["direct_play"] = "allow" }),
            ("restrict", new JsonObject { ["options"] = new JsonObject { ["supportsHdr10"] = true } }),
            ("enable", new JsonObject { ["options"] = new JsonObject { ["maxAudioChannels"] = 2 } }),
            ("enable", new JsonObject { ["prefer"] = "remux" }),
        })
        {
            var fout = bundel.DeepClone().AsObject();
            var r = fout["regels"]![0]!.AsObject();
            r["kind"] = soort;
            r["effect"] = effect;
            Assert.Equal(422, (await _h.Roep("modules.import.preview", fout.ToJsonString(), pad: pad)).Status);
        }
    }

    [Fact]
    public async Task VerwijderGebruiker_LaatGeenRijMetDeSleutel_EnPseudonimiseertBeslisser()
    {
        var voorstel = (await Probe(Rapport()))["derived_rules"]![0]!;
        await Meld("ps-test", "ok");
        await Meld("ps-1", "decode_error");
        await Meld("ps-2", "decode_error");
        Assert.Equal(200, (await BeslisZelf(voorstel, "confirm", "ps-test")).Status);

        // De beheerder trekt op een ander apparaat een regel in; die beslissing blijft, met beslisser 'verwijderde gebruiker'.
        Ik(apparaat: "telefoon-2");
        var ander = (await Probe(Rapport()))["derived_rules"]![0]!;
        Beheerder();
        Assert.Equal(200, (await BeslisBeheer(Module.ApparaatPseudoniem("telefoon-2"), ander, "reject")).Status);
        var hmacBeheerder = Module.GebruikerHmac(_beheerder);
        Assert.Equal(1, Getal($"SELECT COUNT(*) FROM rule_decision WHERE beslist_door_hmac = '{hmacBeheerder}'"));
        Module.VerwijderGebruiker(_beheerder);
        Assert.Equal(0, Getal($"SELECT COUNT(*) FROM rule_decision WHERE beslist_door_hmac = '{hmacBeheerder}'"));
        Assert.Equal(1, Getal($"SELECT COUNT(*) FROM rule_decision WHERE beslist_door_hmac = '{DevicesModule.VerwijderdeGebruiker}'"));

        // (e) na UserDeleted: 0 rijen met de sleutel van de gebruiker, ook geen regels of beslissingen over zijn apparaten.
        var hmac = Module.GebruikerHmac(_ik);
        Assert.True(Module.VerwijderGebruiker(_ik) > 0);
        foreach (var sql in new[]
        {
            $"SELECT COUNT(*) FROM device_profile WHERE gebruiker_hmac = '{hmac}'",
            $"SELECT COUNT(*) FROM playback_outcome WHERE gebruiker_hmac = '{hmac}'",
            $"SELECT COUNT(*) FROM rule_decision WHERE beslist_door_hmac = '{hmac}'",
            "SELECT COUNT(*) FROM learned_rule",
            "SELECT COUNT(*) FROM rule_decision",
            "SELECT COUNT(*) FROM playback_capability",
        })
        {
            Assert.Equal(0, Getal(sql));
        }
    }

    [Fact]
    public async Task Vergeet_WistAllesVanHetApparaat()
    {
        await Probe(Rapport());
        await Meld("ps-1", "decode_error");
        Assert.Equal(422, (await _h.Roep("devices.self.reset", """{"confirm":false}""", Sleutel())).Status);
        Assert.Equal(422, (await _h.Roep("devices.self.reset", "{}", Sleutel())).Status);
        var weg = await _h.Roep("devices.self.reset", """{"confirm":true}""", Sleutel());
        Assert.Equal(200, weg.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ApparaatVergeten", weg.Json));
        Assert.True((int)weg.Json!["deleted_rows"]! >= 4);
        foreach (var tabel in new[] { "learned_rule", "rule_decision", "playback_capability", "playback_outcome", "device_profile" })
        {
            Assert.Equal(0, Getal("SELECT COUNT(*) FROM " + tabel));
        }
    }

    /// <summary>
    /// Invariant I1 als eigenschapsproef: een willekeurige reeks probes, uitkomsten, opt-ins, gemelde rollen, versiewissels en
    /// afwijzingen, zonder één bevestiging, levert nooit een verruimende regel, een optie die aan gaat of Direct Play toegestaan.
    /// </summary>
    [Fact]
    public async Task Eigenschap_I1_ZonderBevestigingNooitVerruiming()
    {
        string[] rollen = ["jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown"];
        string[] transfers = ["srgb", "pq", "hlg"];
        string[] codecs = ["hvc1", "dvh1.05.06", "avc1"];
        string[] doorgiftes = ["\"eac3\"", "\"dts\"", "\"truehd\",\"dts\""];
        string[] uitkomsten = ["ok", "stall", "decode_error", "network_error", "unsupported"];
        string[] methoden = ["DirectPlay", "DirectStream", "Transcode"];
        string[] bereiken = ["SDR", "HDR10", "HLG", "DOVI"];
        for (var zaad = 1; zaad <= 12; zaad++)
        {
            var kans = new Random(zaad);
            var apparaat = "proef-" + zaad;
            Ik(apparaat: apparaat);
            T Kies<T>(T[] lijst) => lijst[kans.Next(lijst.Length)];
            for (var stap = 0; stap < 25; stap++)
            {
                switch (kans.Next(5))
                {
                    case 0:
                        await Probe(Rapport(Kies(rollen), Kies(["1.0.0", "2.1.0", "3.0.0"]), Kies(transfers), kans.Next(2) == 0, Kies(codecs), Kies(doorgiftes)));
                        break;
                    case 1:
                    case 2:
                        await Meld("ps-" + zaad + "-" + stap, Kies(uitkomsten), Kies(methoden), Kies(bereiken), kans.Next(4) == 0 ? "DirectPlay" : null);
                        break;
                    case 3:
                        var zelf = await _h.Roep("devices.self");
                        Assert.Equal(200, (await _h.Roep("devices.self.correction", $$"""{"client_advice":{{(kans.Next(2) == 0 ? "true" : "false")}}}""", Sleutel(zelf.Kop["ETag"]))).Status);
                        break;
                    default:
                        var open = (await _h.Roep("devices.self")).Json!["rules"]!.AsArray().Where(r => (string?)r!["state"] != "ingetrokken").ToList();
                        if (open.Count > 0)
                        {
                            Assert.Equal(200, (await BeslisZelf(open[kans.Next(open.Count)]!, "reject")).Status);
                        }

                        break;
                }

                GeenVerruiming(await Advies(kans.Next(3) == 0 ? "role=" + Kies(rollen) : null));
            }
        }

        Assert.Equal(0, Getal("SELECT COUNT(*) FROM learned_rule WHERE soort = 'enable' AND staat IN ('bevestigd','actief')"));
    }

    private static (int, string?) Paar(Antwoord a) => (a.Status, a.Reden);

    private List<string> Rijen(string sql)
    {
        _ = Module.Status(_h.Klok.Nu);
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("devices") + ";Mode=ReadOnly;Pooling=False");
        v.Open();
        using var c = v.CreateCommand();
        c.CommandText = sql;
        using var r = c.ExecuteReader();
        var lijst = new List<string>();
        while (r.Read())
        {
            lijst.Add(r.GetString(0));
        }

        return lijst;
    }
}
