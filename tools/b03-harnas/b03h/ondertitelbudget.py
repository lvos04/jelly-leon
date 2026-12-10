"""JLT-28: budget en pauzeregels van F3 (synchroniseren en vertalen) in een exclusief meetslot (S-P5-115, G-18/G-23).

    python -m b03h ondertitelbudget --image jelly-leon:poort [--runs 3] [--uit docs/platform-v2/test-evidence/jlt-28-ondertitelbudget.json]

Neemt zelf ``stack.lock`` (niet met flock ervoor starten). Volgorde afwisselend en gebalanceerd (``meetslot.ab_volgorde``):
stock, Jelly Leon, Jelly Leon, stock, … Elke run krijgt een verse wegwerpserver (1200 MiB geheugen, zoals de pauzemeting
B03-018 c: dan pauzeert ook het beheerdersverzoek "nu" bij een kijksessie), dezelfde bibliotheek alleen-lezen op
``/media/films`` en de rendernode als die er is (om "0 GPU door F3" echt te kunnen toetsen). Een run boven de lastgrens
(``meetslot.beoordeel``) is ongeldig, telt niet mee en wordt herhaald.

Bibliotheek (lokaal corpus, harde links in de werkmap): Tears of Steel (12 min, ``TOS-en.srt``) en Pioneer One E01–E06 met
hun Engelse ondertitel als ``<video>.en.srt``. Sintel ontbreekt: het corpus heeft geen Engelse ondertitel bij Sintel.

Stockrun: de stockserver met dezelfde bibliotheek, na de scan een vast meetvenster stil (CPU van de container = nulmeting).
Jelly Leon-run: module subtitles en devices aan, vertaalmotor = MOCK, GEEN ECHTE MOTOR (``machinevertaling.Motor``), per
item een vertaaltaak. Dan:
  (f) negatief: een actieve Direct Play-sessie, de taken in de wachtrij en "nu" gevraagd: 45 s lang mag geen vertaalbatch bij
      de motor aankomen en geen werkertool lopen. Daarna stopt de sessie en moet de wachtrij vanzelf verder lopen (hervatten).
  (p) pauze midden in het werk: zodra een werkertool loopt een sessie: binnen 5 s staan alle werkertools stil (toestand T)
      en komt er 20 s geen vertaalbatch bij; na het stoppen lopen ze weer.
Gemeten met een bemonsteraar in de container (uid 568, elke 0,2 s ``/proc``): per werkerproces CPU (utime+stime), piek-RSS
(VmHWM), gelezen bytes (rchar, logisch, dus inclusief paginacache: bovengrens), argumenten (``-hwaccel``/qsv/vaapi) en open
``/dev/dri``; plus de cgroup-CPU van de hele container (``meetslot.run``). CPU-budget = de cgroup-CPU van de Jelly Leon-
container over het F3-venster (bovengrens: de server zelf telt mee), daarnaast netto min de stocknulmeting per seconde.
"""

from __future__ import annotations

import argparse
import json
import os
import statistics
import subprocess
import time
import uuid
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from . import machinevertaling as mv
from . import meetslot
from .corpus import CORPUS
from .stock import STOCK_IMAGE, WERK, StockServer, docker

REPO = Path(__file__).resolve().parents[3]
PYTHON = "/opt/jelly-leon/python/bin/python3"
GEHEUGEN = "1200m"
GRENS_CPU_MIN_PER_UUR = 2.0
GRENS_RSS = 1024 ** 3
GRENS_LEES = 2.1
GRENS_PAUZE_S = 5.0
ITEMS = {  # naam -> (video onder het corpus, Engelse ondertitel onder het corpus)
    "tos": ("bron/blender/tos/uitgepakt/tears_of_steel_1080p.mov", "bron/blender/tos/subs/TOS-en.srt"),
    "pioneer-e01": ("bron/pioneer-one/Pioneer.One.S01E01.720p.x264-VODO.mp4",
                    "bron/pioneer-one/subs/S01E01.en.Pioneer_One_-_01x01_-_Episode_1.REDUX.English.updated.Addic7ed.com.srt"),
    **{f"pioneer-e0{n}": (f"bron/pioneer-one/Pioneer.One.S01E0{n}.720p.x264-VODO.mp4",
                          f"bron/pioneer-one/subs/S01E0{n}.en.English.updated.Addic7ed.com.srt") for n in range(2, 7)},
}
TOOLS = ("ffmpeg", "ffprobe", "ffsubsync", "ffs")

