"""Kwaliteitspas voor F4 (S-G3-11, B03-051): nep-ffprobe en nep-ffmpeg; geen echte media."""

import json
import os
import sys
from pathlib import Path

import pytest
from jl_werker import bestandspas, bewaking, kwaliteit, opdrachten

# Nep-gereedschap: gedrag per bestand uit "<bron>.nep.json" (probe, staart, vensters per -ss, bytes).
NEP = r'''
import json, os, sys
args = sys.argv[1:]
bron = args[-1] if "-i" not in args else args[args.index("-i") + 1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron + ".nep.args", "a") as log:
    log.write(json.dumps([os.path.basename(sys.argv[0])] + args) + "\n")
with open(bron, "rb") as f:
    f.read(4096)
if os.path.basename(sys.argv[0]) == "ffprobe":
    k = gedrag["staart"] if "-read_intervals" in args else gedrag["probe"]
    sys.stdout.write(k["uit"])
    sys.stderr.write(k.get("fout", "").replace("{bron}", bron))
    sys.exit(k.get("exit", 0))
v = gedrag["vensters"].get(args[args.index("-ss") + 1], {})
sys.stderr.write(v.get("fout", "").replace("{bron}", bron))
sys.exit(v.get("exit", 0))
'''

PROBE = json.dumps({"format": {"duration": "100.000", "format_name": "matroska"},
                    "streams": [{"index": 0, "codec_type": "video", "codec_name": "h264"},
                                {"index": 1, "codec_type": "audio", "codec_name": "aac", "tags": {"language": "dut"}}]})


@pytest.fixture
def omgeving(tmp_path, monkeypatch):
    bin_ = tmp_path / "bin"
    bin_.mkdir()
    for naam in ("ffprobe", "ffmpeg"):
        (bin_ / naam).write_text(f"#!{sys.executable}\n{NEP}")
        (bin_ / naam).chmod(0o755)
    monkeypatch.setattr(opdrachten, "FFMPEG_MAP", bin_)
    monkeypatch.setattr(opdrachten, "PYTHON", Path(sys.executable))
    media = tmp_path / "media"
    media.mkdir()
    monkeypatch.setattr(bestandspas, "MEDIA", media)
    monkeypatch.setattr(bewaking, "INVOER", (media,))

    def maak(grootte=50_000, **gedrag) -> str:
        pad = media / "film.mkv"
        pad.write_bytes(os.urandom(grootte))
        standaard = {"probe": {"uit": PROBE}, "staart": {"uit": "0,99.9\n1,99.95\n1,100.0\n"}, "vensters": {}}
        Path(str(pad) + ".nep.json").write_text(json.dumps({**standaard, **gedrag}))
        return str(pad)

    return maak


def pas(bron, niveau="1.5"):
    return kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": niveau})


def aanroepen(bron):
    return [json.loads(r) for r in Path(bron + ".nep.args").read_text().splitlines()]


def test_vingerafdruk_leest_alleen_kop_en_staart_en_een_klein_bestand_een_keer(tmp_path):
    klein = tmp_path / "k"
    klein.write_bytes(b"x" * 1000)
    assert kwaliteit.snelle_vingerafdruk(str(klein))["gelezen"] == 1000
    groot = tmp_path / "g"
    groot.write_bytes(os.urandom(kwaliteit.BLOK * 3))
    afdruk = kwaliteit.snelle_vingerafdruk(str(groot))
    assert afdruk["grootte"] == kwaliteit.BLOK * 3 and afdruk["gelezen"] == kwaliteit.BLOK * 2
    groot.write_bytes(groot.read_bytes()[:-1] + b"\x00" if groot.read_bytes()[-1] else groot.read_bytes()[:-1] + b"\x01")
    assert kwaliteit.snelle_vingerafdruk(str(groot))["sha256"] != afdruk["sha256"]


def test_vensterstarts_op_10_50_90_procent_nooit_voorbij_het_einde():
    assert kwaliteit.venster_starts(100) == [10.0, 50.0, 90.0]
    assert kwaliteit.venster_starts(1000) == [100.0, 500.0, 900.0]
    assert kwaliteit.venster_starts(12) == [1.2, 2.0]  # 90 procent wordt naar het einde begrensd; dubbele starts vallen weg
    assert kwaliteit.venster_starts(4) == [0.0]


def test_staarttijden_nemen_de_laatste_tijd_per_spoor_en_slaan_rommel_over():
    tekst = b"0,10.5\n1,11.0\n0,12.25\nN/A,3\n1,N/A\nrommel\n2,nan\n"
    assert kwaliteit.staart_tijden(tekst) == {"0": 12.25, "1": 11.0}


