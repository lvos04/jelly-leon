using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Metadata;

/// <summary>
/// Beheerroutes van module Metadata (B03-006, ADR-0044): lezen, corrigeren, conflicten afhandelen. Alleen beheerders
/// (anders 403); module uit = 404 (Z-19). Een correctie schrijft alleen in metadata.db.
/// </summary>
[Route("media/v1/metadata")]
public sealed partial class MetadataController(IServiceProvider diensten) : ControllerBase
{
    private const int MaxLimit = 200;

    private MetadataModule Module => diensten.GetRequiredService<MetadataModule>();

    private MetadataBibliotheek Bron => diensten.GetRequiredService<MetadataBibliotheek>();

    private JlContext Context => JlContext.Van(HttpContext);

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    private Guid Beheerder => Context.Sessie?.GebruikerId ?? Guid.Empty;

    /// <summary>Het metadatabeeld van één item: externe ID's en afleveringskoppeling met versie, zekerheid en bron.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>Het beeld.</returns>
    [HttpGet("items/{itemId}")]
    [JlRoute("metadata.item")]
    public IActionResult Item([FromRoute] string itemId)
    {
        var w = Lees(itemId);
        Module.Neem(w, Nu);
        return JlResult.Ok(Beeld(w));
    }

    /// <summary>
    /// Eén bibliotheeksectie van de anime-overlay (B03-002): anime, movies of series, met de geldende externe ID's. Alleen
    /// wat de aanvrager volgens de server mag zien; items worden nooit samengevoegd of gesplitst.
    /// </summary>
    /// <param name="section">anime, movies of series.</param>
    /// <returns>Een pagina items en de volgende cursor.</returns>
    [HttpGet("sections/{section}")]
    [JlRoute("metadata.sections")]
    public IActionResult Sectie([FromRoute] string section)
    {
        if (!MetadataBibliotheek.Secties.Contains(section))
        {
            throw Fouten.NietGevonden();
        }

        var cursor = (int)Geheel("cursor", 0, int.MaxValue, 0);
        var limit = (int)Geheel("limit", 1, MaxLimit, 50);
        var alle = Bron.InSectie(Context.Sessie?.GebruikerId ?? Guid.Empty, section) ?? throw Fouten.Verboden("user_required");
        var pagina = alle.Skip(cursor).Take(limit).ToList();
        var ids = Module.ExterneIds([.. pagina.Select(i => (i.Item, i.ExterneIds))]);
        return JlResult.Ok(new JsonObject
        {
            ["section"] = section,
            ["items"] = new JsonArray([.. pagina.Select(i => (JsonNode)new JsonObject
            {
                ["item_id"] = i.Item,
                ["kind"] = i.Soort,
                ["name"] = i.Naam,
                ["external_ids"] = new JsonObject([.. ids[i.Item].Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))]),
            })]),
            // Count - limit in plaats van cursor + limit: geen overloop bij een cursor dicht bij int.MaxValue.
            ["next_cursor"] = alle.Count - limit > cursor ? (cursor + limit).ToString(CultureInfo.InvariantCulture) : null,
        });
    }

    /// <summary>Zet of wist (value weg of null) een correctie van de beheerder.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>Het nieuwe beeld van het item.</returns>
    [HttpPost("items/{itemId}/corrections")]
    [JlRoute("metadata.corrections")]
    public IActionResult Corrigeer([FromRoute] string itemId)
    {
        var w = Lees(itemId);
        var lezer = new BodyLezer(Context.Body);
        var veld = lezer.Tekst("field", true, 64);
        var waardeNode = lezer.Node("value", false);
        var reden = lezer.Tekst("reason", true, 500);
        string? waarde = null;
        if (veld == MetadataModule.Afleveringveld)
        {
            if (w.Soort != "episode" || w.Serie is null)
            {
                lezer.Fout("field", "soort", "Een afleveringskoppeling kan alleen op een aflevering van een serie.");
            }
            else if (waardeNode is not null)
            {
                waarde = Aflevering(waardeNode, lezer);
            }
        }
        else if (veld is not null && veld.StartsWith(MetadataModule.ProviderPrefix, StringComparison.Ordinal) && ProviderNaam().IsMatch(veld[MetadataModule.ProviderPrefix.Length..]))
        {
            if (waardeNode is not null)
            {
                waarde = waardeNode.GetValueKind() == JsonValueKind.String && waardeNode.GetValue<string>() is { Length: > 0 and <= 128 } t && !t.Any(char.IsControl) ? t.Trim()
                    : Fout(lezer, "value", "Verwacht een ID van 1 tot 128 tekens.");
            }
        }
        else if (veld is not null)
        {
            lezer.Fout("field", "onbekend", "Gebruik episode of provider:<Naam> (letters en cijfers).");
        }

        lezer.Klaar();
        Module.Corrigeer(w.Item, veld!, waarde, w.Serie, Beheerder, reden!, Nu, id => Bron.Lees(id) is not null);
        return JlResult.Ok(Beeld(w));
    }

    /// <summary>Een pagina conflicten ter beoordeling.</summary>
    /// <returns>De conflicten en de volgende cursor.</returns>
    [HttpGet("conflicts")]
    [JlRoute("metadata.conflicts")]
    public IActionResult Conflicten()
    {
        var status = Request.Query.TryGetValue("status", out var s) ? s.ToString() : "open";
        if (status is not ("open" or "resolved"))
        {
            throw Fouten.Validatie(("status", "invalid", "Gebruik open of resolved."));
        }

        var cursor = Geheel("cursor", 0, long.MaxValue, 0);
        var limit = (int)Geheel("limit", 1, MaxLimit, 50);
        return JlResult.Ok(Module.Conflicten(status == "open" ? "open" : "afgehandeld", cursor, limit));
    }

    /// <summary>Handelt een open conflict af.</summary>
    /// <param name="conflictId">Het conflict.</param>
    /// <returns>Het afgehandelde conflict.</returns>
    [HttpPost("conflicts/{conflictId}/resolve")]
    [JlRoute("metadata.conflicts.resolve")]
    public IActionResult HandelAf([FromRoute] string conflictId)
    {
        if (!long.TryParse(conflictId, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            throw Fouten.NietGevonden();
        }

        var lezer = new BodyLezer(Context.Body);
        var besluit = lezer.Tekst("decision", true, 32);
        if (besluit is not (null or "keep_correction" or "accept_observed"))
        {
            lezer.Fout("decision", "onbekend", "Gebruik keep_correction of accept_observed.");
        }

        lezer.Klaar();
        return JlResult.Ok(Module.HandelAf(id, besluit!, Beheerder, Nu));
    }

    // Het beeld uit metadata.db plus de sectie van de anime-overlay (alleen bij het lezen berekend, nergens opgeslagen).
    private JsonObject Beeld(Waarneming w)
    {
        var beeld = Module.Beeld(w.Item, w.Soort);
        beeld["section"] = Bron.Sectie(w.Item);
        return beeld;
    }

    private Waarneming Lees(string itemId) =>
        Guid.TryParse(itemId, out var id) && Bron.Lees(id) is { } w ? w : throw Fouten.NietGevonden();

    private static string? Aflevering(JsonNode node, BodyLezer fouten)
    {
        if (node is not JsonObject o || o.Any(kv => kv.Key is not ("season" or "episode" or "absolute")))
        {
            return Fout(fouten, "value", "Verwacht {season, episode, absolute}.");
        }

        int? Lees(string naam, int min)
        {
            var n = o[naam];
            return n is null ? null
                : n.GetValueKind() == JsonValueKind.Number && n.AsValue().TryGetValue<int>(out var g) && g >= min && g <= 99_999 ? g
                : throw Fouten.Validatie(("value." + naam, "bereik", string.Create(CultureInfo.InvariantCulture, $"Verwacht een geheel getal van {min} tot 99999 of null.")));
        }

        var (seizoen, aflevering, absoluut) = (Lees("season", 0), Lees("episode", 1), Lees("absolute", 1));
        return (seizoen is null) != (aflevering is null) || (seizoen is null && absoluut is null)
            ? Fout(fouten, "value", "Geef season en episode samen, absolute, of beide.")
            : MetadataModule.Aflevering(seizoen, aflevering, absoluut);
    }

    private static string? Fout(BodyLezer lezer, string veld, string melding)
    {
        lezer.Fout(veld, "ongeldig", melding);
        return null;
    }

    private long Geheel(string naam, long min, long max, long standaard)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return standaard;
        }

        return long.TryParse(waarde.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var getal) && getal >= min && getal <= max ? getal
            : throw Fouten.Validatie((naam, "range", string.Create(CultureInfo.InvariantCulture, $"Verwacht een geheel getal van {min} tot {max}.")));
    }

    [GeneratedRegex("^[A-Za-z0-9]{1,32}$")]
    private static partial Regex ProviderNaam();
}
