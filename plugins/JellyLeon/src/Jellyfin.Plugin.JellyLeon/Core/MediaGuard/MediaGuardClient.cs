using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>Wat Jelly Leon over MediaGuard weet. Alles behalve <see cref="Ok"/> betekent: geen uitspraak, dus geen batch.</summary>
internal enum MgStatus
{
    /// <summary>Geen weg naar MediaGuard of nog niet gemeten.</summary>
    Onbekend,

    /// <summary>Rol viewer bevestigd en de laatste meting is gelukt.</summary>
    Ok,

    /// <summary>De rol is niet viewer: fail-closed, er wordt niets meer opgevraagd tot de volgende rolcontrole.</summary>
    Geweigerd,

    /// <summary>MediaGuard antwoordde niet of niet bruikbaar.</summary>
    Onbereikbaar,
}

/// <summary>Eén encoder-lane uit <c>/app/status</c> (alleen de vier velden van de witte lijst).</summary>
internal sealed record MgLane(string Lane, int? Running, int? Slots, bool? Paused);

/// <summary>
/// Momentopname van de ene viewerclient; onveranderlijk, zodat lezers nooit een half beeld zien. <see cref="Noodstop"/> komt
/// uit <c>/api/v1/status</c> (S-G4-17; null = niet gemeten); <c>true</c> zet al het batchwerk stil. <see cref="InEncode"/>
/// zijn de bestanden die MediaGuard nu encodeert of verifieert, alleen als <see cref="MediaGuardClient.BestandSleutel"/>.
/// </summary>
internal sealed record MgBeeld(
    MgStatus Status,
    string Reden,
    DateTimeOffset? GemetenOp,
    bool? EncoderBereikbaar,
    IReadOnlyList<MgLane> Lanes,
    bool? KijkpauzeActief,
    bool? ServerVerbonden,
    string? ServerSoort,
    bool? Noodstop = null,
    IReadOnlyList<string>? InEncode = null,
    MgBronnen? Bronnen = null,
    MgMogelijkheden? Mogelijkheden = null)
{
    /// <summary>Encodeert of verifieert MediaGuard dit bestand nu?</summary>
    public bool Encodeert(string pad) => InEncode is { Count: > 0 } lijst && lijst.Contains(MediaGuardClient.BestandSleutel(pad), StringComparer.Ordinal);

    public static MgBeeld Zonder(MgStatus status, string reden, DateTimeOffset? gemetenOp = null) =>
        new(status, reden, gemetenOp, null, [], null, null, null);
}

/// <summary>Eén DV-afspeelbevestiging van MediaGuard: alleen de keten en het DV-profiel (S-G4-42).</summary>
internal sealed record MgDvKeten(string? Client, string? Server, string? Container, string? Codec, int? DvProfile);

/// <summary>
/// De bronnen van MediaGuard (<c>encoding/resources</c>, B03-064, elke 5 minuten): plekken per baan, CPU-aandeel en stille uren
/// (alleen "HH:MM"). Null = niet gemeten of onbruikbaar.
/// </summary>
internal sealed record MgBronnen(bool? EncoderBereikbaar, int? CpuPlekken, int? GpuPlekken, int? CpuProcent, string? StilVan, string? StilTot, DateTimeOffset GemetenOp);

/// <summary>
/// De mogelijkheden van de encoder (<c>encoding/capabilities</c>, B03-064, G7): de render-node die MediaGuard gebruikt (alleen
/// een geldig render-node-pad, <see cref="Lanenode.IsRendernode"/>) en of zijn GPU-baan aan staat. Null = niet gemeten of onbruikbaar.
/// </summary>
internal sealed record MgMogelijkheden(bool? Beschikbaar, string? RenderNode, bool? GpuAan, DateTimeOffset GemetenOp);

/// <summary>
/// De ene MediaGuard-viewerclient van de plugin (B03-009, contract 1.3 §2.3, ADR-0034). Alleen rol viewer (controle via
/// <c>auth/me</c> bij de start en daarna elk uur; een andere rol is fail-closed), alleen routes en velden van de witte
/// lijst, alleen lezen. Ruwe antwoorden verlaten deze klasse niet: ze worden niet gelogd en niet bewaard.
/// </summary>
internal sealed partial class MediaGuardClient : IDisposable
{
    /// <summary>Interval van de poller in seconden (plan §10.5: <c>MediaGuard.PollSeconds</c>).</summary>
    public const int PollSeconds = 20;

