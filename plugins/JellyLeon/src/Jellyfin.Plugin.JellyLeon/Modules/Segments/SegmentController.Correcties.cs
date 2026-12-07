using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>
/// Correctieroutes, review, "Klopt niet"-meldingen en de eigen voorkeur (BOUWPLAN F6.5.4 routes 2 tot en met 6 en 17; BG-33a).
/// Redacteur = volwassen beheerder of account in <c>SegmentEditors</c>; een kinderprofiel nooit. Melden mag elke volwassen kijker.
/// </summary>
public sealed partial class SegmentController
{
    private static readonly string[] Reviewredenen = ["low_confidence", "conflict", "report", "realign_failed", "qc_sample", "propagation"];

    /// <summary>Past één correctie toe en publiceert het item gericht onder de eigen provider-ID.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>De correctie-ID met de nieuwe kandidaatweergave en haar ETag.</returns>
    [HttpPost("{itemId}/corrections")]
    [JlRoute("segments.correct")]
    public async Task<IActionResult> Corrigeer([FromRoute] string itemId)
    {
        var gebruiker = Redacteur();
        var (id, video) = ZichtbaarItem(itemId, gebruiker);
        var lezer = new BodyLezer(Context.Body);
        var op = lezer.Tekst("op", true, 32);
        var segment = LeesId(lezer, "segment_id", false);
        var type = lezer.Tekst("type", false, 16);
        var start = Seconden(lezer, "start_s", false);
        var einde = Seconden(lezer, "end_s", false);
        var beschermsoort = lezer.Tekst("protected_kind", false, 16);
        var scope = lezer.Tekst("scope", false, 16) ?? "item";
        var notitie = lezer.Tekst("note", false, 500);
        if (op is not null && !SegmentsModule.Bewerkingen.Contains(op))
        {
            lezer.Fout("op", "invalid_op", "Onbekende bewerking.");
        }

        if (type is not null && !SegmentsModule.Voorkeurtypen.Contains(type))
        {
            lezer.Fout("type", "invalid_type", "Gebruik intro, recap, credits, preview of commercial.");
        }

        if (beschermsoort is not (null or "post_credit" or "mid_credit"))
        {
            lezer.Fout("protected_kind", "invalid_kind", "Gebruik post_credit of mid_credit.");
        }

        if (scope is not ("item" or "variant"))
        {
            lezer.Fout("scope", "invalid_scope", "Gebruik item of variant.");
        }

        lezer.Klaar();
        var verzoek = new SegmentsModule.Correctieverzoek(op!, segment, SegmentsModule.TypeUitNaam(type), start, einde, notitie);
        var (correctie, _, doorgifte) = Module.Corrigeer(id, verzoek, Context.IfMatch!, gebruiker, Nu, scope == "variant",
            scope == "variant" ? Dienst.AudioVoorDoorgifte : null);
        return await Afronden(correctie, id, video, op!, type, doorgifte, scope).ConfigureAwait(false);
    }

    /// <summary>Maakt een correctie ongedaan: exact de vorige versie terug.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <param name="correctionId">De correctie die ongedaan wordt gemaakt.</param>
    /// <returns>De ID van de herstelactie met de kandidaatweergave en haar ETag.</returns>
    [HttpPost("{itemId}/corrections/{correctionId}/undo")]
    [JlRoute("segments.undo")]
    public async Task<IActionResult> MaakOngedaan([FromRoute] string itemId, [FromRoute] string correctionId)
    {
        var gebruiker = Redacteur();
        var (id, video) = ZichtbaarItem(itemId, gebruiker);
        if (!Guid.TryParse(correctionId, out var doel))
        {
            throw Fouten.NietGevonden();
        }

        var (correctie, _) = Module.MaakOngedaan(id, doel, Context.IfMatch!, gebruiker, Nu);
        return await Afronden(correctie, id, video, "undo", null, new SegmentsModule.Doorgifte("off", 0, 0, 0), "item").ConfigureAwait(false);
    }

    /// <summary>Het correctielog van één item, nieuwste eerst; de auteur ziet alleen een beheerder.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>Een pagina van het log met de volgende cursor.</returns>
    [HttpGet("{itemId}/history")]
    [JlRoute("segments.history")]
    public IActionResult Geschiedenis([FromRoute] string itemId)
    {
        var gebruiker = Redacteur();
        var (id, _) = ZichtbaarItem(itemId, gebruiker);
        var limiet = QueryGetal("limit", 1, 200) ?? 50;
        var cursor = QueryGetal("cursor", 1, int.MaxValue);
        var beheerder = Context.Sessie!.IsBeheerder && !Context.Sessie.IsKid;
        var regels = Module.Log(id).Reverse().Where(r => cursor is null || r.Volgnr < cursor).ToList();
        var pagina = regels.Take(limiet).ToList();
        var items = pagina.Select(r =>
        {
            var regel = new JsonObject
            {
                ["correction_id"] = r.Id, ["op"] = r.Op, ["before"] = Stand(id, r.Voor), ["after"] = Stand(id, r.Na),
                ["created_at"] = Core.Outbox.Outbox.Iso(r.Gemaakt), ["undone_by"] = r.OngedaanDoor, ["undoes"] = r.Doel,
            };
            if (beheerder)
            {
                regel["author"] = Guid.TryParseExact(r.Auteur, "N", out var auteur) ? auteur.ToString() : r.Auteur;
            }

            return (JsonNode)regel;
        }).ToArray();
        return JlResult.Ok(new JsonObject
        {
            ["items"] = new JsonArray(items),
            ["next_cursor"] = regels.Count > limiet ? pagina[^1].Volgnr.ToString(CultureInfo.InvariantCulture) : null,
        });
    }

