"""Controleert het eindoordeel van JLT-65 met drie wegwerpdatabases en bestandsbomen."""
from __future__ import annotations

import hashlib
import json
import sqlite3
import sys
import uuid
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import plugin_proef as proef  # noqa: E402


def test_grensantwoord_vraagt_de_hele_contractfout() -> None:
    inhoud = {"code": "payload_too_large", "message": "Te groot", "details": {"max_bytes": 1048576}, "trace_id": str(uuid.uuid4())}
    kop = {"content-type": "application/json; charset=utf-8", "cache-control": "no-store"}
    assert proef.is_grensantwoord(413, inhoud, kop)
    for fout in (None, {}, {**inhoud, "details": {}}, {**inhoud, "trace_id": None}, {**inhoud, "message": ""}):
        assert not proef.is_grensantwoord(413, fout, kop)
    assert not proef.is_grensantwoord(200, inhoud, kop)
    assert not proef.is_grensantwoord(413, inhoud, {})
    assert not proef.is_grensantwoord(413, inhoud, kop, 65536)
    assert proef.is_grensantwoord(413, {**inhoud, "details": {"max_bytes": 65536}}, kop, 65536)


def test_grensantwoord_volgt_de_eigen_grens_van_de_route() -> None:
    kop = {"content-type": "application/json; charset=utf-8", "cache-control": "no-store"}
    probe = {"code": "payload_too_large", "message": "Te groot", "details": {"max_bytes": 65536}, "trace_id": str(uuid.uuid4())}
    grens = proef.EIGEN_GRENS["/media/v1/devices/self/probe"]
    assert proef.is_grensantwoord(413, probe, kop, grens)
    assert not proef.is_grensantwoord(413, probe, kop)
    assert not proef.is_grensantwoord(413, {**probe, "details": {"max_bytes": 1048576}}, kop, grens)


def test_jl4_proef_meldt_een_opstartfout_zonder_verzoekgegevens(tmp_path: Path, monkeypatch) -> None:
    rapport = tmp_path / "jl4.json"
    opgeruimd = []

    def zonder_server(_server):
        raise OSError("testwaarde_uit_de_aanvraag")

    monkeypatch.setattr(proef.Server, "start", zonder_server)
    monkeypatch.setattr(proef.Server, "ruim_op", lambda server: opgeruimd.append(server.naam))
    assert proef.main(["--alleen-hub", "--image", "proef", "--werkmap", str(tmp_path), "--rapport", str(rapport)]) == 1
    inhoud = json.loads(rapport.read_text())
    assert inhoud["schema"] == "jelly-leon/jl4-proef/1"
    assert not inhoud["geslaagd"]
    assert inhoud["openapi_sha256"] == hashlib.sha256(proef.OPENAPI.read_bytes()).hexdigest()
    assert len(opgeruimd) == 1 and not (tmp_path / opgeruimd[0]).exists()
    assert "testwaarde_uit_de_aanvraag" not in rapport.read_text()


@pytest.mark.parametrize("afwijkende_revisie", [False, True])
def test_rapport_identificeert_exact_het_gekozen_plugincontract(tmp_path: Path, monkeypatch, afwijkende_revisie: bool) -> None:
    rapport = tmp_path / "rapport.json"
    args = ["--image", "proef", "--werkmap", str(tmp_path), "--rapport", str(rapport)]
    contract = proef.OPENAPI
    if afwijkende_revisie:
        contract = tmp_path / "prototype.json"
        contract.write_text('{"paths": {}}')
        args.extend(["--openapi-bestand", str(contract)])

    def zonder_server(*args, **kwargs):
        raise OSError("deze unittestrun heeft geen server")

    monkeypatch.setattr(proef.subprocess, "run", zonder_server)
    assert proef.main(args) == 1
    uitkomst = json.loads(rapport.read_text())
    assert uitkomst["openapi_sha256"] == hashlib.sha256(contract.read_bytes()).hexdigest()
    assert not uitkomst["geslaagd"]


