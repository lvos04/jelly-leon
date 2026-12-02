"""Ondertitelsync met veiligheidstoetsen (B03-042, BOUWPLAN F3.3.6): taaktype `subtitle.sync`, de enige syncmeter van B03.

Alleen lezen van media en origineel. De spraakreeks per audiospoor (webrtcvad modus 3, 10 ms, zoals `ffsubsync --vad
webrtc`) komt voor alle sporen samen uit één eigen ffmpeg-pas naar een pijp en staat daarna als `.npz` (sleutel `speech`, direct bruikbaar
als ffsubsync-referentie) onder `/cache/jelly-leon/speech/<bestandssleutel>/`; een volgende bronkandidaat leest 0 bytes media.
ffsubsync krijgt nooit het origineel of een mediapad: alleen die `.npz` en een met de begrensde lezer van B03-041
genormaliseerde SRT in de cache (ReDoS: de eigen parsers van ffsubsync zien geen ruwe invoer). Een uitkomst
`gesynchroniseerd` geeft een nieuwe kopie onder `/cache/jelly-leon/sync/`; het origineel blijft byte-gelijk.

Uitkomsten (nooit gepubliceerd behalve `gesynchroniseerd`, en ook die pas na S-G3-08):
- `geweigerd` vóór de start: spoor zonder spraak (`zxx`, M&E, commentaar) of geen bruikbaar dialoogspoor;
- `niet_te_synchroniseren`: minder dan 20 cues, minder dan 60 s spraak, of een score van ten hoogste 0;
- `andere_versie`: verschuiving boven 60 s, of de rest per venster van 5 min wijkt onregelmatig meer dan 300 ms af;
- `te_beoordelen`: één sprong in de rest per venster (`vermoedelijke_knip`) of dialoogsporen die meer dan 100 ms verschillen.
"""

import hashlib
import json
import os
import re
import threading
import time
from pathlib import Path

from . import bestandspas, ondertitel, opdrachten
from .bestandspas import PasFout

SPRAAK = Path("/cache/jelly-leon/speech")
KOPIE = Path("/cache/jelly-leon/sync")
VERSIE = 1
RATE = 100  # monsters per seconde, gelijk aan ffsubsync (SAMPLE_RATE)
VAD_FRAME = 320  # 10 ms mono s16 op 16 kHz
VAD_MODUS = 3  # gelijk aan ffsubsync --vad webrtc
MIN_CUES = 20
MIN_SPRAAK_S = 60.0
MAX_VERSCHUIVING_S = 60
# Zoekbereik gelijk aan de maximale verschuiving; een groter bereik gaf op ToS een schijnmatch op 125 s.
ZOEK_S = 60
SPRAAKAANDEEL = 0.3  # een spoor met minder dan 30 % van de spraak van het beste spoor is geen dialoogspoor
MARGE_FACTOR = 1.2  # een framerate-factor alleen bij een score van minstens 1,2 x die zonder factor (ontwikkelset ToS)
KRUIS_MS = 100
VENSTER_S = 300
VENSTER_MARGE_S = 60
VENSTER_MIN_CUES = 5
REST_MS = 300
MIN_CONTRAST = 0.15  # ToS-ontwikkelset: dialoogsporen 0,23-0,27, M&E-val 0,08
VENSTER_VERHOUDING = 0.7  # piek op rest 0 haalt >= 70 % van de beste piek: vlak venster, rest telt als 0 (ToS-ontwikkelset: laagste goede 0,757)
MAX_SPOREN = 4
GEEN_SPRAAK = re.compile(r"m\s*&\s*e|music\s*(?:&|and|\+)\s*(?:effects|fx)|commentar|commentaar|no.dialog", re.IGNORECASE)
LOG = {naam: re.compile(rf"{patroon}:\s*(-?[\d.]+)") for naam, patroon in
       (("score", "score"), ("offset", "offset seconds"), ("factor", "framerate scale factor"))}


