using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// What a node script draws with (plan M11): paths filled or stroked with paints (solid, linear and radial gradients),
    /// images, meshes, and text measuring. Everything is in the script's bone space (y up) and goes into the same draw list
    /// as the rest of the skeleton. A path stays until <see cref="BeginPath"/>, so it can be filled and then stroked.
    /// Drawing the same things frame after frame allocates nothing (the shapes are kept and built again only when changed).
    /// </summary>
    public sealed class ScriptCanvas
    {
        readonly DrawList _list;
        internal SkeletonInstance Skeleton = null!;
        internal SkeletonSlot Slot = null!;
        internal NodeScript Script = null!;
        internal Rgba Tint;
        internal bool Clipping;
        internal int Used;                      // shapes of the script used this draw

        readonly List<float> _knots = new();
        readonly List<(int Start, int Count, bool Closed)> _contours = new();
        readonly List<float> _tmp = new();

        internal ScriptCanvas(DrawList list) { _list = list; }

        // ── the path ──

        public ScriptCanvas BeginPath() { _knots.Clear(); _contours.Clear(); return this; }

        public ScriptCanvas MoveTo(float x, float y)
        {
            _contours.Add((_knots.Count / 6, 0, false));
            AddKnot(x, y, x, y, x, y);
            return this;
        }

        public ScriptCanvas LineTo(float x, float y)
        {
            if (_contours.Count == 0) return MoveTo(x, y);
            AddKnot(x, y, x, y, x, y);
            return this;
        }

        /// <summary>A cubic curve from the last point through handles (c1x, c1y), (c2x, c2y) to (x, y).</summary>
        public ScriptCanvas CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
        {
            if (_contours.Count == 0) MoveTo(c1x, c1y);
            int last = _knots.Count - 6;
            _knots[last + 4] = c1x; _knots[last + 5] = c1y;           // the previous knot's out handle
            AddKnot(c2x, c2y, x, y, x, y);
            return this;
        }

        public ScriptCanvas Close()
        {
            if (_contours.Count == 0) return this;
            var c = _contours[^1];
            _contours[^1] = (c.Start, c.Count, true);
            return this;
        }

        /// <summary>A rectangle from (x, y) (its lower left: y up), corners rounded by <paramref name="radius"/>.</summary>
        public ScriptCanvas Rect(float x, float y, float width, float height, float radius = 0)
        {
            _tmp.Clear();
            Paths.Rectangle(_tmp, width, height, radius);
            return Contour(x + width / 2, y + height / 2);
        }

        public ScriptCanvas Ellipse(float cx, float cy, float rx, float ry)
        {
            _tmp.Clear();
            Paths.Ellipse(_tmp, rx, ry);
            return Contour(cx, cy);
        }

        public ScriptCanvas Circle(float cx, float cy, float r) => Ellipse(cx, cy, r, r);

        ScriptCanvas Contour(float dx, float dy)
        {
            _contours.Add((_knots.Count / 6, _tmp.Count / 6, true));
            for (int i = 0; i < _tmp.Count; i += 2) { _knots.Add(_tmp[i] + dx); _knots.Add(_tmp[i + 1] + dy); }
            return this;
        }

        void AddKnot(float ix, float iy, float x, float y, float ox, float oy)
        {
            _knots.Add(ix); _knots.Add(iy); _knots.Add(x); _knots.Add(y); _knots.Add(ox); _knots.Add(oy);
            var c = _contours[^1];
            _contours[^1] = (c.Start, c.Count + 1, c.Closed);
        }

        // ── painting ──

        public void Fill(Rgba color) { _solid.Color = color; Fill(_solid); }
        readonly Paint _solid = new();

        /// <summary>Fills the path with <paramref name="paint"/> (its gradient ends in bone space).</summary>
        public void Fill(Paint paint) => Paint(paint, fill: true, 0, StrokeCap.Butt, StrokeJoin.Miter);

        public void Stroke(Rgba color, float width, StrokeCap cap = StrokeCap.Round, StrokeJoin join = StrokeJoin.Round)
        {
            _solid.Color = color;
            Paint(_solid, fill: false, width, cap, join);
        }

        public void Stroke(Paint paint, float width, StrokeCap cap = StrokeCap.Round, StrokeJoin join = StrokeJoin.Round) =>
            Paint(paint, fill: false, width, cap, join);

        void Paint(Paint paint, bool fill, float width, StrokeCap cap, StrokeJoin join)
        {
            if (_contours.Count == 0) return;
            var shapes = Script.CanvasShapes ??= new List<CanvasShape>();
            if (Used == shapes.Count) shapes.Add(new CanvasShape());
            var cs = shapes[Used++];
            var shape = cs.Shape;
            // the path into the shape's contours (their arrays kept while the sizes stay)
            while (shape.Contours.Count < _contours.Count) shape.Contours.Add(new ShapeContour());
            while (shape.Contours.Count > _contours.Count) shape.Contours.RemoveAt(shape.Contours.Count - 1);
            ulong h = 1469598103934665603UL;
            for (int c = 0; c < _contours.Count; c++)
            {
                var (start, count, closed) = _contours[c];
                var dst = shape.Contours[c];
                if (dst.Knots.Length != count * 6) dst.Knots = new float[count * 6];
                for (int i = 0; i < count * 6; i++) { float v = _knots[start * 6 + i]; dst.Knots[i] = v; h = Mix(h, v); }
                dst.Closed = closed; h = Mix(h, closed ? 1 : 0);
            }
            // one fill or one stroke, the paint copied in
            Paint target;
            if (fill)
            {
                if (shape.Strokes.Count > 0) shape.Strokes.Clear();
                if (shape.Fills.Count == 0) shape.Fills.Add(new ShapeFill());
                target = shape.Fills[0].Paint;
            }
            else
            {
                if (shape.Fills.Count > 0) shape.Fills.Clear();
                if (shape.Strokes.Count == 0) shape.Strokes.Add(new ShapeStroke());
                var st = shape.Strokes[0];
                st.Width = width; st.Cap = cap; st.Join = join;
                target = st.Paint;
            }
            target.Kind = paint.Kind; target.Color = paint.Color; target.Opacity = paint.Opacity; target.Tint = paint.Tint;
            target.X0 = paint.X0; target.Y0 = paint.Y0; target.X1 = paint.X1; target.Y1 = paint.Y1;
            target.Stops.Clear();
            for (int i = 0; i < paint.Stops.Count; i++) { target.Stops.Add(paint.Stops[i]); h = Mix(h, paint.Stops[i].Position); h = Mix(h, paint.Stops[i].Color.R + paint.Stops[i].Color.G * 3 + paint.Stops[i].Color.B * 7 + paint.Stops[i].Color.A * 11); }
            h = Mix(h, (float)paint.Kind); h = Mix(h, paint.Color.R); h = Mix(h, paint.Color.G); h = Mix(h, paint.Color.B); h = Mix(h, paint.Color.A);
            h = Mix(h, paint.Opacity); h = Mix(h, paint.X0); h = Mix(h, paint.Y0); h = Mix(h, paint.X1); h = Mix(h, paint.Y1);
            h = Mix(h, fill ? -1 : width); h = Mix(h, (float)cap); h = Mix(h, (float)join);
            if (h != cs.Hash) { cs.Hash = h; shape.Changed(); }
            _list.AddScriptShape(shape, Slot, Tint, Clipping);
        }

        static ulong Mix(ulong h, float v) => (h ^ (ulong)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;

        // ── images and meshes ──

        /// <summary>An image region in the rectangle from (x, y) (lower left), tinted.</summary>
        public void Image(TextureRegion region, float x, float y, float width, float height) => Image(region, x, y, width, height, Rgba.White);

        public void Image(TextureRegion region, float x, float y, float width, float height, Rgba tint)
        {
            Span<float> pos = stackalloc float[8];
            Span<float> uv = stackalloc float[8];
            pos[0] = x; pos[1] = y; pos[2] = x + width; pos[3] = y; pos[4] = x + width; pos[5] = y + height; pos[6] = x; pos[7] = y + height;
            float pw = Math.Max(1, region.Page.Width), ph = Math.Max(1, region.Page.Height);
            float u0 = region.X / pw, v0 = region.Y / ph, u1 = (region.X + region.W) / pw, v1 = (region.Y + region.H) / ph;
            if (!region.Rotated) { uv[0] = u0; uv[1] = v1; uv[2] = u1; uv[3] = v1; uv[4] = u1; uv[5] = v0; uv[6] = u0; uv[7] = v0; }
            else { uv[0] = u0; uv[1] = v0; uv[2] = u0; uv[3] = v1; uv[4] = u1; uv[5] = v1; uv[6] = u1; uv[7] = v0; }
            _list.AddScriptTriangles(region.Page, Slot, pos, uv, QuadIndices, Tint * tint, Clipping);
        }

        static readonly ushort[] QuadIndices = { 0, 1, 2, 2, 3, 0 };

        /// <summary>Triangles (positions and texture coordinates as x, y pairs, in bone space) from a page, or untextured (null).</summary>
        public void Mesh(TexturePage? page, ReadOnlySpan<float> positions, ReadOnlySpan<float> uvs, ReadOnlySpan<ushort> indices, Rgba color) =>
            _list.AddScriptTriangles(page, Slot, positions, uvs, indices, Tint * color, Clipping);

        // ── text ──

        readonly Dictionary<(string, float, string), TextLive> _measures = new();

        /// <summary>How wide and tall <paramref name="text"/> is at <paramref name="size"/> in one line (a font by name, or the built-in one).</summary>
        public (float Width, float Height) MeasureText(string text, float size, string? font = null)
        {
            var key = (text, size, font ?? "");
            if (!_measures.TryGetValue(key, out var live))
            {
                var t = new TextAttachment("measure") { Text = text, Sizing = TextSizing.AutoWidth };
                t.Styles.Add(new TextStyle { Font = font ?? Fonts.Default, Size = size });
                live = new TextLive(t);
                if (_measures.Count > 256) _measures.Clear();
                _measures[key] = live;
            }
            return live.Measure(Skeleton.Data, float.PositiveInfinity);
        }
    }

    /// <summary>One shape a node script painted (kept on the script, built again only when its path or paint changes).</summary>
    internal sealed class CanvasShape
    {
        public readonly ShapeAttachment Shape = ShapeAttachment.ForScript("script");
        public ulong Hash;
    }
}
