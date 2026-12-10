# ADR-0053 — P5: gedeelde adresregel voor model-apps, mt-client en taaktype subtitle.translate

- **Status:** Aanvaard (2026-12-09, S-P5-100, S-P5-102, S-P5-104; aangevuld 2026-12-10 met S-P5-105, S-P5-106, S-P5-107 en
  S-P5-111). Programmafase P5; niet getoetst tegen de echte mt-app uit S-P5-103, de motor is in alle tests een mock.
- **Taken:** B03-044 (pluginkant), B03-045 (pijplijn), B03-046 (score en kalibratie), B03-048 (beoordeling, serverdeel),
  B03-049 (events, connector, beheerpagina), C1.3-JL-09 (model-apps en image), JLT-21, JLT-27 en JLT-29 (deels), basis voor B03-038.
- **Bewaking:** `ModelAppsTests`, `VertalingTests`, `VertaalPijplijnTests`, `VertaalKwaliteitTests`, `BeoordelingTests`,
  `PlannerTests`, `HttpLaagTests`, `RoutetabelTests`, `OpenApiDriftTests`, `ContractOpsommingTests`, `PrivacyTests`,
  `BrowserTussenpersoonTests`; `test_werker.py` (imagebewaking), `test_subtitles_pagina.py` (beheerpagina).

## Besluiten

1. **Eén adresregel** (`Core/ModelApps/LokaalAdres.cs`). Toegestaan: loopback, RFC 1918 en ULA (fc00::/7). Geweigerd:
   100.64/10 (CGNAT), publiek, link-local (169.254/16, fe80::/10, dus ook metadata-adressen), 0.0.0.0/8 en `::`.
   IPv4-gemapte IPv6-adressen worden eerst teruggebracht naar IPv4. `MediaGuardAdres` gebruikt dezelfde regel. Alleen de
   latere embeddingbron (B03-038) mag CGNAT toelaten, met de vlag `Embeddings.AllowCgnatRange`; de vertaalmotor nooit. Een basisadres heeft schema http of https, geen gebruikersdeel,
   query of fragment.
2. **Eén vervoerder** (`Core/ModelApps/ModelAppVervoer.cs`) en die staat als enige nieuwe klasse op `Regels.NetwerkKlassen`
   (ADR-0032, kop "HTTP-laag en netwerk"). Per verzoek een eigen `SocketsHttpHandler` zonder pool, proxy of cookies; de
   naam wordt zelf omgezet en elk adres getoetst, verbonden wordt met het getoetste IP (Host en SNI blijven de naam), zodat
   DNS-rebinding tussen toets en verbinding geen ander adres oplevert. Doorverwijzingen worden nooit gevolgd: een 3xx is de
   fout `doorverwijzing`. Verbinden 5 s, lezen 15 s, antwoord hooguit 4 MiB. De vervoerder stuurt alleen het geheim van de
   model-app, nooit een token van de server. Een toewijzing `AllowAutoRedirect = false` (`OmleidingUit`) is het enige
   omleidingslid dat de analyzer daar toelaat.
3. **Alleen via de validator.** `MtVertaalClient` controleert in vaste volgorde: aan/uit, motor, adres, vastgelegde
   sha256 van het modelartefact, geheim, `/readyz`, `/translate/v1/models` (licentie CC-BY-4.0, Apache-2.0 of MIT, nooit
   NC; `artifact_sha256` gelijk aan de ingestelde waarde; taalpaar en-nl). Pas daarna gaat er een batch naar
   `/translate/v1/batch`. Elk antwoord wordt streng gelezen (zelfde model en revisie, beide verplicht; zelfde aantal en volgorde van id's,
   precies de sleutels id en text, geen lege uitvoer voor niet-lege bron, lengteverhouding 0,5 tot 2,0). Statussen:
   `uit`, `beschikbaar`, `onbereikbaar` en `geweigerd`. Uit of geweigerd geeft 501 `capability_unavailable`, onbereikbaar
   503 `engine_unavailable` met Retry-After; nooit een nagebootst succes.
4. **Paden volgen het plan.** De opdracht noemde `POST /v1/translate`; gebouwd is wat het bouwplan (B03-044) en de
   apptabel vastleggen: `GET /readyz`, `GET /translate/v1/models`, `POST /translate/v1/batch`.