def test_niveau_1_5_decodeert_drie_vensters_en_rapporteert_ruwe_feiten(omgeving):
    kapot = "[matroska,webm @ 0x1] Read error at pos. 5\n[h264 @ 0x2] error while decoding MB\n"
    bron = omgeving(vensters={"10.000": {"exit": 0}, "50.000": {"exit": 1, "fout": kapot}})
    uit = pas(bron)
    assert uit["niveau"] == "1.5" and uit["versie"] == kwaliteit.VERSIE and uit["sleutel"] == bestandspas.sleutel(bron)
    assert uit["probe"]["duur_s"] == 100.0 and [s["soort"] for s in uit["probe"]["sporen"]] == ["video", "audio"]
    assert uit["probe"]["sporen"][1]["taal"] == "dut"
    assert uit["staart"]["laatste_s"] == {"0": 99.9, "1": 100.0}
    assert [(v["van_s"], v["exitcode"]) for v in uit["vensters"]] == [(10.0, 0), (50.0, 1), (90.0, 0)]
    assert uit["vensters"][1]["regels"][0].startswith("[matroska,webm @")
    ff = [a for a in aanroepen(bron) if a[0] == "ffmpeg"]
    assert len(ff) == 3 and all("-threads" in a and "-f" in a and a[-1] == "-" and "-y" not in a for a in ff)
    assert uit["gelezen_bytes"]["totaal"] > 0


def test_niveau_1_decodeert_niet_en_leest_de_staart_vanaf_10_s_voor_het_einde(omgeving):
    bron = omgeving()
    uit = pas(bron, "1")
    assert uit["vensters"] == [] and uit["staart"]["exitcode"] == 0
    assert [a for a in aanroepen(bron) if a[0] == "ffmpeg"] == []
    assert "90.000%" in [a for a in aanroepen(bron) if "-read_intervals" in a][0]


def test_een_containerfout_geeft_geen_staart_en_geen_vensters_en_het_pad_verdwijnt_uit_de_regels(omgeving):
    bron = omgeving(probe={"uit": "", "exit": 1, "fout": "{bron}: moov atom not found\n"})
    uit = pas(bron)
    assert uit["probe"]["exitcode"] == 1 and uit["probe"]["duur_s"] is None and uit["staart"] is None and uit["vensters"] == []
    assert uit["probe"]["regels"] == ["<media>: moov atom not found"] and bron not in json.dumps(uit)


def test_regels_zijn_begrensd(omgeving):
    bron = omgeving(probe={"uit": PROBE, "fout": "\n".join("x" * 1000 for _ in range(50))})
    regels = pas(bron)["probe"]["regels"]
    assert len(regels) == kwaliteit.MAX_REGELS and all(len(r) == kwaliteit.MAX_REGEL for r in regels)


def test_ontbrekend_bestand_en_gewijzigd_bestand(omgeving, tmp_path):
    bron = omgeving()
    os.unlink(bron)
    with pytest.raises(bestandspas.PasFout) as fout:
        pas(bron)
    assert fout.value.code == "not_found"
    bron = omgeving(vensters={})
    echt = kwaliteit.bestandspas.draai

    def wijzig(taken, opdracht, pcm=None):
        if opdracht[0].endswith("ffmpeg"):
            Path(bron).write_bytes(b"anders" * 100)
        return echt(taken, opdracht)

    with pytest.raises(bestandspas.PasFout) as fout:
        kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": "1.5"}, wijzig)
    assert fout.value.code == "media_changed"


def test_opdrachten_lezen_alleen_en_eisen_een_absoluut_pad():
    for opdracht in (opdrachten.bouw_kwaliteit_probe("/media/a.mkv"), opdrachten.bouw_kwaliteit_staart("/media/a.mkv", 90),
                     opdrachten.bouw_kwaliteit_venster("/media/a.mkv", 10)):
        assert "/media/a.mkv" in opdracht and "-y" not in opdracht and not any("hwaccel" in a for a in opdracht)
    assert opdrachten.bouw_kwaliteit_venster("/media/a.mkv", 10)[-3:] == ["-f", "null", "-"]
    for fout in (lambda: opdrachten.bouw_kwaliteit_probe("a.mkv"), lambda: opdrachten.bouw_kwaliteit_staart("a.mkv", 1),
                 lambda: opdrachten.bouw_kwaliteit_venster("a.mkv", 1)):
        with pytest.raises(ValueError, match="geweigerd"):
            fout()


def test_socket_levert_het_resultaat_en_weigert_vreemde_vormen(omgeving):
    bron = omgeving()
    taken = bewaking.Taken()
    assert "klaar" in bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "1"}, taken)
    for verzoek in ({"taak": "kwaliteit", "bron": bron, "niveau": "2"}, {"taak": "kwaliteit", "bron": bron, "niveau": "1", "uit": "/x"},
                    {"taak": "kwaliteit", "bron": "film.mkv", "niveau": "1"}, {"taak": "kwaliteit", "bron": "/etc/passwd", "niveau": "1"},
                    {"taak": "kwaliteit", "bron": bron}):
        assert bewaking.antwoord(verzoek, taken) == {"fout": "validation_error"}
