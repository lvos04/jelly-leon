using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Eén tekstsegment voor of van de vertaalmotor.</summary>
internal sealed record MtSegment(string Id, string Tekst);

/// <summary>
/// De stand van de vertaalmotor: <c>uit</c> (vertalen uit, geen motor of geen geheim), <c>beschikbaar</c>, <c>onbereikbaar</c>
/// (geen verbinding, niet ready, time-out) of <c>geweigerd</c> (adres, omleiding, geheim, licentie of artefact past niet).
/// <see cref="Reden"/> is altijd een vast woord, nooit een adres, kop of melding van het netwerk.
/// </summary>
internal sealed record MtStatus(string Stand, string Reden, string? ModelId = null, string? Revisie = null, int? RetryAfterSeconden = null)
{
    public bool Beschikbaar => Stand == "beschikbaar";

    /// <summary>De fout voor een vertaalverzoek als de motor niet beschikbaar is: 503 met Retry-After als hij onbereikbaar is, anders 501.</summary>
    public JlException Fout() => Stand == "onbereikbaar"
        ? Fouten.AfhankelijkheidOnbeschikbaar("engine", Reden, Math.Max(RetryAfterSeconden ?? 60, 1))
        : Fouten.NietBeschikbaar("subtitles.translate", Reden);
}

/// <summary>De uitkomst van een vertaalronde: de segmenten, of een vaste foutcode (<c>engine_unavailable</c>, <c>capability_unavailable</c>, <c>vertaling_ongeldig</c>).</summary>
internal sealed record MtUitkomst(IReadOnlyList<MtSegment>? Segmenten, string? Fout, MtStatus Status);

/// <summary>De koppeling met de vertaalapp <c>mt</c> (F3.5.4, S-P5-102). Nooit een gesimuleerd succes: zonder motor een fout.</summary>
internal interface IMtVertaalClient
{
    /// <summary>Controleert instellingen, ready, licentie en artefact. Gooit nooit voor een netwerkfout.</summary>
    Task<MtStatus> StatusAsync(CancellationToken annulering);

    /// <summary>Vertaalt de segmenten in batches binnen de grenzen van de motor en valideert elk antwoord.</summary>
    Task<MtUitkomst> VertaalAsync(IReadOnlyList<MtSegment> segmenten, string bronTaal, string doelTaal, CancellationToken annulering);
}

/// <summary>
/// De client voor <c>/translate/v1</c> via de ene vervoerder voor model-apps (<see cref="IModelAppVervoer"/>, ADR-0053). Het geheim
/// staat alleen in de geheimenmap (<see cref="GeheimNaam"/>, 0600, atomisch geschreven door <see cref="SecretStore"/>); niet in de
/// pluginconfiguratie, niet in een antwoord (alleen de laatste 4 tekens), niet in een log of foutmelding. Deze klasse logt niets.
/// </summary>
internal sealed class MtVertaalClient(IModelAppVervoer vervoer, SecretStore geheimen, IModuleSwitches schakelaars) : IMtVertaalClient
{
    public const string GeheimNaam = "mt.secret";

    /// <summary>Hooguit 512 segmenten per verzoek (F3.5.4).</summary>
    public const int MaxSegmenten = 512;

    /// <summary>Hooguit 1000 tekens per segment (S-P5-103, <c>MAX_TEXT</c>); een langer segment wordt geweigerd met <c>segment_te_lang</c>.</summary>
    public const int MaxTekst = 1000;

    /// <summary>Ruim onder de 1 MiB van de motor, met marge voor de omhulling van het verzoek.</summary>
    public const int MaxVerzoekBytes = 900 * 1024;

    private const int MinGeheim = 16;
    private const int MaxGeheim = 512;

    /// <summary>De licenties die een model mag hebben (BG-18: CC-BY-4.0; de taalmodelroute alleen Apache-2.0 of MIT). NC nooit.</summary>
    private static readonly string[] _licenties = ["CC-BY-4.0", "Apache-2.0", "MIT"];

