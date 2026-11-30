# ADR-0022 — B03: Post-credit-scènes beschermen met segmentgrenzen, zonder nieuw segmenttype

- **Status:** Aanvaard (uitvoering later) — het B03 2.0-plan is op 2026-11-09 door de gebruiker goedgekeurd; er is
  nog niets gebouwd. Uitvoering volgens `docs/platform-v2/02_BOUWPLANNEN/B03_FASERING.md`: golf 0 nu, tegen stock
  12.4; modulewerk pas na de P4-0-gate op de 12.x-basis (ADR-0011).
- **Herkomst:** voorstel ADR-B03-10 uit het bouwplan (`docs/platform-v2/02_BOUWPLANNEN/B03_UNIVERSELE_MEDIASERVER.md` §17 (F6.3.4)). Uit F6 §3.4; door J-COMPAT het sterkste deel van de plannen genoemd.
- **Werkpakketten:** B03-007 (uitgebreid), B03-071, B03-073, B03-076; testen JLT-51, JLT-55.

## Context

- `MediaSegmentType` kent in 12.x alleen Unknown, Commercial, Preview, Recap, Outro en Intro; er is geen type voor een
  post-credit-scène. De REST-API is alleen `GET`.
- Clients springen bij "overslaan" naar `EndTicks`; zonder `EndTicks` naar het volgende item. Type Unknown voert geen client
  uit. Intro Skipper kan post-credits als Preview markeren, die dan wordt overgeslagen.
- Desktop-issue #1304: een outro tot het bestandseinde kan de speler laten vastlopen.
- De gebruiker eist knoppen "Sla intro over", "Sla samenvatting over", "Sla aftiteling over" zonder post-credit-scènes
  onbedoeld over te slaan.

## Besluit

1. **Geen nieuw enumtype en geen core-patch.** Per aftitelingblok een apart **Outro**-segment; de post-credit- of
   mid-credit-scène valt in **geen enkel** segment.
2. Outro eindigt **2,0 s vóór** de scène (`PostCreditGuardSeconds`); grenzen worden naar binnen afgerond; bij twijfel wordt
   niets overgeslagen; **Unknown** wordt nooit gepubliceerd; EOF-marge 1,0 s.
3. Standaard overal **"vragen"**, nooit automatisch overslaan; in een SyncPlay-groep wordt "Overslaan" "Vragen" (haak van F1).
4. Nieuwe segmenten eerst in **schaduwmodus** tot een QC-steekproef (standaard 3 afleveringen per serie) of menselijke
   bevestiging; publicatie gericht onder de eigen provider-ID (`CreateSegmentAsync`/`DeleteSegmentAsync`), nooit
   `forceOverwrite` of `RunSegmentPluginProviders`.
5. Na "Sla aftiteling over" of bij de "Volgende"-overlay toont de webplugin "Na de aftiteling volgt nog een scène".

## Alternatieven

- *Nieuw type `PostCredit` via een core-patch:* stock-clients kennen het niet en zouden het negeren of verkeerd tonen;
  upstream-kans onzeker. Verworpen.
- *Post-credits als Preview:* wordt overgeslagen. Verworpen.

## Gevolgen

- De bescherming werkt in **elke** client die naar `EndTicks` springt, ook stock-clients.
- Een kijker die de aftiteling niet overslaat, ziet de hint; wie overslaat, landt vóór de scène.

## Verificatie

JLT-51: **0** post-credit-schendingen op de bevroren testset (n ≥ 30 beschermde scènes, Wilson-bovengrens vermeld) en in
elke geteste client; JLT-55 (knoppen en SyncPlay).

## Uitvoering serverdeel (S-G2-44, B03-073)

- `Modules/Segments/Beeld/Aftiteling.cs` werkt op de beeldpas van de werker (`tools/analysewerker/README.md`, kop
  Beeldpas). Per aftitelingblok maakt hij één Outro:
  - **Start:** op de scènewissel, anders 0,5 s na het eerste aftitelingbeeld.
  - **Eind:** het eind van de aftiteling, maar nooit later dan `PostCreditGuardSeconds` (2,0 s) vóór het vroegst mogelijke
    begin van niet-zwart beeld.
  - **Alleen zwart tot het einde:** de Outro loopt tot `RunTime − 1,0 s`.
  - **Onzeker deel:** alles na een Outro dat niet bemonsterd of niet zwart is, is beschermd. Een split screen is geen
    aftiteling.
- Een audiovak dat een Outro raakt, vervalt. Een audiovak dat een beschermd interval raakt, vervalt ook; een Preview
  mag dat wel. De beschermde intervallen staan bij het item in `segments.db`.
- Regel 6 werkt bij elke publicatie: lengtegrenzen per type, en geen overslaanbaar segment in een beschermd interval.
  Faalt een regel, dan blijft de vorige gepubliceerde set staan.
