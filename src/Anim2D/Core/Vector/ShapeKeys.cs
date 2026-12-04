using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>A shape setting that keys can change (<see cref="ShapeTimeline"/>); fill and stroke ones name a fill or stroke by index.</summary>
    public enum ShapeProperty : byte
    {
        /// <summary>X, Y.</summary>
        Position,
        Rotation,
        /// <summary>Width, height.</summary>
        Size,
        CornerRadius,
        InnerRadius,
        Opacity,
        /// <summary>R, G, B, A: a solid fill's colour, or a gradient's tint.</summary>
        FillColor,
        FillFeather,
        FillBlur,
        /// <summary>R, G, B, A: a solid stroke's colour, or a gradient's tint.</summary>
        StrokeColor,
        StrokeWidth,
        /// <summary>Start, end, offset.</summary>
        StrokeTrim,
        StrokeDashOffset,
    }

    /// <summary>Where each keyable shape setting sits in a live shape's value array.</summary>
    public static class ShapeChannels
    {
        const int Head = 8, PerFill = 6, PerStroke = 9;

        public static int Count(ShapeProperty p) => p switch
        {
            ShapeProperty.Position or ShapeProperty.Size => 2,
            ShapeProperty.FillColor or ShapeProperty.StrokeColor => 4,
            ShapeProperty.StrokeTrim => 3,
            _ => 1,
        };

        static readonly string[] Names =
        {
            "position", "rotation", "size", "cornerRadius", "innerRadius", "opacity",
            "color", "feather", "blur", "color", "width", "trim", "dashOffset",
        };

        /// <summary>A setting's name as files write it: "size", "fill0.color", "stroke1.trim".</summary>
        public static string Name(ShapeProperty p, int index) =>
            OnFill(p) ? $"fill{index}.{Names[(int)p]}" : OnStroke(p) ? $"stroke{index}.{Names[(int)p]}" : Names[(int)p];

        /// <summary>Reads a setting's name (<see cref="Name"/>).</summary>
        public static bool TryParse(string name, out ShapeProperty p, out int index)
        {
            p = default; index = 0;
            int dot = name.IndexOf('.');
            if (dot < 0)
            {
                for (int i = 0; i <= (int)ShapeProperty.Opacity; i++) if (Names[i] == name) { p = (ShapeProperty)i; return true; }
                return false;
            }
            string owner = name[..dot], prop = name[(dot + 1)..];
            bool fill = owner.StartsWith("fill", StringComparison.Ordinal), stroke = owner.StartsWith("stroke", StringComparison.Ordinal);
            if (!(fill || stroke) || !int.TryParse(owner.AsSpan(fill ? 4 : 6), out index) || index < 0) return false;
            for (int i = (int)ShapeProperty.FillColor; i < Names.Length; i++)
                if (Names[i] == prop && (fill ? OnFill((ShapeProperty)i) : OnStroke((ShapeProperty)i))) { p = (ShapeProperty)i; return true; }
            return false;
        }

        public static bool OnFill(ShapeProperty p) => p is ShapeProperty.FillColor or ShapeProperty.FillFeather or ShapeProperty.FillBlur;
        public static bool OnStroke(ShapeProperty p) => p is >= ShapeProperty.StrokeColor;

        /// <summary>Total values of a shape with these many fills and strokes.</summary>
        public static int Total(ShapeAttachment s) => Head + s.Fills.Count * PerFill + s.Strokes.Count * PerStroke;

        /// <summary>The first value of <paramref name="p"/> (of fill or stroke <paramref name="index"/>), or -1 when the shape has no such fill or stroke.</summary>
        public static int Start(ShapeAttachment s, ShapeProperty p, int index)
        {
            switch (p)
            {
                case ShapeProperty.Position: return 0;
                case ShapeProperty.Rotation: return 2;
                case ShapeProperty.Size: return 3;
                case ShapeProperty.CornerRadius: return 5;
                case ShapeProperty.InnerRadius: return 6;
                case ShapeProperty.Opacity: return 7;
            }
            if (OnFill(p))
            {
                if ((uint)index >= (uint)s.Fills.Count) return -1;
                return Head + index * PerFill + (p == ShapeProperty.FillColor ? 0 : p == ShapeProperty.FillFeather ? 4 : 5);
            }
            if ((uint)index >= (uint)s.Strokes.Count) return -1;
            return Head + s.Fills.Count * PerFill + index * PerStroke
                   + p switch { ShapeProperty.StrokeColor => 0, ShapeProperty.StrokeWidth => 4, ShapeProperty.StrokeTrim => 5, _ => 8 };
        }

        /// <summary>True for values that only change colours (no new triangles needed).</summary>
        internal static bool IsColor(ShapeAttachment s, int channel)
        {
            if (channel < Head) return channel == 7;
            int c = channel - Head;
            if (c < s.Fills.Count * PerFill) return c % PerFill < 4;
            return (c - s.Fills.Count * PerFill) % PerStroke < 4;
        }

        /// <summary>Reads every keyable value of <paramref name="s"/> into <paramref name="v"/>.</summary>
        public static void Read(ShapeAttachment s, Span<float> v)
        {
            v[0] = s.X; v[1] = s.Y; v[2] = s.Rotation; v[3] = s.Width; v[4] = s.Height; v[5] = s.CornerRadius; v[6] = s.InnerRadius; v[7] = s.Opacity;
            int o = Head;
            for (int i = 0; i < s.Fills.Count; i++, o += PerFill)
            {
                var f = s.Fills[i];
                var c = PaintColor(f.Paint);
                v[o] = c.R; v[o + 1] = c.G; v[o + 2] = c.B; v[o + 3] = c.A; v[o + 4] = f.Feather; v[o + 5] = f.Blur;
            }
            for (int i = 0; i < s.Strokes.Count; i++, o += PerStroke)
            {
                var t = s.Strokes[i];
                var c = PaintColor(t.Paint);
                v[o] = c.R; v[o + 1] = c.G; v[o + 2] = c.B; v[o + 3] = c.A; v[o + 4] = t.Width;
                v[o + 5] = t.TrimStart; v[o + 6] = t.TrimEnd; v[o + 7] = t.TrimOffset; v[o + 8] = t.DashOffset;
            }
        }

        /// <summary>Writes <paramref name="v"/> into <paramref name="s"/> (the inverse of <see cref="Read"/>).</summary>
        internal static void Write(ShapeAttachment s, ReadOnlySpan<float> v)
        {
            s.X = v[0]; s.Y = v[1]; s.Rotation = v[2]; s.Width = v[3]; s.Height = v[4]; s.CornerRadius = v[5]; s.InnerRadius = v[6]; s.Opacity = v[7];
            int o = Head;
            for (int i = 0; i < s.Fills.Count; i++, o += PerFill)
            {
                var f = s.Fills[i];
                SetPaintColor(f.Paint, new Rgba(v[o], v[o + 1], v[o + 2], v[o + 3]));
                f.Feather = MathF.Max(0, v[o + 4]); f.Blur = MathF.Max(0, v[o + 5]);
            }
            for (int i = 0; i < s.Strokes.Count; i++, o += PerStroke)
            {
                var t = s.Strokes[i];
                SetPaintColor(t.Paint, new Rgba(v[o], v[o + 1], v[o + 2], v[o + 3]));
                t.Width = MathF.Max(0, v[o + 4]);
                t.TrimStart = v[o + 5]; t.TrimEnd = v[o + 6]; t.TrimOffset = v[o + 7]; t.DashOffset = v[o + 8];
            }
        }

        static bool Gradient(Paint p) => p.Kind != PaintKind.Solid && p.Stops.Count > 0;
        static Rgba PaintColor(Paint p) => Gradient(p) ? p.Tint : p.Color;
        static void SetPaintColor(Paint p, Rgba c) { if (Gradient(p)) p.Tint = c; else p.Color = c; }
    }

    /// <summary>
    /// One slot's own copy of a shape that keys or bones change (made when first needed, then reused): keys mix into
    /// <see cref="Values"/> and <see cref="KnotOffsets"/>; <see cref="Commit"/> moves them into the copy before it is drawn,
    /// recolouring the cached triangles when only colours changed and building new ones when the outline did.
    /// </summary>
    public sealed class ShapeLive
    {
        public readonly ShapeAttachment Source;
        /// <summary>The copy drawn in place of <see cref="Source"/>.</summary>
        public readonly ShapeAttachment Shape;
        /// <summary>Every keyable value (<see cref="ShapeChannels"/>), mixed by keys; set to <see cref="Setup"/> when no key holds it.</summary>
        public readonly float[] Values;
        internal readonly float[] Setup, Built;
        /// <summary>Offsets for every knot number of the path (all contours one after another), mixed by path keys.</summary>
        public readonly float[] KnotOffsets;
        readonly float[] _knots;          // the knots last written into the copy (all contours one after another)
        bool _offsetsUsed;

        internal ShapeLive(ShapeAttachment source)
        {
            Source = source;
            Shape = source.CopyForLive();
            int n = ShapeChannels.Total(source);
            Setup = new float[n]; Values = new float[n]; Built = new float[n];
            ShapeChannels.Read(source, Setup);
            Setup.CopyTo(Values, 0); Setup.CopyTo(Built, 0);
            int nk = 0;
            for (int i = 0; i < source.Contours.Count; i++) nk += source.Contours[i].Knots.Length;
            KnotOffsets = new float[nk];
            _knots = new float[nk];
            int o = 0;
            for (int i = 0; i < source.Contours.Count; i++) { source.Contours[i].Knots.CopyTo(_knots, o); o += source.Contours[i].Knots.Length; }
        }

        /// <summary>The values of channels [start, start + count) back to the source's.</summary>
        internal void Reset(int start, int count) => Array.Copy(Setup, start, Values, start, count);
        internal void ResetKnots() { Array.Clear(KnotOffsets); }
        internal void ResetAll() { Setup.CopyTo(Values, 0); ResetKnots(); }
        internal void UsedOffsets() => _offsetsUsed = true;

        /// <summary>
        /// The copy with this frame's values (and its path bent by its bones, when weighted): colours alone are repainted
        /// into the cached triangles; a changed outline makes new ones. Call after the skeleton's world transforms.
        /// </summary>
        public ShapeAttachment Commit(SkeletonSlot slot)
        {
            bool outline = false, color = false;
            var v = Values; var b = Built;
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == b[i]) continue;
                if (ShapeChannels.IsColor(Source, i)) color = true; else outline = true;
            }
            if (_offsetsUsed || Source.Weighted) outline |= WriteKnots(slot);
            if (outline || color)
            {
                ShapeChannels.Write(Shape, v);
                v.CopyTo(b, 0);
                if (outline) Shape.Changed(); else Shape.Recolor();
            }
            return Shape;
        }

        /// <summary>Knots = the source's + offsets, bent by bones; written into the copy. True when any changed.</summary>
        bool WriteKnots(SkeletonSlot slot)
        {
            bool changed = false, anyOffset = false;
            int o = 0;
            var bones = slot.Bone.Skeleton.Bones;
            var sb = slot.Bone;
            // the slot bone's inverse: bent points come back into the space the shape is drawn in
            float det = sb.A * sb.D - sb.B * sb.C;
            float inv = MathF.Abs(det) < 1e-12f ? 0 : 1 / det;
            // weights bind the placed outline (after the shape's X, Y, Rotation): bent points go back through the setup
            // placement, so the drawn outline (placed again) lands on them, and position keys still move it
            float pr = -Source.Rotation * M.DegRad, pc = MathF.Cos(pr), ps = MathF.Sin(pr), px = Source.X, py = Source.Y;
            for (int c = 0; c < Source.Contours.Count; c++)
            {
                var src = Source.Contours[c];
                var dst = Shape.Contours[c].Knots;
                int n = src.Knots.Length;
                if (src.Bones == null || src.Weights == null)
                {
                    for (int i = 0; i < n; i++)
                    {
                        float off = KnotOffsets[o + i];
                        if (off != 0) anyOffset = true;
                        float k = src.Knots[i] + off;
                        if (k != _knots[o + i]) { _knots[o + i] = k; dst[i] = k; changed = true; }
                    }
                }
                else
                {
                    int bi = 0, wi = 0;
                    for (int p = 0; p < n / 2; p++)
                    {
                        int count = src.Bones[bi++];
                        float wx = 0, wy = 0;
                        for (int k = 0; k < count; k++, wi += 3)
                        {
                            var bone = bones[src.Bones[bi++]];
                            float x = src.Weights[wi], y = src.Weights[wi + 1], w = src.Weights[wi + 2];
                            wx += (bone.A * x + bone.B * y + bone.WorldX) * w;
                            wy += (bone.C * x + bone.D * y + bone.WorldY) * w;
                        }
                        float dx = wx - sb.WorldX, dy = wy - sb.WorldY;
                        float bx = (sb.D * dx - sb.B * dy) * inv - px, by = (sb.A * dy - sb.C * dx) * inv - py;
                        float lx = pc * bx - ps * by, ly = ps * bx + pc * by;
                        float ox = KnotOffsets[o + p * 2], oy = KnotOffsets[o + p * 2 + 1];
                        if (ox != 0 || oy != 0) anyOffset = true;
                        lx += ox; ly += oy;
                        // a bone's world numbers wobble in the last bit from frame to frame: under a thousandth of a unit is "the same"
                        if (MathF.Abs(lx - _knots[o + p * 2]) > 1e-3f || MathF.Abs(ly - _knots[o + p * 2 + 1]) > 1e-3f)
                        {
                            _knots[o + p * 2] = lx; _knots[o + p * 2 + 1] = ly;
                            dst[p * 2] = lx; dst[p * 2 + 1] = ly;
                            changed = true;
                        }
                    }
                }
                o += n;
            }
            _offsetsUsed = anyOffset;
            return changed;
        }
    }

    /// <summary>
    /// Keys a shape setting (<see cref="ShapeProperty"/>) of one shape in one slot: the values are absolute (a colour key
    /// holds the colour). Applies only while the slot shows that shape; changes the slot's own copy, never the shared shape.
    /// </summary>
    public sealed class ShapeTimeline : CurveTimeline
    {
        public readonly int SlotIndex;
        public readonly ShapeAttachment Attachment;
        public readonly ShapeProperty Property;
        /// <summary>The fill or stroke the setting belongs to (0 for whole-shape settings).</summary>
        public readonly int Index;
        readonly int _start;

        public ShapeTimeline(int keyCount, int slotIndex, ShapeAttachment attachment, ShapeProperty property, int index = 0)
            : base(keyCount, ShapeChannels.Count(property))
        {
            SlotIndex = slotIndex; Attachment = attachment; Property = property;
            Index = ShapeChannels.OnFill(property) || ShapeChannels.OnStroke(property) ? index : 0;
            _start = ShapeChannels.Start(attachment, property, Index);
            if (_start < 0) throw new ArgumentOutOfRangeException(nameof(index), $"shape '{attachment.Name}' has no {(ShapeChannels.OnFill(property) ? "fill" : "stroke")} {index}");
        }

        /// <summary>The property id: slot in the low 20 bits, setting in the next 4, fill / stroke index in the top 8.</summary>
        internal static long ShapeId(int slot, ShapeProperty p, int index) => Id(PropertyKind.Shape, slot | ((int)p << 20) | (index << 24));

        public override IEnumerable<long> PropertyIds { get { yield return ShapeId(SlotIndex, Property, Index); } }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            if (slot.Attachment != Attachment) return;
            var live = slot.LiveFor(Attachment);
            var v = live.Values; var setup = live.Setup;
            for (int ch = 0; ch < Channels; ch++)
            {
                int i = _start + ch;
                float key = ValueAt(time, ch);
                if (mode == MixMode.Add) v[i] += (key - setup[i]) * alpha;
                else v[i] += (key - v[i]) * alpha;
            }
        }

        /// <summary>Back to the shape's own values (the player's reset for a property no key holds any more).</summary>
        internal static void ResetSlot(SkeletonInstance s, int target)
        {
            int slotIndex = target & 0xfffff;
            if ((uint)slotIndex >= (uint)s.Slots.Length) return;
            var slot = s.Slots[slotIndex];
            if (slot.Attachment is not ShapeAttachment shown || slot.FindLive(shown) is not { } live) return;
            var p = (ShapeProperty)((target >> 20) & 0xf);
            int index = (int)((uint)target >> 24);
            int start = ShapeChannels.Start(shown, p, index);
            if (start >= 0) live.Reset(start, ShapeChannels.Count(p));
        }
    }

    /// <summary>
    /// Moves a path's knots (a shape tween): each key holds offsets for every knot number of the shape's contours (6 per
    /// knot: in handle, point, out handle), blended between keys along a curve. Applies only while the slot shows the shape.
    /// </summary>
    public sealed class ShapePathTimeline : Timeline
    {
        public readonly int SlotIndex;
        public readonly ShapeAttachment Attachment;
        /// <summary>Offsets per key; null = none (the path as made).</summary>
        public readonly float[]?[] Offsets;
        public readonly DeformTimeline.ProgressCurve Progress;

        public ShapePathTimeline(int keyCount, int slotIndex, ShapeAttachment attachment) : base(keyCount)
        {
            SlotIndex = slotIndex; Attachment = attachment;
            Offsets = new float[]?[keyCount];
            Progress = new DeformTimeline.ProgressCurve(keyCount);
        }

        /// <summary>How many offsets a key holds: every knot number of every contour.</summary>
        public int Length
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Attachment.Contours.Count; i++) n += Attachment.Contours[i].Knots.Length;
                return n;
            }
        }

        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.ShapePath, SlotIndex); } }

        public void SetKey(int key, float time, float[]? offsets, CurveType curve = CurveType.Linear)
        {
            if (offsets != null && offsets.Length != Length)
                throw new ArgumentException($"shape '{Attachment.Name}' needs {Length} offsets per key, got {offsets.Length}");
            Times[key] = time;
            Offsets[key] = offsets;
            Progress.SetKey(key, time, stackalloc float[] { key }, curve);
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            if (slot.Attachment != Attachment) return;
            var live = slot.LiveFor(Attachment);
            var d = live.KnotOffsets;
            int k = KeyIndex(time);
            float f = k < 0 ? 0 : Progress.ValueAt(time, 0);
            int i0 = Math.Clamp((int)MathF.Floor(f), 0, KeyCount - 1), i1 = Math.Min(i0 + 1, KeyCount - 1);
            float t = Math.Clamp(f - i0, 0f, 1f);
            var a = Offsets[i0]; var b = Offsets[i1];
            for (int i = 0; i < d.Length; i++)
            {
                float va = a?[i] ?? 0f, vb = b?[i] ?? 0f;
                float target = va + (vb - va) * t;
                if (mode == MixMode.Add) d[i] += target * alpha;
                else d[i] += (target - d[i]) * alpha;
            }
            live.UsedOffsets();
        }
    }
}
