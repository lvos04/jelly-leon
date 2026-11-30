"""Beeldpas voor F6 (S-G2-44, B03-073): gestapte beeldanalyse met een nep-ffmpeg; geen echte media, geen hardware-decode."""

import json
import os
import sys
from pathlib import Path

import pytest
from jl_werker import beeldpas, bestandspas, bewaking, opdrachten

# Nep-ffmpeg: beelden per tijd volgens "stukken" ([tot_s, klasse]); scdet-tekst voor de "wissels" binnen [ss, ss + t].
NEP_FFMPEG = r'''
import json, os, sys
args = sys.argv[1:]
bron = args[args.index("-i") + 1]
gedrag = json.load(open(bron + ".nep.json"))
with open(bron + ".nep.args", "a") as log:
    log.write(json.dumps(args) + "\n")
with open(bron, "rb") as f:
    f.read(4096)
ss = float(args[args.index("-ss") + 1])
tot = ss + float(args[args.index("-t") + 1]) if "-t" in args else gedrag["duur"]
tot = min(tot, gedrag["duur"])
B, H, MB, MH = 64, 36, 256, 144
def klein(klasse):
    if klasse == "Z":
        return bytes(B * H * 3)
    if klasse == "A":  # wit op zwart, ongeveer 5 procent tekst
        return b"".join(b"\xff\xff\xff" if i % 20 == 0 else b"\x00\x00\x00" for i in range(B * H))
    return b"".join(b"\xff\x00\x00" if i % 2 else b"\x00\xff\x00" for i in range(B * H))
def masker(klasse):  # T: elf tekstregels van 3 rijen met lege regelafstand; anders leeg
    rijen = [bytes([255] * 100 + [0] * (MB - 100)) if klasse == "T" and r % 14 < 3 else bytes(MB) for r in range(MH)]
    return b"".join(bytes(x for v in rij for x in (v, v, v)) for rij in rijen)
def beeld(klasse):
    boven = klein("I" if klasse == "T" else klasse)
    return b"".join(boven[r * B * 3:(r + 1) * B * 3] + bytes((MB - B) * 3) for r in range(H)) + masker(klasse)
def klasse(t):
    for grens, k in gedrag["stukken"]:
        if t < grens:
            return k
    return "Z"
if "rawvideo" in args:
    fps = int(args[args.index("-filter_complex") + 1].split("fps=")[1][0])
    i = 0
    while ss + i / fps < tot:
        os.write(1, beeld(klasse(ss + i / fps)))
        i += 1
else:
    for n, w in enumerate(w for w in gedrag["wissels"] if ss <= w <= tot):
        os.write(1, f"frame:{n} pts:{int(w * 1000)} pts_time:{w}\nlavfi.scd.mafd=30.0\nlavfi.scd.score=15.600\n".encode())
'''

DUUR = 300.0
STUKKEN = [[200, "I"], [260, "A"], [275, "Z"], [290, "I"], [DUUR, "Z"]]


@pytest.fixture
def omgeving(tmp_path, monkeypatch):
    bin_ = tmp_path / "bin"
    bin_.mkdir()
    (bin_ / "ffmpeg").write_text(f"#!{sys.executable}\n{NEP_FFMPEG}")
    (bin_ / "ffmpeg").chmod(0o755)
    monkeypatch.setattr(opdrachten, "FFMPEG_MAP", bin_)
    monkeypatch.setattr(opdrachten, "PYTHON", Path(sys.executable))
    media = tmp_path / "media"
    media.mkdir()
    monkeypatch.setattr(bestandspas, "MEDIA", media)
    cache = tmp_path / "cache" / "jelly-leon" / "beeldpas"

    def maak(naam="aflevering.mkv", **gedrag) -> str:
        pad = media / naam
        pad.write_bytes(os.urandom(50_000))
        Path(str(pad) + ".nep.json").write_text(json.dumps({"duur": DUUR, "stukken": STUKKEN, "wissels": [200.0, 275.0], **gedrag}))
        return str(pad)

    return maak, cache


def pixels(klasse: str) -> bytes:
    n = opdrachten.BEELD_B * opdrachten.BEELD_H
    if klasse == "Z":
        return bytes(n * 3)
    if klasse == "A":
        return b"".join(b"\xff\xff\xff" if i % 20 == 0 else b"\x00\x00\x00" for i in range(n))
    return b"".join(b"\xff\x00\x00" if i % 2 else b"\x00\xff\x00" for i in range(n))


