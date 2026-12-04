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
    - Pauzemeting `tools/jelly-leon/e2e/planner_pauzemeting.py` op een lokale proefimage (`--memory 1200m`, dus marge
      onder 1 GiB; media alleen-lezen): 25 van 25 metingen gepauzeerd. Mediaan 0,0206 s, p95 0,0364 s, max 0,1742 s
      (grens 5 s). De werker draaide met nice 19, ionice idle en kernen 0-1. Tegenproef V-003 (de tools blijven door
      SIGCONT draaien, dus pauzeren staat uit): de meting faalt met `niet_stil`. Rapport:
      `docs/platform-v2/test-evidence/b03-018-pauzemeting-s-g1-36.json`. De CI-job image draait 20 metingen.
  - NIET GEVALIDEERD (echte NAS): pauzetijd en grenzen zijn op de ontwikkelmachine gemeten; op de NAS blijven de
    batchmodules uit tot BG-07 en Δ-MG-AUTH.
- 2026-11-29, S-G1-38 (B03-018 deel d): de budgetbeslisser (`Core/Budget/BudgetBeslisser`) is de enige bron van waarheid
  over GPU- en CPU-bezetting. Gebouwd:
  - **Invoer**: live-transcodes uit module Devices (`DevicesLiveBron`, via `ITranscodeManager`; `/proc` wordt niet
    gelezen), de MediaGuard-lanes uit de poller van S-G1-50 en de batchvraag van de planner. Staat Devices uit of faalt de
    bron, dan is live `onbekend` en gedraagt de beslisser zich als "bezet": geen batch (`live_onbekend`). De planner neemt
    zijn batchbesluit (`PlannerStand.Budget`) alleen nog van de beslisser.
  - **Regels G1–G10** als tabel in de code (`BudgetBeslisser.Regels`), elk met een eigen test met de regel-ID in de naam
    (`BudgetBeslisserTests.G1_…` tot en met `G10_…`). Vaste uitkomsten: live > MediaGuard-AV1 > B03-batch; batch nooit op
    een GPU zolang D08 open is; AV1 nooit op een node zonder bevestigde AV1-encode; geen veld en geen route naar
    `/api/v1/app/control`; alle nodes vol → `null` (upstreamgedrag) plus één event `media.gpu_lane.saturated`
    (`work_class`, `topology`, `action: upstream`) per werkklasse tot er weer ruimte is, nooit een weigering.
  - **Veilige standen** (stopregel "onbekend"): G6(c) "bestand niet in MG-encode" is niet te zien via de witte lijst,
    dus geen batch zolang een MediaGuard-lane loopt of onbekend is (`mediaguard_bestand_onbekend`). Zonder gemeten
    capaciteit per node stuurt de beslisser live niet (`capaciteit_ongemeten`, upstreamgedrag). G7 (conflictcontrole)
    blijft `onbekend` zolang `encoding/capabilities` geen velden op de witte lijst heeft. G8 toont alleen de koppeling;
    de URL-controle volgt met een MediaGuard-delta. G4 stap 3 (platformpauze via de Hub) en downscalen zonder opt-in
    zijn niet gebouwd.
  - **Topologie** als expliciete stand (`two_gpu`, `a310_only`, `uhd770_only`, `single_other`, `none`, `onbekend`), uit
    het aantal render-nodes: 0 → `none`, 1 → `single_other`, 2 of meer → `onbekend` tot D08 (welke node welke kaart is)
    bevestigd is. De rollen zijn geen vaste waarden; de tests zetten de topologie zelf. Op de ontwikkelmachine:
    `single_other`.
  - **Reservering per sessiesleutel**: seek, hervatten en groepspauze houden dezelfde node, `GroupPauseLaneHoldMinutes`
    30. Alleen de boekhouding; de koppeling aan de lanewrapper is van F5.
  - **Zichtbaar** als health-check `gpu.lanes` (alleen `unknown` als een actieve module batchwerk heeft) en als
    connector-item `gpu_lane` van module Devices, met alleen aantallen en vaste woorden.
  - **Verificatie**: `BudgetBeslisserTests` (filter `Budget`) met de negatieve proeven: MediaGuard meldt de GPU-lane
    bezet → 0 batchtaken (ook `PlannerTests.BatchPlanner_G6_MediaGuardOpDeGpuLane_NulBatchtaken`); MediaGuard onbekend →
    geen batch; alle nodes vol → upstream plus event, geen uitzondering; een module die buiten de beslisser een node kiest
    laat `GeenAndereIngang_GeenModuleKiestZelfEenNode` falen (met tegenproef); een seek tijdens een reservering houdt de
    node. `planner_pauzemeting.py` zet nu ook Devices aan.
  - NIET GEVALIDEERD (hardware): A310 en UHD 770 en het gedrag met twee kaarten zijn niet gemeten; D08 is onbekend.
    NIET GEVALIDEERD (echte NAS): de echte MediaGuard is niet gebruikt, alleen een gesimuleerd beeld.