def test_zaaien_voegt_hoofdstuk_en_segment_toe_naast_bestaande_rijen(tmp_path: Path) -> None:
    film = uuid.uuid4()
    item = str(film).upper()
    (tmp_path / "data").mkdir()
    with sqlite3.connect(tmp_path / "data/jellyfin.db") as db:
        db.executescript("""
            CREATE TABLE BaseItems(Id TEXT PRIMARY KEY);
            CREATE TABLE Chapters(ItemId TEXT REFERENCES BaseItems, ChapterIndex INTEGER, StartPositionTicks INTEGER, Name TEXT,
                                  PRIMARY KEY(ItemId, ChapterIndex));
            CREATE TABLE MediaSegments(Id TEXT PRIMARY KEY, ItemId TEXT REFERENCES BaseItems, Type INTEGER,
                                       StartTicks INTEGER, EndTicks INTEGER, SegmentProviderId TEXT);
            """)
        db.execute("INSERT INTO BaseItems VALUES (?)", (item,))
        db.execute("INSERT INTO Chapters VALUES (?, 0, 0, 'Bestaand')", (item,))
        db.execute("INSERT INTO MediaSegments VALUES ('bestaand', ?, 4, 20000000, 30000000, 'andere bron')", (item,))
        db.commit()
        proef.zaai_hoofdstuk_en_segment(tmp_path, film.hex)
        assert db.execute("SELECT ChapterIndex, Name FROM Chapters WHERE ItemId = ? ORDER BY ChapterIndex",
                          (item,)).fetchall() == [(0, "Bestaand"), (1, "Proefhoofdstuk")]
        assert db.execute("SELECT SegmentProviderId, StartTicks FROM MediaSegments WHERE ItemId = ? ORDER BY SegmentProviderId",
                          (item,)).fetchall() == [("andere bron", 20000000), ("proefbron", 10000000)]


@pytest.fixture
def servers(tmp_path: Path) -> list[proef.Server]:
    runs = [proef.Server(naam, "", tmp_path / naam, tmp_path / "media") for naam in ("a1", "a2", "b")]
    for server in runs:
        (server.config / "data").mkdir(parents=True)
        with sqlite3.connect(server.config / "data/jellyfin.db") as db:
            db.execute("CREATE TABLE UserData(ItemId INTEGER, PlaybackPositionTicks INTEGER)")
            db.execute("INSERT INTO UserData VALUES (1, 15000000)")
            for tabel in set(proef.BESCHERMD) - {"UserData"}:
                db.execute(f'CREATE TABLE "{tabel}"(Id INTEGER)')  # noqa: S608 - vaste lijst uit de proef
                db.execute(f'INSERT INTO "{tabel}" VALUES (1)')  # noqa: S608
    return runs


def test_gewist_hervatpunt_maakt_tabel_en_eindoordeel_rood(tmp_path: Path, servers: list[proef.Server]) -> None:
    controle = proef.Verslag()
    proef.vergelijk_databases(controle, tmp_path / "voor", *servers)
    assert controle.geslaagd
    with sqlite3.connect(servers[2].config / "data/jellyfin.db") as db:
        db.execute("UPDATE UserData SET PlaybackPositionTicks = 0")
    verslag = proef.Verslag()
    tabellen = proef.vergelijk_databases(verslag, tmp_path / "na", *servers)
    assert tabellen["data/jellyfin.db"]["UserData"]["afwijkende_kolommen"] == ["PlaybackPositionTicks"]
    assert not verslag.geslaagd
    assert {r["test"] for r in verslag.regels if not r["geslaagd"]} == {
        "data/jellyfin.db: geen tabel wijkt af van de controle-run",
        "UserData (kijkgeschiedenis) exact gelijk, zonder masker",
    }


def test_geen_uitspraak_over_beschermde_tabel_keurt_proef_af(tmp_path: Path, servers: list[proef.Server]) -> None:
    with sqlite3.connect(servers[1].config / "data/jellyfin.db") as db:
        db.execute("INSERT INTO Preferences VALUES (2)")
    verslag = proef.Verslag()
    proef.vergelijk_databases(verslag, tmp_path, *servers)
    assert not verslag.geslaagd
    assert any("beschermde tabellen" in r["test"] and not r["geslaagd"] for r in verslag.regels)


