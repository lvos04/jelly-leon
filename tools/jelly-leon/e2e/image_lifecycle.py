#!/usr/bin/env python3
"""Levenscyclustest van de alles-in-één image (Sim-getest met Docker; GEEN echte NAS, geen TrueNAS-formulier).

Bootst na wat een standaard TrueNAS Custom App met de waarden uit deploy/truenas/CUSTOM_APP.md doet:
  1. lege host-mappen voor /config en /cache (eigenaar = aanroeper, niet 568; modus 0755 zoals een correcte dataset)
     en media alleen-lezen; vooraf: /config in de image is 568:568 0755, /cache 568:568 1777 (een tmpfs-/cache wordt
     0:0 1777, schrijfbaar voor een Custom User; S-G1-16 deel 1c en 1f);
  2. container starten zoals het formulier: als root (geen Custom User), niet privileged, geen extra capabilities,
     geen host-netwerk, alleen poort 8096 gepubliceerd;
  3. direct na de start, zolang /health nog niet antwoordt: de healthcheck van de image is rood en Docker meldt niet
     `healthy` (V-068, S-G1-70); daarna wachten tot de Docker-healthcheck van de image `healthy` meldt;
  4. stock-client-smoketest modus `nieuw` (wizard, inloggen, bibliotheek, streamen, plugin) en web-client op /web/:
     index.html én elk daarin genoemd script/stylesheet laadt (HTTP 200, niet leeg) — een half gelukte web-build valt
     zo op; optioneel (--verwacht-web-ref) de herkomst van de web-client (label + SOURCE_REVISIONS in de image);
  5. proces 1 draait als 568:568, zonder capabilities, met NoNewPrivs; ELK proces in de procesboom van PID 1
     (contract 1.3 §2.2, C1.3-ALG-04; niet de `docker exec`- en healthcheck-processen, die Docker zelf van buiten
     start) draait als 568 met CapEff, CapPrm en CapAmb 0 en NoNewPrivs 1, na een start als root ook met CapBnd 0;
     alles in /config en /cache is van 568; de mediamap is niet gewijzigd;
     de healthcheck apart: de Docker-healthcheck van de image is `jelly-leon-healthcheck` (exec-vorm); met de
     controlevlag `--toon-rechten` meldt hij na de wissel Uid 568, CapEff/CapPrm/CapAmb 0 en NoNewPrivs 1 (na een start
     als root ook Gid 568, geen groepen en CapBnd 0); het interne fase-argument slaat de wissel als root niet over,
     en zonder echte wissel (exec als 568 met dat argument) is hij rood (exitcode 1, C1.3-JL-03);
  6. `docker restart` → healthy → smoketest modus `herstart` (zelfde gebruiker en item-ID, wizard blijft dicht);
  7. container verwijderen en opnieuw aanmaken met dezelfde opslag (zoals een app-update/herinstallatie)
     → healthy → smoketest modus `herstart`; daarna nog eens met "Custom User 568" (`--user 568:568`) → healthy →
     smoketest `herstart` → elk proces 568, CapEff/CapPrm/CapAmb 0, NoNewPrivs 1 (de image zet no_new_privs zelf,
     §2.2; CapBnd mag dan de Docker-standaardset zijn), ook de healthcheck; daarna /cache als tmpfs zoals het formulier
     hem rendert (alleen size, 2560 MiB), als root en als Custom User 568: healthy, rooktest, plugin aan (modules 200,
     geen opslagmelding; S-G1-16 deel 1f, BN-1) en /cache nog 0:0 1777 (deel 1g: de start wijzigt een tmpfs nooit);
     daarna de teruggevallen plugin met de echte server (data/jelly-leon 0775):
     server gezond, afspelen en kijkgegevens werken, pluginroutes 503/401/403, Hub 401, gebruiker verwijderen 204, één
     opslagmelding, de plugin schrijft niets; na herstel en herstart plugin aan en kijkgegevens gelijk (deel 1f, R-HARDE-EIS-4);
  8. negatieve tests (fail-closed): de container weigert te starten en de mediamap blijft onaangeroerd bij
     - geen opslagregel voor /cache (anoniem Docker-volume);
     - JELLYFIN_CACHE_DIR naar de mediamap (root zou anders `chown -R` op de media doen);
     - /config als tmpfs (opslagtype tmpfs in het formulier: database weg na elke herstart, startwizard weer open);
     - /cache als tmpfs van 2048 MiB (de server zou weigeren; de start meldt het in het Nederlands, deel 1g);
     - /cache als tmpfs met modus 0755 van root, als root gestart (de server zou stoppen met een Engelse fout; deel 1h);
     - JELLYFIN_CONFIG_DIR in de container zelf (instellingen weg bij elke update);
     - een padoptie (`--datadir`) in het veld Command;
     - Custom User 568 met een /config die niet van 568 is (NL-melding, nooit stil doorstarten);
     - /config voor iedereen beschrijfbaar (0777) met een koppeling van een andere gebruiker (deze testgebruiker,
       niet 568) op de tijdelijke naam van de start naar een synthetische serverdatabase: geweigerd vóór de
       eigenaarswissel, database byte-gelijk (S-G1-16 deel 1c, ADR-0032);
     - de bestaande plugin-DLL als koppeling naar een synthetische serverdatabase en meta.json als harde koppeling naar
       een back-up, als root en als Custom User (deze testgebruiker): de start verwijdert die ingangen zelf zonder iets te
       volgen, plaatst de DLL en start (nep-server); database en back-up byte-gelijk (S-G1-16 deel 1e en 1f, BN-2);
     - de pluginconfiguratie die de server leest en schrijft (plugins/configurations/Jellyfin.Plugin.JellyLeon.xml) als
       koppeling naar een synthetische serverdatabase, als root en als Custom User: zelfde weigering (deel 1f, R-VEILIG-1).
  9. downgradeweigering (B03-014, JLT-61 b): na de eerste start staat de forkversie van de image in
     /config/jelly-leon/datamap-versie; een datamap die al door een nieuwere Jelly Leon is gestart (gesimuleerd met een
     hogere datamap-versie, want een nieuwere image bestaat nog niet) wordt geweigerd met een NL-melding, zonder dat er
     één byte in /config verandert (sha256 van elk bestand vóór en na);
 10. bij succes wordt de werkmap opgeruimd (bestanden van 568 via een wegwerpcontainer; --behoud-werkmap houdt hem).

Alleen standaardbibliotheek; Docker via subprocess zonder shell. Schrijft een JSON-rapport. Exitcode 0 = alles geslaagd.
"""

from __future__ import annotations

import argparse
import html.parser
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.parse
import urllib.request
from datetime import UTC, datetime
from pathlib import Path

import stock_client_smoke

E2E_DIR = Path(__file__).resolve().parent
SMOKE = E2E_DIR / "stock_client_smoke.py"
MAKE_MEDIA = E2E_DIR / "make_test_media.py"
MEDIA_REL = Path("Jelly Leon Test") / "Smoketest" / "01 - Sinus 440 Hz.wav"
APP_UID = "568"
HEALTHCHECK = "/usr/local/bin/jelly-leon-healthcheck"
DATAMAP_VERSION = "jelly-leon/datamap-versie"
WEB_TITLE = b"<title>Jelly Leon</title>"
# De vaste, niet-geheime testaccounts van stock_client_smoke.py (standaardwaarden van --username/--password).
SMOKE_ADMIN = ("jl-smoke-admin", "jl-smoke-wachtwoord-niet-geheim")
SMOKE_HUB = ("jl-smoke-hub", "jl-smoke-hub-wachtwoord-niet-geheim")
# Zoals TrueNAS een tmpfs rendert (alleen size, in bytes). De server weigert te starten met minder dan 2 GiB vrij in /cache
# (StorageHelper.TestCommonPathsForStorageCapacity), gemeten nadat hij er CACHEDIR.TAG in zette: 2048 MiB start niet. 2560 MiB
# is het minimum uit CUSTOM_APP.md (deel 1g).
TMPFS_CACHE = "/cache:size=2684354560"


