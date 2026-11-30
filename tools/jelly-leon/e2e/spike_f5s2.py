#!/usr/bin/env python3
"""Spike F5-S2 (b) en (e) (S-G2-34, ADR-0039): MVC-actionfilter op PlaybackInfo en DRM-fdinfo uit de plugin.

Eén stock-12.x-datamap met de elf items uit ``jellyfin-testvideos`` en de QSV-instellingen van stock-best wordt drie keer
gekopieerd, zodat ``encoding.xml`` overal gelijk is:

* ``stock``: zonder plugin;
* ``spike-uit``: de proefbouw SpikeF5S2 (``tools/jelly-leon/bouw_spike_f5s2.sh``), beide schakelaars uit;
* ``spike-aan``: dezelfde DLL met ``JELLYLEON_SPIKE_ACTIONFILTER=1`` en ``JELLYLEON_SPIKE_FDINFO=1``.

Spike (b): per item en per profiel ``POST /Items/{id}/PlaybackInfo``; de vaste veldenlijst van B03-061 moet op alle drie
gelijk zijn. Met de schakelaar aan zet het filter een antwoordkop met het aantal mediabronnen en schrijft het een
logregel; zonder schakelaar geen van beide (negatieve test: de server gedraagt zich als stock).

Spike (e): op ``spike-aan`` start een echte HLS-transcode met QSV op ``/dev/dri/renderD128``. De fdinfo-lezer in de
plugin (dus het serverproces als dezelfde gebruiker) logt de ``drm-``-regels van ffmpeg. Daarnaast leest ``docker exec``
als dezelfde uid dezelfde fdinfo, en als een andere uid (negatieve test: geweigerd).

Draai als uid 568 (de geheimenmap van de plugin eist dat); media alleen-lezen, alles op 127.0.0.1, ``--cap-drop ALL``.
Sim met de Meteor Lake-iGPU van de ontwikkelmachine; geen echte NAS, geen A310 of UHD 770.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import sys
import threading
import time
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import urljoin

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))
sys.path.insert(0, str(E2E))

from b03h.baseline import A5_SET, _als_web, _lees_transcodelog  # noqa: E402
from b03h.stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, StockServer, docker, profiel  # noqa: E402
from playbackinfo_proef import PLUGIN_DLL, profielen, vaste_velden  # noqa: E402

SCHAKELAARS = {"JELLYLEON_SPIKE_ACTIONFILTER": "1", "JELLYLEON_SPIKE_FDINFO": "1"}
KOP = "X-JellyLeon-Spike-ActionFilter"
KOPPELINGEN = {"/media/movies/jellyfin-testvideos": "bron/jellyfin-testvideos"}
BIBLIOTHEKEN = [("Films", "movies", ["/media/movies"])]
ITEMS = [p for p in A5_SET if p.startswith("/media/movies/jellyfin-testvideos/")]
TRANSCODE_ITEM = "/media/movies/jellyfin-testvideos/Test_Jellyfin_1080p_HEVC_8bit_10M.mp4"
# Alleen H.264 direct: het HEVC-item gaat dan als HLS-transcode naar H.264 (QSV met de stock-best-instellingen).
TRANSCODE_PROFIEL: dict[str, Any] = {
    "Name": "F5-S2 transcodeproef", "MaxStreamingBitrate": 120_000_000,
    "DirectPlayProfiles": [{"Container": "mp4", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac"}],
    "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming"}],
}
SYSTEMEN = ("stock", "spike-uit", "spike-aan")
LOG_B = "JL-SPIKE-F5S2-B"
LOG_E = "JL-SPIKE-F5S2-E"
GEHEUGEN = re.compile(r"^drm-(total|shared|resident|active|purgeable)-([\w-]+):\s+(\d+)(?:\s*([KMG]iB))?$")
EENHEID = {None: 1, "KiB": 1024, "MiB": 1024**2, "GiB": 1024**3}
# Lijst de ffmpeg-processen en per DRM-fd de fdinfo (alleen lezen; draait met docker exec in de testcontainer).
LEES_FDINFO = r"""
for p in /proc/[0-9]*; do
  [ "$(cat "$p/comm" 2>/dev/null)" = ffmpeg ] || continue
  echo "PID ${p#/proc/} UID $(stat -c %u "$p")"
  for f in "$p"/fd/*; do
    case "$(readlink "$f" 2>/dev/null)" in /dev/dri/*)
      echo "FD ${f##*/} $(readlink "$f")"
      if cat "$p/fdinfo/${f##*/}"; then echo "EINDE"; else echo "GEWEIGERD"; fi;;
    esac
  done
