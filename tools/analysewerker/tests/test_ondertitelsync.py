"""Ondertitelsync (S-G3-06, B03-042) met een nep-ffprobe, nep-ffmpeg en nep-ffsubsync die het bestand echt lezen.

De echte ffmpeg, webrtcvad en ffsubsync uit de image beproeven imageproef.sh (ondertitelproef) en
tools/jelly-leon/e2e/sync_meting.py (bevroren testset). De laatste test hier gebruikt de echte ffsubsync als die in de
testomgeving staat.
"""

import hashlib
import json
import os
import sys
import time
from pathlib import Path

import pytest
from jl_werker import bestandspas, bewaking, ondertitel, ondertitelsync, opdrachten

np = pytest.importorskip("numpy", reason="numpy staat in tools/jelly-leon/requirements-dev.txt en in de werker-image")

NEP_FFPROBE = r'''
import json, sys
bron = sys.argv[-1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron, "rb") as f:
    f.read(4096)
print(json.dumps({"streams": gedrag["streams"]}))
'''

# Spraakpas: één kanaal per [0:N] in -filter_complex, 16 kHz s16 verweven; spraak = 0x0010 (NepVad), stilte = 0.
NEP_FFMPEG = r'''
import json, os, re, sys
args = sys.argv[1:]
bron = args[args.index("-i") + 1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron + ".nep.args", "a") as log:
    log.write(json.dumps(args) + "\n")
with open(bron, "rb") as f:
    while f.read(65536):
        pass
indexen = [int(i) for i in re.findall(r"\[0:(\d+)\]", args[args.index("-filter_complex") + 1])]
uit = bytearray()
for frame in range(gedrag["duur_s"] * 100):
    monster = b"".join(b"\x10\x00" if any(a * 100 <= frame < b * 100 for a, b in gedrag["spraak"][str(i)]) else b"\x00\x00"
                       for i in indexen)
    uit += monster * 160  # per monster verweven, zoals amerge
os.write(1, bytes(uit))
'''

# ffsubsync: verschuift de SRT met de ingestelde offset (per spoor in de npz-naam) en logt zoals de echte.
NEP_FFSUBSYNC = r'''
import json, re, sys
from pathlib import Path
hier = Path(sys.argv[0]).parent
args = sys.argv[1:]
with open(hier / "ffsubsync.args", "a") as log:
    log.write(json.dumps(args) + "\n")
gedrag = json.loads((hier / "ffsubsync.json").read_text())
npz, srt = args[2], args[args.index("-i") + 1]
regel = next((v for k, v in gedrag.items() if k in Path(npz).name), gedrag["*"])
if "--no-fix-framerate" in args:
    regel = {**regel, **regel.get("vast", {"factor": 1.0})}
if regel.get("raak"):
    with open(regel["raak"], "ab") as f:
        f.write(b"\n")
if regel.get("stil"):
    sys.exit(0)
def ms(t):
    h, m, r = t.split(":"); s, f = r.split(",")
    return ((int(h) * 60 + int(m)) * 60 + int(s)) * 1000 + int(f)
def tijd(x):
    x = max(int(round(x)), 0)
    return f"{x // 3600000:02d}:{x // 60000 % 60:02d}:{x // 1000 % 60:02d},{x % 1000:03d}"
f, o = regel.get("factor", 1.0), regel["offset"] * 1000
uit = re.sub(r"(\S+) --> (\S+)", lambda m: f"{tijd(ms(m[1]) * f + o)} --> {tijd(ms(m[2]) * f + o)}", Path(srt).read_text())
sys.stdout.write(uit)
sys.stderr.write(f"INFO score: {regel['score']:.3f}\nINFO offset seconds: {regel['offset']:.3f}\nINFO framerate scale factor: {f:.3f}\n")
'''


class NepVad:
    def is_speech(self, frame: bytes, rate: int) -> bool:
        assert rate == 16000 and len(frame) == ondertitelsync.VAD_FRAME
        return frame[0] == 0x10


def tijd(ms: int) -> str:
    return f"{ms // 3600000:02}:{ms // 60000 % 60:02}:{ms // 1000 % 60:02},{ms % 1000:03}"


def cues_srt(aantal: int, verschuiving_s: float = 0.0, eerste_s: float = 10.0) -> str:
    blokken = []
    for i in range(aantal):
        a, b = (eerste_s + 6 * i + verschuiving_s) * 1000, (eerste_s + 6 * i + 3 + verschuiving_s) * 1000
        blokken.append(f"{i + 1}\n{tijd(int(a))} --> {tijd(int(b))}\n<i>Regel {i}</i>\n")
    return "\n".join(blokken)


