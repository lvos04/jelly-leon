#!/usr/bin/env python3
"""B03-034 (JLT-13, JLT-11). Profielprivacy van F2 via echte serverroutes op een wegwerpserver met synthetische media.

Een kinderprofiel (MaxParentalRating 6) ziet Sintel (NL-12) nergens; een verborgen item geeft dezelfde 404 als een
onbestaand item; instellingen werken alleen op het eigen profiel; een beheerder kan een opt-in nooit aanzetten. De
kijkgegevens zijn na de proef gelijk aan ervoor.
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

KIND = "Kind-Zeldzaam-4183"
FILMS = {"Sintel": "NL-12", "Vrij": None, "Ook vrij": None}
REC = "/media/v1/recommendations"
CHECKS = {"kind_ziet_sintel_niet", "verborgen_gelijk_aan_onbestaand", "volwassene_ziet_sintel", "kind_vergrendeld",
          "beheerder_geen_toestemming", "idor_eigen_profiel", "kijkgegevens"}


def maak_corpus(media: Path, stock: str) -> None:
    media.mkdir()
    maak_testfilm(stock, media)
    video = media / "Proeffilm.mkv"
    for naam, keur in FILMS.items():
        map_ = media / "films" / naam
        map_.mkdir(parents=True)
        os.link(video, map_ / (naam + ".mkv"))
        mpaa = f"<mpaa>{keur}</mpaa>" if keur else ""
        (map_ / "movie.nfo").write_text(f"<movie><title>{naam}</title><genre>Avontuur</genre>{mpaa}</movie>", encoding="utf-8")
    video.unlink()


def zonder_trace(ruw: bytes) -> dict:
    """De foutinhoud zonder de per verzoek verschillende trace_id."""
    inhoud = json.loads(ruw)
    eis(isinstance(inhoud, dict) and inhoud.pop("trace_id", None) is not None, "foutantwoord zonder trace_id")
    return inhoud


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
        rijen = api.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie", "fields": "OfficialRating"})["Items"]
        ids = {r["Name"]: r["Id"] for r in rijen}
        if set(ids) == set(FILMS) and any(r.get("OfficialRating") == "NL-12" for r in rijen):
            break
        time.sleep(1)
    else:
        raise ValueError("de scan vond de drie synthetische films met de keuring niet")
    wacht_op_taken(api)
    for naam in (KIJKER, KIND):
        api.doe("POST", "/Users/New", body={"Name": naam, "Password": wachtwoord})
    kind = sessie(server, KIND, wachtwoord)
    beleid = api.doe("GET", "/Users/" + kind.id)["Policy"]
    api.doe("POST", f"/Users/{kind.id}/Policy", body={**beleid, "MaxParentalRating": 6})
    kijker = sessie(server, KIJKER, wachtwoord)
    kijker.http.doe("POST", "/UserPlayedItems/" + ids["Vrij"], {"userId": kijker.id})
    return beheer, kijker, kind, ids


def kijkdata(wie, ids, kind=False):
    # Voor het kind bestaat Sintel niet; stock geeft dan 404.
    return {naam: wie.http.doe("GET", "/UserItems/" + i + "/UserData", {"userId": wie.id})
            for naam, i in ids.items() if not (kind and FILMS[naam])}


def instellingen(wie):
    status, ruw, kop = wie.http.ruw("GET", REC + "/settings/me")
    eis(status == 200, f"settings/me gaf HTTP {status}")
    return json.loads(ruw), {k.lower(): v for k, v in kop.items()}["etag"]


def zet(wie, pad, body, etag):
    status, ruw, _ = wie.http.ruw("PUT", pad, body=body, headers={"Idempotency-Key": str(uuid.uuid4()), "If-Match": etag})
    return status, json.loads(ruw) if ruw else None


def proef(server, wachtwoord, beheer, kijker, kind, ids, meet):
    eis(kind.http.ruw("GET", "/Items/" + ids["Sintel"], {"userId": kind.id})[0] == 404, "stock toont Sintel aan het kind")
    schakel(beheer, True)
    sintel = ids["Sintel"]
    for pad in ("/home", "/onboarding/candidates"):
        status, ruw, _ = kind.http.ruw("GET", REC + pad, {"limit": 50})
        tekst = ruw.decode().replace("-", "")
        eis(status == 200 and sintel.replace("-", "") not in tekst, f"Sintel zichtbaar in {pad} voor het kind")
        if pad == "/onboarding/candidates":
            eis(ids["Ook vrij"].replace("-", "") in tekst, "de startkeuzes van het kind zijn leeg")
    meet("kind_ziet_sintel_niet", "home en onboarding/candidates zonder Sintel (NL-12) bij MaxParentalRating 6")
    for route in ("why", "similar"):
        verborgen = kind.http.ruw("GET", f"{REC}/items/{sintel}/{route}")
        onbestaand = kind.http.ruw("GET", f"{REC}/items/{uuid.uuid4()}/{route}")
        eis(verborgen[0] == onbestaand[0] == 404 and zonder_trace(verborgen[1]) == zonder_trace(onbestaand[1]),
            f"{route}: verborgen en onbestaand verschillen")
    meet("verborgen_gelijk_aan_onbestaand", "why en similar: zelfde 404, code, melding en details")
    for route in ("why", "similar"):
        eis(kijker.http.ruw("GET", f"{REC}/items/{sintel}/{route}")[0] == 200, f"{route} van Sintel faalt voor de volwassene")
    status, ruw, _ = kijker.http.ruw("GET", REC + "/onboarding/candidates", {"limit": 50})
    eis(status == 200 and str(uuid.UUID(sintel)) in ruw.decode(), "Sintel ontbreekt in de startkeuzes van de volwassene")
    status, ruw, _ = kijker.http.ruw("GET", REC + "/home", {"limit": 50})
    eis(status == 200 and str(uuid.UUID(sintel)) in ruw.decode(), "Sintel ontbreekt in de thuisrij van de volwassene")
    meet("volwassene_ziet_sintel", "why/similar 200 en Sintel in de eigen startkeuzes en thuisrij")
    keuzes, etag = instellingen(kind)
    eis(not keuzes["household_share_mine"] and not keuzes["household_use_others"] and keuzes["evaluation_opt_out"]
        and set(keuzes["locked_fields"]) >= {"household_share_mine", "household_use_others"}, "kinderprofiel niet vergrendeld")
    status, fout = zet(kind, REC + "/settings/me", {"household_share_mine": True}, etag)
    eis(status == 403 and fout["details"]["reason"] == "kid_profile", f"kind kon de opt-in zetten (HTTP {status})")
    meet("kind_vergrendeld", "alles uit en vergrendeld; opt-in zetten HTTP 403 kid_profile")
    for veld in ("household_share_mine", "household_use_others"):
        status, fout = zet(beheer, f"{REC}/admin/users/{kijker.id}/settings", {veld: True}, '"x"')
        eis(status == 403 and fout["details"]["reason"] == "consent_required_from_user", f"beheerder zette {veld} (HTTP {status})")
    meet("beheerder_geen_toestemming", "household_* true namens een ander: HTTP 403 consent_required_from_user")
    kind_voor = instellingen(kind)
    eigen, etag = instellingen(kijker)
    status, nieuw = zet(kijker, REC + "/settings/me", {"userId": kind.id, "user_id": kind.id, "household_use_others": True}, etag)
    eis(status == 200 and nieuw["household_use_others"] and not eigen["household_use_others"], "eigen instelling niet gezet")
    eis(instellingen(kind) == kind_voor, "een userId in de body wijzigde een ander profiel")
    status, ruw, _ = kijker.http.ruw("GET", REC + "/settings/me", {"userId": kind.id})
    eis(status == 200 and json.loads(ruw) == nieuw, "een userId in de query gaf een ander profiel")
    meet("idor_eigen_profiel", "userId in query en body genegeerd; het kinderprofiel bleef gelijk")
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
        with tempfile.TemporaryDirectory(prefix="jl-f2p-", dir=args.werkmap) as tmp, ExitStack() as opslag:
            werk = Path(tmp)
            media = werk / "media"
            maak_corpus(media, args.stock_image)
            wachtwoord = uuid.uuid4().hex
            opslag.enter_context(appopslag(args.stock_image, werk / "plugin", plugin=args.plugin_map))
            with draai("plugin", args.image, werk / "plugin", media) as server:
                beheer, kijker, kind, ids = zaai(server, wachtwoord)
                voor = [kijkdata(kijker, ids), kijkdata(kind, ids, kind=True)]
                fase = "proef"
                proef(server, wachtwoord, beheer, kijker, kind, ids, meet)
                eis(voor == [kijkdata(kijker, ids), kijkdata(kind, ids, kind=True)], "kijkgegevens verschillen na de proef")
                meet("kijkgegevens", "kijkrecords van volwassene en kind gelijk voor en na de proef")
            eis(CHECKS <= uit.keys(), "een verplichte proef ontbreekt")
    except Exception as exc:
        # HTTP-fouten kunnen antwoorden met een sessiesleutel bevatten. Alleen eigen meldingen en het type tonen.
        fout = str(exc) if type(exc) is ValueError else type(exc).__name__
        eigen = [regel for regel in traceback.extract_tb(exc.__traceback__) if regel.filename == __file__ and regel.name != "eis"]
        plek = f"{eigen[-1].name}/{eigen[-1].lineno}" if eigen else fase
        status = f" HTTP {exc.status}" if hasattr(exc, "status") else ""
        uit["fout"] = f"{fase} ({plek}): {fout}{status}"
    args.rapport.write_text(json.dumps(uit, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(uit.get("fout", f"{len(uit)} controles uitgevoerd"))
    return int("fout" in uit)


if __name__ == "__main__":
    sys.exit(main())
