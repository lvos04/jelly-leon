"""B03-054 (S-G3-13): de werkerdelen onder F4 niveau 3: tekens in de inventaris en de taal van ingebedde tekstsporen uit de cache."""
from importlib.util import find_spec
from pathlib import Path

import pytest
from jl_werker import bestandspas, bewaking
from jl_werker import ondertitel as o
from jl_werker.bewaking import Taken, antwoord

FIXTURES = Path(__file__).parent / "fixtures"
taal = pytest.mark.skipif(find_spec("py3langid") is None, reason="py3langid ontbreekt buiten de werker-runtime; de image-proef dekt dit")


def cues_uit(naam: str) -> list[list]:
    """De cues van een fixture in de vorm van de cache van de bestandspas: [begin_s, eind_s, stijl, tekst]."""
    return [[c.begin_ms / 1000, c.eind_ms / 1000, "Default", c.tekst] for c in o.lees((FIXTURES / naam).read_bytes())[0]]


@pytest.fixture
def pas(tmp_path, monkeypatch):
    """Een nagemaakte media en cachemap; de werker leest alleen de cache."""
    media = tmp_path / "film.mkv"
    media.write_bytes(b"x" * 64)
    cache = tmp_path / "cache"
    monkeypatch.setattr(bewaking, "INVOER", (tmp_path,))
    monkeypatch.setattr(bestandspas, "CACHE", cache)

    def schrijf(sporen: list[dict]) -> None:
        invoer = {"versie": bestandspas.VERSIE, "sleutel": bestandspas.sleutel(str(media)), **bestandspas.vingerafdruk(str(media))}
        bestandspas.schrijf_cache(cache, {**invoer, "kenmerken": {"cues": sporen}})

    return media, schrijf


def vraag(media: Path, **extra) -> dict:
    return antwoord({"taak": "subtitle.inventory", "bron": str(media), "ingebed": True, **extra}, Taken())


@taal
def test_inventaris_meldt_het_aantal_tekens(monkeypatch):
    monkeypatch.setattr(bewaking, "INVOER", (FIXTURES,))
    klaar = antwoord({"taak": "subtitle.inventory", "bron": str(FIXTURES / "nl_misvormd.srt")}, Taken())["klaar"]
    assert klaar["tekens"] == o.tekens(o.lees((FIXTURES / "nl_misvormd.srt").read_bytes())[0]) > 100


def test_tekens_telt_platte_tekst_zonder_markup():
    assert o.tekens([o.Cue(0, 1000, "<i>abc</i>"), o.Cue(1000, 2000, "{\\an8}de\nf")]) == 3 + 4


@taal
def test_ingebed_nederlands_spoor_getagd_als_engels_geeft_taal_nl_en_de_tag(pas):
    media, schrijf = pas
    schrijf([{"spoor": 2, "taal": "eng", "spoorsleutel": "embedded:2:subrip:eng", "cues": cues_uit("nl_misvormd.srt")}])
    klaar = vraag(media)["klaar"]
    (spoor,) = klaar["sporen"]
    assert (spoor["spoorsleutel"], spoor["tag"], spoor["taal"], spoor["nl_aandeel"]) == ("embedded:2:subrip:eng", "eng", "nl", 1.0)
    assert spoor["tekens"] > 100 and spoor["cues"] == 26 and spoor["zekerheid"] >= 0.9


@taal
def test_ingebed_kort_spoor_heeft_minder_dan_100_tekens(pas):
    media, schrijf = pas
    schrijf([{"spoor": 2, "taal": "nld", "spoorsleutel": "k", "cues": [[1.0, 2.0, "Default", "Ja."], [3.0, 4.0, "Default", "Nee."]]}])
    assert vraag(media)["klaar"]["sporen"][0]["tekens"] == 7


def test_ingebed_zonder_cache_of_met_gewijzigd_bestand_geeft_not_found(pas):
    media, schrijf = pas
    assert vraag(media) == {"fout": "not_found", "reden": "geen_bestandspas"}
    schrijf([{"spoorsleutel": "a", "cues": [[0.0, 1.0, "x", "Hallo wereld, dit is een zin."]]}])
    media.write_bytes(b"y" * 65)  # andere grootte: de cache hoort bij een oudere versie van het bestand
    assert vraag(media) == {"fout": "not_found", "reden": "geen_bestandspas"}


def test_ingebed_slaat_lege_sporen_over_en_weigert_extra_velden_en_pauze(pas):
    media, schrijf = pas
    schrijf([{"spoorsleutel": "leeg", "cues": []}])
    assert vraag(media) == {"klaar": {"sporen": []}}
    assert vraag(media, extra=1) == {"fout": "validation_error"}
    assert antwoord({"taak": "subtitle.inventory", "bron": "/etc/passwd", "ingebed": True}, Taken()) == {"fout": "validation_error"}
    taken = Taken()
    taken.gepauzeerd = True
    assert antwoord({"taak": "subtitle.inventory", "bron": str(media), "ingebed": True}, taken) == {"fout": "worker_unavailable"}