    /// <summary>"Klopt niet": legt een melding vast zonder een segment te wijzigen.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>202 met de melding-ID.</returns>
    [HttpPost("{itemId}/reports")]
    [JlRoute("segments.report")]
    public IActionResult Meld([FromRoute] string itemId)
    {
        if (Context.Sessie?.GebruikerId is not Guid gebruiker)
        {
            throw Fouten.NietGevonden();
        }

        if (Context.Sessie.IsKid)
        {
            throw Fouten.Verboden("kid_profile");
        }

        var (id, video) = ZichtbaarItem(itemId, gebruiker);
        var lezer = new BodyLezer(Context.Body);
        var soort = lezer.Tekst("kind", true, 32);
        var segment = LeesId(lezer, "segment_id", false);
        var positie = Seconden(lezer, "position_s", true);
        if (soort is not null && !SegmentsModule.Meldsoorten.Contains(soort))
        {
            lezer.Fout("kind", "invalid_kind", "Onbekende soort melding.");
        }

        lezer.Klaar();
        var (perDag, bewaarDagen) = diensten.GetRequiredService<IModuleSwitches>().Meldingen;
        var serie = SegmentBibliotheek.SerieVan(video) ?? id;
        var (melding, melden) = Module.Meld(gebruiker, id, serie, soort!, segment, (double)positie!.Value / TimeSpan.TicksPerSecond, perDag, bewaarDagen, Nu);
        if (melden)
        {
            Module.MeldReview(serie, gebruiker);
        }

        return new JlResult(202, new JsonObject { ["report_id"] = melding });
    }

    /// <summary>Open reviewpunten van items die de redacteur mag zien.</summary>
    /// <returns>Een pagina met punten en de volgende cursor.</returns>
    [HttpGet("review")]
    [JlRoute("segments.review")]
    public IActionResult Review()
    {
        var gebruiker = Redacteur();
        var bibliotheek = BibliotheekFilter();
        Guid? serie = null;
        if (Request.Query.TryGetValue("series_id", out var s))
        {
            serie = Guid.TryParse(s.ToString(), out var sid) && sid != Guid.Empty ? sid : throw Fouten.Validatie(("series_id", "uuid", "Verwacht een serie-ID."));
        }

        var reden = Request.Query["reason"].FirstOrDefault();
        if (reden is not null && !Reviewredenen.Contains(reden))
        {
            throw Fouten.Validatie(("reason", "invalid_reason", "Onbekende reden."));
        }

        var limiet = QueryGetal("limit", 1, 200) ?? 50;
        var vanaf = QueryGetal("cursor", 0, int.MaxValue) ?? 0;
        var mag = new System.Collections.Generic.Dictionary<Guid, bool>();
        var punten = Module.Review(bibliotheek, serie, Nu)
            .Select(p => p with { Reden = p.Reden == "realign_needed" ? "realign_failed" : p.Reden })
            .Where(p => Reviewredenen.Contains(p.Reden) && (reden is null || p.Reden == reden))
            .Where(p => mag.TryGetValue(p.ItemId, out var m) ? m : mag[p.ItemId] = Bron.Mag(p.ItemId, gebruiker))
            .ToList();
        var pagina = punten.Skip(vanaf).Take(limiet).Select(p => (JsonNode)new JsonObject
        {
            ["item_id"] = p.ItemId, ["series_id"] = p.Serie, ["season"] = p.Seizoen, ["episode"] = p.Aflevering, ["reason"] = p.Reden,
            ["summary"] = p.Samenvatting, ["created_at"] = p.Gemaakt is { } t ? Core.Outbox.Outbox.Iso(t) : null,
        }).ToArray();
        return JlResult.Ok(new JsonObject
        {
            ["items"] = new JsonArray(pagina),
            ["next_cursor"] = punten.Count > vanaf + limiet ? (vanaf + limiet).ToString(CultureInfo.InvariantCulture) : null,
        });
    }

    /// <summary>De eigen overslaan-voorkeur; alleen de gebruiker uit de sessie, nooit een ander.</summary>
    /// <returns>De voorkeur en haar ETag.</returns>
    [HttpGet("preferences/me")]
    [JlRoute("segments.preferences.get")]
    public IActionResult Voorkeur()
    {
        var gebruiker = Context.Sessie?.GebruikerId ?? throw Fouten.NietGevonden();
        var (acties, bijgewerkt, etag) = Module.Voorkeur(gebruiker);
        return JlResult.Ok(ToonVoorkeur(acties, bijgewerkt, etag), etag);
    }

