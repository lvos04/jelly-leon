"""Kwaliteitspas voor F4 (S-G3-11, B03-051): nep-ffprobe en nep-ffmpeg; geen echte media."""

import json
import os
import sys
from pathlib import Path

import pytest
from jl_werker import bestandspas, bewaking, kwaliteit, opdrachten

# Nep-gereedschap: gedrag per bestand uit "<bron>.nep.json" (probe, staart, vensters per -ss, bytes).
NEP = r'''
import json, os, sys
args = sys.argv[1:]
bron = args[-1] if "-i" not in args else args[args.index("-i") + 1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron + ".nep.args", "a") as log:
    log.write(json.dumps([os.path.basename(sys.argv[0])] + args) + "\n")
with open(bron, "rb") as f:
    f.read(4096)
if os.path.basename(sys.argv[0]) == "ffprobe":
    k = gedrag["staart"] if "-read_intervals" in args else gedrag["probe"]
    sys.stdout.write(k["uit"])
    sys.stderr.write(k.get("fout", "").replace("{bron}", bron))
    sys.exit(k.get("exit", 0))
if "-debug_ts" in args:
    v = gedrag.get("lok", {}).get(args[args.index("-ss") + 1], {})
elif "-copyts" in args:
    v = gedrag.get("volledig", {}).get(args[args.index("-ss") + 1], {})
else:
    v = gedrag["vensters"].get(args[args.index("-ss") + 1], {})
sys.stderr.write(v.get("fout", "").replace("{bron}", bron))
sys.exit(v.get("exit", 0))
'''

PROBE = json.dumps({"format": {"duration": "100.000", "format_name": "matroska"},
                    "streams": [{"index": 0, "codec_type": "video", "codec_name": "h264"},
                                {"index": 1, "codec_type": "audio", "codec_name": "aac", "tags": {"language": "dut"}}]})


@pytest.fixture
def omgeving(tmp_path, monkeypatch):
    bin_ = tmp_path / "bin"
    bin_.mkdir()
    for naam in ("ffprobe", "ffmpeg"):
        (bin_ / naam).write_text(f"#!{sys.executable}\n{NEP}")
        (bin_ / naam).chmod(0o755)
    monkeypatch.setattr(opdrachten, "FFMPEG_MAP", bin_)
    monkeypatch.setattr(opdrachten, "PYTHON", Path(sys.executable))
    media = tmp_path / "media"
    media.mkdir()
    monkeypatch.setattr(bestandspas, "MEDIA", media)
    monkeypatch.setattr(bewaking, "INVOER", (media,))
    monkeypatch.setattr(kwaliteit, "gereedschap", lambda: {"ffmpeg": "8.0.1", "ffprobe": "8.0.1"})

    def maak(grootte=50_000, **gedrag) -> str:
        pad = media / "film.mkv"
        pad.write_bytes(os.urandom(grootte))
        standaard = {"probe": {"uit": PROBE}, "staart": {"uit": "0,99.9\n1,99.95\n1,100.0\n"}, "vensters": {}}
        Path(str(pad) + ".nep.json").write_text(json.dumps({**standaard, **gedrag}))
        return str(pad)

    return maak


def pas(bron, niveau="1.5"):
    return kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": niveau})


def aanroepen(bron):
    return [json.loads(r) for r in Path(bron + ".nep.args").read_text().splitlines()]


def test_vingerafdruk_leest_alleen_kop_en_staart_en_een_klein_bestand_een_keer(tmp_path):
    klein = tmp_path / "k"
    klein.write_bytes(b"x" * 1000)
    assert kwaliteit.snelle_vingerafdruk(str(klein))["gelezen"] == 1000
    groot = tmp_path / "g"
    groot.write_bytes(os.urandom(kwaliteit.BLOK * 3))
    afdruk = kwaliteit.snelle_vingerafdruk(str(groot))
    assert afdruk["grootte"] == kwaliteit.BLOK * 3 and afdruk["gelezen"] == kwaliteit.BLOK * 2
    groot.write_bytes(groot.read_bytes()[:-1] + b"\x00" if groot.read_bytes()[-1] else groot.read_bytes()[:-1] + b"\x01")
    assert kwaliteit.snelle_vingerafdruk(str(groot))["sha256"] != afdruk["sha256"]


