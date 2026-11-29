"""De zombiecontrole van de werkerproef (V-032): een nooit opgeruimde zombie telt altijd, een late opruiming niet."""
from __future__ import annotations

import os
import sys
import threading
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import werker_herhaal  # noqa: E402

BINNEN: dict = {"__name__": "binnen"}
exec(compile(werker_herhaal.BINNEN, "BINNEN", "exec"), BINNEN)  # noqa: S102 - eigen proefcode, alleen de functies


def kind_dat_stopt() -> int:
    pid = os.fork()
    if pid == 0:
        os._exit(0)
    while BINNEN["toestand"](pid)[1] != "Z":
        time.sleep(0.01)
    return pid


def test_nooit_opgeruimde_zombie_telt_met_naam_en_ouder() -> None:
    pid = kind_dat_stopt()
    try:
        blijvend, _ = BINNEN["zombies"](0.5)
        eigen = [z for z in blijvend if z["pid"] == pid]
        assert eigen and eigen[0]["ouder"] == os.getpid() and eigen[0]["naam"]
    finally:
        os.waitpid(pid, 0)
    assert all(z["pid"] != pid for z in BINNEN["zombies"](0.5)[0])


def test_late_opruiming_binnen_de_wachttijd_is_geen_blijvende_zombie() -> None:
    # Een ouder onder CPU-last (nice 19) ruimt pas na 1 s op: dat is geen lek, ook al ziet een momentopname van 0,5 s hem.
    pid = kind_dat_stopt()
    ruimer = threading.Timer(1.0, os.waitpid, (pid, 0))
    ruimer.start()
    try:
        blijvend, opgeruimd = BINNEN["zombies"](3.0)
    finally:
        ruimer.join()
    assert all(z["pid"] != pid for z in blijvend)
    assert opgeruimd >= 1
