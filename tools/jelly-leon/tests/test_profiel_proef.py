"""B03-034: de E2E-vergelijking van verborgen en onbestaand mag alleen de trace_id negeren."""

import json
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import profiel_proef as proef  # noqa: E402


def test_zonder_trace_negeert_alleen_de_trace_id():
    fout = {"code": "not_found", "message": "Niet gevonden.", "details": {}}
    a = json.dumps({**fout, "trace_id": "een"}).encode()
    b = json.dumps({**fout, "trace_id": "twee"}).encode()
    assert proef.zonder_trace(a) == proef.zonder_trace(b) == fout
    c = json.dumps({**fout, "details": {"reason": "kid_profile"}, "trace_id": "drie"}).encode()
    assert proef.zonder_trace(a) != proef.zonder_trace(c)


def test_zonder_trace_weigert_een_antwoord_zonder_trace_id():
    with pytest.raises(ValueError, match="zonder trace_id"):
        proef.zonder_trace(b'{"code": "not_found"}')
