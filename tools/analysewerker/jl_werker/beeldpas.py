"""Beeldpas voor F6 (S-G2-44, BOUWPLAN B03 F6.3.3 stap 4 en F6.3.5; B03-073).

Gestapt, zodat alleen de staart en kleine vensters gedecodeerd worden:

- 4a: de staart vanaf `van_s` (de plugin rekent die uit: laatste min(15 %, 12 min), films 15 min) alleen met
  sleutelbeelden, 1 beeld per seconde, om kandidaat-aftitelingblokken te vinden;
- 4b: 2 beelden per seconde in elk kandidaatblok plus en min 15 s: luminantie, verzadiging, zwart, egaalheid en een
  64-bit dHash per beeld;
- 4c: scdet op volle fps alleen plus en min 3 s rond elke grens van een aftitelingblok.

Decode alleen op de CPU (BG-35). ffmpeg schrijft alleen naar stdout; de uitkomst staat in een weggooibare cache onder
`/cache/jelly-leon/beeldpas/` met dezelfde vingerafdruk als de bestandspas. De beeldklasse per beeld (A = aftitelingbeeld,
Z = zwart of lege kaart, I = overig) volgt de definitie uit F6.3.3 ("tekst op zwart of op een egale kaart met lage verzadiging"); de
grenzen zijn vóór de meting vastgelegd op de ontwikkelset en staan hieronder als constanten. Wat een blok betekent
(Outro, beschermde scène, twijfel) beslist de plugin.
"""

import re
import time
from pathlib import Path

from . import bestandspas, opdrachten
from .bestandspas import PasFout

CACHE = Path("/cache/jelly-leon/beeldpas")
VERSIE = 1
VENSTER_S = 15.0  # 4b: plus en min rond een kandidaat
GRENS_S = 3.0  # 4c: plus en min rond een bloksgrens
ZWARTGAT_S = 2.5  # zwart tussen twee aftitelingbeelden (paginawissel) hoort bij hetzelfde blok
MAX_VENSTERS = 16
# Beeldklassen (64x36, luminantie Y = 0,299 R + 0,587 G + 0,114 B):
ZWART_MAX = 48  # Z: geen enkel punt helderder dan dit
EGAAL_MIN = 0.92  # A: dit deel van de punten ligt binnen 16 van de mediaan (egale achtergrond) ...
TEKST_MIN, TEKST_MAX = 0.002, 0.15  # ... dit deel wijkt minstens 48 af (tekst) ...
VERZADIGING_MAX = 6.0  # ... en de gemiddelde verzadiging (max - min van RGB) is laag


