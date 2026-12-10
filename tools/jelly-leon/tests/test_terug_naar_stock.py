"""Vergelijkings- en restantenfuncties van terug_naar_stock.py (JLT-61 c), zonder Docker."""

from __future__ import annotations

import sqlite3
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "e2e"))

import terug_naar_stock as tns  # noqa: E402
import upgrade_proef as up  # noqa: E402


def test_gedocumenteerde_restanten_tellen_niet_een_onbekend_spoor_wel() -> None:
    paden = ["data/jelly-leon/devices/devices.db", "plugins/configurations/Jellyfin.Plugin.JellyLeon.xml",
             "jelly-leon/datamap-versie", "log/log_1.log", "data/jellyfin.db", "metadata/library/ab/Jelly Leon Testfilm/x.jpg",
             "data/JellyLeon-onbekend.json", "plugins/JellyLeon_12.4.0/Jellyfin.Plugin.JellyLeon.dll"]
    assert tns.plugin_restanten(paden, tns.RESTANTEN_CONFIG) == [
        "data/JellyLeon-onbekend.json", "plugins/JellyLeon_12.4.0/Jellyfin.Plugin.JellyLeon.dll"]
    assert tns.plugin_restanten(["jelly-leon/devices/beheerherhaling.db"], tns.RESTANTEN_CACHE) == []


def test_vreemde_tabellen_alleen_wat_stock_niet_kent() -> None:
    assert tns.vreemde_tabellen(["UserData", "Users", "JlSpoor"], ["Users", "UserData", "Extra"]) == ["JlSpoor"]
    assert tns.vreemde_tabellen([], ["Users"]) == []


def test_tabellen_telt_rijen_zonder_interne_tabellen(tmp_path: Path) -> None:
    db = tmp_path / "m.db"
    con = sqlite3.connect(db)
    con.executescript("CREATE TABLE a(id INTEGER PRIMARY KEY AUTOINCREMENT, x); INSERT INTO a(x) VALUES (1),(2);"
                      "CREATE TABLE b(y); DELETE FROM a;")
    con.close()
    assert tns.tabellen(db) == {"a": 0, "b": 0}


def test_een_gewijzigd_hervatpunt_is_een_verschil() -> None:
    voor = {"gebruikers": {"jl-gast": {"kijkgegevens": {"/f": {"PlaybackPositionTicks": 15}}}}, "items": ["/f"]}
    na = {"gebruikers": {"jl-gast": {"kijkgegevens": {"/f": {"PlaybackPositionTicks": 25}}}}, "items": ["/f"]}
    assert up.differences(voor, voor) == []
    verschil = up.differences(voor, na)
    assert len(verschil) == 1 and verschil[0].endswith(": 15 → 25")
    assert up.gebruikershashes(voor) != up.gebruikershashes(na)


@pytest.mark.parametrize("opname", [{"gebruikers": {}, "items": ["/f"]}, {"gebruikers": {"a": {}}, "items": []}])
def test_nul_gebruikers_of_nul_items_is_een_fout(opname: dict) -> None:
    with pytest.raises(RuntimeError):
        up.gebruikershashes(opname)


def test_stockimage_zonder_digest_is_een_omgevingsfout() -> None:
    assert tns.main(["--image", "x", "--expected-version", "12.4.0", "--stock-image", "jellyfin/jellyfin:12.4"]) == 3


def test_alleen_het_upstream_afmeldbericht_is_toegestaan() -> None:
    upstream = '[INF] [24] Emby.Server.Implementations.Session.SessionManager: Logging out access token "<geheim>"'
    assert tns.is_upstream_afmelding(upstream)
    assert not tns.is_upstream_afmelding('[INF] Jellyfin.Plugin.JellyLeon.Core: token "<geheim>"')
    assert not tns.is_upstream_afmelding("[INF] Emby.Server.Implementations.Session.SessionManager: wachtwoord x")