    /// <summary>Interval van de rol- en koppelcontrole in minuten (plan §10.5: <c>MediaGuard.LinkCheckMinutes</c>).</summary>
    public const int LinkCheckMinutes = 60;

    /// <summary>Wachttijd na 401, 429 zonder <c>Retry-After</c> of een tijdslimiet; een <c>Retry-After</c> wordt volledig gevolgd.</summary>
    public const int StandaardWachtSeconden = 60;

    /// <summary>Alleen een bovengrens tegen overloop van de datum (een jaar); in de praktijk volgt de client Retry-After volledig.</summary>
    public const int MaxWachtSeconden = 31_536_000;

    /// <summary>De ondertitelmeting (S-G3-07) is na zoveel uur verouderd en telt dan als onbekend.</summary>
    public const int OndertitelsGeldigUren = 3;

    /// <summary>Hooguit zoveel vervangtransacties per ronde; de rest volgt de volgende ronde.</summary>
    public const int MaxTransacties = 10;

    /// <summary>Interval van <c>encoding/resources</c> in minuten (B03-064); ook de herkansing van <c>encoding/capabilities</c> na een mislukte meting.</summary>
    public const int BronnenMinuten = 5;

    private readonly IMediaGuardVervoer _vervoer;
    private readonly TimeProvider _klok;
    private readonly ConcurrentDictionary<string, int> _aanroepen = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _slot = new(1, 1);
    private volatile MgBeeld _beeld = MgBeeld.Zonder(MgStatus.Onbekend, "nog_niet_gemeten");
    private DateTimeOffset? _rolGecontroleerd;
    private bool _rolViewer;
    private JsonObject? _server;
    private long? _laatsteEvent;
    private const int MaxOnthouden = 1000;
    private readonly ConcurrentDictionary<string, long> _transacties = new(StringComparer.Ordinal);
    private DateTimeOffset _wachtTot = DateTimeOffset.MinValue;
    private volatile MgOndertitels? _ondertitels;
    private volatile bool _sleutelAfgewezen;
    private MgBronnen? _bronnen;
    private DateTimeOffset? _bronnenPoging;
    private MgMogelijkheden? _mogelijkheden;
    private DateTimeOffset? _mogelijkhedenPoging;
    private volatile bool _mogelijkhedenVernieuwen = true;

    public MediaGuardClient(IMediaGuardVervoer vervoer, TimeProvider klok)
    {
        _vervoer = vervoer;
        _klok = klok;
    }

    public void Dispose() => _slot.Dispose();

    /// <summary>
    /// Na elke <c>recovery.committed</c> van MediaGuard: de <see cref="BestandSleutel"/> van het vervangen bestand. Het pad zelf
    /// verlaat de client niet. De eerste ronde legt alleen het beginpunt vast (oudere events tellen niet).
    /// </summary>
    public event Action<string>? Vervangen;

