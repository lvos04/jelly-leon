# ADR-0045 — B03-074: ondertitel- en hoofdstuksignalen en families van terugkerende fragmenten

- **Status:** Aanvaard (2026-12-01, S-G3-22). Plugindeel van B03-074; het bewijs op echte afleveringen is Geblokkeerd (BG-34).
- **Werkpakket:** B03-074 (JLT-53, JLT-57).
- **Bewijs:** `plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Segments/SegmentSignalenTests.cs` en `SegmentFamilieTests.cs`;
  `tools/analysewerker/tests/test_bestandspas.py`.
- **Bouwt voort op:** ADR-0018 (planner), de audio-engine van B03-072 en de beeldpas van B03-073.

## Besluit

1. **Hoofdstuknamen** (NL, EN en Japans in Latijns schrift) wijzen een type aan via `HoofdstukSignalen.Type`. Dummynamen en
   genummerde namen ("Hoofdstuk 3") geven niets.
2. **Ondertitelcues** komen uit de bestandspas (cachelaag versie 3): per ingebed tekstspoor de cues, een stabiele
   spoorsleutel en een vlag `machinevertaling` (afgeleid van de spoortitel; de titel zelf wordt niet bewaard). Een spoor
   zonder sleutel of zonder expliciete vlag telt niet. Een extern `.srt` naast de video is een terugval achter de ingebedde
   sporen (alleen lezen, hoogstens 2 MiB, geen koppeling, geen tool). Een F3-machinevertaling is nooit bewijs. De cuebron is
   `ingebed vóór extern`, dan audiotaal, dan sleutel; een extra extern spoor verandert de keuze dus niet.
3. **Fusie** (`SegmentFusie`) is zwak bewijs in log-odds met vaste gewichten (niet gekalibreerd op echte data). Cues zetten
   nooit een grens (ondertitels kunnen verschoven zijn); ze verhogen alleen de zekerheid van een audiovak binnen 5 s, of
   degraderen een herhaald, dialoogzwaar "intro" zonder muziek tot terugkerend fragment.
4. **Families.** De audio-engine geeft elke familie een rol; een familie zonder segment blijft intern `recurring`
   ("terugkerend fragment") en wordt niet gepubliceerd. Families staan in `segments.db` (tabel `families`) met een
   stabiel id (overlap van leden) en een menselijk label. Route 7 `GET /media/v1/segments/families?series_id` toont ze; route 8
   `PUT /media/v1/segments/families/{familyId}` (redacteur, `If-Match`, `Idempotency-Key`) zet het label
   (intro, credits, recap, preview, commercial, recurring, ignore). Het label geldt voor alle leden, ook in nieuwe
   afleveringen, als afgeleid vak (`propagated`); een handmatig of bevestigd vak gaat voor. `ignore` onthoudt de afwijzing.
   Een gewone gebruiker krijgt 403 `not_editor`, een kindprofiel 403 `kid_profile`.

## Gevolgen en grenzen

- Kijkgeschiedenis, MediaGuard en Emby worden niet geraakt; alleen `segments.db` en de bestandspascache (additief, versie 3).
- Open: een gewijzigd extern `.srt` zit niet in de groepsvingerafdruk; familielabels staan niet in de exportbundel; de
  gewichten zijn niet gekalibreerd. Pioneer One E02-E06: NIET GEVALIDEERD (echte NAS): bevestigde labels van echte afleveringen nodig (BG-34).