def test_beeldklassen_volgen_de_vaste_grenzen():
    assert beeldpas.beeldmaten(pixels("Z"))[0] == "Z"
    klasse, maten = beeldpas.beeldmaten(pixels("A"))
    assert klasse == "A" and maten["tekst"] == 0.05 and maten["verzadiging"] == 0
    assert beeldpas.beeldmaten(pixels("I"))[0] == "I"
    # Een lege lichte kaart (paginawissel die vervaagt) is Z; een donkergrijs beeld zonder tekst ook.
    assert beeldpas.beeldmaten(b"\x80" * (64 * 36 * 3))[0] == "Z"
    assert len(maten["dhash"]) == 16 and int(maten["dhash"], 16) >= 0


def tekstmasker(regels: int, hoogte: int = 3, afstand: int = 14, breed: int = 100, tussen: int = 0) -> bytes:
    b, h = opdrachten.MASKER_B, opdrachten.MASKER_H
    regel = bytes([255] * breed + [0] * (b - breed))
    leeg = bytes([255] * tussen + [0] * (b - tussen))
    return b"".join(regel if r // afstand < regels and r % afstand < hoogte else leeg for r in range(h))


def test_tekst_over_beeld_vraagt_genoeg_smalle_regels_met_lege_regelafstand():
    klasse, maten = beeldpas.beeldmaten(pixels("I"), tekstmasker(10))
    assert klasse == "T" and (maten["regels"], maten["regels40"], maten["concentratie"]) == (10, 10, 1.0)
    # Te weinig regels, te hoge banden (geen tekstregel), geen regelafstand of een egaal gevuld masker: overig beeld.
    assert beeldpas.beeldmaten(pixels("I"), tekstmasker(9))[0] == "I"
    assert beeldpas.beeldmaten(pixels("I"), tekstmasker(10, hoogte=8, afstand=14))[0] == "I"
    assert beeldpas.beeldmaten(pixels("I"), tekstmasker(10, tussen=40))[0] == "I"
    assert beeldpas.beeldmaten(pixels("I"), bytes([255]) * (opdrachten.MASKER_B * opdrachten.MASKER_H))[0] == "I"
    # Zwak masker (onder drempel 40) haalt de tweede drempel niet; zwart en kaarttekst houden hun klasse.
    assert beeldpas.beeldmaten(pixels("I"), bytes(min(v, 30) for v in tekstmasker(10)))[0] == "I"
    assert beeldpas.beeldmaten(pixels("Z"), tekstmasker(10))[0] == "Z"
    assert beeldpas.beeldmaten(pixels("A"), tekstmasker(10))[0] == "A"
    # Mutatiebewijs: met REGELS_MIN = 11 is hetzelfde beeld geen T meer.
    oud = beeldpas.REGELS_MIN
    beeldpas.REGELS_MIN = 11
    try:
        assert beeldpas.beeldmaten(pixels("I"), tekstmasker(10))[0] == "I"
    finally:
        beeldpas.REGELS_MIN = oud


def test_blokken_overbruggen_overig_beeld_alleen_kort_tussen_twee_t_beelden():
    t = [(0, "T"), (0.5, "I"), (1, "I"), (1.5, "I"), (2, "T"), (2.5, "I"), (5, "T"), (5.5, "Z"), (6, "A")]
    assert beeldpas.blokken(t) == [(0, 2), (5, 6)]
    # Overig beeld na een kaart (A) of vóór een kaart breekt altijd; T-I-A ook.
    assert beeldpas.blokken([(0, "A"), (0.5, "I"), (1, "T")]) == [(0, 0), (1, 1)]
    assert beeldpas.blokken([(0, "T"), (0.5, "I"), (1, "A")]) == [(0, 0), (1, 1)]
    assert beeldpas.kandidaatvensters([(100, "T"), (200, "I")], 90) == [[90, 115]]


def test_blokken_overbruggen_alleen_kort_zwart_tussen_aftitelingbeelden():
    reeks = [(0, "I"), (1, "A"), (2, "Z"), (3, "A"), (4, "I"), (5, "A"), (6, "A"), (20, "A")]
    assert beeldpas.blokken(reeks) == [(1, 3), (5, 6), (20, 20)]
    # Een lange zwarte pauze breekt het blok.
    assert beeldpas.blokken([(0, "A"), (1, "Z"), (4, "Z"), (5, "A")]) == [(0, 0), (5, 5)]
    assert beeldpas.kandidaatvensters([(100, "A"), (110, "A"), (200, "I")], 90) == [[90, 125]]


def test_scenewissels_lezen_alleen_scores_van_minstens_10():
    tekst = "frame:0 pts:1 pts_time:185.0\nlavfi.scd.mafd=1\nlavfi.scd.score=15.6\nframe:1 pts:2 pts_time:186.04\nlavfi.scd.score=3.1\n"
    assert beeldpas.scenewissels(tekst) == [[185.0, 15.6]]


def test_opdrachten_schrijven_alleen_naar_een_pijp_en_decoderen_op_de_cpu():
    for opdracht in (opdrachten.bouw_beeld("/media/a.mkv", 10, None, 1, True), opdrachten.bouw_beeld("/media/a.mkv", 10, 30, 2, False),
                     opdrachten.bouw_scenewissels("/media/a.mkv", 10, 6)):
        assert [a for a in opdracht if a.startswith("/")][1:] == ["/media/a.mkv"]
        assert opdracht[-1] in ("pipe:1", "-") and "-y" not in opdracht
        assert not any("hwaccel" in a or "vaapi" in a or "qsv" in a for a in opdracht)  # BG-35: alleen CPU
    for fout in (lambda: opdrachten.bouw_beeld("a.mkv", 0, None, 1, True), lambda: opdrachten.bouw_beeld("/a.mkv", 0, None, 3, True),
                 lambda: opdrachten.bouw_beeld("/a.mkv", -1, None, 1, True), lambda: opdrachten.bouw_scenewissels("/a.mkv", True, 1)):
        with pytest.raises(ValueError, match="geweigerd"):
            fout()


def test_beeldpas_stapt_van_sleutelbeelden_naar_vensters_en_grenzen_en_cachet(omgeving):
    maak, cache = omgeving
    bron = maak()
    uit = beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150}, cache)
    assert uit["uit_cache"] is False and uit["gelezen_bytes"]["totaal"] > 0
    invoer = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())
    k = invoer["kenmerken"]
    assert invoer["versie"] == beeldpas.VERSIE and k["van_s"] == 150 and k["decode"] == "cpu"
    assert [t for t, kl in k["sleutelbeelden"] if kl == "A"][:1] == [200.0]
    assert k["vensters"] == [[185.0, 274.0]]
    assert all(b[0] == 185.0 + i / 2 for i, b in enumerate(k["beelden"]))
    assert beeldpas.blokken([(b[0], b[1]) for b in k["beelden"]]) == [(200.0, 259.5)]
    assert k["grenzen"] == [[197.0, 203.0], [256.5, 262.5]]
    assert k["scenewissels"] == [[200.0, 15.6]]
    # Stap 4c leest alleen de grensvensters; elke opdracht heeft alleen de bron als pad.
    regels = [json.loads(r) for r in Path(bron + ".nep.args").read_text().splitlines()]
    assert len(regels) == 1 + 1 + 2 and "-skip_frame" in regels[0] and "-skip_frame" not in regels[1]
    assert all("erosion,erosion,dilation,dilation" in r[r.index("-filter_complex") + 1] for r in regels[:2])

    # Tweede keer: uit de cache, 0 bytes media; een ander staartbegin rekent opnieuw.
    assert beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150}, cache)["gelezen_bytes"] == {"totaal": 0}
    assert beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 160.5}, cache)["uit_cache"] is False


