# Eigen opslag voor aanbevelingen, export en terug naar stock

Module **Aanbevelingen** (`recommendations`) heeft sinds B03-033 een eigen SQLite-bestand:
`<DataPath>/jelly-leon/recommendations/recommendations.db`. Kijkgeschiedenis, hervatposities, favorieten,
likes, afspeellijsten, collecties, NFO's en media blijven bij Jellyfin. F2 schrijft daar nooit in.

## Tabellen

| Tabel | Inhoud | Account |
| --- | --- | --- |
| `rec_model_meta` | schemaversie van F2 | nee |
| `rec_user_settings` | voorkeuren en opt-ins per gebruiker | ja |
| `rec_feedback` | niet-interessant en duim, met provider-ID's en presentatiesleutel | ja |
| `rec_onboarding` | gekozen genres en titels | ja |
| `rec_interaction` | optionele interactielog (standaard uit) | ja |
| `rec_household` | nachtelijke momentopname van huishoudsignalen (B03-034); nooit in een export | ja |
| `rec_config_backup` | de oude `TypeOptions` van een bibliotheek vóór "Zet bovenaan" | nee |
| `rec_status` | stand van de stroomonderbreker voor wezen | nee |
| `rec_eval_run` | evaluatieruns (B03-035): alleen aggregaten (NDCG, recall, aantal deelnemers) | nee |

Elke migratie werkt vooruit. Een bestaand bestand krijgt eerst een gecontroleerde kopie
`recommendations.db.v<n>.<stempel>.bak` met een `.sha256` ernaast. Daarna draait de migratie op een werkkopie.
Na `PRAGMA integrity_check` vervangt die werkkopie het origineel met één hernoeming. Mislukt de migratie, dan
blijft het origineel byte-gelijk.

## Vergeten en UserDeleted

`POST /media/v1/recommendations/me/forget` wist de eigen rijen van de aanvrager in de vijf accounttabellen,
ook in de pre-migratiekopieën, en het cachebestand met de ranglijst. Staat het exportpseudoniem van de
aanvrager in de laatste beheerexport (`beheerexport.json`), dan verdwijnt dat bestand ook, net als bij Devices
en Quality. Staat de module uit, dan geeft de route
404 `not_found` (ADR-0030, besluit Z-19). `UserDeleted` doet hetzelfde voor het verwijderde account.

## Export en bewaartermijn

`POST /media/v1/recommendations/admin/backup` maakt een consistente kopie in `backups/`, zonder
`rec_interaction` en `rec_household`. Een manifest (`.json`) noemt tijdstip, vervaldatum, schemaversie, sha256 en aantallen per
tabel. F2 heeft geen geheimen, dus de export bevat er geen. Herstel: zet de module uit, zet het exportbestand
terug als `recommendations.db` en zet de module weer aan.

Er staan hooguit drie pre-migratiekopieën. Kopieën en exports verdwijnen na 30 dagen. Het onderhoud draait elk
uur, ook als de module uit staat. `POST /media/v1/recommendations/admin/copies/purge` wist ze allemaal direct.
De bestaande beheerexport en het wissen werken zoals bij Devices en Quality, via
`GET /media/v1/recommendations/export` en `POST /media/v1/recommendations/data/purge`. De beheerexport bevat
`rec_interaction` en `rec_household` nooit; het wissen maakt die tabellen wel leeg.

## Wezen en heraankoppelen

Na `ItemAdded` en `ItemRemoved` (gebundeld) en elk uur vergelijkt F2 de feedback- en onboardingtitels met de
bibliotheek. Een verdwenen titel koppelt opnieuw aan bij precies één item met dezelfde provider-ID's, anders met
dezelfde presentatiesleutel. F2 wist daarbij niets. Raken in één ronde meer dan 50 titels of meer dan 5 % tegelijk
wees, dan bevriest F2: geen wees-markering, status `degraded` met reden `orphan_surge` en een event
`media.recommender.degraded` met alleen een aantal. Komen de titels terug, dan vervalt de bevriezing. Zijn ze
echt weg, dan bevestigt de beheerder met `POST /media/v1/recommendations/admin/orphans/confirm`.

## Providervolgorde en terug naar stock

`POST /media/v1/recommendations/admin/provider-order` met `library_id` en `type` (`Movie` of `Series`) zet
"Jelly Leon" bovenaan `SimilarItemProviderOrder` van die bibliotheek. Dit is de enige schrijfactie van F2 buiten
de eigen database. Ze gebeurt alleen na deze expliciete beheerdersklik, via dezelfde weg als de
bibliotheekinstellingen van Jellyfin. De eerste klik bewaart de oude `TypeOptions` in `rec_config_backup`.

`POST /media/v1/recommendations/admin/uninstall-prepare` ("Verwijderen voorbereiden") zet elke bewaarde
`TypeOptions` byte-gelijk terug, leest terug en maakt een export. Een type dat er eerst niet stond, verdwijnt
weer. Een bibliotheek die niet meer bestaat, blijft onder `pending` staan. Daarna kan de plugin weg. Zie ook
[Terug naar stock](TERUG_NAAR_STOCK.md).

## Bewijs

De plugintests dekken het schema, de migratie met kopie en hash, vergeten, UserDeleted, export en herstel, de
bewaartermijn, heraankoppelen, de stroomonderbreker, de providervolgorde en de analyzerregel voor
`CollectionFolder.UpdateLibraryOptions` (ADR-0032). De controleruns van JLT-16 en JLT-17 op een wegwerpserver
staan in [EVIDENCE.json](EVIDENCE.json).
