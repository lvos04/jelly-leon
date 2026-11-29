using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Leesroutes en profielkeuzes van F2 (B03-034). De gebruiker komt altijd uit de sessie; een <c>userId</c> in query of
/// body wordt genegeerd. Een verborgen item geeft dezelfde 404 als een onbestaand item.
/// </summary>
[Route("media/v1/recommendations")]
public sealed class AanbevelingsProfielController : ControllerBase
{
    private static readonly Dictionary<string, string> _redenteksten = new(StringComparer.Ordinal)
    {
        ["because_watched"] = "Omdat je iets vergelijkbaars keek",
        ["because_favorite"] = "Omdat iets vergelijkbaars bij je favorieten staat",
        ["genre_match"] = "Past bij genres die je kijkt",
        ["same_director"] = "Zelfde regisseur",
        ["same_actor"] = "Met acteurs uit wat je kijkt",
        ["same_collection"] = "Hoort bij dezelfde collectie",
        ["same_studio"] = "Zelfde studio",
        ["onboarding_choice"] = "Past bij je keuzes bij de start",
        ["household_popular"] = "Populair in dit huishouden",
        ["highly_rated"] = "Hoog gewaardeerd",
        ["recently_added"] = "Nieuw in de bibliotheek",
        ["exploration"] = "Iets nieuws om te ontdekken",
        ["semantic_match"] = "Lijkt inhoudelijk op wat je kijkt",
    };

    private readonly IServiceProvider _diensten;

    /// <summary>Initializes a new instance of the <see cref="AanbevelingsProfielController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public AanbevelingsProfielController(IServiceProvider services)
    {
        _diensten = services;
    }

    private JlContext Context => JlContext.Van(HttpContext);

    private TimeProvider Klok => Dienst<TimeProvider>();

    /// <summary>Thuisrij "Voor jou" van de aanvrager.</summary>
    /// <returns>De rij met item-ID's en redenen.</returns>
    [HttpGet("home")]
    [JlRoute("recommendations.home")]
    public IActionResult Home()
    {
        var opname = Opname();
        var rij = opname.Rangschik(Limiet(10, 50));
        return JlResult.Ok(new JsonObject
        {
            ["generated_at"] = Core.Outbox.Outbox.Iso(Klok.GetUtcNow()),
            ["user_state"] = opname.Warm ? "warm" : "cold",
            ["rows"] = new JsonArray(new JsonObject
            {
                ["row_id"] = "for_you",
                ["kind"] = "for_you",
                ["title_nl"] = "Voor jou",
                ["seed_item_id"] = null,
                ["items"] = Lijst(opname, rij),
            }),
        });
    }

    /// <summary>Waarom dit item (alleen redenen uit het eigen profiel).</summary>
    /// <param name="id">Het item.</param>
    /// <returns>De redenen, of dat het item nu niet in aanmerking komt.</returns>
    [HttpGet("items/{id}/why")]
    [JlRoute("recommendations.why")]
    public IActionResult Waarom(string id)
    {
        var opname = Opname();
        var item = ZichtbaarItem(opname, id);
        var uitkomst = opname.Waarom(item);
        return JlResult.Ok(new JsonObject
        {
            ["item_id"] = item.ToString("D"),
            ["reasons"] = uitkomst is null ? new JsonArray() : Redenen(uitkomst),
            ["excluded"] = uitkomst is null,
            ["excluded_reason"] = uitkomst is not null ? null : opname.DoorFeedbackUitgesloten(item) ? "not_interested" : "not_eligible",
        });
    }

    /// <summary>Vergelijkbare items binnen de eigen toegang, met redenen.</summary>
    /// <param name="id">Het bronitem.</param>
    /// <returns>De ranglijst.</returns>
    [HttpGet("items/{id}/similar")]
    [JlRoute("recommendations.similar")]
    public IActionResult Vergelijkbaar(string id)
    {
        var opname = Opname();
        var item = ZichtbaarItem(opname, id);
        var rij = opname.Similar(item.ToString("N"), Limiet(12, 50), []);
        return JlResult.Ok(new JsonObject { ["items"] = Lijst(opname, rij) });
    }

