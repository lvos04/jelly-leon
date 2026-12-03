using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Routes van module Quality. Export en opruimen blijven beschikbaar na het uitzetten.</summary>
[Route("media/v1/quality")]
public sealed class QualityController : ControllerBase
{
    private readonly IServiceProvider _diensten;

    private QualityModule Module => (QualityModule)_diensten.GetService(typeof(QualityModule))!;

    private TimeProvider Klok => (TimeProvider)_diensten.GetService(typeof(TimeProvider))!;

    /// <summary>Initializes a new instance of the <see cref="QualityController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public QualityController(IServiceProvider services)
    {
        _diensten = services;
    }

    /// <summary>Status van de module (alleen aantallen).</summary>
    /// <returns>De status.</returns>
    [HttpGet("status")]
    [JlRoute("quality.status")]
    public IActionResult Status() => ModuleRoutes.Status(Module, Klok.GetUtcNow());

    /// <summary>De instellingen van de module, met ETag.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("settings")]
    [JlRoute("quality.settings.get")]
    public IActionResult Instellingen() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de instellingen (If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("settings")]
    [JlRoute("quality.settings.put")]
    public IActionResult InstellingenZet() => ModuleRoutes.SchrijfInstellingen(Module, JlContext.Van(HttpContext));

    /// <summary>De configuratie van de module (Q13), met ETag.</summary>
    /// <returns>De configuratie.</returns>
    [HttpGet("config")]
    [JlRoute("quality.config.get")]
    public IActionResult Configuratie() => ModuleRoutes.LeesInstellingen(Module);

    /// <summary>Wijzigt de configuratie (Q13; If-Match en Idempotency-Key verplicht).</summary>
    /// <returns>De nieuwe configuratie.</returns>
    [HttpPut("config")]
    [JlRoute("quality.config.put")]
    public IActionResult ConfiguratieZet() => ModuleRoutes.SchrijfInstellingen(Module, JlContext.Van(HttpContext));

    /// <summary>Exporteert de eigen tabellen met gepseudonimiseerde accountverwijzingen.</summary>
    /// <returns>De opgeslagen JSON met de SHA-256 als ETag.</returns>
    [HttpGet("export")]
    [JlRoute("quality.export")]
    public IActionResult Export() => ModuleRoutes.Export(Module, HttpContext, Klok);

    /// <summary>Toont of wist de rijen van deze module na verificatie van de beheerexport.</summary>
    /// <returns>Het aantal rijen per tabel en of de wijziging is toegepast.</returns>
    [HttpPost("data/purge")]
    [JlRoute("quality.purge")]
    public IActionResult Wis() => ModuleRoutes.Wis(Module, HttpContext, Klok);

    private static readonly string[] _ernsten = ["hoog", "middel", "aanwijzing", "onbekend"];
    private static readonly string[] _statussen = ["open", "geverifieerd", "bevestigd", "onterecht", "herstel_aangevraagd", "opgelost", "vervallen", "heropend"];
    private static readonly string[] _categorieen = ["video", "audio", "taal", "ondertitel", "opslag"];
    internal static readonly string[] Types =
    [
        "decode_error", "truncated", "container_error", "no_audio_track", "silent_track", "audio_dropout", "audio_clipping", "channel_silent", "audio_shorter_than_video",
        "subtitle_language_mismatch", "audio_language_mismatch", "dialogue_missing_in_default_track", "subtitle_offset", "subtitle_framerate_drift", "subtitle_wrong_version",
        "audio_policy_mediaguard", "storage_read_error", "black_segment", "frozen_segment", "timestamp_irregular", "not_checkable",
    ];

    private DateTimeOffset Nu => Klok.GetUtcNow();

    /// <summary>De dekking en de bevindingen van één item (Q2, alleen beheerders). Het label van een steekproef is nooit "volledig".</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>Dekking en bevindingen.</returns>
    [HttpGet("items/{itemId}")]
    [JlRoute("quality.item")]
    public IActionResult Item([FromRoute] string itemId)
    {
        var id = ItemId(itemId);
        var bevindingen = Module.BevindingenVan(id);
        if (bevindingen.Count == 0 && _diensten.GetRequiredService<IKwaliteitBron>().Item(id) is null)
        {
            throw Fouten.NietGevonden();
        }

        return JlResult.Ok(new JsonObject { ["item_id"] = id.ToString("N"), ["coverage"] = Module.Dekking(id), ["findings"] = bevindingen });
    }

