"""GPU-meting van de hardwareversnelling-assistent (S-G2-32, B03-062): vaste vormen, snelheid en de wandklokgrens."""

import sys
import time

import pytest
from jl_werker import bewaking, gpumeting, opdrachten


@pytest.fixture
def nep_ffmpeg(tmp_path, monkeypatch):
    def maak(code: str):
        programma = tmp_path / "bin" / "ffmpeg"
        programma.parent.mkdir(exist_ok=True)
        programma.write_text(f"#!{sys.executable}\nimport sys, time\n{code}\n")
        programma.chmod(0o755)
        monkeypatch.setattr(opdrachten, "FFMPEG_MAP", programma.parent)
    return maak


def voortgang(snelheid: str) -> str:
    return (f"print('frame=90\\nfps=30\\nspeed={snelheid}\\nprogress=continue', flush=True)\n"
            f"print('frame=180\\nfps=30\\nspeed={snelheid}\\nprogress=end', flush=True)")


@pytest.mark.parametrize("node", ["/dev/dri/card0", "/dev/dri/renderD12", "/dev/dri/renderD128/../card0", "renderD128",
                                  "/media/renderD128", "/dev/dri/renderD128 "])
def test_onbekende_node_wordt_geweigerd(node):
    with pytest.raises(ValueError):
        gpumeting.bouw_meting(node, "enc_h264_1080")


def test_onbekende_werkklasse_wordt_geweigerd():
    with pytest.raises(ValueError):
        gpumeting.bouw_meting("/dev/dri/renderD128", "decode_1080")


@pytest.mark.parametrize("klasse", sorted(gpumeting.WERKKLASSEN))
def test_elke_vorm_schrijft_alleen_naar_null_en_stdout(klasse):
    opdracht = gpumeting.bouw_meting("/dev/dri/renderD129", klasse)
    assert opdracht[-3:] == ["-f", "null", "-"]
    assert opdracht[opdracht.index("-progress") + 1] == "pipe:1"
    assert opdracht[opdracht.index("-i") + 1].startswith("testsrc2=")  # synthetisch: nooit een mediabestand
    assert all(not a.startswith("/") or a in (str(opdrachten.FFMPEG_MAP / "ffmpeg"),) for a in opdracht)
    assert "vaapi=va:/dev/dri/renderD129" in opdracht
    assert ("-low_power" in opdracht) == klasse.startswith("lp_")


def test_lees_voortgang_neemt_het_laatste_volledige_blok():
    blok = gpumeting.lees_voortgang(["frame=1", "speed=0.5x", "progress=continue", "frame=9", "speed=1.5x",
                                     "progress=end", "frame=10"])
    assert blok["frame"] == "9" and gpumeting.snelheid(blok) == 1.5
    assert gpumeting.snelheid({"speed": "N/A"}) is None


def test_twee_streams_boven_1_2_keer_realtime_halen_de_stap(nep_ffmpeg):
    nep_ffmpeg(voortgang("2.0x"))
    uit = bewaking.antwoord({"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_hevc_2160",
                             "streams": 2}, bewaking.Taken())["klaar"]
    assert uit["gehaald"] is True and len(uit["streams"]) == 2
    assert all(s["speed"] == 2.0 and s["exitcode"] == 0 and s["fps"] > 0 for s in uit["streams"])


def test_onder_1_2_keer_realtime_haalt_de_stap_niet(nep_ffmpeg):
    nep_ffmpeg(voortgang("1.1x"))
    uit = bewaking.antwoord({"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_h264_1080",
                             "streams": 1}, bewaking.Taken())["klaar"]
    assert uit["gehaald"] is False


def test_een_vastgelopen_stream_stopt_na_de_wandklokgrens(nep_ffmpeg, monkeypatch):
    monkeypatch.setattr(gpumeting, "MAX_S", 0.5)
    nep_ffmpeg("print('frame=1\\nspeed=0.1x\\nprogress=continue', flush=True)\ntime.sleep(60)")
    begin = time.monotonic()
    uit = bewaking.antwoord({"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "lp_h264",
                             "streams": 1}, bewaking.Taken())["klaar"]
    assert time.monotonic() - begin < 10
    assert uit["gehaald"] is False and uit["streams"][0]["exitcode"] != 0


@pytest.mark.parametrize("verzoek", [
    {"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_h264_1080", "streams": 0},
    {"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_h264_1080", "streams": 7},
    {"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_h264_1080", "streams": True},
    {"taak": "gpumeting", "node": "/dev/dri/card0", "werkklasse": "enc_h264_1080", "streams": 1},
    {"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "enc_h264_1080", "streams": 1, "uit": "/x"},
])
def test_ongeldig_verzoek_geeft_validation_error(verzoek):
    assert bewaking.antwoord(verzoek, bewaking.Taken()) == {"fout": "validation_error"}


def test_tijdens_een_pauze_start_er_geen_meting(nep_ffmpeg):
    nep_ffmpeg(voortgang("2.0x"))
    taken = bewaking.Taken()
    taken.gepauzeerd = True
    assert bewaking.antwoord({"taak": "gpumeting", "node": "/dev/dri/renderD128", "werkklasse": "lp_hevc",
                              "streams": 1}, taken) == {"fout": "worker_unavailable"}
