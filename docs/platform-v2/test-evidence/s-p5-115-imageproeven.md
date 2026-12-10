# S-P5-115: eindimage `jelly-leon:poort` en imageproeven (P-jelly-leon, C1.3-JL-09, JLT-63/64/65)

Image `jelly-leon:poort`: `sha256:6bf0393ff9203a05a1537f5e0fa7b9782138f6fa43d094773bc38d2d49932dfc`, 899.606.701 bytes,
forkversie `12.4.0-jl.2`, webclient van `jelly-leon-web` op `6bca2f7ab49574c15ac3395776ad6054ae03f177`. Gebouwd achter
`docker-build.lock` met `nice -n 10`. Alle proeven Sim-getest op de ontwikkelmachine; plugin- en runtimeproeven als uid 568
(de fork weigert opslag voor elke andere gebruiker).

| Proef | Uitkomst | Bewijs |
|---|---|---|
| Levenscyclus | 64/64 | [s-p5-115-image-lifecycle.json](s-p5-115-image-lifecycle.json) |
| Terugval naar stock (rollback-sim) | 10/10 | [s-p5-115-rollback-sim.json](s-p5-115-rollback-sim.json) |
| Upgrade op gevulde database | 18/18; na de migratie per tabel stock 12.x = Jelly Leon 12.x (geen vergelijking vóór/na): Users 5, UserData 9, BaseItems 17, Permissions 120, Preferences 65, Devices 5, MediaStreamInfos 6, ActivityLogs 24, `__EFMigrationsHistory` 107; negatieve proef: de oude 10.11-image kan de bijgewerkte database niet gebruiken (aanmelden HTTP 500), zoals verwacht. Vóór = na is per gebruiker via de API bewezen (0 verschillen) en met de byte-gelijke database na het terugzetten; niet meegeteld: twee eerdere pogingen die niet binnen 150 s startten omdat `/config` door de umask van de shell groepsschrijfbaar (775) was, wat de entrypoint terecht weigert | [s-p5-115-upgrade-proef.json](s-p5-115-upgrade-proef.json) |
| Compat tegen stock (JLT-63/64, lokaal deel) | 5/5 met alle P5-modules uit; moduleproef met alle P5-modules aan als 568 16/16; negatieve compatproef exit 1 | [compat](s-p5-115-compat-api.json), [moduleproef](s-p5-115-compat-api-moduleproef.json), [negatief](s-p5-115-compat-api-negatief.json) |
| Upstream-gedrag runtime | 12/12 als 568 | [s-p5-115-upstream-gedrag-runtime-568.json](s-p5-115-upstream-gedrag-runtime-568.json) |
| Startfilter-spike | 32/32 | [s-p5-115-startupfilter-spike-jelly-leon.json](s-p5-115-startupfilter-spike-jelly-leon.json) |
| Pluginproef als 568 | B03-002 9/9, JLT-64 125/125, JLT-65 46/46, JLT-68 495/495 | [s-p5-115-pluginproef-rapport.json](s-p5-115-pluginproef-rapport.json) |
| Imagebewaking (C1.3-JL-09) | `tools/analysewerker/imageproef.sh` op `jelly-leon:poort` exit 0 (SBOM-controle, verboden pakketten, zoek naar modelgewichten, ondertitelproef); negatieve proefimages (verboden pakket, modelgewicht) elk exit 1 en daarna met `docker image rm` op naam verwijderd | logs in de werkmap |
| Bewaking beperkte testdata | `b03h guard --image jelly-leon:poort`: in orde | |
| Groei van de image | 32.397.932 bytes boven de basis (grens 201.326.592) | [s-p5-115-analysewerker-groei.json](s-p5-115-analysewerker-groei.json) |
| Manifest | `jl-manifest validate --strict` op de pin: geldig, 0 fouten, 0 waarschuwingen; manifest ongewijzigd (geen model-apps) | [s-p5-115-manifest-rapport.json](s-p5-115-manifest-rapport.json) |
| Plugintests (als 568) | 1796 passed, 5 skipped, 0 failed | |
| Analyzerproef | 326 verboden aanroepen geven elk precies de verwachte bouwfout | |

Afwijkingen van de bouwomgeving (geen productgedrag): proeven als uid 568 uit een `git archive`-kopie onder `/var/tmp`
(568 kan `/home` niet lezen; `/tmp` is tmpfs en wordt geweigerd), `umask 022` voor `/config`. Als uid 1000 geeft de
upstream-gedragsproef 11/12; dat komt door de proces-uid, niet door de image.

NIET GEVALIDEERD: de echte NAS (TrueNAS Custom App, eigen datasets en rechten), hardware-acceleratie op de NAS.
