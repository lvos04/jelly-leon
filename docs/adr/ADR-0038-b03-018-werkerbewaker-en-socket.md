# ADR-0038 — B03-018: werkerbewaker en unix-socket van de analysewerker

- **Status:** Aanvaard (2026-11-28, S-G1-32). Werkt ADR-0017 (analysewerker) en ADR-0035 (werkerinterface) uit voor de
  bewaker en de socket. De besluiten van ADR-0017 en ADR-0018 blijven staan.
- **Werkpakket:** B03-018 (JLT-68), deel bewaker en socket. De wachtrij van de planner en de taakstart volgen in S-G1-36.
- **Bewijs:** `tools/analysewerker/tests/test_bewaking.py` (dienst, stam, socket en procesgroepen) en
  `plugins/JellyLeon/tests/…/Core/WerkerBewakerTests.cs` (bewaker en socketclient), `tools/jelly-leon/tests/test_entrypoint_werkermap.py`
  (socketmap bij de start), de herhaalproef `tools/jelly-leon/e2e/werker_herhaal.py` (rapport in
  `docs/platform-v2/test-evidence/`, en een kleiner aantal herhalingen in de CI-job `image`). De echte NAS is
  NIET GEVALIDEERD: `/run/jelly-leon/` en het gedrag bij een herstart van de app zijn niet op TrueNAS gemeten.

## Context

ADR-0017 kiest een eigen Python-werker als kindproces van de server, met een unix-socket. ADR-0035 legt vast dat `GeenWerker`
de standaard blijft tot de bewaker er is, en noemt de grens van een kindproces dat buiten de analyzer om schrijft. In de
container is PID 1 de server (dotnet). Die ruimt alleen zijn eigen kinderen op: een wees die bij PID 1 terechtkomt, blijft
een zombie. .NET kan een kindproces ook geen SIGTERM sturen, alleen hard stoppen.

## Besluit

1. **Twee lagen in de werker.** De plugin start de *stam* (`/opt/jelly-leon/python/bin/python3 -IB -m jl_werker stam`, lege
   omgeving op `LC_ALL=C` na, argumenten als lijst). De stam is een subreaper (`PR_SET_CHILD_SUBREAPER`) en start de
   *dienst* (`-m jl_werker dienst`). De dienst bedient de socket, is ook een subreaper en start elke tool met een
   argumentenlijst in een eigen sessie en procesgroep. Stopt de dienst hard, dan stopt de stam de overgebleven
   toolgroepen (SIGTERM, na 5 s SIGKILL), ruimt alles op en eindigt met 1. Zo blijft er geen wees en geen zombie, ook niet
   bij PID 1.
2. **Bewaker in `Core.Werker`** (`WerkerBewaker`, vervangt `GeenWerker` in de registratie). Hij start de stam alleen als
   een actieve module jobtypes heeft (nu Quality) en `/run/jelly-leon` veilig is. Hij pingt elke 10 s en start na een
   einde opnieuw met een wachttijd van 0,5 s die verdubbelt tot 30 s. Het eerste antwoord van een nieuwe werker zet de
   wachttijd terug. Een module uit of de server stopt: eerst de vraag `stop` over de socket (de dienst stopt zijn tools en
   eindigt), na 12 s `Process.Kill(entireProcessTree: true)`. De stam leest zijn invoer (een pijp van de server) tot het
   einde: stopt de server zonder nette stop, dan stopt de stam vanzelf.
3. **Socketmap.** Alleen de start van de container maakt `/run/jelly-leon`, als root, met `install -d -o 568 -g 568 -m
   0700`. Een koppeling of bestand op die plek gaat eerst weg. Geen terugval naar een andere map en geen reparatie door de
   plugin: zonder de map (Custom User, of de start kon haar niet maken) start de werker niet. `JlPaths.RunMapFout` geeft dan
   een vast woord: `run_map_ontbreekt`, `run_map_ongeldig`, `run_map_rechten` of `run_map_eigenaar`. De dienst controleert
   dezelfde eisen en maakt de socket met modus 0600.
