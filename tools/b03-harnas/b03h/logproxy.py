"""Loggende proxy voor de clientmatrix (S-G3-09, B03-010, JLT-63 meetdeel; BOUWPLAN §10.14).

Een TCP-doorgeefluik op 127.0.0.1 tussen één client en de testserver. De bytes gaan ongewijzigd door; een kopie van de
richting client → server wordt als HTTP/1.1 gelezen. Per verzoek blijft alleen over: methode, pad zonder query, de
routeklasse, de namen van de queryparameters en of er een aanmelding in een kop of in de URL zat. Tokens, querywaarden en
bodies komen nooit in het logboek. Na een ``Upgrade`` (WebSocket) of een chunked verzoekbody stopt het lezen van die
verbinding (het doorgeven gaat door); dat telt als ``ondoorzichtig``.
"""

from __future__ import annotations

import asyncio
import re
import threading
from collections import Counter
from typing import Any
from urllib.parse import parse_qsl, unquote, urlsplit

# Routeklassen; ASP.NET-routing is hoofdletterongevoelig. De eerste drie zijn de doelroutes van B03-010.
KLASSEN: list[tuple[str, re.Pattern[str]]] = [
    ("video_stream", re.compile(r"^/videos/[^/]+/stream(\.[^/]+)?$", re.I)),
    ("audio_stream", re.compile(r"^/audio/[^/]+/stream(\.[^/]+)?$", re.I)),
    ("ondertitel_stream", re.compile(r"^/videos/[^/]+/[^/]+/subtitles/\d+/(\d+/)?stream\.[^/]+$", re.I)),
    ("hls_segment_legacy", re.compile(r"^/(audio|videos)/[^/]+/hls/", re.I)),
    ("hls", re.compile(r"^/(audio|videos)/[^/]+/(master|main|live)\.m3u8$|^/(audio|videos)/[^/]+/hls1/", re.I)),
    ("bijlage", re.compile(r"^/videos/[^/]+/[^/]+/attachments/\d+$", re.I)),
    ("live_stream", re.compile(r"^/(liverecordings|livestreamfiles)/", re.I)),
    ("afbeelding", re.compile(r"^/((items|artists|genres|musicgenres|persons|studios|users)/[^/]+/images(/|$)"
                              r"|userimage$|branding/splashscreen$)", re.I)),
]
DOELKLASSEN = ("video_stream", "audio_stream", "ondertitel_stream")
GELDIG = ("kop", "apikey_url")
# 12.4 aanvaardt alleen `Authorization: MediaBrowser … Token=…`; X-Emby-Token, X-MediaBrowser-Token en
# X-Emby-Authorization geven 401 op beschermde routes (UG-GEM-1, BG-01) en tellen hier als legacy.
LEGACY_KOPPEN = ("x-emby-token", "x-mediabrowser-token", "x-emby-authorization")


def kop_delen(kop: str) -> dict[str, str] | None:
    """`Authorization` zoals 12.4 hem leest (AuthorizationContext.GetAuthorization en GetParts, legacy uit): het schema moet
    `MediaBrowser` zijn (hoofdletterongevoelig), de sleutels zijn hoofdlettergevoelig. None bij een ander schema."""
    schema, spatie, rest = kop.partition(" ")
    if not spatie or schema.lower() != "mediabrowser":
        return None
    delen: dict[str, str] = {}
    open_, begin, sleutel = False, 0, ""
    for i, teken in enumerate(rest):
        if teken in '",':
            open_ = (not open_) == (teken == '"')
            if teken == "," and not open_:
                if begin < i:
                    delen[sleutel] = rest[begin:i].strip().strip('"')
                    sleutel = ""
                begin = i + 1
        elif not open_ and teken == "=":
            sleutel, begin = rest[begin:i].strip(), i + 1
    if begin < len(rest):
        delen[sleutel] = rest[begin:].strip().strip('"')
    return delen


def klasse(pad: str) -> str:
    for naam, patroon in KLASSEN:
        if patroon.search(pad):
            return naam
    return "overig"


def ontleed_kop(kop: bytes) -> dict[str, Any] | None:
    """Eén verzoekkop (tot en met de lege regel) naar een logregel zonder geheimen; None als het geen HTTP-verzoek is."""
    regels = kop.decode("latin-1").split("\r\n")
    delen = regels[0].split(" ")
    if len(delen) != 3 or not delen[2].startswith("HTTP/"):
        return None
    koppen: dict[str, str] = {}
    for regel in regels[1:]:
        if ":" in regel:
            k, v = regel.split(":", 1)
            koppen[k.strip().lower()] = v.strip()
    url = urlsplit(delen[1])
    pad = unquote(url.path)
    namen = sorted({k for k, _ in parse_qsl(url.query, keep_blank_values=True)})
    autorisatie = koppen.get("authorization", "")
    kop_token = bool((kop_delen(autorisatie) or {}).get("Token"))
    # Het schema `Emby` hoort bij de legacy-aanmelding (alleen met EnableLegacyAuthorization, die in 12.4 uit staat).
    kop_legacy = any(koppen.get(k) for k in LEGACY_KOPPEN) or autorisatie.lower().startswith("emby ")
    apikey = any(n.lower() == "apikey" for n in namen)  # ASP.NET leest queryparameters hoofdletterongevoelig
    return {"methode": delen[0], "pad": pad, "klasse": klasse(pad), "query": namen,
            "kop_token": kop_token, "kop_legacy": kop_legacy, "apikey_url": apikey,
            "api_key_url": any(n.lower() == "api_key" for n in namen),
            "upgrade": "upgrade" in koppen.get("connection", "").lower(),
            "chunked": "chunked" in koppen.get("transfer-encoding", "").lower(),
            "lengte": int(koppen.get("content-length", "0") or 0)}


