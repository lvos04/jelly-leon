using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

namespace Jellyfin.Plugin.JellyLeon.Core.Budget;

/// <summary>De topologieën van plan §10.8, als uitdrukkelijke stand. <see cref="Onbekend"/> neemt niets aan.</summary>
internal enum GpuTopologie
{
    /// <summary>Niet vast te stellen (bijvoorbeeld twee nodes zonder bevestigde D08-toewijzing): alles telt als bezet.</summary>
    Onbekend,

    /// <summary>Arc A310 en UHD 770.</summary>
    TwoGpu,

    /// <summary>Alleen de Arc A310 (iGPU uit in het BIOS): live en MediaGuard delen één kaart.</summary>
    A310Only,

    /// <summary>Alleen de UHD 770: geen AV1-uitvoer.</summary>
    Uhd770Only,

    /// <summary>Eén andere GPU (onder andere de ontwikkelmachine).</summary>
    SingleOther,

    /// <summary>Geen GPU.</summary>
    None,
}

/// <summary>Live-bezetting van dit moment (aantallen, geen sessies). Null van de bron betekent: onbekend.</summary>
internal sealed record LiveBeeld(int HardwareTranscodes, int SoftwareTranscodes);

/// <summary>Levert de live-bezetting; module Devices doet dat via <c>ITranscodeManager</c>. Staat Devices uit: null.</summary>
internal interface ILiveBron
{
    LiveBeeld? Lees();
}

/// <summary>Eén GPU-node van een topologie. <see cref="MediaGuardNode"/>: de MediaGuard-GPU-lane draait (mogelijk) hier.</summary>
internal sealed record GpuNode(string Id, bool Av1Encode, bool MediaGuardNode);

/// <summary>Waar batchwerk mag draaien: de CPU of nergens. Een GPU-node krijgt batch in golf 1 nooit.</summary>
internal sealed record BudgetBesluit(string BatchNode, bool GpuVoorBatch, string Reden);

/// <summary>De keuze voor een live-sessie: een node, of null = upstreamgedrag (nooit een weigering).</summary>
internal sealed record LiveKeuze(string? Node, string Reden);

/// <summary>Eén regel uit A4 §5.2 (samengevat in plan §10.8) met de manier waarop deze klasse hem uitvoert.</summary>
internal sealed record BudgetRegel(string Id, string Regel, string Uitvoering);

/// <summary>
/// De ene budgetbeslisser (B03-018 deel d, plan §10.8, ADR-0018 punt 2 en 3): de enige bron van waarheid over de bezetting
/// van GPU en CPU. Invoer: de live-bezetting (module Devices), de MediaGuard-lanes (de ene poller, alleen gelezen) en de
/// batchvraag van de planner. Hij stuurt MediaGuard nooit aan, weigert nooit een sessie en kent geen vaste rol per kaart:
/// "UHD 770 live, A310 AV1" is een hypothese; live kiest op gemeten ruimte, en zonder meting blijft het upstreamgedrag.
/// </summary>
internal sealed class BudgetBeslisser
{
    /// <summary>Zo lang blijft een lane gereserveerd voor een sessie (plan §10.8: <c>GroupPauseLaneHoldMinutes</c>).</summary>
    public const int GroupPauseLaneHoldMinutes = 30;

    /// <summary>De werkklassen van plan F5.5.2 (<c>WorkClass</c>).</summary>
    public static readonly IReadOnlyList<string> Werkklassen =
    [
        "decode_1080", "decode_2160", "enc_h264_1080", "enc_h264_2160", "enc_hevc_1080", "enc_hevc_2160",
        "enc_av1_1080", "enc_av1_2160", "tm_vpp_1080", "tm_vpp_2160", "tm_ocl_1080", "tm_ocl_2160",
    ];