def tree_state(root: Path) -> dict[str, tuple[int, int, int, bytes | str]]:
    """Elke ingang onder root met modus, eigenaar, groep en inhoud of koppelingsdoel (koppelingen worden niet gevolgd)."""
    state: dict[str, tuple[int, int, int, bytes | str]] = {}
    for path in sorted([root, *root.rglob("*")]):
        st = path.lstat()
        try:
            content: bytes | str = os.readlink(path) if path.is_symlink() else path.read_bytes() if path.is_file() else b""
        except PermissionError:  # bv. na een eigenaarswissel naar 568: niet meer leesbaar, dus gewijzigd
            content = "<onleesbaar>"
        state[str(path.relative_to(root))] = (st.st_mode, st.st_uid, st.st_gid, content)
    return state


class AssetParser(html.parser.HTMLParser):
    """Verzamelt de scripts en stylesheets die index.html van de web-client laadt."""

    def __init__(self) -> None:
        super().__init__()
        self.assets: list[str] = []

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        values = dict(attrs)
        if tag == "script" and values.get("src"):
            self.assets.append(str(values["src"]))
        elif tag == "link" and (values.get("rel") or "").lower() == "stylesheet" and values.get("href"):
            self.assets.append(str(values["href"]))


def utc_now() -> str:
    return datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ")


def docker(*args: str, check: bool = True, timeout: float = 120) -> subprocess.CompletedProcess[str]:
    proc = subprocess.run(["docker", *args], capture_output=True, text=True, check=False, timeout=timeout)
    if check and proc.returncode != 0:
        raise RuntimeError(f"docker {' '.join(args[:2])} mislukte (exit {proc.returncode}): {proc.stderr.strip()[:500]}")
    return proc


def free_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return int(sock.getsockname()[1])


def parse_proc_status(text: str) -> list[dict[str, list[str]]]:
    """Splitst de aaneengeschakelde inhoud van /proc/<pid>/status-bestanden (elk begint met `Name:`)."""
    processes: list[dict[str, list[str]]] = []
    for line in text.splitlines():
        key, sep, value = line.partition(":")
        if not sep:
            continue
        if key == "Name":
            processes.append({})
        if processes:
            processes[-1][key] = value.split()
    return [proc for proc in processes if proc.get("Pid")]


def service_processes(processes: list[dict[str, list[str]]]) -> list[dict[str, list[str]]]:
    """Processen van de dienst zelf: zonder de bomen die Docker van buiten start (`docker exec`, healthcheck).

    Zulke processen hebben in de PID-namespace van de container PPid 0 (hun ouder staat erbuiten); alleen PID 1 hoort
    bij de dienst. Alles wat van een andere PPid-0-wortel afstamt, valt ook af.
    """
    parent = {proc["Pid"][0]: proc.get("PPid", ["0"])[0] for proc in processes}
    external = {pid for pid, ppid in parent.items() if ppid == "0" and pid != "1"}

    def from_outside(pid: str) -> bool:
        seen: set[str] = set()
        while pid in parent and pid not in seen:
            if pid in external:
                return True
            seen.add(pid)
            pid = parent[pid]
        return False

    return [proc for proc in processes if not from_outside(proc["Pid"][0])]


NUL_CAPS = ["0000000000000000"]


def process_problems(
    processes: list[dict[str, list[str]]], uid: str = APP_UID, *, root_start: bool = False
) -> list[str]:
    """Contract 1.3 §2.2: elk dienstproces Uid `uid` (alle vier), CapEff, CapPrm en CapAmb 0 en NoNewPrivs 1; na een
    start als root ook CapBnd 0 (bij "Custom User" kan een niet-root-proces de bounding set niet legen)."""
    problems: list[str] = []
    for proc in processes:
        label = f"{(proc.get('Name') or ['?'])[0]}({proc['Pid'][0]})"
        if proc.get("Uid", [])[:4] != [uid] * 4:
            problems.append(f"{label} Uid={' '.join(proc.get('Uid', []))}")
        for field in ("CapEff", "CapPrm", "CapAmb"):
            if proc.get(field) != NUL_CAPS:
                problems.append(f"{label} {field}={''.join(proc.get(field, [])) or '?'}")
        if root_start and proc.get("CapBnd") != NUL_CAPS:
            problems.append(f"{label} CapBnd={''.join(proc.get('CapBnd', [])) or '?'}")
        if proc.get("NoNewPrivs") != ["1"]:
            problems.append(f"{label} NoNewPrivs={''.join(proc.get('NoNewPrivs', []))}")
    return problems


LANE_WRAPPER = "/usr/lib/jelly-leon/lane/ffmpeg"
LANE_SCRIPT = (
    f"stat -c '%u:%g %a %F' /usr/lib/jelly-leon /usr/lib/jelly-leon/lane {LANE_WRAPPER}; "
    "stat -c '%u:%g %F' /usr/lib/jelly-leon/lane/ffprobe; readlink /usr/lib/jelly-leon/lane/ffprobe; "
    'echo "env $JELLYFIN_FFMPEG"; '
    f'for p in /usr/lib/jelly-leon/lane {LANE_WRAPPER}; do if [ -w "$p" ]; then echo "schrijfbaar $p"; fi; done; '
    f"{LANE_WRAPPER} -version | head -n 1; /usr/lib/jelly-leon/lane/ffprobe -version | head -n 1"
)


def lane_wrapper_problems(lines: list[str]) -> list[str]:
    """S-G4-03 (B03-063): de lanewrapper in de image, gemeten als 568 met LANE_SCRIPT. Eigendom root en niet beschrijfbaar
    voor 568, ffprobe een koppeling naar de echte, JELLYFIN_FFMPEG wijst naar de wrapper en zonder socket geeft de wrapper
    de regel ongewijzigd door aan de echte ffmpeg (upstreamgedrag)."""
    expected = [
        "0:0 755 directory",
        "0:0 755 directory",
        "0:0 755 regular file",
        "0:0 symbolic link",
        "/usr/lib/jellyfin-ffmpeg/ffprobe",
        f"env {LANE_WRAPPER}",
    ]
    problems = [f"regel {i + 1}: {lines[i] if i < len(lines) else '-'} (verwacht {want})"
                for i, want in enumerate(expected) if i >= len(lines) or lines[i] != want]
    rest = lines[len(expected):]
    problems += [r for r in rest if r.startswith("schrijfbaar ")]
    versions = [r for r in rest if not r.startswith("schrijfbaar ")]
    if len(versions) != 2 or not versions[0].startswith("ffmpeg version ") or not versions[1].startswith("ffprobe version "):
        problems.append(f"-version via de wrapper: {versions}")
    return problems


def healthcheck_problems(status_text: str, *, root_start: bool) -> list[str]:
    """Rechten waarmee de healthcheck curl start (uitvoer van `jelly-leon-healthcheck --toon-rechten`).

    Altijd: Uid 568 (alle vier), CapEff, CapPrm en CapAmb 0, NoNewPrivs 1 (contract 1.3 §2.2). Bij een start als root
    bovendien Gid 568, geen aanvullende groepen en een lege bounding-set (een niet-root-proces kan die zonder
    CAP_SETPCAP niet legen, ADR-0012)."""
    procs = parse_proc_status(status_text)
    if len(procs) != 1:
        return [f"verwacht precies één status, gevonden {len(procs)}"]
    proc = procs[0]
    problems = process_problems(procs)
    if root_start:
        if proc.get("Gid", [])[:4] != [APP_UID] * 4:
            problems.append(f"healthcheck Gid={' '.join(proc.get('Gid', []))}")
        if proc.get("Groups", []):
            problems.append(f"healthcheck Groups={' '.join(proc.get('Groups', []))}")
        if proc.get("CapBnd") != NUL_CAPS:
            problems.append(f"healthcheck CapBnd={''.join(proc.get('CapBnd', []))}")
    return problems


