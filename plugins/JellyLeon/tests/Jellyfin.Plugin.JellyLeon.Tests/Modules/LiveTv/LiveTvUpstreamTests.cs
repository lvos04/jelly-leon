using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.LiveTv;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.LiveTv;

/// <summary>overlap-check leest de upstream Live TV-timers alleen-lezen mee (S-G4-53, optie a).</summary>
public sealed class LiveTvUpstreamTests : IDisposable
{
    private static readonly Guid _kanaalU = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private readonly Mock<ILiveTvManager> _liveTv = new(MockBehavior.Strict);
    private readonly List<TimerInfoDto> _timers = [];
    private readonly Harnas _h;

    public LiveTvUpstreamTests()
    {
        _liveTv.Setup(m => m.GetTimers(It.IsAny<TimerQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new QueryResult<TimerInfoDto>([.. _timers]));
        _h = Harnas(_liveTv.Object);
    }

    public void Dispose() => _h.Dispose();

    private Harnas Harnas(ILiveTvManager? liveTv)
    {
        var h = new Harnas(extraDiensten: d =>
        {
            if (liveTv is not null)
            {
                d.AddSingleton(liveTv);
            }
        });
        h.Koppel();
        h.Schakelaars.Zet("livetv", true);
        Directory.CreateDirectory(Path.Combine(h.Map, "media"));
        h.Media.Mappen.Add(Path.Combine(h.Map, "media"));
        return h;
    }

    private static string[] Idem(string? ifMatch = null) => ifMatch is null ? ["Idempotency-Key: " + Guid.NewGuid()] : ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + ifMatch];

    private static async Task Tuners(Harnas h, string tuners)
    {
        var huidig = await h.Roep("livetv.settings.get");
        var body = $$"""{"recording_path":"{{Path.Combine(h.Map, "opnamen")}}","quota_mb":100,"min_free_mb":0,"retention_days":14,"gpu_lane_slots":0,"tuners":{{tuners}}}""";
        Assert.Equal(200, (await h.Roep("livetv.settings.put", body, Idem(huidig.Kop["ETag"]))).Status);
    }

    private static string Verzoek(Harnas h, string kanaal, int startMin, int duurMin, string tuner = "t1", string? uitsluit = null) =>
        $$"""{"title":"Nieuw","channel_id":"{{kanaal}}","tuner_id":"{{tuner}}","start":"{{h.Klok.Nu.AddMinutes(startMin):yyyy-MM-ddTHH:mm:ssZ}}","end":"{{h.Klok.Nu.AddMinutes(startMin + duurMin):yyyy-MM-ddTHH:mm:ssZ}}"{{(uitsluit is null ? "" : ",\"exclude_timer_id\":\"" + uitsluit + "\"")}}}""";

    private TimerInfoDto Timer(string id, int startMin, int duurMin, RecordingStatus status = RecordingStatus.New, int voor = 0, int na = 0) => new()
    {
        Id = id,
        Name = "Upstream " + id,
        ChannelId = _kanaalU,
        StartDate = _h.Klok.Nu.AddMinutes(startMin).UtcDateTime,
        EndDate = _h.Klok.Nu.AddMinutes(startMin + duurMin).UtcDateTime,
        Status = status,
        PrePaddingSeconds = voor,
        PostPaddingSeconds = na,
    };

