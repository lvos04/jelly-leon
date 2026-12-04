# ADR-0048 — B03-026: volgmodus voor clients zonder SyncPlay (serverdeel)

- **Status:** Aanvaard (2026-12-03, S-G3-20). Serverdeel van B03-026; de emulatorproef volgt in S-G3-21.
- **Werkpakket:** B03-026 (JLT-07 unitdeel).
- **Besluit gebruiker:** BG-10 optie 1: volgmodus voor Android TV en Swiftfin, geen clientpatch (S-G3-26 vervalt).
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Modules/WatchVolgTests.cs`,
  `Analyzer/ServerAbiWitteLijstTests.cs` (`AlleenFollowControllerSpiegeltEnNooitMetEenLegeControllingSessionId`) en de proefassembly.
- **Bouwt voort op:** ADR-0032 (analyzer), ADR-0046 (decorator, kinderregels), B03-025 (groepsslot).

## Besluit

1. **Wat het is.** Een eigen sessie van de gebruiker zonder SyncPlay (androidtv, Swiftfin, derden) volgt een groep waar hij zelf
   lid van is. De groepsacties Play, Pause, Unpause, Seek en volgende aflevering worden naar die sessie gespiegeld met
   `ISessionManager.SendPlayCommand` en `SendPlaystateCommand`. Label overal: **"Volgen (±2 s)"** (E9).
2. **Routes** (F1.5.2): `GET /sessions/followable` (E11: eigen sessies met mediabesturing buiten elke groep),
   `POST /groups/{id}/followers` met `session_id` (E12, 201) en `DELETE /groups/{id}/followers/{sessionId}` (E13). Een
   sessie van een ander account of een onbekende sessie geeft hetzelfde 403 `session_not_own` (geen orakel); een
   aanvrager die geen lid is geeft 404; een sessie in een groep 409 `session_in_group`; een sessie die al elders volgt
   409 `already_following`; zonder mediabesturing 422 `geen_mediabesturing`. De diagnose (E9) heeft een lijst `followers`
   (status actief, gestopt of niet_synchroon, label) en E2 telt `followers_count` en meldt `follow_mode` actief.
3. **Controller en rechten.** `controllingSessionId` is altijd een eigen sessie van de aanvrager die in de groep zit (het
   apparaat waarmee hij belt, anders de eerste op ID). Zo is `AssertCanControl` altijd in orde (zelfde gebruiker) en speelt
   `EnableRemoteControlOfOtherUsers` geen rol; de proef zet die rechten nergens aan. Een lege controllingSessionId geldt
   in Jellyfin als bevoegde context en is daarom nooit toegestaan: de analyzer (JL0001) weigert een lege ID bij elk
   `SendPlayCommand` en `SendPlaystateCommand`, en alleen `FollowController` mag ze sturen. Verdwijnt de controlerende
   sessie, het groepslidmaatschap of de volger, dan stopt het volgen (`controller_weg`); er is geen terugval. Dat is de
   stopregel van de opdracht, getoetst in `VerdwijntDeControllerDanStoptHetVolgenZonderLegeControllingSessionId`.
4. **Spiegelen.** De decorator meldt elk verwerkt clientverzoek (`VerzoekVerwerkt`, onder het groepsslot, na het journaal);
   Een weigering door de kindregel (wachtrij) bereikt een volger nooit. Een Pause die upstream stil negeerde (groep
   was al Paused) of een Unpause (groep was al Playing) wordt niet gespiegeld; in Waiting en Idle gaan ze altijd door, want
   daar blijft de toestand soms gelijk terwijl de bedoeling wel wisselt; Play, Seek en volgende aflevering wel, ook als upstream ze negeerde
   (bijvoorbeeld een wachtrij die voor een volwassene geweigerd wordt): dat is VERSIE 2 (spiegelen alleen bij aantoonbare
   wijziging van de wachtrij). Pause en Unpause: eerst de toestand van de volger
   lezen en alleen een commando sturen als die anders staat (androidtv zet beide om in één playPause). Na 5 s zonder de
   verwachte toestand één herhaling, daarna `niet_synchroon` zonder verder commando (wisselgevaar); Pause en Unpause
   zijn dan de enige commando's die de module nog zou sturen en ze stoppen.
5. **Titelcontrole, harde eis.** Elk commando dat het afspelen raakt (Seek als correctie of gespiegeld, Pause, Unpause, de
   herhaling, volgende aflevering) gaat alleen naar een volger als beide sessies een titel melden (`NowPlayingItem.Id`) en die
   gelijk is; anders zou hij de hervatpositie of kijkstatus van die andere titel veranderen. Is de titel anders of bij de
   controlerende sessie onbekend, dan gaat er niets uit; na de rustperiode van 15 s stopt het volgen met reden `andere_titel`
   of `titel_onbekend`. Een volger zonder titel krijgt alleen Play.
   **Correctie.** Elke seconde vergelijkt de bewaking de positie van de volger met die van de controlerende sessie (laatste
   voortgangsmelding, doorgetrokken tot nu, ouder dan 20 s telt niet). Boven 2 s verschil één Seek, hooguit één per 15 s per
   volger; een verschil in pauzestand wordt niet gecorrigeerd. Een nieuwe koppeling krijgt eerst 15 s rust.
6. **Kinderen (B03-023).** Een kind volgt alleen als lid van een groep die de decorator voor hem toelaat. De wachtrijcontrole
   gebeurt vóór het spiegelen; haalt de kinderbewaking het kind uit de groep, dan stopt zijn volger bij de eerstvolgende tik.
7. **Geen kijkgeschiedenis.** Het spiegelen schrijft niets in kijkgegevens; een volger meldt zijn eigen voortgang zoals
   elke sessie.

Gevolgen en grenzen: de koppelingen staan alleen in het geheugen (na een herstart opnieuw koppelen). Pause en Unpause bij
androidtv zijn niet te onderscheiden van wisselen; de toestandscontrole voorkomt de meeste fouten maar is op echte tv's
NIET GEVALIDEERD (hardware). Swiftfin NIET GEVALIDEERD (Mac en Xcode ontbreken). Emulatorbewijs: S-G3-21 (JLT-07, `docs/platform-v2/test-evidence/jlt-07-volgmodus.json`).

Wijziging uit S-G3-21: de emulatorproef liet zien dat de stock-androidtv (0.19.10) een `NextTrack` voor een videowachtrij
negeert (de tv bleef in de oude aflevering). De volgende aflevering gaat daarom als `Play` (PlayNow) van dezelfde wachtrij
vanaf het volgende item, met de wachtrij van de laatste gespiegelde Play. Een Play midden in het afspelen laat androidtv zijn eigen
afspeelscherm sluiten en de nieuwe sessie meenemen, en StartIndex wordt genegeerd (beide gemeten): de volger krijgt daarom eerst
Stop, na 2 s een Play van de rest van de wachtrij vanaf het volgende item; zonder bekende wachtrij of op het laatste item
blijft het `NextTrack`. Wijzigingen aan de wachtrij na de eerste Play volgt de volger niet (VERSIE 2).
