"""JLT-19: de beoordeling telt ongeldige runs, faalt terecht op een grens en meet media-leesacties echt."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import aanbeveling_prestatie as meting  # noqa: E402


def run(nummer, systeem, geldig=True, reden="", **meer):
    basis = {"similar_ms": [10.0] * 20, "pss_na_mib": 400.0}
    if systeem == "jellyleon":
        basis.update(home_koud_ms=[100.0] * 10, home_warm_ms=[10.0] * 50, similar_ms=[12.0] * 20, pss_na_mib=500.0,
                     herberekening_ms=30_000, media_leesacties=0)
    return {"run": nummer, "systeem": systeem, "last": {"geldig": geldig, "reden": reden}, **basis, **meer}


def drie_paren(**jl):
    return [r for n in range(3) for r in (run(n, "stock"), run(n, "jellyleon", **jl))]


def test_p95_nearest_rank():
    assert meting.p95(list(range(1, 101))) == 95
    assert meting.p95([7.0]) == 7.0
    with pytest.raises(ValueError):
        meting.p95([])


def test_drie_geldige_paren_binnen_de_grenzen():
    uit = meting.beoordeel(drie_paren())
    assert uit["uitkomst"] == "Sim-geslaagd" and uit["geldige_paren"] == 3 and uit["ongeldig"] == []
    assert uit["waarden"]["similar_factor"] == 1.2 and uit["waarden"]["extra_pss_mib"] == 100.0


def test_ongeldige_run_wordt_geteld_en_niet_stil_weggelaten():
    runs = drie_paren()
    runs[1]["last"] = {"geldig": False, "reden": "loadavg(1 min) 3.10 > 2.0 vóór de run"}
    uit = meting.beoordeel(runs)
    assert uit["uitkomst"] == "NIET GEMETEN" and uit["geldige_paren"] == 2
    assert uit["ongeldig"] == [{"run": 0, "systeem": "jellyleon", "reden": "loadavg(1 min) 3.10 > 2.0 vóór de run"}]
    assert uit["runs_totaal"] == 6


def test_fout_in_een_run_telt_als_ongeldig_paar():
    runs = drie_paren()
    runs[0] = {"run": 0, "systeem": "stock", "last": {"geldig": True, "reden": ""}, "fout": "ValueError: x"}
    uit = meting.beoordeel(runs)
    assert uit["uitkomst"] == "NIET GEMETEN" and uit["ongeldig"][0]["reden"] == "ValueError: x"


def test_verzoek_tijdens_voorladen_staat_apart_en_telt_niet_als_koud():
    uit = meting.beoordeel(drie_paren(home_tijdens_voorladen_ms=[900.0]))
    assert uit["waarden"]["info_home_tijdens_voorladen_p95_ms"] == 900.0
    assert uit["waarden"]["home_koud_p95_ms"] == 100.0 and uit["uitkomst"] == "Sim-geslaagd"
    assert "info_home_tijdens_voorladen_p95_ms" not in meting.GRENZEN


@pytest.mark.parametrize("veld,waarde,sleutel", [
    ("home_koud_ms", [300.0] * 10, "home_koud_p95_ms"), ("home_warm_ms", [60.0] * 50, "home_warm_p95_ms"),
    ("similar_ms", [16.0] * 20, "similar_factor"), ("pss_na_mib", 650.0, "extra_pss_mib"),
    ("herberekening_ms", 121_000, "herberekening_s"), ("media_leesacties", 1, "media_leesacties"),
])
def test_elke_grens_faalt_terecht(veld, waarde, sleutel):
    uit = meting.beoordeel(drie_paren(**{veld: waarde}))
    assert uit["uitkomst"] == "Sim-mislukt" and uit["binnen_grens"][sleutel] is False
    assert sum(not v for v in uit["binnen_grens"].values()) == 1


def test_mediateller_ziet_open_en_lezen_via_een_harde_link(tmp_path):
    stub = tmp_path / "stub.mkv"
    stub.write_bytes(b"x" * 10)
    link = tmp_path / "film.mkv"
    link.hardlink_to(stub)
    teller = meting.MediaTeller(stub)
    try:
        assert teller.lees() == 0
        link.stat()
        assert teller.lees() == 0
        link.read_bytes()
        assert teller.lees() >= 2
        assert teller.lees() == 0
    finally:
        teller.sluit()
