"""S-G4-04 (B03-064): de MediaGuard-viewerclient van Jelly Leon tegen de échte MediaGuard-image.

Start een wegwerpcontainer van MediaGuard (eigen naam, tmpfs, geen gepubliceerde poort), maakt een beheerder en een
viewer- en operatorsleutel aan en draait dan de gebouwde contracttests (``MediaGuardContractTests``) in de SDK-container,
in de netwerkruimte van MediaGuard. Twee fasen: ``basis`` (viewer, 401, 403, operator) en daarna ``429`` (na tien foute
sleutels weigert MediaGuard elk verzoek van dit adres een tijd). De sleutels gaan alleen via de omgeving naar de
testcontainer en worden nooit getoond (V-094). De container wordt altijd opgeruimd.

Vooraf bouwen: ``dotnet build plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests -c Release``. Zwaar: via de
stackslot-wrapper draaien. Alleen tegen een wegwerpcontainer, nooit tegen een echte MediaGuard.
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
IMAGE = "ghcr.io/lvos04/mediaguard-core:1.3.3-aio"
SDK = ("mcr.microsoft.com/dotnet/sdk:10.0.403"
       "@sha256:212fe4cb74627d5adf9817a4088906ae3edff1bd853bb27565d4b46731efe61e")
DLL = "plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/bin/Release/net10.0/Jellyfin.Plugin.JellyLeon.Tests.dll"
URL = "http://127.0.0.1:30080"
PY = "/opt/venv/bin/python"

# Draait ín de MediaGuard-container (alleen standaardbibliotheek): beheerder, dan een viewer- en een operatorsleutel.
SEED = r"""
import json, secrets, urllib.request
from http.cookiejar import CookieJar
api = "http://127.0.0.1:30080/api/v1"
open_ = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(CookieJar())).open
def roep(methode, pad, body=None, kop=None):
    data = None if body is None else json.dumps(body).encode()
    verzoek = urllib.request.Request(api + pad, data=data, method=methode,
                                     headers={"Content-Type": "application/json", **(kop or {})})
    with open_(verzoek, timeout=10) as antwoord:
        return json.load(antwoord)
assert roep("GET", "/auth/setup-status")["needs_setup"] is True
inlog = {"username": "contract-beheer", "password": secrets.token_urlsafe(32)}
roep("POST", "/auth/setup", inlog)
sessie = roep("POST", "/auth/login", inlog)
kop = {"X-CSRF-Token": sessie["csrf_token"]}
sleutels = {}
for rol in ("viewer", "operator"):
    nieuw = roep("POST", "/auth/api-keys", {"name": "jl-contract-" + rol, "role": rol}, kop)
    assert nieuw["role"] == rol
    sleutels[rol] = nieuw["key"]
