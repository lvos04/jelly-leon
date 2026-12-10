using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Errors;

namespace Jellyfin.Plugin.JellyLeon.Core.Http;

/// <summary>Wie een route mag aanroepen.</summary>
internal enum JlAuth
{
    /// <summary>Alleen de Hub, met een gebruikers- of dienst-JWT (contract §4).</summary>
    Hub,

    /// <summary>Een persoonlijke sessie, ook voor een gewone kijker.</summary>
    GebruikersSessie,

    /// <summary>Een beheerder met een gewone serversessie (of een API-sleutel van de server).</summary>
    SessieBeheerder,

    /// <summary>Een beheerder met een eigen gebruikerssessie om een kinderprofiel te beoordelen.</summary>
    PersoonlijkeBeheerder,

    /// <summary>Ondertitels voor een gebruiker met een persoonlijke sessie (B03 F3.5.1); een kinderprofiel krijgt 404.</summary>
    OndertitelGebruiker,

    /// <summary>Ondertitelbeheer: beheerder of gebruiker met <c>EnableSubtitleManagement</c> (Policies.SubtitleManagement); kind 404, anders 403.</summary>
    OndertitelBeheer,
}

/// <summary>Of een route een Idempotency-Key vraagt.</summary>
internal enum JlIdem
{
    /// <summary>Leesroute.</summary>
    Geen,

    /// <summary>Muterende route: Idempotency-Key verplicht.</summary>
    Verplicht,

    /// <summary>Muterende methode zonder neveneffect; staat met reden in de vrijstellingslijst.</summary>
    Vrijgesteld,
}

/// <summary>Eén route van de plugin: de enige bron voor pipeline, discover, OpenAPI en de statische tests.</summary>
internal sealed record RouteSpec(
    string Id,
    string Methode,
    string Pad,
    JlAuth Auth,
    string? Module,
    JlIdem Idempotentie,
    string Samenvatting,
    string AntwoordSchema,
    string? VerzoekSchema = null,
    bool IfMatch = false,
    string? Vrijstelling = null,
    string? WisModule = null,
    string? ModuleParameter = null,
    int MaxBytes = Fouten.MaxBodyBytes)
{
    public bool HeeftBody => VerzoekSchema is not null;

    public string? ActieveModule(string canoniekPad)
    {
        if (ModuleParameter is null)
        {
            return Module;
        }

        var delen = canoniekPad.Split('/');
        var sjabloon = Pad.Split('/');
        var positie = Array.IndexOf(sjabloon, "{" + ModuleParameter + "}");
        return delen.Length == sjabloon.Length && positie >= 0 ? delen[positie] : string.Empty;
    }

    // MVC vergelijkt de vaste delen hoofdletterongevoelig. Parameterwaarden behouden hun eigen identiteit.
    public string CanoniekPad(string pad)
    {
        var zonderSlash = pad.TrimEnd('/');
        if (string.Equals(zonderSlash, Pad, StringComparison.OrdinalIgnoreCase))
        {
            return Pad;
        }

        var delen = zonderSlash.Split('/');
        var sjabloon = Pad.Split('/');
        if (delen.Length != sjabloon.Length)
        {
            return pad;
        }

        for (var i = 0; i < delen.Length; i++)
        {
            if (sjabloon[i].StartsWith('{'))
            {
                continue;
            }

            if (!string.Equals(delen[i], sjabloon[i], StringComparison.OrdinalIgnoreCase))
            {
                return pad;
            }

            delen[i] = sjabloon[i];
        }

        return string.Join('/', delen);
    }
}

