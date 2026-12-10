"""Gepubliceerde machinevertaling in de testbibliotheek van de clientmatrix (JLT-25, B03-049; S-P5-115, hergebruikt door S-P5-130).

Opzet (vast, zodat een volgende stap exact dezelfde bibliotheek krijgt):

* Werkcorpus ``<B03_WERK>/machinevertaling-corpus`` met twee films, elk een kopie van ``bron/blender/hero/hero.mp4`` (CC BY 4.0):
  ``hero/hero.mp4`` met ``hero.en.srt`` (bron) en ``hero.nl.srt`` (menselijk NL-spoor), en ``zonder/zonder.mp4`` met alleen
  ``zonder.en.srt``, als geheel alleen-lezen gekoppeld op ``/media/movies`` (bibliotheek "Films", type movies). De Engelse
  tekst staat hieronder (``BRON``); de "menselijke" NL-tekst ook (``MENSELIJK``).
* MOCK, GEEN ECHTE MOTOR: ``MOTOR`` is een nagebootste ``mt``-app (alleen standaardbibliotheek, vast woordenboek, zelfde
  protocol als ``MtVertaalClient``) in een wegwerpcontainer van dezelfde image (uid 568, alleen-lezen, geen capabilities) op
  het standaard Docker-bridgenetwerk; de server bereikt haar op haar privéadres (RFC 1918) poort 8080.
* Via de plugin-API (module ``subtitles`` aan): instellingen (``mt_app``, naamsvermelding akkoord, AutoPublish uit), geheim,
  per film een taak ``translate``, ``POST /media/v1/planner/nu``, wachten tot de taak klaar is, dan ``approve`` (keurt goed en
  publiceert). De plugin schrijft ``<video>.Machinevertaling.nl.srt`` in de interne metadatamap; de proef wacht tot het spoor in
  ``MediaStreams`` staat. Niets op ``/media`` (alleen-lezen gekoppeld).
* De gebruiker van de clients krijgt ondertitelmodus ``Always`` met voorkeurstaal ``nld`` (zwaarste stand: kiest een NL-spoor
  als het bestaat) en ``RememberSubtitleSelections`` uit (de menukeuze van de ene client is anders de startstand van de
  volgende); stock krijgt in de referentierun dezelfde bibliotheek en instelling, zonder vertaling.
"""

from __future__ import annotations

import json
import os
import secrets
import shutil
import subprocess
import time
import uuid
from pathlib import Path
from typing import Any

from .diffrun import modulelijst
from .jfapi import Http
from .stock import PLUGIN_UID, StockServer, docker

MARKERING = "Machinevertaling"
MODEL_SHA = "5a" * 32  # vaste artefact-sha256 van het nepmodel; de plugin controleert alleen dat de motor dezelfde meldt
MODI = ("Default", "Smart", "Always", "OnlyForced", "None")
TIJDEN = [(5 + i * 18, 5 + i * 18 + 3) for i in range(12)]  # hero.mp4 duurt 236,7 s
BRON = ["Hello world.", "Where are you going?", "I am going home.", "The door closes.", "Yes.", "No.",
        "Where is the light?", "The light is here.", "I am here.", "Are you going home?", "Hello.", "The end."]
MENSELIJK = ["Hallo wereld.", "Waar ga je heen?", "Ik ga naar huis.", "De deur gaat dicht.", "Ja.", "Nee.",
             "Waar is het licht?", "Het licht is hier.", "Ik ben hier.", "Ga je naar huis?", "Hallo.", "Het einde."]
SCHERP = {"Hello": "Hallo", "world": "wereld", "Where": "Waar", "are": "zijn", "you": "jij", "going": "gaan", "I": "Ik",
          "am": "ben", "home": "thuis", "The": "De", "door": "deur", "closes": "sluit", "Yes": "Ja", "No": "Nee", "is": "is",
          "the": "het", "light": "licht", "here": "hier", "Are": "Zijn", "end": "einde"}

