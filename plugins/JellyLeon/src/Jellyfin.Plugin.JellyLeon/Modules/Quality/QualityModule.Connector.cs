using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// De connectorkant voor de Hub (B03-058, BOUWPLAN F4.5.5): <c>quality_summary</c>, <c>quality_finding</c> en het bewijs. Alleen aantallen,
/// codes, tijdvensters en ondoorzichtige ID's: nooit een item-ID, titel, bestandsnaam, pad, logregel, gebruiker of beeld. Onderdrukte bevindingen bestaan
/// voor de Hub niet. Alleen lezen.
/// </summary>
internal sealed partial class QualityModule
{
    private static readonly Regex _hubId = HubIdVorm();

    private const string OpenStatussen = "'open', 'geverifieerd', 'heropend', 'herstel_aangevraagd'";

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) =>
        type == "quality_summary" ? [HubSamenvatting(nu)] : HubBevindingen(nu);

    /// <summary>Het bewijs van een bevinding voor de Hub, of null (onbekend of onderdrukt). Meetwaarden en tijdvensters, nooit een logfragment.</summary>
    public override JsonObject? ConnectorBewijs(string id, DateTimeOffset nu)
    {
        if (!_hubId.IsMatch(id))
        {
            return null;
        }

        // shortcut: het ondoorzichtige ID is een HMAC en niet terug te rekenen, dus zoeken we door de bevindingen met bewijs; vervang door een opgeslagen kolom bij heel grote aantallen.
        var rijen = Db.Met(v => JlDatabase.Rijen(
            v,
            $"SELECT finding_id, bewijs, runs, gereproduceerd, gemaakt, bijgewerkt FROM qc_findings WHERE bewijs IS NOT NULL{NietOnderdrukt}"));
        var rij = rijen.FirstOrDefault(r => Opaak("quality_finding", (string)r[0]!) == id);
        if (rij is null)
        {
            return null;
        }

        var bewijs = (JsonObject)JsonNode.Parse((string)rij[1]!)!;
        var detector = bewijs["detector"] as JsonObject;
        return new JsonObject
        {
            ["id"] = id,
            ["finding_id"] = id,
            ["observed_at"] = JlOutbox.Iso(nu),
            ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(rij[4], CultureInfo.InvariantCulture))),
            ["windows"] = Schoon(bewijs["windows"]) ?? new JsonArray(),
            ["measurements"] = Schoon(bewijs["measurements"]) ?? new JsonObject(),
            ["detector"] = new JsonObject
            {
                ["name"] = detector?["name"]?.DeepClone(),
                ["version"] = detector?["version"]?.DeepClone(),
                ["thresholds"] = Schoon(detector?["thresholds"]) ?? new JsonObject(),
            },
            ["verification"] = new JsonObject { ["reproduced"] = Convert.ToInt64(rij[3], CultureInfo.InvariantCulture) == 1, ["runs"] = Convert.ToInt64(rij[2], CultureInfo.InvariantCulture) },
        };
    }

    /// <summary>
    /// Meldt een bevindingsgebeurtenis voor de Hub. Het event-ID volgt uit bevinding, soort en versie, zodat een tweede melding van dezelfde
    /// stand wordt ontdubbeld (<c>source_event_id</c>). Een lading boven 16 KiB wordt geweigerd, niet ingekort.
    /// </summary>
    internal void MeldBevindingEvent(string soort, string findingId, string versie, JsonObject lading)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(lading.ToJsonString()) > JlOutbox.MaxPayloadBytes)
        {
            throw new ArgumentException("De lading van een bevindingsgebeurtenis mag hooguit 16 KiB zijn.", nameof(lading));
        }

        var vast = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{soort}|{findingId}|{versie}"))[..16]);
        _outbox.Meld(ModuleSlug, soort, "quality_finding", Opaak("quality_finding", findingId), lading, vasteEventId: vast);
    }

    private static JsonObject BevindingEventLading(string findingRef, Bevinding b, string niveau) => new()
    {
        ["finding_id"] = findingRef,
        ["type"] = b.Type,
        ["ernst"] = b.Ernst,
        ["category"] = b.Categorie,
        ["coverage_level"] = niveau,
        ["detector_version"] = Detectie.Versie,
        ["ranges"] = new JsonArray([.. b.Bereiken.Take(5).Select(r => (JsonNode)new JsonObject { ["start_s"] = r.Van, ["end_s"] = r.Tot })]),
    };

    private List<JsonObject> HubBevindingen(DateTimeOffset nu) => Db.Met(v => JlDatabase.Rijen(
            v,
            $"SELECT finding_id, type, categorie, ernst, status, niveau, reden, bereiken, runs, gereproduceerd, gemaakt, bijgewerkt, bewijs IS NOT NULL FROM qc_findings WHERE 1 = 1{NietOnderdrukt} ORDER BY id")
        .Select(r =>
        {
            var id = Opaak("quality_finding", (string)r[0]!);
            return new JsonObject
            {
                ["id"] = id,
                ["finding_id"] = id,
                ["observed_at"] = JlOutbox.Iso(nu),
                ["type"] = (string)r[1]!,
                ["category"] = (string)r[2]!,
                ["severity"] = (string)r[3]!,
                ["status"] = (string)r[4]!,
                ["coverage_level"] = (string)r[5]!,
                ["reason_code"] = (string?)r[6],
                ["ranges"] = new JsonArray([.. ((JsonArray)JsonNode.Parse((string)r[7]!)!).Take(5).Select(x => x!.DeepClone())]),
                ["verification"] = new JsonObject { ["reproduced"] = Convert.ToInt64(r[9], CultureInfo.InvariantCulture) == 1, ["runs"] = Convert.ToInt64(r[8], CultureInfo.InvariantCulture) },
                ["has_evidence"] = Convert.ToInt64(r[12], CultureInfo.InvariantCulture) == 1,
                ["first_seen_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[10], CultureInfo.InvariantCulture))),
                ["last_seen_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[11], CultureInfo.InvariantCulture))),
            };
        }).ToList());

    private JsonObject HubSamenvatting(DateTimeOffset nu) => Db.Met(v =>
    {
        var open = new JsonObject { ["hoog"] = 0L, ["middel"] = 0L, ["aanwijzing"] = 0L, ["onbekend"] = 0L };
        foreach (var rij in JlDatabase.Rijen(v, $"SELECT ernst, COUNT(*) FROM qc_findings WHERE status IN ({OpenStatussen}){NietOnderdrukt} GROUP BY ernst"))
        {
            if (open.ContainsKey((string)rij[0]!))
            {
                open[(string)rij[0]!] = Convert.ToInt64(rij[1], CultureInfo.InvariantCulture);
            }
        }

        var bestanden = JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_file");
        long Procent(string niveau) => bestanden == 0 ? 0 : JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_file WHERE ',' || niveaus || ',' LIKE $n", ("$n", "%," + niveau + ",%")) * 100 / bestanden;
        return new JsonObject
        {
            ["id"] = "totaal",
            ["observed_at"] = JlOutbox.Iso(nu),
            ["open"] = open,
            ["files_known"] = bestanden,
            ["coverage"] = new JsonObject
            {
                ["level0_pct"] = Procent("0"),
                ["level1_pct"] = Procent("1"),
                ["level1_5_pct"] = Procent("1.5"),
                ["level2_pct"] = Procent("2"),
                ["level3_pct"] = Procent("3"),
            },
            ["validation"] = "niet_gevalideerd_nas",
        };
    });

    // Alleen getallen, waarheidswaarden en veilige codes blijven staan; een logregel, een pad of een titel valt weg (ook onder de sleutel "regels").
    private static JsonNode? Schoon(JsonNode? knoop) => knoop switch
    {
        null => null,
        JsonObject o => new JsonObject(o.Where(p => p.Key != "regels" && InhoudsBewaker.VeiligeTekst(p.Key)).Select(p => KeyValuePair.Create(p.Key, Schoon(p.Value))).Where(p => p.Value is not null)),
        JsonArray a => new JsonArray([.. a.Select(Schoon).Where(x => x is not null)]),
        _ => knoop.AsValue().TryGetValue<string>(out var tekst) ? (InhoudsBewaker.VeiligeTekst(tekst) ? knoop.DeepClone() : null) : knoop.DeepClone(),
    };

    [GeneratedRegex(@"^o_[0-9a-f]{32}$")]
    private static partial Regex HubIdVorm();
}
