# ADR-0043 — B03-053: de jobtypes `quality.*` en hun kostenmodel in de ene planner

- **Status:** Aanvaard (2026-12-01, S-G3-02). Bouwt voort op ADR-0018 (planner en GPU-budget), ADR-0035 (uitvoering),
  ADR-0040 (taaktypen met kosten per codecklasse, F6) en ADR-0041 (fundament Quality).
- **Werkpakket:** B03-053 en JLT-36 (alleen het deel regels; de meting volgt met het exclusieve meetslot in S-G3-12).
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Core/PlannerTests.cs` (tests `Quality_…`) en
  `docs/platform-v2/test-evidence/s-g3-02-quality-jobtypes.md`.

## Context

BOUWPLAN F4.3.4 laat F4 geen eigen planner of werker bouwen: F4 levert jobtypes met een kostenklasse per codec en resolutie
aan de ene planner (B03-018). Quality kende alleen het prototype-jobtype `quality.scan`. De planner kent sinds golf 1 en F6
al alles wat de regels vragen (één rij, hooguit één zware taak, pauze binnen 5 s, hervatten na 10 minuten rust, noodstop,
onbekende MediaGuard, bezette CPU-lane); wat ontbrak was het aanmelden van de jobtypes van F4.

## Besluit

1. **Zeven jobtypes** bij de planner: `quality.inventory`, `quality.structure`, `quality.sample`, `quality.full_pass`,
   `quality.dialogue_contrast`, `quality.verify` en `quality.readback`. `QualityModule` implementeert `ITaakKosten`
   (zoals F6) en geeft per jobtype threads, prioriteit en een schatting per codecklasse (`h264_1080p`, `hevc10_4k`).
   `quality.scan` blijft bestaan en blijft het eerste jobtype van de module: de kenmerkendienst vraagt het eerste zware
   jobtype van afnemer F4 (`BatchWachtrij.VraagAan`), en de bestaande belastingtest en het bewijs van golf 1 gebruiken het.
   Alleen `quality.scan` wordt nu door `BatchTaken` in de rij gezet; de zeven nieuwe jobtypes worden pas door de stappen
   die hun werk bouwen (S-G3-11 en verder) aangevraagd.
2. **Kostenklasse** (`PlannerRegels.Kosten`): `quality.inventory` kost niets (geen proces); `quality.dialogue_contrast`
   is licht (leest alleen de gedeelde spraakkaart uit de featurecache, geen mediabestand); `quality.structure`,
   `quality.sample`, `quality.full_pass`, `quality.verify` en `quality.readback` zijn zwaar, want ze openen en lezen een
   mediabestand en mogen dus alleen via de werker, hooguit één tegelijk. Het BOUWPLAN noemt `structure`, `sample` en
   `verify` "niet zwaar" of "licht"; de planner kent bij "licht" alleen werk zonder mediabestand, dus telt ze hier als zwaar
   (veilige kant: nooit overdag, nooit tijdens kijken).
3. **Kosten per codec en resolutie** zijn een bovengrens uit de ontwikkelmachinetabel van F4.3.5 (CPU-seconden per
   gedecodeerde mediaseconde, naar boven afgerond; geheugenklasse 1080p tot 200 MiB, 4K tot 768 MiB; hooguit 2 threads).
   Ze vallen binnen `PlannerRegels.KostenAfwijking`; de wachtrij weigert een taak met een schatting daarbuiten.
4. **Prioriteit** (hoger gaat eerder, binnen gelijke prioriteit de oudste): `readback` 3 (volgt op een MediaGuard-actie,
   dus klasse "nieuw of vervangen"), `structure` en `sample` 2, `verify` 1, `full_pass` en `dialogue_contrast` 0 (gelijk aan
   `quality.scan`). Zo gaan de goedkope niveaus 0, 1 en 1,5 vóór niveau 2. De prioriteit van het item zelf (nieuw of
   vervangen, melding, Next Up, rest) geeft de aanvrager bij `BatchWachtrij.Voeg` mee.
5. **Regels** blijven één plek (`PlannerRegels.Beslis` en `BudgetBeslisser`), voor alle modules gelijk: live gaat voor
   MediaGuard gaat voor B03-batch; alleen zonder actieve Jelly Leon-sessie; het pauzesein gaat binnen 5 s uit na
   `PlaybackStart` en geldt de hele procesgroep; hervatten pas na 10 minuten rust; geen zware taak bij een bezette
   MediaGuard-CPU-lane, een noodstop of een onbekende MediaGuard op de NAS (veilige stand). Er is geen eigen venster of
   eigen drempel voor Quality.

## Bewust niet gebouwd (vervolgpunten)

- **Alleen een bezette GPU-lane:** het werkpakket laat een scan dan op de CPU toe (hooguit 2 threads). De planner houdt
  sinds ADR-0018 (G6c) bij elke lopende MediaGuard-encode geen batch, omdat de witte lijst van `app/status` niet toont welk
  bestand wordt geëncodeerd; de planner slaat alleen een bestand over dat MediaGuard in `encoding/jobs` meldt. Dat te
  versoepelen voor Quality raakt het gedeelde besluit G6c en de belastingtest van golf 1 (deel A) en vraagt een besluit van
  de regisseur. Tot dan geldt de veilige stand: bij een bezette GPU-lane start Quality niets.
- **Stroomonderbrekers:** de onderbreker voor opslagfouten (3 verschillende bestanden in 60 minuten) bestaat al in de
  planner (`LeesfoutBreker`); de onderbreker voor massawezen volgt met het wezen-gedrag van Quality (S-G3-14 en verder).
- **Dagbudget in wandminuten, rustperiodes overdag en de achterstandsschatting per codecklasse in de UI:** later; de
  planner toont per jobtype nu al de kosten en de gemeten gemiddelde duur (`taaktypen`).
- **De werker** voert voor afnemer F4 nog steeds de bestaande bestandspas uit; per jobtype andere werkzaamheden volgen
  met de stappen die ze bouwen.

## Gevolgen

- `GET /media/v1/planner` toont voortaan zeven extra `taaktypen` van module `quality` (schema ongewijzigd; geen nieuwe
  velden of waarden).
- De kostencijfers zijn een schatting tot de meting van JLT-36 in het exclusieve meetslot (S-G3-12): NIET GEMETEN.
- Geen kijkgeschiedenis, MediaGuard-voortgang of Emby geraakt: het werk is alleen aanmelden van jobtypes en kosten.
