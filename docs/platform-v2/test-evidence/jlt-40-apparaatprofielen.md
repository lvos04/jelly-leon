# B03-060 — apparaatprofielen en afspeelfouten

Afwijking in de matrix, herhaalbaarheid of negatieve controle.

Loadavg vóór de meetpoging (1, 5 en 15 min) [1.77, 1.99, 1.94]. Grens voor 1 min 4.0.
De browser meet beeld, voortgang, fout-events en met een AnalyserNode of de audio niet stil is.

Geen eerste Direct Play met een actief liegend codecprofiel is door het orakel afgekeurd.

Meetpoging 2026-12-08T23:53:39Z (UTC). Basisbestand `b03-016-baseline-definitief-forkbasis.json`.


## stock-standaard · chromium

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 55, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 75, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 92, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 59}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.775776629404016, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.695888349091539, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8673012833968055, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8650551709106344, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.825999970720618}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 86, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.80181725045586, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7326813464416895, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 2.6866413856076874, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8556809906085743, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.804072138324565}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 59, "sintel-30s-hevc8-flac.mkv": 345, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.8071096708167698, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7136772716741886, "hdr10-als-hlg-tag.mkv": 3.7072813210557665, "hdr10-hevc-als.ts": 3.841882848158135, "sintel-30s-hevc8-flac.mkv": 2.1439548675121527, "sintel-30s-mpeg2-ac3.ts": 0.5266410093568519, "sintel-30s-mpeg4-mp3.avi": 0.017575586169019237}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": 0, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.830652045846125, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.802833217024185, "hdr10-als-hlg-tag.mkv": 3.8365201861775207, "hdr10-hevc-als.ts": 3.793781440833662, "sintel-30s-hevc8-flac.mkv": 2.0364890323863425, "sintel-30s-mpeg2-ac3.ts": 0.21255969537494945, "sintel-30s-mpeg4-mp3.avi": 0.009928410749911845}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 60, "test-chromium-dv-p5": 41, "test-chromium-flac-51-mkv": 346, "test-chromium-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.722697160292104, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.2126994732560683, "test-chromium-mpeg2-ts": 0.23011631734457677}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 62, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 352, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.7213247292791443, "test-chromium-dv-p5": 3.454267137615229, "test-chromium-flac-51-mkv": 2.4735318660775363, "test-chromium-mpeg2-ts": 0.2453993246523022}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 43, "Test_Jellyfin_1080p_DV_P8.1.mp4": 59, "Test_Jellyfin_1080p_DV_P8.4.mp4": 52, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 74, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 88, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7346394222614165, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.771774202527887, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8509536265924944, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8356872987978026, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7193418334070567}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 52, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 75, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.744704150561575, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7637516658119807, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8034833548096483, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 2.8352688088467626, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7715537131443058}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 61, "sintel-30s-hevc8-flac.mkv": 354, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.75204975995627, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.8146507069872353, "hdr10-als-hlg-tag.mkv": 3.8031369617667155, "hdr10-hevc-als.ts": 3.6908823650338762, "sintel-30s-hevc8-flac.mkv": 2.248178364750439, "sintel-30s-mpeg2-ac3.ts": 0.39358393687598275, "sintel-30s-mpeg4-mp3.avi": 0.021125955672917383}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 56, "sintel-30s-hevc8-flac.mkv": 348, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.872753230121031, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.8042665942633667, "hdr10-als-hlg-tag.mkv": 3.7261952126175784, "hdr10-hevc-als.ts": 3.8621664783485947, "sintel-30s-hevc8-flac.mkv": 2.3970826991908942, "sintel-30s-mpeg2-ac3.ts": 2.4648507529521346, "sintel-30s-mpeg4-mp3.avi": 0.007573987300811809}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 63, "test-chromium-dv-p5": 41, "test-chromium-flac-51-mkv": 345, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.80176952681259, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.376222428311286, "test-chromium-mpeg2-ts": 0.38706061326496793}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 60, "test-chromium-dv-p5": 40, "test-chromium-flac-51-mkv": 354, "test-chromium-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.812272279684794, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.0898847937131935, "test-chromium-mpeg2-ts": 0.36111194612842357}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 57, "Test_Jellyfin_1080p_DV_P8.4.mp4": 55, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 66, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 93, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 58}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.744839787118029, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7101766373447167, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8142332852734517, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.846157276805584, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7716550205389368}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 52, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 75, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 82, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 2.1250253916476507, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7448655303179628, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.795856023401657, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8753902191976133, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8545433025642972, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.815119891945021}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": 53, "hdr10-als-hlg-tag.mkv": 56, "hdr10-hevc-als.ts": 53, "sintel-30s-hevc8-flac.mkv": 343, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.846470054933845, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7411518289504726, "hdr10-als-hlg-tag.mkv": 3.75734539578961, "hdr10-hevc-als.ts": 3.7454803361546, "sintel-30s-hevc8-flac.mkv": 2.405300782743242, "sintel-30s-mpeg2-ac3.ts": 0.5032292909587874, "sintel-30s-mpeg4-mp3.avi": 0.016715600996012606}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 58, "hdr10-hevc-als.ts": 57, "sintel-30s-hevc8-flac.mkv": 316, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.730944858740367, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7077012455223763, "hdr10-als-hlg-tag.mkv": 3.8069252167956282, "hdr10-hevc-als.ts": 3.770113810411277, "sintel-30s-hevc8-flac.mkv": 2.4312490220051868, "sintel-30s-mpeg2-ac3.ts": 0.1668162261148562, "sintel-30s-mpeg4-mp3.avi": 0.015014312851868442}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 60, "test-chromium-dv-p5": 41, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.808339051294169, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.2549232510747697, "test-chromium-mpeg2-ts": 0.22902836385909472}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 62, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 353, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.809853144586571, "test-chromium-dv-p5": 2.2209938738874317, "test-chromium-flac-51-mkv": 2.425899286407689, "test-chromium-mpeg2-ts": 0.30036362005550354}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 32 verschillen.
A5 eerste start: 16/25 gekozen, 16/25 effectief, historisch 16/25 gekozen.

## stock-standaard · firefox

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 55, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 57}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.695134572109306, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7841900956634786, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7979773396780683, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.769732723604312}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 57, "Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 57}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.669122427698647, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.701509978816379, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7498724808665913, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.750558074283275}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 62, "sintel-30s-h264-10bit.mkv": 277, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.67315968559256, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.731958193245801, "hdr10-als-hlg-tag.mkv": 3.7533608134038707, "hdr10-hevc-als.ts": 3.809030876593574, "sintel-30s-h264-10bit.mkv": 3.713457585140057, "sintel-30s-mpeg2-ac3.ts": 0.2820377640600955, "sintel-30s-mpeg4-mp3.avi": 0.014106387289096887}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 59, "hdr10-hevc-als.ts": 58, "sintel-30s-h264-10bit.mkv": 281, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.665860504649889, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.662535801115229, "hdr10-als-hlg-tag.mkv": 3.7730304586188974, "hdr10-hevc-als.ts": 3.7827536374419664, "sintel-30s-h264-10bit.mkv": 3.5657926578443053, "sintel-30s-mpeg2-ac3.ts": 0.3396251525199989, "sintel-30s-mpeg4-mp3.avi": 0.00846581833947625}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 59, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.8060297615766188, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.1883183409014309}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 61, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.7205280698416563, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.27493446981417846}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 58, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.78080762494621, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7673932211726955, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7342661026852175, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.713337144131694}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 58, "Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 59, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 62}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7622168168408123, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7400168938452514, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.6870297101911786, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.757142872991778}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": 60, "hdr10-als-hlg-tag.mkv": 64, "hdr10-hevc-als.ts": 63, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7429333879968745, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.6927667816656906, "hdr10-als-hlg-tag.mkv": 3.6942398421472893, "hdr10-hevc-als.ts": 3.736606826650112, "sintel-30s-h264-10bit.mkv": 3.895543463612634, "sintel-30s-mpeg2-ac3.ts": 0.6895946949911255, "sintel-30s-mpeg4-mp3.avi": 0.00806191651402571}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 61, "dv-p8.1-rpu-gestript-hdr10.mkv": 62, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 63, "sintel-30s-h264-10bit.mkv": null, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.67802422141424, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.812856616094432, "hdr10-als-hlg-tag.mkv": 3.860426964266332, "hdr10-hevc-als.ts": 3.755534094868065, "sintel-30s-h264-10bit.mkv": 3.861528072003436, "sintel-30s-mpeg2-ac3.ts": 0.2035406811667688, "sintel-30s-mpeg4-mp3.avi": 0.010115781206083727}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.824463213274519, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.2645004629990515}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 62, "test-firefox-dv-p5": 42, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.7743198457863874, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.3811125258565414}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 55, "Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 58, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 62}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.660236146247069, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7467936487259776, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.737377047532094, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.1592717802222197}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 55, "Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 57, "Test_Jellyfin_1080p_DV_P8.4.mp4": 58, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 63}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7325052076389573, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.685884978612585, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7895630218541196, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.749676011782082}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 54, "hdr10-hevc-als.ts": 56, "sintel-30s-h264-10bit.mkv": 279, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.77034269598208, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7755992583206393, "hdr10-als-hlg-tag.mkv": 3.706633897042573, "hdr10-hevc-als.ts": 3.71317270523819, "sintel-30s-h264-10bit.mkv": 3.92053576566309, "sintel-30s-mpeg2-ac3.ts": 0.2795475447875721, "sintel-30s-mpeg4-mp3.avi": 0.009022098994418016}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 54, "dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 53, "hdr10-hevc-als.ts": 57, "sintel-30s-h264-10bit.mkv": 277, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7512688012571425, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7011111378180206, "hdr10-als-hlg-tag.mkv": 3.7931149421720436, "hdr10-hevc-als.ts": 3.757276265387905, "sintel-30s-h264-10bit.mkv": 3.792412650871616, "sintel-30s-mpeg2-ac3.ts": 0.3340056616581133, "sintel-30s-mpeg4-mp3.avi": 0.008473181973475696}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 41, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.742736238917851, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.3853225136713469}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 42, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.841350802345705, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.33101637948870116}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 31 verschillen.
A5 eerste start: 17/25 gekozen, 17/25 effectief, historisch 17/25 gekozen.

