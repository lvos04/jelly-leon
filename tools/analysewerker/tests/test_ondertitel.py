import hashlib
import json
import os
import re
import time
from importlib.util import find_spec
from pathlib import Path

import pytest
from jl_werker import bewaking
from jl_werker import ondertitel as o
from jl_werker.bewaking import Taken, antwoord

FIXTURES = Path(__file__).parent / "fixtures"
CORPUS = os.environ.get("JL_CORPUS")  # optioneel: de map `bron` van het lokale mediacorpus (alleen op de ontwikkelmachine)
taal = pytest.mark.skipif(find_spec("py3langid") is None, reason="py3langid ontbreekt buiten de werker-runtime; de image-proef dekt dit")


def vraag(tak, pad, **opties):
    return antwoord({"taak": tak, "bron": str(pad), **opties}, Taken())


@pytest.fixture(autouse=True)
def toegestaan(monkeypatch):
    # De fixtures staan buiten /media; alleen deze test verruimt de pad-allowlist van de dienst.
    from jl_werker import bewaking
    monkeypatch.setattr(bewaking, "INVOER", (FIXTURES, *( [Path(CORPUS)] if CORPUS else [] )))


def test_misvormde_srt_wordt_volledig_gelezen_en_blijft_bytegelijk(tmp_path):
    bron = FIXTURES / "nl_misvormd.srt"
    voor = hashlib.sha256(bron.read_bytes()).hexdigest()
    cues, info = o.lees(bron.read_bytes())
    assert len(cues) == 26 and info["misvormd"] and cues[0].tekst.startswith("Dit is een proef")
    assert hashlib.sha256(bron.read_bytes()).hexdigest() == voor


def test_inventaris_en_qc_schrijven_niets(monkeypatch):
    monkeypatch.setattr(o, "vensters", lambda cues: [])  # de taalstap is hier niet nodig
    voor = sorted((p.name, p.stat().st_mtime_ns) for p in FIXTURES.iterdir())
    for tak in ("subtitle.inventory", "subtitle.qc"):
        assert "klaar" in vraag(tak, FIXTURES / "nl_misvormd.srt")
    assert voor == sorted((p.name, p.stat().st_mtime_ns) for p in FIXTURES.iterdir())


@taal
def test_nl_vensters_en_qc_ok():
    inv = vraag("subtitle.inventory", FIXTURES / "nl_misvormd.srt")["klaar"]
    assert (inv["cues"], inv["taal"], inv["nl_aandeel"]) == (26, "nl", 1.0)
    assert all(v["nl"] >= o.NL_DREMPEL for v in inv["vensters"]) and sum(v["cues"] for v in inv["vensters"]) == 26
    assert vraag("subtitle.qc", FIXTURES / "nl_misvormd.srt")["klaar"]["ok"]


@taal
@pytest.mark.parametrize("naam", ["en.srt", "nl_met_engels_venster.srt"])
def test_negatief_vreemde_taal_blokkeert(naam):
    assert "taal" in vraag("subtitle.qc", FIXTURES / naam)["klaar"]["blokkades"]


@taal
def test_verwachte_taal_en_blokkeert_niet_op_nl():
    assert vraag("subtitle.qc", FIXTURES / "en.srt", verwachte_taal="en")["klaar"]["blokkades"] == []


def test_injectie_wordt_platte_tekst():
    uit, verwijderd = o.schoon('<script>alert(1)</script><img src=x onerror=alert(1)> 5 < 6 <i>a</i>')
    assert "<script" not in uit and "onerror" not in uit and "&lt; 6" in uit and "<i>a</i>" in uit and verwijderd == 3
    assert o.schoon('<font color="#f00" onclick=x>r</font>')[0] == '<font color="#f00">r</font>'


@taal
def test_injectie_komt_nergens_als_markup_in_het_antwoord():
    assert not re.search(r"<|onerror|javascript", json.dumps(vraag("subtitle.qc", FIXTURES / "injectie.srt")))


