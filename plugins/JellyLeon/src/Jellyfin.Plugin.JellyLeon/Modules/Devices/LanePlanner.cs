using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// Eén bevestigde, niet uitgeschakelde node voor de laneplanner (D08). <paramref name="Capaciteit"/>: per werkklasse de
/// gemeten of standaardcapaciteit met haar bron (GpuAssistent, F5.3.4).
/// </summary>
internal sealed record Lanekandidaat(string NodeId, string RenderNode, string Rol, bool Gezond, bool Av1Encode, bool MgNode,
    IReadOnlyDictionary<string, (int Max, string Bron)> Capaciteit);

/// <summary>Een toewijzing van een job_key aan een node; <c>Levend</c> volgt uit de afstemming (ITranscodeManager en /proc).</summary>
internal sealed record Lanetoewijzing(string NodeId, string Rol, string? Werkklasse, bool DoorPlanner, DateTimeOffset Gemaakt, DateTimeOffset Gezien, bool Levend);

/// <summary>
/// De laneplanner (B03-063, B03-004 aanvulling F5 delen 1, 3 en 4; BOUWPLAN F5.3.4 en F5.5.3; ADR-0049): kiest per nieuwe
/// transcode de node met de laagste relatieve bezetting na toevoegen, onder de geschikte nodes. Geen geschikte node met
/// ruimte: null (upstreamgedrag, BG-28 a) plus <c>media.gpu_lane.saturated</c>; nooit weigeren. Een job_key houdt zijn node
/// (spoelen, hervatten) zolang die node gezond en geschikt is. Bezetting komt niet uit de wrapper maar uit de afstemming
/// elke 5 s met ITranscodeManager en <c>/proc/&lt;pid&gt;/cmdline</c> van de ffmpeg-processen. Zonder bevestigde nodes,
/// zonder needs of met module Devices uit: altijd null.
/// </summary>
internal sealed class LanePlanner : IHostedService, IDisposable
{
    /// <summary>Het pad van de wrapper in de image (B03-063); <c>JELLYFIN_FFMPEG</c> wijst hiernaar.</summary>
    public const string WrapperPad = "/usr/lib/jelly-leon/lane/ffmpeg";

    /// <summary>De echte ffmpeg; na execv staat dit pad als argv[0] in /proc.</summary>
    public const string FfmpegPad = "/usr/lib/jellyfin-ffmpeg/ffmpeg";

    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _opstart = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _vasthouden = TimeSpan.FromMinutes(10);

    private readonly Func<IReadOnlyList<Lanekandidaat>> _kandidaten;
    private readonly Func<MgBeeld> _mediaGuard;
    private readonly Func<bool> _aan;
    private readonly Func<IEnumerable<string>> _lopend;
    private readonly Func<string, int?> _dvProfiel;
    private readonly Func<JlOutbox?> _outbox;
    private readonly TimeProvider _klok;
    private readonly ILogger _log;
    private readonly object _slot = new();
    private readonly Dictionary<string, Lanetoewijzing> _toewijzingen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _verzadigd = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _houd = new(StringComparer.Ordinal);
    private ITimer? _timer;
    private long _batchVolgnummer;
    private volatile bool _socket;
    private string? _gemeldConflict;
    private bool _gemeldNietGekoppeld;

    public LanePlanner(Func<IReadOnlyList<Lanekandidaat>> kandidaten, Func<MgBeeld> mediaGuard, Func<bool> aan, Func<IEnumerable<string>> lopend,
        Func<string, int?> dvProfiel, Func<JlOutbox?> outbox, TimeProvider klok, ILogger log)
    {
        _kandidaten = kandidaten;
        _mediaGuard = mediaGuard;
        _aan = aan;
        _lopend = lopend;
        _dvProfiel = dvProfiel;
        _outbox = outbox;
        _klok = klok;
        _log = log;
    }

    /// <summary>Gets de budgetbeslisser die de G7-stand krijgt (<c>conflict</c> in de status en health <c>degraded</c>); null = niet doorgeven.</summary>
    internal Func<BudgetBeslisser?> Budget { get; init; } = () => null;

