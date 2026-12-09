using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// Beoordeling en correctie van machinevertalingen (F3.5.2 routes 5 tot en met 8 en 10; S-P5-105, S-P5-106) en de vertaalinstellingen
/// (F3.7). Lezen: beheerder (ook API-sleutel). Schrijven: alleen een persoonlijke beheerder (de auteur van een revisie is een account).
/// Corrigeren en beoordelen vragen <c>If-Match</c> met de ETag van de huidige revisie (412 bij een verouderde); een meegestuurde
/// <c>revision</c> die niet de huidige is geeft 409 <c>revision_conflict</c>. Er gaat nooit stil iets verloren.
/// </summary>
[Route("media/v1/subtitles")]
public sealed class BeoordelingController(IServiceProvider diensten) : ControllerBase
{
    private static readonly string[] _statussen = ["concept", "te_beoordelen", "goedgekeurd", "gepubliceerd", "afgekeurd", "verborgen"];
    private static readonly string[] _besluiten = ["approve", "publish", "reject", "hide", "restore"];
    private static readonly string[] _motoren = ["none", "mt_app", "ollama"];
    private static readonly string[] _modi = ["niet_vertalen", "vaste_vertaling"];
    private static readonly System.Buffers.SearchValues<char> _verbodenInTerm = System.Buffers.SearchValues.Create("<>{}⟦⟧\n\r\t");

    private SubtitlesModule Module => diensten.GetRequiredService<SubtitlesModule>();

    private DateTimeOffset Nu => diensten.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>De vertalingen met een filter op de beoordeling.</summary>
    /// <returns>De lijst met cursor.</returns>
    [HttpGet("translations")]
    [JlRoute("subtitles.translations")]
    public IActionResult Lijst()
    {
        var status = Request.Query.TryGetValue("status", out var s) ? s.ToString() : null;
        if (status is not null && !_statussen.Contains(status))
        {
            throw Fouten.Validatie(("status", "enum", "Onbekende status."));
        }

        var (items, volgende) = Module.VertalingLijst(status, Geheel("cursor", 0, 1_000_000, 0), Geheel("limit", 1, 200, 50));
        return JlResult.Ok(new JsonObject
        {
            ["items"] = new JsonArray([.. items.Select(v => (JsonNode)v.Json())]),
            ["next_cursor"] = volgende?.ToString(CultureInfo.InvariantCulture),
        });
    }

    /// <summary>Eén vertaling met kwaliteitscontrole, revisies en publicatiestand (route 5).</summary>
    /// <param name="translationId">De vertaling.</param>
    /// <returns>De vertaling met ETag.</returns>
    [HttpGet("translations/{translationId}")]
    [JlRoute("subtitles.translation")]
    public IActionResult Detail([FromRoute] string translationId)
    {
        var v = Vind(translationId);
        return JlResult.Ok(Detail(v), v.Etag);
    }

    /// <summary>De cues van een revisie met de brontekst (route 6).</summary>
    /// <param name="translationId">De vertaling.</param>
    /// <returns>De cues met cursor en ETag.</returns>
    [HttpGet("translations/{translationId}/cues")]
    [JlRoute("subtitles.translation.cues")]
    public IActionResult Cues([FromRoute] string translationId)
    {
        var v = Vind(translationId);
        var revisie = Geheel("revision", 1, int.MaxValue, v.Revisie);
        var doel = (v.Revisie == 0 ? null : Module.RevisieInhoud(v.Id, revisie)) is { } inhoud ? VertaalPijplijn.Lees(Encoding.UTF8.GetString(inhoud)) ?? [] : null;
        if (doel is null)
        {
            throw Fouten.NietGevonden();
        }

        var start = Geheel("cursor", 0, 1_000_000, 0);
        var limiet = Geheel("limit", 1, 500, 200);
        return JlResult.Ok(new JsonObject
        {
            ["revision"] = revisie,
            ["items"] = Module.CueLijst(doel, Module.BronCues(v), start, limiet),
            ["next_cursor"] = start + limiet < doel.Count ? (start + limiet).ToString(CultureInfo.InvariantCulture) : null,
            ["etag"] = v.Etag,
        }, v.Etag);
    }