5. **Geheim.** Alleen in de geheimenmap (`mt.secret`, 0600, atomair via `SecretStore`), in te stellen met
   `PUT /media/v1/subtitles/engine/secret` (persoonlijke beheerder). Antwoorden tonen hooguit de laatste vier tekens.
   De route vraagt een Idempotency-Key (de vrijstellingslijst van contract §5 blijft ongewijzigd); daardoor staat een
   sha256 van het verzoek in de idempotentietabel, nooit het geheim zelf. Een geheim heeft 16 tot 512 zichtbare tekens.
6. **De pijplijn draait in de plugin, niet in de werker.** De plantitel noemt "in de werker"; gebouwd is de pijplijn in C#
   (`VertaalPijplijn.cs`), zodat de Python-werker het geheim van de motor nooit ziet. De planner krijgt daarvoor de
   standaardmethode `IBatchUitkomst.VoerZelfUitAsync`: geeft een module een taak terug, dan voert de planner die uit zonder
   de werker. Alleen `subtitle.translate` gebruikt dat; rustbudget, A310-regel en wachtrij blijven die van de planner.
7. **Taaktype `subtitle.translate`, standaard uit.** Batches van hooguit 512 segmenten en 900 KiB (onder de 1 MiB van de
   motor). Idempotent op bronhash, model, revisie, pijplijnversie en doeltaal. De uitvoer gaat als nieuwe revisie
   (`rNNN.srt`) in de eigen opslag van de plugin, met herkomst `machinevertaling`; nooit een schrijfactie op `/media`.
   Nieuwe tabellen (`vertaling`, `vertaling_revisie`, `vertaalgeheugen`) zijn toevoegend en bevatten geen accountgegevens.
8. **Geen modellen in de image.** `jl_werker.inventaris.VERBODEN` weigert bij de imagebouw torch, transformers,
   ctranslate2, sentencepiece, faster-whisper en auditok in de SBOM; `imageproef.sh` zoekt in de CI-job image naar
   modelgewichten (`*.safetensors`, `*.pt`, `*.pth`, `*.ckpt`, `*.gguf` en CT2 `model.bin`).

9. **Score en besluit (S-P5-105, F3.3.10).** `VertaalKwaliteit` scoort deterministisch zonder referentie:
   0,25 structuur + 0,25 taal + 0,20 trouw + 0,15 leesbaarheid + 0,15 sync. Harde blokkades gaan vóór de score
   (`structuurfout`, `lege_cues`, `onvertaald`, `herkomst`). Onder `RejectBelowScore` (standaard 0,60) afgekeurd; daarboven
   te beoordelen; publiceren zonder beoordeling alleen met `AutoPublish` én een kalibratie die het toestaat. Shortcut: de taalscore
   is het aandeel onvertaalde cues, geen taalherkenning per venster.
10. **BG-20: AutoPublish standaard uit.** De plugin leest `kalibratie.json` met `kalibratie.json.sha256` in de eigen
    modulemap; ontbreekt een van beide of klopt de sha256 niet, dan is er geen kalibratie. `PUT settings` weigert
    AutoPublish zonder kalibratie die het toestaat (422 `calibration_not_passed`) en vertalen aan zonder akkoord met de
    naamsvermelding (422 `attribution_required`). De kalibratierun zelf draait niet in de plugin.
11. **Statussen (B03 F3.5.2, ronde 2).** Taakstand (`taak`: ingepland, klaar, mislukt) en beoordeling (`status`) zijn
    gescheiden. Beoordeling volgt B03: `concept` (nog geen revisie), `te_beoordelen`, `gepubliceerd`, `afgekeurd`,
    `verborgen`, `vervangen_door_menselijk`, `opnieuw_controleren`, `wees`. De laatste drie staan in de enum maar worden nog
    door geen pad gezet. Een oude stand `goedgekeurd` wordt bij de migratie `te_beoordelen`. Goedkeuren is goedkeuren én
    publiceren in één transactie (status, hoofdkopie, verwijderen van de feedback, audit); de besluiten zijn `approve`,
    `reject`, `hide` en `restore` (+ `selection_shift`). `accept_stock_behaviour` geeft voor een beheerder 409
    `not_on_hold` (de hold-stand bestaat pas met routes 14/15) en anders 403. Goedkeuren met een blokkade geeft 422
    `validation_error` met code `quality_blocked` en per blokkade een regel: contract 1.3 §5 kent geen eigen foutcode
    (afwijking van B03, bewust). Redencodes (`beslis`, K3): `auto_publish_uit`, `kalibratie_niet_toegestaan`,
    `video_onbekend`, `score_band`, `onder_afkeurgrens`, de blokkadecodes, `beheerder` en `feedback_drempel`.
