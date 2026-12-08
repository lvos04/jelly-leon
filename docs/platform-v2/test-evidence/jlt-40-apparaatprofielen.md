# B03-060 — apparaatprofielen en afspeelfouten

Meetproef afgebroken.

Loadavg vóór de meetpoging (1, 5 en 15 min) [2.94, 5.92, 3.95]. Grens voor 1 min 4.0.
De browser meet beeld, voortgang, fout-events en met een AnalyserNode of de audio niet stil is.

Pioneer.One.S01E02.720p.x264-VODO.mp4: afspeelactie, PlaybackInfo of statische proef ontbreekt

Meetpoging 2026-12-08T12:50:30Z (UTC). Basisbestand `b03-016-baseline-definitief-forkbasis.json`.


## stock-standaard · chromium

Rol webclient op stock. Geldige runs 1.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 56, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 71, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 95, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7982756127103534, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.741807428211872, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.7139775703242064, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8527140208043305, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7281687752046366}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": null, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 74, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 94, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 1.7293770531633939, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7294158513606233, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8330652200522564, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8250478439342164, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.851290719566438}} |
| a5 | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 1 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 1 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 2 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 2 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 1 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 60, "dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 54, "hdr10-hevc-als.ts": 62, "sintel-30s-hevc8-flac.mkv": 339, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7694891728589193, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.8019610154746006, "hdr10-als-hlg-tag.mkv": 3.791294760370579, "hdr10-hevc-als.ts": 3.7390682125474455, "sintel-30s-hevc8-flac.mkv": 2.3730798663723256, "sintel-30s-mpeg2-ac3.ts": 0.10313204888731674, "sintel-30s-mpeg4-mp3.avi": 0.03541741914506187}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 57, "hdr10-hevc-als.ts": null, "sintel-30s-hevc8-flac.mkv": 356, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7089942972096863, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.6963259532582833, "hdr10-als-hlg-tag.mkv": 3.669201197276682, "hdr10-hevc-als.ts": 3.1249265017007968, "sintel-30s-hevc8-flac.mkv": 1.8650307861421713, "sintel-30s-mpeg2-ac3.ts": 0.16472322946911097, "sintel-30s-mpeg4-mp3.avi": 0.01804365022355096}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 1 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 61, "test-chromium-dv-p5": 40, "test-chromium-flac-51-mkv": 360, "test-chromium-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.7952084829842043, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.2409599460332923, "test-chromium-mpeg2-ts": 0.2934332809254516}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 61, "test-chromium-dv-p5": 39, "test-chromium-flac-51-mkv": 344, "test-chromium-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.8613410798215826, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 1.9370120209036263, "test-chromium-mpeg2-ts": 0.3908550735848923}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

A5 eerste start: 16/25 gekozen, 16/25 effectief, historisch 16/25 gekozen.

## stock-standaard · firefox

Rol webclient op stock. Geldige runs 1.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 55, "Test_Jellyfin_1080p_DV_P8.1.mp4": 59, "Test_Jellyfin_1080p_DV_P8.4.mp4": 60, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7734870888860654, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.6788942704907432, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.6578676725101564, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.660733783081641}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 56, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7963037202496026, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.823892196810254, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.6764883825584374, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.8029206078121853}} |
| a5 | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 1 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 1 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 2 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 2 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 1 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 58, "hdr10-hevc-als.ts": 57, "sintel-30s-h264-10bit.mkv": 282, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.826112571825197, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7963461281061175, "hdr10-als-hlg-tag.mkv": 3.830591427155529, "hdr10-hevc-als.ts": 3.703569845989624, "sintel-30s-h264-10bit.mkv": 3.8954916362554233, "sintel-30s-mpeg2-ac3.ts": 0.3458742195958665, "sintel-30s-mpeg4-mp3.avi": 0.01074579609172755}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 58, "hdr10-hevc-als.ts": 58, "sintel-30s-h264-10bit.mkv": 274, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.811060357025073, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7805096270333354, "hdr10-als-hlg-tag.mkv": 3.843470462923534, "hdr10-hevc-als.ts": 3.8454706525882187, "sintel-30s-h264-10bit.mkv": 3.6596581778370783, "sintel-30s-mpeg2-ac3.ts": 0.11881114122221269, "sintel-30s-mpeg4-mp3.avi": 0.010801985633718184}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 1} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 1 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 1 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.6857407461455836, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.33993158635912024}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 59, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.7565924158274884, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.29865913261930654}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

