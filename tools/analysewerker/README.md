# Analysewerker

De werker draait als gebruiker en groep 568 met `/opt/jelly-leon/python/bin/python3 -IB -m jl_werker`. Zonder argument bedient hij standaardinvoer en standaarduitvoer (S-G1-30, hieronder). Met `stam` of `dienst` draait hij achter de unix-socket van de plugin (S-G1-32, kop "Socket"). De overname-assistent van S-P40-82 gebruikt dezelfde interpreter.

Elke UTF-8-regel bevat één JSON-object van maximaal 1 MiB, exclusief de regeleinde. De werker houdt de verbinding open tot het einde van de invoer.

| Verzoek | Antwoord |
| --- | --- |
| `{"taak":"ping"}` | `{"antwoord":"pong"}` |
| `{"taak":"versies"}` | `versies` met de gemeten versies van Python, ffmpeg, ffprobe en ffsubsync |
| Ongeldige regel, extra veld of onbekende taak | `{"fout":"ongeldig_verzoek"}` |
| Bericht groter dan 1 MiB | `{"fout":"bericht_te_groot"}` |
| Gereedschap ontbreekt, stopt met een fout of antwoordt te laat | `{"fout":"gereedschap_onbeschikbaar"}` |

De opdrachtbouwer gebruikt vaste programma's en argumentlijsten. De vorm voor ffsubsync kiest WebRTC, één expliciete ondertitelinvoer en standaarduitvoer. De twee ffmpeg-vormen leveren null-uitvoer of ruwe audio op stdout. Geen van deze vormen opent een uitvoerbestand. De JSON-interface biedt uitsluitend de twee taken uit de tabel.

`requirements.lock` bevat de distributiehashes voor CPython 3.12 op Linux x86-64. Alleen srt vereist een bouwstap. De daarvoor gebruikte backend staat in `bouw.lock`. Bij een pakketupdate horen het geselecteerde artefact, de licentie in `licenties.json`, de leveranciersvermeldingen en de audit opnieuw te worden gecontroleerd. De meegeleverde licentieteksten staan bij de distributies in `site-packages`.

De offline rookproef start de werker, stuurt drie berichten, vergelijkt vier daadwerkelijk uitgevoerde versieopdrachten met de SBOM en controleert de rechten van de runtime. De proef oefent ook WebRTC op stilte, SQLite in geheugen en de TLS-context van de gedeelde interpreter. Voer de unittests vanuit deze map uit met `python -m pytest -q tests`.

## Socket

De werkerbewaker van de plugin (`Core/Werker/WerkerBewaker.cs`, ADR-0038) start `-m jl_werker stam` zodra een actieve module jobtypes heeft en `/run/jelly-leon` een eigen map is (0700, eigenaar 568; de start van de container maakt haar als root). De stam is een subreaper en start `-m jl_werker dienst`. De dienst maakt `/run/jelly-leon/werker.sock` (0600) en weigert elke verbinding van een andere uid (`SO_PEERCRED`) zonder antwoord. Elke tool krijgt een eigen sessie en procesgroep. Stopt de dienst hard, dan stopt de stam de overgebleven groepen (SIGTERM, na 5 s SIGKILL), ruimt elk proces op en eindigt met 1; de bewaker start hem dan opnieuw. Het einde van de invoer van de stam (de pijp van de server) is een nette stop.

Grenzen (ADR-0018 punt 1, S-G1-36): de stam zet vóór de dienst voor zichzelf nice 19, ionice idle (`ioprio_set`, zonder extra rechten) en een CPU-affiniteit van de eerste twee toegestane kernen; de dienst en elke tool erven ze. Lukt dat niet, dan start er geen dienst (exit 3). "Twee threads" is zo: hooguit twee kernen tegelijk aan het rekenen. De planner meet via `meting` elke tik en breekt een taak af boven 2,2 kernen (CPU-tijd per seconde), boven 1 GiB RSS of als de grenzen niet gezet blijken; het aantal OS-threads staat alleen ter informatie in de stand (ffmpeg heeft er altijd veel).

Elk bericht is 4 bytes lengte (big-endian) en daarna JSON, in beide richtingen hooguit 1 MiB.