12. **Revisies (S-P5-106).** Elke correctie of elk herstel is een nieuwe onveranderlijke revisie met nieuwe
    kwaliteitscontrole. `If-Match` is verplicht (428/412) en `revision` in de body geeft bij verschil 409
    `revision_conflict`: nooit stil verlies. Een menselijke revisie wordt nooit door een machinerevisie vervangen.
    Tekst wordt geneutraliseerd (`<` wordt `‹`). Goedkeuren en corrigeren vullen het vertaalgeheugen (alleen cues van één
    deel zonder plaatshouders). Woordenlijst per serie, bibliotheek of server (`default`) met ETag; de pijplijn past
    `vaste_vertaling` en `niet_vertalen` toe als plaatshouders. Audit (`vertaling_audit`) bevat alleen ID, actie, revisie
    en account; bij het verwijderen van een gebruiker wordt het account in revisies en audit gepseudonimiseerd.
13. **Publicatie.** Alleen via de hoofdkopie en `PublicatieDienst` (B03-047) in de interne metadatamap, met markering
    `.Machinevertaling.`. Afkeuren, verbergen en een correctie die tot `afgekeurd` leidt depubliceren eerst (lukt dat niet:
    409 `depublish_failed`, niets gewijzigd). De hoofdkopie wordt binnen dezelfde transactie als de status geschreven:
    mislukt het schrijven, dan rolt alles terug en blijft er geen `gepubliceerd` achter (K4). Shortcut: tussen depubliceren en
    de schrijftransactie zit geen slot; een gelijktijdige schrijver krijgt 412 en het bestand blijft weg (veilige kant).
    Nooit een schrijfactie op `/media`.
16. **Rollen (B03 F3.5.2).** Route-auth `OndertitelGebruiker` (sessie van een gebruiker, geen kind: kind krijgt 404) en
    `OndertitelBeheer` (bovendien `EnableSubtitleManagement` of beheerder, anders 403 `subtitle_management_required`).
    Een API-sleutel zonder gebruiker krijgt 403. Een gebruiker ziet alleen gepubliceerde vertalingen van items die hij mag
    zien (anders 404); auteursvelden in revisies alleen voor ondertitelbeheerders. Route 1 geeft `translations`,
    `engine` en `permissions`; route 12 geeft een gewone gebruiker alleen `state` (`uit`, `klaar`, `degraded`; een uitgebleven controle telt als
    `degraded`). Route 1 en route 12 voor een niet-beheerder lezen een gedeelde motorstand van hooguit 30 s oud en wachten
    nooit langer dan 1 s (route 1 geeft dan `onbekend`); alleen de beheerder krijgt op route 12 een live controle (N1).
    Een kind krijgt 404 op elke ondertitelroute, ook bij een item dat het mag zien: dit volgt S-P5-106 (Bouw 4) en
    S-P5-120 (b) in `STAPPEN_P5` en wijkt bewust af van de rollentabel in B03 ("als gebruiker") (N7). De woordenlijst van
    een bibliotheek of serie is voor een niet-beheerder alleen te lezen en te vervangen als hij dat bereik mag zien
    (anders 404, N4).
17. **Feedback (route 9).** `POST …/translations/{id}/feedback` met `goed` of `slecht` en een subset van redenen; één stem
    per gebruiker per vertaling (upsert), alleen voor een gepubliceerde vertaling (anders 409 `not_published`). Bij
    `FeedbackReviewThreshold` (vast 2; niet in te stellen via de settings-route of de pagina, de code begrenst op 1–10) slechte stemmen gaat de status één keer naar `te_beoordelen` met
    `feedback_drempel` en één `review_requested`; het gepubliceerde bestand blijft staan tot de beheerder besluit.
    Goedkeuren wist de feedback van die vertaling; het verwijderen van een gebruiker wist zijn stemmen (privacy).
    De B03-optie `EnableUserFeedback` is niet gebouwd (feedback staat altijd aan zolang de module aan staat).
    Een machinehervertaling van een gepubliceerde vertaling krijgt een eigen status (bijvoorbeeld `te_beoordelen`); de
    oude gepubliceerde kopie blijft online en zichtbaar voor gebruikers tot de beheerder besluit (K5: niets gaat offline
    zonder besluit).
