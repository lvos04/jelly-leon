"""Differentiële controle-run: vergelijking van twee datamappen (synthetische 12.x-achtige tabellen)."""

from __future__ import annotations

import json
import sqlite3
from pathlib import Path
from unittest.mock import Mock

import pytest

from b03h.diffrun import _id, media_sha256, scenario, vergelijk, wacht_tot_stil, zet_alle_modules_aan
from b03h.jfapi import Http


def _db(pad: Path, *, laatste_activiteit: str, favoriet: int = 0, extra_item: bool = False, token: str = "geheim-a") -> Path:
    pad.parent.mkdir(parents=True, exist_ok=True)
    con = sqlite3.connect(pad)
    con.executescript("""
        CREATE TABLE Users (Id TEXT, Username TEXT, LastActivityDate TEXT, LastLoginDate TEXT);
        CREATE TABLE BaseItems (Id TEXT, Name TEXT, DateLastSaved TEXT);
        CREATE TABLE UserData (ItemId TEXT, UserId TEXT, IsFavorite INTEGER, Played INTEGER, PlaybackPositionTicks INTEGER,
                               LastPlayedDate TEXT);
        CREATE TABLE Devices (Id INTEGER, DeviceId TEXT, AccessToken TEXT, DateLastActivity TEXT);
    """)
    con.execute("INSERT INTO Users VALUES ('u1','beheer',?,?)", (laatste_activiteit, laatste_activiteit))
    con.execute("INSERT INTO BaseItems VALUES ('i1','Hero',?)", (laatste_activiteit,))
    if extra_item:
        con.execute("INSERT INTO BaseItems VALUES ('i2','Sintel','x')")
    con.execute("INSERT INTO UserData VALUES ('i1','u1',?,1,123450000,?)", (favoriet, laatste_activiteit))
    con.execute("INSERT INTO Devices VALUES (1,'harnas',?,?)", (token, laatste_activiteit))
    con.commit()
    con.close()
    return pad


def test_stock_tegen_stock_alleen_uitzonderingen(tmp_path: Path):
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="2026-11-09T10:00:00Z", token="geheim-a")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="2026-11-09T10:05:00Z", token="geheim-b")
    r = vergelijk(a, b)
    assert r["verschillen_buiten_uitzonderingen"] == 0
    assert set(r["uitzonderingen_geraakt"]["Users"]) == {"LastActivityDate", "LastLoginDate"}
    assert "AccessToken" in r["uitzonderingen_geraakt"]["Devices"]


def test_echt_verschil_gevonden_zonder_geheimen(tmp_path: Path):
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1", favoriet=0, token="geheim-a")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t2", favoriet=1, token="geheim-b")
    r = vergelijk(a, b)
    assert r["verschillen_buiten_uitzonderingen"] == 2
    assert r["tabellen"]["UserData"]["verschil_rijen"] == 2
    assert "geheim" not in str(r)


def test_toegestane_wijzigingslijst_per_module(tmp_path: Path):
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1", favoriet=0)
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t1", favoriet=1)
    assert vergelijk(a, b, {"UserData": {"IsFavorite"}})["verschillen_buiten_uitzonderingen"] == 0


def test_toegestane_lijst_sluit_userpolicy_uit(tmp_path: Path):
    """B03-022 (JLT-09 deel): geen module, ook Watch Together niet, mag de UserPolicy in de stockdatabase wijzigen."""
    lijst = json.loads((Path(__file__).resolve().parents[1] / "toegestaan-modules.json").read_text(encoding="utf-8"))
    assert not {t.lower() for t in lijst} & {"users", "permissions", "preferences", "accessschedules"}
    # Met die lijst blijft een gewijzigde gebruikersrij een verschil buiten de uitzonderingen.
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t1")
    con = sqlite3.connect(b)
    con.execute("UPDATE Users SET Username = 'gewijzigd'")
    con.commit()
    con.close()
    assert vergelijk(a, b, {t: set(k) for t, k in lijst.items()})["verschillen_buiten_uitzonderingen"] > 0


def test_extra_rij_telt(tmp_path: Path):
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t1", extra_item=True)
    r = vergelijk(a, b)
    assert r["verschillen_buiten_uitzonderingen"] == 1


