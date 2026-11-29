# JLT-66 — gecombineerde belastingtest (S-G1-40)

Rapport: `jlt-66-belastingtest-s-g1-40.json`, gemaakt met `tools/jelly-leon/e2e/belastingtest.py --runs 3`.

- **Image**: lokaal gebouwd `jelly-leon:s-g1-40-1a932b92fe`, image-ID
  `sha256:e8341b0759a5d09d0bc98efc38e43dd472a09b33239291d31fbac33cb51c75ea`, commit `1a932b92fec5` (OCI-label).
- **Opstelling**: `--cpus 4 --memory 4g` (swap gelijk), `/dev/dri/renderD128`, QSV volgens profiel `stock-best`. Alle
  modules aan (devices, quality, recommendations, segments, watch), venster uit (`WindowOnly=false`), achterstand van
  `quality.scan` op 4 lange films van 2 uur. 4 streams: 2 Direct Play en 2 QSV-transcodes (HLS). MediaGuard via een
  nagebootst vervoer dat alleen in de proefcontainer staat (ADR-0018, Verificatie); de proefassembly zit niet in de
  image (gecontroleerd per run).
- **Verloop per run**: deel A met de A310-lane bezet: 0 batchtaken (`mediaguard_bestand_onbekend`). Deel B met
  MediaGuard vrij: de batch start, daarna de 4 starts. Streamfase van 90 s met de lane weer bezet.
- **Uitkomst**: 3 van 3 runs zonder afwijking.
  - Pauze na de eerste `PlaybackStart` (batch liep): min 0,0764 s, mediaan 0,0856 s, max 0,1044 s (grens 5 s). Bij de
    starts 2 tot en met 4 stond de batch al stil; de controle binnen 5 s gaf telkens stil.
  - Live: 0 haperingen, 0 s buffering. De QSV-transcodes liepen met `h264_qsv` (hwaccel vaapi); laagste snelheid na de
    start 10,2× realtime. Aanlevering minstens 40,98× de speelsnelheid.
  - 0 batchtaken op de als bezet gemelde node, in deel A en in de streamfase. 0 software-transcodes.
  - Batch samen: RSS-piek 118 MB (grens 1 GiB), 20 OS-threads (alleen ter informatie, ADR-0018). De CPU van de batch
    is niet als piek gemeten: `batch_piek.kernen` (0) is de eindmeting van de planner terwijl de batch gepauzeerd
    stond. De grens van 2 kernen volgt uit de gemeten instelling van de werker: affiniteit 2 kernen, nice 19, ionice
    idle (`planner_meting`).
  - 0 OOM-kills.
- **Meetinvoer BG-07** (ontwikkelmachine, dus een bovengrens en geen NAS-waarde): geheugenpiek van de container
  1.074.143.232 bytes (memory.peak), RSS-piek van de server 383.500.288 bytes, CPU-piek 1,59 kernen (gemiddeld 0,07
  tot 0,08). Geen waarde in het manifest ingevuld.
- **Belasting van de machine**: loadavg (1 min) voor de runs 8,52, 1,18 en 1,80; erna 1,18 tot 1,32 (22 kernen). Het
  meetslot (`stackslot`) is een van drie sloten, geen exclusief venster.
- **Negatieve proeven** (rapporten alleen in de keten): met de pauze uitgezet in de testopstelling (`--tegenproef`) faalt
  de run op `pauze_binnen_5s` (exit 1). Met `--memory 300m` stopt de server (docker `OOMKilled`) en staat de run als
  `oom` en niet geslaagd (exit 1).
- **Niet uitgevoerd**: de Watch Together-groepspauze en het hervatten op dezelfde lane; de module bestaat nog niet.
  S-G2-50 herhaalt JLT-66 met dat deel. Daarom validatie `Sim-getest` en niet `Sim-geslaagd` (V-098).
- NIET GEVALIDEERD (hardware): A310 en UHD 770. NIET GEVALIDEERD (echte NAS): de manifestresources zijn niet op de NAS
  gemeten.
