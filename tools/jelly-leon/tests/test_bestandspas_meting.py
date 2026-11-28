"""De beoordeling van de bestandspasmeting (S-G1-34): strikt, met kopruimte, en latere afnemers met 0 bytes."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

from bestandspas_meting import beoordeel  # noqa: E402

CACHE = {"uit_cache": True, "gelezen_bytes": {"totaal": 0}}


def rij(naam, grootte, ffprobe, ffmpeg=None, later=CACHE):
    gelezen = {"ffprobe": ffprobe, "kop": 4096, **({"ffmpeg": ffmpeg} if ffmpeg is not None else {})}
    gelezen["totaal"] = sum(gelezen.values())
    return {"bestand": naam, "grootte": grootte,
            "afnemers": {"F3": {"uit_cache": False, "gelezen_bytes": gelezen}, "F4": later, "F6": CACHE}}


def test_strikt_kopruimte_en_herlezing():
    uitkomst = {"startkosten": {"ffprobe": 60_000, "ffmpeg": 60_000}, "rijen": [
        rij("groot.mkv", 10_000_000, 70_000, 10_060_000),        # media 10.014.096: strikt
        rij("klein.ts", 1_000_000, 140_000, 1_160_000),          # media 1.184.096: alleen met kopruimte
        rij("te-veel.avi", 1_000_000, 140_000, 1_400_000),       # herlezing 424.096 > 256 KiB
        rij("zonder-audio.mkv", 500_000, 70_000),                # alleen ffprobe: één aftrek
        rij("tweede-las.mkv", 500_000, 70_000, 560_000, later={"uit_cache": False, "gelezen_bytes": {"totaal": 9}}),
    ]}
    samenvatting, bestanden = beoordeel(uitkomst, 1.1, 256 * 1024)
    assert [(b["bestand"], b["strikt"], b["in_orde"]) for b in bestanden] == [
        ("groot.mkv", True, True), ("klein.ts", False, True), ("te-veel.avi", False, False),
        ("zonder-audio.mkv", True, True), ("tweede-las.mkv", True, False)]
    assert bestanden[3]["media_bytes"] == 70_000 + 4096 - 60_000
    assert samenvatting["strikt"] == 3 and samenvatting["in_orde"] == 3
    assert [b["bestand"] for b in samenvatting["alleen_met_kopruimte"]] == ["klein.ts"]
    assert samenvatting["later_0_bytes"] is False and samenvatting["herlezing_max_bytes"] == 424_096
