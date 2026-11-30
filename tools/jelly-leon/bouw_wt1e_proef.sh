#!/usr/bin/env bash
# WT-1e (B03-021): de proefbouw met een geforceerd inactieve decorator, met eigen tussenbestanden.
set -euo pipefail
dotnet build plugins/JellyLeon/src/Jellyfin.Plugin.JellyLeon/Jellyfin.Plugin.JellyLeon.csproj -c Wt1eProef \
  -p:CustomAfterMicrosoftCommonTargets="$PWD/tools/jelly-leon/e2e/wt1e_fixture/Proef.targets" -o "${1:?uitvoermap nodig}"
