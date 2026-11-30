using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Status, herberekening en events van F2 (B03-035, F2.5.4 en F2.5.5). Events gaan via de ene outbox en alleen met de
/// velden uit <see cref="EventVelden"/>: een titel, gebruikers-ID, naam of pad is een onbekend veld en wordt geweigerd.
/// </summary>
internal sealed partial class RecommendationsModule
{
    public const string RebuiltEvent = "media.recommender.rebuilt";
    public const string RecoveredEvent = "media.recommender.recovered";
    public const string EvaluatedEvent = "media.recommender.evaluated";
    public const string ExportedEvent = "media.recommender.exported";
    internal const string ModelVersie = "klassiek-1";

    private static readonly string[] _redenen = ["provider_order_not_first", "rebuild_failed", "rebuild_not_allowed", "orphan_surge"];

    /// <summary>F2.5.5: per event de toegestane velden (true = verplicht) met hun soort waarde.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Veld, bool Verplicht, Func<JsonNode?, bool> Geldig)[]> EventVelden =
        new Dictionary<string, (string, bool, Func<JsonNode?, bool>)[]>(StringComparer.Ordinal)
        {
            [RebuiltEvent] =
            [
                ("model_version", true, n => Is(n, ModelVersie)), ("items", true, Aantal), ("duration_ms", true, Aantal),
                ("embeddings_mode", true, n => Is(n, "off", "ollama", "embedding_app")), ("schema_version", true, Aantal),
            ],
            [DegradedEvent] =
            [
                ("reason_code", true, n => Is(n, _redenen)), ("since", true, Tijd),
                ("libraries_without_order", false, Aantal), ("orphan_candidates", false, Aantal),
            ],
            [RecoveredEvent] = [("previous_reason_code", true, n => Is(n, _redenen)), ("duration_s", true, Aantal)],
            [ExportedEvent] = [("export_id", true, Code), ("bytes", true, Aantal), ("sha256", true, n => Patroon(n, Sha256()))],
            [EvaluatedEvent] = EvaluatieVelden(),
        };

    /// <summary>Controleert een payload tegen <see cref="EventVelden"/>; geeft het eerste afwijkende veld of null.</summary>
    internal static string? EventAfwijking(string eventType, JsonObject payload)
    {
        if (!EventVelden.TryGetValue(eventType, out var velden))
        {
            return "event_type";
        }

        foreach (var (naam, _) in payload)
        {
            if (!velden.Any(v => v.Veld == naam))
            {
                return naam;
            }
        }

        return velden.FirstOrDefault(v => payload.TryGetPropertyValue(v.Veld, out var w) ? !v.Geldig(w) : v.Verplicht).Veld;
    }

    /// <summary>Meldt een F2-event via de outbox, alleen na de schemacontrole (geen titels, gebruikers of paden).</summary>
    internal void Meld(string eventType, JsonObject payload)
    {
        if (EventAfwijking(eventType, payload) is { } veld)
        {
            throw new ArgumentException("F2-event " + eventType + " past niet bij het schema (veld " + veld + ").", nameof(payload));
        }

        _outbox.Meld(ModuleSlug, eventType, "recommender", "jelly-leon", payload);
    }

    internal string? Meta(string sleutel) => Db.Met(v =>
        JlDatabase.Scalar(v, "SELECT waarde FROM rec_model_meta WHERE sleutel=$s", ("$s", sleutel)) as string);

    internal void ZetMeta(params (string Sleutel, string? Waarde)[] waarden) => Db.Transactioneel(v =>
    {
        foreach (var (sleutel, waarde) in waarden)
        {
            JlDatabase.Voer(v, waarde is null ? "DELETE FROM rec_model_meta WHERE sleutel=$s"
                : "INSERT INTO rec_model_meta VALUES($s, $w) ON CONFLICT(sleutel) DO UPDATE SET waarde=excluded.waarde", ("$s", sleutel), ("$w", waarde));
        }
    });