# Bemonsteraar in de container (uid 568): stopt zodra /cache/jlt28-stop bestaat, schrijft dan één JSON-regel.
BEMONSTER = r'''
import json, os, time
HZ = os.sysconf("SC_CLK_TCK"); TOOLS = ("ffmpeg", "ffprobe", "ffsubsync", "ffs")
p = {}; max_items = 0; max_tools = 0; monsters = 0
def soort(op):
    namen = [os.path.basename(a) for a in op[:3]]
    if any(n in TOOLS for n in namen) or any(a.endswith(("/ffsubsync", "/ffs")) or "ffsubsync" in a for a in op[:3]): return "tool"
    if "jl_werker" in op: return "werker"
    return None
while not os.path.exists("/cache/jlt28-stop"):
    nu = time.time(); items = set(); tools = 0
    for naam in os.listdir("/proc"):
        if not naam.isdigit(): continue
        try:
            with open(f"/proc/{naam}/cmdline", "rb") as f: op = [d.decode(errors="replace") for d in f.read().split(b"\0") if d]
            s = soort(op)
            if not s: continue
            with open(f"/proc/{naam}/stat") as f: st = f.read().rsplit(")", 1)[1].split()
            with open(f"/proc/{naam}/status") as f: hwm = next((int(r.split()[1]) for r in f if r.startswith("VmHWM")), 0)
            io = {}
            with open(f"/proc/{naam}/io") as f:
                for r in f: k, v = r.split(":"); io[k] = int(v)
            dri = any(os.readlink(f"/proc/{naam}/fd/{fd}").startswith("/dev/dri") for fd in os.listdir(f"/proc/{naam}/fd"))
        except (OSError, StopIteration, ValueError):
            continue
        sleutel = f"{naam}:{st[19]}"
        r = p.setdefault(sleutel, {"soort": s, "arg": op[:40], "eerst": nu, "standen": []})
        r.update({"laatst": nu, "cpu_s": (int(st[11]) + int(st[12])) / HZ, "kind_cpu_s": (int(st[13]) + int(st[14])) / HZ,
                  "hwm_kib": max(hwm, r.get("hwm_kib", 0)), "rchar": io.get("rchar", 0), "read_bytes": io.get("read_bytes", 0),
                  "dri": r.get("dri", False) or dri})
        if st[0] not in r["standen"]: r["standen"].append(st[0])
        if s == "tool" and st[0] != "T":
            tools += 1; items.update(a for a in op if a.startswith("/media/"))
    max_items = max(max_items, len(items)); max_tools = max(max_tools, tools); monsters += 1
    time.sleep(0.2)
piek = None
try:
    with open("/sys/fs/cgroup/memory.peak") as f: piek = int(f.read())
except OSError: pass
print(json.dumps({"processen": p, "max_items_tegelijk": max_items, "max_lopende_tools": max_tools, "monsters": monsters,
                  "cgroup_memory_peak": piek}))
'''

# Standen van de werkertools nu (voor de pauzeproeven): lijst van (pid, toestand).
STANDEN = r'''
import json, os
uit = []
for naam in os.listdir("/proc"):
    if not naam.isdigit(): continue
    try:
        with open(f"/proc/{naam}/cmdline", "rb") as f: op = [d.decode(errors="replace") for d in f.read().split(b"\0") if d]
        if not any(os.path.basename(a) in ("ffmpeg", "ffprobe", "ffsubsync", "ffs") or "ffsubsync" in a for a in op[:3]): continue
        with open(f"/proc/{naam}/stat") as f: uit.append([int(naam), f.read().rsplit(")", 1)[1].split()[0]])
    except OSError: pass
print(json.dumps(uit))
'''


