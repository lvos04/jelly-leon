import contextlib
import json
import os
import signal
import socket
import subprocess
import sys
import threading
import time
from pathlib import Path

import pytest
from jl_werker import bewaking, opdrachten


def frame(inhoud: bytes) -> bytes:
    return bewaking.KOP.pack(len(inhoud)) + inhoud


def lees(sock: socket.socket) -> dict | None:
    """Het volgende antwoord; None als de dienst de verbinding sloot (ook met een reset bij ongelezen invoer)."""
    try:
        kop = bewaking.lees_precies(sock, 4)
    except ConnectionResetError:
        return None
    if kop is None:
        return None
    return json.loads(bewaking.lees_precies(sock, bewaking.KOP.unpack(kop)[0]))


def verbinding(uid: int, taken: bewaking.Taken | None = None):
    """Een socketpaar: de dienstkant draait in een draad; SO_PEERCRED geeft de echte gegevens van dit proces."""
    klant, dienst = socket.socketpair(socket.AF_UNIX, socket.SOCK_STREAM)
    draad = threading.Thread(target=bewaking.bedien_verbinding, args=(dienst, taken or bewaking.Taken(), uid), daemon=True)
    draad.start()
    klant.settimeout(30)
    return klant, draad


def leeft(pid: int) -> bool:
    try:
        return Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()[0] != "Z"
    except FileNotFoundError:
        return False


@pytest.fixture
def nep_ffmpeg(tmp_path, monkeypatch):
    """Een nep-ffmpeg in een eigen map: vaste programma's blijven vast, alleen de map wijkt af in de test."""
    def maak(code: str) -> Path:
        programma = tmp_path / "bin" / "ffmpeg"
        programma.parent.mkdir(exist_ok=True)
        programma.write_text(f"#!{sys.executable}\n{code}\n")
        programma.chmod(0o755)
        monkeypatch.setattr(opdrachten, "FFMPEG_MAP", programma.parent)
        return programma
    return maak


def test_ping_en_een_bericht_van_precies_1_mib():
    klant, _ = verbinding(os.getuid())
    with klant:
        klant.sendall(frame(b'{"taak":"ping"}'))
        assert lees(klant) == {"antwoord": "pong"}
        klant.sendall(frame(b'{"taak":"ping"}'.ljust(bewaking.MAX_BERICHT)))
        assert lees(klant) == {"antwoord": "pong"}


def test_bericht_van_1_mib_plus_1_byte_sluit_de_verbinding_met_foutcode():
    klant, draad = verbinding(os.getuid())
    with klant:
        klant.sendall(bewaking.KOP.pack(bewaking.MAX_BERICHT + 1))
        assert lees(klant) == {"fout": "payload_too_large"}
        draad.join(5)
        assert not draad.is_alive()
        assert lees(klant) is None


@pytest.mark.parametrize("inhoud", [b"\xff", b"[]", b'{"taak":"ping","extra":1}', b'{"taak":"wis"}', b"[" * 5000,
                                    b'{"taak":"gereedschap","tool":"sh","argumenten":["-c","id"]}',
                                    b'{"taak":"gereedschap","tool":"ffmpeg","argumenten":["-i","/etc/passwd","-f","null","-"]}',
                                    b'{"taak":"gereedschap","tool":"ffmpeg","argumenten":["-i","/media/../etc/passwd","-f","null","-"]}'])
def test_ongeldig_bericht_sluit_de_verbinding_met_foutcode(inhoud):
    klant, draad = verbinding(os.getuid())
    with klant:
        klant.sendall(frame(inhoud))
        assert lees(klant) == {"fout": "validation_error"}
        draad.join(5)
        assert not draad.is_alive()


def test_verbinding_van_een_andere_uid_wordt_geweigerd_zonder_antwoord():
    klant, draad = verbinding(os.getuid() + 1)
    with klant:
        with contextlib.suppress(BrokenPipeError, ConnectionResetError):  # de dienst mag al dicht zijn vóór het verzoek
            klant.sendall(frame(b'{"taak":"ping"}'))
        assert lees(klant) is None
        draad.join(5)
        assert not draad.is_alive()


def test_invoer_alleen_uit_de_mediamap_en_de_eigen_mappen_ook_na_een_koppeling(tmp_path, monkeypatch):
    media = tmp_path / "media"
    media.mkdir()
    (media / "naar-etc").symlink_to("/etc")
    monkeypatch.setattr(bewaking, "INVOER", (media,))
    assert bewaking.invoer_toegestaan(str(media / "film.mkv"))
    assert bewaking.invoer_toegestaan("-") and bewaking.invoer_toegestaan("pipe:1")
    assert not bewaking.invoer_toegestaan(str(media / "naar-etc" / "passwd"))
    assert not bewaking.invoer_toegestaan("/etc/passwd")