    /// <summary>Keuzes voor de koude start: alleen zichtbare genres en items.</summary>
    /// <returns>Genres met aantallen en items.</returns>
    [HttpGet("onboarding/candidates")]
    [JlRoute("recommendations.onboarding.candidates")]
    public IActionResult Kandidaten()
    {
        var (genres, titels) = Opname().Onboarding(Limiet(24, 50));
        return JlResult.Ok(new JsonObject
        {
            ["genres"] = new JsonArray(genres.Select(g => (JsonNode)new JsonObject { ["name_nl"] = g.Genre, ["count"] = g.Aantal }).ToArray()),
            ["items"] = new JsonArray(titels.Select(t => (JsonNode)new JsonObject
            {
                ["item_id"] = Guid.ParseExact(t.Id, "N").ToString("D"),
                ["item_type"] = t.Soort,
            }).ToArray()),
        });
    }

    /// <summary>Eigen feedback geven (Idempotency-Key verplicht). Raakt Jellyfin niet (geen Likes of favorieten) en geeft geen event.</summary>
    /// <returns>201 met de vastgelegde feedback.</returns>
    [HttpPost("feedback")]
    [JlRoute("recommendations.feedback.post")]
    public IActionResult FeedbackGeven()
    {
        var lezer = new BodyLezer(Context.Body);
        var itemId = lezer.Tekst("item_id", true, 64);
        var soort = lezer.Tekst("kind", true, 32);
        var bereik = lezer.Tekst("scope", false, 16) ?? "item";
        var genre = lezer.Tekst("genre", false, 80);
        if (soort is not null && soort is not ("not_interested" or "more_like_this" or "less_like_this"))
        {
            lezer.Fout("kind", "enum", "Kies not_interested, more_like_this of less_like_this.");
        }

        if (bereik is not ("item" or "series" or "collection" or "genre"))
        {
            lezer.Fout("scope", "enum", "Kies item, series, collection of genre.");
        }
        else if ((bereik == "genre") != (genre is not null))
        {
            lezer.Fout("genre", bereik == "genre" ? "verplicht" : "niet_toegestaan", "Een genre hoort alleen bij scope genre.");
        }

        lezer.Klaar();
        var gebruiker = Gebruiker();
        var nu = Klok.GetUtcNow();
        if (!Module.FeedbackToegestaan(gebruiker.Id, nu))
        {
            throw Fouten.TeVeelVerzoeken(60);
        }

        var opname = Opname();
        var item = ZichtbaarItem(opname, itemId!);
        var titel = opname.Titels.First(t => t.Id == item.ToString("N"));
        var eigenGenre = genre is null ? null : titel.Genres.FirstOrDefault(g => Engine.Kenmerken.Genre(g) == Engine.Kenmerken.Genre(genre));
        if ((bereik == "series" && titel.Soort != "Series") || (bereik == "collection" && titel.Collecties.Length == 0) || (genre is not null && eigenGenre is null))
        {
            throw Fouten.Validatie(("scope", "past_niet", "Dit bereik of genre hoort niet bij dit item."));
        }

        var vastgelegd = Module.BewaarFeedback(gebruiker.Id, AanbevelingsBibliotheek.Herkenning(opname.Items[titel.Id]), soort!, nu, bereik, eigenGenre ?? string.Empty);
        Module.VergeetCache(gebruiker.Id);
        var antwoord = FeedbackJson(vastgelegd);
        antwoord.Remove("genre");
        antwoord["undo_until"] = null;
        return new JlResult(201, antwoord);
    }

    /// <summary>Alleen de eigen feedback, op ID gesorteerd.</summary>
    /// <returns>Een pagina met <c>next_cursor</c>.</returns>
    [HttpGet("feedback")]
    [JlRoute("recommendations.feedback.list")]
    public IActionResult FeedbackLijst()
    {
        var limiet = Limiet(50, 200);
        string? na = null;
        if (Request.Query.TryGetValue("cursor", out var cursor) && !string.IsNullOrEmpty(cursor))
        {
            na = Guid.TryParse(cursor, out var c) ? c.ToString("N") : throw Fouten.Validatie(("cursor", "ongeldig", "Onbekende cursor."));
        }

        var pagina = Module.EigenFeedback(Gebruiker().Id, na, limiet + 1);
        return JlResult.Ok(new JsonObject
        {
            ["items"] = new JsonArray(pagina.Take(limiet).Select(f => (JsonNode)FeedbackJson(f)).ToArray()),
            ["next_cursor"] = pagina.Count > limiet ? Guid.ParseExact(pagina[limiet - 1].Id, "N").ToString("D") : null,
        });
    }