    /// <summary>
    /// De gezondheid volgens F2.5.4: stroomonderbreker, mislukte herberekening, door de planner geweigerde herberekening
    /// (F2.9.7), dan bibliotheken zonder volgorde. Zonder
    /// afgeronde herberekening is de status <c>unknown</c>: de Hub-kaart is nooit groen zonder meting (B03-039).
    /// </summary>
    internal (string Status, string? Reden) Toestand()
    {
        var piek = Db.Met(v => JlDatabase.Scalar(v, "SELECT orphan_surge FROM rec_status WHERE id=1") as long? > 0);
        return piek ? ("degraded", "orphan_surge")
            : Meta("rebuild_state") == "failed" ? ("degraded", "rebuild_failed")
            : Meta("rebuild_state") == "queued" && Meta("rebuild_not_allowed") is not null ? ("degraded", "rebuild_not_allowed")
            : ZonderVolgorde() > 0 ? ("degraded", "provider_order_not_first")
            : Meta("trained_at") is null ? ("unknown", (string?)null)
            : ("healthy", null);
    }

    /// <summary>Het laatst bewaarde overzicht van de providervolgorde (echte bibliotheek-ID's; alleen voor de beheerder).</summary>
    internal JsonArray Volgorde() => Meta("provider_order") is { } json ? JsonNode.Parse(json)!.AsArray() : [];

    internal void ZetVolgorde(JsonArray overzicht) => ZetMeta(("provider_order", overzicht.ToJsonString()));

    internal int ZonderVolgorde() => Volgorde().Select(o => (string)o!["library_id"]!).Distinct(StringComparer.Ordinal)
        .Count(id => Volgorde().Any(o => (string)o!["library_id"]! == id && !(bool)o!["first"]!));

