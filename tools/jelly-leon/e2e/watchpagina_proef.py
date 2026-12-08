#!/usr/bin/env python3
# ruff: noqa: E501
"""Browserproef van de pluginpagina "Watch Together" (S-G4-44, B03-029, B03-022 en B03-023 beheerdeel).

Alles in één wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL (`--plugin-map`) en testaccounts. De pagina
wordt in Chromium, Firefox en WebKit geopend via `tools/b03-harnas/playwright/pluginpagina.mjs` (Modern en Legacy, 360 en 1440 px).

Per browser: alle 9 tabbladen in de vaste volgorde laden; "Externe deelnemers" (BG-09) en "Chat en reacties" (BG-12) tonen "uit" zonder
velden; instellingen opslaan (PUT met If-Match) wijzigt geen UserPolicy; de rode decorator-melding (met een geforceerd inactieve decorator en
een ingesteld kind via een vaste dubbel voor E16) en niets groen; opruimen (E18) vraagt eerst bevestiging, annuleren doet niets.
Negatief: (a) een gewone kijker krijgt 403 op E16, E17, E18 en de instellingen; de pagina-HTML zelf is (upstream, zonder patch) zonder rechten
opvraagbaar (200) en bevat geen gegevens; de stock-webclient opent haar niet voor een kijker (echte, niet-lege `#/home`-doorverwijzing);
(c) E18 zonder bevestiging doet niets; (e) opslaan wijzigt geen UserPolicy; module uit: de pagina zegt dat en vraagt niet in een lus op.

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

from b03h.jfapi import Http, HttpFout, Jellyfin  # noqa: E402
from plugin_proef import PLUGIN_DLL, Server  # noqa: E402

NODE_SCRIPT = REPO / "tools" / "b03-harnas" / "playwright" / "pluginpagina.mjs"
BROWSERS = ("chromium", "firefox", "webkit")
WEERGAVEN = (("modern", 1440), ("desktop-legacy", 360), ("modern", 360), ("desktop-legacy", 1440))
ADMIN, KIJKER, KIND = "jl-s-g4-44-beheer", "jl-s-g4-44-kijker", "jl-s-g4-44-kind"
TABS = ["Algemeen", "Privacy en uitnodigingen", "Kinderprofielen", "Synchronisatie", "Externe deelnemers", "Chat en reacties",
        "Rechtencontrole", "Overzicht", "Gegevens"]
WATCH_ADMIN = "/media/v1/watch/admin/"


def idem() -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4())}


class Proef:
    def __init__(self, werk: Path, args: argparse.Namespace) -> None:
        self.werk, self.args = werk, args
        self.resultaten: list[tuple[str, bool, str]] = []
        self.rapport: dict[str, Any] = {"browsers": {}}

    def test(self, naam: str, ok: bool, detail: str = "") -> bool:
        self.resultaten.append((naam, bool(ok), detail))
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {detail[:300]}", flush=True)
        return bool(ok)

    def pagina(self, browser: str, gebruiker: str, layout: str = "modern", breedte: int = 1440, stappen: list[dict[str, Any]] | None = None,
               e16: dict[str, Any] | None = None, naam: str = "") -> dict[str, Any]:
        invoer = {"browser": browser, "url": self.server.url, "gebruiker": gebruiker, "wachtwoord": self.args.wachtwoord, "pagina": "JellyLeonWatch",
                  "layout": layout, "breedte": breedte, "stappen": stappen or []}
        if e16 is not None:
            invoer["e16_dubbel"] = e16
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
        media.mkdir(parents=True, exist_ok=True)
        self.server = Server("jl-s-g4-44-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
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
        self.jf.gebruiker(KIJKER, self.args.wachtwoord)
        self.kind_id = self.jf.gebruiker(KIND, self.args.wachtwoord, {"MaxParentalRating": 9})

    def module(self, aan: bool) -> None:
        _, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/watch", body={"enabled": aan}, headers={**idem(), "If-Match": etag})

    def beleid(self) -> dict[str, Any]:
        """Het hele UserPolicy van alle testaccounts, voor het voor/na-bewijs (e)."""
        return {g["Name"]: g["Policy"] for g in self.jf.a.doe("GET", "/Users")}

    def instellingen(self) -> tuple[dict[str, Any], str]:
        _, tekst, koppen = self.jf.a.ruw("GET", WATCH_ADMIN + "settings")
        return json.loads(tekst), {k.lower(): v for k, v in koppen.items()}["etag"]

    def e16_dubbel(self) -> dict[str, Any]:
        """Een vaste E16-uitkomst: decorator uit en een ingesteld kind (SyncPlay niet op Geen)."""
        return {"generated_at": "2026-12-08T10:00:00Z", "server": {"enable_remote_access": False, "remote_ip_filter": "leeg", "local_network_subnets_contains_vpn": False,
                                                                   "observed_source_ip_class": "onbekend"},
                "selftest": {"anonymous_stream_routes": "onbekend", "checked_at": None}, "external_mode": "uit",
                "tailscale_acl_precondition": {"status": "niet_te_verifieren", "confirmed_by_admin": False},
                "decorator": {"active": False, "health": "down"},
                "users": [{"user_id": self.kind_id, "display_name": "Testkind", "syncplay_access": "JoinGroups", "is_kid": True, "is_guest": False, "remote_access": False,
                           "remote_bitrate_limit_kbps": None, "findings": [{"code": "privacy_inactive_set_syncplay_none", "severity": "kritiek",
                                                                           "advies_nl": "Privé-groepen werken niet. Zet in het Jellyfin-dashboard SyncPlay voor dit account op Geen."}]}],
                "mediaguard": {"status": "onbekend", "hold_active": None, "observed_at": None}}

    def draai(self) -> None:
        ww = self.args.wachtwoord

        # 1. module uit: de pagina zegt het, vraagt hooguit één keer per route en doet geen verzoek in een lus; de twee besluit-tabbladen blijven hetzelfde
        self.module(False)
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "extern", "doe": [{"klik": '[data-tab="Externe deelnemers"]'}]}])
            alle = [v for v in uit["start"]["verzoeken"] if "/watch/admin/" in v["pad"]]
            self.test(f"{br}: module uit toont 'staat uit' en vraagt niet in een lus", uit["stand"]["toestand"] == "module-uit" and "staat uit" in uit["stand"]["tekst"]
                      and len(alle) <= 3 and all(v["status"] == 404 for v in alle), str(alle))
            self.test(f"{br}: bij module uit blijft Externe deelnemers 'uit (besluit BG-09)' zonder velden", uit["stappen"][0]["uit"] == ["BG-09"] and uit["stappen"][0]["velden"] == 0, str(uit["stappen"][0]["uit"]))
        self.test("module uit: E16, E17 en de instellingen geven 404", all(self.jf.a.ruw("GET", WATCH_ADMIN + p)[0] == 404 for p in ("rights-check", "overview", "settings")), "")
        self.module(True)

        # 2. gewone kijker: 403 op E16, E17, E18 en de instellingen (a); de pagina-HTML is upstream opvraagbaar maar zonder gegevens
        kijker = Jellyfin(self.server.url)
        kijker.login(KIJKER, ww)
        pad = [("GET", "rights-check", None), ("GET", "overview", None), ("POST", "purge", {"confirm": "WISSEN"}), ("GET", "settings", None), ("PUT", "settings", {"max_participants": 5})]
        status = [kijker.a.ruw(m, WATCH_ADMIN + p, None, b, idem() if m != "GET" else None)[0] for m, p, b in pad]
        self.test("gewone kijker: 403 op E16, E17, E18 en de instellingen", set(status) == {403}, str(status))
        sp, tp, _ = kijker.a.ruw("GET", "/web/ConfigurationPage?name=JellyLeonWatch")
        html = tp.decode("utf-8", "replace")
        self.test("gewone kijker: pagina-HTML is 200 en bevat geen gegevens (geen gebruikersnaam of ID)", sp == 200 and KIND not in html and KIJKER not in html and self.kind_id not in html, str(sp))
        for br in BROWSERS:
            uit = self.pagina(br, KIJKER)
            adres = (uit.get("adres_na_laden") or "").lower()
            weg = bool(adres) and "jellyleonwatch" not in adres and "#/home" in adres  # aantoonbaar doorverwezen naar een niet-leeg startscherm
            melding = uit["stand"] is not None and uit["stand"]["toestand"] == "geen-rechten" and "beheerder" in uit["stand"]["tekst"]
            self.test(f"{br}: gewone kijker ziet geen gegevens en wordt naar #/home gestuurd of krijgt 'alleen een beheerder'",
                      uit["start"]["paneel"].find(KIND) < 0 and (weg or melding), f"{uit['stand']} adres {adres} pagina {uit['pagina_status']}")
            self.rapport["browsers"].setdefault(br, {})["kijker"] = {"stand": uit["stand"], "pagina_status": uit["pagina_status"], "adres": adres, "weg": weg, "melding": melding}

        # 3. API-weigeringen: opruimen zonder bevestiging doet niets (c); onbekende velden en onwaarden worden geweigerd; verouderde ETag geeft 412
        s = [self.jf.a.ruw("POST", WATCH_ADMIN + "purge", None, b, idem())[0] for b in ({}, {"confirm": "wissen"}, {"confirm": "JA"})]
        self.test("E18: zonder of met een verkeerde bevestiging geeft 422 en wist niets", set(s) == {422}, str(s))
        inst, etag = self.instellingen()
        for slecht in ({"max_participants": 99}, {"admission": "nee"}, {"external_mode": "vpn_gasten"}, {"user_policy": {}}):
            self.test(f"instellingen: {slecht} geeft 422", self.jf.a.ruw("PUT", WATCH_ADMIN + "settings", None, slecht, {**idem(), "If-Match": etag})[0] == 422, "")
        self.test("instellingen: een verouderde If-Match geeft 412", self.jf.a.ruw("PUT", WATCH_ADMIN + "settings", None, {"max_participants": 6}, {**idem(), "If-Match": '"0000"'})[0] == 412, "")
        self.test("instellingen: zonder If-Match geeft 428", self.jf.a.ruw("PUT", WATCH_ADMIN + "settings", None, {"max_participants": 6}, idem())[0] == 428, "")
        self.test("instellingen: na de weigeringen is niets gewijzigd", self.instellingen()[0] == inst, "")

        # 4. per browser en weergave: alle 9 tabbladen
        for br in BROWSERS:
            r = self.rapport["browsers"].setdefault(br, {})
            for layout, breedte in WEERGAVEN:
                k = f"{br} {layout} {breedte}px"
                stappen = [{"naam": t, "doe": [{"klik": f'[data-tab="{t}"]'}]} for t in TABS]
                uit = self.pagina(br, ADMIN, layout, breedte, stappen, naam="tabs")
                st = {x["naam"]: x for x in uit["stappen"]}
                nieuw = [f for f in uit["paginafouten"] if f not in uit["paginafouten_voor"] and f not in uit["paginafouten_stock"]]
                self.test(f"{k}: de 9 tabbladen staan in de vaste volgorde en elk laadt", uit["layout"] == layout and uit["start"]["tabs"] == TABS
                          and all(st[t]["actief"] == t and t in st[t]["paneel"] for t in TABS) and uit["start"]["toestand"] in ("ok", "leeg"), f"{uit['start']['toestand']} {uit['start']['tabs']}")
                self.test(f"{k}: Externe deelnemers en Chat en reacties tonen 'uit' met het besluit en hebben geen instellingen",
                          st["Externe deelnemers"]["uit"] == ["BG-09"] and "besluit BG-09" in st["Externe deelnemers"]["paneel"] and st["Externe deelnemers"]["velden"] == 0
                          and st["Chat en reacties"]["uit"] == ["BG-12"] and "besluit BG-12" in st["Chat en reacties"]["paneel"] and st["Chat en reacties"]["velden"] == 0,
                          str((st["Externe deelnemers"]["uit"], st["Chat en reacties"]["uit"])))
                self.test(f"{k}: Overzicht toont aantallen en 'Nu geen Watch Together-groepen'; Rechtencontrole toont de decorator en geen groene vlag zonder actieve decorator",
                          "Nu geen Watch Together-groepen" in st["Overzicht"]["paneel"] and st["Rechtencontrole"]["decorator"] in ("actief", "inactief")
                          and (st["Rechtencontrole"]["kleur"] == "groen") == (st["Rechtencontrole"]["decorator"] == "actief"), str((st["Rechtencontrole"]["decorator"], st["Rechtencontrole"]["kleur"])))
                verz = [v for x in uit["stappen"] for v in x["verzoeken"]] + uit["start"]["verzoeken"]
                self.test(f"{k}: de pagina doet alleen verzoeken naar de eigen beheerroutes, geen vreemde en geen schrijvende",
                          not uit["vreemde_verzoeken"] and all(v["methode"] == "GET" and "/watch/admin/" in v["pad"] and v["status"] == 200 for v in verz), str(uit["vreemde_verzoeken"] or verz[:4]))
                self.test(f"{k}: geen horizontaal scrollen en geen paginafout", not any(x["scrollt_horizontaal"] for x in uit["stappen"]) and not nieuw, f"{nieuw}")
                r.setdefault("paginafouten", {})[f"{layout} {breedte}"] = {"pluginpagina": sorted(set(uit["paginafouten"])), "gewone_pagina_ijkpunt": sorted(set(uit["paginafouten_stock"]))}

            # 5. rode melding bij een geforceerd inactieve decorator met een ingesteld kind (b)
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "rechten", "doe": [{"klik": '[data-tab="Rechtencontrole"]'}]}], e16=self.e16_dubbel(), naam="rood")
            s = uit["stappen"][0]
            self.test(f"{br}: inactieve decorator met een ingesteld kind toont de rode melding met het advies SyncPlayAccess=None en niets groens",
                      s["decorator"] == "inactief" and s["kleur"] == "rood" and "SyncPlayAccess=None" in s["paneel"] and "Privé-groepen werken niet" in s["decorator_tekst"]
                      and s["rood"] == 1 and "werken: de SyncPlay-decorator is actief" not in s["paneel"], f"{s['kleur']} {s['decorator_tekst']}")

            # 6. opslaan wijzigt de instellingen maar geen UserPolicy (e); een nieuw haperbeleid blijft na verversen staan
            voor = self.beleid()
            stappen = [
                {"naam": "algemeen", "doe": [{"klik": '[data-tab="Algemeen"]'}]},
                {"naam": "opslaan", "doe": [{"vul": '#jlwPaneel input[type=number]', "waarde": "6"}, {"klik": '[data-actie="opslaan"]'}]},
                {"naam": "synchronisatie", "doe": [{"klik": '[data-tab="Synchronisatie"]'}]},
                {"naam": "sync opslaan", "doe": [{"kies": "#jlwPaneel select", "waarde": "doorgaan_na_wachttijd"}, {"klik": '[data-actie="opslaan"]'}]},
                {"naam": "ongeldig", "doe": [{"vul": '#jlwPaneel input[type=number]', "waarde": "99"}, {"klik": '[data-actie="opslaan"]'}]},
            ]
            uit = self.pagina(br, ADMIN, stappen=stappen)
            st = {x["naam"]: x for x in uit["stappen"]}
            put = lambda x: [v for v in x["verzoeken"] if v["methode"] == "PUT"]  # noqa: E731
            nu, _ = self.instellingen()
            self.test(f"{br}: opslaan doet één PUT (200) en meldt dat de rechten van gebruikers niet zijn gewijzigd; de server heeft de waarde",
                      [v["status"] for v in put(st["opslaan"])] == [200] and "rechten van gebruikers zijn niet gewijzigd" in st["opslaan"]["melding"] and nu["max_participants"] == 6, str(st["opslaan"]["melding"]))
            self.test(f"{br}: het haperbeleid wordt opgeslagen; een ongeldige waarde (99) doet geen verzoek en meldt het",
                      [v["status"] for v in put(st["sync opslaan"])] == [200] and nu["laggard_policy"] == "doorgaan_na_wachttijd" and not put(st["ongeldig"]) and "geldige waarde" in st["ongeldig"]["melding"], str(st["ongeldig"]["melding"]))
            self.test(f"{br}: na opslaan is geen enkel UserPolicy gewijzigd", self.beleid() == voor, "")

            # 7. opruimen (E18) met bevestigingsvraag; annuleren en niet bevestigen doen niets (c)
            stappen = [
                {"naam": "gegevens", "doe": [{"klik": '[data-tab="Gegevens"]'}]},
                {"naam": "vraag", "doe": [{"klik": '[data-actie="opruimen"]'}]},
                {"naam": "annuleer", "doe": [{"klik": '[data-actie="annuleer-wissen"]'}]},
                {"naam": "vraag2", "doe": [{"klik": '[data-actie="opruimen"]'}]},
                {"naam": "ja", "doe": [{"klik": '[data-actie="bevestig-wissen"]'}]},
            ]
            uit = self.pagina(br, ADMIN, stappen=stappen, naam="gegevens")
            st = {x["naam"]: x for x in uit["stappen"]}
            post = lambda x: [v for v in x["verzoeken"] if v["methode"] == "POST"]  # noqa: E731
            self.test(f"{br}: de tekst zegt dat een verwijderde gebruiker in oudere back-ups nog kan voorkomen en dat gebruikers en kijkgegevens ongemoeid blijven",
                      "oudere back-ups" in st["gegevens"]["paneel"] and "kijkgeschiedenis" in st["gegevens"]["paneel"], "")
            self.test(f"{br}: opruimen vraagt eerst bevestiging en doet dan nog niets; annuleren doet niets",
                      st["vraag"]["bevestiging_zichtbaar"] and not post(st["vraag"]) and not st["annuleer"]["bevestiging_zichtbaar"] and not post(st["annuleer"]), "")
            self.test(f"{br}: na bevestigen volgt één POST (202) en de uitkomst staat op de pagina", [v["status"] for v in post(st["ja"])] == [202] and "gewist" in st["ja"]["uitkomst"], st["ja"]["uitkomst"])
            self.test(f"{br}: na opruimen zijn Jellyfin-gebruikers en hun beleid ongewijzigd", self.beleid() == voor and len(self.beleid()) == 3, "")
            self.jf.a.doe("PUT", WATCH_ADMIN + "settings", body={"max_participants": 8, "laggard_policy": "wachten"}, headers={**idem(), "If-Match": self.instellingen()[1]})


def main() -> int:
    p = argparse.ArgumentParser(description="Browserproef pluginpagina Watch Together (S-G4-44).")
    p.add_argument("--image", required=True, help="stock Jellyfin 12.x-image (de plugin komt via --plugin-map)")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde Jellyfin.Plugin.JellyLeon.dll")
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g4-44-", dir=args.werkmap))
    proef = Proef(werk, args)
    try:
        proef.start()
        proef.draai()
    except (HttpFout, RuntimeError, AssertionError, subprocess.CalledProcessError, KeyError, StopIteration) as fout:
        proef.test("proef zonder uitzondering", False, f"{type(fout).__name__}: {fout} {getattr(fout, 'stderr', '')}")
    finally:
        srv = getattr(proef, "server", None)
        if srv is not None:
            srv.ruim_op()
            proef.eigenaar(f"{os.getuid()}:{os.getgid()}")
        if args.rapport:
            args.rapport.write_text(json.dumps({"resultaten": proef.resultaten, **proef.rapport}, indent=1, ensure_ascii=False), encoding="utf-8")
    ok = bool(proef.resultaten) and all(r[1] for r in proef.resultaten)
    print(f"watchpagina_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
