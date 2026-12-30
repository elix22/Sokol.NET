#if __ANDROID__ || __IOS__ || __MACOS__ || __WINDOWS__ || __LINUX__ || WEB
using System;
using System.Runtime.InteropServices;

internal static unsafe class SokolGamepad
{
#if __IOS__
    const string Lib = "@rpath/sokol_gamepad.framework/sokol_gamepad";
#else
    const string Lib = "sokol_gamepad";
#endif

    /* Mirrors sokolgamepad_state in sokol_gamepad.h. */
    [StructLayout(LayoutKind.Sequential)]
    internal struct State
    {
        public int connected, kind;
        public uint buttons;
        public int can_rumble;
        public float left_x, left_y, right_x, right_y, left_trigger, right_trigger, battery;
    }

    [DllImport(Lib, EntryPoint = "sokolgamepad_init", CallingConvention = CallingConvention.Cdecl)] internal static extern void Init();
    [DllImport(Lib, EntryPoint = "sokolgamepad_shutdown", CallingConvention = CallingConvention.Cdecl)] internal static extern void Shutdown();
    [DllImport(Lib, EntryPoint = "sokolgamepad_update", CallingConvention = CallingConvention.Cdecl)] internal static extern void Update();
    [DllImport(Lib, EntryPoint = "sokolgamepad_get", CallingConvention = CallingConvention.Cdecl)] internal static extern byte Get(int slot, State* state);
    [DllImport(Lib, EntryPoint = "sokolgamepad_name", CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr Name(int slot);
    [DllImport(Lib, EntryPoint = "sokolgamepad_rumble", CallingConvention = CallingConvention.Cdecl)] internal static extern byte Rumble(int slot, float low, float high, int milliseconds);
}
#endif
