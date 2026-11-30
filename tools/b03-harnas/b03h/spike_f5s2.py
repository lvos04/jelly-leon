"""Spikes F5-S2 (c) en (f) op een wegwerp-stockserver (S-G2-35).

(c) Chromium krijgt via CDP ``Emulation.setEmulatedMedia`` de media-features ``dynamic-range`` en ``video-dynamic-range``.
    Het harnas vangt per stand het DeviceProfile en de beslissing van de echte jellyfin-web voor twee HDR10-testvideo's.
(f) Het stilte-orakel (AnalyserNode in de headless browser) op drie synthetische bestanden: met geluid, met een stil
    audiospoor en zonder audiospoor, in Chromium, Firefox en WebKit.

    python -m b03h spike-f5s2 --uit <rapport.json>

Alleen voor de ontwikkelmachine: stock 12.4 op vaste digest, 127.0.0.1, media alleen-lezen, synthetisch lavfi-materiaal.
"""

from __future__ import annotations

import argparse
import json
import os
import subprocess
import tempfile
from pathlib import Path
from typing import Any

from . import baseline, meetslot
from .corpus import CORPUS
from .stock import STOCK_IMAGE, WERK, StockServer, docker

SPIKE = "/media/spike"
HDR = "/media/movies/jellyfin-testvideos"
HDR_ITEMS = [f"{HDR}/Test_Jellyfin_1080p_AV1_HDR10_10M.mp4", f"{HDR}/Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4"]
# Verwachte uitkomst van het stilte-orakel per synthetisch bestand.
AUDIO = {"geluid": True, "stil": False, "zonder-audio": None}
# WebKit krijgt geen AnalyserNode (afspelen stokt dan, zie playwright/harnas.mjs): eerlijk 'niet gemeten'.
VERWACHT = {"chromium": AUDIO, "firefox": AUDIO, "webkit": {"geluid": "niet gemeten", "stil": "niet gemeten", "zonder-audio": None}}
BRONNEN = {
    "geluid": ["-f", "lavfi", "-i", "sine=f=440:r=48000:d=30"],
    "stil": ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo:d=30"],
    "zonder-audio": [],
}
STANDEN = (None, "standard", "high")


def maak_media(doel: Path) -> None:
    """Drie H.264/AAC-bestanden van 30 s met de jellyfin-ffmpeg uit de stockimage (zonder netwerk)."""
    doel.mkdir(parents=True, exist_ok=True)
    for naam, audio in BRONNEN.items():
        cmd = ["run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "-v", f"{doel}:/uit",
               "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", STOCK_IMAGE, "-v", "error", "-y",
               "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=24:d=30", *audio, "-c:v", "libx264", "-preset", "veryfast",
               "-pix_fmt", "yuv420p", *(["-c:a", "aac", "-b:a", "128k", "-shortest"] if audio else []), f"/uit/{naam}.mp4"]
        docker(*cmd)


def hdr_profiel(profiel: dict[str, Any] | None) -> dict[str, Any]:
    """De delen van het DeviceProfile die het HDR-pad bepalen: VideoRangeType-voorwaarden per codec."""
    uit: dict[str, Any] = {}
    for cp in (profiel or {}).get("CodecProfiles") or []:
        for c in cp.get("Conditions") or []:
            if c.get("Property") == "VideoRangeType":
                uit[f"{cp.get('Type')}/{cp.get('Codec')}"] = sorted(str(c.get("Value") or "").split("|"))
    return uit


def beoordeel(stilte: dict[str, dict[str, Any]], hdr: dict[str, dict[str, Any]]) -> dict[str, Any]:
    """Toetst de uitspraken van beide spikes. Een ontbrekende meting is geen geslaagde uitspraak."""
    uitspraken = []
    for browser, verwachting in VERWACHT.items():
        items = stilte.get(browser) or {}
        for naam, verwacht in verwachting.items():
            gemeten = (items.get(naam) or {}).get("audio_niet_stil", "ontbreekt")
            uitspraken.append({"spike": "f", "uitspraak": f"{browser}: {naam} geeft audio_niet_stil={verwacht}",
                               "gemeten": gemeten, "ok": gemeten is verwacht or (isinstance(verwacht, str) and gemeten == verwacht)})
    std, hoog = hdr.get("standard") or {}, hdr.get("high") or {}
    queries = all((hdr.get(s) or {}).get("media_queries") for s in ("standard", "high"))
    uitspraken.append({"spike": "c", "uitspraak": "de media-queries van de webclient zijn per stand vastgelegd",
                       "gemeten": queries, "ok": queries})
    emulatie = (hoog.get("media_dynamic_range") or {}).get("dynamic-range") == "high"
    leest = any("dynamic-range" in q for s in hdr.values() for q in s.get("media_queries") or [])
    hdr_bij_standard = sorted(n for n, b in (std.get("besluiten") or {}).items() if b == "DirectPlay")
    if not queries:
        conclusie = "niet gemeten"
    elif not leest:
        conclusie = "client leest dynamic-range niet uit"
    elif not emulatie:
        conclusie = "niet gemeten: CDP zet dynamic-range niet"
    elif hdr_bij_standard:
        conclusie = "client leest dynamic-range, maar kiest bij standard toch het HDR-pad"
    else:
        conclusie = "client kiest bij standard niet het HDR-pad"
    uitspraken.append({"spike": "c", "uitspraak": "bij standard kiest de client niet het HDR-pad, of het rapport zegt dat "
                       "de client dynamic-range niet uitleest", "gemeten": conclusie,
                       "ok": conclusie in ("client leest dynamic-range niet uit", "client kiest bij standard niet het HDR-pad")})
    return {"uitspraken": uitspraken, "conclusie_c": conclusie, "cdp_emulatie_dynamic_range_werkt": emulatie,
            "client_vraagt_dynamic_range": leest, "hdr_directplay_bij_standard": hdr_bij_standard,
            "geslaagd": sum(u["ok"] for u in uitspraken), "totaal": len(uitspraken)}


