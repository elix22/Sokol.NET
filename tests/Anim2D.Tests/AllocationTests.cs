using System;
using System.IO;
using Anim2D;
using Xunit;
namespace SokolAnim2DTests;
/// <summary>Playing and drawing a character allocates nothing per frame once warmed up (phones: no collector pauses).</summary>
public class AllocationTests
{
    [Fact] public void Every_showcase_character_plays_and_draws_without_allocating()
    {
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../examples/anim2d_showcase/Assets/anim2d"));
        foreach (var (name, anim) in new[] { ("hero", "walk"), ("kit", "idle"), ("noodle", "slither"), ("rig4", "crouch"), ("pip", "hop") })
        {
            var pages = TexturePages.Read(File.ReadAllBytes(Path.Combine(dir, name + ".pages.json")));
            var d = RigBinary.Read(File.ReadAllBytes(Path.Combine(dir, name + ".rigb")), pages);
            if (name == "pip") d.Nested["hero"] = RigBinary.Read(File.ReadAllBytes(Path.Combine(dir, "hero.rigb")), TexturePages.Read(File.ReadAllBytes(Path.Combine(dir, "hero.pages.json"))));
            var s = new SkeletonInstance(d);
            s.Tracks.Play(0, d, anim, true);
            var list = new DrawList();
            for (int i = 0; i < 60; i++) { s.Update(1 / 60f); list.Clear(); list.Add(s); }
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) { s.Update(1 / 60f); list.Clear(); list.Add(s); }
            long per = (GC.GetAllocatedBytesForCurrentThread() - a0) / 600;
            long u0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) s.Update(1 / 60f);
            long upd = (GC.GetAllocatedBytesForCurrentThread() - u0) / 600;
            Assert.True(per == 0 && upd == 0, $"{name}/{anim}: {per} bytes a frame drawn, {upd} updated");
        }
    }
}