# MOCK, GEEN ECHTE MOTOR. Draait in de wegwerpcontainer; geheim via de omgeving, nooit gelogd.
MOTOR = r'''
import json, os, sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
W = json.loads(os.environ["MT_WOORDEN"]); G = os.environ["MT_GEHEIM"]; SHA = os.environ["MT_SHA"]
def vertaal(t):
    uit = []
    for w in t.split(" "):
        k = w.rstrip(".,!?")
        uit.append(W.get(k, k) + w[len(k):])
    return " ".join(uit)
N = [0]
class H(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def stuur(self, s, o):
        b = json.dumps(o).encode(); self.send_response(s); self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)
    def ok(self): return self.headers.get("Authorization") == "Bearer " + G
    def do_GET(self):
        if self.path == "/readyz": return self.stuur(200, {"status": "ready"})
        if self.path == "/_teller": return self.stuur(200, {"batches": N[0]})
        if not self.ok(): return self.stuur(401, {"code": "unauthorized"})
        if self.path == "/translate/v1/models":
            return self.stuur(200, {"models": [{"id": "mock-en-nl", "pair": "en-nl", "revision": "r1", "artifact_sha256": SHA,
                                                "license": "CC-BY-4.0"}]})
        self.stuur(404, {"code": "not_found"})
    def do_POST(self):
        if not self.ok(): return self.stuur(401, {"code": "unauthorized"})
        if self.path != "/translate/v1/batch": return self.stuur(404, {"code": "not_found"})
        d = json.loads(self.rfile.read(int(self.headers.get("Content-Length", "0"))))
        N[0] += 1
        self.stuur(200, {"model_id": d["model_id"], "revision": "r1",
                         "segments": [{"id": s["id"], "text": vertaal(s["text"])} for s in d["segments"]]})
ThreadingHTTPServer(("0.0.0.0", int(os.environ.get("MT_POORT", "8080"))), H).serve_forever()
'''


def srt(regels: list[str]) -> str:
    def t(s: int) -> str:
        return f"00:{s // 60:02d}:{s % 60:02d},000"
    return "".join(f"{i}\n{t(a)} --> {t(b)}\n{tekst}\n\n" for i, ((a, b), tekst) in enumerate(zip(TIJDEN, regels, strict=True), 1))


def vertaal(tekst: str) -> str:
    """Zelfde vertaling als ``MOTOR`` (voor de eenheidstest en de controle op de gepubliceerde inhoud)."""
    return " ".join(SCHERP.get(w.rstrip(".,!?"), w.rstrip(".,!?")) + w[len(w.rstrip(".,!?")):] for w in tekst.split(" "))


def bereid_corpus(bron: Path, doel: Path) -> dict[str, str]:
    """Bouwt het werkcorpus (alleen-lezen te koppelen) en geeft de koppelingen voor ``StockServer``."""
    shutil.rmtree(doel, ignore_errors=True)
    for naam, menselijk in (("hero", True), ("zonder", False)):
        m = doel / naam
        m.mkdir(parents=True)
        shutil.copyfile(bron, m / f"{naam}.mp4")
        (m / f"{naam}.en.srt").write_text(srt(BRON), encoding="utf-8")
        if menselijk:
            (m / f"{naam}.nl.srt").write_text(srt(MENSELIJK), encoding="utf-8")
        for p in (m, *m.iterdir()):
            p.chmod(0o755 if p.is_dir() else 0o644)  # leesbaar voor uid 568
    doel.chmod(0o755)
    # Eén alleen-lezen koppeling op de bibliotheekmap zelf: de planner eist dat de dichtstbijzijnde koppeling ro is.
    return {"/media/movies": "."}


