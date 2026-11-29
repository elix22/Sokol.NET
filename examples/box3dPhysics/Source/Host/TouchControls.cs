// SPDX-License-Identifier: MIT
// Touch input for phones and tablets. The native samples are mouse + keyboard only (orbit with Alt, grab with Ctrl,
// shoot with Shift). On a touch screen:
//  - one finger drag orbits the camera (in third person it looks around),
//  - two fingers pan, pinch zooms,
//  - a tap acts with the tool picked in the info panel ("Tap tool": select / grab / shoot ...); Grab drags the body
//    under the finger with the mouse joint for as long as the finger is down,
//  - third person samples get an on-screen stick (bottom left) and Jump / Run buttons (bottom right).

namespace Box3DSamples;

public static unsafe class TouchControls
{
    public enum Tool { Select, Grab, Shoot, ShootSpin, ShootRagdoll }

    static readonly string[] s_toolNames = { "Select", "Grab (drag a body)", "Shoot ball", "Shoot spinner", "Shoot ragdoll" };

    public static Tool CurrentTool = Tool.Select;

    /// <summary>Throttle from the on-screen stick (x forward, y right), and the jump / sprint buttons.</summary>
    public static b3Vec2 Throttle;
    public static bool Jump;
    public static bool Sprint;

    /// <summary>True once a touch event arrived: the device has a touch screen.</summary>
    public static bool TouchSeen;

    public static int ToolModifiers => CurrentTool switch
    {
        Tool.Grab => MOD_CTRL,
        Tool.Shoot => MOD_SHIFT,
        Tool.ShootSpin => MOD_SHIFT | MOD_CTRL,
        Tool.ShootRagdoll => MOD_SHIFT | MOD_ALT,
        _ => 0,
    };

    const float TapSlopPx = 10f;       // logical px a finger may wander and still count as a tap
    const double TapSeconds = 0.35;

    struct Finger
    {
        public ulong id;
        public float x, y;         // framebuffer pixels
        public float startX, startY;
        public double startTime;
        public int role;           // 0 = view, 1 = stick, 2 = jump, 3 = run
    }

    static readonly List<Finger> s_fingers = new();
    static bool s_moved;
    static bool s_grabbing;
    static float s_prevCx, s_prevCy, s_prevDist;
    static readonly System.Diagnostics.Stopwatch s_clock = System.Diagnostics.Stopwatch.StartNew();

    public static void DrawToolControls()
    {
        if (!TouchSeen) return;
        int tool = (int)CurrentTool;
        if (UI.Combo("Tap tool", ref tool, s_toolNames))
        {
            CurrentTool = (Tool)tool;
        }
    }

    // ── on-screen stick / buttons (third person) ────────────────────────────

    public static bool StickVisible(SampleContext ctx) => TouchSeen && ctx.camera.m_thirdPerson;

    static float Dpi => MathF.Max(1f, Shell.Dpi);
    public static float StickRadiusPx => 60f * Dpi;
    public static (float x, float y) StickCenter(SampleContext ctx) => (110f * Dpi, ctx.camera.m_height - 110f * Dpi);
    public static (float x, float y) JumpCenter(SampleContext ctx) => (ctx.camera.m_width - 90f * Dpi, ctx.camera.m_height - 90f * Dpi);
    public static (float x, float y) RunCenter(SampleContext ctx) => (ctx.camera.m_width - 190f * Dpi, ctx.camera.m_height - 70f * Dpi);
    public static float ButtonRadiusPx => 38f * Dpi;

    static int RoleAt(SampleContext ctx, float x, float y)
    {
        if (!StickVisible(ctx)) return 0;
        var (sx, sy) = StickCenter(ctx);
        if (Dist(x, y, sx, sy) < 1.5f * StickRadiusPx) return 1;
        var (jx, jy) = JumpCenter(ctx);
        if (Dist(x, y, jx, jy) < 1.3f * ButtonRadiusPx) return 2;
        var (rx, ry) = RunCenter(ctx);
        if (Dist(x, y, rx, ry) < 1.3f * ButtonRadiusPx) return 3;
        return 0;
    }

