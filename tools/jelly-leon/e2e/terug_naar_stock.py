#!/usr/bin/env python3
"""Integrale proef terug naar stock met alle modules aan (JLT-61 deel c, JLT-65; B03-013; Sim, geen NAS).

HARDE EIS (B03 §10.9): na uitzetten, gegevens verwijderen en de plugin weghalen opent de stock-image dezelfde
datamap met precies dezelfde kijkgegevens per gebruiker, en er blijft niets van de plugin achter dat niet in
docs/platform-v2/TERUG_NAAR_STOCK.md staat. Verloop (stijl en opties als upgrade_proef.py, die het inrichten levert):

  a. de Jelly Leon-image start op een lege werkmap (als 568, zoals de plugin eist) met de testbibliotheek
     (make_test_media.py en de sporenfilm); wizard, vijf gebruikers met gezien, hervatpunten, favorieten,
     beoordelingen en spoorkeuzes (upgrade_proef.Proef.seed);
  b. alle modules aan die de plugin zelf meldt (GET /media/v1/modules, geen vaste lijst);
  c. elke module met een instellingenroute laat één instelling achter (bewaartermijn 7 dagen); Devices legt een
     afspeelsessie van een extra proefgebruiker vast, Quality plant een scan; daarna wordt die proefgebruiker
     verwijderd (UserDeleted);
  d. VÓÓR-rapport per gebruiker (sha256 over de kijkgegevens);
  e. per module "uit" en daarna, waar de plugin een beheerexport heeft, verse export → voorbeeld → "gegevens
     verwijderen"; na elk van beide de aantallen in de module-opslag (export);
  f. container stoppen, koude kopie van de datamap, in de kopie de pluginbundel weghalen, stock op de kopie;
  g. NA-rapport per gebruiker, vóór elk afspelen (V-111), vergelijken met VÓÓR;
  h. stock speelt één item af met Direct Play (film, statisch) en één met transcode (wav → mp3);
  i. sha256 van de hele mediamap vóór en na.

Daarnaast: restanten (bestanden en tabellen van de plugin in de kopie) tegen de gedocumenteerde lijst, de
module-opslag leeg na de wisactie, nul GUID-vormen van de verwijderde gebruiker in de plugindata en geen
wachtwoord of token in de logs. --negatief wijzigt in de kopie één hervatpunt of plant één ongedocumenteerd
restant: de proef moet dan exitcode 1 geven. Exitcodes: 0 = alles geslaagd, 1 = een stap mislukt, 3 = omgevingsfout.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import sqlite3
import subprocess
import sys
import time
import uuid
from collections.abc import Iterable
from pathlib import Path
from typing import Any

E2E = Path(__file__).resolve().parent
sys.path.insert(0, str(E2E))

import proef_lib as pl  # noqa: E402
import upgrade_proef as up  # noqa: E402
from b03h.diffrun import stel_modules_in  # noqa: E402
from b03h.jfapi import Http, HttpFout, wacht_klaar  # noqa: E402

PLUGIN_UID = 568
WEG = "jl-weg"
# TERUG_NAAR_STOCK.md: wat na het weghalen van de pluginbundel mag blijven (relatief aan /config resp. /cache).
RESTANTEN_CONFIG = ("data/jelly-leon/", "plugins/configurations/Jellyfin.Plugin.JellyLeon.xml",
                    "jelly-leon/datamap-versie", "log/")
RESTANTEN_CACHE = ("jelly-leon/",)
PLUGIN_SPOOR = re.compile(r"(^|/)(jelly-?leon|Jellyfin\.Plugin\.JellyLeon)", re.IGNORECASE)
INSTELLINGEN = {"watch": "/media/v1/watch/admin/settings"}  # afwijkende route; de rest: /media/v1/{slug}/settings


def plugin_restanten(paden: Iterable[str], gedocumenteerd: tuple[str, ...]) -> list[str]:
    """Paden met een spoor van de plugin die niet onder een gedocumenteerd restant vallen."""
    return sorted(p for p in paden if PLUGIN_SPOOR.search(p) and not p.startswith(gedocumenteerd))


def is_upstream_afmelding(regel: str) -> bool:
    """Stock Jellyfin logt zelf het token dat het afmeldt bij een nieuwe aanmelding op hetzelfde toestel."""
    return "Emby.Server.Implementations.Session.SessionManager: Logging out access token" in regel and "JellyLeon" not in regel


def vreemde_tabellen(tabellen: Iterable[str], stock: Iterable[str]) -> list[str]:
    """Tabellen in jellyfin.db die een verse stockserver niet aanmaakt."""
    return sorted(set(tabellen) - set(stock))


def tabellen(db: Path) -> dict[str, int]:
    """Rijen per gebruikerstabel (zonder sqlite_-interne tabellen), alleen-lezen geopend."""
    con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    try:
        namen = [r[0] for r in con.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'")]
        return {n: con.execute(f'SELECT COUNT(*) FROM "{n}"').fetchone()[0] for n in namen}  # noqa: S608 - namen uit sqlite_master
    finally:
        con.close()


def bestanden(wortel: Path) -> list[str]:
    return sorted(p.relative_to(wortel).as_posix() for p in wortel.rglob("*") if p.is_file()) if wortel.exists() else []


class ForkServer(up.Server):
    """De Jelly Leon-image als 568 met 0700 op data en cache (ADR-0032), net als b03h.stock.StockServer."""

    def eigenaar(self, config: Path, wie: str) -> None:
        self.cache.mkdir(exist_ok=True)  # anders maakt docker de koppelmap aan als root
        up.docker("run", "--rm", "--user", "0", "--security-opt", "no-new-privileges", "--cap-drop", "ALL",
                  "--cap-add", "CHOWN", "--cap-add", "DAC_OVERRIDE", "--entrypoint", "chown", "-v", f"{config}:/m/config",
                  "-v", f"{self.cache}:/m/cache", self.image, "-R", wie, "/m/config", "/m/cache")

    @property
    def cache(self) -> Path:
        return self.proef.work / f"cache-{self.label}"

    def start(self, config: Path, *, wait: bool = True) -> up.Server:
        up.docker("rm", "-f", self.name, check=False)
        self.port = self.proef.free_port()
        self.cache.mkdir(exist_ok=True)
        for m in (config, self.cache):
            m.chmod(0o700)
        self.eigenaar(config, f"{PLUGIN_UID}:{PLUGIN_UID}")
        up.docker(
            "run", "-d", "--name", self.name, "--user", f"{PLUGIN_UID}:{PLUGIN_UID}", "--memory", "3g",
            "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "-e", "TZ=UTC",
            "--tmpfs", f"/run/jelly-leon:uid={PLUGIN_UID},gid={PLUGIN_UID},mode=0700,size=1m",
            "-p", f"127.0.0.1:{self.port}:8096", "-v", f"{config}:/config", "-v", f"{self.cache}:/cache",
            "-v", f"{self.proef.music}:{up.MUSIC}:ro", "-v", f"{self.proef.films}:{up.FILMS}:ro", self.image,
        )
        if wait:
            self.info = wacht_klaar(self.url, timeout=self.proef.args.health_timeout)
        return self

    def terug(self, config: Path) -> None:
        """Na het stoppen: alles weer van de aanroeper, zodat de proef de koude datamap kan lezen en kopiëren."""
        self.eigenaar(config, f"{os.getuid()}:{os.getgid()}")


class Proef(up.Proef):
    def __init__(self, args: argparse.Namespace) -> None:
        super().__init__(args)
        self.kopie = self.work / "kopie-stock"
        self.leeg = self.work / "leeg-stock"
        self.modules: dict[str, Any] = {}

    def beheer(self, server: up.Server) -> Http:
        token, _ = self.login(server, up.ADMIN, "jl-upgrade-beheer")
        return self.http(server, token)

    def instelling(self, api: Http, slug: str) -> bool:
        pad = INSTELLINGEN.get(slug, f"/media/v1/{slug}/settings")
        status, huidig, kop = api.ruw("GET", pad)
        if status == 404:
            self.modules[slug]["handeling"] = "geen instellingenroute"
            return True
        etag = next((w for k, w in kop.items() if k.lower() == "etag"), "")
        # Elke module heeft eigen instellingsvelden: de huidige stand terugschrijven, met bewaartermijn 7 waar die bestaat.
        body = json.loads(huidig)
        if "bewaar_dagen" in body:
            body["bewaar_dagen"] = 7
        if slug == "subtitles":  # verplichte velden die GET leeg laat; loopback-testwaarden, de motor blijft "none"
            body["engine_url"] = body.get("engine_url") or "http://127.0.0.1:9"
            body["engine_model_sha256"] = body.get("engine_model_sha256") or "0" * 64
            body.pop("calibration", None)  # alleen-lezen deel van het GET-antwoord
            etag = etag or str(body.get("etag", ""))
            body.pop("etag", None)
        status, ruw, _ = api.ruw("PUT", pad, body=body, headers={"If-Match": etag, "Idempotency-Key": str(uuid.uuid4())})
        self.modules[slug]["handeling"] = f"PUT {pad} ({'bewaar_dagen=7' if 'bewaar_dagen' in body else 'huidige stand'}) → HTTP {status}"
        return self.report.add(f"module {slug}: instelling vastgelegd", status == 200, f"HTTP {status} {ruw[:120]!r}")

    def module_handelingen(self, server: up.Server, api: Http) -> str:
        """Elke module laat gegevens achter; geeft het account-ID van de daarna verwijderde proefgebruiker terug."""
        for slug in self.modules:
            self.instelling(api, slug)
        weg = api.doe("POST", "/Users/New", body={"Name": WEG, "Password": self.password})
        token, _ = self.login(server, WEG, "jl-upgrade-weg")
        speler = self.http(server, token, device="jl-upgrade-weg")
        play = {"ItemId": self.ids["wav"], "PlaySessionId": "jl-weg", "PlayMethod": "DirectPlay", "CanSeek": True}
        speler.doe("POST", "/Sessions/Playing", body={**play, "PositionTicks": 0})
        speler.doe("POST", "/Sessions/Playing/Stopped", body={**play, "PositionTicks": up.TICKS})
        if "quality" in self.modules:
            status, ruw, _ = api.ruw("POST", f"/media/v1/quality/items/{self.ids['film']}/scan", body={"level": "0"},
                                     headers={"Idempotency-Key": str(uuid.uuid4())})
            self.report.add("module quality: scan gepland", 200 <= status < 300, f"HTTP {status} {ruw[:120]!r}")
        time.sleep(5)
        api.doe("DELETE", f"/Users/{weg['Id']}")
        time.sleep(3)
        return weg["Id"]

    def export(self, api: Http, slug: str) -> tuple[int, bytes]:
        status, ruw, _ = api.ruw("GET", f"/media/v1/{slug}/export")
        return status, ruw

    def uit_en_wissen(self, api: Http) -> None:
        """Per module: uit (gegevens blijven), dan verse export → voorbeeld → wissen; aantallen na elk van beide."""
        r = self.report
        stel_modules_in(api, set())
        for slug, info in self.modules.items():
            status, ruw = self.export(api, slug)
            if status == 404:
                info["wisactie"] = "geen beheerexport in deze image; eigen opslag blijft als gedocumenteerd restant"
                continue
            if not r.add(f"module {slug} uit: beheerexport leesbaar", status == 200, f"HTTP {status}"):
                continue
            na_uit = json.loads(ruw)["counts"]
            info["na_uit"] = na_uit
            r.add(f"module {slug} uit: eigen gegevens blijven staan", sum(na_uit.values()) > 0, f"aantallen {na_uit}")
            body = {"export_sha256": hashlib.sha256(ruw).hexdigest()}
            voorbeeld = api.doe("POST", f"/media/v1/{slug}/data/purge", {"dry_run": "true"}, body=body,
                                headers={"Idempotency-Key": str(uuid.uuid4())})
            wis = api.doe("POST", f"/media/v1/{slug}/data/purge", {"dry_run": "false"}, body=body,
                          headers={"Idempotency-Key": str(uuid.uuid4())})
            status, ruw = self.export(api, slug)
            na_wis = json.loads(ruw)["counts"] if status == 200 else {}
            info.update(voorbeeld=voorbeeld, wis=wis, na_wissen=na_wis)
            r.add(f"module {slug}: gegevens verwijderen na verse export", voorbeeld.get("applied") is False
                  and wis.get("applied") is True and wis.get("counts") == na_uit and bool(na_wis) and not any(na_wis.values()),
                  f"voorbeeld {voorbeeld}; gewist {wis}; daarna {na_wis}")

    def stock_tabellen(self) -> set[str]:
        """Referentie: de tabellen die stock zelf aanmaakt op een lege datamap."""
        self.leeg.mkdir()
        leeg = up.Server(self, self.args.stock_image, "leeg")
        try:
            leeg.start(self.leeg)
        finally:
            leeg.stop()
        return set(tabellen(self.leeg / "data" / "jellyfin.db"))

    def afspelen(self, server: up.Server) -> None:
        api = self.beheer(server)
        direct = api.ruw("GET", f"/Videos/{self.ids['film']}/stream", {"static": "true"}, headers={"Range": "bytes=0-4095"})
        trans = api.ruw("GET", f"/Audio/{self.ids['wav']}/stream.mp3",
                        {"static": "false", "audioCodec": "mp3", "audioBitRate": "64000", "container": "mp3"})
        mp3 = trans[1][:3] == b"ID3" or (len(trans[1]) > 1 and trans[1][0] == 0xFF and trans[1][1] & 0xE0 == 0xE0)
        self.report.add("h: stock speelt de film af met Direct Play (statische stream)", direct[0] in (200, 206)
                        and len(direct[1]) > 0, f"HTTP {direct[0]}, {len(direct[1])} bytes")
        self.report.add("h: stock speelt de wav af via transcode naar mp3", trans[0] == 200 and mp3,
                        f"HTTP {trans[0]}, {len(trans[1])} bytes, mp3-kop {mp3}")

    def negatief(self) -> None:
        if self.args.negatief == "hervatpunt":
            con = sqlite3.connect(self.kopie / "data" / "jellyfin.db")
            with con:
                con.execute("UPDATE UserData SET PlaybackPositionTicks = PlaybackPositionTicks + ? WHERE rowid = "
                            "(SELECT rowid FROM UserData WHERE PlaybackPositionTicks > 0 LIMIT 1)", (up.TICKS,))
            con.close()
        elif self.args.negatief == "restant":
            (self.kopie / "data" / "JellyLeon-onbekend.json").write_text("{}\n", encoding="utf-8")
        self.report.add(f"negatieve proef: {self.args.negatief} in de kopie gepland (verwacht: proef faalt)", True, "")

    def run(self) -> bool:
        r = self.report
        self.music.mkdir(parents=True)
        self.films.mkdir(parents=True)
        self.config.mkdir()
        self.make_media()
        media_voor = self.media_hashes()
        self.result["media_sha256"] = {"voor": up.digest(media_voor), "bestanden_voor": len(media_voor)}
        stock_tabellen = self.stock_tabellen()
        jl = ForkServer(self, self.args.image, "jellyleon")
        stock = up.Server(self, self.args.stock_image, "stock")
        try:
            # a-c: Jelly Leon op een lege werkmap, vijf gebruikers, alle modules aan, één handeling per module
            jl.start(self.config)
            r.add("a: Jelly Leon start op een lege werkmap", jl.info.get("Version") == self.args.expected_version,
                  f"versie {jl.info.get('Version')}")
            if not self.seed(jl):
                return False
            api = self.beheer(jl)
            aan = stel_modules_in(api, None)
            self.modules = {slug: {} for slug in aan}
            r.add("b: alle modules die de plugin meldt staan aan", bool(aan), ", ".join(aan))
            weg_id = self.module_handelingen(jl, api)
            # d: VÓÓR per gebruiker
            voor = self.snapshot(jl)
            self.result["gebruikers_sha256"] = {"voor": up.gebruikershashes(voor)}
            self.expected_present(voor, "VÓÓR (Jelly Leon, alle modules aan)")
            api = self.beheer(jl)  # snapshot meldde de beheerder opnieuw aan op hetzelfde toestel: oude token vervallen
            # e: uit en gegevens verwijderen
            self.uit_en_wissen(api)
            jl.stop()
            jl.terug(self.config)
            # f: koude kopie zonder pluginbundel, controles op de gestopte datamap
            shutil.copytree(self.config, self.kopie, symlinks=True)
            kopie_cache = self.work / "cache-stock"
            shutil.copytree(jl.cache, kopie_cache, symlinks=True)
            for slug, info in self.modules.items():
                db = self.kopie / "data" / "jelly-leon" / slug / f"{slug}.db"
                if "wis" in info:
                    # De wisactie dekt de tabellen uit de export; schemabeheer (bijv. qc_schema) blijft (TERUG_NAAR_STOCK.md).
                    rijen = tabellen(db) if db.exists() else {}
                    eigen = {t: rijen.get(t) for t in info["na_uit"]}
                    info["koud_buiten_export"] = {t: n for t, n in rijen.items() if t not in eigen and n}
                    r.add(f"e: module {slug} koud na de wisactie: tabellen uit de export leeg", bool(eigen)
                          and all(n == 0 for n in eigen.values()), f"{eigen}; buiten de export met rijen: {info['koud_buiten_export']}")
            naalden = pl.guid_vormen(weg_id)
            sporen = {**pl.ruwe_treffers(self.kopie / "data" / "jelly-leon", naalden),
                      **pl.ruwe_treffers(kopie_cache / "jelly-leon", naalden)}
            r.add("JLT-65: 0 GUID's van de verwijderde gebruiker in de module-opslag", not sporen, f"treffers {sporen}")
            logs = {p.name: p.read_text(encoding="utf-8", errors="replace") for p in (self.kopie / "log").glob("*") if p.is_file()}
            lek = [(("wachtwoord" if s == self.password else f"token {i}"), naam, regel[:300])
                   for i, s in enumerate(r.secrets) if s for naam, tekst in logs.items()
                   for regel in tekst.splitlines() if s in regel]
            upstream = [x for x in lek if is_upstream_afmelding(x[2])]
            eigen = [x for x in lek if x not in upstream]
            self.result["logs"] = {"upstream_afmelding_token": len(upstream), "overige_treffers": len(eigen)}
            r.add("JLT-65: geen wachtwoord of token in de serverlogs buiten het upstream-afmeldbericht", bool(logs) and not eigen,
                  f"{len(eigen)} treffers in {len(logs)} logbestanden: {eigen[:4]}; upstream SessionManager "
                  f"'Logging out access token' (stock-gedrag): {len(upstream)}")
            bundels = sorted((self.kopie / "plugins").glob("JellyLeon_*"))
            for b in bundels:
                shutil.rmtree(b)
            r.add("f: pluginbundel uit de koude kopie gehaald", True, ", ".join(p.name for p in bundels) or "geen losse bundel")
            if self.args.negatief:
                self.negatief()
            # restanten (bestanden en tabellen) tegen TERUG_NAAR_STOCK.md
            rest = plugin_restanten(bestanden(self.kopie), RESTANTEN_CONFIG) + \
                [f"cache/{p}" for p in plugin_restanten(bestanden(kopie_cache), RESTANTEN_CACHE)]
            vreemd = vreemde_tabellen(tabellen(self.kopie / "data" / "jellyfin.db"), stock_tabellen)
            self.result["restanten"] = {"gedocumenteerd": [p for p in bestanden(self.kopie) if PLUGIN_SPOOR.search(p)][:200],
                                        "ongedocumenteerd": rest, "vreemde_tabellen": vreemd}
            r.add("restanten: alleen gedocumenteerde plugin-bestanden en geen vreemde tabellen in jellyfin.db",
                  not rest and not vreemd, f"ongedocumenteerd {rest[:8]}; vreemde tabellen {vreemd}")
            # g-h: stock op de kopie; NA vóór het afspelen
            stock.start(self.kopie)
            r.add("f: stock-image start op de kopie zonder plugin", stock.info.get("Version") == self.args.expected_version,
                  f"versie {stock.info.get('Version')}")
            na = self.snapshot(stock)
            self.result["gebruikers_sha256"]["na"] = up.gebruikershashes(na)
            verschil = up.differences(voor, na)
            self.result["verschillen_voor_na"] = verschil
            r.add("g: VÓÓR = NA per gebruiker na terug naar stock", not verschil,
                  f"{len(verschil)} verschillen" + (": " + "; ".join(verschil[:8]) if verschil else ""))
            self.resume(stock, na, "NA stock")
            self.afspelen(stock)
            status, _, _ = Http(stock.url).ruw("GET", "/media/v1/modules")
            r.add("stock zonder plugin kent de pluginroutes niet", status == 404, f"GET /media/v1/modules → HTTP {status}")
            stock.stop()
            # i: mediamap
            media_na = self.media_hashes()
            self.result["media_sha256"].update(na=up.digest(media_na), bestanden_na=len(media_na))
            r.add("i: mediamap onaangeroerd (sha256 vóór = na)", bool(media_voor) and media_na == media_voor,
                  f"{len(media_voor)} bestanden")
        finally:
            jl.stop()
            stock.stop()
        return all(s["geslaagd"] for s in r.steps)

    def cleanup(self) -> bool:
        if self.config.exists():  # na een afgebroken run kan de datamap nog van 568 zijn
            ForkServer(self, self.args.image, "jellyleon").terug(self.config)
        return super().cleanup()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Terug naar stock met alle modules aan (JLT-61 c, JLT-65; Sim).")
    parser.add_argument("--image", required=True, help="jelly-leon-image (lokaal gebouwd)")
    parser.add_argument("--stock-image", default=up.STOCK_NEW_IMAGE, help="stock 12.x op digest")
    parser.add_argument("--expected-version", required=True, help="upstream-versie die beide servers moeten melden")
    parser.add_argument("--werkmap", default=None)
    parser.add_argument("--health-timeout", type=float, default=300)
    parser.add_argument("--scan-timeout", type=float, default=180)
    parser.add_argument("--negatief", choices=("hervatpunt", "restant"), default=None,
                        help="wijzigt in de kopie één hervatpunt of plant één ongedocumenteerd restant; verwacht exit 1")
    parser.add_argument("--report", type=Path)
    parser.add_argument("--opmerking", default="")
    parser.add_argument("--behoud-werkmap", dest="keep", action="store_true")
    args = parser.parse_args(argv)
    if "@sha256:" not in args.stock_image:
        print("FOUT: --stock-image moet op @sha256-digest staan", file=sys.stderr)
        return 3
    proef = Proef(args)
    gestart = up.utc_now()
    try:
        geslaagd = proef.run()
    except (RuntimeError, HttpFout, ValueError, subprocess.TimeoutExpired, OSError, KeyError, sqlite3.Error) as exc:
        proef.report.add("uitvoering", False, f"{type(exc).__name__}: {str(exc)[:400]}")
        geslaagd = False
    document = {
        "schema": "jelly-leon/terug-naar-stock/1",
        "soort": "Sim-getest (Docker op de ontwikkelmachine; kopie van de datamap i.p.v. ZFS-snapshot; geen NAS)",
        "images": {"jelly_leon": args.image, "stock_12x": args.stock_image}, "negatief": args.negatief,
        "opmerking": args.opmerking, "gestart": gestart, "klaar": up.utc_now(), "geslaagd": geslaagd,
        "stappen": proef.report.steps, "modules": proef.modules,
        "gebruikers_sha256": proef.result.get("gebruikers_sha256", {}),
        "verschillen_voor_na": proef.result.get("verschillen_voor_na"),
        "media_sha256": proef.result.get("media_sha256", {}), "restanten": proef.result.get("restanten"),
    }
    if not args.keep:
        proef.cleanup()
    tekst = proef.report.redact(json.dumps(document, indent=1, ensure_ascii=False, default=str))
    if args.report:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(tekst + "\n", encoding="utf-8")
    ok = sum(s["geslaagd"] for s in proef.report.steps)
    print(f"RESULTAAT: {'GESLAAGD' if geslaagd else 'MISLUKT'} ({ok}/{len(proef.report.steps)})")
    return 0 if geslaagd else 1


if __name__ == "__main__":
    sys.exit(main())
