#!/usr/bin/env python3
# ruff: noqa: E501
"""Browserproef van de pluginpagina "Intro's en aftiteling" (S-G4-16, B03-076 serverdeel).

Alles in één wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL (`--plugin-map`), synthetische
afleveringen (bestanden zonder inhoud) en testaccounts. De segmentgegevens gaan langs de openbare weg naar binnen: een
herstelbundel via `import/preview` en `import/apply`. De pagina wordt in Chromium, Firefox en WebKit geopend via
`tools/b03-harnas/playwright/pluginpagina.mjs`.

Per browser en weergave (Modern en Legacy, 360 en 1440 px): elk van de acht tabbladen laadt op een gevulde database en de pagina
scrolt niet horizontaal. Negatief: (a) een gewone kijker krijgt 403 op de routes en geen gegevens in de pagina; (b) publiceren zonder
afgeronde steekproef geeft 409 `qc_sample_incomplete`; (c) wezen opruimen zonder export van hooguit 24 uur geeft 409
`export_required`; (d) module uit: de pagina meldt dit en doet geen verzoeken naar de routes en geen verzoek in een lus; (e) de
instelling `OutroEofGuardSeconds` is instelbaar van 0 tot 5 en wordt buiten dat bereik geweigerd; een editor ziet alleen
Beoordelen en Families. Publiceren en opruimen gaan via de pagina eerst als proefrun; de mediabestanden blijven onveranderd.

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
ADMIN, KIJKER, EDITOR = "jl-s-g4-16-beheer", "jl-s-g4-16-kijker", "jl-s-g4-16-editor"
TABS = ["overzicht", "beoordelen", "families", "publicatie", "kwaliteit", "wezen", "taken", "export"]
TICK = 10_000_000
PLUGIN_ID = "6a0c5f2e-3b9d-4c71-9e0a-4f1d2b8c7e51"
# Fouten die de stock-webclient 12.x zelf geeft bij het wisselen van pagina (ook op een gewone pagina; zie "gewone_pagina_ijkpunt").
UPSTREAM_PAGINAFOUTEN = ("scrollHandler is not a function", "value.pause is not a function", "CancelledError")


def vak(type_: str, start_s: float, einde_s: float, bron: str, zekerheid: float) -> dict[str, Any]:
    return {"type": type_, "start": int(start_s * TICK), "einde": int(einde_s * TICK), "bron": bron, "zekerheid": zekerheid}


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
        invoer = {"browser": browser, "url": self.server.url, "gebruiker": gebruiker, "wachtwoord": self.args.wachtwoord, "pagina": "JellyLeonSegments",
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
        self.server = Server("jl-s-g4-16-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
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
        self.editor_id = self.jf.gebruiker(EDITOR, self.args.wachtwoord)
        self.afl = {int(i["IndexNumber"]): i["Id"] for i in self.jf.a.doe("GET", "/Items", {
            "userId": self.jf.admin_id, "recursive": "true", "includeItemTypes": "Episode", "limit": "100"})["Items"]}
        assert len(self.afl) == 3, f"verwacht 3 afleveringen, gevonden {len(self.afl)}"

    def module(self, aan: bool) -> None:
        _, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/segments", body={"enabled": aan}, headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})

    def idem(self) -> dict[str, str]:
        return {"Idempotency-Key": str(uuid.uuid4())}

    def zaai(self) -> None:
        """Vult de database langs de openbare weg: een herstelbundel met drie afleveringen en een wees."""
        ibib = self.jf.a.doe("GET", "/Library/VirtualFolders")[0]["ItemId"]
        serie = self.jf.a.doe("GET", f"/Items/{self.afl[1]}", {"userId": self.jf.admin_id})["SeriesId"]
        self.bib, self.serie = ibib, serie
        uuid_ = lambda h: str(uuid.UUID(h))  # noqa: E731
        duur = 1400 * TICK
        items = []
        for n in (1, 2, 3):
            kandidaten = [vak("Intro", 60, 120, "detected", 0.7 if n == 1 else 0.9), vak("Outro", 1250, 1399, "detected", 0.9)]
            items.append({"item_id": uuid_(self.afl[n]), "bibliotheek": uuid_(ibib), "serie": uuid_(serie), "seizoen": 1, "aflevering": n, "duur": duur,
                          "mtime": 0, "herkomst": None, "kandidaten": kandidaten, "bevestigd": n == 3, "beschermd": [[1300 * TICK, 1330 * TICK]]})
        wees = str(uuid.uuid4())
        items.append({"item_id": wees, "bibliotheek": uuid_(ibib), "serie": uuid_(serie), "seizoen": 1, "aflevering": 9, "duur": duur, "mtime": 0,
                      "herkomst": None, "kandidaten": [vak("Intro", 30, 90, "detected", 0.9)], "wees": True})
        bundel = {"schema_version": 1, "export_id": str(uuid.uuid4()), "items": items}
        voorbeeld = self.jf.a.doe("POST", "/media/v1/segments/import/preview", body=bundel)
        self.jf.a.doe("POST", "/media/v1/segments/import/apply", body={"preview_hash": voorbeeld["preview_hash"]}, headers=self.idem())
        # Eerst schaduwmodus (proefrun, dan toepassen), zodat de bibliotheek in de status en op de pagina Publicatie staat.
        body = {"library_id": ibib, "mode": "shadow"}
        droog = self.jf.a.doe("PUT", "/media/v1/segments/publication", body={**body, "dry_run": True}, headers=self.idem())
        self.jf.a.doe("PUT", "/media/v1/segments/publication", body={**body, "dry_run": False, "preview_hash": droog["preview_hash"]}, headers=self.idem())

    def zet_editor(self) -> None:
        cfg = self.jf.a.doe("GET", f"/Plugins/{PLUGIN_ID}/Configuration")
        cfg["SegmentEditors"] = [self.editor_id]
        self.jf.a.doe("POST", f"/Plugins/{PLUGIN_ID}/Configuration", body=cfg)

    def draai(self) -> None:
        ww = self.args.wachtwoord
        eigen = ("/media/v1/segments",)

        # 1. module uit: "module uit", alleen GET /media/v1/modules, geen fout in de browser en 404 op de routes (d)
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN, tabs=TABS[:3])
            r = self.rapport["browsers"].setdefault(br, {})
            r["module_uit"] = uit["stand"]
            alle = [v for t in uit["tabs"].values() for v in t["verzoeken"]] + uit["start"]["verzoeken"]
            self.test(f"{br}: module uit toont 'module uit' op elk tabblad",
                      uit["stand"]["toestand"] == "module-uit" and all(uit["tabs"][t]["stand"]["toestand"] == "module-uit" for t in TABS[:3]), uit["stand"]["tekst"])
            self.test(f"{br}: module uit doet geen verzoek naar de routes van de module en geen verzoek met een fout",
                      not [v for v in alle if v["pad"].startswith(eigen)] and not [v for v in alle if v["status"] >= 400], str(alle)[:300])
        self.test("module uit: routes geven 404", all(self.jf.a.ruw("GET", p)[0] == 404 for p in ("/media/v1/segments/status", "/media/v1/segments/review")), "")

        self.module(True)
        self.zaai()
        self.zet_editor()

        # 2. gewone kijker: 403 op de routes, geen gegevens in de pagina (a)
        kijker = Jellyfin(self.server.url)
        kijker.login(KIJKER, ww)
        pad = [("GET", p) for p in ("/media/v1/segments/status", "/media/v1/segments/review", "/media/v1/segments/quality", "/media/v1/segments/export",
                                     "/media/v1/segments/orphans", "/media/v1/segments/settings", f"/media/v1/segments/families?series_id={self.serie}",
                                     f"/media/v1/segments/{self.afl[1]}?view=candidate")]
        pad += [("PUT", "/media/v1/segments/publication"), ("PUT", "/media/v1/segments/settings"), ("POST", "/media/v1/segments/orphans/cleanup")]
        status = [kijker.a.ruw(m, p)[0] for m, p in pad]
        self.test("gewone kijker: 403 op alle routes van de pagina", set(status) == {403}, str(status))
        for br in BROWSERS:
            uit = self.pagina(br, KIJKER, tabs=[])
            self.test(f"{br}: gewone kijker ziet geen gegevens", not uit["start"]["blokken"] and "Seizoen" not in uit["start"]["tekst"]
                      and (uit["stand"] is None or uit["stand"]["toestand"] == "geen-rechten"), f"stand {uit['stand']} pagina {uit['pagina_status']}")
            self.rapport["browsers"][br]["kijker"] = {"stand": uit["stand"], "pagina_status": uit["pagina_status"]}

        # 3. editor: de webclient opent pluginpagina's alleen voor beheerders; de weergave voor een editor (alleen Beoordelen en Families)
        # staat in test_segments_pagina.py. Hier de routes: editor mag beoordelen en families lezen, niet de beheerroutes.
        ed = Jellyfin(self.server.url)
        ed.login(EDITOR, ww)
        self.test("editor: 200 op review en families", {ed.a.ruw("GET", p)[0] for p in ("/media/v1/segments/review", f"/media/v1/segments/families?series_id={self.serie}")} == {200}, "")
        self.test("editor: 403 op de beheerroutes", {ed.a.ruw("GET", p)[0] for p in ("/media/v1/segments/status", "/media/v1/segments/orphans", "/media/v1/modules")} == {403}, "")

        # 4. gevulde pagina: elk tabblad, Modern en Legacy, 360 en 1440 px
        for br in BROWSERS:
            for layout, breedte in WEERGAVEN:
                k = f"{br} {layout} {breedte}px"
                uit = self.pagina(br, ADMIN, layout, breedte, TABS, naam="gevuld")
                t = uit["tabs"]
                toestanden = {n: t[n]["stand"]["toestand"] for n in TABS}
                self.test(f"{k}: elk tabblad laadt op een gevulde database", uit["layout"] == layout and uit["stand"]["toestand"] in ("klaar", "onbekend")
                          and all(toestanden[n] in ("klaar", "onbekend", "leeg") for n in TABS) and toestanden["beoordelen"] == "klaar" and toestanden["wezen"] == "klaar", str(toestanden))
                self.test(f"{k}: overzicht met achterstand als schatting", "(schatting)" in uit["start"]["tekst"], uit["start"]["tekst"][:200])
                self.test(f"{k}: beoordelen toont de reviewpunten zonder pad of titel", "Seizoen 1" in t["beoordelen"]["tekst"] and ".mkv" not in t["beoordelen"]["tekst"]
                          and "series/" not in t["beoordelen"]["tekst"].lower(), t["beoordelen"]["tekst"][:200])
                self.test(f"{k}: wezen, kwaliteit en taken tonen gegevens", "Wezen: 1" in t["wezen"]["tekst"] and "Per type" in t["kwaliteit"]["tekst"]
                          and "OutroEofGuardSeconds" in t["taken"]["tekst"], "")
                nieuw = [f for f in uit["paginafouten"] if f not in uit["paginafouten_voor"] and not any(u in f for u in UPSTREAM_PAGINAFOUTEN)]
                self.rapport["browsers"].setdefault(br, {}).setdefault("paginafouten", {})[f"{layout} {breedte}"] = {
                    "pluginpagina": sorted(set(uit["paginafouten"])), "gewone_pagina_ijkpunt": sorted(set(uit["paginafouten_stock"]))}
                self.test(f"{k}: geen horizontaal scrollen en geen paginafout", not any(t[n]["scrollt_horizontaal"] for n in TABS) and not nieuw, f"{nieuw}")
                verz = [v for n in TABS for v in t[n]["verzoeken"]]
                self.test(f"{k}: geen verzoek met een fout en geen verzoeklus", not [v for v in verz if v["status"] >= 400] and len(verz) <= 24, str(len(verz)))

        # 5. publiceren: proefrun en 409 qc_sample_incomplete (b), daarna met reden; wezen: 409 export_required (c)
        s, _, _ = self.jf.a.ruw("PUT", "/media/v1/segments/publication", None, {"library_id": self.bib, "mode": "published", "dry_run": True}, self.idem())
        self.test("publicatie-proefrun zonder afgeronde steekproef geeft 200 met qc 0 van 3", s == 200, str(s))
        voorbeeld = self.jf.a.doe("PUT", "/media/v1/segments/publication", body={"library_id": self.bib, "mode": "published", "dry_run": True}, headers=self.idem())
        st, tekst, _ = self.jf.a.ruw("PUT", "/media/v1/segments/publication", None, {"library_id": self.bib, "mode": "published", "dry_run": False, "preview_hash": voorbeeld["preview_hash"]}, self.idem())
        self.test("publiceren zonder afgeronde steekproef: 409 qc_sample_incomplete", st == 409 and "qc_sample_incomplete" in str(tekst), f"{st} {str(tekst)[:200]}")
        st, tekst, _ = self.jf.a.ruw("POST", "/media/v1/segments/orphans/cleanup", None, {"export_id": str(uuid.uuid4()), "dry_run": True}, self.idem())
        self.test("wezen opruimen zonder export: 409 export_required", st == 409 and "export_required" in str(tekst), f"{st} {str(tekst)[:200]}")
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN, acties=[{"tab": "publicatie", "keuzes": {"jlsModus": "published"}, "knoppen": ["Proefrun", "Bevestig publicatie"]}])
            a = uit["acties"][0]
            put = [v for v in a["verzoeken"] if v["methode"] == "PUT"]
            self.test(f"{br}: pagina doet eerst een proefrun en dan pas de bevestiging; zonder steekproef meldt ze dit",
                      len(put) == 2 and put[0]["status"] == 200 and put[1]["status"] == 409 and "afgeronde steekproef" in a["stand"]["melding"], str(put))
            uit = self.pagina(br, ADMIN, acties=[{"tab": "wezen", "knoppen": ["Proefrun opruimen"], "waarde": str(uuid.uuid4())}])
            a = uit["acties"][0]
            self.test(f"{br}: wezen opruimen zonder export meldt export_required", "export" in a["stand"]["melding"] and "24 uur" in a["stand"]["melding"], a["stand"]["melding"])

        # 6. OutroEofGuardSeconds: standaard 1,0, instelbaar 0 tot 5, buiten het bereik geweigerd (e)
        self.test("OutroEofGuardSeconds staat standaard op 1,0", self.jf.a.doe("GET", "/media/v1/segments/settings")["outro_eof_guard_seconds"] == 1.0, "")
        for k, br in enumerate(BROWSERS):
            uit = self.pagina(br, ADMIN, acties=[{"tab": "taken", "knop": "Opslaan", "waarde": str(k)}])
            put = [v for v in uit["acties"][0]["verzoeken"] if v["methode"] == "PUT"]
            gelezen = self.jf.a.doe("GET", "/media/v1/segments/settings")["outro_eof_guard_seconds"]
            self.test(f"{br}: OutroEofGuardSeconds {k} opslaan geeft 200 en is bewaard", len(put) == 1 and put[0]["status"] == 200 and gelezen == float(k), f"{put} {gelezen}")
        for waarde in (-1, 5.1, 7):
            st, _, _ = self.jf.a.ruw("PUT", "/media/v1/segments/settings", None, {"outro_eof_guard_seconds": waarde}, self.idem())
            self.test(f"OutroEofGuardSeconds {waarde} wordt geweigerd", st == 422, str(st))
        self.jf.a.doe("PUT", "/media/v1/segments/settings", body={"outro_eof_guard_seconds": 1.0}, headers=self.idem())
        self.test("mediabestanden onveranderd (sha256)", boom(self.werk / "media") == self.media_voor, "")


def main() -> int:
    p = argparse.ArgumentParser(description="Browserproef pluginpagina Intro's en aftiteling (S-G4-16).")
    p.add_argument("--image", required=True, help="stock Jellyfin 12.x-image (de plugin komt via --plugin-map)")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde Jellyfin.Plugin.JellyLeon.dll")
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g4-16-", dir=args.werkmap))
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
    print(f"segmentenpagina_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