    /// <summary>Zet de eigen voorkeur; ontbrekende typen worden <c>default</c>. Een kinderprofiel mag niet automatisch overslaan.</summary>
    /// <returns>De nieuwe voorkeur en haar ETag.</returns>
    [HttpPut("preferences/me")]
    [JlRoute("segments.preferences.put")]
    public IActionResult ZetVoorkeur()
    {
        var gebruiker = Context.Sessie?.GebruikerId ?? throw Fouten.NietGevonden();
        var lezer = new BodyLezer(Context.Body);
        var node = lezer.Node("actions", true);
        var acties = SegmentsModule.StandaardVoorkeur();
        if (node is not null and not JsonObject)
        {
            lezer.Fout("actions", "type", "Verwacht een object per segmenttype.");
        }

        foreach (var (type, waarde) in node as JsonObject ?? new JsonObject())
        {
            var actie = waarde is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
            if (!SegmentsModule.Voorkeurtypen.Contains(type))
            {
                lezer.Fout("actions." + (type.Length > 32 ? type[..32] : type), "onbekend_veld", "Onbekend segmenttype.");
            }
            else if (actie is null || !SegmentsModule.Voorkeuracties.Contains(actie))
            {
                lezer.Fout("actions." + type, "invalid_action", "Gebruik ask, skip, none of default.");
            }
            else
            {
                acties[type] = actie;
            }
        }

        lezer.Klaar();
        if (Context.Sessie!.IsKid && acties.Any(a => !SegmentsModule.KindVoorkeuracties.Contains(a.Value!.GetValue<string>())))
        {
            throw Fouten.Verboden("kid_profile");
        }

        var (nieuw, bijgewerkt, etag) = Module.ZetVoorkeur(gebruiker, acties, Context.IfMatch!, Nu);
        return JlResult.Ok(ToonVoorkeur(nieuw, bijgewerkt, etag), etag);
    }

    private static JsonObject ToonVoorkeur(JsonObject acties, DateTimeOffset? bijgewerkt, string etag) => new()
    {
        ["user"] = "me", ["etag"] = etag, ["actions"] = acties.DeepClone(),
        ["updated_at"] = bijgewerkt is { } t ? Core.Outbox.Outbox.Iso(t) : null,
    };

    private async Task<IActionResult> Afronden(Guid correctie, Guid id, Video video, string op, string? type, SegmentsModule.Doorgifte doorgifte, string scope)
    {
        await Dienst.PubliceerItem(id, HttpContext.RequestAborted).ConfigureAwait(false);
        if (doorgifte.Toegepast > 0)
        {
            Dienst.PlanControle(); // de doorgegeven items publiceert de gewone afstemming
        }

        Module.Meld(SegmentsModule.GecorrigeerdEvent, "media_item", Module.Opaak("item", id), new JsonObject
        {
            ["op"] = op, ["type"] = type, ["scope"] = scope,
            ["propagated"] = new JsonObject { ["proposed"] = doorgifte.Voorgesteld, ["applied"] = doorgifte.Toegepast },
        }, Module.Actor(Context.Sessie!.GebruikerId!.Value));
        var weergave = Weergave(id, video, true, out var etag);
        return JlResult.Ok(new JsonObject
        {
            ["correction_id"] = correctie, ["etag"] = etag, ["segments"] = weergave,
            ["propagation"] = new JsonObject { ["mode"] = doorgifte.Modus, ["proposed"] = doorgifte.Voorgesteld, ["applied"] = doorgifte.Toegepast },
        }, etag);
    }

    private (Guid Id, Video Video) ZichtbaarItem(string itemId, Guid gebruiker) =>
        Guid.TryParse(itemId, out var id) ? (id, Bron.Zichtbaar(id, gebruiker)) : throw Fouten.NietGevonden();

    private static JsonObject Stand(Guid id, SegmentItem item) => new()
    {
        ["segments"] = new JsonArray(item.Kandidaten.Select(s => (JsonNode)Toon(id, s, false)).ToArray()),
        ["protected"] = new JsonArray((item.Beschermd ?? []).Select(b => (JsonNode)new JsonObject { ["start_ticks"] = b[0], ["end_ticks"] = b[1] }).ToArray()),
    };

    /// <summary>Een tijd in seconden (getal, 0 tot 1.000.000) als ticks.</summary>
    private static long? Seconden(BodyLezer lezer, string veld, bool verplicht)
    {
        var node = lezer.Node(veld, verplicht);
        if (node is null)
        {
            return null;
        }

        if (node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var s) && double.IsFinite(s) && s is >= 0 and <= 1_000_000)
        {
            return (long)Math.Round(s * TimeSpan.TicksPerSecond);
        }

        lezer.Fout(veld, "bereik", "Verwacht seconden van 0 tot 1000000.");
        return null;
    }

    private int? QueryGetal(string naam, int min, int max)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return null;
        }

        return int.TryParse(waarde.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var getal) && getal >= min && getal <= max
            ? getal : throw Fouten.Validatie((naam, "bereik", $"Verwacht een geheel getal van {min} tot {max}."));
    }
}
