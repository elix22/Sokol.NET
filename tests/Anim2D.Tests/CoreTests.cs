using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

static class Build
{
    /// <summary>root -> arm (x 10) -> hand (x 5); slots body (root), armSlot (arm); one image per slot.</summary>
    public static SkeletonData Rig()
    {
        var d = new SkeletonData { Name = "test" };
        var root = new BoneData(0, "root", null);
        var arm = new BoneData(1, "arm", root) { X = 10, Length = 5 };
        var hand = new BoneData(2, "hand", arm) { X = 5 };
        d.Bones.Add(root); d.Bones.Add(arm); d.Bones.Add(hand);
        d.Slots.Add(new SlotData(0, "body", root) { AttachmentName = "body" });
        d.Slots.Add(new SlotData(1, "armSlot", arm) { AttachmentName = "sleeve" });
        var skin = new SkinData("default");
        skin.Set(0, "body", Img("body", 20, 40));
        skin.Set(1, "sleeve", Img("sleeve", 10, 4));
        skin.Set(1, "glove", Img("glove", 4, 4));
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var red = new SkinData("red");
        red.Set(1, "sleeve", Img("sleeve-red", 10, 4));
        d.Skins.Add(red);
        d.Events.Add(new EventData("step") { Int = 1 });
        return d;
    }

    public static RegionAttachment Img(string name, float w, float h)
    {
        var r = new RegionAttachment(name) { Width = w, Height = h };
        r.UpdateGeometry();
        return r;
    }

    public static AnimationData Rotate(SkeletonData d, string name, int bone, params (float time, float deg)[] keys)
    {
        var a = new AnimationData(name);
        var t = new BoneTimeline(keys.Length, bone, BoneProperty.Rotate);
        for (int i = 0; i < keys.Length; i++) t.SetKey(i, keys[i].time, new[] { keys[i].deg });
        a.Timelines.Add(t);
        a.Seal();
        d.Animations.Add(a);
        return a;
    }

    public static AnimationData WithEvents(SkeletonData d, string name, float duration, params float[] times)
    {
        var a = new AnimationData(name) { Duration = duration };
        var et = new EventTimeline(times.Length);
        for (int i = 0; i < times.Length; i++) et.SetKey(i, new AnimEvent(times[i], d.Events[0]) { Int = i });
        a.Timelines.Add(et);
        a.Seal();
        a.Duration = MathF.Max(a.Duration, duration);
        d.Animations.Add(a);
        return a;
    }
}

public class TransformTests
{
    const float Eps = 1e-4f;

    [Fact]
    public void Child_follows_parent_rotation_and_translation()
    {
        var s = new SkeletonInstance(Build.Rig());
        s.Bones[0].Pose.Rotation = 90;
        s.UpdateWorldTransform();
        var arm = s.Bones[1];
        Assert.Equal(0, arm.WorldX, Eps);
        Assert.Equal(10, arm.WorldY, Eps);
        Assert.Equal(90, arm.WorldRotationX, Eps);
        var hand = s.Bones[2];
        Assert.Equal(0, hand.WorldX, Eps);
        Assert.Equal(15, hand.WorldY, Eps);
    }

    [Fact]
    public void Inherit_rotation_off_keeps_world_rotation_but_follows_position()
    {
        var d = Build.Rig();
        d.Bones[2].InheritRotation = false;
        var s = new SkeletonInstance(d);
        s.Bones[0].Pose.Rotation = 90;
        s.UpdateWorldTransform();
        var hand = s.Bones[2];
        Assert.Equal(0, hand.WorldRotationX, Eps);
        Assert.Equal(0, hand.WorldX, Eps);
        Assert.Equal(15, hand.WorldY, Eps);
    }

    [Fact]
    public void Inherit_scale_off_ignores_parent_scale()
    {
        var d = Build.Rig();
        d.Bones[2].InheritScale = false;
        var s = new SkeletonInstance(d);
        s.Bones[1].Pose.ScaleX = 3;
        s.UpdateWorldTransform();
        Assert.Equal(3, s.Bones[1].WorldScaleX, Eps);
        Assert.Equal(1, s.Bones[2].WorldScaleX, Eps);
        Assert.Equal(10 + 15, s.Bones[2].WorldX, Eps); // position still follows the scaled arm
    }

