"""Bestandspas en featurecache (ADR-0017 punten 4, 5 en 6; S-G1-34).

Eén leespas per bestand maakt de audiokenmerken voor F3, F4 en F6: chromaprint, een 16 kHz-spraakkaart met VAD
(webrtcvad), silencedetect, astats en ebur128, en de cues van elk tekstondertitelspoor. ffmpeg schrijft alleen naar
`-f null -` en naar pijpen; de spraakkaart maakt de werker zelf. Het resultaat staat in een weggooibare cache onder
`/cache/jelly-leon/bestandspas/`: de bestandsnaam is de sha256 van het pad, de inhoud geldt alleen voor de vastgelegde
vingerafdruk (grootte, mtime en kop-hash). Een opvraging leest alleen `stat` en dus 0 bytes van de media; een
ontbrekende, beschadigde of verouderde invoer betekent opnieuw rekenen, nooit een fout. De cache bevat geen pad, geen
titel en geen gebruikersgegevens.
"""

import base64
import hashlib
import json
import os
import re
import threading
import time
from pathlib import Path

from . import opdrachten

CACHE = Path("/cache/jelly-leon/bestandspas")
MEDIA = Path("/media")
VERSIE = 3  # 3: spoorsleutel en machinevertalingvlag per cuespoor (S-G3-22); 2: snelheidsvarianten (S-G2-42)
KOP_BYTES = 4096  # kop-hash: containerkop (bij MKV met de willekeurige SegmentUID); klein, want hij telt mee in de 1,1 x
AFNEMERS = frozenset({"F3", "F4", "F6"})
VAD_FRAME = 960  # 30 ms mono s16 op 16 kHz
VAD_MODUS = 2
MAX_PIJP = 32 * 1024 * 1024  # per bijpijp (stderr, chromaprint, één ondertitelspoor); daarboven afgekapt
STIL_GRENS = 120.0  # zoveel seconden zonder voortgang (buiten een pauze) is een hangende tool
MAX_CACHEBESTAND = 64 * 1024 * 1024


class PasFout(Exception):  # noqa: N818 - Nederlandse naam, zoals de rest van de werker
    """Een taakfout met een vaste code (en eventueel een vaste reden); nooit een pad of melding."""

    def __init__(self, code: str, reden: str | None = None) -> None:
        super().__init__(code)
        self.code = code
        self.reden = reden


def sleutel(pad: str) -> str:
    """De naam van de cache-invoer: sha256 van het pad (UTF-8). De plugin rekent hem op dezelfde manier uit."""
    return hashlib.sha256(pad.encode("utf-8")).hexdigest()


def vingerafdruk(pad: str) -> dict[str, int]:
    info = os.stat(pad)
    return {"grootte": info.st_size, "mtime_ns": info.st_mtime_ns}


def kop_hash(pad: str) -> tuple[str, int]:
    with open(pad, "rb") as bestand:
        kop = bestand.read(KOP_BYTES)
    return hashlib.sha256(kop).hexdigest(), len(kop)


def controleer_cachemap(map_: Path) -> None:
    """De cache ligt nooit in of onder de mediamap, ook niet via een koppeling (HARDE EIS: media alleen lezen)."""
    echt = Path(os.path.realpath(map_))
    media = Path(os.path.realpath(MEDIA))
    if echt == media or media in echt.parents or map_.is_symlink():
        raise PasFout("validation_error", "uitvoer_in_mediamap")


def lees_cache(pad: str, map_: Path = CACHE, versie: int = VERSIE) -> dict | None:
    """De geldige invoer voor `pad`, of None (ontbreekt, beschadigd, andere versie of vingerafdruk). Leest 0 bytes media."""
    try:
        afdruk = vingerafdruk(pad)
        doel = map_ / f"{sleutel(pad)}.json"
        if doel.is_symlink() or doel.stat().st_size > MAX_CACHEBESTAND:
            return None
        invoer = json.loads(doel.read_text(encoding="utf-8"))
    except (OSError, ValueError, RecursionError):
        return None
    if not isinstance(invoer, dict) or invoer.get("versie") != versie or invoer.get("sleutel") != sleutel(pad):
        return None
    if {k: invoer.get(k) for k in afdruk} != afdruk or not isinstance(invoer.get("kenmerken"), dict):
        return None
    return invoer


def schrijf_cache(map_: Path, invoer: dict) -> None:
    """Atomair: een tijdelijk bestand (0600) in dezelfde map en dan hernoemen."""
    controleer_cachemap(map_)
    try:
        map_.mkdir(mode=0o700, parents=True, exist_ok=True)  # /cache/jelly-leon maakt verder niemand aan (S-G1-36)
        tijdelijk = map_ / f".{invoer['sleutel']}.{os.getpid()}.{threading.get_ident()}"
        fd = os.open(tijdelijk, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, "w", encoding="utf-8") as bestand:
            json.dump(invoer, bestand, ensure_ascii=False, separators=(",", ":"))
        os.replace(tijdelijk, map_ / f"{invoer['sleutel']}.json")
    except OSError as fout:
        raise PasFout("storage_unavailable") from fout


