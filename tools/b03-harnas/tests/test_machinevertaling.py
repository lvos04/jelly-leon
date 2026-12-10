from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

from b03h import clientmatrix
from b03h import machinevertaling as mv
from b03h.jfapi import Http
from b03h.stock import vrije_poort


def test_nepmotor_vertaalt_elke_cue_binnen_de_kwaliteitsgrenzen() -> None:
    # VertaalKwaliteit blokkeert bij >=10 % onvertaalde cues; trouw vraagt een lengteverhouding van 0,5-2,0.
    for bron in mv.BRON:
        doel = mv.vertaal(bron)
        assert doel != bron
        assert 0.5 <= len(doel) / len(bron) <= 2.0
        assert ("?" in bron) == ("?" in doel)


def test_nepmotor_protocol_en_geheim() -> None:
    poort = vrije_poort()
    env = {**os.environ, "MT_GEHEIM": "geheim-0123456789", "MT_SHA": mv.MODEL_SHA, "MT_WOORDEN": json.dumps(mv.SCHERP),
           "MT_POORT": str(poort)}
    proces = subprocess.Popen([sys.executable, "-I", "-c", mv.MOTOR], env=env)
    try:
        open_ = Http(f"http://127.0.0.1:{poort}")
        for _ in range(50):
            try:
                assert open_.doe("GET", "/readyz") == {"status": "ready"}
                break
            except OSError:
                time.sleep(0.1)
        assert open_.ruw("GET", "/translate/v1/models")[0] == 401
        met = Http(f"http://127.0.0.1:{poort}", {"Authorization": "Bearer geheim-0123456789"})
        assert met.doe("GET", "/translate/v1/models")["models"][0]["artifact_sha256"] == mv.MODEL_SHA
        uit = met.doe("POST", "/translate/v1/batch", body={"model_id": "mock-en-nl", "source_lang": "en", "target_lang": "nl",
                                                          "segments": [{"id": str(i), "text": t} for i, t in enumerate(mv.BRON)]})
        assert [s["text"] for s in uit["segments"]] == [mv.vertaal(t) for t in mv.BRON]
        assert all(set(s) == {"id", "text"} for s in uit["segments"])
    finally:
        proces.terminate()
        proces.wait(10)

def test_corpus_heeft_menselijk_nl_alleen_bij_hero(tmp_path: Path) -> None:
    bron = tmp_path / "hero.mp4"
    bron.write_bytes(b"video")
    koppelingen = mv.bereid_corpus(bron, tmp_path / "c")
    assert koppelingen == {"/media/movies": "."}
    assert sorted(p.name for p in (tmp_path / "c/hero").iterdir()) == ["hero.en.srt", "hero.mp4", "hero.nl.srt"]
    assert sorted(p.name for p in (tmp_path / "c/zonder").iterdir()) == ["zonder.en.srt", "zonder.mp4"]
    tekst = (tmp_path / "c/hero/hero.en.srt").read_text()
    assert len(re.findall(r"-->", tekst)) == len(mv.BRON)
    assert oct((tmp_path / "c/hero/hero.nl.srt").stat().st_mode & 0o777) == "0o644"


def _rij(standaard: int | None, menu: dict | None, default: bool = False) -> dict:
    return {"ondertitels": [{"Index": 0, "Language": "nld", "DisplayTitle": "Dutch - SUBRIP - Extern"},
                            {"Index": 1, "Language": "eng", "DisplayTitle": "English - SUBRIP - Extern"},
                            {"Index": 2, "Language": "nld", "Title": "Machinevertaling", "IsDefault": default,
                             "DisplayTitle": "Machinevertaling - Dutch - SUBRIP - Extern"}],
            "standaard_ondertitel": standaard, "gekozen_ondertitel": None, "ondertitelmenu": menu}


def test_jlt25_eist_markering_niet_standaard_en_kiesbaar() -> None:
    menu = {"namen": ["Uit", "Dutch", "English", "Machinevertaling - Dutch - SUBRIP - Extern"], "gekozen": 2, "geladen": True}
    goed = clientmatrix.jlt25(_rij(0, menu), gepubliceerd=True)
    assert goed["ok"] and goed["menselijk_nl_standaard"]
    assert clientmatrix.jlt25(_rij(2, menu), gepubliceerd=True)["ok"] is False  # machine als standaard
    assert clientmatrix.jlt25(_rij(0, menu, default=True), gepubliceerd=True)["ok"] is False
    assert clientmatrix.jlt25(_rij(0, {**menu, "geladen": False}), gepubliceerd=True)["ok"] is False
    assert clientmatrix.jlt25(_rij(0, menu), gepubliceerd=False)["ok"] is False  # stock mag geen machinevertaling hebben
    assert clientmatrix.jlt25({"ondertitels": None}, gepubliceerd=True)["ok"] is None


def test_stockvergelijking_en_modi_vinden_een_afwijking() -> None:
    ref = {"clients": [{"id": "web-chromium", "besluit": "DirectPlay", "redenen": ""}, {"id": "legacy"}]}
    uit = clientmatrix.stockvergelijking([{"id": "web-chromium", "besluit": "Transcode", "redenen": "X"}, {"id": "legacy"}], ref)
    assert uit["web-chromium"]["gelijk"] is False and uit["legacy"]["gelijk"] is None
    stock = {"Always/hero": {"standaard": "menselijk_nl", "besluit": "DirectPlay", "redenen": ""},
             "Always/zonder": {"standaard": None, "besluit": "DirectPlay", "redenen": ""}}
    assert mv.beoordeel_modi(stock, {**stock, "Always/zonder": {**stock["Always/zonder"], "standaard": "machine"}}) == []
    assert mv.beoordeel_modi(stock, {**stock, "Always/hero": {**stock["Always/hero"], "standaard": "machine"}})
