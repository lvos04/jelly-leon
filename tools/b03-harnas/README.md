# B03-016-harnas — corpusgenerator, clientmatrix en baselines van stock Jellyfin

Gereedschap voor de **ontwikkelmachine en CI** (nooit op de NAS, nooit in de Jelly Leon-image). Besluit en motivatie:
`docs/adr/ADR-0026-b03-016-harnas-corpus-clientmatrix-baseline.md`; procedure en uitkomsten:
`docs/platform-v2/B03-016_HARNAS.md` en `docs/platform-v2/BOUWVERIFICATIE_B03-016.md`.

| Onderdeel | Ingang | Wat |
|---|---|---|
| corpusgenerator | `python -m b03h corpus …` | recepten F1–F6 + ASS + groot bestand, grondwaarheid, sha256-manifest, bevriezen, opruimen |
| CI-guard | `python -m b03h guard --git . / --bereik . A..B / --image REF / --map DIR` | weigert beperkt gelicentieerde testdata (BG-37) en media in de repo |
| baselines | `python -m b03h baseline --metingen dp,orakel,transcode,functies --runs 3` | stock-standaard en stock-best, meetprotocol, n + Wilson |
| aanbevelingen | `python -m b03h baseline-f2 dml/lekproef/meet …` | Bevroren catalogus, gepaarde evaluatie en twee stockruns. [Meetprocedure B03-030](../../docs/platform-v2/B03-030_AANBEVELINGEN.md) |
| prestatie F2 (B03-039, JLT-19) | `b03h/f2_schaal.py` + `tools/jelly-leon/e2e/aanbeveling_prestatie.py` | stub-bibliotheek van 10 000 films (harde links naar één stub, D-SYN-pools), 10 gebruikers × 200 interacties; meting stock tegen Jelly Leon in het meetslot |
| clientmatrix | `python -m b03h clientmatrix --onderdelen web,ua,webdir,legacy,telefoon,tablet,tv,tv36` | rooktest hero.mp4 per client |
| controle-run | `python -m b03h diffrun [--negatieve-proef] [--toegestaan module.json]` | stock tegen stock (of Jelly Leon) op kopieën van één datamap |
| legacy-client | `python -m b03h legacy --uit …` | wat 12.x doet met X-Emby-Token, api_key, … |
| desktop-spike | `python -m b03h desktop [--stap bouw\|draai\|alles]` | jellyfin-desktop 2.0.0 (bron uit jelly-leon-clients, alleen-lezen) onder Xvfb, ruwe CDP (`desktop/cdp.mjs`); Geblokkeerd zonder geslaagde spike |
| rapport | `python -m b03h rapport <baseline.json>` | baselinebewijs als Markdown-tabel |
| recall Quality (B03-052, JLT-30/31) | `python -m b03h qc-recall feiten …` en `… qc-recall tel …` | de echte werker in de image over T-QC, N-QC-rommelig en de schone N-QC-bestanden; oordelen met de Detectie van de plugin; recall per klasse met n en Wilson-ondergrens. Zie "Recall Quality" hieronder |
| volgmodus (B03-026, JLT-07) | `python -m b03h volgmodus --plugin-dll … --uit …json [--jl-apk …]` | webgroep (nagebootst) + Android TV-app in de emulator als volger (E12); p95-positieverschil over ≥ 30 acties. Zie "Volgmodus in de emulator" hieronder |
| spikes F5-S2 (c), (f) | `python -m b03h spike-f5s2 --uit …json` | `dynamic-range` via CDP en het stilte-orakel (AnalyserNode) op een wegwerp-stockserver; besluit in ADR-0039 |

Voorbereiden (eenmalig, niets committen):

```bash
cd tools/b03-harnas/playwright && npm ci     # Playwright 1.63.0 (browsers: npx playwright install chromium firefox webkit)
python3 -m venv ../jelly-leon/.venv          # of de bestaande venv van tools/jelly-leon (pytest, ruff)
```

Regels (bouwplan §10.13–§10.15, analyse 5 §7):

- Het corpus (`<WERKMAP>/.lokaal/media-corpus`) wordt **alleen-lezen** gekoppeld; afgeleide sets komen in
  `.lokaal/jelly-leon-b03-016/testsets/` en worden na gebruik opgeruimd (`corpus opruimen`); alleen recept en bevroren
  manifest blijven (BG-38).