    /// <summary>Gets of er een geheim is en de laatste 4 tekens ervan (nooit meer).</summary>
    public (bool Ingesteld, string? Laatste4) Geheim
    {
        get
        {
            var waarde = LeesGeheim();
            return waarde is null ? (false, null) : (true, waarde[^4..]);
        }
    }

    /// <summary>Bewaart het geheim (alleen schrijven): 16 tot 512 zichtbare ASCII-tekens; anders 422 zonder de waarde te noemen.</summary>
    public void ZetGeheim(string waarde)
    {
        ArgumentNullException.ThrowIfNull(waarde);
        if (waarde.Length is < MinGeheim or > MaxGeheim || waarde.Any(c => c < 0x21 || c > 0x7E))
        {
            throw Fouten.Validatie(("secret", "invalid", "Verwacht 16 tot 512 zichtbare ASCII-tekens zonder spaties."));
        }

        geheimen.Schrijf(GeheimNaam, Encoding.ASCII.GetBytes(waarde));
    }

    public async Task<MtStatus> StatusAsync(CancellationToken annulering) => (await ControleerAsync(annulering).ConfigureAwait(false)).Status;

    public async Task<MtUitkomst> VertaalAsync(IReadOnlyList<MtSegment> segmenten, string bronTaal, string doelTaal, CancellationToken annulering)
    {
        ArgumentNullException.ThrowIfNull(segmenten);
        var (status, basis, geheim) = await ControleerAsync(annulering).ConfigureAwait(false);
        if (!status.Beschikbaar || basis is null || geheim is null)
        {
            return new(null, status.Stand == "onbereikbaar" ? "engine_unavailable" : "capability_unavailable", status);
        }

        if (segmenten.Any(s => s.Tekst.Length > MaxTekst))
        {
            // B2: de motor weigert langer dan MAX_TEXT met 422 validation_error; vooraf weigeren met een eigen reden.
            return new(null, "vertaling_ongeldig", status with { Reden = "segment_te_lang" });
        }

        var uit = new List<MtSegment>(segmenten.Count);
        foreach (var batch in Batches(segmenten))
        {
            annulering.ThrowIfCancellationRequested();
            if (batch is null)
            {
                return new(null, "vertaling_ongeldig", status with { Reden = "segment_te_groot" });
            }

            var verzoek = Verzoek(status.ModelId!, bronTaal, doelTaal, batch);
            var antwoord = await vervoer.StuurAsync(new ModelAppVerzoek(basis, "POST", "/translate/v1/batch", verzoek, geheim), annulering).ConfigureAwait(false);
            if (antwoord.Fout is "adres_geweigerd" or "doorverwijzing" or "verzoek_ongeldig")
            {
                return new(null, "capability_unavailable", new MtStatus("geweigerd", antwoord.Fout));
            }

            if (!antwoord.Gelukt)
            {
                return antwoord.Status switch
                {
                    401 or 403 => new(null, "capability_unavailable", new MtStatus("geweigerd", "geheim_geweigerd")),
                    422 when FoutCode(antwoord.Inhoud) == "language_pair_unsupported" => new(null, "capability_unavailable", new MtStatus("geweigerd", "taalpaar_niet_ondersteund")),
                    422 => new(null, "vertaling_ongeldig", status with { Reden = "verzoek_afgewezen" }),
                    _ => new(null, "engine_unavailable", new MtStatus("onbereikbaar", antwoord.Fout ?? "motor_fout", RetryAfterSeconden: antwoord.RetryAfterSeconden)),
                };
            }

            if (Lees(antwoord.Inhoud, batch, status) is not { } vertaald)
            {
                return new(null, "vertaling_ongeldig", status with { Reden = "antwoord_ongeldig" });
            }

            uit.AddRange(vertaald);
        }

        return new(uit, null, status);
    }

