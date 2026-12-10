"""Rekenkern van de JLT-21-meting (b03h/jlt21.py): uitlijning, vensters, Spearman, batches en de antwoordregel van de plugin."""

from __future__ import annotations

import re

import pytest

from b03h import jlt21
from b03h.corpus.basis import Cue


def test_spearman_known_values_and_ties():
    assert jlt21.spearman([1, 2, 3, 4], [10, 20, 30, 40]) == pytest.approx(1.0)
    assert jlt21.spearman([1, 2, 3, 4], [4, 3, 2, 1]) == pytest.approx(-1.0)
    # Met gelijke waarden: gemiddelde rangen (scipy.stats.spearmanr geeft 0,9486832981).
    assert jlt21.spearman([1, 2, 2, 3], [1, 2, 3, 4]) == pytest.approx(0.9486832981)
    assert jlt21.rangen([5, 1, 5]) == [2.5, 1.0, 2.5]
    with pytest.raises(ValueError):
        jlt21.spearman([1], [1])


def test_alignment_follows_the_baseline_protocol():
    bron = [Cue(1.0, 2.0, "<i>Hello</i>"), Cue(3.0, 4.0, "World"), Cue(5.0, 6.0, "Gone"), Cue(7.0, 8.0, "")]
    ref = [Cue(1.0, 2.0, "Hallo"), Cue(3.2, 4.0, "Wereld"), Cue(5.4, 6.0, "Weg"), Cue(7.0, 8.0, "Leeg")]
    assert [(i, r.tekst) for i, r in jlt21.paren(bron, ref)] == [(0, "Hallo"), (1, "Wereld")]
    assert jlt21.plain("<i>Een</i>\\N{\\an8}twee\n drie") == "Een twee drie"
    assert jlt21.vensters(list("abcde"), 2) == ["a b", "c d", "e"]


def test_batches_follow_the_plugin_limits():
    segmenten = [{"id": str(i), "text": "x"} for i in range(1030)]
    assert [len(b) for b in jlt21.batches(segmenten)] == [512, 512, 6]
    groot = [{"id": "a", "text": "y" * 100_000}, {"id": "b", "text": "y" * 100_000}]
    assert [len(b) for b in jlt21.batches(groot)] == [1, 1]
    with pytest.raises(ValueError):
        jlt21.batches([{"id": "c", "text": "z" * 200_000}])


def test_answer_rule_of_the_plugin():
    assert jlt21.antwoordfouten(["Hello there, how are you?"], ["Hallo, hoe gaat het met je?"]) == []
    assert jlt21.antwoordfouten(["Hi"], [""]) == [0]
    assert jlt21.antwoordfouten(["This sentence is long enough."], ["Kort."]) == [0, -1]


def test_wrong_language_keeps_the_window_timecodes():
    venster = [Cue(1.0, 2.0, "a"), Cue(3.0, 4.0, "b"), Cue(5.0, 6.0, "c")]
    uit = jlt21.op_tijdcodes(["Hallo", "Bonjour"], venster)
    assert [(c.start, c.eind, c.tekst) for c in uit] == [(1.0, 2.0, "Hallo"), (3.0, 4.0, "Bonjour"), (5.0, 6.0, "Hallo")]
    with pytest.raises(ValueError):
        jlt21.op_tijdcodes([], venster)


def test_names_count_whole_words_only():
    bron = [Cue(0, 1, "Thom, wait!"), Cue(1, 2, "Thomas left."), Cue(2, 3, "<i>Celia</i>")]
    uit = [Cue(0, 1, "Thom, wacht!"), Cue(1, 2, "Thomas ging."), Cue(2, 3, "Selia")]
    n = jlt21.namen(bron, uit)
    assert n["Thom"] == {"bron_cues": 1, "behouden": 1}
    assert n["Celia"] == {"bron_cues": 1, "behouden": 0}
    assert n["Sintel"] == {"bron_cues": 0, "behouden": 0}


def test_console_stub_matches_the_plugin_origin():
    """De meetconsole definieert SubtitlesModule.Herkomst zelf; die moet gelijk zijn aan die van de plugin."""
    patroon = re.compile(r'public const string Herkomst = "([^"]+)";')
    plugin = (jlt21.SUBS / "SubtitlesModule.Vertaling.cs").read_text(encoding="utf-8")
    console = (jlt21.REPO / "tools/b03-harnas/vertaalmeting/Program.cs").read_text(encoding="utf-8")
    assert patroon.findall(plugin) == patroon.findall(console) == ["machinevertaling"]
    assert all(p.is_file() for p in jlt21.BEVROREN)
