#!/usr/bin/env bash
set -euo pipefail
source "$(dirname -- "${BASH_SOURCE[0]}")/linux-env.sh"
cd "$root"
adapter=${RCT3D_OPENRCT2_DLL:-$root/artifacts/viewer/libopenrct2.so}
"$dotnet" build Tests/RCT3D.Tests.csproj -c Release --nologo -p:OpenRCT2AdapterDll="$adapter"
probe="$root/Tests/bin/Release/net10.0/RCT3D.Tests.dll"
export RCT3D_TEST_IMGUI="$root/artifacts/viewer/runtimes/linux-x64/native/libcimgui.so"
mkdir -p artifacts/test-work
cd artifacts/test-work
"$dotnet" "$probe"
"$dotnet" "$probe" --keyboard-controls
"$dotnet" "$probe" --mouse-look
# Use a fresh data directory to test persistence and legacy defaults without touching user settings.
settings_test=$(mktemp -d "$root/artifacts/test-work/settings.XXXXXX")
XDG_DATA_HOME="$settings_test" "$dotnet" "$probe" --save-controls
XDG_DATA_HOME="$settings_test" "$dotnet" "$probe" --load-controls
printf '{"UseArrowKeys":true}\n' > "$settings_test/RCT3DViewer/controls.json"
XDG_DATA_HOME="$settings_test" "$dotnet" "$probe" --legacy-controls
# A supplied park enables the native movement or ride lifecycle probe.
if [[ $# -gt 0 ]]; then
    mode=--native-movement
    park=$1
    if [[ $1 == --rides ]]; then mode=--native-rides; park=$2; fi
    export RCT3D_TEST_LIBRARY="$adapter" RCT3D_TEST_DATA="$RCT3D_OPENRCT2_DATA" RCT3D_TEST_RCT2="$RCT3D_RCT2_PATH"
    export RCT3D_TEST_PARK="$park" RCT3D_AUDIO=0
    "$dotnet" "$probe" "$mode"
fi
