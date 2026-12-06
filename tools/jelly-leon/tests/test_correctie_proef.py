"""De beoordeling van de correctieproef (B03-068): I1 vangt elke ruimere of misplaatste uitkomst, p95 en scope kloppen."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

from correctie_proef import beoordeel_gekozen, combinatie_van, p95, regels_uit_playlist  # noqa: E402


def _r(dp: bool, url: str | None = None) -> list[dict]:
    return [{"SupportsDirectPlay": dp, "TranscodingUrl": url}]


STOCK = {"a.mp4": {"chromium": _r(True), "mediaguard-tv": _r(True)},
         "b.mkv": {"chromium": _r(False, "x"), "mediaguard-tv": _r(True)}}


def test_alleen_minder_binnen_de_scope_is_in_orde():
    na = {"a.mp4": {"chromium": _r(False, "t"), "mediaguard-tv": _r(True)}, "b.mkv": STOCK["b.mkv"]}
    uit = beoordeel_gekozen(STOCK, na, {"a.mp4"}, {"mediaguard-tv"})
    assert uit == {"ruimer": [], "buiten_scope_anders": [], "binnen_scope_nog_direct_play": [], "minder_direct_play": 1}


def test_ruimer_buiten_scope_en_mediaguard_worden_gevonden():
    na = {"a.mp4": {"chromium": _r(True), "mediaguard-tv": _r(False, "t")},
          "b.mkv": {"chromium": _r(True), "mediaguard-tv": _r(True)}}
    uit = beoordeel_gekozen(STOCK, na, {"a.mp4"}, {"mediaguard-tv"})
    assert uit["ruimer"] == ["b.mkv/chromium"]
    assert uit["binnen_scope_nog_direct_play"] == ["a.mp4/chromium"]
    assert uit["buiten_scope_anders"] == ["a.mp4/mediaguard-tv", "b.mkv/chromium"]
    assert uit["minder_direct_play"] == 0


def test_combinatie_zoals_de_plugin_en_p95():
    stromen = [{"Type": "Audio", "Codec": "aac"}, {"Type": "Video", "Codec": "H264"}]
    item = {"MediaSources": [{"Container": "mov,mp4,m4a", "MediaStreams": stromen}]}
    assert combinatie_van(item) == ("mov", "h264")
    assert combinatie_van({"MediaSources": [{"Container": None}]}) == (None, None)
    assert p95([float(i) for i in range(1, 101)]) == 95.0
    assert p95([3.0]) == 3.0


def test_playlistregels_zonder_commentaar():
    assert regels_uit_playlist("#EXTM3U\n#EXT-X-VERSION:3\nmain.m3u8?a=1\n\n") == ["main.m3u8?a=1"]
