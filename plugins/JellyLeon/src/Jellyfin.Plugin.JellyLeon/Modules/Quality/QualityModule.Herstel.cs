using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// Herstelverzoeken (S-G3-15, B03-056, F4.5.4 en Q11). In v1 voert Jelly Leon nooit een herstel uit en simuleert hij er geen: elk verzoek
/// krijgt de status <c>handmatig_in_mediaguard</c> met een deeplink; de beheerder doet de handeling zelf in MediaGuard (BG-05, contract 1.3 §2.3).
/// </summary>
internal sealed partial class QualityModule
{
    /// <summary>Hoeveel verzoeken per dag (F4.5.4: 429 rate_limited).</summary>
    public const int HerstelPerDag = 5;

    public const string StandHandmatig = "handmatig_in_mediaguard";

    /// <summary>Alleen een geverifieerde of bevestigde (of heropende) bevinding mag een herstelverzoek krijgen.</summary>
    private static readonly string[] _herstelbaar = ["geverifieerd", "bevestigd", "heropend"];

    public static readonly string[] HerstelStanden = [StandHandmatig, "bij_mediaguard", "vervangen", "readback_ok", "readback_mislukt"];

    /// <summary>Legt een herstelverzoek vast en zet de bevindingen op <c>herstel_aangevraagd</c>; 409 <c>finding_not_verified</c> als er één niet geverifieerd is.</summary>
    public JsonObject MaakHerstelverzoek(string item, IReadOnlyList<Guid> bevindingen, string reden, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var tijd = nu.ToUnixTimeSeconds();
        var recent = JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_herstel WHERE gemaakt > $g", ("$g", tijd - 86400));
        if (recent >= HerstelPerDag)
        {
            var oudste = Convert.ToInt64(JlDatabase.Scalar(v, "SELECT MIN(gemaakt) FROM qc_herstel WHERE gemaakt > $g", ("$g", tijd - 86400)), CultureInfo.InvariantCulture);
            throw Fouten.TeVeelVerzoeken((int)Math.Max(1, oudste + 86400 - tijd));
        }

        foreach (var id in bevindingen)
        {
            var rij = JlDatabase.Rijen(v, "SELECT item_id, status FROM qc_findings WHERE finding_id = $f", ("$f", id.ToString())).FirstOrDefault();
            if (rij is null || (string)rij[0]! != item)
            {
                throw Fouten.Validatie(("finding_ids", "unknown", "Een bevinding bestaat niet of hoort niet bij dit item."));
            }

            if (!_herstelbaar.Contains((string)rij[1]!, StringComparer.Ordinal))
            {
                throw Fouten.Conflict("finding_not_verified");
            }
        }

        var verzoek = Guid.NewGuid().ToString("D");
        JlDatabase.Voer(
            v,
            "INSERT INTO qc_herstel(request_id, item_id, finding_ids, state, reason_code, gemaakt, bijgewerkt) VALUES($r, $i, $f, $s, $c, $nu, $nu)",
            ("$r", verzoek), ("$i", item), ("$f", new JsonArray([.. bevindingen.Select(b => (JsonNode)b.ToString("D"))]).ToJsonString()), ("$s", StandHandmatig), ("$c", reden), ("$nu", tijd));
        foreach (var id in bevindingen)
        {
            JlDatabase.Voer(v, "UPDATE qc_findings SET status = 'herstel_aangevraagd', bijgewerkt = $nu WHERE finding_id = $f", ("$nu", tijd), ("$f", id.ToString()));
        }

        return JlDatabase.Rijen(v, "SELECT id, request_id, item_id, finding_ids, state, reason_code, gemaakt, bijgewerkt FROM qc_herstel WHERE request_id = $r", ("$r", verzoek)).Select(HerstelJson).First();
    });

    /// <summary>Een pagina herstelverzoeken (Q11), oudste eerst; <paramref name="na"/> is het ID van de vorige pagina.</summary>
    public (JsonArray Items, string? Volgende) HerstelLijst(string? stand, long na, int limiet) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(
            v,
            "SELECT id, request_id, item_id, finding_ids, state, reason_code, gemaakt, bijgewerkt FROM qc_herstel WHERE id > $na AND ($s IS NULL OR state = $s) ORDER BY id LIMIT $l",
            ("$na", na), ("$s", stand), ("$l", limiet + 1));
        var pagina = rijen.Take(limiet).ToList();
        return (new JsonArray([.. pagina.Select(r => (JsonNode)HerstelJson(r))]), rijen.Count > limiet ? Convert.ToInt64(pagina[^1][0], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) : null);
    });

    private static JsonObject HerstelJson(object?[] r) => new()
    {
        ["request_id"] = (string)r[1]!,
        ["kind"] = "quality_repair",
        ["item_id"] = (string)r[2]!,
        ["finding_ids"] = JsonNode.Parse((string)r[3]!),
        ["state"] = (string)r[4]!,
        ["route"] = new JsonObject { ["available"] = false, ["reason_code"] = (string)r[5]! },
        ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[6], CultureInfo.InvariantCulture))),
        ["updated_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[7], CultureInfo.InvariantCulture))),
    };
}
