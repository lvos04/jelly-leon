using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>
/// S-G4-17 (B03-078): F6 als taakbron en connectorbron. MediaGuard alleen via een nagebootste viewer, de Hub alleen via
/// de harnas; geen echte NAS, MediaGuard of Hub.
/// </summary>
public sealed class SegmentConnectorTests : IDisposable
{
    private const long S = TimeSpan.TicksPerSecond;
    private static readonly JsonObject _openapi = OpenApiBouwer.Bouw();
    private readonly Harnas _h = new();
    private readonly Guid _bib = Guid.NewGuid();
    private readonly Guid _serie = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SegmentsModule Module => _h.Dienst<SegmentsModule>();

    public void Dispose() => _h.Dispose();

    private SegmentItem Nieuw(int ep, params Tijdvak[] vakken) => new(Guid.NewGuid(), _bib, _serie, 1, ep, 1200 * S, 12345,
        SegmentGegevens.Hash("synthetisch-" + ep), vakken.Length > 0 ? vakken : [new(MediaSegmentType.Intro, 10 * S, 30 * S, "chapter", .9)]);

    [Theory]
    [InlineData("Schrijfbaar", 1, false, "Ok", true, "down", "media_mount_writable")]
    [InlineData("AlleenLezen", 0, false, "Ok", true, "down", "provider_not_registered")]
    [InlineData("AlleenLezen", 2, false, "Ok", true, "down", "multiple_providers_active")]
    [InlineData("AlleenLezen", 1, true, "Geweigerd", true, "degraded", "orphans_frozen")]
    [InlineData("Onbekend", 1, false, "Geweigerd", true, "degraded", "mg_key_wrong_role")]
    [InlineData("Onbekend", 1, false, "Onbereikbaar", true, "unknown", "media_mount_unknown")]
    [InlineData("AlleenLezen", 1, false, "Onbereikbaar", false, "unknown", "mediaguard_unknown")]
    [InlineData("AlleenLezen", 1, false, "Onbekend", true, "unknown", "mediaguard_unknown")]
    [InlineData("AlleenLezen", 1, false, "Onbekend", false, "healthy", "ok")]
    [InlineData("AlleenLezen", 1, false, "Ok", true, "healthy", "ok")]
    public void Gezondheid_DeErnstigsteRedenWint(string mount, int providers, bool bevroren, string mg, bool opDeNas, string health, string reden)
    {
        // De enums zijn internal; een publieke theorie krijgt ze als naam.
        Assert.Equal((health, reden), SegmentDienst.Gezondheid(Enum.Parse<MountCheck.Uitkomst>(mount), providers, bevroren, Enum.Parse<MgStatus>(mg), opDeNas));
    }