## stock-standaard · webkit

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 57, "sintel-30s-h264-10bit.mkv": 278, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.791830101087401, "sintel-30s-h264-10bit.mkv": 3.853169429057935, "sintel-30s-mpeg2-ac3.ts": 1.1248128820058931, "sintel-30s-mpeg4-mp3.avi": 0.00362024452513623}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"sintel-30s-h264-10bit.mkv": 274, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"sintel-30s-h264-10bit.mkv": 3.860454542927999, "sintel-30s-mpeg2-ac3.ts": 1.0147044320579466, "sintel-30s-mpeg4-mp3.avi": 0.017483378861740236}} |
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

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 62, "sintel-30s-h264-10bit.mkv": 223, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.8248234324969363, "hdr10-als-hlg-tag.mkv": 3.866920127280344, "hdr10-hevc-als.ts": 3.770531277404703, "sintel-30s-h264-10bit.mkv": 3.810372710302363, "sintel-30s-mpeg2-ac3.ts": 1.0801536526051523, "sintel-30s-mpeg4-mp3.avi": 0.03849980417210011}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 53, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 62, "sintel-30s-h264-10bit.mkv": 249, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.6919717061433737, "hdr10-als-hlg-tag.mkv": 3.8292693829181847, "hdr10-hevc-als.ts": 3.7209647496667286, "sintel-30s-h264-10bit.mkv": 3.1921817252317206, "sintel-30s-mpeg2-ac3.ts": 1.2517032453267902, "sintel-30s-mpeg4-mp3.avi": 0.0259017009835734}} |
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

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 59, "hdr10-hevc-als.ts": 63, "sintel-30s-h264-10bit.mkv": 273, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.7869393897278307, "hdr10-als-hlg-tag.mkv": 3.8106331656249948, "hdr10-hevc-als.ts": 3.819871308888182, "sintel-30s-h264-10bit.mkv": 3.376834653494486, "sintel-30s-mpeg2-ac3.ts": 0.14104326794962613, "sintel-30s-mpeg4-mp3.avi": 0.053140312125469547}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 59, "sintel-30s-h264-10bit.mkv": 272, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.7575214659635083, "hdr10-als-hlg-tag.mkv": 3.7301685556275337, "hdr10-hevc-als.ts": 3.7994459447473345, "sintel-30s-h264-10bit.mkv": 3.9247457758474438, "sintel-30s-mpeg2-ac3.ts": 1.0793250715074696, "sintel-30s-mpeg4-mp3.avi": 0.049099578657083164}} |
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

Herhaalbaarheid over 3 runs: 50 verschillen.
A5 eerste start: 21/25 gekozen, 20/25 effectief, historisch 21/25 gekozen.

## stock-standaard · webos

Rol tv-UA in Chromium op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10161} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 7, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 3.7856563697961536}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10148} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 8, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10163, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 535} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"dv-p8.1-als.mkv": 58, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7315650837475207, "sintel-30s-hevc8-flac.mkv": 3.745324272058972}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10201, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 647} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 55, "sintel-30s-hevc8-flac.mkv": 30, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.822958548290952, "sintel-30s-hevc8-flac.mkv": 3.3697149103143067, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10179} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10178} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10144} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10110} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10133} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 51, "Test_Jellyfin_1080p_DV_P8.4.mp4": 43}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.741336156875571, "Test_Jellyfin_1080p_DV_P8.4.mp4": null}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10205} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 39, "Test_Jellyfin_1080p_DV_P8.1.mp4": 51}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7000879242931815}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10186, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 657} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"sintel-30s-hevc8-flac.mkv": 3.390302719084672, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10163, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 539} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 7, "frames_per_s": {"sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"sintel-30s-hevc8-flac.mkv": 3.971422880337934}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10160} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10140} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10140} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10163} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10199} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 72, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 81, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.8436166989725065, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.782465432521079, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.685877264332174, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8595332046486424, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.8218513464131445}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10123} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 55, "Test_Jellyfin_1080p_DV_P8.4.mp4": 58, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 74, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 58}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.810088666213959, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8064042198981505, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.793189549729468, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.13169981458461, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.725357117206912}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10132, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 552} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 60, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7493747412177854, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.799693928451317, "hdr10-als-hlg-tag.mkv": 3.711455371010708, "sintel-30s-hevc8-flac.mkv": 3.794008060567085, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10206, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 540} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 56, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7232143903492827, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7367696875887364, "sintel-30s-hevc8-flac.mkv": 3.872435681576684}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10176} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10151} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10163} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10151} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 98 verschillen.

## stock-standaard · tizen

Rol tv-UA in Chromium op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10149} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 7, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10169} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 7, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10124, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 61, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.773324396443149, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.8453688685424456, "hdr10-als-hlg-tag.mkv": 3.739796216462752, "sintel-30s-hevc8-flac.mkv": 3.873997781303337, "sintel-30s-mpeg4-mp3.avi": 0.009670843998587853}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10211, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 60, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.783216248662587, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.828494237035175, "hdr10-als-hlg-tag.mkv": 3.71353027944669, "sintel-30s-hevc8-flac.mkv": 4.0161309047634965, "sintel-30s-mpeg4-mp3.avi": 0.0068841909635658505}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10146} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10158} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10202} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10183} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10150} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 56}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7284528288999272, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.6858698609977716}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10153} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 59, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7414430085005743, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8159402932717454}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10126, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 50, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7647988391727005, "sintel-30s-hevc8-flac.mkv": 3.3471191645635328, "sintel-30s-mpeg4-mp3.avi": 0.008956529766486603}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10120, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"sintel-30s-hevc8-flac.mkv": 3.7369251033105386, "sintel-30s-mpeg4-mp3.avi": 0.00910918930040456}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10144} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10153} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10170} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10209} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10119} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 56, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 79, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 96, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.756003164759823, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.784828977394526, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8017250643742333, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.839032946292555, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7491491056048996}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10148} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 57, "Test_Jellyfin_1080p_DV_P8.4.mp4": 54, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 78, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": null}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.837355484533023, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7741718177375665, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.826022809801992, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 2.7937699376018106, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 2.0077578004846695}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10140, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 59, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.776240611785883, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.79276500000126, "hdr10-als-hlg-tag.mkv": 3.827914692784211, "hdr10-hevc-als.ts": 3.776126813776769, "sintel-30s-hevc8-flac.mkv": 3.871907709409308, "sintel-30s-mpeg4-mp3.avi": 0.01077032943590303}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10115, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.8012127037663026, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7601403016613673, "hdr10-als-hlg-tag.mkv": 3.707238933397646, "hdr10-hevc-als.ts": 3.7695008633329934, "sintel-30s-hevc8-flac.mkv": 3.8996486920788542, "sintel-30s-mpeg4-mp3.avi": 0.01207854413180685}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10164} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10166} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10168} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10202} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 90 verschillen.

## jelly-leon · chromium