    [Fact]
    public void Inherit_translation_off_places_bone_in_skeleton_space()
    {
        var d = Build.Rig();
        d.Bones[2].InheritTranslation = false;
        var s = new SkeletonInstance(d) { X = 100 };
        s.Bones[0].Pose.Rotation = 90;
        s.UpdateWorldTransform();
        Assert.Equal(105, s.Bones[2].WorldX, Eps);
        Assert.Equal(0, s.Bones[2].WorldY, Eps);
    }

    [Fact]
    public void Skeleton_flip_reaches_bones_that_do_not_inherit()
    {
        var d = Build.Rig();
        d.Bones[2].InheritRotation = false;
        d.Bones[2].InheritScale = false;
        var s = new SkeletonInstance(d) { ScaleX = -1 };
        s.UpdateWorldTransform();
        Assert.Equal(-15, s.Bones[2].WorldX, Eps);
        Assert.True(s.Bones[2].A < 0, "the flipped skeleton must mirror the hand's X axis");
    }

    [Fact]
    public void Reflection_off_drops_parent_mirroring()
    {
        var d = Build.Rig();
        d.Bones[2].InheritReflection = false;
        var s = new SkeletonInstance(d);
        s.Bones[1].Pose.ScaleY = -1;
        s.UpdateWorldTransform();
        float det1 = s.Bones[1].A * s.Bones[1].D - s.Bones[1].B * s.Bones[1].C;
        float det2 = s.Bones[2].A * s.Bones[2].D - s.Bones[2].B * s.Bones[2].C;
        Assert.True(det1 < 0);
        Assert.True(det2 > 0);
    }

    [Fact]
    public void World_and_local_conversions_round_trip()
    {
        var s = new SkeletonInstance(Build.Rig());
        s.Bones[0].Pose.Rotation = 33; s.Bones[1].Pose.ScaleX = 2; s.Bones[1].Pose.ShearY = 10;
        s.UpdateWorldTransform();
        var b = s.Bones[2];
        var p = new Vector2(3, -7);
        var back = b.WorldToLocal(b.LocalToWorld(p));
        Assert.Equal(p.X, back.X, 1e-3f);
        Assert.Equal(p.Y, back.Y, 1e-3f);
        float wr = b.LocalToWorldRotation(20);
        Assert.Equal(20, b.WorldToLocalRotation(wr), 1e-2f);
    }

    [Fact]
    public void Region_corners_follow_the_bone()
    {
        var s = new SkeletonInstance(Build.Rig());
        s.UpdateWorldTransform();
        Assert.True(s.GetBounds(out var minX, out var minY, out var maxX, out var maxY));
        Assert.Equal(-10, minX, Eps); Assert.Equal(-20, minY, Eps);
        Assert.Equal(15, maxX, Eps); Assert.Equal(20, maxY, Eps);
    }
}

public class CurveTests
{
    [Fact]
    public void Linear_stepped_and_bezier()
    {
        var t = new BoneTimeline(2, 0, BoneProperty.Rotate);
        t.SetKey(0, 0, new[] { 0f });
        t.SetKey(1, 1, new[] { 100f });
        Assert.Equal(50, t.ValueAt(0.5f, 0), 1e-4f);
        Assert.Equal(0, t.ValueAt(-1f, 0), 1e-4f);
        Assert.Equal(100, t.ValueAt(5f, 0), 1e-4f);

        t.Curves[0] = CurveType.Stepped;
        Assert.Equal(0, t.ValueAt(0.99f, 0), 1e-4f);

        // Handles on the straight line give a straight line.
        t.SetBezier(0, 0, 1f / 3, 100f / 3, 2f / 3, 200f / 3);
        Assert.Equal(25, t.ValueAt(0.25f, 0), 0.5f);
        // Ease in: slow start.
        t.SetBezier(0, 0, 0.5f, 0f, 1f, 100f);
        Assert.True(t.ValueAt(0.25f, 0) < 10f);
        Assert.True(t.TryGetBezier(0, 0, out var t1, out _, out _, out _));
        Assert.Equal(0.5f, t1);
    }
}

public class MixingTests
{
    const float Eps = 1e-3f;

