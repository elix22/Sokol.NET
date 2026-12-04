using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Static blocks: unchanged shapes kept as bone-space blocks a GPU renderer keeps, drawn with a transform.</summary>
public class StaticBlockTests
{
    static SkeletonData Drawing(string body) => Svg.Read($"<svg xmlns='http://www.w3.org/2000/svg'>{body}</svg>").Data;

    static readonly string Three = "<rect width='100' height='50' fill='red'/><circle cx='50' cy='25' r='20' fill='blue'/><rect x='10' y='10' width='5' height='5' fill='green'/>";

    [Fact]
    public void Shapes_on_one_bone_become_one_shared_block_that_moving_never_rebuilds()
    {
        var d = Drawing(Three);
        var a = new SkeletonInstance(d); var b = new SkeletonInstance(d);
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        a.UpdateWorldTransform(); b.X = 300; b.UpdateWorldTransform();
        list.Add(a); list.Add(b);
        Assert.Equal(0, list.VertexCount);                                   // no world vertices at all
        Assert.Equal(2, list.Runs.Count);
        Assert.Same(list.Runs[0].Block, list.Runs[1].Block);                  // one block, shared
        Assert.Equal(300, list.Runs[1].X - list.Runs[0].X, 1e-4f);
        Assert.True(list.StaticVertices > 0);
        // the block holds what the world vertices would have been, in bone space
        var plain = new DrawList { PixelsPerUnit = 2 };
        plain.Add(a);
        Assert.Equal(plain.VertexCount, list.Runs[0].Block!.Vertices.Length);
        // moving: the same block, nothing made, no garbage
        var block = list.Runs[0].Block;
        for (int i = 0; i < 5; i++) { a.X = i; a.UpdateWorldTransform(); list.Clear(); list.Add(a); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) { a.X = i * 0.5f; a.UpdateWorldTransform(); list.Clear(); list.Add(a); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Same(block, list.Runs[0].Block);
        Assert.Equal(99.5f, list.Runs[0].X, 1e-3f);
    }

    [Fact]
    public void Tinted_clipped_and_in_between_attachments_keep_their_order_and_the_old_path()
    {
        var d = Drawing(Three);
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        s.Slots[1].Color = new Rgba(1, 1, 1, 0.5f);                          // the circle faded: drawn as before, between two blocks
        list.Add(s);
        Assert.Equal(3, list.Runs.Count);
        Assert.NotNull(list.Runs[0].Block); Assert.Null(list.Runs[1].Block); Assert.NotNull(list.Runs[2].Block);
        Assert.True(list.VertexCount > 0);
    }

    static float WorldArea(DrawList list)
    {
        float a = 0;
        var v = list.Vertices; var ix = list.Indices;
        foreach (var r in list.Runs)
        {
            if (r.Block != null) continue;
            for (int i = 0; i < r.IndexCount; i += 3)
            {
                var p = v[r.VertexStart + ix[r.IndexStart + i]]; var q = v[r.VertexStart + ix[r.IndexStart + i + 1]]; var w = v[r.VertexStart + ix[r.IndexStart + i + 2]];
                if ((p.Light >> 24) < 255 || (q.Light >> 24) < 255 || (w.Light >> 24) < 255) continue;
                a += MathF.Abs((q.X - p.X) * (w.Y - p.Y) - (w.X - p.X) * (q.Y - p.Y)) / 2;
            }
        }
        return a;
    }

    static float BlockArea(DrawList list)
    {
        float a = 0;
        foreach (var r in list.Runs)
        {
            if (r.Block is not { } b) continue;
            for (int i = 0; i < b.Indices.Length; i += 3)
            {
                var p = b.Vertices[b.Indices[i]]; var q = b.Vertices[b.Indices[i + 1]]; var w = b.Vertices[b.Indices[i + 2]];
                if ((p.Light >> 24) < 255 || (q.Light >> 24) < 255 || (w.Light >> 24) < 255) continue;
                a += MathF.Abs((q.X - p.X) * (w.Y - p.Y) - (w.X - p.X) * (q.Y - p.Y)) / 2;
            }
        }
        return a;
    }

    [Fact]
    public void A_clip_on_the_same_bone_cuts_once_in_bone_space_and_moving_never_cuts_again()
    {
        var clipped = Svg.Read("<svg xmlns='http://www.w3.org/2000/svg'><clipPath id='c'><rect width='40' height='40'/></clipPath>"
            + "<g clip-path='url(#c)'><rect width='100' height='50'/></g></svg>").Data;
        var c = new SkeletonInstance(clipped); c.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        list.Add(c);
        Assert.NotNull(list.Runs.Single().Block);
        Assert.True(list.ClippedTriangles > 0);                               // cut once
        Assert.Equal(40 * 40, BlockArea(list), 4f);                           // what the clip lets through
        var block = list.Runs[0].Block;
        for (int i = 0; i < 20; i++) { c.X = i * 3; c.ScaleX = 1 + i * 0.01f; c.UpdateWorldTransform(); list.Clear(); list.Add(c); }
        Assert.Equal(0, list.ClippedTriangles);                               // not cut again
        Assert.Same(block, list.Runs[0].Block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { c.X = i; c.UpdateWorldTransform(); list.Clear(); list.Add(c); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void A_clip_on_another_bone_that_moves_against_the_shape_is_cut_again()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "window", d.Bones[0]));
        d.Slots.Add(new SlotData(0, "clip", d.Bones[1]) { AttachmentName = "clip" });
        d.Slots.Add(new SlotData(1, "wall", d.Bones[0]) { AttachmentName = "wall" });
        var skin = new SkinData("default");
        skin.Set(0, "clip", new ClipAttachment("clip") { VertexCount = 4, Vertices = new float[] { 0, 0, 20, 0, 20, 20, 0, 20 }, EndSlot = d.Slots[1] });
        var wall = new ShapeAttachment("wall") { Kind = ShapeKind.Rectangle, Width = 100, Height = 100 };
        wall.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        skin.Set(1, "wall", wall);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var s = new SkeletonInstance(d);
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        s.UpdateWorldTransform(); list.Add(s);
        Assert.Equal(20 * 20, BlockArea(list), 2f);
        var first = list.Runs[0].Block;
        s.FindBone("window")!.Pose.X = 10; s.UpdateWorldTransform(); list.Clear(); list.Add(s);
        // the window moved over the wall: no second cut is kept - the wall is clipped where it is drawn
        Assert.True(list.ClippedTriangles > 0);
        Assert.Null(list.Runs[0].Block);
        Assert.Equal(20 * 20, WorldArea(list), 2f);
        // moving on every frame costs no garbage
        for (int i = 0; i < 5; i++) { s.FindBone("window")!.Pose.X = 10 + i; s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { s.FindBone("window")!.Pose.X = 15 + i * 0.1f; s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // world-space truth: the same cut the usual path makes
        var plain = new DrawList { PixelsPerUnit = 2 };
        plain.Add(s);
        Assert.True(plain.ClippedTriangles > 0);
    }

    [Fact]
    public void A_block_off_the_view_is_culled_whole_and_batches_carry_blocks()
    {
        var d = Drawing(Three);
        var s = new SkeletonInstance(d) { X = 5000 };
        s.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        list.SetView(-100, -100, 100, 100);
        list.Add(s);
        Assert.Empty(list.Runs);
        Assert.Equal(3, list.Culled);
        Assert.True(s.DrawnBounds.X > 4000);                                 // the box is still known
        list.ClearView();
        var crowd = Enumerable.Range(0, 30).Select(i => new SkeletonInstance(d) { X = i * 120 }).ToList();
        using var batch = new SkeletonBatch(3);
        list.Clear();
        batch.Draw(crowd, list, updateWorld: true);
        Assert.Equal(30, list.Runs.Count(r => r.Block != null));
        Assert.Single(list.Runs.Select(r => r.Block).Distinct());
        for (int i = 0; i < 30; i++) Assert.Equal(i * 120, list.Runs[i].X, 1e-3f);    // in list order
    }
}
