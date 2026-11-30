#!/usr/bin/env bash
set -euo pipefail
source "$(dirname -- "${BASH_SOURCE[0]}")/linux-env.sh"
cd "$root"
if [[ ${1:-} != --managed-only ]]; then
    python3 scripts/prepare-native-adapter.py "$native_build"
    flags=()
    if [[ -d "$sysroot/include/nlohmann" ]]; then flags=("-DCMAKE_CXX_FLAGS=-isystem $sysroot/include"); fi
    "$cmake" -S OpenRCT2 -B "$native_build" -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON \
        -DDISABLE_GUI=ON -DDISABLE_DISCORD_RPC=ON -DENABLE_SCRIPTING=OFF -DWITH_TESTS=OFF -DDISABLE_IPO=ON -DRCT3D_VIEWER_ROOT="$root" -DCMAKE_PROJECT_openrct2_INCLUDE="$root/scripts/gcc11-tuning.cmake" "${flags[@]}"
    "$cmake" --build "$native_build" --target libopenrct2 --parallel "${RCT3D_BUILD_JOBS:-8}"
fi
adapter=${RCT3D_OPENRCT2_DLL:-$native_build/libopenrct2.so}
"$dotnet" build RCT3DViewer/RCT3D-Viewer.csproj -c Release --nologo -p:OpenRCT2AdapterDll="$adapter"
# Stage each build in its own directory so running viewers keep their files.
output="$root/artifacts/viewer-builds/$(date +%Y%m%d-%H%M%S)-$$"
mkdir -p "$output"
cp -a RCT3DViewer/bin/Release/net10.0/. "$output/"
imgui="$output/runtimes/linux-x64/native/libcimgui.so"
if ! python3 - "$imgui" <<'PY'
import ctypes,sys
try: ctypes.CDLL(sys.argv[1])
except OSError: sys.exit(1)
PY
then
    python3 scripts/prepare-imgui.py "$imgui" "$output/libcimgui.so"
    # ImGui.NET probes this NuGet runtime path before LD_LIBRARY_PATH.
    cp "$output/libcimgui.so" "$imgui"
fi
"$dotnet" "$output/RCT3D-Viewer.dll" --verify-managed
if [[ -n ${RCT3D_OPENRCT2_DATA:-} ]]; then "$dotnet" "$output/RCT3D-Viewer.dll" --verify-assets "$RCT3D_OPENRCT2_DATA"; fi
# Replace the launcher symlink after the staged build passes verification.
ln -s "$output" "$root/artifacts/.viewer-$$"
mv -Tf "$root/artifacts/.viewer-$$" "$root/artifacts/viewer"
printf 'Validated viewer: %s\n' "$output"
