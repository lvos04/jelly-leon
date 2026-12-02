# S-G3-14: bewijs per bevinding, verificatierun, feedback en onderdrukkingen (B03-055, JLT-34): testrapport

- **Datum:** 2026-12-02
- **Validatie:** Unit-getest; NIET GEVALIDEERD op de echte NAS. Plugintests als uid 568 met de eigenaarfixture, werkertests met pytest.
  Geen echte NAS, geen Emby, geen accounts.
- **Er was geen DOSSIER, verkenning of ontwerpnotitie;** de uitvoerder heeft de code zelf verkend.
- **Status:** B03-055 en JLT-34 staan op Bezig (Unit-getest).

## Wat is gebouwd

| Onderdeel | Waar |
|---|---|
| Bewijs per bevinding (Q5): tijdvensters, metingen, logfragment zonder pad, versies, drempels, probe-hash, vingerafdruk, spoorsleutels | `Modules/Quality/Detectie.Bewijs.cs`, `QualityModule.Bevindingen.cs` |
| Verificatierun +-10 s met `-threads 1` (niveau `verify`); uitkomsten `not_reproducible` en `storage_read_error` | `QualityDienst.cs`, `Detectie.cs`, werker `kwaliteit.py`, planner `quality.verify` |
| Feedback (Q6) met `Idempotency-Key` en `If-Match`; bereik bestand, serie of bibliotheek | `QualityModule.Feedback.cs`, `QualityController.cs` |
| Onderdrukkingen (Q9), export en import (Q12), migratie v6 (`qc_regels`, `qc_feedback`, `qc_detector`) | `QualityModule.cs` |
| Detector met precisie onder 0,8 na minstens 20 labels zakt naar aanwijzing; alleen de beheerder zet terug | `QualityModule.Feedback.cs` |
| Miniaturen (Q5b) uit (501, BG-24 niet genomen); Q8 alleen met `Quality.UserReports` (anders 501) | `QualityController.cs` |

## Keuzes en grenzen

- Het logfragment (en de `measurements` van Q2 tot en met Q5) gaat twee keer door een padgrendel: de werker vervangt het exacte
  bronpad, en `Detectie.Schoon` haalt daarna elk token met een `/` of `\` (pad, UNC, URL) en alles erna op de regel weg, plus een kale
  bestandsnaam met een media- of ondertitelextensie (met de woorden ervoor tot een `:`, `[`, `]` of aanhalingsteken). Liever te veel weg
  dan een titel lekken. Grens: een titel zonder separator en zonder bekende extensie in een foutregel wordt niet herkend.
- Gebeurtenissen (`media.quality_finding.confirmed`, `.dismissed`, `media.quality_suppression.changed`) dragen alleen ondoorzichtige
  verwijzingen (`finding_ref`, `suppression_ref`); de outbox weigert ruwe ID's.
- Onderdrukking geldt per detector en bereik. Niet-lege `params` geven 422 (ze worden nog niet toegepast).
- Serverlid `Episode.SeriesId` staat op de witte lijst van KwaliteitBron (ADR-0032).
- Het veld `note` van Q6 wordt gevalideerd maar niet bewaard (privacy).
- Bewijs, feedback en regels volgen de accountverwijdering (pseudoniem) en de export.

## Wat is getoetst

`KwaliteitBewijsTests.cs` (ca. 25 tests): bewijsinhoud zonder pad of titel, `Schoon`, Q5 403/404, verificatievenster, EIO naar
`storage_read_error`, verificatie die niet leest, feedback zonder `If-Match` (428) en met verouderde etag (412), herhaalde
`Idempotency-Key` geeft een rij, onderdrukking verbergt en is terug te draaien, bereik serie, serie zonder serie (422), Q9 zonder
auteur en met params (422), uitgesloten bibliotheek (403), Q5b 501/403, Q8 501, precisieverlaging na 20 labels en terugzetten,
precisie boven 0,8 blijft, schone bestanden geven geen hoog of middel, Q12 export en import, accountverwijdering.
Aangepast: `QualityFundamentTests` (schemaversie 6), `ModuleTests` (EventTypes), `OpenApiBouwer` (schema's), werker `test_kwaliteit.py`.

## Niet gedaan (VERSIE 2)

Miniaturen en Q8 zijn niet geimplementeerd (501); `args_redacted` zit niet in het bewijs; geen tweede run voor niveau-2-metingen en
ondertitelbevindingen; `t_s` in het logfragment is null; geimporteerde regels krijgen auteur `import`; params van onderdrukkingen.
