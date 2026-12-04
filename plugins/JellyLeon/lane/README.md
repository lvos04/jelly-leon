# Lanewrapper `jl-ffmpeg-lane` (B03-063, ADR-0049)

De server start `jl-ffmpeg-lane` in plaats van ffmpeg. De wrapper herschrijft uitsluitend het nodepad
(`/dev/dri/renderD<n>`) in `-init_hw_device vaapi=…`, `drm=…` en `-hwaccel_device`, en start daarna de echte ffmpeg
(`/usr/lib/jellyfin-ffmpeg/ffmpeg`) met `execv`, zonder shell. De node vraagt hij aan de socketdienst `LaneSocket` in de
module Devices (`/run/jelly-leon/lane.sock`, SO_PEERCRED: alleen de gebruiker van de server). Geen antwoord binnen
150 ms, een afwezige socket, een misvormd antwoord of argumenten zonder nodepad: de regel gaat ongewijzigd door.

- `jl-ffmpeg-lane/`: het programma (NativeAOT; buiten de plugin-solution, erft `plugins/Directory.Build.props`).
- `tests/JellyLeon.Lane.Tests/`: unit- en procestests (xunit v3); de golden file staat in `tests/golden/lane_golden.json`.

## Testen

Vanuit de root van de repo (zoals de CI, die dit via `tools/jelly-leon/test_plugins.sh` draait):

```sh
dotnet test plugins/JellyLeon/lane/tests/JellyLeon.Lane.Tests/JellyLeon.Lane.Tests.csproj -c Release
```

De tests draaien de JIT-bouw van de wrapper als echt proces (via `xargs -0`, zodat ook ongewijzigde ongeldige UTF-8
meegaat) tegen een printer in plaats van ffmpeg en een socketsimulator. Alleen die JIT-bouw leest een ander doel en een
andere socket uit zijn `runtimeconfig.json` (`JellyLeon.Lane.Ffmpeg`, `JellyLeon.Lane.Socket`); de NativeAOT-bouw heeft
alleen de vaste paden. Linux nodig (unix-sockets, `/proc/self/cmdline`).

De socketdienst heeft zijn tests in de plugin-tests:

```sh
bash tools/jelly-leon/test_plugins.sh   # of gericht: dotnet test … --filter "FullyQualifiedName~Devices"
```

## NativeAOT-bouw

```sh
bash tools/jelly-leon/bouw_spike_lane.sh <uitvoermap> [nuget-cachemap]
```

Bouwt in de vastgezette SDK-image van `deploy/allinone/Dockerfile` met clang en zlib1g-dev in een wegwerpcontainer;
uitvoer: `<uitvoermap>/aot/jl-ffmpeg-lane`. In de image (S-G4-03) staat hij op `/usr/lib/jelly-leon/lane/ffmpeg` met `JELLYFIN_FFMPEG` erheen (ADR-0049).
