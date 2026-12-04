"""Spike F5-S2 (a), ADR-0049: golden file, hulpfuncties en de beoordeling van spike_lane.py, zonder wrapper of containers."""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import spike_lane as spike  # noqa: E402

GOLDEN = json.loads(spike.GOLDEN.read_text(encoding="utf-8"))["gevallen"]
RENDERNODE = re.compile(r"^/dev/dri/renderD\d{1,4}$")


def test_golden_dekt_elke_nodeklasse_en_de_negatieve_gevallen() -> None:
    klassen = {g["klasse"] for g in GOLDEN}
    assert {"vaapi=", "drm=", "qsv=…@va", "opencl=…@va", "-hwaccel_device", "-filter_hw_device", "leeg apparaat",
            "probe zonder invoer", "negatief (d)", "negatief (e)", "byte-gelijk", "negatief antwoord"} <= klassen
    assert len({g["naam"] for g in GOLDEN}) == len(GOLDEN)


def test_golden_verwachting_volgt_alleen_uit_het_nodepad() -> None:
    """Elk geval: met socketvraag en een geldige rendernode alleen de nodes vervangen, anders byte-gelijk."""
    for g in GOLDEN:
        geldig = g["socket_verwacht"] and g["antwoord"] is not None and RENDERNODE.match(g["antwoord"])
        verwacht = spike.herschrijf_verwacht(g["argv"], g["antwoord"]) if geldig else g["argv"]
        assert g["verwacht"] == verwacht, g["naam"]
        assert len(g["verwacht"]) == len(g["argv"]), g["naam"]
        if g["socket_verwacht"]:
            assert "-i" in g["argv"], g["naam"]


def test_qsv_en_opencl_via_va_blijven_byte_gelijk() -> None:
    qsv = next(g for g in GOLDEN if g["naam"] == "qsv-via-va")
    verschil = [(a, b) for a, b in zip(qsv["argv"], qsv["verwacht"], strict=True) if a != b]
    assert verschil == [("vaapi=va:/dev/dri/renderD128,driver=iHD", "vaapi=va:/dev/dri/renderD129,driver=iHD")]
    assert "qsv=qs@va" in qsv["verwacht"]


def test_herschrijf_verwacht_raakt_geen_nodepad_op_een_andere_plek() -> None:
    argv = ["-metadata", "comment=/dev/dri/renderD128", "-i", "/dev/dri/renderD128", "-init_hw_device", "vaapi=va@dr",
            "-init_hw_device", "drm=dr:/dev/dri/renderD128", "-hwaccel_device", "/dev/dri/renderD128", "uit.m3u8"]
    assert spike.herschrijf_verwacht(argv, "/dev/dri/renderD129") == [
        "-metadata", "comment=/dev/dri/renderD128", "-i", "/dev/dri/renderD128", "-init_hw_device", "vaapi=va@dr",
        "-init_hw_device", "drm=dr:/dev/dri/renderD129", "-hwaccel_device", "/dev/dri/renderD129", "uit.m3u8"]


def test_herschrijf_verwacht_laat_geen_rendernode_en_vlagtoken_als_waarde_staan() -> None:
    """S-G4-02: card0/card1 zijn geen nodepad; de waarde na -hwaccel_device is nooit een nieuwe vlag."""
    for naam in ("drm-card0-geen-rendernode", "hwaccel-device-card0", "vlagtoken-als-waarde"):
        g = next(x for x in GOLDEN if x["naam"] == naam)
        assert spike.herschrijf_verwacht(g["argv"], g["antwoord"]) == g["argv"] == g["verwacht"], naam


def test_ongeldige_utf8_wordt_een_ruwe_byte() -> None:
    assert spike.naar_bytes("caf\udce9.mkv") == b"caf\xe9.mkv"


def test_printeruitvoer_houdt_lege_argumenten() -> None:
    assert spike.ontleed_printer(b"a\0\0b\0") == [b"a", b"", b"b"]
    assert spike.ontleed_printer(b"") == []


def test_stam_is_bestandsnaam_zonder_extensie() -> None:
    assert spike.stam("/cache/transcodes/0f1e2d.m3u8") == "0f1e2d"
    assert spike.stam("/cache/transcodes/zonder") == "zonder"


def test_signaalstand() -> None:
    status = "Name:\tffmpeg\nSigQ:\t0/1\nSigBlk:\t0000000000000000\nSigIgn:\t0000000000001000\nSigCgt:\t0000000100804006\n"
    assert spike.signaalstand(status) == {"SigBlk": "0000000000000000", "SigIgn": "0000000000001000",
                                          "SigCgt": "0000000100804006"}


