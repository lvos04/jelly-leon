#!/usr/bin/env bash
# WT-1b (B03-021): de upstream-SyncPlayManagerTests met de manager zoals de server hem samenstelt:
# upstream-registratie, daarna de pluginregistratie (WatchDecorator actief, module watch aan).
# Alleen de harnessconstructie wisselt; alle [Fact]-methoden blijven byte-gelijk aan upstream.
# De tests draaien als de app (568), net als test_plugins.sh: anders weigert de geheimenopslag en slaat de
# decorator zijn groepsmetadata stil over.
# Gebruik (vanuit de repo-root): wt1b_proef.sh <Emby.Server.Implementations.dll uit de te meten image> <uitmap>
set -euo pipefail
umask 022
dll=$(readlink -f "${1:?DLL nodig}"); mkdir -p "${2:?uitmap nodig}"; uit=$(readlink -f "$2")
bron=tests/Jellyfin.Server.Implementations.Tests/SyncPlay/SyncPlayManagerTests.cs
kopie="$uit/SyncPlayManagerTests.cs"
sed -e '/^            Manager = new SyncPlayManager($/,/^            };$/c\            Manager = Jellyfin.Plugin.JellyLeon.Tests.Wt1b.WatchUpstreamHarnas.Maak(userManager.Object, _sessionManager.Object, libraryManager.Object, groupWaitTimeout);' \
    -e 's/^        public SyncPlayManager Manager { get; }$/        public MediaBrowser.Controller.SyncPlay.ISyncPlayManager Manager { get; }/' "$bron" > "$kopie"
# Faalt de vervanging stil, dan zou de proef de concrete manager testen.
[[ $(grep -c 'WatchUpstreamHarnas.Maak' "$kopie") == 1 && $(grep -c 'new SyncPlayManager' "$kopie") == 0 ]]
cmp <(sed '/private sealed class ManagerHarness/q' "$bron") <(sed '/private sealed class ManagerHarness/q' "$kopie")
sha256sum "$bron" "$dll" > "$uit/bron.sha256"
sdk=$(command -v dotnet)
"$sdk" build plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/Jellyfin.Plugin.JellyLeon.Tests.csproj -c Release \
  -p:JellyLeonSyncPlayAssembly="$dll" -p:JellyLeonWt1bBron="$kopie" \
  -p:CustomAfterMicrosoftCommonTargets="$PWD/tools/jelly-leon/e2e/wt1b_fixture/Proef.targets"

beheer=()
if [[ $(id -u) != 0 ]]; then beheer=(sudo -n); fi
app=()
if [[ $(id -u) != 568 ]]; then app=("${beheer[@]}" setpriv --reuid=568 --regid=568 --clear-groups --no-new-privs); fi
fixture=$(mktemp -d "${TMPDIR:-/tmp}/wt1b.XXXXXXXX")
trap '"${beheer[@]}" rm -rf -- "$fixture"' EXIT
mkdir -p "$fixture"/{cli,tmp,uit}
"${beheer[@]}" chown -R 568:568 "$fixture"
assembly=(plugins/JellyLeon/tests/Jellyfin.Plugin.JellyLeon.Tests/bin/Release/net*/Jellyfin.Plugin.JellyLeon.Tests.dll)
status=0
"${app[@]}" env PATH="$PATH" DOTNET_ROOT="$(dirname "$(readlink -f "$sdk")")" HOME="$fixture/cli" DOTNET_CLI_HOME="$fixture/cli" \
    TMPDIR="$fixture/tmp" "$sdk" test "${assembly[@]}" \
    --filter "FullyQualifiedName~Jellyfin.Server.Implementations.Tests.SyncPlay.SyncPlayManagerTests|FullyQualifiedName~WatchSamenstellingProef" \
    --logger "trx;LogFileName=wt1b.trx" --results-directory "$fixture/uit" --verbosity normal || status=$?
cp "$fixture/uit/wt1b.trx" "$uit/"
exit "$status"