/// <summary>De routetabel van de ene plugin (ADR-0016): elke route precies één keer.</summary>
internal static class RouteTable
{
    public static readonly IReadOnlyList<RouteSpec> Alle =
    [
        new("connector.discover", "GET", "/connector/v1/discover", JlAuth.Hub, null, JlIdem.Geen, "Connector: wat Jelly Leon aanbiedt", "Discover"),
        new("connector.health", "GET", "/connector/v1/health", JlAuth.Hub, null, JlIdem.Geen, "Connector: gezondheid (totaal = slechtste check)", "Health"),
        new("connector.items", "GET", "/connector/v1/items", JlAuth.Hub, null, JlIdem.Geen, "Connector: items van één type (alleen aantallen en ondoorzichtige ID's)", "ItemsPagina"),
        new("connector.events", "GET", "/connector/v1/events", JlAuth.Hub, null, JlIdem.Geen, "Connector: outbox van Jelly Leon (cursor)", "EventsPagina"),
        new("connector.evidence", "GET", "/connector/v1/evidence/{id}", JlAuth.Hub, null, JlIdem.Geen, "Connector: bewijs bij een ondoorzichtig ID (alleen meetwaarden, tijdvensters en detector)", "ConnectorBewijs"),
        new("connector.propose", "POST", "/connector/v1/propose", JlAuth.Hub, null, JlIdem.Vrijgesteld, "Connector: niet beschikbaar (501)", "Fout", Vrijstelling: "geeft altijd 501 capability_unavailable (contract §5)"),
        new("connector.apply", "POST", "/connector/v1/apply", JlAuth.Hub, null, JlIdem.Vrijgesteld, "Connector: niet beschikbaar (501)", "Fout", Vrijstelling: "geeft altijd 501 capability_unavailable (contract §5)"),
        new("connector.rollback", "POST", "/connector/v1/rollback", JlAuth.Hub, null, JlIdem.Vrijgesteld, "Connector: niet beschikbaar (501)", "Fout", Vrijstelling: "geeft altijd 501 capability_unavailable (contract §5)"),
        new("hublink.get", "GET", "/media/v1/hub-link", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Hub-koppeling: status en vingerafdruk van de gepinde sleutelset", "HubLink"),
        new("hublink.verify", "POST", "/media/v1/hub-link/verify", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Vrijgesteld, "Hub-koppeling: vingerafdruk van een geplakte sleutelset berekenen (wijzigt niets)", "HubLinkVerify", "HubLinkVerifyVerzoek", Vrijstelling: "…/verify zonder neveneffect (contract §5)"),
        new("hublink.put", "PUT", "/media/v1/hub-link", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Hub-koppeling: sleutelset pinnen na het overtikken van de vingerafdruk", "HubLink", "HubLinkVerzoek"),
        new("hublink.delete", "DELETE", "/media/v1/hub-link", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Hub-koppeling: pin verwijderen (daarna not_linked)", "HubLink"),
        new("modules.list", "GET", "/media/v1/modules", JlAuth.SessieBeheerder, null, JlIdem.Geen, "Modules: lijst met schakelaars", "Modules"),
        new("modules.export", "GET", "/media/v1/modules/{slug}/export", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Downloadt de overdraagbare modulebundel", "ModuleBundel", ModuleParameter: "slug"),
        new("modules.import.preview", "POST", "/media/v1/modules/{slug}/import/preview", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Vrijgesteld, "Toont de aantallen en de inhoudshash vóór herstel", "ModuleImportVoorbeeld", "ModuleBundel", Vrijstelling: "tijdelijk importvoorbeeld zonder wijzigingen aan de herstelgegevens", ModuleParameter: "slug"),
        new("modules.import.apply", "POST", "/media/v1/modules/{slug}/import/apply", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Herstelt het bevestigde modulevoorbeeld met een voorafgaande databasekopie", "ModuleWisResultaat", "SegmentHash", ModuleParameter: "slug"),
        new("modules.put", "PUT", "/media/v1/modules/{slug}", JlAuth.SessieBeheerder, null, JlIdem.Verplicht, "Modules: één module aan- of uitzetten", "Modules", "ModuleVerzoek", IfMatch: true),
        new("privacy.register", "GET", "/media/v1/privacy/register", JlAuth.SessieBeheerder, null, JlIdem.Geen, "Register van persoonsgegevens per module", "PrivacyRegister"),
        new("privacy.kid.get", "GET", "/media/v1/privacy/kid-profiles/{id}", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Voorstel en effectieve kinderstatus van het gekozen account", "Kinderprofiel"),
        new("privacy.kid.confirm", "POST", "/media/v1/privacy/kid-profiles/confirm", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Bevestig het gekozen account als kind of volwassene", "Kinderprofiel", "KinderprofielBevestiging", IfMatch: true),
        new("planner.status", "GET", "/media/v1/planner", JlAuth.SessieBeheerder, null, JlIdem.Geen, "Planner: mag er batchwerk draaien en waarom niet (aantallen en vaste woorden)", "Planner"),
        new("planner.nu", "POST", "/media/v1/planner/nu", JlAuth.SessieBeheerder, null, JlIdem.Verplicht, "Planner: nu analyseren op verzoek van een beheerder (alleen met marge en zonder software-transcode; 409 met de reden)", "Planner"),
        new("watch.capabilities", "GET", "/media/v1/watch/capabilities", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Beschikbare Watch Together-functies", "WatchCapabilities"),
        new("watch.groups", "GET", "/media/v1/watch/groups", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Zichtbare SyncPlay-groepen", "WatchGroepen"),
        new("watch.diagnostics", "GET", "/media/v1/watch/groups/{id}/diagnostics", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Diagnose voor een groepslid of beheerder", "WatchDiagnose"),
        new("watch.admission", "GET", "/media/v1/watch/groups/{groupId}/admission", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Capaciteitsadvies vóór de groepstart (E19; alleen lezen, weigert nooit een stock-client)", "WatchToelating"),
        new("watch.telemetry", "POST", "/media/v1/watch/telemetry", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Geaggregeerde afspeeldrift van een groepslid melden (hooguit één per 10 s)", "Leeg", "WatchTelemetrie"),
        new("watch.meta.put", "PUT", "/media/v1/watch/groups/{groupId}/meta", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Zichtbaarheid en haperbeleid van een groep (eigenaar of beheerder; E3)", "WatchMeta", "WatchMetaVerzoek", IfMatch: true),
        new("watch.invites.create", "POST", "/media/v1/watch/groups/{groupId}/invites", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Huishoudgebruikers uitnodigen (E4; één generieke reden niet_uitnodigbaar)", "WatchUitnodigingen", "WatchUitnodigVerzoek"),
        new("watch.invites.revoke", "DELETE", "/media/v1/watch/groups/{groupId}/invites/{inviteId}", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Een openstaande uitnodiging intrekken (uitnodiger of eigenaar; E5)", "WatchUitnodigingStatus"),
        new("watch.invites.list", "GET", "/media/v1/watch/invites", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Eigen uitnodigingen met de actuele status (E6)", "WatchUitnodigingLijst"),
        new("watch.invites.decline", "POST", "/media/v1/watch/invites/{inviteId}/decline", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Een uitnodiging afwijzen (genodigde; E7). Accepteren is joinen via upstream", "WatchUitnodigingStatus"),
        new("watch.participants.remove", "POST", "/media/v1/watch/groups/{groupId}/participants/{participantId}/remove", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Een deelnemer via upstream-LeaveGroup uit de groep halen (eigenaar of beheerder; E8)", "WatchDeelnemerVerwijderd"),
        new("watch.followable", "GET", "/media/v1/watch/sessions/followable", JlAuth.GebruikersSessie, "watch", JlIdem.Geen, "Eigen sessies die een groep kunnen volgen (E11)", "WatchVolgbaar"),
        new("watch.followers.add", "POST", "/media/v1/watch/groups/{groupId}/followers", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Een eigen sessie als volger aan een groep koppelen (E12; volgmodus, label Volgen (±2 s))", "WatchVolger", "WatchVolgerVerzoek"),
        new("watch.followers.remove", "DELETE", "/media/v1/watch/groups/{groupId}/followers/{sessionId}", JlAuth.GebruikersSessie, "watch", JlIdem.Verplicht, "Een volger loskoppelen (eigenaar van de sessie of groepseigenaar; E13)", "WatchVolger"),
        new("watch.rights_check", "GET", "/media/v1/watch/admin/rights-check", JlAuth.PersoonlijkeBeheerder, "watch", JlIdem.Geen, "Alleen-lezen rechtencontrole (E16); wijzigt nooit UserPolicy", "WatchRechtencontrole"),
        new("watch.overview", "GET", "/media/v1/watch/admin/overview", JlAuth.PersoonlijkeBeheerder, "watch", JlIdem.Geen, "Overzicht voor het dashboard (E17): alleen aantallen en toestanden", "WatchOverzicht"),
        new("watch.settings.get", "GET", "/media/v1/watch/admin/settings", JlAuth.PersoonlijkeBeheerder, "watch", JlIdem.Geen, "Beheerinstellingen van Watch Together (alleen opties uit F1.7)", "WatchInstellingen"),
        new("watch.settings.put", "PUT", "/media/v1/watch/admin/settings", JlAuth.PersoonlijkeBeheerder, "watch", JlIdem.Verplicht, "Beheerinstellingen wijzigen; wijzigt nooit UserPolicy", "WatchInstellingen", "WatchInstellingenVerzoek", IfMatch: true),
        new("watch.purge", "POST", "/media/v1/watch/admin/purge", JlAuth.PersoonlijkeBeheerder, "watch", JlIdem.Verplicht, "Eigen Watch Together-gegevens en modulegeheim wissen", "WatchGewist", "WatchWisVerzoek"),
        new("devices.export", "GET", "/media/v1/devices/export", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Devices exporteren en de opgeslagen JSON teruglezen", "ModuleExport"),
        new("devices.purge", "POST", "/media/v1/devices/data/purge", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Devices wissen na verificatie van de actuele export van hoogstens 24 uur oud", "ModuleWisResultaat", "ModuleWisVerzoek", WisModule: "devices"),
        new("devices.status", "GET", "/media/v1/devices/status", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Devices: status (aantallen)", "ModuleStatus"),
        new("devices.settings.get", "GET", "/media/v1/devices/settings", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Devices: instellingen van de module", "ModuleInstellingen"),
        new("devices.settings.put", "PUT", "/media/v1/devices/settings", JlAuth.SessieBeheerder, "devices", JlIdem.Verplicht, "Devices: instellingen wijzigen", "ModuleInstellingen", "ModuleInstellingenVerzoek", IfMatch: true),
        new("devices.self", "GET", "/media/v1/devices/self", JlAuth.GebruikersSessie, "devices", JlIdem.Geen, "Devices: het eigen apparaat met statistiek (E6)", "ApparaatZelf"),
        new("devices.self.advice", "GET", "/media/v1/devices/self/advice", JlAuth.GebruikersSessie, "devices", JlIdem.Geen, "Devices: profieladvies voor het eigen apparaat met ETag (E1); een onbekende rol telt als stock (geen advies)", "Advies"),
        new("devices.self.probe", "PUT", "/media/v1/devices/self/probe", JlAuth.GebruikersSessie, "devices", JlIdem.Verplicht, "Devices: proberapport van het eigen apparaat (E2, hooguit 64 KiB, 1 per minuut)", "ProbeOntvangen", "ProbeRapport", MaxBytes: 65536),
        new("devices.self.correction", "PUT", "/media/v1/devices/self/correction", JlAuth.GebruikersSessie, "devices", JlIdem.Verplicht, "Devices: opt-in voor profieladvies op het eigen apparaat (E8b; niet voor een kinderprofiel)", "CorrectieZelf", "CorrectieZelfVerzoek", IfMatch: true),
        new("devices.self.rule.decision", "POST", "/media/v1/devices/self/rules/{ruleId}/decision", JlAuth.GebruikersSessie, "devices", JlIdem.Verplicht, "Devices: regel van het eigen apparaat bevestigen of afwijzen (E7; niet voor een kinderprofiel; verruimen vraagt een gelukte testsessie)", "Regel", "RegelBesluitZelfVerzoek", IfMatch: true),
        new("devices.self.reset", "POST", "/media/v1/devices/self/reset", JlAuth.GebruikersSessie, "devices", JlIdem.Verplicht, "Devices: vergeet dit apparaat (E8; niet voor een kinderprofiel)", "ApparaatVergeten", "ApparaatVergetenVerzoek"),
        new("devices.detail", "GET", "/media/v1/devices/{deviceId}", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Devices: één apparaat met regels voor de beheerder (E10)", "ApparaatZelf"),
        new("devices.rule.decision", "POST", "/media/v1/devices/{deviceId}/rules/{ruleId}/decision", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "Devices: regel bevestigen, afwijzen of intrekken door een beheerder (E11)", "Regel", "RegelBesluitVerzoek", IfMatch: true),
        new("devices.correction", "PUT", "/media/v1/devices/{deviceId}/correction", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "Devices: opt-in per apparaat door een beheerder (E12): client_advice en server_correction (alleen stock-client, alleen beperkend; MediaGuard uitgesloten)", "CorrectieBeheer", "CorrectieBeheerVerzoek", IfMatch: true),
        new("devices.remove_all", "POST", "/media/v1/devices/data/remove-all", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Devices: alles van F5 verwijderen na verificatie van de actuele export (ook GPU-toewijzing, capaciteit en back-up van encoding.xml)", "ModuleWisAllesResultaat", "ModuleWisVerzoek", WisModule: "devices"),
        new("devices.mediaguard_dv", "GET", "/media/v1/devices/mediaguard-dv", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Devices: de DV-afspeelbevestigingen van MediaGuard, alleen gelezen via de viewerclient (S-G4-42); status onbekend zonder MediaGuard", "ApparatenMediaGuardDv"),
        new("devices.list", "GET", "/media/v1/devices", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Devices: apparaten met hun afspeelratio voor de beheerder (E9)", "ApparatenPagina"),
        new("playback.outcomes", "POST", "/media/v1/playback/outcomes", JlAuth.GebruikersSessie, "devices", JlIdem.Verplicht, "Afspeeluitkomst van het eigen apparaat melden (E3)", "UitkomstOntvangen", "UitkomstVerzoek"),
        new("playback.explain", "GET", "/media/v1/playback/sessions/{playSessionId}/explain", JlAuth.GebruikersSessie, "devices", JlIdem.Geen, "Waarom een sessie zo werd afgespeeld (E5)", "AfspeelUitleg"),
        new("playback.stats", "GET", "/media/v1/playback/stats", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "Afspeelstatistiek per client, apparaat of combinatie (E13)", "AfspeelStatistiek"),
        new("transcode.capabilities", "GET", "/media/v1/transcode/capabilities", JlAuth.SessieBeheerder, "devices", JlIdem.Geen, "GPU-assistent: topologie, capaciteit per werkklasse met label en de MediaGuard-baan (E14)", "Capabilities"),
        new("transcode.plan", "POST", "/media/v1/transcode/setup/plan", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "GPU-assistent: meten en een voorstel voor encoding.xml maken (E15)", "TranscodeTaakId", "TranscodePlanVerzoek"),
        new("transcode.plan.get", "GET", "/media/v1/transcode/setup/plan/{jobId}", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Geen, "GPU-assistent: stand van de taak met het voorstel (E15)", "TranscodeTaak"),
        new("transcode.apply", "POST", "/media/v1/transcode/setup/apply", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "GPU-assistent: voorstel toepassen na D08, met back-up en teruglezen (E16)", "TranscodeToegepast", "TranscodeToepasVerzoek"),
        new("transcode.revert", "POST", "/media/v1/transcode/setup/revert", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "GPU-assistent: back-up van encoding.xml terugzetten (E17)", "TranscodeTeruggezet", "TranscodeTerugVerzoek"),
        new("transcode.mapping", "PUT", "/media/v1/transcode/lanes/mapping", JlAuth.PersoonlijkeBeheerder, "devices", JlIdem.Verplicht, "GPU-assistent: D08-testbevestiging van de nodes (E18)", "Capabilities", "TranscodeToewijzing", IfMatch: true),
        new("segments.families", "GET", "/media/v1/segments/families", JlAuth.GebruikersSessie, "segments", JlIdem.Geen, "Lijst de families van terugkerende fragmenten van een serie", "SegmentFamilies"),
        new("segments.family.put", "PUT", "/media/v1/segments/families/{familyId}", JlAuth.GebruikersSessie, "segments", JlIdem.Verplicht, "Kiest het type van een familie van terugkerende fragmenten", "SegmentFamilie", "SegmentFamilieVerzoek", IfMatch: true),
        new("segments.correct", "POST", "/media/v1/segments/{itemId}/corrections", JlAuth.GebruikersSessie, "segments", JlIdem.Verplicht, "Corrigeert één segment van een item (redacteur; gerichte publicatie)", "SegmentCorrectieResultaat", "SegmentCorrectieVerzoek", IfMatch: true),
        new("segments.undo", "POST", "/media/v1/segments/{itemId}/corrections/{correctionId}/undo", JlAuth.GebruikersSessie, "segments", JlIdem.Verplicht, "Maakt een correctie ongedaan en herstelt exact de vorige versie (redacteur)", "SegmentCorrectieResultaat", IfMatch: true),
        new("segments.history", "GET", "/media/v1/segments/{itemId}/history", JlAuth.GebruikersSessie, "segments", JlIdem.Geen, "Leest het alleen-toevoegen correctielog van een item (redacteur)", "SegmentGeschiedenis"),
        new("segments.report", "POST", "/media/v1/segments/{itemId}/reports", JlAuth.GebruikersSessie, "segments", JlIdem.Verplicht, "Meldt dat een segment niet klopt (volwassen kijker; begrensd per dag)", "SegmentMeldingOntvangen", "SegmentMeldingVerzoek"),
        new("segments.review", "GET", "/media/v1/segments/review", JlAuth.GebruikersSessie, "segments", JlIdem.Geen, "Lijst open reviewpunten van zichtbare items (redacteur)", "SegmentReviewLijst"),
        new("segments.preferences.get", "GET", "/media/v1/segments/preferences/me", JlAuth.GebruikersSessie, "segments", JlIdem.Geen, "Leest de eigen overslaan-voorkeur per segmenttype", "SegmentVoorkeur"),
        new("segments.preferences.put", "PUT", "/media/v1/segments/preferences/me", JlAuth.GebruikersSessie, "segments", JlIdem.Verplicht, "Zet de eigen overslaan-voorkeur per segmenttype (kind: alleen ask of none)", "SegmentVoorkeur", "SegmentVoorkeurVerzoek", IfMatch: true),
        new("segments.item", "GET", "/media/v1/segments/{itemId}", JlAuth.GebruikersSessie, "segments", JlIdem.Geen, "Leest de gepubliceerde set of de kandidaatset", "SegmentView"),
        new("segments.publication", "PUT", "/media/v1/segments/publication", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Toont of bevestigt een publicatiewijziging", "SegmentPublicatie", "SegmentPublicatieVerzoek"),
        new("segments.status", "GET", "/media/v1/segments/status", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Leest de module- en mountstatus", "SegmentStatus"),
        new("segments.analyze", "POST", "/media/v1/segments/analyze", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Vraagt een heranalyse aan (de planner bepaalt wanneer; rederive raakt nooit menselijk werk)", "SegmentAnalyseTaakId", "SegmentAnalyseVerzoek"),
        new("segments.job", "GET", "/media/v1/segments/jobs/{jobId}", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Leest de stand van een heranalysetaak", "SegmentAnalyseTaak"),
        new("segments.quality", "GET", "/media/v1/segments/quality", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Doorlopende kwaliteitscijfers per segmenttype", "SegmentKwaliteit"),
        new("segments.export", "GET", "/media/v1/segments/export", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Exporteert de eigen segmentgegevens", "SegmentBundel"),
        new("segments.import.preview", "POST", "/media/v1/segments/import/preview", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Vrijgesteld, "Controleert een herstelbundel", "SegmentImportVoorbeeld", "SegmentBundel", Vrijstelling: "tijdelijk importvoorbeeld zonder wijzigingen aan de herstelgegevens"),
        new("segments.import.apply", "POST", "/media/v1/segments/import/apply", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Voegt gecontroleerde gegevens toe", "SegmentImportResultaat", "SegmentHash"),
        new("segments.settings.get", "GET", "/media/v1/segments/settings", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Leest de instelling OutroEofGuardSeconds", "SegmentInstellingen"),
        new("segments.settings.put", "PUT", "/media/v1/segments/settings", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Zet de instelling OutroEofGuardSeconds (0 tot 5)", "SegmentInstellingen", "SegmentInstellingen"),
        new("segments.orphans", "GET", "/media/v1/segments/orphans", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Geen, "Telt de wezen", "SegmentWezen"),
        new("segments.orphans.cleanup", "POST", "/media/v1/segments/orphans/cleanup", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Toont of bevestigt opruimen van geëxporteerde wezen", "SegmentOpruiming", "SegmentOpruimVerzoek"),
        new("segments.orphans.unfreeze", "POST", "/media/v1/segments/orphans/unfreeze", JlAuth.PersoonlijkeBeheerder, "segments", JlIdem.Verplicht, "Ontdooit het wezenbeheer met reden", "SegmentOntdooid", "SegmentReden"),
        new("livetv.status", "GET", "/media/v1/livetv/status", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Geen, "Live-tv en DVR: status (aantallen per opnamestatus, gidsbron; B03-012)", "LiveTvStatus"),
        new("livetv.settings.get", "GET", "/media/v1/livetv/settings", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Geen, "Live-tv en DVR: instellingen (opnamepad, quotum, retentie, tuners, gids) met ETag", "LiveTvInstellingen"),
        new("livetv.settings.put", "PUT", "/media/v1/livetv/settings", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Verplicht, "Live-tv en DVR: instellingen vervangen; een opnamepad in, onder of boven een mediamap wordt geweigerd", "LiveTvInstellingen", "LiveTvInstellingen", IfMatch: true),
        new("livetv.overlap", "POST", "/media/v1/livetv/overlap-check", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Verplicht, "Live-tv en DVR: overlap vooraf tonen op beperkte tuner- of GPU-lanecapaciteit; plant niets; leest ook de upstream-timers alleen-lezen mee", "LiveTvOverlap", "LiveTvOverlapVerzoek"),
        new("livetv.recordings.list", "GET", "/media/v1/livetv/recordings", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Geen, "Live-tv en DVR: opnames met status", "LiveTvOpnamen"),
        new("livetv.recordings.create", "POST", "/media/v1/livetv/recordings", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Verplicht, "Live-tv en DVR: opname plannen; geweigerd bij overlap, onveilig pad, vol quotum of te weinig ruimte", "LiveTvOpname", "LiveTvOpnameVerzoek"),
        new("livetv.recordings.cancel", "POST", "/media/v1/livetv/recordings/{recordingId}/cancel", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Verplicht, "Live-tv en DVR: geplande of lopende opname annuleren", "LiveTvOpname"),
        new("livetv.retention.run", "POST", "/media/v1/livetv/retention/run", JlAuth.PersoonlijkeBeheerder, "livetv", JlIdem.Verplicht, "Live-tv en DVR: verlopen eigen opnamebestanden nu opruimen (alleen binnen de opnamemap)", "LiveTvOpruim"),
        new("metadata.item", "GET", "/media/v1/metadata/items/{itemId}", JlAuth.SessieBeheerder, "metadata", JlIdem.Geen, "Metadata: externe ID's en afleveringskoppeling met versie, zekerheid en bron (B03-006)", "MetadataItem"),
        new("metadata.corrections", "POST", "/media/v1/metadata/items/{itemId}/corrections", JlAuth.SessieBeheerder, "metadata", JlIdem.Verplicht, "Metadata: correctie van de beheerder zetten of wissen; alleen in metadata.db, overleeft een verversing", "MetadataItem", "MetadataCorrectieVerzoek"),
        new("metadata.sections", "GET", "/media/v1/metadata/sections/{section}", JlAuth.GebruikersSessie, "metadata", JlIdem.Geen, "Bibliotheeksectie anime, movies of series met externe ID's; alleen zichtbare items (B03-002)", "MetadataSectie"),
        new("metadata.conflicts", "GET", "/media/v1/metadata/conflicts", JlAuth.SessieBeheerder, "metadata", JlIdem.Geen, "Metadata: conflicten tussen waarneming en correctie of vorige waarde", "MetadataConflicten"),
        new("metadata.conflicts.resolve", "POST", "/media/v1/metadata/conflicts/{conflictId}/resolve", JlAuth.SessieBeheerder, "metadata", JlIdem.Verplicht, "Metadata: conflict afhandelen (correctie houden of waarneming aannemen)", "MetadataConflict", "MetadataConflictBesluit"),
        new("subtitles.item", "GET", "/media/v1/subtitles/items/{itemId}", JlAuth.OndertitelGebruiker, "subtitles", JlIdem.Geen, "Ondertitels: NL-status en sporen met track_key van een zichtbaar item (onzichtbaar = 404)", "SubtitleItemStatus"),
        new("subtitles.coverage", "GET", "/media/v1/subtitles/coverage", JlAuth.SessieBeheerder, "subtitles", JlIdem.Geen, "Ondertitels: NL-dekking per bibliotheek na een volledige inventaris (alleen lezen)", "SubtitleCoverage"),
        new("scenes.search", "GET", "/media/v1/search", JlAuth.GebruikersSessie, "subtitles", JlIdem.Geen, "Scènezoeker: zoeken in de tekst van bestaande ondertitelsporen met tijdcode; alleen zichtbare items (B03-008)", "SceneSearch"),
        new("scenes.item", "GET", "/media/v1/scenes", JlAuth.GebruikersSessie, "subtitles", JlIdem.Geen, "Scènezoeker: ondertitelcues met tijdcode van één zichtbaar item (onzichtbaar = 404, B03-008)", "SceneCues"),
        new("subtitles.publication", "GET", "/media/v1/subtitles/publication", JlAuth.PersoonlijkeBeheerder, "subtitles", JlIdem.Geen, "Ondertitels: publicatiestand van de gesynchroniseerde kopieën (beleid hold, refresh ValidationOnly)", "SubtitlePublicatie"),
        new("subtitles.publication.action", "POST", "/media/v1/subtitles/publication", JlAuth.PersoonlijkeBeheerder, "subtitles", JlIdem.Verplicht, "Ondertitels: alles depubliceren, een wachtende kopie vrijgeven of de stroomonderbreker opheffen", "SubtitlePublicatie", "SubtitlePublicatieVerzoek"),
        new("subtitles.jobs", "POST", "/media/v1/subtitles/items/{itemId}/jobs", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Verplicht, "Ondertitels: een machinevertaling (en naar nl) aanvragen uit een extern SRT-bestand (501 als vertalen uit staat, 503 engine_unavailable met Retry-After als de motor onbereikbaar is)", "SubtitleTaak", "SubtitleTaakVerzoek"),
        new("subtitles.job", "GET", "/media/v1/subtitles/jobs/{jobId}", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Geen, "Ondertitels: de stand van één vertaaltaak", "SubtitleTaakStand"),
        new("subtitles.engine", "GET", "/media/v1/subtitles/engine", JlAuth.OndertitelGebruiker, "subtitles", JlIdem.Geen, "Ondertitels: stand van de vertaalmotor; een gebruiker ziet alleen state, een beheerder ook beschikbaarheid, reden en model; het geheim komt nooit terug", "SubtitleMotor"),
        new("subtitles.engine.secret", "PUT", "/media/v1/subtitles/engine/secret", JlAuth.PersoonlijkeBeheerder, "subtitles", JlIdem.Verplicht, "Ondertitels: het geheim van de vertaalmotor bewaren in de geheimenmap (alleen schrijven)", "SubtitleMotor", "SubtitleMotorGeheim"),
        new("subtitles.translations", "GET", "/media/v1/subtitles/translations", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Geen, "Ondertitels: machinevertalingen met beoordeling en score (filter status en item_id, cursor)", "SubtitleVertalingen"),
        new("subtitles.translation", "GET", "/media/v1/subtitles/translations/{translationId}", JlAuth.OndertitelGebruiker, "subtitles", JlIdem.Geen, "Ondertitels: één machinevertaling met kwaliteitscontrole, kalibratie, revisies en publicatiestand (ETag); een gebruiker ziet alleen een gepubliceerde vertaling van een zichtbaar item, zonder auteurs", "SubtitleVertaling"),
        new("subtitles.translation.cues", "GET", "/media/v1/subtitles/translations/{translationId}/cues", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Geen, "Ondertitels: de cues van een revisie met de brontekst, bevindingen per cue (flags) en from_memory (ETag)", "SubtitleCues"),
        new("subtitles.translation.srt", "GET", "/media/v1/subtitles/translations/{translationId}/srt", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Geen, "Ondertitels: de SRT van een revisie uit de eigen opslag (sha256 gecontroleerd)", "SubtitleSrt"),
        new("subtitles.translation.cues.patch", "PATCH", "/media/v1/subtitles/translations/{translationId}/cues", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Verplicht, "Ondertitels: cues corrigeren als nieuwe revisie met nieuwe kwaliteitscontrole (412 bij een verouderde ETag, 409 revision_conflict)", "SubtitleVertaling", "SubtitleCueCorrectie", IfMatch: true),
        new("subtitles.translation.review", "POST", "/media/v1/subtitles/translations/{translationId}/review", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Verplicht, "Ondertitels: goedkeuren en publiceren in één stap (422 quality_blocked), afkeuren, verbergen of een revisie herstellen; 412 bij een verouderde ETag, 409 depublish_failed", "SubtitleVertaling", "SubtitleBeoordeling", IfMatch: true),
        new("subtitles.translation.feedback", "POST", "/media/v1/subtitles/translations/{translationId}/feedback", JlAuth.OndertitelGebruiker, "subtitles", JlIdem.Verplicht, "Ondertitels: goed of slecht over een gepubliceerde vertaling (één stem per gebruiker; bij de drempel naar te_beoordelen)", "SubtitleFeedback", "SubtitleFeedbackVerzoek"),
        new("subtitles.glossary", "GET", "/media/v1/subtitles/glossary/{scope}/{scopeId}", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Geen, "Ondertitels: woordenlijst per serie, bibliotheek of server (ETag)", "SubtitleWoordenlijst"),
        new("subtitles.glossary.put", "PUT", "/media/v1/subtitles/glossary/{scope}/{scopeId}", JlAuth.OndertitelBeheer, "subtitles", JlIdem.Verplicht, "Ondertitels: woordenlijst vervangen; de vertaalpijplijn past haar toe", "SubtitleWoordenlijst", "SubtitleWoordenlijstVerzoek", IfMatch: true),
        new("subtitles.settings.get", "GET", "/media/v1/subtitles/settings", JlAuth.PersoonlijkeBeheerder, "subtitles", JlIdem.Geen, "Ondertitels: vertaalinstellingen en kalibratiestand (zonder geheim)", "SubtitleInstellingen"),
        new("subtitles.settings.put", "PUT", "/media/v1/subtitles/settings", JlAuth.PersoonlijkeBeheerder, "subtitles", JlIdem.Verplicht, "Ondertitels: vertaalinstellingen vervangen; AutoPublish alleen met een kalibratie die het toestaat, vertalen alleen met akkoord op de naamsvermelding, motoradres alleen privé", "SubtitleInstellingen", "SubtitleInstellingenVerzoek", IfMatch: true),
        new("quality.export", "GET", "/media/v1/quality/export", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Quality exporteren en de opgeslagen JSON teruglezen", "ModuleExport"),
        new("quality.purge", "POST", "/media/v1/quality/data/purge", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Quality wissen na verificatie van de actuele export van hoogstens 24 uur oud", "ModuleWisResultaat", "ModuleWisVerzoek", WisModule: "quality"),
        new("quality.status", "GET", "/media/v1/quality/status", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: status (Q1; toestand, mediamount en aantallen)", "QualityStatus"),
        new("quality.config.get", "GET", "/media/v1/quality/config", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: configuratie (Q13)", "ModuleInstellingen"),
        new("quality.config.put", "PUT", "/media/v1/quality/config", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: configuratie wijzigen (Q13)", "ModuleInstellingen", "ModuleInstellingenVerzoek", IfMatch: true),
        new("quality.settings.get", "GET", "/media/v1/quality/settings", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: instellingen van de module", "ModuleInstellingen"),
        new("quality.settings.put", "PUT", "/media/v1/quality/settings", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: instellingen wijzigen", "ModuleInstellingen", "ModuleInstellingenVerzoek", IfMatch: true),
        new("quality.item", "GET", "/media/v1/quality/items/{itemId}", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: dekking en bevindingen van een item (Q2; een steekproef is nooit een volledige controle)", "QualityItem"),
        new("quality.findings", "GET", "/media/v1/quality/findings", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: bevindingen met filters en cursor (Q3)", "QualityBevindingen"),
        new("quality.finding", "GET", "/media/v1/quality/findings/{findingId}", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: één bevinding met ETag (Q4)", "QualityFinding"),
        new("quality.scan", "POST", "/media/v1/quality/items/{itemId}/scan", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: een controle van niveau 0, 1, 1,5 of 2 (volledig) plannen (Q7; 409 scan_already_queued, 429 bij meer dan 50 per uur, 501 voor niveau 3)", "QualityScanTaak", "QualityScanVerzoek"),
        new("quality.evidence", "GET", "/media/v1/quality/evidence/{evidenceId}", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: bewijs van een bevinding (Q5; zonder paden, titels of ondertiteltekst, alleen beheerders)", "QualityEvidence"),
        new("quality.thumbnails", "POST", "/media/v1/quality/findings/{findingId}/thumbnails", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: miniaturen bij een bevinding (Q5b; 501 zolang BG-24 ze niet toestaat, 403 voor een uitgesloten bibliotheek)", "QualityMiniaturen", "QualityMiniaturenVerzoek"),
        new("quality.feedback", "POST", "/media/v1/quality/findings/{findingId}/feedback", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: bevestigd of onterecht met bereik bestand, serie of bibliotheek (Q6; onterecht maakt een onderdrukking)", "QualityFinding", "QualityFeedbackVerzoek", IfMatch: true),
        new("quality.report", "POST", "/media/v1/quality/items/{itemId}/report", JlAuth.GebruikersSessie, "quality", JlIdem.Verplicht, "Quality: een probleem melden (Q8; 501 zolang Quality.UserReports uit staat)", "QualityMeldAntwoord", "QualityMeldVerzoek"),
        new("quality.suppressions", "GET", "/media/v1/quality/suppressions", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: onderdrukkingsregels (Q9)", "QualityRegels"),
        new("quality.suppression.create", "POST", "/media/v1/quality/suppressions", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: een onderdrukking maken (Q9)", "QualityRegel", "QualityRegelVerzoek"),
        new("quality.suppression.delete", "DELETE", "/media/v1/quality/suppressions/{suppressionId}", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: een onderdrukking terugdraaien (Q9)", "Leeg"),
        new("quality.repair_requests", "GET", "/media/v1/quality/repair-requests", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: herstelverzoeken, alleen lezen (Q11; v1: altijd handmatig in MediaGuard)", "QualityHerstelverzoeken"),
        new("mediaguard.request", "POST", "/media/v1/mediaguard/request", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "MediaGuard: herstel van een bevinding aanvragen; in v1 altijd handmatig in MediaGuard met deeplink, nooit uitgevoerd of gesimuleerd (F4.5.4)", "MediaGuardVerzoekAntwoord", "MediaGuardVerzoek"),
        new("quality.detectors", "GET", "/media/v1/quality/detectors", JlAuth.SessieBeheerder, "quality", JlIdem.Geen, "Quality: precisie per detector en automatische verlaging", "QualityDetectoren"),
        new("quality.detector.reset", "POST", "/media/v1/quality/detectors/{detector}/reset", JlAuth.SessieBeheerder, "quality", JlIdem.Verplicht, "Quality: een verlaagde detector terugzetten", "QualityDetectorTerug"),
        new("recommendations.status", "GET", "/media/v1/recommendations/status", JlAuth.SessieBeheerder, "recommendations", JlIdem.Geen, "Aanbevelingen: status (gezondheid, model, providervolgorde; alleen aantallen)", "RecStatus"),
        new("recommendations.rebuild", "POST", "/media/v1/recommendations/rebuild", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: herberekening aanvragen (via de planner; hooguit één tegelijk)", "RecTaak"),
        new("recommendations.settings.get", "GET", "/media/v1/recommendations/settings", JlAuth.SessieBeheerder, "recommendations", JlIdem.Geen, "Aanbevelingen: instellingen van de module", "ModuleInstellingen"),
        new("recommendations.settings.put", "PUT", "/media/v1/recommendations/settings", JlAuth.SessieBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: instellingen wijzigen", "ModuleInstellingen", "ModuleInstellingenVerzoek", IfMatch: true),
        new("recommendations.export", "GET", "/media/v1/recommendations/export", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Aanbevelingen exporteren en de opgeslagen JSON teruglezen", "ModuleExport"),
        new("recommendations.purge", "POST", "/media/v1/recommendations/data/purge", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Aanbevelingen wissen na verificatie van de actuele export van hoogstens 24 uur oud", "ModuleWisResultaat", "ModuleWisVerzoek", WisModule: "recommendations"),
        new("recommendations.forget", "POST", "/media/v1/recommendations/me/forget", JlAuth.GebruikersSessie, "recommendations", JlIdem.Verplicht, "Vergeet mijn aanbevelingsgegevens (alleen eigen F2-rijen en cache; bevestig met WIS)", "RecVergeten", "RecVergetenVerzoek"),
        new("recommendations.backup", "POST", "/media/v1/recommendations/admin/backup", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Aanbevelingen: databasekopie zonder interacties maken", "RecExport"),
        new("recommendations.copies.purge", "POST", "/media/v1/recommendations/admin/copies/purge", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Aanbevelingen: alle kopieën en exports nu wissen", "RecKopieenGewist"),
        new("recommendations.evaluate", "POST", "/media/v1/recommendations/evaluate", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: offline-evaluatie op de eigen kijkhistorie plannen (toestemming nodig; hooguit één per uur)", "RecEvaluatieTaak", "RecEvaluatieVerzoek"),
        new("recommendations.export.create", "POST", "/media/v1/recommendations/export", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Aanbevelingen: export van de eigen F2-gegevens maken (zonder interacties; 503 bij te weinig ruimte)", "RecExportTaak", "RecExportVerzoek"),
        new("recommendations.exports", "GET", "/media/v1/recommendations/exports", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Aanbevelingen: de eigen exports met grootte, sha256 en vervaldatum", "RecExports"),
        new("recommendations.orphans.cleanup", "POST", "/media/v1/recommendations/admin/orphans/cleanup", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: wezen wissen na een export van hoogstens 24 uur oud", "RecWezenOpgeruimd", "RecWezenOpruimVerzoek"),
        new("recommendations.orphans.confirm", "POST", "/media/v1/recommendations/admin/orphans/confirm", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: wezen na een orphan_surge bevestigen", "RecWezenBevestigd"),
        new("recommendations.provider_order", "POST", "/media/v1/recommendations/admin/provider-order", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: Jelly Leon bovenaan de Similar-volgorde van één bibliotheek", "RecProviderVolgorde", "RecProviderVerzoek"),
        new("recommendations.provider_order.restore", "POST", "/media/v1/recommendations/admin/provider-order/restore", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: de bewaarde Similar-volgorde van één bibliotheek byte-gelijk terugzetten", "RecProviderHerstel", "RecProviderHerstelVerzoek"),
        new("recommendations.prepare_removal", "POST", "/media/v1/recommendations/admin/uninstall-prepare", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Aanbevelingen: verwijderen voorbereiden (volgorde terug, export)", "RecVerwijderVoorbereid"),
        new("recommendations.home", "GET", "/media/v1/recommendations/home", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: thuisrij Voor jou van de aanvrager (alleen zichtbare items)", "RecThuis"),
        new("recommendations.why", "GET", "/media/v1/recommendations/items/{id}/why", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: waarom dit item (verborgen = onbestaand: 404)", "RecWaarom"),
        new("recommendations.similar", "GET", "/media/v1/recommendations/items/{id}/similar", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: vergelijkbare items binnen de eigen toegang", "RecLijst"),
        new("recommendations.onboarding.candidates", "GET", "/media/v1/recommendations/onboarding/candidates", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: zichtbare genres en items voor de koude start", "RecKandidaten"),
        new("recommendations.settings.me.get", "GET", "/media/v1/recommendations/settings/me", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: eigen privacykeuzes", "RecProfielKeuzes"),
        new("recommendations.settings.me.put", "PUT", "/media/v1/recommendations/settings/me", JlAuth.GebruikersSessie, "recommendations", JlIdem.Verplicht, "Aanbevelingen: eigen privacykeuzes wijzigen (opt-in alleen door de gebruiker zelf)", "RecProfielKeuzes", "RecProfielKeuzesVerzoek", IfMatch: true),
        new("recommendations.feedback.post", "POST", "/media/v1/recommendations/feedback", JlAuth.GebruikersSessie, "recommendations", JlIdem.Verplicht, "Aanbevelingen: eigen feedback geven (niet interessant, meer of minder zoals dit)", "RecFeedback", "RecFeedbackVerzoek"),
        new("recommendations.feedback.list", "GET", "/media/v1/recommendations/feedback", JlAuth.GebruikersSessie, "recommendations", JlIdem.Geen, "Aanbevelingen: eigen feedback (cursor en limit)", "RecFeedbackLijst"),
        new("recommendations.feedback.delete", "DELETE", "/media/v1/recommendations/feedback/{id}", JlAuth.GebruikersSessie, "recommendations", JlIdem.Verplicht, "Aanbevelingen: eigen feedback ongedaan maken (die van een ander = 404)", "Leeg"),
        new("recommendations.onboarding.put", "PUT", "/media/v1/recommendations/onboarding/me", JlAuth.GebruikersSessie, "recommendations", JlIdem.Verplicht, "Aanbevelingen: eigen keuzes voor de koude start (alleen zichtbare items)", "RecOnboarding", "RecOnboardingVerzoek"),
        new("recommendations.admin.user_settings", "PUT", "/media/v1/recommendations/admin/users/{id}/settings", JlAuth.PersoonlijkeBeheerder, "recommendations", JlIdem.Verplicht, "Aanbevelingen: huishoudvelden van een gebruiker alleen op uit vergrendelen", "RecProfielKeuzes", "RecVergrendelVerzoek", IfMatch: true),
        new("overname.stand", "GET", "/media/v1/overname", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Overname uit Emby: stand, instellingen zonder sleutelwaarden, lopende run en runs", "OvernameStand"),
        new("overname.run", "GET", "/media/v1/overname/runs/{id}", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Geen, "Overname uit Emby: rapport met afhandellijst per gebruiker en het opgeslagen akkoord", "OvernameRun"),
        new("overname.instellingen", "PUT", "/media/v1/overname/instellingen", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: Emby-adres, padvertalingen en gebruikerskoppelingen opslaan", "OvernameStand", "OvernameInstellingen"),
        new("overname.sleutels", "PUT", "/media/v1/overname/sleutels", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: sleutels in de geheimenmap zetten (teruglezen toont alleen of ze zijn ingesteld)", "OvernameStand", "OvernameSleutels"),
        new("overname.inventaris", "POST", "/media/v1/overname/inventaris", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: inventaris lezen en het blijvende exportarchief maken", "OvernameStand"),
        new("overname.proefrun", "POST", "/media/v1/overname/proefrun", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: droge proefrun starten (beide servers alleen gelezen)", "OvernameStand"),
        new("overname.delta", "POST", "/media/v1/overname/delta", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: laatste delta voorbereiden (nieuwe proefrun na een overzetting)", "OvernameStand"),
        new("overname.akkoord", "POST", "/media/v1/overname/runs/{id}/akkoord", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: akkoord op elk verschil van een run opslaan", "OvernameRun", "OvernameAkkoord"),
        new("overname.overzetten", "POST", "/media/v1/overname/overzetten", JlAuth.PersoonlijkeBeheerder, null, JlIdem.Verplicht, "Overname uit Emby: overzetten na volledig akkoord op het plan", "OvernameStand", "OvernameOverzetten"),
    ];

    public static RouteSpec Zoek(string id) =>
        Alle.FirstOrDefault(r => r.Id == id) ?? throw new InvalidOperationException("Onbekende route-ID: " + id);
}