def test_socketmap_moet_een_eigen_map_met_0700_zijn(tmp_path):
    uid = os.getuid()
    assert bewaking.controleer_map(tmp_path / "ontbreekt", uid) == "run_map_ontbreekt"
    map_ = tmp_path / "run"
    map_.mkdir(mode=0o700)
    map_.chmod(0o700)
    assert bewaking.controleer_map(map_, uid) is None
    assert bewaking.controleer_map(map_, uid + 1) == "run_map_eigenaar"
    map_.chmod(0o750)
    assert bewaking.controleer_map(map_, uid) == "run_map_rechten"
    koppeling = tmp_path / "koppeling"
    koppeling.symlink_to(map_)
    assert bewaking.controleer_map(koppeling, uid) == "run_map_ongeldig"


def test_dienst_start_niet_bij_een_onveilige_map(tmp_path):
    map_ = tmp_path / "run"
    map_.mkdir(mode=0o755)
    map_.chmod(0o755)
    assert bewaking.dien(map_, os.getuid(), threading.Event()) == 3
    assert not (map_ / bewaking.SOCKET_NAAM).exists()


def test_dienst_op_een_echte_socket_met_0600(tmp_path):
    map_ = tmp_path / "run"
    map_.mkdir(mode=0o700)
    map_.chmod(0o700)
    stoppen = threading.Event()
    draad = threading.Thread(target=bewaking.dien, args=(map_, os.getuid(), stoppen), daemon=True)
    draad.start()
    pad = map_ / bewaking.SOCKET_NAAM
    for _ in range(100):
        if pad.exists():
            break
        time.sleep(0.02)
    assert pad.stat().st_mode & 0o777 == 0o600
    with socket.socket(socket.AF_UNIX) as klant:
        klant.connect(str(pad))
        klant.sendall(frame(b'{"taak":"ping"}'))
        assert lees(klant) == {"antwoord": "pong"}
        klant.sendall(frame(b'{"taak":"stop"}'))
        assert lees(klant) == {"stand": "stopt"}
    draad.join(5)
    assert stoppen.is_set() and not draad.is_alive()
    assert not pad.exists()


def test_shellteken_in_een_argument_wordt_letterlijk_doorgegeven(tmp_path, nep_ffmpeg):
    log = tmp_path / "argv.json"
    nep_ffmpeg(f"import json, sys\nopen({str(log)!r}, 'w').write(json.dumps(sys.argv[1:]))\nsys.stdout.write('abc')")
    merkteken = tmp_path / "uitgevoerd"
    bron = f"/media/film; touch {merkteken} $(touch {merkteken}) `touch {merkteken}`"
    klant, _ = verbinding(os.getuid())
    with klant:
        verzoek = {"taak": "gereedschap", "tool": "ffmpeg", "argumenten": ["-i", bron, "-f", "null", "-"]}
        klant.sendall(frame(json.dumps(verzoek).encode()))
        assert lees(klant) == {"klaar": {"exitcode": 0, "uitvoer_bytes": 3}}
    assert json.loads(log.read_text()) == ["-nostdin", "-protocol_whitelist", "file,pipe", "-i", bron, "-f", "null", "-"]
    assert not merkteken.exists()


def test_tool_die_sigterm_negeert_is_na_5_s_weg_met_zijn_kind(tmp_path, nep_ffmpeg):
    pids = tmp_path / "pids"
    nep_ffmpeg(
        "import os, signal, time\n"
        "signal.signal(signal.SIGTERM, signal.SIG_IGN)\n"
        "kind = os.fork()\n"
        "if kind == 0:\n    time.sleep(120)\n    os._exit(0)\n"
        f"open({str(pids)!r}, 'w').write(f'{{os.getpid()}} {{kind}}')\n"
        "time.sleep(120)"
    )
    bewaking.subreaper()  # zoals de dienst: een wees van de tool komt bij dit proces terecht
    taken = bewaking.Taken()
    uitkomst = {}
    draad = threading.Thread(target=lambda: uitkomst.update(taken.voer_uit("ffmpeg", ["-i", "/media/a", "-f", "null", "-"])))
    draad.start()
    for _ in range(250):
        if pids.exists() and pids.read_text().count(" ") == 1:
            break
        time.sleep(0.02)
    tool, kind = map(int, pids.read_text().split())
    begin = time.monotonic()
    taken.stop_alles()
    duur = time.monotonic() - begin
    draad.join(5)
    assert 5.0 <= duur < 8.0
    assert not leeft(tool) and not leeft(kind)
    assert not Path(f"/proc/{kind}").exists()  # ook geen zombie: opgeruimd
    assert uitkomst["klaar"]["exitcode"] == -signal.SIGKILL


