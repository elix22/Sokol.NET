using System;
using System.Collections.Generic;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>M8: vector shapes - fills (both rules, self-crossing), strokes, trim, dashes, gradients, drawing, files.</summary>
public class VectorTests
{
    /// <summary>The area of the solid part (triangles whose three corners are fully covered: the smooth edge left out).</summary>
    static float SolidArea(VectorMesh m)
    {
        float a = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int p = m.Indices[i], q = m.Indices[i + 1], r = m.Indices[i + 2];
            if (m.Colors[p].A < 0.999f || m.Colors[q].A < 0.999f || m.Colors[r].A < 0.999f) continue;
            float x0 = m.Positions[p * 2], y0 = m.Positions[p * 2 + 1], x1 = m.Positions[q * 2], y1 = m.Positions[q * 2 + 1], x2 = m.Positions[r * 2], y2 = m.Positions[r * 2 + 1];
            a += MathF.Abs((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)) / 2;
        }
        return a;
    }

    static ShapeAttachment Filled(ShapeKind kind, float w, float h, FillRule rule = FillRule.NonZero)
    {
        var s = new ShapeAttachment("s") { Kind = kind, Width = w, Height = h };
        s.Fills.Add(new ShapeFill { Rule = rule, Paint = Paint.Solid(new Rgba(1, 0, 0)) });
        return s;
    }

    static ShapeContour Square(float half, bool reversed)
    {
        var c = Paths.Polygon(new[] { -half, -half, half, -half, half, half, -half, half });
        return reversed ? Paths.Reverse(c) : c;
    }

    [Fact]
    public void Primitive_fills_cover_their_exact_area()
    {
        Assert.Equal(200 * 100, SolidArea(VectorMesh.Build(Filled(ShapeKind.Rectangle, 200, 100), 1)), 1f);
        var rounded = Filled(ShapeKind.Rectangle, 200, 100); rounded.CornerRadius = 20;
        Assert.Equal(200 * 100 - (4 - MathF.PI) * 400, SolidArea(VectorMesh.Build(rounded, 4)), 20f);
        Assert.Equal(MathF.PI * 100 * 50, SolidArea(VectorMesh.Build(Filled(ShapeKind.Ellipse, 200, 100), 4)), 30f);
        Assert.Equal(200 * 100 / 2f, SolidArea(VectorMesh.Build(Filled(ShapeKind.Triangle, 200, 100), 1)), 1f);
    }

    [Fact]
    public void Fill_rules_decide_holes_and_overlaps()
    {
        ShapeAttachment Ring(FillRule rule, bool innerReversed)
        {
            var s = new ShapeAttachment("ring") { Kind = ShapeKind.Path };
            s.Contours.Add(Square(50, false));
            s.Contours.Add(Square(20, innerReversed));
            s.Fills.Add(new ShapeFill { Rule = rule, Paint = Paint.Solid(Rgba.White) });
            return s;
        }
        float ring = 100 * 100 - 40 * 40;
        Assert.Equal(ring, SolidArea(VectorMesh.Build(Ring(FillRule.EvenOdd, false), 1)), 1f);     // even-odd: a hole either way
        Assert.Equal(ring, SolidArea(VectorMesh.Build(Ring(FillRule.NonZero, true), 1)), 1f);      // non-zero: a hole when turned back
        Assert.Equal(100 * 100, SolidArea(VectorMesh.Build(Ring(FillRule.NonZero, false), 1)), 1f); // non-zero: filled when turned the same way

        // A five-point star drawn in one stroke (each point joined to the one two along): it crosses itself.
        var pts = new List<float>();
        for (int i = 0; i < 5; i++) { float a = MathF.PI / 2 + i * 2 * MathF.Tau / 5; pts.Add(MathF.Cos(a) * 100); pts.Add(MathF.Sin(a) * 100); }
        var star = new ShapeAttachment("star") { Kind = ShapeKind.Path };
        star.Contours.Add(Paths.Polygon(pts.ToArray()));
        star.Fills.Add(new ShapeFill { Rule = FillRule.NonZero, Paint = Paint.Solid(Rgba.White) });
        float full = SolidArea(VectorMesh.Build(star, 1));
        star.Fills[0].Rule = FillRule.EvenOdd;
        float holed = SolidArea(VectorMesh.Build(star, 1));
        // the inner pentagon (radius 100 * cos 72 / cos 36) is filled by non-zero and empty for even-odd
        float r = 100 * MathF.Cos(MathF.Tau / 5) / MathF.Cos(MathF.PI / 5);
        float pentagon = 5f / 2 * r * r * MathF.Sin(MathF.Tau / 5);
        Assert.Equal(pentagon, full - holed, 2f);
    }

    static ShapeAttachment Line(float length, float width, StrokeCap cap)
    {
        var s = new ShapeAttachment("line") { Kind = ShapeKind.Path };
        s.Contours.Add(new ShapeContour { Closed = false, Knots = new float[] { 0, 0, 0, 0, 0, 0, length, 0, length, 0, length, 0 } });
        s.Strokes.Add(new ShapeStroke { Width = width, Cap = cap, Paint = Paint.Solid(Rgba.Black) });
        return s;
    }

    [Fact]
    public void Strokes_cover_their_width_with_the_caps_asked_for()
    {
        Assert.Equal(100 * 10, SolidArea(VectorMesh.Build(Line(100, 10, StrokeCap.Butt), 1)), 1f);
        Assert.Equal(110 * 10, SolidArea(VectorMesh.Build(Line(100, 10, StrokeCap.Square), 1)), 1f);
        Assert.Equal(100 * 10 + MathF.PI * 25, SolidArea(VectorMesh.Build(Line(100, 10, StrokeCap.Round), 4)), 3f);
        // a square's outline: 4 sides of 100 x 4, corners joined (miter fills the corner squares)
        var sq = new ShapeAttachment("sq") { Kind = ShapeKind.Rectangle, Width = 100, Height = 100 };
        sq.Strokes.Add(new ShapeStroke { Width = 4, Join = StrokeJoin.Miter, Paint = Paint.Solid(Rgba.Black) });
        // Known limit: at each corner the two sides' strips overlap on the inner side (2 x 2 here), so the triangles add up to
        // 4 x 4 more than the painted area. Opaque strokes look the same; a see-through one is a little darker inside corners.
        Assert.Equal(104 * 104 - 96 * 96 + 4 * 4, SolidArea(VectorMesh.Build(sq, 1)), 2f);
        sq.Strokes[0].Align = StrokeAlign.Inside;
        float inside = SolidArea(VectorMesh.Build(sq, 1));
        Assert.Equal(100 * 100 - 92 * 92 + 4 * 16, inside, 2f);   // inside: the strips lie wholly inside, 4 wide: 4 x 4 overlaps
    }

    [Fact]
    public void Trim_and_dashes_stroke_only_part_of_the_outline()
    {
        var half = Line(100, 10, StrokeCap.Butt);
        half.Strokes[0].TrimEnd = 0.5f;
        Assert.Equal(50 * 10, SolidArea(VectorMesh.Build(half, 1)), 1f);
        half.Strokes[0].TrimStart = 0.25f; half.Strokes[0].TrimEnd = 0.5f; half.Strokes[0].TrimOffset = 0.5f;   // 0.75..1.0
        Assert.Equal(25 * 10, SolidArea(VectorMesh.Build(half, 1)), 1f);
        var dashed = Line(100, 10, StrokeCap.Butt);
        dashed.Strokes[0].Dashes = new float[] { 10, 10 };
        Assert.Equal(5 * 10 * 10, SolidArea(VectorMesh.Build(dashed, 1)), 1f);
    }

    [Fact]
    public void Gradients_sample_their_own_row_of_the_ramp_texture()
    {
        var s = Filled(ShapeKind.Rectangle, 200, 100);
        var p = new Paint { Kind = PaintKind.Linear, X0 = -100, X1 = 100 };
        p.Stops.Add(new GradientStop(0, new Rgba(1, 0, 0))); p.Stops.Add(new GradientStop(1, new Rgba(0, 0, 1)));
        s.Fills[0].Paint = p;
        var m = VectorMesh.Build(s, 1);
        int row = GradientRamps.RowOf(p);
        Assert.True(row > 0);
        for (int i = 0; i < m.VertexCount; i++)
        {
            float x = m.Positions[i * 2];
            Assert.Equal(GradientRamps.U((x + 100) / 200), m.Uvs[i * 2], 1e-4f);   // u follows the gradient exactly (the GPU interpolates it)
            Assert.Equal(GradientRamps.RowV(row), m.Uvs[i * 2 + 1], 1e-5f);
            Assert.Equal(1f, m.Colors[i].R);                                          // white: the colour comes from the texture
        }
        int o = row * GradientRamps.Width * 4;
        Assert.Equal(255, GradientRamps.Pixels[o]); Assert.Equal(0, GradientRamps.Pixels[o + 2]);                   // red at the start
        int e = (row * GradientRamps.Width + GradientRamps.Width - 1) * 4;
        Assert.Equal(0, GradientRamps.Pixels[e]); Assert.Equal(255, GradientRamps.Pixels[e + 2]);                   // blue at the end
        Assert.Equal(row, GradientRamps.RowOf(p));                                                                 // made once

        var radial = Filled(ShapeKind.Ellipse, 200, 200);
        var rp = new Paint { Kind = PaintKind.Radial, X1 = 100 };
        rp.Stops.Add(new GradientStop(0, Rgba.White)); rp.Stops.Add(new GradientStop(1, Rgba.Black));
        radial.Fills[0].Paint = rp;
        var rm = VectorMesh.Build(radial, 1);
        int rrow = GradientRamps.RowOf(rp);
        for (int v = 0; v < rm.VertexCount; v++)
        {
            float x = rm.Positions[v * 2], y = rm.Positions[v * 2 + 1];
            // the gradient's own space (the shader takes the length per pixel): exact, no fine triangles needed
            Assert.Equal(x / 100, rm.Uvs[v * 2], 1e-4f); Assert.Equal(y / 100, rm.Uvs[v * 2 + 1], 1e-4f);
            Assert.Equal(new Rgba(rrow / 255f, 0, 0, 0.5f).Pack(), rm.Darks[v].Pack());
        }
        Assert.True(rm.Indices.Count / 3 < 400, $"a radial fill is not cut fine ({rm.Indices.Count / 3} triangles)");
    }

    static SkeletonData WithShape(ShapeAttachment s, bool clip = false)
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "arm", d.Bones[0]) { X = 50, Rotation = 90 });
        int slot = 0;
        var skin = new SkinData("default");
        if (clip)
        {
            d.Slots.Add(new SlotData(slot, "clip", d.Bones[0]) { AttachmentName = "clip" });
            skin.Set(slot++, "clip", new ClipAttachment("clip") { VertexCount = 4, Vertices = new float[] { -1000, -1000, 1000, -1000, 1000, 0, -1000, 0 } });
        }
        d.Slots.Add(new SlotData(slot, "shape", d.Bones[1]) { AttachmentName = "s" });
        skin.Set(slot, "s", s);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    [Fact]
    public void A_shape_is_drawn_on_its_bone_with_colour_per_vertex_and_clipped_with_its_colours()
    {
        var s = Filled(ShapeKind.Rectangle, 40, 20);
        s.Fills[0].Paint = Paint.Solid(new Rgba(0, 1, 0, 0.5f));
        var inst = new SkeletonInstance(WithShape(s));
        inst.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 1 };
        list.Add(inst);
        Assert.Same(GradientRamps.Page, list.Runs[0].Page);
        var v = list.Vertices;
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        bool sawFringe = false;
        foreach (var x in v)
        {
            if ((x.Light >> 24) == 0) { sawFringe = true; continue; }      // the smooth edge fades to nothing
            minX = MathF.Min(minX, x.X); maxX = MathF.Max(maxX, x.X); minY = MathF.Min(minY, x.Y); maxY = MathF.Max(maxY, x.Y);
            Assert.Equal(new Rgba(0, 1, 0, 0.5f).Pack(), x.Light);
        }
        Assert.True(sawFringe);
        // the bone stands at x 50 turned 90 degrees: the 40 x 20 rectangle lies 20 wide, 40 tall around (50, 0)
        Assert.Equal(50 - 10, minX, 0.01f); Assert.Equal(50 + 10, maxX, 0.01f);
        Assert.Equal(-20, minY, 0.01f); Assert.Equal(20, maxY, 0.01f);

        var clipped = new SkeletonInstance(WithShape(Filled(ShapeKind.Rectangle, 40, 20), clip: true));
        clipped.UpdateWorldTransform();
        var cl = new DrawList { PixelsPerUnit = 1 };
        cl.Add(clipped);
        Assert.True(cl.ClippedTriangles > 0);
        foreach (var x in cl.Vertices) Assert.True(x.Y <= 1e-3f, "clipped to the lower half");
        Assert.Contains(cl.Vertices.ToArray(), x => x.Light == new Rgba(1, 0, 0).Pack());   // the colour survived the clip
    }

    [Fact]
    public void Shapes_save_and_load_in_both_file_kinds()
    {
        var s = new ShapeAttachment("s") { Kind = ShapeKind.Star, Width = 80, Height = 60, Sides = 6, InnerRadius = 0.4f, X = 3, Rotation = 10, Opacity = 0.8f };
        var lin = new Paint { Kind = PaintKind.Linear, X0 = -1, Y0 = 2, X1 = 3, Y1 = 4 };
        lin.Stops.Add(new GradientStop(0, new Rgba(1, 0, 0))); lin.Stops.Add(new GradientStop(0.5f, new Rgba(0, 1, 0, 0.5f)));
        s.Fills.Add(new ShapeFill { Rule = FillRule.EvenOdd, Feather = 2, Paint = lin });
        s.Strokes.Add(new ShapeStroke { Width = 3, Cap = StrokeCap.Round, Join = StrokeJoin.Bevel, Align = StrokeAlign.Outside, TrimEnd = 0.7f, Dashes = new float[] { 4, 2 }, Paint = Paint.Solid(new Rgba(0, 0, 1)) });
        var path = new ShapeAttachment("p") { Kind = ShapeKind.Path };
        path.Contours.Add(new ShapeContour { Closed = false, Knots = new float[] { 0, 0, 0, 0, 10, 5, 20, 5, 30, 0, 30, 0 } });
        path.Strokes.Add(new ShapeStroke { Width = 2 });
        var d = WithShape(s);
        d.DefaultSkin!.Set(0, "p", path);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var b = Assert.IsType<ShapeAttachment>(back.DefaultSkin!.Get(0, "s"));
            Assert.Equal((ShapeKind.Star, 80f, 60f, 6, 0.4f, 3f, 10f, 0.8f), (b.Kind, b.Width, b.Height, b.Sides, b.InnerRadius, b.X, b.Rotation, b.Opacity));
            var f = b.Fills.Single();
            Assert.Equal((FillRule.EvenOdd, 2f, PaintKind.Linear, 2, 0.5f), (f.Rule, f.Feather, f.Paint.Kind, f.Paint.Stops.Count, f.Paint.Stops[1].Position));
            Assert.Equal(new Rgba(0, 1, 0, 0.5f).Pack(), f.Paint.Stops[1].Color.Pack());
            var t = b.Strokes.Single();
            Assert.Equal((3f, StrokeCap.Round, StrokeJoin.Bevel, StrokeAlign.Outside, 0.7f), (t.Width, t.Cap, t.Join, t.Align, t.TrimEnd));
            Assert.Equal(new float[] { 4, 2 }, t.Dashes);
            var p = Assert.IsType<ShapeAttachment>(back.DefaultSkin!.Get(0, "p"));
            Assert.False(p.Contours[0].Closed);
            Assert.Equal(path.Contours[0].Knots, p.Contours[0].Knots);
        }
    }

    [Fact]
    public void A_cached_shape_allocates_nothing_per_frame()
    {
        var s = Filled(ShapeKind.Ellipse, 80, 40);
        s.Strokes.Add(new ShapeStroke { Width = 3, Join = StrokeJoin.Round, Paint = Paint.Solid(Rgba.Black) });
        var inst = new SkeletonInstance(WithShape(s));
        var list = new DrawList { PixelsPerUnit = 2 };
        for (int i = 0; i < 20; i++) { inst.Bones[1].Pose.Rotation = i; inst.UpdateWorldTransform(); list.Clear(); list.Add(inst); }
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) { inst.Bones[1].Pose.Rotation = i; inst.UpdateWorldTransform(); list.Clear(); list.Add(inst); }
        Assert.Equal(0, (GC.GetAllocatedBytesForCurrentThread() - a0) / 300);
    }
}

