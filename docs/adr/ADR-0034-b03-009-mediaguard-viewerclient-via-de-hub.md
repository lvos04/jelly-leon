# ADR-0034 — B03-009: MediaGuard-viewerclient via de Hub, zonder sleutel in Jelly Leon (BG-04)

- **Status:** Aanvaard (2026-11-11). Vult ADR-0021 aan en vervangt daarvan besluit 2 ("de sleutel wordt in Jelly Leon
  zelf ingevoerd").
- **Werkpakket:** B03-009 (gate golf 1, deel viewerclient) en B03-010 (deel `IsKid`); contract 1.3 §2.3 regels 2–3,
  conformiteitsrij C1.3-JL-08.
- **Bewijs:** `plugins/JellyLeon/tests/…/Core/MediaGuardTests.cs` (xunit, nagebootst vervoer) en de pluginproef
  `tools/jelly-leon/e2e/plugin_proef.py` (health met de nieuwe controle). Unit-getest en Sim-getest; echte Hub en echte
  MediaGuard NIET GEVALIDEERD.

## Context

- Bouwplan §10.5 en §11 (rij B03-009), ADR-0021 en contract 1.3 §2.3 beschrijven een eigen MediaGuard-sleutel met rol
  viewer, ingevoerd in Jelly Leon zelf, "alleen na besluit BG-04".
- De gebruiker heeft BG-04 anders beslist (`B03_BESLUITEN.md`, vastgelegde antwoorden): de sleutel loopt **via de Hub**.
  De Hub beheert de alleen-lezen sleutel in de eigen kluis; Jelly Leon krijgt alleen wat nodig is, bij voorkeur zonder
  sleuteloverdracht (Jelly Leon vraagt de MediaGuard-gegevens via de Hub met een dienst-JWT). Tot dan: `mediaguard: onbekend`.
- Contract 1.3 kent geen route waarmee Jelly Leon MediaGuard-gegevens bij de Hub opvraagt, en Jelly Leon kan zelf geen
  dienst-JWT krijgen: de plugin controleert alleen dienst-JWT's van de Hub (JL4, ADR-0031) en ondertekent eigen antwoorden.
- De standaard van het contract bij een open BG-04 is: geen sleutel in Jelly Leon, MediaGuard-status daar `onbekend`.

Plan, contract en besluit spreken elkaar dus tegen. De veiligste lezing die het besluit van de gebruiker volgt: geen
sleutel in Jelly Leon, en niets raden over een Hub-route die nog niet bestaat.

## Besluit

1. **Geen MediaGuard-sleutel in Jelly Leon.** Er is geen invoerveld, geen instelling en geen bestand in de geheimenmap
   voor een MediaGuard-sleutel. De plugin kent ook geen MediaGuard-adres.
2. **Eén client achter één vervoergrens.** `Core/MediaGuard/MediaGuardClient` is de enige plek die MediaGuard-gegevens
   leest. Hij praat alleen met `IMediaGuardVervoer` ("via de Hub"). De standaardregistratie is `GeenMediaGuardVervoer`:
   geen enkele aanroep, status `onbekend`, reden `geen_route_via_hub`. Er is bewust **geen** HTTP-vervoer gebouwd; dat
   komt pas als het contract de Hub-route en het bewijs (dienst-JWT) vastlegt. Niets wordt nagebootst.
3. **Rolcontrole, fail-closed.** Zodra er vervoer is: `GET /api/v1/auth/me` bij de eerste ronde en daarna elke 60 minuten
   (`LinkCheckMinutes`). Alleen precies `viewer` is goed. Elke andere rol (operator, admin, leeg, andere schrijfwijze)
   geeft status `geweigerd`; tot de volgende rolcontrole volgt geen enkele andere aanroep.
4. **Routewitte lijst** (`MediaGuardWitteLijst`): alleen GET-routes en het niet-muterende `POST /api/v1/audio/inspect`.
   `/api/v1/app/control` en elke andere muterende route staan er niet op en zijn niet aan te roepen: de client neemt
   alleen routes uit de lijst aan.
5. **Veldenwitte lijst per route.** Van een antwoord worden alleen genoemde, enkelvoudige velden overgenomen:
   - `auth/me`: `role`;
   - `mediaserver/status`: `kind`, `url`, `connected`, `hold.active`, `subtitles.source|nl_wanted|nl_auto|missing` —
     nooit `sessions`, `hold.reason`, `actions`, `tests` of `last` (daar staat wie wat kijkt);
   - `app/status`: `encoder.reachable`, `encoder.lanes[].lane|running|slots|paused`.
     Vorm nagelezen in de bron van MediaGuard (`apps/core/mediaguard/mobile.py`, alleen lezen): `lane` is `gpu` of
     `cpu`, `running` is een aantal lopende encodes, `slots` een aantal, `paused` waar/onwaar.
   De overige routes uit het plan (`encoding/resources`, `encoding/capabilities`, `mediaserver/subtitles/missing`,
   `policy/effective`, `recovery/transactions/{id}`, `audio/inspect`) staan op de lijst met een **lege** veldenlijst en
   zijn daardoor nog niet bruikbaar: het plan noemt hun velden niet, en raden is hier een privacyrisico.
6. **Ruwe antwoorden** worden nooit gelogd of bewaard. In het geheugen staat alleen het gefilterde beeld (`MgBeeld`);
   er is geen tabel en geen bestand voor. Antwoorden die geen 200 zijn, leeg zijn, groter dan 1 MiB zijn of geen geldige
   JSON zijn, tellen als `onbereikbaar`.
7. **Eén poller** (`MediaGuardPoller`) in Core: `app/status` elke 20 seconden (`PollSeconds`), `mediaserver/status` samen
   met de rolcontrole. Zonder vervoer stopt de poller na één ronde.
8. **Health.** De connector krijgt de controle `mediaguard`: `ok` → `healthy`, `geweigerd` → `degraded`, anders
   `unknown` als een actieve module batchwerk heeft en `healthy` als geen module MediaGuard nodig heeft. Het detail
   bevat alleen `nodig`, `koppeling` en `reden`.
9. **Batchwerk** (B03-018) mag alleen bij status `ok`. `onbekend`, `geweigerd` en `onbereikbaar` betekenen: geen batch.
   Eén uitzondering staat in ADR-0018 (kop Besluit, Stilstand): alleen met `JELLY_LEON_ONTWIKKELMACHINE=1` is `onbekend`
   geen stilstand. De image zet die vlag niet; zonder de vlag geldt dit punt onverkort.
10. **Kinderprofielen (B03-010 en B03-017).** BG-03, optie 1, genomen op 27 november 2026. Bij de eerste beoordeling
    van een Jellyfin-account met een leeftijdsgrens, geblokkeerde tags of een toegangsschema legt `KidPolicy` een
    voorstel vast. Dat gebeurt bij een plug-insessie of wanneer de beheerder de profielstatus opvraagt. Een open
    voorstel telt direct als kind, ook als het oorspronkelijke signaal verdwijnt. Een beheerder bevestigt het
    account als kind of volwassene. Elke volgende plug-insessie gebruikt die keuze. De Jellyfin-beperkingen op
    het account blijven van toepassing. De Hub-rol `kind` krijgt op de connector altijd 403 `role_kind`.

### Een kinderprofiel beoordelen

1. Meld aan met de persoonlijke Jellyfin-sessie van een volwassen beheerder. Kies het account in het gebruikersbeheer
   en vraag `GET /media/v1/privacy/kid-profiles/{id}` op met zijn Jellyfin-ID. Het antwoord bevat `status`, `is_kid`
   en de kop `ETag`. Bij `geen_voorstel` telt het account als volwassene. Bij `voorgesteld` geldt de kinderbescherming.
2. Stuur `POST /media/v1/privacy/kid-profiles/confirm` met de account-ID in `user_id` en een expliciete boolean
   `is_kid`. Stuur de ontvangen ETag als `If-Match` en een nieuwe UUID als `Idempotency-Key`.
   Een antwoord met `bevestigd_kind` of `bevestigd_volwassene` legt de keuze voor dit account vast.
3. Een beheerder kan de keuze later herzien. Bij 412 heeft een ander de keuze gewijzigd. Lees dan de huidige status
   en ETag opnieuw. Voor een herhaling van hetzelfde verzoek gebruikt de beheerder dezelfde idempotentiesleutel.

Een sessie zonder beheerrecht, een kinderprofiel en een API-sleutel krijgen op beide routes 403. Een beheerder met
een open voorstel voor het eigen account heeft voor die bevestiging een tweede volwassen beheerder nodig. De plugin bewaart
alleen het accountpseudoniem en de status in de eigen database `core/kinderprofielen.db`. Bij verwijdering van een account
wist de bestaande `UserDeleted`-afhandeling de rij. De profielkeuze schrijft uitsluitend in de pluginopslag.

## Grenzen

- Er is geen weg naar MediaGuard. Op elke installatie staat de koppeling nu op `onbekend`; dat is de afgesproken stand,
  geen storing. De budgetbeslisser start daardoor geen batchwerk.
- De client is alleen getest tegen nagebootst vervoer. Of de echte antwoorden van MediaGuard de genoemde velden zo
  bevatten, is niet gemeten.
- De verzoekroute `POST /media/v1/mediaguard/request` (deeplink `handmatig_in_mediaguard`) is golf 3 en bestaat nog niet.
- `IsKid` is unit-getest; de E2E-proef dekt Hub-rol kind en de beheercontrole, niet een Jellyfin-sessie van een kindprofiel.

## Verificatie (S-G1-50)

Elk punt van "Besluit" met de test die het bewijst. Alle tests staan in
`plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Core/MediaGuardTests.cs`, tenzij anders vermeld. Mutatieproef
(V-003): de genoemde mutatie, tijdelijk in de eigen kloon, maakt de genoemde test rood.

1. Geen sleutel, geen adres: `Er_is_geen_sleutel_geen_adres_en_geen_ander_vervoer_in_Jelly_Leon`. De test controleert
   de instellingen (alleen `PollSeconds` en `LinkCheckMinutes`), de geheimenmap (elke naam die met `mediaguard` begint,
   in elke schrijfwijze, wordt geweigerd) en de ingebedde beheerpagina's (geen veld voor MediaGuard). Mutaties: een
   `BaseUrl` in `MediaGuardOptions`, of een geheimenmap die `mediaguard…` toestaat.
2. Eén client, standaard geen vervoer: `Zonder_weg_naar_MediaGuard_blijft_de_status_onbekend_en_gaat_er_niets_de_deur_uit`,
   `De_standaardregistratie_heeft_geen_weg_naar_MediaGuard` en de test van punt 1. `GeenMediaGuardVervoer` is de enige
   implementatie van `IMediaGuardVervoer` in de plugin. Geen type in `Core.MediaGuard` gebruikt een type uit `System.Net`.
3. Rolcontrole: `Een_andere_rol_dan_viewer_is_fail_closed` (operator, admin, Viewer, VIEWER, spatie ervoor of erna,
   NUL-teken, leeg) en `Een_rol_die_geen_tekst_viewer_is_is_fail_closed` (null, ontbrekend, lijst, object, getal,
   waar/onwaar, andere veldnaam). Daarna volgt telkens alleen `auth/me`. Verder `Een_viewer_die_later_een_andere_rol_krijgt…`
   en `Het_tijdschema_is_20_seconden_en_60_minuten_op_een_gestuurde_klok` (59:59 geen rolcontrole, 60:00 wel).
   Mutaties: een rolvergelijking zonder hoofdlettergevoeligheid of met trim, en `>` in plaats van `>=` bij het uur.
4. Routewitte lijst: `De_routewitte_lijst_bevat_alleen_lezen` en
   `Een_route_buiten_de_witte_lijst_wordt_geweigerd_zonder_het_vervoer_aan_te_roepen`. Gedekt zijn een afsluitende schuine
   streep, een querystring, hoofdletters, een dubbele schuine streep, `..`, `#`, `%2F`, `app/control`, POST en een
   waardegelijke kopie: 0 aanroepen van het vervoer en 0 tellers. Mutatie: `Bevat` op waarde in plaats van op object.
5. Veldenwitte lijst: `Het_veldenfilter_neemt_alleen_bladeren_van_de_witte_lijst_over` (exacte uitvoer, V-046),
   `Viewer_leest_alleen_de_velden_van_de_witte_lijst` en `Een_route_met_een_lege_veldenlijst_is_niet_aan_te_roepen`
   (de zes routes zonder velden). Mutaties: een filter dat alles overneemt, of een route zonder velden die toch aan te
   roepen is.
6. Ruwe antwoorden: `Elk_verboden_veld_staat_nergens_niet_in_de_uitkomst_de_log_of_op_schijf`. `sessions`,
   `hold.reason`, `actions`, `tests` en `last` krijgen elk een unieke waarde. De test zoekt die in het beeld, in de
   gefilterde uitvoer, in de health, in de log (alle niveaus) en in elk bestand onder de gegevensmap: 0 treffers.
   Verder `Een_onbruikbaar_antwoord_is_onbereikbaar_en_nooit_ok` (fout, 500, geen JSON, groter dan 1 MiB, leeg) en
   `Een_antwoord_van_precies_1_MiB_telt_nog_en_een_byte_meer_niet`. Mutaties: een filter dat alles overneemt, of `>=` bij
   de grens.
7. Poller: `De_standaardregistratie_heeft_geen_weg_naar_MediaGuard` (zonder vervoer één ronde, daarna stopt hij) en
   `Het_ritme_is_rol_en_koppeling_elk_uur_en_de_lanes_elke_ronde`. Niet getest: de timer van de poller mét vervoer
   (er is geen vervoer).
8. Health: `Health_meldt_alleen_vaste_woorden_en_is_eerlijk_over_onbekend` (zonder vervoer HTTP 200, geen aanroep,
   `unknown` met batchwerk) en in de pluginproef (`tools/jelly-leon/e2e/plugin_proef.py`, JLT-68) de controle "health:
   MediaGuard zonder weg via de Hub is eerlijk onbekend".
9. Batch: `PlannerTests.BatchPlanner_DeStandaardViewerclientZonderWegNaarMediaGuard_GeenBatch` (de echte client uit de
   registratie: `onbekend`, geen taak en 409 op `planner.nu`), `PlannerTests.BatchPlanner_OnbekendOpDeNasOfNoodstop_StartGeenBatch`
   (ook `geweigerd` en `onbereikbaar`, op de NAS en op een ontwikkelmachine), `PlannerTests.Regels_OnbekendOpDeNasStaatStil…`
   en `BudgetBeslisserTests.VoorBatch_ZonderMetingVanMediaGuard_Nergens`. Mutaties: `onbekend` op de NAS doorlaten, of
   `geweigerd` alleen op de NAS weigeren.

De noodstop (`MgBeeld.Noodstop`, S-G1-36) blijft `null`: plan en contract noemen geen veld waarin MediaGuard die meldt.

Niet uitgevoerd uit de acceptatie van B03-009: "0 muterende aanroepen via een loggende proxy" en "de netwerklog toont
alleen routes uit de witte lijst". Niet uitgevoerd: er is geen vervoer. De verzoekroute `POST /media/v1/mediaguard/request`,
de deeplink en JLT-23, JLT-37 en JLT-45 horen bij golf 3.

## Gevolgen

- **Contractpunt voor ai-server-manager:** leg een leesroute in de Hub vast waarmee Jelly Leon de gefilterde
  MediaGuard-gegevens opvraagt (route, bewijs, velden, tempo), en hoe Jelly Leon aan een dienst-JWT komt; pas §2.3
  regel 2 aan ("eigen sleutel in Jelly Leon") aan het besluit BG-04.
- **Contractpunt:** de veldenwitte lijsten voor de overige MediaGuard-routes ontbreken in plan en contract.
- ADR-0021 besluit 2 vervalt; de overige besluiten van ADR-0021 blijven gelden.

## Alternatieven

- **Sleutel toch in Jelly Leon invoeren** (plan §10.5): afgewezen; strijdig met het besluit van de gebruiker.
- **Nu al een Hub-route aannemen en HTTP-vervoer bouwen:** afgewezen; een geraden route is een contractbreuk en
  onbewezen code op het pad naar een sleutel.
- **Status `healthy` melden zolang er geen koppeling is, ook met batchmodules aan:** afgewezen; dat verbergt dat de
  planner niet mag draaien.

## Aanvulling S-G3-07 (ondertitelroutes)

- Beleidsroute `GET /api/v1/policy/effective`: het veld staat op `config.audio.nl_subtitles_wanted` (de vorm van MediaGuard); plan en BOUWPLAN F3.3.7 noemen `audio.nl_subtitles_wanted`, dat is onjuist.
- `provider_id` uit de werklijst is het interne arr-ID (geheel getal), geen Tmdb- of Tvdb-waarde. Jelly Leon koppelt er niets mee en leest de werklijst in v1 niet; de wachttijd van 72 uur loopt vanaf `DateCreated`. Regel 4b (wachttijd vanaf `searched_at`) is NIET GEVALIDEERD en VERSIE 2: dat vraagt de route `/api/v1/library` op de witte lijst.
- `Retry-After` wordt volledig gevolgd (alleen een bovengrens van een jaar tegen datumoverloop).
