using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// F5-S3 hardwareversnelling-assistent (B03-062, BOUWPLAN F5.3.4 en F5.4.2, E14–E18). Leest de render-nodes, bewaart de
/// D08-testbevestiging van de beheerder, meet per node en werkklasse via de analysewerker (de plugin start zelf geen
/// proces), maakt een voorstel voor <c>encoding.xml</c> met diff en <c>preview_hash</c>, en past dat alleen toe na
/// bevestiging, zonder lopende transcode, met back-up, teruglezen en terugzetten. MediaGuard wordt alleen gelezen
/// (de ene viewerclient); de assistent bedient MediaGuard nooit (BG-27 b: de gebruiker pauzeert zelf via de link).
/// </summary>
internal sealed partial class GpuAssistent
{
    /// <summary>Wat de werker meet: alle WorkClass-waarden behalve decode (geen corpusclip in de container) plus de LP-proef.</summary>
    public static readonly IReadOnlyList<string> Meetbaar =
        [.. BudgetBeslisser.Werkklassen.Where(w => !w.StartsWith("decode_", StringComparison.Ordinal)), "lp_h264", "lp_hevc"];

    /// <summary>De decodeercodecs die Intel-QSV volgens de Jellyfin-documentatie (Intel GPU) in hardware aankan.</summary>
    private static readonly string[] _intelDecode = ["h264", "hevc", "mpeg2video", "vc1", "vp8", "vp9", "av1"];

    private const int MaxStreams = 6;
    private static readonly TimeSpan _geldig = TimeSpan.FromMinutes(30);

    private readonly DevicesModule _module;
    private readonly IWerker _werker;
    private readonly MediaGuardClient _mediaGuard;
    private readonly BudgetBeslisser _budget;
    private readonly EncodingAssistantApplier _encoding;
    private readonly JlOutbox _outbox;
    private readonly TimeProvider _klok;
    private readonly object _slot = new();
    private PlanTaak? _taak;
    private Voorstel? _voorstel;

    public GpuAssistent(DevicesModule module, IWerker werker, MediaGuardClient mediaGuard, BudgetBeslisser budget, EncodingAssistantApplier encoding, JlOutbox outbox, TimeProvider klok)
    {
        _module = module;
        _werker = werker;
        _mediaGuard = mediaGuard;
        _budget = budget;
        _encoding = encoding;
        _outbox = outbox;
        _klok = klok;
    }

    /// <summary>Gets or sets de sysfs-map van de DRM-apparaten (alleen een test kiest een andere).</summary>
    internal string DrmMap { get; set; } = "/sys/class/drm";

    /// <summary>Gets or sets de map met de apparaatknopen.</summary>
    internal string DevMap { get; set; } = "/dev/dri";

