"""Offline proef op de image voor de ondertiteltoolkit (B03-041); de fixtures komen als tar via stdin in een tmpfs onder /media/proef."""

import hashlib
import json
import os
import random
import re
import subprocess
import sys
import time
from importlib import metadata
from pathlib import Path

from . import bestandspas, ondertitel, ondertitelsync, opdrachten
from .bewaking import Taken, antwoord
from .inventaris import MAP, naam

# ffsubsync vraagt auditok; die staat met opzet niet in de image (--no-deps, B03-042). Elke andere ontbrekende eis is een fout.
BEKENDE_ONTBREKER = {("ffsubsync", "auditok")}


def eis(voorwaarde: bool, bericht: str) -> None:
    if not voorwaarde:
        raise ValueError(bericht)


def vraag(taak: str, pad: Path, **opties: object) -> dict:
    return antwoord({"taak": taak, "bron": str(pad), **opties}, Taken())


def pip_check() -> list[tuple[str, str]]:
    geinstalleerd = {naam(d.metadata["Name"]): d for d in metadata.distributions()}
    ontbrekend = []
    for d in geinstalleerd.values():
        for eis_ in d.requires or []:
            if "extra ==" in eis_:
                continue
            onderdeel = re.match(r"[A-Za-z0-9_.-]+", eis_)[0]
            if naam(onderdeel) not in geinstalleerd and ";" not in eis_:
                ontbrekend.append((naam(d.metadata["Name"]), naam(onderdeel)))
    return sorted(ontbrekend)


def licenties() -> None:
    sbom = json.loads((MAP / "werker.cdx.json").read_text())
    for c in sbom["components"]:
        if c["type"] != "library":
            continue
        uitdrukking = c["licenses"][0]["expression"]
        # De GCC-runtime-uitzondering in NumPy staat in NOTICE.jelly-leon; elke andere (A)GPL-3.0 is verboden.
        zonder = uitdrukking.replace("(GPL-3.0-or-later WITH GCC-exception-3.1)", "")
        eis(not re.search(r"\bA?GPL-3\.0", zonder), f"verboden licentie bij {c['name']}")


