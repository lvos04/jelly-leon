# ADR-0018 — B03: Globale batchplanner en GPU-budget A310 / UHD 770

- **Status:** Aanvaard (uitvoering later) — het B03 2.0-plan is op 2026-11-09 door de gebruiker goedgekeurd; er is
  nog niets gebouwd. Uitvoering volgens `docs/platform-v2/02_BOUWPLANNEN/B03_FASERING.md`: golf 0 nu, tegen stock
  12.4; modulewerk pas na de P4-0-gate op de 12.x-basis (ADR-0011).
- **Herkomst:** voorstel ADR-B03-04 uit het bouwplan (`docs/platform-v2/02_BOUWPLANNEN/B03_UNIVERSELE_MEDIASERVER.md` §10.7 en §10.8). Blokkerend jurypunt J-HAALB A-1; verder A-3, A-5, F5-1…4.
- **Werkpakketten:** B03-018 (planner, budgetbeslisser), B03-004/062/063/064 (F5 live-lanes); testen JLT-36, JLT-44,
  JLT-45, JLT-66.

## Context

- Het manifest geeft jelly-leon 4 CPU's en 4096 MiB (`jelly-leon.manifest.yaml:41-43`). Opgeteld vroegen de functies meer
  (± 4,4–5,5 GB; 7 threads), en de OOM-killer zou dan Jellyfin zelf raken.
- Upstream kent één GPU-apparaat. MediaGuard encodeert AV1 op de kaart met AV1-encode (A310) en slaat de UHD 770 over; zijn
  kijkpauze laat lopende GPU-encodes doorgaan en vervalt na ± 60 s stilte.
- GPU-cijfers komen van de Meteor Lake-iGPU; volgens specificaties heeft de UHD 770 ≈ 1/6 en de A310 ≈ 2/3 daarvan (niet
  gemeten). D08 is onbekend; de iGPU kan in het BIOS uit staan.
- HW-decode verbergt beschadiging (gemeten, F4).

## Besluit

1. **Eén globale batchplanner** voor alle modules: hooguit één zware taak tegelijk; batch samen ≤ 2 threads en ≤ 1 GiB;
   `nice 19`, `ionice idle`; pauze ≤ 5 s na elke `PlaybackStart` (niet uit te zetten; enige uitzondering een expliciet
   beheerdersverzoek met ≥ 1024 MiB cgroup-marge en zonder CPU-transcode); één vensterbeleid afgestemd op het
   MediaGuard-nachtvenster; stilstand bij software-transcode, noodstop, leesfouten, schrijfbare mount en (op de NAS) zonder
   Δ-MG-AUTH. Modules leveren alleen jobtypes, kostenklasse per codec en prioriteit.
2. **Eén budgetbeslisser** als enige bron van waarheid over GPU/CPU-bezetting: live-transcodes (via `ITranscodeManager` +
   `/proc`, aangeleverd door module Devices), MediaGuard-lanes (één poller via de viewerclient, elke 20 s, witte lijst),
   batchvraag; lane-reservering per sessiesleutel (seek, hervatten, groepspauze op dezelfde node).
3. **Regels G1–G10:** live > MediaGuard-AV1 > B03-batch; rollen "UHD 770 live, A310 AV1/overloop" zijn hypotheses en de
   routering volgt **gemeten** capaciteit per werkklasse; AV1-encode nooit op een node zonder AV1-encode; VPP-tonemapping
   nooit voor DV-profiel 5; B03-batch nooit op de A310 terwijl MediaGuard daar encodeert; F4 decodeert altijd op de CPU;
   F6-beelddecode alleen op de UHD 770 na D08; model-apps nooit op de A310; **nooit** `/api/v1/app/control`; alle nodes
   vol → upstreamgedrag + event, nooit weigeren (ADR-0024).
4. **Topologieën** `two_gpu`, `a310_only`, `uhd770_only`, `single_other`, `none` zijn expliciete standen.
5. **Live-lanekeuze** zelf is van F5: een NativeAOT-lanewrapper die alleen het nodepad herschrijft en met `execv` dezelfde
   PID houdt; faalt de spike, dan een klein C-programma, pas daarna een geregistreerde core-patch.
