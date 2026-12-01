#!/usr/bin/env python3
"""Browserproef van de pluginpagina "Metadata-suggesties" (S-G3-29, B03-006 schermdeel).

Alles in één wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL (`--plugin-map`), synthetische
afleveringen (bestanden zonder inhoud) en testaccounts. De suggesties ontstaan langs de echte weg: een beheerder legt een waarde
vast, verandert die in Jellyfin en leest het item opnieuw. De pagina wordt in Chromium, Firefox en WebKit geopend via
`tools/b03-harnas/playwright/pluginpagina.mjs`.

Per browser: (1) module uit -> "module uit" en geen enkel verzoek naar /media/v1/metadata; (2) module aan en leeg -> "leeg";
(3) niet-beheerder -> "geen rechten", geen gegevens in de pagina en 403 op elke route; (4) gevulde pagina met drie suggesties
(eigen wijziging, geen eigen wijziging, afleveringskoppeling); (5) aannemen en afwijzen werken, en een afgewezen of aangenomen
suggestie verandert niets aan het Jellyfin-item, de kijkgegevens of de mediabestanden.

Dit is een simulatie: geen echte NAS, Emby of accounts. Exitcode 0 = alles geslaagd.
"""
from __future__ import annotations

import argparse
import hashlib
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

from b03h.jfapi import Http, HttpFout, Jellyfin  # noqa: E402
from plugin_proef import PLUGIN_DLL, Server  # noqa: E402

NODE_SCRIPT = REPO / "tools" / "b03-harnas" / "playwright" / "pluginpagina.mjs"
BROWSERS = ("chromium", "firefox", "webkit")
ADMIN, KIJKER = "jl-s-g3-29-beheer", "jl-s-g3-29-kijker"
SERIE = "Testserie (2020)"


def maak_media(media: Path, aantal: int) -> None:
    for n in range(1, aantal + 1):
        bestand = media / "series" / SERIE / "Season 01" / f"Testserie S01E{n:02d}.mkv"
        bestand.parent.mkdir(parents=True, exist_ok=True)
        bestand.write_bytes(b"geen echte media " + str(n).encode())


def boom(wortel: Path) -> dict[str, str]:
    return {p.relative_to(wortel).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(wortel.rglob("*")) if p.is_file()}