    [Fact]
    public void Plays_and_loops()
    {
        var d = Build.Rig();
        Build.Rotate(d, "spin", 1, (0, 0), (1, 90));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "spin", loop: true);
        s.Update(0.5f);
        Assert.Equal(45, s.Bones[1].Pose.Rotation, Eps);
        s.Update(1.0f); // 1.5 -> 0.5 into the second loop
        Assert.Equal(45, s.Bones[1].Pose.Rotation, Eps);
    }

    [Fact]
    public void Crossfade_does_not_dip_when_both_animations_key_the_property()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 90), (1, 90));
        Build.Rotate(d, "b", 1, (0, 90), (1, 90));
        var s = new SkeletonInstance(d);
        s.Tracks.Mixes.DefaultMix = 0.4f;
        s.Tracks.Play(0, d, "a", true);
        s.Update(0.1f);
        s.Tracks.Play(0, d, "b", true);
        for (int i = 0; i < 6; i++)
        {
            s.Update(0.1f);
            Assert.Equal(90, s.Bones[1].Pose.Rotation, Eps);
        }
        Assert.Null(s.Tracks.GetCurrent(0)!.MixingFrom);
    }

    [Fact]
    public void Property_keyed_only_by_the_old_animation_fades_to_setup()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 80), (1, 80));
        Build.Rotate(d, "b", 2, (0, 0), (1, 0));
        var s = new SkeletonInstance(d);
        s.Tracks.Mixes.DefaultMix = 1f;
        s.Tracks.Play(0, d, "a", true);
        s.Update(0.1f);
        s.Tracks.Play(0, d, "b", true);
        s.Update(0.25f);
        Assert.Equal(60, s.Bones[1].Pose.Rotation, 0.01f);
        s.Update(0.25f);
        Assert.Equal(40, s.Bones[1].Pose.Rotation, 0.01f);
        s.Update(1f);
        Assert.Equal(0, s.Bones[1].Pose.Rotation, Eps);
    }

    [Fact]
    public void Empty_animation_fades_to_setup_pose()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 40), (1, 40));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "a", true);
        s.Update(0.1f);
        s.Tracks.PlayEmpty(0, 0.5f);
        s.Update(0.25f);
        Assert.Equal(20, s.Bones[1].Pose.Rotation, 0.01f);
        s.Update(0.5f);
        Assert.Equal(0, s.Bones[1].Pose.Rotation, Eps);
    }

    [Fact]
    public void Higher_track_overrides_only_what_it_keys_and_additive_adds()
    {
        var d = Build.Rig();
        Build.Rotate(d, "walk", 1, (0, 30), (1, 30));
        Build.Rotate(d, "wave", 2, (0, 50), (1, 50));
        Build.Rotate(d, "lean", 1, (0, 10), (1, 10));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "walk", true);
        s.Tracks.Play(1, d, "wave", true);
        var lean = s.Tracks.Play(2, d, "lean", true);
        lean.Additive = true;
        lean.Alpha = 0.5f;
        s.Update(0.1f);
        Assert.Equal(35, s.Bones[1].Pose.Rotation, Eps);  // 30 + 10 * 0.5
        Assert.Equal(50, s.Bones[2].Pose.Rotation, Eps);
    }

    [Fact]
    public void Rotation_fade_takes_the_short_way_across_180()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 170), (1, 170));
        Build.Rotate(d, "b", 1, (0, -170), (1, -170));
        var s = new SkeletonInstance(d);
        s.Tracks.Mixes.DefaultMix = 1f;
        s.Tracks.Play(0, d, "a", true);
        s.Update(0.1f);
        s.Tracks.Play(0, d, "b", true);
        s.Update(0.5f);
        float r = M180(s.Bones[1].Pose.Rotation);
        Assert.True(MathF.Abs(MathF.Abs(r) - 180f) < 0.5f, $"expected about 180, got {r}");
    }

    static float M180(float d) { d %= 360; if (d > 180) d -= 360; if (d <= -180) d += 360; return d; }

    [Fact]
    public void Queue_starts_after_one_play_of_the_previous_animation()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 10), (1, 10));
        Build.Rotate(d, "b", 1, (0, 20), (1, 20));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "a", true);
        s.Tracks.Queue(0, d, "b", true);
        s.Update(0.9f);
        Assert.Equal("a", s.Tracks.GetCurrent(0)!.Animation.Name);
        s.Update(0.2f);
        Assert.Equal("b", s.Tracks.GetCurrent(0)!.Animation.Name);
        Assert.Equal(20, s.Bones[1].Pose.Rotation, Eps);
    }

    [Fact]
    public void Untouched_properties_stay_under_game_control()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 10), (1, 10));
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "a", true);
        s.Bones[2].Pose.Rotation = 77;
        s.Update(0.1f);
        Assert.Equal(77, s.Bones[2].Pose.Rotation, Eps);
    }

    [Fact]
    public void Attachment_of_fading_entry_holds_until_its_threshold()
    {
        var d = Build.Rig();
        var a = new AnimationData("glove");
        var at = new AttachmentTimeline(1, 1); at.SetKey(0, 0, "glove");
        a.Timelines.Add(at); a.Duration = 1; a.Seal(); d.Animations.Add(a);
        Build.Rotate(d, "other", 2, (0, 0), (1, 0));
        var s = new SkeletonInstance(d);
        s.Tracks.Mixes.DefaultMix = 1f;
        var e = s.Tracks.Play(0, d, "glove", true);
        e.AttachmentThreshold = 0.5f;
        s.Update(0.1f);
        Assert.Equal("glove", s.Slots[1].Attachment!.Name);
        s.Tracks.Play(0, d, "other", true);
        s.Update(0.3f);
        Assert.Equal("glove", s.Slots[1].Attachment!.Name);
        s.Update(0.4f);
        Assert.Equal("sleeve", s.Slots[1].Attachment!.Name);
    }
}

