# ADR-0049 — B03-063: lanewrapper of core-patch (spike F5-S2 (a))

- **Status:** Aanvaard (2026-12-04, S-G4-01); aangevuld door S-G4-02 en S-G4-03 (zie onder). Uitkomst van spike F5-S2 (a) uit het bouwplan (B03 §F5.5.3, §F5.8, risico R15).
- **Werkpakket:** B03-063 (spike); JLT-44 (deel spikegate). Bouwt voort op B03-062 (GPU-assistent, ADR-0018) en ADR-0001
  (plugin en fork-eigen code vóór core-patch).
- **Keuze:** **optie A**: lanewrapper `jl-ffmpeg-lane` als NativeAOT-programma met `execv`. Optie A′ (klein statisch
  C-programma) en optie B (core-patch `IHardwareDeviceSelector` in `EncodingHelper`) zijn niet nodig.
- **Bewijs:** proefversie `tools/jelly-leon/lane-spike/jl-ffmpeg-lane/` (bouw: `tools/jelly-leon/bouw_spike_lane.sh`),
  meetscript `tools/jelly-leon/e2e/spike_lane.py`, golden file `tools/jelly-leon/e2e/spike_lane_golden.json`,
  unit-tests `tools/jelly-leon/tests/test_spike_lane.py` en het rapport
  `docs/platform-v2/test-evidence/f5-s2-spike-a-lane.json` (19/19 uitspraken, "SPIKEGATE GEHAALD"). Sim-getest;
  Intel-iGPU-getest (ontwikkelmachine, `/dev/dri/renderD128`); echte twee-GPU-opstelling NIET GEVALIDEERD (hardware).

## Context

Jellyfin 12.4 kent één apparaat per transcode (`VaapiDevice`/`QsvDevice` in `encoding.xml`). Om sessies over twee GPU's te
verdelen (B03-063) moet het nodepad per job kunnen wisselen. De ladder van het bouwplan: eerst een wrapper rond ffmpeg
zonder core-patch (A), dan dezelfde wrapper in C (A′), pas dan een core-patch (B). Open vragen uit R15 en J-COMPAT F5-3:
kan de bouwcontainer NativeAOT bouwen, is de koude start van .NET klein genoeg, en breekt `execv` iets aan PID, `q` of
`Kill()`?

## Meting

**Bouw.** De vastgezette SDK-image van de image-build (`deploy/allinone/Dockerfile`, `ARG SDK_IMAGE`, SDK 10.0.403 op
digest) heeft geen clang. Met `apt-get install clang zlib1g-dev` in een wegwerpcontainer bouwt
`dotnet publish -r linux-x64 -p:PublishAot=true` zonder fouten of waarschuwingen (clang 18.1.3). Uitkomst: één ELF van
2,3 MB (gestript), gelinkt tegen glibc tot `GLIBC_2.34`; draait op de host en in stock `jellyfin/jellyfin:12.4`
(Debian 13, glibc 2.41). De wrapper laadt OpenSSL alleen voor de `argv_digest` (SHA-256); de image heeft `libssl.so.3`.

**Proefversie.** Leest de ruwe argumenten uit `/proc/self/cmdline` (`string[] args` zou ongeldige UTF-8 in een pad
vervangen en dan is de regel niet byte-gelijk). Vraagt de socket alleen voor een job: een argument `-i` én minstens één
nodepad. Vervangt uitsluitend het nodepad in `-init_hw_device vaapi=<alias>:<node>[,…]`, `drm=<alias>:<node>` en de
waarde van `-hwaccel_device`, en alleen door een antwoord van de vorm `/dev/dri/renderD<n>`. Eén JSON-regel heen
(`v`, `job_key` = stam van het laatste argument, `kind`, `default_node`, `argv_digest`), één terug; elke fout, een
afwezige socket, een misvormd antwoord of de time-out van 150 ms = ongewijzigd doorgeven. Zet SIGPIPE terug op standaard
en maakt het signaalmasker leeg (de runtime negeert SIGPIPE en dat erft over `execv`), en roept daarna `execv` aan.

