using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class PhysicsTests
{
    // root -> head (moved by the test) -> hair (hangs down, 50 long, physics on its rotation)
    static SkeletonData Hair(out PhysicsConstraintData ph)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var head = new BoneData(1, "head", root);
        var hair = new BoneData(2, "hair", head) { Rotation = -90, Length = 50 };
        d.Bones.Add(root); d.Bones.Add(head); d.Bones.Add(hair);
        ph = new PhysicsConstraintData("hair") { Bone = hair, Affects = PhysicsAffects.Rotate, Strength = 80, Damping = 0.3f };
        d.Constraints.Add(ph);
        return d;
    }

    static float HeadX(float t) { float u = Math.Clamp(t / 0.5f, 0, 1); return 100 * u * u * (3 - 2 * u); }

    /// <summary>Runs <paramref name="fps"/> frames per second and records the hair's world angle at the given times.</summary>
    static float[] Run(SkeletonData d, int fps, params float[] at)
    {
        var s = new SkeletonInstance(d);
        var result = new float[at.Length];
        int frames = (int)MathF.Round(at[^1] * fps);
        for (int f = 1; f <= frames; f++)
        {
            float t = f / (float)fps;
            s.Animate(1f / fps);
            s.Bones[1].Pose.X = HeadX(t);
            s.UpdateWorldTransform();
            for (int i = 0; i < at.Length; i++)
                if (MathF.Abs(at[i] - t) < 0.5f / fps) result[i] = s.Bones[2].WorldRotationX;
        }
        return result;
    }

    [Fact]
    public void The_bone_swings_behind_a_move_and_settles_back()
    {
        var a = Run(Hair(out _), 60, 0.3f, 0.6f, 6f);
        Assert.True(MathF.Abs(a[0] - -90) > 5, $"moving right, the hair must trail (angle {a[0]})");
        Assert.True(a[0] < -90, "moving right, the hanging hair tip lags to the left (turns clockwise)");
        Assert.Equal(-90, a[2], 0.05f);
    }

    [Fact]
    public void The_motion_is_the_same_at_30_and_120_frames_per_second()
    {
        var times = new[] { 0.2f, 0.4f, 0.5f, 0.7f, 1.0f, 1.5f };
        var slow = Run(Hair(out _), 30, times);
        var fast = Run(Hair(out _), 120, times);
        for (int i = 0; i < times.Length; i++)
            Assert.True(MathF.Abs(slow[i] - fast[i]) < 1.0f, $"t={times[i]}: 30 fps {slow[i]} vs 120 fps {fast[i]}");
    }

    [Fact]
    public void Gravity_pulls_a_level_bone_down_and_holds_it()
    {
        var d = Hair(out var ph);
        d.Bones[2].Rotation = 0;           // sticks out level
        ph.Gravity = 10; ph.Strength = 40; ph.Damping = 1;   // 10 reference sizes per second squared: about earth gravity at 1 m = 100 units
        var s = new SkeletonInstance(d);
        for (int f = 0; f < 240; f++) { s.Animate(1 / 60f); s.UpdateWorldTransform(); }
        float droop = s.Bones[2].WorldRotationX;
        Assert.True(droop < -5, $"gravity must bend it down (angle {droop})");
        // Steady: the spring holds against gravity.
        s.Animate(1 / 60f); s.UpdateWorldTransform();
        Assert.Equal(droop, s.Bones[2].WorldRotationX, 0.05f);
        // Gravity flipped by the game: it now bends up.
        s.GravityY = 1;
        for (int f = 0; f < 240; f++) { s.Animate(1 / 60f); s.UpdateWorldTransform(); }
        Assert.True(s.Bones[2].WorldRotationX > 5);
    }

    [Fact]
    public void Hold_keeps_the_lag_and_reset_drops_it()
    {
        var s = new SkeletonInstance(Hair(out _));
        for (int f = 1; f <= 18; f++) { s.Animate(1 / 60f); s.Bones[1].Pose.X = HeadX(f / 60f); s.UpdateWorldTransform(); }
        float swung = s.Bones[2].WorldRotationX;
        Assert.True(MathF.Abs(swung + 90) > 2);

        s.PhysicsMode = PhysicsMode.Hold;
        for (int f = 0; f < 30; f++) { s.Animate(1 / 60f); s.UpdateWorldTransform(); }
        Assert.Equal(swung, s.Bones[2].WorldRotationX, 1e-3f);

        s.PhysicsMode = PhysicsMode.Reset;
        s.Animate(1 / 60f); s.UpdateWorldTransform();
        Assert.Equal(-90, s.Bones[2].WorldRotationX, 1e-3f);
        Assert.Equal(PhysicsMode.Run, s.PhysicsMode);

        s.PhysicsMode = PhysicsMode.Skip;
        for (int f = 0; f < 5; f++) { s.Animate(1 / 60f); s.Bones[1].Pose.X += 30; s.UpdateWorldTransform(); }
        Assert.Equal(-90, s.Bones[2].WorldRotationX, 1e-3f);
    }

    [Fact]
    public void A_move_reported_by_the_game_swings_the_hair_and_scale_does_not_change_the_motion()
    {
        float Swing(float scale)
        {
            var s = new SkeletonInstance(Hair(out _)) { ScaleX = scale, ScaleY = scale };
            s.UpdateWorldTransform();
            float max = 0;
            for (int f = 0; f < 30; f++)
            {
                s.X += 4 * scale;                   // the game walks the character right
                s.PhysicsMove(4 * scale, 0);
                s.Animate(1 / 60f); s.UpdateWorldTransform();
                max = MathF.Max(max, MathF.Abs(s.Bones[2].WorldRotationX + 90));
            }
            return max;
        }
        float one = Swing(1), three = Swing(3);
        Assert.True(one > 5, $"a walk must swing the hair ({one})");
        Assert.Equal(one, three, 0.05f);

        // Not reported (a teleport): no swing.
        var t = new SkeletonInstance(Hair(out _));
        t.UpdateWorldTransform();
        t.X += 500; t.Animate(1 / 60f); t.UpdateWorldTransform();
        Assert.Equal(-90, t.Bones[2].WorldRotationX, 1e-3f);
    }

    [Fact]
    public void Translation_physics_lags_the_bone_origin()
    {
        var d = Hair(out var ph);
        ph.Affects = PhysicsAffects.X | PhysicsAffects.Y;
        var s = new SkeletonInstance(d);
        for (int f = 1; f <= 15; f++) { s.Animate(1 / 60f); s.Bones[1].Pose.X = HeadX(f / 60f); s.UpdateWorldTransform(); }
        Assert.True(s.Bones[2].WorldX < s.Bones[1].WorldX - 2, "the hair's root trails the head");
        Assert.Equal(-90, s.Bones[2].WorldRotationX, 1e-3f);
    }

    [Fact]
    public void Physics_saves_and_loads_in_both_file_kinds()
    {
        var d = Hair(out var ph);
        ph.Affects = PhysicsAffects.Rotate | PhysicsAffects.ScaleX; ph.Wind = 0.5f; ph.Gravity = 1.5f; ph.Inertia = 0.7f;
        ph.Mass = 2; ph.Limit = 80; ph.Step = 1 / 120f; ph.Mix = 0.8f;
        d.ReferenceScale = 64;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var p = Assert.IsType<PhysicsConstraintData>(Assert.Single(back.Constraints));
            Assert.Equal("hair", p.Bone.Name);
            Assert.Equal(ph.Affects, p.Affects);
            Assert.Equal(0.5f, p.Wind); Assert.Equal(1.5f, p.Gravity); Assert.Equal(0.7f, p.Inertia); Assert.Equal(2, p.Mass);
            Assert.Equal(80, p.Limit); Assert.Equal(1 / 120f, p.Step, 1e-6f); Assert.Equal(0.8f, p.Mix); Assert.Equal(80, p.Strength);
            Assert.Equal(0.3f, p.Damping);
            Assert.Equal(64, back.ReferenceScale);
        }
    }
}