    /// <summary>Gets or sets de procesmap (alleen een test kiest een nagebootste).</summary>
    internal string ProcMap { get; set; } = "/proc";

    /// <summary>Gets or sets het wrapperpad dat de server gebruikt (standaard uit <c>JELLYFIN_FFMPEG</c>).</summary>
    internal string? ServerFfmpeg { get; set; } = Environment.GetEnvironmentVariable("JELLYFIN_FFMPEG");

    /// <summary>Gets a value indicating whether de server via de wrapper start en de socket luistert (E14 <c>enforcement</c>).</summary>
    public bool Afgedwongen => _socket && string.Equals(ServerFfmpeg, WrapperPad, StringComparison.Ordinal);

    public void SocketLuistert(bool luistert) => _socket = luistert;

    /// <summary>De keuze voor één verzoek van de wrapper: een rendernode, of null = upstreamgedrag.</summary>
    public string? Kies(LaneVerzoek verzoek)
    {
        if (verzoek.Werkklasse is not { } werkklasse || !_aan())
        {
            return null;
        }

        var nu = _klok.GetUtcNow();
        var mg = _mediaGuard();
        var nodes = MetConflict(_kandidaten(), mg);
        var mgRunning = mg.Status == MgStatus.Ok ? mg.Lanes.FirstOrDefault(l => l.Lane == "gpu")?.Running : null;
        var mgBezig = mgRunning is not 0;
        var mgOnbekend = mgRunning is null;
        // BOUWPLAN F5.3.4: geen VPP-tonemapping voor DV-profiel 5 (alleen zodra bekend uit gevolgde afspeelsessies; upstream kiest dan zelf OpenCL).
        var dv5Vpp = verzoek.Tonemap == "vpp" && _dvProfiel(verzoek.JobKey) == 5;
        var isBatch = verzoek.Kind == "batch";
        lock (_slot)
        {
            if (!isBatch
                && _toewijzingen.TryGetValue(verzoek.JobKey, out var vast)
                && nodes.FirstOrDefault(n => n.NodeId == vast.NodeId) is { } zelfde
                && !dv5Vpp && Geschikt(zelfde, werkklasse, verzoek.Av1, false, mgBezig))
            {
                // Spoelen of hervatten: dezelfde live/other job_key houdt zijn node (I8), ook als die inmiddels vol is.
                _toewijzingen[verzoek.JobKey] = vast with { Werkklasse = werkklasse, Gezien = nu };
                return zelfde.RenderNode;
            }

            // Onafhankelijke batch-jobs (zoals trickplay) houden geen node vast en delen nooit één teller of toewijzing.
            var sleutel = isBatch ? UniekeBatchSleutel(verzoek.JobKey) : verzoek.JobKey;
            var bezetting = Bezetting(nodes, nu, sleutel);
            var (keuze, reden) = dv5Vpp ? ((Lanekandidaat?)null, "dv5_vpp") : KiesNode(nodes, bezetting, werkklasse, verzoek.Av1, isBatch, mgBezig, mgOnbekend);
            if (keuze is null)
            {
                _toewijzingen.Remove(sleutel);
                if (reden == "vol" && _verzadigd.Add(werkklasse))
                {
                    var topologie = GpuDetectie.Topologie(nodes.Count, [.. nodes.Select(n => n.Rol)]);
                    _outbox()?.Meld(DevicesModule.ModuleSlug, "media.gpu_lane.saturated", "gpu_lane", topologie, new JsonObject
                    {
                        ["work_class"] = werkklasse,
                        ["topology"] = topologie,
                        ["action"] = "upstream",
                    });
                }

                return null;
            }

            _verzadigd.Remove(werkklasse);
            _toewijzingen[sleutel] = new Lanetoewijzing(keuze.NodeId, keuze.Rol, werkklasse, true, nu, nu, false);
            return keuze.RenderNode;
        }
    }

