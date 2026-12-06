# Wijzigingen in Jelly Leon

## Onuitgebracht

- S-G4-51 (B03-011 serverdeel, Z-20): offline downloaden. Upstream dwingt recht, kindergrens, ingetrokken token en uitgezet account al af, dus geen nieuwe servercode. Vastgelegd met UG-GEM-22 t/m UG-GEM-26 en de proef `tools/jelly-leon/e2e/download_proef.py` (7 controles, fork-image en stock gelijk). Statische streams negeren het downloadrecht (stockgedrag): vervolgpunt. Clientdeel is S-G4-52; hardware NIET GEVALIDEERD.
- S-G4-11 (B03-029 serverdeel, JLT-09 deel connector): Watch Together voor de Hub. `/connector/v1/items?type=watch_together_stats` geeft alleen aantallen (actieve groepen, deelnemers, volgers, VPN, extern, transcoderend, p95-drift over 24 uur, haperingen, decoratorstatus; onbekend is `unknown`), events `media.watchgroup.started`, `.ended`, `.degraded` (`laggard`, `follower_lost`) en `.blocked` (`not_invited`, `kid_vpn_mix`) via de outbox met ondoorzichtig groeps-ID en een vaste reden (classificatie internal, nooit namen, titels, paden, IP-adressen of chattekst), en health-check `watch_together_mediaguard` (G8, uurlijks via de bestaande MediaGuard-viewerclient, alleen GET). Hub-JWT en rolcontrole als de overige connectorroutes. OpenAPI: schema `WatchTogetherStatsItem`. Tegen de echte Hub NIET GEVALIDEERD.
- S-G4-14 (B03-058, JLT-38 deel connector): Quality voor de Hub. `/connector/v1/items` geeft `quality_summary` (open per ernst, dekking, validatielabel) en `quality_finding` (ondoorzichtig ID, geen item-ID, titel, pad of logregel; onderdrukte bevindingen niet), `/connector/v1/evidence/{id}` geeft alleen meetwaarden, tijdvensters en detector (404 zonder inhoud bij onbekend of onderdrukt), events `media.quality_finding.detected` en `.resolved` via de outbox (ontdubbeld, hooguit 16 KiB, groter wordt geweigerd), health-checks `quality_worker`, `quality_media_mount` en `quality_mediaguard` met de tijd van de meting. `propose`, `apply` en `rollback` blijven 501. Het itemtype `quality_finding` leest nu uit `qc_findings` (voorheen de proeftabel). OpenAPI: route `connector.evidence` met schema `ConnectorBewijs`.
- S-G4-14-HERSTEL (B03-058): incidentregels van Quality hersteld. Een onderdrukte bevinding krijgt geen `detected` meer; `resolved` gaat alleen uit als er een `detected` is uitgestuurd (teller `gemeld` in `qc_findings`, migratie 9; oneven = incident open op de Hub); `Vervallen()` meldt `resolved` (`how` = `file_removed`) na de transactie; een heropende bevinding die al `resolved` was krijgt weer een `detected` (eventversie = teller plus 1). Werkelijke contractvorm, ter correctie van de eerdere omschrijving: `quality_summary` heeft `open` (sleutels `hoog`, `middel`, `aanwijzing`, `onbekend`; dus geen `severity`), `files_known`, `coverage` en `validation`; er zijn geen `worker`, `pause_reason` of `confidence` in. De eventlading gebruikt `ernst`, het itemtype `quality_finding` gebruikt `severity`.
- S-G4-13 (B03-049 P4-deel, JLT-25 serverdeel): de gesynchroniseerde kopie is een gewoon extern spoor met de markering in de naam
  (Title `Gesynchroniseerd`), nooit `IsDefault` of `IsForced`, en verandert PlayMethod en TranscodeReasons niet; na depubliceren
  is het antwoord gelijk aan stock. Geen client- of core-patch, geen nieuwe naam. Proef `tools/jelly-leon/e2e/ondertitelspoor_proef.py`
  (stock 12.4, 20 combinaties, negatieve proef met `--negatief`, voor/na-bewijs van UserData en media; stap in de CI-job b03-harnas),
  test `PublicatieTests.GepubliceerdeNaamDraagtDeMarkeringEnNooitEenVlag` en `CLIENT_COMPAT_MATRIX.md` §8. Echte clients en NAS
  NIET GEVALIDEERD.
