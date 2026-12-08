# Compatibiliteitsmatrix server ↔ clients (B03-001)

Server: Jelly Leon `12.4.0-jl.0` (technische identiteit Jellyfin Server 12.4.0) sinds P4-0 (2026-11-10); §1–§2 zijn de
P0-peiling op 10.11.11, §3 de voormeting tegen stock 12.4, §4 de rooktest tegen de jelly-leon-image 12.4.

**Legenda validatie:** `Sim-getest` = protocol nagebootst door `tools/jelly-leon/e2e/stock_client_smoke.py` tegen een
echte server-build (geen echt apparaat) · `NIET GEVALIDEERD (hardware)` = nog niet op een echt apparaat getest ·
`unknown` = nog niet bekend welk apparaat/welke versie in huis gebruikt wordt (D15).

## 1. Protocol (Sim-getest, lokaal 2026-11-09)

Dezelfde 17 stappen zijn geslaagd tegen (a) de fork-build op de officiële runtime, (b) de **stock** image
`jellyfin/jellyfin:10.11.11` en (c) de fork-build via de Jelly Leon-entrypoint als 568 zonder capabilities
(`test-evidence/p0-stock-client-smoke-{fork,stock,entrypoint}.json`). Geen verschil tussen fork en stock.

| Clientgedrag | Nagebootst als | Resultaat |
|---|---|---|
| Server herkennen (`/System/Info/Public`: ProductName, Version) | alle clients | Sim-getest ✔ (`Jellyfin Server`, `10.11.11`) |
| Eerste-startwizard | Jellyfin Web | Sim-getest ✔ |
| Inloggen met `Authorization: MediaBrowser Client=…, Device=…, DeviceId=…, Version=…` | Jellyfin Web, Jellyfin Android | Sim-getest ✔ |
| Inloggen met oude `X-Emby-Authorization` + `X-Emby-Token` | Kodi-achtige clients | Sim-getest ✔ |
| Fout wachtwoord / geen token → 401 | alle | Sim-getest ✔ |
| Bibliotheek scannen, item vinden | Jellyfin Web | Sim-getest ✔ (muziek, zelfgemaakte WAV) |
| Statisch streamen (byte-gelijk) en seek via `Range` → 206 | Jellyfin Android | Sim-getest ✔ |
| Sessies/apparaten zichtbaar | Jellyfin Web | Sim-getest ✔ |
| Jelly Leon-route `/media/v1/version` (met/zonder token) | Hub | Sim-getest ✔ (`compatibel` / 401) |
| Hub-adapter v1 (contract 1.2 §2.3, ADR-0012): eigen **niet-admin**-gebruiker leest `/media/v1/version`, krijgt 403 op `/Auth/Keys`; Hub-JWT (`Bearer` of als token) → 401 | Hub (nagebootst) | Sim-getest ✔ (reviewer-QA contract 1.2; echte Hub NIET GEVALIDEERD) |
| Waarneming: streamen zonder token | — | HTTP 200 = upstream-gedrag, risico (ADR-0009) |

Niet in de simulatie: transcoderen/HLS (geen echte video, geen GPU), ondertitels, live-tv, SyncPlay, casten, offline
downloads, DV/HDR. Die volgen in B03-003/004/005/011/012.

## 2. Clients (echte apparaten)

| Client (upstream-app) | Platform | Verwachte compatibiliteit (zelfde protocol als stock 10.11.11) | Validatie |
|---|---|---|---|
| Jellyfin Web (`jelly-leon-web`, fork van jellyfin-web 10.11.11) | browser desktop/mobiel | volledig | NIET GEVALIDEERD (hardware) |
| Jellyfin Android | Android-telefoon | volledig | NIET GEVALIDEERD (hardware) |
| Jellyfin Android TV | Android TV / Google TV | volledig | NIET GEVALIDEERD (hardware) |
| Swiftfin (`jelly-leon-clients/swiftfin`) | iOS / tvOS | volledig | NIET GEVALIDEERD (Mac/Xcode) |
| Jellyfin Desktop (`jelly-leon-clients/desktop`) | Windows/macOS/Linux | volledig | NIET GEVALIDEERD (hardware) |
| Kodi + Jellyfin-add-on | Kodi | volledig (oude headers Sim-getest) | NIET GEVALIDEERD (hardware) |
| Smart-tv-app (Samsung/LG) / tv-browser | tv | afhankelijk van het model | unknown (D15) |
| Chromecast / AirPlay | cast | afhankelijk van de client | unknown (D15) |