def log(tekst: str) -> None:
    print(f"[{time.strftime('%H:%M:%S')}] {tekst}", flush=True)


def bibliotheek(doel: Path) -> dict[str, dict[str, Any]]:
    """Harde links (zelfde bestandssysteem als het corpus) in ``doel/<naam>/``; het corpus zelf blijft onaangeroerd."""
    uit = {}
    for naam, (video, sub) in ITEMS.items():
        bron, srt = CORPUS / video, CORPUS / sub
        if not bron.exists() or not srt.exists():
            raise FileNotFoundError(f"corpusbestand ontbreekt voor {naam}")
        m = doel / naam
        m.mkdir(parents=True, exist_ok=True)
        for b, d in ((bron, m / f"{naam}{bron.suffix}"), (srt, m / f"{naam}.en.srt")):
            if not d.exists():
                os.link(b, d)
        uit[naam] = {"video": video, "ondertitel": sub, "bytes": bron.stat().st_size, "pad": f"/media/films/{naam}/{naam}{bron.suffix}"}
    return uit


def speelduur(image: str, media: Path, items: dict[str, dict[str, Any]]) -> None:
    for naam, it in items.items():
        r = docker("run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "-v", f"{media}:/media/films:ro",
                   "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffprobe", image, "-v", "error", "-show_entries", "format=duration",
                   "-of", "csv=p=0", it["pad"])
        it["duur_s"] = round(float(r.stdout.strip()), 1)
        log(f"{naam}: {it['duur_s'] / 60:.1f} min, {it['bytes'] / 1e6:.0f} MB")


def tool_standen(server: StockServer) -> list[list[Any]]:
    r = docker("exec", "-u", "568:568", server.naam, PYTHON, "-I", "-c", STANDEN, check=False)
    return json.loads(r.stdout.strip() or "[]")


class Sessie:
    """Een Direct Play-sessie zoals een client haar meldt (start, voortgang elke 10 s door de aanroeper, stop)."""

    def __init__(self, server: StockServer, item: str) -> None:
        assert server.jf
        self.api = server.jf.a
        self.basis = {"ItemId": item, "MediaSourceId": item, "PlaySessionId": f"jlt28-{uuid.uuid4().hex[:8]}",
                      "PlayMethod": "DirectPlay", "CanSeek": True}

    def start(self) -> None:
        self.api.doe("POST", "/Sessions/Playing", body={**self.basis, "PositionTicks": 0})

    def voortgang(self, sec: float) -> None:
        self.api.doe("POST", "/Sessions/Playing/Progress", body={**self.basis, "PositionTicks": int(sec * 1e7)})

    def stop(self, sec: float) -> None:
        self.api.doe("POST", "/Sessions/Playing/Stopped", body={**self.basis, "PositionTicks": int(sec * 1e7)})


def planner(server: StockServer) -> dict[str, Any]:
    assert server.jf
    return server.jf.a.doe("GET", "/media/v1/planner")


def wachtrij_leeg(stand: dict[str, Any]) -> bool:
    w = stand.get("wachtrij") or {}
    return not w.get("lopend") and not (w.get("wachtend") or w.get("aantal") or 0)


def stockrun(media: Path, venster: float) -> dict[str, Any]:
    server = StockServer("jlt28-stock", koppelingen={"/media/films": "."}, corpus=media, geheugen=GEHEUGEN).start()
    try:
        server.inrichten([("Films", "movies", ["/media/films"])])
        time.sleep(10)  # nawerk van de scan laten zakken; daarna het stille venster
        with meetslot.run("stock", 0, containers=[server.container_id]) as last:
            time.sleep(venster)
        return {"image_id": server.digest(), "last": last.als_dict(), "cpu_s": last.cpu["container_kernen"] * last.cpu["duur_s"]}
    finally:
        server.verwijder()