    /// <summary>De regels G1–G10 (bron: A4 §5.2, samengevat in plan §10.8). Elke regel heeft een eigen test met zijn ID.</summary>
    public static readonly IReadOnlyList<BudgetRegel> Regels =
    [
        new("G1", "live > MediaGuard-AV1 > B03-batch",
            "batch alleen met bekende live-bezetting zonder CPU-transcode en met een vrije MediaGuard-CPU-lane; live telt MediaGuard-plekken mee"),
        new("G2", "rollen UHD 770 / A310 zijn hypotheses; routering volgt gemeten capaciteit",
            "geen vaste rol: live kiest de node met de meeste gemeten ruimte; zonder meting upstreamgedrag"),
        new("G3", "plekbudget per node: MediaGuard-plekken + live op de node <= gemeten capaciteit",
            "ruimte = capaciteit - reserveringen - MediaGuard running op de MediaGuard-node"),
        new("G4", "toelating: eerst een andere geschikte node; nooit /api/v1/app/control",
            "andere node met ruimte; platformpauze via de Hub (MG-P3-10) en verlaging zonder opt-in niet gebouwd; geen MediaGuard-aanroep"),
        new("G5", "harde bovengrens per node; vol -> upstreamgedrag + media.gpu_lane.saturated, nooit weigeren (ADR-0024)",
            "alle geschikte nodes vol: null (upstream) en één event per werkklasse tot er weer ruimte is"),
        new("G6", "batch zonder sessie, met vrije MediaGuard-lane, niet tijdens noodstop, nooit op de MediaGuard-node; GPU pas na D08",
            "batch nooit op een GPU; zolang MediaGuard ergens encodeert geen batch (welk bestand is onbekend: veilige stand)"),
        new("G7", "conflict: MediaGuard op een node die Jelly Leon niet als MediaGuard-node kent",
            "render-node uit encoding/capabilities tegen de bevestigde nodes: conflict -> health degraded, media.gpu_budget.conflict (same_node) en die node telt als MediaGuard-node; zonder meting 'onbekend'"),
        new("G8", "koppelcontrole: mediaserver/status kind=jellyfin en connected",
            "gelezen uit de ene viewerclient (1x per uur); stand gekoppeld, niet_gekoppeld of onbekend; niet_gekoppeld -> media.gpu_budget.conflict (not_linked)"),
        new("G9", "telemetrie media.transcode.started/stopped zonder namen",
            "module Devices meldt ze met ondoorzichtige sessie-ID; de beslisser meldt alleen aantallen"),
        new("G10", "na B14-003 volgen de regels de Hub-reserveringen; zonder Hub de lokale regels",
            "geen Hub-reserveringen in golf 1: de lokale regels zijn de veilige terugval"),
    ];

    private readonly object _slot = new();
    private readonly Dictionary<string, (string Node, DateTimeOffset Tot)> _reserveringen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _verzadigd = new(StringComparer.Ordinal);
    private readonly ILiveBron? _live;
    private readonly Outbox.Outbox? _outbox;
    private readonly Func<GpuTopologie> _topologie;
    private int _verzadigdEvents;

    /// <param name="live">De live-bron (module Devices); zonder bron is de live-bezetting onbekend.</param>
    /// <param name="outbox">Voor <c>media.gpu_lane.saturated</c>.</param>
    /// <param name="topologie">Alleen een test vervangt de vaststelling; standaard uit het aantal render-nodes.</param>
    public BudgetBeslisser(ILiveBron? live = null, Outbox.Outbox? outbox = null, Func<GpuTopologie>? topologie = null)
    {
        _live = live;
        _outbox = outbox;
        _topologie = topologie ?? (() => Bepaal(TelRenderNodes()));
    }

    /// <summary>Gets or sets de G7-stand van de laneplanner: <c>geen</c>, <c>conflict</c> of <c>onbekend</c> (zonder planner of meting).</summary>
    public string Conflict { get; set; } = "onbekend";

