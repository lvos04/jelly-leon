# API en events van Aanbevelingen

B03-035 maakt de routes van module **Aanbevelingen** (`recommendations`) af volgens plandeel F2 §5, met de
gezondheid en de events van F2.5.4 en F2.5.5. De OpenAPI staat in `docs/openapi/jelly-leon-plugin.openapi.json`.

## Gedeelde regels

- Alle routes lopen door de gedeelde pijplijn: aanmelding, rol, module, 1 MiB (413), `Idempotency-Key` (400
  `idempotency_key_invalid`), body (422), `If-Match` (428/412) en idempotentie. Een exacte herhaling geeft hetzelfde
  antwoord met `Idempotent-Replay: true`; dezelfde sleutel met een ander verzoek geeft 422 `idempotency_key_reused`.
- Module uit geeft 404 `not_found` op elke F2-route (ADR-0030, besluit Z-19), nooit 501. Zonder aanmelding 401.
  Bewuste uitzondering: `GET /export`, `POST /export`, `GET /exports`, `POST /data/purge`, `POST /admin/backup`,
  `POST /admin/copies/purge` en `POST /admin/uninstall-prepare` hebben geen modulecontrole (`Module` null in de
  routetabel) en blijven ook met de module uit bereikbaar, zodat gegevensbeheer en terug naar stock altijd kunnen.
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
  Vergeten wist ook meteen de bewaarde herhaalantwoorden (tabel `idempotentie` in core.db) van deze gebruiker:
  dezelfde `Idempotency-Key` na vergeten geeft nooit de gewiste feedback terug, maar een nieuw verzoek.

## Status en herberekening

- `GET /status` (beheerder) geeft `status` (`healthy`, `degraded` of `unknown`) met `reason_code`: eerst
  `orphan_surge`, dan `rebuild_failed`, dan `rebuild_not_allowed` (de planner weigert een wachtende herberekening;
  het laatste model blijft, F2.9.7), dan `provider_order_not_first`. Zonder afgeronde herberekening is de status
  `unknown` zonder reden (B03-039: de Hub-kaart is nooit groen zonder meting). Per bibliotheek en type staat of de
  Similar-volgorde gezet is en of Jelly Leon eerst staat. Embeddings staan uit.
- `POST /rebuild` (beheerder) geeft 202 met een taak. Er loopt er hooguit één (409 `conflict`, reden
  `rebuild_running`). De onderhoudsronde voert hem pas uit als de batchplanner licht werk toelaat; zolang hij wacht,
  vraagt de ronde de planner elke minuut opnieuw. Een lopende herberekening rekent op één thread en vraagt de planner
  vóór elk profiel opnieuw: bij een kijksessie of transcode pauzeert zij en daarna hervat zij op dezelfde plek
  (B03-039, JLT-19).
- Thuisrij en Similar lezen de bibliotheek niet per verzoek opnieuw: per gebruiker blijft een momentopname (wat hij
  mag zien, met kenmerken, en zijn kijkprofiel) bewaard. Een herberekening, een bibliotheekwijziging (toegevoegd,
  verwijderd, bijgewerkt), een beleidswijziging van een gebruiker of andere animeinstellingen maakt alle opnamen
  ongeldig; een kijkwijziging leest alleen het kijkprofiel van die gebruiker opnieuw. Gebruikers met precies hetzelfde
  zicht delen één kopie. Eigen feedback en huishoudsignalen worden per verzoek gelezen (B03-039).
- Na de start, en na het aanzetten van de module, laadt de onderhoudsronde die opnamen vooraf voor alle gebruikers.
  Dat is licht werk met dezelfde plannerregels als de herberekening: pas na de rusttijd van 10 minuten na een
  herstart, met een pauze bij een kijksessie of transcode, en zonder media te lezen. Een verzoek dat eerder komt,
  leest zelf (B03-039).
- `POST /admin/provider-order/restore` met `library_id` zet de bewaarde `TypeOptions` van die bibliotheek
  byte-gelijk terug. `POST /admin/uninstall-prepare` doet dat voor alle bibliotheken en geeft ook
  `restored_libraries` en `export_id`.

## Events en Hub

Events gaan via de gewone outbox met precies drie segmenten: `media.recommender.rebuilt`, `.degraded`,
`.recovered`, `.exported` en `.evaluated`. Elk event heeft een vaste veldenlijst. Een onbekend veld zoals een
titel, naam, pad of gebruikers-ID wordt geweigerd voordat het de outbox bereikt. Degraded en recovered komen één
keer per overgang.

De Hub leest de status als connector-item `recommender_status`: alleen aantallen, codes en ondoorzichtige
bibliotheek-ID's. Kleine gebruikersaantallen staan er als `lt_3`. Zonder gepinde Hub-koppeling 401 `not_linked`,
de Hub-rol kind 403.

