# ADR-0042 — B03-010: streamroutes zonder inlog, meting per client, spike en keuze pluginfilter

- **Status:** Aanvaard (2026-12-01, S-G3-09). Werkt ADR-0009 uit voor de streamroutes; volgt het proefbouwpatroon van
  ADR-0039. Gebouwd in S-G3-10 (2026-12-03); de schakelaar blijft zonder werking, zie "Bouw (S-G3-10)".
- **Werkpakket:** B03-010 (golf 3-deel: meting en keuze), JLT-63 (meetdeel).
- **Bewijs:** `tools/jelly-leon/e2e/spike_streaminlog.py` met de proefbouw `tools/jelly-leon/bouw_spike_streaminlog.sh`
  (`tools/jelly-leon/e2e/spike_streaminlog_fixture/`), `tools/jelly-leon/tests/test_spike_streaminlog.py`,
  `ServerAbiWitteLijstTests.GewoneBouwWeigertDeSpikeStreamInlogProef`, de loggende proxy `tools/b03-harnas/b03h/logproxy.py`
  (`clientmatrix --logproxy`, `tools/b03-harnas/tests/test_logproxy.py`) en de rapporten
  `docs/platform-v2/test-evidence/s-g3-09-spike-streaminlog-stock.json`, `s-g3-09-spike-streaminlog-jelly-leon.json` en
  `s-g3-09-clientmatrix-logproxy.json`. Sim-getest; NIET GEVALIDEERD (echte NAS, echte apparaten).

## Context

ADR-0009 legde vast dat `GET /Audio/{id}/stream` en de videoroute zonder token media leveren, en stelde een wijziging uit
tot er per client gemeten was. Item-ID's zijn niet geheim. Fail-closed (BOUWPLAN F1.4.5) vraagt dat een route zonder
geldige aanmelding niets levert. De vraag van deze stap: welke routes zijn open, welke clients vragen ze zonder
aanmelding op, en kan een filter uit de plugin ze sluiten zonder upstream-wijziging.

## Bronvaststelling (Jellyfin 12.4 in deze fork)

Een scan van `Jellyfin.Api/Controllers` op acties zonder `[Authorize]` op klasse of methode (of met `[AllowAnonymous]`)
geeft deze GET/HEAD-routes die inhoud leveren:

| Groep | Routes | In het filter van B03-010 |
|---|---|---|
| Videostream | `VideosController.GetVideoStream` (GET en HEAD `/Videos/{id}/stream`), `GetVideoStreamByContainer` (`/Videos/{id}/stream.{container}`) | ja (UG-GEM-15) |
| Audiostream | `AudioController.GetAudioStream` (GET en HEAD `/Audio/{id}/stream`), `GetAudioStreamByContainer` | ja (UG-GEM-2) |
| Ondertitel | `SubtitleController.GetSubtitle` (`/Videos/{id}/{ms}/Subtitles/{i}/Stream.{fmt}`), `GetSubtitleWithTicks` (`…/{i}/{ticks}/Stream.{fmt}`) | ja (UG-GEM-16) |
| Afbeeldingen | `ImageController`: Items, Artists, Genres, MusicGenres, Persons, Studios, Users/{id}/Images, UserImage, Branding/Splashscreen | nee |
| Overige inhoud | `VideoAttachmentsController` (bijlagen), `HlsSegmentController` (oude HLS-segmenten), `LiveTvController` LiveRecordings/{id}/stream en LiveStreamFiles | nee |
| Openbaar zonder inhoud | Branding, `System/Info/Public`, `System/Ping`, QuickConnect, `Users/Public`, pluginafbeelding, ConfigurationPage | nee |

Met aanmelding (niet open): `DynamicHlsController` (klasse `[Authorize]`), `subtitles.m3u8`, Trickplay, UniversalAudio.

Het filter van B03-010 raakt alleen de drie groepen uit het werkpakket (zes acties). Afbeeldingen, bijlagen, oude
HLS-segmenten en LiveTv blijven zoals upstream; dat is een bewuste grens van deze stap, geen besluit dat ze open
mogen blijven (vervolgpunt). Het filter zet niets open: het kan alleen weigeren.

