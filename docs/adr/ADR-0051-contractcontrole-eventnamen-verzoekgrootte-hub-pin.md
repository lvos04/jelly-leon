# ADR-0051 — Contractcontrole: eventnamen, foutcatalogus, verzoekgrootte en Hub-pin

- **Status:** Aanvaard (2026-12-07, S-G4-19). Vult ADR-0031 aan (kop "Eventnamen en versheid bij contract 1.3") met
  de volledige eventtabel van alle modules; de besluiten van ADR-0031 blijven gelden.
- **Contractpunten:** C1.3-JL-06, C1.3-JL-07 en C1.3-JL-08 (`docs/platform-v2/CONTRACT_1.3_CONFORMITEIT.md`, kop 9);
  JLT-64 (deel: alleen additief). Contract 1.3 §4, §5, §6 en §7; bouwplan B03 §10.4 (JL4) en §10.10.
- **Bewaking:** `ContractOpsommingTests` leest de tabel hieronder en houdt alle eventnamen in de pluginbron, alle
  gedeclareerde module-events en alle routes van de routetabel ertegen. Een nieuwe eventnaam die niet in deze tabel
  staat, of een route zonder grens, laat die test falen.

## Context

Na golf 4 (S-G4-11 tot en met S-G4-18) staan alle connectorbijdragen van de modules erin. Het contract vraagt een
nalooprij: elke route onder `/media/v1` en `/connector/v1` begrensd en met de ene foutcatalogus, de Hub-koppeling
volgens §4, de MediaGuard-viewerclient volgens §2.3, en de eventnamen naast de werkwoorden van §7 met per naam het
besluit "hernoemen" of "bewust zo laten".

De Hub (`ai-server-manager`, branch `ccr-c133d7a0-kuz1cv`, `apps/api/src/hub/incidents/rules.py`, tabellen
`JL_INCIDENT`, `JL_INFO` en `JL_VOORWAARDE`) kent alle namen van B03 §10.10 al bij naam en kiest per naam zelf of het
een incident wordt. Een onbekende naam blijft daar in de inbox en maakt nooit een incident. Een hernoeming in de
plugin zou dus een bestaande Hub-regel stil laten vallen.

## Besluit

1. **Geen enkele eventnaam wordt hernoemd.** Alle namen blijven zoals in B03 §10.10. Reden: de Hub verbruikt ze al
   bij naam (zie kolom "Hub"); een hernoeming is een contractwijziging voor de Hub-baan en levert hier niets op,
   omdat de Hub de klasse per naam vastlegt en niet uit het werkwoord afleidt. De verschillen tussen het werkwoord
   van §7 en de keuze van de Hub staan in de tabel; ze zijn gemeld aan de regisseur voor de Hub-baan (Δ-HUB-2).
2. **Elke naam staat in de tabel hieronder, met zijn bron.** `Bron` is de slug van de module die hem declareert
   (`IJellyLeonModule.EventTypes`), `core` voor een naam die de kern zelf meldt, `outbox` voor een naam die de outbox
   alleen toestaat, en `gepland` voor een naam uit §10.10 die nog geen code heeft. De test eist: per module precies
   de gedeclareerde namen; alle namen in de pluginbron precies de niet-geplande rijen; werkwoord en klasse kloppen
   met §7; besluit `houden`.
3. **Verzoekgrootte.** Elke route van de routetabel (alle routes onder `/media/v1` en `/connector/v1` met
   `[JlRoute]`) heeft een grens van hooguit 1 MiB (`Fouten.MaxBodyBytes`); kleiner mag per route (bv.
   `devices.self.probe`, 64 KiB). Een grotere grens bestaat niet. De pipeline geeft 413 `payload_too_large` met
   `details.max_bytes` vóór Idempotency-Key, body en actie, met en zonder `Content-Length` (ADR-0030, ADR-0033).
   De enige eigen actie zonder `[JlRoute]` is `GET /media/v1/version` (vast antwoord zonder body, achter de
   serveraanmelding, ADR-0016); die leest geen body en verwerkt dus niets van een te groot verzoek.
4. **Foutcatalogus.** Elke fout van de plugin komt uit `Core/Errors/Fouten.cs` (21 codes, gelijk aan contract §5).
   Een `JlException` maakt alleen `Fouten.cs` (en `PluginOpslag.Fout` met de catalogcodes `unauthorized` en
   `storage_unavailable`). 423 `item_in_playback` staat in de catalogus met fabriek `Fouten.ItemWordtAfgespeeld()`;
   geen huidige route gebruikt hem. De routes die hem volgens B03 nodig hebben (F3 publicatie en
   `selection-journal/{entryId}/restore`) bestaan nog niet en gebruiken dan deze fabriek.
