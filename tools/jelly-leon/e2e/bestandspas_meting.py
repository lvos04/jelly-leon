"""B03-018 deel (b) bestandspasmeting: gelezen bytes per bestand met de drie afnemers F3, F4 en F6 (eis ≤ 1,1 × grootte).

De werker (jl_werker uit --image, met de ffmpeg en webrtcvad van die image) draait in een wegwerpcontainer zonder netwerk
als 568, met het corpus alleen-lezen op /media en een tmpfs als /cache. Per bestand vragen F3, F4 en F6 na elkaar de
taak `bestandspas` (zelfde berichtafhandeling als de socket); de eerste maakt de pas, de andere twee moeten uit de cache
komen met 0 bytes. Gelezen bytes komen uit /proc/<pid>/io (rchar) via de meter van de werker. Het rapport geeft ruw (met
het laden van ffprobe en ffmpeg) en media (ruw min de gemeten startkosten van `-version`); de eis geldt voor media,
strikt geteld en met een vaste kopruimte (--kopruimte) voor de kop die ffprobe en ffmpeg allebei lezen.
Daarbij de negatieve proeven: beschadigd bestand, bestand dat tijdens de pas verandert, uitvoerpad of cache in de
mediamap, beschadigde cache, geen achtergebleven processen, en de sha256 van het hele corpus voor en na.

Lokaal (S-G1-34; testset uit de corpusgenerator van het harnas):
    flock .lokaal/stack.lock nice -n 10 python3 tools/jelly-leon/e2e/bestandspas_meting.py --image IMAGE \\
        --corpus <testset> --werkmap <map> --rapport docs/platform-v2/test-evidence/b03-018-bestandspas-s-g1-34.json
CI: --synthetisch maakt een klein corpus met de ffmpeg van de image (lavfi; aac, ac3 5.1, flac, opus, mp3, eac3, met
ondertitels en zonder audio). Alleen testgegevens; niets van de NAS.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Any

PYTHON = "/opt/jelly-leon/python/bin/python3"
FFMPEG = "/usr/lib/jellyfin-ffmpeg/ffmpeg"
MEDIA_EXT = {".mkv", ".mp4", ".m4v", ".mov", ".ts", ".avi", ".webm", ".mp3", ".flac", ".m4a", ".ogg", ".opus", ".wav", ".mka"}
AFNEMERS = ("F3", "F4", "F6")

# Draait in de container als 568 met de python van de image.
BINNEN = r'''
import json, os, signal, statistics, sys, threading, time
from pathlib import Path
from jl_werker import bestandspas, bewaking, opdrachten

EXT = set(json.loads(sys.argv[1]))
AFNEMERS = json.loads(sys.argv[2])
PROEF = Path("/cache/jelly-leon/proef")
os.makedirs("/cache/jelly-leon", 0o700, exist_ok=True)
PROEF.mkdir(mode=0o700, exist_ok=True)
taken = bewaking.Taken()


def vraag(verzoek):
    return bewaking.antwoord(verzoek, taken)


def startkosten(tool):
    metingen = [bestandspas.draai(taken, [str(opdrachten.FFMPEG_MAP / tool), "-version"])[0]["rchar"] for _ in range(3)]
    return int(statistics.median(metingen))


def toolprocessen():
    uit = []
    for naam in os.listdir("/proc"):
        if naam.isdigit():
            try:
                opdracht = Path(f"/proc/{naam}/cmdline").read_bytes().split(b"\0")
            except OSError:
                continue
            if any(d.endswith((b"/ffmpeg", b"/ffprobe", b"meter.py")) for d in opdracht):
                uit.append(int(naam))
    return uit


start = {"ffprobe": startkosten("ffprobe"), "ffmpeg": startkosten("ffmpeg")}
rijen = []
for pad in sorted(p for p in Path("/media").rglob("*") if p.is_file() and p.suffix.lower() in EXT):
    rij = {"bestand": str(pad.relative_to("/media")), "grootte": pad.stat().st_size, "afnemers": {}}
    for afnemer in AFNEMERS:
        antwoord = vraag({"taak": "bestandspas", "bron": str(pad), "afnemer": afnemer})
        if "klaar" in antwoord:
            k = antwoord["klaar"]
            rij["afnemers"][afnemer] = {"uit_cache": k["uit_cache"], "gelezen_bytes": k["gelezen_bytes"], "duur_s": k["duur_s"]}
        else:
            rij["afnemers"][afnemer] = {"fout": antwoord.get("fout"), "reden": antwoord.get("reden")}
    rijen.append(rij)
    print(json.dumps(rij), file=sys.stderr, flush=True)

negatief = {}
# Beschadigd bestand: willekeurige bytes met een mediaextensie.
beschadigd = PROEF / "beschadigd.mkv"
beschadigd.write_bytes(os.urandom(256 * 1024))
begin = time.monotonic()
antwoord = vraag({"taak": "bestandspas", "bron": str(beschadigd), "afnemer": "F4"})
negatief["beschadigd"] = {"antwoord": {k: v for k, v in antwoord.items() if k != "sleutel"}, "duur_s": round(time.monotonic() - begin, 3),
                          "processen_na": len(toolprocessen()),
                          "invoer": (bestandspas.CACHE / f"{bestandspas.sleutel(str(beschadigd))}.json").exists()}
negatief["werker_bruikbaar_na_fout"] = vraag({"taak": "ping"}) == {"antwoord": "pong"}

# Bestand dat tijdens de pas verandert: pauzeer zodra ffmpeg loopt, wijzig de mtime, hervat.
groot = max((p for p in Path("/media").rglob("*") if p.is_file() and p.suffix.lower() in EXT), key=lambda p: p.stat().st_size)
wijzig = PROEF / ("wijzig" + groot.suffix)
wijzig.write_bytes(groot.read_bytes())
gezien = {}


def verander():
    eind = time.monotonic() + 60
    while time.monotonic() < eind:
        for pid in toolprocessen():
            try:
                opdracht = Path(f"/proc/{pid}/cmdline").read_bytes().split(b"\0")
            except OSError:
                continue
            if opdracht[0].endswith(b"/ffmpeg") and str(wijzig).encode() in opdracht:
                gezien["pauze"] = vraag({"taak": "pauzeer"})
                os.utime(wijzig, ns=(1_000_000_000, 1_000_000_000))
                gezien["hervat"] = vraag({"taak": "hervat"})
                return
        time.sleep(0.002)


draad = threading.Thread(target=verander)
draad.start()
antwoord = vraag({"taak": "bestandspas", "bron": str(wijzig), "afnemer": "F3"})
draad.join()
negatief["mtime_tijdens_pas"] = {"antwoord": {k: v for k, v in antwoord.items() if k != "sleutel"}, "tijdens_ffmpeg": gezien,
                                 "invoer": bestandspas.lees_cache(str(wijzig)) is not None}

# Uitvoerpad of cache in de mediamap.
negatief["uitvoerveld"] = vraag({"taak": "bestandspas", "bron": str(groot), "afnemer": "F4", "uitvoer": "/media/uit.json"})
try:
    bestandspas.voer_uit(taken, {"bron": str(groot), "afnemer": "F4"}, Path("/media/cache"))
    negatief["cache_in_mediamap"] = "aanvaard"
except bestandspas.PasFout as fout:
    negatief["cache_in_mediamap"] = [fout.code, fout.reden]
try:
    open("/media/.schrijfproef", "x").close()
    negatief["media_alleen_lezen"] = False
except OSError:
    negatief["media_alleen_lezen"] = True

# Beschadigde cache: opnieuw rekenen, geen fout.
invoer = bestandspas.CACHE / f"{bestandspas.sleutel(str(groot))}.json"
invoer.write_text("{")
antwoord = vraag({"taak": "bestandspas", "bron": str(groot), "afnemer": "F6"})
negatief["beschadigde_cache"] = {"klaar": "klaar" in antwoord, "uit_cache": antwoord.get("klaar", {}).get("uit_cache")}
negatief["processen_na_afloop"] = len(toolprocessen())
invoeren = list(bestandspas.CACHE.glob("*.json"))
tekst = "".join(p.read_text() for p in invoeren)
negatief["cache_zonder_pad"] = not any(r["bestand"] in tekst for r in rijen) and "/media/" not in tekst
print(json.dumps({"startkosten": start, "rijen": rijen, "negatief": negatief, "cache_invoeren": len(invoeren)}))
'''


def sha256_boom(map_: Path) -> dict[str, str]:
    uit = {}
    for pad in sorted(p for p in map_.rglob("*") if p.is_file()):
        h = hashlib.sha256()
        with pad.open("rb") as f:
            for blok in iter(lambda f=f: f.read(1 << 20), b""):
                h.update(blok)
        uit[str(pad.relative_to(map_))] = h.hexdigest()
    return uit


def synthetisch(image: str, map_: Path) -> None:
    """Klein lavfi-corpus met de ffmpeg van de image; geen materiaal van derden."""
    map_.mkdir(parents=True)
    srt = map_ / "cues.srt"
    srt.write_text("1\n00:00:01,000 --> 00:00:03,000\nPreviously on Proef\n\n2\n00:00:12,000 --> 00:00:14,000\n♪ intro ♪\n",
                   encoding="utf-8")
    video = ["-f", "lavfi", "-i", "testsrc2=s=640x360:r=25:d=20"]
    toon = ["-f", "lavfi", "-i", "sine=f=440:r=48000:d=20,volume=enable='between(t,6,9)':volume=0"]
    recepten = {
        "aac-stereo.mp4": [*video, *toon, "-c:v", "libx264", "-preset", "veryfast", "-c:a", "aac", "-ac", "2"],
        "ac3-51-met-ondertitel.mkv": [*video, *toon, "-i", "/m/cues.srt", "-map", "0", "-map", "1", "-map", "2", "-c:v", "libx264",
                                      "-preset", "veryfast", "-c:a", "ac3", "-ac", "6", "-c:s", "srt"],
        "flac-ass.mkv": [*video, *toon, "-i", "/m/cues.srt", "-map", "0", "-map", "1", "-map", "2", "-c:v", "libx264", "-preset",
                         "veryfast", "-c:a", "flac", "-c:s", "ass"],
        "opus.webm": [*video, *toon, "-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "8", "-c:a", "libopus"],
        "mp3.avi": [*video, *toon, "-c:v", "mpeg4", "-c:a", "libmp3lame"],
        "eac3.ts": [*video, *toon, "-c:v", "libx264", "-preset", "veryfast", "-c:a", "eac3"],
        "zonder-audio.mkv": [*video, "-c:v", "libx264", "-preset", "veryfast"],
    }
    for naam, args in recepten.items():
        subprocess.run(["docker", "run", "--rm", "--network", "none", "-u", f"{os.getuid()}:{os.getgid()}", "-v", f"{map_}:/m",
                        "--entrypoint", FFMPEG, image, "-v", "error", "-y", *args, "-shortest", f"/m/{naam}"], check=True, timeout=300)
    srt.unlink()


def beoordeel(uitkomst: dict[str, Any], grens: float, kopruimte: int) -> tuple[dict[str, Any], list[dict[str, Any]]]:
    """Per bestand: media = ruw min de startkosten van elke gestarte tool; herlezing = media min de grootte.

    Strikt: media ≤ grens × grootte. In orde: strikt, of een herlezing van hooguit `kopruimte` bytes (de vaste kop die
    ffprobe en de demuxer van ffmpeg allebei lezen; bij bestanden onder ~2 MiB is die meer dan 10 %). Beide tellingen
    staan in het rapport. Elke latere afnemer moet uit de cache komen met 0 bytes.
    """
    start = uitkomst["startkosten"]
    bestanden = []
    for rij in uitkomst["rijen"]:
        eerste = rij["afnemers"][AFNEMERS[0]]
        ruw = sum(a.get("gelezen_bytes", {}).get("totaal", 0) for a in rij["afnemers"].values())
        media = ruw - sum(start[t] for t in ("ffprobe", "ffmpeg") if t in eerste.get("gelezen_bytes", {}))
        later = all(rij["afnemers"][a].get("uit_cache") is True and rij["afnemers"][a].get("gelezen_bytes") == {"totaal": 0}
                    for a in AFNEMERS[1:])
        strikt = "fout" not in eerste and media <= grens * rij["grootte"]
        bestanden.append({
            **rij, "ruw_bytes": ruw, "media_bytes": media, "herlezing_bytes": media - rij["grootte"],
            "verhouding_ruw": round(ruw / rij["grootte"], 4), "verhouding_media": round(media / rij["grootte"], 4),
            "later_0_bytes": later, "strikt": strikt,
            "in_orde": later and "fout" not in eerste and (strikt or media - rij["grootte"] <= kopruimte),
        })
    goed = [b for b in bestanden if "fout" not in b["afnemers"][AFNEMERS[0]]]
    verhoudingen = sorted(b["verhouding_media"] for b in goed)
    grootte, media = sum(b["grootte"] for b in bestanden), sum(b["media_bytes"] for b in bestanden)
    return {
        "bestanden": len(bestanden), "in_orde": sum(b["in_orde"] for b in bestanden), "strikt": sum(b["strikt"] for b in bestanden),
        "alleen_met_kopruimte": [{"bestand": b["bestand"], "grootte": b["grootte"], "herlezing_bytes": b["herlezing_bytes"],
                                  "verhouding_media": b["verhouding_media"]} for b in bestanden if b["in_orde"] and not b["strikt"]],
        "met_taakfout": [b["bestand"] for b in bestanden if b not in goed],
        "verhouding_media": {"max": verhoudingen[-1], "mediaan": verhoudingen[len(verhoudingen) // 2]} if verhoudingen else None,
        "verhouding_ruw_max": max((b["verhouding_ruw"] for b in bestanden), default=None),
        "herlezing_max_bytes": max((b["herlezing_bytes"] for b in goed), default=None),
        "totaal": {"grootte": grootte, "ruw_bytes": sum(b["ruw_bytes"] for b in bestanden), "media_bytes": media,
                   "verhouding_media": round(media / grootte, 4) if grootte else None},
        "later_0_bytes": all(b["later_0_bytes"] for b in bestanden),
    }, bestanden


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0], epilog=__doc__.split("\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="image met /opt/jelly-leon/python (jl_werker, webrtcvad) en jellyfin-ffmpeg")
    bron = parser.add_mutually_exclusive_group(required=True)
    bron.add_argument("--corpus", type=Path, help="testset (bijv. f4-tqc klein uit de corpusgenerator); alleen-lezen gekoppeld")
    bron.add_argument("--synthetisch", action="store_true", help="maak een klein lavfi-corpus in de werkmap (CI)")
    parser.add_argument("--werkmap", required=True, type=Path, help="map voor het synthetische corpus (wordt na afloop gewist)")
    parser.add_argument("--rapport", required=True, type=Path, help="JSON-rapport met elk bestand en de negatieve proeven")
    parser.add_argument("--grens", type=float, default=1.1, help="maximale verhouding gelezen media-bytes / grootte (standaard 1,1)")
    parser.add_argument("--kopruimte", type=int, default=256 * 1024,
                        help="vaste herlezing van de kop die ook in orde is (standaard 256 KiB; het rapport telt ook strikt)")
    args = parser.parse_args()
    werk = Path(tempfile.mkdtemp(prefix="jl-bestandspas-", dir=args.werkmap)).resolve()
    rapport: dict[str, Any] = {"stap": "S-G1-34", "eis": "B03-018 (b) / JLT-65", "image": args.image, "grens": args.grens,
                               "kopruimte_bytes": args.kopruimte,
                               "corpus": "synthetisch" if args.synthetisch else args.corpus.name, "volledig": False,
                               "loadavg": os.getloadavg()}
    try:
        corpus = werk / "corpus" if args.synthetisch else args.corpus.resolve()
        if args.synthetisch:
            synthetisch(args.image, corpus)
        voor = sha256_boom(corpus)
        rapport["image_id"] = subprocess.run(["docker", "image", "inspect", "-f", "{{.Id}}", args.image], check=True,
                                             capture_output=True, text=True).stdout.strip()
        proc = subprocess.run(
            ["docker", "run", "--rm", "--network", "none", "-u", "568:568", "--memory", "1g", "--cpus", "2",
             "--tmpfs", "/cache:rw,nosuid,nodev,size=1g,uid=568,gid=568,mode=0700", "-v", f"{corpus}:/media:ro",
             "--entrypoint", PYTHON, args.image, "-IB", "-c", BINNEN, json.dumps(sorted(MEDIA_EXT)), json.dumps(AFNEMERS)],
            capture_output=True, text=True, timeout=3600)
        if proc.returncode != 0:
            rapport["fout"] = proc.stderr[-4000:]
            raise RuntimeError("meting in de container mislukt")
        uitkomst = json.loads(proc.stdout.strip().splitlines()[-1])
        na = sha256_boom(corpus)
        samenvatting, bestanden = beoordeel(uitkomst, args.grens, args.kopruimte)
        neg = uitkomst["negatief"]
        rapport.update({
            "startkosten_bytes": uitkomst["startkosten"], "samenvatting": samenvatting, "negatief": neg,
            "corpus_sha256": {"bestanden": len(voor), "gelijk_voor_en_na": voor == na,
                              "totaal": hashlib.sha256(json.dumps(voor, sort_keys=True).encode()).hexdigest()},
            "bestanden": bestanden, "cache_invoeren": uitkomst["cache_invoeren"],
        })
        rapport["volledig"] = bool(
            samenvatting["bestanden"] > 0 and samenvatting["in_orde"] == samenvatting["bestanden"] and samenvatting["later_0_bytes"]
            and samenvatting["totaal"]["verhouding_media"] <= args.grens
            and voor == na and len(voor) > 0
            and neg["beschadigd"]["antwoord"].get("fout") == "media_decode_failed" and neg["beschadigd"]["processen_na"] == 0
            and not neg["beschadigd"]["invoer"] and neg["werker_bruikbaar_na_fout"]
            and neg["mtime_tijdens_pas"]["antwoord"] == {"fout": "media_changed"} and not neg["mtime_tijdens_pas"]["invoer"]
            and "pauze" in neg["mtime_tijdens_pas"]["tijdens_ffmpeg"]
            and neg["uitvoerveld"] == {"fout": "validation_error"} and neg["cache_in_mediamap"] == ["validation_error", "uitvoer_in_mediamap"]
            and neg["media_alleen_lezen"] and neg["beschadigde_cache"] == {"klaar": True, "uit_cache": False}
            and neg["processen_na_afloop"] == 0 and neg["cache_zonder_pad"])
    except Exception as fout:  # noqa: BLE001 - alleen het fouttype in het rapport
        rapport["fouttype"] = type(fout).__name__
        print(f"bestandspasmeting: onderbroken ({type(fout).__name__})", file=sys.stderr, flush=True)
    finally:
        shutil.rmtree(werk, ignore_errors=True)
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps(rapport, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    s = rapport.get("samenvatting") or {}
    print(f"bestandspasmeting: {s.get('in_orde', 0)}/{s.get('bestanden', 0)} bestanden in orde ({s.get('strikt', 0)} strikt), "
          f"totaal {s.get('totaal', {}).get('verhouding_media')}, herlezing max {s.get('herlezing_max_bytes')} B, verhouding media "
          f"{s.get('verhouding_media')}, ruw max {s.get('verhouding_ruw_max')}, later 0 bytes {s.get('later_0_bytes')}, "
          f"corpus gelijk {rapport.get('corpus_sha256', {}).get('gelijk_voor_en_na')}, volledig {rapport['volledig']}")
    return 0 if rapport["volledig"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
