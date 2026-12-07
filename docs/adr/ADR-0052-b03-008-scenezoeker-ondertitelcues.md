# ADR-0052 — B03-008: scènezoeker op ondertitelcues (serverdeel, P4)

- **Status:** Aanvaard (2026-12-07, S-G4-49). Programmafase P4, zonder ASR en zonder embeddings (Z-20, BG-06).
- **Taak:** B03-008 "Semantische scènezoeker". Acceptatie: "Zonder transcript of permissie geen hallucinaties of lek
  van verborgen media." Kinderprofiel: EX36 (geen geblokkeerde titel, scène of resultaat).
- **Bewaking:** `ScenezoekerTests`, `PlannerTests.Scenezoeker_PlaybackStartPauzeertDeIndexbouw`,
  `OpenApiDriftTests`, `ContractOpsommingTests` en `ServerAbiWitteLijstTests` (witte lijst in ADR-0032).

## Scope per onderdeel (Z-20)

| Onderdeel uit B03-008 | In P4 | Toelichting |
|---|---|---|
| Zoeken in tekst van bestaande ondertitelsporen, met tijdcode | **Gebouwd** | Ingebed: cues uit de featurecache van de bestandspas (S-G1-34, `Bestandskenmerken`, kenmerk `cues`). Extern: `.srt` naast het bestand, alleen lezen. Eigen kopieën van F3 (gesynchroniseerd, machinevertaling) tellen niet mee. |
| Zoeken op omschrijving (semantisch), vectorindex | Niet gebouwd | Vraagt embeddings: wacht op BG-06 (P5). |
| Lokale ASR (spraak) per gekozen media | Niet gebouwd | Vraagt een ASR-model: wacht op BG-06 (P5). |
| Scènedetectie (beeld) | Niet gebouwd | Geen bouwsteen die scènegrenzen levert (de beeldpas levert alleen keyframes en vensters voor F6). Open onder BG-06 (P5). |
| Ondertitelsync | Afgenomen, niet herbouwd | Blijft B03-042 (de ene syncmeter). |
| Batch alleen in rust | Gebouwd | Via de ene planner (B03-018). |
| ACL per gebruiker | Gebouwd | Via de rechten van Jellyfin per gebruiker. |

## Besluit

1. **Plaats: module Subtitles.** De scènezoeker hoort bij de bestaande module `subtitles` (F3); geen nieuwe
   schakelaar. Module uit = 404 op beide routes (Z-19), niet aangemeld = 401.
2. **Eigen index in `subtitles.db`.** Additieve migratie: `scene_item` (per item de vingerafdruk van de bronnen en
   het aantal cues; 0 = geen tekstspoor) en `scene_cue` (spoorsleutel, taal, van/tot in ms, tekst, genormaliseerde
   tekst). Geen Jellyfin-tabel, geen kijkgeschiedenis. Opmaakcodes worden verwijderd; lege cues vallen weg. Zonder
   tekstspoor of zonder featurecache komt er geen tekst in de index: nooit verzonnen tekst.
3. **Bouw alleen in rust.** Jobtype `subtitle.scene_index`, kostenklasse licht (leest de featurecache en kleine
   `.srt`-bestanden; nooit een mediabestand of tool). Vóór elk item vraagt de bouw `BatchPlanner.Mag`; zonder planner
   geen bouw (fail-closed). Een kijksessie (PlaybackStart) pauzeert de bouw meteen; daarna wacht de planner de
   rustperiode af. Ongewijzigde items (zelfde vingerafdruk) worden overgeslagen; verdwenen items worden na een
   volledige ronde opgeruimd.
4. **Rechten.** Elk kandidaat-item gaat door `ILibraryManager.GetItemById<Video>(id, gebruiker)` (bibliotheekrechten
   en ouderlijk toezicht van Jellyfin), dezelfde poort als Segments en Subtitles. Totaal, volgorde en pagina's komen
   pas na die controle. Het zoekantwoord bevat de zoektekst niet. Een term die alleen in een verborgen item staat,
   geeft dus byte voor byte hetzelfde antwoord als een term zonder treffer (EX36). `GET /media/v1/scenes` geeft voor
   een verborgen item dezelfde 404 als voor een onbekend item.

## Routes (OpenAPI, additief)

- `GET /media/v1/search?q=&cursor=&limit=` → `SceneSearch`: `source` (`ondertitels`), `total`, `items[]`
  (`item_id`, `name`, `reason`, `hits_total`, `hits[]` als `SceneCue`) en `next_cursor`. `q`: precies één, genormaliseerd
  minstens 2 tekens, hooguit 200; anders 422. `limit` 1–50.
- `GET /media/v1/scenes?item_id=&cursor=&limit=` → `SceneCues`: `item_id`, `name`, `state`
  (`geindexeerd` | `geen_tekstspoor` | `nog_niet_geindexeerd`), `cues_total`, `cues[]` en `next_cursor`. `limit` 1–200.
- `SceneCue`: `track_key`, `language`, `start_ms`, `end_ms`, `text`.

Er komen geen nieuwe eventnamen bij (de tabel van ADR-0051 blijft gelijk).

## Gevolgen

- Zoeken werkt alleen voor items met een tekstspoor dat de bestandspas al gelezen heeft of een extern `.srt`.
  Beeldondertitels (PGS, VobSub) leveren geen tekst.
- Zoeken is "bevat" op genormaliseerde tekst (kleine letters, zonder accenten), geen relevantierangschikking.
- Open (BG-06, P5): zoeken op omschrijving, spraak (ASR), vectorindex en scènedetectie. Webdeel niet in deze taak.
- NIET GEVALIDEERD (echte NAS): echte bibliotheek; zie STAPPEN_P6.md, N-P6-09.