**Upgrade 12.x (besluit gebruiker, ADR-0011):** vóór P4 gaat de server naar de nieuwste stabiele Jellyfin 12.x. Deze
matrix wordt dan volledig opnieuw doorlopen. Swiftfin blijft op **1.6.1**. Jellyfin Android en Android TV zijn met
server 12.4 alleen in de emulator gemeten (**Sim-getest**, §4); op echte apparaten blijven ze NIET GEVALIDEERD
(hardware). Of Swiftfin 1.6.1 met 12.4 werkt, is alleen aan de serverkant van het protocol gemeten; de app blijft
NIET GEVALIDEERD (Mac/Xcode).

**Regel:** een client gaat pas op "getest" na een echte sessie (inloggen, afspelen, ondertitel, hervatten) op het
apparaat dat in huis gebruikt wordt, met app-versie, datum en bewijs. Geen aanname dat elk tv-platform werkt (B03 §5).

## 3. Clientmatrix-rooktest tegen stock 12.4 (B03-016, golf 0, Sim-getest)

Gemeten op 2026-11-10 tegen stock `jellyfin/jellyfin:12.4` op digest (emulators en browsers, geen echte apparaten):
Chromium 153, Firefox 155 en WebKit 26.6 (Playwright 1.63), webOS/Tizen via UA-simulatie, stock-web via `--webdir`, een
gesimuleerde derden-client met legacy-headers, jellyfin-android 2.7.3 op een telefoon- en tablet-AVD (API 35) en
jellyfin-androidtv 0.19.10 op Android TV API 34 (x86) en API 36 (x86_64) spelen `hero.mp4` af (**Sim-getest**). Met 12.4
geven `X-Emby-Token`, `X-MediaBrowser-Token`, `X-Emby-Authorization` en `?api_key=` een 401 op API-routes (alleen
`Authorization: MediaBrowser Token=…` en `?ApiKey=` werken); dat raakt derden-apps zoals Kodi-add-ons → besluit BG-01.
Details en bewijs: `BOUWVERIFICATIE_B03-016.md` §2 en `test-evidence/b03-016-clientmatrix-rooktest.json`. De apps op echte
apparaten blijven **NIET GEVALIDEERD (hardware)**; Swiftfin **NIET GEVALIDEERD (Mac/Xcode)**.

## 4. Rooktest tegen de jelly-leon-image 12.4 (P4-0, B03-019, JLT-63 rooktestdeel; Sim-getest)

Gemeten op 2026-11-10 tegen de lokaal gebouwde jelly-leon-image `12.4.0-jl.0` (image-ID `sha256:53a03a44…50ed`, commit
`7dc66d364`, echte jelly-leon-web-build `5ced8a246`; alleen de bestaande plugin, nog geen modules) met
`python -m b03h clientmatrix --onderdelen web,ua,legacy,webdir --image jelly-leon:p40`
(`test-evidence/p40/clientmatrix-rooktest-jelly-leon-12.4.json`):

| Client / rol | Uitkomst |
|---|---|
| Jelly Leon-webclient (ingebouwd) in Chromium 153, Firefox 155, WebKit 26.6 (Playwright 1.63, headless) | hero.mp4 speelt (orakel geslaagd; eerste frame 0,5–0,9 s) — Sim-getest |
| webOS en Tizen via UA-simulatie (profielcode van de Jelly Leon-webclient) | speelt — Sim-getest (geen echte decoder) |
| Stock-web uit de stock-image tegen de Jelly Leon-server (over `/jellyfin/jellyfin-web` gekoppeld; de image weigert `--webdir`) | speelt — Sim-getest |
| Derden-client met legacy-headers (gesimuleerd) | `X-Emby-Token`, `X-MediaBrowser-Token`, `X-Emby-Authorization` en `api_key` geweigerd op de beproefde API-routes. Statische stream speelt (UG-GEM-1/2, BG-01) |
| PlaybackInfo (3 apparaatprofielen) | byte-gelijk aan stock 12.4 op dezelfde datamap, Direct Play én transcode (`test-evidence/p40/compat-api.json`) |