- S-G3-27 ronde 2: `b03h diffrun` doet na het aanzetten van de modules een echte bibliotheekscan en wacht op de jobs (bovengrens 300 s, niet afgeronde job in het rapport), beperkt de MediaStreamInfos-vrijstelling tot het gepubliceerde item en legt de media-sha256 voor en na vast (`test-evidence/s-g3-27-r2-*`)
- S-G3-27 (JLT-63, JLT-64, JLT-65, JLT-24, JLT-35, JLT-05): compat-regressie en differentiële run, run 1 van 5, op commit 65e2d208d374 met alle zeven modules aan (`test-evidence/s-g3-27-65e2d208d3-*`). Nieuw: `tools/jelly-leon/e2e/syncplay_genodigde_proef.py` (rooktest: een genodigde ziet een privégroep pas na uitnodiging in de gewone SyncPlay-lijst en kan joinen). Geen wijziging aan server, plugin of image.
- S-G3-21 (B03-026, JLT-07): emulatorproef van de volgmodus (`python -m b03h volgmodus`, evidence `jlt-07-volgmodus.json`): stock androidtv 0.19.10 en de Jelly Leon-debugbuild, 34 acties, p95 positieverschil 1,4 s (1,5 s met eigen meetonzekerheid; B03-020-onzekerheid nog open), stoptijd 0,61 s, geen pauze/hervat-lus. De volgende aflevering gaat nu als Stop + Play van de rest van de wachtrij (stock androidtv negeert NextTrack en StartIndex). Swiftfin en echte tv's NIET GEVALIDEERD.
- Kwaliteit en MediaGuard (B03-056, S-G3-15): alleen-lezen koppeling met MediaGuard via de viewerclient (rolcontrole bij start en elk uur, fail-closed), item-koppeling met `ambiguous_mg_item`, herstelverzoek `POST /media/v1/mediaguard/request` met altijd `handmatig_in_mediaguard` en deeplink, foutgedrag voor 401, noodstop en 429; geen netwerkclient in de plugin (ADR-0032), het Hub-vervoer blijft open. Ronde 2: zonder vervoer geeft het herstelverzoek 503 `dependency_unavailable` (reason `hub_not_linked`) in plaats van 202; een bevinding op `herstel_aangevraagd` wordt bij een nieuwe scan weer `heropend` of vervalt, zolang er geen readback is.
- Kwaliteitscontrole: bewijs, verificatie, feedback en onderdrukkingen (B03-055, JLT-34): bewijs per bevinding (route Q5, alleen beheerders, zonder paden, titels of ondertiteltekst), een verificatierun met een venster van plus en min 10 s en één thread (`not_reproducible`, `storage_read_error`), feedback bevestigd of onterecht per bestand, serie of bibliotheek (Q6) en onderdrukkingen (Q9), automatische verlaging van een detector naar aanwijzing bij een precisie onder 0,8 na 20 labels, en export en import van de regels (Q12). Miniaturen (Q5b) en "Meld een probleem" (Q8) geven 501 (BG-24). Migratie 6 van `quality.db` is alleen toevoegend. Zie `docs/platform-v2/test-evidence/s-g3-14-quality-bewijs-feedback.md`.
- Kwaliteitscontrole niveau 3 (B03-054, JLT-32, JLT-33): taal van de ondertiteltekst tegen de tag en ondertitelsync via de F3-toolkit (`subtitle.inventory` en `subtitle.sync`), zonder eigen meter. Bevindingen `subtitle_language_mismatch`, `subtitle_offset`, `subtitle_framerate_drift`, `subtitle_wrong_version`, `dialogue_missing_in_default_track`; wat niet te meten is (audiotaal zonder STT, beeld- en WebVTT-ondertitels, toolkit weg) is `onbekend` met reden. Zie `docs/platform-v2/test-evidence/s-g3-13-quality-niveau-3.md`.

