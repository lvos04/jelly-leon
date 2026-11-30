#!/usr/bin/env python3
"""B03-039 / JLT-19: prestatie van F2 bij 10 000 items in het exclusieve meetslot (BOUWPLAN F2.9.6).

Eén keer zaaien op stock (bibliotheek van ``b03h.f2_schaal``: 10 000 films, 10 gebruikers met elk 200 bekeken titels),
dan per run een wegwerpserver op een kopie van die datamap, stock en Jelly Leon afwisselend (``meetslot.ab_volgorde``).
Per run (``meetslot.run``): loadavg, CPU en zware sloten; een run boven de lastgrens is ongeldig en telt mee als
ongeldig, nooit als mislukt of geslaagd. Gemeten:

- stock en Jelly Leon: p95 van ``/Items/{id}/Similar`` (zelfde items, zelfde gebruikers) en de PSS/RSS van het
  jellyfin-proces (``/proc/1/smaps_rollup``) na het opstarten en na de leesronde;
- Jelly Leon: de thuisrij ``/media/v1/recommendations/home`` koud (eerste verzoek per gebruiker na de start) en warm,
  en een volledige herberekening (``model.last_rebuild_ms``; de engine rekent op één thread). De herberekening start pas
  na de rusttijd van de planner na de serverstart (HervatNaMinuten);
- gelezen media: inotify op de inode van het stubbestand (alle 10 000 films zijn er harde links naar) telt elke open
  en leesactie van welk proces ook tijdens de leesronde en de herberekening; de eis is 0.

Daarna één pauzeproef op Jelly Leon: met een actieve Direct Play-sessie en daarna een software-transcode van een
HEVC-HDR-clip blijft een aangevraagde herberekening wachten (planner: geen licht werk); na de sessies hervat en voltooit
zij. Het pauzeren tussen twee profielen van een al lopende herberekening toont de plugintest
``Herberekening_PauzeertTussenProfielenBijKijksessie_EnHervat``.

Lokaal (alleen testgegevens, nooit de NAS):
    stackslot nice -n 10 env B03_LASTGRENS=2.0 python3 tools/jelly-leon/e2e/aanbeveling_prestatie.py \\
        --image <stock 12.4> --plugin-map <Release-map met de DLL> --werkmap <ketenmap> \\
        --rapport docs/platform-v2/test-evidence/jlt-19-prestatie-aanbevelingen.json
"""

from __future__ import annotations

import argparse
import ctypes
import json
import math
import os
import random
import struct
import sys
import tempfile
import threading
import time
import traceback
import uuid
from contextlib import ExitStack, contextmanager
from ipaddress import IPv4Address
from pathlib import Path
from socket import INADDR_LOOPBACK
from typing import Any

E2E = Path(__file__).resolve().parent
sys.path.insert(0, str(E2E.parents[1] / "b03-harnas"))
sys.path.insert(0, str(E2E))

from b03h import f2_schaal, meetslot  # noqa: E402
from b03h.jfapi import wacht_klaar  # noqa: E402
from belastingtest import Stroom  # noqa: E402
from plugin_proef import BEHEER, Server, Sessie, docker, eerste_beheerder, wacht_op_taken  # noqa: E402
from similar_proef import appopslag, schakel, stel_volgorde  # noqa: E402
from upstream_gedrag_runtime import maak_testfilm  # noqa: E402

GRENZEN = {"home_koud_p95_ms": 250.0, "home_warm_p95_ms": 50.0, "similar_factor": 1.5, "extra_pss_mib": 200.0,
           "herberekening_s": 120.0, "media_leesacties": 0}
MIN_GELDIG = 3
SYSTEMEN = ("stock", "jellyleon")
NAAMPREFIX = "jlt19"
APPGEBRUIKER = "568:568"
SIMILAR_N = 60
WARM_N = 5
OPWARMEN = 5
REBUILD_WACHT_S = 1200.0
# Lang genoeg dat de software-transcode tijdens de hele pauzeproef loopt (de planner telt alleen een lopende ffmpeg).
HDR_S = 600


