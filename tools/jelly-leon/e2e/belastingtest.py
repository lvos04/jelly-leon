"""JLT-66 gecombineerde belastingtest (B03-018 deel e, S-G1-40; groepspauze S-G2-50): live voorrang onder volle last.

Per run één lokale wegwerpserver uit --image, gestart als root met de standaardrechten (zoals TrueNAS zonder Custom User)
met --cpus 4 en --memory 4g (instelbaar), de render-node van de ontwikkelmachine en QSV aan (profiel stock-best), alle
modules aan en een gevulde achterstand (quality.scan op lange lavfi-films, alleen-lezen op /media). Geen
JELLY_LEON_ONTWIKKELMACHINE: de planner gedraagt zich als op de NAS en laat batch alleen toe bij MediaGuard "ok".

MediaGuard-simulator: de proefassembly Jellyfin.Plugin.JellyLeon.Belastingproef (alleen in de proefcontainer naast de
plugin gezet, nooit in de image; de proef controleert dat) vervangt het standaardvervoer door JSON-antwoorden uit
/jl-belastingproef/mediaguard (alleen-lezen koppeling). De proef wisselt daar tussen "vrij" en "A310-lane bezet"
(lane gpu running=1). De echte viewerclient filtert die antwoorden op zijn witte lijst; zonder vervoer zou er geen batch
zijn.

Verloop van een run:
  A. MediaGuard bezet, geen kijksessie, rusttijd voorbij: de batch mag niet starten (0 taken, 0 tools, reden
     mediaguard_bestand_onbekend).
  B. MediaGuard vrij: de batch start. Dan vier live streams na elkaar (Direct Play, QSV-transcode, Direct Play,
     QSV-transcode), elk met POST /Sessions/Playing. Na de eerste PlaybackStart meet een proces in de container wanneer
     alle tools van de werker stilstaan (zelfde klok als S-G1-36, grens 5 s); na elke volgende start moet de werker
     binnen 5 s stil zijn. Daarna meldt MediaGuard weer "A310 bezet" en lopen de streams --stroom-s seconden door.
  Gemeten: per stream de snelheid ten opzichte van realtime (aanlevering aan een spelermodel met 30 s buffer; bij een
  transcode ook speed= uit het FFmpeg-log en de encoder) en buffering; de pauzetijd; threads, processen en RSS van de
  batch (tools met nice 19 in de container, plus de meting van de planner); RSS van de server; memory.peak en oom_kill
  uit de cgroup van de container; batchtaken terwijl MediaGuard bezet meldt; loadavg voor en na.

  C. Watch Together-groepspauze (S-G2-50): stream 1 (Direct Play) en stream 2 (QSV-transcode) vormen een SyncPlay-groep
     via de module Watch Together (de decorator moet actief zijn). De groep speelt, MediaGuard meldt dan "vrij" zodat
     alleen de live sessies de batch tegenhouden, en de groep pauzeert --groepspauze-s seconden. Tijdens de pauze mag
     geen tool van de werker lopen. De transcodesessie hervat de groep (dat bewijst haar lidmaatschap: Participants telt
     gebruikersnamen en alle streams gebruiken één testgebruiker). Daarna moet de groep weer spelen en mag er vanaf de
     pauze tot 15 s na het hervatten geen nieuw FFmpeg-proces verschijnen (geen nieuwe transcode, dus dezelfde
     render-node). Daarna meldt MediaGuard weer "bezet".
Niet uitgevoerd: de lane-reservering per sessiesleutel (BudgetBeslisser.KiesLive) is alleen boekhouding en nog niet
gekoppeld aan live transcodes (F5-lanewrapper, S-G4-01); op de ontwikkelmachine is er bovendien maar één render-node.
"Hervatten houdt dezelfde lane" is hier dus alleen gemeten als "geen nieuw transcodeproces".
Negatieve proeven: --tegenproef houdt de tools van de werker na de eerste PlaybackStart met SIGCONT aan de gang
(pauze uitgezet in de testopstelling): de run moet falen op "pauze binnen 5 s". Een run met een te kleine --geheugen
moet als OOM in het rapport staan en niet als geslaagd.

Lokaal (S-G1-40; S-G2-50 met --stap S-G2-50), achter een testslot:
    .lokaal/stackslot nice -n 10 python3 tools/jelly-leon/e2e/belastingtest.py --image IMAGE --proef-dll DLL \\
        --werkmap <map buiten de repo> --runs 3 --rapport docs/platform-v2/test-evidence/jlt-66-belastingtest-s-g1-40.json
Alleen testgegevens: wegwerpservers met lavfi-media; niets van de NAS, Emby, MediaGuard of een account.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import statistics
import subprocess
import tempfile
import threading
import time
import urllib.parse
import urllib.request
import uuid
from ipaddress import IPv4Address
from pathlib import Path
from socket import INADDR_LOOPBACK
from typing import Any

from planner_pauzemeting import FFMPEG, MEET, bibliotheek, planner
from plugin_proef import BEHEER, PLUGIN_ID, Server, Sessie, docker, eerste_beheerder, wacht_klaar
from werker_herhaal import PYTHON, schakel

GRENS_S = 5.0
NIET_UITGEVOERD = ["lane-reservering per sessiesleutel bij hervatten: alleen boekhouding, nog niet gekoppeld aan live "
                   "transcodes (F5-lanewrapper, S-G4-01); op de ontwikkelmachine één render-node, dus alleen gemeten dat "
                   "hervatten geen nieuw transcodeproces start"]
STOCK_BEST = Path(__file__).resolve().parents[2] / "b03-harnas" / "profielen" / "stock-best.json"
RENDER = "/dev/dri/renderD128"
PROEF_DLL = "Jellyfin.Plugin.JellyLeon.Belastingproef.dll"
PLUGINMAP = "plugins/JellyLeon_0.1.0.0"
BUFFER_S = 30.0  # spelermodel: zoveel media vooruit, daarna wacht de speler
START_S = 2.0  # zoveel media voor de speler begint
GIB = 1024 ** 3
_VOORTGANG = re.compile(r"time=(\d+):(\d+):(\d+(?:\.\d+)?)\s.*?speed=\s*([\d.]+)x")
HLS_PROFIEL = {
    "Name": "jl-belastingtest", "MaxStreamingBitrate": 2_000_000, "DirectPlayProfiles": [], "CodecProfiles": [],
    "SubtitleProfiles": [], "ContainerProfiles": [],
    "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming", "MaxAudioChannels": "2", "BreakOnNonKeyFrames": True}],
}


def mg_antwoorden(bezet: bool) -> dict[str, Any]:
    """De antwoorden van de MediaGuard-simulator per route-ID (alleen velden die de witte lijst kent, plus ruis)."""
    lanes = [{"lane": "cpu", "running": 0, "slots": 1, "paused": False},
             {"lane": "gpu", "running": 1 if bezet else 0, "slots": 1, "paused": False}]
    return {"auth.me": {"role": "viewer", "username": "sim-viewer"},
            "app.status": {"encoder": {"reachable": True, "lanes": lanes}, "jobs": [{"path": "/niet/overnemen"}]},
            "mediaserver.status": {"kind": "jellyfin", "connected": True, "hold": {"active": False}}}


def schrijf_mg(map_: Path, bezet: bool) -> None:
    map_.mkdir(parents=True, exist_ok=True)
    for route, antwoord in mg_antwoorden(bezet).items():
        tmp = map_ / f".{route}.tmp"
        tmp.write_text(json.dumps(antwoord), encoding="utf-8")
        tmp.chmod(0o644)
        tmp.replace(map_ / f"{route}.json")  # atomair: de client leest nooit een half bestand


def hls_segmenten(tekst: str) -> list[tuple[float, str]]:
    """(duur, uri) per segment uit een HLS-mediaplaylist."""
    uit, duur = [], None
    for regel in tekst.splitlines():
        regel = regel.strip()
        if regel.startswith("#EXTINF:"):
            duur = float(regel[8:].split(",", 1)[0])
        elif regel and not regel.startswith("#") and duur is not None:
            uit.append((duur, regel))
            duur = None
    return uit


def hls_variant(tekst: str) -> str:
    return next(r.strip() for r in tekst.splitlines() if r.strip() and not r.startswith("#"))


class Speler:
    """Spelermodel: begint na START_S media, speelt realtime, vult tot BUFFER_S vooruit. Een lege buffer is buffering."""

    def __init__(self, klok: Any = time.monotonic) -> None:
        self.klok = klok
        self.geleverd = 0.0  # media-seconden binnen
        self.begin: float | None = None
        self.stil_s = 0.0
        self.haperingen = 0
        self.vrij_media = 0.0  # media binnengehaald, gedeeld door de tijd die het ophalen zelf kostte
        self.vrij_wand = 0.0

    def positie(self) -> float:
        if self.begin is None:
            return 0.0
        return min(self.geleverd, self.klok() - self.begin - self.stil_s)

    def lever(self, media_s: float, wand_s: float) -> None:
        nu = self.klok()
        if self.begin is not None and nu - self.begin - self.stil_s > self.geleverd:
            # De buffer was leeg vóór deze levering: stil vanaf het moment dat de laatste media gespeeld was.
            self.stil_s += nu - (self.begin + self.stil_s + self.geleverd)
            self.haperingen += 1
        self.geleverd += media_s
        self.vrij_media += media_s
        self.vrij_wand += wand_s
        if self.begin is None and self.geleverd >= START_S:
            self.begin = nu

    def vooruit(self) -> float:
        return self.geleverd - self.positie()

    def als_dict(self) -> dict[str, Any]:
        return {"media_s": round(self.geleverd, 2), "haperingen": self.haperingen, "buffering_s": round(self.stil_s, 3),
                "aanlevering_x": round(self.vrij_media / self.vrij_wand, 2) if self.vrij_wand > 0 else None}


class Stroom(threading.Thread):
    """Eén live stream met een eigen toestel en sessie; Direct Play leest het bestand, transcode haalt HLS-segmenten."""

    def __init__(self, sessie: Sessie, toestel_id: str, item: dict[str, Any], soort: str, stop: threading.Event) -> None:
        super().__init__(daemon=True)
        self.sessie, self.toestel_id, self.item, self.soort, self.stop = sessie, toestel_id, item, soort, stop
        self.speler = Speler()
        self.fout: str | None = None
        self.play_session = ""
        self.basis: dict[str, Any] = {}

    def _open(self, pad: str) -> Any:
        url = pad if pad.startswith("http") else self.sessie.http.basis + pad
        verzoek = urllib.request.Request(url, headers=self.sessie.http.headers)  # noqa: S310 - lokaal testadres
        return urllib.request.urlopen(verzoek, timeout=60)  # noqa: S310

    def bereid(self) -> None:
        """PlaybackInfo en de melding PlaybackStart (POST /Sessions/Playing); de stream zelf begint in run()."""
        item_id = self.item["Id"]
        if self.soort == "transcode":
            info = self.sessie.http.doe("POST", f"/Items/{item_id}/PlaybackInfo", {"userId": self.sessie.id}, body={
                "DeviceProfile": HLS_PROFIEL, "MaxStreamingBitrate": 2_000_000, "EnableDirectPlay": False,
                "EnableDirectStream": False, "EnableTranscoding": True, "AllowVideoStreamCopy": False,
                "AllowAudioStreamCopy": False, "AutoOpenLiveStream": False})
            bron = info["MediaSources"][0]
            if not bron.get("TranscodingUrl"):
                raise RuntimeError("PlaybackInfo gaf geen TranscodingUrl")
            self.transcode_url = bron["TranscodingUrl"]
            self.play_session = info["PlaySessionId"]
        else:
            self.play_session = f"jl-belasting-{uuid.uuid4().hex[:12]}"
        self.basis = {"ItemId": item_id, "MediaSourceId": item_id, "PlaySessionId": self.play_session, "CanSeek": True,
                      "PlayMethod": "Transcode" if self.soort == "transcode" else "DirectPlay"}
        self.sessie.http.doe("POST", "/Sessions/Playing", body={**self.basis, "PositionTicks": 0})

    def run(self) -> None:
        try:
            if self.soort == "transcode":
                self._hls()
            else:
                self._direct()
        except Exception as fout:  # noqa: BLE001 - alleen het fouttype in het rapport
            self.fout = f"{type(fout).__name__}: {str(fout)[:160]}"

    def _wacht_op_ruimte(self) -> None:
        while not self.stop.is_set() and self.speler.vooruit() > BUFFER_S:
            time.sleep(0.1)

    def _direct(self) -> None:
        duur = self.item["RunTimeTicks"] / 10_000_000
        grootte = self.item["MediaSources"][0]["Size"]
        pad = f"/Videos/{self.item['Id']}/stream?" + urllib.parse.urlencode(
            {"static": "true", "mediaSourceId": self.item["Id"], "playSessionId": self.play_session})
        with self._open(pad) as antwoord:
            while not self.stop.is_set():
                self._wacht_op_ruimte()
                begin = time.monotonic()
                blok = antwoord.read(256 * 1024)
                if not blok:
                    break
                self.speler.lever(len(blok) / grootte * duur, time.monotonic() - begin)

    def _hls(self) -> None:
        with self._open(self.transcode_url) as antwoord:
            master = antwoord.read().decode()
        variant = urllib.parse.urljoin(self.sessie.http.basis + self.transcode_url, hls_variant(master))
        with self._open(variant) as antwoord:
            segmenten = hls_segmenten(antwoord.read().decode())
        for duur, uri in segmenten:
            if self.stop.is_set():
                break
            self._wacht_op_ruimte()
            begin = time.monotonic()
            with self._open(urllib.parse.urljoin(variant, uri)) as antwoord:
                antwoord.read()
            self.speler.lever(duur, time.monotonic() - begin)

    def voortgang(self) -> None:
        self.sessie.http.ruw("POST", "/Sessions/Playing/Progress",
                             body={**self.basis, "PositionTicks": int(self.speler.positie() * 10_000_000)})

    def stoppen(self) -> None:
        self.sessie.http.ruw("POST", "/Sessions/Playing/Stopped",
                             body={**self.basis, "PositionTicks": int(self.speler.positie() * 10_000_000)})
        if self.soort == "transcode":
            self.sessie.http.ruw("DELETE", "/Videos/ActiveEncodings", {"deviceId": self.toestel_id,
                                                                       "playSessionId": self.play_session})


# Draait in de container als root: één regel JSON per seconde (alleen tellers, geen paden).
BEMONSTER = r'''
import json, os, sys, time
def lees(p):
    with open(p) as f:
        return f.read()
def cg(naam):
    try:
        return lees("/sys/fs/cgroup/" + naam)
    except OSError:
        return ""
while True:
    batch = {"processen": 0, "threads": 0, "rss_bytes": 0, "tools_actief": 0}
    server_rss, transcodes, pids = None, 0, []
    for naam in os.listdir("/proc"):
        if not naam.isdigit():
            continue
        try:
            rest = lees(f"/proc/{naam}/stat").rsplit(")", 1)[1].split()
            with open(f"/proc/{naam}/cmdline", "rb") as f:
                op = [d.decode(errors="replace") for d in f.read().split(b"\0") if d]
            status = dict(r.split(":", 1) for r in lees(f"/proc/{naam}/status").splitlines() if ":" in r)
        except (OSError, IndexError):
            continue
        if rest[0] == "Z" or not op:
            continue
        rss = int(status.get("VmRSS", "0 kB").split()[0]) * 1024
        if int(rest[16]) == 19:  # al het batchwerk erft nice 19 van de stam van de werker
            batch["processen"] += 1
            batch["threads"] += int(status["Threads"])
            batch["rss_bytes"] += rss
            tool = op[0].endswith(("/ffmpeg", "/ffprobe")) or any(d.endswith("meter.py") for d in op)
            if tool and rest[0] != "T":
                batch["tools_actief"] += 1
        elif any(d.endswith("jellyfin.dll") for d in op) or op[0].endswith("/jellyfin"):
            server_rss = rss
        elif op[0].endswith("/ffmpeg"):
            transcodes += 1
            pids.append(int(naam))
    ev = dict(r.split() for r in cg("memory.events").splitlines() if r)
    cpu = dict(r.split() for r in cg("cpu.stat").splitlines() if r)
    print(json.dumps({"t": time.monotonic(), "batch": batch, "server_rss_bytes": server_rss, "transcodes": transcodes,
                      "transcode_pids": sorted(pids),
                      "cgroup_bytes": int(cg("memory.current") or 0), "cgroup_piek_bytes": int(cg("memory.peak") or 0),
                      "oom_kill": int(ev.get("oom_kill", 0)), "cpu_usec": int(cpu.get("usage_usec", 0))}), flush=True)
    time.sleep(float(sys.argv[1]))
'''

STIL = r'''
import os, sys, time
eind = time.monotonic() + float(sys.argv[1])
while time.monotonic() < eind:
    actief = 0
    for naam in os.listdir("/proc"):
        if naam.isdigit():
            try:
                with open(f"/proc/{naam}/stat") as f:
                    rest = f.read().rsplit(")", 1)[1].split()
                with open(f"/proc/{naam}/cmdline", "rb") as f:
                    op = f.read().split(b"\0")[0].decode(errors="replace")
            except (OSError, IndexError):
                continue
            if int(rest[16]) == 19 and op.endswith(("/ffmpeg", "/ffprobe")) and rest[0] not in "TZ":
                actief += 1
    if actief == 0:
        print(f"stil {time.monotonic():.6f}", flush=True)
        raise SystemExit(0)
    time.sleep(0.02)
print("niet_stil", flush=True)
'''


class BelastingServer(Server):
    """Start als root met de standaardrechten, binnen het manifest (4 CPU's, 4 GiB), met de render-node en de simulator."""

    def __init__(self, *args: Any, cpus: str, proefmap: Path, **kwargs: Any) -> None:
        super().__init__(*args, **kwargs)
        self.cpus, self.proefmap = cpus, proefmap

    def start(self) -> dict[str, Any]:
        (self.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.container_id = docker(
            "create", "--name", self.naam, "--memory", self.geheugen, "--memory-swap", self.geheugen, "--cpus", self.cpus,
            "-e", "TZ=UTC", "--device", f"{RENDER}:{RENDER}", "-p", f"{IPv4Address(INADDR_LOOPBACK)}::8096",
            "-v", f"{self.config}:/config", "-v", f"{self.map / 'cache'}:/cache", "-v", f"{self.media}:/media:ro",
            "-v", f"{self.proefmap}:/jl-belastingproef:ro", self.image).stdout.strip()
        docker("start", self.container_id)
        self.url = f"http://{docker('port', self.container_id, '8096/tcp').stdout.strip()}"
        return wacht_klaar(self.url, timeout=300)


class HostOom(threading.Thread):
    """Leest oom_kill uit de cgroup van de container op de host, ook als de container zelf niet meer antwoordt."""

    def __init__(self, container_id: str) -> None:
        super().__init__(daemon=True)
        self.pad = Path(f"/sys/fs/cgroup/system.slice/docker-{container_id}.scope/memory.events")
        self.oom_kill = 0
        self.gelezen = False
        self.klaar = threading.Event()

    def run(self) -> None:
        while not self.klaar.is_set():
            try:
                self.oom_kill = max(self.oom_kill, oom_uit(self.pad.read_text()))
                self.gelezen = True
            except OSError:
                pass
            self.klaar.wait(0.5)


def oom_uit(memory_events: str) -> int:
    return int(dict(r.split() for r in memory_events.splitlines() if r.strip()).get("oom_kill", 0))


def belasting() -> dict[str, Any]:
    een, vijf, vijftien = Path("/proc/loadavg").read_text().split()[:3]
    return {"loadavg": [float(een), float(vijf), float(vijftien)], "cpus": os.cpu_count()}


def maak_media(image: str, media: Path, bestanden: int, uren: float, stroom_s: int) -> dict[str, Any]:
    """Lange films met een klein beeld (achterstand voor de batch) en één 1080p-film met 8 Mbit/s voor de live streams."""
    films = media / "films"
    films.mkdir(parents=True)
    basis = ["--rm", "--network", "none", "-u", f"{os.getuid()}:{os.getgid()}", "-v", f"{films}:/uit", "--entrypoint", FFMPEG,
             image, "-hide_banner", "-loglevel", "error"]
    for i in range(bestanden):
        docker("run", *basis, "-f", "lavfi", "-i", "color=c=black:s=160x90:r=1", "-f", "lavfi",
               "-i", "sine=frequency=440:sample_rate=48000", "-t", str(int(uren * 3600)), "-c:v", "libx264",
               "-preset", "ultrafast", "-c:a", "flac", f"/uit/lang-{i:02d}.mkv", timeout=1800)
    docker("run", *basis, "-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=30", "-f", "lavfi",
           "-i", "sine=frequency=330:sample_rate=48000", "-t", str(stroom_s), "-c:v", "libx264", "-preset", "veryfast",
           "-b:v", "8M", "-maxrate", "8M", "-bufsize", "16M", "-g", "60", "-c:a", "aac", "-ac", "2", "-b:a", "192k",
           "/uit/kijkfilm.mkv", timeout=3600)
    return {"lange_films": bestanden, "uren": uren, "kijkfilm": "1920x1080 h264 8 Mbit/s", "kijkfilm_s": stroom_s}


def zet_proefopstelling(server: BelastingServer, dll: Path) -> None:
    """De proefassembly vóór de eerste start in de eigen pluginmap; de rootfase maakt 568 eigenaar (alleen deze map)."""
    map_ = server.config / PLUGINMAP
    map_.mkdir(mode=0o700, parents=True)
    for d in (server.config, server.config / "plugins"):
        d.chmod(0o700)
    shutil.copyfile(dll, map_ / PROEF_DLL)
    (map_ / PROEF_DLL).chmod(0o600)


def niet_in_image(image: str) -> list[str]:
    uit = docker("run", "--rm", "--network", "none", "--entrypoint", "/usr/bin/find", image, "/usr/share/jelly-leon", "/opt",
                 "-name", "*Belastingproef*", check=False)
    return [r for r in (uit.stdout or "").splitlines() if r.strip()]


def wacht(voorwaarde: Any, seconden: float, stap: float = 1.0) -> Any:
    eind = time.monotonic() + seconden
    while True:
        waarde = voorwaarde()
        if waarde or time.monotonic() > eind:
            return waarde
        time.sleep(stap)


def transcodelogs(server: Server) -> list[dict[str, Any]]:
    tekst = docker("exec", "-u", "0:0", server.container_id, "sh", "-c",
                   "for f in /config/log/FFmpeg.Transcode-*.log; do [ -f \"$f\" ] && { echo '==JL=='; cat \"$f\"; }; done",
                   check=False).stdout or ""
    uit = []
    for deel in tekst.split("==JL==")[1:]:
        treffers = _VOORTGANG.findall(deel)
        cmd = next((r for r in deel.splitlines() if "ffmpeg" in r and " -i " in r), "")
        encoder = next((e for e in ("h264_qsv", "h264_vaapi", "libx264", "copy") if f"-codec:v:0 {e}" in cmd or f"-c:v {e}" in cmd),
                       "onbekend")
        snelheden = [float(t[3]) for t in treffers]
        uit.append({"encoder": encoder, "hwaccel": (re.search(r"-hwaccel (\w+)", cmd) or [None, None])[1],
                    "speed_laatste": snelheden[-1] if snelheden else None,
                    "speed_min_na_start": min(snelheden[3:]) if len(snelheden) > 3 else None})
    return uit


def oordeel(run: dict[str, Any]) -> list[str]:
    """De eisen van JLT-66 per run; elke niet gehaalde eis staat met naam in de lijst (leeg = geslaagd)."""
    fout = []
    if run.get("fout"):
        fout.append("run_onderbroken")
    if run.get("oom_kills", 0) > 0 or run.get("oom_killed"):
        fout.append("oom")
    if run.get("oom_onbekend"):
        fout.append("oom_niet_gemeten")
    a = run.get("deel_a") or {}
    if not a or a.get("batch_taken") or a.get("tools_actief") or a.get("reden") != "mediaguard_bestand_onbekend":
        fout.append("batch_op_bezette_node")
    if (run.get("deel_b") or {}).get("batch_gestart") is not True:
        fout.append("batch_niet_gestart")
    starts = run.get("starts") or []
    if len(starts) != 4 or any(s.get("pauze_s") is None or s["pauze_s"] > GRENS_S for s in starts):
        fout.append("pauze_binnen_5s")
    streams = run.get("streams") or []
    if len(streams) != 4 or any(s.get("fout") or s.get("haperingen") or (s.get("aanlevering_x") or 0) < 1.0 for s in streams):
        fout.append("live_realtime_zonder_buffering")
    tc = [s for s in streams if s.get("soort") == "transcode"]
    if len(tc) != 2 or any(s.get("encoder") != "h264_qsv" for s in tc):
        fout.append("qsv")
    if any((s.get("speed_min_na_start") or 0) < 1.0 for s in tc):
        fout.append("transcode_onder_realtime")
    batch = run.get("batch_piek") or {}
    if batch.get("rss_bytes", 0) > GIB or (batch.get("kernen") or 0) > 2.2:
        fout.append("batch_boven_grens")
    if (run.get("streamfase") or {}).get("batch_taken_bij_bezet"):
        fout.append("batch_op_bezette_node")
    if not run.get("modules_alle_aan"):
        fout.append("niet_alle_modules_aan")
    fout += oordeel_groepspauze(run.get("groepspauze"))
    return sorted(set(fout))


def oordeel_groepspauze(g: dict[str, Any] | None) -> list[str]:
    """Deel C: de groep pauzeert en hervat via Watch Together, zonder batch in de pauze en zonder nieuwe transcode."""
    if not g or g.get("fout"):
        return ["groepspauze"]
    fout = []
    # Participants telt gebruikersnamen (alle streams = één testgebruiker); het lidmaatschap van de transcodesessie
    # blijkt uit haar Unpause: een sessie buiten de groep verandert de groepsstaat niet.
    if g.get("decorator_actief") is not True or not g.get("deelnemers") or g.get("staat_voor") != "Playing" \
            or g.get("staat_pauze") != "Paused" or g.get("staat_hervat") != "Playing" or g.get("hervat_door") != "transcode":
        fout.append("groepspauze")
    if g.get("batch_tijdens_pauze") != 0 or not g.get("monsters_tijdens_pauze"):
        fout.append("batch_tijdens_groepspauze")
    if not g.get("transcode_voor") or not set(g.get("transcode_na") or []) <= set(g["transcode_voor"]):
        fout.append("hervatten_andere_transcode")
    return fout


def tel_batch(regels: list[dict[str, Any]], van: float, tot: float) -> tuple[int, int]:
    """(monsters, seconden met een lopende tool van de werker) tussen twee momenten op de klok van de container."""
    binnen = [r for r in regels if van <= r["t"] <= tot]
    return len(binnen), sum(1 for r in binnen if r["batch"]["tools_actief"])


def container_klok(server: Server) -> float:
    """time.monotonic() in de container (zelfde klok als BEMONSTER)."""
    return float(docker("exec", server.container_id, PYTHON, "-I", "-c", "import time;print(time.monotonic())").stdout)


def wacht_staat(sessie: Sessie, groep: str, staat: str, seconden: float = 15.0) -> tuple[str, float]:
    begin = time.monotonic()
    gezien = ""
    while time.monotonic() - begin < seconden:
        gezien = sessie.http.doe("GET", f"/SyncPlay/{groep}")["State"]
        if gezien == staat:
            break
        time.sleep(0.2)
    return gezien, round(time.monotonic() - begin, 3)


def groepspauze(server: Server, beheer: Sessie, streams: list[Stroom], proefmap: Path, regels: list[dict[str, Any]],
                pauze_s: int) -> dict[str, Any]:
    """Deel C (S-G2-50): SyncPlay-groep via Watch Together, groepspauze met MediaGuard vrij, hervatten."""
    a, b = streams[0], streams[1]  # Direct Play en QSV-transcode
    uit: dict[str, Any] = {"leden": [a.soort, b.soort], "pauze_s": pauze_s}
    uit["decorator_actief"] = beheer.http.doe("GET", "/media/v1/watch/capabilities").get("decorator_active")
    groep = a.sessie.http.doe("POST", "/SyncPlay/New", body={"GroupName": "JLT-66"})["GroupId"]
    try:
        b.sessie.http.doe("POST", "/SyncPlay/Join", body={"GroupId": groep})
        a.sessie.http.doe("POST", "/SyncPlay/SetNewQueue", body={"PlayingQueue": [a.item["Id"]], "PlayingItemPosition": 0,
                                                                 "StartPositionTicks": 0})
        a.sessie.http.doe("POST", "/SyncPlay/Unpause")  # geen websocket-clients: Unpause dwingt Waiting -> Playing
        uit["staat_voor"], _ = wacht_staat(a.sessie, groep, "Playing")
        uit["deelnemers"] = len(a.sessie.http.doe("GET", f"/SyncPlay/{groep}")["Participants"])
        voor = [r for r in regels if r.get("transcode_pids")]
        uit["transcode_voor"] = voor[-1]["transcode_pids"] if voor else []
        schrijf_mg(proefmap / "mediaguard", bezet=False)  # alleen de live sessies houden de batch nu tegen
        van = container_klok(server)
        a.sessie.http.doe("POST", "/SyncPlay/Pause")
        uit["staat_pauze"], uit["pauze_na_s"] = wacht_staat(a.sessie, groep, "Paused")
        for s in (a, b):  # zoals een client na het SyncPlay-commando
            s.sessie.http.ruw("POST", "/Sessions/Playing/Progress", body={**s.basis, "IsPaused": True,
                                                                         "PositionTicks": int(s.speler.positie() * 1e7)})
        planner_standen = []
        eind = time.monotonic() + pauze_s
        while time.monotonic() < eind:
            stand = planner(beheer)
            planner_standen.append({"reden": stand["reden"], "redenen": stand["redenen"], "sessies": stand["sessies"],
                                    "lopend": bool(stand["wachtrij"]["lopend"])})
            time.sleep(5)
        tot = container_klok(server)
        b.sessie.http.doe("POST", "/SyncPlay/Unpause")  # hervatten door het transcodelid
        uit["hervat_door"] = b.soort
        uit["staat_hervat"], uit["hervat_na_s"] = wacht_staat(a.sessie, groep, "Playing")
        for s in (a, b):
            s.sessie.http.ruw("POST", "/Sessions/Playing/Progress", body={**s.basis, "IsPaused": False,
                                                                         "PositionTicks": int(s.speler.positie() * 1e7)})
        time.sleep(15)
        uit["monsters_tijdens_pauze"], uit["batch_tijdens_pauze"] = tel_batch(regels, van, tot)
        uit["planner_tijdens_pauze"] = planner_standen[-3:]
        uit["zwaar_toegestaan_tijdens_pauze"] = sum(1 for p in planner_standen if p["reden"] in ("vrij", "beheerder_nu"))
        # Alle FFmpeg-processen vanaf de pauze tot 15 s na hervatten; zonder throttling mag de transcode al klaar zijn.
        uit["transcode_na"] = sorted({p for r in regels if r["t"] >= van for p in r.get("transcode_pids") or []})
    finally:
        schrijf_mg(proefmap / "mediaguard", bezet=True)
        for s in (b, a):
            s.sessie.http.ruw("POST", "/SyncPlay/Leave")
    return uit


def samenvatting(runs: list[dict[str, Any]]) -> dict[str, Any]:
    """Meetinvoer voor BG-07: pieken over alle runs (ontwikkelmachine = bovengrens, geen NAS-waarde)."""
    def pieken(sleutel: str) -> list[float]:
        return [r["piek"][sleutel] for r in runs if (r.get("piek") or {}).get(sleutel) is not None]

    pauzes = [s["pauze_s"] for r in runs for s in (r.get("starts") or [])[:1] if s.get("pauze_s") is not None]
    snel = [s["aanlevering_x"] for r in runs for s in r.get("streams") or [] if s.get("aanlevering_x") is not None]
    return {
        "runs": len(runs), "geslaagd": sum(1 for r in runs if not r["niet_gehaald"]),
        "niet_gehaald": sorted({e for r in runs for e in r["niet_gehaald"]}),
        "oom_kills": sum(r.get("oom_kills", 0) for r in runs),
        # docker meldt OOMKilled ook als de teller in memory.events met de scope verdwijnt voordat hij gelezen is
        "runs_met_oom": sum(1 for r in runs if r.get("oom_kills", 0) > 0 or r.get("oom_killed")),
        "geheugen_piek_bytes": max(pieken("cgroup_bytes"), default=None),
        "server_rss_piek_bytes": max(pieken("server_rss_bytes"), default=None),
        "cpu_kernen_piek": max(pieken("kernen"), default=None),
        "pauze_eerste_start_s": {"min": min(pauzes), "mediaan": round(statistics.median(pauzes), 4), "max": max(pauzes)}
        if pauzes else None,
        "aanlevering_x_min": min(snel, default=None),
    }


def run_een(args: argparse.Namespace, nummer: int, media: Path, werk: Path) -> dict[str, Any]:
    run: dict[str, Any] = {"run": nummer, "geheugen": args.geheugen, "cpus": args.cpus, "tegenproef": args.tegenproef,
                           "belasting_voor": belasting()}
    map_ = werk / f"run-{nummer}"
    proefmap = map_ / "proef"
    schrijf_mg(proefmap / "mediaguard", bezet=True)
    for d in (proefmap, proefmap / "mediaguard"):
        d.chmod(0o755)
    server = BelastingServer(f"jl-belasting-{args.stap.lower()}-{nummer}-{uuid.uuid4().hex[:6]}", args.image, map_ / "server", media,
                             geheugen=args.geheugen, cpus=args.cpus, proefmap=proefmap)
    stop = threading.Event()
    streams: list[Stroom] = []
    monster: subprocess.Popen[str] | None = None
    oom: HostOom | None = None
    regels: list[dict[str, Any]] = []
    fase = "opstarten"
    beheer: Sessie | None = None
    try:
        zet_proefopstelling(server, args.proef_dll)
        try:
            server.start()
        finally:
            if server.container_id:
                oom = HostOom(docker("inspect", "-f", "{{.Id}}", server.container_id).stdout.strip())
                oom.start()
        monster = subprocess.Popen(["docker", "exec", "-u", "0:0", server.container_id, PYTHON, "-I", "-c", BEMONSTER, "1"],
                                   stdout=subprocess.PIPE, text=True)
        lezer = threading.Thread(target=lambda: [regels.append(json.loads(r)) for r in monster.stdout or []], daemon=True)
        lezer.start()
        fase = "inrichten"
        wachtwoord = uuid.uuid4().hex
        beheer = eerste_beheerder(server, wachtwoord)
        kijk_id = bibliotheek(beheer)
        item = beheer.http.doe("GET", f"/Users/{beheer.id}/Items/{kijk_id}", {"fields": "MediaSources"})
        best = json.loads(STOCK_BEST.read_text(encoding="utf-8"))["encoding"]
        beheer.http.doe("POST", "/System/Configuration/encoding",
                        body={**beheer.http.doe("GET", "/System/Configuration/encoding"), **best,
                              "EnableThrottling": False})  # de speed= in het FFmpeg-log is dan de echte transcodesnelheid
        pad = f"/Plugins/{PLUGIN_ID}/Configuration"
        cfg = beheer.http.doe("GET", pad)
        cfg["Planner"]["WindowOnly"] = False  # meten mag niet van de klok afhangen; de vensterregel heeft eigen tests
        beheer.http.doe("POST", pad, body=cfg)
        modules = beheer.http.doe("GET", "/media/v1/modules")["items"]
        aan = {}
        for m in modules:
            try:
                schakel(beheer, m["slug"], True)
                aan[m["slug"]] = True
            except Exception as fout:  # noqa: BLE001
                aan[m["slug"]] = f"{type(fout).__name__}"
        run["modules"] = aan
        run["modules_alle_aan"] = bool(aan) and all(v is True for v in aan.values())
        fase = "mediaguard"
        stand = wacht(lambda: (s := planner(beheer))["mediaguard"] == "ok" and s, 90)
        if not stand:
            raise RuntimeError("het nagebootste vervoer is niet actief (mediaguard niet ok)")
        fase = "deel A"
        # Rusttijd na de start voorbij (HervatNaMinuten) zonder sessie; MediaGuard meldt al sinds de start "A310 bezet".
        stand = wacht(lambda: "wacht_na_kijken" not in (s := planner(beheer))["redenen"] and s, 15 * 60, 5)
        if not stand:
            raise RuntimeError("de rusttijd na de start liep niet af")
        begin = len(regels)
        time.sleep(30)
        stand = planner(beheer)
        run["deel_a"] = {"reden": "mediaguard_bestand_onbekend" if "mediaguard_bestand_onbekend" in stand["redenen"]
                         else stand["reden"], "redenen": stand["redenen"], "zwaar_toegestaan": stand["zwaar_toegestaan"],
                         "batch_taken": stand["wachtrij"]["klaar"] + stand["wachtrij"]["mislukt"] + stand["wachtrij"]["afgebroken"]
                         + (1 if stand["wachtrij"]["lopend"] else 0),
                         "tools_actief": max((r["batch"]["tools_actief"] for r in regels[begin:]), default=None),
                         "achterstand": stand["achterstand"]}
        fase = "deel B"
        schrijf_mg(proefmap / "mediaguard", bezet=False)
        stand = wacht(lambda: (s := planner(beheer))["wachtrij"]["lopend"] and s["zwaar_toegestaan"] and s, 120)
        run["deel_b"] = {"batch_gestart": bool(stand), "planner": {k: (stand or planner(beheer))[k] for k in
                                                                    ("reden", "wachtrij", "achterstand", "budget")}}
        if not stand:
            raise RuntimeError("de batch startte niet met MediaGuard vrij")
        fase = "streams"
        meet = subprocess.Popen(["docker", "exec", "-u", "0:0", server.container_id, PYTHON, "-I", "-c", MEET,
                                 "tegen" if args.tegenproef else "echt", "15"], stdout=subprocess.PIPE, text=True)
        try:
            gereed = meet.stdout.readline().strip() if meet.stdout else ""
            if gereed != "gereed":
                raise RuntimeError(f"meetproces: {gereed or 'geen antwoord'}")
            starts = []
            for i, soort in enumerate(("direct", "transcode", "direct", "transcode")):
                toestel_id = f"jl-belasting-{i}-{uuid.uuid4().hex[:6]}"
                stroom = Stroom(Sessie(server, BEHEER, wachtwoord, f"Belastingtoestel-{i}", toestel_id), toestel_id, item, soort, stop)
                begin_t = time.monotonic()
                if i > 0:
                    stil = subprocess.Popen(["docker", "exec", "-u", "0:0", server.container_id, PYTHON, "-I", "-c", STIL,
                                             str(GRENS_S)], stdout=subprocess.PIPE, text=True)
                stroom.bereid()
                stroom.start()
                streams.append(stroom)
                if i == 0:
                    regel = meet.stdout.readline().strip() if meet.stdout else ""
                    pauze = round(float(regel.split()[1]) - begin_t, 4) if regel.startswith("stil ") else None
                    starts.append({"stream": i + 1, "soort": soort, "batch_liep": True, "pauze_s": pauze,
                                   **({} if pauze is not None else {"fout": regel or "geen_antwoord"})})
                else:
                    regel = stil.stdout.readline().strip() if stil.stdout else ""
                    stil.wait()
                    stil_s = round(max(0.0, float(regel.split()[1]) - begin_t), 4) if regel.startswith("stil ") else None
                    starts.append({"stream": i + 1, "soort": soort, "batch_liep": False, "pauze_s": stil_s,
                                   **({} if stil_s is not None else {"fout": regel or "geen_antwoord"})})
                print(json.dumps(starts[-1]), flush=True)
                time.sleep(8)
            run["starts"] = starts
        finally:
            meet.kill()
            meet.wait()
        fase = "streamfase"
        schrijf_mg(proefmap / "mediaguard", bezet=True)
        begin = len(regels)
        eind = time.monotonic() + args.stroom_s
        budget = []
        while time.monotonic() < eind and any(s.is_alive() for s in streams):
            for s in streams:
                s.voortgang()
            stand = planner(beheer)
            budget.append({"reden": stand["reden"], "lopend": bool(stand["wachtrij"]["lopend"]),
                           "software_transcodes": stand["software_transcodes"], "sessies": stand["sessies"]})
            time.sleep(5)
        tijdens = regels[begin:]
        run["streamfase"] = {
            "seconden": args.stroom_s, "mediaguard": "A310-lane bezet (gpu running=1) vanaf 5 s na de vierde start",
            "planner": budget[-3:], "sessies_max": max((b["sessies"] for b in budget), default=None),
            "software_transcodes_max": max((b["software_transcodes"] for b in budget), default=None),
            # Seconden waarin een tool van de werker liep terwijl MediaGuard de A310-lane bezet meldde (moet 0 zijn).
            "batch_taken_bij_bezet": sum(1 for r in tijdens if r["batch"]["tools_actief"]),
            "zwaar_toegestaan_bij_bezet": sum(1 for b in budget if b["reden"] in ("vrij", "beheerder_nu")),
            "live_transcodes_max": max((r["transcodes"] for r in tijdens), default=None),
        }
        fase = "groepspauze"
        try:
            run["groepspauze"] = groepspauze(server, beheer, streams, proefmap, regels, args.groepspauze_s)
        except Exception as fout:  # noqa: BLE001 - alleen het fouttype; de rest van de run blijft meetbaar
            run["groepspauze"] = {"fout": f"{type(fout).__name__}: {str(fout)[:200]}"}
        stop.set()
        for s in streams:
            s.join(timeout=30)
            s.stoppen()
        logs = transcodelogs(server)
        uitslag = []
        tc = iter(logs)
        for i, s in enumerate(streams):
            rij = {"stream": i + 1, "soort": s.soort, **s.speler.als_dict(), "fout": s.fout}
            if s.soort == "transcode":
                rij.update(next(tc, {"encoder": "geen_log"}))
            uitslag.append(rij)
        run["streams"] = uitslag
        run["transcodelogs"] = len(logs)
    except Exception as fout:  # noqa: BLE001 - alleen fase en fouttype in het rapport
        run.update({"fout": f"{fase}: {type(fout).__name__}: {str(fout)[:300]}"})
        print(f"belastingtest run {nummer}: {fase} onderbroken ({type(fout).__name__}: {str(fout)[:200]})", flush=True)
    finally:
        stop.set()
        if monster:
            monster.kill()
            monster.wait()
        if regels:
            eerste, laatste = regels[0], regels[-1]
            duur = laatste["t"] - eerste["t"]
            kernen = [(b["cpu_usec"] - a["cpu_usec"]) / 1e6 / (b["t"] - a["t"]) for a, b in zip(regels, regels[1:], strict=False)
                      if b["t"] > a["t"]]
            run["piek"] = {"cgroup_bytes": max(r["cgroup_piek_bytes"] or r["cgroup_bytes"] for r in regels),
                           "server_rss_bytes": max((r["server_rss_bytes"] or 0) for r in regels),
                           "kernen": round(max(kernen), 2) if kernen else None,
                           "kernen_gemiddeld": round((laatste["cpu_usec"] - eerste["cpu_usec"]) / 1e6 / duur, 2) if duur else None}
            run["batch_piek"] = {"processen": max(r["batch"]["processen"] for r in regels),
                                 "threads": max(r["batch"]["threads"] for r in regels),
                                 "rss_bytes": max(r["batch"]["rss_bytes"] for r in regels)}
            run["oom_kills"] = max(r["oom_kill"] for r in regels)
        if server.container_id and beheer:
            try:
                stand = planner(beheer)
                meting = stand["wachtrij"].get("meting") or {}
                # shortcut: "kernen" is de eindmeting van de planner (batch dan gepauzeerd), geen piek; de grens zelf
                # is de affiniteit van 2 kernen. Upgrade: CPU-tijd van de nice-19-processen in BEMONSTER meten.
                run["batch_piek"] = {**run.get("batch_piek", {}), "planner_meting": meting,
                                     "kernen": meting.get("kernen_bezig")}
            except Exception as fout:  # noqa: BLE001 - de server antwoordt niet meer (bijvoorbeeld na een OOM-kill)
                run["batch_piek"] = {**run.get("batch_piek", {}), "planner_meting": f"onleesbaar ({type(fout).__name__})"}
        if server.container_id:
            staat = docker("inspect", "-f", "{{.State.OOMKilled}} {{.State.Running}}", server.container_id, check=False).stdout.split()
            run["oom_killed"] = bool(staat) and staat[0] == "true"
            run["container_liep_nog"] = bool(staat) and staat[1] == "true"
        if oom:
            oom.klaar.set()
            oom.join(timeout=5)
            run["oom_kills"] = max(run.get("oom_kills", 0), oom.oom_kill)
            run["oom_onbekend"] = not oom.gelezen and not regels
        else:
            run["oom_onbekend"] = True
        if server.container_id:
            uitvoer = docker("logs", server.container_id, check=False)
            run["logregels"] = [r for r in ((uitvoer.stdout or "") + (uitvoer.stderr or "")).splitlines()
                                if "Jelly Leon planner" in r or "Belastingproef" in r or "OutOfMemory" in r][-10:]
        server.ruim_op()
        run["belasting_na"] = belasting()
        run["niet_gehaald"] = oordeel(run)
        docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/rm", "-v", f"{werk}:/werk", args.image,
               "-rf", f"/werk/{map_.name}", check=False)
    return run


def validatie(geslaagd: bool, niet_uitgevoerd: list[str]) -> str:
    if not geslaagd:
        return "Sim-mislukt"
    return "Sim-getest" if niet_uitgevoerd else "Sim-geslaagd"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0], epilog=__doc__.split("\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="Jelly Leon-image (lokaal gebouwd) met de plugin van deze commit")
    parser.add_argument("--proef-dll", required=True, type=Path, help=f"pad naar {PROEF_DLL} (Release-build, niet uit de image)")
    parser.add_argument("--werkmap", required=True, type=Path, help="map voor servers en media (wordt na afloop gewist)")
    parser.add_argument("--rapport", required=True, type=Path, help="JSON-rapport")
    parser.add_argument("--runs", type=int, default=3, help="aantal runs (JLT-66: minstens 3)")
    parser.add_argument("--geheugen", default="4g", help="--memory van de container (manifest: 4096 MiB)")
    parser.add_argument("--cpus", default="4", help="--cpus van de container (manifest: 4)")
    parser.add_argument("--stroom-s", type=int, default=90, help="hoe lang de vier streams samen lopen na de laatste start")
    parser.add_argument("--bestanden", type=int, default=4, help="aantal lange films voor de achterstand")
    parser.add_argument("--uren", type=float, default=2.0, help="lengte van elke lange film in uren")
    parser.add_argument("--tegenproef", action="store_true", help="negatieve proef: pauze uitgezet in de testopstelling (SIGCONT)")
    parser.add_argument("--groepspauze-s", type=int, default=30, help="duur van de Watch Together-groepspauze (deel C)")
    parser.add_argument("--stap", default="S-G2-50", help="stap-ID in het rapport en de containernaam")
    args = parser.parse_args()
    if args.runs < 1:
        parser.error("minstens 1 run")
    if not args.proef_dll.is_file():
        parser.error(f"{args.proef_dll} ontbreekt")
    if not Path(RENDER).exists():
        parser.error(f"{RENDER} ontbreekt: geen QSV-transcode mogelijk")
    werk = Path(tempfile.mkdtemp(prefix="jl-belasting-", dir=args.werkmap)).resolve()
    labels = json.loads(docker("image", "inspect", "-f", "{{json .Config.Labels}}", args.image).stdout or "{}") or {}
    rapport: dict[str, Any] = {
        "stap": args.stap, "test": "JLT-66", "werkpakket": "B03-018 (e)", "image": args.image,
        "image_id": docker("image", "inspect", "-f", "{{.Id}}", args.image).stdout.strip(),
        "commit": labels.get("org.opencontainers.image.revision"), "grens_pauze_s": GRENS_S, "runs_gevraagd": args.runs,
        "opstelling": {"geheugen": args.geheugen, "cpus": args.cpus, "render": RENDER, "qsv": "profiel stock-best",
                       "streams": ["Direct Play", "QSV-transcode", "Direct Play", "QSV-transcode"], "stroom_s": args.stroom_s,
                       "mediaguard": "simulator via de proefassembly; A310-lane bezet (gpu running=1) in deel A en de streamfase",
                       "tegenproef": args.tegenproef,
                       "groepspauze": f"stream 1 en 2 in een Watch Together-groep, {args.groepspauze_s} s pauze met "
                                      "MediaGuard vrij, daarna hervatten"},
        "niet_uitgevoerd": NIET_UITGEVOERD,
        "proefassembly_in_image": niet_in_image(args.image),
    }
    runs = []
    try:
        rapport["media"] = maak_media(args.image, werk / "media", args.bestanden, args.uren, max(600, args.stroom_s + 300))
        for nummer in range(1, args.runs + 1):
            runs.append(run_een(args, nummer, werk / "media", werk))
            print(f"belastingtest run {nummer}: niet gehaald {runs[-1]['niet_gehaald'] or 'niets'}", flush=True)
    finally:
        docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/rm", "-v", f"{werk}:/werk", args.image,
               "-rf", "/werk/media", check=False)
        shutil.rmtree(werk, ignore_errors=True)
        rapport["runs"] = runs
        rapport["samenvatting"] = samenvatting(runs) if runs else None
        geslaagd = bool(runs) and len(runs) == args.runs and not rapport["proefassembly_in_image"] and \
            all(not r["niet_gehaald"] for r in runs)
        rapport["geslaagd"] = geslaagd
        # V-098: met een niet uitgevoerd acceptatiedeel nooit Sim-geslaagd, alleen Sim-getest (§11, ADR-0028).
        rapport["validatie"] = validatie(geslaagd, rapport["niet_uitgevoerd"])
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps(rapport, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    s = rapport["samenvatting"] or {}
    print(f"belastingtest: {s.get('geslaagd', 0)}/{args.runs} runs geslaagd, niet gehaald {s.get('niet_gehaald')}, "
          f"OOM-kills {s.get('oom_kills')} (runs met OOM {s.get('runs_met_oom')}), "
          f"piek {s.get('geheugen_piek_bytes')} B, {s.get('cpu_kernen_piek')} kernen, "
          f"validatie {rapport['validatie']}")
    return 0 if rapport["geslaagd"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
