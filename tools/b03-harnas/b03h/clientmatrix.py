"""Rooktest van de clientmatrix (B03-016 deel b; B03 2.0 §10.14).

Acceptatie: elke client start en speelt hero.mp4 af in een rooktest, of staat met reden op Geblokkeerd (desktop zonder
spike in orde) of NIET GEVALIDEERD (Swiftfin, echte apparaten); emulatorruns onder gradle.lock zonder
geheugenoverschrijding.

    python -m b03h clientmatrix [--onderdelen web,ua,webdir,legacy,telefoon,tablet,tv,tv36] [--uit …json] [--logproxy]

Met ``--logproxy`` praat elke client via een eigen loggende proxy (``logproxy.py``, S-G3-09): per client staat in het
rapport welke routeklassen hij opvroeg en of daar een aanmelding in een kop of in de URL bij zat. Verzoeken van het harnas
zelf (inrichten, afstandsbediening, Quick Connect) gaan rechtstreeks naar de server en tellen niet mee.
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import time
from collections.abc import Iterator
from contextlib import ExitStack, contextmanager
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from . import legacy, machinevertaling, meetslot
from .android import APKS, AVDS, Emulator, haal_apks, maak_avd
from .corpus import CORPUS
from .diffrun import modulelijst, zet_alle_modules_aan
from .jfapi import Jellyfin
from .logproxy import LogProxy
from .stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, WERK, StockServer, docker
from .web import UA, WebFout, harnas

REPO = Path(__file__).resolve().parents[3]
HERO = "/media/movies/hero/hero.mp4"
WEB_ROOKTEST_TIMEOUT = 300  # Eén aanmelding en één testfilm met een observatie van 15 seconden.
ANDROID_GEBRUIKER, ANDROID_WACHTWOORD = "b03android", "B03Android2026"  # wegwerpaccount, alleen 127.0.0.1-server
NIET_HIER = [
    {"client": "Swiftfin 1.6.1 (iOS/tvOS), Safari, Apple TV", "rol": "stock-native", "status": "NIET GEVALIDEERD (Mac/Xcode)",
     "reden": "geen Mac/Xcode in deze bouwomgeving"},
    {"client": "echte tv's, telefoons, tablets, receivers, Chromecast, DLNA", "rol": "alle", "status": "NIET GEVALIDEERD (hardware)",
     "reden": "geen echte apparaten; D15 onbekend (JLT-69)"},
]


def log(tekst: str) -> None:
    print(f"[{time.strftime('%H:%M:%S')}] {tekst}", flush=True)


@contextmanager
def _via(server: StockServer, proxy: bool, client_id: str, metingen: dict[str, Any]) -> Iterator[int]:
    """De poort waarop de client de server bereikt: met ``proxy`` een eigen loggende proxy voor deze ene client."""
    if not proxy:
        yield server.poort
        return
    with LogProxy(server.poort) as p:
        try:
            yield p.poort
        finally:
            metingen[client_id] = p.samenvatting()


def _web(server: StockServer, browser: str, label: str, ua: str | None = None, scherm: Path | None = None,
         poort: int | None = None, keuze: str | None = None) -> dict[str, Any]:
    assert server.jf
    hero = next(i for i in server.jf.items() if i["Path"] == HERO)
    url = f"http://127.0.0.1:{poort}" if poort else server.url
    cfg: dict[str, Any] = {"browser": browser, "url": url, "gebruiker": GEBRUIKER, "wachtwoord": WACHTWOORD,
                           "items": [{"id": hero["Id"], "naam": "hero"}], "orakelMs": 15000, "label": label}
    if ua:
        cfg["ua"] = ua
    if keuze:
        cfg["ondertitelKeuze"] = keuze
    if scherm:
        cfg["schermMap"] = str(scherm)
    try:
        d = harnas("profiel" if ua else "speel", cfg, timeout=WEB_ROOKTEST_TIMEOUT)
    except (WebFout, subprocess.TimeoutExpired) as fout:
        # Browseruitvoer kan een aanmeld-URL bevatten. Bewaar alleen de foutsoort.
        reden = "browserpagina gecrasht" if "Page crashed" in str(fout) else type(fout).__name__
        return {"browser": browser, "orakel_ok": None, "fout": reden, "aantal_pogingen": getattr(fout, "pogingen", 1)}
    if not d.get("items"):
        return {"browser": browser, "orakel_ok": None, "fout": "geen itemmeting", "aantal_pogingen": d["harnaspogingen"]}
    item = d["items"][0]
    profiel = d.get("deviceProfile") or {}
    return {"browser": f"{browser} {d.get('versie')}", "aantal_pogingen": d["harnaspogingen"],
            "ua": (d.get("ua_effectief") or "")[:120], "besluit": item.get("besluit"),
            "orakel_ok": item.get("orakel_ok"), "eerste_frame_ms": item.get("eerste_frame_ms"),
            "tijd_tot_2s_ms": item.get("tijd_tot_2s_ms"), "audio_gedecodeerd": item.get("audio_gedecodeerd"),
            "laatste_stand": item.get("laatste"), "orakel_reden": item.get("orakel_reden"),
            "fout": item.get("fout"), "redenen": item.get("redenen"), "ondertitels": item.get("ondertitels"),
            "standaard_ondertitel": item.get("standaard_ondertitel"), "gekozen_ondertitel": item.get("gekozen_ondertitel"),
            "ondertitelmenu": item.get("ondertitelmenu"), "profiel_directplay": [(p.get("Container"), p.get("VideoCodec"), p.get("AudioCodec"))
                                                             for p in profiel.get("DirectPlayProfiles", [])][:6] if ua else None}


def webstatus(speelt: bool | None, bij_succes: str) -> str:
    if speelt is None:
        return "Geblokkeerd"
    return bij_succes if speelt else "Sim-mislukt"


def stockweb_uit_image(image: str, doel: Path) -> Path:
    """Haalt de ongewijzigde jellyfin-web uit de stock-image (voor --webdir tegen een andere server)."""
    shutil.rmtree(doel, ignore_errors=True)
    doel.parent.mkdir(parents=True, exist_ok=True)
    cid = docker("create", image).stdout.strip()
    try:
        docker("cp", f"{cid}:/jellyfin/jellyfin-web", str(doel))
    finally:
        docker("rm", "-f", "-v", cid, check=False)
    return doel


# --- Android ------------------------------------------------------------------------------------------------------

def _speel_via_afstandsbediening(server: StockServer, client_patroon: str, timeout: float = 90) -> dict[str, Any]:
    """Start hero.mp4 op de sessie van de app via de officiële route en meet aan de serverkant of hij echt loopt."""
    assert server.jf
    hero = next(i for i in server.jf.items() if i["Path"] == HERO)
    einde = time.monotonic() + timeout
    sessie = None
    while time.monotonic() < einde and sessie is None:
        # De nieuwste bestuurbare sessie van deze app (oude sessies van eerdere emulators blijven even in de lijst staan).
        kandidaten = [s for s in server.jf.a.doe("GET", "/Sessions")
                      if client_patroon.lower() == (s.get("Client") or "").lower() and s.get("UserName") == ANDROID_GEBRUIKER
                      and s.get("SupportsMediaControl")]
        if kandidaten:
            sessie = max(kandidaten, key=lambda s: s.get("LastActivityDate") or "")
        else:
            time.sleep(2)
    if sessie is None:
        return {"ok": False, "reden": f"geen sessie van {client_patroon} gevonden"}
    vooraf = (sessie.get("PlayState") or {}).get("PositionTicks")
    server.jf.a.doe("POST", f"/Sessions/{sessie['Id']}/Playing", {"playCommand": "PlayNow", "itemIds": hero["Id"]})
    t0 = time.monotonic()
    posities: list[float] = []
    while time.monotonic() - t0 < timeout:
        # Gemeten (jellyfin-android 2.7.3): de native speler meldt de voortgang via een eigen sessieregel met een ander
        # DeviceId dan de webweergave. Elke sessie van de (aparte) testgebruiker met dezelfde client telt.
        rijen = [x for x in server.jf.a.doe("GET", "/Sessions") if x.get("UserName") == ANDROID_GEBRUIKER
                 and (x.get("Client") or "").lower() == client_patroon.lower()]
        s = next((x for x in rijen if (x.get("NowPlayingItem") or {}).get("Id") == hero["Id"]), {})
        np = (s.get("NowPlayingItem") or {}).get("Id")
        ps = s.get("PlayState") or {}
        pos = (ps.get("PositionTicks") or 0) / 1e7
        if np == hero["Id"] and not ps.get("IsPaused"):
            posities.append(round(pos, 2))
            # Echt afspelen = de positie loopt ná het commando minstens 2 s op (een oude sessiestand telt niet).
            if len(posities) >= 2 and posities[-1] - posities[0] >= 2.0 and posities[-1] > posities[-2]:
                return {"ok": True, "sessie_client": sessie.get("Client"), "apparaat": sessie.get("DeviceName"),
                        "app_versie": sessie.get("ApplicationVersion"), "tijd_tot_2s_opgelopen_s": round(time.monotonic() - t0, 1),
                        "posities_s": posities[-6:], "positie_vooraf_s": round((vooraf or 0) / 1e7, 2),
                        "afspeelmethode": ps.get("PlayMethod")}
        time.sleep(1)
    return {"ok": False, "reden": "hero.mp4 bereikte geen 2 s afspeelpositie", "posities_s": posities[-5:],
            "sessie_client": sessie.get("Client")}


def _inloggen_telefoon(emu: Emulator, url: str, gebruiker: str = ANDROID_GEBRUIKER, wachtwoord: str = ANDROID_WACHTWOORD) -> list[str]:
    stappen = []
    emu.sh("monkey -p org.jellyfin.mobile -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1")
    for _ in range(3):  # toestemmingsdialogen (meldingen) wegklikken
        k = emu.wacht_op(r"^(Allow|Toestaan|Don.t allow|Niet toestaan)$", timeout=8)
        if k:
            emu.tik(k)
            stappen.append(f"dialoog: {k.tekst}")
    veld = emu.wacht_op(r".*", timeout=60, klasse="EditText")  # het (lege) veld onder het label 'Host'
    if not veld:
        raise RuntimeError(f"geen serveradresveld; scherm: {emu.teksten()}")
    emu.tik(veld)
    emu.typ(url)
    emu.toets("KEYCODE_ENTER")
    stappen.append("serveradres ingevuld")
    knop = emu.wacht_op(r"^(Connect|Verbinden)$", timeout=5)
    if knop:
        emu.tik(knop)
    # De melding over batterij-optimalisatie niet aantikken: 'OK' opent de systeeminstellingen en verlaat de app.
    velden: list = []
    for _ in range(45):  # de webweergave laadt jellyfin-web van de server: wachten op gebruikersnaam + wachtwoord
        velden = [k for k in emu.dump() if "EditText" in k.klasse]
        if len(velden) >= 2:
            break
        time.sleep(2)
    if len(velden) < 2:
        raise RuntimeError(f"geen inlogvelden in de webweergave; scherm: {emu.teksten()}")
    emu.tik(velden[0])
    emu.typ(gebruiker)
    # Met Tab naar het wachtwoordveld: na het typen schuift het toetsenbord de pagina op, dus oude coördinaten kloppen niet
    # meer (gemeten op de tablet: het wachtwoord kwam dan in het gebruikersveld terecht).
    emu.toets("KEYCODE_TAB")
    time.sleep(1)
    emu.typ(wachtwoord)
    # Enter verstuurt het formulier; niet op 'Sign In' tikken: de batterijmelding kan erover liggen.
    emu.toets("KEYCODE_ENTER")
    if not emu.wacht_op(r"^(My Media|Mijn media|Home|Startscherm)$", timeout=45):
        raise RuntimeError(f"inloggen in de webweergave niet gelukt; scherm: {emu.teksten()}")
    stappen.append("ingelogd in de webweergave (jellyfin-web van de server)")
    return stappen


def _inloggen_tv(emu: Emulator, url: str, server: StockServer, pakket: str = "org.jellyfin.androidtv") -> list[str]:
    """Gemeten flow van androidtv 0.19.10: 'Enter server address' → adres → 'Add account' → Quick Connect-code; de code
    wordt via de officiële route POST /QuickConnect/Authorize door de testgebruiker goedgekeurd (geen wachtwoord typen)."""
    stappen = []
    emu.sh(f"monkey -p {pakket} -c android.intent.category.LEANBACK_LAUNCHER 1 >/dev/null 2>&1")
    knop = emu.wacht_op(r"^Enter server address$", timeout=90)
    if not knop:
        raise RuntimeError(f"geen startscherm van de tv-app; scherm: {emu.teksten()}")
    emu.tik(knop)
    velden = []
    for _ in range(15):
        velden = [x for x in emu.dump() if "EditText" in x.klasse]
        if velden:
            break
        time.sleep(1)
    if not velden:
        raise RuntimeError(f"geen serveradresveld; scherm: {emu.teksten()}")
    emu.tik(velden[0])
    emu.typ(url)
    emu.toets("KEYCODE_ENTER")
    stappen.append("serveradres ingevuld")
    k = emu.wacht_op(r"^(Add account|Account toevoegen)$", timeout=60)
    if not k:
        raise RuntimeError(f"geen gebruikersscherm na verbinden; scherm: {emu.teksten()}")
    emu.tik(k)
    code_knoop = emu.wacht_op(r"quick_connect_code", timeout=30)
    if not code_knoop:
        raise RuntimeError(f"geen Quick Connect-code; scherm: {emu.teksten()}")
    code = code_knoop.tekst.replace(" ", "")
    jf = Jellyfin(server.url)
    jf.login(ANDROID_GEBRUIKER, ANDROID_WACHTWOORD)
    if jf.a.doe("POST", "/QuickConnect/Authorize", {"code": code, "userId": jf.admin_id}) is not True:
        raise RuntimeError("Quick Connect-autorisatie geweigerd")
    stappen.append("Quick Connect-code goedgekeurd via POST /QuickConnect/Authorize (testgebruiker)")
    if not emu.wacht_op(r"^(My media|Mijn media|Home|Startscherm)$", timeout=60):
        raise RuntimeError(f"startscherm van de tv-app niet bereikt; scherm: {emu.teksten()}")
    stappen.append("ingelogd (native tv-app)")
    return stappen


def _android_poging(server: StockServer, soort: str, apks: dict[str, Path], uitmap: Path, geheugen_gib: int,
                    poort: int | None = None) -> dict[str, Any]:
    a = AVDS[soort]
    poging: dict[str, Any] = {"geheugenlimiet_gib": geheugen_gib}
    maak_avd(soort)
    emu = Emulator(soort, geheugen_gib=geheugen_gib)
    try:
        poging["boot_s"] = round(emu.start(apks[a["app"]].parent), 1)
        inst = emu.adb("install", "-r", f"/apk/{apks[a['app']].name}", timeout=300)
        poging["installatie"] = (inst.stdout + inst.stderr).strip()[-120:]
        url = f"http://10.0.2.2:{poort or server.poort}"
        try:
            if a["app"] == "android":
                poging["stappen"] = _inloggen_telefoon(emu, url)
                poging["afspelen"] = _speel_via_afstandsbediening(server, "Jellyfin for Android")
            else:
                poging["stappen"] = _inloggen_tv(emu, url, server)
                poging["afspelen"] = _speel_via_afstandsbediening(server, "Jellyfin Android TV")
        except RuntimeError as fout:
            poging["afspelen"] = {"ok": False, "reden": str(fout)[:600]}
        emu.schermafdruk(uitmap / f"android-{soort}-{geheugen_gib}gib.png")
        poging["geheugen"] = emu.geheugen()
    finally:
        emu.stop()
    poging["ok"] = bool(poging["afspelen"].get("ok")) and not poging.get("geheugen", {}).get("oom_kill")
    return poging


def android_rooktest(server: StockServer, soort: str, uitmap: Path, poort: int | None = None) -> dict[str, Any]:
    """Eerst binnen de plan-limiet van 4 GiB; wordt de emulator daar door de OOM-killer gestopt, dan één keer met 5 GiB
    (afwijking van het plan, met beide pogingen in het bewijs)."""
    if not Path("/dev/kvm").exists():
        return {"client": f"Android-{soort}-emulator", "rol": "officiële app in emulator", "status": "Geblokkeerd",
                "reden": "/dev/kvm ontbreekt", "pogingen": []}
    apks = haal_apks()
    a = AVDS[soort]
    resultaat: dict[str, Any] = {"client": f"officiële {'jellyfin-android 2.7.3' if a['app'] == 'android' else 'jellyfin-androidtv 0.19.10'}"
                                           f" ({soort}-emulator, {a['image']}, {a['apparaat']} {a['config'] or ''})",
                                 "rol": "Jelly Leon-webclient (webweergave)" if a["app"] == "android" else "stock-native",
                                 "apk": {"bestand": apks[a["app"]].name, "sha256": APKS[a["app"]]["sha256"]}, "pogingen": []}
    with meetslot.exclusief_slot("gradle.lock", bij_wachten=log) as wacht:
        resultaat["gradle_lock_wacht_s"] = round(wacht, 1)
        for gib in (4, 5):
            poging = _android_poging(server, soort, apks, uitmap, gib, poort)
            resultaat["pogingen"].append(poging)
            if poging["ok"] or not poging.get("geheugen", {}).get("oom_kill"):
                break
    laatste = resultaat["pogingen"][-1]
    resultaat["afspelen"] = laatste["afspelen"]
    oom_4 = resultaat["pogingen"][0].get("geheugen", {}).get("oom_kill")
    if laatste["ok"] and not oom_4:
        resultaat["status"] = "Sim-getest (rooktest speelt af binnen 4 GiB)"
    elif laatste["ok"]:
        resultaat["status"] = "Sim-getest (rooktest speelt af met 5 GiB; binnen 4 GiB OOM-kill)"
    else:
        resultaat["status"] = "Sim-mislukt"
    return resultaat


# --- hoofdprogramma -----------------------------------------------------------------------------------------------

def jlt25(rij: dict[str, Any], gepubliceerd: bool) -> dict[str, Any]:
    """JLT-25 per webrij: machinevertaling in PlaybackInfo, naam met de markering, nooit standaard, kiesbaar in het spelermenu."""
    sporen = rij.get("ondertitels")
    if sporen is None:
        return {"ok": None, "reden": "geen PlaybackInfo gemeten"}
    machine = [s for s in sporen if machinevertaling.is_machine(s)]
    menu = rij.get("ondertitelmenu") or {}
    uit: dict[str, Any] = {"machinesporen": len(machine), "standaard": rij.get("standaard_ondertitel"),
                           "gekozen_bij_start": rij.get("gekozen_ondertitel"), "menu": menu}
    if not gepubliceerd:  # stockreferentie: er hoort geen machinevertaling te zijn
        uit["ok"] = not machine
        return uit
    m = machine[0] if len(machine) == 1 else {}
    uit["spoor"] = m
    uit["naam_met_markering"] = machinevertaling.MARKERING in (m.get("DisplayTitle") or "")
    uit["nooit_standaard"] = bool(m) and not m.get("IsDefault") and rij.get("standaard_ondertitel") != m.get("Index") \
        and rij.get("gekozen_ondertitel") != m.get("Index")
    uit["menselijk_nl_standaard"] = next((machinevertaling.soort(s) for s in sporen if s["Index"] == rij.get("standaard_ondertitel")),
                                         None) == "menselijk_nl"
    uit["kiesbaar"] = bool(menu.get("geladen")) and menu.get("gekozen") == m.get("Index") \
        and any(machinevertaling.MARKERING in n for n in menu.get("namen", []))
    uit["ok"] = len(machine) == 1 and uit["naam_met_markering"] and uit["nooit_standaard"] and uit["kiesbaar"]
    return uit


def stockvergelijking(clients: list[dict[str, Any]], referentie: dict[str, Any]) -> dict[str, Any]:
    """Afspeelmethode en transcoderedenen per client gelijk aan dezelfde client in de stockreferentie (zelfde bibliotheek)."""
    stock = {c["id"]: c for c in referentie.get("clients", [])}
    uit: dict[str, Any] = {}
    for c in clients:
        s = stock.get(c["id"])
        if c["id"] == "legacy" or s is None or s.get("besluit") is None or c.get("besluit") is None:
            uit[c["id"]] = {"gelijk": None, "reden": "geen besluit aan beide kanten"} if c["id"] != "legacy" else {"gelijk": None,
                                                                                                                  "reden": "geen afspeelbesluit"}
            continue
        uit[c["id"]] = {"stock": [s["besluit"], s.get("redenen") or ""], "jelly_leon": [c["besluit"], c.get("redenen") or ""],
                        "gelijk": (s["besluit"], s.get("redenen") or "") == (c["besluit"], c.get("redenen") or "")}
    return uit


def controleer_modules(server: StockServer, verwacht: list[str]) -> None:
    if verwacht:
        assert server.jf
        standen, _ = modulelijst(server.jf.a)
        if standen != dict.fromkeys(verwacht, True):
            raise ValueError("De actieve modules zijn tijdens de clientmatrix veranderd.")


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h clientmatrix")
    p.add_argument("--onderdelen", default="web,ua,webdir,legacy,telefoon,tablet,tv,tv36")
    p.add_argument("--uit", type=Path, default=REPO / "docs/platform-v2/test-evidence/b03-016-clientmatrix-rooktest.json")
    p.add_argument("--aanvullen", action="store_true", help="clients toevoegen aan een bestaand bewijs (zelfde client vervangen)")
    p.add_argument("--image", default=STOCK_IMAGE,
                   help="server: stock 12.x op digest (standaard) of de jelly-leon-image (JLT-63-rooktest, B03-019)")
    p.add_argument("--alle-modules", action="store_true", help="schakel op elke proefserver alle gemelde modules in en lees hun stand terug")
    p.add_argument("--logproxy", action="store_true",
                   help="elke client via een eigen loggende proxy: routeklassen en aanmelding per verzoek (S-G3-09)")
    p.add_argument("--streaminlog", action="store_true",
                   help="streaminlogfilter aan op de proefserver (JELLYLEON_STREAMINLOG=1, B03-010; alleen met de jelly-leon-image)")
    p.add_argument("--machinevertaling", action="store_true",
                   help="JLT-25: testbibliotheek met een gepubliceerde machinevertaling (opzet in machinevertaling.py); op stock "
                        "dezelfde bibliotheek zonder vertaling (referentie)")
    p.add_argument("--stockreferentie", type=Path, help="JLT-25: clientmatrix-JSON van stock met --machinevertaling om mee te vergelijken")
    a = p.parse_args(argv)
    a.uit = a.uit.resolve()  # het harnas (Playwright) draait in een andere map; een relatief pad kwam daar terecht
    jelly_leon = a.image != STOCK_IMAGE
    if a.alle_modules and not jelly_leon:
        p.error("--alle-modules vereist een serverimage met de plugin")
    if a.streaminlog and not jelly_leon:
        p.error("--streaminlog vereist een serverimage met de plugin")
    webrol = "Jelly Leon-webclient (ingebouwd in de jelly-leon-image)" if jelly_leon else "stock-web (uit de stock-image)"
    delen = a.onderdelen.split(",")
    if set(delen) - {"web", "ua", "webdir", "legacy", *AVDS}:
        p.error("onbekend onderdeel")
    uitmap = a.uit.with_suffix("")
    uitmap.mkdir(parents=True, exist_ok=True)
    clients: list[dict[str, Any]] = []
    modulemetingen: dict[str, list[str]] = {}
    proxymetingen: dict[str, Any] = {}
    oud = {}
    if a.aanvullen and a.uit.exists():
        oud = json.loads(a.uit.read_text(encoding="utf-8"))
        if (oud.get("server") != a.image or oud.get("alle_modules", False) != a.alle_modules
                or oud.get("logproxy", False) != a.logproxy or oud.get("streaminlog", False) != a.streaminlog):
            p.error("aanvullen vereist dezelfde server, module-instelling, logproxy- en streaminloginstelling")
    legacy_afwijkingen: list[str] = []
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    koppelingen = {"/media/movies/hero": "bron/blender/hero", "/media/movies/sintel": "bron/blender/sintel"}
    corpus = CORPUS
    omgeving = {"JELLYLEON_STREAMINLOG": "1"} if a.streaminlog else {}
    mt: dict[str, Any] = {}
    keuze = machinevertaling.MARKERING if a.machinevertaling else None
    if a.machinevertaling:
        corpus = WERK / "machinevertaling-corpus"
        koppelingen = machinevertaling.bereid_corpus(CORPUS / "bron/blender/hero/hero.mp4", corpus)
        if jelly_leon:
            omgeving["JELLY_LEON_ONTWIKKELMACHINE"] = "1"  # geen MediaGuard op de ontwikkelmachine: anders staat de planner stil
    with meetslot.exclusief_slot(bij_wachten=log), ExitStack() as stapel:
        motor = stapel.enter_context(machinevertaling.Motor(a.image)) if a.machinevertaling and jelly_leon else None

        def mt_opzet(srv: StockServer, rol: str) -> None:
            if not a.machinevertaling:
                return
            machinevertaling.zet_voorkeur(srv)
            if motor:
                mt[rol] = machinevertaling.publiceer(srv, motor)
                titels = {k: v.get("spoor", {}).get("DisplayTitle") for k, v in mt[rol]["films"].items()}
                log(f"machinevertaling gepubliceerd ({rol}): {json.dumps(titels, ensure_ascii=False)}")
            mt[f"{rol}_modusproef"] = machinevertaling.modusproef(srv)
            machinevertaling.zet_voorkeur(srv)

        server = StockServer("clientmatrix", image=a.image, koppelingen=koppelingen, corpus=corpus, fork=jelly_leon,
                             omgeving=omgeving or None).start()
        try:
            image_id = server.digest()
            if not image_id or (oud.get("image_id") and oud["image_id"] != image_id):
                raise ValueError("De image-ID ontbreekt of is sinds het eerdere rapport veranderd.")
            server.inrichten([("Films", "movies", ["/media/movies"])])
            assert server.jf
            modules = zet_alle_modules_aan(server.jf.a) if a.alle_modules else []
            mt_opzet(server, "server")
            server.jf.gebruiker(ANDROID_GEBRUIKER, ANDROID_WACHTWOORD)
            if "web" in delen:
                for b in ("chromium", "firefox", "webkit"):
                    with _via(server, a.logproxy, f"web-{b}", proxymetingen) as poort:
                        r = _web(server, b, f"web-{b}", scherm=uitmap, poort=poort, keuze=keuze)
                    clients.append({"id": f"web-{b}", "client": r["browser"] + " (Playwright 1.63, headless)", "rol": webrol,
                                    **r, "status": webstatus(r["orakel_ok"], "Sim-getest (rooktest speelt af)"),
                                    "opmerking": "WebKit op Linux is geen Safari" if b == "webkit" else ""})
                    log(f"web {b}: {clients[-1]['status']}")
            if "ua" in delen:
                for naam, ua in UA.items():
                    with _via(server, a.logproxy, f"ua-{naam}", proxymetingen) as poort:
                        r = _web(server, "chromium", f"ua-{naam}", ua=ua, scherm=uitmap, poort=poort, keuze=keuze)
                    clients.append({"id": f"ua-{naam}", "client": f"{naam} via UA-simulatie (Chromium-engine)", "rol": "webclient (profielcode)",
                                    **r, "status": webstatus(r["orakel_ok"], "Sim-getest (UA-simulatie, geen echte decoder)"),
                                    "opmerking": "alleen de takken in browserDeviceProfile.js; echte tv NIET GEVALIDEERD (hardware)"})
                    log(f"ua {naam}: {clients[-1]['status']}")
            if "legacy" in delen:
                hero = next(i for i in server.jf.items() if i["Path"] == HERO)
                server.jf.login(GEBRUIKER, WACHTWOORD)
                with _via(server, a.logproxy, "legacy", proxymetingen) as poort:
                    statussen = legacy.meet(f"http://127.0.0.1:{poort}", server.jf.token, server.jf.admin_id, hero["Id"])
                legacy_afwijkingen = legacy.afwijkingen(statussen, a.streaminlog)
                clients.append({"id": "legacy", "aantal_pogingen": 1,
                                "client": "derden-client met legacy-headers (gesimuleerd: X-Emby-Token, X-MediaBrowser-Token, "
                                          "X-Emby-Authorization, api_key)", "rol": "stock-native (derden)",
                                "status_per_vorm": statussen,
                                "afwijkingen": legacy_afwijkingen,
                                "status": ("Sim-getest (gemeten: legacy-auth geweigerd op API-routes en, met het "
                                           "streaminlogfilter aan, op de statische stream)" if a.streaminlog else
                                           "Sim-getest (gemeten: legacy-auth geweigerd op API-routes; statische stream speelt)")
                                if not legacy_afwijkingen else "Sim-mislukt",
                                "opmerking": "12.4 verwacht 401 voor oude vormen en tokenloos op beschermde API-routes, "
                                             "200 voor de moderne header en ApiKey, en 200 of 206 voor statisch afspelen "
                                             "(ADR-0009, BG-01); met het streaminlogfilter aan 401 voor de oude vormen en "
                                             "tokenloos ook daar (ADR-0042)."})
                for afwijking in legacy_afwijkingen:
                    log(f"legacy-auth: {afwijking}")
            for soort in ("telefoon", "tablet", "tv", "tv36"):
                if soort in delen:
                    try:
                        with _via(server, a.logproxy, soort, proxymetingen) as poort:
                            r = android_rooktest(server, soort, uitmap, poort)
                    except Exception as fout:  # noqa: BLE001 - elke emulatorfout wordt eerlijk gerapporteerd
                        r = {"client": f"Android-{soort}-emulator", "status": "Sim-mislukt", "fout": type(fout).__name__}
                    r["id"] = soort
                    clients.append(r)
                    log(f"android {soort}: {r['status']} {r.get('afspelen', {}).get('reden', '')}")
            controleer_modules(server, modules)
            if modules:
                modulemetingen["ingebouwde_webclient"] = modules
        finally:
            server.verwijder()
        if "webdir" in delen:
            web = stockweb_uit_image(STOCK_IMAGE, WERK / "stockweb")
            # De jelly-leon-image weigert --webdir (padopties, fail-closed); daar gaat de stock-web over de ingebouwde heen.
            server = StockServer("clientmatrix-webdir", image=a.image, koppelingen=koppelingen, gpu=False, corpus=corpus,
                                 fork=jelly_leon, omgeving=omgeving or None,
                                 webdir=None if jelly_leon else web, web_over=web if jelly_leon else None).start()
            try:
                if server.digest() != image_id:
                    raise ValueError("De stock-webclient draait tegen een andere serverimage dan de overige clients.")
                server.inrichten([("Films", "movies", ["/media/movies"])])
                assert server.jf
                modules = zet_alle_modules_aan(server.jf.a) if a.alle_modules else []
                mt_opzet(server, "webdir")
                with _via(server, a.logproxy, "webdir", proxymetingen) as poort:
                    r = _web(server, "chromium", "webdir-chromium", scherm=uitmap, poort=poort, keuze=keuze)
                controleer_modules(server, modules)
                if modules:
                    modulemetingen["stock_webdir"] = modules
                clients.append({"id": "webdir", "client": r["browser"] + (" tegen de Jelly Leon-server met de stock-web uit de stock-image"
                                                          if jelly_leon else " tegen een server met --webdir (stock-web uit de stock-image)"),
                                "rol": "stock-web uit de stock-image" + (" (tegen Jelly Leon)" if jelly_leon else " via --webdir"), **r,
                                "status": webstatus(r["orakel_ok"], "Sim-getest (rooktest speelt af)"),
                                "opmerking": "stock-web tegen de Jelly Leon-server (JLT-63)" if jelly_leon else
                                "mechanisme voor 'stock-web tegen de Jelly Leon-server' (JLT-05/09); hier tegen stock"})
            finally:
                server.verwijder()
                shutil.rmtree(web, ignore_errors=True)
    document = {"schema": "jelly-leon/b03-016-clientmatrix/1", "begin": begin, "eind": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"),
                "server": a.image, "image_id": image_id, "alle_modules": a.alle_modules, "actieve_modules": modulemetingen,
                "testitem": "bron/blender/hero/hero.mp4 (CC BY 4.0)", "clients": clients,
                "desktop": {"client": "jellyfin-desktop 2.0.0 onder Xvfb", "status": "zie b03-016-desktop-spike.json"},
                "niet_hier": NIET_HIER, "logproxy": a.logproxy,
                "streaminlog": a.streaminlog}
    for c in clients:
        if c["id"] in proxymetingen:
            c["logproxy"] = proxymetingen[c["id"]]
    if a.machinevertaling:
        for c in clients:
            if c["id"] != "legacy":
                c["jlt25"] = jlt25(c, gepubliceerd=jelly_leon)
        document["machinevertaling"] = {"opzet": machinevertaling.__doc__, **mt}
        if a.stockreferentie:
            ref = json.loads(a.stockreferentie.read_text(encoding="utf-8"))
            if ref.get("server") != STOCK_IMAGE or not ref.get("machinevertaling"):
                p.error("--stockreferentie vereist een stockrun met --machinevertaling")
            vergelijking = stockvergelijking(clients, ref)
            modi = {rol: machinevertaling.beoordeel_modi(ref["machinevertaling"][f"{rol}_modusproef"], mt[f"{rol}_modusproef"])
                    for rol in ("server", "webdir") if f"{rol}_modusproef" in mt and f"{rol}_modusproef" in ref["machinevertaling"]}
            document["stockvergelijking"] = {"referentie": str(a.stockreferentie.name), "image_id_stock": ref.get("image_id"),
                                             "clients": vergelijking, "modusproef_fouten": modi}
        fouten_mt = [c["id"] for c in clients if c.get("jlt25", {}).get("ok") is False]
        fouten_mt += [i for i, v in document.get("stockvergelijking", {}).get("clients", {}).items() if v.get("gelijk") is False]
        fouten_mt += [f for v in document.get("stockvergelijking", {}).get("modusproef_fouten", {}).values() for f in v]
        document["jlt25_afwijkingen"] = fouten_mt
    if oud:
        nieuw = {c["id"] for c in clients}
        namen = {c["client"] for c in clients}
        document["clients"] = [c for c in oud.get("clients", []) if c.get("id") not in nieuw and c["client"] not in namen] + clients
        document["actieve_modules"] = {**oud.get("actieve_modules", {}), **modulemetingen}
        document["eerdere_sessies"] = oud.get("eerdere_sessies", []) + [{"begin": oud.get("begin"), "eind": oud.get("eind")}]
    a.uit.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    log(f"clientmatrix geschreven: {a.uit}")
    return int(any(c["status"] in {"Sim-mislukt", "Geblokkeerd"} for c in document["clients"]) or bool(document.get("jlt25_afwijkingen")))
