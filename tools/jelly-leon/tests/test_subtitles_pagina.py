"""Tests voor de pluginpagina "Ondertitels" (S-P5-111) in Node.

De pagina draait in de browser van de beheerder. Deze tests voeren de echte paginacode uit met een nep-ApiClient en een kleine
nep-DOM: de motorstand (uit, beschikbaar, onbereikbaar, geweigerd), het geheim dat alleen geschreven wordt (laatste 4 tekens),
kalibratie en drempels, de vertalingenlijst met goedkeuren, publiceren en afkeuren achter een bevestiging, de woordenlijst, en
module uit (geen verzoek naar de eigen routes, geen herhaald ophalen). Echte browsers tegen een echte server: NIET GEDRAAID.
Zonder Node worden ze overgeslagen.
"""

from __future__ import annotations

import json
import re
import shutil
import subprocess
from pathlib import Path

import pytest

REPO = Path(__file__).resolve().parents[3]
PAGINA = REPO / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Configuration/subtitlesPage.html"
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
    verzoeken.push({ sleutel, body: o.data ? JSON.parse(o.data) : null, koppen: o.headers });
    const a = antwoorden[sleutel] || { status: 599, json: { message: 'onverwacht verzoek' } };
    if (a.status === 0) { return Promise.reject(new TypeError('netwerk')); }
    if (a.status >= 400) { return Promise.reject({ status: a.status, json: () => Promise.resolve(a.json) }); }
    return Promise.resolve({ status: a.status, headers: { get: (n) => (n === 'ETag' ? (a.etag || null) : null) },
      text: () => Promise.resolve(a.tekst !== undefined ? a.tekst : JSON.stringify(a.json)) });
  },
};
function element(soort) {
  const e = { soort, kinderen: [], attrs: {}, handlers: {}, style: {}, disabled: false, _tekst: '', value: '', checked: false };
  Object.defineProperty(e, 'textContent', {
    get() { return e._tekst + e.kinderen.map((k) => k.textContent).join(''); },
    set(v) { e._tekst = String(v); e.kinderen = []; },
  });
  e.addEventListener = (t, fn) => { e.handlers[t] = fn; };
  e.appendChild = (k) => { e.kinderen.push(k); return k; };
  e.removeChild = (k) => { e.kinderen.splice(e.kinderen.indexOf(k), 1); return k; };
  e.setAttribute = (n, v) => { e.attrs[n] = v; };
  e.getAttribute = (n) => e.attrs[n];
  e.focus = () => {};
  return e;
}
const vast = {};
for (const id of ['#JellyLeonSubtitlesPage', '#jlsStatus', '#jlsMelding', '#jlsVerversen', '#jlsInhoud']) { vast[id] = element('vast'); }
const tabs = ['motor', 'vertalingen', 'woordenlijst'].map((n) => { const t = element('button'); t.attrs['data-tab'] = n; return t; });
vast['#JellyLeonSubtitlesPage'].querySelector = (sel) => vast[sel];
vast['#JellyLeonSubtitlesPage'].querySelectorAll = () => tabs;
const document = { querySelector: (sel) => vast[sel], createElement: (s) => element(s) };
const window = { crypto: globalThis.crypto };
const context = vm.createContext({ ApiClient, document, window, Promise, JSON, Uint8Array, Array, Error, Math, String, Number, Object, TypeError });
const wacht = async () => { for (let i = 0; i < 30; i++) { await new Promise((r) => setImmediate(r)); } };
function alle(e, uit = []) { uit.push(e); e.kinderen.forEach((k) => alle(k, uit)); return uit; }
const status = () => ({ toestand: vast['#jlsStatus'].attrs['data-toestand'], tekst: vast['#jlsStatus'].textContent, melding: vast['#jlsMelding'].textContent });
(async () => {
  vm.runInContext(invoer.script, context);
  vast['#JellyLeonSubtitlesPage'].handlers.pageshow();
  await wacht();
  const uit = { na_laden: status() };
  for (const klik of invoer.kliks || []) {
    if (klik.tab) { tabs.find((t) => t.attrs['data-tab'] === klik.tab).handlers.click(); }
    else if (klik.zet !== undefined) {
      const velden = alle(vast['#jlsInhoud']).filter((k) => k.soort === 'input' || k.soort === 'select');
      velden[klik.zet].value = klik.waarde;
      if (klik.vink !== undefined) { velden[klik.zet].checked = klik.vink; }
      if (velden[klik.zet].handlers.change) { velden[klik.zet].handlers.change(); }
    }
    else {
      const knop = alle(vast['#jlsInhoud']).filter((k) => k.soort === 'button' && k.textContent.startsWith(klik.tekst))[klik.nummer || 0];
      knop.handlers.click();
    }
    await wacht();
    uit.na_klik = status();
  }
  uit.tekst = vast['#jlsInhoud'].textContent;
  uit.blokken = alle(vast['#jlsInhoud']).filter((k) => k.attrs['data-blok']).map((k) => k.attrs['data-blok']);
  uit.attrs = alle(vast['#jlsInhoud']).map((k) => k.attrs);
  uit.velden = alle(vast['#jlsInhoud']).filter((k) => k.soort === 'input').map((k) => ({ type: k.type, value: k.value, disabled: k.disabled }));
  uit.verzoeken = verzoeken;
  uit.status = status();
  console.log(JSON.stringify(uit));
})();
"""


def script() -> str:
    blokken = re.findall(r"<script[^>]*>(.*?)</script>", PAGINA.read_text(encoding="utf-8"), flags=re.S)
    assert len(blokken) == 1, "de pagina hoort precies één inline script te hebben"
    return blokken[0]


def draai(routes: dict, kliks: list | None = None) -> dict:
    uitkomst = subprocess.run(
        [NODE, "-e", NEP], input=json.dumps({"script": script(), "routes": routes, "kliks": kliks or []}),
        capture_output=True, text=True, check=False, timeout=60,
    )
    assert uitkomst.returncode == 0, uitkomst.stderr
    return json.loads(uitkomst.stdout.strip().splitlines()[-1])


TID = "a" * 32
MODULES_AAN = {"status": 200, "json": {"items": [{"slug": "subtitles", "naam": "Subtitles", "enabled": True}]}}
MODULES_UIT = {"status": 200, "json": {"items": [{"slug": "subtitles", "naam": "Subtitles", "enabled": False}]}}
GEHEIM = "zeer-geheim-0123456789-abcd"


def motor(stand="beschikbaar"):
    return {"status": 200, "json": {"state": "klaar", "availability": stand, "reason": "ok", "engine": "mt_app", "experimental_llm_route": False,
                                    "url_host": "mt-app", "secret_set": True, "secret_last4": "abcd", "models": [], "last_check": "2026-12-10T10:00:00Z"}}


def instellingen(auto_mag=False):
    return {"status": 200, "etag": "\"s1\"", "json": {
        "translation_enabled": True, "engine": "mt_app", "engine_url": "http://mt-app:8080/", "engine_model_sha256": "a" * 64,
        "attribution_accepted": True, "auto_publish": False, "experimental_llm_route": False, "min_quality_score": 0.8, "reject_below_score": 0.6,
        "calibration": {"version": "kal-1" if auto_mag else None, "auto_publish_allowed": auto_mag,
                        "text": "AutoPublish mag aan: " + ("ja, kalibratie kal-1" if auto_mag else "nee, kalibratie geen")},
        "etag": "\"s1\""}}


def vertaling(status="te_beoordelen"):
    return {"translation_id": TID, "item_id": "b" * 32, "target_language": "nl", "origin": "machinevertaling", "revision": 1, "sha256": "c" * 64,
            "model_id": "m", "model_revision": "1", "status": status, "reason": "auto_publish_uit", "quality_score": 0.87, "job_status": "klaar",
            "job_error": None, "too_long_cues": 0, "etag": "\"r1\"", "updated_at": "2026-12-10T10:00:00Z"}


LIJST = "GET media/v1/subtitles/translations?status=te_beoordelen&limit=25&cursor=0"
REVIEW = f"POST media/v1/subtitles/translations/{TID}/review"
ROUTES = {
    "GET media/v1/modules": MODULES_AAN,
    "GET media/v1/subtitles/engine": motor(),
    "GET media/v1/subtitles/settings": instellingen(),
    "PUT media/v1/subtitles/settings": instellingen(),
    "PUT media/v1/subtitles/engine/secret": motor(),
    LIJST: {"status": 200, "json": {"items": [vertaling()], "next_cursor": None}},
    "GET media/v1/subtitles/translations?status=goedgekeurd&limit=25&cursor=0": {"status": 200, "json": {"items": [vertaling("goedgekeurd")], "next_cursor": None}},
    REVIEW: {"status": 200, "json": vertaling("goedgekeurd"), "etag": "\"r1\""},
    "GET media/v1/subtitles/glossary/server/default": {"status": 200, "etag": "\"g1\"", "json": {
        "scope": "server", "scope_id": "default", "revision": 1, "terms": [{"source": "Winterfell", "target": "Winterveld", "mode": "vaste_vertaling", "case_sensitive": False}]}},
    "PUT media/v1/subtitles/glossary/server/default": {"status": 200, "etag": "\"g2\"", "json": {"scope": "server", "scope_id": "default", "revision": 2, "terms": []}},
}


def sleutels(uit):
    return [v["sleutel"] for v in uit["verzoeken"]]


@pytest.mark.parametrize("stand", ["uit", "beschikbaar", "onbereikbaar", "geweigerd"])
def test_motorstand_toont_elke_stand(stand):
    uit = draai({**ROUTES, "GET media/v1/subtitles/engine": motor(stand)})
    assert uit["na_laden"]["toestand"] == "klaar" and uit["blokken"] == ["motor", "geheim", "instellingen"]
    assert any(a.get("data-beschikbaar") == stand for a in uit["attrs"]) and "Vertaalmotor: " + stand in uit["tekst"]


def test_geheim_is_alleen_schrijven_met_de_laatste_vier_tekens():
    uit = draai(ROUTES)
    assert "eindigend op …abcd" in uit["tekst"] and any(v["type"] == "password" and v["value"] == "" for v in uit["velden"])
    uit = draai(ROUTES, [{"zet": 0, "waarde": GEHEIM}, {"tekst": "Geheim opslaan"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"] == "PUT media/v1/subtitles/engine/secret"]
    assert len(put) == 1 and put[0]["body"] == {"secret": GEHEIM} and len(put[0]["koppen"]["Idempotency-Key"]) == 36
    assert GEHEIM not in json.dumps(uit["velden"]) and GEHEIM not in uit["tekst"]
    kort = draai(ROUTES, [{"zet": 0, "waarde": "kort"}, {"tekst": "Geheim opslaan"}])
    assert "PUT media/v1/subtitles/engine/secret" not in sleutels(kort) and "16 tot 512" in kort["na_klik"]["melding"]


def test_kalibratie_en_drempels_autopublish_alleen_met_kalibratie():
    uit = draai(ROUTES)
    assert "AutoPublish mag aan: nee, kalibratie geen" in uit["tekst"] and any(a.get("data-kalibratie") == "nee" for a in uit["attrs"])
    auto = [v for v in uit["velden"] if v["type"] == "checkbox"][2]
    assert auto["disabled"] is True
    met = draai({**ROUTES, "GET media/v1/subtitles/settings": instellingen(True)})
    assert "AutoPublish mag aan: ja, kalibratie kal-1" in met["tekst"] and [v for v in met["velden"] if v["type"] == "checkbox"][2]["disabled"] is False


def test_instellingen_opslaan_stuurt_if_match_en_toont_de_422_code():
    uit = draai(ROUTES, [{"tekst": "Instellingen opslaan"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"] == "PUT media/v1/subtitles/settings"]
    assert len(put) == 1 and put[0]["koppen"]["If-Match"] == "\"s1\"" and put[0]["body"]["auto_publish"] is False
    assert put[0]["body"]["min_quality_score"] == 0.8 and put[0]["body"]["reject_below_score"] == 0.6
    fout = {"status": 422, "json": {"code": "validation_error", "details": {"fouten": [{"veld": "attribution_accepted", "code": "attribution_required", "melding": "x"}]}}}
    uit = draai({**ROUTES, "PUT media/v1/subtitles/settings": fout}, [{"tekst": "Instellingen opslaan"}])
    assert "naamsvermelding" in uit["na_klik"]["melding"]


def test_goedkeuren_vraagt_eerst_bevestiging():
    uit = draai(ROUTES, [{"tab": "vertalingen"}, {"tekst": "Goedkeuren"}])
    assert REVIEW not in sleutels(uit) and "nog niet gepubliceerd" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "vertalingen"}, {"tekst": "Goedkeuren"}, {"tekst": "Bevestigen"}])
    post = [v for v in uit["verzoeken"] if v["sleutel"] == REVIEW]
    assert len(post) == 1 and post[0]["body"] == {"decision": "approve", "revision": 1} and post[0]["koppen"]["If-Match"] == "\"r1\""
    assert "goedgekeurd" in uit["na_klik"]["melding"]
    uit = draai(ROUTES, [{"tab": "vertalingen"}, {"tekst": "Afkeuren"}, {"tekst": "Annuleren"}])
    assert REVIEW not in sleutels(uit)


def test_publiceren_alleen_bij_goedgekeurd_en_met_bevestiging():
    uit = draai(ROUTES, [{"tab": "vertalingen"}])
    assert "Publiceren" not in uit["tekst"] and "wacht op beoordeling" in uit["tekst"] and "0.87" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "vertalingen"}, {"zet": 0, "waarde": "goedgekeurd"}, {"tekst": "Publiceren"}, {"tekst": "Bevestigen"}])
    post = [v for v in uit["verzoeken"] if v["sleutel"] == REVIEW]
    assert len(post) == 1 and post[0]["body"]["decision"] == "publish"


def test_woordenlijst_bewerken_en_opslaan_met_if_match():
    uit = draai(ROUTES, [{"tab": "woordenlijst"}])
    assert uit["blokken"] == ["bereik", "woordenlijst"] and "revisie 1" in uit["tekst"]
    uit = draai(ROUTES, [{"tab": "woordenlijst"}, {"tekst": "Term toevoegen"}, {"zet": 6, "waarde": "Leon"}, {"zet": 7, "waarde": "niet_vertalen"},
                         {"tekst": "Woordenlijst opslaan"}, {"tekst": "Bevestigen"}])
    put = [v for v in uit["verzoeken"] if v["sleutel"].startswith("PUT media/v1/subtitles/glossary")]
    assert len(put) == 1 and put[0]["koppen"]["If-Match"] == "\"g1\""
    assert put[0]["body"]["terms"] == [{"source": "Winterfell", "target": "Winterveld", "mode": "vaste_vertaling", "case_sensitive": False},
                                       {"source": "Leon", "target": None, "mode": "niet_vertalen", "case_sensitive": False}]
    weg = draai(ROUTES, [{"tab": "woordenlijst"}, {"tekst": "Verwijderen"}, {"tekst": "Woordenlijst opslaan"}, {"tekst": "Bevestigen"}])
    assert [v for v in weg["verzoeken"] if v["sleutel"].startswith("PUT")][0]["body"] == {"terms": []}


def test_woordenlijst_ongeldig_id_vraagt_niets():
    uit = draai(ROUTES, [{"tab": "woordenlijst"}, {"zet": 0, "waarde": "series"}, {"zet": 1, "waarde": "../etc"}, {"tekst": "Tonen"}])
    assert "geldig ID" in uit["na_klik"]["melding"] and not [s for s in sleutels(uit) if "series" in s]


def test_module_uit_doet_geen_verzoek_naar_de_eigen_routes():
    for tab in ("motor", "vertalingen", "woordenlijst"):
        uit = draai({**ROUTES, "GET media/v1/modules": MODULES_UIT}, [{"tab": tab}])
        assert uit["na_klik"]["toestand"] == "module-uit" and "staat uit" in uit["na_klik"]["tekst"], tab
        assert set(sleutels(uit)) == {"GET media/v1/modules"}, tab


def test_geen_rechten_en_netwerkfout():
    recht = draai({"GET media/v1/modules": {"status": 403, "json": {}}})
    assert recht["na_laden"]["toestand"] == "geen-rechten" and sleutels(recht) == ["GET media/v1/modules"]
    netwerk = draai({"GET media/v1/modules": {"status": 0}})
    assert netwerk["na_laden"]["toestand"] == "fout" and "niet bereikbaar" in netwerk["na_laden"]["tekst"]


def test_geen_verzoeklus_geen_html_invoegen_en_alleen_eigen_routes():
    uit = draai(ROUTES, [{"tab": t} for t in ("vertalingen", "woordenlijst", "motor")])
    assert sleutels(uit).count("GET media/v1/subtitles/engine") == 2  # alleen bij openen en bij terugkeren naar het tabblad
    assert re.search(r"setInterval|setTimeout|innerHTML|outerHTML|insertAdjacentHTML|\son[a-z]+\s*=", PAGINA.read_text(encoding="utf-8")) is None
    assert all(re.match(r"^(GET|POST|PUT) media/v1/(modules|subtitles/[a-z0-9/-]+(\?[a-z0-9_=&]+)?)$", s) for s in sleutels(uit))
