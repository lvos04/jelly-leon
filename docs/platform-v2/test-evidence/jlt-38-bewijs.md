# JLT-38: bewijs (deel pluginpagina en deel connector)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Unit-getest; Sim-getest; NIET GEVALIDEERD (echte NAS).

## Deel pluginpagina (S-G3-16, B03-057)
- Commits: 433a2db488 (pluginpagina Mediakwaliteit), 19f49fbe4f (ruff-herstel), ronde 2 802cfc159e.
- Browserproef in Chromium, Firefox en WebKit, Modern en Legacy, 360 en 1440 px tegen stock 12.4 met de plugin.
- Lokaal: plugintests 1344/1344 (exit 0); `bash tools/jelly-leon/test_forktools.sh` "620 passed" (ronde 2: "622 passed"), exit 0.
- CI: dispatch-run 1209 op 19f49fbe4f, alle jobs success na één herstart van een plugin-job. Bron: `S-G3-16/RAPPORT-A-BOUW.md`.

## Deel connector (S-G4-14 en S-G4-14-HERSTEL, B03-058)
- Commits: 6bba6a3213, e59522fd26 (S-G4-14); 1aea485f6e (S-G4-14-HERSTEL).
- Tests: QualityConnectorTests 9/9 en schematest op verboden velden (S-G4-14); na het herstel de volle plugin-suite 1512 passed, 5 skipped, exit 0.
- CI: snelle set runs 1258, 1260, 1261 success op e59522fd26; volledige run 1259 bleef op "waiting" (CI NIET AFGEROND op die commit). Bronnen: `S-G4-14/RAPPORT-A-BOUW.md`, `S-G4-14-HERSTEL/RAPPORT.md`.

## Niet gevalideerd / open
- NIET GEVALIDEERD (echte NAS).
- Clientmatrix en Hub-kaart volgen in golf 4 (niet in dit bewijs).
