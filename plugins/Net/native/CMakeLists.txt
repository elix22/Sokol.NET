cmake_minimum_required(VERSION 3.20)
project(sokol_net C CXX)

# sokol_net — WebSocket (ws/wss) + WebRTC data channels for Sokol.NET apps.
# Final link stage: one self-contained library from the static archives the build scripts produce
# (libdatachannel + libjuice + usrsctp + Mbed TLS, see scripts/common.sh) plus sokol_net.c and the
# bundled CA certificates. Exports only libdatachannel's C API (rtc*) and sokolnet_*.
#   Android : libs/android/<abi>/release/libsokol_net.so    (16 KB aligned on 64-bit ABIs)
#   iOS     : libs/ios/<target>/release/sokol_net.framework
#   macOS   : libs/macos/<arch>/release/libsokol_net.dylib
#   Linux   : libs/linux/<X64|Arm64>/release/libsokol_net.so
#   Windows : libs/windows/<x64|arm64>/release/sokol_net.dll   (MSVC + Ninja, see scripts/build-windows.sh)
#
# Required: -DSOKOLNET_DEPS_DIR=<dir with libdatachannel-static.a libjuice-static.a libusrsctp.a
#           libmbedtls.a libmbedx509.a libmbedcrypto.a>  (MSVC: datachannel-static.lib … mbedcrypto.lib)
#           -DSOKOLNET_MBEDTLS_INCLUDE=<Mbed TLS include dir> -DSOKOLNET_MBEDTLS_USER_CONFIG=<native/mbedtls_user_config.h>
#           (sokol_net_http.c uses Mbed TLS directly and must see the configuration the libraries were built with)

