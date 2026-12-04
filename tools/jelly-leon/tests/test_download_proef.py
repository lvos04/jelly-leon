"""B03-011: de E2E-vergelijking van verborgen en onbestaand mag alleen de traceId negeren."""

import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import download_proef as proef  # noqa: E402


def test_zonder_trace_negeert_alleen_de_trace_id():
    a = json.dumps({"status": 404, "traceId": "een"}).encode()
    b = json.dumps({"status": 404, "traceId": "twee"}).encode()
    c = json.dumps({"status": 403, "traceId": "drie"}).encode()
    assert proef.zonder_trace(a) == proef.zonder_trace(b)
    assert proef.zonder_trace(a) != proef.zonder_trace(c)


def test_zonder_trace_laat_een_leeg_antwoord_leeg():
    assert proef.zonder_trace(b"") == b""