4. **Peercontrole.** De dienst leest `SO_PEERCRED` en sluit elke verbinding van een andere uid zonder antwoord (ook root).
   De plugin controleert de andere kant op dezelfde manier (`Socket.GetRawSocketOption`, geen P/Invoke).
5. **Berichten.** 4 bytes lengte (big-endian) en JSON, beide kanten hooguit 1 MiB. Groter of ongeldig: de dienst antwoordt
   met een code uit de foutcatalogus (`payload_too_large`, `validation_error`) en sluit de verbinding. Taken: `ping`,
   `versies`, `gereedschap` (vaste programma's en vormen uit `opdrachten.bouw_opdracht`, hooguit 16 argumenten, uitvoer
   alleen naar stdout), `pauzeer`/`hervat` (SIGSTOP/SIGCONT op elke toolgroep, idempotent; tijdens de pauze krijgt een
   nieuwe taak `worker_unavailable`) en `stop`.
6. **Invoerpaden.** Een absoluut pad in de argumenten moet na het volgen van koppelingen in `/media`,
   `/cache/jelly-leon` of `/config/data/jelly-leon` liggen; anders `validation_error`. Daarmee draagt de werker de grens
   uit ADR-0035 (kop "Grens"): vaste programma's, geen shell, argumentenlijst, geen uitvoerpad, invoer alleen uit de
   mediamap en de eigen mappen. De alleen-lezen mediamount blijft de laatste laag.
7. **Check `worker`.** De bewaker levert de check zelf (`IHealthBron`). Geen module met jobs: `healthy`, `nodig: false`.
   Anders alleen `healthy` met de tijd van de laatste geslaagde ping; zonder ping `unknown` met een vaste reden
   (`werker_start`, `werker_herstart`, `ping_mislukt`, `start_mislukt`, `gebruiker_ongeldig` of een `run_map_*`-woord) en
   het aantal herstarts. De algemene regel van de connector maakt een ping ouder dan 900 s `unknown`
   (`meting_verouderd`). In schema `Planner` zijn `werker` en `werker_reden` nu vaste woorden (patroon `^[a-z_]{1,40}$`);
   dat sluit het open punt uit ADR-0035.
8. **Netwerkklasse.** `WerkerSocket` stond als enige klasse op `Regels.NetwerkKlassen` (sinds S-G4-02 naast `LaneSocket`, ADR-0049). Ze kent alleen
   `UnixDomainSocketEndPoint` op een pad: een adres, poort, loopback, het eigen serveradres of link-local is ermee niet te
   bereiken (de eis uit ADR-0032 is daarmee bij constructie gedekt). De analyzertest toetst dat elke andere netwerkclient,
   ook in `Core.Werker`, JL0001 blijft.

## Gevolgen

- Met Quality aan draait op een gewone installatie (zonder Custom User) een werker; zonder module met jobs draait er niets.
- Met Custom User start de werker niet; de check en de planner zeggen `run_map_ontbreekt`.
- Zonder MediaGuard (zoals in de proeven) houdt de planner de werker fail-closed gepauzeerd, ook opnieuw na elke herstart;
  de check blijft dan `healthy` met reden `pauze`. De herhaalproef stuurt daarom zelf `hervat` vlak voor elke tool.
- De herhaalproef start de server als root met de standaardrechten; de bestaande proeven starten als de eigen gebruiker en
  raken deze weg niet.
- R-VEILIG: de nieuwe netwerkklasse en de processtart in `Core.Werker` horen bij de review van deze stap.

## Alternatieven

- *Eén laag (de dienst als kind van de server):* een wees van een tool komt bij PID 1 (dotnet) en blijft een zombie.
  Verworpen.
- *`PR_SET_PDEATHSIG` of een signaal vanuit .NET:* PDEATHSIG hangt aan de draad die het kind startte (in .NET een
  willekeurige draad), en .NET kent geen SIGTERM-API. Verworpen; de pijp en de stopvraag over de socket dekken beide.
- *Socket onder de cachemap als terugval:* een map die de app zelf kan aanmaken of die een koppeling kan zijn, haalt de
  eigendomscontrole onderuit. Verworpen.
- *Tini of een eigen init als PID 1:* vraagt een wijziging van de Dockerfile en het manifest. Niet nodig met de stam.