    /// <summary>
    /// De vergelijkingssleutel van een bestand: sha256 van "map/bestandsnaam". MediaGuard en Jelly Leon zien dezelfde mediamap
    /// onder een ander koppelpunt; de laatste map en de bestandsnaam zijn wel gelijk. Zo blijft er geen pad in het geheugen.
    /// </summary>
    public static string BestandSleutel(string pad)
    {
        ArgumentNullException.ThrowIfNull(pad);
        var delen = pad.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var staart = string.Join('/', delen.TakeLast(2));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(staart)));
    }

    /// <summary>Gets de laatste momentopname.</summary>
    public MgBeeld Beeld => _beeld;

    /// <summary>Zet het beeld van buitenaf: de nagebootste bron voor de noodstop (S-G1-36) tot de viewerclient hem leest (S-G1-50).</summary>
    internal void ZetBeeld(MgBeeld beeld) => _beeld = beeld;

    /// <summary>
    /// Gets de laatste ondertitelmeting (S-G3-07). Zonder bruikbaar beeld, zonder meting of na <see cref="OndertitelsGeldigUren"/>
    /// uur is het antwoord "onbekend": nooit een oud antwoord als vers.
    /// </summary>
    public MgOndertitels Ondertitels => _beeld.Status != MgStatus.Ok
        ? MgOndertitels.Zonder(_beeld.Status, _beeld.Reden, _beeld.GemetenOp)
        : _ondertitels is { GemetenOp: DateTimeOffset op } meting && _klok.GetUtcNow() - op < TimeSpan.FromHours(OndertitelsGeldigUren)
            ? meting
            : MgOndertitels.Zonder(MgStatus.Onbekend, "nog_niet_gemeten");

    /// <summary>Na <c>media.gpu_lane.configured</c>: de volgende ronde leest <c>encoding/capabilities</c> opnieuw (G7).</summary>
    public void VernieuwMogelijkheden() => _mogelijkhedenVernieuwen = true;

    /// <summary>Gets a value indicating whether er een weg naar MediaGuard is (anders hoeft niemand te pollen).</summary>
    public bool HeeftVervoer => _vervoer.Beschikbaar;

    /// <summary>Gets het aantal aanroepen per route-ID sinds de start (alleen tellers, geen inhoud).</summary>
    public IReadOnlyDictionary<string, int> Aanroepen => _aanroepen;

    /// <summary>
    /// Eén ronde: rolcontrole als die aan de beurt is, daarna de leesroutes. Gooit nooit; de uitkomst staat in <see cref="Beeld"/>.
    /// Met <paramref name="ondertitels"/> (module Subtitles aan) leest dezelfde ronde ook het beleid, zo vaak als de
    /// rolcontrole; de uitkomst staat in <see cref="Ondertitels"/>.
    /// </summary>
    public async Task VerversAsync(CancellationToken annulering, bool ondertitels = false)
    {
        await _slot.WaitAsync(annulering).ConfigureAwait(false);
        try
        {
            var beeld = await MeetAsync(ondertitels, annulering).ConfigureAwait(false);

            // EX16: een 401 blijft "sleutel_geweigerd" tot een meting weer slaagt; de Hub maakt uit de status unknown het incident.
            _sleutelAfgewezen &= beeld.Status != MgStatus.Ok;
            _beeld = _sleutelAfgewezen ? beeld with { Reden = "sleutel_geweigerd" } : beeld;
        }
        finally
        {
            _slot.Release();
        }
    }

    private async Task<MgBeeld> MeetAsync(bool ondertitels, CancellationToken annulering)
    {
        var nu = _klok.GetUtcNow();
        if (!_vervoer.Beschikbaar)
        {
            return MgBeeld.Zonder(MgStatus.Onbekend, "geen_route_via_hub", nu);
        }

        if (nu < _wachtTot)
        {
            return MgBeeld.Zonder(MgStatus.Onbereikbaar, "wacht_op_retry_after", nu);
        }

        try
        {
            var rolAanDeBeurt = _rolGecontroleerd is not DateTimeOffset laatst || nu - laatst >= TimeSpan.FromMinutes(LinkCheckMinutes);
            if (rolAanDeBeurt)
            {
                _rolViewer = false;
                _server = null;
                var ik = await LeesAsync(MediaGuardWitteLijst.AuthMe, annulering).ConfigureAwait(false);
                if (ik is null)
                {
                    return MgBeeld.Zonder(MgStatus.Onbereikbaar, "auth_me_mislukt", nu);
                }

                _rolGecontroleerd = nu;
                _rolViewer = Tekst(ik["role"]) == "viewer";
            }

            if (!_rolViewer)
            {
                // Fail-closed: geen enkele andere aanroep tot de volgende rolcontrole (volgende start of over een uur).
                return MgBeeld.Zonder(MgStatus.Geweigerd, "rol_niet_viewer", nu);
            }

            if (rolAanDeBeurt)
            {
                // Koppelstatus hooguit elk uur; zonder module Subtitles alleen de vier koppelvelden.
                // shortcut: gaat Subtitles binnen het uur aan, dan wachten de ondertitelvelden op de volgende rolcontrole (hooguit een uur).
                _server = await LeesAsync(MediaGuardWitteLijst.MediaserverStatus, annulering, ondertitels ? null : MediaGuardWitteLijst.KoppelVelden).ConfigureAwait(false);
            }

            var app = await LeesAsync(MediaGuardWitteLijst.AppStatus, annulering).ConfigureAwait(false);
            if (app is null)
            {
                return MgBeeld.Zonder(MgStatus.Onbereikbaar, "app_status_mislukt", nu);
            }

            // F6 (S-G4-17): de noodstop en de bestanden in encode of verificatie. Zonder antwoord geen uitspraak, dus geen batch.
            var status = await LeesAsync(MediaGuardWitteLijst.Status, annulering).ConfigureAwait(false);
            if (WaarOnwaar(status?["emergency_stop"]?["active"]) is not bool noodstop)
            {
                return MgBeeld.Zonder(MgStatus.Onbereikbaar, "status_mislukt", nu);
            }

            var inEncode = new List<string>();
            foreach (var route in MediaGuardWitteLijst.EncodingJobs)
            {
                if ((await LeesAsync(route, annulering).ConfigureAwait(false))?["items"] is not JsonArray jobs)
                {
                    return MgBeeld.Zonder(MgStatus.Onbereikbaar, "encoding_jobs_mislukt", nu);
                }

                inEncode.AddRange(jobs.Select(j => Tekst(j?["source_path"])).OfType<string>().Select(BestandSleutel));
            }

            await LeesEventsAsync(annulering).ConfigureAwait(false);
            if (ondertitels && (rolAanDeBeurt || _ondertitels is not { Status: MgStatus.Ok }))
            {
                _ondertitels = await LeesOndertitelsAsync(annulering).ConfigureAwait(false);
            }

            await LeesBudgetAsync(nu, annulering).ConfigureAwait(false);
            var lanes = new List<MgLane>();
            foreach (var lane in app["encoder"]?["lanes"] as JsonArray ?? [])
            {
                if (Tekst(lane?["lane"]) is string naam)
                {
                    lanes.Add(new MgLane(naam, Getal(lane?["running"]), Getal(lane?["slots"]), WaarOnwaar(lane?["paused"])));
                }
            }

            return new MgBeeld(
                MgStatus.Ok,
                "gemeten",
                nu,
                WaarOnwaar(app["encoder"]?["reachable"]),
                lanes,
                WaarOnwaar(_server?["hold"]?["active"]),
                WaarOnwaar(_server?["connected"]),
                Tekst(_server?["kind"]),
                noodstop,
                inEncode.Distinct(StringComparer.Ordinal).ToList(),
                _bronnen,
                _mogelijkheden);
        }
        catch (OperationCanceledException) when (annulering.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // De poller mag de server nooit laten stoppen; elke fout wordt "onbereikbaar".
        catch (Exception)
#pragma warning restore CA1031
        {
            return MgBeeld.Zonder(MgStatus.Onbereikbaar, "vervoer_fout", nu);
        }
    }

    /// <summary>
    /// Vraagt één route op en geeft alleen de velden van de witte lijst terug; <c>null</c> bij elk onbruikbaar antwoord. Een
    /// route buiten de lijst of zonder veldenlijst wordt geweigerd vóór het vervoer iets ziet. Internal voor de tests.
    /// </summary>
    internal async Task<JsonObject?> LeesAsync(MgRoute route, CancellationToken annulering, IReadOnlyList<string>? velden = null)
    {
        if (!MediaGuardWitteLijst.Bevat(route) || !route.Bruikbaar || route.Pad.Contains('{', StringComparison.Ordinal)
            || (velden is not null && (velden.Count == 0 || velden.Except(route.Velden, StringComparer.Ordinal).Any())))
        {
            throw new InvalidOperationException("Deze MediaGuard-route staat niet op de witte lijst: " + route.Id);
        }

        var nu = _klok.GetUtcNow();
        if (nu < _wachtTot)
        {
            return null;
        }

        _aanroepen.AddOrUpdate(route.Id, 1, (_, n) => n + 1);
        MgAntwoord antwoord;
        try
        {
            antwoord = await _vervoer.VraagAsync(route, annulering).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is TimeoutException || (fout is OperationCanceledException && !annulering.IsCancellationRequested))
        {
            Wacht(nu, null);
            throw;
        }

        if (antwoord.Status is 401 or 403 or 429)
        {
            // 403: de sleutel mag deze leesroute niet (beperkte scope of rol); net zo fail-closed als een afgewezen sleutel.
            _sleutelAfgewezen |= antwoord.Status is 401 or 403;
            // Fail-closed: geen enkele route tot het einde van de wachttijd, ook niet de volgende pollronde.
            Wacht(nu, antwoord.RetryAfter);
            return null;
        }

        if (antwoord.Status != 200 || antwoord.Body.Length == 0 || antwoord.Body.Length > Fouten.MaxBodyBytes)
        {
            return null;
        }

        try
        {
            // Een lijst als antwoord (encoding/jobs, events/recent) heet voor de veldenlijst "items".
            var ruw = JsonNode.Parse(antwoord.Body.Span);
            return MediaGuardWitteLijst.Filter(ruw is JsonArray ? new JsonObject { ["items"] = ruw } : ruw, velden ?? route.Velden);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Wacht(DateTimeOffset nu, TimeSpan? retryAfter)
    {
        var seconden = retryAfter is { } r ? Math.Clamp(r.TotalSeconds, 1, MaxWachtSeconden) : StandaardWachtSeconden;
        var tot = nu.AddSeconds(seconden);
        if (tot > _wachtTot)
        {
            _wachtTot = tot;
        }
    }

    /// <summary>
    /// Het GPU-budget (B03-064): <c>encoding/resources</c> elke <see cref="BronnenMinuten"/> minuten en <c>encoding/capabilities</c>
    /// bij de start en na <see cref="VernieuwMogelijkheden"/> (bij een mislukte meting opnieuw na <see cref="BronnenMinuten"/>
    /// minuten). Een mislukte bronnenmeting laat de vorige staan; een mislukte route verstoort de rest van de ronde niet.
    /// </summary>
    private async Task LeesBudgetAsync(DateTimeOffset nu, CancellationToken annulering)
    {
        var interval = TimeSpan.FromMinutes(BronnenMinuten);
        if (_bronnenPoging is not DateTimeOffset b || nu - b >= interval)
        {
            _bronnenPoging = nu;
            if (await LeesVeiligAsync(MediaGuardWitteLijst.EncodingResources, annulering).ConfigureAwait(false) is { } r)
            {
                _bronnen = new MgBronnen(
                    WaarOnwaar(r["encoder_reachable"]),
                    Getal(r["desired"]?["cpu_workers"]),
                    Getal(r["desired"]?["gpu_workers"]),
                    Getal(r["cpu_percent"]),
                    Klokuur(r["desired"]?["quiet_start"]),
                    Klokuur(r["desired"]?["quiet_end"]),
                    nu);
            }
        }

        if (_mogelijkhedenVernieuwen || (_mogelijkheden is null && (_mogelijkhedenPoging is not DateTimeOffset m || nu - m >= interval)))
        {
            _mogelijkhedenVernieuwen = false;
            _mogelijkhedenPoging = nu;
            // Mislukt = onbekend (G7 neemt dan niets aan) en over BronnenMinuten opnieuw; nooit een oude node als actueel.
            var c = await LeesVeiligAsync(MediaGuardWitteLijst.EncodingCapabilities, annulering).ConfigureAwait(false);
            var pad = Tekst(c?["capabilities"]?["render_node"]?["path"]);
            _mogelijkheden = c is null ? null : new MgMogelijkheden(
                WaarOnwaar(c["available"]),
                Lanenode.IsRendernode(pad) ? pad : null,
                WaarOnwaar(c["capabilities"]?["lanes"]?["gpu"]?["enabled"]),
                nu);
        }
    }

    private async Task<JsonObject?> LeesVeiligAsync(MgRoute route, CancellationToken annulering)
    {
        try
        {
            return await LeesAsync(route, annulering).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (annulering.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Een storing in een budgetroute mag de rest van de ronde niet verstoren.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static string? Klokuur(JsonNode? node) => Tekst(node) is string t && KlokuurPatroon().IsMatch(t) ? t : null;

    [GeneratedRegex(@"\A([01][0-9]|2[0-3]):[0-5][0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex KlokuurPatroon();

    /// <summary>
    /// Beleid (NL gewenst) en ondertitelbron voor de beslisregels van module Subtitles. Een mislukte
    /// route geeft "onbekend" en laat het beeld van de andere routes ongemoeid. Alleen aanroepen met rol viewer.
    /// </summary>
    private async Task<MgOndertitels> LeesOndertitelsAsync(CancellationToken annulering)
    {
        var nu = _klok.GetUtcNow();
        try
        {
            var beleid = await LeesAsync(MediaGuardWitteLijst.PolicyEffective, annulering).ConfigureAwait(false);
            if (beleid is null || _server is null)
            {
                return MgOndertitels.Zonder(MgStatus.Onbereikbaar, "ondertitels_mislukt", nu);
            }

            // shortcut: de werklijst (searched_at) wordt niet gelezen; provider_id is een intern arr-ID, geen Tmdb/Tvdb. VERSIE 2: koppelen via /library.
            return new MgOndertitels(MgStatus.Ok, "gemeten", nu, WaarOnwaar(beleid["config"]?["audio"]?["nl_subtitles_wanted"]), Tekst(_server["subtitles"]?["source"]), new Dictionary<string, DateTimeOffset>());
        }
        catch (OperationCanceledException) when (annulering.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Een storing in deze routes mag het beeld van de andere routes niet verstoren.
        catch (Exception)
#pragma warning restore CA1031
        {
            return MgOndertitels.Zonder(MgStatus.Onbereikbaar, "ondertitels_vervoer_fout", nu);
        }
    }

    /// <summary>
    /// Nieuwe <c>recovery.committed</c>-events sinds de vorige ronde: per event het eindpad van de transactie, als sleutel naar
    /// <see cref="Vervangen"/>. Mislukt een transactie, dan begint de volgende ronde bij dat event. Een mislukte eventroute
    /// slaat alleen deze ronde over.
    /// shortcut: alleen de laatste 100 events per ronde (elke 20 s); meer vervangingen in 20 s worden gemist (Jellyfin ziet de mtime dan zelf).
    /// </summary>
    private async Task LeesEventsAsync(CancellationToken annulering)
    {
        if ((await LeesAsync(MediaGuardWitteLijst.EventsRecent, annulering).ConfigureAwait(false))?["items"] is not JsonArray lijst)
        {
            return;
        }

        var events = lijst.Select(e => (Id: Lang(e?["id"]), Topic: Tekst(e?["topic"]), Txn: Lang(e?["payload"]?["transaction_id"])))
            .Where(e => e.Id is > 0).OrderBy(e => e.Id).ToList();
        if (events.Count == 0)
        {
            return;
        }

        var tot = events[^1].Id!.Value;
        if (_laatsteEvent is long basis)
        {
            var gedaan = 0;
            foreach (var e in events.Where(e => e.Id > basis && e.Topic == "recovery.committed" && e.Txn is > 0))
            {
                var txn = gedaan < MaxTransacties
                    ? await LeesAsync(MediaGuardWitteLijst.RecoveryTransaction.MetId(e.Txn!.Value), annulering).ConfigureAwait(false)
                    : null;
                if (txn is null)
                {
                    tot = e.Id!.Value - 1;
                    break;
                }

                gedaan++;
                if (Tekst(txn["final_path"]) is string pad)
                {
                    var sleutel = BestandSleutel(pad);
                    if (_transacties.Count >= MaxOnthouden)
                    {
                        _transacties.Clear(); // shortcut: grof begrensd geheugen; een vergeten transactie betekent hooguit een volledige controle extra
                    }

                    _transacties[sleutel] = e.Txn!.Value;
                    Vervangen?.Invoke(sleutel);
                }
            }
        }

        _laatsteEvent = Math.Max(tot, _laatsteEvent ?? tot);
    }

    /// <summary>
    /// Het moment van een doorstane vrijgavecontrole van MediaGuard voor het vervangen bestand met deze sleutel, of null: alleen als
    /// de status <c>passed</c> is én de controles <c>volledige-decode</c> en <c>ongewijzigd-sinds-activatie</c> beide doorstaan zijn.
    /// Leest alleen de witte-lijstroute <see cref="MediaGuardWitteLijst.QuarantaineLijst"/>; elk onbruikbaar antwoord geeft null.
    /// </summary>
    public async Task<DateTimeOffset?> VrijgaveAsync(string sleutel, CancellationToken annulering)
    {
        if (!_transacties.TryGetValue(sleutel, out var txn))
        {
            return null;
        }

        try
        {
            var rij = ((await LeesAsync(MediaGuardWitteLijst.QuarantaineLijst, annulering).ConfigureAwait(false))?["items"] as JsonArray)?
                .FirstOrDefault(i => Lang(i?["transaction_id"]) == txn)?["release_check"];
            var controles = (rij?["checks"] as JsonArray)?.Where(c => WaarOnwaar(c?["passed"]) == true).Select(c => Tekst(c?["name"])).ToHashSet(StringComparer.Ordinal);
            return Tekst(rij?["status"]) == "passed" && controles is not null && controles.Contains("volledige-decode") && controles.Contains("ongewijzigd-sinds-activatie")
                && DateTimeOffset.TryParse(Tekst(rij?["checked_at"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment)
                ? moment : null;
        }
        catch (OperationCanceledException) when (annulering.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Geen antwoord van MediaGuard is "niet vrijgegeven": dan volgt gewoon de volledige controle.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>
    /// De DV-afspeelbevestigingen van MediaGuard (S-G4-42), alleen gelezen. <c>null</c> = onbekend: geen weg, rol niet viewer,
    /// geen of onbruikbaar antwoord. Nooit een lege lijst als MediaGuard niet antwoordde.
    /// </summary>
    public async Task<IReadOnlyList<MgDvKeten>?> DvBevestigingenAsync(CancellationToken annulering)
    {
        if (!_vervoer.Beschikbaar || _beeld.Status != MgStatus.Ok)
        {
            return null;
        }

        try
        {
            if (await LeesAsync(MediaGuardWitteLijst.DvBevestigingen, annulering).ConfigureAwait(false)
                is not { } antwoord)
            {
                return null;
            }

            // Zonder items-lijst (een leeg antwoord geeft ook dat) heeft MediaGuard niets bruikbaars gezegd: onbekend.
            return antwoord["items"] is JsonArray lijst
                ? [.. lijst.Select(i => new MgDvKeten(Tekst(i?["client"]), Tekst(i?["server"]), Tekst(i?["container"]), Tekst(i?["codec"]), Getal(i?["dv_profile"])))]
                : null;
        }
        catch (OperationCanceledException) when (annulering.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Een storing bij MediaGuard is hier "onbekend", nooit een fout op de pagina.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static long? Lang(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<long>(out var getal) ? getal : null;

    private static string? Tekst(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    private static bool? WaarOnwaar(JsonNode? node) => node is JsonValue v
        ? v.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null }
        : null;

    private static int? Getal(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<int>(out var getal) ? getal : null;
}

/// <summary>
/// Health-check <c>mediaguard</c> (contract 1.3 §6): alleen woorden uit een vaste lijst, nooit inhoud van MediaGuard.
/// Zolang geen actieve module batchwerk heeft is "onbekend" geen probleem; anders is het eerlijk <c>unknown</c>.
/// </summary>
internal sealed class MediaGuardHealthBron : IHealthBron
{
    private readonly MediaGuardClient _client;
    private readonly ModuleRegistry _modules;

    public MediaGuardHealthBron(MediaGuardClient client, ModuleRegistry modules)
    {
        _client = client;
        _modules = modules;
    }

    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        var beeld = _client.Beeld;
        var nodig = _modules.Actief.Any(m => m.JobTypes.Count > 0);
        var status = beeld.Status switch
        {
            MgStatus.Ok => "healthy",
            MgStatus.Geweigerd => "degraded",
            _ => nodig ? "unknown" : "healthy",
        };
#pragma warning disable CA1308 // De koppelwoorden zijn kleine letters in het contract.
        var detail = new JsonObject { ["nodig"] = nodig, ["koppeling"] = beeld.Status.ToString().ToLowerInvariant(), ["reden"] = beeld.Reden };
#pragma warning restore CA1308

        // Zonder weg naar MediaGuard is de vaststelling "geen route" van nu; met een weg telt de leeftijd van de meting.
        var gemeten = _client.HeeftVervoer ? beeld.GemetenOp ?? DateTimeOffset.MinValue.AddYears(2000) : nu;
        yield return ConnectorService.Check("mediaguard", status, gemeten, detail);
    }
}