## Meting per client (loggende proxy)

`python -m b03h clientmatrix --onderdelen web,legacy,telefoon,tv --logproxy` zet per client een TCP-proxy op 127.0.0.1
tussen client en server. Per verzoek blijft alleen methode, pad, routeklasse, de namen van de queryparameters en de
aanmeldvorm over; tokens en waarden komen niet in het rapport. Geldig in 12.4 zijn alleen `kop` (`Authorization: MediaBrowser
… Token=…`) en `?ApiKey=` (hoofdletterongevoelig); ongeldig zijn `kop_legacy` (`X-Emby-Token`, `X-MediaBrowser-Token`,
`X-Emby-Authorization`), `?api_key=` en geen aanmelding (UG-GEM-1). Gemeten
tegen de Jelly Leon-image (`jelly-leon:lokaal-2efe3214f`, plugin met de gewone bouw, filter niet aanwezig).

Testitem `hero.mp4` (zonder ondertitel; geen audio-item). Getallen zijn verzoeken per aanmeldvorm. "Overig" zijn de
webbestanden, de API en de websocket; webbestanden worden zonder aanmelding opgevraagd zoals upstream.

| Client (rol) | Speelt af (zonder filter) | Doelroutes en aanmelding | Zonder geldige aanmelding op een doelroute |
|---|---|---|---|
| Jelly Leon-webclient in Chromium (headless, Playwright) | ja, Sim-getest | `video_stream` 2× `?ApiKey=` | geen |
| idem in Firefox | ja, Sim-getest | `video_stream` 3× `?ApiKey=` | geen |
| idem in WebKit (Linux) | ja, Sim-getest | `video_stream` 3× `?ApiKey=` | geen |
| officiële jellyfin-android 2.7.3, telefoonemulator API 35 (webweergave plus native speler) | ja, Sim-getest binnen 4 GiB | `video_stream` 3× kop met token | geen |
| officiële jellyfin-androidtv 0.19.10, tv-emulator API 34 | niet gemeten: in twee pogingen en een losse diagnose bleef adb op `device unauthorized` (opstartgrens 600 s) | – | NIET GEVALIDEERD: tv niet in de emulator te meten |
| nagebootste derden-client (legacy-koppen, harnas) | statische stream speelt | `video_stream` 1× kop, 1× `?ApiKey=` (geldig); 3× oude kop, 1× `?api_key=`, 1× zonder (ongeldig) | `GET video_stream` in 5 vormen (bewuste proefvormen van het harnas, geen echte app) |

Per client telden 1 tot 2 verbindingen als ondoorzichtig: de websocket na `Upgrade` (daarna geen HTTP meer op die
verbinding). Geen enkele echte client vroeg `audio_stream` of `ondertitel_stream` op; die routes zijn in deze matrix niet
door een client gebruikt (wel door de spike gemeten).

## Spike

De proefbouw `SpikeStreamInlog` voegt één bronbestand toe (`SpikeStreamInlogRegistrator.cs`) en zet voor die bouw de
analyzers uit; de gewone Release-DLL en de image bevatten het niet. Met de omgevingsvariabele
`JELLYLEON_SPIKE_STREAMINLOG=1` registreert de `IPluginServiceRegistrator` een globaal `IAsyncAuthorizationFilter`
(`Configure<MvcOptions>(o => o.Filters.Add<StreamInlogFilter>())`). Het filter herkent de zes acties op volledige
controllernaam plus methodenaam, en beoordeelt dan het standaardbeleid van de server
(`IAuthorizationPolicyProvider.GetDefaultPolicyAsync()` met `IPolicyEvaluator`), dezelfde uitkomst als een kale
`[Authorize]`: uitdaging geeft 401, verbieden 403, een onbekende uitkomst wordt geweigerd (fail-closed). Elke weigering
geeft één logregel `JL-SPIKE-STREAMINLOG geweigerd actie=… uitkomst=…` zonder token of pad.

