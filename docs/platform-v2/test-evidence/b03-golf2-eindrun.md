# B03 golf 2 — eindrun (S-G2-50)

Terug naar stock, compat-regressie en belastingtest met alle golf-2-modules (devices, quality, recommendations,
segments, watch). Lokale image `jelly-leon:s-g2-50-b2513170be`, image-ID
`sha256:fe4f96137e87d32e38f8f413f6a415cbe9ae1dc13e5c4847001eae3e7cf97e94`, commit `b2513170be81` (OCI-label). Stock:
`jellyfin/jellyfin:12.4@sha256:fea863d0…c1b771`. Alleen wegwerpcontainers met synthetische testgegevens op de
ontwikkelmachine; niets tegen de echte NAS, Emby of accounts.

## Pluginproef op fork en stock (JLT-64, JLT-65, JLT-68)

`tools/jelly-leon/e2e/plugin_proef.py` (runs A1/A2 stock als ruiscontrole, B met de plugin en alle modules om de
beurt aan en uit, D plugin verwijderd met stock op dezelfde datamap, E MediaGuard-simulator).

| Rapport | Image | JLT-64 | JLT-65 | JLT-68 |
| --- | --- | --- | --- | --- |
| `b03-golf2-eindrun-fork.json` | fork (plugin in de image) | 91/91 | 45/45 | 311/311 |
| `b03-golf2-eindrun-stock.json` | stock 12.4 + plugin-DLL | 91/91 | 43/43 | 311/311 |

- Beschermde tabellen van `data/jellyfin.db` gelijk aan de controle-run buiten de toegestane maskers;
  `UserData (kijkgeschiedenis) exact gelijk, zonder masker`; kijkgegevens en voorkeuren van de blijvende kijker gelijk
  vóór, na en met de plugin verwijderd.
- Klik "Jelly Leon bovenaan" wijzigt `SimilarItemProviderOrder` in `options.xml` van de bibliotheek; daarna geeft
  `POST /media/v1/recommendations/admin/uninstall-prepare` HTTP 200, hersteld 1, open [] en is `options.xml`
  byte-gelijk aan vóór de klik.
- Run D (plugin verwijderd, stock op dezelfde datamap): nieuwe bestanden alleen onder de gedocumenteerde restanten
  (`data/jelly-leon/`, `plugins/configurations/Jellyfin.Plugin.JellyLeon.xml`, `jelly-leon/datamap-versie`, `log/`);
  niets verdwenen; instellingen byte-gelijk.
- Eerste ronde: 309/311 voor JLT-68 op fork en stock. De twee fouten kwamen uit de proef zelf: de nieuwe route
  `PUT /media/v1/devices/self/probe` (S-G4-05) heeft een eigen grens van 64 KiB en antwoordt terecht 413 met
  `max_bytes` 65536. De proef verwacht nu per route de eigen grens (`EIGEN_GRENS`); daarna 311/311.

## Compat-rooktest (JLT-63, JLT-64)

- `b03-golf2-eindrun-compat-api.json`: `compat_api.py` 5/5 (PlaybackInfo en de vaste veldenlijst gelijk aan stock).
- `b03-golf2-eindrun-compat-api-moduleproef.json`: `compat_api.py --moduleproef` 13/13. Elke stand (alleen devices,
  quality, recommendations, segments of watch; alle aan; weer uit; plugin verwijderd) gaf 19 antwoorden en 0
  verschillen met stock. Als UID 568 gedraaid; als host-UID gaf de modulelijst 503 (geheimenmap, zoals in S-G2-46).
- `b03-golf2-eindrun-ug-fork.json` en `-ug-stock.json`: `upstream_gedrag_runtime.py` 9/9 op fork en stock.
- Stock-client-rooktest: CI-job `stock-client-e2e` van `jelly-leon-ci.yml` op de eindcommit.
- Emulator (overgenomen, niet herhaald): S-G2-46, jelly-leon-clients commit `49c4601c9`,
  `docs/platform-v2/test-evidence/f6-s1-tv-segmenten.json`: Android TV-emulator, fork-app en officiële app op stock en
  Jelly Leon, module aan en uit, 6/6 cellen Sim-geslaagd, gemeten op de lokale image `efed1748a` en niet op deze image.

## JLT-66 met Watch Together-groepspauze

`b03-golf2-eindrun-jlt66.json`, `belastingtest.py --runs 3` (achter `stackslot`, `--cpus 4 --memory 4g`,
`/dev/dri/renderD128`, alle vijf modules aan, achterstand `quality.scan` op 4 films van 2 uur, 4 streams: 2 Direct
Play en 2 QSV-transcodes, MediaGuard-simulator).

- 3 van 3 runs zonder afwijking; 0 OOM-kills.
- Pauze na de eerste `PlaybackStart`: min 0,0771 s, mediaan 0,0779 s, max 0,0834 s (grens 5 s); bij starts 2–4
  stond de batch al stil (controle binnen 0,0497–0,0644 s).
- Live: 0 haperingen, 0 s buffering; `h264_qsv` (vaapi), laagste snelheid na de start 11,0× realtime; aanlevering
  minstens 56,13×.
- 0 batchtaken op de als bezet gemelde A310-lane (deel A en streamfase); 0 software-transcodes.
- Batch: RSS-piek 120.725.504 bytes (grens 1 GiB), affiniteit 2 kernen, nice 19, ionice idle.
- Groepspauze (deel C): stream 1 (Direct Play) en 2 (transcode) in één SyncPlay-groep met de Watch
  Together-decorator actief; Playing → Paused in 0,015–0,021 s, 30 s pauze met MediaGuard "vrij": 0 seconden met een
  lopende batchtool (30 monsters per run), de planner bleef op `actieve_sessie`. Hervatten door de transcodesessie
  (bewijst haar lidmaatschap) → Playing in 0,017–0,020 s; geen nieuw FFmpeg-proces vanaf de pauze tot 15 s erna.
  In alle drie runs was de ongethrottelde transcode al klaar vóór de pauze (`transcode_na` leeg).
- Meetinvoer BG-07 (ontwikkelmachine, bovengrens, geen NAS-waarde): geheugenpiek container 1.769.971.712 bytes
  (memory.peak, inclusief paginacache), RSS-piek server 383.684.608 bytes, CPU-piek 1,72 kernen. Niets in het manifest.
- loadavg (1 min) vóór de runs 7,55, 2,60 en 2,51; na de laatste run 1,14 (22 kernen). `stackslot` is een van drie
  sloten, geen exclusief venster.
- Tegenproef (`--tegenproef`, pauze uitgezet in de testopstelling): `b03-golf2-eindrun-jlt66-tegenproef.json`, 1 run:
  bij de eerste start `niet_stil`, niet gehaald `pauze_binnen_5s` (en niets anders), validatie Sim-mislukt, exit 1.
- **Niet uitgevoerd**: de lane-reservering per sessiesleutel bij hervatten (BudgetBeslisser.KiesLive is alleen
  boekhouding, F5-lanewrapper S-G4-01); één render-node. "Hervatten houdt dezelfde lane" is alleen gemeten als "geen
  nieuw transcodeproces". Daarom validatie `Sim-getest`, niet `Sim-geslaagd`.

NIET GEVALIDEERD (hardware): echte clients, A310 en UHD 770. NIET GEVALIDEERD (echte NAS) (JLT-69, N-P6-10).
