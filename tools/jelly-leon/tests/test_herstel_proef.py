"""JLT-16/17: de corpuscontrole van de herstelproef (sha256sum -c)."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "e2e"))

import herstel_proef as proef  # noqa: E402


def test_corpus_faalt_na_een_gewijzigd_bestand(tmp_path):
    media = tmp_path / "media"
    (media / "films").mkdir(parents=True)
    (media / "films" / "a.mkv").write_bytes(b"a")
    manifest = tmp_path / "corpus.sha256"
    assert proef.corpus(media, manifest, True) == "1 bestanden"
    assert proef.corpus(media, manifest, False).endswith("OK")
    (media / "films" / "a.mkv").write_bytes(b"b")
    with pytest.raises(ValueError, match="sha256sum -c"):
        proef.corpus(media, manifest, False)