A5 eerste start: 17/25 gekozen, 17/25 effectief, historisch 17/25 gekozen.

## stock-standaard · webkit

Rol webclient op stock. Geldige runs 1.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 43}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
| a5 | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 1 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 1 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 2 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 2 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 58, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.732271594238115, "sintel-30s-h264-10bit.mkv": 3.886081291714122, "sintel-30s-mpeg2-ac3.ts": 1.0942528944918946, "sintel-30s-mpeg4-mp3.avi": 0.04157468686239768}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 48, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.656564129880391, "sintel-30s-h264-10bit.mkv": 3.8563489857781277, "sintel-30s-mpeg2-ac3.ts": 0.1581919840270142, "sintel-30s-mpeg4-mp3.avi": 0.016657202638307764}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": []} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

A5 eerste start: 21/25 gekozen, 20/25 effectief, historisch 21/25 gekozen.

## stock-standaard · webos

Rol tv-UA in Chromium op stock. Geldige runs 1.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10202} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.8397396742141168, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8212111409166223}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10205} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 39, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.6552031659124853, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.793792874599213}} |
| a5 | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 1 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 1 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| extra | 2 | K1 onterechte Direct Play | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "gevallen": []} |
| extra | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| extra | 2 | K3 effectieve Direct Play-ratio | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"} |
| extra | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 2, "n": 2, "wilson95": {"punt": 1.0, "onder": 0.34238, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| extra | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| extra | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| extra | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| extra | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| extra | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 1 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10132, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 645} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 58, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.807086228900723, "sintel-30s-hevc8-flac.mkv": 3.6540772063751135, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10126, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 540} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"dv-p8.1-als.mkv": 56, "sintel-30s-hevc8-flac.mkv": 31}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.775615559579844, "sintel-30s-hevc8-flac.mkv": 3.3497022442114686}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10119} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10165} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10196} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10143} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |


## stock-standaard · tizen

Rol tv-UA in Chromium op stock. Geldige runs 0.

Meetproef afgebroken

## jelly-leon · chromium

Rol webclient op fork. Geldige runs 0.

Meetproef afgebroken

## jelly-leon · firefox

Rol webclient op fork. Geldige runs 0.

Meetproef afgebroken

## jelly-leon · webkit

Rol webclient op fork. Geldige runs 0.

Meetproef afgebroken

## jelly-leon · webos

Rol tv-UA in Chromium op fork. Geldige runs 0.

Meetproef afgebroken

## jelly-leon · tizen

Rol tv-UA in Chromium op fork. Geldige runs 0.

Meetproef afgebroken

## stock-best · chromium

Rol webclient op stock. Geldige runs 0.

Meetproef afgebroken

## stock-best · firefox

Rol webclient op stock. Geldige runs 0.

Meetproef afgebroken

## stock-best · webkit

Rol webclient op stock. Geldige runs 0.

Meetproef afgebroken

## stock-best · webos

Rol tv-UA in Chromium op stock. Geldige runs 0.

Meetproef afgebroken

## stock-best · tizen

Rol tv-UA in Chromium op stock. Geldige runs 0.

Meetproef afgebroken

## Overgenomen clientproeven

- Telefoon. Android-telefoon: afspelen aangetoond in het clientharnas. Bron `jelly-leon-clients/docs/platform-v2/test-evidence/p4-0-jc3-android-emulator.json`.
- Tablet. Tablet: binnen 4 GiB drie OOM-kills; bij 5 GiB één van drie herhalingen positief. Vervolg S-P40-70. Bron `jelly-leon-clients/docs/platform-v2/EVIDENCE.json#B03-016`.
- Tv. Android TV: afspelen aangetoond in het clientharnas. Bron `jelly-leon-clients/docs/platform-v2/test-evidence/p4-0-jc3-android-emulator.json`.
- Desktop. Desktop 2.0.0: hero.mp4 afgespeeld en hervat in S-P40-90. Bron `docs/platform-v2/test-evidence/b03-016-desktop-spike.json`.
