// sokol_net — smoke test of sokolnet_http_send against real servers (CI: Linux x64/arm64, Windows x64).
// Exit 0 = pass. Needs internet access.
#include <stdio.h>
#include <string.h>
#include "sokol_net.h"
#if defined(_WIN32)
#include <windows.h>
static void sleep_ms(int ms) { Sleep((DWORD)ms); }
#else
#include <unistd.h>
static void sleep_ms(int ms) { usleep((useconds_t)ms * 1000); }
#endif

typedef struct { volatile int done; int status; int size; char error[512]; } result;

static void on_done(int id, int status, const void* body, int size, const char* error, void* user) {
    (void)id; (void)body;
    result* r = (result*)user;
    r->status = status;
    r->size = size;
    snprintf(r->error, sizeof r->error, "%s", error ? error : "");
    r->done = 1;
}

static int get(const char* url, result* r) {
    memset(r, 0, sizeof *r);
    sokolnet_http_request q;
    memset(&q, 0, sizeof q);
    q.url = url;
    q.timeout_ms = 15000;
    q.callback = on_done;
    q.user = r;
    int id = sokolnet_http_send(&q);
    if (id <= 0) { printf("FAIL %s: did not start (%d)\n", url, id); return 0; }
    for (int i = 0; i < 400 && !r->done; i++) sleep_ms(50);
    if (!r->done) { printf("FAIL %s: no callback within 20 s\n", url); return 0; }
    printf("%s -> status %d, %d bytes%s%s\n", url, r->status, r->size, r->error[0] ? ", error: " : "", r->error);
    return 1;
}

int main(void) {
    int ok = 1;
    result r;
    printf("sokolnet_version %d\n", sokolnet_version());
    if (sokolnet_version() < 2) { printf("FAIL: version < 2\n"); ok = 0; }

    if (!get("https://www.google.com/", &r) || r.status != 200 || r.size < 1000) { printf("FAIL: https GET\n"); ok = 0; }
    if (!get("https://no-such-host.invalid/", &r) || r.status != 0 || !strstr(r.error, "resolve")) { printf("FAIL: unknown host\n"); ok = 0; }
    if (!get("https://expired.badssl.com/", &r)) ok = 0;
    else if (r.status != 0) { printf("FAIL: an expired certificate was accepted\n"); ok = 0; }
    else if (!strstr(r.error, "certificate rejected")) printf("WARNING: expired.badssl.com did not answer (%s) - rejection not checked\n", r.error);

    printf(ok ? "PASS\n" : "FAILED\n");
    return ok ? 0 : 1;
}
