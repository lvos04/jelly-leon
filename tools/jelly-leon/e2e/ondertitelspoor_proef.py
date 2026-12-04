#!/usr/bin/env python3
"""Spoorproef van S-G4-13 (B03-049 P4-deel, JLT-25 serverdeel): de gesynchroniseerde kopie is een gewoon extern spoor met
de markering in de naam, nooit de standaardkeuze en zonder invloed op PlayMethod en TranscodeReasons.

Wegwerpserver (stock 12.x, geen plugin) met twee zelfgemaakte items: ``Met`` (menselijk NL-spoor in de mediamap) en
``Zonder`` (geen menselijk spoor). De publicatie door de plugin wordt nagebootst zoals in S-G3-08 (bestand in de interne
metadatamap, daarna een refresh in ValidationOnly); de plugin zelf draait hier niet (NIET GEVALIDEERD in een container).

Per gebruikersmodus voor ondertitels (Default, Smart, Always, OnlyForced, None) en per afspeelprofiel meten we vóór,
tijdens en na publicatie: de spoorvlaggen, de standaardspoorkeuze, PlayMethod en TranscodeReasons. Daarna depubliceren
(bestand weg + refresh): het antwoord moet gelijk zijn aan stock. Voor/na-bewijs (harde eis): mediabestanden byte-gelijk,
alle databasetabellen buiten MediaStreamInfos/BaseItems.Data van de twee items ongewijzigd (UserData, kijkgegevens).
Exitcode 0 = alle eisen gehaald.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sqlite3
import subprocess
import sys
import time
from pathlib import Path
from typing import Any
from urllib.parse import parse_qsl, urlsplit

E2E = Path(__file__).resolve().parent
REPO = E2E.parents[2]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))

from b03h.diffrun import vergelijk  # noqa: E402
from b03h.stock import STOCK_IMAGE, StockServer  # noqa: E402

MARKERING = ".Gesynchroniseerd."  # PublicatieDienst.Markering (S-G3-08); niet opnieuw gekozen
TITEL = "Gesynchroniseerd"  # wat stock van die markering als spoortitel maakt
SRT = "1\n00:00:01,000 --> 00:00:03,000\nProef S-G4-13.\n\n2\n00:00:04,000 --> 00:00:06,000\nTweede regel.\n"
MODI = ("Default", "Smart", "Always", "OnlyForced", "None")
# Web-achtig profiel (srt extern, mkv/mp4 direct) en een profiel dat altijd transcodeert (alleen webm direct): geeft TranscodeReasons.
PROFIELEN: dict[str, dict[str, Any]] = {
    "direct": {
        "Name": "S-G4-13 direct", "MaxStreamingBitrate": 120_000_000,
        "DirectPlayProfiles": [{"Container": "mp4,mkv", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac"}],
        "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                                 "Protocol": "hls", "Context": "Streaming"}],
        "SubtitleProfiles": [{"Format": "srt", "Method": "External"}, {"Format": "vtt", "Method": "External"}],
    },
    "transcode": {
        "Name": "S-G4-13 transcode", "MaxStreamingBitrate": 120_000_000,
        "DirectPlayProfiles": [{"Container": "webm", "Type": "Video", "VideoCodec": "vp9", "AudioCodec": "opus"}],
        "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                                 "Protocol": "hls", "Context": "Streaming"}],
        "SubtitleProfiles": [{"Format": "srt", "Method": "Embed"}, {"Format": "vtt", "Method": "External"}],
    },
}


def sha(pad: Path) -> str:
    return hashlib.sha256(pad.read_bytes()).hexdigest()


def maak_media(map_: Path, ffmpeg_docker: str | None) -> dict[str, Path]:
    """Twee korte video's met audiotaal eng (zodat Smart ondertitels wil), één met menselijk NL-spoor."""
    uit: dict[str, Path] = {}
    for naam in ("Met", "Zonder"):
        pad = map_ / naam / f"{naam}.mp4"
        pad.parent.mkdir(parents=True, exist_ok=True)
        if ffmpeg_docker:  # CI: de proefcontainer heeft geen ffmpeg; dezelfde aanpak als ci_mini_corpus.py
            cmd = ["docker", "run", "--rm", "--network", "none", "--user", f"{os.getuid()}:{os.getgid()}", "-v", f"{map_}:{map_}",
                   "--entrypoint", "/usr/lib/jellyfin-ffmpeg/ffmpeg", ffmpeg_docker]
        else:
            cmd = ["ffmpeg"]
        subprocess.run([*cmd, "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=24:d=8", "-f", "lavfi",
                        "-i", "sine=f=440:r=48000:d=8", "-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p",
                        "-c:a", "aac", "-metadata:s:a:0", "language=eng", "-shortest", str(pad)], check=True)
        uit[naam] = pad
    (map_ / "Met" / "Met.nl.srt").write_text(SRT.replace("S-G4-13", "menselijk"), encoding="utf-8")
    return uit


