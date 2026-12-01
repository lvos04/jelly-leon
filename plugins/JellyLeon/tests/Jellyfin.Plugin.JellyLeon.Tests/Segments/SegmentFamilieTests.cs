using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>Families van terugkerende fragmenten en de routes 7 en 8 (B03-074) met tijdelijke SQLite en de werkelijke routefilters.</summary>
public sealed class SegmentFamilieTests : IDisposable
{
    private const long S = TimeSpan.TicksPerSecond;
    private readonly Harnas _h = new();
    private readonly Guid _bib = Guid.NewGuid();
    private readonly Guid _serie = Guid.NewGuid();
    private SegmentsModule Module => _h.Dienst<SegmentsModule>();

    public void Dispose() => _h.Dispose();

    private SegmentItem Nieuw(int ep) => new(Guid.NewGuid(), _bib, _serie, 1, ep, 100 * S, 12345, SegmentGegevens.Hash("fam-" + ep), []);

    private (SegmentItem A, SegmentItem B, string Id) Familie(string rol = "recurring")
    {
        _h.Schakelaars.Zet("segments", true);
        var a = Nieuw(1);
        var b = Nieuw(2);
        Module.BewaarAnalyse(a);
        Module.BewaarAnalyse(b);
        var id = Module.BewaarFamilies(_bib, _serie, [(rol, [new(a.ItemId, 0, 31 * S), new(b.ItemId, 0, 31 * S)])])[0]!;
        return (a, b, id);
    }

    private static string[] Kop(string etag) => ["Idempotency-Key: " + Guid.NewGuid().ToString("D"), "If-Match: " + etag];

    [Fact]
    public void FamilieKrijgtEenStabielIdEnBehoudtHaarLabelBijEenVolgendeAnalyse()
    {
        var (a, b, id) = Familie();
        var (familie, _) = Module.ZetLabel(id, "intro", Module.Families().Single().Etag, "beheer", _h.Klok.Nu);
        Assert.Equal("intro", familie.Effectief);
        var opnieuw = Module.BewaarFamilies(_bib, _serie, [("recurring", [new(a.ItemId, S, 31 * S), new(b.ItemId, S, 32 * S)])])[0];
        Assert.Equal(id, opnieuw);
        Assert.Equal("intro", Module.Families().Single().Label);
        Assert.Equal(MediaSegmentType.Intro, Module.Vind(a.ItemId)!.Kandidaten.Single(k => k.Bron == "propagated").Type);
    }

    [Fact]
    public void ZonderLabelBlijftHetFragmentInternEnIsHetGeenKandidaat()
    {
        var (a, _, _) = Familie();
        Module.BewaarDetectie(a.ItemId, [], null, [new Fragment(0, 31 * S, "0123456789abcdef0123456789abcdef")]);
        var item = Module.Vind(a.ItemId)!;
        Assert.Empty(item.Kandidaten);
        Assert.Single(item.Terugkerend!);
        Assert.Empty(Module.Gepubliceerd(a.ItemId));
    }

    [Fact]
    public void IgnoreTrektHetEffectTerugEnOnthoudtDeAfwijzing()
    {
        var (a, _, id) = Familie("intro");
        Module.BewaarDetectie(a.ItemId, [new(MediaSegmentType.Intro, 0, 31 * S, "detected", .8)]);
        Module.ZetLabel(id, "ignore", Module.Families().Single().Etag, "beheer", _h.Klok.Nu);
        var item = Module.Vind(a.ItemId)!;
        Assert.DoesNotContain(item.Kandidaten, k => k.Type == MediaSegmentType.Intro);
        Assert.NotEmpty(item.Afgewezen!);
    }

    [Fact]
    public async Task GewoneGebruikerKrijgt403OpRoute8EnEenEditorMoetIfMatchEnJuisteWaardeGeven()
    {
        var (a, _, id) = Familie();
        var gebruiker = Guid.NewGuid();
        var account = new Jellyfin.Database.Implementations.Entities.User("fixture", "fixture", "fixture") { Id = gebruiker };
        _h.Gebruikers.Setup(g => g.GetUserById(gebruiker)).Returns(account);
        var video = new Movie { Id = a.ItemId };
        _h.Bibliotheek.Setup(x => x.GetItemById<Video>(a.ItemId, account)).Returns(video);
        var pad = new Dictionary<string, string> { ["familyId"] = id };
        var etag = Module.Families().Single().Etag;
        var body = new JsonObject { ["label"] = "recap" }.ToJsonString();

        _h.Sessies.Wie = new SessieIdentiteit(gebruiker, false, false);
        var gewoon = await _h.Roep("segments.family.put", body, Kop(etag), pad);
        Assert.Equal(403, gewoon.Status);
        Assert.Equal("not_editor", gewoon.Reden);
        Assert.Equal(403, (await _h.Roep("segments.families", query: "series_id=" + _serie)).Status);
        Assert.Equal("recurring", Module.Families().Single().Effectief);

        _h.Schakelaars.Editors.Add(gebruiker);
        Assert.Equal(428, (await _h.Roep("segments.family.put", body, ["Idempotency-Key: " + Guid.NewGuid().ToString("D")], pad)).Status);
        Assert.Equal(412, (await _h.Roep("segments.family.put", body, Kop("\"fout\""), pad)).Status);
        Assert.Equal(422, (await _h.Roep("segments.family.put", new JsonObject { ["label"] = "onzin" }.ToJsonString(), Kop(etag), pad)).Status);
        var lijst = await _h.Roep("segments.families", query: "series_id=" + _serie);
        Assert.Equal(200, lijst.Status);
        Assert.Equal(id, lijst.Json!["families"]![0]!["family_id"]!.GetValue<string>());
        var gelukt = await _h.Roep("segments.family.put", body, Kop(etag), pad);
        Assert.Equal(200, gelukt.Status);
        Assert.Equal("recap", Module.Families().Single().Label);
        Assert.Equal(MediaSegmentType.Recap, Module.Vind(a.ItemId)!.Kandidaten.Single().Type);

        _h.Sessies.Wie = new SessieIdentiteit(gebruiker, false, true);
        Assert.Equal("kid_profile", (await _h.Roep("segments.family.put", body, Kop(Module.Families().Single().Etag), pad)).Reden);
    }
}
