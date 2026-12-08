#!/usr/bin/env python3
# ruff: noqa: E501
"""Browserproef van de pluginpagina "Apparaten" (S-G4-42, B03-066 en B03-068 beheerdeel).

Alles in één wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL (`--plugin-map`) en testaccounts. De
apparaten en hun regels komen langs de openbare weg binnen (proberapport en afspeeluitkomsten van testapparaten, elk met een eigen
DeviceId). De pagina wordt in Chromium, Firefox en WebKit geopend via `tools/b03-harnas/playwright/pluginpagina.mjs`.

Per browser: lijst en detail op een gevulde database (Modern en Legacy, 360 en 1440 px), regels beslissen (bevestigen, afwijzen,
intrekken, annuleren) met de bevestigingsvraag, de schakelaars Profieladvies en Serverzijdige correctie (standaard uit). Negatief:
(a) een gewone gebruiker krijgt 403 op E9 tot en met E12 en de DV-leesroute; de pagina-HTML zelf is (upstream, zonder patch) zonder rechten opvraagbaar en bevat geen gegevens; de stock-webclient opent haar niet voor een kijker; (b) elke weigering van E11 en E12 heeft een eigen test;
(c) MediaGuard onbereikbaar geeft "MediaGuard: onbekend" zonder fout op de rest van de pagina; (d) de pagina doet geen verzoek buiten
de eigen server en nooit een schrijvend verzoek op de DV-route; (e) module uit: de pagina zegt dat en vraagt niet in een lus op.
De MediaGuard-weergave "ok" en "verschilt" wordt met een vaste dubbel voor de leesroute getoond (de container heeft geen weg naar
MediaGuard); de serverkant daarvan staat in de xUnit-tests (DevicesBeheerPaginaTests, teller voor schrijvende verzoeken = 0).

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
ADMIN, KIJKER = "jl-s-g4-42-beheer", "jl-s-g4-42-kijker"
ONBEKEND_ID = "o_" + "0" * 32
ONBEKENDE_REGEL = "r_" + "0" * 32


def idem() -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4())}


def probe(naam: str, rol: str, dolby: bool) -> dict[str, Any]:
    ct = 'video/mp4; codecs="dvh1.08.06"' if dolby else 'video/mp4; codecs="hvc1"'
    return {"suite_version": "1.0", "client": {"name": naam, "version": "2.1.0", "role": rol, "layout": "tv"},
            "results": [{"config": {"type": "media-source", "content_type": ct, "width": 3840, "height": 2160, "framerate": 23.976, "bitrate": 40000000,
                                    "hdr_metadata_type": "smpteSt2086", "color_gamut": "rec2020", "transfer_function": "pq"},
                         "supported": True, "smooth": True, "power_efficient": None, "method": "mediaCapabilities"}],
            "display": {"dynamic_range_high": True, "color_gamut": "p3", "width_px": 3840, "height_px": 2160},
            "audio": {"max_channel_count": 6, "passthrough": ["eac3"]}, "subtitles": {"canvas2d": True, "libass": False},
            "measured_at": "2026-11-30T10:00:00Z"}


def uitkomst(sessie: str, uitkomst_: str, bereik: str) -> dict[str, Any]:
    return {"play_session_id": sessie, "item_id": "item-1", "method": "DirectPlay", "outcome": uitkomst_, "first_frame_ms": None, "fallback_from": None,
            "combination": {"container": "mkv", "video_codec": "hevc", "video_range": bereik}}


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
               mg: dict[str, Any] | None = None, naam: str = "") -> dict[str, Any]:
        invoer = {"browser": browser, "url": self.server.url, "gebruiker": gebruiker, "wachtwoord": self.args.wachtwoord, "pagina": "JellyLeonDevices",
                  "layout": layout, "breedte": breedte, "stappen": stappen or []}
        if mg is not None:
            invoer["mg_dubbel"] = mg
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
        self.server = Server("jl-s-g4-42-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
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

    def module(self, aan: bool) -> None:
        _, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/devices", body={"enabled": aan}, headers={**idem(), "If-Match": etag})

    def apparaat_http(self, device_id: str, naam: str) -> Http:
        """Een testapparaat: eigen DeviceId en een eigen token op de beheerdersaccount."""
        kop = f'MediaBrowser Client="{naam}", Device="{naam}", DeviceId="{device_id}", Version="1.0"'
        auth = Http(self.server.url, {"Authorization": kop}).doe("POST", "/Users/AuthenticateByName", body={"Username": ADMIN, "Pw": self.args.wachtwoord})
        return Http(self.server.url, {"Authorization": kop + f', Token="{auth["AccessToken"]}"'})

    def zaai(self, sfx: str) -> dict[str, str]:
        """Drie testapparaten per browser: een officiële app (met een verruimende en een beperkende regel), een stock-tv en MediaGuard."""
        namen = {"off": f"Officiele app {sfx}", "stk": f"Stock tv {sfx}", "mg": "MediaGuard afspeeltest " + sfx}
        for sleutel, rol, dolby in (("off", "official_app_serverweb", True), ("stk", "stock_native", False), ("mg", "stock_native", False)):
            h = self.apparaat_http(f"jl-s-g4-42-{sfx}-{sleutel}", namen[sleutel])
            h.doe("PUT", "/media/v1/devices/self/probe", body=probe(namen[sleutel], rol, dolby), headers=idem(), verwacht=(202,))
            if sleutel == "off":
                h.doe("POST", "/media/v1/playback/outcomes", body=uitkomst(f"ps-ok-{sfx}", "ok", "DOVI"), headers=idem(), verwacht=(202,))
            if sleutel != "mg":
                for n in (1, 2):
                    h.doe("POST", "/media/v1/playback/outcomes", body=uitkomst(f"ps-fout-{sfx}-{sleutel}-{n}", "decode_error", "HDR10"), headers=idem(), verwacht=(202,))
        ids: dict[str, str] = {}
        for i in self.jf.a.doe("GET", "/media/v1/devices", {"limit": "200"})["items"]:
            for sleutel, naam in namen.items():
                if i["client"] == naam:
                    ids[sleutel] = i["device_id"]
        assert set(ids) == set(namen), f"niet alle testapparaten gevonden: {ids}"
        return ids

    def detail(self, device: str) -> tuple[dict[str, Any], str]:
        _, tekst, koppen = self.jf.a.ruw("GET", f"/media/v1/devices/{device}")
        return json.loads(tekst), {k.lower(): v for k, v in koppen.items()}["etag"]

    def regel(self, device: str, kind: str) -> dict[str, Any]:
        # De gelukte testsessie ("ps-ok-*") is Dolby Vision: bij de verruimende regel dus de DOVI-regel nemen.
        return next(r for r in self.detail(device)[0]["rules"] if r["kind"] == kind and (kind != "enable" or r["scope"].get("video_range") == "DOVI"))

    def knop(self, actie: str, regel: str | None = None) -> str:
        return f'#jldDetail [data-actie="{actie}"]' + (f'[data-regel="{regel}"]' if regel else "")

    def ja(self) -> dict[str, Any]:
        return {"klik": '#jldDetail [data-actie="bevestig-ja"]'}

    def draai(self) -> None:
        ww = self.args.wachtwoord
        eigen_pad = ("/media/v1/devices",)

        # 1. module uit: de pagina zegt het, vraagt alleen de modulelijst en doet geen verzoek in een lus (e)
        self.module(False)
        for br in BROWSERS:
            uit = self.pagina(br, ADMIN)
            alle = uit["start"]["verzoeken"]
            self.rapport["browsers"].setdefault(br, {})["module_uit"] = uit["stand"]
            self.test(f"{br}: module uit toont 'module uit' en vraagt niet door", uit["stand"]["toestand"] == "module-uit" and "staat uit" in uit["stand"]["tekst"]
                      and not [v for v in alle if v["pad"].startswith(eigen_pad)] and len(alle) <= 2, str(alle))
        self.test("module uit: routes geven 404", all(self.jf.a.ruw("GET", p)[0] == 404 for p in ("/media/v1/devices", "/media/v1/devices/status", "/media/v1/devices/mediaguard-dv")), "")
        self.module(True)

        # 2. gewone kijker: 403 op E9 tot en met E12; pagina-HTML upstream openbaar maar zonder gegevens (a)
        kijker = Jellyfin(self.server.url)
        kijker.login(KIJKER, ww)
        pad = [("GET", "/media/v1/devices"), ("GET", f"/media/v1/devices/{ONBEKEND_ID}"), ("GET", "/media/v1/devices/mediaguard-dv"),
               ("POST", f"/media/v1/devices/{ONBEKEND_ID}/rules/{ONBEKENDE_REGEL}/decision"), ("PUT", f"/media/v1/devices/{ONBEKEND_ID}/correction")]
        status = [kijker.a.ruw(m, p, None, {"decision": "revoke"} if m == "POST" else ({"client_advice": True} if m == "PUT" else None), idem() if m != "GET" else None)[0] for m, p in pad]
        self.test("gewone kijker: 403 op E9, E10, E11, E12 en de DV-leesroute", set(status) == {403}, str(status))
        # De pagina-HTML is upstream (DashboardController, zonder [Authorize]) opvraagbaar: 200 en zonder apparaatgegevens.
        sp, tp, _ = kijker.a.ruw("GET", "/web/ConfigurationPage?name=JellyLeonDevices")
        html = tp.decode("utf-8", "replace")
        self.test("gewone kijker: pagina-HTML is 200 en bevat geen apparaatgegevens", sp == 200 and "Officiele" not in html and ONBEKEND_ID not in html, str(sp))
        for br in BROWSERS:
            uit = self.pagina(br, KIJKER)
            adres = (uit.get("adres_na_laden") or "").lower()
            weg = bool(adres) and "jellyleondevices" not in adres  # aantoonbaar doorverwezen: een leeg adres bewijst niets
            melding = uit["stand"] is not None and uit["stand"]["toestand"] == "geen-rechten" and "beheerder" in uit["stand"]["tekst"]
            self.test(f"{br}: gewone kijker ziet geen apparaten en wordt weggestuurd of krijgt 'alleen een beheerder'",
                      uit["start"]["rijen"] == 0 and "Officiele" not in uit["start"]["lijst"] and (weg or melding), f"{uit['stand']} adres {adres} pagina {uit['pagina_status']}")
            self.rapport["browsers"].setdefault(br, {})["kijker"] = {"stand": uit["stand"], "pagina_status": uit["pagina_status"], "adres": adres, "weg": weg, "melding": melding}

        # 3. weigeringen van E11 en E12, elk een eigen test (b)
        ids = self.zaai("api")
        verr = self.regel(ids["off"], "enable")
        d = f"/media/v1/devices/{ids['off']}"
        regel_pad = f"{d}/rules/{verr['rule_id']}/decision"

        def besluit(pad_: str, body: dict[str, Any], etag: str | None) -> tuple[int, str]:
            k = {**idem(), **({"If-Match": etag} if etag else {})}
            s, t, _ = self.jf.a.ruw("POST", pad_, None, body, k)
            return s, t.decode("utf-8", "replace")
        self.test("E11: onbekend apparaat geeft 404", besluit(f"/media/v1/devices/{ONBEKEND_ID}/rules/{verr['rule_id']}/decision", {"decision": "revoke"}, verr["etag"])[0] == 404, "")
        self.test("E11: onbekende regel geeft 404", besluit(f"{d}/rules/{ONBEKENDE_REGEL}/decision", {"decision": "revoke"}, verr["etag"])[0] == 404, "")
        self.test("E11: verouderde If-Match geeft 412", besluit(regel_pad, {"decision": "revoke"}, '"r999"')[0] == 412, "")
        self.test("E11: onbekend besluit geeft 422", besluit(regel_pad, {"decision": "toestaan"}, verr["etag"])[0] == 422, "")
        s, t = besluit(regel_pad, {"decision": "confirm"}, verr["etag"])
        self.test("E11: verruimende regel zonder testsessie geeft 409 test_session_required", s == 409 and "test_session_required" in t, f"{s} {t[:120]}")
        s, t = besluit(regel_pad, {"decision": "confirm", "test_play_session_id": "ps-bestaat-niet"}, verr["etag"])
        self.test("E11: testsessie die niet bestaat geeft 409 test_session_required", s == 409 and "test_session_required" in t, f"{s} {t[:120]}")
        s, _ = besluit(regel_pad, {"decision": "revoke"}, None)
        self.test("E11: zonder If-Match geen beslissing (412 of 428)", s in (412, 428), str(s))
        s, t = besluit(regel_pad, {"decision": "confirm", "test_play_session_id": "ps-ok-api"}, verr["etag"])
        self.test("E11: bevestigen met gelukte testsessie geeft 200", s == 200, f"{s} {t[:120]}")
        bev = json.loads(t)
        self.test("E11: tweede bevestiging van dezelfde regel geeft 409 decision_exists", besluit(regel_pad, {"decision": "confirm", "test_play_session_id": "ps-ok-api"}, bev["etag"])[0] == 409, "")
        s, _ = besluit(regel_pad, {"decision": "revoke"}, bev["etag"])
        self.test("E11: intrekken geeft 200", s == 200, str(s))
        ing = self.regel(ids["off"], "enable")
        s, t = besluit(regel_pad, {"decision": "revoke"}, ing["etag"])
        self.test("E11: een ingetrokken regel opnieuw intrekken geeft 409 decision_exists", s == 409 and "decision_exists" in t, f"{s} {t[:120]}")

        def correctie(device: str, body: dict[str, Any] | None, etag: str | None) -> tuple[int, str]:
            k = {**idem(), **({"If-Match": etag} if etag else {})}
            s_, t_, _ = self.jf.a.ruw("PUT", f"/media/v1/devices/{device}/correction", None, body, k)
            return s_, t_.decode("utf-8", "replace")
        e_off = self.detail(ids["off"])[1]
        e_mg = self.detail(ids["mg"])[1]
        e_stk = self.detail(ids["stk"])[1]
        self.test("E12: onbekend apparaat geeft 404", correctie(ONBEKEND_ID, {"client_advice": True}, '"1"')[0] == 404, "")
        self.test("E12: verouderde If-Match geeft 412", correctie(ids["off"], {"client_advice": True}, '"v999"')[0] == 412, "")
        self.test("E12: zonder veld geeft 422", correctie(ids["off"], {}, e_off)[0] == 422, "")
        s, t = correctie(ids["off"], {"server_correction": True}, e_off)
        self.test("E12: serverzijdige correctie voor een officiële app geeft 409 not_stock_client", s == 409 and "not_stock_client" in t, f"{s} {t[:120]}")
        s, t = correctie(ids["mg"], {"client_advice": True}, e_mg)
        self.test("E12: de MediaGuard-afspeeltest geeft 409 device_excluded", s == 409 and "device_excluded" in t, f"{s} {t[:120]}")
        s, t = correctie(ids["mg"], {"server_correction": True}, e_mg)
        self.test("E12: de MediaGuard-afspeeltest geeft ook voor correctie 409 device_excluded", s == 409 and "device_excluded" in t, f"{s} {t[:120]}")
        voor = self.detail(ids["stk"])[0]
        self.test("standaard: na installatie staan Profieladvies en Serverzijdige correctie uit", voor["client_advice"] is False and voor["server_correction"] is False
                  and self.detail(ids["off"])[0]["client_advice"] is False, str((voor["client_advice"], voor["server_correction"])))
        self.test("E12: een stock-app mag wel serverzijdige correctie (alleen beperkend)", correctie(ids["stk"], {"server_correction": True}, e_stk)[0] == 200, "")

        # 4. per browser: lijst en detail (Modern en Legacy, 360 en 1440 px), MediaGuard onbekend en een vaste dubbel voor ok en verschilt
        for br in BROWSERS:
            ids = self.zaai(br)
            r = self.rapport["browsers"].setdefault(br, {})
            for layout, breedte in WEERGAVEN:
                k = f"{br} {layout} {breedte}px"
                open_off = [{"klik": f'[data-actie="detail"][data-device="{ids["off"]}"]'}]
                uit = self.pagina(br, ADMIN, layout, breedte, [{"naam": "detail", "doe": open_off}], naam="gevuld")
                s0, s1 = uit["start"], uit["stappen"][0]
                nieuw = [f for f in uit["paginafouten"] if f not in uit["paginafouten_voor"] and f not in uit["paginafouten_stock"]]
                self.test(f"{k}: lijst toont de apparaten en het detail toont rol, regels en schakelaars",
                          uit["layout"] == layout and s0["toestand"] == "ok" and s0["rijen"] >= 3 and "Officiele app" in s0["lijst"]
                          and "Officiële app" in s1["detail"] and "Verruimend" in s1["detail"] and "Beperkend" in s1["detail"] and "Profieladvies" in s1["detail"], f"{s0['toestand']} {s0['rijen']}")
                self.test(f"{k}: de schakelaars staan na installatie uit en bij een officiële app staat dat de app zelf niet wordt gewijzigd",
                          s1["schakelaars"]["client_advice"] == {"aan": False, "uitgeschakeld": False} and s1["schakelaars"]["server_correction"] == {"aan": False, "uitgeschakeld": True}
                          and "de app zelf wordt niet gewijzigd" in s1["detail"], str(s1["schakelaars"]))
                self.test(f"{k}: MediaGuard onbereikbaar geeft 'MediaGuard: onbekend' en nooit 'gelijk'; de rest van de pagina blijft heel",
                          "MediaGuard: onbekend" in s1["dv_tekst"] and s1["dv"] == "onbekend" and "gelijk" not in s1["dv_tekst"] and not s1["verschilt"] and s1["links"] == 0
                          and "Verruimend" in s1["detail"], str(s1["dv_tekst"]))
                self.test(f"{k}: de pagina doet geen verzoek buiten de eigen server en geen schrijvend verzoek", not uit["vreemde_verzoeken"]
                          and not [v for v in s1["verzoeken"] if v["methode"] != "GET"] and all(v["status"] < 400 for v in s1["verzoeken"] + s0["verzoeken"]), str(uit["vreemde_verzoeken"]))
                self.test(f"{k}: de DV-leesroute is een GET en het clientrapport zegt 'rapport niet beschikbaar'", all(v["methode"] == "GET" for v in s1["verzoeken"]) and s0["rapport_stand"] == "niet-beschikbaar"
                          and "rapport niet beschikbaar" in s0["rapport"], s0["rapport"])
                self.test(f"{k}: geen horizontaal scrollen en geen paginafout", not s0["scrollt_horizontaal"] and not s1["scrollt_horizontaal"] and not nieuw, f"{nieuw}")
                r.setdefault("paginafouten", {})[f"{layout} {breedte}"] = {"pluginpagina": sorted(set(uit["paginafouten"])), "gewone_pagina_ijkpunt": sorted(set(uit["paginafouten_stock"]))}
            # MediaGuard-dubbel: ok met een keten en een link, het profiel verschilt van Jelly Leon (geen bevestigde DV-regel)
            keten = {"client": "Android TV", "server": "Jellyfin", "container": "mkv", "codec": "hevc", "dv_profile": 8}
            open_off = [{"klik": f'[data-actie="detail"][data-device="{ids["off"]}"]'}]
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "detail", "doe": open_off}], mg={"status": "ok", "items": [keten], "deeplink": "http://mediaguard.invalid:8000/"})
            s = uit["stappen"][0]
            self.test(f"{br}: MediaGuard 'ok' met een keten waar Jelly Leon er geen bevestigd heeft toont 'verschilt' en de link naar MediaGuard als tekst",
                      s["dv"] == "ok" and s["verschilt"] and s["deeplink"] == "http://mediaguard.invalid:8000/" and "Bevestig ook in MediaGuard" in s["dv_tekst"] and s["links"] == 0, s["dv_tekst"])
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "detail", "doe": open_off}], mg={"status": "ok", "items": [], "deeplink": "javascript:alert(1)"})
            s = uit["stappen"][0]
            self.test(f"{br}: een andere link dan http of https wordt nooit getoond en zonder ketens en zonder DV-regel verschilt er niets", s["deeplink"] is None and not s["verschilt"] and s["dv"] == "ok"
                      and "javascript" not in s["dv_tekst"], s["dv_tekst"])
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "detail", "doe": open_off}], mg={"status": "onbekend", "items": [], "deeplink": None})
            s = uit["stappen"][0]
            self.test(f"{br}: MediaGuard 'onbekend' van de server toont 'MediaGuard: onbekend'", "MediaGuard: onbekend" in s["dv_tekst"] and not s["verschilt"], s["dv_tekst"])

            # 5. regels beslissen en schakelaars via de pagina (E11 en E12)
            enable = self.regel(ids["off"], "enable")
            restrict = self.regel(ids["off"], "restrict")
            stappen = [
                {"naam": "detail", "doe": open_off},
                {"naam": "bevestigen zonder testsessie", "doe": [{"klik": self.knop("confirm", enable["rule_id"])}]},
                {"naam": "ja zonder testsessie", "doe": [self.ja()]},
                {"naam": "annuleren", "doe": [{"klik": self.knop("reject", restrict["rule_id"])}, {"klik": '#jldDetail [data-actie="bevestig-nee"]'}]},
                {"naam": "bevestigen met testsessie", "doe": [{"vul": f'#jldDetail tr:has([data-actie="confirm"][data-regel="{enable["rule_id"]}"]) [data-veld="testsessie"]', "waarde": f"ps-ok-{br}"}, {"klik": self.knop("confirm", enable["rule_id"])}]},
                {"naam": "ja met testsessie", "doe": [self.ja()]},
                {"naam": "afwijzen", "doe": [{"klik": self.knop("reject", restrict["rule_id"])}]},
                {"naam": "ja afwijzen", "doe": [self.ja()]},
            ]
            uit = self.pagina(br, ADMIN, stappen=stappen)
            st = {x["naam"]: x for x in uit["stappen"]}
            post = lambda x: [v for v in x["verzoeken"] if v["methode"] == "POST"]  # noqa: E731
            self.test(f"{br}: elke beslissing toont eerst een bevestigingsvraag die zegt wat er verandert en doet nog geen verzoek",
                      "bevestigd en gaat meedoen" in (st["bevestigen zonder testsessie"]["bevestiging"] or "") and not post(st["bevestigen zonder testsessie"])
                      and "afgewezen en wordt niet toegepast" in (st["afwijzen"]["bevestiging"] or "") and not post(st["afwijzen"]), str(st["bevestigen zonder testsessie"]["bevestiging"]))
            self.test(f"{br}: bevestigen zonder testsessie geeft 409 en de pagina legt het uit", [v["status"] for v in post(st["ja zonder testsessie"])] == [409] and "testsessie" in st["ja zonder testsessie"]["melding"], st["ja zonder testsessie"]["melding"])
            self.test(f"{br}: annuleren doet geen verzoek en meldt dat niets is gewijzigd", not post(st["annuleren"]) and "Niets gewijzigd" in st["annuleren"]["melding"] and st["annuleren"]["bevestiging"] is None, st["annuleren"]["melding"])
            self.test(f"{br}: bevestigen met gelukte testsessie geeft 200 en de regel staat op Bevestigd", [v["status"] for v in post(st["ja met testsessie"])] == [200]
                      and any("Verruimend" in x and "Bevestigd" in x for x in st["ja met testsessie"]["regels"]), str([x for x in st["ja met testsessie"]["regels"] if "Verruimend" in x or "Beperkend" in x])[:300])
            self.test(f"{br}: afwijzen geeft 200 en de regel is niet meer actief", [v["status"] for v in post(st["ja afwijzen"])] == [200]
                      and any("Beperkend" in x and "Ingetrokken of afgewezen" in x for x in st["ja afwijzen"]["regels"]), str([x for x in st["ja afwijzen"]["regels"] if "Verruimend" in x or "Beperkend" in x])[:300])
            self.test(f"{br}: de beslissing staat bij de server en de bevestiger is een beheerder", self.regel(ids["off"], "enable")["state"] == "bevestigd"
                      and self.regel(ids["off"], "enable")["decided_role"] == "admin" and self.regel(ids["off"], "restrict")["state"] == "ingetrokken", "")
            # Jelly Leon heeft nu een bevestigde DV-regel; MediaGuard zonder ketens: dat verschilt
            uit = self.pagina(br, ADMIN, stappen=[{"naam": "detail", "doe": open_off}], mg={"status": "ok", "items": [], "deeplink": "https://mediaguard.local/"})
            s = uit["stappen"][0]
            self.test(f"{br}: een bevestigde DV-regel van Jelly Leon zonder keten bij MediaGuard toont 'verschilt'", s["verschilt"] and "Dolby Vision bevestigd voor dit apparaat" in s["dv_tekst"], s["dv_tekst"])
            enable = self.regel(ids["off"], "enable")
            stappen = [
                {"naam": "detail", "doe": open_off},
                {"naam": "intrekken vraag", "doe": [{"klik": self.knop("revoke", enable["rule_id"])}]},
                {"naam": "intrekken", "doe": [self.ja()]},
                {"naam": "profieladvies vraag", "doe": [{"klik": '#jldDetail [data-schakelaar="client_advice"]'}]},
                {"naam": "profieladvies aan", "doe": [self.ja()]},
                {"naam": "stock", "doe": [{"klik": "#jldVerversen"}, {"klik": f'[data-actie="detail"][data-device="{ids["stk"]}"]'}]},
                {"naam": "correctie vraag", "doe": [{"klik": '#jldDetail [data-schakelaar="server_correction"]'}]},
                {"naam": "correctie aan", "doe": [self.ja()]},
            ]
            uit = self.pagina(br, ADMIN, stappen=stappen)
            st = {x["naam"]: x for x in uit["stappen"]}
            put = lambda x: [v for v in x["verzoeken"] if v["methode"] == "PUT"]  # noqa: E731
            self.test(f"{br}: intrekken vraagt eerst bevestiging en geeft daarna 200", "ingetrokken" in (st["intrekken vraag"]["bevestiging"] or "")
                      and [v["status"] for v in st["intrekken"]["verzoeken"] if v["methode"] == "POST"] == [200], str(st["intrekken vraag"]["bevestiging"]))
            self.test(f"{br}: Profieladvies vraagt eerst bevestiging, doet dan één PUT (200) en staat daarna aan", "Profieladvies wordt aangezet" in (st["profieladvies vraag"]["bevestiging"] or "")
                      and [v["status"] for v in put(st["profieladvies aan"])] == [200] and st["profieladvies aan"]["schakelaars"]["client_advice"]["aan"] is True, str(st["profieladvies aan"]["schakelaars"]))
            self.test(f"{br}: Serverzijdige correctie voor een stock-app vraagt bevestiging, doet één PUT (200) en staat daarna aan; Profieladvies is daar niet beschikbaar",
                      "Serverzijdige correctie wordt aangezet" in (st["correctie vraag"]["bevestiging"] or "") and [v["status"] for v in put(st["correctie aan"])] == [200]
                      and st["correctie aan"]["schakelaars"]["server_correction"]["aan"] is True and st["correctie aan"]["schakelaars"]["client_advice"]["uitgeschakeld"] is True,
                      str(st["correctie aan"]["schakelaars"]))
            d_off, d_stk = self.detail(ids["off"])[0], self.detail(ids["stk"])[0]
            self.test(f"{br}: de schakelaars staan bij de server (advies aan voor de officiële app, correctie aan voor de stock-tv); de MediaGuard-test bleef uit",
                      d_off["client_advice"] is True and d_off["server_correction"] is False and d_stk["server_correction"] is True and self.detail(ids["mg"])[0]["server_correction"] is False
                      and self.regel(ids["off"], "enable")["state"] == "ingetrokken", "")
            r["stappen_klaar"] = True


def main() -> int:
    p = argparse.ArgumentParser(description="Browserproef pluginpagina Apparaten (S-G4-42).")
    p.add_argument("--image", required=True, help="stock Jellyfin 12.x-image (de plugin komt via --plugin-map)")
    p.add_argument("--plugin-map", type=Path, required=True, help="map met de gebouwde Jellyfin.Plugin.JellyLeon.dll")
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g4-42-", dir=args.werkmap))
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
    print(f"apparatenpagina_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
