# JLT-41: bewijs (serverdeel geleerde profielen)

Samenvatting van bestaand bewijs (Gate P4, punt 2). Geen nieuwe meting of testrun: alle cijfers komen uit de genoemde bewijstekst in `docs/platform-v2/EVIDENCE.json` en de ketenrapporten (lokale map `.lokaal/ketens/`, niet in deze repo). Volledige CI-set: run 1403 success op f4f3b3602d (bron: `GATE-P4/RAPPORT-A-GATE.md` §0); alle hieronder genoemde commits zijn voorouders van f4f3b3602d (`git merge-base --is-ancestor`).

Status: Bezig. Validatie: Unit-getest; NIET GEVALIDEERD (hardware).

## Serverdeel (S-G4-06, B03-066)
- Commits: a79656e342 (geleerde profielen per apparaat met bevestiging), 2a5c54f610 (regeltellingen in het importvoorbeeld).
- Tests in DevicesRegelsTests, negatieve proeven: (a) een verruimende regel wordt nooit actief zonder bevestiging, ook niet via import; (b) afwijzen of intrekken geeft bij het volgende advies het eerdere profiel; (c) een officiële app zonder opt-in krijgt geen enkele regel; (d) een kind kan niet bevestigen (403 kid_profile); (e) na UserDeleted 0 rijen met de sleutel van de gebruiker. Eigenschapsproef I1: willekeurige reeksen zonder bevestiging leveren nooit verruiming.
- Lokaal (uid 568): filter Devices 54/54 en filter PluginGrensTests|Devices 61/61, exit 0; OpenApiDrift 3/3; `pytest -q tools/jelly-leon/tests` "578 passed", exit 0.
- CI: volledige run 922 (jelly-leon-ci.yml, workflow_dispatch) success op tip 9f75fdc68b, die beide commits bevat. Bron: `S-G4-06/RAPPORT-A-BOUW.md`.

## Niet gevalideerd / open
- NIET GEVALIDEERD (hardware): client- en apparaatdeel volgen in S-G4-21, S-G4-22 en S-G4-30.
- Met minder dan 20 waarnemingen is dit een smoke-gate, geen meting.
