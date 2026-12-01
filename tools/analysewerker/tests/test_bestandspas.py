"""Bestandspas en featurecache (S-G1-34) met een nep-ffprobe en nep-ffmpeg die het bestand echt lezen.

De echte ffmpeg en webrtcvad uit de image beproeft tools/jelly-leon/e2e/bestandspas_meting.py.
"""

import hashlib
import json
import os
import stat
import sys
import threading
import time
from pathlib import Path

import pytest
from jl_werker import bestandspas, bewaking, opdrachten

NEP_FFPROBE = r'''
import json, sys
bron = sys.argv[-1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron, "rb") as f:
    f.read(gedrag.get("probe_bytes", 4096))
if gedrag.get("probe_fout"):
    sys.exit(1)
print(json.dumps({"streams": gedrag["streams"]}))
'''

NEP_FFMPEG = r'''
import json, os, sys, time
args = sys.argv[1:]
bron = args[args.index("-i") + 1]
gedrag = json.load(open(bron + ".nep.json"))
open(bron + ".nep.args", "w").write(json.dumps(args))
with open(bron, "rb") as f:
    while f.read(65536):
        if gedrag.get("traag"):
            time.sleep(gedrag["traag"])
if gedrag.get("hang"):
    time.sleep(3600)
if gedrag.get("ffmpeg_fout"):
    sys.stderr.write("Invalid data found when processing input\n")
    sys.exit(1)
pijpen = [a for a in args if a.startswith("pipe:")]
for pijp in pijpen:
    fd = int(pijp[5:])
    if fd == 1:
        frame = b"\x10\x00" * 480
        os.write(1, (frame + b"\x00\x00" * 480) * gedrag.get("frames", 10))
    elif pijp in pijpen[1:4] and "[fp]" in args:
        os.write(fd, b"AQAAA0proef%d\n" % pijpen.index(pijp))
    else:
        os.write(fd, ("[Script Info]\nTitle: Geheime titel\n\n[Events]\n"
                      "Dialogue: 0,0:00:01.00,0:00:02.50,OP,,0,0,0,,{\\i1}Previously on{\\i0}\\Nproef\n"
                      "Dialogue: 0,0:01:00.25,0:01:01.00,Default,,0,0,0,,a, b\n").encode())
    if fd != 1:
        os.close(fd)
sys.stderr.write(gedrag.get("log", ""))
'''

LOG = """[silencedetect @ 0x1] silence_start: 5
[silencedetect @ 0x1] silence_end: 8.02 | silence_duration: 3.02
[silencedetect @ 0x1] silence_start: 19.5
[Parsed_astats_1 @ 0x2] Overall
[Parsed_astats_1 @ 0x2] DC offset: 0.000010
[Parsed_astats_1 @ 0x2] Peak level dB: -1.234
[Parsed_astats_1 @ 0x2] RMS level dB: -20.500
[Parsed_astats_1 @ 0x2] Number of samples: 960000
[Parsed_ebur128_2 @ 0x3] Summary:

  Integrated loudness:
    I:         -23.4 LUFS
    Threshold: -33.6 LUFS

  Loudness range:
    LRA:         4.2 LU

  True peak:
    Peak:       -1.0 dBFS
"""

STREAMS = [
    {"index": 0, "codec_type": "video", "codec_name": "h264"},
    {"index": 1, "codec_type": "audio", "codec_name": "aac", "channels": 6,
     "tags": {"language": "eng", "title": "Geheime titel"}},
    {"index": 2, "codec_type": "subtitle", "codec_name": "subrip", "tags": {"language": "dut"}},
    {"index": 3, "codec_type": "subtitle", "codec_name": "hdmv_pgs_subtitle"},
]


class NepVad:
    def is_speech(self, frame: bytes, rate: int) -> bool:
        assert rate == 16000 and len(frame) == bestandspas.VAD_FRAME
        return frame[0] == 0x10


@pytest.fixture
def omgeving(tmp_path, monkeypatch):
    bin_ = tmp_path / "bin"
    bin_.mkdir()
    for naam, code in (("ffprobe", NEP_FFPROBE), ("ffmpeg", NEP_FFMPEG)):
        (bin_ / naam).write_text(f"#!{sys.executable}\n{code}")
        (bin_ / naam).chmod(0o755)
    monkeypatch.setattr(opdrachten, "FFMPEG_MAP", bin_)
    monkeypatch.setattr(opdrachten, "PYTHON", Path(sys.executable))
    media = tmp_path / "media"
    media.mkdir()
    monkeypatch.setattr(bestandspas, "MEDIA", media)
    cache = tmp_path / "cache" / "jelly-leon" / "bestandspas"  # bewust niet aangemaakt: de eerste pas maakt de map

    def maak(naam="film.mkv", grootte=300_000, **gedrag) -> str:
        pad = media / naam
        pad.write_bytes(os.urandom(grootte))
        Path(str(pad) + ".nep.json").write_text(json.dumps({"streams": STREAMS, "log": LOG, **gedrag}))
        return str(pad)

    return maak, cache


