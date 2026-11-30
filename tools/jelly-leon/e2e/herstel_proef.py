#!/usr/bin/env python3
"""JLT-16 en JLT-17 (live deel). Export, vergeten en herstel in een nieuwe container; daarna een afgekapte eigen database.

Op een wegwerpserver met synthetische films en alleen de module Recommendations aan:
1. de kijker geeft feedback; de beheerder maakt een export (sha256 uit GET /exports);
2. de kijker vergeet zijn gegevens: zijn feedbacklijst is leeg;
3. de server stopt; als 568 wordt het exportbestand met `sha256sum -c` gecontroleerd en teruggezet als
   recommendations.db (zoals B03-033_AANBEVELINGEN_OPSLAG.md "Herstel"); een nieuwe container start op dezelfde datamap
   en de kijker ziet weer precies de feedback van het exportmoment;
4. in dezelfde container houdt een tweede proces (als 568) recommendations.db exclusief vergrendeld: de aanbevelingsroutes
   geven geen gesimuleerd succes en Jellyfin blijft werken; na het loslaten werken de routes weer;
5. de server stopt; recommendations.db wordt afgekapt tot 4096 bytes; een nieuwe container start: de aanbevelingsroutes
   geven geen gesimuleerd succes, terwijl /Items, Similar en de kijkgegevens van Jellyfin gewoon blijven werken;
6. `sha256sum -c` van het mediacorpus vóór en na.
"""

from __future__ import annotations

import argparse
import json
import os
import sqlite3
import subprocess
import sys
import tempfile
import traceback
import uuid
from contextlib import ExitStack, closing
from pathlib import Path

from feedback_proef import REC, kijkdata, maak_corpus, post, zaai
from plugin_proef import BEHEER, KIJKER, docker
from similar_proef import appopslag, draai, eis, schakel, sessie

DATA = "/doel/config/data/jelly-leon/recommendations"
CHECKS = {"export", "vergeten", "herstel_nieuwe_container", "vergrendelde_db", "na_vergrendeling", "afgekapte_db",
          "jellyfin_blijft_werken", "kijkgegevens", "corpus"}


def feedback(wie) -> list[tuple]:
    return sorted((f["item_id"], f["kind"], f.get("scope"), f.get("genre")) for f in wie.http.doe("GET", REC + "/feedback")["items"])


def als568(stock: str, werk: Path, script: str) -> str:
    """Bestandswerk in de datamap van de app-gebruiker (modus 0700), zonder netwerk."""
    return docker("run", "--rm", "--network", "none", "--user", "568:568", "--cap-drop", "ALL", "--security-opt",
                  "no-new-privileges", "--entrypoint", "/bin/sh", "-v", f"{werk}:/doel", stock, "-ec", script).stdout


def storing(beheer, kijker, ids, naam):
    """Geen gesimuleerd succes uit de eigen db; /Items en Similar van Jellyfin blijven werken."""
    codes = {}
    for wie, pad in ((kijker, "/home"), (kijker, "/feedback"), (beheer, "/status")):
        status, ruw, _ = wie.http.ruw("GET", REC + pad)
        inhoud = json.loads(ruw) if ruw else {}
        codes[pad] = (status, inhoud.get("code") or inhoud.get("status"), (inhoud.get("details") or {}).get("reason"))
    eis(codes["/home"][0] >= 500 and codes["/feedback"][0] >= 500, f"{naam} gaf gesimuleerd succes: {codes}")
    eis(codes["/status"][0] >= 500 or codes["/status"][1] in ("down", "degraded"), f"status zonder storing: {codes}")
    items = kijker.http.doe("GET", "/Items", {"recursive": "true", "includeItemTypes": "Movie"})["Items"]
    status, _, _ = kijker.http.ruw("GET", "/Items/" + ids[sorted(ids)[2]] + "/Similar")
    eis(len(items) == len(ids) and status == 200, f"Jellyfin werkt niet meer met een {naam}")
    return codes, f"/Items {len(items)} films en /Items/{{id}}/Similar HTTP {status}"