    /// <summary>Eigen feedback ongedaan maken. Onbekend en van een ander geven dezelfde 404.</summary>
    /// <param name="id">De feedback-ID.</param>
    /// <returns>204.</returns>
    [HttpDelete("feedback/{id}")]
    [JlRoute("recommendations.feedback.delete")]
    public IActionResult FeedbackWissen(string id)
    {
        var gebruiker = Gebruiker();
        if (!Guid.TryParse(id, out var feedback) || Module.WisFeedback(gebruiker.Id, feedback.ToString("N")) == 0)
        {
            throw Fouten.NietGevonden();
        }

        Module.VergeetCache(gebruiker.Id);
        return new JlResult(204, (string?)null);
    }

    /// <summary>Eigen keuzes voor de koude start; vervangt de vorige keuzes. Een onzichtbaar item is een schemafout (geen bestaansorakel).</summary>
    /// <returns>De opgeslagen keuzes.</returns>
    [HttpPut("onboarding/me")]
    [JlRoute("recommendations.onboarding.put")]
    public IActionResult OnboardingZet()
    {
        var lezer = new BodyLezer(Context.Body);
        var genres = TekstLijst(lezer, "genres", 10, 80);
        var titels = TekstLijst(lezer, "liked_item_ids", 20, 64);
        var overgeslagen = lezer.Bool("skipped", false) ?? false;
        lezer.Klaar();
        var gebruiker = Gebruiker();
        var opname = Opname();
        var zichtbareGenres = opname.Titels.SelectMany(t => t.Genres).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gekozen = titels.Select(t => Guid.TryParse(t, out var g) && opname.IsZichtbaar(g) ? g : (Guid?)null).ToArray();
        if (gekozen.Any(g => g is null) || !genres.All(zichtbareGenres.Contains))
        {
            throw Fouten.Validatie((gekozen.Any(g => g is null) ? "liked_item_ids" : "genres", "onbekend", "Kies alleen uit de getoonde genres en items."));
        }

        var items = gekozen.Select(g => g!.Value).Distinct().ToArray();
        var genreLijst = genres.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Module.ZetOnboarding(gebruiker.Id, genreLijst, items.Select(g => AanbevelingsBibliotheek.Herkenning(opname.Items[g.ToString("N")])).ToArray(), overgeslagen, Klok.GetUtcNow());
        Module.VergeetCache(gebruiker.Id);
        return JlResult.Ok(new JsonObject
        {
            ["genres"] = new JsonArray(genreLijst.Select(g => (JsonNode)g).ToArray()),
            ["liked_item_ids"] = new JsonArray(items.Select(g => (JsonNode)g.ToString("D")).ToArray()),
            ["skipped"] = overgeslagen,
        });
    }

    /// <summary>De eigen privacykeuzes, met ETag.</summary>
    /// <returns>De keuzes zoals ze gelden.</returns>
    [HttpGet("settings/me")]
    [JlRoute("recommendations.settings.me.get")]
    public IActionResult MijnKeuzes()
    {
        var gebruiker = Gebruiker();
        var opgeslagen = Module.LeesKeuzes(gebruiker.Id);
        return JlResult.Ok(AanbevelingsProfielen.Effectief(opgeslagen, Profielen.IsKind(gebruiker)).Json(), opgeslagen.Etag);
    }

