"""B03-018 herhaalproef van de werkerbewaker: stop de werker hard terwijl een tool loopt, en meet herstel, wezen en zombies.

Eén lokale wegwerpserver uit --image, gestart als root met de standaardrechten (zoals TrueNAS zonder Custom User): de
start maakt /run/jelly-leon (0700, 568) en de plugin start de werker zodra Quality aan staat. Per herhaling: een tool
(ffmpeg op een FIFO, die nooit eindigt) via de socket, dan SIGKILL op de werkerdienst. Eis per herhaling: binnen
--hersteltijd seconden antwoordt een nieuwe dienst, de tool is weg, geen wees en geen blijvende zombie (een zombie die na
5 s nog niet is opgeruimd; elke zombie staat met naam en ouder in het rapport), en na de laatste herhaling geen enkele
zombie onder PID 1. Zombies met ouder 0 (healthcheck, docker exec: de containerruntime ruimt die op) staan apart in het
rapport en tellen niet mee. Daarbij de weigeringen (root op de socket, 1 MiB + 1, ongeldig bericht, invoer buiten de
eigen mappen, shellteken letterlijk) en een tweede start als Custom User 568 (geen socketmap: de werker start niet en de
planner zegt waarom). Een mislukte herhaling wordt niet overgedaan: het rapport telt haar (V-032). Alleen testgegevens:
een lege wegwerpserver zonder media, niets van de NAS.
"""
from __future__ import annotations

import argparse
import json
import shutil
import statistics
import tempfile
import time
import uuid
from ipaddress import IPv4Address
from pathlib import Path
from socket import INADDR_LOOPBACK
from typing import Any

from plugin_proef import BEHEER, TOESTEL_BEHEER, Server, Sessie, docker, eerste_beheerder, wacht_klaar

PYTHON = "/opt/jelly-leon/python/bin/python3"