class Motor:
    """De nagebootste mt-app in een wegwerpcontainer; ``url`` is haar privéadres op het bridgenetwerk."""

    def __init__(self, image: str) -> None:
        self.image = image
        self.naam = f"b03016-mtmock-{uuid.uuid4().hex[:12]}"
        self.geheim = secrets.token_urlsafe(24)
        self.url = ""

    def __enter__(self) -> Motor:
        # Het geheim alleen via de omgeving van het docker-proces, niet op de opdrachtregel (ps) of in een log.
        subprocess.run(["docker", "run", "-d", "--name", self.naam, "--user", f"{PLUGIN_UID}:{PLUGIN_UID}", "--read-only",
                        "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--memory", "128m", "--no-healthcheck", "-e", "MT_GEHEIM",
                        "-e", f"MT_SHA={MODEL_SHA}", "-e", f"MT_WOORDEN={json.dumps(SCHERP)}",
                        "--entrypoint", "/opt/jelly-leon/python/bin/python3", self.image, "-c", MOTOR],
                       check=True, capture_output=True, text=True, env={**os.environ, "MT_GEHEIM": self.geheim}, timeout=120)
        ip = docker("inspect", "--format", "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}", self.naam).stdout.strip()
        if not ip:
            self.__exit__()
            raise RuntimeError("nepmotor kreeg geen bridge-adres")
        self.url = f"http://{ip}:8080/"
        return self

    def batches(self) -> int:
        """Aantal vertaalbatches dat de nepmotor ontving (zonder geheim leesbaar; alleen een teller)."""
        return int(Http(self.url).doe("GET", "/_teller")["batches"])

    def __exit__(self, *_: object) -> None:
        docker("rm", "-f", self.naam, check=False)


# Web-achtig profiel (zelfde als de S-G4-13-spoorproef): mp4 direct, srt extern; voor de serverkant van de modusproef.
PROFIEL = {"Name": "JLT-25 web", "MaxStreamingBitrate": 120_000_000,
           "DirectPlayProfiles": [{"Container": "mp4,mkv", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac"}],
           "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                                    "Protocol": "hls", "Context": "Streaming"}],
           "SubtitleProfiles": [{"Format": "srt", "Method": "External"}, {"Format": "vtt", "Method": "External"}]}


def kop(etag: str = "") -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4()), **({"If-Match": etag} if etag else {})}


def _met_etag(api: Http, pad: str) -> tuple[dict[str, Any], str]:
    status, ruw, kop = api.ruw("GET", pad)
    if status != 200:
        raise RuntimeError(f"GET {pad} gaf HTTP {status}")
    return json.loads(ruw), next((v for k, v in kop.items() if k.lower() == "etag"), "")


def is_machine(spoor: dict[str, Any]) -> bool:
    return any(MARKERING in (spoor.get(k) or "") for k in ("Path", "Title", "DisplayTitle"))


def soort(spoor: dict[str, Any] | None) -> str | None:
    if spoor is None:
        return None
    if is_machine(spoor):
        return "machine"
    return "menselijk_nl" if spoor.get("Language") in ("nld", "dut", "nl") else f"ander:{spoor.get('Language')}"


def films(server: StockServer) -> dict[str, str]:
    assert server.jf
    return {Path(i["Path"]).stem: i["Id"] for i in server.jf.items() if Path(i["Path"]).stem in ("hero", "zonder")}


def zet_voorkeur(server: StockServer, modus: str = "Always") -> None:
    jf = server.jf
    assert jf
    cfg = jf.a.doe("GET", f"/Users/{jf.admin_id}")["Configuration"]
    jf.a.doe("POST", "/Users/Configuration", {"userId": jf.admin_id},
             # Onthouden uit: anders start elke volgende client op het spoor dat een vorige client in het menu koos.
             body={**cfg, "SubtitleMode": modus, "SubtitleLanguagePreference": "nld", "RememberSubtitleSelections": False})


def start_nu(api: Http, wacht: float = 120) -> None:
    """POST /media/v1/planner/nu; vlak na de start kan de planner nog weigeren (409 met reden), dus begrensd herhalen."""
    einde = time.monotonic() + wacht
    while True:
        status, ruw, _ = api.ruw("POST", "/media/v1/planner/nu", headers=kop())
        if status in (200, 202, 204):
            return
        if time.monotonic() > einde:
            raise RuntimeError(f"planner/nu gaf HTTP {status}: {ruw[:200]!r}")
        time.sleep(3)