18. **ETag en gelijktijdigheid (BL1/BL2).** ETag `"r{revisie}-v{versie}"`. Elke schrijver claimt eerst met
    `UPDATE … SET versie = versie + 1 WHERE versie = $oud AND revisie = $oud` in een `BEGIN IMMEDIATE`-transactie: een
    mens met een verouderde ETag krijgt altijd 412 (ook tussen twee schrijvers), en een machinerevisie die tijdens een
    menselijke correctie klaar is, schrijft niets (`gewijzigd_tijdens_vertaling`). Vertaalgeheugen-cues krijgen
    `from_memory`; cues krijgen `flags` (`lege_cue`, `tps_boven_doel`, `te_veel_regels`, `regel_te_lang`, `onvertaald`).
    Woordenlijstvoorstellen komen uit herhaalde correcties (minstens 2) en worden pas een term na bevestiging.
14. **Events en connector (S-P5-107).** Gebouwd: `media.subtitle.translated`, `review_requested`, `rejected`, `corrected`,
    `depublished` en `media.subtitle_engine.changed` (alleen bij een wijziging), met de vaste entiteits-ID `media` (de Hub
    aanvaardt alleen `o_…`, een UUID of een vaste dienstnaam; het entiteitstype volgt de regel van de envelope). `superseded`, `synced` en `store.frozen`
    blijven gepland (ADR-0051). Connector-itemtypen `subtitle_coverage` en `subtitle_translation`: alleen aantallen, codes,
    scores en ondoorzichtige ID's, zonder `item_id` (de Hub-projectie van S-P5-62 weigert sleutels die op itemid eindigen)
    en zonder ondertiteltekst of geheim. De Hub krijgt bij een verkeerd token 401, niet 403.
15. **Beheerpagina Ondertitels (S-P5-111).** `subtitlesPage.html` (niet in het hoofdmenu): motorstand, geheim alleen
    schrijven (laatste vier tekens; ook een door de browser geweigerd geheim wordt gewist), onbekende beschikbaarheid als
    grijs label `Onbekend`, kalibratietekst en drempels, vertalingen met goedkeuren-en-publiceren, afkeuren en verbergen
    achter een bevestiging op de pagina, woordenlijst, tabblad Werk (wachtrij, achterstand, dekking per bibliotheek via
    `coverage` en `publication`) en tabblad Beheer (module uitzetten, alles depubliceren, waarschuwingen). Onthouden
    spoorkeuzes wachten op routes 14/15; wezen opruimen heeft geen route en staat er niet op. Geen `innerHTML`, geen inline handlers, geen herhaald ophalen; module uit
    geeft een nette melding zonder verzoek naar de eigen routes. Correctie van cues (PATCH) zit niet op deze pagina maar in
    de webfork (S-P5-121).

## Gevolgen en open punten

- Motorinstellingen via de beheerpagina Ondertitels en `PUT /media/v1/subtitles/settings`; `EngineUrl` wordt bij opslaan én bij gebruik getoetst.
- Namen uit de bibliotheek worden nog niet als plaatshouder doorgegeven; geen verlenging van eindtijden.
- Vertaalgeheugen en publicatie: zie besluiten 9 tot en met 14.
- `sync_copy` via de nieuwe jobroute geeft 422; DELETE op een job is niet gebouwd.
- Route 12 (motorstand) staat open voor gebruikers (alleen `state`); de taakroutes (`subtitles.jobs`, `subtitles.job`) zijn
  voor ondertitelbeheerders (beheerrecht of `EnableSubtitleManagement`), alleen voor items die zij mogen zien; gewone
  gebruikers zien geen taakstand.
- De kwaliteitsmeting (venster-chrF2, M2/M4) en de kalibratierun zijn NIET GEDRAAID: niet getoetst tegen de echte mt-app uit S-P5-103.
- De gewichtenscan draait als 568: mappen die 568 niet kan lezen, slaat hij over.
- Niet gebouwd: routes 14 en 15 (selectiejournaal en hold-stand), `EnableUserFeedback`, wezen opruimen, en de paden die
  `vervangen_door_menselijk`, `opnieuw_controleren` en `wees` zetten. De stand `onbekend` van route 1 is getest met een hangende
  motor (N1, antwoord binnen ±1 s).
- NIET GEDRAAID: de beheerpagina in echte browsers (Playwright) tegen de lokale image (Modern en Legacy); alleen de Node-DOM-test.
- NIET GEDRAAID (BL9): de kalibratierun; AutoPublish blijft daardoor uit.
- NIET GEVALIDEERD (echte NAS): alleen unit-tests en simulatoren.
