# Profielen, kinderprofiel en huishoudprivacy (aanbevelingen)

B03-034 legt vast wat module **Aanbevelingen** (`recommendations`) per profiel laat zien. De regel is kort:
geen gegevens van het ene profiel of kinderprofiel worden zichtbaar voor een ander profiel.

## Toegang

- Kandidaten komen alleen uit `InternalItemsQuery(user)` van de vrager. Jellyfin past daarin de leeftijdsgrens,
  `BlockUnratedItems`, geblokkeerde en toegestane tags en de bibliotheekrechten toe.
- Daarna volgt per item een tweede slot: `IsVisibleStandalone(user)`. Een item dat de query toch teruggeeft maar
  dat de vrager niet los mag zien, telt nergens mee.
- Thuisrij, uitleg, Meer zoals dit, startkeuzes en de Similar-provider rekenen allemaal op dezelfde momentopname
  van die zichtbare items.
- Een verborgen item gedraagt zich als een onbestaand item: `GET .../items/{id}/why` en `.../similar` geven dan
  precies dezelfde 404 `not_found` (zelfde code, melding en details) als een onbekend of ongeldig ID.
- De gebruiker komt altijd uit de sessie. Een `userId` of `user_id` in de query of de body wordt genegeerd.

## Kinderprofiel

Kind is uitsluitend de gemeenschappelijke `KidPolicy.IsKid` (B03-010). Volgens BG-03 geldt een voorstel als kind
tot de beheerder het bevestigt. Voor een kind staan de huishoudvelden altijd uit en vergrendeld, en
`evaluation_opt_out` staat vast aan. Een poging om dat te wijzigen geeft 403 `kid_profile`. Een Hub-token met
de rol kind krijgt op elke Hub-route 403 `role_kind` (gedeelde pijplijn). F2 heeft zelf nog geen Hub-routes; die
volgen met de A-HUB-status in B03-035.

## Huishoudsignalen (BG-16 optie 1)

- Op de server standaard uit (`Recommendations.Household.Enabled`).
- Per gebruiker opt-in in twee richtingen: `household_share_mine` (mijn kijkgedrag telt mee) en
  `household_use_others` (ik ontvang het signaal). Alleen de gebruiker zelf zet een opt-in aan.
- k-anonimiteit telt alleen andere volwassen delers dan de vrager. `MinimumSharers` ligt tussen 3 en 10
  (standaard 3). Vrager plus twee delers geeft dus niets, vrager plus drie wel.
- Kinderen tellen nooit mee en ontvangen nooit iets, ook niet met een oude opt-in.
- De momentopname (`rec_household`) wordt alleen 's nachts tussen 03:00 en 05:00 lokale tijd herberekend, hooguit
  één keer per nacht. Een nieuwe opt-in telt dus pas na de volgende nacht. Intrekken, vergrendelen of kind worden
  werkt direct. Staat de module of de serverinstelling uit, dan verdwijnt de momentopname.
- De reden `household_popular` noemt geen profiel en verwijst nergens naar. `ref_item_id` komt alleen uit de
  eigen geschiedenis.
- `rec_household` hoort bij vergeten en `UserDeleted`, en staat nooit in een export of beheerexport.

## Routes

| Route | Rechten |
| --- | --- |
| `GET /media/v1/recommendations/home` | eigen sessie |
| `GET /media/v1/recommendations/items/{id}/why` | eigen sessie |
| `GET /media/v1/recommendations/items/{id}/similar` | eigen sessie |
| `GET /media/v1/recommendations/onboarding/candidates` | eigen sessie |
| `GET`/`PUT /media/v1/recommendations/settings/me` (If-Match, Idempotency-Key) | eigen sessie |
| `PUT /media/v1/recommendations/admin/users/{id}/settings` (If-Match, Idempotency-Key) | persoonlijke beheerder |

De beheerder kan met `locked_fields` alleen `household_share_mine` en `household_use_others` vergrendelen.
Vergrendeld betekent uit. Zonder `locked_fields` blijven de bestaande vergrendelingen staan. `true` op een
huishoudveld geeft altijd 403 `consent_required_from_user`. Staat de module uit, dan geeft elke route 404
`not_found` (ADR-0030, besluit Z-19).

## Bewijs

- Plugintests `Recommendations/ProfielPrivacyTests` met een eigenschapstest over 20 willekeurige huishoudens,
  plus `AanbevelingsBibliotheekTests.TweedeSlot_*` en `RecommendationsOpslagTests`.
- E2E `tools/jelly-leon/e2e/profiel_proef.py` op een wegwerpserver (stock 12.4 met de plugin, synthetische
  media): een kind met MaxParentalRating 6 ziet Sintel (NL-12) niet, een verborgen item geeft dezelfde 404 als
  een onbestaand item, instellingen werken alleen op het eigen profiel, en de kijkgegevens blijven gelijk.
- NIET GEVALIDEERD (echte NAS): echte gebruikers en kinderprofielen van het huishouden (JLT-15).
- Nog niet gebouwd (B03-035, S-G2-28): feedback, `onboarding/me`, rebuild, evaluatie met
  `evaluation_opt_out`, events en de A-HUB-status.
