"""Hulpfuncties van de belastingtest JLT-66 (S-G1-40): spelermodel, HLS, OOM-teller, oordeel en samenvatting."""
import copy
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

from belastingtest import (  # noqa: E402
    GIB,
    Speler,
    hls_segmenten,
    hls_variant,
    mg_antwoorden,
    oom_uit,
    oordeel,
    oordeel_groepspauze,
    samenvatting,
    tel_batch,
    validatie,
)

GOED = {
    "modules_alle_aan": True, "oom_kills": 0, "oom_killed": False,
    "deel_a": {"reden": "mediaguard_bestand_onbekend", "batch_taken": 0, "tools_actief": 0},
    "deel_b": {"batch_gestart": True},
    "starts": [{"pauze_s": 0.03}, {"pauze_s": 0.0}, {"pauze_s": 0.0}, {"pauze_s": 0.0}],
    "streams": [{"soort": "direct", "haperingen": 0, "aanlevering_x": 40.0},
                {"soort": "transcode", "haperingen": 0, "aanlevering_x": 3.1, "encoder": "h264_qsv", "speed_min_na_start": 2.5},
                {"soort": "direct", "haperingen": 0, "aanlevering_x": 38.0},
                {"soort": "transcode", "haperingen": 0, "aanlevering_x": 2.9, "encoder": "h264_qsv", "speed_min_na_start": 2.4}],
    "batch_piek": {"rss_bytes": 200 * 1024 ** 2, "kernen": 1.4},
    "streamfase": {"batch_taken_bij_bezet": 0},
    "piek": {"cgroup_bytes": 2 * GIB, "server_rss_bytes": GIB, "kernen": 3.5},
    "groepspauze": {"decorator_actief": True, "deelnemers": 1, "staat_voor": "Playing", "staat_pauze": "Paused",
                    "staat_hervat": "Playing", "hervat_door": "transcode", "monsters_tijdens_pauze": 30, "batch_tijdens_pauze": 0,
                    "transcode_voor": [41], "transcode_na": [41]},
}


class Klok:
    def __init__(self) -> None:
        self.t = 0.0

    def __call__(self) -> float:
        return self.t


def met(**wijziging):
    run = copy.deepcopy(GOED)
    for pad, waarde in wijziging.items():
        doel = run
        *ouders, blad = pad.split("__")
        for o in ouders:
            doel = doel[o]
        doel[blad] = waarde
    return run


def test_een_goede_run_haalt_alles():
    assert oordeel(GOED) == []


def test_oom_en_niet_gemeten_oom_zijn_nooit_geslaagd():
    assert "oom" in oordeel(met(oom_kills=1))
    assert "oom" in oordeel(met(oom_killed=True))
    assert "oom_niet_gemeten" in oordeel(met(oom_onbekend=True))


def test_tegenproef_zonder_pauze_faalt_op_de_pauze_eis():
    run = met()
    run["starts"][0] = {"pauze_s": None, "fout": "niet_stil"}
    assert oordeel(run) == ["pauze_binnen_5s"]
    run["starts"][0] = {"pauze_s": 5.01}
    assert oordeel(run) == ["pauze_binnen_5s"]


def test_batch_terwijl_mediaguard_bezet_meldt_faalt():
    assert oordeel(met(deel_a__tools_actief=1)) == ["batch_op_bezette_node"]
    assert oordeel(met(deel_a__reden="vrij")) == ["batch_op_bezette_node"]
    assert oordeel(met(streamfase__batch_taken_bij_bezet=2)) == ["batch_op_bezette_node"]


def test_live_eisen_en_qsv():
    run = met()
    run["streams"][0]["haperingen"] = 1
    assert oordeel(run) == ["live_realtime_zonder_buffering"]
    run = met()
    run["streams"][1]["encoder"] = "libx264"
    assert oordeel(run) == ["qsv"]
    run = met()
    run["streams"][3]["speed_min_na_start"] = 0.9
    assert oordeel(run) == ["transcode_onder_realtime"]
    assert "live_realtime_zonder_buffering" in oordeel(met(streams=GOED["streams"][:3]))


def test_batchgrenzen_modules_en_onderbreking():
    assert oordeel(met(batch_piek__rss_bytes=GIB + 1)) == ["batch_boven_grens"]
    assert oordeel(met(batch_piek__kernen=2.3)) == ["batch_boven_grens"]
    assert oordeel(met(modules_alle_aan=False)) == ["niet_alle_modules_aan"]
    assert "run_onderbroken" in oordeel(met(fout="streams: RuntimeError"))


def test_speler_telt_buffering_en_aanlevering():
    klok = Klok()
    s = Speler(klok)
    s.lever(2.0, 0.5)  # begint te spelen op t=0
    klok.t = 1.0
    s.lever(1.0, 1.0)  # 3 s binnen op t=1: geen hapering
    klok.t = 4.0
    s.lever(1.0, 3.0)  # leeg sinds t=3, binnen op t=4: 1 s buffering
    assert (s.haperingen, round(s.stil_s, 3), s.geleverd) == (1, 1.0, 4.0)
    assert s.als_dict() == {"media_s": 4.0, "haperingen": 1, "buffering_s": 1.0, "aanlevering_x": 0.89}
    klok.t = 4.5
    assert round(s.positie(), 3) == 3.5 and round(s.vooruit(), 3) == 0.5