def pas(cache, bron, afnemer="F3", taken=None, **extra):
    return bestandspas.voer_uit(taken or bewaking.Taken(), {"bron": bron, "afnemer": afnemer, **extra}, cache,
                                vad_maker=NepVad)


def test_een_pas_maakt_alle_kenmerken_en_meet_de_gelezen_bytes(omgeving):
    maak, cache = omgeving
    bron = maak()
    uit = pas(cache, bron)
    assert uit["uit_cache"] is False and uit["bestandsgrootte"] == 300_000
    gelezen = uit["gelezen_bytes"]
    # /proc/<pid>/io via de meter: ffmpeg las het hele bestand (plus het laden van het programma), de kop KOP_BYTES.
    assert gelezen["ffmpeg"] >= 300_000 and gelezen["ffprobe"] >= 4096 and gelezen["kop"] == bestandspas.KOP_BYTES
    assert gelezen["totaal"] == gelezen["ffmpeg"] + gelezen["ffprobe"] + gelezen["kop"]
    invoer = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())
    k = invoer["kenmerken"]
    assert k["audio"]["chromaprint"] == "AQAAA0proef1" and k["audio"]["spoor"] == 1 and k["audio"]["taal"] == "eng"
    # F6 (S-G2-42): de twee snelheidsvarianten uit dezelfde leespas en de stabiele spoorsleutel (titel alleen als hash).
    assert k["audio"]["chromaprint_varianten"] == [{"factor": 42295 / 44100, "chromaprint": "AQAAA0proef2"},
                                                   {"factor": 45982 / 44100, "chromaprint": "AQAAA0proef3"}]
    assert k["audio"]["spoorsleutel"] == "emb:1:aac:eng:6:" + hashlib.sha256(b"Geheime titel").hexdigest()[:12]
    assert "Geheime titel" not in json.dumps(invoer)
    assert k["audio"]["spraak"] == {"frame_ms": 30, "frames": 20, "spraak_frames": 10, "bits": "qqqg"}
    assert k["audio"]["stilte"] == [[5.0, 8.02], [19.5, None]]
    assert k["audio"]["astats"] == {"dc_offset": 0.00001, "peak_level_db": -1.234, "rms_level_db": -20.5, "number_of_samples": 960000}
    assert k["audio"]["ebur128"] == {"i_lufs": -23.4, "lra_lu": 4.2, "true_peak_dbfs": -1.0}
    # Alleen het tekstspoor (PGS niet), met stijlnamen voor F6; de ASS-kop met de titel staat niet in de cache.
    # S-G3-22: stabiele spoorsleutel (titel als hash) en een vlag voor het F3-titeltoken; de titel zelf niet.
    leeg = hashlib.sha256(b"").hexdigest()[:12]
    assert k["cues"] == [{"spoor": 2, "codec": "subrip", "taal": "dut", "spoorsleutel": f"emb:2:subrip:dut:0:{leeg}",
                          "machinevertaling": False, "cues": [[1.0, 2.5, "OP", "Previously on\nproef"], [60.25, 61.0, "Default", "a, b"]]}]
    tekst = json.dumps(invoer)
    assert "Geheime titel" not in tekst and bron not in tekst and "film" not in tekst
    assert stat.S_IMODE(os.stat(cache).st_mode) == 0o700
    assert stat.S_IMODE(os.stat(cache / f"{bestandspas.sleutel(bron)}.json").st_mode) == 0o600


def test_machinevertaling_in_de_spoortitel_wordt_een_vlag_zonder_de_titel_te_bewaren(omgeving):
    maak, cache = omgeving
    streams = [dict(s) for s in STREAMS]
    streams[2]["tags"] = {"language": "dut", "title": "Nederlands Machinevertaling"}
    bron = maak(streams=streams)
    pas(cache, bron)
    invoer = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())
    assert invoer["kenmerken"]["cues"][0]["machinevertaling"] is True
    assert "Nederlands" not in json.dumps(invoer)