def test_userdata_met_ruismasker_wordt_geweigerd(tmp_path: Path, servers: list[proef.Server]) -> None:
    with sqlite3.connect(servers[1].config / "data/jellyfin.db") as db:
        db.execute("UPDATE UserData SET PlaybackPositionTicks = 1")
    verslag = proef.Verslag()
    proef.vergelijk_databases(verslag, tmp_path, *servers)
    assert not verslag.geslaagd
    assert any("zonder masker" in r["test"] and not r["geslaagd"] for r in verslag.regels)


@pytest.mark.parametrize("opdracht", ["DELETE FROM MediaSegments", "DROP TABLE MediaSegments"])
def test_lege_of_ontbrekende_referentie_keurt_proef_af(tmp_path: Path, servers: list[proef.Server], opdracht: str) -> None:
    for server in servers:
        with sqlite3.connect(server.config / "data/jellyfin.db") as db:
            db.execute(opdracht)
    verslag = proef.Verslag()
    proef.vergelijk_databases(verslag, tmp_path, *servers)
    assert not verslag.geslaagd
    assert any("referentierijen" in r["test"] and "MediaSegments" in r["detail"] and not r["geslaagd"] for r in verslag.regels)


def test_extra_bestand_buiten_plugindata_keurt_proef_af(servers: list[proef.Server]) -> None:
    controle = proef.Verslag()
    proef.vergelijk_bomen(controle, *servers)
    assert controle.geslaagd
    (servers[2].config / "data/onverwacht").write_bytes(b"test")
    verslag = proef.Verslag()
    proef.vergelijk_bomen(verslag, *servers)
    assert not verslag.geslaagd
    assert any("toegestane plekken" in r["test"] and not r["geslaagd"] for r in verslag.regels)


def test_nieuw_buiten_meldt_alleen_wijzigingen_buiten_de_toegestane_map() -> None:
    voor = {"jelly-leon/a": "1", "images/x": "1"}
    na = {"jelly-leon/a": "2", "jelly-leon/b": "1", "images/x": "1", "images/y": "1", "transcodes/z": "1"}
    assert proef.nieuw_buiten(voor, na, "jelly-leon/") == ["images/y", "transcodes/z"]
    assert proef.nieuw_buiten(voor, {**voor, "images/x": "2"}, "jelly-leon/") == ["images/x"]


class _Werker:
    """Nagebootste `docker exec`/`docker diff` voor de werkerproef, zonder container."""

    def __init__(self, server: proef.Server, passen: list[dict], laag_na: str = "", schrijf: str = "") -> None:
        self.server, self.passen, self.laag_na, self.schrijf = server, passen, laag_na, schrijf
        self.laag = "C /tmp\nA /tmp/clr-debug-pipe-12-in\n"

    def __call__(self, *args: str, check: bool = True, timeout: int = 600):
        from subprocess import CompletedProcess
        if args[0] == "diff":
            return CompletedProcess(args, 0, self.laag, "")
        if "test" in args:
            return CompletedProcess(args, 0 if self.passen is not None else 1, "", "")
        if self.schrijf:
            (self.server.map / self.schrijf).parent.mkdir(parents=True, exist_ok=True)
            (self.server.map / self.schrijf).write_bytes(b"x")
        self.laag += self.laag_na
        return CompletedProcess(args, 0, json.dumps(self.passen) + "\n", "")


@pytest.fixture
def werkserver(tmp_path: Path) -> proef.Server:
    server = proef.Server("proef-b", "proef", tmp_path / "b", tmp_path / "media")
    (server.map / "cache").mkdir(parents=True)
    server.config.mkdir()
    server.container_id = "proef"
    return server


GOEDE_PAS = {"klaar": True, "uit_cache": False, "gelezen_bytes": 1000, "grootte": 1000, "fout": None, "reden": None}


