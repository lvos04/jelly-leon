using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// Het herstelverzoek (B03-056, F4.5.4). In v1 voert Jelly Leon nooit een herstel uit en roept hij MediaGuard hier nooit muterend aan:
/// het antwoord is altijd <c>handmatig_in_mediaguard</c> met een deeplink (BG-05, contract 1.3 §2.3), nooit een gesimuleerd succes.
/// </summary>
[Route("media/v1/mediaguard")]
public sealed class MediaGuardController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    /// <summary>Initializes a new instance of the <see cref="MediaGuardController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public MediaGuardController(IServiceProvider services)
    {
        _diensten = services;
    }

    /// <summary>Vraagt herstel van een bevinding aan (alleen beheerders): vastgelegd als handmatige handeling in MediaGuard.</summary>
    /// <returns>202 met de toestand, de deeplink en de MediaGuard-context.</returns>
    [HttpPost("request")]
    [JlRoute("mediaguard.request")]
    public IActionResult Verzoek()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var soort = lezer.Tekst("kind", true, 32);
        var itemTekst = lezer.Tekst("item_id", true, 64);
        var ids = lezer.Node("finding_ids", true) as JsonArray;
        lezer.Tekst("note", false, 500); // gecontroleerd en niet bewaard: een vrije notitie kan een titel of naam bevatten
        lezer.Klaar();
        if (soort != "quality_repair")
        {
            throw Fouten.Validatie(("kind", "enum", "Verwacht quality_repair."));
        }

        if (!Guid.TryParse(itemTekst, out var item) || item == Guid.Empty)
        {
            throw Fouten.Validatie(("item_id", "uuid", "Verwacht een item-ID."));
        }

        var bevindingen = ids is { Count: >= 1 and <= 10 } && ids.All(n => n is JsonValue w && w.TryGetValue<string>(out var s) && Guid.TryParse(s, out _))
            ? ids.Select(n => Guid.Parse(n!.GetValue<string>())).Distinct().ToList()
            : throw Fouten.Validatie(("finding_ids", "array", "Verwacht 1 tot 10 bevinding-ID's."));

        var mg = _diensten.GetRequiredService<MediaGuardClient>();
        var beeld = mg.Beeld;

        // F4.5.4: een bereikbare of eerder gemeten MediaGuard kan een noodstop hebben; zonder antwoord geen context, dus geen verzoek.
        // Zonder vervoer (v1-standaard of Hub weg) is er geen context: 503 dependency_unavailable met reason hub_not_linked, status ongewijzigd.
        if (!mg.HeeftVervoer)
        {
            throw Fouten.HubNietGekoppeld("mediaguard");
        }

        if (beeld.Status != MgStatus.Ok)
        {
            throw Fouten.AfhankelijkheidOnbeschikbaar("mediaguard");
        }

        if (beeld.Noodstop == true)
        {
            throw Fouten.Conflict("emergency_stop_active");
        }

        // Alleen bij een gemeten MediaGuard een koppelpoging; bij twijfel geen koppeling en geen actie (RK6).
        var uitkomst = beeld.Status == MgStatus.Ok
            ? MgKoppeling.Bepaal(_diensten.GetRequiredService<IMgKandidaten>().ZoekAsync(item, CancellationToken.None).GetAwaiter().GetResult())
            : null;
        var reden = uitkomst?.Reden == "ambiguous_mg_item" ? "ambiguous_mg_item" : "contract_not_allowed";

        var module = _diensten.GetRequiredService<QualityModule>();
        var nu = _diensten.GetRequiredService<TimeProvider>().GetUtcNow();
        var rij = module.MaakHerstelverzoek(item.ToString("N"), bevindingen, reden, nu);
        module.MeldGebeurtenis("media.quality_repair.requested", "quality_repair", (string)rij["request_id"]!, new JsonObject { ["request_ref"] = module.Opaak("quality_repair", (string)rij["request_id"]!), ["route_available"] = false, ["reason_code"] = reden });
        return new JlResult(202, new JsonObject
        {
            ["request_id"] = (string)rij["request_id"]!,
            ["state"] = QualityModule.StandHandmatig,
            ["route"] = new JsonObject { ["available"] = false, ["reason_code"] = reden },
            ["mediaguard_context"] = new JsonObject
            {
                ["mg_item"] = uitkomst?.Gekoppeld is { } g ? new JsonObject { ["id"] = g.Id, ["match"] = new JsonArray([.. g.Overeenkomsten.Select(o => (JsonNode)o)]) } : null,
                ["wanted_id"] = null,
                ["quarantine_id"] = null,
                ["emergency_stop"] = beeld.Noodstop,
                ["audio_verdict"] = null,
            },
            ["suggestion"] = new JsonObject
            {
                ["text_nl"] = "Open MediaGuard en beoordeel daar zelf of dit bestand hersteld of opnieuw gezocht moet worden.",
                ["handling"] = "mediaguard.manual_review",
                ["risk_hint"] = "R2",
                ["ai_may_propose"] = false,
                ["preselected"] = false,
            },
            ["deeplink"] = Deeplink(),
        });
    }

    private string? Deeplink() => MediaGuardAdres.Deeplink(_diensten.GetRequiredService<IModuleSwitches>().MediaGuardDeeplink);
}
