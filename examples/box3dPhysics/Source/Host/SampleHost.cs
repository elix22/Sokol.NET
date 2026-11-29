// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/main.cpp (Box3D samples): the sokol_app callbacks, the frame loop, event routing between the
// Sokol.GUI shell and the camera/sample, and SelectSample / FrameSelection from sample.cpp.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Sokol.GUI;
using static Sokol.SGlue;

namespace Box3DSamples;

public static unsafe class SampleHost
{
    static readonly SampleContext s_context = new SampleContext();
    public static SampleContext Context => s_context;
    static int s_frame;
    static int s_frameLimit = -1;
    static int s_sampleOverride = -1;
    static bool s_openReplay;
    static readonly Stopwatch s_clock = Stopwatch.StartNew();
    static int s_windowW = 1600, s_windowH = 900;
    static bool s_noUi;

    // A mouse press that started on the GUI keeps routing to the GUI until it is released.
    static bool s_uiPointerCapture;

    public static void Log(string message)
    {
#if WEB
        // The web build is compiled without DEBUG (the builder passes DefineConstants=WEB), so SLog.Info is compiled
        // out there: the sweep / test lines go straight to the native sokol logger (the browser console).
        SLog.slog_func_native("box3d", 3, 0, message, 0, "", null);
#else
        SLog.Info(message, "box3d");
#endif
#if __ANDROID__ && !DEBUG
        // SLog.Info is compiled out of Release builds: logcat keeps the sweep / test lines readable on phones
        AndroidLog(4, "box3d", message);
#endif
    }

#if __ANDROID__
    [DllImport("log", EntryPoint = "__android_log_write")]
    static extern int AndroidLog(int prio, string tag, string text);
#endif

    // Work handed back to the frame thread (file picker reads finish on a worker).
    static readonly System.Collections.Concurrent.ConcurrentQueue<Action> s_mainThread = new();
    public static void RunOnMainThread(Action a) => s_mainThread.Enqueue(a);

    public static SApp.sapp_desc sokol_main()
    {
#if !WEB && !__ANDROID__ && !__IOS__
        // the window size is needed before the app starts (desktop only); everything else is parsed in Init
        string[] cl = Environment.GetCommandLineArgs();
        for (int i = 1; i + 2 < cl.Length; ++i)
        {
            if (cl[i] == "--window") { s_windowW = int.Parse(cl[i + 1]); s_windowH = int.Parse(cl[i + 2]); }
        }
#endif

        return new SApp.sapp_desc
        {
            init_cb = &Init,
            frame_cb = &Frame,
            event_cb = &Event,
            cleanup_cb = &Cleanup,
            width = s_windowW,
            height = s_windowH,
            // No swap-chain MSAA. The renderer runs MSAA in its own scene target.
            sample_count = 1,
            high_dpi = true,
            // vsync everywhere (macOS forces it anyway); the simulation keeps its own rate through holdStep
            swap_interval = 1,
            window_title = "Box3D Samples",
            icon = { sokol_default = true },
            logger = { func = &SLog.slog_func },
#if !WEB && !__ANDROID__ && !__IOS__
            // GL 4.5 for glClipControl (reverse-Z) on desktop Linux. Ignored on Metal / D3D11.
            gl = { major_version = 4, minor_version = 5 },
#elif __ANDROID__
            // GLES 3.1: storage buffers and compute (the renderer's instancing and GTAO)
            gl = { major_version = 3, minor_version = 1 },
#endif
        };
    }

    /// <summary>
    /// Command line, plus the words of &lt;DataFolder&gt;/automation.txt when it exists (deleted after reading): phones get
    /// their test arguments that way, since a NativeAOT app launched on iOS/Android does not see launch arguments.
    /// </summary>
    static string[] GetArgs()
    {
        var list = new List<string>(Environment.GetCommandLineArgs());
        if (list.Count == 0) list.Add("app");
        try
        {
            string path = System.IO.Path.Combine(SampleContext.DataFolder, "automation.txt");
            if (System.IO.File.Exists(path))
            {
                string text = System.IO.File.ReadAllText(path);
                System.IO.File.Delete(path);
                // words, with "double quoted" phrases kept together
                var m = System.Text.RegularExpressions.Regex.Matches(text, "\"([^\"]*)\"|(\\S+)");
                foreach (System.Text.RegularExpressions.Match w in m) list.Add(w.Groups[1].Success ? w.Groups[1].Value : w.Groups[2].Value);
            }
        }
        catch
        {
        }
        return list.ToArray();
    }

