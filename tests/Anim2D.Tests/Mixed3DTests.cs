using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Skeletons in a 3D scene: placement matrices, and shape detail that follows the distance in a perspective view.</summary>
public class Mixed3DTests
{
    static readonly Matrix4x4 View = Matrix4x4.CreateLookAt(new Vector3(0, 2, 10), new Vector3(0, 1, 0), Vector3.UnitY);
    static readonly Matrix4x4 Proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, 16f / 9, 0.1f, 100f);

    [Fact]
    public void Standing_keeps_the_skeleton_upright_and_facing_the_eye()
    {
        var m = Placement.Standing(new Vector3(3, 0, 0), 0.01f, View);
        var up = Vector3.TransformNormal(Vector3.UnitY, m); var right = Vector3.TransformNormal(Vector3.UnitX, m);
        Assert.Equal(0, Vector3.Dot(Vector3.Normalize(up), Vector3.UnitY) - 1, 1e-5f);          // upright
        Assert.Equal(0.01f, up.Length(), 1e-6f);                                               // 100 skeleton units = 1 world unit
        var normal = Vector3.Cross(right, up);
        var toEye = Placement.Eye(View) - new Vector3(3, 0, 0); toEye.Y = 0;
        Assert.True(Vector3.Dot(Vector3.Normalize(normal), Vector3.Normalize(toEye)) > 0.999f, "faces the eye");
        Assert.Equal(new Vector3(3, 0, 0), Vector3.Transform(Vector3.Zero, m));                 // the feet where asked
        // Facing: x and y along the screen's
        var f = Placement.Facing(new Vector3(0, 1, 0), 1, View);
        var sx = Vector3.TransformNormal(Vector3.UnitX, f * View); var sy = Vector3.TransformNormal(Vector3.UnitY, f * View);
        Assert.True(MathF.Abs(sx.Y) < 1e-4f && MathF.Abs(sx.Z) < 1e-4f && MathF.Abs(sy.X) < 1e-4f && MathF.Abs(sy.Z) < 1e-4f);
    }

    [Fact]
    public void In_a_perspective_view_near_parts_get_more_detail_than_far_ones()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "c", d.Bones[0]) { AttachmentName = "c" });
        var circle = new ShapeAttachment("c") { Kind = ShapeKind.Ellipse, Width = 100, Height = 100 };
        circle.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var skin = new SkinData("default"); skin.Set(0, "c", circle); d.Skins.Add(skin); d.DefaultSkin = skin;
        int Vertices(Vector3 at)
        {
            var s = new SkeletonInstance(d); s.UpdateWorldTransform();
            var list = new DrawList();
            list.SetProjection(Placement.Standing(at, 0.01f, View) * View * Proj, 960, 540);
            list.Add(s);
            return list.VertexCount;
        }
        int near = Vertices(new Vector3(0, 0, 8)), far = Vertices(new Vector3(0, 0, -60));
        Assert.True(near > far * 2, $"near {near} vertices, far {far}");
        // an orthographic projection leaves PixelsPerUnit in charge, as before
        var o = new SkeletonInstance(d); o.UpdateWorldTransform();
        var flat = new DrawList { PixelsPerUnit = 2 }; flat.SetProjection(Matrix4x4.CreateOrthographic(100, 100, -1, 1), 960, 540); flat.Add(o);
        var plain = new DrawList { PixelsPerUnit = 2 }; plain.Add(o);
        Assert.Equal(plain.VertexCount, flat.VertexCount);
    }

    [Fact]
    public void A_plane_square_on_to_the_camera_is_measured_through_the_divide_from_the_front_and_from_behind()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "c", d.Bones[0]) { AttachmentName = "c" });
        var circle = new ShapeAttachment("c") { Kind = ShapeKind.Ellipse, Width = 100, Height = 100 };
        circle.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var skin = new SkinData("default"); skin.Set(0, "c", circle); d.Skins.Add(skin); d.DefaultSkin = skin;
        // the camera looks along +z; the skeleton's plane (x, y) faces it square on: w is the same all over it, the distance
        var view = Matrix4x4.CreateLookAt(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY);
        int Vertices(float distance, bool behind)
        {
            var model = Matrix4x4.CreateScale(0.01f) * (behind ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(0, 0, distance);
            var m = model * view * Proj;
            Assert.Equal(0, m.M14, 1e-6f); Assert.Equal(0, m.M24, 1e-6f);
            var s = new SkeletonInstance(d); s.UpdateWorldTransform();
            var list = new DrawList { PixelsPerUnit = 2 };
            list.SetProjection(m, 960, 540);
            list.Add(s);
            return list.VertexCount;
        }
        Assert.True(Vertices(1.5f, false) > Vertices(40, false) * 2, "near square on: more detail than far");
        Assert.Equal(Vertices(5, false), Vertices(5, true));                 // from behind: the same
    }
}
