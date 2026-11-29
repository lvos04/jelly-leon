using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Evaluatieruns van F2 (B03-035, F2.5.4): hooguit één tegelijk en één per uur, uitgevoerd door de onderhoudsronde
/// zodra de planner licht werk toelaat. In <c>rec_eval_run</c> en in het event staan alleen aggregaten en een
/// gebruikersbucket; nooit een gebruiker of item.
/// </summary>
internal sealed partial class RecommendationsModule
{
    internal static readonly TimeSpan EvaluatieInterval = TimeSpan.FromHours(1);

    private readonly object _evaluatie = new();

    /// <summary>Plant een evaluatierun; 409 conflict (evaluation_running) of 429 binnen het uur na de vorige aanvraag.</summary>
    internal string VraagEvaluatie(string dataset, DateTimeOffset nu)
    {
        lock (_evaluatie)
        {
            return Db.Transactioneel(v =>
            {
                if (JlDatabase.Getal(v, "SELECT COUNT(*) FROM rec_eval_run WHERE staat IN ('queued', 'running')") > 0)
                {
                    throw Fouten.Conflict("evaluation_running");
                }

                if (JlDatabase.Scalar(v, "SELECT MAX(aangevraagd) FROM rec_eval_run") is long vorige
                    && nu.ToUnixTimeSeconds() - vorige < (long)EvaluatieInterval.TotalSeconds)
                {
                    throw Fouten.TeVeelVerzoeken((int)(vorige + (long)EvaluatieInterval.TotalSeconds - nu.ToUnixTimeSeconds()));
                }

                // Geen GUID: de Hub en de outbox laten alleen codes en ondoorzichtige ID's door.
                var id = "eval-" + Stempel(nu) + "-" + Guid.NewGuid().ToString("N")[..8];
                JlDatabase.Voer(v, "INSERT INTO rec_eval_run(id, dataset, aangevraagd, staat) VALUES($id, $d, $nu, 'queued')",
                    ("$id", id), ("$d", dataset), ("$nu", nu.ToUnixTimeSeconds()));
                return id;
            });
        }
    }

    /// <summary>De run die wacht (of na een herstart halverwege bleef), met de dataset.</summary>
    internal (string Id, string Dataset)? WachtendeEvaluatie() => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT id, dataset FROM rec_eval_run WHERE staat IN ('queued', 'running') ORDER BY aangevraagd LIMIT 1")
            .Select(r => ((string)r[0]!, (string)r[1]!)).Cast<(string, string)?>().FirstOrDefault());

    internal void EvaluatieStart(string id) => Db.Met(v => JlDatabase.Voer(v, "UPDATE rec_eval_run SET staat='running' WHERE id=$id", ("$id", id)));

    internal void EvaluatieMislukt(string id, DateTimeOffset nu) => Db.Met(v =>
        JlDatabase.Voer(v, "UPDATE rec_eval_run SET staat='failed', klaar=$nu WHERE id=$id", ("$id", id), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>Legt de aggregaten vast en meldt <c>media.recommender.evaluated</c>.</summary>
    internal void EvaluatieKlaar(string id, EvaluatieUitkomst uitkomst, DateTimeOffset nu)
    {
        var dataset = Db.Transactioneel(v =>
        {
            JlDatabase.Voer(v, "UPDATE rec_eval_run SET staat='done', klaar=$nu, gebruikers=$n, ndcg10=$a, recall10=$b, baseline_ndcg10=$c, claim=$cl WHERE id=$id",
                ("$id", id), ("$nu", nu.ToUnixTimeSeconds()), ("$n", uitkomst.Gebruikers), ("$a", Rond(uitkomst.Ndcg10)), ("$b", Rond(uitkomst.Recall10)),
                ("$c", Rond(uitkomst.PopNdcg10)), ("$cl", uitkomst.Claim));
            return (string)JlDatabase.Scalar(v, "SELECT dataset FROM rec_eval_run WHERE id=$id", ("$id", id))!;
        });
        Meld(EvaluatedEvent, new JsonObject
        {
            ["run_id"] = id, ["dataset"] = dataset, ["users_bucket"] = Bucket(uitkomst.Gebruikers), ["ndcg10"] = Rond(uitkomst.Ndcg10),
            ["recall10"] = Rond(uitkomst.Recall10), ["baseline_best_ndcg10"] = Rond(uitkomst.PopNdcg10), ["claim"] = uitkomst.Claim,
        });
    }

    /// <summary>
    /// De laatste afgeronde runs, nieuwste eerst. Voor de Hub: gebruikers onder 3 als <c>lt_3</c> en de run-ID ook als <c>id</c>.
    /// </summary>
    internal List<JsonObject> Evaluaties(int limiet, bool voorHub) => !Db.Bestaat ? [] : Db.Met(v => JlDatabase.Rijen(v,
        "SELECT id, dataset, klaar, ndcg10, recall10, baseline_ndcg10, gebruikers, claim FROM rec_eval_run WHERE staat='done' ORDER BY klaar DESC, id DESC LIMIT $n",
        ("$n", limiet)).Select(r =>
        {
            var gebruikers = Convert.ToInt64(r[6], CultureInfo.InvariantCulture);
            var run = new JsonObject
            {
                ["run_id"] = (string)r[0]!,
                ["dataset"] = (string)r[1]!,
                ["finished_at"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[2], CultureInfo.InvariantCulture))),
                ["ndcg10"] = Convert.ToDouble(r[3], CultureInfo.InvariantCulture),
                ["recall10"] = Convert.ToDouble(r[4], CultureInfo.InvariantCulture),
                ["baseline_best"] = new JsonObject { ["name"] = "pop", ["ndcg10"] = Convert.ToDouble(r[5], CultureInfo.InvariantCulture) },
                ["users"] = voorHub && gebruikers < 3 ? "lt_3" : gebruikers,
                ["claim"] = (string)r[7]!,
            };
            if (voorHub)
            {
                run["id"] = (string)r[0]!;
            }

            return run;
        }).ToList());

    internal static string Bucket(int gebruikers) => gebruikers < 3 ? "lt_3" : gebruikers <= 10 ? "3-10" : "gt_10";

    private static double Rond(double waarde) => Math.Round(waarde, 4);

    private static bool Fractie(JsonNode? n) => n is JsonValue w && w.TryGetValue<double>(out var d) && d is >= 0 and <= 1;

    // Een methode, geen veld: de volgorde van statische velden over partial-bestanden ligt niet vast.
    private static (string, bool, Func<JsonNode?, bool>)[] EvaluatieVelden() =>
    [
        ("run_id", true, Code), ("dataset", true, n => Is(n, "local_holdout")), ("users_bucket", true, n => Is(n, "lt_3", "3-10", "gt_10")),
        ("ndcg10", true, Fractie), ("recall10", true, Fractie), ("baseline_best_ndcg10", true, Fractie), ("claim", true, n => Is(n, "aantoonbaar_beter", "beter_dan_standaardinstelling", "functioneel_synthetisch", "niet_aangetoond")),
    ];
}
