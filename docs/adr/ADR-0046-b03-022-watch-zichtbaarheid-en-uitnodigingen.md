# ADR-0046 — B03-022: zichtbaarheid, uitnodigingen en deelnemersbeheer in Watch Together

- **Status:** Aanvaard (2026-12-01, S-G3-17). Plugindeel van B03-022; stock-web en officiële apps volgen in S-G3-27 en S-G4-30.
- **Werkpakket:** B03-022 (JLT-05 deel privacy en uitnodigingen, JLT-09 deel geen gewijzigde UserPolicy).
- **Besluit gebruiker:** BG-11 optie 1, standaard `huishouden`: gasten en kinderen zonder verzorger zien niets.
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/WatchPrivacyTests.cs`,
  `Analyzer/ServerAbiWitteLijstTests.cs`, de proefassembly (`analyzer_proef.py`) en
  `tools/b03-harnas/tests/test_diffrun.py::test_toegestane_lijst_sluit_userpolicy_uit`.
- **Bouwt voort op:** ADR-0032 (analyzer), B03-021 (decorator rond `ISyncPlayManager`, WT-1).

## Besluit

1. **Zichtbaarheid** per groep: `open`, `huishouden` (standaard, BG-11) of `prive`, in `wt_group_meta`. Het filter zit in de
   decorator op `ListGroups`, `GetGroup` en `JoinGroup`, dus ook op de upstream-routes `/SyncPlay/List`, `/SyncPlay/{id}` en
   `/SyncPlay/Join`. Een groep is zichtbaar voor een lid, de eigenaar en een genodigde met een open uitnodiging; bij
   `huishouden` én bij `open` ook voor elk volwaardig huishoudaccount (geen gast, geen kind, niet verborgen, niet
   uitgeschakeld) en een volwassen beheerder. **Besluit regisseur (ronde 2, veiligste keuze bij BG-11):** ook bij `open`
   zien en joinen gasten, verborgen gebruikers en kinderen zonder verzorger niets; `open` verschilt in v1 voor de
   zichtbaarheid dus niet van `huishouden` (alleen de regel `kind_in_groep` bij het omzetten). De relatie kind-verzorger
   volgt in S-G3-18. Bij twijfel (account niet te lezen, fout in de opslag) niet zichtbaar.
   Een join op een niet-zichtbare groep krijgt exact het upstream-antwoord voor een onbekende groep
   (`SyncPlayGroupDoesNotExistUpdate` met lege id); de eigen routes geven 404 voor beide gevallen. Geen core-patch.
2. **E3** `PUT /media/v1/watch/groups/{groupId}/meta`: eigenaar of volwassen beheerder, `Idempotency-Key` en `If-Match`
   verplicht (428 zonder, 412 bij een oude ETag). `open` met een kind of onbekend account in de groep geeft 422
   `kind_in_groep`; `doorgaan_na_wachttijd` geeft 422 `route_uit` (BG-13). Elke wijziging komt in `wt_audit`.
3. **E4–E7** uitnodigingen in `wt_invite`: alleen bestaande, niet-verborgen huishoudaccounts met SyncPlay-recht; elke andere ID
   (bestaat niet, verborgen, gast, kind, uitgeschakeld, zichzelf, al lid) krijgt dezelfde reden `niet_uitnodigbaar`. Levensduur
   standaard 120 minuten (5–1440), hooguit 20 per aanroep en 20 per uitnodiger per uur (daarna 429 met `Retry-After`).
   Kind en gast kunnen niet uitnodigen (403). Een open uitnodiging maakt de groep zichtbaar; een join via upstream geldt als
   accepteren. Intrekken (E5), lijst (E6) en afwijzen (E7) geven 409 bij een verlopen, ingetrokken, geaccepteerde of
   afgewezen uitnodiging. Een verlopen of ingetrokken uitnodiging geeft geen toegang meer. E7 geeft `group_ended` alleen
   bij een open uitnodiging (dan is de groep zichtbaar); anders hangt het antwoord niet af van het bestaan van de groep.
   Een bewaard idempotentie-antwoord (E4) dat het ID van een verwijderd account noemt, wordt bij `UserDeleted` gewist (JLT-65).
4. **Melding** aan de genodigde alleen via `InviteNotifier` (DisplayMessage met lege controllingSessionId). JL0001 weigert
   `SendMessageCommand` en elk ander Send-commando elders; de enige twee uitzonderingen staan in
   `JellyLeon.AnalyzerUitzonderingen.txt` (InviteNotifier en het join-antwoord van de decorator).
5. **E8** deelnemer verwijderen: eigenaar of volwassen beheerder, via upstream `LeaveGroup` voor elke sessie van de deelnemer
   (`DeelnemerVerwijderaar`, de enige plek met een zelfgemaakt verzoek). Onder één slot worden eerst de open
   uitnodigingen aan die deelnemer ingetrokken en de audit geschreven, daarna volgt LeaveGroup; faalt de opslag, dan volgt
   geen LeaveGroup en krijgt de aanroeper de fout. `wt_audit` bewaart actor en doel als HMAC-pseudoniem met een eigen
   doellabel (niet terug te koppelen aan de `participant_id` van E9); bij `UserDeleted` worden ze vervangen door
   `verwijderd-<kort>` en verdwijnen de uitnodigingen van en aan het account. Audit 180 dagen, uitnodigingen 24 uur na afloop.
6. **E16** `GET /media/v1/watch/admin/rights-check`: alleen lezen (gebruikers, netwerkinstellingen, decoratorstatus). De
   module wijzigt nooit UserPolicy of serverinstellingen; adviezen gaan naar het Jellyfin-dashboard. Zelftest, waargenomen
   bron-IP en MediaGuard staan op `onbekend`, Tailscale op `niet_te_verifieren`.
7. **Toegestane verschillen** voor de differentiële run: `tools/b03-harnas/toegestaan-modules.json` blijft leeg. Watch
   Together schrijft alleen in de eigen opslag; een test bewaakt dat de lijst nooit Users, Permissions, Preferences of
   AccessSchedules bevat.

## Gevolgen en grenzen

- Kijkgeschiedenis, MediaGuard-voortgang en Emby worden niet geraakt; alleen de eigen Watch Together-database (additieve migratie).
- Zonder actieve decorator geven E3, E4 en E8 501 `watch_privacy`; E16 adviseert dan SyncPlay op Geen voor kinderen en gasten.
- De relatie kind–verzorger staat in de aanvulling B03-023 hieronder.
- Open (VERSIE 2): E8 bij `huishouden` of `open` houdt de verwijderde niet buiten (opnieuw joinen kan); Retry-After bij een
  grote batch kan te kort zijn.
- NIET GEVALIDEERD (echte NAS): echte apparaten en echte Tailscale (JLT-06, STAPPEN_P6.md).

## Aanvulling B03-023: kinderprofiel en ouderlijk toezicht (S-G3-18)

Kind = de gemeenschappelijke `KidPolicy.IsKid` (BG-03 optie 1: voorgesteld of bevestigd telt als kind); een account dat
niet te lezen is, telt overal als kind. Geen eigen definitie in de module.

1. **Verzorgers.** Instelling `WatchTogether.KidGuardians` (BOUWPLAN F1.7): per kind een lijst gebruikers-ID's. Leeg =
   alleen volwassen beheerders. Een verzorger telt alleen als hij zelf volwaardig huishoudlid is (geen gast, kind,
   verborgen of uitgeschakeld account). `UserDeleted` haalt het account als kind en als verzorger uit de lijst. Er is
   nog geen beheerscherm (S-G4-44); de beheerder zet de lijst in de pluginconfiguratie.
2. **Zien en joinen.** Een kind ziet en joint een groep alleen als elke deelnemer bekend is, bij hem mag (het kind zelf,
   een verzorger of een volwassen beheerder) en via het lokale netwerk meedoet, het kind zelf lokaal is en binnen zijn
   toegangstijden valt. Privé alleen met een open uitnodiging van iemand die bij hem mag. Een volwassene komt alleen bij
   een kind als hij bij dat kind mag en hij en het kind lokaal zijn. Een deelnemer die de module niet kent (bijvoorbeeld
   na module uit en weer aan) telt als kind, tenzij een live sessie hem als volwassene aanwijst; zonder live sessie of
   zonder groepsinformatie is de groep niet te beoordelen (fail-closed). Niet zichtbaar geeft hetzelfde antwoord als niet
   bestaand (BG-11). Een kind maakt alleen een nieuwe groep via het lokale netwerk en binnen zijn toegangstijden
   (dezelfde voorwaarde als een join); anders weigert de decorator (geen groep, leeg antwoord).
   Broers en zussen komen dus niet bij elkaar in een groep (strenge stand, geen instelling).
3. **Netwerk.** `SessionInfo.RemoteEndPoint`: 100.64.0.0/10 en het Tailscale-bereik fd7a:115c:a1e0::/48 zijn altijd VPN;
   elk ander ULA-adres (fc00::/7) is extern (besluit regisseur, ronde 2); anders `INetworkManager.IsInLocalNetwork`.
   Onleesbaar adres of ontbrekende of falende netwerkdienst = extern (F1.4.4, fail-closed). VPN of extern nooit samen met
   een kind; geen instelling om dat toe te staan. **Voorwaarde:** staat er een reverse proxy vóór Jelly Leon, dan moet
   die in `KnownProxies` van de netwerkinstellingen staan. Anders is `RemoteEndPoint` het adres van de proxy en telt
   elke sessie (ook extern verkeer) als lokaal.
4. **Uitnodigingen.** Een kind kan niet uitnodigen (403 `kid_cannot_invite`). E4 nodigt een kind alleen uit als de
   uitnodiger bij het kind mag, anders de ene reden `niet_uitnodigbaar`. E6 toont een kind alleen uitnodigingen van wie
   bij hem mag.
5. **Wachtrij.** De decorator weigert `PlayGroupRequest` en `QueueGroupRequest` als een kind (of een niet te lezen
   account) in de groep een item niet mag zien: dezelfde controle als upstream (`IsVisibleStandalone`, UG-F1-2), stil
   zoals upstream, zonder update, bericht of titel in de log. Een join op een groep met zo'n wachtrij weigert upstream zelf.
6. **Bewaking na de join.** De bewaking toetst elke 30 s (eis: elke 60 s, binnen 90 s weg) elke sessie van een kind in
   een groep opnieuw met dezelfde regels als bij de join: binnen de `AccessSchedules` (zelfde regel als upstream, lokale
   tijd), het kind en elke deelnemer lokaal, elke deelnemer bekend en bij het kind toegestaan. Zo gaat een kind ook uit de
   groep als een deelnemer naar VPN of extern wisselt, een volwassene in de groep kind wordt, of een verzorger wordt
   verwijderd. Het kind gaat via upstream `LeaveGroup` uit de groep, met een systeembericht via `InviteNotifier`
   ("Je kijktijd is voorbij. Je bent uit de Watch Together-groep gehaald." bij de toegangstijd, anders "Je bent uit de
   Watch Together-groep gehaald."). Het weghalen gebeurt vóór de melding. Een melding wacht hooguit 10 s per sessie en
   stopt direct bij het stoppen van de bewaking; elke fout in een melding of een stap wordt gelogd en de lus loopt door.
7. **E16 en Hub.** E16 waarschuwt bij een kind met `CreateAndJoinGroups` en adviseert SyncPlay op Geen zolang de
   decorator niet actief is (al uit B03-022). De Hub-rol `kind` krijgt 403 `role_kind` op elke connectorroute.
8. **Chat en volgmodus** bestaan nog niet (BG-12 uit; volgmodus in een latere stap). Wie ze bouwt, past deze regels toe.

Gevolgen: de module schrijft nog steeds nooit in UserPolicy; KidGuardians staat in de XML-pluginconfiguratie. Een
netwerkwissel ná de join wordt binnen een bewakingstik (30 s) opgemerkt, niet direct. Open (VERSIE 2): een oude open uitnodiging van een niet-verzorger blokkeert een nieuwe van de verzorger tot ze verloopt of is
ingetrokken. NIET GEVALIDEERD (echte NAS): echte apparaten, echte accounts en echte Tailscale.
