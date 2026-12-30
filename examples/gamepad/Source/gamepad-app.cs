using System.Numerics;
using System.Runtime.InteropServices;
using Imgui;
using Sokol;
using static Imgui.ImguiNative;
using static Sokol.SApp;
using static Sokol.SG;
using static Sokol.SGlue;
using static Sokol.SImgui;
using static Sokol.SLog;

/// <summary>Shows every button, stick and trigger of the connected controllers (plugins/Gamepad). L2 and R2 shake the controller as far as they are pressed.</summary>
public static unsafe class GamepadApp
{
    const float W = 640, H = 360;      // Everything is placed on a sheet of this size, which is fitted into the window
    const uint Body = 0xFF3A322C, Idle = 0xFF5C5048, Lit = 0xFF3FB6FF, Text = 0xFFE8E4E0, Quiet = 0xFFA89C92;

    static sg_pass_action pass;
    static float scale; static Vector2 corner;
    static ImDrawList* draw;
    static readonly Vector2[] shaken = new Vector2[Gamepad.Slots];
    static readonly double[] shakenAt = new double[Gamepad.Slots];
    static double time;
    static string? captureTo;

    [UnmanagedCallersOnly]
    static void Init()
    {
        sg_setup(new sg_desc { environment = sglue_environment(), logger = { func = &slog_func } });
        simgui_setup(new simgui_desc_t { logger = { func = &slog_func } });
        pass.colors[0].load_action = sg_load_action.SG_LOADACTION_CLEAR;
        pass.colors[0].clear_value = new sg_color { r = 0.09f, g = 0.10f, b = 0.12f, a = 1 };

        string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--capture");
        if (at > 0 && at + 1 < args.Length) captureTo = args[at + 1];

        Gamepad.Connected += slot => Console.WriteLine($"controller {slot} connected: {Gamepad.Name(slot)}, {Gamepad.Get(slot).Kind}");
        Gamepad.Disconnected += slot => Console.WriteLine($"controller {slot} disconnected");
        Gamepad.Init();
    }

    [UnmanagedCallersOnly]
    static void Frame()
    {
        Gamepad.Update();
        time += sapp_frame_duration();

        simgui_new_frame(new simgui_frame_desc_t { width = sapp_width(), height = sapp_height(), delta_time = sapp_frame_duration() });
        scale = MathF.Min(sapp_width() / W, sapp_height() / H);
        corner = (new Vector2(sapp_width(), sapp_height()) - new Vector2(W, H) * scale) / 2;
        draw = igGetBackgroundDrawList(null);

        if (Gamepad.Count == 0)
        {
            Write(W / 2, 160, 20, Text, Gamepad.Supported ? "Connect a controller" : "No controllers on this platform");
#if WEB
            Write(W / 2, 190, 12, Quiet, "and press a button on it: only then the browser shows it to the page");
#endif
        }
        else if (Gamepad.Count == 1) Show(Gamepad.First, 0, 0, 1);
        else for (int i = 0; i < Gamepad.Slots; i++) if (Gamepad.Get(i).Connected) Show(i, i % 2 * W / 2, i / 2 * H / 2, 0.5f);

        // gamepad --capture picture.png saves what the app draws, two seconds after its start
        if (captureTo != null && time > 2) { ScreenCapture.Request(captureTo); captureTo = null; }
        ScreenCapture.BeginFrame(pass);
        simgui_render();
        sg_end_pass();
        ScreenCapture.Commit();
    }

    /// <summary>One controller, drawn on a sheet of its own at (x, y), size times as large.</summary>
    static void Show(int slot, float x, float y, float size)
    {
        var (oldScale, oldCorner) = (scale, corner);
        corner += new Vector2(x, y) * scale; scale *= size;
        PadState s = Gamepad.Get(slot);

        Write(W / 2, 14, 16, Text, Gamepad.Name(slot));
        Write(W / 2, 36, 11, Quiet, $"{s.Kind}   battery {(s.Battery < 0 ? "unknown" : $"{s.Battery * 100:0}%")}   {(s.CanRumble ? "L2 and R2 shake it" : "no rumble")}");

        Trigger(150, 60, s.LeftTrigger, "L2"); Trigger(410, 60, s.RightTrigger, "R2");
        Plate(150, 84, 80, 14, s.Down(PadButton.L1), "L1"); Plate(410, 84, 80, 14, s.Down(PadButton.R1), "R1");
        draw_Rect(110, 108, 420, 170, Body, 60);

        const float dx = 185, dy = 165;
        Plate(dx - 11, dy - 35, 22, 22, s.Down(PadButton.Up), ""); Plate(dx - 11, dy + 13, 22, 22, s.Down(PadButton.Down), "");
        Plate(dx - 35, dy - 11, 22, 22, s.Down(PadButton.Left), ""); Plate(dx + 13, dy - 11, 22, 22, s.Down(PadButton.Right), "");

        const float fx = 455, fy = 165;
        Face(fx, fy + 27, s, PadButton.South); Face(fx + 27, fy, s, PadButton.East); Face(fx - 27, fy, s, PadButton.West); Face(fx, fy - 27, s, PadButton.North);

        Plate(247, 126, 26, 12, s.Down(PadButton.Select), "Select"); Plate(367, 126, 26, 12, s.Down(PadButton.Start), "Start");
        Plate(280, 122, 80, 40, s.Down(PadButton.Touchpad), "Touchpad"); Plate(307, 176, 26, 12, s.Down(PadButton.Guide), "Guide");

        Stick(255, 230, s.LeftStick, s.Down(PadButton.L3), "L3"); Stick(385, 230, s.RightStick, s.Down(PadButton.R3), "R3");

        Write(W / 2, 300, 12, Text, $"left {s.LeftStick.X:0.00} {s.LeftStick.Y:0.00}    right {s.RightStick.X:0.00} {s.RightStick.Y:0.00}    L2 {s.LeftTrigger:0.00}    R2 {s.RightTrigger:0.00}");
        Write(W / 2, 320, 12, Quiet, s.Buttons == 0 ? "-" : s.Buttons.ToString());

        Shake(slot, s);
        (scale, corner) = (oldScale, oldCorner);
    }

