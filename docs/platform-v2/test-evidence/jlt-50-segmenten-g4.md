# JLT-50 en JLT-51: herhaalde winstmeting segmenten (S-G4-48, golf 4)

Status: Bezig. Alleen de simulator: bevroren synthetische testset, wegwerpcontainer, media alleen-lezen. Geen NAS, Emby of account.

## Opzet

- Repo-stand `0cc36785d4`; `plugins`-commit `c7b493d432`. Lokale image van die stand (T-JL-IMAGE, forkversie `12.4.0-jl.2`), `sha256:3f8534c47ff4…`, basis `jellyfin/jellyfin:12.4@sha256:fea863d0…`.
- Testset `f6-segmenten-v2-vol-s20261127` (62 items, seed 20261127), manifest-sha256 `c7ce932ba83d373d01792d757e0c002e38727e8807f36f0125b5d8840f0f0b6c`, gelijk aan `b03-070.json`. `herhaal_segmenten.py`: 2 herhalingen, gelijke scores.
- Wegwerpcontainer met label `org.jelly-leon.proef=jlt50`, uitsluitend de mounts `series:ro` en `films:ro`, lokale poort. Analyse volledig (62 items `ok`, 225 taken klaar, 0 mislukt), 138 segmenten gepubliceerd.
- Meting: `python -m b03h segmenten meet --profielen stock-standaard,jelly-leon --runs 3`, publicatiemodus via `GET /MediaSegments`. 3 geldige runs met gelijke cijfers (het harnas breekt anders af). Belasting rond de runs: loadavg 2,8-3,0, geen zware sloten van anderen. Drempels en testset zijn niet aangepast. Gegevens: `jlt-50-segmenten-g4.json`.

## Intro Skipper: Geblokkeerd

Het pakket `intro-skipper-v12.0.8.0.zip` staat nergens in de werkmap, dus `b03h segmenten spike` (BG-32) is niet gedraaid. De profielen `is-standaard` en `is-ruim` zijn niet gemeten. Het harnas weigert `--poort` zonder alle vier de profielen; de meting is daarom zonder `--poort` gedraaid en de drempels zijn hieronder met de hand naast de cijfers gezet. Het F1-verschil met Intro Skipper is niet bepaald (`gepaard_verschil_jl_min_is` leeg). Bewering "beter dan Intro Skipper": NIET GEMETEN.

## Cijfers per type (n = aantal labels; Wilson 95 %)

| Type | Profiel | n | Voorspeld | tp | Precisie [Wilson] | Recall [Wilson] | F1 | Grensfout p95 | Drempel (precisie / recall / p95) |
|---|---|---:|---:|---:|---|---|---:|---|---|
| Intro | stock standaard | 60 | 0 | 0 | onbepaald | 0,00 [0,00-0,06] | 0,00 | - | 0,90 / 0,80 / 1,5 s: niet gehaald |
| Intro | Jelly Leon | 60 | 58 | 0 | 0,00 [0,00-0,06] | 0,00 [0,00-0,06] | 0,00 | - | niet gehaald |
| Outro | stock standaard | 78 | 0 | 0 | onbepaald | 0,00 [0,00-0,05] | 0,00 | - | 0,90 / 0,75 / 2,0 s: niet gehaald |
| Outro | Jelly Leon | 78 | 39 | 37 | 0,95 [0,83-0,99] | 0,47 [0,37-0,58] | 0,63 | eind 3,21 s (mediaan 1,49 s) | precisie ondergrens 0,83 < 0,90, recall < 0,75, p95 > 2,0 s: niet gehaald |
| Recap | stock standaard | 48 | 0 | 0 | onbepaald | 0,00 [0,00-0,07] | 0,00 | - | 0,85 / 0,65: niet gehaald |
| Recap | Jelly Leon | 48 | 37 | 5 | 0,14 [0,06-0,28] | 0,10 [0,05-0,22] | 0,12 | 19,5 s | niet gehaald |
| Preview | stock standaard | 30 | 0 | 0 | onbepaald | 0,00 [0,00-0,11] | 0,00 | - | 0,80 / 0,50: niet gehaald |
| Preview | Jelly Leon | 30 | 4 | 0 | 0,00 [0,00-0,49] | 0,00 [0,00-0,11] | 0,00 | - | niet gehaald |

Deelgroepen (Jelly Leon): intro buiten het zoekvenster n = 20, 19 voorspeld, tp 0; seizoensvariant n = 28, 25 voorspeld, tp 0. Beide onder de recall-eis 0,65. Streef-n gehaald voor Intro (60), Outro (78), Recap (48) en Preview (30); de deelgroepen per augmentatie (n 3 tot 9) heten `smoke-gate (n = …)` en niet "beter". Onterecht overgeslagen: 88,8 s per uur (grens 2 s).

## JLT-51 nultolerantie

63 beschermde scènes (post-credit, mid-credit, preview), 138 gepubliceerde segmenten: 0 scènes geschonden, 0,0 s beschermde inhoud in een gepubliceerd overslaanbaar segment, Wilson-bovengrens 0,057. Geen schending, dus geen no-go.

## Vergelijking met golf 2 (S-G2-42 deel 3 en S-G2-44 ronde 2)

| Type | Golf 2 | Nu (golf 4) | Verandering |
|---|---|---|---|
| Intro | 58 voorspeld, tp 0 | 58 voorspeld, tp 0 | geen |
| Outro | 39 voorspeld, tp 37, precisie 0,95 [0,83-0,99], recall 0,47 [0,37-0,58], eindfout p95 3,21 s | gelijk | geen |
| Recap | 37 voorspeld, tp 5, precisie 0,14 [0,06-0,28], recall 0,10 [0,05-0,22] | gelijk | geen |
| Preview | 4 voorspeld, tp 0 van 30 | gelijk | geen |
| Onterecht overgeslagen | 88,8 s per uur | 88,8 s per uur | geen |
| JLT-51 | 63 scènes, 0 geschonden, 0,0 s | 63 scènes, 0 geschonden, 0,0 s | geen |

De golf-3- en golf-4-wijzigingen (S-G4-15, S-G4-40 en eerder) hebben de uitkomst voor de bevroren set niet veranderd. Geen type haalt de vooraf vastgelegde drempels; "aantoonbaar beter dan standaard Jellyfin" geldt alleen in de zin dat stock 0 segmenten publiceert en Jelly Leon er 138 publiceert die voor Intro, Recap en Preview grotendeels fout zijn en voor Outro gedeeltelijk goed. Dat is geen winst die de drempels dragen: Sim-mislukt voor de gate.

## Negatieve controles

- Label 10 s verschoven laat de F1 dalen: `tools/b03-harnas/tests/test_segmenten.py::test_fixture_tweemaal_gelijk_en_verschoven_label_daalt` (239 passed in `tools/b03-harnas/tests`).
- Gewijzigde manifest-sha256 wordt geweigerd: live, `Segmentproef afgebroken: manifest-sha256 wijkt af van de bevroren testset`, exitcode 1.
- Onder de streef-n heet de uitkomst `smoke-gate (n = …)`: zichtbaar in de augmentatiegroepen van het JSON-bewijs.

## Niet gevalideerd

NIET GEVALIDEERD (echte NAS): bevestigde labels van echte afleveringen nodig (BG-34). NIET GEVALIDEERD (hardware). Intro Skipper-vergelijking: Geblokkeerd (pakket en BG-32 ontbreken).
