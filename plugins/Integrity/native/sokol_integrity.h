/* sokol_integrity.h -- platform app attestation for Sokol.NET apps: a server can tell that a request comes from the
   genuine app on a genuine device.
     Android: Google Play Integrity, Standard API (com.google.android.play:integrity) via a Java helper class.
     iOS:     Apple App Attest (DeviceCheck's DCAppAttestService), iOS 14+.
   Other platforms have no native library; the managed layer reports "unsupported".

   Every call is non-blocking and returns an operation id (> 0, or 0 when it could not start). The platform's answer
   arrives on its own thread and is kept until the app takes it with sokolintegrity_take() from its game thread.

   Android:  sokolintegrity_prepare(cloud project number) once (warms the token provider), then
             sokolintegrity_request(request_hash, NULL) per request -> the integrity token (the server decodes it with Google).
   iOS:      sokolintegrity_generate_key() -> key id (base64); sokolintegrity_attest(key id, challenge base64) -> the
             attestation object (base64; clientDataHash = SHA-256 of the challenge's bytes) - once per install, the server
             verifies and keeps the key; then sokolintegrity_request(client data, key id) per request -> an assertion
             (base64) over SHA-256(client data's UTF-8 bytes).
*/
#pragma once
#ifndef SOKOL_INTEGRITY_H
#define SOKOL_INTEGRITY_H

#ifdef __cplusplus
extern "C" {
#endif

#define SOKOLINTEGRITY_PENDING  0
#define SOKOLINTEGRITY_DONE     1
#define SOKOLINTEGRITY_FAILED   2
#define SOKOLINTEGRITY_UNKNOWN  3      /* no such operation (never started, or already taken) */

/* 1 = this platform has an attestation service the app may use (iOS: DCAppAttestService.isSupported). */
int  sokolintegrity_supported(void);
/* Android: warm the Standard API token provider for this Google Cloud project number (decimal string). iOS: no-op. */
int  sokolintegrity_prepare(const char* cloud_project_number);
/* Android: a token bound to `data` (Play's requestHash, <= 500 chars); key_id unused.
   iOS: an assertion by key `key_id` over SHA-256(data). */
int  sokolintegrity_request(const char* data, const char* key_id);
/* iOS only (0 elsewhere). */
int  sokolintegrity_generate_key(void);
int  sokolintegrity_attest(const char* key_id, const char* challenge_b64);
/* An operation's state. DONE: its text (token / key id / base64) is copied into buf (NUL-terminated) when it fits
   (cap > length) and the operation is released; when it does not fit the state is returned with *len = the length
   needed and nothing is released. FAILED: *err = the platform's error code, buf = its message; released. */
int  sokolintegrity_take(int op, char* buf, int cap, int* len, int* err);

#ifdef __cplusplus
}
#endif
#endif