### Serverrooktests op 2026-11-18

De bewaarde Jelly Leon-image van bronrevisie `48293b48a` en de gepinde stock-image van 12.4 gaven dezelfde uitkomst
bij acht runtimetests. De API-proef vergeleek 18 antwoorden met 0 verschillen. OpenAPI bevatte alleen nieuwe paden
onder `/media/v1` en `/connector/v1` en bijbehorende schema's. [Runtimerapporten en API-proef](test-evidence/2026-11-18-s-p40-40/)

Het synthetische browsercorpus gaf op beide servers dezelfde uitkomst. Firefox, WebKit en de webOS- en Tizen-UA's
doorstonden de rooktest. Chromium toonde op beide servers beeld zonder gemeten audiodecodering, ook met stock-web.
De gesimuleerde derden-client kreeg in beide runs HTTP 401 met de oude koppen en `?api_key=`, HTTP 200 met moderne
authenticatie en met `?ApiKey=`, en HTTP 206 bij een statische stream zonder token. [Stockbrowserproef](test-evidence/2026-11-18-s-p40-40/clientmatrix-synthetisch-stock.json) · [Jelly Leon-browserproef](test-evidence/2026-11-18-s-p40-40/clientmatrix-synthetisch-jelly-leon.json)

### Desktoprooktest in het serverharnas op 27 november 2026

**Sim-getest.** Desktop 2.0.0 uit S-P40-72 laadde onder Xvfb de webclient van de Jelly Leon-image van bronrevisie
`48293b48a`. De testkijker logde in en speelde `hero.mp4` via Direct Play. Na **Hervatten** kwamen de eerste
sessiepositie en de voortgangsmelding overeen met het opgeslagen punt van 17,934 s. Er kwam geen nulmelding.
Na stoppen stond 20,645 s opgeslagen. Tijdens deze proef registreerde CDP geen `ChunkLoadError`.
[Desktopbewijs van het serverharnas](test-evidence/b03-016-desktop-spike.json)

### Clientmetingen uit jelly-leon-clients

De clients-repo mat server 12.4 uit jelly-leon `e294f84` en jelly-leon-web `5ced8a2` met stock 12.4 op digest als
controlegroep voor de vergelijkingen hieronder. Herkomst: [EVIDENCE.json, B03-003][clientbewijs] en
[BOUWVERIFICATIE_P4-0.md, §2–§4, §8 en §9.1][clientverslag].

| Datum | Client / rol | Uitkomst uit de clients-repo |
|---|---|---|
| 2026-11-10 | Android-telefoon API 35, officiële app en fork-app | Sim-getest tegen beide servers. Inloggen, bladeren, hervatten rond 300 s, bewaard hervatpunt, Direct Play, transcode en NL-ondertitels gemeten. Ondertitels op afstand wisselen mislukte in het native pad op beide servers. [Fork-app][android] · [officiële app][officieel] |
| 2026-11-10 | Android TV API 34 en 36 | Fork-app op beide emulators Sim-getest op Jelly Leon. Vergelijking op API 34 met stock gaf dezelfde uitkomsten voor de fork-app. Bij de officiële app op API 34 sprong het beeld één keer kort naar het begin op Jelly Leon. De expliciete hervatproef kwam daarna op beide servers op 6/6. [Fork-app][android] · [officiële app en hervatproef][clientverslag] |
| 2026-11-10 | Android-tablet API 35, fork-app | Sim-mislukt. Bij 4 GiB traden OOM-kills op. Bij 5 GiB verliep één van drie pogingen volledig. [Tabletproeven][clientverslag] |
| 2026-11-10 | Desktop 2.0.0 onder Xvfb | Sim-getest. Inloggen, bladeren, hervatten rond 300 s, Direct Play, transcode en ondertitels leverden dezelfde uitkomsten op beide servers. [Desktopbewijs][desktop] |
| 2026-11-10 | Swiftfin 1.6.1, serverprotocol | Moderne MediaBrowser-kop, WebSocket, statische stream en transcode-URL gaven dezelfde uitkomsten op beide servers. De client blijft **NIET GEVALIDEERD (Mac/Xcode)**. [Protocolbewijs][swiftfin] |
| 2026-11-17 | Fork-telefoon en desktop onder Xvfb, afgeschermd testnetwerk | Rooktests herhaald op dezelfde serverbron. De gemeten speluitkomsten kwamen per client overeen met stock. [Telefoonbewijs][telefoon-herhaling] · [desktopbewijs][desktop-herhaling] |

