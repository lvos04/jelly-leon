#!/usr/bin/env python3
"""B03-035 (JLT-12). Feedback via de echte serverroutes op een wegwerpserver met synthetische media.

Niet interessant haalt het item binnen 2 s uit de thuisrij en uit similar; ongedaan maken zet het terug; een exacte
herhaling geeft hetzelfde antwoord met Idempotent-Replay zonder tweede record en een ander verzoek met dezelfde sleutel
422; Minder zoals dit op een genre verlaagt het aandeel van dat genre in de top 10; na vergeten geeft dezelfde sleutel
geen gewiste feedback terug. De beheerdersroutes evaluate, export en orphans/cleanup weigeren zonder toestemming of
verse export. Feedback is begrensd op 60 per minuut per profiel (61e verzoek 429 met Retry-After). De kijkgegevens
van Jellyfin zijn na de proef gelijk aan ervoor.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import tempfile
import time
import traceback
import uuid
from contextlib import ExitStack
from pathlib import Path

from plugin_proef import KIJKER, eerste_beheerder, wacht_op_taken
from similar_proef import appopslag, draai, eis, schakel, sessie
from upstream_gedrag_runtime import maak_testfilm

GENRES = ("Drama", "Komedie")
FILMS = {f"{genre} {n}": genre for genre in GENRES for n in range(1, 9)}
BEKEKEN = ("Drama 1", "Komedie 1")
REC = "/media/v1/recommendations"
CHECKS = {"niet_interessant_weg", "herhaling", "ongedaan_terug", "minder_genre", "vergeten_geen_replay",
          "beheer_weigert", "export", "tempo", "kijkgegevens"}


def maak_corpus(media: Path, stock: str) -> None:
    media.mkdir()
    maak_testfilm(stock, media)
    video = media / "Proeffilm.mkv"
    for naam, genre in FILMS.items():
        map_ = media / "films" / naam
        map_.mkdir(parents=True)
        os.link(video, map_ / (naam + ".mkv"))
        (map_ / "movie.nfo").write_text(f"<movie><title>{naam}</title><genre>{genre}</genre></movie>", encoding="utf-8")
    video.unlink()


def kop(koppen: dict, naam: str) -> str | None:
    return {k.lower(): v for k, v in koppen.items()}.get(naam.lower())


def aandeel(top: list[str], genres: dict[str, str], genre: str) -> int:
    """Aantal titels van het genre in de top 10."""
    return sum(genres.get(i) == genre for i in top[:10])


def zaai(server, wachtwoord):
    beheer = eerste_beheerder(server, wachtwoord)
    api = beheer.http
    opties = {"PathInfos": [{"Path": "/media/films"}], "EnableRealtimeMonitor": False, "SaveLocalMetadata": False,
              "EnableChapterImageExtraction": False, "EnableTrickplayImageExtraction": False, "MetadataSavers": [],
              "TypeOptions": [{"Type": "Movie", "MetadataFetchers": [], "ImageFetchers": []}]}
    api.doe("POST", "/Library/VirtualFolders", {"name": "films", "collectionType": "movies", "refreshLibrary": "false"},
            {"LibraryOptions": opties})
    api.doe("POST", "/Library/Refresh")
    einde = time.monotonic() + 180
    while time.monotonic() < einde:
        rijen = api.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie", "fields": "Genres"})["Items"]
        ids = {r["Name"]: r["Id"] for r in rijen if r.get("Genres")}
        if set(ids) == set(FILMS):
            break
        time.sleep(1)
    else:
        raise ValueError("de scan vond de zestien synthetische films met genres niet")
    wacht_op_taken(api)
    api.doe("POST", "/Users/New", body={"Name": KIJKER, "Password": wachtwoord})
    kijker = sessie(server, KIJKER, wachtwoord)
    for naam in BEKEKEN:
        kijker.http.doe("POST", "/UserPlayedItems/" + ids[naam], {"userId": kijker.id})
    return beheer, kijker, ids


def kijkdata(wie, ids):
    return {naam: wie.http.doe("GET", "/UserItems/" + i + "/UserData", {"userId": wie.id}) for naam, i in ids.items()}


def thuis(wie) -> list[str]:
    status, ruw, _ = wie.http.ruw("GET", REC + "/home", {"limit": 50})
    eis(status == 200, f"home gaf HTTP {status}")
    return [i["item_id"].replace("-", "") for i in json.loads(ruw)["rows"][0]["items"]]


def similar(wie, bron) -> list[str]:
    status, ruw, _ = wie.http.ruw("GET", f"{REC}/items/{bron}/similar")
    eis(status == 200, f"similar gaf HTTP {status}")
    return [i["item_id"].replace("-", "") for i in json.loads(ruw)["items"]]


def post(wie, pad, body, sleutel=None):
    return wie.http.ruw("POST", pad, body=body, headers={"Idempotency-Key": str(sleutel or uuid.uuid4())})


def fout(ruw: bytes) -> tuple[str, str | None]:
    inhoud = json.loads(ruw)
    return inhoud.get("code"), (inhoud.get("details") or {}).get("reason")


def wacht_tot(voorwaarde, binnen: float = 2.0) -> float:
    """Seconden tot de voorwaarde waar is; faalt na `binnen` seconden."""
    begin = time.monotonic()
    while True:
        if voorwaarde():
            return time.monotonic() - begin
        eis(time.monotonic() - begin < binnen, f"niet binnen {binnen} s")
        time.sleep(0.1)


def proef(beheer, kijker, ids, meet):
    schakel(beheer, True)
    genres = {i.replace("-", ""): FILMS[naam] for naam, i in ids.items()}
    bron = ids[BEKEKEN[0]]
    top = thuis(kijker)
    eis(len(top) >= 10, f"thuisrij te kort ({len(top)})")
    doel = top[0]
    lichaam = {"item_id": str(uuid.UUID(doel)), "kind": "not_interested"}
    sleutel = uuid.uuid4()
    status, ruw, _ = post(kijker, REC + "/feedback", lichaam, sleutel)
    eis(status == 201, f"feedback gaf HTTP {status}")
    gegeven = json.loads(ruw)
    duur = wacht_tot(lambda: doel not in thuis(kijker) and doel not in similar(kijker, bron))
    meet("niet_interessant_weg", f"eerste item na {duur:.2f} s weg uit home en similar")

    status, ruw, koppen = post(kijker, REC + "/feedback", lichaam, sleutel)
    eis(status == 201 and kop(koppen, "Idempotent-Replay") == "true" and json.loads(ruw) == gegeven, "geen exacte herhaling")
    anders = post(kijker, REC + "/feedback", {**lichaam, "kind": "more_like_this"}, sleutel)
    eis(anders[0] == 422 and fout(anders[1])[0] == "idempotency_key_reused", f"ander verzoek gaf HTTP {anders[0]}")
    lijst = kijker.http.doe("GET", REC + "/feedback")["items"]
    eis(len(lijst) == 1, f"{len(lijst)} feedbackrecords na de herhaling")
    meet("herhaling", "zelfde antwoord met Idempotent-Replay, één record; ander verzoek 422 idempotency_key_reused")

    status, _, _ = kijker.http.ruw("DELETE", f"{REC}/feedback/{gegeven['feedback_id']}", headers={"Idempotency-Key": str(uuid.uuid4())})
    eis(status == 204, f"ongedaan maken gaf HTTP {status}")
    duur = wacht_tot(lambda: doel in thuis(kijker))
    meet("ongedaan_terug", f"item na {duur:.2f} s terug in home")

    voor = aandeel(thuis(kijker), genres, "Komedie")
    komedie = next(i for i in thuis(kijker) if genres[i] == "Komedie")
    status, ruw, _ = post(kijker, REC + "/feedback", {"item_id": str(uuid.UUID(komedie)), "kind": "less_like_this",
                                                       "scope": "genre", "genre": "Komedie"})
    eis(status == 201, f"minder zoals dit gaf HTTP {status}")
    na = aandeel(thuis(kijker), genres, "Komedie")
    eis(na < voor, f"genre-aandeel niet lager ({voor} -> {na})")
    meet("minder_genre", f"Komedie in de top 10: {voor} -> {na}")

    sleutel = uuid.uuid4()
    eis(post(kijker, REC + "/feedback", lichaam, sleutel)[0] == 201, "feedback voor vergeten faalde")
    eis(post(kijker, REC + "/me/forget", {"confirm": "WIS"})[0] == 200, "vergeten faalde")
    status, ruw, koppen = post(kijker, REC + "/feedback", lichaam, sleutel)
    eis(status == 201 and kop(koppen, "Idempotent-Replay") is None, "replay na vergeten gaf de gewiste feedback terug")
    meet("vergeten_geen_replay", "na vergeten geeft dezelfde sleutel een nieuw record zonder Idempotent-Replay")

    status, ruw, _ = post(beheer, REC + "/evaluate", {"dataset": "local_holdout"})
    eis(status == 403 and fout(ruw)[1] == "local_history_consent_required", f"evaluate zonder toestemming HTTP {status}")
    for pad in ("/evaluate", "/export", "/admin/orphans/cleanup"):
        eis(post(kijker, REC + pad, {})[0] == 403, f"kijker kreeg toegang tot {pad}")
    status, ruw, _ = post(beheer, REC + "/admin/orphans/cleanup", {"export_id": "bestaat-niet"})
    eis(status == 409 and fout(ruw)[1] == "export_required", f"opruimen zonder export HTTP {status}")
    meet("beheer_weigert", "evaluate 403 local_history_consent_required; kijker 403; opruimen zonder export 409 export_required")

    status, ruw, _ = post(beheer, REC + "/export", {"include_interactions": True})
    eis(status == 422, f"export met interacties HTTP {status}")
    status, ruw, _ = post(beheer, REC + "/export", {})
    eis(status == 202, f"export HTTP {status}")
    export = json.loads(ruw)["export_id"]
    lijst = beheer.http.doe("GET", REC + "/exports")
    eis([e["export_id"] for e in lijst][:1] == [export] and len(lijst[0]["sha256"]) == 64, "export niet in de lijst")
    status, ruw, _ = post(beheer, REC + "/admin/orphans/cleanup", {"export_id": export})
    eis(status == 200 and json.loads(ruw)["deleted"] == 0, f"opruimen zonder wezen HTTP {status}")
    meet("export", "met interacties 422; export 202 en in de lijst met sha256; opruimen zonder wezen deleted 0")

    # G-F2-5 rate limits: feedback hooguit 60 per minuut per gebruiker (glijdend venster), daarna 429 met Retry-After.
    lichaam = {"item_id": str(uuid.UUID(ids[BEKEKEN[1]])), "kind": "more_like_this"}
    begin = time.monotonic()
    for n in range(60):
        soort = {**lichaam, "kind": "less_like_this"} if n % 2 else lichaam
        eis(post(beheer, REC + "/feedback", soort)[0] == 201, f"feedback {n + 1} van 60 binnen de grens geweigerd")
    status, ruw, koppen = post(beheer, REC + "/feedback", lichaam)
    duur = time.monotonic() - begin
    eis(duur < 55, f"60 feedbackverzoeken duurden {duur:.0f} s; het venster van een minuut is niet sluitend getoetst")
    eis(status == 429 and fout(ruw)[0] == "rate_limited" and kop(koppen, "Retry-After"), f"verzoek 61 gaf HTTP {status}")
    eis(post(kijker, REC + "/feedback", lichaam)[0] == 201, "de teller van een ander profiel werd geraakt")
    meet("tempo", f"60 feedbackverzoeken 201 in {duur:.1f} s, verzoek 61 429 rate_limited met Retry-After "
         f"{kop(koppen, 'Retry-After')}; ander profiel 201")
    schakel(beheer, False)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--image", required=True)
    parser.add_argument("--stock-image", required=True)
    parser.add_argument("--werkmap", required=True, type=Path)
    parser.add_argument("--plugin-map", type=Path, help="gewone DLL voor een image die hem niet zelf installeert")
    parser.add_argument("--rapport", type=Path, required=True)
    args = parser.parse_args(argv)
    os.umask(0o022)
    uit = {}
    fase = "zaaien"

    def meet(naam, detail):
        uit[naam] = detail
        print(f"{naam}: {detail}", flush=True)

    try:
        with tempfile.TemporaryDirectory(prefix="jl-f2f-", dir=args.werkmap) as tmp, ExitStack() as opslag:
            werk = Path(tmp)
            media = werk / "media"
            maak_corpus(media, args.stock_image)
            wachtwoord = uuid.uuid4().hex
            opslag.enter_context(appopslag(args.stock_image, werk / "plugin", plugin=args.plugin_map))
            with draai("plugin", args.image, werk / "plugin", media) as server:
                beheer, kijker, ids = zaai(server, wachtwoord)
                voor = kijkdata(kijker, ids)
                fase = "proef"
                proef(beheer, kijker, ids, meet)
                eis(voor == kijkdata(kijker, ids), "kijkgegevens verschillen na de proef")
                meet("kijkgegevens", "kijkrecords (Likes, Played, favorieten) gelijk voor en na de proef")
            eis(CHECKS <= uit.keys(), "een verplichte proef ontbreekt")
    except Exception as exc:
        # HTTP-fouten kunnen antwoorden met een sessiesleutel bevatten. Alleen eigen meldingen en het type tonen.
        melding = str(exc) if type(exc) is ValueError else type(exc).__name__
        eigen = [regel for regel in traceback.extract_tb(exc.__traceback__) if regel.filename == __file__ and regel.name != "eis"]
        plek = f"{eigen[-1].name}/{eigen[-1].lineno}" if eigen else fase
        status = f" HTTP {exc.status}" if hasattr(exc, "status") else ""
        uit["fout"] = f"{fase} ({plek}): {melding}{status}"
    args.rapport.write_text(json.dumps(uit, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(uit.get("fout", f"{len(uit)} controles uitgevoerd"))
    return int("fout" in uit)


if __name__ == "__main__":
    sys.exit(main())
