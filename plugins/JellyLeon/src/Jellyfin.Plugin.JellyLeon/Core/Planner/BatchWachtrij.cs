using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Modules;

namespace Jellyfin.Plugin.JellyLeon.Core.Planner;

/// <summary>
/// Eén zware taak in de wachtrij: van welke module, welk jobtype, welke prioriteit en welk bestand. <c>Van</c> alleen bij
/// de beeldpas (<see cref="StaartJob"/> en <see cref="BeeldJob"/>): het begin van de staart in seconden.
/// </summary>
internal sealed record BatchTaak(long Id, string Module, string JobType, int Prioriteit, string Bron, string Afnemer, double? Van = null)
{
    /// <summary>Fase 1 van de beeldpas van F6 (S-G4-17): alleen de sleutelbeelden van de staart (werkertaak <c>beeldpas</c>, fase <c>staart</c>).</summary>
    public const string StaartJob = "segments.tail_keyframes";

    /// <summary>Fase 2 van de beeldpas van F6 (S-G2-44, S-G4-17): vensters en grenzen (fase <c>vensters</c>), na <see cref="StaartJob"/>.</summary>
    public const string BeeldJob = "segments.window_video";
}

/// <summary>De geschatte kosten van een jobtype voor één codecklasse (bijvoorbeeld <c>h264_1080p</c> of <c>hevc10_4k</c>).</summary>
internal sealed record CodecSchatting(string Codecklasse, long GeheugenBytes, double CpuSPerMediaS);

/// <summary>De kostenschatting die een module bij de planner aanmeldt (B03-078): threads, prioriteit en per codecklasse.</summary>
internal sealed record TaakKosten(string JobType, int Threads, int Prioriteit, IReadOnlyList<CodecSchatting> PerCodec);

/// <summary>Een module die per jobtype een kostenschatting aanmeldt; de planner toont ze en weigert een schatting boven de grens.</summary>
internal interface ITaakKosten
{
    /// <summary>Gets de schattingen, één per jobtype van de module.</summary>
    IReadOnlyList<TaakKosten> Kosten { get; }
}

/// <summary>Wat een module aan de planner levert: alleen jobtype, prioriteit en bestand (ADR-0018 punt 1).</summary>
internal sealed record BatchVraag(string JobType, int Prioriteit, string Bron);

/// <summary>Een module die zelf zware taken aandraagt (de eerste is Quality met <c>quality.scan</c>).</summary>
internal interface IBatchBron
{
    /// <summary>De taken van deze module voor de bestanden onder <paramref name="mediamappen"/>; nooit een eigen thread of venster.</summary>
    IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen);
}

/// <summary>Een module die het antwoord van haar eigen werkertaak overneemt (alleen taken die geen bestandspas zijn, bijvoorbeeld <c>subtitle.inventory</c>).</summary>
internal interface IBatchUitkomst
{
    /// <summary>Neemt het <c>klaar</c>-antwoord van de werker over; gooit nooit voor een ongeldig antwoord (dat valt weg).</summary>
    void NeemOp(BatchTaak taak, System.Text.Json.Nodes.JsonObject klaar, DateTimeOffset nu);

    /// <summary>Het verzoek aan de werker voor deze taak, of null voor het standaardverzoek <c>{taak, bron}</c> (S-G3-06: de sync heeft ook de video nodig).</summary>
    System.Text.Json.Nodes.JsonObject? Verzoek(BatchTaak taak) => null;

    /// <summary>
    /// Voert de taak zelf uit in plaats van de werker (S-P5-104: <c>subtitle.translate</c>, omdat de werker het geheim van de motor nooit
    /// krijgt, ADR-0053), of null: dan de werker. Hetzelfde antwoord als de werker (<c>klaar</c> of <c>fout</c>); de planner kiest het moment.
    /// </summary>
    System.Threading.Tasks.Task<JsonObject>? VoerZelfUitAsync(BatchTaak taak, System.Threading.CancellationToken annulering) => null;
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

    /// <summary>
    /// Een taak is klaar of mislukt (S-G3-11): het resultaat van de werker (<c>klaar</c>) of de foutcode. Alleen voor taken die een
    /// module zelf verwerkt (de kwaliteitspas); een ontvanger die faalt laat de planner nooit vallen.
    /// </summary>
    public event Action<BatchTaak, JsonObject?, string?>? Afgerond;

    /// <summary>Gets de actieve modules.</summary>
    public IReadOnlyList<IJellyLeonModule> Modules => _modules.Actief.ToList();

    /// <summary>Gets de actieve modules die zelf zware taken aandragen.</summary>
    public IReadOnlyList<IJellyLeonModule> Bronnen => _modules.Actief.Where(m => m is IBatchBron).ToList();

