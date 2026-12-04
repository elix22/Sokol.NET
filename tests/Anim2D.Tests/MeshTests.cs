using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class MeshTests
{
    // root -> a (x 0) -> b (x 10); slot "skin" on a with a 4-vertex strip weighted a/b.
    static SkeletonData Rig(out MeshAttachment mesh, out MeshAttachment linked)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var a = new BoneData(1, "a", root) { Length = 10 };
        var b = new BoneData(2, "b", a) { X = 10, Length = 10 };
        d.Bones.Add(root); d.Bones.Add(a); d.Bones.Add(b);
        d.Slots.Add(new SlotData(0, "skin", a) { AttachmentName = "strip" });
        mesh = new MeshAttachment("strip")
        {
            VertexCount = 4,
            RegionUvs = new float[] { 0, 1, 1, 1, 1, 0, 0, 0 },
            Triangles = new ushort[] { 0, 1, 2, 2, 3, 0 },
            HullLength = 4,
            // left vertices on bone a only; right vertices half a, half b; positions in each bone's space
            Bones = new[] { 1, 1, 2, 1, 2, 2, 1, 2, 1, 1 },
            Vertices = new float[]
            {
                0, -1, 1,                     // v0: bone a
                20, -1, 0.5f, 10, -1, 0.5f,   // v1: a (20,-1), b (10,-1)
                20, 1, 0.5f, 10, 1, 0.5f,     // v2
                0, 1, 1,                      // v3: bone a
            },
        };
        mesh.UpdateUvs();
        linked = new MeshAttachment("strip-red");
        linked.LinkTo(mesh);
        linked.UpdateUvs();
        var skin = new SkinData("default");
        skin.Set(0, "strip", mesh);
        skin.Set(0, "strip-red", linked);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static float[] World(SkeletonInstance s)
    {
        var slot = s.Slots[0];
        var m = (MeshAttachment)slot.Attachment!;
        var w = new float[m.VertexCount * 2];
        m.ComputeWorldVertices(slot, CollectionsMarshal.AsSpan(slot.Deform), w);
        return w;
    }

    [Fact]
    public void Weighted_vertices_blend_between_their_bones()
    {
        var s = new SkeletonInstance(Rig(out _, out _));
        s.UpdateWorldTransform();
        var w = World(s);
        Assert.Equal(20, w[2], 1e-4f); Assert.Equal(-1, w[3], 1e-4f);
        s.Bones[2].Pose.Rotation = 90;   // bone b turns: (10,-1) in b -> world (10+1, 10)
        s.UpdateWorldTransform();
        w = World(s);
        Assert.Equal((20 + 11) / 2f, w[2], 1e-4f);
        Assert.Equal((-1 + 10) / 2f, w[3], 1e-4f);
        Assert.Equal(0, w[0], 1e-4f);    // vertex 0 follows bone a only
    }

    [Fact]
    public void Vertex_keys_move_the_mesh_and_a_linked_mesh_that_inherits_them()
    {
        var d = Rig(out var mesh, out _);
        var anim = new AnimationData("bulge");
        var dt = new DeformTimeline(2, 0, mesh);
        var offs = new float[mesh.DeformLength];
        offs[0] = 0; offs[1] = -4;  // first influence of v0 down by 4
        dt.SetKey(0, 0, null);
        dt.SetKey(1, 1, offs);
        anim.Timelines.Add(dt); anim.Seal(); d.Animations.Add(anim);

        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, anim, false);
        s.Update(0.5f);
        Assert.Equal(-3, World(s)[1], 1e-4f);   // -1 - 4 * 0.5

        s.SetAttachment("skin", "strip-red");    // linked mesh, inherits the keys
        s.Update(0.25f);
        Assert.Equal(-4, World(s)[1], 1e-4f);    // -1 - 4 * 0.75
    }

    [Fact]
    public void Linked_mesh_shares_shape_but_maps_its_own_image()
    {
        var page = new TexturePage { Width = 100, Height = 100 };
        var region = new TextureRegion { Page = page, X = 10, Y = 20, W = 40, H = 30 };
        Rig(out var mesh, out var linked);
        linked.UpdateUvs(region);
        Assert.Equal(mesh.Triangles, linked.Triangles);
        Assert.Equal(0.1f, linked.Uvs[0], 1e-5f);   // u 0 -> x 10
        Assert.Equal(0.5f, linked.Uvs[1], 1e-5f);   // v 1 (image bottom) -> y 20 + 30
    }

    [Fact]
    public void Mesh_uvs_match_image_corners_in_a_rotated_and_trimmed_region()
    {
        var page = new TexturePage { Width = 128, Height = 64 };
        var region = new TextureRegion { Page = page, X = 4, Y = 8, W = 20, H = 30, Rotated = true, OffsetX = 0, OffsetY = 0, OriginalW = 30, OriginalH = 20 };
        var img = new RegionAttachment("r") { Width = 30, Height = 20, Region = region };
        img.UpdateGeometry();
        var m = new MeshAttachment("m") { RegionUvs = new float[] { 0, 1, 1, 1, 1, 0, 0, 0 }, VertexCount = 4 };
        m.UpdateUvs(region);
        for (int i = 0; i < 8; i++) Assert.Equal(img.Uvs[i], m.Uvs[i], 1e-5f);
    }

    [Fact]
    public void Sequence_modes_pick_the_right_frame()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "fx", d.Bones[0]) { AttachmentName = "fire" });
        var fire = new RegionAttachment("fire") { Width = 10, Height = 10, Sequence = new Sequence(4) };
        fire.UpdateGeometry();
        var skin = new SkinData("default"); skin.Set(0, "fire", fire); d.Skins.Add(skin); d.DefaultSkin = skin;

        int Frame(SequenceMode mode, float t)
        {
            var anim = new AnimationData("a");
            var st = new SequenceTimeline(1, 0, fire);
            st.SetKey(0, 0, mode, 0, 0.1f);
            anim.Timelines.Add(st); anim.Duration = 10; anim.Seal();
            var s = new SkeletonInstance(d);
            s.Tracks.Play(0, anim, false);
            s.Update(t);
            return s.Slots[0].SequenceIndex;
        }
        Assert.Equal(2, Frame(SequenceMode.Once, 0.25f));
        Assert.Equal(3, Frame(SequenceMode.Once, 0.95f));
        Assert.Equal(1, Frame(SequenceMode.Loop, 0.55f));
        Assert.Equal(2, Frame(SequenceMode.PingPong, 0.45f));   // 0 1 2 3 2 1 0 ...
        Assert.Equal(0, Frame(SequenceMode.Hold, 0.95f));
        Assert.Equal(3, Frame(SequenceMode.LoopReverse, 0.05f));
    }

    static SkeletonData RigWithKeys()
    {
        var d = Rig(out var mesh, out _);
        mesh.Sequence = new Sequence(3) { Start = 1, Digits = 2 };
        var anim = new AnimationData("all");
        var dt = new DeformTimeline(3, 0, mesh);
        var o = new float[mesh.DeformLength]; o[3] = 2;
        dt.SetKey(0, 0, null); dt.SetKey(1, 0.5f, o, CurveType.Bezier); dt.SetKey(2, 1, null);
        dt.Progress.SetBezier(1, 0, 0.6f, 1.2f, 0.8f, 2f);
        anim.Timelines.Add(dt);
        var st = new SequenceTimeline(2, 0, mesh);
        st.SetKey(0, 0, SequenceMode.Loop, 1, 0.05f); st.SetKey(1, 0.6f, SequenceMode.PingPongReverse, 0, 0.1f);
        anim.Timelines.Add(st);
        anim.Seal(); d.Animations.Add(anim);
        return d;
    }

    [Fact]
    public void Meshes_round_trip_through_both_file_formats()
    {
        var json1 = RigJson.Write(RigWithKeys());
        var fromJson = RigJson.Read(json1);
        Assert.Equal(Encoding.UTF8.GetString(json1), Encoding.UTF8.GetString(RigJson.Write(fromJson)));
        var fromBin = RigBinary.Read(RigBinary.Write(fromJson));
        Assert.Equal(Encoding.UTF8.GetString(json1), Encoding.UTF8.GetString(RigJson.Write(fromBin)));

        var linked = (MeshAttachment)fromBin.DefaultSkin!.Get(0, "strip-red")!;
        Assert.Same(fromBin.DefaultSkin.Get(0, "strip"), linked.ParentMesh);
    }

    [Fact]
    public void Draw_list_holds_the_mesh_triangles()
    {
        var s = new SkeletonInstance(Rig(out _, out _));
        s.UpdateWorldTransform();
        var list = new DrawList();
        list.Add(s);
        Assert.Equal(4, list.VertexCount);
        Assert.Equal(6, list.IndexCount);
        Assert.Single(list.Runs);
    }
}
