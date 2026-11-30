#!/bin/bash
# Build sokol_net.dll for Windows (x64 or arm64) with MSVC + Ninja.
# Output: plugins/Net/libs/windows/<x64|arm64>/release/sokol_net.dll
# Run from Git Bash inside an MSVC developer environment for the TARGET architecture
# (e.g. "x64 Native Tools Command Prompt for VS 2022" → bash; arm64: vcvarsall.bat amd64_arm64), with cmake and
# ninja on PATH. CI: .github/workflows/build-net-plugin.yml (ilammy/msvc-dev-cmd).
# Usage:  ./plugins/Net/scripts/build-windows.sh [x64|arm64]   (default x64; must match the MSVC environment)
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
[ "$IS_WIN" = 1 ] || { echo "Error: run this from Git Bash on Windows"; exit 1; }
command -v cl >/dev/null || { echo "Error: no MSVC compiler (cl) on PATH — open an MSVC developer environment first"; exit 1; }
apply_patches

ARCH="${1:-x64}"
case "$ARCH" in
    x64)   ARGS=() ;;
    arm64) ARGS=( -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=ARM64 ) ;;   # cross build from an x64 host
    *) echo "Usage: $0 [x64|arm64]"; exit 1 ;;
esac
echo "===== sokol_net — Windows $ARCH ====="
B="$BUILD_ROOT/windows-$ARCH"
build_deps "$B" "${ARGS[@]}"
build_plugin "$B" "${ARGS[@]}"