- S-G3-08 (B03-047, JLT-24) publiceert gesynchroniseerde ondertitels: hoofdkopieën met revisies in eigen opslag
  (`subtitles.db` + bestanden met sha256), publicatie als `<video>.Gesynchroniseerd.<taal>.srt` in de interne metadatamap van
  het item (atomisch, nooit overschrijven, nooit standaardspoor; een metadatapad in een mediamap geeft `storage_blocked`, ook met
  SaveSubtitlesWithMedia), daarna één refresh in `ValidationOnly` (UG-GEM-21). `RememberedSelectionPolicy` kent alleen `hold`:
  zou een onthouden spoorkeuze verschuiven, dan wacht de kopie op de beheerder (`GET`/`POST /media/v1/subtitles/publication`:
  vrijgeven, alles depubliceren, stroomonderbreker opheffen). Depubliceren alleen na controle van pad, token en sha256, anders
  een incident; bij module uit en bij verwijderen van de plugin; een later menselijk NL-spoor verbergt de kopie; na een
  MediaGuard-vervanging opnieuw koppelen met een stroomonderbreker (> 5 % of > 50 wezen). Diffrun `--publicatie` met
  `toegestaan-subtitles.json` (alleen MediaStreamInfos en BaseItems.Data). Echte NAS NIET GEVALIDEERD.
- S-G3-08 ronde 2 (B03-047): een metadatawortel in een mediamap geeft storage_blocked; een lege bibliotheeklijst (start)
  laat de kopie te_publiceren met reden bibliotheek_onbekend tot de lijst geladen is (fail-closed, herstelt vanzelf);
  een nieuwe revisie depubliceert eerst de oude publicatie (sha-controle) en ontloopt BG-19c en opnieuw koppelen niet
  meer; een nieuwe revisie van een kopie die vervangen_door_menselijk of gedepubliceerd is, blijft verborgen;
  vervangsignalen blijven bij de stroomonderbreker bewaard in publicatie_staat en worden na ontdooien verwerkt (alleen
  een echte bevriezing geeft ze vrij); Status wacht niet op het slot; de configuratie schrijft altijd hold terug.
- S-G3-20 (B03-026, JLT-07 unitdeel) voegt de volgmodus toe voor clients zonder SyncPlay (Android TV, Swiftfin; BG-10 optie 1,
  geen clientpatch): `GET /media/v1/watch/sessions/followable`, `POST /media/v1/watch/groups/{id}/followers` en `DELETE /media/v1/watch/groups/{id}/followers/{sessionId}`.
  Een eigen sessie van de gebruiker volgt de groep: Play, Pause, Unpause, Seek en volgende aflevering worden gespiegeld met de
  eigen groepssessie als controllingSessionId (nooit leeg; de analyzer weigert een lege ID, `EnableRemoteControlOfOtherUsers`
  speelt geen rol). Pause en Unpause krijgen een toestandscontrole met één herhaling en dan `niet_synchroon`; een positiecorrectie
  boven 2 s komt hooguit één keer per 15 s; label "Volgen (±2 s)". Het volgen stopt bij een weggevallen controller, lidmaatschap
  of kindregel. E2 en E9 tonen `followers_count`, `follow_mode` en `followers`. Ronde 2: elk commando dat het afspelen raakt (Seek, Pause, Unpause, volgende aflevering) gaat alleen naar een volger als beide titels bekend en gelijk zijn, anders stopt het volgen met `andere_titel` of `titel_onbekend` (harde eis kijkvoortgang); Pause en Unpause die upstream negeerde (groep al Paused of Playing) worden niet gespiegeld, in Waiting en Idle wel; de analyzer zoekt de controllingSessionId op parameternaam. Zie ADR-0048. Emulatorbewijs volgt in S-G3-21;
  Swiftfin en echte tv's NIET GEVALIDEERD.
- S-G3-19 (B03-025, JLT-03) voegt het haperbeleid per Watch Together-groep toe in E3: `wachten` (upstream, 30 s; standaard
  voor een nieuwe groep, BG-13) of `doorgaan_na_wachttijd` (instelling `WatchTogether.LaggardGraceSeconds`, standaard 10 s,
  bereik 3-25). Bij `doorgaan_na_wachttijd` hervat de plugin na de wachttijd de groep met een UnpauseGroupRequest namens een
  deelnemer die klaar is, alleen in Waiting, als de bedoeling spelen vaststaat en na een hercontrole onder het groepsslot;
  bij twijfel niets (ook als upstream een deelnemer kent die niet via de plugin joinde). Slot per groep. De plugin stuurt nooit IgnoreWaitGroupRequest. Capabilities meldt `laggard_policy` nu als `plugin`.
  Racetest 250 reeksen (seed 20261203). Hapermeting NIET GEMETEN (machinelast). Zie UG-F1-3 en ADR-0032.
