#!/usr/bin/env python3
"""Browserproef van de pluginpagina "Mediakwaliteit" (S-G3-16, B03-057 serverdeel).

Alles in één wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL (`--plugin-map`), synthetische
afleveringen (bestanden zonder inhoud) en testaccounts. De bevindingen, een onderdrukking en een verlaagde detector worden na het
aanzetten van de module rechtstreeks in de eigen database van de module gezet (een wegwerpcontainer, alleen testgegevens): een echte
controle met ffmpeg en MediaGuard hoort bij de planner-proeven. De pagina wordt geopend via `tools/b03-harnas/playwright/pluginpagina.mjs`.

Per browser (Chromium, Firefox, WebKit), per weergave (Modern en Legacy) en op 360 en 1440 px: elk van de zes tabbladen laadt en
toont gegevens, de pagina scrolt niet horizontaal en geeft geen paginafout. Verder: module uit -> "module uit" en geen verzoek
naar een route van de module; niet-beheerder -> 403 op elke route en geen gegevens in de pagina; een item dat de gebruiker niet mag zien of dat
niet bestaat -> 404 en geen label; de onderdrukking terugdraaien en de bewaartermijn opslaan werken; mediabestanden blijven onveranderd.

Dit is een simulatie: geen echte NAS, Emby of accounts. Exitcode 0 = alles in orde.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import uuid
from pathlib import Path
from typing import Any

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))
sys.path.insert(0, str(E2E))

from b03h.jfapi import HttpFout, Jellyfin  # noqa: E402
from metadatapagina_proef import boom, maak_media  # noqa: E402
from plugin_proef import PLUGIN_DLL, Server  # noqa: E402

NODE_SCRIPT = REPO / "tools" / "b03-harnas" / "playwright" / "pluginpagina.mjs"
BROWSERS = ("chromium", "firefox", "webkit")
WEERGAVEN = (("modern", 1440), ("desktop-legacy", 360), ("modern", 360), ("desktop-legacy", 1440))
ADMIN, KIJKER = "jl-s-g3-16-beheer", "jl-s-g3-16-kijker"
TABS = ["overzicht", "bevindingen", "wachtrij", "onderdrukkingen", "instellingen", "over"]
# Fouten die de stock-webclient 12.x zelf geeft bij het wisselen van pagina (ook op een gewone pagina; zie "gewone_pagina_ijkpunt" in het rapport).
UPSTREAM_PAGINAFOUTEN = ("scrollHandler is not a function", "value.pause is not a function", "CancelledError")
SEED = r"""
import glob, json, sqlite3, sys, time, uuid
a = json.loads(sys.argv[1])
# De datamap is 0700 voor uid 568: de database wordt dus hier gezocht, niet op de host.
db = glob.glob("/w/**/quality.db", recursive=True)
assert len(db) == 1, db
d = sqlite3.connect(db[0], timeout=30)
nu = int(time.time())
for i, (item, niveau, type_, cat, ernst) in enumerate(a["bevindingen"]):
    d.execute("INSERT INTO qc_findings(finding_id, item_id, bibliotheek, sleutel, type, categorie, ernst, status, niveau, log_bron, reden, bereiken, metingen, vingerafdruk,"
              " runs, gereproduceerd, gemaakt, bijgewerkt, serie) VALUES(?,?,?,?,?,?,?,'open',?,NULL,'proef',?,?,NULL,2,1,?,?,?)",
              (str(uuid.uuid4()), item, a["bib"], f"proef{i}", type_, cat, ernst, niveau,
               json.dumps([{"start_s": 61.0, "end_s": 75.5, "localized": niveau == "2"}]), json.dumps({"fouten": 3 + i}), nu, nu, a["serie"]))
d.execute("INSERT INTO qc_regels(regel_id, bereik, doel, detector, params, gebruiker, gemaakt, bron) VALUES(?,?,?,?,?,?,?,?)",
          (str(uuid.uuid4()), "serie", a["serie"], "frozen_segment", "{}", "proef", nu, "handmatig"))
