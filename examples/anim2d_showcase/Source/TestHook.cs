using System;
using System.IO;
using Sokol;
using static Sokol.SApp;

// Test hook for scripted checks. Switches:
//   ANIM2D_SCENE=<n>        open scene n at start
//   ANIM2D_CLICKS=<f:label,...>  press the scene's control <label> at frame f
//   ANIM2D_STEP=<seconds>   fixed time step, so pictures are the same on every run
//   ANIM2D_SHOT=<file>      write the app's own picture after ANIM2D_FRAMES frames (default 30); on desktop then quit
//   ANIM2D_FPS=<seconds>    frame time: after 2 s of warm-up, for that long, the frame interval and the CPU time of each
//                           frame (average, 95th percentile, worst) to the log and to fps.txt in the app's files folder
//   ANIM2D_SOAK=<seconds>   leak soak: every scene in turn, a random control pressed twice a second, the pointer moved;
//                           "[soak]" log lines every 10 s with live managed memory (after a full GC) and process memory; on desktop then quit
// Where the switches come from:
//   desktop  environment variables
//   web      the page address: ?ANIM2D_SCENE=1&ANIM2D_CLICKS=...
//   Android  system properties: adb shell setprop debug.anim2d.scene 1  (debug.anim2d.clicks, .step, .shot, .frames);
//            pictures go to the app's external files folder (adb pull /sdcard/Android/data/<package>/files/<file>)
//   iOS      a file Documents/anim2d_test.txt with KEY=VALUE lines; pictures go to Documents
static partial class TestHook
{
    static int _frame;
    static bool _sceneOpened, _shotLogged;
    static readonly string? Scene = Env("ANIM2D_SCENE");
    static readonly string? Shot = ShotPath(Env("ANIM2D_SHOT"));
    static readonly int Frames = int.TryParse(Env("ANIM2D_FRAMES"), out var f) ? f : 30;
    static readonly string? Clicks = Env("ANIM2D_CLICKS");
    // ANIM2D_TAPS=<f:fx:fy,...>  a tap at frame f at that point of the scene area (0..1 fractions, origin bottom-left)
    static readonly string? Taps = Env("ANIM2D_TAPS");
    static readonly (int at, string label)[] ClickList = ParseClicks(Clicks);
    static readonly (int at, float fx, float fy)[] TapList = ParseTaps(Taps);

    static (int, string)[] ParseClicks(string? s)
    {
        var list = new System.Collections.Generic.List<(int, string)>();
        if (s != null)
            foreach (var c in s.Split(','))
            {
                var parts = c.Split(':', 2);
                if (parts.Length == 2 && int.TryParse(parts[0], out var at)) list.Add((at, parts[1]));
            }
        return list.ToArray();
    }

