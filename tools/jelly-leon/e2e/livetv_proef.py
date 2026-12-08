#!/usr/bin/env python3
# ruff: noqa: E501
"""Containerproef Live-tv en DVR (S-G4-53, B03-012 serverdeel).

Eén wegwerpcontainer op localhost met stock Jellyfin 12.x en de gebouwde plugin-DLL, plus een nagebootste M3U-tuner en XMLTV-gids die als
kleine HTTP-server op het containernetwerk van deze machine draait (geen echte tuner, antenne, gidsprovider of account).

Bewijst tegen de live plugin: twee overlappende opnames op één tuner geven vooraf een overlapmelding; een herstart van de server tijdens een
geplande opname laat de planner hervatten zonder dubbele of verloren opname; (a) een opnamepad in een mediamap (ook via een koppeling) wordt
geweigerd en er wordt niets aangemaakt; (b) een vol quotum weigert een nieuwe opname; (c) een gewone kijker krijgt 403 op alle beheerroutes;
(d) met de module uit geven alle eigen routes 404 en blijft upstream Live TV (tuner en kanalen) werken.

De opname-uitvoering zelf blijft upstream; deze proef bewijst de administratie en grenzen, geen ontvangst. Exitcode 0 = alles in orde.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import uuid
from datetime import UTC, datetime, timedelta
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))
sys.path.insert(0, str(E2E))

from b03h.jfapi import HttpFout, Jellyfin  # noqa: E402
from plugin_proef import PLUGIN_DLL, Server, docker  # noqa: E402

ADMIN, KIJKER = "jl-s-g4-53-beheer", "jl-s-g4-53-kijker"
LT = "/media/v1/livetv/"
KANALEN = ("Proefkanaal A", "Proefkanaal B")


def idem() -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4())}


def iso(t: datetime) -> str:
    return t.strftime("%Y-%m-%dT%H:%M:%SZ")


class Nagebootst(BaseHTTPRequestHandler):
    """M3U-tuner en XMLTV-gids met twee kanalen en vaste programma's."""

    def log_message(self, *_: Any) -> None:  # stil
        return

    def do_GET(self) -> None:  # noqa: N802
        nu = datetime.now(UTC)
        if self.path.startswith("/lineup.m3u"):
            tekst = "#EXTM3U\n" + "".join(
                f'#EXTINF:-1 tvg-id="jl{i}" tvg-name="{n}" tvg-chno="{i}",{n}\nhttp://{self.headers["Host"]}/stream/{i}.ts\n' for i, n in enumerate(KANALEN, 1))
            type_ = "audio/mpegurl"
        elif self.path.startswith("/gids.xml"):
            def t(x: datetime) -> str:
                return x.strftime("%Y%m%d%H%M%S +0000")
            programma = "".join(f'<programme start="{t(nu + timedelta(hours=h))}" stop="{t(nu + timedelta(hours=h + 1))}" channel="jl{i}"><title>Proefprogramma {h}</title></programme>'
                                for i in (1, 2) for h in range(0, 4))
            tekst = '<?xml version="1.0"?><tv>' + "".join(f'<channel id="jl{i}"><display-name>{n}</display-name></channel>' for i, n in enumerate(KANALEN, 1)) + programma + "</tv>"
            type_ = "application/xml"
        else:
            self.send_response(404)
            self.end_headers()
            return
        data = tekst.encode()
        self.send_response(200)
        self.send_header("Content-Type", type_)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)


