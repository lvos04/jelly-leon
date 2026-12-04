"""S-G4-03 (B03-063): de levenscyclusproef keurt een image af waarin de lanewrapper niet veilig of niet actief is."""

from __future__ import annotations

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "e2e"))

import image_lifecycle  # noqa: E402

GOED = [
    "0:0 755 directory",
    "0:0 755 directory",
    "0:0 755 regular file",
    "0:0 symbolic link",
    "/usr/lib/jellyfin-ffmpeg/ffprobe",
    "env /usr/lib/jelly-leon/lane/ffmpeg",
    "ffmpeg version 7.1.3-Jellyfin Copyright (c) 2000-2025 the FFmpeg developers",
    "ffprobe version 7.1.3-Jellyfin Copyright (c) 2007-2025 the FFmpeg developers",
]


def test_veilige_wrapper_heeft_geen_problemen():
    assert image_lifecycle.lane_wrapper_problems(GOED) == []


@pytest.mark.parametrize(
    ("index", "fout"),
    [
        (2, "568:568 755 regular file"),  # eigendom van de servergebruiker
        (2, "0:0 775 regular file"),
        (1, "0:0 777 directory"),
        (3, "0:0 regular file"),  # ffprobe is geen koppeling
        (4, "/tmp/ffprobe"),
        (5, "env /usr/lib/jellyfin-ffmpeg/ffmpeg"),  # de server start ffmpeg buiten de wrapper om
        (6, "jl-ffmpeg-lane: fout"),  # geen doorgifte naar de echte ffmpeg
    ],
)
def test_onveilige_of_inactieve_wrapper_faalt(index, fout):
    regels = list(GOED)
    regels[index] = fout
    assert image_lifecycle.lane_wrapper_problems(regels)


def test_beschrijfbaar_voor_568_faalt():
    regels = GOED[:6] + ["schrijfbaar /usr/lib/jelly-leon/lane/ffmpeg"] + GOED[6:]
    assert image_lifecycle.lane_wrapper_problems(regels) == ["schrijfbaar /usr/lib/jelly-leon/lane/ffmpeg"]


def test_lege_meting_faalt():
    assert len(image_lifecycle.lane_wrapper_problems([])) == 7
