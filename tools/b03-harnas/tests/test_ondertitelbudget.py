from __future__ import annotations

from b03h import ondertitelbudget as ob

ITEMS = {"a": {"pad": "/media/films/a/a.mp4", "bytes": 1000, "duur_s": 1800.0},
         "b": {"pad": "/media/films/b/b.mp4", "bytes": 2000, "duur_s": 1800.0}}


def _proc(pad: str, rchar: int, cpu: float = 3.0, hwm: int = 100_000, arg: tuple[str, ...] = (), dri: bool = False) -> dict:
    return {"soort": "tool", "arg": ["/usr/lib/jellyfin-ffmpeg/ffmpeg", *arg, "-i", pad], "eerst": 10.0, "laatst": 20.0,
            "cpu_s": cpu, "kind_cpu_s": 0.0, "hwm_kib": hwm, "rchar": rchar, "read_bytes": 0, "dri": dri, "standen": ["R"]}


def _run(systeem: str, cpu_s: float, duur: float = 600.0, **meting: object) -> dict:
    m = {"cpu_s": cpu_s, "last": {"cpu": {"duur_s": duur}}, "negatief_f": {"ok": True}, "pauze_p": {"ok": True}, "volledig": True,
         "bemonstering": {"processen": {"1:1": _proc(ITEMS["a"]["pad"], 1500), "2:1": _proc(ITEMS["b"]["pad"], 3000)},
                          "max_items_tegelijk": 1, "cgroup_memory_peak": 1}}
    m.update(meting)
    return {"run": 1, "systeem": systeem, "geldig": True, "meting": m}


def test_binnen_alle_grenzen() -> None:
    runs = [_run("stock", 30.0), _run("stock", 30.0), _run("stock", 30.0), *[_run("jelly-leon", 90.0)] * 3]
    uit = ob.beoordeel(runs, ITEMS)
    rij = uit["per_run"][0]
    assert uit["speelduur_uren"] == 1.0
    assert rij["cpu_min_per_uur_bruto"] == 1.5 and rij["cpu_min_per_uur_netto"] == 1.0
    assert rij["items"]["a"]["leesfactor"] == 1.5
    assert uit["alle_eisen"] is True


def test_elke_grens_bijt() -> None:
    stock = [_run("stock", 30.0)] * 3
    gpu = {"processen": {"1:1": _proc(ITEMS["a"]["pad"], 1500, arg=("-hwaccel", "qsv")), "2:1": _proc(ITEMS["b"]["pad"], 3000)},
           "max_items_tegelijk": 1}
    gevallen = {
        "cpu_bruto_max_2_min_per_uur": _run("jelly-leon", 130.0),
        "geen_gpu": _run("jelly-leon", 90.0, bemonstering=gpu),
        "gelezen_max_2_1x": _run("jelly-leon", 90.0, bemonstering={"processen": {"1:1": _proc(ITEMS["a"]["pad"], 2200),
                                                                                 "2:1": _proc(ITEMS["b"]["pad"], 10)},
                                                                   "max_items_tegelijk": 1}),
        "max_1_zware_taak": _run("jelly-leon", 90.0, bemonstering={**gpu, "processen": _run("x", 0)["meting"]["bemonstering"]["processen"],
                                                                   "max_items_tegelijk": 2}),
        "negatief_f_geen_start_tijdens_sessie_en_hervat": _run("jelly-leon", 90.0, negatief_f={"ok": False}),
        "rss_max_1_gib_per_taak": _run("jelly-leon", 90.0, bemonstering={"processen": {
            "1:1": _proc(ITEMS["a"]["pad"], 1500, hwm=1_100_000), "2:1": _proc(ITEMS["b"]["pad"], 3000)}, "max_items_tegelijk": 1}),
    }
    basis = _run("x", 0)["meting"]["bemonstering"]["processen"]
    # De werker leest de bestanden zelf ook (niet per item toe te wijzen): bibliotheekbreed (1500+3000+2000)/3000 > 2,1.
    werker = {**_proc("", 2000), "soort": "werker", "arg": ["python3", "-m", "jl_werker", "dienst"]}
    # ffsubsync heeft geen mediapad in de argumenten en telt toch mee voor het geheugen per taak.
    sync = {**_proc("", 10, hwm=1_100_000), "arg": ["python3", "/opt/jelly-leon/python/bin/ffsubsync"]}
    extra = {"gelezen_max_2_1x": werker, "rss_max_1_gib_per_taak": sync}
    for eis, proc in extra.items():
        run = _run("jelly-leon", 90.0, bemonstering={"processen": {**basis, "9:1": proc}, "max_items_tegelijk": 1})
        assert ob.beoordeel([*stock, run, *[_run("jelly-leon", 90.0)] * 2], ITEMS)["per_run"][0]["eisen"][eis] is False, eis
    for eis, run in gevallen.items():
        uit = ob.beoordeel([*stock, run, *[_run("jelly-leon", 90.0)] * 2], ITEMS)
        assert uit["per_run"][0]["eisen"][eis] is False, eis
        assert uit["alle_eisen"] is False
    assert ob.beoordeel([*stock, *[_run("jelly-leon", 90.0)] * 2], ITEMS)["alle_eisen"] is False  # minder dan 3 geldige runs
