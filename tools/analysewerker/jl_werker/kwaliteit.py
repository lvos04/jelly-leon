"""Kwaliteitspas voor F4 (S-G3-11, B03-051): niveau 1 (structuur) en niveau 1,5 (steekproef); niveau 2 (S-G3-12, B03-052).

Niveau 1: snelle vingerafdruk (grootte plus sha256 van de eerste en laatste 4 MiB), `ffprobe` voor de container en de
sporen, en de staartcontrole (de laatste pakkettijden tegen de containerduur). Niveau 1,5 voegt het CPU-decoderen toe van
3 vensters van 10 s op 10, 50 en 90 procent. De werker beslist niets: hij levert ruwe feiten (exitcodes, foutregels met hun
bronvoorvoegsel, laatste pakkettijden) en de plugin (`Modules/Quality/Detectie`) maakt er bevindingen van. Het bestand wordt
alleen gelezen; er is geen cache en geen uitvoerbestand, en foutregels bevatten nooit het pad.

De verificatierun (S-G3-14, niveau `verify`) herhaalt de probe en de staartcontrole en decodeert één venster van plus en min 10 s
(`van_s` is het begin, 20 s lang) met één thread; de plugin vergelijkt de uitkomst met de eerste run.

Niveau 2 decodeert één brok van 10 min (`van_s`) helemaal, met audio- en beeldmetingen als logregels; de plugin plant de
brokken achter elkaar en bewaart het checkpoint. Bij foutregels zoekt een tweede, korte decode het eerste foutpakket.
"""

import hashlib
import json
import math
import os
import re
import subprocess
import time

from . import bestandspas, opdrachten
from .bestandspas import PasFout

VERSIE = 1
NIVEAUS = frozenset({"1", "1.5", "2", "verify"})
VERIFICATIE_VENSTER_S = 20.0  # plus en min 10 s rond de grove tijd van de bevinding
MAX_LIJST = 200
LUID_DB = -1.0  # seconden met een piek vanaf deze waarde gaan mee als ruwe feiten (de plugin beslist over clipping)
BLOK = 4 * 1024 * 1024
STAART_S = 10.0
PUNTEN = (0.10, 0.50, 0.90)
MAX_REGELS = 20
MAX_REGEL = 300


def snelle_vingerafdruk(pad: str) -> dict:
    """Grootte en sha256 over de eerste en de laatste 4 MiB (een bestand tot 8 MiB wordt één keer helemaal gelezen)."""
    with open(pad, "rb") as bestand:
        grootte = os.fstat(bestand.fileno()).st_size
        kop = bestand.read(BLOK)
        staart = b""
        if grootte > BLOK:
            bestand.seek(max(BLOK, grootte - BLOK))
            staart = bestand.read(BLOK)
    return {"grootte": grootte, "sha256": hashlib.sha256(kop + staart).hexdigest(), "gelezen": len(kop) + len(staart)}


def venster_starts(duur: float) -> list[float]:
    """Begin van de vensters op 10, 50 en 90 procent; nooit voorbij het einde, en korte media geeft minder (verschillende) vensters."""
    laatste = max(0.0, duur - opdrachten.KWALITEIT_VENSTER_S)
    return sorted({round(min(punt * duur, laatste), 3) for punt in PUNTEN})


def regels(tekst: bytes, bron: str) -> list[str]:
    """De niet-lege stderr-regels, begrensd, met het mediapad vervangen door <media>."""
    uit = [r.replace(bron, "<media>")[:MAX_REGEL] for r in tekst.decode("utf-8", "replace").splitlines() if r.strip()]
    return uit[:MAX_REGELS]


def staart_tijden(tekst: bytes) -> dict[str, float]:
    """Per spoor de laatste pakkettijd uit `stream_index,pts_time`; regels zonder tijd (N/A) tellen niet."""
    laatste: dict[str, float] = {}
    for regel in tekst.decode("ascii", "replace").splitlines():
        delen = regel.strip().split(",")
        try:
            spoor, tijd = str(int(delen[0])), float(delen[1])
        except (ValueError, IndexError):
            continue
        if tijd == tijd and tijd not in (float("inf"), float("-inf")):
            laatste[spoor] = max(laatste.get(spoor, tijd), tijd)
    return laatste