def jlrun(image: str, media: Path, items: dict[str, dict[str, Any]], motor: mv.Motor, timeout: float) -> dict[str, Any]:
    server = StockServer("jlt28-jl", image=image, koppelingen={"/media/films": "."}, corpus=media, geheugen=GEHEUGEN, fork=True,
                         omgeving={"JELLY_LEON_ONTWIKKELMACHINE": "1"}).start()
    uit: dict[str, Any] = {"image_id": server.digest(), "gpu_in_container": server.gpu}
    bemonsteraar: subprocess.Popen[str] | None = None
    try:
        server.inrichten([("Films", "movies", ["/media/films"])])
        assert server.jf
        api = server.jf.a
        mv.zet_module(api, "devices")  # de budgetbeslisser leest live-transcodes via devices; uit = onbekend = geen batch
        _, stand = mv.stel_motor_in(api, motor)
        uit["motorstand"] = stand.get("availability")
        ids = {Path(i["Path"]).parent.name: i["Id"] for i in server.jf.items()}
        if set(ids) != set(items):
            raise RuntimeError(f"bibliotheek onvolledig: {sorted(ids)}")
        bemonsteraar = subprocess.Popen(["docker", "exec", "-u", "568:568", server.naam, PYTHON, "-I", "-c", BEMONSTER],
                                        stdout=subprocess.PIPE, text=True)
        # (f) negatief: actieve sessie, taken in de wachtrij, "nu" gevraagd.
        sessie = Sessie(server, ids["pioneer-e01"])
        sessie.start()
        taken = {n: api.doe("POST", f"/media/v1/subtitles/items/{iid}/jobs", body={"mode": "translate"}, headers=mv.kop(),
                            verwacht=(202,))["job_id"] for n, iid in ids.items()}
        status, ruw, _ = api.ruw("POST", "/media/v1/planner/nu", headers=mv.kop())
        b0, lopend, t0 = motor.batches(), [], time.monotonic()
        while time.monotonic() - t0 < 45:
            lopend += [s for s in tool_standen(server) if s[1] != "T"]
            sessie.voortgang(time.monotonic() - t0)
            time.sleep(2)
        f = {"nu_tijdens_sessie": {"status": status, "reden": (json.loads(ruw).get("details") or {}).get("reason") if ruw else None},
             "batches_tijdens_sessie": motor.batches() - b0, "lopende_tools_tijdens_sessie": len(lopend),
             "planner_redenen": planner(server).get("redenen")}
        sessie.stop(45)
        t_stop = time.monotonic()
        mv.start_nu(api)
        with meetslot.run("jelly-leon", 0, containers=[server.container_id]) as last:
            t_f3 = time.monotonic()
            hervat = None
            while hervat is None and time.monotonic() - t_stop < 300:
                if motor.batches() > b0 or any(s[1] != "T" for s in tool_standen(server)):
                    hervat = round(time.monotonic() - t_stop, 1)
                time.sleep(0.5)
            f.update({"hervat_na_s": hervat, "ok": f["batches_tijdens_sessie"] == 0 and not lopend and hervat is not None})
            uit["negatief_f"] = f
            # (p) pauze midden in het werk.
            p: dict[str, Any] = {}
            while time.monotonic() - t_f3 < timeout and not p:
                if any(s[1] != "T" for s in tool_standen(server)):
                    sessie = Sessie(server, ids["tos"])
                    sessie.start()
                    begin, stil = time.monotonic(), None
                    while time.monotonic() - begin < 15 and stil is None:
                        if all(s[1] == "T" for s in tool_standen(server)):
                            stil = round(time.monotonic() - begin, 2)
                        time.sleep(0.2)
                    b1 = motor.batches()
                    time.sleep(20)
                    standen_tijdens = tool_standen(server)
                    p = {"stil_na_s": stil, "batches_tijdens_pauze": motor.batches() - b1, "standen_tijdens": standen_tijdens}
                    sessie.stop(35)
                    begin = time.monotonic()
                    while time.monotonic() - begin < 120 and "hervat_na_s" not in p:
                        if any(s[1] != "T" for s in tool_standen(server)) or not tool_standen(server):
                            p["hervat_na_s"] = round(time.monotonic() - begin, 2)
                        time.sleep(0.5)
                    p["ok"] = stil is not None and stil <= GRENS_PAUZE_S and p["batches_tijdens_pauze"] == 0 \
                        and all(s[1] == "T" for s in standen_tijdens) and "hervat_na_s" in p
                time.sleep(0.5)
            uit["pauze_p"] = p or {"ok": None, "reden": "geen werkertool gezien om te pauzeren"}
            # Tot alle vertaaltaken klaar zijn en de wachtrij leeg is.
            klaar: dict[str, dict[str, Any]] = {}
            while time.monotonic() - t_f3 < timeout:
                for n, job in taken.items():
                    if n not in klaar:
                        s = api.doe("GET", f"/media/v1/subtitles/jobs/{job}")
                        if s["status"] in ("done", "failed"):
                            klaar[n] = {"status": s["status"], "klaar_na_s": round(time.monotonic() - t_f3, 1),
                                        "vertaling": {k: (s.get("translation") or {}).get(k) for k in ("status", "reason", "quality_score")},
                                        "fout": (s.get("error") or {}).get("code")}
                if len(klaar) == len(taken) and wachtrij_leeg(planner(server)):
                    break
                time.sleep(2)
            uit["f3_venster_s"] = round(time.monotonic() - t_f3, 1)
        uit["last"] = last.als_dict()
        uit["cpu_s"] = last.cpu["container_kernen"] * last.cpu["duur_s"]
        uit["vertaaltaken"] = klaar
        uit["volledig"] = len(klaar) == len(taken)
        uit["planner_eind"] = {k: planner(server).get(k) for k in ("wachtrij", "achterstand", "leesfouten", "redenen")}
        uit["motor_batches"] = motor.batches()
    finally:
        if bemonsteraar:
            docker("exec", "-u", "568:568", server.naam, "touch", "/cache/jlt28-stop", check=False)
            try:
                regel = bemonsteraar.communicate(timeout=30)[0].strip().splitlines()
                uit["bemonstering"] = json.loads(regel[-1]) if regel else None
            except (subprocess.TimeoutExpired, ValueError):
                bemonsteraar.kill()
                uit["bemonstering"] = None
        server.verwijder()
    return uit