public class VectorPaintPlacementTests
{
    [Fact]
    public void A_gradient_moves_and_turns_with_its_shape()
    {
        var s = new ShapeAttachment("sun") { Kind = ShapeKind.Ellipse, Width = 100, Height = 100, X = 300, Y = 200, Rotation = 90 };
        var p = new Paint { Kind = PaintKind.Linear, X0 = -50, X1 = 50 };       // left to right in the shape's own space
        p.Stops.Add(new GradientStop(0, Rgba.Black)); p.Stops.Add(new GradientStop(1, Rgba.White));
        s.Fills.Add(new ShapeFill { Paint = p });
        var m = VectorMesh.Build(s, 1);
        // turned 90 degrees: the gradient now runs bottom to top, centred on (300, 200)
        for (int i = 0; i < m.VertexCount; i++)
        {
            float y = m.Positions[i * 2 + 1];
            Assert.Equal(GradientRamps.U((y - 150) / 100), m.Uvs[i * 2], 1e-3f);
        }
    }
}

public class VectorCostTests
{
    [Fact]
    public void A_shape_wholly_inside_a_clip_is_not_cut_and_only_crossing_triangles_are()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "clip", d.Bones[0]) { AttachmentName = "clip" });
        d.Slots.Add(new SlotData(1, "inner", d.Bones[0]) { AttachmentName = "inner" });
        d.Slots.Add(new SlotData(2, "edge", d.Bones[0]) { AttachmentName = "edge" });
        var skin = new SkinData("default");
        // a convex clip: a 16-sided polygon of radius 200
        var poly = new float[32];
        for (int i = 0; i < 16; i++) { poly[i * 2] = 200 * MathF.Cos(i * MathF.Tau / 16); poly[i * 2 + 1] = 200 * MathF.Sin(i * MathF.Tau / 16); }
        skin.Set(0, "clip", new ClipAttachment("clip") { VertexCount = 16, Vertices = poly });
        var inner = new ShapeAttachment("inner") { Kind = ShapeKind.Ellipse, Width = 100, Height = 100 };
        inner.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        skin.Set(1, "inner", inner);
        var edge = new ShapeAttachment("edge") { Kind = ShapeKind.Rectangle, Width = 600, Height = 20 };
        edge.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        skin.Set(2, "edge", edge);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 1 };
        list.Add(s);
        int edgeTris = VectorMesh.Build(edge, 1).Indices.Count / 3;
        // the bar crosses the clip: it is cut, into a few more triangles than it had, not into fragments per clip piece
        Assert.InRange(list.ClippedTriangles, 1, 2 * edgeTris);
        foreach (var v in list.Vertices) Assert.True(MathF.Abs(v.X) <= 200.5f, "nothing outside the clip");
        // the circle alone (wholly inside) is not cut at all
        s.Slots[2].Attachment = null;
        list.Clear(); list.Add(s);
        Assert.Equal(0, list.ClippedTriangles);
        Assert.Equal(VectorMesh.Build(inner, 1).Indices.Count, list.IndexCount);
    }

    [Fact]
    public void A_see_through_ring_stroke_covers_its_ring_once()
    {
        var ring = new ShapeAttachment("ring") { Kind = ShapeKind.Ellipse, Width = 200, Height = 200 };
        ring.Strokes.Add(new ShapeStroke { Width = 10, Paint = Paint.Solid(new Rgba(1, 1, 1, 0.2f)) });
        var m = VectorMesh.Build(ring, 4);
        float area = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int p = m.Indices[i], q = m.Indices[i + 1], r = m.Indices[i + 2];
            if (m.Colors[p].A < 0.19f || m.Colors[q].A < 0.19f || m.Colors[r].A < 0.19f) continue;   // the smooth edge left out
            float x0 = m.Positions[p * 2], y0 = m.Positions[p * 2 + 1], x1 = m.Positions[q * 2], y1 = m.Positions[q * 2 + 1], x2 = m.Positions[r * 2], y2 = m.Positions[r * 2 + 1];
            area += MathF.Abs((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)) / 2;
        }
        Assert.Equal(MathF.PI * (105 * 105 - 95 * 95), area, 1f);   // no strip drawn over another (a curve shares its side points)
    }
}

