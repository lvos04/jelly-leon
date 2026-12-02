# S-G3-13: kwaliteitscontrole niveau 3 (B03-054): testrapport

- **Datum:** 2026-12-02
- **Validatie:** Sim-getest. De metingen komen uit de echte werker (`jl_werker` uit deze repo, alleen-lezen gekoppeld) in het
  jelly-leon-image (`--network none`, uid 568, corpus alleen-lezen) en uit dezelfde Detectie als de plugin. Plugintests als uid 568
  met de eigenaarfixture. Geen echte NAS, geen Emby, geen accounts.
- **Er was geen DOSSIER, verkenning of ontwerpnotitie;** de uitvoerder heeft de code zelf verkend (graphify, gericht lezen).
- **Deel van:** WP B03-054; JLT-32 (taaltags, het STT-deel volgt in P5), JLT-33.

## Wat is gebouwd

| Onderdeel | Waar |
|---|---|
| Werker: `tekens` in `subtitle.inventory`; `subtitle.inventory` met `ingebed:true` leest de ingebedde tekstsporen uit de cache van de bestandspas | `tools/analysewerker/jl_werker/ondertitel.py`, `bewaking.py` |
| Subtitles: kolommen `tekens`, `factor`, `contrast` (migratie, alleen toevoegend), opslag per spoorsleutel | `Modules/Subtitles/SubtitlesModule.cs`, `OndertitelInventaris.cs` |
| Kwaliteitsbron met de ondertitelsporen | `Core/Media/KwaliteitBron.cs` |
| Beslisregels niveau 3 (zuivere functie) | `Modules/Quality/Detectie.Niveau3.cs` |
| Dienst: toolkit aanvragen via de ene wachtrij en planner (`quality.dialogue_contrast` is een lichte planner-poort), wachten op de metingen, toolkit weg is `toolkit_unavailable` | `Modules/Quality/QualityDienst.cs`, `QualityModule*.cs` |

Regels: `subtitle_language_mismatch` (middel) alleen bij minstens 100 tekens en zekerheid 0,9, forced uitgesloten, codes genormaliseerd;
offset >= 0,5 s of factor buiten 1+-0,005 middel; 0,25 tot 0,5 s aanwijzing; > 30 s `subtitle_wrong_version` aanwijzing; een
twijfelmeting (`te_beoordelen`) is nooit hoger dan aanwijzing. Onbekend met reden: audiotaal `stt_disabled`, beeldondertitels `image_subtitle`,
WebVTT `webvtt_not_supported`, toolkit weg `toolkit_unavailable`. Dialoogcontrast is alleen een aanwijzing.

## Wat is getoetst

`Niveau3Tests.cs` (`DetectieNiveau3Tests` en `Niveau3DienstTests`): mismatch, offsetgrenzen, factor, korte tekst (geen taaluitspraak),
Engelse audio met tag nld (onbekend `stt_disabled`, geen bevinding), toolkit uit (geen crash), WebVTT, beeld, forced, taalcodes.
`test_ondertitel_niveau3.py` (werker, 6 tests; 3 daarvan slaan over zonder `py3langid`, dus buiten de werker-runtime draaien er 3).
Ronde 2 voegt toe: taalcodes via de ISO 639-2-tabel van Jellyfin (`vie`/`vi`, onherleidbare tag geeft geen uitspraak), een tekstspoor zonder
meting is `not_checkable` met `subtitle_not_measured`, de wachttijd begint bij de eerste echte stap (item buiten de eerste 200), en
`toolkit_unavailable` telt niet als gedekt (het item wordt opnieuw aangevraagd).
Uitvoer: hele pluginsuite (uid 568) "Passed!  - Failed:     0, Passed:  1176, Skipped:     0, Total:  1176"; Quality-filter 148 bij de eerste commit;
werkersuite 240 passed, 26 skipped; log `.lokaal/ketens/S-G3-13/meting/plugin-volledig-r2.log`.

## Meting op het corpus (smoke, geen recall-gate: n=1 per klasse)

| Geval | Uitkomst |
|---|---|
| `tos-120s-verkeerde-taaltags.mkv`, ingebed spoor | tag eng, tekst nl, 164 tekens, zekerheid 1,0: `subtitle_language_mismatch` |
| ToS multi-audio, nld- en eng-spoor | tags kloppen met de tekst (nl 0,9997; en 0,9948): geen bevinding |
| Pioneer One REDUX, +2500 en -1200 ms (en origineel) | restfout mediaan 40 ms, p95 40 ms (3 gevallen, 1530 cues; eis 100/250 ms) |
| Drift-bestand `TOS-nl.drift-25-naar-23.976.srt` | factor 0,959, offset 60 ms; uitkomst `te_beoordelen` (`vermoedelijke_knip`): aanwijzing `meting_onzeker`, geen middel |
| REFIX en VODO.C bij E01, vier cues, M&E-spoor | negatief zoals in S-G3-06 (geen kopie) |
| Sintel | `geen_dialoog_bij_cues` (niet gepubliceerd, zoals in S-G3-06) |

Bewijsbestanden: `.lokaal/ketens/S-G3-13/meting/`. `sync-meting.json` is een nieuwe run van `sync_meting.py` met het image en de bevroren
testset van S-G3-06 (zelfde uitkomst als de S-G3-06-meting); `n3-meting.json` is de inventaris-, pas- en driftmeting hierboven.
De corpusgevallen zijn een eenmalige smoke-meting; een geautomatiseerde corpustest aan de poort is VERSIE 2, net als de drift die via het dekkingsgat een aanwijzing wordt.

## Niet gedaan of niet gemeten

- Geen recall per klasse met Wilson-interval: te weinig gevallen (n=1), dus smoke-gate.
- Het dekkingsgat `ondertitelsync.py:231` (knip in vensters met minder dan 5 cues) is relevant: het drift-bestand komt daardoor als
  `te_beoordelen` terug en wordt een aanwijzing.
- Niveau 3 vraagt `subtitle.sync` aan. Een kopie in de cache van de werker is geen gecorrigeerde kopie volgens BG-25: ze wordt niet gepubliceerd en niets komt naast het medium.
- Verificatierun (S-G3-14), BG-25 (gecorrigeerde kopie) en WebVTT zijn niet gebouwd. Ingebedde ondertitels krijgen alleen de taalcontrole, geen sync.
- Niet getoetst op de echte NAS.
