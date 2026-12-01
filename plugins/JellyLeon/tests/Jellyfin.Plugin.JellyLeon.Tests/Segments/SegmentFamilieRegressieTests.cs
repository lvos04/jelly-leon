using System;
using System.Linq;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>Ronde 2: ignore groeit niet per analyse en bereikt ook leden die uit de familie vielen.</summary>
public sealed class SegmentFamilieRegressieTests : IDisposable
{
    private const long S = TimeSpan.TicksPerSecond;
    private readonly Harnas _h = new();
    private readonly Guid _bib = Guid.NewGuid();
    private readonly Guid _serie = Guid.NewGuid();
    private SegmentsModule Module => _h.Dienst<SegmentsModule>();

    public void Dispose() => _h.Dispose();

    private SegmentItem Nieuw(int ep) => new(Guid.NewGuid(), _bib, _serie, 1, ep, 100 * S, 12345, SegmentGegevens.Hash("r1-" + ep), []);

    [Fact]
    public void IgnoreGroeitNietBijElkeVolgendeAnalyse()
    {
        _h.Schakelaars.Zet("segments", true);
        var a = Nieuw(1); var b = Nieuw(2);
        Module.BewaarAnalyse(a); Module.BewaarAnalyse(b);
        (string, FamilieLid[])[] gevonden = [("intro", [new(a.ItemId, 0, 31 * S), new(b.ItemId, 0, 31 * S)])];
        var id = Module.BewaarFamilies(_bib, _serie, gevonden)[0]!;
        Module.ZetLabel(id, "ignore", Module.Families().Single().Etag, "beheer", _h.Klok.Nu);
        var na1 = Module.Vind(a.ItemId)!.Afgewezen?.Length ?? 0;
        for (var i = 0; i < 5; i++) { Module.BewaarFamilies(_bib, _serie, gevonden); }
        Assert.Equal(na1, Module.Vind(a.ItemId)!.Afgewezen?.Length ?? 0);
    }

    [Fact]
    public void IgnoreBereiktOokEenLidDatUitDeFamilieViel()
    {
        _h.Schakelaars.Zet("segments", true);
        var a = Nieuw(1); var b = Nieuw(2); var c = Nieuw(3);
        Module.BewaarAnalyse(a); Module.BewaarAnalyse(b); Module.BewaarAnalyse(c);
        var id = Module.BewaarFamilies(_bib, _serie, [("recurring", [new(a.ItemId, 0, 31 * S), new(b.ItemId, 0, 31 * S), new(c.ItemId, 0, 31 * S)])])[0]!;
        Module.ZetLabel(id, "intro", Module.Families().Single().Etag, "beheer", _h.Klok.Nu);
        Assert.Contains(Module.Vind(c.ItemId)!.Kandidaten, k => k.Bron == "propagated");
        // Volgende analyse met een deel van de caches (bv. na cacheversie 3): c ontbreekt.
        Assert.Equal(id, Module.BewaarFamilies(_bib, _serie, [("recurring", [new(a.ItemId, 0, 31 * S), new(b.ItemId, 0, 31 * S)])])[0]);
        Module.ZetLabel(id, "ignore", Module.Families().Single().Etag, "beheer", _h.Klok.Nu);
        Assert.DoesNotContain(Module.Vind(a.ItemId)!.Kandidaten, k => k.Bron == "propagated");
        Assert.DoesNotContain(Module.Vind(c.ItemId)!.Kandidaten, k => k.Bron == "propagated");
    }
}
