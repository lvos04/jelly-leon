#!/usr/bin/env bash
# Spike streamroutes zonder inlog (S-G3-09, ADR-0042): de proefbouw met eigen tussenbestanden. Alleen deze bouw krijgt het
# filter; de gewone Release-DLL en de image blijven ongewijzigd.
set -euo pipefail
dotnet build plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Jellyfin.Plugin.JellyLeon.csproj -c SpikeStreamInlog \
  -p:CustomAfterMicrosoftCommonTargets="$PWD/tools/jelly-leon/e2e/spike_streaminlog_fixture/Proef.targets" -o "${1:?uitvoermap nodig}"
