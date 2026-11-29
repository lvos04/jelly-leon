using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// De enige schrijfactie van F2 buiten de eigen database (F2.4.5): <c>SimilarItemProviderOrder</c> van één bibliotheek,
/// alleen na een expliciete beheerdersklik. Bewaart eerst de oude <see cref="TypeOptions"/> en zet ze bij
/// "Verwijderen voorbereiden" byte-gelijk terug. Raakt geen andere bibliotheekinstellingen.
/// </summary>
internal sealed class ProviderOrderService(ILibraryManager bibliotheek, RecommendationsModule module, TimeProvider klok)
{
    internal static readonly string[] Typen = ["Movie", "Series"];

    /// <summary>Zet "Jelly Leon" bovenaan voor één bibliotheek en type; bewaart de vorige instelling één keer.</summary>
    public JsonObject ZetBovenaan(Guid bibliotheekId, string type)
    {
        if (!Typen.Contains(type, StringComparer.Ordinal))
        {
            throw Fouten.Validatie(("type", "invalid", "Alleen Movie of Series."));
        }

        var map = Map(bibliotheekId);
        var opties = AlsJson(map);
        var lijst = Lijst(opties);
        var huidig = Zoek(lijst, type);
        _ = module.LeesOpties(bibliotheekId, type, out var alBewaard);
        if (!alBewaard)
        {
            // Eerste klik: de oorspronkelijke stand bewaren; null betekent "type stond er niet in".
            module.BewaarOpties(bibliotheekId, type, huidig?.ToJsonString(), klok.GetUtcNow());
        }

        if (huidig is null)
        {
            // Ontbrekende velden krijgen bij het inlezen de standaardwaarden van de server.
            huidig = new JsonObject { ["Type"] = type };
            lijst.Add(huidig);
        }

        var basis = Namen(huidig["SimilarItemProviderOrder"]) is { Length: > 0 } volgorde ? volgorde : Namen(huidig["SimilarItemProviders"]);
        huidig["SimilarItemProviderOrder"] = new JsonArray([SimilarProvider.ProviderNaam,
            .. basis.Where(n => !string.Equals(n, SimilarProvider.ProviderNaam, StringComparison.OrdinalIgnoreCase)).Select(n => (JsonNode)n)]);
        map.UpdateLibraryOptions(opties.Deserialize<LibraryOptions>()!);
        var terug = Namen(Zoek(Lijst(AlsJson(map)), type)?["SimilarItemProviderOrder"]);
        Ververs();
        return new JsonObject
        {
            ["library_id"] = bibliotheekId.ToString("N"),
            ["type"] = type,
            ["order"] = new JsonArray([.. terug.Select(n => (JsonNode)n)]),
            ["first"] = terug.FirstOrDefault() == SimilarProvider.ProviderNaam,
        };
    }

    /// <summary>
    /// "Verwijderen voorbereiden": zet elke bewaarde TypeOptions byte-gelijk terug, maakt een export en vergeet de
    /// reservekopie pas na geslaagd teruglezen. Een bibliotheek die niet meer bestaat, blijft in de lijst staan.
    /// </summary>
    public JsonObject VerwijderenVoorbereiden()
    {
        var (hersteld, open) = Herstel(module.AlleOpties());
        var export = module.MaakExport(klok.GetUtcNow());
        return new JsonObject
        {
            ["restored"] = hersteld,
            ["pending"] = open,
            ["export"] = export,
            ["restored_libraries"] = hersteld.Select(r => (string)r!["library_id"]!).Distinct(StringComparer.Ordinal).Count(),
            ["export_id"] = Path.GetFileNameWithoutExtension((string)export["file"]!),
        };
    }

    /// <summary>"Ongedaan maken" voor één bibliotheek: de bewaarde TypeOptions byte-gelijk terug (B03-035).</summary>
    public JsonObject HerstelBibliotheek(Guid bibliotheekId)
    {
        var bewaard = module.AlleOpties().Where(o => o.Bibliotheek == bibliotheekId).ToArray();
        if (bewaard.Length == 0)
        {
            throw Fouten.NietGevonden();
        }

        var (hersteld, open) = Herstel(bewaard);
        Ververs();
        return new JsonObject { ["restored"] = hersteld, ["pending"] = open, ["readback_ok"] = open.Count == 0 };
    }

