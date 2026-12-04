# B03-011 Offline downloaden: serverdeel (S-G4-51)

Besluit Z-20. Het clientdeel (versleutelde opslag, quota, downloadoverzicht, offline kijken) zit in S-G4-52.

## Wat upstream al afdwingt (A-VERKEN)

| Eis | Upstream-gedrag | Register |
|---|---|---|
| Alleen aangemeld, met recht | `GET /Items/{itemId}/Download` heeft `[Authorize(Policy = Policies.Download)]`; het beleid is het gebruikersrecht `EnableContentDownloading` | UG-GEM-22, UG-GEM-23 |
| Kind en volwassen media | de actie zoekt het item per gebruiker: een item boven de grens geeft dezelfde 404 als een onbestaand item | UG-GEM-24 |
| Ingetrokken token | `AuthService.Authenticate` weigert een onbekende of ingetrokken token | UG-GEM-25 |
| Uitgezet account | dezelfde methode weigert een uitgezet account; uitzetten via het beleid trekt zijn andere tokens in | UG-GEM-25, UG-GEM-26 |
| Verlopen rechten | een ingetrokken recht werkt direct door op een bestaande token; tokens zelf verlopen niet vanzelf | UG-GEM-23 |

Er ontbreekt dus niets in de plugin: er is geen code toegevoegd en geen upstreamcode, beleid of gebruiker gewijzigd.
Wat wel is toegevoegd: de ankers (een upstream-sync die dit gedrag verandert faalt) en een proef.

## Proef

`python3 tools/jelly-leon/e2e/download_proef.py --image <image> --stock-image <image> --werkmap <map> --rapport <bestand>`
(wegwerpserver, synthetische media, via `.lokaal/stackslot`). Zeven controles: `mag_downloaden`, `kind_boven_grens`,
`token_ingetrokken`, `recht_ingetrokken`, `uitgezet_account`, `geen_token`, `kijkgegevens`. Uitkomst voor de fork-image met
plugin en voor stock 12.4 zonder plugin is gelijk (stockgedrag blijft dus onveranderd): `test-evidence/s-g4-51-download-proef*.json`.

## Open punt (geen bouw)

De statische stream (`/Videos/{id}/stream?static=true`, `/Audio/{id}/stream`) levert het bronbestand zonder het recht
`EnableContentDownloading`; zo werkt stock en spelers gebruiken die route. Afdwingen kan alleen met een upstreamwijziging
(corepatch in het patchregister) of door stockgedrag te veranderen. Niet gebouwd.

NIET GEVALIDEERD (hardware): echte telefoons; zie STAPPEN_P6.md, N-P6-09.