class Proef:
    def __init__(self, werk: Path, args: argparse.Namespace) -> None:
        self.werk, self.args = werk, args
        self.resultaten: list[tuple[str, bool, str]] = []
        self.rapport: dict[str, Any] = {}

    def test(self, naam: str, ok: bool, detail: Any = "") -> bool:
        detail = detail.decode("utf-8", "replace") if isinstance(detail, bytes) else detail
        self.resultaten.append((naam, bool(ok), detail))
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {detail[:300]}", flush=True)
        return bool(ok)

    def eigenaar(self, wie: str) -> None:
        subprocess.run(["docker", "run", "--rm", "--network", "none", "--user", "0:0", "--entrypoint", "/bin/chown",
                        "-v", f"{self.server.map}:/w", self.args.image, "-R", wie, "/w"], check=True, capture_output=True, timeout=300)

    def start(self) -> None:
        # Nagebootste tuner en gids: luistert op het bridge-adres van de docker-host, alleen bereikbaar voor containers op deze machine.
        gateway = docker("network", "inspect", "bridge", "--format", "{{(index .IPAM.Config 0).Gateway}}").stdout.strip()
        self.tuner = ThreadingHTTPServer((gateway, 0), Nagebootst)
        threading.Thread(target=self.tuner.serve_forever, daemon=True).start()
        self.basis = f"http://{gateway}:{self.tuner.server_address[1]}"
        media = self.werk / "media"
        (media / "films").mkdir(parents=True, exist_ok=True)
        self.server = Server("jl-s-g4-53-server", self.args.image, self.werk / "data", media, appgebruiker="568:568")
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
        self.inloggen(wizard=True)
        self.jf.bibliotheek("Films", "movies", ["/media/films"])

    def inloggen(self, wizard: bool = False) -> None:
        self.jf = Jellyfin(self.server.url)
        if wizard:
            self.jf.wizard(ADMIN, self.args.wachtwoord)
            self.jf.gebruiker(KIJKER, self.args.wachtwoord)
        else:
            self.jf.login(ADMIN, self.args.wachtwoord)
        self.kijker = Jellyfin(self.server.url)
        self.kijker.login(KIJKER, self.args.wachtwoord)

    def herstart(self) -> None:
        """Stopt en start dezelfde container (zelfde datamap); de poort kan wijzigen."""
        docker("stop", "-t", "60", self.server.container_id)
        docker("start", self.server.container_id)
        adres = docker("port", self.server.container_id, "8096/tcp").stdout.strip()
        self.server.url = f"http://{adres}"
        from b03h.jfapi import wacht_klaar
        wacht_klaar(self.server.url, timeout=300)
        self.inloggen()

    def module(self, aan: bool) -> None:
        _, _, koppen = self.jf.a.ruw("GET", "/media/v1/modules")
        etag = {k.lower(): v for k, v in koppen.items()}.get("etag", "")
        self.jf.a.doe("PUT", "/media/v1/modules/livetv", body={"enabled": aan}, headers={**idem(), "If-Match": etag})

    def instellingen(self) -> tuple[dict[str, Any], str]:
        _, tekst, koppen = self.jf.a.ruw("GET", LT + "settings")
        return json.loads(tekst), {k.lower(): v for k, v in koppen.items()}["etag"]

    def zet(self, **wijz: Any) -> tuple[int, Any]:
        huidig, etag = self.instellingen()
        status, tekst, _ = self.jf.a.ruw("PUT", LT + "settings", None, {**huidig, **wijz}, {**idem(), "If-Match": etag})
        return status, json.loads(tekst) if tekst else None

    def opname_body(self, kanaal: str, start: datetime, minuten: int) -> dict[str, Any]:
        return {"title": f"Proef {kanaal}", "channel_id": kanaal, "tuner_id": "mock", "start": iso(start), "end": iso(start + timedelta(minutes=minuten))}

    def lijst(self) -> dict[str, str]:
        _, tekst, _ = self.jf.a.ruw("GET", LT + "recordings")
        return {o["id"]: o["status"] for o in json.loads(tekst)["items"]}

    def upstream_kanalen(self) -> int:
        return len(self.jf.a.doe("GET", "/LiveTv/Channels")["Items"])

    def draai(self) -> None:
        a = self.jf.a
        routes = [("GET", "status"), ("GET", "settings"), ("PUT", "settings"), ("POST", "overlap-check"), ("GET", "recordings"), ("POST", "recordings"),
                  ("POST", f"recordings/{uuid.uuid4()}/cancel"), ("POST", "retention/run")]

        # Upstream Live TV met de nagebootste tuner en gids (module nog uit = stock-gedrag).
        tuner = a.doe("POST", "/LiveTv/TunerHosts", body={"Type": "m3u", "Url": self.basis + "/lineup.m3u", "FriendlyName": "Nagebootste tuner", "ImportFavoritesOnly": False,
                                                          "AllowHWTranscoding": False, "TunerCount": 1})
        a.doe("POST", "/LiveTv/ListingProviders", body={"Type": "xmltv", "Path": self.basis + "/gids.xml", "EnableAllTuners": True})
        for _ in range(60):
            n = self.upstream_kanalen()
            if n >= 2:
                break
            time.sleep(2)
        stock_kanalen = self.upstream_kanalen()
        self.test("upstream Live TV ziet de nagebootste tuner (2 kanalen) met de module uit", stock_kanalen == 2, f"kanalen={stock_kanalen} tuner={tuner.get('Id')}")

        # (d) module uit: 404 op alle routes.
        uit = [self.jf.a.ruw(m, LT + p, None, {} if m != "GET" else None, {**idem(), "If-Match": '"x"'} if m != "GET" else None)[0] for m, p in routes]
        self.test("(d) module uit: alle eigen routes geven 404", set(uit) == {404}, str(uit))
        self.module(True)
        self.test("module aan: upstream Live TV geeft nog dezelfde kanalen", self.upstream_kanalen() == stock_kanalen, "")

        # (c) gewone kijker: 403 op alle beheerroutes.
        kijk = [self.kijker.a.ruw(m, LT + p, None, {} if m != "GET" else None, {**idem(), "If-Match": '"x"'} if m != "GET" else None)[0] for m, p in routes]
        self.test("(c) gewone kijker: 403 op alle beheerroutes", set(kijk) == {403}, str(kijk))

        # (a) opnamepad in een mediamap, via een koppeling, of boven een mediamap: geweigerd, niets aangemaakt.
        koppeling = self.server.config / "schijnmap"
        subprocess.run(["docker", "exec", self.server.container_id, "ln", "-s", "/media/films", "/config/schijnmap"], check=True, capture_output=True)
        tuners = [{"id": "mock", "max_concurrent": 1, "url": self.basis + "/lineup.m3u"}]
        basis = {"quota_mb": 100, "min_free_mb": 0, "retention_days": 14, "gpu_lane_slots": 0, "tuners": tuners}
        for pad in ("/media/films/dvr", "/config/schijnmap/dvr", "/media", "relatief"):
            status, antwoord = self.zet(recording_path=pad, **basis)
            self.test(f"(a) opnamepad {pad} wordt geweigerd (422, code uit de catalogus)", status == 422 and antwoord["code"] == "validation_error", f"{status} {antwoord and antwoord.get('details')}")
        self.test("(a) er is niets in de mediamap aangemaakt", not (self.werk / "media" / "films" / "dvr").exists() and not list((self.werk / "media").rglob("dvr")), "")
        gaf = self.jf.a.ruw("PUT", LT + "settings", None, {**basis, "recording_path": "/config/dvr", "tuners": [{"id": "mock", "max_concurrent": 1, "url": "http://127.0.0.1:8096"}]},
                            {**idem(), "If-Match": self.instellingen()[1]})[0]
        self.test("tunerhost naar de server zelf (loopback) wordt geweigerd (422)", gaf == 422, str(gaf))

        # Geldige instellingen; een geldige opnamemap onder /config (schrijfbaar, geen mediamap).
        status, _ = self.zet(recording_path="/config/dvr-opnamen", **basis)
        self.test("een eigen opnamemap buiten de mediamappen wordt aanvaard", status == 200, str(status))

        # Overlap vooraf, twee opnames op één tuner.
        nu = datetime.now(UTC)
        eerste_start = nu + timedelta(seconds=75)
        r1 = a.ruw("POST", LT + "recordings", None, self.opname_body(KANALEN[0], eerste_start, 20), idem())
        eerste = json.loads(r1[1])
        self.test("eerste opname wordt gepland", r1[0] == 200 and eerste["status"] == "gepland", str(r1[0]))
        vooraf = a.ruw("POST", LT + "overlap-check", None, self.opname_body(KANALEN[1], eerste_start + timedelta(minutes=5), 20), idem())
        v = json.loads(vooraf[1])
        self.test("overlapmelding vooraf met beperking en conflicterende opname", vooraf[0] == 200 and v["overlap"] and v["constraints"][0]["code"] == "tuner_capacity"
                  and v["conflicts"][0]["id"] == eerste["id"], vooraf[1][:200])
        r2 = a.ruw("POST", LT + "recordings", None, self.opname_body(KANALEN[1], eerste_start + timedelta(minutes=5), 20), idem())
        self.test("tweede overlappende opname wordt niet gepland (409 recording_overlap)", r2[0] == 409 and json.loads(r2[1])["details"]["reason"] == "recording_overlap", f"{r2[0]}")
        # Een tweede opname die tijdens de stilstand volledig voorbij zal zijn.
        korte = json.loads(a.ruw("POST", LT + "recordings", None, self.opname_body(KANALEN[0], nu + timedelta(minutes=30), 5), idem())[1])
        # (korte start later dan de eerste, zonder overlap: eerste eindigt 20 min na start.)

        # (b) quotum vol: een vol bestand in de opnamemap, daarna een nieuwe opname.
        # Eerst herstart tijdens de geplande opname.
        docker("stop", "-t", "60", self.server.container_id)
        wacht = (eerste_start - datetime.now(UTC)).total_seconds() + 20
        if wacht > 0:
            time.sleep(wacht)
        docker("start", self.server.container_id)
        adres = docker("port", self.server.container_id, "8096/tcp").stdout.strip()
        self.server.url = f"http://{adres}"
        from b03h.jfapi import wacht_klaar
        wacht_klaar(self.server.url, timeout=300)
        self.inloggen()
        stand: dict[str, str] = {}
        for _ in range(40):
            stand = self.lijst()
            if stand.get(eerste["id"]) == "bezig":
                break
            time.sleep(5)
        self.test("na de herstart is de geplande opname hervat (bezig), niet verloren", stand.get(eerste["id"]) == "bezig", str(stand))
        self.test("na de herstart is er geen dubbele opname", list(stand).count(eerste["id"]) == 1 and len(stand) == 2, str(stand))
        # Tweede herstart terwijl hij bezig is: blijft precies één bezige opname.
        self.herstart()
        tijd = time.time() + 120
        stand2: dict[str, str] = {}
        while time.time() < tijd:
            stand2 = self.lijst()
            if stand2.get(eerste["id"]) == "bezig":
                break
            time.sleep(5)
        self.test("een tweede herstart tijdens de opname houdt één lopende opname (geen dubbele)", stand2.get(eerste["id"]) == "bezig" and list(stand2.values()).count("bezig") == 1
                  and len(stand2) == 2, str(stand2))
        self.test("de latere opname blijft gepland", stand2.get(korte["id"]) == "gepland", str(stand2))

        subprocess.run(["docker", "exec", self.server.container_id, "sh", "-c", "head -c 2097152 /dev/zero > /config/dvr-opnamen/vol.bin"], check=True, capture_output=True)
        status, _ = self.zet(recording_path="/config/dvr-opnamen", **{**basis, "quota_mb": 1})
        r3 = self.jf.a.ruw("POST", LT + "recordings", None, self.opname_body(KANALEN[0], datetime.now(UTC) + timedelta(hours=5), 10), idem())
        self.test("(b) quotum vol: geen nieuwe opname en een duidelijke melding (409 recording_quota_full)", r3[0] == 409 and json.loads(r3[1])["details"]["reason"] == "recording_quota_full", r3[1][:200])
        self.test("(b) er is niets bijgekomen", len(self.lijst()) == 2, str(self.lijst()))
        _ = koppeling

        # Aan het eind (d) opnieuw: module uit = 404 en upstream werkt nog.
        self.module(False)
        uit2 = [self.jf.a.ruw(m, LT + p, None, {} if m != "GET" else None, {**idem(), "If-Match": '"x"'} if m != "GET" else None)[0] for m, p in routes]
        self.test("(d) module uit na gebruik: 404 op alle routes en upstream Live TV ongewijzigd", set(uit2) == {404} and self.upstream_kanalen() == stock_kanalen, str(uit2))