#### Metingen van 29 november 2026 (S-P40-70, overgenomen in S-P40-92)

Alleen een verwijzing, geen eigen meting in deze repo. Bron: jelly-leon-clients commit `96295955` (op origin, branch
`ccr-c133d7a0-kuz1cv`, Forgejo-CI-run 61 success), `docs/platform-v2/BOUWVERIFICATIE_P4-0.md` §10 en de genoemde
bestanden onder `docs/platform-v2/test-evidence/` in die repo. Server: `jelly-leon:lokaal-86c608a65` (12.4.0-jl.2,
jelly-leon `86c608a6518a`), lokaal gebouwd; stock 12.4 op digest.

| Datum | Client / rol | Uitkomst uit de clients-repo |
|---|---|---|
| 2026-11-29 | Android-tablet API 35, fork-app | **Sim-mislukt.** Met de harde grens van 4 GiB in 10 runs nooit volledig: 9 OOM-kills van de emulator bij het afspelen en 1 segfault. Met de eigen grens van 5,5 GiB (besluit regisseur) en `-gpu guest`: 8 van 10 runs geslaagd, 2 keer een segfault van de emulator (37.2.13) bij het bladeren naar de seriepagina, geen OOM-kill. De drempel van 9 van 10 is niet gehaald. Besluit regisseur: tablet-compatibiliteit is VERSIE 2 (andere emulatorversie of API 34-image); telefoon en tv tellen voor P4-0. `p4-0-s-p40-70-tablet-4gib.json`, `p4-0-s-p40-70-tablet-proeven.json`, `p4-0-s-p40-70-tablet-5-5gib-reeks.json` |
| 2026-11-29 | Android TV, officiële app, hervatproef n = 5 per server | Jelly Leon 5/5 en stock 5/5, geschat startpunt 299,99 s, geen OOM-kill, afscherming aangetoond: **Sim-geslaagd**. `p4-0-s-p40-70-hervatproef-tv-officieel.json` |
| 2026-11-29 | Telefoon en tv, fork-app, na de upgrade 10.11.11 → 12.4.0-jl.2 (JLT-60) | 0 verschillen per veld in de kijkgegevens; daarna alle stappen (inloggen, hervatten op 300 s, Direct Play, transcode, ondertitels) **Sim-geslaagd** binnen 4 GiB. `p4-0-s-p40-70-android-na-upgrade.json` |
| 2026-11-29 | Telefoon, fork-app en officiële app, na de overname uit Emby (JLT-70) | Alle 5 overgenomen gebruikers via de API tick-exact; een gewone gebruiker hervat in de app: fork −0,01 s, officieel −0,85 s (marge ± 10 s): **Sim-geslaagd**. `p4-0-s-p40-70-jlt70-overname.json` |

SyncPlay, skipknoppen, downloaden, de MediaGuard-afspeeltest en de combinatie met alle modules aan blijven open voor
JLT-63. NIET GEVALIDEERD (hardware): echte tv's, telefoons en tablets. Safari op Mac blijft buiten het Linux-WebKit-bewijs.