Rol webclient op fork. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 61, "Test_Jellyfin_1080p_DV_P8.4.mp4": 55, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 73, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 90, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7695734230336075, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7345529809164315, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.847046472628651, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.821831525286584, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7098163104272692}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": null, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 75, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.729229397146305, "Test_Jellyfin_1080p_DV_P8.4.mp4": 2.2426049056989252, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8212427592681273, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.1302260723831115, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.8397805005223695}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": 282, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": 0}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7269267189037434, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7731060515860744, "hdr10-als-hlg-tag.mkv": 3.7948908772138914, "hdr10-hevc-als.ts": 3.6977344692127647, "sintel-30s-hevc8-flac.mkv": 3.1354667169599857, "sintel-30s-mpeg2-ac3.ts": 0.2350017676285354, "sintel-30s-mpeg4-mp3.avi": 0.021393741059247334}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": null, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 61, "sintel-30s-hevc8-flac.mkv": 353, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.819849505626425, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.0292775287545934, "hdr10-als-hlg-tag.mkv": 3.745106878687577, "hdr10-hevc-als.ts": 3.7644691315761487, "sintel-30s-hevc8-flac.mkv": 2.0660169870965572, "sintel-30s-mpeg2-ac3.ts": 0.29083726944895744, "sintel-30s-mpeg4-mp3.avi": 0.012121557440420018}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 61, "test-chromium-dv-p5": 42, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.7225693960920254, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.2793061328308557, "test-chromium-mpeg2-ts": 0.31063368755540893}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 57, "test-chromium-dv-p5": 42, "test-chromium-flac-51-mkv": 344, "test-chromium-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.7467075089560216, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.185402914515128, "test-chromium-mpeg2-ts": 0.1639965314945496}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 79, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 97, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 61}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.8461167027882186, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.749899399740068, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.7678031957193285, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8076219301791343, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.760012326051666}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": null, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 81, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 97, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.748147665080461, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.3243107021576934, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.743912466130837, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8409802329703537, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.778198183414637}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 54, "hdr10-als-hlg-tag.mkv": 58, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": 325, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7241693244478014, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.6799348858675267, "hdr10-als-hlg-tag.mkv": 3.6840408938071243, "hdr10-hevc-als.ts": 3.8408763568714144, "sintel-30s-hevc8-flac.mkv": 2.466047040870691, "sintel-30s-mpeg2-ac3.ts": 0.19953912209792357, "sintel-30s-mpeg4-mp3.avi": 0.02509144452789225}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": null, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7525866821945963, "dv-p8.1-rpu-gestript-hdr10.mkv": 2.883435838778835, "hdr10-als-hlg-tag.mkv": 3.810749956240055, "hdr10-hevc-als.ts": 3.8888292130613595, "sintel-30s-hevc8-flac.mkv": 3.7943420533169645, "sintel-30s-mpeg2-ac3.ts": 0.37046934167646334, "sintel-30s-mpeg4-mp3.avi": 0.010403351659557032}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 64, "test-chromium-dv-p5": 42, "test-chromium-flac-51-mkv": 340, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.794672388603946, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.36477489805088, "test-chromium-mpeg2-ts": 0.42962910116623265}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 59, "test-chromium-dv-p5": 41, "test-chromium-flac-51-mkv": 374, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.8073939933084, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 1.8159552801059045, "test-chromium-mpeg2-ts": 0.3170773847276043}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 58, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 78, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 99, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7020853235865414, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8596103605908083, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.83163315124098, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8216974506800843, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.76249233232924}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 80, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 62}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.863018679993145, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7826886189401416, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.809255359244261, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.2692028502681723, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.836477093030772}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": 350, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7701978441896924, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.724608990062975, "hdr10-als-hlg-tag.mkv": 3.824721789076349, "hdr10-hevc-als.ts": 3.856410012652127, "sintel-30s-hevc8-flac.mkv": 2.072534468272169, "sintel-30s-mpeg2-ac3.ts": 0.15823604275091774, "sintel-30s-mpeg4-mp3.avi": 0.020763530491969474}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 60, "hdr10-als-hlg-tag.mkv": null, "hdr10-hevc-als.ts": 62, "sintel-30s-hevc8-flac.mkv": 350, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.808280831610539, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.718775649066215, "hdr10-als-hlg-tag.mkv": 3.4325332214568296, "hdr10-hevc-als.ts": 3.807723846557994, "sintel-30s-hevc8-flac.mkv": 1.9399894307159185, "sintel-30s-mpeg2-ac3.ts": 0.21130079000189894, "sintel-30s-mpeg4-mp3.avi": 0.013908411027184911}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 60, "test-chromium-dv-p5": 42, "test-chromium-flac-51-mkv": 358, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.7861268685559173, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.3355092794671624, "test-chromium-mpeg2-ts": 0.44435260588289405}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 62, "test-chromium-dv-p5": 42, "test-chromium-flac-51-mkv": 371, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 3.76104889762728, "test-chromium-dv-p5": null, "test-chromium-flac-51-mkv": 2.0133535803692757, "test-chromium-mpeg2-ts": 0.29951957960727893}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 19 verschillen.

## jelly-leon · firefox

Rol webclient op fork. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 56, "Test_Jellyfin_1080p_DV_P5.mp4": 40, "Test_Jellyfin_1080p_DV_P8.1.mp4": 57, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 58}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7704364002695896, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.742021808343168, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7967994716362647, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.839199396437215}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 52, "Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.765038641636988, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7637046274142647, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.810282926240355, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.8366106009302574}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 57, "hdr10-hevc-als.ts": 60, "sintel-30s-h264-10bit.mkv": 286, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.714581739666603, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.694325835343505, "hdr10-als-hlg-tag.mkv": 3.719879601592769, "hdr10-hevc-als.ts": 3.7351042400543206, "sintel-30s-h264-10bit.mkv": 3.8390129738165744, "sintel-30s-mpeg2-ac3.ts": 0.41062294727886295, "sintel-30s-mpeg4-mp3.avi": 0.04238439989067488}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 59, "hdr10-hevc-als.ts": 58, "sintel-30s-h264-10bit.mkv": 280, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.766571252216803, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7444418325707947, "hdr10-als-hlg-tag.mkv": 3.7525892555284286, "hdr10-hevc-als.ts": 3.767121353769634, "sintel-30s-h264-10bit.mkv": 3.5652477754150342, "sintel-30s-mpeg2-ac3.ts": 0.17731324947632945, "sintel-30s-mpeg4-mp3.avi": 0.010258042438834129}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 61, "test-firefox-dv-p5": 39, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.824900848627045, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.36971719660036684}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 63, "test-firefox-dv-p5": 42, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.849871645211766, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.1460807027547691}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 57, "Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 59, "Test_Jellyfin_1080p_DV_P8.4.mp4": 55, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.677457073863058, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7909272030263645, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7324998293992766, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7793047868170255}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 55, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 56, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.79989258493305, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7819066818709586, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.723086727819298, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7796144034104615}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 59, "hdr10-hevc-als.ts": 57, "sintel-30s-h264-10bit.mkv": 284, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.676136752850983, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.797316074189893, "hdr10-als-hlg-tag.mkv": 3.7709996473941714, "hdr10-hevc-als.ts": 3.917591104374012, "sintel-30s-h264-10bit.mkv": 3.662025703255635, "sintel-30s-mpeg2-ac3.ts": 0.22726575353554088, "sintel-30s-mpeg4-mp3.avi": 0.01805806941676773}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 59, "hdr10-hevc-als.ts": 56, "sintel-30s-h264-10bit.mkv": 273, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7247931245631674, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.820975822288629, "hdr10-als-hlg-tag.mkv": 3.860945130985656, "hdr10-hevc-als.ts": 3.8463063815380854, "sintel-30s-h264-10bit.mkv": 3.7380222771222456, "sintel-30s-mpeg2-ac3.ts": 0.2588736272739705, "sintel-30s-mpeg4-mp3.avi": 0.015769340545771837}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 59, "test-firefox-dv-p5": 40, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.753442560297689, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.35521566420369205}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.712323113939242, "test-firefox-mpeg2-ts": 0.2804289060633569}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 57, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 60, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.7472583487321547, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.731220865166909, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7436797051946806, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7828363220470558}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 58, "Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 61, "Test_Jellyfin_1080p_DV_P8.4.mp4": 61, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 63}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 3.72933283159843, "Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.7869519285002626, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.7528207974397922, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.710883210182428}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 61, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": 0}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.688189763349655, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.799257748804988, "hdr10-als-hlg-tag.mkv": 3.8402918476154904, "hdr10-hevc-als.ts": 3.724828416772364, "sintel-30s-h264-10bit.mkv": 3.9737557386451927, "sintel-30s-mpeg2-ac3.ts": 0.3811585276857045, "sintel-30s-mpeg4-mp3.avi": 0.01729681256284146}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 0, "n": 7, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.35433, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 56, "dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 58, "sintel-30s-h264-10bit.mkv": 288, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7472478503436024, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.800061262431178, "hdr10-als-hlg-tag.mkv": 3.802588720874257, "hdr10-hevc-als.ts": 3.6759181790237596, "sintel-30s-h264-10bit.mkv": 3.4983501037230087, "sintel-30s-mpeg2-ac3.ts": 0.33365862748844977, "sintel-30s-mpeg4-mp3.avi": 0.012622334210555402}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 42, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.7403887367069673, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.1522042124363268}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 60, "test-firefox-dv-p5": 40, "test-firefox-mpeg2-ts": 0}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 3.7236429203388863, "test-firefox-dv-p5": null, "test-firefox-mpeg2-ts": 0.47041833764036134}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 29 verschillen.

## jelly-leon · webkit

Rol webclient op fork. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 64, "hdr10-hevc-als.ts": 61, "sintel-30s-h264-10bit.mkv": 275, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.7312529351576953, "hdr10-als-hlg-tag.mkv": 3.731877312618543, "hdr10-hevc-als.ts": 3.7814520849443447, "sintel-30s-h264-10bit.mkv": 3.1553157343709994, "sintel-30s-mpeg2-ac3.ts": 0.01548661512835708, "sintel-30s-mpeg4-mp3.avi": 0.04985405824954227}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 61, "sintel-30s-h264-10bit.mkv": 268, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.7443928320667172, "hdr10-als-hlg-tag.mkv": 3.782723238602936, "sintel-30s-h264-10bit.mkv": 3.9009840598570014, "sintel-30s-mpeg2-ac3.ts": 0.9815900102821636, "sintel-30s-mpeg4-mp3.avi": 0.059630019331042027}} |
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

