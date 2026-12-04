"""B03-026 / JLT-07 (S-G3-21): de volgmodus van Jelly Leon bewijzen met een Android TV-app in de emulator.

Opzet: een wegwerpserver (stock 12.4 op vaste digest met de gebouwde plugin-DLL), één testaccount, een webgroep met een
nagebootste websessie (SyncPlay-protocol en voortgangsmeldingen via REST en WebSocket, geen echte browser) en een
Android TV-app als volger (E12). De tv speelt een framecode-video (16 blokken bovenin met het framenummer). Na elke
bedieningsactie van de webgroep (pauze, hervatten, spoelen, volgende aflevering) leest het harnas het framenummer uit een
schermafdruk van de emulator en vergelijkt de afspeelpositie met de referentieklok van de groep. De emulator volgt de
regels van ``android.py`` (KVM, 4 GiB, één tegelijk) en draait achter ``stack.lock`` en ``gradle.lock``.
"""

from __future__ import annotations

import argparse
import base64
import json
import os
import re
import shutil
import socket
import struct
import subprocess
import sys
import threading
import time
import uuid
from collections.abc import Iterator
from contextlib import contextmanager
from datetime import UTC, datetime
from pathlib import Path
from typing import Any
from urllib.parse import urlsplit

from . import android, bewijs, meetslot, statistiek
from .clientmatrix import ANDROID_GEBRUIKER, ANDROID_WACHTWOORD, _inloggen_tv
from .corpus import UITVOER
from .corpus.download import download
from .corpus.generator import RECEPTEN, setnaam
from .corpus.manifest import sha256_bestand
from .jfapi import CLIENT, Http, HttpFout
from .stock import STOCK_IMAGE, WERK, StockServer
from .watchmeting import SEED

ADB_POORT = 5137  # niet 5037: een adb-server van de host houdt die poort vaak bezet
LABEL = "Volgen (±2 s)"
TOLERANTIE_MS = 2000
MIN_ACTIES = 30
VROEG_S = 4.0  # eerste meting na een actie: nog vóór de correctie van de server (informatief)
LAAT_S = 17.0  # tweede meting: na de correctie (hooguit één per 15 s); deze telt voor de gate
STOP_MAX_S = 15.0
FRAME_MS = 1001 / 24
WARMING_S = 30.0
ITEMS = ("A", "B", "C")
DUUR_S = 236.0
RASTER = {"blokken": 16, "blok_breedte": 80, "blok_zichtbaar": 72, "y": 46, "ref_breedte": 1280, "ref_hoogte": 720}
APP_STOCK = {"sleutel": "stock", "naam": android.APKS["androidtv"]["naam"], "pakket": android.APKS["androidtv"]["pakket"]}
UITSLAG = {"ok": "Sim-getest", "mislukt": "Sim-mislukt"}


# --- rekendelen (puur) -----------------------------------------------------------------------------------------------

def frame_ms(frame: int) -> float:
    """Tijd van een framenummer in de framecode-video (24000/1001 fps)."""
    return frame * FRAME_MS