[clientbewijs]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/EVIDENCE.json
[clientverslag]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/BOUWVERIFICATIE_P4-0.md
[android]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-jc3-android-emulator.json
[officieel]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-jc3-android-officieel.json
[desktop]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-jc3-desktop.json
[swiftfin]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-jc3-swiftfin-protocol.json
[telefoon-herhaling]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-s-p40-72-herstel-android-telefoon.json
[desktop-herhaling]: https://github.com/lvos04/jelly-leon-clients/blob/91f9d41cd10542edfb4a4976dffa9d71609e821f/docs/platform-v2/test-evidence/p4-0-s-p40-72-herstel-desktop.json

## 5. Eindimage van S-P6-30 en stock 12.4 (S-P6-31, JLT-63)

Proef van 28 november 2026. De eindimage `jelly-leon:p6` bevat servercommit `5d8784c635ea` en webcommit `5ced8a24601e`. De stockreferentie is gepind op `sha256:fea863d0cd9e…`. Het meetbestand bevat de volledige imageverwijzingen en de begin- en eindtijd van elke afgeronde matrixrun.

| Client en proefvorm | Stock 12.4 (pogingen) | Eindimage (pogingen) |
|---|---|---|
| Chromium, echte headless browser | speelt (1) | speelt (1) |
| Firefox, echte headless browser | speelt (1) | speelt (1) |
| WebKit, echte headless Linux-browser | afspeelcriterium niet gehaald (1) | afspeelcriterium niet gehaald (1) |
| webOS, nagebootst profiel in Chromium | speelt (1) | speelt (1) |
| Tizen, nagebootst profiel in Chromium | speelt (1) | speelt (1) |
| Stock-web uit de stock-image, echte Chromium-browser | speelt (1) | speelt (1) |
| Derden-client, nagebootste HTTP-verzoeken | HTTP-matrix conform stockgedrag (1) | HTTP-matrix conform stockgedrag (1) |
| Officiële Android-app, telefoonemulator | KVM ontbreekt (0) | KVM ontbreekt (0) |
| Officiële Android-app, tabletemulator | KVM ontbreekt (0) | KVM ontbreekt (0) |
| Officiële Android TV-app, emulator API 34 | KVM ontbreekt (0) | KVM ontbreekt (0) |
| Officiële Android TV-app, emulator API 36 | KVM ontbreekt (0) | KVM ontbreekt (0) |

Op 2026-11-28 (UTC) waren 0 regressies meetbaar en bleven 4 van de 11 rollen onbeslist. Op beide P6-proefservers stonden devices en quality aan.
In een kopie van het eindimagerapport werd voor web-chromium de gemeten afspeeluitkomst op onwaar gezet. De vergelijking wees die toegevoegde regressie aan met exitcode 1.
De eerste stockrun begon vóór UTC-middernacht en is op de meetdag herhaald.
Op P6 zijn de drie browserrollen tweemaal beproefd, telkens één poging per rol. De tabel geeft de gekozen tweede webmeting. In de eerste sessie speelden Chromium en Firefox en overschreed WebKit de tijdgrens. Beide sessies staan in het meetbestand.

Bij de twee tv-profielen meet het harnas Chromium met een andere user-agent. De legacy-rij toetst zeven aanmeldvormen op drie routes. S-P6-33 mat het MediaGuard-tv-profiel op stock Jellyfin (A7, 4/4). De stockreferentierun stopte bij B7. Daardoor ontbreekt de A7-meting op de eindimage. Zie het contractrapport in media-guard-ultimate, revisie `9ec60573ba0b`.

NIET GEVALIDEERD (hardware) voor echte tv’s, telefoons, tablets en streamingboxen (N-P6-09). NIET GEVALIDEERD (Mac/Xcode) voor Swiftfin en Safari. Desktop, SyncPlay, skipknoppen en downloaden hebben geen nieuwe eindimagemeting in deze rooktest. [Meetbestand van S-P6-31](test-evidence/s-p6-31-compatibiliteit.json)

## 6. Streamroutes zonder inlog: proxymeting per client (S-G3-09, B03-010, JLT-63 meetdeel)

