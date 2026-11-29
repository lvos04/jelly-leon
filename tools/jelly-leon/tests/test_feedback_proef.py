"""B03-035 (JLT-12): de hulpfuncties van de E2E-feedbackproef."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import feedback_proef as proef  # noqa: E402


def test_aandeel_telt_alleen_de_top_10():
    genres = {f"i{n}": "Komedie" if n % 2 else "Drama" for n in range(14)}
    top = [f"i{n}" for n in range(14)]
    assert proef.aandeel(top, genres, "Komedie") == 5
    assert proef.aandeel(top[1:], genres, "Komedie") == 5
    assert proef.aandeel([], genres, "Komedie") == 0


def test_kop_negeert_hoofdletters():
    assert proef.kop({"idempotent-replay": "true"}, "Idempotent-Replay") == "true"
    assert proef.kop({}, "Idempotent-Replay") is None


def test_wacht_tot_faalt_na_de_grens():
    assert proef.wacht_tot(lambda: True) < 1
    with pytest.raises(ValueError, match="niet binnen"):
        proef.wacht_tot(lambda: False, binnen=0.2)


def test_corpus_heeft_twee_gelijke_genres_en_een_bekeken_titel_per_genre():
    assert {g: sum(v == g for v in proef.FILMS.values()) for g in proef.GENRES} == {"Drama": 8, "Komedie": 8}
    assert {proef.FILMS[n] for n in proef.BEKEKEN} == set(proef.GENRES)