def test_ffmpeg_schrijft_alleen_naar_pijpen_en_null(omgeving):
    maak, cache = omgeving
    bron = maak()
    pas(cache, bron)
    args = json.loads(Path(bron + ".nep.args").read_text())
    # Het enige pad is de invoer; elke uitvoer is een pijp of null.
    assert [a for a in args if a.startswith("/")] == [bron]
    doelen = [a for a in args if a.startswith("pipe:") or a == "-"]
    assert doelen[:5] == ["pipe:1", *doelen[1:4], "-"] and len(doelen) == 6 and args[args.index("-") - 1] == "null"
    assert "-y" not in args and "--serialize-speech" not in args


def test_tweede_en_derde_afnemer_lezen_0_bytes_van_de_media(omgeving):
    maak, cache = omgeving
    bron = maak()
    pas(cache, bron, "F3")
    os.remove(bron + ".nep.json")  # een nieuwe pas zou nu falen: alleen de cache kan antwoorden
    for afnemer in ("F4", "F6"):
        uit = pas(cache, bron, afnemer)
        assert uit["uit_cache"] is True and uit["gelezen_bytes"] == {"totaal": 0} and uit["afnemer"] == afnemer


@pytest.mark.parametrize("schade", [b"", b"{", b"[]", b'{"versie":99}', b"\xff\xfe", b"[" * 5000])
def test_beschadigde_of_verwijderde_cache_geeft_opnieuw_rekenen(omgeving, schade):
    maak, cache = omgeving
    bron = maak()
    pas(cache, bron)
    invoer = cache / f"{bestandspas.sleutel(bron)}.json"
    invoer.write_bytes(schade)
    assert pas(cache, bron)["uit_cache"] is False
    assert json.loads(invoer.read_text())["versie"] == bestandspas.VERSIE
    invoer.unlink()
    assert pas(cache, bron)["uit_cache"] is False


def test_andere_mtime_of_grootte_maakt_de_invoer_ongeldig(omgeving):
    maak, cache = omgeving
    bron = maak()
    pas(cache, bron)
    os.utime(bron, ns=(1, 1))
    assert bestandspas.lees_cache(bron, cache) is None
    assert pas(cache, bron)["uit_cache"] is False
    with open(bron, "ab") as f:
        f.write(b"x")
    assert pas(cache, bron)["uit_cache"] is False


def test_bestand_dat_tijdens_de_pas_verandert_geeft_media_changed_en_geen_invoer(omgeving):
    maak, cache = omgeving
    bron = maak(grootte=2_000_000, traag=0.01)
    threading.Timer(0.3, os.utime, (bron,), {"ns": (2, 2)}).start()
    with pytest.raises(bestandspas.PasFout) as fout:
        pas(cache, bron)
    assert fout.value.code == "media_changed"
    assert not (cache / f"{bestandspas.sleutel(bron)}.json").exists()


@pytest.mark.parametrize(("gedrag", "reden"), [({"probe_fout": True}, "sporen_onleesbaar"), ({"ffmpeg_fout": True}, "decodeerfout"),
                                               ({"frames": 0}, "geen_audio_gedecodeerd")])
def test_beschadigd_bestand_geeft_een_taakfout_met_code(omgeving, gedrag, reden):
    maak, cache = omgeving
    bron = maak(**gedrag)
    taken = bewaking.Taken()
    with pytest.raises(bestandspas.PasFout) as fout:
        pas(cache, bron, taken=taken)
    assert (fout.value.code, fout.value.reden) == ("media_decode_failed", reden)
    assert taken.pids() == set()
    assert not (cache / f"{bestandspas.sleutel(bron)}.json").exists()


def test_hangende_tool_wordt_gestopt_en_de_werker_blijft_bruikbaar(omgeving, monkeypatch):
    maak, cache = omgeving
    monkeypatch.setattr(bestandspas, "STIL_GRENS", 1.0)
    monkeypatch.setattr(bewaking, "STOP_WACHT", 1.0)
    bron = maak(hang=True)
    taken = bewaking.Taken()
    begin = time.monotonic()
    with pytest.raises(bestandspas.PasFout) as fout:
        pas(cache, bron, taken=taken)
    assert (fout.value.code, fout.value.reden) == ("media_decode_failed", "geen_voortgang")
    assert time.monotonic() - begin < 30 and taken.pids() == set()
    assert pas(cache, maak("tweede.mkv"), taken=taken)["uit_cache"] is False


