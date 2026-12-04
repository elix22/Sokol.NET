using System;
using System.Text;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class ShapeTests
{
    static SkeletonData Rig()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        d.Bones.Add(root);
        d.Slots.Add(new SlotData(0, "window", root) { AttachmentName = "window" });
        d.Slots.Add(new SlotData(1, "picture", root) { AttachmentName = "picture" });
        d.Slots.Add(new SlotData(2, "after", root) { AttachmentName = "after" });
        d.Slots.Add(new SlotData(3, "hit", root) { AttachmentName = "hit" });
        d.Slots.Add(new SlotData(4, "muzzle", root) { AttachmentName = "muzzle" });
        var skin = new SkinData("default");
        // A triangle window: (0,0) (10,0) (0,10). Clips only the "picture" slot.
        skin.Set(0, "window", new ClipAttachment("window") { VertexCount = 3, Vertices = new float[] { 0, 0, 10, 0, 0, 10 }, EndSlot = d.Slots[1] });
        var pic = new RegionAttachment("picture") { Width = 20, Height = 20 }; pic.UpdateGeometry(); skin.Set(1, "picture", pic);
        var after = new RegionAttachment("after") { Width = 4, Height = 4, X = 30 }; after.UpdateGeometry(); skin.Set(2, "after", after);
        skin.Set(3, "hit", new HitShapeAttachment("hit") { VertexCount = 4, Vertices = new float[] { -5, -5, 5, -5, 5, 5, -5, 5 } });
        skin.Set(4, "muzzle", new PointAttachment("muzzle") { X = 3, Rotation = 10 });
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    [Fact]
    public void Clip_polygon_cuts_the_slots_up_to_its_end_and_no_further()
    {
        var s = new SkeletonInstance(Rig());
        s.UpdateWorldTransform();
        var list = new DrawList();
        list.Add(s);
        // picture clipped to the triangle's part inside the image (0..10 x 0..10 triangle), "after" untouched quad.
        float minX = float.MaxValue, maxX = float.MinValue;
        var v = list.Vertices;
        for (int i = 0; i < v.Length - 4; i++) { minX = MathF.Min(minX, v[i].X); maxX = MathF.Max(maxX, v[i].X); }
        Assert.Equal(0, minX, 1e-3f);
        Assert.Equal(10, maxX, 1e-3f);
        Assert.Equal(28, v[^4].X, 1e-3f);   // the last quad ("after") starts at x 28: not clipped
        // area of the clipped picture = the triangle's area (50)
        float area = 0;
        var ix = list.Indices; var run = list.Runs[0];
        for (int t = 0; t < run.IndexCount; t += 3)
        {
            var a = v[run.VertexStart + ix[t]]; var b = v[run.VertexStart + ix[t + 1]]; var c = v[run.VertexStart + ix[t + 2]];
            area += MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
        }
        Assert.Equal(50 + 16, area, 0.01f);
    }

    [Fact]
    public void Concave_clip_polygon_is_split_and_still_clips_exactly()
    {
        // An L shape of area 3 (unit squares).
        var poly = new float[] { 0, 0, 2, 0, 2, 1, 1, 1, 1, 2, 0, 2 };
        var c = new TriangleClipper();
        c.Begin(poly, 6);
        var pos = new float[] { -1, -1, 3, -1, 3, 3, -1, 3 };
        var uv = new float[8];
        c.Clip(pos, uv, new ushort[] { 0, 1, 2, 2, 3, 0 });
        float area = 0;
        var p = c.Positions; var ix = c.Indices;
        for (int t = 0; t < ix.Length; t += 3)
        {
            float ax = p[ix[t] * 2], ay = p[ix[t] * 2 + 1], bx = p[ix[t + 1] * 2], by = p[ix[t + 1] * 2 + 1], cx = p[ix[t + 2] * 2], cy = p[ix[t + 2] * 2 + 1];
            area += MathF.Abs((bx - ax) * (cy - ay) - (by - ay) * (cx - ax)) / 2;
        }
        Assert.Equal(3, area, 1e-3f);
    }

    [Fact]
    public void Hit_shapes_answer_point_and_line_tests_and_follow_the_bone()
    {
        var s = new SkeletonInstance(Rig()) { X = 100 };
        s.UpdateWorldTransform();
        var hits = new SkeletonHits();
        hits.Update(s);
        Assert.Equal("hit", hits.HitTest(102, 3)!.Value.shape.Name);
        Assert.Null(hits.HitTest(110, 0));
        Assert.NotNull(hits.SegmentTest(90, 0, 110, 0));
        Assert.Null(hits.SegmentTest(90, 20, 110, 20));
    }

    [Fact]
    public void Point_attachment_gives_a_world_position_and_angle()
    {
        var s = new SkeletonInstance(Rig());
        s.Bones[0].Pose.Rotation = 90;
        s.UpdateWorldTransform();
        var pt = (PointAttachment)s.Slots[4].Attachment!;
        var w = pt.WorldPosition(s.Bones[0]);
        Assert.Equal(0, w.X, 1e-4f); Assert.Equal(3, w.Y, 1e-4f);
        Assert.Equal(100, pt.WorldRotation(s.Bones[0]), 1e-3f);
    }

    [Fact]
    public void Shapes_round_trip_through_both_files()
    {
        var json = RigJson.Write(Rig());
        Assert.Equal(Encoding.UTF8.GetString(json), Encoding.UTF8.GetString(RigJson.Write(RigJson.Read(json))));
        Assert.Equal(Encoding.UTF8.GetString(json), Encoding.UTF8.GetString(RigJson.Write(RigBinary.Read(RigBinary.Write(RigJson.Read(json))))));
    }
}