def _np():
    import numpy  # in de vastgezette interpreter (requirements.lock); in de tests uit requirements-dev

    return numpy


def maak_vad():
    import webrtcvad

    return webrtcvad.Vad(VAD_MODUS)


class Spraakreeks:
    """Verweven 16 kHz-pcm (één kanaal per spoor) in blokken naar één waarde per 10 ms per spoor (1 = spraak), zoals de
    webrtc-detector van ffsubsync."""

    def __init__(self, vads: list) -> None:
        self.vads, self.rest, self.bits = vads, b"", [bytearray() for _ in vads]

    def voeg_toe(self, blok: bytes) -> None:
        stap = VAD_FRAME * len(self.vads)
        data = self.rest + blok
        einde = len(data) - len(data) % stap
        if einde:
            kanalen = _np().frombuffer(data[:einde], dtype="<i2").reshape(-1, len(self.vads))
            for k, (vad, bits) in enumerate(zip(self.vads, self.bits, strict=True)):
                spoor = kanalen[:, k].tobytes()
                bits.extend(vad.is_speech(spoor[i:i + VAD_FRAME], 16000) for i in range(0, len(spoor), VAD_FRAME))
        self.rest = data[einde:]


# --- opslag in de eigen cache ------------------------------------------------------------------------------------------

def _schrijf(map_: Path, naam: str, data: bytes) -> None:
    """Atomair en zonder koppeling (0600, map 0700), nooit in of onder de mediamap."""
    bestandspas.controleer_cachemap(map_)
    try:
        map_.mkdir(mode=0o700, parents=True, exist_ok=True)
        tijdelijk = map_ / f".{naam}.{os.getpid()}.{threading.get_ident()}"
        fd = os.open(tijdelijk, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, "wb") as bestand:
            bestand.write(data)
        os.replace(tijdelijk, map_ / naam)
    except OSError as fout:
        raise PasFout("storage_unavailable") from fout


def _npz(reeks) -> bytes:
    import io

    buffer = io.BytesIO()
    _np().savez_compressed(buffer, speech=reeks.astype("float32"))
    return buffer.getvalue()


def _lees_npz(pad: Path):
    try:
        if pad.is_symlink():
            return None
        with _np().load(pad, allow_pickle=False) as data:
            return data["speech"]
    except (OSError, ValueError, KeyError):
        return None


def _spoornaam(spoor: dict, afdruk: dict) -> str:
    """Met de vingerafdruk in de naam: een vervangen mediabestand hergebruikt nooit een oude spraakreeks."""
    return f"{afdruk['grootte']}-{afdruk['mtime_ns']}-" + re.sub(r"[^a-z0-9_.-]", "_", spoor["spoorsleutel"].lower()) + ".npz"


def sporen(taken, bron: str, map_: Path, afdruk: dict, gelezen: dict) -> list[dict]:
    """Audiosporen (index, taal, titelcontrole, spoorsleutel); uit `sporen.json` in de spraakmap als de vingerafdruk klopt."""
    lijst = map_ / "sporen.json"
    try:
        if not lijst.is_symlink():
            invoer = json.loads(lijst.read_text(encoding="utf-8"))
            if invoer.get("versie") == VERSIE and {k: invoer.get(k) for k in afdruk} == afdruk:
                return invoer["sporen"]
    except (OSError, ValueError, AttributeError):
        pass
    meting, uit, _, _ = bestandspas.draai(taken, opdrachten.bouw_sporenvraag(bron))
    gelezen["ffprobe"] = meting["rchar"]
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    try:
        alle = json.loads(uit)["streams"] if meting["exitcode"] == 0 else None
        audio = [s for s in alle if s.get("codec_type") == "audio"]
    except (ValueError, KeyError, TypeError) as fout:
        raise PasFout("media_decode_failed", "sporen_onleesbaar") from fout
    if alle is None:
        raise PasFout("media_decode_failed", "sporen_onleesbaar")
    uitkomst = []
    for volgnummer, spoor in enumerate(audio):
        tags = spoor.get("tags") or {}
        taal = str(tags.get("language") or "und").lower()
        zonder = taal == "zxx" or bool(GEEN_SPRAAK.search(str(tags.get("title") or "")))
        uitkomst.append({"audiospoor": volgnummer, "index": spoor["index"], "taal": taal, "spoorsleutel": bestandspas.spoorsleutel(spoor),
                         "uitgesloten": "spoor_zonder_spraak" if zonder else None})
    _schrijf(map_, "sporen.json", json.dumps({"versie": VERSIE, **afdruk, "sporen": uitkomst}).encode())
    return uitkomst


