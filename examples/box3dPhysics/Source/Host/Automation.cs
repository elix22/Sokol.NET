// SPDX-License-Identifier: MIT
// Test automation for the samples port (desktop):
//  --sweep <filter|*> <framesPerSample> [shotDir] [startIndex]
//      runs every sample whose "Category/Name" contains the filter, each for N frames, logs "sweep ok/FAIL" per sample,
//      optionally saves the app's own picture of the last frame (shotDir/NNN_Category_Name.png), then quits.
//  --automation <port>
//      a line protocol on 127.0.0.1:<port>: "count", "select <i>", "info", "shot <path>", "pause", "quit". Commands
//      run on the main thread between frames; each gets one reply line.
// Pictures are rendered offscreen with RenderFrameOffscreen + the GUI pass, then read back (SCapture) - no OS tools.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using static Sokol.SCapture;
using static Sokol.SGlue;

namespace Box3DSamples;

public static unsafe class Automation
{
    public static int Port = -1;

    public static string? SweepFilter;
    public static int SweepFrames = 120;
    public static string? SweepShotDir;
    public static int SweepStart;

    static int s_sweepIndex = -1;
    static int s_sweepFrame;
    static int s_sweepRun, s_sweepFailed;
    static bool s_sweepCurrentFailed;
    static string? s_pendingShot;
    static Action<string>? s_pendingShotReply;

    static float s_lastMouseX, s_lastMouseY;
    static TcpListener? s_listener;
    static Thread? s_thread;
    static volatile bool s_running;
    static readonly ConcurrentQueue<(string cmd, Action<string> reply)> s_commands = new();

    public static bool Sweeping => SweepFilter != null;
    static float s_sweepHertz = 60f;
    static int s_sweepSubSteps = 4;

    public static void Start()
    {
        if (Sweeping)
        {
            s_sweepIndex = NextMatch(SweepStart - 1);
            if (s_sweepIndex < 0) { Log("sweep: nothing matches the filter"); sapp_request_quit(); return; }
            s_sweepHertz = SampleHost.Context.hertz;
            s_sweepSubSteps = SampleHost.Context.subStepCount;
            SampleHost.SelectSample(SampleHost.Context, s_sweepIndex, false);
            s_sweepFrame = 0;
            s_sweepCurrentFailed = false;
            s_sweepRun = 1;
        }

        if (Port > 0)
        {
            s_running = true;
            s_listener = new TcpListener(IPAddress.Loopback, Port);
            s_listener.Start();
            s_thread = new Thread(ServeLoop) { IsBackground = true, Name = "automation" };
            s_thread.Start();
            Log($"automation: listening on 127.0.0.1:{Port}");
        }
    }

    public static void Stop()
    {
        s_running = false;
        try { s_listener?.Stop(); } catch { }
        DestroyTarget();
    }

    // Release builds compile SLog.Info out, so the sweep also writes its lines to <DataFolder>/sweep.log
    // (pulled from phones after a run).
    static System.IO.StreamWriter? s_sweepLog;

    static void Log(string m)
    {
        SampleHost.Log(m);
        if (Sweeping || m.StartsWith("sweep") || m.StartsWith("EXCEPTION"))
        {
            try
            {
                s_sweepLog ??= new System.IO.StreamWriter(System.IO.Path.Combine(SampleContext.DataFolder, "sweep.log"), false) { AutoFlush = true };
                s_sweepLog.WriteLine(m);
            }
            catch
            {
            }
        }
    }

    static int NextMatch(int after)
    {
        for (int i = after + 1; i < SampleRegistry.Count; ++i)
        {
            SampleEntry e = SampleRegistry.Get(i);
            string id = e.Category + "/" + e.Name;
            if (SweepFilter == "*" || id.IndexOf(SweepFilter!, StringComparison.OrdinalIgnoreCase) >= 0) return i;
        }
        return -1;
    }

