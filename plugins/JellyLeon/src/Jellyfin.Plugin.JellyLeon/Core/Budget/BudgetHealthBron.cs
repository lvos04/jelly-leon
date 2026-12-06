using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;

namespace Jellyfin.Plugin.JellyLeon.Core.Budget;

/// <summary>
/// Health-check <c>gpu.lanes</c> (plan F5.5.5, met de topologie): de uitkomst van de ene budgetbeslisser, alleen aantallen
/// en vaste woorden. Zolang geen actieve module batchwerk heeft is een onbekende bezetting geen probleem; anders eerlijk
/// <c>unknown</c>.
/// </summary>
internal sealed class BudgetHealthBron(BudgetBeslisser budget, MediaGuardClient mediaGuard, ModuleRegistry modules) : IHealthBron
{
    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        var opDeNas = PlannerRegels.OpDeNas(Environment.GetEnvironmentVariable);
        var status = budget.Status(mediaGuard.Beeld, nu, opDeNas);
        var nodig = modules.Actief.Any(m => m.JobTypes.Count > 0);
        var onbekend = status["topologie"]!.GetValue<string>() == "onbekend" || status["live"] is null;
        var reserveringen = status["reserveringen"]!.AsObject().Sum(r => r.Value!.GetValue<int>());
        // G7: MediaGuard op een node die Jelly Leon niet als MediaGuard-node kent is altijd degraded, ook zonder batchwerk.
        var conflict = status["conflict"]!.GetValue<string>() == "conflict";
        yield return ConnectorService.Check("gpu.lanes", conflict ? "degraded" : nodig && onbekend ? "unknown" : "healthy", nu, new JsonObject
        {
            ["nodig"] = nodig,
            ["topologie"] = status["topologie"]!.DeepClone(),
            ["batch_node"] = status["batch_node"]!.DeepClone(),
            ["reden"] = status["reden"]!.DeepClone(),
            ["live_hardware"] = status["live"]?["hardware"]?.DeepClone(),
            ["live_software"] = status["live"]?["software"]?.DeepClone(),
            ["reserveringen"] = reserveringen,
            ["koppeling"] = status["koppeling"]!.DeepClone(),
            ["conflict"] = status["conflict"]!.DeepClone(),
            ["verzadigd"] = status["verzadigd"]!.DeepClone(),
        });
    }
}