    static float Dist(float ax, float ay, float bx, float by) => MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    static void UpdateButtons(SampleContext ctx)
    {
        Throttle = default;
        Jump = false;
        Sprint = false;
        foreach (var f in s_fingers)
        {
            switch (f.role)
            {
                case 1:
                {
                    var (sx, sy) = StickCenter(ctx);
                    float dx = (f.x - sx) / StickRadiusPx, dy = (f.y - sy) / StickRadiusPx;
                    float len = MathF.Sqrt(dx * dx + dy * dy);
                    if (len > 1f) { dx /= len; dy /= len; }
                    if (len < 0.15f) { dx = 0f; dy = 0f; }
                    Throttle = V2(-dy, dx);
                    break;
                }
                case 2: Jump = true; break;
                case 3: Sprint = true; break;
            }
        }
    }

    // ── events ──────────────────────────────────────────────────────────────

    public static void OnEvent(SApp.sapp_event* e, SampleContext ctx, bool uiCaptured)
    {
        var type = e->type;
        if (type != sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN && type != sapp_event_type.SAPP_EVENTTYPE_TOUCHES_MOVED &&
            type != sapp_event_type.SAPP_EVENTTYPE_TOUCHES_ENDED && type != sapp_event_type.SAPP_EVENTTYPE_TOUCHES_CANCELLED)
        {
            return;
        }
        TouchSeen = true;
        Sample? sample = ctx.sample;
        if (sample == null) return;

        double now = s_clock.Elapsed.TotalSeconds;
        int viewBefore = ViewFingers();

        for (int i = 0; i < e->num_touches; ++i)
        {
            var t = e->touches[i];
            if (!t.changed) continue;
            int index = Find(t.identifier);

            if (type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN)
            {
                if (uiCaptured) continue;
                if (index < 0)
                {
                    s_fingers.Add(new Finger
                    {
                        id = t.identifier, x = t.pos_x, y = t.pos_y, startX = t.pos_x, startY = t.pos_y, startTime = now,
                        role = RoleAt(ctx, t.pos_x, t.pos_y),
                    });
                }
            }
            else if (type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_MOVED)
            {
                if (index < 0) continue;
                var f = s_fingers[index];
                float dx = t.pos_x - f.x, dy = t.pos_y - f.y;
                f.x = t.pos_x;
                f.y = t.pos_y;
                s_fingers[index] = f;

                if (f.role == 0 && ViewFingers() == 1)
                {
                    if (Dist(f.x, f.y, f.startX, f.startY) > TapSlopPx * Dpi) s_moved = true;
                    ctx.mouseX = f.x;
                    ctx.mouseY = f.y;
                    ctx.mouseDX = dx;
                    ctx.mouseDY = dy;
                    if (s_grabbing)
                    {
                        sample.MouseMove(V2(f.x, f.y));
                    }
                    else if (ctx.camera.m_thirdPerson)
                    {
                        sample.MouseMove(V2(f.x, f.y));   // third person look uses the deltas
                    }
                    else if (s_moved)
                    {
                        ctx.camera.m_orbitDX += dx;
                        ctx.camera.m_orbitDY += dy;
                    }
                }
            }
            else // ended / cancelled
            {
                if (index < 0) continue;
                var f = s_fingers[index];
                s_fingers.RemoveAt(index);
                if (f.role != 0) continue;

                if (s_grabbing && ViewFingers() == 0)
                {
                    sample.MouseUp(V2(f.x, f.y), 0);
                    s_grabbing = false;
                }
                else if (type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_ENDED && !s_moved && viewBefore == 1 &&
                         now - f.startTime < TapSeconds && CurrentTool != Tool.Grab && !ctx.camera.m_thirdPerson)
                {
                    // a tap: the tool's click at that point
                    ctx.mouseX = f.x;
                    ctx.mouseY = f.y;
                    sample.MouseDown(V2(f.x, f.y), 0, ToolModifiers);
                    sample.MouseUp(V2(f.x, f.y), 0);
                }
            }
        }

        int view = ViewFingers();

        // Grab starts on the finger going down, so the body follows from the first pixel
        if (type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN && view == 1 && viewBefore == 0 && CurrentTool == Tool.Grab &&
            !ctx.camera.m_thirdPerson)
        {
            var f = ViewFinger(0);
            ctx.mouseX = f.x;
            ctx.mouseY = f.y;
            sample.MouseDown(V2(f.x, f.y), 0, MOD_CTRL);
            s_grabbing = true;
        }

        if (view != viewBefore)
        {
            // a new gesture
            if (view >= 2 && s_grabbing)
            {
                var f = ViewFinger(0);
                sample.MouseUp(V2(f.x, f.y), 0);
                s_grabbing = false;
            }
            if (view == 0 || viewBefore == 0) s_moved = false;
            if (view >= 2) s_moved = true; // a two-finger gesture is never a tap
            Centroid(out s_prevCx, out s_prevCy, out s_prevDist);
        }
        else if (view >= 2 && type == sapp_event_type.SAPP_EVENTTYPE_TOUCHES_MOVED)
        {
            Centroid(out float cx, out float cy, out float dist);
            ctx.camera.m_panDX += cx - s_prevCx;
            ctx.camera.m_panDY += cy - s_prevCy;
            if (s_prevDist > 1f && dist > 1f) ctx.camera.m_pinchScale *= dist / s_prevDist;
            s_prevCx = cx;
            s_prevCy = cy;
            s_prevDist = dist;
        }

        UpdateButtons(ctx);
    }

