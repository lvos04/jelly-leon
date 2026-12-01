"""Spike streamroutes zonder inlog (S-G3-09, ADR-0042): de beoordeling, zonder containers."""

from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import spike_streaminlog as spike  # noqa: E402

DOEL = [r[0] for r in spike.DOELROUTES]
CONTROLE = [r[0] for r in spike.CONTROLEROUTES]


def _systeem(filter_aan: bool) -> dict:
    antwoorden = []
    for route in DOEL + CONTROLE:
        for vorm in spike.VORMEN:
            status = 206 if route in DOEL else (401 if route == "gebruiker_me" and vorm not in spike.GELDIG else 200)
            if filter_aan and route in DOEL and vorm in spike.ONGELDIG:
                status = 401
            antwoorden.append({"route": route, "vorm": vorm, "status": status,
                               "sha256": "s" + route if 200 <= status < 300 else None})
    return {"ids": {"vid": "1"}, "plugin": [], "antwoorden": antwoorden,
            "logregels": len(DOEL) * len(spike.ONGELDIG) if filter_aan else 0, "foutregels": []}


def _drie() -> dict:
    u = {"stock": _systeem(False), "uit": _systeem(False), "aan": _systeem(True)}
    for naam in ("uit", "aan"):
        u[naam]["plugin"] = [{"naam": "Jelly Leon", "status": "Active"}]
    return u


def _fouten(u: dict) -> list[str]:
    return [n for n, ok, _ in spike.beoordeel(u) if not ok]


def test_verwachte_uitkomst_geeft_alleen_uitspraken_in_orde() -> None:
    assert _fouten(_drie()) == []


def test_negatief_een_doelroute_die_met_filter_aan_nog_antwoordt_faalt() -> None:
    u = _drie()
    rij = next(a for a in u["aan"]["antwoorden"] if a["route"] == "ondertitel_ticks" and a["vorm"] == "api_key_legacy")
    rij.update(status=200, sha256="sondertitel_ticks")
    assert "aan: zonder geldige aanmelding 401 op elke doelroute en elke vorm" in _fouten(u)


def test_negatief_schakelaar_uit_met_ander_antwoord_dan_stock_faalt() -> None:
    u = _drie()
    next(a for a in u["uit"]["antwoorden"] if a["route"] == "video_stream_head")["status"] = 401
    assert any(f.startswith("negatief: schakelaar uit") for f in _fouten(u))


def test_negatief_filter_dat_een_controleroute_raakt_of_geldige_aanmelding_weigert_faalt() -> None:
    u = _drie()
    next(a for a in u["aan"]["antwoorden"] if a["route"] == "afbeelding" and a["vorm"] == "anoniem")["status"] = 401
    next(a for a in u["aan"]["antwoorden"] if a["route"] == "audio_stream" and a["vorm"] == "apikey").update(status=401, sha256=None)
    fouten = _fouten(u)
    assert "aan: controleroutes (afbeelding, publiek, /Users/Me) gelijk aan stock" in fouten
    assert "aan: met geldige aanmelding (kop of ApiKey) gelijk aan stock" in fouten


def test_negatief_plugin_niet_geladen_of_foutregel_faalt() -> None:
    u = _drie()
    u["aan"]["plugin"] = []
    u["uit"]["foutregels"] = ["[ERR] Jellyfin.Plugin.JellyLeon: kapot"]
    fouten = _fouten(u)
    assert "plugin geladen op uit en aan, niet op stock" in fouten
    assert "uit: geen foutregel over de plugin of het filter" in fouten


def test_aanmelding_zet_nooit_een_token_bij_ongeldige_vormen() -> None:
    for vorm in ("anoniem", "kop_zonder_token", "ongeldig_token"):
        koppen, query = spike.aanmelding(vorm, "geheim")
        assert "geheim" not in repr((koppen, query))
    assert spike.aanmelding("api_key_legacy", "geheim") == ({}, {"api_key": "geheim"})
    assert spike.aanmelding("apikey", "t") == ({}, {"ApiKey": "t"})
    assert spike.aanmelding("x_emby_token_legacy", "t") == ({"X-Emby-Token": "t"}, {})
    assert "x_emby_token_legacy" in spike.ONGELDIG
