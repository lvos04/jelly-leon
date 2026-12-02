"""Socketdienst, procesgroepen en stam van de analysewerker (ADR-0017 punten 1 en 2; S-G1-32).

De plugin start de stam (`-m jl_werker stam`). De stam is subreaper, start de dienst en ruimt na het einde van de dienst
elke overgebleven procesgroep op. Zo blijven er geen wezen of zombies achter, ook niet als de dienst hard wordt gestopt:
de server (PID 1 in de container) ruimt alleen zijn eigen kinderen op. De dienst luistert op een unix-socket in
`/run/jelly-leon/` en aanvaardt alleen verbindingen van de eigen gebruiker (SO_PEERCRED).
"""

import ctypes
import json
import os
import platform
import re
import signal
import socket
import stat
import struct
import subprocess
import sys
import threading
import time
from pathlib import Path

from . import beeldpas, bestandspas, gpumeting, kwaliteit, ondertitel, ondertitelsync, opdrachten

MAX_BERICHT = 1024 * 1024
KOP = struct.Struct(">I")
UCRED = struct.Struct("3i")
RUN_MAP = Path("/run/jelly-leon")
SOCKET_NAAM = "werker.sock"
APP_UID = 568
STOP_WACHT = 5.0
MAX_ARGUMENTEN = 16
PR_SET_CHILD_SUBREAPER = 36
# Grenzen van al het batchwerk (ADR-0018 punt 1, S-G1-36): de stam zet ze voor zichzelf, de dienst en elke tool erft ze.
BATCH_NICE = 19
BATCH_KERNEN = 2
IOPRIO_KLASSE_IDLE = 3
IOPRIO_WIE_PROCES = 1
IOPRIO_SYSCALLS = {"x86_64": (251, 252), "aarch64": (30, 31)}  # (ioprio_set, ioprio_get)
IOPRIO_KLASSEN = {0: "geen", 1: "realtime", 2: "best_effort", 3: "idle"}
# Na deze foutcodes (uit de foutcatalogus van de plugin) sluit de dienst de verbinding.
SLUITEND = {"payload_too_large", "validation_error"}
# Invoerpaden alleen uit de mediamap en de eigen mappen (ADR-0035, kop "Grens"); uitvoer gaat altijd naar stdout.
INVOER = (Path("/media"), Path("/cache/jelly-leon"), Path("/config/data/jelly-leon"))


def subreaper() -> None:
    libc = ctypes.CDLL(None, use_errno=True)
    if libc.prctl(PR_SET_CHILD_SUBREAPER, 1, 0, 0, 0) != 0:
        raise OSError(ctypes.get_errno(), "PR_SET_CHILD_SUBREAPER geweigerd")


def _ioprio(nummer: int, *args: int) -> int:
    libc = ctypes.CDLL(None, use_errno=True)
    uitkomst = libc.syscall(IOPRIO_SYSCALLS[platform.machine()][nummer], IOPRIO_WIE_PROCES, 0, *args)
    if uitkomst < 0:
        raise OSError(ctypes.get_errno(), "ioprio geweigerd")
    return uitkomst


def begrens() -> dict:
    """nice 19, ionice idle en hooguit 2 kernen voor dit proces; alle kinderen erven ze. OSError als één niet lukt.

    Alleen omlaag en zonder extra rechten: een hogere nice, de idle-klasse en een kleinere affiniteit mag elk proces zelf.
    """
    os.setpriority(os.PRIO_PROCESS, 0, BATCH_NICE)
    _ioprio(0, IOPRIO_KLASSE_IDLE << 13)
    os.sched_setaffinity(0, sorted(os.sched_getaffinity(0))[:BATCH_KERNEN])
    return grenzen()


def grenzen() -> dict:
    """De grenzen zoals de kernel ze voor dit proces nu aanhoudt."""
    try:
        klasse = IOPRIO_KLASSEN.get(_ioprio(1) >> 13, "onbekend")
    except (OSError, KeyError):
        klasse = "onbekend"
    return {"nice": os.getpriority(os.PRIO_PROCESS, 0), "ionice": klasse, "kernen": len(os.sched_getaffinity(0))}