    /// <summary>Only when the strength changed, or the last one is about to end: every call goes to the controller, by Bluetooth perhaps.</summary>
    static void Shake(int slot, PadState s)
    {
        var want = new Vector2(s.LeftTrigger, s.RightTrigger);
        bool over = time - shakenAt[slot] > 0.4 && want != Vector2.Zero, changed = Vector2.Distance(want, shaken[slot]) > 0.05f || want == Vector2.Zero && shaken[slot] != want;
        if (!over && !changed) return;
        shaken[slot] = want; shakenAt[slot] = time;
        Gamepad.Rumble(slot, want.X, want.Y, 0.5f);
    }

    static Vector2 At(float x, float y) => corner + new Vector2(x, y) * scale;
    static void draw_Rect(float x, float y, float w, float h, uint color, float round) => ImDrawList_AddRectFilled(draw, At(x, y), At(x + w, y + h), color, round * scale, 0);
    static void Circle(float x, float y, float r, uint color) => ImDrawList_AddCircleFilled(draw, At(x, y), r * scale, color, 0);
    static void Line(float x0, float y0, float x1, float y1, uint color) => ImDrawList_AddLine(draw, At(x0, y0), At(x1, y1), color, 2 * scale);

    /// <summary>Text around the middle x, its top at y.</summary>
    static void Write(float x, float y, float size, uint color, string text)
    {
        Vector2 wide = default; igCalcTextSize(ref wide, text, null!, false, 0);
        var all = new Vector4(0, 0, sapp_width(), sapp_height()); float px = size * scale;
        ImDrawList_AddText_FontPtr(draw, igGetFont(), px, At(x, y) - new Vector2(wide.X * px / igGetFontSize() / 2, 0), color, text, null!, 0, ref all);
    }

    static void Plate(float x, float y, float w, float h, bool down, string text)
    {
        draw_Rect(x, y, w, h, down ? Lit : Idle, 4);
        if (text != "") Write(x + w / 2, y + h / 2 - 4, 8, down ? Body : Text, text);
    }

    static void Trigger(float x, float y, float v, string text)
    {
        draw_Rect(x, y, 80, 18, Idle, 4);
        if (v > 0) draw_Rect(x, y, 80 * v, 18, Lit, 4);
        Write(x + 40, y + 5, 8, Text, text);
    }

    static void Stick(float x, float y, Vector2 v, bool down, string text)
    {
        Circle(x, y, 32, Idle); Circle(x + v.X * 14, y - v.Y * 14, 18, down ? Lit : Quiet);
        Write(x + v.X * 14, y - v.Y * 14 - 4, 8, Body, text);
    }

    /// <summary>With the maker's own sign: shapes on PlayStation controllers, letters on the others.</summary>
    static void Face(float x, float y, PadState s, PadButton b)
    {
        bool down = s.Down(b); uint ink = down ? Body : Text; const float r = 5;
        Circle(x, y, 13, down ? Lit : Idle);
        if (!s.IsPlayStation)
        {
            bool nintendo = s.Kind == PadKind.Switch;
            Write(x, y - 6, 12, ink, b switch { PadButton.South => nintendo ? "B" : "A", PadButton.East => nintendo ? "A" : "B", PadButton.West => nintendo ? "Y" : "X", _ => nintendo ? "X" : "Y" });
            return;
        }
        switch (b)
        {
            case PadButton.South: Line(x - r, y - r, x + r, y + r, ink); Line(x - r, y + r, x + r, y - r, ink); break;
            case PadButton.East: ImDrawList_AddCircle(draw, At(x, y), 6 * scale, ink, 0, 2 * scale); break;
            case PadButton.West: ImDrawList_AddRect(draw, At(x - r, y - r), At(x + r, y + r), ink, 0, 0, 2 * scale); break;
            default: Line(x - 6, y + 4, x + 6, y + 4, ink); Line(x + 6, y + 4, x, y - 6, ink); Line(x, y - 6, x - 6, y + 4, ink); break;
        }
    }

    [UnmanagedCallersOnly]
    static void Event(sapp_event* e) => simgui_handle_event(in *e);

    [UnmanagedCallersOnly]
    static void Cleanup() { Gamepad.Shutdown(); ScreenCapture.Shutdown(); simgui_shutdown(); sg_shutdown(); }

    public static sapp_desc sokol_main() => new()
    {
        init_cb = &Init, frame_cb = &Frame, event_cb = &Event, cleanup_cb = &Cleanup,
        width = 1280, height = 720, high_dpi = true, sample_count = 4, window_title = "gamepad (sokol-app)", icon = { sokol_default = true },
    };
}