@pytest.mark.parametrize(("passen", "laag_na", "schrijf", "goed"), [
    ([GOEDE_PAS, GOEDE_PAS], "", "cache/jelly-leon/bestandspas/a.json", True),
    ([GOEDE_PAS, GOEDE_PAS], "A /tmp/ffmpeg-4411.log\n", "", False),
    ([GOEDE_PAS, GOEDE_PAS], "", "cache/transcodes/a.ts", False),
    ([GOEDE_PAS, GOEDE_PAS], "", "config/data/elders.json", False),
    ([GOEDE_PAS, {**GOEDE_PAS, "uit_cache": True}], "", "", False),
    ([GOEDE_PAS], "", "", False),
])
def test_werker_bestandspas_eist_echte_passen_en_niets_buiten_de_eigen_mappen(
        monkeypatch, werkserver: proef.Server, passen: list[dict], laag_na: str, schrijf: str, goed: bool) -> None:
    monkeypatch.setattr(proef, "docker", _Werker(werkserver, passen, laag_na, schrijf))
    verslag = proef.Verslag()
    assert proef.werker_bestandspas(verslag, werkserver)["uitgevoerd"]
    assert verslag.geslaagd is goed


def test_werker_bestandspas_op_stock_zonder_werker_meet_niets(monkeypatch, werkserver: proef.Server) -> None:
    monkeypatch.setattr(proef, "docker", _Werker(werkserver, None))
    verslag = proef.Verslag()
    assert proef.werker_bestandspas(verslag, werkserver) == {"uitgevoerd": False, "reden": "image zonder werker (stock met losse DLL)"}
    assert verslag.regels == []


def test_ruwe_mediaguard_antwoorden_dragen_elk_merkteken_buiten_de_witte_lijst() -> None:
    merk = {n: f"mg-{n}" for n in ("lane", "gebruiker", "email", "sleutel", "pad", "taakgebruiker", "reden", "sessie", "titel")}
    antwoorden = proef.mg_ruwe_antwoorden(merk)
    assert set(antwoorden) == {"auth.me", "app.status", "mediaserver.status"}
    tekst = json.dumps(antwoorden)
    assert all(w in tekst for w in merk.values())
    assert antwoorden["auth.me"]["role"] == "viewer" and antwoorden["mediaserver.status"]["connected"] is True


def test_hub_rol_kind_wordt_op_elke_connectorroute_gemeten(monkeypatch) -> None:
    doc = {"paths": {"/connector/v1/discover": {"get": {}}, "/connector/v1/propose": {"post": {}},
                     "/connector/v1/evidence/{id}": {"get": {}}, "/media/v1/version": {"get": {}}}}
    plugin = proef.Plugin.__new__(proef.Plugin)
    plugin.v, plugin.doc, plugin.hub, plugin.tokens = proef.Verslag(), doc, proef.HubSim(), []
    gevraagd: list[tuple[str, str]] = []
    verwacht: list[tuple[str, int, str | None]] = []
    monkeypatch.setattr(plugin, "hub_vraag", lambda m, p, *_a, **_k: gevraagd.append((m, p)) or (403, {}, b""))
    monkeypatch.setattr(plugin, "schema", lambda *a, **k: True)
    monkeypatch.setattr(plugin, "fout", lambda _j, naam, _a, status, _c, reden=None: verwacht.append((naam, status, reden)) or True)
    plugin.hub_weigeringen()
    kind = {n for n, s, r in verwacht if "rol kind op" in n and s == 403 and r == "role_kind"}
    assert kind == {"Hub: rol kind op GET /connector/v1/discover → 403", "Hub: rol kind op POST /connector/v1/propose → 403",
                    "Hub: rol kind op GET /connector/v1/evidence/{id} → 403"}
    assert ("GET", "/connector/v1/evidence/abc") in gevraagd


def test_terug_naar_stock_staat_alleen_de_gedocumenteerde_restanten_toe(servers: list[proef.Server]) -> None:
    (servers[2].config / "data/jelly-leon").mkdir()
    (servers[2].config / "data/jelly-leon/kern.db").write_bytes(b"x")
    (servers[2].config / "plugins/configurations").mkdir(parents=True)
    (servers[2].config / "plugins/configurations/Jellyfin.Plugin.JellyLeon.xml").write_bytes(b"<x/>")
    goed = proef.Verslag()
    proef.vergelijk_bomen(goed, *servers, proef.TERUG_RESTANTEN, "D")
    assert goed.geslaagd
    (servers[2].config / "plugins/JellyLeon_0.1.0.0").mkdir()
    (servers[2].config / "plugins/JellyLeon_0.1.0.0/Jellyfin.Plugin.JellyLeon.dll").write_bytes(b"dll")
    fout = proef.Verslag()
    proef.vergelijk_bomen(fout, *servers, proef.TERUG_RESTANTEN, "D")
    assert not fout.geslaagd
    assert any("(run D)" in r["test"] and "JellyLeon_0.1.0.0" in r["detail"] and not r["geslaagd"] for r in fout.regels)