def spoor_info(s: dict[str, Any]) -> dict[str, Any]:
    return {k: s.get(k) for k in ("Index", "Language", "Title", "IsExternal", "IsDefault", "IsForced", "DeliveryMethod")}


def is_kopie(s: dict[str, Any]) -> bool:
    return MARKERING in (s.get("Path") or "") or s.get("Title") == TITEL


def meet(jf: Any, item: str, profiel: str) -> dict[str, Any]:
    """Eén PlaybackInfo-antwoord, terug te voeren tot wat de eis vergelijkt."""
    bron = jf.playbackinfo(item, PROFIELEN[profiel])["MediaSources"][0]
    sporen = [s for s in bron["MediaStreams"] if s["Type"] == "Subtitle"]
    default_index = bron.get("DefaultSubtitleStreamIndex")
    gekozen = next((s for s in sporen if s["Index"] == default_index), None)
    url = bron.get("TranscodingUrl") or ""
    params = {k.lower(): v for k, v in parse_qsl(urlsplit(url).query)}
    play = "DirectPlay" if bron["SupportsDirectPlay"] else "DirectStream" if bron["SupportsDirectStream"] else "Transcode"
    return {
        "playmethod": play, "SupportsDirectPlay": bron["SupportsDirectPlay"], "SupportsDirectStream": bron["SupportsDirectStream"],
        "SupportsTranscoding": bron["SupportsTranscoding"], "TranscodeReasons": params.get("transcodereasons"),
        "TranscodingSubProtocol": bron.get("TranscodingSubProtocol"), "TranscodingContainer": bron.get("TranscodingContainer"),
        "sporen": [spoor_info(s) for s in sporen],
        # Identiteit i.p.v. index: een nieuw spoor schuift de indexen van de andere op.
        "standaardkeuze": None if gekozen is None else (
            "kopie" if is_kopie(gekozen) else f"{gekozen.get('Language')}:{gekozen.get('Title') or ''}"),
        "vlaggen_kopie": [(s["IsDefault"], s["IsForced"]) for s in sporen if is_kopie(s)],
        "zonder_kopie": [(s.get("Language"), s.get("IsExternal"), s.get("IsDefault"), s.get("IsForced"), s.get("DeliveryMethod"))
                         for s in sporen if not is_kopie(s)],
    }


def meet_alles(jf: Any, items: dict[str, str]) -> dict[str, Any]:
    uit: dict[str, Any] = {}
    cfg = jf.a.doe("GET", f"/Users/{jf.admin_id}")["Configuration"]
    for modus in MODI:
        jf.a.doe("POST", "/Users/Configuration", {"userId": jf.admin_id},
                 body={**cfg, "SubtitleMode": modus, "SubtitleLanguagePreference": "nld", "RememberSubtitleSelections": True})
        for naam, iid in items.items():
            for prof in PROFIELEN:
                uit[f"{modus}/{naam}/{prof}"] = meet(jf, iid, prof)
    jf.a.doe("POST", "/Users/Configuration", {"userId": jf.admin_id}, body=cfg)
    return uit


