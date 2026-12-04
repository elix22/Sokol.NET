using System;

namespace Anim2D
{
    public sealed partial class DrawList
    {
        /// <summary>Pixels to the em above which text with nothing moving its letters is drawn as outlines (Auto).</summary>
        public float OutlineTextAbove = 140;

        float[] _tq = new float[8], _tqUv = new float[8];
        readonly float[] _tcut = new float[8], _tcutUv = new float[8];

        /// <summary>
        /// A slot's text: from the glyph atlas (a quad per letter, the modifiers applied) or as outlines; placed by the
        /// attachment's X, Y and turn, moved by the bone. Nothing is allocated once the layout is made.
        /// </summary>
        void AddText(SkeletonInstance skeleton, SkeletonSlot slot, TextAttachment text, Rgba tint, bool clipping,
                     ref float bx0, ref float by0, ref float bx1, ref float by1)
        {
            var live = slot.TextFor(text);
            live.Refresh(skeleton.Data);
            var layout = live.Layout;
            var bone = slot.Bone;
            float opacity = live.Values.Length > 0 ? live.Values[0] : text.Opacity;
            // fitted to a layout box: at the box's top left (the bone's origin)
            bool fitted = text.FitLayout && !float.IsNaN(live.FitWidth);
            float textX = fitted ? live.FitX : text.X, textY = fitted ? live.FitY : text.Y;
            // the text's box in world space: culled as a whole
            float r = text.Rotation * MathF.PI / 180, cs = MathF.Cos(r), sn = MathF.Sin(r);
            float wx0 = float.MaxValue, wy0 = float.MaxValue, wx1 = float.MinValue, wy1 = float.MinValue;
            float m = layout.Glyphs.Count > 0 ? live.MaxSize : 0;        // letters reach past the box by about their size
            for (int k = 0; k < 4; k++)
            {
                float lx = (k & 1) == 0 ? -m : layout.BoxWidth + m, ly = (k & 2) == 0 ? m : -layout.BoxHeight - m;
                if (text.Path != null) { lx = (k & 1) == 0 ? -10000 : 10000; ly = (k & 2) == 0 ? 10000 : -10000; }
                float px = textX + cs * lx - sn * ly, py = textY + sn * lx + cs * ly;
                float wx = bone.A * px + bone.B * py + bone.WorldX, wy = bone.C * px + bone.D * py + bone.WorldY;
                if (wx < wx0) wx0 = wx; if (wx > wx1) wx1 = wx; if (wy < wy0) wy0 = wy; if (wy > wy1) wy1 = wy;
            }
            if (text.Path == null) { bx0 = MathF.Min(bx0, wx0); by0 = MathF.Min(by0, wy0); bx1 = MathF.Max(bx1, wx1); by1 = MathF.Max(by1, wy1); }
            if (Outside(wx0, wy0, wx1, wy1)) { Culled++; return; }
            if (live.QuadCount == 0 || opacity <= 0) return;

            bool modified = false;
            for (int i = 0; i < text.Modifiers.Count; i++)
            {
                int o = TextChannels.Head + i * TextChannels.PerModifier;
                if (o + 4 < live.Values.Length && live.Values[o + 4] != 0) { modified = true; break; }
            }
            bool outline = text.Render == TextRender.Outline
                || (text.Render == TextRender.Auto && !modified && text.Path == null && !layout.Clip
                    && live.MaxSize * MathF.Sqrt(MathF.Abs(bone.A * bone.D - bone.B * bone.C)) * PixelsAt(bone.WorldX, bone.WorldY) > OutlineTextAbove);
            if (outline)
            {
                var shapes = live.OutlineShapes();
                var t = tint; t.A *= opacity;
                for (int i = 0; i < shapes.Count; i++) AddShapeNow(shapes[i], bone, t, slot, clipping);
                return;
            }

            // the atlas route
            uint dark = new Rgba(0, 0, 0, GlyphAtlas.SdfFlag / 255f).Pack();
            float iw = 1f / GlyphAtlas.Width, ih = 1f / GlyphAtlas.Height;
            var quads = live.Quads;
            var vals = live.Values;
            int mods = Math.Min(text.Modifiers.Count, (vals.Length - TextChannels.Head) / TextChannels.PerModifier);
            float clipX0 = 0, clipX1 = layout.BoxWidth, clipY0 = -layout.BoxHeight, clipY1 = 0;
            for (int qi = 0; qi < live.QuadCount; qi++)
            {
                ref readonly var q = ref quads[qi];
                float x0 = q.X0, y0 = q.Y0, x1 = q.X1, y1 = q.Y1;
                float u0 = q.Px * iw, v0 = (q.Py + q.Ph) * ih, u1 = (q.Px + q.Pw) * iw, v1 = q.Py * ih;
                // Clip overflow: the letter's cell cut at the box (straight text only)
                if (layout.Clip && text.Path == null)
                {
                    if (x1 <= clipX0 || x0 >= clipX1 || y1 <= clipY0 || y0 >= clipY1) continue;
                    if (x0 < clipX0) { u0 += (u1 - u0) * (clipX0 - x0) / (x1 - x0); x0 = clipX0; }
                    if (x1 > clipX1) { u1 -= (u1 - u0) * (x1 - clipX1) / (x1 - x0); x1 = clipX1; }
                    if (y0 < clipY0) { v0 -= (v0 - v1) * (clipY0 - y0) / (y1 - y0); y0 = clipY0; }
                    if (y1 > clipY1) { v1 += (v0 - v1) * (y1 - clipY1) / (y1 - y0); y1 = clipY1; }
                }
                // the modifiers: each a strength for this letter's unit, then moved, turned, scaled, faded, tinted
                float dx = 0, dy = 0, rot = q.Rotation, scale = 1, alpha = 1;
                float pivX = q.Cx, pivY = q.Cy;
                var color = q.Color;
                for (int mi = 0; mi < mods; mi++)
                {
                    var md = text.Modifiers[mi];
                    int o = TextChannels.Head + mi * TextChannels.PerModifier;
                    int unit, count;
                    float[] mids;
                    switch (md.Unit)
                    {
                        case ModifierUnit.Words: unit = q.Word; count = layout.Words; mids = live.WordMid; break;
                        case ModifierUnit.Lines: unit = q.Line; count = layout.Lines.Count; mids = live.LineMid; break;
                        default: unit = q.Letter; count = layout.Letters; mids = live.LetterMid; break;
                    }
                    float e = vals[o + 4] * Strength(md.Falloff, count <= 0 ? 0 : (unit + 0.5f) / count, vals[o], vals[o + 1], vals[o + 2], vals[o + 3]);
                    if (e == 0) continue;
                    dx += vals[o + 5] * e; dy += vals[o + 6] * e; rot += vals[o + 7] * e;
                    scale *= 1 + (vals[o + 8] - 1) * e;
                    alpha *= 1 + (vals[o + 9] - 1) * e;
                    float ta = vals[o + 13] * e;
                    if (ta > 0) color = new Rgba(color.R + (vals[o + 10] - color.R) * ta, color.G + (vals[o + 11] - color.G) * ta, color.B + (vals[o + 12] - color.B) * ta, color.A);
                    if (md.AroundMiddle && md.Unit != ModifierUnit.Letters && (uint)(unit * 2 + 1) < (uint)mids.Length) { pivX = mids[unit * 2]; pivY = mids[unit * 2 + 1]; }
                }
                // the cell's corners in text space, turned and scaled around the pivot, moved
                float lr = rot * MathF.PI / 180, lc = MathF.Cos(lr) * scale, ls = MathF.Sin(lr) * scale;
                var tq = _tq;
                Corner(tq, 0, x0, y0, pivX, pivY, lc, ls, dx, dy, q, rot);
                Corner(tq, 2, x1, y0, pivX, pivY, lc, ls, dx, dy, q, rot);
                Corner(tq, 4, x1, y1, pivX, pivY, lc, ls, dx, dy, q, rot);
                Corner(tq, 6, x0, y1, pivX, pivY, lc, ls, dx, dy, q, rot);
                // the text's place and turn in the bone's space, then the bone
                for (int k = 0; k < 8; k += 2)
                {
                    float px = textX + cs * tq[k] - sn * tq[k + 1], py = textY + sn * tq[k] + cs * tq[k + 1];
                    tq[k] = bone.A * px + bone.B * py + bone.WorldX; tq[k + 1] = bone.C * px + bone.D * py + bone.WorldY;
                }
                var uv = _tqUv;
                uv[0] = u0; uv[1] = v0; uv[2] = u1; uv[3] = v0; uv[4] = u1; uv[5] = v1; uv[6] = u0; uv[7] = v1;
                var light = tint * color;
                light.A *= opacity * alpha;
                if (light.A <= 0) continue;
                uint lp = light.Pack();
                if (clipping)
                {
                    _clipper.Clip(tq, uv, QuadIndices);
                    if (_clipper.Indices.Length > 0)
                    {
                        AddTriangles(GlyphAtlas.Page, BlendFor(slot), _clipper.Positions, _clipper.Uvs, _clipper.Indices, lp, dark);
                        ClippedTriangles += _clipper.Indices.Length / 3;
                    }
                }
                else AddTriangles(GlyphAtlas.Page, BlendFor(slot), tq, uv, QuadIndices, lp, dark);
            }
        }

