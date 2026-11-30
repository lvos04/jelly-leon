"""WT-1e (B03-021) live: health van Watch Together met de decorator actief of geforceerd inactief, zonder en met een gast.

De geforceerd inactieve decorator komt uit de proefbouw (tools/jelly-leon/bouw_wt1e_proef.sh); de gewone Release-DLL
is de controlemeting. Alleen een lokale wegwerpserver met synthetische gebruikers; geen titels of namen in het rapport.
"""
from __future__ import annotations

import argparse
import json
import shutil
import sqlite3
import tempfile
import time
import uuid
from contextlib import closing
from pathlib import Path
from typing import Any

from hub_sim import HubSim
from plugin_proef import PLUGIN_DLL, PLUGIN_ID, Server, eerste_beheerder
from watch_contract import schakel

BUNDEL = "/usr/share/jelly-leon/plugins/JellyLeon_0.1.0.0/" + PLUGIN_DLL


def watch_check(server: Server, hub: HubSim) -> tuple[str, dict[str, Any]]:
    from b03h.jfapi import Http

    health = Http(server.url).doe("GET", "/connector/v1/health", headers={"Authorization": "Bearer " + hub.token(gebruik="hub_service")})
    check = next(c for c in health["checks"] if c["name"] == "watch_together")
    return health["status"], check


def degraded_events(data: Path) -> list[str]:
    with closing(sqlite3.connect((data / "core" / "core.db").as_uri() + "?mode=ro", uri=True)) as db:
        rijen = db.execute("SELECT json FROM outbox WHERE module='watch'").fetchall()
    return [json.loads(r[0])["payload"].get("reason", "") for r in rijen
            if json.loads(r[0])["event_type"] == "media.watchgroup.degraded"]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--image", required=True)
    parser.add_argument("--plugin-map", type=Path, help="plugin-DLL voor de stock-runtime (gekopieerd naar de datamap)")
    parser.add_argument("--image-plugin-map", type=Path, help="plugin-DLL die de meegeleverde DLL van de fork-image vervangt")
    parser.add_argument("--verwacht", choices=("actief", "inactief"), required=True)
    parser.add_argument("--werkmap", required=True, type=Path)
    parser.add_argument("--rapport", required=True, type=Path)
    args = parser.parse_args()
    werk = Path(tempfile.mkdtemp(prefix="jl-wt1e-", dir=args.werkmap)).resolve()
    server = Server(werk.name, args.image, werk / "server", werk / "media")
    resultaat: dict[str, Any] = {"image": args.image, "verwacht": args.verwacht, "metingen": {}, "geslaagd": False}
    m = resultaat["metingen"]
    fase = "opstarten"
    try:
        server.media.mkdir()
        if args.plugin_map:
            doel = server.config / "plugins" / "JellyLeon_0.1.0.0"
            doel.mkdir(parents=True)
            shutil.copy2(args.plugin_map / PLUGIN_DLL, doel)
        if args.image_plugin_map:
            server.koppelingen.append(f"{(args.image_plugin_map / PLUGIN_DLL).resolve()}:{BUNDEL}:ro")
        server.start()
        beheer = eerste_beheerder(server, uuid.uuid4().hex)
        fase = "schakelaar"
        schakel(beheer.http, True)
        m["decorator_active"] = beheer.http.doe("GET", "/media/v1/watch/capabilities")["decorator_active"]
        fase = "hub-koppeling"
        hub = HubSim()
        set_ = hub.sleutelset()
        beheer.http.doe("POST", "/media/v1/hub-link/verify", body={"keyset": set_})
        beheer.http.doe("PUT", "/media/v1/hub-link", body={"keyset": set_, "fingerprint": hub.vingerafdruk(), "service_id": hub.service_id},
                        headers={"Idempotency-Key": str(uuid.uuid4())})
        fase = "health zonder gast"
        m["totaal_zonder_gast"], check = watch_check(server, hub)
        m["watch_zonder_gast"] = check["status"]
        m["detail_zonder_gast"] = check.get("detail")
        fase = "gast"
        gast = beheer.http.doe("POST", "/Users/New", body={"Name": "wt1e-gast", "Password": uuid.uuid4().hex})["Id"]
        config = beheer.http.doe("GET", f"/Plugins/{PLUGIN_ID}/Configuration")
        sleutel = next(k for k in config if k.lower() == "watchtogether")
        lijst = next(k for k in config[sleutel] if k.lower() == "guestuserids")
        config[sleutel][lijst] = [gast]
        beheer.http.doe("POST", f"/Plugins/{PLUGIN_ID}/Configuration", body=config)
        fase = "health met gast"
        m["totaal_met_gast"], check = watch_check(server, hub)
        m["watch_met_gast"] = check["status"]
        m["detail_met_gast"] = check.get("detail")
        fase = "outbox"
        laatste = time.monotonic() + 20
        data = server.config / "data" / "jelly-leon"
        # Bij inactief schrijft WatchBewaking het event bij de statuswissel; even wachten op de commit.
        while args.verwacht == "inactief" and not degraded_events(data) and time.monotonic() < laatste:
            time.sleep(0.5)
        m["degraded_events"] = degraded_events(data)
        fase = "syncplay"
        status, _, _ = beheer.http.ruw("POST", "/SyncPlay/New", body={"GroupName": "wt1e"})
        m["syncplay_new_http"] = status
        status, _, _ = beheer.http.ruw("GET", "/SyncPlay/List")
        m["syncplay_list_http"] = status
        if args.verwacht == "inactief":
            resultaat["geslaagd"] = (m["decorator_active"] is False and m["watch_met_gast"] == "down" and m["totaal_met_gast"] == "down"
                                     and m["watch_zonder_gast"] == "degraded" and "decorator_inactive" in m["degraded_events"])
        else:
            resultaat["geslaagd"] = (m["decorator_active"] is True and m["watch_met_gast"] == "healthy"
                                     and m["watch_zonder_gast"] == "healthy" and not m["degraded_events"])
    except Exception as fout:  # noqa: BLE001 - geef uitsluitend de proefstand en het fouttype door
        resultaat.update({"fase": fase, "fouttype": type(fout).__name__})
        print(f"WT-1e: {fase} onderbroken ({type(fout).__name__}: {str(fout)[:200]})", flush=True)
    finally:
        server.ruim_op()
        shutil.rmtree(werk, ignore_errors=True)
        args.rapport.write_text(json.dumps(resultaat, indent=2) + "\n")
    print(f"WT-1e ({args.verwacht}): {json.dumps(m)} geslaagd={resultaat['geslaagd']}")
    return 0 if resultaat["geslaagd"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