    /// <summary>
    /// Meldt een overgang van de gezondheid één keer: naar degraded (met de reden) of terug naar healthy (recovered).
    /// </summary>
    internal void MeldOvergang(DateTimeOffset nu, int? wezen = null)
    {
        var (_, reden) = Toestand();
        var vorige = Meta("last_reason") ?? string.Empty;
        var huidig = reden ?? string.Empty;
        if (vorige == huidig)
        {
            return;
        }

        var sinds = long.TryParse(Meta("status_since"), NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : nu.ToUnixTimeSeconds();
        ZetMeta(("last_reason", huidig), ("status_since", nu.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        if (reden is not null)
        {
            var payload = new JsonObject { ["reason_code"] = reden, ["since"] = Core.Outbox.Outbox.Iso(nu) };
            if (reden == "provider_order_not_first") { payload["libraries_without_order"] = ZonderVolgorde(); }
            if (reden == "orphan_surge" && wezen is > 0) { payload["orphan_candidates"] = wezen; }
            Meld(DegradedEvent, payload);
        }
        else
        {
            Meld(RecoveredEvent, new JsonObject { ["previous_reason_code"] = vorige, ["duration_s"] = Math.Max(0, nu.ToUnixTimeSeconds() - sinds) });
        }
    }

    /// <summary>Vraagt een herberekening aan; er loopt er hooguit één (409 rebuild_running).</summary>
    internal string VraagHerberekening()
    {
        lock (_herberekening)
        {
            if (Meta("rebuild_state") is "queued" or "running")
            {
                throw Core.Errors.Fouten.Conflict("rebuild_running");
            }

            var taak = Guid.NewGuid().ToString("N");
            ZetMeta(("rebuild_state", "queued"), ("rebuild_job", taak));
            return taak;
        }
    }

    private readonly object _herberekening = new();

    /// <summary>Legt de uitkomst van een herberekening vast en meldt rebuilt (alleen aantallen).</summary>
    internal void HerberekeningKlaar(int items, int warm, int koud, long duurMs, DateTimeOffset nu)
    {
        ZetMeta(("rebuild_state", "ok"), ("trained_at", nu.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            ("model_items", Tekst(items)), ("users_warm", Tekst(warm)), ("users_cold", Tekst(koud)), ("last_rebuild_ms", Tekst(duurMs)));
        Meld(RebuiltEvent, new JsonObject
        {
            ["model_version"] = ModelVersie, ["items"] = items, ["duration_ms"] = duurMs, ["embeddings_mode"] = "off", ["schema_version"] = SchemaVersie,
        });
    }

    internal void HerberekeningMislukt() => ZetMeta(("rebuild_state", "failed"));

    /// <summary>
    /// Het statusobject van F2.5.4. Voor de Hub (<paramref name="voorHub"/>): ondoorzichtige bibliotheek-ID's, kleine
    /// aantallen als <c>lt_3</c> en typen in kleine letters (de connector laat alleen codes door).
    /// </summary>
    internal JsonObject Statusobject(DateTimeOffset nu, bool voorHub)
    {
        var (status, reden) = Toestand();
        JsonNode? Getal(string sleutel) => long.TryParse(Meta(sleutel), NumberStyles.None, CultureInfo.InvariantCulture, out var g) ? g : null;
        JsonNode? Gebruikers(string sleutel) => Getal(sleutel) is { } g && voorHub && (long)g < 3 ? "lt_3" : Getal(sleutel);
        var basis = voorHub ? new JsonObject { ["id"] = ModuleSlug, ["observed_at"] = Core.Outbox.Outbox.Iso(nu) } : Status(nu);
        basis["status"] = status;
        basis["reason_code"] = reden;
        basis["model"] = new JsonObject
        {
            ["version"] = ModelVersie,
            ["trained_at"] = Getal("trained_at") is { } t ? Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds((long)t)) : null,
            ["items"] = Getal("model_items") ?? 0,
            ["users_warm"] = Gebruikers("users_warm") ?? 0,
            ["users_cold"] = Gebruikers("users_cold") ?? 0,
            ["last_rebuild_ms"] = Getal("last_rebuild_ms"),
            ["pss_delta_mib"] = null,
        };
        basis["embeddings"] = new JsonObject
        {
            ["mode"] = "off", ["status"] = "off", ["model_name"] = null, ["model_digest"] = null, ["dim"] = null, ["coverage"] = null,
        };
        basis["provider_order"] = new JsonArray(Volgorde().Select(o =>
        {
            var regel = o!.DeepClone().AsObject();
            if (voorHub)
            {
                regel["library_id"] = "o_" + _geheimen.OpaakId("rec-library", (string)o["library_id"]!);
                regel["type"] = ((string)o["type"]!).ToLowerInvariant();
            }

            return (JsonNode)regel;
        }).ToArray());
        basis["libraries_without_order"] = ZonderVolgorde();
        basis["last_evaluation"] = Evaluaties(1, voorHub).FirstOrDefault() is { } laatste ? Zonder(laatste, "id") : null;
        return basis;
    }

    private static JsonObject Zonder(JsonObject o, string veld)
    {
        o.Remove(veld);
        return o;
    }

    private static string Tekst(long waarde) => waarde.ToString(CultureInfo.InvariantCulture);

    private static bool Aantal(JsonNode? n) => n is JsonValue w && w.GetValueKind() == JsonValueKind.Number
        && long.TryParse(w.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static bool Is(JsonNode? n, params string[] waarden) => n is JsonValue w && w.GetValueKind() == JsonValueKind.String && waarden.Contains(w.GetValue<string>());

    private static bool Code(JsonNode? n) => Patroon(n, CodePatroon());

    private static bool Tijd(JsonNode? n) => n is JsonValue w && w.GetValueKind() == JsonValueKind.String
        && DateTimeOffset.TryParseExact(w.GetValue<string>(), "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _);

    private static bool Patroon(JsonNode? n, Regex patroon) => n is JsonValue w && w.GetValueKind() == JsonValueKind.String && patroon.IsMatch(w.GetValue<string>());

    [GeneratedRegex("^[a-z0-9_.-]{1,64}$")]
    private static partial Regex CodePatroon();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256();
}