    static void ParseArgs()
    {
#if !WEB
        string[] argv = GetArgs();
        for (int i = 1; i < argv.Length; ++i)
        {
            if (argv[i] == "--frames" && i + 1 < argv.Length) s_frameLimit = int.Parse(argv[++i]);
            else if (argv[i] == "--sample" && i + 1 < argv.Length) s_sampleOverride = int.Parse(argv[++i]);
            else if (argv[i] == "--replay" && i + 1 < argv.Length) { s_context.replayFile = argv[++i]; s_openReplay = true; }
            else if (argv[i] == "--zup") s_context.viewZUp = true;
            else if (argv[i] == "--window" && i + 2 < argv.Length) { s_windowW = int.Parse(argv[++i]); s_windowH = int.Parse(argv[++i]); }
            else if (argv[i] == "--noui") s_noUi = true;
            else if (argv[i] == "--automation" && i + 1 < argv.Length) Automation.Port = int.Parse(argv[++i]);
            else if (argv[i] == "--sweep" && i + 2 < argv.Length)
            {
                // --sweep <filter|*> <framesPerSample> [shotDir] [startIndex]
                Automation.SweepFilter = argv[++i];
                Automation.SweepFrames = int.Parse(argv[++i]);
                if (i + 1 < argv.Length && !argv[i + 1].StartsWith("--")) Automation.SweepShotDir = argv[++i];
                if (Automation.SweepShotDir is "" or "-") Automation.SweepShotDir = null;   // "" = no pictures (lets a start index follow)
                if (i + 1 < argv.Length && !argv[i + 1].StartsWith("--") && int.TryParse(argv[i + 1], out int start)) { Automation.SweepStart = start; ++i; }
            }
        }
#else
        // No command line on the web: wwwroot/main.js turns the page URL query (?sweep=<filter>&frames=<n>&start=<i>,
        // ?sample=<i>, ?noui=1) into application arguments. No shot folder (no file system to write to).
        string[] argv = Environment.GetCommandLineArgs();
        for (int i = 0; i < argv.Length; ++i)
        {
            if (argv[i] == "--frames" && i + 1 < argv.Length) s_frameLimit = int.Parse(argv[++i]);
            else if (argv[i] == "--sample" && i + 1 < argv.Length) s_sampleOverride = int.Parse(argv[++i]);
            else if (argv[i] == "--noui") s_noUi = true;
            else if (argv[i] == "--start" && i + 1 < argv.Length) Automation.SweepStart = int.Parse(argv[++i]);
            else if (argv[i] == "--sweep" && i + 2 < argv.Length)
            {
                Automation.SweepFilter = argv[++i];
                Automation.SweepFrames = int.Parse(argv[++i]);
            }
        }
        Log("web args: " + string.Join(" ", argv));
#endif
    }