5. **Hub-koppeling (C1.3-JL-06).** Ongewijzigd t.o.v. ADR-0031; nagelopen en met tests vastgezet: vingerafdruk over
   alle JWT- en policy-sleutels (testvectoren §4.5), `service_id` verplicht meegekopieerd bij het pinnen en vergeleken
   bij elke dienst-JWT, `aud` precies één tekst, persistente `jti` (ook in een nieuwe instantie op dezelfde opslag),
   rol `kind` wint, zonder pin 401 `not_linked`, events alleen via `GET /connector/v1/events` (de plugin kent geen
   push naar de Hub), alleen aantallen en ondoorzichtige ID's (`InhoudsBewaker`), `propose`, `apply` en `rollback` 501.
6. **MediaGuard-viewerclient (C1.3-JL-08).** Ongewijzigd t.o.v. ADR-0034: alleen rol `viewer`, routewitte lijst
   met alleen `GET`, veldenwitte lijst, geen ruwe antwoorden in opslag of log; acties alleen als deeplink
   `handmatig_in_mediaguard` (`MediaGuardController`, `QualityModule.Herstel`, `GpuAssistent`).

## Eventtabel

Werkwoord = het derde segment van de naam. Klasse volgens de letterlijke lijsten van §7: probleem (`failed`,
`crashed`, `down`, `degraded`, `stalled`, `blocked`, `rejected`, `saturated`, `conflict`), herstel (`recovered`,
`succeeded`, `resolved`, `restored`), de rest informatie. "Hub" = de klasse in `rules.py` van de Hub (ccr):
`incident` (`JL_INCIDENT`, probleem), `herstel` (`JL_INCIDENT`, herstel), `voorwaarde` (`JL_VOORWAARDE`) of `info`
(`JL_INFO`).

