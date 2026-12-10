using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// Onthouden spoorkeuzes bij een publicatie (F3.4.4, BG-21 <c>hold</c>). Jellyfin zet externe ondertitels vóór de sporen uit het
/// bestand (UG-GEM-21): een nieuw bestand in de metadatamap komt ná de externe ondertitels uit de mediamap en schuift elk spoor
/// vanaf die plek één index op. Een onthouden index op of na die plek zou daarna naar een ander spoor wijzen.
/// </summary>
internal static class SelectionGuard
{
    /// <summary>Het enige gebouwde beleid: niets schrijven in gebruikersgegevens; een verschuivende publicatie wacht op de beheerder.</summary>
    public const string Hold = "hold";

    /// <summary>Of een publicatie een onthouden keuze (audio- of ondertitelindex) naar een ander spoor zou laten wijzen.</summary>
    public static bool Schade(IEnumerable<int?> onthouden, int externInMediamap, int sporen) =>
        onthouden.Any(i => i is { } index && index >= externInMediamap && index < sporen);
}

/// <summary>Depubliceren van één machinevertaling (BL3: los te vervangen, zodat een mislukte depublicatie testbaar is).</summary>
internal interface IVertaalDepublicatie
{
    /// <summary>Haalt het gepubliceerde bestand weg; onwaar = niet verwijderd (incident).</summary>
    /// <param name="id">De vertaling.</param>
    /// <param name="reden">afgekeurd of verborgen.</param>
    /// <param name="stop">Annulering.</param>
    /// <returns>Of het bestand weg is.</returns>
    Task<bool> DepubliceerVertaling(string id, string reden, CancellationToken stop);
}

