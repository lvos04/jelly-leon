# ruff: noqa: E501
"""Tests voor de pluginpagina "Intro's en aftiteling" (S-G4-16, B03-076 serverdeel) in Node.

Dezelfde nep-ApiClient en nep-DOM als `test_quality_pagina.py`, met de acht tabbladen van deze pagina. De echte browsers
(Chromium, Firefox, WebKit; Modern en Legacy) tegen een echte server staan in `tools/jelly-leon/e2e/segmentenpagina_proef.py`.
Zonder Node worden ze overgeslagen.
"""

from __future__ import annotations

import json
import re
import subprocess
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent))
from test_quality_pagina import NEP as NEP_QUALITY  # noqa: E402
from test_quality_pagina import NODE, REPO

PAGINA = REPO / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Configuration/segmentsPage.html"
pytestmark = pytest.mark.skipif(NODE is None, reason="Node niet beschikbaar op deze machine")

TABS = ["overzicht", "beoordelen", "families", "publicatie", "kwaliteit", "wezen", "taken", "export"]
NEP = (NEP_QUALITY.replace("JellyLeonQualityPage", "JellyLeonSegmentsPage").replace("jlq", "jls")
       .replace("['overzicht', 'bevindingen', 'wachtrij', 'onderdrukkingen', 'instellingen', 'over']", json.dumps(TABS))
       .replace("t.attrs['data-tab'] = n; return t;",
                "t.attrs['data-tab'] = n; if (!['beoordelen', 'families'].includes(n)) { t.attrs['data-beheer'] = '1'; } return t;")
       .replace("style: {}, disabled: false,", "style: {}, value: '', disabled: false,")
       .replace("e.appendChild = (k) => { e.kinderen.push(k); return k; };",
                "e.appendChild = (k) => { e.kinderen.push(k); if (k.soort === 'option' && e.soort === 'select' && e.value === '') { e.value = k.value; } return k; };")
       .replace("uit.tekst = vast['#jlsInhoud'].textContent;", "uit.tekst = vast['#jlsInhoud'].textContent; uit.stijlen = tabs.map((t) => t.style.display || '');"))
assert "jlsTabs" not in NEP_QUALITY and NEP != NEP_QUALITY


def script() -> str:
    blokken = re.findall(r"<script[^>]*>(.*?)</script>", PAGINA.read_text(encoding="utf-8"), flags=re.S)
    assert len(blokken) == 1
    return blokken[0]


def draai(routes: dict, kliks: list | None = None, rust: int = 0) -> dict:
    uitkomst = subprocess.run([NODE, "-e", NEP], input=json.dumps({"script": script(), "routes": routes, "kliks": kliks or [], "rust": rust}),
                              capture_output=True, text=True, check=False, timeout=60)
    assert uitkomst.returncode == 0, uitkomst.stderr
    return json.loads(uitkomst.stdout.strip().splitlines()[-1])


def sleutels(uit):
    return [v["sleutel"] for v in uit["verzoeken"]]


ITEM = "11111111-2222-3333-4444-555555555555"
SERIE = "99999999-2222-3333-4444-555555555555"
FAM = "a" * 32
BIB = "bbbbbbbb-2222-3333-4444-555555555555"
EXPORT = "cccccccc-2222-3333-4444-555555555555"
MODULES = {"status": 200, "json": {"items": [{"slug": "segments", "enabled": True}]}}
STATUS = {"health": "healthy", "reason": "ok", "mount": {"read_only": True}, "libraries": [{"id": BIB, "publication": "shadow", "mount": "read_only"}],
          "orphans": {"count": 2, "by_reason": {"missing_item": 2}, "frozen": False, "frozen_since": None}, "budget": {}, "pause_reason": None,
          "backlog": {"items": 40, "estimate_days": 3, "soort": "schatting"}, "mediaguard": {"state": "unknown"}}
REVIEW = {"status": 200, "json": {"items": [{"item_id": ITEM, "series_id": SERIE, "season": 1, "episode": 2, "reason": "low_confidence",
                                             "summary": "twijfel", "created_at": "2026-12-01T10:00:00Z"}], "next_cursor": None}}
KANDIDAAT = {"status": 200, "etag": "\"k\"", "json": {"item_id": ITEM, "duration_s": 1400, "etag": "\"k\"", "protected": [{"start_ticks": 13000000000, "end_ticks": 13500000000}],
                                                      "segments": [{"id": "s" * 32, "type": "intro", "start_s": 60.0, "end_s": 120.0, "status": "review"}]}}