Meting van 1 december 2026 tegen de lokale Jelly Leon-image `jelly-leon:lokaal-2efe3214f` (image-ID `sha256:bb9b6ff62532…`)
met `PYTHONPATH=tools/b03-harnas python -m b03h clientmatrix --onderdelen web,legacy,telefoon,tv --logproxy`. Een loggende
proxy op 127.0.0.1 legt per verzoek alleen methode, pad, routeklasse en aanmeldvorm vast, geen tokens of waarden. Geldig
in 12.4 zijn alleen `Authorization: MediaBrowser … Token=` en `?ApiKey=`.

| Client | Afspelen | Doelroutes (video, audio, ondertitel) zonder geldige aanmelding |
|---|---|---|
| Jelly Leon-webclient in Chromium, Firefox en WebKit (headless) | speelt (Sim-getest) | geen; videostream alleen met `?ApiKey=` |
| officiële jellyfin-android 2.7.3, telefoonemulator API 35 | speelt binnen 4 GiB (Sim-getest) | geen; videostream alleen met kop en token |
| officiële jellyfin-androidtv 0.19.10, tv-emulator API 34 | NIET GEVALIDEERD: tv niet in de emulator te meten | – |
| nagebootste derden-client (legacy-koppen) | statische stream speelt | ja, de 5 bewuste proefvormen `X-Emby-Token`, `X-MediaBrowser-Token`, `X-Emby-Authorization`, `?api_key=` en zonder aanmelding |

Met het spike-filter aan geeft de server 401 op deze routes zonder geldige aanmelding (ook met een oude kop); met
`Authorization: MediaBrowser … Token=` of `?ApiKey=` blijft het
antwoord bytegelijk aan stock. Besluit en verwachting per client: [ADR-0042](../adr/ADR-0042-b03-010-streamroutes-zonder-inlog-meting-en-spike.md).
Meetbestand: [s-g3-09-clientmatrix-logproxy.json](test-evidence/s-g3-09-clientmatrix-logproxy.json). NIET GEVALIDEERD
(hardware): echte apparaten, cast-ontvangers en DLNA-spelers.

## 7. Clienttest met het streaminlogfilter aan (S-G3-10, B03-010, JLT-63)

Meting van 3 december 2026 tegen de lokale bouw `jelly-leon:s-g3-10` (kandidaatbouw met de clienttestpoort open) met
`JELLYLEON_STREAMINLOG=1`. Samenvatting: [s-g3-10-clienttest.json](test-evidence/s-g3-10-clienttest.json).

| Client | Met het filter aan |
|---|---|
| Jelly Leon-webclient in Chromium, Firefox en WebKit (headless) | speelt af (Sim-getest); geen doelroute zonder geldige aanmelding |
| officiële jellyfin-android, telefoonemulator | speelt af binnen 4 GiB (Sim-getest) |
| officiële jellyfin-androidtv, tv-emulator (`hervatproef --bediend officieel -n 3`) | breekt: 0/3 (stock 3/3); speelt, maar springt na ongeveer 3 s terug naar het hervatpunt |
| Jelly Leon-build van de tv-app (`hervatproef --bediend fork -n 3`) | breekt: 0/3 met het filter aan, 3/3 met het filter uit (stock telkens 3/3) |
| nagebootste derden-client (legacy-koppen) | oude vormen en zonder aanmelding 401 op de statische stream, zoals ADR-0042 verwacht; kop en `?ApiKey=` spelen |

Wijziging uit: Android TV-app breekt. `StreamInlog.ClienttestInOrde` staat op `false`, dus het filter blijft uit, ook met
de schakelaar aan. Meetbestanden: `s-g3-10-clientmatrix-filter-aan.json`, `s-g3-10-hervatproef-tv-filter-aan.json`,
`s-g3-10-hervatproef-tv-filter-uit.json` en `s-g3-10-hervatproef-tv-officieel-filter-aan.json`. NIET GEVALIDEERD
(hardware): echte apparaten, cast-ontvangers en DLNA-spelers.

## 8. Gesynchroniseerde kopie als gemarkeerd spoor: standaardkeuze per clientrol (S-G4-13, B03-049 P4-deel, JLT-25 serverdeel)