public class NestedClipAllocationTests
{
    [Fact]
    public void A_nested_part_drawn_inside_a_clip_allocates_nothing_per_frame()
    {
        var pet = new SkeletonData { Name = "pet" };
        pet.Bones.Add(new BoneData(0, "root", null));
        pet.Slots.Add(new SlotData(0, "dot", pet.Bones[0]) { AttachmentName = "dot" });
        var ps = new SkinData("default");
        var dot = new ShapeAttachment("dot") { Kind = ShapeKind.Ellipse, Width = 20, Height = 20 };
        dot.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        ps.Set(0, "dot", dot);
        pet.Skins.Add(ps); pet.DefaultSkin = ps;

        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "clip", d.Bones[0]) { AttachmentName = "clip" });
        d.Slots.Add(new SlotData(1, "carry", d.Bones[0]) { AttachmentName = "pet" });
        d.Slots.Add(new SlotData(2, "after", d.Bones[0]) { AttachmentName = "after" });
        var skin = new SkinData("default");
        skin.Set(0, "clip", new ClipAttachment("clip") { VertexCount = 4, Vertices = new float[] { -15, -15, 15, -15, 15, 15, -15, 15 } });
        skin.Set(1, "pet", new NestedSkeletonAttachment("pet") { Skeleton = "pet" });
        var after = new ShapeAttachment("after") { Kind = ShapeKind.Rectangle, Width = 100, Height = 4 };
        after.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        skin.Set(2, "after", after);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        d.Nested["pet"] = pet;
        var s = new SkeletonInstance(d);
        var list = new DrawList { PixelsPerUnit = 2 };
        for (int i = 0; i < 20; i++) { s.Update(1 / 60f); list.Clear(); list.Add(s); }
        Assert.True(list.ClippedTriangles > 0, "the shape after the part is still clipped (the clip came back)");
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) { s.Update(1 / 60f); list.Clear(); list.Add(s); }
        Assert.Equal(0, (GC.GetAllocatedBytesForCurrentThread() - a0) / 300);
    }
}

