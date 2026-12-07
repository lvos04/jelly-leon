from b03h.voorspelproef import samenvatting, vergelijk


def test_vergelijk_noemt_onbekend_nooit_gelijk():
    assert vergelijk("direct_play", True)
    assert vergelijk("transcode", False)
    assert not vergelijk("transcode", True)
    assert not vergelijk("onbekend", False)


def test_samenvatting_telt_percentage_en_afwijkende_items():
    rijen = [{"item": "a", "voorspeld": "transcode", "werkelijk": "transcode", "gelijk": True},
             {"item": "b", "voorspeld": "direct_play", "werkelijk": "transcode", "gelijk": False}]
    s = samenvatting(rijen)
    assert (s["n"], s["gelijk"], s["percentage"]) == (2, 1, 50.0)
    assert s["afwijkend"] == [{"item": "b", "voorspeld": "direct_play", "werkelijk": "transcode"}]
