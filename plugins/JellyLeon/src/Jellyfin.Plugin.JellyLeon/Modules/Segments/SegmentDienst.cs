using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Controller.Library;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>Serialiseert publicatie en herstel over de eigen SQLite en de publieke segmentmanager.</summary>
internal sealed class SegmentDienst(IServiceProvider diensten, SegmentsModule module, IModuleSwitches schakelaars, TimeProvider klok, ILogger<SegmentDienst> log)
    : BackgroundService
{
    private bool _volgt;
    // Per serie: items en cachebestanden van de laatste engine-run, en de paden zonder bruikbare kenmerken.
    private readonly Dictionary<Guid, (string Sleutel, string[] Ontbrekend)> _invoer = [];
    private bool _uitgesteld; // de planner hield de uitlijning tegen: eerder opnieuw proberen dan over een uur
    private readonly SemaphoreSlim _slot = new(1, 1);
    private readonly Channel<bool> _wakker = Channel.CreateBounded<bool>(1);
    private SegmentBibliotheek Bron => diensten.GetRequiredService<SegmentBibliotheek>();
    private SegmentPublicatie Publicatie => diensten.GetRequiredService<SegmentPublicatie>();

    /// <summary>Gets of de planner de uitlijning (<c>segments.align</c>, licht) nu toelaat; een kijksessie pauzeert haar.</summary>
    internal Func<bool> MagUitlijnen { get; init; } = () =>
        diensten.GetService<BatchPlanner>()?.Mag(PlannerRegels.Kosten("segments.align")) ?? true;

    /// <summary>Gets a value indicating whether niemand het slot van Publiceer en de synchronisatie vasthoudt (tests).</summary>
    internal bool SlotVrij => _slot.CurrentCount == 1;

    public async Task<JsonObject> Publiceer(Guid bib, Guid? serie, string modus, string? reden, bool voorbeeld, string? hash, string actor, CancellationToken stop)
    {
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (!schakelaars.IsAan(SegmentsModule.ModuleSlug))
            {
                throw Fouten.NietGevonden();
            }

            if (Bron.Mappen(bib).Length == 0)
            {
                throw Fouten.NietGevonden();
            }

            var versie = module.Versie;
            var items = module.Selectie(bib, serie);
            var bevestigd = SegmentsModule.Steekproef(items);
            var maken = 0;
            var wissen = 0;
            var wijzigingen = new List<object>();
            foreach (var item in items)
            {
                stop.ThrowIfCancellationRequested();
                var video = Bron.Video(item.ItemId);
                if (video is null)
                {
                    continue;
                }

                var doel = SegmentsModule.Doel(item, modus);
                if (doel.Length > 0 && !Bron.Past(video, item))
                {
                    throw Fouten.Conflict("realign_needed");
                }

                var verschil = await Publicatie.Vergelijk(video, doel).ConfigureAwait(false);
                maken += verschil.Maken.Count;
                wissen += verschil.Verwijderen.Count;
                wijzigingen.Add(new { item.ItemId, verschil.Maken, wissen = verschil.Verwijderen.Select(SegmentPublicatie.RijId).Order().ToArray() });
            }

            var actueel = SegmentGegevens.Hash(SegmentsModule.Schrijf(new { bib, serie, modus, reden, actor, versie, wijzigingen }));
            if (voorbeeld)
            {
                return new JsonObject { ["mode"] = modus, ["qc"] = new JsonObject { ["required"] = 3, ["confirmed"] = bevestigd },
                    ["would_create"] = maken, ["would_delete"] = wissen, ["preview_hash"] = actueel };
            }

            if (actueel != hash)
            {
                throw Fouten.Conflict("preview_changed");
            }

            module.LegPublicatieVast(bib, serie, modus, versie, reden, actor, klok.GetUtcNow());
            var aantallen = await Synchroniseer(stop).ConfigureAwait(false);
            _wakker.Writer.TryWrite(true);
            return new JsonObject { ["mode"] = modus, ["created"] = aantallen.Gemaakt, ["deleted"] = aantallen.Verwijderd };
        }
        finally
        {
            _slot.Release();
        }
    }

    internal void PlanControle() => _wakker.Writer.TryWrite(true);

    public async Task Uitzetten(CancellationToken stop)
    {
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (module.HeeftDatabase)
            {
                module.AllesIntrekken();
                await Synchroniseer(stop).ConfigureAwait(false);
            }

            schakelaars.Zet(SegmentsModule.ModuleSlug, false);
        }
        finally
        {
            _slot.Release();
        }
    }

    private async Task<(int Gemaakt, int Verwijderd)> Synchroniseer(CancellationToken stop)
    {
        var gemaakt = 0;
        var verwijderd = 0;
        foreach (var id in module.TeSynchroniseren())
        {
            stop.ThrowIfCancellationRequested();
            var doel = module.Gepubliceerd(id);
            if (Bron.Video(id) is { } video)
            {
                if (doel.Length > 0 && (module.Vind(id) is not { } item || !Bron.Past(video, item)))
                {
                    module.Verouder(id);
                    doel = [];
                }

                var verschil = await Publicatie.StemAf(video, doel).ConfigureAwait(false);
                gemaakt += verschil.Gemaakt;
                verwijderd += verschil.Verwijderd;
            }
            else if (doel.Length > 0)
            {
                module.Verouder(id);
                doel = [];
            }

            module.Afgestemd(id, doel);
        }

        return (gemaakt, verwijderd);
    }

    internal async Task Controleer(CancellationToken stop)
    {
        var teDetecteren = new List<Guid>();
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (!schakelaars.IsAan(SegmentsModule.ModuleSlug))
            {
                if (_volgt)
                {
                    Bron.LaatLos(Gewijzigd);
                    _volgt = false;
                }

                if (module.HeeftDatabase)
                {
                    module.AllesIntrekken();
                    await Synchroniseer(stop).ConfigureAwait(false);
                }

                return;
            }

            if (!_volgt)
            {
                Bron.Volg(Gewijzigd);
                _volgt = true;
            }

            var verdwenen = new HashSet<Guid>();
            foreach (var oud in module.Selectie())
            {
                stop.ThrowIfCancellationRequested();
                if (Bron.Video(oud.ItemId) is null)
                {
                    verdwenen.Add(oud.ItemId);
                }
            }

            module.VerwerkWezen(verdwenen, klok.GetUtcNow());
            foreach (var bib in module.Bibliotheken().Where(module.BibliotheekAan))
            {
                var mappen = Bron.Mappen(bib);
                if (SegmentBibliotheek.Mount(mappen) != MountCheck.Uitkomst.AlleenLezen)
                {
                    continue;
                }

                foreach (var video in Bron.Videos(bib))
                {
                    stop.ThrowIfCancellationRequested();
                    if (SegmentBibliotheek.TeLezen(video, bib, module) && Bron.Lees(video, bib) is { } item)
                    {
                        module.BewaarAnalyse(item);
                    }
                }

                teDetecteren.Add(bib);
            }

            await Synchroniseer(stop).ConfigureAwait(false);
        }
        finally
        {
            _slot.Release();
        }

        // De uitlijning draait buiten het slot (Publiceer wacht dus niet op haar) en alleen als de planner het toelaat.
        if (Detecteer(teDetecteren, stop) > 0)
        {
            await _slot.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                if (schakelaars.IsAan(SegmentsModule.ModuleSlug))
                {
                    await Synchroniseer(stop).ConfigureAwait(false);
                }
            }
            finally
            {
                _slot.Release();
            }
        }
    }

    /// <summary>
    /// Audio-engine per serie (B03-072): de kenmerken komen uit de featurecache (afnemer F6); ontbreken ze, dan vraagt
    /// <see cref="Bestandskenmerken"/> een bestandspas aan bij de planner. De engine draait opnieuw zodra een item of een
    /// cachebestand van de serie verandert. Per serie vraagt ze de planner om toestemming (<c>segments.align</c>, licht), zodat
    /// een kijksessie haar tussen twee series stilzet. Een fout in één serie slaat alleen die serie over. Films hebben geen
    /// partners: hun intro- en aftitelingwerk volgt in S-G2-44.
    /// </summary>
    /// <returns>Het aantal items met een gewijzigde detectie.</returns>
    internal int Detecteer(IReadOnlyList<Guid> bibliotheken, CancellationToken stop)
    {
        var kenmerken = diensten.GetRequiredService<Bestandskenmerken>();
        var gewijzigd = 0;
        _uitgesteld = false;
        foreach (var bib in bibliotheken)
        {
            foreach (var serie in module.Selectie(bib).Where(i => i.Serie.HasValue && !i.Wees).GroupBy(i => i.Serie!.Value))
            {
                stop.ThrowIfCancellationRequested();
                if (!schakelaars.IsAan(SegmentsModule.ModuleSlug))
                {
                    return gewijzigd;
                }

                if (!MagUitlijnen())
                {
                    _uitgesteld = true;
                    return gewijzigd;
                }

                try
                {
                    gewijzigd += DetecteerSerie(kenmerken, serie.Key, serie.OrderBy(i => i.ItemId).ToList(), stop);
                }
                catch (Exception fout) when (fout is not OperationCanceledException)
                {
                    log.LogWarning("Uitlijning van een serie overgeslagen ({Soort}).", fout.GetType().Name);
                }
            }
        }

        return gewijzigd;
    }

    private int DetecteerSerie(Bestandskenmerken kenmerken, Guid serie, List<SegmentItem> items, CancellationToken stop)
    {
        var paden = new List<(SegmentItem Item, string Pad)>();
        var vingerafdruk = new StringBuilder();
        foreach (var item in items)
        {
            if (Bron.Video(item.ItemId) is not { } video || !Bron.Past(video, item) || SegmentBibliotheek.Pad(video) is not { } pad)
            {
                continue;
            }

            // Alleen metadata: een ongewijzigde serie leest en parst geen enkel cachebestand opnieuw.
            var cache = kenmerken.Cachebestand(pad);
            paden.Add((item, pad));
            vingerafdruk.Append(item.ItemId).Append(':').Append(item.Mtime).Append(':')
                .Append(cache.Exists ? cache.Length + ":" + cache.LastWriteTimeUtc.Ticks : "-").Append('\n');
        }

        var sleutel = SegmentGegevens.Hash(vingerafdruk.ToString());
        if (paden.Count < 2)
        {
            return 0;
        }

        if (_invoer.TryGetValue(serie, out var vorig) && vorig.Sleutel == sleutel)
        {
            // Niets veranderd: alleen een ontbrekende of mislukte bestandspas opnieuw aanvragen.
            foreach (var pad in vorig.Ontbrekend)
            {
                kenmerken.Vraag(pad, "F6");
            }

            return 0;
        }

        var invoer = new List<AudioAflevering>();
        var ontbrekend = new List<string>();
        foreach (var (item, pad) in paden)
        {
            stop.ThrowIfCancellationRequested();
            if (kenmerken.Vraag(pad, "F6").Kenmerken is { } k &&
                AudioInvoer.Lees(item.ItemId, item.Seizoen ?? 0, item.Aflevering ?? 0, item.Duur / (double)TimeSpan.TicksPerSecond, k) is { } aflevering)
            {
                invoer.Add(aflevering);
            }
            else
            {
                ontbrekend.Add(pad);
            }
        }

        var gewijzigd = 0;
        if (invoer.Count >= 2)
        {
            var gevonden = AudioDetectie.Detecteer(invoer).ToLookup(s => s.Id);
            foreach (var aflevering in invoer)
            {
                var duur = (long)Math.Round(aflevering.Duur * TimeSpan.TicksPerSecond);
                gewijzigd += module.BewaarDetectie(aflevering.Id, gevonden[aflevering.Id]
                    .Select(s => new Tijdvak(s.Type, Math.Clamp((long)Math.Round(s.Van * TimeSpan.TicksPerSecond), 0, duur),
                        Math.Clamp((long)Math.Round(s.Tot * TimeSpan.TicksPerSecond), 0, duur), "detected", s.Zekerheid))
                    .Where(t => t.Start < t.Einde).ToArray()) ? 1 : 0;
            }
        }

        _invoer[serie] = (sleutel, ontbrekend.ToArray());
        return gewijzigd;
    }

    internal JsonObject Status()
    {
        var mount = MountCheck.Uitkomst.Onbekend;
        var libs = new JsonArray();
        var standen = new List<MountCheck.Uitkomst>();
        foreach (var bib in module.Bibliotheken())
        {
            var beoordeeld = SegmentBibliotheek.Mount(Bron.Mappen(bib));
            if (module.BibliotheekAan(bib))
            {
                standen.Add(beoordeeld);
            }

            libs.Add(new JsonObject { ["id"] = bib, ["publication"] = module.Modus(bib, null), ["mount"] = beoordeeld.ToString() });
        }

        if (standen.Count > 0)
        {
            mount = standen.Contains(MountCheck.Uitkomst.Schrijfbaar) ? MountCheck.Uitkomst.Schrijfbaar :
                standen.All(v => v == MountCheck.Uitkomst.AlleenLezen) ? MountCheck.Uitkomst.AlleenLezen : MountCheck.Uitkomst.Onbekend;
        }

        return new JsonObject
        {
            ["provider"] = new JsonObject { ["name"] = SegmentProvider.VasteNaam, ["registered"] = diensten.GetServices<IMediaSegmentProvider>().OfType<SegmentProvider>().Count() == 1 },
            ["libraries"] = libs, ["mount"] = new JsonObject { ["read_only"] = mount == MountCheck.Uitkomst.AlleenLezen },
            ["health"] = mount == MountCheck.Uitkomst.Schrijfbaar ? "down" : module.Bevroren ? "degraded" :
                mount == MountCheck.Uitkomst.AlleenLezen ? "healthy" : "unknown",
            ["reason"] = mount == MountCheck.Uitkomst.Schrijfbaar ? "media_mount_writable" : module.Bevroren ? "orphans_frozen" :
                mount == MountCheck.Uitkomst.Onbekend ? "media_mount_unknown" : "ok",
            ["orphans"] = module.Wezen(null),
            ["budget"] = diensten.GetRequiredService<BatchPlanner>().Status(),
            ["mediaguard"] = new JsonObject { ["state"] = diensten.GetRequiredService<MediaGuardClient>().Beeld.Status switch
                {
                    MgStatus.Ok => "ok", MgStatus.Geweigerd => "wrong_role", MgStatus.Onbereikbaar => "unreachable", _ => "unknown",
                } },
            ["local_ai"] = new JsonObject { ["stt"] = "off", ["embedding"] = "off" },
        };
    }

    private void Gewijzigd(object? afzender, ItemChangeEventArgs gegevens) => _wakker.Writer.TryWrite(true);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (_volgt)
        {
            Bron.LaatLos(Gewijzigd);
            _volgt = false;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Controleer(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Segmentcontrole wordt herhaald ({Soort}).", fout.GetType().Name);
            }

            using var uur = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            uur.CancelAfter(_uitgesteld ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1));
            try
            {
                await _wakker.Reader.ReadAsync(uur.Token).ConfigureAwait(false);
                // Bundel een bibliotheekscan tot één herlezing.
                await Task.Delay(TimeSpan.FromSeconds(2), klok, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // De periodieke mountcontrole is aan de beurt.
            }
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _slot.Dispose();
        _wakker.Writer.TryComplete();
    }
}