| Meting (rapport `f5-s2-spike-a-lane.json`, host-ffmpeg 8.0.1, loadavg 2,8) | Uitkomst |
|---|---|
| Starttijd, n = 200 per variant, afwisselend, 0 fouten | mediaan rechtstreeks 22,27 ms; wrapper zonder nodepad 25,24 ms (**+2,97 ms**); met nodepad 21,87 ms tegen wrapper met socketantwoord 28,23 ms (**+6,36 ms**); p95 +4,0 en +7,9 ms. Gate ≤ 50 ms |
| Golden file, 18 gevallen | byte-gelijk: vaapi= (Intel iHD en AMD), drm= (AMD Vulkan), `qsv=qs@va` en `opencl=ocl@va` blijven, `-hwaccel_device`, `-filter_hw_device` blijft, leeg apparaat (`vaapi=va:,vendor_id=…` en `kernel_driver=…`) zonder socket, apparaatprobes van `EncoderValidator` zonder socket, software zonder socket, nodepad op een andere plek niet herschreven, shelltekens en een lege waarde letterlijk, ongeldige UTF-8 byte-gelijk, antwoord buiten `/dev/dri/renderD<n>` en `null` = ongewijzigd |
| Negatief | socket afwezig: ongewijzigd na 5,7 ms; socket die zwijgt: ongewijzigd na 154,4 ms (time-out); misvormd antwoord: ongewijzigd na 6,1 ms; telkens exit 0 |
| Proces zoals `TranscodeManager` (start met stdin-pijp) | Popen-PID = het ffmpeg-proces (`/proc/<pid>/exe`), één proces per run; `q` op stdin: exit 0; `Kill()`: SIGKILL; geen wees. Signaalstand (SigIgn, SigBlk, SigCgt) en open fd's gelijk aan rechtstreeks |
| Server: stock 12.4 (vaste digest) met `JELLYFIN_FFMPEG=/opt/jl-lane/ffmpeg`, `ffprobe` als symlink naar de echte, stock-best (QSV) | drie echte HLS-transcodes met segment (HEVC 8-bit; HEVC-HDR10 met VPP-tonemapping); ffmpeg had als ouder het serverproces, dat in de container PID 1 is (een wees zou ook onder PID 1 hangen: deze meting alleen onderscheidt kind en wees dus niet; dat `Process.Id` = ffmpeg en dat er geen wees ontstaat, toont de procesproef), geen wrapperproces; `job_key` = stam van het uitvoerpad (`<md5>.m3u8`); na `DELETE /Videos/ActiveEncodings` (upstream: `q`, na 5 s `Kill()`) geen ffmpeg meer; de drie echte regels gaan daarna byte-gelijk herschreven door de wrapper |

**Bevinding stock-best.** Met een leeg `QsvDevice` maakt 12.4 `-init_hw_device vaapi=va:,vendor_id=0x8086,driver=iHD`:
er staat dan geen nodepad in de regel en de wrapper kan niets routeren (gemeten: geen socketvraag, regel ongewijzigd).
Pas met `QsvDevice` gevuld (zoals de GPU-assistent B03-062 het voorstel maakt) staat `vaapi=va:/dev/dri/renderD128,…` in
de regel en vraagt de wrapper de socket.

## Besluit

1. **Optie A.** De lanewrapper wordt een NativeAOT-programma in C# met `execv` via P/Invoke. De spikegate is ruim gehaald
   (mediaan +3 ms zonder en +6 ms met socket tegen 50 ms); PID, `q` en `Kill()` bereiken de echte ffmpeg zonder wees.
   Geen core-patch, dus geen patchregistratie in `docs/platform-v2/PATCHES.md`.
2. **Map (vastgelegd voor S-G4-02):** `plugins/JellyLeon/lane/jl-ffmpeg-lane/` (fork-eigen pad onder `plugins/`, buiten
   de plugin-solution, met eigen `Directory.Build.props`) en de tests ernaast in `plugins/JellyLeon/lane/tests/`. De
   proefversie in `tools/jelly-leon/lane-spike/` blijft tot S-G4-02 als referentie en verdwijnt daar.
3. **Bouw:** NativeAOT in de vastgezette SDK-image met clang en zlib1g-dev in de bouwfase van de image (S-G4-03); geen
   tweede SDK-image.
