# B03-021 · Watch Together op Jellyfin 12.x

WT-1 voegt groepsmetadata en diagnose toe aan de bestaande SyncPlay-server. De schakelaar `watch` staat standaard uit. In het Jellyfin-dashboard toont de pluginpagina de stand van de decorator. Bij een inactieve decorator en ingestelde gasten of een kinderprofiel wordt de melding rood, geeft `/connector/v1/health` de status `down` en verschijnt `media.watchgroup.degraded` in de outbox. Zet in dat geval in het Jellyfin-dashboard het SyncPlay-recht van gasten en kinderen op **Geen**. Zonder zulke accounts is de status bij dezelfde storing `degraded`.

## Groepen en persoonsgegevens

De plugin vervangt uitsluitend de bekende singletonregistratie uit `ApplicationHost` en geeft alle zeven leden van `ISyncPlayManager` door aan dezelfde upstream-instantie. Groep aanmaken, toetreden en verlaten leiden daarna tot een controle bij SyncPlay. Ook bij `SessionEnded` en elke 30 seconden controleert de module de groepen. Bij een serverstart sluit hij openstaande rijen uit de vorige serverinstantie. Het veld `detected_by` vermeldt welke controle het einde als eerste vaststelde. De waarden zijn `reconcile`, `session_ended` en `startup`. Een latere sessiemelding voor dezelfde groep levert geen tweede event op. De vastgelegde event-ID maakt het doorgeven van `media.watchgroup.ended` herhaalbaar na een onderbreking.

`/config/data/jelly-leon/watch/watch.db` bewaart het groeps-ID, het eigenaarspseudoniem, de begin- en eindtijd, de zichtbaarheid, het wachtbeleid en de stand van de eventmelding. De groepsnaam en de deelnemersnamen komen bij een verzoek uit de draaiende server. `UserDeleted` ontkoppelt de eigenaar in de actuele tabel, verwijdert de gastinstelling en laat Core de schrijflog inkorten. De sleutel voor het eigenaarspseudoniem staat in de geheimenmap. Beëindigde groepen worden standaard na zes uur opgeruimd, zodra het event is vastgelegd. De instelling heet `GroupRetentionHours`. Bewaarde migratiekopieën vallen onder het back-upbeleid van Core.

## API voor de aangemelde gebruiker

| Route onder `/media/v1/watch` | Gedrag |
| --- | --- |
| `GET /capabilities` | Rapporteert `decorator_active`, health en de beschikbare functies. In WT-1 staat privézichtbaarheid uit. |
| `GET /groups` | Pagineert de zichtbare groepen met de ETag van hun metadata. `limit` is standaard 50 en maximaal 200. |
| `GET /groups/{id}/diagnostics` | Toegang voor een aangetoond lid of een volwassen beheerder met zicht op de groep. Voor een niet-lid geven een bestaand en een onbekend groeps-ID dezelfde 404-fout. |
| `POST /telemetry` | Een groepslid meldt hooguit één driftvenster per 10 s (S-G3-04, B03-024 serverdeel). Zie "Telemetrie" hieronder. |
| `POST /admin/purge` | Een persoonlijke beheersessie, `Idempotency-Key` en `{"confirm":"WISSEN"}` zijn vereist. HTTP 202 bevestigt het wissen van groepsrijen, module-events en de modulesleutel. |

Op alle routes geldt de gemeenschappelijke grens van 1 MiB. De contracten en de geregistreerde afhankelijkheid van upstream staan in [OpenAPI](../openapi/jelly-leon-plugin.openapi.json) en [UG-F1-1](UPSTREAM_GEDRAG.md).

## Telemetrie en zaaien (S-G3-04)

`POST /media/v1/watch/telemetry` neemt één geaggregeerd driftvenster aan van een lid van een actieve groep: `group_id`, `window_id`, `window_started_at` (hooguit een dag van de servertijd), `window_s`, `samples`, `drift_ms` (`p50` ≤ `p95` ≤ `max`), `corrections`, `buffer_events`, `player` en `settings_seed`. Elk ander veld, zoals een titel of naam, geeft 422. Het antwoord is 204.

