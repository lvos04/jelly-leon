# API en events van Aanbevelingen

B03-035 maakt de routes van module **Aanbevelingen** (`recommendations`) af volgens plandeel F2 §5, met de
gezondheid en de events van F2.5.4 en F2.5.5. De OpenAPI staat in `docs/openapi/jelly-leon-plugin.openapi.json`.

## Gedeelde regels

- Alle routes lopen door de gedeelde pijplijn: aanmelding, rol, module, 1 MiB (413), `Idempotency-Key` (400
  `idempotency_key_invalid`), body (422), `If-Match` (428/412) en idempotentie. Een exacte herhaling geeft hetzelfde
  antwoord met `Idempotent-Replay: true`; dezelfde sleutel met een ander verzoek geeft 422 `idempotency_key_reused`.
- Module uit geeft 404 `not_found` op elke F2-route (ADR-0030, besluit Z-19), nooit 501. Zonder aanmelding 401.
  Export, wissen, back-up, kopieën wissen en `admin/uninstall-prepare` blijven bewust bereikbaar, zodat
  gegevensbeheer en terug naar stock altijd kunnen.
- De gebruiker komt altijd uit de sessie. Een `userId` in query of body telt niet; feedback van een ander profiel
  bestaat voor de vrager niet (404). Een Hub-token is geen sessie en krijgt op deze routes 401.

## Feedback en onboarding

- `POST /feedback` met `item_id`, `kind` (`not_interested`, `less_like_this`, `more_like_this`) en `scope`
  (`item`, `series`, `collection`, `genre`; bij `genre` ook `genre`). Antwoord 201 met `feedback_id`. Een item dat
  de vrager niet ziet, geeft 404. Maximaal 60 per minuut per gebruiker, daarboven 429 met `Retry-After`.
- Niet interessant haalt het item (of de serie, collectie of het genre) direct uit thuisrij en Meer zoals dit; de
  uitleg zegt dan `excluded_reason: not_interested`. Minder zoals dit halveert de score bij die kenmerken en
  verlaagt zo het aandeel in de top 10. Meer zoals dit telt als een extra voorkeur. Niets hiervan schrijft naar
  Jellyfin: Likes en kijkgeschiedenis blijven onveranderd.
- `GET /feedback` geeft de eigen feedback met cursor (`limit` 1-200). `DELETE /feedback/{id}` geeft 204 en zet het
  item terug.
- `PUT /onboarding/me` bewaart startgenres (max 10, alleen genres die de vrager ziet), titels (max 20, alleen
  zichtbare) of `skipped`.
- `POST /me/forget` vraagt `{"confirm":"WIS"}` en meldt per soort hoeveel er gewist is. De kijkgeschiedenis van
  Jellyfin blijft staan (`jellyfin_history_untouched: true`); kopieën vervallen uiterlijk op `copies_expire_before`.

## Status en herberekening

- `GET /status` (beheerder) geeft `status` (`healthy` of `degraded`) met `reason_code`: eerst `orphan_surge`, dan
  `rebuild_failed`, dan `provider_order_not_first`. Per bibliotheek en type staat of de Similar-volgorde gezet is en
  of Jelly Leon eerst staat. Embeddings staan uit.
- `POST /rebuild` (beheerder) geeft 202 met een taak. Er loopt er hooguit één (409 `conflict`, reden
  `rebuild_running`). De onderhoudsronde voert hem pas uit als de batchplanner licht werk toelaat.
- `POST /admin/provider-order/restore` met `library_id` zet de bewaarde `TypeOptions` van die bibliotheek
  byte-gelijk terug. `POST /admin/uninstall-prepare` doet dat voor alle bibliotheken en geeft ook
  `restored_libraries` en `export_id`.

## Events en Hub

Events gaan via de gewone outbox met precies drie segmenten: `media.recommender.rebuilt`, `.degraded`,
`.recovered` en `.exported`. `.evaluated` volgt met de evaluatieruns. Elk event heeft een vaste veldenlijst. Een onbekend veld zoals een
titel, naam, pad of gebruikers-ID wordt geweigerd voordat het de outbox bereikt. Degraded en recovered komen één
keer per overgang.

De Hub leest de status als connector-item `recommender_status`: alleen aantallen, codes en ondoorzichtige
bibliotheek-ID's. Kleine gebruikersaantallen staan er als `lt_3`. Zonder gepinde Hub-koppeling 401 `not_linked`,
de Hub-rol kind 403.

## Nog niet gebouwd

Evaluatieruns (`evaluate`, item `recommender_evaluation` en event `.evaluated`), `POST`/`GET` exports met
`storage_unavailable`, `orphans/cleanup` en het totaal `deleted` bij kopieën wissen volgen in een vervolgstap.
Tot dan geeft item `recommender_evaluation` een lege lijst en staat `last_evaluation` op null.

## Afwijkingen van het plandeel

- Foutcodes volgen de gedeelde catalogus: `item_not_found` en `feedback_not_found` worden `not_found`,
  `rebuild_running` wordt `conflict` met `details.reason`.
- In het Hub-item staan `lt_3` en typen in kleine letters, omdat de connector alleen codes doorlaat.
- `PUT /onboarding/me` vraagt geen `If-Match`; `admin/provider-order` houdt de bestaande body.

## Bewijs

`FeedbackApiTests` en `RecommendationsApiTests` dekken feedback op alle niveaus, ongedaan maken, idempotentie,
IDOR tussen profielen en het kinderprofiel, de snelheidsgrens, onboarding, Jellyfin-data ongemoeid, status,
herberekening via de planner, de events en hun schema, de Hub-kant, module uit en 413 op elke route.