def test_vensterstarts_op_10_50_90_procent_nooit_voorbij_het_einde():
    assert kwaliteit.venster_starts(100) == [10.0, 50.0, 90.0]
    assert kwaliteit.venster_starts(1000) == [100.0, 500.0, 900.0]
    assert kwaliteit.venster_starts(12) == [1.2, 2.0]  # 90 procent wordt naar het einde begrensd; dubbele starts vallen weg
    assert kwaliteit.venster_starts(4) == [0.0]


def test_staarttijden_nemen_de_laatste_tijd_per_spoor_en_slaan_rommel_over():
    tekst = b"0,10.5\n1,11.0\n0,12.25\nN/A,3\n1,N/A\nrommel\n2,nan\n"
    assert kwaliteit.staart_tijden(tekst) == {"0": 12.25, "1": 11.0}


def test_niveau_1_5_decodeert_drie_vensters_en_rapporteert_ruwe_feiten(omgeving):
    kapot = "[matroska,webm @ 0x1] Read error at pos. 5\n[h264 @ 0x2] error while decoding MB\n"
    bron = omgeving(vensters={"10.000": {"exit": 0}, "50.000": {"exit": 1, "fout": kapot}})
    uit = pas(bron)
    assert uit["niveau"] == "1.5" and uit["versie"] == kwaliteit.VERSIE and uit["sleutel"] == bestandspas.sleutel(bron)
    assert uit["probe"]["duur_s"] == 100.0 and [s["soort"] for s in uit["probe"]["sporen"]] == ["video", "audio"]
    assert uit["probe"]["sporen"][1]["taal"] == "dut"
    assert uit["staart"]["laatste_s"] == {"0": 99.9, "1": 100.0}
    assert [(v["van_s"], v["exitcode"]) for v in uit["vensters"]] == [(10.0, 0), (50.0, 1), (90.0, 0)]
    assert uit["vensters"][1]["regels"][0].startswith("[matroska,webm @")
    ff = [a for a in aanroepen(bron) if a[0] == "ffmpeg"]
    assert len(ff) == 3 and all("-threads" in a and "-f" in a and a[-1] == "-" and "-y" not in a for a in ff)
    assert uit["gelezen_bytes"]["totaal"] > 0


def test_de_uitkomst_noemt_de_versies_van_ffmpeg_en_ffprobe_voor_het_bewijs(omgeving):
    assert pas(omgeving())["gereedschap"] == {"ffmpeg": "8.0.1", "ffprobe": "8.0.1"}


def test_gereedschap_leest_de_versies_een_keer_en_geeft_none_zonder_gereedschap(monkeypatch):
    monkeypatch.setattr(kwaliteit, "_gereedschap_cache", None)
    aantal = []

    def versies():
        aantal.append(1)
        return {"ffmpeg": "8", "ffprobe": "8", "python": "3"}

    monkeypatch.setattr(opdrachten, "versies", versies)
    assert kwaliteit.gereedschap() == kwaliteit.gereedschap() == {"ffmpeg": "8", "ffprobe": "8"} and len(aantal) == 1
    monkeypatch.setattr(kwaliteit, "_gereedschap_cache", None)
    monkeypatch.setattr(opdrachten, "versies", lambda: (_ for _ in ()).throw(OSError("weg")))
    assert kwaliteit.gereedschap() is None


def test_verificatierun_decodeert_een_venster_van_20_s_met_een_thread_rond_de_grove_tijd(omgeving):
    kapot = "[h264 @ 0x2] error while decoding MB\n"
    bron = omgeving(vensters={"40.000": {"exit": 1, "fout": kapot}})
    uit = kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": "verify", "van_s": 40.0})
    assert uit["niveau"] == "verify" and uit["staart"]["exitcode"] == 0
    assert [(v["van_s"], v["duur_s"], v["exitcode"]) for v in uit["vensters"]] == [(40.0, 20.0, 1)]
    assert uit["vensters"][0]["regels"][0].startswith("[h264 @")
    ff = [a for a in aanroepen(bron) if a[0] == "ffmpeg"]
    assert len(ff) == 1 and ff[0][ff[0].index("-t") + 1] == "20.000" and ff[0][ff[0].index("-threads") + 1] == "1"


def test_verificatierun_zonder_van_begint_aan_het_begin(omgeving):
    bron = omgeving()
    assert kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": "verify"})["vensters"][0]["van_s"] == 0.0


def test_niveau_1_decodeert_niet_en_leest_de_staart_vanaf_10_s_voor_het_einde(omgeving):
    bron = omgeving()
    uit = pas(bron, "1")
    assert uit["vensters"] == [] and uit["staart"]["exitcode"] == 0
    assert [a for a in aanroepen(bron) if a[0] == "ffmpeg"] == []
    assert "90.000%" in [a for a in aanroepen(bron) if "-read_intervals" in a][0]


