# ADR-0050 — B03-068: serverzijdige correctie voor stock-clients (C4a) via een pluginfilter

- **Status:** Aanvaard (2026-12-06, S-G4-07). Bouwt voort op spike F5-S2 (b) (ADR-0039: een globaal MVC-actionfilter uit
  de plugin ziet elk PlaybackInfo-verzoek zonder upstream-wijziging) en op ADR-0042 (de enige eerdere
  `Configure<MvcOptions>` in de plugin).
- **Werkpakket:** B03-068 (serverdeel); JLT-46 (serverdeel), JLT-48 (deel latentie en terug naar stock).
- **Keuze:** `server_correction` loopt via een **globaal actionfilter uit de plugin** (`ServerCorrectieFilter`). Een
  core-patch (JL-00yy uit het bouwplan) is niet nodig en is niet gemaakt.
- **Bewijs:** `ServerCorrectieTests` (standaard, opt-in, vaste uitsluiting, foutpaden E12, alleen de doelacties, precies
  één registratie, "alles van F5 verwijderen"), `ServerCorrectieI1Tests` (I1 over 19 × 33 upstream-testbestanden),
  `tools/jelly-leon/e2e/correctie_proef.py` met rapport `docs/platform-v2/test-evidence/b03-068-correctie-proef.json`, en
  de runtime-tests `runtime:playbackinfo_acties`, `runtime:playbackinfo_query_wint` en `runtime:playbackinfo_profiel_uit_body`
  (UG-F5-8, UG-F5-11, UG-F5-12). Sim-getest.

## Context

Een stock-client (stock-native of onbekend) stuurt zijn eigen DeviceProfile mee en krijgt van Jelly Leon nooit een
profieladvies (B03-065). Mislukt Direct Play op zo'n apparaat herhaaldelijk voor één combinatie, dan kan alleen de server
nog ingrijpen. Het bouwplan (BG-26) staat dat alleen toe als opt-in per apparaat door een beheerder, alleen beperkend
(invariant I1: alleen het gekozen apparaat krijgt minder Direct Play, nooit meer) en nooit voor de MediaGuard-afspeeltest.

## Besluit

1. **Standaard NO-GO.** Zonder apparaat met `server_correction` doet het filter per verzoek één naamvergelijking, één
   schakelaar en een telling die hooguit 5 seconden gecachet is. Geen sessiecontrole, geen databasevraag, geen wijziging.
2. **Twee doelacties.** Alleen `Jellyfin.Api.Controllers.MediaInfoController.GetPostedPlaybackInfo` en `.OpenLiveStream`.
   Elke andere actie gaat ongewijzigd door (ook de plugin-eigen routes).
3. **Wat het filter zet.** Alleen het queryargument `enableDirectPlay = false`. Upstream laat een niet-leeg queryargument
   winnen van de body (`enableDirectPlay ??= playbackInfoDto?.EnableDirectPlay ?? true`, UG-F5-11) en kiest daarna zelf
   Direct Stream of transcode (UG-F5-8). Het meegestuurde DeviceProfile blijft onaangeroerd (UG-F5-12).
4. **Wanneer.** Module Devices aan, een gebruikerssessie met apparaat-ID (een API-sleutel valt altijd af), het apparaat
   heeft `server_correction`, de rol is `stock_native` of `unknown`, en een actieve of bevestigde weigerregel
   (`direct_play: deny`) van dát apparaat past op de gevraagde mediabron. De container wordt gelezen zoals de item-DTO van
   upstream hem toont (DtoService: bij een lijst de bestandsextensie als die in de lijst staat, anders de eerste naam), zodat
   een clientmelding (`mp4`) en de serverbron (`mov,mp4,m4a,…`) dezelfde combinatie geven. Van het pad wordt alleen de
   extensie gelezen.
5. **Vaste uitsluiting (HARDE EIS, I4).** Profielnaam `"MediaGuard afspeeltest"` en elke aanroep met een API-sleutel worden
   nooit gecorrigeerd. E12 weigert een apparaat met MediaGuard in de clientnaam (409 `device_excluded`) en weigert
   `server_correction` voor een niet-stock-rol (409 `not_stock_client`).
6. **Fail-safe (I5).** Elke fout in de correctie laat het verzoek ongewijzigd door (log `JL-SERVERCORRECTIE overgeslagen`
   met alleen het fouttype, geen titel of apparaat).
7. **Opt-in.** `PUT /media/v1/devices/{deviceId}/correction` (E12, PersoonlijkeBeheerder, If-Match, Idempotency-Key):
   `client_advice` en/of `server_correction`. Bij aanzetten worden waargenomen weigerregels van dat apparaat actief
   (dezelfde drempel als B03-066). Event `media.device_profile.correction_changed`. Migratie 6 voegt alleen de kolom
   `server_correction` (standaard 0) toe.
8. **Alles van F5 verwijderen.** `POST /media/v1/devices/data/remove-all` (zelfde controle als de opruimactie: actuele
   export van hooguit 24 uur, `dry_run` standaard aan) wist de moduletabellen en ook de GPU-tabellen. Gedocumenteerde
   restanten: `devices.db` met leeg schema, de gedeelde geheimenmap van de plugin en `encoding.xml` zoals laatst bevestigd.

## Analyzer (ADR-0032)

Nieuw op de witte lijsten, alleen voor de genoemde klassen: `Configure<MvcOptions>` en `MvcOptions.Filters` in
`ServerCorrectieRegistratie`; `IAsyncActionFilter`, `ControllerActionDescriptor.ControllerTypeInfo/MethodInfo`,
`ActionExecutingContext.ActionArguments`, `ILibraryManager.GetItemById`, `IMediaSourceManager.GetStaticMediaSources` en
`MediaSourceInfo.Id/Container/Path/MediaStreams` in `ServerCorrectieFilter`. Elk ander lid blijft JL0001.

## Alternatieven

- **Core-patch JL-00yy** in `MediaInfoHelper`: niet nodig; het filter bereikt hetzelfde zonder upstream-wijziging.
- **Het DeviceProfile herschrijven:** verworpen. Dat raakt meer dan Direct Play, is moeilijk beperkend te houden (I1) en
  hangt aan de profielvorm van upstream.
- **Weigeren of verlagen van de start:** verboden (BG-26). De correctie zet alleen Direct Play uit; upstream speelt via
  Direct Stream of transcode.

## Gevolgen

- De registerregels UG-F5-8, UG-F5-11 en UG-F5-12 blokkeren een upstream-update die de actienamen, de voorrang van het
  queryargument of het profiel uit de body verandert.
- p95-meerkost van PlaybackInfo gemeten in het meetslot (zie het rapport): ruim onder de grens van 20 ms.
- Clients die de container anders melden dan de item-DTO (bijvoorbeeld de naam uit een PlaybackInfo-antwoord dat upstream
  per profiel normaliseert) krijgen geen correctie voor die combinatie; dat is altijd de veilige kant (geen wijziging).
- NIET GEVALIDEERD: officiële apps en echte stock-clients (emulatorbaan S-G4-30), echte NAS. Derden-clients met
  legacy-headers: niet beweerd.
