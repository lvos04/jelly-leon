"""Voorspellingsproef Watch Together (B03-025, S-G4-09): het capaciteitsadvies voorspelt per item de afspeelmethode
(``GET /media/v1/watch/groups/{id}/admission``, alleen lezen, via upstream StreamBuilder en het laatst gemelde
apparaatprofiel); hier vergeleken met de werkelijke ``PlaybackInfo`` van dezelfde stockserver voor de 25 corpusitems
(``A5_SET``) en de drie gevangen browserprofielen (Chromium, Firefox, WebKit). Eis: >= 95% gelijk per browser.

Draai achter het stackslot: ``.lokaal/stackslot nice -n 10 python -m b03h voorspelproef --plugin-dll <dll> --uit <json>``.
Sim: wegwerpcontainer op 127.0.0.1, geen echte NAS, Emby of accounts. De sessies melden het profiel zoals jellyfin-web
dat doet (``POST /Sessions/Capabilities/Full``); er start geen transcode.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
import uuid
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from .baseline import A5_SET, _als_web
from .diffrun import stel_modules_in
from .jfapi import CLIENT, Http
from .stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, StockServer

BROWSERS = ("chromium", "firefox", "webkit")
PROFIELMAP = Path(__file__).resolve().parents[3] / "docs/platform-v2/test-evidence/b03-016-baseline-voormeting-12.4"
DREMPEL = 0.95


def vergelijk(voorspeld: str, direct_play: bool) -> bool:
    """Gelijk als de voorspelling de werkelijke uitkomst noemt; ``onbekend`` telt nooit als gelijk."""
    return voorspeld == ("direct_play" if direct_play else "transcode")


def samenvatting(rijen: list[dict[str, Any]]) -> dict[str, Any]:
    n = len(rijen)
    gelijk = sum(1 for r in rijen if r["gelijk"])
    return {"n": n, "gelijk": gelijk, "percentage": round(100.0 * gelijk / n, 1) if n else 0.0,
            "afwijkend": [{k: r[k] for k in ("item", "voorspeld", "werkelijk")} for r in rijen if not r["gelijk"]]}


def voorspelling(sessie: Http, groep: str, item_id: str) -> str:
    """De voorspelde methode van het opgegeven item voor de groep met één deelnemer: direct_play, transcode of onbekend."""
    antwoord = sessie.doe("GET", f"/media/v1/watch/groups/{groep}/admission?item_id={item_id}")
    pr = antwoord["prediction"]
    if pr["direct_play"] == 1:
        return "direct_play"
    return "transcode" if pr["transcode"] == 1 else "onbekend"


def meet_browser(srv: StockServer, naam: str, profiel: dict[str, Any], items: dict[str, dict[str, Any]]) -> list[dict[str, Any]]:
    jf = srv.jf
    assert jf
    # Eigen apparaat per browser: een eigen sessie met eigen gemeld profiel.
    kop = CLIENT.replace("jl-b03016-harnas", f"voorspel-{naam}")
    auth = Http(srv.url, {"Authorization": kop}).doe("POST", "/Users/AuthenticateByName", body={"Username": GEBRUIKER, "Pw": WACHTWOORD})
    s = Http(srv.url, {"Authorization": kop + f', Token="{auth["AccessToken"]}"'})
    s.doe("POST", "/Sessions/Capabilities/Full", body={
        "PlayableMediaTypes": ["Audio", "Video"], "SupportsMediaControl": True,
        "DeviceProfile": profiel})
    groep = s.doe("POST", "/SyncPlay/New", body={"GroupName": f"voorspel-{naam}-{uuid.uuid4().hex[:6]}"})
    gid = groep["GroupId"] if isinstance(groep, dict) else None
    if gid is None:  # 12.x geeft 204 en een groepslijst
        gid = s.doe("GET", "/SyncPlay/List")[0]["GroupId"]
    rijen = []
    try:
        for pad in A5_SET:
            it = items[pad]
            # Eerst het advies met item_id, dan pas de start: zo meten we de voorspelling vóór de start.
            voorspeld = voorspelling(s, gid, it["Id"])
            s.doe("POST", "/SyncPlay/SetNewQueue", body={"PlayingQueue": [it["Id"]], "PlayingItemPosition": 0, "StartPositionTicks": 0})
            pi = jf.playbackinfo(it["Id"], profiel, extra=_als_web(it))
            dp = bool(pi["MediaSources"][0]["SupportsDirectPlay"])
            rijen.append({"item": Path(pad).name, "voorspeld": voorspeld, "werkelijk": "direct_play" if dp else "transcode",
                          "gelijk": vergelijk(voorspeld, dp)})
    finally:
        s.doe("POST", "/SyncPlay/Leave", verwacht=(200, 204, 400, 404))
    return rijen


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="voorspelproef")
    p.add_argument("--plugin-dll", type=Path, required=True)
    p.add_argument("--uit", type=Path, required=True)
    p.add_argument("--image", default=STOCK_IMAGE)
    a = p.parse_args(argv)
    if not a.plugin_dll.is_file():
        print(f"[FOUT] {a.plugin_dll} bestaat niet", file=sys.stderr)
        return 2
    profielen = {b: json.loads((PROFIELMAP / f"deviceprofile-{b}.json").read_text(encoding="utf-8")) for b in BROWSERS}
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    srv = StockServer("voorspel", image=a.image, gpu=False, plugin=a.plugin_dll)
    uitkomst: dict[str, Any] = {}
    try:
        srv.start()
        srv.inrichten()
        jf = srv.jf
        assert jf
        jf.login(GEBRUIKER, WACHTWOORD)
        actief = stel_modules_in(jf.a, {"watch"})
        items = {i["Path"]: i for i in jf.items()}
        ontbreekt = [x for x in A5_SET if x not in items]
        if ontbreekt:
            raise RuntimeError(f"{len(ontbreekt)} corpusitems ontbreken, bijvoorbeeld {ontbreekt[0]}")
        for b in BROWSERS:
            rijen = meet_browser(srv, b, profielen[b], items)
            uitkomst[b] = {**samenvatting(rijen), "rijen": rijen}
            print(f"[INFO] {b}: {uitkomst[b]['gelijk']}/{uitkomst[b]['n']} gelijk ({uitkomst[b]['percentage']}%)", flush=True)
    finally:
        srv.verwijder()
    haal = all(uitkomst[b]["n"] == len(A5_SET) and uitkomst[b]["percentage"] >= DREMPEL * 100 for b in BROWSERS) if uitkomst else False
    document = {
        "schema": "jelly-leon/b03-025-voorspelproef/1", "begin": begin, "image": a.image,
        "plugin_dll_sha256": hashlib.sha256(a.plugin_dll.read_bytes()).hexdigest(), "actieve_modules": actief,
        "items": len(A5_SET), "browsers": list(BROWSERS), "drempel_procent": DREMPEL * 100,
        "browserprofielen": "gevangen jellyfin-web-profielen (S-P40-50), gemeld via Sessions/Capabilities/Full",
        "resultaat": {b: {k: v for k, v in uitkomst[b].items() if k != "rijen"} for b in uitkomst},
        "rijen": {b: uitkomst[b]["rijen"] for b in uitkomst},
        "uitkomst": "VOLDOET" if haal else "VOLDOET NIET",
        "validatie": "Sim-getest (wegwerpcontainer, gevangen profielen); NIET GEVALIDEERD (echte NAS)",
    }
    a.uit.parent.mkdir(parents=True, exist_ok=True)
    a.uit.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {document['uitkomst']} " + "; ".join(f"{b} {uitkomst[b]['percentage']}% (n={uitkomst[b]['n']})" for b in uitkomst))
    return 0 if haal else 1


if __name__ == "__main__":
    raise SystemExit(main())
