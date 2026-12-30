#!/bin/bash
# Build libsokol_gamepad.so for Linux — standalone Gamepad plugin library, for the machine's own architecture.
# Output: plugins/Gamepad/libs/linux/{X64,Arm64}/release/libsokol_gamepad.so
#
# Usage: ./plugins/Gamepad/scripts/build-linux.sh

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"
BUILD_DIR="$REPO_ROOT/build-sokol-gamepad-linux"

rm -rf "$BUILD_DIR"
cmake -S "$REPO_ROOT/plugins/Gamepad/native" -B "$BUILD_DIR" -DCMAKE_BUILD_TYPE=Release
cmake --build "$BUILD_DIR"
rm -rf "$BUILD_DIR"