    [UnmanagedCallersOnly]
    static void Init()
    {
        SampleRegistry.Sort();
        // after sokol_app is up: on Android the data folder (automation.txt) needs the native activity
        Log("data folder: " + SampleContext.DataFolder);
        ParseArgs();
        STM.stm_setup();   // sokol_time: the GUI's animations read it

        // InitRenderer calls sg_setup (pool sizes for the geometry registry), as in the native samples.
        sg_environment env = sglue_environment();
        InitRenderer(in env);
        SFilesystem.Initialize();
        Shell.Init();
        InitAdapter();

        const float DEG = MathF.PI / 180.0f;
        s_context.camera.SetFov(50.0f * DEG);
        s_context.camera.SetClip(0.1f, Camera.kViewDistance);

#if __ANDROID__ || __IOS__
        // Phones: render the 3D view at about 0.9 MP (the native renderer targets desktop GPUs); settings may override.
        {
            float pixels = (float)sapp_width() * sapp_height();
            SetRenderScale(Math.Clamp(MathF.Sqrt(900_000f / MathF.Max(1f, pixels)), 0.5f, 1.0f));
        }
#endif
        s_context.Load();

        // First run with no settings opens with the controls window up.
        s_context.showControls = s_context.newUser && !Automation.Sweeping && Automation.Port < 0;
        if (s_noUi)
        {
            // 3D only, like the native reference captures (no UI, no text)
            s_context.showUI = false;
            s_context.showText = false;
        }

#if WEB
        s_context.workerCount = 1; // the web library has no threads
#else
        s_context.workerCount = b3ClampInt(Environment.ProcessorCount / 2, 1, 8);
#endif
        s_context.windowWidth = sapp_width();
        s_context.windowHeight = sapp_height();

        int index = s_context.sampleIndex;
        if (s_context.newUser && SampleRegistry.ReplayIndex >= 0)
        {
            // The native app opens the replay viewer on a first run; it needs a recording file, which a fresh
            // install of this port does not have, so start on the sample list instead.
            index = 0;
        }

        if (s_sampleOverride >= 0 && s_sampleOverride < SampleRegistry.Count) index = s_sampleOverride;
        if (s_openReplay && SampleRegistry.ReplayIndex >= 0) index = SampleRegistry.ReplayIndex;

        // The data files load asynchronously (APK assets, web fetch): the first sample starts once they are in.
        s_startIndex = index;
        AssetFiles.Preload();
    }

    static int s_startIndex = -1;
    static float s_stepAccum;

    /// <summary>Starts the first sample once the data files are loaded. Returns false while still waiting.</summary>
    static bool EnsureStarted()
    {
        if (s_startIndex < 0) return true;
        if (!AssetFiles.Ready) return false;
        int index = s_startIndex;
        s_startIndex = -1;
        SelectSample(s_context, index, false);
        Automation.Start();
        return true;
    }

    [UnmanagedCallersOnly]
    static void Event(SApp.sapp_event* e) => TimedEvent(e);

    /// <summary>HandleEvent with its time recorded by FrameProfiler (real and automation input).</summary>
    public static void TimedEvent(SApp.sapp_event* e)
    {
        FrameProfiler.Begin(FrameProfiler.Phase.Events);
        HandleEvent(e);
        FrameProfiler.EventEnd();
    }