print(json.dumps(sleutels))
"""

HEALTH = ("import json,urllib.request;"
          "print(json.load(urllib.request.urlopen('http://127.0.0.1:30080/api/v1/health',timeout=3)).get('status'))")


def docker(*args: str, invoer: str | None = None, check: bool = True, timeout: int = 120) -> subprocess.CompletedProcess[str]:
    uit = subprocess.run(["docker", *args], input=invoer, capture_output=True, text=True, timeout=timeout, check=False)
    if check and uit.returncode != 0:
        # Alleen de eerste regel van stderr: nooit sleutels of omgeving tonen.
        raise RuntimeError(f"docker {args[0]} mislukt (exit {uit.returncode}): {uit.stderr.strip().splitlines()[:1]}")
    return uit


def wacht_op_health(naam: str, seconden: int) -> None:
    einde = time.monotonic() + seconden
    while time.monotonic() < einde:
        if docker("exec", naam, PY, "-c", HEALTH, check=False, timeout=15).stdout.strip() == "ok":
            return
        time.sleep(2)
    raise RuntimeError("MediaGuard werd niet gezond binnen de wachttijd")


def fase(naam: str, sdk: str, fase_naam: str, sleutels: dict[str, str]) -> int:
    omgeving = {**os.environ, "JL_MG_CONTRACT_URL": URL, "JL_MG_CONTRACT_FASE": fase_naam,
                "JL_MG_VIEWER_KEY": sleutels["viewer"], "JL_MG_OPERATOR_KEY": sleutels["operator"]}
    opdracht = ["docker", "run", "--rm", "--init", "--network", f"container:{naam}", "-u", "568:568",
                "-e", "HOME=/th", "-e", "TMPDIR=/th/tmp", "-e", "DOTNET_CLI_TELEMETRY_OPTOUT=1", "-e", "DOTNET_NOLOGO=1",
                # Zonder waarde: Docker neemt ze uit de omgeving van dit proces, zo staan ze niet op de opdrachtregel.
                "-e", "JL_MG_CONTRACT_URL", "-e", "JL_MG_CONTRACT_FASE", "-e", "JL_MG_VIEWER_KEY", "-e", "JL_MG_OPERATOR_KEY",
                "--tmpfs", "/th:rw,mode=0755,uid=568,gid=568", "-v", f"{ROOT}:/src:ro", "-w", "/src",
                "--memory", "4g", "--cpus", "4", sdk, "sh", "-c",
                'mkdir -m 700 /th/tmp && dotnet test "$0" --filter "FullyQualifiedName~MediaGuardContractTests"', DLL]
    uit = subprocess.run(opdracht, env=omgeving, capture_output=True, text=True, timeout=900, check=False)
    tekst = uit.stdout + uit.stderr
    for sleutel in sleutels.values():
        tekst = tekst.replace(sleutel, "***")
    kop = ("Passed!", "Failed!", "Failed ", "Skipped ", "Assert", "Expected", "Actual")
    regels = [r for r in tekst.splitlines() if r.strip().startswith(kop)]
    print(f"[{fase_naam}]", *(regels or tekst.splitlines()[-5:]), sep="\n  ", flush=True)
    return uit.returncode


def main() -> int:
    p = argparse.ArgumentParser(description="MediaGuard-viewerclient tegen de echte MediaGuard-image (S-G4-04).")
    p.add_argument("--image", default=IMAGE)
    p.add_argument("--sdk-image", default=SDK)
    p.add_argument("--wachttijd", type=int, default=180)
    args = p.parse_args()
    if not (ROOT / DLL).is_file():
        print("Gebouwde testassembly ontbreekt; bouw eerst de testprojecten.", file=sys.stderr)
        return 2
    naam = f"jl-sg404-mgcontract-{os.getpid()}"
    beeld = docker("image", "inspect", "--format", "{{.Id}}", args.image).stdout.strip()
    print(f"MediaGuard-image {args.image} ({beeld[:19]}), container {naam}", flush=True)
    try:
        docker("run", "-d", "--name", naam, "--user", "568:568", "-e", "TZ=UTC",
               "-e", "MG_START_BACKGROUND=0", "-e", "MG_DEV_AUTH_BYPASS=0",
               "--tmpfs", "/config:uid=568,gid=568,mode=0700", "--tmpfs", "/work:uid=568,gid=568,mode=0700",
               "--tmpfs", "/data:uid=568,gid=568,mode=0700", "--memory", "2g", args.image)
        wacht_op_health(naam, args.wachttijd)
        sleutels = json.loads(docker("exec", "-i", naam, PY, "-", invoer=SEED, timeout=60).stdout)
        if set(sleutels) != {"viewer", "operator"} or not all(s.startswith("mgk_") for s in sleutels.values()):
            raise RuntimeError("onverwachte sleutels uit de seed")
        codes = [fase(naam, args.sdk_image, f, sleutels) for f in ("basis", "429")]
        print(f"exitcodes basis={codes[0]} 429={codes[1]}", flush=True)
        return 0 if codes == [0, 0] else 1
    finally:
        docker("rm", "-f", naam, check=False)
        resten = docker("ps", "-a", "--filter", f"name={naam}", "--format", "{{.Names}}", check=False).stdout.strip()
        print("opgeruimd" if not resten else f"LET OP: container {resten} staat er nog", flush=True)


if __name__ == "__main__":
    sys.exit(main())
