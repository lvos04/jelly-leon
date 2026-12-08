using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.SyncPlay;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>Gebruikersroutes en de beheeractie van WT-1. Alle autorisatie loopt door de routepijplijn.</summary>
[Route("media/v1/watch")]
public sealed class WatchController(IServiceProvider services) : ControllerBase
{
    private SessieIdentiteit Wie => JlContext.Van(HttpContext).Sessie!;
    private ISyncPlayManager Manager => services.GetService<ISyncPlayManager>() ?? throw Fouten.AfhankelijkheidOnbeschikbaar("syncplay");
    private WatchTogetherModule Module => services.GetRequiredService<WatchTogetherModule>();
    private DateTimeOffset Nu => services.GetRequiredService<TimeProvider>().GetUtcNow();
    private FollowController Volg => services.GetRequiredService<FollowController>();
    private WatchHuishouden Huishouden => services.GetRequiredService<WatchHuishouden>();
    private bool IsVolwassenBeheerder => Wie.IsBeheerder && !Wie.IsKid;

    /// <summary>Geeft de actuele zelftest en de werkelijk beschikbare functies.</summary>
    /// <returns>De mogelijkheden van deze moduleversie.</returns>
    [HttpGet("capabilities")]
    [JlRoute("watch.capabilities")]
    public IActionResult Capabilities()
    {
        var (actief, status) = services.GetRequiredService<WatchBewaking>().Meet();
        return JlResult.Ok(new JsonObject
        {
            ["schema_version"] = "1.0", ["plugin_version"] = ForkInfo.GetMetadata("JellyLeon.ForkVersion"),
            ["jellyfin_version"] = ForkInfo.GetMetadata("JellyLeon.JellyfinVersion"), ["decorator_active"] = actief,
            ["health"] = status, ["observed_at"] = Outbox.Iso(Nu),
            ["features"] = new JsonObject
            {
                ["privacy"] = actief, ["invites"] = actief, ["laggard_policy"] = actief ? "plugin" : "uit", ["follow_mode"] = actief,
                ["telemetry"] = actief, ["sync_seed"] = services.GetRequiredService<IModuleSwitches>().SyncSeedAan, ["chat"] = false, ["reactions"] = false, ["external"] = "uit",
                ["admission"] = services.GetRequiredService<IModuleSwitches>().Toelating.Admission,
            },
            ["limits"] = new JsonObject { ["max_participants"] = services.GetRequiredService<IModuleSwitches>().Toelating.MaxParticipants },
        });
    }

    /// <summary>Geeft een pagina uit de upstream-lijst voor deze gebruiker.</summary>
    /// <returns>Zichtbare groepen, oplopend op hun vaste ID.</returns>
    [HttpGet("groups")]
    [JlRoute("watch.groups")]
    public IActionResult Groepen()
    {
        var account = Wie.GebruikerId!.Value;
        if (!Wie.MagSyncPlay && !Manager.IsUserActive(account))
        {
            throw Fouten.Verboden("syncplay_access");
        }

        var limiet = 50;
        if (Request.Query.TryGetValue("limit", out var l)
            && (!int.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out limiet) || limiet is < 1 or > 200))
        {
            throw Fouten.Validatie(("limit", "bereik", "Kies een paginagrootte van 1 tot 200."));
        }

        var na = Guid.Empty;
        if (Request.Query.TryGetValue("cursor", out var c) && !Guid.TryParseExact(c, "D", out na))
        {
            throw Fouten.Validatie(("cursor", "formaat", "Gebruik de cursor van de vorige pagina."));
        }

        var sessie = EigenSessie(account);
        var pagina = Manager.ListGroups(sessie, new ListGroupsRequest())
            .Where(g => g.GroupId.CompareTo(na) > 0).OrderBy(g => g.GroupId).Take(limiet + 1).ToList();
        var items = new JsonArray();
        foreach (var groep in pagina.Take(limiet))
        {
            var meta = Module.LeesMeta(groep.GroupId, account);
            items.Add(new JsonObject
            {
                ["group_id"] = groep.GroupId.ToString(), ["name"] = groep.GroupName, ["state"] = groep.State.ToString(),
                ["visibility"] = meta.Zichtbaarheid, ["is_owner"] = meta.Eigenaar, ["etag"] = meta.Etag,
                ["is_member"] = IsLid(groep, sessie, account), ["invited"] = Module.HeeftOpenUitnodiging(groep.GroupId, account, Nu), ["participants_count"] = groep.Participants.Count,
                ["followers_count"] = Volg.Aantal(groep.GroupId), ["sync_quality"] = null,
            });
        }