ROUTES = {
    "GET media/v1/modules": MODULES,
    "GET media/v1/segments/status": {"status": 200, "json": STATUS},
    "GET media/v1/segments/review?limit=25&cursor=0": REVIEW,
    "GET media/v1/segments/review?limit=200": REVIEW,
    f"GET media/v1/segments/{ITEM}?view=candidate": KANDIDAAT,
    f"GET media/v1/segments/families?series_id={SERIE}": {"status": 200, "json": {"families": [{"family_id": FAM, "series_id": SERIE, "role": "intro", "label": None, "effective": None,
                                                                                         "members": [{"item_id": ITEM, "start_ticks": 1, "end_ticks": 2}], "etag": "\"f\""}]}},
    f"PUT media/v1/segments/families/{FAM}": {"status": 200, "json": {}},
    "GET media/v1/segments/quality": {"status": 200, "json": {"by_type": {"intro": {"published": 1, "confirmed": 2, "corrected": 0, "rejected": 0, "reports": 0, "median_abs_correction_s": None}},
                                                                 "reports_unassigned": 0, "postcredit_guards_applied": 3}},
    "GET media/v1/segments/orphans": {"status": 200, "json": {"count": 2, "by_reason": {"missing_item": 2}, "frozen": False, "frozen_since": None}},
    "GET media/v1/segments/settings": {"status": 200, "json": {"outro_eof_guard_seconds": 1.0}},
    "PUT media/v1/segments/settings": {"status": 200, "json": {"outro_eof_guard_seconds": 0.0}},
    "PUT media/v1/segments/publication": {"status": 200, "json": {"mode": "published", "qc": {"required": 3, "confirmed": 3}, "would_create": 4, "would_delete": 1, "preview_hash": "h" * 64}},
    "POST media/v1/segments/orphans/cleanup": {"status": 200, "json": {"would_delete": 2, "preview_hash": "g" * 64}},
    "GET media/v1/segments/export": {"status": 200, "json": {"schema_version": 1, "export_id": EXPORT, "items": []}},
}
EDITOR = {**ROUTES, "GET media/v1/modules": {"status": 403, "json": {}}}


def test_beheerder_ziet_alle_tabbladen_en_het_overzicht_met_schatting():
    uit = draai(ROUTES)
    assert uit["na_laden"]["toestand"] == "klaar" and set(uit["stijlen"]) == {""}
    assert "(schatting)" in uit["tekst"] and "ongeveer 3 dagen" in uit["tekst"] and "shadow" not in uit["tekst"]
    assert sleutels(uit) == ["GET media/v1/modules", "GET media/v1/segments/status"]


def test_achterstand_onbekend_blijft_een_schatting():
    onbekend = {**STATUS, "backlog": {"items": None, "estimate_days": None, "soort": "schatting"}}
    uit = draai({**ROUTES, "GET media/v1/segments/status": {"status": 200, "json": onbekend}})
    assert "Achterstand (schatting)" in uit["tekst"] and "onbekend" in uit["tekst"]


def test_editor_ziet_alleen_beoordelen_en_families():
    uit = draai(EDITOR)
    assert [naam for naam, stijl in zip(TABS, uit["stijlen"], strict=True) if stijl == "none"] == ["overzicht", "publicatie", "kwaliteit", "wezen", "taken", "export"]
    assert uit["na_laden"]["toestand"] == "klaar" and uit["selected"][1] == "true" and "Seizoen 1, aflevering 2" in uit["tekst"]
    uit = draai(EDITOR, [{"tab": "families"}])
    assert sleutels(uit)[-1].startswith("GET media/v1/segments/families?series_id=") and uit["na_klik"]["toestand"] == "klaar"
    # een beheerstab die toch wordt aangeklikt valt terug op Beoordelen: geen verzoek naar beheerroutes
    uit = draai(EDITOR, [{"tab": "wezen"}, {"tab": "publicatie"}])
    assert not [s for s in sleutels(uit) if "orphans" in s or "publication" in s or "status" in s]


def test_geen_rechten_leeg_fout_en_onbekend():
    geen = draai({**EDITOR, "GET media/v1/segments/review?limit=25&cursor=0": {"status": 403, "json": {}}})
    assert geen["na_laden"]["toestand"] == "geen-rechten"
    leeg = draai({**EDITOR, "GET media/v1/segments/review?limit=25&cursor=0": {"status": 200, "json": {"items": [], "next_cursor": None}}})
    assert leeg["na_laden"]["toestand"] == "leeg"
    fout = draai({**ROUTES, "GET media/v1/segments/status": {"status": 500, "json": {"message": "C:/geheim.mkv"}}})
    assert fout["na_laden"]["toestand"] == "fout" and "geheim" not in fout["na_laden"]["tekst"]
    onbekend = {**STATUS, "health": "unknown", "reason": "mediaguard_unknown"}
    assert draai({**ROUTES, "GET media/v1/segments/status": {"status": 200, "json": onbekend}})["na_laden"]["toestand"] == "onbekend"


def test_module_uit_meldt_dit_en_doet_geen_verzoek_naar_de_routes():
    uit = draai({**ROUTES, "GET media/v1/modules": {"status": 200, "json": {"items": [{"slug": "segments", "enabled": False}]}}})
    assert uit["na_laden"]["toestand"] == "module-uit" and "als stock" in uit["na_laden"]["tekst"]
    assert sleutels(uit) == ["GET media/v1/modules"]
    # editor: de routes geven 404 als de module uit staat
    uit = draai({**EDITOR, "GET media/v1/segments/review?limit=25&cursor=0": {"status": 404, "json": {}}})
    assert uit["na_laden"]["toestand"] == "module-uit" and sleutels(uit).count("GET media/v1/segments/review?limit=25&cursor=0") == 1


