# ADR-0039 — F5-S2 (b) en (e): MVC-actionfilter op PlaybackInfo en videogeheugen per proces uit DRM-fdinfo

- **Status:** Aanvaard (2026-11-30). Uitkomst van de spikes F5-S2 (b) en (e) uit het bouwplan (B03 §F5, risico's R1 en R4).
- **Werkpakket:** S-G2-34 (golf 2); raakt B03-061 (opmerking), en later B03-063/B03-065 (golf 4, C4a) en B03-068.
- **Bewijs:** `tools/jelly-leon/e2e/spike_f5s2.py` met de proefbouw `tools/jelly-leon/bouw_spike_f5s2.sh`
  (`tools/jelly-leon/e2e/spike_f5s2_fixture/`), `tools/jelly-leon/tests/test_spike_f5s2.py`,
  `ServerAbiWitteLijstTests.GewoneBouwWeigertDeSpikeF5S2Proef` en het rapport
  `docs/platform-v2/test-evidence/f5-s2-spike-b-e.json` (17/17 uitspraken). Sim-getest; Intel-iGPU-getest
  (ontwikkelmachine, Core Ultra 9 185H, Meteor Lake, i915, kernel 7.0); NIET GEVALIDEERD (echte NAS, A310, UHD 770).

## Context

- **(b)** Een serverzijdige correctie van PlaybackInfo (golf 4, C4a) vraagt dat de plugin het antwoord van de server ziet
  en kan aanvullen, zonder upstream-code te wijzigen. R1: niet geverifieerd of een MVC-actionfilter uit een plugin in
  Jellyfin 12.x werkt. Lukt het niet, dan volgt een kleine core-patch (besluit nodig).
- **(e)** Het GPU-budget (R4, JLT-49) wil het videogeheugen per ffmpeg-proces kennen. Open vraag: geeft
  `/proc/<pid>/fdinfo/<fd>` van een `/dev/dri`-node dat in de container als gebruiker 568, of alleen als root?

## Meting

De proefbouw `SpikeF5S2` voegt één bronbestand toe (`SpikeF5S2Registrator.cs`); de gewone Release-DLL en de image
bevatten het niet (gecontroleerd op de typenamen in beide DLL's). In de proefbouw zet elke schakelaar (omgevingsvariabele
met precies de waarde `1`) één deel aan:

- `JELLYLEON_SPIKE_ACTIONFILTER`: `Configure<MvcOptions>(o => o.Filters.Add<PlaybackInfoWaarnemer>())` in de
  `IPluginServiceRegistrator`. Het filter laat de actie lopen en reageert alleen op een `ObjectResult` met een
  `PlaybackInfoResponse`: één antwoordkop `X-JellyLeon-Spike-ActionFilter: mediasources=<n>` en één logregel. De body
  blijft ongewijzigd.
- `JELLYLEON_SPIKE_FDINFO`: een `BackgroundService` die elke 2 s de `drm-`-regels uit de fdinfo van elk `ffmpeg`-proces
  logt (alleen lezen; een weigering komt als type in de log).

Drie wegwerpservers op stock `jellyfin/jellyfin:12.4` (vaste digest), kopieën van één ingerichte datamap
(QSV-profiel `stock-best`, encoding.xml bytegelijk), gestart als uid 568 met `/dev/dri`: **stock** (zonder plugin),
**spike-uit** (proef-DLL, schakelaars niet gezet) en **spike-aan** (beide schakelaars `1`). Per systeem PlaybackInfo voor
11 testvideo's × 4 profielen (jellyfin-web chromium, firefox, webkit en MediaGuard-TV) = 44 verzoeken; op spike-aan
daarna een transcode (HEVC 8-bit naar H.264 via HLS) met fdinfo-lezing als dezelfde en als een andere uid.

| Uitspraak | stock | spike-uit | spike-aan |
|---|---|---|---|
| vaste veldenlijst van PlaybackInfo (44 combinaties) | referentie | gelijk | gelijk |
| bovenste velden van het antwoord, encoding.xml | referentie | gelijk | gelijk |
| spikekop / spikelogregels (B) | geen / 0 | geen / 0 | 44/44 met het juiste aantal / 45 (44 + de PlaybackInfo van de transcode) |
| foutregels over plugin of spike | geen | geen | geen |

| Transcode op spike-aan | Uitkomst |
|---|---|
| ffmpeg | uid 568 (gelijk aan de server), `hwaccel vaapi`, encoder `h264_qsv`, 7,5x |
| fdinfo als 568 (docker exec en de lezer in de plugin) | gelezen: `drm-driver i915`, `drm-pdev 0000:00:02.0`, `drm-total-system0` ≈ 187 MB, `drm-resident-system0` ≈ 180 MB, `drm-active-system0` ≈ 57 MB, `*-stolen-local0` 0, engines render, copy, video, video-enhance, compute |
| fdinfo als uid 569 (negatief) | `Permission denied` (exit 1): de map is `0500` van de proceseigenaar |

Zonder de uitzonderingen in de analyzer gaf de proefbouw precies vier JL0001-meldingen (`Configure<MvcOptions>` als
hostoptie, `MvcOptions.Filters`, `IAsyncActionFilter` geïmplementeerd, `PlaybackInfoResponse.MediaSources`); met de
uitzonderingen achter `JL_SPIKE_F5S2` 0 fouten en 0 waarschuwingen.

## Besluit

1. **(b) gelukt.** Een globaal MVC-actionfilter uit de `IPluginServiceRegistrator` van de plugin ziet op stock 12.4 elk
   PlaybackInfo-antwoord als `PlaybackInfoResponse` vóór het schrijven, en kan het antwoord aanvullen (de kop bewijst
   dat). Er is geen upstream-wijziging nodig, dus geen core-patch. Met de schakelaar uit gedraagt de server zich als stock.
2. **(b) blijft buiten de gewone bouw.** Een globaal filter en `Configure<MvcOptions>` zijn volgens ADR-0032 JL0001
   (HostOptieWitteLijst leeg, R-HARDE-EIS-19). De uitzonderingen bestaan nu alleen onder `JL_SPIKE_F5S2`. Het filter in
   de gewone plugin (C4a, golf 4) vraagt een eigen ADR die de uitzondering per klasse toestaat, met de grens dat alleen
   de PlaybackInfo-actie geraakt wordt, en met JLT-64 met het filter aan.
3. **(e) gelukt (voor i915).** De fdinfo van een ffmpeg-proces is leesbaar als uid 568, de gebruiker van server en
   ffmpeg; niet alleen als root. De stopregel "alleen als root" geldt niet. Een andere uid krijgt hem niet.
4. Beide schakelaars staan alleen in de proefbouw; niet in het Custom App-formulier en niet in `.env.example`.

## Grenzen

- Alleen de Meteor Lake-iGPU met i915 is gemeten. Op de A310 (DG2) hoort het geheugen onder `local0` te staan en op de
  UHD 770 onder `system0`; beide NIET GEVALIDEERD. Met de `xe`-driver heten de sleutels anders.
- `drm-total`/`resident` op een iGPU is systeemgeheugen dat de GPU gebruikt, geen apart videogeheugen.
- De fdinfo is alleen leesbaar zolang server en ffmpeg dezelfde uid hebben; een aparte werker-uid (ADR-0038) vraagt een
  nieuwe meting.
- Het filter is alleen waargenomen op `POST /Items/{id}/PlaybackInfo`; andere routes en andere plugins met eigen
  globale filters zijn niet gemeten. De volledige upstream-testsuite is niet met het filter aan gedraaid.

## Gevolgen

- R1 vervalt als blokkade voor C4a: geen core-patch nodig. C4a vraagt wel een eigen ADR met een uitzondering in de
  analyzer (zie besluit 2).
- R4: B03-065/B03-068 kunnen het videogeheugen per proces uit fdinfo lezen, onder voorbehoud van de meting op de A310.
- Vervolg: de meting op A310 en UHD 770 (JLT-49), en een contracttest op de actienaam van PlaybackInfo in
  `UPSTREAM_GEDRAG.md` voordat C4a daarop leunt.

## Alternatieven

- *Core-patch in `MediaInfoController`:* niet nodig; vergroot de patchlast (ADR-0002).
- *Het filter meteen in de gewone bouw:* afgewezen; ADR-0032 verbiedt globale filters zonder eigen ADR.
- *Videogeheugen via `intel_gpu_top` of debugfs:* vraagt root of `CAP_PERFMON`; fdinfo niet.

## Aanvulling S-G2-35 — F5-S2 (c) `dynamic-range` via CDP en (f) stilte-orakel met AnalyserNode

- **Status:** Aanvaard (2026-11-30). Werkpakketten B03-060 (orakel "audio niet stil") en B03-065 (spike (c)).
- **Bewijs:** `python -m b03h spike-f5s2` (`tools/b03-harnas/b03h/spike_f5s2.py`), `tools/b03-harnas/tests/test_spike_f5s2.py`
  en `docs/platform-v2/test-evidence/f5-s2-spike-c-f.json` (11/11 uitspraken, twee gelijke runs). Sim-getest op stock
  `jellyfin/jellyfin:12.4` (vaste digest) met Playwright 1.63: Chromium 153, Firefox 155 en WebKit 26.6.

### Meting

| Spike | Waarneming |
|---|---|
| (f) Chromium, Firefox | Met geluid (sinus): niet stil, piek −16,3 dBFS. Stil AAC-spoor: stil, piek 0. Zonder audiospoor: leeg oordeel. Alle drie Direct Play met een geslaagd beeldorakel. |
| (f) WebKit | Met een MediaElementSource stokt elk item met audio bij `currentTime` ≈ 0, ook als de koppeling vóór `play()` komt. Zonder koppeling stokt alleen het eerste item met audio (ook zonder deze stap). |
| (c) CDP | `Emulation.setEmulatedMedia` met `dynamic-range: high` wordt aanvaard, maar `matchMedia('(dynamic-range: high)')` blijft onwaar. `color-gamut: p3` werkt wel. `video-dynamic-range` kent Chromium 153 niet als media-query. |
| (c) webclient | jellyfin-web 12.4 vraagt alleen breedte, `pointer`, `prefers-color-scheme` en `all` op, geen `dynamic-range`. Het profiel staat HDR10, HDR10+ en HLG toe voor HEVC, VP9 en AV1 (`supportsHdr10`: desktop-Chrome). Bij `dynamic-range: standard` kiest de client Direct Play voor AV1-HDR10. HEVC-HDR10 wordt getranscodeerd met reden `VideoCodecNotSupported`. |

De oude harnasknop op de startpagina startte direct na het inloggen soms een ander item. Het eerste item kreeg dan geen
besluit. De afspeelknop komt nu alleen van de actieve detailpagina (`.itemDetailPage:not(.hide)`).

### Besluit

1. **(f) gelukt voor Chromium en Firefox.** Het afspeelorakel van B03-060 eist "audio niet stil". Een start met
   audiospoor en een piek van hoogstens −60 dBFS na minstens 1 s voortgang telt als onterechte Direct Play.
2. **(f) WebKit: niet gemeten.** WebKit krijgt geen AnalyserNode, omdat de koppeling het afspelen laat stokken.
   Het oordeel `niet gemeten` keurt niet af en blijft in het rapport zichtbaar. Een andere browserbuild is niet nodig.
3. **(c) mislukt als emulatie, met een duidelijke uitkomst.** CDP kan `dynamic-range` in Chromium 153 niet nabootsen.
   Voor de huidige webclient doet dat er niet toe, omdat jellyfin-web 12.4 de feature niet uitleest. De HDR-keuze volgt
   uit de UA-heuristiek. Bij een SDR-scherm (`standard`) speelt AV1-HDR10 toch direct af: B2 uit F5 is daarmee gemeten.
4. Een eigen probe in Jelly Leon-web (B03-065) kan `dynamic-range` niet met deze CDP-emulatie toetsen. Toets die probe
   met een nep-`matchMedia` in een unit-test of met een init-script in de browser. CDP is daarvoor niet geschikt.

### Grenzen

- Geen echt HDR-scherm of echte tv: NIET GEVALIDEERD (hardware): echte tv's en HDR-schermen.
- Alleen headless Linux met een PipeWire-uitvoer. Op een runner zonder geluidsapparaat decodeert Chromium soms geen audio.
  Het oordeel is dan `niet gemeten`, omdat er geen voortgang met lopende AudioContext is, of stil.
- Een stil kanaal naast een hoorbaar kanaal telt als niet stil. Het orakel meet de piek van de mix, niet elk kanaal.
