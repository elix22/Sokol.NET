// sokol_net — WebSocket + WebRTC data channels for Sokol.NET apps (libdatachannel's C API, rtc.h,
// plus the helpers below). See plugins/Net/README.md.
#pragma once
#ifdef __cplusplus
extern "C" {
#endif

// The bundled CA certificates (Mozilla's root store, PEM, NUL-terminated). Pass it as
// rtcWsConfiguration.caCertificatePemFile to verify wss:// servers: with the Mbed TLS backend
// libdatachannel has no default roots of its own.
const char* sokolnet_ca_bundle(void);

// Plugin ABI version (bumped when this header or the patched rtc.h changes).
// 2: sokolnet_http_send.
int sokolnet_version(void);

// ── One-shot HTTP/1.1 requests (http:// and https://, TLS 1.2/1.3 via Mbed TLS) ──────────────────────────────
// Each request runs on its own thread and ends in exactly ONE callback on that thread (copy what you need and
// hand it to the app's thread). Success: error == NULL, status = the HTTP status (any code, 404 included), body =
// the decoded body (chunked bodies are joined), valid only during the callback. Failure (DNS, connect, TLS,
// certificate, timeout, malformed reply): status == 0, body == NULL, error = a message. No redirects followed;
// "Connection: close" is always sent. https:// verifies the server certificate and host name against ca_pem,
// or the bundled roots when ca_pem is NULL.
typedef void (*sokolnet_http_callback)(int id, int status, const void* body, int body_size, const char* error, void* user);

typedef struct sokolnet_http_request {
    const char* method;      // "GET", "POST", … (NULL = "GET")
    const char* url;         // http[s]://host[:port][/path?query]
    const char* headers;     // extra header lines, each ending in "\r\n" (NULL = none); Host, Connection,
                             // User-Agent and Content-Length are added
    const void* body;        // request body (copied), may be NULL
    int body_size;
    const char* ca_pem;      // PEM roots for https:// (NULL = sokolnet_ca_bundle())
    int timeout_ms;          // whole request, connect to last byte (<= 0 = 15000)
    sokolnet_http_callback callback;   // required
    void* user;
} sokolnet_http_request;

// Starts the request. Returns its id (> 0, also passed to the callback) or < 0 when it could not start
// (-1 bad arguments, -2 out of memory, -3 no thread); then no callback follows. Everything is copied.
int sokolnet_http_send(const sokolnet_http_request* req);

#ifdef __cplusplus
}
#endif
