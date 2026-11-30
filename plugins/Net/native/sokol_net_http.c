// sokol_net — one-shot HTTP/1.1 requests over plain TCP or TLS (Mbed TLS, the same build libdatachannel uses).
// Each request runs on its own detached thread and ends in exactly one callback on that thread.
// Why here: .NET's HttpClient cannot do TLS under NativeAOT on Android (its crypto aborts the process), and the
// library already carries Mbed TLS and the bundled CA roots.
#include "sokol_net.h"

#include <errno.h>
#include <fcntl.h>
#include <netdb.h>
#include <poll.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <time.h>
#include <unistd.h>

#include "mbedtls/ctr_drbg.h"
#include "mbedtls/entropy.h"
#include "mbedtls/error.h"
#include "mbedtls/net_sockets.h"
#include "mbedtls/ssl.h"
#include "mbedtls/x509_crt.h"
#include "psa/crypto.h"

#if defined(MSG_NOSIGNAL)
#define SN_SEND_FLAGS MSG_NOSIGNAL
#else
#define SN_SEND_FLAGS 0
#endif

#define SN_MAX_RESPONSE (32 * 1024 * 1024)
#define SN_DEFAULT_TIMEOUT_MS 15000

extern const unsigned char g_sokol_net_cacert[];

typedef struct {
    int id;
    char* method;
    char* url;
    char* headers;
    unsigned char* body;
    int body_size;
    char* ca_pem;
    int timeout_ms;
    sokolnet_http_callback callback;
    void* user;
    // parsed URL
    int tls;
    char host[256];
    char port[8];
    const char* path;
    // connection
    int fd;
    struct timespec deadline;
    char error[256];
} sn_req;

typedef struct {
    unsigned char* data;
    size_t len, cap;
} sn_buf;

static atomic_int g_next_id = 1;

// ── the bundled roots, parsed once ──────────────────────────────────────────────────────────────────────────
static pthread_once_t g_once = PTHREAD_ONCE_INIT;
static mbedtls_x509_crt g_bundle;
static int g_bundle_ok;

static void sn_init_once(void) {
    psa_crypto_init();   // TLS 1.3 needs PSA; idempotent if libdatachannel already did it
    mbedtls_x509_crt_init(&g_bundle);
    const char* pem = (const char*)g_sokol_net_cacert;
    mbedtls_x509_crt_parse(&g_bundle, (const unsigned char*)pem, strlen(pem) + 1);
    g_bundle_ok = g_bundle.version != 0;   // at least one certificate parsed
}

// ── helpers ─────────────────────────────────────────────────────────────────────────────────────────────────
static char* sn_strdup(const char* s) {
    if (!s) return NULL;
    size_t n = strlen(s) + 1;
    char* d = (char*)malloc(n);
    if (d) memcpy(d, s, n);
    return d;
}

static int sn_ms_left(const sn_req* r) {
    struct timespec now;
    clock_gettime(CLOCK_MONOTONIC, &now);
    long long ms = (long long)(r->deadline.tv_sec - now.tv_sec) * 1000 + (r->deadline.tv_nsec - now.tv_nsec) / 1000000;
    return ms < 0 ? 0 : (ms > 0x7fffffff ? 0x7fffffff : (int)ms);
}

static int sn_fail(sn_req* r, const char* fmt, const char* detail) {
    snprintf(r->error, sizeof r->error, fmt, detail ? detail : "");
    return -1;
}

static int sn_buf_add(sn_buf* b, const void* p, size_t n) {
    if (b->len + n > SN_MAX_RESPONSE) return -1;
    if (b->len + n + 1 > b->cap) {
        size_t cap = b->cap ? b->cap : 4096;
        while (cap < b->len + n + 1) cap *= 2;
        unsigned char* d = (unsigned char*)realloc(b->data, cap);
        if (!d) return -1;
        b->data = d;
        b->cap = cap;
    }
    memcpy(b->data + b->len, p, n);
    b->len += n;
    b->data[b->len] = 0;
    return 0;
}

