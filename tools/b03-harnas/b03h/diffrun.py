"""Differentiële controle-run (B03 2.0 §10.15; gedeeld gereedschap voor JLT-65 en de gegevensbescherming).

Twee systemen (standaard: stock tegen stock; later stock tegen Jelly Leon) krijgen exact hetzelfde scenario op **kopieën
van dezelfde datamap**. Daarna worden de echte 12.x-tabellen (``BaseItems``, ``UserData``, ``Users``, … — een tabel
``Items`` bestaat in 12.x niet) rij voor rij vergeleken. Alleen de vaste uitzonderingen (tijdstempels van activiteit,
tokens) en de toegestane wijzigingslijst per module mogen verschillen. Waarden van geheime kolommen komen nooit in het
rapport.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import sqlite3
import subprocess
import tempfile
import time
import uuid
from collections import Counter
from collections.abc import Callable
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from . import meetslot
from .corpus import CORPUS
from .corpus.manifest import sha256_bestand
from .jfapi import CLIENT, Http, Jellyfin
from .stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, WERK, StockServer

REPO = Path(__file__).resolve().parents[3]
# Vaste uitzonderingen (plan: "Users.LastActivityDate en BaseItems.DateLastSaved e.d. veranderen altijd").
VASTE_UITZONDERINGEN: dict[str, set[str]] = {
    "Users": {"LastActivityDate", "LastLoginDate", "RowVersion", "InvalidLoginAttemptCount"},
    "BaseItems": {"DateLastSaved", "DateLastRefreshed", "DateLastMediaAdded"},
    "Devices": {"AccessToken", "DateLastActivity", "DateModified", "DateCreated", "Id"},
    "DeviceOptions": {"Id"},
    "ActivityLogs": {"DateCreated", "Id", "ShortOverview", "Overview", "RowVersion"},
    "UserData": {"LastPlayedDate"},
    "__EFMigrationsHistory": set(),
}
# Tabellen die een ondertitelpublicatie (B03-047, S-G3-08) nooit mag raken: altijd apart in het rapport.
BEWAAKT_PUBLICATIE = ("MediaSegments", "TrickplayInfos", "KeyframeData", "Chapters", "UserData")
GEHEIM = {("Devices", "AccessToken"), ("ApiKeys", "AccessToken"), ("Users", "Password"), ("Users", "EasyPassword")}
VASTE_DATUM = "2026-01-02T03:04:05.0000000Z"


def _rijen(db: Path) -> dict[str, tuple[list[str], list[tuple]]]:
    with tempfile.TemporaryDirectory() as tmp:
        kopie = Path(tmp) / db.name
        shutil.copy2(db, kopie)
        for f in db.parent.glob(db.name + "-*"):
            shutil.copy2(f, Path(tmp) / f.name)
        con = sqlite3.connect(f"{kopie.as_uri()}?mode=ro", uri=True)
        try:
            tabellen = [r[0] for r in con.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'")]
            if not tabellen:
                raise ValueError("de testdatabase bevat geen tabellen")
            uit = {}
            for t in tabellen:
                cur = con.execute(f'SELECT * FROM "{t}"')  # noqa: S608 - tabelnaam uit sqlite_master
                kolommen = [c[0] for c in cur.description]
                uit[t] = (kolommen, [tuple(r) for r in cur.fetchall()])
            return uit
        finally:
            con.close()


def _id(waarde: Any) -> str:
    """Item-ID als 32 hex-tekens, ongeacht TEXT (met of zonder streepjes) of BLOB (gemengde bytevolgorde van EF Core)."""
    if isinstance(waarde, bytes) and len(waarde) == 16:
        return uuid.UUID(bytes_le=waarde).hex
    return str(waarde).replace("-", "").lower()


def vergelijk(db_a: Path, db_b: Path, toegestaan: dict[str, set[str]] | None = None,
              rij_beperking: dict[str, tuple[str, set[str]]] | None = None) -> dict[str, Any]:
    """Vergelijkt twee datamappen-databases. Rijen worden gematcht op alle kolommen behalve de uitzonderingen.

    ``"*"`` als kolom in ``toegestaan`` laat de hele tabel vrij (ook het aantal rijen): alleen voor een tabel die een module
    aantoonbaar volledig herschrijft (MediaStreamInfos bij een nieuw extern spoor, UG-GEM-21). Met ``rij_beperking``
    ``{tabel: (kolom, item-ID's)}`` geldt die vrijstelling alleen voor de rijen waarvan ``kolom`` een van die ID's is; alle
    andere rijen van de tabel worden volledig vergeleken."""
    uitz = {t: set(k) for t, k in VASTE_UITZONDERINGEN.items()}
    for t, k in (toegestaan or {}).items():
        uitz.setdefault(t, set()).update(k)
    a, b = _rijen(db_a), _rijen(db_b)
    rapport: dict[str, Any] = {"tabellen": {}, "verschillen_buiten_uitzonderingen": 0, "uitzonderingen_geraakt": {}}
    for t in sorted(set(a) | set(b)):
        if t not in a or t not in b:
            rapport["tabellen"][t] = {"fout": "tabel ontbreekt in " + ("a" if t not in a else "b")}
            rapport["verschillen_buiten_uitzonderingen"] += 1
            continue
        ka, ra = a[t]
        kb, rb = b[t]
        if "*" in uitz.get(t, set()) and t in (rij_beperking or {}) and ka == kb and (rij_beperking or {})[t][0] in ka:
            kol, ids = (rij_beperking or {})[t]
            pos = ka.index(kol)
            vrij_a = [r for r in ra if _id(r[pos]) in ids]
            vrij_b = [r for r in rb if _id(r[pos]) in ids]
            ra = [r for r in ra if _id(r[pos]) not in ids]
            rb = [r for r in rb if _id(r[pos]) not in ids]
            if sorted(map(repr, vrij_a)) != sorted(map(repr, vrij_b)):
                rapport["uitzonderingen_geraakt"][t] = ["* (alleen rijen van het gepubliceerde item)"]
            uitz[t] = set()
        if "*" in uitz.get(t, set()):
            rapport["tabellen"][t] = {"rijen_a": len(ra), "rijen_b": len(rb), "geheel_toegestaan": True}
            if ka != kb or sorted(map(repr, ra)) != sorted(map(repr, rb)):
                rapport["uitzonderingen_geraakt"][t] = ["*"]
            continue
        if ka != kb:
            rapport["tabellen"][t] = {"fout": "kolommen verschillen"}
            rapport["verschillen_buiten_uitzonderingen"] += 1
            continue
        genegeerd = [i for i, k in enumerate(ka) if k in uitz.get(t, set())]
        vergeleken = [i for i in range(len(ka)) if i not in genegeerd]

        def sleutel(rij: tuple, vergeleken: list[int] = vergeleken) -> tuple:
            return tuple(rij[i] for i in vergeleken)

        sa = Counter(map(sleutel, ra))
        sb = Counter(map(sleutel, rb))
        alleen_a = sorted((sa - sb).elements(), key=repr)
        alleen_b = sorted((sb - sa).elements(), key=repr)
        geraakt = []
        if genegeerd and len(ra) == len(rb):
            for i in genegeerd:
                if sorted(map(repr, (r[i] for r in ra))) != sorted(map(repr, (r[i] for r in rb))):
                    geraakt.append(ka[i])
        if geraakt:
            rapport["uitzonderingen_geraakt"][t] = geraakt
        info: dict[str, Any] = {"rijen_a": len(ra), "rijen_b": len(rb), "genegeerde_kolommen": [ka[i] for i in genegeerd]}
        if alleen_a or alleen_b:
            verborgen = {i for i, k in enumerate([ka[j] for j in vergeleken]) if (t, k) in GEHEIM}
            info["alleen_in_a"] = [_toon(r, verborgen) for r in alleen_a[:5]]
            info["alleen_in_b"] = [_toon(r, verborgen) for r in alleen_b[:5]]
            info["verschil_rijen"] = len(alleen_a) + len(alleen_b)
            rapport["verschillen_buiten_uitzonderingen"] += len(alleen_a) + len(alleen_b)
        rapport["tabellen"][t] = info
    return rapport


def _toon(rij: tuple, verborgen: set[int]) -> list[Any]:
    return ["<geheim>" if i in verborgen else (v if not isinstance(v, bytes) else f"<{len(v)} bytes>") for i, v in enumerate(rij)]


# --- scenario ---------------------------------------------------------------------------------------------------

def modulelijst(api: Http) -> tuple[dict[str, bool], str]:
    status, inhoud, headers = api.ruw("GET", "/media/v1/modules")
    etag = next((v for k, v in headers.items() if k.lower() == "etag"), "")
    if status != 200 or not etag:
        raise ValueError(f"Modulelijst onleesbaar (HTTP {status}, ETag aanwezig: {bool(etag)}).")
    modules = {}
    for item in json.loads(inhoud)["items"]:
        slug, aan = item["slug"], item["enabled"]
        if not isinstance(slug, str) or not re.fullmatch(r"[a-z][a-z0-9-]*", slug) or slug in modules or not isinstance(aan, bool):
            raise ValueError("Ongeldige of dubbele module in de modulelijst.")
        modules[slug] = aan
    if not modules:
        raise ValueError("De plugin meldt nul modules.")
    return modules, etag


def stel_modules_in(api: Http, actief: set[str] | None) -> list[str]:
    """Stel de volledige modulelijst in; None selecteert alle geregistreerde modules."""
    modules, etag = modulelijst(api)
    if actief is not None and actief - modules.keys():
        raise ValueError("Een gevraagde module ontbreekt in de plugin.")
    verwacht = {slug: actief is None or slug in actief for slug in modules}
    for slug, aan in modules.items():
        if aan != verwacht[slug]:
            api.doe("PUT", f"/media/v1/modules/{slug}", body={"enabled": verwacht[slug]},
                    headers={"If-Match": etag, "Idempotency-Key": str(uuid.uuid4())})
            standen, etag = modulelijst(api)
            if standen.get(slug) is not verwacht[slug]:
                toestand = "nog uit" if verwacht[slug] else "nog aan"
                raise ValueError(f"Module {slug} is na het schakelen {toestand} of ontbreekt.")
    standen, _ = modulelijst(api)
    if standen != verwacht:
        raise ValueError("De actieve modules wijken af van de opgevraagde modulelijst.")
    return sorted(slug for slug, aan in standen.items() if aan)


SCAN_BOVENGRENS_S = 300.0
# Statuswoorden van moduleroutes die "er loopt nog werk" betekenen (quality.status/segments.status).
BEZIG = {"running", "scanning", "busy", "bezig"}


def wacht_tot_stil(lees: Callable[[], list[str]], *, stil: int = 3, bovengrens: float = SCAN_BOVENGRENS_S, interval: float = 2.0,
                   slaap: Callable[[float], None] = time.sleep, klok: Callable[[], float] = time.monotonic) -> dict[str, Any]:
    """Peilt ``lees`` (namen van jobs die nog lopen) tot ``stil`` peilingen achter elkaar leeg zijn, of tot de bovengrens.

    Geeft ``klaar`` en bij een overschrijding de namen die nog liepen (``niet_klaar``): de run meldt dan welke job niet klaar was."""
    begin, leeg, laatste, peilingen = klok(), 0, [], 0
    while True:
        laatste = lees()
        peilingen += 1
        leeg = leeg + 1 if not laatste else 0
        if leeg >= stil:
            return {"klaar": True, "niet_klaar": [], "peilingen": peilingen, "duur_s": round(klok() - begin, 1)}
        if klok() - begin >= bovengrens:
            return {"klaar": False, "niet_klaar": sorted(laatste), "peilingen": peilingen, "duur_s": round(klok() - begin, 1)}
        slaap(interval)


def bibliotheekscan_en_jobs(jf: Jellyfin, plugin: bool, **wacht: Any) -> dict[str, Any]:
    """Echte bibliotheekscan (``POST /Library/Refresh``) en wachten op de scan, elke geplande taak en (met plugin) de modulejobs.

    Metadata, universele bibliotheek en Subtitles lopen via de scan en de geplande taken; quality en segments melden zelf een
    status. Het resultaat bevat per module alleen de woorden ``state``/``health``/``reason``, nooit titels of paden."""
    jf.a.doe("POST", "/Library/Refresh")
    vorige = [-1]

    def lees() -> list[str]:
        bezig = [t["Name"] for t in jf.a.doe("GET", "/ScheduledTasks", {"isHidden": "false"}) if t.get("State") == "Running"]
        aantal = jf.a.doe("GET", "/Items", {"recursive": "true", "limit": "0"}).get("TotalRecordCount", 0)
        if aantal != vorige[0]:
            bezig.append("itemaantal verandert")
        vorige[0] = aantal
        if plugin:
            for slug in ("quality", "segments"):
                status, inhoud, _ = jf.a.ruw("GET", f"/media/v1/{slug}/status")
                if status == 200 and any(str(v).lower() in BEZIG for k, v in json.loads(inhoud).items() if k in ("state", "health")):
                    bezig.append(f"module {slug}")
        return bezig

    uitkomst = wacht_tot_stil(lees, **wacht)
    uitkomst["items"] = vorige[0]
    if plugin:
        woorden = {}
        for slug in ("quality", "segments"):
            status, inhoud, _ = jf.a.ruw("GET", f"/media/v1/{slug}/status")
            if status == 200:
                woorden[slug] = {k: v for k, v in json.loads(inhoud).items() if k in ("state", "health", "reason", "reason_code")}
        uitkomst["modulestatus"] = woorden
    return uitkomst


def zet_alle_modules_aan(api: Http) -> list[str]:
    return stel_modules_in(api, None)


def scenario(server: StockServer, extra: bool = False, alle_modules: bool = False) -> dict[str, Any]:
    """Zelfde handelingen op elk systeem: gezien (vaste datum), favoriet, beoordeling, hervatpunt met spoorkeuze.

    ``extra`` (alleen voor de negatieve proef) voegt op één systeem één favoriet toe: de vergelijking moet dat vinden."""
    jf = server.jf
    assert jf
    jf.login(GEBRUIKER, WACHTWOORD)
    uid = jf.admin_id
    items = sorted(jf.items(), key=lambda i: i["Path"])
    gebruikers = jf.a.doe("GET", "/Users")
    if not items or not uid or not any(u["Id"] == uid for u in gebruikers):
        raise ValueError("De controle-run vereist media en een aantoonbaar aanwezige proefgebruiker.")
    modules = zet_alle_modules_aan(jf.a) if alle_modules else []
    log = []
    for i, it in enumerate(items):
        iid = it["Id"]
        if i % 3 == 0:
            jf.a.doe("POST", f"/UserPlayedItems/{iid}", {"userId": uid, "datePlayed": VASTE_DATUM})
            log.append(("gezien", it["Path"]))
        if i % 4 == 1:
            jf.a.doe("POST", f"/UserFavoriteItems/{iid}", {"userId": uid})
            log.append(("favoriet", it["Path"]))
        if i % 5 == 2:
            jf.a.doe("POST", f"/UserItems/{iid}/Rating", {"userId": uid, "likes": "true"})
            log.append(("vind-ik-leuk", it["Path"]))
    if extra:
        jf.a.doe("POST", f"/UserFavoriteItems/{items[0]['Id']}", {"userId": uid})
        log.append(("EXTRA favoriet (negatieve proef)", items[0]["Path"]))
    it = items[-1]
    sessie = Http(server.url, {"Authorization": CLIENT + f', Token="{jf.token}"'})
    body = {"ItemId": it["Id"], "PositionTicks": 0, "PlaySessionId": "b03016-diff", "AudioStreamIndex": 1,
            "SubtitleStreamIndex": -1, "PlayMethod": "DirectPlay", "CanSeek": True}
    sessie.doe("POST", "/Sessions/Playing", body=body)
    sessie.doe("POST", "/Sessions/Playing/Progress", body={**body, "PositionTicks": 123_450_000})
    sessie.doe("POST", "/Sessions/Playing/Stopped", body={**body, "PositionTicks": 123_450_000})
    log.append(("hervatpunt 12,345 s", it["Path"]))
    time.sleep(3)
    # Echte scan na "modules aan", op A en B, vóór de vergelijking (S-G3-27 ronde 2: een scan met de modules aan kan UserData raken).
    scan = bibliotheekscan_en_jobs(jf, plugin=alle_modules)
    resultaat = {"handelingen": len(log), "items": len(items), "gebruikers": len(gebruikers), "scan": scan}
    if alle_modules:
        standen, _ = modulelijst(jf.a)
        if standen != dict.fromkeys(modules, True):
            raise ValueError("De modules stonden aan het einde van het scenario niet allemaal aan.")
        resultaat["actieve_modules"] = modules
    return resultaat


def publicatie_proef(server: StockServer, srt: str = "1\n00:00:01,000 --> 00:00:03,000\nProef B03-047.\n") -> dict[str, Any]:
    """Bootst de publicatie van de plugin na (B03-047): een eigen kopie in de interne metadatamap van één item zonder
    onthouden spoorkeuze, gevolgd door de refresh in ``ValidationOnly`` (UG-GEM-21). Wacht tot het spoor er is."""
    jf = server.jf
    assert jf
    items = sorted(jf.items(), key=lambda i: i["Path"])
    it = items[0]
    iid = it["Id"]
    voor = sum(1 for s in it.get("MediaStreams", []) if s.get("Type") == "Subtitle")
    deel = Path("metadata/library") / iid[:2] / iid
    naam = Path(it["Path"]).stem + ".Gesynchroniseerd.nl.srt"
    if server.uid568:  # de datamap is van 568 (0700): als 568 in de container schrijven; set -C = nooit overschrijven
        subprocess.run(["docker", "exec", "-i", "-u", "568:568", server.naam, "sh", "-c", 'mkdir -p "$1" && set -C && cat > "$1/$2"',
                        "sh", f"/config/{deel}", naam], input=srt, text=True, check=True, timeout=60)
    else:
        map_ = server.map / "config" / deel
        map_.mkdir(parents=True, exist_ok=True)
        with (map_ / naam).open("x", encoding="utf-8") as f:  # nooit overschrijven
            f.write(srt)
    jf.a.doe("POST", f"/Items/{iid}/Refresh", {"metadataRefreshMode": "ValidationOnly", "imageRefreshMode": "ValidationOnly",
                                               "replaceAllMetadata": "false", "replaceAllImages": "false"})
    for _ in range(60):
        time.sleep(2)
        na = [s for s in jf.items({"ids": iid})[0].get("MediaStreams", []) if s.get("Type") == "Subtitle"]
        if len(na) > voor:
            nieuw = next((s for s in na if s.get("Title") == "Gesynchroniseerd"), None)
            return {"item": it["Path"], "item_id": iid, "sporen_voor": voor, "sporen_na": len(na),
                    "nieuw_spoor": {k: (nieuw or {}).get(k) for k in ("Index", "Language", "Title", "IsDefault", "IsExternal")}}
    raise ValueError("Het gepubliceerde spoor verscheen niet na de refresh in ValidationOnly.")


def media_sha256(corpus: Path, koppelingen: dict[str, str]) -> dict[str, str]:
    """sha256 van elk gekoppeld mediabestand (pad relatief aan het corpus), voor en na de run."""
    return {str(f.relative_to(corpus)): sha256_bestand(f) for bron in sorted(koppelingen.values())
            if (corpus / bron).exists() for f in sorted((corpus / bron).rglob("*")) if f.is_file()}


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h diffrun")
    p.add_argument("--image-a", default=STOCK_IMAGE)
    p.add_argument("--image-b", default=STOCK_IMAGE)
    p.add_argument("--alle-modules", action="store_true", help="zet alle door de plugin gemelde modules op systeem B aan en controleer de stand")
    p.add_argument("--toegestaan", type=Path, help="JSON {tabel: [kolommen]} met de toegestane wijzigingen van een module")
    p.add_argument("--uit", type=Path, default=REPO / "docs/platform-v2/test-evidence/b03-016-diffrun-stock-stock.json")
    p.add_argument("--publicatie", action="store_true",
                   help="systeem b publiceert na het scenario één ondertitelkopie in de metadatamap (B03-047, nagebootst)")
    p.add_argument("--negatieve-proef", action="store_true", help="systeem b doet één extra handeling; verwacht: verschil gevonden")
    a = p.parse_args(argv)
    toegestaan = {t: set(k) for t, k in json.loads(a.toegestaan.read_text(encoding="utf-8")).items()} if a.toegestaan else None
    koppelingen = {"/media/movies/blender/hero": "bron/blender/hero", "/media/movies/kwaliteit": "afgeleid/kwaliteit",
                   "/media/series": "afgeleid/series"}
    bibliotheken = [("Films", "movies", ["/media/movies"]), ("Series", "tvshows", ["/media/series"])]
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    media_voor = media_sha256(CORPUS, koppelingen)
    with meetslot.exclusief_slot() as wacht:
        basis = StockServer("diff-basis", image=a.image_a, gpu=False, koppelingen=koppelingen)
        servers = [basis]
        try:
            basis.start()
            basis.inrichten(bibliotheken)
            basis.stop()
            uitkomst = {}
            for kant, image in (("a", a.image_a), ("b", a.image_b)):
                # De fork-image draait als 568 (anders weigert de plugin zijn opslag: 503 op /media/v1/modules).
                srv = StockServer(f"diff-{kant}", image=image, gpu=False, koppelingen=koppelingen, fork=image != STOCK_IMAGE)
                servers.append(srv)
                shutil.rmtree(srv.map, ignore_errors=True)
                srv.map.mkdir(parents=True)
                shutil.copytree(basis.map / "config", srv.map / "config", symlinks=True)
                (srv.map / "cache").mkdir()
                srv.start(schoon=False)
                uitkomst[kant] = scenario(srv, extra=a.negatieve_proef and kant == "b", alle_modules=a.alle_modules and kant == "b")
                if a.publicatie and kant == "b":
                    uitkomst[kant]["publicatie"] = publicatie_proef(srv)
                srv.stop()
                if srv.uid568:  # terug naar de eigen gebruiker: de vergelijking leest de database van buiten de container
                    srv._eigenaar(f"{os.getuid()}:{os.getgid()}")
            beperking = ({"MediaStreamInfos": ("ItemId", {_id(uitkomst["b"]["publicatie"]["item_id"])})}
                         if a.publicatie and "*" in (toegestaan or {}).get("MediaStreamInfos", set()) else None)
            rapport = vergelijk(WERK / "servers/diff-a/config/data/jellyfin.db", WERK / "servers/diff-b/config/data/jellyfin.db",
                                toegestaan, beperking)
        finally:
            for server in servers:
                server.verwijder()
    media_na = media_sha256(CORPUS, koppelingen)
    document = {"schema": "jelly-leon/b03-016-diffrun/1", "begin": begin, "negatieve_proef": a.negatieve_proef,
                "meetslot_wacht_s": round(wacht, 1),
                "images": {"a": a.image_a, "b": a.image_b}, "scenario": uitkomst,
                "vaste_uitzonderingen": {t: sorted(k) for t, k in VASTE_UITZONDERINGEN.items()},
                "toegestaan_module": {t: sorted(k) for t, k in (toegestaan or {}).items()}, "rapport": rapport,
                "publicatie": a.publicatie,
                "media_sha256": {"bestanden": len(media_voor), "gelijk": media_voor == media_na and bool(media_voor),
                                 "voor": media_voor, "na": media_na},
                "bewaakt": {t: rapport["tabellen"].get(t, {}).get("verschil_rijen", 0) for t in BEWAAKT_PUBLICATIE},
                "uitkomst": "0 verschillen buiten de vaste uitzonderingen" if rapport["verschillen_buiten_uitzonderingen"] == 0
                else f"{rapport['verschillen_buiten_uitzonderingen']} verschillen buiten de uitzonderingen",
                "validatie": "Sim-getest (lokale testcontainers op kopieën van dezelfde datamap)"}
    if media_voor != media_na or not media_voor:
        rapport["verschillen_buiten_uitzonderingen"] += 1
        document["uitkomst"] = "mediabestanden gewijzigd of niet gemeten: " + document["uitkomst"]
    a.uit.parent.mkdir(parents=True, exist_ok=True)
    a.uit.write_text(json.dumps(document, ensure_ascii=False, indent=1, default=str) + "\n", encoding="utf-8")
    print(document["uitkomst"])
    return 0 if rapport["verschillen_buiten_uitzonderingen"] == 0 else 1
