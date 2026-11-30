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

    internal void Ronde() => Ronde(MagLicht(), MagLicht);

    /// <summary>Alleen voor tests: vervangt de plannervraag tussen twee profielen van een lopende herberekening.</summary>
    internal Func<bool>? MagNu { get; set; }

    /// <summary>Hoe vaak een gepauzeerde herberekening de planner opnieuw vraagt.</summary>
    internal TimeSpan PauzeStap { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Aantal pauzes van de laatste herberekening of het laatste voorladen (B03-039, JLT-19).</summary>
    internal int Pauzes { get; private set; }

    /// <summary>B03-039: de opnamen van alle gebruikers zijn na de start (of na het aanzetten) één keer vooraf geladen.</summary>
    internal bool Voorgeladen { get; private set; }

    private CancellationToken _stop = CancellationToken.None;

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

    /// <summary>Eén ronde; <paramref name="opnieuw"/> vraagt de planner tussen twee profielen opnieuw (zonder: blijft <paramref name="magLicht"/>).</summary>
    internal void Ronde(bool magLicht, Func<bool>? opnieuw = null)
    {
        var aan = schakelaars.IsAan(RecommendationsModule.ModuleSlug);
        if (aan)
        {
            module.Afstemmen(Bron.Index(), klok.GetUtcNow());
            diensten.GetRequiredService<ProviderOrderService>().Ververs();
            if (module.Meta("rebuild_state") == "queued")
            {
                // F2.9.7: weigert de planner de wachtende herberekening, dan degraded/rebuild_not_allowed; het laatste model blijft.
                module.ZetMeta(("rebuild_not_allowed", magLicht ? null : "1"));
                if (magLicht)
                {
                    Herbereken(MagNu ?? opnieuw ?? (() => magLicht));
                }
            }
            else if (magLicht && !Voorgeladen)
            {
                Voorladen(MagNu ?? opnieuw ?? (() => magLicht));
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
    private void Herbereken(Func<bool> mag)
    {
        module.ZetMeta(("rebuild_state", "running"));
        var tijd = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var warm = 0;
            var koud = 0;
            Pauzes = 0;
            Bron.Vergeet();
            foreach (var gebruiker in Profielen.Alle())
            {
                WachtOpPlanner(mag);
                if (Bron.Opname(gebruiker, CancellationToken.None).Warm) { warm++; } else { koud++; }
            }

            module.HerberekeningKlaar(Bron.Index().Count, warm, koud, tijd.ElapsedMilliseconds, klok.GetUtcNow());
            Voorgeladen = true;
        }
        catch (Exception fout) when (fout is not OperationCanceledException)
        {
            log.LogWarning("Herberekening van de aanbevelingen mislukt ({Soort}).", fout.GetType().Name);
            module.HerberekeningMislukt();
        }
    }

    /// <summary>
    /// B03-039: vult na de start de bewaarde opname per gebruiker, zodat het eerste verzoek niet de hele bibliotheek
    /// leest. Licht werk met dezelfde pauzeregel als de herberekening; leest geen media, alleen de bibliotheekindex.
    /// </summary>
    private void Voorladen(Func<bool> mag)
    {
        var tijd = System.Diagnostics.Stopwatch.StartNew();
        Pauzes = 0;
        var aantal = 0;
        foreach (var gebruiker in Profielen.Alle())
        {
            WachtOpPlanner(mag);
            Bron.Opname(gebruiker, _stop);
            aantal++;
        }

        Voorgeladen = true;
        log.LogInformation("Aanbevelingen voorgeladen: {Aantal} gebruikers in {Ms} ms.", aantal, tijd.ElapsedMilliseconds);
    }

    /// <summary>
    /// B03-039: een lopende herberekening pauzeert tussen twee profielen zolang de planner geen licht werk toelaat
    /// (kijksessie, transcode, rust na kijken) en hervat daarna op dezelfde plek. Rekent op één thread.
    /// </summary>
    private void WachtOpPlanner(Func<bool> mag)
    {
        if (mag())
        {
            return;
        }

        Pauzes++;
        log.LogInformation("Herberekening van de aanbevelingen gepauzeerd door de planner.");
        while (!mag())
        {
            if (_stop.WaitHandle.WaitOne(PauzeStap))
            {
                _stop.ThrowIfCancellationRequested();
            }
        }

        log.LogInformation("Herberekening van de aanbevelingen hervat.");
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
        _stop = stoppingToken;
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
                // Een wachtende herberekening of voorlading vraagt de planner elke minuut opnieuw, niet pas over een uur.
                var wacht = module.Meta("rebuild_state") == "queued" || (!Voorgeladen && schakelaars.IsAan(RecommendationsModule.ModuleSlug));
                uur.CancelAfter(wacht ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1));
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
