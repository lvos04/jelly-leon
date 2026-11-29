"""De samenvatting van de pauzemeting (S-G1-36): mislukte metingen tellen mee, boven 5 s en een te grote marge vallen op."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

from planner_pauzemeting import samenvatting  # noqa: E402

GIB = 1024 ** 3


def test_telt_mislukt_boven_grens_en_marge():
    rondes = [{"pauze_s": 0.02, "cgroup_marge_bytes": GIB - 1}, {"pauze_s": 0.5, "cgroup_marge_bytes": GIB - 1},
              {"pauze_s": 5.01, "cgroup_marge_bytes": GIB}, {"fout": "niet_stil", "cgroup_marge_bytes": None}]
    s = samenvatting(rondes)
    assert (s["metingen"], s["geslaagd"], s["mislukt"], s["boven_grens"], s["marge_boven_1gib"]) == (4, 3, 1, 1, 1)
    assert s["pauze_s"] == {"min": 0.02, "mediaan": 0.5, "p95": 5.01, "max": 5.01}


def test_zonder_geslaagde_meting_geen_tijden():
    assert samenvatting([{"fout": "geen_tool"}])["pauze_s"] is None
