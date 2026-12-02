"""Vaste gereedschappen en uitvoerkanalen uit ADR-0017."""

import re
import subprocess
from pathlib import Path

FFMPEG_MAP = Path("/usr/lib/jellyfin-ffmpeg")
PYTHON = Path("/opt/jelly-leon/python/bin/python3")
VERSIEOPTIES = {"python": "--version", "ffmpeg": "-version", "ffprobe": "-version", "ffsubsync": "--version"}
# COLUMNS: ffsubsync logt via rich; met een brede regel blijven score en verschuiving op één regel (B03-042).
OMGEVING = {"PATH": f"{FFMPEG_MAP}:/usr/bin:/bin", "LC_ALL": "C", "OPENBLAS_NUM_THREADS": "1", "COLUMNS": "200"}
# Toegestane extra opties van ffsubsync (B03-042): zoekbereik 60 s en vaste framerate. Al het andere (-o, --serialize-speech,
# --make-test-case, --log-dir-path, ...) wordt geweigerd.
FFSUBSYNC_EXTRA = {(), ("--no-fix-framerate",), ("--max-offset-seconds", "60"), ("--max-offset-seconds", "60", "--no-fix-framerate")}


def bouw_opdracht(tool: str, *argumenten: str) -> list[str]:
    """Accepteer uitsluitend deze volledige opdrachtvormen. Alle media-uitvoer gaat naar stdout."""
    if tool not in VERSIEOPTIES:
        raise ValueError("onbekend gereedschap")
    if tool == "ffsubsync":
        programma = [str(PYTHON), "-IB", str(PYTHON.with_name("ffsubsync")), "--vad", "webrtc"]
    elif tool == "python":
        programma = [str(PYTHON), "-IB"]
    else:
        programma = [str(FFMPEG_MAP / tool)]
    if argumenten == (VERSIEOPTIES[tool],):
        return [*programma, *argumenten]
    match (tool, *argumenten):
        case ("ffmpeg", "-i", bron, "-f", formaat, doel) if Path(bron).is_absolute():
            if (formaat, doel) in {("null", "-"), ("s16le", "pipe:1")}:
                return [*programma, "-nostdin", "-protocol_whitelist", "file,pipe", *argumenten]
        case ("ffsubsync", bron, "-i", ondertitels, *extra) if all(Path(p).is_absolute() for p in (bron, ondertitels)) and (
            tuple(extra) in FFSUBSYNC_EXTRA
        ):
            # Eén expliciet ondertitelbestand: ffsubsync gebruikt stdout, zonder automatische detectie van buur-bestanden.
            return [*programma, *argumenten]
    raise ValueError("opdracht of uitvoer geweigerd")


# Bestandspas (ADR-0017 punt 4, S-G1-34): één ffprobe voor de sporen, daarna één ffmpeg die het bestand één keer leest.
TEKSTCODECS = frozenset({"subrip", "ass", "ssa", "mov_text", "webvtt", "text"})
MAX_TEKSTSPOREN = 8
EERSTE_SPOORPIJP = 6  # pipe:1 = 16 kHz-pcm, pipe:3-5 = chromaprint (gewoon, traag, snel), pipe:6 en verder = ASS
# Snelheidsvarianten van de chromaprint voor F6 (B03-072, M8): op 44,1 kHz gezet en dan met deze samplefrequentie
# gelabeld. 42295 maakt een PAL-versnelde aflevering (25/23,976) weer gewoon, 45982 de omgekeerde richting.
SNELHEDEN = (42295, 45982)
# Eén leespas: geen tweede lezing voor het schatten van de duur (mpegts leest anders het eind van het bestand) en een
# kleine probe (de sporenlijst staat in de kop of de PMT; de decoders vinden hun parameters in de eerste frames).
LEESZUINIG = ["-probesize", "65536", "-analyzeduration", "0", "-skip_estimate_duration_from_pts", "1"]
FP = "aformat=sample_fmts=s16:channel_layouts=stereo|mono"
STATS = "silencedetect=n=-50dB:d=0.5,astats=measure_perchannel=none:metadata=0,ebur128=peak=true:framelog=verbose"