    /// <summary>
    /// BOUWPLAN F5.3.4: geschikt = gezond, de werkklasse kan op de node (capaciteit &gt; 0, AV1 alleen met AV1-encode) en
    /// batch nooit op de MediaGuard-node terwijl MediaGuard daar (mogelijk) encodeert.
    /// </summary>
    internal static bool Geschikt(Lanekandidaat node, string werkklasse, bool av1, bool batch, bool mgBezig) =>
        node.Gezond
        && (!(av1 || werkklasse.StartsWith("enc_av1", StringComparison.Ordinal)) || node.Av1Encode)
        && node.Capaciteit.TryGetValue(werkklasse, out var c) && c.Max > 0
        && !(batch && node.MgNode && mgBezig);

    /// <summary>
    /// De rekenregel van BOUWPLAN F5.3.4: kies onder de geschikte nodes met <c>nieuw ≤ plafond</c> de laagste
    /// <c>nieuw / plafond</c>; plafond = de MediaGuard-capaciteit (BG-27 a) als MediaGuard daar encodeert of onbekend is.
    /// Is de MediaGuard-bezetting onbekend (<paramref name="mgOnbekend"/>), dan is de MediaGuard-node alleen overloop: eerst
    /// elke andere node met ruimte. Reden: <c>ruimte</c>, <c>geen_geschikte_node</c> of <c>vol</c>.
    /// </summary>
    internal static (Lanekandidaat? Node, string Reden) KiesNode(IReadOnlyList<Lanekandidaat> nodes, IReadOnlyDictionary<string, double> bezetting,
        string werkklasse, bool av1, bool batch, bool mgBezig, bool mgOnbekend = false)
    {
        var geschikt = nodes.Where(n => Geschikt(n, werkklasse, av1, batch, mgBezig)).ToList();
        if (geschikt.Count == 0)
        {
            return (null, "geen_geschikte_node");
        }

        var keuze = geschikt
            .Select(n =>
            {
                var (max, bron) = n.Capaciteit[werkklasse];
                var nieuw = bezetting.GetValueOrDefault(n.NodeId) + (1.0 / max);
                var plafond = n.MgNode && mgBezig ? (double)GpuAssistent.MetMg(max, bron) / max : 1.0;
                return (Node: n, Nieuw: nieuw, Plafond: plafond);
            })
            .Where(k => k.Plafond > 0 && k.Nieuw <= k.Plafond + 1e-9)
            .OrderBy(k => mgOnbekend && k.Node.MgNode)
            .ThenBy(k => k.Nieuw / k.Plafond)
            .ThenBy(k => k.Node.NodeId, StringComparer.Ordinal)
            .Select(k => k.Node)
            .FirstOrDefault();
        return keuze is null ? (null, "vol") : (keuze, "ruimte");
    }

    /// <summary>
    /// G7 (B03-064): welke node MediaGuard volgens <c>encoding/capabilities</c> gebruikt, tegen de bevestigde nodes.
    /// <c>geen</c>: MediaGuard gebruikt geen GPU of de bevestigde MediaGuard-node; <c>conflict</c>: MediaGuard gebruikt een
    /// node die Jelly Leon niet als MediaGuard-node kent (een andere bevestigde node, of een niet-bevestigde: dan zonder
    /// node); <c>onbekend</c>: geen bruikbare meting of geen bevestigde nodes (dan wordt niets aangenomen).
    /// shortcut: een node die de beheerder voor Jelly Leon uitschakelde staat niet in de kandidaten en geeft dus ook conflict (alleen een waarschuwing); onderscheid pas als dat in de praktijk stoort.
    /// shortcut: vergelijkt het render-pad zoals beide containers het zien; wijkt de koppeling van /dev/dri per container af, dan is G7 onbetrouwbaar (echte NAS: NIET GEVALIDEERD).
    /// </summary>
    internal static (string Stand, Lanekandidaat? Node) Conflict(IReadOnlyList<Lanekandidaat> nodes, MgBeeld mg)
    {
        if (mg.Status != MgStatus.Ok || mg.Mogelijkheden is not { GpuAan: bool gpuAan } m || nodes.Count == 0)
        {
            return ("onbekend", null);
        }

        if (!gpuAan)
        {
            return ("geen", null);
        }

        if (m.RenderNode is null)
        {
            return ("onbekend", null);
        }

        var node = nodes.FirstOrDefault(n => n.RenderNode == m.RenderNode);
        return node is { MgNode: true } ? ("geen", null) : ("conflict", node);
    }

