# JLT-28: rekenbudget en pauzeregels van F3 (ondertitels synchroniseren en vertalen)

Stap S-P5-115, 2026-12-10. Image `jelly-leon:poort` (`sha256:6bf0393ff9203a05a1537f5e0fa7b9782138f6fa43d094773bc38d2d49932dfc`) tegen stock (`docker.io/jellyfin/jellyfin:12.4`, digest vast). Machine: Intel(R) Core(TM) Ultra 9 185H, 22 kernen, 14.5 GiB. Status: Sim-getest.

**Vertaalmotor: MOCK, GEEN ECHTE MOTOR: nagebootste mt-app (b03h/machinevertaling.py); de rekentijd van een echte mt-motor zit niet in deze meting (NIET GEVALIDEERD: echte mt-motor en echte NAS).**

Commando (neemt zelf `stack.lock`, exclusief meetslot; afwisselende volgorde stock/Jelly Leon; een run boven de lastgrens 4.0 is ongeldig en wordt herhaald):

```sh
PYTHONPATH=tools/b03-harnas python -m b03h ondertitelbudget --image jelly-leon:poort --uit docs/platform-v2/test-evidence/jlt-28-ondertitelbudget.json
```

Bibliotheek: 7 items, samen 3.891 uur speelduur (1859 MB), alleen-lezen op `/media/films`, elk met een Engelse ondertitel; per item een vertaaltaak. De planner plant zelf inventaris en synchronisatie. Container 1200 MiB.

## Runs en belasting

| Run | Systeem | Geldig | loadavg vóór | loadavg na | Meetduur (s) |
|---|---|---|---|---|---|
| 1 | stock | ja | [1.63, 1.31, 1.28] | [1.05, 1.21, 1.24] | 300.021 |
| 1 | jelly-leon | ja | [1.12, 1.21, 1.24] | [1.48, 1.29, 1.27] | 78.779 |
| 2 | jelly-leon | ja | [1.37, 1.32, 1.28] | [2.19, 1.56, 1.36] | 86.85 |
| 2 | stock | ja | [1.78, 1.52, 1.36] | [1.15, 1.27, 1.29] | 300.018 |
| 3 | stock | ja | [1.22, 1.28, 1.29] | [1.05, 1.12, 1.21] | 300.018 |
| 3 | jelly-leon | ja | [1.16, 1.15, 1.21] | [2.24, 1.46, 1.31] | 86.804 |

Stock stil (nulmeting): 0.003 kernen gemiddeld. Rendernode in de Jelly Leon-container: ja, ja, ja (de GPU was beschikbaar; F3 gebruikte haar niet).

## Grenzen per Jelly Leon-run

| Grens | run 1 | run 2 | run 3 |
|---|---|---|---|
| CPU-minuten per uur speelduur, bruto hele container (≤ 2.0) | 0.168 | 0.185 | 0.196 |
| idem netto (min stock stil) | 0.167 | 0.184 | 0.194 |
| waarvan werkertools | 0.076 | 0.074 | 0.075 |
| piek-RSS per taak: werkertool / werker (MiB, ≤ 1024) | 123.7 / 211.9 | 123.8 / 212.3 | 124.0 / 212.2 |
| geheugenpiek hele container (cgroup, incl. paginacache, MiB) | 1200.0 | 1200.0 | 1200.0 |
| gelezen bytes / bestandsgrootte, hoogste item, werkertools (≤ 2.1) | 0.971 | 0.972 | 0.965 |
| gelezen bytes / alle mediabytes, bibliotheekbreed incl. werker (bovengrens, ≤ 2.1) | 2.034 | 2.004 | 1.999 |
| GPU door F3 (hwaccel-argument of /dev/dri open) | nee | nee | nee |
| zware taken tegelijk (max, ≤ 1) | 1 | 1 | 1 |
| (f) tijdens sessie: batches / lopende tools; nu gevraagd | 0 / 0; HTTP 409 marge_te_klein | 0 / 0; HTTP 409 marge_te_klein | 0 / 0; HTTP 409 marge_te_klein |
| (f) hervat na stop sessie (s) | 0.7 | 0.7 | 0.7 |
| (p) pauze: stil na (s, ≤ 5.0) / batches tijdens pauze / hervat na (s) | 0.09 / 0 / 1.45 | 0.1 / 0 / 1.49 | 0.09 / 0 / 1.48 |
| alle vertaaltaken afgerond | ja | ja | ja |
| alle eisen | ja | ja | ja |

De geheugenpiek van de hele container bereikt de limiet van 1200 MiB: dat is paginacache van het lezen van de media (wordt teruggewonnen, telt niet als taakgeheugen); per run 21 plannertaken klaar, 0 mislukt, 0 afgebroken; de werkerdienst bleef onder 213 MiB en elke werkertool onder 125 MiB. Per run gingen 12 vertaalbatches naar de mock-motor.

Oordeel over alle grenzen (minstens 3 geldige runs per systeem): **binnen alle grenzen**.

## Meetmethode en beperkingen

- CPU: cgroup-CPU van de hele Jelly Leon-container over het F3-venster (van "nu" tot de lege wachtrij), dus inclusief de server zelf: een bovengrens. Netto trekt de stille stockcontainer per seconde af.
- Per proces (bemonsteraar in de container als 568, elke 0,2 s): utime+stime, VmHWM, rchar/read_bytes, argumenten en open `/dev/dri`. rchar telt ook paginacache, pijpen en sockets: een bovengrens voor gelezen bytes. De werker leest elk mediabestand zelf ook (inventaris); dat is niet per item toe te wijzen en staat daarom in de bibliotheekbrede factor.
- (f) negatief: met een actieve Direct Play-sessie, taken in de wachtrij en "nu" gevraagd komt 45 s lang geen batch bij de motor en loopt geen werkertool; daarna stopt de sessie en loopt de wachtrij door.
- (p) zodra een werkertool loopt start een sessie: alle tools staan binnen de grens stil (toestand T), 20 s geen batch; na het stoppen lopen ze door.
- De vertaaltaken lopen door de hele pijplijn (batches naar de mock-motor, QC), maar de QC keurt de mock-uitvoer af als onvertaald (vast woordenboek); de rekentijd van een echte mt-app zit niet in deze meting.

Budget gemeten op de ontwikkelmachine in een exclusief meetslot. NIET GEVALIDEERD: rekentijd, geheugen en pauzegedrag op de NAS. NIET GEVALIDEERD: echte mt-motor.

Niet uitgevoerd, dus niet gedekt door deze meting: een groot testbestand (≤ 20 GB), pauze en gelijktijdigheid bij CPU- en QSV-transcodesessies (alleen Direct Play getoetst), de meting met `/usr/bin/time` en Sintel (geen Engelse ondertitel in het corpus); de meting draaide met `JELLY_LEON_ONTWIKKELMACHINE=1` (ADR-0018, MediaGuard onbekend telt niet als stilstand).