# ------------------------------------------------------------------------------------------------- rekenwerk
def p95(waarden: list[float]) -> float:
    """Nearest-rank: de kleinste waarde waaronder minstens 95 % van de metingen valt."""
    if not waarden:
        raise ValueError("lege reeks")
    s = sorted(waarden)
    return s[max(0, math.ceil(0.95 * len(s)) - 1)]


def beoordeel(runs: list[dict[str, Any]], grenzen: dict[str, float] = GRENZEN, min_geldig: int = MIN_GELDIG) -> dict[str, Any]:
    """Telt geldige en ongeldige runs apart en toetst de grenzen alleen op geldige paren (stock + Jelly Leon per run).

    Een ongeldige run (belasting) verdwijnt nooit stil: hij staat met zijn reden in ``ongeldig``. Zonder ``min_geldig``
    geldige paren is de uitkomst NIET GEMETEN, niet mislukt."""
    per_run: dict[int, dict[str, dict]] = {}
    for r in runs:
        per_run.setdefault(r["run"], {})[r["systeem"]] = r
    ongeldig = [{"run": r["run"], "systeem": r["systeem"], "reden": r["last"]["reden"] or r.get("fout", "")}
                for r in runs if not r["last"]["geldig"] or r.get("fout")]
    paren = [p for n, p in sorted(per_run.items())
             if set(p) == set(SYSTEMEN) and all(x["last"]["geldig"] and not x.get("fout") for x in p.values())]
    uit: dict[str, Any] = {"runs_totaal": len(runs), "ongeldig": ongeldig, "geldige_paren": len(paren)}
    if len(paren) < min_geldig:
        uit["uitkomst"] = "NIET GEMETEN"
        uit["reden"] = f"{len(paren)} geldige paren, minstens {min_geldig} nodig"
        return uit
    jl = [p["jellyleon"] for p in paren]
    st = [p["stock"] for p in paren]
    waarden = {
        "home_koud_p95_ms": p95([v for r in jl for v in r["home_koud_ms"]]),
        "home_warm_p95_ms": p95([v for r in jl for v in r["home_warm_ms"]]),
        "similar_p95_ms": p95([v for r in jl for v in r["similar_ms"]]),
        "similar_stock_p95_ms": p95([v for r in st for v in r["similar_ms"]]),
        "extra_pss_mib": max(j["pss_na_mib"] - s["pss_na_mib"] for j, s in zip(jl, st, strict=True)),
        "herberekening_s": max(r["herberekening_ms"] / 1000 for r in jl),
        "media_leesacties": sum(r["media_leesacties"] for r in jl),
    }
    waarden["similar_factor"] = round(waarden["similar_p95_ms"] / max(waarden["similar_stock_p95_ms"], 0.001), 3)
    if all("home_tijdens_voorladen_ms" in r for r in jl):
        waarden["info_home_tijdens_voorladen_p95_ms"] = p95([v for r in jl for v in r["home_tijdens_voorladen_ms"]])
    if all("home_na_herberekening_ms" in r for r in jl):
        waarden["info_home_na_herberekening_p95_ms"] = p95([v for r in jl for v in r["home_na_herberekening_ms"]])
    oordeel = {k: waarden[k] <= g for k, g in grenzen.items()}
    uit.update(waarden={k: round(v, 3) if isinstance(v, float) else v for k, v in waarden.items()}, grenzen=grenzen,
               binnen_grens=oordeel, uitkomst="Sim-geslaagd" if all(oordeel.values()) else "Sim-mislukt")
    return uit


# ------------------------------------------------------------------------------------------------- media-teller
class MediaTeller:
    """Telt IN_OPEN en IN_ACCESS op één inode via inotify (ook vanuit containers via de bind-mount)."""

    IN_ACCESS, IN_OPEN, IN_NONBLOCK = 0x1, 0x20, 0o4000

    def __init__(self, pad: Path) -> None:
        self._libc = ctypes.CDLL(None, use_errno=True)
        self.fd = self._libc.inotify_init1(self.IN_NONBLOCK)
        if self.fd < 0 or self._libc.inotify_add_watch(self.fd, os.fsencode(pad), self.IN_ACCESS | self.IN_OPEN) < 0:
            raise OSError(ctypes.get_errno(), "inotify niet beschikbaar")

    def lees(self) -> int:
        """Aantal gebeurtenissen sinds de vorige aanroep."""
        n = 0
        while True:
            try:
                blok = os.read(self.fd, 65536)
            except BlockingIOError:
                return n
            i = 0
            while i < len(blok):
                _, _, _, lengte = struct.unpack_from("iIII", blok, i)
                n += 1
                i += 16 + lengte

    def sluit(self) -> None:
        os.close(self.fd)