    /// <summary>Gets de gemeten live-capaciteit per node (gelijktijdige sessies). Leeg tot F5 meet: dan geen sturing.</summary>
    public IReadOnlyDictionary<string, int> GemetenCapaciteit { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>Gets de topologie van dit moment, afgeleid uit het aantal render-nodes; nooit een aangenomen kaartrol.</summary>
    public GpuTopologie Topologie => _topologie();

    /// <summary>0 nodes: none; 1: single_other; meer (of onleesbaar, &lt; 0): onbekend tot D08 is bevestigd (F5, E18).</summary>
    public static GpuTopologie Bepaal(int renderNodes) => renderNodes switch
    {
        0 => GpuTopologie.None,
        1 => GpuTopologie.SingleOther,
        _ => GpuTopologie.Onbekend,
    };

    public static string Naam(GpuTopologie topologie) => topologie switch
    {
        GpuTopologie.TwoGpu => "two_gpu",
        GpuTopologie.A310Only => "a310_only",
        GpuTopologie.Uhd770Only => "uhd770_only",
        GpuTopologie.SingleOther => "single_other",
        GpuTopologie.None => "none",
        _ => "onbekend",
    };

    /// <summary>
    /// De nodes per topologie. AV1-encode en de MediaGuard-node zijn feiten van plan §10.8 (MediaGuard encodeert AV1 alleen
    /// op de kaart met AV1-encode); bij <c>single_other</c> is AV1 niet bevestigd (dus nee) en deelt MediaGuard de kaart.
    /// </summary>
    public static IReadOnlyList<GpuNode> Nodes(GpuTopologie topologie) => topologie switch
    {
        GpuTopologie.TwoGpu => [new("a310_class", true, true), new("uhd770_class", false, false)],
        GpuTopologie.A310Only => [new("a310_class", true, true)],
        GpuTopologie.Uhd770Only => [new("uhd770_class", false, false)],
        GpuTopologie.SingleOther => [new("gpu", false, true)],
        _ => [],
    };

    /// <summary>Gets de live-bezetting; een bron die faalt telt als onbekend (dus bezet).</summary>
    public LiveBeeld? Live
    {
        get
        {
            try
            {
                return _live?.Lees();
            }
#pragma warning disable CA1031 // Niet te meten is onbekend: de beslisser gedraagt zich dan als "bezet".
            catch (Exception)
#pragma warning restore CA1031
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Waar mag batch draaien (regels G1 en G6)? Nooit op een GPU. Op de CPU alleen met bekende live-bezetting zonder
    /// CPU-transcode, en met een gemeten MediaGuard zonder lopende encode; buiten de NAS (<paramref name="opDeNas"/> onwaar)
    /// is een onbekende MediaGuard geen bezetting, want daar is geen MediaGuard te bewaken.
    /// </summary>
    public static BudgetBesluit VoorBatch(LiveBeeld? live, MgBeeld mediaGuard, bool opDeNas = true)
    {
        if (live is null)
        {
            return new BudgetBesluit("geen", false, "live_onbekend");
        }

        if (live.SoftwareTranscodes > 0)
        {
            return new BudgetBesluit("geen", false, "live_cpu_bezig");
        }

        if (mediaGuard.Status != MgStatus.Ok)
        {
            return opDeNas || mediaGuard.Status != MgStatus.Onbekend
                ? new BudgetBesluit("geen", false, "mediaguard_niet_gemeten")
                : new BudgetBesluit("cpu", false, "gpu_niet_voor_batch_tot_d08");
        }

        if (mediaGuard.Lanes.FirstOrDefault(l => l.Lane == "cpu")?.Running is not int cpu)
        {
            return new BudgetBesluit("geen", false, "mediaguard_lanes_onbekend");
        }

        if (cpu > 0)
        {
            return new BudgetBesluit("geen", false, "mediaguard_cpu_bezig");
        }

        // G6(c): welk bestand MediaGuard encodeert staat niet in de witte lijst; zolang hij ergens encodeert geen batch.
        if (mediaGuard.Lanes.Any(l => l.Running is not 0))
        {
            return new BudgetBesluit("geen", false, "mediaguard_bestand_onbekend");
        }

        return new BudgetBesluit("cpu", false, "gpu_niet_voor_batch_tot_d08");
    }

    /// <summary>Het batchbesluit met de eigen live-bron.</summary>
    public BudgetBesluit VoorBatch(MgBeeld mediaGuard, bool opDeNas) => VoorBatch(Live, mediaGuard, opDeNas);

    /// <summary>
    /// Kiest de node voor een live-sessie (G2–G5). Een lopende reservering houdt dezelfde node (seek, hervatten,
    /// groepspauze). Anders de geschikte node met de meeste gemeten ruimte; zonder meting, zonder geschikte node of als
    /// alles vol is: null, dus upstreamgedrag. Vol meldt één <c>media.gpu_lane.saturated</c> per werkklasse. Nooit weigeren.
    /// </summary>
    public LiveKeuze KiesLive(string sessieSleutel, string werkklasse, MgBeeld mediaGuard, DateTimeOffset nu)
    {
        if (!Werkklassen.Contains(werkklasse, StringComparer.Ordinal))
        {
            return new LiveKeuze(null, "werkklasse_onbekend");
        }

        var topologie = Topologie;
        var nodes = Nodes(topologie);
        var av1 = werkklasse.StartsWith("enc_av1", StringComparison.Ordinal);
        var geschikt = nodes.Where(n => !av1 || n.Av1Encode).ToList();
        lock (_slot)
        {
            Ruim(nu);
            if (_reserveringen.TryGetValue(sessieSleutel, out var vast) && geschikt.Any(n => n.Id == vast.Node))
            {
                _reserveringen[sessieSleutel] = (vast.Node, nu.AddMinutes(GroupPauseLaneHoldMinutes));
                return new LiveKeuze(vast.Node, "reservering");
            }

            if (geschikt.Count == 0)
            {
                return new LiveKeuze(null, nodes.Count == 0 ? "geen_nodes" : "geen_geschikte_node");
            }

            if (geschikt.Any(n => !GemetenCapaciteit.ContainsKey(n.Id)))
            {
                return new LiveKeuze(null, "capaciteit_ongemeten");
            }

            var mgOnbekend = mediaGuard.Status != MgStatus.Ok;
            var keuze = geschikt
                .Select(n => (Node: n, Ruimte: GemetenCapaciteit[n.Id] - Bezet(n, mediaGuard)))
                .Where(k => k.Ruimte > 0)
                .OrderBy(k => k.Node.MediaGuardNode && mgOnbekend) // MediaGuard onbekend: zijn node alleen als overloop.
                .ThenByDescending(k => k.Ruimte)
                .Select(k => k.Node.Id)
                .FirstOrDefault();
            if (keuze is null)
            {
                if (_verzadigd.Add(werkklasse))
                {
                    _verzadigdEvents++;
                    _outbox?.Meld("devices", "media.gpu_lane.saturated", "gpu_lane", Naam(topologie), new JsonObject
                    {
                        ["work_class"] = werkklasse,
                        ["topology"] = Naam(topologie),
                        ["action"] = "upstream",
                    });
                }

                return new LiveKeuze(null, "alle_nodes_vol");
            }

            _verzadigd.Remove(werkklasse);
            _reserveringen[sessieSleutel] = (keuze, nu.AddMinutes(GroupPauseLaneHoldMinutes));
            return new LiveKeuze(keuze, "ruimte");
        }
    }

    /// <summary>Houdt een node vast voor een sessiesleutel (ondoorzichtig), of verlengt de reservering.</summary>
    public void Houd(string sessieSleutel, string node, DateTimeOffset nu)
    {
        lock (_slot)
        {
            Ruim(nu);
            _reserveringen[sessieSleutel] = (node, nu.AddMinutes(GroupPauseLaneHoldMinutes));
        }
    }

    public void GeefVrij(string sessieSleutel)
    {
        lock (_slot)
        {
            _reserveringen.Remove(sessieSleutel);
        }
    }

    /// <summary>Het aantal lopende reserveringen per node.</summary>
    public IReadOnlyDictionary<string, int> Reserveringen(DateTimeOffset nu)
    {
        lock (_slot)
        {
            Ruim(nu);
            return _reserveringen.Values.GroupBy(r => r.Node, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
    }

    /// <summary>G8: is MediaGuard aan een Jellyfin-server gekoppeld? Alleen de velden kind en connected van de witte lijst.</summary>
    public static string Koppeling(MgBeeld mediaGuard) => mediaGuard.ServerVerbonden switch
    {
        null => "onbekend",
        true when string.Equals(mediaGuard.ServerSoort, "jellyfin", StringComparison.Ordinal) => "gekoppeld",
        _ when mediaGuard.ServerSoort is null => "onbekend",
        _ => "niet_gekoppeld",
    };

    public JsonObject Status(MgBeeld mediaGuard, DateTimeOffset nu, bool opDeNas = true)
    {
        var live = Live;
        var besluit = VoorBatch(live, mediaGuard, opDeNas);
        var reserveringen = new JsonObject();
        foreach (var (node, aantal) in Reserveringen(nu).OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            reserveringen[node] = aantal;
        }

        int verzadigd;
        lock (_slot)
        {
            verzadigd = _verzadigdEvents;
        }

        return new JsonObject
        {
            ["topologie"] = Naam(Topologie),
            ["batch_node"] = besluit.BatchNode,
            ["gpu_voor_batch"] = besluit.GpuVoorBatch,
            ["reden"] = besluit.Reden,
            ["reserveringen"] = reserveringen,
            ["hold_minuten"] = GroupPauseLaneHoldMinutes,
            ["live"] = live is null ? null : new JsonObject { ["hardware"] = live.HardwareTranscodes, ["software"] = live.SoftwareTranscodes },
            ["koppeling"] = Koppeling(mediaGuard),
            ["conflict"] = Conflict,
            ["verzadigd"] = verzadigd,
        };
    }

    /// <summary>Connector-items <c>gpu_lane</c>: per node en voor de CPU alleen aantallen en vaste woorden.</summary>
    public IReadOnlyList<JsonObject> Lanes(MgBeeld mediaGuard, DateTimeOffset nu, bool opDeNas = true)
    {
        var topologie = Topologie;
        var reserveringen = Reserveringen(nu);
        var mgGpu = mediaGuard.Status == MgStatus.Ok ? mediaGuard.Lanes.FirstOrDefault(l => l.Lane == "gpu")?.Running : null;
        var mgCpu = mediaGuard.Status == MgStatus.Ok ? mediaGuard.Lanes.FirstOrDefault(l => l.Lane == "cpu")?.Running : null;
        var lijst = new List<JsonObject>();
        foreach (var node in Nodes(topologie))
        {
            int? capaciteit = GemetenCapaciteit.TryGetValue(node.Id, out var c) ? c : null;
            var live = reserveringen.GetValueOrDefault(node.Id);
            int? mg = node.MediaGuardNode ? mgGpu : 0;
            lijst.Add(new JsonObject
            {
                ["id"] = node.Id,
                ["observed_at"] = Outbox.Outbox.Iso(nu),
                ["topologie"] = Naam(topologie),
                ["live"] = live,
                ["mediaguard"] = mg,
                ["capaciteit"] = capaciteit,
                ["stand"] = capaciteit is not int cap || mg is not int m ? "unknown" : live + m >= cap ? "full" : "ok",
            });
        }

        var liveNu = Live;
        var besluit = VoorBatch(liveNu, mediaGuard, opDeNas);
        lijst.Add(new JsonObject
        {
            ["id"] = "cpu",
            ["observed_at"] = Outbox.Outbox.Iso(nu),
            ["topologie"] = Naam(topologie),
            ["live"] = liveNu?.SoftwareTranscodes,
            ["mediaguard"] = mgCpu,
            ["capaciteit"] = null,
            ["stand"] = besluit.BatchNode == "cpu" ? "ok" : "unknown",
        });
        return lijst;
    }

    private static int TelRenderNodes()
    {
        try
        {
            return Directory.Exists("/dev/dri") ? Directory.GetFiles("/dev/dri", "renderD*").Length : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return -1;
        }
    }

    /// <summary>Live-reserveringen op de node plus de MediaGuard-plekken als hij de MediaGuard-node is (G3).</summary>
    private int Bezet(GpuNode node, MgBeeld mediaGuard)
    {
        var live = _reserveringen.Values.Count(r => r.Node == node.Id);
        var mg = node.MediaGuardNode && mediaGuard.Status == MgStatus.Ok ? mediaGuard.Lanes.FirstOrDefault(l => l.Lane == "gpu")?.Running ?? 0 : 0;
        return live + mg;
    }

    private void Ruim(DateTimeOffset nu)
    {
        foreach (var verlopen in _reserveringen.Where(r => r.Value.Tot <= nu).Select(r => r.Key).ToList())
        {
            _reserveringen.Remove(verlopen);
        }
    }
}
