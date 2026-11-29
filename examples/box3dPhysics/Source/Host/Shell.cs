// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// The samples' user interface on Sokol.GUI: a C# replacement for the ImGui half of samples/sample.cpp and host/gui.cpp
// (menu bar, info panel with the sample's controls, sample picker, controls/about windows, HUD text, profile panel and
// metrics drawer). Layout fits a phone: the info panel is capped to a fraction of the width and scrolls.

using Sokol.GUI;
using static Sokol.NanoVG;
using GuiVector2 = Sokol.GUI.Vector2;

namespace Box3DSamples;

public static unsafe class Shell
{
    static IntPtr s_vg;
    static Screen? s_screen;
    static float s_dpi = 1f;
    static float s_w, s_h;               // logical window size

    static Panel? s_root;                // the Screen stretches its children over the window: everything sits in this canvas
    static HudLayer? s_hud;
    static MenuBar? s_menu;
    static Panel? s_info;                // right info panel
    static ScrollView? s_infoScroll;
    static Panel? s_infoColumn;          // UI facade host
    static Panel? s_picker;
    static TextBox? s_pickerQuery;
    static ScrollView? s_pickerScroll;
    static Panel? s_pickerList;
    static Panel? s_controlsWindow;
    static Panel? s_aboutWindow;
    static Button? s_showUiButton;       // brings the UI back on touch screens
    static ProfilePanel? s_profile;
    static MetricsDrawer? s_metrics;

    public const float BaseFontSize = 14f;
    public static float FontSizePx => BaseFontSize * s_dpi;
    public static float MenuBarHeightPx => (s_menu != null && SampleHost.Context.showUI ? MenuBar.DefaultHeight : 0f) * s_dpi;
    public static float ProfilePanelWidthPx => ProfilePanel.Width * s_dpi;
    public static float Dpi => s_dpi;
    public static float LogicalWidth => s_w;
    public static float LogicalHeight => s_h;

    static readonly UIColor PanelBack = new UIColor(0.11f, 0.11f, 0.13f, 0.92f);

    public static void Init()
    {
        // NanoVG appends every flush of a frame into one vertex buffer (default 65536 vertices): the sample picker's
        // 209 rows plus the panels can exceed that in one frame, which sokol's validation turns into a panic.
        snvg_desc_t nvgDesc = default;
        nvgDesc.max_vertices = 512 * 1024;
        s_vg = nvgCreateSokolWithDesc(NVG_ANTIALIAS | NVG_STENCIL_STROKES, nvgDesc);
        s_screen = Screen.Initialize(s_vg);
        ThemeManager.Apply(new DarkTheme());
        FontRegistry.Instance.RegisterAsync(s_vg, "sans", "fonts/Roboto-Regular.ttf");
        FontRegistry.Instance.RegisterAsync(s_vg, "bold", "fonts/Roboto-Bold.ttf");
        UI.FontSize = BaseFontSize;

        s_root = new Panel { Layout = new CanvasLayout() };
        s_screen.AddChild(s_root);

        s_hud = new HudLayer();
        s_root!.AddChild(s_hud);

        s_profile = new ProfilePanel { Visible = false };
        s_root!.AddChild(s_profile);
        s_metrics = new MetricsDrawer { Visible = false };
        s_root!.AddChild(s_metrics);

        BuildInfoPanel();
        BuildMenu();
        BuildPicker();
        BuildControlsWindow();
        BuildAboutWindow();

        UI.WindowProvider = ProvideWindow;
        UI.TabProvider = label => s_metrics != null && s_metrics.SampleTab(label);

        s_showUiButton = new Button("Menu") { CornerRadius = 6, Visible = false, FixedSize = new GuiVector2(64, 36) };
        s_showUiButton.Clicked += () => { SampleHost.Context.showUI = true; SampleHost.Context.showText = true; };
        s_root!.AddChild(s_showUiButton);
    }

    public static void Shutdown()
    {
        Screen.Shutdown();
        if (s_vg != IntPtr.Zero) nvgDeleteSokol(s_vg);
        s_vg = IntPtr.Zero;
    }

    sealed class SampleWindow
    {
        public Panel Window = null!;
        public Panel Column = null!;
        public UI.WindowKind Kind;
        public bool Seen;
    }

    static readonly Dictionary<string, SampleWindow> s_windows = new();

    /// <summary>UI.Begin / UI.BeginPopup: the column of a floating window, created on first use.</summary>
    static Panel? ProvideWindow(string title, UI.WindowKind kind)
    {
        var (nx, ny, nw, nh) = UI.TakeNextWindowPlacement();
        if (!s_windows.TryGetValue(title, out var w))
        {
            string display = title;
            int k = display.IndexOf("##", StringComparison.Ordinal);
            if (k >= 0) display = display.Substring(0, k);
            var window = Window(display);
            window.Visible = true;
            var column = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 3f) };
            window.AddChild(new ScrollView { Content = column, Expand = true, CanScrollHorizontal = false });
            w = new SampleWindow { Window = window, Column = column, Kind = kind };
            s_windows[title] = w;
            s_root!.AddChild(window);