Drie wegwerpservers per image (stock `jellyfin/jellyfin:12.4` op digest zonder plugin, proef-DLL met schakelaar uit,
proef-DLL met schakelaar aan), met een eigen kleine mkv (ingebedde srt plus externe `.nl.srt`) en mp3. Per systeem acht
doelverzoeken en drie controleroutes in zeven aanmeldvormen: geldig (kop `Authorization: MediaBrowser Token=…`, `?ApiKey=`)
en ongeldig (anoniem, clientkop zonder token, ongeldig token, `?api_key=`, `X-Emby-Token` met geldig token).

| Uitspraak | stock 12.4 | Jelly Leon-image |
|---|---|---|
| stock: alle doelroutes antwoorden zonder geldige aanmelding (200/206), ook met `?api_key=` | ja | ja |
| schakelaar uit: status en bytes gelijk aan stock | ja | ja |
| schakelaar aan: 401 op elke doelroute in elke ongeldige vorm (40 logregels) | ja | ja |
| schakelaar aan, geldige aanmelding: status en bytes gelijk aan stock | ja | ja |
| controleroutes (afbeelding, `System/Info/Public`, `/Users/Me`) gelijk aan stock | ja | ja |
| uitkomst | 13/13 IN ORDE | 13/13 IN ORDE |

Het filter raakt de routes dus werkelijk, in beide images, zonder upstream-wijziging. De afbeeldingscontrole geeft op
alle drie 404 (het proefitem heeft geen afbeelding): dat toont dat het filter de route niet raakt, niet dat er een
afbeelding geleverd wordt.

De gewone bouw weigert de proef: de analyzer geeft op `SpikeStreamInlogRegistrator.cs` elf keer JL0001: één keer de
instelling van de host (`Configure<MvcOptions>`; R-HARDE-EIS-19, `HostOptieWitteLijst` leeg) en tien keer de HTTP-laag
(`MvcOptions.Filters`, de filterinterface, `ControllerActionDescriptor`, `IAuthorizationPolicyProvider`, `IPolicyEvaluator`
en `PolicyAuthorizationResult`; witte lijst van de HTTP-laag, ADR-0032). `Regels.cs` is niet gewijzigd.

## Besluit

1. **Route: pluginfilter.** S-G3-10 bouwt het filter in de gewone plugin, achter een instelling die standaard uit staat.
   Reden: het sluit de routes aantoonbaar in stock en in de image; de schakelaar uit is bytegelijk aan stock (terug naar
   stock blijft één plugin weghalen); geen patch op upstream-bestanden en geen merge-last bij upstream-sync.
2. **Grens van de uitzondering.** De analyzer krijgt in S-G3-10 alleen uitzonderingen per klasse, zoals ADR-0039 voor
   C4a voorziet: op `HostOptieWitteLijst` uitsluitend `Configure<MvcOptions>` in de registrator met
   `Filters.Add<…StreamInlogFilter>()`, en op de witte lijst van de HTTP-laag uitsluitend de filterklasse met het lezen
   van de actienaam en de aanroepen van `IAuthorizationPolicyProvider.GetDefaultPolicyAsync` en `IPolicyEvaluator`.
   Geen schrijven aan `AuthorizationOptions`, geen nieuw beleid, geen andere acties. R-VEILIG beoordeelt die
   uitzonderingen; tests eisen dat de lijsten verder ongewijzigd blijven.
3. **Alleen weigeren.** Het filter beslist alleen voor de zes acties en geeft daar 401/403 of laat de actie lopen. Het
   zet geen route open en wijzigt geen antwoord. Een fout in het filter weigert (fail-closed).
4. **Core-patch blijft het alternatief** als de uitzondering in R-VEILIG niet doorkomt: `[Authorize]` op de zes acties in
   drie controllers (geregistreerd in `PATCHES.md`, met kans op een upstream-PR). Die geeft dezelfde 401-semantiek, maar
   is niet uit te zetten zonder eigen beleid en raakt upstream-bestanden.