def lees_probe(uit: bytes) -> dict:
    try:
        gegevens = json.loads(uit)
        duur = (gegevens.get("format") or {}).get("duur") or (gegevens.get("format") or {}).get("duration")
        duur = float(duur) if duur is not None else None
        sporen = [{"index": s["index"], "soort": s.get("codec_type"), "codec": s.get("codec_name"),
                   "taal": (s.get("tags") or {}).get("language")} for s in gegevens.get("streams") or []]
    except (ValueError, KeyError, TypeError, AttributeError):
        return {"duur_s": None, "sporen": []}
    if duur is not None and not 0 < duur < 1e6:
        duur = None
    for spoor, s in zip(sporen, gegevens.get("streams") or [], strict=False):
        if s.get("codec_type") == "audio":
            spoor["kanalen"], spoor["indeling"] = s.get("channels"), s.get("channel_layout")
    try:
        start = float((gegevens.get("format") or {}).get("start_time") or 0.0)
    except (TypeError, ValueError):
        start = 0.0
    return {"duur_s": duur, "sporen": sporen, "start_s": start if math.isfinite(start) else 0.0}


_TIJD = re.compile(rb"time=(-?)(\d+):(\d+):(\d+(?:\.\d+)?)")
# Alleen het niveauveld zelf, direct na de bronvoorvoegsels (ffmpeg 8 zet er tot twee): "] [error] " in een titeltag of
# bestandsnaam (een [info]-regel van de inputdump) telt niet.
_FOUT = re.compile(rb"^(?:\[[^\]]*\] ){0,3}\[(?:error|fatal)\] ")
_FILTER = re.compile(rb"^\[(silencedetect@hard|silencedetect@zacht|astats@kanalen|ametadata@secp|blackdetect@zwart|freezedetect@stil)"
                     rb" @ 0x[0-9a-f]+\] \[info\] (.*)$")
_PAKKET = re.compile(rb"demuxer -> ist_index:\d+:\d+ type:(video|audio) pkt_pts:\S+ pkt_pts_time:(\S+) pkt_dts:\S+ pkt_dts_time:(\S+)")
_GETAL = re.compile(r"-?(?:\d+(?:\.\d+)?|inf)")


def _getal(tekst: str) -> float | None:
    m = _GETAL.search(tekst)
    if not m:
        return None
    waarde = float(m.group())
    return round(waarde, 3) if math.isfinite(waarde) else None  # -inf (digitale stilte) wordt null


