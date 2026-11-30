#!/bin/bash
# Shared steps for the sokol_net build scripts (sourced, not run).
#   1. Mbed TLS (ext/mbedtls)              → static libs, configured with native/mbedtls_user_config.h
#   2. libdatachannel (ext/libdatachannel) → static libs (+ libjuice, usrsctp), with patches/*.patch applied
#      for the duration of the build and reverted afterwards (the submodule stays clean)
#   3. native/CMakeLists.txt               → the one shipped library (see that file)
# Build trees live outside the repo: $SOKOLNET_BUILD_DIR (default: $TMPDIR/sokol-net-build).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PLUGIN_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
REPO_ROOT="$(cd "$PLUGIN_ROOT/../.." && pwd)"
LDC_SRC="$REPO_ROOT/ext/libdatachannel"
MBED_SRC="$REPO_ROOT/ext/mbedtls"
NATIVE="$PLUGIN_ROOT/native"
BUILD_ROOT="${SOKOLNET_BUILD_DIR:-${TMPDIR:-/tmp}/sokol-net-build}"
JOBS="$( (sysctl -n hw.ncpu || nproc) 2>/dev/null || echo 4)"

# Windows (Git Bash + MSVC developer environment + Ninja, see build-windows.sh): CMake gets Windows paths,
# MSVC flags and the .lib archive names; native/ goes on the include path for threading_alt.h.
IS_WIN=0
case "${OSTYPE:-}" in msys*|cygwin*|win32*) IS_WIN=1 ;; esac
wp() { if [ "$IS_WIN" = 1 ]; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
# cmake with Git Bash's argument rewriting OFF: it turns "/Gy" into "C:/Program Files/Git/Gy" and mangles -I paths.
# Every path given to cmake is already converted by wp(). (git apply keeps the rewriting: it gets POSIX paths.)
cm() { if [ "$IS_WIN" = 1 ]; then MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' cmake "$@"; else cmake "$@"; fi; }
if [ "$IS_WIN" = 1 ]; then
    GEN=(-G Ninja)
    SECTION_FLAGS="-Gy -Gw -I$(wp "$NATIVE")"
    A_PRE=""; A_EXT=".lib"
else
    GEN=()
    SECTION_FLAGS="-ffunction-sections -fdata-sections"
    A_PRE="lib"; A_EXT=".a"
fi

for d in "$LDC_SRC/deps/libjuice/CMakeLists.txt" "$LDC_SRC/deps/usrsctp/CMakeLists.txt" "$MBED_SRC/framework/CMakeLists.txt"; do
    [ -f "$d" ] || { echo "Missing $d — run: git submodule update --init --recursive ext/libdatachannel ext/mbedtls"; exit 1; }
done

# ── patches: apply now, revert on exit ───────────────────────────────────────────────────────────────────
_SOKOLNET_PATCHED=()
apply_patches() {
    for p in "$PLUGIN_ROOT"/patches/*.patch; do
        [ -e "$p" ] || continue
        if git -C "$LDC_SRC" apply --reverse --check "$p" 2>/dev/null; then
            echo "patch already applied: $(basename "$p")"
        else
            git -C "$LDC_SRC" apply "$p"
            _SOKOLNET_PATCHED+=("$p")
            echo "patch applied: $(basename "$p")"
        fi
    done
}
revert_patches() {
    local i
    for (( i=${#_SOKOLNET_PATCHED[@]}-1; i>=0; i-- )); do
        git -C "$LDC_SRC" apply --reverse "${_SOKOLNET_PATCHED[$i]}" && echo "patch reverted: $(basename "${_SOKOLNET_PATCHED[$i]}")"
    done
    _SOKOLNET_PATCHED=()
}
trap revert_patches EXIT

# build_deps <build-dir> <extra cmake args…>   →  <build-dir>/deps/lib*.a
build_deps() {
    local B="$1"; shift
    local CFG; CFG="$(wp "$NATIVE/mbedtls_user_config.h")"
    rm -rf "$B"
    cm ${GEN[@]+"${GEN[@]}"} -S "$(wp "$MBED_SRC")" -B "$(wp "$B/mbedtls")" -DCMAKE_BUILD_TYPE=Release \
        -DCMAKE_INSTALL_PREFIX="$(wp "$B/mbedtls-install")" \
        -DMBEDTLS_USER_CONFIG_FILE="$CFG" \
        -DENABLE_TESTING=OFF -DENABLE_PROGRAMS=OFF \
        -DUSE_STATIC_MBEDTLS_LIBRARY=ON -DUSE_SHARED_MBEDTLS_LIBRARY=OFF \
        -DMBEDTLS_FATAL_WARNINGS=OFF -DCMAKE_POSITION_INDEPENDENT_CODE=ON \
        -DCMAKE_C_FLAGS="$SECTION_FLAGS" "$@"
    cm --build "$(wp "$B/mbedtls")" -j "$JOBS"
    cm --install "$(wp "$B/mbedtls")" >/dev/null

    # libdatachannel's FindMbedTLS searches pkg-config and the system include dirs, and the NDK / iOS
    # toolchains restrict find_* to their sysroot → pass the locations explicitly.
    local MB="$B/mbedtls-install" MBW; MBW="$(wp "$MB")"
    cm ${GEN[@]+"${GEN[@]}"} -S "$(wp "$LDC_SRC")" -B "$(wp "$B/ldc")" -DCMAKE_BUILD_TYPE=Release \
        -DUSE_MBEDTLS=ON -DNO_MEDIA=ON -DNO_WEBSOCKET=OFF -DNO_EXAMPLES=ON -DNO_TESTS=ON \
        -DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON \
        -DCMAKE_PROJECT_INCLUDE="$(wp "$NATIVE/ldc_project_include.cmake")" \
        -DSOKOLNET_MBEDTLS_USER_CONFIG="$CFG" \
        -DMbedTLS_INCLUDE_DIR="$MBW/include" \
        -DMbedTLS_LIBRARY="$MBW/lib/${A_PRE}mbedtls${A_EXT}" \
        -DMbedCrypto_LIBRARY="$MBW/lib/${A_PRE}mbedcrypto${A_EXT}" \
        -DMbedX509_LIBRARY="$MBW/lib/${A_PRE}mbedx509${A_EXT}" \
        -DCMAKE_POSITION_INDEPENDENT_CODE=ON \
        -DCMAKE_C_FLAGS="$SECTION_FLAGS" \
        -DCMAKE_CXX_FLAGS="$SECTION_FLAGS" "$@"
    cm --build "$(wp "$B/ldc")" --target datachannel-static -j "$JOBS"

    mkdir -p "$B/deps"
    local a
    for a in datachannel-static juice-static usrsctp; do
        local f; f="$(find "$B/ldc" -name "${A_PRE}${a}${A_EXT}" | head -1)"
        [ -n "$f" ] || { echo "Missing ${A_PRE}${a}${A_EXT} under $B/ldc"; exit 1; }
        cp "$f" "$B/deps/"
    done
    for a in mbedtls mbedx509 mbedcrypto; do cp "$MB/lib/${A_PRE}${a}${A_EXT}" "$B/deps/"; done
}

# build_plugin <build-dir> <extra cmake args…>   →  plugins/Net/libs/…
build_plugin() {
    local B="$1"; shift
    cm ${GEN[@]+"${GEN[@]}"} -S "$(wp "$NATIVE")" -B "$(wp "$B/plugin")" -DCMAKE_BUILD_TYPE=Release -DSOKOLNET_DEPS_DIR="$(wp "$B/deps")" \
        -DSOKOLNET_MBEDTLS_INCLUDE="$(wp "$B/mbedtls-install/include")" \
        -DSOKOLNET_MBEDTLS_USER_CONFIG="$(wp "$NATIVE/mbedtls_user_config.h")" \
        -DSOKOLNET_RTC_HEADER="$(wp "$LDC_SRC/include/rtc/rtc.h")" \
        -DSOKOLNET_BUILD_TEST="${SOKOLNET_BUILD_TEST:-OFF}" "$@"
    cm --build "$(wp "$B/plugin")" -j "$JOBS"
}
