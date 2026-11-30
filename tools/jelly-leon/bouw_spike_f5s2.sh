#!/usr/bin/env bash
# Spike F5-S2 (b) en (e), ADR-0039: de proefbouw met eigen tussenbestanden. Alleen deze bouw krijgt het actionfilter en de
# fdinfo-lezer; de gewone Release-DLL en de image blijven ongewijzigd.
set -euo pipefail
dotnet build plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Jellyfin.Plugin.JellyLeon.csproj -c SpikeF5S2 \
  -p:CustomAfterMicrosoftCommonTargets="$PWD/tools/jelly-leon/e2e/spike_f5s2_fixture/Proef.targets" -o "${1:?uitvoermap nodig}"