### Run 2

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
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 54, "hdr10-als-hlg-tag.mkv": 64, "hdr10-hevc-als.ts": 60, "sintel-30s-h264-10bit.mkv": 273, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.733389538086561, "hdr10-als-hlg-tag.mkv": 3.78710054023081, "hdr10-hevc-als.ts": 3.7483527778966783, "sintel-30s-h264-10bit.mkv": 3.7773092698579527, "sintel-30s-mpeg2-ac3.ts": 1.2217414950470695, "sintel-30s-mpeg4-mp3.avi": 0.05998045843046037}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 64, "sintel-30s-h264-10bit.mkv": 273, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.7912291293325375, "hdr10-als-hlg-tag.mkv": 3.7593268265477735, "hdr10-hevc-als.ts": 3.7559838431401285, "sintel-30s-h264-10bit.mkv": 3.852518545707243, "sintel-30s-mpeg2-ac3.ts": 1.0910920454130533, "sintel-30s-mpeg4-mp3.avi": 0.057953249498089346}} |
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

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 1, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 56, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 64, "sintel-30s-h264-10bit.mkv": 274, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.833498954368531, "hdr10-als-hlg-tag.mkv": 3.6817391395315235, "hdr10-hevc-als.ts": 3.8197946174020823, "sintel-30s-h264-10bit.mkv": 2.9023488047151975, "sintel-30s-mpeg2-ac3.ts": 0.005521009410323253, "sintel-30s-mpeg4-mp3.avi": 0.04655472848671641}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 61, "hdr10-hevc-als.ts": 63, "sintel-30s-h264-10bit.mkv": 272, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 3.720639294595816, "hdr10-als-hlg-tag.mkv": 3.7759240793759283, "hdr10-hevc-als.ts": 3.767282215175967, "sintel-30s-h264-10bit.mkv": 3.8738098899157634, "sintel-30s-mpeg2-ac3.ts": 1.0233287316024025, "sintel-30s-mpeg4-mp3.avi": 0.022502385289943118}} |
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

Herhaalbaarheid over 3 runs: 17 verschillen.

## jelly-leon · webos

Rol tv-UA in Chromium op fork. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10134} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.824830294567149, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.781718544263109}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10169} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 43, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.770106582579566, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.745277081762873}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10152, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 544} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 63, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7795862370481785, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.775273553747162, "hdr10-als-hlg-tag.mkv": 3.787643071960458, "sintel-30s-hevc8-flac.mkv": 3.6727494144883877, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10129, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 536} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 60, "dv-p8.1-rpu-gestript-hdr10.mkv": 60, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.667657081987999, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.822989319677718, "sintel-30s-hevc8-flac.mkv": 3.863183294872973}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10129} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10153} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10209} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10185} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10134} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58, "Test_Jellyfin_1080p_DV_P8.4.mp4": 57, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 82, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 93, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.81864099760594, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8172839900851705, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8328932823654216, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8740945189286378, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.907734351585877}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10130} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 57, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 79, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 100, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 21}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.732638582482019, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.85363495964008, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8602097729573845, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.795837286364386, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7970834976072356}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10188, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 546} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 57, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7873004101385654, "sintel-30s-hevc8-flac.mkv": 3.5319872365708407, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10168, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 536} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 3, "wilson95": {"punt": 0.333333, "onder": 0.061492, "boven": 0.79234, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 7, "frames_per_s": {"sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"sintel-30s-hevc8-flac.mkv": 3.7087040735278953}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10157} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10136} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10192} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10135} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10156} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 43, "Test_Jellyfin_1080p_DV_P8.1.mp4": 62, "Test_Jellyfin_1080p_DV_P8.4.mp4": 58, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 79, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 94, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 64}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.73662213699283, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.731526632256228, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.708976294084718, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8214846840794316, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.78454727084325}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10157} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 60, "Test_Jellyfin_1080p_DV_P8.4.mp4": 60, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 94, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 3.7718211843697893, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.767719727328789, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.799868935703173, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 2.9753030656758606, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8496517366454284, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.734144138217697}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10149, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 656} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 0, "n": 5, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.434482, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 55, "hdr10-als-hlg-tag.mkv": 58, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7150145942920605, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.6892499331602764, "hdr10-als-hlg-tag.mkv": 3.719273085772184, "sintel-30s-hevc8-flac.mkv": 3.8920070042610564, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10179, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 538} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 4, "frames_per_s": {"dv-p8.1-als.mkv": 57, "dv-p8.1-rpu-gestript-hdr10.mkv": 57, "hdr10-als-hlg-tag.mkv": 62, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.8488342350689853, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7459137609033686, "hdr10-als-hlg-tag.mkv": 3.701438809546049, "sintel-30s-hevc8-flac.mkv": 3.8793364647841777}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10136} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10170} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10109} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10212} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 89 verschillen.

## jelly-leon · tizen

Rol tv-UA in Chromium op fork. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10176} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 3.825715895626516, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.6795698333075864}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10157} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": null}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.42175611074807}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10199, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 57, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7492752066271984, "sintel-30s-hevc8-flac.mkv": 3.8881137077256245, "sintel-30s-mpeg4-mp3.avi": 0.013391237586502815}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10156, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"sintel-30s-hevc8-flac.mkv": 3.8422399544450765, "sintel-30s-mpeg4-mp3.avi": 0.019222913126095233}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10161} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10115} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10110} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10195} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10158} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 41, "Test_Jellyfin_1080p_DV_P8.1.mp4": 61, "Test_Jellyfin_1080p_DV_P8.4.mp4": 54}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.726665527916748, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.819594106386039}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10174} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 2, "hardware": {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 6, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": 58}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.663351980144268}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10157, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 0, "n": 4, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.489891, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 4, "frames_per_s": {"dv-p8.1-als.mkv": 58, "dv-p8.1-rpu-gestript-hdr10.mkv": 54, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.8000995701355627, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7500472503148137, "sintel-30s-hevc8-flac.mkv": 3.758227897187908, "sintel-30s-mpeg4-mp3.avi": 0.01221897034480109}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10111, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 5, "frames_per_s": {"dv-p8.1-als.mkv": 52, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7412996965422844, "sintel-30s-hevc8-flac.mkv": 3.859417866274131, "sintel-30s-mpeg4-mp3.avi": 0.012822168647721748}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10159} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10152} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10190} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10163} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10151} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 39, "Test_Jellyfin_1080p_DV_P8.1.mp4": 56, "Test_Jellyfin_1080p_DV_P8.4.mp4": 59, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 81, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 95, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 63}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 3.6673597575901766, "Test_Jellyfin_1080p_DV_P8.4.mp4": 3.8350819101493356, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.8905370990446486, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.8477536099138296, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.687746761922314}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10128} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 42, "Test_Jellyfin_1080p_DV_P8.1.mp4": null, "Test_Jellyfin_1080p_DV_P8.4.mp4": null, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 75, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 89, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 60}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 2.697058438742005, "Test_Jellyfin_1080p_DV_P8.4.mp4": 2.403122071784351, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 3.809962516197112, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 3.845166356598481, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 3.7740745865746765}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10195, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 59, "dv-p8.1-rpu-gestript-hdr10.mkv": 59, "hdr10-als-hlg-tag.mkv": 60, "hdr10-hevc-als.ts": 59, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7030629605062924, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.717182190876799, "hdr10-als-hlg-tag.mkv": 3.777555302167377, "hdr10-hevc-als.ts": 3.7954031080449147, "sintel-30s-hevc8-flac.mkv": 3.837552926510778, "sintel-30s-mpeg4-mp3.avi": 0.013666647952809079}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10171, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 55, "dv-p8.1-rpu-gestript-hdr10.mkv": 58, "hdr10-als-hlg-tag.mkv": 62, "hdr10-hevc-als.ts": 60, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 3.7548110348665227, "dv-p8.1-rpu-gestript-hdr10.mkv": 3.7630828980307065, "hdr10-als-hlg-tag.mkv": 3.734791229745771, "hdr10-hevc-als.ts": 3.841317027212098, "sintel-30s-hevc8-flac.mkv": 3.857153373587641, "sintel-30s-mpeg4-mp3.avi": 0.014052894634704006}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10123} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10161} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10163} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10170} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 83 verschillen.