6. **Meten** zonder MediaGuard te bedienen: de beheerder pauzeert MediaGuard zelf via een deeplink, of de meting krijgt het
   label "met MediaGuard-last".
7. Een **gecombineerde belastingtest** (alle modules, 4 live streams, MediaGuard-simulator) levert de invoer voor het besluit
   over de manifestresources (BG-07); geen NAS-waarde wordt ingevuld zonder meting.

## Alternatieven

- *Budget per module:* eenvoudiger per functie, maar opgeteld niet beheersbaar. Verworpen.
- *Jelly Leon pauzeert MediaGuard via `/app/control`:* buiten de contractgrens en eigenaarschap. Verworpen.
- *Weigeren of terugschalen bij volle GPU's:* breekt stock-clients en kan door de wrapper niet worden afgedwongen. Verworpen.

## Gevolgen

- Batchwerk loopt langzamer (achterstandsschatting zichtbaar), maar live kijken heeft altijd voorrang.
- De echte rolverdeling op de NAS is pas na D08 en een meting per werkklasse bekend (NIET GEVALIDEERD (hardware)).

## Verificatie

JLT-66 (belasting), JLT-36 (pauze ≤ 5 s), JLT-44 (lanekeuze, sessiesleutel, terugval), JLT-45 (MediaGuard-budget alleen
lezen), JLT-49/JLT-69 (NAS, *Geblokkeerd*).

- 2026-11-28, S-G1-32 (JLT-68): werkerbewaker en socket volgens ADR-0038. Open punten uit ADR-0035 die daarmee dicht zijn:
  "Werker" (bewaker, kindproces, socket, health-ping), de vaste woorden voor `werker` en `werker_reden`, de grens van een
  kindproces (kop "Grens") en idempotent pauzeren aan de werkerkant. Herhaalproef en tests: zie ADR-0038. Echte NAS NIET
  GEVALIDEERD.