def test_regelafbreking_zonder_tekstverlies():
    zin = "dit is een zin die netjes over twee regels van tweeenveertig tekens past"
    regels, te_lang = o.breek_regels(zin)
    assert not te_lang and len(regels) == 2 and max(map(len, regels)) <= 42 and " ".join(regels) == zin
    lang = "woord " * 40
    regels, te_lang = o.breek_regels(lang)
    assert te_lang and " ".join(regels).split() == lang.split()


def test_harde_structuurblokkade_zonder_taalmodel(tmp_path, monkeypatch):
    bron = tmp_path / "x.srt"
    bron.write_text("1\n00:00:05,000 --> 00:00:04,000\nIets\n\n2\n00:00:01,000 --> 00:00:02,000\nTweede\n")
    monkeypatch.setattr(o, "vensters", lambda cues: [])
    from jl_werker import bewaking
    monkeypatch.setattr(bewaking, "INVOER", (tmp_path,))
    uitkomst = vraag("subtitle.qc", bron, mediaduur_s=1.5)["klaar"]
    assert "structuur" in uitkomst["blokkades"] and not uitkomst["ok"]


def test_zachte_regels_blokkeren_niet(tmp_path, monkeypatch):
    bron = tmp_path / "x.srt"
    bron.write_text("1\n00:00:01,000 --> 00:00:01,400\n" + "A" * 80 + "\n\n2\n00:00:01,450 --> 00:00:09,000\nKort\n")
    monkeypatch.setattr(o, "vensters", lambda cues: [])
    from jl_werker import bewaking
    monkeypatch.setattr(bewaking, "INVOER", (tmp_path,))
    uitkomst = vraag("subtitle.qc", bron)["klaar"]
    assert uitkomst["blokkades"] == []
    assert {k for k, v in uitkomst["zacht"].items() if v["aantal"]} == {"te_lang", "te_veel_regels", "tps", "te_kort", "te_lang_in_tijd", "gat"}


@pytest.mark.parametrize("extra", [
    {"bron": "/etc/passwd"}, {"bron": "relatief.srt"}, {"bron": "/x/a.mkv"}, {"extra": 1}, {"tps_max": "x"}, {"mediaduur_s": True},
])
def test_ongeldig_verzoek_wordt_geweigerd(extra):
    verzoek = {"taak": "subtitle.qc", "bron": str(FIXTURES / "en.srt"), **extra}
    assert antwoord(verzoek, Taken()) == {"fout": "validation_error"}


def test_inventaris_weigert_opties_en_pauze_en_ontbrekend_bestand():
    assert antwoord({"taak": "subtitle.inventory", "bron": str(FIXTURES / "en.srt"), "tps_max": 17}, Taken()) == {"fout": "validation_error"}
    assert vraag("subtitle.inventory", FIXTURES / "bestaat_niet.srt") == {"fout": "not_found"}
    taken = Taken()
    taken.gepauzeerd = True
    assert antwoord({"taak": "subtitle.qc", "bron": str(FIXTURES / "en.srt")}, taken) == {"fout": "worker_unavailable"}


def test_geen_gewoon_bestand_en_te_groot(tmp_path, monkeypatch):
    from jl_werker import bewaking
    monkeypatch.setattr(bewaking, "INVOER", (tmp_path,))
    os.mkfifo(tmp_path / "pijp.srt")
    (tmp_path / "echt.srt").write_text("x")
    os.symlink(tmp_path / "echt.srt", tmp_path / "link.srt")
    assert vraag("subtitle.qc", tmp_path / "pijp.srt")["reden"] == "geen_gewoon_bestand"
    assert vraag("subtitle.qc", tmp_path / "link.srt")["fout"] == "media_read_failed"
    monkeypatch.setattr(o, "MAX_BYTES", 0)
    assert vraag("subtitle.qc", tmp_path / "echt.srt")["reden"] == "te_groot"


