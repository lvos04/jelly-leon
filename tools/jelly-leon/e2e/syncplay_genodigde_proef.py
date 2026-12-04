#!/usr/bin/env python3
"""Rooktest stock-web tegen de Jelly Leon-image: een genodigde ziet de groep in de gewone SyncPlay-lijst en kan joinen.

S-G3-27 stap 5 (aanvulling op S-G3-17, B03-022). De webclient van de image (de stock-client) vraagt precies
`GET /SyncPlay/List` en `POST /SyncPlay/Join`; deze proef stuurt dezelfde verzoeken met de client-kop van de stock-web
en toetst de uitnodigingsketen van Watch Together op een wegwerpserver met alle modules aan:

  1. eigenaar maakt een groep en zet de zichtbaarheid op `prive`;
  2. een tweede huishoudaccount ziet de groep niet in `/SyncPlay/List` (negatief) en joinen levert geen lidmaatschap op;
  3. de eigenaar nodigt dat account uit (E4); het ziet de groep nu in de gewone lijst, de uitnodiging staat open (E6);
  4. het account joint via `/SyncPlay/Join` (accepteren) en staat in de deelnemerslijst; de uitnodiging is geaccepteerd.

Exitcode 0 = alle controles groen. Alleen een lokale testserver met synthetische gebruikers; Sim, geen echte client.
"""

from __future__ import annotations

import argparse
import json
import sys
import uuid
from datetime import UTC, datetime
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO / "tools" / "b03-harnas"))

from b03h import meetslot  # noqa: E402
from b03h.diffrun import zet_alle_modules_aan  # noqa: E402
from b03h.jfapi import CLIENT, Http  # noqa: E402
from b03h.stock import GEBRUIKER, WACHTWOORD, StockServer  # noqa: E402

GROEPNAAM = "Proefgroep genodigde"


def sleutel() -> dict[str, str]:
    return {"Idempotency-Key": str(uuid.uuid4())}


def lid(server: StockServer, naam: str, recht: str) -> tuple[str, Http]:
    assert server.jf
    uid = server.jf.gebruiker(naam, WACHTWOORD, {"SyncPlayAccess": recht, "IsHidden": False})
    apparaat = CLIENT.replace('DeviceId="jl-b03016-harnas"', f'DeviceId="{naam}"')
    api = Http(server.url, {"Authorization": apparaat})
    auth = api.doe("POST", "/Users/AuthenticateByName", body={"Username": naam, "Pw": WACHTWOORD})
    api.headers["Authorization"] = apparaat + ', Token="' + auth["AccessToken"] + '"'
    return uid, api


def norm(g: str) -> str:
    return g.replace("-", "").lower()


def in_lijst(api: Http, groep: str) -> bool:
    return any(g["GroupId"] == groep for g in api.doe("GET", "/SyncPlay/List"))


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    p.add_argument("--image", required=True)
    p.add_argument("--rapport", type=Path)
    a = p.parse_args(argv)
    controles: list[dict[str, object]] = []

    def toets(naam: str, ok: bool, detail: str = "") -> None:
        controles.append({"controle": naam, "ok": bool(ok), "detail": detail})
        print(f"[{'OK  ' if ok else 'FOUT'}] {naam}: {detail}")

    begin = datetime.now(UTC).isoformat()
    with meetslot.exclusief_slot():
        server = StockServer("syncplay-genodigde", image=a.image, gpu=False, koppelingen={})
        try:
            server.start()
            assert server.jf
            server.jf.wizard(GEBRUIKER, WACHTWOORD)
            server.jf.login(GEBRUIKER, WACHTWOORD)
            modules = zet_alle_modules_aan(server.jf.a)
            toets("alle modules aan", "watch" in modules, ", ".join(modules))
            _, eigenaar = lid(server, "eigenaar", "CreateAndJoinGroups")
            uid_gast, genodigde = lid(server, "genodigde", "JoinGroups")
            capaciteit = eigenaar.doe("GET", "/media/v1/watch/capabilities")
            toets("Watch Together-decorator actief", capaciteit.get("decorator_active") is True, str(capaciteit.get("decorator_active")))
            groep = eigenaar.doe("POST", "/SyncPlay/New", body={"GroupName": GROEPNAAM})["GroupId"]
            groepen = eigenaar.doe("GET", "/media/v1/watch/groups")["items"]
            gelijk = [g for g in groepen if g["group_id"].replace("-", "").lower() == groep.replace("-", "").lower()]
            toets("groep zichtbaar voor de eigenaar in E1", len(gelijk) == 1, f"{len(groepen)} groep(en)")
            etag = gelijk[0]["etag"]
            eigenaar.doe("PUT", f"/media/v1/watch/groups/{groep}/meta", body={"visibility": "prive"}, headers={"If-Match": etag, **sleutel()})
            toets("negatief: zonder uitnodiging staat de privégroep niet in de gewone lijst", not in_lijst(genodigde, groep))
            genodigde.ruw("POST", "/SyncPlay/Join", body={"GroupId": groep})
            deelnemers = eigenaar.doe("GET", f"/SyncPlay/{groep}")["Participants"]
            toets("negatief: join zonder uitnodiging maakt geen lid", "genodigde" not in deelnemers, f"deelnemers={len(deelnemers)}")
            status, antwoord, _ = eigenaar.ruw(
                "POST", f"/media/v1/watch/groups/{groep}/invites", body={"user_ids": [uid_gast]}, headers=sleutel()
            )
            toets("uitnodiging aangemaakt (E4)", status == 201, f"HTTP {status}; {antwoord[:300]!r}")
            toets("met uitnodiging staat de groep in de gewone SyncPlay-lijst", in_lijst(genodigde, groep))
            open_ = [u for u in genodigde.doe("GET", "/media/v1/watch/invites")["items"] if norm(u["group_id"]) == norm(groep)]
            toets("uitnodiging staat open (E6)", len(open_) == 1 and open_[0]["status"] == "open")
            status, _, _ = genodigde.ruw("POST", "/SyncPlay/Join", body={"GroupId": groep})
            deelnemers = eigenaar.doe("GET", f"/SyncPlay/{groep}")["Participants"]
            toets(
                "de genodigde joint via de gewone route",
                status in (200, 204) and "genodigde" in deelnemers,
                f"HTTP {status}; deelnemers={len(deelnemers)}",
            )
            na = [u for u in genodigde.doe("GET", "/media/v1/watch/invites")["items"] if norm(u["group_id"]) == norm(groep)]
            toets(
                "join geldt als accepteren",
                len(na) == 1 and na[0]["status"] == "geaccepteerd",
                ",".join(u["status"] for u in na) or "niet in de lijst",
            )
            genodigde.ruw("POST", "/SyncPlay/Leave")
            eigenaar.ruw("POST", "/SyncPlay/Leave")
        finally:
            server.verwijder()
    ok = all(c["ok"] for c in controles)
    print(f"RESULTAAT: {'GESLAAGD' if ok else 'MISLUKT'} ({sum(1 for c in controles if c['ok'])}/{len(controles)})")
    if a.rapport:
        a.rapport.write_text(
            json.dumps(
                {
                    "schema": "jelly-leon/syncplay-genodigde/1",
                    "begin": begin,
                    "image": a.image,
                    "controles": controles,
                    "validatie": "Sim-getest (lokale testserver)",
                },
                indent=1,
            )
            + "\n",
            encoding="utf-8",
        )
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
