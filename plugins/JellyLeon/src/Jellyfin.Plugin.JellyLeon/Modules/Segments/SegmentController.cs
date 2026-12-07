using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>Segmenten lezen, publiceren, exporteren en beheren via de gemeenschappelijke verzoekfilters.</summary>
[Route("media/v1/segments")]
public sealed partial class SegmentController(IServiceProvider diensten) : ControllerBase
{
    private SegmentsModule Module => diensten.GetRequiredService<SegmentsModule>();
    private SegmentDienst Dienst => diensten.GetRequiredService<SegmentDienst>();
    private SegmentBibliotheek Bron => diensten.GetRequiredService<SegmentBibliotheek>();
    private JlContext Context => JlContext.Van(HttpContext);
    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>Leest na de item-ACL de gepubliceerde set of de kandidaatset.</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>De set en haar ETag.</returns>
    [HttpGet("{itemId}")]
    [JlRoute("segments.item")]
    public IActionResult Item([FromRoute] string itemId)
    {
        if (!Guid.TryParse(itemId, out var id) || Context.Sessie?.GebruikerId is not Guid gebruiker)
        {
            throw Fouten.NietGevonden();
        }

        var video = Bron.Zichtbaar(id, gebruiker);
        var view = Request.Query["view"].FirstOrDefault() ?? "published";
        if (view is not ("candidate" or "published"))
        {
            throw Fouten.Validatie(("view", "invalid_view", "Gebruik published of candidate."));
        }

        if (view == "candidate")
        {
            Redacteur();
        }

        var antwoord = Weergave(id, video, view == "candidate", out var etag);
        return JlResult.Ok(antwoord, etag);
    }

    /// <summary>De segmentweergave van één zichtbaar item; de kandidaatweergave draagt de ETag van het segmentobject (If-Match van routes 2 en 3).</summary>
    private JsonObject Weergave(Guid id, MediaBrowser.Controller.Entities.Video video, bool kandidaat, out string etag)
    {
        var view = kandidaat ? "candidate" : "published";
        var item = Module.Vind(id);
        var vrij = Module.Gepubliceerd(id);
        var modus = item is not null ? Module.Modus(item.Bibliotheek, item.Serie) : Bron.Bibliotheken(video)
            .Select(b => Module.Modus(b, SegmentBibliotheek.SerieVan(video))).FirstOrDefault(m => m != "disabled") ?? "disabled";
        var duur = SegmentBibliotheek.DuurVanItem(video);
        var actueel = item is not null && !item.Wees && !item.Heruitlijnen && Bron.Past(video, item);
        var vakken = kandidaat && item is not null ? item.Kandidaten.Where(s => s.Einde <= duur).ToArray() : actueel ? vrij : [];
        var antwoord = new JsonObject
        {
            ["item_id"] = id, ["media_source_id"] = id, ["duration_s"] = (decimal)duur / TimeSpan.TicksPerSecond,
            ["view"] = view, ["publication"] = modus, ["analysis_state"] = item is null ? "pending" : actueel ? "ok" : "realign_needed",
            ["segments"] = new JsonArray(vakken.Select(s => (JsonNode)Toon(id, s, actueel && vrij.Contains(s)))
                .Concat(kandidaat ? Module.Voorstellen(id).Where(s => s.Einde <= duur).Select(s => (JsonNode)Toon(id, s, false, "review")) : []).ToArray()),
            ["protected"] = new JsonArray(kandidaat ? (item?.Beschermd ?? []).Select(b => (JsonNode)new JsonObject { ["start_ticks"] = b[0], ["end_ticks"] = b[1] }).ToArray() : []),
        };
        if (kandidaat)
        {
            // Terugkerende fragmenten zonder type (nog geen label van een editor): intern, nooit gepubliceerd.
            var gelabeld = item is { Terugkerend.Length: > 0 } ? Module.Families(item.Serie).Where(f => f.Label is not null).Select(f => f.FamilieId).ToHashSet() : [];
            antwoord["recurring_unclassified"] = new JsonArray((item?.Terugkerend ?? []).Where(f => !gelabeld.Contains(f.Familie))
                .Select(f => (JsonNode)new JsonObject { ["family_id"] = f.Familie, ["start_ticks"] = f.Start, ["end_ticks"] = f.Einde }).ToArray());
            antwoord["evidence"] = new JsonObject { ["chapters"] = new JsonArray(vakken.Where(v => v.Bron == "chapter").Select(v => (JsonNode?)v.Start).ToArray()) };
        }

        etag = kandidaat && item is not null ? SegmentsModule.ItemEtag(item) : "\"" + SegmentGegevens.Hash(antwoord.ToJsonString()) + "\"";
        antwoord["etag"] = etag;
        return antwoord;
    }