    /// <summary>Bij een G7-conflict telt de node die MediaGuard echt gebruikt als MediaGuard-node (veilige kant: gedeelde capaciteit, geen batch).</summary>
    internal static IReadOnlyList<Lanekandidaat> MetConflict(IReadOnlyList<Lanekandidaat> nodes, MgBeeld mg) =>
        Conflict(nodes, mg) is ("conflict", { } c) ? [.. nodes.Select(n => n.NodeId == c.NodeId ? n with { MgNode = true } : n)] : nodes;

    /// <summary>
    /// De conflictcontrole (G7 en G8, elke afstemming): zet de stand in de budgetbeslisser en meldt
    /// <c>media.gpu_budget.conflict</c> één keer per overgang naar conflict of niet-gekoppeld; zonder titels of namen.
    /// </summary>
    public void Controleer()
    {
        var mg = _mediaGuard();
        // Zonder bruikbaar MediaGuard-beeld niets te vergelijken: dan ook geen opslag of GPU-assistent nodig.
        IReadOnlyList<Lanekandidaat> nodes = mg.Status == MgStatus.Ok ? _kandidaten() : [];
        var (stand, node) = Conflict(nodes, mg);
        if (Budget() is { } budget)
        {
            budget.Conflict = stand;
        }

        var topologie = GpuDetectie.Topologie(nodes.Count, [.. nodes.Select(n => n.Rol)]);
        var conflictSleutel = stand == "conflict" ? node?.NodeId ?? "onbevestigd" : null;
        if (conflictSleutel is not null && conflictSleutel != _gemeldConflict)
        {
            _outbox()?.Meld(DevicesModule.ModuleSlug, "media.gpu_budget.conflict", "gpu_lane", topologie, new JsonObject
            {
                ["node_class"] = node?.Rol ?? "unknown",
                ["kind"] = "same_node",
            });
        }

        _gemeldConflict = conflictSleutel;
        var nietGekoppeld = mg.Status == MgStatus.Ok && BudgetBeslisser.Koppeling(mg) == "niet_gekoppeld";
        if (nietGekoppeld && !_gemeldNietGekoppeld)
        {
            _outbox()?.Meld(DevicesModule.ModuleSlug, "media.gpu_budget.conflict", "gpu_lane", topologie, new JsonObject
            {
                ["node_class"] = nodes.FirstOrDefault(n => n.MgNode)?.Rol ?? "unknown",
                ["kind"] = "not_linked",
            });
        }

        if (mg.Status == MgStatus.Ok)
        {
            _gemeldNietGekoppeld = nietGekoppeld;
        }
    }

    /// <summary>
    /// Groepspauze (B03-025, J-HAALB F1-2): houdt de lane van deze job_key <paramref name="duur"/> vast. Hervatten krijgt dan
    /// dezelfde node (<see cref="Kies"/>), ook als die intussen vol lijkt; daarna is de lane vrij. Alleen voor een job_key die de
    /// planner kent; nooit een nieuwe toewijzing, nooit een proces starten of stoppen.
    /// </summary>
    public void Houd(string jobKey, TimeSpan duur)
    {
        var nu = _klok.GetUtcNow();
        lock (_slot)
        {
            foreach (var verlopen in _houd.Where(h => h.Value <= nu).Select(h => h.Key).ToList())
            {
                _houd.Remove(verlopen);
            }

            if (duur > TimeSpan.Zero && _toewijzingen.ContainsKey(jobKey))
            {
                _houd[jobKey] = nu + duur;
            }
        }
    }