def controleer_map(map_: Path, uid: int) -> str | None:
    """Een vaste reden als de socketmap niet bestaat, geen gewone map is, niet van `uid` is of niet precies 0700 heeft."""
    try:
        info = os.lstat(map_)
    except FileNotFoundError:
        return "run_map_ontbreekt"
    if not stat.S_ISDIR(info.st_mode):
        return "run_map_ongeldig"
    if info.st_uid != uid:
        return "run_map_eigenaar"
    if stat.S_IMODE(info.st_mode) != 0o700:
        return "run_map_rechten"
    return None


def processen() -> list[tuple[int, int, int, str]]:
    """(pid, ppid, procesgroep, toestand) van elk zichtbaar proces."""
    lijst = []
    for ingang in os.scandir("/proc"):
        if not ingang.name.isdigit():
            continue
        try:
            tekst = Path(ingang.path, "stat").read_text()
        except OSError:
            continue
        velden = tekst[tekst.rindex(")") + 2:].split()
        lijst.append((int(ingang.name), int(velden[1]), int(velden[2]), velden[0]))
    return lijst


def groep_leeft(pgid: int) -> bool:
    return any(groep == pgid for _, _, groep, _ in processen())


def signaleer(pgid: int, sein: int) -> None:
    try:
        os.killpg(pgid, sein)
    except (ProcessLookupError, PermissionError):
        pass


def ruim_zombies(behalve: set[int] = frozenset()) -> None:
    """Ruim geadopteerde kinderen op die al gestopt zijn; eigen Popen-kinderen (`behalve`) wachten zelf."""
    eigen = os.getpid()
    for pid, ouder, _, toestand in processen():
        if ouder == eigen and toestand == "Z" and pid not in behalve:
            try:
                os.waitpid(pid, os.WNOHANG)
            except ChildProcessError:
                pass


def stop_groep(proces: subprocess.Popen, behalve: set[int] = frozenset(), wacht: float = STOP_WACHT) -> None:
    """Stop de hele procesgroep van `proces`: SIGTERM, na `wacht` seconden SIGKILL; wacht tot niemand van de groep over is."""
    pgid = proces.pid
    signaleer(pgid, signal.SIGTERM)
    signaleer(pgid, signal.SIGCONT)  # een gepauzeerde groep krijgt SIGTERM anders pas na een hervat
    einde = time.monotonic() + wacht
    while time.monotonic() < einde:
        proces.poll()
        ruim_zombies(behalve)
        if not groep_leeft(pgid):
            return
        time.sleep(0.05)
    signaleer(pgid, signal.SIGKILL)
    proces.wait()
    einde = time.monotonic() + 2
    while groep_leeft(pgid) and time.monotonic() < einde:
        ruim_zombies(behalve)
        time.sleep(0.02)


class Gepauzeerd(Exception):  # noqa: N818 - Nederlandse naam, zoals de rest van de werker
    """De werker staat op pauze: geen nieuwe tool."""