# Draait in de container (als 568, of als root voor de weigering), met de python van de image; alleen de standaardbibliotheek.
BINNEN = r'''
import json, os, signal, socket, struct, sys, threading, time
SOCK = "/run/jelly-leon/werker.sock"
KOP = struct.Struct(">I")
FIFO = "/cache/jelly-leon/werkerproef.fifo"
ZOMBIE_WACHT = 5.0


def frame(bericht):
    inhoud = json.dumps(bericht).encode()
    return KOP.pack(len(inhoud)) + inhoud


def lees(s, aantal):
    data = b""
    while len(data) < aantal:
        stuk = s.recv(aantal - len(data))
        if not stuk:
            return None
        data += stuk
    return data


def vraag(ruw, wacht=5.0, open_laten=False):
    with socket.socket(socket.AF_UNIX) as s:
        s.settimeout(wacht)
        s.connect(SOCK)
        s.sendall(ruw)
        try:
            kop = lees(s, 4)
        except ConnectionResetError:
            return None, True
        if kop is None:
            return None, True
        antwoord = json.loads(lees(s, KOP.unpack(kop)[0]))
        if open_laten:  # niet wachten tot de dienst sluit
            return antwoord, False
        try:
            dicht = s.recv(1) == b""
        except (TimeoutError, ConnectionResetError):
            dicht = False
        return antwoord, dicht


def taak(verzoek, wacht, na_stilstand=True):
    # Zonder MediaGuard pauzeert de planner de werker elke 2 s (fail-closed): de proef hervat zelf vlak voor de tool, en
    # probeert opnieuw als een pauze de tool toch stilzette (dan antwoordt hij niet binnen `wacht`).
    antwoord = None, False
    for _ in range(20):
        vraag(frame({"taak": "hervat"}), open_laten=True)
        try:
            antwoord = vraag(frame(verzoek), wacht, open_laten=True)
        except TimeoutError:
            if not na_stilstand:
                return None, False
            continue
        if antwoord[0] != {"fout": "worker_unavailable"}:
            return antwoord
        time.sleep(0.1)
    return antwoord


def pong():
    try:
        return vraag(frame({"taak": "ping"}), 2.0)[0] == {"antwoord": "pong"}
    except OSError:
        return False


def processen():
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
        uit[int(naam)] = (rest[0], int(rest[1]), opdracht)
    return uit


def werker(rol, ps=None):
    ps = processen() if ps is None else ps
    return next((pid for pid, (st, _, op) in ps.items() if st != "Z" and "jl_werker" in op and rol in op), None)


def klaar():
    eind = time.monotonic() + 120
    while time.monotonic() < eind and not pong():
        time.sleep(0.2)
    map_ = os.lstat("/run/jelly-leon")
    sok = os.lstat(SOCK) if os.path.exists(SOCK) else None
    return {"pong": pong(), "map_modus": oct(map_.st_mode & 0o7777), "map_uid": map_.st_uid,
            "socket_modus": oct(sok.st_mode & 0o7777) if sok else None, "stam": werker("stam") is not None,
            "dienst": werker("dienst") is not None}


def negatief():
    uit = {}
    antwoord, dicht = vraag(KOP.pack(1024 * 1024 + 1))
    uit["mib_plus_1"] = antwoord == {"fout": "payload_too_large"} and dicht
    antwoord, dicht = vraag(frame({"taak": "wis"}))
    uit["ongeldig"] = antwoord == {"fout": "validation_error"} and dicht
    merk = "/cache/jelly-leon/werkerproef-merk"
    bron = f"/media/bestaat-niet; touch {merk} $(touch {merk}) `touch {merk}`"
    antwoord, _ = taak({"taak": "gereedschap", "tool": "ffmpeg", "argumenten": ["-i", bron, "-f", "null", "-"]}, 10)
    uit["shellteken_letterlijk"] = isinstance(antwoord, dict) and "klaar" in antwoord and not os.path.exists(merk)
    antwoord, dicht = vraag(frame({"taak": "gereedschap", "tool": "sh", "argumenten": ["-c", "id"]}))
    uit["onbekend_gereedschap"] = antwoord == {"fout": "validation_error"} and dicht
    buiten = ["-i", "/config/data/jellyfin.db", "-f", "null", "-"]
    antwoord, dicht = vraag(frame({"taak": "gereedschap", "tool": "ffmpeg", "argumenten": buiten}))
    uit["invoer_buiten_eigen_mappen"] = antwoord == {"fout": "validation_error"} and dicht
    return uit


def als_root():
    try:
        antwoord, dicht = vraag(frame({"taak": "ping"}))
    except OSError as fout:
        return {"geweigerd": True, "hoe": type(fout).__name__}
    return {"geweigerd": antwoord is None and dicht, "hoe": "gesloten zonder antwoord" if antwoord is None else "antwoord"}


def toestand(pid):
    """(naam, toestand, ouder) uit /proc/<pid>/stat, of None als het proces al weg is."""
    try:
        with open(f"/proc/{pid}/stat") as f:
            t = f.read()
    except OSError:
        return None
    v = t[t.rindex(")") + 2:].split()
    return t[t.index("(") + 1:t.rindex(")")], v[0], int(v[1])


def zombies(wacht=ZOMBIE_WACHT):
    """Elke zombie die na `wacht` s nog dezelfde zombie van dezelfde ouder is, met naam en ouder (V-032).

    Een zombie is een lek als niemand hem opruimt; zo'n zombie blijft, hoe lang de proef ook wacht. Onder CPU-last ruimt
    een ouder op nice 19 (stam, dienst) of de server een kind soms later op dan één vaste momentopname: daarom volgt de
    proef elke zombie tot `wacht` s. De tweede waarde telt de zombies die binnen die tijd wel zijn opgeruimd.

    Ouder 0 betekent: gestart van buiten de container (Docker-healthcheck, `docker exec`). Zo'n proces hangt niet onder
    PID 1, dus geen werker, stam of server kan het opruimen; dat doet de containerruntime (run 771: de healthcheck-`sh`,
    ouder 0, onder CI-last na 5 s nog niet opgeruimd). Een werkerproces heeft binnen de container altijd een ouder
    (verweesd: de stam of PID 1). Die runtimezombies tellen daarom niet mee in de eis; de derde waarde noemt ze wel.
    """
    eerst = {pid: z for pid, z in ((p, toestand(p)) for p in os.listdir("/proc") if p.isdigit()) if z and z[1] == "Z"}
    blijvend, eind = dict(eerst), time.monotonic() + wacht
    while blijvend and time.monotonic() < eind:
        time.sleep(0.1)
        blijvend = {pid: z for pid, z in blijvend.items() if toestand(pid) == z}
    details = [{"pid": int(pid), "naam": naam, "ouder": ouder, "ouder_naam": (toestand(ouder) or ("weg",))[0]}
               for pid, (naam, _, ouder) in sorted(blijvend.items())]
    return ([z for z in details if z["ouder"] != 0], len(eerst) - len(blijvend), [z for z in details if z["ouder"] == 0])


def herhaal(aantal, grens):
    os.makedirs(os.path.dirname(FIFO), mode=0o700, exist_ok=True)
    if not os.path.exists(FIFO):
        os.mkfifo(FIFO, 0o600)
    houder = os.open(FIFO, os.O_RDWR | os.O_NONBLOCK)  # zo opent ffmpeg de FIFO meteen en wacht hij op invoer
    rondes = []
    for ronde in range(aantal):
        uit = {"ronde": ronde + 1}
        dienst = werker("dienst")
        verzoek = {"taak": "gereedschap", "tool": "ffmpeg", "argumenten": ["-i", FIFO, "-f", "null", "-"]}

        def stuur():
            try:
                taak(verzoek, 120, na_stilstand=False)  # nooit een tweede tool, ook niet bij de volgende dienst
            except OSError:
                pass

        threading.Thread(target=stuur, daemon=True).start()
        tool = None
        eind = time.monotonic() + 15
        while tool is None and time.monotonic() < eind:
            tool = next((pid for pid, (st, ouder, op) in processen().items()
                         if st != "Z" and ouder == dienst and op[:1] and op[0].endswith("/ffmpeg") and FIFO in op), None)
            time.sleep(0.02)
        if dienst is None or tool is None:
            uit["fout"] = "geen_tool"
            rondes.append(uit)
            print(json.dumps(uit), file=sys.stderr, flush=True)
            continue
        os.kill(dienst, signal.SIGKILL)
        begin = time.monotonic()
        hersteld = None
        while time.monotonic() - begin < 60:
            nieuw = werker("dienst")
            if nieuw is not None and nieuw != dienst and pong():
                hersteld = time.monotonic() - begin
                break
            time.sleep(0.05)
        ps = processen()
        stam = werker("stam", ps)
        wezen = sorted(pid for pid, (st, ouder, op) in ps.items() if st != "Z" and (
            pid == tool or (op[:1] and op[0].endswith("/ffmpeg") and FIFO in op)
            or ("jl_werker" in op and pid not in (stam, werker("dienst", ps)))))
        blijvend, kortstondig, runtime = zombies()
        uit.update({"hersteltijd_s": None if hersteld is None else round(hersteld, 3), "wezen": len(wezen),
                    "zombies": len(blijvend), "zombie_details": blijvend, "zombies_opgeruimd": kortstondig,
                    "runtime_zombies": runtime,
                    "in_orde": hersteld is not None and hersteld <= grens and not wezen and not blijvend})
        rondes.append(uit)
        print(json.dumps(uit), file=sys.stderr, flush=True)
    os.close(houder)
    os.unlink(FIFO)
    # Eindcontrole: na alle herhalingen staat er onder PID 1 geen enkele zombie meer.
    eind_zombies, _, eind_runtime = zombies()
    return {"rondes": rondes, "eind_zombies": eind_zombies, "eind_runtime_zombies": eind_runtime}


stand = sys.argv[1] if __name__ == "__main__" else None  # de test laadt alleen de functies
if stand is None:
    pass
elif stand == "klaar":
    print(json.dumps(klaar()))
elif stand == "negatief":
    print(json.dumps(negatief()))
elif stand == "root":
    print(json.dumps(als_root()))
else:
    print(json.dumps(herhaal(int(sys.argv[2]), float(sys.argv[3]))))
'''


