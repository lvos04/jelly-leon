"""Tests voor de pluginpagina "Mediakwaliteit" (S-G3-16, B03-057 serverdeel) in Node.

De pagina draait in de browser van de beheerder. Deze tests voeren de echte paginacode uit met een nep-ApiClient en een kleine
nep-DOM: de zes tabbladen, elke toestand (laden, leeg, fout, geen rechten, module uit, MediaGuard onbekend, steekproef-label),
het fail-closed gedrag van vraag() en het gedrag bij 403/404/412. De echte browsers (Chromium, Firefox, WebKit; Modern en Legacy;
360 en 1440 px) tegen een echte server staan in tools/jelly-leon/e2e/qualitypagina_proef.py. Zonder Node worden ze overgeslagen.
"""

from __future__ import annotations

import json
import re
import shutil
import subprocess
from pathlib import Path

import pytest

REPO = Path(__file__).resolve().parents[3]
PAGINA = REPO / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Configuration/qualityPage.html"
NODE = shutil.which("node")

pytestmark = pytest.mark.skipif(NODE is None, reason="Node niet beschikbaar op deze machine")

NEP = r"""
const vm = require('vm');
const invoer = JSON.parse(require('fs').readFileSync(0, 'utf8'));
const verzoeken = [];
const antwoorden = invoer.routes;
const ApiClient = {
  getUrl(pad) { return 'http://server/' + pad; },
  fetch(o) {
    const sleutel = o.type + ' ' + o.url.replace('http://server/', '');
    if (!o._na) { verzoeken.push({ sleutel, body: o.data ? JSON.parse(o.data) : null, koppen: o.headers }); }
    const a = antwoorden[sleutel] || { status: 599, json: { message: 'onverwacht verzoek' } };
    if (a.vertraag && !o._na) { return new Promise((r) => setTimeout(r, a.vertraag)).then(() => ApiClient.fetch({ ...o, _na: 1 })); }
    if (a.status === 0) { return Promise.reject(new TypeError('netwerk')); }
    if (a.status >= 400) { return Promise.reject({ status: a.status, json: () => Promise.resolve(a.json) }); }
    return Promise.resolve({ status: a.status, headers: { get: (n) => (n === 'ETag' ? (a.etag || null) : null) },
      text: () => Promise.resolve(a.tekst !== undefined ? a.tekst : JSON.stringify(a.json)) });
  },
};
function element(soort) {
  const e = { soort, kinderen: [], attrs: {}, handlers: {}, style: {}, disabled: false, _tekst: '' };
  Object.defineProperty(e, 'textContent', {
    get() { return e._tekst + e.kinderen.map((k) => k.textContent).join(''); },
    set(v) { e._tekst = String(v); e.kinderen = []; },
  });
  e.addEventListener = (t, fn) => { e.handlers[t] = fn; };
  e.appendChild = (k) => { e.kinderen.push(k); return k; };
  e.setAttribute = (n, v) => { e.attrs[n] = v; };
  e.getAttribute = (n) => e.attrs[n];
  return e;
}
const vast = {};
for (const id of ['#JellyLeonQualityPage', '#jlqStatus', '#jlqMelding', '#jlqVerversen', '#jlqInhoud']) { vast[id] = element('vast'); }
const tabs = ['overzicht', 'bevindingen', 'wachtrij', 'onderdrukkingen', 'instellingen', 'over'].map((n) => { const t = element('button'); t.attrs['data-tab'] = n; return t; });
vast['#JellyLeonQualityPage'].querySelector = (sel) => vast[sel];
vast['#JellyLeonQualityPage'].querySelectorAll = () => tabs;
const document = { querySelector: (sel) => vast[sel], createElement: (s) => element(s) };
const window = { crypto: globalThis.crypto };
const context = vm.createContext({ ApiClient, document, window, Promise, JSON, Uint8Array, Array, Error, Math, String, Number, Object, TypeError });
const wacht = async () => { for (let i = 0; i < 30; i++) { await new Promise((r) => setImmediate(r)); } };
function alle(e, uit = []) { uit.push(e); e.kinderen.forEach((k) => alle(k, uit)); return uit; }
const status = () => ({ toestand: vast['#jlqStatus'].attrs['data-toestand'], tekst: vast['#jlqStatus'].textContent, melding: vast['#jlqMelding'].textContent });
(async () => {
  vm.runInContext(invoer.script, context);
  vast['#JellyLeonQualityPage'].handlers.pageshow();
  await wacht();
  const uit = { na_laden: status() };
  for (const klik of invoer.kliks || []) {
    if (klik.tab) { tabs.find((t) => t.attrs['data-tab'] === klik.tab).handlers.click(); }
    else {
      const knop = alle(vast['#jlqInhoud']).filter((k) => k.soort === 'button' && k.textContent.startsWith(klik.tekst))[klik.nummer || 0];
      if (klik.waarde !== undefined) { alle(vast['#jlqInhoud']).find((k) => k.soort === 'input').value = klik.waarde; }
      knop.handlers.click();
    }
    await wacht();
    uit.na_klik = status();
  }
  await new Promise((r) => setTimeout(r, invoer.rust || 0));
  uit.tekst = vast['#jlqInhoud'].textContent;
  uit.blokken = alle(vast['#jlqInhoud']).filter((k) => k.attrs['data-blok']).map((k) => k.attrs['data-blok']);
  uit.attrs = alle(vast['#jlqInhoud']).map((k) => k.attrs);
  uit.selected = tabs.map((t) => t.attrs['aria-selected']);
  uit.verzoeken = verzoeken;
  uit.status = status();
  console.log(JSON.stringify(uit));
})();
"""


