from __future__ import annotations

import argparse
import json

import pytest

from b03h import segmenten
from b03h import segmentleren as sl
from b03h.corpus.generator import BEVROREN
from b03h.segmentmeting import TICKS, Vak

LABELS = [("inhoud", 0, 10), ("intro", 10, 20), ("inhoud", 20, 30), ("aftiteling", 30, 40), ("post_credit", 40, 45)]


def item(fam: str, seizoen: int, ep: int) -> dict:
    return {"bestand": f"series/B03 Testset {fam}/Season {seizoen:02d}/E{ep:02d}.mkv", "familie": fam, "seizoen": seizoen,
            "aflevering": ep, "duur_s": 45, "segmenten": [{"label": s, "start": a, "eind": b} for s, a, b in LABELS]}


def test_varianten_vraagt_minstens_vijf_van_vier_afleveringen():
    items = [item(f, 1, e) for f in "ABCDE" for e in range(1, 5)]
    assert len(sl.varianten(items + [item("F", 1, e) for e in range(1, 4)])) == 5  # F heeft er maar 3
    film = {"bestand": "films/Meetfilm/Meetfilm.mkv", "familie": None, "duur_s": 45, "segmenten": []}
    assert len(sl.varianten(items + [film])) == 5  # een film (zonder seizoen) is geen variant
    with pytest.raises(ValueError, match="te weinig varianten"):
        sl.varianten(items[:-1])


def test_grensfout_zonder_kandidaat_is_de_labelduur_en_anders_de_beste_iou():
    label = Vak("intro", 10 * TICKS, 20 * TICKS)
    assert sl.grensfouten(label, []) == (10 * TICKS, 10 * TICKS)
    assert sl.grensfouten(label, [Vak("outro", 10 * TICKS, 20 * TICKS)]) == (10 * TICKS, 10 * TICKS)
    vakken = [Vak("intro", 5 * TICKS, 12 * TICKS), Vak("intro", 11 * TICKS, 19 * TICKS)]
    assert sl.grensfouten(label, vakken) == (TICKS, TICKS)