def lees_brok(tekst: bytes, bron: str, van: float, tot: float) -> dict:
    """De ruwe feiten van één brok uit de logregels van `bouw_kwaliteit_volledig`."""
    feiten: dict = {"fouten": [], "fouten_totaal": 0, "stilte_hard": [], "stilte_zacht": [], "kanalen": [], "luid": [],
                    "zwart": [], "bevroren": []}
    grof, open_ = van, {"hard": None, "zacht": None, "stil": None}
    seconde: list = []
    for regel in tekst.splitlines():
        if (m := _TIJD.search(regel)) and b"[info]" in regel[:8]:
            teken, uur, minuut, sec = m.groups()
            grof = (-1 if teken else 1) * (int(uur) * 3600 + int(minuut) * 60 + float(sec))
            continue
        if _FOUT.search(regel):
            feiten["fouten_totaal"] += 1
            if len(feiten["fouten"]) < MAX_REGELS:
                tekstregel = regel.decode("utf-8", "replace").replace(bron, "<media>")[:MAX_REGEL]
                feiten["fouten"].append({"t_s": round(max(grof, van), 3), "regel": tekstregel})
            continue
        if not (m := _FILTER.match(regel)):
            continue
        naam, inhoud = m.group(1).decode(), m.group(2).decode("ascii", "replace")
        if naam.startswith("silencedetect"):
            soort = naam.split("@")[1]
            if inhoud.startswith("silence_start:"):
                open_[soort] = _getal(inhoud)
            elif inhoud.startswith("silence_end:") and len(feiten["stilte_" + soort]) < MAX_LIJST:
                feiten["stilte_" + soort].append([open_[soort] if open_[soort] is not None else van, _getal(inhoud)])
                open_[soort] = None
        elif naam == "astats@kanalen" and inhoud.startswith("Peak level dB:"):
            feiten["kanalen"].append(_getal(inhoud))
        elif naam == "ametadata@secp":
            if inhoud.startswith("frame:"):
                seconde = [_getal(inhoud.split("pts_time:")[-1])]
            elif "Peak_level=" in inhoud and seconde:
                seconde.append(_getal(inhoud.split("=")[1]))
            elif "RMS_level=" in inhoud and len(seconde) == 2:
                piek = seconde[1]
                if piek is not None and piek >= LUID_DB and len(feiten["luid"]) < MAX_LIJST:
                    feiten["luid"].append([*seconde, _getal(inhoud.split("=")[1])])
        elif naam == "blackdetect@zwart" and "black_start:" in inhoud and len(feiten["zwart"]) < MAX_LIJST:
            delen = dict(d.split(":", 1) for d in inhoud.split() if ":" in d)
            feiten["zwart"].append([_getal(delen.get("black_start", "")), _getal(delen.get("black_end", ""))])
        elif naam == "freezedetect@stil":
            if "freeze_start:" in inhoud:
                open_["stil"] = _getal(inhoud.split(":", 1)[1])
            elif "freeze_end:" in inhoud and len(feiten["bevroren"]) < MAX_LIJST:
                feiten["bevroren"].append([open_["stil"] if open_["stil"] is not None else van, _getal(inhoud.split(":", 1)[1])])
                open_["stil"] = None
    for soort in ("hard", "zacht"):
        if open_[soort] is not None and len(feiten["stilte_" + soort]) < MAX_LIJST:
            feiten["stilte_" + soort].append([open_[soort], round(tot, 3)])  # stilte tot het einde van het brok
    if open_["stil"] is not None and len(feiten["bevroren"]) < MAX_LIJST:
        feiten["bevroren"].append([open_["stil"], round(tot, 3)])
    return feiten


def lees_lokalisatie(tekst: bytes) -> dict | None:
    """De laatste pakkettijd per soort (video, audio) die de demuxer afgaf vóór de eerste foutregel; None zonder foutregel."""
    laatste: dict[str, float | None] = {"video_s": None, "audio_s": None}
    for regel in tekst.splitlines():
        if _FOUT.search(regel):
            return {**laatste, "regel_prefix": regel.split(b"]", 1)[0].decode("ascii", "replace")[:60] + "]"}
        if m := _PAKKET.search(regel):
            for tijd in (m.group(2), m.group(3)):
                waarde = _getal(tijd.decode("ascii", "replace")) if tijd != b"NOPTS" else None
                if waarde is not None:
                    laatste[m.group(1).decode() + "_s"] = waarde
                    break
    return None


_gereedschap_cache: dict[str, str] | None = None


def gereedschap() -> dict[str, str] | None:
    """De versies van ffmpeg en ffprobe voor het bewijs van een bevinding (één keer opgevraagd); None als ze niet te lezen zijn."""
    global _gereedschap_cache
    if _gereedschap_cache is None:
        try:
            _gereedschap_cache = {k: v for k, v in opdrachten.versies().items() if k in ("ffmpeg", "ffprobe")}
        except (OSError, ValueError, subprocess.SubprocessError):
            return None
    return _gereedschap_cache


