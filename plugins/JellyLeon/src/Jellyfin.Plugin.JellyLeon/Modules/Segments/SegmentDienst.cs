using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Beeld;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;
using Jellyfin.Database.Implementations.Enums;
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
    // Per serie (films per item): items en cachebestanden van de laatste engine-run, en de paden zonder bruikbare kenmerken.
    private readonly Dictionary<Guid, (string Sleutel, (string Pad, double? Van)[] Ontbrekend)> _invoer = [];
    private bool _uitgesteld; // de planner hield de uitlijning tegen: eerder opnieuw proberen dan over een uur
    private bool _mgVolgt;
    // Per bibliotheek (alleen in het geheugen): de achterstand (bestanden zonder bruikbare kenmerken) en de laatste run.
    private readonly ConcurrentDictionary<Guid, int> _achterstand = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _laatsteRun = new();
    private readonly Dictionary<Guid, (int Geanalyseerd, double Duur)> _runs = [];
    // Sleutels van door MediaGuard vervangen bestanden (recovery.committed), nog te verwerken.
    private readonly ConcurrentQueue<string> _vervangen = new();
    private readonly SemaphoreSlim _slot = new(1, 1);
    private readonly Channel<bool> _wakker = Channel.CreateBounded<bool>(1);
    private SegmentBibliotheek Bron => diensten.GetRequiredService<SegmentBibliotheek>();
    private SegmentPublicatie Publicatie => diensten.GetRequiredService<SegmentPublicatie>();

    /// <summary>Gets of de planner de uitlijning (<c>segments.align</c>, licht) nu toelaat; een kijksessie pauzeert haar.</summary>
    internal Func<bool> MagUitlijnen { get; set; } = () =>
        diensten.GetService<BatchPlanner>() is not { } planner || (planner.Mag("segments.align") && planner.Mag("segments.classify"));

    /// <summary>
    /// De audio-invoer van één item uit de featurecache (afnemer F6) voor de referentie-audio-uitlijning, of null: geen bestand,
    /// ander bestand dan de analyse, of nog geen cache (dan vraagt <see cref="Bestandskenmerken"/> de bestandspas aan bij de planner).
    /// </summary>
    internal Func<SegmentItem, AudioAflevering?> Audio { get; set; } = item => AudioUitCache(diensten, item);

    /// <summary>De audio-invoer voor de doorgifte, of null als de planner nu geen uitlijning toelaat (kijksessie, CPU-begrenzing).</summary>
    internal Func<SegmentItem, AudioAflevering?>? AudioVoorDoorgifte => MagUitlijnen() ? Audio : null;

    private static AudioAflevering? AudioUitCache(IServiceProvider diensten, SegmentItem item) =>
        diensten.GetRequiredService<SegmentBibliotheek>() is var bron && bron.Video(item.ItemId) is { } video && bron.Past(video, item)
            && SegmentBibliotheek.Pad(video) is { } pad && diensten.GetRequiredService<Bestandskenmerken>().Vraag(pad, "F6").Kenmerken is { } k
            ? AudioInvoer.Lees(item.ItemId, item.Seizoen ?? 0, item.Aflevering ?? 0, item.Duur / (double)TimeSpan.TicksPerSecond, k)
            : null;

    /// <summary>De achterstand van een bibliotheek na de laatste volledige run, of null zolang die er niet is.</summary>
    internal int? Achterstand(Guid bib) => _achterstand.TryGetValue(bib, out var n) ? n : null;

    internal DateTimeOffset? LaatsteRun(Guid bib) => _laatsteRun.TryGetValue(bib, out var t) ? t : null;

    /// <summary>
    /// Schatting in dagen voor een achterstand: per bestand de gemeten gemiddelde duur van staart, vensters en (geschat) audio,
    /// binnen het nachtvenster. Null zolang er niets gemeten is (geen gok).
    /// </summary>
    internal double? SchattingDagen(int achterstand)
    {
        var planner = diensten.GetService<BatchPlanner>();
        var perBestand = new[] { BatchTaak.StaartJob, BatchTaak.BeeldJob, "segments.audio" }.Select(j => planner?.GemiddeldeDuur(j)).ToList();
        if (planner is null || perBestand.All(d => d is null))
        {
            return null;
        }

        var venster = PlannerVenster.Uit(schakelaars.Planner).Seconden;
        return Math.Round(achterstand * perBestand.Sum(d => d ?? 0) / Math.Max(3600, venster), 1);
    }

    /// <summary>Gets a value indicating whether niemand het slot van Publiceer en de synchronisatie vasthoudt (tests).</summary>
    internal bool SlotVrij => _slot.CurrentCount == 1;

    /// <summary>Gets or sets a value indicating whether de controlelus draait; zonder lus geeft route 10 503 <c>worker_unavailable</c>.</summary>
    internal bool Draait { get; set; }

    /// <summary>Het pauzewoord van route 11 bij een planner-reden.</summary>
    internal static string Pauzereden(string? reden) => reden switch
    {
        "actieve_sessie" or "marge_onbekend" or "marge_te_klein" or "software_transcode" => "live_session",
        "mediaguard_noodstop" => "emergency_stop",
        "mediaguard_gepauzeerd" => "mg_encoding",
        "mg_auth_missing" or "mediaguard_geweigerd" or "mediaguard_onbekend" or "mediaguard_onbereikbaar" => "mg_auth_missing",
        "media_schrijfbaar" or "media_onbekend" => "mount_writable",
        _ => "budget",
    };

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
                doel = item.Veilig(doel) ? doel : module.Gepubliceerd(item.ItemId); // regel 6: de vorige set blijft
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

    /// <summary>
    /// Gerichte publicatie na een correctie (route 2 en 3) onder de eigen provider-ID. De correctie zelf is dan al vastgelegd:
    /// een bezet slot of een fout bij het afstemmen laat het item op afstemmen=1 staan en de controle pakt het later op.
    /// </summary>
    internal async Task PubliceerItem(Guid id, CancellationToken stop)
    {
        if (!await _slot.WaitAsync(TimeSpan.FromSeconds(5), stop).ConfigureAwait(false))
        {
            PlanControle();
            return;
        }

        try
        {
            await Synchroniseer(stop, id).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is not OperationCanceledException)
        {
            log.LogWarning("Gerichte segmentpublicatie uitgesteld: {Soort}", fout.GetType().Name);
            PlanControle();
        }
        finally
        {
            _slot.Release();
        }
    }

    private async Task<(int Gemaakt, int Verwijderd)> Synchroniseer(CancellationToken stop, Guid? alleen = null)
    {
        var gemaakt = 0;
        var verwijderd = 0;
        foreach (var id in module.TeSynchroniseren().Where(i => alleen is null || i == alleen))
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
        IReadOnlyList<SegmentsModule.Analysetaak> taken = [];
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

            if (!_mgVolgt && diensten.GetService<MediaGuardClient>() is { } mg)
            {
                mg.Vervangen += OpVervangen;
                _mgVolgt = true;
            }

            VerwerkVervangen(stop);
            module.RuimMeldingen(klok.GetUtcNow());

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

            taken = StartTaken(teDetecteren);
            await Synchroniseer(stop).ConfigureAwait(false);
        }
        finally
        {
            _slot.Release();
        }

        // De uitlijning draait buiten het slot (Publiceer wacht dus niet op haar) en alleen als de planner het toelaat.
        var aantal = Detecteer(teDetecteren, stop);
        RondTakenAf(taken);
        if (aantal > 0)
        {
            await _slot.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                if (schakelaars.IsAan(SegmentsModule.ModuleSlug))
                {
                    await Synchroniseer(stop).ConfigureAwait(false);
                    MeldRuns();
                }
            }
            finally
            {
                _slot.Release();
            }
        }
    }

    /// <summary>
    /// Routes 10 en 11: neemt de wachtende taken. <c>rederive</c> vergeet de invoersleutel van de geraakte groepen, zodat de detectie
    /// opnieuw rekent; menselijke vakken raakt de detectie nooit (BewaarDetectie vervangt alleen <c>detected</c>). Een taak in een
    /// bibliotheek die deze ronde niet gelezen wordt, pauzeert (mount) of faalt (publicatie uit).
    /// </summary>
    private List<SegmentsModule.Analysetaak> StartTaken(List<Guid> teDetecteren)
    {
        var lopend = new List<SegmentsModule.Analysetaak>();
        foreach (var taak in module.StartTaken())
        {
            var bib = taak.Bereik.Bibliotheek;
            if (!teDetecteren.Contains(bib))
            {
                if (module.BibliotheekAan(bib))
                {
                    module.RondTaakAf(taak.Id, "paused", "mount_writable");
                }
                else
                {
                    module.RondTaakAf(taak.Id, "failed", null, ["library_disabled"]);
                }

                continue;
            }

            if (taak.Modus == "rederive")
            {
                foreach (var item in module.InBereik(taak.Bereik))
                {
                    _invoer.Remove(item.Serie ?? item.ItemId);
                }
            }

            lopend.Add(taak);
        }

        return lopend;
    }

    /// <summary>Na de detectie: uitgesteld door de planner = gepauzeerd met reden; anders klaar, en na <c>rederive</c> een kalibratiepoging per bibliotheek.</summary>
    private void RondTakenAf(IReadOnlyList<SegmentsModule.Analysetaak> taken)
    {
        var reden = _uitgesteld ? Pauzereden(diensten.GetService<BatchPlanner>() is { } p ? p.Reden("segments.align") ?? p.Reden("segments.classify") : null) : null;
        foreach (var taak in taken)
        {
            module.RondTaakAf(taak.Id, reden is null ? "done" : "paused", reden);
        }

        foreach (var bib in reden is null ? taken.Where(t => t.Modus == "rederive").Select(t => t.Bereik.Bibliotheek).Distinct() : [])
        {
            var uitkomst = module.Kalibreer(bib, klok.GetUtcNow());
            log.LogInformation("Segmentkalibratie: {Reden} (versie {Versie}, holdout n={N}).", uitkomst.Reden, uitkomst.Versie, uitkomst.HoldoutN);
        }
    }

    /// <summary>
    /// Een door MediaGuard vervangen bestand (recovery.committed): de items met datzelfde bestand moeten opnieuw uitgelijnd
    /// worden; hun gepubliceerde set wordt ingetrokken. Alleen sleutels vergelijken; het pad blijft in de bibliotheek.
    /// </summary>
    internal void VerwerkVervangen(CancellationToken stop)
    {
        var sleutels = new HashSet<string>(StringComparer.Ordinal);
        while (_vervangen.TryDequeue(out var sleutel))
        {
            sleutels.Add(sleutel);
        }

        if (sleutels.Count == 0)
        {
            return;
        }

        foreach (var item in module.Selectie().Where(i => !i.Wees))
        {
            stop.ThrowIfCancellationRequested();
            if (Bron.Video(item.ItemId) is { } video && SegmentBibliotheek.Pad(video) is { } pad && sleutels.Contains(MediaGuardClient.BestandSleutel(pad)))
            {
                module.Verouder(item.ItemId);
            }
        }
    }

    internal void OpVervangen(string sleutel)
    {
        _vervangen.Enqueue(sleutel);
        _wakker.Writer.TryWrite(true);
    }

    /// <summary>F6.5.5: één event per bibliotheek waarin deze run iets veranderde, alleen aantallen.</summary>
    private void MeldRuns()
    {
        foreach (var (bib, run) in _runs)
        {
            var items = module.Selectie(bib).Where(i => !i.Wees).ToList();
            var gepubliceerd = items.SelectMany(i => module.Gepubliceerd(i.ItemId)).ToList();
            int Aantal(MediaSegmentType type) => gepubliceerd.Count(t => t.Type == type);
            module.Meld(SegmentsModule.AnalyseKlaarEvent, "media_library", module.Opaak("library", bib), new JsonObject
            {
                ["scope"] = "library",
                ["items_analyzed"] = run.Geanalyseerd,
                ["published"] = new JsonObject
                {
                    ["intro"] = Aantal(MediaSegmentType.Intro), ["outro"] = Aantal(MediaSegmentType.Outro),
                    ["recap"] = Aantal(MediaSegmentType.Recap), ["preview"] = Aantal(MediaSegmentType.Preview),
                },
                ["review_needed"] = items.Count(i => SegmentsModule.Redenen(i).Any()),
                ["postcredit_guards_applied"] = items.Count(i => i.Beschermd is { Length: > 0 }),
                ["duration_s"] = (long)Math.Round(run.Duur),
                ["backlog"] = Achterstand(bib) ?? 0,
            });
        }

        _runs.Clear();
    }

    /// <summary>
    /// Detectie per serie (films per item): de audio-engine (B03-072) en de beeldpas met aftiteling en post-credit-bescherming
    /// (B03-073). De kenmerken komen uit de featurecache (afnemer F6); ontbreken ze, dan vraagt <see cref="Bestandskenmerken"/>
    /// een bestandspas of beeldpas aan bij de planner. De engine draait opnieuw zodra een item of een cachebestand van de groep
    /// verandert. Per groep vraagt ze de planner om toestemming (<c>segments.align</c>, licht), zodat een kijksessie haar
    /// tussen twee groepen stilzet. Een fout in één groep slaat alleen die groep over.
    /// </summary>
    /// <returns>Het aantal items met een gewijzigde detectie.</returns>
    internal int Detecteer(IReadOnlyList<Guid> bibliotheken, CancellationToken stop)
    {
        var kenmerken = diensten.GetRequiredService<Bestandskenmerken>();
        var gewijzigd = 0;
        _uitgesteld = false;
        _runs.Clear();
        foreach (var bib in bibliotheken)
        {
            var klok0 = Stopwatch.GetTimestamp();
            var groepen = module.Selectie(bib).Where(i => !i.Wees).GroupBy(i => i.Serie ?? i.ItemId).ToList();
            var inBib = 0;
            foreach (var groep in groepen)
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
                    inBib += DetecteerGroep(kenmerken, groep.Key, groep.OrderBy(i => i.ItemId).ToList(), stop);
                }
                catch (Exception fout) when (fout is not OperationCanceledException)
                {
                    log.LogWarning("Uitlijning van een serie of film overgeslagen ({Soort}).", fout.GetType().Name);
                }
            }

            // Alleen na een volledige ronde over de bibliotheek (een pauze laat het vorige getal staan).
            _achterstand[bib] = groepen.SelectMany(g => _invoer.TryGetValue(g.Key, out var i) ? i.Ontbrekend.Select(o => o.Pad) : [])
                .Distinct(StringComparer.Ordinal).Count();
            _laatsteRun[bib] = klok.GetUtcNow();
            if (inBib > 0)
            {
                _runs[bib] = (inBib, Stopwatch.GetElapsedTime(klok0).TotalSeconds);
            }

            gewijzigd += inBib;
        }

        return gewijzigd;
    }

    private static long Ticks(double seconden) => (long)Math.Round(seconden * TimeSpan.TicksPerSecond);

    private static readonly string[] Talen = ["nl", "en", "ja", "de", "fr"];

    /// <summary>Externe SRT-bestanden naast de video (<c>naam.srt</c>, <c>naam.&lt;taal&gt;.srt</c>); alleen vaste namen, geen mapdoorloop.</summary>
    private static IEnumerable<CueSpoor> ExterneSporen(string videopad, double duur)
    {
        var stam = Path.Combine(Path.GetDirectoryName(videopad) ?? string.Empty, Path.GetFileNameWithoutExtension(videopad));
        foreach (var taal in new string?[] { null }.Concat(Talen))
        {
            if (CueSignalen.LeesExtern(taal is null ? stam + ".srt" : stam + "." + taal + ".srt", taal, duur) is { } spoor)
            {
                yield return spoor;
            }
        }
    }

    private int DetecteerGroep(Bestandskenmerken kenmerken, Guid groep, List<SegmentItem> items, CancellationToken stop)
    {
        var paden = new List<(SegmentItem Item, string Pad, double Duur, double Van)>();
        var vingerafdruk = new StringBuilder();
        foreach (var item in items)
        {
            if (Bron.Video(item.ItemId) is not { } video || !Bron.Past(video, item) || SegmentBibliotheek.Pad(video) is not { } pad)
            {
                continue;
            }

            // Alleen metadata: een ongewijzigde groep leest en parst geen enkel cachebestand opnieuw.
            var duur = item.Duur / (double)TimeSpan.TicksPerSecond;
            paden.Add((item, pad, duur, Aftiteling.Staart(duur, !item.Serie.HasValue)));
            vingerafdruk.Append(item.ItemId).Append(':').Append(item.Mtime);
            foreach (var cache in new[] { kenmerken.Cachebestand(pad), kenmerken.Beeldbestand(pad) })
            {
                vingerafdruk.Append(':').Append(cache.Exists ? cache.Length + ":" + cache.LastWriteTimeUtc.Ticks : "-");
            }

            vingerafdruk.Append('\n');
        }

        var sleutel = SegmentGegevens.Hash(vingerafdruk.ToString());
        if (paden.Count == 0)
        {
            return 0;
        }

        if (_invoer.TryGetValue(groep, out var vorig) && vorig.Sleutel == sleutel)
        {
            // Niets veranderd: alleen een ontbrekende of mislukte pas opnieuw aanvragen.
            foreach (var (pad, van) in vorig.Ontbrekend)
            {
                if (van is double v)
                {
                    kenmerken.VraagBeeld(pad, v);
                }
                else
                {
                    kenmerken.Vraag(pad, "F6");
                }
            }

            return 0;
        }

        // Audio alleen met partners (series met minstens twee afleveringen); films en losse afleveringen alleen beeld.
        var invoer = new List<AudioAflevering>();
        var beeld = new Dictionary<Guid, Aftitelinguitkomst>();
        var ontbrekend = new List<(string Pad, double? Van)>();
        foreach (var (item, pad, duur, van) in paden)
        {
            stop.ThrowIfCancellationRequested();
            if (item.Serie.HasValue && paden.Count >= 2)
            {
                if (kenmerken.Vraag(pad, "F6").Kenmerken is { } k &&
                    AudioInvoer.Lees(item.ItemId, item.Seizoen ?? 0, item.Aflevering ?? 0, duur, k) is { } aflevering)
                {
                    invoer.Add(aflevering);
                }
                else
                {
                    ontbrekend.Add((pad, null));
                }
            }

            if (Beeldinvoer.Lees(kenmerken.VraagBeeld(pad, van)) is { } b)
            {
                beeld[item.ItemId] = Aftiteling.Detecteer(b, duur, eofGuard: schakelaars.OutroEofGuard);
            }
            else
            {
                ontbrekend.Add((pad, van));
            }
        }

        var cues = new Dictionary<Guid, CueAnalyse>();
        // Alleen items met een audio-invoer (serie met partners): geen extra bestandspas voor films of losse afleveringen.
        foreach (var (item, pad, duur, _) in paden.Where(p => invoer.Any(a => a.Id == p.Item.ItemId)))
        {
            var sporen = CueSignalen.Sporen(kenmerken.Vraag(pad, "F6").Kenmerken, duur).Concat(ExterneSporen(pad, duur)).ToList();
            if (CueSignalen.KiesBron(sporen, null) is { } bron)
            {
                cues[item.ItemId] = new CueAnalyse(bron, CueSignalen.Bewijs(bron, duur));
            }
        }

        var fusie = SegmentFusie.Fuseer(invoer.Count >= 2 ? AudioDetectie.Analyseer(invoer) : AudioUitkomst.Leeg, cues);
        var gevonden = fusie.Segmenten.ToLookup(s => s.Id);
        var familieIds = items[0].Serie is { } serie && invoer.Count >= 2
            ? module.BewaarFamilies(items[0].Bibliotheek, serie, [.. fusie.Families.Select(f => (f.Rol,
                f.Leden.Select(l => new FamilieLid(l.Id, Ticks(l.Van), Ticks(l.Tot))).ToArray()))])
            : [];
        var gewijzigd = 0;
        foreach (var (item, _, duur, _) in paden)
        {
            var heeftAudio = invoer.Count >= 2 && invoer.Any(a => a.Id == item.ItemId);
            if (!heeftAudio && !beeld.ContainsKey(item.ItemId))
            {
                continue;
            }

            var (vakken, beschermd) = Combineer(gevonden[item.ItemId], beeld.GetValueOrDefault(item.ItemId), duur);
            var fragmenten = fusie.Fragmenten.Where(f => f.Id == item.ItemId && f.Familie >= 0 && f.Familie < familieIds.Length && familieIds[f.Familie] is not null)
                .Select(f => new Fragment(Ticks(f.Van), Math.Min(Ticks(f.Tot), item.Duur), familieIds[f.Familie]!))
                .Where(f => f.Start < f.Einde).ToArray();
            gewijzigd += module.BewaarDetectie(item.ItemId, vakken, beschermd, fragmenten) ? 1 : 0;
        }

        _invoer[groep] = (sleutel, ontbrekend.ToArray());
        return gewijzigd;
    }

    /// <summary>
    /// Voegt audio en beeld samen (F6.3.4): Outro's komen alleen uit het beeld; een audiovak dat een Outro raakt of (behalve
    /// een Preview) een beschermd interval, vervalt; lengtegrenzen per type (regel 6); grenzen naar binnen op 10 ms (regel 7).
    /// </summary>
    internal static (Tijdvak[] Vakken, long[][] Beschermd) Combineer(IEnumerable<AudioSegment> audio, Aftitelinguitkomst? beeld, double duur)
    {
        static long Tik(double s, bool omhoog) => (omhoog ? (long)Math.Ceiling(Math.Round(s * 100, 6)) : (long)Math.Floor(Math.Round(s * 100, 6)))
            * (TimeSpan.TicksPerSecond / 100);
        var outros = beeld?.Outros ?? [];
        var beschermd = beeld?.Beschermd ?? [];
        static bool Raakt(double a0, double a1, (double Van, double Tot) b) => Math.Min(a1, b.Tot) > Math.Max(a0, b.Van);
        var vakken = audio.Where(s => !outros.Any(o => Raakt(s.Van, s.Tot, o)) &&
                (s.Type == MediaSegmentType.Preview || !beschermd.Any(b => Raakt(s.Van, s.Tot, b))))
            .Select(s => new Tijdvak(s.Type, Tik(Math.Max(0, s.Van), true), Tik(Math.Min(duur, s.Tot), false), "detected", s.Zekerheid))
            .Concat(outros.Select(o => new Tijdvak(MediaSegmentType.Outro, Tik(o.Van, true), Tik(o.Tot, false), "detected", .9)))
            .Where(t => t.Start < t.Einde && t.Einde <= (long)Math.Round(duur * TimeSpan.TicksPerSecond)
                && t.Einde - t.Start >= (t.Type switch { MediaSegmentType.Outro => 10, MediaSegmentType.Preview => 3, _ => 5 }) * TimeSpan.TicksPerSecond
                && t.Einde - t.Start <= (t.Type switch { MediaSegmentType.Intro => 180, MediaSegmentType.Recap => 300, _ => 86400 }) * TimeSpan.TicksPerSecond)
            .OrderBy(t => t.Start).ToList();
        // Overlap tussen audiovakken onderling bestond al niet (de engine kiest per aflevering); voor de zekerheid de eerste wint.
        var zonderOverlap = new List<Tijdvak>();
        foreach (var vak in vakken.Where(vak => zonderOverlap.Count == 0 || vak.Start >= zonderOverlap[^1].Einde))
        {
            zonderOverlap.Add(vak);
        }

        return (zonderOverlap.ToArray(), beschermd.Select(b => new[] { Tik(b.Van, false), Math.Min(Tik(b.Tot, true), (long)Math.Round(duur * TimeSpan.TicksPerSecond)) })
            .Where(b => b[0] < b[1]).ToArray());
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

        var planner = diensten.GetRequiredService<BatchPlanner>();
        var mgStatus = diensten.GetRequiredService<MediaGuardClient>().Beeld.Status;
        var providers = diensten.GetServices<IMediaSegmentProvider>().OfType<SegmentProvider>().Count();
        var actief = module.Bibliotheken().Where(module.BibliotheekAan).Select(Achterstand).ToList();
        int? achterstand = actief.Count > 0 && actief.All(a => a.HasValue) ? actief.Sum() : null;
        var (health, reden) = Gezondheid(mount, providers, module.Bevroren, mgStatus, planner.OpDeNas);
        return new JsonObject
        {
            ["provider"] = new JsonObject { ["name"] = SegmentProvider.VasteNaam, ["registered"] = providers == 1 },
            ["libraries"] = libs, ["mount"] = new JsonObject { ["read_only"] = mount == MountCheck.Uitkomst.AlleenLezen },
            ["health"] = health,
            ["reason"] = reden,
            ["orphans"] = module.Wezen(null),
            ["budget"] = planner.Status(),
            ["pause_reason"] = planner.Reden(BatchTaak.StaartJob),
            ["backlog"] = new JsonObject { ["items"] = achterstand, ["estimate_days"] = achterstand is int n ? SchattingDagen(n) : null, ["soort"] = "schatting" },
            ["mediaguard"] = new JsonObject { ["state"] = mgStatus switch { MgStatus.Ok => "ok", MgStatus.Geweigerd => "wrong_role", _ => "unknown" } },
            ["local_ai"] = new JsonObject { ["stt"] = "off", ["embedding"] = "off" },
        };
    }

    /// <summary>F6.5.6: de ernstigste reden wint; MediaGuard onbekend telt alleen op de NAS (daar is ze verplicht).</summary>
    internal static (string Health, string Reden) Gezondheid(MountCheck.Uitkomst mount, int providers, bool bevroren, MgStatus mg, bool opDeNas) =>
        mount == MountCheck.Uitkomst.Schrijfbaar ? ("down", "media_mount_writable") :
        providers == 0 ? ("down", "provider_not_registered") :
        providers > 1 ? ("down", "multiple_providers_active") :
        bevroren ? ("degraded", "orphans_frozen") :
        mg == MgStatus.Geweigerd ? ("degraded", "mg_key_wrong_role") :
        mount == MountCheck.Uitkomst.Onbekend ? ("unknown", "media_mount_unknown") :
        mg == MgStatus.Onbereikbaar || (mg != MgStatus.Ok && opDeNas) ? ("unknown", "mediaguard_unknown") :
        ("healthy", "ok");

    private void Gewijzigd(object? afzender, ItemChangeEventArgs gegevens) => _wakker.Writer.TryWrite(true);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (_volgt)
        {
            Bron.LaatLos(Gewijzigd);
            _volgt = false;
        }

        if (_mgVolgt && diensten.GetService<MediaGuardClient>() is { } mg)
        {
            mg.Vervangen -= OpVervangen;
            _mgVolgt = false;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Draait = true;
        try
        {
            await Lus(stoppingToken).ConfigureAwait(false);
        }
        finally
        {
            Draait = false;
        }
    }

    private async Task Lus(CancellationToken stoppingToken)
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
