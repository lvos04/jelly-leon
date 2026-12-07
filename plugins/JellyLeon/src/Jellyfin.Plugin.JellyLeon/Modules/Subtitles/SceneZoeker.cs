using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// De scènezoeker van B03-008, serverdeel (S-G4-49, ADR-0052). Index: de tekst van bestaande ondertitelsporen met tijdcode
/// (ingebed uit de featurecache van de bestandspas S-G1-34, extern .srt alleen lezen), gebouwd in het serverproces als
/// licht werk (<see cref="Job"/>) en alleen als de ene planner het toelaat; een kijksessie pauzeert de bouw. De module
/// start nooit zelf een tool. Zoeken: elk item eerst door de rechten van Jellyfin voor de aangemelde gebruiker
/// (bibliotheek, ouderlijk toezicht); een verborgen item telt nergens mee, ook niet in aantallen.
/// </summary>
internal sealed class SceneZoeker(IServiceProvider diensten, SubtitlesModule module, IModuleSwitches schakelaars, ILibraryManager bibliotheek,
    IMediaSourceManager bronnen, IUserManager gebruikers, TimeProvider klok, ILogger<SceneZoeker> log) : BackgroundService
{
    /// <summary>Het jobtype van de indexbouw bij de planner (kostenklasse licht: leest de featurecache en kleine .srt-bestanden).</summary>
    public const string Job = "subtitle.scene_index";

    public const int MinZoek = 2;
    public const int MaxZoek = 200;
    public const int MaxZoekLimit = 50;
    public const int MaxCueLimit = 200;
    public const int TreffersPerItem = 20;

    /// <summary>Verhogen als de indexregels veranderen: dan wordt elk item opnieuw geïndexeerd.</summary>
    private const int Versie = 1;
    private const int Pagina = 128;

    /// <summary>Gets de poort van de planner; zonder planner geen indexbouw (fail-closed).</summary>
    internal Func<bool> Mag { get; init; } = () => diensten.GetService<BatchPlanner>() is { } planner && planner.Mag(Job);

    /// <summary>Eén ronde over alle video's. Stopt meteen (gepauzeerd) als de planner of de schakelaar het werk niet meer toelaat.</summary>
    public (int Geindexeerd, bool Gepauzeerd) Bouw(Func<bool> mag, CancellationToken stop)
    {
        var begin = klok.GetUtcNow();
        var kenmerken = diensten.GetRequiredService<Bestandskenmerken>();
        var geindexeerd = 0;
        foreach (var video in Videos())
        {
            stop.ThrowIfCancellationRequested();
            if (!schakelaars.IsAan(SubtitlesModule.ModuleSlug) || !mag())
            {
                return (geindexeerd, true);
            }

            try
            {
                geindexeerd += Indexeer(video, kenmerken, begin) ? 1 : 0;
            }
            catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Eén onleesbaar item houdt de rest niet tegen; het blijft buiten de index (geen verzonnen tekst).
                log.LogWarning("Scèneindex: item overgeslagen ({Soort}).", fout.GetType().Name);
            }
        }

        module.RuimScenesOp(begin);
        return (geindexeerd, false);
    }

    private bool Indexeer(Video video, Bestandskenmerken kenmerken, DateTimeOffset nu)
    {
        var duur = (video.RunTimeTicks ?? 0) / (double)TimeSpan.TicksPerSecond;
        if (string.IsNullOrEmpty(video.Path) || duur <= 0)
        {
            return false;
        }

        var stromen = bronnen.GetMediaStreams(new MediaStreamQuery { ItemId = video.Id, Type = MediaStreamType.Subtitle });
        // Eigen kopieën van F3 (gesynchroniseerd of machinevertaling) zijn geen bestaand ondertitelspoor.
        var externe = stromen.Where(s => s.IsExternal && !string.IsNullOrEmpty(s.Path) && !OndertitelInventaris.IsEigen(Path.GetFileName(s.Path))).ToList();
        var ingebed = stromen.Any(s => !s.IsExternal);
        var afdruk = Vingerafdruk(video, ingebed ? kenmerken.Cachebestand(video.Path) : null, externe);
        if (module.SceneVingerafdruk(video.Id) == afdruk)
        {
            module.RaakScene(video.Id, nu);
            return false;
        }

        var sporen = new List<CueSpoor>();
        if (ingebed)
        {
            var uitkomst = kenmerken.Vraag(video.Path, "F3");
            if (uitkomst.Stand != "beschikbaar")
            {
                return false; // de bestandspas is via de wachtrij van de planner aangevraagd; een volgende ronde indexeert
            }

            sporen.AddRange(CueSignalen.Sporen(uitkomst.Kenmerken, duur));
        }

        sporen.AddRange(externe.Select(s => CueSignalen.LeesExtern(s.Path, s.Language, duur)).OfType<CueSpoor>());
        var cues = sporen.SelectMany(s => s.Cues.Select(c => new SceneCue(s.Sleutel, s.Taal, Ms(c.Van), Ms(c.Tot), CueSignalen.ZonderEtiket(c.Tekst).Trim())))
            .Where(c => c.Tekst.Length > 0).ToList();
        module.BewaarScenes(video.Id, afdruk, cues, nu);
        return true;
    }

    private static long Ms(double seconden) => (long)Math.Round(seconden * 1000);

    private static string Vingerafdruk(Video video, FileInfo? cache, IEnumerable<MediaStream> externe)
    {
        static string Bestand(FileInfo f) => f.Exists ? string.Create(CultureInfo.InvariantCulture, $"{f.Length}:{f.LastWriteTimeUtc.Ticks}") : "-";
        var delen = new List<string>
        {
            Versie.ToString(CultureInfo.InvariantCulture), video.DateModified.Ticks.ToString(CultureInfo.InvariantCulture),
            (video.RunTimeTicks ?? 0).ToString(CultureInfo.InvariantCulture), cache is null ? "geen" : Bestand(cache),
        };
        delen.AddRange(externe.Select(s => s.Path + "|" + Bestand(new FileInfo(s.Path))).Order(StringComparer.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', delen))));
    }

    private IEnumerable<Video> Videos()
    {
        for (var begin = 0; ; begin += Pagina)
        {
            var pagina = bibliotheek.GetItemList(new InternalItemsQuery
            {
                Recursive = true,
                MediaTypes = [MediaType.Video],
                IsVirtualItem = false,
                StartIndex = begin,
                Limit = Pagina,
            });
            foreach (var item in pagina.OfType<Video>())
            {
                yield return item;
            }

            if (pagina.Count < Pagina)
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// <c>GET /media/v1/search</c>: items met de zoektekst in een ondertitelcue, alleen zichtbaar voor <paramref name="gebruiker"/>.
    /// Totaal, volgorde en pagina's worden pas na de rechtencontrole bepaald; de zoektekst komt niet terug in het antwoord, zodat een
    /// term die alleen in een verborgen item staat precies hetzelfde antwoord geeft als een term zonder treffer (EX36).
    /// </summary>
    public JsonObject Zoek(Guid gebruiker, string zoek, int start, int limit)
    {
        var norm = SubtitlesModule.Norm(zoek);
        var account = gebruikers.GetUserById(gebruiker);
        var zichtbaar = (account is null ? [] : module.SceneTreffers(norm))
            .Select(t => (Video: bibliotheek.GetItemById<Video>(t.Item, account), t.Treffers))
            .Where(t => t.Video is not null)
            .OrderBy(t => t.Video!.Name ?? string.Empty, StringComparer.Ordinal).ThenBy(t => t.Video!.Id)
            .ToList();
        var items = new JsonArray(zichtbaar.Skip(start).Take(limit).Select(t => (JsonNode)new JsonObject
        {
            ["item_id"] = t.Video!.Id,
            ["name"] = t.Video.Name ?? string.Empty,
            ["reason"] = "ondertiteltekst",
            ["hits_total"] = t.Treffers,
            ["hits"] = new JsonArray(module.SceneCues(t.Video.Id, norm, 0, TreffersPerItem).Select(c => (JsonNode)SubtitlesModule.Toon(c)).ToArray()),
        }).ToArray());
        return new JsonObject
        {
            ["source"] = "ondertitels",
            ["total"] = zichtbaar.Count,
            ["items"] = items,
            ["next_cursor"] = start + limit < zichtbaar.Count ? (start + limit).ToString(CultureInfo.InvariantCulture) : null,
        };
    }

    /// <summary><c>GET /media/v1/scenes</c>: de cues met tijdcode van één item; verborgen en onbekend geven dezelfde 404.</summary>
    public JsonObject Scenes(Guid gebruiker, Guid item, int start, int limit)
    {
        var account = gebruikers.GetUserById(gebruiker) ?? throw Fouten.NietGevonden();
        var video = bibliotheek.GetItemById<Video>(item, account) ?? throw Fouten.NietGevonden();
        var aantal = module.SceneAantal(item);
        var cues = aantal > 0 ? module.SceneCues(item, null, start, limit) : Array.Empty<SceneCue>();
        return new JsonObject
        {
            ["item_id"] = item,
            ["name"] = video.Name ?? string.Empty,
            ["state"] = aantal is null ? "nog_niet_geindexeerd" : aantal == 0 ? "geen_tekstspoor" : "geindexeerd",
            ["cues_total"] = aantal ?? 0,
            ["cues"] = new JsonArray(cues.Select(c => (JsonNode)SubtitlesModule.Toon(c)).ToArray()),
            ["next_cursor"] = start + limit < (aantal ?? 0) ? (start + limit).ToString(CultureInfo.InvariantCulture) : null,
        };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var gepauzeerd = true;
            try
            {
                if (schakelaars.IsAan(SubtitlesModule.ModuleSlug))
                {
                    gepauzeerd = Bouw(Mag, stoppingToken).Gepauzeerd;
                }
            }
            catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Scèneindex wordt later herhaald ({Soort}).", fout.GetType().Name);
            }

            try
            {
                // Gepauzeerd (kijksessie, geen rust): over vijf minuten opnieuw vragen; anders elk uur de wijzigingen.
                await Task.Delay(gepauzeerd ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1), klok, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
