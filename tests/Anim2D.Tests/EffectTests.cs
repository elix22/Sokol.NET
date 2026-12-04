using System;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

// Built-in effects (plan M12): beam, lightning and trail attachments - files, where they are drawn, how they change in time.
public class EffectTests
{
    static SkeletonData Rig(EffectAttachment fx, string? target = null)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var arm = new BoneData(1, "arm", root) { X = 100, Y = 50, Rotation = 90, ScaleX = 2, ScaleY = 2 };
        var tip = new BoneData(2, "tip", root) { X = 400, Y = 50 };
        d.Bones.Add(root); d.Bones.Add(arm); d.Bones.Add(tip);
        d.Slots.Add(new SlotData(0, "fx", arm) { AttachmentName = fx.Name });
        var skin = new SkinData("default");
        if (target != null) fx.Target = target;
        skin.Set(0, fx.Name, fx);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static DrawList Draw(SkeletonInstance s, DrawList? l = null) { s.UpdateWorldTransform(); l ??= new DrawList(); l.Clear(); l.Add(s); return l; }

    static (float x0, float y0, float x1, float y1) Box(DrawList l)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var v in l.Vertices) { x0 = MathF.Min(x0, v.X); y0 = MathF.Min(y0, v.Y); x1 = MathF.Max(x1, v.X); y1 = MathF.Max(y1, v.Y); }
        return (x0, y0, x1, y1);
    }

    [Fact]
    public void Effects_survive_json_and_binary()
    {
        foreach (EffectKind kind in Enum.GetValues<EffectKind>())
        {
            var fx = new EffectAttachment("fx", kind) { X = 10, Y = -5, Rotation = 30 };
            var first = EffectSettings.Of(kind)[0];
            fx.Set(first.Name, first.Default * 0.5f + first.Min * 0.5f + 1);
            var color = EffectSettings.Of(kind)[EffectSettings.Index(kind, kind == EffectKind.Trail ? "colorEnd" : "glowColor")];
            fx.SetColor(color.Name, new Rgba(0.2f, 0.4f, 0.6f, 0.8f));
            var d = Rig(fx, kind == EffectKind.Trail ? null : "tip");
            foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
            {
                var b = (EffectAttachment)back.DefaultSkin!.Get(0, "fx")!;
                Assert.Equal(kind, b.Kind);
                Assert.Equal(10, b.X); Assert.Equal(-5, b.Y); Assert.Equal(30, b.Rotation);
                Assert.Equal(kind == EffectKind.Trail ? "" : "tip", b.Target);
                Assert.Equal(fx.Values[first.Offset], b.Values[first.Offset], 1e-4f);
                Assert.Equal(new Rgba(0.2f, 0.4f, 0.6f, 0.8f).ToHex(), b.GetColor(color.Name).ToHex());   // 8 bits a channel
            }
        }
    }

    [Fact]
    public void A_beam_leaves_its_bone_along_its_direction_scaled_with_the_bone()
    {
        var fx = new EffectAttachment("beam", EffectKind.Beam);
        fx.Set("length", 100); fx.Set("width", 10); fx.Set("flicker", 0); fx.Set("wave", 0);
        var list = Draw(new SkeletonInstance(Rig(fx)));
        Assert.True(list.VertexCount > 0);
        // the arm: at (100, 50), turned 90 degrees, scaled 2: the beam runs up from (100, 50) to (100, 250), 20 wide
        var (x0, y0, x1, y1) = Box(list);
        Assert.Equal(100 - 10, x0, 0.5f); Assert.Equal(100 + 10, x1, 0.5f);
        Assert.Equal(50, y0, 0.5f); Assert.Equal(250, y1, 0.5f);
        Assert.Equal(GradientRamps.Page, list.Runs[0].Page);
    }

    [Fact]
    public void A_beam_with_a_target_reaches_the_target_bone_and_progress_draws_part_of_it()
    {
        var fx = new EffectAttachment("beam", EffectKind.Beam);
        fx.Set("width", 0); fx.Set("flicker", 0);
        var s = new SkeletonInstance(Rig(fx, "tip"));
        var (_, _, x1, _) = Box(Draw(s));
        Assert.Equal(400, x1, 0.5f);                    // from (100, 50) to the tip at (400, 50)
        fx.Set("progress", 0.5f);
        (_, _, x1, _) = Box(Draw(s));
        Assert.Equal(250, x1, 0.5f);
        fx.Set("progress", 0f);
        Assert.Equal(0, Draw(s).VertexCount);
    }

    [Fact]
    public void Lightning_keeps_its_bolt_between_strikes_and_changes_it_at_the_next()
    {
        var fx = new EffectAttachment("bolt", EffectKind.Lightning);
        fx.Set("strikes", 10); fx.Set("branches", 2);
        var s = new SkeletonInstance(Rig(fx, "tip"));
        float[] Shape() { var l = Draw(s); var r = new float[l.VertexCount * 2]; int i = 0; foreach (var v in l.Vertices) { r[i++] = v.X; r[i++] = v.Y; } return r; }
        s.Time = 0.01f; var a = Shape();
        s.Time = 0.05f; var b = Shape();                // the same strike (10 a second)
        s.Time = 0.15f; var c = Shape();                // the next
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void A_trail_follows_where_its_bone_went_and_forgets_what_is_older_than_its_length()
    {
        var fx = new EffectAttachment("trail", EffectKind.Trail);
        fx.Set("time", 0.5f); fx.Set("spacing", 1); fx.Set("widthStart", 4); fx.Set("widthEnd", 4);
        var s = new SkeletonInstance(Rig(fx));
        var arm = s.FindBone("arm")!;
        var list = new DrawList();
        for (int i = 0; i <= 10; i++)
        {
            s.Time = i * 0.1f;
            arm.Pose.X = arm.Applied.X = 100 + i * 20;
            Draw(s, list);
        }
        // at 1 s the bone is at x 300; the last 0.5 s took it from 200 (at 0.5 s) to 300
        var (x0, _, x1, _) = Box(list);
        Assert.Equal(300, x1, 5f);
        Assert.InRange(x0, 195f, 225f);
    }

    [Fact]
    public void Drawing_effects_makes_no_garbage_after_the_first_frames()
    {
        var kinds = new[] { EffectKind.Beam, EffectKind.Lightning, EffectKind.Trail };
        foreach (var kind in kinds)
        {
            var fx = new EffectAttachment("fx", kind);
            var s = new SkeletonInstance(Rig(fx, kind == EffectKind.Trail ? null : "tip"));
            var arm = s.FindBone("arm")!;
            var list = new DrawList();
            for (int i = 0; i < 200; i++) { s.Time = i / 60f; arm.Pose.X = arm.Applied.X = 100 + (i % 50) * 3; Draw(s, list); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 200; i < 400; i++) { s.Time = i / 60f; arm.Pose.X = arm.Applied.X = 100 + (i % 50) * 3; Draw(s, list); }
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before == 0, $"{kind}: {GC.GetAllocatedBytesForCurrentThread() - before} bytes in 200 frames");
        }
    }

    [Fact]
    public void A_slots_glow_survives_both_files_and_marks_its_runs()
    {
        var fx = new EffectAttachment("beam", EffectKind.Beam);
        var d = Rig(fx);
        d.Slots[0].Glow = 1.5f; d.Slots[0].GlowRadius = 20;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            Assert.Equal(1.5f, back.Slots[0].Glow);
            Assert.Equal(20, back.Slots[0].GlowRadius);
        }
        // a skeleton with no glow writes no glow section (a file as before)
        var plain = Rig(new EffectAttachment("beam", EffectKind.Beam));
        Assert.True(RigBinary.Write(plain).Length < RigBinary.Write(d).Length);
        Assert.Equal(0, RigBinary.Read(RigBinary.Write(plain)).Slots[0].Glow);
        // the glowing slot's runs carry it, and the batch needs the renderer's canvas
        var list = Draw(new SkeletonInstance(d));
        Assert.True(list.HasLayers);
        Assert.All(list.Runs, r => { Assert.Equal(1.5f, r.Glow); Assert.Equal(20, r.GlowRadius); Assert.NotEqual(0, r.LayerKey); });
        Assert.False(Draw(new SkeletonInstance(plain)).HasLayers);
    }
}
