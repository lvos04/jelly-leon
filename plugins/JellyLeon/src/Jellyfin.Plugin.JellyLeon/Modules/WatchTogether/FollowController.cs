using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Model.Session;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>Wat een volger van buiten laat zien; nooit een sessie-ID van een ander account.</summary>
/// <param name="Groep">Groeps-ID.</param>
/// <param name="Sessie">Sessie-ID van de volger (alleen aan de eigenaar tonen).</param>
/// <param name="Gebruiker">Account van de volger.</param>
/// <param name="Status">actief, gestopt of niet_synchroon.</param>
/// <param name="Reden">Waarom het volgen stopte; null bij actief.</param>
internal sealed record VolgerInfo(Guid Groep, string Sessie, Guid Gebruiker, string Status, string? Reden);

/// <summary>Een eigen sessie die kan volgen (E11).</summary>
/// <param name="Sessie">Sessie-ID.</param>
/// <param name="Apparaat">Apparaatnaam.</param>
/// <param name="Client">Clientnaam.</param>
/// <param name="Groep">De groep die de sessie nu volgt, anders null.</param>
internal sealed record VolgbareSessie(string Sessie, string? Apparaat, string? Client, Guid? Groep);

/// <summary>
/// B03-026 (S-G3-20): de volgmodus voor clients zonder SyncPlay (androidtv, Swiftfin, derden). De enige klasse die Play, Pause,
/// Unpause, Seek en volgende aflevering naar een andere sessie spiegelt (SendPlayCommand en SendPlaystateCommand; de analyzer
/// staat dat nergens anders toe, ADR-0048). De eigen sessie van de aanvrager is altijd de controllingSessionId; die is nooit leeg
/// en nooit een sessie van een ander account, dus <c>EnableRemoteControlOfOtherUsers</c> speelt geen rol. Verdwijnt de
/// controlerende sessie, het groepslidmaatschap of de volger zelf, dan stopt het volgen; er is geen terugval op een lege ID.
/// </summary>
/// <remarks>
/// shortcut: de koppelingen staan alleen in het geheugen (na een serverherstart is elke volger gestopt en koppelt de gebruiker
/// opnieuw); bewaren heeft pas zin als een herstart midden in een film vaak voorkomt.
/// </remarks>
internal sealed class FollowController(ISessionManager sessies, TimeProvider klok, ILogger<FollowController> log)
{
    /// <summary>Het label in de diagnose (E9).</summary>
    public const string Label = "Volgen (±2 s)";

    /// <summary>Verschil tussen volger en controlerende sessie waarboven gecorrigeerd wordt.</summary>
    public static readonly TimeSpan Tolerantie = TimeSpan.FromSeconds(2);

    /// <summary>Hooguit één correctie per volger per dit interval.</summary>
    public static readonly TimeSpan CorrectieInterval = TimeSpan.FromSeconds(15);

    /// <summary>Zo lang mag een pauze- of hervatcommando duren voor de toestandscontrole ingrijpt.</summary>
    public static readonly TimeSpan Controlevenster = TimeSpan.FromSeconds(5);

    // Een voortgangsmelding die ouder is dan dit zegt niets meer over de positie (androidtv meldt elke 3 s, gepauzeerd elke 15 s).
    private static readonly TimeSpan MaxOudheid = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Bewaartijd = TimeSpan.FromMinutes(5);

    private readonly Lock _slot = new();
    private readonly Dictionary<string, Volger> _volgers = new(StringComparer.OrdinalIgnoreCase);
    private WatchDecorator? _decorator;

    /// <summary>Een koppeling stopte zonder dat de gebruiker dat vroeg (groep); de Hub hoort er alleen een aantal van. Wordt onder het slot geroepen.</summary>
    public event Action<Guid>? VolgerVerloren;

    /// <summary>Koppelt de decorator: bron van het groepslidmaatschap en van de verzoeken die gespiegeld worden.</summary>
    /// <param name="decorator">De Watch Together-decorator.</param>
    public void Koppel(WatchDecorator decorator)
    {
        _decorator = decorator;
        decorator.VerzoekVerwerkt += Spiegel;
    }

