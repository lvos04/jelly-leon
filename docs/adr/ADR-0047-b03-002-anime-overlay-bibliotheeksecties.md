# ADR-0047 — B03-002: anime apart van films en series als overlay bij het lezen

- **Status:** Aanvaard (2026-12-01, S-G3-30). Serverdeel van B03-002; het webdeel is S-G3-31.
- **Werkpakket:** B03-002 (Universele bibliotheek; acceptatie: "Anime met absolute episodes en film met zelfde titel
  blijven aparte items"; uitvoering: "add overlay for anime metadata + external IDs; no DB direct edits").
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/Metadata/AnimeSectieTests.cs` (filter
  `FullyQualifiedName~AnimeSectie`) en de echte-serverproef `tools/jelly-leon/e2e/plugin_proef.py --alleen-anime`
  (ook onderdeel van de volledige pluginproef), rapport `docs/platform-v2/test-evidence/b03-002-animeproef.json`.
- **Bouwt voort op:** ADR-0044 (module Metadata, externe ID's en correcties), BOUWPLAN F2 alinea 9 (anime-herkenning),
  ADR-0032 (analyzer JL0001), Z-19 (module uit = 404).

## Scope (verkenning, er was geen A-VERKEN-dossier)

| Onderdeel van de bron (BOUWPLAN#B03-002) | Oordeel |
|---|---|
| Film, series en muziek in één ervaring met filters, collecties, tags, genres, persoon en talen | doet upstream Jellyfin 12.x in de fork al (bibliotheken, `/Items` met filters, collecties, personen, audio- en ondertiteltaal); niet opnieuw gebouwd |
| Anime apart van films en series, met externe ID's | ontbreekt en haalbaar: deze ADR |
| Unified homepage, watchlist (favorieten), details, muziek | doet upstream al (startpagina, favorieten, detailpagina, muziekbibliotheek) |
| Anime-splits als scherm | ontbreekt in upstream jellyfin-web: **webdeel nodig, S-G3-31** (via de haakmodule, met de route hieronder als bron) |
| Gedrag op de echte bibliotheek en metadatabronnen | alleen met echte NAS: NIET GEVALIDEERD, STAPPEN_P6.md N-P6-09 |

## Besluit

1. **Eén definitie van anime.** De regel uit F2 alinea 9 staat nu als `AnimeRegel.Is` naast de aanbevelingsgegevens
   (`Modules/Recommendations/Engine/Aanbevelingsgegevens.cs`). `Titel.Anime` van de aanbevelingen en de sectie van module
   Metadata roepen alleen die aan. Er is geen tweede lijst met genres of landen. Bibliotheken komen uit dezelfde
   instelling (`Recommendations.Anime.LibraryIds` en `GenreNames`).
2. **Overlay bij het lezen, nergens opgeslagen.** De sectie (`anime`, `movies`, `series`) wordt bij elke vraag berekend
   uit wat de server levert (genres, productielanden, bibliotheek). Een aflevering volgt haar serie. Het item, zijn soort,
   zijn ID, zijn plaats in de bibliotheek en zijn kijkgegevens veranderen niet: de module schrijft niets in Jellyfin,
   `jellyfin.db` of de kijkgegevens, en voegt geen items samen en splitst ze niet. Een film en een anime-serie met dezelfde
   titel blijven dus twee items met elk hun eigen kijkgegevens (het item-ID volgt uit het pad, zie ADR-0044).
3. **Routes.**
   - `GET /media/v1/metadata/items/{itemId}` (beheerder) krijgt het veld `section` (additief).
   - Nieuw: `GET /media/v1/metadata/sections/{section}?cursor&limit` voor elke aangemelde gebruiker. Geeft per film of
     serie `item_id`, `kind`, `name` en `external_ids` (de ID van de server, overschreven door een correctie van de
     beheerder uit ADR-0044). De toegang komt van de server zelf: de query draagt de gebruiker, dus bibliotheektoegang,
     leeftijdsgrens en geblokkeerde tags gelden zoals in upstream. Onbekende sectie 404, onbekend account 403, niet
     aangemeld 401, ongeldige `cursor`/`limit` 422, module uit 404 (Z-19). Schema `MetadataSectie` in de OpenAPI.
4. **JL0001.** `MetadataBibliotheek` krijgt alleen lezende leden erbij: `IUserManager.GetUserById`,
   `BaseItem.Genres/ProductionLocations/Name` en `ParentId`/`OrderBy` in de query.

## Gevolgen

- De sectielijst filtert de hele zichtbare lijst in het geheugen (shortcut in de code). Bij tienduizenden titels hoort
  er een sectie-index in `metadata.db`.
- Staat module Metadata uit, dan is er geen anime-overlay en blijft alles zoals upstream.
- De regel "Animatie en Japan" blijft een heuristiek (F2): geen kwaliteitsclaim op een echte bibliotheek.
