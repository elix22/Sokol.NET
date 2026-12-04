using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>SkeletonBatch: many characters on all cores - the same picture as one thread, callbacks on the caller, no garbage.</summary>
/// <summary>Counts allocations on every thread: no other test may run beside it.</summary>
[CollectionDefinition("Alone", DisableParallelization = true)]
public class AloneCollection { }

[Collection("Alone")]
public class BatchTests
{
    static string Dir => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples", "anim2d_showcase", "Assets", "anim2d");
    static SkeletonData Load(string n) => File.Exists(Path.Combine(Dir, n + ".pages.json"))
        ? RigBinary.Read(File.ReadAllBytes(Path.Combine(Dir, n + ".rigb")), TexturePages.Read(File.ReadAllBytes(Path.Combine(Dir, n + ".pages.json"))))
        : RigBinary.Read(File.ReadAllBytes(Path.Combine(Dir, n + ".rigb")));

    static List<SkeletonInstance> Crowd(int n)
    {
        var hero = Load("hero"); var pip = Load("pip"); pip.Nested["hero"] = hero;
        var kinds = new (SkeletonData d, string a)[] { (hero, "walk"), (Load("kit"), "idle"), (Load("noodle"), "slither"), (pip, "hop"), (Load("vector"), "spin") };
        var list = new List<SkeletonInstance>();
        for (int i = 0; i < n; i++)
        {
            var (d, a) = kinds[i % kinds.Length];
            var s = new SkeletonInstance(d) { X = (i % 10) * 130, Y = (i / 10) * 130, ScaleX = 0.2f, ScaleY = 0.2f };
            s.Tracks.Play(0, d, a, true);
            list.Add(s);
        }
        return list;
    }

    [Fact]
    public void A_batch_draws_the_same_as_one_thread()
    {
        var a = Crowd(60); var b = Crowd(60);
        using var batch = new SkeletonBatch(4);
        var one = new DrawList { PixelsPerUnit = 2 }; var many = new DrawList { PixelsPerUnit = 2 };
        for (int f = 0; f < 30; f++)
        {
            foreach (var s in a) { s.Animate(1 / 60f); s.UpdateWorldTransform(); }
            batch.Update(b, 1 / 60f);
            one.Clear(); foreach (var s in a) one.Add(s);
            many.Clear(); batch.Draw(b, many);
        }
        Assert.Equal(one.Vertices.ToArray(), many.Vertices.ToArray());
        Assert.Equal(one.Indices.ToArray(), many.Indices.ToArray());
        Assert.Equal(one.Runs.Count, many.Runs.Count);
    }

    [Fact]
    public void Animation_events_reach_the_game_on_the_calling_thread_in_order()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        var ev = new EventData("tick");
        d.Events.Add(ev);
        var anim = new AnimationData("beat");
        var t = new EventTimeline(1);
        t.SetKey(0, new AnimEvent(0.05f, ev));
        anim.Timelines.Add(t); anim.Duration = 0.1f; anim.Seal();
        d.Animations.Add(anim);
        var crowd = new List<SkeletonInstance>();
        var heard = new List<(int index, int thread)>();
        for (int i = 0; i < 40; i++)
        {
            var s = new SkeletonInstance(d);
            s.Tracks.Play(0, anim, true);
            int k = i;
            s.Tracks.EventFired += (_, _) => heard.Add((k, Environment.CurrentManagedThreadId));
            crowd.Add(s);
        }
        using var batch = new SkeletonBatch(4);
        batch.Update(crowd, 0.06f);
        Assert.Equal(40, heard.Count);
        Assert.All(heard, h => Assert.Equal(Environment.CurrentManagedThreadId, h.thread));
        for (int i = 0; i < 40; i++) Assert.Equal(i, heard[i].index);         // sent in list order
    }

    [Fact]
    public void A_batch_allocates_nothing_per_frame_on_any_thread()
    {
        var crowd = Crowd(80);
        using var batch = new SkeletonBatch(4);
        var list = new DrawList { PixelsPerUnit = 2 };
        for (int f = 0; f < 60; f++) { batch.Update(crowd, 1 / 60f); list.Clear(); batch.Draw(crowd, list); }
        // Counted on every thread of the process: the test runner's own threads may allocate once in a while, so the
        // quietest of three windows is judged (garbage made per frame shows in every window).
        long per = long.MaxValue;
        for (int w = 0; w < 3; w++)
        {
            long a0 = GC.GetTotalAllocatedBytes(true);
            for (int f = 0; f < 100; f++) { batch.Update(crowd, 1 / 60f); list.Clear(); batch.Draw(crowd, list); }
            per = Math.Min(per, (GC.GetTotalAllocatedBytes(true) - a0) / 100);
        }
        Assert.True(per < 16, $"{per} bytes a frame across all threads");
    }
}