def test_pauzeren_en_hervatten_zijn_idempotent_en_raken_de_hele_groep(nep_ffmpeg, tmp_path):
    pids = tmp_path / "pids"
    nep_ffmpeg(f"import os, time\nopen({str(pids)!r}, 'w').write(str(os.getpid()))\ntime.sleep(120)")
    taken = bewaking.Taken()
    draad = threading.Thread(target=taken.voer_uit, args=("ffmpeg", ["-i", "/media/a", "-f", "null", "-"]), daemon=True)
    draad.start()
    for _ in range(250):
        if pids.exists() and pids.read_text():
            break
        time.sleep(0.02)
    tool = int(pids.read_text())

    def toestand() -> str:
        time.sleep(0.2)
        return Path(f"/proc/{tool}/stat").read_text().rsplit(")", 1)[1].split()[0]

    for _ in range(2):
        assert bewaking.antwoord({"taak": "pauzeer"}, taken) == {"stand": "gepauzeerd", "groepen": 1}
        assert toestand() == "T"
    assert bewaking.antwoord({"taak": "gereedschap", "tool": "ffmpeg", "argumenten": ["-version"]}, taken) == {"fout": "worker_unavailable"}
    for _ in range(2):
        assert bewaking.antwoord({"taak": "hervat"}, taken) == {"stand": "klaar", "groepen": 1}
        assert toestand() == "S"
    taken.stop_alles()
    draad.join(8)


def test_stam_ruimt_de_tool_op_na_een_harde_stop_van_de_dienst(tmp_path):
    """Dienst hard gestopt (SIGKILL) terwijl een tool loopt: de stam stopt de toolgroep, ruimt alles op en eindigt met 1."""
    pids = tmp_path / "pids"
    dienst = tmp_path / "dienst.py"
    dienst.write_text(
        "import os, subprocess, sys, time\n"
        "tool = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(120)'], start_new_session=True)\n"
        f"open({str(pids)!r}, 'w').write(f'{{os.getpid()}} {{tool.pid}}')\n"
        "time.sleep(120)\n"
    )
    code = "import sys; from jl_werker import bewaking; sys.exit(bewaking.stam([sys.executable, sys.argv[1]]))"
    lezer, schrijver = os.pipe()
    stam = subprocess.Popen([sys.executable, "-c", code, str(dienst)], stdin=lezer, cwd=Path(__file__).parents[1])
    os.close(lezer)
    try:
        for _ in range(500):
            if pids.exists() and pids.read_text().count(" ") == 1:
                break
            time.sleep(0.02)
        werker, tool = map(int, pids.read_text().split())
        os.kill(werker, signal.SIGKILL)
        assert stam.wait(10) == 1
        assert not Path(f"/proc/{tool}").exists() and not Path(f"/proc/{werker}").exists()
    finally:
        os.close(schrijver)
        stam.kill()


def test_stam_stopt_de_dienst_netjes_bij_het_einde_van_de_invoer(tmp_path):
    pids = tmp_path / "pids"
    dienst = tmp_path / "dienst.py"
    dienst.write_text(f"import os, time\nopen({str(pids)!r}, 'w').write(str(os.getpid()))\ntime.sleep(120)\n")
    code = "import sys; from jl_werker import bewaking; sys.exit(bewaking.stam([sys.executable, sys.argv[1]]))"
    stam = subprocess.Popen([sys.executable, "-c", code, str(dienst)], stdin=subprocess.PIPE, cwd=Path(__file__).parents[1])
    for _ in range(500):
        if pids.exists() and pids.read_text():
            break
        time.sleep(0.02)
    werker = int(pids.read_text())
    stam.stdin.close()
    assert stam.wait(10) == 0
    assert not Path(f"/proc/{werker}").exists()


def test_hoofdprogramma_kent_alleen_vaste_standen(monkeypatch):
    from jl_werker import __main__ as werker
    monkeypatch.setattr(werker.os, "geteuid", lambda: 568)
    monkeypatch.setattr(werker.os, "getegid", lambda: 568)
    assert werker.main(["sh"]) == 2