    /// <summary>Wijzigt de eigen privacykeuzes (Idempotency-Key en If-Match verplicht). Alleen de gebruiker zelf zet een opt-in aan.</summary>
    /// <returns>De nieuwe keuzes.</returns>
    [HttpPut("settings/me")]
    [JlRoute("recommendations.settings.me.put")]
    public IActionResult MijnKeuzesZet()
    {
        var gebruiker = Gebruiker();
        var lezer = new BodyLezer(Context.Body);
        // Nooit een ander profiel: een meegestuurde gebruikers-ID wordt gelezen en genegeerd.
        _ = lezer.Node("userId", false);
        _ = lezer.Node("user_id", false);
        var gewenst = new Dictionary<string, bool?>(StringComparer.Ordinal)
        {
            [ProfielKeuzes.Delen] = lezer.Bool(ProfielKeuzes.Delen, false),
            [ProfielKeuzes.Gebruiken] = lezer.Bool(ProfielKeuzes.Gebruiken, false),
            [ProfielKeuzes.Evaluatie] = lezer.Bool(ProfielKeuzes.Evaluatie, false),
        };
        lezer.Klaar();
        var isKind = Profielen.IsKind(gebruiker);
        var nieuw = Module.WijzigKeuzes(gebruiker.Id, Context.IfMatch!, huidig =>
        {
            var geldig = AanbevelingsProfielen.Effectief(huidig, isKind);
            var waarden = new Dictionary<string, bool>(StringComparer.Ordinal)
            {
                [ProfielKeuzes.Delen] = geldig.DeeltMijn, [ProfielKeuzes.Gebruiken] = geldig.GebruiktAnderen, [ProfielKeuzes.Evaluatie] = geldig.EvaluatieUit,
            };
            foreach (var (veld, waarde) in gewenst)
            {
                if (waarde is { } w && w != waarden[veld])
                {
                    if (geldig.Velden.Contains(veld))
                    {
                        throw Fouten.Verboden(isKind ? "kid_profile" : "field_locked");
                    }

                    waarden[veld] = w;
                }
            }

            return huidig with { DeeltMijn = waarden[ProfielKeuzes.Delen], GebruiktAnderen = waarden[ProfielKeuzes.Gebruiken], EvaluatieUit = waarden[ProfielKeuzes.Evaluatie] };
        }, Klok.GetUtcNow());
        return JlResult.Ok(AanbevelingsProfielen.Effectief(nieuw, isKind).Json(), nieuw.Etag);
    }

    /// <summary>
    /// Beheerder: alleen huishoudvelden van een gebruiker vergrendelen (vergrendeld = uit). Aanzetten namens een
    /// gebruiker kan nooit: <c>true</c> geeft 403 <c>consent_required_from_user</c>.
    /// </summary>
    /// <param name="id">Het account.</param>
    /// <returns>De opgeslagen keuzes van dat account.</returns>
    [HttpPut("admin/users/{id}/settings")]
    [JlRoute("recommendations.admin.user_settings")]
    public IActionResult Vergrendel(string id)
    {
        var lezer = new BodyLezer(Context.Body);
        var velden = lezer.Node("locked_fields", false);
        var delen = lezer.Bool(ProfielKeuzes.Delen, false);
        var gebruiken = lezer.Bool(ProfielKeuzes.Gebruiken, false);
        // Aanzetten namens een ander kan nooit, wat de rest van het verzoek ook is.
        if (delen == true || gebruiken == true)
        {
            throw Fouten.Verboden("consent_required_from_user");
        }

        var vergrendeld = new List<string>();
        if (velden is not null and not JsonArray)
        {
            lezer.Fout("locked_fields", "type", "Verwacht een lijst met veldnamen.");
        }

        foreach (var veld in velden as JsonArray ?? [])
        {
            if (veld?.GetValueKind() == System.Text.Json.JsonValueKind.String && ProfielKeuzes.Huishoudvelden.Contains(veld.GetValue<string>()))
            {
                vergrendeld.Add(veld.GetValue<string>());
            }
            else
            {
                lezer.Fout("locked_fields", "onbekend_veld", "Alleen household_share_mine en household_use_others zijn te vergrendelen.");
            }
        }

        lezer.Klaar();
        if (!Guid.TryParse(id, out var account) || Dienst<IUserManager>().GetUserById(account) is null)
        {
            throw Fouten.NietGevonden();
        }

        var nieuw = Module.WijzigKeuzes(account, Context.IfMatch!, huidig =>
        {
            // Zonder locked_fields blijven de bestaande vergrendelingen staan.
            string[] slot = velden is null ? huidig.Velden : [.. vergrendeld.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            return huidig with
            {
                DeeltMijn = huidig.DeeltMijn && delen is null && !slot.Contains(ProfielKeuzes.Delen),
                GebruiktAnderen = huidig.GebruiktAnderen && gebruiken is null && !slot.Contains(ProfielKeuzes.Gebruiken),
                Vergrendeld = slot,
            };
        }, Klok.GetUtcNow());
        return JlResult.Ok(nieuw.Json(), nieuw.Etag);
    }

    private RecommendationsModule Module => Dienst<RecommendationsModule>();

    private AanbevelingsProfielen Profielen => Dienst<AanbevelingsProfielen>();

    private User Gebruiker() =>
        Dienst<IUserManager>().GetUserById(Context.Sessie!.GebruikerId!.Value) ?? throw Fouten.Verboden("user_required");

    private AanbevelingsOpname Opname() => Dienst<AanbevelingsBibliotheek>().Opname(Gebruiker(), HttpContext?.RequestAborted ?? CancellationToken.None);

    // Onbestaand, ongeldig en verborgen geven precies dezelfde fout: geen bestaansorakel.
    private static Guid ZichtbaarItem(AanbevelingsOpname opname, string itemId) =>
        Guid.TryParse(itemId, out var item) && opname.IsZichtbaar(item) ? item : throw Fouten.NietGevonden();

    private int Limiet(int standaard, int max)
    {
        var limiet = standaard;
        if (Request.Query.TryGetValue("limit", out var l)
            && (!int.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out limiet) || limiet < 1 || limiet > max))
        {
            throw Fouten.Validatie(("limit", "bereik", $"Kies een aantal van 1 tot {max}."));
        }

        return limiet;
    }

