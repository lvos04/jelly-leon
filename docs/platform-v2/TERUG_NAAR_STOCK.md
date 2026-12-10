# Terug naar stock met Devices en Quality

Een beheerder leest de schakelstanden met `GET /media/v1/modules` en zet een
module uit via `PUT /media/v1/modules/{slug}`. Uitzetten stopt het verzamelen.
De beheerexport en de wisactie blijven bereikbaar voor een persoonlijke
beheerderssessie, ook nadat de module is uitgezet.

| Module | Eigen tabellen die na uitzetten bewaard blijven | Na de wisactie |
| --- | --- | --- |
| Devices | `instellingen`, `playback_sessions` in `data/jelly-leon/devices/devices.db` | Beide tabellen zijn leeg. De bewaartermijn valt terug op 30 dagen. |
| Quality | `instellingen`, `findings`, `suppressions`, `scans` in `data/jelly-leon/quality/quality.db` | Alle vier tabellen zijn leeg. De bewaartermijn valt terug op 90 dagen. |

## Exporteren, controleren en wissen

1. Zet de module uit als het verzamelen moet stoppen. Gebruik voor `{slug}`
   de waarde `devices` of `quality`.
2. Download `GET /media/v1/{slug}/export` en bewaar de originele JSON-bytes.
   De export bevat tijdstip, modulenaam, schemaversie, rijen en aantallen per
   tabel. Accountverwijzingen zijn per module gepseudonimiseerd. Vergelijk de
   SHA-256 van het gedownloade bestand met de ETag, zonder de aanhalingstekens.
3. Stuur `POST /media/v1/{slug}/data/purge?dry_run=true` met een
   `Idempotency-Key` (UUID) en de JSON-body
   `{"export_sha256":"<sha256-van-het-bestand>"}`. Controleer de aantallen en
   `applied: false`. Zonder queryparameter geeft de route ook dit voorbeeld.
4. Bevestig met dezelfde body, `dry_run=false` en een nieuwe
   `Idempotency-Key`. Een antwoord met `applied: true` geeft de aantallen
   gewiste rijen. Herhaal bij een onderbroken verbinding hetzelfde verzoek
   met dezelfde sleutel om het bewaarde antwoord op te vragen.

De server bewaart per module de laatste export als `beheerexport.json` naast
de moduledatabase en leest het bestand na het schrijven terug. Een volgende
export vervangt dat bestand. Bij het wissen vergelijkt de server zowel het
opgeslagen bestand als de actuele rijen met de opgegeven hash. Het UTC-tijdstip
in de export mag hoogstens 24 uur oud zijn. Verificatie en verwijdering delen
één SQLite-schrijftransactie. Een gewijzigde rij vraagt ook bij gelijke
aantallen een nieuwe export. Een fout in een van de tabellen draait de
hele verwijdering terug.

Een aangemelde gebruiker zonder beheerrecht krijgt HTTP 403. Een ontbrekend,
verlopen of beschadigd archief geeft HTTP 409 met `details.reason`
`export_required`. Bij gewijzigde gegevens geeft HTTP 409 de reden
`export_changed`. Een schemawijziging of een onverwachte nevenwijziging
tijdens het wissen leidt eveneens tot weigering.

## Restanten op de testkopie

Na het wissen blijven het lege moduleschema, de beheerexport en eventuele
bestaande migratiekopieën aanwezig. SQLite beheert zelf zijn volgnummer in
`sqlite_sequence` en de bestanden `-wal` en `-shm`. De module bewaart
herhaalantwoorden per verzoek in `jelly-leon/{slug}/beheerherhaling.db`
onder de cachemap. De idempotentielaag herkent verzoeken gedurende 24 uur
en ruimt verlopen antwoorden op bij het volgende wis- of voorbeeldverzoek.
De gedeelde kerndatabase, de andere module, de bibliotheek, de kijkgegevens
en de MediaGuard-voortgang vallen buiten de wisactie.

De paden onder `data/` zijn relatief aan de configuratiemap. De pluginbundel
staat onder `plugins/JellyLeon_<versie>/`. De schakelstanden staan in
`plugins/configurations/Jellyfin.Plugin.JellyLeon.xml`. Ook de kernopslag,
de geheimenmap en de versieaanduiding `jelly-leon/datamap-versie` blijven
aanwezig. De afzonderlijke `UserDeleted`-afhandeling beheert de
persoonsgegevens van één verwijderd account.

Bewaar de koude kopie en de gedownloade exports. Op een afzonderlijke,
gestopte testkopie kan de beheerder daarna de pluginbundel en de eigen
data- en cachemap van de gekozen module weghalen. De integrale
JLT-61(c)-proef vergelijkt vervolgens de kijkgegevens per gebruiker, de
mediamap en de restanten, en controleert het afspelen met stock.

## Toegestane wijzigingen in de Jellyfin-database

`tools/b03-harnas/toegestaan-modules.json` bevat een leeg object. Devices
schrijft zijn afspeelsessies in de eigen opslag. Quality schrijft daar zijn
bevindingen, onderdrukkingen en scangegevens. Voor beide modules zijn dus nul
extra kolomuitzonderingen op de stockdatabase verantwoord. Watch Together (B03-022) schrijft zichtbaarheid,
uitnodigingen en audit ook alleen in de eigen opslag en wijzigt nooit UserPolicy (de kinderregels van B03-023 lezen
alleen; de verzorgerlijst `WatchTogether.KidGuardians` staat in de pluginconfiguratie en verdwijnt met de plugin); de lijst blijft daarom leeg en mag
nooit de tabellen Users, Permissions, Preferences of AccessSchedules bevatten (bewaakt door `test_diffrun.py`). De standaarduitzonderingen
van het vergelijkingsharnas blijven zichtbaar in het meetrapport.