| Verzoek | Antwoord |
| --- | --- |
| `{"taak":"ping"}` | `{"antwoord":"pong"}` |
| `{"taak":"versies"}` | `versies`, of `{"fout":"dependency_unavailable"}` |
| `{"taak":"gereedschap","tool":…,"argumenten":[…]}` (vormen uit `opdrachten.bouw_opdracht`, hooguit 16 argumenten; een absoluut pad alleen onder `/media`, `/cache/jelly-leon` of `/config/data/jelly-leon`, ook na koppelingen) | `{"klaar":{"exitcode":…,"uitvoer_bytes":…}}`; tijdens een pauze `{"fout":"worker_unavailable"}` |
| `{"taak":"pauzeer"}` / `{"taak":"hervat"}` (idempotent, SIGSTOP/SIGCONT op elke toolgroep) | `{"stand":"gepauzeerd"\|"klaar","groepen":…}` |
| `{"taak":"bestandspas","bron":…,"afnemer":"F3"\|"F4"\|"F6"}` (optioneel `"audiospoor"`: 0 tot en met 15; de bron absoluut en onder de toegestane mappen) | `{"klaar":{"sleutel":…,"afnemer":…,"uit_cache":…,"bestandsgrootte":…,"gelezen_bytes":{…,"totaal":…},"duur_s":…}}`, of een vaste fout met code (zie Bestandspas) |
| `{"taak":"subtitle.inventory","bron":…}` of `{"taak":"subtitle.qc","bron":…,"opties":{…}}` (S-G3-05, B03-041; de bron absoluut, onder de toegestane mappen, een gewoon bestand van hooguit 8 MiB; `subtitle.inventory` kent geen opties) | `{"klaar":{…}}` met alleen aantallen en codes, nooit cuetekst; zie Ondertiteltoolkit |
| `{"taak":"subtitle.sync","bron":…,"ondertitel":…}` met optioneel `audiospoor` (0–15) en `taal` (S-G3-06, B03-042; beide paden absoluut en onder de toegestane mappen, de ondertitel SRT of ASS/SSA, geen WebVTT) | `{"klaar":{"uitkomst":…,"reden":…,"cues":…,"spoor":…,"score":…,"offset_ms":…,"factor":…,"contrast":…,"rest_ms":…,"kopie":{…},"gelezen_bytes":…,"duur_s":…}}`; zie Ondertitelsync |
| `{"taak":"kwaliteit","bron":…,"niveau":"1"\|"1.5"}` (S-G3-11, B03-051; de bron absoluut en onder de toegestane mappen) | `{"klaar":{"sleutel":…,"versie":1,"niveau":…,"vingerafdruk":{"grootte":…,"sha256":…,"gelezen":…},"probe":{…},"staart":{…},"vensters":[…],"gelezen_bytes":…,"duur_s":…}}`: alleen de ruwe feiten (ffprobe, een staartcontrole en bij niveau 1,5 drie vensters van 10 s op 10, 50 en 90 %), het oordeel staat in de plugin; vaste fouten `not_found`, `media_read_failed`, `media_changed`, `dependency_unavailable` |
| `{"taak":"meting"}` | `{"meting":{"processen":…,"threads":…,"rss_bytes":…,"cpu_s":…,"tijd_s":…,"nice":…,"ionice":…,"kernen":…}}`: het werkelijke gebruik van de dienst en al zijn toolgroepen (CPU-tijd en `tijd_s` monotoon, voor het verschil per interval) en de grenzen zoals de kernel ze aanhoudt |
| `{"taak":"gpumeting","node":"/dev/dri/renderD1xx","werkklasse":…,"streams":1…6}` (S-G2-32, B03-062; werkklassen `enc_{h264,hevc,av1}_{1080,2160}`, `tm_{vpp,ocl}_{1080,2160}`, `lp_h264`, `lp_hevc`; vaste ffmpeg-vorm uit `gpumeting.bouw_meting` met synthetische bron, geen pad en geen uitvoerbestand; hooguit 10 s per stap) | `{"klaar":{"node":…,"werkklasse":…,"streams":[{"exitcode":…,"speed":…,"fps":…,"cpu_s":…}],"gehaald":…,"duur_s":…}}` (`gehaald`: elke stream exit 0 en ≥ 1,2× realtime); tijdens een pauze `{"fout":"worker_unavailable"}` |
| `{"taak":"afbreken"}` | `{"stand":"afgebroken","groepen":…}`: de planner stopt alle toolgroepen van een taak boven de grens; de dienst blijft |
| `{"taak":"stop"}` | `{"stand":"stopt"}`; de dienst stopt zijn tools en eindigt |
| Ongeldig bericht, extra veld, onbekende taak of vorm | `{"fout":"validation_error"}` en de verbinding sluit |
| Bericht groter dan 1 MiB | `{"fout":"payload_too_large"}` en de verbinding sluit |

