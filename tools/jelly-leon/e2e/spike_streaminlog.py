#!/usr/bin/env python3
"""Spike streamroutes zonder inlog (S-G3-09, B03-010, ADR-0042): raakt een MVC-filter uit de plugin de anonieme routes?

Drie wegwerpservers krijgen elk een eigen datamap met dezelfde kleine, hier gemaakte bibliotheek (een film met een
ingebedde en een externe ondertitel, en een muziekbestand):

* ``stock``: stock 12.x zonder plugin (referentie);
* ``uit``: ``--image`` met de proefbouw SpikeStreamInlog (``tools/jelly-leon/bouw_spike_streaminlog.sh``), schakelaar uit;
* ``aan``: dezelfde DLL met ``JELLYLEON_SPIKE_STREAMINLOG=1``.

Per server gaan dezelfde verzoeken naar de zes doelacties (statische video- en audiostream, met en zonder container in
het pad, HEAD, en de ondertitelroute met en zonder ticks) en naar drie controleroutes, elk in zes aanmeldvormen. De spike
slaagt als ``uit`` gelijk is aan ``stock`` (negatief: de schakelaar uit verandert niets), als ``aan`` zonder geldige
aanmelding 401 geeft op elke doelroute en met geldige aanmelding hetzelfde antwoord als stock, als de controleroutes op
``aan`` gelijk blijven aan stock, en als geen server een foutregel over de plugin logt.

Alleen stdlib en Docker; containers op 127.0.0.1 met ``--cap-drop ALL``, media alleen-lezen. Sim-getest op de
ontwikkelmachine; geen echte NAS en geen echte clients (die meet ``b03h clientmatrix --logproxy``).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))

from b03h.jfapi import CLIENT, Http  # noqa: E402
from b03h.stock import STOCK_IMAGE, WERK, StockServer, docker  # noqa: E402

PLUGIN_DLL = "Jellyfin.Plugin.JellyLeon.dll"
SCHAKELAAR = "JELLYLEON_SPIKE_STREAMINLOG"
LOGREGEL = "JL-SPIKE-STREAMINLOG geweigerd"
GEBUNDELD = "/usr/share/jelly-leon/plugins/JellyLeon_0.1.0.0/" + PLUGIN_DLL  # plaats in de jelly-leon-image
SYSTEMEN = ("stock", "uit", "aan")
BIBLIOTHEKEN = [("Films", "movies", ["/media/proef/films"]), ("Muziek", "music", ["/media/proef/muziek"])]
FOUTREGEL = re.compile(r"\[(ERR|FTL)\].*(JellyLeon|StreamInlog)", re.IGNORECASE)
BEREIK = {"Range": "bytes=0-65535"}

# (naam, methode, pad, query, extra koppen); {vid}, {ms}, {ext}, {emb} en {aud} worden per server ingevuld.
DOELROUTES: list[tuple[str, str, str, dict[str, str], dict[str, str]]] = [
    ("video_stream", "GET", "/Videos/{vid}/stream", {"static": "true"}, BEREIK),
    ("video_stream_head", "HEAD", "/Videos/{vid}/stream", {"static": "true"}, {}),
    ("video_stream_container", "GET", "/Videos/{vid}/stream.mkv", {"static": "true"}, BEREIK),
    ("audio_stream", "GET", "/Audio/{aud}/stream", {"static": "true"}, BEREIK),
    ("audio_stream_container", "GET", "/Audio/{aud}/stream.mp3", {"static": "true"}, {}),
    ("ondertitel_extern", "GET", "/Videos/{vid}/{ms}/Subtitles/{ext}/Stream.srt", {}, {}),
    ("ondertitel_ingebed", "GET", "/Videos/{vid}/{ms}/Subtitles/{emb}/Stream.vtt", {}, {}),
    ("ondertitel_ticks", "GET", "/Videos/{vid}/{ms}/Subtitles/{ext}/0/Stream.vtt", {}, {}),
]
CONTROLEROUTES: list[tuple[str, str, str, dict[str, str], dict[str, str]]] = [
    ("afbeelding", "GET", "/Items/{vid}/Images/Primary", {}, {}),
    ("publiek", "GET", "/System/Info/Public", {}, {}),
    ("gebruiker_me", "GET", "/Users/Me", {}, {}),
]
GELDIG = ("kop", "apikey")
ONGELDIG = ("anoniem", "kop_zonder_token", "ongeldig_token", "api_key_legacy", "x_emby_token_legacy")
VORMEN = GELDIG + ONGELDIG


def aanmelding(vorm: str, token: str) -> tuple[dict[str, str], dict[str, str]]:
    """Koppen en query voor één aanmeldvorm. ``api_key`` (kleine letters) en ``X-Emby-Token`` zijn legacy en staan in 12.4 uit (UG-GEM-1)."""
    return {
        "anoniem": ({}, {}),
        "kop": ({"Authorization": CLIENT + f', Token="{token}"'}, {}),
        "apikey": ({}, {"ApiKey": token}),
        "kop_zonder_token": ({"Authorization": CLIENT}, {}),
        "ongeldig_token": ({"Authorization": CLIENT + ', Token="' + "0" * 32 + '"'}, {}),
        "api_key_legacy": ({}, {"api_key": token}),
        "x_emby_token_legacy": ({"X-Emby-Token": token}, {}),
    }[vorm]


def maak_media(doel: Path, image: str) -> None:
    """Kleine bibliotheek met jellyfin-ffmpeg uit de image: film met ingebedde en externe ondertitel, en een mp3."""
    shutil.rmtree(doel, ignore_errors=True)
    (doel / "films/Proeffilm (2026)").mkdir(parents=True)
    (doel / "muziek").mkdir(parents=True)
    srt = "1\n00:00:00,500 --> 00:00:03,000\nProefregel een\n\n2\n00:00:03,500 --> 00:00:05,500\nProefregel twee\n"
    (doel / "films/Proeffilm (2026)/ingebed.srt").write_text(srt, encoding="utf-8")
    (doel / "films/Proeffilm (2026)/Proeffilm (2026).nl.srt").write_text(srt.replace("Proef", "Extern"), encoding="utf-8")

    def ffmpeg(*args: str) -> None:
        naam = f"jl-spike-streaminlog-ffmpeg-{os.getpid()}"
        try:
            subprocess.run(["docker", "run", "--rm", "--name", naam, "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}",
                            "-v", f"{doel}:{doel}", "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", image,
                            "-nostdin", "-v", "error", "-y", *args], check=True, timeout=300)
        except subprocess.TimeoutExpired:
            docker("rm", "-f", naam, check=False)  # gemeten: een vastgelopen ffmpeg bleef anders als container staan
            raise

    film = doel / "films/Proeffilm (2026)"
    ffmpeg("-f", "lavfi", "-i", "testsrc2=s=640x360:r=24:d=6", "-f", "lavfi", "-i", "sine=f=440:r=48000:d=6",
           "-i", str(film / "ingebed.srt"), "-map", "0", "-map", "1", "-map", "2", "-c:v", "libx264", "-preset", "veryfast",
           "-pix_fmt", "yuv420p", "-c:a", "aac", "-c:s", "srt", "-metadata:s:s:0", "language=eng", "-t", "6",
           str(film / "Proeffilm (2026).mkv"))
    (film / "ingebed.srt").unlink()
    ffmpeg("-f", "lavfi", "-i", "sine=f=330:r=44100:d=6", "-c:a", "libmp3lame", "-b:a", "128k",
           "-metadata", "title=Proeftoon", str(doel / "muziek/proeftoon.mp3"))


def ids(srv: StockServer) -> dict[str, str]:
    """De item-ID's en ondertitelindexen; gelijk op elke server omdat Jellyfin ze uit het pad afleidt."""
    jf = srv.jf
    assert jf
    film = next(i for i in jf.items() if i["Path"].endswith(".mkv"))
    muziek = jf.items({"includeItemTypes": "Audio"})
    if not muziek:
        raise RuntimeError("geen muziekitem gescand")
    subs = [s for s in film["MediaStreams"] if s["Type"] == "Subtitle"]
    ext = next(s["Index"] for s in subs if s.get("IsExternal"))
    emb = next(s["Index"] for s in subs if not s.get("IsExternal"))
    return {"vid": film["Id"], "ms": film["MediaSources"][0]["Id"], "ext": str(ext), "emb": str(emb), "aud": muziek[0]["Id"]}


