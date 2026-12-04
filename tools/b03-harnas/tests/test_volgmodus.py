"""Rekendelen en de nagebootste websessie van het volgmodusbewijs (S-G3-21, JLT-07); zonder emulator, server of netwerk."""
from __future__ import annotations

import argparse
import json
import socket
import struct
import threading
import time
from pathlib import Path
from typing import Any

import pytest

from b03h import bewijs, volgmodus


def schermafdruk(frame: int, *, breedte: int = 1280, hoogte: int = 720, kop: int = 12, overlay: bool = False) -> bytes:
    """Ruwe screencap met het framecode-raster op de plaats van het corpusrecept (blokken van 72 px, gleuf van 8 px)."""
    pix = bytearray(breedte * hoogte * 4)
    for y in range(round(20 * hoogte / 720), round(72 * hoogte / 720)):
        for i in range(16):
            if frame >> i & 1:
                for x in range(round(i * 80 * breedte / 1280), round((i * 80 + 72) * breedte / 1280)):
                    o = (y * breedte + x) * 4
                    pix[o:o + 3] = b"\xff\xff\xff"
    if overlay:
        for x in range(0, breedte):
            o = (round(46 * hoogte / 720) * breedte + x) * 4
            pix[o:o + 3] = b"\xff\xff\xff"
    return struct.pack("<III", breedte, hoogte, 1) + (b"\0" * (kop - 12)) + bytes(pix)


@pytest.mark.parametrize("frame", [1, 1234, 5663, 0b1010101010101010])
@pytest.mark.parametrize(("breedte", "hoogte", "kop"), [(1280, 720, 12), (1920, 1080, 16)])
def test_raster_leest_het_framenummer_ook_op_andere_resolutie_en_kop(frame: int, breedte: int, hoogte: int, kop: int) -> None:
    assert volgmodus.lees_raster(schermafdruk(frame, breedte=breedte, hoogte=hoogte, kop=kop)) == frame


def test_raster_geeft_none_bij_overlay_zwart_beeld_of_onbekend_formaat() -> None:
    assert volgmodus.lees_raster(schermafdruk(1234, overlay=True)) is None  # gleuf niet donker
    assert volgmodus.lees_raster(schermafdruk(0)) is None  # zwart beeld mag nooit als frame 0 tellen
    assert volgmodus.lees_raster(b"kort") is None
    assert volgmodus.lees_raster(struct.pack("<III", 1280, 720, 9) + b"\0" * (1280 * 720 * 4)) is None


def test_framenummer_naar_tijd() -> None:
    assert volgmodus.frame_ms(24000) == pytest.approx(1_001_000)


def test_plan_heeft_minstens_dertig_acties_en_blijft_binnen_de_video() -> None:
    plan = volgmodus.maak_plan()
    assert len(plan) >= volgmodus.MIN_ACTIES
    assert [s["actie"] for s in plan].count("volgende") == len(volgmodus.ITEMS) - 1
    assert {"pauze", "hervat", "seek", "volgende"} <= {s["actie"] for s in plan}
    assert volgmodus.plan_positie_max_s(plan) < volgmodus.DUUR_S - 15


def meting(verschil: float | None, onzekerheid: float = 100.0) -> dict[str, Any]:
    return {"verschil_ms": verschil, "onzekerheid_ms": onzekerheid}


def test_beoordeling_p95_met_onzekerheid_en_gate() -> None:
    goed = volgmodus.beoordeel([meting(v) for v in range(-900, 900, 50)] * 2)
    assert goed["n"] == 72 and goed["gate"] == "gate" and goed["binnen_tolerantie"]
    assert goed["p95_met_onzekerheid_ms"] == pytest.approx(goed["p95_ms"] + 100, abs=1)
    slecht = volgmodus.beoordeel([meting(500.0)] * 28 + [meting(2500.0)] * 4)
    assert not slecht["binnen_tolerantie"]  # p95 van de laatste vier bepaalt het resultaat
    grens = volgmodus.beoordeel([meting(1950.0, 100.0)] * 40)
    assert grens["p95_ms"] == 1950.0 and not grens["binnen_tolerantie"]  # 1950 + 100 > 2000: de onzekerheid telt mee