class Lifecycle:
    def __init__(self, args: argparse.Namespace) -> None:
        self.args = args
        self.steps: list[dict] = []
        self.port = free_port()
        self.work = Path(tempfile.mkdtemp(prefix="jl-lifecycle-", dir=args.werkmap))
        self.name = self.work.name
        self.config = self.work / "config"
        self.cache = self.work / "cache"
        self.media = self.work / "media"

    # ------------------------------------------------------------------ hulpfuncties
    def add(self, name: str, ok: bool, detail: str) -> bool:
        self.steps.append({"stap": name, "geslaagd": ok, "detail": detail, "tijd": utc_now()})
        print(f"[{'OK  ' if ok else 'FOUT'}] {name}: {detail}", flush=True)
        return ok

    def run_args(
        self,
        name: str,
        *,
        mounts: list[str],
        env: list[str] | None = None,
        extra: list[str] | None = None,
        command: list[str] | None = None,
        image: str | None = None,
        fout_wacht: str | None = "1",
    ) -> list[str]:
        args = ["run", "-d", "--name", name, "-p", f"127.0.0.1:{self.port}:8096"]
        # Een geweigerde start blijft standaard 60 s staan (zichtbaar log in TrueNAS); de proef wacht daar niet op.
        for item in [*(env or []), *([f"JELLY_LEON_FOUT_WACHT={fout_wacht}"] if fout_wacht else [])]:
            args += ["-e", item]
        for mount in mounts:
            args += ["-v", mount]
        return [*args, *(extra or []), image or self.args.image, *(command or [])]

    def standard_mounts(self) -> list[str]:
        return [f"{self.config}:/config", f"{self.cache}:/cache", f"{self.media}:/media/muziek:ro"]

    def start(self, image: str | None = None) -> None:
        docker(*self.run_args(self.name, mounts=self.standard_mounts(), image=image))

    def remove(self, name: str) -> None:
        docker("rm", "-f", "-v", name, check=False)

    def logs(self, name: str, lines: int = 60) -> str:
        proc = docker("logs", "--tail", str(lines), name, check=False)
        return (proc.stdout + proc.stderr)[-6000:]

    def wait_healthy(self, label: str) -> bool:
        deadline = time.monotonic() + self.args.health_timeout
        status = "?"
        while time.monotonic() < deadline:
            proc = docker("inspect", "-f", "{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{end}}",
                          self.name, check=False)
            parts = proc.stdout.split()
            status = " ".join(parts) or proc.stderr.strip()
            if parts[:1] == ["exited"] or (len(parts) > 1 and parts[1] == "unhealthy"):
                break
            if len(parts) > 1 and parts[1] == "healthy":
                return self.add(f"healthy ({label})", True, f"Docker-healthcheck van de image: {status}")
            time.sleep(3)
        self.add(f"healthy ({label})", False, f"status '{status}' na {self.args.health_timeout}s")
        print(self.logs(self.name), file=sys.stderr)
        return False

    def smoke(
        self,
        label: str,
        mode: str,
        previous: dict | None = None,
        *,
        expect_plugin: bool = True,
        version: str | None = None,
    ) -> dict | None:
        report_path = self.work / f"smoke-{label}.json"
        cmd = [
            sys.executable, str(SMOKE), "--url", f"http://127.0.0.1:{self.port}",
            "--expected-version", version or self.args.expected_version, "--library-path", "/media/muziek",
            "--media-file", str(self.media / MEDIA_REL), "--modus", mode,
            "--report", str(report_path), "--start-timeout", "60",
        ]
        if expect_plugin:
            cmd.append("--expect-plugin")
        if previous:
            cmd += ["--verwacht-item", previous["item_id"], "--verwacht-gebruiker", previous["gebruiker_id"]]
        proc = subprocess.run(cmd, capture_output=True, text=True, check=False, timeout=600)
        result = json.loads(report_path.read_text(encoding="utf-8")) if report_path.is_file() else None
        passed = proc.returncode == 0 and bool(result and result.get("geslaagd"))
        total = len(result["stappen"]) if result else 0
        ok_steps = sum(s["geslaagd"] for s in result["stappen"]) if result else 0
        self.add(f"stock-client-smoketest ({label}, modus {mode})", passed, f"{ok_steps}/{total} stappen")
        if not passed:
            print(proc.stdout[-4000:], proc.stderr[-2000:], file=sys.stderr)
        return result if passed else None

    def check_process_and_ownership(self) -> bool:
        status = docker("exec", self.name, "cat", "/proc/1/status").stdout
        fields = {}
        for line in status.splitlines():
            key, _, value = line.partition(":")
            fields[key] = value.split()
        ok = (
            fields.get("Uid", [])[:4] == [APP_UID] * 4
            and fields.get("Gid", [])[:4] == [APP_UID] * 4
            and fields.get("CapEff") == NUL_CAPS
            and fields.get("CapPrm") == NUL_CAPS
            and fields.get("CapAmb") == NUL_CAPS
            and fields.get("CapBnd") == NUL_CAPS
            and fields.get("NoNewPrivs") == ["1"]
        )
        detail = (
            f"Uid={' '.join(fields.get('Uid', []))}; Gid={' '.join(fields.get('Gid', []))}; "
            f"Groups={' '.join(fields.get('Groups', []))}; CapEff={''.join(fields.get('CapEff', []))}; "
            f"CapPrm={''.join(fields.get('CapPrm', []))}; CapAmb={''.join(fields.get('CapAmb', []))}; "
            f"CapBnd={''.join(fields.get('CapBnd', []))}; NoNewPrivs={''.join(fields.get('NoNewPrivs', []))}"
        )
        self.add("proces 1 als 568:568 zonder capabilities", ok, detail)
        foreign = docker("exec", self.name, "find", "/config", "/cache", "!", "-user", APP_UID, "-print").stdout.split()
        self.add("/config en /cache volledig van 568", not foreign, f"{len(foreign)} bestanden van een andere eigenaar")
        plugin = docker("exec", self.name, "find", "/config/plugins", "-name", "Jellyfin.Plugin.JellyLeon.dll").stdout
        self.add("Jelly Leon-plugin in de datamap", bool(plugin.strip()), plugin.strip() or "niet gevonden")
        return ok and not foreign

    def check_all_processes(self, label: str, *, root_start: bool) -> bool:
        """§2.2: niet alleen PID 1 — elk proces in de procesboom van PID 1 (zonder de eigen exec-boom) draait als 568
        zonder rechten; na een start als root ook met een lege bounding set."""
        proc = docker(
            "exec", self.name, "find", "/proc", "-mindepth", "2", "-maxdepth", "2", "-path", "/proc/[0-9]*/status",
            "-exec", "cat", "{}", "+", check=False,
        )
        everything = parse_proc_status(proc.stdout)
        own = service_processes(everything)
        problems = process_problems(own, root_start=root_start)
        names = ", ".join(f"{(p.get('Name') or ['?'])[0]}({p['Pid'][0]})" for p in own)
        ok = bool(own) and any(p["Pid"] == ["1"] for p in own) and not problems
        detail = f"{len(own)} dienstprocessen ({names}); {len(everything) - len(own)} exec-processen buiten beschouwing"
        if problems:
            detail += "; AFWIJKEND: " + "; ".join(problems[:6])
        caps = "CapEff/CapPrm/CapAmb" + ("/CapBnd" if root_start else "")
        return self.add(f"elk proces 568, {caps} 0, NoNewPrivs 1 ({label})", ok, detail)

    def check_healthcheck(self, label: str, *, root_start: bool) -> bool:
        """§2.2: ook de door Docker gestarte healthcheck draait curl niet als root en zonder rechten."""
        configured = docker("image", "inspect", "-f", "{{json .Config.Healthcheck.Test}}", self.args.image).stdout.strip()
        try:
            test = json.loads(configured)
        except json.JSONDecodeError:
            test = None
        rights = docker("exec", self.name, HEALTHCHECK, "--toon-rechten", check=False)
        problems = [] if test == ["CMD", HEALTHCHECK] else [f"HEALTHCHECK is {configured}"]
        problems += healthcheck_problems(rights.stdout, root_start=root_start)
        probe = docker("exec", self.name, HEALTHCHECK, check=False)
        if probe.returncode != 0:
            problems.append(f"healthcheck exitcode {probe.returncode}: {(probe.stdout + probe.stderr).strip()[:120]}")
        fields = {line.partition(":")[0]: line.partition(":")[2].split() for line in rights.stdout.splitlines()}
        detail = (
            f"{' '.join(test) if isinstance(test, list) else configured}; curl als Uid={' '.join(fields.get('Uid', []))}, "
            f"Groups={' '.join(fields.get('Groups', [])) or '-'}, CapEff={''.join(fields.get('CapEff', []))}, "
            f"CapPrm={''.join(fields.get('CapPrm', []))}, CapAmb={''.join(fields.get('CapAmb', []))}, "
            f"CapBnd={''.join(fields.get('CapBnd', []))}, NoNewPrivs={''.join(fields.get('NoNewPrivs', []))}"
        )
        if rights.returncode != 0:
            problems.append(f"controlevlag exitcode {rights.returncode}: {rights.stderr.strip()[:160]}")
        if problems:
            detail += "; AFWIJKEND: " + "; ".join(problems[:6])
        ok = self.add(f"healthcheck zonder root-rechten ({label})", not problems, detail)
        return self.check_healthcheck_marker(label, root_start=root_start) and ok

    def check_healthcheck_marker(self, label: str, *, root_start: bool) -> bool:
        """C1.3-JL-03: het interne fase-argument van de healthcheck (`--na-wissel`, `--na-wissel-root`) is geen omweg.

        - Na een start als root: als root met `--na-wissel` wordt toch gewisseld en zijn de rechten in orde
          (exitcode 0); `docker exec --user 568:568` met `--na-wissel-root` slaat de wissel over (geen no_new_privs,
          volle bounding set) → rood (exitcode 1).
        - Custom User: als 568 met `--na-wissel` zonder echte wissel (docker exec zet geen no_new_privs) → rood."""
        if root_start:
            forced = docker("exec", self.name, HEALTHCHECK, "--toon-rechten", "--na-wissel", check=False)
            problems = healthcheck_problems(forced.stdout, root_start=True)
            if forced.returncode != 0:
                problems.append(f"exitcode {forced.returncode}: {forced.stderr.strip()[:160]}")
            ok = self.add(
                f"healthcheck als root met fase-argument wisselt toch ({label})", not problems,
                "exitcode 0, rechten na de wissel in orde" if not problems else "AFWIJKEND: " + "; ".join(problems[:4]),
            )
            bypass = docker(
                "exec", "--user", f"{APP_UID}:{APP_UID}", self.name, HEALTHCHECK, "", "--na-wissel-root", check=False
            )
        else:
            ok = True
            bypass = docker("exec", self.name, HEALTHCHECK, "", "--na-wissel", check=False)
        red = bypass.returncode == 1 and "rechtenwissel niet in orde" in bypass.stderr
        return self.add(
            f"healthcheck zonder echte wissel is rood ({label})", red,
            f"exitcode {bypass.returncode}; {bypass.stderr.strip()[:200]}",
        ) and ok

    def fetch(self, path: str, limit: int = 20_000_000) -> tuple[int, bytes]:
        with urllib.request.urlopen(f"http://127.0.0.1:{self.port}{path}", timeout=15) as resp:  # noqa: S310
            return resp.status, resp.read(limit)

    def server_health_ok(self) -> bool:
        try:
            return self.fetch("/health", 1000)[0] == 200
        except OSError:  # ook HTTPError (bijvoorbeeld 503) en een geweigerde verbinding
            return False

    def check_not_healthy_before_server(self) -> bool:
        """V-068: met de plugin en een lege /config meldt de image geen `healthy` voordat de server zelf antwoordt."""
        naam = "geen healthy voordat de server antwoordt (lege /config)"
        for _ in range(10):
            if self.server_health_ok():
                break  # de server antwoordt al: deze ronde zegt niets
            hc = docker("exec", self.name, HEALTHCHECK, check=False)
            status = docker("inspect", "-f", "{{if .State.Health}}{{.State.Health.Status}}{{end}}", self.name,
                            check=False).stdout.strip()
            if "Error response from daemon" in hc.stderr:
                return self.add(naam, False, f"docker exec mislukte: {hc.stderr.strip()[:200]}")
            if hc.returncode == 0 or status == "healthy":
                if not self.server_health_ok():
                    return self.add(naam, False, f"healthcheck exitcode {hc.returncode}, Docker-status '{status}', "
                                                 "terwijl /health nog niet antwoordt")
                continue  # de server kwam tussen de metingen op: opnieuw niet beslissend, volgende ronde
            return self.add(naam, True, f"/health antwoordt nog niet; healthcheck exitcode {hc.returncode}, "
                                        f"Docker-status '{status}'")
        return self.add(naam, False, "niet beslissend: de server antwoordde al vóór een bruikbare meting")

    def check_web_client(self) -> bool:
        """De meegeleverde web-client wordt door de server zelf geserveerd (één poort, geen aparte web-app)."""
        try:
            status, body = self.fetch("/web/index.html", 200_000)
        except OSError as exc:
            return self.add("web-client bereikbaar", False, str(exc)[:200])
        # De echte jelly-leon-web-build (JLW-0002): zichtbare naam "Jelly Leon" vóór het laden; stock heeft "Jellyfin".
        ok = status == 200 and WEB_TITLE in body
        self.add("web-client bereikbaar (Jelly Leon-build)", ok,
                 f"HTTP {status}; {len(body)} bytes; {WEB_TITLE.decode()} aanwezig={WEB_TITLE in body}")
        parser = AssetParser()
        parser.feed(body.decode("utf-8", errors="replace"))
        assets = [a for a in parser.assets if not urllib.parse.urlsplit(a).netloc]  # alleen eigen bestanden
        failed: list[str] = []
        total_bytes = 0
        for asset in assets:
            path = "/web/" + urllib.parse.urlsplit(asset).path.lstrip("/")
            try:
                asset_status, asset_body = self.fetch(path)
            except OSError as exc:
                failed.append(f"{asset}: {str(exc)[:80]}")
                continue
            total_bytes += len(asset_body)
            if asset_status != 200 or not asset_body:
                failed.append(f"{asset}: HTTP {asset_status}, {len(asset_body)} bytes")
        assets_ok = bool(assets) and not failed
        detail = f"{len(assets) - len(failed)}/{len(assets)} scripts/stylesheets uit index.html geladen ({total_bytes} bytes)"
        if failed:
            detail += "; mislukt: " + "; ".join(failed[:3])
        self.add("web-client: alle bundels uit index.html laden", assets_ok, detail)
        return ok and assets_ok

    def check_source_revisions(self) -> bool:
        """Herkomst (GPL 'bron beschikbaar'): label én bestand in de image noemen de verwachte web-commit."""
        expected = self.args.verwacht_web_ref
        label = docker(
            "image", "inspect", "-f", '{{index .Config.Labels "io.github.lvos04.jelly-leon.web.revision"}}', self.args.image
        ).stdout.strip()
        revisions = docker("exec", self.name, "cat", "/usr/share/doc/jelly-leon/SOURCE_REVISIONS", check=False).stdout
        ok = label == expected and f"web {expected}" in revisions.splitlines()
        return self.add(
            "herkomst web-client (label + SOURCE_REVISIONS)",
            ok,
            f"verwacht {expected}; label {label or '-'}; bestand: {' | '.join(revisions.split(chr(10))[:2]) or '-'}",
        )

    def check_datamap_version(self) -> bool:
        """De image legt zijn forkversie vast in de datamap (basis van de downgradeweigering)."""
        own = docker("exec", self.name, "cat", "/usr/share/doc/jelly-leon/VERSION", check=False).stdout.strip()
        text = docker("exec", self.name, "cat", f"/config/{DATAMAP_VERSION}", check=False).stdout
        ok = bool(own) and f"fork_version={own}" in text.splitlines()
        return self.add("datamap-versie vastgelegd", ok, f"image {own or '?'}; bestand: {text.strip().splitlines()[-1:] or '-'}")

    def helper_sh(self, script: str) -> str:
        """Testhulp: als root in een wegwerpcontainer zonder netwerk op de werkmap (bestanden zijn van 568)."""
        proc = docker(
            "run", "--rm", "--network", "none", "--entrypoint", "/bin/sh", "-v", f"{self.work}:/werk",
            self.args.image, "-c", script, timeout=300,
        )
        return proc.stdout

    def config_hashes(self) -> str:
        return self.helper_sh("cd /werk/config && find . -type f -print0 | sort -z | xargs -0 sha256sum")

    def expect_downgrade_refusal(self) -> bool:
        """JLT-61 b: een oudere image op een datamap van een nieuwere Jelly Leon start niet en wijzigt niets."""
        own = docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/cat", self.args.image,
                     "/usr/share/doc/jelly-leon/VERSION").stdout.strip()
        newer = "99.0.0-jl.0"
        self.helper_sh(
            f"printf 'fork_version={newer}\\n' > /werk/config/{DATAMAP_VERSION} && chown 568:568 /werk/config/{DATAMAP_VERSION}"
        )
        before = self.config_hashes()
        name = f"{self.name}-downgrade"
        self.remove(name)
        docker(*self.run_args(name, mounts=self.standard_mounts()))
        deadline = time.monotonic() + 60
        state = ""
        while time.monotonic() < deadline:
            state = docker("inspect", "-f", "{{.State.Status}} {{.State.ExitCode}}", name, check=False).stdout.strip()
            if state.startswith("exited"):
                break
            time.sleep(1)
        log = self.logs(name, 20)
        self.remove(name)
        after = self.config_hashes()
        refused = state.startswith("exited") and not state.endswith(" 0") and f"nieuwer dan deze image ({own})" in log
        unchanged = bool(before.strip()) and before == after
        files = len(before.strip().splitlines())
        last_line = log.strip().splitlines()[-1] if log.strip() else ""
        ok = self.add(
            "geweigerd: oudere image op een datamap van een nieuwere Jelly Leon (gesimuleerd: datamap-versie "
            f"{newer}, image {own})",
            refused and unchanged,
            f"{state}; /config byte-gelijk={unchanged} ({files} bestanden, sha256); {last_line[:220]}",
        )
        self.helper_sh(f"printf 'fork_version={own}\\n' > /werk/config/{DATAMAP_VERSION}")
        return ok

    def expect_custom_user_refusal(self) -> None:
        # Custom User 568 met een dataset die (nog) niet van 568 is: melden en stoppen, nooit stil doorstarten (§2.2).
        foreign_config = self.work / "config-niet-van-568"
        foreign_config.mkdir(mode=0o755)
        # De proefdraaier is in CI zelf 568; dan zou deze map wel van 568 zijn. Root is altijd een andere eigenaar.
        self.helper_sh("chown 0:0 /werk/config-niet-van-568")
        voor = foreign_config.stat()
        self.expect_refusal(
            "Custom User 568 met een /config die niet van 568 is",
            mounts=[f"{foreign_config}:/config", f"{self.cache}:/cache", f"{self.media}:/media/muziek:ro"],
            env=[],
            extra=["--user", f"{APP_UID}:{APP_UID}"],
            expected_text=f"/config is van gebruiker {voor.st_uid}, niet van {APP_UID}:",
        )
        na = foreign_config.stat()
        self.add(
            "Custom User: vreemde /config blijft leeg met dezelfde eigenaar en rechten",
            voor.st_uid != APP_UID and (voor.st_uid, voor.st_gid, voor.st_mode) == (na.st_uid, na.st_gid, na.st_mode)
            and not any(foreign_config.iterdir()),
            f"eigenaar {voor.st_uid} → {na.st_uid}; modus {oct(voor.st_mode & 0o7777)} → {oct(na.st_mode & 0o7777)}",
        )

    def media_fingerprint(self) -> list[tuple[str, int, int, int]]:
        result = []
        for path in sorted(self.media.rglob("*")):
            st = path.stat()
            result.append((str(path.relative_to(self.media)), st.st_uid, st.st_gid, st.st_mode))
        return result

    def expect_refusal(
        self,
        label: str,
        *,
        mounts: list[str],
        env: list[str],
        expected_text: str,
        extra: list[str] | None = None,
        command: list[str] | None = None,
    ) -> None:
        before = self.media_fingerprint()
        state, log = self.run_to_exit(f"{self.name}-neg", mounts=mounts, env=env, extra=extra, command=command)
        refused = state.startswith("exited") and not state.endswith(" 0") and expected_text in log
        untouched = self.media_fingerprint() == before
        last_line = log.strip().splitlines()[-1] if log.strip() else ""
        self.add(f"geweigerd: {label}", refused and untouched, f"{state}; media ongewijzigd={untouched}; {last_line[:200]}")

    def run_to_exit(
        self, name: str, *, mounts: list[str], env: list[str] | None = None, extra: list[str] | None = None,
        command: list[str] | None = None,
    ) -> tuple[str, str]:
        """Start een container die vanzelf moet stoppen; geeft "<status> <exitcode>" en de laatste logregels."""
        self.remove(name)
        docker(*self.run_args(name, mounts=mounts, env=env, extra=extra, command=command))
        deadline = time.monotonic() + 60
        state = ""
        while time.monotonic() < deadline:
            state = docker("inspect", "-f", "{{.State.Status}} {{.State.ExitCode}}", name, check=False).stdout.strip()
            if state.startswith("exited"):
                break
            time.sleep(1)
        log = self.logs(name, 20)
        self.remove(name)
        return state, log

    # ------------------------------------------------------------------ verloop
    def check_storage_modes(self) -> bool:
        """S-G1-16 deel 1c en 1f: /config in de image is 568:568 0755 (de start weigert een voor groep of anderen
        beschrijfbare map); /cache is 568:568 1777, zodat een tmpfs-/cache (neemt de modus van de imagemap over, niet de
        eigenaar) ook voor een Custom User schrijfbaar is (BN-1, R-HARDE-EIS-1)."""
        meting = docker("run", "--rm", "--network", "none", "--entrypoint", "sh", self.args.image, "-ec",
                        """stat -c '%u:%g %a' /config /cache; awk '$5 == "/cache" {print $4}' /proc/self/mountinfo""",
                        check=False).stdout.splitlines()
        image = " ".join(meting[:2]).split()
        # Leg de vorm van het echte anonieme volume vast zonder hostpaden of volume-ID’s in het rapport te zetten.
        wortel = meting[2] if len(meting) == 3 else ""
        delen = []
        for deel in wortel.split("/"):
            if deel not in ("", "volumes", "_data"):
                deel = "<volume>" if len(deel) == 64 else "<map>"
            delen.append(deel)
        tmpfs = docker("run", "--rm", "--network", "none", "--tmpfs", "/cache", "--entrypoint", "stat", self.args.image,
                       "-c", "%u:%g %a", "/cache", check=False).stdout.strip()
        ok = wortel.startswith("/") and image == ["568:568", "755", "568:568", "1777"] and tmpfs == "0:0 1777"
        return self.add("opslagmappen in de image: /config 568:568 0755, /cache 568:568 1777 (als tmpfs 0:0 1777)", ok,
                        f"image {image}; tmpfs {tmpfs}; wortel anonieme cache {'/'.join(delen)}")

    def api_client(self) -> stock_client_smoke.Client:
        return stock_client_smoke.Client(f"http://localhost:{self.port}", timeout=self.args.api_timeout)

    def api(self, method: str, path: str, token: str | None = None, body: object | None = None) -> tuple[int, object]:
        """Eén verzoek als de webclient van de rooktest (token None = zonder aanmelding)."""
        auth = {"Authorization": stock_client_smoke.auth_value(stock_client_smoke.CLIENTS["web"], token)} if token else {}
        return self.api_client().json(method, path, headers=auth, body=body)

    def login(self, user: str, password: str) -> tuple[str, str]:
        """(token, gebruikers-ID) van een gebruiker die de rooktest maakte; leeg als aanmelden mislukt."""
        auth = {"Authorization": stock_client_smoke.auth_value(stock_client_smoke.CLIENTS["web"])}
        status, body = self.api_client().json(
            "POST", "/Users/AuthenticateByName", headers=auth, body={"Username": user, "Pw": password})
        if status == 200 and isinstance(body, dict):
            return str(body.get("AccessToken", "")), str((body.get("User") or {}).get("Id", ""))
        return "", ""

    def plugin_storage_state(self) -> str:
        """Elke ingang van de eigen opslag van de plugin (data en cache) met soort, modus, eigenaar, grootte, mtime en sha256."""
        return self.helper_sh(
            "cd /werk && find config/data/jelly-leon cache/jelly-leon -printf '%p %y %m %U:%G %s %T@\\n' 2>/dev/null | sort; "
            "find config/data/jelly-leon cache/jelly-leon -type f -exec sha256sum {} + 2>/dev/null | sort"
        )

    def check_storage_fallback(self, first: dict) -> bool:
        """S-G1-16 deel 1f (R-HARDE-EIS-4; B3 uit deel 1d) met de echte server: de eigen pluginopslag is onveilig
        (data/jelly-leon 0775). De server blijft gezond, afspelen en kijkgegevens werken, de pluginroutes geven 503 (anoniem
        401, onbevoegd 403, Hub 401), een gebruiker verwijderen werkt, de plugin schrijft niets en meldt het één keer; na
        herstel en herstart is de plugin weer aan en zijn de kijkgegevens gelijk. Rood als de plugin terugvalt naar de oude
        registratie (dan start de server niet)."""
        self.remove(self.name)
        self.helper_sh("mkdir -p /werk/config/data/jelly-leon && chown 568:568 /werk/config/data/jelly-leon "
                       "&& chmod 0775 /werk/config/data/jelly-leon")
        before = self.plugin_storage_state()
        self.start()
        if not self.wait_healthy("eigen pluginopslag onveilig"):
            return False
        item, user = first["item_id"], first["gebruiker_id"]
        admin, _ = self.login(*SMOKE_ADMIN)
        hub, _ = self.login(*SMOKE_HUB)
        status, body = self.api("GET", "/media/v1/modules", admin)
        code = body.get("code") if isinstance(body, dict) else None
        checks = {
            "pluginroute beheerder 503 storage_unavailable": status == 503 and code == "storage_unavailable",
            "pluginroute anoniem 401": self.api("GET", "/media/v1/modules")[0] == 401,
            "pluginroute onbevoegd 403": bool(hub) and self.api("GET", "/media/v1/modules", hub)[0] == 403,
            "Hub-route zonder Hub-token 401": self.api("GET", "/connector/v1/health")[0] == 401,
        }
        played = self.api("POST", f"/UserPlayedItems/{item}?userId={user}", admin)[0]
        favorite = self.api("POST", f"/UserFavoriteItems/{item}?userId={user}", admin)[0]
        resume = self.api("POST", f"/UserItems/{item}/UserData?userId={user}", admin, {"PlaybackPositionTicks": 25000000})[0]
        data = self.user_data(admin, item, user)
        checks["kijkgegevens zetten en lezen (gezien, favoriet, hervatpunt)"] = (played, favorite, resume) == (200, 200, 200) and data == (
            True, True, 25000000)
        auth = {"Authorization": stock_client_smoke.auth_value(stock_client_smoke.CLIENTS["web"], admin)}
        stream = stock_client_smoke.Client(f"http://127.0.0.1:{self.port}").request("GET", f"/Audio/{item}/stream?static=true", headers=auth)
        checks["afspelen (statische stream)"] = stream[0] == 200 and len(stream[2]) > 0
        status, nieuw = self.api("POST", "/Users/New", admin, {"Name": "jl-terugval-proef", "Password": "jl-terugval-niet-geheim"})
        new_id = nieuw.get("Id") if isinstance(nieuw, dict) else None
        checks["gebruiker verwijderen werkt"] = bool(new_id) and self.api("DELETE", f"/Users/{new_id}", admin)[0] == 204
        warnings = self.logs(self.name, 5000).count("alleen de plugin is uitgeschakeld")
        checks["precies één opslagmelding"] = warnings == 1
        self.remove(self.name)
        checks["plugin schreef niets in de eigen opslag"] = self.plugin_storage_state() == before
        ok = self.add("teruggevallen plugin met de echte server", all(checks.values()),
                      "; ".join(f"{naam}={'ja' if goed else 'NEE'}" for naam, goed in checks.items()))
        self.helper_sh("chmod 0755 /werk/config/data/jelly-leon")
        self.start()
        if not self.wait_healthy("eigen pluginopslag hersteld"):
            return False
        admin, _ = self.login(*SMOKE_ADMIN)
        modules = self.api("GET", "/media/v1/modules", admin)[0]
        same = self.user_data(admin, item, user) == data
        ok = self.add("na herstel en herstart: plugin aan, kijkgegevens gelijk", modules == 200 and same,
                      f"GET /media/v1/modules {modules}; gezien/favoriet/hervatpunt gelijk={same}") and ok
        self.remove(self.name)
        return ok

    def user_data(self, token: str, item: str, user: str) -> tuple[object, object, object]:
        """(gezien, favoriet, hervatpunt) van één item voor één gebruiker."""
        _, body = self.api("GET", f"/UserItems/{item}/UserData?userId={user}", token)
        body = body if isinstance(body, dict) else {}
        return body.get("Played"), body.get("IsFavorite"), body.get("PlaybackPositionTicks")

    def check_tmpfs_cache_starts(self, first: dict) -> bool:
        """S-G1-16 deel 1f (BN-1, R-HARDE-EIS-1): /cache als tmpfs zoals het TrueNAS-formulier hem rendert (alleen size; hier
        2560 MiB, want de server eist 2 GiB vrij), als root en als Custom User 568: healthy, rooktest, en de plugin is niet
        teruggevallen (modules 200, geen opslagmelding). Deel 1g (R-VEILIG-1f-1): ook als root houdt de tmpfs de eigenaar en
        modus van Docker (0:0 1777); de start wisselt een tmpfs nooit van eigenaar."""
        ok = True
        mounts = [f"{self.config}:/config", f"{self.media}:/media/muziek:ro"]
        for label, extra in (("root", []), ("Custom User 568:568", ["--user", f"{APP_UID}:{APP_UID}"])):
            self.remove(self.name)
            docker(*self.run_args(self.name, mounts=mounts, extra=["--tmpfs", TMPFS_CACHE, *extra]))
            if not self.wait_healthy(f"/cache als tmpfs, {label}") or not self.smoke(f"tmpfs-cache {label}", "herstart", first):
                ok = False
                continue
            token, _ = self.login(*SMOKE_ADMIN)
            status, _ = self.api("GET", "/media/v1/modules", token) if token else (0, None)
            log = self.logs(self.name, 400)
            fallback = "alleen de plugin is uitgeschakeld" in log
            ok = self.add(f"plugin aan met /cache als tmpfs ({label})", status == 200 and not fallback,
                          f"GET /media/v1/modules als beheerder: HTTP {status}; opslagmelding in het serverlog: {fallback}") and ok
            cache = docker("exec", self.name, "stat", "-c", "%u:%g %a", "/cache", check=False).stdout.strip()
            ok = self.add(f"tmpfs-/cache niet van eigenaar of modus gewisseld ({label})", cache == "0:0 1777",
                          f"/cache in de draaiende container: {cache}") and ok
        self.remove(self.name)
        return ok

    def check_truenas_apps_preset(self) -> bool:
        """INSTALLATIE-V1-HERSTEL: lege datasets zoals de TrueNAS-preset Apps ze geeft (568:568, groep mag schrijven, ook
        overerfbaar voor nieuwe mappen). Eerst zoals het formulier (root, Docker-standaardcapabilities), daarna zoals Custom
        User 568 zonder enige capability en met no-new-privileges: beide healthy, zonder rechten aan te passen."""
        ok = True
        self.helper_sh("mkdir -p /werk/config-apps /werk/cache-apps && chown 568:568 /werk/config-apps /werk/cache-apps"
                       " && chmod 0770 /werk/config-apps /werk/cache-apps")
        mounts = [f"{self.work / 'config-apps'}:/config", f"{self.work / 'cache-apps'}:/cache", f"{self.media}:/media/muziek:ro"]
        for label, extra in (
            ("TrueNAS-standaard: root, standaardcapabilities", []),
            ("568:568, cap-drop ALL, no-new-privileges",
             ["--user", f"{APP_UID}:{APP_UID}", "--cap-drop", "ALL", "--security-opt", "no-new-privileges"]),
        ):
            self.remove(self.name)
            docker(*self.run_args(self.name, mounts=mounts, extra=extra))
            if not self.wait_healthy(f"datasetpreset Apps (0770, 568:568), {label}"):
                ok = False
        self.remove(self.name)
        return ok

    def expect_visible_refusal(self) -> bool:
        """INSTALLATIE-V1-HERSTEL: TrueNAS toont het log van een gestopte app niet. Een geweigerde start schrijft een
        Nederlandse FOUT-regel en blijft daarna nog minstens 60 s draaien; docker stop beëindigt haar direct."""
        name = f"{self.name}-zichtbaar"
        self.remove(name)
        docker(*self.run_args(name, mounts=self.standard_mounts(), command=["--datadir", "/jl-data"], fout_wacht=None))
        time.sleep(20)
        state = docker("inspect", "-f", "{{.State.Status}}", name, check=False).stdout.strip()
        log = self.logs(name, 20)
        begin = time.monotonic()
        docker("stop", "-t", "30", name, check=False, timeout=60)
        duur = time.monotonic() - begin
        code = docker("inspect", "-f", "{{.State.ExitCode}}", name, check=False).stdout.strip()
        self.remove(name)
        ok = state == "running" and "FOUT: opdrachtregeloptie" in log and "stopt over 60 seconden" in log
        return self.add("geweigerde start blijft zichtbaar (log, 60 s actief, stop direct)", ok and duur < 10 and code not in ("", "0"),
                        f"na 20 s: {state}; docker stop {duur:.1f} s, exitcode {code}; {log.strip().splitlines()[-1:]}")

    def expect_shared_config_refusal(self) -> bool:
        """S-G1-16 deel 1c, actor (b): een andere gebruiker (deze testgebruiker, niet 568) legt in een te ruim gedeelde
        /config vóór de start een koppeling op de tijdelijke naam van de start (PID 1) naar de serverdatabase. De start
        weigert vóór de eigenaarswissel; de synthetische database blijft byte-gelijk."""
        shared = self.work / "config-gedeeld"
        (shared / "data").mkdir(parents=True)
        (shared / "jelly-leon").mkdir()
        database = shared / "data" / "jellyfin.db"
        database.write_bytes(b"SQLite format 3\x00synthetische kijkgegevens")
        (shared / "jelly-leon" / "datamap-versie.tmp.1").symlink_to("../data/jellyfin.db")
        shared.chmod(0o777)
        (shared / "jelly-leon").chmod(0o777)
        before = database.read_bytes()
        self.expect_refusal(
            "/config voor anderen beschrijfbaar, koppeling van een andere gebruiker naar de serverdatabase",
            mounts=[f"{shared}:/config", f"{self.cache}:/cache", f"{self.media}:/media/muziek:ro"],
            env=[],
            expected_text="/config is voor groep of anderen beschrijfbaar (modus 777)",
        )
        ok = database.read_bytes() == before and shared.stat().st_uid == os.getuid()
        return self.add("gedeelde /config: serverdatabase byte-gelijk, geen eigenaarswissel", ok, f"eigenaar {shared.stat().st_uid}")

    def expect_plugin_entry_repair(self, plugin_dir: str) -> bool:
        """S-G1-16 deel 1f (BN-2; R-HARDE-EIS-2, R-VEILIG-4; eerder deel 1e, R-TECH-1): in de eigen pluginmap is de DLL een
        koppeling naar de serverdatabase en meta.json een harde koppeling (zoals na ontdubbelen) naar een back-up. Als root en
        als Custom User (deze testgebruiker) verwijdert de start die ingangen zelf, zonder iets te volgen, plaatst de DLL en
        start de server; database en back-up blijven byte-gelijk. De server is hier een nep-server (de synthetische
        database is geen echte); de echte server start op de pluginmap in de stappen ervoor."""
        stub = self.work / "nep-server"
        stub.write_text('#!/bin/sh\necho "NEPSERVER uid=$(id -u)"\n', encoding="utf-8")
        stub.chmod(0o755)
        ok = True
        for label, extra in (("root", []), ("Custom User", ["--user", f"{os.getuid()}:{os.getgid()}"])):
            base = self.work / ("pluginherstel-" + label.replace(" ", "-").lower())
            config, cache = base / "config", base / "cache"
            plugin = config / "plugins" / plugin_dir
            for directory in (config / "data", config / "backup", plugin, cache):
                directory.mkdir(parents=True)
            for directory in (base, config, config / "data", config / "backup", config / "plugins", plugin, cache):
                directory.chmod(0o755)
            database, backup = config / "data" / "jellyfin.db", config / "backup" / "meta.json"
            database.write_bytes(b"SQLite format 3\x00synthetische kijkgegevens")
            backup.write_text('{"status": "Active"}', encoding="utf-8")
            for path in (database, backup):
                path.chmod(0o644)
            (plugin / "Jellyfin.Plugin.JellyLeon.dll").symlink_to("/config/data/jellyfin.db")
            os.link(backup, plugin / "meta.json")
            state, log = self.run_to_exit(
                f"{self.name}-herstel", mounts=[f"{config}:/config", f"{cache}:/cache", f"{stub}:/jellyfin/jellyfin:ro"],
                extra=extra,
            )
            entries = sorted((p.name, p.is_file() and not p.is_symlink(), p.lstat().st_nlink) for p in plugin.iterdir())
            same = (database.read_bytes() == b"SQLite format 3\x00synthetische kijkgegevens"
                    and backup.read_text(encoding="utf-8") == '{"status": "Active"}' and backup.stat().st_nlink == 1)
            started = state == "exited 0" and "NEPSERVER" in log and "hersteld zonder een koppeling te volgen" in log
            ok = self.add(
                f"hersteld: plugin-DLL als koppeling en meta.json als harde koppeling ({label}, nep-server)",
                started and same and entries == [("Jellyfin.Plugin.JellyLeon.dll", True, 1)],
                f"{state}; serverdatabase en back-up byte-gelijk={same}; pluginmap {entries}; herstelregel in het log="
                f"{'hersteld zonder een koppeling te volgen' in log}",
            ) and ok
        return ok

    def expect_plugin_link_refusal(self) -> bool:
        """S-G1-16 deel 1f (R-VEILIG-1): de pluginconfiguratie die de server leest en schrijft
        (plugins/configurations/Jellyfin.Plugin.JellyLeon.xml) is een koppeling naar de serverdatabase. Als root en als
        Custom User (deze testgebruiker, eigenaar van de mappen) weigert de start vóór het vastleggen van de versie, de
        eigenaarswissel of een schrijfactie; database, eigenaren, rechten en koppelingen blijven gelijk. Daarvóór: de
        eigen pluginmap met vreemde ingangen wordt zelf hersteld (expect_plugin_entry_repair)."""
        names = docker("run", "--rm", "--network", "none", "--entrypoint", "/bin/ls", self.args.image,
                       "/usr/share/jelly-leon/plugins", check=False).stdout.split()
        ok = self.add("meegeleverde Jelly Leon-pluginmap in de image", len(names) == 1, " ".join(names) or "niet gevonden")
        ok = self.expect_plugin_entry_repair(names[0] if len(names) == 1 else "JellyLeon_onbekend") and ok
        cases = (
            ("pluginconfiguratie", "configkoppeling", Path("plugins/configurations/Jellyfin.Plugin.JellyLeon.xml"),
             "is geen gewoon bestand met één naam"),
        )
        for what, folder, rel, text in cases:
            for label, extra in (("root", []), ("Custom User", ["--user", f"{os.getuid()}:{os.getgid()}"])):
                base = self.work / (folder + "-" + label.replace(" ", "-").lower())
                config, cache = base / "config", base / "cache"
                for directory in (config / "data", config / rel.parent, cache):
                    directory.mkdir(parents=True)
                for directory in (base, config, config / "data", cache, *[config / p for p in rel.parents if p != Path(".")]):
                    directory.chmod(0o755)
                database = config / "data" / "jellyfin.db"
                database.write_bytes(b"SQLite format 3\x00synthetische kijkgegevens")
                database.chmod(0o644)
                (config / rel).symlink_to("/config/data/jellyfin.db")
                before = tree_state(config)
                self.expect_refusal(
                    f"{what} als koppeling naar de serverdatabase ({label})",
                    mounts=[f"{config}:/config", f"{cache}:/cache", f"{self.media}:/media/muziek:ro"],
                    env=[],
                    extra=extra,
                    expected_text=text,
                )
                same = tree_state(config) == before
                ok = self.add(
                    f"{folder} ({label}): /config ongewijzigd, serverdatabase byte-gelijk", same,
                    f"modus, eigenaar, inhoud en koppelingen gelijk={same}",
                ) and ok
        return ok

    def check_lane_wrapper(self) -> bool:
        lines = docker("run", "--rm", "--network", "none", "--user", f"{APP_UID}:{APP_UID}", "--entrypoint", "sh",
                       self.args.image, "-c", LANE_SCRIPT, check=False).stdout.splitlines()
        problems = lane_wrapper_problems(lines)
        return self.add("lanewrapper: root-eigendom, niet beschrijfbaar voor 568, ffprobe-koppeling, JELLYFIN_FFMPEG, doorgifte",
                        not problems, "; ".join(problems) or " | ".join(lines[-2:]))

    def run(self) -> bool:
        for directory in (self.config, self.cache, self.media):
            directory.mkdir(parents=True)
        # Zoals een correcte dataset: alleen de eigenaar schrijft (de umask van de testmachine telt niet mee).
        self.config.chmod(0o755)
        self.cache.chmod(0o755)
        self.media.chmod(0o755)  # anders weigert assert_private_dir een 775-mediamap (umask 0002) vóór de verwachte weigering
        self.check_storage_modes()
        self.check_lane_wrapper()
        subprocess.run([sys.executable, str(MAKE_MEDIA), str(self.media)], check=True, capture_output=True)
        media_before = self.media_fingerprint()
        try:
            self.start()
            if not self.check_not_healthy_before_server():
                return False
            if not self.wait_healthy("eerste start, lege opslag"):
                return False
            first = self.smoke("eerste start", "nieuw")
            if not first:
                return False
            self.check_process_and_ownership()
            self.check_datamap_version()
            self.check_all_processes("eerste start", root_start=True)
            self.check_healthcheck("start als root", root_start=True)
            self.check_web_client()
            if self.args.verwacht_web_ref:
                self.check_source_revisions()

            docker("restart", self.name, timeout=180)
            if not self.wait_healthy("na docker restart") or not self.smoke("na herstart", "herstart", first):
                return False

            self.remove(self.name)
            self.start()
            if not self.wait_healthy("nieuwe container, zelfde opslag"):
                return False
            if not self.smoke("nieuwe container", "herstart", first):
                return False
            self.check_process_and_ownership()
            self.check_all_processes("nieuwe container", root_start=True)

            # "Custom User 568" aangevinkt in het formulier: geen eigenaarschapsstap; de image zet zelf no_new_privs.
            self.remove(self.name)
            docker(*self.run_args(self.name, mounts=self.standard_mounts(), extra=["--user", f"{APP_UID}:{APP_UID}"]))
            if not self.wait_healthy("Custom User 568:568"):
                return False
            if not self.smoke("Custom User 568:568", "herstart", first):
                return False
            self.check_all_processes("Custom User 568:568", root_start=False)
            self.check_healthcheck("Custom User 568:568", root_start=False)
            self.check_tmpfs_cache_starts(first)
            self.check_storage_fallback(first)
            self.add("mediamap onaangeroerd", self.media_fingerprint() == media_before, "eigenaar/rechten ongewijzigd")
        finally:
            self.remove(self.name)

        self.expect_downgrade_refusal()
        self.expect_refusal(
            "geen opslagregel voor /cache (anoniem Docker-volume)",
            mounts=[f"{self.config}:/config", f"{self.media}:/media/muziek:ro"],
            env=[],
            expected_text="anoniem Docker-volume",
        )
        self.expect_refusal(
            "JELLYFIN_CACHE_DIR wijst naar de mediamap",
            mounts=self.standard_mounts(),
            env=["JELLYFIN_CACHE_DIR=/media/muziek"],
            expected_text="buiten /config of /cache",
        )
        # Opslagtype tmpfs in het formulier: zonder weigering zou de server 'healthy' worden, na elke herstart een lege
        # database hebben en de startwizard weer anoniem aanbieden (gemeten in de review P0-afronding).
        self.expect_refusal(
            "/config als tmpfs (werkgeheugen)",
            mounts=[f"{self.cache}:/cache", f"{self.media}:/media/muziek:ro"],
            env=[],
            extra=["--tmpfs", "/config"],
            expected_text="staat in het werkgeheugen (tmpfs)",
        )
        # Deel 1g (R-VEILIG-1f-2): een tmpfs van precies 2048 MiB laat de server weigeren (Engelse fout, herstartlus); de start
        # weigert hem eerder met één Nederlandse regel.
        self.expect_refusal(
            "/cache als tmpfs van 2048 MiB (te klein voor de server)",
            mounts=[f"{self.config}:/config", f"{self.media}:/media/muziek:ro"],
            env=[],
            extra=["--tmpfs", "/cache:size=2147483648"],
            expected_text="minstens 2560 MiB",
        )
        # Deel 1h (R-EERLIJK-5): de start wijzigt een tmpfs nooit; met modus 0755 van root kan de server (568) er niet in
        # schrijven (gemeten: "Access to the path '/cache/.jellyfin-cache' is denied"). De app-fase weigert in het Nederlands.
        self.expect_refusal(
            "/cache als tmpfs met modus 0755 van root (niet schrijfbaar voor de app)",
            mounts=[f"{self.config}:/config", f"{self.media}:/media/muziek:ro"],
            env=[],
            extra=["--tmpfs", f"{TMPFS_CACHE},mode=0755"],
            expected_text="waarin de app-gebruiker 568:568 niet mag schrijven",
        )
        self.expect_refusal(
            "JELLYFIN_CONFIG_DIR in de container zelf",
            mounts=self.standard_mounts(),
            env=["JELLYFIN_CONFIG_DIR=/jl-config"],
            expected_text="in de container zelf",
        )
        self.expect_refusal(
            "padoptie --datadir in het veld Command",
            mounts=self.standard_mounts(),
            env=[],
            command=["--datadir", "/jl-data"],
            expected_text="opdrachtregeloptie '--datadir'",
        )
        self.expect_custom_user_refusal()
        self.check_truenas_apps_preset()
        self.expect_visible_refusal()
        self.expect_shared_config_refusal()
        self.expect_plugin_link_refusal()
        return bool(self.steps) and all(step["geslaagd"] for step in self.steps)

    def cleanup(self) -> bool:
        """Werkmap opruimen; veel is van 568 (ook na de herstelproef als root), dus via een wegwerpcontainer (geen sudo)."""
        docker(
            "run", "--rm", "--network", "none", "--entrypoint", "/usr/bin/find", "-v", f"{self.work}:/werk", self.args.image,
            "/werk", "-mindepth", "1", "-delete", check=False, timeout=120,
        )
        shutil.rmtree(self.work, ignore_errors=True)
        return not self.work.exists()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Levenscyclustest van de Jelly Leon-image (Docker, Sim-getest).")
    parser.add_argument("--image", required=True, help="te testen image (lokaal gebouwd, bv. jelly-leon:test)")
    parser.add_argument("--expected-version", required=True, help="upstream-versie die de server moet melden")
    parser.add_argument("--werkmap", default=None, help="map voor tijdelijke opslag (standaard: systeem-tmp)")
    parser.add_argument(
        "--behoud-werkmap", dest="keep_workdir", action="store_true",
        help="werkmap ook bij succes laten staan (bij falen blijft hij altijd staan, ter diagnose)",
    )
    parser.add_argument("--health-timeout", type=float, default=240)
    parser.add_argument("--api-timeout", type=float, default=15, help="wachttijd per lokaal API-verzoek in seconden")
    parser.add_argument("--report", help="pad voor het JSON-rapport")
    parser.add_argument("--opmerking", default="", help="vrije toelichting in het rapport (bv. herkomst web-client)")
    parser.add_argument(
        "--verwacht-web-ref", dest="verwacht_web_ref", default="",
        help="commit van jelly-leon-web die in label en /usr/share/doc/jelly-leon/SOURCE_REVISIONS moet staan",
    )
    args = parser.parse_args(argv)
    lifecycle = Lifecycle(args)
    started = utc_now()
    try:
        passed = lifecycle.run()
    except (RuntimeError, TimeoutError, subprocess.TimeoutExpired) as exc:
        lifecycle.add("uitvoering", False, str(exc)[:500])
        passed = False
    result = {
        "soort": "Sim-getest (Docker op de bouwmachine; geen echte NAS, geen TrueNAS-formulier)",
        "image": args.image,
        "opmerking": args.opmerking,
        "gestart": started,
        "klaar": utc_now(),
        "geslaagd": passed,
        "stappen": lifecycle.steps,
        "werkmap": str(lifecycle.work),
    }
    if passed and not args.keep_workdir:
        result["werkmap"] += " (opgeruimd)" if lifecycle.cleanup() else " (opruimen mislukt)"
    if args.report:
        Path(args.report).write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    ok = sum(step["geslaagd"] for step in lifecycle.steps)
    print(f"RESULTAAT: {'GESLAAGD' if passed else 'MISLUKT'} ({ok}/{len(lifecycle.steps)})")
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
