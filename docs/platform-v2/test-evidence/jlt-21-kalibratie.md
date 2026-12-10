# JLT-21: vertaalkwaliteit (M2, M4) en kalibratie (M7) tegen de echte mt-app

Datum 2026-12-10. Gate P5, herstel G-21 en G-47 (S-P5-104 bouwpunt 8, S-P5-105). Ruwe uitkomsten per document:
[`jlt-21-kalibratie.json`](jlt-21-kalibratie.json). Status blijft **Bezig**. AutoPublish blijft **uit** (BG-20, besluit B-F3-3).

**Kort:** M2 haalt de ondergrens voor venster-chrF2 (60,63; de grens is 58,1). M4 haalt alle leesregels. Maar de
plugin zou de vertaling van Pioneer One in de huidige vorm **weigeren**: haar antwoordcontrole wijst 10 van de 552
segmenten af. **M7 haalt de ondergrenzen niet**: 90 van de 140 slechte varianten komen boven de publicatiedrempel, en
Spearman is 0,33 (de grens is 0,5). Vier fouttypen worden helemaal niet gevangen. De drempels zijn niet aangepast.

## Opstelling

| Onderdeel | Waarde |
|---|---|
| Motor | De echte mt-image, lokaal gebouwd als `mt:jlt21` uit `zoeken-en-persoonlijke-ai@dbd3f32` (`deploy/mt/Dockerfile`, achter `docker-build.lock`; die repo is niet gewijzigd). Model `opus-mt-en-nl`, revisie `8aad73b3…`, artefact-sha256 `617ef0b8…` (gelijk aan `apps/mt/MODEL.json`), int8, 2 threads, CPU. Container op 127.0.0.1 met een wegwerpsleutel (0600). Na de meting zijn container, sleutel en image verwijderd (`docker image rm mt:jlt21`) |
| Pijplijn en score | De echte `VertaalPijplijn.cs` (versie `p5-105.1`) en `VertaalKwaliteit.cs` van de plugin. Ze zijn ongewijzigd gecompileerd in de meetconsole `tools/b03-harnas/vertaalmeting` (dotnet-SDK-container 10.0.403, zonder netwerk) |
| Verzoeken | Zoals `MtVertaalClient` ze stuurt: beam 4, max_length 256, geen context, batches van hooguit 512 segmenten en 900 KiB |
| Antwoordcontrole | De regel van `MtVertaalClient.Lees` is nagebouwd in `b03h/jlt21.py` (`antwoordfouten`): een lengteverhouding 0,5–2,0 per segment vanaf 20 tekens, en over de hele batch. Hij wordt alleen gerapporteerd; de C#-client zelf draaide niet |
| Statistiek | sacrebleu 2.6.0, chrF2 (`nrefs:1|case:mixed|eff:yes|nc:6|nw:0|space:no|version:2.6.0`). De Wilson-95 %-intervallen en het label smoke-gate komen uit `b03h/statistiek.py`. Spearman is de Pearson-correlatie op rangnummers; gelijke waarden krijgen het gemiddelde rangnummer |
| Bevriezen | De sha256 van de pijplijn-, score- en meetcode is vastgelegd vóór de eerste run op de testset (`bevroren_sha256` in de JSON). Na de run is hij opnieuw gecontroleerd en was hij gelijk |
| Meetslot | `flock .lokaal/stack.lock nice -n 10`. De run is twee keer gedraaid, met dezelfde cijfers (deterministisch) |
| Testset | Pioneer One S01E01, alleen lokaal uit `.lokaal/media-corpus`. Bron: REFIX-EN, 556 cues. Referentie: de Nederlandse fanvertaling, 556 cues. Uitlijning op begintijd ± 250 ms (dezelfde regel als de nulmeting), wat 556 cueparen geeft. Geen tekst van de testset staat in de repo; het bewijs bevat alleen getallen |

## M2: venster-chrF2 op Pioneer One S01E01 (S-P5-104 bouwpunt 8)

| Meting | Cue | Venster (10 cueparen, 56 vensters) | Document |
|---|---|---|---|
| Vastgelegde nulmeting (bouwplan) | 55,6 | 58,6 | 70,4 |
| Nulmeting herhaald in de image (elke cue los) | 55,57 | **58,57** (afwijking −0,03; de toegestane afwijking is 0,5) | 70,40 |
| Pijplijn (Plan → motor → Bouw) | 57,13 | **60,63** (de grens is 58,1; het doel is 59,6) | 72,51 |

