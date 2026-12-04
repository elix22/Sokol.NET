using System;
using System.IO;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Part A rows closed at the end of M5: distance constraint, frame snapping, cost counts, scale at load, hooks.</summary>
public class PartATests
{
    static SkeletonData Pair(DistanceMode mode, float distance)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var anchor = new BoneData(1, "anchor", root);
        var ball = new BoneData(2, "ball", root) { X = 50 };
        d.Bones.Add(root); d.Bones.Add(anchor); d.Bones.Add(ball);
        d.Constraints.Add(new DistanceConstraintData("leash") { Bone = ball, Target = anchor, Mode = mode, Distance = distance });
        return d;
    }

    [Theory]
    [InlineData(DistanceMode.Closer, 30f, 30f)]    // 50 away, leash 30: pulled in
    [InlineData(DistanceMode.Closer, 80f, 50f)]    // within the leash: left alone
    [InlineData(DistanceMode.Further, 80f, 80f)]   // too close: pushed out
    [InlineData(DistanceMode.Further, 30f, 50f)]
    [InlineData(DistanceMode.Exact, 80f, 80f)]
    [InlineData(DistanceMode.Exact, 30f, 30f)]
    public void The_distance_constraint_keeps_the_bone_where_its_mode_says(DistanceMode mode, float distance, float expected)
    {
        var s = new SkeletonInstance(Pair(mode, distance));
        s.UpdateWorldTransform();
        Assert.Equal(expected, s.Bones[2].WorldX, 1e-3f);
        Assert.Equal(50, s.Bones[2].Pose.X, 1e-3f);    // the animated pose is untouched
    }

    [Fact]
    public void Distance_constraints_and_their_keys_save_and_load()
    {
        var d = Pair(DistanceMode.Further, 42);
        var a = new AnimationData("grow");
        var t = new ConstraintTimeline(2, 0, ConstraintValue.Distance);
        t.SetKey(0, 0, new[] { 42f }); t.SetKey(1, 1, new[] { 90f });
        a.Timelines.Add(t); a.Seal(); d.Animations.Add(a);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var c = Assert.IsType<DistanceConstraintData>(Assert.Single(back.Constraints));
            Assert.Equal(DistanceMode.Further, c.Mode); Assert.Equal(42, c.Distance); Assert.Equal("ball", c.Bone.Name); Assert.Equal("anchor", c.Target.Name);
            var s = new SkeletonInstance(back);
            s.Tracks.Play(0, back, "grow", false);
            s.Update(0.5f);
            Assert.Equal(66, s.Bones[2].WorldX, 1e-2f);
        }
    }

    static SkeletonData Turn()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "arm", d.Bones[0]) { Length = 10 });
        var a = new AnimationData("turn");
        var t = new BoneTimeline(2, 1, BoneProperty.Rotate);
        t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, 1, new[] { 90f });
        a.Timelines.Add(t); a.Seal(); d.Animations.Add(a);
        return d;
    }

    [Fact]
    public void An_entry_snapped_to_a_frame_rate_shows_whole_frames_only()
    {
        var d = Turn();
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "turn", false).FrameRate = 4;   // 0, 0.25, 0.5 ...
        s.Update(0.2f);
        Assert.Equal(0, s.Bones[1].Pose.Rotation, 1e-3f);
        s.Update(0.1f);                                       // 0.3 s shows the 0.25 s frame
        Assert.Equal(22.5f, s.Bones[1].Pose.Rotation, 1e-3f);
    }

    [Fact]
    public void Scale_at_load_multiplies_positions_lengths_and_position_keys()
    {
        var d = Pair(DistanceMode.Closer, 30);
        var a = new AnimationData("slide");
        var t = new BoneTimeline(2, 2, BoneProperty.Translate);
        t.SetKey(0, 0, new[] { 0f, 0f }); t.SetKey(1, 1, new[] { 10f, 4f });
        a.Timelines.Add(t); a.Seal(); d.Animations.Add(a);
        var big = RigBinary.Read(RigBinary.Write(d), null, new ReadOptions { Scale = 2 });
        Assert.Equal(100, big.Bones[2].X);
        Assert.Equal(60, ((DistanceConstraintData)big.Constraints[0]).Distance);
        var s = new SkeletonInstance(big);
        s.Tracks.Play(0, big, "slide", false);
        s.Update(1);
        Assert.Equal(new[] { 0f, 0f, 20f, 8f }, ((BoneTimeline)big.Animations[0].Timelines[0]).Values);
        // The leash (60 after scaling) pulls the bone, keyed to (120, 8), in to 60 from the anchor.
        Assert.Equal(60, MathF.Sqrt(s.Bones[2].WorldX * s.Bones[2].WorldX + s.Bones[2].WorldY * s.Bones[2].WorldY), 1e-3f);
    }

    [Fact]
    public void Hooks_find_images_elsewhere_and_change_or_drop_attachments()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "a", d.Bones[0]) { AttachmentName = "gem" });
        d.Slots.Add(new SlotData(1, "b", d.Bones[0]) { AttachmentName = "junk" });
        var skin = new SkinData("default");
        skin.Set(0, "gem", new RegionAttachment("gem") { Width = 10, Height = 10 });
        skin.Set(1, "junk", new RegionAttachment("junk") { Width = 10, Height = 10 });
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var page = new TexturePage { ImagePath = "mine.png", Width = 64, Height = 64 };
        var mine = new TextureRegion { Page = page, Name = "gem", W = 16, H = 16, OriginalW = 16, OriginalH = 16 };
        var o = new ReadOptions { FindRegion = p => p == "gem" ? mine : null, OnAttachment = (slot, att) => slot == "b" ? null : att };
        var back = RigJson.Read(RigJson.Write(d), null, o);
        Assert.Same(mine, ((RegionAttachment)back.DefaultSkin!.Get(0, "gem")!).Region);
        Assert.Null(back.DefaultSkin.Get(1, "junk"));
    }

    [Fact]
    public void Cost_counts_what_the_character_shows()
    {
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../examples/anim2d_showcase/Assets/anim2d"));
        var pages = TexturePages.Read(File.ReadAllBytes(Path.Combine(dir, "rig4.pages.json")));
        var d = RigBinary.Read(File.ReadAllBytes(Path.Combine(dir, "rig4.rigb")), pages);
        var s = new SkeletonInstance(d);
        foreach (var sk in d.Skins) if (sk != d.DefaultSkin) { s.SetSkin(sk); break; }
        s.SetSlotsToSetupPose();
        s.Tracks.Play(0, d, "screen", true);
        s.Update(0.5f);
        var c = s.Cost();
        Assert.Equal(d.Bones.Count, c.Bones);
        Assert.True(c.Triangles > 10 && c.Vertices > c.Triangles);
        Assert.True(c.ClippedTriangles > 0, "the belly window clips the sparkle");
        Assert.True(c.Timelines > 0 && c.DrawCalls >= 1);
    }
}