public class ConstraintKeyTests
{
    static SkeletonData Rig()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var head = new BoneData(1, "head", root);
        var hair = new BoneData(2, "hair", head) { Rotation = -90, Length = 50 };
        var arm = new BoneData(3, "arm", root) { Length = 10 };
        var target = new BoneData(4, "target", root) { X = 0, Y = 10 };
        foreach (var b in new[] { root, head, hair, arm, target }) d.Bones.Add(b);
        d.Constraints.Add(new PhysicsConstraintData("hair") { Bone = hair, Strength = 80, Damping = 0.2f });
        var ik = new IkConstraintData("aim") { Target = target, Mix = 0.25f };
        ik.Bones.Add(arm);
        d.Constraints.Add(ik);

        var a = new AnimationData("aim-in");
        var mix = new ConstraintTimeline(2, 1, ConstraintValue.Mix);
        mix.SetKey(0, 0, new[] { 0f }); mix.SetKey(1, 1, new[] { 1f });
        a.Timelines.Add(mix);
        a.Seal();
        d.Animations.Add(a);

        var r = new AnimationData("settle");
        var reset = new PhysicsResetTimeline(1, 0);
        reset.SetKey(0, 0.3f);
        r.Timelines.Add(reset);
        var dummy = new BoneTimeline(1, 3, BoneProperty.Rotate);   // gives the animation a length
        dummy.SetKey(0, 1f, new[] { 0f });
        r.Timelines.Add(dummy);
        r.Seal();
        d.Animations.Add(r);
        return d;
    }

    [Fact]
    public void A_keyed_mix_drives_the_constraint_and_returns_to_setup_when_the_animation_stops()
    {
        var d = Rig();
        var s = new SkeletonInstance(d);
        var ik = (IkConstraint)s.FindConstraint("aim")!;
        s.Tracks.Play(0, d, "aim-in", false);
        s.Update(0.5f);
        Assert.Equal(0.5f, ik.Mix, 1e-4f);
        s.Update(0.5f);
        Assert.Equal(1f, ik.Mix, 1e-4f);
        Assert.Equal(90, s.Bones[3].WorldRotationX, 0.01f);   // fully aimed up at the target
        s.Tracks.Clear(0);
        s.Update(0.1f);
        Assert.Equal(0.25f, ik.Mix, 1e-4f);
    }

    [Fact]
    public void A_reset_key_settles_physics_when_the_animation_passes_it()
    {
        var d = Rig();
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        // Swing the hair by moving the head.
        for (int f = 1; f <= 10; f++) { s.Animate(1 / 60f); s.Bones[1].Pose.X = f * 8; s.UpdateWorldTransform(); }
        Assert.True(MathF.Abs(s.Bones[2].WorldRotationX + 90) > 3);
        s.Tracks.Play(0, d, "settle", false);
        for (int f = 0; f < 10; f++) s.Update(1 / 60f);       // up to 0.167 s: before the key, still swinging
        Assert.True(MathF.Abs(s.Bones[2].WorldRotationX + 90) > 0.5f);
        for (int f = 0; f < 10; f++) s.Update(1 / 60f);       // passes 0.3 s on the 18th frame
        float after = s.Bones[2].WorldRotationX;
        Assert.True(MathF.Abs(after + 90) < 0.5f, $"the key must settle the hair ({after})");
    }

    [Fact]
    public void Constraint_keys_save_and_load_in_both_file_kinds()
    {
        var d = Rig();
        d.Animations[0].Timelines.Add(MakeAllReset());
        d.Animations[0].Seal();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var mix = Assert.Single(back.Animations[0].Timelines.OfType<ConstraintTimeline>());
            Assert.Equal(1, mix.ConstraintIndex); Assert.Equal(ConstraintValue.Mix, mix.Value);
            Assert.Equal(new[] { 0f, 1f }, mix.Times); Assert.Equal(new[] { 0f, 1f }, mix.Values);
            var all = Assert.Single(back.Animations[0].Timelines.OfType<PhysicsResetTimeline>());
            Assert.Equal(-1, all.ConstraintIndex); Assert.Equal(new[] { 0.5f }, all.Times);
            var one = Assert.Single(back.Animations[1].Timelines.OfType<PhysicsResetTimeline>());
            Assert.Equal(0, one.ConstraintIndex); Assert.Equal(new[] { 0.3f }, one.Times);
        }
    }

    static PhysicsResetTimeline MakeAllReset() { var t = new PhysicsResetTimeline(1, -1); t.SetKey(0, 0.5f); return t; }

    [Fact]
    public void A_key_for_a_setting_the_constraint_lacks_is_refused()
    {
        var json = System.Text.Encoding.UTF8.GetString(RigJson.Write(Rig())).Replace("\"mix\": [", "\"spacing\": [");
        Assert.Throws<System.IO.InvalidDataException>(() => RigJson.Read(System.Text.Encoding.UTF8.GetBytes(json)));
    }
}