Meting tegen stock 12.4 met de publicatie nagebootst (bestand `<video>.Gesynchroniseerd.nl.srt` in de interne metadatamap, refresh
in `ValidationOnly`; de plugin zelf draait er niet). Bewijs: [s-g4-13-ondertitelspoor.json](test-evidence/s-g4-13-ondertitelspoor.json),
negatieve proef [s-g4-13-ondertitelspoor-negatief.json](test-evidence/s-g4-13-ondertitelspoor-negatief.json) (vlag in de naam, exit 1).
Wat de server meetbaar vastlegt, geldt voor elke client die `PlaybackInfo` volgt; de clients zelf volgen in S-G4-30.

| Gemeten op de server | Uitkomst |
|---|---|
| Spoor in `MediaStreams` | extern, taal `nld`, `Title` `Gesynchroniseerd`, weergavenaam "Gesynchroniseerd - Dutch - SUBRIP - Extern"; `IsDefault` en `IsForced` onwaar; staat na het menselijke spoor |
| Standaardkeuze met een menselijk NL-spoor, alle vijf de modi (Default, Smart, Always, OnlyForced, None) | gelijk aan stock; de kopie wordt nooit gekozen |
| Standaardkeuze zonder menselijk NL-spoor | OnlyForced en None: geen spoor. Default, Smart en Always met de gebruikersvoorkeur nld: stock kiest het enige spoor in de voorkeurstaal, dus de kopie (eigen taalvoorkeur, geen vlag; VERSIE 2) |
| PlayMethod en TranscodeReasons (web-achtig profiel en een altijd-transcoderend profiel) | met en zonder kopie gelijk; na depubliceren gelijk aan stock |
| Onthouden spoorkeuze van de gebruiker (UserData) | ongewijzigd; het menselijke spoor houdt index 0 |

| Clientrol | Standaard bij het verschijnen van de kopie |
|---|---|
| Jelly Leon-web en stock jellyfin-web | volgt de serverkeuze hierboven; de kopie staat in het menu met de markering, niet aangevinkt |
| Android-telefoon, -tablet en Android TV (officieel en eigen ID) | idem (server-gemeten); weergave op het scherm in S-G4-30 |
| Swiftfin, derden-clients, webOS/Tizen | server-gemeten; weergave NIET GEVALIDEERD (hardware, Mac/Xcode) |

## 9. Eindrun golf 4 (S-G4-39, JLT-63, JLT-64, JLT-65, JLT-09, JLT-48)

Meting van 8 december 2026 tegen de lokale bouw `jelly-leon:s-g4-39` (image-ID `sha256:8294a00fcb7a…`, alle modules
aan: devices, livetv, metadata, quality, recommendations, segments, subtitles, watch) met de stockreferentie
`jellyfin/jellyfin:12.4` op digest `sha256:fea863d0cd9e…`. Alles **Sim-getest** (wegwerpcontainers, geen echte NAS, Emby of
accounts). Rapporten staan in `test-evidence/`: [compat-api](test-evidence/s-g4-39-compat-api.json) ·
[compat-api met moduleproef](test-evidence/s-g4-39-compat-api-moduleproef.json) ·
[upstream-gedrag op de image](test-evidence/s-g4-39-upstream-gedrag-runtime.json) ·
[diffrun](test-evidence/s-g4-39-diffrun.json) · [negatieve proef](test-evidence/s-g4-39-diffrun-negatief.json) ·
[toegestane verschillen](test-evidence/s-g4-39-toegestaan-samengevoegd.json) ·
[terug naar stock](test-evidence/s-g4-39-terug-naar-stock.json) ·
[webrijen](test-evidence/s-g4-39-clientmatrix-g4.json).

| Proef | Uitkomst |
|---|---|
| Compat-API (`T-JL-COMPAT`), met en zonder moduleproef | OK, 0 verschillen (exit 0) |
| Upstream-gedrag op de image | OK (exit 0) |
| Diffrun stock tegen Jelly Leon | 0 verschillen buiten de vaste uitzonderingen (exit 0); niets toegevoegd aan de toegestane lijst |
| Negatieve proef (opzettelijk verschil) | 2 verschillen buiten de uitzonderingen, exit 1: de proef is geldig |
| Terug naar stock (plugin aan, uit, verwijderd, stock-image op dezelfde gegevens; JLT-09, JLT-48) | 645/645 controles OK (B03-002 9/9, JLT-64 125/125, JLT-65 46/46, JLT-68 465/465); kijkgegevens (hervatpunt, gezien, favoriet, beoordeling, spoorkeuzes) voor en na gelijk, 0 verschillen; 22 serverbestanden byte-gelijk |

