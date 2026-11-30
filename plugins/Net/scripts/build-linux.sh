#!/bin/bash
# Build libsokol_net.so for Linux, for the machine's own architecture (x86_64 or aarch64; no cross build).
# Output: plugins/Net/libs/linux/<X64|Arm64>/release/libsokol_net.so
# Needs: cmake (3.20+), a C/C++ compiler (gcc or clang), git.
# Usage:  ./plugins/Net/scripts/build-linux.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
apply_patches

ARCH=$(uname -m)
echo "===== sokol_net — Linux $ARCH ====="
B="$BUILD_ROOT/linux-$ARCH"
build_deps "$B"
build_plugin "$B"