# ------------------------------------------------------------------------------------------------- servers
class MeetServer(Server):
    """Wegwerpserver met de ontwikkelvlag (geen MediaGuard op deze machine) en media alleen-lezen."""

    def start(self) -> dict[str, Any]:
        self.config.mkdir(mode=0o700, parents=True, exist_ok=True)
        (self.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.container_id = docker(
            "create", "--name", self.naam, "--user", self.appgebruiker, "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges", "--memory", self.geheugen, "--cpus", "2", "-e", "TZ=UTC",
            "-e", "JELLY_LEON_ONTWIKKELMACHINE=1", "-p", f"{IPv4Address(INADDR_LOOPBACK)}::8096",
            "-v", f"{self.config}:/config", "-v", f"{self.map / 'cache'}:/cache", "-v", f"{self.media}:/media:ro",
            self.image).stdout.strip()
        docker("start", self.container_id)
        self.url = f"http://{docker('port', self.container_id, '8096/tcp').stdout.strip()}"
        return wacht_klaar(self.url, timeout=600)


def geheugen_mib(server: Server) -> dict[str, float]:
    """PSS en RSS van het jellyfin-proces (PID 1 in de container), niet de cgroup (die telt de paginacache mee)."""
    uit = docker("exec", server.container_id, "sh", "-c", "cat /proc/1/comm /proc/1/smaps_rollup").stdout.splitlines()
    if not uit or uit[0].strip() != "jellyfin":
        raise ValueError("PID 1 in de container is niet jellyfin")
    kb = {r.split(":")[0]: int(r.split()[1]) for r in uit[1:] if r.split(":")[0] in ("Pss", "Rss")}
    return {"pss_mib": round(kb["Pss"] / 1024, 1), "rss_mib": round(kb["Rss"] / 1024, 1)}


def ms(functie) -> float:
    begin = time.perf_counter()
    functie()
    return round((time.perf_counter() - begin) * 1000, 2)


@contextmanager
def draai(naam: str, image: str, werk: Path, media: Path, zaad: Path | None, plugin: Path | None):
    # De plugin eist eigen opslag van de app-gebruiker 568 met 0700; appopslag maakt en ruimt die op als 568.
    with appopslag(image, werk, zaad, plugin):
        server = MeetServer(f"{NAAMPREFIX}-{werk.name}-{uuid.uuid4().hex[:6]}", image, werk, media, geheugen="3g",
                            appgebruiker=APPGEBRUIKER)
        try:
            server.start()
            yield server
            server.stop()
        finally:
            server.ruim_op()


# ------------------------------------------------------------------------------------------------- zaaien
def maak_media(image: str, media: Path) -> Path:
    """Stub (h264, 2 s) en een HEVC-HDR-clip van HDR_S seconden, beide met de ffmpeg van de image; geeft het stubpad."""
    (media / "Films").mkdir(parents=True)
    hdr = media / "Proef" / "HDR proefclip (2026)"
    hdr.mkdir(parents=True)
    maak_testfilm(image, media)
    stub = media / "Proeffilm.mkv"
    docker("run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "--cap-drop", "ALL",
           "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", "-v", f"{hdr}:/out", image, "-v", "error",
           "-f", "lavfi", "-i", f"testsrc2=size=1280x720:rate=24:duration={HDR_S}", "-f", "lavfi", "-i", f"sine=frequency=440:duration={HDR_S}",
           "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le",
           "-x265-params", "hdr10=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:log-level=error",
           "-color_primaries", "bt2020", "-color_trc", "smpte2084", "-colorspace", "bt2020nc",
           "-c:a", "aac", "/out/HDR proefclip (2026).mkv", timeout=900)
    return stub


def zaai(image: str, werk: Path, media: Path, wachtwoord: str, log) -> tuple[Path, dict[str, Any]]:
    cat = f2_schaal.catalogus()
    kijk = f2_schaal.interacties(cat)
    server = MeetServer(f"{NAAMPREFIX}-zaad-{uuid.uuid4().hex[:6]}", image, werk, media, geheugen="3g",
                        appgebruiker=APPGEBRUIKER)
    try:
        server.start()
        beheer = eerste_beheerder(server, wachtwoord)
        api = beheer.http
        for naam, pad in (("films", "/media/Films"), ("proef", "/media/Proef")):
            opties = {"PathInfos": [{"Path": pad}], "EnableRealtimeMonitor": False, "SaveLocalMetadata": False,
                      "EnableChapterImageExtraction": False, "EnableTrickplayImageExtraction": False,
                      "MetadataSavers": [], "TypeOptions": [{"Type": "Movie", "MetadataFetchers": [], "ImageFetchers": [],
                                                             "SimilarItemProviders": [], "SimilarItemProviderOrder": []}]}
            api.doe("POST", "/Library/VirtualFolders", {"name": naam, "collectionType": "movies", "refreshLibrary": "false"},
                    {"LibraryOptions": opties})
        begin = time.monotonic()
        api.doe("POST", "/Library/Refresh")
        while True:
            n = api.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie", "limit": 0})["TotalRecordCount"]
            if n >= len(cat) + 1:
                break
            if time.monotonic() - begin > 7200:
                raise ValueError(f"scan te traag: {n} van {len(cat) + 1} films na twee uur")
            time.sleep(10)
        wacht_op_taken(api, timeout=1800)
        scan_s = round(time.monotonic() - begin)
        log(f"scan: {len(cat) + 1} films in {scan_s} s")
        rijen = api.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie", "fields": "Genres"})["Items"]
        ids = {r["Name"]: r["Id"] for r in rijen}
        if len(ids) != len(cat) + 1 or any(c["titel"] not in ids for c in cat):
            raise ValueError("de scan gaf niet precies de 10 000 stubfilms plus de HDR-clip")
        titels = {c["id"]: c["titel"] for c in cat}
        for naam, rij in kijk.items():
            api.doe("POST", "/Users/New", body={"Name": naam, "Password": wachtwoord})
            uid = Sessie(server, naam, wachtwoord, "JLT-19", "jlt19-" + naam).id
            for r in rij:
                api.doe("POST", "/UserPlayedItems/" + ids[titels[r["item"]]], {"userId": uid, "datePlayed": r["datePlayed"]})
        server.stop()
    finally:
        server.ruim_op()
    return werk / "config", {"films": len(cat), "gebruikers": len(kijk), "interacties": sum(map(len, kijk.values())),
                             "scan_s": scan_s, "ids": ids}


# ------------------------------------------------------------------------------------------------- runs
def sessies(server: Server, wachtwoord: str) -> list[Sessie]:
    return [Sessie(server, n, wachtwoord, "JLT-19", "jlt19-" + n) for n in f2_schaal.interacties(f2_schaal.catalogus(items=200))]


def similar_reeks(wie: list[Sessie], items: list[str]) -> list[float]:
    for i, item in enumerate(items[:OPWARMEN]):
        wie[i % len(wie)].http.doe("GET", f"/Items/{item}/Similar", {"limit": 12})
    tijden = []
    for i, item in enumerate(items):
        s = wie[i % len(wie)]
        tijden.append(ms(lambda s=s, it=item: s.http.doe("GET", f"/Items/{it}/Similar", {"limit": 12})))
    return tijden


def home(s: Sessie) -> None:
    s.http.doe("GET", "/media/v1/recommendations/home")


def status(beheer: Sessie) -> dict[str, Any]:
    return beheer.http.doe("GET", "/media/v1/recommendations/status")


def vraag_herberekening(beheer: Sessie) -> None:
    beheer.http.doe("POST", "/media/v1/recommendations/rebuild", body={}, verwacht=(202,),
                    headers={"Idempotency-Key": str(uuid.uuid4())})


def wacht_op_model(beheer: Sessie, wacht: float = REBUILD_WACHT_S) -> dict[str, Any]:
    einde = time.monotonic() + wacht
    while time.monotonic() < einde:
        model = status(beheer)["model"]
        if model.get("trained_at"):
            return model
        time.sleep(5)
    raise ValueError("de herberekening voltooide niet binnen de wachttijd")


def voorgeladen(server: Server) -> bool:
    logboek = docker("logs", server.container_id, timeout=60)
    return "Aanbevelingen voorgeladen" in logboek.stdout + logboek.stderr


def wacht_op_voorladen(server: Server, wacht: float = 900.0) -> float:
    """Seconden tot de logregel van het voorladen er staat (gemeten vanaf dit moment).

    Na een herstart laat de planner pas na HervatNaMinuten (10) rust licht werk toe; daarom ruim 15 minuten."""
    begin = time.monotonic()
    while not voorgeladen(server):
        if time.monotonic() - begin > wacht:
            raise ValueError("het voorladen voltooide niet binnen de wachttijd")
        time.sleep(0.5)
    return round(time.monotonic() - begin, 1)


def meet_run(systeem: str, server: Server, wachtwoord: str, items: list[str], teller: MediaTeller) -> dict[str, Any]:
    beheer = Sessie(server, BEHEER, wachtwoord, "JLT-19", "jlt19-beheer")
    kijkers = sessies(server, wachtwoord)
    uit: dict[str, Any] = {}
    if systeem == "jellyleon":
        schakel(beheer, True)
        stel_volgorde(beheer, ["Jelly Leon"])
    uit["geheugen_voor"] = geheugen_mib(server)
    teller.lees()
    if systeem == "jellyleon":
        # Het aanzetten wekt het voorladen. Het eerste verzoek valt daarbinnen en staat apart in het rapport;
        # koud blijft het eerste verzoek per gebruiker na de start, voor de overige gebruikers na het voorladen.
        uit["home_tijdens_voorladen_ms"] = [ms(lambda: home(kijkers[0]))]
        uit["voorladen_klaar_bij_verzoek"] = voorgeladen(server)
        uit["voorladen_s"] = wacht_op_voorladen(server)
        uit["home_koud_ms"] = [ms(lambda s=s: home(s)) for s in kijkers[1:]]
        uit["home_warm_ms"] = [ms(lambda s=s: home(s)) for s in kijkers for _ in range(WARM_N)]
    uit["similar_ms"] = similar_reeks(kijkers, items)
    na = geheugen_mib(server)
    uit["geheugen_na"], uit["pss_na_mib"] = na, na["pss_mib"]
    if systeem == "jellyleon":
        vraag_herberekening(beheer)
        model = wacht_op_model(beheer)
        uit["herberekening_ms"] = model["last_rebuild_ms"]
        uit["model_items"] = model["items"]
        uit["gebruikers_warm"] = model["users_warm"]
        # Ter informatie, niet in het oordeel: het eerste verzoek per gebruiker nadat de herberekening de opnamen vulde.
        uit["home_na_herberekening_ms"] = [ms(lambda s=s: home(s)) for s in kijkers]
    uit["media_leesacties"] = teller.lees()
    return uit


# ------------------------------------------------------------------------------------------------- pauzeproef
def planner(beheer: Sessie) -> dict[str, Any]:
    stand = beheer.http.doe("GET", "/media/v1/planner")
    return {k: stand[k] for k in ("licht_toegestaan", "redenen", "sessies", "software_transcodes")}


def item_voor(beheer: Sessie, item: str) -> dict[str, Any]:
    return beheer.http.doe("GET", f"/Items/{item}", {"userId": beheer.id, "fields": "MediaSources"})


def blijft_wachten(beheer: Sessie, reden: str, duur: float = 30.0) -> dict[str, Any]:
    einde, waarnemingen = time.monotonic() + duur, []
    while time.monotonic() < einde:
        stand = planner(beheer)
        waarnemingen.append((status(beheer)["model"].get("trained_at"), reden in stand["redenen"], stand["licht_toegestaan"]))
        time.sleep(3)
    gepauzeerd = all(t is None and r and not licht for t, r, licht in waarnemingen)
    # Apart: hield de pauze stand (niet getraind, licht werk geweigerd) en hoe vaak zag de planner de reden.
    return {"waarnemingen": len(waarnemingen), "gepauzeerd": gepauzeerd,
            "niet_getraind_en_geweigerd": all(t is None and not licht for t, _, licht in waarnemingen),
            "reden_gezien": [r for _, r, _ in waarnemingen], "laatste_planner": stand}


def meld_transcode(kijker: Sessie, stroom: Stroom, wacht: float = 60.0) -> None:
    """Voortgang met PlayMethod Transcode zodra de transcodejob bestaat, zoals een echte speler.

    Jellyfin zet Transcode in PlaybackStart om naar DirectPlay als de job nog niet bestaat (ValidatePlayMethod in
    PlaystateController); de automatische voortgang van de sessie (elke seconde, met DirectPlay) wist daarna telkens
    de TranscodingInfo, waardoor de planner de software-transcode maar af en toe zag."""
    einde = time.monotonic() + wacht
    while stroom.speler.geleverd <= 0 and stroom.is_alive() and time.monotonic() < einde:
        time.sleep(0.2)
    stroom.voortgang()


def sessie_methode(beheer: Sessie, toestel: str) -> list[str | None]:
    return [s.get("PlayState", {}).get("PlayMethod") for s in beheer.http.doe("GET", "/Sessions") if s.get("DeviceId") == toestel]


def pauzeproef(server: Server, wachtwoord: str, ids: dict[str, str]) -> dict[str, Any]:
    beheer = Sessie(server, BEHEER, wachtwoord, "JLT-19", "jlt19-beheer")
    schakel(beheer, True)
    stel_volgorde(beheer, ["Jelly Leon"])
    vraag_herberekening(beheer)
    uit: dict[str, Any] = {}
    stop = threading.Event()
    # De HDR-clip is het enige item buiten de catalogus; zijn naam hangt af van de naamherkenning van de scan.
    hdr = next(n for n in ids if not n.startswith("Schaalfilm "))
    for soort, titel, reden in (("direct", f2_schaal.catalogus(items=1)[0]["titel"], "actieve_sessie"),
                                ("transcode", hdr, "software_transcode")):
        kijker = Sessie(server, BEHEER, wachtwoord, "JLT-19", f"jlt19-{soort}")
        stroom = Stroom(kijker, f"jlt19-{soort}", item_voor(beheer, ids[titel]), soort, stop)
        stroom.bereid()
        stroom.start()
        try:
            if soort == "transcode":
                meld_transcode(kijker, stroom)
            # Het waarnemen begint pas als de planner de sessie ziet: ffmpeg start een paar seconden na het afspelen.
            begin = time.monotonic()
            while reden not in planner(beheer)["redenen"] and time.monotonic() - begin < 60:
                time.sleep(1)
            wacht_s = round(time.monotonic() - begin, 1)
            uit[soort] = blijft_wachten(beheer, reden)
            uit[soort]["reden_zichtbaar_na_s"] = wacht_s
            uit[soort]["play_method"] = stroom.basis["PlayMethod"]
            uit[soort]["sessie_play_method"] = sessie_methode(beheer, f"jlt19-{soort}")
            uit[soort]["streamfout"] = stroom.fout
        finally:
            stop.set()
            stroom.join(timeout=30)
            stroom.stoppen()
            stop.clear()
    begin = time.monotonic()
    model = wacht_op_model(beheer)
    uit["hervat_na_s"] = round(time.monotonic() - begin)
    uit["herberekening_ms"] = model["last_rebuild_ms"]
    uit["voltooid"] = bool(model.get("trained_at"))
    uit["pauzeert_bij_beide"] = all(uit[s]["gepauzeerd"] and not uit[s]["streamfout"] for s in ("direct", "transcode"))
    return uit


# ------------------------------------------------------------------------------------------------- hoofdlijn
def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="stock 12.x op digest (dezelfde image voor beide systemen)")
    parser.add_argument("--plugin-map", type=Path, required=True, help="Release-map met Jellyfin.Plugin.JellyLeon.dll")
    parser.add_argument("--werkmap", type=Path, required=True)
    parser.add_argument("--rapport", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=3)
    parser.add_argument("--zonder-pauzeproef", action="store_true")
    args = parser.parse_args(argv)
    os.umask(0o022)  # de media moeten leesbaar zijn voor de app-gebruiker in de container
    rapport: dict[str, Any] = {"meting": "JLT-19", "stap": "S-G4-12", "lastgrens": meetslot.LASTGRENS,
                               "machine": meetslot.machine(), "image": args.image, "runs": []}

    def log(tekst: str) -> None:
        print(tekst, flush=True)

    fase = "slot"
    try:
        with meetslot.exclusief_slot(bij_wachten=log) as wacht, \
                tempfile.TemporaryDirectory(prefix="jlt19-", dir=args.werkmap) as tmp, ExitStack() as opslag:
            rapport["slot_wachttijd_s"] = round(wacht, 1)
            werk = Path(tmp)
            media = werk / "media"
            wachtwoord = uuid.uuid4().hex
            fase = "media"
            stub = maak_media(args.image, media)
            f2_schaal.schrijf(media, stub, f2_schaal.catalogus())
            fase = "zaaien"
            opslag.enter_context(appopslag(args.image, werk / "zaad"))
            zaad, info = zaai(args.image, werk / "zaad", media, wachtwoord, log)
            ids = info.pop("ids")
            rapport["bibliotheek"] = info
            items = random.Random(f2_schaal.SEED).sample(  # noqa: S311 - vaste steekproef, geen geheim
                [ids[c["titel"]] for c in f2_schaal.catalogus()], SIMILAR_N)
            teller = MediaTeller(stub)
            try:
                for nummer, systeem in meetslot.ab_volgorde(SYSTEMEN, args.runs):
                    fase = f"run {nummer} {systeem}"
                    meetslot.wacht_op_rust()
                    plugin = args.plugin_map if systeem == "jellyleon" else None
                    with draai(systeem, args.image, werk / f"{systeem}-{nummer}", media, zaad, plugin) as server:
                        with meetslot.run(systeem, nummer, containers=[server.container_id]) as last:
                            try:
                                uitkomst = meet_run(systeem, server, wachtwoord, items, teller)
                            except Exception as fout:  # noqa: BLE001 - de run telt als fout, de volgende loopt door
                                uitkomst = {"fout": f"{type(fout).__name__}: {str(fout)[:200]}"}
                    rapport["runs"].append({"run": nummer, "systeem": systeem, "last": last.als_dict(), **uitkomst})
                    log(f"{fase}: geldig={last.geldig} {last.reden} {uitkomst.get('fout', '')}")
            finally:
                teller.sluit()
            if not args.zonder_pauzeproef:
                fase = "pauzeproef"
                with draai("pauze", args.image, werk / "pauze", media, zaad, args.plugin_map) as server:
                    rapport["pauzeproef"] = pauzeproef(server, wachtwoord, ids)
    except Exception as exc:  # noqa: BLE001 - alleen eigen meldingen en het type, geen sessiesleutels
        eigen = [r for r in traceback.extract_tb(exc.__traceback__) if r.filename == __file__]
        plek = f"{eigen[-1].name}/{eigen[-1].lineno}" if eigen else fase
        rapport["fout"] = f"{fase} ({plek}): {exc if type(exc) is ValueError else type(exc).__name__}"
    rapport["beoordeling"] = beoordeel(rapport["runs"])
    args.rapport.parent.mkdir(parents=True, exist_ok=True)
    args.rapport.write_text(json.dumps(rapport, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    log(f"{rapport['beoordeling']['uitkomst']}: {rapport['beoordeling']['geldige_paren']} geldige paren, "
        f"{len(rapport['beoordeling']['ongeldig'])} ongeldig{'; ' + rapport['fout'] if 'fout' in rapport else ''}")
    return 1 if "fout" in rapport or rapport["beoordeling"]["uitkomst"] == "Sim-mislukt" else 0


if __name__ == "__main__":
    sys.exit(main())
