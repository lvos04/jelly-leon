#!/usr/bin/env python3
"""Spike F5-S2 (a) (S-G4-01, ADR-0049): lanewrapper ``jl-ffmpeg-lane`` als NativeAOT-programma met ``execv``.

Delen (elk met een vast verwacht aantal, V-005: minder metingen = fout):

Sinds S-G4-02 staat de wrapper in ``plugins/JellyLeon/lane`` en leest hij geen ``JL_LANE_FFMPEG``/``JL_LANE_SOCKET`` meer
(vaste paden): de delen die doel en socket omleiden meten alleen de proefversie van S-G4-01 (commit e286d43eff). De
argumentlogica en de golden file worden sindsdien getoetst door ``plugins/JellyLeon/lane/tests`` (README daar).

* ``golden``: de gevallen uit ``lane_golden.json`` door de wrapper; het doel is een printer die zijn argumenten
  met NUL gescheiden teruggeeft, zodat byte-gelijkheid toetsbaar is. Een socketsimulator geeft het antwoord.
* ``negatief``: socket afwezig, socket die zwijgt (time-out 150 ms), misvormd antwoord: steeds de ongewijzigde regel.
* ``starttijd``: 200 starts per variant, afwisselend: ffmpeg rechtstreeks, wrapper zonder nodepad (snelle doorgang) en
  wrapper met nodepad en socketantwoord. Gate: mediaan extra ≤ 50 ms.
* ``proces``: zoals upstream (Process.Start met stdin, ``q`` of Kill()): PID = ffmpeg, geen wees, signaalstand gelijk.
* ``server``: stock Jellyfin 12.4 (vaste digest) met ``JELLYFIN_FFMPEG`` naar de wrapper; echte QSV-transcodes op de
  rendernode; PID-ouder, geen wrapperproces, ``job_key`` = stam van het uitvoerpad, stop via de API zonder wees; de
  echte ffmpeg-regels uit de server gaan daarna als extra golden gevallen door de wrapper.

Draai achter ``flock <WERKMAP>/.lokaal/stack.lock nice -n 10`` (tijdmeting en serverproef). Alleen 127.0.0.1, eigen uid,
media alleen-lezen. Sim met de Intel-iGPU van de ontwikkelmachine; geen echte NAS, geen A310 of UHD 770.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import socket
import statistics
import subprocess
import sys
import tempfile
import threading
import time
import uuid
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import urljoin

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))

GOLDEN = REPO / "plugins" / "JellyLeon" / "lane" / "tests" / "golden" / "lane_golden.json"
STARTS = 200
GATE_MS = 50.0
TIMEOUT_MS = 150
ANTWOORD_NODE = "/dev/dri/renderD129"
ECHTE_FFMPEG_IN_IMAGE = "/usr/lib/jellyfin-ffmpeg/ffmpeg"
# (item, QsvDevice): stock-best laat QsvDevice leeg (dan maakt 12.4 "vaapi=va:,vendor_id=…", zonder nodepad); de
# GPU-assistent (B03-062) zet QsvDevice expliciet, en alleen dan staat er een nodepad in de regel.
TRANSCODES = (("Test_Jellyfin_1080p_HEVC_8bit_10M.mp4", ""), ("Test_Jellyfin_1080p_HEVC_8bit_10M.mp4", "/dev/dri/renderD128"),
              ("Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4", "/dev/dri/renderD128"))
TRANSCODE_PROFIEL: dict[str, Any] = {
    "Name": "F5-S2 (a) laneproef", "MaxStreamingBitrate": 120_000_000,
    "DirectPlayProfiles": [{"Container": "mp4", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac"}],
    "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming"}],
}
PRINTER = "#!/bin/sh\nprintf '%s\\0' \"$@\"\n"


# --------------------------------------------------------------------------------------------- zuivere hulpjes
def naar_bytes(arg: str) -> bytes:
    """Golden-argument naar ruwe bytes (ongeldige UTF-8 staat als surrogaat \\udcXX)."""
    return arg.encode("utf-8", "surrogateescape")


def ontleed_printer(uitvoer: bytes) -> list[bytes]:
    return uitvoer.split(b"\0")[:-1] if uitvoer else []


def mediaan_extra(basis: list[float], variant: list[float]) -> float:
    return statistics.median(variant) - statistics.median(basis)


def stam(pad: str) -> str:
    naam = pad.rsplit("/", 1)[-1]
    return naam.rsplit(".", 1)[0] if "." in naam[1:] else naam


def signaalstand(status: str) -> dict[str, str]:
    """SigIgn/SigBlk/SigCgt uit /proc/<pid>/status."""
    return {k: v.strip() for k, v in (r.split(":", 1) for r in status.splitlines() if ":" in r)
            if k in ("SigIgn", "SigBlk", "SigCgt")}


def is_rendernode(pad: str) -> bool:
    """Alleen /dev/dri/renderD plus 1 tot 4 cijfers is een nodepad (S-G4-02: card0 en andere paden niet)."""
    return re.fullmatch(r"/dev/dri/renderD[0-9]{1,4}", pad) is not None


def herschrijf_verwacht(argv: list[str], node: str) -> list[str]:
    """Onafhankelijke verwachting: alleen een rendernode in vaapi=/drm= en na -hwaccel_device vervangen.

    De waarde na -hwaccel_device en -init_hw_device is altijd een waarde, nooit een nieuwe vlag (S-G4-02)."""
    uit = list(argv)
    i = 0
    while i < len(uit) - 1:
        vlag, w = uit[i], uit[i + 1]
        if vlag == "-hwaccel_device":
            if is_rendernode(w):
                uit[i + 1] = node
            i += 1
        elif vlag == "-init_hw_device":
            if w.split("=", 1)[0] in ("vaapi", "drm") and ":" in w and "@" not in w.split(":", 1)[0]:
                kop, rest = w.split(":", 1)
                oud = rest.split(",", 1)[0]
                if is_rendernode(oud):
                    uit[i + 1] = kop + ":" + node + rest[len(oud):]
            i += 1
        i += 1
    return uit


# --------------------------------------------------------------------------------------------- socketsimulator
class Lanesim:
    """Unix-socket met één JSON-regel per verzoek. Modus: antwoord | stil | misvormd."""

    def __init__(self, pad: Path, modus: str = "antwoord", node: str | None = ANTWOORD_NODE) -> None:
        self.pad, self.modus, self.node = pad, modus, node
        self.verzoeken: list[dict[str, Any]] = []
        self._stop = threading.Event()
        pad.unlink(missing_ok=True)
        self.s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        self.s.bind(str(pad))
        pad.chmod(0o777)  # de server in de container draait als dezelfde uid; de map zelf is alleen voor deze run
        self.s.listen(64)
        self.s.settimeout(0.2)
        self.draad = threading.Thread(target=self._loop, daemon=True)
        self.draad.start()

    def _loop(self) -> None:
        open_: list[socket.socket] = []
        while not self._stop.is_set():
            try:
                c, _ = self.s.accept()
            except TimeoutError:
                continue
            except OSError:
                return
            c.settimeout(2)
            try:
                regel = b""
                while not regel.endswith(b"\n"):
                    deel = c.recv(4096)
                    if not deel:
                        break
                    regel += deel
                self.verzoeken.append(json.loads(regel))
                if self.modus == "stil":
                    open_.append(c)  # niet sluiten: de wrapper moet op zijn eigen time-out stoppen
                    continue
                antwoord = (b"{niet-json\n" if self.modus == "misvormd" else json.dumps(
                    {"v": 2, "node": self.node, "lane_id": "spike", "decision_id": str(uuid.uuid4())}).encode() + b"\n")
                c.sendall(antwoord)
            except (OSError, ValueError):
                pass
            if self.modus != "stil":
                c.close()
        for c in open_:
            c.close()

    def sluit(self) -> None:
        self._stop.set()
        self.draad.join(timeout=2)  # eerst de draad stoppen: anders kan hij een hergebruikt fd-nummer van een nieuwe sim accepteren
        self.s.close()
        self.pad.unlink(missing_ok=True)


# --------------------------------------------------------------------------------------------- delen
def draai(wrapper: Path, doel: str, sock: Path, argv: list[bytes], **kw: Any) -> subprocess.CompletedProcess[bytes]:
    env = {"PATH": "/usr/bin:/bin", "JL_LANE_FFMPEG": doel, "JL_LANE_SOCKET": str(sock)}
    return subprocess.run([str(wrapper), *argv], env=env, capture_output=True, timeout=20, check=False, **kw)


def golden(wrapper: Path, werk: Path, gevallen: list[dict[str, Any]]) -> list[dict[str, Any]]:
    printer = werk / "printer.sh"
    uit = []
    for g in gevallen:
        sim = Lanesim(werk / "golden.sock", node=g["antwoord"])
        try:
            r = draai(wrapper, str(printer), sim.pad, [naar_bytes(a) for a in g["argv"]])
        finally:
            sim.sluit()
        kreeg = ontleed_printer(r.stdout)
        verwacht = [naar_bytes(a) for a in g["verwacht"]]
        uit.append({"naam": g["naam"], "klasse": g["klasse"], "exit": r.returncode, "gelijk": kreeg == verwacht,
                    "socket_gevraagd": bool(sim.verzoeken), "socket_verwacht": g["socket_verwacht"],
                    "verzoek": sim.verzoeken[0] if sim.verzoeken else None,
                    "verschil": None if kreeg == verwacht else [a.decode("utf-8", "replace") for a in kreeg][:60]})
    return uit


def negatief(wrapper: Path, werk: Path, gevallen: list[dict[str, Any]]) -> list[dict[str, Any]]:
    printer = str(werk / "printer.sh")
    g = next(x for x in gevallen if x["naam"] == "vaapi-intel-ihd")
    argv = [naar_bytes(a) for a in g["argv"]]
    uit = []
    for naam, modus in (("socket-afwezig", None), ("socket-zwijgt", "stil"), ("antwoord-misvormd", "misvormd")):
        sim = Lanesim(werk / "neg.sock", modus=modus) if modus else None
        pad = werk / "neg.sock" if sim else werk / "bestaat-niet.sock"
        begin = time.perf_counter()
        try:
            r = draai(wrapper, printer, pad, argv)
            duur = (time.perf_counter() - begin) * 1000
        finally:
            if sim:
                sim.sluit()
        uit.append({"naam": naam, "exit": r.returncode, "ongewijzigd": ontleed_printer(r.stdout) == argv,
                    "duur_ms": round(duur, 1), "verzoeken": len(sim.verzoeken) if sim else 0})
    return uit


def starttijd(wrapper: Path, ffmpeg: str, werk: Path) -> dict[str, Any]:
    """200 starts per variant, afwisselend; ffmpeg stopt bij -version vóór het openen van een apparaat."""
    met_node = [b"-hide_banner", b"-version", b"-init_hw_device", b"vaapi=va:/dev/dri/renderD128", b"-i", b"x",
                b"/cache/transcodes/abc.m3u8"]
    zonder = [b"-hide_banner", b"-version"]
    sim = Lanesim(werk / "tijd.sock", node="/dev/dri/renderD128")
    env = {"PATH": "/usr/bin:/bin", "JL_LANE_FFMPEG": ffmpeg, "JL_LANE_SOCKET": str(sim.pad)}
    varianten = {"rechtstreeks": [ffmpeg, *zonder], "rechtstreeks_met_node": [ffmpeg, *met_node],
                 "wrapper_doorgang": [str(wrapper), *zonder], "wrapper_socket": [str(wrapper), *met_node]}
    tijden: dict[str, list[float]] = {k: [] for k in varianten}
    fouten = 0
    try:
        for _ in range(STARTS):
            for naam, cmd in varianten.items():
                begin = time.perf_counter()
                r = subprocess.run(cmd, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
                tijden[naam].append((time.perf_counter() - begin) * 1000)
                fouten += r.returncode != 0
    finally:
        sim.sluit()
    return {
        "n": {k: len(v) for k, v in tijden.items()}, "fouten": fouten, "socketverzoeken": len(sim.verzoeken),
        "mediaan_ms": {k: round(statistics.median(v), 2) for k, v in tijden.items()},
        "p95_ms": {k: round(sorted(v)[int(len(v) * 0.95) - 1], 2) for k, v in tijden.items()},
        "extra_doorgang_ms": round(mediaan_extra(tijden["rechtstreeks"], tijden["wrapper_doorgang"]), 2),
        "extra_socket_ms": round(mediaan_extra(tijden["rechtstreeks_met_node"], tijden["wrapper_socket"]), 2),
        "loadavg": os.getloadavg(),
    }


def _proces(pid: int) -> dict[str, Any]:
    p = Path(f"/proc/{pid}")
    fd = {n: os.readlink(p / "fd" / n) for n in os.listdir(p / "fd")}
    return {"exe": os.readlink(p / "exe"), "status": (p / "status").read_text(),
            "fd": sorted(f"{n}={d.split(':[')[0]}" for n, d in fd.items())}


def _wezen(merk: str) -> list[int]:
    uit = []
    for p in Path("/proc").iterdir():
        if p.name.isdigit():
            try:
                if merk.encode() in (p / "cmdline").read_bytes():
                    uit.append(int(p.name))
            except OSError:
                continue
    return uit


def proces(wrapper: Path, ffmpeg: str, werk: Path) -> list[dict[str, Any]]:
    """Zoals TranscodeManager: start met stdin-pijp, stop met "q" (upstream) of Kill(); vergelijk met rechtstreeks."""
    sim = Lanesim(werk / "proc.sock", node="/dev/dri/renderD128")
    env = {"PATH": "/usr/bin:/bin", "JL_LANE_FFMPEG": ffmpeg, "JL_LANE_SOCKET": str(sim.pad)}
    uit = []
    try:
        for start in ("rechtstreeks", "wrapper"):
            for stop in ("q", "kill"):
                merk = f"jl-lane-{uuid.uuid4().hex}"
                argv = ["-hide_banner", "-nostats", "-re", "-f", "lavfi", "-i", "testsrc=size=320x240:rate=25",
                        "-init_hw_device", "drm=dr:/dev/dri/renderD128", "-t", "60", "-f", "null", f"/dev/null/{merk}.m3u8"]
                cmd = [ffmpeg if start == "rechtstreeks" else str(wrapper), *argv]
                p = subprocess.Popen(cmd, env=env, stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
                info: dict[str, Any] = {}
                for _ in range(100):  # wacht tot execv gedaan is (exe = echte ffmpeg)
                    try:
                        info = _proces(p.pid)
                    except OSError:
                        break
                    if os.path.realpath(info["exe"]) == os.path.realpath(ffmpeg):
                        break
                    time.sleep(0.02)
                time.sleep(0.5)
                try:  # stand na het opstarten van ffmpeg (handlers en apparaat geopend), niet op het moment van execv
                    info = _proces(p.pid)
                except OSError:
                    pass
                draaiend = _wezen(merk)
                if stop == "q":
                    assert p.stdin
                    p.stdin.write(b"q\n")
                    p.stdin.flush()
                else:
                    p.kill()
                try:
                    code = p.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    p.kill()
                    code = p.wait()
                time.sleep(0.3)
                uit.append({"start": start, "stop": stop, "popen_pid": p.pid,
                            "exe_is_ffmpeg": os.path.realpath(info.get("exe", "")) == os.path.realpath(ffmpeg),
                            "processen_met_merk": draaiend, "exit": code, "wezen_na_stop": _wezen(merk),
                            "signalen": signaalstand(info.get("status", "")), "fd": info.get("fd", [])})
    finally:
        sim.sluit()
    return uit


# --------------------------------------------------------------------------------------------- serverproef
DOCKER_PS = r"""for p in /proc/[0-9]*; do e=$(readlink $p/exe 2>/dev/null) || continue
pp=$(awk '/^PPid:/{print $2}' $p/status); si=$(awk '/^SigIgn:/{print $2}' $p/status); sb=$(awk '/^SigBlk:/{print $2}' $p/status)
printf 'P %s %s %s %s %s\n' "${p#/proc/}" "$pp" "$e" "$si" "$sb"; done"""


def ps(naam: str) -> list[dict[str, Any]]:
    from b03h.stock import docker
    uit = []
    for r in docker("exec", naam, "sh", "-c", DOCKER_PS, check=False).stdout.splitlines():
        d = r.split()
        if len(d) == 6 and d[0] == "P":
            uit.append({"pid": int(d[1]), "ppid": int(d[2]), "exe": d[3], "sigign": d[4], "sigblk": d[5]})
    return uit


def cmdline(naam: str, pid: int) -> list[str]:
    r = subprocess.run(["docker", "exec", naam, "cat", f"/proc/{pid}/cmdline"], capture_output=True, check=False)
    return [a.decode("utf-8", "surrogateescape") for a in r.stdout.split(b"\0")[:-1]] if r.returncode == 0 else []


def transcode_en_stop(srv: Any, item: dict[str, Any]) -> dict[str, Any]:
    from b03h.baseline import _als_web
    jf = srv.jf
    pi = jf.playbackinfo(item["Id"], TRANSCODE_PROFIEL, extra=_als_web(item))
    url = pi["MediaSources"][0].get("TranscodingUrl")
    if not url:
        raise RuntimeError(f"geen TranscodingUrl voor {item['Path']}")
    _, master, _ = jf.a.ruw("GET", url)
    variant = next(r for r in master.decode().splitlines() if r and not r.startswith("#"))
    main_url = urljoin(srv.url + url, variant)[len(srv.url):]
    _, playlist, _ = jf.a.ruw("GET", main_url)
    segment = next(r for r in playlist.decode().splitlines() if r and not r.startswith("#"))
    status, inhoud, _ = jf.a.ruw("GET", urljoin(srv.url + main_url, segment)[len(srv.url):])
    ffmpegs: list[dict[str, Any]] = []
    for _ in range(60):
        ffmpegs = [p for p in ps(srv.naam) if p["exe"] == ECHTE_FFMPEG_IN_IMAGE]
        if ffmpegs:
            break
        time.sleep(0.5)
    alle = ps(srv.naam)
    regel = cmdline(srv.naam, ffmpegs[0]["pid"]) if ffmpegs else []
    jf.a.ruw("DELETE", "/Videos/ActiveEncodings", {"deviceId": "jl-b03016-harnas", "playSessionId": pi.get("PlaySessionId")})
    na: list[dict[str, Any]] = []
    for _ in range(30):  # upstream: "q", na 5 s Kill(); hooguit 15 s wachten
        na = [p for p in ps(srv.naam) if p["exe"] == ECHTE_FFMPEG_IN_IMAGE]
        if not na:
            break
        time.sleep(0.5)
    return {"item": Path(item["Path"]).name, "segment_status": status, "segment_bytes": len(inhoud),
            "ffmpeg": ffmpegs, "server_pid": next((p["pid"] for p in alle if p["exe"].endswith("/jellyfin")), None),
            "wrapperprocessen": [p for p in alle if p["exe"].startswith("/opt/jl-lane/")],
            "argv": regel, "ffmpeg_na_stop": na}


def server(wrapper: Path, werk: Path, image: str) -> dict[str, Any]:
    from b03h.stock import STOCK_IMAGE, StockServer, profiel
    lane = werk / "lane"
    shutil.rmtree(lane, ignore_errors=True)
    lane.mkdir()
    shutil.copy2(wrapper, lane / "ffmpeg")
    (lane / "ffprobe").symlink_to("/usr/lib/jellyfin-ffmpeg/ffprobe")  # B03-063: ffprobe direct naar de echte
    run = werk / "run"
    shutil.rmtree(run, ignore_errors=True)
    run.mkdir()
    run.chmod(0o755)
    sim = Lanesim(run / "lane.sock", node="/dev/dri/renderD128")
    koppelingen = {"/media/movies/jellyfin-testvideos": "bron/jellyfin-testvideos",
                   "/opt/jl-lane": str(lane), "/run/jelly-leon": str(run)}
    uit: dict[str, Any] = {"image": image or STOCK_IMAGE}
    srv = StockServer("lane-spike", image=image or STOCK_IMAGE, gpu_verplicht=True, koppelingen=koppelingen,
                      omgeving={"JELLYFIN_FFMPEG": "/opt/jl-lane/ffmpeg"})
    try:
        srv.start()
        srv.inrichten([("Films", "movies", ["/media/movies"])])
        assert srv.jf
        srv.jf.zet_encoding(profiel("stock-best")["encoding"])
        uit["encoder_pad"] = srv.jf.encoding().get("EncoderAppPathDisplay")
        items = {Path(i["Path"]).name: i for i in srv.jf.items()}
        uit["transcodes"] = []
        for naam, qsv in TRANSCODES:
            srv.jf.zet_encoding({"QsvDevice": qsv})
            uit["transcodes"].append({"qsv_device": qsv, **transcode_en_stop(srv, items[naam])})
        uit["verzoeken"] = sim.verzoeken
        uit["digest"] = srv.digest()
    finally:
        srv.verwijder()
        sim.sluit()
    return uit


# --------------------------------------------------------------------------------------------- oordeel
def echt_geval(t: dict[str, Any]) -> dict[str, Any]:
    """Een echte ffmpeg-regel uit de server als golden geval (verwachting uit herschrijf_verwacht, niet uit de wrapper)."""
    argv = t["argv"][1:]
    verwacht = herschrijf_verwacht(argv, ANTWOORD_NODE)
    return {"naam": f"server-{t['item']}-qsv-device-{t['qsv_device'] or 'leeg'}", "klasse": "echte serverregel",
            "argv": argv, "antwoord": ANTWOORD_NODE, "socket_verwacht": verwacht != argv, "verwacht": verwacht}


def beoordeel(u: dict[str, Any]) -> list[tuple[str, bool, str]]:
    r: list[tuple[str, bool, str]] = []
    g = u["golden"]
    r.append(("golden: alle gevallen byte-gelijk, exit 0", len(g) >= u["golden_verwacht"] and all(x["gelijk"] and x["exit"] == 0 for x in g),
              ", ".join(x["naam"] for x in g if not (x["gelijk"] and x["exit"] == 0))))
    r.append(("golden: socket alleen bij een job met nodepad", all(x["socket_gevraagd"] == x["socket_verwacht"] for x in g),
              ", ".join(x["naam"] for x in g if x["socket_gevraagd"] != x["socket_verwacht"])))
    klassen = {x["klasse"] for x in g}
    nodig = {"vaapi=", "drm=", "qsv=…@va", "opencl=…@va", "-hwaccel_device", "-filter_hw_device", "leeg apparaat"}
    r.append(("golden: elke nodeklasse aanwezig", nodig <= klassen, ", ".join(sorted(nodig - klassen))))
    for x in u["negatief"]:
        ok = x["exit"] == 0 and x["ongewijzigd"]
        if x["naam"] == "socket-zwijgt":
            ok = ok and TIMEOUT_MS <= x["duur_ms"] < 1000
        r.append((f"negatief {x['naam']}: ongewijzigde regel, geen fout", ok, f"{x['duur_ms']} ms"))
    t = u["starttijd"]
    r.append((f"starttijd: n = {STARTS} per variant, 0 fouten", all(n == STARTS for n in t["n"].values()) and t["fouten"] == 0
              and t["socketverzoeken"] == STARTS, json.dumps(t["n"])))
    r.append((f"starttijd: mediaan extra doorgang ≤ {GATE_MS:g} ms", t["extra_doorgang_ms"] <= GATE_MS, f"{t['extra_doorgang_ms']} ms"))
    r.append((f"starttijd: mediaan extra met socket ≤ {GATE_MS:g} ms", t["extra_socket_ms"] <= GATE_MS, f"{t['extra_socket_ms']} ms"))
    p = u["proces"]
    r.append(("proces: 4 runs (rechtstreeks/wrapper × q/Kill)", len(p) == 4, str(len(p))))
    een = all(x["exe_is_ffmpeg"] and x["processen_met_merk"] == [x["popen_pid"]] for x in p)
    r.append(("proces: Popen-PID is ffmpeg, één proces per run", een, ""))
    gestopt = all(not x["wezen_na_stop"] and x["exit"] == (0 if x["stop"] == "q" else -9) for x in p)
    r.append(("proces: q stopt met exit 0, Kill() met SIGKILL, geen wees", gestopt, ""))
    rs = {x["stop"]: x for x in p if x["start"] == "rechtstreeks"}
    ws = {x["stop"]: x for x in p if x["start"] == "wrapper"}
    gelijk = all(ws[k]["signalen"] == rs[k]["signalen"] and ws[k]["fd"] == rs[k]["fd"] for k in rs)
    r.append(("proces: signaalstand en open fd's gelijk aan rechtstreeks", gelijk, json.dumps({k: ws[k]["signalen"] for k in ws})))
    s = u.get("server")
    if s is None:
        r.append(("server: niet gedraaid", False, "--zonder-server"))
        return r
    tr = s["transcodes"]
    segmenten = len(tr) == len(TRANSCODES) and all(x["segment_status"] == 200 and x["segment_bytes"] > 0 for x in tr)
    r.append(("server: drie transcodes met segment", segmenten, ""))
    kind = all(x["ffmpeg"] and x["server_pid"] is not None and not x["wrapperprocessen"]
               and all(f["ppid"] == x["server_pid"] for f in x["ffmpeg"]) for x in tr)
    r.append(("server: ffmpeg is kind van het serverproces (in de container PID 1), geen wrapperproces", kind, ""))
    stammen = [stam(x["argv"][-1]) for x in tr if x["argv"] and x["qsv_device"]]
    keys = [v.get("job_key") for v in s["verzoeken"] if v.get("kind") == "live"]
    sleutel = len(stammen) == 2 and all(k in keys for k in stammen)
    r.append(("server: job_key = stam van het uitvoerpad (met QsvDevice)", sleutel, f"{stammen} / {keys}"))
    leeg = [x for x in tr if not x["qsv_device"]]
    zonder = bool(leeg) and all(x["argv"] and herschrijf_verwacht(x["argv"], ANTWOORD_NODE) == x["argv"] for x in leeg)
    r.append(("server: leeg QsvDevice geeft een regel zonder nodepad en geen socketvraag", zonder and len(keys) == len(stammen),
              f"{len(keys)} socketvragen"))
    r.append(("server: na stop via de API geen ffmpeg meer", all(not x["ffmpeg_na_stop"] for x in tr), ""))
    sg = u.get("server_golden") or []
    echt = bool(sg) and all(x["gelijk"] and x["exit"] == 0 and x["socket_gevraagd"] == x["socket_verwacht"] for x in sg)
    r.append(("server: echte regels door de wrapper byte-gelijk herschreven", echt, ""))
    return r


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(prog="spike_lane")
    ap.add_argument("--wrapper", type=Path, required=True, help="NativeAOT-bouw van jl-ffmpeg-lane (bouw_spike_lane.sh)")
    ap.add_argument("--ffmpeg", default=shutil.which("ffmpeg") or "/usr/bin/ffmpeg")
    ap.add_argument("--rapport", type=Path, required=True)
    ap.add_argument("--image", default="")
    ap.add_argument("--zonder-server", action="store_true")
    a = ap.parse_args(argv)
    if not a.wrapper.is_file():
        print(f"[FOUT] {a.wrapper} bestaat niet", file=sys.stderr)
        return 2
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    doc = json.loads(GOLDEN.read_text(encoding="utf-8"))
    werk = Path(tempfile.mkdtemp(prefix="spike-lane-", dir=os.environ.get("B03_WERK")))
    (werk / "printer.sh").write_text(PRINTER)
    (werk / "printer.sh").chmod(0o755)
    u: dict[str, Any] = {"golden_verwacht": len(doc["gevallen"])}
    try:
        u["golden"] = golden(a.wrapper, werk, doc["gevallen"])
        u["negatief"] = negatief(a.wrapper, werk, doc["gevallen"])
        u["proces"] = proces(a.wrapper, a.ffmpeg, werk)
        u["starttijd"] = starttijd(a.wrapper, a.ffmpeg, werk)
        if not a.zonder_server:
            u["server"] = server(a.wrapper, werk, a.image)
            echte = [echt_geval(t) for t in u["server"]["transcodes"] if t["argv"]]
            u["server_golden"] = golden(a.wrapper, werk, echte)
            u["server_regels"] = [e["argv"] for e in echte]
    finally:
        shutil.rmtree(werk, ignore_errors=True)
    regels = beoordeel(u)
    for naam, ok, detail in regels:
        print(f"[{'OK' if ok else 'FOUT'}] {naam}" + (f" — {detail}" if detail else ""), flush=True)
    gehaald = all(ok for _n, ok, _d in regels)
    document = {
        "schema": "jelly-leon/f5-s2-spike-a-lane/1", "begin": begin,
        "wrapper_sha256": hashlib.sha256(a.wrapper.read_bytes()).hexdigest(), "wrapper_bytes": a.wrapper.stat().st_size,
        "bouw": "NativeAOT (tools/jelly-leon/bouw_spike_lane.sh)", "ffmpeg_host": subprocess.run(
            [a.ffmpeg, "-hide_banner", "-version"], capture_output=True, text=True, check=False).stdout.splitlines()[0],
        **{k: v for k, v in u.items() if k != "golden_verwacht"},
        "uitspraken": [{"naam": n, "ok": ok, "detail": d} for n, ok, d in regels],
        "uitkomst": "SPIKEGATE GEHAALD" if gehaald else "SPIKEGATE NIET GEHAALD",
        "validatie": "Sim-getest; Intel-iGPU-getest (ontwikkelmachine); NIET GEVALIDEERD (hardware): echte twee-GPU-opstelling",
    }
    a.rapport.parent.mkdir(parents=True, exist_ok=True)
    a.rapport.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    goed = sum(ok for _n, ok, _d in regels)
    t = u["starttijd"]
    print(f"RESULTAAT: {document['uitkomst']} ({goed}/{len(regels)} uitspraken; n={STARTS}; mediaan extra "
          f"doorgang {t['extra_doorgang_ms']} ms, socket {t['extra_socket_ms']} ms)")
    return 0 if gehaald else 1


if __name__ == "__main__":
    raise SystemExit(main())