    /// <summary>Bevindingen met filters en een cursor (Q3, alleen beheerders).</summary>
    /// <returns>Een pagina bevindingen.</returns>
    [HttpGet("findings")]
    [JlRoute("quality.findings")]
    public IActionResult Bevindingen()
    {
        var bib = Optioneel("libraryId", null);
        var (items, volgende) = Module.Lijst(
            Optioneel("severity", _ernsten), Optioneel("type", Types), Optioneel("status", _statussen), Optioneel("category", _categorieen),
            bib is null ? null : Guid.TryParse(bib, out var g) ? g : throw Fouten.Validatie(("libraryId", "uuid", "Verwacht een bibliotheek-ID.")),
            Geheel("cursor", 0, int.MaxValue, 0), Geheel("limit", 1, 200, 50), Request.Query.TryGetValue("include_suppressed", out var onderdrukt) && onderdrukt == "true");
        return JlResult.Ok(new JsonObject { ["items"] = items, ["next_cursor"] = volgende });
    }

    /// <summary>Eén bevinding met ETag (Q4, alleen beheerders).</summary>
    /// <param name="findingId">De bevinding.</param>
    /// <returns>De bevinding.</returns>
    [HttpGet("findings/{findingId}")]
    [JlRoute("quality.finding")]
    public IActionResult BevindingOphalen([FromRoute] string findingId)
    {
        var vondst = Guid.TryParse(findingId, out var id) ? Module.VindBevinding(id) : null;
        return vondst is null ? throw Fouten.NietGevonden() : JlResult.Ok(vondst, (string)vondst["etag"]!);
    }

    /// <summary>Plant een controle van één item op een niveau (Q7, alleen beheerders; 50 per uur).</summary>
    /// <param name="itemId">Het item in de bibliotheek.</param>
    /// <returns>202 met de taak.</returns>
    [HttpPost("items/{itemId}/scan")]
    [JlRoute("quality.scan")]
    public IActionResult Scan([FromRoute] string itemId)
    {
        var id = ItemId(itemId);
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var niveau = lezer.Tekst("level", true, 8);
        var reden = lezer.Tekst("reason", false, 16);
        if (niveau is not null && niveau is not ("0" or "1" or "1.5" or "2" or "3"))
        {
            lezer.Fout("level", "enum", "Verwacht 0, 1, 1.5, 2 of 3.");
        }

        if (reden is not null && reden is not ("handmatig" or "melding"))
        {
            lezer.Fout("reason", "enum", "Verwacht handmatig of melding.");
        }

        lezer.Klaar();
        if (niveau is "3")
        {
            throw Fouten.NietBeschikbaar("quality.level_" + niveau); // niveau 3 (GPU-steekproef) komt later; niveau 2 sinds S-G3-12
        }

        var item = _diensten.GetRequiredService<IKwaliteitBron>().Item(id) ?? throw Fouten.NietGevonden();
        if (_diensten.GetRequiredService<MediaGuardClient>().Beeld.Noodstop == true)
        {
            throw Fouten.Conflict("emergency_stop_active"); // EX06: tijdens een MediaGuard-noodstop geen nieuwe controle
        }

        var (aantal, oudste) = Module.AanvragenSinds(Nu);
        if (aantal >= QualityModule.AanvraagLimiet)
        {
            throw Fouten.TeVeelVerzoeken((int)Math.Max(1, (oudste!.Value.AddHours(1) - Nu).TotalSeconds));
        }

        var uitkomst = _diensten.GetRequiredService<QualityDienst>().Plan(item, niveau!, QualityDienst.PrioriteitNieuw);
        if (uitkomst.Stand == "bestond")
        {
            throw Fouten.Conflict("scan_already_queued");
        }

        if (uitkomst.Stand == "geweigerd")
        {
            throw Fouten.Conflict("queue_unavailable");
        }

        Module.NieuweAanvraag(Nu);
        var job = new byte[16];
        BitConverter.GetBytes(uitkomst.JobId ?? 0).CopyTo(job, 8);
        return new JlResult(202, new JsonObject
        {
            ["job_id"] = (uitkomst.Stand == "direct" ? Guid.NewGuid() : new Guid(job)).ToString("D"),
            ["position"] = uitkomst.Positie,
            ["eta_s"] = uitkomst.Stand == "direct" ? 0 : null,
        });
    }

