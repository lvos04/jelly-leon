#!/usr/bin/env python3
"""E2E-proef van de overname-assistent (B03-015, ADR-0036): JLT-70…73 via de beheerroutes /media/v1/overname.

Alles in wegwerpcontainers op een eigen dockernetwerk, alleen met synthetische testgegevens (nooit de echte NAS, Emby of
accounts): een Emby-testimage op vaste digest, de lokaal gebouwde jelly-leon-image en een loggende proxy (zijcontainer,
alleen GET) tussen de assistent en Emby. De harnas spreekt de routes aan als persoonlijke beheerder en controleert:
inventaris → proefrun (Jelly Leon ongewijzigd; rapport gelijk aan een CLI-proefrun) → weigeringen zonder (volledig)
akkoord → akkoord → overzetten (grondwaarheid) → eindakkoord → delta → exitcode 9 blijft dicht tot een nieuwe proefrun
slaagt → 401/403 voor anoniem, API-sleutel en gewone gebruiker → 0 niet-GET naar Emby → geen sleutel in log of antwoord.
Exitcode 0 = alle controles Sim-geslaagd (geen echte NAS). Draaien onder het machinebrede slot (stackslot).
"""

from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid
from collections import Counter
from pathlib import Path
from typing import Any

HIER = Path(__file__).resolve().parent
sys.path.insert(0, str(HIER))
sys.path.insert(0, str(HIER.parent))

import proefrun as pr  # noqa: E402
from loggende_proxy import LoggendeProxy  # noqa: E402
from testbibliotheek import FILMS, SERIES, bouw, recept  # noqa: E402

PY = "/opt/jelly-leon/python/bin/python3"
BASIS = "/media/v1/overname"
NAAR_JL = {"beheerder": "jlbeheer", "Anna": "Anna", "Bram": "Bram", "Kim": "Kim", "Gast": "Gast"}


def terug_naar_mij(werk: Path) -> None:
    """De doelmappen zijn van 568 (de app-gebruiker); na het stoppen terug naar de harnasgebruiker voor scan en opruimen."""
    subprocess.run(["sudo", "-n", "chown", "-R", f"{os.getuid()}:{os.getgid()}", str(werk / "jl-config"), str(werk / "jl-cache")],
                   check=True, timeout=120)


class Routes:
    """Roept de assistent aan en bewaart elk antwoord (voor de sleutelscan)."""

    def __init__(self, jl_url: str, antwoorden: list[bytes]) -> None:
        self.url = jl_url
        self.antwoorden = antwoorden

    def roep(self, methode: str, pad: str, body: Any = None, kop: dict[str, str] | None = None) -> tuple[int, Any]:
        h = {"Accept": "application/json", **(kop or {})}
        if methode != "GET":
            h["Idempotency-Key"] = str(uuid.uuid4())
        data = None if body is None else json.dumps(body).encode()
        if data is not None:
            h["Content-Type"] = "application/json"
        verzoek = urllib.request.Request(self.url + BASIS + pad, data=data if data is not None else (b"" if methode != "GET" else None),
                                         method=methode, headers=h)  # noqa: S310 - lokaal testadres
        try:
            with urllib.request.urlopen(verzoek, timeout=120) as a:  # noqa: S310 - lokaal testadres
                status, ruw = a.status, a.read()
        except urllib.error.HTTPError as fout:
            status, ruw = fout.code, fout.read()
        self.antwoorden.append(ruw)
        try:
            return status, json.loads(ruw) if ruw else None
        except json.JSONDecodeError:
            return status, None


def reden(antwoord: tuple[int, Any]) -> tuple[int, Any]:
    status, inhoud = antwoord
    return status, ((inhoud or {}).get("details") or {}).get("reason") if isinstance(inhoud, dict) else None