    /// <summary>Verdeelt in batches van hooguit <see cref="MaxSegmenten"/> en <see cref="MaxVerzoekBytes"/>; null voor een segment dat alleen al te groot is.</summary>
    internal static IEnumerable<IReadOnlyList<MtSegment>?> Batches(IReadOnlyList<MtSegment> segmenten)
    {
        var batch = new List<MtSegment>();
        var bytes = 0;
        foreach (var segment in segmenten)
        {
            var grootte = Encoding.UTF8.GetByteCount(segment.Tekst) * 6 + Encoding.UTF8.GetByteCount(segment.Id) + 64; // \uXXXX in het ergste geval
            if (grootte > MaxVerzoekBytes)
            {
                yield return null;
                yield break;
            }

            if (batch.Count == MaxSegmenten || bytes + grootte > MaxVerzoekBytes)
            {
                yield return batch;
                batch = [];
                bytes = 0;
            }

            batch.Add(segment);
            bytes += grootte;
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    /// <summary>De <c>code</c> uit een foutantwoord van de motor (S-P5-103 <c>Error</c>), of null.</summary>
    internal static string? FoutCode(byte[] inhoud)
    {
        try
        {
            return inhoud.Length > 0 && JsonNode.Parse(inhoud) is JsonObject json && json["code"] is JsonValue code && code.TryGetValue<string>(out var tekst) ? tekst : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[] Verzoek(string model, string bron, string doel, IReadOnlyList<MtSegment> batch) => JsonSerializer.SerializeToUtf8Bytes(new JsonObject
    {
        ["model_id"] = model,
        ["source_lang"] = bron,
        ["target_lang"] = doel,
        ["segments"] = new JsonArray(batch.Select(s => (JsonNode)new JsonObject { ["id"] = s.Id, ["text"] = s.Tekst, ["context_before"] = null, ["context_after"] = null }).ToArray()),
        ["options"] = new JsonObject { ["beam_size"] = 4, ["max_length"] = 256 },
    });

    /// <summary>
    /// Valideert het antwoord (F3.5.4): hetzelfde model en dezelfde revisie (beide verplicht, K4), evenveel segmenten met dezelfde ID's in dezelfde volgorde,
    /// per segment alleen <c>id</c> en <c>text</c>, geen lege vertaling van een niet-lege bron, en een lengteverhouding van 0,5 tot 2,0
    /// (per segment vanaf 20 tekens bron, en over de hele batch). Null bij elke afwijking: dan is de taak mislukt, geen vertaling.
    /// </summary>
    internal static IReadOnlyList<MtSegment>? Lees(byte[] inhoud, IReadOnlyList<MtSegment> batch, MtStatus status)
    {
        try
        {
            if (JsonNode.Parse(inhoud) is not JsonObject json || json["segments"] is not JsonArray lijst || lijst.Count != batch.Count
                || json["model_id"]?.GetValue<string>() != status.ModelId || json["revision"]?.GetValue<string>() is not { } revisie || revisie != status.Revisie)
            {
                return null;
            }

            var uit = new List<MtSegment>(batch.Count);
            double bronTotaal = 0, doelTotaal = 0;
            for (var i = 0; i < batch.Count; i++)
            {
                if (lijst[i] is not JsonObject segment || segment.Count != 2 || segment["id"]?.GetValue<string>() != batch[i].Id
                    || segment["text"]?.GetValue<string>() is not { } tekst)
                {
                    return null;
                }

                var bron = batch[i].Tekst.Trim().Length;
                var doel = tekst.Trim().Length;
                if ((bron > 0 && doel == 0) || (bron >= 20 && (doel < bron * 0.5 || doel > bron * 2.0)))
                {
                    return null;
                }

                bronTotaal += bron;
                doelTotaal += doel;
                uit.Add(new MtSegment(batch[i].Id, tekst));
            }

            return bronTotaal >= 20 && (doelTotaal < bronTotaal * 0.5 || doelTotaal > bronTotaal * 2.0) ? null : uit;
        }
        catch (Exception fout) when (fout is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private string? LeesGeheim()
    {
        var inhoud = geheimen.Lees(GeheimNaam, MaxGeheim + 2);
        var tekst = inhoud is null ? null : Encoding.ASCII.GetString(inhoud).Trim();
        return tekst is { Length: >= MinGeheim and <= MaxGeheim } ? tekst : null;
    }

    private async Task<(MtStatus Status, Uri? Basis, string? Geheim)> ControleerAsync(CancellationToken annulering)
    {
        var instellingen = schakelaars.Vertaling;
        if (instellingen is not { TranslationEnabled: true })
        {
            return (new("uit", "vertalen_uit"), null, null);
        }

        if (!instellingen.AttributionAccepted)
        {
            // B03-044: zonder akkoord met de naamsvermelding van het model (CC-BY 4.0) wordt er niet vertaald.
            return (new("uit", "naamsvermelding_ontbreekt"), null, null);
        }

        switch (instellingen.Engine)
        {
            case "mt_app":
                break;
            case "ollama":
                // De experimentele taalmodelroute: zonder gemeten budget (JLT-28) altijd uit; in deze stap geen aanroep.
                return (new("uit", instellingen.EnableExperimentalLlmRoute ? "geen_gemeten_budget" : "experimentele_route_uit"), null, null);
            default:
                return (new("uit", "geen_motor"), null, null);
        }

        if (LokaalAdres.Basis(instellingen.EngineUrl, out var reden) is not { } basis)
        {
            return (new("geweigerd", reden), null, null);
        }

        var vastgelegd = instellingen.EngineModelSha256?.Trim().ToLowerInvariant();
        if (vastgelegd is not { Length: 64 } || !vastgelegd.All(char.IsAsciiHexDigitLower))
        {
            return (new("geweigerd", "model_niet_vastgelegd"), null, null);
        }

        string? geheim;
        try
        {
            geheim = LeesGeheim();
        }
        catch (JlException)
        {
            return (new("onbereikbaar", "geheim_niet_beschikbaar", RetryAfterSeconden: 30), null, null);
        }

        if (geheim is null)
        {
            return (new("uit", "geen_geheim"), null, null);
        }

        var ready = await vervoer.StuurAsync(new ModelAppVerzoek(basis, "GET", "/readyz"), annulering).ConfigureAwait(false);
        if (ready.Fout is "adres_geweigerd" or "doorverwijzing" or "verzoek_ongeldig")
        {
            return (new("geweigerd", ready.Fout), null, null);
        }

        if (!ready.Gelukt)
        {
            return (new("onbereikbaar", ready.Fout ?? "niet_ready", RetryAfterSeconden: ready.RetryAfterSeconden), null, null);
        }

        var modellen = await vervoer.StuurAsync(new ModelAppVerzoek(basis, "GET", "/translate/v1/models", Geheim: geheim), annulering).ConfigureAwait(false);
        if (modellen.Fout is "adres_geweigerd" or "doorverwijzing" or "verzoek_ongeldig")
        {
            return (new("geweigerd", modellen.Fout), null, null);
        }

        if (modellen.Status is 401 or 403)
        {
            return (new("geweigerd", "geheim_geweigerd"), null, null);
        }

        if (!modellen.Gelukt)
        {
            return (new("onbereikbaar", modellen.Fout ?? "motor_fout", RetryAfterSeconden: modellen.RetryAfterSeconden), null, null);
        }

        return (KiesModel(modellen.Inhoud, vastgelegd), basis, geheim);
    }

    /// <summary>Het model voor en-nl met een toegestane licentie (nooit NC) en precies de vastgelegde <c>artifact_sha256</c>.</summary>
    internal static MtStatus KiesModel(byte[] inhoud, string vastgelegd)
    {
        try
        {
            if (JsonNode.Parse(inhoud)?["models"] is not JsonArray lijst)
            {
                return new("onbereikbaar", "antwoord_ongeldig");
            }

            var paar = lijst.OfType<JsonObject>().Where(m => m["pair"]?.GetValue<string>() == "en-nl").ToList();
            if (paar.Count == 0)
            {
                return new("geweigerd", "taalpaar_ontbreekt");
            }

            var toegestaan = paar.Where(m => m["license"]?.GetValue<string>() is { } l && !l.Contains("NC", StringComparison.OrdinalIgnoreCase)
                && _licenties.Contains(l, StringComparer.OrdinalIgnoreCase)).ToList();
            if (toegestaan.Count == 0)
            {
                return new("geweigerd", "model_licentie");
            }

            var model = toegestaan.FirstOrDefault(m => string.Equals(m["artifact_sha256"]?.GetValue<string>(), vastgelegd, StringComparison.Ordinal));
            if (model?["id"]?.GetValue<string>() is not { Length: > 0 and <= 200 } id)
            {
                return new("geweigerd", "model_sha256_afwijkend");
            }

            return new("beschikbaar", "klaar", id, model["revision"]?.GetValue<string>());
        }
        catch (Exception fout) when (fout is JsonException or InvalidOperationException or FormatException)
        {
            return new("onbereikbaar", "antwoord_ongeldig");
        }
    }

    /// <summary>
    /// De stand voor de beheerroute (F3.5.2 route 12): <c>state</c> in de woorden van het bouwplan (<c>uit|klaar|degraded</c>), daarnaast
    /// <c>availability</c> (<c>uit|beschikbaar|onbereikbaar|geweigerd</c>) en de reden. Van het geheim alleen of het er is en de laatste 4 tekens.
    /// </summary>
    public async Task<JsonObject> StandAsync(DateTimeOffset nu, CancellationToken annulering)
    {
        var status = await StatusAsync(annulering).ConfigureAwait(false);
        var instellingen = schakelaars.Vertaling;
        (bool Ingesteld, string? Laatste4) geheim;
        try
        {
            geheim = Geheim;
        }
        catch (JlException)
        {
            geheim = (false, null);
        }

        return new JsonObject
        {
            ["state"] = status.Stand switch { "beschikbaar" => "klaar", "uit" => "uit", _ => "degraded" },
            ["availability"] = status.Stand,
            ["reason"] = status.Reden,
            ["engine"] = instellingen is { TranslationEnabled: true, Engine: "mt_app" or "ollama" } ? instellingen.Engine : "none",
            ["experimental_llm_route"] = instellingen?.EnableExperimentalLlmRoute ?? false,
            ["url_host"] = LokaalAdres.Basis(instellingen?.EngineUrl, out _)?.Host,
            ["secret_set"] = geheim.Ingesteld,
            ["secret_last4"] = geheim.Laatste4,
            ["models"] = status.ModelId is null ? new JsonArray() : new JsonArray(new JsonObject
            {
                ["id"] = status.ModelId,
                ["pair"] = "en-nl",
                ["revision"] = status.Revisie,
                ["artifact_sha256"] = instellingen?.EngineModelSha256?.Trim().ToLowerInvariant(),
            }),
            ["last_check"] = nu.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>
/// N1: de motorstand voor gebruikersroutes (route 1, route 12 zonder beheerrecht). Hooguit één live controle per <see cref="Ttl"/>
/// (er loopt er nooit meer dan één tegelijk) en nooit langer dan <see cref="MaxWacht"/> wachten: een hangende motor houdt geen
/// itempagina op en paginaverversingen vermenigvuldigen het verkeer naar de motor niet.
/// </summary>
internal sealed class MotorStandCache(IMtVertaalClient motor, TimeProvider klok)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan MaxWacht = TimeSpan.FromSeconds(1);

    private readonly Lock _slot = new();
    private Task<MtStatus>? _controle;
    private DateTimeOffset _gestart;

    /// <summary>De stand (<c>uit|klaar|degraded</c>), of <c>onbekend</c> als de controle faalt of niet binnen <see cref="MaxWacht"/> klaar is.</summary>
    public async Task<string> StandAsync(CancellationToken annulering)
    {
        Task<MtStatus> controle;
        lock (_slot)
        {
            var nu = klok.GetUtcNow();
            if (_controle is null || (_controle.IsCompleted && nu - _gestart >= Ttl))
            {
                // Los van het verzoek: de time-outs van de vervoerder begrenzen de controle; een afgebroken pagina breekt hem niet af.
                _controle = Task.Run(() => motor.StatusAsync(CancellationToken.None), CancellationToken.None);
                _gestart = nu;
            }

            controle = _controle;
        }

        try
        {
            var status = await controle.WaitAsync(MaxWacht, annulering).ConfigureAwait(false);
            return status.Stand switch { "beschikbaar" => "klaar", "uit" => "uit", _ => "degraded" };
        }
        catch (Exception fout) when (fout is not OperationCanceledException || !annulering.IsCancellationRequested)
        {
            return "onbekend";
        }
    }
}
