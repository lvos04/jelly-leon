# ADR-0040 — B03-078: F6 in de planner, MediaGuard alleen lezen en de connector voor de Hub

- **Status:** Aanvaard (2026-11-30, S-G4-17). Werkt ADR-0018 en ADR-0035 (planner), ADR-0034 (viewerclient) en ADR-0037
  (segmentprovider) uit voor F6. De besluiten daarvan blijven staan.
- **Werkpakket:** B03-078 (serverdeel), JLT-58 (deel Jelly Leon). De Hub-kaart volgt in S-G4-38.
- **Bewijs:** `plugins/JellyLeon/tests/…/Core/PlannerTests.cs`, `Core/MediaGuardTests.cs`, `Segments/SegmentConnectorTests.cs`
  en `tools/analysewerker/tests/test_beeldpas.py`, alles tegen nepdiensten en de MediaGuard-simulator in de tests. De meting
  van JLT-58 in het meetslot is NIET GEMETEN (machinelast boven 4). De echte NAS, MediaGuard en de Hub zijn NIET GEVALIDEERD.

## Context

F6 (segmentanalyse) moet in de ene planner van golf 1 lopen, zonder eigen planner, werker of budget, en MediaGuard alleen
lezen via de ene viewerclient (BOUWPLAN F6.10, BG-04). De Hub krijgt alleen aantallen en ondoorzichtige ID's (F6.5.6).

## Besluit

1. **Taaktypen en kosten.** De module meldt `segments.audio`, `segments.tail_keyframes`, `segments.window_video`,
   `segments.align` en `segments.classify` met een kostenschatting per codecklasse (`h264_1080p`, `hevc10_4k`) via
   `ITaakKosten`: hooguit 2 threads, geheugenklasse 1080p tot 200 MiB en 4K tot 768 MiB, prioriteit laag (-1). De wachtrij
   weigert een taak buiten die grenzen (`PlannerRegels.KostenAfwijking`). De CPU-cijfers zijn een bovengrens uit B03-073 en
   S-G2-42; die van uitlijnen en indelen zijn nog niet gemeten (in de code als `shortcut` gemarkeerd).
2. **Beeldpas in twee fasen.** Eerst de staart (`tail_keyframes`), dan de vensters (`window_video`); `GET /media/v1/planner`
   toont de fase en per taaktype kosten en reden van tegenhouden.
3. **Tegenhouden.** Op de NAS houdt de planner F6 tegen met `mg_auth_missing` zolang de dubbele MediaGuard-koppeling
   (Δ-MG-AUTH) niet klaar is. De noodstop van MediaGuard (`/api/v1/status`, `emergency_stop.active`) stopt alle nieuwe
   batchtaken. Een actieve kijksessie pauzeert zoals in golf 1.
4. **MediaGuard alleen lezen.** De witte lijst krijgt `GET /api/v1/status`, `GET /api/v1/encoding/jobs?status=…` (running,
   verifying, handing_off), `GET /api/v1/events/recent` en `GET /api/v1/recovery/transactions/{id}`, elk met een veldenlijst.
   Een route met `{id}` bestaat alleen via `MgRoute.MetId` met een positief getal; het sjabloon zelf wordt nooit aangeroepen.
   Paden uit MediaGuard blijven alleen als `BestandSleutel` (sha256 van de laatste twee padstukken) in het geheugen; er wordt
   niets bewaard of gelogd. F6 gebruikt `mediaserver/status` niet. Een bestand in encode of verificatie wordt overgeslagen;
   na `recovery.committed` zet de dienst alleen het vervangen item op opnieuw uitlijnen.
5. **Status.** Health `segments`: down bij een schrijfbare mount of 0 of meer dan 1 provider; degraded bij bevroren wezen of
   een sleutel met een andere rol dan viewer (`mg_key_wrong_role`, MediaGuard-staat `wrong_role`); unknown bij een onbekende
   mount of bij MediaGuard onbereikbaar of 401 op de NAS (`mediaguard_unknown`). Daarnaast `pause_reason` en de achterstand
   met een schatting in dagen (`soort: "schatting"`).
6. **Connector.** `segment_coverage` (aantallen per bibliotheek, achterstand en schatting, publicatiestand, laatste run) en
   `segment_review` (aantallen per serie, films per bibliotheek, per reden). ID's zijn `o_`-ID's uit `OpaakId`; nooit een
   server-ID, titel of pad. De events `media.segment_analysis.completed` en `media.segment_orphans.frozen` gaan via de ene
   outbox, na een schemacontrole die elk onbekend veld (zoals een titel, pad of gebruiker) weigert. `propose`, `apply` en
   `rollback` blijven 501.

## Gevolgen

- Geen schrijvende MediaGuard-route: de enige niet-GET op de lijst blijft het niet-muterende `audio/inspect`.
- De kostencijfers zijn een bovengrens tot de meting van JLT-58 in het meetslot er is; JLT-59 (eigen bibliotheek) blijft
  geblokkeerd.
- A310 en UHD 770: NIET GEVALIDEERD (hardware); D08 open.