def script() -> str:
    blokken = re.findall(r"<script[^>]*>(.*?)</script>", PAGINA.read_text(encoding="utf-8"), flags=re.S)
    assert len(blokken) == 1, "de pagina hoort precies één inline script te hebben"
    return blokken[0]


def draai(routes: dict, kliks: list | None = None, rust: int = 0) -> dict:
    uitkomst = subprocess.run(
        [NODE, "-e", NEP], input=json.dumps({"script": script(), "routes": routes, "kliks": kliks or [], "rust": rust}),
        capture_output=True, text=True, check=False, timeout=60,
    )
    assert uitkomst.returncode == 0, uitkomst.stderr
    return json.loads(uitkomst.stdout.strip().splitlines()[-1])


FID = "aaaaaaaa-1111-2222-3333-444444444444"
REGEL = "bbbbbbbb-1111-2222-3333-444444444444"
MODULES_AAN = {"status": 200, "json": {"items": [{"slug": "quality", "naam": "Quality", "enabled": True}]}}
MODULES_UIT = {"status": 200, "json": {"items": [{"slug": "quality", "naam": "Quality", "enabled": False}]}}
STATUS = {"module": "quality", "state": "healthy", "reason_code": None, "media_mount": {"read_only": True, "checked_at": "2026-12-03T10:00:00Z"},
          "warnings": {"jellyfin_writes_to_media": []}, "bewaar_dagen": 90, "bevindingen": 2, "onderdrukt": 1,
          "per_code": {"decode_error": 1, "silent_track": 1}, "scans": 4, "laatste_scan": "2026-12-03T09:00:00Z", "observed_at": "2026-12-03T10:00:00Z"}


def planner(mg="onbekend", wachtend=3):
    return {"status": 200, "json": {"zwaar_toegestaan": False, "reden": "mediaguard_onbekend", "werker": "gepauzeerd", "werker_reden": "mediaguard_onbekend",
                                   "mediaguard": mg, "wachtrij": {"wachtend": wachtend, "lopend": None},
                                   "achterstand": [{"module": "quality", "wachtend": wachtend, "seconden": 600, "soort": "schatting"}]}}


def bevinding(niveau="1.5"):
    return {"finding_id": FID, "item_id": "x", "type": "decode_error", "category": "video", "severity": "middel", "status": "open", "coverage_level": niveau,
            "ranges": [{"start_s": 10.2, "end_s": 20.7, "localized": True}], "measurements": {"fouten": 3, "pad": "geheim.mkv"}, "log_source": None,
            "reason_code": "x", "detector": {"name": "d", "version": "1"}, "verification": {"reproduced": True, "runs": 2, "last_run_at": "2026-12-03T09:00:00Z"},
            "file": {"fingerprint": None}, "created_at": "2026-12-03T09:00:00Z", "updated_at": "2026-12-03T09:00:00Z", "etag": "e", "evidence_id": None,
            "severity_original": None, "suppressed": False}