| Eventnaam | Bron | Werkwoord | Klasse (§7) | Hub | Besluit | Reden |
|---|---|---|---|---|---|---|
| `media.watchgroup.started` | watch | started | informatie | info | houden | Begin van een groep; geen probleem. |
| `media.watchgroup.ended` | watch | ended | informatie | info | houden | Einde van een groep; geen herstel nodig. |
| `media.watchgroup.degraded` | watch | degraded | probleem | incident | houden | Klasse gelijk aan de Hub. |
| `media.watchgroup.blocked` | watch | blocked | probleem | info | houden | Eén geweigerde deelname, geen storing; de Hub houdt het bewust op info. |
| `media.recommender.rebuilt` | recommendations | rebuilt | informatie | info | houden | Gelijk. |
| `media.recommender.degraded` | recommendations | degraded | probleem | incident | houden | Gelijk; herstel via `.recovered`. |
| `media.recommender.recovered` | recommendations | recovered | herstel | herstel | houden | Gelijk. |
| `media.recommender.evaluated` | recommendations | evaluated | informatie | info | houden | Gelijk. |
| `media.recommender.exported` | recommendations | exported | informatie | info | houden | Gelijk. |
| `media.quality_scan.completed` | quality | completed | informatie | info | houden | Gelijk; de Hub-integratietest gebruikt deze naam. |
| `media.quality_finding.detected` | quality | detected | informatie | voorwaarde | houden | Een bevinding is een waarneming over media, geen storing; de Hub maakt alleen bij `ernst` hoog een incident. |
| `media.quality_finding.confirmed` | quality | confirmed | informatie | info | houden | Gelijk. |
| `media.quality_finding.dismissed` | quality | dismissed | informatie | info | houden | Gelijk. |
| `media.quality_finding.resolved` | quality | resolved | herstel | info | houden | Herstel zonder eerder probleem is onschadelijk; zelfde stabiele onderwerp als `.detected` (ADR-0031). |
| `media.quality_suppression.changed` | quality | changed | informatie | info | houden | Gelijk. |
| `media.quality_repair.requested` | quality | requested | informatie | info | houden | Gelijk; de handeling zelf gebeurt in MediaGuard. |
| `media.transcode.started` | devices | started | informatie | info | houden | Gelijk. |
| `media.transcode.stopped` | devices | stopped | informatie | info | houden | Gelijk. |
| `media.gpu_lane.saturated` | devices | saturated | probleem | info | houden | Een volle baan valt terug op upstream zonder geweigerde start; de Hub houdt het op info. |
| `media.gpu_lane.configured` | devices | configured | informatie | info | houden | Gelijk. |
| `media.gpu_budget.conflict` | devices | conflict | probleem | info | houden | Melding voor de beheerder; de Hub houdt het op info. |
| `media.playback_attempt.failed` | devices | failed | probleem | info | houden | Eén mislukte poging per sessie; de reeksregel hoort bij de Hub (ADR-0031). |
| `media.device_profile.proposed` | devices | proposed | informatie | info | houden | Gelijk. |
| `media.device_profile.confirmed` | devices | confirmed | informatie | info | houden | Gelijk. |
| `media.device_profile.revoked` | devices | revoked | informatie | info | houden | Gelijk. |
| `media.device_profile.correction_changed` | devices | correction_changed | informatie | info | houden | Gelijk. |
| `media.segment_analysis.completed` | segments | completed | informatie | info | houden | Gelijk. |
| `media.segment_orphans.frozen` | segments | frozen | informatie | incident | houden | De Hub maakt er bewust een incident van (stroomonderbreker); een nieuwe naam zou die regel breken. |
| `media.segment.corrected` | segments | corrected | informatie | info | houden | Gelijk. |
| `media.segment.review_requested` | segments | review_requested | informatie | info | houden | Gelijk. |
| `media.storage.read_failed` | core | read_failed | informatie | incident | houden | Gedeeld event van de planner; de Hub kent het bij naam (ernst hoog), `read_failed` staat niet letterlijk in §7. |
| `app.health.changed` | outbox | changed | informatie | info | houden | Gedeeld domein `app` (§7); de outbox laat het toe, de plugin meldt het nu niet (health via poll, §6). |
| `media.subtitle.translated` | subtitles | translated | informatie | info | houden | F3, S-P5-107: geschoonde lading (ondoorzichtige ID, score, codes; geen item-ID en geen tekst). |
| `media.subtitle.synced` | gepland | synced | informatie | info | houden | F3, nog niet gebouwd. |
| `media.subtitle.review_requested` | subtitles | review_requested | informatie | info | houden | F3, S-P5-107: geschoonde lading (ondoorzichtige ID, score, codes; geen item-ID en geen tekst). |
| `media.subtitle.corrected` | subtitles | corrected | informatie | info | houden | F3, S-P5-107: geschoonde lading (ondoorzichtige ID, score, codes; geen item-ID en geen tekst). |
| `media.subtitle.rejected` | subtitles | rejected | probleem | info | houden | Eén afgewezen ondertitel, geen storing (ADR-0031); de Hub houdt het op info. |
| `media.subtitle.superseded` | gepland | superseded | informatie | info | houden | F3, nog niet gebouwd. |
| `media.subtitle.depublished` | subtitles | depublished | informatie | info | houden | F3, S-P5-107: geschoonde lading (ondoorzichtige ID, score, codes; geen item-ID en geen tekst). |
| `media.subtitle_engine.changed` | subtitles | changed | informatie | info | houden | F3, S-P5-107: geschoonde lading (ondoorzichtige ID, score, codes; geen item-ID en geen tekst). |
| `media.subtitle_store.frozen` | gepland | frozen | informatie | incident | houden | Zoals `segment_orphans.frozen`. |
| `media.quality_finding.reopened` | gepland | reopened | informatie | info | houden | F4, nog niet gebouwd. |
| `media.quality_scan.paused` | gepland | paused | informatie | voorwaarde | houden | De Hub maakt alleen bij `reason` `mass_orphans` een incident. |
| `media.quality_scan.resumed` | gepland | resumed | informatie | info | houden | F4, nog niet gebouwd. |
| `media.quality_repair.verified` | gepland | verified | informatie | info | houden | F4, nog niet gebouwd. |
| `media.quality_repair.failed` | gepland | failed | probleem | incident | houden | Gelijk. |
| `media.quality_config.changed` | gepland | changed | informatie | info | houden | F4, nog niet gebouwd. |
| `media.quality_data.purged` | gepland | purged | informatie | info | houden | F4, nog niet gebouwd. |
| `media.gpu_lane.degraded` | gepland | degraded | probleem | incident | houden | Gelijk; herstel via `.recovered`. |
| `media.gpu_lane.recovered` | gepland | recovered | herstel | herstel | houden | Gelijk. |
| `media.segment_analysis.failed` | gepland | failed | probleem | incident | houden | Gelijk. |

`media.transcode.rejected` (F5 v0.1) is vervallen en staat bewust niet in de tabel; de test weigert hem dus.

## Gemeld aan de regisseur (Hub-baan, geen wijziging hier)

- Vijf namen met een probleemwerkwoord houdt de Hub op info: `watchgroup.blocked`, `gpu_lane.saturated`,
  `gpu_budget.conflict`, `playback_attempt.failed`, `subtitle.rejected`.
- Drie namen zonder probleemwerkwoord maakt de Hub tot incident: `storage.read_failed`, `segment_orphans.frozen`,
  `subtitle_store.frozen`.
- `quality_finding.resolved` is voor §7 een herstel; de Hub houdt het op info, zodat een incident uit
  `quality_finding.detected` (ernst hoog) niet automatisch sluit.

## Gevolgen

- Een nieuwe module-event vraagt eerst een rij hier (en, als de Hub er iets mee moet, een regel in de Hub-baan).
- De echte Hub is niet gebruikt: tegen de echte Hub **NIET GEVALIDEERD** tot S-G4-31 de koppeling legt.
