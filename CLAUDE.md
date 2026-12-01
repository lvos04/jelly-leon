# CLAUDE.md: jelly-leon

Algemene regels: de CLAUDE.md van de werkmap (repo orchestrator).

## Wat dit is

Bestaande app, geen eigen dienst van het platform: fork van de Jellyfin-server 12.4 (.NET 10) met de plugin JellyLeon
(beheer, overname-assistent), de Emby-overnametool en een analysewerker. Upstream-mappen blijven ongewijzigd behalve
geregistreerde patches. De webclient komt als vastgezette build uit `jelly-leon-web`. Heeft géén enrollment bij de Hub;
de Hub praat via een adapter met openbare routes en een niet-admin-gebruiker.

## Mappen

- Upstream: `Jellyfin.*`, `MediaBrowser.*`, `Emby.*`, `src/`, `tests/`, `Jellyfin.sln`, `global.json`; wijzig niets zonder patchregistratie.
- `plugins/JellyLeon` (o.a. `Core/Overname/OvernameDienst.cs`), `tools/emby-overname` (`emby_overname/`, `e2e/`),
  `tools/analysewerker`, `tools/b03-harnas`, `tools/jl-rec-eval`.
- `tools/jelly-leon/`: forktools (`check_fork_consistency.py`, `patch_register_check.py`, `upstream_gedrag_check.py`,
  `contract_drift.py`, `web_bron.py`, `test_forktools.sh`, `test_plugins.sh`, `baseline.json`, `fork_paths.txt`).
- `deploy/` (`allinone`, `manifest`, `truenas`), `docs/platform-v2/` (o.a. `PATCHES.md` = patchregister), `docs/adr`, `docs/openapi`.

## Commando's (zoals de CI, `.forgejo/workflows/`)

- Forkregels (`jelly-leon-ci.yml`): `python tools/jelly-leon/check_fork_consistency.py`, `patch_register_check.py`,
  `upstream_gedrag_check.py --overzicht`, `contract_drift.py`, `bash tools/jelly-leon/test_forktools.sh`,
  `bash tools/jelly-leon/lint_forgejo.sh`; `ruff check --config tools/jelly-leon/ruff.toml tools/analysewerker`.
- Server: `dotnet restore Jellyfin.sln`, `dotnet build Jellyfin.sln -c Release --no-restore`,
  `dotnet test Jellyfin.sln -c Release --no-build`; SDK via `tools/jelly-leon/installeer_dotnet.sh`.
- Opmaak (`ci-format.yml`): `dotnet format --verify-no-changes`. Plugins: `bash tools/jelly-leon/test_plugins.sh`.
- Overname: `python -m pytest -q tools/emby-overname/tests`; B03-harnas: `python -m pytest -q tools/b03-harnas/tests`.
- Manifest: `jl-manifest validate --strict` op de pin `APPSTORE_COMMIT` in `jelly-leon-ci.yml`.

## Zwaar (stackslot)

Alles met dotnet (volledige upstream-testsuite, `ci-tests.yml`), de alles-in-één image met levenscyclustest, de
stock-client-smoketest, de Emby-overname-proef (echte Emby en stock Jellyfin 12.4 in containers) en het B03-harnas.
Via `.lokaal/stackslot nice -n 10 <cmd>`. Forktools, ruff en gerichte plugin-tests zijn lichter.

## Interfaces (deel 2 van het projectoverzicht)

- **Hub-adapter** (`ai-server-manager/.../adapters/jelly_leon.py`): alleen openbare routes en een niet-admin-gebruiker.
- **Emby-overname (harde eis):** schrijft kijkgegevens in Jelly Leon (`tools/emby-overname/emby_overname/jellyfin.py`,
  `zet_userdata`); akkoord via `OvernameDienst.cs`. Emby blijft strikt alleen-lezen (`emby.py`, alleen `GET`).
- **Gedeelde mediadataset:** media hier alleen-lezen gekoppeld (`deploy/manifest/jelly-leon.manifest.yaml`); MediaGuard schrijft.
- **Optionele viewer-sleutel** naar MediaGuard (na besluit BG-04). **Webclient:** vastgezette commit uit `baseline.json`.
- **Pins en kopieën:** contractkopie 1.3, validatorpin `APPSTORE_COMMIT` (ook vastgelegd in
  `tools/jelly-leon/tests/test_manifest_1_3.py`). Nooit lokaal aanpassen; bijwerken is een orchestratiestap (skill `contractkopie-pins`).
- Poort 8096 naar 30460, `/config` eigen dataset. De clients (`jelly-leon-clients`) praten met de server-API.

## Valkuilen

- Elke wijziging aan Emby-overname of kijkgegevens is risicovol en raakt de harde eis: alleen toevoegend, voor/na-bewijs, nooit tegen echte Emby.
- Upstream-sync merget nieuwe Jellyfin-tags (`upstream-sync.yml`); EF-migraties van upstream raken de kijkgegevens in `/config`.
- Publicatie naar het Forgejo-register gebeurt alleen bij een push op de standaardbranch (`publiceer_image.sh`).
- `VERSION` kan voor liggen op de laatste tag (hotfixbranch zonder tag); zie de skill `v1-hotfix-release`.
- Een volledige upstream-testrun is erg zwaar; draai gericht en meld wat niet gedraaid is.
- Alles alleen met simulators en CI-containers gevalideerd; geen echte NAS, Emby of accounts.

## CI-belasting (2026-11-30)

- Op een push naar `ccr-**` (en andere taakbranches) draait alleen de snelle set: forkregels, contract, manifest,
  webbron, plugins, `tools-snel` (overnametool en harnas: lint, unit, licentieguard), `ci-tests`, `ci-format` (ci-format en ci-compat niet bij
  alleen .md- of docs-wijzigingen).
- De zware jobs (server, image met levenscyclus/upgradeproef, stock-client-smoketest, Emby-overname-proef,
  B03-harnas) draaien bij een PR, een push naar `main`, `hotfix-*`, `sync/**` of `release/**`, tags en handmatig.
- **Afvinkroute:** definitief afvinken op ccr vereist een groene `workflow_dispatch`-run met de volledige set, of de
  groene PR. Een groene push-run op `ccr-**` alleen is niet genoeg. Start met
  `.lokaal/forgejo/ci.sh start jelly-leon ccr-c133d7a0-kuz1cv jelly-leon-ci.yml` en wacht daarna met
  `VOLLEDIG=1 .lokaal/forgejo/ci.sh wacht jelly-leon <getoonde tip-sha>`. Een handmatige run wordt niet door een
  latere push geannuleerd. Er is hier geen release.yml op Forgejo; dispatch nooit een releaseworkflow.
- `[skip ci]` alleen in commits zonder code- of configwijziging. `jelly-leon-ci.yml` heeft bewust geen padfilters:
  de forkregels toetsen ook `.md` en `docs/` (patchregister, UG-register, contracten).