class Taken:
    """De lopende gereedschappen, elk in een eigen sessie en procesgroep, met een argumentenlijst en zonder shell."""

    def __init__(self) -> None:
        self._slot = threading.Lock()
        self._lopend: dict[int, subprocess.Popen] = {}
        self.gepauzeerd = False
        self.stoppen = threading.Event()

    def pids(self) -> set[int]:
        with self._slot:
            return set(self._lopend)

    def start(self, opdracht: list[str], pass_fds: tuple[int, ...] = (), stderr: int = subprocess.PIPE) -> subprocess.Popen:
        """Start in een eigen sessie en procesgroep; tijdens een pauze geweigerd (Gepauzeerd). Altijd afsluiten met einde()."""
        with self._slot:
            if self.gepauzeerd:
                raise Gepauzeerd
            proces = subprocess.Popen(
                opdracht, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=stderr,
                start_new_session=True, close_fds=True, pass_fds=pass_fds, env=opdrachten.OMGEVING,
            )
            self._lopend[proces.pid] = proces
        return proces

    def stop(self, proces: subprocess.Popen) -> None:
        stop_groep(proces, self.pids())

    def einde(self, proces: subprocess.Popen) -> None:
        if proces.poll() is None:
            self.stop(proces)
        proces.wait()
        with self._slot:
            self._lopend.pop(proces.pid, None)

    def voer_uit(self, tool: str, argumenten: list[str]) -> dict:
        opdracht = opdrachten.bouw_opdracht(tool, *argumenten)
        try:
            proces = self.start(opdracht, stderr=subprocess.DEVNULL)
        except Gepauzeerd:
            return {"fout": "worker_unavailable"}
        try:
            gelezen = 0
            while blok := proces.stdout.read(65536):
                gelezen += len(blok)
            code = proces.wait()
        finally:
            proces.stdout.close()
            self.einde(proces)
        return {"klaar": {"exitcode": code, "uitvoer_bytes": gelezen}}

    def bestandspas(self, verzoek: dict, pas=bestandspas) -> dict:
        try:
            return {"klaar": pas.voer_uit(self, verzoek)}
        except Gepauzeerd:
            return {"fout": "worker_unavailable"}
        except bestandspas.PasFout as fout:
            antwoord = {"fout": fout.code}
            if fout.reden:
                antwoord["reden"] = fout.reden
            if fout.code.startswith("media_"):
                antwoord["sleutel"] = bestandspas.sleutel(verzoek["bron"])  # voor de leesfoutonderbreker; nooit het pad
            return antwoord

    def sein(self, sein: int, gepauzeerd: bool) -> int:
        with self._slot:
            self.gepauzeerd = gepauzeerd
            for pid in self._lopend:
                signaleer(pid, sein)
            return len(self._lopend)

    def meet(self) -> dict:
        """Het werkelijke gebruik van de dienst en al zijn toolgroepen: processen, threads, RSS en verbruikte CPU-tijd."""
        groepen, eigen = self.pids(), os.getpid()
        pagina, tik = os.sysconf("SC_PAGE_SIZE"), os.sysconf("SC_CLK_TCK")
        aantal = threads = rss = cpu = 0
        for ingang in os.scandir("/proc"):
            if not ingang.name.isdigit():
                continue
            try:
                tekst = Path(ingang.path, "stat").read_text()
            except OSError:
                continue
            v = tekst[tekst.rindex(")") + 2:].split()  # v[0] is veld 3 (toestand) van proc(5)
            if v[0] == "Z" or (int(ingang.name) != eigen and int(v[2]) not in groepen):
                continue
            aantal, threads = aantal + 1, threads + int(v[17])
            rss, cpu = rss + int(v[21]) * pagina, cpu + int(v[11]) + int(v[12])
        return {"processen": aantal, "threads": threads, "rss_bytes": rss, "cpu_s": round(cpu / tik, 3),
                "tijd_s": round(time.monotonic(), 3), **grenzen()}

    def stop_alles(self) -> None:
        with self._slot:
            lopend = list(self._lopend.values())
        for proces in lopend:
            stop_groep(proces, self.pids())


def invoer_toegestaan(argument: str) -> bool:
    """Een absoluut pad moet, na het volgen van koppelingen, in de mediamap of een eigen map liggen."""
    if not argument.startswith("/"):
        return True
    echt = Path(os.path.realpath(argument))
    return any(echt == wortel or wortel in echt.parents for wortel in INVOER)