    /// <summary>De herstelverzoeken, alleen lezen (Q11, alleen beheerders).</summary>
    /// <returns>Een pagina verzoeken.</returns>
    [HttpGet("repair-requests")]
    [JlRoute("quality.repair_requests")]
    public IActionResult Herstelverzoeken()
    {
        var (items, volgende) = Module.HerstelLijst(Optioneel("state", QualityModule.HerstelStanden), Geheel("cursor", 0, int.MaxValue, 0), Geheel("limit", 1, 200, 50));
        return JlResult.Ok(new JsonObject { ["items"] = items, ["next_cursor"] = volgende });
    }

    /// <summary>Het bewijs van een bevinding (Q5, alleen beheerders): tijdvensters, meetwaarden, geschoond logfragment, versies, drempels, hashes en spoorsleutels.</summary>
    /// <param name="evidenceId">Het bewijs.</param>
    /// <returns>Het bewijs.</returns>
    [HttpGet("evidence/{evidenceId}")]
    [JlRoute("quality.evidence")]
    public IActionResult Bewijs([FromRoute] string evidenceId) =>
        (Guid.TryParse(evidenceId, out var id) ? Module.Bewijs(id) : null) is { } bewijs ? JlResult.Ok(bewijs) : throw Fouten.NietGevonden();

    /// <summary>Miniaturen bij een bevinding (Q5b): uit zolang BG-24 ze niet toestaat; voor een uitgesloten bibliotheek (home video's) geweigerd.</summary>
    /// <param name="findingId">De bevinding.</param>
    /// <returns>Nooit een succes: 403 of 501.</returns>
    [HttpPost("findings/{findingId}/thumbnails")]
    [JlRoute("quality.thumbnails")]
    public IActionResult Miniaturen([FromRoute] string findingId)
    {
        var herkomst = Guid.TryParse(findingId, out var id) ? Module.Herkomst(id) : null;
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        lezer.Geheel("count", true, 1, 3);
        lezer.Klaar();
        if (herkomst is not { } h)
        {
            throw Fouten.NietGevonden();
        }

        if (!_diensten.GetRequiredService<IKwaliteitBron>().Toegestaan(Guid.ParseExact(h.Bibliotheek, "N")))
        {
            throw Fouten.Verboden("library_excluded");
        }

        throw Fouten.NietBeschikbaar("quality.thumbnails");
    }

    /// <summary>Een probleem melden (Q8): uit zolang <c>Quality.UserReports</c> niet bestaat (BG-24).</summary>
    /// <param name="itemId">Het item.</param>
    /// <returns>Nooit een succes: 501.</returns>
    [HttpPost("items/{itemId}/report")]
    [JlRoute("quality.report")]
    public IActionResult Meld([FromRoute] string itemId)
    {
        _ = ItemId(itemId);
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var soort = lezer.Tekst("kind", true, 32);
        lezer.Node("position_s", false);
        lezer.Klaar();
        if (soort is not ("beeld_hapert" or "geluid_valt_weg" or "verkeerde_taal" or "ondertitel_loopt_niet_gelijk" or "anders"))
        {
            throw Fouten.Validatie(("kind", "enum", "Verwacht een bekende soort."));
        }

        throw Fouten.NietBeschikbaar("quality.user_reports");
    }

