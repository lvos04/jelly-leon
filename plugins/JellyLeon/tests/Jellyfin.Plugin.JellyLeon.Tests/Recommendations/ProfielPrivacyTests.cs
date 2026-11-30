using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.TV;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

/// <summary>
/// B03-034 (JLT-13, JLT-11): profielen, kinderprofiel en huishoudprivacy. Negatieve tests: geen gegevens van het ene
/// profiel of kinderprofiel worden zichtbaar voor een ander profiel.
/// </summary>
public sealed class ProfielPrivacyTests : IDisposable
{
    private readonly ProefHuis _p = new();

    public void Dispose() => _p.Dispose();

    // k=3 telt alleen andere delers: vrager + 2 delers geeft niets, vrager + 3 delers wel, zonder profielnaam of -ID.
    [Fact]
    public async Task KAnonimiteit_TeltAlleenAndereDelers()
    {
        var x = _p.Film("x");
        _p.Film("y");
        _p.Film("z");
        var vrager = _p.Gebruiker("vrager");
        var b = _p.Deler("Bea Deler", x);
        var c = _p.Deler("Cas Deler", x);
        await _p.ZetEigen(vrager, ProfielKeuzes.Gebruiken, true);
        await _p.ZetEigen(vrager, ProfielKeuzes.Delen, true);
        _p.Nacht(12);

        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));

        var d = _p.Deler("Dirk Deler", x);
        _p.Nacht(13);
        var thuis = await _p.Thuis(vrager);

        Assert.Equal([x.Id], _p.Huishoudredenen(thuis));
        var tekst = thuis.Json!.ToJsonString();
        foreach (var ander in new[] { b, c, d })
        {
            Assert.DoesNotContain(ander.Id.ToString("N"), tekst, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ander.Id.ToString("D"), tekst, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ander.Username, tekst, StringComparison.Ordinal);
        }

        Assert.Null(thuis.Json!["rows"]![0]!["items"]!.AsArray().First(i => (string)i!["item_id"]! == x.Id.ToString("D"))!["reasons"]![0]!["ref_item_id"]);
    }

    [Fact]
    public async Task Kinderen_InBeideRichtingenUitgesloten()
    {
        var x = _p.Film("x");
        _p.Film("y");
        var vrager = _p.Gebruiker("vrager");
        _p.Deler("b", x);
        _p.Deler("c", x);
        var kind = _p.Deler("kind", x, kind: true);
        await _p.ZetEigen(vrager, ProfielKeuzes.Gebruiken, true);
        _p.Nacht(12);

        // Een kind met een oude opt-in telt niet mee als deler.
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));
        Assert.DoesNotContain(kind.Id.ToString("N"), _p.Module.LeesHuishouden().Keys);

        // Een kind ontvangt nooit huishoudsignalen, ook niet met drie volwassen delers en een oude opt-in.
        _p.Deler("d", x);
        _p.Nacht(13);
        Assert.Equal([x.Id], _p.Huishoudredenen(await _p.Thuis(vrager)));
        _p.Module.WijzigKeuzes(kind.Id, _p.Module.LeesKeuzes(kind.Id).Etag, k => k with { GebruiktAnderen = true }, _p.H.Klok.Nu);
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(kind)));

        var mijn = await _p.Roep(kind, "recommendations.settings.me.get");
        Assert.False((bool)mijn.Json![ProfielKeuzes.Gebruiken]!);
        Assert.False((bool)mijn.Json![ProfielKeuzes.Delen]!);
        Assert.True((bool)mijn.Json![ProfielKeuzes.Evaluatie]!);
        var weiger = await _p.ZetEigen(kind, ProfielKeuzes.Delen, true);
        Assert.Equal((403, "kid_profile"), (weiger.Status, weiger.Reden));
    }

    [Fact]
    public async Task ServerUit_GeenSignalenEnDeMomentopnameVerdwijnt()
    {
        var x = _p.Film("x");
        _p.Film("y");
        var vrager = _p.Gebruiker("vrager");
        _p.Deler("b", x);
        _p.Deler("c", x);
        _p.Deler("d", x);
        await _p.ZetEigen(vrager, ProfielKeuzes.Gebruiken, true);
        _p.Nacht(12);
        Assert.Equal([x.Id], _p.Huishoudredenen(await _p.Thuis(vrager)));

        _p.Huis.Enabled = false;
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));
        _p.H.Klok.Nu = ProefHuis.Lokaal(12, 14);
        _p.H.Dienst<AanbevelingsOnderhoud>().Ronde();
        Assert.Empty(_p.Module.LeesHuishouden());
        Assert.Null(_p.Module.HuishoudenBerekend());
    }

    [Fact]
    public async Task AlleenNachtelijk_NieuweOptInTeltPasNaDeVolgendeNacht_IntrekkenMeteen()
    {
        var x = _p.Film("x");
        _p.Film("y");
        var vrager = _p.Gebruiker("vrager");
        _p.Deler("b", x);
        _p.Deler("c", x);
        await _p.ZetEigen(vrager, ProfielKeuzes.Gebruiken, true);
        _p.Nacht(12);
        var d = _p.Deler("d", x);

        // Overdag geen herberekening.
        _p.H.Klok.Nu = ProefHuis.Lokaal(12, 14);
        _p.H.Dienst<AanbevelingsOnderhoud>().Ronde();
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));
        Assert.Equal(2, _p.Module.LeesHuishouden().Count);

        _p.Nacht(13);
        Assert.Equal([x.Id], _p.Huishoudredenen(await _p.Thuis(vrager)));

        // Intrekken werkt direct, zonder op de nacht te wachten.
        await _p.ZetEigen(d, ProfielKeuzes.Delen, false);
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));
    }

    [Fact]
    public async Task Beheerder_KanAlleenVergrendelenOpUit_NooitAanzetten()
    {
        var x = _p.Film("x");
        _p.Film("y");
        var vrager = _p.Gebruiker("vrager");
        var b = _p.Deler("b", x);
        _p.Deler("c", x);
        _p.Deler("d", x);
        var beheerder = _p.Gebruiker("beheer");
        await _p.ZetEigen(vrager, ProfielKeuzes.Gebruiken, true);
        _p.Nacht(12);
        Assert.Equal([x.Id], _p.Huishoudredenen(await _p.Thuis(vrager)));

        foreach (var veld in ProfielKeuzes.Huishoudvelden)
        {
            var aan = await _p.Beheer(beheerder, vrager.Id, new JsonObject { [veld] = true });
            Assert.Equal((403, "forbidden", "consent_required_from_user"), (aan.Status, aan.Code, aan.Reden));
        }

        Assert.Equal(403, (await _p.Beheer(vrager, b.Id, new JsonObject { ["locked_fields"] = new JsonArray("household_share_mine") }, beheerder: false)).Status);
        Assert.Equal(404, (await _p.Beheer(beheerder, Guid.NewGuid(), new JsonObject { ["locked_fields"] = new JsonArray() })).Status);
        Assert.Equal(422, (await _p.Beheer(beheerder, b.Id, new JsonObject { ["locked_fields"] = new JsonArray("exploration_level") })).Status);

        var slot = await _p.Beheer(beheerder, b.Id, new JsonObject { ["locked_fields"] = new JsonArray("household_share_mine") });
        Assert.Equal(200, slot.Status);
        Assert.False((bool)slot.Json![ProfielKeuzes.Delen]!);
        Assert.Empty(_p.Huishoudredenen(await _p.Thuis(vrager)));
        var zelf = await _p.ZetEigen(b, ProfielKeuzes.Delen, true);
        Assert.Equal((403, "field_locked"), (zelf.Status, zelf.Reden));
    }

    // IDOR: een userId in query of body wordt genegeerd; elke route werkt alleen op het eigen profiel.
    [Fact]
    public async Task Idor_AlleenEigenProfiel()
    {
        var x = _p.Film("x");
        _p.Film("y");
        var ik = _p.Gebruiker("ik");
        var ander = _p.Gebruiker("ander");
        _p.Kijk(ander, x);
        await _p.ZetEigen(ander, ProfielKeuzes.Gebruiken, true);
        var anderVoor = _p.Module.LeesKeuzes(ander.Id);

        var mijn = await _p.Roep(ik, "recommendations.settings.me.get", query: "userId=" + ander.Id);
        Assert.False((bool)mijn.Json![ProfielKeuzes.Gebruiken]!);
        var body = new JsonObject { ["userId"] = ander.Id.ToString(), ["user_id"] = ander.Id.ToString(), [ProfielKeuzes.Delen] = true };
        var zet = await _p.Roep(ik, "recommendations.settings.me.put", body.ToJsonString(),
            ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + mijn.Kop["ETag"]]);
        Assert.Equal(200, zet.Status);
        Assert.True(_p.Module.LeesKeuzes(ik.Id).DeeltMijn);
        Assert.Equal(anderVoor, _p.Module.LeesKeuzes(ander.Id) with { Vergrendeld = anderVoor.Vergrendeld });

        // De thuisrij volgt de sessie, niet de query: de kijkgeschiedenis van de ander verschijnt niet als eigen reden.
        var thuis = await _p.Roep(ik, "recommendations.home", query: "userId=" + ander.Id);
        Assert.Equal(200, thuis.Status);
        Assert.Equal("cold", (string)thuis.Json!["user_state"]!);
        Assert.DoesNotContain(x.Id.ToString("D"), Refs(thuis));
        Assert.Equal("warm", (string)(await _p.Thuis(ander)).Json!["user_state"]!);
    }

    // Verborgen = onbestaand: zelfde status, code, melding en details; ook bij een gat in de query (tweede slot).
    [Fact]
    public async Task VerborgenItem_GeeftDezelfde404AlsOnbestaand()
    {
        _p.Film("vrij");
        var sintel = _p.Film("sintel", "NL-12", kindMag: false);
        var kind = _p.Gebruiker("kind", kind: true);
        var volwassene = _p.Gebruiker("volwassene");

        foreach (var route in new[] { "recommendations.why", "recommendations.similar" })
        {
            var verborgen = await _p.Roep(kind, route, pad: new() { ["id"] = sintel.Id.ToString() });
            var onbestaand = await _p.Roep(kind, route, pad: new() { ["id"] = Guid.NewGuid().ToString() });
            var ongeldig = await _p.Roep(kind, route, pad: new() { ["id"] = "geen-id" });
            Assert.Equal(404, verborgen.Status);
            Assert.Equal(ZonderTrace(onbestaand), ZonderTrace(verborgen));
            Assert.Equal(ZonderTrace(onbestaand), ZonderTrace(ongeldig));
            Assert.Equal(200, (await _p.Roep(volwassene, route, pad: new() { ["id"] = sintel.Id.ToString() })).Status);
        }

        foreach (var antwoord in new[] { await _p.Thuis(kind), await _p.Roep(kind, "recommendations.onboarding.candidates") })
        {
            Assert.Equal(200, antwoord.Status);
            Assert.DoesNotContain(sintel.Id.ToString("D"), antwoord.Json!.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(sintel.Id.ToString("D"), (await _p.Thuis(volwassene)).Json!.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ModuleUit_ElkeRouteGeeft404()
    {
        var ik = _p.Gebruiker("ik");
        _p.H.Schakelaars.Zet(RecommendationsModule.ModuleSlug, false);
        foreach (var route in new[] { "recommendations.home", "recommendations.onboarding.candidates", "recommendations.settings.me.get" })
        {
            var uit = await _p.Roep(ik, route);
            Assert.Equal((404, "not_found"), (uit.Status, uit.Code));
        }
    }

    [Fact]
    public async Task TweeGebruikers_KrijgenElkHunEigenUitkomst()
    {
        var a = _p.Film("a", genres: ["Drama"]);
        var b = _p.Film("b", genres: ["Komedie"]);
        foreach (var n in Enumerable.Range(0, 6))
        {
            _p.Film("d" + n, genres: ["Drama"]);
            _p.Film("k" + n, genres: ["Komedie"]);
        }

        var drama = _p.Gebruiker("drama");
        var komedie = _p.Gebruiker("komedie");
        _p.Kijk(drama, a);
        _p.Kijk(komedie, b);

        var eerste = await _p.Thuis(drama);
        var tweede = await _p.Thuis(komedie);
        Assert.Equal([a.Id.ToString("D")], Refs(eerste).Distinct());
        Assert.Equal([b.Id.ToString("D")], Refs(tweede).Distinct());
    }

    // Eigenschapstest over willekeurige huishoudens: elke uitkomst blijft binnen de eigen toegang, verwijzingen komen
    // alleen uit de eigen geschiedenis en household_popular vereist minstens k andere volwassen delers.
    [Fact]
    public async Task Eigenschap_WillekeurigeHuishoudensLekkenNiets()
    {
        var kans = new Random(20261129);
        for (var ronde = 0; ronde < 20; ronde++)
        {
            using var p = new ProefHuis();
            p.Huis.MinimumSharers = kans.Next(1, 6);
            var films = Enumerable.Range(0, kans.Next(3, 10))
                .Select(n => p.Film("f" + n, kans.Next(3) == 0 ? "NL-12" : "AL", kindMag: kans.Next(3) != 0, zichtbaar: kans.Next(6) != 0)).ToArray();
            var mensen = Enumerable.Range(0, kans.Next(1, 8)).Select(n => p.Gebruiker("g" + n, kind: kans.Next(3) == 0)).ToArray();
            foreach (var mens in mensen)
            {
                p.Kijk(mens, films.Where(_ => kans.Next(2) == 0).ToArray());
                p.Module.WijzigKeuzes(mens.Id, p.Module.LeesKeuzes(mens.Id).Etag,
                    k => k with { DeeltMijn = kans.Next(4) != 0, GebruiktAnderen = kans.Next(4) != 0, Vergrendeld = kans.Next(5) == 0 ? ["household_share_mine"] : [] },
                    p.H.Klok.Nu);
            }

            p.Huis.Enabled = kans.Next(4) != 0;
            p.Nacht(12);
            var minimum = Math.Clamp(p.Huis.MinimumSharers, 3, 10);
            foreach (var mens in mensen)
            {
                var zichtbaar = films.Where(f => f.IsVisibleStandalone(mens)).Select(f => f.Id.ToString("D")).ToHashSet();
                var eigen = p.Bekeken.GetValueOrDefault(mens.Id, []).Select(i => i.ToString("D")).ToHashSet();
                var thuis = await p.Thuis(mens);
                var kandidaten = await p.Roep(mens, "recommendations.onboarding.candidates");
                var antwoorden = new List<Antwoord> { thuis, kandidaten };
                foreach (var film in films)
                {
                    var why = await p.Roep(mens, "recommendations.why", pad: new() { ["id"] = film.Id.ToString() });
                    var similar = await p.Roep(mens, "recommendations.similar", pad: new() { ["id"] = film.Id.ToString() });
                    Assert.Equal(zichtbaar.Contains(film.Id.ToString("D")) ? 200 : 404, why.Status);
                    Assert.Equal(why.Status, similar.Status);
                    antwoorden.Add(why);
                    antwoorden.Add(similar);
                }

                foreach (var antwoord in antwoorden.Where(a => a.Status == 200))
                {
                    Assert.Subset(zichtbaar, ItemIds(antwoord.Json!).ToHashSet());
                    Assert.Subset(eigen, Refs(antwoord).ToHashSet());
                    var tekst = antwoord.Json!.ToJsonString();
                    Assert.All(mensen.Where(m => m != mens), m => Assert.DoesNotContain(m.Id.ToString("N"), tekst.Replace("-", string.Empty), StringComparison.OrdinalIgnoreCase));
                }

                foreach (var item in p.Huishoudredenen(thuis))
                {
                    Assert.True(p.Huis.Enabled && !p.IsKind(mens) && p.Module.LeesKeuzes(mens.Id).GebruiktAnderen);
                    var delers = mensen.Count(m => m != mens && !p.IsKind(m) && AanbevelingsProfielen.Effectief(p.Module.LeesKeuzes(m.Id), false).DeeltMijn
                        && films.First(f => f.Id == item).IsVisibleStandalone(m) && p.Bekeken.GetValueOrDefault(m.Id, []).Contains(item));
                    Assert.True(delers >= minimum, $"ronde {ronde}: {delers} delers < {minimum}");
                }
            }
        }
    }

    private static IEnumerable<string> ItemIds(JsonNode json) => json switch
    {
        JsonObject o => o.SelectMany(p => p.Key == "item_id" && p.Value is JsonValue v ? [v.GetValue<string>()] : p.Value is null ? [] : ItemIds(p.Value)),
        JsonArray a => a.Where(n => n is not null).SelectMany(n => ItemIds(n!)),
        _ => [],
    };

    // Alleen de trace_id verschilt per verzoek.
    private static string ZonderTrace(Antwoord antwoord)
    {
        var json = antwoord.Json!.DeepClone().AsObject();
        Assert.True(json.Remove("trace_id"));
        return json.ToJsonString();
    }

    private static IEnumerable<string> Refs(Antwoord antwoord) => Alle(antwoord.Json!, "ref_item_id");

    private static IEnumerable<string> Alle(JsonNode json, string sleutel) => json switch
    {
        JsonObject o => o.SelectMany(p => p.Key == sleutel && p.Value is JsonValue v ? [v.GetValue<string>()] : p.Value is null ? [] : Alle(p.Value, sleutel)),
        JsonArray a => a.Where(n => n is not null).SelectMany(n => Alle(n!, sleutel)),
        _ => [],
    };
}

/// <summary>Een huishouden in het harnas: een filmmap, gebruikers, hun kijkgegevens en de nachtelijke ronde.</summary>
internal sealed class ProefHuis : IDisposable
{
    private readonly Mock<IUserDataManager> _kijkdata = new(MockBehavior.Strict);
    private readonly Dictionary<Guid, User> _gebruikers = [];
    private readonly List<ProefFilm> _films = [];

    public ProefHuis()
    {
        H = new Harnas(extraDiensten: d => d.AddSingleton(_kijkdata.Object)
            .AddSingleton(Mock.Of<ITVSeriesManager>(MockBehavior.Strict))
            .AddSingleton<Func<HouseholdOptions>>(() => Huis)
            .AddSingleton<Func<EvaluationOptions>>(() => Evaluatie));
        H.Schakelaars.Zet(RecommendationsModule.ModuleSlug, true);
        H.Bibliotheek.Setup(b => b.GetVirtualFolders(false))
            .Returns(() => [new() { ItemId = Map.Id.ToString(), CollectionType = CollectionTypeOptions.movies }]);
        H.Bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(Map.Id, It.IsAny<User>())).Returns(Map);
        // Opzettelijk een gat in de query: alleen het tweede slot (IsVisibleStandalone) houdt verborgen items tegen.
        H.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>(), false)).Returns(() => _films.ToArray<BaseItem>());
        H.Bibliotheek.Setup(b => b.GetItemList(It.IsAny<InternalItemsQuery>())).Returns(() => _films.ToArray<BaseItem>());
        H.Bibliotheek.Setup(b => b.GetPeopleByItems(It.IsAny<IReadOnlyList<Guid>>())).Returns(new Dictionary<Guid, IReadOnlyList<PersonInfo>>());
        H.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _gebruikers.GetValueOrDefault(id));
        H.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _gebruikers.Values.ToArray());
        _kijkdata.Setup(g => g.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<User>()))
            .Returns((IReadOnlyList<BaseItem> rij, User u) => rij.Where(i => Bekeken.GetValueOrDefault(u.Id)?.Contains(i.Id) == true)
                .ToDictionary(i => i.Id, i => new UserItemData
                {
                    Key = "k", Played = true, LastPlayedDate = Tijden.GetValueOrDefault((u.Id, i.Id), new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
                }));
    }

    public Harnas H { get; }

    public HouseholdOptions Huis { get; } = new() { Enabled = true };

    public EvaluationOptions Evaluatie { get; } = new();

    /// <summary>Kijkmoment per (gebruiker, item); zonder regel 1 november 2026.</summary>
    public Dictionary<(Guid, Guid), DateTime> Tijden { get; } = [];

    /// <summary>Haalt een film uit de bibliotheek (ItemRemoved).</summary>
    public void Verwijder(ProefFilm film)
    {
        _films.Remove(film);
        H.Dienst<AanbevelingsBibliotheek>().Vergeet();
    }

    public CollectionFolder Map { get; } = new() { Id = Guid.NewGuid() };

    public Dictionary<Guid, HashSet<Guid>> Bekeken { get; } = [];

    public RecommendationsModule Module => H.Dienst<RecommendationsModule>();

    public static DateTimeOffset Lokaal(int dag, int uur)
    {
        var tijd = new DateTime(2026, 11, dag, uur, 30, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(tijd, TimeZoneInfo.Local.GetUtcOffset(tijd));
    }

    public ProefFilm Film(string naam, string keur = "AL", bool kindMag = true, bool zichtbaar = true, string[]? genres = null)
    {
        var film = new ProefFilm
        {
            Id = Guid.NewGuid(), Name = naam, OfficialRating = keur, Genres = genres ?? ["Drama"], RunTimeTicks = 1000,
            Zichtbaar = zichtbaar, Voor = u => kindMag || u.MaxParentalRatingScore is null,
        };
        _films.Add(film);
        // Zoals ItemAdded de bewaarde opnamen ongeldig maakt, zonder de nachtelijke ronde in de achtergrond te wekken.
        H.Dienst<AanbevelingsBibliotheek>().Vergeet();
        return film;
    }

    public User Gebruiker(string naam, bool kind = false)
    {
        var gebruiker = new User(naam, "proef", "proef") { Id = Guid.NewGuid(), MaxParentalRatingScore = kind ? 6 : null };
        _gebruikers[gebruiker.Id] = gebruiker;
        return gebruiker;
    }

    /// <summary>Een gebruiker met een eigen opt-in die de gegeven items heeft bekeken.</summary>
    public User Deler(string naam, BaseItem bekeken, bool kind = false)
    {
        var gebruiker = Gebruiker(naam, kind);
        Kijk(gebruiker, bekeken);
        Module.WijzigKeuzes(gebruiker.Id, Module.LeesKeuzes(gebruiker.Id).Etag, k => k with { DeeltMijn = true }, H.Klok.Nu);
        return gebruiker;
    }

    public void Kijk(User gebruiker, params BaseItem[] items)
    {
        Bekeken[gebruiker.Id] = items.Select(i => i.Id).ToHashSet();
        _kijkdata.Raise(g => g.UserDataSaved += null, new UserDataSaveEventArgs { UserId = gebruiker.Id });
    }

    public bool IsKind(User gebruiker) => H.Dienst<AanbevelingsProfielen>().IsKind(gebruiker);

    /// <summary>De onderhoudsronde in het nachtvenster van de gegeven dag.</summary>
    public void Nacht(int dag)
    {
        H.Klok.Nu = Lokaal(dag, 3);
        H.Dienst<AanbevelingsOnderhoud>().Ronde();
    }

    public Task<Antwoord> Roep(User wie, string route, string? body = null, string[]? kop = null, Dictionary<string, string>? pad = null, string? query = null, bool beheerder = false)
    {
        H.Sessies.Wie = new SessieIdentiteit(wie.Id, beheerder, wie.MaxParentalRatingScore is not null);
        return H.Roep(route, body, kop, pad, query);
    }

    public Task<Antwoord> Thuis(User wie) => Roep(wie, "recommendations.home", query: "limit=50");

    public async Task<Antwoord> ZetEigen(User wie, string veld, bool waarde)
    {
        var mijn = await Roep(wie, "recommendations.settings.me.get");
        return await Roep(wie, "recommendations.settings.me.put", new JsonObject { [veld] = waarde }.ToJsonString(),
            ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + mijn.Kop["ETag"]]);
    }

    public Task<Antwoord> Beheer(User wie, Guid account, JsonObject body, bool beheerder = true) =>
        Roep(wie, "recommendations.admin.user_settings", body.ToJsonString(),
            ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: " + Module.LeesKeuzes(account).Etag], new() { ["id"] = account.ToString() }, beheerder: beheerder);

    /// <summary>De items met de reden household_popular in de thuisrij.</summary>
    public Guid[] Huishoudredenen(Antwoord thuis)
    {
        Assert.Equal(200, thuis.Status);
        return thuis.Json!["rows"]![0]!["items"]!.AsArray()
            .Where(i => i!["reasons"]!.AsArray().Any(r => (string)r!["code"]! == "household_popular"))
            .Select(i => Guid.Parse((string)i!["item_id"]!)).ToArray();
    }

    public void Dispose() => H.Dispose();
}
