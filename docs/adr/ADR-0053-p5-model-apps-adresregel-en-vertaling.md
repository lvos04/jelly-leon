# ADR-0053 — P5: gedeelde adresregel voor model-apps, mt-client en taaktype subtitle.translate

- **Status:** Aanvaard (2026-12-09, S-P5-100, S-P5-102, S-P5-104). Programmafase P5; de echte mt-app (S-P5-103) bestaat nog
  niet, de motor is in alle tests een mock.
- **Taken:** B03-044 (pluginkant), B03-045 (pijplijn), C1.3-JL-09 (model-apps en image), JLT-27 (negatieve tests, deels),
  basis voor B03-038.
- **Bewaking:** `ModelAppsTests`, `VertalingTests`, `VertaalPijplijnTests`, `PlannerTests`, `HttpLaagTests`,
  `RoutetabelTests`, `OpenApiDriftTests`, `ContractOpsommingTests`, `PrivacyTests`; `test_werker.py` (imagebewaking).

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
   `/translate/v1/batch`. Elk antwoord wordt streng gelezen (zelfde model en revisie, zelfde aantal en volgorde van id's,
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

## Gevolgen en open punten

- Geen beheer-UI voor de motorinstellingen; `EngineUrl` wordt bij gebruik getoetst, niet bij opslaan.
- Namen uit de bibliotheek worden nog niet als plaatshouder doorgegeven; geen verlenging van eindtijden.
- Het vertaalgeheugen wordt alleen gelezen (nog leeg); publicatie van een vertaling volgt in S-P5-105.
- `sync_copy` via de nieuwe jobroute geeft 422; DELETE op een job is niet gebouwd.
- De motorroute is alleen voor beheerders; gewone gebruikers zien alleen de stand van een taak.
- De kwaliteitsmeting (venster-chrF2, M2/M4) is NIET GEDRAAID: de mt-app ontbreekt.
- De gewichtenscan draait als 568: mappen die 568 niet kan lezen, slaat hij over.
- NIET GEVALIDEERD (echte NAS): alleen unit-tests en simulatoren.
