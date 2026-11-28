"""Meter voor de bestandspas (ADR-0017 punt 6): `python3 -IB meter.py <fd> <programma> <argument>...`.

Start het programma als kind (zelfde procesgroep, zelfde pijpen) en schrijft na afloop één JSON-regel naar `<fd>`: de
exitcode en wat het kind las volgens `/proc/<pid>/io`. Na het opruimen telt de kernel de tellers van een kind op bij die
van de ouder, en de meter zelf leest in die tijd niets: het verschil in `/proc/self/io` is dus precies het kind (ook het
laden van het programma). Een stopgezet kind (zombie) is voor dezelfde gebruiker niet meer leesbaar; zo blijft ook de
laatste leesactie meegeteld. Alleen de standaardbibliotheek; als script gestart, dus zonder zoekpad naar de werker.
"""

import json
import os
import subprocess
import sys


def tellers() -> dict[str, int]:
    with open("/proc/self/io") as bestand:
        return {sleutel: int(waarde) for sleutel, waarde in (regel.split(": ") for regel in bestand.read().splitlines())}


def main(argv: list[str]) -> int:
    uit = int(argv[0])
    os.set_inheritable(uit, False)
    voor = tellers()
    try:
        # close_fds=False: het kind krijgt precies de pijpen die de werker aan de meter gaf.
        code = subprocess.call(argv[1:], close_fds=False)
    except OSError:
        code = 127
    na = tellers()
    with os.fdopen(uit, "w") as bestand:
        bestand.write(json.dumps({"exitcode": code, "rchar": na["rchar"] - voor["rchar"],
                                  "read_bytes": na["read_bytes"] - voor["read_bytes"]}) + "\n")
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