    static int Find(ulong id)
    {
        for (int i = 0; i < s_fingers.Count; ++i) if (s_fingers[i].id == id) return i;
        return -1;
    }

    static int ViewFingers()
    {
        int n = 0;
        foreach (var f in s_fingers) if (f.role == 0) n++;
        return n;
    }

    static Finger ViewFinger(int k)
    {
        foreach (var f in s_fingers)
        {
            if (f.role != 0) continue;
            if (k-- == 0) return f;
        }
        return default;
    }

    static void Centroid(out float cx, out float cy, out float dist)
    {
        cx = cy = dist = 0f;
        int n = 0;
        Finger a = default, b = default;
        foreach (var f in s_fingers)
        {
            if (f.role != 0) continue;
            if (n == 0) a = f; else if (n == 1) b = f;
            cx += f.x;
            cy += f.y;
            n++;
        }
        if (n == 0) return;
        cx /= n;
        cy /= n;
        if (n >= 2) dist = Dist(a.x, a.y, b.x, b.y);
    }

    public static void ApplyToCamera(Camera camera) { }

    /// <summary>Draws the stick and buttons (third person on a touch screen). Logical coordinates.</summary>
    public static void DrawOverlay(Sokol.GUI.Renderer r, SampleContext ctx)
    {
        if (!StickVisible(ctx)) return;
        float dpi = Dpi;
        var (sx, sy) = StickCenter(ctx);
        float rad = StickRadiusPx / dpi;
        r.SetFillColor(new Sokol.GUI.UIColor(1f, 1f, 1f, 0.12f));
        r.FillCircle(new Sokol.GUI.Vector2(sx / dpi, sy / dpi), rad);
        r.SetFillColor(new Sokol.GUI.UIColor(1f, 1f, 1f, 0.35f));
        r.FillCircle(new Sokol.GUI.Vector2(sx / dpi + Throttle.y * rad, sy / dpi - Throttle.x * rad), 0.4f * rad);

        void Button((float x, float y) c, string label, bool down)
        {
            float br = ButtonRadiusPx / dpi;
            r.SetFillColor(new Sokol.GUI.UIColor(1f, 1f, 1f, down ? 0.4f : 0.15f));
            r.FillCircle(new Sokol.GUI.Vector2(c.x / dpi, c.y / dpi), br);
            r.SetFont("sans");
            r.SetFontSize(14f);
            r.SetTextAlign(Sokol.GUI.TextHAlign.Center, Sokol.GUI.TextVAlign.Middle);
            r.SetFillColor(new Sokol.GUI.UIColor(1f, 1f, 1f, 0.9f));
            r.DrawText(c.x / dpi, c.y / dpi, label);
        }
        Button(JumpCenter(ctx), "Jump", Jump);
        Button(RunCenter(ctx), "Run", Sprint);
    }
}
