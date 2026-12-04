using System;

namespace Anim2D
{
    public sealed partial class DrawList
    {
        // the clip rectangle (world) of the slot being added: its clipping or scrolling layout box, or none
        bool _scissorOn;
        float _sx0, _sy0, _sx1, _sy1;
        readonly float[] _slicePos = new float[32], _sliceUv = new float[32];
        static readonly ushort[] SliceIndices = MakeSliceIndices();

        static ushort[] MakeSliceIndices()
        {
            var ix = new ushort[54];
            int k = 0;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                {
                    int a = row * 4 + col;
                    ix[k++] = (ushort)a; ix[k++] = (ushort)(a + 1); ix[k++] = (ushort)(a + 5);
                    ix[k++] = (ushort)(a + 5); ix[k++] = (ushort)(a + 4); ix[k++] = (ushort)a;
                }
            return ix;
        }

        /// <summary>The slot's clip rectangle (world units) from its layout: the box that clips it, as an upright rectangle.</summary>
        // the clip of the slot showing a nested part, kept while the part draws (its slots are clipped by it too)
        bool _outerOn;
        float _ox0, _oy0, _ox1, _oy1;

        void LayoutScissor(SkeletonInstance skeleton, SkeletonSlot slot)
        {
            _scissorOn = _outerOn;
            _sx0 = _ox0; _sy0 = _oy0; _sx1 = _ox1; _sy1 = _oy1;
            var lay = skeleton.Layout;
            if (lay == null) return;
            int c = lay.ClipOf(slot.Bone.Data.Index);
            if (c < 0) return;
            ClipChain(skeleton, lay, c);
        }

        /// <summary>The scissor from clipping box <paramref name="c"/> and every clipping box around it (and the nested part's outer clip).</summary>
        void ClipChain(SkeletonInstance skeleton, LayoutState lay, int c)
        {
            float x0 = float.MinValue, y0 = float.MinValue, x1 = float.MaxValue, y1 = float.MaxValue;
            // every clipping box around the slot, the nearest first: their rectangles cut one another
            for (; c >= 0; c = lay.OuterClipOf(c))
            {
                var bone = skeleton.Bones[c];
                ref var b = ref lay.Box(c);
                float bx0 = float.MaxValue, by0 = float.MaxValue, bx1 = float.MinValue, by1 = float.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    float lx = (k & 1) == 0 ? 0 : b.Width, ly = (k & 2) == 0 ? 0 : -b.Height;
                    float wx = bone.A * lx + bone.B * ly + bone.WorldX, wy = bone.C * lx + bone.D * ly + bone.WorldY;
                    if (wx < bx0) bx0 = wx; if (wx > bx1) bx1 = wx; if (wy < by0) by0 = wy; if (wy > by1) by1 = wy;
                }
                x0 = MathF.Max(x0, bx0); y0 = MathF.Max(y0, by0); x1 = MathF.Min(x1, bx1); y1 = MathF.Min(y1, by1);
            }
            if (_outerOn) { x0 = MathF.Max(x0, _ox0); y0 = MathF.Max(y0, _oy0); x1 = MathF.Min(x1, _ox1); y1 = MathF.Min(y1, _oy1); }
            if (x1 < x0) x1 = x0;
            if (y1 < y0) y1 = y0;
            _scissorOn = true; _sx0 = x0; _sy0 = y0; _sx1 = x1; _sy1 = y1;
        }