5. **Stopregel niet geraakt.** Elke gemeten stock-client (de webclient in drie browsers en de officiële Android-app)
   vraagt de doelroutes alleen met een geldige aanmelding op; beide routes (filter en core-patch) laten ze dus afspelen.
   Een gebruikersbesluit is niet nodig. De tv-app is niet gemeten; S-G3-10 mag de instelling pas aanzetten als ook zij
   met het filter aan afspeelt (stopregel van S-G3-10).

## Per client: blijft afspelen of breekt (filter aan, verwachting uit de meting)

| Client | Met filter aan (pluginfilter of core-patch, zelfde semantiek) |
|---|---|
| Jelly Leon-webclient (Chromium, Firefox, WebKit) | blijft afspelen: elke doelroute met `?ApiKey=` |
| officiële Android-app (telefoon) | blijft afspelen: elke doelroute met kop en token |
| officiële Android TV-app | S-G3-10 gemeten: breekt (hervatproef met het filter aan 0/3, afspelen springt na ongeveer 3 s terug); daarom blijft het filter uit |
| derden-client met een oude kop (`X-Emby-Token`, `X-MediaBrowser-Token`, `X-Emby-Authorization`), `?api_key=` of zonder aanmelding | breekt op de doelroutes (401); alleen met `Authorization: MediaBrowser … Token=` of `?ApiKey=` blijft hij afspelen |
| cast-ontvanger, DLNA, externe speler | onbekend: NIET GEVALIDEERD (hardware) |

## Grenzen

- Alleen emulators en headless browsers op de ontwikkelmachine; echte tv's, telefoons, cast-ontvangers en DLNA-spelers
  zijn NIET GEVALIDEERD (hardware). Een cast-ontvanger (Chromecast) of DLNA-speler laadt de stream-URL zelf; welke
  aanmelding die URL draagt, is niet gemeten.
- De verwachting "blijft afspelen" volgt uit de proxymeting (geen enkele doelroute zonder geldige aanmelding) plus de
  spike (geldige aanmelding is bytegelijk aan stock). Het afspelen met het filter aan wordt pas in S-G3-10 gemeten.
- Derden-apps met `?api_key=` of een oude kop (`X-Emby-Token`, `X-MediaBrowser-Token`, `X-Emby-Authorization`) op een
  doelroute breken met het filter aan; 12.4 weigert die vormen al op alle API-routes (UG-GEM-1, BG-01), dus zulke apps
  werken nu al niet buiten de statische stream.
- Afbeeldingen, bijlagen, oude HLS-segmenten en LiveTv-streams blijven zonder inlog bereikbaar (upstream); mitigatie blijft
  LAN/VPN (ADR-0009).

## Gevolgen

- S-G3-10: filter in de gewone plugin met de uitzondering uit punt 2, instelling standaard uit, zelftest als dienst, en de
  clientmatrix met het filter aan als voorwaarde om de instelling aan te mogen zetten.
- UPSTREAM_GEDRAG: UG-GEM-15 en UG-GEM-16 verankeren `GetVideoStream` en `GetSubtitle`; een upstream-hernoeming van die
  twee laat de ankercheck falen. UG-GEM-2 controleert alleen de klasse `AudioController`, niet de actienamen; ook
  `GetVideoStreamByContainer`, `GetAudioStream`, `GetAudioStreamByContainer` en `GetSubtitleWithTicks` zijn nog niet per
  actie verankerd. S-G3-10 verankert alle zes acties (anker per actie, of een starttest die faalt als het filter een
  actienaam niet vindt), zodat het filter niet stil van zijn doel loskomt.
- EVIDENCE B03-010 blijft Bezig.
- Na S-G3-10: zie "Bouw (S-G3-10)".

## Bouw (S-G3-10)

- **Code:** `plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Core/Http/StreamInlog.cs`. `StreamInlogRegistratie` is de
  enige klasse met `Configure<MvcOptions>` en voegt alleen `StreamInlogFilter` toe; `StreamInlogFilter` beoordeelt alleen
  de zes acties (volledige controllernaam plus methode) met het standaardbeleid van de server. Witte lijsten per klasse in
  `Regels.cs` (`HostOptieWitteLijst`: één regel; HTTP-laag: tien regels, ook in de tabel van ADR-0032).
  `HttpLaagTests.StreamInlog_AlleenDeRegistratieMagHetFilterToevoegen` eist dat elke andere klasse en elk ander gebruik
  JL0001 blijft geven.
