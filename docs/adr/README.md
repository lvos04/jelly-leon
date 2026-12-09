# Architectuurbesluiten (ADR) — jelly-leon

Elke keuze in deze fork die afwijkt van "upstream Jellyfin ongewijzigd laten" of die het platformcontract
(`docs/platform-v2/PLATFORM_CONTRACTEN.md`, versie 1.3) interpreteert, staat hier als ADR.
Status: `Voorgesteld` → `Aanvaard` → (`Vervangen door ADR-xxxx`).

| ADR | Titel | Status |
|---|---|---|
| [ADR-0001](ADR-0001-plugin-voor-core-patch.md) | Plugin/extensie vóór core-patch; core-patches alleen via patchregister | Aanvaard |
| [ADR-0002](ADR-0002-plugins-los-van-upstream-solution.md) | Plugins in `plugins/<Naam>/`, eigen solution, tegen dezelfde Jellyfin-versie | Aanvaard |
| [ADR-0003](ADR-0003-branding-zichtbare-naam.md) | Branding: alleen zichtbare naam "Jelly Leon", technische identiteit blijft "Jellyfin" | Aanvaard |
| [ADR-0004](ADR-0004-gpl-verplichtingen.md) | GPL-2.0-verplichtingen (bron, LICENSE, credits) | Aanvaard |
| [ADR-0005](ADR-0005-versieschema.md) | Versieschema `<upstream>-jl.N` | Aanvaard |
| [ADR-0006](ADR-0006-upstream-sync.md) | Upstream-sync via `sync/<tag>`, nooit automatisch naar productie (EX48) | Aanvaard |
| [ADR-0007](ADR-0007-upstream-workflows-in-fork.md) | Upstream-GitHub-workflows in de fork: wat draait, repository-guards | Aanvaard |
| [ADR-0008](ADR-0008-alles-in-een-image.md) | Alles-in-één image `ghcr.io/lvos04/jelly-leon` als standaard Custom App | Voorgesteld (lokaal volledig gebouwd en Sim-getest) |
| [ADR-0009](ADR-0009-upstream-risicos-niet-patchen-in-p0.md) | Bekende upstream-risico's (anoniem streamen, één GPU) vastleggen, niet patchen in P0 | Aanvaard |
| [ADR-0010](ADR-0010-ci-sdk-kanaal-en-openapi-drift.md) | CI: .NET-SDK-kanaal uit global.json en structurele OpenAPI-driftcontrole | Aanvaard |
| [ADR-0011](ADR-0011-upgrade-12x-voor-p4.md) | Server naar de nieuwste stabiele Jellyfin 12.x (.NET 10) vóór P4, als aparte fase (besluit gebruiker) | Aanvaard; uitgevoerd in P4-0 op v12.4 (ADR-0027, Sim-getest) |
| [ADR-0012](ADR-0012-contract-1-2.md) | Contract 1.2: manifest §9 (GPU-parameter), Custom App-instructie, Custom User met no_new_privs, Hub-adapter v1 | Aanvaard (Sim-getest) |
| [ADR-0013](ADR-0013-ci-echte-web-build.md) | CI bouwt de image met de echte jelly-leon-web-build op een vaste commit | Aanvaard |
| [ADR-0014](ADR-0014-healthcheck-zonder-root.md) | Docker-healthcheck zonder root-rechten (curl als 568, no_new_privs) | Aanvaard (Sim-getest) |
| [ADR-0015](ADR-0015-b03-basis-12x-en-overname-emby.md) | B03: Jellyfin 12.x als basis en overname van de bestaande mediaserver (Emby; ook Jellyfin als D07 dat meet); vult ADR-0011 aan | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0016](ADR-0016-b03-een-plugin-met-modules.md) | B03: één serverplugin `Jellyfin.Plugin.JellyLeon` met modules | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0017](ADR-0017-b03-analysewerker-en-bestandspas.md) | B03: één analysewerker, één Python-omgeving, één bestandspas | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0018](ADR-0018-b03-planner-en-gpu-budget.md) | B03: globale batchplanner en GPU-budget A310 / UHD 770 | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0019](ADR-0019-b03-upstream-gedrag-en-haken.md) | B03: register van upstream-gedrag (`UPSTREAM_GEDRAG.md`), patches en webhaken | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0020](ADR-0020-b03-opslag-en-gegevensbescherming.md) | B03: eigen opslag en gegevensbescherming; kijkgeschiedenis blijft altijd beschikbaar (HARDE EIS) | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0021](ADR-0021-b03-mediaguard-grens.md) | B03: MediaGuard — één viewerclient, geen mutaties; MediaGuard volgt Emby én Jelly Leon (Δ-MG-DUAL) | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0022](ADR-0022-b03-post-credit-bescherming.md) | B03: post-credit-scènes beschermen met segmentgrenzen, zonder nieuw segmenttype | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0023](ADR-0023-b03-licenties.md) | B03: licentiebeleid voor code, modellen en testdata | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0024](ADR-0024-b03-clientrollen.md) | B03: clientrollen; stock-clients nooit geweigerd of aangepast zonder opt-in | Aanvaard (plan goedgekeurd 2026-11-09; uitvoering later) |
| [ADR-0025](ADR-0025-b03-015-eigen-overnametool-niet-jellyplex-watched.md) | B03-015: eigen overnametool (alleen-lezen uit Emby) in plaats van JellyPlex-Watched | Aanvaard (bouwerbesluit B03-015 A2) |
| [ADR-0026](ADR-0026-b03-016-harnas-corpus-clientmatrix-baseline.md) | B03-016: één harnasraamwerk voor corpusgenerator, clientmatrix en baselines van stock Jellyfin | Aanvaard (bouwerbesluit B03-016) |
| [ADR-0027](ADR-0027-p4-0-uitvoering-12x.md) | P4-0 uitgevoerd: herbasis op v12.4, downgradeweigering, register UG-GEM en gekozen interpretaties | Aanvaard (Sim-getest) |
| [ADR-0028](ADR-0028-contract-1-3.md) | Contract 1.3: kopie en drifttest, EVIDENCE §11, healthcheck §2.2 (controlevlag), manifest §9 (monitorplan, post_install_checks, accepted_findings, CI met `--strict`) | Aanvaard (Unit-getest en Sim-getest) |
| [ADR-0029](ADR-0029-b03-017-prototype-een-dll-eigen-ed25519-host-sqlite.md) | B03-017: prototype met twee modules (Devices, Quality) — één DLL, Ed25519 alleen controleren in eigen C#, SQLite van de host, één routetabel | Aanvaard (Unit-getest; Sim-getest via JLT-68) |
| [ADR-0030](ADR-0030-b03-017-foutcatalogus-pipeline-en-1-mib-per-route.md) | B03-017: één foutcatalogus, één verzoekpipeline, twee soorten bewijs, 1 MiB per route (na authenticatie), idempotentie en `jti` | Aanvaard (Unit-getest; Sim-getest via JLT-68) |
| [ADR-0031](ADR-0031-b03-017-hub-koppeling-jl4-en-connectorgrenzen.md) | B03-017: Hub-koppeling JL4 (plakken, vingerafdruk, pin in de geheimenmap), connectorgrenzen, health-regels, open contractpunten | Aanvaard (Unit-getest; echte Hub NIET GEVALIDEERD) |
| [ADR-0032](ADR-0032-b03-017-analyzer-verboden-apis-en-generator-web-config.md) | B03-017: analyzer voor verboden API's (JL0001–JL0004, witte lijst per API en klasse, proefassembly die de build laat falen) en generator voor de web-`config.json` | Aanvaard (Unit-getest; echte build in CI) |
| [ADR-0033](ADR-0033-b03-017-spike-istartupfilter-1-mib-voor-authenticatie.md) | B03-017: spike `IStartupFilter` — een laag uit de plugin vóór routing en authenticatie werkt op stock 12.4 (413 vóór 401 bij meer dan 1 MiB); blijft standaard uit tot het contract de volgorde wijzigt | Aanvaard (Sim-getest; echte NAS NIET GEVALIDEERD) |
| [ADR-0034](ADR-0034-b03-009-mediaguard-viewerclient-via-de-hub.md) | B03-009: MediaGuard-viewerclient via de Hub zonder sleutel in Jelly Leon (BG-04); standaard geen vervoer en status `onbekend`; rolcontrole fail-closed, routes- en veldenwitte lijst; `IsKid` (B03-010, deel) | Aanvaard (Unit-getest; echte Hub en MediaGuard NIET GEVALIDEERD) |
| [ADR-0035](ADR-0035-b03-018-uitvoering-planner-budget-en-werkerinterface.md) | B03-018: uitvoering planner, budget en werkerinterface (stand na ronde 3) — één planner met regels zonder toestand, leesfoutonderbreker, `GeenWerker` als standaard, batch nooit op een GPU, beheerroute `GET /media/v1/planner`; wat open is staat in de ADR | Aanvaard (Unit-getest; echte NAS NIET GEVALIDEERD) |
| [ADR-0036](ADR-0036-b03-015-overname-assistent-in-het-beheer.md) | B03-015 — Overname-assistent in het beheer van Jelly Leon, met de interpreter van de analysewerker en akkoord per verschil | Aanvaard (ontwerp, bouw in S-P40-82) |
| [ADR-0038](ADR-0038-b03-018-werkerbewaker-en-socket.md) | B03-018: werkerbewaker en unix-socket — stam en dienst als subreapers, socket in `/run/jelly-leon` (0700, 568, peercontrole), berichten ≤ 1 MiB, check `worker` uit de laatste ping, `WerkerSocket` als enige netwerkklasse | Aanvaard (unit-getest en herhaalproef lokaal; echte NAS NIET GEVALIDEERD) |
| [ADR-0039](ADR-0039-f5-s2-spike-actionfilter-en-drm-fdinfo.md) | F5-S2 (b) en (e): een globaal MVC-actionfilter uit de plugin ziet en vult PlaybackInfo aan zonder upstream-wijziging (alleen in de proefbouw; de gewone bouw vraagt een eigen ADR); DRM-fdinfo van ffmpeg is leesbaar als 568 | Aanvaard (Intel-iGPU-getest op de ontwikkelmachine; A310, UHD 770 en echte NAS NIET GEVALIDEERD) |
| [ADR-0040](ADR-0040-b03-078-f6-planner-mediaguard-en-connector.md) | B03-078: F6 in de ene planner (taaktypen met kosten per codecklasse, `mg_auth_missing`, noodstop), MediaGuard alleen lezen (status, encoding/jobs, events/recent, recovery/transactions/{id}; geen `mediaserver/status`), health `segments` en connector-items `segment_coverage` en `segment_review` | Aanvaard (Sim-getest; meting JLT-58 NIET GEMETEN; echte NAS, MediaGuard en Hub NIET GEVALIDEERD) |
| [ADR-0041](ADR-0041-b03-050-quality-fundament.md) | B03-050: fundament van Quality (versietabel `qc_schema`, kopie vóór migratie, mislukte migratie `degraded`, schrijfbare mount `down` en 0 scans, waarschuwing bij schrijvende bibliotheekopties, geen enkele analyzeruitzondering in Quality, Q1/Q13/Q14) en de bewuste afwijkingen (404 bij module uit, online back-up-API) | Aanvaard (Unit-getest; differentiële run volgt in S-G3-27; echte NAS NIET GEVALIDEERD) |
| [ADR-0043](ADR-0043-b03-053-quality-jobtypes-in-de-planner.md) | B03-053: de zeven jobtypes `quality.*` met kostenklasse en schatting per codec en resolutie in de ene planner (geen eigen planner of venster), prioriteit, en bewust niet gebouwd: Quality bij een bezette GPU-lane (G6c) | Aanvaard (Unit-getest; meting JLT-36 NIET GEMETEN; echte NAS NIET GEVALIDEERD) |
| [ADR-0042](ADR-0042-b03-010-streamroutes-zonder-inlog-meting-en-spike.md) | B03-010: video-, audio- en ondertitelstream zijn in 12.4 zonder inlog open; proxymeting per client (webclient en Android-app vragen ze alleen met geldige aanmelding op); spike-filter in de proefbouw geeft 401 zonder aanmelding en is uit gelijk aan stock; keuze pluginfilter met uitzondering per klasse (S-G3-10), core-patch als alternatief | Aanvaard (Sim-getest; tv-app, echte apparaten en echte NAS NIET GEVALIDEERD) |
| [ADR-0044](ADR-0044-b03-006-metadata-externe-ids-en-correcties.md) | B03-006 (serverdeel): module Metadata met externe ID's en afleveringskoppeling met versie en zekerheid in eigen metadata.db, correcties van de beheerder die een verversing overleven, conflictlijst, 409 bij twee bestanden op één aflevering, vertraagde scan via de ene planner (`metadata.scan`); schrijft nooit in Jellyfin, jellyfin.db, kijkgegevens of MediaGuard | Aanvaard (Unit-getest; echte NAS NIET GEVALIDEERD) |
| [ADR-0045](ADR-0045-b03-074-ondertitel-hoofdstuksignalen-en-families.md) | B03-074: hoofdstuk- en ondertitelsignalen (cues uit de bestandspas, machinevertalingen nooit bewijs, zwakke fusie zonder grenzen te verschuiven), families van terugkerende fragmenten en routes 7 en 8 met label van een redacteur | Aanvaard (Unit-getest; echte NAS NIET GEVALIDEERD; BG-34) |
| [ADR-0046](ADR-0046-b03-022-watch-zichtbaarheid-en-uitnodigingen.md) | B03-022: zichtbaarheid (standaard huishouden, BG-11) als filter in de decorator, uitnodigingen met één reden `niet_uitnodigbaar`, systeembericht alleen via InviteNotifier, deelnemer verwijderen via LeaveGroup met gepseudonimiseerde audit en een alleen-lezen rechtencontrole; aanvulling B03-023: kinderregels met verzorgers (`KidGuardians`), alleen lokaal netwerk, wachtrijcontrole en toegangstijden | Aanvaard (Unit-getest; echte NAS NIET GEVALIDEERD) |
| [ADR-0047](ADR-0047-b03-002-anime-overlay-bibliotheeksecties.md) | B03-002 (serverdeel): anime apart van films en series als overlay bij het lezen met de ene anime-regel van F2 (`AnimeRegel`), route `GET /media/v1/metadata/sections/{section}` met externe ID's en de toegang van de server, veld `section` in het beheerbeeld; items nooit samenvoegen of splitsen, geen schrijfactie in Jellyfin of de kijkgegevens; webdeel nodig (S-G3-31) | Aanvaard (Unit-getest en Sim-getest op stock 12.4; echte NAS NIET GEVALIDEERD) |
| [ADR-0048](ADR-0048-b03-026-watch-volgmodus.md) | B03-026 (serverdeel): volgmodus voor clients zonder SyncPlay (BG-10 optie 1): drie routes (E11-E13), spiegelen van Play, Pause, Unpause, Seek en volgende aflevering met de eigen sessie als controllingSessionId (nooit leeg, analyzer JL0001), toestandscontrole voor Pause en Unpause, correctie boven 2 s hooguit één per 15 s, label "Volgen (±2 s)"; stopt bij weggevallen controller of lidmaatschap | Aanvaard (Unit-getest; emulatorbewijs volgt in S-G3-21; Swiftfin en echte tv's NIET GEVALIDEERD) |
| [ADR-0049](ADR-0049-b03-063-lanewrapper-of-core-patch.md) | B03-063 (spike F5-S2 (a)): lanewrapper `jl-ffmpeg-lane` als NativeAOT-programma met `execv` (optie A): mediaan +3 ms zonder en +6 ms met socket over 200 starts, PID = ffmpeg, `q` en `Kill()` zonder wees; geen core-patch; S-G4-02: wrapper en socketdienst `LaneSocket` (SO_PEERCRED) in `plugins/JellyLeon/lane/` en module Devices | Aanvaard (Sim-getest; Intel-iGPU-getest; echte twee-GPU-opstelling NIET GEVALIDEERD) |
| [ADR-0050](ADR-0050-b03-068-serverzijdige-correctie-stock-clients.md) | B03-068 (serverdeel): `server_correction` voor stock-clients via een globaal actionfilter uit de plugin op `GetPostedPlaybackInfo` en `OpenLiveStream` (alleen `enableDirectPlay = false`, alleen na opt-in door een beheerder, alleen beperkend, nooit voor de MediaGuard-afspeeltest of een API-sleutel); beheeractie "alles van F5 verwijderen"; geen core-patch |
| [ADR-0051](ADR-0051-contractcontrole-eventnamen-verzoekgrootte-hub-pin.md) | S-G4-19 (C1.3-JL-06/07/08): contractcontrole; volledige eventtabel naast de werkwoorden van §7 (geen hernoeming: de Hub verbruikt de namen al), 1 MiB per route, foutcatalogus incl. 423, Hub-pin en MediaGuard-viewerclient nagelopen; `ContractOpsommingTests` bewaakt tabel en routes | Aanvaard (Unit-getest; echte Hub NIET GEVALIDEERD) |
| [ADR-0052](ADR-0052-b03-008-scenezoeker-ondertitelcues.md) | S-G4-49 (B03-008): scènezoeker zoekt in P4 alleen in de tekst van bestaande ondertitelsporen; eigen index in `subtitles.db`, bouw via de planner (PlaybackStart pauzeert), routes `/media/v1/search` en `/media/v1/scenes` onder module Subtitles; rechten per gebruiker, verborgen = geen treffer (EX36); ASR, omschrijving en scènedetectie wachten op BG-06 (P5) | Aanvaard (Unit-getest; echte NAS NIET GEVALIDEERD) |
| [ADR-0053](ADR-0053-p5-model-apps-adresregel-en-vertaling.md) | S-P5-100/102/104 (B03-044, B03-045, C1.3-JL-09): één adresregel voor model-apps (loopback, RFC 1918, ULA; per verbinding getoetst, geen doorverwijzing) en één vervoerder `ModelAppVervoer`; mt-client alleen via de validator (`/readyz`, `/translate/v1/models`, `/translate/v1/batch`), 501/503 nooit gesimuleerd succes, geheim alleen in de geheimenmap; taaktype `subtitle.translate` standaard uit, pijplijn in de plugin (niet in de werker), uitvoer in eigen opslag met herkomst machinevertaling; image weigert modelpakketten en -gewichten | Aanvaard (Unit-getest; Sim-getest; echte NAS NIET GEVALIDEERD) |

## B03 2.0 — herkomst van de ADR's

Het bouwplan `docs/platform-v2/02_BOUWPLANNEN/B03_UNIVERSELE_MEDIASERVER.md` (versie 2.0, door de gebruiker goedgekeurd op
2026-11-09) bevat dertien ADR-voorstellen ADR-B03-01…13. De voorstellen die deze fork raken staan hier als ADR-0015…0024,
inhoudelijk letterlijk (met de aanvullingen van 2026-11-09: Emby, HARDE EIS en Δ-MG-DUAL). Aangepast zijn alleen de kop
(nummer, status, herkomst), de testverwijzingen in de kop van ADR-0015 en ADR-0020 (JLT-70…74), bestandspaden naar deze repo
en de onderlinge verwijzingen; ADR-0015 heeft één slotregel over het vervolgbesluit JellyPlex-Watched. De overige
voorstellen zijn platformbesluiten van ai-server-manager.

| Voorstel | Onderwerp | Hier | Elders |
|---|---|---|---|
| ADR-B03-01 | 12.x-basis en overname (Emby; Jellyfin als D07 dat meet) | ADR-0015 (vult ADR-0011 aan) | ai-server-manager ADR-0020 (HARDE EIS en Emby-overname op platformniveau) |
| ADR-B03-02 | één plugin met modules | ADR-0016 | — |
| ADR-B03-03 | analysewerker en bestandspas | ADR-0017 | — |
| ADR-B03-04 | planner en GPU-budget | ADR-0018 (uitvoering: ADR-0035, ADR-0038) | — |
| ADR-B03-05 | foutcatalogus; 1 MiB per route | ADR-0030 | ai-server-manager ADR-0016 |
| ADR-B03-06 | Hub-koppeling (JL4) en privacy | ADR-0031 | ai-server-manager ADR-0017 |
| ADR-B03-07 | upstream-gedrag, patches en webhaken | ADR-0019 | webdeel in jelly-leon-web |
| ADR-B03-08 | opslag en gegevensbescherming (HARDE EIS) | ADR-0020 | ai-server-manager ADR-0020 |
| ADR-B03-09 | MediaGuard-grens (Δ-MG-AUTH per server, Δ-MG-DUAL) | ADR-0021, ADR-0034 (BG-04: via de Hub) | ai-server-manager ADR-0018 (contractkant); media-guard-ultimate |
| ADR-B03-10 | post-credit-bescherming | ADR-0022 | — |
| ADR-B03-11 | licenties | ADR-0023 | geldt voor alle B03-repos |
| ADR-B03-12 | clientrollen | ADR-0024 | jelly-leon-web, jelly-leon-clients (verwijzing) |
| ADR-B03-13 | optionele model-apps | — | ai-server-manager ADR-0019 |

Let op: ADR-nummers in de byte-gelijke kopieën uit het pakket (`docs/platform-v2/`, o.a. "ADR-0016…0020 in `docs/adr/`" in
het bouwplan en "ADR-0020" in `04_BESTAANDE_APPS/A02_EMBY.md`) verwijzen naar ai-server-manager; ADR-0001…0011 in het
bouwplan zijn de ADR's van deze repo. De beoordeling van JellyPlex-Watched (B03-015 stap A2) staat in ADR-0025: eigen overnametool
(`tools/emby-overname`), geen hergebruik.