## stock-best · chromium

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 251, "Test_Jellyfin_1080p_DV_P8.1.mp4": 372, "Test_Jellyfin_1080p_DV_P8.4.mp4": 208, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 383, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 103}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8121088244621054, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5229794265272706, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.8145678579592905, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.522704694902549, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.47952888923299736, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.6338207961693756, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.301185391916861, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.32738627681893756}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 406, "Test_Jellyfin_1080p_DV_P8.1.mp4": 373, "Test_Jellyfin_1080p_DV_P8.4.mp4": 407, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 462, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 386, "Test_Jellyfin_4K_DV_P8.1.mp4": 98, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 103}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7355026512677229, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5275598360144863, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7564677723404566, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5311288755228291, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4923400008129487, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4698154952641018, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.266170319617164, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.3523855221334249}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 360, "dv-p8.1-rpu-gestript-hdr10.mkv": 349, "hdr10-als-hlg-tag.mkv": 353, "hdr10-hevc-als.ts": 364, "sintel-30s-hevc8-flac.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5255419482704826, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.49913139605880413, "hdr10-als-hlg-tag.mkv": 0.4610185935617725, "hdr10-hevc-als.ts": 0.5068778395900326, "sintel-30s-hevc8-flac.mkv": 0.022033661920897722, "sintel-30s-mpeg2-ac3.ts": 0.010793971106335823, "sintel-30s-mpeg4-mp3.avi": 0.014072532897018618}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 351, "dv-p8.1-rpu-gestript-hdr10.mkv": null, "hdr10-als-hlg-tag.mkv": 357, "hdr10-hevc-als.ts": 365, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.49844200553834606, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.555849972809703, "hdr10-als-hlg-tag.mkv": 0.4521986599487381, "hdr10-hevc-als.ts": 0.5422562646509976, "sintel-30s-hevc8-flac.mkv": 0.1585239637003492, "sintel-30s-mpeg2-ac3.ts": 0.008961678887061725, "sintel-30s-mpeg4-mp3.avi": 0.042890156837961976}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 355, "test-chromium-dv-p5": 407, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.5539087468466601, "test-chromium-dv-p5": 0.7202759661578586, "test-chromium-flac-51-mkv": 0.0609600156569357, "test-chromium-mpeg2-ts": 0.01803414390410077}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 369, "test-chromium-dv-p5": 411, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.4618551951650191, "test-chromium-dv-p5": 0.7111965153175803, "test-chromium-flac-51-mkv": 0.03742949738995658, "test-chromium-mpeg2-ts": 0.00899943486105163}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 399, "Test_Jellyfin_1080p_DV_P8.1.mp4": 348, "Test_Jellyfin_1080p_DV_P8.4.mp4": 405, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 464, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 365, "Test_Jellyfin_4K_DV_P8.1.mp4": 96, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 95}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7702294555701354, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.6196684909924765, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7825908712498835, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.48783518350745647, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.47527327937988195, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.482282431376224, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2717818651939606, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.2957813851293975}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": null, "Test_Jellyfin_1080p_DV_P8.1.mp4": 350, "Test_Jellyfin_1080p_DV_P8.4.mp4": 405, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 361, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 97}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8366995761472212, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.47775423352118074, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7228043493623407, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5295827206096335, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4827048735531287, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4880587278433079, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2938139306788433, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.25931667924552687}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 359, "dv-p8.1-rpu-gestript-hdr10.mkv": 349, "hdr10-als-hlg-tag.mkv": 361, "hdr10-hevc-als.ts": 361, "sintel-30s-hevc8-flac.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5531771570280971, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.528471968813204, "hdr10-als-hlg-tag.mkv": 0.48015301966370677, "hdr10-hevc-als.ts": 0.4949991022974455, "sintel-30s-hevc8-flac.mkv": 0.030384336034243304, "sintel-30s-mpeg2-ac3.ts": 0.01054649610698996, "sintel-30s-mpeg4-mp3.avi": 0.018586039163828626}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 354, "dv-p8.1-rpu-gestript-hdr10.mkv": 356, "hdr10-als-hlg-tag.mkv": 360, "hdr10-hevc-als.ts": 358, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.505651292564743, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5751763101845069, "hdr10-als-hlg-tag.mkv": 0.4580382096135047, "hdr10-hevc-als.ts": 0.4789799172918637, "sintel-30s-hevc8-flac.mkv": 0.8653145594656764, "sintel-30s-mpeg2-ac3.ts": 0.006946952672292651, "sintel-30s-mpeg4-mp3.avi": 0.012024075406775083}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 361, "test-chromium-dv-p5": 405, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.4608501476062885, "test-chromium-dv-p5": 0.8243721913199705, "test-chromium-flac-51-mkv": 0.1001445731352117, "test-chromium-mpeg2-ts": 0.019765360103508756}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 368, "test-chromium-dv-p5": 408, "test-chromium-flac-51-mkv": 0, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.49824963418844076, "test-chromium-dv-p5": 0.7226009978606179, "test-chromium-flac-51-mkv": 0.0680613121190383, "test-chromium-mpeg2-ts": 0.010277722674652824}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 396, "Test_Jellyfin_1080p_DV_P8.1.mp4": 361, "Test_Jellyfin_1080p_DV_P8.4.mp4": 403, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 500, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 385, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 98}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7349910852343472, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5145260547255198, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7597116063852003, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5634583846886329, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4777989599006992, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4615057381026718, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2897471737398418, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.26864742423786653}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 1, "transcodes": 9} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 404, "Test_Jellyfin_1080p_DV_P8.1.mp4": 374, "Test_Jellyfin_1080p_DV_P8.4.mp4": 406, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 495, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 388, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 100}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.744678052990956, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5085449161809505, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7115100197355319, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.550643357730849, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4721775693913327, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4598572098507755, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.29440642833699665, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.27268715850529}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 359, "dv-p8.1-rpu-gestript-hdr10.mkv": 347, "hdr10-als-hlg-tag.mkv": 352, "hdr10-hevc-als.ts": 355, "sintel-30s-hevc8-flac.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.49887110312300065, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.46708684079508167, "hdr10-als-hlg-tag.mkv": 0.46710339818455454, "hdr10-hevc-als.ts": 0.475074922658186, "sintel-30s-hevc8-flac.mkv": 0.05000965745705988, "sintel-30s-mpeg2-ac3.ts": 0.010756074385520563, "sintel-30s-mpeg4-mp3.avi": 0.015758088673490062}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 3, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 357, "dv-p8.1-rpu-gestript-hdr10.mkv": 356, "hdr10-als-hlg-tag.mkv": 353, "hdr10-hevc-als.ts": 361, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.4734262569259481, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.4802750878280275, "hdr10-als-hlg-tag.mkv": 0.45028742906114727, "hdr10-hevc-als.ts": 0.5002018069867995, "sintel-30s-hevc8-flac.mkv": 0.8800500205751388, "sintel-30s-mpeg2-ac3.ts": 0.0060362988951698894, "sintel-30s-mpeg4-mp3.avi": 0.011700150341002602}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 371, "test-chromium-dv-p5": 404, "test-chromium-flac-51-mkv": null, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.48809871834976554, "test-chromium-dv-p5": 0.7527218875403885, "test-chromium-flac-51-mkv": 0.10648593074809014, "test-chromium-mpeg2-ts": 0.020511573050904175}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 2, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.65762, "methode": "wilson-95"}, "gate": "smoke-gate (n = 2)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 4, "hardware": {"k": 4, "n": 4, "wilson95": {"punt": 1.0, "onder": 0.510109, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-chromium-hevc10-hdr10": 381, "test-chromium-dv-p5": 406, "test-chromium-flac-51-mkv": null, "test-chromium-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-chromium-hevc10-hdr10": 0.49968657219239965, "test-chromium-dv-p5": 0.7471795007005745, "test-chromium-flac-51-mkv": 0.18795317167682898, "test-chromium-mpeg2-ts": 0.00920564684602381}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 19 verschillen.