## Bestandspas

`jl_werker.bestandspas` (S-G1-34, ADR-0017 punt 4) maakt de audiokenmerken voor F3, F4 en F6 in één leespas: eerst een ffprobe voor de sporenlijst (index, soort, codec, taal), dan één ffmpeg die het audiospoor één keer decodeert en splitst naar een 16 kHz-pcm op `pipe:1` (de werker maakt daar zelf de spraakkaart van met webrtcvad, 30 ms per frame), chromaprint op een eigen pijp, en silencedetect, astats en ebur128 naar `-f null -`; tekstondertitels (hooguit 8) gaan als ASS naar verdere pijpen en worden cues. ffmpeg schrijft nergens anders heen; `ffsubsync --serialize-speech` blijft verboden. Het beeld is alleen een uitbreidingspunt (`opdrachten.bouw_bestandspas`).

Cacheversie 2 (S-G2-42, B03-072): chromaprint komt over de hele aflevering in drie varianten, de gewone en twee herbemonsterde afdrukken voor 25/23,976-versnelling (`asetrate` 42295 en 45982 op 44,1 kHz; `audio.chromaprint_varianten` met `factor`), en het audiospoor draagt `spoorsleutel` (`emb:{index}:{codec}:{taal}:{kanalen}:{sha256(titel)[:12]}`, gelijk aan `StreamKey.Ingebed` in de plugin; de titel zelf komt niet in de cache). Een cache van versie 1 is verouderd en wordt opnieuw gerekend. De pas neemt het eerste audiospoor; een ander spoor kiezen is nog niet gebouwd.

De audio-engine van F6 (`Modules/Segments/Audio/AudioDetectie.cs` in de plugin) lijnt per serie elke aflevering uit tegen hooguit acht partners (±4 buren, 2 over de seizoensgrens, leden van bekende families via een omgekeerde index): indexstemmen op de bovenste 20 bits per verschuiving, Hamming ≤ 8 per waarde, gaten ≤ 3, minstens 3 s; stilte stemt niet en past nooit. Gelijke fragmenten worden families (IoU ≥ 0,8) met een consensusgrens per aflevering. Intro: een familie met consistente duur (5–180 s) in minstens twee afleveringen; recap: het begin van een latere aflevering is inhoud van een eerdere; preview: de staart is inhoud van de volgende aflevering; de aftiteling (staart) wordt hier nooit gemeld. De uitkomst komt als kandidaat met bron `detected`; hoofdstuk-, hand- en bevestigde vakken gaan voor.

De featurecache staat onder `/cache/jelly-leon/bestandspas/<sha256 van het pad>.json` (map 0700, bestand 0600) met de vingerafdruk grootte, mtime (ns) en een sha256 over de eerste 4 KiB, en alleen kenmerken: geen titel, geen pad, geen gebruikersgegeven. De cache is weggooibaar: een ontbrekende, beschadigde of verouderde invoer is opnieuw rekenen. Een treffer kost alleen `stat` (0 bytes van de media). Verandert het bestand tijdens de pas, dan is het antwoord `media_changed` en komt er geen invoer. De gelezen bytes komen per tool uit `/proc/<pid>/io` (rchar) via `jl_werker/meter.py` en staan in het antwoord.

Fouten: `validation_error` (ook `reden` `uitvoer_in_mediamap` als de cache onder `/media` zou komen), `not_found`, `media_read_failed`, `media_decode_failed` (`reden`: `sporen_onleesbaar`, `decodeerfout`, `geen_audio_gedecodeerd`, `geen_voortgang` na 120 s zonder voortgang, `tool_gestopt`), `media_changed`, `storage_unavailable`, `dependency_unavailable` en `worker_unavailable` (pauze). Een mediafout draagt de `sleutel`, nooit het pad.

In de plugin vragen modules de kenmerken op bij `Core/Kenmerken/Bestandskenmerken.cs`: die leest alleen de cache en `stat` van het mediabestand, en geeft bij een ontbrekende of verouderde invoer `nog_niet_beschikbaar` en een aanvraag in de ene wachtrij van de planner (`Core/Planner/BatchWachtrij.cs`, S-G1-36), alleen voor het jobtype van een actieve module met die afnemer. De planner voert hooguit één taak tegelijk uit via `bestandspas`; alleen `media_read_failed` met `sleutel` telt voor de leesfoutonderbreker. De dienst start zelf nooit een tool; de analyzer staat procesaanroepen alleen in `Core.Werker` toe.