def spraak_bij(aantal: int, eerste_s: float = 10.0) -> list[list[float]]:
    return [[eerste_s + 6 * i, eerste_s + 6 * i + 3] for i in range(aantal)]


DIALOOG = {"index": 1, "codec_type": "audio", "codec_name": "aac", "channels": 2, "tags": {"language": "eng"}}


@pytest.fixture
def omgeving(tmp_path, monkeypatch):
    bin_ = tmp_path / "bin"
    bin_.mkdir()
    for naam, code in (("ffprobe", NEP_FFPROBE), ("ffmpeg", NEP_FFMPEG)):
        (bin_ / naam).write_text(f"#!{sys.executable}\n{code}")
        (bin_ / naam).chmod(0o755)
    (bin_ / "ffsubsync").write_text(NEP_FFSUBSYNC)
    (bin_ / "python3").symlink_to(sys.executable)
    monkeypatch.setattr(opdrachten, "FFMPEG_MAP", bin_)
    monkeypatch.setattr(opdrachten, "PYTHON", bin_ / "python3")
    media = tmp_path / "media"
    media.mkdir()
    monkeypatch.setattr(bestandspas, "MEDIA", media)
    monkeypatch.setattr(bewaking, "INVOER", (media,))
    cache = tmp_path / "cache" / "jelly-leon"  # bewust niet aangemaakt
    monkeypatch.setattr(ondertitelsync, "SPRAAK", cache / "speech")
    monkeypatch.setattr(ondertitelsync, "KOPIE", cache / "sync")
    monkeypatch.setattr(ondertitelsync, "maak_vad", NepVad)

    class Omgeving:
        def __init__(self):
            self.media, self.cache, self.bin = media, cache, bin_
            self.ffsubsync({"*": {"score": 5000, "offset": 0}})

        def film(self, naam="film.mkv", streams=(DIALOOG,), spraak=None, duur_s=200) -> str:
            pad = media / naam
            pad.write_bytes(os.urandom(200_000))
            spraak = spraak or {"1": spraak_bij(30)}
            Path(str(pad) + ".nep.json").write_text(json.dumps({"streams": list(streams), "spraak": spraak, "duur_s": duur_s}))
            return str(pad)

        def sub(self, inhoud: str, naam="film.nl.srt") -> str:
            (media / naam).write_text(inhoud, encoding="utf-8")
            return str(media / naam)

        def ffsubsync(self, gedrag: dict) -> None:
            (bin_ / "ffsubsync.json").write_text(json.dumps(gedrag))

        def ffsubsync_aanroepen(self) -> list[list[str]]:
            pad = bin_ / "ffsubsync.args"
            return [json.loads(r) for r in pad.read_text().splitlines()] if pad.exists() else []

        def ffmpeg_aanroepen(self, film: str) -> int:
            pad = Path(film + ".nep.args")
            return len(pad.read_text().splitlines()) if pad.exists() else 0

        def boom(self) -> dict[str, str]:
            return {str(p.relative_to(media)): hashlib.sha256(p.read_bytes()).hexdigest()
                    for p in sorted(media.rglob("*")) if p.is_file() and not p.name.endswith(".nep.args")}

    return Omgeving()


def sync(bron, sub, **extra):
    return bewaking.antwoord({"taak": "subtitle.sync", "bron": bron, "ondertitel": sub, **extra}, bewaking.Taken())


