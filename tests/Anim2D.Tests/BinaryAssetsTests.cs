using System;
using System.IO;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Every game file the showcase ships must load with the current reader (a stale export fails here, not on a phone).</summary>
public class ShowcaseAssetsTests
{
    [Fact]
    public void Every_exported_skeleton_in_the_showcase_loads_and_plays()
    {
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../examples/anim2d_showcase/Assets/anim2d"));
        var files = Directory.GetFiles(dir, "*.rigb");
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var pagesPath = Path.Combine(dir, Path.GetFileNameWithoutExtension(f) + ".pages.json");
            var pages = File.Exists(pagesPath) ? TexturePages.Read(File.ReadAllBytes(pagesPath)) : null;
            var data = RigBinary.Read(File.ReadAllBytes(f), pages);
            if (data.Animations.Count == 0)
            {
                // Driven by data, not animations (the HUD): it must still draw in its setup pose.
                var still = new SkeletonInstance(data);
                still.UpdateWorldTransform();
                var l0 = new DrawList();
                l0.Add(still);
                Assert.True(l0.IndexCount > 0, $"{Path.GetFileName(f)} draws nothing");
            }
            foreach (var a in data.Animations)
            {
                var s = new SkeletonInstance(data);
                s.Tracks.Play(0, a, true);
                for (int i = 0; i < 20; i++) s.Update(1 / 30f);
                var list = new DrawList();
                list.Add(s);
                Assert.True(list.IndexCount > 0, $"{Path.GetFileName(f)}/{a.Name} draws nothing");
            }
        }
    }
}
