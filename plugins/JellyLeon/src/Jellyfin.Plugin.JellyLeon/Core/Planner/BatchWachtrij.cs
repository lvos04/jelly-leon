using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Modules;

namespace Jellyfin.Plugin.JellyLeon.Core.Planner;

/// <summary>
/// Eén zware taak in de wachtrij: van welke module, welk jobtype, welke prioriteit en welk bestand. <c>Van</c> alleen bij
/// <see cref="BeeldJob"/>: het begin van de staart in seconden.
/// </summary>
internal sealed record BatchTaak(long Id, string Module, string JobType, int Prioriteit, string Bron, string Afnemer, double? Van = null)
{
    /// <summary>De beeldpas van F6 (S-G2-44): staart, vensters en grenzen in één werkertaak <c>beeldpas</c>.</summary>
    public const string BeeldJob = "segments.window_video";
}

/// <summary>Wat een module aan de planner levert: alleen jobtype, prioriteit en bestand (ADR-0018 punt 1).</summary>
internal sealed record BatchVraag(string JobType, int Prioriteit, string Bron);

/// <summary>Een module die zelf zware taken aandraagt (de eerste is Quality met <c>quality.scan</c>).</summary>
internal interface IBatchBron
{
    /// <summary>De taken van deze module voor de bestanden onder <paramref name="mediamappen"/>; nooit een eigen thread of venster.</summary>
    IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen);
}

/// <summary>
/// De ene wachtrij voor het zware werk van alle modules (B03-018 deel c, S-G1-36). Alleen een zwaar jobtype van een actieve
/// module dat een bestandspas vraagt, elk bestand per jobtype één keer en hooguit <see cref="Max"/> taken; alleen in het
/// geheugen (geen pad in een log of database). De planner neemt de taak met de hoogste prioriteit, bij gelijke prioriteit
/// de oudste. Ook de aanvragen van <see cref="Bestandskenmerken"/> komen hier binnen.
/// </summary>
internal sealed class BatchWachtrij : IBestandspasAanvragen
{
    public const int Max = 10_000;

    private readonly ModuleRegistry _modules;
    private readonly object _slot = new();
    private readonly List<BatchTaak> _rij = [];
    private readonly HashSet<(string JobType, string Bron)> _gevraagd = [];
    private long _volgende;

    public BatchWachtrij(ModuleRegistry modules)
    {
        _modules = modules;
    }

    public int Aantal
    {
        get
        {
            lock (_slot)
            {
                return _rij.Count;
            }
        }
    }

    /// <summary>Gets de actieve modules die zelf zware taken aandragen.</summary>
    public IReadOnlyList<IJellyLeonModule> Bronnen => _modules.Actief.Where(m => m is IBatchBron).ToList();

    /// <summary>Zet één taak in de rij; <c>false</c> als het jobtype niet van een actieve <paramref name="module"/> is, geen bestandspas vraagt, het pad niet absoluut is of de rij vol is.</summary>
    public bool Voeg(string module, string jobType, int prioriteit, string bron, double? van = null)
    {
        ArgumentNullException.ThrowIfNull(bron);
        if (PlannerRegels.Kosten(jobType) != Kostenklasse.Zwaar || PlannerRegels.Afnemer(jobType) is not string afnemer
            || !Path.IsPathFullyQualified(bron) || bron.Contains('\0', StringComparison.Ordinal)
            || (jobType == BatchTaak.BeeldJob) != van.HasValue || van is < 0 or >= 1e6 || (van.HasValue && !double.IsFinite(van.Value))
            || !_modules.Actief.Any(m => m.Slug == module && m.JobTypes.Contains(jobType, StringComparer.Ordinal)))
        {
            return false;
        }

        lock (_slot)
        {
            if (_gevraagd.Contains((jobType, bron)))
            {
                return true;
            }

            if (_rij.Count >= Max)
            {
                return false;
            }

            _gevraagd.Add((jobType, bron));
            _rij.Add(new BatchTaak(++_volgende, module, jobType, prioriteit, bron, afnemer, van));
            return true;
        }
    }

    /// <summary>Een aanvraag van de kenmerkendienst: het jobtype van een actieve module met deze afnemer, prioriteit 0.</summary>
    public bool VraagAan(string mediapad, string afnemer)
    {
        var eigenaar = _modules.Actief
            .SelectMany(m => m.JobTypes.Select(j => (Module: m.Slug, JobType: j)))
            .FirstOrDefault(p => PlannerRegels.Afnemer(p.JobType) == afnemer);
        return eigenaar.JobType is not null && Voeg(eigenaar.Module, eigenaar.JobType, 0, mediapad);
    }

    /// <summary>Een beeldpas voor F6 (staart vanaf <paramref name="van"/> s), alleen als een actieve module het jobtype heeft.</summary>
    public bool VraagBeeldAan(string mediapad, double van)
    {
        var eigenaar = _modules.Actief.FirstOrDefault(m => m.JobTypes.Contains(BatchTaak.BeeldJob, StringComparer.Ordinal));
        return eigenaar is not null && Voeg(eigenaar.Slug, BatchTaak.BeeldJob, 0, mediapad, van);
    }

    /// <summary>Vraagt elke actieve module met taken om haar taken; geeft het aantal nieuwe taken.</summary>
    public int Vul(IReadOnlyList<string> mediamappen)
    {
        var voor = Aantal;
        foreach (var module in Bronnen)
        {
            foreach (var vraag in ((IBatchBron)module).BatchTaken(mediamappen))
            {
                if (!Voeg(module.Slug, vraag.JobType, vraag.Prioriteit, vraag.Bron) && Aantal >= Max)
                {
                    break;
                }
            }
        }

        return Aantal - voor;
    }

    /// <summary>De volgende taak; taken van een module die intussen uit staat vallen weg. <c>false</c> als er geen is.</summary>
    public bool ProbeerNeem(out BatchTaak? taak)
    {
        var actief = _modules.Actief.Select(m => m.Slug).ToHashSet(StringComparer.Ordinal);
        lock (_slot)
        {
            foreach (var weg in _rij.Where(t => !actief.Contains(t.Module)).ToList())
            {
                Verwijder(weg);
            }

            taak = _rij.OrderByDescending(t => t.Prioriteit).ThenBy(t => t.Id).FirstOrDefault();
            if (taak is not null)
            {
                Verwijder(taak);
            }

            return taak is not null;
        }
    }

    /// <summary>Het aantal wachtende taken per module.</summary>
    public IReadOnlyDictionary<string, int> PerModule()
    {
        lock (_slot)
        {
            return _rij.GroupBy(t => t.Module, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
    }

    /// <summary>Het aantal wachtende taken per jobtype van één module.</summary>
    public IReadOnlyDictionary<string, int> PerJobType(string module)
    {
        lock (_slot)
        {
            return _rij.Where(t => t.Module == module).GroupBy(t => t.JobType, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
    }

    private void Verwijder(BatchTaak taak)
    {
        _rij.Remove(taak);
        _gevraagd.Remove((taak.JobType, taak.Bron));
    }
}