## Ondertiteltoolkit

`jl_werker.ondertitel` (S-G3-05, B03-041; de taalherkenning is ook het werkerdeel van B03-040 en JLT-20) leest een tekstondertitel en meldt alleen aantallen en codes. De werker schrijft niets: het origineel wordt nooit hersteld of herschreven (de sha256 is voor en na gelijk) en er is geen uitvoerbestand. Het bestand wordt zonder symbolische koppeling geopend (`O_NOFOLLOW`), moet een gewoon bestand zijn en is hooguit 8 MiB.

- **Lezen is toegeeflijk.** SRT met tekst achter de tijdregel, een ontbrekende lege regel of een kapotte teller levert de cues die er zijn; ASS en SSA lopen via `pysubs2`; WebVTT is in v1 niet ondersteund (E-002) en wordt geweigerd. Het coderingsraden gaat met `chardet` en `charset-normalizer`.
- **`subtitle.inventory`** geeft `cues`, `taal`, `zekerheid`, `nl_aandeel` en het aantal vensters. De taal wordt per venster van 10 cues bepaald met `py3langid` (met het meegeleverde model); een korte laatste groep van minder dan 5 cues telt bij het vorige venster. Een venster is NL bij een NL-kans van minstens 0,9. De plugin bewaart dit per extern spoor (tabel `tekst_taal` in `subtitles.db`) en gebruikt het voor de NL-status: een spoor met de tag `und` of een verkeerde tag maar met NL-tekst is menselijk aanwezig, en een tegenspraak tussen tag en tekst staat als `signaal` (`tekst_nl_tag_anders` of `tag_nl_tekst_anders`) voor F4.
- **`subtitle.qc`** toetst softe leesregels (instelbaar via `opties`: `max_tekens` 42, `max_regels` 2, `tps_max` 17, `min_duur_ms` 833, `max_duur_ms` 7000, `min_gat_ms` 83) met de codes `te_lang`, `te_veel_regels`, `tps`, `te_kort`, `te_lang_in_tijd`, `gat` en `overlap`, en drie harde blokkades: `structuur`, `taal` (een venster onder 90 % NL; met `verwachte_taal` een andere taal) en `tags`. Tags worden teruggebracht tot `i`, `b`, `u` en `font` met alleen een veilige `color`; andere tags en ASS-overrides verdwijnen met behoud van de tekst en losse `<`, `>` en `&` worden ontsnapt. Een cue die alleen uit opmaak bestaat, is de blokkade `tags`.
- Fouten: `validation_error` (extra veld of ongeldige optie; `max_tekens` en `max_regels` alleen als geheel getal, 1 tot 200 en 1 tot 10), `internal_error` (onverwachte fout in de taak), `not_found`, `worker_unavailable` (gepauzeerd) en een vaste code met `reden` voor een onleesbaar of te groot bestand. Het vertalen valt buiten deze stap en `TranslationEnabled` blijft uit.

De bewijsstap in de image is `python -IB -m jl_werker.ondertitelproef /media/proef` (onderdeel van `imageproef.sh`, zonder netwerk; de fixtures gaan als tar via stdin naar een tmpfs onder /media/proef, geen bind-mount): licenties van de bibliotheken, pip-check, de vaste proefbestanden, de inspuitproef en 1 MB vijandige markup en cijfers per formaat (srt, ass; ReDoS) en de weigering van WebVTT. WebVTT is in v1 niet ondersteund (E-002): een .vtt, en een .srt die met WEBVTT begint, geeft `validation_error` zonder dat de inhoud wordt gelezen. Elke regel wordt vóór de regexen en vóór pysubs2 op 2000 tekens gekapt; pysubs2 leest alleen ASS/SSA, in blokken van hooguit 20000 tekens. Bij afkappen staat `afgekapt` in het QC-antwoord. Met `JL_CORPUS` wijzend naar het mediacorpus draait de pytest-test op de echte referenties.

## Ondertitelsync

`jl_werker.ondertitelsync` (S-G3-06, B03-042, JLT-22) lijnt een extern ondertitelbestand uit op de spraak van zijn video. Het origineel en de media worden nooit beschreven: het resultaat is een nieuwe kopie in de eigen cache (`/cache/jelly-leon/sync/<sleutel van de video>/<sleutel van de ondertitel>.srt`), en alleen bij `gesynchroniseerd`. De sha256 van het origineel wordt voor en na vergeleken; verandert het tijdens de taak, dan volgt `media_changed` zonder kopie. Publiceren (de hoofdkopie in de datamap van Jelly Leon) is S-G3-08.