    /// <summary>Eigen sessies met mediabesturing die buiten elke groep staan (E11).</summary>
    /// <param name="account">De aanvrager.</param>
    /// <returns>De sessies, op ID.</returns>
    public IReadOnlyList<VolgbareSessie> Volgbaar(Guid account)
    {
        lock (_slot)
        {
            var lid = LedenSessies();
            return sessies.Sessions.Where(s => s.UserId == account && s.SupportsMediaControl && !lid.Contains(s.Id))
                .OrderBy(s => s.Id, StringComparer.Ordinal)
                .Select(s => new VolgbareSessie(s.Id, s.DeviceName, s.Client, _volgers.GetValueOrDefault(s.Id) is { Status: "actief" } v ? v.Groep : null)).ToList();
        }
    }

    /// <summary>Koppelt een eigen sessie als volger aan een groep waar de aanvrager lid van is (E12).</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <param name="sessie">Sessie-ID van de volger.</param>
    /// <param name="account">De aanvrager.</param>
    /// <param name="apparaat">Apparaat-ID van de sessie waarmee de aanvrager belt, om de controlerende sessie te kiezen.</param>
    /// <returns>De nieuwe koppeling (of de bestaande bij dezelfde groep).</returns>
    public VolgerInfo Koppel(Guid groep, string sessie, Guid account, string? apparaat)
    {
        var decorator = _decorator ?? throw Fouten.NietBeschikbaar("watch_privacy");
        lock (_slot)
        {
            // Onbekend en van een ander account geven hetzelfde antwoord: geen orakel voor andermans sessies.
            var doel = sessies.Sessions.FirstOrDefault(s => string.Equals(s.Id, sessie, StringComparison.OrdinalIgnoreCase));
            if (doel is null || doel.UserId != account)
            {
                throw Fouten.Verboden("session_not_own");
            }

            if (!doel.SupportsMediaControl)
            {
                throw Fouten.Validatie(("session_id", "geen_mediabesturing", "Deze sessie kan niet bestuurd worden."));
            }

            if (LedenSessies().Contains(doel.Id))
            {
                throw Fouten.Conflict("session_in_group");
            }

            // De controlerende sessie is een eigen sessie van de aanvrager in deze groep (liefst het apparaat waarmee hij belt).
            var leden = decorator.Leden(groep).Where(l => l.Gebruiker == account).Select(l => l.Sessie).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var controller = sessies.Sessions.Where(s => leden.Contains(s.Id) && s.UserId == account && !string.IsNullOrEmpty(s.Id))
                .OrderByDescending(s => apparaat is not null && string.Equals(s.DeviceId, apparaat, StringComparison.Ordinal)).ThenBy(s => s.Id, StringComparer.Ordinal)
                .FirstOrDefault() ?? throw Fouten.NietGevonden();
            if (_volgers.TryGetValue(doel.Id, out var bestaand) && bestaand.Status == "actief")
            {
                if (bestaand.Groep == groep)
                {
                    return Info(bestaand);
                }

                throw Fouten.Conflict("already_following");
            }

            var volger = new Volger(groep, doel.Id, controller.Id, account, klok.GetUtcNow());
            _volgers[doel.Id] = volger;
            return Info(volger);
        }
    }

    /// <summary>Koppelt een volger los (E13).</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <param name="sessie">Sessie-ID van de volger.</param>
    /// <param name="account">De aanvrager.</param>
    /// <param name="groepEigenaar">Of de aanvrager de groep beheert.</param>
    /// <returns>De gestopte koppeling.</returns>
    public VolgerInfo Ontkoppel(Guid groep, string sessie, Guid account, bool groepEigenaar)
    {
        lock (_slot)
        {
            if (!_volgers.TryGetValue(sessie, out var v) || v.Groep != groep || v.Status != "actief" || (v.Gebruiker != account && !groepEigenaar))
            {
                throw Fouten.NietGevonden();
            }

            Stop(v, "gestopt", "ontkoppeld");
            return Info(v);
        }
    }

    /// <summary>De koppelingen van een groep, voor de diagnose en de ledentelling.</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <returns>Elke koppeling, ook de gestopte die nog bewaard worden.</returns>
    public IReadOnlyList<VolgerInfo> Volgers(Guid groep)
    {
        lock (_slot)
        {
            return _volgers.Values.Where(v => v.Groep == groep).OrderBy(v => v.Sessie, StringComparer.Ordinal).Select(Info).ToList();
        }
    }

    /// <summary>Het aantal actieve volgers van een groep.</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <returns>Het aantal.</returns>
    public int Aantal(Guid groep)
    {
        lock (_slot)
        {
            return _volgers.Values.Count(v => v.Groep == groep && v.Status == "actief");
        }
    }

