using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// Delegeert alle zeven leden. Alleen na een groepsmutatie leest WT-1 de werkelijke servergroep terug. Met de module aan
/// filtert WT-2 (B03-022) ListGroups, GetGroup en JoinGroup op zichtbaarheid: een niet-zichtbare groep geeft hetzelfde
/// antwoord als een niet-bestaande (leeg, null, SyncPlayGroupDoesNotExistUpdate).
/// </summary>
internal sealed class WatchDecorator(ISyncPlayManager inner, ISessionManager sessies, IModuleSwitches schakelaars,
    Func<WatchTogetherModule> opslag, WatchHuishouden huishouden, TimeProvider klok, ILogger<WatchDecorator> log) : ISyncPlayManager
{
    private readonly Lock _slot = new();
    private readonly Dictionary<string, (Guid Groep, Guid Gebruiker)> _leden = new(StringComparer.OrdinalIgnoreCase);

    // B03-025 route 1: per groep de uit het verzoekjournaal afgeleide bedoeling "spelen" en sinds wanneer de groep daarmee
    // in Waiting staat; en welke sessies als laatste Ready meldden of in Playing zaten (klaar). Een Ready die upstream weigert
    // (verkeerd item, "lost in time") ziet de decorator niet; een hervatting namens zo'n sessie is dan wat upstream na 30 s ook doet.
    private readonly Dictionary<Guid, (bool Spelen, DateTimeOffset? WachtSinds)> _haper = [];
    // B03-025 (toelating): het item waarmee de groep het laatst startte (PlayGroupRequest); alleen in het geheugen, voor de voorspelling.
    private readonly Dictionary<Guid, Guid> _huidigItem = [];
    private readonly HashSet<string> _klaar = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _foutGemeld = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, Lock> _groepSloten = new();

    /// <summary>B03-026: een groepsverzoek is verwerkt (groep, afzender, verzoek); de volgmodus spiegelt het. Wordt onder het groepsslot geroepen.</summary>
    public event Action<Guid, SessionInfo, IGroupPlaybackRequest>? VerzoekVerwerkt;

    public GroupInfoDto NewGroup(SessionInfo session, NewGroupRequest request, CancellationToken cancellationToken)
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            Uit();
            return inner.NewGroup(session, request, cancellationToken);
        }

        lock (_slot)
        {
            // B03-023: een kind (of niet te beoordelen account) maakt alleen een groep via het lokale netwerk en binnen zijn
            // toegangstijden, dezelfde voorwaarde als bij een join. Geweigerd: geen groep, de oude groep blijft.
            var account = huishouden.Lees(session.UserId);
            if ((account is null || account.IsKind)
                && (huishouden.Netwerk(session.RemoteEndPoint) != "lan" || huishouden.BuitenToegangstijd(session.UserId)))
            {
                log.LogInformation("Watch Together weigerde een nieuwe groep van een kind buiten het lokale netwerk of de toegangstijd.");
                return null!;
            }

            var groep = inner.NewGroup(session, request, cancellationToken);
            _leden[session.Id] = (groep.GroupId, session.UserId);
            Bewaar(() =>
            {
                var module = opslag();
                module.Start(klok.GetUtcNow());
                module.Noteer(groep.GroupId, session.UserId, klok.GetUtcNow());
                Controleer("reconcile", session);
            });
            return groep;
        }
    }

    public void JoinGroup(SessionInfo session, JoinGroupRequest request, CancellationToken cancellationToken)
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            Uit();
            inner.JoinGroup(session, request, cancellationToken);
            return;
        }

        lock (_slot)
        {
            // Zichtbaarheid hangt niet af van bibliotheekrechten: anders zou SyncPlayLibraryAccessDeniedUpdate het bestaan verraden.
            var info = inner.GetGroup(session, request.GroupId);
            if (!Zichtbaar(session, request.GroupId, info))
            {
                log.LogInformation("Watch Together weigerde een join op een niet-zichtbare groep.");
                if (info is not null)
                {
                    // B03-029: de Hub hoort van een geweigerde join op een bestaande groep (niet van een onbekende), zonder wie of waarom naar een persoon.
                    var reden = KindVeilig(session, huishouden.Lees(session.UserId), request.GroupId, info) ? "not_invited" : "kid_vpn_mix";
                    Bewaar(() => opslag().MeldBlokkade(request.GroupId, reden, klok.GetUtcNow()));
                }

                _ = sessies.SendSyncPlayGroupUpdate(session.Id, new SyncPlayGroupDoesNotExistUpdate(Guid.Empty, string.Empty), CancellationToken.None);
                return;
            }

            inner.JoinGroup(session, request, cancellationToken);
            Vergeet(session.Id, request.GroupId);
            Bewaar(() =>
            {
                // JoinGroup retourneert ook normaal als upstream de toegang weigert.
                if (inner.GetGroup(session, request.GroupId)?.Participants.Contains(session.UserName, StringComparer.Ordinal) == true)
                {
                    _leden[session.Id] = (request.GroupId, session.UserId);
                    var module = opslag();
                    module.Start(klok.GetUtcNow());
                    module.Noteer(request.GroupId, null, klok.GetUtcNow());
                    module.Accepteer(request.GroupId, session.UserId, klok.GetUtcNow());
                }

                Controleer("reconcile", session);
            });
        }
    }

    public void LeaveGroup(SessionInfo session, LeaveGroupRequest request, CancellationToken cancellationToken)
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            Uit();
            inner.LeaveGroup(session, request, cancellationToken);
            return;
        }

        lock (_slot)
        {
            inner.LeaveGroup(session, request, cancellationToken);
            if (_leden.Remove(session.Id, out var lid))
            {
                Vergeet(session.Id, lid.Groep);
            }

            Bewaar(() => Controleer("reconcile", session));
        }
    }

    public GroupInfoDto GetGroup(SessionInfo session, Guid groupId)
    {
        var groep = inner.GetGroup(session, groupId);
        if (groep is null || !schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            return groep!;
        }

        lock (_slot)
        {
            return Zichtbaar(session, groupId, groep) ? groep : null!;
        }
    }

    public List<GroupInfoDto> ListGroups(SessionInfo session, ListGroupsRequest request)
    {
        var groepen = inner.ListGroups(session, request);
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            return groepen;
        }

        lock (_slot)
        {
            return groepen.Where(g => Zichtbaar(session, g.GroupId, g)).ToList();
        }
    }
    public void HandleRequest(SessionInfo session, IGroupPlaybackRequest request, CancellationToken cancellationToken)
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            // Een verzoek tijdens "uit" loopt buiten het journaal: na weer aanzetten begint de afleiding opnieuw.
            Uit();
            inner.HandleRequest(session, request, cancellationToken);
            return;
        }

        // Ping verandert de groepstoestand niet en wacht op geen enkel slot.
        if (request.Action == PlaybackRequestType.Ping)
        {
            inner.HandleRequest(session, request, cancellationToken);
            return;
        }

        (Guid Groep, Guid Gebruiker) lid;
        lock (_slot)
        {
            if (!_leden.TryGetValue(session.Id, out lid))
            {
                // Een sessie buiten de decorator (bijvoorbeeld gejoind toen de module uit stond): bedoeling onzeker.
                Onzeker();
            }
            else
            {
                // B03-023: dezelfde controle als upstream AllUsersHaveAccessToQueue (UG-F1-2), hier voor elk kind (of niet te
                // beoordelen account) in de groep. Een weigering gaat net als upstream stil: geen update en nooit de titel.
                var wachtrij = request switch { PlayGroupRequest p => p.PlayingQueue, QueueGroupRequest q => q.ItemIds, _ => null };
                var groep = lid.Groep;
                if (wachtrij is not null && _leden.Values.Where(v => v.Groep == groep).Select(v => v.Gebruiker).Distinct()
                    .Any(g => huishouden.Lees(g)?.IsKind != false && !huishouden.MagAlleItems(g, wachtrij)))
                {
                    log.LogInformation("Watch Together weigerde een wachtrij die niet voor elk kind in de groep zichtbaar is.");
                    return;
                }
            }
        }

        if (lid == default)
        {
            inner.HandleRequest(session, request, cancellationToken);
            lock (_slot)
            {
                Onzeker();
            }

            return;
        }

        // B03-025: per groep één slot voor de clientverzoeken en de hervatting na de wachttijd (HaperTik), zodat een Pause nooit
        // tussen de hercontrole en het Unpause-verzoek valt; andere groepen wachten er niet op.
        lock (GroepSlot(lid.Groep))
        {
            var voor = inner.GetGroup(session, lid.Groep)?.State;
            inner.HandleRequest(session, request, cancellationToken);
            var na = inner.GetGroup(session, lid.Groep)?.State;
            lock (_slot)
            {
                if (request is PlayGroupRequest { PlayingQueue: { Count: > 0 } wachtrij } start)
                {
                    _huidigItem[lid.Groep] = wachtrij[Math.Clamp(start.PlayingItemPosition, 0, wachtrij.Count - 1)];
                }

                if (_leden.TryGetValue(session.Id, out var nu) && nu.Groep == lid.Groep)
                {
                    Journaal(session.Id, lid.Groep, request.Action, voor, na);
                }
                else
                {
                    Onzeker(); // de sessie wisselde intussen van groep: het verzoek kan elders zijn geland
                }
            }

            // Pause alleen overslaan als de groep al Paused was en Unpause als ze al Playing was (upstream negeert dat stil);
            // in Waiting en Idle gaat elke Pause en Unpause naar de volgers, want de toestand blijft daar soms gelijk.
            if (!(request.Action == PlaybackRequestType.Pause && voor == GroupStateType.Paused && na == voor)
                && !(request.Action == PlaybackRequestType.Unpause && voor == GroupStateType.Playing && na == voor))
            {
                VerzoekVerwerkt?.Invoke(lid.Groep, session, request);
            }
        }
    }

    /// <summary>
    /// B03-025 route 1 (UG-F1-3): staat een groep met beleid <c>doorgaan_na_wachttijd</c> langer dan zijn wachttijd in Waiting
    /// en is de bedoeling "spelen" positief afgeleid, dan stuurt dit namens een deelnemer die als laatste Ready meldde een
    /// <see cref="UnpauseGroupRequest"/>: wat upstream na 30 s zelf doet. Alleen onder het groepsslot en na een hercontrole vlak
    /// ervoor; bij twijfel niets (dan geldt de upstream-wacht van 30 s). Nooit een IgnoreWait-verzoek.
    /// </summary>
    /// <returns>Het aantal groepen dat is hervat.</returns>
    public int HaperTik()
    {
        Guid[] kandidaten;
        lock (_slot)
        {
            if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
            {
                _leden.Clear();
                Wis();
                return 0;
            }

            foreach (var leeg in _haper.Keys.Where(g => !_leden.Values.Any(v => v.Groep == g)).ToArray())
            {
                _haper.Remove(leeg);
                _huidigItem.Remove(leeg);
            }

            kandidaten = _haper.Where(h => h.Value.Spelen && h.Value.WachtSinds is not null).Select(h => h.Key).ToArray();
        }

        var hervat = 0;
        foreach (var groep in kandidaten)
        {
            try
            {
                hervat += HervatNaWachttijd(groep) ? 1 : 0;
            }
            catch (Exception fout)
            {
                // Eén groep met een fout houdt de andere niet tegen; één logregel per groep, geen herhaling elke seconde.
                lock (_slot)
                {
                    _haper[groep] = (false, null);
                    if (_foutGemeld.Add(groep))
                    {
                        log.LogWarning(fout, "Watch Together kon een haperende groep niet beoordelen; upstream wacht.");
                    }
                }
            }
        }

        return hervat;
    }

    private bool HervatNaWachttijd(Guid groep)
    {
        WatchMeta meta;
        try
        {
            meta = opslag().LeesMeta(groep, Guid.Empty);
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            return false; // Beleid onleesbaar: twijfel, upstream wacht.
        }

        if (meta.Beleid != "doorgaan_na_wachttijd")
        {
            return false;
        }

        var wachttijd = TimeSpan.FromSeconds(Math.Clamp(meta.Wachttijd, 3, 25));
        lock (GroepSlot(groep))
        {
            lock (_slot)
            {
                if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug) || !_haper.TryGetValue(groep, out var h) || !h.Spelen
                    || h.WachtSinds is not { } begin || klok.GetUtcNow() - begin < wachttijd)
                {
                    return false;
                }

                // Hercontrole: een deelnemer die klaar is, nog live en volgens upstream in deze groep; elke deelnemer van de groep is
                // via de decorator bekend (anders liep er een verzoek buiten het journaal); de groep staat nog in Waiting.
                var leden = _leden.Where(p => p.Value.Groep == groep).Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var live = sessies.Sessions.Where(s => leden.Contains(s.Id)).ToList();
                var namens = live.Where(s => _klaar.Contains(s.Id)).OrderBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
                var info = namens is null ? null : inner.GetGroup(namens, groep);
                if (namens is null || info is null || !info.Participants.Contains(namens.UserName, StringComparer.Ordinal))
                {
                    return false;
                }

                if (info.Participants.Except(live.Select(s => s.UserName), StringComparer.Ordinal).Any())
                {
                    _haper[groep] = (false, null);
                    return false;
                }

                if (info.State != GroupStateType.Waiting)
                {
                    _haper[groep] = (h.Spelen, null);
                    return false;
                }

                GroepHervatter.Hervat(inner, namens);
                Bewaar(() => opslag().MeldDegraded(groep, "laggard", (long)wachttijd.TotalSeconds));
                _haper[groep] = (true, null);
                _foutGemeld.Remove(groep);
                log.LogInformation("Watch Together hervatte een groep na {Wachttijd} s wachten op een haperende deelnemer.", wachttijd.TotalSeconds);
                return true;
            }
        }
    }

    // shortcut: een slot per groep blijft bestaan na het einde van de groep (een paar bytes per groep); opruimen als groepen
    // ooit in grote aantallen komen en gaan.
    private Lock GroepSlot(Guid groep) => _groepSloten.GetOrAdd(groep, _ => new Lock());

    // Module uit: wat er nu gebeurt, ziet het journaal niet (joins, vertrek, verzoeken); na weer aanzetten is elke sessie
    // onbekend tot ze opnieuw via de decorator joint, zoals na ControleerSessies.
    private void Uit()
    {
        lock (_slot)
        {
            _leden.Clear();
            Wis();
        }
    }

    private void Wis()
    {
        _haper.Clear();
        _klaar.Clear();
    }

    // Een verzoek buiten het journaal: geen enkele groep heeft nog een zekere bedoeling "spelen".
    private void Onzeker()
    {
        foreach (var groep in _haper.Keys.ToArray())
        {
            _haper[groep] = (false, null);
        }
    }

    // Het verzoekjournaal (BOUWPLAN F1.8 regel WT-4): "spelen" alleen na Play, Unpause, NextItem, of Seek/Buffer vanuit Playing;
    // Pause, Stop en elk ander verzoek met een niet eenduidige bedoeling maken het onwaar (twijfel = niets doen).
    private void Journaal(string sessie, Guid groep, PlaybackRequestType soort, GroupStateType? voor, GroupStateType? na)
    {
        var (spelen, sinds) = _haper.GetValueOrDefault(groep);
        spelen = soort switch
        {
            PlaybackRequestType.Play or PlaybackRequestType.Unpause or PlaybackRequestType.NextItem => true,
            PlaybackRequestType.Seek => voor == GroupStateType.Playing,
            PlaybackRequestType.Buffer => voor == GroupStateType.Playing || (voor == GroupStateType.Waiting && spelen),
            PlaybackRequestType.Ready or PlaybackRequestType.Ping or PlaybackRequestType.SetRepeatMode
                or PlaybackRequestType.SetShuffleMode or PlaybackRequestType.IgnoreWait => spelen,
            _ => false,
        };
        switch (soort)
        {
            case PlaybackRequestType.Ready:
                _klaar.Add(sessie);
                break;
            case PlaybackRequestType.Buffer:
                _klaar.Remove(sessie);
                break;
            case PlaybackRequestType.Ping or PlaybackRequestType.SetRepeatMode or PlaybackRequestType.SetShuffleMode
                or PlaybackRequestType.IgnoreWait or PlaybackRequestType.Pause:
                break;
            default:
                // Upstream zet bij deze verzoeken iedereen weer op bufferen; wie klaar is, meldt opnieuw Ready.
                _klaar.ExceptWith(_leden.Where(p => p.Value.Groep == groep).Select(p => p.Key));
                break;
        }

        if (na == GroupStateType.Playing)
        {
            // In Playing buffert upstream niemand (ook na Unpause vanuit Paused, zonder nieuwe Ready's).
            _klaar.UnionWith(_leden.Where(p => p.Value.Groep == groep).Select(p => p.Key));
        }

        // De wachttijd begint bij de overgang naar Waiting; een stilstaande Waiting-periode houdt haar begintijd.
        _haper[groep] = (spelen, spelen && na == GroupStateType.Waiting ? (voor == GroupStateType.Waiting ? sinds : null) ?? klok.GetUtcNow() : null);
    }

    // Een join of vertrek maakt de bedoeling van de groep onzeker; de sessie is niet meer klaar.
    private void Vergeet(string sessie, Guid groep)
    {
        _klaar.Remove(sessie);
        _haper[groep] = (false, null);
    }

    public bool IsUserActive(Guid userId) => inner.IsUserActive(userId);

    public void ControleerSessies(SessionInfo? afgelopen)
    {
        lock (_slot)
        {
            if (afgelopen is not null)
            {
                _leden.Remove(afgelopen.Id);
                _klaar.Remove(afgelopen.Id);
            }

            if (schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
            {
                Bewaar(() => Controleer(afgelopen is null ? "reconcile" : "session_ended", afgelopen));
            }
            else
            {
                _leden.Clear();
                Wis();
            }
        }
    }

    /// <summary>
    /// B03-023: toetst elke sessie van een kind (of niet te beoordelen account) in een groep opnieuw met KindVeilig: binnen de
    /// toegangstijden, zelf op het lokale netwerk, en elke deelnemer bekend, bij het kind toegestaan en lokaal. Zit het kind
    /// niet meer veilig (toegangstijd voorbij, iemand wisselt naar VPN of extern, een volwassene werd kind, een onbekende
    /// deelnemer), dan gaat het via upstream-LeaveGroup uit de groep. De bewaking roept dit elke 30 s aan (eis: elke 60 s,
    /// uit de groep binnen 90 s).
    /// </summary>
    /// <returns>Per verwijderd account of de toegangstijd de reden was, voor de melding.</returns>
    public IReadOnlyList<(Guid Kind, bool Kijktijd)> BewaakKinderen()
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            return [];
        }

        lock (_slot)
        {
            var weg = new List<(Guid Kind, bool Kijktijd)>();
            foreach (var (id, (groep, gebruiker)) in _leden.ToArray())
            {
                var account = huishouden.Lees(gebruiker);
                if (account?.IsKind == false)
                {
                    continue;
                }

                var sessie = sessies.Sessions.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                if (sessie is not null && KindVeilig(sessie, account, groep, inner.GetGroup(sessie, groep)))
                {
                    continue;
                }

                if (sessie is not null)
                {
                    DeelnemerVerwijderaar.Verwijder(inner, sessie);
                    weg.Add((gebruiker, huishouden.BuitenToegangstijd(gebruiker)));
                }

                _leden.Remove(id);
            }

            if (weg.Count > 0)
            {
                log.LogInformation("Watch Together haalde {Aantal} sessie(s) van een kind uit een groep.", weg.Count);
                Bewaar(() => Controleer("reconcile", null));
            }

            return weg.Distinct().ToList();
        }
    }

    /// <summary>Alle bekende leden van alle groepen (groep, sessie), alleen voor de aantallen van de Hub-items.</summary>
    /// <returns>Per sessie de groep.</returns>
    public IReadOnlyList<(Guid Groep, string Sessie)> AlleLeden()
    {
        lock (_slot)
        {
            return _leden.Select(p => (p.Value.Groep, p.Key)).ToList();
        }
    }

    public bool IsLidSessie(string sessie)
    {
        lock (_slot)
        {
            return _leden.ContainsKey(sessie);
        }
    }

    public bool IsLid(Guid groep, Guid gebruiker)
    {
        lock (_slot)
        {
            return _leden.Values.Contains((groep, gebruiker));
        }
    }

    /// <summary>Het item waarmee de groep het laatst startte, voor de voorspelling van E19; null als de decorator geen start zag.</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <returns>Het item of null.</returns>
    public Guid? HuidigItem(Guid groep)
    {
        lock (_slot)
        {
            return _huidigItem.TryGetValue(groep, out var item) ? item : null;
        }
    }

    /// <summary>De bekende leden van een groep (sessie en account), alleen voor E8 en E9.</summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <returns>Per sessie het account.</returns>
    public IReadOnlyList<(string Sessie, Guid Gebruiker)> Leden(Guid groep)
    {
        lock (_slot)
        {
            return _leden.Where(p => p.Value.Groep == groep).Select(p => (p.Key, p.Value.Gebruiker)).ToList();
        }
    }

    /// <summary>
    /// E8: trekt eerst de open uitnodigingen in en schrijft de audit, en haalt daarna alle sessies van één account via
    /// upstream-LeaveGroup uit de groep; alles onder het slot, zodat een join via een open uitnodiging er niet tussen past.
    /// Faalt de opslag, dan volgt geen LeaveGroup (nooit een verwijdering zonder audit) en gaat de fout naar de aanroeper.
    /// </summary>
    /// <param name="groep">Groeps-ID.</param>
    /// <param name="actor">Wie verwijdert.</param>
    /// <param name="gebruiker">Account van de deelnemer.</param>
    /// <returns>Het aantal verwijderde sessies.</returns>
    public int Verwijder(Guid groep, Guid actor, Guid gebruiker)
    {
        lock (_slot)
        {
            opslag().NoteerVerwijdering(groep, actor, gebruiker, klok.GetUtcNow());
            var aantal = 0;
            foreach (var id in _leden.Where(p => p.Value == (groep, gebruiker)).Select(p => p.Key).ToArray())
            {
                if (sessies.Sessions.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) is { } sessie)
                {
                    DeelnemerVerwijderaar.Verwijder(inner, sessie);
                    aantal++;
                }

                _leden.Remove(id);
            }

            Bewaar(() => Controleer("reconcile", null));
            return aantal;
        }
    }

    // Fail-closed: zonder leesbare opslag of account ziet alleen een deelnemer de groep.
    private bool Zichtbaar(SessionInfo sessie, Guid groep, GroupInfoDto? info)
    {
        if (_leden.Values.Contains((groep, sessie.UserId))
            || info?.Participants?.Contains(sessie.UserName, StringComparer.Ordinal) == true)
        {
            return true;
        }

        try
        {
            var module = opslag();
            var meta = module.LeesMeta(groep, sessie.UserId);
            var account = huishouden.Lees(sessie.UserId);
            bool basis;
            if (account is null || account.IsKind)
            {
                // B03-023: een kind ziet huishouden/open alleen als iedereen erin bij hem mag (KindVeilig), en privé alleen met
                // een open uitnodiging van een verzorger of volwassen beheerder.
                basis = meta.Eigenaar || meta.Zichtbaarheid is "huishouden" or "open"
                    || module.Uitnodigingen(sessie.UserId, klok.GetUtcNow()).Any(u => u.Groep == groep && u.Status == "open"
                        && huishouden.MagBijKind(sessie.UserId, huishouden.Lees(u.Uitnodiger)));
            }
            else
            {
                // BG-11 (besluit regisseur, ronde 2): ook "open" geldt alleen voor volwaardige huishoudleden.
                basis = meta.Eigenaar || module.HeeftOpenUitnodiging(groep, sessie.UserId, klok.GetUtcNow())
                    || (meta.Zichtbaarheid is "huishouden" or "open" && (account.IsHuishouden || (account.IsBeheerder && !account.IsUitgeschakeld)));
            }

            return basis && KindVeilig(sessie, account, groep, info);
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            log.LogWarning("Watch Together kon de zichtbaarheid niet lezen; de groep blijft verborgen.");
            return false;
        }
    }

    /// <summary>
    /// B03-023: een kind zit alleen in een groep waarin elke deelnemer bekend is, bij hem mag (verzorger of volwassen
    /// beheerder) en via het lokale netwerk meedoet, en alleen binnen zijn toegangstijden. Een ander komt alleen bij een kind
    /// als hij bij dat kind mag en hij en het kind lokaal zijn. Een deelnemer buiten de eigen boekhouding (bijvoorbeeld na
    /// module uit en weer aan) telt als kind, tenzij een live sessie hem als volwassene aanwijst. VPN en extern nooit samen met een kind.
    /// </summary>
    private bool KindVeilig(SessionInfo sessie, WatchAccount? account, Guid groep, GroupInfoDto? info)
    {
        if (account is null)
        {
            return false;
        }

        var live = sessies.Sessions.ToArray();
        var leden = _leden.Where(p => p.Value.Groep == groep)
            .Select(p => (Sessie: live.FirstOrDefault(s => string.Equals(s.Id, p.Key, StringComparison.OrdinalIgnoreCase)), p.Value.Gebruiker)).ToList();
        var bekend = leden.Where(l => l.Sessie is not null).Select(l => l.Sessie!.UserName).ToHashSet(StringComparer.Ordinal);
        var vreemd = (info?.Participants ?? []).Where(n => !bekend.Contains(n)).ToList();
        var lokaal = huishouden.Netwerk(sessie.RemoteEndPoint) == "lan";
        if (account.IsKind)
        {
            // Zonder groepsinformatie (upstream weigert de wachtrij, of de groep is weg) is de groep niet te beoordelen.
            return info is not null && lokaal && !huishouden.BuitenToegangstijd(account.Id) && vreemd.Count == 0
                && leden.All(l => l.Sessie is not null && huishouden.MagBijKind(account.Id, huishouden.Lees(l.Gebruiker))
                    && huishouden.Netwerk(l.Sessie.RemoteEndPoint) == "lan");
        }

        if (vreemd.Any(n => live.FirstOrDefault(s => string.Equals(s.UserName, n, StringComparison.Ordinal)) is not { } s
            || huishouden.Lees(s.UserId)?.IsKind != false))
        {
            return false;
        }

        var kinderen = leden.Where(l => huishouden.Lees(l.Gebruiker)?.IsKind != false).ToList();
        return kinderen.Count == 0 || (lokaal && kinderen.All(k => k.Sessie is not null
            && huishouden.Netwerk(k.Sessie.RemoteEndPoint) == "lan" && huishouden.MagBijKind(k.Gebruiker, account)));
    }

    private void Controleer(string reden, SessionInfo? aanleiding)
    {
        var module = opslag();
        var nu = klok.GetUtcNow();
        var live = sessies.Sessions.Where(s => s.UserId != Guid.Empty).ToArray();
        foreach (var id in module.Actief())
        {
            // GetGroup past bibliotheekrechten toe. Eén geweigerde waarnemer bewijst geen einde.
            if ((aanleiding is not null && inner.GetGroup(aanleiding, id) is not null)
                || live.Any(s => inner.GetGroup(s, id) is not null)
                || live.Any(s => _leden.TryGetValue(s.Id, out var lid) && lid == (id, s.UserId) && inner.IsUserActive(s.UserId)))
            {
                continue;
            }

            module.Beeindig(id, reden, nu);
            foreach (var sleutel in _leden.Where(p => p.Value.Groep == id).Select(p => p.Key).ToArray())
            {
                _leden.Remove(sleutel);
            }
        }

        module.VerzendEnRuimOp(nu);
    }

    private void Bewaar(Action werk)
    {
        try
        {
            werk();
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            // De upstream-mutatie is uitgevoerd. Een mislukte waarneming mag het afspelen niet onderbreken.
            log.LogWarning("Watch Together kon de groepsmetadata niet bijwerken.");
        }
    }
}