    /// <summary>De SRT-tekst van een revisie (alleen voor de beheerder; uit de eigen opslag, sha256 gecontroleerd).</summary>
    /// <param name="translationId">De vertaling.</param>
    /// <returns>De SRT met revisie en sha256.</returns>
    [HttpGet("translations/{translationId}/srt")]
    [JlRoute("subtitles.translation.srt")]
    public IActionResult Srt([FromRoute] string translationId)
    {
        var v = Vind(translationId);
        var revisie = Geheel("revision", 1, int.MaxValue, v.Revisie);
        var inhoud = (v.Revisie == 0 ? null : Module.RevisieInhoud(v.Id, revisie)) ?? throw Fouten.NietGevonden();
        return JlResult.Ok(new JsonObject
        {
            ["translation_id"] = v.Id,
            ["revision"] = revisie,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(inhoud)),
            ["srt"] = Encoding.UTF8.GetString(inhoud),
        });
    }

    /// <summary>Corrigeert cues als nieuwe revisie (route 7): tekst, tijden en een verschuiving; kwaliteitscontrole opnieuw.</summary>
    /// <param name="translationId">De vertaling.</param>
    /// <returns>De vertaling met de nieuwe ETag.</returns>
    [HttpPatch("translations/{translationId}/cues")]
    [JlRoute("subtitles.translation.cues.patch")]
    public async Task<IActionResult> Corrigeer([FromRoute] string translationId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var verschuiving = lezer.Geheel("global_offset_ms", false, -600_000, 600_000) ?? 0;
        var revisie = lezer.Geheel("revision", false, 1, int.MaxValue);
        _ = lezer.Tekst("comment", false, 500);
        var wijzigingen = new List<CueWijziging>();
        if (lezer.Node("changes", true) is { } lijst)
        {
            if (lijst is not JsonArray rij || rij.Count > 500)
            {
                lezer.Fout("changes", "type", "Verwacht een lijst van hooguit 500 wijzigingen.");
            }
            else
            {
                foreach (var w in rij)
                {
                    if (CueWijziging(w) is { } c)
                    {
                        wijzigingen.Add(c);
                    }
                    else
                    {
                        lezer.Fout("changes", "invalid_change", "Een wijziging heeft cue_id (c0001) en alleen text (hooguit 500), start_ms en end_ms.");
                    }
                }
            }
        }

        lezer.Klaar();
        var v = Vind(translationId);
        Controleer(context, v, revisie);
        if (v.Revisie == 0)
        {
            throw Fouten.Conflict("no_revision");
        }

        var (na, _) = Module.Corrigeer(v, wijzigingen, verschuiving, context.Sessie!.GebruikerId!.Value);
        if (na.Status == "afgekeurd")
        {
            await Depubliceer(na, "afgekeurd").ConfigureAwait(false);
        }

        return JlResult.Ok(Detail(na), na.Etag);
    }

    /// <summary>Beoordeelt de huidige revisie (route 8): goedkeuren, publiceren (na goedkeuring), afkeuren, verbergen of herstellen.</summary>
    /// <param name="translationId">De vertaling.</param>
    /// <returns>De vertaling met de nieuwe ETag.</returns>
    [HttpPost("translations/{translationId}/review")]
    [JlRoute("subtitles.translation.review")]
    public async Task<IActionResult> Beoordeel([FromRoute] string translationId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var besluit = lezer.Tekst("decision", true, 16);
        var revisie = lezer.Geheel("revision", besluit == "restore", 1, int.MaxValue);
        _ = lezer.Tekst("reason", false, 500);
        if (besluit is not null && !_besluiten.Contains(besluit))
        {
            lezer.Fout("decision", "enum", "Verwacht approve, publish, reject, hide of restore.");
        }

        lezer.Klaar();
        var v = Vind(translationId);
        Controleer(context, v, besluit == "restore" ? null : revisie);
        if (besluit is "reject" or "hide" && !await Depubliceer(v, besluit == "reject" ? "afgekeurd" : "verborgen").ConfigureAwait(false))
        {
            // Het gepubliceerde bestand kon niet veilig weg (incident): de beoordeling blijft ongewijzigd.
            throw Fouten.Conflict("depublish_failed");
        }

        var na = Module.Beoordeel(v, besluit!, revisie, context.Sessie!.GebruikerId!.Value);
        return JlResult.Ok(Detail(na), na.Etag);
    }

    /// <summary>De woordenlijst van één bereik (route 10).</summary>
    /// <param name="scope">series, library of server.</param>
    /// <param name="scopeId">Een GUID, of <c>default</c> bij server.</param>
    /// <returns>De termen met ETag.</returns>
    [HttpGet("glossary/{scope}/{scopeId}")]
    [JlRoute("subtitles.glossary")]
    public IActionResult Woordenlijst([FromRoute] string scope, [FromRoute] string scopeId)
    {
        var id = Bereik(scope, scopeId);
        var (termen, revisie) = Module.Woordenlijst(scope, id);
        return JlResult.Ok(WoordenlijstJson(scope, id, termen, revisie), Etag(revisie));
    }

    /// <summary>Vervangt de woordenlijst van één bereik (route 10); de pijplijn past haar toe bij de volgende vertaling.</summary>
    /// <param name="scope">series, library of server.</param>
    /// <param name="scopeId">Een GUID, of <c>default</c> bij server.</param>
    /// <returns>De termen met de nieuwe ETag.</returns>
    [HttpPut("glossary/{scope}/{scopeId}")]
    [JlRoute("subtitles.glossary.put")]
    public IActionResult ZetWoordenlijst([FromRoute] string scope, [FromRoute] string scopeId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var termen = new List<WoordenlijstTerm>();
        if (lezer.Node("terms", true) is { } lijst)
        {
            if (lijst is not JsonArray rij || rij.Count > 2000)
            {
                lezer.Fout("terms", "type", "Verwacht een lijst van hooguit 2000 termen.");
            }
            else
            {
                foreach (var t in rij)
                {
                    if (Term(t) is { } term && termen.All(b => b.Bron != term.Bron))
                    {
                        termen.Add(term);
                    }
                    else
                    {
                        lezer.Fout("terms", "invalid_term", "Een term heeft een unieke source (1 tot 100 tekens), mode en bij vaste_vertaling een target; geen <, >, {, }, regeleinden of -->.");
                    }
                }
            }
        }

        lezer.Klaar();
        var id = Bereik(scope, scopeId);
        var (_, huidig) = Module.Woordenlijst(scope, id);
        if (context.IfMatch != Etag(huidig))
        {
            throw Fouten.PreconditieMislukt(Etag(huidig));
        }

        var nieuw = Module.ZetWoordenlijst(scope, id, termen, huidig, context.Sessie!.GebruikerId!.Value) ?? throw Fouten.PreconditieMislukt(Etag(Module.Woordenlijst(scope, id).Revisie));
        return JlResult.Ok(WoordenlijstJson(scope, id, termen, nieuw), Etag(nieuw));
    }

    /// <summary>De vertaalinstellingen met de kalibratiestand (F3.7); zonder geheim.</summary>
    /// <returns>De instellingen met ETag.</returns>
    [HttpGet("settings")]
    [JlRoute("subtitles.settings.get")]
    public IActionResult Instellingen()
    {
        var json = InstellingenJson(diensten.GetRequiredService<IModuleSwitches>().Vertaling ?? new TranslationOptions());
        return JlResult.Ok(json, json["etag"]!.GetValue<string>());
    }

    /// <summary>
    /// Vervangt de vertaalinstellingen. 422 bij een publiek motoradres, drempels buiten bereik, vertalen aan zonder akkoord met de
    /// naamsvermelding of AutoPublish aan zonder kalibratie die het toestaat (BG-20; standaard uit).
    /// </summary>
    /// <returns>De instellingen met de nieuwe ETag.</returns>
    [HttpPut("settings")]
    [JlRoute("subtitles.settings.put")]
    public async Task<IActionResult> ZetInstellingen()
    {
        var context = JlContext.Van(HttpContext);
        var schakelaars = diensten.GetRequiredService<IModuleSwitches>();
        var huidig = InstellingenJson(schakelaars.Vertaling ?? new TranslationOptions());
        var lezer = new BodyLezer(context.Body);
        var nieuw = new TranslationOptions
        {
            TranslationEnabled = lezer.Bool("translation_enabled", true) ?? false,
            Engine = lezer.Tekst("engine", true, 16) ?? "none",
            EngineUrl = lezer.Node("engine_url", true) is { } u && u.GetValueKind() != JsonValueKind.Null ? lezer.Tekst("engine_url", true, 256) : null,
            EngineModelSha256 = lezer.Node("engine_model_sha256", true) is { } m && m.GetValueKind() != JsonValueKind.Null ? lezer.Tekst("engine_model_sha256", true, 64) : null,
            AttributionAccepted = lezer.Bool("attribution_accepted", true) ?? false,
            AutoPublish = lezer.Bool("auto_publish", true) ?? false,
            EnableExperimentalLlmRoute = lezer.Bool("experimental_llm_route", true) ?? false,
            MinQualityScore = Getal(lezer, "min_quality_score", 0.50, 0.95) ?? 0.80,
            RejectBelowScore = Getal(lezer, "reject_below_score", 0.30, 0.95) ?? 0.60,
        };
        if (!_motoren.Contains(nieuw.Engine))
        {
            lezer.Fout("engine", "enum", "Verwacht none, mt_app of ollama.");
        }

        if (!string.IsNullOrEmpty(nieuw.EngineUrl) && LokaalAdres.Basis(nieuw.EngineUrl, out var reden) is null)
        {
            lezer.Fout("engine_url", reden, "Alleen een privéadres (loopback, RFC 1918 of ULA) mag.");
        }

        if (nieuw.EngineModelSha256 is { } sha && (sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower)))
        {
            lezer.Fout("engine_model_sha256", "pattern", "Verwacht 64 kleine hexadecimale tekens.");
        }

        if (nieuw.RejectBelowScore > nieuw.MinQualityScore)
        {
            lezer.Fout("reject_below_score", "bereik", "De afkeurgrens ligt niet boven de publicatiedrempel.");
        }

        if (nieuw.TranslationEnabled && !nieuw.AttributionAccepted)
        {
            lezer.Fout("attribution_accepted", "attribution_required", "Vertalen kan pas aan na akkoord met de naamsvermelding (CC-BY 4.0).");
        }

        if (nieuw.AutoPublish && !Module.Kalibratie.AutoPublishToegestaan)
        {
            lezer.Fout("auto_publish", "calibration_not_passed", "AutoPublish kan niet aan: de kalibratie staat het niet toe.");
        }

        lezer.Klaar();
        if (context.IfMatch != huidig["etag"]!.GetValue<string>())
        {
            throw Fouten.PreconditieMislukt(huidig["etag"]!.GetValue<string>());
        }

        schakelaars.ZetVertaling(nieuw);
        var stand = await diensten.GetRequiredService<MtVertaalClient>().StandAsync(Nu, HttpContext.RequestAborted).ConfigureAwait(false);
        Module.MeldMotor(stand["availability"]!.GetValue<string>(), stand["engine"]!.GetValue<string>());
        var json = InstellingenJson(nieuw);
        return JlResult.Ok(json, json["etag"]!.GetValue<string>());
    }

    private static string Etag(int revisie) => "\"g" + revisie.ToString(CultureInfo.InvariantCulture) + "\"";

    private static string Bereik(string scope, string scopeId)
    {
        if (scope is not ("series" or "library" or "server"))
        {
            throw Fouten.Validatie(("scope", "enum", "Verwacht series, library of server."));
        }

        // Een scopeId met padtekens of iets anders dan een GUID (of default bij server) bestaat niet.
        return SubtitlesModule.Bereik(scope, scopeId) ?? throw Fouten.NietGevonden();
    }

    private static WoordenlijstTerm? Term(JsonNode? node)
    {
        if (node is not JsonObject o || o.Any(p => p.Key is not ("source" or "target" or "mode" or "case_sensitive"))
            || o["source"] is not JsonValue bronWaarde || !bronWaarde.TryGetValue<string>(out var bron)
            || (o["mode"] is { } mn && (mn is not JsonValue modusWaarde || !modusWaarde.TryGetValue<string>(out _))))
        {
            return null;
        }

        var modus = o["mode"]?.GetValue<string>() ?? "niet_vertalen";
        var doel = o["target"] is JsonValue d && d.TryGetValue<string>(out var t) ? t : null;
        var hoofdletters = o["case_sensitive"] is not JsonValue h || !h.TryGetValue<bool>(out var hl) || hl;
        bool Geldig(string? s) => s is { Length: >= 1 and <= 100 } && s.Trim().Length == s.Length && s.AsSpan().IndexOfAny(_verbodenInTerm) < 0 && !s.Contains("-->", StringComparison.Ordinal);
        if (!_modi.Contains(modus) || !Geldig(bron) || (o["target"] is { } tn && tn.GetValueKind() != JsonValueKind.Null && doel is null)
            || (modus == "vaste_vertaling" ? !Geldig(doel) : doel is not null))
        {
            return null;
        }

        return new WoordenlijstTerm(bron, doel, modus, hoofdletters);
    }

    private static JsonObject WoordenlijstJson(string scope, string id, IReadOnlyList<WoordenlijstTerm> termen, int revisie) => new()
    {
        ["scope"] = scope,
        ["scope_id"] = id,
        ["terms"] = new JsonArray([.. termen.Select(t => (JsonNode)t.Json())]),
        ["suggestions"] = new JsonArray(),
        ["revision"] = revisie,
        ["etag"] = Etag(revisie),
    };

    private static CueWijziging? CueWijziging(JsonNode? node)
    {
        if (node is not JsonObject o || o.Any(p => p.Key is not ("cue_id" or "text" or "start_ms" or "end_ms"))
            || o["cue_id"] is not JsonValue c || !c.TryGetValue<string>(out var id) || id.Length is < 2 or > 7 || id[0] != 'c'
            || !int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var nummer) || nummer < 1)
        {
            return null;
        }

        string? tekst = null;
        if (o["text"] is { } t && (t is not JsonValue tv || !tv.TryGetValue(out tekst) || tekst.Length > 500))
        {
            return null;
        }

        int? Ms(string naam) => o[naam] is JsonValue w && w.TryGetValue<int>(out var ms) && ms >= 0 ? ms : null;
        if ((o["start_ms"] is not null && Ms("start_ms") is null) || (o["end_ms"] is not null && Ms("end_ms") is null))
        {
            return null;
        }

        return new CueWijziging(nummer - 1, tekst, Ms("start_ms"), Ms("end_ms"));
    }

    private static double? Getal(BodyLezer lezer, string naam, double min, double max)
    {
        var node = lezer.Node(naam, true);
        if (node is null)
        {
            return null;
        }

        if (node.GetValueKind() != JsonValueKind.Number || node.GetValue<double>() is var waarde && (waarde < min || waarde > max))
        {
            lezer.Fout(naam, "bereik", string.Create(CultureInfo.InvariantCulture, $"Verwacht een getal van {min} tot {max}."));
            return null;
        }

        return waarde;
    }

    private static void Controleer(JlContext context, Vertaling v, int? revisie)
    {
        if (context.IfMatch != v.Etag)
        {
            throw Fouten.PreconditieMislukt(v.Etag);
        }

        if (revisie is { } r && r != v.Revisie)
        {
            throw Fouten.Conflict("revision_conflict", new JsonObject { ["current_revision"] = v.Revisie });
        }
    }

    private JsonObject InstellingenJson(TranslationOptions o)
    {
        var json = new JsonObject
        {
            ["translation_enabled"] = o.TranslationEnabled,
            ["engine"] = o.Engine,
            ["engine_url"] = o.EngineUrl,
            ["engine_model_sha256"] = o.EngineModelSha256,
            ["attribution_accepted"] = o.AttributionAccepted,
            ["auto_publish"] = o.AutoPublish,
            ["experimental_llm_route"] = o.EnableExperimentalLlmRoute,
            ["min_quality_score"] = o.MinQualityScore,
            ["reject_below_score"] = o.RejectBelowScore,
        };
        var etag = "\"s" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json.ToJsonString())))[..16] + "\"";
        json["calibration"] = Module.Kalibratie.Json();
        json["etag"] = etag;
        return json;
    }

    private JsonObject Detail(Vertaling v)
    {
        var json = v.Json();
        var opties = diensten.GetRequiredService<IModuleSwitches>().Vertaling ?? new TranslationOptions();
        var qc = Kwaliteit.Uit(v.Qc)?.Json();
        if (qc is not null)
        {
            qc["threshold"] = opties.MinQualityScore;
            qc["reject_below"] = opties.RejectBelowScore;
            qc["calibration"] = Module.Kalibratie.Json();
        }

        json["qc"] = qc;
        json["revisions"] = Module.Revisies(v.Id);
        var kopie = Module.KopieVan(v.Id);
        json["publication"] = new JsonObject { ["status"] = kopie?.Status, ["reason"] = kopie?.Reden, ["published"] = kopie?.Map is not null };
        return json;
    }

    private async Task<bool> Depubliceer(Vertaling v, string reden)
    {
        if (!Module.HeeftPublicatie(v.Id))
        {
            return true;
        }

        var gelukt = await diensten.GetRequiredService<PublicatieDienst>().DepubliceerVertaling(v.Id, reden, HttpContext.RequestAborted).ConfigureAwait(false);
        Module.MeldDepublicatie("item", gelukt ? 1 : 0, gelukt ? 0 : 1);
        return gelukt;
    }

    private Vertaling Vind(string translationId) =>
        (Guid.TryParseExact(translationId, "N", out var g) || Guid.TryParseExact(translationId, "D", out g)) && Module.VertalingVan(g.ToString("N")) is { } v
            ? v : throw Fouten.NietGevonden();

    private int Geheel(string naam, int min, int max, int standaard)
    {
        if (!Request.Query.TryGetValue(naam, out var waarde))
        {
            return standaard;
        }

        return int.TryParse(waarde.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var getal) && getal >= min && getal <= max
            ? getal : throw Fouten.Validatie((naam, "bereik", "Buiten het bereik."));
    }
}
