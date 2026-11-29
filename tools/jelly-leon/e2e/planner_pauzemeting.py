"""B03-018 deel (c) pauzemeting: hoe snel staat een lopende zware taak stil na het begin van een kijksessie (eis ≤ 5 s).

Eén lokale wegwerpserver uit --image, gestart als root met de standaardrechten (zoals TrueNAS zonder Custom User), met
een synthetische filmbibliotheek alleen-lezen op /media, JELLY_LEON_ONTWIKKELMACHINE=1 (geen MediaGuard: hier geen
stilstand) en --geheugen zo klein dat de cgroup-marge onder 1 GiB blijft (dan pauzeert ook een beheerdersverzoek bij
elke kijksessie). Quality gaat aan en POST /media/v1/planner/nu start de ene wachtrij: zonder dat verzoek wacht de
planner na een kijksessie eerst tien minuten rust af (HervatNaMinuten), wat twintig metingen uren zou kosten.

Per meting: een meetproces in de container wacht tot een tool van de werker (ffmpeg of de meter, nice 19) loopt, de
proef noteert CLOCK_MONOTONIC en meldt POST /Sessions/Playing (Direct Play), en het meetproces noteert wanneer alle tools
van de werker in toestand T staan (twee peilingen na elkaar, 20 ms uit elkaar). Dezelfde kernel, dus dezelfde klok.
Daarna stopt de sessie en wacht de proef tot de taak weer loopt. Een mislukte meting wordt niet overgedaan: het rapport
telt haar. Tegenproef (V-003): één keer houdt een helper de tools met SIGCONT aan de gang (de pauze staat in de
testopstelling uit); dan moet de meting falen. Daarbij de grenzen zoals de planner ze meet (nice, ionice, affiniteit).

Lokaal (S-G1-36):
    flock .lokaal/stack.lock nice -n 10 python3 tools/jelly-leon/e2e/planner_pauzemeting.py --image IMAGE \\
        --werkmap <map> --rapport docs/platform-v2/test-evidence/b03-018-pauzemeting-s-g1-36.json
Alleen testgegevens: een lege wegwerpserver met lavfi-media; niets van de NAS, Emby of een account.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import statistics
import subprocess
import tempfile
import time
import uuid
from ipaddress import IPv4Address
from pathlib import Path
from socket import INADDR_LOOPBACK
from typing import Any

from plugin_proef import Server, Sessie, docker, eerste_beheerder, wacht_klaar
from werker_herhaal import PYTHON, schakel

FFMPEG = "/usr/lib/jellyfin-ffmpeg/ffmpeg"
FILMS = "/media/films"
GRENS_S = 5.0

# Draait in de container als root (leest /proc van 568 en stuurt in de tegenproef SIGCONT); alleen de standaardbibliotheek.
MEET = r'''
import os, signal, sys, threading, time


def tools(alleen_pas=False):
    uit = {}
    for naam in os.listdir("/proc"):
        if not naam.isdigit():
            continue
        try:
            with open(f"/proc/{naam}/stat") as f:
                rest = f.read().rsplit(")", 1)[1].split()
            with open(f"/proc/{naam}/cmdline", "rb") as f:
                opdracht = [d.decode(errors="replace") for d in f.read().split(b"\0") if d]
        except OSError:
            continue
        # Een tool van de werker: nice 19 (geërfd van de stam) en ffmpeg, ffprobe of de meter; nooit de dienst zelf.
        if alleen_pas and not (opdracht and opdracht[0].endswith("/ffmpeg")):
            continue
        if rest[0] != "Z" and int(rest[16]) == 19 and opdracht and (
                opdracht[0].endswith(("/ffmpeg", "/ffprobe")) or any(d.endswith("meter.py") for d in opdracht)):
            uit[int(naam)] = rest[0]
    return uit


def stil():
    # Geen draaiende tool: alles gestopt (T), of de lopende tool eindigde en de gepauzeerde werker startte geen nieuwe.
    # In de tegenproef telt "geen tool" niet: met uitgezet pauzeren had de werker meteen de volgende tool gestart.
    t = tools()
    return (bool(t) or not tegen) and all(s == "T" for s in t.values())


tegen = sys.argv[1] == "tegen"
ADEM = 0.5
# Wacht op de lange ffmpeg-pas, niet op de korte ffprobe: eindigt de tool tijdens de meting, dan lijkt de werker stil.
eind = time.monotonic() + 120
while time.monotonic() < eind and not any(s != "T" for s in tools(alleen_pas=True).values()):
    time.sleep(0.01)
if not any(s != "T" for s in tools(alleen_pas=True).values()):
    print("geen_tool", flush=True)
    raise SystemExit(0)
if tegen:
    def houd_aan():
        while True:
            for pid in tools():
                try:
                    os.kill(pid, signal.SIGCONT)
                except OSError:
                    pass
            time.sleep(0.001)
    threading.Thread(target=houd_aan, daemon=True).start()
print("gereed", flush=True)
eind = time.monotonic() + float(sys.argv[2])
sinds = None
while time.monotonic() < eind:
    nu = time.monotonic()
    if not stil():
        sinds = None
    elif sinds is None:
        sinds = nu
    elif nu - sinds >= ADEM:  # zo lang stil: geen gat tussen twee tools, echt gepauzeerd; gemeld wordt het begin
        print(f"stil {sinds:.6f}", flush=True)
        raise SystemExit(0)
    time.sleep(0.005)
# Welke toolstanden niet stil werden (bv. D: wacht op de schijf); alleen de standletters, geen paden.
print("niet_stil " + "".join(sorted(tools().values())), flush=True)
'''

GRENZEN = r'''
import json, os
def stat(pid):
    with open(f"/proc/{pid}/stat") as f:
        return f.read().rsplit(")", 1)[1].split()
uit = []
for naam in os.listdir("/proc"):
    if naam.isdigit():
        try:
            with open(f"/proc/{naam}/cmdline", "rb") as f:
                op = f.read().split(b"\0")
            if b"jl_werker" in op and (b"stam" in op or b"dienst" in op):
                with open(f"/proc/{naam}/status") as f:
                    kernen = next(r.split(":", 1)[1].strip() for r in f if r.startswith("Cpus_allowed_list"))
                uit.append({"rol": "stam" if b"stam" in op else "dienst", "nice": int(stat(naam)[16]), "kernen": kernen})
        except (OSError, StopIteration):
            pass
print(json.dumps(uit))
'''


class PauzeServer(Server):
    """Start als root met de standaardrechten, met de ontwikkelvlag en een kleine geheugengrens."""

    def start(self) -> dict[str, Any]:
        self.config.mkdir(mode=0o700, parents=True, exist_ok=True)
        (self.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.container_id = docker(
            "create", "--name", self.naam, "--memory", self.geheugen, "--cpus", "4", "-e", "TZ=UTC",
            "-e", "JELLY_LEON_ONTWIKKELMACHINE=1",
            "-p", f"{IPv4Address(INADDR_LOOPBACK)}::8096", "-v", f"{self.config}:/config", "-v", f"{self.map / 'cache'}:/cache",
            "-v", f"{self.media}:/media:ro", self.image).stdout.strip()
        docker("start", self.container_id)
        self.url = f"http://{docker('port', self.container_id, '8096/tcp').stdout.strip()}"
        return wacht_klaar(self.url, timeout=300)


def maak_media(image: str, media: Path, bestanden: int, uren: float) -> list[str]:
    """Films van een klein beeld en uren geluid (lavfi), gemaakt met de ffmpeg van de image; plus één korte kijkfilm."""
    films = media / "films"
    films.mkdir(parents=True)
    opdracht = ["--rm", "--network", "none", "-u", f"{os.getuid()}:{os.getgid()}", "-v", f"{films}:/uit", "--entrypoint", FFMPEG,
                image, "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "color=c=black:s=160x90:r=1",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000"]
    namen = []
    for i in range(bestanden + 1):
        naam = "kijkfilm.mkv" if i == bestanden else f"lang-{i:02d}.mkv"
        duur = 60 if i == bestanden else int(uren * 3600)
        docker("run", *opdracht, "-t", str(duur), "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "flac",
               f"/uit/{naam}", timeout=1800)
        namen.append(naam)
    return namen


def bibliotheek(beheer: Sessie) -> str:
    opties = {"PathInfos": [{"Path": FILMS}], "EnableRealtimeMonitor": False, "SaveLocalMetadata": False, "MetadataSavers": [],
              "EnableChapterImageExtraction": False, "EnableTrickplayImageExtraction": False,
              "TypeOptions": [{"Type": "Movie", "MetadataFetchers": [], "ImageFetchers": []}]}
    beheer.http.doe("POST", "/Library/VirtualFolders", {"name": "Films", "collectionType": "movies", "refreshLibrary": "true"},
                    body={"LibraryOptions": opties})
    eind = time.monotonic() + 300
    opnieuw = time.monotonic() + 30
    while time.monotonic() < eind:
        items = beheer.http.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie", "fields": "Path"})["Items"]
        kijk = next((i["Id"] for i in items if str(i.get("Path", "")).endswith("kijkfilm.mkv")), None)
        if kijk:
            return kijk
        if time.monotonic() > opnieuw:
            # Valt de nieuwe bibliotheek samen met de scan bij het opstarten, dan scant de server haar niet: opnieuw vragen.
            beheer.http.doe("POST", "/Library/Refresh")
            opnieuw = time.monotonic() + 30
        time.sleep(2)
    raise RuntimeError("de bibliotheekscan vond de kijkfilm niet")


def planner(beheer: Sessie) -> dict[str, Any]:
    return beheer.http.doe("GET", "/media/v1/planner")


def meet(server: Server, beheer: Sessie, item: str, ronde: int, tegen: bool) -> dict[str, Any]:
    uit: dict[str, Any] = {"ronde": ronde, "tegenproef": tegen}
    proces = subprocess.Popen(["docker", "exec", "-u", "0:0", server.container_id, PYTHON, "-I", "-c", MEET,
                               "tegen" if tegen else "echt", "15"], stdout=subprocess.PIPE, text=True)
    try:
        regel = proces.stdout.readline().strip() if proces.stdout else ""
        if regel != "gereed":
            uit["fout"] = regel or "meetproces_zonder_antwoord"
            return uit
        sessie = f"jl-pauzemeting-{ronde}-{uuid.uuid4().hex[:8]}"
        basis = {"ItemId": item, "MediaSourceId": item, "PlaySessionId": sessie, "PlayMethod": "DirectPlay", "CanSeek": True}
        begin = time.monotonic()
        beheer.http.doe("POST", "/Sessions/Playing", body={**basis, "PositionTicks": 0})
        gemeld = time.monotonic()
        regel = proces.stdout.readline().strip() if proces.stdout else ""
        stand = planner(beheer)
        uit.update({"melding_s": round(gemeld - begin, 4), "cgroup_marge_bytes": stand["cgroup_marge_bytes"],
                    "plugin_latentie_ms": stand["pauze_latentie_ms"], "redenen": stand["redenen"]})
        if regel.startswith("stil "):
            uit["pauze_s"] = round(float(regel.split()[1]) - begin, 4)
        else:
            uit["fout"], _, standen = (regel or "meetproces_zonder_antwoord").partition(" ")
            uit["standen"] = standen
        uit["sessies"] = stand["sessies"]
        beheer.http.doe("POST", "/Sessions/Playing/Stopped", body={**basis, "PositionTicks": 10_000_000})
        return uit
    finally:
        proces.kill()
        proces.wait()


def wacht_op_taak(beheer: Sessie, wacht: float = 120) -> dict[str, Any]:
    eind = time.monotonic() + wacht
    stand = planner(beheer)
    while time.monotonic() < eind and not (stand["wachtrij"]["lopend"] and stand["zwaar_toegestaan"]):
        time.sleep(0.5)
        stand = planner(beheer)
    return stand


def samenvatting(rondes: list[dict[str, Any]]) -> dict[str, Any]:
    tijden = sorted(r["pauze_s"] for r in rondes if "pauze_s" in r)
    return {
        "metingen": len(rondes), "geslaagd": len(tijden), "mislukt": sum(1 for r in rondes if "pauze_s" not in r),
        "boven_grens": sum(1 for t in tijden if t > GRENS_S),
        "marge_boven_1gib": sum(1 for r in rondes if (r.get("cgroup_marge_bytes") or 0) >= 1024 ** 3),
        "pauze_s": {"min": tijden[0], "mediaan": round(statistics.median(tijden), 4),
                    "p95": tijden[min(len(tijden) - 1, int(round(0.95 * (len(tijden) - 1))))], "max": tijden[-1]} if tijden else None,
    }


def belasting() -> dict[str, Any]:
    een, vijf, vijftien = Path("/proc/loadavg").read_text().split()[:3]
    return {"loadavg": [float(een), float(vijf), float(vijftien)], "cpus": os.cpu_count()}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0], epilog=__doc__.split("\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="Jelly Leon-image met de plugin en de werker van deze stap")
    parser.add_argument("--werkmap", required=True, type=Path, help="map voor de wegwerpserver en de media (wordt na afloop gewist)")
    parser.add_argument("--rapport", required=True, type=Path, help="JSON-rapport met elke meting")
    parser.add_argument("--metingen", type=int, default=25, help="aantal pauzemetingen (minstens 20)")
    parser.add_argument("--bestanden", type=int, default=6, help="aantal lange testfilms")
    parser.add_argument("--uren", type=float, default=3.0, help="lengte van elke testfilm in uren")
    parser.add_argument("--geheugen", default="1200m", help="geheugengrens van de container (marge onder 1 GiB)")
    args = parser.parse_args()
    if args.metingen < 20:
        parser.error("minstens 20 metingen")
    werk = Path(tempfile.mkdtemp(prefix="jl-pauze-", dir=args.werkmap)).resolve()
    server = PauzeServer(werk.name, args.image, werk / "server", werk / "media", geheugen=args.geheugen)
    rapport: dict[str, Any] = {"stap": "S-G1-36", "eis": "B03-018 (c)", "image": args.image, "grens_s": GRENS_S,
                               "geheugen": args.geheugen, "belasting_voor": belasting(), "volledig": False}
    fase = "media"
    try:
        rapport["media"] = {"bestanden": maak_media(args.image, server.media, args.bestanden, args.uren), "uren": args.uren}
        fase = "opstarten"
        server.start()
        rapport["image_id"] = docker("image", "inspect", "-f", "{{.Id}}", args.image).stdout.strip()
        beheer = eerste_beheerder(server, uuid.uuid4().hex)
        item = bibliotheek(beheer)
        fase = "quality aan"
        schakel(beheer, "quality", True)
        # De budgetbeslisser (S-G1-38) leest live-transcodes via module Devices; uit = onbekend = geen batch.
        schakel(beheer, "devices", True)
        fase = "planner nu"
        eind = time.monotonic() + 120
        while True:
            status, ruw, _ = beheer.http.ruw("POST", "/media/v1/planner/nu", headers={"Idempotency-Key": str(uuid.uuid4())})
            if status == 200 or time.monotonic() > eind:
                break
            time.sleep(2)
        rapport["planner_nu"] = {"status": status, "antwoord": json.loads(ruw) if ruw else None}
        stand = wacht_op_taak(beheer)
        rapport["planner_start"] = {k: stand[k] for k in ("op_de_nas", "zwaar_toegestaan", "reden", "wachtrij", "achterstand",
                                                          "cgroup_marge_bytes", "grenzen")}
        rapport["grenzen_werker"] = json.loads(docker("exec", "-u", "0:0", server.container_id, PYTHON, "-I", "-c",
                                                      GRENZEN).stdout.strip().splitlines()[-1])
        fase = "metingen"
        rondes = []
        for ronde in range(1, args.metingen + 1):
            wacht_op_taak(beheer)
            rondes.append(meet(server, beheer, item, ronde, tegen=False))
            print(json.dumps(rondes[-1]), flush=True)
        rapport["rondes"] = rondes
        rapport["samenvatting"] = samenvatting(rondes)
        fase = "tegenproef"
        wacht_op_taak(beheer)
        rapport["tegenproef"] = meet(server, beheer, item, 0, tegen=True)
        print(json.dumps(rapport["tegenproef"]), flush=True)
        eindstand = planner(beheer)
        rapport["planner_eind"] = {k: eindstand[k] for k in ("wachtrij", "achterstand", "leesfouten")}
        rapport["belasting_na"] = belasting()
        s = rapport["samenvatting"]
        meting = (rapport["planner_start"]["wachtrij"] or {}).get("meting") or {}
        rapport["volledig"] = (
            s["geslaagd"] == args.metingen and s["boven_grens"] == 0 and s["marge_boven_1gib"] == 0
            and "pauze_s" not in rapport["tegenproef"] and rapport["tegenproef"].get("fout") == "niet_stil"
            and rapport["planner_start"]["op_de_nas"] is False
            and all(g["nice"] == 19 and g["kernen"] in ("0-1", "0,1") for g in rapport["grenzen_werker"])
            and (not meting or (meting.get("ionice") == "idle" and meting.get("affiniteit") == 2)))
    except Exception as fout:  # noqa: BLE001 - alleen de proefstand en het fouttype in het rapport
        rapport.update({"fase": fase, "fouttype": type(fout).__name__, "foutmelding": str(fout)[:300]})
        print(f"pauzemeting: {fase} onderbroken ({type(fout).__name__})", flush=True)
    finally:
        if server.container_id:
            uitvoer = docker("logs", server.container_id, check=False)
            rapport["werkerregels"] = [r for r in ((uitvoer.stdout or "") + (uitvoer.stderr or "")).splitlines()
                                       if "Analysewerker" in r or "Jelly Leon planner" in r][-20:]
        server.ruim_op()
        docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/rm", "-v", f"{werk}:/werk", args.image,
               "-rf", "/werk/server", "/werk/media", check=False)
        shutil.rmtree(werk, ignore_errors=True)
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps(rapport, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    s = rapport.get("samenvatting") or {}
    print(f"pauzemeting: {s.get('geslaagd', 0)}/{args.metingen} metingen, boven {GRENS_S} s: {s.get('boven_grens')}, "
          f"pauze {s.get('pauze_s')}, tegenproef {rapport.get('tegenproef', {}).get('fout')}, volledig {rapport['volledig']}")
    return 0 if rapport["volledig"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
