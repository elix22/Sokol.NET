using System;
using System.Numerics;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class ConstraintTests
{
    // root -> upper (len 10) -> lower (x 10, len 10); root -> target
    static SkeletonData Leg(out IkConstraintData ik)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var upper = new BoneData(1, "upper", root) { Length = 10 };
        var lower = new BoneData(2, "lower", upper) { X = 10, Length = 10 };
        var target = new BoneData(3, "target", root) { X = 14, Y = 6 };
        d.Bones.Add(root); d.Bones.Add(upper); d.Bones.Add(lower); d.Bones.Add(target);
        ik = new IkConstraintData("leg") { Target = target };
        ik.Bones.Add(upper); ik.Bones.Add(lower);
        d.Constraints.Add(ik);
        return d;
    }

    static Vector2 Tip(Bone b) => b.LocalToWorld(new Vector2(b.Data.Length, 0));

    [Fact]
    public void Two_bone_ik_reaches_the_target_and_bends_either_way()
    {
        var d = Leg(out var ik);
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var tip = Tip(s.Bones[2]);
        Assert.Equal(14, tip.X, 1e-2f); Assert.Equal(6, tip.Y, 1e-2f);
        float elbowY1 = s.Bones[2].WorldY;

        ik.BendPositive = false;
        s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        tip = Tip(s.Bones[2]);
        Assert.Equal(14, tip.X, 1e-2f); Assert.Equal(6, tip.Y, 1e-2f);
        Assert.True(MathF.Sign(s.Bones[2].WorldY - 3) != MathF.Sign(elbowY1 - 3) || MathF.Abs(s.Bones[2].WorldY - elbowY1) > 1f,
            "the elbow must be on the other side");
    }

    [Fact]
    public void Ik_keeps_the_animated_pose_separate_from_the_final_pose()
    {
        var s = new SkeletonInstance(Leg(out _));
        s.UpdateWorldTransform();
        Assert.Equal(0, s.Bones[1].Pose.Rotation);           // what animation and game code see
        Assert.NotEqual(0, s.Bones[1].Applied.Rotation);     // what is drawn
    }

    [Fact]
    public void Mix_blends_between_the_pose_and_the_solution()
    {
        var d = Leg(out var ik);
        ik.Mix = 0f;
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(20, Tip(s.Bones[2]).X, 1e-3f);           // untouched
    }

    [Fact]
    public void Out_of_reach_points_straight_at_the_target_and_stretch_reaches_it()
    {
        var d = Leg(out var ik);
        d.Bones[3].X = 30; d.Bones[3].Y = 0;
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(20, Tip(s.Bones[2]).X, 1e-2f);
        ik.Stretch = true;
        s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(30, Tip(s.Bones[2]).X, 0.05f);
    }

    [Fact]
    public void One_bone_ik_aims_and_chain_ik_reaches()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        d.Bones.Add(root);
        BoneData prev = root;
        for (int i = 1; i <= 4; i++) { var b = new BoneData(i, "seg" + i, prev) { X = i == 1 ? 0 : 5, Length = 5 }; d.Bones.Add(b); prev = b; }
        var target = new BoneData(5, "target", root) { X = 8, Y = 12 };
        d.Bones.Add(target);
        var aim = new IkConstraintData("aim") { Target = target }; aim.Bones.Add(d.Bones[1]);
        var s = new SkeletonInstance(new SkeletonData());   // placeholder to keep the compiler quiet about unused vars
        d.Constraints.Add(aim);
        s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(MathF.Atan2(12, 8) * 180 / MathF.PI, s.Bones[1].WorldRotationX, 0.05f);

        d.Constraints.Clear();
        var chain = new IkConstraintData("tail") { Target = target };
        for (int i = 1; i <= 4; i++) chain.Bones.Add(d.Bones[i]);
        d.Constraints.Add(chain);
        s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var tip = Tip(s.Bones[4]);
        Assert.True(Vector2.Distance(tip, new Vector2(8, 12)) < 0.1f, $"tip {tip}");
    }

    [Fact]
    public void Transform_constraint_copies_world_rotation_with_offset_and_mix()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var src = new BoneData(1, "src", root) { Rotation = 40 };
        var dst = new BoneData(2, "dst", root) { X = 5 };
        d.Bones.Add(root); d.Bones.Add(src); d.Bones.Add(dst);
        var tc = new TransformConstraintData("copy") { Source = src };
        tc.Bones.Add(dst);
        tc.Maps.Add(new PropertyMap { From = TransformProperty.Rotate, To = TransformProperty.Rotate, Scale = 1, Offset = 10 });
        tc.MixRotate = 0.5f;
        d.Constraints.Add(tc);
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(25, s.Bones[2].WorldRotationX, 1e-3f);   // halfway to 40 + 10
    }
}