def vraag(url: str, route: tuple[str, str, str, dict[str, str], dict[str, str]], vorm: str, token: str,
          sleutels: dict[str, str]) -> dict[str, Any]:
    naam, methode, pad, query, extra = route
    koppen, sleutelquery = aanmelding(vorm, token)
    status, body, kop = Http(url).ruw(methode, pad.format(**sleutels), {**query, **sleutelquery} or None,
                                      headers={**extra, **koppen})
    return {"route": naam, "vorm": vorm, "status": status, "lengte": len(body),
            "sha256": hashlib.sha256(body).hexdigest() if 200 <= status < 300 else None,
            "www_authenticate": next((v for k, v in kop.items() if k.lower() == "www-authenticate"), None)}


def meet(srv: StockServer) -> dict[str, Any]:
    jf = srv.jf
    assert jf
    sleutels = ids(srv)
    plugins = jf.a.doe("GET", "/Plugins")
    leon = [{"naam": p.get("Name"), "status": p.get("Status")} for p in plugins if "leon" in (p.get("Name") or "").lower()]
    antwoorden = [vraag(srv.url, r, v, jf.token, sleutels) for r in DOELROUTES + CONTROLEROUTES for v in VORMEN]
    log = docker("logs", srv.naam, check=False)
    tekst = (log.stdout or "") + (log.stderr or "")
    return {"ids": sleutels, "plugin": leon, "antwoorden": antwoorden, "logregels": tekst.count(LOGREGEL),
            "foutregels": sorted({r.strip()[:300] for r in tekst.splitlines() if FOUTREGEL.search(r)})}