Item `recommender_evaluation` geeft de laatste 20 afgeronde evaluatieruns (alleen aggregaten, `users` onder 3 als
`lt_3`, run-ID `eval-<stempel>-<8 hex>`, geen GUID).

## Evaluatie

- `POST /evaluate` (Jellyfin-beheerder) met `{"dataset":"local_holdout"}` geeft 202 met `run_id`. `d_syn` en `d_ml`
  draaien alleen in het harnas (`tools/jl-rec-eval`); in de plugin geven ze 422. Zonder serverbrede toestemming
  `Recommendations.Evaluation.LocalHistoryConsent` (standaard uit) 403 met reden `local_history_consent_required`.
  Er loopt er hooguit één (409 `conflict`, reden `evaluation_running`) en hooguit één per uur (429 met `Retry-After`).
- De onderhoudsronde rekent de run pas uit als de batchplanner licht werk toelaat. Alleen volwassenen zonder
  `evaluation_opt_out`; kinderen nooit. Is de toestemming bij het uitvoeren ingetrokken, dan mislukt de run zonder
  meting. Eén globaal splitmoment (laatste vijfde van de gedateerde bekeken items), training ervoor, holdout erna;
  NDCG@10 en Recall@10 zoals `jl-rec-eval`, vergeleken met populariteit uit dezelfde training. `claim` is
  `aantoonbaar_beter` alleen bij minstens 10 gebruikers en een bootstrap-interval (1000 trekkingen, vaste seed)
  volledig boven 0, anders `niet_aangetoond`.
- In `rec_eval_run`, in `GET /status` (`last_evaluation`) en in het event `.evaluated` staan alleen aggregaten en een
  gebruikersbucket (`lt_3`, `3-10`, `gt_10`); nooit een gebruiker of item.

## Export en wezen

- `POST /export` (Jellyfin-beheerder) maakt een consistente kopie van de eigen F2-database (`recommendations.db`)
  zonder `rec_interaction` en `rec_household`; gegevens van Jellyfin of MediaGuard zitten er nooit in.
  `include_interactions: true` geeft 422. Is er minder dan twee keer de databasegrootte vrij, dan 503
  `storage_unavailable` met reden `insufficient_space` en `Retry-After`. Antwoord 202 met `export_id`.
- `GET /exports` geeft de eigen exports, nieuwste eerst, met `path` (`backups/…`), `bytes`, `sha256`, `created_at`
  en `expires_at` (30 dagen).
- `POST /admin/orphans/cleanup` met `export_id` wist alleen feedback- en onboardingregels die al wees waren vóór die
  export. De export moet bestaan, hoogstens 24 uur oud zijn en dezelfde sha256 hebben als het manifest; anders 409
  reden `export_required`. Tijdens een niet-bevestigde orphan_surge 409 reden `orphan_surge_frozen`. Antwoord
  `{"deleted": n}`. Kijkgeschiedenis en gegevens van Jellyfin of MediaGuard raakt het nooit.
- `POST /admin/copies/purge` geeft naast `copies` en `exports` ook het totaal `deleted`.

## Afwijkingen van het plandeel

- Foutcodes volgen de gedeelde catalogus: `item_not_found` en `feedback_not_found` worden `not_found`,
  `rebuild_running` wordt `conflict` met `details.reason`.
- In het Hub-item staan `lt_3` en typen in kleine letters, omdat de connector alleen codes doorlaat.
- `PUT /onboarding/me` vraagt geen `If-Match`; `admin/provider-order` houdt de bestaande body.
- `evaluation_running`, `export_required` en `orphan_surge_frozen` zijn `conflict` met `details.reason`;
  `local_history_consent_required` is een extra 403-reden. De gebruikersbucket heet `lt_3`/`3-10`/`gt_10` in plaats
  van `<3`/`>10`, omdat de Hub alleen codes doorlaat.
- Export en evaluatie antwoorden met 202; de export staat dan al klaar, de evaluatie wacht op de planner.

## Bewijs

`FeedbackApiTests` en `RecommendationsApiTests` dekken feedback op alle niveaus, ongedaan maken, idempotentie,
IDOR tussen profielen en het kinderprofiel, de snelheidsgrens, onboarding, Jellyfin-data ongemoeid, status,
herberekening via de planner, de events en hun schema, de Hub-kant, module uit en 413 op elke route.
`EvaluatieExportApiTests` dekt evaluatie (toestemming, rol, één tegelijk, één per uur, kind en opt-out uitgesloten,
event en Hub-item zonder GUID), export (alleen beheerder, zonder interacties, 503 bij een volle schijf), wezen
opruimen (verse export, bevriezing, alleen oude wezen) en vergeten met herhaalsleutels. De E2E-proef
`tools/jelly-leon/e2e/feedback_proef.py` (JLT-12) draait de feedbackroutes op een wegwerpserver met synthetische
media. NIET GEVALIDEERD (echte Hub): A-HUB alleen met de Hub-simulator.
