"""Tests voor de pluginpagina "Metadata-suggesties" (S-G3-29, B03-006 schermdeel) in Node.

De pagina draait in de browser van de beheerder. Deze tests voeren de echte paginacode uit met een nep-ApiClient en een kleine
nep-DOM: elke toestand (laden, leeg, fout, geen rechten, module uit), aannemen en afwijzen, het eigen-label en het fail-closed
gedrag van vraag(). De echte browsers (Chromium, Firefox, WebKit) tegen een echte server staan in
tools/jelly-leon/e2e/metadatapagina_proef.py. Zonder Node op de machine worden ze overgeslagen.
"""

from __future__ import annotations

import json
import re
import shutil
import subprocess
from pathlib import Path

import pytest

REPO = Path(__file__).resolve().parents[3]
PAGINA = REPO / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Configuration/metadataPage.html"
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
    return Promise.resolve({ status: a.status, text: () => Promise.resolve(JSON.stringify(a.json)) });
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
  return e;
}
const vast = {};
for (const id of ['#JellyLeonMetadataPage', '#jlmStatus', '#jlmMelding', '#jlmVerversen', '#jlmLijst']) { vast[id] = element('vast'); }
vast['#JellyLeonMetadataPage'].querySelector = (sel) => vast[sel];
const document = { querySelector: (sel) => vast[sel], createElement: (s) => element(s) };
const window = { crypto: globalThis.crypto };
const context = vm.createContext({ ApiClient, document, window, Promise, JSON, Uint8Array, Array, Error, Math, String, TypeError });
const wacht = async () => { for (let i = 0; i < 20; i++) { await new Promise((r) => setImmediate(r)); } };
function alle(e, uit = []) { uit.push(e); e.kinderen.forEach((k) => alle(k, uit)); return uit; }
const status = () => ({ toestand: vast['#jlmStatus'].attrs['data-toestand'], tekst: vast['#jlmStatus'].textContent,
  melding: vast['#jlmMelding'].textContent });