def test_beoordeling_te_weinig_leesbare_metingen_is_smoke_gate_en_nooit_binnen_tolerantie() -> None:
    uit = volgmodus.beoordeel([meting(10.0)] * 10 + [meting(None)] * 30)
    assert uit["n"] == 10 and uit["onleesbaar"] == 30 and uit["gate"] == "smoke-gate (n = 10)" and not uit["binnen_tolerantie"]
    assert volgmodus.beoordeel([meting(None)])["n"] == 0


def test_wissels_tellen_ook_de_eerste_wissel_in_het_venster() -> None:
    reeks = [(1.0, False), (2.0, True), (3.0, False), (4.0, False), (5.0, True)]
    assert volgmodus.wissels(reeks, 1.5, 5.0) == 3  # False (net voor het venster) -> True -> False -> False -> True
    assert volgmodus.wissels(reeks, 3.0, 4.0) == 1  # alleen True -> False vóór de grens telt niet: de stand voor het venster is True
    assert volgmodus.wissels(reeks, 3.5, 4.5) == 0
    assert volgmodus.wissels([], 0.0, 9.0) == 0


def test_lus_wordt_herkend_aan_te_veel_wissels_of_commando_s() -> None:
    rustig = [{"actie": "pauze", "wissels": 1}, {"actie": "hervat", "wissels": 1}, {"actie": "seek", "wissels": 0},
              {"actie": "pauze", "wissels": 2}]
    assert volgmodus.beoordeel_lus(rustig)["geen_lus"]
    assert volgmodus.beoordeel_lus(rustig, {"Pause": 3, "Unpause": 1, "Seek": 4})["geen_lus"]  # 3 pauzes/hervattingen gevraagd, 4 ontvangen
    lus = [{"actie": "pauze", "wissels": 7}, {"actie": "hervat", "wissels": 1}]
    uit = volgmodus.beoordeel_lus(lus)
    assert not uit["geen_lus"] and uit["hoogste_per_actie"] == 7
    stuiterend = volgmodus.beoordeel_lus(rustig, {"Pause": 20, "Unpause": 20})  # wissels blijven laag, maar de tv kreeg een stroom commando's
    assert not stuiterend["geen_lus"] and stuiterend["pauze_hervat_commandos_tv"] == 40


def test_stoptijd_is_de_eerste_waarneming_zonder_volgen_na_het_afmelden() -> None:
    gezien = [(10.0, True), (11.0, True), (12.5, False), (13.0, False)]
    assert volgmodus.stoptijd(10.0, gezien) == 2.5
    assert volgmodus.stoptijd(10.0, [(10.0, True), (11.0, True)]) is None
    assert volgmodus.stoptijd(12.0, [(11.0, False)]) is None  # een waarneming van vóór het afmelden telt niet


SOCKET = "D org.jellyfin.sdk.api.okhttp.OkHttpSocketConnection: Receiving (raw) message "


def socketregel(t: float, bericht: str) -> str:
    return f"{t:.3f}  3211  4187 {SOCKET}{bericht}"


def test_tv_commando_leest_de_opdracht_uit_het_socketbericht() -> None:
    assert volgmodus.tv_commando(socketregel(1, '{"Data":{"Command":"Pause"},"MessageType":"Playstate"}')) == "Pause"
    assert volgmodus.tv_commando(socketregel(1, '{"Data":{"Command":"NextTrack"},"MessageType":"Playstate"}')) == "NextTrack"
    assert volgmodus.tv_commando(socketregel(1, '{"Data":{"PlayCommand":"PlayNow"},"MessageType":"Play"}')) == "Play"
    assert volgmodus.tv_commando(socketregel(1, '{"MessageType":"KeepAlive"}')) is None
    assert volgmodus.tv_commando(socketregel(1, '{"MessageType":"Sessions","Data":[]}')) is None
    assert volgmodus.tv_commando(SOCKET.replace("Receiving", "Sending") + '{"MessageType":"Playstate"}') is None


