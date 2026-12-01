# S-G3-01 — fundament van Quality (B03-050): testrapport

- **Datum:** 2026-12-01
- **Validatie:** Unit-getest (plugintests in de vastgezette SDK-image, als uid 568 met de eigenaarfixture van
  `tools/jelly-leon/test_plugins.sh`). Geen echte NAS, geen echte bibliotheek, geen Emby.
- **Ontwerp:** `docs/adr/ADR-0041-b03-050-quality-fundament.md`.

## Wat is getoetst

Bestand: `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/Quality/QualityFundamentTests.cs`.

| Test | Toetst |
|---|---|
| `NieuweOpslag_EigenMap0700VersietabelEnStatusVolgensContract` | map 0700; `user_version` 3; `qc_schema` bevat 1, 2 en 3; Q1 past op `QualityStatus`, `healthy` bij alleen-lezen media |
| `Migratie2Naar3_MaaktEerstEenGecontroleerdeKopieEnBehoudtDeGegevens` | upgrade v2 → v3: vooraf geen kopie, daarna `quality.db.v2.<stempel>.bak` met `.sha256`, kopie op v2 met de gegevens, nieuwe stand op v3 met dezelfde gegevens |
| `MislukteMigratie_GeeftDegradedGeenScansEnLaatOrigineelEnKopieStaan` | (b) mislukte migratie: Q1 200 met `degraded`/`storage_unavailable` volgens schema, 0 scans, origineel blijft v2 met gegevens, kopieën 1 t/m 3 met `.sha256` (ook na herhaalde pogingen) |
| `SchrijfbareMount_GeeftDownEnNulScans_ZonderSchrijfpoging` | (a) eerst 1 scan bij alleen lezen (positieve controle); schrijfbaar → `down`/`media_mount_writable`, `read_only` false, 0 scans; onbekend → `unknown`, 0 scans; bestandslijst, grootte en mtimes van de mediamap vóór en na gelijk |
| `JellyfinSchrijftZelfInMediamappen_GeeftWaarschuwing` | `warnings.jellyfin_writes_to_media` volgens schema |
| `BibliotheekMappen_LeestSchrijvendeOptiesAlleenUitDeBibliotheekApi` | opties per bibliotheek (alle expliciet gezet), geen opties → leeg, bibliotheek niet klaar → leeg; alleen `GetVirtualFolders` aangeroepen |
| `Q13_ConfigLezenEnZettenMetIfMatchEnIdempotencyKey` | (c) Q13 GET/PUT volgens `ModuleInstellingen`; zonder If-Match 428 `precondition_required`, oude ETag 412 `precondition_failed`, zonder Idempotency-Key 400; niets gewijzigd tot een geldige PUT |
| `Q14_ZonderVerseExportGeweigerd_MetExportWerktHetVoorbeeld` | (c) Q14 zonder export 409 `export_required`; export ouder dan 24 uur 409 `export_required`; met verse export werkt `dry_run` (`ModuleWisResultaat`, `applied` false, niets gewist) |
| `NietBeheerder_Krijgt403` (4 gevallen) | (d) Q1, Q13 GET, Q13 PUT en Q14: niet-beheerder 403, niets gewijzigd |
| `Analyzer_QualityKentGeenEnkeleUitzondering` (3 gevallen) | een uitzonderingsregel voor een Quality-klasse is JL0009, ook voor API's die elders per klasse vrij te geven zijn |
| `Analyzer_SchrijvendeQualityCodeIsEenBouwfout` | `UpdateItemAsync`, `QueueRefresh`, `SaveUserData` (JL0001), `jellyfin.db` openen (JL0003), `File.WriteAllText` (JL0002) in Quality: elk een bouwfout op de juiste regel |
| `Architectuur_QualityHangtNietAanSchrijvendeServerdienstenEnHeeftGeenUitzondering` | geen Quality-type met `IUserDataManager`, `IProviderManager`, `IItemRepository`, `IUserManager` of `ILibraryManager` als veld, eigenschap of constructorparameter; het uitzonderingenbestand noemt geen Quality-klasse |

Bestaande tests die meeliepen: `ModuleGegevensbeheerTests` (export, wissen na export van hooguit 24 uur, import, 403 voor
niet-persoonlijke beheerders), `BeheerTests` (module uit → 404), `PrivacyTests` (register met `qc_schema` zonder
accountkolom), `PlannerTests` (Quality met mountcontrole op alleen lezen gezet), `ServerAbiWitteLijstTests` en
`VerbodenApiAnalyzerTests` (witte lijst in ADR-0032), `OpenApiDriftTests` (document bijgewerkt, alleen additief:
`QualityStatus`, `/media/v1/quality/config`).

## Uitkomst (lokaal)

| Commando | Slotregel | Exit |
|---|---|---|
| `jl-dotnet.sh build plugins/JellyLeon.Plugins.sln -c Release` | `0 Warning(s)` / `0 Error(s)` | 0 |
| plugintests, filter `FullyQualifiedName~Quality` (als 568) | `Passed!  - Failed: 0, Passed: 19, Skipped: 0, Total: 19` | 0 |
| plugintests volledig (als 568, eigenaarfixture) | `Passed!  - Failed: 0, Passed: 841, Skipped: 0, Total: 841` (na rebase op S-G3-04) | 0 |
| `python tools/jelly-leon/check_fork_consistency.py` | `Forkconsistentie in orde: basis v12.4 …` | 0 |
| `python tools/jelly-leon/patch_register_check.py` | `Patchregister in orde.` | 0 |
| `python tools/jelly-leon/upstream_gedrag_check.py --overzicht` | `Upstream-gedrag (serverdeel) in orde: 23 ankers …` | 0 |
| `python tools/jelly-leon/contract_drift.py` | `Contractkopieën in orde …` | 0 |
| `bash tools/jelly-leon/test_forktools.sh` | `580 passed` | 0 |

De CI-run op de eindcommit staat in het rapport van de stap.

## Niet getoetst in deze stap

- Laden in stock `jellyfin/jellyfin:12.4` en de stock-client-smoketest: in de volledige CI-set (`jelly-leon-ci.yml`).
- Differentiële controle-run stock ↔ Jelly Leon met Quality aan (JLT-35): volgt in S-G3-27.
- Echte bibliotheek, echte mount op de NAS (JLT-39): NIET GEVALIDEERD (echte NAS).
- Opdrachtbouwer voor ffmpeg/ffprobe, stabiele spoorsleutel, `/cache/jelly-leon/quality` en het event bij Q13: latere stappen.