// http[s]://host[:port][/path]  (IPv6 literals in brackets)
static int sn_parse_url(sn_req* r) {
    const char* u = r->url;
    if (strncasecmp(u, "https://", 8) == 0) { r->tls = 1; u += 8; }
    else if (strncasecmp(u, "http://", 7) == 0) { r->tls = 0; u += 7; }
    else return sn_fail(r, "unsupported URL scheme: %s", r->url);

    const char* host_end;
    const char* host = u;
    if (*u == '[') {
        host = u + 1;
        host_end = strchr(host, ']');
        if (!host_end) return sn_fail(r, "bad URL: %s", r->url);
        u = host_end + 1;
    } else {
        host_end = u + strcspn(u, ":/?#");
        u = host_end;
    }
    size_t hl = (size_t)(host_end - host);
    if (hl == 0 || hl >= sizeof r->host) return sn_fail(r, "bad URL host: %s", r->url);
    memcpy(r->host, host, hl);
    r->host[hl] = 0;

    strcpy(r->port, r->tls ? "443" : "80");
    if (*u == ':') {
        u++;
        size_t pl = strspn(u, "0123456789");
        if (pl == 0 || pl >= sizeof r->port) return sn_fail(r, "bad URL port: %s", r->url);
        memcpy(r->port, u, pl);
        r->port[pl] = 0;
        u += pl;
    }
    r->path = (*u == '/' || *u == '?') ? u : "/";
    return 0;
}

// Non-blocking connect with the request's deadline, then back to blocking with per-call timeouts.
static int sn_connect(sn_req* r) {
    struct addrinfo hints = {0}, *res = NULL;
    hints.ai_family = AF_UNSPEC;
    hints.ai_socktype = SOCK_STREAM;
    int gai = getaddrinfo(r->host, r->port, &hints, &res);
    if (gai != 0) return sn_fail(r, "cannot resolve host: %s", gai_strerror(gai));

    int fd = -1, left = 0;
    for (struct addrinfo* a = res; a; a = a->ai_next) left++;
    for (struct addrinfo* a = res; a && fd < 0; a = a->ai_next, left--) {
        // share the time left between the addresses still to try (a dead IPv6 route must not eat it all)
        int budget = sn_ms_left(r) / left;
        if (budget < 2000) budget = sn_ms_left(r);
        fd = socket(a->ai_family, a->ai_socktype, a->ai_protocol);
        if (fd < 0) continue;
#if defined(SO_NOSIGPIPE)
        int one = 1;
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &one, sizeof one);
#endif
        int fl = fcntl(fd, F_GETFL, 0);
        fcntl(fd, F_SETFL, fl | O_NONBLOCK);
        int c = connect(fd, a->ai_addr, a->ai_addrlen);
        if (c != 0 && errno == EINPROGRESS) {
            struct pollfd p = { fd, POLLOUT, 0 };
            int pr;
            do { pr = poll(&p, 1, budget); } while (pr < 0 && errno == EINTR);
            int err = 0;
            socklen_t el = sizeof err;
            if (pr == 1 && getsockopt(fd, SOL_SOCKET, SO_ERROR, &err, &el) == 0 && err == 0) c = 0;
            else errno = pr == 0 ? ETIMEDOUT : (err ? err : errno);
        }
        if (c != 0) {
            snprintf(r->error, sizeof r->error, "cannot connect to %s:%s: %s", r->host, r->port, strerror(errno));
            close(fd);
            fd = -1;
            continue;
        }
        fcntl(fd, F_SETFL, fl);
    }
    freeaddrinfo(res);
    if (fd < 0) return -1;
    r->fd = fd;
    return 0;
}

static void sn_set_timeouts(sn_req* r) {
    int ms = sn_ms_left(r);
    if (ms < 1) ms = 1;
    struct timeval tv = { ms / 1000, (ms % 1000) * 1000 };
    setsockopt(r->fd, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof tv);
    setsockopt(r->fd, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof tv);
}

