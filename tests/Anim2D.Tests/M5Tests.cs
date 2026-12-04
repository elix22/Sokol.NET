using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class MaskGroupSliderNestedTests
{
    // root -> body -> arm ; root -> leg. "swing": body, arm and leg all turn by 30.
    static SkeletonData Rig()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var body = new BoneData(1, "body", root) { Length = 20 };
        var arm = new BoneData(2, "arm", body) { X = 20, Length = 10 };
        var leg = new BoneData(3, "leg", root) { Length = 10, Rotation = -90 };
        foreach (var b in new[] { root, body, arm, leg }) d.Bones.Add(b);
        var a = new AnimationData("swing");
        foreach (var i in new[] { 1, 2, 3 })
        {
            var t = new BoneTimeline(2, i, BoneProperty.Rotate);
            t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, 1, new[] { 30f });
            a.Timelines.Add(t);
        }
        a.Seal();
        d.Animations.Add(a);
        return d;
    }

    [Fact]
    public void A_bone_mask_limits_an_entry_to_the_named_bones_and_their_children()
    {
        var d = Rig();
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "swing", false).SetBoneMask(d, new[] { "body" });
        s.Update(1f);
        Assert.Equal(30, s.Bones[1].Pose.Rotation, 1e-3f);   // body
        Assert.Equal(30, s.Bones[2].Pose.Rotation, 1e-3f);   // arm, under body
        Assert.Equal(-90, s.Bones[3].Pose.Rotation, 1e-3f);  // leg: not in the mask, untouched

        var s2 = new SkeletonInstance(d);
        s2.Tracks.Play(0, d, "swing", false).SetBoneMask(d, new[] { "body" }, withChildren: false);
        s2.Update(1f);
        Assert.Equal(30, s2.Bones[1].Pose.Rotation, 1e-3f);
        Assert.Equal(0, s2.Bones[2].Pose.Rotation, 1e-3f);
    }

    [Fact]
    public void A_masked_bone_is_left_to_game_code()
    {
        var d = Rig();
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "swing", true).SetBoneMask(d, new[] { "body" });
        s.Bones[3].Pose.Rotation = 12;                     // the game turns the leg itself
        s.Update(0.5f);
        Assert.Equal(12, s.Bones[3].Pose.Rotation, 1e-3f); // not reset to setup by the masked entry
    }

    [Fact]
    public void Fading_out_a_group_empties_every_track_in_it()
    {
        var d = Rig();
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "swing", true).Group = "upper";
        s.Tracks.Play(1, d, "swing", true).Group = "upper";
        s.Tracks.Play(2, d, "swing", true).Group = "legs";
        s.Update(0.5f);
        s.Tracks.FadeOutGroup("upper", 0.2f);
        s.Update(0.5f);
        Assert.Equal(TrackPlayer.Empty, s.Tracks.GetCurrent(0)!.Animation);
        Assert.Equal(TrackPlayer.Empty, s.Tracks.GetCurrent(1)!.Animation);
        Assert.Equal("swing", s.Tracks.GetCurrent(2)!.Animation.Name);
    }

    static SkeletonData WithSlider(out SliderConstraintData sl)
    {
        var d = Rig();
        sl = new SliderConstraintData("dial") { Animation = d.Animations[0], Time = 0.5f };
        d.Constraints.Add(sl);
        return d;
    }

    [Fact]
    public void A_slider_shows_its_animation_at_the_keyed_time()
    {
        var d = WithSlider(out _);
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        Assert.Equal(15, s.Bones[1].WorldRotationX, 1e-3f);           // body at half of 30
        Assert.Equal(0, s.Bones[1].Pose.Rotation, 1e-3f);             // the animated pose is untouched
        var dial = (SliderConstraint)s.FindConstraint("dial")!;
        dial.Time = 1f;
        s.UpdateWorldTransform();
        Assert.Equal(30, s.Bones[1].WorldRotationX, 1e-3f);
        Assert.Equal(60, s.Bones[2].WorldRotationX, 1e-3f);           // the arm turns with the body, plus its own 30
    }

    [Fact]
    public void A_slider_can_read_its_time_from_a_bone_and_loop()
    {
        var d = Rig();
        var knob = new BoneData(4, "knob", d.Bones[0]);
        d.Bones.Add(knob);
        var sl = new SliderConstraintData("dial") { Animation = d.Animations[0], Bone = knob, Property = SliderSource.Rotate, Scale = 1 / 90f, Loop = true };
        d.Constraints.Add(sl);
        var s = new SkeletonInstance(d);
        s.Bones[4].Pose.Rotation = 45;            // a quarter turn = 0.5 s
        s.UpdateWorldTransform();
        Assert.Equal(15, s.Bones[1].WorldRotationX, 1e-3f);
        s.Bones[4].Pose.Rotation = 135;           // 1.5 s, looped to 0.5 s
        s.UpdateWorldTransform();
        Assert.Equal(15, s.Bones[1].WorldRotationX, 1e-3f);
    }

    [Fact]
    public void Sliders_save_and_load_in_both_file_kinds()
    {
        var d = Rig();
        var knob = new BoneData(4, "knob", d.Bones[0]);
        d.Bones.Add(knob);
        d.Constraints.Add(new SliderConstraintData("dial") { Animation = d.Animations[0], Time = 0.25f, Mix = 0.5f, Loop = true, Additive = true,
                                                             Bone = knob, Property = SliderSource.Y, Scale = 0.1f, Offset = 0.2f });
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var sl = Assert.IsType<SliderConstraintData>(Assert.Single(back.Constraints));
            Assert.Same(back.Animations[0], sl.Animation);
            Assert.Equal(0.25f, sl.Time); Assert.Equal(0.5f, sl.Mix); Assert.True(sl.Loop); Assert.True(sl.Additive);
            Assert.Equal("knob", sl.Bone!.Name); Assert.Equal(SliderSource.Y, sl.Property); Assert.Equal(0.1f, sl.Scale); Assert.Equal(0.2f, sl.Offset);
        }
    }

    // A "pet" skeleton (one image on one bone) carried in the parent's "carry" slot on the arm.
    static (SkeletonData parent, SkeletonData pet) Nested()
    {
        var page = new TexturePage { ImagePath = "x.png", Width = 64, Height = 64 };
        var region = new TextureRegion { Page = page, Name = "dot", X = 0, Y = 0, W = 8, H = 8, OriginalW = 8, OriginalH = 8 };
        var pet = new SkeletonData { Name = "pet" };
        pet.Bones.Add(new BoneData(0, "root", null));
        pet.Bones.Add(new BoneData(1, "tail", pet.Bones[0]) { Length = 5 });
        pet.Slots.Add(new SlotData(0, "dot", pet.Bones[1]) { AttachmentName = "dot" });
        var skin = new SkinData("default");
        var img = new RegionAttachment("dot") { Region = region, Width = 8, Height = 8 };
        img.UpdateGeometry();
        skin.Set(0, "dot", img);
        pet.Skins.Add(skin); pet.DefaultSkin = skin;
        var wag = new AnimationData("wag");
        var t = new BoneTimeline(2, 1, BoneProperty.Rotate);
        t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, 1, new[] { 40f });
        wag.Timelines.Add(t); wag.Seal();
        pet.Animations.Add(wag);

        var d = Rig();
        d.Slots.Add(new SlotData(0, "carry", d.Bones[2]) { AttachmentName = "pet" });
        var pskin = new SkinData("default");
        pskin.Set(0, "pet", new NestedSkeletonAttachment("pet") { Skeleton = "pet", Animation = "wag", Skin = "default", X = 10 });
        d.Skins.Add(pskin); d.DefaultSkin = pskin;
        return (d, pet);
    }

    [Fact]
    public void A_nested_skeleton_rides_its_bone_and_plays_its_own_animation()
    {
        var (d, pet) = Nested();
        d.Nested["pet"] = pet;
        var s = new SkeletonInstance(d) { X = 100 };
        s.Tracks.Play(0, d, "swing", false);
        s.Update(0.5f);  // body 15 and arm another 15: the arm points at 30 degrees (the pet's looping wag is at 20)
        var n = s.Slots[0].Nested!;
        Assert.NotNull(n);
        // The nested root sits 10 along the arm from its start, and turns with it.
        var arm = s.Bones[2];
        Assert.Equal(arm.WorldX + 10 * MathF.Cos(30 * MathF.PI / 180), n.Bones[0].WorldX, 1e-3f);
        Assert.Equal(arm.WorldY + 10 * MathF.Sin(30 * MathF.PI / 180), n.Bones[0].WorldY, 1e-3f);
        Assert.Equal(30, n.Bones[0].WorldRotationX, 1e-3f);
        Assert.Equal(50, n.Bones[1].WorldRotationX, 1e-3f);      // its own wag (20) on top of the arm's 30
        var list = new DrawList();
        list.Add(s);
        Assert.Equal(6, list.IndexCount);                        // the pet's one image
    }

    [Fact]
    public void A_nested_skeleton_without_its_data_draws_nothing_and_does_not_fail()
    {
        var (d, _) = Nested();
        var s = new SkeletonInstance(d);
        s.Update(0.1f);
        Assert.Null(s.Slots[0].Nested);
        var list = new DrawList();
        list.Add(s);
        Assert.Equal(0, list.IndexCount);
    }

    [Fact]
    public void Nested_attachments_save_and_load_in_both_file_kinds()
    {
        var (d, _) = Nested();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var a = Assert.IsType<NestedSkeletonAttachment>(back.DefaultSkin!.Get(0, "pet"));
            Assert.Equal("pet", a.Skeleton); Assert.Equal("wag", a.Animation); Assert.Equal("default", a.Skin); Assert.True(a.Loop); Assert.Equal(10, a.X);
        }
    }
}