def ok_tot(proef: Proef) -> bool:
    return bool(proef.resultaten) and all(r[1] for r in proef.resultaten)


def main() -> int:
    p = argparse.ArgumentParser(description="Containerproef Live-tv en DVR (S-G4-53).")
    p.add_argument("--image", required=True)
    p.add_argument("--plugin-map", type=Path, required=True)
    p.add_argument("--werkmap", type=Path, default=None)
    p.add_argument("--rapport", type=Path, default=None)
    p.add_argument("--wachtwoord", default="Pr0ef-" + uuid.uuid4().hex[:12])
    args = p.parse_args()
    if not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    werk = Path(tempfile.mkdtemp(prefix="jl-s-g4-53-", dir=args.werkmap))
    proef = Proef(werk, args)
    try:
        proef.start()
        proef.draai()
    except (HttpFout, RuntimeError, AssertionError, subprocess.CalledProcessError, KeyError, StopIteration, IndexError, OSError) as fout:
        proef.test("proef zonder uitzondering", False, f"{type(fout).__name__}: {fout} {getattr(fout, 'stderr', '')}")
    finally:
        srv = getattr(proef, "server", None)
        if srv is not None:
            if not ok_tot(proef) and srv.container_id:
                print(docker("logs", "--tail", "40", srv.container_id, check=False).stdout[-3000:])
            srv.ruim_op()
            proef.eigenaar(f"{os.getuid()}:{os.getgid()}")
        if hasattr(proef, "tuner"):
            proef.tuner.shutdown()
        if args.rapport:
            args.rapport.write_text(json.dumps({"resultaten": proef.resultaten, **proef.rapport}, indent=1, ensure_ascii=False), encoding="utf-8")
    ok = bool(proef.resultaten) and all(r[1] for r in proef.resultaten)
    print(f"livetv_proef: {'in orde' if ok else 'MISLUKT'} ({sum(r[1] for r in proef.resultaten)}/{len(proef.resultaten)})")
    if os.environ.get("JL_BEWAAR_WERKMAP") != "1" and ok:
        shutil.rmtree(werk, ignore_errors=True)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
