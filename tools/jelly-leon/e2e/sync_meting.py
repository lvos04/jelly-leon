"""B03-042 / JLT-22 syncmeting: restfout van subtitle.sync op de bevroren testset, plus de negatieve proeven.

De werker (jl_werker uit --image, met de ffmpeg, webrtcvad en ffsubsync van die image) draait in een wegwerpcontainer
zonder netwerk als 568, met het corpus en de testset alleen-lezen onder /media en een tmpfs als /cache. Per geval vraagt
hij de taak `subtitle.sync` (zelfde berichtafhandeling als de socket).

Testset (bouwplan F3.1.5; alleen lokaal, nooit in de repo of de image):
- Pioneer One E01 (mp4) met de REDUX-ondertitel: origineel, +2500 ms en -1200 ms; waarheid = de REDUX-tijden.
- Sintel (mkv) met de ingebedde Nederlandse ondertitel (dut), uitgepakt met de ffmpeg van de image: origineel, +2500 ms
  en -1200 ms; waarheid = de ingebedde tijden.
De testset wordt één keer gemaakt en daarna bevroren: het sha256-manifest staat in het rapport; bestaat de map al, dan moet
elk bestand gelijk zijn aan het manifest (anders stopt de meting).

Restfout per cue = |begin in de kopie - begin in de waarheid|, over alle gepubliceerde kopieën samen: n (gevallen, cues),
mediaan en p95. Eis: mediaan <= 100 ms en p95 <= 250 ms. Een geval zonder kopie telt als niet gepubliceerd en staat apart.
Negatief: (a) REFIX en VODO.C bij E01 geven andere_versie of niet_te_synchroniseren, zonder kopie; (b) een fragment van
4 cues geeft niet_te_synchroniseren; (c) het M&E-spoor (zxx) van de multi-audio-ToS wordt geweigerd vóór de start (geen
ffmpeg-lezing); (e) een knip van +700 ms vanaf 10 min in de REDUX-ondertitel van E01 geeft te_beoordelen of
andere_versie, zonder kopie (het knipbestand wordt elke run opnieuw afgeleid van de bevroren testset, in <testset>-knip, zodat het
manifest ongemoeid blijft); (d) sha256 van de gebruikte corpusbestanden voor en na gelijk en geen nieuw bestand onder het corpus.

Lokaal:
    .lokaal/stackslot nice -n 10 python3 tools/jelly-leon/e2e/sync_meting.py --image IMAGE \\
        --corpus .lokaal/media-corpus --testset <ketenmap>/testset --rapport <rapport.json>
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import statistics
import subprocess
import sys
from pathlib import Path
from typing import Any

PYTHON = "/opt/jelly-leon/python/bin/python3"
FFMPEG = "/usr/lib/jellyfin-ffmpeg/ffmpeg"
MEDIAAN_MS, P95_MS = 100, 250

PIONEER = "bron/pioneer-one/Pioneer.One.S01E01.720p.x264-VODO.mp4"
PIONEER_SUBS = "bron/pioneer-one/subs/S01E01.en."
REDUX = PIONEER_SUBS + "Pioneer_One_-_01x01_-_Episode_1.REDUX.English.updated.Addic7ed.com.srt"
SINTEL = "bron/blender/sintel/Sintel.2010.1080p.mkv"
MULTI = "afgeleid/formaten/tos-multiaudio-5.1-me-subs.mkv"
TOS_NL = "bron/blender/tos/subs/TOS-nl.srt"
VERSCHUIVINGEN = {"": 0, "+2500": 2500, "-1200": -1200}
KNIP_VAN_MS, KNIP_MS = 600_000, 700

# (naam, bron onder /media/corpus, ondertitel onder /media, extra velden, waarheid onder /media/testset of None)
POSITIEF = [
    *[(f"pioneer{s}", PIONEER, f"testset/pioneer/E01.redux{s}.srt", {}, "pioneer/E01.redux.srt") for s in VERSCHUIVINGEN],
    *[(f"sintel{s}", SINTEL, f"testset/sintel/dut{s}.srt", {}, "sintel/dut.srt") for s in VERSCHUIVINGEN],
]
NEGATIEF = [
    ("a_refix", PIONEER, "corpus/" + PIONEER_SUBS + "REFIX-VODO.English.updated.Addic7ed.com.srt", {}, None),
    ("a_vodo_c", PIONEER, "corpus/" + PIONEER_SUBS + "VODO.English.C.updated.Addic7ed.com.srt", {}, None),
    ("b_vier_cues", PIONEER, "testset/pioneer/E01.vier-cues.srt", {}, None),
    ("c_me_zxx", MULTI, "corpus/" + TOS_NL, {"audiospoor": 2}, None),
    ("e_knip", PIONEER, f"knip/E01.redux.knip{KNIP_MS}.srt", {}, None),
]

# Draait in de container als 568 met de python van de image.
BINNEN = r'''
import json, os, sys
from pathlib import Path
from jl_werker import bestandspas, bewaking, ondertitel, ondertitelsync

os.makedirs("/cache/jelly-leon", 0o700, exist_ok=True)
taken = bewaking.Taken()
uit = {}
for naam, bron, sub, extra, waarheid in json.loads(sys.argv[1]):
    antwoord = bewaking.antwoord({"taak": "subtitle.sync", "bron": "/media/corpus/" + bron, "ondertitel": "/media/" + sub, **extra}, taken)
    rij = {"antwoord": {k: v for k, v in antwoord.get("klaar", antwoord).items() if k not in ("vensters",)}}
    kopie = antwoord.get("klaar", {}).get("kopie")
    if kopie:
        pad = ondertitelsync.KOPIE / bestandspas.sleutel("/media/corpus/" + bron) / f"{kopie['sleutel']}.srt"
        rij["kopie_begin_ms"] = [c.begin_ms for c in ondertitel.lees(pad.read_bytes())[0]]
    if waarheid:
        cues = ondertitel.lees(Path("/media/testset/" + waarheid).read_bytes())[0]
        rij["waarheid_begin_ms"] = sorted(c.begin_ms for c in cues if c.eind_ms > c.begin_ms and c.tekst.strip())
    uit[naam] = rij
print(json.dumps(uit))
'''


def sha256(pad: Path) -> str:
    h = hashlib.sha256()
    with pad.open("rb") as f:
        for blok in iter(lambda: f.read(1 << 20), b""):
            h.update(blok)
    return h.hexdigest()


def lijst(map_: Path) -> dict[str, list[int]]:
    """Alle bestanden onder het corpus met grootte en mtime: een nieuw of gewijzigd bestand valt op zonder alles te hashen."""
    return {str(p.relative_to(map_)): [p.stat().st_size, p.stat().st_mtime_ns] for p in sorted(map_.rglob("*")) if p.is_file()}


def verschuif(tekst: str, ms: int) -> str:
    def tijd(m: re.Match) -> str:
        t = ((int(m[1]) * 60 + int(m[2])) * 60 + int(m[3])) * 1000 + int(m[4]) + ms
        if t < 0:
            raise ValueError("verschuiving onder 0")
        return f"{t // 3_600_000:02d}:{t // 60_000 % 60:02d}:{t // 1000 % 60:02d},{t % 1000:03d}"
    return re.sub(r"(\d{2}):(\d{2}):(\d{2}),(\d{3})", tijd, tekst)


def maak_knip(testset: Path) -> Path:
    """Elke run opnieuw: de bevroren REDUX met +KNIP_MS ms op elke cue die op of na KNIP_VAN_MS begint (naast de testset)."""
    knip = testset.parent / f"{testset.name}-knip"
    knip.mkdir(exist_ok=True)
    blokken = []
    for blok in (testset / "pioneer" / "E01.redux.srt").read_text(encoding="utf-8").strip().split("\n\n"):
        m = re.search(r"(\d{2}):(\d{2}):(\d{2}),(\d{3})", blok)
        begin = ((int(m[1]) * 60 + int(m[2])) * 60 + int(m[3])) * 1000 + int(m[4]) if m else 0
        blokken.append(verschuif(blok, KNIP_MS) if begin >= KNIP_VAN_MS else blok)
    (knip / f"E01.redux.knip{KNIP_MS}.srt").write_text("\n\n".join(blokken) + "\n", encoding="utf-8")
    return knip


def maak_testset(image: str, corpus: Path, testset: Path) -> None:
    """Eenmalig: de recepten hierboven. Alleen-lezen bronnen; uitvoer alleen in de testsetmap."""
    (testset / "pioneer").mkdir(parents=True)
    (testset / "sintel").mkdir()
    redux = (corpus / REDUX).read_text(encoding="utf-8-sig")
    for s, ms in VERSCHUIVINGEN.items():
        (testset / "pioneer" / f"E01.redux{s}.srt").write_text(verschuif(redux, ms), encoding="utf-8")
    (testset / "pioneer" / "E01.vier-cues.srt").write_text("\n\n".join(redux.strip().split("\n\n")[:4]) + "\n", encoding="utf-8")
    subprocess.run(["docker", "run", "--rm", "--network", "none", "-u", f"{os.getuid()}:{os.getgid()}",
                    "-v", f"{corpus / SINTEL}:/in.mkv:ro", "-v", f"{testset / 'sintel'}:/uit", "--entrypoint", FFMPEG, image,
                    "-nostdin", "-v", "error", "-i", "/in.mkv", "-map", "0:s:m:language:dut", "-c:s", "srt", "/uit/dut.srt"],
                   check=True, timeout=600)
    dut = (testset / "sintel" / "dut.srt").read_text(encoding="utf-8")
    for s, ms in VERSCHUIVINGEN.items():
        if s:
            (testset / "sintel" / f"dut{s}.srt").write_text(verschuif(dut, ms), encoding="utf-8")
    manifest = {str(p.relative_to(testset)): sha256(p) for p in sorted(testset.rglob("*.srt"))}
    (testset / "SHA256.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8")


def p95(waarden: list[int]) -> float:
    return statistics.quantiles(waarden, n=100, method="inclusive")[94] if len(waarden) > 1 else float(waarden[0])


def beoordeel(uit: dict[str, Any]) -> dict[str, Any]:
    gevallen, rest = {}, []
    for naam, *_ in POSITIEF:
        rij = uit[naam]
        a = rij["antwoord"]
        geval = {"uitkomst": a.get("uitkomst"), "reden": a.get("reden"), "offset_ms": a.get("offset_ms"), "score": a.get("score"),
                 "contrast": a.get("contrast"), "rest_ms_werker": a.get("rest_ms"), "fout": a.get("fout")}
        if "kopie_begin_ms" in rij and len(rij["kopie_begin_ms"]) == len(rij["waarheid_begin_ms"]):
            fouten = [abs(k - w) for k, w in zip(sorted(rij["kopie_begin_ms"]), rij["waarheid_begin_ms"], strict=True)]
            geval.update(cues=len(fouten), mediaan_ms=statistics.median(fouten), p95_ms=round(p95(fouten), 1))
            rest += fouten
        gevallen[naam] = geval
    gepubliceerd = [n for n, g in gevallen.items() if "cues" in g]
    samen = {"n_gevallen": len(POSITIEF), "n_gepubliceerd": len(gepubliceerd), "n_cues": len(rest),
             "mediaan_ms": statistics.median(rest) if rest else None, "p95_ms": round(p95(rest), 1) if rest else None,
             "niet_gepubliceerd": {n: (g["uitkomst"], g["reden"] or g["fout"]) for n, g in gevallen.items() if "cues" not in g}}
    samen["drempel_gehaald"] = bool(rest) and samen["mediaan_ms"] <= MEDIAAN_MS and samen["p95_ms"] <= P95_MS
    samen["alle_gevallen_gepubliceerd"] = len(gepubliceerd) == len(POSITIEF)
    return {"samenvatting": samen, "gevallen": gevallen}


def negatief(uit: dict[str, Any]) -> dict[str, Any]:
    a = {n: uit[n]["antwoord"] for n, *_ in NEGATIEF}
    return {
        "a_andere_montage": {n: (a[n].get("uitkomst"), a[n].get("reden"), "kopie" in a[n]) for n in ("a_refix", "a_vodo_c")},
        "a_in_orde": all(a[n].get("uitkomst") in ("andere_versie", "niet_te_synchroniseren") and "kopie" not in a[n]
                         for n in ("a_refix", "a_vodo_c")),
        "b_vier_cues": (a["b_vier_cues"].get("uitkomst"), a["b_vier_cues"].get("reden")),
        "b_in_orde": a["b_vier_cues"].get("uitkomst") == "niet_te_synchroniseren" and "kopie" not in a["b_vier_cues"],
        "c_me_zxx": (a["c_me_zxx"].get("uitkomst"), a["c_me_zxx"].get("reden"), a["c_me_zxx"].get("gelezen_bytes")),
        "c_in_orde": a["c_me_zxx"].get("uitkomst") == "geweigerd" and "ffmpeg" not in a["c_me_zxx"].get("gelezen_bytes", {}),
        "e_knip": (a["e_knip"].get("uitkomst"), a["e_knip"].get("reden"), a["e_knip"].get("rest_ms"), "kopie" in a["e_knip"]),
        "e_in_orde": a["e_knip"].get("uitkomst") in ("te_beoordelen", "andere_versie") and "kopie" not in a["e_knip"],
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0], epilog=__doc__.split("\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--image", required=True, help="image met /opt/jelly-leon/python (jl_werker, ffsubsync) en jellyfin-ffmpeg")
    parser.add_argument("--corpus", required=True, type=Path, help="het lokale mediacorpus (alleen-lezen gekoppeld)")
    parser.add_argument("--testset", required=True, type=Path, help="map van de bevroren testset (wordt één keer gemaakt)")
    parser.add_argument("--rapport", required=True, type=Path, help="JSON-rapport")
    args = parser.parse_args()
    corpus, testset = args.corpus.resolve(), args.testset.resolve()
    rapport: dict[str, Any] = {"stap": "S-G3-06", "eis": "B03-042 / JLT-22", "image": args.image,
                               "drempels_ms": {"mediaan": MEDIAAN_MS, "p95": P95_MS}, "volledig": False, "loadavg": os.getloadavg()}
    try:
        if not testset.exists():
            maak_testset(args.image, corpus, testset)
        manifest = json.loads((testset / "SHA256.json").read_text(encoding="utf-8"))
        if {str(p.relative_to(testset)): sha256(p) for p in sorted(testset.rglob("*.srt"))} != manifest:
            raise RuntimeError("testset wijkt af van het bevroren manifest")
        rapport["testset_sha256"] = manifest
        knip = maak_knip(testset)
        rapport["knip_sha256"] = {p.name: sha256(p) for p in sorted(knip.glob("*.srt"))}
        gebruikt = sorted({c[1] for c in POSITIEF + NEGATIEF} | {c[2][len("corpus/"):] for c in NEGATIEF if c[2].startswith("corpus/")})
        voor_sha, voor_lijst = {p: sha256(corpus / p) for p in gebruikt}, lijst(corpus)
        rapport["image_id"] = subprocess.run(["docker", "image", "inspect", "-f", "{{.Id}}", args.image], check=True,
                                             capture_output=True, text=True).stdout.strip()
        proc = subprocess.run(
            ["docker", "run", "--rm", "--network", "none", "-u", "568:568", "--memory", "2g", "--cpus", "4",
             "--tmpfs", "/cache:rw,nosuid,nodev,size=1g,uid=568,gid=568,mode=0700",
             "-v", f"{corpus}:/media/corpus:ro", "-v", f"{testset}:/media/testset:ro",
             "-v", f"{knip}:/media/knip:ro",
             "--entrypoint", PYTHON, args.image, "-IB", "-c", BINNEN, json.dumps(POSITIEF + NEGATIEF)],
            capture_output=True, text=True, timeout=7200)
        if proc.returncode != 0:
            rapport["fout"] = proc.stderr[-4000:]
            raise RuntimeError("meting in de container mislukt")
        uit = json.loads(proc.stdout.strip().splitlines()[-1])
        na_sha, na_lijst = {p: sha256(corpus / p) for p in gebruikt}, lijst(corpus)
        rapport.update(beoordeel(uit))
        rapport["negatief"] = neg = negatief(uit)
        neg["d_corpus"] = {"bestanden_gehasht": len(voor_sha), "sha256_gelijk": voor_sha == na_sha,
                           "bestanden_onder_corpus": len(voor_lijst), "lijst_gelijk": voor_lijst == na_lijst}
        neg["d_in_orde"] = voor_sha == na_sha and voor_lijst == na_lijst
        rapport["volledig"] = all(neg[k] for k in ("a_in_orde", "b_in_orde", "c_in_orde", "d_in_orde", "e_in_orde"))
    except Exception as fout:  # noqa: BLE001 - alleen het fouttype in het rapport
        rapport["fouttype"] = type(fout).__name__
        print(f"syncmeting: onderbroken ({type(fout).__name__}: {fout})", file=sys.stderr, flush=True)
    finally:
        args.rapport.parent.mkdir(parents=True, exist_ok=True)
        args.rapport.write_text(json.dumps(rapport, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    s = rapport.get("samenvatting") or {}
    print(f"syncmeting: n={s.get('n_gepubliceerd')}/{s.get('n_gevallen')} gevallen, {s.get('n_cues')} cues, mediaan "
          f"{s.get('mediaan_ms')} ms, p95 {s.get('p95_ms')} ms, drempel gehaald {s.get('drempel_gehaald')}, "
          f"negatief volledig {rapport['volledig']}")
    return 0 if rapport["volledig"] and s.get("drempel_gehaald") and s.get("alle_gevallen_gepubliceerd") else 1


if __name__ == "__main__":
    raise SystemExit(main())