public class PartATests2
{
    static float Area(ReadOnlySpan<float> pos, ReadOnlySpan<ushort> idx)
    {
        float a = 0;
        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            float x0 = pos[idx[t] * 2], y0 = pos[idx[t] * 2 + 1], x1 = pos[idx[t + 1] * 2], y1 = pos[idx[t + 1] * 2 + 1], x2 = pos[idx[t + 2] * 2], y2 = pos[idx[t + 2] * 2 + 1];
            a += MathF.Abs((x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0)) / 2;
        }
        return a;
    }

    [Theory]
    [InlineData(false, 400f)]          // inside the window: the 20 x 20 square
    [InlineData(true, 10000f - 400f)]  // inverse: everything but the square
    public void Clipping_keeps_the_inside_or_with_inverse_the_outside(bool inverse, float expected)
    {
        var clipper = new TriangleClipper();
        clipper.Begin(new float[] { -10, -10, 10, -10, 10, 10, -10, 10 }, 4, inverse);
        // A 100 x 100 quad round it.
        clipper.Clip(new float[] { -50, -50, 50, -50, 50, 50, -50, 50 }, new float[8], new ushort[] { 0, 1, 2, 2, 3, 0 });
        Assert.Equal(expected, Area(clipper.Positions, clipper.Indices), 0.5f);
    }

    [Fact]
    public void Inverse_clipping_works_for_a_concave_window()
    {
        var clipper = new TriangleClipper();
        // An L shape of area 300 (20 x 20 minus a 10 x 10 corner).
        clipper.Begin(new float[] { 0, 0, 20, 0, 20, 10, 10, 10, 10, 20, 0, 20 }, 6, true);
        clipper.Clip(new float[] { -40, -40, 60, -40, 60, 60, -40, 60 }, new float[8], new ushort[] { 0, 1, 2, 2, 3, 0 });
        Assert.Equal(10000f - 300f, Area(clipper.Positions, clipper.Indices), 0.5f);
    }

    static (SkeletonData d, HitShapeAttachment ellipse, HitShapeAttachment rect) Shapes()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "body", d.Bones[0]) { X = 100, Rotation = 30 });
        d.Slots.Add(new SlotData(0, "ball", d.Bones[1]) { AttachmentName = "ball" });
        d.Slots.Add(new SlotData(1, "box", d.Bones[0]) { AttachmentName = "box" });
        var skin = new SkinData("default");
        var e = new HitShapeAttachment("ball"); e.SetShape(HitShapeKind.Ellipse, 0, 0, 40, 20, 0);
        var r = new HitShapeAttachment("box"); r.SetShape(HitShapeKind.Rectangle, -100, 0, 40, 20, 0);
        skin.Set(0, "ball", e); skin.Set(1, "box", r);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return (d, e, r);
    }

    [Fact]
    public void An_ellipse_is_hit_exactly_and_a_rectangle_by_its_corners()
    {
        var (d, _, _) = Shapes();
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var hits = new SkeletonHits();
        hits.Update(s);
        var body = s.Bones[1];
        System.Numerics.Vector2 W(float x, float y) => body.LocalToWorld(new System.Numerics.Vector2(x, y));
        var inside = W(15, 4); var corner = W(19, 9);                 // inside the 40 x 20 ellipse / in its box only
        Assert.Equal("ball", hits.HitTest(inside.X, inside.Y)?.shape.Name);
        Assert.Null(hits.HitTest(corner.X, corner.Y));
        Assert.Equal("box", hits.HitTest(-119, 9)?.shape.Name);         // the rectangle's corner counts
        Assert.Null(hits.HitTest(-121, 0));
    }

    [Fact]
    public void Shapes_and_inverse_clips_save_and_load()
    {
        var (d, _, _) = Shapes();
        var clip = new ClipAttachment("hole") { Inverse = true, VertexCount = 3, Vertices = new float[] { 0, 0, 10, 0, 0, 10 } };
        d.Slots.Add(new SlotData(2, "hole", d.Bones[0]) { AttachmentName = "hole" });
        d.DefaultSkin!.Set(2, "hole", clip);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var e = Assert.IsType<HitShapeAttachment>(back.DefaultSkin!.Get(0, "ball"));
            Assert.Equal(HitShapeKind.Ellipse, e.Kind); Assert.Equal(40, e.Width); Assert.Equal(20, e.Height); Assert.Equal(32, e.VertexCount);
            Assert.Equal(HitShapeKind.Rectangle, ((HitShapeAttachment)back.DefaultSkin.Get(1, "box")!).Kind);
            Assert.True(((ClipAttachment)back.DefaultSkin.Get(2, "hole")!).Inverse);
        }
    }

    // A cat costume brings a tail bone (with an image and physics); the plain costume has no tail.
    static SkeletonData Costumes()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        var tail = new BoneData(1, "tail", d.Bones[0]) { Length = 30, SkinRequired = true };
        d.Bones.Add(tail);
        d.Slots.Add(new SlotData(0, "tail", tail) { AttachmentName = "tail" });
        var physics = new PhysicsConstraintData("tail-physics") { Bone = tail, SkinRequired = true };
        d.Constraints.Add(physics);
        var plain = new SkinData("default");
        var cat = new SkinData("cat");
        cat.Set(0, "tail", new RegionAttachment("tail") { Width = 30, Height = 8 });
        cat.Bones.Add(tail); cat.Constraints.Add(physics);
        d.Skins.Add(plain); d.Skins.Add(cat); d.DefaultSkin = plain;
        return d;
    }

    [Fact]
    public void Bones_and_constraints_of_a_skin_are_active_only_while_it_is_worn()
    {
        var d = Costumes();
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.False(s.Bones[1].Active);
        Assert.False(s.Constraints[0].Active);
        Assert.Equal(1, s.Cost().ActiveBones);
        s.SetSkin("cat");
        s.SetSlotsToSetupPose();
        s.UpdateWorldTransform();
        Assert.True(s.Bones[1].Active);
        Assert.True(s.Constraints[0].Active);
        var list = new DrawList(); list.Add(s);
        Assert.Equal(6, list.IndexCount);
        s.SetSkin((SkinData?)d.DefaultSkin);
        Assert.False(s.Bones[1].Active);
        list.Clear(); list.Add(s);
        Assert.Equal(0, list.IndexCount);
    }

    [Fact]
    public void Skin_bones_and_constraints_save_and_load()
    {
        var d = Costumes();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            Assert.True(back.Bones[1].SkinRequired);
            var cat = back.FindSkin("cat")!;
            Assert.Equal("tail", Assert.Single(cat.Bones).Name);
            Assert.Equal("tail-physics", Assert.Single(cat.Constraints).Name);
        }
    }
}

