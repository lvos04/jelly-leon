# S-P5-115: differentiële runs (JLT-65) en netwerklog (JLT-27)

Image `jelly-leon:poort` (`sha256:6bf0393ff9203a05a1537f5e0fa7b9782138f6fa43d094773bc38d2d49932dfc`) als systeem B,
stock Jellyfin 12.4 (digest vast) als systeem A, op kopieën van dezelfde datamap. Status: Sim-getest.

| Run | Commando (`PYTHONPATH=tools/b03-harnas python -m b03h diffrun --image-b jelly-leon:poort …`) | Uitkomst | Exit |
|---|---|---|---|
| P5 aan | `--toegestaan tools/b03-harnas/toegestaan-subtitles.json --alle-modules --publicatie` | 0 verschillen buiten de vaste uitzonderingen; 33 tabellen; 8 modules actief (devices, livetv, metadata, quality, recommendations, segments, subtitles, watch); bewaakte tabellen 0; media-sha256 vóór = na (32 bestanden) | 0 |
| P5 uit | (geen modules, geen toegestane wijzigingen) | 0 verschillen buiten de vaste uitzonderingen; 33 tabellen; media-sha256 gelijk | 0 |
| Negatieve proef | als P5 aan + `--negatieve-proef` | 2 verschillen in UserData (de extra handeling op B) | 1 (moet falen) |

Uitvoer: [P5 aan](s-p5-115-diffrun-p5-aan.json), [P5 uit](s-p5-115-diffrun-p5-uit.json),
[negatief](s-p5-115-diffrun-negatief.json). `toegestaan-subtitles.json` is de samenvoeging van de modulelijst (leeg) en de
publicatie-uitzondering van subtitles (zelfde inhoud als `s-g4-39-toegestaan-samengevoegd.json`).

Harnasherstel in deze stap (de fork eist sinds P5 proces-uid 568): `diffrun` start systeem B nu als 568 (eigen
`/run/jelly-leon`), zet de datamap na de run terug naar de eigen gebruiker voor de vergelijking en schrijft de nagebootste
publicatie als 568 in de container. Zonder dat herstel gaf `/media/v1/modules` 503 (opslag geweigerd); die eerdere
pogingen tellen niet mee.

## Netwerklog (JLT-27)

Methode en per-containertelling: [s-p5-115-netwerklog.json](s-p5-115-netwerklog.json). `tcpdump` op de Docker-bridge
tijdens de drie runs; elk pakket van een proefcontainer naar een niet-private bestemming is op starttijd toegewezen aan de
container die toen dat bridgeadres had.

Uitkomst, eerlijk: **niet** "geen verkeer naar buiten". Elke server (stock en fork) haalt bij de start de
upstream-plugincatalogus op (`repo.jellyfin.org` en een mirror van `jellyfin.org`); de fork doet dat precies zoals stock
(zelfde DNS-namen, vergelijkbaar aantal pakketten: P5 aan + negatief 79 pakketten bij B tegen 74 en 78 bij stock; P5 uit
36 tegen 37 en 40). Alle bestemmingen komen uit die DNS-antwoorden; er is geen enkele andere bestemming. P5 (alle modules
aan, publicatie) voegt geen verbinding naar buiten toe.

Open punt (aanbeveling): de standaard pluginrepository van upstream staat in de fork aan. In een eigen stap besluiten
(patchregistratie, UG-register) of de fork die standaard leeg laat, en daarna deze netwerklog herhalen.

NIET GEVALIDEERD: de echte NAS (eigen netwerk en firewall), een echte `mt`-motor.
