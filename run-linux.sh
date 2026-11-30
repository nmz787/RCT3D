#!/usr/bin/env bash
set -euo pipefail
source "$(dirname -- "${BASH_SOURCE[0]}")/scripts/linux-env.sh"
cd "$root"
export XDG_DATA_HOME="${RCT3D_USER_DATA:-$root/artifacts/user-data}"
export XDG_CONFIG_HOME="${RCT3D_USER_CONFIG:-$root/artifacts/user-config}"
export RCT3D_OPENRCT2_DLL="${RCT3D_OPENRCT2_DLL:-$root/artifacts/viewer/libopenrct2.so}"
legacy="$root/../RCT_3D/linux-port"
# Import existing viewer preferences once; subsequent edits belong to this viewer.
if [[ ! -d "$XDG_DATA_HOME/RCT3DViewer" && -d "$legacy/user-data/RCT3DViewer" ]]; then
    mkdir -p "$XDG_DATA_HOME"
    cp -a "$legacy/user-data/RCT3DViewer" "$XDG_DATA_HOME/"
fi
# Use the installed game path from OpenRCT2 when the caller omits it.
if [[ -z ${RCT3D_RCT2_PATH:-} ]]; then
    RCT3D_RCT2_PATH=$(python3 - <<'PY'
from pathlib import Path
import re
path=Path.home()/'.config/OpenRCT2/config.ini'
if path.exists():
    match=re.search(r'^game_path\s*=\s*"(.*)"\s*$',path.read_text(),re.M)
    if match: print(match[1])
PY
)
fi
export RCT3D_RCT2_PATH
export RCT3D_RCT1_PATH="${RCT3D_RCT1_PATH:-$RCT3D_RCT2_PATH}"
# Reuse extracted OpenRCT2 data before unpacking another AppImage.
if [[ -z ${RCT3D_OPENRCT2_DATA:-} ]]; then
    if [[ -d "$legacy/appimage/squashfs-root/usr/share/openrct2/object" ]]; then
        export RCT3D_OPENRCT2_DATA="$legacy/appimage/squashfs-root/usr/share/openrct2"
    else
        data="$root/artifacts/appimage/squashfs-root/usr/share/openrct2"
        if [[ ! -d "$data/object" ]]; then
            image=${RCT3D_APPIMAGE:-$HOME/Downloads/OpenRCT2-v0.5.7-linux-x86_64.AppImage}
            mkdir -p artifacts/appimage
            (cd artifacts/appimage && "$image" --appimage-extract > extract.log)
        fi
        export RCT3D_OPENRCT2_DATA="$data"
    fi
fi
export RCT3D_PARK_DIRECTORY="${RCT3D_PARK_DIRECTORY:-$legacy/parks}"
# Leave display-independent diagnostics silent by default.
if [[ ${1:-} == --check || ${1:-} == --verify-snapshot ]]; then export RCT3D_AUDIO="${RCT3D_AUDIO:-0}"; else export RCT3D_AUDIO="${RCT3D_AUDIO:-1}"; fi
# Dispatch regression probes before any desktop initialization.
if [[ ${1:-} == --test ]]; then
    [[ $# -le 2 ]] || { echo 'Usage: ./run-linux.sh --test [park]' >&2; exit 2; }
    test_args=()
    if [[ $# == 2 ]]; then test_args=("$(realpath -- "$2")"); fi
    exec scripts/test-linux.sh "${test_args[@]}"
fi
if [[ ${1:-} == --test-rides ]]; then
    [[ $# == 2 ]] || { echo 'Usage: ./run-linux.sh --test-rides park' >&2; exit 2; }
    exec scripts/test-linux.sh --rides "$(realpath -- "$2")"
fi
if [[ ${1:-} == --check-audio ]]; then
    [[ $# == 2 ]] || { echo 'Usage: ./run-linux.sh --check-audio park' >&2; exit 2; }
    export RCT3D_TEST_DATA="$RCT3D_OPENRCT2_DATA" RCT3D_TEST_RCT2="$RCT3D_RCT2_PATH"
    export RCT3D_TEST_PARK
    RCT3D_TEST_PARK=$(realpath -- "$2")
    exec scripts/check-audio.sh
fi
if [[ ${1:-} == --check ]]; then shift; exec python3 scripts/check-adapter.py "$@"; fi
if [[ ! -f artifacts/viewer/RCT3D-Viewer.dll ]]; then echo 'Run scripts/build-linux.sh first.' >&2; exit 1; fi
if [[ ${1:-} == --verify-snapshot ]]; then
    [[ $# == 2 ]] || { echo 'Usage: ./run-linux.sh --verify-snapshot directory' >&2; exit 2; }
    exec "$dotnet" artifacts/viewer/RCT3D-Viewer.dll --verify-park-snapshot "$(realpath -- "$2")" "$RCT3D_OPENRCT2_DATA"
elif [[ ${1:-} == --verify-* ]]; then
    exec "$dotnet" artifacts/viewer/RCT3D-Viewer.dll "$@"
elif [[ $# == 1 ]]; then
    export RCT3D_PARK
    RCT3D_PARK=$(realpath -- "$1")
elif [[ $# != 0 ]]; then
    echo 'Usage: ./run-linux.sh [park] | --check [--snapshot directory] [park] | --verify-snapshot directory' >&2; exit 2
fi
# GLFW stalled while presenting on Wayland during desktop checks.
# Select X11 through XWayland when DISPLAY is set.
case "${RCT3D_WINDOW_BACKEND:-x11}" in
    x11) if [[ -n ${DISPLAY:-} ]]; then export XDG_SESSION_TYPE=x11; unset WAYLAND_DISPLAY; fi ;;
    wayland) export XDG_SESSION_TYPE=wayland ;;
    auto) ;;
    *) echo 'RCT3D_WINDOW_BACKEND must be x11, wayland or auto.' >&2; exit 2 ;;
esac
# Runtime logs and ImGui state belong with generated data, not tracked source.
cd "$root/artifacts"
exec "$dotnet" "$root/artifacts/viewer/RCT3D-Viewer.dll"