def meet(sessie: baseline.Sessie) -> tuple[dict[str, Any], dict[str, Any]]:
    stilte: dict[str, dict[str, Any]] = {}
    for browser in baseline.BROWSERS:
        d = sessie.web(browser, [f"{SPIKE}/{n}.mp4" for n in AUDIO], "speel", orakelMs=10000)
        stilte[browser] = {"versie": d["versie"], **{i["naam"]: {k: i.get(k) for k in (
            "audio_niet_stil", "audio_piek_dbfs", "audio", "heeft_audio", "audio_gedecodeerd", "orakel_ok", "besluit", "fout",
            "besluit_gemeten", "hls", "statisch", "eerste_frame_ms", "laatste")}
            for i in d["items"]}}
        baseline.log(f"stilte {browser}: " + ", ".join(f"{n}={v['audio_niet_stil']}" for n, v in stilte[browser].items()
                                                      if n != "versie"))
    hdr: dict[str, dict[str, Any]] = {}
    for stand in STANDEN:
        extra = {"dynamicRange": stand} if stand else {}
        d = sessie.web("chromium", HDR_ITEMS, "profiel", orakelMs=4000, **extra)
        hdr[stand or "zonder-emulatie"] = {
            "versie": d["versie"], "media_dynamic_range": d.get("media_dynamic_range"),
            "hdr_profiel": hdr_profiel(d.get("deviceProfile")),
            "besluiten": {i["naam"]: i.get("besluit") for i in d["items"]},
            "media_queries": sorted({q for i in d["items"] for q in i.get("media_queries") or []}),
            "redenen": {i["naam"]: i.get("redenen") for i in d["items"]}}
        baseline.log(f"hdr {stand}: {hdr[stand or 'zonder-emulatie']['media_dynamic_range']} "
                     f"{hdr[stand or 'zonder-emulatie']['besluiten']}")
    return stilte, hdr


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h spike-f5s2")
    p.add_argument("--uit", type=Path, required=True)
    a = p.parse_args(argv)
    d: dict[str, Any] = {"schema": "b03-065/spike-f5s2-c-f/1", "begin": meetslot.nu(), "stock_image": STOCK_IMAGE,
                         "loadavg": [round(x, 2) for x in meetslot.loadavg()], "stilte_drempel_dbfs": -60,
                         "min_voortgang_s": 1}
    WERK.mkdir(parents=True, exist_ok=True)
    code = 1
    with tempfile.TemporaryDirectory(dir=WERK) as tmp:
        werk = Path(tmp)
        try:
            maak_media(werk / "media")
            koppelingen = {SPIKE: str(werk / "media"), HDR: str(CORPUS / "bron" / "jellyfin-testvideos")}
            with StockServer("spike-f5s2", werk=werk, koppelingen=koppelingen) as server:
                server.start()
                # Zelfde indeling als de baseline: de testvideomap is een submap van de filmbibliotheek.
                server.inrichten([("Spike", "movies", [SPIKE]), ("Films", "movies", ["/media/movies"])])
                sessie = baseline.Sessie(server)
                ontbreekt = [p for p in [f"{SPIKE}/{n}.mp4" for n in AUDIO] + HDR_ITEMS if p not in sessie.items]
                if ontbreekt:
                    raise ValueError(f"items ontbreken in de testbibliotheek: {ontbreekt}")
                d["serverversie"] = server.info["Version"]
                d["stilte"], d["hdr"] = meet(sessie)
            d.update(beoordeel(d["stilte"], d["hdr"]))
            d["status"] = "Sim-getest" if d["geslaagd"] == d["totaal"] else "Afwijking in de spike"
            code = 0 if d["geslaagd"] == d["totaal"] else 1
        except (ValueError, OSError, RuntimeError, subprocess.SubprocessError) as exc:
            d["status"] = "Meetproef afgebroken"
            d["reden"] = str(exc)[:300] if isinstance(exc, ValueError) else f"{type(exc).__name__} tijdens de lokale spike"
    d["eind"] = meetslot.nu()
    a.uit.parent.mkdir(parents=True, exist_ok=True)
    a.uit.write_text(json.dumps(d, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(d["status"], d.get("geslaagd"), "/", d.get("totaal"))
    return code