/// <summary>
/// Publicatie van gesynchroniseerde kopieën (B03-047, F3.4.2–F3.4.6) als extern spoor in de interne metadatamap van het item,
/// met de naam <c>&lt;videonaam&gt;.Gesynchroniseerd.&lt;taal&gt;.srt</c>. Nooit in een mediamap (<c>storage_blocked</c>), nooit
/// overschrijven, nooit standaardspoor; verwijderen alleen na controle van pad, markering en sha256 tegen een bewaarde revisie.
/// Gebruikersgegevens worden alleen gelezen.
/// </summary>
internal sealed class PublicatieDienst(IServiceProvider diensten, SubtitlesModule module, IModuleSwitches schakelaars, IMediaMappen media, TimeProvider klok,
    ILogger<PublicatieDienst> log) : BackgroundService, IVertaalDepublicatie
{
    public const string Markering = ".Gesynchroniseerd.";
    private const string Bevroren = "bevroren";
    private const string Incident = "incident";
    private const string Vervangen = "vervangen";
    private const string VervangenVrij = "vervangen_vrijgegeven";
    private readonly SemaphoreSlim _slot = new(1, 1);
    private readonly Channel<bool> _wakker = Channel.CreateBounded<bool>(1);
    private readonly ConcurrentQueue<string> _vervangen = new();
    private bool _mgVolgt;

    /// <summary>Gets de dienst van de draaiende plugin, voor <c>Plugin.OnUninstalling</c> (F3.4.6).</summary>
    internal static PublicatieDienst? Actief { get; private set; }

    private IPublicatieServer Server => diensten.GetRequiredService<IPublicatieServer>();

    private DateTimeOffset Nu => klok.GetUtcNow();

    /// <summary>De markering van een gepubliceerde machinevertaling (S-P5-106; <c>MarkerTitle</c> standaard, F3.7).</summary>
    public const string MachineMarkering = ".Machinevertaling.";

    internal static string Naam(string videoNaam, string taal, bool machine = false) => videoNaam + (machine ? MachineMarkering : Markering) + taal + ".srt";

    internal void Wek() => _wakker.Writer.TryWrite(true);

    /// <summary>Eén ronde: opnieuw koppelen (met stroomonderbreker), menselijke NL, en publiceren wat klaarstaat.</summary>
    public async Task Controleer(CancellationToken stop)
    {
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (!schakelaars.IsAan(SubtitlesModule.ModuleSlug) || !module.HeeftDatabase || module.Staat(Bevroren) is not null)
            {
                return;
            }

            if (!Koppel(stop))
            {
                return;
            }

            foreach (var kopie in module.Kopieen())
            {
                stop.ThrowIfCancellationRequested();
                // Gepubliceerd = er staat een bestand (Map), ook als er intussen een nieuwe revisie wacht.
                if (kopie.Map is not null && kopie.Item is { } id && Server.Item(kopie.Video) is { } item && item.Id == id && item.MenselijkeNl > kopie.NlBijPublicatie)
                {
                    // F3.4.3, BG-19c: verbergen; de hoofdkopie blijft en is herstelbaar.
                    Depubliceer(kopie, "vervangen_door_menselijk", null);
                }
                else if (kopie.Status == "te_publiceren")
                {
                    Publiceer(kopie);
                }
            }
        }
        finally
        {
            _slot.Release();
        }
    }

    /// <summary>
    /// Na een MediaGuard-vervanging of een verdwenen item: kopieën loskoppelen en opnieuw laten publiceren. Raakt het meer dan
    /// 5 % of meer dan 50 van de gepubliceerde kopieën, dan stopt alles (0 verwijderd) met een incident. Onwaar: bevroren.
    /// </summary>
    private bool Koppel(CancellationToken stop)
    {
        // Vervangsignalen van een eerdere, bevroren ronde staan in publicatie_staat tot ze verwerkt zijn.
        var sleutels = new HashSet<string>((module.Staat(Vervangen) ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        while (_vervangen.TryDequeue(out var sleutel))
        {
            sleutels.Add(sleutel);
        }

        module.ZetStaat(Vervangen, sleutels.Count == 0 ? null : string.Join('\n', sleutels.Order(StringComparer.Ordinal)));
        var gepubliceerd = module.Kopieen().Where(k => k.Map is not null).ToList();
        var los = gepubliceerd.Where(k => k.Item is not { } id || !Server.Bestaat(id) || sleutels.Contains(MediaGuardClient.BestandSleutel(k.Video))).ToList();
        // Vervangsignalen die de beheerder bij het ontdooien heeft gezien, tellen niet opnieuw mee (anders blijven ze eeuwig bevroren).
        var vrij = (module.Staat(VervangenVrij) ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (OrphanBreaker.MoetBevriezen(gepubliceerd.Count, los.Count(k => !vrij.Contains(MediaGuardClient.BestandSleutel(k.Video)))))
        {
            module.ZetStaat(Bevroren, "wezen");
            MeldIncident("stroomonderbreker_wezen");
            log.LogWarning("Ondertitelpublicatie bevroren: {Los} van {Totaal} kopieën zijn wees.", los.Count, gepubliceerd.Count);
            return false;
        }

        foreach (var kopie in los)
        {
            stop.ThrowIfCancellationRequested();
            if (Depubliceer(kopie, "opnieuw_koppelen", null))
            {
                // Een andere video dan bij de sync (MediaGuard verving het bestand): eerst opnieuw synchroniseren.
                var status = OndertitelInventaris.ExternSleutel(kopie.Video) == kopie.Bron ? "te_publiceren" : "opnieuw_synchroniseren";
                module.ZetStatus(kopie.Id, status, "opnieuw_koppelen", Nu);
            }
        }

        module.ZetStaat(Vervangen, null);
        module.ZetStaat(VervangenVrij, null);
        return true;
    }

    private void Publiceer(Kopie kopie)
    {
        if (Server.Item(kopie.Video) is not { } item)
        {
            module.ZetStatus(kopie.Id, "te_publiceren", "item_onbekend", Nu);
            return;
        }

        var bibliotheken = media.Paden();
        if (bibliotheken.Count == 0)
        {
            // Bibliotheek nog niet geladen (start): niet publiceren, wel later opnieuw proberen.
            module.ZetStatus(kopie.Id, "te_publiceren", "bibliotheek_onbekend", Nu);
            return;
        }

        var naam = Naam(item.VideoNaam, kopie.Taal, module.IsVertaling(kopie.Id));
        if (!JlPaths.Binnen(item.MetadataMap, Server.MetadataWortel) || MetadataPublicatie.InBibliotheek(Server.MetadataWortel, bibliotheken)
            || MetadataPublicatie.Doel(item.MetadataMap, naam, bibliotheken) is null)
        {
            module.ZetStatus(kopie.Id, "storage_blocked", "metadatapad", Nu);
            return;
        }

        if (!kopie.Vrijgegeven && SelectionGuard.Schade(Server.OnthoudenKeuzes(item.Id), item.ExternInMediamap, item.Sporen))
        {
            module.ZetStatus(kopie.Id, "wacht_op_beheerder", "spoorkeuze_zou_verschuiven", Nu);
            return;
        }

        if (module.Hoofdkopie(kopie) is not { } inhoud)
        {
            module.ZetStatus(kopie.Id, "te_publiceren", "hoofdkopie_beschadigd", Nu);
            MeldIncident("hoofdkopie_beschadigd");
            return;
        }

        // Nieuwe revisie van een gepubliceerde kopie: eerst de oude publicatie veilig weg (pad, token, sha256), dan de nieuwe.
        if (kopie.Map is not null && !Depubliceer(kopie, "te_publiceren", "nieuwe_revisie"))
        {
            return;
        }

        switch (MetadataPublicatie.Schrijf(item.MetadataMap, naam, inhoud, bibliotheken))
        {
            case MetadataPublicatie.Uitkomst.Geschreven:
            case MetadataPublicatie.Uitkomst.BestaatAl when MetadataPublicatie.Sha256(item.MetadataMap, naam, bibliotheken) == kopie.Sha256:
                if (MetadataPublicatie.Sha256(item.MetadataMap, naam, bibliotheken) != kopie.Sha256)
                {
                    MeldIncident("readback_afwijkend");
                    module.ZetStatus(kopie.Id, "te_publiceren", "readback_afwijkend", Nu);
                    return;
                }

                module.ZetGepubliceerd(kopie.Id, item.Id, item.MetadataMap, naam, kopie.Sha256, item.MenselijkeNl, Nu);
                Server.Ververs(item.Id);
                return;
            case MetadataPublicatie.Uitkomst.BestaatAl:
                module.ZetStatus(kopie.Id, "storage_blocked", "naam_bezet", Nu);
                return;
            default:
                module.ZetStatus(kopie.Id, "storage_blocked", "metadatapad", Nu);
                return;
        }
    }

    /// <summary>
    /// Verwijdert het gepubliceerde bestand van één kopie (§4.5): alleen binnen de metadatawortel, met de markering in de naam en
    /// met een sha256 gelijk aan wat gepubliceerd is en aan een bewaarde revisie; daarna readback. Anders niets verwijderd en een
    /// incident. Onwaar: niet verwijderd.
    /// </summary>
    internal bool Depubliceer(Kopie kopie, string status, string? reden)
    {
        if (kopie.Map is not { } map || kopie.Naam is not { } naam)
        {
            module.ZetGedepubliceerd(kopie.Id, status, reden, Nu);
            return true;
        }

        var bibliotheken = media.Paden();
        if (!JlPaths.Binnen(map, Server.MetadataWortel) || !(naam.Contains(Markering, StringComparison.Ordinal) || naam.Contains(MachineMarkering, StringComparison.Ordinal))
            || MetadataPublicatie.Doel(map, naam, bibliotheken) is null)
        {
            MeldIncident("verwijderen_geweigerd_pad");
            return false;
        }

        var gemeten = MetadataPublicatie.Sha256(map, naam, bibliotheken);
        if (gemeten is not null && (gemeten != kopie.GepubliceerdSha || !module.IsRevisie(kopie.Id, gemeten)))
        {
            MeldIncident("verwijderen_geweigerd_sha256");
            return false;
        }

        if (gemeten is not null && !MetadataPublicatie.Verwijder(map, naam, gemeten, bibliotheken))
        {
            MeldIncident("verwijderen_mislukt");
            return false;
        }

        if (MetadataPublicatie.Sha256(map, naam, bibliotheken) is not null)
        {
            MeldIncident("readback_niet_leeg");
            return false;
        }

        module.ZetGedepubliceerd(kopie.Id, status, reden, Nu);
        if (kopie.Item is { } item && Server.Bestaat(item))
        {
            Server.Ververs(item);
        }

        return true;
    }

    /// <summary>Alles depubliceren (F3.4.6, route subtitles.publication.action): elk gepubliceerd bestand weg met readback; hoofdkopieën blijven.</summary>
    public async Task<JsonObject> DepubliceerAlles(CancellationToken stop)
    {
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (module.HeeftDatabase)
            {
                foreach (var kopie in module.Kopieen().Where(k => k.Map is not null))
                {
                    Depubliceer(kopie, "gedepubliceerd", "alles_depubliceren");
                }
            }

            return StatusZonderSlot();
        }
        finally
        {
            _slot.Release();
        }
    }

    /// <summary>
    /// Depubliceert één machinevertaling na afkeuren of verbergen (S-P5-106): het gepubliceerde bestand weg met readback (§4.5), de
    /// hoofdkopie blijft. Onwaar: niet verwijderd (incident); de aanroeper verandert dan niets aan de beoordeling.
    /// </summary>
    public async Task<bool> DepubliceerVertaling(string id, string reden, CancellationToken stop)
    {
        await _slot.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            return module.KopieVan(id) is not { } kopie || Depubliceer(kopie, "gedepubliceerd", reden);
        }
        finally
        {
            _slot.Release();
        }
    }

    /// <summary>Module uit via de beheerroute (BG-19d): eerst alles depubliceren, dan de schakelaar uit.</summary>
    public async Task Uitzetten(CancellationToken stop)
    {
        await DepubliceerAlles(stop).ConfigureAwait(false);
        schakelaars.Zet(SubtitlesModule.ModuleSlug, false);
    }

    /// <summary>De beheerder accepteert het stock-gedrag voor één kopie die op de spoorkeuze wacht (BG-21 blijft <c>hold</c>: niets wordt teruggezet).</summary>
    public JsonObject GeefVrij(string id)
    {
        if (!module.GeefVrij(id, Nu))
        {
            throw Core.Errors.Fouten.Conflict("not_waiting");
        }

        Wek();
        return Status();
    }

    /// <summary>Heft de stroomonderbreker en het incident op na controle door de beheerder.</summary>
    public JsonObject Ontdooi()
    {
        // Alleen een echte bevriezing geeft signalen vrij; een ronde draait dan niet (Controleer stopt bij Bevroren).
        if (module.Staat(Bevroren) is not null)
        {
            module.ZetStaat(VervangenVrij, module.Staat(Vervangen));
        }

        module.ZetStaat(Bevroren, null);
        module.ZetStaat(Incident, null);
        Wek();
        return Status();
    }

    /// <summary>Momentopname zonder het slot: een lopende ronde houdt een requestthread niet vast.</summary>
    public JsonObject Status() => StatusZonderSlot();

    private JsonObject StatusZonderSlot()
    {
        var kopieen = module.HeeftDatabase ? module.Kopieen() : [];
        var tellingen = new JsonObject();
        foreach (var groep in kopieen.GroupBy(k => k.Status, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            tellingen[groep.Key] = groep.Count();
        }

        return new JsonObject
        {
            ["remembered_selection_policy"] = SelectionGuard.Hold,
            ["refresh_mode"] = "ValidationOnly",
            ["frozen"] = module.HeeftDatabase && module.Staat(Bevroren) is not null,
            ["incident"] = module.HeeftDatabase ? module.Staat(Incident) : null,
            ["counts"] = tellingen,
            ["waiting"] = new JsonArray(kopieen.Where(k => k.Status == "wacht_op_beheerder").Take(200)
                .Select(k => (JsonNode)new JsonObject { ["translation_id"] = k.Id, ["reason"] = k.Reden }).ToArray()),
            ["published_files"] = kopieen.Count(k => k.Map is not null),
        };
    }

    /// <summary>Gets de reden van het laatste incident, of null (voor de health-check <c>subtitles.store</c>).</summary>
    internal (bool Bevroren, string? Incident) Stand => module.HeeftDatabase ? (module.Staat(Bevroren) is not null, module.Staat(Incident)) : (false, null);

    private void MeldIncident(string reden)
    {
        module.ZetStaat(Incident, reden);
        log.LogWarning("Incident in de ondertitelpublicatie: {Reden}.", reden);
    }

    internal void OpVervangen(string sleutel)
    {
        _vervangen.Enqueue(sleutel);
        Wek();
    }

    /// <summary>Best effort bij het verwijderen van de plugin (U10): alles depubliceren binnen een time-out.</summary>
    internal static void BijVerwijderen()
    {
        if (Actief is { } dienst)
        {
            using var tijd = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                dienst.DepubliceerAlles(tijd.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                dienst.MeldIncident("verwijderen_plugin_time_out");
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Actief = this;
        module.KopieNieuw += Wek;
        if (diensten.GetService<MediaGuardClient>() is { } mg)
        {
            mg.Vervangen += OpVervangen;
            _mgVolgt = true;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Controleer(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception fout) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Ondertitelpublicatie wordt herhaald ({Soort}).", fout.GetType().Name);
            }

            using var uur = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            uur.CancelAfter(TimeSpan.FromHours(1));
            try
            {
                await _wakker.Reader.ReadAsync(uur.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // De periodieke controle is aan de beurt.
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (_mgVolgt && diensten.GetService<MediaGuardClient>() is { } mg)
        {
            mg.Vervangen -= OpVervangen;
            _mgVolgt = false;
        }

        module.KopieNieuw -= Wek;
        if (Actief == this)
        {
            Actief = null;
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _slot.Dispose();
        _wakker.Writer.TryComplete();
    }
}
