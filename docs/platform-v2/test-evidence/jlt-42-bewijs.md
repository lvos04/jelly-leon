# JLT-42: bewijs (proberapport, regels en beheerpagina Apparaten)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Unit-getest; Sim-getest; NIET GEVALIDEERD (hardware).

## Deel proberapport (S-G4-05)
- Commits: b2513170be (probe-, advies- en opt-inroutes), ac9be29b55 (bodygrens 64 KiB in de pluginproef).
- Tests: DevicesProbeAdviesTests (geldig rapport opgeslagen; onbekende velden ook genest, verkeerde typen, onbekende enumwaarden, meer dan 200 resultaten en ongeldige measured_at geven 422).
- CI: runs 845-848 success op 50bcf6ee60 (bevat de commits); JLT-68 311/311. Bron: `S-G4-05/RAPPORT-A-BOUW.md`.

## Deel regels (S-G4-06)
- Commits: a79656e342, 2a5c54f610. Tests: DevicesRegelsTests (import met niet-passende effecten geeft 422; verruimende regels uit een import gaan terug naar voorgesteld). CI: run 922 success. Bron: `S-G4-06/RAPPORT-A-BOUW.md`.

## Deel beheer (S-G4-42)
- Commits: 8349f68c4b (pluginpagina Apparaten), b2d0ac6205 (ronde 2).
- Lokaal (uid 568): filter Devices (o.a. DevicesBeheerPaginaTests) 165/165, exit 0; OpenApiDrift 3/3; MediaGuard/BrowserTussenpersoon 62/62. Volle plugin-run: Failed 6, Passed 1596, Skipped 5, exit 1 (omgevingsgebonden bestandsrechten/tmpfs volgens de bouwer; door CI te bevestigen).
- Playwright-proef apparatenpagina_proef.py 141/141 in Chromium, Firefox en WebKit, Modern en Legacy, op een weggooibare stock-Jellyfin met de plugin.
- Bronnen: `S-G4-42/RAPPORT-BOUW.md`, `S-G4-42/RAPPORT-R2.md`.

## Niet gevalideerd / open
- NIET GEVALIDEERD (hardware): rapporten van echte clients volgen in S-G4-21, S-G4-25, S-G4-26 en S-G4-30.
- OPEN PUNT (I-2): apparaatklasse en gemeten mogelijkheden staan nog niet op de pagina (vervolgtaak).