- 2026-11-29, S-G1-40 (JLT-66, B03-018 deel e): gecombineerde belastingtest `tools/jelly-leon/e2e/belastingtest.py`.
  - **Nagebootst MediaGuard-vervoer alleen in de testopstelling**: de proefassembly
    `plugins/JellyLeon/proeven/Jellyfin.Plugin.JellyLeon.Belastingproef` vervangt `IMediaGuardVervoer` (eigen
    `IPluginServiceRegistrator`: `RemoveAll` en dan `AddSingleton`, dus onafhankelijk van de volgorde) door een vervoer
    dat per route-ID een JSON-bestand leest uit een alleen-lezen mount. De test zet de DLL vóór de eerste start in de
    pluginmap van de proefcontainer. De geleverde plugin krijgt alleen een `InternalsVisibleTo` voor die assembly; er is
    geen simulator en geen schakelaar in de geleverde DLL. De imagebouw bouwt alleen het pluginproject, en de test
    controleert per run dat de proefassembly niet in de image staat.
  - **Opzet, omdat G6(c) bij een bezette MediaGuard-lane geen batch toestaat**: deel A met de A310-lane bezet (na de rust
    van 10 minuten): 0 batchtaken. Deel B met MediaGuard vrij: de batch start, daarna 4 streams (2 Direct Play, 2
    QSV-transcodes); de pauze wordt gemeten na de eerste `PlaybackStart`, bij de starts 2 tot en met 4 de stilstand
    binnen 5 s. Daarna de lane weer bezet tijdens de streamfase. `POST /media/v1/planner/nu` wordt niet gebruikt (die
    uitzondering laat de batch bij genoeg marge doorlopen); het venster staat uit (`WindowOnly=false`). Geen
    `JELLY_LEON_ONTWIKKELMACHINE`, dus het NAS-gedrag.
  - **Verificatie**: 3 van 3 runs (`--cpus 4 --memory 4g`) zonder afwijking; pauze na de eerste start max 0,1044 s;
    `h264_qsv`, laagste snelheid 10,2× realtime, 0 s buffering; 0 batchtaken op de bezette node; 0 OOM-kills;
    geheugenpiek 1.074.143.232 bytes, CPU-piek 1,59 kernen (meetinvoer BG-07, bovengrens van de ontwikkelmachine).
    Tegenproeven: pauze uitgezet in de testopstelling → `pauze_binnen_5s`; `--memory 300m` → `oom`. Rapport:
    `docs/platform-v2/test-evidence/jlt-66-belastingtest-s-g1-40.json` met samenvatting `.md`. De Watch
    Together-groepspauze is niet uitgevoerd (de module bestaat nog niet; S-G2-50 herhaalt dat deel).
  - NIET GEVALIDEERD (hardware): A310 en UHD 770. NIET GEVALIDEERD (echte NAS): de manifestresources zijn niet op de NAS
    gemeten.

