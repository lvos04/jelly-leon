using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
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

    public GroupInfoDto NewGroup(SessionInfo session, NewGroupRequest request, CancellationToken cancellationToken)
    {
        if (!schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            return inner.NewGroup(session, request, cancellationToken);
        }

        lock (_slot)
        {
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
            inner.JoinGroup(session, request, cancellationToken);
            return;
        }

        lock (_slot)
        {
            // Zichtbaarheid hangt niet af van bibliotheekrechten: anders zou SyncPlayLibraryAccessDeniedUpdate het bestaan verraden.
            if (!Zichtbaar(session, request.GroupId, inner.GetGroup(session, request.GroupId)))
            {
                log.LogInformation("Watch Together weigerde een join op een niet-zichtbare groep.");
                _ = sessies.SendSyncPlayGroupUpdate(session.Id, new SyncPlayGroupDoesNotExistUpdate(Guid.Empty, string.Empty), CancellationToken.None);
                return;
            }

            inner.JoinGroup(session, request, cancellationToken);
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
            inner.LeaveGroup(session, request, cancellationToken);
            return;
        }

        lock (_slot)
        {
            inner.LeaveGroup(session, request, cancellationToken);
            _leden.Remove(session.Id);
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
    public void HandleRequest(SessionInfo session, IGroupPlaybackRequest request, CancellationToken cancellationToken) =>
        inner.HandleRequest(session, request, cancellationToken);
    public bool IsUserActive(Guid userId) => inner.IsUserActive(userId);

    public void ControleerSessies(SessionInfo? afgelopen)
    {
        lock (_slot)
        {
            if (afgelopen is not null)
            {
                _leden.Remove(afgelopen.Id);
            }

            if (schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
            {
                Bewaar(() => Controleer(afgelopen is null ? "reconcile" : "session_ended", afgelopen));
            }
            else
            {
                _leden.Clear();
            }
        }
    }

    public bool IsLid(Guid groep, Guid gebruiker)
    {
        lock (_slot)
        {
            return _leden.Values.Contains((groep, gebruiker));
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
            if (meta.Eigenaar || module.HeeftOpenUitnodiging(groep, sessie.UserId, klok.GetUtcNow()))
            {
                return true;
            }

            // BG-11 (besluit regisseur, ronde 2): ook "open" geldt alleen voor volwaardige huishoudleden; gasten, verborgen
            // gebruikers en kinderen zonder verzorger zien niets (de verzorgerrelatie volgt in S-G3-18).
            return meta.Zichtbaarheid is "huishouden" or "open" && huishouden.Lees(sessie.UserId) is { } account
                && (account.IsHuishouden || (account.IsBeheerder && !account.IsKind && !account.IsUitgeschakeld));
        }
        catch (Exception fout) when (fout is JlException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            log.LogWarning("Watch Together kon de zichtbaarheid niet lezen; de groep blijft verborgen.");
            return false;
        }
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
