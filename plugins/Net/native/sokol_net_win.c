// sokol_net — Windows-only glue: Mbed TLS mutexes on SRW locks (MBEDTLS_THREADING_ALT), installed when the DLL
// loads, so libdatachannel's TLS and sokolnet_http_send find them in place.
#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "mbedtls/threading.h"

static void sn_mutex_init(mbedtls_threading_mutex_t* m) {
    InitializeSRWLock((PSRWLOCK)&m->srw);
    m->is_valid = 1;
}
static void sn_mutex_free(mbedtls_threading_mutex_t* m) { m->is_valid = 0; }   // SRW locks hold no resources
static int sn_mutex_lock(mbedtls_threading_mutex_t* m) {
    if (!m->is_valid) return MBEDTLS_ERR_THREADING_BAD_INPUT_DATA;
    AcquireSRWLockExclusive((PSRWLOCK)&m->srw);
    return 0;
}
static int sn_mutex_unlock(mbedtls_threading_mutex_t* m) {
    if (!m->is_valid) return MBEDTLS_ERR_THREADING_BAD_INPUT_DATA;
    ReleaseSRWLockExclusive((PSRWLOCK)&m->srw);
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE dll, DWORD reason, LPVOID reserved) {
    (void)dll; (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) mbedtls_threading_set_alt(sn_mutex_init, sn_mutex_free, sn_mutex_lock, sn_mutex_unlock);
    // No mbedtls_threading_free_alt() on detach: other threads may still be inside Mbed TLS at process exit.
    return TRUE;
}
#endif
