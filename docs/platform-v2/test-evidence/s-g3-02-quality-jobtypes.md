# S-G3-02 — jobtypes `quality.*` in de ene planner (B03-053): testrapport

- **Datum:** 2026-12-01
- **Validatie:** Unit-getest (plugintests in de vastgezette SDK-image, als uid 568 met de eigenaarfixture van
  `tools/jelly-leon/test_plugins.sh`; de klok van de planner is een nepklok, er zijn geen echte wachttijden). Geen echte
  NAS, geen echte MediaGuard, geen Emby.
- **Ontwerp:** `docs/adr/ADR-0043-b03-053-quality-jobtypes-in-de-planner.md`.

## Wat is getoetst

Bestand: `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Core/PlannerTests.cs` (filter `FullyQualifiedName~Quality_`).

| Test | Toetst |
|---|---|
| `Quality_ZevenJobtypesBijDePlanner_MetKostenPerCodecEnResolutie` | de zeven jobtypes staan in `JobTypes` (met `quality.scan` eerst) en in `Kosten`; elke schatting valt binnen `KostenAfwijking` (hooguit 2 threads, 200 MiB 1080p, 768 MiB 4K) voor `h264_1080p` en `hevc10_4k`; kostenklasse geen, licht of zwaar; een schatting boven de grens wordt geweigerd (negatief); de wachtrij neemt de zware jobtypes aan en weigert `inventory` en `dialogue_contrast`; `GET /media/v1/planner` past op het schema `Planner` met zeven taaktypen van `quality` |
| `Quality_VolgordeVanVoorrang_GoedkopeNiveausEerstEnReadbackVoorop` | readback, dan structure en sample, dan verify, dan full_pass; gelijke prioriteit: oudste eerst |
| `Quality_PauzeBinnenVijfSecondenNaPlaybackStart_EnHervatPasNaTienMinutenRust` | pauzesein bij `PlaybackStart` in dezelfde klokstand (grens 5 s); tijdens kijken start er niets; na het stoppen 10 minuten min één tik: nog niets (`wacht_na_kijken`), op 10 minuten: de volgende taak start |
| `Quality_MediaGuardBezetNoodstopOfOnbekend_GeenEnkeleNieuweZwareTaak` (3 gevallen) | (a) MediaGuard-CPU-baan bezet, (b) noodstop, (c) MediaGuard onbekend op de NAS: 0 taken gestart voor alle vijf zware jobtypes, vast woord als reden, ook niet via `POST /media/v1/planner/nu` (409); bij noodstop en onbekend staat ook het lichte `dialogue_contrast` stil; tegenproef: met een vrije MediaGuard start de eerste taak |

## Resultaten

| Commando | Exitcode | Slotregel |
|---|---|---|
| plugintests, filter `FullyQualifiedName~Quality` (als 568) | 0 | `Passed!  - Failed:     0, Passed:    25, Skipped:     0, Total:    25` |
| plugintests volledig (als 568, eigenaarfixture) | 0 | `Passed!  - Failed:     0, Passed:   859, Skipped:     0, Total:   859` |

Rode proef: vóór de wijziging bouwen de tests niet (`QualityModule` is geen `ITaakKosten`; CS0030). Mutatieproef: met
`quality.readback` op prioriteit 0 faalt de volgordetest, en met `quality.dialogue_contrast` als zwaar faalt de
kostentest en het geval met de bezette CPU-baan (3 van 7 Quality-tests rood); daarna teruggezet.

## NIET GEMETEN en NIET GEVALIDEERD

- De kostencijfers zijn een bovengrens uit de tabel van BOUWPLAN F4.3.5; de meting (QC-2, JLT-36) met exclusief meetslot,
  loadavg, minstens 3 runs en A/B komt in S-G3-12: NIET GEMETEN.
- De gecombineerde belastingtest met F4 aan (4 live streams, MediaGuard-simulator met bezette A310-lane), scan-stop
  ≤ 5 s na `PlaybackStart` in een container en fps-verlies ≤ 5 %: niet gedraaid in deze stap.
- Echte NAS, echte MediaGuard, A310 en UHD 770: NIET GEVALIDEERD.
- Alleen een bezette GPU-lane: Quality start dan niets (G6c, ADR-0018); de versoepeling uit het werkpakket vraagt een besluit.
