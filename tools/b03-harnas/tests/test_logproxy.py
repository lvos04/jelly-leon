"""Loggende proxy van de clientmatrix (S-G3-09, B03-010): lezen, indelen en doorgeven zonder geheimen."""

from __future__ import annotations

import http.server
import json
import threading
import urllib.request

from b03h import logproxy as lp

TOKEN = "a" * 32


def _kop(regel: str, *koppen: str, body: bytes = b"") -> bytes:
    extra = [f"Content-Length: {len(body)}"] if body else []
    return ("\r\n".join([regel, "Host: x", *koppen, *extra]) + "\r\n\r\n").encode() + body


def test_klasse_herkent_doelroutes_hoofdletterongevoelig() -> None:
    assert lp.klasse("/Videos/abc/stream") == "video_stream"
    assert lp.klasse("/videos/abc/stream.mkv") == "video_stream"
    assert lp.klasse("/Audio/abc/stream.mp3") == "audio_stream"
    assert lp.klasse("/Videos/abc/def/Subtitles/2/Stream.srt") == "ondertitel_stream"
    assert lp.klasse("/Videos/abc/def/Subtitles/2/0/Stream.vtt") == "ondertitel_stream"
    assert lp.klasse("/Items/abc/Images/Primary") == "afbeelding"
    assert lp.klasse("/Videos/abc/master.m3u8") == "hls"
    assert lp.klasse("/Videos/abc/hls/p/1.ts") == "hls_segment_legacy"
    assert lp.klasse("/Videos/abc/def/Subtitles/2/subtitles.m3u8") == "overig"  # heeft [Authorize]
    assert lp.klasse("/Users/Me") == "overig"


def test_aanmelding_per_vorm_zonder_tokenwaarde_in_het_logboek() -> None:
    gevallen = {
        f'Authorization: MediaBrowser Client="c", Token="{TOKEN}"': "kop",
        'Authorization: MediaBrowser Client="c", Device="d"': "geen",  # clientkop zonder token
        f"X-Emby-Token: {TOKEN}": "kop_legacy",  # 12.4: 401 op beschermde routes (UG-GEM-1)
        f"X-MediaBrowser-Token: {TOKEN}": "kop_legacy",
        f'X-Emby-Authorization: MediaBrowser Token="{TOKEN}"': "kop_legacy",
    }
    for kop, verwacht in gevallen.items():
        regel = lp.ontleed_kop(_kop("GET /Videos/x/stream HTTP/1.1", kop)[:-4])
        assert regel is not None and lp.aanmelding(regel) == verwacht, kop
        assert TOKEN not in json.dumps(regel)
    for query, verwacht in ((f"ApiKey={TOKEN}", "apikey_url"), (f"apikey={TOKEN}", "apikey_url"), (f"APIKEY={TOKEN}", "apikey_url"),
                            (f"api_key={TOKEN}", "api_key_url_legacy"), (f"API_KEY={TOKEN}", "api_key_url_legacy"),
                            ("static=true", "geen")):
        regel = lp.ontleed_kop(_kop(f"GET /Videos/x/stream?{query} HTTP/1.1")[:-4])
        assert regel is not None and lp.aanmelding(regel) == verwacht, query
        assert TOKEN not in json.dumps(regel)