    /// <summary>Gets or sets hoe lang de assistent alleen-lezend wacht tot de beheerder MediaGuard zelf pauzeerde.</summary>
    internal TimeSpan MgWachttijd { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Gets or sets hoe vaak hij in die tijd kijkt (de poller ververst om de 20 s).</summary>
    internal TimeSpan MgInterval { get; set; } = TimeSpan.FromSeconds(MediaGuardClient.PollSeconds);

    /// <summary>Gets de lopende of laatste plantaak (tests wachten hierop).</summary>
    internal Task? Lopend { get; private set; }

    public IReadOnlyList<GpuApparaat> Nodes() => GpuDetectie.Lees(DrmMap, DevMap);

    /// <summary>De ETag van de bevestigde toewijzing (If-Match voor E18).</summary>
    public string Etag() => "\"" + Hash(string.Join(';', _module.GpuToewijzingen().Select(t => t.PciSlot + "=" + t.RenderNode + "=" + t.Rol)))[..32] + "\"";

    /// <summary>De toewijzingen die nog kloppen met wat de container nu ziet (slot én pad gelijk); de rest telt als niet bevestigd.</summary>
    public IReadOnlyList<(GpuApparaat Node, string Rol)> Bevestigd(IReadOnlyList<GpuApparaat> nodes)
    {
        var toewijzing = _module.GpuToewijzingen().ToDictionary(t => t.PciSlot, StringComparer.Ordinal);
        return [.. nodes
            .Where(n => toewijzing.TryGetValue(n.PciSlot, out var t) && t.RenderNode == n.RenderNode)
            .Select(n => (n, toewijzing[n.PciSlot].Rol))];
    }

    public string Topologie(IReadOnlyList<GpuApparaat> nodes) =>
        GpuDetectie.Topologie(nodes.Count, [.. Bevestigd(nodes).Where(b => b.Rol != "disabled").Select(b => b.Rol)]);

    /// <summary>De MediaGuard-node: de bevestigde A310-klasse, of bij één andere GPU die ene (MediaGuard deelt hem, plan §10.8).</summary>
    private static bool IsMgNode(string rol) => rol is "a310_class" or "other";

    /// <summary>"Onbekend" telt als "encodeert" (veilige kant, F5.3.4).</summary>
    private bool MgBezig()
    {
        var beeld = _mediaGuard.Beeld;
        return beeld.Status != MgStatus.Ok || beeld.Lanes.FirstOrDefault(l => l.Lane == "gpu")?.Running is not 0;
    }

    private bool LiveBezig() => _budget.Live is not { HardwareTranscodes: 0, SoftwareTranscodes: 0 };

    /// <summary>E14: topologie, nodes met capaciteit per werkklasse en label, lanes, headroom en de MediaGuard-baan.</summary>
    public JsonObject Capabilities(DateTimeOffset nu)
    {
        var nodes = Nodes();
        var bevestigd = Bevestigd(nodes).ToDictionary(b => b.Node.PciSlot, b => b.Rol, StringComparer.Ordinal);
        var gemeten = _module.GpuCapaciteiten();
        var beeld = _mediaGuard.Beeld;
        var mgGpu = beeld.Status == MgStatus.Ok ? beeld.Lanes.FirstOrDefault(l => l.Lane == "gpu") : null;
        var mgBezig = MgBezig();
        // G7: dezelfde vaststelling als de laneplanner; de node die MediaGuard ongemeld gebruikt, staat op degraded.
        var (conflict, conflictNode) = LanePlanner.Conflict(Lanekandidaten(), beeld);
        var live = _budget.Live;
        var reserveringen = _budget.Reserveringen(nu);
        var lijst = new JsonArray();
        var lanes = new JsonArray();
        var ruimte = BudgetBeslisser.Werkklassen.ToDictionary(w => w, _ => 0, StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            var rol = bevestigd.GetValueOrDefault(node.PciSlot);
            var capaciteit = new JsonArray();
            var vanNode = gemeten.Where(c => c.PciSlot == node.PciSlot).ToDictionary(c => c.Werkklasse, StringComparer.Ordinal);
            foreach (var klasse in BudgetBeslisser.Werkklassen)
            {
                var (max, bron, fps, cpu, op) = vanNode.TryGetValue(klasse, out var c)
                    ? (c.MaxConcurrent, c.Bron, c.Fps, c.CpuKernen, (DateTimeOffset?)c.GemetenOp)
                    : (Standaard(klasse), "default_unmeasured", null, null, null);
                var item = new JsonObject
                {
                    ["work_class"] = klasse,
                    ["max_concurrent"] = max,
                    ["fps"] = fps,
                    ["cpu_cores"] = cpu,
                    ["source"] = bron,
                    ["measured_at"] = op is DateTimeOffset m ? JlOutbox.Iso(m) : null,
                };
                if (rol is not null && IsMgNode(rol))
                {
                    // BG-27 a: live op de MediaGuard-node hooguit de helft van de capaciteit, en 1 stream zolang er geen meting is.
                    item["max_concurrent_when_mg_active"] = MetMg(max, bron);
                }

                capaciteit.Add(item);
                if (rol is not null and not "disabled")
                {
                    ruimte[klasse] += IsMgNode(rol) && mgBezig ? MetMg(max, bron) : max;
                }
            }

            lijst.Add(new JsonObject
            {
                ["node_id"] = node.PciSlot,
                ["render_node"] = node.RenderNode,
                ["pci"] = new JsonObject { ["vendor"] = node.Vendor, ["device"] = node.Device },
                ["driver"] = node.Driver,
                ["class"] = GpuDetectie.Klasse(node, vanNode.TryGetValue("enc_av1_1080", out var av1) ? av1.MaxConcurrent : null),
                ["d08_confirmed"] = rol is not null,
                ["role"] = rol,
                ["health"] = Gezondheid(vanNode.Values),
                ["capacity"] = capaciteit,
            });
            if (rol is not null)
            {
                var laneId = rol == "other" ? "gpu" : rol;
                lanes.Add(new JsonObject
                {
                    ["lane_id"] = laneId,
                    ["node_id"] = node.PciSlot,
                    ["role"] = rol,
                    ["live_running"] = reserveringen.GetValueOrDefault(laneId),
                    ["mg_running"] = IsMgNode(rol) ? mgGpu?.Running : 0,
                    ["state"] = rol == "disabled" ? "disabled" : conflictNode?.NodeId == node.PciSlot ? "degraded" : IsMgNode(rol) && mgGpu?.Running is null ? "unknown" : "ok",
                });
            }
        }

        var bezet = live is null ? (int?)null : live.HardwareTranscodes;
        return new JsonObject
        {
            ["topology"] = GpuDetectie.Topologie(nodes.Count, [.. bevestigd.Values.Where(r => r != "disabled")]),
            ["nodes"] = lijst,
            ["lanes"] = lanes,
            ["headroom"] = new JsonArray([.. ruimte.Select(r => (JsonNode)new JsonObject
            {
                ["work_class"] = r.Key,
                ["additional"] = bezet is int b ? Math.Max(0, r.Value - b) : 0,
            })]),
            // Zonder laneplanner geen sturing; LanePlanner.VulAan zet "wrapper" als de wrapper actief is (S-G4-03).
            ["enforcement"] = "none_stock_image",
            ["mediaguard"] = new JsonObject
            {
                ["reachable"] = beeld.Status switch { MgStatus.Ok => true, MgStatus.Onbekend => null, _ => false },
                ["linked_to_this_server"] = BudgetBeslisser.Koppeling(beeld) switch { "gekoppeld" => true, "niet_gekoppeld" => false, _ => null },
                ["gpu_lane"] = new JsonObject { ["running"] = mgGpu?.Running, ["slots"] = mgGpu?.Slots, ["paused"] = mgGpu?.Paused },
                // B03-064: "bezetting onbekend" zolang MediaGuard niets bruikbaars meldt; dan is de MediaGuard-node alleen overloop.
                ["occupancy"] = mgGpu?.Running is null ? "unknown" : "known",
                ["conflict"] = conflict switch { "conflict" => "conflict", "geen" => "none", _ => "unknown" },
                ["observed_at"] = beeld.GemetenOp is DateTimeOffset g ? JlOutbox.Iso(g) : null,
            },
            ["observed_at"] = JlOutbox.Iso(nu),
        };
    }

    /// <summary>
    /// De kandidaten van de laneplanner (S-G4-03): alleen nodes die nu zichtbaar zijn met een kloppende D08-bevestiging
    /// (slot én pad), niet uitgeschakeld. AV1-encode: de bevestigde A310-klasse, of een gemeten AV1-capaciteit; de
    /// UHD 770-klasse nooit. Gezond: niet als down gemeten (een node die weg is, staat hier niet meer in).
    /// </summary>
    public IReadOnlyList<Lanekandidaat> Lanekandidaten()
    {
        var gemeten = _module.GpuCapaciteiten();
        return [.. Bevestigd(Nodes()).Where(b => b.Rol != "disabled").Select(b =>
        {
            var vanNode = gemeten.Where(c => c.PciSlot == b.Node.PciSlot).ToDictionary(c => c.Werkklasse, StringComparer.Ordinal);
            var capaciteit = BudgetBeslisser.Werkklassen.ToDictionary(
                k => k, k => vanNode.TryGetValue(k, out var c) ? (c.MaxConcurrent, c.Bron) : (Standaard(k), "default_unmeasured"), StringComparer.Ordinal);
            var av1Gemeten = vanNode.Values.Any(c => c.Werkklasse.StartsWith("enc_av1", StringComparison.Ordinal) && c.Bron != "admin" && c.MaxConcurrent > 0);
            var av1 = b.Rol != "uhd770_class" && (b.Rol == "a310_class" || av1Gemeten);
            return new Lanekandidaat(b.Node.PciSlot, b.Node.RenderNode, b.Rol, Gezondheid(vanNode.Values) != "down", av1, IsMgNode(b.Rol), capaciteit);
        })];
    }

    /// <summary>Ongemeten: 1 voor 2160p en OpenCL, 2 voor de rest (F5.3.4).</summary>
    internal static int Standaard(string klasse) => klasse.EndsWith("_2160", StringComparison.Ordinal) || klasse.StartsWith("tm_ocl", StringComparison.Ordinal) ? 1 : 2;

    /// <summary>BG-27 a, F5.3.4 <c>CapacityWhenMgActive</c>: het deel van de gemeten capaciteit dat live op de MediaGuard-node krijgt zolang MediaGuard daar (mogelijk) encodeert.</summary>
    public const double CapacityWhenMgActive = 0.5;

    internal static int MetMg(int max, string bron) => bron == "default_unmeasured" ? 1 : max <= 0 ? 0 : Math.Max(1, (int)Math.Floor(max * CapacityWhenMgActive));

    private static string Gezondheid(IEnumerable<GpuCapaciteit> gemeten)
    {
        var lijst = gemeten.Where(c => c.Bron != "admin").ToList();
        return lijst.Count == 0 ? "unknown" : lijst.Any(c => c.MaxConcurrent > 0) ? "ok" : "down";
    }

    /// <summary>E18: legt de D08-testbevestiging vast. Elke node moet precies zo zichtbaar zijn (slot én pad).</summary>
    public JsonObject ZetToewijzing(string topologie, IReadOnlyList<(string Slot, string Pad, string Rol)> invoer, string ifMatch, DateTimeOffset nu)
    {
        lock (_slot)
        {
            if (!string.Equals(ifMatch, Etag(), StringComparison.Ordinal))
            {
                throw Fouten.PreconditieMislukt(Etag());
            }

            var nodes = Nodes();
            if (invoer.Any(i => !nodes.Any(n => n.PciSlot == i.Slot && n.RenderNode == i.Pad)))
            {
                throw Fouten.Conflict("node_mismatch");
            }

            if (GpuDetectie.Topologie(nodes.Count, [.. invoer.Where(i => i.Rol != "disabled").Select(i => i.Rol)]) != topologie)
            {
                throw Fouten.Validatie(("topology", "past_niet", "De topologie volgt niet uit de gekozen rollen."));
            }

            _module.ZetGpuToewijzingen([.. invoer.Select(i => new GpuToewijzing(i.Slot, i.Pad, i.Rol, nu))]);
            _voorstel = null;
            _outbox.Meld(DevicesModule.ModuleSlug, "media.gpu_lane.configured", "gpu_lane", topologie, new JsonObject { ["action"] = "mapping", ["topology"] = topologie });
            _mediaGuard.VernieuwMogelijkheden(); // G7: na een nieuwe toewijzing de render-node van MediaGuard opnieuw lezen
        }

        return Capabilities(nu);
    }

    /// <summary>E15: start één plantaak (meting en voorstel) op de achtergrond.</summary>
    public string StartPlan(string modus, bool meten, string mgModus)
    {
        lock (_slot)
        {
            if (_taak is { Klaar: false })
            {
                throw Fouten.Conflict("plan_running");
            }

            if (LiveBezig())
            {
                throw Fouten.Conflict("active_sessions");
            }

            var taak = new PlanTaak("j_" + Guid.NewGuid().ToString("N"), modus, meten, mgModus);
            _taak = taak;
            Lopend = Task.Run(() => VoerUitAsync(taak, CancellationToken.None));
            return taak.Id;
        }
    }

    public JsonObject? Plan(string id)
    {
        lock (_slot)
        {
            return _taak is { } t && t.Id == id ? t.Json() : null;
        }
    }

    private async Task VoerUitAsync(PlanTaak taak, CancellationToken annulering)
    {
        try
        {
            var label = "none";
            if (taak.Meten && taak.Modus == "hardware")
            {
                label = await MeetAsync(taak, annulering).ConfigureAwait(false);
            }

            if (taak.Stand != "aborted")
            {
                var voorstel = MaakVoorstel(taak.Modus, label, taak.Waarschuwingen, _klok.GetUtcNow());
                lock (_slot)
                {
                    _voorstel = voorstel;
                    taak.Voorstel = voorstel.Json;
                    taak.Stand = "done";
                }
            }
        }
#pragma warning disable CA1031 // Een plantaak mag de server nooit laten vallen; de reden is een vast woord.
        catch (Exception e)
#pragma warning restore CA1031
        {
            lock (_slot)
            {
                taak.Stand = "failed";
                taak.Reden = e is JlException jl ? jl.Details["reason"]?.GetValue<string>() ?? jl.Code : "intern";
            }
        }
        finally
        {
            lock (_slot)
            {
                taak.Klaar = true;
            }
        }
    }

    /// <summary>Meet elke bevestigde node; geeft het label van de meting terug.</summary>
    private async Task<string> MeetAsync(PlanTaak taak, CancellationToken annulering)
    {
        var gemeten = false;
        var metLast = false;
        foreach (var (node, rol) in Bevestigd(Nodes()).Where(b => b.Rol != "disabled"))
        {
            var bron = "measured";
            if (IsMgNode(rol) && MgBezig())
            {
                if (taak.MgModus == "label_with_mg_load")
                {
                    bron = "measured_with_mg_load";
                }
                else if (!await WachtOpMediaGuardAsync(taak, annulering).ConfigureAwait(false))
                {
                    taak.Waarschuwingen.Add("mediaguard_bezig_node_ongemeten");
                    continue;
                }
            }

            foreach (var klasse in Meetbaar)
            {
                if (LiveBezig())
                {
                    lock (_slot)
                    {
                        taak.Stand = "aborted";
                        taak.Reden = "active_sessions";
                    }

                    return "none";
                }

                if (bron == "measured" && IsMgNode(rol) && MgBezig())
                {
                    // MediaGuard begon tijdens de meting: stoppen op deze node; nooit zijn encode raken.
                    taak.Waarschuwingen.Add("mediaguard_gestart_meting_gestopt");
                    break;
                }

                var stap = await MeetKlasseAsync(node, klasse, annulering).ConfigureAwait(false);
                if (stap is null)
                {
                    taak.Waarschuwingen.Add("werker_niet_beschikbaar_ongemeten");
                    return gemeten ? (metLast ? "measured_with_mg_load" : "measured") : "none";
                }

                _module.ZetGpuCapaciteit(new GpuCapaciteit(node.PciSlot, klasse, stap.Value.Max, stap.Value.Fps, stap.Value.Cpu, bron, _klok.GetUtcNow()));
                gemeten = true;
                metLast |= bron == "measured_with_mg_load";
                lock (_slot)
                {
                    taak.Stappen++;
                }
            }
        }

        return gemeten ? (metLast ? "measured_with_mg_load" : "measured") : "none";
    }

    /// <summary>Stapsgewijs 1…6 streams; het grootste aantal waarbij elke stream ≥ 1,2× realtime haalt. Null: geen werker.</summary>
    private async Task<(int Max, double? Fps, double? Cpu)?> MeetKlasseAsync(GpuApparaat node, string klasse, CancellationToken annulering)
    {
        var resultaat = (Max: 0, Fps: (double?)null, Cpu: (double?)null);
        for (var n = 1; n <= MaxStreams; n++)
        {
            var antwoord = await _werker.VoerUitAsync(
                new JsonObject { ["taak"] = "gpumeting", ["node"] = node.RenderNode, ["werkklasse"] = klasse, ["streams"] = n },
                annulering).ConfigureAwait(false);
            if (antwoord?["klaar"] is not JsonObject klaar)
            {
                return n == 1 ? null : resultaat;
            }

            if (klaar["gehaald"]?.GetValue<bool>() != true)
            {
                break;
            }

            var streams = klaar["streams"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
            var duur = klaar["duur_s"]?.GetValue<double>() ?? 0;
            var fps = streams.Select(s => s["fps"]?.GetValue<double>()).OfType<double>().ToList();
            var cpu = streams.Select(s => s["cpu_s"]?.GetValue<double>()).OfType<double>().Sum();
            resultaat = (n, fps.Count > 0 ? Math.Round(fps.Average(), 2) : null, duur > 0 ? Math.Round(cpu / duur, 3) : null);
        }

        return resultaat;
    }

    /// <summary>BG-27 b: de gebruiker pauzeert MediaGuard zelf (link); de assistent kijkt alleen in het beeld van de poller.</summary>
    private async Task<bool> WachtOpMediaGuardAsync(PlanTaak taak, CancellationToken annulering)
    {
        lock (_slot)
        {
            taak.Stand = "waiting_for_mediaguard";
            taak.Actie = new JsonObject
            {
                ["kind"] = "handmatig_in_mediaguard",
                ["target"] = "mediaguard.queue.pause",
                ["text_nl"] = "Pauzeer MediaGuard zelf in de MediaGuard-app. Jelly Leon wacht tot de GPU-baan leeg is en bedient MediaGuard niet.",
            };
        }

        var pogingen = MgInterval <= TimeSpan.Zero ? 0 : (int)(MgWachttijd / MgInterval);
        for (var i = 0; i < pogingen && MgBezig(); i++)
        {
            await Task.Delay(MgInterval, annulering).ConfigureAwait(false);
        }

        var vrij = !MgBezig();
        lock (_slot)
        {
            taak.Stand = "running";
            taak.Actie = null;
        }

        return vrij;
    }

    /// <summary>Het voorstel: alleen velden die de assistent kent, als diff tegen het huidige bestand.</summary>
    private Voorstel MaakVoorstel(string modus, string label, List<string> waarschuwingen, DateTimeOffset nu)
    {
        var huidig = _encoding.Lees() ?? throw Fouten.AfhankelijkheidOnbeschikbaar("encoding");
        var document = Lees(huidig);
        var nodes = Nodes();
        var bevestigd = Bevestigd(nodes).Where(b => b.Rol != "disabled").ToList();
        var topologie = Topologie(nodes);
        var wens = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var gebruikt = new List<(string Slot, string Pad)>();
        if (modus == "software_fallback")
        {
            wens["HardwareAccelerationType"] = "none";
            wens["EnableHardwareEncoding"] = "false";
        }
        else
        {
            // Voorkeur voor live: bij twee kaarten de UHD 770-klasse (hypothese A4 §5.2 G2), anders de ene bevestigde node.
            var keuze = bevestigd.OrderBy(b => b.Rol == "uhd770_class" ? 0 : 1).Select(b => (GpuApparaat?)b.Node).FirstOrDefault()
                ?? (nodes.Count == 1 ? nodes[0] : null);
            if (keuze is null)
            {
                waarschuwingen.Add(nodes.Count == 0 ? "geen_gpu_zichtbaar" : "geen_bevestigde_node");
            }
            else if (keuze.Vendor != "8086")
            {
                waarschuwingen.Add("geen_intel_node");
            }
            else
            {
                var gemeten = _module.GpuCapaciteiten();
                bool Kan(GpuApparaat n, string klasse)
                {
                    if (gemeten.FirstOrDefault(c => c.PciSlot == n.PciSlot && c.Werkklasse == klasse) is { } c)
                    {
                        return c.MaxConcurrent > 0;
                    }

                    // Ongemeten: alleen wat de klasse van de kaart zeker kan (F5.3.4); lp nooit zonder proef.
                    var soort = GpuDetectie.Klasse(n, null);
                    return klasse switch
                    {
                        "enc_h264_1080" => true,
                        "enc_hevc_1080" or "tm_vpp_1080" or "tm_ocl_1080" => soort is "dg2_like" or "adl_like",
                        "enc_av1_1080" => soort == "dg2_like",
                        _ => false,
                    };
                }

                gebruikt.Add((keuze.PciSlot, keuze.RenderNode));
                var lp = bevestigd.Count > 0 && bevestigd.All(b => Kan(b.Node, "lp_h264"));
                var lpHevc = bevestigd.Count > 0 && bevestigd.All(b => Kan(b.Node, "lp_hevc"));
                wens["HardwareAccelerationType"] = "qsv";
                wens["QsvDevice"] = keuze.RenderNode;
                wens["VaapiDevice"] = keuze.RenderNode;
                wens["EnableHardwareEncoding"] = "true";
                wens["AllowHevcEncoding"] = Woord(Kan(keuze, "enc_hevc_1080"));
                wens["AllowAv1Encoding"] = Woord(topologie != "uhd770_only" && Kan(keuze, "enc_av1_1080"));
                wens["EnableTonemapping"] = Woord(Kan(keuze, "tm_ocl_1080"));
                wens["EnableVppTonemapping"] = Woord(Kan(keuze, "tm_vpp_1080"));
                wens["EnableIntelLowPowerH264HwEncoder"] = Woord(lp);
                wens["EnableIntelLowPowerHevcHwEncoder"] = Woord(lpHevc);
                wens["EnableDecodingColorDepth10Hevc"] = "true";
                wens["EnableDecodingColorDepth10Vp9"] = "true";
                wens["HardwareDecodingCodecs"] = string.Join(',', _intelDecode);
                if (label == "none")
                {
                    waarschuwingen.Add("capaciteit_ongemeten");
                }
            }
        }

        var diff = new JsonObject();
        foreach (var (veld, waarde) in wens)
        {
            var voor = Waarde(document, veld);
            if (voor != waarde)
            {
                diff[veld] = new JsonObject { ["before"] = voor, ["after"] = waarde };
            }
        }

        var basis = Hash(Masker(huidig));
        var hash = Hash(new JsonObject { ["mode"] = modus, ["diff"] = diff.DeepClone(), ["basis"] = basis }.ToJsonString());
        var id = "p_" + Guid.NewGuid().ToString("N");
        var d08 = gebruikt.Count > 0 && gebruikt.All(g => bevestigd.Any(b => b.Node.PciSlot == g.Slot && b.Node.RenderNode == g.Pad))
            || (modus == "software_fallback" && _module.GpuToewijzingen().Count > 0); // ook als alle GPU's uitvielen
        var json = new JsonObject
        {
            ["proposal_id"] = id,
            ["preview_hash"] = hash,
            ["mode"] = modus,
            ["topology"] = topologie,
            ["diff"] = diff,
            ["benchmarks"] = new JsonArray([.. _module.GpuCapaciteiten().Select(c => (JsonNode)new JsonObject
            {
                ["node_id"] = c.PciSlot,
                ["work_class"] = c.Werkklasse,
                ["max_concurrent"] = c.MaxConcurrent,
                ["source"] = c.Bron,
            })]),
            ["benchmark_label"] = label,
            ["warnings"] = new JsonArray([.. waarschuwingen.Distinct(StringComparer.Ordinal).Select(w => (JsonNode)w)]),
            ["d08_required"] = true,
            ["d08_confirmed"] = d08,
            ["expires_at"] = JlOutbox.Iso(nu + _geldig),
        };
        return new Voorstel(id, hash, modus, topologie, wens.Where(w => diff.ContainsKey(w.Key)).ToDictionary(w => w.Key, w => w.Value, StringComparer.Ordinal), basis, d08, nu + _geldig, json);
    }

    /// <summary>E16: past het voorstel toe. Volgorde: voorstel, D08, sessies, basis, back-up, schrijven, teruglezen.</summary>
    public JsonObject PasToe(string voorstelId, string previewHash, DateTimeOffset nu)
    {
        lock (_slot)
        {
            if (_voorstel is not { } v || v.Id != voorstelId || v.Verloopt <= nu
                || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(v.Hash), Encoding.ASCII.GetBytes(previewHash)))
            {
                throw Fouten.Conflict("preview_outdated");
            }

            if (!v.D08 || Topologie(Nodes()) != v.Topologie)
            {
                throw Fouten.Conflict("d08_unconfirmed");
            }

            if (LiveBezig())
            {
                throw Fouten.Conflict("active_sessions");
            }

            var huidig = _encoding.Lees() ?? throw Fouten.AfhankelijkheidOnbeschikbaar("encoding");
            if (Hash(Masker(huidig)) != v.Basis)
            {
                throw Fouten.Conflict("preview_outdated");
            }

            var backup = "b_" + Guid.NewGuid().ToString("N");
            _module.BewaarEncodingBackup(backup, huidig, Hash(huidig), nu);
            var document = Lees(huidig);
            foreach (var (veld, waarde) in v.Wens)
            {
                Zet(document, veld, waarde);
            }

            _encoding.Schrijf(Encoding.UTF8.GetBytes(document.Declaration + document.ToString()));
            var terug = Lees(_encoding.Lees() ?? []);
            var gelezen = new JsonObject();
            foreach (var veld in v.Wens.Keys)
            {
                gelezen[veld] = Waarde(terug, veld);
            }

            if (v.Wens.Any(w => Waarde(terug, w.Key) != w.Value))
            {
                _encoding.Schrijf(huidig);
                throw Fouten.Conflict("readback_mismatch");
            }

            _voorstel = null;
            _outbox.Meld(DevicesModule.ModuleSlug, "media.gpu_lane.configured", "gpu_lane", v.Topologie, new JsonObject { ["action"] = "apply", ["mode"] = v.Modus, ["topology"] = v.Topologie });
            _mediaGuard.VernieuwMogelijkheden(); // G7: na een nieuwe toewijzing de render-node van MediaGuard opnieuw lezen
            return new JsonObject { ["applied"] = true, ["backup_id"] = backup, ["readback"] = new JsonObject { ["fields"] = gelezen, ["equal"] = true } };
        }
    }

    /// <summary>E17: zet de back-up terug en vergelijkt het bestand byte voor byte (zonder <c>EncoderAppPathDisplay</c>).</summary>
    public JsonObject ZetTerug(string backupId)
    {
        lock (_slot)
        {
            var backup = _module.EncodingBackup(backupId) ?? throw Fouten.NietGevonden();
            if (LiveBezig())
            {
                throw Fouten.Conflict("active_sessions");
            }

            _encoding.Schrijf(backup);
            var gelijk = Masker(_encoding.Lees() ?? []).AsSpan().SequenceEqual(Masker(backup));
            var topologie = Topologie(Nodes());
            _outbox.Meld(DevicesModule.ModuleSlug, "media.gpu_lane.configured", "gpu_lane", topologie, new JsonObject { ["action"] = "revert", ["topology"] = topologie });
            _mediaGuard.VernieuwMogelijkheden(); // G7: na een nieuwe toewijzing de render-node van MediaGuard opnieuw lezen
            return new JsonObject { ["reverted"] = true, ["readback"] = new JsonObject { ["byte_equal"] = gelijk } };
        }
    }

    /// <summary>Het bestand zonder <c>EncoderAppPathDisplay</c>: upstream schrijft dat veld bij elke start zelf (U3).</summary>
    internal static byte[] Masker(byte[] xml) => Encoding.UTF8.GetBytes(AppPad().Replace(Encoding.UTF8.GetString(xml), string.Empty));

    private static XDocument Lees(byte[] xml) => XDocument.Parse(Encoding.UTF8.GetString(xml).TrimStart('﻿'));

    private static string? Waarde(XDocument document, string veld)
    {
        var element = document.Root?.Element(veld);
        return element is null ? null
            : veld == "HardwareDecodingCodecs" ? string.Join(',', element.Elements().Select(e => e.Value))
            : element.Value;
    }

    private static void Zet(XDocument document, string veld, string waarde)
    {
        var wortel = document.Root ?? throw Fouten.AfhankelijkheidOnbeschikbaar("encoding");
        var element = wortel.Element(veld);
        if (element is null)
        {
            element = new XElement(veld);
            wortel.Add(element);
        }

        if (veld == "HardwareDecodingCodecs")
        {
            element.ReplaceNodes(waarde.Split(',').Select(c => new XElement("string", c)));
        }
        else
        {
            element.Value = waarde;
        }
    }

    private static string Woord(bool waarde) => waarde ? "true" : "false";

    private static string Hash(string tekst) => Hash(Encoding.UTF8.GetBytes(tekst));

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [GeneratedRegex(@"\s*<EncoderAppPathDisplay\s*/>|\s*<EncoderAppPathDisplay>[^<]*</EncoderAppPathDisplay>", RegexOptions.CultureInvariant)]
    private static partial Regex AppPad();

    private sealed record Voorstel(string Id, string Hash, string Modus, string Topologie, IReadOnlyDictionary<string, string> Wens, string Basis, bool D08, DateTimeOffset Verloopt, JsonObject Json);

    private sealed class PlanTaak(string id, string modus, bool meten, string mgModus)
    {
        public string Id { get; } = id;

        public string Modus { get; } = modus;

        public bool Meten { get; } = meten;

        public string MgModus { get; } = mgModus;

        public string Stand { get; set; } = "running";

        public string? Reden { get; set; }

        public JsonObject? Actie { get; set; }

        public JsonObject? Voorstel { get; set; }

        public int Stappen { get; set; }

        public bool Klaar { get; set; }

        public List<string> Waarschuwingen { get; } = [];

        public JsonObject Json() => new()
        {
            ["job_id"] = Id,
            ["state"] = Stand,
            ["reason"] = Reden,
            ["steps_done"] = Stappen,
            ["action"] = Actie?.DeepClone(),
            ["proposal"] = Voorstel?.DeepClone(),
        };
    }
}