    [Fact]
    public async Task UpstreamTimer_Overlapt_StaatInConflictsMetBronEnTunerCapaciteit()
    {
        await Tuners(_h, """[{"id":"t1","max_concurrent":1}]""");
        _timers.Add(Timer("timer-1", 5, 60));

        var antwoord = await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 30, 60), Idem());

        Assert.Equal(200, antwoord.Status);
        Assert.True(antwoord.Json!["overlap"]!.GetValue<bool>());
        var conflict = Assert.Single(antwoord.Json["conflicts"]!.AsArray())!;
        Assert.Equal("timer-1", conflict["id"]!.GetValue<string>());
        Assert.Equal("upstream_timer", conflict["source"]!.GetValue<string>());
        Assert.Equal(_kanaalU.ToString("N"), conflict["channel_id"]!.GetValue<string>());
        Assert.Null(conflict["tuner_id"]);
        Assert.Equal("gepland", conflict["status"]!.GetValue<string>());
        var beperking = antwoord.Json["constraints"]![0]!;
        Assert.Equal(("tuner_capacity", "t1", 1), (beperking["code"]!.GetValue<string>(), beperking["tuner_id"]!.GetValue<string>(), beperking["max"]!.GetValue<int>()));
    }

    [Fact]
    public async Task ExcludeTimerId_SluitDieTimerUit()
    {
        await Tuners(_h, """[{"id":"t1","max_concurrent":1}]""");
        _timers.Add(Timer("timer-1", 5, 60));

        var antwoord = await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 30, 60, uitsluit: "timer-1"), Idem());

        Assert.False(antwoord.Json!["overlap"]!.GetValue<bool>());
        Assert.Empty(antwoord.Json["conflicts"]!.AsArray());
    }

    [Fact]
    public async Task EenPluginOpnamePlusEenUpstreamTimerOpTweeTuners_VulDeCapaciteit()
    {
        await Tuners(_h, """[{"id":"t1","max_concurrent":1},{"id":"t2","max_concurrent":1}]""");
        Assert.Equal(200, (await _h.Roep("livetv.recordings.create", Verzoek(_h, "kanaal-a", 5, 60), Idem())).Status);
        Assert.False((await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-c", 30, 30, "t2"), Idem())).Json!["overlap"]!.GetValue<bool>());
        _timers.Add(Timer("timer-1", 5, 60));

        var derde = await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-c", 30, 30, "t2"), Idem());

        Assert.True(derde.Json!["overlap"]!.GetValue<bool>());
        Assert.Equal(2, derde.Json["conflicts"]!.AsArray().Count);
        Assert.Equal(2, derde.Json["constraints"]![0]!["max"]!.GetValue<int>());
        Assert.Equal(2, derde.Json["conflicts"]!.AsArray().Select(c => c!["source"]!.GetValue<string>()).Distinct().Count());
    }

    [Fact]
    public async Task PaddingVergrootHetVenster_AfgerondeTimersTellenNietMee()
    {
        await Tuners(_h, """[{"id":"t1","max_concurrent":1}]""");
        _timers.Add(Timer("timer-1", 30, 30, voor: 600, na: 600));
        _timers.Add(Timer("klaar", 5, 120, RecordingStatus.Completed));
        _timers.Add(Timer("geannuleerd", 5, 120, RecordingStatus.Cancelled));

        Assert.True((await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 10, 15), Idem())).Json!["overlap"]!.GetValue<bool>());
        Assert.True((await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 65, 10), Idem())).Json!["overlap"]!.GetValue<bool>());
        Assert.False((await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 75, 10), Idem())).Json!["overlap"]!.GetValue<bool>());
        Assert.False((await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 0, 15), Idem())).Json!["overlap"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ZonderLiveTvOfBijEenFout_ValtTerugOpDeEigenOpnames()
    {
        foreach (var liveTv in new ILiveTvManager?[] { null, ThrowingManager() })
        {
            using var h = Harnas(liveTv);
            await Tuners(h, """[{"id":"t1","max_concurrent":1}]""");
            Assert.Equal(200, (await h.Roep("livetv.recordings.create", Verzoek(h, "kanaal-a", 5, 60), Idem())).Status);

            var antwoord = await h.Roep("livetv.overlap", Verzoek(h, "kanaal-b", 30, 60), Idem());

            Assert.Equal(200, antwoord.Status);
            Assert.True(antwoord.Json!["overlap"]!.GetValue<bool>());
            Assert.Equal("plugin", antwoord.Json["conflicts"]![0]!["source"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task UpstreamLiveTv_WordtAlleenGelezen()
    {
        await Tuners(_h, """[{"id":"t1","max_concurrent":1}]""");
        _timers.Add(Timer("timer-1", 5, 60));
        await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 30, 60), Idem());
        await _h.Roep("livetv.overlap", Verzoek(_h, "kanaal-b", 30, 60, uitsluit: "timer-1"), Idem());

        Assert.NotEmpty(_liveTv.Invocations);
        Assert.All(_liveTv.Invocations, i => Assert.Equal("GetTimers", i.Method.Name));
    }

    private static ILiveTvManager ThrowingManager()
    {
        var m = new Mock<ILiveTvManager>();
        m.Setup(x => x.GetTimers(It.IsAny<TimerQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("upstream stuk"));
        return m.Object;
    }
}
