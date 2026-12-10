# S-P5-115: clientmatrix met een gepubliceerde machinevertaling (JLT-25, B03-049)

Image `jelly-leon:poort` (`sha256:6bf0393ff9203a05a1537f5e0fa7b9782138f6fa43d094773bc38d2d49932dfc`, web-pin
`6bca2f7ab49574c15ac3395776ad6054ae03f177`) tegen stock Jellyfin 12.4 (digest vast). Status: Sim-getest.

Commando's (vanuit de repo, nemen zelf `stack.lock`):

```sh
PYTHONPATH=tools/b03-harnas python -m b03h clientmatrix --onderdelen web,ua,legacy,webdir --machinevertaling \
  --uit "$WERK/stock.json"
PYTHONPATH=tools/b03-harnas python -m b03h clientmatrix --onderdelen web,ua,legacy,webdir --image jelly-leon:poort \
  --alle-modules --machinevertaling --stockreferentie "$WERK/stock.json" --uit "$WERK/jelly-leon.json"
```

Uitvoer: [stock](s-p5-115-clientmatrix-stock.json) en [Jelly Leon](s-p5-115-clientmatrix-jelly-leon.json) (het veld
`stockvergelijking.referentie` = de stockuitvoer hiernaast). Exitcode beide 0.

## Opzet van de gepubliceerde machinevertaling (ook voor S-P5-130)

De opzet staat vast in `tools/b03-harnas/b03h/machinevertaling.py` en letterlijk in `machinevertaling.opzet` van de uitvoer:

- Werkcorpus `<B03_WERK>/machinevertaling-corpus`: `hero/hero.mp4` met `hero.en.srt` en een menselijk `hero.nl.srt`, en
  `zonder/zonder.mp4` met alleen `zonder.en.srt` (beide video's een kopie van `bron/blender/hero/hero.mp4`, CC BY 4.0;
  12 cues, teksten `BRON`/`MENSELIJK` in de module). Als geheel alleen-lezen gekoppeld op `/media/movies` (bibliotheek
  "Films", type movies).
- MOCK, GEEN ECHTE MOTOR: een nagebootste `mt`-app (`MOTOR`, alleen standaardbibliotheek, vast woordenboek, protocol van
  `MtVertaalClient`) in een wegwerpcontainer van dezelfde image: uid 568, alleen-lezen, geen capabilities,
  no-new-privileges, 128 MiB, op het standaard bridgenetwerk; de server bereikt haar op haar privéadres, poort 8080. Het
  geheim gaat alleen via de procesomgeving van die container.
- Via de plugin-API: module `subtitles` aan; instellingen (`mt_app`, naamsvermelding akkoord, AutoPublish uit, drempels
  0,85/0,6); geheim; per film een taak `translate`; `POST /media/v1/planner/nu`; wachten tot de taak klaar is; `approve` met
  de revisie (keurt goed en publiceert `<video>.Machinevertaling.nl.srt` in de interne metadatamap); wachten tot het spoor in
  `MediaStreams` staat. De inhoud van het gepubliceerde spoor is gelijk aan de motoruitvoer (`inhoud_gelijk_aan_motor`).
- Fork-server als uid 568 met een eigen `/run/jelly-leon` (tmpfs, 0700) voor de werkersocket en
  `JELLY_LEON_ONTWIKKELMACHINE=1`.
- Clientgebruiker: ondertitelmodus `Always`, voorkeurstaal `nld`, `RememberSubtitleSelections` uit.

## Uitkomst

| Client | Afspeelmethode/redenen = stock | Spoor in menu ("Machinevertaling - Dutch - SUBRIP - Extern") | Kiesbaar en geladen | Standaard bij menselijk NL |
|---|---|---|---|---|
| web Chromium, Firefox, WebKit | ja (DirectPlay, geen redenen) | ja | ja | menselijk NL (index 1) |
| UA webOS, Tizen | ja | ja | ja | menselijk NL |
| webdir (stock-web tegen de fork) | ja | ja | ja | menselijk NL |
| legacy | n.v.t. (legacy-auth geweigerd op API-routes, statische stream speelt, zoals stock) | n.v.t. | n.v.t. | n.v.t. |

Modusproef op de server (Default, Smart, Always, OnlyForced, None): voor het item met menselijk NL is de standaard in
elke modus gelijk aan stock en nooit de machinevertaling; afspeelbesluit en redenen gelijk aan stock (0 fouten, server en
webdir). Voor het item zonder menselijk NL kiest de server met voorkeurstaal `nld` in Default/Smart/Always de
machinevertaling (stock heeft daar geen NL-spoor), in OnlyForced en None geen spoor.

Eerdere runs (eerlijk vastgelegd, niet meegeteld):

1. Run 1: de UA-rijen startten op de machinevertaling. Oorzaak in het harnas: de webrijen kozen het spoor in het menu en
   Jellyfin onthoudt die keuze per gebruiker en item (`RememberSubtitleSelections`, gedrag van stock). Hersteld door die
   instelling voor de proefgebruiker uit te zetten; stock en Jelly Leon daarna opnieuw gedraaid.
2. Run 2: WebKit startte niet met afspelen (geen PlaybackInfo, stand gepauzeerd op 0 s); dezelfde image speelde in run 1
   en run 3 wel. Gezien als instabiliteit van headless WebKit; run 3 zonder afwijking.

NIET GEVALIDEERD: Swiftfin (vraagt Mac en Xcode), Kodi, echte televisies en de echte NAS; Android-emulators en desktop
volgen in S-P5-130; een echte `mt`-motor.