def test_goede_sync_geeft_een_nieuwe_kopie_in_de_cache_en_laat_media_en_origineel_byte_gelijk(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30, verschuiving_s=2.5))
    omgeving.ffsubsync({"*": {"score": 5000, "offset": -2.5}})
    voor = omgeving.boom()
    klaar = sync(film, sub)["klaar"]
    assert klaar["uitkomst"] == "gesynchroniseerd" and klaar["reden"] is None
    assert klaar["offset_ms"] == -2500 and klaar["factor"] == 1.0 and klaar["contrast"] > 0.9 and klaar["rest_ms"] == 0
    assert omgeving.boom() == voor  # HARDE EIS: geen nieuw of gewijzigd bestand in de mediamap
    kopie = omgeving.cache / "sync" / bestandspas.sleutel(film) / f"{bestandspas.sleutel(sub)}.srt"
    inhoud = kopie.read_bytes()
    assert hashlib.sha256(inhoud).hexdigest() == klaar["kopie"]["sha256"] and klaar["kopie"]["bytes"] == len(inhoud)
    cues, _ = ondertitel.lees_srt(inhoud.decode())
    assert [c.begin_ms for c in cues] == [10_000 + 6000 * i for i in range(30)]
    assert not list((omgeving.cache / "sync" / ".werk").iterdir())  # de werk-SRT is weg
    assert oct((omgeving.cache / "speech" / bestandspas.sleutel(film)).stat().st_mode & 0o777) == "0o700"
    # ffsubsync kreeg alleen de npz en de genormaliseerde SRT in de cache, altijd met --vad webrtc, nooit het mediapad.
    for args in omgeving.ffsubsync_aanroepen():
        assert args[:2] == ["--vad", "webrtc"] and args[2].endswith(".npz") and str(omgeving.cache) in args[4]
        assert film not in args and sub not in args and "-o" not in args and not any("serialize" in a or "test-case" in a for a in args)
    # Hergebruik: een tweede bronkandidaat leest 0 bytes media en start geen ffmpeg.
    aanroepen = omgeving.ffmpeg_aanroepen(film)
    tweede = sync(film, omgeving.sub(cues_srt(30, verschuiving_s=2.5), "film.en.srt"))["klaar"]
    assert tweede["uitkomst"] == "gesynchroniseerd" and tweede["gelezen_bytes"] == {"totaal": 0}
    assert omgeving.ffmpeg_aanroepen(film) == aanroepen == 1


def test_fragment_met_4_cues_is_niet_te_synchroniseren_zonder_de_media_te_lezen(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(4))
    klaar = sync(film, sub)["klaar"]
    assert (klaar["uitkomst"], klaar["reden"], klaar["cues"]) == ("niet_te_synchroniseren", "te_weinig_cues", 4)
    assert klaar["gelezen_bytes"] == {"totaal": 0} and omgeving.ffmpeg_aanroepen(film) == 0 and not omgeving.ffsubsync_aanroepen()
    assert not (omgeving.cache / "sync").exists()


@pytest.mark.parametrize("tags", [{"language": "zxx"}, {"language": "eng", "title": "Music & Effects"},
                                  {"language": "eng", "title": "M&E"}, {"language": "nld", "title": "Commentaar regisseur"},
                                  {"language": "eng", "title": "Director's commentary"}])
def test_spoor_zonder_spraak_wordt_geweigerd_voor_de_start(omgeving, tags):
    film = omgeving.film(streams=[{**DIALOOG, "tags": tags}])
    klaar = sync(film, omgeving.sub(cues_srt(30)))["klaar"]
    assert (klaar["uitkomst"], klaar["reden"]) == ("geweigerd", "spoor_zonder_spraak")
    assert omgeving.ffmpeg_aanroepen(film) == 0 and not omgeving.ffsubsync_aanroepen()


def test_gevraagd_zxx_spoor_wordt_geweigerd_ook_als_er_een_dialoogspoor_is(omgeving):
    me = {"index": 2, "codec_type": "audio", "codec_name": "flac", "tags": {"language": "zxx"}}
    film = omgeving.film(streams=[DIALOOG, me])
    klaar = sync(film, omgeving.sub(cues_srt(30)), audiospoor=1)["klaar"]
    assert (klaar["uitkomst"], klaar["reden"]) == ("geweigerd", "spoor_zonder_spraak") and omgeving.ffmpeg_aanroepen(film) == 0


def test_m_en_e_zonder_titel_met_hogere_score_wordt_geweigerd_als_gevraagd_en_verliest_anders(omgeving):
    me = {"index": 2, "codec_type": "audio", "codec_name": "aac", "tags": {"language": "eng", "title": "English"}}
    muziek = [[0, 200]]  # de VAD telt muziek en effecten als spraak, los van de cues
    film = omgeving.film(streams=[DIALOOG, me], spraak={"1": spraak_bij(30), "2": muziek})
    sub = omgeving.sub(cues_srt(30))
    omgeving.ffsubsync({"_2_aac": {"score": 9000, "offset": 0}, "*": {"score": 5000, "offset": 0}})
    gevraagd = sync(film, sub, audiospoor=1)["klaar"]
    assert (gevraagd["uitkomst"], gevraagd["reden"]) == ("geweigerd", "spoor_zonder_spraak")
    vrij = sync(film, sub)["klaar"]
    assert vrij["uitkomst"] == "gesynchroniseerd" and vrij["spoor"].startswith("emb:1:")
    assert omgeving.ffmpeg_aanroepen(film) == 1  # één pas voor beide sporen