def test_codering_en_naar_srt():
    cues, info = o.lees("1\n00:00:01,000 --> 00:00:02,000\nCafé ñandú\n".encode("cp1252"))
    assert info["codering"] != "utf-8" and "Caf" in cues[0].tekst
    assert o.naar_srt(cues).startswith("1\n00:00:01,000 --> 00:00:02,000\n")


@taal
@pytest.mark.skipif(not CORPUS, reason="alleen met JL_CORPUS (lokaal corpus)")
def test_corpus_nl_referenties():
    pioneer = "pioneer-one/subs/S01E01.nl.Dutch.updated.Addic7ed.com.srt"
    for rel, cues in (("blender/sintel/subs/sintel_nl.srt", 26), ("blender/tos/subs/TOS-nl.srt", 76), (pioneer, 556)):
        r = vraag("subtitle.qc", Path(CORPUS) / rel)["klaar"]
        assert r["cues"] == cues and r["nl_aandeel"] == 1.0 and r["blokkades"] == []


@pytest.mark.parametrize("formaat", ["srt", "vtt", "ass"])
@pytest.mark.parametrize("vorm", ["<a" * 500_000, "<i " * 350_000, "< a" * 350_000, "{" * 1_000_000, "<" * 1_000_000, "{a" * 500_000],
    ids=["a", "i", "spatie-a", "accolade", "haak", "accolade-a"])
def test_vijandige_markup_van_1_mb_blijft_snel(tmp_path, monkeypatch, formaat, vorm):
    if formaat != "srt":
        pytest.importorskip("pysubs2", reason="pysubs2 hoort bij de werker-runtime; de imagejob en de werker-audit dekken vtt en ass")
    kop, tijd = {
        "srt": ("", "1\n00:00:01,000 --> 00:00:03,000\n"),
        "vtt": ("WEBVTT\n\n", "00:00:01.000 --> 00:00:03.000\n"),
        "ass": ("[Script Info]\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n",
                "Dialogue: 0,0:00:01.00,0:00:03.00,Default,,0,0,0,,"),
    }[formaat]
    bron = tmp_path / f"vijand.{formaat}"
    bron.write_text(f"{kop}{tijd}{vorm}\n", encoding="utf-8")
    monkeypatch.setattr(bewaking, "INVOER", (tmp_path,))
    monkeypatch.setattr(o, "vensters", lambda cues: [])  # de taalstap (py3langid) hoort hier niet bij
    begin = time.monotonic()
    for tak in ("subtitle.inventory", "subtitle.qc"):
        assert "klaar" in vraag(tak, bron)
    assert time.monotonic() - begin < 10
    assert vraag("subtitle.qc", bron)["klaar"]["afgekapt"] is True
    assert "afgekapt" not in vraag("subtitle.inventory", bron)["klaar"]


def test_normaal_bestand_is_niet_afgekapt(monkeypatch):
    monkeypatch.setattr(o, "vensters", lambda cues: [])
    assert vraag("subtitle.qc", FIXTURES / "en.srt")["klaar"]["afgekapt"] is False


@pytest.mark.parametrize("opties", [
    {"max_tekens": 42.5}, {"max_regels": 2.0}, {"max_tekens": 0}, {"max_tekens": 10**6}, {"max_regels": 11},
])
def test_max_tekens_en_max_regels_alleen_als_redelijk_geheel_getal(monkeypatch, opties):
    monkeypatch.setattr(o, "vensters", lambda cues: [])
    assert vraag("subtitle.qc", FIXTURES / "en.srt", **opties) == {"fout": "validation_error"}
    assert "klaar" in vraag("subtitle.qc", FIXTURES / "en.srt", max_tekens=60, max_regels=3)


def test_onverwachte_fout_geeft_foutcode_en_geen_uitzondering(monkeypatch):
    def stuk(taak, verzoek):
        raise RuntimeError("boem")
    monkeypatch.setattr(o, "voer_uit", stuk)
    assert vraag("subtitle.qc", FIXTURES / "en.srt") == {"fout": "internal_error"}
