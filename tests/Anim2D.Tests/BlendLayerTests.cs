using System;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Blend modes drawn through layers (overlay ... luminosity): their runs, and both file kinds.</summary>
public class BlendLayerTests
{
    /// <summary>Four slots on the root, each a 100 x 100 rectangle: under (normal), a and b (layered), over (normal).</summary>
    static SkeletonData Rig(SlotBlend a, SlotBlend b)
    {
        var d = new SkeletonData { Name = "blend" };
        var root = new BoneData(0, "root", null);
        d.Bones.Add(root);
        var skin = new SkinData("default");
        string[] names = { "under", "a", "b", "over" };
        var blends = new[] { SlotBlend.Normal, a, b, SlotBlend.Normal };
        for (int i = 0; i < 4; i++)
        {
            d.Slots.Add(new SlotData(i, names[i], root) { AttachmentName = names[i], Blend = blends[i] });
            var s = new ShapeAttachment(names[i]) { Kind = ShapeKind.Rectangle, Width = 100, Height = 100, X = i * 30 };
            s.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(0.2f * i, 0.5f, 1 - 0.2f * i, 1)) });
            skin.Set(i, names[i], s);
        }
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static DrawList Drawn(SkeletonData d)
    {
        var s = new SkeletonInstance(d);
        s.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 2, StaticShapes = true };
        list.Add(s);
        return list;
    }

    [Fact]
    public void EachLayeredSlotHasRunsOfItsOwn()
    {
        // two slots of the same mode one after the other: still two layers (each blends with what is under it)
        var l = Drawn(Rig(SlotBlend.Overlay, SlotBlend.Overlay));
        Assert.True(l.HasLayers);
        var runs = l.RunSpan;
        int layered = 0, lastKey = 0, keys = 0;
        for (int i = 0; i < runs.Length; i++)
        {
            if (runs[i].Layer == SlotBlend.Normal) { Assert.Equal(0, runs[i].LayerKey); continue; }
            layered++;
            Assert.Equal(SlotBlend.Overlay, runs[i].Layer);
            Assert.Null(runs[i].Block);                // never a static block: drawn as vertices into the layer
            Assert.Equal(BlendState.Normal, runs[i].Blend);
            if (runs[i].LayerKey != lastKey) { keys++; lastKey = runs[i].LayerKey; }
        }
        Assert.True(layered >= 2);
        Assert.Equal(2, keys);
        // in draw order: the normal slot before, the layers, the normal slot after
        Assert.Equal(SlotBlend.Normal, runs[0].Layer);
        Assert.Equal(SlotBlend.Normal, runs[^1].Layer);
    }

    [Fact]
    public void FixedBlendStatesNeedNoLayer()
    {
        var l = Drawn(Rig(SlotBlend.Multiply, SlotBlend.Screen));
        Assert.False(l.HasLayers);
        // a list filled afterwards by hand (an editor's background) is not in a layer either
        l.AddTriangles(null, BlendState.Normal, new float[] { 0, 0, 1, 0, 1, 1 }, new float[6], new ushort[] { 0, 1, 2 }, 0xFFFFFFFFu, 0xFF000000u);
        Assert.Equal(SlotBlend.Normal, l.RunSpan[^1].Layer);
    }

    [Fact]
    public void EveryModeSurvivesBothFileKinds()
    {
        for (var m = SlotBlend.Overlay; m <= SlotBlend.Luminosity; m++)
        {
            var d = Rig(m, SlotBlend.Luminosity);
            var json = RigJson.Read(RigJson.Write(d));
            Assert.Equal(m, json.FindSlot("a")!.Blend);
            var bin = RigBinary.Read(RigBinary.Write(d));
            Assert.Equal(m, bin.FindSlot("a")!.Blend);
            Assert.Equal(SlotBlend.Luminosity, bin.FindSlot("b")!.Blend);
        }
        // the names in the project file (camel case)
        string text = System.Text.Encoding.UTF8.GetString(RigJson.Write(Rig(SlotBlend.ColorDodge, SlotBlend.SoftLight)));
        Assert.Contains("\"colorDodge\"", text);
        Assert.Contains("\"softLight\"", text);
    }

    [Fact]
    public void GuidesStayInTheProjectFile()
    {
        var d = Rig(SlotBlend.Normal, SlotBlend.Normal);
        d.GuidesX.Add(12.5f); d.GuidesY.Add(-40); d.GuidesY.Add(80);
        var back = RigJson.Read(RigJson.Write(d));
        Assert.Equal(new[] { 12.5f }, back.GuidesX);
        Assert.Equal(new[] { -40f, 80f }, back.GuidesY);
        Assert.Empty(RigBinary.Read(RigBinary.Write(d)).GuidesX);
    }
}