- S-G3-18 (B03-023) voegt kinderregels toe aan Watch Together: een kind (gemeenschappelijke `IsKid`) ziet en joint alleen
  groepen waarin iedereen een ingestelde verzorger (nieuwe instelling `WatchTogether.KidGuardians`) of volwassen beheerder
  is, alleen via het lokale netwerk (VPN en extern nooit) en binnen zijn toegangstijden; daarbuiten haalt de bewaking het
  kind via upstream LeaveGroup uit de groep met een melding. De bewaking toetst elke 30 s de hele groep van een kind opnieuw
  (netwerkwissel, account dat kind werd, onbekende deelnemer) en blijft draaien als een melding faalt of hangt. Een kind
  maakt alleen via het lokale netwerk en binnen zijn toegangstijden een groep. Tailscale-IPv6 (fd7a:115c:a1e0::/48) telt
  als VPN, andere ULA-adressen als extern; een reverse proxy moet in `KnownProxies` staan. Een wachtrij met een titel die een kind in de groep niet mag
  zien, wordt stil geweigerd (UG-F1-2). E4 en E6 volgen dezelfde verzorgerregel. Geen nieuwe routes. Zie ADR-0046 (aanvulling).
- S-G3-17 (B03-022) voegt zichtbaarheid per Watch Together-groep toe (`open`, `huishouden` als standaard, `prive`), als filter
  op de upstream SyncPlay-lijst, -groep en -join; niet zichtbaar geeft hetzelfde antwoord als niet bestaand. Nieuw:
  `PUT /media/v1/watch/groups/{groupId}/meta` (`If-Match`), uitnodigingen (`POST/DELETE .../invites`, `GET /media/v1/watch/invites`,
  `POST .../invites/{inviteId}/decline`), deelnemer verwijderen via LeaveGroup met audit, en de alleen-lezen
  `GET /media/v1/watch/admin/rights-check`. De module wijzigt nooit UserPolicy. Zie ADR-0046.
- S-G3-22 (B03-074) voegt hoofdstuk- en ondertitelsignalen toe aan de segmentdetectie (cues uit de bestandspas, cacheversie 3,
  machinevertalingen nooit bewijs, alleen zwakke fusie), families van terugkerende fragmenten en de routes
  `GET /media/v1/segments/families` en `PUT /media/v1/segments/families/{familyId}` (redacteur, `If-Match`). Zie ADR-0045.
- S-G3-02 (B03-053) meldt de zeven jobtypes `quality.inventory`, `quality.structure`, `quality.sample`,
  `quality.full_pass`, `quality.dialogue_contrast`, `quality.verify` en `quality.readback` aan bij de ene planner, met
  kostenklasse en een schatting per codec en resolutie. `GET /media/v1/planner` toont ze onder `taaktypen`. Geen eigen
  planner, venster of werker; Quality bij een bezette GPU-lane blijft stil (G6c). Zie ADR-0043.
- S-G3-04 voegt de telemetrieroute `POST /media/v1/watch/telemetry` (E10) toe voor Watch Together, met idempotentie op
  `window_id`, een grens van één melding per 10 s per gebruiker en een bewaartermijn van 30 dagen (daarna
  daggemiddelden 180 dagen). `GET /media/v1/watch/capabilities` meldt `telemetry` en het nieuwe `sync_seed`
  (instelling `WatchTogether.SyncSeed.Enabled`). Alleen het serverdeel van B03-024; het webdeel is S-G3-24.
- S-G3-01 (B03-050) legt het fundament van Quality: versietabel `qc_schema` met kopie vóór elke migratie,
  `degraded` na een mislukte migratie, `down` en 0 scans bij een schrijfbare mediamount, een waarschuwing als de server zelf
  in de mediamappen schrijft, geen enkele analyzeruitzondering in Quality, en de routes Q1 (`QualityStatus`) en Q13
  (`GET/PUT /media/v1/quality/config`). Zie ADR-0041.
- KLEIN-109 zet de manifestvalidator in CI op
  `appstore-en-fork@a994c2a51f45b81b2c48c6533b0ccf51ba857f5a`.
  Deze versie verwerkt de aanvulling C-12 voor accounts, geheimnamen en kluisverwijzingen.