def _tabel(u: dict[str, Any]) -> dict[tuple[str, str], dict[str, Any]]:
    return {(a["route"], a["vorm"]): a for a in u["antwoorden"]}


def beoordeel(u: dict[str, dict[str, Any]]) -> list[tuple[str, bool, str]]:
    """Uitspraken (naam, in orde, detail) over de drie systemen."""
    regels: list[tuple[str, bool, str]] = []
    stock, uit, aan = (_tabel(u[n]) for n in SYSTEMEN)
    doel = [r[0] for r in DOELROUTES]
    controle = [r[0] for r in CONTROLEROUTES]
    regels.append(("ID's gelijk op alle drie", u["stock"]["ids"] == u["uit"]["ids"] == u["aan"]["ids"], ""))
    regels.append(("plugin geladen op uit en aan, niet op stock",
                   not u["stock"]["plugin"] and all(any(p["status"] == "Active" for p in u[n]["plugin"]) for n in ("uit", "aan")),
                   f"uit {u['uit']['plugin']}, aan {u['aan']['plugin']}"))
    afwijkend = [f"{r}/{v}" for (r, v), a in stock.items()
                 if (uit[(r, v)]["status"], uit[(r, v)]["sha256"] if r in doel else None) != (a["status"], a["sha256"] if r in doel else None)]
    regels.append(("negatief: schakelaar uit geeft dezelfde status (en bytes op doelroutes) als stock", not afwijkend, ", ".join(afwijkend[:6])))
    open_stock = [f"{r}/{v}" for r in doel for v in ONGELDIG if stock[(r, v)]["status"] == 401]
    regels.append(("stock: doelroutes antwoorden zonder geldige aanmelding (uitgangssituatie, ADR-0009)",
                   not open_stock, ", ".join(open_stock[:6])))
    geen_401 = [f"{r}/{v}={aan[(r, v)]['status']}" for r in doel for v in ONGELDIG if aan[(r, v)]["status"] != 401]
    regels.append(("aan: zonder geldige aanmelding 401 op elke doelroute en elke vorm", not geen_401, ", ".join(geen_401[:6])))
    anders = [f"{r}/{v}" for r in doel for v in GELDIG
              if (aan[(r, v)]["status"], aan[(r, v)]["sha256"]) != (stock[(r, v)]["status"], stock[(r, v)]["sha256"])]
    regels.append(("aan: met geldige aanmelding (kop of ApiKey) gelijk aan stock", not anders, ", ".join(anders[:6])))
    geen_2xx = [f"{r}/{v}={stock[(r, v)]['status']}" for r in doel for v in GELDIG if not 200 <= stock[(r, v)]["status"] < 300]
    regels.append(("stock: elke doelroute levert met geldige aanmelding 2xx (de proef raakt echte inhoud)", not geen_2xx, ", ".join(geen_2xx)))
    ctrl = [f"{r}/{v}" for r in controle for v in VORMEN if aan[(r, v)]["status"] != stock[(r, v)]["status"]]
    regels.append(("aan: controleroutes (afbeelding, publiek, /Users/Me) gelijk aan stock", not ctrl, ", ".join(ctrl[:6])))
    verwacht = len(doel) * len(ONGELDIG)
    regels.append(("aan: het filter logde elke weigering", u["aan"]["logregels"] == verwacht,
                   f"{u['aan']['logregels']} regels, verwacht {verwacht}"))
    regels.append(("stock en uit: geen filterlogregel", u["stock"]["logregels"] == 0 and u["uit"]["logregels"] == 0, ""))
    for naam in SYSTEMEN:
        fouten = u[naam]["foutregels"]
        regels.append((f"{naam}: geen foutregel over de plugin of het filter", not fouten, "; ".join(fouten)[:300]))
    return regels


