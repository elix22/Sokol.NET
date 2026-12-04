using System;

namespace Anim2D
{
    public sealed partial class DrawList
    {
        ScriptCanvas? _canvas;

        /// <summary>A node script's drawing, in its slot's place (plan M11).</summary>
        void DrawScript(NodeScript script, SkeletonInstance skeleton, SkeletonSlot slot, bool clipping)
        {
            var c = _canvas ??= new ScriptCanvas(this);
            c.Skeleton = skeleton; c.Slot = slot; c.Script = script; c.Tint = skeleton.Color * slot.Color; c.Clipping = clipping; c.Used = 0;
            c.BeginPath();
            script.Draw(c);
        }

        internal void AddScriptShape(ShapeAttachment shape, SkeletonSlot slot, Rgba tint, bool clipping) =>
            AddShapeNow(shape, slot.Bone, tint, slot, clipping);

        /// <summary>Triangles in the slot bone's space, moved into the world, cut by the clip range when one is on.</summary>
        internal void AddScriptTriangles(TexturePage? page, SkeletonSlot slot, ReadOnlySpan<float> positions, ReadOnlySpan<float> uvs,
                                         ReadOnlySpan<ushort> indices, Rgba color, bool clipping)
        {
            int n = positions.Length;
            if (n == 0 || indices.Length == 0 || color.A <= 0) return;
            if (_world.Length < n) Array.Resize(ref _world, n);
            var b = slot.Bone;
            for (int i = 0; i + 1 < n; i += 2)
            {
                float x = positions[i], y = positions[i + 1];
                _world[i] = b.A * x + b.B * y + b.WorldX;
                _world[i + 1] = b.C * x + b.D * y + b.WorldY;
            }
            var blend = BlendFor(slot);
            uint light = color.Pack(), dark = Rgba.Black.Pack();
            if (clipping)
            {
                _clipper.Clip(_world.AsSpan(0, n), uvs, indices);
                if (_clipper.Indices.Length > 0) AddTriangles(page, blend, _clipper.Positions, _clipper.Uvs, _clipper.Indices, light, dark);
                return;
            }
            AddTriangles(page, blend, _world.AsSpan(0, n), uvs, indices, light, dark);
        }
    }
}