public class EventTests
{
    [Fact]
    public void Events_fire_once_each_across_loops_including_time_zero()
    {
        var d = Build.Rig();
        Build.WithEvents(d, "steps", 1f, 0f, 0.5f);
        var s = new SkeletonInstance(d);
        var got = new List<string>();
        s.Tracks.EventFired += (e, ev) => got.Add($"{ev.Time}:{ev.Int}");
        s.Tracks.Play(0, d, "steps", true);
        s.Update(0.25f);
        s.Update(0.5f);   // 0.75: passes 0.5
        s.Update(0.5f);   // 1.25: passes loop start (event at 0)
        Assert.Equal(new[] { "0:0", "0.5:1", "0:0" }, got);
    }

    [Fact]
    public void Events_fire_in_reverse_order_when_playing_backwards()
    {
        var d = Build.Rig();
        Build.WithEvents(d, "steps", 1f, 0.2f, 0.8f);
        var s = new SkeletonInstance(d);
        var got = new List<int>();
        s.Tracks.EventFired += (e, ev) => got.Add(ev.Int);
        var entry = s.Tracks.Play(0, d, "steps", false);
        entry.Reverse = true;
        s.Update(0.1f);
        s.Update(1f);
        Assert.Equal(new[] { 1, 0 }, got);
    }

    [Fact]
    public void Listener_calls_come_in_order_after_apply()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 0), (0.5f, 10));
        Build.Rotate(d, "b", 1, (0, 0), (0.5f, 20));
        var s = new SkeletonInstance(d);
        var log = new List<string>();
        s.Tracks.Started += e => log.Add("start " + e);
        s.Tracks.Completed += e => log.Add("complete " + e);
        s.Tracks.Interrupted += e => log.Add("interrupt " + e);
        s.Tracks.Ended += e => log.Add("end " + e);
        s.Tracks.Disposed += e => log.Add("dispose " + e);
        s.Tracks.Play(0, d, "a", false);
        s.Update(0.6f);
        s.Tracks.Play(0, d, "b", false);
        s.Update(0.1f);
        Assert.Equal(new[] { "start a", "complete a", "interrupt a", "start b", "end a", "dispose a" }, log);
    }

    [Fact]
    public void A_listener_may_start_another_animation()
    {
        var d = Build.Rig();
        Build.Rotate(d, "a", 1, (0, 0), (0.5f, 10));
        Build.Rotate(d, "b", 1, (0, 30), (0.5f, 30));
        var s = new SkeletonInstance(d);
        s.Tracks.Completed += e => { if (e.Animation.Name == "a") s.Tracks.Play(0, d, "b", true); };
        s.Tracks.Play(0, d, "a", false);
        s.Update(0.6f);
        s.Update(0.1f);
        Assert.Equal("b", s.Tracks.GetCurrent(0)!.Animation.Name);
        Assert.Equal(30, s.Bones[1].Pose.Rotation, 1e-3f);
    }
}

public class SkinTests
{
    [Fact]
    public void Skin_swap_replaces_attachments_and_falls_back_to_default()
    {
        var s = new SkeletonInstance(Build.Rig());
        Assert.Equal("sleeve", s.Slots[1].Attachment!.Name);
        s.SetSkin("red");
        Assert.Equal("sleeve-red", s.Slots[1].Attachment!.Name);
        Assert.Equal("body", s.Slots[0].Attachment!.Name); // not in the red skin: default skin
        s.SetAttachment("armSlot", "glove");               // only in the default skin
        Assert.Equal("glove", s.Slots[1].Attachment!.Name);
    }

