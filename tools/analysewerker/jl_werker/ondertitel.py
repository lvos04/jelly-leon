"""Ondertiteltoolkit van de werker (B03-041): taaktypen `subtitle.inventory` en `subtitle.qc`.

Alleen lezen: het bronbestand wordt nooit gerepareerd, herschreven of verplaatst, en de werker schrijft nergens heen.
De antwoorden bevatten aantallen, codes en taalwaarden, nooit de tekst van een cue (geen titel, naam of gebruikersgegeven).
"""

import html
import os
import re
import stat
from dataclasses import dataclass
from pathlib import Path

MAX_BYTES = 8 * 1024 * 1024
VENSTER = 10  # cues per taalvenster (B03-041)
NL_DREMPEL = 0.9  # een venster is Nederlands bij minstens 90 % zekerheid voor `nl`
TAGS = frozenset({"i", "b", "u", "font"})
TEKST_FORMATEN = (".srt", ".ass", ".ssa")  # WebVTT valt in v1 buiten de ondersteuning (E-002)

# Zachte, instelbare leesregels (Netflix-NL-stijlgids); `tps_max` is 17 voor volwassenen, 13 voor kinderen, 20 voor anime.
STANDAARD = {"max_tekens": 42, "max_regels": 2, "tps_max": 17.0, "min_duur_ms": 833, "max_duur_ms": 7000, "min_gat_ms": 83}

TIJD = re.compile(r"(\d{1,2}):(\d{1,2}):(\d{1,2})[,.:](\d{1,3})\s*-->\s*(\d{1,2}):(\d{1,2}):(\d{1,2})[,.:](\d{1,3})(.*)")
TAG = re.compile(r"<\s*(/?)\s*([A-Za-z][A-Za-z0-9]*)\b[^<>]*>")
FONT_KLEUR = re.compile(r"""color\s*=\s*["']?(#[0-9A-Fa-f]{3,8}|[A-Za-z]{3,20})""")
ASS_BLOK = re.compile(r"\{[^{}]*\}")
MAX_REGEL = 2000  # per regel vóór de regexen en pysubs2 (SRT en ASS/SSA); langer is geen ondertitelregel
MAX_CUE_TEKENS = 20_000  # langer is geen ondertitel; begrenst het werk per cue (ReDoS-grens naast de lineaire patronen)


class OndertitelFout(Exception):  # noqa: N818 - Nederlandse naam, zoals de rest van de werker
    """Vaste foutcode plus optioneel een vaste reden; nooit een pad."""

    def __init__(self, code: str, reden: str | None = None) -> None:
        super().__init__(code)
        self.code, self.reden = code, reden


@dataclass(frozen=True)
class Cue:
    begin_ms: int
    eind_ms: int
    tekst: str