def test_beeldpas_in_twee_fasen_leest_de_staart_een_keer_en_geeft_hetzelfde(omgeving):
    """S-G4-17: segments.tail_keyframes (fase staart, alleen 4a) en daarna segments.window_video (fase vensters)."""
    maak, cache = omgeving
    bron = maak()
    args = Path(bron + ".nep.args")
    staart = beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "staart"}, cache)
    assert staart["uit_cache"] is False and set(staart["gelezen_bytes"]) == {"staart", "vensters", "grenzen", "kop", "totaal"}
    assert staart["gelezen_bytes"]["vensters"] == 0 and staart["gelezen_bytes"]["grenzen"] == 0
    k = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())["kenmerken"]
    assert k["fase"] == "staart" and "beelden" not in k and [t for t, kl in k["sleutelbeelden"] if kl == "A"][:1] == [200.0]
    assert len(args.read_text().splitlines()) == 1 and "-skip_frame" in json.loads(args.read_text().splitlines()[0])
    # Nog een staartfase: uit de cache. De vensterfase leest de staart niet opnieuw.
    assert beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "staart"}, cache)["gelezen_bytes"] == {"totaal": 0}
    vensters = beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "vensters"}, cache)
    assert vensters["uit_cache"] is False and vensters["gelezen_bytes"]["staart"] == 0
    regels = [json.loads(r) for r in args.read_text().splitlines()]
    assert len(regels) == 1 + 1 + 2 and not any("-skip_frame" in r for r in regels[1:])
    twee = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())["kenmerken"]
    assert "fase" not in twee and twee["vensters"] == [[185.0, 274.0]] and twee["scenewissels"] == [[200.0, 15.6]]
    # Daarna is alles uit de cache, ook een staartfase; de oude vorm (zonder fase) geeft dezelfde kenmerken.
    assert beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "vensters"}, cache)["uit_cache"] is True
    assert beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "staart"}, cache)["uit_cache"] is True
    (cache / f"{bestandspas.sleutel(bron)}.json").unlink()
    beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150}, cache)
    assert json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())["kenmerken"] == twee


