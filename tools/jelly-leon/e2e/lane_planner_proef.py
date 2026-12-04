#!/usr/bin/env python3
"""S-G4-03 (B03-063, B03-004 aanvulling F5 delen 1, 3 en 4; JLT-44): de lanewrapper en de laneplanner in de echte
Jelly Leon-image met de Intel-iGPU van de ontwikkelmachine (renderD128). Geen NAS, geen A310 of UHD 770.

Delen, elk een vaste controle in het rapport:

1. ``upstream``: Devices uit (geen D08-bevestiging) → de planner kiest niets; een QSV-transcode loopt via de wrapper
   (argv[0] van ffmpeg is de echte ffmpeg, geen wrapperproces), capabilities meldt ``enforcement: wrapper``.
2. ``planner``: Devices aan en de node met D08 bevestigd als ``uhd770_class`` (topologie ``uhd770_only``) → de planner
   kiest de node: capabilities toont tijdens de transcode ``live_running`` en de werkklasse op die node.
3. ``vol``: meer gelijktijdige transcodes dan de (ongemeten) capaciteit → elke start krijgt zijn segment (0 geweigerd).
4. ``av1``: een AV1-transcode op een node zonder AV1-encode → de planner kiest de node niet (geen ``enc_av1_*`` van de
   planner); upstream beslist zelf.
5. Geen waarschuwing van de afstemming en geen fout van de socket in het serverlog.

Draai achter ``flock <WERKMAP>/.lokaal/stack.lock nice -n 10``. Alleen 127.0.0.1, wegwerpaccount, media alleen-lezen.
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import threading
import time
import uuid
from collections.abc import Callable
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import urljoin

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))
sys.path.insert(0, str(E2E))

from b03h.baseline import _als_web  # noqa: E402
from b03h.corpus import CORPUS  # noqa: E402
from b03h.jfapi import Jellyfin, wacht_klaar  # noqa: E402
from b03h.stock import docker, profiel, vrije_poort  # noqa: E402
from spike_lane import TRANSCODE_PROFIEL, cmdline  # noqa: E402

RENDER = "/dev/dri/renderD128"
ECHTE_FFMPEG = "/usr/lib/jellyfin-ffmpeg/ffmpeg"
WRAPPER = "/usr/lib/jelly-leon/lane/ffmpeg"
PS = 'for p in /proc/[0-9]*; do e=$(readlink "$p/exe" 2>/dev/null) && echo "${p#/proc/} $e"; done'
GEBRUIKER, WACHTWOORD = "jl-laneproef", "jl-laneproef-alleen-lokaal"  # wegwerpaccount in een wegwerpcontainer
BRON = "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4"
AV1_PROFIEL: dict[str, Any] = {
    **TRANSCODE_PROFIEL, "Name": "S-G4-03 AV1",
    "DirectPlayProfiles": [],
    "TranscodingProfiles": [{"Container": "mp4", "Type": "Video", "VideoCodec": "av1", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming"}],
}


class Proef:
    def __init__(self, image: str, werk: Path) -> None:
        self.image = image
        self.werk = werk
        self.naam = f"s-g4-03-laneproef-{uuid.uuid4().hex[:12]}"
        self.poort = vrije_poort()
        self.url = f"http://127.0.0.1:{self.poort}"
        self.jf: Jellyfin | None = None
        self.stappen: list[dict[str, Any]] = []

    def add(self, naam: str, ok: bool, detail: Any) -> bool:
        self.stappen.append({"naam": naam, "ok": bool(ok), "detail": detail})
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {json.dumps(detail, ensure_ascii=False)[:400]}", flush=True)
        return bool(ok)

    def start(self) -> None:
        for sub in ("config", "cache"):
            (self.werk / sub).mkdir(parents=True, exist_ok=True)
            (self.werk / sub).chmod(0o755)
        docker("run", "-d", "--name", self.naam, "-p", f"127.0.0.1:{self.poort}:8096", "--memory", "3g",
               "--device", f"{RENDER}:{RENDER}", "-e", "TZ=UTC", "-e", "JELLY_LEON_FOUT_WACHT=1",
               "-v", f"{self.werk / 'config'}:/config", "-v", f"{self.werk / 'cache'}:/cache",
               "-v", f"{CORPUS / 'bron' / 'jellyfin-testvideos'}:/media/movies/jellyfin-testvideos:ro", self.image)
        wacht_klaar(self.url)
        self.jf = Jellyfin(self.url)
        self.jf.wizard(GEBRUIKER, WACHTWOORD)
        self.jf.bibliotheek("Films", "movies", ["/media/movies"])
        self.jf.scan()
        self.jf.zet_encoding({**profiel("stock-best")["encoding"], "QsvDevice": RENDER})

    def api(self, methode: str, pad: str, body: Any = None, if_match: str | None = None) -> tuple[int, Any, dict[str, str]]:
        assert self.jf
        kop = {"Idempotency-Key": str(uuid.uuid4())}
        if if_match:
            kop["If-Match"] = if_match
        status, inhoud, koppen = self.jf.a.ruw(methode, pad, body=body, headers=kop)
        try:
            data = json.loads(inhoud) if inhoud else None
        except ValueError:
            data = inhoud[:200].decode("utf-8", "replace")
        return status, data, koppen

    def capabilities(self) -> tuple[dict[str, Any], str]:
        status, data, koppen = self.api("GET", "/media/v1/transcode/capabilities")
        if status != 200 or not isinstance(data, dict):
            raise RuntimeError(f"capabilities {status}: {data}")
        return data, koppen.get("ETag") or koppen.get("Etag") or ""

    def start_transcode(self, item: dict[str, Any], profiel_: dict[str, Any]) -> dict[str, Any]:
        """Start één HLS-transcode en haalt het eerste segment op (bewijs dat de start niet geweigerd is)."""
        assert self.jf
        pi = self.jf.playbackinfo(item["Id"], profiel_, extra=_als_web(item))
        url = pi["MediaSources"][0].get("TranscodingUrl")
        if not url:
            return {"segment_status": None, "play_session": pi.get("PlaySessionId"), "fout": "geen TranscodingUrl"}
        _, master, _ = self.jf.a.ruw("GET", url)
        variant = next(r for r in master.decode().splitlines() if r and not r.startswith("#"))
        main_url = urljoin(self.url + url, variant)[len(self.url):]
        _, playlist, _ = self.jf.a.ruw("GET", main_url)
        segment = next((r for r in playlist.decode().splitlines() if r and not r.startswith("#")), None)
        status = self.jf.a.ruw("GET", urljoin(self.url + main_url, segment)[len(self.url):])[0] if segment else None
        return {"segment_status": status, "play_session": pi.get("PlaySessionId")}

    def stop_transcodes(self, sessies: list[str | None]) -> None:
        assert self.jf
        for sessie in sessies:
            self.jf.a.ruw("DELETE", "/Videos/ActiveEncodings", {"deviceId": "jl-b03016-harnas", "playSessionId": sessie})
        for _ in range(40):
            if not [e for e in self.processen().values() if e == ECHTE_FFMPEG]:
                return
            time.sleep(0.5)

    def processen(self) -> dict[int, str]:
        """pid → exe in de container. Als 568: root zonder CAP_SYS_PTRACE kan de exe van de server niet lezen."""
        r = subprocess.run(["docker", "exec", "-u", "568:568", self.naam, "sh", "-c", PS], capture_output=True, text=True, check=False)
        uit = {}
        for regel in r.stdout.splitlines():
            pid, _, exe = regel.partition(" ")
            if pid.isdigit():
                uit[int(pid)] = exe
        return uit

    def waarneem(self, actie: Callable[[], Any], na: float = 0.0) -> tuple[Any, dict[str, Any]]:
        """Voert de actie uit terwijl een tweede draad processen en de lane peilt; een transcode duurt hier enkele seconden."""
        gezien: dict[str, Any] = {"ffmpeg": {}, "wrapper": [], "live_running_max": 0, "work_classes": {}}
        klaar = threading.Event()

        def peil() -> None:
            while not klaar.is_set():
                for pid, exe in self.processen().items():
                    if exe == WRAPPER:
                        gezien["wrapper"].append(pid)
                    if exe == ECHTE_FFMPEG and pid not in gezien["ffmpeg"]:
                        gezien["ffmpeg"][pid] = cmdline(self.naam, pid)
                lane = self.lane()
                gezien["live_running_max"] = max(gezien["live_running_max"], lane.get("live_running") or 0)
                for k, v in (lane.get("work_classes") or {}).items():
                    gezien["work_classes"][k] = max(gezien["work_classes"].get(k, 0), v)

        draad = threading.Thread(target=peil, daemon=True)
        draad.start()
        try:
            uitkomst = actie()
            time.sleep(na)
        finally:
            klaar.set()
            draad.join(timeout=30)
        return uitkomst, gezien

    def node_id(self) -> str:
        caps, _ = self.capabilities()
        return next((n["node_id"] for n in caps.get("nodes") or [] if n.get("render_node") == RENDER), "")

    def lane(self) -> dict[str, Any]:
        """De lane van de bevestigde node (alleen na D08); leeg zonder bevestiging."""
        caps, _ = self.capabilities()
        node = next((n["node_id"] for n in caps.get("nodes") or [] if n.get("render_node") == RENDER), None)
        return next((n for n in caps.get("lanes") or [] if n.get("node_id") == node), {})

    def run(self) -> bool:
        self.start()
        assert self.jf
        items = {Path(i.get("Path") or "").name: i for i in self.jf.items()}
        if not self.add("bibliotheek: bronbestand gevonden", BRON in items, sorted(items)[:20]):
            return False
        bron = items[BRON]

        # 1. upstream: zonder D08-bevestiging kiest de planner niets; de transcode loopt via de wrapper.
        status, data, _ = self.api("PUT", "/media/v1/modules/devices", {"enabled": True}, self.api("GET", "/media/v1/modules")[2].get("ETag"))
        self.add("module Devices aan", status == 200, {"status": status, "fout": data if status != 200 else None})
        caps, _ = self.capabilities()
        self.add("capabilities: enforcement wrapper (wrapper als JELLYFIN_FFMPEG en socket luistert)",
                 caps.get("enforcement") == "wrapper", {"enforcement": caps.get("enforcement"), "topology": caps.get("topology")})
        t, gezien = self.waarneem(lambda: self.start_transcode(bron, TRANSCODE_PROFIEL), na=2)
        argvs = list(gezien["ffmpeg"].values())
        self.add("upstream (geen bevestigde node): segment 200, argv0 = echte ffmpeg (execv), nodepad renderD128",
                 t["segment_status"] == 200 and bool(argvs) and all(a[:1] == [ECHTE_FFMPEG] and any(RENDER in x for x in a) for a in argvs),
                 {"segment": t["segment_status"], "argv0": [a[:1] for a in argvs], "wrapper_exe_gezien": len(gezien["wrapper"])})
        caps, etag = self.capabilities()
        self.add("upstream: zonder D08 geen lane en dus geen toewijzing van de planner", not caps.get("lanes"),
                 {"lanes": caps.get("lanes"), "topology": caps.get("topology")})
        self.stop_transcodes([t["play_session"]])

        # 2. planner: D08-bevestiging als uhd770_class.
        node = self.node_id()
        status, data, _ = self.api("PUT", "/media/v1/transcode/lanes/mapping", {
            "topology": "uhd770_only", "confirm_d08": True,
            "nodes": [{"node_id": node, "pci_slot": node, "render_node": RENDER, "role": "uhd770_class"}],
        }, etag)
        self.add("D08-bevestiging uhd770_only", status == 200, {"status": status, "fout": data if status != 200 else None})
        t, gezien = self.waarneem(lambda: self.start_transcode(bron, TRANSCODE_PROFIEL), na=2)
        argvs = list(gezien["ffmpeg"].values())
        self.add("planner: segment 200 en de transcode staat met werkklasse op de bevestigde node",
                 t["segment_status"] == 200 and gezien["live_running_max"] >= 1 and bool(gezien["work_classes"]),
                 {"segment": t["segment_status"], "live_running_max": gezien["live_running_max"], "work_classes": gezien["work_classes"],
                  "argv0": [a[:1] for a in argvs], "nodepad": all(any(RENDER in x for x in a) for a in argvs) and bool(argvs)})
        self.stop_transcodes([t["play_session"]])

        # 3. vol: meer starts dan de ongemeten capaciteit (1 voor 2160, 2 voor de rest) → geen enkele geweigerd.
        starts, gezien = self.waarneem(lambda: [self.start_transcode(bron, TRANSCODE_PROFIEL) for _ in range(3)], na=2)
        geweigerd = sum(1 for s in starts if s["segment_status"] != 200)
        self.add("alles vol: 3 starts kort na elkaar, 0 geweigerd (boven de capaciteit upstreamgedrag)", geweigerd == 0,
                 {"segmenten": [s["segment_status"] for s in starts], "live_running_max": gezien["live_running_max"],
                  "work_classes": gezien["work_classes"], "ffmpeg_gezien": len(gezien["ffmpeg"])})
        self.stop_transcodes([s["play_session"] for s in starts])

        # 4. AV1: de UHD 770-klasse heeft geen AV1-encode; de planner kiest de node niet.
        t, gezien = self.waarneem(lambda: self.start_transcode(bron, AV1_PROFIEL), na=2)
        av1 = [k for k in gezien["work_classes"] if k.startswith("enc_av1")]
        self.add("AV1: geen enc_av1-toewijzing door de planner op een node zonder AV1-encode", not av1,
                 {"segment": t["segment_status"], "work_classes": gezien["work_classes"], "fout": t.get("fout")})
        self.stop_transcodes([t["play_session"]])

        log = docker("logs", self.naam, check=False)
        tekst = log.stdout + log.stderr
        fouten = [r for r in tekst.splitlines() if "afstemming van de lanes mislukt" in r or "laneverzoek mislukt" in r
                  or ("LanePlanner" in r and "[ERR]" in r) or ("LaneSocket" in r and "[ERR]" in r)]
        self.add("serverlog: geen fout van de afstemming of de socket", not fouten, fouten[:5])
        return all(s["ok"] for s in self.stappen)

    def opruimen(self) -> None:
        docker("rm", "-f", "-v", self.naam, check=False)
        # De datamap is na de start van 568; terug naar de eigen gebruiker via een wegwerpcontainer, dan weg.
        docker("run", "--rm", "--user", "0", "--cap-drop", "ALL", "--cap-add", "CHOWN", "--cap-add", "DAC_OVERRIDE",
               "--security-opt", "no-new-privileges", "--entrypoint", "chown", "-v", f"{self.werk}:/m", self.image,
               "-R", f"{os.getuid()}:{os.getgid()}", "/m", check=False)
        shutil.rmtree(self.werk, ignore_errors=True)


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--image", required=True)
    ap.add_argument("--werkmap", type=Path, required=True)
    ap.add_argument("--rapport", type=Path, required=True)
    args = ap.parse_args(argv)
    if not os.path.exists(RENDER):
        print(f"NIET GEDRAAID: {RENDER} ontbreekt (Intel-iGPU nodig)")
        return 3
    proef = Proef(args.image, args.werkmap / f"laneproef-{uuid.uuid4().hex[:8]}")
    ok = False
    try:
        ok = proef.run()
    except (RuntimeError, OSError, subprocess.SubprocessError, KeyError, StopIteration) as fout:
        proef.add("proef liep door zonder uitzondering", False, repr(fout)[:400])
    finally:
        digest = docker("inspect", "--format", "{{.Image}}", proef.naam, check=False).stdout.strip()
        proef.opruimen()
    args.rapport.write_text(json.dumps({
        "proef": "S-G4-03 lanewrapper en laneplanner in de image (Intel-iGPU, ontwikkelmachine)",
        "datum": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"), "image": args.image, "image_id": digest,
        "uitkomst": "Intel-iGPU-getest" if ok else "mislukt", "stappen": proef.stappen,
        "niet_gevalideerd": "NIET GEVALIDEERD (hardware): echte twee-GPU-opstelling, A310 en UHD 770 (JLT-49, STAPPEN_P6.md)",
    }, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {'alle controles in orde' if ok else 'MISLUKT'} ({sum(s['ok'] for s in proef.stappen)}/{len(proef.stappen)})")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