def test_begrens_zet_nice_19_ionice_idle_en_twee_kernen_en_een_kind_erft_ze():
    """S-G1-36: zonder extra rechten; het kind (zoals elke tool) erft alle drie de grenzen van de stam."""
    code = (
        "import json, os, subprocess, sys; from jl_werker import bewaking\n"
        "eigen = bewaking.begrens()\n"
        "kind = subprocess.run([sys.executable, '-c', 'import json; from jl_werker import bewaking; print(json.dumps(bewaking.grenzen()))'],"
        " capture_output=True, text=True, check=True, cwd=sys.argv[1]).stdout\n"
        "print(json.dumps({'eigen': eigen, 'kind': json.loads(kind)}))"
    )
    map_ = str(Path(__file__).parents[1])
    uit = json.loads(subprocess.run([sys.executable, "-c", code, map_], capture_output=True, text=True, check=True, cwd=map_).stdout)
    verwacht = {"nice": 19, "ionice": "idle", "kernen": min(2, len(os.sched_getaffinity(0)))}
    assert uit["eigen"] == verwacht
    assert uit["kind"] == verwacht


def test_stam_zonder_grenzen_start_geen_dienst(tmp_path, monkeypatch):
    """Lukt een grens niet (bijvoorbeeld ionice geweigerd), dan start de stam de dienst niet en eindigt met 3."""
    monkeypatch.setattr(bewaking, "subreaper", lambda: None)
    monkeypatch.setattr(bewaking, "begrens", lambda: (_ for _ in ()).throw(PermissionError(1, "geweigerd")))
    gestart = tmp_path / "gestart"
    assert bewaking.stam([sys.executable, "-c", f"open({str(gestart)!r}, 'w')"]) == 3
    time.sleep(0.3)
    assert not gestart.exists()


def test_meting_telt_threads_rss_en_cpu_van_de_toolgroep_en_afbreken_stopt_hem(nep_ffmpeg, tmp_path):
    """De planner meet het echte gebruik: een tool die met zijn kinderen op 3 kernen rekent, is in de CPU-tijd van zijn
    procesgroep te zien (> 2 kernen over het interval als de machine ze vrij heeft); afbreken stopt de hele groep en laat
    de dienst staan."""
    pids = tmp_path / "pids"
    nep_ffmpeg(
        "import os, subprocess, sys\n"
        "kinderen = [subprocess.Popen([sys.executable, '-c', 'while True: pass']) for _ in range(2)]\n"
        f"open({str(pids)!r}, 'w').write(str(os.getpid()))\n"
        "while True: pass"
    )
    taken = bewaking.Taken()
    leeg = bewaking.antwoord({"taak": "meting"}, taken)["meting"]
    assert leeg["processen"] == 1 and leeg["rss_bytes"] > 0  # alleen de dienst zelf
    draad = threading.Thread(target=taken.voer_uit, args=("ffmpeg", ["-i", "/media/a", "-f", "null", "-"]), daemon=True)
    draad.start()
    for _ in range(250):
        if pids.exists() and pids.read_text():
            break
        time.sleep(0.02)
    tool = int(pids.read_text())
    time.sleep(0.5)
    a = bewaking.antwoord({"taak": "meting"}, taken)["meting"]
    time.sleep(1.0)
    b = bewaking.antwoord({"taak": "meting"}, taken)["meting"]
    assert b["processen"] == 4 and b["threads"] >= leeg["threads"] + 3  # de tool en zijn 2 kinderen, in één groep
    kernen = (b["cpu_s"] - a["cpu_s"]) / (b["tijd_s"] - a["tijd_s"])
    if len(os.sched_getaffinity(0)) >= 4 and os.getloadavg()[0] < len(os.sched_getaffinity(0)) - 4:
        assert kernen > 2.0
    assert bewaking.antwoord({"taak": "afbreken"}, taken) == {"stand": "afgebroken", "groepen": 1}
    draad.join(10)
    assert not leeft(tool)
    assert bewaking.antwoord({"taak": "meting"}, taken)["meting"]["processen"] == 1
    assert bewaking.antwoord({"taak": "ping"}, taken) == {"antwoord": "pong"}


@pytest.mark.parametrize("verzoek", [{"taak": "meting", "x": 1}, {"taak": "afbreken", "groepen": 0}])
def test_meting_en_afbreken_weigeren_extra_velden(verzoek):
    assert bewaking.antwoord(verzoek, bewaking.Taken()) == {"fout": "validation_error"}
