using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>De uitkomst van een plan-aanvraag: nieuw in de rij, al aanwezig, of direct uitgevoerd (niveau 0).</summary>
internal sealed record PlanUitkomst(string Stand, long? JobId, int Positie);

/// <summary>
/// De kwaliteitscontrole van niveau 0, 1 en 1,5 (B03-051) en 2 (B03-052): triggers (ItemAdded, ItemUpdated, ItemRemoved, na de bibliotheekscan en
/// MediaGuard-vervangingen), de planning via de ene wachtrij van S-G3-02 en het verwerken van de uitkomst van de werker. Niveau 2 (volledige
/// decode in brokken van 10 min met checkpoint) alleen voor nieuwe bestanden (hooguit 24 uur), door MediaGuard vervangen bestanden en op verzoek (BG-23). Leest de server
/// alleen via <see cref="IKwaliteitBron"/>, schrijft alleen in quality.db, en opent nooit een mediabestand zelf.
/// </summary>
internal sealed class QualityDienst : IHostedService, IDisposable
{
    public const int BatchPerTik = 200;
    public const int PrioriteitNieuw = 3;
    public const int PrioriteitVervangen = 4;

    /// <summary>Niveau 2 automatisch alleen voor een bestand dat hooguit zo oud is (mtime); de hele bibliotheek pas na BG-23.</summary>
    public static readonly TimeSpan NieuwGrens = TimeSpan.FromHours(24);

    private readonly QualityModule _module;
    private readonly IKwaliteitBron _bron;
    private readonly BatchWachtrij _rij;
    private readonly ModuleRegistry _modules;
    private readonly IServiceProvider _diensten;
    private readonly TimeProvider _klok;
    private readonly ILogger<QualityDienst> _log;
    private readonly ConcurrentDictionary<Guid, int> _wacht = new();
    private readonly ConcurrentDictionary<string, (IReadOnlyList<Bevinding> Eerste, string? Vingerafdruk)> _verificatie = new(StringComparer.Ordinal);
    private ITimer? _timer;
    private MediaGuardClient? _mg;
    private readonly ConcurrentDictionary<string, byte> _vervangen = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, int> _brokOpnieuw = new(); // volgend brok dat de rij weigerde (vol of module inactief): elke tik opnieuw
    private int _bezig;
    private int _vervangBezig;
    private int _hervat;

    public QualityDienst(QualityModule module, IKwaliteitBron bron, BatchWachtrij rij, ModuleRegistry modules, IServiceProvider diensten, TimeProvider klok, ILogger<QualityDienst> log)
    {
        _module = module;
        _bron = bron;
        _rij = rij;
        _modules = modules;
        _diensten = diensten;
        _klok = klok;
        _log = log;
    }

    internal int VerificatieOpen => _verificatie.Count;

    private bool Aan => _modules.Actief.Any(m => m.Slug == QualityModule.ModuleSlug);

    /// <summary>Dezelfde bewaking als <see cref="QualityModule.BatchTaken"/>: alleen een gezonde module (alleen-lezen mount, eigen opslag open) plant scans.</summary>
    private bool Gezond => _module.Toestand(_bron.ToegestaneMappen()).State == "healthy";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _bron.Volg(OpItem);
        _rij.Afgerond += OpAfgerond;
        if (_diensten.GetService(typeof(MediaGuardClient)) is MediaGuardClient mg)
        {
            _mg = mg;
            mg.Vervangen += OpVervangen;
        }