def per_item(bemonstering: dict[str, Any], items: dict[str, dict[str, Any]]) -> dict[str, dict[str, Any]]:
    """Werkertools per item (op het mediapad in de argumenten): CPU, piek-RSS, gelezen bytes, wandtijd, GPU-tekens."""
    uit: dict[str, dict[str, Any]] = {}
    for naam, it in items.items():
        procs = [p for p in bemonstering["processen"].values() if p["soort"] == "tool" and any(it["pad"] in a for a in p["arg"])]
        rchar = sum(p["rchar"] for p in procs)
        uit[naam] = {"tools": len(procs), "cpu_s": round(sum(p["cpu_s"] + p["kind_cpu_s"] for p in procs), 2),
                     "piek_rss_mib": round(max((p["hwm_kib"] for p in procs), default=0) / 1024, 1),
                     "gelezen_bytes": rchar, "bestandsbytes": it["bytes"], "leesfactor": round(rchar / it["bytes"], 3),
                     "read_bytes_opslag": sum(p["read_bytes"] for p in procs),
                     "wandtijd_s": round(max((p["laatst"] for p in procs), default=0) - min((p["eerst"] for p in procs), default=0), 1),
                     "hwaccel_argument": any(any(x in a.lower() for x in ("-hwaccel", "qsv", "vaapi")) for p in procs for a in p["arg"]),
                     "dri_open": any(p["dri"] for p in procs)}
    return uit


