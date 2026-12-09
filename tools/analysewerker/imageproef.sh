#!/usr/bin/env bash
# De proef publiceert uitsluitend SBOM's/licenties die werkelijk uit de geteste image komen.
set -euo pipefail
image=${1:?image ontbreekt}
rapportmap=${2:?rapportmap ontbreekt}
shift 2
map=/opt/jelly-leon
dockeropties=(--rm --network none --user 568:568 --read-only --cap-drop ALL --security-opt no-new-privileges)
mkdir -p "$rapportmap"
docker run "${dockeropties[@]}" --entrypoint "$map/python/bin/python3" "$image" -IB -m jl_werker.rookproef "$@"
# De overnametool (ADR-0036) start als de app-gebruiker op een alleen-lezen image.
docker run "${dockeropties[@]}" --entrypoint "$map/python/bin/python3" "$image" -IB -m emby_overname --help > /dev/null
# De ondertiteltoolkit (B03-041) leest fixtures onder /media/proef (tmpfs, gevuld via tar); de taken schrijven niets.
# De syncproef (B03-042) schrijft spraakreeks en kopie alleen in de eigen cache (/cache, tmpfs).
# Zonder bind-mount: in de CI deelt de runner zijn werkmap niet met de dockerdaemon. De fixtures gaan als tar via stdin
# naar een tmpfs onder /media/proef; de rest van het bestandssysteem blijft alleen-lezen.
tar -C tools/analysewerker/tests/fixtures -c . | docker run -i "${dockeropties[@]}" --tmpfs /media/proef:rw,uid=568,mode=0755 \
    --tmpfs /cache:rw,nosuid,nodev,size=256m,uid=568,gid=568,mode=0700 \
    --entrypoint /bin/sh "$image" -c "tar -x -C /media/proef && exec $map/python/bin/python3 -IB -m jl_werker.ondertitelproef /media/proef"
bestanden=(werker.cdx.json)
if [[ $# == 0 ]]; then bestanden+=(image.cdx.json licenties.tsv); fi
for naam in "${bestanden[@]}"; do
    docker run "${dockeropties[@]}" --entrypoint /bin/cat "$image" "$map/$naam" > "$rapportmap/$naam"
    test -s "$rapportmap/$naam"
done
# Geen modelgewichten in de image (S-P5-100, ADR-0053); de pakketten (torch, transformers, ctranslate2, sentencepiece,
# faster-whisper) weigert de SBOM-controle al bij de imagebouw.
docker run "${dockeropties[@]}" --entrypoint "$map/python/bin/python3" "$image" -IB -m jl_werker.inventaris gewichten /
