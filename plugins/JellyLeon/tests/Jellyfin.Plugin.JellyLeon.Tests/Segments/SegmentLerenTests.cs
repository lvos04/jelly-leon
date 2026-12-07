using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Segments;

/// <summary>
/// Leren van bevestigde correcties (S-G4-40, B03-075): doorgeven per variant, gezag en bescherming, kalibratie met holdout en
/// terugrol, routes 10, 11 en 13 en de opruiming van meldingen. Negatieve gevallen (a) tot en met (f) uit de opdracht staan bij de testnaam.
/// </summary>
public sealed class SegmentLerenTests : IDisposable
{
    private const long S = TimeSpan.TicksPerSecond;
    private readonly Harnas _h;
    private readonly Guid _bib = Guid.NewGuid();
    private readonly Guid _serie = Guid.NewGuid();
    private readonly Guid _redacteur = Guid.NewGuid();
    private readonly Guid _kijker = Guid.NewGuid();
    private readonly Dictionary<Guid, User> _accounts = [];

    public SegmentLerenTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton(new Mock<IDisplayPreferencesManager>(MockBehavior.Strict).Object));
        _h.Schakelaars.Zet("segments", true);
        foreach (var id in new[] { _redacteur, _kijker })
        {
            var account = new User("fixture", "fixture", "fixture") { Id = id };
            _accounts[id] = account;
            _h.Gebruikers.Setup(g => g.GetUserById(id)).Returns(account);
        }

        _h.Schakelaars.Editors.Add(_redacteur);
        Als(_redacteur);
    }

    private SegmentsModule Module => _h.Dienst<SegmentsModule>();

    public void Dispose() => _h.Dispose();

    private void Als(Guid gebruiker, bool beheerder = false) => _h.Sessies.Wie = new SessieIdentiteit(gebruiker, beheerder, false);

    private static Guid NieuwId(bool holdout)
    {
        while (true)
        {
            var id = Guid.NewGuid();
            if (SegmentsModule.InHoldout(id) == holdout)
            {
                return id;
            }
        }
    }

    /// <summary>Een aflevering met een gedetecteerde intro (10–40 s) en aftiteling, zichtbaar voor redacteur en kijker.</summary>
    private SegmentItem Aflevering(int ep, Guid? id = null, double zekerheid = .9, int seizoen = 1)
    {
        var item = new SegmentItem(id ?? Guid.NewGuid(), _bib, _serie, seizoen, ep, 1200 * S, 12345, SegmentGegevens.Hash("leer-" + ep),
            [new(MediaSegmentType.Intro, 10 * S, 40 * S, "detected", zekerheid), new(MediaSegmentType.Outro, 1100 * S, 1190 * S, "detected", .9)]);
        Module.BewaarAnalyse(item);
        var video = new Episode { Id = item.ItemId, SeriesId = _serie, RunTimeTicks = item.Duur, DateModified = new DateTime(12345, DateTimeKind.Utc) };
        _h.Bibliotheek.Setup(b => b.GetCollectionFolders(video)).Returns([new Folder { Id = _bib }]);
        _h.Bibliotheek.Setup(b => b.GetItemById(item.ItemId)).Returns(video);
        foreach (var g in _accounts.Values)
        {
            _h.Bibliotheek.Setup(b => b.GetItemById<Video>(item.ItemId, g)).Returns(video);
        }

        return Module.Vind(item.ItemId)!;
    }

    /// <summary>Eén variant: de intro van elke aflevering als familielid (tweede aflevering 10 s later).</summary>
    private void Variant(params (SegmentItem Item, double Start, double Einde)[] leden) =>
        Module.BewaarFamilies(_bib, _serie, [("recurring", leden.Select(l => new FamilieLid(l.Item.ItemId, (long)(l.Start * S), (long)(l.Einde * S))).ToArray())]);

    private string Etag(SegmentItem item) => SegmentsModule.ItemEtag(Module.Vind(item.ItemId)!);

    private static string[] Kop(string? etag = null) => etag is null
        ? ["Idempotency-Key: " + Guid.NewGuid().ToString("D")]
        : ["Idempotency-Key: " + Guid.NewGuid().ToString("D"), "If-Match: " + etag];

    private static Dictionary<string, string> Pad(SegmentItem item) => new() { ["itemId"] = item.ItemId.ToString() };

    private Guid Vak(SegmentItem item, MediaSegmentType type) => SegmentsModule.SegmentId(item.ItemId, Module.Vind(item.ItemId)!.Kandidaten.First(k => k.Type == type));

    private Task<Antwoord> Corrigeer(SegmentItem item, string op, MediaSegmentType type = MediaSegmentType.Intro, double? start = null, double? einde = null, bool variant = false)
    {
        var body = new JsonObject { ["op"] = op, ["segment_id"] = Vak(item, type).ToString() };
        if (start is double a && einde is double b)
        {
            body["start_s"] = a;
            body["end_s"] = b;
        }

        if (variant)
        {
            body["scope"] = "variant";
        }

        return _h.Roep("segments.correct", body.ToJsonString(), Kop(Etag(item)), Pad(item));
    }

    private T MetDb<T>(Func<SqliteConnection, T> werk)
    {
        using var v = new SqliteConnection("Data Source=" + _h.Dienst<JlPaths>().ModuleDb("segments") + ";Pooling=False");
        v.Open();
        return werk(v);
    }

    private void Publiceer() => Module.LegPublicatieVast(_bib, null, "published", MetDb(v => JlDatabase.Getal(v, "SELECT versie FROM beheer")), "test", "fixture", _h.Klok.Nu);

    private static string J(object? waarde) => JsonSerializer.Serialize(waarde);

    private static Tijdvak Intro(SegmentItem item) => item.Kandidaten.Single(k => k.Type == MediaSegmentType.Intro);

    [Fact]
    public void BewaakKniptElkeDoorgegevenGrensOpDePostCreditMarge()
    {
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, 1, 1200 * S, 1, "h", [], Beschermd: [[1150 * S, 1190 * S]]);
        var (vak, bewaakt) = SegmentsModule.Bewaak(item, new(MediaSegmentType.Outro, 1100 * S, 1180 * S, "propagated", 1));
        Assert.True(bewaakt);
        Assert.Equal(1148 * S, vak!.Einde); // 1150 s min PostCreditGuardSeconds (2 s)
        Assert.Equal((null, true), SegmentsModule.Bewaak(item, new(MediaSegmentType.Outro, 1149 * S, 1180 * S, "propagated", 1)));
        var (eof, _) = SegmentsModule.Bewaak(item with { Beschermd = null }, new(MediaSegmentType.Outro, 1100 * S, 1200 * S, "propagated", 1));
        Assert.Equal(1199 * S, eof!.Einde); // OutroEofGuardSeconds
        Assert.Equal(1150 * S, SegmentsModule.Bewaak(item, new(MediaSegmentType.Preview, 1150 * S, 1180 * S, "propagated", 1)).Vak!.Start);
    }

    /// <summary>S-G4-16, negatief (e): een doorgegeven Outro tot het einde eindigt met marge 0 op het bestandseinde en met 1,0 s ervoor.</summary>
    [Fact]
    public void BewaakVolgtOutroEofGuardSeconds_Marge0Tegen1Seconde()
    {
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, 1, 1200 * S, 1, "h", []);
        var vak = new Tijdvak(MediaSegmentType.Outro, 1100 * S, 1200 * S, "propagated", 1);
        Assert.Equal(1200 * S, SegmentsModule.Bewaak(item, vak, 0).Vak!.Einde);
        Assert.Equal(1199 * S, SegmentsModule.Bewaak(item, vak, 1.0).Vak!.Einde);
    }

    [Fact]
    public async Task E_ProposeZetAlleenVoorstellenEnPubliceertNiets()
    {
        var (a, b, c) = (Aflevering(1), Aflevering(2), Aflevering(3));
        Variant((a, 10, 40), (b, 20, 50), (c, 10, 40));
        Publiceer();
        var voor = new[] { b, c }.Select(i => J(Module.Vind(i.ItemId)) + J(Module.Gepubliceerd(i.ItemId))).ToArray();

        var antwoord = await Corrigeer(a, "adjust", start: 12, einde: 38, variant: true);

        Assert.Equal(200, antwoord.Status);
        Assert.Equal("propose", antwoord.Json!["propagation"]!["mode"]!.GetValue<string>());
        Assert.Equal(2, antwoord.Json["propagation"]!["proposed"]!.GetValue<int>());
        Assert.Equal(0, antwoord.Json["propagation"]!["applied"]!.GetValue<int>());
        for (var n = 0; n < 2; n++)
        {
            var item = new[] { b, c }[n];
            Assert.Equal(voor[n], J(Module.Vind(item.ItemId)) + J(Module.Gepubliceerd(item.ItemId)));
        }

        var voorstel = Assert.Single(Module.Voorstellen(b.ItemId));
        Assert.Equal(("propagated", 22 * S, 48 * S), (voorstel.Bron, voorstel.Start, voorstel.Einde));
        Assert.Equal(12 * S, Assert.Single(Module.Voorstellen(c.ItemId)).Start);
        Assert.Equal(2, Module.Review(_bib, _serie, _h.Klok.Nu).Count(p => p.Reden == "propagation"));
        var kandidaat = await _h.Roep("segments.item", pad: Pad(b), query: "view=candidate");
        Assert.Contains(kandidaat.Json!["segments"]!.AsArray(), s => s!["source"]?.GetValue<string>() == "propagated" && s["status"]?.GetValue<string>() == "review");
    }

    [Fact]
    public async Task ApplyHighConfidencePastAlleenVanaf90ProcentToeMetBronPropagated()
    {
        _h.Schakelaars.SegmentLeren = ("apply_high_confidence", true);
        var (a, b, c) = (Aflevering(1), Aflevering(2), Aflevering(3));
        Variant((a, 10, 40), (b, 20, 50), (c, 10, 50)); // c: lengteverhouding 30/40 = 0,75

        var antwoord = await Corrigeer(a, "adjust", start: 12, einde: 38, variant: true);

        Assert.Equal("apply", antwoord.Json!["propagation"]!["mode"]!.GetValue<string>());
        Assert.Equal(1, antwoord.Json["propagation"]!["applied"]!.GetValue<int>());
        Assert.Equal(1, antwoord.Json["propagation"]!["proposed"]!.GetValue<int>());
        var toegepast = Intro(Module.Vind(b.ItemId)!);
        Assert.Equal(("propagated", 22 * S, 48 * S, 1.0), (toegepast.Bron, toegepast.Start, toegepast.Einde, toegepast.Zekerheid));
        Assert.Empty(Module.Voorstellen(b.ItemId));
        Assert.Equal("detected", Intro(Module.Vind(c.ItemId)!).Bron);
        Assert.Equal(.75, Assert.Single(Module.Voorstellen(c.ItemId)).Zekerheid);
    }

    [Theory]
    [InlineData("off", true)]
    [InlineData("propose", false)]
    [InlineData("apply_high_confidence", false)]
    public async Task OffOfLerenUitGeeftNietsDoorEnKalibreertNiet(string doorgeven, bool leren)
    {
        _h.Schakelaars.SegmentLeren = (doorgeven, leren);
        var (a, b) = (Aflevering(1), Aflevering(2));
        Variant((a, 10, 40), (b, 20, 50));
        var voor = J(Module.Vind(b.ItemId));

        var antwoord = await Corrigeer(a, "adjust", start: 12, einde: 38, variant: true);

        Assert.Equal(200, antwoord.Status);
        Assert.Equal("off", antwoord.Json!["propagation"]!["mode"]!.GetValue<string>());
        Assert.Equal(voor, J(Module.Vind(b.ItemId)));
        Assert.Empty(Module.Voorstellen(b.ItemId));
        Assert.Equal(0, MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM voorstellen")));
        if (!leren)
        {
            Assert.Equal("learning_disabled", Module.Kalibreer(_bib, _h.Klok.Nu).Reden);
            Assert.Equal(0, MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM kalibratie")));
        }
    }

    [Fact]
    public async Task B_EenMenselijkVakWordtNooitOverschrevenEnEenBotsingWordtReview()
    {
        _h.Schakelaars.SegmentLeren = ("apply_high_confidence", true);
        var (a, b) = (Aflevering(1), Aflevering(2));
        Variant((a, 10, 40), (b, 20, 50));
        Assert.Equal(200, (await Corrigeer(b, "confirm")).Status);
        var mens = Module.Vind(b.ItemId)!;

        var antwoord = await Corrigeer(a, "adjust", start: 12, einde: 38, variant: true);

        Assert.Equal(0, antwoord.Json!["propagation"]!["applied"]!.GetValue<int>());
        Assert.Equal(J(mens), J(Module.Vind(b.ItemId)));
        Assert.Equal(("confirmed", 10 * S, 40 * S), (Intro(mens).Bron, Intro(mens).Start, Intro(mens).Einde));
        Assert.Empty(Module.Voorstellen(b.ItemId)); // een botsing is geen voorstel
        Assert.Contains(Module.Review(_bib, _serie, _h.Klok.Nu), p => p.ItemId == b.ItemId && p.Reden == "conflict");
    }

    [Fact]
    public async Task C_EenAfgewezenFragmentKomtNaHeranalyseEnDoorgifteNietTerug()
    {
        _h.Schakelaars.SegmentLeren = ("apply_high_confidence", true);
        var (a, b) = (Aflevering(1), Aflevering(2));
        Variant((a, 10, 40), (b, 10, 40));
        var oud = Intro(b);
        Assert.Equal(200, (await Corrigeer(b, "reject")).Status);

        Module.BewaarDetectie(b.ItemId, [oud, new(MediaSegmentType.Outro, 1100 * S, 1190 * S, "detected", .9)]);
        var antwoord = await Corrigeer(a, "adjust", start: 11, einde: 39, variant: true);

        Assert.Equal(0, antwoord.Json!["propagation"]!["applied"]!.GetValue<int>() + antwoord.Json["propagation"]!["proposed"]!.GetValue<int>());
        Assert.DoesNotContain(Module.Vind(b.ItemId)!.Kandidaten, k => k.Type == MediaSegmentType.Intro);
        Assert.Empty(Module.Voorstellen(b.ItemId));
    }

    [Fact]
    public async Task D_EenKijkersmeldingVeranderdGeenLabelOfGrens()
    {
        var (a, b) = (Aflevering(1), Aflevering(2));
        Variant((a, 10, 40), (b, 20, 50));
        Publiceer();
        var voor = J(Module.Vind(a.ItemId)) + J(Module.Gepubliceerd(a.ItemId)) + J(Module.Families(_serie));
        Als(_kijker);

        var melding = await _h.Roep("segments.report", new JsonObject { ["kind"] = "wrong_start", ["position_s"] = 12.5, ["segment_id"] = Vak(a, MediaSegmentType.Intro).ToString() }.ToJsonString(), Kop(), Pad(a));

        Assert.Equal(202, melding.Status);
        Assert.Equal(voor, J(Module.Vind(a.ItemId)) + J(Module.Gepubliceerd(a.ItemId)) + J(Module.Families(_serie)));
        Assert.Equal(0, MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM voorstellen")));
        Assert.Equal(0, MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM corrections")));
        Assert.Equal("empty_holdout", Module.Kalibreer(_bib, _h.Klok.Nu).Reden); // geen leervoorbeeld uit een melding
        Assert.Equal(1, Module.Kwaliteit(_bib, null)["by_type"]!["intro"]!["reports"]!.GetValue<int>());
    }

    /// <summary>Bevestigt (1) of wijst af (0) de gedetecteerde intro van een nieuwe aflevering met de opgegeven ruwe zekerheid.</summary>
    private async Task Voorbeeld(bool holdout, double zekerheid, bool bevestigen, int ep)
    {
        var item = Aflevering(ep, NieuwId(holdout), zekerheid);
        Assert.Equal(200, (await Corrigeer(item, bevestigen ? "confirm" : "reject")).Status);
    }

    [Fact]
    public async Task A_EenKalibratieDieDeHoldoutVerslechtertWordtNietActief()
    {
        var ep = 0;
        foreach (var (z, ja) in new[] { (.95, false), (.9, false), (.3, true), (.2, true), (.95, false), (.25, true) })
        {
            await Voorbeeld(false, z, ja, ++ep); // training leert het omgekeerde van de holdout
        }

        foreach (var (z, ja) in new[] { (.95, true), (.2, false), (.9, true) })
        {
            await Voorbeeld(true, z, ja, ++ep);
        }

        var k = Module.Kalibreer(_bib, _h.Klok.Nu);

        Assert.Equal(("holdout_worse", false, 3, 0), (k.Reden, k.Actief, k.HoldoutN, k.Schendingen));
        Assert.True(k.Nieuw > k.Basis);
        Assert.Equal(1, k.Versie);
        Assert.Null(Module.ActieveKalibratie(_bib));
    }

    [Fact]
    public async Task EenBetereKalibratieWordtActiefMetVersieEnKanTerugrollen()
    {
        var ep = 0;
        foreach (var (z, ja, holdout) in new[] { (.6, true, false), (.55, true, false), (.6, false, false), (.4, false, false), (.6, true, true), (.6, false, true) })
        {
            await Voorbeeld(holdout, z, ja, ++ep);
        }

        var eerste = Module.Kalibreer(_bib, _h.Klok.Nu);
        Assert.Equal(("activated", true, 1L), (eerste.Reden, eerste.Actief, eerste.Versie!.Value));
        Assert.True(eerste.Nieuw <= eerste.Basis);
        var tweede = Module.Kalibreer(_bib, _h.Klok.Nu);
        Assert.Equal(("activated", 2L), (tweede.Reden, tweede.Versie!.Value));
        Assert.Equal(2, Module.ActieveKalibratie(_bib));

        Assert.Equal(1, Module.RolKalibratieTerug(_bib));
        Assert.Equal(1, Module.ActieveKalibratie(_bib));
        Assert.Null(Module.RolKalibratieTerug(_bib));
        Assert.Null(Module.ActieveKalibratie(_bib));
    }

    [Fact]
    public async Task F_EenLegeHoldoutFaaltEnMeldtGeen100Procent()
    {
        Assert.Equal(("empty_holdout", 0), (Module.Kalibreer(_bib, _h.Klok.Nu).Reden, Module.Kalibreer(_bib, _h.Klok.Nu).HoldoutN));
        var ep = 0;
        foreach (var (z, ja) in new[] { (.9, true), (.2, false), (.8, true) })
        {
            await Voorbeeld(false, z, ja, ++ep);
        }

        var k = Module.Kalibreer(_bib, _h.Klok.Nu);

        Assert.Equal(("empty_holdout", false, 0), (k.Reden, k.Actief, k.HoldoutN));
        Assert.Null(k.Basis);
        Assert.Null(k.Nieuw);
        Assert.Null(k.Versie);
        Assert.Equal(0, MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM kalibratie")));
    }

    private Task<Antwoord> Analyseer(string soort, Guid id, string modus) => _h.Roep("segments.analyze",
        new JsonObject { ["scope"] = new JsonObject { ["kind"] = soort, ["id"] = id.ToString() }, ["mode"] = modus }.ToJsonString(), Kop());

    [Fact]
    public async Task Route10En11LeggenEenTaakVastEnWeigerenEenDubbele()
    {
        var a = Aflevering(1);
        Als(_redacteur, beheerder: true);
        _h.Dienst<SegmentDienst>().Draait = true;

        var eerste = await Analyseer("item", a.ItemId, "incremental");
        Assert.Equal(202, eerste.Status);
        Assert.Equal(1, eerste.Json!["queued_items"]!.GetValue<int>());
        var taak = eerste.Json["job_id"]!.GetValue<string>();
        var dubbel = await Analyseer("item", a.ItemId, "incremental");
        Assert.Equal((409, "already_queued", taak), (dubbel.Status, dubbel.Reden, dubbel.Json!["details"]!["job_id"]!.GetValue<string>()));
        Assert.Equal(202, (await Analyseer("item", a.ItemId, "rederive")).Status); // andere modus mag naast incremental
        Assert.Equal("already_queued", (await Analyseer("item", a.ItemId, "incremental")).Reden); // een open rederive dekt alles

        var stand = await _h.Roep("segments.job", pad: new() { ["jobId"] = taak });
        Assert.Equal(200, stand.Status);
        Assert.Equal(("queued", "incremental", 0, 1), (stand.Json!["state"]!.GetValue<string>(), stand.Json["mode"]!.GetValue<string>(),
            stand.Json["progress"]!["done"]!.GetValue<int>(), stand.Json["progress"]!["total"]!.GetValue<int>()));
        Module.StartTaken();
        Module.RondTaakAf(Guid.Parse(taak), "paused", "live_session");
        Assert.Equal("live_session", (await _h.Roep("segments.job", pad: new() { ["jobId"] = taak })).Json!["paused_reason"]!.GetValue<string>());
        Assert.Equal(404, (await _h.Roep("segments.job", pad: new() { ["jobId"] = Guid.NewGuid().ToString() })).Status);

        Assert.Equal(404, (await Analyseer("series", Guid.NewGuid(), "incremental")).Status);
        Assert.Equal(422, (await Analyseer("item", a.ItemId, "alles")).Status);
        _h.Dienst<SegmentDienst>().Draait = false;
        var weg = await Analyseer("item", a.ItemId, "incremental");
        Assert.Equal((503, "worker_unavailable"), (weg.Status, weg.Code));
    }

    [Fact]
    public async Task RederiveRaaktGeenMenselijkWerk()
    {
        var a = Aflevering(1);
        Assert.Equal(200, (await Corrigeer(a, "adjust", start: 12, einde: 38)).Status);
        var mens = Module.Vind(a.ItemId)!;

        Module.BewaarDetectie(a.ItemId, [new(MediaSegmentType.Intro, 5 * S, 45 * S, "detected", .99), new(MediaSegmentType.Outro, 1000 * S, 1190 * S, "detected", .99)]);

        var na = Module.Vind(a.ItemId)!;
        Assert.Equal(Intro(mens), Intro(na));
        Assert.Equal(1000 * S, na.Kandidaten.Single(k => k.Type == MediaSegmentType.Outro).Start); // alleen het afgeleide vak verandert
    }

    [Fact]
    public async Task Route13GeeftKwaliteitPerType()
    {
        var a = Aflevering(1);
        Assert.Equal(200, (await Corrigeer(a, "adjust", start: 12, einde: 38)).Status);
        Assert.Equal(200, (await Corrigeer(a, "reject", MediaSegmentType.Outro)).Status);
        Als(_redacteur, beheerder: true);

        var antwoord = await _h.Roep("segments.quality", query: "library_id=" + _bib);

        Assert.Equal(200, antwoord.Status);
        var intro = antwoord.Json!["by_type"]!["intro"]!;
        Assert.Equal((1, 2.0), (intro["corrected"]!.GetValue<int>(), intro["median_abs_correction_s"]!.GetValue<double>()));
        Assert.Equal(1, antwoord.Json["by_type"]!["credits"]!["rejected"]!.GetValue<int>());
        Assert.Equal(0, antwoord.Json["postcredit_guards_applied"]!.GetValue<int>());
        Assert.Equal(422, (await _h.Roep("segments.quality", query: "since=gisteren")).Status);
    }

    [Fact]
    public async Task NieuweRoutesGeven404BijModuleUitEn401ZonderSessie()
    {
        Als(_redacteur, beheerder: true);
        _h.Dienst<SegmentDienst>().Draait = true;
        var pad = new Dictionary<string, string> { ["jobId"] = Guid.NewGuid().ToString() };
        _h.Schakelaars.Zet("segments", false);
        Assert.Equal(404, (await Analyseer("library", _bib, "incremental")).Status);
        Assert.Equal(404, (await _h.Roep("segments.job", pad: pad)).Status);
        Assert.Equal(404, (await _h.Roep("segments.quality")).Status);
        _h.Schakelaars.Zet("segments", true);
        _h.Sessies.Wie = null;
        Assert.Equal(401, (await Analyseer("library", _bib, "incremental")).Status);
        Assert.Equal(401, (await _h.Roep("segments.job", pad: pad)).Status);
        Assert.Equal(401, (await _h.Roep("segments.quality")).Status);
    }

    [Fact]
    public async Task AfgehandeldeMeldingenVerdwijnenNa30DagenOokViaReviewEnCorrigeer()
    {
        var (a, b, c) = (Aflevering(1), Aflevering(2), Aflevering(3));
        long Meldingen() => MetDb(v => JlDatabase.Getal(v, "SELECT count(*) FROM reports"));
        Als(_kijker);
        foreach (var item in new[] { a, b })
        {
            Assert.Equal(202, (await _h.Roep("segments.report", new JsonObject { ["kind"] = "wrong_start", ["position_s"] = 12.5 }.ToJsonString(), Kop(), Pad(item))).Status);
        }

        Als(_redacteur);
        await Corrigeer(a, "confirm");
        _h.Klok.Nu = _h.Klok.Nu.AddDays(31);
        Assert.Equal(200, (await _h.Roep("segments.review")).Status);
        Assert.Equal(1, Meldingen()); // a afgehandeld en verlopen; b nog open

        await Corrigeer(b, "confirm");
        _h.Klok.Nu = _h.Klok.Nu.AddDays(31);
        await Corrigeer(c, "confirm");
        Assert.Equal(0, Meldingen());
    }

    // ---------- Referentie-audio-uitlijning (deel 2) ----------

    private static int Waarden(double seconden) => (int)Math.Round(seconden / Chromaprint.Stap);

    private static uint[] Willekeurig(Random rng, int aantal) => Enumerable.Range(0, aantal).Select(_ => (uint)rng.NextInt64(0, 1L << 32)).ToArray();

    /// <summary>Een afdruk van 1200 s eigen inhoud met het fragment (hergecodeerd: ≤ 2 bits ruis per waarde) op <paramref name="plek"/> s, of zonder.</summary>
    private static AudioAflevering Afdruk(Random rng, SegmentItem item, uint[] fragment, double? plek, int lengte = -1)
    {
        var waarden = Willekeurig(rng, Waarden(1200));
        if (plek is double p)
        {
            var deel = fragment.Take(lengte < 0 ? fragment.Length : lengte).Select(w => Enumerable.Range(0, rng.Next(3)).Aggregate(w, (x, _) => x ^ (1u << rng.Next(32)))).ToArray();
            // Zoals chromaprint: de laatste Venster waarden vatten ook de inhoud erna samen.
            Array.Copy(deel, 0, waarden, Waarden(p), deel.Length - Chromaprint.Venster);
        }

        return new AudioAflevering(item.ItemId, item.Seizoen ?? 0, item.Aflevering ?? 0, 1200, [new Afdruk(waarden, 1)], []);
    }

    private void ZetAudio(Dictionary<Guid, AudioAflevering> audio)
    {
        var dienst = _h.Dienst<SegmentDienst>();
        dienst.MagUitlijnen = () => true;
        dienst.Audio = i => audio.GetValueOrDefault(i.ItemId);
    }

    [Fact]
    public void UitlijningVindtHetVakOverDeHeleDuurEnWeigertEenGedeeltelijkeOfOntbrekendeIntro()
    {
        var rng = new Random(11);
        var intro = Willekeurig(rng, Waarden(25));
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, 1, 1200 * S, 1, "h", []);
        var bron = Afdruk(rng, item, intro, 300);

        var ver = ReferentieUitlijning.Zoek(bron, 300, 325, Afdruk(rng, item, intro, 1050))!.Value;
        Assert.InRange(ver.Van, 1049, 1051);
        Assert.InRange(ver.Tot, 1074, 1076);
        Assert.True(ver.Zekerheid >= .9);
        Assert.Null(ReferentieUitlijning.Zoek(bron, 300, 325, Afdruk(rng, item, intro, null))); // aflevering zonder intro
        Assert.Null(ReferentieUitlijning.Zoek(bron, 300, 325, Afdruk(rng, item, intro, 600, Waarden(8)))); // alleen een staartje: geen meerderheid
        Assert.Null(ReferentieUitlijning.Zoek(bron, 100, 100 + ReferentieUitlijning.MaxVak + 1, Afdruk(rng, item, intro, 600))); // te lang
        Assert.Null(ReferentieUitlijning.Zoek(bron, 300, 302, Afdruk(rng, item, intro, 600))); // te kort
    }

    [Fact]
    public void UitlijningVindtEenKopieDieUitFaseValtMetHetAfdrukraster()
    {
        var rng = new Random(13);
        var intro = Willekeurig(rng, Waarden(25));
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, 1, 1200 * S, 1, "h", []);
        var bron = Afdruk(rng, item, intro, 300);
        // Anders gecodeerd en verplaatst: het raster (0,124 s) valt anders, elke waarde past hooguit op een buurplek.
        var verschoven = intro.Select((_, k) => intro[Math.Clamp(k + rng.Next(-1, 2), 0, intro.Length - 1)]).ToArray();

        var ver = ReferentieUitlijning.Zoek(bron, 300, 325, Afdruk(rng, item, verschoven, 640))!.Value;

        Assert.InRange(ver.Van, 639, 641);
        Assert.InRange(ver.Tot, 664, 666);
        Assert.True(ver.Zekerheid >= ReferentieUitlijning.MinOvereenkomst);
    }

    [Fact]
    public void UitlijningWeigertDubbelzinnigeMuziekOpTweePlekken()
    {
        var rng = new Random(17);
        var intro = Willekeurig(rng, Waarden(25));
        var item = new SegmentItem(Guid.NewGuid(), _bib, _serie, 1, 1, 1200 * S, 1, "h", []);
        var bron = Afdruk(rng, item, intro, 300);
        var doel = Afdruk(rng, item, intro, 200);
        // Dezelfde muziek komt ook als inhoud voor (op 900 s): welke plek de intro is, valt uit audio niet te zeggen.
        Array.Copy(intro, 0, doel.Afdrukken[0].Waarden, Waarden(900), intro.Length - Chromaprint.Venster);

        Assert.Null(ReferentieUitlijning.Zoek(bron, 300, 325, doel));
        Assert.NotNull(ReferentieUitlijning.Zoek(bron, 300, 325, Afdruk(rng, item, intro, 200))); // één plek: wel
    }

    [Fact]
    public async Task IntroBuitenHetFamilievensterWordtViaReferentieAudioGevondenEnZonderIntroNietDoorgegeven()
    {
        var rng = new Random(7);
        var intro = Willekeurig(rng, Waarden(25));
        var (a, b, c, d) = (Aflevering(1), Aflevering(2), Aflevering(3), Aflevering(4));
        var anderSeizoen = Aflevering(1, seizoen: 2);
        // De detectie vond een andere familie (10–40 s); de echte intro staat overal elders.
        Variant((a, 10, 40), (b, 20, 50), (c, 10, 40), (d, 10, 40), (anderSeizoen, 10, 40));
        var audio = new Dictionary<Guid, AudioAflevering>
        {
            [a.ItemId] = Afdruk(rng, a, intro, 300), [b.ItemId] = Afdruk(rng, b, intro, 700), [c.ItemId] = Afdruk(rng, c, intro, 90),
            [d.ItemId] = Afdruk(rng, d, intro, null), [anderSeizoen.ItemId] = Afdruk(rng, anderSeizoen, intro, 500),
        };
        ZetAudio(audio);
        Publiceer();
        var publiek = new[] { b, c, d }.Select(i => J(Module.Gepubliceerd(i.ItemId))).ToArray();

        var antwoord = await Corrigeer(a, "adjust", start: 300, einde: 325, variant: true);

        Assert.Equal(200, antwoord.Status);
        Assert.Equal(2, antwoord.Json!["propagation"]!["proposed"]!.GetValue<int>());
        foreach (var (item, plek) in new[] { (b, 700.0), (c, 90.0) })
        {
            var voorstel = Assert.Single(Module.Voorstellen(item.ItemId));
            Assert.Equal((MediaSegmentType.Intro, "propagated"), (voorstel.Type, voorstel.Bron));
            Assert.InRange(voorstel.Start / (double)S, plek - 1, plek + 1);
            Assert.InRange(voorstel.Einde / (double)S, plek + 24, plek + 26);
        }

        Assert.Empty(Module.Voorstellen(d.ItemId)); // onterecht doorgegeven = 0
        Assert.Empty(Module.Voorstellen(anderSeizoen.ItemId)); // een ander seizoen is een andere variant
        Assert.Equal(publiek, new[] { b, c, d }.Select(i => J(Module.Gepubliceerd(i.ItemId))).ToArray()); // propose publiceert niets
    }

    [Fact]
    public async Task ReferentieAudioRaaktGeenMenselijkVakEnHoudtDePostCreditMarge()
    {
        _h.Schakelaars.SegmentLeren = ("apply_high_confidence", true);
        var rng = new Random(9);
        var intro = Willekeurig(rng, Waarden(25));
        var (a, mens, staart) = (Aflevering(1), Aflevering(2), Aflevering(3));
        Assert.Equal(200, (await Corrigeer(mens, "adjust", start: 600, einde: 630)).Status);
        var voorMens = J(Module.Vind(mens.ItemId));
        // De intro van "staart" loopt een beschermde post-credit-scène (1160–1190 s) in.
        Module.BewaarDetectie(staart.ItemId, [], [[1160 * S, 1190 * S]]);
        ZetAudio(new()
        {
            [a.ItemId] = Afdruk(rng, a, intro, 300), [mens.ItemId] = Afdruk(rng, mens, intro, 610), [staart.ItemId] = Afdruk(rng, staart, intro, 1148),
        });

        var antwoord = await Corrigeer(a, "adjust", start: 300, einde: 325, variant: true);

        Assert.Equal(1, antwoord.Json!["propagation"]!["applied"]!.GetValue<int>());
        Assert.Equal(voorMens, J(Module.Vind(mens.ItemId))); // nooit overschreven
        Assert.Contains(Module.Review(_bib, _serie, _h.Klok.Nu), p => p.ItemId == mens.ItemId && p.Reden == "conflict");
        var geknipt = Intro(Module.Vind(staart.ItemId)!);
        Assert.Equal("propagated", geknipt.Bron);
        Assert.InRange(geknipt.Start / (double)S, 1147, 1149);
        Assert.True(geknipt.Einde <= 1158 * S); // 1160 s min PostCreditGuardSeconds
    }

    [Fact]
    public async Task ZonderToestemmingVanDePlannerLeestDeDoorgifteGeenAudio()
    {
        var rng = new Random(5);
        var intro = Willekeurig(rng, Waarden(25));
        var (a, b) = (Aflevering(1), Aflevering(2));
        Variant((a, 10, 40), (b, 20, 50));
        var dienst = _h.Dienst<SegmentDienst>();
        var gelezen = 0;
        dienst.Audio = i => { gelezen++; return Afdruk(rng, i, intro, 300); };
        dienst.MagUitlijnen = () => false; // kijksessie of CPU-begrenzing

        await Corrigeer(a, "adjust", start: 12, einde: 38, variant: true);

        Assert.Equal(0, gelezen);
        Assert.Equal(22 * S, Assert.Single(Module.Voorstellen(b.ItemId)).Start); // familiepad
    }
}