# --- uitvoer van ffmpeg lezen -------------------------------------------------------------------------------------------

def tijd_ass(waarde: str) -> float:
    uren, minuten, seconden = waarde.strip().split(":")
    return round(int(uren) * 3600 + int(minuten) * 60 + float(seconden), 3)


def lees_ass(tekst: str) -> list[list]:
    """Cues uit ASS: [begin_s, eind_s, stijl, tekst]. Alleen Dialogue-regels; de kop (ook Title:) blijft buiten de cache."""
    cues = []
    for regel in tekst.splitlines():
        if not regel.startswith("Dialogue:"):
            continue
        velden = regel[len("Dialogue:"):].split(",", 9)
        if len(velden) != 10:
            continue
        try:
            begin, eind = tijd_ass(velden[1]), tijd_ass(velden[2])
        except ValueError:
            continue
        inhoud = re.sub(r"\{[^}]*\}", "", velden[9]).replace("\\N", "\n").replace("\\n", "\n").strip()
        cues.append([begin, eind, velden[3].strip(), inhoud])
    return cues


def lees_logboek(tekst: str) -> dict:
    """silencedetect-, astats- en ebur128-uitvoer uit het logboek van ffmpeg (niveau info)."""
    stilte, begin = [], None
    for match in re.finditer(r"silence_(start|end): (-?[\d.]+)", tekst):
        if match[1] == "start":
            begin = float(match[2])
        elif begin is not None:
            stilte.append([round(max(begin, 0.0), 3), round(float(match[2]), 3)])
            begin = None
    if begin is not None:
        stilte.append([round(max(begin, 0.0), 3), None])  # stilte tot het einde
    astats = {}
    if "Overall" in tekst:
        for match in re.finditer(r"\] (RMS level dB|Peak level dB|Noise floor dB|Number of samples|DC offset|Crest factor|"
                                 r"Flat factor|Dynamic range): (-?[\w.]+)", tekst.split("Overall", 1)[1]):
            astats[match[1].lower().replace(" ", "_")] = getal(match[2])
    ebur128 = {}
    if "Summary:" in tekst:
        samenvatting = tekst.rsplit("Summary:", 1)[1]
        for naam, patroon in (("i_lufs", r"I:\s+(-?[\d.]+|-inf) LUFS"), ("lra_lu", r"LRA:\s+(-?[\d.]+) LU"),
                              ("true_peak_dbfs", r"Peak:\s+(-?[\d.]+|-inf) dBFS")):
            if match := re.search(patroon, samenvatting):
                ebur128[naam] = getal(match[1])
    fouten = len(re.findall(r"(?i)error while decoding|invalid data found|decoding error", tekst))
    return {"stilte": stilte, "astats": astats, "ebur128": ebur128, "decodeerfouten": fouten}


def getal(waarde: str) -> float | int | None:
    try:
        uitkomst = float(waarde)
    except ValueError:
        return None
    if uitkomst != uitkomst or uitkomst in (float("inf"), float("-inf")):
        return None
    return int(uitkomst) if uitkomst.is_integer() and "." not in waarde else uitkomst


def spoorsleutel(spoor: dict) -> str:
    """De stabiele sleutel van een ingebed spoor, gelijk aan StreamKey.Ingebed in de plugin (plan §10.12)."""
    tags = spoor.get("tags") or {}

    def veld(waarde) -> str:
        return str(waarde).lower().replace(":", "_") if waarde else "und"

    titel = hashlib.sha256(str(tags.get("title") or "").encode("utf-8")).hexdigest()[:12]
    return f"emb:{spoor['index']}:{veld(spoor.get('codec_name'))}:{veld(tags.get('language'))}:{int(spoor.get('channels') or 0)}:{titel}"


def maak_vad():
    import webrtcvad  # in de vastgezette interpreter (requirements.lock); de tests geven een eigen detector

    return webrtcvad.Vad(VAD_MODUS)


class Spraakkaart:
    """Leest 16 kHz-mono-pcm in blokken en houdt per frame van 30 ms één bit bij (1 = spraak)."""

    def __init__(self, vad) -> None:
        self.vad = vad
        self.rest = b""
        self.bits = bytearray()
        self.frames = 0
        self.spraak = 0

    def voeg_toe(self, blok: bytes) -> None:
        data = self.rest + blok
        einde = len(data) - len(data) % VAD_FRAME
        for start in range(0, einde, VAD_FRAME):
            if self.frames % 8 == 0:
                self.bits.append(0)
            if self.vad.is_speech(data[start:start + VAD_FRAME], 16000):
                self.bits[-1] |= 0x80 >> (self.frames % 8)
                self.spraak += 1
            self.frames += 1
        self.rest = data[einde:]

    def uitkomst(self) -> dict:
        return {"frame_ms": 30, "frames": self.frames, "spraak_frames": self.spraak,
                "bits": base64.b64encode(bytes(self.bits)).decode("ascii")}