public class VectorManySizesTests
{
    [Fact]
    public void One_prop_drawn_at_several_sizes_in_a_frame_is_built_once_per_size()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "s", d.Bones[0]) { AttachmentName = "s" });
        var skin = new SkinData("default");
        var star = new ShapeAttachment("s") { Kind = ShapeKind.Star, Width = 50, Height = 50, Sides = 5 };
        star.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        star.Strokes.Add(new ShapeStroke { Width = 2, Join = StrokeJoin.Round, Paint = Paint.Solid(Rgba.Black) });
        skin.Set(0, "s", star);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        // twelve sizes from 0.2x to 2x in every frame (a crowd, or a zoom): the cache must not thrash
        var props = new SkeletonInstance[12];
        for (int i = 0; i < props.Length; i++) { float sc = 0.2f * MathF.Pow(10, i / 11f); props[i] = new SkeletonInstance(d) { ScaleX = sc, ScaleY = sc, X = i * 100 }; }
        var list = new DrawList { PixelsPerUnit = 1 };
        void Frame() { list.Clear(); foreach (var p in props) { p.UpdateWorldTransform(); list.Add(p); } }
        for (int i = 0; i < 5; i++) Frame();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Frame();
        Assert.Equal(0, (GC.GetAllocatedBytesForCurrentThread() - a0) / 200);
    }
}