def bouw_sporenvraag(bron: str) -> list[str]:
    """ffprobe naar stdout: index, soort, codec, kanalen, taal en titel van elk spoor.

    De titel dient alleen voor de stabiele spoorsleutel (plan §10.12) en komt als hash in de cache, nooit als tekst.

    Kleine leesblokken: ffprobe leest dan alleen de kop die het nodig heeft, niet een volle buffer van 32 KiB per stap.
    """
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffprobe"), "-v", "error", "-protocol_whitelist", "file", *LEESZUINIG,
            "-blocksize", "2048", "-show_entries",
            "stream=index,codec_type,codec_name,channels:stream_tags=language,title", "-of", "json", bron]


def bouw_bestandspas(bron: str, audio: int | None, tekstsporen: list[int]) -> list[str]:
    """ffmpeg met als enige uitvoer `-f null -` en pijpen: pcm (pipe:1), chromaprint (pipe:3, varianten 4 en 5), ASS (6+).

    Uitbreidingspunt F4 niveau 2 (niet gebouwd): beeldfilters op het videospoor komen als extra uitvoer naar een eigen
    pijp in deze zelfde opdracht, zodat het bestand ook dan maar één keer gelezen wordt.
    """
    sporen = [audio] if audio is not None else []
    if (not Path(bron).is_absolute() or len(tekstsporen) > MAX_TEKSTSPOREN
            or not all(type(i) is int and i >= 0 for i in [*sporen, *tekstsporen]) or not sporen + tekstsporen):
        raise ValueError("opdracht of uitvoer geweigerd")
    opdracht = [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "info",
                "-protocol_whitelist", "file,pipe", *LEESZUINIG, "-i", bron]
    if audio is not None:
        opdracht += [
            "-filter_complex",
            f"[0:{audio}]asplit=5[p][f][t][n][s];[p]aresample=16000,aformat=sample_fmts=s16:channel_layouts=mono[pcm];"
            f"[f]{FP}[fp];[t]aresample=44100,asetrate={SNELHEDEN[0]},{FP}[fpt];"
            f"[n]aresample=44100,asetrate={SNELHEDEN[1]},{FP}[fpn];[s]{STATS}[st]",
            "-map", "[pcm]", "-f", "s16le", "pipe:1",
            "-map", "[fp]", "-f", "chromaprint", "-fp_format", "base64", "pipe:3",
            "-map", "[fpt]", "-f", "chromaprint", "-fp_format", "base64", "pipe:4",
            "-map", "[fpn]", "-f", "chromaprint", "-fp_format", "base64", "pipe:5",
            "-map", "[st]", "-f", "null", "-",
        ]
    for nummer, spoor in enumerate(tekstsporen):
        opdracht += ["-map", f"0:{spoor}", "-c:s", "ass", "-f", "ass", f"pipe:{EERSTE_SPOORPIJP + nummer}"]
    return opdracht


def bouw_spraakpas(bron: str, indexen: list[int]) -> list[str]:
    """Eén pas voor de spraakreeks van subtitle.sync (B03-042): per audiospoor 16 kHz mono, samen als één kanaal per spoor
    (s16le, verweven) op pipe:1; geen andere uitvoer. Zo leest ook een bestand met meerdere sporen de media maar één keer."""
    if not Path(bron).is_absolute() or not indexen or any(type(i) is not int or i < 0 for i in indexen) or len(set(indexen)) != len(indexen):
        raise ValueError("opdracht of uitvoer geweigerd")
    filters = ";".join(f"[0:{i}]aresample=16000,aformat=sample_fmts=s16:channel_layouts=mono[a{n}]" for n, i in enumerate(indexen))
    if len(indexen) > 1:
        filters += ";" + "".join(f"[a{n}]" for n in range(len(indexen))) + f"amerge=inputs={len(indexen)}[a]"
    return [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "error",
            "-protocol_whitelist", "file,pipe", *LEESZUINIG, "-i", bron, "-filter_complex", filters,
            "-map", "[a]" if len(indexen) > 1 else "[a0]", "-f", "s16le", "pipe:1"]