            float width = nw ?? (kind == UI.WindowKind.Popup ? 22f * BaseFontSize : 18f * BaseFontSize);
            float height = nh ?? (kind == UI.WindowKind.Popup ? 10f * BaseFontSize : s_h - MenuBar.DefaultHeight - BaseFontSize);
            width = MathF.Min(width, s_w - 16f);
            height = MathF.Min(MathF.Max(height, 6f * BaseFontSize), s_h - MenuBar.DefaultHeight - 16f);
            float x = nx ?? (kind == UI.WindowKind.Popup ? 0.5f * (s_w - width) : 0.5f * BaseFontSize);
            float y = ny ?? (kind == UI.WindowKind.Popup ? 0.35f * s_h - 0.5f * height : MenuBar.DefaultHeight + 0.5f * BaseFontSize);
            window.Position = new GuiVector2(MathF.Max(0f, MathF.Min(x, s_w - width)), MathF.Max(MenuBar.DefaultHeight, y));
            window.FixedSize = new GuiVector2(width, height);
        }
        else if (nx.HasValue || ny.HasValue || nw.HasValue || nh.HasValue)
        {
            // SetNextWindowPos/Size before Begin apply every frame (the Replay viewer follows the metrics drawer)
            var size = w.Window.FixedSize ?? new GuiVector2(18f * BaseFontSize, 20f * BaseFontSize);
            float width = MathF.Min(nw ?? size.X, s_w - 16f);
            float height = MathF.Min(MathF.Max(nh ?? size.Y, 6f * BaseFontSize), s_h - MenuBar.DefaultHeight - 16f);
            var pos = w.Window.Position;
            float x = nx ?? pos.X, y = ny ?? pos.Y;
            w.Window.Position = new GuiVector2(MathF.Max(0f, MathF.Min(x, s_w - width)), MathF.Max(MenuBar.DefaultHeight, y));
            w.Window.FixedSize = new GuiVector2(width, height);
        }
        w.Seen = true;
        return w.Column;
    }

    public static void OnSampleChanged(SampleContext context)
    {
        foreach (var w in s_windows.Values) s_root?.RemoveChild(w.Window);
        s_windows.Clear();
        if (s_infoScroll != null) s_infoScroll.ScrollY = 0;
        s_metrics?.Reset();
    }

    // ── events ──────────────────────────────────────────────────────────────

    /// <summary>Feeds the GUI and reports whether it took the event (the sample and camera skip it then).</summary>
    public static bool HandleEvent(SApp.sapp_event* e, ref bool pointerCapture)
    {
        if (s_screen == null) return false;
        s_screen.DispatchEvent(e);

        switch (e->type)
        {
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN:
                pointerCapture = IsOverUi(e->mouse_x, e->mouse_y);
                return pointerCapture;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP:
            {
                bool was = pointerCapture;
                pointerCapture = false;
                return was;
            }
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE:
                return pointerCapture;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_SCROLL:
                return IsOverUi(e->mouse_x, e->mouse_y);
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_BEGAN:
                if (e->num_touches > 0)
                {
                    pointerCapture = IsOverUi(e->touches[0].pos_x, e->touches[0].pos_y);
                }
                return pointerCapture;
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_MOVED:
                return pointerCapture;
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_ENDED:
            case sapp_event_type.SAPP_EVENTTYPE_TOUCHES_CANCELLED:
            {
                bool was = pointerCapture;
                pointerCapture = false;
                return was;
            }
            case sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN:
            case sapp_event_type.SAPP_EVENTTYPE_KEY_UP:
            case sapp_event_type.SAPP_EVENTTYPE_CHAR:
                // Esc closes the picker even while its filter box has focus.
                if (s_picker != null && s_picker.Visible && e->type == sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN &&
                    e->key_code == sapp_keycode.SAPP_KEYCODE_ESCAPE)
                {
                    ClosePicker();
                    return true;
                }
                // A text field owns the keyboard while it has focus.
                if (s_screen.Focus.Focused is TextBox) return true;
                return false;
        }
        return false;
    }

    /// <summary>Automation: framebuffer-pixel centre of the visible widget whose text (Button / Label / CheckBox) matches.</summary>
    public static bool FindWidgetCenter(string text, out float fx, out float fy)
    {
        fx = fy = 0f;
        if (s_root == null) return false;
        Widget? found = Find(s_root, text);
        if (found == null) return false;
        var p = found.ScreenPosition;
        fx = (p.X + 0.5f * found.Bounds.Width) * s_dpi;
        fy = (p.Y + 0.5f * found.Bounds.Height) * s_dpi;
        return true;
    }

    static Widget? Find(Widget w, string text)
    {
        if (!w.Visible) return null;
        // the last child draws on top, so search it first
        for (int i = w.Children.Count - 1; i >= 0; --i)
        {
            var hit = Find(w.Children[i], text);
            if (hit != null) return hit;
        }
        string? t = w switch
        {
            Button b => b.Text,
            CheckBox c => c.Label,
            Sokol.GUI.RadioButton r => r.Label,
            Label l => l.Text,
            _ => null,
        };
        return t != null && t.Trim() == text ? w : null;
    }

    /// <summary>True when a framebuffer-pixel point lies on a GUI widget (not the 3D view).</summary>
    public static bool IsOverUi(float fx, float fy)
    {
        if (s_screen == null) return false;
        var p = new GuiVector2(fx / s_dpi, fy / s_dpi);
        Widget? hit = s_screen.HitTestDeep(p);
        return hit != null && hit != s_screen && hit != s_root && hit != s_hud;
    }

    // ── per frame ───────────────────────────────────────────────────────────

    /// <summary>Lays out the GUI, runs the info panel's immediate-mode controls and updates the screen (no drawing).</summary>
    public static void Prepare(SampleContext context)
    {
        if (s_screen == null) return;

        s_dpi = sapp_dpi_scale();
#if __ANDROID__
        // sapp_dpi_scale() can lie on Android (1.0): scale from the physical size instead
        s_dpi = MathF.Max(1f, MathF.Min(sapp_widthf(), sapp_heightf()) / 400f);
#endif
        s_w = sapp_widthf() / s_dpi;
        s_h = sapp_heightf() / s_dpi;
        // Pointer and touch events must be scaled like the drawing: the GUI's router otherwise takes 1.0 on Android
        // (sapp_dpi_scale is unreliable there), and every tap then landed far right of the widget touched.
        s_screen.PointerScale = s_dpi;

        FrameProfiler.Begin(FrameProfiler.Phase.UiBuild);
        Layout(context);

        // The info panel content is rebuilt from immediate-mode calls each frame, like ImGui DrawInfoPanel.
        if (context.showUI && context.sample != null)
        {
            UI.SetHost(s_infoColumn);
            UI.BeginFrame();
            try
            {
                DrawInfoPanel(context);
            }
            catch (Exception ex)
            {
                Automation.ReportException(ex, "DrawControls");
            }
            UI.EndFrame();
        }

        // Extra top-level windows of the sample (the Replay viewer adds the Outline panel), and its popups.
        foreach (var w in s_windows.Values) w.Seen = false;
        if (context.showUI && context.sample != null)
        {
            try
            {
                context.sample.DrawSampleWindows();
            }
            catch (Exception ex)
            {
                Automation.ReportException(ex, "DrawSampleWindows");
            }
        }
        foreach (var w in s_windows.Values)
        {
            bool show = w.Seen && context.showUI;
            if (show && !w.Window.Visible) BringToFront(w.Window);
            w.Window.Visible = show;
        }

        if (s_profile != null)
        {
            s_profile.Visible = context.showUI && context.showProfile && context.sample != null && context.sample.HasProfile();
            if (s_profile.Visible) s_profile.Update(context.sample!);
        }
        if (s_metrics != null)
        {
            s_metrics.Visible = context.showUI && context.showMetrics && context.sample != null;
            if (s_metrics.Visible) s_metrics.Update(context.sample!);
        }

        FrameProfiler.End(FrameProfiler.Phase.UiBuild);
        FrameProfiler.Begin(FrameProfiler.Phase.UiLayout);
        s_screen.Update(s_w, s_h, s_dpi);
        FrameProfiler.End(FrameProfiler.Phase.UiLayout);
    }

    public static void Frame(SampleContext context, float dt, sg_swapchain sc)
    {
        if (s_screen == null) return;
        Prepare(context);

        sg_pass_action action = default;
        action.colors[0].load_action = sg_load_action.SG_LOADACTION_LOAD;
        action.depth.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        action.depth.clear_value = 1.0f;
        action.stencil.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        action.stencil.clear_value = 0;
        FrameProfiler.Begin(FrameProfiler.Phase.UiDraw);
        sg_begin_pass(new sg_pass { action = action, swapchain = sc });
        s_screen.Draw(s_w, s_h, s_dpi);
        sg_end_pass();
        FrameProfiler.End(FrameProfiler.Phase.UiDraw);
    }

    /// <summary>Draws the GUI into an offscreen attachment set (screenshots).</summary>
    public static void DrawInto(in sg_attachments attachments)
    {
        if (s_screen == null) return;
        sg_pass_action action = default;
        action.colors[0].load_action = sg_load_action.SG_LOADACTION_LOAD;
        action.depth.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        action.depth.clear_value = 1.0f;
        action.stencil.load_action = sg_load_action.SG_LOADACTION_CLEAR;
        sg_begin_pass(new sg_pass { action = action, attachments = attachments });
        s_screen.Draw(s_w, s_h, s_dpi);
        sg_end_pass();
    }

    static void Layout(SampleContext context)
    {
        bool ui = context.showUI;
        float menuH = MenuBar.DefaultHeight;

        if (s_hud != null)
        {
            s_hud.Position = new GuiVector2(0, 0);
            s_hud.FixedSize = new GuiVector2(s_w, s_h);
            s_hud.ShowHudOnly = !ui && context.showText;
        }

        if (s_menu != null)
        {
            s_menu.Visible = ui;
            s_menu.Position = new GuiVector2(0, 0);
            s_menu.FixedSize = new GuiVector2(s_w, menuH);
        }

        if (s_info != null && context.sample != null)
        {
            // 20 em like the native panel, capped so the 3D view keeps most of a phone screen
            float em = BaseFontSize;
            float width = MathF.Min(context.sample.InfoPanelWidthEm() * em, MathF.Max(220f, 0.46f * s_w));
            width = MathF.Min(width, s_w - 16f);
            s_info.Visible = ui;
            s_info.Position = new GuiVector2(s_w - width - 0.5f * em, menuH + 0.5f * em);
            s_info.FixedSize = new GuiVector2(width, MathF.Max(80f, s_h - menuH - em));
        }

        if (s_profile != null)
        {
            s_profile.Position = new GuiVector2(0.5f * BaseFontSize, menuH + 0.5f * BaseFontSize);
            float maxW = s_info != null && s_info.Visible ? s_w - s_info.FixedSize!.Value.X - 2f * BaseFontSize : s_w - BaseFontSize;
            s_profile.FixedSize = new GuiVector2(MathF.Min(ProfilePanel.Width, MathF.Max(120f, maxW)), MathF.Max(80f, s_h - menuH - BaseFontSize - (s_metrics != null && s_metrics.Visible ? MetricsDrawer.Height : 0f)));
        }

        if (s_metrics != null)
        {
            float right = s_info != null && s_info.Visible ? s_info.FixedSize!.Value.X + BaseFontSize : 0f;
            float h = MathF.Min(MetricsDrawer.Height, 0.45f * s_h);
            s_metrics.Position = new GuiVector2(0.5f * BaseFontSize, s_h - h - 0.5f * BaseFontSize);
            s_metrics.FixedSize = new GuiVector2(MathF.Max(120f, s_w - right - BaseFontSize), h);
        }

        if (s_picker != null && s_picker.Visible)
        {
            float pw = MathF.Min(32f * BaseFontSize, s_w - 16f);
            float ph = MathF.Min(0.8f * s_h, s_h - 16f);
            s_picker.Position = new GuiVector2(0.5f * (s_w - pw), 0.5f * (s_h - ph));
            s_picker.FixedSize = new GuiVector2(pw, ph);
        }

        if (context.openSamplePicker)
        {
            context.openSamplePicker = false;
            OpenPicker();
        }

        // Controls opens at the left side under the menu bar, clear of the info panel on the right
        float infoW = s_info != null && s_info.Visible ? s_info.FixedSize!.Value.X + 1.5f * BaseFontSize : 0f;
        PlaceWindow(s_controlsWindow, context.showControls && ui, MathF.Max(220f, MathF.Min(26f * BaseFontSize, s_w - infoW)), -1f, 0.85f);
        PlaceWindow(s_aboutWindow, s_aboutWindow != null && s_aboutWindow.Visible && ui, 22f * BaseFontSize, 0.5f);

        if (s_showUiButton != null)
        {
            s_showUiButton.Visible = !ui && TouchControls.TouchSeen;
            s_showUiButton.Position = new GuiVector2(s_w - 72f, 8f);
        }
    }

    /// <summary>Sizes a shell window; places it only when it opens (yCenter &lt; 0: left side under the menu bar,
    /// else centered), so a window the user dragged stays where it was put.</summary>
    static void PlaceWindow(Panel? window, bool visible, float width, float yCenter, float heightFraction = 0f)
    {
        if (window == null) return;
        bool opening = visible && !window.Visible;
        if (opening) BringToFront(window);
        window.Visible = visible;
        if (!visible) return;
        float menuH = MenuBar.DefaultHeight;
        float w = MathF.Min(width, s_w - 16f);
        // a window holding a ScrollView measures small: give it a share of the screen instead
        float h = heightFraction > 0f ? heightFraction * s_h : window.PreferredSize(s_screen!.Renderer!).Y;
        h = MathF.Min(yCenter < 0f ? s_h - menuH - BaseFontSize : s_h - 16f, h);
        window.FixedSize = new GuiVector2(w, h);
        if (opening)
        {
            window.Position = yCenter < 0f
                ? new GuiVector2(0.5f * BaseFontSize, menuH + 0.5f * BaseFontSize)
                : new GuiVector2(0.5f * (s_w - w), MathF.Max(8f, yCenter * s_h - 0.5f * h));
        }
        else
        {
            // a resize (rotation, window resize) must not leave the title row off screen
            var p = window.Position;
            window.Position = new GuiVector2(Math.Clamp(p.X, 48f - w, MathF.Max(0f, s_w - 48f)),
                Math.Clamp(p.Y, menuH, MathF.Max(menuH, s_h - 2f * BaseFontSize)));
        }
    }

    // ── info panel (port of DrawInfoPanel) ──────────────────────────────────

    static void BuildInfoPanel()
    {
        s_infoColumn = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 3f), Padding = new Thickness(8) };
        s_infoScroll = new ScrollView { Content = s_infoColumn, Expand = true, CanScrollHorizontal = false };
        s_info = new Panel
        {
            Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 0f),
            BackgroundColor = PanelBack,
            CornerRadius = new CornerRadius(6),
        };
        s_info.AddChild(s_infoScroll);
        s_root!.AddChild(s_info);
    }

    static void HelpMarker(string text) => UI.SetItemTooltip(text);

    static void DrawInfoPanel(SampleContext context)
    {
        SampleEntry entry = SampleRegistry.Get(context.sampleIndex);
        Sample sample = context.sample!;

        UI.TextColored(b3HexColor.b3_colorGoldenRod, entry.Name);
        UI.TextColored(b3HexColor.b3_colorLightGray, entry.Category);
        UI.Separator();

        if (context.pause)
        {
            UI.TextColored(b3HexColor.b3_colorRed, "PAUSED");
            UI.SameLine();
            UI.TextDisabled("(p)");
            UI.Separator();
        }

        float frameMs = (float)(sapp_frame_duration() * 1000.0);
        UI.TextColored(b3HexColor.b3_colorSeaGreen, "frame %.1f ms", frameMs);
        UI.TextColored(b3HexColor.b3_colorSeaGreen, "step %d", sample.m_stepCount);
        UI.Separator();

        b3Pos p = context.camera.m_pivot;
        UI.TextColored(b3HexColor.b3_colorSeaGreen, "pivot m (%.1f, %.1f, %.1f)", p.x, p.y, p.z);
        float yawDeg = B3_RAD_TO_DEG * context.camera.m_yaw;
        float pitchDeg = B3_RAD_TO_DEG * context.camera.m_pitch;
        UI.TextColored(b3HexColor.b3_colorSeaGreen, "yaw/pitch (%.1f, %.1f)", yawDeg, pitchDeg);
        UI.TextColored(b3HexColor.b3_colorSeaGreen, "radius m %.1f, speed m/s %.1f", context.camera.m_radius, context.camera.m_speed);
        UI.Separator();

        // Touch tools: what a tap on the 3D view does (keyboard modifiers on desktop)
        TouchControls.DrawToolControls();

        if (sample.DrawControls())
        {
            UI.Separator();
        }

        if (sample.HasSolverControls() && UI.CollapsingHeader("Solver", true))
        {
            UI.SliderInt("Sub-steps##Solver", ref context.subStepCount, 1, 50);
            HelpMarker("The solver breaks the full step into several sub-steps.\nMore sub-steps usually lead to more accurate results.");

            UI.SliderInt("Bounce Iters##Solver", ref context.restitutionIterations, 0, 8);
            HelpMarker("Iterations for the restitution solver.");

            UI.SliderFloat("Hertz##Solver", ref context.hertz, 5.0f, 240.0f, "%.0f Hz");
            HelpMarker("The number of world steps per second.");

#if !WEB
            if (UI.SliderInt("Workers##Solver", ref context.workerCount, 1, B3_MAX_WORKERS))
            {
                context.workerCount = b3ClampInt(context.workerCount, 1, B3_MAX_WORKERS);
            }
            if (UI.IsItemDeactivatedAfterEdit())
            {
                SampleHost.SelectSample(context, context.sampleIndex, true);
                return;
            }
            HelpMarker("The number worker threads used by the world step.");
#endif

            float recyclingCentimeters = 100.0f * context.recycleDistance;
            if (UI.SliderFloat("Recycle##Solver", ref recyclingCentimeters, 0.0f, 10.0f, "%.1f cm"))
            {
                context.recycleDistance = 0.01f * recyclingCentimeters;
                b3World_SetContactRecycleDistance(sample.m_worldId, context.recycleDistance);
            }
            HelpMarker("The contact recycling distance tolerance.\nSet to zero to disable recycling.");

            UI.Checkbox("Sleep##Solver", ref context.enableSleep);
            HelpMarker("Allow bodies to sleep, reducing simulation CPU cost.");

            UI.Checkbox("Warm Starting##Solver", ref context.enableWarmStarting);
            HelpMarker("Enable solver warm starting which usually improves stacking stability.");

            UI.Checkbox("Continuous##Solver", ref context.enableContinuous);
            HelpMarker("Enable continuous collision detection.");

            UI.Checkbox("Bounce Propagation##Solver", ref context.enableRestitutionPropagation);
            HelpMarker("Enable restitution solver propagation across all touching contacts points");

            if (b3IsAVX2Available())
            {
                UI.Checkbox("SSE2 Fallback##Solver", ref context.enableSSE2Fallback);
                HelpMarker("Use the 4 wide SSE2 path instead of the 8 wide AVX2 path.\nThe simulation is bitwise identical either way.");
            }

            if (UI.Button("Restart"))
            {
                SampleHost.SelectSample(context, context.sampleIndex, true);
                return;
            }
        }

        if (sample.HasSolverControls() && UI.CollapsingHeader("Recording", false))
        {
            UI.TextDisabled("file: %s", context.recordingFile);

            if (sample.m_recording == IntPtr.Zero)
            {
                if (UI.Button("Record (restart)##Recording"))
                {
                    SampleHost.SelectSample(context, context.sampleIndex, true);
                    context.sample!.StartRecording();
                    return;
                }

                if (UI.Button("Record Now##Recording"))
                {
                    sample.StartRecording();
                }

                if (context.savedRecordingFile.Length != 0 && FilePicker.Supported)
                {
                    if (UI.Button("Export...##Recording"))
                    {
                        ReplayFiles.Export(context);
                    }
                    UI.SetItemTooltip("Save %s with the system file picker", System.IO.Path.GetFileName(context.savedRecordingFile));
                }

                if (SampleRegistry.ReplayIndex >= 0 && context.savedRecordingFile.Length != 0)
                {
                    if (UI.Button("Play##Recording"))
                    {
                        context.replayFile = context.savedRecordingFile;
                        SampleHost.SelectSample(context, SampleRegistry.ReplayIndex, false);
                        return;
                    }
                    UI.SetItemTooltip("Open %s in the replay viewer", context.savedRecordingFile);
                }
            }
            else
            {
                if (UI.Button("Stop##Recording"))
                {
                    sample.FinishRecording();
                }
            }

            if (sample.m_recording != IntPtr.Zero)
            {
                float kilobytes = b3Recording_GetSize(sample.m_recording) / 1024.0f;
                int steps = sample.m_stepCount - sample.m_recordStartStep;
                if (kilobytes < 1024.0f)
                    UI.TextColored(b3HexColor.b3_colorRed, "recording %d steps, %.0f KB", steps, kilobytes);
                else
                    UI.TextColored(b3HexColor.b3_colorRed, "recording %d steps, %.1f MB", steps, kilobytes / 1024.0f);
            }
        }

        // The native app keeps these sliders in its Render menu; Sokol.GUI menus hold no sliders, so they live here.
        if (UI.CollapsingHeader("Render", false))
        {
            DrawRenderControls(context);
        }
    }

    static readonly string[] s_gtaoQualityNames = { "Medium", "High", "Ultra" };
    static readonly string[] s_debugViewNames = { "0 - lit", "1 - view-space distance", "2 - CSM cascade", "3 - view-space normal", "4 - raw GTAO" };

    static void DrawRenderControls(SampleContext ctx)
    {
        UI.Checkbox("Shadows##Render", ref ctx.enableShadows);

        float splitNear = GetShadowSplitNear();
        if (UI.SliderFloat("Cascade Start", ref splitNear, 0.1f, 30.0f, "%.1f m"))
        {
            SetShadowSplits(splitNear, GetShadowSplitFar());
        }

        float splitFar = GetShadowSplitFar();
        if (UI.SliderFloat("Cascade Range", ref splitFar, 10.0f, 200.0f, "%.0f m"))
        {
            SetShadowSplitFar(splitFar);
        }

        float lambda = GetShadowSplitLambda();
        if (UI.SliderFloat("Distribution", ref lambda, 0.0f, 1.0f, "%.2f"))
        {
            SetShadowSplitLambda(lambda);
        }

        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            UI.TextDisabled("csm %d  far %.1f m  texel %.0f mm", i, GetCascadeFarViewZ(i), 1000.0f * GetCascadeTexelWorld(i));
        }

        if (RendererSupportsGtao())
        {
            UI.Checkbox("GTAO##Render", ref ctx.enableGtao);
            GtaoTraceParams p = GetGtaoTraceParams();
            int quality = (int)p.quality;
            if (UI.Combo("GTAO Quality", ref quality, s_gtaoQualityNames))
            {
                p.quality = (AmbientOcclusionQuality)quality;
                SetGtaoTraceParams(p);
            }
        }

        bool ibl = GetIblEnabled();
        if (UI.Checkbox("IBL##Render", ref ibl))
        {
            SetIblEnabled(ibl);
        }

        EdgeOverlayParams edgeParams = GetEdgeOverlayParams();
        if (UI.Checkbox("Hull Edges##Render", ref edgeParams.showHulls)) SetEdgeOverlayParams(edgeParams);
        if (UI.Checkbox("Edge Convexity##Render", ref edgeParams.showEdgeConvexity)) SetEdgeOverlayParams(edgeParams);
        if (UI.SliderFloat("Edge Alpha", ref edgeParams.alphaScale, 0.0f, 4.0f, "%.2f")) SetEdgeOverlayParams(edgeParams);

        float ev = GetExposure();
        if (UI.SliderFloat("Exposure", ref ev, -8.0f, 4.0f, "%.2f")) SetExposure(ev);

        Sun sun = GetSun();
        if (UI.SliderFloat("Sun", ref sun.strength, 0.0f, 1.0f, "%.2f")) SetSun(sun);

        UI.SliderFloat("Draw Distance", ref ctx.drawDistance, 10.0f, Camera.kViewDistance, "%.0f m");

        float scale = GetRenderScale();
        if (UI.SliderFloat("Render Scale", ref scale, 0.25f, 1.0f, "%.2f"))
        {
            SetRenderScale(scale);
        }
        UI.SetItemTooltip("Fraction of the screen resolution the 3D view renders at (phones default below 1)");

        UI.Combo("Debug View", ref ctx.debugView, s_debugViewNames);
    }

    /// <summary>GTAO needs compute shaders (not on WebGL2 / GLES3).</summary>
    public static bool RendererSupportsGtao() => sg_query_features().compute;

    // ── menu bar (port of DrawMenuBar) ──────────────────────────────────────

    static MenuItem Item(string label, Action onClick, string? shortcut = null, Func<bool>? check = null) =>
        new MenuItem { Label = label, OnClick = onClick, Shortcut = shortcut, Checked = check };

    static MenuItem Sep() => new MenuItem { IsSep = true };

    static void BuildMenu()
    {
        var ctx = SampleHost.Context;
        s_menu = new MenuBar { ShowCheckBoxes = true };

        var sim = s_menu.AddMenu("Sim");
        sim.Items.Add(Item("Pause", () => ctx.pause = !ctx.pause, "P", () => ctx.pause));
        sim.Items.Add(Item("Single Step", () => ctx.singleStep += 1, "."));
        sim.Items.Add(Item("Restart", () => SampleHost.SelectSample(ctx, ctx.sampleIndex, true), "R"));
        sim.Items.Add(Sep());
        sim.Items.Add(Item("Previous Sample", () => SampleHost.SelectSample(ctx, (ctx.sampleIndex + SampleRegistry.Count - 1) % SampleRegistry.Count, false), "["));
        sim.Items.Add(Item("Next Sample", () => SampleHost.SelectSample(ctx, (ctx.sampleIndex + 1) % SampleRegistry.Count, false), "]"));
        sim.Items.Add(Sep());
        sim.Items.Add(Item("Reset Profile", () => ctx.sample?.ResetProfile()));
        sim.Items.Add(Item("Dump Mem Stats", () => { if (ctx.sample != null) b3World_DumpMemoryStats(ctx.sample.m_worldId); }));
#if __ANDROID__
        // Android: this repo's sokol_app finishes the activity on quit (iOS apps do not quit themselves; web has no quit)
        sim.Items.Add(Sep());
        sim.Items.Add(Item("Quit", () => sapp_request_quit()));
#elif !WEB && !__IOS__
        sim.Items.Add(Sep());
        sim.Items.Add(Item("Quit", () => sapp_request_quit(), "Ctrl+Q"));
#endif

        var view = s_menu.AddMenu("View");
        view.Items.Add(Item("Hide UI", () => ctx.showUI = false, "Tab"));
        view.Items.Add(Item("Hide UI and Text", () => { ctx.showUI = false; ctx.showText = false; }, "Shift+Tab"));
        view.Items.Add(Item("Frame Selection", () => SampleHost.FrameSelection(ctx), "F"));
        view.Items.Add(Item("Reset Camera", () => ctx.sample?.FocusHome(), "Home"));
#if WEB
        view.Items.Add(DrawFlag("Shapes", d => d->drawShapes, (d, v) => d->drawShapes = v));
#else
        view.Items.Add(DrawFlag("Shapes", d => &d->drawShapes));
#endif
        view.Items.Add(new MenuItem
        {
            Label = "Transparency",
            SubItems = new List<MenuItem>
            {
                Item("Dynamic", () => ctx.transparentDynamic = !ctx.transparentDynamic, null, () => ctx.transparentDynamic),
                Item("Kinematic", () => ctx.transparentKinematic = !ctx.transparentKinematic, null, () => ctx.transparentKinematic),
            },
        });
#if WEB
        view.Items.Add(DrawFlag("Joints", d => d->drawJoints, (d, v) => d->drawJoints = v));
        view.Items.Add(DrawFlag("Joint Extras", d => d->drawJointExtras, (d, v) => d->drawJointExtras = v));
        view.Items.Add(DrawFlag("Bounds", d => d->drawBounds, (d, v) => d->drawBounds = v));
        view.Items.Add(DrawFlag("Mass", d => d->drawMass, (d, v) => d->drawMass = v));
        view.Items.Add(DrawFlag("Sleep", d => d->drawSleep, (d, v) => d->drawSleep = v));
        view.Items.Add(DrawFlag("Body Names", d => d->drawBodyNames, (d, v) => d->drawBodyNames = v));
        view.Items.Add(DrawFlag("Graph Colors", d => d->drawGraphColors, (d, v) => d->drawGraphColors = v));
        view.Items.Add(DrawFlag("Islands", d => d->drawIslands, (d, v) => d->drawIslands = v));
        view.Items.Add(Sep());
        view.Items.Add(DrawFlag("Contact Points", d => d->drawContacts, (d, v) => d->drawContacts = v));
        view.Items.Add(DrawFlag("Contact Normals", d => d->drawContactNormals, (d, v) => d->drawContactNormals = v));
        view.Items.Add(DrawFlag("Contact Features", d => d->drawContactFeatures, (d, v) => d->drawContactFeatures = v));
        view.Items.Add(DrawFlag("Contact Forces", d => d->drawContactForces, (d, v) => d->drawContactForces = v));
#else
        view.Items.Add(DrawFlag("Joints", d => &d->drawJoints));
        view.Items.Add(DrawFlag("Joint Extras", d => &d->drawJointExtras));
        view.Items.Add(DrawFlag("Bounds", d => &d->drawBounds));
        view.Items.Add(DrawFlag("Mass", d => &d->drawMass));
        view.Items.Add(DrawFlag("Sleep", d => &d->drawSleep));
        view.Items.Add(DrawFlag("Body Names", d => &d->drawBodyNames));
        view.Items.Add(DrawFlag("Graph Colors", d => &d->drawGraphColors));
        view.Items.Add(DrawFlag("Islands", d => &d->drawIslands));
        view.Items.Add(Sep());
        view.Items.Add(DrawFlag("Contact Points", d => &d->drawContacts));
        view.Items.Add(DrawFlag("Contact Normals", d => &d->drawContactNormals));
        view.Items.Add(DrawFlag("Contact Features", d => &d->drawContactFeatures));
        view.Items.Add(DrawFlag("Contact Forces", d => &d->drawContactForces));
#endif
        view.Items.Add(new MenuItem
        {
            Label = "Anchor",
            SubItems = new List<MenuItem>
            {
                Item("Anchor A", () => GetGuiDraw()->drawAnchorA = true, null, () => GetGuiDraw()->drawAnchorA),
                Item("Anchor B", () => GetGuiDraw()->drawAnchorA = false, null, () => !GetGuiDraw()->drawAnchorA),
            },
        });
        view.Items.Add(Sep());
        view.Items.Add(Item("Metrics", () => ctx.showMetrics = !ctx.showMetrics, "M", () => ctx.showMetrics));
        view.Items.Add(Item("Profile", () => ctx.showProfile = !ctx.showProfile, "I", () => ctx.showProfile));

        var render = s_menu.AddMenu("Render");
        render.Items.Add(Item("Shadows", () => ctx.enableShadows = !ctx.enableShadows, null, () => ctx.enableShadows));
        render.Items.Add(Item("GTAO", () => ctx.enableGtao = !ctx.enableGtao, null, () => ctx.enableGtao && RendererSupportsGtao()));
        render.Items.Add(Item("IBL", () => SetIblEnabled(!GetIblEnabled()), null, () => GetIblEnabled()));
        render.Items.Add(Item("Hull Edges", () => { var p = GetEdgeOverlayParams(); p.showHulls = !p.showHulls; SetEdgeOverlayParams(p); }, null, () => GetEdgeOverlayParams().showHulls));
        render.Items.Add(Item("Edge Convexity", () => { var p = GetEdgeOverlayParams(); p.showEdgeConvexity = !p.showEdgeConvexity; SetEdgeOverlayParams(p); }, null, () => GetEdgeOverlayParams().showEdgeConvexity));
        render.Items.Add(Sep());
        var debugItems = new List<MenuItem>();
        for (int i = 0; i < s_debugViewNames.Length; ++i)
        {
            int index = i;
            debugItems.Add(Item(s_debugViewNames[i], () => ctx.debugView = index, null, () => ctx.debugView == index));
        }
        render.Items.Add(new MenuItem { Label = "Debug View", SubItems = debugItems });
        render.Items.Add(Item("More in the panel: Render", () => { }));

        var samples = s_menu.AddMenu("Samples");
        samples.Items.Add(Item("Find Sample...", () => OpenPicker(), "Ctrl+O"));
        samples.Items.Add(Sep());
        RebuildSamplesMenu(samples);

        if (SampleRegistry.ReplayIndex >= 0)
        {
            var replay = s_menu.AddMenu("Replay");
            replay.Items.Add(Item("Open...", () => ReplayFiles.OpenPicker(ctx)));
            replay.Items.Add(Item("Recent recordings", () => OpenReplayPicker()));
        }

        var help = s_menu.AddMenu("Help");
        help.Items.Add(Item("Controls", () => ctx.showControls = !ctx.showControls, "?", () => ctx.showControls));
        help.Items.Add(Item("About", () => { if (s_aboutWindow != null) s_aboutWindow.Visible = !s_aboutWindow.Visible; }, null, () => s_aboutWindow != null && s_aboutWindow.Visible));

        s_root!.AddChild(s_menu);
    }