### Webrijen en emulatoren, alle Golf 4-rollen

| Client / rol | Uitkomst |
|---|---|
| Jelly Leon-webclient, Chromium 153 | speelt `hero.mp4` (DirectPlay, eerste frame 0,5 s) — Sim-getest |
| Jelly Leon-webclient, Firefox 155 | speelt (DirectPlay, eerste frame 0,5 s) — Sim-getest |
| Jelly Leon-webclient, WebKit (Linux, geen Safari) | **Geblokkeerd**: de browser sloot tijdens de meting (`Target page, context or browser has been closed`). Eén herhaling op de host haalde de server niet binnen 240 s omhoog. Niet geforceerd; geen uitkomst. Safari **NIET GEVALIDEERD (Mac/Xcode)** |
| webOS, Tizen via UA-simulatie | speelt — Sim-getest (geen echte decoder); echte tv **NIET GEVALIDEERD (hardware)** |
| Stock-web uit de stock-image tegen de Jelly Leon-server (`webdir`) | speelt, alle acht modules actief — Sim-getest |
| Android-telefoon en -tablet, fork en officieel, tegen Jelly Leon (S-G4-30) | alle verplichte stappen OK — Sim-getest; ondertitel wisselen op afstand mislukt ook op stock (informatief) |
| Android TV, fork en officieel (S-G4-30) | OK; de eerste poging van de fork sprong bij hervatten kort terug naar 0 s (hervatpunt bleef bewaard), herhaling en hervatproef 3/3 op Jelly Leon en stock OK |
| Desktop 2.0.0 | Geblokkeerd (desktop-build ontbreekt lokaal) |
| Swiftfin, tvOS, Safari | **NIET GEVALIDEERD (Mac/Xcode)** |
| Echte tv's, telefoons, tablets, Chromecast, DLNA | **NIET GEVALIDEERD (hardware)** |

### Golf 4-functies per client

| Functie | Web (Chromium, Firefox) | Android-telefoon en -tablet | Android TV | Swiftfin, Safari, tvOS | Echte apparaten |
|---|---|---|---|---|---|
| SyncPlay (genodigde, groepslijst; S-G3-27) | serverkant Sim-getest; in de webclient niet apart in S-G4-39 gemeten | niet gemeten | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Volgmodus | niet gemeten in S-G4-39 | niet gemeten | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Uitnodigingsmelding | niet gemeten in S-G4-39 | niet gemeten | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Watch Together | pagina Sim-getest (S-G4-44, Chromium, Firefox, WebKit) | niet gemeten | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Live TV opname-overlap | webhaken Sim-getest (S-G4-54) | niet gemeten | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Downloads | webclient niet van toepassing | serverproef 7 controles, fork-APK op telefoon Sim-getest (S-G4-51, S-G4-52) | niet gemeten | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Aanbevelingen (S-G4-29) | webclient in de golf-4-web-run niet apart gemeten | aan met en zonder volgorde mislukt op telefoon en tablet (fork en officieel); uit en afspelen OK | alle stappen OK, fork en officieel | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |
| Segmenten, skipknop (S-G4-30) | niet apart gemeten | server levert geen segmenten in de run; knoptekst alleen unit-getest | "skip intro" (fork) en "skip" (officieel) OK, module uit en stock geen knop | NIET GEVALIDEERD (Mac/Xcode) | NIET GEVALIDEERD (hardware) |

Open uit deze eindrun: de WebKit-rij, de drie SyncPlay-kolommen op de clients, de drie-standenproef voor officiële apps en
de spoorkeuzes van de testgebruiker op de tv-hervatproef staan als niet gemeten. Zie `EVIDENCE.json` (JLT-63).