def zet_module(api: Http, slug: str) -> None:
    standen, etag = modulelijst(api)
    if not standen.get(slug):
        api.doe("PUT", f"/media/v1/modules/{slug}", body={"enabled": True}, headers=kop(etag))


def stel_motor_in(api: Http, motor: Motor) -> tuple[dict[str, Any], dict[str, Any]]:
    """Module subtitles aan, vertaalinstellingen (mt_app, naamsvermelding akkoord, AutoPublish uit) en het geheim."""
    zet_module(api, "subtitles")
    _, etag = _met_etag(api, "/media/v1/subtitles/settings")
    instellingen = {"translation_enabled": True, "engine": "mt_app", "engine_url": motor.url, "engine_model_sha256": MODEL_SHA,
                    "attribution_accepted": True, "auto_publish": False, "experimental_llm_route": False,
                    "min_quality_score": 0.85, "reject_below_score": 0.6}
    api.doe("PUT", "/media/v1/subtitles/settings", body=instellingen, headers=kop(etag))
    api.doe("PUT", "/media/v1/subtitles/engine/secret", body={"secret": motor.geheim}, headers=kop())
    return instellingen, api.doe("GET", "/media/v1/subtitles/engine")


def publiceer(server: StockServer, motor: Motor, timeout: float = 600) -> dict[str, Any]:
    """Zet via de plugin-API per film een machinevertaling op en publiceert haar (approve). Fout = RuntimeError."""
    jf = server.jf
    assert jf
    api = jf.a
    instellingen, stand = stel_motor_in(api, motor)
    ids = films(server)
    if set(ids) != {"hero", "zonder"}:
        raise RuntimeError(f"testfilms ontbreken in de bibliotheek: {sorted(ids)}")
    taken = {naam: api.doe("POST", f"/media/v1/subtitles/items/{iid}/jobs", body={"mode": "translate"}, headers=kop(),
                           verwacht=(202,))["job_id"] for naam, iid in ids.items()}
    einde = time.monotonic() + timeout
    start_nu(api)
    klaar: dict[str, dict[str, Any]] = {}
    while len(klaar) < len(taken):
        for naam, job in taken.items():
            stand_taak = api.doe("GET", f"/media/v1/subtitles/jobs/{job}")
            if stand_taak["status"] == "failed":
                raise RuntimeError(f"vertaaltaak {naam} mislukt: {stand_taak.get('error')}")
            if stand_taak["status"] == "done":
                klaar[naam] = stand_taak
        if time.monotonic() > einde:
            raise RuntimeError(f"vertaaltaken niet klaar binnen {timeout:.0f} s: {sorted(set(taken) - set(klaar))}")
        time.sleep(3)
    uit: dict[str, Any] = {}
    for naam, taak in klaar.items():
        tid = taak["result"]["translation_id"]
        detail, etag = _met_etag(api, f"/media/v1/subtitles/translations/{tid}")
        voor = {k: detail.get(k) for k in ("status", "reason", "quality_score", "revision", "origin", "model_id")}
        na = api.doe("POST", f"/media/v1/subtitles/translations/{tid}/review",
                     body={"decision": "approve", "revision": detail["revision"]}, headers=kop(etag))
        uit[naam] = {"item_id": ids[naam], "translation_id": tid, "na_vertaling": voor, "na_approve": na.get("status")}
    while True:  # de publicatiedienst schrijft het bestand en ververst het item; wachten tot het spoor in MediaStreams staat
        sporen = {naam: [s for s in jf.items({"ids": ids[naam]})[0].get("MediaStreams", []) if s.get("Type") == "Subtitle"]
                  for naam in ids}
        if all(any(is_machine(s) for s in v) for v in sporen.values()):
            break
        if time.monotonic() > einde:
            raise RuntimeError("gepubliceerd spoor verscheen niet in MediaStreams")
        time.sleep(3)
    verwacht = [vertaal(t) for t in BRON]
    for naam, v in sporen.items():
        m = next(s for s in v if is_machine(s))
        bron = jf.playbackinfo(ids[naam], PROFIEL)["MediaSources"][0]
        inhoud = api.doe("GET", f"/Videos/{ids[naam]}/{bron['Id']}/Subtitles/{m['Index']}/0/Stream.srt")
        regels = [r for r in str(inhoud).replace("\r", "").split("\n") if r and "-->" not in r and not r.isdigit()]
        uit[naam]["spoor"] = {"Index": m["Index"], "bestandsnaam": Path(m.get("Path") or "").name, "Title": m.get("Title"),
                              "DisplayTitle": m.get("DisplayTitle"), "Language": m.get("Language"), "IsDefault": m.get("IsDefault"),
                              "IsForced": m.get("IsForced"), "IsExternal": m.get("IsExternal")}
        uit[naam]["sporen"] = [{"Index": s["Index"], "soort": soort(s), "DisplayTitle": s.get("DisplayTitle")} for s in v]
        uit[naam]["inhoud_gelijk_aan_motor"] = regels == verwacht
    return {"motor": "MOCK, GEEN ECHTE MOTOR (nagebootste mt-app, vast woordenboek)", "motorstand": stand.get("availability"),
            "instellingen": {k: v for k, v in instellingen.items() if k != "engine_url"}, "films": uit}