public class DrawOrderTests
{
    // Slots a, b, c, d, e on the root, each a 10 x 10 image.
    static SkeletonData Five()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        var skin = new SkinData("default");
        foreach (var n in new[] { "a", "b", "c", "d", "e" })
        {
            var s = new SlotData(d.Slots.Count, n, d.Bones[0]) { AttachmentName = n };
            d.Slots.Add(s);
            skin.Set(s.Index, n, new RegionAttachment(n) { Width = 10, Height = 10 });
        }
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static string Order(SkeletonInstance s) => string.Concat(s.DrawOrder.Select(x => x.Data.Name));

    [Fact]
    public void A_group_key_reorders_only_its_slots()
    {
        var d = Five();
        var a = new AnimationData("swap");
        var g = new DrawOrderGroupTimeline(2, new[] { 1, 3 });   // b and d
        g.SetKey(0, 0, null); g.SetKey(1, 1, new[] { 3, 1 });    // d before b from 1 s
        a.Timelines.Add(g); a.Seal(); d.Animations.Add(a);
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "swap", false);
        s.Update(0.5f);
        Assert.Equal("abcde", Order(s));
        s.Update(0.6f);
        Assert.Equal("adcbe", Order(s));   // b and d trade places; a, c and e stay
    }

    [Fact]
    public void A_draw_rule_keeps_a_slot_above_or_below_its_target()
    {
        var d = Five();
        d.DrawRules.Add(new DrawRule { Slot = d.Slots[0], Target = d.Slots[3], Above = true });   // a just above d
        d.DrawRules.Add(new DrawRule { Slot = d.Slots[4], Target = d.Slots[1], Above = false, Active = false });
        var s = new SkeletonInstance(d);
        Assert.Equal("bcdae", Order(s));
        s.DrawRuleOn[1] = true;                                                                      // e just below b
        s.SetSlotsToSetupPose();
        Assert.Equal("ebcda", Order(s));
    }

    [Fact]
    public void A_solo_group_shows_one_child_chosen_by_keys()
    {
        var d = Five();
        var solo = new SoloData("hand") { Active = 1 };
        solo.Slots.Add(d.Slots[1]); solo.Slots.Add(d.Slots[2]); solo.Slots.Add(d.Slots[3]);       // b, c, d: one shows
        d.Solos.Add(solo);
        var a = new AnimationData("pick");
        var t = new SoloTimeline(2, 0); t.SetKey(0, 0, 0); t.SetKey(1, 1, 2);
        a.Timelines.Add(t); a.Seal(); d.Animations.Add(a);
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var list = new DrawList(); list.Add(s);
        Assert.Equal(3 * 6, list.IndexCount);                      // a, c, e
        Assert.False(s.ShownBySolo(s.Slots[1])); Assert.True(s.ShownBySolo(s.Slots[2]));
        s.Tracks.Play(0, d, "pick", false);
        s.Update(1.1f);
        Assert.True(s.ShownBySolo(s.Slots[3])); Assert.False(s.ShownBySolo(s.Slots[2]));
        s.Tracks.Clear(0); s.Update(0.1f);
        Assert.True(s.ShownBySolo(s.Slots[2]));                    // back to the setup child once no key holds it
    }

    [Fact]
    public void Groups_rules_and_solos_save_and_load()
    {
        var d = Five();
        d.DrawRules.Add(new DrawRule { Slot = d.Slots[0], Target = d.Slots[3], Above = false, Active = false });
        var solo = new SoloData("hand") { Active = 2 }; solo.Slots.Add(d.Slots[1]); solo.Slots.Add(d.Slots[2]); solo.Slots.Add(d.Slots[3]);
        d.Solos.Add(solo);
        var a = new AnimationData("mix");
        var g = new DrawOrderGroupTimeline(1, new[] { 1, 3 }); g.SetKey(0, 0.5f, new[] { 3, 1 });
        var t = new SoloTimeline(1, 0); t.SetKey(0, 0.25f, 1);
        a.Timelines.Add(g); a.Timelines.Add(t); a.Seal(); d.Animations.Add(a);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var r = Assert.Single(back.DrawRules); Assert.Equal("a", r.Slot.Name); Assert.Equal("d", r.Target.Name); Assert.False(r.Above); Assert.False(r.Active);
            var so = Assert.Single(back.Solos); Assert.Equal("hand", so.Name); Assert.Equal(2, so.Active); Assert.Equal("bcd", string.Concat(so.Slots.Select(x => x.Name)));
            var gt = Assert.Single(back.Animations[0].Timelines.OfType<DrawOrderGroupTimeline>()); Assert.Equal(new[] { 1, 3 }, gt.Group); Assert.Equal(new[] { 3, 1 }, gt.Orders[0]);
            var stl = Assert.Single(back.Animations[0].Timelines.OfType<SoloTimeline>()); Assert.Equal(1, stl.Values[0]);
        }
    }
}