    /// <summary>Spiegelt een verzoek van de groep naar de actieve volgers; andere verzoeken worden genegeerd.</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <param name="bron">De sessie die het verzoek deed.</param>
    /// <param name="verzoek">Het verwerkte verzoek.</param>
    public void Spiegel(Guid groep, SessionInfo bron, IGroupPlaybackRequest verzoek)
    {
        if (verzoek.Action is not (PlaybackRequestType.Play or PlaybackRequestType.Pause or PlaybackRequestType.Unpause
            or PlaybackRequestType.Seek or PlaybackRequestType.NextItem))
        {
            return;
        }

        lock (_slot)
        {
            foreach (var v in _volgers.Values.Where(v => v.Groep == groep && v.Status == "actief").ToList())
            {
                // Het eigen verzoek van een volger bestaat niet (hij is geen lid); toch nooit een commando naar de bron zelf.
                if (string.Equals(v.Sessie, bron.Id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    Verstuur(v, verzoek);
                }
                catch (Exception fout) when (fout is not OutOfMemoryException)
                {
                    Mislukt(v, fout);
                }
            }
        }
    }

    /// <summary>
    /// Eén stap per seconde: stopt volgers waarvan de controlerende sessie, het groepslidmaatschap of de eigen sessie weg is,
    /// controleert de toestand na een pauze- of hervatcommando (één herhaling, dan niet_synchroon) en corrigeert de positie
    /// met een seek boven de tolerantie, hooguit één per 15 s.
    /// </summary>
    public void Tik()
    {
        lock (_slot)
        {
            var nu = klok.GetUtcNow();
            foreach (var v in _volgers.Values.ToList())
            {
                if (v.Status != "actief")
                {
                    if (v.Gestopt is { } wanneer && nu - wanneer > Bewaartijd)
                    {
                        _volgers.Remove(v.Sessie);
                    }

                    continue;
                }

                try
                {
                    Bewaak(v, nu);
                }
                catch (Exception fout) when (fout is not OutOfMemoryException)
                {
                    Mislukt(v, fout);
                }
            }
        }
    }

    private void Bewaak(Volger v, DateTimeOffset nu)
    {
        if (!Geldig(v, out var volger, out var controller))
        {
            Stop(v, "gestopt", "controller_weg");
            return;
        }

        // Harde eis: nooit een commando dat het afspelen raakt (Seek, Pause, Unpause, NextItem) in een andere of onbekende titel dan die
        // van de groep; dat zou de hervatpositie of de kijkstatus van die titel veranderen. Kort na een gespiegelde Play mag de volger
        // nog de oude titel tonen (rustperiode); daarna stopt het volgen. Een volger zonder titel speelt niets: niets te beschermen.
        if (volger.NowPlayingItem is not null && !ZelfdeTitel(volger, controller))
        {
            v.Verwacht = null;
            if (nu - v.LaatsteCorrectie >= CorrectieInterval)
            {
                Stop(v, "gestopt", controller.NowPlayingItem is null ? "titel_onbekend" : "andere_titel");
            }

            return;
        }

        if (v.Verwacht is { } verwacht)
        {
            if (volger.NowPlayingItem is null || volger.PlayState?.IsPaused == verwacht)
            {
                v.Verwacht = null;
            }
            else if (nu - v.VerwachtSinds >= Controlevenster)
            {
                if (v.Herhaald)
                {
                    Stop(v, "niet_synchroon", "wisselgevaar");
                    return;
                }

                // Pause en Unpause roepen op androidtv beide playPause aan: pas na een mislukte controle één herhaling.
                v.Herhaald = true;
                v.VerwachtSinds = nu;
                Verzend(v, () => sessies.SendPlaystateCommand(v.Controller, v.Sessie,
                    new PlaystateRequest { Command = verwacht ? PlaystateCommand.Pause : PlaystateCommand.Unpause }, CancellationToken.None));
                return;
            }

            return;
        }

        if (nu - v.LaatsteCorrectie < CorrectieInterval || Positie(volger, nu) is not { } eigen || Positie(controller, nu) is not { } doel
            || volger.PlayState!.IsPaused != controller.PlayState!.IsPaused
            || Math.Abs(doel - eigen) <= Tolerantie.Ticks)
        {
            return;
        }

        v.LaatsteCorrectie = nu;
        Verzend(v, () => sessies.SendPlaystateCommand(v.Controller, v.Sessie,
            new PlaystateRequest { Command = PlaystateCommand.Seek, SeekPositionTicks = doel }, CancellationToken.None));
    }

    private void Verstuur(Volger v, IGroupPlaybackRequest verzoek)
    {
        if (!Geldig(v, out var volger, out var controller))
        {
            Stop(v, "gestopt", "controller_weg");
            return;
        }

        var nu = klok.GetUtcNow();
        switch (verzoek)
        {
            case PlayGroupRequest p:
                v.Verwacht = null;
                v.LaatsteCorrectie = nu;
                v.Wachtrij = [.. p.PlayingQueue];
                v.Index = p.PlayingItemPosition;
                Verzend(v, () => sessies.SendPlayCommand(v.Controller, v.Sessie, new PlayRequest
                {
                    ItemIds = [.. p.PlayingQueue], StartIndex = p.PlayingItemPosition, StartPositionTicks = p.StartPositionTicks, PlayCommand = PlayCommand.PlayNow,
                }, CancellationToken.None));
                break;
            case SeekGroupRequest s:
                if (!ZelfdeTitel(volger, controller))
                {
                    break; // Bewaak stopt het volgen na de rustperiode
                }

                v.LaatsteCorrectie = nu;
                Verzend(v, () => sessies.SendPlaystateCommand(v.Controller, v.Sessie,
                    new PlaystateRequest { Command = PlaystateCommand.Seek, SeekPositionTicks = s.PositionTicks }, CancellationToken.None));
                break;
            case NextItemGroupRequest:
                v.Verwacht = null;
                if (!ZelfdeTitel(volger, controller))
                {
                    break;
                }

                v.LaatsteCorrectie = nu;
                if (v.Wachtrij is { } wachtrij && v.Index + 1 < wachtrij.Length)
                {
                    // androidtv negeert NextTrack voor een videowachtrij (gemeten in de emulator, S-G3-21): de volgende aflevering gaat als
                    // Play van dezelfde wachtrij vanaf het volgende item.
                    v.Index++;
                    // Een Play midden in het afspelen laat androidtv zijn eigen afspeelscherm sluiten en de nieuwe sessie meenemen
                    // (gemeten): daarom eerst Stop, na een korte pauze de Play. androidtv negeert ook StartIndex: de wachtrij begint daarom bij het volgende item.
                    var index = v.Index;
                    Verzend(v, async () =>
                    {
                        await sessies.SendPlaystateCommand(v.Controller, v.Sessie, new PlaystateRequest { Command = PlaystateCommand.Stop }, CancellationToken.None);
                        await Task.Delay(StopPlayPauze, klok);
                        // Binnen de pauze kan de volger ontkoppeld of gestopt zijn: dan geen Play meer (nooit een commando na het stoppen).
                        lock (_slot)
                        {
                            if (v.Status != "actief" || !Geldig(v, out _, out _))
                            {
                                return;
                            }
                        }

                        await sessies.SendPlayCommand(v.Controller, v.Sessie, new PlayRequest
                        {
                            ItemIds = wachtrij[index..], StartIndex = 0, StartPositionTicks = 0, PlayCommand = PlayCommand.PlayNow,
                        }, CancellationToken.None);
                    });
                    break;
                }

                // shortcut: zonder bekende wachtrij (of op het laatste item) blijft het NextTrack; wachtrijwijzigingen na de eerste Play volgt dit niet.
                Verzend(v, () => sessies.SendPlaystateCommand(v.Controller, v.Sessie, new PlaystateRequest { Command = PlaystateCommand.NextTrack }, CancellationToken.None));
                break;
            case PauseGroupRequest or UnpauseGroupRequest:
                var pauze = verzoek is PauseGroupRequest;
                if (!ZelfdeTitel(volger, controller))
                {
                    v.Verwacht = null; // niets om te bedienen, of een andere titel: geen commando (op androidtv zou het alleen wisselen)
                    break;
                }

                v.Verwacht = pauze;
                v.VerwachtSinds = nu;
                v.Herhaald = false;

                // Toestandscontrole vooraf: wat al zo staat, krijgt geen commando (anders wisselt hij op androidtv terug).
                if (volger.PlayState?.IsPaused != pauze)
                {
                    Verzend(v, () => sessies.SendPlaystateCommand(v.Controller, v.Sessie,
                        new PlaystateRequest { Command = pauze ? PlaystateCommand.Pause : PlaystateCommand.Unpause }, CancellationToken.None));
                }

                break;
        }
    }

    // Pauze tussen Stop en Play van de volgende aflevering; internal en veranderlijk alleen voor de test.
    internal static TimeSpan StopPlayPauze { get; set; } = TimeSpan.FromSeconds(2);

    // De ene plek met een Send-commando. De controlerende sessie is hier al getoetst (Geldig) en nooit leeg; de Play na de pauze toetst opnieuw.
    private void Verzend(Volger v, Func<Task> commando)
    {
        if (string.IsNullOrEmpty(v.Controller))
        {
            Stop(v, "gestopt", "controller_weg");
            return;
        }

        var taak = commando();
        _ = taak.ContinueWith(t =>
        {
            lock (_slot)
            {
                Mislukt(v, t.Exception!);
            }
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private void Mislukt(Volger v, Exception fout)
    {
        // Geen tekst van de fout in het log: die kan titels of namen noemen. Een weigering van de server stopt het volgen.
        log.LogWarning("Watch Together stopte een volger na een mislukt commando ({Soort}).", fout.GetType().Name);
        Stop(v, "gestopt", "commando_mislukt");
    }

    private void Stop(Volger v, string status, string reden)
    {
        if (v.Status == "actief")
        {
            v.Status = status;
            v.Reden = reden;
            v.Gestopt = klok.GetUtcNow();
            v.Verwacht = null;
            if (reden != "ontkoppeld")
            {
                VolgerVerloren?.Invoke(v.Groep);
            }
        }
    }

    // Het volgen loopt alleen als de controlerende sessie nog bestaat en nog van dit account is, het account nog lid van de groep
    // is (ook een kind dat de kinderbewaking uit de groep haalde) en de volger zelf nog bestaat.
    private bool Geldig(Volger v, out SessionInfo volger, out SessionInfo controller)
    {
        var live = sessies.Sessions.ToArray();
        volger = live.FirstOrDefault(s => string.Equals(s.Id, v.Sessie, StringComparison.OrdinalIgnoreCase))!;
        controller = live.FirstOrDefault(s => string.Equals(s.Id, v.Controller, StringComparison.OrdinalIgnoreCase))!;
        var id = controller?.Id;
        return !string.IsNullOrEmpty(v.Controller) && volger is not null && controller is not null && controller.UserId == v.Gebruiker
            && volger.UserId == v.Gebruiker && _decorator?.Leden(v.Groep).Any(l => string.Equals(l.Sessie, id, StringComparison.OrdinalIgnoreCase) && l.Gebruiker == v.Gebruiker) == true;
    }

    // Beide titels bekend én gelijk; onbekend telt als anders.
    private static bool ZelfdeTitel(SessionInfo volger, SessionInfo controller) =>
        volger.NowPlayingItem is { } eigen && controller.NowPlayingItem is { } doel && eigen.Id == doel.Id;

    private HashSet<string> LedenSessies() =>
        _decorator is null ? [] : sessies.Sessions.Select(s => s.Id).Where(_decorator.IsLidSessie).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // De positie uit de laatste voortgangsmelding, doorgetrokken tot nu als de sessie speelt; zonder titel of met een oude melding onbekend.
    private static long? Positie(SessionInfo s, DateTimeOffset nu)
    {
        if (s.NowPlayingItem is null || s.PlayState?.PositionTicks is not { } positie)
        {
            return null;
        }

        var gemeld = new DateTimeOffset(DateTime.SpecifyKind(s.LastPlaybackCheckIn, DateTimeKind.Utc));
        var oud = nu - gemeld;
        if (oud < TimeSpan.Zero || oud > MaxOudheid)
        {
            return null;
        }

        return positie + (s.PlayState.IsPaused ? 0 : oud.Ticks);
    }

    private static VolgerInfo Info(Volger v) => new(v.Groep, v.Sessie, v.Gebruiker, v.Status, v.Reden);

    private sealed class Volger(Guid groep, string sessie, string controller, Guid gebruiker, DateTimeOffset sinds)
    {
        public Guid Groep { get; } = groep;

        public string Sessie { get; } = sessie;

        public string Controller { get; } = controller;

        public Guid Gebruiker { get; } = gebruiker;

        public string Status { get; set; } = "actief";

        public string? Reden { get; set; }

        public DateTimeOffset? Gestopt { get; set; }

        // Een nieuwe koppeling krijgt eerst een rustperiode: de volger moet zelf eerst bij de groep komen.
        public DateTimeOffset LaatsteCorrectie { get; set; } = sinds;

        public bool? Verwacht { get; set; }

        public DateTimeOffset VerwachtSinds { get; set; }

        public bool Herhaald { get; set; }

        // De wachtrij van de laatste gespiegelde Play en de plek daarin, voor de volgende aflevering.
        public Guid[]? Wachtrij { get; set; }

        public int Index { get; set; }
    }
}
