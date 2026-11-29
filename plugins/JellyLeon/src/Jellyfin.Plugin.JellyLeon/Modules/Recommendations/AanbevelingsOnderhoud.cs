using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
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

    internal void Ronde()
    {
        var aan = schakelaars.IsAan(RecommendationsModule.ModuleSlug);
        if (aan)
        {
            module.Afstemmen(Bron.Index(), klok.GetUtcNow());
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