def test_logcat_telling_telt_per_opdracht_en_vanaf_een_tijdstip() -> None:
    regels = [socketregel(10, '{"Data":{"Command":"Pause"},"MessageType":"Playstate"}'),
              socketregel(11, '{"Data":{"Command":"Unpause"},"MessageType":"Playstate"}'),
              socketregel(20, '{"Data":{"Command":"Seek","SeekPositionTicks":1},"MessageType":"Playstate"}'),
              socketregel(21, '{"Data":{"Command":"Pause"},"MessageType":"Playstate"}'),
              socketregel(22, '{"MessageType":"KeepAlive"}')]
    assert volgmodus.logcat_telling(regels) == {"Pause": 2, "Unpause": 1, "Seek": 1}
    assert volgmodus.logcat_telling(regels, vanaf=20.5) == {"Pause": 1}
    assert volgmodus.logcat_telling([], vanaf=1.0) == {}


# --- nagebootste websessie -------------------------------------------------------------------------------------------------

class NepHttp:
    def __init__(self) -> None:
        self.verzoeken: list[tuple[str, str, Any]] = []

    def doe(self, methode: str, pad: str, query: Any = None, body: Any = None, **_: Any) -> Any:
        self.verzoeken.append((methode, pad, body))
        return {"GroupId": "g1"} if pad == "/SyncPlay/New" else None


class NepWs:
    def __init__(self) -> None:
        self.verstuurd: list[str] = []

    def stuur(self, tekst: str) -> None:
        self.verstuurd.append(tekst)

    def sluit(self) -> None:
        pass


def wachtrij(*items: str, positie: int = 0) -> dict[str, Any]:
    return {"MessageType": "SyncPlayGroupUpdate", "Data": {"Type": "PlayQueue", "Data": {
        "Playlist": [{"ItemId": i, "PlaylistItemId": f"pl-{i}"} for i in items], "PlayingItemIndex": 0, "StartPositionTicks": positie}}}


def commando(naam: str, ticks: int, wanneer: float) -> dict[str, Any]:
    return {"MessageType": "SyncPlayCommand", "Data": {"Command": naam, "PositionTicks": ticks, "When": volgmodus.iso(wanneer)}}


def test_websessie_volgt_wachtrij_en_commando_s_met_een_referentieklok() -> None:
    http = NepHttp()
    web = volgmodus.Webgroep("http://x", "u", "w", http=http, ws=NepWs())
    web.verwerk(wachtrij("A", "B"))
    assert ("POST", "/SyncPlay/Ready", ) == http.verzoeken[-1][:2] and http.verzoeken[-1][2]["PlaylistItemId"] == "pl-A"
    assert any(p == "/Sessions/Playing" for _, p, _ in http.verzoeken)
    assert web.referentie_ms() == 0  # nog niet gestart
    nu = time.time()
    web.verwerk(commando("Unpause", 0, nu - 2))
    assert web.referentie_ms(nu) == pytest.approx(2000, abs=1)
    web.verwerk(commando("Pause", 50_000_000, nu))
    assert web.referentie_ms(nu + 30) == pytest.approx(5000, abs=1)  # gepauzeerd: bevroren
    web.verwerk(commando("Seek", 600_000_000, nu))
    assert http.verzoeken[-1][1] == "/SyncPlay/Ready" and http.verzoeken[-1][2]["PositionTicks"] == 600_000_000
    web.verwerk(commando("Unpause", 600_000_000, nu))
    assert web.referentie_ms(nu + 5) == pytest.approx(60_000 + 5000, abs=1)


