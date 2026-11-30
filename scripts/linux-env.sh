#!/usr/bin/env bash
# Shared environment for source builds and the Linux launcher.
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
dotnet=${RCT3D_DOTNET:-}
if [[ -z "$dotnet" && -x "$HOME/.local/share/rct3d/dotnet/dotnet" ]]; then dotnet="$HOME/.local/share/rct3d/dotnet/dotnet"; fi
if [[ -z "$dotnet" ]]; then dotnet=$(command -v dotnet || true); fi
if [[ -z "$dotnet" ]]; then echo 'Install .NET SDK 10 or set RCT3D_DOTNET.' >&2; exit 1; fi
export DOTNET_ROOT
DOTNET_ROOT=$(dirname -- "$(readlink -f -- "$dotnet")")
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
sysroot=${RCT3D_NATIVE_SYSROOT:-$HOME/.local/share/rct3d/native-sysroot/usr}
if [[ -d "$sysroot/lib/x86_64-linux-gnu/pkgconfig" ]]; then
    export PKG_CONFIG_PATH="$sysroot/lib/x86_64-linux-gnu/pkgconfig${PKG_CONFIG_PATH:+:$PKG_CONFIG_PATH}"
    export LD_LIBRARY_PATH="$sysroot/lib/x86_64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
fi
native_build=${RCT3D_NATIVE_BUILD:-$root/artifacts/native-unmodified}
cmake=${RCT3D_CMAKE:-$HOME/.local/share/rct3d/build-python/cmake/data/bin/cmake}
if [[ ! -x "$cmake" ]]; then cmake=$(command -v cmake || true); fi