- **Spraakreeks.** Eén vaste spraakpas (`opdrachten.bouw_spraakpas`) decodeert per audiospoor naar 16 kHz mono s16 op een pijp; `webrtcvad` (modus 3, frames van 10 ms) maakt er een spraakreeks van 100 per seconde van. Die staat als `.npz` in `/cache/jelly-leon/speech/<sleutel>/` (naam met grootte en mtime van de video) en wordt hergebruikt: een tweede sync op dezelfde video leest 0 bytes media.
- **ffsubsync 0.5.1** (in de lock, `--no-deps`) draait altijd op die `.npz` (dus met de spraakreeks van `--vad webrtc`), nooit op het mediabestand en nooit met `--serialize-speech` of `--make-test-case`. Toegestaan zijn alleen `--max-offset-seconds 60` en `--no-fix-framerate`; een andere framerate dan 1,0 telt alleen als de score minstens 1,2 × die zonder framerate is.
- **Toetsen vóór de start:** geen spoor zonder spraak (taal `zxx` of een titel met M&E, music & effects, commentaar; het gevraagde `audiospoor` ook niet), minstens 20 cues en 60 s spraak, en een spoor met minder dan 30 % van de meeste spraak valt af. WebVTT geeft `validation_error` (E-002).
- **Toetsen na afloop:** score ≤ 0 is `niet_te_synchroniseren`; een verschuiving boven 60 s is `andere_versie`; het contrast (spraakaandeel binnen de cues min erbuiten) moet minstens 0,15 zijn, anders `geen_dialoog_bij_cues` (een M&E-spoor scoort bij ffsubsync soms hoger dan de dialoog); per venster van 5 min (minstens 5 cues) wordt de rest opnieuw gezocht en telt ruw mee: elk venster binnen 300 ms is nodig voor een kopie; zonder toetsbaar venster `te_beoordelen`/`geen_venster`, overal dezelfde rest boven 300 ms `te_beoordelen`/`rest_te_groot`, één sprong `te_beoordelen`/`vermoedelijke_knip`, meer afwijking `andere_versie`; `rest_ms` is de grootste ruwe rest; dialoogsporen die meer dan 100 ms van elkaar afwijken zijn `te_beoordelen`/`kruiscontrole`.
- **Uitkomsten:** `gesynchroniseerd` (met `kopie`: sleutel, sha256, bytes), `niet_te_synchroniseren`, `geweigerd`, `andere_versie`, `te_beoordelen`, altijd met een vaste `reden`. De plugin bewaart ze per extern spoor (tabel `sync` in `subtitles.db`) en toont ze op `GET /media/v1/subtitles/items/{itemId}` als `sync_verdict` (`geaccepteerd`, `niet_te_synchroniseren`, `vermoedelijke_knip`, `andere_versie`; zonder meting `niet_gemeten`) en `sync_residual_ms`. Let op: `sync_verdict` `geaccepteerd` betekent tot S-G3-08 alleen "kopie in de cache van de werker"; er is dan nog niets gepubliceerd of aan Jellyfin getoond. Publicatie van die kopie (de hoofdkopie in de datamap van Jelly Leon) volgt pas in S-G3-08; het contract verandert daarvoor niet.

De plugin plant `subtitle.sync` voor elk extern tekstbestand met een video ernaast (zelfde map, de naam begint met de videonaam plus een punt). De imageproef (`ondertitelproef`) synchroniseert een synthetische toonreeks met een 2,5 s te late ondertitel en toetst de weigeringen en de vijandige 1 MB-vormen. De meting op de bevroren testset is `tools/jelly-leon/e2e/sync_meting.py` (alleen lokaal; de testset komt nooit in de repo of de image).

## Beeldpas

`jl_werker.beeldpas` (S-G2-44, B03-073, BOUWPLAN F6.3.3 stap 4 en F6.3.5) is de socket-taak `{"taak":"beeldpas","bron":…,"van_s":…}`: precies die drie velden, `van_s` een getal in [0, 10⁶). De plugin rekent het staartbegin uit (laatste min(15 %, 12 min) van een aflevering, de laatste 15 min van een film). In één taak volgen drie stappen; alleen de staart en kleine vensters worden gedecodeerd:

1. **4a**: de staart vanaf `van_s`, alleen sleutelbeelden (`-skip_frame nokey`), 1 beeld per seconde, 64×36 rgb24 plus een tekstmasker van 256×144 op `pipe:1`;
2. **4b**: 2 beelden per seconde in elk vak van ±15 s rond een aftitelingbeeld uit 4a (hooguit 16 vakken). Per beeld: luminantie, verzadiging, egaalheid, tekstdeel, een 64-bit dHash en drie regelmaten van het tekstmasker. De spec noemt een 32×32-hash; het verschil is gedocumenteerd: dHash 9×8 op het 64×36-beeld;
3. **4c**: scdet op volle fps (drempel 10, echte tijden met `-copyts`, metadata als tekst naar stdout) alleen ±3 s rond elke grens van een aftitelingblok.

Decode gebeurt alleen op de CPU (BG-35: hardware-decode pas op de UHD 770 na D08; geen `-hwaccel`). De beeldklasse per beeld is A, T, Z of I (vaste grenzen in `beeldpas.py`, vóór elke meting op de ontwikkelset vastgelegd):
- A: een egale kaart met tekst, dus tekst op zwart of op een egale kaart met lage verzadiging;
- T (sinds cacheversie 2, [ADR-0022](../../docs/adr/ADR-0022-b03-post-credit-bescherming.md)): tekst over beeld. Het tekstmasker is het grijsbeeld van 256×144 min een opening (2× erosie, 2× dilatatie), zodat alleen dunne heldere lijnen overblijven. Een beeld dat anders I is, wordt T bij minstens 8 smalle tekstregels (hoogstens 6 rijen, met een bijna lege rij erboven en eronder) bij drempel 24, minstens 10 bij drempel 40, en minstens de helft van het masker in die regels;
- Z: zwart, of een lege kaart;
- I: overig. Een split screen (aftiteling naast beeld) blijft I.

Wat een blok betekent, beslist de plugin (`Modules/Segments/Beeld/Aftiteling.cs`):
- per aftitelingblok één Outro; een blok bestaat uit A- en T-beelden met zwart tot 2,5 s ertussen; overig beeld hoort er alleen bij tot 2,0 s tussen twee T-beelden;
- elk niet-zwart beeld na een Outro, en elk niet bemonsterd stuk na een Outro, is beschermd;
- de Outro eindigt minstens `PostCreditGuardSeconds` (2,0 s) vóór zulk beeld;
- staat er tot het einde alleen zwart, dan loopt de Outro tot het einde min `OutroEofGuardSeconds` (1,0 s).

De cache ligt onder `/cache/jelly-leon/beeldpas/<sha256 van het pad>.json`, met dezelfde vingerafdruk en dezelfde rechten als de bestandspas (cacheversie 2; een cache van versie 1 telt niet). Een treffer voor hetzelfde `van_s` leest 0 bytes van de media. Een ander staartbegin rekent opnieuw. De planner kent hiervoor het jobtype `segments.window_video` (zwaar, afnemer F6). Afwijking van F6.3.5: de taaktypen `segments.tail_keyframes` en `segments.window_video` zijn samen één werkertaak, met één cache-invoer per item en niet per stap.

De meting `tools/jelly-leon/e2e/bestandspas_meting.py` (opties in `--help`) laat F3, F4 en F6 elk bestand van een corpus opvragen en toetst de gelezen bytes tegen 1,1 × de grootte, met de negatieve proeven en de sha256 van het corpus voor en na. Lokaal achter het stackslot: `flock .lokaal/stack.lock nice -n 10 python3 tools/jelly-leon/e2e/bestandspas_meting.py --image IMAGE --corpus TESTSET --werkmap MAP --rapport RAPPORT`; in CI met `--synthetisch`.

De herhaalproef `tools/jelly-leon/e2e/werker_herhaal.py` (opties in `--help`) stopt de dienst herhaald hard terwijl een tool loopt en meet de hersteltijd, wezen en zombies.

`bash tools/analysewerker/imageproef.sh IMAGE RAPPORTMAP` draait de rookproef vanaf de reporoot en haalt de volledige SBOM, de werker-SBOM en de licentie-inventaris uit diezelfde image. Voor het bouwdoel `werkerproef` op een kandidaat-upstreamdigest komt `--alleen-werker` achter de rapportmap. De productiebouw heeft een negatieve proef met één verwijderde hash en vergelijkt de imagegroottes in bytes. De voorgestelde grens staat in [ADR-0017](../../docs/adr/ADR-0017-b03-analysewerker-en-bestandspas.md).