def test_te_weinig_spraak(omgeving):
    film = omgeving.film(spraak={"1": spraak_bij(15)})
    klaar = sync(film, omgeving.sub(cues_srt(30)))["klaar"]
    assert (klaar["uitkomst"], klaar["reden"], klaar["spraak_s"]) == ("niet_te_synchroniseren", "te_weinig_spraak", 45.0)
    assert not omgeving.ffsubsync_aanroepen()


@pytest.mark.parametrize(("gedrag", "uitkomst", "reden"), [
    ({"score": 0, "offset": 0}, "niet_te_synchroniseren", "score_niet_positief"),
    ({"score": -6055, "offset": -55.77}, "niet_te_synchroniseren", "score_niet_positief"),
    ({"score": 5000, "offset": 0, "stil": True}, "niet_te_synchroniseren", "score_niet_positief"),
    ({"score": 5000, "offset": 75}, "andere_versie", "verschuiving_te_groot"),
    ({"score": 5000, "offset": 40}, "niet_te_synchroniseren", "geen_dialoog_bij_cues"),
])
def test_afgekeurde_uitkomsten_geven_nooit_een_kopie(omgeving, gedrag, uitkomst, reden):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    omgeving.ffsubsync({"*": gedrag})
    klaar = sync(film, sub)["klaar"]
    assert (klaar["uitkomst"], klaar["reden"]) == (uitkomst, reden) and "kopie" not in klaar
    assert not list((omgeving.cache / "sync").rglob("*.srt"))