## Aanvulling B03-062 (S-G2-32, 2026-11-30): de hardwareversnelling-assistent

- **De ene schrijfactie.** `EncodingAssistantApplier` (module Devices) is de enige plek waar F5 buiten de eigen opslag
  schrijft: `encoding.xml` via `IConfigurationManager.SaveConfiguration("encoding", …)` (BOUWPLAN F5.4.2). De analyzer
  staat dat lid alleen in die klasse toe (regel in `JellyLeon.AnalyzerUitzonderingen.txt`, test
  `GpuAssistent_SaveConfigurationAlleenInEncodingAssistantApplier`). De uitzondering geldt per lidnaam en dus ook voor de
  overload zonder sleutel; dat de klasse alleen de sleutel `encoding` opslaat, bewaakt de review. Lezen gebeurt als bytes
  (`ConfigurationDirectoryPath` + `encoding.xml`); het voorstel bewerkt de XML-elementen en zet ze via
  `IXmlSerializer.DeserializeFromBytes` om, zodat er geen eigenschap van een servertype wordt gezet.
- **Volgorde bij toepassen.** Voorstel met `preview_hash` (over modus, diff en de gemaskeerde huidige bytes) → controle op
  D08 (`409 d08_unconfirmed` zonder bevestigde toewijzing of bij een gewijzigde topologie) → geen lopende transcode
  (`409 active_sessions`; onbekend telt als bezet) → back-up in `devices.db` → schrijven → teruglezen. Wijkt het
  teruggelezen bestand af, dan gaat het origineel terug (`409 readback_mismatch`). `EncoderAppPathDisplay` valt buiten
  elke vergelijking (de server schrijft het bij elke start).
- **D08.** De toewijzing (PCI-slot, renderD-pad, rol) is een bevestiging van de beheerder (`PUT
  /media/v1/transcode/lanes/mapping` met If-Match). Op de ontwikkelmachine is dat een testbevestiging, geen D08-waarde;
  de assistent vult nooit zelf een NAS-waarde in. Een bevestiging vervalt zodra slot en pad niet meer samen gezien worden.
- **Meten.** Per bevestigde node via de analysewerker (taak `gpumeting`, synthetische bron, hooguit 10 s per stap, 1 tot 6
  streams, ≥ 1,2× realtime), alleen zonder actieve sessies. Decode-klassen blijven ongemeten (geen corpusclip in de
  werker). Zonder gemeten waarde geldt de standaard (1 voor 2160p en OpenCL, anders 2) met label `default_unmeasured`.
- **BG-27 (2026-11-27).** a = optie 1: op de MediaGuard-node (`a310_class`, of `other` bij één kaart) mag live kijken
  hooguit de helft van de gemeten capaciteit terwijl MediaGuard daar encodeert (`max_concurrent_when_mg_active`), en 1
  stream zolang er geen meting is. b = optie 1: de beheerder pauzeert MediaGuard zelf (actie `handmatig_in_mediaguard`);
  de assistent wacht alleen-lezend via de poller (15 min) en meet anders die node niet; of hij kiest bewust "meten met
  MediaGuard-last" (label `measured_with_mg_load`). Jelly Leon roept `/api/v1/app/control` nooit aan.
- **S-G4-03.** De lanewrapper zit in de image en de laneplanner (`Modules/Devices/LanePlanner`) dwingt de
  BG-27a-grens af voor live transcodes via het nodepad (`enforcement: wrapper`, ADR-0049 aanvulling S-G4-03); past
  niets, dan upstreamgedrag (BG-28 a). De budgetbeslisser zelf telt nog de render-nodes; `KiesLive` overlapt met de
  planner en wordt niet aangeroepen (samenvoegen in versie 2).
- NIET GEVALIDEERD (hardware): A310 en UHD 770 en twee kaarten (D08 open); het NAS-deel staat in JLT-49.
