"""B03-039 / JLT-19: stub-bibliotheek op schaal (D-SYN-recept, F2.9.6) voor de prestatiemeting van F2.

10 000 films met NFO-metadata uit dezelfde pools als ``corpus/r_f2_dsyn.py`` (genres, tags, regisseur, acteurs, keur)
en 10 gebruikers met elk 200 bekeken titels. Alle films zijn harde links naar één stubbestand: de bibliotheek kost op
schijf één video plus de NFO's. Alles synthetisch en deterministisch (vaste seed); geen beperkte licentie.
"""

from __future__ import annotations

import os
import random
from datetime import UTC, datetime, timedelta
from pathlib import Path

from .corpus.r_f2_dsyn import ACHTERNAMEN, GENRES, KEUREN, TAGS, VOORNAMEN, _nfo

ITEMS = 10_000
GEBRUIKERS = 10
INTERACTIES = 200
SEED = 20261130
T0 = datetime(2026, 5, 1, tzinfo=UTC)


def catalogus(items: int = ITEMS, seed: int = SEED) -> list[dict]:
    """Films met unieke ID en titel; dezelfde seed geeft dezelfde catalogus."""
    rng = random.Random(seed)
    personen = [f"{v} {a}" for v in VOORNAMEN for a in ACHTERNAMEN]
    uit = []
    for i in range(items):
        genres = set(rng.sample(GENRES, k=rng.choice([1, 2, 2, 3])))
        uit.append({"id": f"schaal-{i:05d}", "type": "Movie", "titel": f"Schaalfilm {i:05d}",
                    "jaar": rng.randint(1985, 2025), "genres": sorted(genres), "tags": sorted(rng.sample(TAGS, k=2)),
                    "regisseur": rng.choice(personen[:25]), "acteurs": rng.sample(personen, k=3),
                    "keur": rng.choice(KEUREN),
                    "toegevoegd": (T0 - timedelta(days=rng.randint(0, 400))).strftime("%Y-%m-%dT%H:%M:%SZ")})
    return uit


def interacties(cat: list[dict], gebruikers: int = GEBRUIKERS, per_gebruiker: int = INTERACTIES,
                seed: int = SEED) -> dict[str, list[dict]]:
    """Per gebruiker ``per_gebruiker`` verschillende titels met oplopende kijkmomenten (voor ``datePlayed``)."""
    if per_gebruiker > len(cat):
        raise ValueError("meer interacties dan titels")
    rng = random.Random(seed + 1)
    uit = {}
    for g in range(gebruikers):
        moment = T0
        rijen = []
        for item in rng.sample(cat, k=per_gebruiker):
            moment += timedelta(hours=rng.randint(1, 48))
            rijen.append({"item": item["id"], "datePlayed": moment.strftime("%Y-%m-%dT%H:%M:%SZ")})
        uit[f"schaalkijker{g:02d}"] = rijen
    return uit


def schrijf(doel: Path, stub: Path, cat: list[dict]) -> int:
    """Schrijft ``Films/<titel>/<titel>.mkv`` (harde link naar ``stub``) met een NFO; geeft het aantal films."""
    for item in cat:
        map_ = doel / "Films" / item["titel"]
        map_.mkdir(parents=True, exist_ok=True)
        video = map_ / (item["titel"] + ".mkv")
        if not video.exists():
            os.link(stub, video)
        (map_ / (item["titel"] + ".nfo")).write_text(_nfo("movie", item), encoding="utf-8")
    return len(cat)