d.execute("INSERT INTO qc_detector(detector, bevestigd, onterecht, verlaagd, bijgewerkt) VALUES('audio_dropout', 1, 3, 1, ?)", (nu,))
d.commit()
"""


class Proef:
    def __init__(self, werk: Path, args: argparse.Namespace) -> None:
        self.werk, self.args = werk, args
        self.resultaten: list[tuple[str, bool, str]] = []
        self.rapport: dict[str, Any] = {"browsers": {}}

    def test(self, naam: str, ok: bool, detail: str = "") -> bool:
        self.resultaten.append((naam, bool(ok), detail))
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {detail[:300]}", flush=True)
        return bool(ok)

    def pagina(self, browser: str, gebruiker: str, layout: str = "modern", breedte: int = 1440, tabs: list[str] | None = None,
               acties: list[dict[str, Any]] | None = None, naam: str = "") -> dict[str, Any]:
        invoer = {"browser": browser, "url": self.server.url, "gebruiker": gebruiker, "wachtwoord": self.args.wachtwoord, "pagina": "JellyLeonQuality",
                  "layout": layout, "breedte": breedte, "tabs": tabs or [], "acties": acties or []}
        if naam:
            invoer["schermfoto"] = str(self.werk / f"{naam}-{browser}-{layout}-{breedte}.png")
        uit = subprocess.run(["node", str(NODE_SCRIPT), "-"], input=json.dumps(invoer), capture_output=True, text=True, timeout=300, check=False)
        if uit.returncode != 0:
            raise RuntimeError(f"pluginpagina.mjs ({browser}) faalde: {uit.stderr[-600:]}")
        return json.loads(uit.stdout.strip().splitlines()[-1])

    def eigenaar(self, wie: str) -> None:
        subprocess.run(["docker", "run", "--rm", "--network", "none", "--user", "0:0", "--entrypoint", "/bin/chown",
                        "-v", f"{self.server.map}:/w", self.args.image, "-R", wie, "/w"], check=True, capture_output=True, timeout=300)

    def start(self) -> None:
        media = self.werk / "media"
        maak_media(media, 3)
        self.media_voor = boom(media)
        self.server = Server("jl-s-g3-16-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
        self.server.config.mkdir(parents=True, exist_ok=True)
        self.server.config.chmod(0o700)
        doel = self.server.config / "plugins" / "JellyLeon_0.1.0.0"
        doel.mkdir(parents=True, exist_ok=True)
        for map_ in (doel.parent, doel):
            map_.chmod(0o755)
        shutil.copy2(self.args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
        (self.server.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.eigenaar("568:568")
        self.server.start()
        self.jf = Jellyfin(self.server.url)
        self.jf.wizard(ADMIN, self.args.wachtwoord)
        self.jf.bibliotheek("Series", "tvshows", ["/media/series"])
        self.jf.scan()
        self.jf.gebruiker(KIJKER, self.args.wachtwoord)
        self.afl = {int(i["IndexNumber"]): i["Id"] for i in self.jf.a.doe("GET", "/Items", {
            "userId": self.jf.admin_id, "recursive": "true", "includeItemTypes": "Episode", "limit": "100"})["Items"]}
        assert len(self.afl) == 3, f"verwacht 3 afleveringen, gevonden {len(self.afl)}"

    def module(self, aan: bool) -> None:
        _, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/quality", body={"enabled": aan}, headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})

    def zaai(self) -> None:
        """Opent de module-database (status) en zet drie bevindingen, een onderdrukking en een verlaagde detector erin."""
        self.jf.a.doe("GET", "/media/v1/quality/status")
        ibib = self.jf.a.doe("GET", "/Library/VirtualFolders")[0]["ItemId"]
        serie = self.jf.a.doe("GET", f"/Items/{self.afl[1]}", {"userId": self.jf.admin_id})["SeriesId"]
        a, b, c = (self.afl[n] for n in (1, 2, 3))
        invoer = {"bib": ibib, "serie": serie,
                  "bevindingen": [[a, "1.5", "decode_error", "video", "middel"], [b, "1", "audio_dropout", "audio", "hoog"], [c, "2", "silent_track", "audio", "aanwijzing"]]}
        subprocess.run(["docker", "run", "--rm", "--network", "none", "--user", "568:568", "-v", f"{self.server.map}:/w", "python:3.12-slim",
                        "python3", "-c", SEED, json.dumps(invoer)], check=True, capture_output=True, timeout=120)

    def draai(self) -> None:
        ww = self.args.wachtwoord
        eigen = ("/media/v1/quality", "/media/v1/planner")

        # 1. module uit: "module uit", alleen GET /media/v1/modules, geen fout in de browser en 404 op de routes
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN, tabs=TABS)
            r = self.rapport["browsers"].setdefault(br, {})
            r["module_uit"] = uit["stand"]
            alle = [v for t in uit["tabs"].values() for v in t["verzoeken"]] + uit["start"]["verzoeken"]
            self.test(f"{br}: module uit toont 'module uit' op elk gegevenstabblad",
                      uit["stand"]["toestand"] == "module-uit" and all(uit["tabs"][t]["stand"]["toestand"] == "module-uit" for t in TABS[:-1]), uit["stand"]["tekst"])
            self.test(f"{br}: module uit doet geen verzoek naar de routes van de module en geen verzoek met een fout",
                      not [v for v in alle if v["pad"].startswith(eigen)] and not [v for v in alle if v["status"] >= 400], str(alle)[:300])
            self.test(f"{br}: 'over' blijft bruikbaar bij module uit", uit["tabs"]["over"]["stand"]["toestand"] == "klaar", "")
        self.test("module uit: routes geven 404", all(self.jf.a.ruw("GET", p)[0] == 404 for p in ("/media/v1/quality/status", "/media/v1/quality/findings")), "")

        self.module(True)
        self.zaai()
        # 2. niet-beheerder: 403 op elke route, de pagina toont geen gegevens
        kijker = Jellyfin(self.server.url)
        kijker.login(KIJKER, ww)
        pad = [("GET", p) for p in ("/media/v1/quality/status", "/media/v1/quality/findings", "/media/v1/quality/suppressions", "/media/v1/quality/detectors",
                                     "/media/v1/quality/config", "/media/v1/planner", f"/media/v1/quality/items/{self.afl[1]}")]
        pad += [("PUT", "/media/v1/quality/config"), ("DELETE", f"/media/v1/quality/suppressions/{uuid.uuid4()}")]
        status = [kijker.a.ruw(m, p)[0] for m, p in pad]
        self.test("niet-beheerder: 403 op alle routes, ook op Q2 (geen label voor gewone gebruikers)", set(status) == {403}, str(status))
        # 3. EX36: onbekend of onzichtbaar item -> 404 en geen label (beheerder) en 403 voor de gebruiker
        s, _, _ = self.jf.a.ruw("GET", f"/media/v1/quality/items/{uuid.uuid4().hex}")
        self.test("onbekend item: 404 en geen label", s == 404, str(s))
        for br in BROWSERS:
            uit = self.pagina(br, KIJKER, tabs=[])
            self.test(f"{br}: niet-beheerder ziet geen gegevens", not uit["start"]["blokken"] and "decode_error" not in uit["start"]["tekst"]
                      and (uit["stand"] is None or uit["stand"]["toestand"] == "geen-rechten"), f"stand {uit['stand']} adres {uit['adres_na_laden']} pagina {uit['pagina_status']}")
            self.rapport["browsers"][br]["niet_beheerder"] = {"stand": uit["stand"], "pagina_status": uit["pagina_status"], "adres": uit["adres_na_laden"]}

        # 4. gevulde pagina: elk tabblad, Modern en Legacy, 360 en 1440 px
        for br in BROWSERS:
            for layout, breedte in WEERGAVEN:
                k = f"{br} {layout} {breedte}px"
                uit = self.pagina(br, ADMIN, layout, breedte, TABS, naam="gevuld")
                t = uit["tabs"]
                ok_laden = uit["layout"] == layout and uit["stand"]["toestand"] == "klaar" and all(t[n]["stand"]["toestand"] == ("leeg" if n == "wachtrij" else "klaar") for n in TABS)
                self.test(f"{k}: elk tabblad laadt en toont gegevens (de wachtrij is leeg)", ok_laden, str({n: t[n]["stand"]["toestand"] for n in TABS}))
                self.test(f"{k}: overzicht met aantallen en MediaGuard onbekend",
                          "in orde" in uit["start"]["tekst"] and uit["start"]["mediaguard"] == "onbekend" and "MediaGuard: onbekend" in uit["start"]["tekst"], uit["start"]["tekst"][:200])
                self.test(f"{k}: bevindingen met steekproef-label, zonder pad of titel",
                          sorted(t["bevindingen"]["dekking"]) == ["1", "1.5", "2"] and "steekproef, geen volledige controle" in t["bevindingen"]["tekst"]
                          and "series/" not in t["bevindingen"]["tekst"].lower() and ".mkv" not in t["bevindingen"]["tekst"], t["bevindingen"]["tekst"][:200])
                self.test(f"{k}: wachtrij, onderdrukkingen en instellingen tonen gegevens",
                          "Wachtrij van alle modules" in t["wachtrij"]["tekst"] and "frozen_segment voor serie" in t["onderdrukkingen"]["tekst"]
                          and "audio_dropout" in t["onderdrukkingen"]["tekst"] and "Bewaartermijn" in t["instellingen"]["tekst"], "")
                # Een fout die de webclient zelf al vóór het openen van de pluginpagina geeft (Legacy: t.value.pause op het startscherm) is
                # upstream en telt niet mee; elke andere paginafout wel.
                nieuw = [f for f in uit["paginafouten"] if f not in uit["paginafouten_voor"] and not any(u in f for u in UPSTREAM_PAGINAFOUTEN)]
                self.rapport["browsers"].setdefault(br, {}).setdefault("paginafouten", {})[f"{layout} {breedte}"] = {
                    "pluginpagina": sorted(set(uit["paginafouten"])), "gewone_pagina_ijkpunt": sorted(set(uit["paginafouten_stock"]))}
                self.test(f"{k}: geen horizontaal scrollen en geen paginafout",
                          not any(t[n]["scrollt_horizontaal"] for n in TABS) and not nieuw, f"{nieuw}")
                eigenverz = [v for n in TABS for v in t[n]["verzoeken"]]
                self.test(f"{k}: geen verzoek met een fout en geen verzoeklus", not [v for v in eigenverz if v["status"] >= 400] and len(eigenverz) <= 16, str(len(eigenverz)))

        # 5. acties: onderdrukking terugdraaien en bewaartermijn opslaan (per browser)
        for k, br in enumerate(BROWSERS):
            uit = self.pagina(br, ADMIN, acties=[{"tab": "instellingen", "knop": "Opslaan", "waarde": 30 + k}])
            put = [v for v in uit["acties"][0]["verzoeken"] if v["methode"] == "PUT"]
            self.test(f"{br}: bewaartermijn opslaan geeft 200", len(put) == 1 and put[0]["status"] == 200, str(put))
            self.test(f"{br}: bewaartermijn is bewaard", self.jf.a.doe("GET", "/media/v1/quality/config")["bewaar_dagen"] == 30 + k, "")
        for br in BROWSERS[:1]:
            uit = self.pagina(br, ADMIN, acties=[{"tab": "onderdrukkingen", "knop": "Terugdraaien"}])
            dels = [v for v in uit["acties"][0]["verzoeken"] if v["methode"] == "DELETE"]
            self.test(f"{br}: onderdrukking terugdraaien geeft 204", len(dels) == 1 and dels[0]["status"] == 204, str(dels))
            self.test(f"{br}: geen onderdrukkingen meer", self.jf.a.doe("GET", "/media/v1/quality/suppressions")["items"] == [], "")
        self.test("mediabestanden onveranderd (sha256)", boom(self.werk / "media") == self.media_voor, "")


def main() -> int:
    p = argparse.ArgumentParser(description="Browserproef pluginpagina Mediakwaliteit (S-G3-16).")
    p.add_argument("--image", required=True, help="stock Jellyfin 12.x-image (de plugin komt via --plugin-map)")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde Jellyfin.Plugin.JellyLeon.dll")
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g3-16-", dir=args.werkmap))
    proef = Proef(werk, args)
    try:
        proef.start()
        proef.draai()
    except (HttpFout, RuntimeError, AssertionError, subprocess.CalledProcessError) as fout:
        proef.test("proef zonder uitzondering", False, f"{type(fout).__name__}: {fout} {getattr(fout, 'stderr', '')}")
    finally:
        srv = getattr(proef, "server", None)
        if srv is not None:
            srv.ruim_op()
            proef.eigenaar(f"{os.getuid()}:{os.getgid()}")
        if args.rapport:
            args.rapport.write_text(json.dumps({"resultaten": proef.resultaten, **proef.rapport}, indent=1, ensure_ascii=False), encoding="utf-8")
    ok = bool(proef.resultaten) and all(r[1] for r in proef.resultaten)
    print(f"qualitypagina_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
