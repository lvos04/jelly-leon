from xml.etree import ElementTree as ET

import pytest

from b03h import f2_schaal


def test_catalogus_tienduizend_unieke_films_en_deterministisch():
    cat = f2_schaal.catalogus()
    assert len(cat) == f2_schaal.ITEMS == 10_000
    assert len({c["id"] for c in cat}) == len({c["titel"] for c in cat}) == 10_000
    assert all(c["genres"] and len(c["tags"]) == 2 and len(c["acteurs"]) == 3 for c in cat)
    assert cat == f2_schaal.catalogus()
    assert cat != f2_schaal.catalogus(seed=1)


def test_tien_gebruikers_met_elk_tweehonderd_verschillende_titels():
    cat = f2_schaal.catalogus()
    rijen = f2_schaal.interacties(cat)
    assert len(rijen) == f2_schaal.GEBRUIKERS == 10
    ids = {c["id"] for c in cat}
    for kijk in rijen.values():
        assert len(kijk) == f2_schaal.INTERACTIES == 200
        assert len({r["item"] for r in kijk}) == 200 and {r["item"] for r in kijk} <= ids
        momenten = [r["datePlayed"] for r in kijk]
        assert momenten == sorted(momenten) and len(set(momenten)) == 200
    with pytest.raises(ValueError, match="meer interacties"):
        f2_schaal.interacties(cat[:5], per_gebruiker=6)


def test_schrijf_harde_links_en_leesbare_nfo(tmp_path):
    stub = tmp_path / "stub.mkv"
    stub.write_bytes(b"stub")
    cat = f2_schaal.catalogus(items=25)
    assert f2_schaal.schrijf(tmp_path / "media", stub, cat) == 25
    films = sorted((tmp_path / "media/Films").glob("*/*.mkv"))
    assert len(films) == 25 and all(f.stat().st_ino == stub.stat().st_ino for f in films)
    assert stub.stat().st_nlink == 26
    nfo = ET.parse(films[0].with_suffix(".nfo")).getroot()  # noqa: S314 - zelf geschreven testbestand
    assert nfo.tag == "movie" and nfo.findtext("title") == cat[0]["titel"]
    assert [g.text for g in nfo.findall("genre")] == cat[0]["genres"]
    # Nog een keer schrijven is veilig (geen dubbele link, zelfde NFO).
    assert f2_schaal.schrijf(tmp_path / "media", stub, cat) == 25
    assert stub.stat().st_nlink == 26
