"""JLT-21 M2/M4 en M7 tegen de echte mt-app (S-P5-104 bouwpunt 8, S-P5-105; Gate P5 G-21/G-47). Alleen testpijplijn.

Opzet (vast, zodat een herhaling exact hetzelfde meet):

* Motor: een lokale container van de echte mt-image (OPUS-MT en->nl, CTranslate2 int8) met een wegwerpsleutel; verzoeken
  zoals ``MtVertaalClient`` ze stuurt (beam 4, max_length 256, batches van hooguit 512 segmenten en 900 KiB, geen context).
* Pijplijn en score: de echte ``VertaalPijplijn.cs`` en ``VertaalKwaliteit.cs`` van de plugin, ongewijzigd gecompileerd in de
  console ``tools/b03-harnas/vertaalmeting`` (dotnet-SDK-container zonder netwerk). De antwoordcontrole van
  ``MtVertaalClient.Lees`` (lengteverhouding 0,5–2,0) is hier nagebouwd en wordt alleen gerapporteerd.
* M2: nulmeting (elke cue los vertaald, zoals ``f3-meting/scripts/vertaalproef.py``) en daarna de pijplijn op Pioneer One
  S01E01 (REFIX-EN als bron, NL-fanvertaling als referentie, uitlijning op begintijd ± 250 ms); chrF2 met sacrebleu op
  cue-, venster- (10 cueparen) en documentniveau. M4: leesregels, tekens per seconde, cursief, namen, lege cues.
* M7: per split (kalibratie = Tears of Steel + Sintel, test = Pioneer One S01E01) vensters van 25 cues: goede documenten
  (pijplijnuitvoer en de menselijke referentie op de tijdcodes van de bron) en per fouttype minstens 20 varianten met de
  generatoren van ``corpus/r_f3_ondertitels.py`` (eigen seed per variant). Score en besluit met de plugincode; Wilson-95 %
  per klasse; Spearman tussen score en venster-chrF. De drempels blijven de startwaarden (0,80 en 0,60): niets afgestemd.

De ruwe teksten (testset, NC- en fanondertitels) blijven in de werkmap onder ``.lokaal``; het bewijs bevat alleen getallen.
Gebruik: ``PYTHONPATH=tools/b03-harnas python -m b03h.jlt21 --corpus … --werk … --mt-url … --sleutel … --uit …json``
(sacrebleu 2.6.0 alleen in de meetvenv, nooit in een image).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import random
import re
import subprocess
import sys
import time
import urllib.request
from collections.abc import Callable, Sequence
from pathlib import Path
from typing import Any

from .corpus.basis import Cue, lees_srt, schrijf_srt
from .corpus.r_f3_ondertitels import TYPEN, VENSTER, _maak_variant
from .statistiek import gate_label, wilson

REPO = Path(__file__).resolve().parents[3]
SUBS = REPO / "plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Modules/Subtitles"
BEVROREN = [SUBS / "VertaalPijplijn.cs", SUBS / "VertaalKwaliteit.cs", REPO / "tools/b03-harnas/vertaalmeting/Program.cs",
            REPO / "tools/b03-harnas/vertaalmeting/VertaalMeting.csproj", Path(__file__),
            REPO / "tools/b03-harnas/b03h/corpus/r_f3_ondertitels.py"]
NULMETING = {"chrF2_venster": 58.6, "chrF2_cue": 55.6, "chrF2_doc": 70.4}  # f3-meting/herzien (bouwplan)
GRENS_VENSTER = 58.1
MIN, AFKEUR = 0.80, 0.60
PER_TYPE = 20
NAMEN = ("Thom", "Celia", "Sintel")
TAG = re.compile(r"<[^>]+>|\{[^}]*\}")
PIONEER = "pioneer-one/subs/S01E01.en.REFIX-VODO.English.updated.Addic7ed.com.srt"
PIONEER_NL = "pioneer-one/subs/S01E01.nl.Dutch.updated.Addic7ed.com.srt"
TOS_ANDERE = ("de", "es", "fr-orig", "it", "Dansk")  # TOS-no.srt is UTF-16: lees_srt leest alleen UTF-8 (0 cues), dus niet gebruikt
SINTEL_ANDERE = ("fr", "swe", "pl", "da", "ru")


def plain(tekst: str) -> str:
    """Zoals de nulmeting: opmaak weg, ``\\N`` en regeleinden als spatie, witruimte samengevoegd."""
    return re.sub(r"\s+", " ", TAG.sub("", tekst.replace("\\N", " "))).strip()


def paren(bron: Sequence[Cue], ref: Sequence[Cue]) -> list[tuple[int, Cue]]:
    """Uitlijning van de nulmeting: dezelfde begintijd, anders de eerste referentiecue binnen 250 ms; beide niet leeg."""
    per_start = {round(r.start * 1000): r for r in ref}
    uit = []
    for i, c in enumerate(bron):
        r = per_start.get(round(c.start * 1000))
        if r is None:
            r = next((x for x in ref if abs(x.start - c.start) <= 0.25), None)
        if r is not None and plain(c.tekst) and plain(r.tekst):
            uit.append((i, r))
    return uit


def vensters(xs: Sequence[str], n: int) -> list[str]:
    return [" ".join(xs[i:i + n]) for i in range(0, len(xs), n)]


def rangen(xs: Sequence[float]) -> list[float]:
    """Rangnummers 1..n; gelijke waarden krijgen het gemiddelde rangnummer."""
    volgorde = sorted(range(len(xs)), key=lambda i: xs[i])
    r = [0.0] * len(xs)
    i = 0
    while i < len(volgorde):
        j = i
        while j + 1 < len(volgorde) and xs[volgorde[j + 1]] == xs[volgorde[i]]:
            j += 1
        for k in range(i, j + 1):
            r[volgorde[k]] = (i + j) / 2 + 1
        i = j + 1
    return r


def spearman(a: Sequence[float], b: Sequence[float]) -> float:
    """Spearman-ρ als Pearson op rangnummers (correct bij gelijke waarden)."""
    if len(a) != len(b) or len(a) < 2:
        raise ValueError("Spearman vraagt twee even lange reeksen van minstens 2")
    ra, rb = rangen(a), rangen(b)
    ma, mb = sum(ra) / len(ra), sum(rb) / len(rb)
    teller = sum((x - ma) * (y - mb) for x, y in zip(ra, rb, strict=True))
    noemer = (sum((x - ma) ** 2 for x in ra) * sum((y - mb) ** 2 for y in rb)) ** 0.5
    return teller / noemer if noemer else 0.0


def batches(segmenten: Sequence[dict], max_n: int = 512, max_bytes: int = 900 * 1024) -> list[list[dict]]:
    """Zoals ``MtVertaalClient.Batches``: hooguit 512 segmenten en 900 KiB (ruime schatting per segment)."""
    uit: list[list[dict]] = []
    huidig: list[dict] = []
    grootte = 0
    for s in segmenten:
        g = len(s["text"].encode()) * 6 + len(s["id"].encode()) + 64
        if g > max_bytes:
            raise ValueError(f"segment {s['id']} is alleen al te groot")
        if len(huidig) == max_n or grootte + g > max_bytes:
            uit.append(huidig)
            huidig, grootte = [], 0
        huidig.append(s)
        grootte += g
    return uit + ([huidig] if huidig else [])


def antwoordfouten(bron: Sequence[str], doel: Sequence[str]) -> list[int]:
    """Nagebouwde regel van ``MtVertaalClient.Lees``: indexen die de plugin zou weigeren; -1 = de hele batch valt buiten 0,5–2,0."""
    fout = [i for i, (b, d) in enumerate(zip(bron, doel, strict=True))
            if (len(b.strip()) > 0 and not d.strip()) or (len(b.strip()) >= 20 and not 0.5 <= len(d.strip()) / len(b.strip()) <= 2.0)]
    tb, td = sum(len(b.strip()) for b in bron), sum(len(d.strip()) for d in doel)
    return fout + ([-1] if tb >= 20 and not 0.5 <= td / tb <= 2.0 else [])


def op_tijdcodes(teksten: Sequence[str], venster: Sequence[Cue]) -> list[Cue]:
    """Verkeerde taal: andere-taalteksten op de tijdcodes van het venster.

    Zelfde aantal cues en tijdcodes, zodat de variant de taal toetst en niet de structuur."""
    if not teksten:
        raise ValueError("geen teksten in de andere taal")
    return [Cue(c.start, c.eind, teksten[i % len(teksten)]) for i, c in enumerate(venster)]


def namen(bron: Sequence[Cue], uit: Sequence[Cue]) -> dict[str, dict[str, int]]:
    """Per personagenaam: broncues met de naam (heel woord) en hoeveel daarvan de naam onvertaald houden."""
    tellingen = {}
    for naam in NAMEN:
        patroon = re.compile(rf"\b{naam}\b")
        met = [i for i, c in enumerate(bron) if patroon.search(plain(c.tekst))]
        tellingen[naam] = {"bron_cues": len(met), "behouden": sum(1 for i in met if patroon.search(plain(uit[i].tekst)))}
    return tellingen


def cursief(tekst: str) -> bool:
    t = tekst.strip()
    return t.startswith("<i>") and t.endswith("</i>")


def sha256(pad: Path) -> str:
    return hashlib.sha256(pad.read_bytes()).hexdigest()


class Motor:
    def __init__(self, url: str, sleutel: str) -> None:
        if not url.startswith(("http://127.0.0.1:", "http://localhost:")):
            raise ValueError("alleen een lokale meetcontainer op loopback")
        self.url, self.sleutel = url.rstrip("/"), sleutel
        self.model = self._get("/translate/v1/models")["models"][0]

    def _get(self, pad: str) -> dict:
        verzoek = urllib.request.Request(self.url + pad, headers={"Authorization": f"Bearer {self.sleutel}"})  # noqa: S310
        with urllib.request.urlopen(verzoek, timeout=60) as antwoord:  # noqa: S310 (lokale meetcontainer)
            return json.load(antwoord)

    def vertaal(self, segmenten: Sequence[dict]) -> list[str]:
        uit: list[str] = []
        for batch in batches(segmenten):
            body = json.dumps({"model_id": self.model["id"], "source_lang": "en", "target_lang": "nl",
                               "segments": [{"id": s["id"], "text": s["text"], "context_before": None, "context_after": None}
                                            for s in batch],
                               "options": {"beam_size": 4, "max_length": 256}}).encode()
            verzoek = urllib.request.Request(self.url + "/translate/v1/batch", data=body, method="POST",  # noqa: S310
                                             headers={"Authorization": f"Bearer {self.sleutel}",
                                                      "Content-Type": "application/json"})
            with urllib.request.urlopen(verzoek, timeout=3600) as antwoord:  # noqa: S310 (lokale meetcontainer)
                d = json.load(antwoord)
            if [s["id"] for s in d["segments"]] != [s["id"] for s in batch] or d["revision"] != self.model["revision"]:
                raise RuntimeError("motorantwoord past niet bij het verzoek")
            uit += [s["text"] for s in d["segments"]]
        return uit


class Console:
    """De meetconsole in de dotnet-SDK-container (zonder netwerk); alle paden liggen in de werkmap."""

    def __init__(self, werk: Path, image: str) -> None:
        self.werk, self.image = werk, image

    def __call__(self, *args: str) -> subprocess.CompletedProcess[str]:
        import os

        cmd = ["docker", "run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "-e", "HOME=/tmp",
               "-e", "DOTNET_NOLOGO=1", "-v", f"{self.werk}:/werk", self.image, "dotnet", "/werk/bin/VertaalMeting.dll", *args]
        return subprocess.run(cmd, capture_output=True, text=True, check=False)

    def pad(self, p: Path) -> str:
        return "/werk/" + str(p.relative_to(self.werk))


def pijplijn(console: Console, motor: Motor, bron: Path, naam: str) -> dict[str, Any]:
    """Plan -> motor -> bouw voor één bestand; geeft tellingen en het pad van de uitvoer (of de fout)."""
    plan_pad = console.werk / f"{naam}.plan.json"
    r = console("plan", console.pad(bron), console.pad(plan_pad))
    if r.returncode:
        raise RuntimeError(f"plan {naam}: {r.stderr[-500:]}")
    plan = json.loads(plan_pad.read_text(encoding="utf-8"))
    t0 = time.monotonic()
    doel = motor.vertaal(plan["segmenten"])
    duur = time.monotonic() - t0
    vertaald = console.werk / f"{naam}.vertaald.json"
    vertaald.write_text(json.dumps({s["id"]: t for s, t in zip(plan["segmenten"], doel, strict=True)}, ensure_ascii=False),
                        encoding="utf-8")
    uit = console.werk / f"{naam}.nl.srt"
    r = console("bouw", console.pad(bron), console.pad(vertaald), console.pad(uit))
    afgewezen = antwoordfouten([s["text"] for s in plan["segmenten"]], doel)
    return {"pijplijnversie": plan["versie"], "cues": plan["cues"], "segmenten": len(plan["segmenten"]),
            "vertaaltijd_s": round(duur, 1), "bouw": json.loads(r.stdout or "{}"), "bouw_exit": r.returncode,
            "antwoordcontrole_plugin": {"segmenten_buiten_regel": len([i for i in afgewezen if i >= 0]),
                                        "batch_buiten_regel": -1 in afgewezen,
                                        "plugin_zou_taak_afkeuren": bool(afgewezen)},
            "uitvoer": uit if r.returncode == 0 else None}


def chrf_scores(hyps: Sequence[str], refs: Sequence[str]) -> dict[str, Any]:
    import sacrebleu

    m = sacrebleu.CHRF()
    return {"chrF2_cue": round(m.corpus_score(list(hyps), [list(refs)]).score, 2),
            "chrF2_venster": round(m.corpus_score(vensters(hyps, 10), [vensters(refs, 10)]).score, 2),
            "chrF2_doc": round(m.corpus_score([" ".join(hyps)], [[" ".join(refs)]]).score, 2),
            "vensters": len(vensters(refs, 10)), "signatuur": str(m.get_signature())}


def m4(bron: Sequence[Cue], uit: Sequence[Cue], te_lang: int) -> dict[str, Any]:
    def cps(c: Cue) -> float:
        return len(plain(c.tekst)) / max(c.eind - c.start, 0.001)

    niet_leeg = [i for i, c in enumerate(bron) if plain(c.tekst)]
    regels_fout = [i for i, c in enumerate(uit)
                   if len([r for r in c.tekst.split("\n") if plain(r)]) > 2 or any(len(plain(r)) > 42 for r in c.tekst.split("\n"))]
    cursief_bron = [i for i, c in enumerate(bron) if cursief(c.tekst)]
    pct = lambda xs: round(100 * len(xs) / max(len(niet_leeg), 1), 2)  # noqa: E731
    boven_bron = [i for i in niet_leeg if cps(bron[i]) > 17]
    boven_uit = [i for i in niet_leeg if cps(uit[i]) > 17]
    return {
        "cues_bron": len(bron), "cues_uit": len(uit), "niet_lege_broncues": len(niet_leeg),
        "leeg_vertaald": sum(1 for i in niet_leeg if not plain(uit[i].tekst)),
        "boven_2x42": len(regels_fout), "gemarkeerd_te_lang": te_lang,
        "pct_2x42_of_gemarkeerd": round(100 * (len(uit) - max(0, len(regels_fout) - te_lang)) / max(len(uit), 1), 2),
        "pct_boven_17_tps_bron": pct(boven_bron), "pct_boven_17_tps_uit": pct(boven_uit),
        "tps_eis_gehaald": pct(boven_uit) <= pct(boven_bron) + 2,
        "cursief_bron": len(cursief_bron), "cursief_behouden": sum(1 for i in cursief_bron if cursief(uit[i].tekst)),
        "namen": namen(bron, uit), "ass_sign_regels": "n.v.t. (SRT-bron, geen ASS)",
    }


def m2(console: Console, motor: Motor, corpus: Path, werk: Path) -> dict[str, Any]:
    bron_pad = werk / "pioneer.en.srt"
    bron_pad.write_bytes((corpus / "bron" / PIONEER).read_bytes())
    bron, ref = lees_srt(bron_pad), lees_srt(corpus / "bron" / PIONEER_NL)
    p = paren(bron, ref)
    refs = [plain(r.tekst) for _, r in p]
    # Nulmeting in de image: elke gepaarde cue los, als platte tekst (zoals vertaalproef.py).
    t0 = time.monotonic()
    nul = motor.vertaal([{"id": f"n{i}", "text": plain(bron[i].tekst)} for i, _ in p])
    nulmeting = {**chrf_scores(nul, refs), "vertaaltijd_s": round(time.monotonic() - t0, 1), "cueparen": len(p)}
    nulmeting["afwijking_venster"] = round(nulmeting["chrF2_venster"] - NULMETING["chrF2_venster"], 2)
    run = pijplijn(console, motor, bron_pad, "pioneer")
    uit: dict[str, Any] = {"bron_cues": len(bron), "referentie_cues": len(ref), "cueparen": len(p), "nulmeting_in_image": nulmeting,
                           "vastgelegde_nulmeting": NULMETING, "pijplijn": {k: v for k, v in run.items() if k != "uitvoer"}}
    if run["uitvoer"] is None:
        uit["pijplijn"]["chrF"] = None
        return uit
    vertaling = lees_srt(run["uitvoer"])
    uit["pijplijn"]["chrF"] = chrf_scores([plain(vertaling[i].tekst) for i, _ in p], refs)
    uit["pijplijn"]["venster_grens_gehaald"] = uit["pijplijn"]["chrF"]["chrF2_venster"] >= GRENS_VENSTER
    uit["m4"] = m4(bron, vertaling, run["bouw"].get("te_lang", 0))
    return uit


def splits(corpus: Path, werk: Path) -> dict[str, list[dict]]:
    b = corpus / "bron"
    tos = "blender/tos/subs/"
    sintel_en = werk / "sintel.en.srt"
    if not sintel_en.exists():
        subprocess.run(["ffmpeg", "-nostdin", "-loglevel", "error", "-y", "-i", str(b / "blender/sintel/Sintel.2010.1080p.mkv"),
                        "-map", "0:s:m:language:eng", "-c:s", "srt", str(sintel_en)], check=True)
    andere_tos = {t: lees_srt(b / f"{tos}TOS-{t}.srt") for t in TOS_ANDERE}
    andere_sintel = {t: lees_srt(b / f"blender/sintel/subs/sintel_{t}.srt") for t in SINTEL_ANDERE}
    kopie = werk / "tos.en.srt"
    kopie.write_bytes((b / f"{tos}TOS-en.srt").read_bytes())
    return {
        "kalibratie": [
            {"film": "tos", "bron_pad": kopie, "ref": lees_srt(b / f"{tos}TOS-nl.srt"), "andere": andere_tos},
            {"film": "sintel", "bron_pad": sintel_en, "ref": lees_srt(b / "blender/sintel/subs/sintel_nl.srt"), "andere": andere_sintel},
        ],
        # Pioneer One heeft geen menselijke ondertitels in andere talen: verkeerde taal met die van de kalibratiefilms.
        "test": [{"film": "pioneer-one-s01e01", "bron_pad": werk / "pioneer.en.srt", "ref": lees_srt(b / PIONEER_NL),
                  "andere": {f"tos-{k}": v for k, v in andere_tos.items()} | {f"sintel-{k}": v for k, v in andere_sintel.items()}}],
    }


def m7(console: Console, motor: Motor, corpus: Path, werk: Path, seed: str = "jlt21") -> dict[str, Any]:
    docs: list[dict[str, Any]] = []
    set_map = werk / "m7"
    set_map.mkdir(exist_ok=True)
    pijplijnen: dict[str, Any] = {}
    for split, films in splits(corpus, werk).items():
        for film in films:
            bron = lees_srt(film["bron_pad"])
            run = pijplijn(console, motor, film["bron_pad"], f"m7-{film['film']}")
            pijplijnen[film["film"]] = {k: v for k, v in run.items() if k != "uitvoer"}
            if run["uitvoer"] is None:
                raise RuntimeError(f"pijplijn gaf geen uitvoer voor {film['film']}: geen M7 op lege invoer")
            mt = lees_srt(run["uitvoer"])
            pijplijnen[film["film"]]["namen"] = namen(bron, mt)
            gepaard = dict(paren(bron, film["ref"]))
            film["mt"], film["bron"], film["gepaard"] = mt, bron, gepaard
            film["vensters"] = [list(range(i, i + VENSTER)) for i in range(0, len(bron) - VENSTER + 1, VENSTER)]

            def schrijf(rel: str, cues: list[Cue]) -> Path:
                pad = set_map / rel
                pad.parent.mkdir(parents=True, exist_ok=True)
                pad.write_text(schrijf_srt(cues), encoding="utf-8")
                return pad

            film["schrijf"] = schrijf
            for wi, idx in enumerate(film["vensters"]):
                bron_v = schrijf(f"{split}/bron/{film['film']}-w{wi:02d}.en.srt", [bron[i] for i in idx])
                ref_tekst = " ".join(plain(gepaard[i].tekst) for i in idx if i in gepaard)
                film.setdefault("bron_v", {})[wi], film.setdefault("ref_v", {})[wi] = bron_v, ref_tekst
                docs.append({"id": f"{split}/goed_mt/{film['film']}-w{wi:02d}", "split": split, "film": film["film"],
                             "type": "goed_mt", "venster": wi, "bron": bron_v,
                             "doel": schrijf(f"{split}/goed_mt/{film['film']}-w{wi:02d}.nl.srt", [mt[i] for i in idx])})
                if all(i in gepaard for i in idx):
                    docs.append({"id": f"{split}/goed_mens/{film['film']}-w{wi:02d}", "split": split, "film": film["film"],
                                 "type": "goed_menselijk", "venster": wi, "bron": bron_v,
                                 "doel": schrijf(f"{split}/goed_mens/{film['film']}-w{wi:02d}.nl.srt",
                                                 [Cue(bron[i].start, bron[i].eind, gepaard[i].tekst) for i in idx])})
        for soort in TYPEN:
            for n in range(PER_TYPE):
                rng = random.Random(f"{seed}:{split}:{soort}:{n}")
                film = rng.choice(films)
                wi = rng.randrange(len(film["vensters"]))
                venster = [Cue(film["mt"][i].start, film["mt"][i].eind, film["mt"][i].tekst) for i in film["vensters"][wi]]
                if soort == "verkeerde_taal":
                    taal = rng.choice(sorted(film["andere"]))
                    t0, t1 = venster[0].start, venster[-1].eind
                    andere = film["andere"][taal]
                    teksten = [c.tekst for c in andere if c.eind > t0 and c.start < t1] or [c.tekst for c in andere[:VENSTER]]
                    cues, params = op_tijdcodes(teksten, venster), {"taal": taal}
                else:
                    cues, params = _maak_variant(soort, rng, venster, {"bron": film["bron"], "andere": film["andere"]}, film["mt"])
                docs.append({"id": f"{split}/{soort}/{film['film']}-v{n:02d}", "split": split, "film": film["film"], "type": soort,
                             "venster": wi, "parameters": params, "bron": film["bron_v"][wi],
                             "doel": film["schrijf"](f"{split}/{soort}/{film['film']}-v{n:02d}.nl.srt", cues)})
        for d in docs:
            if d["split"] == split:
                d["ref_tekst"] = next(f for f in films if f["film"] == d["film"])["ref_v"][d["venster"]]
    # Bevroren sha256-manifest van beide sets vóór het scoren.
    manifest = {str(p.relative_to(set_map)): sha256(p) for p in sorted(set_map.rglob("*.srt"))}
    (werk / "m7-manifest.json").write_text(json.dumps(manifest, indent=1), encoding="utf-8")
    lijst = werk / "m7-lijst.json"
    lijst.write_text(json.dumps([{"id": d["id"], "bron": console.pad(d["bron"]), "doel": console.pad(d["doel"])} for d in docs]),
                     encoding="utf-8")
    scores_pad = werk / "m7-scores.json"
    r = console("beoordeel", console.pad(lijst), console.pad(scores_pad), str(MIN), str(AFKEUR))
    if r.returncode:
        raise RuntimeError(f"beoordeel: {r.stderr[-500:]}")
    scores = {s["id"]: s for s in json.loads(scores_pad.read_text(encoding="utf-8"))}
    import sacrebleu

    m = sacrebleu.CHRF()
    rij = []
    for d in docs:
        s = scores[d["id"]]
        hyp = " ".join(plain(c.tekst) for c in lees_srt(d["doel"]))
        rij.append({"id": d["id"], "split": d["split"], "type": d["type"], "venster": d["venster"],
                    "parameters": d.get("parameters", {}), "score": s["score"], "onderdelen": s["components"],
                    "blokkades": s["blockers"], "status": s["status"], "reden": s["reden"],
                    "boven_drempel": s["status"] == "publiceren",
                    "venster_chrF2": round(m.sentence_score(hyp, [d["ref_tekst"]]).score, 2) if d["ref_tekst"] else None})
    return {"pijplijnen": pijplijnen, "manifest_sha256": hashlib.sha256((werk / "m7-manifest.json").read_bytes()).hexdigest(),
            "manifest_bestanden": len(manifest), "documenten": rij, "samenvatting": samenvatting(rij)}


def samenvatting(rij: Sequence[dict]) -> dict[str, Any]:
    uit: dict[str, Any] = {}
    for split in ("kalibratie", "test"):
        r = [x for x in rij if x["split"] == split]
        goed = [x for x in r if x["type"].startswith("goed")]
        slecht = [x for x in r if not x["type"].startswith("goed")]
        per_type = {}
        for t in TYPEN:
            xs = [x for x in slecht if x["type"] == t]
            gevangen = sum(not x["boven_drempel"] for x in xs)
            per_type[t] = {"n": len(xs), "gevangen": gevangen, "vangst": wilson(gevangen, len(xs)).als_dict() if xs else None,
                           "label": gate_label(len(xs), 20),
                           "redenen": dict(sorted(_tel(x["reden"] for x in xs).items()))}
        k_slecht = sum(x["boven_drempel"] for x in slecht)
        k_goed = sum(x["boven_drempel"] for x in goed)
        met_chrf = [x for x in r if x["venster_chrF2"] is not None]
        zonder_mens = [x for x in met_chrf if x["type"] != "goed_menselijk"]
        uit[split] = {
            "slecht": {"n": len(slecht), "boven_drempel": k_slecht, "wilson": wilson(k_slecht, len(slecht)).als_dict(),
                       "label": gate_label(len(slecht), 120)},
            "goed": {"n": len(goed), "boven_drempel": k_goed, "wilson": wilson(k_goed, len(goed)).als_dict(),
                     "label": gate_label(len(goed), 20),
                     "per_soort": {s: {"n": len(xs), "boven_drempel": sum(x["boven_drempel"] for x in xs),
                                       "redenen": dict(sorted(_tel(x["reden"] for x in xs).items()))}
                                   for s in ("goed_mt", "goed_menselijk") if (xs := [x for x in goed if x["type"] == s])}},
            "per_type": per_type,
            "spearman_score_chrF": {"alle_documenten": round(spearman([x["score"] for x in met_chrf],
                                                                      [x["venster_chrF2"] for x in met_chrf]), 4),
                                    "n": len(met_chrf),
                                    "zonder_menselijke_referentie": round(spearman([x["score"] for x in zonder_mens],
                                                                                   [x["venster_chrF2"] for x in zonder_mens]), 4),
                                    "n_zonder_mens": len(zonder_mens)},
        }
    t = uit["test"]
    eisen = {"nul_slecht_boven_drempel_n_120": t["slecht"]["boven_drempel"] == 0 and t["slecht"]["n"] >= 120,
             "goed_minstens_90_pct": t["goed"]["n"] >= 44 and t["goed"]["boven_drempel"] >= 0.9 * t["goed"]["n"],
             "spearman_minstens_0_5": t["spearman_score_chrF"]["alle_documenten"] >= 0.5,
             "elk_fouttype_volledig_gevangen": all(v["gevangen"] == v["n"] >= 20 for v in t["per_type"].values())}
    uit["eisen_testsplit"] = eisen
    uit["kalibratie_uitkomst"] = {"auto_publish_mag_aan_volgens_meting": all(eisen.values()), "auto_publish": "uit (BG-20, besluit B-F3-3)",
                                  "drempels": {"MinQualityScore": MIN, "RejectBelowScore": AFKEUR, "afgestemd": False}}
    return uit


def _tel(xs: Any) -> dict[str, int]:
    uit: dict[str, int] = {}
    for x in xs:
        uit[x] = uit.get(x, 0) + 1
    return uit


def main(argv: list[str] | None = None, motor_maker: Callable[[str, str], Motor] = Motor) -> int:
    p = argparse.ArgumentParser(description="JLT-21 M2/M4 en M7 tegen de echte mt-app")
    p.add_argument("--corpus", type=Path, required=True)
    p.add_argument("--werk", type=Path, required=True, help="werkmap onder .lokaal (bin/VertaalMeting.dll al gebouwd)")
    p.add_argument("--mt-url", required=True)
    p.add_argument("--sleutel", type=Path, required=True, help="bestand met de wegwerpsleutel (0600)")
    p.add_argument("--sdk-image", required=True)
    p.add_argument("--image-id", required=True, help="id van de mt-image (voor het bewijs)")
    p.add_argument("--uit", type=Path, required=True)
    a = p.parse_args(argv)
    if a.sleutel.stat().st_mode & 0o077:
        print("FOUT: sleutelbestand moet 0600 zijn", file=sys.stderr)
        return 3
    werk = a.werk.resolve()
    # Bevriezen vóór de eerste run op de testset: sha256 van pijplijn-, score- en meetcode.
    bevroren = {str(f.relative_to(REPO)): sha256(f) for f in BEVROREN}
    (werk / "bevroren.json").write_text(json.dumps(bevroren, indent=1), encoding="utf-8")
    motor = motor_maker(a.mt_url, a.sleutel.read_text(encoding="utf-8").strip())
    console = Console(werk, a.sdk_image)
    begin = time.strftime("%Y-%m-%dT%H:%M:%S%z")
    resultaat = {"jlt": "JLT-21", "delen": ["M2", "M4", "M7"], "begin": begin, "bevroren_sha256": bevroren,
                 "motor": {"image_id": a.image_id, **{k: motor.model[k] for k in ("id", "revision", "artifact_sha256", "license",
                                                                                   "quantization", "threads") if k in motor.model}},
                 "m2_m4": m2(console, motor, a.corpus, werk), "m7": m7(console, motor, a.corpus, werk)}
    if {str(f.relative_to(REPO)): sha256(f) for f in BEVROREN} != bevroren:
        print("FOUT: pijplijn- of meetcode gewijzigd tijdens de run; meting ongeldig", file=sys.stderr)
        return 4
    resultaat["eind"] = time.strftime("%Y-%m-%dT%H:%M:%S%z")
    a.uit.write_text(json.dumps(resultaat, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(json.dumps({"m2": resultaat["m2_m4"]["pijplijn"].get("chrF"), "m7": resultaat["m7"]["samenvatting"]["eisen_testsplit"]},
                     ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
