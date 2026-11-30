"""Spike F5-S2 (b) en (e), ADR-0039: ontleden van fdinfo en de beoordeling, zonder containers."""

from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import spike_f5s2 as spike  # noqa: E402

FDINFO = """pos:\t0
flags:\t02100002
drm-driver:\ti915
drm-client-id:\t42
drm-pdev:\t0000:00:02.0
drm-total-system0:\t18432 KiB
drm-shared-system0:\t0
drm-resident-system0:\t18432 KiB
drm-total-stolen-system0:\t0
drm-engine-render:\t1234567 ns
drm-engine-video:\t7654321 ns
drm-engine-capacity-video:\t2""".splitlines()


def test_ontleed_fdinfo_geeft_driver_geheugen_in_bytes_en_engines() -> None:
    f = spike.ontleed_fdinfo(FDINFO)
    assert (f["driver"], f["client_id"], f["pdev"]) == ("i915", "42", "0000:00:02.0")
    assert f["geheugen"]["total-system0"] == 18432 * 1024
    assert f["geheugen"]["resident-system0"] == 18432 * 1024
    assert f["geheugen"]["total-stolen-system0"] == 0
    assert f["engines"] == ["render", "video"]


def test_ontleed_fdinfo_zonder_drm_regels_is_leeg() -> None:
    f = spike.ontleed_fdinfo(["pos:\t0", "flags:\t02"])
    assert f == {"driver": None, "pdev": None, "client_id": None, "geheugen": {}, "engines": []}


def test_lees_exec_onderscheidt_gelezen_en_geweigerd() -> None:
    uitvoer = "\n".join(["PID 77 UID 568", "FD 9 /dev/dri/renderD128", *FDINFO, "EINDE",
                         "FD 10 /dev/dri/card0", "cat: x: Permission denied", "GEWEIGERD"])
    fds = spike.lees_exec(uitvoer)
    assert [(f["pid"], f["proces_uid"], f["fd"], f["node"], f["gelezen"]) for f in fds] == [
        ("77", 568, "9", "/dev/dri/renderD128", True), ("77", 568, "10", "/dev/dri/card0", False)]
    assert fds[0]["fdinfo"]["driver"] == "i915"
    assert fds[1]["fdinfo"]["driver"] is None


def test_plugin_fdinfo_leest_de_logregel_van_de_lezer() -> None:
    log = "[INF] [12] Jellyfin.Plugin.JellyLeon.FdinfoLezer: JL-SPIKE-F5S2-E fdinfo pid=77 node=/dev/dri/renderD128 " + " | ".join(
        r for r in FDINFO if r.startswith("drm-"))
    (regel,) = spike.plugin_fdinfo(log)
    assert regel["pid"] == "77" and regel["node"] == "/dev/dri/renderD128"
    assert regel["fdinfo"]["geheugen"]["total-system0"] == 18432 * 1024


def _systeem(kop: bool) -> dict:
    koppen = [{"kop": "mediasources=1" if kop else None, "mediabronnen": 1, "velden": ["MediaSources", "PlaySessionId"]}] * 3
    return {"encoding_sha256": "e", "matrix": {"a.mp4": {"web": [{"SupportsDirectPlay": True}]}}, "koppen": koppen,
            "log_b": 3 if kop else 0, "log_e": [], "log_e_geweigerd": [], "foutregels": []}


def _goed() -> dict:
    eigen = spike.lees_exec("\n".join(["PID 77 UID 568", "FD 9 /dev/dri/renderD128", *FDINFO, "EINDE"]))
    aan = _systeem(True)
    aan["log_e"] = [{"pid": "77", "node": "/dev/dri/renderD128", "fdinfo": spike.ontleed_fdinfo(FDINFO)}]
    aan["transcode"] = {"transcodelog": {"hwaccel": "qsv", "video_encoder": "h264_qsv"}, "eigen_uid": 568, "eigen": eigen,
                        "ander_uid": 569,
                        "ander": {"exit": 1, "uitvoer": "cat: /proc/77/fdinfo/9: Permission denied"}}
    return {"stock": _systeem(False), "spike-uit": _systeem(False), "spike-aan": aan}


def _mislukt(u: dict) -> list[str]:
    regels, _besluit = spike.beoordeel(u)
    return [n for n, ok, _d in regels if not ok]


def test_beide_spikes_gelukt() -> None:
    regels, besluit = spike.beoordeel(_goed())
    assert all(ok for _n, ok, _d in regels)
    assert besluit == {"b": "gelukt", "e": "gelukt"}


def test_negatief_schakelaar_uit_maar_toch_een_kop() -> None:
    u = _goed()
    u["spike-uit"] = _systeem(True)
    assert _mislukt(u) == ["spike-uit: geen spikekop en geen spikelogregel"]
    assert spike.beoordeel(u)[1]["b"] == "mislukt"


def test_negatief_ander_veld_in_playbackinfo() -> None:
    u = _goed()
    u["spike-aan"]["matrix"] = {"a.mp4": {"web": [{"SupportsDirectPlay": False}]}}
    assert _mislukt(u) == ["spike-aan: PlaybackInfo-veldenlijst gelijk aan stock"]


def test_negatief_kop_met_verkeerd_aantal() -> None:
    u = _goed()
    u["spike-aan"]["koppen"] = [dict(k, kop="mediasources=2") for k in u["spike-aan"]["koppen"]]
    assert "spike-aan: elk PlaybackInfo-antwoord draagt de kop met het juiste aantal mediabronnen" in _mislukt(u)


def test_negatief_andere_uid_kan_de_fdinfo_lezen() -> None:
    u = _goed()
    u["spike-aan"]["transcode"]["ander"] = {"exit": 0, "uitvoer": "\n".join(FDINFO)}
    assert _mislukt(u) == ["negatief: een andere uid krijgt de fdinfo niet"]


def test_negatief_zonder_poging_als_andere_uid_telt_niet() -> None:
    u = _goed()
    u["spike-aan"]["transcode"]["ander"] = {"exit": None, "uitvoer": "geen fd om te proberen"}
    assert _mislukt(u) == ["negatief: een andere uid krijgt de fdinfo niet"]


def test_fdinfo_zonder_geheugen_is_voorwaardelijk() -> None:
    u = _goed()
    u["spike-aan"]["log_e"] = [{"pid": "77", "node": "/dev/dri/renderD128",
                                "fdinfo": spike.ontleed_fdinfo([r for r in FDINFO if "system0" not in r])}]
    assert _mislukt(u) == ["fdinfo: videogeheugen per proces (drm-total/resident > 0) gemeld"]
    assert spike.beoordeel(u)[1]["e"] == "voorwaardelijk"


def test_fdinfo_geweigerd_voor_de_server_is_mislukt() -> None:
    u = _goed()
    u["spike-aan"]["log_e"] = []
    u["spike-aan"]["log_e_geweigerd"] = ["UnauthorizedAccessException"]
    assert spike.beoordeel(u)[1]["e"] == "mislukt"
    assert "fdinfo: de lezer in de plugin las de fdinfo van ffmpeg" in _mislukt(u)
