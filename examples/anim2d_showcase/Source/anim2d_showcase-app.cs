using System;
using System.Diagnostics;
using Vector2 = Sokol.GUI.Vector2;
using System.Runtime.InteropServices;
using Sokol;
using Sokol.GUI;
using static Sokol.SApp;
using static Sokol.SG;
using static Sokol.SGlue;
using static Sokol.SLog;
using static Sokol.NanoVG;
using static Sokol.STM;

// The 2D animation showcase: one scene per milestone of the 2D animation plan.
// The scene picker is Sokol.GUI; the animation runtime itself never depends on it.
public static unsafe class Anim2dShowcaseApp
{
    record SceneInfo(int Number, string Title, string Milestone, string Shows);

    static readonly SceneInfo[] Scenes =
    {
        new(1,  "Skeleton basics",  "M1",  "Bones, images, skin swaps, mixing on tracks, events, two-colour tint, blend modes"),
        new(2,  "From a painting",  "M2",  "A character imported from a layered image and animated in the editor"),
        new(3,  "Meshes",           "M3",  "A bending limb, a cape, linked meshes, an image sequence"),
        new(4,  "Constraints",      "M4",  "Feet planted by IK, aiming, a path follower, a clipped window, touchable hit shapes"),
        new(5,  "Physics",          "M5",  "Floppy ears and a scarf that swing with every hop, walk and gust of wind"),
        new(6,  "State machine",    "M6",  "The robot driven by data values only: speed blends idle and walk, a trigger, a layer that waves"),
        new(7,  "Data and touch",   "M7",  "A health bar and a menu bound to game values: the bar, its colour and the selector follow the data; the buttons answer touch"),
        new(8,  "Lists and parts",  "M7",  "A team repeated from a list: each card a nested part with its own state machine and data (picture, bar, stars made as text); tap a card, + or −"),
        new(9,  "Vector",           "M8",  "A landscape of vector shapes: gradients, a soft glow, curved paths, dashes, a trimmed ring, shapes on turning bones"),
        new(10, "Crowd (stress)",   "M8",  "Many characters and vector props in one scene, as a game has: add more and watch the frame time"),
        new(11, "Drawings (SVG)",   "M8",  "Drawings imported from SVG files: a blurred belly, colours from a style sheet, 303 shapes, a clip path, an embedded photo - all moving; add more and watch the frame time"),
        new(12, "In a 3D world",    "M8",  "Characters standing in a Sokol.NET 3D scene: hidden behind boxes, facing the orbiting camera, a vector sign on a wall, a 2D overlay on top"),
        new(13, "Living shapes",    "M8",  "Shapes that keys and bones change: tentacles bent by bone chains, a breathing head, a spinner, a blob that turns into a star, a lamp, marching dashes"),
        new(14, "Blend modes",      "M8",  "Thirteen glass discs drifting over a sunset, each in a blend mode drawn through a layer: overlay, darken, lighten, dodge, burn, hard and soft light, difference, exclusion, hue, saturation, colour, luminosity"),
        new(15, "Text",             "M9",  "Hebrew and Arabic paragraphs mixed with English and numbers, a wave through a title, words round a turning wheel, text set from code, shrink-to-fit and ellipsis"),
        new(16, "Layout",           "M10", "One file laid out on a phone and a tablet: a header, a carousel that goes round, tags that wrap, a grid, and a list of 1000 rows that scrolls (only the rows in sight are made)"),
        new(17, "Scripting",        "M11", "A part made in the editor and driven by C# scripts of all seven hooks: sparks round a breathing blob, chips round a ring, an energy bar on notches, a machine that flashes when charged, a springy bob; tap the core"),
        new(18, "Effects",          "M12", "Particle effects made in the Effekseer editor on a character: a laser from the hand follows the waving arm in front of it, a burst on the hip plays behind the body"),
        new(19, "Beam, lightning, trail", "M12", "The effects built into Anim2D on the walking hero: a waving beam from the front hand, lightning that strikes anew 12 times a second from the back hand, a trail behind the front foot"),
        new(20, "2D lights",        "M12", "Lights on bones: the walking hero in a dark room lit by a warm torch that swings with the arm and a cool spot from the antenna; the wall, the floor and the hero are lit slots"),
    };