- Metingen alleen in het **exclusieve meetslot** (`stack.lock`); een run met loadavg(1 min) > 4, met andere processen > 4
  kernen of met een actieve docker-build/Gradle is **ongeldig** (niet mislukt). Emulators onder `gradle.lock`, binnen
  `stack.lock`, één tegelijk, 4 GiB.
- GPU alleen via `--device /dev/dri/renderD128 --group-add <render-gid>`, KVM via `--device /dev/kvm`; nooit
  `--privileged`, nooit de Docker-socket in een testcontainer; alles op 127.0.0.1.
- Tests: `python -m pytest -q tools/b03-harnas/tests` (synthetisch mini-corpus met de host-ffmpeg; geen netwerk);
  lint: `ruff check --config tools/b03-harnas/ruff.toml tools/b03-harnas`.

## JLT-63 — clientvergelijking voor de eindimage

Gebruik hetzelfde testcorpus en draai beide matrices op dezelfde dag. Zet `B03_WERK` en `TMPDIR` op eigen
werkmappen en `B03_LOCK_DIR` op de map met de gedeelde meetsloten. De matrix neemt zelf het meetslot.

```bash
export PYTHONPATH=tools/b03-harnas
python -m b03h clientmatrix --uit "$WERK/stock.json"
python -m b03h clientmatrix --image jelly-leon:p6 --alle-modules --uit "$WERK/p6.json"
python -m b03h.matrixvergelijk "$WERK/stock.json" "$WERK/p6.json" --uit "$WERK/vergelijking.json"
```

Elke proefserver meldt welke modules aanstaan. Het harnas leest hun stand terug na de laatste client, ook op de
server met de los gekoppelde stock-webclient. De vergelijking geeft exitcode 1 bij een gemeten regressie en 2
bij ontbrekende metingen of een onbruikbaar rapport. Een browsercrash en een ontbrekende emulator blijven per
client zichtbaar. Voor één aanmelding en één testfilm geldt een bovengrens van vijf minuten per browserpoging.
Bij een tijdsoverschrijding krijgt de client een onbesliste uitkomst en gaat de matrix verder met de volgende client.
Een volledige meting zonder regressies geeft exitcode 0.

## JLT-40 — meetcommando winstmeting apparaatprofielen

Voer de opdrachten uit vanuit de repo. Zet `B03_CORPUS` op het lokale testcorpus, `B03_WERK`, `TMPDIR` en
`B03_UITVOER` op eigen mappen in de ketenmap en `B03_LOCK_DIR` op de gedeelde map met `stack.lock`.
Gebruik de Python 3.12-omgeving van de forktools. Maak de sets met de vastgezette ffmpeg uit het corpusrecept.

```bash
export PYTHONPATH=tools/b03-harnas
"$B03_LOCK_DIR/stackslot" nice -n 10 python3.12 -m b03h corpus maak f5-fouten --schaal vol --bevries
"$B03_LOCK_DIR/stackslot" nice -n 10 python3.12 -m b03h corpus maak ass --schaal vol --bevries
```

`B03_BASIS` wijst naar het JSON-rapport van de definitieve S-P40-50-sessie. Zet `B03_FORK_IMAGE` op het lokale
image-ID van de te vergelijken golf-4-bouw. Het harnas zet Devices aan op een eigen wegwerpserver en leest de
schakelaar terug. De drie systemen wisselen elkaar af. Per geval start de webclient tweemaal met dezelfde
apparaatidentiteit. De A5-matrix, ToS/BBB, elf formaatgevallen, ASS, tekst-SRT en de bevroren testset krijgen eigen
noemers. De twee recepten en alle gebruikte mediabestanden worden vóór de sessie op SHA-256 gecontroleerd.

```bash
STACKSLOTEN=1 "$B03_LOCK_DIR/stackslot" nice -n 10 python3.12 -m b03h apparaten \
  --basis "${B03_BASIS:?definitieve S-P40-50-baseline vereist}" --sets "$B03_UITVOER" --split testset \
  --fork-image "${B03_FORK_IMAGE:?lokaal image-ID van de fork vereist}" --runs 3 \
  --uit docs/platform-v2/test-evidence/jlt-40-apparaatprofielen.json
```

