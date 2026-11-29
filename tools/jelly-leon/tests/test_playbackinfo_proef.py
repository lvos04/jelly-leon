"""De PlaybackInfo-vergelijking negeert alleen vluchtige parameters en vindt elke echte afwijking."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

from playbackinfo_proef import vaste_velden, vergelijk  # noqa: E402


def _pi(url: str, levering: str = "External", direct: bool = False) -> dict:
    return {"MediaSources": [{"SupportsDirectPlay": direct, "SupportsDirectStream": False, "SupportsTranscoding": True,
                              "TranscodingSubProtocol": "hls", "TranscodingContainer": "ts", "TranscodingUrl": url,
                              "MediaStreams": [{"Type": "Video", "Index": 0}, {"Type": "Subtitle", "Index": 2, "DeliveryMethod": levering}]}]}


def test_vluchtige_parameters_tellen_niet_beslissingen_wel():
    a = vaste_velden(_pi("/videos/x/master.m3u8?DeviceId=a&PlaySessionId=1&api_key=geheim&VideoCodec=h264&TranscodeReasons=Audio"))
    b = vaste_velden(_pi("/videos/x/master.m3u8?VideoCodec=h264&api_key=anders&DeviceId=b&PlaySessionId=2&TranscodeReasons=Audio"))
    assert a == b
    assert "geheim" not in str(a)
    assert vaste_velden(_pi("/videos/x/master.m3u8?VideoCodec=hevc")) != vaste_velden(_pi("/videos/x/master.m3u8?VideoCodec=h264"))
    assert vaste_velden(_pi("", levering="Encode")) != vaste_velden(_pi("", levering="External"))


def test_vergelijk_noemt_elke_afwijkende_combinatie():
    stock = {"a.mp4": {"chromium": [1], "firefox": [2]}}
    assert vergelijk(stock, {"a.mp4": {"chromium": [1], "firefox": [2]}}) == []
    assert vergelijk(stock, {"a.mp4": {"chromium": [1], "firefox": [3]}}) == ["a.mp4/firefox"]
    assert vergelijk(stock, {}) == ["a.mp4/chromium", "a.mp4/firefox"]