        static BlendState BlendFor(SkeletonSlot slot) =>
            slot.Data.Blend switch { SlotBlend.Multiply => BlendState.Multiply, SlotBlend.Screen => BlendState.Screen, _ => BlendState.Normal };

        static void Corner(float[] o, int at, float x, float y, float pivX, float pivY, float c, float s, float dx, float dy, in GlyphQuad q, float rot)
        {
            // a letter on a path turns around its own middle by its own angle; the modifiers' turn adds to it
            float rx = x - pivX, ry = y - pivY;
            o[at] = pivX + c * rx - s * ry + dx;
            o[at + 1] = pivY + s * rx + c * ry + dy;
        }

        /// <summary>
        /// A modifier's strength at a place <paramref name="p"/> (0..1 through the text's units): 1 inside the range [from,
        /// to] moved by offset, falling off over softness outside it.
        /// </summary>
        public static float Strength(ModifierFalloff falloff, float p, float from, float to, float offset, float softness)
        {
            float a = from + offset, b = to + offset;
            if (a > b) (a, b) = (b, a);
            float d = p < a ? a - p : p > b ? p - b : 0;
            if (d <= 0) return 1;
            if (softness <= 1e-6f || falloff == ModifierFalloff.Step) return 0;
            float f = 1 - d / softness;
            if (f <= 0) return 0;
            return falloff == ModifierFalloff.Smooth ? f * f * (3 - 2 * f) : f;
        }
    }
}
