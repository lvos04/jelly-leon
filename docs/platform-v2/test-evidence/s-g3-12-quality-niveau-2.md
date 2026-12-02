# S-G3-12 — kwaliteitscontrole niveau 2 (B03-052): testrapport

- **Datum:** 2026-12-01
- **Validatie:** Sim-getest. De recall komt uit de echte werker (`jl_werker` uit deze repo, alleen-lezen gekoppeld) in het
  jelly-leon-image (`--network none`, alleen-lezen) op de testset T-QC (`f4-tqc-v1-vol-s20261109`), en uit dezelfde Detectie als de plugin.
  Plugintests in de vastgezette SDK-image als uid 568 met de eigenaarfixture. Geen echte NAS, geen echte bibliotheek, geen Emby,
  geen echte MediaGuard.
- **Ontwerp:** `docs/adr/ADR-0041-b03-050-quality-fundament.md`. Er was geen DOSSIER, verkenning of ontwerpnotitie voor deze stap;
  de uitvoerder heeft de code zelf verkend.
- **Deel van:** WP B03-052; JLT-30, JLT-31, JLT-36 (meting). Werkt B03-051 bij met de gemeten recall van niveau 1,5.

## Wat is gebouwd

| Onderdeel | Waar |
|---|---|
| Werkertaak `kwaliteit` niveau 2: volledige decode in brokken van 10 min (`van_s`, `tot_s`), staart alleen in het laatste brok; audiocontroles (`silencedetect`, `astats` per seconde en per kanaal) en beeldcontroles (`blackdetect`, `freezedetect` op 320 px); lokalisatie van de eerste fout met een tweede decode met `-debug_ts` | `tools/analysewerker/jl_werker/kwaliteit.py`, `opdrachten.py`, `bewaking.py` |
| Beslisregels niveau 2: `decode_error` met tijdcode (binnen 1 s na lokalisatie), `decode_error` audio, `audio_dropout`, `audio_clipping`, `silent_track`, `channel_silent` (LFE telt niet), `audio_shorter_than_video`, structuur (`truncated`, `no_audio_track`); fouten bij de instap blijven aanwijzing; ffmpeg-herhaalregels zijn geen onbekend voorvoegsel | `Modules/Quality/Detectie.cs` |
| Checkpoint per brok (migratie 5, tabel `qc_checkpoint`, alleen toevoegend); hervatten na een herstart; opnieuw beginnen als het bestand tussen twee brokken veranderde | `QualityModule.cs`, `QualityModule.Bevindingen.cs`, `QualityDienst.cs` |
| Scope: niveau 2 automatisch alleen voor nieuwe bestanden (mtime hooguit 24 uur), door MediaGuard vervangen bestanden en Q7 (`level` 2) | `QualityDienst.cs`, `QualityController.cs` |
| Overslaan bij een doorstane MediaGuard-vrijgave (`volledige-decode` en `ongewijzigd-sinds-activatie`, `checked_at` ná de mtime) via de witte lijst van de viewer (`quarantine.list`) | `Core/MediaGuard/MediaGuardClient.cs`, `MediaGuardWitteLijst.cs`, `QualityDienst.cs` |
| Planner: niveau 2 is een zware taak; PlaybackStart pauzeert en breekt een volledige controle af, het brok komt terug in de rij | `Core/Planner/BatchPlanner.cs`, `BatchWachtrij.cs`, `PlannerRegels.cs` |
| Recall-harnas `b03h qc-recall feiten/tel` (Wilson-95 %, per codecklasse en audioklasse, negatieven) | `tools/b03-harnas/b03h/qc/recall.py`, README "Recall Quality (S-G3-12)" |

## Wat is getoetst

| Test | Toetst |
|---|---|
| `Niveau2_BeschadigdMidden_GeeftEenGelokaliseerdeDecodeErrorBinnenEenSeconde` | tijdcode van de beschadiging binnen 1 s |
| `Niveau2_Referentie_GeeftGeenHoogOfMiddel_EnHetStilleLfeKanaalTeltNiet` | negatief (a) op de referentie |
| `Niveau2_StilteMetHardeRanden_…`, `Niveau2_Clipping_…`, `Niveau2_StilleKanalen_…`, `Niveau2_AudioKorterDanBeeld_…`, `Niveau2_AudioDecodeerfout_…` | de audioklassen met bereik relatief aan de starttijd |
| `Niveau2_InstapFoutenBlijvenAanwijzing_EnAistIsAudio`, `Niveau1_HerhaalregelVanFfmpegIsGeenOnbekendVoorvoegsel` | randgevallen uit de T-QC-run |
| `Niveau2_InBrokkenVanTienMinuten_MetCheckpoint_EnNaEenHerstartVerderVanafHetCheckpoint`, `Niveau2_BestandVeranderdTussenTweeBrokken_BegintOpnieuw`, `Niveau2_MislukteWerker_…` | brokken, checkpoint, hervatten, wijziging tussendoor |
| `Q7Niveau2_DecodeertVolledig_EnDeGelokaliseerdeFoutIsGeverifieerd`, `TriggerToegevoegd_NieuwBestand_KrijgtOokNiveau2_OudBestandNiet`, `MediaGuardVervanging_…` | scope (24 uur, MediaGuard, Q7) |
| `Vrijgave_geeft_checked_at_alleen_bij_doorstane_decode_en_ongewijzigd_voor_een_bekende_sleutel`, `MediaGuardVrijgave_TeltAlleenNaDeLaatsteWijziging` | overslaan bij een doorstane vrijgave; niet bij een mislukte, onvolledige of oudere vrijgave |
| `Quality_VolledigeControle_WordtBijPlaybackStartGepauzeerdEnAfgebroken_…`, `Quality_SteekproefBijPlaybackStart_WordtAlleenGepauzeerd` | negatief (c), regels |
| `test_kwaliteit.py` (5 nieuwe) | brokken van 10 min, staart alleen in het laatste brok, alleen-lezen opdrachten, `van_s` alleen bij niveau 2 |
| `test_qc_recall.py` (3) | telling, Wilson, raak binnen 1 s, negatieven |

