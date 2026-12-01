# ADR-0044 — B03-006: externe ID's met versie en zekerheid, correcties die een verversing overleven

- **Status:** Aanvaard (2026-12-01, S-G3-28). Serverdeel van B03-006; de beheer-UI volgt apart.
- **Werkpakket:** B03-006 (Metadata en anime-mapping; INVENTARIS: "onvolledig (versies, confidence, overrides)").
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/Metadata/MetadataTests.cs`
  (filter `FullyQualifiedName~MetadataTests`).
- **Bouwt voort op:** ADR-0018 (de ene planner), ADR-0032 (analyzer JL0001 en de server-ABI-witte lijst), Z-19 (module uit = 404),
  BG-17 (online metadata blijft aan; deze stap verandert niets aan de metadata-instellingen van de server).

## Context

Jellyfin bewaart per item alleen de laatste `ProviderIds` en de laatste seizoens- en afleveringsnummers. Een
metadataverversing overschrijft ze zonder geschiedenis. Een handmatige correctie bestaat niet. Bij anime met absolute
nummering (aflevering 13 = S02E01) komt het voor dat een bestand onder het verkeerde nummer valt.

Kijkgegevens hangen in 12.x aan het item-ID (`Emby.Server.Implementations/Library/UserDataManager.cs`,
`ResolveUserDataRow`: met terugval op elke rij van het item). Het item-ID volgt uit het pad, niet uit de nummers
(`Emby.Server.Implementations/Library/ResolverHelper.cs`: `item.Id = libraryManager.GetNewItemId(item.Path, item.GetType())`;
`LibraryManager.GetNewItemIdInternal` = MD5 van typenaam + pad). Een verversing die nummers verandert, verplaatst dus geen kijkgegevens. Het
risico zit in een plugin die zelf nummers of ID's terugschrijft in de bibliotheek of in `jellyfin.db`, en in twee
bestanden die op één aflevering uitkomen.

## Besluit

1. **Eigen opslag, nooit terugschrijven.** Module `metadata` (eigen schakelaar, standaard uit) bewaart alles in
   `jelly-leon/metadata/metadata.db`. De module schrijft niets in de bibliotheek, de metadata, `jellyfin.db` of de
   kijkgegevens en roept MediaGuard niet aan (geen afhankelijkheid van `MediaGuardClient` of `IMediaGuardVervoer`). Een
   correctie geldt binnen de module. Daardoor overleeft ze elke verversing: de server weet er niets van en kan haar dus
   niet overschrijven. `MetadataBibliotheek` is de enige plek die de server leest. JL0001 kent daar alleen lezende leden
   (`ILibraryManager.GetItemById/GetItemList/ItemAdded/ItemUpdated`, `BaseItem.Id/ProviderIds/ParentIndexNumber/IndexNumber`,
   `Episode.SeriesId`, `Series.DisplayOrder`, `InternalItemsQuery`).
2. **Versie en zekerheid.** Elke nieuwe waarde van een provider-ID of afleveringskoppeling krijgt een nieuwe versie.
   Dezelfde waarde werkt alleen `gezien` bij. Zekerheid: eerste waarneming 0,8; een gewijzigde waarneming 0,5; een
   correctie 1,0. De afleveringskoppeling is `{season, episode, absolute}`. Staat de serie op `DisplayOrder = absolute`,
   dan is `IndexNumber` het absolute nummer en zijn seizoen en aflevering leeg.
3. **Conflicten.** Wijkt een waarneming af van een correctie of van de vorige waarneming, dan komt er één open conflict
   per item en veld (een volgende afwijking werkt het bij). De beheerder kiest `keep_correction` (de correctie blijft) of
   `accept_observed` (de correctie vervalt). Een correctie op een veld handelt een open conflict op dat veld af.
4. **Geen twee bestanden op één aflevering.** Een afleveringscorrectie die binnen de serie al bij een ander item hoort
   (zelfde seizoen+aflevering of zelfde absolute nummer, als correctie of als laatste waarneming), krijgt 409
   `episode_taken`. Heeft een ander item alleen de nummering die de correctie mist (bijvoorbeeld waarneming
   `{null, null, 13}` tegen correctie `{2, 1}`), dan is een botsing niet uit te sluiten: 409 `episode_numbering`, en de
   beheerder geeft beide nummeringen. Alleen items die de server nog kent tellen mee. Rijen van een verdwenen item (bijvoorbeeld
   een vervangen bestand met een nieuw item-ID) blijven staan, maar blokkeren niets; er wordt niets gewist.
5. **Vertraagde achtergrondscan via de ene planner.** `MetadataScan` volgt `ItemAdded`/`ItemUpdated` (alleen met de module
   aan), wacht 10 minuten na een signaal en vraagt dan `BatchPlanner.Mag("metadata.scan")` (kostenklasse `CpuLicht`), vóór
   elk item en elke pagina opnieuw. Mag het niet, dan blijft de wachtrij staan en vraagt de scan het over een minuut opnieuw.
   Eén keer per dag een volledige ronde in pagina's van 200. Geen eigen planner, venster of werker.
6. **Routes** (additief in `docs/openapi/jelly-leon-plugin.openapi.json`; alleen beheerders, anders 403; module uit = 404):

   | Route | Methode | Antwoord | Fouten |
   |---|---|---|---|
   | `/media/v1/metadata/items/{itemId}` | GET | `MetadataItem` | 404 onbekend item |
   | `/media/v1/metadata/items/{itemId}/corrections` | POST (Idempotency-Key) | `MetadataItem` | 409 `episode_taken` of `episode_numbering`, 422 |
   | `/media/v1/metadata/conflicts?status=open\|resolved&cursor=&limit=1..200` | GET | `MetadataConflicten` | 422 |
   | `/media/v1/metadata/conflicts/{conflictId}/resolve` | POST (Idempotency-Key) | `MetadataConflict` | 404, 409 `no_correction`, 422 |

   `GET .../items/{itemId}` legt bij het lezen meteen de actuele waarneming vast in metadata.db (eigen opslag, idempotent:
   dezelfde waarde werkt alleen `gezien` bij). Dat is dezelfde `Neem` als de scan; de server wordt alleen gelezen.

   Verzoek `MetadataCorrectieVerzoek`: `{field: "episode" | "provider:<Naam>", value?, reason}`. Een `value` die
   ontbreekt of null is, wist de correctie. `episode` mag alleen op een aflevering van een serie.
7. **Schema metadata.db** (één migratie):

   | Tabel | Sleutel | Kolommen |
   |---|---|---|
   | `externe_ids` | item, provider, versie | waarde, zekerheid, gezien |
   | `afleveringen` | item, versie | serie, waarde (JSON-koppeling), volgorde, zekerheid, gezien |
   | `correcties` | item, veld | waarde, serie, gebruiker, reden, gemaakt |
   | `conflicten` | id; uniek (item, veld) zolang open | waargenomen, vorige, status, gemaakt, afgehandeld, gebruiker, besluit |

   Persoonsgegevens: alleen het account-ID van de beheerder in `correcties` en `conflicten`. Bij verwijderen wordt dat
   `verwijderd`; de correctie en het besluit blijven. Export pseudonimiseert de kolom `gebruiker`.

## Gevolgen

- De segmentenmodule (S-G2-42) leest de nummers van Jellyfin zelf. Een correctie hier verandert die niet, dus een
  herberekening van segmenten is niet nodig. Wil men dat segmenten de gecorrigeerde koppeling volgen, dan is dat een
  aparte keuze.
- Clients en de Jellyfin-API zien de correctie niet. Ze is een beheer- en reviewlaag. Terugschrijven naar Jellyfin is
  bewust niet gebouwd: dat zou de harde eis raken.
- Een provider-ID dat bij een verversing verdwijnt, houdt zijn laatste versie. Markeren als verdwenen volgt pas als het
  echt voorkomt.
- **NIET GEVALIDEERD (echte NAS):** alleen getest met een synthetische testserie zonder echte media (BG-37). Het corpus
  heeft geen serie met absolute nummering. Echte anime-bibliotheek en metadatabronnen: zie STAPPEN_P6.md, N-P6-09.

## Beheerpagina (S-G3-29)

De suggesties staan op de pluginpagina "Metadata-suggesties" (`JellyLeonMetadata`, bereikbaar via de pagina Jelly Leon).
De pagina draait in de browser van de beheerder, gebruikt alleen de routes van deze module en toont wat die leveren.

- Per suggestie: huidige waarde en suggestie, elk met bron en zekerheid. Een eigen wijziging is gemarkeerd als "eigen"
  en vervalt pas na een tweede, bevestigende klik op Aannemen.
- Aannemen stuurt `accept_observed`. Afwijzen stuurt `keep_correction` als er een eigen wijziging is; anders legt het de
  huidige waarde vast als eigen wijziging, zodat een volgende verversing hem niet meer verandert. Het item in Jellyfin
  verandert niet.
- Toestanden: laden, leeg, fout, geen rechten (401 of 403) en module uit. Bij een uitgeschakelde module vraagt de pagina
  alleen de modulelijst op en doet ze geen verzoek naar de metadataroutes.
- Beperking: de upstream-route voor pluginpagina's (`/web/ConfigurationPage`) is niet afgeschermd, dus de pagina-HTML is
  voor iedereen op te halen. De webclient stuurt een niet-beheerder terug naar de startpagina en de routes geven 403.
  Een 403 op de pagina zelf vraagt een patch op de kern en is niet gedaan.
- Bewijs: `tools/jelly-leon/e2e/metadatapagina_proef.py` (Chromium, Firefox en WebKit tegen stock Jellyfin 12.4).
