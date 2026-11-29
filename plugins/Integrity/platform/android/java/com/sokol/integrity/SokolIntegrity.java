package com.sokol.integrity;

import android.app.Activity;

import com.google.android.play.core.integrity.IntegrityManagerFactory;
import com.google.android.play.core.integrity.StandardIntegrityException;
import com.google.android.play.core.integrity.StandardIntegrityManager;
import com.google.android.play.core.integrity.StandardIntegrityManager.PrepareIntegrityTokenRequest;
import com.google.android.play.core.integrity.StandardIntegrityManager.StandardIntegrityTokenProvider;
import com.google.android.play.core.integrity.StandardIntegrityManager.StandardIntegrityTokenRequest;

/**
 * Play Integrity (Standard API) helper for the sokol_integrity plugin. Called from native code
 * (sokol_integrity_android.c); every answer goes back through nativeOnResult(op, ok, err, text).
 *
 * prepare() warms a token provider once (Google's advice: ahead of time, it takes a few seconds); request() asks it for a
 * token bound to a request hash. A provider can go stale (INTEGRITY_TOKEN_PROVIDER_INVALID): the app prepares again.
 */
public final class SokolIntegrity {

    static native void nativeOnResult(int op, int ok, int err, String text);

    static volatile StandardIntegrityTokenProvider provider;
    /** No provider prepared yet (outside StandardIntegrityErrorCode, whose codes are -1 ... -100). */
    static final int NOT_PREPARED = -1000;

    private SokolIntegrity() {}

    static int codeOf(Exception e) {
        return e instanceof StandardIntegrityException ? ((StandardIntegrityException) e).getErrorCode() : -102;
    }

    public static void prepare(final Activity act, final int op, final long cloudProjectNumber) {
        try {
            StandardIntegrityManager manager = IntegrityManagerFactory.createStandard(act.getApplicationContext());
            manager.prepareIntegrityToken(PrepareIntegrityTokenRequest.builder().setCloudProjectNumber(cloudProjectNumber).build())
                .addOnSuccessListener(p -> { provider = p; nativeOnResult(op, 1, 0, ""); })
                .addOnFailureListener(e -> nativeOnResult(op, 0, codeOf(e), String.valueOf(e.getMessage())));
        } catch (Exception e) {
            nativeOnResult(op, 0, -102, String.valueOf(e.getMessage()));
        }
    }

    public static void request(final int op, final String requestHash) {
        StandardIntegrityTokenProvider p = provider;
        if (p == null) { nativeOnResult(op, 0, NOT_PREPARED, "not prepared"); return; }
        try {
            p.request(StandardIntegrityTokenRequest.builder().setRequestHash(requestHash).build())
                .addOnSuccessListener(t -> nativeOnResult(op, 1, 0, t.token()))
                .addOnFailureListener(e -> nativeOnResult(op, 0, codeOf(e), String.valueOf(e.getMessage())));
        } catch (Exception e) {
            nativeOnResult(op, 0, -102, String.valueOf(e.getMessage()));
        }
    }
}
