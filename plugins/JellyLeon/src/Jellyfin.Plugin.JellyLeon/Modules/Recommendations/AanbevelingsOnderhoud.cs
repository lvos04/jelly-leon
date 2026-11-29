using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Elk uur en na ItemAdded/ItemRemoved (gebundeld): wezen afstemmen als de module aan staat, 's nachts de
/// momentopname van huishoudsignalen bijwerken, en altijd de bewaartermijn van kopieën en exports handhaven. Schrijft alleen in de eigen database en <c>backups/</c>.
/// </summary>
internal sealed class AanbevelingsOnderhoud(IServiceProvider diensten, RecommendationsModule module, IModuleSwitches schakelaars,
    TimeProvider klok, ILogger<AanbevelingsOnderhoud> log) : BackgroundService
{
    private readonly Channel<bool> _wakker = Channel.CreateBounded<bool>(1);
    private bool _volgt;

    // Pas bij gebruik: zo faalt het aanmaken van de achtergrondtaak niet op een ontbrekende serverdienst.
    private AanbevelingsBibliotheek Bron => diensten.GetRequiredService<AanbevelingsBibliotheek>();

    private AanbevelingsProfielen Profielen => diensten.GetRequiredService<AanbevelingsProfielen>();

    /// <summary>Wekt de onderhoudsronde, bijvoorbeeld na een aangevraagde herberekening.</summary>
    internal void Wek() => _wakker.Writer.TryWrite(true);

    internal void Ronde() => Ronde(MagLicht());

    // De herberekening is licht CPU-werk (rec.rebuild): alleen als de planner dat nu toelaat, anders bij een volgende ronde.
    private bool MagLicht()
    {
        try
        {
            return diensten.GetService<BatchPlanner>()?.Mag(PlannerRegels.Kosten("rec.rebuild")) ?? true;
        }
        catch (Exception fout) when (fout is InvalidOperationException or System.IO.IOException)
        {
            return false;
        }
    }

    internal void Ronde(bool magLicht)
    {
        var aan = schakelaars.IsAan(RecommendationsModule.ModuleSlug);
        if (aan)
        {
            module.Afstemmen(Bron.Index(), klok.GetUtcNow());
            diensten.GetRequiredService<ProviderOrderService>().Ververs();
            if (magLicht && module.Meta("rebuild_state") == "queued")
            {
                Herbereken();
            }

            if (magLicht && module.WachtendeEvaluatie() is { } run)
            {
                Evalueer(run.Id);
            }

            module.MeldOvergang(klok.GetUtcNow());
        }

        // B03-034: huishoudsignalen alleen als nachtelijke momentopname; uit = de momentopname verdwijnt.
        if (!aan || !Profielen.HuishoudenAan)
        {
            module.WisHuishouden();
        }
        else if (Profielen.NachtAanDeBeurt(klok.GetUtcNow()))
        {
            module.ZetHuishouden(Bron.HuishoudKijkgedrag(Profielen.Delers(), CancellationToken.None), klok.GetUtcNow());
        }

        module.RuimOp(klok.GetUtcNow(), alles: false);
    }

    /// <summary>Telt items en warme en koude gebruikers (alleen aantallen; elk profiel door de eigen bril).</summary>
    private void Herbereken()
    {
        module.ZetMeta(("rebuild_state", "running"));
        var tijd = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var warm = 0;
            var koud = 0;
            foreach (var gebruiker in Profielen.Alle())
            {
                if (Bron.Opname(gebruiker, CancellationToken.None).Warm) { warm++; } else { koud++; }
            }

            module.HerberekeningKlaar(Bron.Index().Count, warm, koud, tijd.ElapsedMilliseconds, klok.GetUtcNow());
        }
        catch (Exception fout) when (fout is not OperationCanceledException)
        {
            log.LogWarning("Herberekening van de aanbevelingen mislukt ({Soort}).", fout.GetType().Name);
            module.HerberekeningMislukt();
        }
    }

    /// <summary>
    /// Lokale holdout-evaluatie: alleen volwassenen zonder <c>evaluation_opt_out</c>, alleen met de serverbrede
    /// toestemming, en alleen aggregaten in <c>rec_eval_run</c>. Leest kijkgegevens, schrijft niets in Jellyfin.
    /// </summary>
    private void Evalueer(string run)
    {
        module.EvaluatieStart(run);
        try
        {
            if (diensten.GetService<Func<Configuration.EvaluationOptions>>()?.Invoke().LocalHistoryConsent != true)
            {
                // Toestemming intussen ingetrokken: niets lezen.
                module.EvaluatieMislukt(run, klok.GetUtcNow());
                return;
            }

            var deelnemers = Profielen.Alle().Where(g => !Profielen.IsKind(g) && !Profielen.Effectief(g).EvaluatieUit)
                .Select(g => Bron.Opname(g, CancellationToken.None))
                .Select(o => (o.Profiel, (IReadOnlyList<Engine.Titel>)o.Titels)).ToList();
            module.EvaluatieKlaar(run, Engine.Evaluatie.Meet(deelnemers), klok.GetUtcNow());
        }
        catch (Exception fout) when (fout is not OperationCanceledException)
        {
            log.LogWarning("Evaluatie van de aanbevelingen mislukt ({Soort}).", fout.GetType().Name);
            module.EvaluatieMislukt(run, klok.GetUtcNow());
        }
    }

    private void Gewijzigd(object? afzender, ItemChangeEventArgs e) => _wakker.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!_volgt)
                    {
                        Bron.Volg(Gewijzigd);
                        _volgt = true;
                        // Een herberekening die bij een herstart halverwege bleef, gaat opnieuw in de wachtrij.
                        if (module.Meta("rebuild_state") == "running") { module.ZetMeta(("rebuild_state", "queued")); }
                    }

                    Ronde();
                }
                catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
                {
                    log.LogWarning("Aanbevelingsonderhoud wordt herhaald ({Soort}).", fout.GetType().Name);
                }

                using var uur = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                uur.CancelAfter(TimeSpan.FromHours(1));
                try
                {
                    await _wakker.Reader.ReadAsync(uur.Token).ConfigureAwait(false);
                    // Bundel een bibliotheekscan tot één ronde.
                    await Task.Delay(TimeSpan.FromSeconds(2), klok, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    // Het uurlijkse onderhoud is aan de beurt.
                }
            }
        }
        finally
        {
            if (_volgt)
            {
                Bron.LaatLos(Gewijzigd);
            }
        }
    }
}