def beeldmaten(px: bytes) -> tuple[str, dict]:
    """Klasse en maten van één rgb24-beeld van 64x36."""
    ys = [(299 * px[i] + 587 * px[i + 1] + 114 * px[i + 2]) // 1000 for i in range(0, len(px), 3)]
    verzadiging = sum(max(px[i:i + 3]) - min(px[i:i + 3]) for i in range(0, len(px), 3)) / len(ys)
    mediaan = sorted(ys)[len(ys) // 2]
    egaal = sum(abs(y - mediaan) <= 16 for y in ys) / len(ys)
    tekst = sum(abs(y - mediaan) >= 48 for y in ys) / len(ys)
    kaart = egaal >= EGAAL_MIN and verzadiging <= VERZADIGING_MAX
    if max(ys) < ZWART_MAX or (kaart and tekst < TEKST_MIN):
        klasse = "Z"  # zwart, of een lege egale kaart (ook een vervagende paginawissel)
    elif kaart and tekst <= TEKST_MAX:
        klasse = "A"
    else:
        klasse = "I"
    maten = {"y": round(sum(ys) / len(ys), 1), "verzadiging": round(verzadiging, 1), "egaal": round(egaal, 3),
             "tekst": round(tekst, 3), "dhash": dhash(ys)}
    return klasse, maten


def dhash(ys: list[int]) -> str:
    """64-bit dHash: 9x8 blokgemiddelden van het 64x36-grijsbeeld, links-rechtsvergelijking per rij."""
    b, h = opdrachten.BEELD_B, opdrachten.BEELD_H
    raster = [[0.0] * 9 for _ in range(8)]
    for rij in range(8):
        for kol in range(9):
            punten = [ys[y * b + x] for y in range(rij * h // 8, (rij + 1) * h // 8) for x in range(kol * b // 9, (kol + 1) * b // 9)]
            raster[rij][kol] = sum(punten) / len(punten)
    bits = 0
    for rij in raster:
        for kol in range(8):
            bits = (bits << 1) | int(rij[kol] > rij[kol + 1])
    return f"{bits:016x}"


def beelden(data: bytes, van: float, fps: int) -> list[tuple[float, str, dict]]:
    grootte = opdrachten.BEELD_B * opdrachten.BEELD_H * 3
    return [(round(van + i / fps, 3), *beeldmaten(data[i * grootte:(i + 1) * grootte])) for i in range(len(data) // grootte)]


def samenvoegen(vakken: list[list[float]]) -> list[list[float]]:
    uit: list[list[float]] = []
    for a, b in sorted(vakken):
        if uit and a <= uit[-1][1]:
            uit[-1][1] = max(uit[-1][1], b)
        else:
            uit.append([a, b])
    return uit


def blokken(reeks: list[tuple[float, str]]) -> list[tuple[float, float]]:
    """Aaneengesloten A-beelden; zwart tot ZWARTGAT_S tussen twee A-beelden telt mee, elk ander beeld breekt het blok."""
    uit: list[list[float]] = []
    laatste = None  # de laatste klasse die geen zwart is
    for t, k in reeks:
        if k == "A":
            if uit and laatste == "A" and t - uit[-1][1] <= ZWARTGAT_S:
                uit[-1][1] = t
            else:
                uit.append([t, t])
        if k != "Z":
            laatste = k
    return [(a, b) for a, b in uit]


def kandidaatvensters(sleutelbeelden: list[tuple[float, str]], van: float) -> list[list[float]]:
    vakken = [[max(van, t - VENSTER_S), t + VENSTER_S] for t, k in sleutelbeelden if k == "A"]
    return samenvoegen(vakken)[:MAX_VENSTERS]


def grensvensters(reeks: list[tuple[float, str]], van: float) -> list[list[float]]:
    vakken = []
    for a, b in blokken(reeks):
        vakken += [[max(van, a - GRENS_S), a + GRENS_S], [max(van, b - GRENS_S), b + GRENS_S]]
    return samenvoegen(vakken)[:2 * MAX_VENSTERS]


def scenewissels(tekst: str) -> list[list[float]]:
    """De beelden met een scdet-score van minstens 10 uit de metadata-uitvoer: [tijd_s, score]."""
    uit, tijd = [], None
    for regel in tekst.splitlines():
        if match := re.match(r"frame:\d+\s+pts:-?\d+\s+pts_time:(-?[\d.]+)", regel):
            tijd = float(match[1])
        elif (match := re.fullmatch(r"lavfi\.scd\.score=([\d.]+)", regel.strip())) and tijd is not None:
            if float(match[1]) >= 10:
                uit.append([round(tijd, 3), round(float(match[1]), 3)])
    return uit


def _draai(taken, opdracht: list[str]) -> tuple[bytes, int]:
    meting, uit, _, _ = bestandspas.draai(taken, opdracht)
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    if meting["exitcode"] != 0:
        raise PasFout("media_decode_failed", "decodeerfout")
    return uit, meting["rchar"]


def bereken(taken, bron: str, van: float) -> tuple[dict, dict]:
    gelezen = {"staart": 0, "vensters": 0, "grenzen": 0}
    uit, gelezen["staart"] = _draai(taken, opdrachten.bouw_beeld(bron, van, None, 1, True))
    staart = beelden(uit, van, 1)
    if not staart:
        raise PasFout("media_decode_failed", "geen_beeld_gedecodeerd")
    vensters = kandidaatvensters([(t, k) for t, k, _ in staart], van)
    fijn: list[tuple[float, str, dict]] = []
    for a, b in vensters:
        uit, n = _draai(taken, opdrachten.bouw_beeld(bron, a, b - a, 2, False))
        gelezen["vensters"] += n
        fijn += beelden(uit, a, 2)
    grenzen = grensvensters([(t, k) for t, k, _ in fijn], van)
    wissels: list[list[float]] = []
    for a, b in grenzen:
        uit, n = _draai(taken, opdrachten.bouw_scenewissels(bron, a, b - a))
        gelezen["grenzen"] += n
        wissels += scenewissels(uit.decode("ascii", "replace"))
    kenmerken = {"van_s": van, "decode": "cpu", "sleutelbeelden": [[t, k] for t, k, _ in staart], "vensters": vensters,
                 "beelden": [[t, k, m["y"], m["verzadiging"], m["egaal"], m["tekst"], m["dhash"]] for t, k, m in fijn],
                 "grenzen": grenzen, "scenewissels": [list(w) for w in sorted({tuple(w) for w in wissels})]}
    return kenmerken, gelezen


def voer_uit(taken, verzoek: dict, map_: Path | None = None) -> dict:
    """De taak `beeldpas`: uit de cache (0 bytes media) of de drie stappen. Gooit PasFout met een vaste code."""
    map_ = map_ or CACHE
    bron, van = verzoek["bron"], float(verzoek["van_s"])
    bestandspas.controleer_cachemap(map_)
    begin = time.monotonic()
    try:
        afdruk = bestandspas.vingerafdruk(bron)
    except FileNotFoundError as fout:
        raise PasFout("not_found") from fout
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    naam = bestandspas.sleutel(bron)
    bestaand = bestandspas.lees_cache(bron, map_, VERSIE)
    if bestaand is not None and bestaand["kenmerken"].get("van_s") == van:
        return {"sleutel": naam, "uit_cache": True, "bestandsgrootte": afdruk["grootte"], "gelezen_bytes": {"totaal": 0},
                "duur_s": round(time.monotonic() - begin, 3)}
    try:
        kop, kop_gelezen = bestandspas.kop_hash(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    kenmerken, gelezen = bereken(taken, bron, van)
    try:
        na = bestandspas.vingerafdruk(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    if na != afdruk:
        raise PasFout("media_changed")
    bestandspas.schrijf_cache(map_, {"versie": VERSIE, "sleutel": naam, **afdruk, "kop_hash": kop, "kop_bytes": kop_gelezen,
                                     "kenmerken": kenmerken})
    gelezen["kop"] = kop_gelezen
    gelezen["totaal"] = sum(gelezen.values())
    return {"sleutel": naam, "uit_cache": False, "bestandsgrootte": afdruk["grootte"], "gelezen_bytes": gelezen,
            "duur_s": round(time.monotonic() - begin, 3)}
