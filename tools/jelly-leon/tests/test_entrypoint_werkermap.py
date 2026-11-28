"""B03-018 (S-G1-32): de rootfase maakt /run/jelly-leon voor de werkersocket, 0700 en van de app-gebruiker.

Het blok draait hier los met een eigen pad en de eigen gebruiker als app-gebruiker (de test draait niet als root).
"""

from __future__ import annotations

import os
import stat
import subprocess
from pathlib import Path

import pytest

SCRIPT = Path(__file__).resolve().parents[3] / "deploy" / "allinone" / "entrypoint.sh"


def blok() -> str:
    tekst = SCRIPT.read_text(encoding="utf-8")
    begin = tekst.index("# Socketmap van de analysewerker")
    return tekst[begin : tekst.index("# Tweede fase", begin)]


def draai(map_: Path, uid: int) -> subprocess.CompletedProcess[str]:
    kop = f"set -eu\nAPP_UID={uid}\nAPP_GID={os.getgid()}\nRUN_DIR='{map_}'\nlog() {{ printf 'LOG %s\\n' \"$*\"; }}\n"
    return subprocess.run(["sh", "-c", kop + blok()], capture_output=True, text=True, check=False)


@pytest.mark.parametrize("geval", ["ontbreekt", "map-0755", "koppeling", "bestand"])
def test_rootfase_maakt_een_eigen_socketmap_0700(tmp_path: Path, geval: str) -> None:
    map_ = tmp_path / "run"
    doel = tmp_path / "elders"
    doel.mkdir(mode=0o755)
    if geval == "map-0755":
        map_.mkdir(mode=0o755)
    elif geval == "koppeling":
        map_.symlink_to(doel)
    elif geval == "bestand":
        map_.write_text("x")
    proc = draai(map_, os.getuid())
    assert proc.returncode == 0, proc.stdout + proc.stderr
    info = os.lstat(map_)
    assert stat.S_ISDIR(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o700 and info.st_uid == os.getuid()
    assert stat.S_IMODE(doel.stat().st_mode) == 0o755  # een koppeling wordt nooit gevolgd


def test_mislukte_socketmap_stopt_de_start_niet(tmp_path: Path) -> None:
    if os.getuid() == 0:
        pytest.skip("als root lukt chown naar elke gebruiker")
    proc = draai(tmp_path / "run", os.getuid() + 1)  # chown naar een andere gebruiker kan zonder root niet
    assert proc.returncode == 0
    assert "waarschuwing" in proc.stdout and "run_map_ontbreekt" in proc.stdout