    /// <summary>Zet één taak in de rij; <c>false</c> als het jobtype niet van een actieve <paramref name="module"/> is, geen bestandspas vraagt, het pad niet absoluut is of de rij vol is.</summary>
    public bool Voeg(string module, string jobType, int prioriteit, string bron, double? van = null)
    {
        ArgumentNullException.ThrowIfNull(bron);
        var eigenaar = _modules.Actief.FirstOrDefault(m => m.Slug == module && m.JobTypes.Contains(jobType, StringComparer.Ordinal));
        if (PlannerRegels.Kosten(jobType) != Kostenklasse.Zwaar || PlannerRegels.Afnemer(jobType) is not string afnemer
            || !Path.IsPathFullyQualified(bron) || bron.Contains('\0', StringComparison.Ordinal)
            || (van.HasValue ? PlannerRegels.BeeldFase(jobType) is null && PlannerRegels.KwaliteitNiveau(jobType) is not ("2" or "verify") : PlannerRegels.BeeldFase(jobType) is not null)
            || van is < 0 or >= 1e6 || (van.HasValue && !double.IsFinite(van.Value))
            || eigenaar is null || (Schatting(eigenaar, jobType) is { } kosten && PlannerRegels.KostenAfwijking(kosten) is not null))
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

    /// <summary>Staat dit jobtype voor dit bestand al in de rij?</summary>
    public bool Bevat(string jobType, string bron)
    {
        lock (_slot)
        {
            return _gevraagd.Contains((jobType, bron));
        }
    }

    /// <summary>Het ID en de plaats (1 = eerstvolgende) van een wachtende taak, of null.</summary>
    public (long Id, int Positie)? Zoek(string jobType, string bron)
    {
        lock (_slot)
        {
            var volgorde = _rij.OrderByDescending(t => t.Prioriteit).ThenBy(t => t.Id).ToList();
            var plek = volgorde.FindIndex(t => t.JobType == jobType && t.Bron == bron);
            return plek < 0 ? null : (volgorde[plek].Id, plek + 1);
        }
    }

    /// <summary>Meldt de uitkomst van een taak aan de module; een fout van de ontvanger stopt de planner niet.</summary>
    internal void MeldAfgerond(BatchTaak taak, JsonObject? klaar, string? fout)
    {
#pragma warning disable CA1031 // De planner mag nooit stoppen door een ontvanger.
        try
        {
            Afgerond?.Invoke(taak, klaar, fout);
        }
        catch (Exception)
        {
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Een aanvraag van de kenmerkendienst: het zware bestandspas-jobtype (geen beeldpas) van een actieve module met deze
    /// afnemer, met de aangemelde prioriteit (anders 0).
    /// </summary>
    public bool VraagAan(string mediapad, string afnemer)
    {
        var eigenaar = _modules.Actief
            .SelectMany(m => m.JobTypes.Select(j => (Module: m, JobType: j)))
            .FirstOrDefault(p => PlannerRegels.Afnemer(p.JobType) == afnemer && PlannerRegels.Kosten(p.JobType) == Kostenklasse.Zwaar
                && PlannerRegels.BeeldFase(p.JobType) is null && !PlannerRegels.IsTekstTaak(p.JobType));
        return eigenaar.JobType is not null && Voeg(eigenaar.Module.Slug, eigenaar.JobType, Prioriteit(eigenaar.Module, eigenaar.JobType), mediapad);
    }

    /// <summary>Een fase van de beeldpas voor F6 (staart vanaf <paramref name="van"/> s), alleen als een actieve module het jobtype heeft.</summary>
    public bool VraagBeeldAan(string mediapad, double van, string jobType)
    {
        var eigenaar = PlannerRegels.BeeldFase(jobType) is null ? null
            : _modules.Actief.FirstOrDefault(m => m.JobTypes.Contains(jobType, StringComparer.Ordinal));
        return eigenaar is not null && Voeg(eigenaar.Slug, jobType, Prioriteit(eigenaar, jobType), mediapad, van);
    }

    /// <summary>De aangemelde kostenschatting van een jobtype, of null als de module er geen aanmeldt.</summary>
    internal static TaakKosten? Schatting(IJellyLeonModule module, string jobType) =>
        (module as ITaakKosten)?.Kosten.FirstOrDefault(k => k.JobType == jobType);

    private static int Prioriteit(IJellyLeonModule module, string jobType) => Schatting(module, jobType)?.Prioriteit ?? 0;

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

    /// <summary>
    /// De volgende taak waarvoor <paramref name="mag"/> waar is (de andere blijven staan); taken van een module die intussen
    /// uit staat vallen weg. <c>false</c> als er geen is.
    /// </summary>
    public bool ProbeerNeem(out BatchTaak? taak, Func<BatchTaak, bool>? mag = null)
    {
        var actief = _modules.Actief.Select(m => m.Slug).ToHashSet(StringComparer.Ordinal);
        lock (_slot)
        {
            foreach (var weg in _rij.Where(t => !actief.Contains(t.Module)).ToList())
            {
                Verwijder(weg);
            }

            taak = _rij.Where(t => mag?.Invoke(t) != false).OrderByDescending(t => t.Prioriteit).ThenBy(t => t.Id).FirstOrDefault();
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