public class ShapeReplayTests
{
    [Fact]
    public void An_unchanged_shape_is_replayed_exactly_and_a_moved_one_is_drawn_again()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "arm", d.Bones[0]) { X = 30 });
        d.Slots.Add(new SlotData(0, "img", d.Bones[0]) { AttachmentName = "s" });
        d.Slots.Add(new SlotData(1, "s", d.Bones[1]) { AttachmentName = "s" });
        var skin = new SkinData("default");
        var star = new ShapeAttachment("s") { Kind = ShapeKind.Star, Width = 40, Height = 40 };
        star.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(1, 0.5f, 0)) });
        skin.Set(0, "s", star); skin.Set(1, "s", star);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var s = new SkeletonInstance(d);
        var list = new DrawList { PixelsPerUnit = 1 };
        s.UpdateWorldTransform(); list.Add(s);
        var v1 = list.Vertices.ToArray(); var i1 = list.Indices.ToArray();
        list.Clear(); list.Add(s);                                   // replayed
        Assert.Equal(v1, list.Vertices.ToArray());
        Assert.Equal(i1, list.Indices.ToArray());
        s.Bones[1].Pose.X = 60; s.UpdateWorldTransform();
        list.Clear(); list.Add(s);                                   // the arm moved: drawn again, 30 further right
        var v2 = list.Vertices.ToArray();
        int half = v1.Length / 2;
        Assert.Equal(v1[half].X + 30, v2[half].X, 1e-3f);
        Assert.Equal(v1[0].X, v2[0].X, 1e-3f);                      // the root's shape did not move
        s.Slots[1].Color = new Rgba(1, 1, 1, 0.5f);
        list.Clear(); list.Add(s);                                   // tinted: drawn again with the new colour
        Assert.NotEqual(v2[half].Light, list.Vertices[half].Light);
    }
}