public class NestedKeyTests
{
    static (SkeletonData parent, SkeletonData pet) Make()
    {
        var m = typeof(MaskGroupSliderNestedTests).GetMethod("Nested", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var (d, pet) = ((SkeletonData, SkeletonData))m.Invoke(null, null)!;
        // The pet does not play by itself; the parent's "show" animation plays its wag at 0.5 s and stops it at 1.25 s.
        ((NestedSkeletonAttachment)d.DefaultSkin!.Get(0, "pet")!).Animation = null;
        var show = new AnimationData("show");
        var nt = new NestedTimeline(2, 0);
        nt.SetKey(0, 0.5f, new NestedKey { Action = NestedAction.Play, Animation = "wag", Loop = true });
        nt.SetKey(1, 1.25f, new NestedKey { Action = NestedAction.Stop });
        show.Timelines.Add(nt);
        show.Duration = 2;
        show.Seal();
        d.Animations.Add(show);
        return (d, pet);
    }

    [Fact]
    public void Keys_play_and_stop_the_nested_skeletons_animation()
    {
        var (d, pet) = Make();
        d.Nested["pet"] = pet;
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "show", false);
        for (int i = 0; i < 12; i++) s.Update(1 / 30f);       // 0.4 s: not started
        Assert.Equal(0, s.Slots[0].Nested!.Bones[1].Pose.Rotation, 1e-3f);
        for (int i = 0; i < 12; i++) s.Update(1 / 30f);       // 0.8 s: wagging for about 0.3 s
        float wag = s.Slots[0].Nested!.Bones[1].Pose.Rotation;
        Assert.InRange(wag, 8f, 16f);
        for (int i = 0; i < 18; i++) s.Update(1 / 30f);       // 1.4 s: stopped at 1.25 s
        float held = s.Slots[0].Nested!.Bones[1].Pose.Rotation;
        for (int i = 0; i < 10; i++) s.Update(1 / 30f);
        Assert.Equal(held, s.Slots[0].Nested!.Bones[1].Pose.Rotation, 1e-4f);
    }

    [Fact]
    public void Nested_keys_save_and_load_in_both_file_kinds()
    {
        var (d, _) = Make();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var nt = Assert.Single(back.FindAnimation("show")!.Timelines.OfType<NestedTimeline>());
            Assert.Equal(new[] { 0.5f, 1.25f }, nt.Times);
            Assert.Equal(NestedAction.Play, nt.Keys[0].Action); Assert.Equal("wag", nt.Keys[0].Animation); Assert.True(nt.Keys[0].Loop);
            Assert.Equal(NestedAction.Stop, nt.Keys[1].Action);
        }
    }
}