        /// <summary>
        /// A region fitted to its bone's layout box: nine quads, the corners keeping their size (the slice, in the image's
        /// pixels at one unit each), the edges and middle stretched. Returns false when it cannot be sliced (a quarter-turned
        /// region): drawn plain.
        /// </summary>
        bool SlicedRegion(SkeletonInstance skeleton, SkeletonSlot slot, RegionAttachment r, TextureRegion? region,
                          out ReadOnlySpan<float> positions, out ReadOnlySpan<float> uvs)
        {
            positions = default; uvs = default;
            var lay = skeleton.Layout;
            if (lay == null || region == null || region.Rotated || lay.Node(slot.Bone.Data.Index) == null) return false;
            ref var b = ref lay.Box(slot.Bone.Data.Index);
            var page = region.Page;
            float iw = 1f / Math.Max(1, page.Width), ih = 1f / Math.Max(1, page.Height);
            var s = r.Slice;
            // the bands: x across the box (y down in the box, up in the bone), u across the region
            float w = b.Width, h = b.Height;
            float l = MathF.Min(s.Left, w / 2), rt = MathF.Min(s.Right, w / 2), t = MathF.Min(s.Top, h / 2), bt = MathF.Min(s.Bottom, h / 2);
            Span<float> xs = stackalloc float[] { 0, l, w - rt, w };
            Span<float> ys = stackalloc float[] { 0, t, h - bt, h };
            Span<float> us = stackalloc float[] { region.X * iw, (region.X + s.Left) * iw, (region.X + region.W - s.Right) * iw, (region.X + region.W) * iw };
            Span<float> vs = stackalloc float[] { region.Y * ih, (region.Y + s.Top) * ih, (region.Y + region.H - s.Bottom) * ih, (region.Y + region.H) * ih };
            var bone = slot.Bone;
            int k = 0;
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++, k += 2)
                {
                    float lx = xs[col], ly = -ys[row];
                    _slicePos[k] = bone.A * lx + bone.B * ly + bone.WorldX;
                    _slicePos[k + 1] = bone.C * lx + bone.D * ly + bone.WorldY;
                    _sliceUv[k] = us[col]; _sliceUv[k + 1] = vs[row];
                }
            positions = _slicePos; uvs = _sliceUv;
            return true;
        }

        /// <summary>The thin bars of scrolling boxes that moved lately, over everything the skeleton drew.</summary>
        void AddScrollBars(SkeletonInstance skeleton)
        {
            var lay = skeleton.Layout;
            if (lay == null) return;
            Span<float> pos = stackalloc float[8];
            Span<float> uv = stackalloc float[8];
            for (int i = 0; i < skeleton.Bones.Length; i++)
            {
                var n = lay.Node(i);
                if (n == null || n.Scroll == ScrollAxis.None || !n.ScrollBar || n.Endless) continue;
                ref var sc = ref lay.Scroll(i);
                if (sc.Shown <= 0) continue;
                ref var b = ref lay.Box(i);
                bool vert = n.Scroll == ScrollAxis.Vertical;
                float view = vert ? b.Height : b.Width, content = vert ? b.ContentHeight + n.Padding.Y : b.ContentWidth + n.Padding.X;
                if (content <= view + 0.5f) continue;
                // the part of the box in sight: its own box cut by the boxes around it (a list running past the bottom of
                // a scrolling page); the bar runs along that part only, so its thumb never slides out of sight
                ClipChain(skeleton, lay, i);
                var bone = skeleton.Bones[i];
                float t0 = 0, t1 = view;
                if (vert)
                {
                    float top = bone.WorldY, bottom = bone.WorldY - bone.D * b.Height;           // the box's top and bottom (world y)
                    if (MathF.Abs(top - bottom) > 1e-4f)
                    {
                        float a = (top - _sy1) / (top - bottom) * b.Height, c = (top - _sy0) / (top - bottom) * b.Height;
                        t0 = Math.Clamp(MathF.Min(a, c), 0, view); t1 = Math.Clamp(MathF.Max(a, c), 0, view);
                    }
                }
                else
                {
                    float left = bone.WorldX, right = bone.WorldX + bone.A * b.Width;
                    if (MathF.Abs(right - left) > 1e-4f)
                    {
                        float a = (_sx0 - left) / (right - left) * b.Width, c = (_sx1 - left) / (right - left) * b.Width;
                        t0 = Math.Clamp(MathF.Min(a, c), 0, view); t1 = Math.Clamp(MathF.Max(a, c), 0, view);
                    }
                }
                float track = t1 - t0 - 4;                      // 2 units clear of each end
                if (track < 8) continue;                        // hardly any of it in sight
                t0 += 2;
                float len = Math.Clamp(track * view / content, MathF.Min(24, track), track), travel = track - len;
                float at = t0 + Math.Clamp(sc.Offset / (content - view), 0, 1) * travel;
                float thick = 4, inset = 3;
                float x0, y0, x1, y1;
                if (vert) { x1 = b.Width - inset; x0 = x1 - thick; y0 = at; y1 = at + len; }
                else { y1 = b.Height - inset; y0 = y1 - thick; x0 = at; x1 = at + len; }
                void P(Span<float> o, int k, float lx, float ly) { o[k] = bone.A * lx + bone.B * -ly + bone.WorldX; o[k + 1] = bone.C * lx + bone.D * -ly + bone.WorldY; }
                P(pos, 0, x0, y1); P(pos, 2, x1, y1); P(pos, 4, x1, y0); P(pos, 6, x0, y0);
                float alpha = MathF.Min(1, sc.Shown * 2) * 0.55f;
                AddTriangles(null, BlendState.Normal, pos, uv, QuadIndices, new Rgba(1, 1, 1, alpha).Pack(), new Rgba(0, 0, 0, 1).Pack());
            }
            _scissorOn = _outerOn; _sx0 = _ox0; _sy0 = _oy0; _sx1 = _ox1; _sy1 = _oy1;
        }
    }
}