// Plain socket I/O: > 0 bytes, 0 = closed, < 0 = error (r->error set).
static int sn_raw_send(sn_req* r, const unsigned char* p, size_t n) {
    while (n > 0) {
        sn_set_timeouts(r);
        ssize_t s = send(r->fd, p, n, SN_SEND_FLAGS);
        if (s < 0 && errno == EINTR) continue;
        if (s <= 0) return sn_fail(r, "send failed: %s", strerror(errno));
        p += s;
        n -= (size_t)s;
    }
    return 0;
}

static int sn_raw_recv(sn_req* r, unsigned char* p, size_t n) {
    for (;;) {
        sn_set_timeouts(r);
        ssize_t s = recv(r->fd, p, n, 0);
        if (s < 0 && errno == EINTR) continue;
        if (s < 0) return sn_fail(r, "receive failed: %s", (errno == EAGAIN || errno == EWOULDBLOCK) ? "timed out" : strerror(errno));
        return (int)s;
    }
}

// Mbed TLS BIO callbacks over the same socket.
static int sn_bio_send(void* ctx, const unsigned char* p, size_t n) {
    sn_req* r = (sn_req*)ctx;
    sn_set_timeouts(r);
    ssize_t s = send(r->fd, p, n, SN_SEND_FLAGS);
    if (s >= 0) return (int)s;
    if (errno == EINTR) return MBEDTLS_ERR_SSL_WANT_WRITE;
    if (errno == EAGAIN || errno == EWOULDBLOCK) return MBEDTLS_ERR_SSL_TIMEOUT;
    return MBEDTLS_ERR_NET_SEND_FAILED;
}

static int sn_bio_recv(void* ctx, unsigned char* p, size_t n) {
    sn_req* r = (sn_req*)ctx;
    sn_set_timeouts(r);
    ssize_t s = recv(r->fd, p, n, 0);
    if (s >= 0) return (int)s;
    if (errno == EINTR) return MBEDTLS_ERR_SSL_WANT_READ;
    if (errno == EAGAIN || errno == EWOULDBLOCK) return MBEDTLS_ERR_SSL_TIMEOUT;
    return MBEDTLS_ERR_NET_RECV_FAILED;
}

static int sn_tls_fail(sn_req* r, const char* what, int code) {
    char msg[160];
    mbedtls_strerror(code, msg, sizeof msg);
    snprintf(r->error, sizeof r->error, "%s: %s (-0x%04x)", what, msg, (unsigned)-code);
    return -1;
}

// ── response parsing ────────────────────────────────────────────────────────────────────────────────────────
typedef struct {
    int status;
    size_t header_len;      // bytes up to and including the blank line; 0 = not complete yet
    long long content_length;
    int chunked;
} sn_head;

static const char* sn_find_header(const char* head, size_t len, const char* name) {
    size_t nl = strlen(name);
    const char* p = memchr(head, '\n', len);   // skip the status line
    const char* end = head + len;
    while (p && p + 1 < end) {
        p++;
        if ((size_t)(end - p) > nl && strncasecmp(p, name, nl) == 0 && p[nl] == ':') {
            p += nl + 1;
            while (*p == ' ' || *p == '\t') p++;
            return p;
        }
        p = memchr(p, '\n', (size_t)(end - p));
    }
    return NULL;
}

static void sn_parse_head(const sn_buf* b, sn_head* h) {
    if (h->header_len) return;
    const char* s = (const char*)b->data;
    const char* e = s ? strstr(s, "\r\n\r\n") : NULL;
    if (!e) return;
    h->header_len = (size_t)(e - s) + 4;
    h->status = 0;
    if (strncmp(s, "HTTP/1.", 7) == 0 && strlen(s) > 12) h->status = atoi(s + 9);
    const char* cl = sn_find_header(s, h->header_len, "Content-Length");
    h->content_length = cl ? atoll(cl) : -1;
    const char* te = sn_find_header(s, h->header_len, "Transfer-Encoding");
    h->chunked = te && strncasecmp(te, "chunked", 7) == 0;
}

