# JLT-47: bewijs (serverdeel afspeelregels)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Unit-getest; Sim-getest; NIET GEVALIDEERD (hardware).

## Serverdeel (S-G4-08, B03-067)
- Eindcommit: ba12a0a72c (HDR/DV-, audio- en ondertitelregels en de uitleg E5).
- Tests: DevicesAfspeelRegelsTests, negatief a t/m d.
- Lokaal: filter Devices 144/144, exit 0 (na opmaakfix Devices|OpenApi 151/151); JellyLeon.Lane.Tests 52/52; `pytest -q tools/jelly-leon/tests` 654 passed, exit 0. Volledig plugin-testbestand: Failed 5, Passed 1503, Skipped 5, exit 1 (4 eigenaarfixture-tests NIET GEDRAAID lokaal, 1 los herhaald zonder fout).
- CI: push-runs 1305-1307; volledige run 1308 bij afsluiten "waiting"; de commit valt onder de latere volledige run 1403 (zie boven). Bron: `S-G4-08/RAPPORT-A-BOUW.md`.

## Niet gevalideerd / open
- Geblokkeerd tot er een testbestand met licentie is: PGS/VobSub, TrueHD/DTS/Atmos en DV-profiel 7.
- NIET GEVALIDEERD (hardware): echte apparaten.
- Atmos-label niet gebouwd.