def vijandige_vormen(map_: Path) -> None:
    """1 MB vijandige markup en cijfers per formaat (ReDoS): snel, echt gelezen, `afgekapt`; plus de WebVTT-weigering."""
    ass_kop = (
        "[Script Info]\n[V4+ Styles]\nFormat: Name, Fontname, Fontsize\nStyle: Default,Arial,20\n[Events]\n"
        "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"
    )
    # WebVTT is in v1 niet ondersteund (E-002): een duidelijke weigering, zonder de inhoud te lezen.
    vtt = map_ / "vijand.vtt"
    vtt.write_text("WEBVTT\n\n00:00:01.000 --> 00:00:03.000\n" + "1" * 1_000_000 + "\n", encoding="utf-8")
    try:
        begin = time.monotonic()
        antw = vraag("subtitle.qc", vtt)
        eis(antw == {"fout": "validation_error"} and time.monotonic() - begin < 1, f"WebVTT niet geweigerd: {antw}")
    finally:
        vtt.unlink()
    for formaat in ("srt", "ass"):
        for vorm in ("<a", "<i ", "< a", "{", "{a", "1"):
            for meerregelig in (False, True):
                inhoud = vorm * (1_000_000 // len(vorm))
                if meerregelig and formaat == "srt":
                    inhoud = "\n".join(inhoud[i : i + 1999] for i in range(0, len(inhoud), 1999))
                tekst = {
                    "srt": f"1\n00:00:01,000 --> 00:00:03,000\n{inhoud}\n",
                    "ass": f"{ass_kop}Dialogue: 0,0:00:01.00,0:00:03.00,Default,,0,0,0,,{inhoud}\n",
                }[formaat]
                bron = map_ / f"vijand.{formaat}"
                bron.write_text(tekst, encoding="utf-8")
                try:
                    begin = time.monotonic()
                    qc = vraag("subtitle.qc", bron)["klaar"]
                    eis(time.monotonic() - begin < 5, f"vijandige {formaat} {vorm!r} te traag")
                    gelezen = qc["cues"] >= 1 and qc["afgekapt"] is True
                    eis(gelezen, f"vijandige {formaat} {vorm!r}: {qc['cues']} cues, afgekapt={qc['afgekapt']}")
                finally:
                    bron.unlink()


def _tijd(s: float) -> str:
    ms = int(round(s * 1000))
    return f"{ms // 3600000:02}:{ms // 60000 % 60:02}:{ms // 1000 % 60:02},{ms % 1000:03}"


def _boom(map_: Path) -> dict[str, str]:
    return {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(map_.rglob("*")) if p.is_file()}


def syncproef(map_: Path) -> dict:
    """subtitle.sync (B03-042) met de echte ffmpeg, webrtcvad en ffsubsync van de image: synthetische toonstoten op
    40 onregelmatige cues, de ondertitel 2,5 s te laat. Media en ondertitels staan in de eigen cache (tmpfs); /media blijft
    ongemoeid. Plus de weigeringen vóór de start en de vijandige 1 MB-vormen (elk onder 1 s)."""
    werk = ondertitelsync.KOPIE.parent / "proef-sync"
    werk.mkdir(mode=0o700, parents=True, exist_ok=True)
    rng, cues, t = random.Random(20261202), [], 5.0  # noqa: S311 - vaste testreeks, geen geheim
    while len(cues) < 40:
        duur = rng.uniform(1.0, 3.5)
        cues.append((t, t + duur))
        t += duur + rng.uniform(0.8, 5.0)
    poort = "+".join(f"between(t,{a:.2f},{b:.2f})" for a, b in cues)
    toon = f"(0.3*sin(2*PI*180*t)+0.2*sin(2*PI*360*t)+0.1*sin(2*PI*720*t))*(0.6+0.4*sin(2*PI*4*t))*gt({poort},0)"
    media = werk / "proef.mka"
    subprocess.run([str(opdrachten.FFMPEG_MAP / "ffmpeg"), "-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i",
                    f"aevalsrc='{toon}':s=16000:d={int(t) + 10}", "-f", "lavfi", "-i", f"anoisesrc=d={int(t) + 10}:a=0.05:r=16000",
                    "-map", "0", "-map", "1", "-c:a", "aac", "-metadata:s:a:1", "language=zxx", str(media)], check=True, timeout=120)
    srt = werk / "proef.nl.srt"
    srt.write_text("".join(f"{i}\n{_tijd(a + 2.5)} --> {_tijd(b + 2.5)}\nRegel {i}\n\n" for i, (a, b) in enumerate(cues, 1)))
    media_voor, srt_voor = _boom(map_), hashlib.sha256(srt.read_bytes()).hexdigest()

    def sync(sub: Path, **extra: object) -> dict:
        return antwoord({"taak": "subtitle.sync", "bron": str(media), "ondertitel": str(sub), **extra}, Taken())

    goed = sync(srt)["klaar"]
    eis(goed["uitkomst"] == "gesynchroniseerd" and abs(goed["offset_ms"] + 2500) <= 150 and goed["score"] > 0, f"sync: {goed}")
    kopie = ondertitelsync.KOPIE / bestandspas.sleutel(str(media)) / f"{goed['kopie']['sleutel']}.srt"
    eis(hashlib.sha256(kopie.read_bytes()).hexdigest() == goed["kopie"]["sha256"], "geen kopie in de eigen cache")
    tweede = sync(srt)["klaar"]
    eis(tweede["uitkomst"] == "gesynchroniseerd" and tweede["gelezen_bytes"] == {"totaal": 0}, f"hergebruik spraakreeks: {tweede}")
    zxx = sync(srt, audiospoor=1)["klaar"]
    eis((zxx["uitkomst"], zxx["reden"], zxx["gelezen_bytes"].get("ffmpeg")) == ("geweigerd", "spoor_zonder_spraak", None), f"zxx: {zxx}")
    vier = werk / "vier.srt"
    vier.write_text("".join(f"{i}\n{_tijd(a)} --> {_tijd(b)}\nRegel\n\n" for i, (a, b) in enumerate(cues[:4], 1)))
    eis(sync(vier)["klaar"]["reden"] == "te_weinig_cues", "fragment met 4 cues")
    vtt = werk / "proef.vtt"
    vtt.write_text("WEBVTT\n\n00:00:01.000 --> 00:00:03.000\nHallo\n")
    eis(sync(vtt) == {"fout": "validation_error"}, "WebVTT niet geweigerd")
    traagst = 0.0
    for formaat in ("srt", "ass"):
        kop = "[Script Info]\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"
        for vorm in ("<a", "<i ", "< a", "{", "{a", "1"):
            inhoud = vorm * (1_000_000 // len(vorm))
            vijand = werk / f"vijand.{formaat}"
            vijand.write_text(f"1\n00:00:01,000 --> 00:00:03,000\n{inhoud}\n" if formaat == "srt"
                              else f"{kop}Dialogue: 0,0:00:01.00,0:00:03.00,Default,,0,0,0,,{inhoud}\n")
            begin = time.monotonic()
            uit = sync(vijand)
            duur = time.monotonic() - begin
            eis(duur < 1 and uit.get("klaar", {}).get("reden") == "te_weinig_cues", f"vijandige {formaat} {vorm!r}: {uit} in {duur:.2f} s")
            traagst = max(traagst, duur)
            vijand.unlink()
    eis(_boom(map_) == media_voor, "de mediamap is veranderd")
    eis(hashlib.sha256(srt.read_bytes()).hexdigest() == srt_voor, "het origineel is veranderd")
    eis(not any((werk / n).exists() for n in os.listdir(werk) if n.endswith((".npz", ".json"))), "spraakreeks naast de bron")
    return {"offset_ms": goed["offset_ms"], "score": goed["score"], "contrast": goed["contrast"], "vijandig_max_s": round(traagst, 3)}


def proef(map_: Path) -> None:
    licenties()
    eis(set(pip_check()) <= BEKENDE_ONTBREKER, f"pip check: onverwachte ontbrekende afhankelijkheid {pip_check()}")

    # Inlezen: misvormde SRT volledig, bytegelijk, taalvensters 100 % NL.
    bron = map_ / "nl_misvormd.srt"
    voor = hashlib.sha256(bron.read_bytes()).hexdigest()
    inv = vraag("subtitle.inventory", bron)["klaar"]
    eis(inv["cues"] == 26 and inv["misvormd"] and inv["taal"] == "nl" and inv["nl_aandeel"] == 1.0, f"inventaris NL: {inv}")
    eis(all(v["nl"] >= ondertitel.NL_DREMPEL for v in inv["vensters"]), "een venster is geen NL")
    eis(vraag("subtitle.qc", bron)["klaar"]["ok"], "QC van de NL-bron is niet ok")
    eis(hashlib.sha256(bron.read_bytes()).hexdigest() == voor, "het origineel is gewijzigd")

    # Negatief: verkeerde taal, en één Engels venster in NL-tekst, blokkeren op taal.
    for vreemd in ("en.srt", "nl_met_engels_venster.srt"):
        eis("taal" in vraag("subtitle.qc", map_ / vreemd)["klaar"]["blokkades"], f"{vreemd}: geen taalblokkade")
    eis(vraag("subtitle.inventory", map_ / "en.srt")["klaar"]["taal"] == "en", "Engelse bron niet als en herkend")

    # Negatief: injectietekst komt als platte tekst terug en nergens als markup in het antwoord.
    inj = vraag("subtitle.qc", map_ / "injectie.srt")
    eis(not re.search(r"<|onerror|javascript", json.dumps(inj)), "markup of injectie in het antwoord")
    cues, _ = ondertitel.lees(( map_ / "injectie.srt").read_bytes())
    uit = [ondertitel.schoon(c.tekst)[0] for c in cues]
    eis(all(not re.search(r"<(?!/?(?:i|b|u|font)\b)", t) for t in uit), "een andere tag dan i, b, u of font bleef staan")
    eis("<i>Schuin</i>" in uit[2], "toegestane tags zijn verdwenen")

    # Regelafbreking zonder tekstverlies, en ongeldige verzoeken.
    zin = "woord " * 30
    regels, te_lang = ondertitel.breek_regels(zin)
    eis(" ".join(regels).split() == zin.split() and (te_lang or (len(regels) <= 2 and all(len(r) <= 42 for r in regels))), "regelafbreking")
    eis(vraag("subtitle.inventory", map_ / "nl_misvormd.srt", extra=1)["fout"] == "validation_error", "extra veld geaccepteerd")
    eis(vraag("subtitle.inventory", map_ / "bestaat_niet.srt")["fout"] == "not_found", "ontbrekend bestand")
    vijandige_vormen(map_)
    sync = syncproef(map_)
    print(json.dumps({"cues": inv["cues"], "vensters": len(inv["vensters"]), "taal": inv["taal"], "pip_check": pip_check(), "sync": sync}))
    print("Ondertitelproef: inlezen, taalvensters, QC, injectie, regelafbreking, sync, pip check en licenties gecontroleerd.")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Verwacht de map met fixtures.")
    proef(Path(sys.argv[1]))