## Recall op T-QC (n, k, Wilson-95 %-ondergrens)

Gate: codecklassen ondergrens ≥ 0,80 bij n ≥ 30; audioklassen ≥ 0,70 bij n ≥ 20; anders "smoke-gate, n=<n>".
"binnen 1 s" is het aandeel van de treffers met de tijdcode binnen 1 s van de beschadiging (de grondwaarheid verschoven met de starttijd van het bestand).

### Niveau 2

| Klasse | n | k | Ondergrens | Oordeel | Binnen 1 s |
|---|---|---|---|---|---|
| decode_error/av1 | 30 | 30 | 0,886 | gehaald | 1,00 |
| decode_error/h264 | 30 | 29 | 0,833 | gehaald | 0,72 |
| decode_error/hevc10 | 30 | 28 | 0,787 | niet gehaald | 0,86 |
| decode_error/hevc8 | 30 | 27 | 0,744 | niet gehaald | 0,89 |
| decode_error/mpeg2 | 30 | 29 | 0,833 | gehaald | 0,93 |
| decode_error/mpeg4 | 30 | 30 | 0,886 | gehaald | 1,00 |
| decode_error/vp9 | 30 | 30 | 0,886 | gehaald | 1,00 |
| audio_clipping | 20 | 16 | 0,584 | niet gehaald | 1,00 |
| audio_dropout | 20 | 18 | 0,699 | niet gehaald | 1,00 |
| audio_shorter_than_video | 20 | 20 | 0,839 | gehaald | — |
| channel_silent | 20 | 20 | 0,839 | gehaald | — |
| silent_track | 20 | 20 | 0,839 | gehaald | — |
| no_audio_track | 20 | 20 | 0,839 | gehaald | — |
| decode_error_audio/aac, ac3, eac3, flac, mp3 | 20 elk | 20 elk | 0,839 | smoke-gate, n=20 | 0,85–1,00 |
| decode_error_audio/opus | 20 | 10 | 0,299 | smoke-gate, n=20 | 1,00 |
| container_error | 8 | 8 | 0,676 | smoke-gate, n=8 | — |
| truncated | 24 | 16 | 0,467 | smoke-gate, n=24 | — |

Een decodeerfout die als `container_error` (hoog, demuxer) is gemeld telt als treffer (`via_container_error`, bijvoorbeeld av1 15, mp3 14).
`audio_shorter_than_video` wordt volgens de spec als middel gemeld (de grondwaarheid zegt hoog).

### Niveau 1,5 (bijgewerkt voor B03-051)

Codecklassen: ondergrens 0,52–0,63 (av1 23/30, h264 22/30, hevc10 23/30, hevc8 22/30, mpeg2 24/30, mpeg4 21/30, vp9 21/30), niet gehaald;
binnen 1 s 0,04–0,17 (drie vensters van 10 s, geen lokalisatie). Audio-decodeerfouten aac, ac3, eac3, flac, mp3 20/20 (smoke-gate), opus 10/20.
`no_audio_track` 20/20 gehaald. De andere audioklassen 0/20: die toetst alleen niveau 2.

## Negatieven

| Negatief | Uitkomst |
|---|---|
| (a) 0 hoog of middel op N-QC en N-QC-rommelig | **Niet gehaald.** N-QC: 3 van 15 met `no_audio_track` hoog (`dv-p8.1-als.mkv`, `dv-p8.1-rpu-gestript-hdr10.mkv`, `hdr10-hevc-als.ts`): dit zijn bestanden zonder audiospoor, dezelfde situatie die T-QC als `no_audio_track` telt (strijdige grondwaarheid). N-QC-rommelig: 7 van 40, namelijk `ontbrekende_pts-v0…v4.avi` (zonder audio, en "co located POCs unavailable" van de h264-decoder, niet te scheiden van 5 treffers in T-QC) en `ts_cc_fouten-v1/v2.ts` (echt pakketverlies, decodeerfouten na 0,5 s). |
| (b) transcode-fps wijkt hooguit 5 % af | **NIET GEMETEN.** `b03h baseline --metingen transcode --runs 3 --image jelly-leon:s-g3-05 --label definitief-forkbasis`: de server werd niet klaar binnen 240 s (connection refused), load 1,43 bij de start, 1,22 bij het einde. Het harnas heeft ook geen A/B-stand met een lopende scan. |
| (c) PlaybackStart stopt de decode binnen 5 s, geen ffmpeg-proces over | In de image (`--network none`, alleen-lezen, 4 CPU) op een echte film met pauzeren en afbreken: 2 rondes, elk 0,354 s tot de draad terug was, 0 ffmpeg/ffprobe-processen na 3 s. De derde ronde lag voorbij het einde van de film en telt niet. |
| (d) sha256 van het corpus gelijk voor en na | Gelijk: `d9cfba293f35c9fb82b1ce0dafc8fc5819507e238d8b825e3462144a1a945307` voor en na de T-QC-run. |

