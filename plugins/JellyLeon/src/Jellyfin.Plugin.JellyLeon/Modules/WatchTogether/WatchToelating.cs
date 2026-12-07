using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// Diagnose per deelnemer, alleen-lezen voorspelling en capaciteitsadvies voor de groepstart (B03-025, E19), plus het
/// vasthouden van de lane bij een groepspauze. De voorspelling gebruikt alleen de <see cref="StreamBuilder"/> van upstream met
/// het laatst gemelde <see cref="DeviceProfile"/> en de statische mediabronnen: ze start geen transcode, opent geen stream en
/// schrijft niets. Deze klasse weigert nooit een deelnemer; <c>blocked</c> is een advies voor Jelly Leon-web (opt-in
/// <c>Admission=blokkeren</c>).
/// </summary>
internal sealed class WatchToelating(Func<Guid, Guid, IReadOnlyList<MediaSourceInfo>?> bronnen, ITranscoderSupport? ondersteuning,
    ILogger<WatchToelating> log, IModuleSwitches schakelaars, Func<LanePlanner?> planner,
    Func<IEnumerable<string>, IEnumerable<string>> jobsVanSessies, Func<WatchDecorator?> decorator, TimeProvider klok, Func<IEnumerable<SessionInfo>> sessiesBron) : IHostedService
{
    /// <summary>Bouwt de dienst uit de server: statische mediabronnen (alleen lezen), de planner en de sessielijst.</summary>
    /// <param name="sp">De diensten.</param>
    /// <returns>De dienst.</returns>
    public static WatchToelating Maak(IServiceProvider sp) => new(
        (item, gebruiker) => sp.GetRequiredService<ILibraryManager>().GetItemById(item) is { } basis
            && sp.GetRequiredService<IUserManager>().GetUserById(gebruiker) is { } user
                ? sp.GetRequiredService<IMediaSourceManager>().GetStaticMediaSources(basis, false, user)
                : null,
        sp.GetService<MediaBrowser.Controller.MediaEncoding.IMediaEncoder>(),
        sp.GetRequiredService<ILogger<WatchToelating>>(), sp.GetRequiredService<IModuleSwitches>(),
        () => sp.GetRequiredService<LanePlanner>(),
        ids => sp.GetRequiredService<DevicesLiveBron>().SleutelsVanSessies(ids),
        () => sp.GetService<ISyncPlayManager>() as WatchDecorator,
        sp.GetRequiredService<TimeProvider>(),
        () => sp.GetRequiredService<ISessionManager>().Sessions);

    /// <summary>De uitkomsten van <see cref="Voorspel"/>.</summary>
    public const string Direct = "direct_play", Omzetten = "transcode", Onbekend = "onbekend";

    /// <summary>
    /// Voorspelt de afspeelmethode van één item voor één profiel zoals <c>MediaInfoHelper.SetDeviceSpecificData</c> (upstream)
    /// haar bepaalt, zonder iets te starten: <c>direct_play</c>, <c>transcode</c> (ook een remux) of <c>onbekend</c>.
    /// shortcut: gebruikersrechten (transcoderen verboden), bitratelimieten en gekozen spoor-indexen tellen niet mee, alleen standaardsporen en de bitrate van het profiel; vergelijk met de werkelijke PlaybackInfo (voorspellingsproef) voordat dit meer moet kunnen.
    /// </summary>
    /// <param name="mediaBronnen">De statische mediabronnen van het item.</param>
    /// <param name="itemId">Het item.</param>
    /// <param name="profiel">Het laatst gemelde apparaatprofiel; null = onbekend.</param>
    /// <returns>De voorspelde methode.</returns>
    public string Voorspel(IReadOnlyList<MediaSourceInfo>? mediaBronnen, Guid itemId, DeviceProfile? profiel)
    {
        if (profiel is null || ondersteuning is null || mediaBronnen is not { Count: > 0 })
        {
            return Onbekend;
        }

        try
        {
            var bron = mediaBronnen[0];
            // Net als upstream: directe stream via http bestaat niet (EnableDirectStream uit), dus alles behalve Direct Play is een transcode of remux.
            var opties = new MediaOptions { MediaSources = [bron], Context = EncodingContext.Streaming, ItemId = itemId, Profile = profiel, EnableDirectStream = false };
            var bouwer = new StreamBuilder(ondersteuning, log);
            var stroom = bron.MediaStreams?.Any(s => s.Type == MediaStreamType.Video) == true
                ? bouwer.GetOptimalVideoStream(opties)
                : bouwer.GetOptimalAudioStream(opties);
            return stroom is null ? Onbekend : stroom.PlayMethod == PlayMethod.DirectPlay ? Direct : Omzetten;
        }
#pragma warning disable CA1031 // Een voorspelling die faalt is "onbekend"; ze mag nooit een groepsstart raken.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            log.LogDebug(fout, "Watch Together: voorspelling niet mogelijk.");
            return Onbekend;
        }
    }

    /// <summary>Het advies in woorden: "2 van 3 moeten omzetten; capaciteit 1" met de reden, of "onbekend" met de oorzaak.</summary>
    /// <param name="omzetten">Aantal voorspelde transcodes.</param>
    /// <param name="onbekend">Aantal deelnemers waarvan de methode onbekend is.</param>
    /// <param name="deelnemers">Aantal deelnemers.</param>
    /// <param name="vrij">Vrije live-plaatsen volgens de planner; null = onbekend.</param>
    /// <returns>De status (<c>ok|krap|vol|onbekend</c>) en de Nederlandse tekst.</returns>
    internal static (string Status, string Tekst) Advies(int omzetten, int onbekend, int deelnemers, int? vrij)
    {
        if (vrij is not { } v)
        {
            return ("onbekend", "onbekend: de vrije capaciteit is niet te bepalen (planner of MediaGuard onbereikbaar). Er wordt niets geweigerd.");
        }

        if (omzetten == 0 && onbekend > 0 && deelnemers > 0)
        {
            return ("onbekend", $"onbekend: van {Getal(onbekend)} van {Getal(deelnemers)} deelnemers is de afspeelmethode niet te voorspellen; capaciteit {Getal(v)}. Er wordt niets geweigerd.");
        }

        var kop = $"{Getal(omzetten)} van {Getal(deelnemers)} moeten omzetten; capaciteit {Getal(v)}.";
        return omzetten == 0 ? ("ok", kop + " Reden: iedereen speelt direct af.")
            : v > omzetten ? ("ok", kop + " Reden: er is genoeg ruimte voor alle omzettingen.")
            : v == omzetten ? ("krap", kop + " Reden: precies genoeg ruimte; nog een omzetting past niet.")
            : ("vol", kop + " Reden: te weinig ruimte; de planner en de server bepalen wat er gebeurt, er wordt niets geweigerd.");
    }

    /// <summary>E19: het capaciteitsadvies voor de huidige groepsleden.</summary>
    /// <param name="groepId">De groep.</param>
    /// <param name="itemId">Het item dat de groep gaat starten; null = het huidige item van de groep.</param>
    /// <returns>Het antwoord volgens BOUWPLAN F1.5.3.</returns>
    public JsonObject Toelating(Guid groepId, Guid? itemId = null)
    {
        var nu = klok.GetUtcNow();
        var d = decorator();
        var leden = d?.Leden(groepId) ?? [];
        var item = itemId ?? d?.HuidigItem(groepId);
        var sessies = Sessies().ToDictionary(s => s.Id, StringComparer.Ordinal);
        int direct = 0, omzetten = 0, onbekend = 0;
        foreach (var (sessieId, gebruiker) in leden)
        {
            var uitkomst = item is { } i && sessies.TryGetValue(sessieId, out var sessie)
                ? Voorspel(bronnen(i, gebruiker), i, sessie.Capabilities?.DeviceProfile)
                : Onbekend;
            switch (uitkomst)
            {
                case Direct:
                    direct++;
                    break;
                case Omzetten:
                    omzetten++;
                    break;
                default:
                    onbekend++;
                    break;
            }
        }

        // Alleen lezen: de planner levert getallen, reserveert niets. Zonder planner of zonder MediaGuard-beeld: onbekend.
        var vrij = planner()?.VrijeLiveSlots();
        // Zonder bekende leden is er niets te adviseren: onbekend in plaats van "iedereen speelt direct af".
        var (status, tekst) = leden.Count == 0 && vrij is not null
            ? ("onbekend", "onbekend: er zijn geen deelnemers bekend om te voorspellen. Er wordt niets geweigerd.")
            : Advies(omzetten, onbekend, leden.Count, vrij);
        var (modus, _, _) = schakelaars.Toelating;
        return new JsonObject
        {
            ["group_id"] = groepId.ToString(), ["observed_at"] = Outbox.Iso(nu), ["participants"] = leden.Count,
            ["prediction"] = new JsonObject { ["direct_play"] = direct, ["transcode"] = omzetten, ["unknown"] = onbekend },
            ["capacity"] = new JsonObject { ["free_live_slots"] = vrij, ["source"] = "planner", ["status"] = status },
            ["advice_nl"] = tekst, ["mode"] = modus,
            // Alleen een advies voor Jelly Leon-web met de opt-in; onbekend of onzeker blokkeert nooit.
            ["blocked"] = modus == "blokkeren" && status == "vol",
        };
    }

    /// <summary>Diagnose per deelnemer (E9): afspeelmethode, redenen en hardwareversnelling uit de lopende sessie; alleen lezen.</summary>
    /// <param name="sessieId">De sessie van de deelnemer.</param>
    /// <returns>De velden <c>play_method</c>, <c>transcode_reasons</c>, <c>hw_accel</c> en <c>lane</c>.</returns>
    public (string Methode, string[] Redenen, string Versnelling, string Lane) Diagnose(string sessieId)
    {
        var sessie = Sessies().FirstOrDefault(s => string.Equals(s.Id, sessieId, StringComparison.Ordinal));
        if (sessie?.PlayState?.PlayMethod is not { } methode || sessie.NowPlayingItem is null)
        {
            return ("onbekend", [], "onbekend", "onbekend");
        }

        var info = sessie.TranscodingInfo;
        var redenen = methode == PlayMethod.Transcode && info is not null
            ? info.TranscodeReasons.ToString().Split(", ", StringSplitOptions.RemoveEmptyEntries).Where(r => r != "0").ToArray()
            : [];
        var versneller = methode != PlayMethod.Transcode ? "none"
            : info is null ? "onbekend"
            : info.HardwareAccelerationType?.ToString().ToLowerInvariant() is { Length: > 0 } t ? t : "none";
        var sleutel = jobsVanSessies([sessieId]).FirstOrDefault();
        var lane = sleutel is null || planner()?.Toewijzing(sleutel) is not { } toewijzing ? "onbekend" : toewijzing.Rol;
        return (methode.ToString(), redenen, versneller, lane);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (decorator() is { } d)
        {
            d.VerzoekVerwerkt += BijVerzoek;
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (decorator() is { } d)
        {
            d.VerzoekVerwerkt -= BijVerzoek;
        }

        return Task.CompletedTask;
    }

    /// <summary>Groepspauze: vraag de planner de lane van elke transcoderende deelnemer vast te houden (GroupPauseLaneHoldMinutes).</summary>
    /// <param name="groep">De groep.</param>
    /// <param name="sessie">De afzender.</param>
    /// <param name="verzoek">Het verzoek; alleen Pause telt.</param>
    internal void BijVerzoek(Guid groep, SessionInfo sessie, IGroupPlaybackRequest verzoek)
    {
        if (verzoek.Action != PlaybackRequestType.Pause)
        {
            return;
        }

        try
        {
            var (_, _, minuten) = schakelaars.Toelating;
            if (minuten <= 0 || planner() is not { } lanes)
            {
                return;
            }

            var leden = decorator()?.Leden(groep).Select(l => l.Sessie) ?? [];
            foreach (var sleutel in jobsVanSessies(leden))
            {
                lanes.Houd(sleutel, TimeSpan.FromMinutes(minuten));
            }
        }
#pragma warning disable CA1031 // Het vasthouden is een gunst aan de planner; een fout mag een Pause nooit tegenhouden.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            log.LogWarning(fout, "Watch Together: lane vasthouden bij groepspauze mislukt.");
        }
    }

    private static string Getal(int n) => n.ToString(CultureInfo.InvariantCulture);

    private IEnumerable<SessionInfo> Sessies() => sessiesBron();
}
