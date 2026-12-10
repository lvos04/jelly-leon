# Overname van de kijkgeschiedenis uit Emby (B03-015 deel A) — procedure, rapport en controlelijst

Voor wie: de gebruiker (en de bouwer die de overname-assistent later in het beheer van Jelly Leon zet). Bouwplan: B03 2.0
§10.9.1 en §10.9.2; besluit over hergebruik: `docs/adr/ADR-0025-b03-015-eigen-overnametool-niet-jellyplex-watched.md`;
tool: `tools/emby-overname/` (README daar).

> **Stand (2026-12-10, eerlijk):** de generale repetitie (S-P6-32) liep tegen de eindimage `jelly-leon:p6`
> (Jelly Leon 12.4.0-jl.2) met een eigen lokale **Emby 4.10.2.0**-testcontainer op vaste digest, vijf testgebruikers en
> 36 items met kijkgegevens. Proefrun met het mediacorpus 59/59 controles; synthetische proefrun 58/61 (alleen het
> browserdeel in Chromium mislukte); overname-assistent in het beheer 44/44. Eerste overzetting: 31 items exact, 5 op de
> afhandellijst, samen alle 36. Naar Emby gingen alleen GET-verzoeken (905 per proefrun, 593 via de assistent). Bewijs:
> `BOUWVERIFICATIE_B03-015.md` (P6-herhaling 2026-12-10). Op de echte NAS is nog **niets** gedaan: JLT-74 staat op
> **Geblokkeerd — NIET GEVALIDEERD (echte NAS)**. D07 (versie, gebruikers, bibliotheken en mountpaden van uw Emby) is
> niet gemeten; een proef met een andere Emby-versie bewijst uw situatie niet.

## Wat er overgaat — en wat niet

| Gegeven | Overgezet | Hoe |
|---|---|---|
| Gezien (met datum en aantal keren) | ja, exact | `Played`, `PlayCount`, `LastPlayedDate` via de officiële UserData-route |
| Hervatpunten | ja, op de tick exact | `PlaybackPositionTicks` |
| Favorieten (films, afleveringen, series, personen, …) | ja | `IsFavorite`; in Emby verwijderde favorieten nooit automatisch verwijderd |
| Beoordelingen | als Emby ze levert | `Rating`/`Likes`; gemeten met Emby 4.10.2.0: ook na `POST /Users/{id}/Items/{id}/Rating?Likes=true` (HTTP 200) gaf Emby in de UserData geen `Rating` of `Likes` terug — dan staat in het rapport "0 beoordelingen in Emby" (capability_unavailable aan de bron) |
| Gebruikers, rechten, ouderlijk toezicht | ja | zelfde naam; beheerder, bibliotheken, leeftijdsgrens, geblokkeerde tags, downloaden, toegang buitenshuis, tijdschema's; wat niet exact kan, wordt **strenger** en komt op de afhandellijst |
| Taal- en ondertitelvoorkeuren | ja | gebruikersconfiguratie |
| Onthouden spoorkeuzes (audio/ondertitel per item) | **nee, wel gemeld** | Jellyfin 12.4 heeft geen officiële route om ze te zetten; elk verschil staat op de afhandellijst (bij een ander bestand: `ander_bestand`) |
| Wachtwoorden | **nee** | Emby geeft ze niet vrij; stel per gebruiker een nieuw wachtwoord in (of SSO, B13) |
| MediaGuard-voortgang | niet nodig | blijft in de eigen database van MediaGuard; de overname raakt die niet |

Emby wordt **alleen gelezen** (alleen GET, met een API-sleutel die u in Emby aanmaakt); de Emby-databasebestanden worden
nooit geopend. Emby blijft ongewijzigd draaien als terugval.

**Doelcontrole (sinds de QA-review van golf 0 + P4-0):** Emby accepteert ook de aanmeldheader van Jellyfin (gemeten met
Emby 4.10.2.0). Wijst het adres van Jelly Leon per vergissing naar Emby, dan zou een overname zonder controle in Emby
schrijven. Daarom leest de tool eerst, zónder sleutel, `GET /System/Info/Public` van het doel en gaat alleen verder als
dat `ProductName` "Jellyfin Server" meldt (Jellyfin en Jelly Leon doen dat; Emby niet). Zijn de adressen gelijk, of
hebben bron en doel dezelfde server-ID, dan stopt de tool ook (exitcode 9). Er wordt dan niets geschreven en de
Jelly Leon-sleutel wordt niet verstuurd.