## JLT-36 (meting)

**NIET GEMETEN.** De volledige meting (Chromium, iGPU, MediaGuard-simulatie, scan stopt binnen 5 s, transcode-fps binnen 5 %, 3 runs) is
niet gebouwd en de baseline-meting startte de server niet (zie (b)). Lastgrens `B03_LASTGRENS` 4,0 (niet verhoogd), 22 CPU's op de meetmachine;
de werkerruns kregen 4 CPU's, de dotnet-runs 6.

## Uitkomst (lokaal)

| Commando | Slotregel | Exit |
|---|---|---|
| `jl-dotnet.sh build plugins/JellyLeon.Plugins.sln -c Release -m:4` | `0 Warning(s)` / `0 Error(s)` | 0 |
| plugintests volledig (als 568, eigenaarfixture) | `Passed!  - Failed:     0, Passed:  1065, Skipped:     0, Total:  1065` (na rebase op de ccr-tip) | 0 |
| plugintests, filter `FullyQualifiedName~Quality` (na de vrijgavetest) | `Passed!  - Failed:     0, Passed:   100, Skipped:     0, Total:   100` | 0 |
| `python -m pytest -q tests` (in `tools/analysewerker`) | `168 passed, 15 skipped` | 0 |
| `python -m pytest -q tools/b03-harnas/tests` | `198 passed` | 0 |
| `ruff check --config tools/b03-harnas/ruff.toml tools/b03-harnas` en `--config tools/jelly-leon/ruff.toml tools/analysewerker` | `All checks passed!` | 0 |
| `b03h qc-recall feiten` (T-QC, 537 bestanden) + `qc-recall tel` | zie de tabellen; corpus-sha gelijk | 0 |

Eén volledige plugin-run gaf 1 fout in `PluginGrensTests ... map-gedeeld` (bekende bestandsrace buiten deze stap, ook gemeld in S-G3-11);
de test alleen gaf 3 keer 7/7 en de volgende volledige runs 1050/1050 en na de rebase 1065/1065.

## Risico's en niet gecontroleerd

- **Afstemming op dezelfde set:** de drempels (stilte -80 dB, clipping RMS -6 dB) en de instapregel zijn op T-QC zelf afgesteld. Er is een onafhankelijke herhaalset nodig.
- Bekende missers: opus in mp4 verbergt fouten (0 logregels); sommige TS- en hevc8-beschadigingen geven geen fout; afkapping van TS wordt niet gezien; een beschadiging in het eerste beeld lijkt op instap.
- De lokalisatie van audio (flac, aac) via `aist#` ligt vaak meer dan 1 s te laat.
- Echte bibliotheek, NAS-mount, echte MediaGuard met viewerrol: niet gedraaid (JLT-39).

## Ronde 2 (herstel na review)

- Een brok met exitcode ≠ 0 zonder foutregel (ffmpeg gedood, OOM) geeft `not_checkable`/`media_decode_failed` op niveau 2 en wist het
  checkpoint; nooit "gedekt, 0 bevindingen". Met foutregels blijven het bevindingen. Test `Niveau2_BrokZonderFoutregelMetExitcode_…`.
- Weigert de rij het volgende brok (vol of module inactief), dan plant de volgende tik het opnieuw vanaf het checkpoint.
  Test `Niveau2_GeweigerdVolgendBrok_WordtDeVolgendeTikOpnieuwGepland`.
- De werker telt alleen het niveauveld (`[error]`/`[fatal]` direct na de bronvoorvoegsels); een titeltag of bestandsnaam met
  `] [error] ` geeft geen fout en komt dus niet in de brokken. Test `test_niveau_2_telt_alleen_het_niveauveld_…`.
- `laatste` en `tot_s` zijn relatief aan het begin, los van `start_s`: een TS met start 40001 s en 20 s media geeft één brok in plaats
  van 67. Test `test_niveau_2_grote_starttijd_geeft_geen_lege_brokken`.
- De recall is niet opnieuw gedraaid: alle 5856 foutregels uit de T-QC-run voldoen ook aan het nieuwe patroon; de wijziging van `tot_s`
  raakt alleen bestanden met `start_s` ≠ 0 in het laatste brok.
- Plugintests 1070/1070 (als 568), werkertests 192 (21 overgeslagen), harnas 198, ruff schoon.