    static sg_pass_action _passAction;
    static IntPtr _vg = IntPtr.Zero;
    static Screen? _screen;

    static Label? _title;
    static Button? _back;
    static Widget? _list;
    static Panel? _scenePanel;
    static Label? _sceneHeading;
    static Label? _sceneShows;
    static Label? _sceneState;

    // Live scenes: built at their milestone; the others show their placeholder page.
    static readonly System.Collections.Generic.Dictionary<int, Func<IShowcaseScene>> LiveScenes = new()
    {
        [1] = () => new BasicsScene(),
        [2] = () => new PaintingScene(),
        [3] = () => new MeshScene(),
        [4] = () => new ConstraintScene(),
        [5] = () => new PhysicsScene(),
        [6] = () => new StateMachineScene(),
        [7] = () => new HudScene(),
        [8] = () => new TeamScene(),
        [9] = () => new VectorScene(),
        [10] = () => new CrowdScene(),
        [11] = () => new DrawingsScene(),
        [12] = () => new World3DScene(),
        [13] = () => new LivingScene(),
        [14] = () => new BlendScene(),
        [15] = () => new TextScene(),
        [16] = () => new LayoutScene(),
        [17] = () => new ScriptingScene(),
        [18] = () => new EffectsScene(),
        [19] = () => new BuiltInEffectsScene(),
        [20] = () => new LightsScene(),
    };
    static readonly System.Collections.Generic.Dictionary<int, IShowcaseScene> _opened = new();
    static IShowcaseScene? _live;
    /// <summary>The open scene has loaded (or none is open): for the test hook's frame-time window.</summary>
    internal static bool LiveReady => _live == null || _live.Ready;
    static Panel? _livePage;
    static Panel? _liveControls;
    static Label? _liveStatus;
    static Anim2D.Render.SkeletonRenderer? _renderer;
    static ulong _lastTime;
    const float LiveTop = 146f;   // bar + controls + status, in logical pixels

    [UnmanagedCallersOnly]
    static void Init()
    {
        // scene 17's script classes: one call each (a plain game registers its own; no reflection)
        Showcase.ShowcaseScripts.Register();
        Anim2D.Scripts.Warned += m => SLog.Warning(m, "anim2d");
        sg_setup(new sg_desc
        {
            environment = sglue_environment(),
            logger = { func = &slog_func },
        });
        stm_setup();
        SFilesystem.Initialize();
        // scene 18: Effekseer plays the particle effects of 2D skeletons
        Sokol.Effects.EffekseerSystem.Init(Sokol.Effects.EffekseerSettings.Default);
        Sokol.Effects.EffekseerAnim2D.Install();

        _vg = nvgCreateSokol(NVG_ANTIALIAS | NVG_STENCIL_STROKES);

        // NanoVG needs the stencil cleared to 0.
        _passAction = default;
        _passAction.colors[0].load_action = sg_load_action.SG_LOADACTION_CLEAR;
        _passAction.colors[0].clear_value = new sg_color { r = 0.12f, g = 0.13f, b = 0.16f, a = 1f };
        _passAction.depth.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        _passAction.depth.clear_value = 1.0f;
        _passAction.stencil.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        _passAction.stencil.clear_value = 0;

        _renderer = new Anim2D.Render.SkeletonRenderer();

        _screen = Screen.Initialize(_vg);
        FontRegistry.Instance.RegisterAsync(_vg, "sans", "fonts/Roboto-Regular.ttf");
        FontRegistry.Instance.RegisterAsync(_vg, "bold", "fonts/Roboto-Bold.ttf");

        BuildUI();
    }