# Beeldpas F6 (S-G2-44, BOUWPLAN F6.3.3 stap 4): kleine rgb24-beelden of scdet-regels naar stdout, nooit een bestand.
# Alleen de CPU (BG-35: decode op de UHD 770 pas na D08; de A310 nooit), dus geen -hwaccel.
BEELD_B, BEELD_H = 64, 36
# Tekstmasker voor tekst over beeld (S-G2-44, besluit 2026-11-30): grijs 256x144 min een opening (2x erosie, 2x dilatatie),
# dus alleen dunne heldere lijnen (letters) blijven over. Per beeld: rij 0-35 het 64x36-beeld (opgevuld tot 256 breed),
# rij 36-179 het masker als grijs in rgb24.
MASKER_B, MASKER_H = 256, 144
BEELD_BYTES = MASKER_B * (BEELD_H + MASKER_H) * 3


def _tijd(waarde: float) -> str:
    if type(waarde) not in (int, float) or not 0 <= waarde < 1e6:
        raise ValueError("opdracht of uitvoer geweigerd")
    return f"{waarde:.3f}"


def bouw_beeld(bron: str, van: float, duur: float | None, fps: int, sleutelbeelden: bool) -> list[str]:
    """Videospoor 0 vanaf `van` (s), `fps` beelden/s (start_time 0: beeld i hoort bij van + i/fps) (beeld en tekstmasker, rgb24) op pipe:1."""
    if not Path(bron).is_absolute() or fps not in (1, 2):
        raise ValueError("opdracht of uitvoer geweigerd")
    graaf = (f"[0:v:0]fps={fps}:start_time=0,split[k][g];[k]scale={BEELD_B}:{BEELD_H}:flags=area,format=rgb24,pad={MASKER_B}:{BEELD_H}[boven];"
             f"[g]scale={MASKER_B}:{MASKER_H}:flags=area,format=gray,split[g1][g2];[g2]erosion,erosion,dilation,dilation[open];"
             "[g1][open]blend=all_mode=subtract,format=rgb24[onder];[boven][onder]vstack")
    opdracht = [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "error",
                "-protocol_whitelist", "file,pipe", *(["-skip_frame", "nokey"] if sleutelbeelden else []),
                "-ss", _tijd(van), *(["-t", _tijd(duur)] if duur is not None else []), "-i", bron, "-an", "-sn",
                "-filter_complex", graaf, "-f", "rawvideo", "pipe:1"]
    return opdracht


def bouw_scenewissels(bron: str, van: float, duur: float) -> list[str]:
    """scdet op volle fps in [van, van + duur], met echte tijden (-copyts); de metadata gaat als tekst naar stdout."""
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "error",
            "-protocol_whitelist", "file,pipe", "-copyts", "-ss", _tijd(van), "-t", _tijd(duur), "-i", bron,
            "-map", "0:v:0", "-an", "-sn", "-vf", f"scale={BEELD_B}:{BEELD_H}:flags=area,scdet=threshold=10,metadata=mode=print:file=-",
            "-f", "null", "-"]


# Kwaliteitspas F4 (S-G3-11, B03-051): structuurprobe, staartcontrole en vensterdecode. Alleen lezen; alles naar stdout of -f null.
KWALITEIT_VENSTER_S = 10.0


def bouw_kwaliteit_probe(bron: str) -> list[str]:
    """ffprobe naar stdout: containerduur, formaatnaam en de sporen (index, soort, codec, taal). Foutregels op stderr."""
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffprobe"), "-v", "error", "-protocol_whitelist", "file", "-show_entries",
            "format=duration,format_name,start_time:stream=index,codec_type,codec_name,channels,channel_layout:stream_tags=language",
            "-of", "json", bron]


def bouw_kwaliteit_staart(bron: str, van: float) -> list[str]:
    """Pakkettijden vanaf `van` s tot het einde van wat er staat (`-read_intervals`): `stream_index,pts_time` per regel."""
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffprobe"), "-v", "error", "-protocol_whitelist", "file", "-read_intervals", f"{_tijd(van)}%",
            "-show_entries", "packet=stream_index,pts_time", "-of", "csv=p=0", bron]


