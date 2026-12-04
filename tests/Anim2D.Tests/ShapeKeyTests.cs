using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Keyable shape settings (colours, sizes, trims, path tweens) and paths bent by bones.</summary>
public class ShapeKeyTests
{
    /// <summary>root → a (x 0) → b (x 100); slot "s" on root shows shape "box" (100 × 50 red, black stroke 4).</summary>
    static SkeletonData Rig(ShapeAttachment? shape = null)
    {
        var d = new SkeletonData { Name = "shapes" };
        var root = new BoneData(0, "root", null);
        var a = new BoneData(1, "a", root);
        var b = new BoneData(2, "b", a) { X = 100 };
        d.Bones.Add(root); d.Bones.Add(a); d.Bones.Add(b);
        d.Slots.Add(new SlotData(0, "s", root) { AttachmentName = "box" });
        var skin = new SkinData("default");
        shape ??= Box();
        skin.Set(0, "box", shape);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static ShapeAttachment Box()
    {
        var s = new ShapeAttachment("box") { Kind = ShapeKind.Rectangle, Width = 100, Height = 50 };
        s.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(1, 0, 0, 1)) });
        s.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 4 });
        return s;
    }

    static AnimationData Keys(SkeletonData d, string name, params Timeline[] tls)
    {
        var a = new AnimationData(name);
        a.Timelines.AddRange(tls);
        a.Seal();
        d.Animations.Add(a);
        return a;
    }

    static ShapeTimeline Two(SkeletonData d, ShapeProperty p, int index, float[] v0, float[] v1)
    {
        var t = new ShapeTimeline(2, 0, (ShapeAttachment)d.DefaultSkin!.Get(0, "box")!, p, index);
        t.SetKey(0, 0, v0); t.SetKey(1, 1, v1);
        return t;
    }

    static DrawList Drawn(SkeletonInstance s)
    {
        s.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        list.Add(s);
        return list;
    }

    /// <summary>The drawn vertices' box (min x, min y, max x, max y): live shapes are drawn as vertices, not blocks.</summary>
    static System.Numerics.Vector4 Box(DrawList l)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int i = 0; i < l.VertexCount; i++)
        {
            var v = l.Vertices[i];
            x0 = MathF.Min(x0, v.X); y0 = MathF.Min(y0, v.Y); x1 = MathF.Max(x1, v.X); y1 = MathF.Max(y1, v.Y);
        }
        return new(x0, y0, x1, y1);
    }

    static bool HasColor(DrawList l, uint rgbOpaque) =>
        Enumerable.Range(0, l.VertexCount).Any(i => l.Vertices[i].Light == rgbOpaque)
        || l.Runs.Any(r => r.Block != null && r.Block.Vertices.Any(v => v.Light == rgbOpaque));

    [Fact]
    public void A_colour_key_changes_only_that_skeletons_copy_and_only_recolours()
    {
        var d = Rig();
        Keys(d, "blue", Two(d, ShapeProperty.FillColor, 0, new[] { 1f, 0, 0, 1 }, new[] { 0f, 0, 1, 1 }));
        var shared = (ShapeAttachment)d.DefaultSkin!.Get(0, "box")!;
        var a = new SkeletonInstance(d); var b = new SkeletonInstance(d);
        a.Tracks.Play(0, d, "blue", loop: false);
        a.Update(0.5f);
        var la = Drawn(a); var lb = Drawn(b);
        uint half = new Rgba(0.5f, 0, 0.5f, 1).Pack(), red = new Rgba(1, 0, 0, 1).Pack();
        Assert.True(HasColor(la, half));                       // a: half way from red to blue
        Assert.False(HasColor(la, red));
        Assert.True(HasColor(lb, red));                        // b: untouched; the shared shape too
        Assert.Equal(new Rgba(1, 0, 0, 1), shared.Fills[0].Paint.Color);
        Assert.NotNull(lb.Runs[0].Block);                      // b still drawn as a static block
        Assert.Null(la.Runs[0].Block);                         // a's copy drawn each frame

        // colour alone: the same triangles, recoloured
        var live = a.Slots[0].FindLive(shared)!;
        var mesh = live.Shape.MeshFor(2);
        a.Update(0.25f);
        Drawn(a);
        Assert.Same(mesh, live.Shape.MeshFor(2));
        Assert.Equal(new Rgba(0.25f, 0, 0.75f, 1), live.Shape.Fills[0].Paint.Color);
    }

    [Fact]
    public void Animated_colours_allocate_nothing_per_frame()
    {
        var d = Rig();
        var t = new ShapeTimeline(3, 0, (ShapeAttachment)d.DefaultSkin!.Get(0, "box")!, ShapeProperty.StrokeColor, 0);
        t.SetKey(0, 0, new[] { 0f, 0, 0, 1 }); t.SetKey(1, 1, new[] { 0f, 1, 0, 1 }); t.SetKey(2, 2, new[] { 0f, 0, 0, 1 });
        Keys(d, "pulse", t, Two(d, ShapeProperty.Opacity, 0, new[] { 1f }, new[] { 0.5f }));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "pulse", loop: true);
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        for (int i = 0; i < 10; i++) { s.Update(1 / 60f); s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) { s.Update(1 / 60f); s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void A_size_key_builds_new_triangles_and_the_setup_comes_back_when_the_animation_ends()
    {
        var d = Rig();
        Keys(d, "grow", Two(d, ShapeProperty.Size, 0, new[] { 100f, 50 }, new[] { 300f, 50 }));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "grow", loop: false);
        s.Update(1f);
        var big = Drawn(s);
        Assert.InRange(Box(big).Z - Box(big).X, 300, 310);   // 300 wide plus the stroke
        s.Tracks.Clear(0);
        s.Update(0.1f);
        var back = Drawn(s);
        Assert.InRange(Box(back).Z - Box(back).X, 100, 110);
    }

    [Fact]
    public void Mixing_blends_a_shape_setting_like_any_other_value()
    {
        var d = Rig();
        Keys(d, "wide", Two(d, ShapeProperty.StrokeWidth, 0, new[] { 20f }, new[] { 20f }));
        var s = new SkeletonInstance(d);
        var e = s.Tracks.Play(0, d, "wide", loop: true);
        e.Alpha = 0.5f;
        s.Update(0.1f);
        var live = s.Slots[0].FindLive((ShapeAttachment)d.DefaultSkin!.Get(0, "box")!)!;
        Assert.Equal(12, live.Values[ShapeChannels.Start(live.Source, ShapeProperty.StrokeWidth, 0)], 1e-4f);   // 4 + (20 - 4) / 2
    }

    [Fact]
    public void Path_keys_tween_the_knots()
    {
        var tri = new ShapeAttachment("box") { Kind = ShapeKind.Path };
        tri.Contours.Add(Paths.Polygon(new[] { 0f, 0, 100, 0, 50, 80 }));
        tri.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var d = Rig(tri);
        var t = new ShapePathTimeline(2, 0, tri);
        var up = new float[18];
        for (int k = 0; k < 3; k++) up[12 + k * 2 + 1] = 40;    // the third knot (in, point, out handles) 40 higher
        t.SetKey(0, 0, null); t.SetKey(1, 1, up);
        Keys(d, "peak", t);
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "peak", loop: false);
        s.Update(0.5f);
        var l = Drawn(s);
        Assert.InRange(Box(l).W, 99, 101.5f);                  // 80 + 20 (half way), plus the smooth edge
        Assert.Equal(80, tri.Contours[0].Knots[15]);             // the shared path is unchanged
    }

    [Fact]
    public void A_path_bound_to_two_bones_bends_with_them()
    {
        // a bar along x from 0 to 200: the left half on bone a, the right half on bone b (which starts at x 100)
        var bar = new ShapeAttachment("box") { Kind = ShapeKind.Path };
        var c = Paths.Polygon(new[] { 0f, -10, 200, -10, 200, 10, 0, 10 });
        var bones = new System.Collections.Generic.List<int>(); var w = new System.Collections.Generic.List<float>();
        for (int p = 0; p < c.Knots.Length / 2; p++)
        {
            float x = c.Knots[p * 2], y = c.Knots[p * 2 + 1];
            if (x < 100) { bones.Add(1); bones.Add(1); w.Add(x); w.Add(y); w.Add(1); }
            else { bones.Add(1); bones.Add(2); w.Add(x - 100); w.Add(y); w.Add(1); }
        }
        c.Bones = bones.ToArray(); c.Weights = w.ToArray();
        bar.Contours.Add(c);
        bar.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var d = Rig(bar);
        Assert.True(bar.Weighted);
        var s = new SkeletonInstance(d);
        var straight = Drawn(s);
        Assert.InRange(Box(straight).Z, 200, 201.5f);
        s.Bones[2].Pose.Rotation = 90;                           // b turns up: the right end now points up from x 100
        var bent = Drawn(s);
        Assert.InRange(Box(bent).Z, 109, 111.5f);
        Assert.InRange(Box(bent).W, 99, 101.5f);                 // the right half (100 long) now points up
        // still: nothing new is made
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        for (int i = 0; i < 5; i++) { s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Shape_keys_and_bone_weights_survive_both_file_kinds()
    {
        var bar = new ShapeAttachment("box") { Kind = ShapeKind.Path };
        var c = Paths.Polygon(new[] { 0f, 0, 100, 0, 100, 10 });
        c.Bones = Enumerable.Range(0, 9).SelectMany(_ => new[] { 1, 2 }).ToArray();
        c.Weights = c.Knots.Select((v, i) => v).Chunk(2).SelectMany(p => new[] { p[0], p[1], 1f }).ToArray();
        bar.Contours.Add(c);
        bar.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        bar.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 3 });
        var d = Rig(bar);
        var trim = new ShapeTimeline(2, 0, bar, ShapeProperty.StrokeTrim, 0);
        trim.SetKey(0, 0, new[] { 0f, 0, 0 }, CurveType.EaseOut); trim.SetKey(1, 2, new[] { 0f, 1, 0.25f });
        var col = new ShapeTimeline(2, 0, bar, ShapeProperty.FillColor, 0);
        col.SetKey(0, 0, new[] { 1f, 1, 1, 1 }); col.SetKey(1, 1, new[] { 0f, 0.4f, 0.8f, 1 });
        col.SetBezier(0, 0, 0.3f, 0.9f, 0.7f, 0.1f);
        var path = new ShapePathTimeline(2, 0, bar);
        path.SetKey(0, 0, null); path.SetKey(1, 1, Enumerable.Repeat(2f, 18).ToArray());
        Keys(d, "all", trim, col, path);

        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var sh = (ShapeAttachment)back.DefaultSkin!.Get(0, "box")!;
            Assert.Equal(c.Bones, sh.Contours[0].Bones);
            Assert.Equal(c.Weights, sh.Contours[0].Weights);
            var a = back.FindAnimation("all")!;
            var t2 = a.Timelines.OfType<ShapeTimeline>().Single(t => t.Property == ShapeProperty.StrokeTrim);
            Assert.Equal(new[] { 0f, 0, 0, 0, 1, 0.25f }, t2.Values);
            Assert.Equal(CurveType.EaseOut, t2.Curves[0]);
            var c2 = a.Timelines.OfType<ShapeTimeline>().Single(t => t.Property == ShapeProperty.FillColor);
            Assert.Equal(col.ValueAt(0.5f, 0), c2.ValueAt(0.5f, 0), 0.01f);
            Assert.Equal(0.4f, c2.Values[5], 0.01f);
            var p2 = a.Timelines.OfType<ShapePathTimeline>().Single();
            Assert.Null(p2.Offsets[0]);
            Assert.Equal(2f, p2.Offsets[1]![17]);
        }
    }

    static long RebuildBytes(ShapeAttachment shared, Action<ShapeAttachment, int> change)
    {
        var live = shared.CopyForLive();
        for (int i = 0; i < 14; i++) { change(live, i % 7); live.Changed(); live.MeshFor(2); }     // one full cycle: room grown once
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++) { change(live, i % 7); live.Changed(); live.MeshFor(2); }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Outlines_changed_every_frame_are_built_again_in_place_without_garbage()
    {
        // a placed, turned rounded rectangle with a linear gradient, a blurred fill and a dashed stroke
        var a = new ShapeAttachment("a") { Kind = ShapeKind.Rectangle, Width = 120, Height = 60, CornerRadius = 12, X = 5, Y = 3, Rotation = 20 };
        var grad = new Paint { Kind = PaintKind.Linear, X0 = -60, X1 = 60 };
        grad.Stops.Add(new GradientStop(0, new Rgba(1, 0, 0, 1))); grad.Stops.Add(new GradientStop(1, new Rgba(0, 0, 1, 1)));
        a.Fills.Add(new ShapeFill { Paint = grad });
        a.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(0, 0, 0, 0.3f)), Blur = 4 });
        a.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 3, Dashes = new[] { 8f, 4 }, Join = StrokeJoin.Round });
        Assert.Equal(0, RebuildBytes(a, (s, i) => { s.Width = 120 + i * 3; }));
        Assert.Equal(0, RebuildBytes(a, (s, i) => { s.Strokes[0].DashOffset = i; }));

        // a ring (outline and hole: the band fill) with an open, square-capped, trimmed stroke
        var ring = new ShapeAttachment("ring") { Kind = ShapeKind.Path };
        ring.Contours.Add(Paths.Ellipse(50, 50));
        ring.Contours.Add(Paths.Reverse(Paths.Ellipse(25, 25)));
        ring.Contours.Add(new ShapeContour { Closed = false, Knots = new float[] { -80, 0, -80, 0, -70, 20, 80, 0, 70, 20, 80, 0 } });
        ring.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White), Rule = FillRule.EvenOdd });
        ring.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 6, Cap = StrokeCap.Square, TrimEnd = 0.6f });
        Assert.Equal(0, RebuildBytes(ring, (s, i) => { s.Contours[1].Knots[3] = -25 + i; s.Strokes[0].TrimOffset = i * 0.05f; }));

        // a star with a radial gradient and a thin stroke
        var star = new ShapeAttachment("star") { Kind = ShapeKind.Star, Width = 100, Height = 100, Sides = 6, InnerRadius = 0.45f };
        var rad = new Paint { Kind = PaintKind.Radial, X1 = 50 };
        rad.Stops.Add(new GradientStop(0, Rgba.White)); rad.Stops.Add(new GradientStop(1, new Rgba(1, 0.6f, 0, 1)));
        star.Fills.Add(new ShapeFill { Paint = rad });
        star.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 0.5f });
        Assert.Equal(0, RebuildBytes(star, (s, i) => { s.InnerRadius = 0.4f + i * 0.02f; s.Rotation = i * 5; }));
    }

    [Fact]
    public void An_outline_animation_drawn_every_frame_allocates_nothing()
    {
        var d = Rig();
        var t = new ShapeTimeline(3, 0, (ShapeAttachment)d.DefaultSkin!.Get(0, "box")!, ShapeProperty.Size, 0);
        t.SetKey(0, 0, new[] { 100f, 50 }); t.SetKey(1, 1, new[] { 160f, 80 }); t.SetKey(2, 2, new[] { 100f, 50 });
        var trim = Two(d, ShapeProperty.StrokeTrim, 0, new[] { 0f, 0.2f, 0 }, new[] { 0f, 1, 0.5f });
        Keys(d, "breathe", t, trim);
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "breathe", loop: true);
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        for (int i = 0; i < 240; i++) { s.Update(1 / 60f); s.UpdateWorldTransform(); list.Clear(); list.Add(s); }   // a full loop: room grown once
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) { s.Update(1 / 60f); s.UpdateWorldTransform(); list.Clear(); list.Add(s); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(list.VertexCount > 0);
    }

    [Fact]
    public void A_placed_and_turned_shape_bound_to_bones_stays_put_until_a_bone_moves()
    {
        // the bar's own outline is turned 90 degrees and moved by (100, 0): placed, it runs from (100, 0) up to (100, 200)
        var bar = new ShapeAttachment("box") { Kind = ShapeKind.Path, X = 100, Rotation = 90 };
        var c = Paths.Polygon(new[] { 0f, -10, 200, -10, 200, 10, 0, 10 });
        var bones = new System.Collections.Generic.List<int>(); var w = new System.Collections.Generic.List<float>();
        for (int p = 0; p < c.Knots.Length / 2; p++)
        {
            float x = c.Knots[p * 2], y = c.Knots[p * 2 + 1];
            float px = 100 - y, py = x;                          // placed (turned 90, moved 100 along x)
            bones.Add(1); bones.Add(1); w.Add(px); w.Add(py); w.Add(1);      // all on bone a (at the origin)
        }
        c.Bones = bones.ToArray(); c.Weights = w.ToArray();
        bar.Contours.Add(c);
        bar.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var s = new SkeletonInstance(Rig(bar));
        var still = Box(Drawn(s));
        Assert.InRange(still.X, 89, 91); Assert.InRange(still.Z, 109, 111);   // where the placed bar is, not placed twice
        Assert.InRange(still.W, 199, 201.5f);
        s.Bones[1].Pose.X = 50;                                  // bone a moves: the bar follows it
        var moved = Box(Drawn(s));
        Assert.InRange(moved.X, 139, 141);
    }

    [Fact]
    public void A_concave_comb_is_filled_exactly_once()
    {
        // a comb: 12 teeth 10 wide and 60 long on a 240 x 20 back - many reflex corners, no crossing
        var pts = new System.Collections.Generic.List<float> { 0, 0, 240, 0 };
        for (int t = 11; t >= 0; t--) { float x = t * 20; pts.AddRange(new float[] { x + 20, 20, x + 20, 80, x + 10, 80, x + 10, 20 }); }
        pts.AddRange(new float[] { 0, 20 });     // back along the comb's back to the left end
        var comb = new ShapeAttachment("comb") { Kind = ShapeKind.Path };
        comb.Contours.Add(Paths.Polygon(pts.ToArray()));
        comb.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var m = comb.MeshFor(8);
        float inside = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
            if (m.Colors[a].A < 1 || m.Colors[b].A < 1 || m.Colors[c].A < 1) continue;     // the smooth edge
            float ax = m.Positions[a * 2], ay = m.Positions[a * 2 + 1], bx = m.Positions[b * 2], by = m.Positions[b * 2 + 1];
            float cx = m.Positions[c * 2], cy = m.Positions[c * 2 + 1];
            inside += MathF.Abs((bx - ax) * (cy - ay) - (cx - ax) * (by - ay)) / 2;
        }
        Assert.Equal(240 * 20 + 12 * 10 * 60, inside, 1f);
    }
}
