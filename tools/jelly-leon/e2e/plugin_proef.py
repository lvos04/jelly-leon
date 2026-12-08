#!/usr/bin/env python3
"""Pluginproef van Jelly Leon (B03-017): JLT-68, JLT-64 en JLT-65 met de modules die nu bestaan (Core, Devices, Quality).

Opzet (alles in wegwerpcontainers op localhost, als de aanroeper, zonder capabilities, media alleen-lezen):

1. **Zaai-run** op stock zonder plugin: eigen muziek en film, twee blijvende gebruikers, kijkgegevens, spoorkeuze
   en weergavevoorkeuren. Een bestaand hoofdstuk en segment worden in de gestopte zaai-database toegevoegd.
2. De datamap wordt drie keer gekopieerd. **A1** en **A2** draaien op de stock-image zonder plugin: twee gelijke
   controle-runs, hun onderlinge verschil is de ruis (tijdstempels, sessie-ID's). **B** draait op de image onder test
   mét de plugin en doorloopt hetzelfde scenario (aanmelden, afspelen melden, een gebruiker aanmaken en verwijderen).
3. Tijdens B: de plugin laadt, de routetabel van de server is gelijk aan het OpenAPI-bestand, de Hub-simulator
   (hub_sim.py) probeert alle weigeringen, de foutcatalogus is per module gelijk, connector-uitvoer wordt tegen het
   schema gelegd en op namen, titels, paden en IP-adressen doorzocht, en na het verwijderen van de gebruiker staat
   zijn account-ID nergens meer in de bestanden van de plugin.
4. Na afloop: elke tabel van de serverdatabase van B tegen A1 (alles wat tussen A1 en A2 gelijk is moet in B exact
   gelijk zijn; UserData zonder enig masker), de bestandsboom, de sha256 van het mediacorpus en een scan van de logs
   op geheimen. Met `--plugin-map` of `--stock-image` volgt run **D** (terug naar stock, B03-013): aan het eind van B
   klikt de beheerder "Jelly Leon bovenaan" en daarna "Verwijderen voorbereiden" (de Similar-volgorde moet byte-gelijk
   terug), dan opent een stock-image de datamap zonder de pluginbundel. De server geeft weer dezelfde antwoorden en
   naast stock staan alleen de gedocumenteerde restanten (docs/platform-v2/TERUG_NAAR_STOCK.md).

Bij een bewaarde image hoort het OpenAPI-bestand van haar bronrevisie. Haal dat bestand op met
`git show <bronrevisie>:docs/openapi/jelly-leon-plugin.openapi.json` en geef het mee via `--openapi-bestand`.
De proef vergelijkt alle routes van de draaiende server en registreert de SHA-256 van het gebruikte contract.

Dit is een simulatie: geen echte Hub, geen echte NAS, geen echte clients. Exitcode 0 = alle onderdelen geslaagd.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import hmac
import http.client
import json
import os
import re
import shutil
import sqlite3
import stat
import subprocess
import sys
import tempfile
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from datetime import UTC, datetime
from ipaddress import IPv4Address
from pathlib import Path
from socket import INADDR_LOOPBACK
from typing import Any
from urllib.parse import urlsplit

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))
sys.path.insert(0, str(E2E))

import proef_lib as pl  # noqa: E402
import watch_contract  # noqa: E402
from b03h.jfapi import Http, wacht_klaar  # noqa: E402
from bestandspas_meting import MEDIA_EXT  # noqa: E402
from bestandspas_meting import PYTHON as WERKER_PYTHON  # noqa: E402
from hub_sim import HubSim, Sleutel, vingerafdruk  # noqa: E402
from upgrade_proef import FILM_REL, FILMS, GUEST_PREFS, maak_sporenfilm  # noqa: E402

PREFIXEN = ("/connector/v1", "/media/v1")
OPENAPI = REPO / "docs" / "openapi" / "jelly-leon-plugin.openapi.json"
PLUGIN_ID = "6a0c5f2e3b9d4c719e0a4f1d2b8c7e51"
PLUGIN_DLL = "Jellyfin.Plugin.JellyLeon.dll"
VERWACHTE_MODULES = ("devices", "livetv", "metadata", "quality", "recommendations", "segments", "subtitles", "watch")
# Modules met de gedeelde instellingenroute (ModuleBasis): daarop meet de foutcatalogus (ADR-0030).
CATALOGUS_MODULES = ("devices", "quality", "recommendations")
# Per module een route die alleen antwoordt (200) als die module aan staat, anders 404.
PEILROUTE = {"devices": "/media/v1/devices/status", "livetv": "/media/v1/livetv/status", "metadata": "/media/v1/metadata/conflicts",
             "quality": "/media/v1/quality/status",
             "recommendations": "/media/v1/recommendations/status", "segments": "/media/v1/segments/status",
             "subtitles": "/media/v1/subtitles/coverage", "watch": "/media/v1/watch/capabilities"}
# Eén bestandspas per mediabestand via de berichtafhandeling van de werker (dezelfde als op de socket).
BESTANDSPAS = r'''
import json, os, sys
from pathlib import Path
from jl_werker import bewaking
os.makedirs("/cache/jelly-leon", 0o700, exist_ok=True)
taken = bewaking.Taken()
uit = []
for pad in sorted(p for p in Path("/media").rglob("*") if p.is_file() and p.suffix.lower() in set(json.loads(sys.argv[1]))):
    a = bewaking.antwoord({"taak": "bestandspas", "bron": str(pad), "afnemer": "F3"}, taken)
    k = a.get("klaar") or {}
    uit.append({"klaar": "klaar" in a, "uit_cache": k.get("uit_cache"), "gelezen_bytes": (k.get("gelezen_bytes") or {}).get("totaal"),
                "grootte": pad.stat().st_size, "fout": a.get("fout"), "reden": a.get("reden")})
print(json.dumps(uit))
'''
MUZIEK = "/media/muziek"
BEHEER, KIJKER, WEG = "jl-proef-beheer", "Kijker-Zeldzaam-7391", "Weg-Zeldzaam-5527"
TOESTEL_BEHEER, TOESTEL_WEG = "Beheertoestel-Zeldzaam-4418", "Toestel-Zeldzaam-8846"
# Bestanden die run B extra mag hebben ten opzichte van de controle-run (toegestane wijzigingslijst, JLT-65).
TOEGESTAAN_NIEUW = ("plugins/JellyLeon_", "plugins/configurations/Jellyfin.Plugin.JellyLeon.xml", "data/jelly-leon/",
                    "jelly-leon/datamap-versie", "log/")
# Terug naar stock: zonder de pluginbundel blijven alleen deze gedocumenteerde restanten (TERUG_NAAR_STOCK.md).
TERUG_RESTANTEN = tuple(p for p in TOEGESTAAN_NIEUW if p != "plugins/JellyLeon_")
# Upstream schrijft EncoderAppPathDisplay bij elke start uit JELLYFIN_FFMPEG (U3); de image wijst naar de lanewrapper
# (S-G4-03, ADR-0049), stock naar de echte ffmpeg. Alleen dat veld telt in encoding.xml niet mee (zoals de GPU-assistent).
ENCODING_XML = "config/encoding.xml"
ENCODERPAD = re.compile(rb"\s*<EncoderAppPathDisplay\s*/>|\s*<EncoderAppPathDisplay>[^<]*</EncoderAppPathDisplay>")


def boom_zonder_encoderpad(wortel: Path) -> dict[str, str]:
    """pl.boom, met de hash van encoding.xml zonder EncoderAppPathDisplay."""
    uit = pl.boom(wortel)
    if ENCODING_XML in uit:
        uit[ENCODING_XML] = hashlib.sha256(ENCODERPAD.sub(b"", (wortel / ENCODING_XML).read_bytes())).hexdigest()
    return uit


# Tabellen waarvoor "ruis, geen uitspraak" niet genoeg is: hier moet de vergelijking echt slagen (HARDE EIS).
BESCHERMD = ("UserData", "BaseItems", "Users", "Permissions", "Preferences", "DisplayPreferences", "MediaSegments",
             "ItemValues", "ItemValuesMap", "MediaStreamInfos", "Chapters", "Peoples", "PeopleBaseItemMap",
             "AncestorIds", "BaseItemProviders", "BaseItemImageInfos", "ItemDisplayPreferences", "CustomItemDisplayPreferences")


def docker(*args: str, check: bool = True, timeout: int = 600) -> subprocess.CompletedProcess[str]:
    return subprocess.run(["docker", *args], check=check, capture_output=True, text=True, timeout=timeout)


def vrije_poort() -> int:
    import socket
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return int(s.getsockname()[1])


def meet_http_body(basis: str, methode: str, pad: str, body: bytes | None, kop: dict[str, str],
                   chunked: bool = False) -> tuple[int, Any, dict[str, str]]:
    """Meet de volledige HTTP/1.1-respons op de lokale proefserver, ook bij overdracht zonder Content-Length."""
    adres = urlsplit(basis)
    if adres.scheme != "http" or adres.hostname not in ("localhost", str(IPv4Address(INADDR_LOOPBACK))):
        raise ValueError("De HTTP-proef vraagt een lokale testserver.")
    verbinding = http.client.HTTPConnection(adres.hostname, adres.port, timeout=60)
    try:
        gegevens = (body[i:i + 16384] for i in range(0, len(body), 16384)) if chunked and body is not None else body
        verbinding.request(methode, adres.path + pad, gegevens, kop, encode_chunked=chunked)
        with verbinding.getresponse() as antwoord:
            return antwoord.status, _json(antwoord.read()), {k.lower(): v for k, v in antwoord.getheaders()}
    finally:
        verbinding.close()


# Routes met een eigen, kleinere grens (RouteTable MaxBytes); de rest volgt Fouten.MaxBodyBytes (1 MiB).
EIGEN_GRENS = {"/media/v1/devices/self/probe": 65536}


def is_grensantwoord(status: int, inhoud: Any, koppen: dict[str, str], max_bytes: int = 1048576) -> bool:
    return (status == 413 and isinstance(inhoud, dict) and set(inhoud) == {"code", "message", "details", "trace_id"}
            and inhoud["code"] == "payload_too_large" and isinstance(inhoud["message"], str) and bool(inhoud["message"])
            and inhoud["details"] == {"max_bytes": max_bytes} and _is_uuid(inhoud["trace_id"])
            and koppen.get("content-type") == "application/json; charset=utf-8" and koppen.get("cache-control") == "no-store")


def client(toestel: str, toestel_id: str, token: str = "") -> dict[str, str]:
    kop = f'MediaBrowser Client="jl-pluginproef", Device="{toestel}", DeviceId="{toestel_id}", Version="1.0"'
    return {"Authorization": kop + (f', Token="{token}"' if token else "")}


class Verslag:
    def __init__(self) -> None:
        self.regels: list[dict[str, Any]] = []
        self.geheimen: dict[str, str] = {}

    @property
    def geslaagd(self) -> bool:
        return bool(self.regels) and all(r["geslaagd"] for r in self.regels)

    def test(self, jlt: str, naam: str, ok: bool, detail: str = "") -> bool:
        for geheim in self.geheimen.values():
            detail = detail.replace(geheim, "<geheim>")
        detail = detail.replace(str(IPv4Address(INADDR_LOOPBACK)), "localhost")
        self.regels.append({"jlt": jlt, "test": naam, "geslaagd": bool(ok), "detail": detail[:600]})
        print(f"[{'OK  ' if ok else 'FOUT'}] {jlt} {naam}: {detail[:300]}", flush=True)
        return bool(ok)

    def geheim(self, naam: str, waarde: str) -> str:
        """Onthoudt een geheim (naam = `soort:welke`), zodat het nooit in het rapport komt en in de logs gezocht wordt."""
        self.geheimen[naam] = waarde
        return waarde


class Server:
    """Eén wegwerpcontainer op een eigen kopie van de datamap."""

    def __init__(self, naam: str, image: str, map_: Path, media: Path, geheugen: str = "2g", *, appgebruiker: str | None = None) -> None:
        self.naam, self.image, self.map, self.media, self.geheugen = naam, image, map_, media, geheugen
        self.appgebruiker = appgebruiker or f"{os.getuid()}:{os.getgid()}"
        self.media_schrijfbaar = False
        self.koppelingen: list[str] = []
        self.container_id = ""
        self.url = ""
        self.log = ""

    @property
    def config(self) -> Path:
        return self.map / "config"

    def start(self) -> dict[str, Any]:
        self.config.mkdir(mode=0o700, parents=True, exist_ok=True)
        (self.map / "cache").mkdir(mode=0o700, parents=True, exist_ok=True)
        self.container_id = docker(
            "create", "--name", self.naam, "--user", self.appgebruiker, "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges", "--memory", self.geheugen, "--cpus", "2", "-e", "TZ=UTC",
            "-p", f"{IPv4Address(INADDR_LOOPBACK)}::8096", "-v", f"{self.config}:/config", "-v", f"{self.map / 'cache'}:/cache",
            "-v", f"{self.media}:/media:{'rw' if self.media_schrijfbaar else 'ro'}",
            *[x for k in self.koppelingen for x in ("-v", k)], self.image).stdout.strip()
        docker("start", self.container_id)
        adres = docker("port", self.container_id, "8096/tcp").stdout.strip()
        self.url = f"http://{adres}"
        return wacht_klaar(self.url, timeout=300)

    def stop(self) -> None:
        docker("stop", "-t", "60", self.container_id)
        uitvoer = docker("logs", self.container_id, check=False)
        self.log += (uitvoer.stdout or "") + (uitvoer.stderr or "")
        self.ruim_op()

    def ruim_op(self) -> None:
        if self.container_id:
            docker("rm", "-fv", self.container_id)
            self.container_id = ""

    def logtekst(self) -> str:
        """Alles wat de server logde: de containeruitvoer en de logbestanden in de datamap."""
        bestanden = sorted(p for p in (self.config / "log").glob("*") if p.is_file()) if (self.config / "log").exists() else []
        return self.log + "\n" + "\n".join(p.read_text(encoding="utf-8", errors="replace") for p in bestanden)


class Sessie:
    """Een aangemelde gebruiker op een server."""

    def __init__(self, server: Server, naam: str, wachtwoord: str, toestel: str, toestel_id: str) -> None:
        anoniem = Http(server.url, client(toestel, toestel_id))
        antwoord = anoniem.doe("POST", "/Users/AuthenticateByName", body={"Username": naam, "Pw": wachtwoord})
        self.token = antwoord["AccessToken"]
        self.id = antwoord["User"]["Id"]
        self.http = Http(server.url, client(toestel, toestel_id, self.token))


# ----------------------------------------------------------------------------------------------- zaaien
def eerste_beheerder(server: Server, wachtwoord: str) -> Sessie:
    """Rond de wizard van deze lege wegwerpserver af met de persoonlijke testsessie."""
    anoniem = Http(server.url, client(TOESTEL_BEHEER, "jl-proef-beheer"))
    for poging in range(30):
        status, _, _ = anoniem.ruw("POST", "/Startup/Configuration", body={
            "UICulture": "nl", "MetadataCountryCode": "NL", "PreferredMetadataLanguage": "nl"})
        if status in (200, 204):
            break
        if poging == 29:
            raise RuntimeError(f"wizard start niet (HTTP {status})")
        time.sleep(2)
    anoniem.doe("GET", "/Startup/User")
    anoniem.doe("POST", "/Startup/User", body={"Name": BEHEER, "Password": wachtwoord})
    anoniem.doe("POST", "/Startup/RemoteAccess", body={"EnableRemoteAccess": False, "EnableAutomaticPortMapping": False})
    anoniem.doe("POST", "/Startup/Complete")
    return Sessie(server, BEHEER, wachtwoord, TOESTEL_BEHEER, "jl-proef-beheer")


def zaai(server: Server, wachtwoorden: dict[str, str]) -> tuple[str, str]:
    """Richt de stockserver in en zet kijkgeschiedenis en voorkeuren via de officiële API."""
    beheer = eerste_beheerder(server, wachtwoorden[BEHEER])
    for naam, soort, pad, typen in (("Muziek", "music", MUZIEK, ("MusicAlbum", "MusicArtist", "Audio")),
                                     ("Films", "movies", FILMS, ("Movie",))):
        opties = {"PathInfos": [{"Path": pad}], "EnableRealtimeMonitor": False,
                  "SaveLocalMetadata": False, "MetadataSavers": [], "EnableChapterImageExtraction": False,
                  "EnableTrickplayImageExtraction": False,
                  "TypeOptions": [{"Type": t, "MetadataFetchers": [], "ImageFetchers": []} for t in typen]}
        beheer.http.doe("POST", "/Library/VirtualFolders", {"name": naam, "collectionType": soort, "refreshLibrary": "false"},
                        body={"LibraryOptions": opties})
    beheer.http.doe("POST", "/Library/Refresh")
    ids: dict[str, str] = {}
    einde = time.monotonic() + 240
    while time.monotonic() < einde:
        items = beheer.http.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Audio,Movie"})["Items"]
        ids = {item["Type"]: item["Id"] for item in items}
        if set(ids) == {"Audio", "Movie"}:
            break
        time.sleep(2)
    else:
        raise RuntimeError("de bibliotheekscan vond de testfilm en het nummer niet allebei")
    audio, film = ids["Audio"], ids["Movie"]
    wacht_op_taken(beheer.http)
    beheer.http.doe("POST", "/Users/New", body={"Name": KIJKER, "Password": wachtwoorden[KIJKER]})
    kijker = Sessie(server, KIJKER, wachtwoorden[KIJKER], "Kijkertoestel-Zeldzaam-2207", "jl-proef-kijker")
    # Kijkgeschiedenis die behouden moet blijven: gespeeld en favoriet, voor de beheerder en voor de kijker.
    for wie in (beheer, kijker):
        wie.http.doe("POST", f"/UserPlayedItems/{audio}", {"userId": wie.id})
        wie.http.doe("POST", f"/UserFavoriteItems/{audio}", {"userId": wie.id})
    cfg = kijker.http.doe("GET", f"/Users/{kijker.id}")["Configuration"]
    kijker.http.doe("POST", f"/Users/{kijker.id}/Configuration", body={**cfg, **GUEST_PREFS})
    bron = kijker.http.doe("POST", f"/Items/{film}/PlaybackInfo", {"userId": kijker.id}, {})["MediaSources"][0]
    afspelen = {"ItemId": film, "MediaSourceId": bron["Id"], "PlaySessionId": "jl-proef-sporen", "PlayMethod": "DirectPlay",
                "CanSeek": True, "AudioStreamIndex": 2, "SubtitleStreamIndex": 4}
    for route, positie in (("Playing", 0), ("Playing/Progress", 15000000), ("Playing/Stopped", 15000000)):
        kijker.http.doe("POST", f"/Sessions/{route}", body={**afspelen, "PositionTicks": positie})
    # Upstream rondt zo'n korte film als gezien af. Herstel het bedoelde hervatpunt via de publieke route.
    kijker.http.doe("POST", f"/UserItems/{film}/UserData", {"userId": kijker.id},
                    {"PlaybackPositionTicks": 15000000, "Played": False, "IsFavorite": True, "Rating": 8, "Likes": True})
    voorkeurpad = f"/DisplayPreferences/{film}"
    vraag = {"userId": kijker.id, "client": "jl-pluginproef"}
    voorkeur = kijker.http.doe("GET", voorkeurpad, vraag)
    kijker.http.doe("POST", voorkeurpad, vraag, {**voorkeur, "ShowSidebar": True,
                                                "CustomPrefs": {**voorkeur["CustomPrefs"], "proefweergave": "lijst"}})
    wacht_op_taken(beheer.http)
    return audio, film


def meet_kijkgegevens(v: Verslag, kijker: Sessie, film: str, moment: str) -> None:
    vraag = {"userId": kijker.id}
    data = kijker.http.doe("GET", f"/UserItems/{film}/UserData", vraag)
    bron = kijker.http.doe("POST", f"/Items/{film}/PlaybackInfo", vraag, {})["MediaSources"][0]
    voorkeur = kijker.http.doe("GET", f"/DisplayPreferences/{film}", {**vraag, "client": "jl-pluginproef"})
    velden = {"hervatpunt": data.get("PlaybackPositionTicks"), "gezien": data.get("Played"), "favoriet": data.get("IsFavorite"),
              "beoordeling": data.get("Rating"), "vind-ik-leuk": data.get("Likes"), "audio": bron.get("DefaultAudioStreamIndex"),
              "ondertitel": bron.get("DefaultSubtitleStreamIndex"), "zijbalk": voorkeur.get("ShowSidebar"),
              "weergave": voorkeur.get("CustomPrefs", {}).get("proefweergave")}
    verwacht = {"hervatpunt": 15000000, "gezien": False, "favoriet": True, "beoordeling": 8, "vind-ik-leuk": True,
                "audio": 2, "ondertitel": 4, "zijbalk": True, "weergave": "lijst"}
    v.test("JLT-65", f"Kijkgegevens en voorkeuren van de blijvende kijker ({moment})", velden == verwacht, str(velden))


def zaai_hoofdstuk_en_segment(config: Path, film: str) -> None:
    """Stock heeft hiervoor geen schrijfroute. Voeg uitsluitend referentierijen toe vóór het kopiëren van de zaai-run."""
    pad = config / "data/jellyfin.db"
    with sqlite3.connect(pad.as_uri() + "?mode=rw", uri=True) as db:
        db.execute("PRAGMA foreign_keys = ON")
        rij = db.execute("SELECT Id FROM BaseItems WHERE Id = ? COLLATE NOCASE", (str(uuid.UUID(film)),)).fetchone()
        if rij is None:
            raise RuntimeError("de testfilm ontbreekt in de gestopte zaai-database")
        item = rij[0]
        db.execute("INSERT INTO Chapters(ItemId, ChapterIndex, StartPositionTicks, Name) "
                   "SELECT ?, COALESCE(MAX(ChapterIndex), -1) + 1, 10000000, 'Proefhoofdstuk' FROM Chapters WHERE ItemId = ?",
                   (item, item))
        db.execute("INSERT INTO MediaSegments(Id, ItemId, Type, StartTicks, EndTicks, SegmentProviderId) VALUES (?,?,?,?,?,?)",
                   (str(uuid.uuid4()).upper(), item, 5, 10000000, 20000000, "proefbron"))


def wacht_op_taken(beheer: Http, timeout: float = 240.0) -> None:
    """Wacht tot geen geplande taak meer loopt (twee peilingen na elkaar), zodat de kopieën gelijk beginnen."""
    einde, rustig = time.monotonic() + timeout, 0
    while time.monotonic() < einde:
        lopend = [t.get("Name") for t in beheer.doe("GET", "/ScheduledTasks") if t.get("State") != "Idle"]
        rustig = rustig + 1 if not lopend else 0
        if rustig >= 2:
            return
        time.sleep(2)
    raise RuntimeError("geplande taken blijven lopen")


# ----------------------------------------------------------------------------------------------- scenario
def opname(beheer: Sessie, audio: str) -> dict[str, Any]:
    """De vaste lijst Jellyfin-antwoorden van JLT-64 (status + JSON), als de beheerder."""
    h, uid = beheer.http, beheer.id
    vragen: list[tuple[str, str, str, dict[str, Any] | None, Any]] = [
        ("items", "GET", "/Items", {"userId": uid, "recursive": "true", "sortBy": "SortName",
                                    "fields": "Path,MediaSources,ProviderIds,DateCreated,Genres"}, None),
        ("users-items", "GET", f"/Users/{uid}/Items", {"recursive": "true", "sortBy": "SortName"}, None),
        ("item", "GET", f"/Items/{audio}", {"userId": uid}, None),
        ("userdata", "GET", f"/UserItems/{audio}/UserData", {"userId": uid}, None),
        ("playbackinfo", "POST", f"/Items/{audio}/PlaybackInfo", {"userId": uid}, {}),
        ("mediasegments", "GET", f"/MediaSegments/{audio}", None, None),
        ("syncplay", "GET", "/SyncPlay/List", None, None),
        ("similar", "GET", f"/Items/{audio}/Similar", {"userId": uid}, None),
        ("virtualfolders", "GET", "/Library/VirtualFolders", None, None),
        ("users", "GET", "/Users", None, None),
    ]
    uit: dict[str, Any] = {}
    for naam, methode, pad, query, body in vragen:
        status, ruw, _ = h.ruw(methode, pad, query, body)
        try:
            inhoud: Any = json.loads(ruw.decode("utf-8-sig")) if ruw else None
        except ValueError:
            inhoud = ruw.decode("utf-8", "replace")
        uit[naam] = {"status": status, "json": inhoud}
    return uit


def afspelen_en_verwijderen(server: Server, beheer: Sessie, audio: str, ww_weg: str, tussen: Any = None) -> str:
    """Het gedeelde scenario: een tijdelijke beheerder meldt zich aan, transcodeert en speelt af, en wordt verwijderd.

    Geeft het sessietoken van de tijdelijke gebruiker terug (voor de logscan).
    """
    weg_id = beheer.http.doe("POST", "/Users/New", body={"Name": WEG, "Password": ww_weg})["Id"]
    beleid = beheer.http.doe("GET", f"/Users/{weg_id}")["Policy"]
    beheer.http.doe("POST", f"/Users/{weg_id}/Policy", body={**beleid, "IsAdministrator": True})
    weg = Sessie(server, WEG, ww_weg, TOESTEL_WEG, "jl-proef-weg")
    sessie = "jl-proef-afspeelsessie"
    # Een echte transcode (WAV → MP3): de server erkent PlayMethod=Transcode alleen als er een transcodeertaak met dit
    # PlaySessionId bestaat; anders maakt hij er zelf DirectPlay van.
    status, geluid, _ = weg.http.ruw("GET", f"/Audio/{audio}/stream.mp3", {
        "static": "false", "audioCodec": "mp3", "audioBitRate": 64000, "playSessionId": sessie, "mediaSourceId": audio,
        "deviceId": "jl-proef-weg"})
    if status != 200 or len(geluid) < 500:
        raise RuntimeError(f"transcode leverde geen geluid (HTTP {status}, {len(geluid)} bytes)")
    basis = {"ItemId": audio, "MediaSourceId": audio, "PlaySessionId": sessie, "PlayMethod": "Transcode", "CanSeek": True}
    weg.http.doe("POST", "/Sessions/Playing", body={**basis, "PositionTicks": 0})
    weg.http.doe("POST", "/Sessions/Playing/Progress", body={**basis, "PositionTicks": 10_000_000})
    weg.http.doe("POST", "/Sessions/Playing/Stopped", body={**basis, "PositionTicks": 20_000_000})
    weg.http.doe("POST", "/SyncPlay/New", body={"GroupName": "WT-verwijderproef"})
    weg.http.doe("POST", "/SyncPlay/Leave")
    if tussen is not None:
        tussen(weg)
    beheer.http.doe("DELETE", f"/Users/{weg_id}")
    return weg.token


# ----------------------------------------------------------------------------------------------- plugincontroles
class Plugin:
    """De controles die alleen in run B draaien."""

    def __init__(self, v: Verslag, server: Server, beheer: Sessie, kijker: Sessie, doc: dict[str, Any]) -> None:
        self.v, self.server, self.beheer, self.kijker, self.doc = v, server, beheer, kijker, doc
        self.hub = HubSim()
        self.tokens: list[str] = []
        self.connector_uitvoer: list[Any] = []
        self.catalogus: dict[str, dict[str, tuple[int, str]]] = {}

    # -- kleine hulpjes
    def hub_vraag(self, methode: str, pad: str, token: str | None, query: dict[str, Any] | None = None,
                  body: Any = None, idempotentiesleutel: str | None = None) -> tuple[int, Any, bytes]:
        if token is not None:
            if token.startswith("svc_"):
                self.v.geheim("diensttoken:weigering", token)
            else:
                self.tokens.append(token)
                self.v.geheim(f"hubtoken:{len(self.tokens) - 1}", token)
        kop = {"Authorization": "Bearer " + token} if token is not None else {}
        if idempotentiesleutel is not None:
            kop["Idempotency-Key"] = idempotentiesleutel
        status, ruw, _ = Http(self.server.url).ruw(methode, pad, query, body, kop)
        return status, _json(ruw), ruw

    def fout(self, jlt: str, naam: str, antwoord: tuple[int, Any, bytes], status: int, code: str,
             reden: str | None = None) -> bool:
        kreeg, inhoud, _ = antwoord
        vorm = isinstance(inhoud, dict) and set(inhoud) == {"code", "message", "details", "trace_id"}
        ok = vorm and kreeg == status and inhoud["code"] == code and _is_uuid(inhoud["trace_id"]) \
            and isinstance(inhoud["message"], str) and inhoud["message"] != ""
        if ok and reden is not None:
            ok = isinstance(inhoud["details"], dict) and inhoud["details"].get("reason") == reden
        schema = pl.antwoordschema(self.doc, *self._laatste, kreeg) if self._laatste else {}
        if ok and schema is None:
            ok = False
        return self.v.test(jlt, naam, ok, f"HTTP {kreeg} (verwacht {status} {code}{'/' + reden if reden else ''})")

    _laatste: tuple[str, str] | None = None

    def schema(self, jlt: str, naam: str, methode: str, pad: str, antwoord: tuple[int, Any, bytes], status: int = 200) -> bool:
        kreeg, inhoud, _ = antwoord
        verwacht = pl.antwoordschema(self.doc, methode, pad, kreeg)
        if kreeg != status or verwacht is None:
            return self.v.test(jlt, naam, False, f"HTTP {kreeg} (verwacht {status})")
        fouten = pl.valideer(inhoud, verwacht, self.doc)
        return self.v.test(jlt, naam, not fouten, f"HTTP {kreeg}, {len(fouten)} schema-afwijkingen")

    def sessie_vraag(self, wie: Sessie | None, methode: str, pad: str, body: Any = None,
                     kop: dict[str, str] | None = None) -> tuple[int, Any, dict[str, str]]:
        http = wie.http if wie is not None else Http(self.server.url)
        status, ruw, headers = http.ruw(methode, pad, None, body, kop)
        return status, _json(ruw), {k.lower(): w for k, w in headers.items()}

    # -- onderdelen
    def geladen(self) -> None:
        lijst = self.beheer.http.doe("GET", "/Plugins")
        eigen = [p for p in lijst if p.get("Id", "").replace("-", "") == PLUGIN_ID]
        if not self.v.test("JLT-68", "plugin geladen", len(eigen) == 1 and eigen[0].get("Status") == "Active",
                           f"{[(p.get('Name'), p.get('Status')) for p in eigen]}"):
            raise RuntimeError("Jelly Leon is niet één keer actief in de pluginlijst van de testserver")
        dlls = sorted((self.server.config / "plugins").glob("JellyLeon_*/*.dll"))
        namen = [p.name for p in dlls]
        dll_hash = hashlib.sha256(dlls[0].read_bytes()).hexdigest() if namen == [PLUGIN_DLL] else ""
        modules = sorted(m["slug"] for m in self.beheer.http.doe("GET", "/media/v1/modules")["items"])
        self.v.test("JLT-68", "Alle geregistreerde modules uit één plugin-DLL",
                    namen == [PLUGIN_DLL] and modules == list(VERWACHTE_MODULES),
                    f"DLL's {namen}, SHA-256 {dll_hash}, modules {modules}")

    def routetabel(self, stock_openapi: dict[str, Any]) -> None:
        status, ruw, _ = Http(self.server.url).ruw("GET", "/api-docs/openapi.json")
        server = _json(ruw) if status == 200 else {}
        ok = self.v.test("JLT-68", "endpointlijst van de server leesbaar", status == 200 and isinstance(server, dict),
                         f"/api-docs/openapi.json → HTTP {status} (een dubbele route laat deze lijst falen)")
        if not ok:
            return
        echt, beloofd = pl.routes(server, PREFIXEN), pl.routes(self.doc, PREFIXEN)
        self.v.test("JLT-68", "routetabel gelijk aan het OpenAPI-bestand", echt == beloofd,
                    f"{len(echt)} routes op de server, {len(beloofd)} in het bestand; alleen server: {sorted(echt - beloofd)}; "
                    f"alleen bestand: {sorted(beloofd - echt)}")
        # JLT-64: de plugin voegt alleen paden toe; elke upstream-route staat er nog precies zo in.
        zonder = {p: o for p, o in server.get("paths", {}).items() if not p.startswith(PREFIXEN)}
        stock = stock_openapi.get("paths", {})
        weg, erbij = sorted(set(stock) - set(zonder)), sorted(set(zonder) - set(stock))
        anders = sorted(p for p in set(stock) & set(zonder) if stock[p] != zonder[p])
        self.v.test("JLT-64", "OpenAPI: alleen nieuwe paden onder /media/v1 en /connector/v1", not weg and not erbij and not anders,
                    f"{len(stock)} upstream-paden; verdwenen: {weg[:5]}; erbij buiten de prefixen: {erbij[:5]}; gewijzigd: {anders[:5]}")
        schemas_stock = stock_openapi.get("components", {}).get("schemas", {})
        schemas = server.get("components", {}).get("schemas", {})
        kapot = sorted(n for n, s in schemas_stock.items() if schemas.get(n) != s)
        self.v.test("JLT-64", "OpenAPI: upstream-schema's ongewijzigd", not kapot,
                    f"{len(schemas_stock)} upstream-schema's; gewijzigd of verdwenen: {kapot[:5]}")

    def elke_route_antwoordt(self) -> None:
        """Zonder aanmelding geeft elke route het 401-foutbody van de plugin: precies één handler, geen 404/405/500."""
        mis = []
        for methode, pad in sorted(pl.routes(self.doc, PREFIXEN)):
            if pad == "/media/v1/version":
                continue
            echt_pad = pad.replace("{id}", "x").replace("{slug}", "devices").replace("{itemId}", "proef")
            status, ruw, _ = Http(self.server.url).ruw(methode, echt_pad, body={} if methode in ("PUT", "POST") else None)
            inhoud = _json(ruw)
            if status != 401 or not isinstance(inhoud, dict) or inhoud.get("code") != "unauthorized":
                mis.append(f"{methode} {pad} → {status}")
        self.v.test("JLT-68", "elke route precies één keer (401 van de plugin zonder aanmelding)", not mis,
                    f"{len(pl.routes(self.doc, PREFIXEN)) - 1} routes gevraagd; afwijkend: {mis}")
        status, ruw, _ = self.beheer.http.ruw("GET", "/media/v1/version")
        self.v.test("JLT-68", "GET /media/v1/version", status == 200 and pl.valideer(
            _json(ruw), pl.antwoordschema(self.doc, "GET", "/media/v1/version", 200) or {}, self.doc) == [], f"HTTP {status}")

    def zonder_pin(self) -> None:
        self._laatste = ("GET", "/connector/v1/discover")
        self.fout("JLT-68", "Hub zonder pin → 401 unauthorized/not_linked",
                  self.hub_vraag("GET", "/connector/v1/discover", self.hub.token()), 401, "unauthorized", "not_linked")
        status, inhoud, _ = self.sessie_vraag(self.beheer, "GET", "/media/v1/hub-link")
        self.v.test("JLT-68", "hub-link begint als not_linked", status == 200 and inhoud.get("status") == "not_linked"
                    and inhoud.get("fingerprint") is None, f"HTTP {status}")

    def modules_uit(self, moment: str) -> None:
        status, inhoud, _ = self.sessie_vraag(self.beheer, "GET", "/media/v1/modules")
        standen = {m["slug"]: m["enabled"] for m in inhoud.get("items", [])} if status == 200 else {}
        verwacht = dict.fromkeys(VERWACHTE_MODULES, False)
        self.v.test("JLT-64", f"modules staan uit ({moment})", standen == verwacht, f"{standen}")
        self._laatste = ("GET", "/media/v1/watch/capabilities")
        self.fout("JLT-64", f"Watch Together uit ({moment})", self.sessie_vraag(self.beheer, *self._laatste), 404, "not_found")
        self._laatste = ("GET", PEILROUTE["segments"])
        self.fout("JLT-64", f"module segments uit → GET {PEILROUTE['segments']} is weg ({moment})",
                  self.sessie_vraag(self.beheer, *self._laatste), 404, "not_found")
        for slug in CATALOGUS_MODULES:
            for pad in (f"/media/v1/{slug}/status", f"/media/v1/{slug}/settings"):
                self._laatste = ("GET", pad)
                antwoord = self.sessie_vraag(self.beheer, "GET", pad)
                self.fout("JLT-64", f"module {slug} uit → GET {pad} is weg ({moment})", (antwoord[0], antwoord[1], b""), 404, "not_found")
            uit = self.sessie_vraag(self.beheer, "GET", f"/media/v1/{slug}/status")
            self.catalogus.setdefault("module uit → GET status", {})[slug] = self._code(uit)

    def schakel(self, slug: str, aan: bool) -> None:
        _, _, kop = self.sessie_vraag(self.beheer, "GET", "/media/v1/modules")
        status, inhoud, _ = self.sessie_vraag(self.beheer, "PUT", f"/media/v1/modules/{slug}", {"enabled": aan},
                                              {"Idempotency-Key": str(uuid.uuid4()), "If-Match": kop.get("etag", "")})
        standen = {m["slug"]: m["enabled"] for m in inhoud.get("items", [])} if status == 200 else {}
        self.v.test("JLT-64", f"schakelaar {slug} naar {aan}", status == 200 and standen.get(slug) is aan, str(standen))

    def lichaamsgrens(self) -> None:
        routes = sorted(pl.routes(self.doc, PREFIXEN))
        status, inhoud, _ = self.sessie_vraag(self.beheer, "GET", "/media/v1/modules")
        if not self.v.test("JLT-68", "modulelijst voor de lichaamsgrens", status == 200, f"HTTP {status}"):
            return
        tijdelijk = [m["slug"] for m in inhoud["items"] if not m["enabled"]
                     and any(pad.startswith(f"/media/v1/{m['slug']}/") for _, pad in routes)]
        try:
            for slug in tijdelijk:
                self.schakel(slug, True)
            self._meet_lichaamsgrens(routes)
        finally:
            for slug in tijdelijk:
                self.schakel(slug, False)

    def _meet_lichaamsgrens(self, routes: list[tuple[str, str]]) -> None:
        body = b"{" + b" " * (1048576 - 1) + b"}"
        for methode, pad in routes:
            if pad == "/media/v1/version":  # Deze serverroute hoort niet bij de plugin.
                continue
            route = re.sub(r"\{[^}]+\}", lambda m: "devices" if m[0] == "{slug}" else "proef", pad)
            for chunked in (False, True):
                vervoer = "chunked" if chunked else "Content-Length"
                naam = f"1 MiB + 1 byte op {methode} {pad} ({vervoer})"
                kop = {"Content-Type": "application/json", **self.beheer.http.headers}
                if pad.startswith("/connector/v1/"):
                    token = self.hub.token()
                    self.tokens.append(token)
                    kop["Authorization"] = "Bearer " + self.v.geheim(f"hubtoken:{len(self.tokens) - 1}", token)
                try:
                    status, inhoud, koppen = meet_http_body(self.server.url, methode, route, body, kop, chunked)
                except (OSError, http.client.HTTPException) as fout:
                    self.v.test("JLT-68", naam, False, f"Onvolledig HTTP-antwoord ({type(fout).__name__})")
                    continue
                grens = EIGEN_GRENS.get(pad, 1048576)
                self.v.test("JLT-68", naam, is_grensantwoord(status, inhoud, koppen, grens), f"HTTP {status}")

    def pin(self) -> None:
        set_, afdruk = self.hub.sleutelset(), self.hub.vingerafdruk()
        status, inhoud, _ = self.sessie_vraag(self.beheer, "POST", "/media/v1/hub-link/verify", {"keyset": set_})
        self.v.test("JLT-68", "verify rekent dezelfde vingerafdruk als de Hub-simulator",
                    status == 200 and inhoud.get("fingerprint") == afdruk,
                    f"HTTP {status}, vingerafdruk vergeleken")
        self.v.test("JLT-68", "verify bewaart geen pin",
                    not (self.server.config / "data/jelly-leon/secrets/hub-pin.json").exists())
        self.v.geheim("hubsleutel:jwt", self.hub.jwt.x)
        self.v.geheim("hubsleutel:policy", self.hub.policy.x)
        verkeerd = HubSim().vingerafdruk()
        body = {"keyset": set_, "fingerprint": verkeerd, "service_id": self.hub.service_id}
        self._laatste = ("PUT", "/media/v1/hub-link")
        a = self.sessie_vraag(self.beheer, "PUT", "/media/v1/hub-link", body, {"Idempotency-Key": str(uuid.uuid4())})
        ok = self.fout("JLT-68", "pinnen met een verkeerde vingerafdruk geweigerd", (a[0], a[1], b""), 422, "validation_error")
        if ok:
            self.v.test("JLT-68", "weigering noemt vingerafdruk_klopt_niet", "vingerafdruk_klopt_niet" in pl.tekst_van(a[1]), "")
        a = self.sessie_vraag(self.kijker, "PUT", "/media/v1/hub-link", {**body, "fingerprint": afdruk}, {"Idempotency-Key": str(uuid.uuid4())})
        self.fout("JLT-68", "een gewone kijker mag niet pinnen", (a[0], a[1], b""), 403, "forbidden", "admin_required")
        a = self.sessie_vraag(self.beheer, "PUT", "/media/v1/hub-link", {**body, "fingerprint": afdruk})
        self.fout("JLT-68", "pinnen zonder Idempotency-Key", (a[0], a[1], b""), 400, "idempotency_key_required")
        sleutel = str(uuid.uuid4())
        goed = {**body, "fingerprint": afdruk.lower().replace("-", " ")}
        status, inhoud, _ = self.sessie_vraag(self.beheer, "PUT", "/media/v1/hub-link", goed, {"Idempotency-Key": sleutel})
        self.v.test("JLT-68", "pinnen na overtikken van de vingerafdruk", status == 200 and inhoud.get("status") == "linked"
                    and inhoud.get("fingerprint") == afdruk and inhoud.get("service_id") == self.hub.service_id
                    and pl.valideer(inhoud, pl.antwoordschema(self.doc, "PUT", "/media/v1/hub-link", 200) or {}, self.doc) == [],
                    f"HTTP {status}, koppelstatus {inhoud.get('status')}")
        status2, inhoud2, _ = self.sessie_vraag(self.beheer, "PUT", "/media/v1/hub-link", goed, {"Idempotency-Key": sleutel})
        self.v.test("JLT-68", "zelfde Idempotency-Key en body → zelfde antwoord", (status2, inhoud2) == (status, inhoud), f"HTTP {status2}")

    def hub_weigeringen(self) -> None:
        d = ("GET", "/connector/v1/discover")
        self._laatste = d
        hub = self.hub
        self.schema("JLT-68", "Hub met pin, rol admin → discover", *d, self.hub_vraag(*d, hub.token(rollen=["admin"])))
        self.schema("JLT-68", "Hub dienst-JWT (hub_service) → discover", *d, self.hub_vraag(*d, hub.token(gebruik="hub_service")))
        gevallen: list[tuple[str, str | None, int, str, str | None]] = [
            ("rol kind → 403", hub.token(rollen=["kind"]), 403, "forbidden", "role_kind"),
            ("rol kind naast viewer → 403", hub.token(rollen=["viewer", "kind"]), 403, "forbidden", "role_kind"),
            ("verlopen token", hub.token(nu=time.time() - 600), 401, "unauthorized", "token_expired"),
            ("onbekende kid", hub.token(sleutel=Sleutel("onbekend-1")), 401, "unauthorized", "unknown_key"),
            ("bekende kid, andere sleutel", hub.token(sleutel=Sleutel(hub.jwt.kid)), 401, "unauthorized", "invalid_token"),
            ("gebroken handtekening", hub.token(vervals=True), 401, "unauthorized", "invalid_token"),
            ("alg none", hub.token(kop={"alg": "none"}), 401, "unauthorized", "invalid_token"),
            ("verkeerde audience", hub.token(wijzig={"aud": "mediaguard"}), 401, "unauthorized", "invalid_token"),
            ("audience als lijst", hub.token(wijzig={"aud": [hub.audience]}), 401, "unauthorized", "invalid_token"),
            ("iat buiten de klokspeling", hub.token(wijzig={"iat": int(time.time()) + 50}), 401, "unauthorized", "invalid_token"),
            ("ongeldige tekst in de kop", hub.token(kop={"kid": "\ud800"}), 401, "unauthorized", "invalid_token"),
            ("verkeerde issuer", hub.token(wijzig={"iss": "iemand"}), 401, "unauthorized", "invalid_token"),
            ("levensduur langer dan 120 s", hub.token(levensduur=600), 401, "unauthorized", "invalid_token"),
            ("policy-sleutel als JWT-sleutel", hub.token(sleutel=hub.policy), 401, "unauthorized", "unknown_key"),
            ("servicetoken svc_…", "svc_" + uuid.uuid4().hex, 401, "unauthorized", "service_token_not_accepted"),
            ("zonder jti", hub.token(weglaten=("jti",)), 401, "unauthorized", "jti_missing"),
            ("dienst-JWT met andere service_id", hub.token(gebruik="hub_service", wijzig={"service_id": str(uuid.uuid4())}),
             401, "unauthorized", "token_use_invalid"),
            ("gebruikers-JWT zonder rollen", hub.token(wijzig={"roles": []}), 401, "unauthorized", "token_use_invalid"),
            ("onbekende token_use", hub.token(wijzig={"token_use": "iets"}), 401, "unauthorized", "token_use_invalid"),
            ("zonder Authorization", None, 401, "unauthorized", "invalid_token"),
        ]
        for naam, token, status, code, reden in gevallen:
            self.fout("JLT-68", f"Hub: {naam}", self.hub_vraag(*d, token), status, code, reden)
        # Rol kind krijgt op elke connectorroute 403, ook op de routes die verder nog 501 of 422 zouden geven.
        for methode, pad in sorted(r for r in pl.routes(self.doc, PREFIXEN) if r[1].startswith("/connector/v1/")):
            self._laatste = (methode, pad)
            self.fout("JLT-68", f"Hub: rol kind op {methode} {pad} → 403",
                      self.hub_vraag(methode, pad.replace("{id}", "abc"), hub.token(rollen=["kind"]),
                                     body={} if methode in ("POST", "PUT") else None), 403, "forbidden", "role_kind")
        self._laatste = d
        # Een tweede mutatie met dezelfde jti is een herhaling; de eerste krijgt het eerlijke 501.
        token = hub.token()
        for route in ("propose", "apply", "rollback"):
            self._laatste = ("POST", f"/connector/v1/{route}")
            self.fout("JLT-68", f"POST /connector/v1/{route} bestaat nog niet → 501",
                      self.hub_vraag("POST", f"/connector/v1/{route}", hub.token() if route != "propose" else token, body={}),
                      501, "capability_unavailable")
        self._laatste = ("POST", "/connector/v1/propose")
        self.fout("JLT-68", "tweede mutatie met dezelfde jti → 401 token_replayed",
                  self.hub_vraag("POST", "/connector/v1/propose", token, body={}), 401, "unauthorized", "token_replayed")
        token, idem = hub.token(), str(uuid.uuid4())
        for status, code, reden in ((501, "capability_unavailable", None), (401, "unauthorized", "token_replayed")):
            self.fout("JLT-68", f"vrijgestelde route met dezelfde sleutel geeft {status}",
                      self.hub_vraag("POST", "/connector/v1/propose", token, body={}, idempotentiesleutel=idem), status, code, reden)
        self._laatste = ("GET", "/connector/v1/evidence/{id}")
        self.fout("JLT-68", "GET /connector/v1/evidence/{id} met onbekend id → 404 zonder inhoud",
                  self.hub_vraag("GET", "/connector/v1/evidence/abc", hub.token()), 404, "not_found")
        self._laatste = ("POST", "/connector/v1/propose")
        self.fout("JLT-68", "connector: body groter dan 1 MiB → 413",
                  self.hub_vraag("POST", "/connector/v1/propose", hub.token(), body={"x": "a" * 1_100_000}), 413, "payload_too_large")
        self._laatste = ("GET", "/connector/v1/items")
        self.fout("JLT-68", "items van een onbekend type → 422",
                  self.hub_vraag("GET", "/connector/v1/items", hub.token(), {"type": "titels"}), 422, "validation_error")

    def hub_herstart(self, wachtwoord: str) -> None:
        """Eén mutatie bereikt de controller. Dezelfde JWT blijft ook na een procesherstart verbruikt."""
        token = self.hub.token(levensduur=120)
        pad = "/connector/v1/propose"
        self._laatste = ("POST", pad)
        with ThreadPoolExecutor(max_workers=2) as werkers:
            vragen = [werkers.submit(self.hub_vraag, "POST", pad, token, body={}) for _ in range(2)]
            antwoorden = sorted((vraag.result() for vraag in vragen), key=lambda a: a[0])
        self.fout("JLT-68", "gelijktijdige mutatie geweigerd", antwoorden[0], 401, "unauthorized", "token_replayed")
        self.fout("JLT-68", "één gelijktijdige mutatie bereikt de actie", antwoorden[1], 501, "capability_unavailable")
        self.server.stop()
        self.server.start()
        self.beheer = Sessie(self.server, BEHEER, wachtwoord, TOESTEL_BEHEER, "jl-proef-beheer")
        self.v.geheim("sessietoken:herstart", self.beheer.token)
        self.fout("JLT-68", "gebruikte jti na herstart", self.hub_vraag("POST", pad, token, body={}),
                  401, "unauthorized", "token_replayed")
        d = ("GET", "/connector/v1/discover")
        self.schema("JLT-68", "opgeslagen pin na herstart", *d, self.hub_vraag(*d, self.hub.token()))

    def hub_rotatie(self) -> None:
        pad = "/media/v1/hub-link"
        ander = HubSim()
        set_ = ander.sleutelset()
        set_["policy_public_keys"] = [self.hub.policy.jwk()]
        afdruk = vingerafdruk([ander.jwt.x], [ander.policy.x, self.hub.policy.x])
        body = {"keyset": set_, "service_id": ander.service_id, "fingerprint": ander.vingerafdruk()}
        self._laatste = ("PUT", pad)
        status, inhoud, _ = self.sessie_vraag(self.beheer, "PUT", pad, body, {"Idempotency-Key": str(uuid.uuid4())})
        self.fout("JLT-68", "rotatie met onvolledige vingerafdruk", (status, inhoud, b""), 422, "validation_error")
        self.v.geheim("hubsleutel:nieuwe_jwt", ander.jwt.x)
        self.v.geheim("hubsleutel:nieuwe_policy", ander.policy.x)
        body["fingerprint"] = afdruk
        status, inhoud, _ = self.sessie_vraag(self.beheer, "PUT", pad, body, {"Idempotency-Key": str(uuid.uuid4())})
        self.v.test("JLT-68", "rotatie met beide policy-sleutels", status == 200 and inhoud.get("policy_sleutels") == 2
                    and inhoud.get("fingerprint") == afdruk, f"HTTP {status}")
        d = ("GET", "/connector/v1/discover")
        self._laatste = d
        # Beide simulators gebruiken standaard dezelfde kid. Alleen het werkelijk gepinde sleutelmateriaal telt.
        self.fout("JLT-68", "oude sleutel na rotatie", self.hub_vraag(*d, self.hub.token()), 401, "unauthorized", "invalid_token")
        token = ander.token(gebruik="hub_service")
        self.schema("JLT-68", "nieuwe dienstregistratie na rotatie", *d, self.hub_vraag(*d, token))
        pin = self.server.config / "data/jelly-leon/secrets/hub-pin.json"
        self.v.test("JLT-68", "pin en geheimenmap hebben de vereiste rechten",
                    stat.S_IMODE(pin.stat().st_mode) == 0o600 and stat.S_IMODE(pin.parent.stat().st_mode) == 0o700)
        origineel = pin.read_bytes()
        try:
            pin.chmod(0o640)
            self.fout("JLT-68", "ruime pinrechten tijdens bedrijf", self.hub_vraag(*d, token), 401, "unauthorized", "not_linked")
            pin.chmod(0o600)
            pin.write_bytes(b"{")
            self.fout("JLT-68", "beschadigde pin tijdens bedrijf", self.hub_vraag(*d, token), 401, "unauthorized", "not_linked")
            status, inhoud, _ = self.sessie_vraag(self.beheer, "GET", pad)
            self.v.test("JLT-68", "beheerder ziet de oorzaak", status == 200 and inhoud.get("status") == "not_linked"
                        and inhoud.get("reason") == "koppelstatus_onleesbaar", f"HTTP {status}")
        finally:
            pin.chmod(0o600)
            pin.write_bytes(origineel)
        status, inhoud, _ = self.sessie_vraag(self.beheer, "DELETE", pad, kop={"Idempotency-Key": str(uuid.uuid4())})
        self.v.test("JLT-68", "beheerder verwijdert de pin", status == 200 and inhoud.get("status") == "not_linked" and not pin.exists())
        self.fout("JLT-68", "verwijderde pin sluit de connector", self.hub_vraag(*d, token), 401, "unauthorized", "not_linked")

    def modules_aan(self) -> None:
        for slug in ("devices", "quality"):
            _, _, kop = self.sessie_vraag(self.beheer, "GET", "/media/v1/modules")
            etag = kop.get("etag", "")
            pad = f"/media/v1/modules/{slug}"
            self._laatste = ("PUT", "/media/v1/modules/{slug}")
            a = self.sessie_vraag(self.beheer, "PUT", pad, {"enabled": True}, {"Idempotency-Key": str(uuid.uuid4())})
            self.fout("JLT-68", f"module {slug} aanzetten zonder If-Match → 428", (a[0], a[1], b""), 428, "precondition_required")
            a = self.sessie_vraag(self.beheer, "PUT", pad, {"enabled": True}, {"Idempotency-Key": str(uuid.uuid4()), "If-Match": '"oud"'})
            self.fout("JLT-68", f"module {slug} aanzetten met een oude If-Match → 412", (a[0], a[1], b""), 412, "precondition_failed")
            status, inhoud, _ = self.sessie_vraag(self.beheer, "PUT", pad, {"enabled": True},
                                                  {"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})
            aan = {m["slug"]: m["enabled"] for m in inhoud.get("items", [])} if status == 200 else {}
            self.v.test("JLT-68", f"module {slug} aangezet", status == 200 and aan.get(slug) is True, f"HTTP {status} {aan}")
        a = self.sessie_vraag(self.beheer, "PUT", "/media/v1/modules/bestaatniet", {"enabled": True},
                              {"Idempotency-Key": str(uuid.uuid4()), "If-Match": '"x"'})
        self.fout("JLT-68", "onbekende module → 404", (a[0], a[1], b""), 404, "not_found")

    @staticmethod
    def _code(antwoord: tuple[int, Any, Any]) -> tuple[int, str]:
        return antwoord[0], antwoord[1].get("code", "") if isinstance(antwoord[1], dict) else ""

    CATALOGUS = {
            "zonder aanmelding": (401, "unauthorized"), "gewone kijker": (403, "forbidden"),
            "zonder Idempotency-Key": (400, "idempotency_key_required"), "ongeldige Idempotency-Key": (400, "idempotency_key_invalid"),
            "zonder If-Match": (428, "precondition_required"), "oude If-Match": (412, "precondition_failed"),
            "ongeldige body": (422, "validation_error"), "geen JSON-object": (422, "validation_error"),
            "onbekend veld": (422, "validation_error"), "groter dan 1 MiB": (413, "payload_too_large"),
            "geslaagd": (200, ""), "herhaling zelfde sleutel en body": (200, ""),
            "zelfde sleutel, andere body": (422, "idempotency_key_reused"), "module uit → GET status": (404, "not_found"),
        }

    def foutcatalogus(self) -> None:
        """Dezelfde situatie geeft in elke module dezelfde status en code (één catalogus, ADR-0030)."""
        _, inhoud, _ = self.sessie_vraag(self.beheer, "GET", "/media/v1/modules")
        tijdelijk = [m["slug"] for m in inhoud.get("items", []) if m["slug"] in CATALOGUS_MODULES and not m["enabled"]]
        try:
            for slug in tijdelijk:
                self.schakel(slug, True)
            self._foutcatalogus_meten()
        finally:
            for slug in tijdelijk:
                self.schakel(slug, False)
        for naam, per_module in sorted(self.catalogus.items()):
            gelijk = len(set(per_module.values())) == 1 and set(per_module) == set(CATALOGUS_MODULES)
            self.v.test("JLT-68", f"foutcatalogus: {naam}", gelijk and per_module["devices"] == self.CATALOGUS[naam],
                        f"{per_module} (verwacht {self.CATALOGUS[naam]})")

    def _foutcatalogus_meten(self) -> None:
        for slug in CATALOGUS_MODULES:
            pad = f"/media/v1/{slug}/settings"
            status, inhoud, kop = self.sessie_vraag(self.beheer, "GET", pad)
            etag = kop.get("etag", "")
            self.v.test("JLT-68", f"{slug}: instellingen leesbaar met ETag", status == 200 and bool(etag) and pl.valideer(
                inhoud, pl.antwoordschema(self.doc, "GET", pad, 200) or {}, self.doc) == [], f"HTTP {status}, ETag {etag}")
            nieuw = {"bewaar_dagen": {"devices": 14, "quality": 60}.get(slug, 45)}

            def k(**extra: str) -> dict[str, str]:
                return {"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag, **extra}  # noqa: B023 - direct gebruikt

            vast = {"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag}
            situaties: list[tuple[str, tuple[int, Any, Any]]] = [
                ("zonder aanmelding", self.sessie_vraag(None, "PUT", pad, nieuw, k())),
                ("gewone kijker", self.sessie_vraag(self.kijker, "PUT", pad, nieuw, k())),
                ("zonder Idempotency-Key", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, {"If-Match": etag})),
                ("ongeldige Idempotency-Key", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, {"Idempotency-Key": "abc", "If-Match": etag})),
                ("zonder If-Match", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, {"Idempotency-Key": str(uuid.uuid4())})),
                ("oude If-Match", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, k(**{"If-Match": '"oud"'}))),
                ("ongeldige body", self.sessie_vraag(self.beheer, "PUT", pad, {"bewaar_dagen": 0}, k())),
                ("geen JSON-object", self.sessie_vraag(self.beheer, "PUT", pad, [1, 2], k())),
                ("onbekend veld", self.sessie_vraag(self.beheer, "PUT", pad, {**nieuw, "extra": 1}, k())),
                ("groter dan 1 MiB", self.sessie_vraag(self.beheer, "PUT", pad, {**nieuw, "x": "a" * 1_100_000}, k())),
                ("geslaagd", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, vast)),
                ("herhaling zelfde sleutel en body", self.sessie_vraag(self.beheer, "PUT", pad, nieuw, vast)),
                ("zelfde sleutel, andere body", self.sessie_vraag(self.beheer, "PUT", pad, {"bewaar_dagen": 15}, vast)),
            ]
            for naam, antwoord in situaties:
                self.catalogus.setdefault(naam, {})[slug] = self._code(antwoord)
                vorm = antwoord[0] == 200 or (isinstance(antwoord[1], dict) and set(antwoord[1]) == {"code", "message", "details", "trace_id"})
                if not vorm or pl.antwoordschema(self.doc, "PUT", pad, antwoord[0]) is None:
                    self.v.test("JLT-68", f"{slug}: {naam} heeft het vaste foutbody en een beschreven status", False,
                                f"HTTP {antwoord[0]} {pl.tekst_van(antwoord[1])[:160]}")
            status, inhoud, _ = self.sessie_vraag(self.beheer, "GET", pad)
            self.v.test("JLT-68", f"{slug}: alleen de geslaagde wijziging is doorgevoerd", inhoud == nieuw, f"{inhoud}")
            self.schema("JLT-68", f"{slug}: status volgt het schema", "GET", f"/media/v1/{slug}/status",
                        (*self.sessie_vraag(self.beheer, "GET", f"/media/v1/{slug}/status")[:2], b""))

    def connector(self, verboden: dict[str, str]) -> None:
        hub = self.hub
        status, discover, _ = antwoord = self.hub_vraag("GET", "/connector/v1/discover", hub.token())
        self.schema("JLT-68", "discover volgt het schema", "GET", "/connector/v1/discover", antwoord)
        self.connector_uitvoer.append(discover)
        typen = sorted(t for t in discover.get("limits", {}).get("max_age_s", {}) if t != "health") if status == 200 else []
        self.v.test("JLT-68", "discover noemt de itemtypes van de actieve modules",
                    typen == ["backups", "device", "gpu_lane", "playback_stats", "quality_finding", "quality_summary", "watch_together_stats"]
                    and discover.get("app_id") == "jelly-leon" and discover.get("capabilities") == ["read"], f"{typen}")
        status, health, _ = antwoord = self.hub_vraag("GET", "/connector/v1/health", hub.token(gebruik="hub_service"))
        self.schema("JLT-68", "health volgt het schema", "GET", "/connector/v1/health", antwoord)
        self.connector_uitvoer.append(health)
        checks = {c["name"]: c["status"] for c in health.get("checks", [])} if status == 200 else {}
        self.v.test("JLT-68", "health: database, modules en mediamount gemeten; werker eerlijk onbekend",
                    checks.get("database") == "healthy" and checks.get("module.devices") == "healthy"
                    and checks.get("module.quality") == "healthy" and checks.get("media_mount") == "healthy"
                    and checks.get("worker") == "unknown" and health.get("status") == "unknown",
                    f"totaal {health.get('status')} ({health.get('reason_code')}); {checks}")
        # ADR-0034 punt 8: zonder weg naar MediaGuard (BG-04, geen Hub-route) en met batchwerk (Quality) eerlijk "unknown".
        mediaguard = next((c for c in health.get("checks", []) if c.get("name") == "mediaguard"), {}) if status == 200 else {}
        self.v.test("JLT-68", "health: MediaGuard zonder weg via de Hub is eerlijk onbekend, alleen vaste woorden",
                    mediaguard.get("status") == "unknown"
                    and mediaguard.get("detail") == {"nodig": True, "koppeling": "onbekend", "reden": "geen_route_via_hub"},
                    f"{mediaguard}")
        aantal = 0
        for soort in typen:
            status, pagina, _ = antwoord = self.hub_vraag("GET", "/connector/v1/items", hub.token(), {"type": soort})
            self.schema("JLT-68", f"items {soort} volgen het schema", "GET", "/connector/v1/items", antwoord)
            self.connector_uitvoer.append(pagina)
            aantal += len(pagina.get("items", [])) if status == 200 else 0
        status, events, _ = antwoord = self.hub_vraag("GET", "/connector/v1/events", hub.token())
        self.schema("JLT-68", "events volgen het schema", "GET", "/connector/v1/events", antwoord)
        self.connector_uitvoer.append(events)
        lijst = events.get("items", []) if status == 200 else []
        soorten = sorted({e.get("event_type", "") for e in lijst})
        self.v.test("JLT-68", "events: minstens één echt event en elk event_type heeft drie segmenten",
                    len(lijst) >= 2 and all(len(s.split(".")) == 3 for s in soorten)
                    and {"media.transcode.started", "media.transcode.stopped"} <= set(soorten),
                    f"{len(lijst)} events {soorten}; {aantal} items over {len(typen)} types")
        volgende = events.get("next_cursor") if status == 200 else None
        if volgende is None:
            self.v.test("JLT-68", "events: de cursor geeft daarna niets dubbel", False, "geen next_cursor gekregen")
        else:
            status, leeg, _ = self.hub_vraag("GET", "/connector/v1/events", hub.token(), {"cursor": volgende})
            self.v.test("JLT-68", "events: de cursor geeft daarna niets dubbel",
                        status == 200 and leeg.get("items") == [] and leeg.get("next_cursor") == volgende, f"HTTP {status}, cursor {volgende}")
        self._laatste = ("GET", "/connector/v1/events")
        self.fout("JLT-68", "events: een verzonnen cursor wordt geweigerd",
                  self.hub_vraag("GET", "/connector/v1/events", hub.token(), {"cursor": "abc"}), 422, "validation_error")
        tekst = pl.tekst_van(self.connector_uitvoer)
        gevonden = sorted(naam for naam, waarde in verboden.items() if waarde and waarde.lower() in tekst.lower())
        adressen = sorted(set(pl.IPV4.findall(tekst)))
        self.v.test("JLT-68", "connector-uitvoer zonder titels, namen, account-ID's, paden of IP-adressen",
                    not gevonden and not adressen,
                    f"{len(tekst)} tekens doorzocht op {len(verboden)} waarden; gevonden: {gevonden}, aantal adressen: {len(adressen)}")


def _json(ruw: bytes) -> Any:
    try:
        return json.loads(ruw.decode("utf-8-sig")) if ruw else None
    except ValueError:
        return ruw[:200].decode("utf-8", "replace")


def _is_uuid(waarde: Any) -> bool:
    try:
        return isinstance(waarde, str) and str(uuid.UUID(waarde)) == waarde.lower()
    except ValueError:
        return False


# ----------------------------------------------------------------------------------------------- vergelijkingen
def vergelijk_opnames(v: Verslag, naam: str, a1: dict[str, Any], a2: dict[str, Any], b: dict[str, Any]) -> None:
    ruis = pl.verschillen(a1, a2)
    gelijk = pl.masker(b, ruis) == pl.masker(a1, ruis)
    anders = sorted(pl.pad_tekst(p) for p in pl.verschillen(pl.masker(a1, ruis), pl.masker(b, ruis)))
    statussen = {k: w["status"] for k, w in a1.items()}
    v.test("JLT-64", f"Jellyfin-antwoorden gelijk aan stock ({naam})", gelijk,
           f"{len(a1)} routes {statussen}; {len(ruis)} ruisvelden gemaskeerd; afwijkend: {anders[:6]}")


def vergelijk_databases(v: Verslag, werk: Path, a1: Server, a2: Server, b: Server) -> dict[str, Any]:
    bestanden = sorted(p.relative_to(a1.config).as_posix() for p in a1.config.rglob("*.db")
                       if "jelly-leon" not in p.relative_to(a1.config).parts)
    rapport: dict[str, Any] = {}
    for relatief in bestanden:
        kopieen = [pl.kopieer_db(s.config / relatief, werk / "db" / s.naam / relatief.replace("/", "_")) for s in (a1, a2, b)]
        if not kopieen[2].exists():
            v.test("JLT-65", f"database {relatief} bestaat ook in run B", False, "ontbreekt")
            continue
        uitkomst = pl.vergelijk_db(*kopieen)
        rapport[relatief] = uitkomst
        telling: dict[str, int] = {}
        for oordeel in uitkomst.values():
            telling[oordeel["oordeel"]] = telling.get(oordeel["oordeel"], 0) + 1
        afwijking = {t: o.get("afwijkende_kolommen", o.get("reden")) for t, o in uitkomst.items() if o["oordeel"] == "afwijking"}
        v.test("JLT-65", f"{relatief}: geen tabel wijkt af van de controle-run", not afwijking,
               f"{len(uitkomst)} tabellen {telling}; afwijkend: {afwijking}")
        onbeslist = sorted(t for t, o in uitkomst.items() if o["oordeel"] == "ruis_onvergelijkbaar")
        beschermd = [t for t in onbeslist if t in BESCHERMD]
        v.test("JLT-65", f"{relatief}: beschermde tabellen zijn echt vergeleken", not beschermd,
               f"zonder uitspraak (ruis tussen de controle-runs): {onbeslist}; daarvan beschermd: {beschermd}")
        if relatief == "data/jellyfin.db":
            leeg = [t for t in BESCHERMD if not all(uitkomst.get(t, {}).get("rijen", {}).get(run, 0) > 0
                                                     for run in ("a1", "a2", "b"))]
            v.test("JLT-65", "alle beschermde servertabellen bevatten referentierijen", not leeg,
                   f"{len(BESCHERMD)} tabellen, leeg of ontbrekend: {leeg}")
        if "UserData" in uitkomst:
            o = uitkomst["UserData"]
            v.test("JLT-65", "UserData (kijkgeschiedenis) exact gelijk, zonder masker", o["oordeel"] == "gelijk" and o["rijen"]["b"] > 0,
                   f"{o['oordeel']}, rijen {o['rijen']}, masker {o['masker']}")
    v.test("JLT-65", "serverdatabase gevonden en vergeleken", "UserData" in rapport.get("data/jellyfin.db", {}), f"{bestanden}")
    return rapport


def vergelijk_bomen(v: Verslag, a1: Server, a2: Server, b: Server, toegestaan: tuple[str, ...] = TOEGESTAAN_NIEUW,
                    run: str = "B") -> None:
    ba1, ba2, bb = (boom_zonder_encoderpad(s.config) for s in (a1, a2, b))
    nieuw = sorted(p for p in set(bb) - set(ba1) if not p.startswith(toegestaan))
    weg = sorted(p for p in set(ba1) - set(bb) if p in ba2 and not p.startswith("log/"))
    achter = "" if run == "B" else f" (run {run})"
    v.test("JLT-65", "nieuwe bestanden alleen op de toegestane plekken" + achter, not nieuw,
           f"{len(set(bb) - set(ba1))} nieuwe bestanden in {run}; buiten de lijst {toegestaan}: {nieuw[:8]}")
    v.test("JLT-65", "geen bestand van de server verdwenen" + achter, not weg, f"verdwenen: {weg[:8]}")
    vast = [p for p in ba1 if ba2.get(p) == ba1[p] and not p.endswith((".db", ".db-wal", ".db-shm")) and not p.startswith("log/")]
    gewijzigd = sorted(p for p in vast if p in bb and bb[p] != ba1[p])
    v.test("JLT-65", "instellingen en overige bestanden van de server byte-gelijk" + achter, not gewijzigd,
           f"{len(vast)} bestanden die tussen de controle-runs gelijk zijn "
           f"(o.a. {sorted(p for p in vast if p.endswith('.xml'))[:6]}); gewijzigd in {run}: {gewijzigd[:8]}")


def verwijderen_voorbereiden(v: Verslag, plugin: Plugin, beheer: Sessie, config: Path) -> None:
    """B03-013: de klik "Jelly Leon bovenaan" wijzigt de Similar-volgorde; "Verwijderen voorbereiden" zet haar byte-gelijk terug."""
    films = next((m for m in beheer.http.doe("GET", "/Library/VirtualFolders") if m["Name"] == "Films"), None)
    opties = next(config.rglob("default/Films/options.xml"), None)
    if films is None or opties is None:
        v.test("JLT-64", "Verwijderen voorbereiden: filmbibliotheek en haar options.xml gevonden", False, f"{films is None}, {opties}")
        return
    voor = opties.read_bytes()
    plugin.schakel("recommendations", True)
    try:
        status, _, _ = plugin.sessie_vraag(beheer, "POST", "/media/v1/recommendations/admin/provider-order",
                                           {"library_id": films["ItemId"], "type": "Movie"}, {"Idempotency-Key": str(uuid.uuid4())})
        na_klik = opties.read_bytes()
        v.test("JLT-64", "klik 'Jelly Leon bovenaan' wijzigt de Similar-volgorde van de bibliotheek",
               status == 200 and na_klik != voor and b"SimilarItemProviderOrder" in na_klik, f"HTTP {status}")
    finally:
        plugin.schakel("recommendations", False)
    # De route blijft bereikbaar met de module uit (ADR-0030); zo bereidt de beheerder het verwijderen voor.
    status, inhoud, _ = plugin.sessie_vraag(beheer, "POST", "/media/v1/recommendations/admin/uninstall-prepare", None,
                                            {"Idempotency-Key": str(uuid.uuid4())})
    hersteld = inhoud.get("restored") if isinstance(inhoud, dict) else None
    open_ = inhoud.get("pending") if isinstance(inhoud, dict) else None
    v.test("JLT-64", "Verwijderen voorbereiden: pending leeg en de Similar-volgorde byte-gelijk terug",
           status == 200 and open_ == [] and bool(hersteld) and opties.read_bytes() == voor,
           f"HTTP {status}, hersteld {len(hersteld or [])}, open {open_}")


def geheimen_scan(v: Verslag, b: Server, plugin: Plugin, zouten: dict[str, bytes], extra_tekst: str, exports: dict[str, bytes],
                  stock: dict[tuple[str, str, str], int]) -> dict[str, Any]:
    """Zoekt alle geheimen van de proef in de logs, de pluginconfiguratie en de plugindata van run B.

    `stock` zijn de logregels waarin de controle-runs zónder plugin zelf een geheim schreven (upstream-gedrag). Die
    tellen niet als fout van de plugin, maar worden wel gemeld; alles wat daar niet in staat is een fout.
    """
    naalden: dict[str, str] = dict(v.geheimen)
    for i, token in enumerate(plugin.tokens):
        naalden[f"hubtoken:{i}"] = token
        naalden[f"hubhandtekening:{i}"] = token.rsplit(".", 1)[1]
    for soort, zout in zouten.items():
        for vorm, waarde in (("hex", zout.hex()), ("HEX", zout.hex().upper()), ("base64", base64.b64encode(zout).decode()),
                             ("base64url", base64.urlsafe_b64encode(zout).rstrip(b"=").decode())):
            naalden[f"{soort}:{vorm}"] = waarde
    tekst = b.logtekst()
    gevonden = pl.log_handtekeningen(tekst, naalden)
    upstream = {k: n for k, n in gevonden.items() if k in stock and k[0] in ("sessietoken", "wachtwoord") and "JellyLeon" not in k[1]}
    eigen = {k: n for k, n in gevonden.items() if k not in upstream}
    ruw_zout = any(zout in tekst.encode("utf-8", "surrogateescape") for zout in zouten.values())
    plugin_regels = sum(1 for regel in tekst.splitlines() if "JellyLeon" in regel or "Jelly Leon" in regel)
    v.test("JLT-65", "logs: de plugin schrijft geen wachtwoorden, sessietokens, Hub-tokens of sleutelmateriaal",
           not eigen and not ruw_zout and len(tekst.splitlines()) > 20,
           f"{len(tekst.splitlines())} logregels ({plugin_regels} van de plugin) doorzocht op {len(naalden)} waarden; treffers van de plugin "
           f"of alleen in deze run: {sorted(eigen)}; regels die upstream zelf ook zonder plugin schrijft: {sorted(upstream)}")
    byte_naalden = {naam: waarde.encode() for naam, waarde in naalden.items()}
    byte_naalden.update({soort + ":ruw": zout for soort, zout in zouten.items()})
    xml = b.config / "plugins" / "configurations" / "Jellyfin.Plugin.JellyLeon.xml"
    in_xml = sorted(naam for naam, naald in byte_naalden.items() if xml.exists() and naald in xml.read_bytes())
    in_api = sorted(naam for naam, naald in byte_naalden.items() if naald in extra_tekst.encode())
    v.test("JLT-65", "pluginconfiguratie (XML en GET /Plugins/{id}/Configuration) zonder geheimen",
           xml.exists() and not in_xml and not in_api,
           f"XML {xml.stat().st_size if xml.exists() else 0} bytes; in XML: {in_xml}; via de API: {in_api}")
    treffers = {naam for naam, inhoud in exports.items() if any(waarde in inhoud for waarde in byte_naalden.values())}
    verwacht = {"bundel-" + slug for slug in VERWACHTE_MODULES} | {"archief-" + slug for slug in CATALOGUS_MODULES} \
        | {"backup-recommendations", "segmentgegevens"}
    v.test("JLT-65", "alle modulebundels, beheerarchieven, back-ups en segmentgegevens zonder een van de testgeheimen",
           set(exports) == verwacht and set(zouten) == {"kernzout", "watchzout"} and not treffers,
           f"{len(exports)} exports, {len(byte_naalden)} waardevormen, {len(treffers)} exports met een treffer")
    buiten = pl.ruwe_treffers(b.config / "data" / "jelly-leon", byte_naalden, overslaan=("secrets/",))
    v.test("JLT-65", "plugindata buiten de geheimenmap zonder geheimen", not buiten, f"treffers: {dict(list(buiten.items())[:4])}")
    map_ = b.config / "data" / "jelly-leon" / "secrets"
    modi = {p.name: stat.S_IMODE(p.stat().st_mode) for p in [map_, *sorted(map_.glob("*"))]} if map_.exists() else {}
    goed = bool(modi) and modi.get("secrets") == 0o700 and all(m == 0o600 for n, m in modi.items() if n != "secrets")
    eigenaar = bool(modi) and all(p.stat().st_uid == 568 for p in [map_, *map_.iterdir()])
    v.test("JLT-65", "geheimenmap en bestanden van 568 met 0700 en 0600", goed and eigenaar, f"{ {n: oct(m) for n, m in modi.items()} }")
    return {"upstream_logt_zelf": [{"soort": k[0], "logcategorie": k[1], "sjabloon": k[2], "aantal": n} for k, n in sorted(upstream.items())]}


def containerwijzigingen(server: Server) -> set[str]:
    """`docker diff` van de container, met cijfers genormaliseerd (proces-ID's in /tmp-namen)."""
    return {re.sub(r"\d+", "#", r.strip()) for r in docker("diff", server.container_id).stdout.splitlines() if r.strip()}


def nieuw_buiten(voor: dict[str, str], na: dict[str, str], toegestaan: str) -> list[str]:
    """Paden die tussen twee momentopnamen erbij kwamen of veranderden en niet onder `toegestaan` vallen."""
    return sorted(p for p, h in na.items() if voor.get(p) != h and not p.startswith(toegestaan))


def werker_bestandspas(v: Verslag, server: Server) -> dict[str, Any]:
    """B03-018: een bestandspas per mediabestand via de werker; hij schrijft alleen in /cache/jelly-leon en /config/data/jelly-leon."""
    if docker("exec", server.container_id, "test", "-x", WERKER_PYTHON, check=False).returncode != 0:
        return {"uitgevoerd": False, "reden": "image zonder werker (stock met losse DLL)"}
    laag_voor, cache_voor, config_voor = containerwijzigingen(server), pl.boom(server.map / "cache"), pl.boom(server.config)
    uit = docker("exec", server.container_id, WERKER_PYTHON, "-IB", "-c", BESTANDSPAS, json.dumps(sorted(MEDIA_EXT)),
                 check=False, timeout=1800)
    try:
        passen = json.loads(uit.stdout.strip().splitlines()[-1]) if uit.returncode == 0 else []
    except (ValueError, IndexError):
        passen = []
    # Niet vacuüm: elke pas las echt bytes (geen cachetreffer) en er waren minstens de film en het nummer.
    echt = len(passen) >= 2 and all(p["klaar"] and p["uit_cache"] is False and (p["gelezen_bytes"] or 0) > 0 for p in passen)
    v.test("JLT-65", "werker: bestandspas over elk mediabestand gelezen", echt,
           f"exit {uit.returncode}, {len(passen)} bestanden; {[(p['klaar'], p['uit_cache'], p['gelezen_bytes'], p['fout']) for p in passen]}")
    laag = sorted(containerwijzigingen(server) - laag_voor)
    cache = nieuw_buiten(cache_voor, pl.boom(server.map / "cache"), "jelly-leon/")
    config = nieuw_buiten(config_voor, pl.boom(server.config), "data/jelly-leon/")
    v.test("JLT-65", "werker laat niets achter buiten /cache/jelly-leon en /config/data/jelly-leon",
           echt and not laag and not cache and not config,
           f"containerlaag erbij: {laag[:6]}; cache buiten jelly-leon/: {cache[:6]}; config buiten data/jelly-leon/: {config[:6]}")
    return {"uitgevoerd": True, "bestanden": len(passen), "gelezen_bytes": sum(p["gelezen_bytes"] or 0 for p in passen)}


def mg_ruwe_antwoorden(merk: dict[str, str]) -> dict[str, Any]:
    """Ruwe MediaGuard-antwoorden: de witte-lijstvelden plus unieke merktekens in velden die de client niet mag overnemen."""
    lanes = [{"lane": "cpu", "running": 0, "slots": 1, "paused": False, "owner": merk["lane"]},
             {"lane": "gpu", "running": 0, "slots": 1, "paused": False}]
    return {"auth.me": {"role": "viewer", "username": merk["gebruiker"], "email": merk["email"]},
            "app.status": {"encoder": {"reachable": True, "lanes": lanes, "api_key": merk["sleutel"]},
                           "jobs": [{"path": f"/media/{merk['pad']}.mkv", "user": merk["taakgebruiker"]}]},
            "mediaserver.status": {"kind": "jellyfin", "connected": True, "hold": {"active": False, "reason": merk["reden"]},
                                   "sessions": [{"user": merk["sessie"], "title": merk["titel"]}]}}


def mediaguard_run(v: Verslag, args: argparse.Namespace, bron: Path, werk: Path, media: Path, wachtwoord: str,
                   servers: list[Server]) -> dict[str, Any]:
    """JLT-65 run E: de echte viewerclient leest de MediaGuard-simulator; geen ruw antwoordveld buiten de witte lijst lekt."""
    e = Server(f"{werk.name}-e", args.image, werk / "e", media)
    shutil.copytree(bron, e.map, symlinks=True)
    doel = e.config / "plugins" / "JellyLeon_0.1.0.0"
    doel.mkdir(parents=True, exist_ok=True)
    if args.plugin_map is not None:
        shutil.copy2(args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
    shutil.copy2(args.mediaguard_dll, doel / args.mediaguard_dll.name)
    merk = {n: f"mg{uuid.uuid4().hex}" for n in ("lane", "gebruiker", "email", "sleutel", "pad", "taakgebruiker", "reden", "sessie", "titel")}
    proefmap = werk / "e-proef"
    (proefmap / "mediaguard").mkdir(parents=True)
    for route, antwoord in mg_ruwe_antwoorden(merk).items():
        (proefmap / "mediaguard" / f"{route}.json").write_text(json.dumps(antwoord), encoding="utf-8")
    e.koppelingen.append(f"{proefmap}:/jl-belastingproef:ro")
    servers.append(e)
    e.start()
    beheer = Sessie(e, BEHEER, wachtwoord, TOESTEL_BEHEER, "jl-proef-beheer")
    v.geheim("sessietoken:e-beheer", beheer.token)
    for slug in VERWACHTE_MODULES:
        _, _, kop = beheer.http.ruw("GET", "/media/v1/modules")
        beheer.http.doe("PUT", f"/media/v1/modules/{slug}", body={"enabled": True},
                        headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": {k.lower(): w for k, w in kop.items()}.get("etag", "")})
    einde, planner = time.monotonic() + 90, {}
    while time.monotonic() < einde and planner.get("mediaguard") != "ok":
        planner = beheer.http.doe("GET", "/media/v1/planner")
        time.sleep(2)
    v.test("JLT-65", "MediaGuard-simulator: de viewerclient leest de antwoorden (planner mediaguard ok)",
           planner.get("mediaguard") == "ok", f"mediaguard {planner.get('mediaguard')}")
    uitvoer = [planner, beheer.http.doe("GET", "/media/v1/segments/status")]
    e.stop()
    naalden = {n: w.encode() for n, w in merk.items()}
    tekst = (e.logtekst() + json.dumps(uitvoer)).encode("utf-8", "surrogateescape")
    in_tekst = sorted(n for n, w in naalden.items() if w in tekst)
    in_map = pl.ruwe_treffers(e.map, naalden)
    v.test("JLT-65", "MediaGuard: geen ruw antwoordveld buiten de witte lijst in logs, plugindata, cache of API-uitvoer",
           planner.get("mediaguard") == "ok" and not in_tekst and not in_map and len(e.logtekst().splitlines()) > 20,
           f"{len(naalden)} merktekens in velden buiten de witte lijst; in logs/API: {in_tekst}; in datamap/cache: {sorted(in_map)}")
    return {"uitgevoerd": True, "proef_dll_sha256": hashlib.sha256(args.mediaguard_dll.read_bytes()).hexdigest(),
            "merktekens": len(naalden)}


def corpus(media: Path) -> dict[str, tuple[str, int, int]]:
    return {p.relative_to(media).as_posix(): (hashlib.sha256(p.read_bytes()).hexdigest(), p.stat().st_size, p.stat().st_mtime_ns)
            for p in sorted(media.rglob("*")) if p.is_file()}


def jl4_proef(args: argparse.Namespace, openapi: bytes) -> int:
    """Meet de Hub-koppeling op één lokale server met een lege bibliotheek en wegwerpaccounts."""
    v = Verslag()
    ww = {naam: v.geheim("wachtwoord:" + naam, uuid.uuid4().hex) for naam in (BEHEER, KIJKER)}
    with tempfile.TemporaryDirectory(prefix="jl4-", dir=args.werkmap) as tijdelijk:
        werk = Path(tijdelijk)
        server = Server(werk.name, args.image, werk / "server", werk / "media")
        server.media.mkdir()
        try:
            if args.plugin_map:
                server.config.mkdir(mode=0o700, parents=True)
                (server.config / "plugins").mkdir(mode=0o700)
                doel = server.config / "plugins" / "JellyLeon_0.1.0.0"
                doel.mkdir(mode=0o700)
                shutil.copy2(args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
            server.start()
            beheer = eerste_beheerder(server, ww[BEHEER])
            beheer.http.doe("POST", "/Users/New", body={"Name": KIJKER, "Password": ww[KIJKER]})
            kijker = Sessie(server, KIJKER, ww[KIJKER], "jl4-kijker", "jl4-kijker")
            v.geheim("sessietoken:beheer", beheer.token)
            v.geheim("sessietoken:kijker", kijker.token)
            plugin = Plugin(v, server, beheer, kijker, json.loads(openapi))
            plugin.zonder_pin()
            plugin.pin()
            plugin.hub_weigeringen()
            beleid = beheer.http.doe("GET", f"/Users/{kijker.id}")["Policy"]
            beheer.http.doe("POST", f"/Users/{kijker.id}/Policy", body={**beleid, "IsAdministrator": True, "BlockedTags": ["jl4-kind"]})
            plugin._laatste = ("DELETE", "/media/v1/hub-link")
            status, inhoud, _ = plugin.sessie_vraag(kijker, *plugin._laatste, kop={"Idempotency-Key": str(uuid.uuid4())})
            plugin.fout("JLT-68", "persoonlijke kindersessie met beheerrecht", (status, inhoud, b""), 403, "forbidden", "kid_profile")
            plugin.hub_herstart(ww[BEHEER])
            pad = f"/Plugins/{PLUGIN_ID}/Configuration"
            configuratie = plugin.beheer.http.doe("GET", pad)
            plugin.beheer.http.doe("POST", pad, body=configuratie)
            xml = server.config / "plugins/configurations/Jellyfin.Plugin.JellyLeon.xml"
            teksten = {"plugin-XML": xml.read_text(), "instellingen": json.dumps(configuratie)}
            for slug in ("devices", "quality"):
                export = plugin.beheer.http.doe("GET", f"/media/v1/{slug}/export")
                v.test("JLT-68", "beheerexport van " + slug, isinstance(export, dict) and export.get("module") == slug)
                teksten["beheerexport " + slug] = json.dumps(export)
            plugin.hub_rotatie()
            server.stop()
            teksten["serverlog"] = server.logtekst()
            waarden = [waarde for sleutel, waarde in v.geheimen.items() if sleutel.startswith(("hubsleutel:", "hubtoken:", "diensttoken:"))]
            for naam, tekst in teksten.items():
                v.test("JLT-68", naam + " zonder Hub-sleutels of JWT's",
                       bool(tekst) and not any(x in tekst for x in waarden), f"{len(tekst)} tekens gecontroleerd")
        except (RuntimeError, subprocess.SubprocessError, OSError, KeyError, ValueError) as fout:
            v.test("JLT-68", "uitvoering van de lokale JL4-proef", False,
                   f"{type(fout).__name__}, HTTP-status {getattr(fout, 'status', 'onbekend')}")
        finally:
            server.ruim_op()
    if args.rapport:
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps({"schema": "jelly-leon/jl4-proef/1", "openapi_sha256": hashlib.sha256(openapi).hexdigest(),
                                          "geslaagd": v.geslaagd, "tests": v.regels}, ensure_ascii=False, indent=2) + "\n")
    print(f"JL4: {sum(r['geslaagd'] for r in v.regels)}/{len(v.regels)} controles akkoord.")
    return 0 if v.geslaagd else 1


# ----------------------------------------------------------------------------------------------- hoofdprogramma
# ----------------------------------------------------------------------------------------------- B03-002
ANIME_TYPEN = ("MediaBrowser.Controller.Entities.Movies.Movie", "MediaBrowser.Controller.Entities.TV.Series",
               "MediaBrowser.Controller.Entities.TV.Episode")


def volledige_scan(beheer: Http, timeout: float = 300.0) -> None:
    """Volledige bibliotheekscan (POST /Library/Refresh) en wachten tot de taak RefreshLibrary opnieuw afliep."""
    def einde() -> Any:
        return next(((t.get("LastExecutionResult") or {}).get("EndTimeUtc") for t in beheer.doe("GET", "/ScheduledTasks")
                     if t.get("Key") == "RefreshLibrary"), None)

    vorige = einde()
    beheer.doe("POST", "/Library/Refresh")
    grens = time.monotonic() + timeout
    while einde() == vorige:
        if time.monotonic() > grens:
            raise RuntimeError("de volledige bibliotheekscan liep niet af")
        time.sleep(2)
    wacht_op_taken(beheer, timeout)


def kijk_en_items(config: Path, werk: Path, naam: str) -> tuple[list[tuple[Any, ...]], list[tuple[Any, ...]]]:
    """UserData (alle rijen, alle kolommen) en de films, series en afleveringen uit een kopie van jellyfin.db."""
    kopie = pl.kopieer_db(config / "data" / "jellyfin.db", werk / "db-anime" / naam / "jellyfin.db")
    kijk = pl.lees_db(kopie)["UserData"][1]
    verbinding = sqlite3.connect(str(kopie))
    try:
        items = sorted(verbinding.execute("SELECT Id, Type, Name FROM BaseItems WHERE Type IN (?, ?, ?)", ANIME_TYPEN).fetchall())
    finally:
        verbinding.close()
    return kijk, items


def anime_proef(v: Verslag, args: argparse.Namespace, werk: Path, stock: str, doc: dict[str, Any], servers: list[Server]) -> None:
    """B03-002 op een echte server: een film en een anime-serie met dezelfde titel blijven twee items in hun eigen sectie,
    een film in een anime-bibliotheek (regel 1 van F2) staat in anime, en de sectie toont alleen wat de kijker mag zien
    (bibliotheektoegang, leeftijdsgrens). UserData blijft per item exact gelijk: de voor-opname is gemaakt vóór de module
    aanging, de na-opname na twee volledige bibliotheekscans met module metadata aan."""
    media = werk / "media-anime"
    film_pad = media / "films" / "Proeftitel (2026)" / "Proeftitel (2026).mkv"
    maak_sporenfilm(stock, film_pad, werk / "ondertitels-anime")
    film_pad.with_suffix(".nfo").write_text("<movie><title>Proeftitel</title><genre>Drama</genre></movie>", encoding="utf-8")
    for map_, titel, extra in (("films", "Volwassen", "<mpaa>R</mpaa>"), ("animefilms", "Bibliotheekfilm", "")):
        pad = media / map_ / f"{titel} (2026)" / f"{titel} (2026).mkv"
        pad.parent.mkdir(parents=True)
        shutil.copy2(film_pad, pad)
        pad.with_suffix(".nfo").write_text(f"<movie><title>{titel}</title><genre>Drama</genre>{extra}</movie>", encoding="utf-8")
    serie = media / "anime" / "Proeftitel"
    (serie / "Season 1").mkdir(parents=True)
    (serie / "tvshow.nfo").write_text("<tvshow><title>Proeftitel</title><genre>Anime</genre></tvshow>", encoding="utf-8")
    for nummer in (1, 2):
        shutil.copy2(film_pad, serie / "Season 1" / f"Proeftitel S01E0{nummer}.mkv")
    beperkt, kind = "Beperkt-Zeldzaam-6120", "Kind-Zeldzaam-3384"
    ww = {naam: v.geheim(f"wachtwoord:anime-{naam}", uuid.uuid4().hex) for naam in (BEHEER, KIJKER, beperkt, kind)}
    toestellen = {KIJKER: ("Kijkertoestel-Zeldzaam-2207", "jl-proef-kijker"), beperkt: ("Beperkttoestel-Zeldzaam-5531", "jl-proef-beperkt"),
                  kind: ("Kindtoestel-Zeldzaam-9014", "jl-proef-kind")}
    s = Server(f"{werk.name}-anime", args.image, werk / "anime", media)
    if args.plugin_map is not None:
        doel = s.config / "plugins" / "JellyLeon_0.1.0.0"
        doel.mkdir(parents=True)
        shutil.copy2(args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
    servers.append(s)
    s.start()
    beheer = eerste_beheerder(s, ww[BEHEER])
    for naam, soort, pad, typen in (("Films", "movies", "/media/films", ("Movie",)),
                                     ("Animefilms", "movies", "/media/animefilms", ("Movie",)),
                                     ("Anime", "tvshows", "/media/anime", ("Series", "Season", "Episode"))):
        opties = {"PathInfos": [{"Path": pad}], "EnableRealtimeMonitor": False, "SaveLocalMetadata": False, "MetadataSavers": [],
                  "EnableChapterImageExtraction": False, "EnableTrickplayImageExtraction": False,
                  "TypeOptions": [{"Type": t, "MetadataFetchers": [], "ImageFetchers": []} for t in typen]}
        beheer.http.doe("POST", "/Library/VirtualFolders", {"name": naam, "collectionType": soort, "refreshLibrary": "false"},
                        body={"LibraryOptions": opties})
    bibliotheken = {b["Name"]: str(uuid.UUID(b["ItemId"])) for b in beheer.http.doe("GET", "/Library/VirtualFolders")}
    volledige_scan(beheer.http)
    items = beheer.http.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie,Series,Episode", "sortBy": "SortName",
                                              "fields": "Path"})["Items"]
    per_naam: dict[tuple[str, str], list[dict[str, Any]]] = {}
    for item in items:
        per_naam.setdefault((item["Type"], item["Name"]), []).append(item)
    verwacht = {("Movie", "Proeftitel"): 1, ("Movie", "Volwassen"): 1, ("Movie", "Bibliotheekfilm"): 1, ("Series", "Proeftitel"): 1}
    if any(len(per_naam.get(k, [])) != n for k, n in verwacht.items()) or sum(i["Type"] == "Episode" for i in items) != 2:
        raise RuntimeError(f"de animescan vond niet de verwachte items: {sorted((i['Type'], i['Name']) for i in items)}")
    film, volwassen, bibfilm, anime = (per_naam[k][0]["Id"] for k in verwacht)
    if per_naam[("Movie", "Volwassen")][0].get("OfficialRating") != "R":
        raise RuntimeError("de nfo-leeftijdsclassificatie R kwam niet aan; de leeftijdsgrens is dan niet te toetsen")
    ep1, ep2 = (i["Id"] for i in items if i["Type"] == "Episode")
    for naam in (KIJKER, beperkt, kind):
        nieuw = beheer.http.doe("POST", "/Users/New", body={"Name": naam, "Password": ww[naam]})
        beleid = beheer.http.doe("GET", f"/Users/{nieuw['Id']}")["Policy"]
        if naam == beperkt:
            beleid = {**beleid, "EnableAllFolders": False, "EnabledFolders": [bibliotheken["Films"]]}
        elif naam == kind:
            beleid = {**beleid, "MaxParentalRating": 13}  # R (17) valt erboven; zonder classificatie blijft zichtbaar
        beheer.http.doe("POST", f"/Users/{nieuw['Id']}/Policy", body=beleid)
    kijker = Sessie(s, KIJKER, ww[KIJKER], *toestellen[KIJKER])
    # Kijkgegevens via de officiële API, op de film en op de anime met dezelfde titel.
    kijker.http.doe("POST", f"/UserItems/{film}/UserData", {"userId": kijker.id}, {"Played": True, "IsFavorite": True})
    kijker.http.doe("POST", f"/UserItems/{ep2}/UserData", {"userId": kijker.id}, {"PlaybackPositionTicks": 15000000, "Played": False})
    beheer.http.doe("POST", f"/UserItems/{ep1}/UserData", {"userId": beheer.id}, {"Played": True, "Rating": 8})
    beheer.http.doe("POST", f"/UserItems/{bibfilm}/UserData", {"userId": beheer.id}, {"Played": True})
    s.stop()
    # Voor-opname vóór het aanzetten van de module: ook een schrijfactie bij het inschakelen valt in het venster.
    kijk_voor, items_voor = kijk_en_items(s.config, werk, "voor")

    s.start()
    beheer = Sessie(s, BEHEER, ww[BEHEER], TOESTEL_BEHEER, "jl-proef-beheer")
    sessies = {naam: Sessie(s, naam, ww[naam], *toestellen[naam]) for naam in (KIJKER, beperkt, kind)}
    plugin = Plugin(v, s, beheer, sessies[KIJKER], doc)
    plugin.schakel("metadata", True)
    pad = f"/Plugins/{PLUGIN_ID}/Configuration"
    configuratie = beheer.http.doe("GET", pad)
    configuratie["Recommendations"]["Anime"]["LibraryIds"] = [bibliotheken["Animefilms"]]
    beheer.http.doe("POST", pad, body=configuratie)
    wacht_op_taken(beheer.http)
    volledige_scan(beheer.http)
    secties: dict[str, dict[str, list[str]]] = {}
    for naam, sessie in sessies.items():
        secties[naam] = {}
        for sectie in ("anime", "movies", "series"):
            antwoord = plugin.sessie_vraag(sessie, "GET", f"/media/v1/metadata/sections/{sectie}")
            if naam == KIJKER:
                plugin.schema("B03-002", f"sectie {sectie} voor een kijker volgt het schema", "GET",
                              "/media/v1/metadata/sections/{section}", (antwoord[0], antwoord[1], b""))
            secties[naam][sectie] = ([i["item_id"].replace("-", "") for i in antwoord[1].get("items", [])]
                                     if antwoord[0] == 200 and isinstance(antwoord[1], dict) else [f"HTTP {antwoord[0]}"])
    v.test("B03-002", "film en anime met dezelfde titel: twee items, elk in de eigen sectie; film in de anime-bibliotheek in anime",
           film != anime and secties[KIJKER] == {"anime": [bibfilm, anime], "movies": [film, volwassen], "series": []},
           f"{secties[KIJKER]}")
    v.test("B03-002", "kijker met alleen bibliotheek Films: geen anime, alleen de films uit Films",
           secties[beperkt] == {"anime": [], "movies": [film, volwassen], "series": []}, f"{secties[beperkt]}")
    v.test("B03-002", "kijker met leeftijdsgrens 13: de film met classificatie R ontbreekt",
           secties[kind] == {"anime": [bibfilm, anime], "movies": [film], "series": []}, f"{secties[kind]}")
    beelden = {naam: plugin.sessie_vraag(beheer, "GET", f"/media/v1/metadata/items/{i}")[1] for naam, i in
               (("film", film), ("bibliotheekfilm", bibfilm), ("serie", anime), ("aflevering", ep1))}
    soorten = {naam: (b.get("kind"), b.get("section")) if isinstance(b, dict) else None for naam, b in beelden.items()}
    v.test("B03-002", "beheerbeeld: soort blijft, sectie volgt de anime-regel (bibliotheek en genre Anime)", soorten ==
           {"film": ("movie", "movies"), "bibliotheekfilm": ("movie", "anime"), "serie": ("series", "anime"),
            "aflevering": ("episode", "anime")}, f"{soorten}")
    volledige_scan(beheer.http)
    s.stop()
    kijk_na, items_na = kijk_en_items(s.config, werk, "na")
    v.test("B03-002", "UserData per item exact gelijk vóór het aanzetten van module metadata en na twee volledige bibliotheekscans",
           kijk_voor == kijk_na and len(kijk_voor) >= 4, f"{len(kijk_voor)} rijen voor, {len(kijk_na)} na")
    v.test("B03-002", "geen item samengevoegd of gesplitst (Id, soort en naam van films, series en afleveringen)",
           items_voor == items_na and len(items_voor) == 6, f"{len(items_voor)} items voor, {len(items_na)} na")


def anime_alleen(args: argparse.Namespace, doc: dict[str, Any]) -> int:
    """Alleen de B03-002-proef (--alleen-anime), op één wegwerpserver."""
    werk = Path(tempfile.mkdtemp(prefix="jl-animeproef-", dir=args.werkmap))
    v, servers = Verslag(), []
    try:
        anime_proef(v, args, werk, args.stock_image or args.image, doc, servers)
    except (RuntimeError, subprocess.SubprocessError, OSError, KeyError, ValueError) as fout:
        v.test("opzet", "de animeproef liep vast", False, f"{type(fout).__name__}: {str(fout)[:400]}")
    finally:
        for s in servers:
            s.ruim_op()
        shutil.rmtree(werk, ignore_errors=True)
    if args.rapport:
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps({"schema": "jelly-leon/animeproef/1", "image": args.image, "tests": v.regels,
                                            "geslaagd": v.geslaagd, "soort": "Sim-getest (lokale wegwerpcontainer, synthetische media)"},
                                           indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {'GESLAAGD' if v.geslaagd else 'MISLUKT'} {len(v.regels)} controles")
    return 0 if v.geslaagd else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Pluginproef JLT-64/65/68 (B03-017) in wegwerpcontainers.")
    parser.add_argument("--image", required=True, help="image onder test (stock 12.x met --plugin-map, of de jelly-leon-image)")
    parser.add_argument("--stock-image", default=None, help="stock 12.x-image voor de zaai- en controle-runs (standaard: --image)")
    parser.add_argument("--plugin-map", type=Path, default=None, help="map met de gebouwde plugin-DLL; weglaten als de image hem meelevert")
    parser.add_argument("--openapi-bestand", type=Path, default=OPENAPI,
                        help="plugincontract van de geteste bronrevisie (standaard: het bestand in deze checkout)")
    parser.add_argument("--mediaguard-dll", type=Path, default=None,
                        help="proefassembly met de MediaGuard-simulator (Belastingproef); voegt run E toe")
    parser.add_argument("--werkmap", default=None, help="map met minstens 2 GiB vrij (geen tmpfs)")
    parser.add_argument("--rapport", type=Path)
    parser.add_argument("--alleen-hub", action="store_true", help="alleen JL4 op één lokale wegwerpserver, inclusief herstart en rotatie")
    parser.add_argument("--alleen-segmenten", action="store_true", help="JLT-56 op twee stockkopieën en één kopie met de segmentprovider")
    parser.add_argument("--alleen-anime", action="store_true",
                        help="B03-002: film en anime met dezelfde titel, UserData voor en na een volledige scan")
    args = parser.parse_args(argv)
    stock = args.stock_image or args.image
    if args.plugin_map is not None and not (args.plugin_map / PLUGIN_DLL).is_file():
        print(f"[FOUT] {args.plugin_map / PLUGIN_DLL} bestaat niet", file=sys.stderr)
        return 2
    if args.mediaguard_dll is not None and not args.mediaguard_dll.is_file():
        print(f"[FOUT] {args.mediaguard_dll} bestaat niet", file=sys.stderr)
        return 2
    openapi_bytes = args.openapi_bestand.read_bytes()
    if args.alleen_segmenten:
        from segmenten_proef import voer_uit

        return voer_uit(args)
    if args.alleen_hub:
        return jl4_proef(args, openapi_bytes)
    if args.alleen_anime:
        return anime_alleen(args, json.loads(openapi_bytes))
    doc = json.loads(openapi_bytes)
    werk = Path(tempfile.mkdtemp(prefix="jl-pluginproef-", dir=args.werkmap))
    media = werk / "media"
    media.mkdir()
    v = Verslag()
    ww = {BEHEER: v.geheim("wachtwoord:beheer", uuid.uuid4().hex), KIJKER: v.geheim("wachtwoord:kijker", uuid.uuid4().hex)}
    ww_weg = v.geheim("wachtwoord:tijdelijk", uuid.uuid4().hex)
    servers: list[Server] = []
    info: dict[str, Any] = {}
    werker: dict[str, Any] = {"uitgevoerd": False, "reden": "run B niet bereikt"}
    mediaguard: dict[str, Any] = {"uitgevoerd": False, "reden": "zonder --mediaguard-dll"}
    db_rapport: dict[str, Any] = {}
    log_rapport: dict[str, Any] = {}
    stock_log: dict[tuple[str, str, str], int] = {}
    try:
        subprocess.run([sys.executable, str(E2E / "make_test_media.py"), str(media / "muziek")], check=True, capture_output=True)
        film_pad = media / "films" / FILM_REL
        maak_sporenfilm(stock, film_pad, werk / "ondertitels")
        film_pad.with_suffix(".nfo").write_text(
            "<movie><title>Proeffilm</title><genre>Proefgenre</genre><tag>Proeftag</tag>"
            "<uniqueid type=\"proefbron\">film-1</uniqueid><actor><name>Proefacteur</name></actor></movie>",
            encoding="utf-8")
        docker("run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "--cap-drop", "ALL",
               "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", "-v", f"{film_pad.parent}:/film", stock,
               "-loglevel", "error", "-i", f"/film/{film_pad.name}", "-frames:v", "1", "-threads", "1", "/film/poster.jpg")
        corpus_voor = corpus(media)
        zaaier = Server(f"{werk.name}-zaai", stock, werk / "zaai", media)
        servers.append(zaaier)
        zaaier.start()
        audio, film = zaai(zaaier, ww)
        zaaier.stop()
        zaai_hoofdstuk_en_segment(zaaier.config, film)
        print("[INFO] zaai-run klaar met muziek, film en bestaande kijkgegevens", flush=True)

        runs: dict[str, Server] = {}
        opnames: dict[str, dict[str, Any]] = {}

        def meet(server: Server, naam: str) -> None:
            # GET /SyncPlay/List werkt na een minuut ook Users.RowVersion van de beheerder bij.
            # Begin elke meting met dezelfde verse sessie, onafhankelijk van de duur van de pluginproeven.
            sessie = Sessie(server, BEHEER, ww[BEHEER], "Meettoestel", "jl-proef-meting")
            v.geheim(f"sessietoken:{naam}-meting", sessie.token)
            try:
                opnames[naam] = opname(sessie, audio)
            finally:
                sessie.http.doe("POST", "/Sessions/Logout")

        watch_stock: list[dict[str, str]] = []
        openapi_stock: dict[str, Any] = {}
        for naam, image in (("a1", stock), ("a2", stock)):
            s = Server(f"{werk.name}-{naam}", image, werk / naam, media)
            shutil.copytree(zaaier.map, s.map, symlinks=True)
            servers.append(s)
            runs[naam] = s
            s.start()
            beheer = Sessie(s, BEHEER, ww[BEHEER], TOESTEL_BEHEER, "jl-proef-beheer")
            v.geheim(f"sessietoken:{naam}-beheer", beheer.token)
            kijker = Sessie(s, KIJKER, ww[KIJKER], "Kijkertoestel-Zeldzaam-2207", "jl-proef-kijker")
            v.geheim(f"sessietoken:{naam}-kijker", kijker.token)
            meet_kijkgegevens(v, kijker, film, f"{naam} voor")
            watch_stock.append(watch_contract.groepsopname(beheer.http))
            meet(s, f"{naam}-voor")
            for slug in (*VERWACHTE_MODULES, "alle"):
                meet(s, f"{naam}-{slug}")
                if slug != "alle":
                    # Run B meet ook na het uitzetten; elke meting is een aanmelding (ActivityLogs) en moet hier ook gebeuren.
                    meet(s, f"{naam}-{slug}-uit")
            v.geheim(f"sessietoken:{naam}-tijdelijk", afspelen_en_verwijderen(s, beheer, audio, ww_weg))
            meet_kijkgegevens(v, kijker, film, f"{naam} na")
            meet(s, f"{naam}-na")
            meet(s, f"{naam}-uit")
            if naam == "a1":
                openapi_stock = beheer.http.doe("GET", "/api-docs/openapi.json")
                status, _, _ = Http(s.url).ruw("GET", "/connector/v1/discover")
                v.test("JLT-64", "stock zonder plugin kent de pluginroutes niet", status == 404, f"GET /connector/v1/discover → HTTP {status}")
            s.stop()
            for sleutel, aantal in pl.log_handtekeningen(s.logtekst(), v.geheimen).items():
                stock_log[sleutel] = stock_log.get(sleutel, 0) + aantal
            print(f"[INFO] controle-run {naam} klaar ({len(stock_log)} soorten logregels met een geheim van upstream zelf)", flush=True)

        # ---- run B: de image onder test met de plugin
        b = Server(f"{werk.name}-b", args.image, werk / "b", media)
        shutil.copytree(zaaier.map, b.map, symlinks=True)
        if args.plugin_map is not None:
            doel = b.config / "plugins" / "JellyLeon_0.1.0.0"
            doel.mkdir(parents=True)
            shutil.copy2(args.plugin_map / PLUGIN_DLL, doel / PLUGIN_DLL)
        servers.append(b)
        info = b.start()
        beheer = Sessie(b, BEHEER, ww[BEHEER], TOESTEL_BEHEER, "jl-proef-beheer")
        kijker = Sessie(b, KIJKER, ww[KIJKER], "Kijkertoestel-Zeldzaam-2207", "jl-proef-kijker")
        v.geheim("sessietoken:b-beheer", beheer.token)
        v.geheim("sessietoken:b-kijker", kijker.token)
        plugin = Plugin(v, b, beheer, kijker, doc)
        plugin.geladen()
        plugin.routetabel(openapi_stock)
        plugin.elke_route_antwoordt()
        plugin.zonder_pin()
        plugin.modules_uit("begin")
        stock_contract = watch_contract.contract(openapi_stock)

        def meet_diagnose(groep: str) -> None:
            pad = f"/media/v1/watch/groups/{groep}/diagnostics"
            lid, _, _ = beheer.http.ruw("GET", pad)
            bekend, ruwe_groep, _ = kijker.http.ruw("GET", pad)
            onbekend, ruwe_onbekend, _ = kijker.http.ruw("GET", f"/media/v1/watch/groups/{uuid.uuid4()}/diagnostics")
            a, b = _json(ruwe_groep), _json(ruwe_onbekend)
            gelijk = isinstance(a, dict) and isinstance(b, dict) and a.get("code") == "not_found" and all(
                a.get(veld) == b.get(veld) for veld in ("code", "message", "details"))
            v.test("JLT-64", "WT-1 diagnose afgeschermd voor niet-lid", lid == 200 and bekend == onbekend == 404 and gelijk,
                   f"lid {lid}, niet-lid {bekend}, onbekende groep {onbekend}")

        def meet_watch(moment: str, sessie: Sessie, *, diagnose: bool = False) -> None:
            server_contract = watch_contract.contract(sessie.http.doe("GET", "/api-docs/openapi.json"))
            v.test("JLT-64", f"WT-1a {moment}", server_contract == stock_contract, "22 SyncPlay-operaties plus GET /GetUtcTime en hun schema's")
            gemeten = watch_contract.groepsopname(sessie.http, meet_diagnose if diagnose else None)
            v.test("JLT-64", f"WT-1c {moment}", watch_stock[0] == watch_stock[1] == gemeten,
                   "beide niet-lege antwoorden na ID- en tijdnormalisatie")

        meet_watch("module uit", beheer)
        meet_kijkgegevens(v, kijker, film, "plugin voor")
        meet(b, "b-voor")
        vergelijk_opnames(v, "plugin geladen, modules uit", opnames["a1-voor"], opnames["a2-voor"], opnames["b-voor"])
        plugin.pin()
        plugin.hub_weigeringen()
        # JLT-64 per module: aan (alleen die module), daarna weer uit, en tot slot alle modules tegelijk aan.
        for slug in (*VERWACHTE_MODULES, "alle"):
            aan = VERWACHTE_MODULES if slug == "alle" else (slug,)
            for m in aan:
                plugin.schakel(m, True)
            peil = {m: plugin.sessie_vraag(beheer, "GET", PEILROUTE[m])[0] for m in VERWACHTE_MODULES}
            v.test("JLT-64", f"alleen {'alle modules' if slug == 'alle' else 'module ' + slug} actief",
                   peil == {m: 200 if m in aan else 404 for m in VERWACHTE_MODULES}, f"{peil}")
            meet(b, f"b-{slug}")
            vergelijk_opnames(v, f"{slug} aan", opnames[f"a1-{slug}"], opnames[f"a2-{slug}"], opnames[f"b-{slug}"])
            for m in aan:
                plugin.schakel(m, False)
            if slug != "alle":
                meet(b, f"b-{slug}-uit")
                vergelijk_opnames(v, f"{slug} weer uit", opnames[f"a1-{slug}-uit"], opnames[f"a2-{slug}-uit"],
                                 opnames[f"b-{slug}-uit"])
        plugin.modules_aan()
        # Een uniek leesbaar proefgeheim vangt ook een generieke dump van de geheimenmap.
        proefgeheim = v.geheim("geheimenmap:proef", uuid.uuid4().hex)
        marker = b.config / "data" / "jelly-leon" / "secrets" / "lekproef"
        with os.fdopen(os.open(marker, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "w") as bestand:
            bestand.write(proefgeheim)
        plugin.schakel("watch", True)
        actief = beheer.http.doe("GET", "/media/v1/watch/capabilities").get("decorator_active")
        v.test("JLT-64", "Watch Together omhult de actieve serverdienst", actief is True)
        meet_watch("module aan, open groep", beheer, diagnose=True)
        plugin.foutcatalogus()
        # De grensproef herstelt de oorspronkelijke modulestanden, ook voor Watch Together.
        plugin.lichaamsgrens()

        data = b.config / "data" / "jelly-leon"
        cache = b.map / "cache" / "jelly-leon"
        zout_pad = data / "secrets" / "opaque-id.salt"
        gemeten: dict[str, Any] = {}

        def tussen(weg: Sessie) -> None:
            """De tijdelijke beheerder wijzigt nog een instelling; daarna moet zijn account-ID in de plugindata staan."""
            v.geheim("sessietoken:b-tijdelijk", weg.token)
            _, _, kop = plugin.sessie_vraag(weg, "GET", "/media/v1/devices/settings")
            status, _, _ = plugin.sessie_vraag(weg, "PUT", "/media/v1/devices/settings", {"bewaar_dagen": 21},
                                               {"Idempotency-Key": str(uuid.uuid4()), "If-Match": kop.get("etag", "")})
            zout = zout_pad.read_bytes() if zout_pad.exists() else b""
            pseudoniem = "o_" + hmac.new(zout, b"user\n" + uuid.UUID(weg.id).hex.encode(), hashlib.sha256).digest()[:16].hex()
            gemeten.update({"id": weg.id, "zout": zout, "naalden": {**pl.guid_vormen(weg.id), "pseudoniem": pseudoniem.encode()}})
            wt_zout = (data / "secrets" / "wt-hmac.key").read_bytes()
            gemeten["watchzout"] = wt_zout
            gemeten["naalden"]["watch-eigenaar"] = hmac.new(wt_zout, uuid.UUID(weg.id).bytes_le, hashlib.sha256).hexdigest().encode()
            voor = pl.gebruikerssporen(data, cache, gemeten["naalden"])
            v.test("JLT-65", "controle vooraf: account-ID en pseudoniem staan in de plugindata",
                   status == 200 and "N" in voor and "pseudoniem" in voor and "watch-eigenaar" in voor,
                   f"PUT → HTTP {status}; gevonden vormen: { {n: p for n, p in voor.items()} }")
            verboden = {"titel": "Sinus 440 Hz", "film": "Proeffilm", "acteur": "Proefacteur", "album": "Smoketest",
                        "artiest": "Jelly Leon Test", "beheerder": BEHEER, "kijker": KIJKER,
                        "tijdelijke gebruiker": WEG, "toestel beheer": TOESTEL_BEHEER, "toestel tijdelijk": TOESTEL_WEG,
                        "toestel-id": "jl-proef-weg", "mediapad": "/media/", "configpad": "/config", "afspeelsessie": "jl-proef-afspeelsessie",
                        "id tijdelijk N": uuid.UUID(weg.id).hex, "id tijdelijk D": str(uuid.UUID(weg.id)),
                        "id beheer N": uuid.UUID(beheer.id).hex, "id beheer D": str(uuid.UUID(beheer.id)),
                        "id kijker N": uuid.UUID(kijker.id).hex, "audio-id": uuid.UUID(audio).hex}
            plugin.connector(verboden)

        afspelen_en_verwijderen(b, beheer, audio, ww_weg, tussen)
        meet_kijkgegevens(v, kijker, film, "plugin na")
        na: dict[str, list[str]] = {"nog": ["niet gemeten"]}
        einde = time.monotonic() + 20
        while time.monotonic() < einde and na:
            na = pl.gebruikerssporen(data, cache, gemeten.get("naalden", {})) if gemeten else na
            if na:
                time.sleep(0.5)
        v.test("JLT-65", "na UserDeleted 0 treffers op het account-ID (alle schrijfwijzen) en het pseudoniem", bool(gemeten) and not na,
               f"{len(gemeten.get('naalden', {}))} schrijfwijzen in plugindata en featurecache; treffers: {na}")
        blijft = pl.gebruikerssporen(data, cache, {"pseudoniem beheerder": ("o_" + hmac.new(
            gemeten.get("zout", b""), b"user\n" + uuid.UUID(beheer.id).hex.encode(), hashlib.sha256).digest()[:16].hex()).encode()})
        v.test("JLT-65", "gegevens van de overige gebruikers blijven staan", "pseudoniem beheerder" in blijft, f"{blijft}")
        status, register, _ = plugin.sessie_vraag(beheer, "GET", "/media/v1/privacy/register")
        plugin.schema("JLT-65", "register van persoonsgegevens volgt het schema", "GET", "/media/v1/privacy/register", (status, register, b""))
        meet(b, "b-na")
        vergelijk_opnames(v, "modules aan, na het scenario", opnames["a1-na"], opnames["a2-na"], opnames["b-na"])
        status, ruw, _ = beheer.http.ruw("GET", f"/Plugins/{PLUGIN_ID}/Configuration")
        config_tekst = ruw.decode("utf-8", "replace")
        v.test("JLT-65", "GET /Plugins/{id}/Configuration bevat alleen schakelaars", status == 200 and "Enabled" in config_tekst,
               f"HTTP {status}, {len(ruw)} bytes")
        exports = {}
        for slug in VERWACHTE_MODULES:
            tijdelijk_aan = slug in ("livetv", "metadata", "recommendations", "segments", "subtitles")
            if tijdelijk_aan:
                plugin.schakel(slug, True)
            basis = f"/media/v1/modules/{slug}"
            routes = [("bundel", basis + "/export")]
            if slug in CATALOGUS_MODULES:
                routes.append(("archief", f"/media/v1/{slug}/export"))
            for soort, pad in routes:
                status, inhoud, _ = beheer.http.ruw("GET", pad)
                geldig = status == 200 and isinstance(_json(inhoud), dict) and _json(inhoud).get("module") == slug
                v.test("JLT-65", f"{soort} van {slug} na UserDeleted", geldig and
                       not any(waarde in inhoud for waarde in gemeten["naalden"].values()), f"HTTP {status}, {len(inhoud)} bytes")
                if geldig:
                    exports[soort + "-" + slug] = inhoud
            bundel = _json(exports.get("bundel-" + slug, b""))
            if isinstance(bundel, dict):
                status, voorbeeld, _ = plugin.sessie_vraag(beheer, "POST", basis + "/import/preview", bundel)
                hash_ = bundel.get("preview_hash")
                tellingen = {"instellingen": 1} if "instellingen" in bundel else {}
                if slug == "quality":  # B03-055: de bundel draagt onderdrukkingsregels; het voorbeeld telt ze altijd
                    tellingen["regels"] = len(bundel.get("regels") or [])
                v.test("JLT-68", f"importvoorbeeld van {slug}", status == 200 and isinstance(hash_, str) and
                       len(hash_) == 64 and voorbeeld.get("preview_hash") == hash_ and voorbeeld.get("counts") == tellingen)
                for verwacht, bevestigd in ((409, "0" * 64), (200, hash_)):
                    status, _, _ = plugin.sessie_vraag(beheer, "POST", basis + "/import/apply", {"preview_hash": bevestigd},
                                                        {"Idempotency-Key": str(uuid.uuid4())})
                    v.test("JLT-68", f"bevestiging {slug} verwacht HTTP {verwacht}", status == verwacht, f"HTTP {status}")
            if slug == "recommendations":
                plugin._laatste = ("POST", "/media/v1/recommendations/admin/backup")
                antwoord = plugin.sessie_vraag(beheer, *plugin._laatste, None, {"Idempotency-Key": str(uuid.uuid4())})
                plugin.schema("JLT-65", "back-up van recommendations volgt het schema", *plugin._laatste, (*antwoord[:2], b""))
                manifest = antwoord[1] if isinstance(antwoord[1], dict) else {}
                kopie = sorted(data.rglob(str(manifest.get("file", "-")))) if manifest.get("file") else []
                inhoud = kopie[0].read_bytes() if len(kopie) == 1 else b""
                geldig = bool(inhoud) and hashlib.sha256(inhoud).hexdigest() == str(manifest.get("sha256", "")).lower() \
                    and manifest.get("include_interactions") is False
                v.test("JLT-65", "back-up van recommendations na UserDeleted: bestand klopt met het manifest, zonder account-ID", geldig and
                       not any(waarde in inhoud for waarde in gemeten["naalden"].values()),
                       f"{[p.relative_to(data).as_posix() for p in kopie]}, {len(inhoud)} bytes")
                if geldig:
                    exports["backup-recommendations"] = inhoud
            if slug == "segments":
                status, inhoud, _ = beheer.http.ruw("GET", "/media/v1/segments/export")
                gegevens = _json(inhoud)
                geldig = status == 200 and isinstance(gegevens, dict) and isinstance(gegevens.get("items"), list)
                v.test("JLT-65", "segmentgegevens na UserDeleted", geldig and
                       not any(waarde in inhoud for waarde in gemeten["naalden"].values()), f"HTTP {status}, {len(inhoud)} bytes")
                if geldig:
                    exports["segmentgegevens"] = inhoud
            if tijdelijk_aan:
                plugin.schakel(slug, False)
        # Modules weer uit: de routes en het gedrag van die modules zijn weg, de rest is ongewijzigd.
        for slug in ("devices", "quality", "watch"):
            plugin.schakel(slug, False)
        plugin.modules_uit("na uitzetten")
        status, discover, _ = plugin.hub_vraag("GET", "/connector/v1/discover", plugin.hub.token())
        over = sorted(t for t in discover.get("limits", {}).get("max_age_s", {}) if t != "health") if status == 200 else ["?"]
        v.test("JLT-64", "modules uit: de connector biedt alleen nog de kern aan", over == ["backups"], f"{over}")
        meet(b, "b-uit")
        vergelijk_opnames(v, "modules weer uit", opnames["a1-uit"], opnames["a2-uit"], opnames["b-uit"])
        status, inhoud, _ = plugin.sessie_vraag(beheer, "DELETE", "/media/v1/hub-link", None, {"Idempotency-Key": str(uuid.uuid4())})
        v.test("JLT-68", "pin verwijderen → not_linked", status == 200 and inhoud.get("status") == "not_linked", f"HTTP {status}")
        plugin._laatste = ("GET", "/connector/v1/discover")
        plugin.fout("JLT-68", "na het verwijderen van de pin weigert de connector weer",
                    plugin.hub_vraag("GET", "/connector/v1/discover", plugin.hub.token()), 401, "unauthorized", "not_linked")
        verwijderen_voorbereiden(v, plugin, beheer, b.config)
        werker = werker_bestandspas(v, b)
        b.stop()
        print("[INFO] run B klaar", flush=True)

        zouten = {naam: gemeten[veld] for naam, veld in (("kernzout", "zout"), ("watchzout", "watchzout")) if gemeten.get(veld)}
        log_rapport = geheimen_scan(v, b, plugin, zouten, config_tekst, exports, stock_log)
        db_rapport = vergelijk_databases(v, werk, runs["a1"], runs["a2"], b)
        vergelijk_bomen(v, runs["a1"], runs["a2"], b)
        corpus_na = corpus(media)
        v.test("JLT-65", "mediacorpus ongewijzigd (sha256, grootte, wijzigingstijd)", corpus_na == corpus_voor and len(corpus_voor) > 0,
               f"{len(corpus_voor)} bestanden, {sum(g for _, g, _ in corpus_voor.values())} bytes")

        # Run D opent een kopie op een stock-image die de verwijderde plugin niet terugplaatst.
        if args.plugin_map is not None or args.stock_image is not None:
            d = Server(f"{werk.name}-d", stock, werk / "d", media)
            shutil.copytree(b.map, d.map, symlinks=True)
            for map_ in (d.config / "plugins").glob("JellyLeon_*"):
                shutil.rmtree(map_)
            data_voor = pl.boom(d.config / "data" / "jelly-leon")
            servers.append(d)
            d.start()
            beheer_d = Sessie(d, BEHEER, ww[BEHEER], TOESTEL_BEHEER, "jl-proef-beheer")
            kijker_d = Sessie(d, KIJKER, ww[KIJKER], "Kijkertoestel-Zeldzaam-2207", "jl-proef-kijker")
            meet_kijkgegevens(v, kijker_d, film, "plugin verwijderd")
            meet_watch("terug naar stock, plugin verwijderd", beheer_d)
            watch_status, _, _ = beheer_d.http.ruw("GET", "/media/v1/watch/capabilities")
            v.test("JLT-64", "Watch Together-route weg op stock zonder de DLL", watch_status == 404, f"HTTP {watch_status}")
            status, _, _ = Http(d.url).ruw("GET", "/connector/v1/discover")
            v.test("JLT-64", "plugin verwijderd: de server start en de pluginroutes zijn weg", status == 404,
                   f"GET /connector/v1/discover → HTTP {status}")
            opnames["d"] = opname(beheer_d, audio)
            vergelijk_opnames(v, "plugin verwijderd", opnames["a1-na"], opnames["a2-na"], opnames["d"])
            d.stop()
            v.test("JLT-65", "plugin verwijderd: de plugindata blijft onaangeroerd staan (nooit automatisch wissen)",
                   pl.boom(d.config / "data" / "jelly-leon") == data_voor and len(data_voor) > 0, f"{len(data_voor)} bestanden")
            vergelijk_bomen(v, runs["a1"], runs["a2"], d, TERUG_RESTANTEN, "D")
        anime_proef(v, args, werk, stock, doc, servers)
        if args.mediaguard_dll is not None:
            mediaguard = mediaguard_run(v, args, zaaier.map, werk, media, ww[BEHEER], servers)
    except (RuntimeError, subprocess.SubprocessError, OSError, KeyError, ValueError) as fout:
        v.test("opzet", "de proef liep vast", False, f"{type(fout).__name__}: {str(fout)[:400]}")
    finally:
        for s in servers:
            try:
                s.ruim_op()
            except subprocess.SubprocessError:
                v.test("opzet", "eigen proefcontainer opruimen", False, s.naam)
        shutil.rmtree(werk, ignore_errors=True)
    geslaagd = v.geslaagd
    per_jlt = {j: {"geslaagd": sum(r["geslaagd"] for r in v.regels if r["jlt"] == j), "totaal": sum(1 for r in v.regels if r["jlt"] == j)}
               for j in sorted({r["jlt"] for r in v.regels})}
    if args.rapport:
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps({
            "schema": "jelly-leon/pluginproef/1", "image": args.image, "stock_image": stock,
            "openapi_sha256": hashlib.sha256(openapi_bytes).hexdigest(),
            "proefbestanden_sha256": {naam: hashlib.sha256((E2E / naam).read_bytes()).hexdigest()
                                      for naam in ("plugin_proef.py", "proef_lib.py", "upgrade_proef.py", "hub_sim.py", "make_test_media.py")},
            "plugin": "los gebouwde DLL" if args.plugin_map is not None else "meegeleverd in de image",
            "server": {"versie": info.get("Version"), "product": info.get("ProductName")},
            "tijd": datetime.now(UTC).strftime("%Y-%m-%dT%H:%M:%SZ"), "geslaagd": geslaagd, "per_test": per_jlt,
            "tests": v.regels, "databases": db_rapport, "logs": log_rapport, "werker": werker, "mediaguard_simulator": mediaguard,
            "soort": "Sim-getest (lokale wegwerpcontainers, Hub-simulator; geen echte Hub, NAS of clients)",
        }, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"RESULTAAT: {'GESLAAGD' if geslaagd else 'MISLUKT'} {per_jlt}")
    return 0 if geslaagd else 1


if __name__ == "__main__":
    sys.exit(main())