def spraak(taken, bron: str, sporen_: list[dict], map_: Path, afdruk: dict, gelezen: dict, vad_maker) -> dict:
    """De spraakreeks per spoor: uit de `.npz` (0 bytes media), en voor de rest samen in één ffmpeg-pas naar een pijp."""
    reeksen = {s["spoorsleutel"]: r for s in sporen_ if (r := _lees_npz(map_ / _spoornaam(s, afdruk))) is not None}
    nieuw = [s for s in sporen_ if s["spoorsleutel"] not in reeksen]
    if not nieuw:
        return reeksen
    reeksmaker = Spraakreeks([vad_maker() for _ in nieuw])
    opdracht = opdrachten.bouw_spraakpas(bron, [s["index"] for s in nieuw])
    meting, _, _, _ = bestandspas.draai(taken, opdracht, pcm=reeksmaker.voeg_toe)
    gelezen["ffmpeg"] = meting["rchar"]
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    if meting["exitcode"] != 0 or not reeksmaker.bits[0]:
        raise PasFout("media_decode_failed", "decodeerfout" if meting["exitcode"] else "geen_audio_gedecodeerd")
    for spoor, bits in zip(nieuw, reeksmaker.bits, strict=True):
        reeks = _np().frombuffer(bytes(bits), dtype="uint8").astype("float32")
        _schrijf(map_, _spoornaam(spoor, afdruk), _npz(reeks))
        reeksen[spoor["spoorsleutel"]] = reeks
    return reeksen


# --- uitlijnen ---------------------------------------------------------------------------------------------------------

def lijn_uit(taken, npz: Path, srt: Path, vast: bool) -> dict:
    """ffsubsync met de `.npz` als referentie en de genormaliseerde SRT; score, verschuiving en factor uit het logboek."""
    opdracht = opdrachten.bouw_opdracht("ffsubsync", str(npz), "-i", str(srt), "--max-offset-seconds", str(ZOEK_S),
                                        *(["--no-fix-framerate"] if vast else []))
    meting, uit, log, _ = bestandspas.draai(taken, opdracht)
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    tekst = log.decode("utf-8", "replace")
    waarden = {naam: float(m[1]) for naam, patroon in LOG.items() if (m := patroon.search(tekst))}
    if "score" not in waarden or "offset" not in waarden:
        # ffsubsync stopt zonder uitlijning (bijv. geen spraak): dat is geen bewijs van sync (exitcode 0 telt nooit, F3.3.6 punt 8).
        return {"score": 0.0, "offset_ms": 0, "factor": 1.0, "uit": b""}
    return {"score": waarden["score"], "offset_ms": round(waarden["offset"] * 1000), "factor": waarden.get("factor", 1.0), "uit": uit}


def beste_uitlijning(taken, npz: Path, srt: Path) -> dict:
    """Met factor alleen als die bij een bekend paar hoort (ffsubsync probeert alleen die) en duidelijk beter scoort dan zonder."""
    vrij = lijn_uit(taken, npz, srt, vast=False)
    if abs(vrij["factor"] - 1.0) < 0.0005:
        return vrij
    vast = lijn_uit(taken, npz, srt, vast=True)
    return vrij if vrij["score"] > 0 and vrij["score"] >= MARGE_FACTOR * max(vast["score"], 0.0) else vast


