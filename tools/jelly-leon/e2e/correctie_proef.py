#!/usr/bin/env python3
"""E2e-proef van de serverzijdige correctie voor stock-clients (B03-068, S-G4-07 bouwpunten 6 t/m 8).

Eén stock-12.x-datamap met de items van analyse 5 (b03h ``A5_SET``) en een gewone kijker wordt vier keer gekopieerd:

* ``stock``: stock zonder plugin;
* ``plugin-uit``: dezelfde image met de los gebouwde plugin-DLL, alle modules uit;
* ``plugin-aan``: alleen module Devices aan; apparaat X en Y melden elk twee mislukte Direct Plays voor één combinatie
  (dus een waargenomen weigerregel), zonder opt-in;
* ``plugin-optin``: als ``plugin-aan``, plus ``server_correction`` door de beheerder voor apparaat X (E12).

Per stand en per rol (beheerder, apparaat X, apparaat Y, API-sleutel) ``POST /Items/{id}/PlaybackInfo`` met de velden die
jellyfin-web meestuurt, per item en per profiel (drie gevangen jellyfin-web-profielen en "MediaGuard afspeeltest").
Vergeleken wordt de vaste veldenlijst van ``playbackinfo_proef``. Eisen:

* elke niet-gekozen rol en elk profiel "MediaGuard afspeeltest" is in alle standen 100% gelijk aan stock;
* apparaat X krijgt met opt-in alleen binnen de scope van de regel minder Direct Play, nooit meer (I1), buiten de scope gelijk;
* p95-meerkost van PlaybackInfo ten opzichte van stock is hooguit 20 ms (beheerder en X, buiten de scope);
* terugrol op de opt-in-kopie: Devices uit (X weer gelijk aan stock), "alles van F5 verwijderen" na export, plugin weg en
  terug naar stock: X gelijk aan stock, Direct Play en transcode spelen echt (bytes, eerste HLS-segment); de restanten
  worden opgesomd.

Media alleen-lezen, alles op 127.0.0.1, wegwerpcontainers met eigen namen (``b03016-cp-*``). Sim; geen echte clients.
Exitcode 0 = alle eisen in orde.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import shutil
import sqlite3
import sys
import time
import uuid
from collections import Counter
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import urljoin, urlsplit

E2E = Path(__file__).resolve().parent
sys.path.insert(0, str(E2E))
sys.path.insert(0, str(E2E.parents[1] / "b03-harnas"))

from b03h.baseline import A5_SET, _als_web  # noqa: E402
from b03h.diffrun import stel_modules_in  # noqa: E402
from b03h.jfapi import Http  # noqa: E402
from b03h.stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, StockServer  # noqa: E402
from playbackinfo_proef import PLUGIN_DLL, profielen, vaste_velden, vergelijk  # noqa: E402

SYSTEMEN = ("stock", "plugin-uit", "plugin-aan", "plugin-optin")
ROLLEN = ("beheerder", "x", "y", "api-sleutel")
KIJKER, KIJKER_WW = "cpkijker", "S-G4-07-alleen-lokaal!"  # wegwerpaccount in een wegwerpcontainer op 127.0.0.1
APPARAAT_X, APPARAAT_Y = "cp-stock-tv-x", "cp-stock-tv-y"
MEDIAGUARD = "mediaguard-tv"
GRENS_MS = 20.0
OPWARMEN = 20
DEVICE_TABELLEN = ("device_profile", "learned_rule", "playback_outcome", "encoding_backup", "gpu_capacity", "gpu_mapping")


# --- zuivere hulpfuncties (unittest: tools/jelly-leon/tests/test_correctie_proef.py) ------------------------------------

def p95(waarden: list[float]) -> float:
    s = sorted(waarden)
    return s[max(0, math.ceil(0.95 * len(s)) - 1)]


def combinatie_van(item: dict[str, Any]) -> tuple[str | None, str | None]:
    """Container en videocodec zoals de plugin ze uit de statische mediabron leest (eerste containernaam, kleine letters)."""
    bron = (item.get("MediaSources") or [{}])[0]
    container = (bron.get("Container") or "").split(",")[0].strip().lower() or None
    video = next((s for s in bron.get("MediaStreams") or item.get("MediaStreams") or [] if s.get("Type") == "Video"), None)
    codec = ((video or {}).get("Codec") or "").strip().lower() or None
    return container, codec


def kies_scope(items: dict[str, dict[str, Any]]) -> tuple[str, str]:
    """De vaakste (container, videocodec) van de corpusitems; bij gelijkspel de kleinste. Deterministisch per corpus."""
    tel = Counter((c, v) for c, v in (combinatie_van(items[p]) for p in A5_SET) if c and v)
    return min(tel.items(), key=lambda kv: (-kv[1], kv[0]))[0]


def _dp(rijen: list[dict[str, Any]] | None) -> bool:
    return any(r.get("SupportsDirectPlay") for r in rijen or [])


def beoordeel_gekozen(stock: dict[str, Any], gekozen: dict[str, Any], binnen: set[str], uitgesloten: set[str]) -> dict[str, Any]:
    """I1 voor het gekozen apparaat: nooit meer Direct Play; binnen de scope geen Direct Play; daarbuiten en voor een
    uitgesloten profiel (MediaGuard-afspeeltest) alle vaste velden gelijk aan stock."""
    uit: dict[str, Any] = {"ruimer": [], "buiten_scope_anders": [], "binnen_scope_nog_direct_play": [], "minder_direct_play": 0}
    for item, rij in stock.items():
        for profiel, voor in rij.items():
            na = gekozen.get(item, {}).get(profiel)
            sleutel = f"{item}/{profiel}"
            if _dp(na) and not _dp(voor):
                uit["ruimer"].append(sleutel)
            if item in binnen and profiel not in uitgesloten:
                if _dp(na):
                    uit["binnen_scope_nog_direct_play"].append(sleutel)
                elif _dp(voor):
                    uit["minder_direct_play"] += 1
            elif na != voor:
                uit["buiten_scope_anders"].append(sleutel)
    return uit


def regels_uit_playlist(tekst: str) -> list[str]:
    return [r.strip() for r in tekst.splitlines() if r.strip() and not r.startswith("#")]


# --- server en clients -----------------------------------------------------------------------------------------------

class Rol:
    """Een client met eigen apparaat-ID en token (of een API-sleutel) en de gebruiker voor ``userId``."""

    def __init__(self, url: str, kop: str, gebruiker_id: str) -> None:
        self.http = Http(url, {"Authorization": kop})
        self.gebruiker_id = gebruiker_id

    @classmethod
    def apparaat(cls, url: str, apparaat_id: str) -> Rol:
        kop = f'MediaBrowser Client="Stock TV", Device="Stock TV", DeviceId="{apparaat_id}", Version="1.0"'
        auth = Http(url, {"Authorization": kop}).doe("POST", "/Users/AuthenticateByName", body={"Username": KIJKER, "Pw": KIJKER_WW})
        return cls(url, kop + f', Token="{auth["AccessToken"]}"', auth["User"]["Id"])

    def pi(self, item: dict[str, Any], profiel: dict[str, Any]) -> dict[str, Any]:
        body = {"DeviceProfile": profiel, "MaxStreamingBitrate": 120000000, "EnableDirectPlay": True, "EnableDirectStream": True,
                "EnableTranscoding": True, "AllowVideoStreamCopy": True, "AllowAudioStreamCopy": True, "AutoOpenLiveStream": False,
                **_als_web(item)}
        return self.http.doe("POST", f"/Items/{item['Id']}/PlaybackInfo", {"userId": self.gebruiker_id}, body=body)


def sleutel() -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4())}


def api_sleutel(srv: StockServer) -> Rol:
    jf = srv.jf
    assert jf
    jf.a.doe("POST", "/Auth/Keys", {"app": "correctieproef"})
    token = next(k["AccessToken"] for k in jf.a.doe("GET", "/Auth/Keys")["Items"] if k.get("AppName") == "correctieproef")
    return Rol(srv.url, f'MediaBrowser Token="{token}"', jf.admin_id)


def meld_mislukkingen(rol: Rol, item_id: str, scope: tuple[str, str]) -> list[int]:
    """Twee mislukte Direct Plays voor de combinatie (E3); genoeg voor een regel (RestrictThreshold 2)."""
    codes = []
    for i in (1, 2):
        body = {"play_session_id": f"cp-{uuid.uuid4().hex[:8]}-{i}", "item_id": item_id, "method": "DirectPlay", "outcome": "decode_error",
                "first_frame_ms": None, "fallback_from": None, "combination": {"container": scope[0], "video_codec": scope[1]}}
        codes.append(rol.http.ruw("POST", "/media/v1/playback/outcomes", body=body, headers=sleutel())[0])
    return codes


def zet_optin(beheer: Http, rol: Rol) -> dict[str, Any]:
    """E12 door de beheerder: server_correction aan voor het apparaat van ``rol``."""
    apparaat = rol.http.doe("GET", "/media/v1/devices/self")["device_id"]
    _, _, koppen = beheer.ruw("GET", f"/media/v1/devices/{apparaat}")
    etag = koppen.get("ETag") or koppen.get("Etag") or ""
    status, inhoud, _ = beheer.ruw("PUT", f"/media/v1/devices/{apparaat}/correction", body={"server_correction": True},
                                   headers={**sleutel(), "If-Match": etag})
    antwoord = json.loads(inhoud) if inhoud else {}
    return {"status": status, "server_correction": antwoord.get("server_correction"),
            "effectieve_regels": len(antwoord.get("effective_rules") or [])}


def matrix(rol: Rol, items: dict[str, dict[str, Any]], prof: dict[str, dict[str, Any]]) -> dict[str, Any]:
    return {Path(p).name: {naam: vaste_velden(rol.pi(items[p], profiel)) for naam, profiel in prof.items()} for p in A5_SET}


def latentie(rol: Rol, item: dict[str, Any], profiel: dict[str, Any], n: int) -> float:
    for _ in range(OPWARMEN):
        rol.pi(item, profiel)
    tijden = []
    for _ in range(n):
        t = time.perf_counter()
        rol.pi(item, profiel)
        tijden.append((time.perf_counter() - t) * 1000)
    return round(p95(tijden), 2)


def speel(rol: Rol, item: dict[str, Any], profiel: dict[str, Any]) -> dict[str, Any]:
    """Speelt echt: Direct Play haalt de eerste 64 KiB van de statische stream, een transcode het eerste HLS-segment."""
    bron = rol.pi(item, profiel)["MediaSources"][0]
    if bron.get("SupportsDirectPlay"):
        status, inhoud, _ = rol.http.ruw("GET", f"/Videos/{item['Id']}/stream", {"static": "true", "mediaSourceId": bron["Id"]},
                                         headers={"Range": "bytes=0-65535"})
        return {"methode": "direct_play", "ok": status in (200, 206) and len(inhoud) > 0, "status": status}
    url = bron.get("TranscodingUrl")
    if not url:
        return {"methode": "geen", "ok": False}
    basis = "http://h"  # alleen om relatieve playlistregels op te lossen; het pad gaat naar de eigen server
    pad = url
    for _ in range(3):  # master -> main -> eerste segment
        status, inhoud, _ = rol.http.ruw("GET", pad)
        if status != 200 or not inhoud:
            return {"methode": "transcode", "ok": False, "status": status}
        if not urlsplit(pad).path.endswith(".m3u8"):
            return {"methode": "transcode", "ok": True, "status": status}
        regels = regels_uit_playlist(inhoud.decode("utf-8", "replace"))
        if not regels:
            return {"methode": "transcode", "ok": False, "status": status}
        volgende = urlsplit(urljoin(basis + pad, regels[0]))
        pad = volgende.path + ("?" + volgende.query if volgende.query else "")
    return {"methode": "transcode", "ok": False}


def meet(srv: StockServer, naam: str, prof: dict[str, dict[str, Any]], n: int) -> tuple[dict[str, Any], dict[str, Any]]:
    jf = srv.jf
    assert jf
    jf.login(GEBRUIKER, WACHTWOORD)
    # Via de API: de datamap is bij de plugin 0700 van uid 568.
    uit: dict[str, Any] = {"encoding_sha256": hashlib.sha256(json.dumps(jf.encoding(), sort_keys=True).encode()).hexdigest()}
    if naam != "stock":
        uit["actieve_modules"] = stel_modules_in(jf.a, set() if naam == "plugin-uit" else {"devices"})
    items = {i["Path"]: i for i in jf.items()}
    ontbreekt = [p for p in A5_SET if p not in items]
    if ontbreekt:
        raise RuntimeError(f"{len(ontbreekt)} corpusitems ontbreken, bijvoorbeeld {ontbreekt[0]}")
    scope = kies_scope(items)
    rollen = {"beheerder": Rol(srv.url, jf.a.headers["Authorization"], jf.admin_id), "x": Rol.apparaat(srv.url, APPARAAT_X),
              "y": Rol.apparaat(srv.url, APPARAAT_Y), "api-sleutel": api_sleutel(srv)}
    if naam in ("plugin-aan", "plugin-optin"):
        uit["uitkomsten"] = {r: meld_mislukkingen(rollen[r], items[A5_SET[0]]["Id"], scope) for r in ("x", "y")}
    if naam == "plugin-optin":
        uit["opt_in"] = zet_optin(jf.a, rollen["x"])
    uit["scope"] = list(scope)
    uit["matrix"] = {r: matrix(rol, items, prof) for r, rol in rollen.items()}
    if naam != "stock":
        log = srv.logs(5000).splitlines()
        uit["filterlog"] = {"direct_play_uit": sum("JL-SERVERCORRECTIE Direct Play uit" in r for r in log),
                            "overgeslagen": sorted({r.split("JL-SERVERCORRECTIE", 1)[1].strip() for r in log
                                                    if "JL-SERVERCORRECTIE overgeslagen" in r})}
    buiten = next(items[p] for p in A5_SET if combinatie_van(items[p]) != scope)
    uit["p95_ms"] = {r: latentie(rollen[r], buiten, prof["chromium"], n) for r in ("beheerder", "x")}
    if naam == "plugin-optin":
        # Geen geweigerde start: een gecorrigeerd item speelt echt af via transcode (na de meting; ffmpeg loopt daarna door).
        binnen = next(items[p] for p in A5_SET if combinatie_van(items[p]) == scope)
        uit["speel_gecorrigeerd"] = speel(rollen["x"], binnen, prof["chromium"])
    return uit, {"items": items, "rollen": rollen, "scope": scope}


def restanten(srv: StockServer) -> dict[str, Any]:
    """Wat na "alles van F5 verwijderen" en het verwijderen van de plugin op schijf staat (relatieve paden), en de rijen."""
    paden = sorted(str(p.relative_to(srv.map)) for p in srv.map.rglob("*")
                   if p.is_file() and any(d in ("jelly-leon", "JellyLeon") or d.startswith("JellyLeon_") for d in p.relative_to(srv.map).parts))
    db = next(iter(srv.map.rglob("jelly-leon/devices/devices.db")), None)
    rijen: dict[str, int] = {}
    if db is not None:
        with sqlite3.connect(f"file:{db}?mode=ro", uri=True) as v:
            rijen = {t: v.execute(f"SELECT COUNT(*) FROM {t}").fetchone()[0] for t in DEVICE_TABELLEN}  # noqa: S608 - vaste namen
    return {"bestanden": paden[:60], "aantal_bestanden": len(paden), "devices_db_rijen": rijen}


def terugrol(srv: StockServer, prof: dict[str, dict[str, Any]], ctx: dict[str, Any], dll: Path) -> dict[str, Any]:
    jf = srv.jf
    assert jf
    items, x = ctx["items"], ctx["rollen"]["x"]
    uit: dict[str, Any] = {"modules_uit": stel_modules_in(jf.a, set())}
    uit["x_na_devices_uit"] = matrix(x, items, prof)
    status, export, _ = jf.a.ruw("GET", "/media/v1/devices/export")
    uit["export_status"] = status
    status, inhoud, _ = jf.a.ruw("POST", "/media/v1/devices/data/remove-all", {"dry_run": "false"},
                                 body={"export_sha256": hashlib.sha256(export).hexdigest()}, headers=sleutel())
    antwoord = json.loads(inhoud) if inhoud else {}
    uit["verwijder_alles"] = {"status": status, "applied": antwoord.get("applied"), "also_removed": antwoord.get("also_removed"),
                              "remaining": antwoord.get("remaining")}
    srv.stop()
    srv.verwijder(data=False)
    srv._eigenaar(f"{os.getuid()}:{os.getgid()}")  # terug van uid 568, zodat stock als gewone gebruiker draait
    shutil.rmtree(srv.map / "config/plugins" / "JellyLeon_0.1.0.0")
    srv.plugin = None
    srv.start(schoon=False)
    assert srv.jf
    srv.jf.login(GEBRUIKER, WACHTWOORD)
    uit["restanten"] = restanten(srv)
    x = Rol.apparaat(srv.url, APPARAAT_X)
    uit["x_stock_terug"] = matrix(x, items, prof)
    chromium = prof["chromium"]
    direct = next((items[p] for p in A5_SET if _dp(vaste_velden(x.pi(items[p], chromium)))), None)
    transcode = next((items[p] for p in A5_SET if not _dp(vaste_velden(x.pi(items[p], chromium)))), None)
    uit["speel_direct_play"] = speel(x, direct, chromium) if direct else {"ok": False, "methode": "geen item"}
    uit["speel_transcode"] = speel(x, transcode, chromium) if transcode else {"ok": False, "methode": "geen item"}
    uit["plugin_dll_weg"] = not any(srv.map.rglob(dll.name))
    return uit


def beoordeel(uitkomst: dict[str, Any]) -> dict[str, Any]:
    stock = uitkomst["stock"]["matrix"]
    optin = uitkomst["plugin-optin"]
    binnen = {Path(p).name for p in A5_SET if p in uitkomst["_scope_items"]}
    afwijkend = {f"{s}/{r}": vergelijk(stock[r], uitkomst[s]["matrix"][r]) for s in SYSTEMEN[1:] for r in ROLLEN
                 if not (s == "plugin-optin" and r == "x")}
    gekozen = beoordeel_gekozen(stock["x"], optin["matrix"]["x"], binnen, {MEDIAGUARD})
    meerkost = {s: {r: round(uitkomst[s]["p95_ms"][r] - uitkomst["stock"]["p95_ms"][r], 2) for r in ("beheerder", "x")} for s in SYSTEMEN[1:]}
    t = uitkomst["terugrol"]
    eisen = {
        "encoding_gelijk": len({uitkomst[s]["encoding_sha256"] for s in SYSTEMEN}) == 1,
        "module_actief": all(uitkomst[s].get("actieve_modules") == ["devices"] for s in ("plugin-aan", "plugin-optin"))
        and all(c == 202 for s in ("plugin-aan", "plugin-optin") for cs in uitkomst[s]["uitkomsten"].values() for c in cs),
        "opt_in_e12": optin["opt_in"]["status"] == 200 and optin["opt_in"]["server_correction"] is True
        and optin["opt_in"]["effectieve_regels"] >= 1,
        "niet_gekozen_gelijk": not any(afwijkend.values()),
        "gekozen_speelt_via_transcode": optin["speel_gecorrigeerd"] == {**optin["speel_gecorrigeerd"], "methode": "transcode", "ok": True},
        "gekozen_i1": not gekozen["ruimer"] and not gekozen["buiten_scope_anders"] and not gekozen["binnen_scope_nog_direct_play"]
        and gekozen["minder_direct_play"] > 0,
        "p95_meerkost": all(v <= GRENS_MS for rij in meerkost.values() for v in rij.values()),
        "terugrol_devices_uit": not vergelijk(stock["x"], t["x_na_devices_uit"]),
        "terugrol_verwijder_alles": t["export_status"] == 200 and t["verwijder_alles"]["status"] == 200
        and t["verwijder_alles"]["applied"] is True
        and not any(t["restanten"]["devices_db_rijen"].values()),
        "terugrol_stock": not vergelijk(stock["x"], t["x_stock_terug"]) and t["plugin_dll_weg"]
        and t["speel_direct_play"]["ok"] and t["speel_transcode"]["ok"],
    }
    return {"eisen": eisen, "afwijkend_tegen_stock": afwijkend, "gekozen_apparaat": gekozen, "p95_meerkost_ms": meerkost}


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="correctie_proef")
    p.add_argument("--image", default=STOCK_IMAGE, help="stock 12.x op digest")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde plugin-DLL")
    p.add_argument("--rapport", type=Path, required=True)
    p.add_argument("--herhalingen", type=int, default=200, help="getimede PlaybackInfo-verzoeken per rol en stand")
    a = p.parse_args(argv)
    dll = a.plugin_map / PLUGIN_DLL
    if not dll.is_file():
        print(f"[FOUT] {dll} bestaat niet", file=sys.stderr)
        return 2
    prof = profielen()
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    basis = StockServer("cp-basis", image=a.image, gpu=False)
    servers = [basis]
    uitkomst: dict[str, Any] = {}
    try:
        basis.start()
        basis.inrichten()
        assert basis.jf
        basis.jf.gebruiker(KIJKER, KIJKER_WW)
        basis.stop()
        for naam in SYSTEMEN:
            srv = StockServer(f"cp-{naam}", image=a.image, gpu=False, plugin=None if naam == "stock" else dll)
            servers.append(srv)
            shutil.rmtree(srv.map, ignore_errors=True)
            (srv.map / "cache").mkdir(parents=True)
            shutil.copytree(basis.map / "config", srv.map / "config", symlinks=True)
            srv.start(schoon=False)
            uitkomst[naam], ctx = meet(srv, naam, prof, a.herhalingen)
            print(f"[INFO] {naam} gemeten ({datetime.now(UTC):%H:%M:%S})", flush=True)
            if naam == "plugin-optin":
                uitkomst["_scope_items"] = [q for q in A5_SET if combinatie_van(ctx["items"][q]) == ctx["scope"]]
                uitkomst["terugrol"] = terugrol(srv, prof, ctx, dll)
                print("[INFO] terugrol gemeten", flush=True)
            srv.stop()
    finally:
        for srv in servers:
            srv.verwijder()
    oordeel = beoordeel(uitkomst)
    in_orde = all(oordeel["eisen"].values())
    t = uitkomst["terugrol"]
    document = {
        "schema": "jelly-leon/b03-068-correctie/1", "begin": begin, "image": a.image,
        "plugin_dll_sha256": hashlib.sha256(dll.read_bytes()).hexdigest(), "items": len(A5_SET), "profielen": sorted(prof),
        "rollen": list(ROLLEN), "scope_regel": uitkomst["plugin-optin"]["scope"], "items_in_scope": len(uitkomst["_scope_items"]),
        "herhalingen_p95": a.herhalingen, "grens_p95_meerkost_ms": GRENS_MS,
        "systemen": {s: {k: v for k, v in uitkomst[s].items() if k != "matrix"} for s in SYSTEMEN},
        **oordeel,
        "terugrol": {k: v for k, v in t.items() if k not in ("x_na_devices_uit", "x_stock_terug")},
        "niet_gedraaid": ["Android TV-profiel en officiële apps: niet gevangen (emulatorbaan, S-G4-30); NIET GEDRAAID",
                          "Derden-clients met legacy-headers: niet beweerd"],
        "uitkomst": "IN ORDE" if in_orde else "AFWIJKING",
        "validatie": "Sim-getest (lokale wegwerpcontainers op kopieën van één datamap)",
    }
    a.rapport.parent.mkdir(parents=True, exist_ok=True)
    a.rapport.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    niet = [k for k, v in oordeel["eisen"].items() if not v]
    print(f"RESULTAAT: {document['uitkomst']} ({len(oordeel['eisen']) - len(niet)}/{len(oordeel['eisen'])} eisen; "
          f"p95-meerkost {oordeel['p95_meerkost_ms']}; minder Direct Play X {oordeel['gekozen_apparaat']['minder_direct_play']}"
          + (f"; afwijkend: {niet}" if niet else "") + ")")
    return 0 if in_orde else 1


if __name__ == "__main__":
    raise SystemExit(main())
