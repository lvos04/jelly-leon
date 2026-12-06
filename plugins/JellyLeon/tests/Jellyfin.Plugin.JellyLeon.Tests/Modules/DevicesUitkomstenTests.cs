using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Session;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>F5-S1 (B03-061): afspeeluitkomsten van module Devices, met de negatieve proeven uit S-G2-30.</summary>
public sealed class DevicesUitkomstenTests : IDisposable
{
    private static readonly System.Text.Json.Nodes.JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _ik = Guid.Parse("21212121-3434-4565-8787-909090909091");
    private readonly Guid _ander = Guid.Parse("31313131-3434-4565-8787-909090909092");

    public DevicesUitkomstenTests()
    {
        _h.Schakelaars.Zet("devices", true);
        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false, ApparaatId: "tv-woonkamer-1");
    }

    private DevicesModule Module => _h.Dienst<DevicesModule>();

    public void Dispose() => _h.Dispose();

    private static string[] Sleutel() => ["Idempotency-Key: " + Guid.NewGuid()];

    private long Getal(string sql)
    {
        _ = Module.Status(_h.Klok.Nu);
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("devices") + ";Mode=ReadOnly;Pooling=False");
        v.Open();
        using var c = v.CreateCommand();
        c.CommandText = sql;
        return Convert.ToInt64(c.ExecuteScalar() ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Waarneming Direct() => new("direct_play", Combinatie.Van("mkv", Stromen(), 1, null), string.Empty, false, null, true, false);

    private static List<MediaStream> Stromen() =>
    [
        new() { Type = MediaStreamType.Video, Index = 0, Codec = "hevc", Profile = "Main 10", Height = 2160 },
        new() { Type = MediaStreamType.Audio, Index = 1, Codec = "eac3", Channels = 6, IsDefault = true },
        new() { Type = MediaStreamType.Subtitle, Index = 2, Codec = "subrip" },
    ];

    private (DevicesListener Luisteraar, Mock<ISessionManager> Sessies, Mock<ITranscodeManager> Transcodes) Luisteraar()
    {
        var sessies = new Mock<ISessionManager>();
        var transcodes = new Mock<ITranscodeManager>();
        var luisteraar = new DevicesListener(sessies.Object, Module, _h.Dienst<ModuleRegistry>(), _h.Klok, NullLogger<DevicesListener>.Instance, transcodes.Object);
        luisteraar.StartAsync(default).GetAwaiter().GetResult();
        return (luisteraar, sessies, transcodes);
    }

    private static PlaybackProgressEventArgs Gebeurtenis(Guid gebruiker, PlayMethod methode, TranscodingInfo? info = null) => new()
    {
        Users = [new User("kijker", "proef", "proef") { Id = gebruiker }],
        DeviceId = "tv-woonkamer-1",
        ClientName = "Jellyfin Web",
        PlaySessionId = "ps-1",
        MediaSourceId = "bron-1",
        MediaInfo = new BaseItemDto { Id = Guid.Parse("41414141-0000-0000-0000-000000000001"), Name = "Geheime Titel", Container = "mkv", MediaStreams = [.. Stromen()] },
        Session = new SessionInfo(Mock.Of<ISessionManager>(), NullLogger.Instance) { Id = "sessie-1", ApplicationVersion = "10.11.0", PlayState = new PlayerStateInfo { PlayMethod = methode, AudioStreamIndex = 1 }, TranscodingInfo = info },
    };

    [Fact]
    public void Listener_LegtUitkomstVastMetCombinatieZonderTitelEnWeigertNooit()
    {
        var (luisteraar, sessies, transcodes) = Luisteraar();
        transcodes.Setup(t => t.GetTranscodingJob("ps-1")).Returns(new TranscodingJob(NullLogger<TranscodingJob>.Instance) { Path = "/cache/transcodes/x.m3u8" });

        sessies.Raise(s => s.PlaybackStart += null, Gebeurtenis(_ik, PlayMethod.DirectPlay));
        var info = new TranscodingInfo { IsVideoDirect = false, HardwareAccelerationType = HardwareAccelerationType.qsv, TranscodeReasons = TranscodeReason.DirectPlayError | TranscodeReason.VideoCodecNotSupported };
        sessies.Raise(s => s.PlaybackProgress += null, Gebeurtenis(_ik, PlayMethod.Transcode, info));
        sessies.Raise(s => s.PlaybackStopped += null, new PlaybackStopEventArgs { PlaySessionId = "ps-1", Users = Gebeurtenis(_ik, PlayMethod.Transcode).Users });

        var uitleg = Module.Uitleg("ps-1", "tv-woonkamer-1", _ik, false);
        Assert.Equal("Transcode", uitleg["method"]!.GetValue<string>());
        Assert.Equal("DirectPlay", uitleg["fallback_from"]!.GetValue<string>());
        Assert.Equal(["DirectPlayError", "VideoCodecNotSupported"], uitleg["reasons"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal("qsv", uitleg["hardware"]!["acceleration"]!.GetValue<string>());
        Assert.Equal("hevc", uitleg["combination"]!["video_codec"]!.GetValue<string>());
        Assert.Equal(6, uitleg["combination"]!["audio_channels"]!.GetValue<int>());
        Assert.Null(uitleg["combination"]!["subtitle_format"]);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "AfspeelUitleg", uitleg));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_outcome WHERE gestopt IS NOT NULL AND job = 1"));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome WHERE combinatie LIKE '%Geheime%' OR combinatie LIKE '%cache%'"));
        var bytes = File.ReadAllBytes(_h.Dienst<JlPaths>().ModuleDb("devices"));
        Assert.DoesNotContain("Geheime Titel", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        luisteraar.Dispose();
    }

    [Fact]
    public void Listener_ModuleUit_SchrijftNietsEnGooitNiet()
    {
        _h.Schakelaars.Zet("devices", false);
        var (luisteraar, sessies, _) = Luisteraar();
        sessies.Raise(s => s.PlaybackStart += null, Gebeurtenis(_ik, PlayMethod.DirectPlay));
        _h.Schakelaars.Zet("devices", true);
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome"));
        luisteraar.Dispose();
    }

    [Fact]
    public async Task Uitkomst_EigenApparaatGeaccepteerdAnderApparaat403EnFalenGeeftEvent()
    {
        var verzoek = """{"play_session_id":"ps-9","item_id":"item-9","method":"DirectPlay","outcome":"decode_error","first_frame_ms":null,"combination":{"container":"mp4","video_codec":"h264","video_range":"SDR"}}""";
        var antwoord = await _h.Roep("playback.outcomes", verzoek, Sleutel());
        Assert.Equal(202, antwoord.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "UitkomstOntvangen", antwoord.Json));
        var ev = _h.Dienst<JlOutbox>().Lees(0, 100).Events.Single();
        Assert.Equal("media.playback_attempt.failed", ev["event_type"]!.GetValue<string>());
        Assert.Matches("^o_[0-9a-f]{32}$", ev["entity"]!["id"]!.GetValue<string>());
        Assert.DoesNotContain("ps-9", ev.ToJsonString(), StringComparison.Ordinal);

        _h.Sessies.Wie = new SessieIdentiteit(_ander, false, false, ApparaatId: "telefoon-2");
        var anders = await _h.Roep("playback.outcomes", verzoek.Replace("decode_error", "ok", StringComparison.Ordinal), Sleutel());
        Assert.Equal(403, anders.Status);
        Assert.Equal("other_device", anders.Reden);
        Assert.Equal(403, (await _h.Roep("playback.explain", pad: new() { ["playSessionId"] = "ps-9" })).Status);
        Assert.Equal(404, (await _h.Roep("playback.explain", pad: new() { ["playSessionId"] = "bestaat-niet" })).Status);

        _h.Sessies.Wie = new SessieIdentiteit(_ander, true, false, ApparaatId: "telefoon-2");
        var beheer = await _h.Roep("playback.explain", pad: new() { ["playSessionId"] = "ps-9" });
        Assert.Equal(200, beheer.Status);
        Assert.Equal("decode_error", beheer.Json!["outcome"]!.GetValue<string>());
        Assert.Equal("mp4", beheer.Json["combination"]!["container"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("""{"play_session_id":"p","item_id":"i","method":"Raar","outcome":"ok"}""")]
    [InlineData("""{"play_session_id":"p","item_id":"i","method":"DirectPlay","outcome":"ok","titel":"x"}""")]
    [InlineData("""{"play_session_id":"p","item_id":"i","method":"DirectPlay","outcome":"ok","combination":{"title":"x"}}""")]
    [InlineData("""{"play_session_id":"p","method":"DirectPlay","outcome":"ok"}""")]
    public async Task Uitkomst_OngeldigeInvoer_Geeft422(string verzoek)
    {
        Assert.Equal(422, (await _h.Roep("playback.outcomes", verzoek, Sleutel())).Status);
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome"));
    }

    [Fact]
    public async Task Uitkomst_Hooguit60PerMinuutPerApparaat()
    {
        for (var i = 0; i < DevicesModule.UitkomstenPerMinuut; i++)
        {
            var ok = await _h.Roep("playback.outcomes", $$"""{"play_session_id":"ps-{{i}}","item_id":"i","method":"DirectPlay","outcome":"ok"}""", Sleutel());
            Assert.Equal(202, ok.Status);
        }

        var te = await _h.Roep("playback.outcomes", """{"play_session_id":"ps-x","item_id":"i","method":"DirectPlay","outcome":"ok"}""", Sleutel());
        Assert.Equal(429, te.Status);
        Assert.True(te.Kop.ContainsKey("Retry-After"));
        _h.Klok.Nu = _h.Klok.Nu.AddMinutes(1);
        Assert.Equal(202, (await _h.Roep("playback.outcomes", """{"play_session_id":"ps-y","item_id":"i","method":"DirectPlay","outcome":"ok"}""", Sleutel())).Status);
    }

    [Fact]
    public async Task ZelfLijstEnStatistiek_VolgenHetSchemaEnKindZiet()
    {
        Module.RegistreerWaarneming(_ik, "tv-woonkamer-1", "Jellyfin Web", "10.11.0", "ps-1", "item-1", Direct(), _h.Klok.Nu);
        Module.RegistreerWaarneming(_ik, "tv-woonkamer-1", "Jellyfin Web", "10.11.0", "ps-2", "item-2",
            new Waarneming("transcode", Combinatie.Leeg, "AudioCodecNotSupported", true, "qsv", true, true), _h.Klok.Nu);

        var zelf = await _h.Roep("devices.self");
        Assert.Equal(200, zelf.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ApparaatZelf", zelf.Json));
        Assert.Equal(2, zelf.Json!["stats"]!["starts"]!.GetValue<long>());
        Assert.Equal(1, zelf.Json["stats"]!["direct_play_ok"]!.GetValue<long>());

        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, true, ApparaatId: "tv-woonkamer-1");
        var kind = await _h.Roep("devices.self");
        Assert.Equal(200, kind.Status);
        Assert.Null(kind.Json!["stats"]);
        Assert.Equal(403, (await _h.Roep("playback.stats")).Status);

        _h.Sessies.Wie = new SessieIdentiteit(_ik, false, false);
        Assert.Equal(403, (await _h.Roep("devices.self")).Status);
        Assert.Equal(403, (await _h.Roep("devices.list")).Status);

        _h.Sessies.Wie = new SessieIdentiteit(_ander, true, false);
        var lijst = await _h.Roep("devices.list", query: "limit=1");
        Assert.Equal(200, lijst.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ApparatenPagina", lijst.Json));
        Assert.Equal(0.5, lijst.Json!["items"]![0]!["direct_play_ratio"]!.GetValue<double>());
        Assert.DoesNotContain("tv-woonkamer", lijst.Json.ToJsonString(), StringComparison.Ordinal);
        foreach (var groep in new[] { "client", "device", "combination" })
        {
            var stats = await _h.Roep("playback.stats", query: "group_by=" + groep);
            Assert.Equal(200, stats.Status);
            Assert.Empty(SchemaControle.Afwijkingen(_openapi, "AfspeelStatistiek", stats.Json));
        }

        var perClient = (await _h.Roep("playback.stats")).Json!["groups"]![0]!;
        Assert.Equal("Jellyfin Web", perClient["key"]!.GetValue<string>());
        Assert.Equal(1.0, perClient["hw_share"]!.GetValue<double>());
        Assert.Equal(422, (await _h.Roep("playback.stats", query: "group_by=role")).Status);
        Assert.Equal(422, (await _h.Roep("playback.stats", query: "from=gisteren")).Status);
        Assert.Equal(422, (await _h.Roep("devices.list", query: "limit=0")).Status);

        _h.Schakelaars.Zet("devices", false);
        Assert.Equal(404, (await _h.Roep("playback.stats")).Status);
    }

    [Fact]
    public void Bewaartermijn_ItemNa24UurWegRuweRijNaarAggregaat()
    {
        var nu = _h.Klok.Nu;
        Module.RegistreerWaarneming(_ik, "tv-woonkamer-1", "Jellyfin Web", "10.11.0", "ps-1", "item-1", Direct(), nu);
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_outcome WHERE item IS NOT NULL"));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome WHERE item LIKE '%item-1%'"));

        Module.RuimVerlopenSessiesOp(nu.AddHours(24).AddSeconds(1));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome WHERE item IS NOT NULL"));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_outcome"));

        Module.RuimVerlopenSessiesOp(nu.AddDays(31));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM playback_outcome"));
        Assert.Equal(1, Getal("SELECT SUM(aantal) FROM outcome_aggregate WHERE methode = 'direct_play'"));
        Module.RuimVerlopenSessiesOp(nu.AddDays(367));
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM outcome_aggregate"));
    }

    [Fact]
    public async Task GebruikerVerwijderd_GeenRijMetGuidOfHmacInTabellenEnBestand()
    {
        Module.RegistreerWaarneming(_ik, "tv-woonkamer-1", "Jellyfin Web", "10.11.0", "ps-1", "item-1", Direct(), _h.Klok.Nu);
        Assert.Equal(202, (await _h.Roep("playback.outcomes", """{"play_session_id":"ps-2","item_id":"i","method":"DirectPlay","outcome":"ok"}""", Sleutel())).Status);
        Module.RegistreerWaarneming(_ander, "telefoon-2", "Jellyfin Android", "0.17", "ps-3", "item-3", Direct(), _h.Klok.Nu);
        var hmac = Module.GebruikerHmac(_ik);
        Assert.True(Module.TelGebruiker(_ik) >= 3);

        _h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Privacy.PrivacyService>().VerwijderGebruiker(_ik);

        Assert.Equal(0, Module.TelGebruiker(_ik));
        Assert.Equal(0, Getal($"SELECT COUNT(*) FROM playback_outcome WHERE gebruiker_hmac = '{hmac}' OR apparaat = '{Module.ApparaatPseudoniem("tv-woonkamer-1")}'"));
        Assert.Equal(0, Getal($"SELECT COUNT(*) FROM device_profile WHERE gebruiker_hmac = '{hmac}'"));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_outcome"));
        var inhoud = Encoding.ASCII.GetString(await File.ReadAllBytesAsync(_h.Dienst<JlPaths>().ModuleDb("devices"), TestContext.Current.CancellationToken));
        Assert.DoesNotContain(hmac, inhoud, StringComparison.Ordinal);
        Assert.DoesNotContain(_ik.ToString("N"), inhoud, StringComparison.Ordinal);
    }

    [Fact]
    public void Afstemming_ZetVerdwenenApparaatInactiefMaarBevriestBijMeerDan5Procent()
    {
        var nu = _h.Klok.Nu;
        for (var i = 0; i < 40; i++)
        {
            Module.RegistreerWaarneming(_ik, "apparaat-" + i, "Jellyfin Web", "1", "ps-" + i, null, Direct(), nu);
        }

        Assert.Equal(1, Module.StemAf(Enumerable.Range(1, 39).Select(i => "apparaat-" + i), nu));
        Assert.False(Module.AfstemmingBevroren);
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM device_profile WHERE staat = 'inactief'"));
        Assert.Equal(40, Getal("SELECT COUNT(*) FROM device_profile"));

        Assert.Equal(0, Module.StemAf(Enumerable.Range(10, 30).Select(i => "apparaat-" + i), nu));
        Assert.True(Module.AfstemmingBevroren);
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM device_profile WHERE staat = 'inactief'"));

        Module.RegistreerWaarneming(_ik, "apparaat-0", "Jellyfin Web", "1", "ps-terug", null, Direct(), nu);
        Assert.Equal(0, Getal("SELECT COUNT(*) FROM device_profile WHERE staat = 'inactief'"));
    }

    [Fact]
    public async Task Overdracht_ZonderRuweUitkomstenEnMetPreviewHash()
    {
        Module.RegistreerWaarneming(_ik, "tv-woonkamer-1", "Jellyfin Web", "10.11.0", "ps-1", "item-1", Direct(), _h.Klok.Nu);
        _h.Sessies.Wie = new SessieIdentiteit(_ander, true, false);
        var pad = new Dictionary<string, string> { ["slug"] = "devices" };
        var bundel = (await _h.Roep("modules.export", pad: pad)).Json!.AsObject();
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ModuleBundel", bundel));
        foreach (var verboden in new[] { "ps-1", "item", "combinatie", "hevc", Module.ApparaatPseudoniem("tv-woonkamer-1"), Module.GebruikerHmac(_ik) })
        {
            Assert.DoesNotContain(verboden, bundel.ToJsonString(), StringComparison.Ordinal);
        }

        var voorbeeld = await _h.Roep("modules.import.preview", bundel.ToJsonString(), pad: pad);
        Assert.Equal(200, voorbeeld.Status);
        Assert.Null(voorbeeld.Json!["counts"]!["regels"]); // zonder regels dezelfde tellingen als vóór B03-066 (JLT-68-proef)
        var toegepast = await _h.Roep("modules.import.apply", $$"""{"preview_hash":"{{voorbeeld.Json!["preview_hash"]}}"}""", Sleutel(), pad);
        Assert.Equal(200, toegepast.Status);
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_outcome"));
    }

    [Fact]
    public void Migratie2_IsToevoegendEnBehoudtPrototypeRijen()
    {
        var paden = _h.Dienst<JlPaths>();
        var pad = paden.ModuleDb("devices");
        var v1 = "CREATE TABLE playback_sessions(sessie TEXT NOT NULL, gebruiker TEXT NOT NULL, apparaat TEXT NOT NULL, methode TEXT NOT NULL, "
            + "hardware INTEGER NOT NULL, gestart INTEGER NOT NULL, gestopt INTEGER, PRIMARY KEY(sessie, gebruiker));"
            + "CREATE INDEX playback_sessions_gestart ON playback_sessions(gestart);";
        new JlDatabase(paden, pad, [ModuleBasis.InstellingenTabel, v1]).Met(v =>
            JlDatabase.Voer(v, "INSERT INTO playback_sessions VALUES('o_1', $g, 'o_2', 'transcode', 1, $nu, NULL)", ("$g", _ik.ToString("N")), ("$nu", _h.Klok.Nu.ToUnixTimeSeconds())));

        Assert.Equal(1, Module.Status(_h.Klok.Nu)["sessies"]!.GetValue<long>());
        Assert.Equal(7, Getal("PRAGMA user_version"));
        // Migratie 6 (S-G4-07): server_correction staat standaard uit.
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM pragma_table_info('device_profile') WHERE name = 'server_correction' AND dflt_value = '0' AND \"notnull\" = 1"));
        Assert.Equal(1, Getal("SELECT COUNT(*) FROM playback_sessions"));
        Assert.Equal(3, Getal("SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name IN ('device_profile', 'playback_outcome', 'outcome_aggregate')"));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.GetDirectoryName(pad)!, "devices.db.v*.bak"));
        Assert.Equal(1, Module.VerwijderGebruiker(_ik));
    }
}