def antwoord(verzoek: object, taken: Taken) -> dict:
    match verzoek:
        case {"taak": "ping"} if len(verzoek) == 1:
            return {"antwoord": "pong"}
        case {"taak": "versies"} if len(verzoek) == 1:
            try:
                return {"versies": opdrachten.versies()}
            except (OSError, ValueError, subprocess.SubprocessError):
                return {"fout": "dependency_unavailable"}
        case {"taak": "gereedschap", "tool": str(tool), "argumenten": list(argumenten)} if (
            len(verzoek) == 3 and len(argumenten) <= MAX_ARGUMENTEN and all(isinstance(a, str) and "\0" not in a for a in argumenten)
            and all(invoer_toegestaan(a) for a in argumenten)
        ):
            try:
                return taken.voer_uit(tool, argumenten)
            except ValueError:
                return {"fout": "validation_error"}
            except OSError:
                return {"fout": "dependency_unavailable"}
        case {"taak": "bestandspas", "bron": str(bron), "afnemer": str(afnemer), **rest} if (
            set(rest) <= {"audiospoor"} and afnemer in bestandspas.AFNEMERS and bron.startswith("/") and "\0" not in bron
            and type(rest.get("audiospoor", 0)) is int and 0 <= rest.get("audiospoor", 0) < 16 and invoer_toegestaan(bron)
        ):
            # Geen uitvoerveld: de cachemap ligt vast en ffmpeg schrijft alleen naar pijpen en -f null.
            return taken.bestandspas(verzoek)
        case {"taak": "beeldpas", "bron": str(bron), "van_s": int(van) | float(van), **rest} if (
            set(rest) <= {"fase"} and rest.get("fase", "staart") in ("staart", "vensters")
            and type(van) is not bool and 0 <= van < 1e6 and bron.startswith("/") and "\0" not in bron and invoer_toegestaan(bron)
        ):
            # F6 stap 4 (S-G2-44): alleen de staart vanaf van_s en kleine vensters; ook hier geen uitvoerveld.
            return taken.bestandspas(verzoek, beeldpas)
        case {"taak": "subtitle.inventory" | "subtitle.qc" as taak, "bron": str(bron), **rest} if (
            bron.startswith("/") and "\0" not in bron and invoer_toegestaan(bron) and ondertitel.tekstbestand(bron)
            and (taak == "subtitle.qc" or not rest) and ondertitel.geldige_opties(rest)
        ):
            # B03-041: alleen lezen en rekenen in de dienst zelf; geen tool, geen uitvoerbestand, alleen aantallen en codes terug.
            if taken.gepauzeerd:
                return {"fout": "worker_unavailable"}
            try:
                return {"klaar": ondertitel.voer_uit(taak, verzoek)}
            except ondertitel.OndertitelFout as fout:
                return {"fout": fout.code, **({"reden": fout.reden} if fout.reden else {})}
            except Exception:  # noqa: BLE001 - een onverwachte fout mag de verbindingsthread niet stil laten sterven
                return {"fout": "internal_error"}
        case {"taak": "subtitle.inventory", "bron": str(bron), "ingebed": True} if (
            len(verzoek) == 3 and bron.startswith("/") and "\0" not in bron and invoer_toegestaan(bron)
        ):
            # B03-054: de taal van de ingebedde tekstsporen uit de cache van de bestandspas; geen tool, geen mediabestand gelezen.
            if taken.gepauzeerd:
                return {"fout": "worker_unavailable"}
            try:
                return {"klaar": ondertitel.inventaris_ingebed(bron)}
            except ondertitel.OndertitelFout as fout:
                return {"fout": fout.code, **({"reden": fout.reden} if fout.reden else {})}
            except Exception:  # noqa: BLE001 - een onverwachte fout mag de verbindingsthread niet stil laten sterven
                return {"fout": "internal_error"}
        case {"taak": "subtitle.sync", "bron": str(bron), "ondertitel": str(sub), **rest} if (
            set(rest) <= {"audiospoor", "taal"} and all(p.startswith("/") and "\0" not in p and invoer_toegestaan(p) for p in (bron, sub))
            and ondertitel.tekstbestand(sub) and (type(rest.get("audiospoor", 0)) is int and 0 <= rest.get("audiospoor", 0) < 16)
            and (isinstance(rest.get("taal", "und"), str) and re.fullmatch(r"[a-z]{2,3}", rest.get("taal", "und")))
        ):
            # B03-042: geen uitvoerveld; spraakreeks en kopie gaan naar vaste mappen in de eigen cache, nooit naar /media.
            try:
                return taken.bestandspas(verzoek, ondertitelsync)
            except ondertitel.OndertitelFout as fout:
                return {"fout": fout.code, **({"reden": fout.reden} if fout.reden else {})}
            except Exception:  # noqa: BLE001 - een onverwachte fout mag de verbindingsthread niet stil laten sterven
                return {"fout": "internal_error"}
        case {"taak": "kwaliteit", "bron": str(bron), "niveau": str(niveau)} if (
            niveau in kwaliteit.NIVEAUS and bron.startswith("/") and "\0" not in bron and invoer_toegestaan(bron)
            and (len(verzoek) == 3 or (len(verzoek) == 4 and niveau in ("2", "verify") and type(verzoek.get("van_s")) in (int, float)
                                        and 0 <= verzoek["van_s"] < 1e6))
        ):
            # F4 (S-G3-11, S-G3-12): vaste ffprobe- en ffmpeg-vormen uit opdrachten.bouw_kwaliteit_*; geen uitvoerveld, geen cache.
            # Niveau 2 krijgt alleen het begin van het brok (van_s) erbij, de verificatierun het begin van haar venster.
            return taken.bestandspas(verzoek, kwaliteit)
        case {"taak": "gpumeting", "node": str(), "werkklasse": str(), "streams": int()} if len(verzoek) == 4:
            # S-G2-32 (B03-062): vaste meetvorm met synthetische bron op één render-node; geen pad, geen uitvoerbestand.
            try:
                return {"klaar": gpumeting.voer_uit(taken, verzoek)}
            except Gepauzeerd:
                return {"fout": "worker_unavailable"}
            except ValueError:
                return {"fout": "validation_error"}
            except OSError:
                return {"fout": "dependency_unavailable"}
        case {"taak": "pauzeer"} if len(verzoek) == 1:
            return {"stand": "gepauzeerd", "groepen": taken.sein(signal.SIGSTOP, True)}
        case {"taak": "hervat"} if len(verzoek) == 1:
            return {"stand": "klaar", "groepen": taken.sein(signal.SIGCONT, False)}
        case {"taak": "meting"} if len(verzoek) == 1:
            return {"meting": taken.meet()}
        case {"taak": "afbreken"} if len(verzoek) == 1:
            # De planner stopt een taak boven de grens: alle toolgroepen weg, de dienst zelf blijft.
            groepen = len(taken.pids())
            taken.stop_alles()
            return {"stand": "afgebroken", "groepen": groepen}
        case {"taak": "stop"} if len(verzoek) == 1:
            # Nette stop door de server (.NET kan geen SIGTERM sturen): de dienst stopt de tools en eindigt.
            taken.stoppen.set()
            return {"stand": "stopt"}
    return {"fout": "validation_error"}