    /// <summary>A sample threw: the frame loop caught it. The sweep records it and moves on.</summary>
    public static void ReportException(Exception ex, string where)
    {
        SampleEntry e = SampleRegistry.Get(SampleHost.Context.sampleIndex);
        Log($"EXCEPTION in {where} of [{SampleHost.Context.sampleIndex}] {e.Category}/{e.Name}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
        if (Sweeping) s_sweepCurrentFailed = true;
    }

    /// <summary>Called at the top of every frame.</summary>
    static float s_frameMsAvg;

    public static void Poll()
    {
        float ms = (float)(sapp_frame_duration() * 1000.0);
        s_frameMsAvg = s_frameMsAvg <= 0f ? ms : s_frameMsAvg * 0.95f + ms * 0.05f;

        while (s_commands.TryDequeue(out var c))
        {
            string reply;
            try { reply = Execute(c.cmd, c.reply); }
            catch (Exception ex) { reply = "err " + ex.Message; }
            if (reply.Length > 0) c.reply(reply);
        }

        if (!Sweeping || s_sweepIndex < 0) return;

        s_sweepFrame++;
        if (s_sweepFrame == SweepFrames && SweepShotDir != null && !s_sweepCurrentFailed)
        {
            SampleEntry e = SampleRegistry.Get(s_sweepIndex);
            string name = $"{s_sweepIndex:D3}_{e.Category}_{e.Name}".Replace(' ', '_').Replace('/', '_');
            s_pendingShot = System.IO.Path.Combine(SweepShotDir, name + ".png");
        }

        if (s_sweepFrame > SweepFrames || s_sweepCurrentFailed)
        {
            SampleEntry e = SampleRegistry.Get(s_sweepIndex);
            if (s_sweepCurrentFailed) s_sweepFailed++;
            Log($"sweep {(s_sweepCurrentFailed ? "FAIL" : "ok  ")} [{s_sweepIndex}] {e.Category}/{e.Name} step {SampleHost.Context.sample?.m_stepCount}");
            int next = NextMatch(s_sweepIndex);
            if (next < 0)
            {
                Log($"sweep: {s_sweepRun - s_sweepFailed} of {s_sweepRun} samples passed");
                SweepFilter = null;
                sapp_request_quit();
                return;
            }
            s_sweepIndex = next;
            s_sweepRun++;
            s_sweepFrame = 0;
            s_sweepCurrentFailed = false;
            // A sample may change the shared rate (Issues/Translation Locked Platform sets 50 Hz, as natively), which then
            // stays for the samples after it. Each sample of a sweep starts at the sweep's rate, like a fresh native run.
            SampleHost.Context.hertz = s_sweepHertz;
            SampleHost.Context.subStepCount = s_sweepSubSteps;
            SampleHost.SelectSample(SampleHost.Context, s_sweepIndex, false);
        }
    }

    static string Execute(string line, Action<string> reply)
    {
        var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "err empty";
        var ctx = SampleHost.Context;
        switch (parts[0])
        {
            case "count":
                return "ok " + SampleRegistry.Count;
            case "list":
            {
                var sb = new StringBuilder("ok");
                for (int i = 0; i < SampleRegistry.Count; ++i)
                {
                    var e = SampleRegistry.Get(i);
                    sb.Append($" {i}={e.Category}/{e.Name};");
                }
                return sb.ToString();
            }
            case "select":
                SampleHost.SelectSample(ctx, int.Parse(parts[1]), false);
                return "ok " + ctx.sampleIndex;
            case "info":
            {
                var e = SampleRegistry.Get(ctx.sampleIndex);
                RenderStats rs = GetRenderStats();
                return $"ok index={ctx.sampleIndex} name={e.Category}/{e.Name} step={ctx.sample?.m_stepCount} " +
                       $"cubes={rs.cubeCount} spheres={rs.sphereCount} capsules={rs.capsuleCount} geom={rs.geomInstanceCount} " +
                       $"lines={rs.lineCount} points={rs.pointCount} draws={rs.drawCallCount} errors={GetRenderErrorCount()}";
            }
            case "render":
            {
                Sun sun = GetSun();
                return $"ok sun=({sun.dirToSun.x:F3},{sun.dirToSun.y:F3},{sun.dirToSun.z:F3}) color=({sun.color.x:F2},{sun.color.y:F2},{sun.color.z:F2}) " +
                       $"ambient={sun.ambient:F2} strength={sun.strength:F2} exposure={GetExposure():F2} ibl={GetIblEnabled()} " +
                       $"shadows={ctx.enableShadows} gtao={ctx.enableGtao} debugView={ctx.debugView}";
            }
            case "mouse":
            {
                // mouse down|up|move <x> <y> [button 0..2] [mods]   (framebuffer pixels)
                var a = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                SApp.sapp_event ev = default;
                ev.type = a[0] switch
                {
                    "down" => sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN,
                    "up" => sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP,
                    "scroll" => sapp_event_type.SAPP_EVENTTYPE_MOUSE_SCROLL,
                    _ => sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE,
                };
                float x = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
                float y = float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
                ev.mouse_dx = x - s_lastMouseX;
                ev.mouse_dy = y - s_lastMouseY;
                s_lastMouseX = x;
                s_lastMouseY = y;
                ev.mouse_x = x;
                ev.mouse_y = y;
                if (ev.type == sapp_event_type.SAPP_EVENTTYPE_MOUSE_SCROLL) ev.scroll_y = a.Length > 3 ? float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 1f;
                else ev.mouse_button = (sapp_mousebutton)(a.Length > 3 ? int.Parse(a[3]) : 0);
                ev.modifiers = a.Length > 4 ? uint.Parse(a[4]) : 0u;
                SampleHost.TimedEvent(&ev);
                return "ok";
            }
            case "key":
            {
                // key <sapp_keycode int> [mods]   -> down + up
                var a = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                SApp.sapp_event ev = default;
                ev.key_code = (sapp_keycode)int.Parse(a[0]);
                ev.modifiers = a.Length > 1 ? uint.Parse(a[1]) : 0u;
                ev.type = sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN;
                SampleHost.TimedEvent(&ev);
                ev.type = sapp_event_type.SAPP_EVENTTYPE_KEY_UP;
                SampleHost.TimedEvent(&ev);
                return "ok";
            }
            case "prof":
                // prof [reset] -> per-phase averages (ms), managed KB allocated per frame, GCs since the last prof
                if (parts.Length > 1 && parts[1] == "reset") { FrameProfiler.Reset(); return "ok"; }
                return FrameProfiler.Report();
            case "where":
                // where <text> -> "ok <x> <y>": the center of the visible widget with that text (framebuffer pixels)
                return Shell.FindWidgetCenter(parts[1], out float wx, out float wy)
                    ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ok {wx} {wy}")
                    : "err no widget " + parts[1];
            case "clicktext":
            {
                // clicks the visible widget whose text matches (for UI checks on every platform)
                if (!Shell.FindWidgetCenter(parts[1], out float cx, out float cy)) return "err no widget " + parts[1];
                SApp.sapp_event ev = default;
                ev.mouse_x = cx; ev.mouse_y = cy;
                ev.type = sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE; SampleHost.TimedEvent(&ev);
                ev.type = sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN; SampleHost.TimedEvent(&ev);
                ev.type = sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP; SampleHost.TimedEvent(&ev);
                return $"ok {cx:F0} {cy:F0}";
            }
            case "perf":
            {
                // frame time (sapp, smoothed), physics step (Box3D profile), renderer CPU submit
                var sample = ctx.sample;
                float step = 0f;
                if (sample != null && sample.m_profileWriteIndex > 0)
                {
                    int n = Math.Min(30, sample.m_profileWriteIndex - sample.m_profileReadIndex);
                    for (int k = 1; k <= n; ++k) step += sample.m_profiles[(sample.m_profileWriteIndex - k) & (Sample.m_profileCapacity - 1)].step;
                    step /= Math.Max(1, n);
                }
                RenderStats rs = GetRenderStats();
                return $"ok frame={s_frameMsAvg:F1}ms step={step:F2}ms render_cpu={rs.frameTimeMs:F2}ms size={sapp_width()}x{sapp_height()} workers={ctx.workerCount} " +
                       $"gtao={ctx.enableGtao} shadows={ctx.enableShadows} ibl={GetIblEnabled()} draws={rs.drawCallCount}";
            }
            case "set":
            {
                var a = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool on = a.Length > 1 && a[1] != "0";
                switch (a[0])
                {
                    case "gtao": ctx.enableGtao = on; break;
                    case "shadows": ctx.enableShadows = on; break;
                    case "ibl": SetIblEnabled(on); break;
                    case "ui": ctx.showUI = on; break;
                    case "controls": ctx.showControls = on; break;
                    case "scale": SetRenderScale(float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
                    default: return "err unknown setting";
                }
                return "ok";
            }
            case "openreplay":
                ReplayFiles.OpenPicker(ctx);
                return "ok busy=" + FilePicker.Busy + " supported=" + FilePicker.Supported;
            case "record":
                if (parts.Length > 1 && parts[1] == "stop") { ctx.sample?.FinishRecording(); return "ok " + ctx.savedRecordingFile; }
                ctx.sample?.StartRecording();
                return "ok";
            case "replay":
                ctx.replayFile = parts[1];
                SampleHost.SelectSample(ctx, SampleRegistry.ReplayIndex, false);
                return "ok " + SampleRegistry.ReplayIndex;
            case "find":
            {
                for (int i = 0; i < SampleRegistry.Count; ++i)
                {
                    var e = SampleRegistry.Get(i);
                    if ((e.Category + "/" + e.Name) == parts[1]) return "ok " + i;
                }
                return "err not found";
            }
            case "pause":
                ctx.pause = !ctx.pause;
                return "ok " + ctx.pause;
            case "ui":
                ctx.showUI = parts.Length < 2 || parts[1] != "0";
                return "ok";
            case "shot":
                // a relative path goes to the data folder (on iOS the app's own Documents folder is not known outside it)
                s_pendingShot = System.IO.Path.IsPathRooted(parts[1]) ? parts[1] : System.IO.Path.Combine(SampleContext.DataFolder, parts[1]);
                s_pendingShotReply = reply;
                return "";
            case "quit":
                sapp_request_quit();
                return "ok";
        }
        return "err unknown command";
    }

    static void ServeLoop()
    {
        while (s_running)
        {
            TcpClient client;
            try { client = s_listener!.AcceptTcpClient(); }
            catch { break; }
            var t = new Thread(() => Serve(client)) { IsBackground = true };
            t.Start();
        }
    }

    static void Serve(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var reader = new System.IO.StreamReader(stream, Encoding.UTF8);
            var writer = new System.IO.StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
            string? line;
            while (s_running && (line = reader.ReadLine()) != null)
            {
                var done = new ManualResetEventSlim();
                string answer = "";
                s_commands.Enqueue((line, r => { answer = r; done.Set(); }));
                done.Wait(TimeSpan.FromSeconds(30));
                writer.WriteLine(answer.Length > 0 ? answer : "err timeout");
            }
        }
    }

    // ── offscreen picture ───────────────────────────────────────────────────

    public static bool CaptureRequested => s_pendingShot != null;

    static sg_image s_colorImg, s_depthImg;
    static sg_view s_colorAtt, s_depthAtt;
    static int s_w, s_h;
    static byte[]? s_pixels;

    static bool EnsureTarget(int w, int h)
    {
        if (s_colorImg.id != 0 && s_w == w && s_h == h) return true;
        DestroyTarget();
        sg_environment env = sglue_environment();
        s_w = w;
        s_h = h;
        s_colorImg = sg_make_image(new sg_image_desc
        {
            width = w, height = h, pixel_format = env.defaults.color_format, sample_count = 1,
            usage = { color_attachment = true }, label = "automation-color",
        });
        s_colorAtt = sg_make_view(new sg_view_desc { color_attachment = { image = s_colorImg }, label = "automation-color-att" });
        s_depthImg = sg_make_image(new sg_image_desc
        {
            width = w, height = h, pixel_format = env.defaults.depth_format, sample_count = 1,
            usage = { depth_stencil_attachment = true }, label = "automation-depth",
        });
        s_depthAtt = sg_make_view(new sg_view_desc { depth_stencil_attachment = { image = s_depthImg }, label = "automation-depth-att" });
        return sg_query_image_state(s_colorImg) == sg_resource_state.SG_RESOURCESTATE_VALID;
    }

    static void DestroyTarget()
    {
        if (s_colorAtt.id != 0) sg_destroy_view(s_colorAtt);
        if (s_depthAtt.id != 0) sg_destroy_view(s_depthAtt);
        if (s_colorImg.id != 0) sg_destroy_image(s_colorImg);
        if (s_depthImg.id != 0) sg_destroy_image(s_depthImg);
        s_colorAtt = s_depthAtt = default;
        s_colorImg = s_depthImg = default;
        s_w = s_h = 0;
    }

    /// <summary>
    /// Renders this frame offscreen (scene + GUI) and writes the PNG. Returns false when no capture is pending; the
    /// caller then renders to the swapchain as usual.
    /// </summary>
    public static bool CaptureFrame(in FrameInput fi, SampleContext context, float dt)
    {
        if (s_pendingShot == null) return false;
        string path = s_pendingShot;
        var reply = s_pendingShotReply;
        s_pendingShot = null;
        s_pendingShotReply = null;

        int w = sapp_width(), h = sapp_height();
        if (!EnsureTarget(w, h)) { reply?.Invoke("err no capture target"); return false; }

        // The tone map pass writes colour only; the GUI (NanoVG) needs a depth-stencil too.
        sg_attachments sceneAtt = default;
        sceneAtt.colors[0] = s_colorAtt;
        sg_attachments uiAtt = sceneAtt;
        uiAtt.depth_stencil = s_depthAtt;
        sg_environment env = sglue_environment();
        if (GetRenderScale() < 0.999f)
        {
            RenderFrameScaledInto(sceneAtt, env.defaults.color_format, w, h, fi);
        }
        else
        {
            RenderFrameOffscreen(sceneAtt, env.defaults.color_format, w, h, fi);
        }
        Shell.Prepare(context);
        Shell.DrawInto(uiAtt);
        // the swapchain still needs this frame's drawable defined
        sg_pass_action clear = default;
        clear.colors[0].load_action = sg_load_action.SG_LOADACTION_CLEAR;
        sg_begin_pass(new sg_pass { action = clear, swapchain = sglue_swapchain() });
        sg_end_pass();
        sg_commit();

        try
        {
            int need = w * h * 4;
            if (s_pixels == null || s_pixels.Length < need) s_pixels = new byte[need];
            bool ok;
            fixed (byte* p = s_pixels) ok = scap_read_image(s_colorImg, w, h, p, need);
            if (!ok) { reply?.Invoke("err readback: " + scap_error()); return true; }
            string? dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(path, ScreenCapture.EncodePng(s_pixels, w, h));
            reply?.Invoke("ok " + path);
        }
        catch (Exception ex)
        {
            reply?.Invoke("err " + ex.Message);
        }
        return true;
    }
}