4. **Regels voor S-G4-02**, uit de meting:
   - argumenten uit `/proc/self/cmdline`, niet uit `string[] args` (byte-gelijkheid);
   - de socket alleen bij een job (`-i` plus een nodepad); apparaatprobes van `EncoderValidator` (`-init_hw_device`
     zonder invoer) gaan ongewijzigd en zonder socket door, zodat de server zijn eigen apparaat blijft toetsen;
   - alleen een antwoord `/dev/dri/renderD<n>` wordt gebruikt;
   - SIGPIPE op standaard en een leeg signaalmasker vóór `execv`;
   - `-hwaccel_device` maakt upstream 12.4 niet zelf, maar blijft ondersteund (B03-063);
   - de omgevingsvariabelen `JL_LANE_FFMPEG` en `JL_LANE_SOCKET` zijn alleen voor de spikemeting; de definitieve wrapper
     heeft vaste paden (`/usr/lib/jellyfin-ffmpeg/ffmpeg`, `/run/jelly-leon/lane.sock`).
5. **Routeren vraagt een gevuld `QsvDevice`/`VaapiDevice`.** Zonder nodepad in de regel blijft het upstreamgedrag (één
   apparaat, geen fout). De laneplanner (S-G4-03) toont dat als "lanes niet actief" en de GPU-assistent zet het pad.

## Grenzen

- Eén rendernode (Intel Meteor Lake, i915). De socket antwoordde in de server dezelfde node; het herschrijven naar een
  andere node is alleen met de golden file en de echte serverregels door de wrapper getoetst, niet met een transcode op
  een tweede GPU. Echte twee-GPU-opstelling (A310 en UHD 770) NIET GEVALIDEERD (hardware).
- De starttijd is gemeten met de host-ffmpeg (`-version`, stopt vóór het openen van een apparaat), niet in de container.
- In de serverproef is niet onderscheiden of upstream met `q` of pas na 5 s met `Kill()` stopte; beide stoppaden zijn wel
  apart gemeten in de procesproef. De signaalstand in de server (SigIgn `0x1000`, SigBlk 0) is niet naast een
  serverrun zonder wrapper gelegd; in de procesproef is ze gelijk aan rechtstreeks.
- `SO_PEERCRED`, de `needs`-velden, `kind` voor batchpatronen en de planner zelf horen bij S-G4-02 en S-G4-03; de spike
  beantwoordt elk verzoek met een vaste node.
- Een exact token `-init_hw_device` of `-hwaccel_device` op de plek van een waarde van een andere optie zou de wrapper als
  vlag lezen. Upstream maakt zulke regels niet; S-G4-02 toetst het met golden files.

## Alternatieven

- *Optie A′ (statisch C-programma):* niet nodig; A haalt de gate ruim. Blijft de terugval als een latere .NET-versie de
  starttijd of het `execv`-gedrag verandert.
- *Optie B (core-patch `IHardwareDeviceSelector`):* niet nodig; vergroot de patchlast (ADR-0001, ADR-0002).
- *Wrapper als shellscript of met fork in plaats van `execv`:* afgewezen; een shell opent extra aanvalsruimte en fork geeft
  een tweede PID, waardoor `q` en `Kill()` van upstream de wrapper raken en ffmpeg als wees kan achterblijven.

## Aanvulling S-G4-02 (bouw)