def lees_bytes(pad: str) -> bytes:
    """Leest een gewoon bestand van hooguit MAX_BYTES, zonder het te wijzigen en zonder een koppeling of pijp te volgen."""
    try:
        fd = os.open(pad, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    except FileNotFoundError:
        raise OndertitelFout("not_found") from None
    except OSError:
        raise OndertitelFout("media_read_failed") from None
    with os.fdopen(fd, "rb") as bestand:
        info = os.fstat(bestand.fileno())
        if not stat.S_ISREG(info.st_mode):
            raise OndertitelFout("validation_error", "geen_gewoon_bestand")
        if info.st_size > MAX_BYTES:
            raise OndertitelFout("validation_error", "te_groot")
        return bestand.read(MAX_BYTES + 1)


def decodeer(data: bytes) -> tuple[str, str]:
    """(tekst, codering). BOM of UTF-8 eerst; daarna een detector; nooit een fout bij een onbekende codering."""
    for bom, naam in ((b"\xef\xbb\xbf", "utf-8-sig"), (b"\xff\xfe", "utf-16"), (b"\xfe\xff", "utf-16")):
        if data.startswith(bom):
            return data.decode(naam, errors="replace"), naam
    try:
        return data.decode("utf-8"), "utf-8"
    except UnicodeDecodeError:
        pass
    naam = None
    try:
        from charset_normalizer import from_bytes

        beste = from_bytes(data).best()
        naam = beste.encoding if beste else None
    except ImportError:
        pass
    if naam is None:
        try:
            import chardet

            naam = chardet.detect(data)["encoding"]
        except ImportError:
            pass
    for kandidaat in (naam, "cp1252"):
        try:
            return data.decode(kandidaat, errors="replace"), kandidaat
        except (LookupError, TypeError):
            continue
    return data.decode("latin-1"), "latin-1"


def _ms(u: str, m: str, s: str, f: str) -> int:
    return ((int(u) * 60 + int(m)) * 60 + int(s)) * 1000 + int(f.ljust(3, "0"))


def lees_srt(tekst: str) -> tuple[list[Cue], bool]:
    """Coulante SRT-lezer: een tijdregel start een cue, ook zonder volgnummer of lege regel en met tekst achter de tijd.

    Geeft (cues, misvormd). `misvormd` is waar als een cue geen eigen tijdregel zonder restant, volgnummer of lege regel had.
    """
    cues: list[Cue] = []
    misvormd = False
    huidig: tuple[int, int] | None = None
    regels: list[str] = []

    def sluit() -> None:
        nonlocal huidig, regels
        if huidig is not None:
            cues.append(Cue(huidig[0], huidig[1], "\n".join(regels).strip("\n")))
        huidig, regels = None, []

    # Elke regel op MAX_REGEL gekapt vóór de regex: een regel van 1 MB cijfers mag de tijdpatronen niet bezighouden.
    lijst = [r[:MAX_REGEL] for r in tekst.replace("\r\n", "\n").replace("\r", "\n").lstrip("﻿").split("\n")]
    for i, regel in enumerate(lijst):
        gevonden = TIJD.search(regel)
        if gevonden and (gevonden.start() == 0 or regel[: gevonden.start()].strip().isdigit()):
            sluit()
            g = gevonden.groups()
            huidig = (_ms(*g[0:4]), _ms(*g[4:8]))
            rest = g[8].strip()
            if rest:
                misvormd = True
                regels.append(rest)
            continue
        if huidig is None:
            continue
        if regel.strip() == "":
            # Een lege regel sluit de cue pas als er al tekst staat: misvormde bestanden zetten hem soms tussen tijd en tekst.
            if regels:
                sluit()
            else:
                misvormd = True
        elif regel.strip().isdigit() and i + 1 < len(lijst) and TIJD.search(lijst[i + 1]):
            if not regels:
                misvormd = True
            sluit()
            misvormd = misvormd or i == 0 or lijst[i - 1].strip() != ""
        else:
            regels.append(regel)
    sluit()
    return cues, misvormd


def lees_overig(tekst: str) -> tuple[list[Cue], bool]:
    """ASS en SSA via pysubs2; gebeurtenissen zonder tekst blijven als lege cue staan (dat is een bevinding).

    pysubs2 heeft eigen kwadratische tag-patronen die over regelgrenzen lopen (ReDoS). Daarom gaat er niets naar pysubs2 dan
    regels van hooguit MAX_REGEL tekens, in blokken (tot een lege regel of een Dialogue/Comment-regel) van hooguit
    MAX_CUE_TEKENS. Geeft (cues, afgekapt).
    """
    import pysubs2

    uit: list[str] = []
    afgekapt, blok = False, 0
    for regel in tekst.splitlines():
        if not regel.strip() or regel.startswith(("Dialogue:", "Comment:")):
            blok = 0
        if len(regel) > MAX_REGEL:
            regel, afgekapt = regel[:MAX_REGEL], True
        blok += len(regel)
        if blok > MAX_CUE_TEKENS:
            afgekapt = True
            continue
        uit.append(regel)
    try:
        bestand = pysubs2.SSAFile.from_string("\n".join(uit))
    except (pysubs2.exceptions.Pysubs2Error, ValueError):
        return [], afgekapt
    return [Cue(e.start, e.end, e.text.replace("\\N", "\n").replace("\\n", "\n")) for e in bestand.events if not e.is_comment], afgekapt


def lees(data: bytes) -> tuple[list[Cue], dict]:
    tekst, codering = decodeer(data)
    kop = tekst.lstrip("﻿ \t\r\n")[:200]
    if kop.startswith("WEBVTT"):
        # Zonder inhoudsregex: WebVTT is in v1 niet ondersteund (E-002), ook niet in een .srt.
        raise OndertitelFout("validation_error", "formaat_webvtt_niet_ondersteund_v1")
    if kop.startswith("[Script Info]"):
        (cues, afgekapt), misvormd, formaat = lees_overig(tekst), False, "ass"
    else:
        cues, misvormd = lees_srt(tekst)
        formaat = "srt"
        afgekapt = any(len(r) > MAX_REGEL for r in tekst.splitlines()) or any(len(c.tekst) > MAX_CUE_TEKENS for c in cues)
    return cues, {"formaat": formaat, "codering": codering, "misvormd": misvormd, "afgekapt": afgekapt}


def schoon(tekst: str) -> tuple[str, int]:
    """Opschoning: alleen i, b, u en font blijven staan; andere tags en ASS-overrides vervallen, de binnentekst blijft.

    Elke overgebleven `<`, `>` of `&` wordt gemaskeerd, zodat injectietekst als platte tekst terugkomt.
    Geeft (tekst, aantal verwijderde tags).
    """
    tekst = tekst[:MAX_CUE_TEKENS]
    verwijderd = 0

    def tag(m: re.Match) -> str:
        nonlocal verwijderd
        naam = m[2].lower()
        if naam not in TAGS:
            verwijderd += 1
            return ""
        # Herschrijf een toegestane tag naar zijn kale vorm; van font blijft alleen een veilige kleur over.
        if m[1]:
            return f"</{naam}>"
        kleur = FONT_KLEUR.search(m[0]) if naam == "font" else None
        return f'<font color="{kleur[1]}">' if kleur else f"<{naam}>"

    uit, n = ASS_BLOK.subn("", tekst)
    verwijderd += n
    uit = TAG.sub(tag, html.unescape(uit))
    # Alleen de toegestane tags zijn nog markup; de rest van de haakjes is gewone tekst.
    delen = re.split(r"(</?(?:i|b|u|font)\b[^<>]*>)", uit, flags=re.IGNORECASE)
    uit = "".join(d if i % 2 else d.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;") for i, d in enumerate(delen))
    return uit, verwijderd


def platte_tekst(tekst: str) -> str:
    """De tekst zonder enige markup, voor taalherkenning en tekenaantallen."""
    return html.unescape(re.sub(r"</?(?:i|b|u|font)\b[^<>]*>", "", schoon(tekst)[0], flags=re.IGNORECASE))


def breek_regels(tekst: str, max_tekens: int = 42, max_regels: int = 2) -> tuple[list[str], bool]:
    """Verdeel de woorden over hooguit `max_regels` regels van `max_tekens`; past het niet, dan (alle woorden, `te_lang`).

    Er gaat nooit tekst verloren: bij `te_lang` volgt de verdeling de breedte, zonder het aantal regels te begrenzen.
    """
    woorden = tekst.split()
    if not woorden:
        return [], False
    for regels in range(1, max_regels + 1):
        # Het kleinste doel per regel dat nog past: de regels worden zo gelijk mogelijk.
        for doel in range(-(-len(" ".join(woorden)) // regels), max_tekens + 1):
            uit, regel = [], ""
            for w in woorden:
                if regel and len(regel) + 1 + len(w) > doel:
                    uit.append(regel)
                    regel = w
                else:
                    regel = f"{regel} {w}".strip()
            uit.append(regel)
            if len(uit) <= regels and all(len(r) <= max_tekens for r in uit):
                return uit, False
    uit, regel = [], ""
    for w in woorden:
        if regel and len(regel) + 1 + len(w) > max_tekens:
            uit.append(regel)
            regel = w
        else:
            regel = f"{regel} {w}".strip()
    return [*uit, regel], True


_identifier = None


def identifier():
    """py3langid met genormaliseerde kansen; de eerste keer laden kost het model (uit het pakket, geen netwerk)."""
    global _identifier
    if _identifier is None:
        try:
            from py3langid.langid import MODEL_FILE, LanguageIdentifier
        except ImportError:
            raise OndertitelFout("dependency_unavailable") from None
        # De werker draait alleen-lezen zonder /tmp: py3langid pakt het model uit in een tijdelijk bestand, hier in het geheugen.
        import io
        from types import SimpleNamespace

        from py3langid import modelio

        modelio.tempfile = SimpleNamespace(TemporaryFile=lambda suffix="": io.BytesIO())
        _identifier = LanguageIdentifier.from_model_file(MODEL_FILE, norm_probs=True)
    return _identifier


def vensters(cues: list[Cue]) -> list[dict]:
    """Taal per venster van 10 cues; een kort laatste venster (minder dan 5 cues) gaat naar het vorige."""
    groepen = [cues[i : i + VENSTER] for i in range(0, len(cues), VENSTER)]
    if len(groepen) > 1 and len(groepen[-1]) < VENSTER // 2:
        groepen[-2] += groepen.pop()
    uit, begin = [], 0
    for groep in groepen:
        tekst = " ".join(platte_tekst(c.tekst).replace("\n", " ") for c in groep).strip()
        if len(tekst) < 20:
            taal, zekerheid, nl = "und", 0.0, 0.0
        else:
            ranglijst = dict(identifier().rank(tekst))
            taal, zekerheid = max(ranglijst.items(), key=lambda p: p[1])
            nl = ranglijst.get("nl", 0.0)
        uit.append({"van": begin, "cues": len(groep), "taal": taal, "zekerheid": round(zekerheid, 4), "nl": round(nl, 4)})
        begin += len(groep)
    return uit


def _samenvatting(v: list[dict]) -> dict:
    if not v:
        return {"taal": "und", "zekerheid": 0.0, "nl_aandeel": 0.0}
    gewicht: dict[str, int] = {}
    for w in v:
        gewicht[w["taal"]] = gewicht.get(w["taal"], 0) + w["cues"]
    taal = max(gewicht, key=lambda t: (gewicht[t], t))
    gelijk = [w["zekerheid"] for w in v if w["taal"] == taal]
    return {
        "taal": taal,
        "zekerheid": round(sum(gelijk) / len(gelijk), 4),
        "nl_aandeel": round(sum(w["cues"] for w in v if w["nl"] >= NL_DREMPEL) / sum(w["cues"] for w in v), 4),
    }


def tekens(cues: list[Cue]) -> int:
    """Het aantal tekens platte tekst (zonder markup); F4 niveau 3 doet pas een taaluitspraak vanaf 100 tekens (B03-054)."""
    return sum(len(platte_tekst(c.tekst).strip()) for c in cues)


def inventaris(pad: str) -> dict:
    cues, info = lees(lees_bytes(pad))
    v = vensters(cues)
    return {"cues": len(cues), "tekens": tekens(cues), **{k: w for k, w in info.items() if k != "afgekapt"}, "vensters": v, **_samenvatting(v)}


def inventaris_ingebed(bron: str, map_: Path | None = None) -> dict:
    """De taal van elk ingebed tekstspoor van `bron` uit de cues in de cache van de bestandspas (B03-054).

    Leest 0 bytes media en start geen tool: alleen de cache (`bestandspas.lees_cache`, grootte en mtime moeten kloppen) en het
    taalmodel. Zonder geldige cache `not_found`/`geen_bestandspas`; de plugin vraagt dan eerst de bestandspas aan.
    Per spoor de spoorsleutel (gelijk aan StreamKey.Ingebed), de tag, het aantal cues en tekens en de samenvatting van de vensters.
    """
    from . import bestandspas

    invoer = bestandspas.lees_cache(bron, map_ or bestandspas.CACHE)
    if invoer is None:
        raise OndertitelFout("not_found", "geen_bestandspas")
    uit = []
    for spoor in invoer["kenmerken"].get("cues") or []:
        cues = [Cue(round(b * 1000), round(e * 1000), t) for b, e, _, t in spoor["cues"] if e > b and str(t).strip()]
        if not cues:
            continue
        v = vensters(cues)
        uit.append({"spoorsleutel": spoor["spoorsleutel"], "tag": spoor.get("taal"), "cues": len(cues), "tekens": tekens(cues),
                    **_samenvatting(v)})
    return {"sporen": uit}


def qc(pad: str, opties: dict) -> dict:
    """Klassieke kwaliteitscontrole (meetmodus: werkt ook op bestaande ondertitels, zonder vertaalmotor)."""
    regels = {**STANDAARD, **{k: opties[k] for k in STANDAARD if k in opties}}
    cues, info = lees(lees_bytes(pad))
    duur_ms = opties["mediaduur_s"] * 1000 if "mediaduur_s" in opties else None
    zacht = {code: 0 for code in ("te_lang", "te_veel_regels", "tps", "te_kort", "te_lang_in_tijd", "gat", "overlap")}
    blokkades: set[str] = set()
    opgeschoond = 0
    for i, cue in enumerate(cues):
        schone, n = schoon(cue.tekst)
        opgeschoond += n
        plat = platte_tekst(cue.tekst)
        if cue.eind_ms <= cue.begin_ms or not plat.strip() or (i and cue.begin_ms < cues[i - 1].begin_ms) or (duur_ms and cue.eind_ms > duur_ms):
            blokkades.add("structuur")
        if n and not plat.strip() and cue.tekst.strip():
            blokkades.add("tags")  # na opschoning bleef er niets over van een cue die alleen uit markup bestond
        duur = max(cue.eind_ms - cue.begin_ms, 1)
        lijnen = [r for r in plat.split("\n") if r.strip()]
        _, te_lang = breek_regels(plat.replace("\n", " "), regels["max_tekens"], regels["max_regels"])
        zacht["te_lang"] += te_lang
        zacht["te_veel_regels"] += len(lijnen) > regels["max_regels"] or any(len(r.strip()) > regels["max_tekens"] for r in lijnen)
        zacht["tps"] += len(plat.replace("\n", " ").strip()) / (duur / 1000) > regels["tps_max"]
        zacht["te_kort"] += duur < regels["min_duur_ms"]
        zacht["te_lang_in_tijd"] += duur > regels["max_duur_ms"]
        if i:
            gat = cue.begin_ms - cues[i - 1].eind_ms
            zacht["overlap"] += gat < 0
            zacht["gat"] += 0 <= gat < regels["min_gat_ms"]
    v = vensters(cues) if cues else []
    verwacht = opties.get("verwachte_taal", "nl")
    if verwacht == "nl" and any(w["nl"] < NL_DREMPEL for w in v):
        blokkades.add("taal")
    if not cues:
        blokkades.add("structuur")
    totaal = max(len(cues), 1)
    return {
        "cues": len(cues), **info, "regels": regels, "blokkades": sorted(blokkades), "ok": not blokkades,
        "zacht": {code: {"aantal": int(n), "aandeel": round(n / totaal, 4)} for code, n in zacht.items()},
        "tags_verwijderd": opgeschoond, "vensters": v, **_samenvatting(v),
    }


def naar_srt(cues: list[Cue]) -> str:
    """Normaliseert naar SRT (in het geheugen: de werker schrijft geen bestanden)."""
    def tijd(ms: int) -> str:
        return f"{ms // 3600000:02}:{ms // 60000 % 60:02}:{ms // 1000 % 60:02},{ms % 1000:03}"

    return "".join(f"{i}\n{tijd(c.begin_ms)} --> {tijd(c.eind_ms)}\n{schoon(c.tekst)[0]}\n\n" for i, c in enumerate(cues, 1))


def naar_ass(cues: list[Cue]) -> str:
    import pysubs2

    bestand = pysubs2.SSAFile()
    bestand.events = [pysubs2.SSAEvent(start=c.begin_ms, end=c.eind_ms, text=schoon(c.tekst)[0].replace("\n", "\\N")) for c in cues]
    return bestand.to_string("ass")


OPTIES = {"verwachte_taal": str, "mediaduur_s": (int, float), **{k: (int, float) for k in STANDAARD}, "max_tekens": int, "max_regels": int}
LIMIETEN = {"max_tekens": lambda w: 1 <= w <= 200, "max_regels": lambda w: 1 <= w <= 10}  # gehele getallen: ze sturen range()


def geldige_opties(opties: dict) -> bool:
    return all(
        k in OPTIES and isinstance(w, OPTIES[k]) and not isinstance(w, bool)
        and (1 <= len(w) <= 8 if k == "verwachte_taal" else LIMIETEN[k](w) if k in LIMIETEN else 0 < w < 1e6)
        for k, w in opties.items()
    )


def voer_uit(taak: str, verzoek: dict) -> dict:
    """Voor de socketdienst; gooit OndertitelFout met een vaste code."""
    if taak == "subtitle.inventory":
        return inventaris(verzoek["bron"])
    return qc(verzoek["bron"], {k: v for k, v in verzoek.items() if k not in {"taak", "bron"}})


def tekstbestand(pad: str) -> bool:
    return Path(pad).suffix.lower() in TEKST_FORMATEN