def test_bestand_zonder_audio_en_tekstsporen_start_geen_ffmpeg(omgeving):
    maak, cache = omgeving
    bron = maak(streams=[{"index": 0, "codec_type": "video", "codec_name": "h264"}])
    uit = pas(cache, bron)
    assert set(uit["gelezen_bytes"]) == {"ffprobe", "kop", "totaal"}
    k = bestandspas.lees_cache(bron, cache)["kenmerken"]
    assert k["audio"] is None and k["cues"] == [] and k["beeld"] is None


def test_cachemap_in_de_mediamap_wordt_geweigerd(omgeving, tmp_path):
    maak, cache = omgeving
    bron = maak()
    koppeling = tmp_path / "koppeling"
    koppeling.symlink_to(bestandspas.MEDIA)
    for map_ in (bestandspas.MEDIA / "cache", koppeling / "cache", bestandspas.MEDIA):
        voor = sorted(os.listdir(bestandspas.MEDIA))
        with pytest.raises(bestandspas.PasFout) as fout:
            pas(map_, bron)
        assert (fout.value.code, fout.value.reden) == ("validation_error", "uitvoer_in_mediamap")
        assert sorted(os.listdir(bestandspas.MEDIA)) == voor


@pytest.mark.parametrize("verzoek", [
    {"taak": "bestandspas", "bron": "/media/film.mkv", "afnemer": "F4", "uitvoer": "/media/film.json"},
    {"taak": "bestandspas", "bron": "/media/film.mkv", "afnemer": "F4", "cache": "/media"},
    {"taak": "bestandspas", "bron": "/media/film.mkv", "afnemer": "F9"},
    {"taak": "bestandspas", "bron": "/media/film.mkv"},
    {"taak": "bestandspas", "bron": "media/film.mkv", "afnemer": "F3"},
    {"taak": "bestandspas", "bron": "/config/data/jellyfin.db", "afnemer": "F3"},
    {"taak": "bestandspas", "bron": "/media/film.mkv", "afnemer": "F3", "audiospoor": True},
    {"taak": "bestandspas", "bron": "/media/film.mkv", "afnemer": "F3", "audiospoor": -1},
])
def test_socket_weigert_uitvoerpad_en_ongeldige_velden(verzoek):
    taken = bewaking.Taken()
    assert bewaking.antwoord(verzoek, taken) == {"fout": "validation_error"}
    assert taken.pids() == set()


def test_socket_geeft_de_taakfout_met_sleutel_en_nooit_het_pad(omgeving, monkeypatch):
    maak, cache = omgeving
    bron = maak(probe_fout=True)
    monkeypatch.setattr(bestandspas, "CACHE", cache)
    monkeypatch.setattr(bewaking, "INVOER", (bestandspas.MEDIA,))
    monkeypatch.setattr(bestandspas, "maak_vad", NepVad)
    antwoord = bewaking.antwoord({"taak": "bestandspas", "bron": bron, "afnemer": "F6"}, bewaking.Taken())
    assert antwoord == {"fout": "media_decode_failed", "reden": "sporen_onleesbaar", "sleutel": bestandspas.sleutel(bron)}
    taken = bewaking.Taken()
    taken.sein(0, True)
    assert bewaking.antwoord({"taak": "bestandspas", "bron": maak("b.mkv"), "afnemer": "F6"}, taken) == {"fout": "worker_unavailable"}
    assert bewaking.antwoord({"taak": "bestandspas", "bron": str(bestandspas.MEDIA / "weg.mkv"), "afnemer": "F6"},
                             bewaking.Taken()) == {"fout": "not_found"}


def test_sleutel_is_gelijk_aan_die_van_de_plugin():
    # Zelfde vector als BestandskenmerkenTests in de plugin.
    assert bestandspas.sleutel("/media/films/Één film (2020)/film.mkv") == (
        "da52cd46f4edfccde1bdf5c63516c04d001124e5bb367f1912881797dcc67fe8")


def test_opdrachtbouwer_weigert_onvolledige_of_vreemde_sporen():
    for audio, tekst in ((None, []), (True, []), (1, [-1]), (1, list(range(9))), ("1", [])):
        with pytest.raises(ValueError, match="geweigerd"):
            opdrachten.bouw_bestandspas("/media/film.mkv", audio, tekst)
    with pytest.raises(ValueError, match="geweigerd"):
        opdrachten.bouw_bestandspas("film.mkv", 1, [])
    assert opdrachten.bouw_bestandspas("/media/film.mkv", None, [2])[-2:] == ["ass", "pipe:6"]
