# S-G3-11 — kwaliteitscontrole niveau 0, 1 en 1,5 met triggers (B03-051): testrapport

- **Datum:** 2026-12-01
- **Validatie:** Unit-getest (plugintests in de vastgezette SDK-image, als uid 568 met de eigenaarfixture van
  `tools/jelly-leon/test_plugins.sh`; werkertests met een nagebouwde ffprobe en ffmpeg). Geen echte NAS, geen echte bibliotheek,
  geen Emby, geen echte MediaGuard.
- **Ontwerp:** `docs/adr/ADR-0041-b03-050-quality-fundament.md`; ABI-uitbreiding in `docs/adr/ADR-0032-…md` (kop "Server-ABI: witte lijst").
- **Deel van:** WP B03-051, JLT-30 (deel structuur), JLT-32 (deel ontbrekend spoor). Het recall op de testset T-QC volgt in S-G3-12.

## Wat is gebouwd

| Onderdeel | Waar |
|---|---|
| Werkertaak `kwaliteit` (ruwe feiten: vingerafdruk, ffprobe, staartcontrole, drie vensters van 10 s op 10, 50 en 90 %) | `tools/analysewerker/jl_werker/kwaliteit.py`, `opdrachten.py`, `bewaking.py` |
| Beslisregels niveau 0 en 1 (1,5), logbronnen demuxer, decoder en output met harde fout op een onbekend voorvoegsel | `Modules/Quality/Detectie.cs` |
| Bevindingen met ernst en status, dekking, verificatie, aanvraaglimiet; migratie 4 | `Modules/Quality/QualityModule.Bevindingen.cs`, `QualityModule.cs` |
| Triggers ItemAdded, ItemUpdated, ItemRemoved, na de bibliotheekscan, MediaGuard-vervanging; planning in de ene wachtrij | `Modules/Quality/QualityDienst.cs`, `KwaliteitNaScan.cs`, `Core/Planner/*` |
| Bibliotheeklezer (alleen lezen; alleen films, series, muziekvideo's en collecties) | `Core/Media/KwaliteitBron.cs` |
| Routes Q2, Q3, Q4 en Q7 (alleen beheerders) | `Modules/Quality/QualityController.cs`, `RouteTable.cs`, OpenAPI |

## Wat is getoetst

Bestanden: `Modules/Quality/DetectieTests.cs`, `KwaliteitControleTests.cs`, `KwaliteitBibliotheekTests.cs` en `tools/analysewerker/tests/test_kwaliteit.py`.

| Test | Toetst |
|---|---|
| `Afgekapt70Procent_GeeftTruncatedHoog` | verplicht: opgenomen uitvoer van het afgekapte bestand geeft `truncated`, hoog, met gemeten en laatst gedecodeerde tijd |
| `ZonderAudio_GeeftNoAudioTrackHoog` | verplicht: `no_audio_track` |
| `Mp4ZonderMoov_GeeftContainerErrorHoogUitDeDemuxer` | verplicht: `container_error`, bron demuxer |
| `BeschadigdMidden_GeeftDecodeErrorMetBereik`, `Mp4Afgekapt_…` | `decode_error` met bereik en bron decoder; afgekapte mp4 |
| `GezondBestand_GeeftGeenHoogOfMiddel` (en in de keten) | negatief (a): de referentie geeft 0 bevindingen hoog of middel, en geen verificatietaak |
| `BestandVerdwijntTijdensDeControle_GeeftOnbekend_ZonderCrash` | negatief (b): werkerfout `not_found` geeft `not_checkable`/`file_vanished`, ernst onbekend, geen dekking, geen crash |
| `Q7_AlsGewoneGebruiker_Geeft403_EnPlantNiets` | negatief (c): Q2, Q3, Q4 en Q7 geven 403 en er komt niets in de rij |
| `EenSteekproef_IsNooitVolledigGecontroleerd`, `EenSteekproef_KrijgtNooitHetLabelVolledig` | negatief (d): het label is "steekproef, geen volledige controle"; "volledig gecontroleerd" komt in geen antwoord voor; niveau 2 blijft onwaar |
| `ItemInHomeVideoGemengdOfOnbekendeBibliotheek_KrijgtGeenTaak` (3 gevallen), `Batchtaken_BevattenAlleenToegestaneBibliotheken` | negatief (e): een item in een bibliotheek met home video's, muziek of zonder type krijgt geen taak, ook niet via Q7 (404) of de nascan |
| `HogeBevinding_VraagtEenTweedeRun_EnWordtGeverifieerd`, `NietReproduceerbareBevinding_…` | verificatie door een tweede onafhankelijke run; anders aanwijzing met reden `not_reproducible` |
| `Q7_FoutpadenKrijgenHunCodes`, `Q7_Na50AanvragenInEenUur_Geeft429`, `Q7_Niveau0LooptDirectEnVindtOntbrekendeAudio` | 202, 409 (`scan_already_queued`), 422, 501 voor niveau 2 en 3, 404, 429 met Retry-After na 50 per uur |
| `TriggerToegevoegd_…`, `TriggerGewijzigd_…`, `TriggerVerwijderd_…`, `NaDeBibliotheekscan_…`, `MediaGuardVervanging_…`, `ModuleUit_PlantGeenTriggers` | de zes triggers als plannertaken, gebundeld per tik, met prioriteit voor een vervangen bestand |
| `Niveau0_VindtOntbrekendSpoorEnOnbekendeTaal`, `LogBron_KentDeDrieBronnen`, `OnbekendVoorvoegselInDeLog_IsEenHardeFout`, `MislukteWerker_…` | niveau 0, logbronnen, onbekend voorvoegsel als harde fout, mislukte werker is onbekend en nooit groen |
| `QualityFundamentTests` (aangepast) | migratie 4, `user_version` 4 |
| `test_kwaliteit.py` (10 tests, in de 162) | de werker bouwt exact de vaste commando's, leest geen pad buiten de toegestane mappen, rapporteert `media_changed` bij een wijziging tijdens de run |

Mutatieproeven (tijdelijke wijziging, test rood, teruggezet): staartmarge 2 s naar 900 s laat 4 tests falen (waaronder `Afgekapt70Procent`);
het steekproeflabel gewijzigd in "volledig gecontroleerd" laat 4 tests falen; `homevideos` toegestaan laat 2 BG-24-tests falen.

## Uitkomst (lokaal)

| Commando | Slotregel | Exit |
|---|---|---|
| `jl-dotnet.sh build plugins/JellyLeon.Plugins.sln -c Release` | `0 Warning(s)` / `0 Error(s)` | 0 |
| plugintests, filter `FullyQualifiedName~Quality` (als 568) | `Passed!  - Failed:     0, Passed:    72, Skipped:     0, Total:    72` | 0 |
| plugintests volledig (als 568, eigenaarfixture) | `Passed!  - Failed:     0, Passed:  1015, Skipped:     0, Total:  1015` | 0 |
| analyzerproef (VerbodenProef + `analyzer_proef.py`) | `analyzer_proef: in orde — 323 verboden aanroepen geven elk precies de verwachte bouwfout` | 0 |
| `python -m pytest -q tools/jelly-leon/tests` | `586 passed` | 0 |
| `PYTHONPATH=. python3 -m pytest -q tests` (in `tools/analysewerker`) | `162 passed, 6 skipped` | 0 |
| `ruff check --config tools/jelly-leon/ruff.toml tools/jelly-leon tools/analysewerker` | `All checks passed!` | 0 |

## Ronde 2 (herstel na review)

BG-24 per bestand getoetst (gemengde bovenmap geeft geen home video's meer); triggers, nascan, MediaGuard-vervanging en Q7 plannen alleen bij
een gezonde module (Q7 geeft anders 409 `queue_unavailable`); een door de planner gestopte pas of een werker zonder antwoord geeft "niet te controleren"
en een mislukte verificatierun ruimt zijn ingang op; MediaGuard-vervangingen lopen één tegelijk en samengevoegd; de Q-tests zetten de mount zelf.
Mutatieproef: de oude `Onder` en een altijd-gezonde module laten de bovenmap-test en de schrijfbare-mount-test falen. In vijf volledige runs viel
één keer `PluginGrensTests ... map-gedeeld` om (bestandsrace buiten deze stap); de andere runs gaven 1015 van 1015.
De analyzerproef en de forktools zijn na ronde 2 niet opnieuw gedraaid (alleen de build en de plugintests).

## Niet gecontroleerd

- Echte bibliotheek, NAS-mount en echte MediaGuard met viewerrol (de events komen uit een nagebouwde bron); JLT-39.
- Recall en precisie op de testset T-QC en op andere codecklassen (S-G3-12); de ontwikkelset heeft vier varianten.
- De werker met echte ffprobe en ffmpeg op de volledige image (de proef van de werkerimage draait in de CI-job image).
- Belasting: de kosten van `quality.sample` en `quality.verify` zijn schattingen (NIET GEMETEN, meetslot S-G3-12).