## stock-best · firefox

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 378, "Test_Jellyfin_1080p_DV_P5.mp4": 404, "Test_Jellyfin_1080p_DV_P8.1.mp4": 358, "Test_Jellyfin_1080p_DV_P8.4.mp4": 406, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 361, "Test_Jellyfin_4K_DV_P8.1.mp4": 94, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 98}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.44474953721007077, "Test_Jellyfin_1080p_DV_P5.mp4": 0.763744315295495, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.4619793925663138, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7749015401327274, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.44075716096319245, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.19320953586174663, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.24000924705034435}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 388, "Test_Jellyfin_1080p_DV_P5.mp4": 407, "Test_Jellyfin_1080p_DV_P8.1.mp4": 361, "Test_Jellyfin_1080p_DV_P8.4.mp4": 409, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 367, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 97}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.42441300066198817, "Test_Jellyfin_1080p_DV_P5.mp4": 0.7006742644749976, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.504467392633083, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.760470234551874, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.46492561852113445, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.1887327661952694, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.19616288962001985}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 361, "dv-p8.1-rpu-gestript-hdr10.mkv": 357, "hdr10-als-hlg-tag.mkv": 354, "hdr10-hevc-als.ts": 361, "sintel-30s-h264-10bit.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.4843963465990934, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.6575365889348519, "hdr10-als-hlg-tag.mkv": 0.4058954868258834, "hdr10-hevc-als.ts": 0.5051064492106225, "sintel-30s-h264-10bit.mkv": 2.071056002014355, "sintel-30s-mpeg2-ac3.ts": 0.010416184968303615, "sintel-30s-mpeg4-mp3.avi": 0.009679569662870691}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 356, "dv-p8.1-rpu-gestript-hdr10.mkv": 359, "hdr10-als-hlg-tag.mkv": 355, "hdr10-hevc-als.ts": 351, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5419243337863243, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.48414840888631, "hdr10-als-hlg-tag.mkv": 0.4121700505015613, "hdr10-hevc-als.ts": 0.443183596132027, "sintel-30s-h264-10bit.mkv": 2.0090344607083197, "sintel-30s-mpeg2-ac3.ts": 0.01326638708868821, "sintel-30s-mpeg4-mp3.avi": 0.007363461951750731}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 360, "test-firefox-dv-p5": 401, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.4416910504571042, "test-firefox-dv-p5": 0.7036479450319674, "test-firefox-mpeg2-ts": 0.009637080685447566}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 360, "test-firefox-dv-p5": 405, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.5196271542061746, "test-firefox-dv-p5": 0.7358639469220916, "test-firefox-mpeg2-ts": 0.008377128727288534}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 384, "Test_Jellyfin_1080p_DV_P5.mp4": 402, "Test_Jellyfin_1080p_DV_P8.1.mp4": 347, "Test_Jellyfin_1080p_DV_P8.4.mp4": 405, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 353, "Test_Jellyfin_4K_DV_P8.1.mp4": 96, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 98}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.4579303000055684, "Test_Jellyfin_1080p_DV_P5.mp4": 0.755568223839944, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.48823242573426234, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7746312344886391, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4340605339956962, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2059173719634826, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.20076823218952947}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 384, "Test_Jellyfin_1080p_DV_P5.mp4": 405, "Test_Jellyfin_1080p_DV_P8.1.mp4": 356, "Test_Jellyfin_1080p_DV_P8.4.mp4": 407, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 361, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 97}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.43018453571527304, "Test_Jellyfin_1080p_DV_P5.mp4": 0.7587618828896172, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5013079087511827, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7458386693025103, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.47550599763894286, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2069721761582849, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.20780440252021054}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 357, "dv-p8.1-rpu-gestript-hdr10.mkv": 351, "hdr10-als-hlg-tag.mkv": 361, "hdr10-hevc-als.ts": 360, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5051139145171073, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.49069354425730605, "hdr10-als-hlg-tag.mkv": 0.4943661293491542, "hdr10-hevc-als.ts": 0.49799671312949173, "sintel-30s-h264-10bit.mkv": 2.1241958842975426, "sintel-30s-mpeg2-ac3.ts": 0.009042097817953489, "sintel-30s-mpeg4-mp3.avi": 0.01116153714382733}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 354, "dv-p8.1-rpu-gestript-hdr10.mkv": 350, "hdr10-als-hlg-tag.mkv": 352, "hdr10-hevc-als.ts": 361, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5064877573570116, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.46285164244383714, "hdr10-als-hlg-tag.mkv": 0.4467882630612856, "hdr10-hevc-als.ts": 0.53555686237607, "sintel-30s-h264-10bit.mkv": 1.8957824785023774, "sintel-30s-mpeg2-ac3.ts": 0.0074862966746364395, "sintel-30s-mpeg4-mp3.avi": 0.007266528446392077}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 360, "test-firefox-dv-p5": 404, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.42578867379590646, "test-firefox-dv-p5": 0.7281962971647373, "test-firefox-mpeg2-ts": 0.010555780550188062}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 365, "test-firefox-dv-p5": 405, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.469805801860768, "test-firefox-dv-p5": 0.6844036220281412, "test-firefox-mpeg2-ts": 0.007974253728925781}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 383, "Test_Jellyfin_1080p_DV_P5.mp4": 402, "Test_Jellyfin_1080p_DV_P8.1.mp4": 360, "Test_Jellyfin_1080p_DV_P8.4.mp4": 401, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 355, "Test_Jellyfin_4K_DV_P8.1.mp4": 94, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 96}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.4296745849689145, "Test_Jellyfin_1080p_DV_P5.mp4": 0.7284107362259221, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5542905226858377, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7481993601044498, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4278327454587467, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.19297603423388793, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.22429767631964598}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 0, "n": 25, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.133192, "methode": "wilson-95"}, "gate": "gate", "gevallen": []} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 17, "n": 25, "wilson95": {"punt": 0.68, "onder": 0.484103, "boven": 0.827948, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 17, "n": 18, "wilson95": {"punt": 0.944444, "onder": 0.742427, "boven": 0.990125, "methode": "wilson-95"}, "gate": "smoke-gate (n = 18)", "geforceerd_speelt_zonder_hdr_bevestiging": 6} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 396, "Test_Jellyfin_1080p_DV_P5.mp4": 403, "Test_Jellyfin_1080p_DV_P8.1.mp4": 360, "Test_Jellyfin_1080p_DV_P8.4.mp4": 403, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 372, "Test_Jellyfin_4K_DV_P8.1.mp4": 95, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 96}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_AV1_HDR10_10M.mp4": 0.4958182173226425, "Test_Jellyfin_1080p_DV_P5.mp4": 0.7169068949505369, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5655455836358273, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7566271013551331, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5204649823092219, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.19517253295988365, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.20514025414893977}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 351, "dv-p8.1-rpu-gestript-hdr10.mkv": 354, "hdr10-als-hlg-tag.mkv": 355, "hdr10-hevc-als.ts": 346, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.45546222185302754, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.4925406827160603, "hdr10-als-hlg-tag.mkv": 0.4742898204660341, "hdr10-hevc-als.ts": 0.505342814072053, "sintel-30s-h264-10bit.mkv": 0.31786711596717004, "sintel-30s-mpeg2-ac3.ts": 0.008783427282817528, "sintel-30s-mpeg4-mp3.avi": 0.01123052886202895}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 0, "n": 11, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.258833, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": []} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 5, "wilson95": {"punt": 0.2, "onder": 0.036224, "boven": 0.624465, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)", "geforceerd_speelt_zonder_hdr_bevestiging": 3} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 7, "transcodes": 10} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 7, "hardware": {"k": 7, "n": 7, "wilson95": {"punt": 1.0, "onder": 0.64567, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 7)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-als.mkv": 360, "dv-p8.1-rpu-gestript-hdr10.mkv": 357, "hdr10-als-hlg-tag.mkv": 365, "hdr10-hevc-als.ts": 362, "sintel-30s-h264-10bit.mkv": null, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5215608707082415, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5096715619562006, "hdr10-als-hlg-tag.mkv": 0.4844606732554413, "hdr10-hevc-als.ts": 0.5370464150904051, "sintel-30s-h264-10bit.mkv": 2.0158580351539004, "sintel-30s-mpeg2-ac3.ts": 0.009414646017503352, "sintel-30s-mpeg4-mp3.avi": 0.007325311859305177}} |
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
| testset | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 360, "test-firefox-dv-p5": 404, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.4360173727329099, "test-firefox-dv-p5": 0.7170252509164234, "test-firefox-mpeg2-ts": 0.011723179584264465}} |
| testset | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| testset | 2 | K1 onterechte Direct Play | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)", "gevallen": []} |
| testset | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {} |
| testset | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 6, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.390334, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"} |
| testset | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 3, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.561497, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| testset | 2 | K5 onnodige transcodes | {"aantal": 4, "transcodes": 6} |
| testset | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 3, "hardware": {"k": 3, "n": 3, "wilson95": {"punt": 1.0, "onder": 0.438503, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 3)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"test-firefox-hevc10-hdr10": 351, "test-firefox-dv-p5": 404, "test-firefox-mpeg2-ts": null}, "cpu_kernen_per_transcode": {"test-firefox-hevc10-hdr10": 0.45514795139422787, "test-firefox-dv-p5": 0.705635025076465, "test-firefox-mpeg2-ts": 0.011054755846208427}} |
| testset | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| testset | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| testset | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 6 verschillen.

## stock-best · webkit