    static void BuildUI()
    {
        var root = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 0) };

        // Top bar: pinned outside the scrolling area so Back is always reachable.
        var bar = new Panel
        {
            Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 10),
            Padding = new Thickness(12, 8),
            FixedSize = new Vector2(0, 52),
            BackgroundColor = UIColor.FromHex("#1B1E24"),
        };
        _back = new Button("Back") { CornerRadius = 6, FixedSize = new Vector2(84, 36), Visible = false };
        _back.Clicked += ShowList;
        _title = new Label { Text = "2D animation showcase", FontSize = 18, FontName = "bold", Expand = true };
        bar.AddChild(_back);
        bar.AddChild(_title);
        root.AddChild(bar);

        // Scene list.
        var column = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 8), Padding = new Thickness(12) };
        foreach (var s in Scenes)
        {
            var scene = s;
            var row = new Button($"{s.Number}. {s.Title}  ·  {s.Milestone}")
            {
                CornerRadius = 8,
                FixedSize = new Vector2(0, 44),
                Align = TextAlign.Left,
                Tooltip = s.Shows,
            };
            row.Clicked += () => ShowScene(scene);
            column.AddChild(row);
        }
        _list = new ScrollView { Content = column, CanScrollVertical = true, Expand = true };
        root.AddChild(_list);

        // One scene. Until its milestone is built, it says what it will show.
        _scenePanel = new Panel
        {
            Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 10),
            Padding = new Thickness(16),
        };
        _sceneHeading = new Label { FontSize = 20, FontName = "bold" };
        _sceneShows = new Label { Wrap = TextWrap.Wrap };
        _sceneState = new Label { Wrap = TextWrap.Wrap, ForeColor = UIColor.FromHex("#9AA3B2") };
        _scenePanel.AddChild(_sceneHeading);
        _scenePanel.AddChild(_sceneShows);
        _scenePanel.AddChild(_sceneState);
        var sceneScroll = new ScrollView { Content = _scenePanel, CanScrollVertical = true, Expand = true, Visible = false };
        root.AddChild(sceneScroll);

        // A live scene: controls and a status line on top; the GPU draws the scene beneath the empty rest.
        _livePage = new Panel
        {
            Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 8),
            Padding = new Thickness(12, 10),
            Expand = true,
            Visible = false,
        };
        _liveControls = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 8) };
        _livePage.AddChild(new ScrollView
        {
            Content = _liveControls, CanScrollVertical = false, CanScrollHorizontal = true, FixedSize = new Vector2(0, 44),
        });
        _liveStatus = new Label { ForeColor = UIColor.FromHex("#C9D1DE"), FixedSize = new Vector2(0, 22) };
        _livePage.AddChild(_liveStatus);
        root.AddChild(_livePage);

        _screen!.AddChild(root);
    }

    /// <summary>A tap at a point of the scene area given as 0..1 fractions: press then release (test hook).</summary>
    internal static void TapAt(float fx, float fy)
    {
        if (_live == null) return;
        float x = fx * sapp_widthf() / _dpi, y = fy * (_winH - LiveTop);
        _live.Pointer(x, y, true);
        _live.PointerUp(x, y);
    }

    /// <summary>Runs the live scene's control with this label (test hook).</summary>
    internal static void PressControl(string label)
    {
        if (_live == null) return;
        foreach (var (l, a) in _live.Controls) if (l == label) { a(); return; }
    }

    /// <summary>The live scene's control labels (test hook).</summary>
    internal static string[] ControlLabels()
    {
        if (_live == null) return Array.Empty<string>();
        var c = _live.Controls;
        var r = new string[c.Length];
        for (int i = 0; i < c.Length; i++) r[i] = c[i].label;
        return r;
    }

    /// <summary>A pointer at a point of the scene area given as 0..1 fractions (soak test hook).</summary>
    internal static void SoakPointer(float fx, float fy, bool press) => _live?.Pointer(fx * sapp_widthf() / _dpi, fy * (_winH - LiveTop), press);

    internal static void ShowSceneByNumber(int n)
    {
        foreach (var s in Scenes)
            if (s.Number == n) { ShowScene(s); return; }
    }

    static void ShowScene(SceneInfo s)
    {
        _title!.Text = $"{s.Number}. {s.Title}";
        if (LiveScenes.TryGetValue(s.Number, out var make))
        {
            if (!_opened.TryGetValue(s.Number, out var scene))
            {
                scene = make();
                scene.Load();
                _opened[s.Number] = scene;
            }
            _live = scene;
            _liveControls!.ClearChildren();
            foreach (var (label, action) in scene.Controls)
            {
                var b = new Button(label) { CornerRadius = 6, FixedSize = new Vector2(MathF.Max(84, label.Length * 9 + 24), 36) };
                b.Clicked += action;
                _liveControls.AddChild(b);
            }
            _list!.Visible = false;
            _scenePanel!.Parent!.Visible = false;
            _livePage!.Visible = true;
            _back!.Visible = true;
            return;
        }
        _live = null;
        _livePage!.Visible = false;
        _sceneHeading!.Text = s.Title;
        _sceneShows!.Text = s.Shows;
        _sceneState!.Text = $"Not built yet. This scene arrives with milestone {s.Milestone}.";
        _list!.Visible = false;
        _scenePanel!.Parent!.Visible = true;
        _back!.Visible = true;
    }

    static void ShowList()
    {
        _title!.Text = "2D animation showcase";
        _live = null;
        _livePage!.Visible = false;
        _scenePanel!.Parent!.Visible = false;
        _list!.Visible = true;
        _back!.Visible = false;
    }

    [UnmanagedCallersOnly]
    static void Frame()
    {
        SFilesystem.Update();

#if __ANDROID__
        // sapp_dpi_scale() is unreliable on Android: scale from the screen's short side instead, so a phone shows
        // about 400 logical pixels of height and the buttons stay a finger's size on dense screens.
        float dpi = MathF.Max(1f, MathF.Min(sapp_widthf(), sapp_heightf()) / 400f);
#else
        float dpi = sapp_dpi_scale();
#endif
        float winW = sapp_widthf() / dpi;
        float winH = sapp_heightf() / dpi;
        _dpi = dpi; _winH = winH;
        _screen!.PointerScale = dpi;   // touches scaled as the GUI is drawn (Android's input router uses 1 otherwise)

        float dt = (float)stm_sec(stm_laptime(ref _lastTime));
        if (dt > 0.1f) dt = 0.1f;   // a long stall (first frame, debugger) is not replayed

        TestHook.BeforeFrame();
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        Sokol.Effects.EffekseerSystem.Update(TestHook.FixedStep ?? dt);
        if (_live != null)
        {
            _live.Update(TestHook.FixedStep ?? dt);
            // the status text is made four times a second, not every frame (no string per frame)
            _statusAge += dt;
            if (_statusAge >= 0.25f) { _statusAge = 0; _liveStatus!.Text = _live.Status; }
        }
        long b1 = GC.GetAllocatedBytesForCurrentThread();
        TestHook.Phase(0, b1 - b0);
        _screen!.Update(winW, winH, dpi);
        long b2 = GC.GetAllocatedBytesForCurrentThread();
        TestHook.Phase(1, b2 - b1);

        // work that needs passes of its own (layers), before the frame's pass
        if (_live != null && _renderer != null)
            _live.Prepare(_renderer, System.Numerics.Matrix4x4.CreateOrthographicOffCenter(0, winW, 0, winH, -1, 1), 0, 0, winW, MathF.Max(0, winH - LiveTop), sapp_widthf(), sapp_heightf());
        long b3 = GC.GetAllocatedBytesForCurrentThread();
        TestHook.Phase(2, b3 - b2);
        ScreenCapture.BeginFrame(_passAction);
        if (_live != null && _renderer != null)
        {
            var vp = System.Numerics.Matrix4x4.CreateOrthographicOffCenter(0, winW, 0, winH, -1, 1);
            // A scene draws only in its own area (a zoomed one must not cover the bar and the controls above it).
            float areaH = MathF.Max(0, winH - LiveTop);
            sg_apply_scissor_rectf(0, LiveTop * dpi, winW * dpi, areaH * dpi, true);
            // layout clips are cut to the scene's area, and it is put back after them
            _renderer.ScissorX = 0; _renderer.ScissorY = (int)(LiveTop * dpi); _renderer.ScissorW = (int)(winW * dpi); _renderer.ScissorH = (int)(areaH * dpi);
            _live.Draw(_renderer, vp, 0, 0, winW, areaH);
            sg_apply_scissor_rectf(0, 0, winW * dpi, winH * dpi, true);
        }
        long b4 = GC.GetAllocatedBytesForCurrentThread();
        TestHook.Phase(3, b4 - b3);
        if (_vg != IntPtr.Zero)
            _screen.Draw(winW, winH, dpi);
        TestHook.Phase(4, GC.GetAllocatedBytesForCurrentThread() - b4);
        TestHook.WorkDone();
        sg_end_pass();
        ScreenCapture.Commit();
        TestHook.AfterFrame();
    }

    static float _dpi = 1f, _winH, _statusAge = 1f;

    [UnmanagedCallersOnly]
    static void Event(sapp_event* e)
    {
        _screen?.DispatchEvent(e);
        if (_live == null) return;
        float x, y; bool press;
        switch (e->type)
        {
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP:
                _live.PointerUp(e->mouse_x / _dpi, _winH - e->mouse_y / _dpi);
                return;
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_ENDED when e->num_touches > 0:
                _live.PointerUp(e->touches[0].pos_x / _dpi, _winH - e->touches[0].pos_y / _dpi);
                return;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_SCROLL:
            {
                float wx = e->mouse_x / _dpi, wy = _winH - e->mouse_y / _dpi;
                if (wy < _winH - LiveTop) _live.Wheel(wx, wy, -e->scroll_y);
                return;
            }
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN: x = e->mouse_x; y = e->mouse_y; press = true; break;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE: x = e->mouse_x; y = e->mouse_y; press = false; break;
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN when e->num_touches > 0: x = e->touches[0].pos_x; y = e->touches[0].pos_y; press = true; break;
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_MOVED when e->num_touches > 0: x = e->touches[0].pos_x; y = e->touches[0].pos_y; press = false; break;
            default: return;
        }
        float lx = x / _dpi, ly = _winH - y / _dpi;     // logical, origin bottom-left
        if (ly < _winH - LiveTop) _live.Pointer(lx, ly, press);
    }

    [UnmanagedCallersOnly]
    static void Cleanup()
    {
        _renderer?.Dispose();
        Screen.Shutdown();
        if (_vg != IntPtr.Zero) nvgDeleteSokol(_vg);
        Sokol.Effects.EffekseerAnim2D.Uninstall();
        Sokol.Effects.EffekseerSystem.Shutdown();
        SFilesystem.Shutdown();
        sg_shutdown();

        if (Debugger.IsAttached) Environment.Exit(0);
    }

    public static SApp.sapp_desc sokol_main()
    {
        return new SApp.sapp_desc()
        {
            init_cb = &Init,
            frame_cb = &Frame,
            event_cb = &Event,
            cleanup_cb = &Cleanup,
            width = 0,
            height = 0,
            sample_count = 4,
            high_dpi = true,
            window_title = "2D animation showcase",
            icon = { sokol_default = true },
            logger = { func = &slog_func },
        };
    }
}
