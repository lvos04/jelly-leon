using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

/// <summary>
/// B03-035 (F2.5.3): feedback, onboarding en de privacyregels van de gebruikersroutes. De gebruiker komt altijd uit de
/// sessie; feedback van een ander bestaat niet (404) en Jellyfin-kijkgegevens worden nooit geschreven (strikte mock).
/// </summary>
public sealed class FeedbackApiTests : IDisposable
{
    private readonly ProefHuis _huis = new();

    public void Dispose() => _huis.Dispose();

    private static string[] Sleutel(Guid? sleutel = null) => ["Idempotency-Key: " + (sleutel ?? Guid.NewGuid())];

    private static string Verzoek(BaseItem item, string kind, string? scope = null, string? genre = null)
    {
        var body = new JsonObject { ["item_id"] = item.Id.ToString(), ["kind"] = kind };
        if (scope is not null) { body["scope"] = scope; }
        if (genre is not null) { body["genre"] = genre; }
        return body.ToJsonString();
    }

    private Task<Antwoord> Geef(User wie, string body, Guid? sleutel = null) => _huis.Roep(wie, "recommendations.feedback.post", body, Sleutel(sleutel));

    private async Task<Guid[]> Rij(User wie)
    {
        var thuis = await _huis.Thuis(wie);
        Assert.Equal(200, thuis.Status);
        return thuis.Json!["rows"]![0]!["items"]!.AsArray().Select(i => Guid.Parse((string)i!["item_id"]!)).ToArray();
    }

    private async Task<Guid[]> Vergelijkbaar(User wie, BaseItem bron)
    {
        var antwoord = await _huis.Roep(wie, "recommendations.similar", pad: new() { ["id"] = bron.Id.ToString() });
        Assert.Equal(200, antwoord.Status);
        return antwoord.Json!["items"]!.AsArray().Select(i => Guid.Parse((string)i!["item_id"]!)).ToArray();
    }

