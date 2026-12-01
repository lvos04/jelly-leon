"""Kwaliteitspas voor F4 (S-G3-11, B03-051): niveau 1 (structuur) en niveau 1,5 (steekproef).

Niveau 1: snelle vingerafdruk (grootte plus sha256 van de eerste en laatste 4 MiB), `ffprobe` voor de container en de
sporen, en de staartcontrole (de laatste pakkettijden tegen de containerduur). Niveau 1,5 voegt het CPU-decoderen toe van
3 vensters van 10 s op 10, 50 en 90 procent. De werker beslist niets: hij levert ruwe feiten (exitcodes, foutregels met hun
bronvoorvoegsel, laatste pakkettijden) en de plugin (`Modules/Quality/Detectie`) maakt er bevindingen van. Het bestand wordt
alleen gelezen; er is geen cache en geen uitvoerbestand, en foutregels bevatten nooit het pad.
"""

import hashlib
import json
import os
import time

from . import bestandspas, opdrachten
from .bestandspas import PasFout

VERSIE = 1
NIVEAUS = frozenset({"1", "1.5"})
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
    return {"duur_s": duur, "sporen": sporen}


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
    duur = probe["duur_s"]
    if meting["exitcode"] == 0 and duur:
        meting, uit, fouten = loop(opdrachten.bouw_kwaliteit_staart(bron, max(0.0, duur - STAART_S)))
        staart = {"exitcode": meting["exitcode"], "laatste_s": staart_tijden(uit), "regels": regels(fouten, bron)}
        if niveau == "1.5":
            for van in venster_starts(duur):
                meting, _, fouten = loop(opdrachten.bouw_kwaliteit_venster(bron, van))
                vensters.append({"van_s": van, "exitcode": meting["exitcode"], "regels": regels(fouten, bron)})
    try:
        na = bestandspas.vingerafdruk(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    if na != afdruk:
        raise PasFout("media_changed")  # het bestand veranderde tijdens de pas: geen uitspraak over een bestand dat er niet meer is
    gelezen["totaal"] = sum(gelezen.values())
    return {"sleutel": bestandspas.sleutel(bron), "versie": VERSIE, "niveau": niveau, "vingerafdruk": vinger, "probe": probe,
            "staart": staart, "vensters": vensters, "gelezen_bytes": gelezen, "duur_s": round(time.monotonic() - begin, 3)}
