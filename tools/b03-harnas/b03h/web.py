"""Brug naar het Node/Playwright-harnas (playwright/harnas.mjs)."""

from __future__ import annotations

import json
import math
import os
import subprocess
import tempfile
from pathlib import Path
from typing import Any

WEB = Path(__file__).resolve().parents[1] / "playwright"
UA = {
    "webos": "Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/108.0.5359.211 Safari/537.36 "
             "WebAppManager",
    "tizen": "Mozilla/5.0 (SMART-TV; LINUX; Tizen 8.0) AppleWebKit/537.36 (KHTML, like Gecko) 120.0.6099.5/8.0 TV Safari/537.36",
}


# Stilte-orakel (spike F5-S2 (f)): -60 dBFS als piekdrempel, minstens 1 s voortgang (10 monsters per 100 ms).
STILTE_DREMPEL = 0.001
MIN_MONSTERS = 10


def audio_oordeel(audio: dict[str, Any] | None, heeft_audio: bool | None) -> bool | str | None:
    """True = audio niet stil, False = stil, None = geen audiospoor, 'niet gemeten' = de AnalyserNode mat niet genoeg."""
    if heeft_audio is False:
        return None
    if not audio or audio.get("fout") or audio.get("staat") != "running" or (audio.get("monsters") or 0) < MIN_MONSTERS:
        return "niet gemeten"
    return float(audio.get("piek") or 0) > STILTE_DREMPEL


def piek_dbfs(audio: dict[str, Any] | None) -> float | None:
    piek = float((audio or {}).get("piek") or 0)
    return round(20 * math.log10(piek), 1) if piek > 0 else None


class WebFout(RuntimeError):
    pogingen: int = 0


def harnas(opdracht: str, cfg: dict[str, Any], timeout: float = 1800, pogingen: int = 2) -> dict[str, Any]:
    """Draait het Playwright-harnas; een fout vóór het eerste item (inloggen) wordt één keer opnieuw geprobeerd."""
    for poging in range(pogingen):
        try:
            resultaat = _harnas(opdracht, cfg, timeout)
            resultaat["harnaspogingen"] = poging + 1
            return resultaat
        except WebFout as fout:
            fout.pogingen = poging + 1
            if poging == pogingen - 1:
                raise
        except subprocess.TimeoutExpired as fout:
            fout.pogingen = poging + 1
            raise
    raise AssertionError("onbereikbaar")


def _harnas(opdracht: str, cfg: dict[str, Any], timeout: float) -> dict[str, Any]:
    if not (WEB / "node_modules" / "playwright").exists():
        raise WebFout(f"Playwright ontbreekt: draai eerst `npm ci` in {WEB}")
    with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as f:
        json.dump(cfg, f)
        pad = f.name
    try:
        uit = subprocess.run(["node", str(WEB / "harnas.mjs"), opdracht, pad], capture_output=True, text=True,
                             timeout=timeout, cwd=WEB, env={**os.environ, "NODE_NO_WARNINGS": "1"}, check=False)
    finally:
        os.unlink(pad)
    regels = [r for r in uit.stdout.splitlines() if r.startswith("{")]
    if not regels:
        raise WebFout(f"harnas gaf geen JSON (exit {uit.returncode}): {uit.stderr[-600:]}")
    data = json.loads(regels[-1])
    if data.get("fout") and not data.get("items"):
        raise WebFout(f"harnas faalde: {data['fout']}")
    for item in data.get("items") or []:
        if "audio" in item:
            item["audio_niet_stil"] = audio_oordeel(item["audio"], item.get("heeft_audio"))
            item["audio_piek_dbfs"] = piek_dbfs(item["audio"])
    return data