def test_framerate_factor_alleen_als_die_duidelijk_beter_scoort(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    omgeving.ffsubsync({"*": {"score": 5000, "offset": 0, "factor": 1.042709, "vast": {"score": 4500, "factor": 1.0}}})
    assert sync(film, sub)["klaar"]["factor"] == 1.0  # 5000 < 1,2 x 4500
    omgeving.ffsubsync({"*": {"score": 5000, "offset": 0, "factor": 0.959, "vast": {"score": 900, "factor": 1.0}}})
    klaar = sync(film, omgeving.sub(cues_srt(30), "b.srt"))["klaar"]
    assert klaar["factor"] == 0.959  # bekend paar 25 -> 23,976; ffsubsync probeert alleen die factoren
    assert ["--max-offset-seconds", "60", "--no-fix-framerate"] == omgeving.ffsubsync_aanroepen()[-1][-3:]


def test_kruiscontrole_tussen_twee_dialoogsporen(omgeving):
    tweede = {**DIALOOG, "index": 2, "tags": {"language": "eng", "title": "Stereo"}}
    film = omgeving.film(streams=[DIALOOG, tweede], spraak={"1": spraak_bij(30), "2": spraak_bij(30)})
    sub = omgeving.sub(cues_srt(30))
    omgeving.ffsubsync({"_1_aac": {"score": 5000, "offset": 0}, "*": {"score": 4800, "offset": 0.3}})
    klaar = sync(film, sub)["klaar"]
    assert (klaar["uitkomst"], klaar["reden"]) == ("te_beoordelen", "kruiscontrole") and "kopie" not in klaar
    omgeving.ffsubsync({"_1_aac": {"score": 5000, "offset": 0}, "*": {"score": 4800, "offset": 0.05}})
    assert sync(film, omgeving.sub(cues_srt(30), "b.srt"))["klaar"]["uitkomst"] == "gesynchroniseerd"


def test_rest_per_venster_herkent_knip_en_andere_versie():
    reeks = np.zeros(1500 * 100, dtype="float32")
    rng, cues, t = np.random.default_rng(20261202), [], 10_000
    while t < 1_480_000:  # onregelmatig, zoals echte dialoog: geen periodieke schijnpieken
        duur = int(rng.integers(1_000, 4_000))
        cues.append(ondertitel.Cue(t, t + duur, "x"))
        reeks[t // 10:(t + duur) // 10] = 1
        t += duur + int(rng.integers(500, 6_000))
    goed = ondertitelsync.vensters(reeks, cues)
    assert len(goed) == 5 and all(w["rest_ms"] == 0 and w["verhouding"] == 1.0 for w in goed)
    assert ondertitelsync.oordeel_vensters(goed) is None
    knip = [ondertitel.Cue(c.begin_ms + (5000 if c.begin_ms >= 600_000 else 0), c.eind_ms + (5000 if c.begin_ms >= 600_000 else 0), "x")
            for c in cues]
    v = ondertitelsync.vensters(reeks, knip)
    assert [w["rest_ms"] for w in v][:2] == [0, 0] and all(w["rest_ms"] == -5000 for w in v[2:])
    assert ondertitelsync.oordeel_vensters(v) == "vermoedelijke_knip"
    rommel = [{"rest_ms": r, "verhouding": 0.2} for r in (0, 4000, -9000, 300)]
    assert ondertitelsync.oordeel_vensters(rommel) == "andere_versie"
    vlak = [{"rest_ms": 0, "verhouding": 1.0}, {"rest_ms": 56_850, "verhouding": 0.96}]  # ook een vlakke verre piek telt ruw
    assert ondertitelsync.oordeel_vensters(vlak) == "vermoedelijke_knip"
    assert ondertitelsync.oordeel_vensters([{"rest_ms": 400, "verhouding": 0.9}] * 3) == "rest_te_groot"
    assert ondertitelsync.oordeel_vensters([]) == "geen_venster"


@pytest.mark.parametrize("knip_ms", [0, 400, 700, 1000])
def test_knip_vanaf_10_minuten_wordt_nooit_gemaskeerd(knip_ms):
    """Proef p1 (review ronde 1): een knip van 400-1000 ms gaf `gesynchroniseerd` met een te lage rest."""
    reeks = np.zeros(1500 * 100, dtype="float32")
    rng, cues, t = np.random.default_rng(20261202), [], 10_000
    while t < 1_480_000:
        duur = int(rng.integers(1_000, 4_000))
        reeks[t // 10:(t + duur) // 10] = 1
        extra = knip_ms if t >= 600_000 else 0
        cues.append(ondertitel.Cue(t + extra, t + duur + extra, "x"))
        t += duur + int(rng.integers(500, 6_000))
    v = ondertitelsync.vensters(reeks, cues)
    rest = max(abs(w["rest_ms"]) for w in v)
    if knip_ms == 0:
        assert ondertitelsync.oordeel_vensters(v) is None and rest == 0
    else:
        assert ondertitelsync.oordeel_vensters(v) in ("vermoedelijke_knip", "andere_versie") and rest >= knip_ms - 100


def test_schaarse_cues_zonder_toetsbaar_venster_gaan_naar_beoordeling(omgeving):
    """Minder dan 5 cues per 5 min: geen venster om een knip te zien, dus geen kopie."""
    starts = [10 + 80 * i for i in range(25)]
    srt = "\n".join(f"{i + 1}\n{tijd(a * 1000)} --> {tijd((a + 4) * 1000)}\nRegel {i}\n" for i, a in enumerate(starts))
    film = omgeving.film(spraak={"1": [[a, a + 4] for a in starts]}, duur_s=2100)
    klaar = sync(film, omgeving.sub(srt))["klaar"]
    assert (klaar["uitkomst"], klaar["reden"], klaar["vensters"]) == ("te_beoordelen", "geen_venster", []) and "kopie" not in klaar


def test_schrijffout_ruimt_het_tijdelijke_bestand_op(tmp_path, monkeypatch):
    monkeypatch.setattr(bestandspas, "MEDIA", tmp_path / "media")
    map_ = tmp_path / "cache"

    def kapot(*_):
        raise OSError(28, "vol")

    monkeypatch.setattr(ondertitelsync.os, "replace", kapot)
    with pytest.raises(bestandspas.PasFout) as fout:
        ondertitelsync._schrijf(map_, "a.srt", b"x")
    assert fout.value.code == "storage_unavailable" and list(map_.iterdir()) == []


def test_origineel_dat_tijdens_de_taak_verandert_geeft_geen_kopie(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    omgeving.ffsubsync({"*": {"score": 5000, "offset": 0, "raak": sub}})
    assert sync(film, sub) == {"fout": "media_changed", "sleutel": bestandspas.sleutel(film)}
    assert not list((omgeving.cache / "sync").rglob("*.srt"))


def test_vervangen_mediabestand_hergebruikt_geen_oude_spraakreeks(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    sync(film, sub)
    os.utime(film, ns=(1_000_000_000, 1_000_000_000))
    assert sync(film, sub)["klaar"]["gelezen_bytes"]["totaal"] > 0 and omgeving.ffmpeg_aanroepen(film) == 2


def test_cache_in_de_mediamap_wordt_geweigerd(omgeving):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    voor = omgeving.boom()
    with pytest.raises(bestandspas.PasFout) as fout:
        ondertitelsync.voer_uit(bewaking.Taken(), {"bron": film, "ondertitel": sub}, omgeving.media / "speech", omgeving.cache / "sync",
                                NepVad)
    assert (fout.value.code, fout.value.reden) == ("validation_error", "uitvoer_in_mediamap") and omgeving.boom() == voor


@pytest.mark.parametrize("extra", [
    {"uitvoer": "/media/uit.srt"}, {"audiospoor": True}, {"audiospoor": -1}, {"audiospoor": 16}, {"taal": "NLD"},
    {"taal": "nl\n"}, {"serialize_speech": True},
])
def test_socket_weigert_onbekende_en_ongeldige_velden(omgeving, extra):
    film, sub = omgeving.film(), omgeving.sub(cues_srt(30))
    assert sync(film, sub, **extra) == {"fout": "validation_error"}


def test_socket_weigert_webvtt_relatieve_paden_en_paden_buiten_de_mediamap(omgeving, tmp_path):
    film = omgeving.film()
    (omgeving.media / "film.vtt").write_text("WEBVTT\n\n00:01.000 --> 00:02.000\nHallo\n")
    (omgeving.media / "vtt.srt").write_text("WEBVTT\n\n00:01.000 --> 00:02.000\nHallo\n")
    buiten = tmp_path / "buiten.srt"
    buiten.write_text(cues_srt(30))
    for sub in (str(omgeving.media / "film.vtt"), "media/film.nl.srt", str(buiten)):
        assert sync(film, sub) == {"fout": "validation_error"}
    assert sync(film, str(omgeving.media / "vtt.srt"))["fout"] == "validation_error"
    assert sync(film, str(omgeving.media / "ontbreekt.srt"))["fout"] == "not_found"
    assert omgeving.ffmpeg_aanroepen(film) == 0


def test_vijandige_vormen_van_1_mb_blijven_onder_1_s(omgeving):
    from test_ondertitel import VIJAND, vijandig_bestand

    film = omgeving.film()
    for formaat in ("srt", "ass"):
        if formaat == "ass":
            pytest.importorskip("pysubs2")
        for naam, vorm in VIJAND.items():
            for meerregelig in (False, True):
                sub = omgeving.sub(vijandig_bestand(formaat, vorm, meerregelig), f"vijand-{naam}-{meerregelig}.{formaat}")
                begin = time.monotonic()
                klaar = sync(film, sub)["klaar"]
                assert time.monotonic() - begin < 1, (formaat, naam, meerregelig)
                assert (klaar["uitkomst"], klaar["reden"]) == ("niet_te_synchroniseren", "te_weinig_cues")
    assert omgeving.ffmpeg_aanroepen(film) == 0


@pytest.mark.skipif(not Path(sys.executable).with_name("ffsubsync").exists(), reason="ffsubsync niet in deze omgeving; de image-proef dekt dit")
def test_echte_ffsubsync_met_npz_referentie_vindt_de_verschuiving(tmp_path, monkeypatch):
    monkeypatch.setattr(opdrachten, "PYTHON", Path(sys.executable))
    reeks = np.zeros(400 * 100, dtype="float32")
    rng = np.random.default_rng(20261202)
    cues, t = [], 5_000
    while t < 390_000:
        duur = int(rng.integers(1_000, 4_000))
        cues.append(ondertitel.Cue(t, t + duur, "x"))
        reeks[t // 10:(t + duur) // 10] = 1
        t += duur + int(rng.integers(500, 6_000))
    npz = tmp_path / "ref.npz"
    npz.write_bytes(ondertitelsync._npz(reeks))
    srt = tmp_path / "in.srt"
    srt.write_text(ondertitel.naar_srt([ondertitel.Cue(c.begin_ms + 2500, c.eind_ms + 2500, c.tekst) for c in cues]))
    u = ondertitelsync.beste_uitlijning(bewaking.Taken(), npz, srt)
    assert u["score"] > 0 and abs(u["offset_ms"] + 2500) <= 20 and u["factor"] == 1.0
    uit, _ = ondertitel.lees_srt(u["uit"].decode())
    assert len(uit) == len(cues) and max(abs(a.begin_ms - b.begin_ms) for a, b in zip(uit, cues, strict=True)) <= 20