    [Fact]
    public void Skins_combine_at_run_time()
    {
        var d = Build.Rig();
        var mix = new SkinData("mix");
        mix.AddSkin(d.FindSkin("default")!);
        mix.AddSkin(d.FindSkin("red")!);
        var s = new SkeletonInstance(d);
        s.SetSkin(mix);
        s.SetSlotsToSetupPose();
        Assert.Equal("sleeve-red", s.Slots[1].Attachment!.Name);
        Assert.Equal("body", s.Slots[0].Attachment!.Name);
    }
}

public class FileTests
{
    static SkeletonData FullRig()
    {
        var d = Build.Rig();
        d.Bones[1].ShearX = 4; d.Bones[2].InheritScale = false;
        d.Slots[1].DarkColor = new Rgba(0.2f, 0f, 0f);
        d.Slots[1].Blend = SlotBlend.Additive;
        var a = new AnimationData("all");
        var rot = new BoneTimeline(3, 1, BoneProperty.Rotate);
        rot.SetKey(0, 0, new[] { 0f }); rot.SetKey(1, 0.5f, new[] { 45f }); rot.SetKey(2, 1, new[] { 0f });
        rot.SetBezier(0, 0, 0.2f, 0f, 0.3f, 45f);
        rot.Curves[1] = CurveType.Stepped;
        a.Timelines.Add(rot);
        var tr = new BoneTimeline(2, 2, BoneProperty.Translate);
        tr.SetKey(0, 0, new[] { 1f, 2f }); tr.SetKey(1, 1, new[] { 3f, 4f });
        a.Timelines.Add(tr);
        var inh = new InheritTimeline(1, 2); inh.SetKey(0, 0.25f, true, false, true, true); a.Timelines.Add(inh);
        var col = new SlotColorTimeline(2, 1, ColorChannels.RgbaDark);
        col.SetKey(0, 0, new[] { 1f, 1f, 1f, 1f, 0f, 0f, 0f }); col.SetKey(1, 1, new[] { 1f, 0f, 0f, 0.5f, 0.2f, 0.2f, 0.2f });
        a.Timelines.Add(col);
        var at = new AttachmentTimeline(2, 1); at.SetKey(0, 0, "glove"); at.SetKey(1, 0.5f, null); a.Timelines.Add(at);
        var dr = new DrawOrderTimeline(2); dr.SetKey(0, 0, new[] { 1, 0 }); dr.SetKey(1, 1, null); a.Timelines.Add(dr);
        var ev = new EventTimeline(1); ev.SetKey(0, new AnimEvent(0.5f, d.Events[0]) { Int = 7, String = "left" }); a.Timelines.Add(ev);
        a.Seal();
        d.Animations.Add(a);
        return d;
    }

    [Fact]
    public void Project_file_round_trips_byte_for_byte()
    {
        var first = RigJson.Write(FullRig());
        var again = RigJson.Write(RigJson.Read(first));
        Assert.Equal(Encoding.UTF8.GetString(first), Encoding.UTF8.GetString(again));
    }

    [Fact]
    public void Read_file_plays_the_same_as_the_original()
    {
        var original = FullRig();
        var loaded = RigJson.Read(RigJson.Write(original));
        var a = new SkeletonInstance(original);
        var b = new SkeletonInstance(loaded);
        a.Tracks.Play(0, original, "all", true);
        b.Tracks.Play(0, loaded, "all", true);
        for (int i = 0; i < 20; i++)
        {
            a.Update(0.07f); b.Update(0.07f);
            for (int k = 0; k < a.Bones.Length; k++)
            {
                Assert.Equal(a.Bones[k].WorldX, b.Bones[k].WorldX, 1e-4f);
                Assert.Equal(a.Bones[k].A, b.Bones[k].A, 1e-4f);
            }
            // Colours are saved as 8-bit hex, so they come back within one step of 1/255.
            Assert.Equal(a.Slots[1].Color.R, b.Slots[1].Color.R, 1f / 255f);
            Assert.Equal(a.Slots[1].Color.A, b.Slots[1].Color.A, 1f / 255f);
            Assert.Equal(a.Slots[1].Attachment?.Name, b.Slots[1].Attachment?.Name);
            Assert.Equal(a.DrawOrder[0].Data.Name, b.DrawOrder[0].Data.Name);
        }
    }