class Proef:
    def __init__(self, werk: Path, args: argparse.Namespace) -> None:
        self.werk, self.args = werk, args
        self.resultaten: list[tuple[str, bool, str]] = []
        self.rapport: dict[str, Any] = {"browsers": {}}

    def test(self, naam: str, ok: bool, detail: str = "") -> bool:
        self.resultaten.append((naam, bool(ok), detail))
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {detail[:300]}", flush=True)
        return bool(ok)

    def pagina(self, browser: str, gebruiker: str, wachtwoord: str, acties: list[dict[str, Any]] | None = None,
               naam: str = "", breedte: int = 1440) -> dict[str, Any]:
        invoer = {"browser": browser, "url": self.server.url, "gebruiker": gebruiker, "wachtwoord": wachtwoord,
                  "acties": acties or [], "breedte": breedte}
        if naam:
            invoer["schermfoto"] = str(self.werk / f"{naam}-{browser}.png")
        uit = subprocess.run(["node", str(NODE_SCRIPT), "-"], input=json.dumps(invoer), capture_output=True, text=True,
                             timeout=240, check=False)
        if uit.returncode != 0:
            raise RuntimeError(f"pluginpagina.mjs ({browser}) faalde: {uit.stderr[-600:]}")
        return json.loads(uit.stdout.strip().splitlines()[-1])

    # ------------------------------------------------------------------ server en zaaien
    def start(self) -> None:
        media = self.werk / "media"
        maak_media(media, 12)
        self.media_voor = boom(media)
        # De geheimenmap van de plugin vereist uid 568 (InternalWriteScope.EisBeslotenMap): de server draait als 568.
        self.server = Server("jl-s-g3-29-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
        # De plugin weigert een datamap met schrijfrechten voor groep of anderen (JlPaths): eerst de map, dan de rechten.
        self.server.config.mkdir(parents=True, exist_ok=True)
        self.server.config.chmod(0o700)
        doel = self.server.config / "plugins" / "JellyLeon_0.1.0.0"
        doel.mkdir(parents=True, exist_ok=True)
        for map_ in (doel.parent, doel):
            map_.chmod(0o755)  # onafhankelijk van de umask van de aanroeper
        shutil.copy2(self.args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
        (self.server.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.eigenaar("568:568")
        self.server.start()
        self.jf = Jellyfin(self.server.url)
        self.jf.wizard(ADMIN, self.args.wachtwoord)
        self.jf.bibliotheek("Series", "tvshows", ["/media/series"])
        self.jf.scan()
        self.kijker = self.jf.gebruiker(KIJKER, self.args.wachtwoord)
        self.afl = {int(i["IndexNumber"]): i["Id"] for i in self.jf.a.doe("GET", "/Items", {
            "userId": self.jf.admin_id, "recursive": "true", "includeItemTypes": "Episode", "limit": "100"})["Items"]}
        assert len(self.afl) == 12, f"verwacht 12 afleveringen, gevonden {len(self.afl)}"

    def eigenaar(self, wie: str) -> None:
        """Zet de eigenaar van de datamap via een wegwerpcontainer van dezelfde image (geen sudo, geen netwerk)."""
        subprocess.run(["docker", "run", "--rm", "--network", "none", "--user", "0:0", "--entrypoint", "/bin/chown",
                        "-v", f"{self.server.map}:/w", self.args.image, "-R", wie, "/w"], check=True, capture_output=True, timeout=300)

    def jl(self, methode: str, pad: str, body: Any = None, verwacht: tuple[int, ...] = (200,), http: Http | None = None) -> Any:
        kop = {"Idempotency-Key": str(uuid.uuid4())} if methode != "GET" else {}
        return (http or self.jf.a).doe(methode, pad, body=body, verwacht=verwacht, headers=kop)

    def module(self, aan: bool) -> None:
        status, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/metadata", body={"enabled": aan},
                      headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})

    def bewerk(self, item: str, **velden: Any) -> None:
        dto = self.jf.a.doe("GET", f"/Items/{item}", {"userId": self.jf.admin_id})
        for naam, waarde in velden.items():
            if naam == "ProviderIds":
                dto["ProviderIds"] = {**dto.get("ProviderIds", {}), **waarde}
            else:
                dto[naam] = waarde
        self.jf.a.doe("POST", f"/Items/{item}", body=dto, verwacht=(200, 204))

    def lees(self, item: str) -> dict[str, Any]:
        return self.jl("GET", f"/media/v1/metadata/items/{item}")

    def zaai(self, k: int) -> dict[str, str]:
        """Drie suggesties voor browser k: eigen wijziging (a), geen eigen wijziging (b), afleveringskoppeling (c)."""
        a, b, c = self.afl[3 * k + 1], self.afl[3 * k + 2], self.afl[3 * k + 3]
        for item, provider, eerst in ((a, "Tvdb", f"1{k}1"), (b, "Anidb", f"2{k}1")):
            self.bewerk(item, ProviderIds={provider: eerst})
            self.lees(item)
        self.jl("POST", f"/media/v1/metadata/items/{a}/corrections", {"field": "provider:Tvdb", "value": f"9{k}9", "reason": "Testcorrectie."})
        self.lees(c)
        self.bewerk(a, ProviderIds={"Tvdb": f"1{k}2"})
        self.bewerk(b, ProviderIds={"Anidb": f"2{k}2"})
        self.bewerk(c, IndexNumber=40 + k)
        for item in (a, b, c):
            self.lees(item)
        return {"a": a, "b": b, "c": c}

    def momentopname(self, items: list[str]) -> dict[str, Any]:
        uit = {}
        for i in items:
            d = self.jf.a.doe("GET", f"/Items/{i}", {"userId": self.jf.admin_id})
            uit[i] = {"ProviderIds": d.get("ProviderIds"), "IndexNumber": d.get("IndexNumber"), "Played": d["UserData"].get("Played")}
        return uit

    # ------------------------------------------------------------------ scenario
    def draai(self) -> None:
        ww = self.args.wachtwoord
        routes = ["/media/v1/metadata/conflicts", f"/media/v1/metadata/items/{self.afl[1]}"]
        for br in BROWSERS:
            r = self.rapport["browsers"].setdefault(br, {})
            uit = self.pagina(br, ADMIN, ww, naam="module-uit")
            r["module_uit"] = uit["stand"]
            meta = [v for v in uit["verzoeken"] if v["pad"].startswith("/media/v1/metadata")]
            fouten = [v for v in uit["verzoeken"] if v["status"] >= 400]
            stand = uit["stand"] or {"toestand": "geen pagina", "tekst": f"pagina niet getoond: {uit}"}
            self.test(f"{br}: module uit toont 'module uit'",
                      stand["toestand"] == "module-uit" and "staat uit" in stand["tekst"], stand["tekst"])
            self.test(f"{br}: module uit doet geen verzoek naar de metadataroutes en geen verzoek met een fout",
                      not meta and not fouten, f"{uit['verzoeken']}")
        # Dezelfde routes geven bij uitgeschakelde module 404 (Z-19).
        self.test("module uit: routes geven 404", all(self.jf.a.ruw("GET", p)[0] == 404 for p in routes), "")

        self.module(True)
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN, ww, naam="leeg")
            self.test(f"{br}: lege lijst toont 'leeg'", uit["stand"]["toestand"] == "leeg" and not uit["kaarten"], uit["stand"]["tekst"])

        # Niet-beheerder: elke route geeft 403 en de pagina toont geen gegevens (zie 'pagina_status' in het rapport).
        kijker = Jellyfin(self.server.url)
        kijker.login(KIJKER, ww)
        status = [kijker.a.ruw("GET", p)[0] for p in routes]
        status.append(kijker.a.ruw("POST", "/media/v1/metadata/conflicts/1/resolve", {"decision": "accept_observed"})[0])
        self.test("niet-beheerder: 403 op alle metadataroutes", set(status) == {403}, str(status))

        for k, br in enumerate(BROWSERS):
            items = self.zaai(k)
            alle = list(items.values())
            voor = self.momentopname(alle)
            uit = self.pagina(br, KIJKER, ww, naam="geen-rechten")
            self.rapport["browsers"][br]["niet_beheerder"] = {
                "stand": uit["stand"], "pagina_status": uit["pagina_status"], "adres": uit["adres_na_laden"]}
            self.test(f"{br}: niet-beheerder ziet geen suggesties",
                      not uit["kaarten"] and (uit["stand"] is None or uit["stand"]["toestand"] in ("geen-rechten",)),
                      f"stand {uit['stand']}, adres {uit['adres_na_laden']}, paginastatus {uit['pagina_status']}")

            uit = self.pagina(br, ADMIN, ww, naam="gevuld", breedte=360 if br == "webkit" else 1440)
            tekst = "\n".join(uit["kaarten"])
            self.test(f"{br}: gevulde pagina toont drie suggesties met bron en zekerheid",
                      uit["stand"]["toestand"] == "klaar" and len(uit["kaarten"]) == 3
                      and "eigen (beheerder)" in tekst and "server (nieuwe waarneming)" in tekst and "50%" in tekst and "100%" in tekst,
                      uit["stand"]["tekst"])
            self.test(f"{br}: eigen wijziging gemarkeerd, afleveringskoppeling leesbaar",
                      sum("eigen (beheerder)" in t for t in uit["kaarten"]) == 1 and f"aflevering {40 + k}" in tekst, "")

            acties = [{"kaart": items["a"][:8], "knop": "Aannemen", "bevestig": True}, {"kaart": items["a"][:8], "knop": "Bevestig"},
                      {"kaart": items["b"][:8], "knop": "Afwijzen"}, {"kaart": items["c"][:8], "knop": "Afwijzen"}]
            uit = self.pagina(br, ADMIN, ww, acties)
            self.rapport["browsers"][br]["acties"] = [{k2: v for k2, v in a.items() if k2 != "stand"} for a in uit["acties"]]
            self.test(f"{br}: aannemen en afwijzen halen de kaarten weg", [a["kaarten_over"] for a in uit["acties"]] == [3, 2, 1, 0],
                      str([a["kaarten_over"] for a in uit["acties"]]))
            na = self.momentopname(alle)
            self.test(f"{br}: afgewezen en aangenomen suggesties veranderen niets aan de Jellyfin-items of de kijkgegevens", na == voor, "")
            a_beeld, b_beeld, c_beeld = (self.lees(items[x]) for x in "abc")
            self.test(f"{br}: aangenomen suggestie laat de eigen wijziging vervallen",
                      not a_beeld["corrections"] and not a_beeld["conflicts"], str(a_beeld["corrections"]))
            self.test(f"{br}: afgewezen suggestie legt de huidige waarde vast als eigen wijziging",
                      [c["value"] for c in b_beeld["corrections"]] == [f"2{k}1"]
                      and [c["value"] for c in c_beeld["corrections"]] == [{"season": 1, "episode": 3 * k + 3, "absolute": None}],
                      f"{b_beeld['corrections']} {c_beeld['corrections']}")
            self.test(f"{br}: geen open conflicten meer", self.jl("GET", "/media/v1/metadata/conflicts")["items"] == [], "")

        self.test("mediabestanden onveranderd (sha256)", boom(self.werk / "media") == self.media_voor, "")


def main() -> int:
    p = argparse.ArgumentParser(description="Browserproef pluginpagina Metadata-suggesties (S-G3-29).")
    p.add_argument("--image", required=True, help="stock Jellyfin 12.x-image (de plugin komt via --plugin-map)")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde Jellyfin.Plugin.JellyLeon.dll")
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g3-29-", dir=args.werkmap))
    proef = Proef(werk, args)
    try:
        proef.start()
        proef.draai()
    except (HttpFout, RuntimeError, AssertionError) as fout:
        proef.test("proef zonder uitzondering", False, f"{type(fout).__name__}: {fout}")
    finally:
        srv = getattr(proef, "server", None)
        if srv is not None:
            srv.ruim_op()
            proef.eigenaar(f"{os.getuid()}:{os.getgid()}")
        if args.rapport:
            uitkomst = json.dumps({"resultaten": proef.resultaten, **proef.rapport}, indent=1, ensure_ascii=False)
            args.rapport.write_text(uitkomst, encoding="utf-8")
    ok = bool(proef.resultaten) and all(r[1] for r in proef.resultaten)
    print(f"metadatapagina_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