    /// <summary>Lijst de families van terugkerende fragmenten van één serie (alleen redacteuren).</summary>
    /// <returns>De families met rol, label en leden.</returns>
    [HttpGet("families")]
    [JlRoute("segments.families")]
    public IActionResult Families()
    {
        var gebruiker = Redacteur();
        if (!Guid.TryParse(Request.Query["series_id"].FirstOrDefault(), out var serie) || serie == Guid.Empty)
        {
            throw Fouten.Validatie(("series_id", "uuid", "Verwacht een serie-ID."));
        }

        var families = Module.Families(serie).Where(f => f.Leden.Any(l => Bron.Mag(l.ItemId, gebruiker))).ToArray();
        return JlResult.Ok(new JsonObject { ["families"] = new JsonArray(families.Select(f => (JsonNode)ToonFamilie(f)).ToArray()) });
    }

    /// <summary>Kiest het type van een familie; het effect geldt voor alle leden, ook in nieuwe afleveringen.</summary>
    /// <param name="familyId">De stabiele familie-ID.</param>
    /// <returns>De bijgewerkte familie en haar ETag.</returns>
    [HttpPut("families/{familyId}")]
    [JlRoute("segments.family.put")]
    public IActionResult FamilieLabel([FromRoute] string familyId)
    {
        var gebruiker = Redacteur();
        var lezer = new BodyLezer(Context.Body);
        var label = lezer.Tekst("label", true, 16);
        lezer.Klaar();
        var bestaand = familyId.Length == 32 ? Module.Families().FirstOrDefault(f => f.FamilieId == familyId) : null;
        if (bestaand is null || !bestaand.Leden.Any(l => Bron.Mag(l.ItemId, gebruiker)))
        {
            throw Fouten.NietGevonden();
        }

        var (familie, geraakt) = Module.ZetLabel(familyId, label!, Context.IfMatch!, Context.Wie.Id, Nu);
        var antwoord = ToonFamilie(familie);
        antwoord["affected_items"] = geraakt;
        return JlResult.Ok(antwoord, familie.Etag);
    }

    private Guid Redacteur()
    {
        if (Context.Sessie?.GebruikerId is not Guid gebruiker)
        {
            throw Fouten.NietGevonden();
        }

        // BG-33a: een kinderprofiel is nooit redacteur, ook niet op de lijst; de beheerdersvlag van een kind telt niet.
        if (Context.Sessie.IsKid || !(Context.Sessie.IsBeheerder || diensten.GetRequiredService<IModuleSwitches>().IsSegmentEditor(gebruiker)))
        {
            throw Fouten.Verboden("not_editor");
        }

        return gebruiker;
    }

    private static JsonObject ToonFamilie(Familie f) => new()
    {
        ["family_id"] = f.FamilieId, ["series_id"] = f.Serie, ["role"] = f.Rol, ["label"] = f.Label, ["effective"] = f.Effectief,
        ["members"] = new JsonArray(f.Leden.Select(l => (JsonNode)new JsonObject { ["item_id"] = l.ItemId, ["start_ticks"] = l.Start, ["end_ticks"] = l.Einde }).ToArray()),
        ["etag"] = f.Etag,
    };

    /// <summary>Toont of bevestigt een gerichte wijziging van publicatiestand.</summary>
    /// <returns>De aantallen en, bij een voorbeeld, de bevestigingshash.</returns>
    [HttpPut("publication")]
    [JlRoute("segments.publication")]
    public async Task<IActionResult> Publicatie()
    {
        var lezer = new BodyLezer(Context.Body);
        var bib = LeesId(lezer, "library_id", true);
        var serie = LeesId(lezer, "series_id", false);
        var modus = lezer.Tekst("mode", true, 12);
        if (modus is not ("disabled" or "shadow" or "published"))
        {
            lezer.Fout("mode", "invalid_mode", "Gebruik disabled, shadow of published.");
        }

        var reden = lezer.Tekst("override_reason", false, 500)?.Trim();
        var voorbeeld = lezer.Bool("dry_run", true);
        var hash = lezer.Tekst("preview_hash", voorbeeld == false, 64);
        lezer.Klaar();
        return JlResult.Ok(await Dienst.Publiceer(bib!.Value, serie, modus!, reden, voorbeeld!.Value, hash, Context.Wie.Id, HttpContext.RequestAborted).ConfigureAwait(false));
    }

    /// <summary>Geeft de publicatiestanden, mountcontrole en wezenstatus.</summary>
    /// <returns>De actuele status.</returns>
    [HttpGet("status")]
    [JlRoute("segments.status")]
    public IActionResult Status() => JlResult.Ok(Dienst.Status());