def plugin_koppeling(image: str, dll: Path, srv: StockServer) -> None:
    """Stock: de DLL in de pluginmap van de datamap. Jelly Leon-image: alleen-lezen over de meegeleverde DLL heen."""
    if image == STOCK_IMAGE:
        doel = srv.map / "config/plugins/JellyLeon_0.1.0.0"
        doel.mkdir(parents=True, exist_ok=True)
        shutil.copy2(dll, doel / PLUGIN_DLL)
    else:
        srv.koppelingen[GEBUNDELD] = str(dll.resolve())  # absoluut pad: de corpusmap ervoor valt weg


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="spike_streaminlog")
    p.add_argument("--image", default=STOCK_IMAGE, help="server voor uit en aan: stock 12.x op digest of de jelly-leon-image")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de proefbouw SpikeStreamInlog van de plugin-DLL")
    p.add_argument("--rapport", type=Path, required=True)
    a = p.parse_args(argv)
    dll = a.plugin_map / PLUGIN_DLL
    if not dll.is_file():
        print(f"[FOUT] {dll} bestaat niet", file=sys.stderr)
        return 2
    os.umask(0o022)  # de jelly-leon-image weigert een datamap die voor groep of anderen beschrijfbaar is
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    media = WERK / "streaminlog-media"
    maak_media(media, STOCK_IMAGE)
    uitkomst: dict[str, Any] = {}
    images: dict[str, str] = {}
    for naam in SYSTEMEN:
        image = STOCK_IMAGE if naam == "stock" else a.image
        srv = StockServer(f"streaminlog-{naam}", image=image, gpu=False, corpus=media,
                          koppelingen={"/media/proef/films": "films", "/media/proef/muziek": "muziek"},
                          omgeving={SCHAKELAAR: "1"} if naam == "aan" else None)
        try:
            if naam != "stock":
                shutil.rmtree(srv.map, ignore_errors=True)
                plugin_koppeling(image, dll, srv)
            srv.start(schoon=naam == "stock")
            images[naam] = srv.digest()
            srv.inrichten(BIBLIOTHEKEN)
            uitkomst[naam] = meet(srv)
            print(f"[INFO] {naam} gemeten", flush=True)
        finally:
            srv.verwijder()
    shutil.rmtree(media, ignore_errors=True)
    regels = beoordeel(uitkomst)
    for naam, ok, detail in regels:
        print(f"[{'OK' if ok else 'FOUT'}] {naam}" + (f" — {detail}" if detail else ""), flush=True)
    in_orde = all(ok for _n, ok, _d in regels)
    document = {
        "schema": "jelly-leon/s-g3-09-spike-streaminlog/1", "begin": begin, "eind": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "image": a.image, "stock_image": STOCK_IMAGE, "image_ids": images,
        "plugin_dll_sha256": hashlib.sha256(dll.read_bytes()).hexdigest(),
        "bouw": "SpikeStreamInlog (tools/jelly-leon/bouw_spike_streaminlog.sh)", "schakelaar": SCHAKELAAR,
        "doelroutes": [{"naam": r[0], "methode": r[1], "pad": r[2]} for r in DOELROUTES],
        "controleroutes": [{"naam": r[0], "methode": r[1], "pad": r[2]} for r in CONTROLEROUTES],
        "vormen": {"geldig": list(GELDIG), "ongeldig": list(ONGELDIG)},
        "systemen": {n: {"plugin": u["plugin"], "logregels": u["logregels"], "foutregels": u["foutregels"],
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