def test_oude_koppen_tellen_niet_als_geldige_aanmelding_op_een_doelroute() -> None:
    regels = [lp.ontleed_kop(_kop("GET /Videos/x/stream HTTP/1.1", k)[:-4]) for k in (
        f"X-Emby-Token: {TOKEN}", f"X-MediaBrowser-Token: {TOKEN}", f'X-Emby-Authorization: MediaBrowser Token="{TOKEN}"',
        f'Authorization: MediaBrowser Client="c", Token="{TOKEN}"')]
    s = lp.samenvatting([r for r in regels if r])
    assert s["per_klasse"]["video_stream"] == {"kop": 1, "kop_legacy": 3}
    assert s["doelroutes_zonder_geldige_aanmelding"] == ["GET video_stream"]
    # Zoals 12.4: alleen het schema MediaBrowser (hoofdletterongevoelig) en de sleutel `Token` (hoofdlettergevoelig) tellen.
    for kop, verwacht in ((f'Authorization: Emby Token="{TOKEN}"', "kop_legacy"), (f'Authorization: MediaBrowser token="{TOKEN}"', "geen"),
                          (f"Authorization: Bearer x, Token={TOKEN}", "geen"), (f'Authorization: mediabrowser Token="{TOKEN}"', "kop"),
                          ('Authorization: MediaBrowser Client="a, Token=b", Device="d"', "geen"),
                          (f'Authorization: MediaBrowser Client="c",Token={TOKEN}', "kop")):
        regel = lp.ontleed_kop(_kop("GET /Videos/x/stream HTTP/1.1", kop)[:-4])
        assert regel is not None and lp.aanmelding(regel) == verwacht, kop
    # De moderne kop gaat voor een oude kop in hetzelfde verzoek.
    beide = lp.ontleed_kop(_kop("GET /Audio/x/stream HTTP/1.1", f"X-Emby-Token: {TOKEN}", f'Authorization: MediaBrowser Token="{TOKEN}"')[:-4])
    assert beide is not None and lp.aanmelding(beide) == "kop"


def test_lezer_volgt_keepalive_met_body_en_stopt_bij_upgrade() -> None:
    lezer = lp.Lezer()
    stroom = (_kop("POST /Sessions/Playing HTTP/1.1", body=b'{"GET /Videos/x/stream HTTP/1.1":1}')
              + _kop("GET /Audio/y/stream?static=true HTTP/1.1")
              + _kop("GET /socket HTTP/1.1", "Connection: Upgrade", "Upgrade: websocket")
              + _kop("GET /Videos/z/stream HTTP/1.1"))
    for i in range(0, len(stroom), 7):  # in kleine stukjes, zoals over het netwerk
        lezer.voed(stroom[i:i + 7])
    assert [(v["methode"], v["klasse"]) for v in lezer.verzoeken] == [("POST", "overig"), ("GET", "audio_stream"), ("GET", "overig")]
    assert lezer.ondoorzichtig


def test_lezer_wordt_ondoorzichtig_bij_geen_http() -> None:
    lezer = lp.Lezer()
    lezer.voed(b"\x16\x03\x01 geen http\r\n\r\n")
    assert lezer.ondoorzichtig and not lezer.verzoeken


def test_samenvatting_noemt_doelroutes_zonder_geldige_aanmelding() -> None:
    regels = [lp.ontleed_kop(_kop(r)[:-4]) for r in (
        "GET /Videos/x/stream?api_key=t HTTP/1.1", "GET /Videos/x/stream?ApiKey=t HTTP/1.1",
        "HEAD /Audio/x/stream HTTP/1.1", "GET /Items/x/Images/Primary HTTP/1.1")]
    s = lp.samenvatting([r for r in regels if r])
    assert s["doelroutes_gezien"] == 3
    assert s["doelroutes_zonder_geldige_aanmelding"] == ["GET video_stream", "HEAD audio_stream"]
    assert s["per_klasse"]["afbeelding"] == {"geen": 1}


def test_proxy_geeft_bytes_ongewijzigd_door_en_logt_het_verzoek() -> None:
    inhoud = bytes(range(256)) * 300

    class Handler(http.server.BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def do_GET(self) -> None:  # noqa: N802
            self.send_response(206)
            self.send_header("Content-Length", str(len(inhoud)))
            self.end_headers()
            self.wfile.write(inhoud)

        def log_message(self, *_: object) -> None:
            pass

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    try:
        with lp.LogProxy(server.server_address[1]) as proxy:
            verzoek = urllib.request.Request(proxy.url + f"/Videos/abc/stream?static=true&ApiKey={TOKEN}")
            with urllib.request.urlopen(verzoek, timeout=10) as antwoord:  # noqa: S310 - lokale testserver
                assert antwoord.status == 206 and antwoord.read() == inhoud
            s = proxy.samenvatting()
    finally:
        server.shutdown()
    assert s["per_klasse"] == {"video_stream": {"apikey_url": 1}}
    assert s["doelroutes_zonder_geldige_aanmelding"] == []
    assert TOKEN not in json.dumps(s)
