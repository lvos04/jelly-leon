# JLT-45: bewijs (gedeeld GPU-budget, simulatie)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Sim-getest; NIET GEVALIDEERD (hardware).

## S-G4-04
- Eindcommit: 1058da4ee1 (gedeeld GPU-budget met MediaGuard, alleen lezen).
- Test: DevicesGpuBudgetTests.Simulatie_NooitBovenCapaciteitZolangEenGeschikteNodeRuimteHeeft (vol, leeg, gepauzeerd, onbereikbaar, andere node; two_gpu en a310_only). Negatieve eisen (a)-(f) zoals in de EVIDENCE-regel, met MediaGuardTests en de contracttest.
- Lokaal: filter Devices 125/125, volledige plugin-suite (uid 568) 1481 passed, 5 skipped, exit 0; Lane-tests 52/52; `test_forktools.sh` 650 passed.
- CI: volledige run 1300 stond bij afsluiten van de stap op "waiting"; de commit valt onder de latere volledige run 1403 (zie boven). Bron: `S-G4-04/RAPPORT-A-BOUW.md`.

## Niet gevalideerd / open
- Alleen simulatie. NIET GEVALIDEERD (hardware): echte A310 en UHD 770 (JLT-49).