ROUTES = {
    "GET media/v1/modules": MODULES_AAN,
    "GET media/v1/quality/status": {"status": 200, "json": STATUS},
    "GET media/v1/planner": planner(),
    "GET media/v1/quality/findings?limit=25&cursor=0": {"status": 200, "json": {"items": [bevinding()], "next_cursor": None}},
    f"GET media/v1/quality/findings/{FID}": {"status": 200, "json": bevinding()},
    "GET media/v1/quality/suppressions": {"status": 200, "json": {"items": [{"suppression_id": REGEL, "scope": {"kind": "serie", "id": "x"}, "detector": "silent_track", "params": {}, "created_at": "2026-12-03T08:00:00Z"}]}},
    "GET media/v1/quality/detectors": {"status": 200, "json": {"items": [{"detector": "silent_track", "confirmed": 1, "dismissed": 3, "precision": 0.25, "lowered": True}]}},
    f"DELETE media/v1/quality/suppressions/{REGEL}": {"status": 204, "tekst": ""},
    "GET media/v1/quality/config": {"status": 200, "json": {"bewaar_dagen": 90}, "etag": "\"abc\""},
    "PUT media/v1/quality/config": {"status": 200, "json": {"bewaar_dagen": 30}, "etag": "\"def\""},
}


def sleutels(uit):
    return [v["sleutel"] for v in uit["verzoeken"]]


def test_overzicht_toont_toestand_aantallen_en_mediaguard_onbekend():
    uit = draai(ROUTES)
    assert uit["na_laden"]["toestand"] == "klaar" and uit["blokken"] == ["status", "per-code"]
    assert "in orde" in uit["tekst"] and "90 dagen" in uit["tekst"] and "decode_error" in uit["tekst"]
    assert any(a.get("data-mediaguard") == "onbekend" for a in uit["attrs"]) and "MediaGuard: onbekend" in uit["tekst"]
    assert "geen teken dat de bestanden in orde zijn" in uit["tekst"]


def test_mediaguard_ok_en_planner_uit_halen_geven_de_juiste_stand():
    assert any(a.get("data-mediaguard") == "ok" for a in draai({**ROUTES, "GET media/v1/planner": planner("ok")})["attrs"])
    uit = draai({**ROUTES, "GET media/v1/planner": {"status": 500, "json": {}}})
    assert uit["na_laden"]["toestand"] == "klaar" and any(a.get("data-mediaguard") == "onbekend" for a in uit["attrs"])


def test_bevindingen_met_steekproef_label_en_details():
    uit = draai(ROUTES, [{"tab": "bevindingen"}, {"tekst": "Details"}])
    assert uit["selected"][1] == "true" and uit["selected"][0] == "false"
    assert "steekproef, geen volledige controle" in uit["tekst"] and "volledig" not in uit["tekst"].replace("geen volledige", "")
    assert any(a.get("data-dekking") == "1.5" for a in uit["attrs"])
    assert "10 tot 21 s" in uit["tekst"] and "Meting fouten" in uit["tekst"]
    assert "geheim.mkv" not in uit["tekst"]  # tekstwaarden uit de metingen worden nooit getoond


def test_bevindingen_leeg_en_fout():
    leeg = {**ROUTES, "GET media/v1/quality/findings?limit=25&cursor=0": {"status": 200, "json": {"items": [], "next_cursor": None}}}
    assert draai(leeg, [{"tab": "bevindingen"}])["na_klik"]["toestand"] == "leeg"
    kapot = {**ROUTES, "GET media/v1/quality/findings?limit=25&cursor=0": {"status": 500, "json": {"message": "C:/geheim/pad.mkv"}}}
    uit = draai(kapot, [{"tab": "bevindingen"}])
    assert uit["na_klik"]["toestand"] == "fout" and "geheim" not in uit["na_klik"]["tekst"] and "(500)" in uit["na_klik"]["tekst"]


def test_wachtrij_toont_planner():
    uit = draai(ROUTES, [{"tab": "wachtrij"}])
    assert uit["na_klik"]["toestand"] == "klaar" and "3 wachtend" in uit["na_klik"]["tekst"] and "10 min" in uit["tekst"]
    assert draai({**ROUTES, "GET media/v1/planner": planner(wachtend=0)}, [{"tab": "wachtrij"}])["na_klik"]["toestand"] == "leeg"


def test_onderdrukkingen_lijst_detectoren_en_terugdraaien():
    uit = draai(ROUTES, [{"tab": "onderdrukkingen"}])
    assert "silent_track voor serie" in uit["tekst"] and "25%" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "onderdrukkingen"}, {"tekst": "Terugdraaien"}])
    dels = [v for v in uit["verzoeken"] if v["sleutel"].startswith("DELETE")]
    assert [d["sleutel"] for d in dels] == [f"DELETE media/v1/quality/suppressions/{REGEL}"] and len(dels[0]["koppen"]["Idempotency-Key"]) == 36