def main(argv: list[str] | None = None) -> int:  # noqa: C901, PLR0915 - één doorlopend scenario
    p = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    p.add_argument("--image", required=True, help="lokaal gebouwde jelly-leon-image (met de overnametool)")
    p.add_argument("--uitvoer", required=True)
    p.add_argument("--emby-image", type=pr.emby_image_op_digest, default=pr.EMBY_IMAGE)
    p.add_argument("--behoud", action="store_true", help="containers niet opruimen (alleen voor diagnose)")
    args = p.parse_args(argv)
    pr.DOEL_IMAGE = args.image
    os.umask(0o022)  # de start van Jelly Leon weigert een /config of /cache die voor groep of anderen beschrijfbaar is
    uitvoer = Path(args.uitvoer).resolve()
    uitvoer.mkdir(parents=True, exist_ok=True)
    werk = uitvoer / "werk"
    bewijs = pr.Bewijs("synthetisch", args.emby_image)
    bewijs.data["schema"] = "jelly-leon/b03-015-assistent-bewijs/1"
    run_id = uuid.uuid4().hex[:12]
    netwerk = f"jlb03015-assistent-net-{run_id}"
    namen = {d: f"jlb03015-assistent-{d}-{run_id}" for d in ("emby", "jl", "proxy")}
    gestart: list[str] = []
    antwoorden: list[bytes] = []
    host_proxy: LoggendeProxy | None = None
    sleutels_waarden: dict[str, str] = {}
    code = 1
    try:
        ffmpeg = ["docker", "run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}",
                  "-v", f"{werk / 'bib'}:/w", "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", args.image]
        pr.log("testbibliotheek bouwen (synthetisch)")
        bewijs.data["testbibliotheek"] = bouw("synthetisch", werk / "bib", None, ffmpeg)
        for sub in ("emby-config", "jl-config", "jl-cache", "geheimen", "proxylog"):
            (werk / sub).mkdir(parents=True, exist_ok=True)
        os.chmod(werk / "geheimen", 0o700)

        pr.docker("network", "create", netwerk)
        p_emby, p_jl = pr.vrije_poort(), pr.vrije_poort()
        pr.docker("run", "-d", "--name", namen["emby"], "--network", netwerk, "--network-alias", "emby",
                  "-e", f"UID={os.getuid()}", "-e", f"GID={os.getgid()}", "-p", f"127.0.0.1:{p_emby}:8096",
                  "-v", f"{werk / 'emby-config'}:/config", "-v", f"{werk / 'bib' / 'emby'}:{pr.EMBY_ROOT}:ro",
                  "--memory", "1536m", "--cpus", "4", args.emby_image)
        gestart.append(namen["emby"])
        pr.docker("run", "-d", "--name", namen["proxy"], "--network", netwerk, "--network-alias", "emby-proxy",
                  "--user", f"{os.getuid()}:{os.getgid()}", "--read-only", "--cap-drop", "ALL", "--no-healthcheck",
                  "--security-opt", "no-new-privileges", "-v", f"{HIER}:/e2e:ro", "-v", f"{werk / 'proxylog'}:/log",
                  "--entrypoint", PY, args.image, "-I", "-B", "/e2e/loggende_proxy.py", "--doel", "emby:8096",
                  "--poort", "8096", "--log", "/log/proxy-emby.jsonl")
        gestart.append(namen["proxy"])
        pr.docker("run", "-d", "--name", namen["jl"], "--network", netwerk, "-p", f"127.0.0.1:{p_jl}:8096",
                  "-v", f"{werk / 'jl-config'}:/config", "-v", f"{werk / 'jl-cache'}:/cache",
                  "-v", f"{werk / 'bib' / 'jl'}:{pr.JL_ROOT}:ro", "--memory", "1536m", "--cpus", "4", args.image)
        gestart.append(namen["jl"])
        # Start als root zoals een TrueNAS Custom App; de entrypoint maakt /config en /cache van 568 en draait dan als 568.
        emby_url, jl_url = f"http://127.0.0.1:{p_emby}", f"http://127.0.0.1:{p_jl}"
        pr.wacht(emby_url + "/System/Info/Public")
        pr.wacht(jl_url + "/System/Info/Public")
        emby, jl = pr.Emby(emby_url), pr.Jellyfin(jl_url)
        pr.met_herhaling(emby.wizard)
        pr.met_herhaling(jl.wizard)
        info_jl = jl.anoniem.doe("GET", "/System/Info/Public")
        bewijs.data["servers"] = {"emby": emby.anoniem.doe("GET", "/System/Info/Public").get("Version"),
                                  "jelly_leon": {"versie": info_jl.get("Version"), "product": info_jl.get("ProductName")}}
        sleutels_waarden = {"emby": emby.sleutel("jelly-leon-overname"), "jl": jl.sleutel("jelly-leon-overname")}
        sleutels: dict[str, Path] = {}
        for naam, waarde in sleutels_waarden.items():
            sleutels[naam] = werk / "geheimen" / f"{naam}-api-key"
            sleutels[naam].write_text(waarde + "\n", encoding="utf-8")
            os.chmod(sleutels[naam], 0o600)
        for naam, soort in ((FILMS, "movies"), (SERIES, "tvshows")):
            emby.bibliotheek(naam, soort, f"{pr.EMBY_ROOT}/{naam}")
            jl.bibliotheek(naam, soort, f"{pr.JL_ROOT}/{naam}")

        items = recept()
        verwacht_emby = {i.emby.pad for i in items if i.emby}
        verwacht_jl = {pl.pad for i in items for pl in i.jl}
        einde, volgende = time.time() + 900, time.time() + 45
        paden_emby: dict[str, dict[str, Any]] = {}
        paden_jl: dict[str, dict[str, Any]] = {}
        while time.time() < einde:
            if time.time() > volgende:
                pr.ververs(emby.admin, jl.admin)
                volgende = time.time() + 90
            paden_emby = pr.emby_paden(emby, detail=True)
            paden_jl = {i["Path"][len(pr.JL_ROOT) + 1:]: i for i in jl.items() if i.get("Path", "").startswith(pr.JL_ROOT)}
            if verwacht_emby <= set(paden_emby) and verwacht_jl <= set(paden_jl) and all(
                    paden_emby[i.emby.pad].get("ProviderIds") for i in items if i.emby and i.emby.nfo):
                break
            time.sleep(5)
        time.sleep(10)
        paden_emby = pr.emby_paden(emby, detail=True)
        paden_jl = {i["Path"][len(pr.JL_ROOT) + 1:]: i for i in jl.items() if i.get("Path", "").startswith(pr.JL_ROOT)}
        bewijs.check("JLT-70", "bibliotheken gescand (alle testbestanden aanwezig)",
                     verwacht_emby <= set(paden_emby) and verwacht_jl <= set(paden_jl))

        # Emby-gebruikers en kijkgeschiedenis (door de harnas, rechtstreeks via de Emby-API; nooit via de assistent).
        bib_emby = {b["Name"]: b for b in emby.admin.doe("GET", "/Library/VirtualFolders/Query")["Items"]}  # type: ignore[union-attr]
        uids = {"beheerder": emby.admin_id}
        emby.tokens[emby.admin_id] = emby.admin.headers["X-Emby-Token"]  # type: ignore[union-attr]
        for naam, (beleid, config) in pr.GEBRUIKERS.items():
            if naam == "Kim":
                beleid = {**beleid, "EnabledFolders": [bib_emby[FILMS]["Guid"], bib_emby[SERIES]["Guid"]]}
            if naam == "Gast":
                beleid = {**beleid, "EnabledFolders": [bib_emby[FILMS]["Guid"]]}
            uids[naam] = emby.gebruiker(naam, beleid, config, f"Emby-{naam}-wachtwoord-1")
        per_sleutel = {i.sleutel: i for i in items}
        series = {i["Name"]: i for i in emby.items(emby.admin_id) if i["Type"] == "Series"}
        spoor_log: list[str] = []
        for volgorde in ("spoor", "rest"):
            for gebruiker, sleutel, soort, waarde in pr.KIJK:
                if (soort == "spoor") != (volgorde == "spoor"):
                    continue
                item = series[sleutel.split(":", 1)[1]] if sleutel.startswith("serie:") else paden_emby.get(per_sleutel[sleutel].emby.pad)  # type: ignore[union-attr]
                if item is not None:
                    pr.zet_kijk(emby, uids[gebruiker], item, soort, waarde, spoor_log)
        waarheid = pr.emby_toestand(emby, uids)
        bewijs.check("JLT-70", "≥ 5 Emby-gebruikers met kijkgeschiedenis", len(waarheid) >= 5 and all(waarheid.values()),
                     {n: len(v) for n, v in waarheid.items()})

        r = Routes(jl_url, antwoorden)
        beheer = {"Authorization": jl.admin.headers["Authorization"]}  # type: ignore[union-attr]

        def roep(methode: str, pad: str, body: Any = None) -> tuple[int, Any]:
            return r.roep(methode, pad, body, beheer)

        def jl_beeld() -> dict[str, Any]:
            gebruikers = jl.gebruikers()
            return {n: pr.jl_toestand(jl, g["Id"]) for n, g in sorted(gebruikers.items())}

        def stap(naam: str, body: Any = None) -> dict[str, Any]:
            """Start een stap via de route, wacht tot hij klaar is; Emby moet ervoor en erna identiek zijn (JLT-73)."""
            voor = pr.emby_toestand(emby, uids)
            status, stand = roep("POST", "/" + naam, body)
            if status != 200:
                raise RuntimeError(f"POST {naam} → HTTP {status} ({reden((status, stand))[1]})")
            einde = time.time() + 1800
            while stand.get("bezig") and time.time() < einde:
                time.sleep(2)
                stand = roep("GET", "")[1]
            if stand.get("bezig"):
                raise RuntimeError(f"stap {naam} niet klaar binnen 30 minuten")
            bewijs.check("JLT-73", f"Emby-kijkgegevens identiek vóór en na: {naam}", voor == pr.emby_toestand(emby, uids))
            return stand

        def run(id_: str) -> dict[str, Any]:
            status, inhoud = roep("GET", f"/runs/{id_.lower()}")
            if status != 200:
                raise RuntimeError(f"GET runs → HTTP {status}")
            return inhoud

        def akkoord(id_: str, verschillen: list[str]) -> tuple[int, Any]:
            return roep("POST", f"/runs/{id_.lower()}/akkoord", {"verschillen": verschillen})

        # 1. Instellingen en sleutels (alleen via de routes; teruglezen toont nooit een waarde).
        status, stand = roep("PUT", "/instellingen", {"emby_url": "http://emby-proxy:8096", "paden": [f"{pr.EMBY_ROOT}={pr.JL_ROOT}"],
                                                       "gebruikers": ["beheerder=jlbeheer"]})
        bewijs.check("ASSISTENT", "instellingen opgeslagen", status == 200 and stand["instellingen"]["emby_url"] == "http://emby-proxy:8096",
                     reden((status, stand)))
        status, stand = roep("PUT", "/sleutels", {"emby_api_key": sleutels_waarden["emby"], "jelly_leon_api_key": sleutels_waarden["jl"]})
        bewijs.check("ASSISTENT", "sleutels ingesteld (stand toont alleen ja/nee)",
                     status == 200 and stand["sleutels"] == {"emby": True, "jelly_leon": True}, reden((status, stand)))
        bewijs.check("ASSISTENT", "overzetten vóór een proefrun geweigerd (409 akkoord_onvolledig)",
                     reden(roep("POST", "/overzetten", {"run": "20260101T000000000000Z-proefrun"})) == (409, "akkoord_onvolledig"))

        # 2. Inventaris (D07) en exportarchief.
        stand = stap("inventaris")
        inventaris = stand["laatste"]
        bewijs.check("JLT-70", "inventaris via de assistent: exit 0 en exportarchief",
                     inventaris["exitcode"] == 0 and inventaris["run"] is not None and pr.docker(
                         "exec", namen["jl"], "test", "-f", f"/config/data/jelly-leon/overname/runs/{inventaris['run']}/emby-export.json",
                         check=False).returncode == 0, inventaris)

        # 3. Proefrun: Jelly Leon ongewijzigd; rapport gelijk aan een CLI-proefrun tegen dezelfde servers.
        jl_voor = jl_beeld()
        stand = stap("proefrun")
        run1 = stand["laatste"]["run"]
        rapport1 = run(run1)["rapport"]
        bewijs.check("JLT-70", "proefrun via de assistent: exit 0, Jelly Leon ongewijzigd", stand["laatste"]["exitcode"] == 0
                     and jl_beeld() == jl_voor, stand["laatste"])
        bewijs.check("JLT-72", "proefrun: alle Emby-kijkgegevens verantwoord", rapport1["toestand"]["verantwoord"] is True)
        host_proxy = LoggendeProxy("127.0.0.1", p_emby, "emby-cli", alleen_get=True)
        cli = pr.Tool(uitvoer / "cli", host_proxy.url, jl_url, sleutels)
        cli.uitvoer.mkdir(exist_ok=True)
        _, cli1 = cli.draai("proefrun", *cli.basis())
        cli_rapport = pr.rapport_van(cli1)
        gelijk = {k: (rapport1[k], cli_rapport[k]) for k in ("inhoud_sha256", "plan_sha256", "plan_schrijfacties")}
        gelijk["verschillen"] = (sorted(rapport1["akkoord"]["verschillen"]), sorted(cli_rapport["akkoord"]["verschillen"]))
        bewijs.check("ASSISTENT", "rapport van de assistent gelijk aan de CLI-proefrun (inhoud, plan, verschillen)",
                     all(a == b for a, b in gelijk.values()), {k: a == b for k, (a, b) in gelijk.items()})

        # 4. Weigeringen zonder volledig akkoord.
        verschillen = rapport1["akkoord"]["verschillen"]
        bewijs.check("ASSISTENT", "overzetten zonder akkoord geweigerd (409 akkoord_onvolledig)",
                     reden(roep("POST", "/overzetten", {"run": run1})) == (409, "akkoord_onvolledig"))
        if verschillen:
            bewijs.check("ASSISTENT", "gedeeltelijk akkoord geweigerd (422) en niet opgeslagen",
                         akkoord(run1, verschillen[1:])[0] == 422 and run(run1)["akkoord"] is None, f"{len(verschillen)} verschillen")
        bewijs.check("ASSISTENT", "Jelly Leon ongewijzigd na de weigeringen", jl_beeld() == jl_voor)

        # 5. Volledig akkoord en overzetten; daarna de onafhankelijke grondwaarheid.
        status, a1 = akkoord(run1, verschillen)
        bewijs.check("ASSISTENT", "volledig akkoord opgeslagen", status == 200 and a1["akkoord_volledig"] is True)
        bewijs.check("ASSISTENT", "stand: overzetten mag alleen voor deze proefrun", roep("GET", "")[1]["mag"]["overzetten"] == run1)
        stand = stap("overzetten", {"run": run1})
        over1 = stand["laatste"]
        bewijs.check("JLT-70", "overzetten via de assistent: exit 0", over1["exitcode"] == 0, over1)
        rapport_over = run(over1["run"])["rapport"]
        jl_gebruikers = jl.gebruikers()
        pr.controleer_overname(bewijs, "JLT-70", items, waarheid, jl, jl_gebruikers, NAAR_JL, pr.afhandel_per_gebruiker(rapport_over), paden_jl)
        pr.controleer_rechten(bewijs, emby, jl, jl_gebruikers, uids, NAAR_JL, items)

        # 6. Eindakkoord: de tool bevestigt het met akkoord-controle.
        status, eind = akkoord(over1["run"], rapport_over["akkoord"]["verschillen"])
        bewijs.check("JLT-73", "eindakkoord: overstap toegestaan (akkoord-controle exit 0)",
                     status == 200 and (eind.get("controle") or {}).get("overstap_toegestaan") is True
                     and roep("GET", "")[1]["overstap_toegestaan"] is True, (eind or {}).get("controle"))

        # 7. Delta zonder wijziging: 0 schrijfacties gepland (JLT-71); daarna een echte delta.
        stand = stap("delta")
        rapport2 = run(stand["laatste"]["run"])["rapport"]
        bewijs.check("JLT-71", "delta zonder wijziging in Emby: 0 schrijfacties gepland", stand["laatste"]["exitcode"] == 0
                     and rapport2["plan_schrijfacties"] == 0, rapport2["plan_schrijfacties"])
        llama = per_sleutel["llama"]
        pr.zet_kijk(emby, uids["Bram"], paden_emby[llama.emby.pad], "gezien", ("2026-11-01T20:00:00Z", 1), spoor_log)  # type: ignore[union-attr]
        stand = stap("delta")
        run3 = stand["laatste"]["run"]
        rapport3 = run(run3)["rapport"]
        akkoord(run3, rapport3["akkoord"]["verschillen"])
        stand = stap("overzetten", {"run": run3})
        bram = pr.jl_toestand(jl, jl.gebruikers()["Bram"]["Id"])
        bewijs.check("JLT-73", "delta overgezet: de nieuwe Emby-kijkstatus staat in Jelly Leon",
                     rapport3["plan_schrijfacties"] > 0 and stand["laatste"]["exitcode"] == 0
                     and any(bram.get(pl.pad, {}).get("gezien") for pl in llama.jl),
                     {"gepland": rapport3["plan_schrijfacties"], "exit": stand["laatste"]["exitcode"]})

        # 8. Exitcode 9 (Emby-adres = eigen adres): overzetten en delta blijven dicht, ook na een andere stap.
        jl_voor = jl_beeld()
        roep("PUT", "/instellingen", {"emby_url": "http://127.0.0.1:8096", "paden": [f"{pr.EMBY_ROOT}={pr.JL_ROOT}"],
                                      "gebruikers": ["beheerder=jlbeheer"]})
        stand = stap("proefrun")
        bewijs.check("ASSISTENT", "doel = bron: exitcode 9 en doel_gestopt", stand["laatste"]["exitcode"] == 9
                     and stand["doel_gestopt"] is True and stand["mag"] == {"overzetten": None, "delta": False}, stand["laatste"])
        stand = stap("inventaris")
        bewijs.check("ASSISTENT", "na een volgende stap blijft het dicht (doel_gestopt)", stand["doel_gestopt"] is True
                     and stand["laatste"]["exitcode"] != 9, stand["laatste"])
        bewijs.check("ASSISTENT", "overzetten en delta geweigerd (409 doel_niet_bevestigd)",
                     reden(roep("POST", "/overzetten", {"run": run3})) == (409, "doel_niet_bevestigd")
                     and reden(roep("POST", "/delta")) == (409, "doel_niet_bevestigd"))
        bewijs.check("ASSISTENT", "0 schrijfacties in Jelly Leon na exitcode 9", jl_beeld() == jl_voor)
        roep("PUT", "/instellingen", {"emby_url": "http://emby-proxy:8096", "paden": [f"{pr.EMBY_ROOT}={pr.JL_ROOT}"],
                                      "gebruikers": ["beheerder=jlbeheer"]})
        stand = stap("proefrun")
        bewijs.check("ASSISTENT", "nieuwe geslaagde proefrun heft doel_gestopt op", stand["laatste"]["exitcode"] == 0
                     and stand["doel_gestopt"] is False)

        # 9. Toegang: anoniem 401, API-sleutel en gewone gebruiker 403 (de Hub en de AI hebben hier geen route).
        assert jl.admin
        wachtwoord = "Gewoon-Proef-2026!"  # gitleaks:allow - synthetisch testwachtwoord
        jl.admin.doe("POST", "/Users/New", body={"Name": "gewoon", "Password": wachtwoord})
        token = jl.anoniem.doe("POST", "/Users/AuthenticateByName", body={"Username": "gewoon", "Pw": wachtwoord})["AccessToken"]
        gewoon = {"Authorization": pr.JL_CLIENT + f', Token="{token}"'}
        sleutel = {"Authorization": pr.JL_CLIENT + f', Token="{sleutels_waarden["jl"]}"'}
        toegang = {"anoniem": r.roep("GET", "")[0], "api_sleutel": r.roep("GET", "", kop=sleutel)[0],
                   "gewoon": r.roep("GET", "", kop=gewoon)[0], "gewoon_proefrun": r.roep("POST", "/proefrun", kop=gewoon)[0]}
        bewijs.check("ASSISTENT", "anoniem 401; API-sleutel en gewone gebruiker 403", toegang == {
            "anoniem": 401, "api_sleutel": 403, "gewoon": 403, "gewoon_proefrun": 403}, toegang)

        # 10. Verkeer naar Emby (zijcontainer) en sleutels.
        pr.docker("stop", "-t", "20", namen["proxy"])
        regels = [json.loads(x) for x in (werk / "proxylog" / "proxy-emby.jsonl").read_text(encoding="utf-8").splitlines()]
        regels += host_proxy.regels
        from emby_overname.emby import WITTE_LIJST_GET  # noqa: PLC0415

        methodes = Counter(x["methode"] for x in regels)
        bewijs.check("JLT-73", "0 verzoeken anders dan GET naar Emby (assistent en CLI)",
                     bool(regels) and set(methodes) == {"GET"}, dict(methodes))
        buiten = sorted({x["pad"] for x in regels if not any(w.match(x["pad"]) for w in WITTE_LIJST_GET)})
        bewijs.check("JLT-73", "alleen routes van de witte lijst; geen sleutel in een URL",
                     not buiten and not any(x["sleutel_in_url"] for x in regels), buiten[:10])
        bewijs.data["verkeer_emby"] = {"verzoeken": len(regels), "methodes": dict(methodes)}
        logs = pr.docker("logs", namen["jl"], check=False)
        (uitvoer / "docker-jl.log").write_text(logs.stdout + logs.stderr, encoding="utf-8")
        pr.docker("stop", "-t", "30", namen["jl"])
        terug_naar_mij(werk)
        lekken = []
        bronnen = [werk / "jl-config/data/jelly-leon/overname", werk / "jl-config/log", werk / "proxylog", uitvoer / "cli",
                   uitvoer / "docker-jl.log"]
        for bron in bronnen:
            for pad in [bron] if bron.is_file() else bron.rglob("*"):
                if pad.is_file():
                    inhoud = pad.read_bytes()
                    lekken += [f"{pad.name}:{n}" for n, w in sleutels_waarden.items() if w.encode() in inhoud]
        lekken += [f"antwoord:{n}" for ruw in antwoorden for n, w in sleutels_waarden.items() if w.encode() in ruw]
        bewijs.check("JLT-73", "geen sleutel in werkmap, rapporten, logs, proxylog of antwoorden", not lekken, lekken[:10])
        code = 0 if all(c["ok"] for c in bewijs.data["controles"]) else 1
    except Exception as fout:  # noqa: BLE001 - de proef eindigt altijd met een bewijsbestand
        bewijs.check("ASSISTENT", "proef doorlopen zonder fout", False, f"{type(fout).__name__}: {fout}")
        bewijs.data["diagnose"] = {n: pr.docker("ps", "-a", "--filter", f"name={n}", "--format", "{{.Status}}", check=False).stdout.strip()
                                   for n in gestart}
        code = 1
    finally:
        if host_proxy:
            host_proxy.stop()
        if not args.behoud:
            for naam in reversed(gestart):
                pr.docker("rm", "-f", naam, check=False)
            pr.docker("network", "rm", netwerk, check=False)
            if (werk / "jl-config").exists():
                terug_naar_mij(werk)
        bewijs.schrijf(uitvoer / "assistent-bewijs.json")
    return code


if __name__ == "__main__":
    raise SystemExit(main())