    [Fact]
    public async Task NietInteressant_VerdwijntDirectUitThuisrijEnSimilar_OngedaanMakenZetHetTerug()
    {
        var a = _huis.Film("A");
        var b = _huis.Film("B");
        _huis.Film("C");
        var ik = _huis.Gebruiker("ik");
        Assert.Contains(b.Id, await Rij(ik));
        Assert.Contains(b.Id, await Vergelijkbaar(ik, a));

        var sleutel = Guid.NewGuid();
        var gegeven = await Geef(ik, Verzoek(b, "not_interested"), sleutel);

        Assert.Equal(201, gegeven.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecFeedback", gegeven.Json!));
        Assert.Equal(("item", (string?)null), ((string)gegeven.Json!["scope"]!, (string?)gegeven.Json["undo_until"]));
        Assert.DoesNotContain(b.Id, await Rij(ik));
        Assert.DoesNotContain(b.Id, await Vergelijkbaar(ik, a));
        var waarom = await _huis.Roep(ik, "recommendations.why", pad: new() { ["id"] = b.Id.ToString() });
        Assert.Equal((true, "not_interested"), ((bool)waarom.Json!["excluded"]!, (string?)waarom.Json["excluded_reason"]));

        // Exacte herhaling: hetzelfde antwoord, geen tweede regel. Zelfde sleutel met een ander verzoek: 422. Geen sleutel: 400.
        var herhaling = await Geef(ik, Verzoek(b, "not_interested"), sleutel);
        Assert.Equal((201, "true"), (herhaling.Status, herhaling.Kop.GetValueOrDefault("Idempotent-Replay")));
        Assert.Equal(gegeven.Json.ToJsonString(), herhaling.Json!.ToJsonString());
        Assert.Equal((422, "idempotency_key_reused"), Code(await Geef(ik, Verzoek(a, "not_interested"), sleutel)));
        Assert.Equal((400, "idempotency_key_required"), Code(await _huis.Roep(ik, "recommendations.feedback.post", Verzoek(a, "not_interested"))));
        var lijst = await _huis.Roep(ik, "recommendations.feedback.list");
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecFeedbackLijst", lijst.Json!));
        Assert.Equal((string)gegeven.Json["feedback_id"]!, (string)Assert.Single(lijst.Json!["items"]!.AsArray())!["feedback_id"]!);

        var pad = new Dictionary<string, string> { ["id"] = (string)gegeven.Json["feedback_id"]! };
        var wis = Guid.NewGuid();
        Assert.Equal(204, (await _huis.Roep(ik, "recommendations.feedback.delete", kop: Sleutel(wis), pad: pad)).Status);
        Assert.Equal(204, (await _huis.Roep(ik, "recommendations.feedback.delete", kop: Sleutel(wis), pad: pad)).Status);
        Assert.Equal((404, "not_found"), Code(await _huis.Roep(ik, "recommendations.feedback.delete", kop: Sleutel(), pad: pad)));
        Assert.Contains(b.Id, await Rij(ik));
        Assert.Contains(b.Id, await Vergelijkbaar(ik, a));
    }

    [Fact]
    public async Task NietInteressant_OpCollectieEnGenre_SluitAlleTitelsDaarvanUit()
    {
        var deel1 = _huis.Film("Deel 1");
        var deel2 = _huis.Film("Deel 2");
        deel1.CollectionName = "Saga";
        deel2.CollectionName = "Saga";
        var los = _huis.Film("Los", genres: ["Comedy"]);
        var ook = _huis.Film("Ook", genres: ["Comedy", "Drama"]);
        var ik = _huis.Gebruiker("ik");

        Assert.Equal(201, (await Geef(ik, Verzoek(deel1, "not_interested", "collection"))).Status);
        var rij = await Rij(ik);
        Assert.DoesNotContain(deel1.Id, rij);
        Assert.DoesNotContain(deel2.Id, rij);
        Assert.Contains(los.Id, rij);

        Assert.Equal(201, (await Geef(ik, Verzoek(los, "not_interested", "genre", "comedy"))).Status);
        rij = await Rij(ik);
        Assert.DoesNotContain(los.Id, rij);
        Assert.DoesNotContain(ook.Id, rij);
    }

    [Fact]
    public async Task MinderZoalsDit_OpGenre_VerlaagtHetAandeelInDeTop10()
    {
        var dramas = new HashSet<Guid>();
        for (var i = 0; i < 8; i++)
        {
            var d = _huis.Film("D" + i);
            d.CommunityRating = 8;
            dramas.Add(d.Id);
            _huis.Film("K" + i, genres: ["Comedy"]).CommunityRating = 6;
        }

        var ik = _huis.Gebruiker("ik");
        var drama = _huis.Roep(ik, "recommendations.home", query: "limit=10");
        int Aandeel(Antwoord thuis) => thuis.Json!["rows"]![0]!["items"]!.AsArray().Take(10)
            .Count(i => dramas.Contains(Guid.Parse((string)i!["item_id"]!)));
        var voor = Aandeel(await drama);

        Assert.Equal(201, (await Geef(ik, Verzoek(_huis.Film("Bron"), "less_like_this", "genre", "Drama"))).Status);

        var na = Aandeel(await _huis.Roep(ik, "recommendations.home", query: "limit=10"));
        Assert.True(na < voor, $"aandeel Drama voor {voor}, na {na}");
    }

    [Fact]
    public async Task Validatie_ScopeGenreEnVerborgenItem()
    {
        var film = _huis.Film("A");
        var verborgen = _huis.Film("Verborgen", zichtbaar: false);
        var ik = _huis.Gebruiker("ik");

        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "duim"))));
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "not_interested", "genre"))));
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "not_interested", "item", "Drama"))));
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "not_interested", "genre", "Western"))));
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "not_interested", "series"))));
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, Verzoek(film, "not_interested", "collection"))));
        // Een meegestuurde gebruikers-ID is een onbekend veld: nooit feedback namens een ander.
        Assert.Equal((422, "validation_error"), Code(await Geef(ik, "{\"item_id\":\"" + film.Id + "\",\"kind\":\"not_interested\",\"userId\":\"" + Guid.NewGuid() + "\"}")));
        // Verborgen en onbestaand: hetzelfde antwoord.
        var onzichtbaar = await Geef(ik, Verzoek(verborgen, "not_interested"));
        var onbestaand = await Geef(ik, "{\"item_id\":\"" + Guid.NewGuid() + "\",\"kind\":\"not_interested\"}");
        Assert.Equal((404, "not_found"), Code(onzichtbaar));
        Assert.Equal(onbestaand.Json!["message"]!.ToJsonString(), onzichtbaar.Json!["message"]!.ToJsonString());
        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(ik, "recommendations.feedback.list", query: "cursor=x")));
        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(ik, "recommendations.feedback.list", query: "limit=201")));
        Assert.Empty(_huis.Module.EigenFeedback(ik.Id));
    }

    [Fact]
    public async Task Idor_FeedbackVanEenAnderBestaatNiet_OokNietVoorEenKindOfBeheerder()
    {
        var film = _huis.Film("A");
        var ik = _huis.Gebruiker("ik");
        var ander = _huis.Gebruiker("ander");
        var kind = _huis.Gebruiker("kind", kind: true);
        var mijn = (string)(await Geef(ik, Verzoek(film, "not_interested")))!.Json!["feedback_id"]!;

        foreach (var (wie, beheerder) in new[] { (ander, false), (kind, false), (ander, true) })
        {
            var wis = await _huis.Roep(wie, "recommendations.feedback.delete", kop: Sleutel(), pad: new() { ["id"] = mijn }, beheerder: beheerder);
            Assert.Equal((404, "not_found"), Code(wis));
            var lijst = await _huis.Roep(wie, "recommendations.feedback.list", query: "userId=" + ik.Id, beheerder: beheerder);
            Assert.Empty(lijst.Json!["items"]!.AsArray());
            Assert.Contains(film.Id, await Rij(wie));
        }

        Assert.Single(_huis.Module.EigenFeedback(ik.Id));
        Assert.DoesNotContain(film.Id, await Rij(ik));
    }

    [Fact]
    public async Task Feedback_HooguitZestigPerMinuut()
    {
        var film = _huis.Film("A");
        var ik = _huis.Gebruiker("ik");
        for (var i = 0; i < 60; i++)
        {
            Assert.Equal(201, (await Geef(ik, Verzoek(film, i % 2 == 0 ? "more_like_this" : "less_like_this"))).Status);
        }

        var te = await Geef(ik, Verzoek(film, "not_interested"));
        Assert.Equal((429, "rate_limited"), Code(te));
        Assert.True(te.Kop.ContainsKey("Retry-After"));
        // Een ander profiel heeft een eigen teller.
        Assert.Equal(201, (await Geef(_huis.Gebruiker("ander"), Verzoek(film, "not_interested"))).Status);
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddMinutes(1);
        Assert.Equal(201, (await Geef(ik, Verzoek(film, "not_interested"))).Status);
    }

    [Fact]
    public async Task Onboarding_AlleenZichtbareKeuzes_EnTeltInDeKoudeStart()
    {
        var gekozen = _huis.Film("Gekozen", genres: ["Western"]);
        var verwant = _huis.Film("Verwant", genres: ["Western"]);
        var verborgen = _huis.Film("Verborgen", zichtbaar: false, genres: ["Horror"]);
        _huis.Film("Ander", genres: ["Comedy"]);
        var ik = _huis.Gebruiker("ik");

        var fout = await _huis.Roep(ik, "recommendations.onboarding.put", "{\"liked_item_ids\":[\"" + verborgen.Id + "\"]}", Sleutel());
        var onbestaand = await _huis.Roep(ik, "recommendations.onboarding.put", "{\"liked_item_ids\":[\"" + Guid.NewGuid() + "\"]}", Sleutel());
        Assert.Equal((422, "validation_error"), Code(fout));
        Assert.Equal(onbestaand.Json!["details"]!.ToJsonString(), fout.Json!["details"]!.ToJsonString());
        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(ik, "recommendations.onboarding.put", "{\"genres\":[\"Horror\"]}", Sleutel())));
        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(ik, "recommendations.onboarding.put",
            new JsonObject { ["genres"] = new JsonArray(Enumerable.Range(0, 11).Select(i => (JsonNode)"Western").ToArray()) }.ToJsonString(), Sleutel())));

        var goed = await _huis.Roep(ik, "recommendations.onboarding.put", "{\"genres\":[\"Western\"],\"liked_item_ids\":[\"" + gekozen.Id + "\"],\"skipped\":false}", Sleutel());
        Assert.Equal(200, goed.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecOnboarding", goed.Json!));
        var thuis = await _huis.Thuis(ik);
        var eerste = thuis.Json!["rows"]![0]!["items"]!.AsArray()[0]!;
        Assert.Contains(Guid.Parse((string)eerste["item_id"]!), new[] { gekozen.Id, verwant.Id });
        Assert.Equal("onboarding_choice", (string)eerste["reasons"]![0]!["code"]!);
    }

    [Fact]
    public async Task MeerZoalsDit_SchrijftNietInJellyfin()
    {
        var film = _huis.Film("A");
        var ik = _huis.Gebruiker("ik");
        Assert.Equal(201, (await Geef(ik, Verzoek(film, "more_like_this"))).Status);
        Assert.Equal(201, (await Geef(ik, Verzoek(film, "less_like_this"))).Status);
        // De strikte IUserDataManager-mock kent alleen lezen: een SaveUserData (Likes of favoriet) zou de test laten falen.
        Assert.Equal(200, (await _huis.Thuis(ik)).Status);
        Assert.Equal(2, _huis.Module.EigenFeedback(ik.Id).Count);
    }

    private static (int, string?) Code(Antwoord a) => (a.Status, a.Code);
}