def test_hls_playlist():
    master = "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2000000\nmain.m3u8?a=1\n"
    assert hls_variant(master) == "main.m3u8?a=1"
    media = "#EXTM3U\n#EXT-X-TARGETDURATION:3\n#EXTINF:3.000000, nocache\nhls1/main/0.ts?x=1\n#EXTINF:1.5,\nhls1/main/1.ts\n#EXT-X-ENDLIST\n"
    assert hls_segmenten(media) == [(3.0, "hls1/main/0.ts?x=1"), (1.5, "hls1/main/1.ts")]


def test_oom_teller_uit_memory_events():
    assert oom_uit("low 0\nhigh 0\nmax 12\noom 3\noom_kill 2\noom_group_kill 0\n") == 2
    assert oom_uit("") == 0


def test_mediaguard_simulator_bezet_alleen_de_gpu_lane():
    vrij, bezet = mg_antwoorden(False)["app.status"], mg_antwoorden(True)["app.status"]
    assert [lane["running"] for lane in vrij["encoder"]["lanes"]] == [0, 0]
    assert [lane["running"] for lane in bezet["encoder"]["lanes"]] == [0, 1]
    assert mg_antwoorden(True)["auth.me"]["role"] == "viewer"


def test_samenvatting_neemt_pieken_en_telt_mislukt():
    a = {**GOED, "niet_gehaald": []}
    b = {**met(oom_kills=1, piek={"cgroup_bytes": 3 * GIB, "server_rss_bytes": GIB, "kernen": 3.9}), "niet_gehaald": ["oom"]}
    s = samenvatting([a, b])
    assert (s["runs"], s["geslaagd"], s["niet_gehaald"], s["oom_kills"]) == (2, 1, ["oom"], 1)
    assert (s["geheugen_piek_bytes"], s["cpu_kernen_piek"], s["aanlevering_x_min"]) == (3 * GIB, 3.9, 2.9)
    assert s["pauze_eerste_start_s"] == {"min": 0.03, "mediaan": 0.03, "max": 0.03}


def test_validatie_nooit_geslaagd_met_een_niet_uitgevoerd_deel():
    assert validatie(True, ["groepspauze"]) == "Sim-getest"
    assert validatie(False, ["groepspauze"]) == "Sim-mislukt"
    assert validatie(True, []) == "Sim-geslaagd"


def test_samenvatting_telt_oomkilled_zonder_teller():
    c = {**met(oom_killed=True), "niet_gehaald": ["oom"]}
    assert samenvatting([c])["runs_met_oom"] == 1


def test_groepspauze_zonder_deel_c_of_met_een_fout_is_nooit_geslaagd():
    run = met()
    del run["groepspauze"]
    assert oordeel(run) == ["groepspauze"]
    assert oordeel(met(groepspauze={"fout": "HTTPError: 403"})) == ["groepspauze"]
    assert oordeel_groepspauze(met(groepspauze__decorator_actief=False)["groepspauze"]) == ["groepspauze"]
    assert oordeel_groepspauze(met(groepspauze__staat_pauze="Playing")["groepspauze"]) == ["groepspauze"]
    assert oordeel_groepspauze(met(groepspauze__staat_hervat="Waiting")["groepspauze"]) == ["groepspauze"]
    assert oordeel_groepspauze(met(groepspauze__deelnemers=0)["groepspauze"]) == ["groepspauze"]
    assert oordeel_groepspauze(met(groepspauze__hervat_door="direct")["groepspauze"]) == ["groepspauze"]


def test_batch_in_de_groepspauze_of_een_nieuwe_transcode_faalt():
    assert oordeel(met(groepspauze__batch_tijdens_pauze=1)) == ["batch_tijdens_groepspauze"]
    assert oordeel(met(groepspauze__monsters_tijdens_pauze=0)) == ["batch_tijdens_groepspauze"]
    assert oordeel(met(groepspauze__transcode_na=[57])) == ["hervatten_andere_transcode"]
    assert oordeel(met(groepspauze__transcode_na=[41, 57])) == ["hervatten_andere_transcode"]
    assert oordeel(met(groepspauze__transcode_na=[])) == []  # zonder throttling mag de transcode al klaar zijn
    assert oordeel(met(groepspauze__transcode_voor=[], groepspauze__transcode_na=[])) == ["hervatten_andere_transcode"]


def test_tel_batch_telt_alleen_monsters_in_het_venster():
    regels = [{"t": t, "batch": {"tools_actief": a}} for t, a in ((1.0, 1), (2.0, 0), (3.0, 1), (4.0, 0), (9.0, 1))]
    assert tel_batch(regels, 2.0, 4.0) == (3, 1)
    assert tel_batch(regels, 5.0, 8.0) == (0, 0)