**Geen analyse uitlokken:** gemeten met Emby 4.10.2.0 laat een `GET /Items/{id}/PlaybackInfo` op een bestand dat Emby nog
niet heeft geanalyseerd (grootte 0, geen streams) Emby dat bestand alsnog analyseren en opslaan. Voor zo'n bestand vraagt
de tool daarom geen afspeelinformatie; het staat in de export onder `spoorkeuzes_niet_gelezen`. Een nooit afgespeeld
bestand heeft geen onthouden spoorkeuze, dus er gaat niets verloren.

## Stappen

U doet alles op het scherm **Overname uit Emby** in het beheer van Jelly Leon (adres `/web/#/configurationpage?name=JellyLeonOvername`;
de pluginpagina Jelly Leon noemt het). Het scherm staat sinds Gate golf 2 niet meer in het hoofdmenu.
Alleen een beheerder die met een eigen account is ingelogd ziet en gebruikt dit scherm. Emby wordt alleen gelezen. Het doel
is altijd deze Jelly Leon-installatie zelf; dat adres vult u niet in en het komt nooit uit Emby.

1. **Emby en koppelingen** — vul het adres van Emby in, de padvertalingen (één per regel: Emby-pad=Jelly Leon-pad) en
   eventueel gebruikerskoppelingen (Emby-naam=Jelly Leon-naam). Kies **Instellingen bewaren**.
2. **Sleutels** — plak de API-sleutel van Emby en die van deze Jelly Leon-installatie en kies **Sleutels bewaren**. Het
   scherm toont daarna alleen "ingesteld" of "niet ingesteld"; de waarden komen nooit meer in beeld.
3. **Inventaris lezen (D07)** — versie, gebruikers, bibliotheken met hun paden en plugins van Emby. Daarna maakt de
   assistent het blijvende exportarchief met alle kijkgegevens.
4. **Proefrun starten** — er wordt niets geschreven. Onder **Runs en rapporten** kiest u **Bekijken**: per gebruiker ziet u
   wat er in Emby staat, wat er in Jelly Leon komt en de **afhandellijst** (alles wat niet automatisch kan, met reden).
5. **Akkoord op het plan** — vink elk verschil aan en bevestig. De knop **Akkoord geven** werkt pas als alles is
   aangevinkt. Is er sinds de proefrun iets veranderd, dan meldt het scherm dat het plan is gewijzigd; start dan een
   nieuwe proefrun.
   *Wat u ziet:* per gebruiker een tabel per soort (gezien, hervatpunten, favorieten, beoordelingen, spoorkeuzes) met de
   aantallen in Emby, gekoppeld, gelijk, nieuwer in Jelly Leon en op de afhandellijst, en daaronder elk punt van de
   afhandellijst met de reden. *Wat u terugmeldt:* per gebruiker die aantallen en het aantal punten op de afhandellijst.
   U geeft op elk verschil akkoord; weigert u een verschil, vink het dan niet aan: zonder volledig akkoord blijft
   **Overzetten** dicht. De sha256 van het rapport staat niet op het scherm; het opgeslagen akkoord bevat haar en de tool
   controleert haar bij het overzetten en bij het eindakkoord.
6. **Overzetten** — deze knop werkt pas na volledig akkoord op de nieuwste proefrun. Werk eerst op de installatie met
   de kopie van de Jelly Leon-datamap. Een afgebroken run hervat zonder iets dubbel te schrijven.
   *Wat u ziet en terugmeldt:* het vóór/na-rapport met dezelfde tabel per gebruiker, nu na het schrijven (aantallen vóór
   in Emby en na in Jelly Leon per soort) en het aantal punten op de afhandellijst. Ook hier geeft u op elk verschil
   akkoord of weigert u het door het niet aan te vinken.
7. **Vóór/na-rapport en eindakkoord** — open het vóór/na-rapport en geef akkoord op elk verschil. Het scherm toont
   **Overstap toegestaan** pas als de controle van de tool dat bevestigt.
8. **Laatste delta voorbereiden** — bij de overstap: een nieuwe proefrun met alleen wat sinds de vorige run in Emby
   veranderde; daarna stap 5–7 opnieuw. Een nieuwere waarde in Jelly Leon wordt nooit stil overschreven.

