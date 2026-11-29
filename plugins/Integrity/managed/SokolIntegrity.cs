// P/Invoke bindings to sokol_integrity (native/sokol_integrity.h). Android: Play Integrity; iOS: App Attest.
#if __ANDROID__ || __IOS__
using System.Runtime.InteropServices;

internal static class SokolIntegrity
{
#if __IOS__
    const string Lib = "@rpath/sokol_integrity.framework/sokol_integrity";
#else
    const string Lib = "sokol_integrity";
#endif
    internal const int Pending = 0, Done = 1, Failed = 2, Unknown = 3;

    [DllImport(Lib, EntryPoint = "sokolintegrity_supported", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Supported();

    [DllImport(Lib, EntryPoint = "sokolintegrity_prepare", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Prepare([MarshalAs(UnmanagedType.LPUTF8Str)] string cloudProjectNumber);

    [DllImport(Lib, EntryPoint = "sokolintegrity_request", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Request([MarshalAs(UnmanagedType.LPUTF8Str)] string data, [MarshalAs(UnmanagedType.LPUTF8Str)] string? keyId);

    [DllImport(Lib, EntryPoint = "sokolintegrity_generate_key", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GenerateKey();

    [DllImport(Lib, EntryPoint = "sokolintegrity_attest", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Attest([MarshalAs(UnmanagedType.LPUTF8Str)] string keyId, [MarshalAs(UnmanagedType.LPUTF8Str)] string challengeB64);

    [DllImport(Lib, EntryPoint = "sokolintegrity_take", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int Take(int op, byte* buf, int cap, out int len, out int err);
}
#endif