def modusproef(server: StockServer) -> dict[str, Any]:
    """Per ondertitelmodus en film: welk spoor de server als standaard kiest (voorkeurstaal nld), met het web-achtige profiel."""
    jf = server.jf
    assert jf
    cfg = jf.a.doe("GET", f"/Users/{jf.admin_id}")["Configuration"]
    uit: dict[str, Any] = {}
    try:
        for modus in MODI:
            zet_voorkeur(server, modus)
            for naam, iid in sorted(films(server).items()):
                bron = jf.playbackinfo(iid, PROFIEL)["MediaSources"][0]
                sporen = [s for s in bron["MediaStreams"] if s["Type"] == "Subtitle"]
                gekozen = next((s for s in sporen if s["Index"] == bron.get("DefaultSubtitleStreamIndex")), None)
                tu = bron.get("TranscodingUrl") or ""
                uit[f"{modus}/{naam}"] = {"standaard": soort(gekozen), "besluit": "DirectPlay" if bron["SupportsDirectPlay"] else
                                          "DirectStream" if bron["SupportsDirectStream"] else "Transcode",
                                          "redenen": tu.split("TranscodeReasons=")[1].split("&")[0] if "TranscodeReasons=" in tu else ""}
    finally:
        jf.a.doe("POST", "/Users/Configuration", {"userId": jf.admin_id}, body=cfg)
    return uit


def beoordeel_modi(stock: dict[str, Any], fork: dict[str, Any]) -> list[str]:
    """Eisen JLT-25 op de serverkant: met menselijk NL nooit de machinevertaling en gelijk aan stock; besluit en redenen gelijk."""
    fouten = []
    if set(stock) != set(fork):
        return ["modusproef: andere combinaties dan de stockreferentie"]
    for sleutel, f in fork.items():
        s = stock[sleutel]
        if sleutel.endswith("/hero") and (f["standaard"] == "machine" or f["standaard"] != s["standaard"]):
            fouten.append(f"{sleutel}: standaard {s['standaard']} op stock, {f['standaard']} met machinevertaling")
        if (f["besluit"], f["redenen"]) != (s["besluit"], s["redenen"]):
            fouten.append(f"{sleutel}: besluit/redenen {s['besluit']}/{s['redenen']} op stock, {f['besluit']}/{f['redenen']}")
    return fouten