Stopt het scherm met "Overname gestopt. Het doel is niet bevestigd als Jellyfin of is gelijk aan de bron", dan is er niets
geschreven en blijven Overzetten en de delta dicht tot u de instellingen hebt nagekeken en een nieuwe inventaris of
proefrun is gelukt. U kunt het scherm sluiten terwijl een stap loopt; bij terugkomst staat de stand er weer.

## Controlelijst "Emby verwijderen" (u voert dit zelf uit — geen enkele agent verwijdert Emby)

| # | Stap | Bewijs | Stand |
|---|---|---|---|
| 1 | Laatste delta overgezet; niemand kijkt nog op Emby (0 Emby-sessies, zichtbaar via MediaGuard) | vóór/na-rapport van de delta-run; MediaGuard | delta: Sim-geslaagd in de proef; NAS: nog niet (NAS) |
| 2 | Eindrapport per gebruiker met uw akkoord op elk verschil; rapport (JSON + sha256) bewaard | `akkoord-controle` geeft "overstap toegestaan" | Sim-geslaagd in de proef; NAS: nog niet (NAS) |
| 3 | ZFS-snapshot van de Emby-configuratie/-dataset; naam en tijdstip in het eindrapport | TrueNAS | nog niet (NAS) |
| 4 | Blijvend JSON-exportarchief van alle Emby-kijkgegevens met sha256, op de NAS en in de back-updekking (B12); herimportproef uit het archief op een lege kopie geslaagd | `export`, `proefrun`/`overzetten` met `--bron-archief` | herimport: Sim-geslaagd in de proef; NAS: nog niet (NAS) |
| 5 | MediaGuard laat Emby netjes los en volgt alleen Jelly Leon (Δ-MG-DUAL); kijkpauze bij een Jelly Leon-sessie aangetoond. In MediaGuard: **Inrichten → Mediaservers & ondertitels**, op de kaart van Emby **Ontkoppelen… → Server ontkoppelen** (terug met **Weer koppelen**); Jelly Leon toevoegen met **Mediaserver toevoegen → Toevoegen en testen** | media-guard-ultimate | kijkpauze op beide servers: Sim-geslaagd in de proef (MediaGuard-simulator); NAS: nog niet (NAS) |
| 6 | Eerst een proefstop van minstens 72 uur (terug naar Emby in één handeling); data verwijderen pas later en apart; snapshot en archief blijven bewaard | APP-02/A4 | nog niet (NAS) |

Emby wordt niet verwijderd vóór een geslaagde acceptatie op de NAS (N-P6-11 tot en met N-P6-13) en alleen door uzelf.

## Terugval

Emby blijft tijdens en na de overname ongewijzigd draaien; de overname leest er alleen uit. Zolang Emby niet verwijderd
is, is terug naar Emby één handeling: Emby weer gebruiken (en in MediaGuard **Weer koppelen**). De ZFS-snapshot van
punt 3 en het exportarchief van punt 4 blijven bewaard, ook na de proefstop.

## Wat nog moet gebeuren vóór de echte overname

Afgerond (met bewijs, alleen lokaal):

- De generale repetitie op de eindimage met een lokale Emby 4.10.2.0-testcontainer (S-P6-32, zie de stand bovenaan).
- Het scherm **Overname uit Emby** zit in de image en is via de beheerroutes Sim-getest met
  `tools/emby-overname/e2e/assistent.py` (44/44 op de eindimage). U opent het als beheerder via de pluginpagina
  Jelly Leon of het adres `/web/#/configurationpage?name=JellyLeonOvername`.
  [Ontwerp van de overname-assistent (ADR-0036)](../adr/ADR-0036-b03-015-overname-assistent-in-het-beheer.md)
- Na exitcode 9 (doel niet bevestigd) blijven overzetten en delta dicht, ook na een volgende stap, tot een nieuwe
  proefrun slaagt (gemeten in de repetitie).

Open:

- D07 meten (wizard of TrueNAS-API): Emby-versie en -digest, gebruikers, bibliotheken, mountpaden; daarna de proefrun
  herhalen met precies die Emby-versie op vaste digest.
- Het browserdeel van de synthetische proef (inloggen en hervatten in Chromium) mislukte op de eindimage; de oorzaak is
  nog niet vastgesteld.
- Besluit over aanmelden na de overname: per gebruiker een nieuw wachtwoord of SSO (B13). Wachtwoorden gaan niet over.
- De echte overname, de laatste delta en de controlelijst **Emby verwijderen** vallen onder JLT-74 (N-P6-11, N-P6-12,
  N-P6-13) en voert u zelf uit.