    /// <summary>Bevestigd of onterecht met bereik (Q6, alleen beheerders; If-Match en Idempotency-Key verplicht). Onterecht maakt een onderdrukking.</summary>
    /// <param name="findingId">De bevinding.</param>
    /// <returns>De bevinding, met <c>suppression_id</c> bij onterecht.</returns>
    [HttpPost("findings/{findingId}/feedback")]
    [JlRoute("quality.feedback")]
    public IActionResult Feedback([FromRoute] string findingId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var oordeel = lezer.Tekst("verdict", true, 16);
        var bereik = lezer.Tekst("scope", true, 16);
        lezer.Tekst("note", false, 500); // gecontroleerd en niet bewaard: een vrije notitie kan een titel of naam bevatten
        lezer.Klaar();
        if (oordeel is not ("bevestigd" or "onterecht"))
        {
            throw Fouten.Validatie(("verdict", "enum", "Verwacht bevestigd of onterecht."));
        }

        if (bereik is null || !QualityModule.BereikSoorten.Contains(bereik))
        {
            throw Fouten.Validatie(("scope", "enum", "Verwacht bestand, serie of bibliotheek."));
        }

        var id = Guid.TryParse(findingId, out var g) ? g : throw Fouten.NietGevonden();
        var vondst = Module.VindBevinding(id) ?? throw Fouten.NietGevonden();
        if (!string.Equals(context.IfMatch, (string)vondst["etag"]!, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt((string)vondst["etag"]!);
        }

        var h = Module.Herkomst(id)!.Value;
        var doel = bereik switch
        {
            "bestand" => h.Item,
            "serie" => h.Serie ?? throw Fouten.Validatie(("scope", "serie", "Dit bestand hoort niet bij een serie.")),
            _ => _diensten.GetRequiredService<IKwaliteitBron>().Toegestaan(Guid.ParseExact(h.Bibliotheek, "N")) ? h.Bibliotheek : throw Fouten.Verboden("library_excluded"),
        };
        var (regel, verwijderd) = Module.Beoordeel(id, oordeel, bereik, doel, context.Sessie?.GebruikerId ?? Guid.Empty, Nu);
        Module.MeldGebeurtenis(oordeel == "bevestigd" ? "media.quality_finding.confirmed" : "media.quality_finding.dismissed", "quality_finding", id.ToString("D"),
            new JsonObject { ["finding_ref"] = Module.Opaak("quality_finding", id.ToString("D")), ["scope"] = bereik });
        if (regel is not null)
        {
            Module.MeldGebeurtenis("media.quality_suppression.changed", "quality_suppression", regel, new JsonObject { ["suppression_ref"] = Module.Opaak("quality_suppression", regel), ["op"] = "created" });
        }

        if (verwijderd is not null)
        {
            Module.MeldGebeurtenis("media.quality_suppression.changed", "quality_suppression", verwijderd, new JsonObject { ["suppression_ref"] = Module.Opaak("quality_suppression", verwijderd), ["op"] = "deleted" });
        }

        var nieuw = Module.VindBevinding(id)!;
        nieuw["suppression_id"] = regel;
        return JlResult.Ok(nieuw, (string)nieuw["etag"]!);
    }

    /// <summary>De onderdrukkingsregels (Q9, alleen beheerders).</summary>
    /// <returns>De regels, zonder auteur.</returns>
    [HttpGet("suppressions")]
    [JlRoute("quality.suppressions")]
    public IActionResult Regels() => JlResult.Ok(new JsonObject { ["items"] = Module.Regels() });

    /// <summary>Maakt een onderdrukking (Q9, alleen beheerders).</summary>
    /// <returns>201 met de regel; dezelfde regel nog eens geeft de bestaande.</returns>
    [HttpPost("suppressions")]
    [JlRoute("quality.suppression.create")]
    public IActionResult RegelMaken()
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var scope = lezer.Node("scope", true) as JsonObject;
        var detector = lezer.Tekst("detector", true, 64);
        var parameters = lezer.Node("params", false) as JsonObject ?? [];
        lezer.Klaar();
        var s = new BodyLezer(scope);
        var soort = s.Tekst("kind", true, 16);
        var doel = s.Tekst("id", true, 64);
        s.Klaar();
        if (soort is null || !QualityModule.BereikSoorten.Contains(soort))
        {
            throw Fouten.Validatie(("scope.kind", "enum", "Verwacht bestand, serie of bibliotheek."));
        }

        if (!Guid.TryParse(doel, out var doelId) || doelId == Guid.Empty || detector is null || !Types.Contains(detector) || parameters.Count > 0)
        {
            throw Fouten.Validatie(("scope.id", "uuid", "Verwacht een ID, een bekende detector en lege params (parameters worden nog niet toegepast)."));
        }

        var bron = _diensten.GetRequiredService<IKwaliteitBron>();
        if (soort == "bibliotheek" && !bron.Toegestaan(doelId))
        {
            throw Fouten.Verboden("library_excluded");
        }

        if (soort == "bestand" && Module.BevindingenVan(doelId).Count == 0 && bron.Item(doelId) is null)
        {
            throw Fouten.NietGevonden();
        }

        var regel = Module.MaakRegel(soort, doelId.ToString("N"), detector, parameters, context.Sessie?.GebruikerId ?? Guid.Empty, Nu);
        Module.MeldGebeurtenis("media.quality_suppression.changed", "quality_suppression", (string)regel["suppression_id"]!, new JsonObject { ["suppression_ref"] = Module.Opaak("quality_suppression", (string)regel["suppression_id"]!), ["op"] = "created" });
        return new JlResult(201, regel);
    }