def test_dubbele_beschermde_rij_telt(tmp_path: Path):
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t1")
    with sqlite3.connect(b) as db:
        db.execute("INSERT INTO UserData SELECT * FROM UserData")
    assert vergelijk(a, b)["tabellen"]["UserData"]["verschil_rijen"] == 1


@pytest.mark.parametrize(("gebruikers", "items"), [([], [{"Path": "film"}]), ([{"Id": "beheer"}], [])])
def test_scenario_weigert_lege_meting(gebruikers, items):
    server = Mock()
    server.jf.admin_id = "beheer"
    server.jf.items.return_value = items
    server.jf.a.doe.return_value = gebruikers
    with pytest.raises(ValueError, match="proefgebruiker"):
        scenario(server)


def _lijst(*standen: tuple[str, bool], etag: str = "stand") -> tuple[int, bytes, dict[str, str]]:
    items = [{"slug": slug, "enabled": aan} for slug, aan in standen]
    return 200, json.dumps({"items": items}).encode(), {"ETag": etag}


def test_ontdekt_alle_modules_en_controleert_elke_wijziging():
    api = Mock(spec=Http)
    begin = _lijst(("eerste", False), ("andere", False))
    tussen = _lijst(("eerste", True), ("andere", False), etag="gewijzigd")
    eind = _lijst(("eerste", True), ("andere", True), etag="laatste")
    api.ruw.side_effect = [begin, tussen, eind, eind]
    assert zet_alle_modules_aan(api) == ["andere", "eerste"]
    eerste, tweede = api.doe.call_args_list
    assert eerste.args == ("PUT", "/media/v1/modules/eerste")
    assert tweede.args == ("PUT", "/media/v1/modules/andere")
    assert eerste.kwargs["headers"]["If-Match"] == "stand"
    assert tweede.kwargs["headers"]["If-Match"] == "gewijzigd"
    assert eerste.kwargs["headers"]["Idempotency-Key"] != tweede.kwargs["headers"]["Idempotency-Key"]


def test_weigert_lege_modulelijst_en_schakelaar_die_uit_blijft():
    api = Mock(spec=Http)
    api.ruw.return_value = _lijst()
    with pytest.raises(ValueError, match="nul modules"):
        zet_alle_modules_aan(api)
    api.ruw.return_value = _lijst(("extra", False))
    with pytest.raises(ValueError, match="nog uit"):
        zet_alle_modules_aan(api)


def test_ontbrekende_of_lege_databases_leveren_geen_vergelijking(tmp_path: Path):
    a, b = tmp_path / "a.db", tmp_path / "b.db"
    with pytest.raises(FileNotFoundError):
        vergelijk(a, b)
    a.touch()
    b.touch()
    with pytest.raises(ValueError, match="geen tabellen"):
        vergelijk(a, b)


def test_ondertitelpublicatie_lijst_laat_alleen_sporen_en_itemdata_vrij(tmp_path: Path):
    """B03-047 (S-G3-08): MediaStreamInfos geheel en BaseItems.Data mogen wijzigen; UserData en de rest niet."""
    lijst = json.loads((Path(__file__).resolve().parents[1] / "toegestaan-subtitles.json").read_text(encoding="utf-8"))
    assert set(lijst) == {"MediaStreamInfos", "BaseItems"}
    toegestaan = {t: set(k) for t, k in lijst.items()}
    a = _db(tmp_path / "a/jellyfin.db", laatste_activiteit="t1")
    b = _db(tmp_path / "b/jellyfin.db", laatste_activiteit="t1")
    for pad, sporen in ((a, 2), (b, 3)):
        with sqlite3.connect(pad) as db:
            db.execute("CREATE TABLE MediaStreamInfos (ItemId TEXT, StreamIndex INTEGER, Path TEXT)")
            db.executemany("INSERT INTO MediaStreamInfos VALUES ('i1', ?, NULL)", [(i,) for i in range(sporen)])
            db.execute("CREATE TABLE Chapters (ItemId TEXT, ChapterIndex INTEGER)")
    r = vergelijk(a, b, toegestaan)
    assert r["verschillen_buiten_uitzonderingen"] == 0
    assert r["tabellen"]["MediaStreamInfos"] == {"rijen_a": 2, "rijen_b": 3, "geheel_toegestaan": True}
    assert r["uitzonderingen_geraakt"]["MediaStreamInfos"] == ["*"]
    # Een hoofdstuk erbij of een gewijzigde kijkrij blijft een verschil.
    with sqlite3.connect(b) as db:
        db.execute("INSERT INTO Chapters VALUES ('i1', 0)")
        db.execute("UPDATE UserData SET PlaybackPositionTicks = 0")
    r = vergelijk(a, b, toegestaan)
    assert r["tabellen"]["Chapters"]["verschil_rijen"] == 1
    assert r["tabellen"]["UserData"]["verschil_rijen"] == 2
    assert r["verschillen_buiten_uitzonderingen"] == 3