def beoordeel(runs: list[dict[str, Any]], items: dict[str, dict[str, Any]]) -> dict[str, Any]:
    jl = [r for r in runs if r["systeem"] == "jelly-leon" and r["geldig"]]
    st = [r for r in runs if r["systeem"] == "stock" and r["geldig"]]
    uren = sum(it["duur_s"] for it in items.values()) / 3600
    stockrate = statistics.mean(r["meting"]["cpu_s"] / r["meting"]["last"]["cpu"]["duur_s"] for r in st) if st else None
    uit: dict[str, Any] = {"speelduur_uren": round(uren, 3), "geldige_runs": {"stock": len(st), "jelly-leon": len(jl)},
                           "stock_cpu_kernen_stil": round(stockrate, 4) if stockrate is not None else None, "per_run": []}
    eisen = []
    for r in jl:
        m = r["meting"]
        bm = m.get("bemonstering") or {"processen": {}}
        items_m = per_item(bm, items)
        werker = [p for p in bm["processen"].values() if p["soort"] == "werker"]
        tools = [p for p in bm["processen"].values() if p["soort"] == "tool"]
        # De werker leest elk mediabestand zelf ook (inventaris); dat is niet per item toe te wijzen, dus bibliotheekbreed:
        # alle gelezen bytes (rchar, inclusief caches, pijpen en sockets) van werker en tools gedeeld door alle mediabytes.
        bovengrens = sum(p["rchar"] for p in werker + tools) / sum(it["bytes"] for it in items.values())
        cpu_bruto = m["cpu_s"]
        cpu_netto = cpu_bruto - (stockrate or 0) * m["last"]["cpu"]["duur_s"]
        rij = {"run": r["run"], "cpu_min_per_uur_bruto": round(cpu_bruto / 60 / uren, 3),
               "cpu_min_per_uur_netto": round(cpu_netto / 60 / uren, 3),
               "werkertools_cpu_min_per_uur": round(sum(i["cpu_s"] for i in items_m.values()) / 60 / uren, 3),
               "piek_rss_tool_mib": round(max((p["hwm_kib"] for p in tools), default=0) / 1024, 1),
               "piek_rss_werker_mib": round(max((p["hwm_kib"] for p in werker), default=0) / 1024, 1),
               "cgroup_memory_peak_mib": round((bm.get("cgroup_memory_peak") or 0) / 1048576, 1),
               "max_leesfactor": max((i["leesfactor"] for i in items_m.values()), default=0),
               "leesfactor_bibliotheek_bovengrens": round(bovengrens, 3),
               "gpu": any(i["hwaccel_argument"] or i["dri_open"] for i in items_m.values()),
               "max_items_tegelijk": bm.get("max_items_tegelijk"), "items": items_m,
               "negatief_f": m.get("negatief_f"), "pauze_p": m.get("pauze_p"), "volledig": m.get("volledig")}
        rij["eisen"] = {
            "cpu_bruto_max_2_min_per_uur": rij["cpu_min_per_uur_bruto"] <= GRENS_CPU_MIN_PER_UUR,
            "rss_max_1_gib_per_taak": max(rij["piek_rss_tool_mib"], rij["piek_rss_werker_mib"]) * 1048576 <= GRENS_RSS,
            "gelezen_max_2_1x": all(i["leesfactor"] <= GRENS_LEES for i in items_m.values() if i["tools"])
            and bovengrens <= GRENS_LEES,
            "alle_items_gesynct_gemeten": all(i["tools"] for i in items_m.values()),
            "geen_gpu": not rij["gpu"],
            "max_1_zware_taak": (bm.get("max_items_tegelijk") or 0) <= 1,
            "negatief_f_geen_start_tijdens_sessie_en_hervat": bool((m.get("negatief_f") or {}).get("ok")),
            "pauze_binnen_5_s_en_hervat": bool((m.get("pauze_p") or {}).get("ok")),
            "alle_vertaaltaken_afgerond": bool(m.get("volledig")),
        }
        eisen.append(all(rij["eisen"].values()))
        uit["per_run"].append(rij)
    uit["alle_eisen"] = bool(eisen) and all(eisen) and len(jl) >= 3 and len(st) >= 3
    return uit


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h ondertitelbudget", description=__doc__.splitlines()[0])
    p.add_argument("--image", required=True, help="de Jelly Leon-image (eindimage)")
    p.add_argument("--runs", type=int, default=3, help="runs per systeem (minstens 3)")
    p.add_argument("--stockvenster", type=float, default=300.0, help="stil meetvenster van de stockrun in seconden")
    p.add_argument("--timeout", type=float, default=2700.0, help="maximale duur van het F3-werk per Jelly Leon-run")
    p.add_argument("--pogingen", type=int, default=3, help="pogingen per run als een run boven de lastgrens uitkomt")
    p.add_argument("--uit", type=Path, default=REPO / "docs/platform-v2/test-evidence/jlt-28-ondertitelbudget.json")
    a = p.parse_args(argv)
    if a.runs < 3:
        p.error("minstens 3 runs per systeem")
    media = WERK / "jlt28-media"
    items = bibliotheek(media)
    speelduur(a.image, media, items)
    runs: list[dict[str, Any]] = []
    begin = datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
    with meetslot.exclusief_slot(bij_wachten=log) as wacht, mv.Motor(a.image) as motor:
        for nummer, systeem in meetslot.ab_volgorde(["stock", "jelly-leon"], a.runs):
            for poging in range(1, a.pogingen + 1):
                meetslot.wacht_op_rust()
                log(f"run {nummer + 1} {systeem}, poging {poging}")
                try:
                    meting = stockrun(media, a.stockvenster) if systeem == "stock" else jlrun(a.image, media, items, motor, a.timeout)
                except Exception as fout:  # noqa: BLE001 - de run telt als mislukt en staat met fouttype in het bewijs
                    meting = {"fout": f"{type(fout).__name__}: {str(fout)[:300]}", "last": {"geldig": False, "reden": "run mislukt"}}
                last = meting.get("last", {})
                geldig = bool(last.get("geldig")) and "fout" not in meting
                runs.append({"run": nummer + 1, "systeem": systeem, "poging": poging, "geldig": geldig,
                             "reden_ongeldig": last.get("reden") or meting.get("fout", ""), "meting": meting})
                log(f"run {nummer + 1} {systeem}: geldig={runs[-1]['geldig']} {runs[-1]['reden_ongeldig']}")
                if runs[-1]["geldig"] or "fout" in meting:
                    break
    oordeel = beoordeel(runs, items)
    document = {"schema": "jelly-leon/jlt-28-ondertitelbudget/1", "begin": begin, "eind": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"),
                "image": a.image, "stock_image": STOCK_IMAGE, "slot_wacht_s": round(wacht, 1), "machine": meetslot.machine(),
                "lastgrens": meetslot.LASTGRENS, "geheugen_container": GEHEUGEN,
                "motor": "MOCK, GEEN ECHTE MOTOR: nagebootste mt-app (b03h/machinevertaling.py); de rekentijd van een echte mt-motor "
                         "zit niet in deze meting (NIET GEVALIDEERD: echte mt-motor en echte NAS)",
                "grenzen": {"cpu_min_per_uur": GRENS_CPU_MIN_PER_UUR, "rss_bytes_per_taak": GRENS_RSS, "leesfactor": GRENS_LEES,
                            "pauze_s": GRENS_PAUZE_S, "gpu": 0, "zware_taken_tegelijk": 1},
                "items": items, "runs": runs, "oordeel": oordeel}
    a.uit.parent.mkdir(parents=True, exist_ok=True)
    a.uit.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    log(f"JLT-28 geschreven: {a.uit}; alle eisen: {oordeel['alle_eisen']}")
    return 0 if oordeel["alle_eisen"] else 1
