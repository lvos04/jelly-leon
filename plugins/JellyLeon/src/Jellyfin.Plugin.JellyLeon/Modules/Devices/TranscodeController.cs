using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>E14–E18 van F5-S3 (B03-062): de hardwareversnelling-assistent. Alles behalve E14 alleen voor een persoonlijke beheerder.</summary>
[Route("media/v1/transcode")]
public sealed class TranscodeController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    /// <summary>Initializes a new instance of the <see cref="TranscodeController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public TranscodeController(IServiceProvider services)
    {
        _diensten = services;
    }

    private GpuAssistent Assistent => (GpuAssistent)_diensten.GetService(typeof(GpuAssistent))!;

    private TimeProvider Klok => (TimeProvider)_diensten.GetService(typeof(TimeProvider))!;

    /// <summary>E14: topologie, capaciteit per werkklasse met label, lanes, headroom en de MediaGuard-baan (alleen gelezen).</summary>
    /// <returns>De capabilities met de ETag van de bevestigde toewijzing.</returns>
    [HttpGet("capabilities")]
    [JlRoute("transcode.capabilities")]
    public IActionResult Capabilities()
    {
        var antwoord = Assistent.Capabilities(Klok.GetUtcNow());
        (_diensten.GetService(typeof(LanePlanner)) as LanePlanner)?.VulAan(antwoord);
        return JlResult.Ok(antwoord, Assistent.Etag());
    }

    /// <summary>E15: start de meting en het voorstel (202 met de taak).</summary>
    /// <returns>De taak-ID.</returns>
    [HttpPost("setup/plan")]
    [JlRoute("transcode.plan")]
    public IActionResult Plan()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var modus = lezer.Tekst("mode", true, 32);
        var meten = lezer.Bool("run_benchmarks", true);
        var mg = lezer.Tekst("mg_mode", false, 32) ?? "require_paused";
        if (modus is not null and not ("hardware" or "software_fallback"))
        {
            lezer.Fout("mode", "enum", "Kies hardware of software_fallback.");
        }

        if (mg is not ("require_paused" or "label_with_mg_load"))
        {
            lezer.Fout("mg_mode", "enum", "Kies require_paused of label_with_mg_load.");
        }

        lezer.Klaar();
        return new JlResult(202, new JsonObject { ["job_id"] = Assistent.StartPlan(modus!, meten!.Value, mg) });
    }

    /// <summary>De stand van de plantaak, met het voorstel als hij klaar is.</summary>
    /// <param name="jobId">De taak-ID uit E15.</param>
    /// <returns>De taak.</returns>
    [HttpGet("setup/plan/{jobId}")]
    [JlRoute("transcode.plan.get")]
    public IActionResult PlanLees([FromRoute] string jobId) => JlResult.Ok(Assistent.Plan(jobId) ?? throw Fouten.NietGevonden());

    /// <summary>E16: past het voorstel toe na D08, zonder lopende transcode, met back-up en teruglezen.</summary>
    /// <returns>De back-up-ID en het teruggelezen resultaat.</returns>
    [HttpPost("setup/apply")]
    [JlRoute("transcode.apply")]
    public IActionResult PasToe()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var id = lezer.Tekst("proposal_id", true, 64);
        var hash = lezer.Tekst("preview_hash", true, 64);
        lezer.Klaar();
        return JlResult.Ok(Assistent.PasToe(id!, hash!, Klok.GetUtcNow()));
    }

    /// <summary>E17: zet een back-up van <c>encoding.xml</c> terug.</summary>
    /// <returns>Of het bestand byte-gelijk is aan de back-up (zonder EncoderAppPathDisplay).</returns>
    [HttpPost("setup/revert")]
    [JlRoute("transcode.revert")]
    public IActionResult ZetTerug()
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var id = lezer.Tekst("backup_id", true, 64);
        lezer.Klaar();
        return JlResult.Ok(Assistent.ZetTerug(id!));
    }

    /// <summary>E18: de D08-testbevestiging van de beheerder (If-Match met de ETag van E14).</summary>
    /// <returns>De capabilities na de bevestiging.</returns>
    [HttpPut("lanes/mapping")]
    [JlRoute("transcode.mapping")]
    public IActionResult Toewijzing()
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var topologie = lezer.Tekst("topology", true, 32);
        var bevestig = lezer.Bool("confirm_d08", true);
        var invoer = new List<(string Slot, string Pad, string Rol)>();
        if (lezer.Node("nodes", true) is { } nodes)
        {
            if (nodes.GetValueKind() != JsonValueKind.Array || nodes.AsArray().Count > 8)
            {
                lezer.Fout("nodes", "type", "Verwacht een lijst van hooguit 8 nodes.");
            }
            else
            {
                foreach (var (node, i) in nodes.AsArray().Select((n, i) => (n, i)))
                {
                    var sub = new BodyLezer(node as JsonObject);
                    string? slot = null, pad = null, rol = null, id = null;
                    try
                    {
                        if (node is not JsonObject)
                        {
                            throw Fouten.Validatie(("nodes", "type", "Verwacht een object."));
                        }

                        id = sub.Tekst("node_id", true, 32);
                        slot = sub.Tekst("pci_slot", true, 32);
                        pad = sub.Tekst("render_node", true, 32);
                        rol = sub.Tekst("role", true, 16);
                        if (rol is not null && !GpuDetectie.Rollen.Contains(rol, StringComparer.Ordinal))
                        {
                            sub.Fout("role", "enum", "Kies uhd770_class, a310_class, other of disabled.");
                        }

                        if (id is not null && id != slot)
                        {
                            sub.Fout("node_id", "gelijk", "node_id is het PCI-slot.");
                        }

                        sub.Klaar();
                        invoer.Add((slot!, pad!, rol!));
                    }
                    catch (JlException)
                    {
                        lezer.Fout("nodes[" + i + "]", "ongeldig", "Verwacht node_id, pci_slot, render_node en role.");
                    }
                }

                if (invoer.Select(n => n.Slot).Distinct(StringComparer.Ordinal).Count() != invoer.Count)
                {
                    lezer.Fout("nodes", "dubbel", "Elk PCI-slot hooguit één keer.");
                }
            }
        }

        if (bevestig == false)
        {
            lezer.Fout("confirm_d08", "waar", "Bevestig de toewijzing met confirm_d08: true.");
        }

        if (topologie is not null and not ("two_gpu" or "a310_only" or "uhd770_only" or "single_other" or "none" or "unknown"))
        {
            lezer.Fout("topology", "enum", "Onbekende topologie.");
        }

        lezer.Klaar();
        var antwoord = Assistent.ZetToewijzing(topologie!, invoer, context.IfMatch!, Klok.GetUtcNow());
        return JlResult.Ok(antwoord, Assistent.Etag());
    }
}