    /// <summary>The event handler (also fed synthetic events by Automation).</summary>
    public static void HandleEvent(SApp.sapp_event* e)
    {
        bool uiCaptured = false;
        // In third person the native app gives the UI no input (the cursor is locked); a touch screen has no
        // keyboard to leave third person with, so there the UI stays live.
        if (s_context.camera.m_thirdPerson == false || TouchControls.TouchSeen)
        {
            uiCaptured = Shell.HandleEvent(e, ref s_uiPointerCapture);
        }

        // The camera must always see button releases and focus loss, even when the UI captures the event.
        bool releaseOrUnfocus = e->type == sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP || e->type == sapp_event_type.SAPP_EVENTTYPE_UNFOCUSED;
        if (uiCaptured == false || releaseOrUnfocus)
        {
            s_context.camera.OnEvent(e);
            TouchControls.OnEvent(e, s_context, uiCaptured);
        }

        if (e->type == sapp_event_type.SAPP_EVENTTYPE_KEY_UP)
        {
            Sample.SetKeyDown((int)e->key_code, false);
        }
        else if (e->type == sapp_event_type.SAPP_EVENTTYPE_UNFOCUSED)
        {
            Sample.ClearKeysDown();
        }

        if (uiCaptured || s_context.sample == null)
        {
            return;
        }

        // Keep keyboard mods only. sokol packs the held mouse button into modifiers.
        int mods = (int)(e->modifiers & (uint)(SAPP_MODIFIER_SHIFT | SAPP_MODIFIER_CTRL | SAPP_MODIFIER_ALT | SAPP_MODIFIER_SUPER));
        Sample sample = s_context.sample;

        switch (e->type)
        {
            case sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN:
                Sample.SetKeyDown((int)e->key_code, true);
                if (e->key_repeat == false)
                {
                    switch (e->key_code)
                    {
                        case sapp_keycode.SAPP_KEYCODE_TAB:
                            if ((mods & SAPP_MODIFIER_SHIFT) != 0)
                            {
                                bool hide = s_context.showUI || s_context.showText;
                                s_context.showUI = !hide;
                                s_context.showText = !hide;
                            }
                            else
                            {
                                s_context.showUI = !s_context.showUI;
                                s_context.showText = true;
                            }
                            break;

                        case sapp_keycode.SAPP_KEYCODE_ESCAPE:
                            if (s_context.showControls)
                            {
                                s_context.showControls = false;
                            }
                            else
                            {
                                ClearSelection();
                                sample.Keyboard((int)e->key_code, Sample.ACTION_PRESS, mods);
                            }
                            break;

                        case sapp_keycode.SAPP_KEYCODE_Q:
                            if ((mods & SAPP_MODIFIER_CTRL) != 0) { sapp_request_quit(); break; }
                            sample.Keyboard((int)e->key_code, Sample.ACTION_PRESS, mods);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_O:
                            if ((mods & SAPP_MODIFIER_CTRL) != 0)
                            {
                                s_context.showUI = true;
                                s_context.openSamplePicker = true;
                                break;
                            }
                            sample.Keyboard((int)e->key_code, Sample.ACTION_PRESS, mods);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_PERIOD:
                            s_context.singleStep += (mods & SAPP_MODIFIER_SHIFT) != 0 ? 5 : 1;
                            break;

                        case sapp_keycode.SAPP_KEYCODE_P:
                        case sapp_keycode.SAPP_KEYCODE_PAUSE:
                            s_context.pause = !s_context.pause;
                            break;

                        case sapp_keycode.SAPP_KEYCODE_M:
                            s_context.showMetrics = !s_context.showMetrics;
                            break;

                        case sapp_keycode.SAPP_KEYCODE_I:
                            s_context.showProfile = !s_context.showProfile;
                            break;

                        case sapp_keycode.SAPP_KEYCODE_R:
                            SelectSample(s_context, s_context.sampleIndex, true);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_LEFT_BRACKET:
                            SelectSample(s_context, (s_context.sampleIndex + SampleRegistry.Count - 1) % SampleRegistry.Count, false);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_RIGHT_BRACKET:
                            SelectSample(s_context, (s_context.sampleIndex + 1) % SampleRegistry.Count, false);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_F:
                            FrameSelection(s_context);
                            break;

                        case sapp_keycode.SAPP_KEYCODE_HOME:
                            sample.FocusHome();
                            break;

                        default:
                            sample.Keyboard((int)e->key_code, Sample.ACTION_PRESS, mods);
                            break;
                    }
                }
                break;

            case sapp_event_type.SAPP_EVENTTYPE_KEY_UP:
                sample.Keyboard((int)e->key_code, Sample.ACTION_RELEASE, mods);
                break;

            case sapp_event_type.SAPP_EVENTTYPE_CHAR:
                if (e->char_code == '?' && e->key_repeat == false)
                {
                    s_context.showControls = !s_context.showControls;
                }
                break;

            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN:
                s_context.mouseX = e->mouse_x;
                s_context.mouseY = e->mouse_y;
                sample.MouseDown(V2(e->mouse_x, e->mouse_y), (int)e->mouse_button, mods | TouchControls.ToolModifiers);
                break;

            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP:
                sample.MouseUp(V2(e->mouse_x, e->mouse_y), (int)e->mouse_button);
                break;

            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE:
                s_context.mouseX = e->mouse_x;
                s_context.mouseY = e->mouse_y;
                s_context.mouseDX = e->mouse_dx;
                s_context.mouseDY = e->mouse_dy;
                sample.MouseMove(V2(e->mouse_x, e->mouse_y));
                break;

            case sapp_event_type.SAPP_EVENTTYPE_RESIZED:
            {
                int w = sapp_width();
                int h = sapp_height();
                s_context.minimized = (w == 0 || h == 0);
                if (s_context.minimized == false)
                {
                    s_context.windowWidth = w;
                    s_context.windowHeight = h;
                }
                break;
            }
        }
    }