    /// <summary>Vraagt een heranalyse aan; de planner bepaalt wanneer ze draait. <c>rederive</c> raakt nooit menselijk werk.</summary>
    /// <returns>202 met de taak-ID en het aantal items in het bereik.</returns>
    [HttpPost("analyze")]
    [JlRoute("segments.analyze")]
    public IActionResult Analyseer()
    {
        var lezer = new BodyLezer(Context.Body);
        var scope = lezer.Node("scope", true);
        var modus = lezer.Tekst("mode", true, 16);
        string? soort = null;
        Guid? id = null;
        if (scope is JsonObject s && s.Count == 2 && s["kind"] is JsonValue k && k.TryGetValue<string>(out var kind) && s["id"] is JsonValue i && i.TryGetValue<string>(out var tekst))
        {
            soort = kind is "item" or "season" or "series" or "library" ? kind : null;
            id = Guid.TryParse(tekst, out var g) && g != Guid.Empty ? g : null;
        }

        if (scope is not null && (soort is null || id is null))
        {
            lezer.Fout("scope", "invalid_scope", "Verwacht {kind: item|season|series|library, id: uuid}.");
        }

        if (modus is not null and not ("incremental" or "rederive"))
        {
            lezer.Fout("mode", "invalid_mode", "Gebruik incremental of rederive.");
        }

        lezer.Klaar();
        if (!Dienst.Draait || diensten.GetService<Core.Planner.BatchPlanner>() is null)
        {
            throw Fouten.AfhankelijkheidOnbeschikbaar("worker");
        }

        var (taak, aantal) = Module.VraagAnalyse(Bron.Bereik(soort!, id!.Value), modus!, Nu);
        Dienst.PlanControle();
        return new JlResult(202, new JsonObject { ["job_id"] = taak, ["queued_items"] = aantal });
    }

    /// <summary>De stand van een heranalysetaak.</summary>
    /// <param name="jobId">De taak.</param>
    /// <returns>Stand, pauzereden, voortgang en foutcodes.</returns>
    [HttpGet("jobs/{jobId}")]
    [JlRoute("segments.job")]
    public IActionResult Taak([FromRoute] string jobId)
    {
        var taak = Guid.TryParse(jobId, out var id) ? Module.Taak(id) : null;
        return taak is null ? throw Fouten.NietGevonden() : JlResult.Ok(new JsonObject
        {
            ["job_id"] = taak.Id, ["state"] = taak.Stand, ["mode"] = taak.Modus, ["paused_reason"] = taak.Reden,
            ["progress"] = new JsonObject { ["done"] = taak.Klaar, ["total"] = taak.Totaal },
            ["errors"] = new JsonArray(taak.Fouten.Select(f => (JsonNode)f).ToArray()),
        });
    }

    /// <summary>Doorlopende kwaliteitscijfers per segmenttype.</summary>
    /// <returns>Aantallen per type en de toegepaste post-credit-marges.</returns>
    [HttpGet("quality")]
    [JlRoute("segments.quality")]
    public IActionResult Kwaliteit()
    {
        DateTimeOffset? sinds = null;
        if (Request.Query.TryGetValue("since", out var waarde))
        {
            sinds = DateTimeOffset.TryParse(waarde.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t)
                ? t : throw Fouten.Validatie(("since", "date_time", "Verwacht een ISO-8601-tijd."));
        }

        return JlResult.Ok(Module.Kwaliteit(BibliotheekFilter(), sinds));
    }

    /// <summary>Maakt een getypeerde export zonder accountgegevens.</summary>
    /// <returns>Een herstelbundel.</returns>
    [HttpGet("export")]
    [JlRoute("segments.export")]
    public IActionResult Export() => JlResult.Ok(Module.Exporteer(BibliotheekFilter(), Nu));

    /// <summary>Controleert de inhoud en onthoudt een voorbeeld gedurende vijftien minuten.</summary>
    /// <returns>De hash, aantallen en conflicterende items.</returns>
    [HttpPost("import/preview")]
    [JlRoute("segments.import.preview")]
    public IActionResult ImportVoorbeeld() => JlResult.Ok(Module.OnthoudImport(Context.Body!, Context.Wie.Id, Nu));

    /// <summary>Past de vooraf gecontroleerde import als één transactie toe.</summary>
    /// <returns>Het aantal toegevoegde items.</returns>
    [HttpPost("import/apply")]
    [JlRoute("segments.import.apply")]
    public IActionResult Import()
    {
        var lezer = new BodyLezer(Context.Body);
        var hash = lezer.Tekst("preview_hash", true, 64);
        lezer.Klaar();
        return JlResult.Ok(Module.PasImportToe(hash!, Context.Wie.Id, Nu));
    }

    /// <summary>Telt de wezen binnen de gekozen bibliotheek.</summary>
    /// <returns>Aantallen en de stand van de stroomonderbreker.</returns>
    [HttpGet("orphans")]
    [JlRoute("segments.orphans")]
    public IActionResult Wezen() => JlResult.Ok(Module.Wezen(BibliotheekFilter()));