    /// <summary>
    /// Alleen lezen (B03-025): hoeveel extra live-transcodes er nu bij kunnen volgens de planner (<c>enc_h264_1080</c>, of de
    /// zwaarste klasse van de node), met de MediaGuard-last. Null = onbekend: planner uit, geen bevestigde nodes of MediaGuard
    /// niet bereikbaar. Wijzigt niets en reserveert niets.
    /// </summary>
    public int? VrijeLiveSlots()
    {
        if (!_aan())
        {
            return null;
        }

        var mg = _mediaGuard();
        var nodes = MetConflict(_kandidaten(), mg);
        if (mg.Status != MgStatus.Ok || nodes.Count == 0)
        {
            return null;
        }

        var mgBezig = mg.Lanes.FirstOrDefault(l => l.Lane == "gpu")?.Running is not 0;
        lock (_slot)
        {
            var bezetting = Bezetting(nodes, _klok.GetUtcNow(), string.Empty);
            var vrij = 0;
            foreach (var node in nodes.Where(n => n.Gezond))
            {
                var kandidaten = node.Capaciteit.Where(c => c.Value.Max > 0).ToList();
                if (kandidaten.Count == 0)
                {
                    continue;
                }

                var (max, bron) = node.Capaciteit.TryGetValue("enc_h264_1080", out var c) && c.Max > 0
                    ? c
                    : kandidaten.OrderBy(k => k.Value.Max).First().Value;
                var plafond = node.MgNode && mgBezig ? (double)GpuAssistent.MetMg(max, bron) / max : 1.0;
                vrij += Math.Max(0, (int)Math.Floor(((plafond - bezetting.GetValueOrDefault(node.NodeId)) * max) + 1e-9));
            }

            return vrij;
        }
    }

    /// <summary>De toewijzing van een job_key (voor <c>media.transcode.started</c>); null als de planner hem niet kent.</summary>
    public Lanetoewijzing? Toewijzing(string jobKey)
    {
        lock (_slot)
        {
            return _toewijzingen.GetValueOrDefault(jobKey);
        }
    }

    /// <summary>Lopende transcodes per node en werkklasse (E14); een waargenomen proces zonder planner telt als <c>onbekend</c>.</summary>
    public IReadOnlyList<(string NodeId, string Werkklasse, int Aantal)> Lopend()
    {
        var nu = _klok.GetUtcNow();
        lock (_slot)
        {
            return [.. _toewijzingen
                .Where(t => Telt(t.Key, t.Value, nu))
                .Select(t => t.Value)
                .GroupBy(t => (t.NodeId, t.Werkklasse ?? "onbekend"))
                .OrderBy(g => g.Key.NodeId, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal)
                .Select(g => (g.Key.NodeId, g.Key.Item2, g.Count()))];
        }
    }