Dit schrijft ook `jlt-40-apparaatprofielen.md`. In S-P40-64 draait dezelfde ingang met `--split beide`, de twee
stockprofielen en als uitvoer `b03-060-voormeting.json`. Laat daarvoor `--fork-image` weg. Een ontbrekende
definitieve baseline of te hoge startlast geeft exitcode 1 en een rapport met de reden. De devset blijft apart van
de testset bij het berekenen van de tellers. De emulator- en desktopresultaten voor JLT-40 komen uit S-G4-30.

De voormeting voor Watch Together draait met twee afzonderlijke SyncPlay-clients. [S1–S5, kalibratie en rollenproef](../../docs/platform-v2/B03-020_WATCH_TOGETHER.md)

## Spikes F5-S2 (c) en (f) — dynamic-range en stilte-orakel

De spike maakt drie synthetische bestanden met de ffmpeg uit de stockimage: met geluid, met een stil audiospoor en
zonder audiospoor. Ze speelt die af in Chromium, Firefox en WebKit. Daarna vangt ze in Chromium het DeviceProfile van
twee HDR10-testvideo's uit het corpus, zonder emulatie en met `dynamic-range` op `standard` en `high`.

```bash
export PYTHONPATH=tools/b03-harnas B03_CORPUS B03_WERK TMPDIR
"$B03_LOCK_DIR/stackslot" nice -n 10 python3.12 -m b03h spike-f5s2 --uit "$B03_WERK/f5-s2-spike-c-f.json"
```

Exitcode 0 betekent dat alle uitspraken kloppen. [Bewijs](../../docs/platform-v2/test-evidence/f5-s2-spike-c-f.json)

## JLT-50 — winstmeting segmenten op de bevroren testset

B03-070 gebruikt de ingang `python -m b03h segmenten`. De meetlat staat bij de bestaande corpusgenerator, stockserver en statistiek in `tools/b03-harnas/b03h/`. Het bouwplan noemde hiervoor `tools/jelly-leon/segments-eval`. S-G2-42, S-G2-44 en S-G4-48 gebruiken hetzelfde manifest en dezelfde telregels.

### Testset en meetcommando

Voer de opdrachten uit vanaf de repo-root. `WERKMAP` wijst naar de lokale platformwerkmap en `KETEN` naar de eigen ketenmap. `BASIS` is het definitieve JSON-bewijs van S-P40-50 op de forkbasis. `JL_PROEF` is de naam van een eigen lokale wegwerpcontainer met F6. De testbibliotheken hebben uitsluitend de twee alleen-lezen-mediamounts `$SET/series:/media/f6/series:ro` en `$SET/films:/media/f6/films:ro`. Gebruik het containerlabel `org.jelly-leon.proef=jlt50`, een dynamische lokale poort en de synthetische beheerfixture van `b03h.stock`. De F6-analyse en publicatie van de testset moeten voltooid zijn. De lezer controleert de onderliggende stock-imagelagen, de mediamounts en elk bibliotheekitem.

```bash
export PYTHONPATH=tools/b03-harnas
PY=tools/jelly-leon/.venv/bin/python
export B03_CORPUS="$WERKMAP/.lokaal/media-corpus"
export B03_LOCK_DIR="$WERKMAP/.lokaal" B03_WERK="$KETEN/jlt50" B03_UITVOER="$KETEN/testsets"
SLOT="$WERKMAP/.lokaal/stackslot"
SET="$B03_UITVOER/f6-segmenten-v2-vol-s20261127"
BEWIJS=docs/platform-v2/test-evidence/b03-070.json
VAST=$(jq -er '.manifest_sha256' "$BEWIJS")
IS_PAKKET="$KETEN/intro-skipper-v12.0.8.0.zip"

df -h "$KETEN"
"$PY" -m b03h segmenten bronscheiding
"$SLOT" nice -n 10 "$PY" -m b03h corpus maak f6-segmenten --versie 2 --schaal vol --seed 20261127 --bevries
"$PY" -m b03h corpus controleer "$SET"
"$PY" tools/b03-harnas/tests/herhaal_segmenten.py "$SET" "$VAST"

"$SLOT" nice -n 10 "$PY" -m b03h segmenten spike --intro-pakket "$IS_PAKKET" --uit "$KETEN/s-is.json"
STACKSLOTEN=1 "$SLOT" nice -n 10 "$PY" -m b03h segmenten meet \
  --set "$SET" --manifest-sha256 "$VAST" --baseline "$BASIS" --runs 3 \
  --profielen stock-standaard,is-standaard,is-ruim,jelly-leon \
  --intro-pakket "$IS_PAKKET" --spike-bewijs "$KETEN/s-is.json" --jelly-container "$JL_PROEF" \
  --poort --uit "$KETEN/jlt50.json"

"$PY" -m b03h corpus opruimen "$SET"
```