def test_een_containerfout_geeft_geen_staart_en_geen_vensters_en_het_pad_verdwijnt_uit_de_regels(omgeving):
    bron = omgeving(probe={"uit": "", "exit": 1, "fout": "{bron}: moov atom not found\n"})
    uit = pas(bron)
    assert uit["probe"]["exitcode"] == 1 and uit["probe"]["duur_s"] is None and uit["staart"] is None and uit["vensters"] == []
    assert uit["probe"]["regels"] == ["<media>: moov atom not found"] and bron not in json.dumps(uit)


def test_regels_zijn_begrensd(omgeving):
    bron = omgeving(probe={"uit": PROBE, "fout": "\n".join("x" * 1000 for _ in range(50))})
    regels = pas(bron)["probe"]["regels"]
    assert len(regels) == kwaliteit.MAX_REGELS and all(len(r) == kwaliteit.MAX_REGEL for r in regels)


def test_ontbrekend_bestand_en_gewijzigd_bestand(omgeving, tmp_path):
    bron = omgeving()
    os.unlink(bron)
    with pytest.raises(bestandspas.PasFout) as fout:
        pas(bron)
    assert fout.value.code == "not_found"
    bron = omgeving(vensters={})
    echt = kwaliteit.bestandspas.draai

    def wijzig(taken, opdracht, pcm=None):
        if opdracht[0].endswith("ffmpeg"):
            Path(bron).write_bytes(b"anders" * 100)
        return echt(taken, opdracht)

    with pytest.raises(bestandspas.PasFout) as fout:
        kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": "1.5"}, wijzig)
    assert fout.value.code == "media_changed"


def test_opdrachten_lezen_alleen_en_eisen_een_absoluut_pad():
    for opdracht in (opdrachten.bouw_kwaliteit_probe("/media/a.mkv"), opdrachten.bouw_kwaliteit_staart("/media/a.mkv", 90),
                     opdrachten.bouw_kwaliteit_venster("/media/a.mkv", 10)):
        assert "/media/a.mkv" in opdracht and "-y" not in opdracht and not any("hwaccel" in a for a in opdracht)
    assert opdrachten.bouw_kwaliteit_venster("/media/a.mkv", 10)[-3:] == ["-f", "null", "-"]
    for fout in (lambda: opdrachten.bouw_kwaliteit_probe("a.mkv"), lambda: opdrachten.bouw_kwaliteit_staart("a.mkv", 1),
                 lambda: opdrachten.bouw_kwaliteit_venster("a.mkv", 1)):
        with pytest.raises(ValueError, match="geweigerd"):
            fout()


def test_socket_levert_het_resultaat_en_weigert_vreemde_vormen(omgeving):
    bron = omgeving()
    taken = bewaking.Taken()
    assert "klaar" in bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "1"}, taken)
    for verzoek in ({"taak": "kwaliteit", "bron": bron, "niveau": "3"}, {"taak": "kwaliteit", "bron": bron, "niveau": "1", "uit": "/x"},
                    {"taak": "kwaliteit", "bron": "film.mkv", "niveau": "1"}, {"taak": "kwaliteit", "bron": "/etc/passwd", "niveau": "1"},
                    {"taak": "kwaliteit", "bron": bron}):
        assert bewaking.antwoord(verzoek, taken) == {"fout": "validation_error"}


