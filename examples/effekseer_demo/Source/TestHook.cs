using System;
using System.Collections.Generic;
using System.IO;
using Sokol;
using static Sokol.SApp;

// Test switches for scripted checks (as examples/anim2d_showcase):
//   EFK_SHOTS=<name>   the app's own pictures <name>_0.png and <name>_1.png at 1.8 s and 4 s (every effect playing);
//                      on desktop then quit
//   EFK_FPS=<seconds>  frame time: after 2 s of warm-up, for that long, the frame interval and the CPU time of each
//                      frame (average, 95th percentile, worst), the particle count and the bytes the effects code
//                      allocated (EffekseerSystem.Update + the renderer's draws), to the log and to fps.txt
// Where the switches come from:
//   desktop  environment variables
//   Android  system properties: adb shell setprop debug.efk.shots shot   (debug.efk.fps 10); files go to
//            /sdcard/Android/data/<package>/files
//   iOS      a file Documents/efk_test.txt with KEY=VALUE lines; files go to Documents
static class TestHook
{
    static readonly string? Shots = Env("EFK_SHOTS");
    static readonly float FpsSeconds = float.TryParse(Env("EFK_FPS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0;
    static readonly double[] ShotTimes = { 1.8, 4.0 };
    static int _shot;
    static readonly List<double> _intervals = new(), _cpu = new();
    static int _maxParticles;
    static long _effectBytes, _effectBytesMax;
    static bool _fpsDone;

    /// <summary>Before the frame's screen pass: arms a picture when one is due.</summary>
    public static void BeforeScreenPass(double now)
    {
        if (string.IsNullOrEmpty(Shots) || ScreenCapture.Pending) return;
        if (_shot < ShotTimes.Length && now > ShotTimes[_shot])
        {
            string path = Folder(Shots + "_" + _shot++ + ".png");
            ScreenCapture.Request(path);
            Sokol.SLog.Info("efk-test: picture " + path);
        }
#if !__ANDROID__ && !__IOS__
        else if (_shot == ShotTimes.Length && now > ShotTimes[^1] + 1 && FpsSeconds <= 0) sapp_request_quit();
#endif
    }

    /// <summary>After the frame: its interval and CPU time, while measuring.</summary>
    public static void AfterFrame(double now, double interval, double cpuSeconds, int particles, long effectBytes)
    {
        if (FpsSeconds <= 0 || _fpsDone || now < 2) return;
        _intervals.Add(interval); _cpu.Add(cpuSeconds);
        _maxParticles = Math.Max(_maxParticles, particles);
        _effectBytes += effectBytes; _effectBytesMax = Math.Max(_effectBytesMax, effectBytes);
        if (now < 2 + FpsSeconds) return;
        _fpsDone = true;
        string line = $"efk-fps: {_intervals.Count} frames, interval {Stats(_intervals)}, cpu {Stats(_cpu)}, particles up to {_maxParticles}, effects allocated {_effectBytes} B in all (frame max {_effectBytesMax} B)";
        Sokol.SLog.Info(line);
        try { File.WriteAllText(Folder("fps.txt"), line + "\n"); } catch (Exception) { }
#if !__ANDROID__ && !__IOS__
        sapp_request_quit();
#endif
    }

    static string Stats(List<double> ms)
    {
        var s = ms.ToArray();
        Array.Sort(s);
        double avg = 0; foreach (var v in s) avg += v;
        avg /= Math.Max(1, s.Length);
        return $"avg {avg * 1000:F2} ms p95 {s[(int)(s.Length * 0.95)] * 1000:F2} ms worst {s[^1] * 1000:F2} ms";
    }

    static string Folder(string file)
    {
        if (Path.IsPathRooted(file)) return file;
#if __ANDROID__
        var dir = AndroidExternalFiles();
        return dir == null ? file : Path.Combine(dir, file);
#elif __IOS__
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), file);
#else
        return file;
#endif
    }

    static string? Env(string name)
    {
        try
        {
#if __ANDROID__
            var v = AndroidProperty("debug." + name.ToLowerInvariant().Replace('_', '.'));
            return string.IsNullOrEmpty(v) ? null : v;
#elif __IOS__
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "efk_test.txt");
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