De ondergrens voor de pijplijn is gehaald, en het doel ook. **Toch geldt een voorbehoud.** Bij Pioneer One heeft de motor
voor 10 van de 552 segmenten minder dan de helft van de bronlengte teruggegeven (verhouding 0,38 tot 0,49, bron 24 tot
68 tekens). `MtVertaalClient.Lees` weigert dan de hele batch, en de taak eindigt in `vertaling_ongeldig` met reden
`antwoord_ongeldig`. In de plugin zoals ze nu is, komt er voor deze aflevering dus **geen** vertaling. Tears of Steel
heeft hetzelfde bij 1 van de 75 segmenten. Sintel heeft het niet (0 van 26). Het chrF hierboven is gemeten op de
uitvoer van Plan en Bouw met de echte motor, zonder die weigering.

## M4: leesregels en opmaak (Pioneer One S01E01, pijplijnuitvoer)

| Eis | Gemeten | Uitkomst |
|---|---|---|
| Elke niet-lege broncue heeft een niet-lege vertaling | 556 van 556, 0 leeg | gehaald |
| 100 % van de cues hooguit 2 regels van 42 tekens, of gemarkeerd | 18 cues zijn langer; alle 18 tellen als `te_lang` (`too_long_cues` = 18), dus 100 % | gehaald (de markering is de teller van de taak en staat niet in de SRT zelf) |
| Aandeel cues boven 17 tekens per seconde hooguit dat van de bron plus 2 procentpunt | bron 44,24 %, vertaling 44,60 % (+0,36 pp) | gehaald |
| De 61 cursieve cues blijven cursief | 61 cursieve cues in de bron; 61 behouden | gehaald |
| Personagenamen blijven onvertaald | Thom 5 van 5 en Celia 4 van 4 (Tears of Steel), Sintel 1 van 1 (Sintel). Pioneer One heeft geen van deze namen | gehaald (kleine aantallen) |
| ASS-sign-regels blijven onveranderd | De bronnen zijn SRT en hebben geen ASS | niet van toepassing in deze meting |

## M7: kalibratierun (S-P5-105)

**Sets:** vensters van 25 cues.

- Kalibratiesplit: Tears of Steel (76 cues, 3 vensters) en Sintel (Engels spoor uit de mkv, 26 cues, 1 venster).
- Testsplit: Pioneer One S01E01, 22 vensters.

**Goede documenten:**

- de pijplijnuitvoer per venster;
- de menselijke referentie op de tijdcodes van de bron, alleen als alle 25 cues zijn uitgelijnd. Dat geldt voor 22 van de 22 testvensters en voor 2 van de 4 kalibratievensters.

**Slechte varianten:** per fouttype 20 varianten met een eigen seed (`jlt21:<split>:<type>:<n>`). Ze komen uit de
generatoren van `b03h/corpus/r_f3_ondertitels.py` en zijn toegepast op de pijplijnuitvoer. Voor de verkeerde taal staan
de ondertitels in een andere taal (Tears of Steel en Sintel; bij de testsplit dezelfde, omdat Pioneer One er geen heeft)
op de tijdcodes van het venster. Zo toetst die variant de taal en niet de structuur. `TOS-no.srt` is UTF-16 en leest
als 0 cues, en is daarom niet gebruikt.

**Manifest:** alle 356 SRT-bestanden van beide sets kregen vóór het scoren een sha256-manifest. De sha256 van het
manifest staat in de JSON.

**Beoordeling:**

- `VertaalKwaliteit.Beoordeel` en `Beslis` met de startdrempels `MinQualityScore` 0,80 en `RejectBelowScore` 0,60.
  Deze drempels zijn niet afgestemd.
- "Boven de drempel" betekent: de plugin zou publiceren als AutoPublish aan stond met een kalibratie die dat toestaat.
  Er is dus geen blokkade en de score is minstens 0,80.

### Testsplit (Pioneer One S01E01): de bindende eisen van B03-046

| Eis | Gemeten (k van n) | Wilson-95 % | Uitkomst |
|---|---|---|---|
| 0 slechte varianten boven de drempel, n ≥ 120 | **90 van 140** boven de drempel (64,3 %) | 56,1 % tot 71,7 % | **niet gehaald** |
| ≥ 90 % van de goede documenten boven de drempel (n = 44) | 43 van 44 (97,7 %): pijplijn 22 van 22, menselijk 21 van 22 (1 × blokkade `onvertaald`) | ondergrens **88,2 %** | punt gehaald; de ondergrens ligt onder 90 % |
| Spearman-ρ tussen score en venster-chrF ≥ 0,5 | **0,3335** (n = 184, alle documenten); zonder de menselijke referentie 0,0761 (n = 162) | | **niet gehaald** |
| Elk fouttype apart gevangen | zie de tabel hieronder | | **niet gehaald** |