# Niveau 2 (S-G3-12, B03-052): volledige decode per brok van 10 min, ruwe feiten uit de logregels.
BROK = (
    "[info] frame=   10 fps=0.0 q=-0.0 size=N/A time=00:00:12.50 bitrate=N/A speed=12x\r"
    "[h264 @ 0x55aa] [error] error while decoding MB 0 28, bytestream 86789 in {bron}\n"
    "[vist#0:0/h264 @ 0x1] [dec:h264 @ 0x2] [warning] corrupt decoded frame\n"
    "[silencedetect@hard @ 0x3] [info] silence_start: 24.884979\n"
    "[silencedetect@zacht @ 0x4] [info] silence_start: 24.88\n"
    "[silencedetect@hard @ 0x3] [info] silence_end: 32.880854 | silence_duration: 7.99\n"
    "[silencedetect@zacht @ 0x4] [info] silence_end: 32.96 | silence_duration: 8.08\n"
    "[ametadata@secp @ 0x5] [info] frame:40   pts:1   pts_time:40.243\n"
    "[ametadata@secp @ 0x5] [info] lavfi.astats.Overall.Peak_level=0.000000\n"
    "[ametadata@secp @ 0x5] [info] lavfi.astats.Overall.RMS_level=-15.5\n"
    "[ametadata@secp @ 0x5] [info] frame:41   pts:2   pts_time:41.243\n"
    "[ametadata@secp @ 0x5] [info] lavfi.astats.Overall.Peak_level=-12.0\n"
    "[ametadata@secp @ 0x5] [info] lavfi.astats.Overall.RMS_level=-30.0\n"
    "[blackdetect@zwart @ 0x6] [info] black_start:28.542 black_end:32.583 black_duration:4.041\n"
    "[freezedetect@stil @ 0x7] [info] lavfi.freezedetect.freeze_start: 29.5\n"
    "[freezedetect@stil @ 0x7] [info] lavfi.freezedetect.freeze_duration: 3\n"
    "[freezedetect@stil @ 0x7] [info] lavfi.freezedetect.freeze_end: 32.5\n"
    "[astats@kanalen @ 0x8] [info] Channel: 1\n[astats@kanalen @ 0x8] [info] Peak level dB: -3.5\n"
    "[astats@kanalen @ 0x8] [info] Channel: 2\n[astats@kanalen @ 0x8] [info] Peak level dB: -inf\n"
)
LOK = ("[vist#0:0/h264 @ 0x1] [info] demuxer -> ist_index:0:0 type:video pkt_pts:1 pkt_pts_time:32.917 pkt_dts:1 pkt_dts_time:32.8\n"
       "[aist#0:1/aac @ 0x1] [info] demuxer -> ist_index:0:1 type:audio pkt_pts:NOPTS pkt_pts_time:NOPTS pkt_dts:1 pkt_dts_time:32.9\n"
       "[h264 @ 0x55aa] [error] error while decoding MB 0 28\n"
       "[vist#0:0/h264 @ 0x1] [info] demuxer -> ist_index:0:0 type:video pkt_pts:1 pkt_pts_time:40.0 pkt_dts:1 pkt_dts_time:40.0\n")


def pas2(bron, van=None):
    return kwaliteit.voer_uit(bewaking.Taken(), {"bron": bron, "niveau": "2", **({"van_s": van} if van is not None else {})})


def test_niveau_2_levert_de_ruwe_feiten_van_een_brok_en_lokaliseert_de_eerste_fout(omgeving):
    bron = omgeving(volledig={"0.000": {"fout": BROK}}, lok={"10.500": {"fout": ""}, "29.500": {"fout": LOK}})
    uit = pas2(bron)
    v = uit["volledig"]
    assert (v["van_s"], v["tot_s"], v["laatste"], v["fouten_totaal"]) == (0.0, 100.0, True, 1)
    assert v["fouten"] == [{"t_s": 12.5, "regel": "[h264 @ 0x55aa] [error] error while decoding MB 0 28, bytestream 86789 in <media>"}]
    assert v["stilte_hard"] == [[24.885, 32.881]] and v["stilte_zacht"] == [[24.88, 32.96]]
    assert v["luid"] == [[40.243, 0.0, -15.5]] and v["kanalen"] == [-3.5, None]
    assert v["zwart"] == [[28.542, 32.583]] and v["bevroren"] == [[29.5, 32.5]]
    # eerste venster (12,5 - 2 s) zonder fout, het tweede vindt hem: laatste pakket per soort vóór de foutregel
    assert v["lokalisatie"] == {"video_s": 32.917, "audio_s": 32.9, "regel_prefix": "[h264 @ 0x55aa]"}
    assert uit["staart"]["laatste_s"] == {"0": 99.9, "1": 100.0} and uit["vensters"] == []
    soorten = [a for a in aanroepen(bron) if a[0] == "ffmpeg"]
    assert ["-debug_ts" in a for a in soorten] == [False, True, True]


