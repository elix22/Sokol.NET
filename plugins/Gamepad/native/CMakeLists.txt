cmake_minimum_required(VERSION 3.20)
project(sokol_gamepad C)

# sokol_gamepad — game controllers, standalone native library.
#   Android : sokol_gamepad_android.c (JNI -> com.sokol.gamepad.SokolGamepad)  -> libs/android/<abi>/<config>/libsokol_gamepad.so
#   iOS     : sokol_gamepad_apple.m   (GameController, CoreHaptics)            -> libs/ios/<target>/<config>/sokol_gamepad.framework
#   macOS   : sokol_gamepad_apple.m   (GameController, CoreHaptics)            -> libs/macos/<arch>/<config>/libsokol_gamepad.dylib
#   Windows : sokol_gamepad_windows.c (XInput; PlayStation controllers by HID) -> libs/windows/<arch>/<config>/sokol_gamepad.dll
#   Web     : sokol_gamepad_web.c     (Gamepad API via EM_JS)                  -> libs/emscripten/x86/<config>/sokol_gamepad.a
#   Linux   : sokol_gamepad_linux.c   (evdev)                                  -> libs/linux/<arch>/<config>/libsokol_gamepad.so

set(PLUGIN_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/..")   # plugins/Gamepad/
set(LIB_NAME    "sokol_gamepad")

# ── Android ───────────────────────────────────────────────────────────────────
if(ANDROID)
    add_library(${LIB_NAME} SHARED
        sokol_gamepad_android.c)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})
    target_compile_options(${LIB_NAME} PRIVATE -x c)
    target_link_libraries(${LIB_NAME} PRIVATE android log)

    # Link against the pre-built libsokol.so (for sapp_android_get_native_activity).
    if(NOT DEFINED SOKOL_LIB_DIR)
        set(SOKOL_LIB_DIR
            "${CMAKE_CURRENT_SOURCE_DIR}/../../../libs/android/${ANDROID_ABI}/release")
    endif()

    set(SOKOL_SO "${SOKOL_LIB_DIR}/libsokol.so")
    if(NOT EXISTS "${SOKOL_SO}")
        message(FATAL_ERROR
            "sokol_gamepad: libsokol.so not found at '${SOKOL_SO}'.\n"
            "Build the main sokol library first:\n"
            "  ./scripts/build-android-sokol-libraries.sh")
    endif()

    add_library(sokol SHARED IMPORTED)
    set_target_properties(sokol PROPERTIES IMPORTED_LOCATION "${SOKOL_SO}")
    target_link_libraries(${LIB_NAME} PRIVATE sokol)

    set(ANDROID_OUT "${PLUGIN_ROOT}/libs/android/${ANDROID_ABI}/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${ANDROID_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy
            "$<TARGET_FILE:${LIB_NAME}>"
            "${ANDROID_OUT}/$<TARGET_FILE_NAME:${LIB_NAME}>"
        COMMENT "Copying lib${LIB_NAME}.so → ${ANDROID_OUT}"
    )

# ── Web (Emscripten) ──────────────────────────────────────────────────────────
elseif(EMSCRIPTEN)
    add_library(${LIB_NAME} STATIC
        sokol_gamepad_web.c)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})

    set(WEB_OUT "${PLUGIN_ROOT}/libs/emscripten/x86/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${WEB_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy
            "$<TARGET_FILE:${LIB_NAME}>"
            "${WEB_OUT}/${LIB_NAME}.a"
        COMMENT "Copying ${LIB_NAME}.a → ${WEB_OUT}"
    )

# ── Windows ───────────────────────────────────────────────────────────────────
elseif(WIN32)
    add_library(${LIB_NAME} SHARED sokol_gamepad_windows.c)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})
    target_link_libraries(${LIB_NAME} PRIVATE hid setupapi)
    # MSVC exports nothing from a DLL unless told to.
    set_target_properties(${LIB_NAME} PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)

    if(CMAKE_GENERATOR_PLATFORM MATCHES "ARM64" OR CMAKE_SYSTEM_PROCESSOR MATCHES "ARM64")
        set(WIN_ARCH_DIR "arm64")
    else()
        set(WIN_ARCH_DIR "x64")
    endif()
    set(WIN_OUT "${PLUGIN_ROOT}/libs/windows/${WIN_ARCH_DIR}/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${WIN_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy
            "$<TARGET_FILE:${LIB_NAME}>"
            "${WIN_OUT}/$<TARGET_FILE_NAME:${LIB_NAME}>"
        COMMENT "Copying ${LIB_NAME}.dll → ${WIN_OUT}"
    )