public class CullingTests
{
    static SkeletonData Two()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "far", d.Bones[0]) { X = 500 });
        d.Slots.Add(new SlotData(0, "near", d.Bones[0]) { AttachmentName = "s" });
        d.Slots.Add(new SlotData(1, "far", d.Bones[1]) { AttachmentName = "s" });
        var skin = new SkinData("default");
        var s = new ShapeAttachment("s") { Kind = ShapeKind.Ellipse, Width = 40, Height = 40 };
        s.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        skin.Set(0, "s", s); skin.Set(1, "s", s);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    [Fact]
    public void Attachments_outside_the_view_are_skipped_and_the_bounds_still_known()
    {
        var inst = new SkeletonInstance(Two());
        inst.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 1 };
        list.SetView(-100, -100, 100, 100);                       // the near circle in view, the far one (x 500) not
        list.Add(inst);
        Assert.Equal(1, list.Culled);
        int one = list.VertexCount;
        Assert.True(one > 0);
        foreach (var v in list.Vertices) Assert.True(v.X < 100);
        Assert.Equal(-20, inst.DrawnBounds.X, 1.5f); Assert.Equal(520, inst.DrawnBounds.Z, 1.5f);   // both counted (the smooth edge reaches a pixel out)

        inst.X = 5000; inst.UpdateWorldTransform();               // wholly off screen
        list.Clear(); list.Add(inst);
        Assert.Equal(0, list.VertexCount);
        Assert.Equal(2, list.Culled);
        Assert.True(inst.DrawnBounds.X > 4000, "the game can see it is off screen and skip animating it");
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) { list.Clear(); list.Add(inst); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - a0);

        list.ClearView(); list.Clear(); list.Add(inst);           // no view: everything drawn
        Assert.Equal(2 * one, list.VertexCount);
    }
}
