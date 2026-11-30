#!/usr/bin/env bash
set -euo pipefail
source "$(dirname -- "${BASH_SOURCE[0]}")/linux-env.sh"
cd "$root"
adapter=${RCT3D_OPENRCT2_DLL:-$root/artifacts/viewer/libopenrct2.so}
adapter_directory=$(dirname -- "$(realpath -- "$adapter")")
flags=()
if [[ -d "$sysroot/include/nlohmann" ]]; then flags=(-isystem "$sysroot/include"); fi
# Link the probe against the same adapter selected for this viewer build.
g++ -std=c++20 -fno-char8_t -I Native -I OpenRCT2/src -isystem OpenRCT2/src/thirdparty \
    "${flags[@]}" Native/AudioProbe.cpp -L "$adapter_directory" -lopenrct2 -ldl \
    -Wl,-rpath,"$adapter_directory" -o artifacts/audio-probe
exec artifacts/audio-probe
