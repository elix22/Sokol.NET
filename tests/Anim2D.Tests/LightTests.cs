using System;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

// 2D lights (plan M12): lights on bones, lit slots, the ambient - files, where the lights are in the batch, no garbage.
public class LightTests
{
    static SkeletonData Rig()
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var arm = new BoneData(1, "arm", root) { X = 100, Y = 50, Rotation = 90, ScaleX = 2, ScaleY = 2 };
        d.Bones.Add(root); d.Bones.Add(arm);
        d.Slots.Add(new SlotData(0, "body", root) { AttachmentName = "body", Lit = true });
        d.Slots.Add(new SlotData(1, "sign", root) { AttachmentName = "sign" });
        var skin = new SkinData("default");
        var body = new RegionAttachment("body") { Width = 10, Height = 10 }; body.UpdateGeometry(); skin.Set(0, "body", body);
        var sign = new RegionAttachment("sign") { Width = 10, Height = 10, X = 30 }; sign.UpdateGeometry(); skin.Set(1, "sign", sign);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        d.Ambient = new Rgba(0.1f, 0.2f, 0.3f, 1f);
        d.Lights.Add(new LightData("torch", arm) { X = 10, Color = new Rgba(1f, 0.6f, 0.2f, 1f), Intensity = 2, Radius = 150, Height = 40 });
        d.Lights.Add(new LightData("lamp", root) { Kind = LightKind.Spot, Rotation = -90, Cone = 30, Softness = 0.5f, Falloff = 2 });
        return d;
    }

    static DrawList Draw(SkeletonInstance s, DrawList? l = null) { s.UpdateWorldTransform(); l ??= new DrawList(); l.Clear(); l.Add(s); return l; }

    [Fact]
    public void Lights_lit_slots_and_the_ambient_survive_json_and_binary()
    {
        var d = Rig();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            Assert.True(back.Slots[0].Lit); Assert.False(back.Slots[1].Lit);
            Assert.Equal(d.Ambient.ToHex(), back.Ambient.ToHex());
            Assert.Equal(2, back.Lights.Count);
            var t = back.Lights[0];
            Assert.Equal("torch", t.Name); Assert.Equal("arm", t.Bone.Name); Assert.Equal(LightKind.Point, t.Kind);
            Assert.Equal(10, t.X); Assert.Equal(2, t.Intensity); Assert.Equal(150, t.Radius); Assert.Equal(40, t.Height);
            Assert.Equal(new Rgba(1f, 0.6f, 0.2f, 1f).ToHex(), t.Color.ToHex());
            var s = back.Lights[1];
            Assert.Equal(LightKind.Spot, s.Kind); Assert.Equal(-90, s.Rotation); Assert.Equal(30, s.Cone); Assert.Equal(0.5f, s.Softness); Assert.Equal(2, s.Falloff);
        }
    }

    [Fact]
    public void A_batch_gathers_its_skeletons_lights_in_world_space_and_marks_lit_runs()
    {
        var list = Draw(new SkeletonInstance(Rig()));
        Assert.Equal(2, list.LightCount);
        var torch = list.Lights[0];
        // the arm at (100, 50), turned 90 degrees, scaled 2: (10, 0) lands at (100, 70); radius and height scale with it
        Assert.Equal(100, torch.X, 1e-3f); Assert.Equal(70, torch.Y, 1e-3f);
        Assert.Equal(300, torch.Radius, 1e-3f); Assert.Equal(80, torch.Height, 1e-3f);
        Assert.False(torch.Spot);
        var lamp = list.Lights[1];
        Assert.True(lamp.Spot);
        Assert.Equal(0, lamp.DirX, 1e-4f); Assert.Equal(-1, lamp.DirY, 1e-4f);          // pointing down
        Assert.Equal(MathF.Cos(30 * MathF.PI / 180), lamp.CosOuter, 1e-4f);
        Assert.Equal(MathF.Cos(15 * MathF.PI / 180), lamp.CosInner, 1e-4f);
        Assert.Equal(new Rgba(0.1f, 0.2f, 0.3f, 1f).ToHex(), list.Ambient.ToHex());
        // the lit body and the unlit sign: runs of their own
        Assert.Equal(2, list.Runs.Count);
        Assert.True(list.Runs[0].Lit); Assert.False(list.Runs[1].Lit);
    }

    [Fact]
    public void A_batch_takes_at_most_eight_lights_and_clear_forgets_them()
    {
        var d = Rig();
        for (int i = 0; i < 10; i++) d.Lights.Add(new LightData("l" + i, d.Bones[0]));
        var list = Draw(new SkeletonInstance(d));
        Assert.Equal(DrawList.MaxLights, list.LightCount);
        list.Clear();
        Assert.Equal(0, list.LightCount);
    }

    [Fact]
    public void Gathering_lights_makes_no_garbage()
    {
        var s = new SkeletonInstance(Rig());
        var list = new DrawList();
        for (int i = 0; i < 100; i++) Draw(s, list);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Draw(s, list);
        long made = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(made == 0, $"{made} bytes in 200 frames");
    }
}
