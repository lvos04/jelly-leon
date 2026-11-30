"""S-G2-35: stilte-orakel (spike F5-S2 (f)) en de beoordeling van dynamic-range via CDP (spike F5-S2 (c))."""

from __future__ import annotations

import json
import subprocess
from types import SimpleNamespace

import pytest
from test_apparaten import observatie

from b03h import apparaten, spike_f5s2, web

GELUID = {"piek": 0.13, "monsters": 40, "staat": "running", "fout": None}


def test_stilte_orakel_oordeel():
    assert web.audio_oordeel(GELUID, True) is True
    assert web.audio_oordeel({**GELUID, "piek": 0.0}, True) is False
    assert web.audio_oordeel({**GELUID, "piek": web.STILTE_DREMPEL}, True) is False
    assert web.audio_oordeel(GELUID, False) is None
    # Een AnalyserNode die niet loopt of te kort mat, zegt niets: nooit 'niet stil' en nooit 'stil'.
    for fout in ({"staat": "suspended"}, {"monsters": web.MIN_MONSTERS - 1}, {"fout": "InvalidStateError"}):
        assert web.audio_oordeel({**GELUID, **fout}, True) == "niet gemeten"
    assert web.audio_oordeel(None, True) == "niet gemeten"
    assert web.piek_dbfs(GELUID) == -17.7 and web.piek_dbfs({"piek": 0}) is None


def test_harnasbrug_vult_het_oordeel_per_item(monkeypatch, tmp_path):
    (tmp_path / "node_modules" / "playwright").mkdir(parents=True)
    monkeypatch.setattr(web, "WEB", tmp_path)
    items = [{"naam": "geluid", "heeft_audio": True, "audio": GELUID},
             {"naam": "stil", "heeft_audio": True, "audio": {**GELUID, "piek": 0}},
             {"naam": "zonder", "heeft_audio": False, "audio": None}, {"naam": "fout", "fout": "x"}]
    uit = SimpleNamespace(stdout="log\n" + json.dumps({"items": items}), stderr="", returncode=0)
    monkeypatch.setattr(subprocess, "run", lambda *a, **k: uit)
    d = web.harnas("speel", {"browser": "chromium"})
    assert [i.get("audio_niet_stil", "afwezig") for i in d["items"]] == [True, False, None, "afwezig"]


def test_stille_direct_play_is_een_onterechte_direct_play():
    stil = apparaten.lees_start({"id": "s"}, "a5", {**observatie(), "audio_niet_stil": False})
    assert stil["orakel_ok"] is False and stil["classificatie"] == "onterechte Direct Play"
    for waarde in (True, None, "niet gemeten"):
        r = apparaten.lees_start({"id": "s"}, "a5", {**observatie(), "audio_niet_stil": waarde})
        assert r["orakel_ok"] is True and r["classificatie"] == "DirectPlay"


def test_hdr_profiel_neemt_alleen_videorangetype():
    profiel = {"CodecProfiles": [
        {"Type": "Video", "Codec": "av1", "Conditions": [{"Property": "VideoRangeType", "Value": "SDR|HDR10|HLG"},
                                                         {"Property": "VideoLevel", "Value": "19"}]},
        {"Type": "Audio", "Codec": "aac", "Conditions": [{"Property": "AudioChannels", "Value": "6"}]}]}
    assert spike_f5s2.hdr_profiel(profiel) == {"Video/av1": ["HDR10", "HLG", "SDR"]}
    assert spike_f5s2.hdr_profiel(None) == {}


def _stilte(**afwijking):
    rij = {"geluid": {"audio_niet_stil": True}, "stil": {"audio_niet_stil": False}, "zonder-audio": {"audio_niet_stil": None}}
    webkit = {"geluid": {"audio_niet_stil": "niet gemeten"}, "stil": {"audio_niet_stil": "niet gemeten"},
              "zonder-audio": {"audio_niet_stil": None}}
    return {"chromium": {**rij, **afwijking}, "firefox": {**rij, **afwijking}, "webkit": webkit}


def _hdr(std_besluit="DirectPlay", leest=False, emulatie=True, queries=True):
    """Twee standen; zonder emulatie blijft de gemeten waarde in Chromium 'standard'."""
    vragen = ["(pointer: fine)"] + (["(dynamic-range: high)"] if leest else []) if queries else []

    def stand(s, besluit):
        waarde = s if emulatie or s == "standard" else "standard"
        return {"media_dynamic_range": {"dynamic-range": waarde, "video-dynamic-range": None}, "media_queries": vragen,
                "hdr_profiel": {"Video/av1": ["HDR10", "SDR"]}, "besluiten": {"av1": besluit}}
    return {"standard": stand("standard", std_besluit), "high": stand("high", "DirectPlay")}


def test_beoordeling_spikes():
    # Gemeten met jellyfin-web 12.4: geen dynamic-range-query, en Chromium negeert de CDP-emulatie.
    d = spike_f5s2.beoordeel(_stilte(), _hdr(emulatie=False))
    assert d["geslaagd"] == d["totaal"] == 11 and d["conclusie_c"] == "client leest dynamic-range niet uit"
    assert d["cdp_emulatie_dynamic_range_werkt"] is False and d["hdr_directplay_bij_standard"] == ["av1"]
    d = spike_f5s2.beoordeel(_stilte(), _hdr(std_besluit="Transcode", leest=True))
    assert d["conclusie_c"] == "client kiest bij standard niet het HDR-pad" and d["geslaagd"] == d["totaal"]


@pytest.mark.parametrize("stilte,hdr,fout", [
    # Negatief: een stil spoor dat 'niet stil' heet, of een meting die ontbreekt, slaagt niet.
    (_stilte(stil={"audio_niet_stil": True}), _hdr(), "stil geeft"),
    (_stilte(geluid={"audio_niet_stil": "niet gemeten"}), _hdr(), "geluid geeft"),
    # Een client die dynamic-range leest maar bij standard toch HDR direct afspeelt, of een emulatie die niet werkt.
    (_stilte(), _hdr(leest=True), "niet het HDR-pad"),
    (_stilte(), _hdr(leest=True, emulatie=False), "niet het HDR-pad"),
    (_stilte(), _hdr(queries=False), "per stand vastgelegd"),
    (_stilte(), {"high": _hdr()["high"]}, "per stand vastgelegd"),
])
def test_beoordeling_spikes_negatief(stilte, hdr, fout):
    d = spike_f5s2.beoordeel(stilte, hdr)
    assert d["geslaagd"] < d["totaal"]
    assert any(fout in u["uitspraak"] for u in d["uitspraken"] if not u["ok"])
