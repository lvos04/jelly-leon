"""V-068 (S-G1-70): de levenscyclusproef keurt een image af die `healthy` meldt voordat de server antwoordt."""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "e2e"))

import image_lifecycle  # noqa: E402


def _lifecycle(monkeypatch, health_exit: int, docker_status: str, server_up: list[bool]):
    lc = image_lifecycle.Lifecycle.__new__(image_lifecycle.Lifecycle)
    lc.steps, lc.name = [], "proef"
    antwoorden = iter(server_up)
    monkeypatch.setattr(lc, "server_health_ok", lambda: next(antwoorden))

    def nep_docker(*args, check=True, timeout=120):
        uit = docker_status if args[0] == "inspect" else ""
        code = health_exit if args[0] == "exec" else 0
        return subprocess.CompletedProcess(["docker", *args], code, uit, "")

    monkeypatch.setattr(image_lifecycle, "docker", nep_docker)
    return lc


def test_red_healthcheck_while_server_is_silent_passes(monkeypatch):
    lc = _lifecycle(monkeypatch, 1, "starting", [False])
    assert lc.check_not_healthy_before_server() is True


@pytest.mark.parametrize(("health_exit", "docker_status"), [(0, "starting"), (1, "healthy")])
def test_healthy_before_the_server_answers_fails(monkeypatch, health_exit, docker_status):
    lc = _lifecycle(monkeypatch, health_exit, docker_status, [False, False])
    assert lc.check_not_healthy_before_server() is False
    assert "nog niet antwoordt" in lc.steps[-1]["detail"]


def test_server_already_up_is_not_counted_as_proof(monkeypatch):
    lc = _lifecycle(monkeypatch, 0, "healthy", [True])
    assert lc.check_not_healthy_before_server() is False
    assert "niet beslissend" in lc.steps[-1]["detail"]