# ── macOS ─────────────────────────────────────────────────────────────────────
elseif(APPLE AND NOT CMAKE_SYSTEM_NAME STREQUAL "iOS")
    add_library(${LIB_NAME} SHARED
        sokol_gamepad_apple.m)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})
    set_source_files_properties(sokol_gamepad_apple.m PROPERTIES COMPILE_OPTIONS "-x;objective-c;-fobjc-arc")
    target_link_libraries(${LIB_NAME} PRIVATE "-framework Foundation" "-framework GameController" "-framework CoreHaptics")

    if(CMAKE_OSX_ARCHITECTURES MATCHES "x86_64" OR CMAKE_SYSTEM_PROCESSOR MATCHES "x86_64")
        set(MACOS_ARCH_DIR "X64")
    else()
        set(MACOS_ARCH_DIR "arm64")
    endif()

    set(MACOS_OUT "${PLUGIN_ROOT}/libs/macos/${MACOS_ARCH_DIR}/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${MACOS_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy
            "$<TARGET_FILE:${LIB_NAME}>"
            "${MACOS_OUT}/$<TARGET_FILE_NAME:${LIB_NAME}>"
        COMMENT "Copying lib${LIB_NAME}.dylib → ${MACOS_OUT}"
    )

# ── iOS ───────────────────────────────────────────────────────────────────────
elseif(CMAKE_SYSTEM_NAME STREQUAL "iOS")
    add_library(${LIB_NAME} SHARED
        sokol_gamepad_apple.m)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})
    set_source_files_properties(sokol_gamepad_apple.m PROPERTIES COMPILE_OPTIONS "-x;objective-c;-fobjc-arc")
    target_link_libraries(${LIB_NAME} PRIVATE "-framework Foundation" "-framework GameController" "-framework CoreHaptics")

    set_target_properties(${LIB_NAME} PROPERTIES
        FRAMEWORK                        TRUE
        MACOSX_FRAMEWORK_IDENTIFIER      com.sokolnet.plugins.gamepad
        FRAMEWORK_VERSION                A
        XCODE_ATTRIBUTE_TARGETED_DEVICE_FAMILY "1,2"
    )

    if(CMAKE_OSX_SYSROOT MATCHES "iphonesimulator")
        if(CMAKE_OSX_ARCHITECTURES MATCHES "x86_64")
            set(IOS_ARCH_DIR "simulator-x64")
        else()
            set(IOS_ARCH_DIR "simulator-arm64")
        endif()
    else()
        set(IOS_ARCH_DIR "arm64")
    endif()

    set(IOS_OUT "${PLUGIN_ROOT}/libs/ios/${IOS_ARCH_DIR}/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${IOS_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy_directory
            "$<TARGET_BUNDLE_DIR:${LIB_NAME}>"
            "${IOS_OUT}/${LIB_NAME}.framework"
        COMMENT "Copying ${LIB_NAME}.framework → ${IOS_OUT}"
    )

# ── Linux ─────────────────────────────────────────────────────────────────────
elseif(CMAKE_SYSTEM_NAME STREQUAL "Linux")
    add_library(${LIB_NAME} SHARED sokol_gamepad_linux.c)
    target_include_directories(${LIB_NAME} PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})
    target_link_libraries(${LIB_NAME} PRIVATE m)

    # The folder names $(OSArch) gives
    if(CMAKE_SYSTEM_PROCESSOR MATCHES "aarch64|arm64")
        set(LINUX_ARCH_DIR "Arm64")
    else()
        set(LINUX_ARCH_DIR "X64")
    endif()
    set(LINUX_OUT "${PLUGIN_ROOT}/libs/linux/${LINUX_ARCH_DIR}/$<LOWER_CASE:$<CONFIG>>")
    add_custom_command(TARGET ${LIB_NAME} POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${LINUX_OUT}"
        COMMAND ${CMAKE_COMMAND} -E copy
            "$<TARGET_FILE:${LIB_NAME}>"
            "${LINUX_OUT}/$<TARGET_FILE_NAME:${LIB_NAME}>"
        COMMENT "Copying lib${LIB_NAME}.so → ${LINUX_OUT}"
    )
endif()
