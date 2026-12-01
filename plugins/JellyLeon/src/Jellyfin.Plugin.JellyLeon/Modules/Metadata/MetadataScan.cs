using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Metadata;

/// <summary>
/// Vertraagde achtergrondscan van module Metadata (B03-006): na ItemAdded/ItemUpdated wacht de scan <see cref="Vertraging"/>
/// (een verversing van de server is dan klaar) en vraagt dan de ene planner van golf 1 (jobtype <c>metadata.scan</c>, licht);
/// mag het niet, dan blijft de wachtrij staan voor een volgende ronde. Eén keer per dag een volledige ronde. Leest alleen.
/// </summary>
internal sealed class MetadataScan(IServiceProvider diensten, MetadataModule module, IModuleSwitches schakelaars, TimeProvider klok,
    ILogger<MetadataScan> log) : BackgroundService
{
    public const string JobType = "metadata.scan";
    private const int MaxWachtrij = 10_000;
    private readonly ConcurrentDictionary<Guid, byte> _wachtrij = new();
    private readonly Channel<bool> _wakker = Channel.CreateBounded<bool>(1);
    private DateTimeOffset? _laatsteVolledig;
    private bool _volledigNodig = true;

    private MetadataBibliotheek Bron => diensten.GetRequiredService<MetadataBibliotheek>();

    /// <summary>Gets of sets de wachttijd na een bibliotheeksignaal.</summary>
    internal TimeSpan Vertraging { get; set; } = TimeSpan.FromMinutes(10);

    internal int Wachtend => _wachtrij.Count;

    internal void Volg() => Bron.Volg(Gewijzigd);

    internal void LaatLos() => Bron.LaatLos(Gewijzigd);

    private void Gewijzigd(object? afzender, ItemChangeEventArgs e)
    {
        if (!schakelaars.IsAan(MetadataModule.ModuleSlug) || MetadataBibliotheek.ItemVan(e) is not { } id)
        {
            return;
        }

        if (_wachtrij.Count < MaxWachtrij)
        {
            _wachtrij.TryAdd(id, 0);
        }
        else
        {
            _volledigNodig = true; // overloop: de volgende ronde leest alles
        }

        _wakker.Writer.TryWrite(true);
    }

    private bool MagNu()
    {
        try
        {
            return diensten.GetService<BatchPlanner>()?.Mag(JobType) ?? true;
        }
        catch (Exception fout) when (fout is InvalidOperationException or System.IO.IOException)
        {
            return false;
        }
    }

    internal void Ronde() => Ronde(MagNu);

    /// <summary>Eén ronde; <paramref name="mag"/> is de plannervraag, vóór elk item en elke pagina opnieuw. Geeft het aantal verwerkte items.</summary>
    internal int Ronde(Func<bool> mag)
    {
        if (!schakelaars.IsAan(MetadataModule.ModuleSlug))
        {
            _wachtrij.Clear();
            _volledigNodig = true;
            return 0;
        }

        var nu = klok.GetUtcNow();
        var verwerkt = 0;
        foreach (var id in _wachtrij.Keys)
        {
            if (!mag())
            {
                return verwerkt;
            }

            if (Bron.Lees(id) is { } w)
            {
                module.Neem(w, nu);
                verwerkt++;
            }

            _wachtrij.TryRemove(id, out _);
        }

        if (!_volledigNodig && _laatsteVolledig is { } laatst && nu - laatst < TimeSpan.FromDays(1))
        {
            return verwerkt;
        }

        for (var begin = 0; ; begin += MetadataBibliotheek.PaginaGrootte)
        {
            if (!mag())
            {
                return verwerkt; // volgende ronde begint opnieuw; Neem is idempotent
            }

            var pagina = Bron.Pagina(begin);
            foreach (var w in pagina)
            {
                module.Neem(w, nu);
                verwerkt++;
            }

            if (pagina.Count < MetadataBibliotheek.PaginaGrootte)
            {
                break;
            }
        }

        _laatsteVolledig = nu;
        _volledigNodig = false;
        return verwerkt;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var volgt = false;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var wachtrijOver = false;
                try
                {
                    if (!volgt)
                    {
                        Volg();
                        volgt = true;
                    }

                    Ronde();
                    wachtrijOver = !_wachtrij.IsEmpty || _volledigNodig;
                }
                catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
                {
                    log.LogWarning("Metadatascan wordt herhaald ({Soort}).", fout.GetType().Name);
                    wachtrijOver = true;
                }

                using var wacht = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                // Werk over (planner hield tegen): over een minuut opnieuw vragen; anders een uur of tot een signaal.
                wacht.CancelAfter(wachtrijOver && schakelaars.IsAan(MetadataModule.ModuleSlug) ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1));
                try
                {
                    await _wakker.Reader.ReadAsync(wacht.Token).ConfigureAwait(false);
                    await Task.Delay(Vertraging, klok, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    // Tijd voor een ronde zonder signaal.
                }
            }
        }
        finally
        {
            if (volgt)
            {
                LaatLos();
            }
        }
    }
}