def lees_precies(verbinding: socket.socket, aantal: int) -> bytes | None:
    delen = bytearray()
    while len(delen) < aantal:
        blok = verbinding.recv(min(aantal - len(delen), 65536))
        if not blok:
            return None
        delen += blok
    return bytes(delen)


def stuur(verbinding: socket.socket, bericht: dict) -> None:
    inhoud = json.dumps(bericht).encode()
    verbinding.sendall(KOP.pack(len(inhoud)) + inhoud)


def peer_uid(verbinding: socket.socket) -> int:
    _, uid, _ = UCRED.unpack(verbinding.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, UCRED.size))
    return uid


def bedien_verbinding(verbinding: socket.socket, taken: Taken, uid: int) -> None:
    """Eén verbinding: berichten met een lengtekop van 4 bytes (big-endian) en JSON van hooguit 1 MiB."""
    with verbinding:
        if peer_uid(verbinding) != uid:
            print("Analysewerker: verbinding van een andere gebruiker geweigerd.", file=sys.stderr, flush=True)
            return
        try:
            while (kop := lees_precies(verbinding, KOP.size)) is not None:
                (lengte,) = KOP.unpack(kop)
                if lengte > MAX_BERICHT:
                    stuur(verbinding, {"fout": "payload_too_large"})
                    return
                inhoud = lees_precies(verbinding, lengte)
                if inhoud is None:
                    return
                try:
                    verzoek = json.loads(inhoud.decode("utf-8"))
                except (ValueError, RecursionError):
                    verzoek = None
                bericht = antwoord(verzoek, taken)
                stuur(verbinding, bericht)
                if bericht.get("fout") in SLUITEND:
                    return
        except OSError:
            return


