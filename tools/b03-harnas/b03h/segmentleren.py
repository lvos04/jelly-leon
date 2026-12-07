"""JLT-54 (S-G4-40): holdout-meting van het leren op de bevroren F6-set. Alleen de lokale proefcontainer met synthetische testdata.

Vooraf vastgelegd (README, kop "Leren"): een variant is (familie, seizoen) met minstens 4 afleveringen; een film is geen
variant. De laagste aflevering met intro is de referentie. Per variant zet de editor één intro op de labelgrenzen (adjust van
de best passende kandidaat, anders add) met scope=variant in de standaardstand van AutoPropagateConfirmed (propose). De
overige afleveringen vormen de holdout. Grensfout vóór: de best passende intro-kandidaat (grootste IoU, overlap > 0); geen
kandidaat = de labelduur per grens. Grensfout na: de best passende doorgegeven grens (bron propagated), anders dezelfde
regel als vóór. Begin- en eindfouten samen geven de p95. Een holdout-aflevering zonder intro telt niet mee voor de
grensfout; elke intro die daar toch binnenkomt, telt als onterecht doorgegeven (eis: 0). Poort: alleen als p95 vóór
> 1 s moet hij minstens 50 % dalen; anders "niet van toepassing". Elke doorgegeven grens die een beschermde scène raakt,
telt als post-credit-schending (eis: 0). In propose verandert de gepubliceerde set van de holdout niet.
"""

from __future__ import annotations

import json
import uuid
from collections import defaultdict
from pathlib import Path

from .jfapi import HttpFout, Jellyfin
from .segmentmeting import BESCHERMD, TICKS, Vak, waarheid
from .statistiek import kwantiel

MIN_VARIANTEN = 5
MIN_AFLEVERINGEN = 4
DALING = 0.5
NVT_GRENS_S = 1.0


def varianten(items: list[dict]) -> dict[str, list[dict]]:
    groepen: dict[str, list[dict]] = defaultdict(list)
    for item in (i for i in items if i.get("seizoen") is not None):  # een film is geen variant
        groepen[f"{item['familie']}-S{item['seizoen']:02d}"].append(item)
    uit = {k: sorted(v, key=lambda i: i["aflevering"]) for k, v in sorted(groepen.items()) if len(v) >= MIN_AFLEVERINGEN}
    if len(uit) < MIN_VARIANTEN:
        raise ValueError(f"te weinig varianten: {len(uit)} van minstens {MIN_VARIANTEN} met ≥ {MIN_AFLEVERINGEN} afleveringen")
    return uit


def intro(item: dict) -> Vak | None:
    labels = [g for g in waarheid(item) if g.soort == "intro"]
    if len(labels) > 1:
        raise ValueError("verwacht hooguit één intro per aflevering")
    return labels[0] if labels else None


def beste(label: Vak, vakken: list[Vak]) -> Vak | None:
    def iou(p: Vak) -> float:
        o = p.overlap(label)
        return o / (p.eind - p.start + label.eind - label.start - o)
    kandidaten = [p for p in vakken if p.soort == label.soort and p.overlap(label) > 0]
    return max(kandidaten, key=lambda p: (iou(p), -p.start)) if kandidaten else None


def grensfouten(label: Vak, vakken: list[Vak]) -> tuple[int, int]:
    p = beste(label, vakken)
    if p is None:
        return label.eind - label.start, label.eind - label.start
    return abs(p.start - label.start), abs(p.eind - label.eind)


def schendingen(item: dict, vakken: list[Vak]) -> int:
    beschermd = [g for g in waarheid(item) if g.soort in BESCHERMD]
    return sum(1 for p in vakken for g in beschermd if p.soort != "preview" and p.overlap(g) > 0)


def poort(voor: list[int], na: list[int], schend: int, onterecht: int = 0) -> dict:
    if not voor or len(voor) != len(na):
        raise ValueError("lege of ongepaarde holdout: geen score")
    p_voor, p_na = kwantiel(voor, 0.95) / TICKS, kwantiel(na, 0.95) / TICKS
    if p_voor <= NVT_GRENS_S:
        oordeel, daling = "niet van toepassing", None
    else:
        daling = 1 - p_na / p_voor
        oordeel = "voldoet" if daling >= DALING and schend == 0 else "niet gehaald"
    if schend or onterecht:
        oordeel = "niet gehaald"
    return {"p95_voor_s": p_voor, "p95_na_s": p_na, "daling": daling, "drempel_daling": DALING,
            "postcredit_schendingen": schend, "onterecht_doorgegeven": onterecht, "oordeel": oordeel}