Het pakket voor S-IS is het ongewijzigde release-zipbestand. Het harnas controleert de pakket-SHA256, de actieve pluginversie en de zichtbaarheid van segmenten op acht synthetische ontwikkelitems. Alleen de laadproef gebruikt deze items. De twee IS-profielen gebruiken de standaardinstellingen (25%, maximaal 10 minuten) en het ruimere venster (50%, maximaal 20 minuten). Elk profiel krijgt een eigen tijdelijke stockserver op de vastgezette 12.x-digest. Er wordt geen externe segmentdatabase gekoppeld. [Intro Skipper-release 12.0.8.0](https://github.com/intro-skipper/intro-skipper/releases/tag/12.0%2Fv12.0.8.0)

Voor alleen baseline (a) gebruikt dezelfde opdracht `--profielen stock-standaard` zonder de opties voor IS, Jelly Leon of de eindpoort. Voor S-G2-42 en S-G2-44 geeft `--profielen jelly-leon --schaduw --jelly-container "$JL_PROEF"` de kandidaten in schaduwmodus. Laat daarbij `--poort` weg. In publicatiemodus vergelijkt het harnas de multiverzamelingen van type, begin- en eindtick uit `GET /media/v1/segments/{itemId}?view=candidate` en `GET /MediaSegments/{itemId}`. Een onvolledige analyse, een ontbrekend item of een afwijkende tick breekt de meting af.

### Vooraf vastgelegde drempels

Per aflevering en type telt een label hoogstens één keer en een voorspelling hoogstens één keer. Een match vereist IoU ≥ 0,5. Precisie en recall krijgen een tweezijdig Wilson-95%-interval. F1 is het harmonisch gemiddelde, berekend uit de gezamenlijke tellingen. Bij nul voorspellingen blijft precisie onbepaald. Een lege bibliotheek levert geen meting op.

| Type | Streef-n | Ondergrens precisie | Ondergrens recall | Grensfout p95 |
| --- | ---: | ---: | ---: | --- |
| Intro | 60 | 0,90 | 0,80 | ≤ 1,5 s voor begin- en eindfouten samen |
| Outro | 60 | 0,90 | 0,75 | ≤ 2,0 s voor de eindfout |
| Recap | 40 | 0,85 | 0,65 | — |
| Preview | 30 | 0,80 | 0,50 | — |
| Intro na het zoekvenster en seizoensvariant, elk afzonderlijk | 20 | — | 0,65 | — |

Het rapport geeft per type de mediaan en p95 van de absolute grensfout, het aandeel binnen één seconde en scores per augmentatie. Onder de streef-n luidt het resultaat `smoke-gate (n = …)`. Drie afwisselende runs lezen dezelfde afleveringen. Het rapport vermeldt de belasting rond iedere uitleesrun en telt elke aflevering één keer voor n. De vergelijking met elk IS-profiel gebruikt 10.000 gepaarde bootstrapsteekproeven per aflevering met seed 20261127. Voor het F1-verschil Jelly Leon min IS geldt een 95%-ondergrens van ten minste −0,05 per type en strikt groter dan nul voor late intro, seizoensvariant en recap.

De publicatie mag maximaal twee seconden inhoud per uur onterecht overslaan. De unie van overlappende voorspellingen telt één keer. Voor mid-credit, post-credit en previews geldt nultolerantie bij minstens 30 beschermde scènes. De uitvoer bevat de overlaptijd, het aantal scènes met ten minste 0,1 s overlap en de Wilson-bovengrens. Een correct als Preview getypeerde preview geldt als beschermd bij een overslaand Intro, Outro, Recap of Commercial. De eindpoort vereist nul beschermde overlaptijd.

De verwachte stockuitkomst is nul segmenten. Alleen een geldige meting levert een stockcijfer. Bij een ontbrekende definitieve baseline of te hoge éénminuutbelasting (grens 4,0) eindigt het commando met exitcode 3 en `NIET GEMETEN (machinelast)`. Bij een ontbrekende of onbruikbare IS-laadproef blijft baseline (b) Geblokkeerd. Echte series vragen twee onafhankelijk gelabelde rondes, menselijke bevestiging voor Pioneer One en een eigen bibliotheeksteekproef.

## Leren — holdout-meting JLT-54 (S-G4-40, B03-075)

`python -m b03h segmenten leren` meet of één bevestigde correctie per variant de grensfout op de andere afleveringen van die variant verlaagt. Het gebruikt dezelfde bevroren set, hetzelfde manifest en dezelfde wegwerpcontainer als JLT-50 (label `org.jelly-leon.proef=jlt50`, media alleen-lezen, lokale poort), maar in schaduwmodus en met voltooide analyse. Draai het hele commando achter `stack.lock`; het neemt zelf geen slot.

```bash
export PYTHONPATH=tools/b03-harnas
PY=tools/jelly-leon/.venv/bin/python
SET="$KETEN/testsets/f6-segmenten-v2-vol-s20261127"
VAST=$(jq -er '.manifest_sha256' docs/platform-v2/test-evidence/b03-070.json)
flock "$WERKMAP/.lokaal/stack.lock" nice -n 10 "$PY" -m b03h segmenten leren \
  --set "$SET" --manifest-sha256 "$VAST" --jelly-container "$JL_PROEF" \
  --uit docs/platform-v2/test-evidence/b03-075-jlt54-leren.json
```

Generaliseerbaarheid (S-G4-40 deel 2): dezelfde meting op een nieuwe, ongeziene set van precies hetzelfde recept met een
andere seed, gemaakt zonder `--bevries` buiten de repo. `--ongezien` eist hetzelfde recept, dezelfde versie, schaal en
parameters als het bevroren manifest, een andere seed en een geldig eigen manifest; de bevroren set blijft onaangeroerd.

```bash
"$PY" -m b03h corpus maak f6-segmenten --versie 2 --schaal vol --seed 20261207   # B03_UITVOER buiten de repo
flock "$WERKMAP/.lokaal/stack.lock" nice -n 10 "$PY" -m b03h segmenten leren --ongezien \
  --set "$B03_UITVOER/f6-segmenten-v2-vol-s20261207" --jelly-container "$JL_PROEF" --uit "$KETEN/jlt54-ongezien.json"
```

Vooraf vastgelegd (niet aanpassen na de meting):

- Een variant is (familie, seizoen) uit `grondwaarheid.json`. Varianten met minder dan 4 afleveringen tellen niet mee. Minder dan 5 varianten breekt de meting af ("te weinig varianten").
- Een film (zonder seizoen) is geen variant. De laagste aflevering met intro van een variant is de referentie. De editor (de synthetische beheerfixture) zet daar de intro op de labelgrenzen met `scope: "variant"`: `adjust` van de intro-kandidaat met de grootste IoU, anders `add`. `AutoPropagateConfirmed` blijft op de standaard `propose`.
- De andere afleveringen vormen de holdout. Grensfout vóór: de intro-kandidaat met de grootste IoU (overlap > 0); zonder kandidaat telt de labelduur per grens. Grensfout na: de doorgegeven grens (bron `propagated`) met de grootste IoU, anders dezelfde regel als vóór. Begin- en eindfouten samen geven de p95. Een holdout-aflevering zonder intro telt niet mee voor de grensfout; elke intro die daar toch binnenkomt, telt als `onterecht_doorgegeven`.
- Aanvulling vóór de eerste score (2026-12-07): de eerste twee pogingen braken af vóór elke correctie, op de film zonder seizoen en op één aflevering zonder intro. De twee regels hierboven over films en afleveringen zonder intro zijn toen toegevoegd; de set is niet gewijzigd.
- Poort: als de p95 vóór groter is dan 1 s, moet hij minstens 50 % dalen; anders luidt het oordeel "niet van toepassing". Een doorgegeven grens die een mid-credit, post-credit of preview raakt, telt als schending; de eis is 0. Ook `onterecht_doorgegeven` moet 0 zijn (aanvulling deel 2, vóór de nieuwe meting). In `propose` verandert `GET /MediaSegments` van de holdout niet.
- Exitcode 0 = voldoet, 4 = niet van toepassing, 1 = niet gehaald of een fout. Echte afleveringen vragen bevestigde labels (BG-34).

## Volgmodus in de emulator (S-G3-21, JLT-07, B03-026)

Bewijs dat een Android TV-app zonder SyncPlay de webgroep volgt (BG-10 optie 1: volgmodus, geen clientpatch). Het harnas
start een wegwerpserver (stock Jellyfin 12.4 op de vastgezette digest met de gebouwde plugin-DLL), schakelt Watch Together
aan, laat de tv-app inloggen via Quick Connect (emulator, KVM, 4 GiB, één emulator tegelijk) en koppelt haar via E12
(`POST /media/v1/watch/groups/{id}/followers`). Een nagebootste websessie (SyncPlay via REST en WebSocket, met Ready en
voortgangsmeldingen; geen echte browser) bedient de groep met ten minste 30 acties: pauze, hervatten, spoelen en volgende
aflevering (3 afleveringen van de framecode-testset, 34 acties). 4 en 17 s na elke actie leest het harnas het
framenummer uit een schermafdruk van de emulator en vergelijkt de afspeelpositie met de referentieklok van de groep; de
meetonzekerheid is de duur van de schermafdruk (half) plus één frame. Gate: p95 van het absolute verschil na correctie
(17 s) ≤ 2 s, met n erbij; telt n < 30, dan is het een smoke-gate. Eerst de stock-app (androidtv 0.19.10, publiek pakket,
sha256 in het bewijs), daarna de Jelly Leon-build uit `jelly-leon-clients` (alleen gelezen, niets gewijzigd).

Negatieve proeven in dezelfde run: (a) geen pauze/hervat-lus: wissels van de pauzestand per actie (server) en het aantal
Pause/Unpause-commando's dat de tv ontving (WebSocket-berichten uit logcat) blijven binnen één herhaling per actie; (b) de
controlerende websessie meldt zich af: de tv staat binnen 15 s niet meer als volger (E11) en ontvangt daarna geen enkel
commando meer (de plugin stuurt nooit een commando met een lege controllingSessionId; de analyzer en WatchVolgTests dwingen
dat af); (c) de diagnose (E9) toont het label "Volgen (±2 s)" met status actief.

Voorwaarden: `/dev/kvm`, de Android-SDK met de `tv`-AVD (`b03h/android.py`), docker, en de framecode-testset
(`python -m b03h corpus maak f1-framecode --schaal vol`). De run neemt zelf `gradle.lock` (één emulator tegelijk) en hoort
achter `stack.lock`; een machinelast boven 4 maakt de run ongeldig (NIET GEMETEN). Geen echte browser, Swiftfin en echte tv's
blijven NIET GEVALIDEERD. Mislukt de emulator, dan staat er `Sim-mislukt` met de oorzaak in het bewijs, niet mooier gemaakt.

Het exacte bewijscommando (vanuit de werkmap van het platform, in de repo `jelly-leon`):

```bash
flock .lokaal/stack.lock nice -n 10 python -m b03h volgmodus \
  --plugin-dll plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/bin/Release/net10.0/Jellyfin.Plugin.JellyLeon.dll \
  --jl-apk ../jelly-leon-clients/androidtv/app/build/outputs/apk/debug/jellyfin-androidtv-v0.0.0-dev.1-debug.apk \
  --uit docs/platform-v2/test-evidence/jlt-07-volgmodus.json
```

Het bewijs (schema `b03-016-baseline/1`, validatie `Sim-getest` of `Sim-mislukt`) staat per app in `metingen` (id
`JLT-07-stock` en `JLT-07-jelly-leon`); de meetpunten, de tv-commando's en de logs staan in de map `…-bijlagen` ernaast.
Rekendelen (raster lezen, plan, p95 met onzekerheid, wissels, lus, stoptijd, commandotelling, nagebootste websessie) staan in
`tests/test_volgmodus.py`.

## Pluginpagina Metadata-suggesties (S-G3-29)

`playwright/pluginpagina.mjs` opent de pluginpagina in Chromium, Firefox of WebKit en meldt toestand, kaarten en
verzoeken naar `/media/v1/`. Aangestuurd door `tools/jelly-leon/e2e/metadatapagina_proef.py`:
`python tools/jelly-leon/e2e/metadatapagina_proef.py --image <runtime-image> --plugin-map <map met plugin> --werkmap <map> --rapport <json>`.

## Recall Quality (S-G3-12)

Drie stappen; de set is de geregenereerde T-QC (`corpus maak --recept f4-tqc`, bevroren manifest). Zwaar: via `stackslot`.

```bash
S=<map met de testset f4-tqc-v1-vol-…>; R=<uitvoermap buiten de repo>
# 1. feiten: de werker (jl_werker.kwaliteit, niveau 1,5 en alle brokken van niveau 2) in de jelly-leon-image, zonder netwerk,
#    media alleen-lezen; schrijft per bestand een JSON in $R/feiten en de sha256 van de set voor en na (meta.json). Hervatbaar.
.lokaal/stackslot nice -n 10 env PYTHONPATH=tools/b03-harnas python -m b03h qc-recall feiten \
  --set "$S" --corpus .lokaal/media-corpus --uit "$R" --image jelly-leon:<tag>
# 2. oordelen: de plugin-Detectie (xUnit KwaliteitRecallTests) zet de feiten om in bevindingen per niveau.
JL_QC_FEITEN=$R/feiten JL_QC_OORDELEN=$R/oordelen.json dotnet test plugins/JellyLeon.Plugins.sln -c Release \
  --filter "FullyQualifiedName~KwaliteitRecallTests"
# 3. tellen: recall per klasse (n, k, Wilson-95%-ondergrens, gate), tijdcode binnen 1 s en de negatieve sets.
PYTHONPATH=tools/b03-harnas python -m b03h qc-recall tel --set "$S" --oordelen "$R/oordelen.json" --uit "$R/recall.json"
```

Gates: per codecklasse ondergrens ≥ 0,80 bij n ≥ 30, audioklassen ≥ 0,70 bij n ≥ 20, anders smoke-gate. Een treffer voor
`decode_error` is een bevinding `decode_error` of `container_error` met ernst hoog (`via_container_error` telt de tweede soort
apart); tijden in de grondwaarheid zijn containertijden en worden met `start_s` van het bestand verschoven.

## Pluginpagina Mediakwaliteit (S-G3-16)

`playwright/pluginpagina.mjs` opent ook de pagina `JellyLeonQuality` (`"pagina": "JellyLeonQuality"`): met `layout` (`modern` of
`desktop-legacy`), `breedte`, `tabs` (elk tabblad wordt geopend en uitgelezen) en `acties` (`{tab, knop, waarde?}`). Aangestuurd door
`tools/jelly-leon/e2e/qualitypagina_proef.py` (Chromium, Firefox en WebKit, Modern en Legacy, 360 en 1440 px):
`python tools/jelly-leon/e2e/qualitypagina_proef.py --image <runtime-image> --plugin-map <map met plugin> --werkmap <map> --rapport <json>`.
Eenmalig `npm ci` in `playwright/`. Het onderdeel `legacy` van `b03h clientmatrix` is iets anders (een derden-client met oude auth-headers).

## Pluginpagina Intro's en aftiteling (S-G4-16, B03-076 serverdeel)

`playwright/pluginpagina.mjs` opent ook de pagina `JellyLeonSegments` (`"pagina": "JellyLeonSegments"`), met dezelfde invoer als bij
Mediakwaliteit; per tabblad levert het `zichtbare_tabs` en bij `acties` een reeks `knoppen`. De conventie van S-G3-16 blijft: de
Playwright-logica staat in `pluginpagina.mjs`, niet in `harnas.mjs`. Aangestuurd door `tools/jelly-leon/e2e/segmentenpagina_proef.py`
(Chromium, Firefox en WebKit, Modern en Legacy, 360 en 1440 px; wegwerpcontainer met stock Jellyfin 12.x en de gebouwde plugin-DLL):

```bash
flock "$WERKMAP/.lokaal/stack.lock" nice -n 10 \
  python tools/jelly-leon/e2e/segmentenpagina_proef.py --image <stock-image> --plugin-map <map met plugin> --werkmap <map> --rapport <json>
```

Negatief: kijker 403, `409 qc_sample_incomplete`, `409 export_required`, module uit zonder verzoeken naar de module, `OutroEofGuardSeconds`
0 tot 5. De tijdlijn toont geen trickplay-miniaturen: ADR-0032 laat in de pagina alleen `vraag()` met eigen paden toe en er is nog geen eigen
route die een tegel levert (open punt).

JLT-51 opnieuw meten na S-G4-15 en S-G4-40: de opdracht uit "Testset en meetcommando" met `--profielen jelly-leon`, de proefcontainer in
publicatiemodus (`--publiceer` met reden "testinstantie") en de baseline `b03-016-baseline-voormeting-12.4.json`. Eis: 0 s beschermde scène
binnen een overslaand segment.

## Pluginpagina Apparaten (S-G4-42, B03-066 en B03-068 beheerdeel)

`playwright/pluginpagina.mjs` opent ook de pagina `JellyLeonDevices` (`"pagina": "JellyLeonDevices"`). In plaats van `tabs` en `acties` geeft u
`stappen` mee (`[{naam, doe:[{klik:"<css>", tekst?}|{vul:"<css>", waarde}]}]`); na elke stap volgt een momentopname van toestand, melding,
lijst, detail, bevestigingsvraag, DV-blok (`data-dv`, markering `verschilt`) en schakelaars, plus de verzoeken sinds die stap en alle
verzoeken buiten de eigen server (`vreemde_verzoeken`, hoort leeg te zijn). `mg_dubbel` vervangt in de browser het antwoord van de leesroute
`GET /media/v1/devices/mediaguard-dv` (de container heeft geen weg naar MediaGuard). Aangestuurd door `tools/jelly-leon/e2e/apparatenpagina_proef.py`
(Chromium, Firefox en WebKit, Modern en Legacy, 360 en 1440 px; wegwerpcontainer met stock Jellyfin 12.x en de gebouwde plugin-DLL; de apparaten
komen als testapparaten met eigen DeviceId langs de openbare weg binnen):

```bash
flock "$WERKMAP/.lokaal/stack.lock" nice -n 10 \
  python tools/jelly-leon/e2e/apparatenpagina_proef.py --image <stock-image> --plugin-map <map met plugin> --werkmap <map> --rapport <json>
```

Negatief: gewone kijker 403 op E9 tot en met E12 en de DV-leesroute (de pagina-HTML zelf is upstream zonder rechten opvraagbaar en bevat geen gegevens; de stock-webclient opent haar niet voor een kijker); elke weigering van E11 (404, 412, 422, 409
`test_session_required`, 409 `decision_exists`, zonder If-Match) en E12 (404, 412, 422, 409 `not_stock_client`, 409 `device_excluded`);
MediaGuard onbereikbaar geeft "MediaGuard: onbekend"; geen verzoek buiten de eigen server en geen schrijvend verzoek; module uit zonder verzoeken in een lus.
De deeplink naar MediaGuard staat als tekst: de guard van de ingebedde webbronnen (ADR-0032) verbiedt elementen met een adres.

### Pluginpagina Watch Together (S-G4-44)

`pluginpagina.mjs` opent met `pagina: "JellyLeonWatch"` de beheerpagina Watch Together (9 tabbladen: Algemeen, Privacy en uitnodigingen,
Kinderprofielen, Synchronisatie, Externe deelnemers, Chat en reacties, Rechtencontrole, Overzicht, Gegevens). Ook hier komen `stappen` mee
(`{klik}`, `{vul}`, en `{kies:"<css>", waarde}` voor een keuzelijst); de momentopname bevat de tabbladen, het actieve paneel, de
decorator-markering (`data-decorator`, `data-kleur`), de uit-blokken (`data-uit`), de bevestigingsvraag van het opruimen en de uitkomst.
`e16_dubbel` vervangt in de browser het antwoord van E16 (geforceerd inactieve decorator met een ingesteld kind, voor de rode melding).
Aangestuurd door `tools/jelly-leon/e2e/watchpagina_proef.py` (Chromium, Firefox en WebKit, Modern en Legacy, 360 en 1440 px; wegwerpcontainer
met stock Jellyfin 12.x en de gebouwde plugin-DLL):

```bash
flock "$WERKMAP/.lokaal/stack.lock" nice -n 10 \
  python tools/jelly-leon/e2e/watchpagina_proef.py --image <stock-image> --plugin-map <map met plugin> --werkmap <map> --rapport <json>
```

Negatief: gewone kijker 403 op E16, E17, E18 en de instellingen; de pagina-HTML zelf is (upstream, zonder patch) zonder rechten opvraagbaar
(200) en bevat geen gegevens; de stock-webclient opent haar niet voor een kijker (echte, niet-lege `#/home`-doorverwijzing); E18 zonder
bevestiging (leeg, `wissen`, `JA`) geeft 422 en wist niets; opruimen vraagt eerst bevestiging en annuleren doet niets; opslaan wijzigt geen
`UserPolicy` (voor/na-vergelijking van alle testaccounts); de rode melding staat er bij een geforceerd inactieve decorator met een ingesteld
kind; "Externe deelnemers" (besluit BG-09) en "Chat en reacties" (besluit BG-12) tonen "uit" zonder velden; module uit zonder verzoeken in een lus.