def _uitslag() -> dict:
    golden = [{"naam": g["naam"], "klasse": g["klasse"], "exit": 0, "gelijk": True, "socket_gevraagd": g["socket_verwacht"],
               "socket_verwacht": g["socket_verwacht"]} for g in GOLDEN]
    negatief = [{"naam": "socket-afwezig", "exit": 0, "ongewijzigd": True, "duur_ms": 5.0},
                {"naam": "socket-zwijgt", "exit": 0, "ongewijzigd": True, "duur_ms": 155.0},
                {"naam": "antwoord-misvormd", "exit": 0, "ongewijzigd": True, "duur_ms": 6.0}]
    sig = {"SigBlk": "0", "SigIgn": "1000", "SigCgt": "1"}
    proces = [{"start": s, "stop": k, "popen_pid": 7, "exe_is_ffmpeg": True, "processen_met_merk": [7],
               "exit": 0 if k == "q" else -9, "wezen_na_stop": [], "signalen": sig, "fd": ["0=pipe"]}
              for s in ("rechtstreeks", "wrapper") for k in ("q", "kill")]
    n = {k: spike.STARTS for k in ("rechtstreeks", "rechtstreeks_met_node", "wrapper_doorgang", "wrapper_socket")}
    starttijd = {"n": n, "fouten": 0, "socketverzoeken": spike.STARTS, "extra_doorgang_ms": 3.0, "extra_socket_ms": 6.0}
    regel = ["-init_hw_device", "vaapi=va:/dev/dri/renderD128", "-i", "x", "/cache/transcodes/{}.m3u8"]
    leeg = ["-init_hw_device", "vaapi=va:,vendor_id=0x8086,driver=iHD", "-i", "x", "/cache/transcodes/l.m3u8"]
    transcodes = [{"qsv_device": "", "segment_status": 200, "segment_bytes": 1, "ffmpeg": [{"ppid": 1}], "server_pid": 1,
                   "wrapperprocessen": [], "argv": ["ffmpeg", *leeg], "ffmpeg_na_stop": []}]
    transcodes += [{"qsv_device": "/dev/dri/renderD128", "segment_status": 200, "segment_bytes": 1, "ffmpeg": [{"ppid": 1}],
                    "server_pid": 1, "wrapperprocessen": [], "argv": ["ffmpeg", *regel[:-1], regel[-1].format(k)],
                    "ffmpeg_na_stop": []} for k in ("a", "b")]
    server = {"transcodes": transcodes, "verzoeken": [{"kind": "live", "job_key": k} for k in ("a", "b")]}
    server_golden = [{"gelijk": True, "exit": 0, "socket_gevraagd": True, "socket_verwacht": True}]
    return {"golden_verwacht": len(GOLDEN), "golden": golden, "negatief": negatief, "proces": proces,
            "starttijd": starttijd, "server": server, "server_golden": server_golden}


def test_beoordeling_alles_in_orde() -> None:
    regels = spike.beoordeel(_uitslag())
    assert [n for n, ok, _d in regels if not ok] == []
    assert len(regels) == 19


def test_beoordeling_gate_50_ms() -> None:
    u = _uitslag()
    u["starttijd"]["extra_socket_ms"] = 50.1
    fout = [n for n, ok, _d in spike.beoordeel(u) if not ok]
    assert fout == ["starttijd: mediaan extra met socket ≤ 50 ms"]


def test_beoordeling_te_weinig_starts_is_een_fout() -> None:
    """V-005: minder metingen dan voorgeschreven telt niet als schoon."""
    u = _uitslag()
    u["starttijd"]["n"]["wrapper_socket"] = spike.STARTS - 1
    assert not dict((n, ok) for n, ok, _d in spike.beoordeel(u))[f"starttijd: n = {spike.STARTS} per variant, 0 fouten"]


def test_beoordeling_wees_of_andere_pid_is_een_fout() -> None:
    u = _uitslag()
    u["proces"][3]["wezen_na_stop"] = [1234]
    u["server"]["transcodes"][1]["wrapperprocessen"] = [{"pid": 5}]
    fout = {n for n, ok, _d in spike.beoordeel(u) if not ok}
    assert fout == {"proces: q stopt met exit 0, Kill() met SIGKILL, geen wees",
                    "server: ffmpeg is kind van het serverproces (in de container PID 1), geen wrapperproces"}


def test_beoordeling_time_out_moet_echt_gewacht_hebben() -> None:
    u = _uitslag()
    u["negatief"][1]["duur_ms"] = 20.0
    assert not dict((n, ok) for n, ok, _d in spike.beoordeel(u))["negatief socket-zwijgt: ongewijzigde regel, geen fout"]


def test_beoordeling_zonder_server_haalt_de_gate_niet() -> None:
    u = _uitslag()
    del u["server"]
    assert ("server: niet gedraaid", False, "--zonder-server") in spike.beoordeel(u)
