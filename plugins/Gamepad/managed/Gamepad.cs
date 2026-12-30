using System;
using System.Numerics;
using System.Runtime.InteropServices;

/// <summary>A controller's buttons by their place, as the letters and signs on them differ by maker.</summary>
[Flags]
public enum PadButton : uint
{
    None = 0,
    /// <summary>PlayStation cross, Xbox A.</summary>
    South = 1 << 0,
    /// <summary>PlayStation circle, Xbox B.</summary>
    East = 1 << 1,
    /// <summary>PlayStation square, Xbox X.</summary>
    West = 1 << 2,
    /// <summary>PlayStation triangle, Xbox Y.</summary>
    North = 1 << 3,
    L1 = 1 << 4, R1 = 1 << 5,
    /// <summary>The triggers, pressed at least half way. How far: <see cref="PadState.LeftTrigger"/>.</summary>
    L2 = 1 << 6, R2 = 1 << 7,
    /// <summary>PlayStation Share or Create, Xbox View.</summary>
    Select = 1 << 8,
    /// <summary>PlayStation Options, Xbox Menu.</summary>
    Start = 1 << 9,
    /// <summary>The sticks, pressed in.</summary>
    L3 = 1 << 10, R3 = 1 << 11,
    Up = 1 << 12, Down = 1 << 13, Left = 1 << 14, Right = 1 << 15,
    /// <summary>The maker's own button. Most systems keep it for themselves.</summary>
    Guide = 1 << 16,
    /// <summary>The press of a PlayStation controller's touchpad.</summary>
    Touchpad = 1 << 17,
}

public enum PadKind { Other, DualShock4, DualSense, Xbox, Switch }

/// <summary>What a controller showed at the last <see cref="Gamepad.Update"/>. All zero when there is none.</summary>
public readonly struct PadState
{
    public bool Connected { get; init; }
    public PadKind Kind { get; init; }
    public PadButton Buttons { get; init; }
    /// <summary>-1 to 1, right and up are positive, as they come: no dead middle is cut out (<see cref="Gamepad.Dead"/>).</summary>
    public Vector2 LeftStick { get; init; }
    public Vector2 RightStick { get; init; }
    /// <summary>0 to 1.</summary>
    public float LeftTrigger { get; init; }
    public float RightTrigger { get; init; }
    /// <summary>0 to 1, or -1 when the system doesn't tell.</summary>
    public float Battery { get; init; }
    public bool CanRumble { get; init; }

    /// <summary>All of these are down.</summary>
    public bool Down(PadButton b) => b != 0 && (Buttons & b) == b;
    public bool IsPlayStation => Kind is PadKind.DualShock4 or PadKind.DualSense;
}

/// <summary>
/// Game controllers: PlayStation, Xbox, Switch Pro and others, by Bluetooth or cable.
/// <see cref="Init"/> once, <see cref="Update"/> once a frame, both on the thread that draws; then read <see cref="Get"/>.
/// Where the plugin has no backend every slot is empty and rumble does nothing, so callers need no #if.
/// </summary>
public static unsafe class Gamepad
{
    public const int Slots = 4;

    static readonly PadState[] now = new PadState[Slots], before = new PadState[Slots];
    static readonly string[] names = ["", "", "", ""];

    /// <summary>A controller took this slot, or left it. Told from inside <see cref="Update"/>.</summary>
    public static event Action<int>? Connected, Disconnected;

    /// <summary>Whether this platform has a backend.</summary>
#if __ANDROID__ || __IOS__ || __MACOS__ || __WINDOWS__ || __LINUX__ || WEB
    public static bool Supported => true;
    public static void Init() => SokolGamepad.Init();
    public static void Shutdown() { SokolGamepad.Shutdown(); Array.Clear(now); Array.Clear(before); }
    static void Poll() => SokolGamepad.Update();
    static PadState Read(int slot)
    {
        SokolGamepad.State s;
        if (SokolGamepad.Get(slot, &s) == 0) return default;
        return new PadState
        {
            Connected = true, Kind = (PadKind)s.kind, Buttons = (PadButton)s.buttons, CanRumble = s.can_rumble != 0, Battery = s.battery,
            LeftStick = new(s.left_x, s.left_y), RightStick = new(s.right_x, s.right_y), LeftTrigger = s.left_trigger, RightTrigger = s.right_trigger,
        };
    }
    static string NameOf(int slot) => Marshal.PtrToStringUTF8(SokolGamepad.Name(slot)) ?? "";
    static bool Shake(int slot, float low, float high, int ms) => SokolGamepad.Rumble(slot, low, high, ms) != 0;
#else
    public static bool Supported => false;
    public static void Init() { }
    public static void Shutdown() { }
    static void Poll() { }
    static PadState Read(int slot) => default;
    static string NameOf(int slot) => "";
    static bool Shake(int slot, float low, float high, int ms) => false;
#endif

    public static void Update()
    {
        Poll();
        for (int i = 0; i < Slots; i++)
        {
            before[i] = now[i]; now[i] = Read(i);
            if (now[i].Connected == before[i].Connected) continue;
            names[i] = now[i].Connected ? NameOf(i) : "";
            (now[i].Connected ? Connected : Disconnected)?.Invoke(i);
        }
    }

    public static PadState Get(int slot = 0) => (uint)slot < Slots ? now[slot] : default;
    /// <summary>What the system calls it.</summary>
    public static string Name(int slot = 0) => (uint)slot < Slots ? names[slot] : "";
    public static int Count { get { int n = 0; foreach (var s in now) if (s.Connected) n++; return n; } }
    /// <summary>The first slot with a controller, or -1.</summary>
    public static int First { get { for (int i = 0; i < Slots; i++) if (now[i].Connected) return i; return -1; } }

    /// <summary>Went down, or up, since the update before.</summary>
    public static bool Pressed(int slot, PadButton b) => Get(slot).Down(b) && !before[slot].Down(b);
    public static bool Released(int slot, PadButton b) => (uint)slot < Slots && before[slot].Down(b) && !now[slot].Down(b);

    /// <summary>Shakes the controller. low: the heavy motor, high: the light one, 0 to 1. Replaces what still runs. False when it can't.</summary>
    public static bool Rumble(int slot, float low, float high, float seconds) => Get(slot).CanRumble && Shake(slot, low, high, (int)(seconds * 1000));
    public static void StopRumble(int slot) => Rumble(slot, 0, 0, 0);

    /// <summary>The stick without the small values it shows at rest: 0 inside <paramref name="middle"/>, and from there evenly to 1.</summary>
    public static Vector2 Dead(Vector2 stick, float middle = 0.12f)
    {
        float far = stick.Length(); return far <= middle ? Vector2.Zero : stick / far * MathF.Min(1, (far - middle) / (1 - middle));
    }
}
