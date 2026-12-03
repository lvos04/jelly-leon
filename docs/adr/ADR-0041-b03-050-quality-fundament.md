# ADR-0041 — B03-050: fundament van de module Quality (opslag, mountcontrole, alleen lezen, Q1/Q13/Q14)

- **Status:** Aanvaard (2026-12-01, S-G3-01). Bouwt voort op ADR-0016 (modules en schakelaars), ADR-0032 (verboden API's
  en de witte lijst van de server-ABI) en ADR-0035/0040 (de ene planner).
- **Werkpakket:** B03-050 (fundament), deel van JLT-35. De differentiële controle-run volgt in S-G3-27; JLT-39 (echte
  bibliotheek) blijft NIET GEVALIDEERD (echte NAS).
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/Quality/QualityFundamentTests.cs` en
  `docs/platform-v2/test-evidence/s-g3-01-quality-fundament.md`.

## Context

Quality bestond als prototype uit golf 1: eigen `quality.db`, schakelaar, export en wissen na export. BOUWPLAN F4.4/F4.5.3/F4.7
vraagt daarbovenop een versietabel, een harde mountcontrole, alleen-lezen afgedwongen bij de bouw en de routes Q1, Q13 en Q14.

## Besluit

1. **Opslag.** `quality.db` blijft in `/config/data/jelly-leon/quality/` (map 0700, via `JlPaths`). Migratie 3 voegt de
   versietabel `qc_schema(versie, toegepast)` toe; elke latere migratie voegt haar eigen rij toe (forward-only, naast
   `user_version`). De tabel bevat geen persoonsgegevens en hoort niet in de export of het wissen.
2. **Kopie vóór migratie.** Zoals voor elke module in `JlDatabase`: een gecontroleerde kopie met de online back-up-API van
   SQLite (`quality.db.v<versie>.<stempel>.bak` met `.sha256`), niet `VACUUM INTO` zoals het werkpakket noemt, omdat `ATTACH`
   en `VACUUM INTO` bewust dicht staan (ADR-0032). Er blijven hooguit 3 kopieën staan, 30 dagen (binnen "hooguit 90"). Een
   mislukte migratie laat het origineel en de kopie staan; de module meldt dan `degraded` (`storage_unavailable`) en levert
   geen scan. Elke nieuwe poging maakt eerst weer een kopie; de opruiming houdt het aantal op 3.
3. **Mountcontrole.** Bij elke status- en elke `BatchTaken`-aanroep (strenger dan alleen bij de start) leest de module de
   mountvlag van elke mediamap via `MountCheck` (`/proc/self/mountinfo`, nooit een schrijfpoging). Schrijfbaar geeft `down`
   (`media_mount_writable`) en 0 scans; onbekend geeft `unknown` (`media_mount_unknown`) en 0 scans; alleen een volledig
   alleen-lezen stand geeft `healthy`. Daarnaast waarschuwt de status (`warnings.jellyfin_writes_to_media`) als een
   bibliotheek van de server zelf in de mediamappen schrijft (`SaveLocalMetadata`, `SaveSubtitlesWithMedia`,
   `SaveTrickplayWithMedia`, `SaveLyricsWithMedia`, `MetadataSavers`). Die opties komen alleen-lezen uit
   `ILibraryManager.GetVirtualFolders()` in `Core.BibliotheekMappen`; de witte lijst van de server-ABI (ADR-0032) is daarvoor
   uitgebreid.
4. **Alleen lezen bij de bouw.** De analyzer kent in `Jellyfin.Plugin.JellyLeon.Modules.Quality.*` geen enkele uitzondering:
   een regel in `JellyLeon.AnalyzerUitzonderingen.txt` voor een Quality-klasse is een bouwfout (JL0009), ook voor API's die
   elders per klasse vrij te geven zijn. De bestaande regels JL0001 t/m JL0004 gelden daar dus zonder uitzondering. Een
   architectuurtest toetst daarnaast dat geen Quality-type `IUserDataManager`, `IProviderManager`, `IItemRepository`,
   `IUserManager` of `ILibraryManager` als veld, eigenschap of constructorparameter heeft.
5. **Routes.** Q1 `GET /media/v1/quality/status` krijgt het eigen schema `QualityStatus` (state, reason_code, media_mount,
   warnings, plus de aantallen). Q13 `GET/PUT /media/v1/quality/config` gebruikt `ModuleInstellingen` (`bewaar_dagen`), met
   ETag, `If-Match` (428 zonder, 412 bij een oude) en `Idempotency-Key`. De overige velden uit F4.7 komen additief in latere
   stappen. Q14 is het bestaande `POST /media/v1/quality/data/purge`: alleen met een export van hooguit 24 uur oud
   (409 `export_required`), alleen een persoonlijke beheerder. De oudere route `quality.settings.*` blijft bestaan.

## Afwijkingen van het werkpakket (bewust)

- **Module uit geeft 404**, ook voor status en export (ADR-0016, repo-conventie). Het BOUWPLAN noemt 501 met status en
  export beschikbaar. Gelijktrekken raakt elke module en de Hub-adapter; dat hoort in een eigen stap.
- **Namespace** is `Jellyfin.Plugin.JellyLeon.Modules.Quality` (zoals de andere modules), niet `Jellyfin.Plugin.JellyLeon.Quality`.
- **Back-up** via de online back-up-API in plaats van `VACUUM INTO` (zie punt 2).
- **Geen event** `media.quality_config.changed` bij Q13 in deze stap (vervolgpunt).

## Gevolgen

- Op een host waar de mediamappen niet alleen-lezen gekoppeld zijn, levert Quality geen enkele scan en staat de status op
  `down` of `unknown`. Dat is de bedoeling (harde eis: media nooit wijzigen).
- Tests die met een gewone testmap scans verwachten, zetten de mountcontrole in de test expliciet op alleen lezen.

## Beheerpagina Mediakwaliteit (S-G3-16)

De module heeft een pluginpagina "Mediakwaliteit" (`JellyLeonQuality`, alleen beheerders, bereikbaar via de pagina Jelly Leon). Ze gebruikt
alleen bestaande routes: Q1, Q3, Q4, Q9, Q13, de detectorlijst en de plannerstand. De pagina wijzigt alleen de bewaartermijn (Q13) en
onderdrukkingen (terugdraaien, Q9).

- Tabbladen Overzicht, Bevindingen, Wachtrij, Onderdrukkingen, Instellingen en Over; toestanden laden, leeg, fout, geen rechten, module uit
  (alleen de modulelijst wordt gevraagd) en MediaGuard onbekend. Een steekproef heet altijd "steekproef, geen volledige controle".
- Foutmeldingen zijn vaste Nederlandse teksten; er komt nooit een tekst van de server, een pad of een titel in beeld.
- BG-24: miniaturen, het label voor gewone gebruikers en "Meld een probleem" blijven uit; de pagina zegt dat en gebruikt die routes niet.
- Pauzeren en hervatten (Q10) bestaat nog niet als route en staat niet op de pagina (VERSIE 2).