def _klok():
    t = [0.0]
    return (lambda: t[0]), (lambda d: t.__setitem__(0, t[0] + d))


def test_wacht_tot_stil_eist_drie_lege_peilingen_achter_elkaar():
    klok, slaap = _klok()
    standen = iter([["scan"], [], ["quality"], [], [], []])
    uit = wacht_tot_stil(lambda: next(standen), klok=klok, slaap=slaap)
    assert uit["klaar"] is True
    assert uit["peilingen"] == 6


def test_wacht_tot_stil_meldt_welke_job_na_de_bovengrens_niet_klaar_was():
    klok, slaap = _klok()
    uit = wacht_tot_stil(lambda: ["segments", "Scan Media Library"], bovengrens=10, interval=2, klok=klok, slaap=slaap)
    assert uit["klaar"] is False
    assert uit["niet_klaar"] == ["Scan Media Library", "segments"]


def _stroom_db(pad: Path, rijen: list[tuple]) -> Path:
    pad.parent.mkdir(parents=True, exist_ok=True)
    con = sqlite3.connect(pad)
    con.execute("CREATE TABLE MediaStreamInfos (ItemId TEXT, StreamIndex INTEGER, Codec TEXT)")
    con.executemany("INSERT INTO MediaStreamInfos VALUES (?,?,?)", rijen)
    con.commit()
    con.close()
    return pad


def test_streamvrijstelling_geldt_alleen_voor_het_gepubliceerde_item(tmp_path: Path):
    a = _stroom_db(tmp_path / "a.db", [("AAAA-1111", 0, "h264"), ("BBBB-2222", 0, "aac")])
    b = _stroom_db(tmp_path / "b.db", [("AAAA-1111", 0, "h264"), ("AAAA-1111", 1, "srt"), ("BBBB-2222", 0, "aac")])
    beperking = {"MediaStreamInfos": ("ItemId", {"aaaa1111"})}
    assert vergelijk(a, b, {"MediaStreamInfos": {"*"}}, beperking)["verschillen_buiten_uitzonderingen"] == 0
    c = _stroom_db(tmp_path / "c.db", [("AAAA-1111", 0, "h264"), ("BBBB-2222", 0, "ac3")])
    r = vergelijk(a, c, {"MediaStreamInfos": {"*"}}, beperking)
    assert r["verschillen_buiten_uitzonderingen"] == 2
    assert vergelijk(a, c, {"MediaStreamInfos": {"*"}})["verschillen_buiten_uitzonderingen"] == 0  # zonder beperking: oude gedrag


def test_item_id_uit_blob_en_tekst_geeft_dezelfde_sleutel():
    import uuid

    uid = uuid.uuid4()
    assert _id(uid.bytes_le) == _id(str(uid).upper()) == uid.hex


def test_media_sha256_ziet_een_gewijzigd_bestand(tmp_path: Path):
    (tmp_path / "bron").mkdir()
    (tmp_path / "bron/f.mp4").write_bytes(b"een")
    voor = media_sha256(tmp_path, {"/media/x": "bron"})
    (tmp_path / "bron/f.mp4").write_bytes(b"twee")
    assert voor != media_sha256(tmp_path, {"/media/x": "bron"})
    assert list(voor) == ["bron/f.mp4"]