class _Terug:
    """Nagebootste beheerder en plugin voor "Jelly Leon bovenaan" en "Verwijderen voorbereiden"."""

    def __init__(self, opties: Path, herstel: bool = True, open_: list | None = None) -> None:
        self.opties, self.herstel, self.open_ = opties, herstel, open_ or []
        self.http = self
        self.schakels: list[tuple[str, bool]] = []

    def doe(self, methode: str, pad: str, *args):
        assert (methode, pad) == ("GET", "/Library/VirtualFolders")
        return [{"Name": "Muziek", "ItemId": "m"}, {"Name": "Films", "ItemId": "f"}]

    def schakel(self, slug: str, aan: bool) -> None:
        self.schakels.append((slug, aan))

    def sessie_vraag(self, wie, methode: str, pad: str, body=None, kop=None):
        assert "Idempotency-Key" in kop
        if pad.endswith("/provider-order"):
            assert body == {"library_id": "f", "type": "Movie"}
            self.voor = self.opties.read_bytes()
            self.opties.write_bytes(self.voor.replace(b"</LibraryOptions>", b"<SimilarItemProviderOrder/></LibraryOptions>"))
            return 200, {}, {}
        if self.herstel:
            self.opties.write_bytes(self.voor)
        return 200, {"restored": [{"library_id": "f"}], "pending": self.open_}, {}


@pytest.mark.parametrize(("herstel", "open_", "goed"), [(True, [], True), (False, [], False), (True, [{"library_id": "f"}], False)])
def test_verwijderen_voorbereiden_eist_een_byte_gelijke_similar_volgorde(tmp_path: Path, herstel: bool, open_: list, goed: bool) -> None:
    opties = tmp_path / "root/default/Films/options.xml"
    opties.parent.mkdir(parents=True)
    opties.write_bytes(b"<LibraryOptions></LibraryOptions>")
    nep = _Terug(opties, herstel, open_)
    verslag = proef.Verslag()
    proef.verwijderen_voorbereiden(verslag, nep, nep, tmp_path)
    assert verslag.geslaagd is goed
    assert nep.schakels == [("recommendations", True), ("recommendations", False)]
    assert (opties.read_bytes() == b"<LibraryOptions></LibraryOptions>") is herstel


def test_boom_zonder_encoderpad_negeert_alleen_het_encoderpad(tmp_path: Path) -> None:
    """S-G4-03: de image wijst JELLYFIN_FFMPEG naar de lanewrapper; upstream schrijft dat pad in encoding.xml (U3)."""
    def schrijf(wortel: Path, pad: str, extra: str = "") -> dict[str, str]:
        (wortel / "config").mkdir(parents=True)
        (wortel / "config" / "encoding.xml").write_text(
            f"<EncodingOptions>\n  <EncoderAppPathDisplay>{pad}</EncoderAppPathDisplay>\n  <QsvDevice>{extra}</QsvDevice>\n</EncodingOptions>")
        return proef.boom_zonder_encoderpad(wortel)

    stock = schrijf(tmp_path / "a", "/usr/lib/jellyfin-ffmpeg/ffmpeg")
    image = schrijf(tmp_path / "b", "/usr/lib/jelly-leon/lane/ffmpeg")
    ander = schrijf(tmp_path / "c", "/usr/lib/jellyfin-ffmpeg/ffmpeg", "/dev/dri/renderD128")
    assert stock["config/encoding.xml"] == image["config/encoding.xml"]
    assert stock["config/encoding.xml"] != ander["config/encoding.xml"]