class Lezer:
    """Leest een bytestroom client → server en levert per volledig verzoek een logregel."""

    def __init__(self) -> None:
        self.buffer = b""
        self.overslaan = 0
        self.ondoorzichtig = False
        self.verzoeken: list[dict[str, Any]] = []

    def voed(self, data: bytes) -> None:
        if self.ondoorzichtig:
            return
        self.buffer += data
        while True:
            if self.overslaan:
                weg = min(self.overslaan, len(self.buffer))
                self.buffer, self.overslaan = self.buffer[weg:], self.overslaan - weg
                if self.overslaan:
                    return
            einde = self.buffer.find(b"\r\n\r\n")
            if einde < 0:
                if len(self.buffer) > 65536:  # geen HTTP-kop binnen 64 KiB: niet verder lezen
                    self.ondoorzichtig, self.buffer = True, b""
                return
            regel = ontleed_kop(self.buffer[:einde])
            self.buffer = self.buffer[einde + 4:]
            if regel is None:
                self.ondoorzichtig, self.buffer = True, b""
                return
            self.verzoeken.append(regel)
            if regel["upgrade"] or regel["chunked"]:
                self.ondoorzichtig, self.buffer = True, b""
                return
            self.overslaan = regel["lengte"]


def aanmelding(v: dict[str, Any]) -> str:
    """Hoe het verzoek zich aanmeldt. Alleen ``kop`` en ``apikey_url`` zijn in 12.4 geldig; ``api_key`` en de oude koppen
    weigert 12.4 op beschermde routes (UG-GEM-1)."""
    if v["kop_token"]:
        return "kop"
    if v["apikey_url"]:
        return "apikey_url"
    if v["kop_legacy"]:
        return "kop_legacy"
    if v["api_key_url"]:
        return "api_key_url_legacy"
    return "geen"


def samenvatting(verzoeken: list[dict[str, Any]], ondoorzichtig: int = 0) -> dict[str, Any]:
    """Per routeklasse het aantal verzoeken per aanmeldvorm, en de doelroutes zonder geldige aanmelding."""
    per: dict[str, Counter[str]] = {}
    for v in verzoeken:
        per.setdefault(v["klasse"], Counter())[aanmelding(v)] += 1
    zonder = sorted({f"{v['methode']} {v['klasse']}" for v in verzoeken
                     if v["klasse"] in DOELKLASSEN and aanmelding(v) not in GELDIG})
    return {"verzoeken": len(verzoeken), "ondoorzichtige_verbindingen": ondoorzichtig,
            "per_klasse": {k: dict(sorted(c.items())) for k, c in sorted(per.items())},
            "doelroutes_gezien": sum(per.get(k, Counter()).total() for k in DOELKLASSEN),
            "doelroutes_zonder_geldige_aanmelding": zonder}


class LogProxy:
    """Proxy in een eigen draad: ``with LogProxy(poort_server) as p: … p.url …; p.samenvatting()``."""

    def __init__(self, doelpoort: int, doelhost: str = "127.0.0.1") -> None:
        self.doel = (doelhost, doelpoort)
        self.poort = 0
        self.lezers: list[Lezer] = []
        self._lus = asyncio.new_event_loop()
        self._klaar = threading.Event()
        self._draad = threading.Thread(target=self._draai, daemon=True)
        self._server: asyncio.base_events.Server | None = None

    @property
    def url(self) -> str:
        return f"http://127.0.0.1:{self.poort}"

    async def _pomp(self, r: asyncio.StreamReader, w: asyncio.StreamWriter, lezer: Lezer | None) -> None:
        try:
            while data := await r.read(65536):
                if lezer is not None:
                    lezer.voed(data)
                w.write(data)
                await w.drain()
        except (ConnectionError, OSError):
            pass
        finally:
            w.close()

    async def _verbinding(self, cr: asyncio.StreamReader, cw: asyncio.StreamWriter) -> None:
        try:
            sr, sw = await asyncio.open_connection(*self.doel)
        except OSError:
            cw.close()
            return
        lezer = Lezer()
        self.lezers.append(lezer)
        await asyncio.gather(self._pomp(cr, sw, lezer), self._pomp(sr, cw, None))

    def _draai(self) -> None:
        asyncio.set_event_loop(self._lus)
        self._server = self._lus.run_until_complete(asyncio.start_server(self._verbinding, "127.0.0.1", 0))
        self.poort = self._server.sockets[0].getsockname()[1]
        self._klaar.set()
        self._lus.run_forever()

    def __enter__(self) -> LogProxy:
        self._draad.start()
        if not self._klaar.wait(10):
            raise RuntimeError("logproxy start niet")
        return self

    def __exit__(self, *_: object) -> None:
        if self._server is not None:
            self._lus.call_soon_threadsafe(self._server.close)
        self._lus.call_soon_threadsafe(self._lus.stop)
        self._draad.join(10)

    def verzoeken(self) -> list[dict[str, Any]]:
        return [v for lezer in list(self.lezers) for v in list(lezer.verzoeken)]

    def samenvatting(self) -> dict[str, Any]:
        return samenvatting(self.verzoeken(), sum(lezer.ondoorzichtig for lezer in self.lezers))