set(PLUGIN_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/..")   # plugins/Net/
set(LIB_NAME    "sokol_net")

if(NOT SOKOLNET_DEPS_DIR)
    message(FATAL_ERROR "sokol_net: set SOKOLNET_DEPS_DIR (run plugins/Net/scripts/build-<platform>.sh)")
endif()
set(D "${SOKOLNET_DEPS_DIR}")
# Static archive names: libX.a with GCC / Clang, X.lib with MSVC.
foreach(lib datachannel-static juice-static usrsctp mbedtls mbedx509 mbedcrypto)
    if(MSVC)
        set(_f "${D}/${lib}.lib")
    else()
        set(_f "${D}/lib${lib}.a")
    endif()
    if(NOT EXISTS "${_f}")
        message(FATAL_ERROR "sokol_net: missing ${_f}")
    endif()
    string(REPLACE "-" "_" _v "${lib}")
    set(LIB_${_v} "${_f}")
endforeach()

# ── The CA bundle, embedded as a NUL-terminated byte array (portable: no string-literal size limits) ─────
set(CA_PEM "${PLUGIN_ROOT}/certs/cacert.pem")
set(CA_C   "${CMAKE_CURRENT_BINARY_DIR}/sokol_net_cacert.c")
file(READ "${CA_PEM}" CA_HEX HEX)
string(REGEX REPLACE "([0-9a-f][0-9a-f])" "0x\\1," CA_HEX "${CA_HEX}")
file(WRITE "${CA_C}" "const unsigned char g_sokol_net_cacert[] = {${CA_HEX}0x00};\n")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${CA_PEM}")

if(NOT SOKOLNET_MBEDTLS_INCLUDE OR NOT SOKOLNET_MBEDTLS_USER_CONFIG)
    message(FATAL_ERROR "sokol_net: set SOKOLNET_MBEDTLS_INCLUDE and SOKOLNET_MBEDTLS_USER_CONFIG")
endif()

add_library(${LIB_NAME} SHARED sokol_net.c sokol_net_http.c sokol_net_win.c "${CA_C}")
target_include_directories(${LIB_NAME} PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}" "${SOKOLNET_MBEDTLS_INCLUDE}")
target_compile_definitions(${LIB_NAME} PRIVATE MBEDTLS_USER_CONFIG_FILE="${SOKOLNET_MBEDTLS_USER_CONFIG}")
set_target_properties(${LIB_NAME} PROPERTIES LINKER_LANGUAGE CXX)   # pulls in the C++ runtime libdatachannel needs

# Optional smoke test (CI): sokol_net_test, linked against the library, run from the build directory.
option(SOKOLNET_BUILD_TEST "Build the sokol_net_test smoke test" OFF)
if(SOKOLNET_BUILD_TEST)
    add_executable(sokol_net_test test/sokol_net_test.c)
    target_include_directories(sokol_net_test PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    target_link_libraries(sokol_net_test PRIVATE ${LIB_NAME})
endif()

# Order matters for static archives: each library before the ones it depends on.
set(DEPS "${LIB_juice_static}" "${LIB_usrsctp}" "${LIB_mbedtls}" "${LIB_mbedx509}" "${LIB_mbedcrypto}")

if(ANDROID)
    target_link_libraries(${LIB_NAME} PRIVATE
        "-Wl,--whole-archive" "${LIB_datachannel_static}" "-Wl,--no-whole-archive"
        ${DEPS} log
        "-Wl,--version-script=${CMAKE_CURRENT_SOURCE_DIR}/exports.map"
        "-Wl,--gc-sections")
    if(ANDROID_ABI STREQUAL "arm64-v8a" OR ANDROID_ABI STREQUAL "x86_64")
        target_link_options(${LIB_NAME} PRIVATE "-Wl,-z,max-page-size=16384")   # Google Play: 16 KB pages
    endif()
    set(OUT_DIR "${PLUGIN_ROOT}/libs/android/${ANDROID_ABI}/release")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${OUT_DIR}"
        COMMAND ${CMAKE_STRIP} --strip-unneeded "$<TARGET_FILE:${LIB_NAME}>" -o "${OUT_DIR}/lib${LIB_NAME}.so"
        COMMENT "lib${LIB_NAME}.so → ${OUT_DIR}")

elseif(APPLE)
    target_link_libraries(${LIB_NAME} PRIVATE
        "-Wl,-force_load,${LIB_datachannel_static}"
        ${DEPS}
        "-Wl,-exported_symbols_list,${CMAKE_CURRENT_SOURCE_DIR}/exports.txt"
        "-Wl,-dead_strip")

    if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
        set_target_properties(${LIB_NAME} PROPERTIES
            FRAMEWORK                   TRUE
            FRAMEWORK_VERSION           A
            MACOSX_FRAMEWORK_IDENTIFIER com.sokolnet.plugins.net
            MACOSX_FRAMEWORK_SHORT_VERSION_STRING "1.0"
            MACOSX_FRAMEWORK_BUNDLE_VERSION       "1"
            INSTALL_NAME_DIR            "@rpath")
        # CMake resolves "iphonesimulator" to the SDK path (…/iPhoneSimulator.sdk) with the Makefile generator → compare lower-case.
        string(TOLOWER "${CMAKE_OSX_SYSROOT}" SYSROOT_LC)
        if(SYSROOT_LC MATCHES "iphonesimulator")
            if(CMAKE_OSX_ARCHITECTURES MATCHES "x86_64")
                set(ARCH_DIR "simulator-x64")
            else()
                set(ARCH_DIR "simulator-arm64")
            endif()
        else()
            set(ARCH_DIR "arm64")
        endif()
        set(OUT_DIR "${PLUGIN_ROOT}/libs/ios/${ARCH_DIR}/release")
        add_custom_command(TARGET ${LIB_NAME} POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E rm -rf "${OUT_DIR}/${LIB_NAME}.framework"
            COMMAND ${CMAKE_COMMAND} -E make_directory "${OUT_DIR}"
            COMMAND ${CMAKE_COMMAND} -E copy_directory "$<TARGET_BUNDLE_DIR:${LIB_NAME}>" "${OUT_DIR}/${LIB_NAME}.framework"
            COMMAND strip -x "${OUT_DIR}/${LIB_NAME}.framework/${LIB_NAME}"
            COMMENT "${LIB_NAME}.framework → ${OUT_DIR}")
    else()
        set_target_properties(${LIB_NAME} PROPERTIES INSTALL_NAME_DIR "@rpath")
        if(CMAKE_OSX_ARCHITECTURES MATCHES "x86_64")
            set(ARCH_DIR "X64")
        else()
            set(ARCH_DIR "arm64")
        endif()
        set(OUT_DIR "${PLUGIN_ROOT}/libs/macos/${ARCH_DIR}/release")
        add_custom_command(TARGET ${LIB_NAME} POST_BUILD
            COMMAND ${CMAKE_COMMAND} -E make_directory "${OUT_DIR}"
            COMMAND ${CMAKE_COMMAND} -E copy "$<TARGET_FILE:${LIB_NAME}>" "${OUT_DIR}/lib${LIB_NAME}.dylib"
            COMMAND strip -x "${OUT_DIR}/lib${LIB_NAME}.dylib"
            COMMAND codesign -f -s - "${OUT_DIR}/lib${LIB_NAME}.dylib"
            COMMENT "lib${LIB_NAME}.dylib → ${OUT_DIR}")
    endif()

elseif(CMAKE_SYSTEM_NAME STREQUAL "Linux")
    # libstdc++ / libgcc linked in statically and hidden by the version script: the .so needs only glibc
    # (built on Ubuntu 22.04 in CI → glibc 2.35 and newer).
    find_package(Threads REQUIRED)
    target_link_libraries(${LIB_NAME} PRIVATE
        "-Wl,--whole-archive" "${LIB_datachannel_static}" "-Wl,--no-whole-archive"
        ${DEPS} Threads::Threads
        "-static-libstdc++" "-static-libgcc"
        "-Wl,--version-script=${CMAKE_CURRENT_SOURCE_DIR}/exports.map"
        "-Wl,--gc-sections" "-Wl,-z,noexecstack")
    if(CMAKE_SYSTEM_PROCESSOR MATCHES "aarch64|arm64|ARM64")
        set(ARCH_DIR "Arm64")   # = $(OSArch) on an arm64 Linux host (case matters on Linux)
    else()
        set(ARCH_DIR "X64")
    endif()
    set(OUT_DIR "${PLUGIN_ROOT}/libs/linux/${ARCH_DIR}/release")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${OUT_DIR}"
        COMMAND ${CMAKE_STRIP} --strip-unneeded "$<TARGET_FILE:${LIB_NAME}>" -o "${OUT_DIR}/lib${LIB_NAME}.so"
        COMMENT "lib${LIB_NAME}.so → ${OUT_DIR}")