def test_poort_niet_van_toepassing_voldoet_en_schending():
    s = TICKS
    assert sl.poort([s // 2] * 4, [0] * 4, 0)["oordeel"] == "niet van toepassing"
    goed = sl.poort([10 * s] * 4, [4 * s] * 4, 0)
    assert (goed["oordeel"], round(goed["daling"], 2)) == ("voldoet", 0.6)
    assert sl.poort([10 * s] * 4, [6 * s] * 4, 0)["oordeel"] == "niet gehaald"
    assert sl.poort([10 * s] * 4, [0] * 4, 1)["oordeel"] == "niet gehaald"
    assert sl.poort([10 * s] * 4, [0] * 4, 0, onterecht=1)["oordeel"] == "niet gehaald"  # intro op een aflevering zonder intro
    with pytest.raises(ValueError, match="lege"):
        sl.poort([], [], 0)


def test_schending_alleen_bij_overlap_met_een_beschermde_scene():
    i = item("A", 1, 1)
    assert sl.schendingen(i, [Vak("outro", 30 * TICKS, 40 * TICKS)]) == 0
    assert sl.schendingen(i, [Vak("outro", 30 * TICKS, 41 * TICKS)]) == 1


class NepJellyfin:
    """Kandidaatsets en correcties zoals de plugin ze geeft; doorgeven verschuift de referentiegrens naar de andere leden."""

    def __init__(self, items: list[dict], verschuif_s: int = 0, publiceer: bool = False):
        self.a = self
        self.paden = {f"id-{n}": i for n, i in enumerate(items)}
        self.segmenten = {k: [] for k in self.paden}
        self.verschuif = verschuif_s
        self.publiceer = publiceer
        self.correcties: list[dict] = []

    def items(self):
        return [{"Id": k, "Path": "/media/f6/" + i["bestand"]} for k, i in self.paden.items()]

    def ruw(self, methode, pad, query=None, body=None, headers=None):
        item_id = pad.split("/")[4]
        return 200, json.dumps({"analysis_state": "ok", "segments": self.segmenten[item_id]}).encode(), {"ETag": '"e"'}

    def doe(self, methode, pad, query=None, body=None, verwacht=(200, 204), headers=None):
        if pad.startswith("/MediaSegments/"):
            return {"Items": [{"Type": "Intro", "StartTicks": 1, "EndTicks": 2}] if self.publiceer and self.correcties else []}
        assert headers["If-Match"] == '"e"' and body["scope"] == "variant" and body["op"] == "add"
        bron = self.paden[pad.split("/")[4]]
        self.correcties.append(body)
        for k, i in self.paden.items():
            if (i["familie"], i["seizoen"]) == (bron["familie"], bron["seizoen"]) and i is not bron:
                self.segmenten[k].append({"id": "p", "type": "intro", "source": "propagated", "status": "review",
                                          "start_ticks": round((body["start_s"] + self.verschuif) * TICKS),
                                          "end_ticks": round((body["end_s"] + self.verschuif) * TICKS)})
        return {"propagation": {"mode": "propose", "proposed": 3, "applied": 0}}


def test_aflevering_zonder_intro_telt_niet_als_grens_maar_wel_als_onterecht_doorgegeven():
    items = [item(f, 1, e) for f in "ABCDE" for e in range(1, 5)]
    zonder = [{**s, "label": "inhoud"} if s["label"] == "intro" else s for s in items[0]["segmenten"]]
    items[0] = {**items[0], "segmenten": zonder}  # A E01 zonder intro
    uit = sl.meet(NepJellyfin(items), items)
    assert (uit["holdout_afleveringen"], uit["holdout_zonder_intro"], uit["onterecht_doorgegeven"]) == (14, 1, 1)
    assert uit["poort"]["oordeel"] == "niet gehaald"
    assert uit["per_variant"]["A-S01"]["referentie"].endswith("E02.mkv")


def test_meet_daalt_naar_nul_bij_exacte_doorgifte_en_vindt_de_schending():
    items = [item(f, 1, e) for f in "ABCDE" for e in range(1, 5)]
    uit = sl.meet(NepJellyfin(items), items)
    assert (uit["varianten"], uit["holdout_afleveringen"], uit["grenzen"]) == (5, 15, 30)
    assert uit["poort"] | {"daling": round(uit["poort"]["daling"], 3)} == {
        "p95_voor_s": 10.0, "p95_na_s": 0.0, "daling": 1.0, "drempel_daling": 0.5, "postcredit_schendingen": 0, "onterecht_doorgegeven": 0,
        "oordeel": "voldoet"}
    assert uit["gepubliceerd_ongewijzigd"]
    fout = sl.meet(NepJellyfin(items, verschuif_s=25), items)  # 35-45 s: raakt post_credit, mist het label
    assert (fout["poort"]["oordeel"], fout["poort"]["postcredit_schendingen"], fout["poort"]["p95_na_s"]) == ("niet gehaald", 15, 10.0)
    assert not sl.meet(NepJellyfin(items, publiceer=True), items)["gepubliceerd_ongewijzigd"]


def test_ongeziene_set_eist_het_bevroren_recept_met_een_andere_seed(tmp_path):
    vast = json.loads((BEVROREN / "f6-segmenten.v2.vol.manifest.json").read_text())
    for wijziging in ({}, {"seed": vast["seed"] + 1, "schaal": "klein"}):
        (tmp_path / "manifest.json").write_text(json.dumps({**vast, **wijziging}))
        with pytest.raises(ValueError, match="geen ongeziene set"):
            segmenten.ongeziene_set(tmp_path)
    (tmp_path / "manifest.json").write_text(json.dumps({**vast, "seed": vast["seed"] + 1}))
    with pytest.raises(ValueError, match="ongeldig"):  # de bestanden van het manifest ontbreken
        segmenten.ongeziene_set(tmp_path)
    with pytest.raises(ValueError, match="kies"):
        segmenten.leren(argparse.Namespace(set=tmp_path, manifest_sha256=None, ongezien=False))
