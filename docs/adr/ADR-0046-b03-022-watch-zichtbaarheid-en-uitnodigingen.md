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
- Open: de relatie kind–verzorger volgt in S-G3-18 (B03-023); tot dan ziet een kind alleen groepen waarin het lid is.
- Open (VERSIE 2): E8 bij `huishouden` of `open` houdt de verwijderde niet buiten (opnieuw joinen kan); Retry-After bij een
  grote batch kan te kort zijn.
- NIET GEVALIDEERD (echte NAS): echte apparaten en echte Tailscale (JLT-06, STAPPEN_P6.md).