def lees_pijp(bron, doel: list, teller: list) -> None:
    """Leest een bijpijp tot het einde (zodat ffmpeg nooit vastloopt) en bewaart hooguit MAX_PIJP bytes."""
    with bron:
        while blok := bron.read(65536):
            teller[0] += len(blok)
            if sum(map(len, doel)) < MAX_PIJP:
                doel.append(blok)


# --- de pas zelf --------------------------------------------------------------------------------------------------------

def draai(taken, opdracht: list[str], pcm=None) -> tuple[dict, bytes, bytes, list[bytes]]:
    """Start `opdracht` achter de meter. Geeft (meting, stdout of b"", stderr, bijpijpen vanaf pipe:3)."""
    aantal_bij = sum(1 for a in opdracht if a.startswith("pipe:") and a != "pipe:1")
    meetlees, meetschrijf = os.pipe()
    pijpen = [os.pipe() for _ in range(aantal_bij)]
    # De bijpijpen houden in de meter en ffmpeg hun nummer (pass_fds); elke pipe:N behalve pipe:1 krijgt, op volgorde,
    # het echte nummer van zijn schrijfkant.
    vrij = [schrijf for _, schrijf in pijpen]
    volgorde = iter(vrij)
    opdracht = [f"pipe:{next(volgorde)}" if a.startswith("pipe:") and a != "pipe:1" else a for a in opdracht]
    meter = [str(opdrachten.PYTHON), "-IB", str(Path(__file__).with_name("meter.py")), str(meetschrijf), *opdracht]
    try:
        proces = taken.start(meter, pass_fds=(meetschrijf, *vrij))
    finally:
        for fd in (meetschrijf, *vrij):
            os.close(fd)
    teller = [0]
    stderr: list[bytes] = []
    bij = [[] for _ in pijpen]
    lezers = [threading.Thread(target=lees_pijp, args=(proces.stderr, stderr, teller), daemon=True)]
    lezers += [threading.Thread(target=lees_pijp, args=(os.fdopen(lees, "rb"), bij[i], teller), daemon=True)
               for i, (lees, _) in enumerate(pijpen)]
    uit: list[bytes] = []
    if pcm is None:
        lezers.append(threading.Thread(target=lees_pijp, args=(proces.stdout, uit, teller), daemon=True))
    else:
        def lees_pcm() -> None:
            with proces.stdout:
                while blok := proces.stdout.read(VAD_FRAME * 64):
                    teller[0] += len(blok)
                    pcm(blok)
        lezers.append(threading.Thread(target=lees_pcm, daemon=True))
    for lezer in lezers:
        lezer.start()
    meting_bron = os.fdopen(meetlees, "rb")
    try:
        vorige, stil_sinds, gestopt = -1, time.monotonic(), False
        while proces.poll() is None:
            time.sleep(0.2)
            if taken.gepauzeerd or teller[0] != vorige:
                vorige, stil_sinds = teller[0], time.monotonic()
            elif time.monotonic() - stil_sinds > STIL_GRENS:
                gestopt = True
                taken.stop(proces)
        for lezer in lezers:
            lezer.join()
        meting_tekst = meting_bron.read(4096)
    finally:
        meting_bron.close()
        taken.einde(proces)
    if gestopt:
        raise PasFout("media_decode_failed", "geen_voortgang")
    try:
        meting = json.loads(meting_tekst)
    except ValueError as fout:
        raise PasFout("media_decode_failed", "tool_gestopt") from fout
    return meting, b"".join(uit), b"".join(stderr), [b"".join(d) for d in bij]