def corpus(media: Path, manifest: Path, maak: bool) -> str:
    if maak:
        bestanden = sorted(str(p.relative_to(media)) for p in media.rglob("*") if p.is_file())
        uit = subprocess.run(["sha256sum", "--", *bestanden], cwd=media, capture_output=True, text=True, check=True).stdout
        manifest.write_text(uit, encoding="utf-8")
        return f"{len(bestanden)} bestanden"
    proc = subprocess.run(["sha256sum", "-c", "--strict", str(manifest)], cwd=media, capture_output=True, text=True, check=False)
    eis(proc.returncode == 0, "sha256sum -c van het mediacorpus faalt")
    regels = proc.stdout.strip().splitlines()
    return f"sha256sum -c: {sum(r.endswith(': OK') for r in regels)} van {len(regels)} bestanden OK"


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
        with tempfile.TemporaryDirectory(prefix="jl-f2h-", dir=args.werkmap) as tmp, ExitStack() as opslag:
            werk = Path(tmp)
            media, manifest = werk / "media", werk / "corpus.sha256"
            maak_corpus(media, args.stock_image)
            corpus(media, manifest, True)
            wachtwoord = uuid.uuid4().hex
            server_map = werk / "plugin"
            opslag.enter_context(appopslag(args.stock_image, server_map, plugin=args.plugin_map))
            with draai("plugin", args.image, server_map, media) as server:
                beheer, kijker, ids = zaai(server, wachtwoord)
                voor = kijkdata(kijker, ids)
                fase = "export"
                schakel(beheer, True)
                namen = sorted(ids)
                for naam, soort in ((namen[0], "not_interested"), (namen[1], "more_like_this")):
                    eis(post(kijker, REC + "/feedback", {"item_id": str(uuid.UUID(ids[naam])), "kind": soort})[0] == 201,
                        "feedback faalde")
                bij_export = feedback(kijker)
                status, ruw, _ = post(beheer, REC + "/export", {})
                eis(status == 202, f"export HTTP {status}")
                export = json.loads(ruw)["export_id"]
                sha = next(e["sha256"] for e in beheer.http.doe("GET", REC + "/exports") if e["export_id"] == export)
                meet("export", f"export 202 met {len(bij_export)} feedbackrecords van de kijker, sha256 in GET /exports")
                fase = "vergeten"
                eis(post(kijker, REC + "/me/forget", {"confirm": "WIS"})[0] == 200, "vergeten faalde")
                eis(feedback(kijker) == [], "na vergeten staat er nog feedback")
                meet("vergeten", f"{len(bij_export)} -> 0 feedbackrecords na me/forget")
            fase = "herstel"
            # Server gestopt: WAL-resten van de oude database horen niet bij het teruggezette bestand.
            uitvoer = als568(args.stock_image, server_map, "\n".join([
                f"cd {DATA}", f"test -f backups/{export}.db",
                f"echo '{sha}  backups/{export}.db' | sha256sum -c",
                "rm -f recommendations.db-wal recommendations.db-shm",
                f"cp backups/{export}.db recommendations.db"]))
            eis(uitvoer.strip().endswith(": OK"), "sha256sum -c van de export faalt")
            with draai("herstel", args.image, server_map, media) as server:
                beheer, kijker = sessie(server, BEHEER, wachtwoord), sessie(server, KIJKER, wachtwoord)
                eis(feedback(kijker) == bij_export, "na herstel wijkt de feedback af van het exportmoment")
                meet("herstel_nieuwe_container", f"sha256sum -c OK; nieuwe container ziet dezelfde {len(bij_export)} feedbackrecords")
                fase = "vergrendelde db"
                pad = server_map / DATA.removeprefix("/doel/") / "recommendations.db"
                with closing(sqlite3.connect(pad, timeout=5, isolation_level=None)) as slot:
                    slot.execute("PRAGMA locking_mode=EXCLUSIVE")
                    slot.execute("BEGIN EXCLUSIVE")
                    codes, jellyfin = storing(beheer, kijker, ids, "vergrendelde eigen db")
                    meet("vergrendelde_db", f"home, feedback en status: {codes}; {jellyfin}")
                    slot.execute("ROLLBACK")
                eis(feedback(kijker) == bij_export, "na het loslaten van de vergrendeling werkt /feedback niet of wijkt af")
                status, _, _ = kijker.http.ruw("GET", REC + "/home")
                eis(status == 200, f"/home na het loslaten HTTP {status}")
                meet("na_vergrendeling", f"/home HTTP {status} en dezelfde {len(bij_export)} feedbackrecords na het loslaten")
            fase = "afgekapte db"
            als568(args.stock_image, server_map, "\n".join([
                f"cd {DATA}", "rm -f recommendations.db-wal recommendations.db-shm",
                "head -c 4096 recommendations.db > kort.db", "mv kort.db recommendations.db"]))
            with draai("afgekapt", args.image, server_map, media) as server:
                beheer, kijker = sessie(server, BEHEER, wachtwoord), sessie(server, KIJKER, wachtwoord)
                codes, jellyfin = storing(beheer, kijker, ids, "afgekapte eigen db")
                meet("afgekapte_db", f"home, feedback en status: {codes}")
                meet("jellyfin_blijft_werken", jellyfin)
                eis(kijkdata(kijker, ids) == voor, "kijkgegevens verschillen na herstel en storing")
                meet("kijkgegevens", "kijkrecords van de kijker gelijk voor de proef en na herstel en storing")
            meet("corpus", corpus(media, manifest, False))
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