    // Limits the render rate to the simulation rate so render frames and simulation steps stay one to one.
    static void LimitFrameRate(long frameStartTicks)
    {
#if !WEB && !__ANDROID__ && !__IOS__
        float hertz = b3ClampFloat(s_context.hertz, 5.0f, 1000.0f);
        double targetMs = 1000.0 / hertz;
        const double spinMs = 2.0;
        double ElapsedMs() => (s_clock.ElapsedTicks - frameStartTicks) * 1000.0 / Stopwatch.Frequency;
        int sleepMs = (int)(targetMs - spinMs - ElapsedMs());
        if (sleepMs > 0) System.Threading.Thread.Sleep(sleepMs);
        while (ElapsedMs() < targetMs) System.Threading.Thread.Yield();
#endif
    }

    [UnmanagedCallersOnly]
    static void Frame()
    {
        if (s_frameLimit >= 0 && s_frame >= s_frameLimit)
        {
            sapp_quit();
            return;
        }

        long frameStart = s_clock.ElapsedTicks;
        SFilesystem.Update();
        if (!EnsureStarted())
        {
            // still loading: present a cleared frame
            sg_pass_action wait = default;
            wait.colors[0].load_action = sg_load_action.SG_LOADACTION_CLEAR;
            wait.colors[0].clear_value = new sg_color { r = 0.2f, g = 0.2f, b = 0.24f, a = 1f };
            sg_begin_pass(new sg_pass { action = wait, swapchain = sglue_swapchain() });
            sg_end_pass();
            sg_commit();
            return;
        }
        Automation.Poll();
        FilePicker.Update();
        while (s_mainThread.TryDequeue(out var action)) action();

        if (s_context.minimized || s_context.sample == null)
        {
            if (s_frameLimit < 0) LimitFrameRate(frameStart);
            return;
        }

        float dt = (float)sapp_frame_duration();
        int W = sapp_width();
        int H = sapp_height();

        Camera camera = s_context.camera;
        TouchControls.ApplyToCamera(camera);
        camera.Update(dt, W, H);
        camera.SetRenderTransform(b3GetLengthUnitsPerMeter(), s_context.viewZUp);
        camera.SetDrawDistance(s_context.drawDistance);

        SetDrawOrigin(camera.DrawOrigin());
        ResetFrameArena();

#if WEB || __ANDROID__ || __IOS__
        const bool paceSteps = true;
#else
        // Desktop: vsync paces the frames too. A sleeping limiter in the frame callback blocked the main thread ~14 ms
        // of every frame, and the OS delivers mouse / keyboard / wheel input on that thread: the UI lagged. The
        // --frames runs and sweeps (reference comparisons) keep one step per frame.
        bool paceSteps = s_frameLimit < 0 && !Automation.Sweeping;
        if (!paceSteps) s_context.holdStep = false;
#endif
        if (paceSteps)
        {
            // Advance the simulation at its own rate, one step at most per frame, so a 120 Hz screen does not run it at
            // double speed. A slow device still gets one step per frame (slow motion, as the native samples behave).
            float period = s_context.hertz > 0f ? 1f / s_context.hertz : 1f / 60f;
            s_stepAccum += MathF.Min(dt, 0.25f);
            if (s_stepAccum >= 0.95f * period)
            {
                s_context.holdStep = false;
                s_stepAccum = MathF.Min(s_stepAccum - period, period);
                if (s_stepAccum < 0f) s_stepAccum = 0f;
            }
            else
            {
                s_context.holdStep = true;
            }
        }
        SetTransparentDynamic(s_context.transparentDynamic);
        SetTransparentKinematic(s_context.transparentKinematic);
        Sample sample = s_context.sample;
        sample.ResetText();

        FrameProfiler.FrameBegin();
        FrameProfiler.Begin(FrameProfiler.Phase.Step);
        try
        {
            sample.Step();
            sample.Render();
        }
        catch (Exception ex)
        {
            // An exception escaping an UnmanagedCallersOnly callback kills the app: report it and pause the sample.
            Automation.ReportException(ex, "Step/Render");
            if (!Automation.Sweeping) s_context.pause = true;
        }

        FrameProfiler.End(FrameProfiler.Phase.Step);
        if (s_context.showText == false)
        {
            ResetTextArena();
        }

        FrameInput fi = default;
        fi.view = camera.View();
        fi.viewInv = camera.ViewInverse();
        fi.proj = camera.Proj();
        fi.projInv = camera.ProjInverse();
        fi.cameraPosition = camera.Position();
        b3Pos drawOrigin = GetDrawOrigin();
        fi.drawOrigin = b3ToVec3(drawOrigin);
        double gridPeriod = 10.0 * BOX3D_GROUND_GRID_CELL_SIZE;
        // fmod: the wrapped offset draws identical grid lines at any distance
        fi.gridWrap.x = (float)((double)drawOrigin.x % gridPeriod);
        fi.gridWrap.y = (float)((double)drawOrigin.z % gridPeriod);
        fi.time = sapp_frame_count() / 60.0f;
        fi.debugMode = s_context.debugView;
        fi.disableShadows = !s_context.enableShadows;
        fi.disableAmbientOcclusion = !s_context.enableGtao;
        fi.zUp = s_context.viewZUp;

        if (Automation.CaptureRequested && Automation.CaptureFrame(fi, s_context, dt))
        {
            // the picture was rendered offscreen and committed
        }
        else
        {
            sg_swapchain sc = sglue_swapchain();
            FrameProfiler.Begin(FrameProfiler.Phase.Render3D);
            RenderFrameScaled(in sc, in fi);
            FrameProfiler.End(FrameProfiler.Phase.Render3D);

            // The Sokol.GUI shell (and the HUD text drained from the text arena) draws over the finished frame.
            Shell.Frame(s_context, dt, sc);

            sg_commit();
        }
        FrameProfiler.FrameEnd();
        ++s_frame;
    }