    /// <summary>
    /// Leest per film- en seriebibliotheek en per type of de Similar-volgorde gezet is en of Jelly Leon eerst staat, en
    /// bewaart dat overzicht voor de status (alleen lezen in Jellyfin).
    /// </summary>
    public JsonArray Ververs()
    {
        var overzicht = new JsonArray();
        foreach (var (id, soort) in AanbevelingsBibliotheek.Mappen(bibliotheek))
        {
            if (bibliotheek.GetItemById<CollectionFolder>(id) is not { } map)
            {
                continue;
            }

            var lijst = Lijst(AlsJson(map));
            foreach (var type in soort switch { "movies" => new[] { "Movie" }, "tvshows" => new[] { "Series" }, _ => Typen })
            {
                var volgorde = Namen(Zoek(lijst, type)?["SimilarItemProviderOrder"]);
                overzicht.Add(new JsonObject
                {
                    ["library_id"] = id.ToString("N"), ["library_kind"] = soort, ["type"] = type,
                    ["order_set"] = volgorde.Length > 0, ["first"] = volgorde.FirstOrDefault() == SimilarProvider.ProviderNaam,
                });
            }
        }

        module.ZetVolgorde(overzicht);
        return overzicht;
    }

    private (JsonArray Hersteld, JsonArray Open) Herstel(IEnumerable<(Guid Bibliotheek, string Type, string? Opties)> bewaard)
    {
        var hersteld = new JsonArray();
        var open = new JsonArray();
        foreach (var (bibliotheekId, type, opgeslagen) in bewaard)
        {
            var regel = new JsonObject { ["library_id"] = bibliotheekId.ToString("N"), ["type"] = type };
            if (bibliotheek.GetItemById<CollectionFolder>(bibliotheekId) is not { } map)
            {
                regel["reason"] = "library_missing";
                open.Add(regel);
                continue;
            }

            var opties = AlsJson(map);
            var lijst = Lijst(opties);
            var plek = Zoek(lijst, type) is { } nu ? lijst.IndexOf(nu) : -1;
            if (plek >= 0)
            {
                lijst.RemoveAt(plek);
            }

            if (opgeslagen is not null)
            {
                lijst.Insert(plek >= 0 ? plek : lijst.Count, JsonNode.Parse(opgeslagen));
            }

            map.UpdateLibraryOptions(opties.Deserialize<LibraryOptions>()!);
            if (Zoek(Lijst(AlsJson(map)), type)?.ToJsonString() != opgeslagen)
            {
                regel["reason"] = "readback_mismatch";
                open.Add(regel);
                continue;
            }

            module.VergeetOpties(bibliotheekId, type);
            hersteld.Add(regel);
        }

        return (hersteld, open);
    }

    private CollectionFolder Map(Guid id) => bibliotheek.GetItemById<CollectionFolder>(id) ?? throw Fouten.NietGevonden();

    // Bewerken gebeurt op een JSON-kopie: GetLibraryOptions geeft het gedeelde cache-object en eigenschappen van een
    // servertype zetten mag nergens (ADR-0032). Alleen het item van dit type verandert.
    private static JsonObject AlsJson(CollectionFolder map) => JsonSerializer.SerializeToNode(map.GetLibraryOptions())!.AsObject();

    private static JsonArray Lijst(JsonObject opties) => opties["TypeOptions"] as JsonArray ?? (JsonArray)(opties["TypeOptions"] = new JsonArray());

    private static JsonObject? Zoek(JsonArray lijst, string type) => lijst.OfType<JsonObject>()
        .FirstOrDefault(t => string.Equals((string?)t["Type"], type, StringComparison.OrdinalIgnoreCase));

    private static string[] Namen(JsonNode? lijst) => lijst is JsonArray a ? a.Select(n => (string?)n).OfType<string>().ToArray() : [];
}