def lees_raster(ruw: bytes) -> int | None:
    """Framenummer uit een ruwe ``screencap`` (kop + RGBA); None als het raster niet zuiver zichtbaar is.

    Zichtbaar betekent: op drie rijen dezelfde bits en een donkere gleuf tussen elk blok (een overlay van de app, een
    zwart beeld of een laadscherm geeft dus None in plaats van een verkeerd getal).
    """
    if len(ruw) < 12:
        return None
    breedte, hoogte, formaat = struct.unpack_from("<III", ruw)
    kop = len(ruw) - breedte * hoogte * 4
    if formaat not in (1, 2) or kop not in (12, 16) or breedte < 640 or hoogte < 360:
        return None

    def rood(x: float, y: float) -> int:
        return ruw[kop + (round(y * hoogte / RASTER["ref_hoogte"]) * breedte + round(x * breedte / RASTER["ref_breedte"])) * 4]

    lezingen = []
    for y in (RASTER["y"] - 3, RASTER["y"], RASTER["y"] + 3):
        bits = 0
        for i in range(RASTER["blokken"]):
            if rood(i * RASTER["blok_breedte"] + RASTER["blok_zichtbaar"] // 2, y) >= 128:
                bits |= 1 << i
            if rood(i * RASTER["blok_breedte"] + RASTER["blok_breedte"] - 2, y) >= 64:
                return None
        lezingen.append(bits)
    # Frame 0 (alle blokken donker) is niet te onderscheiden van een zwart beeld: telt als onleesbaar.
    return lezingen[0] if len(set(lezingen)) == 1 and lezingen[0] != 0 else None


def maak_plan(items: int = len(ITEMS)) -> list[dict[str, Any]]:
    """De bedieningsvolgorde: per aflevering drie keer (pauze, hervatten, spoelen), tussen afleveringen volgende, en op de
    laatste nog een extra reeks. Elke seek houdt de positie ruim onder het einde van de video."""
    seeks = (100, 60, 120)
    plan: list[dict[str, Any]] = []
    for nr in range(items):
        for doel in seeks:
            plan += [{"actie": "pauze"}, {"actie": "hervat"}, {"actie": "seek", "naar_s": doel}]
        plan.append({"actie": "volgende"} if nr < items - 1 else {"actie": "pauze"})
    plan += [{"actie": "hervat"}, {"actie": "seek", "naar_s": 80}, {"actie": "pauze"}, {"actie": "hervat"}]
    return plan


def plan_positie_max_s(plan: list[dict[str, Any]], start_s: float = 0.0, per_actie_s: float = LAAT_S + 3) -> float:
    """Grootste referentiepositie als het plan met de gegeven wachttijd per actie draait (voor de controle van het plan)."""
    pos, speelt, hoogste = start_s + WARMING_S, True, 0.0
    for stap in plan:
        if stap["actie"] == "pauze":
            speelt = False
        elif stap["actie"] == "hervat":
            speelt = True
        elif stap["actie"] == "seek":
            pos = float(stap["naar_s"])
        elif stap["actie"] == "volgende":
            pos = 0.0
        pos += per_actie_s if speelt else 0.0
        hoogste = max(hoogste, pos)
    return hoogste


def beoordeel(metingen: list[dict[str, Any]], tolerantie_ms: float = TOLERANTIE_MS, min_n: int = MIN_ACTIES) -> dict[str, Any]:
    """Positieverschil na correctie: p95 van |verschil| en van |verschil| + meetonzekerheid, per leesbare meting."""
    geldig = [m for m in metingen if m.get("verschil_ms") is not None]
    if not geldig:
        return {"n": 0, "onleesbaar": len(metingen), "binnen_tolerantie": False, "gate": statistiek.gate_label(0, min_n)}
    absoluut = [abs(m["verschil_ms"]) for m in geldig]
    met_onzekerheid = [abs(m["verschil_ms"]) + m["onzekerheid_ms"] for m in geldig]
    p95 = statistiek.kwantiel(absoluut, 0.95)
    p95_onz = statistiek.kwantiel(met_onzekerheid, 0.95)
    return {"n": len(geldig), "onleesbaar": len(metingen) - len(geldig), "p95_ms": round(p95, 1), "p95_met_onzekerheid_ms": round(p95_onz, 1),
            "mediaan_ms": round(statistiek.kwantiel(absoluut, 0.5), 1), "max_ms": round(max(absoluut), 1),
            "gate": statistiek.gate_label(len(geldig), min_n), "tolerantie_ms": tolerantie_ms,
            "binnen_tolerantie": len(geldig) >= min_n and p95_onz <= tolerantie_ms}


def wissels(toestanden: list[tuple[float, bool]], van: float, tot: float) -> int:
    """Aantal keren dat de pauzestand van de tv wisselt tussen twee tijdstippen (monotone seconden)."""
    voor = [p for t, p in toestanden if t < van][-1:]  # de stand net vóór het venster: de eerste wissel in het venster telt mee
    reeks = voor + [p for t, p in toestanden if van <= t <= tot]
    return sum(1 for a, b in zip(reeks, reeks[1:], strict=False) if a != b)


def beoordeel_lus(per_actie: list[dict[str, Any]], commandos: dict[str, int] | None = None, max_per_actie: int = 2) -> dict[str, Any]:
    """Geen pauze/hervat-lus: een gevraagde pauze of hervatting geeft hooguit één wissel en één herhaling (twee commando's aan de tv);
    seeks en volgende aflevering geven geen duurzame wisselreeks. ``commandos`` telt wat de tv echt ontving (logcat)."""
    hoogste = max((a["wissels"] for a in per_actie), default=0)
    gevraagd = sum(1 for a in per_actie if a["actie"] in ("pauze", "hervat"))
    totaal = sum(a["wissels"] for a in per_actie)
    ontvangen = None if commandos is None else commandos.get("Pause", 0) + commandos.get("Unpause", 0)
    return {"gevraagde_wissels": gevraagd, "waargenomen_wissels": totaal, "hoogste_per_actie": hoogste,
            "pauze_hervat_commandos_tv": ontvangen,
            "geen_lus": hoogste <= max_per_actie and totaal <= gevraagd + len(per_actie) // 4
            and (ontvangen is None or ontvangen <= 2 * gevraagd)}


def stoptijd(logout_t: float, gezien: list[tuple[float, bool]]) -> float | None:
    """Seconden tussen het stoppen van de websessie en het eerste moment dat de tv niet meer als volger staat."""
    for t, volgt in gezien:
        if t >= logout_t and not volgt:
            return round(t - logout_t, 2)
    return None


# --- nagebootste websessie ---------------------------------------------------------------------------------------------

class Ws:
    """Minimale WebSocket-client (alleen tekstframes) voor de sessie-WebSocket van Jellyfin op 127.0.0.1."""

    def __init__(self, url: str, token: str, apparaat: str) -> None:
        d = urlsplit(url)
        self.sok = socket.create_connection((d.hostname or "127.0.0.1", d.port or 80), timeout=10)
        sleutel = base64.b64encode(os.urandom(16)).decode()
        self.sok.sendall((f"GET /socket?ApiKey={token}&deviceId={apparaat} HTTP/1.1\r\nHost: {d.netloc}\r\nUpgrade: websocket\r\n"
                          f"Connection: Upgrade\r\nSec-WebSocket-Key: {sleutel}\r\nSec-WebSocket-Version: 13\r\n\r\n").encode())
        kop = b""
        while b"\r\n\r\n" not in kop:
            stuk = self.sok.recv(1024)
            if not stuk:
                raise RuntimeError("WebSocket gesloten tijdens de handdruk")
            kop += stuk
        if b" 101 " not in kop.split(b"\r\n", 1)[0]:
            raise RuntimeError("WebSocket-handdruk geweigerd: " + kop.split(b"\r\n", 1)[0].decode("latin-1")[:60])
        self.rest = kop.split(b"\r\n\r\n", 1)[1]
        self.slot = threading.Lock()

    def _lees(self, n: int) -> bytes:
        while len(self.rest) < n:
            stuk = self.sok.recv(65536)
            if not stuk:
                raise ConnectionError("WebSocket gesloten")
            self.rest += stuk
        uit, self.rest = self.rest[:n], self.rest[n:]
        return uit

    def lees(self) -> str | None:
        """Volgend tekstbericht; None bij een time-out of sluiting."""
        tekst = b""
        while True:
            try:
                eerste, tweede = self._lees(2)
            except (TimeoutError, OSError, ConnectionError):
                return None
            lengte = tweede & 0x7F
            if lengte == 126:
                lengte = struct.unpack(">H", self._lees(2))[0]
            elif lengte == 127:
                lengte = struct.unpack(">Q", self._lees(8))[0]
            data = self._lees(lengte)
            opcode = eerste & 0x0F
            if opcode == 8:
                return None
            if opcode == 9:
                self._stuur(10, data)
                continue
            if opcode in (1, 0):
                tekst += data
                if eerste & 0x80:
                    return tekst.decode("utf-8", "replace")

    def _stuur(self, opcode: int, data: bytes) -> None:
        masker = os.urandom(4)
        kop = bytes([0x80 | opcode])
        kop += bytes([0x80 | len(data)]) if len(data) < 126 else b"\xfe" + struct.pack(">H", len(data))
        with self.slot:
            self.sok.sendall(kop + masker + bytes(b ^ masker[i % 4] for i, b in enumerate(data)))

    def stuur(self, tekst: str) -> None:
        self._stuur(1, tekst.encode())

    def sluit(self) -> None:
        try:
            self.sok.close()
        except OSError:
            pass


def iso(t: float) -> str:
    return datetime.fromtimestamp(t, UTC).strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z"


def van_iso(tekst: str) -> float:
    return datetime.fromisoformat(tekst.replace("Z", "+00:00")).timestamp()


class Webgroep:
    """Een nagebootste websessie die een SyncPlay-groep start en bestuurt, zoals jellyfin-web dat doet: groepsverzoeken via REST,
    groepsberichten via de WebSocket, Ready na elke wachtrij- of seekwijziging en voortgangsmeldingen (1 Hz)."""

    def __init__(self, url: str, gebruiker: str, wachtwoord: str, apparaat: str = "jl-s-g3-21-web", *, http: Http | None = None,
                 ws: Any = None) -> None:
        self.url, self.apparaat = url, apparaat
        if http is None:
            basis = f'MediaBrowser Client="Jellyfin Web", Device="Harnas web", DeviceId="{apparaat}", Version="12.4"'
            anoniem = Http(url, {"Authorization": basis})  # het token hoort bij dit apparaat-id; de WebSocket eist hetzelfde id
            auth = anoniem.doe("POST", "/Users/AuthenticateByName", body={"Username": gebruiker, "Pw": wachtwoord})
            self.token, self.gebruiker_id = auth["AccessToken"], auth["User"]["Id"]
            http = Http(url, {"Authorization": f'{basis}, Token="{self.token}"'})
            ws = Ws(url, self.token, apparaat)
        self.http, self.ws = http, ws
        self.slot = threading.RLock()
        self.groep = ""
        self.lijst: list[dict[str, str]] = []
        self.index = 0
        self.speelt = False
        self.pos0_ticks = 0
        self.t0 = time.time()
        self.geladen = ""
        self.sessie = uuid.uuid4().hex
        self.commandos: list[str] = []
        self.stop = threading.Event()
        self.draden = [threading.Thread(target=self._lees_lus, daemon=True), threading.Thread(target=self._voortgang_lus, daemon=True)]

    def start(self) -> None:
        for d in self.draden:
            d.start()

    def sluit(self) -> None:
        self.stop.set()
        self.ws.sluit()

    # -- referentieklok
    def referentie_ms(self, t: float | None = None) -> float:
        with self.slot:
            return self.pos0_ticks / 1e4 + ((time.time() if t is None else t) - self.t0) * 1000 * (1 if self.speelt else 0)

    def huidig_item(self) -> str:
        with self.slot:
            return self.lijst[self.index]["ItemId"] if self.lijst else ""

    # -- groepsberichten
    def verwerk(self, bericht: dict[str, Any]) -> None:
        soort, data = bericht.get("MessageType"), bericht.get("Data") or {}
        if soort == "ForceKeepAlive":
            self.ws.stuur(json.dumps({"MessageType": "KeepAlive"}))
        elif soort == "SyncPlayGroupUpdate" and data.get("Type") == "PlayQueue":
            wachtrij = data["Data"]
            with self.slot:
                self.lijst, self.index = wachtrij["Playlist"], wachtrij["PlayingItemIndex"]
                self.pos0_ticks, self.speelt, self.t0 = wachtrij["StartPositionTicks"], False, time.time()
            self._laad_item()
            self._ready(False)
        elif soort == "SyncPlayCommand":
            with self.slot:
                self.commandos.append(data["Command"])
                moment = van_iso(data["When"])
                if data["Command"] == "Unpause":
                    self.pos0_ticks, self.speelt, self.t0 = data["PositionTicks"], True, moment
                elif data["Command"] in ("Pause", "Stop"):
                    self.pos0_ticks, self.speelt, self.t0 = data["PositionTicks"], False, moment
                elif data["Command"] == "Seek":
                    self.pos0_ticks, self.speelt, self.t0 = data["PositionTicks"], False, moment
            if data["Command"] == "Seek":
                self._ready(False)

    def _ready(self, speelt: bool) -> None:
        with self.slot:
            pl, pos = self.lijst[self.index]["PlaylistItemId"], int(self.pos0_ticks)
        self.http.doe("POST", "/SyncPlay/Ready",
                      body={"When": iso(time.time()), "PositionTicks": pos, "IsPlaying": speelt, "PlaylistItemId": pl})

    def _laad_item(self) -> None:
        with self.slot:
            nieuw = self.huidig_item()
            oud, self.geladen = self.geladen, nieuw
            positie = int(self.pos0_ticks)
        if oud:
            self.http.doe("POST", "/Sessions/Playing/Stopped", body={"ItemId": oud, "PlaySessionId": self.sessie, "PositionTicks": positie})
        self.http.doe("POST", "/Sessions/Playing", body={"ItemId": nieuw, "PlaySessionId": self.sessie, "PositionTicks": positie,
                                                          "CanSeek": True,
                                                          "PlayMethod": "DirectPlay", "IsPaused": True})

    def _lees_lus(self) -> None:
        while not self.stop.is_set():
            tekst = self.ws.lees()
            if tekst is None:
                if self.stop.is_set():
                    return
                continue
            try:
                self.verwerk(json.loads(tekst))
            except (HttpFout, ValueError, KeyError, IndexError) as fout:
                print(f"websessie: bericht niet verwerkt ({type(fout).__name__})", flush=True)

    def _voortgang_lus(self) -> None:
        laatste_ka = time.monotonic()
        while not self.stop.wait(1.0):
            if time.monotonic() - laatste_ka > 20:
                self.ws.stuur(json.dumps({"MessageType": "KeepAlive"}))
                laatste_ka = time.monotonic()
            with self.slot:
                item, speelt, pos = self.geladen, self.speelt, int(self.referentie_ms() * 1e4)
            if item:
                try:
                    self.http.doe("POST", "/Sessions/Playing/Progress", body={
                        "ItemId": item, "PlaySessionId": self.sessie, "PositionTicks": pos, "IsPaused": not speelt, "CanSeek": True,
                        "PlayMethod": "DirectPlay", "EventName": "timeupdate"})
                except HttpFout:
                    pass

    # -- bediening
    def maak_groep(self, naam: str = "Volgmodus") -> str:
        self.groep = self.http.doe("POST", "/SyncPlay/New", body={"GroupName": naam})["GroupId"]
        return self.groep

    def speel(self, items: list[str], start_ticks: int = 0) -> None:
        self.http.doe("POST", "/SyncPlay/SetNewQueue", body={"PlayingQueue": items, "PlayingItemPosition": 0, "StartPositionTicks": start_ticks})

    def doe(self, stap: dict[str, Any]) -> None:
        actie = stap["actie"]
        if actie == "pauze":
            self.http.doe("POST", "/SyncPlay/Pause")
        elif actie == "hervat":
            self.http.doe("POST", "/SyncPlay/Unpause")
        elif actie == "seek":
            self.http.doe("POST", "/SyncPlay/Seek", body={"PositionTicks": int(stap["naar_s"] * 1e7)})
        elif actie == "volgende":
            with self.slot:
                pl = self.lijst[self.index]["PlaylistItemId"]
            self.http.doe("POST", "/SyncPlay/NextItem", body={"PlaylistItemId": pl})
        else:
            raise ValueError(f"onbekende actie {actie}")

    def afmelden(self) -> None:
        """Stopt de websessie zoals een gesloten browsertab (sessie-einde); de groep verliest haar enige lid."""
        self.stop.set()
        self.http.doe("POST", "/Sessions/Logout", verwacht=(200, 204))
        self.ws.sluit()


# --- emulator en tv -------------------------------------------------------------------------------------------------------

def schermraster(emu: android.Emulator) -> tuple[float, float, bytes]:
    """Ruwe schermafdruk met het tijdvenster eromheen (monotoon naar epoch-seconden, zoals in B03-020)."""
    voor = time.time()
    uit = subprocess.run(["docker", "exec", "-u", f"{os.getuid()}:{os.getgid()}", "-e", "HOME=/tmp", emu.cid,
                          str(android.SDK / "platform-tools/adb"), "exec-out", "screencap"], capture_output=True, timeout=20, check=False)
    return voor, time.time(), uit.stdout


class TvPeiler:
    """Peilt 1 Hz de sessie van de tv aan de serverkant: pauzestand, positie en titel; alleen lezen."""

    def __init__(self, http: Http, sessie_id: str) -> None:
        self.http, self.sessie_id = http, sessie_id
        self.toestanden: list[tuple[float, bool]] = []
        self.laatste: dict[str, Any] = {}
        self.stop = threading.Event()
        self.draad = threading.Thread(target=self._lus, daemon=True)

    def start(self) -> None:
        self.draad.start()

    def _lus(self) -> None:
        while not self.stop.wait(1.0):
            try:
                s = next((x for x in self.http.doe("GET", "/Sessions") if x["Id"] == self.sessie_id), None)
            except (HttpFout, OSError):
                continue
            if s and s.get("NowPlayingItem"):
                ps = s.get("PlayState") or {}
                self.laatste = {"item": s["NowPlayingItem"]["Id"], "pauze": bool(ps.get("IsPaused")), "ticks": ps.get("PositionTicks"),
                                "gemeld": s.get("LastPlaybackCheckIn")}
                self.toestanden.append((time.time(), bool(ps.get("IsPaused"))))

    def stand(self) -> dict[str, Any]:
        return dict(self.laatste)


def tv_sessie(admin: Http, apparaat_web: str, timeout: float = 90.0) -> dict[str, Any]:
    einde = time.monotonic() + timeout
    while time.monotonic() < einde:
        for s in admin.doe("GET", "/Sessions"):
            if (s.get("UserName") == ANDROID_GEBRUIKER and s.get("SupportsMediaControl") and s.get("DeviceId") != apparaat_web
                    and "android tv" in (s.get("Client") or "").lower()):
                return s
        time.sleep(2)
    raise RuntimeError("geen sessie van de tv-app met mediabesturing")


def schakel_watch(http: Http) -> None:
    """Zet de module Watch Together aan (ETag + If-Match + Idempotency-Key, zoals de pluginroutes eisen)."""
    status, _, kop = http.ruw("GET", "/media/v1/modules")
    etag = next((v for k, v in kop.items() if k.lower() == "etag"), "")
    if status != 200 or not etag:
        raise RuntimeError(f"modulelijst zonder bruikbare ETag (HTTP {status})")
    http.doe("PUT", "/media/v1/modules/watch", body={"enabled": True}, headers={"If-Match": etag, "Idempotency-Key": str(uuid.uuid4())})


SOCKET_TAG = "org.jellyfin.sdk.api.okhttp.OkHttpSocketConnection"
_COMMANDO_RX = re.compile(r'Receiving \(raw\) message .*"MessageType":"(Playstate|Play)"')
_NAAM_RX = re.compile(r'"Command":"(\w+)"')
_EPOCH_RX = re.compile(r"^\s*(\d+\.\d+)\s")


def tv_commando(regel: str) -> str | None:
    """De opdracht die de tv-app via haar sessie-WebSocket kreeg (Play, Pause, Unpause, Seek, NextTrack), of None."""
    m = _COMMANDO_RX.search(regel)
    if not m:
        return None
    if m.group(1) == "Play":
        return "Play"
    naam = _NAAM_RX.search(regel)
    return naam.group(1) if naam else None


def logcat_telling(regels: list[str], vanaf: float = 0.0) -> dict[str, int]:
    """Telt per opdracht de regels (met epoch-tijd) vanaf een tijdstip; zo zijn pauze/hervat-lussen en commando's na het stoppen zichtbaar."""
    teller: dict[str, int] = {}
    for regel in regels:
        t = _EPOCH_RX.match(regel)
        naam = tv_commando(regel)
        if naam and (t is None or float(t.group(1)) >= vanaf):
            teller[naam] = teller.get(naam, 0) + 1
    return teller


class LogcatStroom:
    """Leest de WebSocket-berichten van de tv-app mee uit logcat (epoch-tijd), zodat elk commando aan de tv telbaar is."""

    def __init__(self, emu: android.Emulator) -> None:
        self.regels: list[str] = []
        self.proces = subprocess.Popen(
            ["docker", "exec", "-u", f"{os.getuid()}:{os.getgid()}", "-e", "HOME=/tmp", emu.cid, str(android.SDK / "platform-tools/adb"),
             "logcat", "-v", "epoch", "-s", f"{SOCKET_TAG}:D"], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, errors="replace")
        self.draad = threading.Thread(target=self._lees, daemon=True)
        self.draad.start()

    def _lees(self) -> None:
        assert self.proces.stdout
        for regel in self.proces.stdout:
            if "Receiving (raw)" in regel and "KeepAlive" not in regel:
                self.regels.append(regel.rstrip())

    def stop(self) -> None:
        self.proces.terminate()
        self.draad.join(timeout=5)



# --- de proef -------------------------------------------------------------------------------------------------------------

def wacht_op_rust(max_wacht: float = 900.0) -> float:
    """Zoals ``meetslot.wacht_op_rust``, maar het eigen ``gradle.lock`` telt niet als ander zwaar slot."""
    begin = time.monotonic()
    while time.monotonic() - begin < max_wacht:
        if meetslot.loadavg()[0] <= meetslot.LASTGRENS and not [n for n in meetslot.actieve_zware_sloten() if n != "gradle.lock"]:
            break
        time.sleep(5)
    return time.monotonic() - begin


@contextmanager
def eigen_run(containers: list[str]) -> Iterator[meetslot.RunLast]:
    """Zoals ``meetslot.run``, maar het eigen ``gradle.lock`` (het harnas houdt het zelf vast) telt niet als ander zwaar slot."""
    zwaar = [n for n in meetslot.actieve_zware_sloten() if n != "gradle.lock"]
    last = meetslot.RunLast(systeem="jelly-leon", run=1, begin=meetslot.nu(), loadavg_voor=meetslot.loadavg(), zware_sloten_voor=zwaar)
    meting = meetslot.CpuMeting(containers).start()
    try:
        yield last
    finally:
        last.cpu = meting.stop()
        last.eind = meetslot.nu()
        last.loadavg_na = meetslot.loadavg()
        last.zware_sloten_na = [n for n in meetslot.actieve_zware_sloten() if n != "gradle.lock"]
        meetslot.beoordeel(last)


def framecode_set() -> Path:
    return UITVOER / setnaam(RECEPTEN["f1-framecode"], "vol", SEED)


def meet_tv(emu: android.Emulator, web: Webgroep, peiler: TvPeiler, actie: dict[str, Any], moment: str, t_actie: float) -> dict[str, Any]:
    """Eén meting: framenummer van de tv (tot drie pogingen) tegen de referentieklok van de webgroep."""
    rij: dict[str, Any] = {"nr": actie["nr"], "actie": actie["actie"], "moment": moment, "na_actie_s": round(time.time() - t_actie, 2),
                           "verschil_ms": None}
    for poging in range(3):
        voor, na, ruw = schermraster(emu)
        frame = lees_raster(ruw)
        if frame is not None:
            midden = (voor + na) / 2
            tv_ms = frame_ms(frame)
            rij.update(frame=frame, tv_ms=round(tv_ms, 1), ref_ms=round(web.referentie_ms(midden), 1), poging=poging + 1,
                       verschil_ms=round(tv_ms - web.referentie_ms(midden), 1), onzekerheid_ms=round((na - voor) * 500 + FRAME_MS, 1))
            break
        time.sleep(0.7)
    stand = peiler.stand()
    rij["server_tv_ms"] = round(stand["ticks"] / 1e4, 1) if stand.get("ticks") is not None else None
    rij["tv_item_ok"] = stand.get("item") == web.huidig_item()
    rij["tv_item"], rij["web_item"] = (stand.get("item") or "")[:6], web.huidig_item()[:6]
    return rij


def draai_scenario(server: StockServer, emu: android.Emulator, web: Webgroep, tv: dict[str, Any], peiler: TvPeiler,
                   plan: list[dict[str, Any]], items: list[str], uitmap: Path, naam: str) -> dict[str, Any]:
    admin = server.jf.a  # type: ignore[union-attr]
    uit: dict[str, Any] = {"acties": [], "metingen": []}
    web.maak_groep()
    volgbaar = web.http.doe("GET", "/media/v1/watch/sessions/followable")["items"]
    uit["volgbaar_bevat_tv"] = any(x["session_id"] == tv["Id"] for x in volgbaar)
    gekoppeld = web.http.doe("POST", f"/media/v1/watch/groups/{web.groep}/followers", body={"session_id": tv["Id"]},
                             headers={"Idempotency-Key": str(uuid.uuid4())}, verwacht=(201,))
    uit["koppeling"] = {"status": gekoppeld["status"], "label": gekoppeld["label"]}
    web.speel(items)
    einde = time.monotonic() + WARMING_S + 30
    while time.monotonic() < einde and peiler.stand().get("item") != items[0]:
        time.sleep(1)
    uit["tv_speelt_eerste_item"] = peiler.stand().get("item") == items[0]
    if not uit["tv_speelt_eerste_item"]:
        raise RuntimeError("de tv speelde na het koppelen de eerste aflevering niet")
    time.sleep(WARMING_S)
    emu.schermafdruk(uitmap / f"{naam}-opwarmen.png")
    t_begin = time.time()
    for nr, stap in enumerate(plan, 1):
        stap = {**stap, "nr": nr}
        t_actie = time.time()
        web.doe(stap)
        wacht = t_actie + VROEG_S - time.time()
        if wacht > 0:
            time.sleep(wacht)
        uit["metingen"].append(meet_tv(emu, web, peiler, stap, "vroeg", t_actie))
        wacht = t_actie + LAAT_S - time.time()
        if wacht > 0:
            time.sleep(wacht)
        uit["metingen"].append(meet_tv(emu, web, peiler, stap, "laat", t_actie))
        uit["acties"].append({"nr": nr, "actie": stap["actie"], "wissels": wissels(peiler.toestanden, t_actie, time.time()),
                              "tv_titel_gelijk": uit["metingen"][-1]["tv_item_ok"]})
        print(f"  actie {nr}/{len(plan)} {stap['actie']}: laat {uit['metingen'][-1].get('verschil_ms')} ms", flush=True)
    uit["duur_s"] = round(time.time() - t_begin, 1)
    diag = admin.doe("GET", f"/media/v1/watch/groups/{web.groep}/diagnostics")
    uit["diagnose_volgers"] = [{"label": v["label"], "status": v["status"]} for v in diag["followers"]]
    return uit


def stop_proef(web: Webgroep, server: StockServer, tv: dict[str, Any], peiler: TvPeiler) -> dict[str, Any]:
    """De controlerende websessie stopt: meet hoe snel de tv niet meer als volger staat en of de tv daarna met rust blijft."""
    waarnemer_kop = CLIENT.replace("jl-b03016-harnas", "jl-s-g3-21-waarnemer")
    auth = Http(server.url, {"Authorization": waarnemer_kop}).doe(
        "POST", "/Users/AuthenticateByName", body={"Username": ANDROID_GEBRUIKER, "Pw": ANDROID_WACHTWOORD})
    waarnemer = Http(server.url, {"Authorization": waarnemer_kop + f', Token="{auth["AccessToken"]}"'})
    t_stop = time.time()
    web.afmelden()
    gezien: list[tuple[float, bool]] = []
    einde = time.monotonic() + 40
    while time.monotonic() < einde:
        items = waarnemer.doe("GET", "/media/v1/watch/sessions/followable")["items"]
        tv_rij = next((x for x in items if x["session_id"] == tv["Id"]), None)
        gezien.append((time.time(), bool(tv_rij and tv_rij["following_group_id"])))
        if tv_rij and not tv_rij["following_group_id"]:
            break
        time.sleep(0.5)
    duur = stoptijd(t_stop, gezien)
    time.sleep(20)  # de tv mag nu geen enkel bedieningscommando meer krijgen
    rust = wissels(peiler.toestanden, t_stop + (duur or 0), time.time())
    return {"t_stop": round(t_stop, 3), "stoptijd_s": duur, "max_s": STOP_MAX_S,
            "binnen_max": duur is not None and duur <= STOP_MAX_S, "wissels_na_stop": rust,
            "tv_titel_blijft": peiler.stand().get("item") is not None}


def draai_poging(args: argparse.Namespace, app: dict[str, Any], gib: int, apk_map: Path, server_plugin: Path, uitmap: Path) -> dict[str, Any]:
    """Eén app, één geheugenlimiet: verse server, verse emulator, het hele scenario."""
    sleutel = app["sleutel"]
    set_pad = framecode_set()
    koppelingen = {f"/media/movies/Framecode {x}/Framecode {x} (2026).mkv": "sync/hero-framecode.mkv" for x in ITEMS}
    plan = maak_plan()
    poging: dict[str, Any] = {"app": sleutel, "pakket": app["pakket"], "geheugenlimiet_gib": gib, "plan_acties": len(plan)}
    wacht = wacht_op_rust()
    poging["wachttijd_rust_s"] = round(wacht, 1)
    server = StockServer(f"volgmodus-{sleutel}", gpu=False, corpus=set_pad, koppelingen=koppelingen, werk=args.werk, cpus="2",
                         plugin=server_plugin)
    emu = android.Emulator("tv", geheugen_gib=gib, avd_map=args.werk / "avd", adb_poort=ADB_POORT)
    web: Webgroep | None = None
    peiler: TvPeiler | None = None
    stroom: LogcatStroom | None = None
    try:
        server.start()
        server.inrichten([("Framecode", "movies", ["/media/movies"])])
        assert server.jf
        jf = server.jf
        jf.gebruiker(ANDROID_GEBRUIKER, ANDROID_WACHTWOORD)
        schakel_watch(jf.a)
        capab = jf.a.doe("GET", "/media/v1/watch/capabilities")
        poging["decorator_actief"] = capab.get("decorator_active")
        items = [i["Id"] for i in sorted(jf.items(), key=lambda i: i["Path"]) if "/Framecode " in i["Path"]]
        if len(items) != len(ITEMS):
            raise RuntimeError(f"verwacht {len(ITEMS)} framecode-items, gevonden {len(items)}")
        android.maak_avd("tv", args.werk / "avd")
        poging["boot_s"] = round(emu.start(apk_map), 1)
        inst = emu.adb("install", "-r", f"/apk/{app['naam']}", timeout=300)
        poging["installatie"] = (inst.stdout + inst.stderr).strip()[-80:]
        with eigen_run([server.container_id, emu.cid]) as last:
            url = f"http://10.0.2.2:{server.poort}"
            poging["inloggen"] = _inloggen_tv(emu, url, server, app["pakket"])
            web = Webgroep(server.url, ANDROID_GEBRUIKER, ANDROID_WACHTWOORD)
            web.start()
            tv = tv_sessie(jf.a, web.apparaat)
            poging["tv_sessie"] = {"client": tv.get("Client"), "apparaat": tv.get("DeviceName"), "versie": tv.get("ApplicationVersion")}
            peiler = TvPeiler(jf.a, tv["Id"])
            peiler.start()
            emu.adb("logcat", "-c")
            stroom = LogcatStroom(emu)
            poging["scenario"] = draai_scenario(server, emu, web, tv, peiler, plan, items, uitmap, f"volgmodus-{sleutel}-{gib}gib")
            poging["stop"] = stop_proef(web, server, tv, peiler)
            stroom.stop()
            poging["tv_commandos"] = logcat_telling(stroom.regels)
            poging["tv_commandos_na_stop"] = logcat_telling(stroom.regels, poging["stop"]["t_stop"])
            (uitmap / f"tv-commandos-{sleutel}-{gib}gib.txt").write_text("\n".join(stroom.regels) + "\n", encoding="utf-8")
            emu.schermafdruk(uitmap / f"volgmodus-{sleutel}-{gib}gib-einde.png")
        poging["geheugen"] = emu.geheugen()
        poging["last"] = last.als_dict()
        s = poging["scenario"]
        poging["beoordeling"] = beoordeel([m for m in s["metingen"] if m["moment"] == "laat"])
        poging["vroeg"] = beoordeel([m for m in s["metingen"] if m["moment"] == "vroeg"])
        poging["lus"] = beoordeel_lus(s["acties"], poging["tv_commandos"])
        poging["diagnose_label_ok"] = any(v["label"] == LABEL and v["status"] == "actief" for v in s["diagnose_volgers"])
        poging["ok"] = bool(poging["beoordeling"]["binnen_tolerantie"] and poging["lus"]["geen_lus"] and poging["stop"]["binnen_max"]
                            and poging["stop"]["wissels_na_stop"] == 0 and not poging["tv_commandos_na_stop"]
                            and poging["diagnose_label_ok"] and last.geldig
                            and not poging["geheugen"].get("oom_kill"))
    except (RuntimeError, ValueError, HttpFout, OSError, subprocess.SubprocessError, KeyError) as fout:
        poging["fout"] = f"{type(fout).__name__}: {str(fout)[:300]}"
        poging["ok"] = False
        if "geheugen" not in poging and emu.cid:
            poging["geheugen"] = emu.geheugen()
    finally:
        if web:
            web.sluit()
        if peiler:
            peiler.stop.set()
        if stroom and stroom.proces.poll() is None:
            stroom.stop()
        poging.setdefault("serverlog_waarschuwingen", [r[:160] for r in server.logs(2000).splitlines() if "stopte een volger" in r][:5])
        emu.stop()
        server.verwijder()
    return poging


def maak_document(resultaten: list[dict[str, Any]], args: argparse.Namespace, plugin_sha: str, apps: list[dict[str, Any]]) -> dict[str, Any]:
    metingen = []
    for app, r in zip(apps, resultaten, strict=False):
        s = r.get("scenario", {})
        laat = [m for m in s.get("metingen", []) if m["moment"] == "laat" and m.get("verschil_ms") is not None]
        absoluut = [abs(m["verschil_ms"]) for m in laat] or [0.0]
        beoordeling = r.get("beoordeling", {})
        interval = statistiek.bootstrap(absoluut, lambda x: statistiek.kwantiel(x, 0.95)) if laat else None
        m = bewijs.metriek(
            id=f"JLT-07-{app['sleutel']}", functie="Watch Together volgmodus (B03-026)",
            omschrijving=f"p95-positieverschil tv-app ({app['sleutel']}) na correctie, {beoordeling.get('n', 0)} acties",
            methode="framecode-raster uit schermafdruk (emulator) tegen de referentieklok van de webgroep; 17 s na elke actie",
            systeem="jelly-leon", soort="continu" if laat else "telling", image=STOCK_IMAGE, seed=SEED,
            runs=[{"last": r.get("last", {"loadavg_voor": [0, 0, 0], "geldig": False}), "waarden_ms": absoluut}],
            waarde=beoordeling, interval=interval, n=beoordeling.get("n", 0), eenheid="ms", gate=beoordeling.get("gate", ""),
            validatie=UITSLAG["ok" if r.get("ok") else "mislukt"],
            opmerking="Swiftfin NIET GEVALIDEERD (Mac/Xcode); echte tv's NIET GEVALIDEERD (hardware)")
        m["details"] = {k: v for k, v in r.items() if k not in ("last",)}
        metingen.append(m)
    return {"schema": bewijs.SCHEMA, "werkpakket": "B03-026", "test": "JLT-07",
            "label": "definitief-forkbasis", "images": {"stock": STOCK_IMAGE},
            "plugin_dll_sha256": plugin_sha,
            "framecode_set_sha256": json.loads((framecode_set() / "manifest.json").read_text(encoding="utf-8"))["set_sha256"],
            "begin": args.begin, "eind": meetslot.nu(), "machine": meetslot.machine(), "metingen": metingen,
            "niet_gevalideerd": ["Swiftfin NIET GEVALIDEERD (Mac/Xcode)", "echte tv's NIET GEVALIDEERD (hardware)",
                                 "echte browser als controlerende websessie: nagebootst via REST/WebSocket"]}


def haal_apps(args: argparse.Namespace) -> tuple[list[dict[str, Any]], dict[str, Path]]:
    """De stock-app (publiek pakket, sha256 gecontroleerd) en de Jelly Leon-build uit jelly-leon-clients (alleen gelezen en gekopieerd)."""
    apps, mappen = [], {}
    stock = args.werk / "apk-stock"
    stock.mkdir(parents=True, exist_ok=True)
    a = android.APKS["androidtv"]
    download(a["url"], stock / a["naam"], a["sha256"])
    apps.append({**APP_STOCK, "sha256": sha256_bestand(stock / a["naam"]), "versie": "0.19.10"})
    mappen["stock"] = stock
    if args.jl_apk:
        jl = args.werk / "apk-jl"
        jl.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(args.jl_apk, jl / args.jl_apk.name)
        apps.append({"sleutel": "jelly-leon", "naam": args.jl_apk.name, "pakket": args.jl_pakket,
                     "sha256": sha256_bestand(jl / args.jl_apk.name),
                     "versie": args.jl_apk.name})
        mappen["jelly-leon"] = jl
    return apps, mappen


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h volgmodus", description=__doc__)
    p.add_argument("--plugin-dll", type=Path, required=True, help="gebouwde Jellyfin.Plugin.JellyLeon.dll (Release) met de volgmodus")
    p.add_argument("--uit", type=Path, required=True, help="bewijs-JSON (schema b03-016-baseline/1, validatie Sim-getest of Sim-mislukt)")
    p.add_argument("--jl-apk", type=Path, help="Jelly Leon-build van de tv-app uit jelly-leon-clients (alleen lezen, wordt gekopieerd)")
    p.add_argument("--jl-pakket", default="org.jellyfin.androidtv.jellyleon.debug")
    p.add_argument("--werk", type=Path, default=WERK / "volgmodus")
    a = p.parse_args(argv)
    a.begin = meetslot.nu()
    a.werk = a.werk.resolve()
    if not Path("/dev/kvm").exists():
        print("STOP: /dev/kvm ontbreekt in deze omgeving (stopregel S-G3-21)", file=sys.stderr)
        return 3
    if not framecode_set().is_dir():
        print(f"framecode-set ontbreekt: python -m b03h corpus maak f1-framecode --schaal vol ({framecode_set()})", file=sys.stderr)
        return 2
    plan = maak_plan()
    if len(plan) < MIN_ACTIES or plan_positie_max_s(plan) > DUUR_S - 15:
        print("ongeldig actieplan", file=sys.stderr)
        return 2
    a.werk.mkdir(parents=True, exist_ok=True)
    uitmap = a.uit.parent / (a.uit.stem + "-bijlagen")
    uitmap.mkdir(parents=True, exist_ok=True)
    apps, mappen = haal_apps(a)
    plugin_sha = sha256_bestand(a.plugin_dll)
    resultaten = []
    with meetslot.exclusief_slot("gradle.lock", bij_wachten=print) as wacht:  # één emulator tegelijk, zoals android.py eist
        print(f"gradle.lock verkregen na {wacht:.0f} s", flush=True)
        for app in apps:
            for gib in (4, 5):
                print(f"=== {app['sleutel']} ({gib} GiB) ===", flush=True)
                r = draai_poging(a, app, gib, mappen[app["sleutel"]], a.plugin_dll, uitmap)
                resultaten.append(r)
                samenvatting = {k: r.get(k) for k in ("ok", "fout", "beoordeling", "lus", "stop")}
                print(json.dumps(samenvatting, ensure_ascii=False, default=str), flush=True)
                if r["ok"] or not r.get("geheugen", {}).get("oom_kill"):
                    break
    # per app de laatste poging in het bewijs; eerdere pogingen (OOM bij 4 GiB) staan er ook in
    laatste: dict[str, dict[str, Any]] = {}
    for r in resultaten:
        r["eerdere_pogingen"] = [x["geheugenlimiet_gib"] for x in resultaten if x["app"] == r["app"] and x is not r]
        laatste[r["app"]] = r
    document = maak_document([laatste[app["sleutel"]] for app in apps], a, plugin_sha, apps)
    document["apps"] = [{k: v for k, v in app.items() if k != "naam"} | {"bestand": app["naam"]} for app in apps]
    document["alle_pogingen"] = [{"app": r["app"], "gib": r["geheugenlimiet_gib"], "ok": r["ok"], "fout": r.get("fout"),
                                  "oom_kill": r.get("geheugen", {}).get("oom_kill")} for r in resultaten]
    bewijs.schrijf(a.uit, document)
    ok = all(r["ok"] for r in laatste.values())
    print(f"JLT-07: {'Sim-getest' if ok else 'Sim-mislukt'} -> {a.uit}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