    [Fact]
    public void Newer_file_is_refused_with_a_clear_message()
    {
        var json = Encoding.UTF8.GetBytes("{\"format\":\"anim2d-rig\",\"version\":3,\"minReader\":2,\"bones\":[]}");
        var ex = Assert.Throws<InvalidDataException>(() => RigJson.Read(json));
        Assert.Contains("reader version 2", ex.Message);
    }

    [Fact]
    public void Damaged_files_throw_and_never_crash()
    {
        var good = RigJson.Write(FullRig());
        var rng = new Random(1234);
        for (int i = 0; i < 300; i++)
        {
            var bad = (byte[])good.Clone();
            int cut = rng.Next(bad.Length);
            if (i % 2 == 0) Array.Resize(ref bad, cut);
            else bad[cut] = (byte)rng.Next(256);
            try { RigJson.Read(bad); }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException or FormatException
                                          or InvalidOperationException or KeyNotFoundException or ArgumentException
                                          or OverflowException or IndexOutOfRangeException) { }
        }
    }

    [Fact]
    public void Texture_pages_round_trip_and_regions_place_trimmed_images()
    {
        var pages = new TexturePages();
        var page = new TexturePage { ImagePath = "hero.png", Width = 256, Height = 128 };
        pages.Pages.Add(page);
        pages.Add(new TextureRegion { Name = "body", Page = page, X = 2, Y = 2, W = 10, H = 20, OffsetX = 5, OffsetY = 0, OriginalW = 20, OriginalH = 20 });
        pages.Add(new TextureRegion { Name = "arm", Page = page, X = 20, Y = 2, W = 8, H = 4, Rotated = true, OriginalW = 4, OriginalH = 8 });
        var again = TexturePages.Read(pages.Write());
        Assert.Equal(Encoding.UTF8.GetString(pages.Write()), Encoding.UTF8.GetString(again.Write()));

        var r = new RegionAttachment("body") { Width = 20, Height = 20, Region = again.Find("body") };
        r.UpdateGeometry();
        Assert.Equal(-5, r.Offsets[0], 1e-4f);  // trimmed: left edge moves in by 5
        Assert.Equal(5, r.Offsets[2], 1e-4f);
        Assert.Equal(2 / 256f, r.Uvs[0], 1e-6f);
    }
}

public class BinaryTests
{
    static SkeletonData Hero()
    {
        var dir = AppContext.BaseDirectory;
        // tests/Anim2D.Tests/bin/<cfg>/net10.0/ -> repo root
        var path = Path.GetFullPath(Path.Combine(dir, "../../../../../examples/anim2d_showcase/Editor/anim2d/hero.rig.json"));
        return RigJson.Read(File.ReadAllBytes(path));
    }

    [Fact]
    public void Game_data_holds_exactly_what_the_project_file_holds()
    {
        var data = Hero();
        var bin = RigBinary.Write(data);
        var back = RigBinary.Read(bin);
        Assert.Equal(Encoding.UTF8.GetString(RigJson.Write(data)), Encoding.UTF8.GetString(RigJson.Write(back)));
        Assert.True(bin.Length < RigJson.Write(data).Length / 2, $"binary {bin.Length} bytes should be well under half the readable file");
    }

    [Fact]
    public void Showcase_character_plays_every_animation()
    {
        var data = Hero();
        Assert.Equal(new[] { "idle", "walk", "wave", "hit", "sparkle" }, data.Animations.ConvertAll(a => a.Name));
        foreach (var a in data.Animations)
        {
            var s = new SkeletonInstance(data);
            s.SetSkin("blue");
            s.Tracks.Play(0, a, true);
            for (int i = 0; i < 40; i++) s.Update(1f / 30f);
            Assert.True(s.GetBounds(out _, out _, out _, out var maxY) && maxY > 200, a.Name);
        }
    }

    [Fact]
    public void Newer_or_damaged_game_data_is_refused()
    {
        var bin = RigBinary.Write(Hero());
        var newer = (byte[])bin.Clone();
        newer[6] = 9; // minReader
        Assert.Contains("reader version 9", Assert.Throws<InvalidDataException>(() => RigBinary.Read(newer)).Message);

        var rng = new Random(99);
        for (int i = 0; i < 400; i++)
        {
            var bad = (byte[])bin.Clone();
            if (i % 2 == 0) Array.Resize(ref bad, rng.Next(bad.Length));
            else for (int k = 0; k < 4; k++) bad[rng.Next(bad.Length)] = (byte)rng.Next(256);
            try { RigBinary.Read(bad); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException) { }
        }
    }
}