def bouw_kwaliteit_venster(bron: str, van: float, duur: float = KWALITEIT_VENSTER_S) -> list[str]:
    """CPU-decode van één venster (standaard 10 s; de verificatierun 20 s) met één thread, alle video- en audiosporen.

    Alleen foutregels (met bronvoorvoegsel) op stderr.
    """
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "level+error",
            "-protocol_whitelist", "file,pipe", "-threads", "1", "-ss", _tijd(van), "-t", _tijd(duur),
            "-i", bron, "-map", "0:v?", "-map", "0:a?", "-f", "null", "-"]


# Niveau 2 (S-G3-12, B03-052): volledige CPU-decode in brokken van 10 min met audio- en beeldmetingen, plus de lokalisatie.
KWALITEIT_BROK_S = 600.0
KWALITEIT_LOK_S = 20.0
_AUDIO = ("[0:a:0]asplit=3[a1][a2][a3];[a1]silencedetect@hard=n=-90dB:d=0.5[s1];"
          "[a2]silencedetect@zacht=n=-50dB:d=0.5,astats@kanalen=measure_perchannel=RMS_level+Peak_level:measure_overall=none[s2];"
          "[a3]aresample=48000,asetnsamples=48000,astats@sec=metadata=1:reset=1:measure_perchannel=none:"
          "measure_overall=RMS_level+Peak_level,ametadata@secp=print[s3]")
_BEELD = "[0:v:0]scale=320:-2:flags=fast_bilinear,blackdetect@zwart=d=1:pix_th=0.10,freezedetect@stil=n=-60dB:d=2[v]"


def bouw_kwaliteit_volledig(bron: str, van: float, video: bool, audio: bool) -> list[str]:
    """CPU-decode van één brok (`van` tot `van` + 10 min, echte tijden via -copyts) van alle video- en audiosporen, met
    stilte, kanaalniveaus, piek/RMS per seconde (eerste audiospoor) en zwart/stilstaand beeld op 320 px (eerste videospoor).
    Alles gaat als logregel naar stderr; de uitvoer is -f null."""
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    graaf = ";".join(([_BEELD] if video else []) + ([_AUDIO] if audio else []))
    gefilterd = (["-map", "[v]"] if video else []) + (["-map", "[s1]", "-map", "[s2]", "-map", "[s3]"] if audio else [])
    return [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-loglevel", "level+info", "-stats", "-stats_period", "1",
            "-protocol_whitelist", "file,pipe", "-threads", "2", "-copyts", "-ss", _tijd(van), "-t", _tijd(KWALITEIT_BROK_S),
            "-i", bron, *(["-filter_complex", graaf, *gefilterd, "-f", "null", "-"] if graaf else []),
            "-map", "0:v?", "-map", "0:a?", "-f", "null", "-"]


def bouw_kwaliteit_lokaliseer(bron: str, van: float) -> list[str]:
    """Zoekt het eerste foutpakket: decode van 20 s met één thread en -debug_ts (pakkettijden van de demuxer op stderr)."""
    if not Path(bron).is_absolute():
        raise ValueError("opdracht of uitvoer geweigerd")
    return [str(FFMPEG_MAP / "ffmpeg"), "-nostdin", "-hide_banner", "-nostats", "-loglevel", "level+info", "-debug_ts",
            "-protocol_whitelist", "file,pipe", "-threads", "1", "-copyts", "-ss", _tijd(van), "-t", _tijd(KWALITEIT_LOK_S),
            "-i", bron, "-map", "0:v?", "-map", "0:a?", "-f", "null", "-"]


def versies() -> dict[str, str]:
    resultaat = {}
    for tool, optie in VERSIEOPTIES.items():
        proces = subprocess.run(
            bouw_opdracht(tool, optie),
            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True,
            check=True, timeout=15, start_new_session=True,
            env=OMGEVING,
        )
        # FFmpeg en FFprobe tonen na hun versienummer ook bouwopties en bibliotheken.
        banner = proces.stdout.splitlines()
        patroon = rf"{re.escape(tool)} (?:version )?([^\s]+)(?: .*|$)"
        match = banner and re.fullmatch(patroon, banner[0], flags=re.IGNORECASE)
        if not match:
            raise ValueError("versie ontbreekt")
        resultaat[tool] = match[1]
    return resultaat