#if WEB
    // The web Box3D binding keeps the b3DebugDraw bools as byte-backed properties (no address to take).
    delegate bool FlagGet(b3DebugDraw* d);
    delegate void FlagSet(b3DebugDraw* d, bool value);

    static MenuItem DrawFlag(string label, FlagGet get, FlagSet set) =>
        Item(label, () => { b3DebugDraw* d = GetGuiDraw(); set(d, !get(d)); }, null, () => get(GetGuiDraw()));
#else
    delegate bool* FlagFn(b3DebugDraw* d);

    static MenuItem DrawFlag(string label, FlagFn flag) =>
        Item(label, () => { bool* f = flag(GetGuiDraw()); *f = !*f; }, null, () => *flag(GetGuiDraw()));
#endif

    static void RebuildSamplesMenu(MenuBar.MenuEntry samples)
    {
        if (samples.Items.Count > 2) return; // built once: the registry does not change at run time
        var ctx = SampleHost.Context;
        int i = 0;
        while (i < SampleRegistry.Count)
        {
            string category = SampleRegistry.Get(i).Category;
            var items = new List<MenuItem>();
            while (i < SampleRegistry.Count && SampleRegistry.Get(i).Category == category)
            {
                int index = i;
                items.Add(Item(SampleRegistry.Get(i).Name, () => SampleHost.SelectSample(ctx, index, false), null, () => ctx.sampleIndex == index));
                ++i;
            }
            samples.Items.Add(new MenuItem { Label = category, SubItems = items });
        }
    }

    // ── sample picker (port of DrawSamplePicker) ────────────────────────────

    static readonly List<int> s_filtered = new();

    static void BuildPicker()
    {
        s_picker = new Panel
        {
            Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 6f),
            Padding = new Thickness(10),
            BackgroundColor = new UIColor(0.09f, 0.09f, 0.11f, 0.98f),
            BorderColor = new UIColor(0.35f, 0.35f, 0.4f, 1f),
            BorderWidth = 1f,
            CornerRadius = new CornerRadius(8),
            DrawShadow = true,
            Visible = false,
        };

        var header = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f) };
        s_pickerQuery = new TextBox { Expand = true, Placeholder = "Type to filter samples" };
        s_pickerQuery.TextChanged += q => RebuildPicker(q);
        s_pickerQuery.Submitted += () => { if (s_filtered.Count > 0) PickSample(s_filtered[0]); };
        var close = new Button("Close") { CornerRadius = 4 };
        close.Clicked += ClosePicker;
        header.AddChild(s_pickerQuery);
        header.AddChild(close);
        s_picker.AddChild(header);

        s_pickerList = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 2f) };
        s_pickerScroll = new ScrollView { Content = s_pickerList, Expand = true, CanScrollHorizontal = false };
        s_picker.AddChild(s_pickerScroll);
        s_root!.AddChild(s_picker);
    }

    /// <summary>A window that opens comes to the front (children draw in order, the last one on top).</summary>
    static void BringToFront(Widget w)
    {
        if (s_root == null || w.Parent != s_root) return;
        var children = s_root.Children;
        if (children.Count > 0 && children[children.Count - 1] == w) return;
        s_root.RemoveChild(w);
        s_root.AddChild(w);
    }

    public static void OpenPicker()
    {
        if (s_picker == null || s_pickerQuery == null) return;
        BringToFront(s_picker);
        SampleHost.Context.showUI = true;
        s_pickerQuery.Text = "";
        RebuildPicker("");
        s_picker.Visible = true;
        if (s_pickerScroll != null) s_pickerScroll.ScrollY = 0;
        s_screen!.Focus.SetFocus(s_pickerQuery);
    }

    /// <summary>Replay > Open: the recordings (*.b3rec) in the app's data folder, in the picker window.</summary>
    public static void OpenReplayPicker()
    {
        if (s_picker == null || s_pickerList == null || s_pickerQuery == null) return;
        SampleHost.Context.showUI = true;
        s_pickerList.ClearChildren();
        s_filtered.Clear();
        string dir = SampleContext.DataFolder;
        string[] files;
        try { files = System.IO.Directory.GetFiles(dir, "*.b3rec"); } catch { files = Array.Empty<string>(); }
        Array.Sort(files, StringComparer.Ordinal);
        s_pickerList.AddChild(new Label { Text = files.Length == 0 ? "No recordings yet in " + dir : "Recordings in " + dir, ForeColor = UI.ToUi(b3HexColor.b3_colorGoldenRod) });
        foreach (string f in files)
        {
            string path = f;
            var b = new Button(System.IO.Path.GetFileName(f)) { Align = TextAlign.Left, CornerRadius = 3, FixedSize = new GuiVector2(0, 30) };
            b.Clicked += () =>
            {
                ClosePicker();
                SampleHost.Context.replayFile = path;
                if (SampleRegistry.ReplayIndex >= 0) SampleHost.SelectSample(SampleHost.Context, SampleRegistry.ReplayIndex, false);
            };
            s_pickerList.AddChild(b);
        }
        s_picker.Visible = true;
        BringToFront(s_picker);
    }

    public static void ClosePicker()
    {
        if (s_picker != null) s_picker.Visible = false;
        if (s_screen != null && s_screen.Focus.Focused == s_pickerQuery) s_screen.Focus.ClearFocus();
    }

    static void PickSample(int index)
    {
        ClosePicker();
        SampleHost.SelectSample(SampleHost.Context, index, false);
    }

    /// <summary>Subsequence fuzzy match (port of FuzzyScore): higher is better, -1 if not a subsequence.</summary>
    static int FuzzyScore(string needle, string haystack)
    {
        if (needle.Length == 0) return 0;
        int score = 0, h = 0, run = 0;
        bool prevMatched = false;
        for (int n = 0; n < needle.Length; ++n)
        {
            char nc = char.ToLowerInvariant(needle[n]);
            bool found = false;
            while (h < haystack.Length)
            {
                char hc = char.ToLowerInvariant(haystack[h]);
                bool wordStart = h == 0 || haystack[h - 1] == ' ' || haystack[h - 1] == ':' || haystack[h - 1] == '_';
                if (hc == nc)
                {
                    score += 1;
                    if (h == 0) score += 8;
                    if (wordStart) score += 4;
                    if (prevMatched) { run += 1; score += 2 * run; } else run = 0;
                    prevMatched = true;
                    ++h;
                    found = true;
                    break;
                }
                prevMatched = false;
                ++h;
            }
            if (!found) return -1;
        }
        return score;
    }

    static void RebuildPicker(string query)
    {
        if (s_pickerList == null) return;
        s_pickerList.ClearChildren();
        s_filtered.Clear();

        var scored = new List<(int score, int index)>();
        for (int i = 0; i < SampleRegistry.Count; ++i)
        {
            var e = SampleRegistry.Get(i);
            int s = Math.Max(FuzzyScore(query, e.Name), FuzzyScore(query, e.Category + ": " + e.Name));
            if (s >= 0) scored.Add((s, i));
        }
        if (query.Length > 0) scored.Sort((a, b) => b.score != a.score ? b.score.CompareTo(a.score) : a.index.CompareTo(b.index));

        string? lastCategory = null;
        foreach (var (_, index) in scored)
        {
            var e = SampleRegistry.Get(index);
            s_filtered.Add(index);
            if (query.Length == 0 && e.Category != lastCategory)
            {
                lastCategory = e.Category;
                s_pickerList.AddChild(new Label { Text = e.Category, ForeColor = UI.ToUi(b3HexColor.b3_colorGoldenRod), Margin = new Thickness(0, 6, 0, 2) });
            }
            string text = query.Length == 0 ? "   " + e.Name : e.Category + " : " + e.Name;
            var b = new Button(text) { Align = TextAlign.Left, CornerRadius = 3, FixedSize = new GuiVector2(0, 30) };
            if (index == SampleHost.Context.sampleIndex) b.ForeColor = UI.ToUi(b3HexColor.b3_colorGoldenRod);
            int captured = index;
            b.Clicked += () => PickSample(captured);
            s_pickerList.AddChild(b);
        }
    }

    // ── controls / about windows ────────────────────────────────────────────

    static Panel Window(string title)
    {
        var w = new Panel
        {
            Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 4f),
            Padding = new Thickness(10),
            BackgroundColor = new UIColor(0.09f, 0.09f, 0.11f, 0.97f),
            BorderColor = new UIColor(0.35f, 0.35f, 0.4f, 1f),
            BorderWidth = 1f,
            CornerRadius = new CornerRadius(8),
            DrawShadow = true,
            Visible = false,
        };
        var head = new DragBar { Target = w, Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f) };
        head.AddChild(new Label { Text = title, ForeColor = UI.ToUi(b3HexColor.b3_colorGoldenRod), Expand = true });
        var close = new Button("Close") { CornerRadius = 4 };
        close.Clicked += () =>
        {
            w.Visible = false;
            if (w == s_controlsWindow) SampleHost.Context.showControls = false;
        };
        head.AddChild(close);
        w.AddChild(head);
        return w;
    }

    /// <summary>A window's title row: dragging it moves the window (the Close button keeps its clicks).</summary>
    sealed class DragBar : Panel
    {
        public Panel? Target;
        bool _dragging;
        GuiVector2 _offset;

        public override Widget? HitTestDeep(GuiVector2 screenPoint)
        {
            var hit = base.HitTestDeep(screenPoint);
            return hit is Button ? hit : hit != null ? this : null;
        }

        public override bool OnMouseDown(MouseEvent e)
        {
            if (Target?.Parent == null) return false;
            BringToFront(Target);
            var p = Target.Parent.ToLocal(e.Position);
            _offset = new GuiVector2(p.X - Target.Position.X, p.Y - Target.Position.Y);
            _dragging = true;
            return true;
        }

        public override bool OnMouseMove(MouseEvent e)
        {
            if (!_dragging || Target?.Parent == null) return false;
            var p = Target.Parent.ToLocal(e.Position);
            float w = Target.FixedSize?.X ?? Target.Bounds.Width;
            // keep a grabbable part of the title row on screen
            float x = Math.Clamp(p.X - _offset.X, 48f - w, s_w - 48f);
            float y = Math.Clamp(p.Y - _offset.Y, MenuBar.DefaultHeight, s_h - 2f * BaseFontSize);
            Target.Position = new GuiVector2(x, y);
            return true;
        }

        public override bool OnMouseUp(MouseEvent e)
        {
            _dragging = false;
            return false;
        }
    }

    static void Row(Panel table, string key, string desc)
    {
        var row = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 8f) };
        row.AddChild(new Label { Text = key, FixedSize = new GuiVector2(140, 0), ForeColor = UI.ToUi(b3HexColor.b3_colorLightSkyBlue) });
        // wraps instead of clipping when the window is narrow (phones, a user-sized window)
        row.AddChild(new Label { Text = desc, Expand = true, Wrap = TextWrap.Wrap });
        table.AddChild(row);
    }

    static void BuildControlsWindow()
    {
        s_controlsWindow = Window("Controls");
        var column = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 2f) };