(async () => {
  vm.runInContext(invoer.script, context);
  const pagina = vast['#JellyLeonMetadataPage'];
  pagina.handlers.pageshow();
  await wacht();
  const uit = { na_laden: status(), kaarten: alle(vast['#jlmLijst']).filter((k) => k.attrs['data-conflict']).length };
  const kaartTekst = alle(vast['#jlmLijst']).filter((k) => k.attrs['data-conflict']).map((k) => k.textContent);
  uit.kaartTekst = kaartTekst;
  for (const klik of invoer.kliks || []) {
    const knoppen = alle(vast['#jlmLijst']).filter((k) => k.soort === 'button');
    const knop = knoppen.filter((k) => k.textContent.startsWith(klik.tekst))[klik.nummer || 0];
    knop.handlers.click();
    await wacht();
  }
  uit.na_acties = status();
  uit.verzoeken = verzoeken;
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


ITEM = "11111111-2222-3333-4444-555555555555"
MODULES_AAN = {"status": 200, "json": {"items": [{"slug": "metadata", "naam": "Metadata", "enabled": True}]}}
MODULES_UIT = {"status": 200, "json": {"items": [{"slug": "metadata", "naam": "Metadata", "enabled": False}]}}


def conflict(veld="provider:Tvdb", huidig="999", nieuw="222", cid="7"):
    return {"id": cid, "item_id": ITEM, "field": veld, "observed": nieuw, "current": huidig, "status": "open",
            "created_at": "2026-12-01T10:00:00Z", "resolved_at": None, "decision": None}


def beeld(eigen: bool):
    return {"item_id": ITEM, "kind": "episode", "episode": None,
            "external_ids": [{"provider": "Tvdb", "value": "999" if eigen else "222", "observed": "222", "version": 2,
                              "confidence": 1.0 if eigen else 0.5, "source": "beheerder" if eigen else "server", "observed_at": None}],
            "corrections": [{"field": "provider:Tvdb", "value": "999", "reason": "x", "created_at": "2026-12-01T09:00:00Z"}] if eigen else [],
            "conflicts": []}


def routes(eigen: bool, conflicten=None) -> dict:
    lijst = [conflict()] if conflicten is None else conflicten
    return {
        "GET media/v1/modules": MODULES_AAN,
        "GET media/v1/metadata/conflicts": {"status": 200, "json": {"items": lijst, "next_cursor": None}},
        f"GET media/v1/metadata/items/{ITEM}": {"status": 200, "json": beeld(eigen)},
        "POST media/v1/metadata/conflicts/7/resolve": {"status": 200, "json": {}},
        f"POST media/v1/metadata/items/{ITEM}/corrections": {"status": 200, "json": beeld(True)},
    }


def sleutels(uit):
    return [v["sleutel"] for v in uit["verzoeken"]]


def test_gevuld_toont_bron_zekerheid_en_eigen():
    uit = draai(routes(eigen=True))
    assert uit["na_laden"]["toestand"] == "klaar"
    tekst = uit["kaartTekst"][0]
    assert "eigen (beheerder)" in tekst and "100%" in tekst and "server (nieuwe waarneming)" in tekst and "Extern ID Tvdb" in tekst


def test_zonder_eigen_wijziging_toont_zekerheid_van_de_server():
    tekst = draai(routes(eigen=False))["kaartTekst"][0]
    assert "50%" in tekst and "eigen (beheerder)" not in tekst


def test_leeg():
    uit = draai(routes(False, conflicten=[]))
    assert uit["na_laden"]["toestand"] == "leeg" and uit["kaarten"] == 0
    assert sleutels(uit) == ["GET media/v1/modules", "GET media/v1/metadata/conflicts"]


def test_laden_fout_en_geen_rechten_en_module_uit():
    fout = draai({**routes(False), "GET media/v1/metadata/conflicts": {"status": 500, "json": {"message": "Er ging iets mis."}}})
    assert fout["na_laden"]["toestand"] == "fout" and "Er ging iets mis." in fout["na_laden"]["tekst"]
    netwerk = draai({**routes(False), "GET media/v1/modules": {"status": 0}})
    assert netwerk["na_laden"]["toestand"] == "fout" and "niet bereikbaar" in netwerk["na_laden"]["tekst"]
    recht = draai({"GET media/v1/modules": {"status": 403, "json": {"message": "Verboden."}}})
    assert recht["na_laden"]["toestand"] == "geen-rechten" and recht["kaarten"] == 0
    assert sleutels(recht) == ["GET media/v1/modules"]


def test_module_uit_doet_geen_verzoek_naar_de_eigen_routes():
    uit = draai({**routes(False), "GET media/v1/modules": MODULES_UIT})
    assert uit["na_laden"]["toestand"] == "module-uit" and "staat uit" in uit["na_laden"]["tekst"]
    assert sleutels(uit) == ["GET media/v1/modules"]


def test_aannemen_zonder_eigen_wijziging_neemt_de_waarneming_over():
    uit = draai(routes(False), [{"tekst": "Aannemen"}])
    posts = [v for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]
    assert [(p["sleutel"], p["body"]) for p in posts] == [("POST media/v1/metadata/conflicts/7/resolve", {"decision": "accept_observed"})]
    assert len(posts[0]["koppen"]["Idempotency-Key"]) == 36


def test_aannemen_met_eigen_wijziging_vraagt_eerst_bevestiging():
    een = draai(routes(True), [{"tekst": "Aannemen"}])
    assert not [v for v in een["verzoeken"] if v["sleutel"].startswith("POST")]
    twee = draai(routes(True), [{"tekst": "Aannemen"}, {"tekst": "Bevestig"}])
    posts = [v for v in twee["verzoeken"] if v["sleutel"].startswith("POST")]
    assert [p["body"] for p in posts] == [{"decision": "accept_observed"}]


def test_afwijzen_met_eigen_wijziging_houdt_de_correctie():
    posts = [v for v in draai(routes(True), [{"tekst": "Afwijzen"}])["verzoeken"] if v["sleutel"].startswith("POST")]
    assert [(p["sleutel"], p["body"]) for p in posts] == [("POST media/v1/metadata/conflicts/7/resolve", {"decision": "keep_correction"})]


def test_afwijzen_zonder_eigen_wijziging_legt_de_huidige_waarde_vast_en_neemt_niets_over():
    posts = [v for v in draai(routes(False, [conflict(huidig="333")]), [{"tekst": "Afwijzen"}])["verzoeken"] if v["sleutel"].startswith("POST")]
    assert len(posts) == 1 and posts[0]["sleutel"] == f"POST media/v1/metadata/items/{ITEM}/corrections"
    assert posts[0]["body"]["field"] == "provider:Tvdb" and posts[0]["body"]["value"] == "333"
    assert not any("accept_observed" in json.dumps(p["body"]) for p in posts)


def test_afwijzen_van_een_afleveringskoppeling_geeft_het_object_terug():
    huidig = {"season": 1, "episode": 5, "absolute": None}
    c = conflict("episode", huidig, {"season": 1, "episode": 20, "absolute": None})
    uit = draai(routes(False, [c]), [{"tekst": "Afwijzen"}])
    posts = [v for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]
    assert posts[0]["body"]["value"] == huidig and "seizoen 1, aflevering 5" in uit["kaartTekst"][0]


def test_fout_bij_afhandelen_blijft_zichtbaar_en_laat_de_lijst_staan():
    uit = draai({**routes(False), "POST media/v1/metadata/conflicts/7/resolve": {"status": 409, "json": {"message": "Geen correctie."}}},
                [{"tekst": "Aannemen"}])
    assert uit["na_acties"]["melding"] == "Geen correctie." and uit["na_acties"]["toestand"] == "klaar"


def test_alleen_eigen_routes_worden_gevraagd():
    uit = draai(routes(False), [{"tekst": "Aannemen"}])
    assert all(re.match(r"^(GET|POST) media/v1/(modules|metadata/[a-z0-9/-]+)$", s) for s in sleutels(uit))


def posts_van(uit):
    return [v for v in uit["verzoeken"] if v["sleutel"].startswith("POST")]


def test_dubbelklik_op_aannemen_omzeilt_de_bevestiging_niet():
    uit = draai(routes(True), [{"tekst": "Aannemen", "dubbel": True}])
    assert posts_van(uit) == []


def test_zonder_geladen_item_wordt_ook_bevestiging_gevraagd():
    for status in (500, 404):
        r = routes(True)
        r[f"GET media/v1/metadata/items/{ITEM}"] = {"status": status, "json": {"message": "tijdelijk"}}
        een = draai(r, [{"tekst": "Aannemen"}])
        assert posts_van(een) == [] and "onbekend" in een["kaartTekst"][0]
        twee = draai(r, [{"tekst": "Aannemen"}, {"tekst": "Bevestig"}])
        assert [p["body"] for p in posts_van(twee)] == [{"decision": "accept_observed"}]


def test_resolve_404_meldt_al_afgehandeld_en_laadt_de_lijst_opnieuw():
    r = routes(False)
    r["POST media/v1/metadata/conflicts/7/resolve"] = {"status": 404, "json": {"message": "Niet gevonden."}}
    uit = draai(r, [{"tekst": "Aannemen"}])
    assert uit["na_acties"]["toestand"] != "module-uit" and "al afgehandeld" in uit["na_acties"]["melding"]
    assert sleutels(uit).count("GET media/v1/metadata/conflicts") == 2
