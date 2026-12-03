#!/usr/bin/env python3
"""Streaminlogfilter (S-G3-10, B03-010, ADR-0042): de integratieproef van het definitieve filter in de gewone plugin.

Zelfde opzet als de spike (``spike_streaminlog.py``, waarvan de bibliotheek, de routes, de aanmeldvormen en de
uitspraken hergebruikt worden), maar met de gewone plugin en de schakelaar ``JELLYLEON_STREAMINLOG=1``:

* ``stock``: stock 12.x zonder plugin (referentie);
* ``uit``: ``--image`` met de plugin, schakelaar niet gezet (negatief: gelijk aan stock);
* ``aan``: dezelfde image met ``JELLYLEON_STREAMINLOG=1``.

Bovenop de spike-uitspraken, per server dezelfde extra verzoeken op de acht doelverzoeken:

* (a) een ingetrokken token (afgemeld met ``POST /Sessions/Logout``) en een verwijderde API-sleutel (``DELETE /Auth/Keys``):
  op ``aan`` 401, op stock levert de route (bewijs dat het token echt gecontroleerd wordt);
* een account dat na het aanmelden is uitgezet: op ``aan`` geweigerd (401/403) door het standaardbeleid van de server;
* (b) een geldig token van een gebruiker zonder bibliotheekrechten: op ``aan`` dezelfde status als op stock (het filter
  voegt geen itemrechten toe en neemt er geen weg, ADR-0042 besluit 3); de stockuitkomst staat in het rapport.

Alleen stdlib en Docker; Sim-getest op de ontwikkelmachine, geen echte NAS en geen echte clients.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

E2E = Path(__file__).resolve().parent
sys.path.insert(0, str(E2E))

import spike_streaminlog as spike  # noqa: E402
from spike_streaminlog import CLIENT, STOCK_IMAGE, WERK, Http, StockServer  # noqa: E402

SCHAKELAAR = "JELLYLEON_STREAMINLOG"
spike.LOGREGEL = "JL-STREAMINLOG geweigerd"
WACHTWOORD = "proef-wachtwoord-1"


def _kop(token: str) -> dict[str, str]:
    return {"Authorization": CLIENT + f', Token="{token}"'}


def _doel(url: str, koppen: dict[str, str], query: dict[str, str], sleutels: dict[str, str]) -> dict[str, int]:
    uit = {}
    for naam, methode, pad, q, extra in spike.DOELROUTES:
        status, _b, _k = Http(url).ruw(methode, pad.format(**sleutels), {**q, **query} or None, headers={**extra, **koppen})
        uit[naam] = status
    return uit


def _aanmelden(url: str, naam: str) -> str:
    auth = Http(url, {"Authorization": CLIENT}).doe("POST", "/Users/AuthenticateByName", body={"Username": naam, "Pw": WACHTWOORD})
    return auth["AccessToken"]


def extra(srv: StockServer, sleutels: dict[str, str]) -> dict[str, dict[str, int]]:
    """De extra gevallen (a) en (b) en het uitgezette account; per geval de status per doelverzoek."""
    jf = srv.jf
    assert jf
    uit: dict[str, dict[str, int]] = {}
    jf.gebruiker("ingetrokken", WACHTWOORD)
    token = _aanmelden(srv.url, "ingetrokken")
    Http(srv.url, _kop(token)).ruw("POST", "/Sessions/Logout")
    uit["ingetrokken_token_kop"] = _doel(srv.url, _kop(token), {}, sleutels)
    uit["ingetrokken_token_apikey"] = _doel(srv.url, {}, {"ApiKey": token}, sleutels)

    jf.a.ruw("POST", "/Auth/Keys", {"app": "streaminlog-proef"})
    sleutel = next(k["AccessToken"] for k in jf.a.doe("GET", "/Auth/Keys")["Items"] if k.get("AppName") == "streaminlog-proef")
    jf.a.ruw("DELETE", f"/Auth/Keys/{sleutel}")
    uit["verwijderde_sleutel"] = _doel(srv.url, {}, {"ApiKey": sleutel}, sleutels)

    uid = jf.gebruiker("uitgezet", WACHTWOORD)
    token = _aanmelden(srv.url, "uitgezet")
    beleid = jf.a.doe("GET", f"/Users/{uid}")["Policy"]
    jf.a.doe("POST", f"/Users/{uid}/Policy", body={**beleid, "IsDisabled": True})
    uit["uitgezet_account"] = _doel(srv.url, _kop(token), {}, sleutels)

    uid = jf.gebruiker("zonderrechten", WACHTWOORD, {"EnableAllFolders": False, "EnabledFolders": []})
    token = _aanmelden(srv.url, "zonderrechten")
    uit["zonder_bibliotheekrechten"] = _doel(srv.url, _kop(token), {}, sleutels)
    # Hoe upstream itemrechten elders afdwingt: het item zelf opvragen als deze gebruiker.
    status, _b, _k = Http(srv.url, _kop(token)).ruw("GET", f"/Items/{sleutels['vid']}", {"userId": uid})
    uit["zonder_bibliotheekrechten_item"] = {"items_id": status}
    return uit


def beoordeel_extra(u: dict[str, dict[str, Any]]) -> list[tuple[str, bool, str]]:
    stock, aan = u["stock"]["extra"], u["aan"]["extra"]
    regels: list[tuple[str, bool, str]] = []
    for geval in ("ingetrokken_token_kop", "ingetrokken_token_apikey", "verwijderde_sleutel"):
        fout = [f"{r}={s}" for r, s in aan[geval].items() if s != 401]
        regels.append((f"(a) aan: {geval} geeft 401 op elke doelroute", not fout, ", ".join(fout)))
        open_ = [f"{r}={s}" for r, s in stock[geval].items() if not 200 <= s < 300]
        regels.append((f"(a) stock: {geval} levert de route (uitgangssituatie)", not open_, ", ".join(open_)))
    fout = [f"{r}={s}" for r, s in aan["uitgezet_account"].items() if s not in (401, 403)]
    regels.append(("aan: een uitgezet account wordt op elke doelroute geweigerd (401/403)", not fout, ", ".join(fout)))
    anders = [f"{r}: stock {stock['zonder_bibliotheekrechten'][r]}, aan {s}" for r, s in aan["zonder_bibliotheekrechten"].items()
              if s != stock["zonder_bibliotheekrechten"][r]]
    regels.append(("(b) aan: gebruiker zonder bibliotheekrechten krijgt dezelfde status als op stock", not anders,
                   "; ".join(anders) or "stock: " + json.dumps(stock["zonder_bibliotheekrechten"], sort_keys=True)))
    return regels


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="streaminlog_proef")
    p.add_argument("--image", default=STOCK_IMAGE, help="server voor uit en aan: de jelly-leon-image (plugin meegeleverd) of stock 12.x")
    p.add_argument("--plugin-map", type=Path, help="map met de gewone Release-bouw van de plugin-DLL (verplicht bij stock)")
    p.add_argument("--rapport", type=Path, required=True)
    a = p.parse_args(argv)
    dll = a.plugin_map / spike.PLUGIN_DLL if a.plugin_map else None
    if (a.image == STOCK_IMAGE and dll is None) or (dll is not None and not dll.is_file()):
        print("[FOUT] --plugin-map met de plugin-DLL is nodig (en moet bestaan) bij een stock-image", file=sys.stderr)
        return 2
    os.umask(0o022)
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    media = WERK / "streaminlog-proef-media"
    spike.maak_media(media, STOCK_IMAGE)
    uitkomst: dict[str, Any] = {}
    images: dict[str, str] = {}
    for naam in spike.SYSTEMEN:
        image = STOCK_IMAGE if naam == "stock" else a.image
        srv = StockServer(f"streaminlog-proef-{naam}", image=image, gpu=False, corpus=media,
                          koppelingen={"/media/proef/films": "films", "/media/proef/muziek": "muziek"},
                          omgeving={SCHAKELAAR: "1"} if naam == "aan" else None)
        try:
            if naam != "stock":
                shutil.rmtree(srv.map, ignore_errors=True)
                if dll is not None:
                    spike.plugin_koppeling(image, dll, srv)
            srv.start(schoon=naam == "stock")
            images[naam] = srv.digest()
            srv.inrichten(spike.BIBLIOTHEKEN)
            uitkomst[naam] = spike.meet(srv)
            uitkomst[naam]["extra"] = extra(srv, uitkomst[naam]["ids"])
            print(f"[INFO] {naam} gemeten", flush=True)
        finally:
            srv.verwijder()
    shutil.rmtree(media, ignore_errors=True)
    regels = spike.beoordeel(uitkomst) + beoordeel_extra(uitkomst)
    for naam, ok, detail in regels:
        print(f"[{'OK' if ok else 'FOUT'}] {naam}" + (f" — {detail}" if detail else ""), flush=True)
    in_orde = all(ok for _n, ok, _d in regels)
    document = {
        "schema": "jelly-leon/s-g3-10-streaminlog-proef/1", "begin": begin, "eind": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "image": a.image, "stock_image": STOCK_IMAGE, "image_ids": images,
        "plugin_dll_sha256": hashlib.sha256(dll.read_bytes()).hexdigest() if dll else None,
        "bouw": "gewone Release-bouw van de plugin", "schakelaar": SCHAKELAAR,
        "doelroutes": [{"naam": r[0], "methode": r[1], "pad": r[2]} for r in spike.DOELROUTES],
        "controleroutes": [{"naam": r[0], "methode": r[1], "pad": r[2]} for r in spike.CONTROLEROUTES],
        "vormen": {"geldig": list(spike.GELDIG), "ongeldig": list(spike.ONGELDIG)},
        "systemen": {n: {"plugin": u["plugin"], "logregels": u["logregels"], "foutregels": u["foutregels"], "extra": u["extra"],
                         "antwoorden": [{k: v for k, v in x.items() if k != "sha256"} | {"sha256": (x["sha256"] or "")[:16] or None}
                                        for x in u["antwoorden"]]} for n, u in uitkomst.items()},
        "uitspraken": [{"naam": n, "in_orde": ok, "detail": d} for n, ok, d in regels],
        "uitkomst": "IN ORDE" if in_orde else "MISLUKT",
        "validatie": "Sim-getest (wegwerpcontainers op de ontwikkelmachine); NIET GEVALIDEERD (echte NAS, echte clients)",
    }
    a.rapport.parent.mkdir(parents=True, exist_ok=True)
    a.rapport.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {document['uitkomst']} ({sum(ok for _n, ok, _d in regels)}/{len(regels)} uitspraken)")
    return 0 if in_orde else 1


if __name__ == "__main__":
    raise SystemExit(main())
