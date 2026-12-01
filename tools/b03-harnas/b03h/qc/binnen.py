"""Draait in het jelly-leon-image (S-G3-12): de echte werker (jl_werker.kwaliteit) op elk bestand uit een lijst.

Per bestand niveau 1,5 en niveau 2 (alle brokken van 10 min achter elkaar, zoals de plugin ze plant). De ruwe feiten gaan
als één JSON per bestand naar de uitvoermap; de media zijn alleen-lezen gekoppeld. Alleen standaardbibliotheek.
Gebruik: python3 binnen.py <lijst.json> <uitmap>   (lijst: [{"id": .., "pad": ..}])
"""

import hashlib
import json
import sys
import time
from pathlib import Path

from jl_werker import bestandspas, bewaking, kwaliteit


def pas(taken, pad: str, niveau: str, van: float | None = None) -> dict:
    verzoek = {"taak": "kwaliteit", "bron": pad, "niveau": niveau, **({"van_s": van} if van is not None else {})}
    try:
        return {"klaar": kwaliteit.voer_uit(taken, verzoek)}
    except bestandspas.PasFout as fout:
        return {"fout": fout.code}


def main(lijst: str, uit: str) -> int:
    taken, doel = bewaking.Taken(), Path(uit)
    for item in json.loads(Path(lijst).read_text(encoding="utf-8")):
        naam = doel / (hashlib.sha256(item["id"].encode()).hexdigest()[:24] + ".json")
        if naam.exists():
            continue  # hervatbaar
        begin = time.monotonic()
        resultaat = {"id": item["id"], "niveau_1_5": pas(taken, item["pad"], "1.5"), "niveau_2": []}
        van = 0.0
        for _ in range(1000):
            brok = pas(taken, item["pad"], "2", van)
            resultaat["niveau_2"].append(brok)
            volledig = (brok.get("klaar") or {}).get("volledig")
            if not volledig or volledig["laatste"]:
                break
            van = volledig["tot_s"]
        resultaat["duur_s"] = round(time.monotonic() - begin, 3)
        naam.write_text(json.dumps(resultaat, ensure_ascii=False), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1], sys.argv[2]))