    /// <summary>
    /// E14 (S-G4-03): <c>enforcement</c> volgt uit wrapper en socket; elke lane toont de lopende transcodes van de planner
    /// (<c>live_running</c>) en per werkklasse (<c>work_classes</c>).
    /// </summary>
    public void VulAan(JsonObject capabilities)
    {
        capabilities["enforcement"] = Afgedwongen ? "wrapper" : "none_stock_image";
        var lopend = Lopend();
        foreach (var lane in capabilities["lanes"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            var vanNode = lopend.Where(l => l.NodeId == (string?)lane["node_id"]).ToList();
            // Bij de reserveringen van de budgetbeslisser (G2–G5) op; die blijven zo zichtbaar.
            lane["live_running"] = (lane["live_running"]?.GetValue<int>() ?? 0) + vanNode.Sum(l => l.Aantal);
            var klassen = new JsonObject();
            foreach (var l in vanNode)
            {
                klassen[l.Werkklasse] = l.Aantal;
            }

            lane["work_classes"] = klassen;
        }
    }

    /// <summary>
    /// De afstemming (elke 5 s): levend is wat ITranscodeManager als lopende job kent of wat als ffmpeg in /proc staat. Een
    /// ffmpeg met een nodepad dat de planner niet koos (time-out, upstream) telt mee op die node; een toewijzing die
    /// /proc op een andere node ziet, volgt /proc. Toewijzingen zonder levend proces vervallen na 10 min.
    /// </summary>
    public void Stem()
    {
        var nu = _klok.GetUtcNow();
        var nodes = _kandidaten();
        var processen = Processen(ProcMap);
        var levend = new HashSet<string>(_lopend(), StringComparer.Ordinal);
        levend.UnionWith(processen.Keys);
        lock (_slot)
        {
            foreach (var (sleutel, pad) in processen)
            {
                if (nodes.FirstOrDefault(n => n.RenderNode == pad) is not { } node)
                {
                    continue;
                }

                _toewijzingen[sleutel] = _toewijzingen.TryGetValue(sleutel, out var t)
                    ? t.NodeId == node.NodeId ? t : t with { NodeId = node.NodeId, Rol = node.Rol, DoorPlanner = false }
                    : new Lanetoewijzing(node.NodeId, node.Rol, null, false, nu, nu, true);
            }

            foreach (var (sleutel, t) in _toewijzingen.ToList())
            {
                if (levend.Contains(sleutel))
                {
                    _toewijzingen[sleutel] = t with { Gezien = nu, Levend = true };
                }
                else if (nu - t.Gezien > _vasthouden && !Gehouden(sleutel, nu))
                {
                    _toewijzingen.Remove(sleutel);
                }
                else if (t.Levend)
                {
                    _toewijzingen[sleutel] = t with { Levend = false };
                }
            }
        }
    }

    /// <summary>job_key → nodepad van elke ffmpeg (argv[0] = de echte ffmpeg) in <paramref name="proc"/>; onleesbaar = overslaan.</summary>
    internal static Dictionary<string, string> Processen(string proc)
    {
        var uit = new Dictionary<string, string>(StringComparer.Ordinal);
        List<(int Pid, string Map)> mappen;
        try
        {
            mappen = Directory.EnumerateDirectories(proc)
                .Select(m => int.TryParse(Path.GetFileName(m), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ? (Ok: true, Pid: pid, Map: m) : (Ok: false, Pid: 0, Map: m))
                .Where(x => x.Ok)
                .Select(x => (x.Pid, x.Map))
                .OrderBy(x => x.Pid)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return uit;
        }

        foreach (var (pid, map) in mappen)
        {
            byte[] cmdline;
            try
            {
                cmdline = File.ReadAllBytes(Path.Combine(map, "cmdline"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            var argv = Encoding.UTF8.GetString(cmdline).TrimEnd('\0').Split('\0');
            if (argv.Length < 3 || argv[0] != FfmpegPad || Nodepad(argv) is not { } pad)
            {
                continue;
            }

            var (sleutel, _) = SleutelEnSoort(argv[^1], pid);
            if (string.IsNullOrEmpty(sleutel))
            {
                sleutel = "pid#" + pid.ToString(CultureInfo.InvariantCulture);
            }
            else if (uit.ContainsKey(sleutel))
            {
                // Borg dat twee gelijktijdige onafhankelijke processen in /proc nooit onder één teller samenvouwen.
                sleutel = $"{sleutel}#{pid.ToString(CultureInfo.InvariantCulture)}";
            }

            uit[sleutel] = pad;
        }

        return uit;
    }

    /// <summary>Gelijke sleutelregels als <c>jl-ffmpeg-lane</c>: live gebruikt bestandsstam, batch gebruikt oudermap, stam en proces-ID.</summary>
    internal static (string JobKey, string Kind) SleutelEnSoort(string uitvoerPad, int procesId)
    {
        var slash = uitvoerPad.LastIndexOf('/');
        var naam = slash >= 0 ? uitvoerPad[(slash + 1)..] : uitvoerPad;
        var punt = naam.LastIndexOf('.');
        var stam = punt > 0 ? naam[..punt] : naam;
        var extensie = punt > 0 ? naam[(punt + 1)..].ToLowerInvariant() : string.Empty;
        var kind = naam.Contains('%', StringComparison.Ordinal) || extensie is "jpg" or "jpeg" or "png" or "webp" or "bif" ? "batch"
            : extensie is "m3u8" or "mkv" or "mp4" or "m4v" or "ts" or "webm" or "mov" or "ogv" ? "live"
            : "other";
        if (kind != "batch")
        {
            return (stam, kind);
        }

        var ouder = string.Empty;
        if (slash > 0)
        {
            var map = uitvoerPad[..slash].TrimEnd('/');
            var ouderSlash = map.LastIndexOf('/');
            ouder = ouderSlash >= 0 ? map[(ouderSlash + 1)..] : map;
        }

        var basis = string.IsNullOrEmpty(ouder) ? stam : $"{ouder}/{stam}";
        var achtervoegsel = "#" + procesId.ToString(CultureInfo.InvariantCulture);
        const int maxLengte = 256;
        if (basis.Length + achtervoegsel.Length > maxLengte)
        {
            var ruimte = Math.Max(0, maxLengte - achtervoegsel.Length);
            basis = basis[^ruimte..];
        }

        return (basis + achtervoegsel, kind);
    }

    private string UniekeBatchSleutel(string jobKey)
    {
        if (!_toewijzingen.ContainsKey(jobKey))
        {
            return jobKey;
        }

        string kandidaat;
        do
        {
            _batchVolgnummer++;
            kandidaat = $"{jobKey}\0batch:{_batchVolgnummer.ToString(CultureInfo.InvariantCulture)}";
        }
        while (_toewijzingen.ContainsKey(kandidaat));

        return kandidaat;
    }

    /// <summary>Het eerste nodepad op de plekken die de wrapper herschrijft (vaapi=/drm=, -hwaccel_device).</summary>
    internal static string? Nodepad(string[] argv)
    {
        for (var i = 1; i < argv.Length - 1; i++)
        {
            var w = argv[i + 1];
            if (argv[i] == "-hwaccel_device" && Lanenode.IsRendernode(w))
            {
                return w;
            }

            if (argv[i] == "-init_hw_device" && (w.StartsWith("vaapi=", StringComparison.Ordinal) || w.StartsWith("drm=", StringComparison.Ordinal)))
            {
                int dp = w.IndexOf(':', StringComparison.Ordinal), at = w.IndexOf('@', StringComparison.Ordinal);
                var node = dp > 0 && (at < 0 || at > dp) ? w[(dp + 1)..].Split(',')[0] : null;
                if (Lanenode.IsRendernode(node))
                {
                    return node;
                }
            }
        }

        return null;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _timer = _klok.CreateTimer(_ => StemVeilig(), null, _interval, _interval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Dispose();
        _timer = null;
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    /// <summary>Relatieve bezetting per node: Σ 1/max over de tellende toewijzingen (zonder <paramref name="zonder"/>).</summary>
    private Dictionary<string, double> Bezetting(IReadOnlyList<Lanekandidaat> nodes, DateTimeOffset nu, string zonder)
    {
        var perNode = nodes.ToDictionary(n => n.NodeId, StringComparer.Ordinal);
        var uit = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (sleutel, t) in _toewijzingen)
        {
            if (sleutel == zonder || !Telt(sleutel, t, nu) || !perNode.TryGetValue(t.NodeId, out var node))
            {
                continue;
            }

            // Onbekende werkklasse (waargenomen zonder planner): de zwaarste klasse van die node (kleinste capaciteit).
            var max = t.Werkklasse is { } k && node.Capaciteit.TryGetValue(k, out var c) && c.Max > 0
                ? c.Max
                : node.Capaciteit.Values.Where(v => v.Max > 0).Select(v => v.Max).DefaultIfEmpty(1).Min();
            uit[t.NodeId] = uit.GetValueOrDefault(t.NodeId) + (1.0 / max);
        }

        return uit;
    }

    /// <summary>Telt mee: levend bij de laatste afstemming, net toegewezen (het proces kan nog starten) of vastgehouden (groepspauze).</summary>
    private bool Telt(string sleutel, Lanetoewijzing t, DateTimeOffset nu) => t.Levend || nu - t.Gemaakt < _opstart || Gehouden(sleutel, nu);

    private bool Gehouden(string sleutel, DateTimeOffset nu) => _houd.TryGetValue(sleutel, out var tot) && tot > nu;

    private void StemVeilig()
    {
        // Zonder luisterende socket of met Devices uit (ook bij een onveilige opslag) kiest de planner niets: niets af te
        // stemmen, geen sessiebron, geen GPU-assistent en geen opslag nodig (één opslagmelding, OpslagTerugvalTests).
        if (!_aan())
        {
            return;
        }

        try
        {
            // G7/G8 ook zonder wrapper: de stand hoort in de status en health, ook als de server upstream kiest.
            Controleer();
            if (_socket)
            {
                Stem();
            }
        }
#pragma warning disable CA1031 // De afstemming mag de server nooit raken; volgende ronde opnieuw.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning(fout, "Jelly Leon Devices: afstemming van de lanes mislukt.");
        }
    }
}