Rol webclient op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 383}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8597599422317258}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 397}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8134110144351805}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 328, "hdr10-als-hlg-tag.mkv": 344, "hdr10-hevc-als.ts": 333, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.6373580764549464, "hdr10-als-hlg-tag.mkv": 0.5351867949460383, "hdr10-hevc-als.ts": 0.5568668675343831, "sintel-30s-h264-10bit.mkv": 1.6512032205464446, "sintel-30s-mpeg2-ac3.ts": 0.009741898582081306, "sintel-30s-mpeg4-mp3.avi": 0.01867823884390942}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 353, "hdr10-als-hlg-tag.mkv": 343, "hdr10-hevc-als.ts": 345, "sintel-30s-h264-10bit.mkv": 506, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.5742476627671514, "hdr10-als-hlg-tag.mkv": 0.5522141806403217, "hdr10-hevc-als.ts": 0.5650140762437112, "sintel-30s-h264-10bit.mkv": 1.415472006402523, "sintel-30s-mpeg2-ac3.ts": 0.5767421674457348, "sintel-30s-mpeg4-mp3.avi": 0.018107887219719246}} |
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

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 412}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8454836800518071}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 392}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8189453674588681}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 320, "hdr10-als-hlg-tag.mkv": 336, "hdr10-hevc-als.ts": 337, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.6208683324021508, "hdr10-als-hlg-tag.mkv": 0.5616730236801806, "hdr10-hevc-als.ts": 0.606507296235948, "sintel-30s-h264-10bit.mkv": 1.6614692005909193, "sintel-30s-mpeg2-ac3.ts": 0.5619680215432138, "sintel-30s-mpeg4-mp3.avi": 0.049934529981793936}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 351, "hdr10-als-hlg-tag.mkv": 360, "hdr10-hevc-als.ts": 361, "sintel-30s-h264-10bit.mkv": 515, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.6037644769368258, "hdr10-als-hlg-tag.mkv": 0.5421862374376089, "hdr10-hevc-als.ts": 0.6179635301311198, "sintel-30s-h264-10bit.mkv": 1.3144290328873351, "sintel-30s-mpeg2-ac3.ts": 0.605457350725671, "sintel-30s-mpeg4-mp3.avi": 0.017229547893543133}} |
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

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 379}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8401661439156581}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": "> 60 s (geen automatisch herstel)"} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 20, "n": 25, "wilson95": {"punt": 0.8, "onder": 0.60869, "boven": 0.911394, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 4} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 1, "hardware": {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 393}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8151703840083676}} |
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
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 316, "hdr10-als-hlg-tag.mkv": 356, "hdr10-hevc-als.ts": 360, "sintel-30s-h264-10bit.mkv": 0, "sintel-30s-mpeg2-ac3.ts": 0, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.5713019646066982, "hdr10-als-hlg-tag.mkv": 0.6643454076330727, "hdr10-hevc-als.ts": 0.5877358402532771, "sintel-30s-h264-10bit.mkv": 1.5317788736379416, "sintel-30s-mpeg2-ac3.ts": 0.5145744824465375, "sintel-30s-mpeg4-mp3.avi": 0.06712654046914994}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "tos-multiaudio-5.1-me-subs.mkv"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": "> 60 s (geen automatisch herstel)", "tos-multiaudio-5.1-me-subs.mkv": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"dv-p8.1-rpu-gestript-hdr10.mkv": 341, "hdr10-als-hlg-tag.mkv": 361, "hdr10-hevc-als.ts": 343, "sintel-30s-h264-10bit.mkv": 508, "sintel-30s-mpeg2-ac3.ts": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-rpu-gestript-hdr10.mkv": 0.5561317390719989, "hdr10-als-hlg-tag.mkv": 0.560885691399365, "hdr10-hevc-als.ts": 0.5690366632549344, "sintel-30s-h264-10bit.mkv": 1.3524376258053596, "sintel-30s-mpeg2-ac3.ts": 0.6025574172426852, "sintel-30s-mpeg4-mp3.avi": 0.016850822052049762}} |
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

Herhaalbaarheid over 3 runs: 13 verschillen.

## stock-best · webos

Rol tv-UA in Chromium op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10110} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 391, "Test_Jellyfin_1080p_DV_P8.1.mp4": 360, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 368, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 99}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7716059064875692, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5487178546413686, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.8331238325070843, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5542449689435127, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.44110718168677016, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.4667826498911887, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2462502042794731, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.2370798170628903}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10126} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 360, "Test_Jellyfin_1080p_DV_P8.4.mp4": null, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 370, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 98}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7846096669539567, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5219614729017059, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.8845404542561623, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.558778058860855, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.47252254409508226, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5146952757475309, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2314631127587678, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.23835967772986952}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10112, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 547} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 358, "dv-p8.1-rpu-gestript-hdr10.mkv": 360, "hdr10-als-hlg-tag.mkv": 372, "hdr10-hevc-als.ts": 366, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5155212000255186, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5121347139944018, "hdr10-als-hlg-tag.mkv": 0.515194147493966, "hdr10-hevc-als.ts": 0.5065505006509343, "sintel-30s-hevc8-flac.mkv": 0.5304192261235436, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10176, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 535} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 5, "n": 5, "wilson95": {"punt": 1.0, "onder": 0.565518, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 361, "dv-p8.1-rpu-gestript-hdr10.mkv": null, "hdr10-als-hlg-tag.mkv": 360, "hdr10-hevc-als.ts": null, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.6207436044957874, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5818594851586066, "hdr10-als-hlg-tag.mkv": 0.4492123293830192, "hdr10-hevc-als.ts": 0.510893562939073, "sintel-30s-hevc8-flac.mkv": 0.558440333442598}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10132} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10138} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10195} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10144} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10190} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 393, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 402, "Test_Jellyfin_4K_DV_P8.1.mp4": 99, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 105}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7352384408740957, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.604717693158737, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7635387542960422, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5325252412748172, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4802543440275176, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5244987466945964, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.24517279564391173, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.24597428785623104}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10112} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0, "Test_Jellyfin_4K_DV_P8.1.mp4": 99, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 106}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7552658147902235, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5515139799507807, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7861342475559775, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5729719885768894, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.5030841202047365, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5577233864954035, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2365238033315887, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.25097882630052154}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10192, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 548} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 351, "dv-p8.1-rpu-gestript-hdr10.mkv": 360, "hdr10-als-hlg-tag.mkv": 369, "hdr10-hevc-als.ts": 365, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5014480336987992, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5601067729383992, "hdr10-als-hlg-tag.mkv": 0.5167109368883438, "hdr10-hevc-als.ts": 0.5727282563633936, "sintel-30s-hevc8-flac.mkv": 0.5951447148027399, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10158, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 529} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 5, "n": 5, "wilson95": {"punt": 1.0, "onder": 0.565518, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 357, "dv-p8.1-rpu-gestript-hdr10.mkv": 357, "hdr10-als-hlg-tag.mkv": null, "hdr10-hevc-als.ts": 352, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5184200061447773, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.47783840958971985, "hdr10-als-hlg-tag.mkv": 0.5802800478183844, "hdr10-hevc-als.ts": 0.5448321259390944, "sintel-30s-hevc8-flac.mkv": 0.5708430838332479}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10165} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10134} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10200} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10185} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10159} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 390, "Test_Jellyfin_1080p_DV_P8.1.mp4": 394, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 524, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 105}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7711801807541943, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5636275716498942, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.8024474240594182, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.541075415450884, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4899325877604588, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5444719824195362, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.22708189179497054, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.23243293199450102}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10191} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": null, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 405, "Test_Jellyfin_4K_DV_P8.1.mp4": 98, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 106}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8732571819125179, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5972026528120385, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7715116674154157, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.548452345435203, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.5425857119158204, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5415433884551978, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.22753266591124585, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.24878196394217025}} |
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
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10167, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 551} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": 0, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5688697909204501, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5695117683509126, "hdr10-als-hlg-tag.mkv": 0.538133739567652, "hdr10-hevc-als.ts": 0.5465763840807056, "sintel-30s-hevc8-flac.mkv": 0.5732954807124877, "sintel-30s-mpeg4-mp3.avi": null}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 3, "n": 11, "wilson95": {"punt": 0.272727, "onder": 0.097461, "boven": 0.565645, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts", "sintel-30s-mpeg4-mp3.avi"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10170, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)", "sintel-30s-mpeg4-mp3.avi": 536} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 7} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 5, "hardware": {"k": 5, "n": 5, "wilson95": {"punt": 1.0, "onder": 0.565518, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 5)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 3, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": null, "sintel-30s-hevc8-flac.mkv": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5550590981286563, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5575360280717374, "hdr10-als-hlg-tag.mkv": 0.5502439870143278, "hdr10-hevc-als.ts": 0.6633401802440213, "sintel-30s-hevc8-flac.mkv": 0.5899217260260851}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10176} |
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
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10192} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10188} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 29 verschillen.

## stock-best · tizen

Rol tv-UA in Chromium op stock. Geldige runs 3.

### Run 1

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10154} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 375, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 378, "Test_Jellyfin_4K_DV_P8.1.mp4": 94, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 99}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8103307234448021, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5391367634431102, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7649902108223536, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.6813118315309556, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.49306263257994726, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5266522655492889, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.23919306643268512, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.2432666327580789}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10182} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 408, "Test_Jellyfin_1080p_DV_P8.1.mp4": 367, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0, "Test_Jellyfin_4K_DV_P8.1.mp4": 97, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 103}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7870151986887833, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5808036972222529, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7740240211435742, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5990802759840654, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.5590272447725751, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5727688245020696, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.22288125825276264, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.27360630693728233}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10173, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 364, "dv-p8.1-rpu-gestript-hdr10.mkv": 376, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": 380, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5666177441765191, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5334161920336891, "hdr10-als-hlg-tag.mkv": 0.5236320686321819, "hdr10-hevc-als.ts": 0.5406386685550044, "sintel-30s-hevc8-flac.mkv": 0.6194012961731442, "sintel-30s-mpeg4-mp3.avi": 0.009285016112534808}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10177, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 374, "dv-p8.1-rpu-gestript-hdr10.mkv": null, "hdr10-als-hlg-tag.mkv": null, "hdr10-hevc-als.ts": 388, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5488578142163527, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5727698192073228, "hdr10-als-hlg-tag.mkv": 0.6142349170199168, "hdr10-hevc-als.ts": 0.5480274431094182, "sintel-30s-hevc8-flac.mkv": 0.54089329674606, "sintel-30s-mpeg4-mp3.avi": 0.011388107402747422}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10176} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10135} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10138} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10110} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 2

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10170} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 389, "Test_Jellyfin_1080p_DV_P8.1.mp4": 356, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 355, "Test_Jellyfin_4K_DV_P8.1.mp4": 92, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 103}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.7826480670491411, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5409200419125886, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.779595691171962, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5574255974042568, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.5195790081567097, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5250867319609314, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2349637027370763, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.25235206719087716}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10164} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 359, "Test_Jellyfin_1080p_DV_P8.4.mp4": 404, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": null, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 368, "Test_Jellyfin_4K_DV_P8.1.mp4": 98, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 103}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8117354883755371, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5172069333860427, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7911297640393784, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.6142428885413839, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.49677506505014823, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5294474781181966, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.2187620947555906, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.2407510571241698}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10171, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": 395, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5994098883635921, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.6116511081994827, "hdr10-als-hlg-tag.mkv": 0.5338279248366785, "hdr10-hevc-als.ts": 0.5335761070816141, "sintel-30s-hevc8-flac.mkv": 0.5430299542853029, "sintel-30s-mpeg4-mp3.avi": 0.009988491149284916}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10185, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": null, "hdr10-hevc-als.ts": 391, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5462032541780428, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5704949804831547, "hdr10-als-hlg-tag.mkv": 0.6325818028828426, "hdr10-hevc-als.ts": 0.5492296021840681, "sintel-30s-hevc8-flac.mkv": 0.6189218134167092, "sintel-30s-mpeg4-mp3.avi": 0.007546550241666187}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10149} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10168} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10183} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10181} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

