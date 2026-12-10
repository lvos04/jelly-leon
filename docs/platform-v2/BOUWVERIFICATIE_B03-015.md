# Bouwverificatie B03-015 deel A — overname van de kijkgeschiedenis uit Emby (golf 0, 2026-11-09)

Omgeving: Ubuntu-ontwikkelmachine (22 CPU's, 14,5 GiB RAM, Docker Engine), Python 3.12 (venv `tools/jelly-leon/.venv`,
niet gecommit) en GitHub Actions (`ubuntu-24.04`). Containers: **echte** `emby/embyserver:4.10.2.0@sha256:7082c63b…65cc1`
(digest op 2026-11-09 gecontroleerd met `docker buildx imagetools inspect`) en stock
`jellyfin/jellyfin:12.4@sha256:fea863d0…1771`. Stacks lokaal alleen onder `flock …/.lokaal/stack.lock`; containers, volumes
en de testset zijn na elke run opgeruimd (BG-38: alleen het recept in `testbibliotheek.py` en het manifest in het bewijs
blijven).

**Niets hiervan is op de echte NAS, met de echte Emby van de gebruiker of op echte apparaten uitgevoerd.** D07 (versie,
gebruikers, bibliotheken en mountpaden van de echte Emby) is niet gemeten. Validatie: *Sim* (echte containers op de
ontwikkelmachine en in CI); JLT-74 blijft **Geblokkeerd — NIET GEVALIDEERD (echte NAS)**.

## 1. Wat is gebouwd

| Onderdeel | Pad | Commit(s) |
|---|---|---|
| Beoordeling JellyPlex-Watched v9.0.0 → eigen tool | `docs/adr/ADR-0025-…` | `4da5292f5` |
| Overnametool (alleen standaardbibliotheek) + unit- en simulatortests | `tools/emby-overname/` | `3461a04ba`, `650bd9765`, `746b1def9` |
| JSON Schemas (export, plan, rapport, akkoord) | `tools/emby-overname/schemas/` | `f069c761a` |
| E2E-harnas, loggende proxy, MediaGuard-simulator, testbibliotheek | `tools/emby-overname/e2e/` | `a169b278d` … `63718a92d` |
| CI-job *emby-overname* | `.github/workflows/jelly-leon-ci.yml` | `a169b278d` |
| Procedure en controlelijst voor de gebruiker | `docs/platform-v2/OVERNAME_EMBY.md` | (deze ronde) |

## 2. Tests — exacte commando's en uitkomsten