| Fouttype (n = 20 per type) | Gevangen | Wilson-ondergrens van de vangst | Reden in het besluit |
|---|---|---|---|
| onvertaald (25/50/100 %) | 20 | 83,9 % | `onvertaald` 20 |
| verschoven (2–5 s of fps-drift) | 20 | 83,9 % | `structuurfout` 20 |
| afgekapt | 10 | 29,9 % | `lege_cues` 10; 10 boven de drempel |
| verkeerde taal | **0** | 0,0 % | 20 boven de drempel |
| geschud | **0** | 0,0 % | 20 boven de drempel |
| gehallucineerd (herhaling, ingevoegde zinnen) | **0** | 0,0 % | 20 boven de drempel |
| inhoudelijk verkeerd (vloeiend Nederlands) | **0** | 0,0 % | 20 boven de drempel |

### Kalibratiesplit (Tears of Steel en Sintel)

| Klasse | Gemeten | Wilson-95 % | Label |
|---|---|---|---|
| Slecht boven de drempel | 63 van 140 (45,0 %) | 37,0 % tot 53,3 % | gate |
| Goed boven de drempel | 5 van 6: pijplijn 3 van 4 (1 × `onvertaald`), menselijk 2 van 2 | 43,6 % tot 97,0 % | **smoke-gate (n = 6)**, telt niet als gehaald |
| Spearman-ρ score en venster-chrF | −0,2887 (n = 146) | | |

Vangst per fouttype in de kalibratiesplit:

| Fouttype | Gevangen (van 20) |
|---|---|
| onvertaald | 20 |
| verschoven | 20 |
| afgekapt | 12 |
| gehallucineerd | 12 |
| inhoudelijk verkeerd | 10 |
| verkeerde taal | 3 |
| geschud | 0 |

### Uitkomst van de kalibratie

"AutoPublish mag aan volgens de meting": **nee**. Daardoor gaat elke vertaling naar `te_beoordelen` (S-P5-105 bouwpunt
7). AutoPublish blijft hoe dan ook uit (BG-20); aanzetten vraagt besluit B-F3-3. Er is geen kalibratiebestand gemaakt
of in de plugin gezet.

**Wat de cijfers zeggen:** de referentievrije score herkent alleen onvertaalde tekst (taal-proxy: cues gelijk aan de
bron), lege cues en een andere structuur of andere tijdcodes. Een andere vreemde taal, een geschudde volgorde,
herhaling binnen de lengtegrenzen en vloeiend maar fout Nederlands scoren als goed. Dat strookt met de
`shortcut`-opmerking in `VertaalKwaliteit.cs` (taal als proxy, geen taalherkenning per venster) en met de verwachting
in het werkpakket over "inhoudelijk verkeerd zonder rondreis-chrF".

## Eerlijkheid en grenzen

- **De testset was bekend.** De nulmeting op Pioneer One is in de planfase gedaan. Tijdens deze meting zijn alleen
  drie bronsegmenten bekeken, bij de rooktest van de meetconsole. Na de run zijn ook de lengtes van de 10 geweigerde
  segmenten bekeken. Er is niets afgestemd, niet aan de pijplijn, niet aan de score en niet aan de drempels.
- **De antwoordcontrole is nagebouwd.** Zie de opstelling. Het voorbehoud bij M2 volgt uit die nagebouwde regel; de
  C#-client is niet in deze meting gedraaid.
- **De kalibratiesplit is klein.** Er zijn 4 vensters. De goede klasse heeft n = 6 en draagt daarom het label
  smoke-gate.
- **De menselijke referentie staat op de tijdcodes van de bron.** Bij de testsplit liggen de cues één op één gelijk
  (556 paren); bij de kalibratiesplit alleen in 2 van de 4 vensters.
- **Niet gemeten:**
  - COMET (optioneel; er is geen download gedaan);
  - de terugvertaling (er is geen nl-en-model);
  - de echte NAS, andere series, andere genres en de rekentijd op de NAS.
- **Rekentijd op de ontwikkelmachine** (2 threads): de nulmeting duurde 7,5 s en de pijplijn 7,7 s voor 556 cues.

## Opnieuw draaien

```bash
# in de werkmap: image bouwen (achter docker-build.lock), container met wegwerpsleutel op 127.0.0.1, dan:
flock .lokaal/stack.lock nice -n 10 env PYTHONPATH=tools/b03-harnas <venv-met-sacrebleu>/bin/python -m b03h.jlt21 \
  --corpus .lokaal/media-corpus --werk <werkmap> --mt-url http://127.0.0.1:<poort> --sleutel <sleutel-0600> \
  --sdk-image <dotnet-sdk-10-image> --image-id <id> --uit docs/platform-v2/test-evidence/jlt-21-kalibratie.json
```

De meetconsole bouw je vooraf met `dotnet build -c Release -o <werkmap>/bin` in `tools/b03-harnas/vertaalmeting`. Doe
dat in de SDK-container, met `--network none`.