    [Theory]
    [InlineData("operator", "degraded", "mg_key_wrong_role", "wrong_role")]
    [InlineData("admin", "degraded", "mg_key_wrong_role", "wrong_role")]
    [InlineData(null, "unknown", "media_mount_unknown", "unknown")] // MediaGuard onbereikbaar: geen crash, eerlijk onbekend
    public async Task Status_MediaGuardMetVerkeerdeRolOfOnbereikbaar(string? rol, string health, string reden, string mgStand)
    {
        using var h = new Harnas(extraDiensten: d => d.AddSingleton<IMediaGuardVervoer>(new RolVervoer(rol)));
        h.Schakelaars.Zet("segments", true);
        await h.Dienst<MediaGuardClient>().VerversAsync(Ct);

        var status = h.Dienst<SegmentDienst>().Status();

        Assert.Equal((health, reden, mgStand), (status["health"]!.GetValue<string>(), status["reason"]!.GetValue<string>(), status["mediaguard"]!["state"]!.GetValue<string>()));
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "SegmentStatus", JsonNode.Parse(status.ToJsonString())));
        Assert.Equal("schatting", status["backlog"]!["soort"]!.GetValue<string>());
    }

    [Fact]
    public async Task Connector_DekkingEnReview_AlleenMetPinAlleenAantallenEnOndoorzichtigeIds()
    {
        _h.Schakelaars.Zet("segments", true);
        var gewoon = Nieuw(1);
        var twijfel = Nieuw(2, new Tijdvak(MediaSegmentType.Outro, 1100 * S, 1180 * S, "detected", .5));
        foreach (var item in new[] { gewoon, twijfel, Nieuw(3) })
        {
            Module.BewaarAnalyse(item);
        }

        Module.LegPublicatieVast(_bib, null, "shadow", Module.Versie, null, "beheer", _h.Klok.Nu);

        // Zonder pin: niets.
        var zonderPin = await _h.RoepHub("connector.items", _h.Hub.Token(_h.Klok.Nu), query: "type=segment_coverage");
        Assert.Equal((401, "unauthorized", "not_linked"), (zonderPin.Status, zonderPin.Code, zonderPin.Reden));

        _h.Koppel();
        var dekking = await _h.RoepHub("connector.items", _h.Hub.Token(_h.Klok.Nu), query: "type=segment_coverage");
        Assert.Equal(200, dekking.Status);
        Assert.Empty(SchemaControle.Afwijkingen(_openapi, "ItemsPagina", dekking.Json));
        var bib = Assert.Single(dekking.Json!["items"]!.AsArray())!;
        Assert.Matches("^o_[0-9a-f]{32}$", bib["id"]!.GetValue<string>());
        Assert.Equal((3, 2, 1, 0, 1, "shadow"), (bib["episodes"]!.GetValue<int>(), bib["with_intro"]!.GetValue<int>(), bib["with_outro"]!.GetValue<int>(),
            bib["with_recap"]!.GetValue<int>(), bib["review_open"]!.GetValue<int>(), bib["publication"]!.GetValue<string>()));
        Assert.Equal("schatting", bib["backlog_estimate_kind"]!.GetValue<string>());

        var review = await _h.RoepHub("connector.items", _h.Hub.Token(_h.Klok.Nu), query: "type=segment_review");
        Assert.Equal(200, review.Status);
        var serie = Assert.Single(review.Json!["items"]!.AsArray())!;
        Assert.Equal("series", serie["scope"]!.GetValue<string>());
        Assert.Equal("""{"realign_needed":0,"orphan":0,"low_confidence":1}""", serie["by_reason"]!.ToJsonString());

        foreach (var tekst in new[] { dekking.Json.ToJsonString(), review.Json.ToJsonString() })
        {
            foreach (var verboden in new[] { _bib.ToString("N"), _bib.ToString("D"), _serie.ToString("N"), _serie.ToString("D"), gewoon.ItemId.ToString("N"), _h.Map })
            {
                Assert.DoesNotContain(verboden, tekst, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Voorstellen, toepassen en terugdraaien bestaan voor de Hub niet (F6.5.6).
        string[] kop = ["Idempotency-Key: " + Guid.NewGuid()];
        var voorstel = await _h.RoepHub("connector.propose", _h.Hub.Token(_h.Klok.Nu), """{"type":"segment_review"}""", kop);
        Assert.Equal((501, "capability_unavailable"), (voorstel.Status, voorstel.Code));
    }

    [Theory]
    [InlineData("title", "\"Geheime titel\"")]
    [InlineData("path", "\"/media/serie/a.mkv\"")]
    [InlineData("user_id", "\"u1\"")]
    public void Event_MetTitelPadOfGebruikerWordtGeweigerd(string veld, string waarde)
    {
        var payload = Klaar();
        payload[veld] = JsonNode.Parse(waarde);
        Assert.Equal(veld, SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, payload));
        Assert.Throws<ArgumentException>(() => Module.Meld(SegmentsModule.AnalyseKlaarEvent, "media_library", "o_" + new string('a', 32), payload));
        Assert.Empty(_h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 10).Events);
    }

    [Fact]
    public void Event_SchemaVanF655()
    {
        Assert.Null(SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, Klaar()));
        Assert.Null(SegmentsModule.EventAfwijking(SegmentsModule.WezenEvent, new JsonObject { ["orphaned"] = 51, ["threshold"] = new JsonObject { ["percent"] = 5, ["items"] = 50 } }));

        var zonder = Klaar();
        zonder.Remove("backlog");
        Assert.Equal("backlog", SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, zonder));
        var negatief = Klaar();
        negatief["items_analyzed"] = -1;
        Assert.Equal("items_analyzed", SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, negatief));
        var tekst = Klaar();
        tekst["duration_s"] = "12";
        Assert.Equal("duration_s", SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, tekst));
        var scope = Klaar();
        scope["scope"] = "Geheime bibliotheek";
        Assert.Equal("scope", SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, scope));
        var extra = Klaar();
        extra["published"]!["title"] = 1;
        Assert.Equal("published", SegmentsModule.EventAfwijking(SegmentsModule.AnalyseKlaarEvent, extra));
        Assert.Equal("event_type", SegmentsModule.EventAfwijking("media.segment_other", Klaar()));

        Module.Meld(SegmentsModule.AnalyseKlaarEvent, "media_library", "o_" + new string('a', 32), Klaar());
        var e = Assert.Single(_h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 10).Events);
        Assert.Equal(SegmentsModule.AnalyseKlaarEvent, e["event_type"]!.GetValue<string>());
    }

    [Fact]
    public void VervangenDoorMediaGuard_ZetAlleenDatItemOpOpnieuwUitlijnen()
    {
        _h.Schakelaars.Zet("segments", true);
        var (a, b) = (Nieuw(1), Nieuw(2));
        Module.BewaarAnalyse(a);
        Module.BewaarAnalyse(b);
        _h.Bibliotheek.Setup(l => l.GetItemById<Video>(a.ItemId)).Returns(new Movie { Id = a.ItemId, Path = "/media/serie/a.mkv" });
        _h.Bibliotheek.Setup(l => l.GetItemById<Video>(b.ItemId)).Returns(new Movie { Id = b.ItemId, Path = "/media/serie/b.mkv" });
        var dienst = _h.Dienst<SegmentDienst>();

        // MediaGuard ziet hetzelfde bestand onder een ander koppelpunt.
        dienst.OpVervangen(MediaGuardClient.BestandSleutel("/mnt/pool/serie/a.mkv"));
        dienst.VerwerkVervangen(Ct);

        Assert.True(Module.Vind(a.ItemId)!.Heruitlijnen);
        Assert.False(Module.Vind(b.ItemId)!.Heruitlijnen);
        Assert.Contains("realign_needed", SegmentsModule.Redenen(Module.Vind(a.ItemId)!));

        // Een tweede keer verwerken zonder nieuwe melding doet niets.
        dienst.VerwerkVervangen(Ct);
        Assert.False(Module.Vind(b.ItemId)!.Heruitlijnen);
    }

    private static JsonObject Klaar() => new()
    {
        ["scope"] = "library",
        ["items_analyzed"] = 12,
        ["published"] = new JsonObject { ["intro"] = 10, ["outro"] = 9, ["recap"] = 1, ["preview"] = 0 },
        ["review_needed"] = 2,
        ["postcredit_guards_applied"] = 1,
        ["duration_s"] = 340L,
        ["backlog"] = 0,
    };

    /// <summary>Een nagebootste MediaGuard met een vaste rol; zonder rol is ze onbereikbaar.</summary>
    private sealed class RolVervoer(string? rol) : IMediaGuardVervoer
    {
        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            if (rol is null)
            {
                return Task.FromException<MgAntwoord>(new IOException("verbinding verbroken"));
            }

            var body = route.Id switch
            {
                "auth.me" => "{\"role\":\"" + rol + "\"}",
                _ => MgF6Antwoorden.Standaard(route) ?? throw new InvalidOperationException("Na een verkeerde rol geen andere route: " + route.Id),
            };
            return Task.FromResult(new MgAntwoord(200, System.Text.Encoding.UTF8.GetBytes(body)));
        }
    }
}