| Commando | Uitkomst |
|---|---|
| `tools/jelly-leon/.venv/bin/python -m pytest -q tools/emby-overname/tests` | **70 geslaagd** (unit, Emby-/Jellyfin-simulators, schema's) |
| `tools/jelly-leon/.venv/bin/ruff check --config tools/emby-overname/ruff.toml tools/emby-overname` | geen meldingen |
| `tools/jelly-leon/.venv/bin/python -m pytest -q tools/jelly-leon/tests` | **166 geslaagd** (incl. EVIDENCE-§11-test met JLT-rijen) |
| `actionlint .github/workflows/jelly-leon-ci.yml` | geen meldingen |
| `flock <WERKMAP>/.lokaal/stack.lock nice -n 10 tools/jelly-leon/.venv/bin/python tools/emby-overname/e2e/proefrun.py --modus corpus --uitvoer …/corpus-3` | **57/57 geslaagd** (§3; echt mediacorpus, harde links, sha256 gecontroleerd) |
| GitHub Actions *Jelly Leon CI*, job *emby-overname* (`--modus synthetisch --ffmpeg docker`) | **56/56 geslaagd**, run 42695702468 volledig groen (§4) |

## 3. Proefrun met het echte mediacorpus (lokaal)

Bewijs: `test-evidence/b03-015-proefrun-corpus.json` (alle controles met detail) en een voorbeeld van het rapport in
`test-evidence/b03-015-voorbeeldrapport/` (`rapport.md`, `rapport.html`, `rapport.json` + `.sha256`).

Opzet: 24 corpusbestanden (sha256 tegen `SHA256SUMS.bron.txt`/`SHA256SUMS.afgeleid.txt` gecontroleerd) als twee bomen:
Emby onder `/mnt/emby/media`, Jellyfin onder `/data/media` (padvertaling). Opzettelijke gaten (JLT-72): zonder ID's maar
gelijk pad (`pad`), zonder ID's en ander pad (`geen_id`), ontbreekt in Jellyfin (`ontbreekt`), dezelfde IMDb-ID op twee
Jellyfin-items (`dubbel`), twee versies met dezelfde IMDb-ID (Emby bundelt die tot één item → `dubbel`), absolute
anime-nummering in Emby tegenover seizoenen in Jellyfin, en een gewijzigd bestand (zelfde pad, andere grootte) met een
onthouden spoorkeuze (`ander_bestand`). Vijf Emby-gebruikers: beheerder (gekoppeld aan de bestaande Jellyfin-beheerder),
Anna en Bram (volwassenen), Kim (kind: leeftijdsgrens PG, tag Horror geblokkeerd, geen toegang buitenshuis, geen downloads)
en Gast (alleen Films).

Uitkomst (run `corpus-3`, 2026-11-09 20:48–21:05 UTC, loadavg 3,1 → 4,5): **57 van 57 controles geslaagd** —
B03-016-corpuscontrole 1/1, JLT-70 21/21, JLT-71 11/11, JLT-72 7/7, JLT-73 17/17 (per test: *Sim-geslaagd*).

| Test | Kern van het bewijs (gemeten) |
|---|---|
| JLT-70 | Emby bevatte 23 items gezien (met datum en aantal), 7 hervatpunten, 6 favorieten, 0 beoordelingen. Eerste overzetting: 43 schrijfacties, allemaal via `POST /Users/New`, `/Users/{id}/Policy`, `/Users/Configuration` en `/UserItems/{id}/UserData`. Onafhankelijke grondwaarheid (per pad, niet via de tool): **31 van 31 koppelbare items exact** (gezien, aantal, datum, hervatpunt op de tick, favoriet), 5 op de afhandellijst, 36 = 36. Kind: Films+Series expliciet, leeftijdsgrens via de classificatienaam (PG → 10), tag Horror geblokkeerd, geen toegang buitenshuis, geen downloads; gast alleen Films; voorkeuren (o.a. ondertitels altijd, Nederlands) overgezet; **geen enkele gebruiker ziet in Jellyfin iets wat hij in Emby niet mocht zien**. Emby-wachtwoord en leeg wachtwoord → 401. Na een nieuw wachtwoord: inloggen en "Verder kijken" op de exacte tick (protocolsimulator; 3 hervatpunten). Herimport uit het archief op een lege Jellyfin met Emby gestopt: 35 exact + 5 afhandellijst = 40. |
| JLT-71 | Tweede run: 0 schrijfacties (proxy) en dezelfde inhoud-sha256 (`71569c07…`). Delta: precies 3 schrijfacties (nieuw gezien, hervatpunt verder, favoriet erbij); nieuwere Jellyfin-waarde niet overschreven; in Emby verwijderde favoriet ter beslissing op de afhandellijst. Kill na 2 schrijfacties (exit 137, ná het verzoek en vóór "klaar"): hervatten schreef elke actie precies één keer (5 = 5 gepland), herstel herkende 1 al uitgevoerde schrijfactie; aantallen niet dubbel opgeteld. |
| JLT-72 | Afhandellijst: `geen_id` 2, `dubbel` 1 (dezelfde IMDb-ID op twee Jellyfin-items), `ontbreekt` 2 (o.a. absolute anime-aflevering 3: nooit gegokt), `ander_bestand` 1 (spoorkeuze op het gewijzigde bestand niet overgenomen, wel gemeld); 0 stil weggelaten. |
| JLT-73 | Loggende proxy: **826 verzoeken naar Emby, allemaal GET**, alle routes op de witte lijst, geen sleutel in een URL. Testhaak: POST en DELETE vóór het netwerk geweigerd (0 netwerkverzoeken). Emby-kijkgegevens per gebruiker identiek vóór en na **elke** toolrun; exportarchief vóór/na identiek. Geen API-sleutel in logs, rapporten, exports of proxylogs. MediaGuard-**simulator** (Emby `X-Emby-Token`, Jellyfin `Authorization: MediaBrowser Token=…`): kijkpauze op Emby na 0,1 s en op Jellyfin na 0,8 s; 0 mislukte polls. |

## 4. GitHub Actions

*Jelly Leon CI* run **42695702468** (commit `63718a92d`): **alle 7 jobs groen** — manifest, forkregels, upstream-solution
(build + tests), plugins, image + levenscyclus, stock-client-smoketest en **emby-overname** (ruff, 70 tool-tests en de
proefrun met zelfgemaakte clips: **56 van 56 controles**, JLT-70 21/21, JLT-71 11/11, JLT-72 7/7, JLT-73 17/17). Eerdere
run 42692598131 (commit `64d12ab17`) ook volledig groen (56/56). Bewijs: `test-evidence/b03-015-proefrun-ci-synthetisch.json`.
De mislukte CI-runs daarvoor zijn de iteraties uit §5 (harnas en één echte toolbevinding: door Emby gebundelde versies).

## 5. Bevindingen uit de echte containers (gemeten, niet aangenomen)

1. **Emby geeft `PlayCount` en `LastPlayedDate` in lijsten alleen met `Fields=UserDataPlayCount,UserDataLastPlayedDate`**
   (zonder: `PlayCount: 0`, geen datum). De tool vraagt beide; JellyPlex-Watched vraagt alleen de datum (ADR-0025).
2. **Emby 4.10.2.0 bundelt films met dezelfde IMDb-ID in verschillende mappen tot één item met twee versies** (niet in elke
   run even snel; in CI eerst niet, later wel). Jellyfin 12.4 houdt twee items. De tool meldt dit als `dubbel` en kiest nooit
   één versie.
3. **Emby zet bij `POST /Users/{id}/Items/{id}/UserData` ontbrekende velden terug** (`Played` werd weer `false`); van
   belang voor testopzet, niet voor de tool (die schrijft nooit in Emby).
4. **Beoordelingen:** na `POST /Users/{id}/Items/{id}/Rating?Likes=true` (HTTP 200) gaf Emby in de UserData geen `Rating`
   of `Likes` terug, niet in de lijst en niet in het itemdetail (`beoordeling_diagnose` in het bewijs); het rapport toont
   dan 0 beoordelingen in Emby (capability_unavailable aan de bron).
5. **Onthouden spoorkeuzes** zijn alleen zichtbaar via `GET /Items/{id}/PlaybackInfo?UserId=…`; Jellyfin 12.4 heeft geen
   officiële route om ze te zetten. Waar Emby en Jelly Leon verschillend kiezen, staat het op de afhandellijst.
6. **Jellyfin 12.4** geeft tijdens het opstarten een HTML-pagina/HTTP 503; een lege Jellyfin startte in CI de
   bibliotheekscan niet altijd vanzelf (`POST /Library/Refresh` lost het op). Beide alleen relevant voor de testopzet.

## 6. Wat niet is gedaan (eerlijk)

- Geen echte NAS, geen echte Emby van de gebruiker (D07 niet gemeten): JLT-74 **Geblokkeerd — NIET GEVALIDEERD (echte NAS)**.
- Geen Android-emulator en geen stock-web-UI: inloggen en hervatten alleen op protocolniveau gesimuleerd.
- De MediaGuard-delen zijn een simulator; Δ-MG-DUAL/Δ-MG-AUTH zijn werk van media-guard-ultimate.
- Spoorkeuzes kunnen via de officiële Jellyfin 12.4-API niet worden gezet (`capability_unavailable`, afhandellijst).
- De overname-assistent (UI, zodat de gebruiker geen terminal nodig heeft) bestaat nog niet (P4-0).
- Herhaling tegen `jelly-leon:12.x` (gate P4-0) en deel B (overname van een Jellyfin-installatie) nog niet.

## P4-0-herhaling tegen jelly-leon:12.x (2026-11-10)

De gate P4-0 vraagt JLT-70…73 ook tegen de jelly-leon-image (bouwplan §8.3, FASERING golf 0 → P4-0). `proefrun.py` kreeg
daarvoor `--jellyfin-image` (standaard blijft stock 12.4; het bewijs noemt de gebruikte image).

| Commando | Uitkomst |
|---|---|
| `flock …/stack.lock nice -n 10 tools/jelly-leon/.venv/bin/python tools/emby-overname/e2e/proefrun.py --modus corpus --jellyfin-image jelly-leon:p40 --uitvoer …/emby-p40` | **57/57 geslaagd** (corpus 1/1, JLT-70 21/21, JLT-71 11/11, JLT-72 7/7, JLT-73 17/17) in 16 min 19 s; echte `emby/embyserver:4.10.2.0@sha256:7082c63b…65cc1` en de lokaal gebouwde jelly-leon-image 12.4.0-jl.0 (image-ID `sha256:53a03a44…50ed`, gebouwd op commit `7dc66d364`, echte jelly-leon-web-build `5ced8a246`); bewijs `test-evidence/p40/b03-015-proefrun-corpus-jelly-leon-12.4.json` |

Gemeten: dezelfde uitkomst als tegen stock 12.4 (31/31 koppelbare items exact gelijk, 0 stil weggelaten: 37/37
verantwoord, tweede run 0 schrijfacties met identieke inhoud-sha256, alleen GET naar Emby, Emby-kijkgegevens per
gebruiker vóór en na identiek, herimport uit het archief exact). Containers, testset en werkmappen zijn daarna
opgeruimd (BG-38). Nog steeds alleen Sim: de echte Emby op de NAS (D07, JLT-74) is niet gebruikt.

## QA-review golf 0 + P4-0 (2026-11-10)

Onafhankelijke herhaling door de QA-reviewer, met een eigen build van de jelly-leon-image (`jelly-leon:qa`, commit
`5206ab4bf`, echte web-build `5ced8a246`) en de echte `emby/embyserver:4.10.2.0@sha256:7082c63b…65cc1`. Alles Sim; de echte
Emby op de NAS (D07, JLT-74) is niet gebruikt.

**Gevonden en gerepareerd**

1. **Doelcontrole ontbrak (HARDE EIS: nooit schrijven in Emby).** Gemeten met een wegwerp-Emby 4.10.2.0: Emby accepteert
   óók de Jellyfin-header `Authorization: MediaBrowser … Token="<Emby-sleutel>"` (`GET /Users` → 200). Wees het adres van
   Jelly Leon per vergissing naar Emby (verkeerde keuze in de latere overname-assistent), dan hield niets in de tool
   schrijfacties (`POST /Users/New`, `/Users/{id}/Policy`, …) naar Emby tegen behalve toevallige API-verschillen. Nu:
   eerst zónder sleutel `GET /System/Info/Public` en alleen door bij `ProductName` "Jellyfin Server" (Emby meldt geen
   ProductName — gemeten); zelfde adres of zelfde server-ID als de bron → exit 9; zonder bevestigd doel weigert de client
   elk verzoek vóór het netwerk (commit `5206ab4bf`). Unit- en integratietests; bewezen dat ze zonder de controle falen.
   In de E2E-proefrun (JLT-73) nu ook tegen de echte Emby: Jelly Leon-adres → Emby, met de Emby-sleutel: proefrun en
   overzetten exit 9, van de doelkant alleen 2× `GET /System/Info/Public`, Emby-kijkgegevens vóór/na identiek.
2. **Een GET liet Emby schrijven.** In de eerste QA-proefrun faalde de controle "exportarchief vóór en na identiek":
   bij de beheerder verschilde de spoorkeuze van *Spring (2019).mkv* (vóór: grootte 0, geen audio; na: 81 782 463 bytes,
   opus/eng). Nagemeten met een wegwerp-Emby: Emby had dat VP9/Opus-bestand na de scan niet geanalyseerd (grootte 0,
   0 streams); de eerste `GET /Items/{id}/PlaybackInfo` gaf leeg terug en liet Emby het bestand op de achtergrond alsnog
   analyseren en opslaan (de tweede gaf wel grootte en streams). Geen kijkgegevens, maar wel een door de tool veroorzaakte
   schrijfactie in Emby. Nu vraagt de tool voor een bestand met grootte 0 geen PlaybackInfo (zo'n bestand is nooit
   afgespeeld en heeft dus geen onthouden spoorkeuze) en noemt het item in de export onder `spoorkeuzes_niet_gelezen`.
3. **Overclaim in EVIDENCE.json.** JLT-60, JLT-63, JLT-70 en JLT-73 stonden op `Sim-geslaagd` terwijl een deel van de
   acceptatie niet is uitgevoerd (Android-emulator/stock-web na de upgrade; Android-emulators, SyncPlay, skipknoppen en
   downloaden; het MediaGuard-deel alleen met een eigen simulator omdat Δ-MG-DUAL/Δ-MG-AUTH ontbreken). Teruggezet naar
   `Sim-getest` met uitleg in `opmerking`.
4. **Clientdeel JLT-70 deels ingevuld:** `proefrun.py --browser chromium` laat een overgezette gebruiker in een echte
   Chromium (Playwright-harnas van B03-016) inloggen met het nieuwe wachtwoord en op de detailpagina hervatten; gemeten aan
   de serversessie (eerste `PositionTicks` binnen 3 s van het overgezette hervatpunt) en aan het beeld. Ook in CI. De
   Android-emulator blijft open.
5. **Harnas:** de wachtlus op de bibliotheekscan wachtte altijd de volle 15 minuten, omdat door Emby gebundelde versies
   alleen in de itemdetails staan; die worden nu meegenomen zodra Jellyfin klaar is.

**Herhaalde metingen (lokaal, onder `stack.lock`)**

| Commando | Uitkomst |
|---|---|
| `flock …/stack.lock nice -n 10 …/proefrun.py --modus corpus --jellyfin-image jelly-leon:qa --browser chromium --uitvoer …/proefrun-corpus` (vóór reparatie 2) | 61/62: alles geslaagd behalve "exportarchief vóór en na identiek" (bevinding 2); verkeerd-doel-controle en browser-hervatten geslaagd (Kim, eerste PositionTicks 1 172 121 350 tegen 1 170 126 007 verwacht) |
| Eigen analyse van `proxy-emby.jsonl` van die run | 905 verzoeken naar Emby, **alle GET**, alle HTTP 200, 0 met een sleutel in de URL, alleen routes van de witte lijst (`/Items/{id}/PlaybackInfo` 414×, `/Users/{id}/Items` 120×, …); naar Jelly Leon alleen de toegestane POST-routes (UserData 39, Users/New 4, Policy 4, Configuration 4) |
| Idem na reparatie 2 en de scanlus | **62/62 geslaagd** in 2 min 7 s (corpus 1/1, JLT-70 24/24, JLT-71 11/11, JLT-72 7/7, JLT-73 19/19); exportarchief vóór/na identiek; *Spring* staat bij de beheerder onder `spoorkeuzes_niet_gelezen`; browser: Kim hervat *B03 Testserie S01E02* via Direct Play, eerste PositionTicks 1 170 126 000 tegen 1 170 126 007 verwacht; bewijs `test-evidence/p40-qa/b03-015-proefrun-corpus-jelly-leon-qa.json` (de mislukte eerste run: `…-voor-reparatie.json`) |
| Eigen analyse van `proxy-emby.jsonl` (run na reparatie) | 893 verzoeken naar Emby, **alle GET**, alle HTTP 200, 0 sleutels in een URL, alleen routes van de witte lijst; `test-evidence/p40-qa/verkeersmeting-eigen-telling.json` |
| Image-E2E zoals CI-job *image*, `jelly-leon:qa`, onder `stack.lock` | levenscyclus 31/31 (lege `/config`, healthy, herstart en nieuwe container zonder dataverlies, downgradeweigering met `/config` byte-gelijk), CI-guard testdatalicenties op de image in orde, terugzetproef 10/10, upgradeproef 10.11.11 → 12.4 18/18 (JLT-61 b opnieuw gemeten: stock 10.11.11 gezond, aanmelden HTTP 500, geen stille schade → blijft Sim-mislukt), compat-API 5/5, UG-runtime 6/6; `test-evidence/p40-qa/` |

GitHub Actions *Jelly Leon CI* run **42762467348** (commit `17165e8ec`): **8/8 jobs groen**; de job emby-overname draaide de
proefrun synthetisch met `--browser chromium`: **61/61**, waaronder het verkeerde doel (exit 9, alleen 2× `GET /System/Info/Public`)
en hervatten in Chromium (eerste PositionTicks 224 008 750 tegen 222 276 007 overgezet); bewijs
`test-evidence/p40-qa/ci-42762467348-b03-015-proefrun-synthetisch.json`.

Na afloop opgeruimd: containers, werkmappen en testsets (BG-38); de Emby-image en `jelly-leon:qa` zijn lokaal verwijderd
(opnieuw op te halen/bouwen op digest en commit).


## JLT-70 · Overdracht voor de Android-emulator (S-P40-32)

`proefrun.py --clientproef` bewaart de Jelly Leon-configuratie met de testmedia en per testgebruiker het item en
het hervatpunt uit de eerste overzetting. Het clientharnas kan deze server opnieuw starten. De telefoonemulator en de
officiële Android-app volgen in S-P40-70 in `jelly-leon-clients`. [Gebruik en bestandsformaat](../../tools/emby-overname/README.md#android-clientproef-na-de-overname-jlt-70)

Op 28 november 2026 doorliepen alle 98 tests van `tools/emby-overname/tests` hun controles op bouwcommit
`3920a53e50`. Daarvan toetsen er 21 de nieuwe overdracht. De CLI weigerde een uitvoermap in de Git-werkboom
met exitcode 2. De containerproef met `--clientproef` had bij deze meting nog geen testslot gekregen.
Het aanmaken en herstarten van het clientpakket moet nog worden aangetoond.

## P6-herhaling met de eindimage (2026-11-28)

**De archiefroute op de eindimage is beproefd. De generale repetitie met een gevulde alleen-lezen-bron staat open.**
De eigen lokale Emby-container meldde 4.10.2.0. De startwizard, het vullen van de kijkhistorie en het simuleren van een kijksessie in het gebruikelijke E2E-harnas sturen POST of DELETE naar Emby. Voor deze stap gold alleen GET, ook tijdens de inrichting. Voor de deelproeven zijn vier exportbestanden met controlesommen uit de eerdere lokale proef gebruikt. Een startklare Emby-testdatamap met de vijf gebruikers en een geldige testsleutel ontbrak.

De serverimage `jelly-leon:p6` had ID `sha256:87a5e00d59597f60ab37a1822bf9f84d8394048845e85a7152d0c8a7f5594417`, servercommit `5d8784c635ea012065b3b2d312117e73fc88d7ae` en webcommit `5ced8a24601e30038cafae5dab2f0520b3325427`. De laatste wijziging aan de uitgevoerde harnascode was voor de synthetische proef `86597b137c8d73377228c13ab0b247526d4351f9` en voor de corpusproef `fd20e6ce50e84841de155bf16a2abc8a260a24b7`. De meetbijlage bevat ook de gemeten Git-bomen en de toenmalige werkcommits. Beide gebruikten bronimage `docker.io/emby/embyserver:4.10.2.0@sha256:7082c63b10a2fcb3805a7eaebba407d5723bc57c085c9f0b29b7d0a702765cc1`. De bronarchieven kwamen in beide deelproeven uit de synthetische proef S-P40-30. Het doel bevatte respectievelijk synthetische clips en de bestanden uit het mediacorpus. [Meetwaarden en onderbouwing per testrol](test-evidence/s-p6-32-archiefproeven.json)

| Onderdeel | Synthetische doelbibliotheek | Mediacorpus op het doel |
|---|---|---|
| Uitgevoerde harnascontroles in de archiefproef | 14/14 | 10/10 |
| Inventaris en nieuwe export op de lokale Emby-bron | Beide geweigerd, exit 5 | Beide geweigerd, exit 5 |
| Bestaande archieven en tweede export | Vier bestands- en inhoudshashes gecontroleerd. `vergelijk-export` gaf exit 0 en nul verschillen voor de eerste twee exports | Dezelfde vier archieven gecontroleerd, dezelfde vergelijking |
| Droge proef en planakkoord | Nul schrijfacties in de droge proef. Zonder geldig planakkoord exit 3, nul schrijfacties | Gelijk |
| Eerste overzetting op koude kopie | 43 schrijfacties. 36 verantwoord (31 exact, 5 op de lijst) | 43 schrijfacties. 36 verantwoord (31 exact, 5 op de lijst) |
| Herhaling | Nul geplande en nul uitgevoerde schrijfacties, dezelfde inhoudshash van het rapport | Gelijk |
| Delta uit de tussenexport | 3 schrijfacties. 37 verantwoord (31 exact, 5 op de lijst, 1 nieuwer op het doel) | 3 schrijfacties. 37 verantwoord (31 exact, 5 op de lijst, 1 nieuwer op het doel) |
| Afbreken en hervatten | Exit 137 na twee schrijfacties. Vijf acties elk eenmaal uitgevoerd. 40 verantwoord (34 exact, 5 op de lijst, 1 nieuwer op het doel) | Exit 137 na twee schrijfacties. Vijf acties elk eenmaal uitgevoerd. 40 verantwoord (34 exact, 5 op de lijst, 1 nieuwer op het doel) |
| Akkoord op het eindrapport | Volledig akkoord geaccepteerd. Eén ontbrekend verschil gaf exit 6 | Gelijk |
| Herimport met `--bron-archief`, Emby uit | Opnieuw op een leeg doel, 35 exact en vijf op de lijst | Opnieuw op een leeg doel, 35 exact en vijf op de lijst |
| Ongewijzigde oorspronkelijke doelmap | SHA-256 vóór en na gelijk | SHA-256 vóór en na gelijk |
| Chromium | Aanmelden, beeld en hervatten gecontroleerd | Niet uitgevoerd |
| HTTP naar Emby, volledige telling van de deelproef | 16 GET, 0 andere methoden | 16 GET, 0 andere methoden |
| MediaGuard-simulator, geslaagde sessieopvragingen | Emby 0/4, Jelly Leon 4/4 | Emby 0/4, Jelly Leon 4/4 |

Bij de eerste overzetting verantwoordden beide rapporten per testrol 13/13 items voor de beheerder, 6/6 en 10/10 voor de twee volwassenen, 5/5 voor het kind en 2/2 voor de gast. De delta hield het nieuwere hervatpunt op Jelly Leon vast en legde de in het bronarchief verwijderde favoriet ter beslissing voor. Na hervatten waren de aantallen respectievelijk 14/14, 8/8, 10/10, 6/6 en 2/2. De vijf ongekoppelde items vallen onder `geen_id`, `dubbel` en `ontbreekt`. Spoorkeuzes en rechten hebben eigen afhandelpunten. De meetbijlage bevat zowel de afhandelredenen als de tellers voor de kijkgegevens.

Het corpusdeel gebruikte een kopie van de gedeelde mediabestanden. Alle 24 corpusbestanden kwamen overeen met het SHA-256-manifest. Alle vier de bronarchieven hadden na beide deelproeven dezelfde SHA-256 als ervoor. Een nieuwe live-delta en een nieuw paar exports van een gevulde Emby zijn niet uitgevoerd. De GET-telling omvat de startcontrole, twee geweigerde bronopdrachten, de doelidentificatie en sessieopvragingen. De MediaGuard-simulator kreeg op Emby HTTP 401. Een positieve kijkpauze op beide servers en behoud van de MediaGuard-database zijn in deze stap niet gemeten. De volledige reeks van 57 corpuscontroles staat open.

De overnametool doorliep de lintcontrole en 112 tests. Bij de eerste Chromium-proef sloot de speler een verbinding terwijl de doelproxy het antwoord schreef. Het verzoek was geteld. De proxy handelt dit inmiddels af zonder fouttrace. Twee regressiegevallen controleren het behoud van de meting na een vroeg gesloten verbinding. `test_doel_dat_emby_is_wordt_geweigerd_voor_elke_schrijfactie` meet exit 9. `test_akkoord_verplicht_en_plan_moet_gelijk_zijn` controleert het planakkoord. `test_testhaak_schrijfpoging_geweigerd_voor_het_netwerk` controleert de client. `test_bronproxy_weigert_schrijfpoging_en_keurt_proef_af` controleert HTTP 405, nul doorgestuurde schrijfpogingen en afkeuring van JLT-73. `test_emby_image_zonder_geldige_digest_stopt_voor_docker` controleert exit 2 vóór Docker of de uitvoermap worden aangeraakt. De eindscan omvat ook de herimportrapporten.

**Niet uitgevoerd.** De beheerpagina uit S-P40-82 ontbreekt in de plugin- en webbronnen van de geteste image. De browserproef betrof de mediaspeler. Voor N-P6-11 staan de beheerproef en de herhaling met de door D07 te meten Emby-versie op vaste digest open. JLT-62 geldt alleen als D07 een bestaande Jellyfin-installatie meet. JLT-74 blijft geblokkeerd voor de echte overname, de laatste delta en de verwijdercontrolelijst bij N-P6-11, N-P6-12 en N-P6-13. [Ontwerp van de beheerpagina](../adr/ADR-0036-b03-015-overname-assistent-in-het-beheer.md)

## P6-herhaling: generale repetitie op de eindimage (S-P6-32, 2026-12-10)

**De archiefroute en de overname-assistent zijn op de eindimage beproefd tegen een lokale Emby-testcontainer met kijkgeschiedenis. Op de echte NAS en met de echte Emby is niets gedaan.**

Doel: `jelly-leon:p6`, image-ID `sha256:6bf0393ff9203a05a1537f5e0fa7b9782138f6fa43d094773bc38d2d49932dfc`, servercommit `787dde77dcdf2458b5aaf3f43f0baa2a9aee1da6`, versie 12.4.0-jl.2, webcommit `6bca2f7ab495`. Bron: een eigen lokale container `docker.io/emby/embyserver:4.10.2.0@sha256:7082c63b10a2fcb3805a7eaebba407d5723bc57c085c9f0b29b7d0a702765cc1` (meldde 4.10.2.0), met vijf testgebruikers (beheerder, twee volwassenen, kind, gast) en 36 items met kijkgegevens, achter de loggende proxy. De Emby-versie van de gebruiker (D07) is niet gemeten; deze repetitie bewijst dus alleen het gedrag met 4.10.2.0. Alle runs gingen via `.lokaal/stackslot nice -n 10`. [Meetwaarden](test-evidence/s-p6-32-generale-repetitie-eindimage.json)

**Harnasherstel.** De eerste twee proefruns van deze dag faalden vóór de eerste controle: het doel kwam niet binnen 300 s op. De containerlog gaf de oorzaak: `/config` had modus 775. De eindimage weigert een datamap die voor groep of anderen beschrijfbaar is, en de plugin draait alleen als 568. `proefrun.py` maakt de doelmappen nu met modus 0700 en start een niet-stock-image als root, zoals een TrueNAS Custom App; de entrypoint draait dan als 568. `assistent.py` deed dat al. Stock Jellyfin draait ongewijzigd als de harnasgebruiker. Daarna zijn beide proefruns opnieuw gedraaid.

| Onderdeel | Proefrun synthetisch | Proefrun corpus | Overname-assistent (beheerroutes) |
|---|---|---|---|
| Controles | 58/61 (JLT-70 21/24, JLT-71 11/11, JLT-72 7/7, JLT-73 19/19) | 59/59 (corpus 1/1, JLT-70 21/21, JLT-71 11/11, JLT-72 7/7, JLT-73 19/19) | 44/44 (assistent 15/15, JLT-70 12/12, JLT-71 1/1, JLT-72 2/2, JLT-73 14/14) |
| Eerste overzetting | 43 schrijfacties (12 gebruikersroutes, 31 UserData), alle 43 zichtbaar in de doelproxy; 31 exact, 5 op de afhandellijst, 36 = 36 | gelijk | 31 exact, 5 op de afhandellijst, 36 = 36 |
| Delta, afbreken en hervatten | delta: 31 exact, 5 op de lijst, 1 nieuwer op het doel; kill na 2 schrijfacties (exit 137), na hervatten 34 exact, 5 op de lijst, 1 nieuwer | gelijk | delta zonder wijziging 0 schrijfacties; delta met wijziging 1 |
| Herimport uit het archief op een leeg doel | 35 exact, 5 op de lijst | gelijk | — |
| Gezien / hervatpunten / favorieten | 21 van 25 gelijk (4 op de lijst) / 7 van 7 op de tick / 5 van 6 (1 op de lijst) | gelijk | 100 % van de koppelbare items |
| Onthouden spoorkeuzes | 25 van 33 gelijk, 8 op de lijst | 26 van 33 gelijk, 7 op de lijst | niet apart geteld |
| Beoordelingen | 0 in Emby | 0 in Emby | — |
| HTTP naar Emby | 905 verzoeken, alle GET | 905 verzoeken, alle GET | 593 verzoeken, alle GET |
| MediaGuard-simulator | 50/50 polls per server, kijkpauze op Emby en Jelly Leon gezien | 15/15 per server, kijkpauze op beide gezien | — |
| Akkoord en weigeringen | eindakkoord volledig: overstap toegestaan; één verschil zonder akkoord: exit 6 | gelijk | overzetten vóór proefrun en zonder akkoord 409; gedeeltelijk akkoord 422 (39 verschillen) en niet opgeslagen; Jelly Leon ongewijzigd na de weigeringen |
| Verkeerd doel | exit 9 | exit 9 | exit 9, daarna overzetten en delta dicht (409) tot een nieuwe geslaagde proefrun |
| Rechten | kind en gast niet meer dan in Emby; wachtwoorden niet overgezet | gelijk | gelijk; anoniem 401, API-sleutel en gewone gebruiker 403 |
| Chromium | **mislukt**: de afspeelknop op de itempagina werd binnen 10 s niet gevonden; daardoor ook geen beeld en geen hervatmeting | niet voorzien | — |

Redenen op de afhandellijst bij de eerste overzetting: wachtwoord niet overgezet 4, recht zonder tegenhanger 5, recht handmatig 2, recht strenger 2, geen_id 2, ontbreekt 2, dubbel 1, ander_bestand 1, spoorkeuze niet overzetbaar 2.

**Chromium-deel.** De oorzaak is niet vastgesteld. De webbron op `6bca2f7ab495` bevat de knopklassen nog (`mainDetailButtons`, `btnPlay`). Het harnas maakt bij een fout geen schermafdruk. Op de eerdere eindimage (2026-11-28) lukte dit deel wel. Dit blijft open: JLT-70 is voor het browserdeel op deze image Sim-mislukt.

**Niet uitgevoerd.** Echte NAS en echte Emby (N-P6-11); herhaling met de door D07 gemeten Emby-versie op vaste digest; Chromium bij het corpus. JLT-74 blijft geblokkeerd; JLT-62 is niet gestart.