def kandidaatset(jf: Jellyfin, item_id: str) -> tuple[dict, str]:
    status, ruw, kop = jf.a.ruw("GET", f"/media/v1/segments/{item_id}", {"view": "candidate"})
    if status != 200:
        raise HttpFout(status, f"kandidaatset → HTTP {status}")
    r = json.loads(ruw)
    if r["analysis_state"] != "ok":
        raise ValueError("analyse van een testitem is niet afgerond")
    etag = next(v for k, v in kop.items() if k.lower() == "etag")
    return r, etag


def vakken(r: dict, alleen_doorgegeven: bool = False, zonder_doorgegeven: bool = False) -> list[Vak]:
    uit = []
    for s in r["segments"]:
        doorgegeven = s["source"] == "propagated"
        if s["status"] == "suppressed" or (alleen_doorgegeven and not doorgegeven) or (zonder_doorgegeven and doorgegeven):
            continue
        uit.append(Vak("outro" if s["type"] == "credits" else s["type"], s["start_ticks"], s["end_ticks"]))
    return sorted(uit)


def gepubliceerd(jf: Jellyfin, item_id: str) -> list[tuple]:
    return sorted((s["Type"], s["StartTicks"], s["EndTicks"]) for s in jf.a.doe("GET", f"/MediaSegments/{item_id}")["Items"])


def corrigeer(jf: Jellyfin, item_id: str, label: Vak) -> dict:
    r, etag = kandidaatset(jf, item_id)
    p = beste(label, vakken(r))
    grens = {"start_s": label.start / TICKS, "end_s": label.eind / TICKS, "scope": "variant"}
    bron = next((s for s in r["segments"] if p and s["type"] == "intro" and (s["start_ticks"], s["end_ticks"]) == (p.start, p.eind)), None)
    body = {"op": "adjust", "segment_id": bron["id"], **grens} if bron else {"op": "add", "type": "intro", **grens}
    return jf.a.doe("POST", f"/media/v1/segments/{item_id}/corrections", body=body,
                    headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})


def meet(jf: Jellyfin, items: list[dict]) -> dict:
    ids = {Path(i["Path"]).relative_to("/media/f6").as_posix(): i["Id"] for i in jf.items()}
    groepen = varianten(items)
    voor, na, per_variant, schend = [], [], {}, 0
    onterecht = 0
    # De referentie is de laagste aflevering mét intro; een holdout-aflevering zonder intro heeft geen grens om te meten,
    # maar elke intro die daar toch binnenkomt, telt als onterecht doorgegeven.
    delen = {}
    for naam, groep in groepen.items():
        ref = next(i for i in groep if intro(i))
        delen[naam] = (ref, [i for i in groep if i is not ref])
    publiek_voor = {i["bestand"]: gepubliceerd(jf, ids[i["bestand"]]) for _, rest in delen.values() for i in rest}
    fouten_voor = {i["bestand"]: grensfouten(intro(i), vakken(kandidaatset(jf, ids[i["bestand"]])[0]))
                   for _, rest in delen.values() for i in rest if intro(i)}
    for naam, (ref, rest) in delen.items():
        antwoord = corrigeer(jf, ids[ref["bestand"]], intro(ref))
        v_variant, n_variant = [], []
        for item in rest:
            r, _ = kandidaatset(jf, ids[item["bestand"]])
            doorgegeven = vakken(r, alleen_doorgegeven=True)
            schend += schendingen(item, doorgegeven)
            label = intro(item)
            if label is None:
                onterecht += sum(1 for p in doorgegeven if p.soort == "intro")
                continue
            fout_na = grensfouten(label, doorgegeven) if beste(label, doorgegeven) else grensfouten(label, vakken(r, zonder_doorgegeven=True))
            v_variant.extend(fouten_voor[item["bestand"]])
            n_variant.extend(fout_na)
        voor.extend(v_variant)
        na.extend(n_variant)
        per_variant[naam] = {"referentie": ref["bestand"], "holdout": len(rest), "propagation": antwoord["propagation"],
                             "p95_voor_s": kwantiel(v_variant, 0.95) / TICKS, "p95_na_s": kwantiel(n_variant, 0.95) / TICKS}
    publiek_na = {pad: gepubliceerd(jf, ids[pad]) for pad in publiek_voor}
    return {"varianten": len(groepen), "holdout_afleveringen": len(fouten_voor), "grenzen": len(voor),
            "holdout_zonder_intro": sum(len(rest) for _, rest in delen.values()) - len(fouten_voor), "onterecht_doorgegeven": onterecht,
            "per_variant": per_variant, "poort": poort(voor, na, schend, onterecht),
            "gepubliceerd_ongewijzigd": publiek_voor == publiek_na}