def voer_uit(taken, verzoek: dict, draai=bestandspas.draai) -> dict:
    """De taak `kwaliteit`: ruwe feiten voor niveau 1 of 1,5. Gooit PasFout met een vaste code."""
    bron, niveau = verzoek["bron"], verzoek["niveau"]
    begin = time.monotonic()
    try:
        afdruk = bestandspas.vingerafdruk(bron)
        vinger = snelle_vingerafdruk(bron)
    except FileNotFoundError as fout:
        raise PasFout("not_found") from fout
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    gelezen = {"vingerafdruk": vinger["gelezen"]}

    def loop(opdracht: list[str]) -> tuple[dict, bytes, bytes]:
        meting, uit, fouten, _ = draai(taken, opdracht)
        if meting["exitcode"] == 127:
            raise PasFout("dependency_unavailable")
        gelezen[opdracht[0].rsplit("/", 1)[-1]] = gelezen.get(opdracht[0].rsplit("/", 1)[-1], 0) + meting["rchar"]
        return meting, uit, fouten

    meting, uit, fouten = loop(opdrachten.bouw_kwaliteit_probe(bron))
    feiten = lees_probe(uit) if meting["exitcode"] == 0 else {"duur_s": None, "sporen": []}
    probe = {"exitcode": meting["exitcode"], "regels": regels(fouten, bron), **feiten}
    staart = None
    vensters: list[dict] = []
    volledig = None
    duur = probe["duur_s"]
    if niveau == "2" and meting["exitcode"] == 0 and duur:
        van = float(verzoek.get("van_s", 0.0))
        tot = min(van + opdrachten.KWALITEIT_BROK_S, duur)  # van is relatief aan het begin (-ss), los van start_s
        soorten = {s["soort"] for s in probe["sporen"]}
        meting, _, fouten = loop(opdrachten.bouw_kwaliteit_volledig(bron, van, "video" in soorten, "audio" in soorten))
        volledig = {"van_s": van, "tot_s": round(tot, 3), "laatste": van + opdrachten.KWALITEIT_BROK_S >= duur,
                    "exitcode": meting["exitcode"], **lees_brok(fouten, bron, van, tot + probe["start_s"]), "lokalisatie": None}
        if volledig["fouten"]:
            # De decoder loopt vóór op de uitvoer (de stats-tijd is een ondergrens): zoek vooruit in vensters van 20 s.
            lok_van = max(van, volledig["fouten"][0]["t_s"] - 2.0)
            while lok_van < tot and volledig["lokalisatie"] is None:
                _, _, fouten = loop(opdrachten.bouw_kwaliteit_lokaliseer(bron, lok_van))
                volledig["lokalisatie"] = lees_lokalisatie(fouten)
                lok_van += opdrachten.KWALITEIT_LOK_S - 1.0
        if volledig["laatste"]:
            meting, uit, fouten = loop(opdrachten.bouw_kwaliteit_staart(bron, max(0.0, duur - STAART_S)))
            staart = {"exitcode": meting["exitcode"], "laatste_s": staart_tijden(uit), "regels": regels(fouten, bron)}
    elif meting["exitcode"] == 0 and duur:
        meting, uit, fouten = loop(opdrachten.bouw_kwaliteit_staart(bron, max(0.0, duur - STAART_S)))
        staart = {"exitcode": meting["exitcode"], "laatste_s": staart_tijden(uit), "regels": regels(fouten, bron)}
        if niveau == "1.5":
            for van in venster_starts(duur):
                meting, _, fouten = loop(opdrachten.bouw_kwaliteit_venster(bron, van))
                vensters.append({"van_s": van, "exitcode": meting["exitcode"], "regels": regels(fouten, bron)})
        elif niveau == "verify":
            van = float(verzoek.get("van_s", 0.0))
            meting, _, fouten = loop(opdrachten.bouw_kwaliteit_venster(bron, van, VERIFICATIE_VENSTER_S))
            vensters.append({"van_s": van, "duur_s": VERIFICATIE_VENSTER_S, "exitcode": meting["exitcode"], "regels": regels(fouten, bron)})
    try:
        na = bestandspas.vingerafdruk(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    if na != afdruk:
        raise PasFout("media_changed")  # het bestand veranderde tijdens de pas: geen uitspraak over een bestand dat er niet meer is
    gelezen["totaal"] = sum(gelezen.values())
    return {"sleutel": bestandspas.sleutel(bron), "versie": VERSIE, "niveau": niveau, "vingerafdruk": vinger, "probe": probe,
            "staart": staart, "vensters": vensters, **({"volledig": volledig} if niveau == "2" else {}), "gelezen_bytes": gelezen,
            "gereedschap": gereedschap(),
            "duur_s": round(time.monotonic() - begin, 3)}