- **Schakelaar:** omgevingsvariabele `JELLYLEON_STREAMINLOG`; alleen de exacte waarde `1` vraagt het filter aan.
  Standaard uit: dan registreert de plugin niets en gedraagt de server zich als stock.
- **Clienttestpoort:** het filter komt alleen in de pijplijn als ook `StreamInlog.ClienttestInOrde` waar is.
  `tools/jelly-leon/tests/test_streaminlog_proef.py` bindt die constante aan
  `docs/platform-v2/test-evidence/s-g3-10-clienttest.json`.
- **Zelftest:** de dienst `StreamInlogZelftest.Meet()` meldt per groep `geweigerd`, `niet_geweigerd` of `onbekend`
  (stream, ondertitel, afbeelding), plus `AnoniemGeweigerd`, de stand van de schakelaar en de clienttestuitkomst.
  `geweigerd` alleen als het filter actief is, al een verzoek zag en elke doelactie van de groep in de routetabel staat.
  Afbeeldingen vallen buiten B03-010 en zijn altijd `niet_geweigerd`, dus `AnoniemGeweigerd` is nu altijd onwaar.
  E16 (S-G3-17) en `vpn_gasten` (S-G3-23) lezen deze dienst; de koppeling zelf hoort bij die stappen.
- **Integratieproef** (`tools/jelly-leon/e2e/streaminlog_proef.py`, kandidaatbouw met de poort open, image
  `jelly-leon:s-g3-10`): 21/21 uitspraken in orde (`test-evidence/s-g3-10-streaminlog-proef.json`). Anoniem en elke
  ongeldige vorm 401 op de acht doelverzoeken; geldige aanmelding status en bytes gelijk aan stock; schakelaar uit gelijk
  aan stock. Een afgemeld token, een verwijderde API-sleutel en een uitgezet account krijgen 401 (stock levert de route).
  Een gebruiker zonder bibliotheekrechten krijgt met het filter aan dezelfde status als op stock: upstream levert de
  stream (200/206) terwijl `/Items/{id}` 404 geeft. Het filter voegt geen itemrechten toe (besluit 3).
- **Clienttest met het filter aan** (`test-evidence/s-g3-10-clienttest.json`): de webclient in Chromium, Firefox en
  WebKit en de officiële Android-app (telefoon) spelen af (`b03h clientmatrix --streaminlog --logproxy`). De Android
  TV-app in `client_compat.py hervatproef --soort tv -n 3`: de Jelly Leon-build (`--bediend fork`) met het filter aan 0/3
  en met het filter uit 3/3; de officiële app (`--bediend officieel`) met het filter aan 0/3. Stock gaf telkens 3/3. Met
  het filter aan speelt de app wel, maar na ongeveer 3 s springt de positie terug naar het hervatpunt. De `b03h`-tv-meting
  liep niet binnen de tijdgrens. **Wijziging uit: Android TV-app breekt.**
  `ClienttestInOrde` staat daarom op `false`: het filter blijft uit, ook met `JELLYLEON_STREAMINLOG=1`.
- **Volgende stap:** vaststellen welk verzoek van de tv-app na ongeveer 3 s geweigerd wordt (de serverlog toont
  `JL-STREAMINLOG geweigerd actie=…`), daarna de app of de grens aanpassen en de clienttest herhalen.

## Alternatieven

- **Core-patch** (punt 4): verworpen als eerste keus om upstream-wijziging en vaste aan-stand te vermijden.
- **Middleware of `IStartupFilter`**: raakt elk verzoek vóór de routing en moet paden zelf ontleden (hoofdletters,
  basis-URL); het MVC-filter werkt op de gekozen actie en is smaller.
- **Niets doen (alleen LAN/VPN)**: laat F1.4.5 open voor iedereen op het netwerk.