def test_websessie_stuurt_de_juiste_groepsverzoeken() -> None:
    http = NepHttp()
    web = volgmodus.Webgroep("http://x", "u", "w", http=http, ws=NepWs())
    assert web.maak_groep() == "g1"
    web.verwerk(wachtrij("A", "B"))
    http.verzoeken.clear()
    for stap in ({"actie": "pauze"}, {"actie": "hervat"}, {"actie": "seek", "naar_s": 90}, {"actie": "volgende"}):
        web.doe(stap)
    assert http.verzoeken == [("POST", "/SyncPlay/Pause", None), ("POST", "/SyncPlay/Unpause", None),
                              ("POST", "/SyncPlay/Seek", {"PositionTicks": 900_000_000}),
                              ("POST", "/SyncPlay/NextItem", {"PlaylistItemId": "pl-A"})]
    with pytest.raises(ValueError, match="onbekende actie"):
        web.doe({"actie": "stop"})


def test_websessie_antwoordt_op_keepalive() -> None:
    ws = NepWs()
    volgmodus.Webgroep("http://x", "u", "w", http=NepHttp(), ws=ws).verwerk({"MessageType": "ForceKeepAlive", "Data": 60})
    assert json.loads(ws.verstuurd[0]) == {"MessageType": "KeepAlive"}


def test_websocket_leest_tekstframes_van_verschillende_lengte() -> None:
    a, b = socket.socketpair()
    ws = volgmodus.Ws.__new__(volgmodus.Ws)
    ws.sok, ws.rest, ws.slot = a, b"", threading.Lock()
    a.settimeout(2)
    for tekst in ("kort", "x" * 300):
        data = tekst.encode()
        kop = bytes([0x81]) + (bytes([len(data)]) if len(data) < 126 else b"\x7e" + struct.pack(">H", len(data)))
        b.sendall(kop + data)
        assert ws.lees() == tekst
    b.sendall(bytes([0x88, 0]))  # sluitframe
    assert ws.lees() is None
    a.close()
    b.close()


# --- bewijsbestand ---------------------------------------------------------------------------------------------------------

def poging(ok: bool, n: int = 36) -> dict[str, Any]:
    laat = [{"nr": i, "actie": "seek", "moment": "laat", "verschil_ms": float(i * 10 - 100), "onzekerheid_ms": 60.0} for i in range(n)]
    return {"app": "stock", "geheugenlimiet_gib": 4, "ok": ok, "scenario": {"metingen": laat}, "beoordeling": volgmodus.beoordeel(laat),
            "last": {"loadavg_voor": [1.0, 1.0, 1.0], "geldig": True}, "geheugen": {"oom_kill": 0}}


def test_bewijsdocument_voldoet_aan_het_baselineschema_met_sim_getest_en_sim_mislukt(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    set_map = tmp_path / "set"
    set_map.mkdir()
    (set_map / "manifest.json").write_text(json.dumps({"set_sha256": "ab" * 32}), encoding="utf-8")
    monkeypatch.setattr(volgmodus, "framecode_set", lambda: set_map)
    args = argparse.Namespace(begin="2026-12-04T00:00:00Z")
    apps = [{"sleutel": "stock"}]
    for ok, validatie in ((True, "Sim-getest"), (False, "Sim-mislukt")):
        document = volgmodus.maak_document([poging(ok)], args, "cd" * 32, apps)
        assert bewijs.controleer(document) == []
        assert document["metingen"][0]["validatie"] == validatie
        assert document["metingen"][0]["n"] == 36
        assert "Swiftfin NIET GEVALIDEERD (Mac/Xcode)" in document["niet_gevalideerd"]
        bewijs.schrijf(tmp_path / f"{validatie}.json", document)


def test_logcat_telling_leest_ook_een_epochtijd_met_voorloopspaties() -> None:
    regel = "         25.500  3220  4157 D tag: Receiving (raw) message " + '{"Data":{"Command":"Pause"},"MessageType":"Playstate"}'
    assert volgmodus.logcat_telling([regel], vanaf=30.0) == {}
    assert volgmodus.logcat_telling([regel], vanaf=20.0) == {"Pause": 1}