Bij `b03h diffrun --alle-modules` leest het harnas de modulelijst van systeem B,
zet iedere uitgeschakelde module aan en leest de standen terug. Het rapport
noemt de actieve modules en de aantallen gemeten gebruikers en items. Een lege
bibliotheek, een ontbrekende proefgebruiker of een lege modulelijst breekt deze
meting af.

## Aanbevelingen

Aanbevelingen (B03-033) heeft een eigen database, kopieën en exports onder de eigen module- en cachemap.
Heeft de beheerder Jelly Leon bovenaan de Similar-volgorde gezet, voer dan eerst
`POST /media/v1/recommendations/admin/uninstall-prepare` uit. Dat zet de oude `TypeOptions` byte-gelijk terug en
maakt een export. Controleer dat `pending` leeg is. Wis daarna eventueel de kopieën met
`POST /media/v1/recommendations/admin/copies/purge`. Kijkgegevens en media zijn nooit door F2 gewijzigd.
[Werking](B03-033_AANBEVELINGEN_OPSLAG.md)

## Proef terug naar stock (golf 2, alle modules)

`tools/jelly-leon/e2e/plugin_proef.py` doorloopt dit pad op een wegwerpkopie met de modules Devices, Quality,
Watch Together, Aanbevelingen en Segmenten. Aan het eind van run B klikt de beheerder "Jelly Leon bovenaan" voor de
filmbibliotheek. Dat wijzigt de Similar-volgorde in de `options.xml` van die bibliotheek. Daarna zet de proef de
module uit en roept `uninstall-prepare` aan. `pending` moet leeg zijn en `options.xml` moet byte-gelijk zijn aan de
stand van vóór de klik. Run D start de stock-image op een kopie van dezelfde datamap zonder `plugins/JellyLeon_*`.
Naast de bestanden van stock mogen dan alleen deze restanten staan: `data/jelly-leon/`,
`plugins/configurations/Jellyfin.Plugin.JellyLeon.xml`, `jelly-leon/datamap-versie` en logbestanden. Instellingen
van de server die tussen de twee stock-controleruns gelijk zijn, moeten in run D byte-gelijk zijn. De
kijkgegevens van de proefgebruiker en de Jellyfin-antwoorden moeten gelijk zijn aan stock.
Segmenten trekt zijn eigen publicaties in bij het uitzetten van de module (ADR-0037). Zet daarom elke module uit
voordat je de plugin verwijdert.

## Integrale proef op de eindimage (JLT-61 deel c, S-P6-30, 2026-12-10)

`tools/jelly-leon/e2e/terug_naar_stock.py` doorloopt het hele pad in één run op lokale wegwerpcontainers met
synthetische testmedia. De proef start `jelly-leon:p6` als 568 op een lege datamap, maakt vijf gebruikers met
kijkgegevens en zet alle modules aan die de plugin zelf meldt. Elke module met een instellingenroute legt een instelling
vast en Quality plant een scan. Daarna zet de proef alle modules uit en wist ze, waar de image dat aanbiedt, de
modulegegevens na een verse export. Op een koude kopie zonder pluginbundel start de stock-image 12.4. Het commando:

```
python3 tools/jelly-leon/e2e/terug_naar_stock.py --image jelly-leon:p6 --stock-image "$JL_RUNTIME_IMAGE" \
  --expected-version 12.4.0 --werkmap "$WERK" --report "$WERK/terug-naar-stock.json"
```

Gemeten op 2026-12-10: 37 van 37 controles, exitcode 0. De kijkgegevens van alle vijf gebruikers waren vóór en na
gelijk (sha256 per gebruiker). Stock speelde de film met Direct Play en de wav via transcode af, en de mediamap bleef
byte-gelijk. Met `--negatief hervatpunt` of `--negatief restant` geeft de proef exitcode 1, en dat is ook gemeten.
[Meetrapport](test-evidence/s-p6-30-terug-naar-stock.json)

| Module | Na "uit" | Na "gegevens verwijderen" | Restant op de kopie |
| --- | --- | --- | --- |
| Devices | instellingen 1 rij | exporttabellen leeg | lege `devices.db`, `beheerexport.json` |
| Quality | instellingen 1, `qc_file` 1, `qc_aanvragen` 1 | exporttabellen leeg | `qc_schema` (9 schemarijen), `beheerexport.json` |
| Aanbevelingen | instellingen 1 rij | exporttabellen leeg | `rec_model_meta` (4) en `rec_status` (1), `beheerexport.json` |
| Live-tv, Metadata, Segmenten, Ondertitels, Watch Together | gegevens blijven | geen generieke wisactie in deze image | de eigen map onder `data/jelly-leon/` |

De wisactie leegt alleen de tabellen die in de export staan. Schemabeheer, zoals `qc_schema`, `rec_model_meta` en
`rec_status`, blijft staan. Voor de vijf modules zonder generieke wisactie haalt de beheerder de eigen map onder
`data/jelly-leon/<slug>/` met de hand weg op een gestopte kopie, nadat hij die kopie heeft bewaard. De proef keurt elk
bestand met een spoor van de plugin af dat niet onder `data/jelly-leon/`,
`plugins/configurations/Jellyfin.Plugin.JellyLeon.xml`, `jelly-leon/datamap-versie`, `log/` of de cachemap
`jelly-leon/` valt. Ook een tabel in `jellyfin.db` die een verse stockserver niet aanmaakt, telt als fout. Beide
lijsten waren in deze run leeg.

NIET GEVALIDEERD (echte NAS): echte bibliotheek en echte datamap (N-P6-09, N-P6-12). De terugzetproef met een
ZFS-snapshot op de NAS staat nog open.
