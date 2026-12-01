# Wijzigingen in Jelly Leon

## Onuitgebracht

- S-G3-04 voegt de telemetrieroute `POST /media/v1/watch/telemetry` (E10) toe voor Watch Together, met idempotentie op
  `window_id`, een grens van één melding per 10 s per gebruiker en apparaat en een bewaartermijn van 30 dagen (daarna
  daggemiddelden 180 dagen). `GET /media/v1/watch/capabilities` meldt `telemetry` en het nieuwe `sync_seed`
  (instelling `WatchTogether.SyncSeed.Enabled`). Alleen het serverdeel van B03-024; het webdeel is S-G3-24.
- S-G3-01 (B03-050) legt het fundament van Quality: versietabel `qc_schema` met kopie vóór elke migratie,
  `degraded` na een mislukte migratie, `down` en 0 scans bij een schrijfbare mediamount, een waarschuwing als de server zelf
  in de mediamappen schrijft, geen enkele analyzeruitzondering in Quality, en de routes Q1 (`QualityStatus`) en Q13
  (`GET/PUT /media/v1/quality/config`). Zie ADR-0041.
- KLEIN-109 zet de manifestvalidator in CI op
  `appstore-en-fork@a994c2a51f45b81b2c48c6533b0ccf51ba857f5a`.
  Deze versie verwerkt de aanvulling C-12 voor accounts, geheimnamen en kluisverwijzingen.
