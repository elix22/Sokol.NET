// Integrity - platform app attestation for Sokol.NET apps (plugins/Integrity): a server can tell that a request comes from the
// genuine app on a genuine device.
//   Android : Google Play Integrity, Standard API. Integrity.Prepare(cloudProjectNumber) once, then Integrity.Token(requestHash, ...)
//             per request; the server decodes the token with Google (decodeIntegrityToken) and checks its requestHash.
//   iOS     : Apple App Attest. Once per install: GenerateKey -> Attest(keyId, serverChallenge) -> the server verifies and keeps
//             the key; then Integrity.Token(clientData, ..., keyId) per request = an assertion over SHA-256(clientData).
//   Elsewhere (desktop, web): Available = false and every call answers null at once.
// Answers arrive through Integrity.Poll(), called once a frame on the game thread; each callback runs there, once.
using System;
using System.Collections.Generic;

public static class Integrity
{
    /// <summary>Which service this platform has: "play", "appattest" or null (none).</summary>
#if __ANDROID__
    public static string? Service => "play";
#elif __IOS__
    public static string? Service => "appattest";
#else
    public static string? Service => null;
#endif

    /// <summary>True when the platform has an attestation service the app can use (iOS: the device supports App Attest).</summary>
    public static bool Available
    {
        get
        {
#if __ANDROID__ || __IOS__
            if (_supported < 0) { try { _supported = SokolIntegrity.Supported(); } catch (Exception) { _supported = 0; } }
            return _supported == 1;
#else
            return false;
#endif
        }
    }
#if __ANDROID__ || __IOS__
    static int _supported = -1;
#endif

    /// <summary>The platform's error code and message of the last failed operation (for logs).</summary>
    public static int LastError { get; private set; }
    public static string LastMessage { get; private set; } = "";

    readonly struct Op
    {
        public readonly int Id; public readonly Action<string?> Done; public readonly double Deadline;
        public Op(int id, Action<string?> done, double deadline) { Id = id; Done = done; Deadline = deadline; }
    }
    static readonly List<Op> _ops = new();
#pragma warning disable CS0414                     // (only read on Android / iOS)
    static double _now;
#pragma warning restore CS0414

    /// <summary>Android: warm the token provider (Google: a few seconds; do it ahead of the first request). done(""), or null.</summary>
    public static void Prepare(string cloudProjectNumber, Action<string?> done, double timeoutSec = 30)
    {
#if __ANDROID__ || __IOS__
        Start(Available ? SokolIntegrity.Prepare(cloudProjectNumber) : 0, done, timeoutSec);
#else
        done(null);
#endif
    }

    /// <summary>Android: a token bound to <paramref name="data"/> (Play's requestHash, ≤ 500 chars). iOS: an assertion (base64) by
    /// key <paramref name="keyId"/> over SHA-256(data). null = none (unsupported, failed, or no answer in time).</summary>
    public static void Token(string data, Action<string?> done, string? keyId = null, double timeoutSec = 10)
    {
#if __ANDROID__ || __IOS__
        Start(Available ? SokolIntegrity.Request(data, keyId) : 0, done, timeoutSec);
#else
        done(null);
#endif
    }

    /// <summary>iOS: a new App Attest key; done(key id) or null.</summary>
    public static void GenerateKey(Action<string?> done, double timeoutSec = 20)
    {
#if __IOS__
        Start(Available ? SokolIntegrity.GenerateKey() : 0, done, timeoutSec);
#else
        done(null);
#endif
    }

    /// <summary>iOS: attest key <paramref name="keyId"/> with the server's challenge (base64); done(attestation object, base64) or null.</summary>
    public static void Attest(string keyId, string challengeB64, Action<string?> done, double timeoutSec = 30)
    {
#if __IOS__
        Start(Available ? SokolIntegrity.Attest(keyId, challengeB64) : 0, done, timeoutSec);
#else
        done(null);
#endif
    }

    static void Start(int op, Action<string?> done, double timeoutSec)
    {
        if (op == 0) { done(null); return; }
        _ops.Add(new Op(op, done, _now + timeoutSec));
    }

    /// <summary>Once a frame on the game thread (seconds since start): hands finished answers to their callers; an answer later
    /// than its time limit is null (and the platform's late answer is dropped).</summary>
    public static unsafe void Poll(double nowSec)
    {
        _now = nowSec;
#if __ANDROID__ || __IOS__
        for (int i = _ops.Count - 1; i >= 0; i--)
        {
            var o = _ops[i];
            string? text = null;
            int state = SokolIntegrity.Take(o.Id, null, 0, out int len, out int err);
            if (state == SokolIntegrity.Pending && nowSec < o.Deadline) continue;
            if (state == SokolIntegrity.Done || state == SokolIntegrity.Failed)
            {
                var buf = new byte[len + 1];
                fixed (byte* p = buf) state = SokolIntegrity.Take(o.Id, p, buf.Length, out len, out err);
                string s = System.Text.Encoding.UTF8.GetString(buf, 0, Math.Min(len, buf.Length - 1));
                if (state == SokolIntegrity.Done) text = s; else { LastError = err; LastMessage = s; }
            }
            else if (state == SokolIntegrity.Pending) { LastError = -999; LastMessage = "timeout"; }
            _ops.RemoveAt(i);
            try { o.Done(text); } catch (Exception) { }
        }
#endif
    }
}