- **Herhaling.** De `Idempotency-Key` moet gelijk zijn aan `window_id`. Een herhaling geeft hetzelfde 204 met `Idempotent-Replay: true` en voegt geen tweede rij toe. Ook een melding van een andere sessie met dezelfde `window_id` blijft één rij per gebruiker en venster.
- **Snelheidsgrens.** Hooguit één melding per 10 s per gebruiker (de HMAC van het account), dus niet per apparaat: het DeviceId in de Authorization-header kiest de client zelf en telt niet mee (V-049). Een tweede melding binnen 10 s geeft 429 `rate_limited` met `Retry-After`. Een 429 wordt niet onder de Idempotency-Key bewaard: dezelfde `window_id` kan na het interval alsnog slagen. Een 404 (geen lid) wordt wel bewaard. `window_started_at` is RFC 3339 met verplichte `Z` of offset.
- **Geen lid.** Een niet-lid, ook een beheerder, krijgt dezelfde 404 als bij een onbekende groep. Staat de module uit, dan is het ook 404.
- **Opslag.** `wt_metric_agg` in `watch.db` bewaart alleen getallen, tijden en vaste woorden, met een HMAC van het gebruikers-ID (dezelfde sleutel als het eigenaarspseudoniem). Ruwe vensters blijven 30 dagen. Daarna worden ze per dag en groep samengevat in `wt_metric_dag` (zonder HMAC) en na 180 dagen verwijderd. `UserDeleted` wist de rijen met de HMAC van die gebruiker, ook in de migratiekopieën. De purge wist beide tabellen. De HMAC hoort bij de gebruiker en niet bij de sessie, zodat verwijderen mogelijk blijft.
- **Zaaien.** `features.sync_seed` in `GET /capabilities` volgt de pluginconfiguratie `WatchTogether.SyncSeed.Enabled` (standaard `true`; zonder leesbare configuratie `false`). `features.telemetry` is `true` zolang de decorator actief is. De waarden voor het zaaien zelf en de webkant komen met S-G3-24.
- **Diagnose (E9).** `GET /groups/{id}/diagnostics` bestond al sinds WT-1. De waarden `drift_ms` en `ping_ms` blijven `null` tot de koppeling tussen deelnemer en telemetrie is gebouwd (vervolgpunt).

## Uitzetten, verwijderen en terug naar stock

- **Module uit.** De vijf moduleroutes geven een aangemelde gebruiker 404. De oorspronkelijke dienst verzorgt `/SyncPlay/*` en `/GetUtcTime`. Bestaande moduledata volgt de bewaartermijn. Voor onmiddellijk wissen gebruikt een beheerder de purge terwijl de module nog aanstaat.
- **Plugin verwijderd.** Stop de eigen testserver, verwijder op een kopie de plugin-DLL en start zonder de plugin. SyncPlay wordt door Jellyfin geregistreerd. Het modulebestand, de pluginconfiguratie en de geheimenmap kunnen als restanten blijven staan.
- **Terug naar stock.** Gebruik een compatibele stockversie op een kopie van de configuratie zonder de DLL. De fork-image kan de meegeleverde DLL bij het starten opnieuw plaatsen. De pluginproef vergelijkt vóór en na de overgang ook favoriet, gezienstatus, beoordeling en hervatpunt van een synthetische gebruiker. Maak vóór de eerste inschakeling op de NAS een snapshot en de reguliere Jellyfin-back-up, volgens het herstelplan.

## Verificatie van WT-1

| Onderdeel | Proef |
| --- | --- |
| a | `plugin_proef.py` vergelijkt de 22 SyncPlay-operaties, `GET /GetUtcTime` en alle gerefereerde schema’s op stock, met de module aan en uit, en na verwijdering. |
| b | De upstream-implementatietest construeert zelf `SyncPlayManager`. De controllertest start via `JellyfinApplicationFactory` een eigen server. De server- en pluginjobs bouwen afzonderlijk. In deze opzet is de suite met een geladen en ingeschakelde plugin niet uitgevoerd. |
| c | Twee stockcontroles, de plugin en de terugkeer naar stock leveren een lijst en detailantwoord voor een niet-lege groep. Alleen het groeps-ID en `LastUpdatedAt` worden vervangen voordat de proef de antwoordbytes vergelijkt. |
| d | `watch_herhaal.py` doorloopt minimaal 50 keer een tweede `NewGroup`, uitloggen en herstarten van het serverproces. Per gebeurtenis controleert het script de actieve rijen, de eindreden en de overeenkomstige outboxmelding. De afzonderlijke plugintest simuleert dezelfde drie overgangen en laat de 30-secondencontrole een gemiste sessiemelding herstellen. |
| e | `WatchTogetherTests` forceert een inactieve manager en controleert health, capabilities en de outbox. `test_config_pagina.py` controleert de rode waarschuwing en het SyncPlay-advies op de dashboardpagina. |

De afzonderlijke DI-proef gebruikt de gebouwde upstream-assembly met een gesimuleerd sessie-, gebruikers- en bibliotheekbeheer. De normale registratie moet één oorspronkelijke singleton opleveren. De proef maakt daarmee twee groepen en controleert de actieve rij na de wissel en na vertrek. Met een reeds gebouwde upstream-revisie is deze proef als volgt te herhalen.

```sh
dotnet test plugins/JellyLeon.Plugins.sln -c Release \
  -p:JellyLeonSyncPlayAssembly="$PWD/Emby.Server.Implementations/bin/Release/net10.0/Emby.Server.Implementations.dll" \
  --filter 'FullyQualifiedName~WatchSamenstellingProef'
```

Het meetbewijs per onderdeel staat in [EVIDENCE](EVIDENCE.json). De baseline uit [B03-020](B03-020_WATCH_TOGETHER.md) en JLT-06 met echte apparaten hebben hun eigen meetstatus.
