"""Streaminlogfilter (S-G3-10, ADR-0042): de beoordeling van de extra gevallen (a) en (b), zonder containers."""

from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import spike_streaminlog as spike  # noqa: E402
import streaminlog_proef as proef  # noqa: E402

DOEL = [r[0] for r in spike.DOELROUTES]
GEVALLEN = ("ingetrokken_token_kop", "ingetrokken_token_apikey", "verwijderde_sleutel", "uitgezet_account",
            "zonder_bibliotheekrechten")


def _extra(filter_aan: bool) -> dict:
    uit = {g: {r: (401 if filter_aan and g != "zonder_bibliotheekrechten" else 206) for r in DOEL} for g in GEVALLEN}
    return {"extra": uit}


def _fouten(u: dict) -> list[str]:
    return [n for n, ok, _ in proef.beoordeel_extra(u) if not ok]


def test_verwachte_uitkomst_is_in_orde() -> None:
    assert _fouten({"stock": _extra(False), "aan": _extra(True)}) == []


def test_ingetrokken_token_dat_nog_streamt_is_een_fout() -> None:
    u = {"stock": _extra(False), "aan": _extra(True)}
    u["aan"]["extra"]["ingetrokken_token_kop"]["video_stream"] = 206
    assert _fouten(u) == ["(a) aan: ingetrokken_token_kop geeft 401 op elke doelroute"]


def test_stock_die_al_weigert_maakt_de_proef_zinloos() -> None:
    u = {"stock": _extra(False), "aan": _extra(True)}
    u["stock"]["extra"]["verwijderde_sleutel"]["audio_stream"] = 401
    assert _fouten(u) == ["(a) stock: verwijderde_sleutel levert de route (uitgangssituatie)"]


def test_uitgezet_account_mag_401_of_403_krijgen() -> None:
    u = {"stock": _extra(False), "aan": _extra(True)}
    u["aan"]["extra"]["uitgezet_account"]["ondertitel_extern"] = 403
    assert _fouten(u) == []
    u["aan"]["extra"]["uitgezet_account"]["ondertitel_extern"] = 200
    assert _fouten(u) == ["aan: een uitgezet account wordt op elke doelroute geweigerd (401/403)"]


def test_zonder_bibliotheekrechten_volgt_het_filter_stock_in_beide_richtingen() -> None:
    u = {"stock": _extra(False), "aan": _extra(True)}
    u["aan"]["extra"]["zonder_bibliotheekrechten"]["video_stream"] = 401
    assert len(_fouten(u)) == 1
    u = {"stock": _extra(False), "aan": _extra(True)}
    for status in (u["stock"]["extra"]["zonder_bibliotheekrechten"], u["aan"]["extra"]["zonder_bibliotheekrechten"]):
        status["video_stream"] = 403
    assert _fouten(u) == []


def test_schakelaarpoort_in_de_code_volgt_het_clienttestrapport() -> None:
    """B03-010: het filter mag pas aan na een clienttest die in orde is; de constante in de plugin volgt het rapport."""
    import json
    import re

    repo = Path(__file__).resolve().parents[3]
    bron = (repo / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Core/Http/StreamInlog.cs").read_text(encoding="utf-8")
    rapport = json.loads((repo / "docs/platform-v2/test-evidence/s-g3-10-clienttest.json").read_text(encoding="utf-8"))
    constante = re.search(r"public const bool ClienttestInOrde = (true|false);", bron)
    assert constante, "ClienttestInOrde niet gevonden"
    assert rapport["clienttest_in_orde"] == all(c["speelt_af_met_filter_aan"] for c in rapport["clients"])
    assert (constante.group(1) == "true") == rapport["clienttest_in_orde"]
    if not rapport["clienttest_in_orde"]:
        assert re.search(r'ClienttestUitkomst =\s*"wijziging uit: [^"]+ breekt', bron)
        assert rapport["besluit"].startswith("wijziging uit: ")