def reeks_uit_cues(cues: list, lengte: int):
    np = _np()
    reeks = np.zeros(lengte, dtype="float32")
    for cue in cues:
        reeks[max(cue.begin_ms // 10, 0):max(min(cue.eind_ms // 10, lengte), 0)] = 1.0
    return reeks


def contrast(ref, cues: list) -> float:
    """Aandeel spraak binnen de cues min het aandeel erbuiten; los van de hoeveelheid ruis die de VAD als spraak telt."""
    sub = reeks_uit_cues(cues, len(ref)) > 0
    if sub.all() or not sub.any():
        return 0.0
    return round(float(ref[sub].mean() - ref[~sub].mean()), 3)


def vensters(ref, cues: list) -> list[dict]:
    """De lokale rest per venster van 5 min na de sync: de beste extra verschuiving binnen ±60 s (kruiscorrelatie van de
    cues met de spraakreeks min haar venstergemiddelde, zodat ruis die de VAD als spraak telt geen voorkeur geeft)."""
    np = _np()
    sub = reeks_uit_cues(cues, len(ref)).astype("float64")
    marge, breedte, uit = VENSTER_MARGE_S * RATE, VENSTER_S * RATE, []
    for van in range(0, len(ref), breedte):
        tot = min(van + breedte, len(ref))
        binnen = [c for c in cues if van <= c.begin_ms // 10 < tot]
        if len(binnen) < VENSTER_MIN_CUES or tot - van < 60 * RATE:
            continue
        r_van, r_tot = max(van - marge, 0), min(tot + marge, len(ref))
        r = ref[r_van:r_tot].astype("float64")
        r -= r.mean()
        s = sub[van:tot]
        n = len(r) + len(s)
        corr = np.fft.irfft(np.fft.rfft(r, n) * np.conj(np.fft.rfft(s, n)), n)[: len(r) - len(s) + 1]
        nul, beste = van - r_van, int(np.argmax(corr))
        uit.append({"van_s": van // RATE, "cues": len(binnen), "rest_ms": (beste - nul) * 10,
                    "verhouding": round(float(corr[nul] / corr[beste]), 3) if corr[beste] > 0 else None})
    return uit


def effectieve_rest(v: list[dict]) -> list[int]:
    vlak = [abs(w["rest_ms"]) > REST_MS and w["verhouding"] is not None and w["verhouding"] >= VENSTER_VERHOUDING for w in v]
    return [0 if z else w["rest_ms"] for w, z in zip(v, vlak, strict=True)]


def oordeel_vensters(v: list[dict]) -> str | None:
    """None bij een rest binnen 300 ms; `vermoedelijke_knip` bij één sprong (twee aaneengesloten, elk vlakke delen); anders
    `andere_versie`. Een venster met een verre piek die nauwelijks beter is dan rest 0 (verhouding >= 0,7) telt als rest 0:
    muziek en effecten die de VAD als spraak telt, geven anders schijnpieken."""
    rest = effectieve_rest(v)
    if not rest or max(rest) - min(rest) <= REST_MS:
        return None
    for k in range(1, len(rest)):
        if max(rest[:k]) - min(rest[:k]) <= REST_MS and max(rest[k:]) - min(rest[k:]) <= REST_MS:
            return "vermoedelijke_knip"
    return "andere_versie"


# --- de taak -----------------------------------------------------------------------------------------------------------

def _klaar(uitkomst: str, reden: str | None, begin: float, gelezen: dict, **rest) -> dict:
    gelezen["totaal"] = sum(v for k, v in gelezen.items() if k != "totaal")
    return {"uitkomst": uitkomst, "reden": reden, **rest, "gelezen_bytes": gelezen, "duur_s": round(time.monotonic() - begin, 3)}


def voer_uit(taken, verzoek: dict, spraakmap: Path | None = None, kopiemap: Path | None = None, vad_maker=None) -> dict:
    begin, gelezen = time.monotonic(), {}
    spraakmap, kopiemap, vad_maker = spraakmap or SPRAAK, kopiemap or KOPIE, vad_maker or maak_vad
    bron, pad_sub = verzoek["bron"], verzoek["ondertitel"]
    origineel = ondertitel.lees_bytes(pad_sub)  # OndertitelFout: not_found, te groot, geen gewoon bestand
    voor = hashlib.sha256(origineel).hexdigest()
    cues, info = ondertitel.lees(origineel)  # begrensde lezer van B03-041; WebVTT geeft validation_error (E-002)
    # Lege cues laat ffsubsync weg; zonder hen blijft het aantal vergelijkbaar (uitvoer_onvolledig).
    cues = sorted((c for c in cues if c.eind_ms > c.begin_ms and c.tekst.strip()), key=lambda c: c.begin_ms)
    basis = {"cues": len(cues), "formaat": info["formaat"]}
    if len(cues) < MIN_CUES:
        return _klaar("niet_te_synchroniseren", "te_weinig_cues", begin, gelezen, **basis)
    try:
        afdruk = bestandspas.vingerafdruk(bron)
    except FileNotFoundError as fout:
        raise PasFout("not_found") from fout
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    map_ = spraakmap / bestandspas.sleutel(bron)
    alle = sporen(taken, bron, map_, afdruk, gelezen)
    gevraagd = verzoek.get("audiospoor")
    if not alle or (gevraagd is not None and all(s["audiospoor"] != gevraagd for s in alle)):
        return _klaar("niet_te_synchroniseren", "geen_audio", begin, gelezen, **basis)
    spraakbaar = [s for s in alle if not s["uitgesloten"]][:MAX_SPOREN]
    if not spraakbaar or any(s["audiospoor"] == gevraagd and s["uitgesloten"] for s in alle):
        return _klaar("geweigerd", "spoor_zonder_spraak", begin, gelezen, **basis)
    # Het spraakaandeel geldt tegen het beste spoor van het bestand, ook als er één spoor gevraagd is (M&E getagd als eng).
    reeksen = spraak(taken, bron, spraakbaar, map_, afdruk, gelezen, vad_maker)
    if bestandspas.vingerafdruk(bron) != afdruk:
        raise PasFout("media_changed")
    spraak_s = {k: float(r.sum()) / RATE for k, r in reeksen.items()}
    beste_spraak = max(spraak_s.values())
    kandidaten = [s for s in spraakbaar if spraak_s[s["spoorsleutel"]] >= SPRAAKAANDEEL * beste_spraak]
    if gevraagd is not None and all(s["audiospoor"] != gevraagd for s in kandidaten):
        return _klaar("geweigerd", "spoor_zonder_spraak", begin, gelezen, **basis,
                      spraak_s={str(s["audiospoor"]): round(spraak_s[s["spoorsleutel"]], 2) for s in spraakbaar})
    # Voorkeur: het gevraagde spoor, dan de taal van de bron (optioneel veld `taal`), dan de ffmpeg-volgorde.
    taal = verzoek.get("taal")
    kandidaten.sort(key=lambda s: (s["audiospoor"] != gevraagd, not (taal and s["taal"][:2] == taal[:2]), s["audiospoor"]))
    if spraak_s[kandidaten[0]["spoorsleutel"]] < MIN_SPRAAK_S:
        return _klaar("niet_te_synchroniseren", "te_weinig_spraak", begin, gelezen, **basis,
                      spraak_s=round(spraak_s[kandidaten[0]["spoorsleutel"]], 2))

    # Alleen de genormaliseerde SRT (begrensde lezer, opgeschoonde tags) gaat naar ffsubsync; nooit het origineel.
    werk = kopiemap / ".werk"
    naam = f"{bestandspas.sleutel(pad_sub)}.{os.getpid()}.{threading.get_ident()}.srt"
    _schrijf(werk, naam, ondertitel.naar_srt(cues).encode("utf-8"))
    try:
        uitlijningen = []
        for s in kandidaten:
            npz = map_ / _spoornaam(s, afdruk)
            uitlijningen.append({**beste_uitlijning(taken, npz, werk / naam), "spoor": s})
    finally:
        (werk / naam).unlink(missing_ok=True)
    for u in uitlijningen:
        u["cues"] = ondertitel.lees_srt(u["uit"].decode("utf-8", "replace"))[0] if u["score"] > 0 else []
        u["contrast"] = contrast(reeksen[u["spoor"]["spoorsleutel"]], u["cues"]) if u["cues"] else None
    # Een M&E-spoor zonder titel scoort bij ffsubsync soms hoger dan de dialoog (ToS-ontwikkelset: 11 958 tegen 10 436);
    # de keuze en de dialoogtoets gaan daarom op het contrast: spraak binnen de cues min spraak erbuiten.
    dialoog = [u for u in uitlijningen if u["score"] > 0 and (u["contrast"] or 0) >= MIN_CONTRAST]
    winnaar = uitlijningen[0] if gevraagd is not None else max(uitlijningen, key=lambda u: (u["contrast"] or -1, u["score"]))
    meting = {**basis, "spoor": winnaar["spoor"]["spoorsleutel"], "score": round(winnaar["score"], 1), "offset_ms": winnaar["offset_ms"],
              "factor": round(winnaar["factor"], 6), "spraak_s": round(spraak_s[winnaar["spoor"]["spoorsleutel"]], 2),
              "contrast": winnaar["contrast"],
              "sporen": [{"spoor": u["spoor"]["spoorsleutel"], "score": round(u["score"], 1), "offset_ms": u["offset_ms"],
                          "contrast": u["contrast"]} for u in uitlijningen]}
    if winnaar["score"] <= 0:
        return _klaar("niet_te_synchroniseren", "score_niet_positief", begin, gelezen, **meting)
    if abs(winnaar["offset_ms"]) > MAX_VERSCHUIVING_S * 1000:
        return _klaar("andere_versie", "verschuiving_te_groot", begin, gelezen, **meting)
    if winnaar not in dialoog:
        if gevraagd is not None and dialoog:
            return _klaar("geweigerd", "spoor_zonder_spraak", begin, gelezen, **meting)  # een ander spoor draagt de dialoog
        return _klaar("niet_te_synchroniseren", "geen_dialoog_bij_cues", begin, gelezen, **meting)
    gesynct = winnaar["cues"]
    if len(gesynct) != len(cues):
        return _klaar("niet_te_synchroniseren", "uitvoer_onvolledig", begin, gelezen, **meting)
    v = vensters(reeksen[winnaar["spoor"]["spoorsleutel"]], gesynct)
    meting.update(vensters=v, rest_ms=max(map(abs, effectieve_rest(v)), default=None))
    if (venster := oordeel_vensters(v)) == "andere_versie":
        return _klaar("andere_versie", "vensters_wijken_af", begin, gelezen, **meting)
    if venster:
        return _klaar("te_beoordelen", venster, begin, gelezen, **meting)
    if any(abs(u["offset_ms"] - winnaar["offset_ms"]) > KRUIS_MS for u in dialoog):
        return _klaar("te_beoordelen", "kruiscontrole", begin, gelezen, **meting)
    if hashlib.sha256(ondertitel.lees_bytes(pad_sub)).hexdigest() != voor:
        raise PasFout("media_changed")  # het origineel veranderde tijdens de taak: geen kopie
    kopie = ondertitel.naar_srt(gesynct).encode("utf-8")
    doel = kopiemap / bestandspas.sleutel(bron)
    _schrijf(doel, f"{bestandspas.sleutel(pad_sub)}.srt", kopie)
    return _klaar("gesynchroniseerd", None, begin, gelezen, **meting,
                  kopie={"sleutel": bestandspas.sleutel(pad_sub), "sha256": hashlib.sha256(kopie).hexdigest(), "bytes": len(kopie)})