def test_instellingen_opslaan_stuurt_if_match_en_valideert():
    uit = draai(ROUTES, [{"tab": "instellingen"}, {"tekst": "Opslaan", "waarde": "30"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT")]
    assert len(put) == 1 and put[0]["body"] == {"bewaar_dagen": 30} and put[0]["koppen"]["If-Match"] == "\"abc\""
    ongeldig = draai(ROUTES, [{"tab": "instellingen"}, {"tekst": "Opslaan", "waarde": "0"}])
    assert not [v for v in ongeldig["verzoeken"] if v["sleutel"].startswith("PUT")] and "1 tot 365" in ongeldig["na_klik"]["melding"]


def test_instellingen_412_haalt_opnieuw_op():
    uit = draai({**ROUTES, "PUT media/v1/quality/config": {"status": 412, "json": {}}}, [{"tab": "instellingen"}, {"tekst": "Opslaan", "waarde": "30"}])
    assert "intussen gewijzigd" in uit["na_klik"]["melding"] and sleutels(uit).count("GET media/v1/quality/config") == 2


def test_over_doet_geen_verzoek_en_noemt_de_besluiten():
    uit = draai(ROUTES, [{"tab": "over"}])
    assert sleutels(uit).count("GET media/v1/modules") == 1 and uit["blokken"] == ["over"]
    assert "Miniaturen bij een bevinding zijn uit" in uit["tekst"] and "geen probleem melden" in uit["tekst"]


def test_module_uit_doet_geen_verzoek_naar_de_eigen_routes():
    for tab in ("overzicht", "bevindingen", "wachtrij", "onderdrukkingen", "instellingen"):
        uit = draai({**ROUTES, "GET media/v1/modules": MODULES_UIT}, [{"tab": tab}])
        assert uit["na_klik"]["toestand"] == "module-uit" and "staat uit" in uit["na_klik"]["tekst"], tab
        assert set(sleutels(uit)) == {"GET media/v1/modules"}, tab


def test_geen_rechten_netwerkfout_en_onbekend_antwoord():
    recht = draai({"GET media/v1/modules": {"status": 403, "json": {}}})
    assert recht["na_laden"]["toestand"] == "geen-rechten" and sleutels(recht) == ["GET media/v1/modules"]
    netwerk = draai({"GET media/v1/modules": {"status": 0}})
    assert netwerk["na_laden"]["toestand"] == "fout" and "niet bereikbaar" in netwerk["na_laden"]["tekst"]
    onzin = draai({**ROUTES, "GET media/v1/quality/status": {"status": 200, "tekst": "<html>"}})
    assert onzin["na_laden"]["toestand"] == "fout"


def test_laden_is_zichtbaar_en_er_is_geen_verzoeklus():
    uit = draai(ROUTES)
    assert len(sleutels(uit)) == 3  # modules, status, planner: één keer, geen herhaling
    assert re.search(r"setInterval|setTimeout", script()) is None


def test_alleen_eigen_routes_worden_gevraagd():
    uit = draai(ROUTES, [{"tab": t} for t in ("bevindingen", "wachtrij", "onderdrukkingen", "instellingen")])
    assert all(re.match(r"^(GET|PUT|DELETE) media/v1/(modules|planner|quality/[a-z0-9/-]+(\?limit=25&cursor=[0-9]+)?)$", s) for s in sleutels(uit))


def test_laat_antwoord_van_een_vorig_tabblad_overschrijft_niets():
    uit = draai({**ROUTES, "GET media/v1/quality/findings?limit=25&cursor=0": {**ROUTES["GET media/v1/quality/findings?limit=25&cursor=0"], "vertraag": 150}},
                [{"tab": "bevindingen"}, {"tab": "instellingen"}], rust=400)
    assert "ewaar" in uit["tekst"]
    assert FID not in json.dumps(uit["attrs"]) and uit["status"]["toestand"] == "klaar" and "bevinding" not in uit["status"]["tekst"]
    assert "GET media/v1/quality/findings?limit=25&cursor=0" in sleutels(uit)


def test_overzicht_degraded_toont_alleen_toestand_en_reden_als_fout():
    degraded = {**STATUS, "state": "degraded", "reason_code": "storage_unavailable"}
    for sleutel in ("bevindingen", "per_code", "scans", "laatste_scan"):
        degraded.pop(sleutel, None)
    uit = draai({**ROUTES, "GET media/v1/quality/status": {"status": 200, "json": degraded}})
    assert uit["na_laden"]["toestand"] == "fout" and "verminderd" in uit["na_laden"]["tekst"] and "de eigen opslag opent niet" in uit["na_laden"]["tekst"]
    assert uit["tekst"] == "" and "undefined" not in uit["status"]["tekst"] and "geen bevindingen" not in uit["status"]["tekst"].lower()
