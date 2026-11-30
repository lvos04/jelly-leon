"""GPU-meting voor de hardwareversnelling-assistent (S-G2-32, B03-062; BOUWPLAN B03 F5.3.4).

Eén stap = `streams` gelijktijdige ffmpeg-processen op één render-node, elk hooguit `MAX_S` seconden, met een
synthetische bron (testsrc2, 30 beelden in een lus, dus vrijwel geen CPU voor de bron) en uitvoer naar `-f null -`.
Geen bestand, geen mediabestand, geen shell. De plugin kiest de node en de werkklasse; de werker kent alleen deze vaste
vormen. De snelheid komt uit `-progress pipe:1` (stdout), de CPU-tijd uit `/proc/<pid>/stat` vlak voor het einde.

Decode-alleen-klassen meet deze stap niet (er is geen bestand om te decoderen zonder mediabestand te kiezen); die
klassen houden in de plugin het label "ongemeten".
"""

import os
import re
import subprocess
import threading
import time
from pathlib import Path

from . import opdrachten

MAX_S = 10.0  # wandkloktijd per stap; daarna stopt de werker de processen
MEDIA_S = 6  # mediatijd per stream: bij 1,2x realtime hooguit 5 s
MAX_STREAMS = 6
NODE = re.compile(r"/dev/dri/renderD(12[89]|1[3-9][0-9]|2[0-5][0-9])")
MATEN = {"1080": (1920, 1080), "2160": (3840, 2160)}
CODECS = {"h264": "h264_qsv", "hevc": "hevc_qsv", "av1": "av1_qsv"}
HDR = "format=p010le,setparams=color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc"
# De WorkClass-namen van BOUWPLAN F5.5.2 (zonder decode) plus de low-power-proef lp_<h264|hevc> (1080p)
WERKKLASSEN = frozenset(
    [f"enc_{c}_{m}" for c in CODECS for m in MATEN]
    + [f"tm_{t}_{m}" for t in ("vpp", "ocl") for m in MATEN]
    + ["lp_h264", "lp_hevc"]
)


def bouw_meting(node: str, werkklasse: str) -> list[str]:
    """De vaste ffmpeg-opdracht voor één stream van een werkklasse op een node."""
    if not NODE.fullmatch(node) or werkklasse not in WERKKLASSEN:
        raise ValueError("opdracht of uitvoer geweigerd")
    soort, *rest = werkklasse.split("_")
    maat = rest[1] if soort != "lp" else "1080"
    breed, hoog = MATEN[maat]
    hdr = soort == "tm"
    bron = f"testsrc2=size={breed}x{hoog}:rate=30,{HDR if hdr else 'format=nv12'},loop=loop=-1:size=30"
    apparaten = ["-init_hw_device", f"vaapi=va:{node}", "-init_hw_device", "qsv=qs@va"]
    if hdr and rest[0] == "ocl":
        apparaten += ["-init_hw_device", "opencl=ocl@va", "-filter_hw_device", "ocl"]
        filters = ("hwupload,tonemap_opencl=format=nv12:primaries=bt709:transfer=bt709:matrix=bt709:tonemap=bt2390,"
                   "hwmap=derive_device=qsv:reverse=1:extra_hw_frames=64")
    else:
        apparaten += ["-filter_hw_device", "qs"]
        filters = "hwupload=extra_hw_frames=64" + (",vpp_qsv=tonemap=1:format=nv12" if hdr else "")
    codec = CODECS[rest[0]] if soort in ("enc", "lp") else CODECS["h264"]
    return [str(opdrachten.FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "error",
            *apparaten, "-f", "lavfi", "-i", bron, "-t", str(MEDIA_S), "-vf", filters, "-c:v", codec,
            *(["-low_power", "1"] if soort == "lp" else ["-preset", "veryfast"]), "-progress", "pipe:1", "-f", "null", "-"]


def lees_voortgang(regels: list[str]) -> dict[str, str]:
    """Het laatste volledige blok van `-progress` (sleutel=waarde, afgesloten met progress=...)."""
    blok: dict[str, str] = {}
    laatste: dict[str, str] = {}
    for regel in regels:
        sleutel, _, waarde = regel.strip().partition("=")
        if not sleutel:
            continue
        blok[sleutel] = waarde.strip()
        if sleutel == "progress":
            laatste, blok = blok, {}
    return laatste


def snelheid(blok: dict[str, str]) -> float | None:
    waarde = blok.get("speed", "").rstrip("x").strip()
    try:
        return float(waarde) if waarde not in ("", "N/A") else None
    except ValueError:
        return None


def cpu_s(pid: int) -> float | None:
    try:
        tekst = Path(f"/proc/{pid}/stat").read_text()
    except OSError:
        return None
    velden = tekst[tekst.rindex(")") + 2:].split()
    return (int(velden[11]) + int(velden[12])) / os.sysconf("SC_CLK_TCK")


def voer_uit(taken, verzoek: dict) -> dict:
    """Start `streams` processen tegelijk; geeft per stream snelheid, fps en CPU, en of ze allemaal ≥ 1,2× haalden."""
    node, werkklasse, streams = verzoek["node"], verzoek["werkklasse"], verzoek["streams"]
    if type(streams) is not int or not 1 <= streams <= MAX_STREAMS:
        raise ValueError("opdracht of uitvoer geweigerd")
    opdracht = bouw_meting(node, werkklasse)
    start = time.monotonic()
    processen: list[subprocess.Popen] = []
    klok = threading.Timer(MAX_S, lambda: [taken.stop(p) for p in list(processen)])
    try:
        for _ in range(streams):
            processen.append(taken.start(opdracht, stderr=subprocess.DEVNULL))
        klok.start()
        uitkomst = []
        for proces in processen:
            regels, cpu = [], None
            for ruw in proces.stdout:
                regel = ruw.decode("ascii", "replace")
                regels.append(regel)
                if regel.startswith("progress="):
                    cpu = cpu_s(proces.pid) or cpu
            blok = lees_voortgang(regels)
            code = proces.wait()
            frames = blok.get("frame", "")
            duur = max(time.monotonic() - start, 0.001)
            uitkomst.append({"exitcode": code, "speed": snelheid(blok),
                             "fps": round(int(frames) / duur, 2) if frames.isdigit() else None,
                             "cpu_s": None if cpu is None else round(cpu, 3)})
    finally:
        klok.cancel()
        for proces in processen:
            proces.stdout.close()
            taken.einde(proces)
    gehaald = all(s["exitcode"] == 0 and (s["speed"] or 0) >= 1.2 for s in uitkomst)
    return {"node": node, "werkklasse": werkklasse, "streams": uitkomst, "gehaald": gehaald,
            "duur_s": round(time.monotonic() - start, 3)}