    /// <summary>Toont of bevestigt het opruimen van geëxporteerde wezen.</summary>
    /// <returns>Het aantal betrokken items.</returns>
    [HttpPost("orphans/cleanup")]
    [JlRoute("segments.orphans.cleanup")]
    public IActionResult Opruimen()
    {
        var lezer = new BodyLezer(Context.Body);
        var id = LeesId(lezer, "export_id", true);
        var voorbeeld = lezer.Bool("dry_run", true);
        var hash = lezer.Tekst("preview_hash", voorbeeld == false, 64);
        lezer.Klaar();
        return JlResult.Ok(Module.RuimWezen(id!.Value, voorbeeld!.Value, hash, Context.Wie.Id, Nu));
    }

    /// <summary>Legt de beheerdersreden vast en geeft het wezenbeheer vrij.</summary>
    /// <returns>De nieuwe stand.</returns>
    [HttpPost("orphans/unfreeze")]
    [JlRoute("segments.orphans.unfreeze")]
    public IActionResult Ontdooi()
    {
        var lezer = new BodyLezer(Context.Body);
        var reden = lezer.Tekst("reason", true, 500);
        if (string.IsNullOrWhiteSpace(reden))
        {
            lezer.Fout("reason", "required", "Geef een reden op.");
        }

        lezer.Klaar();
        Module.Ontdooi(reden!, Context.Wie.Id, Nu);
        Dienst.PlanControle();
        return JlResult.Ok(new JsonObject { ["frozen"] = false });
    }

    /// <summary>De instelling OutroEofGuardSeconds (F6.7): hoeveel seconden een Outro minstens vóór het einde van het bestand eindigt.</summary>
    /// <returns>De waarde in seconden (0 tot 5, standaard 1,0).</returns>
    [HttpGet("settings")]
    [JlRoute("segments.settings.get")]
    public IActionResult Instellingen() => JlResult.Ok(new JsonObject { ["outro_eof_guard_seconds"] = diensten.GetRequiredService<IModuleSwitches>().OutroEofGuard });

    /// <summary>Zet OutroEofGuardSeconds (0 tot 5); een waarde buiten het bereik is een validatiefout.</summary>
    /// <returns>De opgeslagen waarde.</returns>
    [HttpPut("settings")]
    [JlRoute("segments.settings.put")]
    public IActionResult ZetInstellingen()
    {
        var lezer = new BodyLezer(Context.Body);
        var node = lezer.Node("outro_eof_guard_seconds", true);
        double? seconden = node is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) && d >= 0 && d <= 5 ? d : null;
        if (node is not null && seconden is null)
        {
            lezer.Fout("outro_eof_guard_seconds", "range", "Verwacht een getal van 0 tot 5.");
        }

        lezer.Klaar();
        var schakelaars = diensten.GetRequiredService<IModuleSwitches>();
        schakelaars.ZetOutroEofGuard(seconden!.Value);
        return JlResult.Ok(new JsonObject { ["outro_eof_guard_seconds"] = schakelaars.OutroEofGuard });
    }

    private static Guid? LeesId(BodyLezer lezer, string veld, bool verplicht)
    {
        var tekst = lezer.Tekst(veld, verplicht, 36);
        if (tekst == null)
        {
            return null;
        }

        if (Guid.TryParse(tekst, out var id) && id != Guid.Empty)
        {
            return id;
        }

        lezer.Fout(veld, "uuid", "Verwacht een niet-lege UUID.");
        return null;
    }

    private Guid? BibliotheekFilter()
    {
        if (!Request.Query.TryGetValue("library_id", out var waarde))
        {
            return null;
        }

        return Guid.TryParse(waarde.ToString(), out var id) && id != Guid.Empty ? id :
            throw Fouten.Validatie(("library_id", "uuid", "Verwacht een bibliotheek-ID."));
    }

    private static JsonObject Toon(Guid id, Tijdvak s, bool gepubliceerd, string? status = null)
    {
        var type = SegmentsModule.TypeNaam(s.Type);
        return new JsonObject { ["id"] = SegmentsModule.SegmentId(id, s),
            ["type"] = type, ["jellyfin_type"] = s.Type.ToString(), ["start_ticks"] = s.Start, ["end_ticks"] = s.Einde,
            ["start_s"] = (decimal)s.Start / TimeSpan.TicksPerSecond, ["end_s"] = (decimal)s.Einde / TimeSpan.TicksPerSecond,
            ["source"] = s.Bron, ["confidence"] = s.Zekerheid, ["status"] = status ?? (gepubliceerd ? "published" : s.Publiceerbaar ? "shadow" : "review") };
    }
}
