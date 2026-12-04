#!/usr/bin/env bash
# Spike F5-S2 (a), ADR-0049: proefbouw van de lanewrapper als NativeAOT-programma in de vastgezette SDK-image van de
# image-build (deploy/allinone/Dockerfile, ARG SDK_IMAGE). De SDK-image heeft geen clang: de bouw installeert clang en
# zlib1g-dev in een wegwerpcontainer. Gebruik: bouw_spike_lane.sh <uitvoermap> [nuget-cachemap]
set -euo pipefail
UIT=$(realpath -m "${1:?uitvoermap nodig}")
CACHE=$(realpath -m "${2:-$UIT/.nuget}")
REPO=$(cd "$(dirname "$0")/../.." && pwd)
SDK=$(awk -F= '/^ARG SDK_IMAGE=/{print $2}' "$REPO/deploy/allinone/Dockerfile")
mkdir -p "$UIT" "$CACHE"
exec docker run --rm --init --memory 4g --cpus 4 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
  -e NUGET_PACKAGES=/nuget -e EIGENAAR="$(id -u):$(id -g)" \
  -v "$REPO/tools/jelly-leon/lane-spike:/src:ro" -v "$UIT:/uit" -v "$CACHE:/nuget" "$SDK" bash -euc '
    apt-get update -qq >/dev/null && apt-get install -y -qq --no-install-recommends clang zlib1g-dev >/dev/null
    cp -r /src /tmp/bron
    dotnet publish /tmp/bron/jl-ffmpeg-lane/jl-ffmpeg-lane.csproj -c Release -r linux-x64 -o /uit/aot --nologo
    clang --version | head -1 > /uit/aot/clang-versie.txt
    chown -R "$EIGENAAR" /uit /nuget'