def test_niveau_2_plant_brokken_van_10_minuten_en_leest_de_staart_alleen_in_het_laatste(omgeving):
    probe = json.loads(PROBE)
    probe["format"].update(duration="1000.000", start_time="1.400000")
    probe["streams"][1].update(channels=6, channel_layout="5.1(side)")
    bron = omgeving(probe={"uit": json.dumps(probe)})
    eerste = pas2(bron)
    assert (eerste["volledig"]["tot_s"], eerste["volledig"]["laatste"], eerste["staart"]) == (600.0, False, None)
    assert eerste["probe"]["start_s"] == 1.4 and eerste["probe"]["sporen"][1]["indeling"] == "5.1(side)"
    tweede = pas2(bron, 600.0)
    assert (tweede["volledig"]["van_s"], tweede["volledig"]["tot_s"], tweede["volledig"]["laatste"]) == (600.0, 1000.0, True)
    assert tweede["staart"] is not None and tweede["volledig"]["lokalisatie"] is None
    assert not any("-debug_ts" in a for a in aanroepen(bron))
    assert "volledig" not in pas(bron, "1")


def test_niveau_2_grote_starttijd_geeft_geen_lege_brokken(omgeving):
    probe = json.loads(PROBE)
    probe["format"].update(duration="20.000", start_time="40001.376778")  # DVB-opname: van is relatief, los van start_s
    bron = omgeving(probe={"uit": json.dumps(probe)})
    assert (pas2(bron)["volledig"]["tot_s"], pas2(bron)["volledig"]["laatste"]) == (20.0, True)


def test_niveau_2_telt_alleen_het_niveauveld_niet_een_titel_of_bestandsnaam():
    dump = (b"[info]     title           : x] [error] nep-decodefout\n"
            b"[info] Input #0, matroska,webm, from '/media/film] [error] x.mkv':\n")
    log = dump + b"[vist#0:0/h264 @ 0x1] [dec:h264 @ 0x2] [error] echte fout\n"
    feiten = kwaliteit.lees_brok(log, "/media/film] [error] x.mkv", 0.0, 10.0)
    assert feiten["fouten_totaal"] == 1
    assert [f["regel"] for f in feiten["fouten"]] == ["[vist#0:0/h264 @ 0x1] [dec:h264 @ 0x2] [error] echte fout"]
    assert kwaliteit.lees_lokalisatie(dump) is None  # alleen de titel- en bestandsnaamregel: geen fout


def test_niveau_2_zonder_audio_heeft_geen_audiofilters(omgeving):
    probe = json.loads(PROBE)
    probe["streams"] = probe["streams"][:1]
    bron = omgeving(probe={"uit": json.dumps(probe)})
    pas2(bron)
    brok = next(a for a in aanroepen(bron) if "-copyts" in a)
    graaf = brok[brok.index("-filter_complex") + 1]
    assert "blackdetect" in graaf and "silencedetect" not in graaf and "[s1]" not in brok


def test_niveau_2_opdrachten_lezen_alleen():
    for opdracht in (opdrachten.bouw_kwaliteit_volledig("/media/a.mkv", 600, True, True),
                     opdrachten.bouw_kwaliteit_lokaliseer("/media/a.mkv", 5)):
        assert opdracht[-3:] == ["-f", "null", "-"] and "-y" not in opdracht and not any("hwaccel" in a for a in opdracht)
        assert "-copyts" in opdracht and opdracht[opdracht.index("-i") + 1] == "/media/a.mkv"
    assert "-filter_complex" not in opdrachten.bouw_kwaliteit_volledig("/media/a.mkv", 0, False, False)
    for fout in (lambda: opdrachten.bouw_kwaliteit_volledig("a.mkv", 0, True, True), lambda: opdrachten.bouw_kwaliteit_lokaliseer("a.mkv", 0),
                 lambda: opdrachten.bouw_kwaliteit_volledig("/a.mkv", -1, True, True)):
        with pytest.raises(ValueError, match="geweigerd"):
            fout()


def test_socket_accepteert_van_s_alleen_bij_niveau_2_en_verify(omgeving):
    bron = omgeving()
    taken = bewaking.Taken()
    assert "klaar" in bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "verify", "van_s": 12.5}, taken)
    assert bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "verify", "van_s": -1}, taken) == {"fout": "validation_error"}
    assert "klaar" in bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "2"}, taken)
    assert "klaar" in bewaking.antwoord({"taak": "kwaliteit", "bron": bron, "niveau": "2", "van_s": 0}, taken)
    k = {"taak": "kwaliteit", "bron": bron}
    for verzoek in ({**k, "niveau": "1", "van_s": 0}, {**k, "niveau": "2", "van_s": True},
                    {**k, "niveau": "2", "van_s": -1}, {**k, "niveau": "2", "van_s": "0"},
                    {"taak": "kwaliteit", "bron": bron, "niveau": "2", "tot_s": 0}):
        assert bewaking.antwoord(verzoek, taken) == {"fout": "validation_error"}