- **Plek.** De wrapper staat in `plugins/JellyLeon/lane/jl-ffmpeg-lane/`, de tests in `plugins/JellyLeon/lane/tests/`
  (bouw- en testcommando's: `plugins/JellyLeon/lane/README.md`); de golden file is verhuisd naar
  `plugins/JellyLeon/lane/tests/golden/lane_golden.json` (21 gevallen) en `tools/jelly-leon/lane-spike/` is weg.
  Afwijking van besluit 2: geen eigen `Directory.Build.props`; het project erft `plugins/Directory.Build.props`
  (waarschuwingen zijn fouten, los van upstream) en daarmee de controle op `tools/jelly-leon/baseline.json`.
  `tools/jelly-leon/bouw_spike_lane.sh` bouwt nu deze map als NativeAOT.
- **Vaste paden.** Geen omgevingsvariabelen meer. Alleen de JIT-testbouw leest een ander doel en een andere socket uit
  zijn `runtimeconfig.json` (`JellyLeon.Lane.Ffmpeg`, `JellyLeon.Lane.Socket`); de NativeAOT-bouw leest dat bestand niet.
  Het meetscript `spike_lane.py` meet daardoor alleen nog de proefversie van S-G4-01.
- **Alleen rendernodes.** Een nodepad is uitsluitend `/dev/dri/renderD` plus 1 tot 4 cijfers; `card0` en andere paden
  na `drm=`, `vaapi=` of `-hwaccel_device` blijven ongewijzigd en geven geen socketvraag. De waarde na `-hwaccel_device`
  en `-init_hw_device` wordt altijd als waarde overgeslagen, nooit als nieuwe vlag gelezen.
- **Robuust antwoord.** `v` moet een geheel getal 2 zijn (`TryGetInt32`; een `v` als 2.5 of buiten int gaf in de
  proefversie een uitzondering en exit 134); elke onverwachte uitzondering in de socketvraag geeft null, zodat ffmpeg
  altijd start.
- **SO_PEERCRED aan beide kanten.** De wrapper aanvaardt alleen een socket van zijn eigen effectieve uid; de dienst
  `LaneSocket` (module Devices) beantwoordt alleen de uid van de server (de opslaggebruiker). Een andere uid krijgt geen
  antwoord en de wrapper geeft na de time-out de ongewijzigde regel door.
- **Socketdienst.** `LaneSocket` luistert op `/run/jelly-leon/lane.sock` (0600, map 0700 met dezelfde controle als de
  werkersocket), alleen als die map veilig is; anders start hij niet en blijft het upstreamgedrag. Per verbinding één
  regel van hooguit 4 KiB binnen 1 s; een misvormd verzoek krijgt geen antwoord. Hij staat als tweede transportklasse op
  `Regels.NetwerkKlassen` (ADR-0032, naast `WerkerSocket` van ADR-0038). De controle op de nodevorm staat in
  `Core/Budget/Lanenode` (alleen de budgetbeslisser kent nodes). Zonder laneplanner (S-G4-03) is het antwoord altijd
  `null` = upstreamgedrag.
- **Grens blijft.** Een exact token `-init_hw_device` als waarde van een willekeurige andere optie (bijvoorbeeld
  `-metadata`) leest de wrapper nog als vlag; upstream maakt zulke regels niet. De golden file toetst het geval waarin
  de waarde van `-hwaccel_device` zelf een vlagtoken is.

## Aanvulling S-G4-03 (image en laneplanner)

- **Image.** De bouwfase `lane` van `deploy/allinone/Dockerfile` publiceert `jl-ffmpeg-lane` als NativeAOT (clang en
  zlib1g-dev alleen in die fase) en zet hem op `/usr/lib/jelly-leon/lane/ffmpeg` (root:root, 0755); `ffprobe` daarnaast
  is een symlink naar de echte. `JELLYFIN_FFMPEG` wijst naar de wrapper (gaat vóór `encoding.xml`). Het manifest blijft
  ongewijzigd: geen extra apparaat, poort of recht. De levenscyclustest toetst eigenaar, modus, symlink, omgeving, dat
  568 niets kan overschrijven en dat `-version` doorgaat naar de echte ffmpeg.
  Upstream schrijft het pad uit `JELLYFIN_FFMPEG` bij elke start als `EncoderAppPathDisplay` in `encoding.xml` (U3):
  de pluginproef (JLT-65) laat alleen dat veld buiten de byte-vergelijking, zoals de GPU-assistent; terug naar stock
  zet stock het zelf terug.
- **Planner.** `Modules/Devices/LanePlanner` beantwoordt de socketvraag (protocol v2, `needs`) met de formule van
  F5.3.4: bezetting = Σ 1/max per node; op de MediaGuard-node is het plafond `max_concurrent_when_mg_active / max`
  zolang MediaGuard daar encodeert of dat onbekend is (BG-27 a); een node mag als `nieuw ≤ plafond`; gekozen wordt de
  kleinste `nieuw / plafond`, bij gelijkheid de laagste `node_id`. Alleen D08-bevestigde, aanwezige nodes met een
  capaciteit voor de werkklasse doen mee; AV1-encode alleen op een node met AV1-capaciteit; zodra DV-profiel 5 bekend
  is gaat VPP-tonemapping terug naar upstream (`null`).
- **Geen weigering (BG-28 a).** Past niets, is Devices uit, geeft de planner een fout of is er geen socket, dan is het
  antwoord `null`: de wrapper start ffmpeg ongewijzigd (upstreamgedrag). De planner weigert nooit een transcode.
- **Afstemming.** Elke 5 s: levend is wat de server als lopende job kent of wat als ffmpeg (argv[0] = echte ffmpeg) in
  `/proc` staat; een ffmpeg op een node die de planner niet koos telt daar mee als `onbekend` (zwaarste klasse van die
  node). Een nieuwe toewijzing telt 10 s zonder proces; zonder levend proces vervalt hij na 10 min. Zonder luisterende
  socket of met Devices uit stemt de planner niets af (geen opslag nodig).
- **Capabilities (E14).** `enforcement: wrapper` zodra de wrapper `JELLYFIN_FFMPEG` is en de socket luistert; elke lane
  toont `live_running` en `work_classes`.
- **Bewijs.** Unit-tests `DevicesLanePlannerTests` en `DevicesLaneSocketTests` (sim: twee GPU's, alles vol, node weg,
  defecte node, AV1, DV5, afstemming); Intel-iGPU-proef in de image `tools/jelly-leon/e2e/lane_planner_proef.py`,
  rapport `docs/platform-v2/test-evidence/s-g4-03-laneproef.json` (10/10: argv0 = echte ffmpeg, D08-toewijzing met
  werkklasse, 3 starts boven de capaciteit zonder weigering, geen AV1 op de UHD 770-klasse).
- **Grenzen.** Zonder hoogte in de serverregel valt de werkklasse in de 2160-klasse (voorzichtig); batch op de enige
  MediaGuard-node gaat upstream; het DV-profiel komt alleen uit gevolgde afspeelsessies (`PlaybackStart`, ná de eerste
  `ffmpeg`-start, zodat deze grens alleen bij herstart/spoelen van de job geldt; op de eerste start krijgt `ffmpeg` toch
  dezelfde filters die upstream zelf bouwde); een drempel voor herhaald falen van een node is er nog niet (gezond =
  aanwezig, D08 en niet gemeten als defect). `BudgetBeslisser.KiesLive` overlapt met de planner en wordt niet
  aangeroepen (samenvoegen in versie 2).
- NIET GEVALIDEERD (hardware): echte twee-GPU-opstelling, A310 en UHD 770 (JLT-49, STAPPEN_P6.md).

## Aanvulling (herstel trickplay `job_key`)

- **Oorzaak.** Bij hardware-trickplay start upstream tot `ProcessorCount` jobs tegelijk naar `<tmp>/<guid>/%08d.jpg`.
  Alleen de bestandsstam (`%08d`) gebruiken als `job_key` liet alle jobs in het plakkerige pad vallen zonder
  capaciteitscheck en vouwde ze in de `/proc`-afstemming onder één teller samen, waardoor bezetting voor live-sessies
  verborgen bleef.
- **Herstel.**
  - `jl-ffmpeg-lane` en `LanePlanner.SleutelEnSoort`: voor `kind == "batch"` (beeldreeksen met `%` of een beeldextensie)
    bestaat `job_key` uit de oudermap (indien aanwezig), de bestandsstam en het proces-ID (`[<ouder>/]<stam>#<pid>`,
    begrensd op 256 tekens met `#<pid>` behouden). Omdat `execv` hetzelfde PID houdt, matcht de afstemming in `/proc`
    één-op-één zonder dubbeltelling. Live-sessies (HLS/progressief) houden de bestandsstam zodat spoelen/hervatten
    dezelfde GPU-node houdt.
  - `LanePlanner`: `kind == "batch"` slaat het plakkerige pad altijd over en krijgt een unieke sleutel bij herhaald
    gebruik, zodat elke batch-job de capaciteitscheck doorloopt en een terugval naar `null` (BG-28 a) geen bestaande
    toewijzing wist. `LanePlanner.Processen` loopt op oplopend PID en voegt bij een sleutelbotsing `#<pid>` toe zodat
    gelijktijdige onafhankelijke processen in `/proc` nooit onder één teller samenvouwen.
  - **Bewijs:** `DevicesLanePlannerTests` (`TrickplayDeeltGeenJobKey`, `TrickplayVerbergtBezettingVoorLive`,
    wrapper-`/proc`-afstemming zonder dubbeltelling, BG-28 a-terugval, losse `/proc`-processen),
    `DevicesLaneSocketTests` en `LaneWrapperTests`.
