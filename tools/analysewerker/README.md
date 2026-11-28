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

Elk bericht is 4 bytes lengte (big-endian) en daarna JSON, in beide richtingen hooguit 1 MiB.

| Verzoek | Antwoord |
| --- | --- |
| `{"taak":"ping"}` | `{"antwoord":"pong"}` |
| `{"taak":"versies"}` | `versies`, of `{"fout":"dependency_unavailable"}` |
| `{"taak":"gereedschap","tool":…,"argumenten":[…]}` (vormen uit `opdrachten.bouw_opdracht`, hooguit 16 argumenten; een absoluut pad alleen onder `/media`, `/cache/jelly-leon` of `/config/data/jelly-leon`, ook na koppelingen) | `{"klaar":{"exitcode":…,"uitvoer_bytes":…}}`; tijdens een pauze `{"fout":"worker_unavailable"}` |
| `{"taak":"pauzeer"}` / `{"taak":"hervat"}` (idempotent, SIGSTOP/SIGCONT op elke toolgroep) | `{"stand":"gepauzeerd"\|"klaar","groepen":…}` |
| `{"taak":"stop"}` | `{"stand":"stopt"}`; de dienst stopt zijn tools en eindigt |
| Ongeldig bericht, extra veld, onbekende taak of vorm | `{"fout":"validation_error"}` en de verbinding sluit |
| Bericht groter dan 1 MiB | `{"fout":"payload_too_large"}` en de verbinding sluit |

De herhaalproef `tools/jelly-leon/e2e/werker_herhaal.py` (opties in `--help`) stopt de dienst herhaald hard terwijl een tool loopt en meet de hersteltijd, wezen en zombies.

`bash tools/analysewerker/imageproef.sh IMAGE RAPPORTMAP` draait de rookproef vanaf de reporoot en haalt de volledige SBOM, de werker-SBOM en de licentie-inventaris uit diezelfde image. Voor het bouwdoel `werkerproef` op een kandidaat-upstreamdigest komt `--alleen-werker` achter de rapportmap. De productiebouw heeft een negatieve proef met één verwijderde hash en vergelijkt de imagegroottes in bytes. De voorgestelde grens staat in [ADR-0017](../../docs/adr/ADR-0017-b03-analysewerker-en-bestandspas.md).