done
"""


def ontleed_fdinfo(regels: list[str]) -> dict[str, Any]:
    """De drm-sleutels van één fdinfo: driver, PCI-apparaat, client-ID, geheugen per regio in bytes en de engines."""
    uit: dict[str, Any] = {"driver": None, "pdev": None, "client_id": None, "geheugen": {}, "engines": []}
    for regel in (r.strip() for r in regels):
        if regel.startswith("drm-driver:"):
            uit["driver"] = regel.split(":", 1)[1].strip()
        elif regel.startswith("drm-pdev:"):
            uit["pdev"] = regel.split(":", 1)[1].strip()
        elif regel.startswith("drm-client-id:"):
            uit["client_id"] = regel.split(":", 1)[1].strip()
        elif regel.startswith("drm-engine-") and not regel.startswith("drm-engine-capacity-"):
            uit["engines"].append(regel.split(":", 1)[0].removeprefix("drm-engine-"))
        elif m := GEHEUGEN.match(regel):
            uit["geheugen"][f"{m[1]}-{m[2]}"] = int(m[3]) * EENHEID[m[4]]
    return uit


def lees_exec(uitvoer: str) -> list[dict[str, Any]]:
    """Ontleedt de uitvoer van ``LEES_FDINFO``: per ffmpeg-fd op /dev/dri de uid, de node, gelezen of geweigerd."""
    fds: list[dict[str, Any]] = []
    pid = uid = None
    huidig: dict[str, Any] | None = None
    for regel in uitvoer.splitlines():
        if regel.startswith("PID "):
            _, pid, _, uid = regel.split()
        elif regel.startswith("FD "):
            _, fd, node = regel.split(maxsplit=2)
            huidig = {"pid": pid, "proces_uid": int(uid) if uid else None, "fd": fd, "node": node, "regels": [], "gelezen": False}
            fds.append(huidig)
        elif regel in ("EINDE", "GEWEIGERD") and huidig is not None:
            huidig["gelezen"] = regel == "EINDE"
            huidig["fdinfo"] = ontleed_fdinfo(huidig.pop("regels"))
            huidig = None
        elif huidig is not None:
            huidig["regels"].append(regel)
    return fds


def plugin_fdinfo(log: str) -> list[dict[str, Any]]:
    """De regels van de fdinfo-lezer in de plugin: per gelezen fd de pid, de node en de ontlede drm-sleutels."""
    uit = []
    for m in re.finditer(LOG_E + r" fdinfo pid=(\d+) node=(\S+) (.*)", log):
        uit.append({"pid": m[1], "node": m[2], "fdinfo": ontleed_fdinfo(m[3].split(" | "))})
    return uit


def server_log(srv: StockServer) -> str:
    """De console van de server: direct bijgewerkt (de logbestanden lopen achter en herhalen dezelfde regels)."""
    log = docker("logs", srv.naam, check=False)
    return (log.stdout or "") + (log.stderr or "")


def matrix(srv: StockServer, prof: dict[str, dict[str, Any]]) -> dict[str, Any]:
    jf = srv.jf
    assert jf
    items = {i["Path"]: i for i in jf.items()}
    ontbreekt = [p for p in ITEMS if p not in items]
    if ontbreekt:
        raise RuntimeError(f"{len(ontbreekt)} corpusitems ontbreken, bijvoorbeeld {ontbreekt[0]}")
    uit: dict[str, Any] = {}
    koppen: list[dict[str, Any]] = []
    for p in ITEMS:
        it = items[p]
        rij = {}
        for naam, profiel_ in prof.items():
            body = {"DeviceProfile": profiel_, "MaxStreamingBitrate": 120000000, "EnableDirectPlay": True,
                    "EnableDirectStream": True, "EnableTranscoding": True, "AllowVideoStreamCopy": True,
                    "AllowAudioStreamCopy": True, "AutoOpenLiveStream": False, **_als_web(it)}
            status, inhoud, kop = jf.a.ruw("POST", f"/Items/{it['Id']}/PlaybackInfo", {"userId": jf.admin_id}, body)
            if status != 200:
                raise RuntimeError(f"PlaybackInfo {Path(p).name}/{naam} gaf HTTP {status}")
            pi = json.loads(inhoud)
            rij[naam] = vaste_velden(pi)
            waarde = next((v for k, v in kop.items() if k.lower() == KOP.lower()), None)
            koppen.append({"kop": waarde, "mediabronnen": len(pi.get("MediaSources") or []),
                           "velden": sorted(pi)})
        uit[Path(p).name] = rij
    return {"matrix": uit, "koppen": koppen, "items": items}


def transcode(srv: StockServer, items: dict[str, Any]) -> dict[str, Any]:
    """Start een echte HLS-transcode (QSV) en leest tijdens de transcode de fdinfo als dezelfde en als een andere uid."""
    jf = srv.jf
    assert jf
    it = items[TRANSCODE_ITEM]
    voor = {p.name for p in srv.transcodelogs()}
    pi = jf.playbackinfo(it["Id"], TRANSCODE_PROFIEL, extra=_als_web(it))
    ms = pi["MediaSources"][0]
    url = ms.get("TranscodingUrl")
    if not url:
        raise RuntimeError("geen TranscodingUrl voor het transcode-item")
    _, master, _ = jf.a.ruw("GET", url)
    variant = next(r for r in master.decode().splitlines() if r and not r.startswith("#"))
    main_url = urljoin(srv.url + url, variant)[len(srv.url):]
    _, playlist, _ = jf.a.ruw("GET", main_url)
    segment = next(r for r in playlist.decode().splitlines() if r and not r.startswith("#"))
    segment_url = urljoin(srv.url + main_url, segment)[len(srv.url):]
    segment_status: dict[str, Any] = {}

    def haal() -> None:
        status, inhoud, _ = jf.a.ruw("GET", segment_url)
        segment_status.update(status=status, bytes=len(inhoud))

    draad = threading.Thread(target=haal, daemon=True)
    draad.start()
    eigen = ""
    einde = time.time() + 90
    while time.time() < einde:
        eigen = docker("exec", "--user", f"{os.getuid()}:{os.getgid()}", srv.naam, "sh", "-c", LEES_FDINFO, check=False).stdout
        if "FD " in eigen:
            break
        time.sleep(0.5)
    # Negatief, meteen (ffmpeg loopt maar enkele seconden): dezelfde fdinfo als een andere uid lezen.
    ander_uid = os.getuid() + 1
    eerste = next((f for f in lees_exec(eigen) if f["gelezen"]), None)
    ander: dict[str, Any] = {"exit": None, "uitvoer": "geen fd om te proberen"}
    if eerste is not None:
        run = docker("exec", "--user", f"{ander_uid}:{ander_uid}", srv.naam, "cat", f"/proc/{eerste['pid']}/fdinfo/{eerste['fd']}", check=False)
        ander = {"exit": run.returncode, "uitvoer": ((run.stdout or "") + (run.stderr or ""))[:400]}
    time.sleep(3)  # de lezer in de plugin kijkt elke 2 s
    draad.join(timeout=120)
    jf.a.ruw("DELETE", "/Videos/ActiveEncodings", {"deviceId": "jl-b03016-harnas", "playSessionId": pi.get("PlaySessionId")})
    time.sleep(2)
    nieuw = [p for p in srv.transcodelogs() if p.name not in voor]
    return {"item": Path(TRANSCODE_ITEM).name, "segment": segment_status,
            "transcodelog": _lees_transcodelog(nieuw[-1]) if nieuw else None,
            "eigen_uid": os.getuid(), "eigen": lees_exec(eigen),
            "ander_uid": ander_uid, "ander": ander}


def meet(srv: StockServer, prof: dict[str, dict[str, Any]], met_transcode: bool) -> dict[str, Any]:
    assert srv.jf
    srv.jf.login(GEBRUIKER, WACHTWOORD)
    uitkomst: dict[str, Any] = {"encoding_sha256": hashlib.sha256((srv.map / "config/config/encoding.xml").read_bytes()).hexdigest()}
    gemeten = matrix(srv, prof)
    uitkomst["matrix"] = gemeten["matrix"]
    uitkomst["koppen"] = gemeten["koppen"]
    if met_transcode:
        uitkomst["transcode"] = transcode(srv, gemeten["items"])
    log = server_log(srv)
    uitkomst["log_b"] = log.count(LOG_B)
    uitkomst["log_e"] = plugin_fdinfo(log)
    uitkomst["log_e_geweigerd"] = sorted(set(re.findall(LOG_E + r" geweigerd pid=\d+ fout=(\w+)", log)))
    uitkomst["foutregels"] = sorted({r.strip()[:300] for r in log.splitlines()
                                     if re.search(r"\[(ERR|FTL)\].*(JellyLeon|Spike)", r, re.IGNORECASE)})
    return uitkomst


def _heeft_geheugen(f: dict[str, Any]) -> bool:
    return f["driver"] is not None and any(v > 0 for v in f["geheugen"].values())


def beoordeel(u: dict[str, Any]) -> tuple[list[tuple[str, bool, str]], dict[str, str]]:
    """Uitspraken (naam, geslaagd, detail) en het besluit per spike (gelukt, voorwaardelijk of mislukt)."""
    regels: list[tuple[str, bool, str]] = []
    stock = u["stock"]["matrix"]
    for naam in SYSTEMEN[1:]:
        afwijkend = [f"{i}/{p}" for i, rij in stock.items() for p, w in rij.items() if u[naam]["matrix"].get(i, {}).get(p) != w]
        regels.append((f"{naam}: PlaybackInfo-veldenlijst gelijk aan stock", not afwijkend, ", ".join(afwijkend[:5])))
    velden = {naam: {tuple(k["velden"]) for k in u[naam]["koppen"]} for naam in SYSTEMEN}
    regels.append(("bovenste velden van PlaybackInfo gelijk op alle drie", velden["stock"] == velden["spike-uit"] == velden["spike-aan"], ""))
    regels.append(("encoding.xml gelijk op alle drie", len({u[n]["encoding_sha256"] for n in SYSTEMEN}) == 1, ""))
    for naam in ("stock", "spike-uit"):
        regels.append((f"{naam}: geen spikekop en geen spikelogregel", all(k["kop"] is None for k in u[naam]["koppen"])
                       and u[naam]["log_b"] == 0 and not u[naam]["log_e"], f"logregels B {u[naam]['log_b']}"))
    aan = u["spike-aan"]
    kop_ok = all(k["kop"] == f"mediasources={k['mediabronnen']}" for k in aan["koppen"])
    regels.append(("spike-aan: elk PlaybackInfo-antwoord draagt de kop met het juiste aantal mediabronnen", kop_ok,
                   f"{sum(k['kop'] is not None for k in aan['koppen'])}/{len(aan['koppen'])}"))
    regels.append(("spike-aan: het filter logde elk PlaybackInfo-antwoord", aan["log_b"] >= len(aan["koppen"]),
                   f"{aan['log_b']} regels voor {len(aan['koppen'])} verzoeken"))
    for naam in SYSTEMEN:
        regels.append((f"{naam}: geen foutregel over de plugin of de spike", not u[naam]["foutregels"], "; ".join(u[naam]["foutregels"])[:300]))
    t = aan["transcode"]
    log = t["transcodelog"] or {}
    hw = log.get("hwaccel") in ("qsv", "vaapi") or "qsv" in str(log.get("video_encoder"))
    regels.append(("transcode: ffmpeg draaide met QSV of VAAPI", hw,
                   f"hwaccel {log.get('hwaccel')}, encoder {log.get('video_encoder')}"))
    eigen = [f for f in t["eigen"] if f["node"].startswith("/dev/dri/render")]
    zelfde = bool(eigen) and all(f["proces_uid"] == t["eigen_uid"] for f in eigen)
    regels.append(("transcode: ffmpeg draait als dezelfde uid als de server", zelfde,
                   f"uid {sorted({f['proces_uid'] for f in eigen})}, server {t['eigen_uid']}"))
    regels.append(("fdinfo: leesbaar als dezelfde uid (docker exec)", bool(eigen) and all(f["gelezen"] for f in eigen), f"{len(eigen)} fd's"))
    ander = t["ander"]
    regels.append(("negatief: een andere uid krijgt de fdinfo niet", ander["exit"] not in (None, 0) and "drm-" not in ander["uitvoer"],
                   f"exit {ander['exit']}: {ander['uitvoer'][:200]}"))
    plugin = aan["log_e"]
    regels.append(("fdinfo: de lezer in de plugin las de fdinfo van ffmpeg", bool(plugin) and not aan["log_e_geweigerd"],
                   f"{len(plugin)} regels, geweigerd {aan['log_e_geweigerd']}"))
    geheugen = [f for f in plugin if _heeft_geheugen(f["fdinfo"])]
    besluit_b = "gelukt" if all(ok for n, ok, _ in regels if not n.startswith(("transcode", "fdinfo", "negatief"))) else "mislukt"
    if not plugin or aan["log_e_geweigerd"]:
        besluit_e = "mislukt"
    elif geheugen:
        besluit_e = "gelukt"
    else:
        besluit_e = "voorwaardelijk"
    regels.append(("fdinfo: videogeheugen per proces (drm-total/resident > 0) gemeld", bool(geheugen),
                   json.dumps(geheugen[0]["fdinfo"]["geheugen"]) if geheugen else "geen geheugensleutels"))
    return regels, {"b": besluit_b, "e": besluit_e}


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="spike_f5s2")
    p.add_argument("--image", default=STOCK_IMAGE, help="stock 12.x op digest")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de proefbouw SpikeF5S2 van de plugin-DLL")
    p.add_argument("--rapport", type=Path, required=True)
    a = p.parse_args(argv)
    dll = a.plugin_map / PLUGIN_DLL
    if not dll.is_file():
        print(f"[FOUT] {dll} bestaat niet", file=sys.stderr)
        return 2
    prof = profielen()
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    basis = StockServer("f5s2-basis", image=a.image, gpu_verplicht=True, koppelingen=KOPPELINGEN)
    servers = [basis]
    uitkomst: dict[str, Any] = {}
    try:
        basis.start()
        basis.inrichten(BIBLIOTHEKEN)
        assert basis.jf
        basis.jf.zet_encoding(profiel("stock-best")["encoding"])
        basis.stop()
        for naam in SYSTEMEN:
            srv = StockServer(f"f5s2-{naam}", image=a.image, gpu_verplicht=True, koppelingen=KOPPELINGEN,
                              omgeving=SCHAKELAARS if naam == "spike-aan" else None)
            servers.append(srv)
            shutil.rmtree(srv.map, ignore_errors=True)
            (srv.map / "cache").mkdir(parents=True)
            shutil.copytree(basis.map / "config", srv.map / "config", symlinks=True)
            if naam != "stock":
                plugin = srv.map / "config/plugins/JellyLeon_0.1.0.0"
                plugin.mkdir(parents=True)
                shutil.copy2(dll, plugin / PLUGIN_DLL)
            srv.start(schoon=False)
            uitkomst[naam] = meet(srv, prof, met_transcode=naam == "spike-aan")
            srv.stop()
            print(f"[INFO] {naam} gemeten", flush=True)
    finally:
        for srv in servers:
            srv.verwijder()
    regels, besluit = beoordeel(uitkomst)
    for naam, ok, detail in regels:
        print(f"[{'OK' if ok else 'FOUT'}] {naam}" + (f" — {detail}" if detail else ""), flush=True)
    geslaagd = all(ok for _n, ok, _d in regels)
    document = {
        "schema": "jelly-leon/f5-s2-spike-b-e/1", "begin": begin, "image": a.image,
        "plugin_dll_sha256": hashlib.sha256(dll.read_bytes()).hexdigest(), "bouw": "SpikeF5S2 (tools/jelly-leon/bouw_spike_f5s2.sh)",
        "schakelaars": sorted(SCHAKELAARS), "items": len(ITEMS), "profielen": sorted(prof),
        "combinaties_per_systeem": len(ITEMS) * len(prof),
        "systemen": {n: {k: v for k, v in uitkomst[n].items() if k not in ("matrix", "koppen")} for n in SYSTEMEN},
        "koppen_spike_aan": sorted({str(k["kop"]) for k in uitkomst["spike-aan"]["koppen"]}),
        "uitspraken": [{"naam": n, "geslaagd": ok, "detail": d} for n, ok, d in regels],
        "besluit": besluit, "uitkomst": "GESLAAGD" if geslaagd else "MISLUKT",
        "validatie": "Sim-getest; Intel-iGPU-getest (ontwikkelmachine, Meteor Lake, i915); NIET GEVALIDEERD (echte NAS, A310, UHD 770)",
    }
    a.rapport.parent.mkdir(parents=True, exist_ok=True)
    a.rapport.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    goed = sum(ok for _n, ok, _d in regels)
    print(f"RESULTAAT: {document['uitkomst']} ({goed}/{len(regels)} uitspraken; besluit b={besluit['b']}, e={besluit['e']})")
    return 0 if geslaagd else 1


if __name__ == "__main__":
    raise SystemExit(main())