def bereken(taken, bron: str, audiokeuze: int, vad_maker=maak_vad) -> tuple[dict, dict]:
    """De kenmerken van `bron` en de gelezen bytes per tool."""
    meting, uit, _, _ = draai(taken, opdrachten.bouw_sporenvraag(bron))
    gelezen = {"ffprobe": meting["rchar"]}
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    if meting["exitcode"] != 0:
        raise PasFout("media_decode_failed", "sporen_onleesbaar")
    try:
        sporen = json.loads(uit)["streams"]
    except (ValueError, KeyError, TypeError) as fout:
        raise PasFout("media_decode_failed", "sporen_onleesbaar") from fout
    audio = [s for s in sporen if s.get("codec_type") == "audio"]
    tekst = [s for s in sporen if s.get("codec_type") == "subtitle" and s.get("codec_name") in opdrachten.TEKSTCODECS]
    tekst = tekst[:opdrachten.MAX_TEKSTSPOREN]
    gekozen = audio[audiokeuze] if audiokeuze < len(audio) else None
    kenmerken: dict = {"audio": None, "cues": [], "beeld": None,
                       "sporen": {"audio": len(audio), "tekstondertitels": len(tekst)}}
    if gekozen is None and not tekst:
        return kenmerken, gelezen
    kaart = Spraakkaart(vad_maker()) if gekozen is not None else None
    opdracht = opdrachten.bouw_bestandspas(bron, gekozen["index"] if gekozen else None, [s["index"] for s in tekst])
    meting, _, logboek, bij = draai(taken, opdracht, pcm=kaart.voeg_toe if kaart else None)
    gelezen["ffmpeg"] = meting["rchar"]
    log = logboek.decode("utf-8", "replace")
    if meting["exitcode"] == 127:
        raise PasFout("dependency_unavailable")
    if meting["exitcode"] != 0:
        raise PasFout("media_decode_failed", "decodeerfout")
    ass = bij[3:] if gekozen is not None else bij
    if gekozen is not None:
        if kaart.frames == 0:
            raise PasFout("media_decode_failed", "geen_audio_gedecodeerd")
        kenmerken["audio"] = {"spoor": gekozen["index"], "codec": gekozen.get("codec_name"),
                              "taal": (gekozen.get("tags") or {}).get("language"),
                              "spoorsleutel": spoorsleutel(gekozen),
                              "chromaprint": bij[0].decode("ascii", "replace").strip(),
                              "chromaprint_varianten": [{"factor": snelheid / 44100, "chromaprint": fp.decode("ascii", "replace").strip()}
                                                        for snelheid, fp in zip(opdrachten.SNELHEDEN, bij[1:3], strict=True)],
                              "spraak": kaart.uitkomst(),
                              **lees_logboek(log)}
    # De titel zelf blijft buiten de cache; alleen het F3-titeltoken van een machinevertaling wordt een vlag (nooit bewijs voor F6).
    def machine(spoor: dict) -> bool:
        return "machinevertaling" in str((spoor.get("tags") or {}).get("title") or "").lower()

    kenmerken["cues"] = [{"spoor": s["index"], "codec": s.get("codec_name"), "taal": (s.get("tags") or {}).get("language"),
                          "spoorsleutel": spoorsleutel(s), "machinevertaling": machine(s),
                          "cues": lees_ass(inhoud.decode("utf-8", "replace"))} for s, inhoud in zip(tekst, ass, strict=True)]
    return kenmerken, gelezen


def voer_uit(taken, verzoek: dict, map_: Path | None = None, vad_maker=None) -> dict:
    """De taak `bestandspas`: uit de cache (0 bytes media) of één nieuwe leespas. Gooit PasFout met een vaste code."""
    map_, vad_maker = map_ or CACHE, vad_maker or maak_vad
    bron, afnemer, audiokeuze = verzoek["bron"], verzoek["afnemer"], verzoek.get("audiospoor", 0)
    controleer_cachemap(map_)
    begin = time.monotonic()
    try:
        afdruk = vingerafdruk(bron)
    except FileNotFoundError as fout:
        raise PasFout("not_found") from fout
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    naam = sleutel(bron)
    bestaand = lees_cache(bron, map_)
    if bestaand is not None and bestaand.get("audiospoor") == audiokeuze:
        return {"sleutel": naam, "afnemer": afnemer, "uit_cache": True, "bestandsgrootte": afdruk["grootte"],
                "gelezen_bytes": {"totaal": 0}, "duur_s": round(time.monotonic() - begin, 3)}
    try:
        kop, kop_gelezen = kop_hash(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    kenmerken, gelezen = bereken(taken, bron, audiokeuze, vad_maker)
    gelezen["kop"] = kop_gelezen
    try:
        na = vingerafdruk(bron)
    except OSError as fout:
        raise PasFout("media_read_failed") from fout
    if na != afdruk:
        # Het bestand veranderde tijdens de pas: geen invoer, en een oude invoer telt al niet meer (andere vingerafdruk).
        raise PasFout("media_changed")
    schrijf_cache(map_, {"versie": VERSIE, "sleutel": naam, **afdruk, "kop_hash": kop, "kop_bytes": kop_gelezen,
                         "audiospoor": audiokeuze, "kenmerken": kenmerken})
    gelezen["totaal"] = sum(gelezen.values())
    return {"sleutel": naam, "afnemer": afnemer, "uit_cache": False, "bestandsgrootte": afdruk["grootte"],
            "gelezen_bytes": gelezen, "duur_s": round(time.monotonic() - begin, 3)}
