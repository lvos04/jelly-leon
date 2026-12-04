#!/usr/bin/env python3
"""B03-011 (serverdeel, S-G4-51). Offline downloaden: rechten, verlopen en uitgezet account via echte serverroutes.

A-VERKEN: upstream dwingt dit al af (Items/{id}/Download: beleid EnableContentDownloading, zichtbaarheid per gebruiker,
tokencontrole en geblokkeerde accounts in AuthService). Deze proef voegt geen gedrag toe; hij legt het gedrag vast op een
wegwerpserver met synthetische media, zodat een latere upstream-sync of plugin-wijziging het niet ongemerkt verandert.

Negatief: (a) een uitgezet account start geen nieuwe download (oude token en nieuwe aanmelding); (b) een kind krijgt voor
een item boven zijn grens exact hetzelfde antwoord als voor een onbestaand item; (c) een ingetrokken token geeft geen
download, en een ingetrokken recht werkt direct door op een bestaande token ("verlopen rechten"); (d) een gebruiker
die mag downloaden, kan dat nog en krijgt de bytes van het bestand. De kijkgegevens zijn na de proef gelijk aan ervoor.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import sys
import tempfile
import traceback
import uuid
from contextlib import ExitStack
from pathlib import Path

from plugin_proef import TOESTEL_BEHEER, client
from b03h.jfapi import Http  # noqa: E402,I001 - plugin_proef zet het zoekpad
from profiel_proef import kijkdata, maak_corpus
from profiel_proef import zaai as zaai_bibliotheek
from similar_proef import appopslag, draai, eis, sessie

KIND = "Kind-Download-4183"
UITGEZET = "Uitgezet-Download-4183"
INTREKKER = "Intrekker-Download-4183"
CHECKS = {"mag_downloaden", "uitgezet_account", "kind_boven_grens", "token_ingetrokken", "recht_ingetrokken",
          "geen_token", "kijkgegevens"}


def download(wie, item):
    return wie.http.ruw("GET", f"/Items/{item}/Download")


def zonder_trace(ruw: bytes) -> bytes:
    """Het foutantwoord zonder de per verzoek verschillende traceId; leeg blijft leeg."""
    if not ruw:
        return ruw
    inhoud = json.loads(ruw)
    if isinstance(inhoud, dict):
        inhoud.pop("traceId", None)
    return json.dumps(inhoud, sort_keys=True).encode()


def zet_beleid(beheer, wie, **velden):
    beleid = beheer.http.doe("GET", "/Users/" + wie.id)["Policy"]
    beheer.http.doe("POST", f"/Users/{wie.id}/Policy", body={**beleid, **velden})


def zaai(server, wachtwoord):
    beheer, kijker, kind, ids = zaai_bibliotheek(server, wachtwoord)
    for naam in (UITGEZET, INTREKKER):
        beheer.http.doe("POST", "/Users/New", body={"Name": naam, "Password": wachtwoord})
    return beheer, kijker, kind, ids


def proef(server, wachtwoord, beheer, kijker, kind, ids, meet):
    sintel, vrij = ids["Sintel"], ids["Vrij"]
    sha = hashlib.sha256((server.media / "films" / "Vrij" / "Vrij.mkv").read_bytes()).hexdigest()

    # (d) wie mag, kan dat nog, met de bytes van het bronbestand.
    status, ruw, _ = download(kijker, vrij)
    eis(status == 200 and hashlib.sha256(ruw).hexdigest() == sha, f"toegestane download faalt (HTTP {status})")
    status, ruw, _ = download(kijker, sintel)
    eis(status == 200 and ruw, f"toegestane download van Sintel faalt (HTTP {status})")
    status, ruw, _ = kind.http.ruw("GET", f"/Items/{vrij}/Download")
    eis(status == 200 and hashlib.sha256(ruw).hexdigest() == sha, "het kind kan een vrij item niet downloaden")
    meet("mag_downloaden", "volwassene: 200 met gelijke sha256 voor twee items; kind: 200 voor een item binnen de grens")

    # (b) boven de grens = onbestaand.
    verborgen = download(kind, sintel)
    onbestaand = download(kind, str(uuid.uuid4()))
    eis(verborgen[0] == onbestaand[0] == 404 and zonder_trace(verborgen[1]) == zonder_trace(onbestaand[1]),
        f"verborgen ({verborgen[0]}) en onbestaand ({onbestaand[0]}) verschillen")
    eis(not verborgen[1] or len(verborgen[1]) < 4096, "het antwoord op een verborgen item bevat bestandsinhoud")
    meet("kind_boven_grens", "Sintel (NL-12) bij MaxParentalRating 6: HTTP 404, gelijk aan een onbestaand item")

    # (c) ingetrokken token en ingetrokken recht.
    intrekker = sessie(server, INTREKKER, wachtwoord)
    eis(download(intrekker, vrij)[0] == 200, "de intrekker kan voor het intrekken niet downloaden")
    eis(intrekker.http.ruw("POST", "/Sessions/Logout")[0] in (200, 204), "afmelden mislukte")
    status, ruw, _ = download(intrekker, vrij)
    eis(status == 401 and len(ruw) < 4096, f"ingetrokken token gaf HTTP {status}")
    meet("token_ingetrokken", "na afmelden geeft dezelfde token HTTP 401 en geen bytes")
    zet_beleid(beheer, kijker, EnableContentDownloading=False)
    status, ruw, _ = download(kijker, vrij)
    eis(status == 403 and len(ruw) < 4096, f"ingetrokken downloadrecht gaf HTTP {status}")
    zet_beleid(beheer, kijker, EnableContentDownloading=True)
    eis(download(kijker, vrij)[0] == 200, "herstel van het recht werkt niet")
    meet("recht_ingetrokken", "EnableContentDownloading uit: HTTP 403 op een bestaande token; weer aan: 200")

    # (a) uitgezet account.
    uitgezet = sessie(server, UITGEZET, wachtwoord)
    eis(download(uitgezet, vrij)[0] == 200, "het testaccount kan voor het uitzetten niet downloaden")
    zet_beleid(beheer, uitgezet, IsDisabled=True)
    status, ruw, _ = download(uitgezet, vrij)
    eis(status in (401, 403) and len(ruw) < 4096, f"uitgezet account: oude token gaf HTTP {status}")
    nieuw = server_inlog(server, UITGEZET, wachtwoord)
    eis(nieuw in (401, 403), f"uitgezet account kon opnieuw aanmelden (HTTP {nieuw})")
    meet("uitgezet_account", f"oude token HTTP {status}, nieuwe aanmelding HTTP {nieuw}, geen bytes")

    anoniem = sessie_zonder_token(server).ruw("GET", f"/Items/{vrij}/Download")
    eis(anoniem[0] == 401 and len(anoniem[1]) < 4096, f"download zonder token gaf HTTP {anoniem[0]}")
    meet("geen_token", "zonder token HTTP 401")


def sessie_zonder_token(server):
    return Http(server.url, client(TOESTEL_BEHEER, "jl-proef-anoniem"))


def server_inlog(server, naam, wachtwoord):
    return sessie_zonder_token(server).ruw("POST", "/Users/AuthenticateByName", body={"Username": naam, "Pw": wachtwoord})[0]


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
        with tempfile.TemporaryDirectory(prefix="jl-dl-", dir=args.werkmap) as tmp, ExitStack() as opslag:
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