        _timer = _klok.CreateTimer(_ => Verwerk(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _bron.LaatLos(OpItem);
        _rij.Afgerond -= OpAfgerond;
        if (_mg is not null)
        {
            _mg.Vervangen -= OpVervangen;
            _mg = null;
        }

        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>
    /// Plant één item op een niveau (<c>0</c>, <c>1</c>, <c>1.5</c> of <c>2</c>); niveau 0 loopt direct. Niveau 2 hervat vanaf het checkpoint als het
    /// bestand sinds dat checkpoint niet veranderde (grootte en mtime), anders vanaf het begin. Gooit niets voor een geweigerde taak.
    /// </summary>
    public PlanUitkomst Plan(KwaliteitItem item, string niveau, int prioriteit)
    {
        if (niveau == "0")
        {
            Inventariseer(item);
            return new PlanUitkomst("direct", null, 0);
        }

        if (!Gezond)
        {
            return new PlanUitkomst("geweigerd", null, 0);
        }

        var jobType = niveau switch { "1" => QualityModule.StructureJob, "2" => QualityModule.FullJob, _ => QualityModule.SampleJob };
        if (_rij.Bevat(jobType, item.Pad) || (niveau == "1" && _rij.Bevat(QualityModule.SampleJob, item.Pad)))
        {
            return new PlanUitkomst("bestond", _rij.Zoek(jobType, item.Pad)?.Id, _rij.Zoek(jobType, item.Pad)?.Positie ?? 0);
        }

        double? van = null;
        if (niveau == "2")
        {
            var info = new FileInfo(item.Pad);
            van = _module.Checkpoint(item.Id, item.Pad) is { } cp && info.Exists && cp.Grootte == info.Length && cp.Mtime == Mtime(info) ? cp.Van : 0;
            if (van == 0)
            {
                _module.WisCheckpoint(item.Id);
            }
        }

        if (!_rij.Voeg(QualityModule.ModuleSlug, jobType, prioriteit, item.Pad, van))
        {
            return new PlanUitkomst("geweigerd", null, 0);
        }

        var plek = _rij.Zoek(jobType, item.Pad);
        return new PlanUitkomst("nieuw", plek?.Id, plek?.Positie ?? 0);
    }

    /// <summary>Niveau 0: de sporen die Jellyfin al kent. Raakt het mediabestand alleen met een stat aan (grootte en mtime), nooit met open.</summary>
    public void Inventariseer(KwaliteitItem item)
    {
        var info = new FileInfo(item.Pad);
        _module.BewaarUitkomst(item.Id, item.Bibliotheek, item.Pad, info.Exists ? info.Length : 0, Mtime(info), null, "0", Detectie.Niveau0(item.Sporen), _klok.GetUtcNow());
    }

    /// <summary>Na een bibliotheekscan: de bestanden die nog geen steekproef kregen in de rij, en niveau 0 voor items zonder dekking.</summary>
    public void NaScan(CancellationToken stop)
    {
        if (!Aan)
        {
            return;
        }

        if (Gezond)
        {
            _rij.Vul(_bron.ToegestaneMappen());
        }

        foreach (var item in _bron.Items())
        {
            stop.ThrowIfCancellationRequested();
            if (!_module.Dekking(item.Id)["level0"]!.GetValue<bool>())
            {
                Inventariseer(item);
            }
        }
    }

    private void OpItem(Guid id, KwaliteitGebeurtenis wat)
    {
        if (!Aan)
        {
            return;
        }

        if (wat == KwaliteitGebeurtenis.Verwijderd)
        {
            _module.Vervallen(id, _klok.GetUtcNow());
            return;
        }

        _wacht[id] = Math.Max(_wacht.GetValueOrDefault(id), wat == KwaliteitGebeurtenis.Toegevoegd ? PrioriteitNieuw : 2);
    }

    /// <summary>Plant de gebundelde items van de triggers; een storm van events kost zo één korte ronde per tik.</summary>
    internal void Verwerk()
    {
        if (Interlocked.Exchange(ref _bezig, 1) == 1)
        {
            return;
        }

        try
        {
            if (!Gezond)
            {
                return; // de gebundelde items blijven staan tot de module weer gezond is
            }

            if (Interlocked.Exchange(ref _hervat, 1) == 0)
            {
                // Na een herstart staat de wachtrij leeg: elke onderbroken volledige controle gaat vanaf haar checkpoint verder.
                foreach (var id in _module.Checkpoints())
                {
                    if (_bron.Item(id) is { } open)
                    {
                        Plan(open, "2", PrioriteitNieuw);
                    }
                    else
                    {
                        _module.WisCheckpoint(id);
                    }
                }
            }

            foreach (var (id, prioriteit) in _brokOpnieuw.ToList())
            {
                _brokOpnieuw.TryRemove(id, out _);
                if (_bron.Item(id) is { } item && Plan(item, "2", prioriteit).Stand == "geweigerd")
                {
                    _brokOpnieuw[id] = prioriteit;
                }
            }

            foreach (var (id, prioriteit) in _wacht.Take(BatchPerTik).ToList())
            {
                _wacht.TryRemove(id, out _);
                if (_bron.Item(id) is not { } item)
                {
                    continue;
                }

                Inventariseer(item);
                var info = new FileInfo(item.Pad);
                if (info.Exists && !_module.Gecontroleerd(item.Pad, info.Length, Mtime(info), "1.5"))
                {
                    Plan(item, "1.5", prioriteit);
                }

                // BG-23: niveau 2 alleen voor een nieuw bestand (ItemAdded, mtime hooguit 24 uur oud).
                if (info.Exists && prioriteit == PrioriteitNieuw && _klok.GetUtcNow() - info.LastWriteTimeUtc <= NieuwGrens
                    && !_module.Gecontroleerd(item.Pad, info.Length, Mtime(info), "2"))
                {
                    Plan(item, "2", PrioriteitNieuw);
                }
            }
        }
#pragma warning disable CA1031 // Een mislukte ronde mag de server nooit laten stoppen; de volgende tik probeert het opnieuw.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon kwaliteit: verwerken van de triggers mislukt ({Soort}).", fout.GetType().Name);
        }
        finally
        {
            Interlocked.Exchange(ref _bezig, 0);
        }
    }

    private void OpVervangen(string sleutel) => _ = Task.Run(() => VerwerkVervangen(sleutel));

    /// <summary>
    /// Een door MediaGuard vervangen bestand: oude bevindingen vervallen, niveau 0 en een nieuwe steekproef met prioriteit.
    /// Eén verwerker tegelijk; sleutels die intussen binnenkomen gaan mee in dezelfde bibliotheekronde.
    /// shortcut: MediaGuard geeft alleen een sleutel (geen pad), dus één ronde over de toegestane bibliotheken per groep sleutels; een pad-index zodra dat te traag blijkt.
    /// </summary>
    internal void VerwerkVervangen(string sleutel)
    {
        _vervangen[sleutel] = 0;
        do
        {
            if (Interlocked.Exchange(ref _vervangBezig, 1) == 1)
            {
                return;
            }

            try
            {
                while (!_vervangen.IsEmpty)
                {
                    var sleutels = _vervangen.Keys.ToHashSet(StringComparer.Ordinal);
                    foreach (var k in sleutels)
                    {
                        _vervangen.TryRemove(k, out _);
                    }

                    VervangenRonde(sleutels);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _vervangBezig, 0);
            }
        }
        while (!_vervangen.IsEmpty);
    }

    private void VervangenRonde(HashSet<string> sleutels)
    {
        try
        {
            if (!Aan || !Gezond)
            {
                return;
            }

            var gezien = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in _bron.Items())
            {
                var k = MediaGuardClient.BestandSleutel(item.Pad);
                if (!sleutels.Contains(k))
                {
                    continue;
                }

                _module.Vervallen(item.Id, _klok.GetUtcNow());
                Inventariseer(item);
                Plan(item, "1.5", PrioriteitVervangen);
                if (!DoorMediaGuardGedecodeerd(k, item.Pad))
                {
                    Plan(item, "2", PrioriteitVervangen);
                }
                if (gezien.Add(k) && gezien.Count == sleutels.Count)
                {
                    break;
                }
            }
        }
#pragma warning disable CA1031 // Een mislukte vervanging mag de MediaGuard-poller niet raken.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon kwaliteit: vervangen bestand niet verwerkt ({Soort}).", fout.GetType().Name);
        }
    }

    /// <summary>
    /// Heeft MediaGuard dit vervangen bestand al helemaal gedecodeerd? Alleen als de vrijgavecontrole slaagde met <c>volledige-decode</c> en
    /// <c>ongewijzigd-sinds-activatie</c>, en ná de laatste wijziging van het bestand (mtime). Dan is niveau 2 dubbel werk.
    /// </summary>
    private bool DoorMediaGuardGedecodeerd(string sleutel, string pad)
    {
        if (_mg is not { } mg)
        {
            return false;
        }

        return NaLaatsteWijziging(mg.VrijgaveAsync(sleutel, CancellationToken.None).GetAwaiter().GetResult(), pad);
    }

    /// <summary>Telt de vrijgavecontrole voor dit bestand: alleen als ze ná de laatste wijziging (mtime) liep.</summary>
    internal static bool NaLaatsteWijziging(DateTimeOffset? vrijgave, string pad) =>
        vrijgave is { } m && File.Exists(pad) && m > File.GetLastWriteTimeUtc(pad);

    private void OpAfgerond(BatchTaak taak, JsonObject? klaar, string? fout)
    {
        if (taak.Module != QualityModule.ModuleSlug || PlannerRegels.KwaliteitNiveau(taak.JobType) is not string niveau || _bron.ItemVanPad(taak.Bron) is not { } item)
        {
            return;
        }

        var nu = _klok.GetUtcNow();
        if (taak.JobType == QualityModule.VerifyJob && (fout is not null || klaar is null))
        {
            _verificatie.TryRemove(taak.Bron, out _); // een mislukte verificatierun laat geen wees achter
        }

        if (fout is not null || klaar is null)
        {
            // Een mislukte pas laat eerdere bevindingen staan en voegt alleen de reden "niet te controleren" toe; nooit groen.
            _module.BewaarOnbekend(item.Id, item.Bibliotheek, Detectie.Niet(fout ?? "worker_failed"), nu);
            if (niveau == "2")
            {
                _module.WisCheckpoint(item.Id);
            }

            return;
        }

        if (niveau == "2")
        {
            Volledig(item, taak, klaar, nu);
            return;
        }

        IReadOnlyList<Bevinding> gevonden;
        try
        {
            gevonden = Detectie.Niveau1(klaar);
        }
        catch (OnbekendVoorvoegselException)
        {
            _log.LogWarning("Jelly Leon kwaliteit: onbekend voorvoegsel in de foutregels; het item blijft onbekend.");
            _verificatie.TryRemove(taak.Bron, out _);
            _module.BewaarOnbekend(item.Id, item.Bibliotheek, Detectie.OnbekendLog(), nu);
            return;
        }

        var afdruk = klaar["vingerafdruk"]!.AsObject();
        var vinger = afdruk["grootte"]!.GetValue<long>() + ":" + afdruk["sha256"]!.GetValue<string>();
        if (taak.JobType == QualityModule.VerifyJob)
        {
            Verifieer(item, taak.Bron, vinger, gevonden, nu);
            return;
        }

        var info = new FileInfo(taak.Bron);
        var nieuw = _module.BewaarUitkomst(item.Id, item.Bibliotheek, taak.Bron, afdruk["grootte"]!.GetValue<long>(), Mtime(info), vinger, niveau, gevonden, nu);
        if (nieuw.Count > 0)
        {
            // Hoog of middel moet in een tweede, onafhankelijke run terugkomen (BOUWPLAN F4.3.3 punt 2).
            _verificatie[taak.Bron] = (nieuw, vinger);
            if (!_rij.Voeg(QualityModule.ModuleSlug, QualityModule.VerifyJob, 1, taak.Bron))
            {
                _verificatie.TryRemove(taak.Bron, out _);
            }
        }
    }

    /// <summary>
    /// Eén brok van niveau 2 is klaar: bij een volgend brok het checkpoint bijwerken en het volgende brok in de rij; na het laatste brok de
    /// bevindingen over het hele bestand. Veranderde het bestand tussen twee brokken, dan begint de controle opnieuw.
    /// </summary>
    private void VolgendBrok(KwaliteitItem item, BatchTaak taak, double van)
    {
        if (!_rij.Voeg(QualityModule.ModuleSlug, QualityModule.FullJob, taak.Prioriteit, taak.Bron, van))
        {
            _brokOpnieuw[item.Id] = taak.Prioriteit; // de volgende tik plant het brok opnieuw vanaf het checkpoint
        }
    }

    private void Volledig(KwaliteitItem item, BatchTaak taak, JsonObject klaar, DateTimeOffset nu)
    {
        var afdruk = klaar["vingerafdruk"]!.AsObject();
        var grootte = afdruk["grootte"]!.GetValue<long>();
        var vinger = grootte + ":" + afdruk["sha256"]!.GetValue<string>();
        var van = taak.Van ?? 0;
        var checkpoint = _module.Checkpoint(item.Id, taak.Bron);
        if (van > 0 && (checkpoint is not { } c || c.Vingerafdruk != vinger || c.Van != van))
        {
            _module.WisCheckpoint(item.Id);
            VolgendBrok(item, taak, 0);
            return;
        }

        var deel = klaar["volledig"] as JsonObject;
        if (deel?["exitcode"]?.GetValue<int>() is int code && code != 0 && deel["fouten"] is JsonArray { Count: 0 })
        {
            // ffmpeg stopte zonder foutregel (OOM, SIGKILL, crash): het brok is niet helemaal gedecodeerd, dus nooit groen.
            // Met foutregels verklaren die de exitcode en blijven het bevindingen.
            _module.WisCheckpoint(item.Id);
            _module.BewaarOnbekend(item.Id, item.Bibliotheek, Detectie.Niet("media_decode_failed") with { Niveau = "2" }, nu);
            return;
        }

        var brokken = van > 0 ? checkpoint!.Value.Brokken : [];
        if (deel is not null)
        {
            brokken.Add(deel.DeepClone());
        }

        if (deel is not null && deel["laatste"]?.GetValue<bool>() == false)
        {
            var volgende = deel["tot_s"]!.GetValue<double>();
            _module.BewaarCheckpoint(item.Id, taak.Bron, grootte, Mtime(new FileInfo(taak.Bron)), vinger, volgende, brokken, nu);
            VolgendBrok(item, taak, volgende);
            return;
        }

        _module.WisCheckpoint(item.Id);
        IReadOnlyList<Bevinding> gevonden;
        try
        {
            gevonden = Detectie.Niveau2(klaar, [.. brokken.Select(b => b!.AsObject())]);
        }
        catch (OnbekendVoorvoegselException)
        {
            _log.LogWarning("Jelly Leon kwaliteit: onbekend voorvoegsel in de foutregels van niveau 2; het item blijft onbekend.");
            _module.BewaarOnbekend(item.Id, item.Bibliotheek, Detectie.OnbekendLog() with { Niveau = "2" }, nu);
            return;
        }

        var nieuw = _module.BewaarUitkomst(item.Id, item.Bibliotheek, taak.Bron, grootte, Mtime(new FileInfo(taak.Bron)), vinger, "2", gevonden, nu);

        // De lokalisatie is een tweede, onafhankelijke decode die de fout terugvond: daarmee is een gelokaliseerde decodeerfout geverifieerd.
        // Andere bevindingen van niveau 2 blijven open (de metingen zijn deterministisch; een tweede run voegt niets toe).
        foreach (var b in nieuw.Where(b => b.Type == "decode_error" && b.Gelokaliseerd))
        {
            _module.Verifieer(item.Id, b, true, nu);
        }
    }

    private void Verifieer(KwaliteitItem item, string pad, string vinger, IReadOnlyList<Bevinding> tweede, DateTimeOffset nu)
    {
        if (!_verificatie.TryRemove(pad, out var eerste))
        {
            return;
        }

        if (eerste.Vingerafdruk != vinger)
        {
            // Het bestand veranderde tussen de runs (bijvoorbeeld een MediaGuard-vervanging): de bevinding vervalt en een nieuwe scan volgt.
            _module.Vervallen(item.Id, nu);
            Plan(item, "1.5", PrioriteitNieuw);
            return;
        }

        var sleutels = tweede.Select(b => b.Sleutel).ToHashSet(StringComparer.Ordinal);
        foreach (var b in eerste.Eerste)
        {
            _module.Verifieer(item.Id, b, sleutels.Contains(b.Sleutel), nu);
        }
    }

    private static long Mtime(FileInfo info) => info.Exists ? new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeSeconds() : 0;
}
