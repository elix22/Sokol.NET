// sokol_net — Mbed TLS mutex type for Windows (MBEDTLS_THREADING_ALT, see mbedtls_user_config.h).
// Mbed TLS 3.6 has no Windows threading of its own. The mutex is a Win32 SRWLOCK (one pointer, zero-initialised);
// it is stored as a void* so this header needs no <windows.h>. The functions are in sokol_net_win.c, installed
// with mbedtls_threading_set_alt() when the DLL loads, before any other Mbed TLS call.
#pragma once
typedef struct mbedtls_threading_mutex_t {
    void* srw;        // SRWLOCK storage
    char is_valid;
} mbedtls_threading_mutex_t;