#if __ANDROID__ || __IOS__
        column.AddChild(new Label { Text = "Touch", ForeColor = UI.ToUi(b3HexColor.b3_colorSilver) });
        Row(column, "One finger drag", "Orbit camera");
        Row(column, "Two finger drag", "Pan camera");
        Row(column, "Pinch", "Zoom");
        Row(column, "Tap", "Select body (or the tool chosen in the panel)");
        Row(column, "Tool: Grab", "Drag a body with the mouse joint");
        Row(column, "Tool: Shoot", "Tap to launch a ball");
        column.AddChild(new Separator());
#endif
        column.AddChild(new Label { Text = "Keyboard", ForeColor = UI.ToUi(b3HexColor.b3_colorSilver) });
        Row(column, "Tab", "Show / hide UI");
        Row(column, "Shift+Tab", "Show / hide UI and text");
        Row(column, "M", "Show / hide metrics");
        Row(column, "I", "Show / hide profile");
        Row(column, "P", "Pause / resume");
        Row(column, ".", "Single step (Shift: 5)");
        Row(column, ",", "Step back, replay only (Shift: 5)");
        Row(column, "R", "Restart sample");
        Row(column, "[  ]", "Previous / next sample");
        Row(column, "Ctrl+O", "Open sample picker");
        Row(column, "F", "Frame selection");
        Row(column, "Home", "Reset camera");
        Row(column, "?", "Show / hide controls");
        Row(column, "Esc", "Cancel / close");
        Row(column, "Ctrl+Q", "Quit");
        column.AddChild(new Separator());
        column.AddChild(new Label { Text = "Mouse", ForeColor = UI.ToUi(b3HexColor.b3_colorSilver) });
        Row(column, "Left click", "Select body/shape");
        Row(column, "Ctrl + left drag", "Move bodies (mouse joint)");
        Row(column, "Alt + left drag", "Orbit camera");
        Row(column, "Alt + middle drag", "Pan camera");
        Row(column, "Alt + right drag", "Zoom (dolly)");
        Row(column, "Right drag", "Fly look (WASD, Q / E to move)");
        Row(column, "Scroll", "Zoom");
        Row(column, "Shift + left", "Shoot (Ctrl spin, Alt ragdoll)");
        var scroll = new ScrollView { Content = column, Expand = true, CanScrollHorizontal = false };
        s_controlsWindow.AddChild(scroll);
        s_root!.AddChild(s_controlsWindow);
    }

    static void BuildAboutWindow()
    {
        s_aboutWindow = Window("About");
        b3Version version = b3GetVersion();
        s_aboutWindow.AddChild(new Label { Text = $"Box3D {version.major}.{version.minor}.{version.revision}" });
        s_aboutWindow.AddChild(new Label { Text = "github.com/erincatto/box3d" });
        s_aboutWindow.AddChild(new Label { Text = "C# samples on Sokol.NET" });
        s_root!.AddChild(s_aboutWindow);
    }

    // ── HUD: text arena + minimal hidden-UI HUD ─────────────────────────────

    sealed class HudLayer : Widget
    {
        public bool ShowHudOnly;

        public override bool HitTest(GuiVector2 localPoint) => false;

        public override GuiVector2 PreferredSize(Sokol.GUI.Renderer renderer) => FixedSize ?? new GuiVector2(0, 0);

        public override void Draw(Sokol.GUI.Renderer r)
        {
            if (!Visible) return;
            var ctx = SampleHost.Context;
            if (ShowHudOnly && ctx.sample != null)
            {
                SampleEntry entry = SampleRegistry.Get(ctx.sampleIndex);
                DrawScreenString(5, (int)(0.5f * FontSizePx), MakeColor(b3HexColor.b3_colorYellow), $"{entry.Category} : {entry.Name}");
                if (ctx.pause)
                {
                    DrawScreenString(5, (int)(3.0f * FontSizePx), MakeColor(b3HexColor.b3_colorRed), "****PAUSED****");
                }
                DrawScreenString(5, ctx.camera.m_height - (int)(1.5f * FontSizePx), MakeColor(b3HexColor.b3_colorSeaGreen),
                    CFormat.Format("%.1f ms  step %d", 1000.0f * (float)sapp_frame_duration(), ctx.sample.m_stepCount));
            }

            TouchControls.DrawOverlay(r, ctx);

            int count = GetTextCount();
            if (count == 0) return;
            CameraState cs = GetCameraState();
            IntPtr vg = r.VGContext;
            r.SetFont("sans");
            r.SetFontSize(BaseFontSize);
            r.SetTextAlign(TextHAlign.Left, TextVAlign.Top);
            for (int i = 0; i < count; ++i)
            {
                TextEntry* e = GetTextAt(i);
                if (e == null || e->text == null) continue;
                // world labels are drawn by the 3D text pass (WorldText), as in the native host's RenderText
                if (e->space == TEXT_SPACE_WORLD) continue;
                if (!ResolveTextScreenPos(*e, cs.view, cs.proj, cs.viewportW, cs.viewportH, out float sx, out float sy)) continue;
                string? text = Marshal.PtrToStringUTF8((IntPtr)e->text);
                if (string.IsNullOrEmpty(text)) continue;
                float x = sx / Dpi, y = sy / Dpi;
                // a dark halo keeps white labels readable over a bright sky
                nvgFillColor(vg, nvgRGBAf(0f, 0f, 0f, 0.6f * e->color.w));
                nvgText(vg, x + 1f, y + 1f, text, null!);
                // the native app hands these bytes to ImGui unconverted
                nvgFillColor(vg, nvgRGBAf(e->color.x, e->color.y, e->color.z, e->color.w));
                nvgText(vg, x, y, text, null!);
            }
        }
    }
}