    /// <summary>Draait een onderdrukking terug (Q9, alleen beheerders).</summary>
    /// <param name="suppressionId">De regel.</param>
    /// <returns>204.</returns>
    [HttpDelete("suppressions/{suppressionId}")]
    [JlRoute("quality.suppression.delete")]
    public IActionResult RegelWissen([FromRoute] string suppressionId)
    {
        if (!Guid.TryParse(suppressionId, out var id) || !Module.VerwijderRegel(id))
        {
            throw Fouten.NietGevonden();
        }

        Module.MeldGebeurtenis("media.quality_suppression.changed", "quality_suppression", id.ToString("D"), new JsonObject { ["suppression_ref"] = Module.Opaak("quality_suppression", id.ToString("D")), ["op"] = "deleted" });
        return new JlResult(204, (string?)null);
    }

    /// <summary>De precisie per detector (alleen beheerders).</summary>
    /// <returns>Per detector de tellers, de precisie en of ze is verlaagd.</returns>
    [HttpGet("detectors")]
    [JlRoute("quality.detectors")]
    public IActionResult Detectoren() => JlResult.Ok(new JsonObject { ["items"] = Module.Detectoren() });

    /// <summary>Zet een automatisch verlaagde detector terug (alleen beheerders).</summary>
    /// <param name="detector">De detector.</param>
    /// <returns>De nieuwe stand.</returns>
    [HttpPost("detectors/{detector}/reset")]
    [JlRoute("quality.detector.reset")]
    public IActionResult DetectorTerug([FromRoute] string detector) =>
        Types.Contains(detector) && Module.ZetDetectorTerug(detector, Nu) ? JlResult.Ok(new JsonObject { ["detector"] = detector, ["lowered"] = false }) : throw Fouten.NietGevonden();

    private static Guid ItemId(string tekst) => Guid.TryParse(tekst, out var id) && id != Guid.Empty ? id : throw Fouten.NietGevonden();

    private string? Optioneel(string naam, string[]? toegestaan)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return null;
        }

        var tekst = waarde.ToString();
        return toegestaan is null || toegestaan.Contains(tekst, StringComparer.Ordinal) ? tekst
            : throw Fouten.Validatie((naam, "enum", "Verwacht een van: " + string.Join(", ", toegestaan) + "."));
    }

    private int Geheel(string naam, int min, int max, int standaard)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return standaard;
        }

        return int.TryParse(waarde.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var getal) && getal >= min && getal <= max ? getal
            : throw Fouten.Validatie((naam, "range", string.Create(CultureInfo.InvariantCulture, $"Verwacht een geheel getal van {min} tot {max}.")));
    }
}
