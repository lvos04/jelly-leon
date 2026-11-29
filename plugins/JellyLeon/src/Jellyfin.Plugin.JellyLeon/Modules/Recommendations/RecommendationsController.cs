using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Routes van F2 voor eigen opslag (B03-033). Export, kopieën wissen en "Verwijderen voorbereiden" blijven beschikbaar
/// na het uitzetten; de gebruikersroute geeft dan 404 (ADR-0030, besluit Z-19).
/// </summary>
[Route("media/v1/recommendations")]
public sealed class RecommendationsController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    private RecommendationsModule Module => Dienst<RecommendationsModule>();
    private TimeProvider Klok => Dienst<TimeProvider>();
    private JlContext Context => JlContext.Van(HttpContext);

    /// <summary>Initializes a new instance of the <see cref="RecommendationsController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public RecommendationsController(IServiceProvider services)
    {
        _diensten = services;
    }

    /// <summary>Status van de module (alleen aantallen).</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("recommendations.status")]
    public IActionResult Status()
    {
        Dienst<ProviderOrderService>().Ververs();
        return JlResult.Ok(Module.Statusobject(Klok.GetUtcNow(), voorHub: false));
    }

    /// <summary>Vraagt een herberekening aan; de onderhoudsronde voert haar uit zodra de planner licht werk toelaat.</summary>
    /// <returns>202 met de taak.</returns>
    [HttpPost("rebuild")]
    [JlRoute("recommendations.rebuild")]
    public IActionResult Herbereken()
    {
        var taak = Module.VraagHerberekening();
        Dienst<AanbevelingsOnderhoud>().Wek();
        return new JlResult(202, new JsonObject { ["job_id"] = Guid.ParseExact(taak, "N").ToString("D"), ["state"] = "queued" });
    }

    /// <summary>Zet de bewaarde Similar-volgorde van één bibliotheek terug (ongedaan maken van "Zet bovenaan").</summary>
    /// <returns>De herstelde en openstaande typen.</returns>
    [HttpPost("admin/provider-order/restore")]
    [JlRoute("recommendations.provider_order.restore")]
    public IActionResult ProviderHerstel()
    {
        var lezer = new BodyLezer(Context.Body);
        var bibliotheek = lezer.Tekst("library_id", true, 64);
        if (bibliotheek is not null && !Guid.TryParse(bibliotheek, out _))
        {
            lezer.Fout("library_id", "invalid", "Geen geldige bibliotheek-ID.");
        }

        lezer.Klaar();
        return JlResult.Ok(Dienst<ProviderOrderService>().HerstelBibliotheek(Guid.Parse(bibliotheek!)));
    }

    /// <summary>De instellingen van de module, met ETag.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("settings")]
    [JlRoute("recommendations.settings.get")]
    public IActionResult Instellingen() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de instellingen (If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("settings")]
    [JlRoute("recommendations.settings.put")]
    public IActionResult InstellingenZet() => ModuleRoutes.SchrijfInstellingen(Module, Context);

    /// <summary>Exporteert de eigen tabellen met gepseudonimiseerde accountverwijzingen.</summary>
    /// <returns>De opgeslagen JSON met de SHA-256 als ETag.</returns>
    [HttpGet("export")]
    [JlRoute("recommendations.export")]
    public IActionResult Export() => ModuleRoutes.Export(Module, HttpContext, Klok);

    /// <summary>Toont of wist de rijen van deze module na verificatie van de beheerexport.</summary>
    /// <returns>Het aantal rijen per tabel en of de wijziging is toegepast.</returns>
    [HttpPost("data/purge")]
    [JlRoute("recommendations.purge")]
    public IActionResult Wis() => ModuleRoutes.Wis(Module, HttpContext, Klok);

    /// <summary>"Vergeet mijn aanbevelingsgegevens": wist alleen de eigen F2-rijen en de cache van de aanvrager.</summary>
    /// <returns>Het aantal gewiste rijen per tabel.</returns>
    [HttpPost("me/forget")]
    [JlRoute("recommendations.forget")]
    public IActionResult Vergeet()
    {
        var lezer = new BodyLezer(Context.Body);
        if (lezer.Tekst("confirm", true, 8) is { } bevestiging && bevestiging != "WIS")
        {
            lezer.Fout("confirm", "bevestiging", "Typ WIS om te bevestigen.");
        }

        lezer.Klaar();
        var gebruiker = Context.Sessie!.GebruikerId!.Value;
        var gewist = Module.Vergeet(gebruiker);
        // Ook de bewaarde antwoorden van eerdere verzoeken: een herhaling geeft dan geen gewiste feedback terug.
        Dienst<Core.Privacy.PrivacyService>().WisHerhalingen(gebruiker);
        return JlResult.Ok(new JsonObject
        {
            ["deleted"] = new JsonObject
            {
                ["feedback"] = gewist.GetValueOrDefault("rec_feedback"),
                ["onboarding"] = gewist.GetValueOrDefault("rec_onboarding"),
                ["settings"] = gewist.GetValueOrDefault("rec_user_settings"),
                ["interactions"] = gewist.GetValueOrDefault("rec_interaction"),
                ["household"] = gewist.GetValueOrDefault("rec_household"),
                ["cache_entries"] = gewist.GetValueOrDefault("antwoordcache"),
            },
            // Kijkgeschiedenis, favorieten en Likes van Jellyfin zelf blijven altijd staan.
            ["jellyfin_history_untouched"] = true,
            // Een pre-migratiekopie of export verdwijnt uiterlijk na de bewaartermijn van 30 dagen (of via copies/purge).
            ["copies_expire_before"] = Core.Outbox.Outbox.Iso(Klok.GetUtcNow() + RecommendationsModule.Bewaartermijn),
        });
    }

    /// <summary>Maakt een consistente databasekopie zonder interactierijen in <c>backups/</c>.</summary>
    /// <returns>Het manifest met sha256 en aantallen.</returns>
    [HttpPost("admin/backup")]
    [JlRoute("recommendations.backup")]
    public IActionResult Kopie() => JlResult.Ok(Module.MaakExport(Klok.GetUtcNow()));

    /// <summary>"Alle kopieën nu wissen": pre-migratiekopieën en exports van F2.</summary>
    /// <returns>Het aantal gewiste kopieën en exports.</returns>
    [HttpPost("admin/copies/purge")]
    [JlRoute("recommendations.copies.purge")]
    public IActionResult KopieenWissen() => JlResult.Ok(Module.RuimOp(Klok.GetUtcNow(), alles: true));

    /// <summary>Plant een offline-evaluatie op de eigen kijkhistorie (alleen met toestemming; kinderen en opt-out doen nooit mee).</summary>
    /// <returns>202 met de run-ID.</returns>
    [HttpPost("evaluate")]
    [JlRoute("recommendations.evaluate")]
    public IActionResult Evalueer()
    {
        var lezer = new BodyLezer(Context.Body);
        if (lezer.Tekst("dataset", true, 32) is { } dataset && dataset != "local_holdout")
        {
            lezer.Fout("dataset", "niet_beschikbaar", "In de plugin kan alleen local_holdout; d_syn en d_ml draaien in het harnas.");
        }

        lezer.Klaar();
        if (!Dienst<Func<Configuration.EvaluationOptions>>()().LocalHistoryConsent)
        {
            throw Fouten.Verboden("local_history_consent_required");
        }

        var run = Module.VraagEvaluatie("local_holdout", Klok.GetUtcNow());
        Dienst<AanbevelingsOnderhoud>().Wek();
        return new JlResult(202, new JsonObject { ["run_id"] = run });
    }

    /// <summary>Maakt een export van de eigen F2-gegevens (nooit interacties of huishoudsignalen).</summary>
    /// <returns>202 met de export-ID.</returns>
    [HttpPost("export")]
    [JlRoute("recommendations.export.create")]
    public IActionResult ExportMaken()
    {
        var lezer = new BodyLezer(Context.Body);
        if (lezer.Bool("include_interactions", false) == true)
        {
            lezer.Fout("include_interactions", "niet_toegestaan", "Interacties en huishoudsignalen komen nooit in een export.");
        }

        lezer.Klaar();
        var manifest = Module.MaakExport(Klok.GetUtcNow());
        return new JlResult(202, new JsonObject { ["export_id"] = Path.GetFileNameWithoutExtension((string)manifest["file"]!) });
    }

    /// <summary>De eigen exports met grootte, sha256 en vervaldatum.</summary>
    /// <returns>De lijst, nieuwste eerst.</returns>
    [HttpGet("exports")]
    [JlRoute("recommendations.exports")]
    public IActionResult Exports() => JlResult.Ok(Module.ExportLijst());

    /// <summary>Wist wezen na een export van hoogstens 24 uur oud (409 export_required of orphan_surge_frozen).</summary>
    /// <returns>Het aantal gewiste rijen.</returns>
    [HttpPost("admin/orphans/cleanup")]
    [JlRoute("recommendations.orphans.cleanup")]
    public IActionResult WezenOpruimen()
    {
        var lezer = new BodyLezer(Context.Body);
        var export = lezer.Tekst("export_id", true, 64);
        lezer.Klaar();
        return JlResult.Ok(new JsonObject { ["deleted"] = Module.RuimWezenOp(export!, Klok.GetUtcNow()) });
    }

    /// <summary>Bevestigt na een orphan_surge dat de vermiste titels echt weg zijn.</summary>
    /// <returns>De nieuwe stand.</returns>
    [HttpPost("admin/orphans/confirm")]
    [JlRoute("recommendations.orphans.confirm")]
    public IActionResult WezenBevestigen()
    {
        Module.BevestigWezen();
        return JlResult.Ok(new JsonObject { ["confirmed"] = true });
    }

    /// <summary>Zet "Jelly Leon" bovenaan de Similar-volgorde van één bibliotheek (expliciete beheerdersklik).</summary>
    /// <returns>De teruggelezen volgorde.</returns>
    [HttpPost("admin/provider-order")]
    [JlRoute("recommendations.provider_order")]
    public IActionResult ProviderBovenaan()
    {
        var lezer = new BodyLezer(Context.Body);
        var bibliotheek = lezer.Tekst("library_id", true, 64);
        var type = lezer.Tekst("type", true, 16);
        if (bibliotheek is not null && !Guid.TryParse(bibliotheek, out _))
        {
            lezer.Fout("library_id", "invalid", "Geen geldige bibliotheek-ID.");
        }

        lezer.Klaar();
        return JlResult.Ok(Dienst<ProviderOrderService>().ZetBovenaan(Guid.Parse(bibliotheek!), type!));
    }

    /// <summary>"Verwijderen voorbereiden": zet de providervolgorde terug en maakt een export.</summary>
    /// <returns>Herstelde en openstaande bibliotheken plus het exportmanifest.</returns>
    [HttpPost("admin/uninstall-prepare")]
    [JlRoute("recommendations.prepare_removal")]
    public IActionResult VerwijderenVoorbereiden() => JlResult.Ok(Dienst<ProviderOrderService>().VerwijderenVoorbereiden());

    private T Dienst<T>() => (T)(_diensten.GetService(typeof(T)) ?? throw Fouten.NietBeschikbaar(typeof(T).Name));
}