### Run 3

| Set | Start | Metriek | Waarde |
|---|---:|---|---|
| a5 | 1 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10157} |
| a5 | 1 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 383, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 519, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0, "Test_Jellyfin_4K_DV_P8.1.mp4": 94, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 105}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.796772359671368, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5480957911286575, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.7716525066146687, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5604537411604844, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.49445291111178913, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5891262145600052, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.21724783006440304, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.2565583412458725}} |
| a5 | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 0, "ingebrand": 0, "onnodig": 0} |
| a5 | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| a5 | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| a5 | 2 | K1 onterechte Direct Play | {"k": 1, "n": 25, "wilson95": {"punt": 0.04, "onder": 0.007096, "boven": 0.195441, "methode": "wilson-95"}, "gate": "gate", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| a5 | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10143} |
| a5 | 2 | K3 effectieve Direct Play-ratio | {"k": 16, "n": 25, "wilson95": {"punt": 0.64, "onder": 0.445185, "boven": 0.797521, "methode": "wilson-95"}, "gate": "gate"} |
| a5 | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 15, "n": 16, "wilson95": {"punt": 0.9375, "onder": 0.716713, "boven": 0.988881, "methode": "wilson-95"}, "gate": "smoke-gate (n = 16)", "geforceerd_speelt_zonder_hdr_bevestiging": 1} |
| a5 | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 8} |
| a5 | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 8, "hardware": {"k": 8, "n": 8, "wilson95": {"punt": 1.0, "onder": 0.675592, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 8)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {"Test_Jellyfin_1080p_DV_P5.mp4": 0, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0, "Test_Jellyfin_1080p_DV_P8.4.mp4": null, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 525, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0, "Test_Jellyfin_4K_DV_P8.1.mp4": 102, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 105}, "cpu_kernen_per_transcode": {"Test_Jellyfin_1080p_DV_P5.mp4": 0.8058404205996406, "Test_Jellyfin_1080p_DV_P8.1.mp4": 0.5984319210120317, "Test_Jellyfin_1080p_DV_P8.4.mp4": 0.8205838170757034, "Test_Jellyfin_1080p_HEVC_10bit_10M.mp4": 0.5387555224280043, "Test_Jellyfin_1080p_HEVC_8bit_10M.mp4": 0.4844812148405261, "Test_Jellyfin_1080p_HEVC_HDR10_10M.mp4": 0.5549394394977772, "Test_Jellyfin_4K_DV_P8.1.mp4": 0.3136042931143656, "Test_Jellyfin_4K_HEVC_HDR10_40M.mp4": 0.24866955072568958}} |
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
| formaten | 1 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10196, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 1 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 1 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": 403, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.6024294283990924, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5997997853714901, "hdr10-als-hlg-tag.mkv": 0.5318087122785152, "hdr10-hevc-als.ts": 0.6393994198384062, "sintel-30s-hevc8-flac.mkv": 0.5563827085495747, "sintel-30s-mpeg4-mp3.avi": 0.008612181748869109}} |
| formaten | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| formaten | 2 | K1 onterechte Direct Play | {"k": 2, "n": 11, "wilson95": {"punt": 0.181818, "onder": 0.051368, "boven": 0.476981, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)", "gevallen": ["sintel-30s-av1-svt.mkv", "sintel-30s-mpeg2-ac3.ts"]} |
| formaten | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-30s-av1-svt.mkv": 10162, "sintel-30s-mpeg2-ac3.ts": "> 60 s (geen automatisch herstel)"} |
| formaten | 2 | K3 effectieve Direct Play-ratio | {"k": 1, "n": 11, "wilson95": {"punt": 0.090909, "onder": 0.016232, "boven": 0.377358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 11)"} |
| formaten | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 1, "n": 4, "wilson95": {"punt": 0.25, "onder": 0.045587, "boven": 0.699358, "methode": "wilson-95"}, "gate": "smoke-gate (n = 4)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| formaten | 2 | K5 onnodige transcodes | {"aantal": 2, "transcodes": 8} |
| formaten | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 6, "hardware": {"k": 6, "n": 6, "wilson95": {"punt": 1.0, "onder": 0.609666, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 6)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 2, "frames_per_s": {"dv-p8.1-als.mkv": 0, "dv-p8.1-rpu-gestript-hdr10.mkv": 0, "hdr10-als-hlg-tag.mkv": 0, "hdr10-hevc-als.ts": null, "sintel-30s-hevc8-flac.mkv": null, "sintel-30s-mpeg4-mp3.avi": null}, "cpu_kernen_per_transcode": {"dv-p8.1-als.mkv": 0.5852189659059434, "dv-p8.1-rpu-gestript-hdr10.mkv": 0.5722535396239403, "hdr10-als-hlg-tag.mkv": 0.5548752795069017, "hdr10-hevc-als.ts": 0.6477063331458541, "sintel-30s-hevc8-flac.mkv": 0.52903569910127, "sintel-30s-mpeg4-mp3.avi": 0.012696647011582832}} |
| formaten | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| formaten | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| formaten | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10132} |
| ass | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| ass | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["sintel-60s-ass.mkv"]} |
| ass | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"sintel-60s-ass.mkv": 10124} |
| ass | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| ass | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| ass | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| ass | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| ass | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| ass | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| ass | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 1 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 1 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10117} |
| srt | 1 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 1 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 1 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 1 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 1 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 1 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 1 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |
| srt | 2 | K1 onterechte Direct Play | {"k": 1, "n": 1, "wilson95": {"punt": 1.0, "onder": 0.206549, "boven": 1.0, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "gevallen": ["Sintel.2010.1080p.mkv"]} |
| srt | 2 | K2 tijd tot spelend beeld na mislukte Direct Play | {"Sintel.2010.1080p.mkv": 10185} |
| srt | 2 | K3 effectieve Direct Play-ratio | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)"} |
| srt | 2 | K4 dekking van het bevestigde Direct Play-potentieel | {"k": 0, "n": 1, "wilson95": {"punt": 0.0, "onder": 0.0, "boven": 0.793451, "methode": "wilson-95"}, "gate": "smoke-gate (n = 1)", "geforceerd_speelt_zonder_hdr_bevestiging": 0} |
| srt | 2 | K5 onnodige transcodes | {"aantal": 0, "transcodes": 0} |
| srt | 2 | K6 hardware en CPU per videotranscode | {"videotranscodes": 0, "hardware": {"k": 0, "n": 0, "wilson95": null, "gate": "smoke-gate (n = 0)"}, "hardware_onbekend": 0, "hls_zonder_sessieinfo": 0, "frames_per_s": {}, "cpu_kernen_per_transcode": {}} |
| srt | 2 | K7 onnodige inbrandingen | {"actieve_sporen": 1, "ingebrand": 0, "onnodig": 0} |
| srt | 2 | K8 stock-compatibiliteit bij gelijke encoding.xml | "afzonderlijke vergelijking onder gelijke encoding.xml in JLT-46" |
| srt | 2 | K9 routering tussen nodes en terugval | "n.v.t. bij één rendernode; routering en uitval in JLT-44/45" |

Herhaalbaarheid over 3 runs: 38 verschillen.

## Overgenomen clientproeven

- Telefoon. Android-telefoon: afspelen aangetoond in het clientharnas. Bron `jelly-leon-clients/docs/platform-v2/test-evidence/p4-0-jc3-android-emulator.json`.
- Tablet. Tablet: binnen 4 GiB drie OOM-kills; bij 5 GiB één van drie herhalingen positief. Vervolg S-P40-70. Bron `jelly-leon-clients/docs/platform-v2/EVIDENCE.json#B03-016`.
- Tv. Android TV: afspelen aangetoond in het clientharnas. Bron `jelly-leon-clients/docs/platform-v2/test-evidence/p4-0-jc3-android-emulator.json`.
- Desktop. Desktop 2.0.0: hero.mp4 afgespeeld en hervat in S-P40-90. Bron `docs/platform-v2/test-evidence/b03-016-desktop-spike.json`.