def test_beeldpas_vensterfase_zonder_staart_of_met_een_ander_staartbegin_rekent_alles(omgeving):
    maak, cache = omgeving
    bron = maak()
    beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 160.5, "fase": "staart"}, cache)
    uit = beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150, "fase": "vensters"}, cache)
    assert uit["gelezen_bytes"]["staart"] > 0
    k = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())["kenmerken"]
    assert k["van_s"] == 150 and k["vensters"] == [[185.0, 274.0]]


def test_beeldpas_vindt_tekst_over_beeld_via_het_masker(omgeving):
    maak, cache = omgeving
    bron = maak(stukken=[[200, "I"], [260, "T"], [290, "I"], [DUUR, "Z"]])
    beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150}, cache)
    k = json.loads((cache / f"{bestandspas.sleutel(bron)}.json").read_text())["kenmerken"]
    assert [t for t, kl in k["sleutelbeelden"] if kl == "T"][:1] == [200.0] and k["vensters"] == [[185.0, 274.0]]
    assert beeldpas.blokken([(b[0], b[1]) for b in k["beelden"]]) == [(200.0, 259.5)]
    assert {tuple(b[7:]) for b in k["beelden"] if b[1] == "T"} == {(11, 11, 1.0)}


def test_beeldpas_zonder_beeld_of_bij_een_gewijzigd_bestand_schrijft_niets(omgeving, monkeypatch):
    maak, cache = omgeving
    bron = maak(duur=10.0)
    with pytest.raises(bestandspas.PasFout) as fout:
        beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 50}, cache)
    assert (fout.value.code, fout.value.reden) == ("media_decode_failed", "geen_beeld_gedecodeerd")

    bron = maak("b.mkv")
    echt = beeldpas.bereken

    def wijzig(*args):
        os.utime(bron, ns=(2, 2))
        return echt(*args)

    monkeypatch.setattr(beeldpas, "bereken", wijzig)
    with pytest.raises(bestandspas.PasFout) as fout:
        beeldpas.voer_uit(bewaking.Taken(), {"bron": bron, "van_s": 150}, cache)
    assert fout.value.code == "media_changed"
    assert not (cache / f"{bestandspas.sleutel(bron)}.json").exists()


@pytest.mark.parametrize("verzoek", [
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": True},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": -1},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 1e6},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": "10"},
    {"taak": "beeldpas", "bron": "/media/a.mkv"},
    {"taak": "beeldpas", "bron": "media/a.mkv", "van_s": 10},
    {"taak": "beeldpas", "bron": "/config/data/jellyfin.db", "van_s": 10},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 10, "uitvoer": "/media/a.json"},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 10, "hwaccel": "vaapi"},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 10, "fase": "alles"},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 10, "fase": 1},
    {"taak": "beeldpas", "bron": "/media/a.mkv", "van_s": 10, "fase": "staart", "uitvoer": "/media/a.json"},
])
def test_socket_weigert_een_beeldpas_met_vreemde_velden(verzoek):
    taken = bewaking.Taken()
    assert bewaking.antwoord(verzoek, taken) == {"fout": "validation_error"}
    assert taken.pids() == set()
