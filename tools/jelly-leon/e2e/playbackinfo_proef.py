#!/usr/bin/env python3
"""PlaybackInfo-integratietest van module Devices (B03-061, S-G2-30 bouwpunt 5).

Eén stock-12.x-datamap met de 25 items van analyse 5 (b03h ``A5_SET``) wordt drie keer gekopieerd:

* ``stock``: stock zonder plugin;
* ``plugin-aan``: dezelfde image met de los gebouwde plugin-DLL, alleen module Devices aan;
* ``plugin-uit``: idem, alle modules uit.

Op elke kopie eerst één afgespeelde sessie (start, voortgang, stop; de listener van Devices ziet die), daarna per item
en per profiel ``POST /Items/{id}/PlaybackInfo`` met de velden die jellyfin-web meestuurt. Vergeleken wordt de vaste
veldenlijst uit de acceptatie van B03-061: SupportsDirectPlay, SupportsDirectStream, SupportsTranscoding,
TranscodingSubProtocol, TranscodingContainer, de parameters van TranscodingUrl zonder PlaySessionId, tokens en DeviceId,
en de DeliveryMethod per ondertitelstroom. ``encoding.xml`` moet op alle kopieën bytegelijk zijn (anders telt de
vergelijking niet). Profielen: de drie gevangen jellyfin-web-profielen (S-P40-50) en het TV_PROFILE van de
MediaGuard-afspeeltest. Het Android TV-profiel is niet gevangen en staat als niet gedraaid in het rapport.

Draai als uid 568 (de geheimenmap van de plugin eist dat), media alleen-lezen, alles op 127.0.0.1. Sim; geen echte
clients. Exitcode 0 = alle combinaties gelijk en de module was aantoonbaar actief.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import sys
import time
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import parse_qsl, urlsplit

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))

from b03h.baseline import A5_SET, _als_web  # noqa: E402
from b03h.diffrun import stel_modules_in  # noqa: E402
from b03h.jfapi import CLIENT, Http  # noqa: E402
from b03h.stock import GEBRUIKER, STOCK_IMAGE, WACHTWOORD, StockServer  # noqa: E402

PLUGIN_DLL = "Jellyfin.Plugin.JellyLeon.dll"
PROFIELMAP = REPO / "docs/platform-v2/test-evidence/b03-016-baseline-voormeting-12.4"
# Kopie van TV_PROFILE uit media-guard-ultimate apps/core/mediaguard/mediaserver/clients.py (de MediaGuard-afspeeltest).
MEDIAGUARD_TV_PROFILE: dict[str, Any] = {
    "Name": "MediaGuard afspeeltest",
    "MaxStreamingBitrate": 120_000_000,
    "DirectPlayProfiles": [{"Container": "mkv,mp4", "Type": "Video", "VideoCodec": "h264,hevc,av1",
                            "AudioCodec": "aac,ac3,eac3,mp3,opus,flac,truehd,dts"}],
    "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming"}],
    "SubtitleProfiles": [{"Format": "srt", "Method": "External"}, {"Format": "ass", "Method": "Embed"},
                         {"Format": "pgssub", "Method": "Embed"}],
}
VELDEN = ("SupportsDirectPlay", "SupportsDirectStream", "SupportsTranscoding", "TranscodingSubProtocol", "TranscodingContainer")
# Per verzoek of per aanmelding anders, geen beslissing.
VLUCHTIGE_PARAMS = {"playsessionid", "deviceid", "api_key", "apikey"}
SYSTEMEN = ("stock", "plugin-aan", "plugin-uit")


def profielen() -> dict[str, dict[str, Any]]:
    uit = {b: json.loads((PROFIELMAP / f"deviceprofile-{b}.json").read_text(encoding="utf-8"))
           for b in ("chromium", "firefox", "webkit")}
    uit["mediaguard-tv"] = MEDIAGUARD_TV_PROFILE
    return uit


def vaste_velden(pi: dict[str, Any]) -> list[dict[str, Any]]:
    """De vergeleken velden per mediabron; de URL als gesorteerde parameterlijst zonder vluchtige parameters."""
    bronnen = []
    for ms in pi.get("MediaSources") or []:
        rij: dict[str, Any] = {v: ms.get(v) for v in VELDEN}
        url = ms.get("TranscodingUrl")
        if url:
            delen = urlsplit(url)
            params = sorted((k, w) for k, w in parse_qsl(delen.query, keep_blank_values=True) if k.lower() not in VLUCHTIGE_PARAMS)
            rij["TranscodingUrl"] = {"pad": delen.path, "params": params}
        else:
            rij["TranscodingUrl"] = None
        rij["ondertitels"] = [[s.get("Index"), s.get("DeliveryMethod")] for s in ms.get("MediaStreams") or []
                              if s.get("Type") == "Subtitle"]
        bronnen.append(rij)
    return bronnen


def sessie(jf_url: str, token: str, item_id: str) -> None:
    """Eén afgespeelde sessie, zodat de listener van Devices iets waarneemt vóór de PlaybackInfo-matrix."""
    s = Http(jf_url, {"Authorization": CLIENT + f', Token="{token}"'})
    body = {"ItemId": item_id, "PositionTicks": 0, "PlaySessionId": "b03061-pi", "PlayMethod": "DirectPlay", "CanSeek": True}
    s.doe("POST", "/Sessions/Playing", body=body)
    s.doe("POST", "/Sessions/Playing/Progress", body={**body, "PositionTicks": 50_000_000})
    s.doe("POST", "/Sessions/Playing/Stopped", body={**body, "PositionTicks": 50_000_000})
    time.sleep(2)


def meet(srv: StockServer, plugin: Path | None, aan: set[str] | None, prof: dict[str, dict[str, Any]]) -> dict[str, Any]:
    jf = srv.jf
    assert jf
    jf.login(GEBRUIKER, WACHTWOORD)
    uitkomst: dict[str, Any] = {"encoding_sha256": hashlib.sha256((srv.map / "config/config/encoding.xml").read_bytes()).hexdigest()}
    if plugin is not None:
        uitkomst["actieve_modules"] = stel_modules_in(jf.a, aan)
    items = {i["Path"]: i for i in jf.items()}
    ontbreekt = [p for p in A5_SET if p not in items]
    if ontbreekt:
        raise RuntimeError(f"{len(ontbreekt)} corpusitems ontbreken, bijvoorbeeld {ontbreekt[0]}")
    sessie(srv.url, jf.token, items[A5_SET[0]]["Id"])
    if aan:
        status, inhoud, _ = jf.a.ruw("GET", "/media/v1/playback/stats", {"group_by": "client"})
        groepen = json.loads(inhoud)["groups"] if status == 200 else []
        uitkomst["waargenomen_starts"] = sum(g.get("starts", 0) for g in groepen)
    matrix: dict[str, dict[str, Any]] = {}
    for p in A5_SET:
        it = items[p]
        matrix[Path(p).name] = {naam: vaste_velden(jf.playbackinfo(it["Id"], profiel, extra=_als_web(it)))
                                for naam, profiel in prof.items()}
    uitkomst["matrix"] = matrix
    return uitkomst


def vergelijk(stock: dict[str, Any], ander: dict[str, Any]) -> list[str]:
    return [f"{item}/{profiel}" for item, rij in stock.items() for profiel, waarde in rij.items()
            if ander.get(item, {}).get(profiel) != waarde]


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="playbackinfo_proef")
    p.add_argument("--image", default=STOCK_IMAGE, help="stock 12.x op digest")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde plugin-DLL")
    p.add_argument("--rapport", type=Path, required=True)
    a = p.parse_args(argv)
    dll = a.plugin_map / PLUGIN_DLL
    if not dll.is_file():
        print(f"[FOUT] {dll} bestaat niet", file=sys.stderr)
        return 2
    prof = profielen()
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    basis = StockServer("pi-basis", image=a.image, gpu=False)
    servers = [basis]
    uitkomst: dict[str, Any] = {}
    try:
        basis.start()
        basis.inrichten()
        basis.stop()
        for naam in SYSTEMEN:
            srv = StockServer(f"pi-{naam}", image=a.image, gpu=False)
            servers.append(srv)
            shutil.rmtree(srv.map, ignore_errors=True)
            (srv.map / "cache").mkdir(parents=True)
            shutil.copytree(basis.map / "config", srv.map / "config", symlinks=True)
            plugin = None
            if naam != "stock":
                plugin = srv.map / "config/plugins/JellyLeon_0.1.0.0"
                plugin.mkdir(parents=True)
                shutil.copy2(dll, plugin / PLUGIN_DLL)
            srv.start(schoon=False)
            uitkomst[naam] = meet(srv, plugin, {"devices"} if naam == "plugin-aan" else set(), prof)
            srv.stop()
            print(f"[INFO] {naam} gemeten", flush=True)
    finally:
        for srv in servers:
            srv.verwijder()
    stock = uitkomst["stock"]["matrix"]
    afwijkend = {naam: vergelijk(stock, uitkomst[naam]["matrix"]) for naam in SYSTEMEN[1:]}
    encoding_gelijk = len({uitkomst[n]["encoding_sha256"] for n in SYSTEMEN}) == 1
    actief = uitkomst["plugin-aan"].get("actieve_modules") == ["devices"] and uitkomst["plugin-aan"].get("waargenomen_starts", 0) >= 1
    combinaties = len(A5_SET) * len(prof)
    geslaagd = encoding_gelijk and actief and not any(afwijkend.values())
    document = {
        "schema": "jelly-leon/b03-061-playbackinfo/1", "begin": begin, "image": a.image,
        "plugin_dll_sha256": hashlib.sha256(dll.read_bytes()).hexdigest(),
        "items": len(A5_SET), "profielen": sorted(prof), "combinaties_per_systeem": combinaties,
        "niet_gedraaid": ["Android TV-profiel: niet gevangen (vraagt de emulatorbaan); NIET GEDRAAID"],
        "vaste_velden": [*VELDEN, "TranscodingUrl (zonder PlaySessionId, DeviceId, api_key)", "ondertitels: DeliveryMethod"],
        "encoding_xml_gelijk": encoding_gelijk, "module_actief": actief,
        "systemen": {n: {k: v for k, v in uitkomst[n].items() if k != "matrix"} for n in SYSTEMEN},
        "afwijkend_tegen_stock": afwijkend,
        # Laat zien dat de matrix echte beslissingen bevat (niet alles gelijk leeg).
        "stock_beslissingen": {pr: {"direct_play": sum(1 for r in stock.values() if r[pr] and r[pr][0]["SupportsDirectPlay"]),
                                    "met_transcodeurl": sum(1 for r in stock.values() if r[pr] and r[pr][0]["TranscodingUrl"])}
                               for pr in sorted(prof)},
        "uitkomst": "GESLAAGD" if geslaagd else "MISLUKT",
        "validatie": "Sim-getest (lokale wegwerpcontainers op kopieën van één datamap)",
    }
    a.rapport.parent.mkdir(parents=True, exist_ok=True)
    a.rapport.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {document['uitkomst']} ({combinaties} combinaties per systeem; afwijkend "
          f"{ {n: len(v) for n, v in afwijkend.items()} }; encoding.xml gelijk {encoding_gelijk}; module actief {actief})")
    return 0 if geslaagd else 1


if __name__ == "__main__":
    raise SystemExit(main())
