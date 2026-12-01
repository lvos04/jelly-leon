"""python -m b03h qc-recall {feiten|tel} — recall van de kwaliteitscontrole op T-QC, N-QC en N-QC-rommelig (S-G3-12).

`feiten` draait de echte werker (jl_werker uit deze repo, alleen-lezen gekoppeld) in het jelly-leon-image zonder netwerk op elk
relevant bestand: niveau 1,5 en alle brokken van niveau 2. De beslisregels van de plugin (Detectie) maken daarna in de
xUnit-test `KwaliteitRecallTests` de oordelen (JL_QC_FEITEN, JL_QC_OORDELEN). `tel` telt recall per klasse met de
Wilson-95-ondergrens en de negatieven (0 hoog/middel op N-QC en N-QC-rommelig).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import subprocess
from pathlib import Path
from typing import Any

from ..statistiek import gate_label, wilson

WERKER = Path(__file__).resolve().parents[3] / "analysewerker"
BINNEN = Path(__file__).resolve().with_name("binnen.py")
KLASSEN_QC = {"decode_error", "decode_error_audio", "truncated", "container_error", "no_audio_track", "silent_track", "channel_silent",
              "audio_shorter_than_video", "audio_dropout", "audio_clipping"}
N_MIN = {"hoog": 30, "audio": 20}
DREMPEL = {"hoog": 0.80, "audio": 0.70}
AUDIO = {"silent_track", "channel_silent", "audio_shorter_than_video", "audio_dropout", "audio_clipping", "no_audio_track"}


def lijst(set_: Path) -> list[dict[str, Any]]:
    """De te controleren bestanden: T-QC (relevante klassen), N-QC-rommelig en de schone N-QC-bestanden uit het corpus."""
    gw = json.loads((set_ / "grondwaarheid.json").read_text(encoding="utf-8"))
    uit = [{"id": v["bestand"], "pad": "/media/set/" + v["bestand"]} for v in gw["varianten"]
           if v["set"] == "N-QC-rommelig" or v["klasse"] in KLASSEN_QC]
    schoon = gw["n_qc_schoon_uit_corpus"]
    uit += [{"id": "N-QC/" + p, "pad": "/media/corpus/afgeleid/" + p} for p in schoon["afgeleid"]]
    uit += [{"id": "N-QC/" + p, "pad": "/media/corpus/bron/" + p} for p in schoon["echte_films"]]
    return uit


def sha_set(set_: Path) -> str:
    """sha256 over SHA256SUMS na een foutloze `sha256sum -c` (negatief (d): het corpus is na de run gelijk)."""
    uit = subprocess.run(["sha256sum", "--quiet", "-c", "SHA256SUMS"], cwd=set_, capture_output=True, text=True, check=False)
    if uit.returncode != 0:
        return "AFWIJKEND: " + (uit.stdout + uit.stderr)[-300:]
    return hashlib.sha256((set_ / "SHA256SUMS").read_bytes()).hexdigest()


def feiten(set_: Path, corpus: Path, uit: Path, image: str, naam: str, cpus: str) -> int:
    uit.mkdir(parents=True, exist_ok=True)
    (uit / "lijst.json").write_text(json.dumps(lijst(set_)), encoding="utf-8")
    voor = sha_set(set_)
    opdracht = ["docker", "run", "--rm", "--name", naam, "--network", "none", "--read-only", "--tmpfs", "/tmp",  # noqa: S108 - tmpfs in de container
                "--cpus", cpus, "--memory", "3g", "--user", f"{os.getuid()}:{os.getgid()}", "--entrypoint", "/opt/jelly-leon/python/bin/python3",
                "-e", "PYTHONPATH=/opt/jlw", "-v", f"{WERKER}:/opt/jlw:ro", "-v", f"{BINNEN}:/opt/binnen.py:ro",
                "-v", f"{set_}:/media/set:ro", "-v", f"{corpus}:/media/corpus:ro", "-v", f"{uit}:/uit", image,
                "-B", "/opt/binnen.py", "/uit/lijst.json", "/uit/feiten"]
    (uit / "feiten").mkdir(exist_ok=True)
    code = subprocess.run(opdracht, check=False).returncode
    na = sha_set(set_)
    (uit / "meta.json").write_text(json.dumps({"image": image, "set": set_.name, "sha_voor": voor, "sha_na": na, "gelijk": voor == na,
                                               "exitcode": code}, indent=1), encoding="utf-8")
    return code if voor == na else 3


def _klassen(v: dict[str, Any]) -> tuple[str, str] | None:
    """(klasse in het rapport, gatesoort) van een T-QC-variant, of None als hij niet telt."""
    if v["klasse"] == "decode_error":
        return (f"decode_error/{v['codecklasse']}", "hoog") if v.get("effectief") else None
    if v["klasse"] == "decode_error_audio":
        return (f"decode_error_audio/{v['audiocodec']}", "hoog") if v.get("effectief") else None
    if v["klasse"] in ("truncated", "container_error"):
        return v["klasse"], "hoog"
    return v["klasse"], "audio"


def raak(klasse: str, bevindingen: list[dict[str, Any]], v: dict[str, Any]) -> tuple[bool, bool | None]:
    """(gevonden, binnen 1 s) van één variant; binnen 1 s alleen voor decode_error (pakkettijd van de beschadiging)."""
    if klasse in ("decode_error", "decode_error_audio"):
        # Overschreven bytes raken in MKV ook blok- en lacingkoppen: dan meldt de demuxer de schade (container_error) op dezelfde
        # plek. Dat is ook "gevonden, hoog, met tijdcode"; tel() rapporteert apart hoeveel treffers zo binnenkwamen.
        treffers = [b for b in bevindingen if b["type"] in ("decode_error", "container_error") and b["ernst"] == "hoog"]
        tijd = v.get("pakkettijd_s")
        binnen = any(abs(r[0] - tijd) <= 1.0 for b in treffers for r in b["bereiken"][:1]) if treffers and tijd is not None else None
        return bool(treffers), binnen
    if klasse in ("truncated", "container_error"):
        return any(b["type"] in ("truncated", "container_error") and b["ernst"] == "hoog" for b in bevindingen), None
    ernst = "hoog" if klasse in ("no_audio_track", "silent_track") else "middel"  # ernstmodel B03 F4.3 (audio_shorter = middel)
    gevonden = any(b["type"] == klasse and b["ernst"] in ("hoog", ernst) for b in bevindingen)
    if klasse in ("audio_dropout", "audio_clipping") and gevonden and "van_s" in v:
        bereiken = [r for b in bevindingen if b["type"] == klasse for r in b["bereiken"]]
        return gevonden, any(r[0] <= v["tot_s"] + 1.0 and r[1] >= v["van_s"] - 1.0 for r in bereiken)
    return gevonden, None


def raak_strikt(bevindingen: list[dict[str, Any]]) -> bool:
    return any(b["type"] == "decode_error" and b["ernst"] == "hoog" for b in bevindingen)


def tel(set_: Path, oordelen: dict[str, Any], niveau: str) -> dict[str, Any]:
    gw = json.loads((set_ / "grondwaarheid.json").read_text(encoding="utf-8"))
    per: dict[str, dict[str, Any]] = {}
    for v in gw["varianten"]:
        if v["set"] != "T-QC" or v["klasse"] not in KLASSEN_QC or (soort := _klassen(v)) is None:
            continue
        naam, gate = soort
        o = oordelen.get(v["bestand"], {}).get(niveau)
        r = per.setdefault(naam, {"gate": gate, "n": 0, "k": 0, "binnen_n": 0, "binnen_k": 0, "zonder_oordeel": 0, "gemist": []})
        r["n"] += 1
        if o is None:
            r["zonder_oordeel"] += 1
            r["gemist"].append(v["bestand"])
            continue
        # De grondwaarheid geeft containertijden (pts); de bevindingen tellen vanaf het begin van het bestand (TS begint rond 1,4 s).
        start = oordelen[v["bestand"]].get("start_s") or 0.0
        verschoven = {**v, **{k: v[k] - start for k in ("pakkettijd_s", "van_s", "tot_s") if k in v}}
        gevonden, binnen = raak(v["klasse"], o, verschoven)
        r["k"] += gevonden
        if gevonden and v["klasse"] in ("decode_error", "decode_error_audio") and not raak_strikt(o):
            r["via_container_error"] = r.get("via_container_error", 0) + 1
        if not gevonden and len(r["gemist"]) < 10:
            r["gemist"].append(v["bestand"])
        if binnen is not None:
            r["binnen_n"] += 1
            r["binnen_k"] += binnen
    for r in per.values():
        n_min, drempel = N_MIN[r["gate"]], DREMPEL[r["gate"]]
        iv = wilson(r["k"], r["n"])
        r.update(recall=round(r["k"] / r["n"], 4), wilson_onder=round(iv.onder, 4), drempel=drempel, n_min=n_min,
                 label=gate_label(r["n"], n_min),
                 oordeel=("gehaald" if iv.onder >= drempel else "niet gehaald") if r["n"] >= n_min else "smoke-gate")
        if r["binnen_n"]:
            r["binnen_1s"] = round(r["binnen_k"] / r["binnen_n"], 4)
            r["binnen_1s_wilson_onder"] = round(wilson(r["binnen_k"], r["binnen_n"]).onder, 4)
    negatief: dict[str, Any] = {}
    ids = [v["bestand"] for v in gw["varianten"] if v["set"] == "N-QC-rommelig"]
    schoon = gw["n_qc_schoon_uit_corpus"]
    ids_schoon = ["N-QC/" + p for p in schoon["afgeleid"] + schoon["echte_films"]]
    for set_naam, lijst_ in (("N-QC", ids_schoon), ("N-QC-rommelig", ids)):
        fout = {i: [b["type"] + "/" + b["ernst"] for b in oordelen.get(i, {}).get(niveau) or [] if b["ernst"] in ("hoog", "middel")]
                for i in lijst_}
        negatief[set_naam] = {"n": len(lijst_), "zonder_oordeel": sum(1 for i in lijst_ if oordelen.get(i, {}).get(niveau) is None),
                              "met_hoog_of_middel": {i: f for i, f in fout.items() if f}}
    return {"niveau": niveau, "klassen": dict(sorted(per.items())), "negatief": negatief}


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(prog="b03h qc-recall")
    sub = p.add_subparsers(dest="cmd", required=True)
    pf = sub.add_parser("feiten")
    pf.add_argument("--set", type=Path, required=True)
    pf.add_argument("--corpus", type=Path, required=True)
    pf.add_argument("--uit", type=Path, required=True)
    pf.add_argument("--image", required=True)
    pf.add_argument("--naam", default="jl-qc-recall")
    pf.add_argument("--cpus", default="4")
    pt = sub.add_parser("tel")
    pt.add_argument("--set", type=Path, required=True)
    pt.add_argument("--oordelen", type=Path, required=True)
    pt.add_argument("--uit", type=Path, required=True)
    a = p.parse_args(argv)
    if a.cmd == "feiten":
        return feiten(a.set.resolve(), a.corpus.resolve(), a.uit.resolve(), a.image, a.naam, a.cpus)
    oordelen = json.loads(a.oordelen.read_text(encoding="utf-8"))
    rapport = {"set": a.set.name, "niveau_1_5": tel(a.set, oordelen, "1.5"), "niveau_2": tel(a.set, oordelen, "2")}
    a.uit.write_text(json.dumps(rapport, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(json.dumps({k: {n: (r["n"], r["k"], r["wilson_onder"], r["oordeel"]) for n, r in v["klassen"].items()} | {
        "negatief": {s: len(x["met_hoog_of_middel"]) for s, x in v["negatief"].items()}} for k, v in rapport.items() if k != "set"}, indent=1))
    return 0
