# JLT-58: bewijs (deel Jelly Leon: kostengrenzen en pauze)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Sim-getest; NIET GEVALIDEERD (echte NAS); NIET GEVALIDEERD (hardware).

## S-G4-17 (B03-078)
- Commit: 01619b3e44 (F6-taaktypen in de planner, MediaGuard alleen lezen en connector voor de Hub).
- Tests: PlannerTests (o.a. BatchWachtrij_WeigertEenTaakBovenDeKostengrens; pauze bij een kijksessie en noodstop; overslaan van een bestand in encode); MediaGuardTests (0 aangeroepen MediaGuard-mutatieroutes).
- Lokaal (uid 568): volledige plugin-suite 798/798, exit 0; filter Segment 70/70; analysewerker 136 passed; `pytest -q tools/jelly-leon/tests` 553 passed.
- CI: run 831 failure op ac9be29b55 met de plugin-job groen (rood: runnerfout dind en een browser-time-out in de Emby-overnamejob). Bronnen: `S-G4-17/RAPPORT-A-BOUW.md`, `S-G4-17/RAPPORT-R-CLAUDE.md`.

## Niet gevalideerd / open
- NIET GEMETEN: de meting in het exclusieve meetslot (3 runs; gelezen bytes per item, CPU-s per mediaseconde per codecklasse, pauze binnen 5 s, seizoen van 200 afleveringen) is niet gedraaid (loadavg 12,84 en 6,10, grens 4).
- NIET GEVALIDEERD (echte NAS): budget op de NAS. NIET GEVALIDEERD (hardware): A310 en UHD 770; D08 open.
