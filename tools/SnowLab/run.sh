#!/usr/bin/env bash
set -euo pipefail
export SNOWLAB_OUTPUT="$(realpath -m "${1:-$(dirname "$0")/shots-final}")"
mkdir -p "$SNOWLAB_OUTPUT"
cd "$(dirname "$0")"
game="${ValheimDir:-$HOME/.local/share/Steam/steamapps/common/Valheim}"
mod="${SNOWLAB_MOD:-$game/BepInEx/plugins/NorthAdventures}"
dotnet build SnowLab.csproj -v:q -p:ValheimDir="$game"
lab=$(mktemp -d /tmp/snowlab.XXXXXX)
trap 'rm -rf -- "$lab"' EXIT
mkdir -p "$lab/BepInEx/plugins/NorthAdventures" "$lab/saves"
cp -r "$game/BepInEx/core" "$lab/BepInEx/"
cp "$game/BepInEx/plugins/"{Jotunn,Newtonsoft.Json,YamlDotNet,YamlDotNetDetector}.dll \
   bin/Debug/netstandard2.1/SnowLab.dll "$lab/BepInEx/plugins/"
cp "$mod/NorthAdventures.dll" "$lab/BepInEx/plugins/NorthAdventures/"
# Builds from before the bundle was embedded still load it from a separate file.
if [[ -f "$mod/northadventures_winter" ]]; then
    cp "$mod/northadventures_winter" "$lab/BepInEx/plugins/NorthAdventures/"
fi
cd "$lab"
ln -s "$game"/{UnityPlayer.so,doorstop_libs,steam_appid.txt,valheim_Data} .
cp "$game/valheim.x86_64" .
export XDG_CONFIG_HOME="$lab/config"
args=(-force-vulkan -savedir "$lab/saves" -screen-fullscreen 0 -screen-width 1440 -screen-height 900
      -logFile "$SNOWLAB_OUTPUT/client.log")
launch=()
if [[ ${SNOWLAB_WALK:-} != 1 ]]; then
    rm -f "$SNOWLAB_OUTPUT/complete" "$SNOWLAB_OUTPUT/failed"
    launch=(timeout -k 10 "${SNOWLAB_TIMEOUT:-180}")
fi
"${launch[@]}" env DOORSTOP_ENABLED=1 DOORSTOP_TARGET_ASSEMBLY=./BepInEx/core/BepInEx.Preloader.dll \
LD_LIBRARY_PATH="./doorstop_libs:${LD_LIBRARY_PATH:-}" LD_PRELOAD=libdoorstop_x64.so \
    ./valheim.x86_64 "${args[@]}"
[[ ${SNOWLAB_WALK:-} == 1 || ( -f "$SNOWLAB_OUTPUT/complete" && ! -f "$SNOWLAB_OUTPUT/failed" ) ]]
