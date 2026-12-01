"""S-G3-12: telling van het recall-harnas (qc-recall tel/raak/lijst) op een kleine nepset."""

import json

from b03h.qc import recall


def _set(tmp_path):
    gw = {
        "varianten": [
            {"set": "T-QC", "klasse": "decode_error", "codecklasse": "h264", "effectief": True, "bestand": "t/a.mkv", "pakkettijd_s": 10.0},
            {"set": "T-QC", "klasse": "decode_error", "codecklasse": "h264", "effectief": True, "bestand": "t/b.mkv", "pakkettijd_s": 20.0},
            {"set": "T-QC", "klasse": "decode_error", "codecklasse": "h264", "effectief": False, "bestand": "t/c.mkv"},
            {"set": "T-QC", "klasse": "audio_dropout", "bestand": "t/d.mkv", "van_s": 5.0, "tot_s": 6.0},
            {"set": "T-QC", "klasse": "bitrate_drop", "bestand": "t/e.mkv"},
            {"set": "N-QC-rommelig", "klasse": "rommel", "bestand": "r/f.ts"},
        ],
        "n_qc_schoon_uit_corpus": {"afgeleid": ["x.mkv"], "echte_films": ["y.mkv"]},
    }
    (tmp_path / "grondwaarheid.json").write_text(json.dumps(gw), encoding="utf-8")
    return tmp_path


def test_lijst_neemt_alleen_relevante_klassen_en_de_negatieven(tmp_path):
    ids = [i["id"] for i in recall.lijst(_set(tmp_path))]
    assert ids == ["t/a.mkv", "t/b.mkv", "t/c.mkv", "t/d.mkv", "r/f.ts", "N-QC/x.mkv", "N-QC/y.mkv"]


def test_raak_decode_error_binnen_een_seconde():
    fout = [{"type": "decode_error", "ernst": "hoog", "bereiken": [[10.6, 10.6]]}]
    assert recall.raak("decode_error", fout, {"pakkettijd_s": 10.0}) == (True, True)
    assert recall.raak("decode_error", fout, {"pakkettijd_s": 12.0}) == (True, False)
    assert recall.raak("decode_error", [], {"pakkettijd_s": 10.0}) == (False, None)
    aanwijzing = [{"type": "decode_error", "ernst": "aanwijzing", "bereiken": [[10.0, 10.0]]}]
    assert recall.raak("decode_error", aanwijzing, {"pakkettijd_s": 10.0})[0] is False
    demuxer = [{"type": "container_error", "ernst": "hoog", "bereiken": [[9.8, 9.8]]}]
    assert recall.raak("decode_error", demuxer, {"pakkettijd_s": 10.0}) == (True, True)
    assert recall.raak("audio_shorter_than_video", [{"type": "audio_shorter_than_video", "ernst": "middel", "bereiken": []}], {})[0]


def test_tel_recall_wilson_en_negatieven(tmp_path):
    hoog = {"type": "decode_error", "ernst": "hoog", "bereiken": [[10.2, 10.2]]}
    oordelen = {
        "t/a.mkv": {"2": [hoog]},
        "t/b.mkv": {"2": []},
        "t/d.mkv": {"2": [{"type": "audio_dropout", "ernst": "middel", "bereiken": [[5.1, 6.0]]}]},
        "r/f.ts": {"2": [{"type": "decode_error", "ernst": "hoog", "bereiken": [[0, 0]]}]},
        "N-QC/x.mkv": {"2": []},
    }
    uit = recall.tel(_set(tmp_path), oordelen, "2")
    h264 = uit["klassen"]["decode_error/h264"]
    assert (h264["n"], h264["k"], h264["oordeel"], h264["binnen_1s"]) == (2, 1, "smoke-gate", 1.0)
    assert h264["gemist"] == ["t/b.mkv"]
    assert "decode_error/h264" in uit["klassen"] and len(uit["klassen"]) == 2  # niet-effectief en buiten de klassen tellen niet
    assert uit["klassen"]["audio_dropout"]["k"] == 1
    assert uit["negatief"]["N-QC-rommelig"]["met_hoog_of_middel"] == {"r/f.ts": ["decode_error/hoog"]}
    assert uit["negatief"]["N-QC"] == {"n": 2, "zonder_oordeel": 1, "met_hoog_of_middel": {}}