- 2026-11-29, S-G1-36 (B03-018 deel c): wachtrij, grenzen en pauzemeting van de planner. Gebouwd:
  - **Eén wachtrij** (`Core/Planner/BatchWachtrij`) voor alle modules: een module levert alleen jobtype, kostenklasse
    (via `PlannerRegels.Kosten`) en prioriteit (`IBatchBron`); de planner start hooguit één zware taak tegelijk.
    `quality.scan` is de eerste afnemer: één taak per videobestand in de mediamappen. De wachtrij vervangt
    `BestandspasWachtrij` van S-G1-34. Taken van een uitgezette module vallen weg. Bijvullen gebeurt hooguit eens per
    24 uur bij een lege rij, of op het beheerdersverzoek.
  - **Grenzen voor al het batchwerk samen**: de stam van `jl_werker` zet `nice 19`, `ionice idle` en een CPU-affiniteit op
    2 kernen; elk kindproces erft die. Kan de stam dat niet zetten, dan start hij niet (exit 3). Besluit (aanbevolen
    optie): "2 threads" betekent hooguit 2 kernen tegelijk rekenen. Dat wordt gemeten als CPU-tijd per monotone tijd over
    dienst en toolgroepen, met een meetmarge van 0,2 kern. De planner stopt de taak boven 2,2 kernen, boven 1 GiB RSS of
    als nice, ionice of affiniteit niet klopt (`threads_boven_grens`, `geheugen_boven_grens`, `grenzen_niet_gezet`). Het
    aantal OS-threads staat alleen ter informatie in de stand. Een door de planner gestopte taak komt niet terug en telt
    niet als leesfout.
  - **Kijkpauze**: niet uit te zetten, met een instelling noch een route. De enige uitzondering is
    `POST /media/v1/planner/nu` (`planner.nu`), alleen voor een beheerder, met een Idempotency-Key. Die geeft 409 `conflict`
    met de reden als de regels nu geen zwaar werk toestaan (onder andere `marge_te_klein` onder 1024 MiB cgroup-marge, of
    `software_transcode`). Ook tijdens dat verzoek pauzeert elke `PlaybackStart`, tenzij de regels met die sessie erbij nog
    steeds zwaar werk toestaan.
  - **Stilstand**: bij software-transcode, een schrijfbare of onbekende mediamap, de noodstop van MediaGuard
    (`mediaguard_noodstop`), MediaGuard `geweigerd` of `onbereikbaar`, en op de NAS ook bij `onbekend`. Besluit
    (aanbevolen optie): alleen met `JELLY_LEON_ONTWIKKELMACHINE=1` geldt de container als ontwikkelmachine. Daar is
    `onbekend` geen stilstand, omdat er geen MediaGuard te bewaken is. Dit wijkt alleen buiten de NAS af van ADR-0034
    punt 9; zonder de vlag geldt punt 9 onverkort.
  - **Leesfoutonderbreker**: alleen `media_read_failed` met een sleutel uit de werker telt. Een decodeerfout of een
    werker die niet antwoordt telt niet. `worker_unavailable` (op pauze geweigerd) zet de taak terug in de rij.
  - **Vensterbeleid**: één venster uit de pluginconfiguratie (`Planner.WindowStartHour`, `WindowEndHour`, `WindowOnly`;
    standaard 23-7). De beheerroute toont het venster.
  - **Achterstand per module**, als getal met `soort: "schatting"`: het aantal wachtende taken × de gemiddelde duur van de
    klaar gemelde taken van dat jobtype. Zolang er niets klaar is, is de schatting `null`.
  - **Herstel**: de werkerbewaker meldde "gepauzeerd" als niet klaar, waardoor de planner na een pauze nooit meer
    hervatte. Gepauzeerd telt nu als klaar. `pauze_bevestigd_op` houdt het eerste moment van een lopende pauze vast, zodat
    het herhaalde sein elke tik de latentie niet verschuift.
  - **Herstel**: de bestandspas maakt `/cache/jelly-leon/bestandspas` nu met de oudermappen aan. Niemand anders maakt
    `/cache/jelly-leon` aan, dus zonder dit eindigde elke pas in de image op `storage_unavailable`.
  - **Open punten uit ADR-0035 die hiermee dicht zijn**: wachtrij en taakstart; `nice 19`/`ionice idle`; meting van
    threads en geheugen; noodstop van MediaGuard; vensterinstellingen in de configuratie; pauzemeting in een container;
    een aanroeper voor `Mag()`/de beheerdersuitzondering en voor `LeesfoutBreker.Meld()`; een test voor het hervat-pad;
    een achterstandsschatting per module. Nog open zijn de kostenklasse per codec (alleen per jobtype), Δ-MG-AUTH als
    voorwaarde, `media.gpu_lane.saturated` en de kosten van de controletik op de NAS.
  - **Verificatie**:
    - PlannerTests met de negatieve proeven: twee zware taken van twee modules nooit tegelijk; 3 kernen of meer dan
      1 GiB gestopt; de pauze niet uit te zetten via instelling of route; het beheerdersverzoek tijdens een
      CPU-transcode geweigerd; `onbekend` op de NAS en de noodstop starten geen batch (gesimuleerde bron).
    - Pauzemeting `tools/jelly-leon/e2e/planner_pauzemeting.py` op een lokale proefimage (`--memory 1300m`, dus marge
      onder 1 GiB; media alleen-lezen): 25 van 25 metingen gepauzeerd. Mediaan 0,0207 s, p95 0,0468 s, max 0,1764 s
      (grens 5 s). De werker draaide met nice 19, ionice idle en kernen 0-1. Tegenproef V-003 (de tools blijven door
      SIGCONT draaien, dus pauzeren staat uit): de meting faalt met `niet_stil`. Rapport:
      `docs/platform-v2/test-evidence/b03-018-pauzemeting-s-g1-36.json`. De CI-job image draait 20 metingen.
  - NIET GEVALIDEERD (echte NAS): pauzetijd en grenzen zijn op de ontwikkelmachine gemeten; op de NAS blijven de
    batchmodules uit tot BG-07 en Δ-MG-AUTH.