// Decodes a chunked body in place. 1 = complete, 0 = needs more bytes, -1 = malformed.
static int sn_dechunk(const unsigned char* in, size_t len, sn_buf* out) {
    size_t i = 0;
    out->len = 0;
    for (;;) {
        const unsigned char* nl = memchr(in + i, '\n', len - i);
        if (!nl) return 0;
        char* endp;
        unsigned long long n = strtoull((const char*)in + i, &endp, 16);
        if (endp == (const char*)in + i) return -1;
        i = (size_t)(nl - in) + 1;
        if (n == 0) return 1;   // trailers are ignored
        if (n > SN_MAX_RESPONSE || len - i < n + 2) return 0;
        if (sn_buf_add(out, in + i, (size_t)n) != 0) return -1;
        i += (size_t)n + 2;     // data + CRLF
    }
}

// ── one request ─────────────────────────────────────────────────────────────────────────────────────────────
static void sn_run(sn_req* r) {
    sn_buf req = {0}, resp = {0}, body = {0};
    sn_head head = {0};
    int status = 0, done = 0, have_tls = 0;
    mbedtls_ssl_context ssl;
    mbedtls_ssl_config conf;
    mbedtls_entropy_context entropy;
    mbedtls_ctr_drbg_context drbg;
    mbedtls_x509_crt own_ca;
    mbedtls_x509_crt* ca = &g_bundle;
    r->fd = -1;

    clock_gettime(CLOCK_MONOTONIC, &r->deadline);
    r->deadline.tv_sec += r->timeout_ms / 1000;
    r->deadline.tv_nsec += (long)(r->timeout_ms % 1000) * 1000000;
    if (r->deadline.tv_nsec >= 1000000000) { r->deadline.tv_sec++; r->deadline.tv_nsec -= 1000000000; }

    if (sn_parse_url(r) != 0) goto finish;
    pthread_once(&g_once, sn_init_once);

    // the request bytes
    {
        char line[1024];
        int is_default_port = strcmp(r->port, r->tls ? "443" : "80") == 0;
        int bracket = strchr(r->host, ':') != NULL;   // IPv6 literal
        snprintf(line, sizeof line, "%s %s HTTP/1.1\r\nHost: %s%s%s%s%s\r\nConnection: close\r\nUser-Agent: sokol_net\r\n",
                 r->method, r->path, bracket ? "[" : "", r->host, bracket ? "]" : "", is_default_port ? "" : ":", is_default_port ? "" : r->port);
        if (sn_buf_add(&req, line, strlen(line)) != 0) { sn_fail(r, "out of memory%s", ""); goto finish; }
        if (r->headers && sn_buf_add(&req, r->headers, strlen(r->headers)) != 0) { sn_fail(r, "out of memory%s", ""); goto finish; }
        if (r->body_size > 0 || strcasecmp(r->method, "POST") == 0 || strcasecmp(r->method, "PUT") == 0 || strcasecmp(r->method, "PATCH") == 0) {
            snprintf(line, sizeof line, "Content-Length: %d\r\n", r->body_size);
            sn_buf_add(&req, line, strlen(line));
        }
        sn_buf_add(&req, "\r\n", 2);
        if (r->body_size > 0 && sn_buf_add(&req, r->body, (size_t)r->body_size) != 0) { sn_fail(r, "out of memory%s", ""); goto finish; }
    }

    if (sn_connect(r) != 0) goto finish;

    if (r->tls) {
        mbedtls_ssl_init(&ssl);
        mbedtls_ssl_config_init(&conf);
        mbedtls_entropy_init(&entropy);
        mbedtls_ctr_drbg_init(&drbg);
        mbedtls_x509_crt_init(&own_ca);
        have_tls = 1;

        if (r->ca_pem) {
            if (mbedtls_x509_crt_parse(&own_ca, (const unsigned char*)r->ca_pem, strlen(r->ca_pem) + 1) < 0 || own_ca.version == 0) {
                sn_fail(r, "cannot parse the CA certificates%s", "");
                goto finish;
            }
            ca = &own_ca;
        } else if (!g_bundle_ok) {
            sn_fail(r, "the bundled CA certificates did not parse%s", "");
            goto finish;
        }
        int rc;
        const char* pers = "sokol_net_http";
        if ((rc = mbedtls_ctr_drbg_seed(&drbg, mbedtls_entropy_func, &entropy, (const unsigned char*)pers, strlen(pers))) != 0) { sn_tls_fail(r, "random seed", rc); goto finish; }
        if ((rc = mbedtls_ssl_config_defaults(&conf, MBEDTLS_SSL_IS_CLIENT, MBEDTLS_SSL_TRANSPORT_STREAM, MBEDTLS_SSL_PRESET_DEFAULT)) != 0) { sn_tls_fail(r, "TLS config", rc); goto finish; }
        mbedtls_ssl_conf_authmode(&conf, MBEDTLS_SSL_VERIFY_REQUIRED);
        mbedtls_ssl_conf_ca_chain(&conf, ca, NULL);
        mbedtls_ssl_conf_rng(&conf, mbedtls_ctr_drbg_random, &drbg);
        if ((rc = mbedtls_ssl_setup(&ssl, &conf)) != 0) { sn_tls_fail(r, "TLS setup", rc); goto finish; }
        if ((rc = mbedtls_ssl_set_hostname(&ssl, r->host)) != 0) { sn_tls_fail(r, "TLS hostname", rc); goto finish; }
        mbedtls_ssl_set_bio(&ssl, r, sn_bio_send, sn_bio_recv, NULL);

        while ((rc = mbedtls_ssl_handshake(&ssl)) != 0) {
            if (rc == MBEDTLS_ERR_SSL_WANT_READ || rc == MBEDTLS_ERR_SSL_WANT_WRITE) {
                if (sn_ms_left(r) > 0) continue;
                rc = MBEDTLS_ERR_SSL_TIMEOUT;
            }
            if (rc == MBEDTLS_ERR_X509_CERT_VERIFY_FAILED) {
                char info[200];
                mbedtls_x509_crt_verify_info(info, sizeof info, "", mbedtls_ssl_get_verify_result(&ssl));
                for (char* c = info; *c; c++) if (*c == '\n') *c = ' ';
                sn_fail(r, "certificate rejected: %s", info);
            } else {
                sn_tls_fail(r, "TLS handshake", rc);
            }
            goto finish;
        }
        size_t off = 0;
        while (off < req.len) {
            rc = mbedtls_ssl_write(&ssl, req.data + off, req.len - off);
            if (rc == MBEDTLS_ERR_SSL_WANT_READ || rc == MBEDTLS_ERR_SSL_WANT_WRITE) { if (sn_ms_left(r) > 0) continue; rc = MBEDTLS_ERR_SSL_TIMEOUT; }
            if (rc < 0) { sn_tls_fail(r, "TLS write", rc); goto finish; }
            off += (size_t)rc;
        }
    } else if (sn_raw_send(r, req.data, req.len) != 0) {
        goto finish;
    }

    // read until the response is complete or the server closes
    for (;;) {
        unsigned char chunk[16384];
        int n;
        if (r->tls) {
            n = mbedtls_ssl_read(&ssl, chunk, sizeof chunk);
            if (n == MBEDTLS_ERR_SSL_WANT_READ || n == MBEDTLS_ERR_SSL_WANT_WRITE
#if defined(MBEDTLS_ERR_SSL_RECEIVED_NEW_SESSION_TICKET)
                || n == MBEDTLS_ERR_SSL_RECEIVED_NEW_SESSION_TICKET
#endif
            ) {
                if (sn_ms_left(r) > 0) continue;
                n = MBEDTLS_ERR_SSL_TIMEOUT;
            }
            if (n == MBEDTLS_ERR_SSL_PEER_CLOSE_NOTIFY) n = 0;
            if (n < 0) {
                // a server that closes without close_notify after a complete response is common
                if (n == MBEDTLS_ERR_NET_CONN_RESET || n == MBEDTLS_ERR_NET_RECV_FAILED) n = 0;
                else { sn_tls_fail(r, "TLS read", n); goto finish; }
            }
        } else {
            n = sn_raw_recv(r, chunk, sizeof chunk);
            if (n < 0) goto finish;
        }
        if (n > 0 && sn_buf_add(&resp, chunk, (size_t)n) != 0) { sn_fail(r, "response too large%s", ""); goto finish; }

        sn_parse_head(&resp, &head);
        if (head.header_len) {
            const unsigned char* b = resp.data + head.header_len;
            size_t bl = resp.len - head.header_len;
            if (head.chunked) {
                int d = sn_dechunk(b, bl, &body);
                if (d < 0) { sn_fail(r, "malformed chunked response%s", ""); goto finish; }
                if (d == 1) { done = 1; break; }
            } else if (head.content_length >= 0 && (long long)bl >= head.content_length) {
                body.len = 0;
                sn_buf_add(&body, b, (size_t)head.content_length);
                done = 1;
                break;
            }
        }
        if (n == 0) {   // closed by the server
            if (head.header_len && !head.chunked && head.content_length < 0) {
                body.len = 0;
                sn_buf_add(&body, resp.data + head.header_len, resp.len - head.header_len);
                done = 1;
            } else {
                sn_fail(r, head.header_len ? "connection closed before the response ended%s" : "connection closed without a response%s", "");
            }
            break;
        }
    }
    if (done) {
        status = head.status;
        if (status == 0) { done = 0; sn_fail(r, "not an HTTP response%s", ""); }
    }

finish:
    if (have_tls) {
        if (done) mbedtls_ssl_close_notify(&ssl);
        mbedtls_ssl_free(&ssl);
        mbedtls_ssl_config_free(&conf);
        mbedtls_ctr_drbg_free(&drbg);
        mbedtls_entropy_free(&entropy);
        mbedtls_x509_crt_free(&own_ca);
    }
    if (r->fd >= 0) close(r->fd);
    if (r->callback) {
        if (done) r->callback(r->id, status, body.data ? body.data : (const unsigned char*)"", (int)body.len, NULL, r->user);
        else r->callback(r->id, 0, NULL, 0, r->error[0] ? r->error : "request failed", r->user);
    }
    free(req.data);
    free(resp.data);
    free(body.data);
}

