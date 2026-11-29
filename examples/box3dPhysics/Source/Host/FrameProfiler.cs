// SPDX-License-Identifier: MIT
// Per-phase CPU timing of the host frame (sample step/render, 3D render submit, GUI build, GUI layout, GUI draw) plus
// managed allocations and GC counts - read through the automation "prof" command to find where a frame goes.

using System.Diagnostics;

namespace Box3DSamples;

public static class FrameProfiler
{
    public enum Phase { Step, Render3D, UiBuild, UiLayout, UiDraw, Events, Count }

    static readonly double[] s_sum = new double[(int)Phase.Count];
    static readonly long[] s_start = new long[(int)Phase.Count];
    static int s_frames, s_events;
    static long s_frameStart, s_lastFrameStart;
    static double s_frameMax, s_intervalMax, s_eventMax;
    static long s_allocStart, s_allocSum;
    static int s_gen0Start = -1, s_gen1Start, s_gen2Start;
    static int s_exceptions;
    static string? s_lastException;
    static bool s_hooked;

    public static void Begin(Phase p) => s_start[(int)p] = Stopwatch.GetTimestamp();

    public static void End(Phase p) =>
        s_sum[(int)p] += (Stopwatch.GetTimestamp() - s_start[(int)p]) * 1000.0 / Stopwatch.Frequency;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static void FrameBegin()
    {
        s_frameStart = Stopwatch.GetTimestamp();
        if (s_lastFrameStart != 0) s_intervalMax = Math.Max(s_intervalMax, Ms(s_frameStart - s_lastFrameStart));
        s_lastFrameStart = s_frameStart;
        s_allocStart = GC.GetAllocatedBytesForCurrentThread();
    }

    public static void FrameEnd()
    {
        s_allocSum += GC.GetAllocatedBytesForCurrentThread() - s_allocStart;
        s_frameMax = Math.Max(s_frameMax, Ms(Stopwatch.GetTimestamp() - s_frameStart));
        ++s_frames;
        if (s_gen0Start < 0) Reset();
    }

    public static void EventEnd()
    {
        double ms = Ms(Stopwatch.GetTimestamp() - s_start[(int)Phase.Events]);
        s_sum[(int)Phase.Events] += ms;
        s_eventMax = Math.Max(s_eventMax, ms);
        ++s_events;
    }

    public static void Reset()
    {
        if (!s_hooked)
        {
            // first-chance exceptions cost milliseconds each with a debugger attached
            s_hooked = true;
            AppDomain.CurrentDomain.FirstChanceException += (_, a) =>
            {
                ++s_exceptions;
                s_lastException = a.Exception.GetType().Name + ": " + a.Exception.Message;
            };
        }
        s_exceptions = 0;
        Array.Clear(s_sum);
        s_frames = s_events = 0;
        s_frameMax = s_intervalMax = s_eventMax = 0;
        s_allocSum = 0;
        s_gen0Start = GC.CollectionCount(0);
        s_gen1Start = GC.CollectionCount(1);
        s_gen2Start = GC.CollectionCount(2);
    }

    /// <summary>Averages since the last Reset (then resets).</summary>
    public static string Report()
    {
        int n = Math.Max(1, s_frames);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string r = string.Create(inv,
            $"ok frames={s_frames} step={s_sum[0] / n:F2} render3d={s_sum[1] / n:F2} uibuild={s_sum[2] / n:F2} " +
            $"uilayout={s_sum[3] / n:F2} uidraw={s_sum[4] / n:F2} frame_max={s_frameMax:F1} interval_max={s_intervalMax:F1} " +
            $"events={s_events} event_avg={s_sum[5] / Math.Max(1, s_events):F3} event_max={s_eventMax:F2} alloc_kb={s_allocSum / 1024.0 / n:F1} " +
            $"gc0={GC.CollectionCount(0) - s_gen0Start} gc1={GC.CollectionCount(1) - s_gen1Start} gc2={GC.CollectionCount(2) - s_gen2Start} exceptions={s_exceptions}");
        if (s_exceptions > 0) r += " last=[" + s_lastException + "]";
        Reset();
        return r;
    }
}