public class ConstraintFileTests
{
    [Fact]
    public void Constraints_round_trip_through_both_files_and_still_solve()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var upper = new BoneData(1, "upper", root) { Length = 10 };
        var lower = new BoneData(2, "lower", upper) { X = 10, Length = 10 };
        var target = new BoneData(3, "target", root) { X = 14, Y = 6 };
        var copy = new BoneData(4, "copy", root) { X = 30 };
        foreach (var b in new[] { root, upper, lower, target, copy }) d.Bones.Add(b);
        var ik = new IkConstraintData("leg") { Target = target, BendPositive = false, Softness = 2, Order = 1 };
        ik.Bones.Add(upper); ik.Bones.Add(lower);
        var tc = new TransformConstraintData("follow") { Source = upper, LocalTarget = true, MixX = 0.5f, Order = 2 };
        tc.Bones.Add(copy);
        tc.Maps.Add(new PropertyMap { From = TransformProperty.Rotate, To = TransformProperty.Rotate, Scale = 1, Offset = 5, Clamp = true, Min = -30, Max = 30 });
        d.Constraints.Add(ik); d.Constraints.Add(tc);

        var json = RigJson.Write(d);
        var a = RigJson.Read(json);
        Assert.Equal(System.Text.Encoding.UTF8.GetString(json), System.Text.Encoding.UTF8.GetString(RigJson.Write(a)));
        var b2 = RigBinary.Read(RigBinary.Write(a));
        Assert.Equal(System.Text.Encoding.UTF8.GetString(json), System.Text.Encoding.UTF8.GetString(RigJson.Write(b2)));

        var s1 = new SkeletonInstance(d); s1.UpdateWorldTransform();
        var s2 = new SkeletonInstance(b2); s2.UpdateWorldTransform();
        for (int i = 0; i < s1.Bones.Length; i++)
        {
            Assert.Equal(s1.Bones[i].WorldX, s2.Bones[i].WorldX, 1e-4f);
            Assert.Equal(s1.Bones[i].WorldRotationX, s2.Bones[i].WorldRotationX, 1e-3f);
        }
    }
}

public class PathTests
{
    // A path slot on root; three 10-long bones that follow it.
    static SkeletonData Rig(float[] verts, bool closed, out PathConstraintData pc)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        d.Bones.Add(root);
        for (int i = 1; i <= 3; i++) d.Bones.Add(new BoneData(i, "b" + i, d.Bones[i - 1]) { X = i == 1 ? 0 : 10, Length = 10 });
        d.Slots.Add(new SlotData(0, "track", root) { AttachmentName = "track" });
        var skin = new SkinData("default");
        skin.Set(0, "track", new PathAttachment("track") { Closed = closed, VertexCount = verts.Length / 2, Vertices = verts });
        d.Skins.Add(skin); d.DefaultSkin = skin;
        pc = new PathConstraintData("follow") { Target = d.Slots[0], RotateMode = PathRotateMode.Chain };
        for (int i = 1; i <= 3; i++) pc.Bones.Add(d.Bones[i]);
        d.Constraints.Add(pc);
        return d;
    }

    [Fact]
    public void Bones_follow_a_straight_path_from_its_start()
    {
        // One segment from (0, 5) to (100, 5): knots with handles on the line.
        var v = new float[] { -10, 5, 0, 5, 33, 5, 66, 5, 100, 5, 110, 5 };
        var s = new SkeletonInstance(Rig(v, false, out var pc));
        pc.Position = 0.2f;
        s = new SkeletonInstance(s.Data);
        s.UpdateWorldTransform();
        Assert.Equal(20, s.Bones[1].WorldX, 0.2f);
        Assert.Equal(5, s.Bones[1].WorldY, 0.01f);
        Assert.Equal(30, s.Bones[2].WorldX, 0.2f);
        Assert.Equal(0, s.Bones[3].WorldRotationX, 0.1f);
    }

    [Fact]
    public void Bones_on_a_closed_circle_stay_on_it_and_files_keep_the_path()
    {
        // A circle of radius 50 from four knots (handle length 0.5523 r).
        float r = 50, k = 0.5523f * r;
        var v = new float[]
        {
            r, -k, r, 0, r, k,
            k, r, 0, r, -k, r,
            -r, k, -r, 0, -r, -k,
            -k, -r, 0, -r, k, -r,
        };
        var d = Rig(v, true, out var pc);
        pc.Position = 0.1f;
        var json = RigJson.Write(d);
        var back = RigBinary.Read(RigBinary.Write(RigJson.Read(json)));
        Assert.Equal(System.Text.Encoding.UTF8.GetString(json), System.Text.Encoding.UTF8.GetString(RigJson.Write(back)));
        var s = new SkeletonInstance(back);
        s.UpdateWorldTransform();
        for (int i = 1; i <= 3; i++)
        {
            float dist = MathF.Sqrt(s.Bones[i].WorldX * s.Bones[i].WorldX + s.Bones[i].WorldY * s.Bones[i].WorldY);
            Assert.Equal(50, dist, 0.6f);
        }
    }
}