elseif(WIN32)
    # Exports = a .def file: every RTC_C_EXPORT function of rtc.h outside the RTC_ENABLE_MEDIA block (this build
    # is NO_MEDIA) + sokolnet_*. Listing them also pulls them out of the static libdatachannel (no whole-archive).
    # CI checks the result exports the same names as the Android library.
    if(NOT SOKOLNET_RTC_HEADER)
        message(FATAL_ERROR "sokol_net: set SOKOLNET_RTC_HEADER (ext/libdatachannel/include/rtc/rtc.h)")
    endif()
    file(STRINGS "${SOKOLNET_RTC_HEADER}" RTC_LINES)
    set(DEF_TEXT "LIBRARY sokol_net\nEXPORTS\n")
    set(IN_MEDIA FALSE)
    foreach(line IN LISTS RTC_LINES)
        if(line MATCHES "^#if RTC_ENABLE_MEDIA")
            set(IN_MEDIA TRUE)
        elseif(IN_MEDIA AND line MATCHES "^#endif")
            set(IN_MEDIA FALSE)
        elseif(NOT IN_MEDIA AND line MATCHES "RTC_C_EXPORT .*[ *](rtc[A-Za-z0-9_]+)[ \t]*\\(")
            string(APPEND DEF_TEXT "    ${CMAKE_MATCH_1}\n")
        endif()
    endforeach()
    string(APPEND DEF_TEXT "    sokolnet_ca_bundle\n    sokolnet_version\n    sokolnet_http_send\n")
    file(WRITE "${CMAKE_CURRENT_BINARY_DIR}/sokol_net.def" "${DEF_TEXT}")
    target_sources(${LIB_NAME} PRIVATE "${CMAKE_CURRENT_BINARY_DIR}/sokol_net.def")

    target_link_libraries(${LIB_NAME} PRIVATE "${LIB_datachannel_static}" ${DEPS} ws2_32 iphlpapi bcrypt)
    if(CMAKE_GENERATOR_PLATFORM MATCHES "ARM64" OR CMAKE_SYSTEM_PROCESSOR MATCHES "ARM64|arm64|aarch64")
        set(ARCH_DIR "arm64")
    else()
        set(ARCH_DIR "x64")      # = Sokol.NET's libs/windows/x64
    endif()
    set(OUT_DIR "${PLUGIN_ROOT}/libs/windows/${ARCH_DIR}/release")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${OUT_DIR}"
        COMMAND ${CMAKE_COMMAND} -E copy "$<TARGET_FILE:${LIB_NAME}>" "${OUT_DIR}/${LIB_NAME}.dll"
        COMMENT "${LIB_NAME}.dll → ${OUT_DIR}")

else()
    message(FATAL_ERROR "sokol_net: ${CMAKE_SYSTEM_NAME} is not supported yet")
endif()