    [UnmanagedCallersOnly]
    static void Cleanup()
    {
        Automation.Stop();
        s_context.sample?.Dispose();
        s_context.sample = null;
        s_context.Save();

        Shell.Shutdown();
        ShutdownRenderer();

        int errors = GetRenderErrorCount();
        Log($"samples: {s_frame} frames, {errors} sokol errors");
        SFilesystem.Shutdown();
        sg_shutdown();

        if (Debugger.IsAttached) Environment.Exit(0);
    }

    /// <summary>Destroy the active sample and build the selected one. restart keeps the camera.</summary>
    public static void SelectSample(SampleContext context, int selection, bool restart)
    {
        if (selection < 0 || selection >= SampleRegistry.Count) return;

        if (restart == false) context.pause = false;

        // Steps queued in a sample that never consumes them must not play out in the next one
        context.singleStep = 0;

        context.sample?.Dispose();
        context.sample = null;

        context.sampleIndex = selection;
        context.restart = restart;
        context.sample = SampleRegistry.Get(selection).CreateFcn(context);

        if (restart == false)
        {
            context.homePivot = context.camera.m_pivot;
            context.homeYaw = context.camera.m_yaw;
            context.homePitch = context.camera.m_pitch;
            context.homeRadius = context.camera.m_radius;
        }

        if (context.sample.m_shadowSplitFar > 0.0f)
        {
            float splitNear = context.sample.m_shadowSplitNear;
            SetShadowSplits(splitNear > 0.0f ? splitNear : SHADOW_SPLIT_NEAR, context.sample.m_shadowSplitFar);
        }
        else
        {
            b3AABB bounds = b3World_GetBounds(context.sample.m_worldId);
            float diagonal = b3Distance(bounds.lowerBound, bounds.upperBound);
            SetShadowSplits(SHADOW_SPLIT_NEAR, b3ClampFloat(diagonal, SHADOW_SPLIT_FAR, SHADOW_SPLIT_FAR_MAX));
        }

        context.restart = false;
        UI.ClearAll();
        Shell.OnSampleChanged(context);
    }

    /// <summary>Frame the selection, or go home when nothing is selected.</summary>
    public static void FrameSelection(SampleContext context)
    {
        Sample? sample = context.sample;
        if (sample == null) return;
        Camera cam = context.camera;
        float aspect = cam.m_height > 0 ? (float)cam.m_width / cam.m_height : 1.0f;
        if (sample.FocusBounds(out b3AABB bounds))
        {
            cam.Frame(bounds, aspect, 1.5f);
            return;
        }

        b3BodyId bodyId = sample.FocusBody();
        if (B3_IS_NON_NULL(bodyId))
        {
            cam.Frame(b3Body_ComputeAABB(bodyId), aspect, 1.5f);
            return;
        }

        sample.FocusHome();
    }
}