def dien(map_: Path, uid: int, stoppen: threading.Event, taken: Taken | None = None) -> int:
    reden = controleer_map(map_, uid)
    if reden:
        print(f"Analysewerker: socketmap afgewezen ({reden}).", file=sys.stderr, flush=True)
        return 3
    taken = taken or Taken()
    taken.stoppen = stoppen
    pad = map_ / SOCKET_NAAM
    try:
        if not stat.S_ISSOCK(os.lstat(pad).st_mode):
            print("Analysewerker: socketpad is geen socket.", file=sys.stderr, flush=True)
            return 3
        os.unlink(pad)
    except FileNotFoundError:
        pass
    server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    vorige = os.umask(0o177)
    try:
        server.bind(str(pad))
    except OSError as fout:
        server.close()
        print(f"Analysewerker: socket niet aangemaakt ({fout.errno}).", file=sys.stderr, flush=True)
        return 3
    finally:
        os.umask(vorige)
    server.listen(16)
    server.settimeout(0.5)
    try:
        while not stoppen.is_set():
            ruim_zombies(taken.pids())
            try:
                verbinding, _ = server.accept()
            except TimeoutError:
                continue
            verbinding.settimeout(None)
            threading.Thread(target=bedien_verbinding, args=(verbinding, taken, uid), daemon=True).start()
    finally:
        server.close()
        pad.unlink(missing_ok=True)
        taken.stop_alles()
    return 0


def kinderen() -> list[tuple[int, int]]:
    eigen = os.getpid()
    return [(pid, groep) for pid, ouder, groep, _ in processen() if ouder == eigen]


def ruim_nakomelingen(wacht: float = STOP_WACHT) -> None:
    """Stam: stop elke overgebleven procesgroep (SIGTERM, na `wacht` s SIGKILL) en ruim alle kinderen op."""
    eigen_groep = os.getpgrp()

    def raak(sein: int) -> None:
        for pid, groep in kinderen():
            if groep == eigen_groep:
                try:
                    os.kill(pid, sein)
                except ProcessLookupError:
                    pass
            else:
                signaleer(groep, sein)

    raak(signal.SIGTERM)
    raak(signal.SIGCONT)
    einde = time.monotonic() + wacht
    while time.monotonic() < einde:
        try:
            while os.waitpid(-1, os.WNOHANG)[0] > 0:
                pass
        except ChildProcessError:
            return
        time.sleep(0.05)
    raak(signal.SIGKILL)
    while True:
        try:
            os.wait()
        except ChildProcessError:
            return


def stam(programma: list[str], invoer: int = 0) -> int:
    """Start de dienst en wacht. Einde van de invoer (de server stopt of sluit de pijp) of SIGTERM: de dienst stopt netjes."""
    subreaper()
    try:
        begrens()
    except (OSError, KeyError) as fout:
        # Zonder de grenzen geen batchwerk: liever geen werker dan een werker die het kijken kan hinderen.
        print(f"Analysewerker: grenzen niet gezet ({type(fout).__name__}).", file=sys.stderr, flush=True)
        return 3
    stoppen = threading.Event()
    dienst = subprocess.Popen(programma, stdin=subprocess.DEVNULL, close_fds=True)
    noodrem = threading.Timer(STOP_WACHT + 2, signaleer_pid, (dienst.pid, signal.SIGKILL))
    noodrem.daemon = True

    def stop(*_: object) -> None:
        if stoppen.is_set():
            return
        stoppen.set()
        signaleer_pid(dienst.pid, signal.SIGTERM)
        noodrem.start()

    def lees_tot_einde() -> None:
        while os.read(invoer, 4096):  # ruwe bestandsdescriptor: geen leesslot dat het afsluiten ophoudt
            pass
        stop()

    signal.signal(signal.SIGTERM, stop)
    threading.Thread(target=lees_tot_einde, daemon=True).start()
    while True:
        try:
            pid, _ = os.wait()
        except ChildProcessError:
            break
        if pid == dienst.pid:
            dienst.returncode = 0  # al opgeruimd; Popen hoeft niet meer te wachten
            break
    noodrem.cancel()
    ruim_nakomelingen()
    return 0 if stoppen.is_set() else 1


def signaleer_pid(pid: int, sein: int) -> None:
    try:
        os.kill(pid, sein)
    except ProcessLookupError:
        pass


def main_dienst() -> int:
    subreaper()
    stoppen = threading.Event()
    signal.signal(signal.SIGTERM, lambda *_: stoppen.set())
    return dien(RUN_MAP, APP_UID, stoppen)


def main_stam() -> int:
    return stam([str(opdrachten.PYTHON), "-IB", "-m", "jl_werker", "dienst"])