class RootServer(Server):
    """Start zoals TrueNAS zonder Custom User: als root met de standaardrechten; de start zelf wisselt naar 568."""

    def start(self) -> dict[str, Any]:
        self.config.mkdir(mode=0o700, parents=True, exist_ok=True)
        (self.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.container_id = docker(
            "create", "--name", self.naam, "--memory", self.geheugen, "--cpus", "2", "-e", "TZ=UTC",
            "-p", f"{IPv4Address(INADDR_LOOPBACK)}::8096", "-v", f"{self.config}:/config", "-v", f"{self.map / 'cache'}:/cache",
            "-v", f"{self.media}:/media:ro", self.image).stdout.strip()
        docker("start", self.container_id)
        self.url = f"http://{docker('port', self.container_id, '8096/tcp').stdout.strip()}"
        return wacht_klaar(self.url, timeout=300)


def binnen(server: Server, gebruiker: str, *args: str, timeout: int = 300) -> Any:
    proc = docker("exec", "-u", gebruiker, server.container_id, PYTHON, "-I", "-c", BINNEN, *args, timeout=timeout)
    return json.loads(proc.stdout.strip().splitlines()[-1])


def schakel(sessie: Sessie, slug: str, aan: bool) -> None:
    status, _, kop = sessie.http.ruw("GET", "/media/v1/modules")
    etag = next((v for k, v in kop.items() if k.lower() == "etag"), None)
    if status != 200 or not etag:
        raise RuntimeError(f"modulelijst zonder bruikbare ETag (HTTP {status})")
    antwoord = sessie.http.doe("PUT", f"/media/v1/modules/{slug}", body={"enabled": aan},
                               headers={"If-Match": etag, "Idempotency-Key": str(uuid.uuid4())})
    if not any(m["slug"] == slug and m["enabled"] is aan for m in antwoord["items"]):
        raise RuntimeError(f"module {slug} nam de gevraagde stand niet over")


def planner_werker(sessie: Sessie, verwacht: str, wacht: float = 60) -> dict[str, str]:
    eind = time.monotonic() + wacht
    while True:
        planner = sessie.http.doe("GET", "/media/v1/planner")
        stand = {"werker": planner["werker"], "werker_reden": planner["werker_reden"]}
        if verwacht in stand.values() or time.monotonic() > eind:
            return stand
        time.sleep(1)


def samenvatting(rondes: list[dict[str, Any]], grens: float) -> dict[str, Any]:
    tijden = [r["hersteltijd_s"] for r in rondes if r.get("hersteltijd_s") is not None]
    return {
        "rondes": len(rondes), "in_orde": sum(1 for r in rondes if r.get("in_orde")),
        "zonder_herstel": sum(1 for r in rondes if r.get("hersteltijd_s") is None),
        "boven_grens": sum(1 for t in tijden if t > grens), "wezen": sum(r.get("wezen", 0) for r in rondes),
        "zombies": sum(r.get("zombies", 0) for r in rondes),
        "zombies_opgeruimd": sum(r.get("zombies_opgeruimd", 0) for r in rondes),
        "runtime_zombies": sum(len(r.get("runtime_zombies", [])) for r in rondes),
        "zonder_tool": sum(1 for r in rondes if r.get("fout") == "geen_tool"),
        "hersteltijd_s": {"min": min(tijden), "mediaan": statistics.median(tijden), "max": max(tijden)} if tijden else None,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0], epilog=__doc__.split("\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="volledige Jelly Leon-image (fork, plugin en /opt/jelly-leon)")
    parser.add_argument("--werkmap", required=True, type=Path, help="map voor de wegwerpserver (wordt na afloop gewist)")
    parser.add_argument("--rapport", required=True, type=Path, help="JSON-rapport met elke herhaling")
    parser.add_argument("--herhalingen", type=int, default=100, help="aantal harde stops (standaard 100; CI: 10)")
    parser.add_argument("--hersteltijd", type=float, default=10.0, help="maximale hersteltijd in seconden (standaard 10)")
    parser.add_argument("--zonder-custom-user", action="store_true", help="sla de tweede start als Custom User 568 over")
    args = parser.parse_args()
    if args.herhalingen < 1:
        parser.error("minstens één herhaling")
    werk = Path(tempfile.mkdtemp(prefix="jl-werker-", dir=args.werkmap)).resolve()
    server = RootServer(werk.name, args.image, werk / "server", werk / "media")
    rapport: dict[str, Any] = {"stap": "S-G1-32", "eis": "B03-018", "image": args.image, "herhalingen": args.herhalingen,
                               "grens_hersteltijd_s": args.hersteltijd, "volledig": False}
    fase = "opstarten"
    try:
        server.media.mkdir()
        server.start()
        rapport["image_id"] = docker("image", "inspect", "-f", "{{.Id}}", args.image).stdout.strip()
        wachtwoord = uuid.uuid4().hex
        beheer = eerste_beheerder(server, wachtwoord)
        fase = "zonder module"
        rapport["zonder_module"] = planner_werker(beheer, "geen_module_met_jobs", 30)
        fase = "quality aan"
        schakel(beheer, "quality", True)
        rapport["klaar"] = binnen(server, "568:568", "klaar")
        # Zonder MediaGuard houdt de planner de werker gepauzeerd (fail-closed); met ping is dat een gezonde werker.
        rapport["planner_klaar"] = planner_werker(beheer, "pauze")
        fase = "weigeringen"
        rapport["weigeringen"] = {**binnen(server, "568:568", "negatief"), "root": binnen(server, "0:0", "root")}
        fase = "herhalingen"
        uitkomst = binnen(server, "568:568", "herhaal", str(args.herhalingen), str(args.hersteltijd),
                          timeout=args.herhalingen * 90 + 120)
        rapport["rondes"] = uitkomst["rondes"]
        rapport["samenvatting"] = {**samenvatting(uitkomst["rondes"], args.hersteltijd), "eind_zombies": uitkomst["eind_zombies"],
                                 "eind_runtime_zombies": uitkomst["eind_runtime_zombies"]}
        rapport["planner_na"] = planner_werker(beheer, "pauze")
        server.stop()
        if not args.zonder_custom_user:
            fase = "custom user"
            server = Server(werk.name, args.image, werk / "server", werk / "media", appgebruiker="568:568")
            server.start()
            sessie = Sessie(server, BEHEER, wachtwoord, TOESTEL_BEHEER, "jl-proef-beheer")
            rapport["custom_user"] = planner_werker(sessie, "run_map_ontbreekt")
            server.stop()
        s = rapport["samenvatting"]
        rapport["volledig"] = (
            s["in_orde"] == args.herhalingen and not s["eind_zombies"] and rapport["klaar"]["pong"] and rapport["klaar"]["map_modus"] == "0o700"
            and rapport["klaar"]["map_uid"] == 568 and rapport["klaar"]["socket_modus"] == "0o600"
            and all(rapport["weigeringen"][k] for k in ("mib_plus_1", "ongeldig", "shellteken_letterlijk", "onbekend_gereedschap",
                                                    "invoer_buiten_eigen_mappen"))
            and rapport["weigeringen"]["root"]["geweigerd"]
            and rapport["planner_klaar"]["werker_reden"] == rapport["planner_na"]["werker_reden"] == "pauze"
            and rapport["zonder_module"]["werker_reden"] == "geen_module_met_jobs"
            and (args.zonder_custom_user or rapport["custom_user"]["werker_reden"] == "run_map_ontbreekt"))
    except Exception as fout:  # noqa: BLE001 - alleen de proefstand en het fouttype in het rapport
        rapport.update({"fase": fase, "fouttype": type(fout).__name__})
        print(f"werkerproef: {fase} onderbroken ({type(fout).__name__})", flush=True)
    finally:
        server.ruim_op()
        # De start maakte de server- en cachemap van 568: wissen als root in een wegwerpcontainer zonder netwerk.
        docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/rm", "-v", f"{werk}:/werk", args.image,
               "-rf", "/werk/server", check=False)
        shutil.rmtree(werk, ignore_errors=True)
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps(rapport, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    s = rapport.get("samenvatting") or {}
    print(f"werkerproef: {s.get('in_orde', 0)}/{args.herhalingen} herhalingen in orde, wezen {s.get('wezen')}, "
          f"zombies {s.get('zombies')} (eind {len(s.get('eind_zombies') or [])}, runtime {s.get('runtime_zombies')}), "
          f"hersteltijd {s.get('hersteltijd_s')}, "
          f"volledig {rapport['volledig']}")
    return 0 if rapport["volledig"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