    private static JsonArray Lijst(AanbevelingsOpname opname, IEnumerable<Aanbeveling> rij) => new(rij.Select(r => (JsonNode)new JsonObject
    {
        ["item_id"] = Guid.ParseExact(r.Item, "N").ToString("D"),
        ["item_type"] = opname.Items[r.Item] is Series ? "Series" : "Movie",
        ["is_anime"] = opname.Titels.First(t => t.Id == r.Item).Anime,
        ["score"] = Math.Round(r.Score, 4),
        ["exploration"] = r.Exploratie,
        ["reasons"] = Redenen(r),
    }).ToArray());

    private static JsonArray Redenen(Aanbeveling aanbeveling) => new(aanbeveling.Redenen.Take(3).Select(r => (JsonNode)new JsonObject
    {
        ["code"] = r.Code,
        ["text_nl"] = _redenteksten.GetValueOrDefault(r.Code, "Aanbevolen voor jou"),
        // Alleen een item uit de eigen geschiedenis (de engine kent geen andere verwijzingen).
        ["ref_item_id"] = r.RefItemId is null ? null : Guid.ParseExact(r.RefItemId, "N").ToString("D"),
    }).ToArray());

    private static JsonObject FeedbackJson(Feedback f) => new()
    {
        ["feedback_id"] = Guid.ParseExact(f.Id, "N").ToString("D"),
        ["item_id"] = f.Item.ToString("D"),
        ["kind"] = f.Soort,
        ["scope"] = f.Bereik,
        ["genre"] = f.Genre.Length == 0 ? null : f.Genre,
        ["created_at"] = Core.Outbox.Outbox.Iso(f.Gemaakt),
    };

    private static string[] TekstLijst(BodyLezer lezer, string naam, int max, int maxLengte)
    {
        var node = lezer.Node(naam, false);
        if (node is null)
        {
            return [];
        }

        if (node is not JsonArray lijst || lijst.Count > max
            || lijst.Any(w => w?.GetValueKind() != System.Text.Json.JsonValueKind.String || w.GetValue<string>().Length is 0 || w.GetValue<string>().Length > maxLengte))
        {
            lezer.Fout(naam, "type", $"Verwacht hooguit {max} teksten.");
            return [];
        }

        return [.. lijst.Select(w => w!.GetValue<string>())];
    }

    private T Dienst<T>() => (T)(_diensten.GetService(typeof(T)) ?? throw Fouten.NietBeschikbaar(typeof(T).Name));
}