static void* sn_thread(void* arg) {
    sn_req* r = (sn_req*)arg;
    sn_run(r);
    free(r->method);
    free(r->url);
    free(r->headers);
    free(r->body);
    free(r->ca_pem);
    free(r);
    return NULL;
}

int sokolnet_http_send(const sokolnet_http_request* desc) {
    if (!desc || !desc->url || !desc->callback || desc->body_size < 0 || (desc->body_size > 0 && !desc->body)) return -1;
    sn_req* r = (sn_req*)calloc(1, sizeof *r);
    if (!r) return -2;
    r->id = atomic_fetch_add(&g_next_id, 1);
    r->method = sn_strdup(desc->method && desc->method[0] ? desc->method : "GET");
    r->url = sn_strdup(desc->url);
    r->headers = sn_strdup(desc->headers);
    r->ca_pem = sn_strdup(desc->ca_pem);
    r->body_size = desc->body_size;
    if (desc->body_size > 0 && (r->body = (unsigned char*)malloc((size_t)desc->body_size))) memcpy(r->body, desc->body, (size_t)desc->body_size);
    r->timeout_ms = desc->timeout_ms > 0 ? desc->timeout_ms : SN_DEFAULT_TIMEOUT_MS;
    r->callback = desc->callback;
    r->user = desc->user;
    if (!r->method || !r->url || (desc->headers && !r->headers) || (desc->ca_pem && !r->ca_pem) || (desc->body_size > 0 && !r->body)) {
        sn_thread(r);   // frees; no callback was due yet → report through the return value
        return -2;
    }
    int id = r->id;
    pthread_attr_t attr;
    pthread_t t;
    pthread_attr_init(&attr);
    pthread_attr_setdetachstate(&attr, PTHREAD_CREATE_DETACHED);
    pthread_attr_setstacksize(&attr, 256 * 1024);
    int rc = pthread_create(&t, &attr, sn_thread, r);
    pthread_attr_destroy(&attr);
    if (rc != 0) {
        r->callback = NULL;
        sn_thread(r);
        return -3;
    }
    return id;
}