- Afwijking: er is nog geen reviewitem in een reviewlijst. Die lijst komt met de correctieroute in golf 4.
- Unknown wordt nooit opgeslagen of gepubliceerd: `SegmentItem.ControleerVakken` weigert het.
- Clientdeel JLT-51: afspeelpositie na "Sla aftiteling over" in elke client. Dat volgt met de knoppen in golf 4.

## Aanvulling: aftitelingklasse voor tekst over beeld (besluit 2026-11-30)

**Aanleiding.** De meting van 2026-11-29 op de bevroren testset gaf nul JLT-51-schendingen, maar geen enkele Outro (0 van
78). De aftiteling in die set staat grotendeels niet als tekst op een egale kaart en viel dus in klasse I.

**Besluit van de gebruiker** (keuzemenu, 2026-11-30, optie a, de aanbevolen keuze):
- Er komt een aftitelingklasse voor tekst over beeld.
- Die klasse wordt alleen afgesteld op een uitgebreide ontwikkelset. De bevroren testset wordt daarbij niet aangeraakt, ook
  niet om te kijken.
- De regels worden gepusht vóór de meting. Daarna volgt één nieuwe meting op de bevroren set.
- De nultolerantie van JLT-51 blijft de eis: één schending is Sim-mislukt.
- Haalt de Outro de ondergrenzen nog steeds niet, dan wordt dat zo gemeld. Er komt geen tweede afstelronde.

De ondergrenzen zijn: precisie Wilson-onder ≥ 0,90, recall ≥ 0,75 en eindfout p95 ≤ 2,0 s.

**Regels** (werker `beeldpas.VERSIE` 2 en plugin `BeeldVersie` 2; een cache van versie 1 telt niet meer):
- **Tekstmasker.** Elk bemonsterd beeld levert naast het 64×36-beeld een tekstmasker op. Dat is het grijsbeeld van 256×144
  min een opening (2× erosie, 2× dilatatie), in dezelfde ffmpeg-aanroep en alleen op de CPU.
- **Tekstregel.** Een tekstregel is een reeks van hoogstens 6 maskerrijen boven max(6, ½ · p90 van de rijtellingen). Erboven
  en eronder (4 rijen) ligt een rij van hoogstens 0,3 × de piek: een lege regelafstand.
- **Klasse T (tekst over beeld).** Een beeld dat anders I zou zijn, wordt T als het aan drie eisen voldoet:
  - minstens 8 tekstregels bij drempel 24;
  - minstens 10 tekstregels bij drempel 40;
  - minstens 0,5 van het masker ligt in de regels.
  A, Z en een split screen blijven wat ze waren.
- **Blok.** Een blok bestaat uit A- en T-beelden:
  - Zwart tot 2,5 s ertussen telt mee, zoals eerder.
  - Overig beeld (I) telt alleen mee tot `TekstGat` (2,0 s) tussen twee T-beelden. Zo breekt een gemiste regel het blok
    niet.
  - Elk ander I-beeld breekt het blok. Dat geldt ook na of vóór een kaart (A).
- **Ongewijzigd.** Guard, EOF-marge, bescherming, twijfelregels en de minimale Outro van 10 s blijven zoals hierboven. Volgt
  er na het laatste T-beeld direct beeld zonder scènewissel, dan eindigt de Outro 2,0 s vóór dat laatste T-beeld.

**Ontwikkelset en afstelling.** De ontwikkelset bestaat uit 17 vensters, samen 2280 s, uit de bronnen BB, CL, TS, SI, HE,
SP en ED:
- **Bronscheiding.** Elk venster is per stuk van 10 s gecontroleerd met de bronscheiding van receptversie 2
  (`b03h.corpus.r_f6_jlt50.bronscheiding`). Alleen stukken zonder overlap met de testset zijn gebruikt.
- **Vorm.** De vensters zijn omgezet naar 640×360 h264, zoals de testset.
- **Labels.** De labels zijn met de hand gezet op contactbladen van alleen die vensters: tekst over beeld, split screen,
  tekst op zwart en inhoud. Bronnen zonder bekende code in de bronscheiding zijn niet gebruikt.
- **Uitkomst op de ontwikkelset**, met de gekozen grenzen en de plugin-blokregel:
  - 1 van 3648 inhoudsbeelden is T;
  - 0 van 152 split-screen-beelden is T;
  - geen blok van 10 s of langer op inhoud of op een split screen;
  - van de tekst-over-beeld-aftiteling vallen BB 86/106 s, TS 52/60 s, SI 14/45 s en SP 0/33 s in een blok.
- **Grenzen.** Uit een rooster gekozen op nul blokken over inhoud en split screen, daarna op dekking.

**Gevolg.** De ingang zit in de rekenstap. Het jobtype, de cachevorm (alleen extra velden per beeld), de publicatie en regel
6 veranderen niet.