    static (int, float, float)[] ParseTaps(string? s)
    {
        var list = new System.Collections.Generic.List<(int, float, float)>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (s != null)
            foreach (var c in s.Split(','))
            {
                var p = c.Split(':');
                if (p.Length == 3 && int.TryParse(p[0], out var at)
                    && float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out var fx)
                    && float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out var fy)) list.Add((at, fx, fy));
            }
        return list.ToArray();
    }
    static readonly float Soak = float.TryParse(Env("ANIM2D_SOAK"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sk) ? sk : 0f;
    static readonly Random SoakRandom = new(1234);
    static readonly float FpsSeconds = float.TryParse(Env("ANIM2D_FPS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fs) ? fs : 0f;
    static readonly System.Diagnostics.Stopwatch FpsClock = new();
    static readonly System.Collections.Generic.List<double> _intervals = new(4096), _cpu = new(4096);
    static double _fpsStart = -1, _lastFrameStart = -1, _frameStart;
    static long _alloc0 = -1, _main0;
    static int _gc0;
    static bool _fpsDone;
    static double _soakStart = -1, _soakNextLog, _soakNextScene, _soakNextPress;
    static int _soakScene;
    static bool _soakDone;

    public static readonly float? FixedStep = float.TryParse(Env("ANIM2D_STEP"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var st) ? st : null;

    static string? ShotPath(string? s)
    {
        if (string.IsNullOrEmpty(s) || Path.IsPathRooted(s)) return s;
        var folder = PhoneFolder();
        return folder == null ? s : Path.Combine(folder, s);
    }

    static string? PhoneFolder()
    {
#if __ANDROID__
        return AndroidExternalFiles();
#elif __IOS__
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#else
        return null;
#endif
    }

    static string? Env(string name)
    {
        try
        {
#if WEB
            var q = WebQuery.Search() ?? "";
            foreach (var part in q.TrimStart('?').Split('&'))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && kv[0] == name) return Uri.UnescapeDataString(kv[1]);
            }
            return null;
#elif __ANDROID__
            var v = AndroidProperty("debug." + name.ToLowerInvariant().Replace('_', '.'));
            return string.IsNullOrEmpty(v) ? null : v;
#elif __IOS__
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "anim2d_test.txt");
            if (!File.Exists(file)) return null;
            foreach (var line in File.ReadAllLines(file))
            {
                var kv = line.Split('=', 2);
                if (kv.Length == 2 && kv[0].Trim() == name) return kv[1].Trim();
            }
            return null;
#else
            return Environment.GetEnvironmentVariable(name);
#endif
        }
        catch (Exception) { return null; }
    }

    // the frame-time switch's split of the game thread's allocations by phase (scene update, GUI update, layer passes,
    // scene draw, GUI draw): which part of a frame makes garbage
    static readonly long[] _phaseBytes = new long[5];
    static readonly string[] PhaseNames = { "update", "gui", "prepare", "draw", "guidraw" };
    public static bool Measuring => FpsSeconds > 0 && !_fpsDone && _fpsStart >= 0 && FpsClock.Elapsed.TotalSeconds >= _fpsStart;
    public static void Phase(int phase, long bytes) { if (Measuring) _phaseBytes[phase] += bytes; }

    public static void BeforeFrame()
    {
        _frame++;
        if (FpsSeconds > 0 && !_fpsDone) FpsBefore();
        if (!_sceneOpened && Scene != null && int.TryParse(Scene, out var n))
        {
            _sceneOpened = true;
            Anim2dShowcaseApp.ShowSceneByNumber(n);
        }
        // (parsed once: splitting the strings every frame made garbage that the frame-time switch then counted)
        foreach (var (at, label) in ClickList) if (at == _frame) Anim2dShowcaseApp.PressControl(label);
        foreach (var (at, fx, fy) in TapList) if (at == _frame) Anim2dShowcaseApp.TapAt(fx, fy);
        if (Shot != null && _frame == Frames)
            ScreenCapture.Request(Shot);
        if (Soak > 0) SoakStep();
    }

    /// <summary>
    /// A soak line in the log, and in soak.txt in the app's files folder: release builds print no log, and a phone's
    /// log is overwritten long before a soak ends.
    /// </summary>
    static void SoakLine(string line)
    {
        SLog.Warning(line, "anim2d");
        try
        {
            if (PhoneFolder() is { } folder) File.AppendAllText(Path.Combine(folder, "soak.txt"), line + "\n");
        }
        catch (IOException) { }
    }

    static void FpsBefore()
    {
        if (!FpsClock.IsRunning) FpsClock.Start();
        double now = FpsClock.Elapsed.TotalSeconds;
        // warm-up: 2 s after the scene has loaded (first shape builds), so loading never counts
        if (_fpsStart < 0 && (Scene == null || _sceneOpened) && Anim2dShowcaseApp.LiveReady) _fpsStart = now + 2;
        if (_fpsStart < 0) { _lastFrameStart = now; _frameStart = now; return; }
        if (now >= _fpsStart && _alloc0 < 0) { _alloc0 = GC.GetTotalAllocatedBytes(true); _main0 = GC.GetAllocatedBytesForCurrentThread(); _gc0 = GC.CollectionCount(0); }
        if (now >= _fpsStart && _lastFrameStart >= _fpsStart) _intervals.Add((now - _lastFrameStart) * 1000);
        _lastFrameStart = now; _frameStart = now;
        if (now < _fpsStart + FpsSeconds) return;
        _fpsDone = true;
        static (double avg, double p95, double worst) Stats(System.Collections.Generic.List<double> v)
        {
            if (v.Count == 0) return (0, 0, 0);
            var sorted = v.ToArray(); Array.Sort(sorted);
            double sum = 0; foreach (var x in v) sum += x;
            return (sum / v.Count, sorted[(int)(sorted.Length * 0.95)], sorted[^1]);
        }
        var (ia, ip, iw) = Stats(_intervals); var (ca, cp, cw) = Stats(_cpu);
        // precise counts: the game thread's own allocations, and the whole process's (other threads too)
        int frames = Math.Max(1, _intervals.Count);
        long mainPerFrame = (GC.GetAllocatedBytesForCurrentThread() - _main0) / frames;
        long allocPerFrame = (GC.GetTotalAllocatedBytes(true) - _alloc0) / frames;
        int collections = GC.CollectionCount(0) - _gc0;
        var split = new System.Text.StringBuilder();
        for (int i = 0; i < _phaseBytes.Length; i++) split.Append(' ').Append(PhaseNames[i]).Append(' ').Append(_phaseBytes[i] / frames);
        string line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"[fps] scene {Scene}: {_intervals.Count} frames, interval avg {ia:0.0} ms ({1000 / Math.Max(ia, 0.001):0} fps) p95 {ip:0.0} worst {iw:0.0}; cpu avg {ca:0.00} ms p95 {cp:0.00} worst {cw:0.00}; alloc {mainPerFrame} B/frame on the game thread, {allocPerFrame} in all, {collections} GCs; split{split}");
        SLog.Warning(line, "anim2d");
        try { File.AppendAllText(Path.Combine(PhoneFolder() ?? ".", "fps.txt"), line + "\n"); } catch (IOException) { }
#if !__ANDROID__ && !__IOS__ && !WEB
        sapp_request_quit();
#endif
    }

    static void SoakStep()
    {
        double now = Sokol.STM.stm_sec(Sokol.STM.stm_now());
        if (_soakStart < 0) { _soakStart = now; _soakNextLog = now; _soakNextScene = now; _soakNextPress = now + 0.5; }
        double t = now - _soakStart;
        if (now >= _soakNextScene)
        {
            _soakScene = _soakScene % 10 + 1;
            Anim2dShowcaseApp.ShowSceneByNumber(_soakScene);
            _soakNextScene = now + 3;
        }
        if (now >= _soakNextPress)
        {
            var labels = Anim2dShowcaseApp.ControlLabels();
            if (labels.Length > 0) Anim2dShowcaseApp.PressControl(labels[SoakRandom.Next(labels.Length)]);
            Anim2dShowcaseApp.SoakPointer((float)SoakRandom.NextDouble(), (float)SoakRandom.NextDouble(), SoakRandom.Next(4) == 0);
            _soakNextPress = now + 0.5;
        }
        if (now >= _soakNextLog)
        {
            // A full collection first: "live" is what the app still holds, so a leak shows as a rising live line;
            // "before" is the heap with its uncollected garbage.
            long before = GC.GetTotalMemory(false);
            long live = GC.GetTotalMemory(true);
            long rss = Environment.WorkingSet;
            SoakLine($"[soak] t={t:0} s live={live / 1024} KB before={before / 1024} KB process={rss / 1024} KB gc0={GC.CollectionCount(0)}");
            _soakNextLog = now + 10;
        }
        if (t >= Soak && !_soakDone)
        {
            _soakDone = true;   // phones do not quit: say it once
            SoakLine($"[soak] done after {t:0} s");
#if !__ANDROID__ && !__IOS__ && !WEB
            sapp_request_quit();
#endif
        }
    }

    /// <summary>The frame's work is done (called before the pass ends and the frame is handed over, which can wait for the display).</summary>
    public static void WorkDone()
    {
        if (FpsSeconds > 0 && !_fpsDone && _fpsStart >= 0 && FpsClock.Elapsed.TotalSeconds >= _fpsStart) _cpu.Add((FpsClock.Elapsed.TotalSeconds - _frameStart) * 1000);
    }

    public static void AfterFrame()
    {
        if (Shot == null || _shotLogged || _frame <= Frames || ScreenCapture.Pending) return;
        _shotLogged = true;
        SLog.Warning(ScreenCapture.LastError == null ? "shot: " + ScreenCapture.LastPath : "shot failed: " + ScreenCapture.LastError, "anim2d");
#if !__ANDROID__ && !__IOS__ && !WEB
        sapp_request_quit();
#endif
    }

#if __ANDROID__
    static unsafe string? AndroidExternalFiles()
    {
        // ANativeActivity: callbacks, vm, env, clazz, internalDataPath, externalDataPath, ...
        byte* activity = (byte*)sapp_android_get_native_activity();
        if (activity == null) return null;
        IntPtr external = *(IntPtr*)(activity + 5 * IntPtr.Size);
        return external != IntPtr.Zero ? System.Runtime.InteropServices.Marshal.PtrToStringUTF8(external) : null;
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "__system_property_get")]
    static extern unsafe int SystemPropertyGet(byte* name, byte* value);

    static unsafe string? AndroidProperty(string name)
    {
        byte* value = stackalloc byte[92];   // PROP_VALUE_MAX
        byte[] key = System.Text.Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* k = key)
        {
            int n = SystemPropertyGet(k, value);
            return n > 0 ? System.Text.Encoding.ASCII.GetString(value, n) : null;
        }
    }
#endif
}

#if WEB
static partial class WebQuery
{
    [System.Runtime.InteropServices.JavaScript.JSImport("globalThis.eval")]
    private static partial string Eval(string code);

    public static string? Search() => Eval("globalThis.location ? globalThis.location.search : ''");
}
#endif