def test_tijdlijn_toont_segmenten_beschermde_scene_en_geen_miniatuur():
    uit = draai(EDITOR, [{"tekst": "Tijdlijn"}])
    assert any(a.get("data-tijdlijn") == ITEM for a in uit["attrs"]) and "intro 60 tot 120 s" in uit["tekst"]
    assert any(a.get("data-miniatuur") == "geen" for a in uit["attrs"])
    uit = draai(EDITOR, [{"tekst": "Tijdlijn"}, {"tekst": "Bevestig"}])
    post = [v for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]
    assert post[0]["body"] == {"op": "confirm", "segment_id": "s" * 32} and post[0]["koppen"]["If-Match"] == "\"k\""


def test_publiceren_is_eerst_proefrun_en_bevestigt_met_preview_hash():
    uit = draai(ROUTES, [{"tab": "publicatie"}, {"tekst": "Bevestig publicatie"}])
    assert not [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")]  # zonder proefrun geen verzoek
    uit = draai(ROUTES, [{"tab": "publicatie"}, {"tekst": "Proefrun"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")]
    assert len(put) == 1 and put[0]["body"]["dry_run"] is True and "preview_hash" not in put[0]["body"]
    assert "4 segmenten zouden worden aangemaakt" in uit["tekst"] and "3 van 3" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "publicatie"}, {"tekst": "Proefrun"}, {"tekst": "Bevestig publicatie"}])
    put = [v["body"] for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")]
    assert [b["dry_run"] for b in put] == [True, False] and put[1]["preview_hash"] == "h" * 64 and len(put[1]["library_id"]) == 36


def test_publiceren_zonder_steekproef_toont_de_vaste_melding():
    r = {**ROUTES, "PUT media/v1/segments/publication": {"status": 409, "json": {"code": "conflict", "details": {"reason": "qc_sample_incomplete"}}}}
    uit = draai(r, [{"tab": "publicatie"}, {"tekst": "Proefrun"}])
    assert "afgeronde steekproef" in uit["na_klik"]["melding"]


def test_wezen_opruimen_is_eerst_proefrun_en_meldt_export_required():
    uit = draai(ROUTES, [{"tab": "wezen"}, {"tekst": "Bevestig opruimen"}])
    assert not [v for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]
    uit = draai(ROUTES, [{"tab": "wezen"}, {"tekst": "Proefrun opruimen", "waarde": EXPORT}, {"tekst": "Bevestig opruimen"}])
    post = [v["body"] for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]
    assert [b["dry_run"] for b in post] == [True, False] and post[1]["preview_hash"] == "g" * 64 and post[0]["export_id"] == EXPORT
    r = {**ROUTES, "POST media/v1/segments/orphans/cleanup": {"status": 409, "json": {"code": "conflict", "details": {"reason": "export_required"}}}}
    uit = draai(r, [{"tab": "wezen"}, {"tekst": "Proefrun opruimen", "waarde": EXPORT}])
    assert "export" in uit["na_klik"]["melding"] and "24 uur" in uit["na_klik"]["melding"]


def test_outro_eof_guard_is_zichtbaar_en_instelbaar_van_0_tot_5():
    uit = draai(ROUTES, [{"tab": "taken"}])
    assert "OutroEofGuardSeconds" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "taken"}, {"tekst": "Opslaan", "waarde": "0"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"] == "PUT media/v1/segments/settings"]
    assert len(put) == 1 and put[0]["body"] == {"outro_eof_guard_seconds": 0}
    uit = draai(ROUTES, [{"tab": "taken"}, {"tekst": "Opslaan", "waarde": "7"}])
    assert not [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")] and "0 tot 5" in uit["na_klik"]["melding"]


def test_kwaliteit_families_en_export_laden():
    assert "Beschermde scènes" in draai(ROUTES, [{"tab": "kwaliteit"}])["tekst"]
    uit = draai(ROUTES, [{"tab": "families"}, {"tekst": "intro"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")]
    assert put[0]["body"] == {"label": "intro"} and put[0]["koppen"]["If-Match"] == "\"f\""
    assert EXPORT in draai(ROUTES, [{"tab": "export"}, {"tekst": "Maak export"}])["tekst"]


def test_er_is_geen_verzoeklus_en_alleen_eigen_routes():
    assert re.search(r"setInterval|setTimeout", script()) is None
    uit = draai(ROUTES, [{"tab": t} for t in ("beoordelen", "families", "kwaliteit", "wezen", "taken")])
    assert all(re.match(r"^(GET|PUT|POST) media/v1/(modules|segments/[a-z0-9/=?&_-]+)$", s) for s in sleutels(uit))