def speel_en_stop(jf: Any, iid: str) -> None:
    bron = jf.playbackinfo(iid, PROFIELEN["direct"])["MediaSources"][0]
    body = {"ItemId": iid, "MediaSourceId": bron["Id"], "PlaySessionId": "s-g4-13", "SubtitleStreamIndex": 0,
            "AudioStreamIndex": 1, "PositionTicks": 30_000_000, "CanSeek": True, "PlayMethod": "DirectPlay"}
    jf.a.doe("POST", "/Sessions/Playing", body=body)
    jf.a.doe("POST", "/Sessions/Playing/Progress", body=body)
    jf.a.doe("POST", "/Sessions/Playing/Stopped", body={**body, "PositionTicks": 50_000_000})


def userdata(db: Path) -> list[tuple[Any, ...]]:
    with sqlite3.connect(f"file:{db}?mode=ro", uri=True) as c:
        return c.execute("SELECT ItemId, PlaybackPositionTicks, PlayCount, IsFavorite, Played, AudioStreamIndex, SubtitleStreamIndex"
                         " FROM UserData ORDER BY ItemId").fetchall()


def ververs(jf: Any, iid: str, wacht_op: int) -> None:
    jf.a.doe("POST", f"/Items/{iid}/Refresh", {"metadataRefreshMode": "ValidationOnly", "imageRefreshMode": "ValidationOnly",
                                              "replaceAllMetadata": "false", "replaceAllImages": "false"})
    for _ in range(60):
        time.sleep(2)
        n = sum(1 for s in jf.items({"ids": iid})[0].get("MediaStreams", []) if s.get("Type") == "Subtitle")
        if n == wacht_op:
            return
    raise RuntimeError(f"verversing gaf niet {wacht_op} ondertitelsporen")


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--image", default=STOCK_IMAGE)
    p.add_argument("--werkmap", type=Path, required=True)
    p.add_argument("--uit", type=Path, required=True)
    p.add_argument("--ffmpeg-docker", help="jellyfin-ffmpeg uit deze image gebruiken i.p.v. een lokale ffmpeg")
    p.add_argument("--negatief", action="store_true", help="bestandsnaam met .default.: de proef moet dan falen (bewijs dat hij bijt)")
    a = p.parse_args()
    werk = a.werkmap.resolve()
    shutil.rmtree(werk / "media", ignore_errors=True)
    media = maak_media(werk / "media", a.ffmpeg_docker)
    sha_voor = {k: sha(v) for k, v in media.items()}
    sha_srt_voor = sha(werk / "media" / "Met" / "Met.nl.srt")
    srv = StockServer("sg413", image=a.image, gpu=False, corpus=werk / "media", werk=werk / "servers", koppelingen={
        "/media/movies/Met": "Met", "/media/movies/Zonder": "Zonder"})
    fouten: list[str] = []

    def eis(ok: bool, tekst: str) -> None:
        if not ok:
            fouten.append(tekst)

    uitkomst: dict[str, Any] = {"image": a.image}
    try:
        srv.start()
        srv.inrichten([("Films", "movies", ["/media/movies"])])
        jf = srv.jf
        assert jf
        items = {i["Name"]: i["Id"] for i in jf.items()}
        assert set(items) >= {"Met", "Zonder"}, items
        uitkomst["items"] = sorted(items)
        stock = meet_alles(jf, items)
        speel_en_stop(jf, items["Met"])  # kijkgegevens met onthouden spoorkeuze (menselijk NL-spoor, index 0)
        srv.stop()
        db = srv.map / "config/data/jellyfin.db"
        db_voor = werk / "voor.db"
        shutil.copy2(db, db_voor)
        srv.verwijder(data=False)
        srv.start(schoon=False)
        jf = srv.jf
        assert jf
        jf.login("b03beheer", "B03-016-alleen-lokaal!")

        mappen = {}
        for naam, iid in items.items():
            m = srv.map / "config/metadata/library" / iid[:2] / iid
            m.mkdir(parents=True, exist_ok=True)
            vlag = ".default" if a.negatief else ""
            mappen[naam] = m / f"{naam}{MARKERING}nl{vlag}.srt"
            mappen[naam].write_text(SRT, encoding="utf-8")
            ververs(jf, iid, 2 if naam == "Met" else 1)
        met = meet_alles(jf, items)
        srv.stop()
        db_na = werk / "na.db"
        shutil.copy2(db, db_na)
        toegestaan = json.loads((REPO / "tools/b03-harnas/toegestaan-subtitles.json").read_text())
        toegestaan["ActivityLogs"] = ["*"]  # de aanmeldingen van het harnas zelf
        rapport = vergelijk(db_voor, db_na, toegestaan,
                            {"MediaStreamInfos": ("ItemId", {i for i in items.values()}), "BaseItems": ("Id", set(items.values()))})
        srv.verwijder(data=False)
        srv.start(schoon=False)
        jf = srv.jf
        assert jf
        jf.login("b03beheer", "B03-016-alleen-lokaal!")

        for naam, iid in items.items():  # depubliceren
            mappen[naam].unlink()
            ververs(jf, iid, 1 if naam == "Met" else 0)
        na_depub = meet_alles(jf, items)
        srv.stop()
    finally:
        srv.verwijder()

    for sleutel, m in met.items():
        modus, naam, prof = sleutel.split("/")
        s = stock[sleutel]
        eis(m["vlaggen_kopie"] == [(False, False)], f"{sleutel}: vlaggen van de kopie {m['vlaggen_kopie']}")
        # Alleen de eigen taalvoorkeur van de gebruiker (nld) kiest haar, en alleen zonder menselijk spoor (upstream: stock
        # kiest in Default, Smart en Always het enige spoor in de voorkeurstaal); OnlyForced en None nooit.
        eis(m["standaardkeuze"] != "kopie" or (naam == "Zonder" and modus in ("Default", "Smart", "Always")),
            f"{sleutel}: kopie is standaardkeuze ({modus}, {naam})")
        if naam == "Met":
            eis(m["standaardkeuze"] == s["standaardkeuze"], f"{sleutel}: standaardkeuze {s['standaardkeuze']} -> {m['standaardkeuze']}")
        for veld in ("playmethod", "SupportsDirectPlay", "SupportsDirectStream", "SupportsTranscoding", "TranscodeReasons",
                     "TranscodingSubProtocol", "TranscodingContainer", "zonder_kopie"):
            eis(m[veld] == s[veld], f"{sleutel}: {veld} stock {s[veld]} met kopie {m[veld]}")
        d = na_depub[sleutel]
        eis(d == s, f"{sleutel}: na depubliceren niet gelijk aan stock")
    ud_voor, ud_na = userdata(db_voor), userdata(db_na)
    eis(len(ud_voor) == 1 and ud_voor[0][6] == 0, f"kijkgegevens met spoorkeuze ontbreken voor de proef: {ud_voor}")
    eis(ud_voor == ud_na, f"UserData gewijzigd: {ud_voor} -> {ud_na}")
    eis(rapport["verschillen_buiten_uitzonderingen"] == 0, f"databaseverschillen: {rapport['tabellen']}")
    eis(sha_voor == {k: sha(v) for k, v in media.items()}, "mediabestand gewijzigd")
    eis(sha_srt_voor == sha(werk / "media" / "Met" / "Met.nl.srt"), "menselijk spoor gewijzigd")
    uitkomst.update({"stock": stock, "met_kopie": met, "na_depubliceren": na_depub,
                     "db_verschil_buiten_uitzonderingen": rapport["verschillen_buiten_uitzonderingen"],
                     "tabellen_met_verschil": {t: i for t, i in rapport["tabellen"].items() if i.get("verschil_rijen") or i.get("fout")},
                     "uitzonderingen_geraakt": rapport["uitzonderingen_geraakt"], "fouten": fouten, "combinaties": len(met),
                     "userdata_voor": ud_voor, "userdata_na": ud_na})
    a.uit.write_text(json.dumps(uitkomst, ensure_ascii=False, indent=1, default=str) + "\n", encoding="utf-8")
    print(f"{len(met)} combinaties, {len(fouten)} fouten")
    for f in fouten:
        print("FOUT", f)
    return 1 if fouten else 0


if __name__ == "__main__":
    sys.exit(main())