        return JlResult.Ok(new JsonObject { ["items"] = items, ["next_cursor"] = pagina.Count > limiet ? pagina[limiet - 1].GroupId.ToString() : null });
    }

    /// <summary>Toont de deelnemers van een groep aan een lid of volwassen beheerder.</summary>
    /// <param name="id">Groeps-ID.</param>
    /// <returns>Diagnose met uitsluitend bekende gegevens.</returns>
    [HttpGet("groups/{id}/diagnostics")]
    [JlRoute("watch.diagnostics")]
    public IActionResult Diagnose(string id)
    {
        var account = Wie.GebruikerId!.Value;
        var isBeheerder = Wie.IsBeheerder && !Wie.IsKid;
        if (!Guid.TryParse(id, out var groepId)
            || (!isBeheerder && (services.GetService<ISyncPlayManager>() is not WatchDecorator decorator || !decorator.IsLid(groepId, account))))
        {
            throw Fouten.NietGevonden();
        }

        var sessie = EigenSessie(account);
        if (Manager.GetGroup(sessie, groepId) is not { } groep
            || (!isBeheerder && !IsLid(groep, sessie, account)))
        {
            throw Fouten.NietGevonden();
        }

        var deelnemers = new JsonArray();
        var leden = Manager is WatchDecorator d ? d.Leden(groepId) : [];
        var toelating = services.GetRequiredService<WatchToelating>();
        foreach (var naam in groep.Participants)
        {
            var lidSessie = services.GetRequiredService<ISessionManager>().Sessions
                .FirstOrDefault(s => string.Equals(s.UserName, naam, StringComparison.Ordinal) && leden.Any(l => l.Gebruiker == s.UserId));
            var lid = (Guid?)lidSessie?.UserId;
            var (methode, redenen, versneller, lane) = lidSessie is null ? ("onbekend", [], "onbekend", "onbekend") : toelating.Diagnose(lidSessie.Id);
            deelnemers.Add(new JsonObject
            {
                ["participant_id"] = lid is Guid u ? Module.DeelnemerId(u) : null, ["display_name"] = naam, ["is_self"] = string.Equals(naam, sessie.UserName, StringComparison.Ordinal),
                ["network"] = "onbekend", ["ping_ms"] = null, ["drift_ms"] = null,
                ["state"] = "onbekend", ["play_method"] = methode, ["transcode_reasons"] = new JsonArray([.. redenen.Select(r => (JsonNode?)JsonValue.Create(r))]),
                ["hw_accel"] = versneller, ["lane"] = lane,
            });
        }

        var volgers = new JsonArray();
        foreach (var v in Volg.Volgers(groepId))
        {
            volgers.Add(new JsonObject
            {
                ["participant_id"] = Module.DeelnemerId(v.Gebruiker), ["display_name"] = Huishouden.Lees(v.Gebruiker)?.Naam, ["is_self"] = v.Gebruiker == account,
                ["label"] = FollowController.Label, ["status"] = v.Status,
            });
        }

        return JlResult.Ok(new JsonObject { ["group_id"] = groepId.ToString(), ["observed_at"] = Outbox.Iso(Nu), ["participants"] = deelnemers, ["followers"] = volgers });
    }

    /// <summary>E19: voorspelling per deelnemer en capaciteitsadvies voor de groepstart; alleen lezen.</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <returns>Het advies; <c>blocked</c> alleen met de opt-in <c>Admission=blokkeren</c>. Queryparameter <c>item_id</c> (optioneel): voorspel dit item, ook vóór de start.</returns>
    [HttpGet("groups/{groupId}/admission")]
    [JlRoute("watch.admission")]
    public IActionResult Toelating(string groupId)
    {
        Guid? item = null;
        if (Request.Query.TryGetValue("item_id", out var i))
        {
            item = Guid.TryParse(i, out var g) ? g : throw Fouten.Validatie(("item_id", "formaat", "Gebruik een item-ID als uuid."));
        }

        var (_, groep) = ZichtbareGroep(groupId, privacyVereist: false);
        return JlResult.Ok(services.GetRequiredService<WatchToelating>().Toelating(groep.GroupId, item));
    }

    /// <summary>E3: zichtbaarheid en haperbeleid van een groep, door de eigenaar of een volwassen beheerder.</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <returns>De volledige metadata met de nieuwe ETag.</returns>
    [HttpPut("groups/{groupId}/meta")]
    [JlRoute("watch.meta.put")]
    public IActionResult ZetMeta(string groupId)
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var zichtbaarheid = Keuze(lezer, "visibility", ["open", "huishouden", "prive"]);
        var beleid = lezer.Node("laggard_policy", false) is null ? null : OptioneleKeuze(lezer, "laggard_policy", ["wachten", "doorgaan_na_wachttijd"]);
        var wachttijd = lezer.Geheel("laggard_grace_seconds", false, 3, 25);
        lezer.Klaar();
        var (account, groep) = ZichtbareGroep(groupId, privacyVereist: true);
        var huidig = Module.LeesMeta(groep.GroupId, account);
        if (!huidig.Eigenaar && !IsVolwassenBeheerder)
        {
            throw Fouten.Verboden("not_group_owner");
        }

        if (zichtbaarheid == "open" && Decorator!.Leden(groep.GroupId).Any(l => Huishouden.Lees(l.Gebruiker)?.IsKind != false))
        {
            throw Fouten.Validatie(("visibility", "kind_in_groep", "Een groep met een kind kan niet open zijn."));
        }

        var meta = Module.ZetMeta(groep.GroupId, account, context.IfMatch!, zichtbaarheid!, beleid ?? huidig.Beleid, wachttijd ?? huidig.Wachttijd, Nu);
        return JlResult.Ok(new JsonObject
        {
            ["group_id"] = groep.GroupId.ToString(), ["visibility"] = meta.Zichtbaarheid, ["laggard_policy"] = meta.Beleid,
            ["laggard_grace_seconds"] = meta.Wachttijd, ["is_owner"] = meta.Eigenaar, ["etag"] = meta.Etag,
        }, meta.Etag);
    }

    /// <summary>E4: nodigt bestaande, niet-verborgen huishoudgebruikers uit; elke andere ID krijgt dezelfde reden.</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <returns>201 met de uitnodigingen en de overgeslagen ID's.</returns>
    [HttpPost("groups/{groupId}/invites")]
    [JlRoute("watch.invites.create")]
    public async Task<IActionResult> Nodig(string groupId)
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var ids = new List<Guid>();
        if (lezer.Node("user_ids", true) is { } lijst)
        {
            if (lijst is not JsonArray rij || rij.Count is < 1 or > MaxGenodigden)
            {
                lezer.Fout("user_ids", "aantal", $"Verwacht 1 tot {MaxGenodigden} gebruikers-ID's.");
            }
            else
            {
                foreach (var item in rij)
                {
                    if (item?.GetValueKind() == System.Text.Json.JsonValueKind.String && Guid.TryParse(item.GetValue<string>(), out var id))
                    {
                        ids.Add(id);
                    }
                    else
                    {
                        lezer.Fout("user_ids", "formaat", "Verwacht UUID's.");
                        break;
                    }
                }
            }
        }

        var minuten = lezer.Geheel("expires_in_minutes", false, 5, 1440) ?? 120;
        var melden = lezer.Bool("notify", false) ?? true;
        lezer.Klaar();
        var uitnodiger = Wie.GebruikerId!.Value;
        if (Wie.IsKid)
        {
            throw Fouten.Verboden("kid_cannot_invite");
        }

        if (services.GetRequiredService<IModuleSwitches>().IsGast(uitnodiger))
        {
            throw Fouten.Verboden("guest_cannot_invite");
        }

        var (account, groep) = ZichtbareGroep(groupId, privacyVereist: true);
        if (!Module.LeesMeta(groep.GroupId, account).Eigenaar && !IsLid(groep, EigenSessie(account), account))
        {
            throw Fouten.NietGevonden();
        }

        // Een lid uitnodigen kan niet: een open uitnodiging zou een verwijderd lid via E8 weer binnenlaten.
        var leden = Decorator!.Leden(groep.GroupId).Select(l => l.Gebruiker).ToHashSet();
        var geldig = new List<Guid>();
        var overgeslagen = new JsonArray();
        var ik = Huishouden.Lees(account);
        foreach (var id in ids.Distinct())
        {
            // Eén reden voor elk geval (bestaat niet, verborgen, gast, kind zonder deze verzorger, uitgeschakeld, geen SyncPlay,
            // zelf, al lid): geen orakel. Een kind mag alleen door een verzorger of volwassen beheerder worden uitgenodigd (B03-023).
            if (id != account && !leden.Contains(id) && Huishouden.Lees(id) is { } genodigde && genodigde.SyncPlay != "None"
                && (genodigde.IsHuishouden || (genodigde is { IsKind: true, IsGast: false, IsVerborgen: false, IsUitgeschakeld: false }
                    && Huishouden.MagBijKind(id, ik))))
            {
                geldig.Add(id);
            }
            else
            {
                overgeslagen.Add(new JsonObject { ["user_id"] = id.ToString(), ["reason"] = "niet_uitnodigbaar" });
            }
        }

        var uitnodigingen = new JsonArray();
        var resultaat = geldig.Count == 0 ? [] : Module.Nodig(groep.GroupId, account, geldig, minuten, Nu);
        foreach (var (u, nieuw) in resultaat)
        {
            var gemeld = nieuw && melden
                ? await services.GetRequiredService<InviteNotifier>().Meld(u.Genodigde, Wie.Gebruikersnaam ?? "Iemand").ConfigureAwait(false)
                : 0;
            uitnodigingen.Add(new JsonObject
            {
                ["invite_id"] = u.Id.ToString(), ["group_id"] = u.Groep.ToString(), ["user_id"] = u.Genodigde.ToString(),
                ["status"] = u.Status, ["expires_at"] = Outbox.Iso(u.Verloopt), ["notified_sessions"] = gemeld,
            });
        }

        return new JlResult(201, new JsonObject { ["invites"] = uitnodigingen, ["skipped"] = overgeslagen });
    }

    /// <summary>E5: trekt een openstaande uitnodiging in (uitnodiger of eigenaar).</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <param name="inviteId">Uitnodigings-ID.</param>
    /// <returns>De nieuwe status.</returns>
    [HttpDelete("groups/{groupId}/invites/{inviteId}")]
    [JlRoute("watch.invites.revoke")]
    public IActionResult TrekIn(string groupId, string inviteId)
    {
        var account = Wie.GebruikerId!.Value;
        if (!Guid.TryParse(groupId, out var groep) || !Guid.TryParse(inviteId, out var id) || Module.Uitnodiging(id, Nu) is not { } u
            || u.Groep != groep || (u.Uitnodiger != account && !Module.LeesMeta(groep, account).Eigenaar))
        {
            throw Fouten.NietGevonden();
        }

        return Afhandelen(u, "ingetrokken", account, "invite_revoked");
    }

    /// <summary>E6: de uitnodigingen aan de aanvrager.</summary>
    /// <returns>Nieuwste eerst, met de actuele status.</returns>
    [HttpGet("invites")]
    [JlRoute("watch.invites.list")]
    public IActionResult Uitnodigingen()
    {
        var account = Wie.GebruikerId!.Value;
        var sessie = EigenSessie(account);
        var items = new JsonArray();
        foreach (var u in Module.Uitnodigingen(account, Nu))
        {
            // B03-023: een kind ziet alleen uitnodigingen van wie (nog) bij hem mag.
            if (Wie.IsKid && !Huishouden.MagBijKind(account, Huishouden.Lees(u.Uitnodiger)))
            {
                continue;
            }

            items.Add(new JsonObject
            {
                ["invite_id"] = u.Id.ToString(), ["group_id"] = u.Groep.ToString(),
                ["group_name"] = u.Status == "open" ? Manager.GetGroup(sessie, u.Groep)?.GroupName : null,
                ["from"] = new JsonObject { ["display_name"] = Huishouden.Lees(u.Uitnodiger)?.Naam },
                ["expires_at"] = Outbox.Iso(u.Verloopt), ["status"] = u.Status,
            });
        }

        return JlResult.Ok(new JsonObject { ["items"] = items });
    }

    /// <summary>E7: de genodigde wijst af. Accepteren is gewoon joinen via upstream.</summary>
    /// <param name="inviteId">Uitnodigings-ID.</param>
    /// <returns>De nieuwe status.</returns>
    [HttpPost("invites/{inviteId}/decline")]
    [JlRoute("watch.invites.decline")]
    public IActionResult WijsAf(string inviteId)
    {
        var account = Wie.GebruikerId!.Value;
        if (!Guid.TryParse(inviteId, out var id) || Module.Uitnodiging(id, Nu) is not { } u || u.Genodigde != account)
        {
            throw Fouten.NietGevonden();
        }

        // Alleen bij een open uitnodiging (groep nog zichtbaar) mag het antwoord zeggen dat de groep beëindigd is; anders
        // hangt het antwoord niet af van het bestaan van de groep (geen bestaansorakel).
        if (u.Status == "open" && Module.IsBeeindigd(u.Groep))
        {
            throw Fouten.Conflict("group_ended");
        }

        return Afhandelen(u, "afgewezen", account, "invite_declined");
    }

    /// <summary>E8: de eigenaar of een volwassen beheerder haalt een deelnemer via upstream-LeaveGroup uit de groep.</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <param name="participantId">Deelnemer-ID uit E9.</param>
    /// <returns>202 met de status verwijderd.</returns>
    [HttpPost("groups/{groupId}/participants/{participantId}/remove")]
    [JlRoute("watch.participants.remove")]
    public IActionResult VerwijderDeelnemer(string groupId, string participantId)
    {
        var (account, groep) = ZichtbareGroep(groupId, privacyVereist: true);
        if (!Module.LeesMeta(groep.GroupId, account).Eigenaar && !IsVolwassenBeheerder)
        {
            throw Fouten.Verboden("not_group_owner");
        }

        var deelnemer = Decorator!.Leden(groep.GroupId).Select(l => l.Gebruiker).Distinct()
            .FirstOrDefault(u => string.Equals(Module.DeelnemerId(u), participantId, StringComparison.Ordinal));
        if (deelnemer == Guid.Empty)
        {
            throw Fouten.NietGevonden();
        }

        Decorator.Verwijder(groep.GroupId, account, deelnemer);
        return new JlResult(202, new JsonObject { ["participant_id"] = participantId, ["status"] = "verwijderd" });
    }

    /// <summary>E11: eigen sessies met mediabesturing buiten elke groep, die een groep kunnen volgen.</summary>
    /// <returns>De sessies van de aanvrager.</returns>
    [HttpGet("sessions/followable")]
    [JlRoute("watch.followable")]
    public IActionResult Volgbaar()
    {
        var items = new JsonArray();
        foreach (var s in Volg.Volgbaar(Wie.GebruikerId!.Value))
        {
            items.Add(new JsonObject { ["session_id"] = s.Sessie, ["device_name"] = s.Apparaat, ["client"] = s.Client, ["following_group_id"] = s.Groep?.ToString() });
        }

        return JlResult.Ok(new JsonObject { ["items"] = items });
    }

    /// <summary>E12: koppelt een eigen sessie als volger aan een groep waar de aanvrager lid van is.</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <returns>201 met de koppeling.</returns>
    [HttpPost("groups/{groupId}/followers")]
    [JlRoute("watch.followers.add")]
    public IActionResult KoppelVolger(string groupId)
    {
        var lezer = new BodyLezer(JlContext.Van(HttpContext).Body);
        var sessie = lezer.Tekst("session_id", true, 64);
        lezer.Klaar();
        var (account, groep) = ZichtbareGroep(groupId, privacyVereist: true);
        if (Decorator is not { } decorator || !decorator.IsLid(groep.GroupId, account))
        {
            throw Fouten.NietGevonden();
        }

        return new JlResult(201, VolgerJson(Volg.Koppel(groep.GroupId, sessie!, account, Wie.ApparaatId)));
    }

    /// <summary>E13: koppelt een volger los (eigenaar van de sessie of de groepseigenaar).</summary>
    /// <param name="groupId">Groeps-ID.</param>
    /// <param name="sessionId">Sessie-ID van de volger.</param>
    /// <returns>De gestopte koppeling.</returns>
    [HttpDelete("groups/{groupId}/followers/{sessionId}")]
    [JlRoute("watch.followers.remove")]
    public IActionResult OntkoppelVolger(string groupId, string sessionId)
    {
        var (account, groep) = ZichtbareGroep(groupId, privacyVereist: true);
        return JlResult.Ok(VolgerJson(Volg.Ontkoppel(groep.GroupId, sessionId, account, Module.LeesMeta(groep.GroupId, account).Eigenaar)));
    }

    private static JsonObject VolgerJson(VolgerInfo v) =>
        new() { ["group_id"] = v.Groep.ToString(), ["session_id"] = v.Sessie, ["status"] = v.Status, ["label"] = FollowController.Label };

    /// <summary>E16: alleen-lezen rechtencontrole. De module wijzigt nooit UserPolicy of serverinstellingen.</summary>
    /// <returns>Server-, decorator- en gebruikersbevindingen.</returns>
    [HttpGet("admin/rights-check")]
    [JlRoute("watch.rights_check")]
    public IActionResult Rechtencontrole()
    {
        var (actief, status) = services.GetRequiredService<WatchBewaking>().Meet();
        var netwerk = Huishouden.Netwerk();
        var gebruikers = new JsonArray();
        foreach (var a in Huishouden.Alle())
        {
            var bevindingen = new JsonArray();
            if (a.IsKind && a.SyncPlay == "CreateAndJoinGroups")
            {
                bevindingen.Add(Bevinding("kid_can_create_groups", "waarschuwing", "Zet SyncPlay voor dit kind in het Jellyfin-dashboard op 'Alleen deelnemen' of 'Geen'."));
            }

            if (a.IsGast && a.OpAfstand && a.BitrateOpAfstand is null or 0)
            {
                bevindingen.Add(Bevinding("guest_remote_without_bitrate_limit", "waarschuwing", "Stel voor deze gast in het Jellyfin-dashboard een bitratelimiet voor externe verbindingen in."));
            }

            if (!actief && (a.IsKind || a.IsGast) && a.SyncPlay != "None")
            {
                bevindingen.Add(Bevinding("privacy_inactive_set_syncplay_none", "kritiek", "Privé-groepen werken niet. Zet in het Jellyfin-dashboard SyncPlay voor dit account op Geen."));
            }

            gebruikers.Add(new JsonObject
            {
                ["user_id"] = a.Id.ToString(), ["display_name"] = a.Naam, ["syncplay_access"] = a.SyncPlay, ["is_kid"] = a.IsKind,
                ["is_guest"] = a.IsGast, ["remote_access"] = a.OpAfstand, ["remote_bitrate_limit_kbps"] = a.BitrateOpAfstand is > 0 and var b ? b / 1000 : null,
                ["findings"] = bevindingen,
            });
        }

        return JlResult.Ok(new JsonObject
        {
            ["generated_at"] = Outbox.Iso(Nu),
            ["server"] = new JsonObject
            {
                ["enable_remote_access"] = netwerk?.OpAfstand, ["remote_ip_filter"] = netwerk?.Filter ?? "onbekend",
                ["local_network_subnets_contains_vpn"] = netwerk?.VpnInLan, ["observed_source_ip_class"] = "onbekend",
            },
            ["selftest"] = new JsonObject { ["anonymous_stream_routes"] = "onbekend", ["checked_at"] = null },
            ["external_mode"] = "uit",
            ["tailscale_acl_precondition"] = new JsonObject { ["status"] = "niet_te_verifieren", ["confirmed_by_admin"] = false },
            ["decorator"] = new JsonObject { ["active"] = actief, ["health"] = status },
            ["users"] = gebruikers,
            ["mediaguard"] = new JsonObject { ["status"] = "onbekend", ["hold_active"] = null, ["observed_at"] = null },
        });
    }

    /// <summary>E17: aantallen en toestanden voor het dashboard (S-G4-44). Geen namen, apparaten, titels of adressen.</summary>
    /// <returns>De aggregaten van de module.</returns>
    [HttpGet("admin/overview")]
    [JlRoute("watch.overview")]
    public IActionResult Overzicht()
    {
        var item = Module.Items(WatchTogetherModule.StatsType, Nu)[0];
        item.Remove("id");
        item.Remove("type");
        return JlResult.Ok(item);
    }

    /// <summary>De beheerinstellingen van Watch Together (alleen opties uit F1.7), met ETag. Wijzigt nooit een UserPolicy.</summary>
    /// <returns>De instellingen.</returns>
    [HttpGet("admin/settings")]
    [JlRoute("watch.settings.get")]
    public IActionResult Instellingen()
    {
        var w = services.GetRequiredService<IModuleSwitches>().LeesWatch();
        return JlResult.Ok(InstellingenJson(w), w.Etag);
    }

    /// <summary>Wijzigt de beheerinstellingen (If-Match en Idempotency-Key verplicht). Een ontbrekend veld blijft zoals het was.</summary>
    /// <returns>De nieuwe instellingen.</returns>
    [HttpPut("admin/settings")]
    [JlRoute("watch.settings.put")]
    public IActionResult InstellingenZet()
    {
        var schakelaars = services.GetRequiredService<IModuleSwitches>();
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var huidig = schakelaars.LeesWatch();
        var admission = OptioneleKeuze(lezer, "admission", ["waarschuwen", "blokkeren"]);
        var max = lezer.Geheel("max_participants", false, 2, 20);
        var vast = lezer.Geheel("group_pause_lane_hold_minutes", false, 0, 120);
        var uren = lezer.Geheel("group_meta_retention_hours", false, 1, 72);
        var zaad = lezer.Bool("sync_seed_enabled", false);
        var beleid = OptioneleKeuze(lezer, "laggard_policy", ["wachten", "doorgaan_na_wachttijd"]);
        var tijd = lezer.Geheel("laggard_grace_seconds", false, 3, 25);
        var gasten = Uuids(lezer, "guest_user_ids", 100);
        var kinderen = lezer.Node("kid_guardians", false);
        var kids = huidig.Kids;
        if (kinderen is JsonArray lijst && lijst.Count <= 100)
        {
            kids = [.. lijst.Select(k => (k as JsonObject) is { } o ? Kind(o, lezer) : (Guid.Empty, []))];
        }
        else if (kinderen is not null)
        {
            lezer.Fout("kid_guardians", "type", "Verwacht een lijst van hooguit 100 kinderen.");
        }

        lezer.Klaar();
        if (!string.Equals(context.IfMatch, huidig.Etag, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(huidig.Etag);
        }

        var nieuw = new WatchInstellingen(admission ?? huidig.Admission, max ?? huidig.MaxParticipants, vast ?? huidig.LaneHoldMinutes, uren ?? huidig.RetentionHours,
            zaad ?? huidig.SyncSeed, beleid ?? huidig.LaggardPolicy, tijd ?? huidig.LaggardGraceSeconds, gasten ?? huidig.Guests, kids);
        schakelaars.ZetWatch(nieuw);
        var opgeslagen = schakelaars.LeesWatch();
        return JlResult.Ok(InstellingenJson(opgeslagen), opgeslagen.Etag);
    }

    private static string? OptioneleKeuze(BodyLezer lezer, string naam, string[] toegestaan)
    {
        var waarde = lezer.Tekst(naam, false, 32);
        if (waarde is not null && !toegestaan.Contains(waarde))
        {
            lezer.Fout(naam, "waarde", "Kies een van: " + string.Join(", ", toegestaan) + ".");
            return null;
        }

        return waarde;
    }

    private static (Guid, Guid[]) Kind(JsonObject o, BodyLezer buiten)
    {
        var lezer = new BodyLezer(o);
        var kind = Uuid(lezer, "kid_user_id");
        var verzorgers = Uuids(lezer, "guardian_user_ids", 100);
        try
        {
            lezer.Klaar();
        }
        catch (JlException)
        {
            buiten.Fout("kid_guardians", "waarde", "Elk kind heeft een kid_user_id en een lijst guardian_user_ids.");
        }

        return (kind ?? Guid.Empty, verzorgers ?? []);
    }

    private static Guid[]? Uuids(BodyLezer lezer, string naam, int max)
    {
        var node = lezer.Node(naam, false);
        if (node is null)
        {
            return null;
        }

        if (node is not JsonArray lijst || lijst.Count > max
            || lijst.Any(n => n is not JsonValue w || !w.TryGetValue<string>(out var t) || t.Length != 36 || !Guid.TryParseExact(t, "D", out _)))
        {
            lezer.Fout(naam, "waarde", $"Verwacht een lijst van hooguit {max} UUID's.");
            return null;
        }

        return [.. lijst.Select(n => Guid.Parse(n!.GetValue<string>())).Distinct()];
    }

    private static JsonObject InstellingenJson(WatchInstellingen w) => new()
    {
        ["admission"] = w.Admission, ["max_participants"] = w.MaxParticipants, ["group_pause_lane_hold_minutes"] = w.LaneHoldMinutes,
        ["group_meta_retention_hours"] = w.RetentionHours, ["sync_seed_enabled"] = w.SyncSeed, ["laggard_policy"] = w.LaggardPolicy,
        ["laggard_grace_seconds"] = w.LaggardGraceSeconds,
        ["guest_user_ids"] = new JsonArray([.. w.Guests.Select(g => (JsonNode)g.ToString())]),
        ["kid_guardians"] = new JsonArray([.. w.Kids.Select(k => (JsonNode)new JsonObject
            { ["kid_user_id"] = k.Kind.ToString(), ["guardian_user_ids"] = new JsonArray([.. k.Verzorgers.Select(g => (JsonNode)g.ToString())]) })]),
    };

    /// <summary>Neemt één geaggregeerd driftvenster van een groepslid aan (E10): alleen aantallen en tijden.</summary>
    /// <returns>204; een herhaalde window_id geeft hetzelfde antwoord zonder tweede rij.</returns>
    [HttpPost("telemetry")]
    [JlRoute("watch.telemetry")]
    public IActionResult Telemetrie()
    {
        var context = JlContext.Van(HttpContext);
        var lezer = new BodyLezer(context.Body);
        var groep = Uuid(lezer, "group_id");
        var venster = Uuid(lezer, "window_id");
        var startTekst = lezer.Tekst("window_started_at", true, 40);
        var vensterS = lezer.Geheel("window_s", true, 1, 60);
        var samples = lezer.Geheel("samples", true, 0, 1000);
        var drift = Object(lezer, "drift_ms");
        var p50 = drift?.Geheel("p50", true, 0, MaxDrift);
        var p95 = drift?.Geheel("p95", true, 0, MaxDrift);
        var max = drift?.Geheel("max", true, 0, MaxDrift);
        drift?.Klaar();
        var correcties = Object(lezer, "corrections");
        var snelheid = correcties?.Geheel("speed", true, 0, 1000);
        var sprong = correcties?.Geheel("skip", true, 0, 1000);
        correcties?.Klaar();
        var buffer = lezer.Geheel("buffer_events", true, 0, 1000);
        var speler = Keuze(lezer, "player", ["htmlvideoplayer", "htmlaudioplayer", "mpv", "onbekend"]);
        var zaad = Keuze(lezer, "settings_seed", ["wt-1", "user", "none"]);
        DateTimeOffset start = default;
        if (startTekst is not null && (!DateTimeOffset.TryParseExact(startTekst, IsoMetOffset, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
            || (start - Nu).Duration() > TimeSpan.FromDays(1)))
        {
            lezer.Fout("window_started_at", "bereik", "Verwacht een ISO-8601-tijd binnen een dag van nu.");
        }

        if (p50 > p95 || p95 > max)
        {
            lezer.Fout("drift_ms", "volgorde", "Verwacht p50 \u2264 p95 \u2264 max.");
        }

        if (venster is not null && !string.Equals(context.IdemSleutel, venster.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            lezer.Fout("window_id", "sleutel", "window_id moet gelijk zijn aan de Idempotency-Key.");
        }

        lezer.Klaar();
        var account = Wie.GebruikerId!.Value;
        var sessie = EigenSessie(account);
        if (services.GetService<ISyncPlayManager>() is not WatchDecorator decorator || !decorator.IsLid(groep!.Value, account)
            || Manager.GetGroup(sessie, groep.Value) is not { } info || !IsLid(info, sessie, account))
        {
            throw Fouten.NietGevonden();
        }

        Module.MeldTelemetrie(account,
            new WatchTelemetrie(groep.Value, venster!.Value, start, vensterS!.Value, samples!.Value, p50!.Value, p95!.Value, max!.Value,
                snelheid!.Value, sprong!.Value, buffer!.Value, speler!, zaad!), Nu);
        return new JlResult(204, (string?)null);
    }

    // OpenAPI date-time (RFC 3339): offset of Z is verplicht.
    private static readonly string[] IsoMetOffset = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"];

    /// <summary>Wist alle groepsmetadata, module-events en het WT-geheim vóór verwijderen.</summary>
    /// <returns>Het aantal gewiste rijen.</returns>
    [HttpPost("admin/purge")]
    [JlRoute("watch.purge")]
    public IActionResult Wis()
    {
        var body = new BodyLezer(JlContext.Van(HttpContext).Body);
        if (body.Tekst("confirm", true, 6) != "WISSEN")
        {
            body.Fout("confirm", "bevestiging", "Bevestig met WISSEN.");
        }

        body.Klaar();
        return new JlResult(202, Module.Wis());
    }

    // Een drift van meer dan 10 minuten is geen meting meer maar een fout in de client.
    private const int MaxDrift = 600_000;
    private const int MaxGenodigden = 20;

    private WatchDecorator? Decorator => services.GetService<ISyncPlayManager>() as WatchDecorator;

    private static JsonObject Bevinding(string code, string ernst, string advies) =>
        new() { ["code"] = code, ["severity"] = ernst, ["advies_nl"] = advies };

    // Niet zichtbaar en niet bestaand geven hetzelfde 404 (geen orakel). Privacyroutes vragen een actieve decorator (501).
    private (Guid Account, GroupInfoDto Groep) ZichtbareGroep(string groupId, bool privacyVereist)
    {
        if (privacyVereist && (Decorator is null || !services.GetRequiredService<WatchBewaking>().Meet().Actief))
        {
            throw Fouten.NietBeschikbaar("watch_privacy");
        }

        var account = Wie.GebruikerId!.Value;
        if (!Guid.TryParse(groupId, out var id) || Manager.GetGroup(EigenSessie(account), id) is not { } groep)
        {
            throw Fouten.NietGevonden();
        }

        return (account, groep);
    }

    private IActionResult Afhandelen(WatchUitnodiging u, string doel, Guid account, string auditActie)
    {
        var status = u.Status == "open" ? Module.ZetStatus(u.Id, doel, account, auditActie, Nu) : u.Status;
        if (status != doel)
        {
            throw Fouten.Conflict(status switch
            {
                "verlopen" => "invite_expired", "ingetrokken" => "invite_revoked", "geaccepteerd" => "invite_accepted", _ => "invite_declined",
            });
        }

        return JlResult.Ok(new JsonObject { ["invite_id"] = u.Id.ToString(), ["status"] = status });
    }

    private static Guid? Uuid(BodyLezer lezer, string naam)
    {
        var tekst = lezer.Tekst(naam, true, 36);
        if (tekst is null)
        {
            return null;
        }

        if (tekst.Length == 36 && Guid.TryParseExact(tekst, "D", out var id))
        {
            return id;
        }

        lezer.Fout(naam, "formaat", "Verwacht een UUID.");
        return null;
    }

    private static BodyLezer? Object(BodyLezer lezer, string naam)
    {
        var node = lezer.Node(naam, true);
        if (node is JsonObject o)
        {
            return new BodyLezer(o);
        }

        if (node is not null)
        {
            lezer.Fout(naam, "type", "Verwacht een object.");
        }

        return null;
    }

    private static string? Keuze(BodyLezer lezer, string naam, string[] toegestaan)
    {
        var waarde = lezer.Tekst(naam, true, 32);
        if (waarde is not null && !toegestaan.Contains(waarde))
        {
            lezer.Fout(naam, "waarde", "Kies een van: " + string.Join(", ", toegestaan) + ".");
            return null;
        }

        return waarde;
    }

    private SessionInfo EigenSessie(Guid account)
    {
        var sessies = services.GetRequiredService<ISessionManager>();
        var bestaande = sessies.Sessions.FirstOrDefault(s => s.UserId == account);
        if (bestaande is not null)
        {
            return bestaande;
        }

        // Een geldig token kan de serverherstart overleven. GetGroup/ListGroups hebben alleen de geauthenticeerde
        // identiteit nodig. Dit lokale object meldt zich niet aan als afspeelsessie en schrijft geen kijkgegevens.
        var lezer = new SessionInfo(sessies, NullLogger.Instance) { UserId = account, UserName = Wie.Gebruikersnaam ?? string.Empty };
        Response.RegisterForDisposeAsync(lezer);
        return lezer;
    }

    private bool IsLid(GroupInfoDto groep, SessionInfo sessie, Guid account) =>
        Manager is WatchDecorator decorator && decorator.IsLid(groep.GroupId, account) && groep.Participants.Contains(sessie.UserName, StringComparer.Ordinal);
}
