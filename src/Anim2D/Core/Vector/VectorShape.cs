using System;
using System.Collections.Generic;

namespace Anim2D
{
    // Vector shapes (design section 10, option A): paths become triangles on the CPU, with a thin soft fringe for smooth
    // edges, gradients as per-vertex colours on finely cut triangles, no stencil and no texture. A shape that does not
    // change is triangulated once in its bone's space and only moved with the bone.

    public enum ShapeKind : byte { Path, Rectangle, Ellipse, Polygon, Star, Triangle }
    public enum FillRule : byte { NonZero, EvenOdd }
    public enum StrokeCap : byte { Butt, Round, Square }
    public enum StrokeJoin : byte { Miter, Round, Bevel }
    /// <summary>Where a closed outline's stroke lies: on it, inside it or outside it.</summary>
    public enum StrokeAlign : byte { Center, Inside, Outside }
    public enum PaintKind : byte { Solid, Linear, Radial }

    public struct GradientStop
    {
        public float Position;
        public Rgba Color;
        public GradientStop(float position, Rgba color) { Position = position; Color = color; }
    }

    /// <summary>
    /// How a fill or stroke is coloured. Solid: <see cref="Color"/>. Linear: from (X0, Y0) to (X1, Y1). Radial: centred at
    /// (X0, Y0), reaching its last stop at the distance to (X1, Y1). Coordinates are in the shape's space.
    /// </summary>
    public sealed class Paint
    {
        public PaintKind Kind;
        public Rgba Color = Rgba.White;
        public float X0, Y0, X1, Y1;
        public readonly List<GradientStop> Stops = new();
        public float Opacity = 1;
        /// <summary>
        /// Multiplies the paint's colours (a gradient's stops too): set by colour keys on a gradient (<see cref="ShapeTimeline"/>);
        /// not saved.
        /// </summary>
        public Rgba Tint = Rgba.White;
        /// <summary>The gradient's row in the ramp texture and the hash of the stops it was made from (-1 = not yet).</summary>
        internal int RampRow = -1, RampKey;

        public static Paint Solid(Rgba c) => new() { Color = c };

        public Rgba At(float x, float y)
        {
            Rgba c;
            if (Kind == PaintKind.Solid || Stops.Count == 0) c = Color;
            else
            {
                float t;
                float dx = X1 - X0, dy = Y1 - Y0, l2 = dx * dx + dy * dy;
                if (Kind == PaintKind.Linear) t = l2 > 1e-12f ? ((x - X0) * dx + (y - Y0) * dy) / l2 : 0;
                else t = l2 > 1e-12f ? MathF.Sqrt(((x - X0) * (x - X0) + (y - Y0) * (y - Y0)) / l2) : 0;
                c = StopAt(t);
            }
            c *= Tint;
            c.A *= Opacity;
            return c;
        }

        Rgba StopAt(float t)
        {
            if (t <= Stops[0].Position) return Stops[0].Color;
            for (int i = 1; i < Stops.Count; i++)
                if (t <= Stops[i].Position)
                {
                    var a = Stops[i - 1]; var b = Stops[i];
                    float f = b.Position - a.Position < 1e-6f ? 1 : (t - a.Position) / (b.Position - a.Position);
                    return new Rgba(a.Color.R + (b.Color.R - a.Color.R) * f, a.Color.G + (b.Color.G - a.Color.G) * f,
                                    a.Color.B + (b.Color.B - a.Color.B) * f, a.Color.A + (b.Color.A - a.Color.A) * f);
                }
            return Stops[^1].Color;
        }

        internal Paint Copy()
        {
            var p = new Paint { Kind = Kind, Color = Color, X0 = X0, Y0 = Y0, X1 = X1, Y1 = Y1, Opacity = Opacity, Tint = Tint };
            p.Stops.AddRange(Stops);
            return p;
        }

        /// <summary>How long the gradient is (its triangles are cut finer than this); 0 for a solid paint.</summary>
        internal float Span => Kind == PaintKind.Solid || Stops.Count < 2 ? 0 : MathF.Sqrt((X1 - X0) * (X1 - X0) + (Y1 - Y0) * (Y1 - Y0));
    }

    public sealed class ShapeFill
    {
        public Paint Paint = Paint.Solid(Rgba.White);
        public FillRule Rule;
        /// <summary>A soft edge this wide (shape units) for glows and shadows; 0 = the one-pixel smooth edge.</summary>
        public float Feather;
        /// <summary>
        /// A blurred edge (shape units, the Gaussian's sigma), as a drawing program's blur: the fill fades from full a
        /// little inside the outline to nothing a little outside it, half way exactly on it. 0 = none.
        /// </summary>
        public float Blur;
        public bool Visible = true;
    }

    public sealed class ShapeStroke
    {
        public Paint Paint = Paint.Solid(Rgba.Black);
        public float Width = 1;
        public StrokeCap Cap;
        public StrokeJoin Join;
        public StrokeAlign Align;
        public float MiterLimit = 4;
        /// <summary>Trim: the part of the outline stroked, start..end as fractions of its length, moved along by offset (wraps).</summary>
        public float TrimStart, TrimEnd = 1, TrimOffset;
        /// <summary>Dashes: lengths on, off, on, off... (shape units); none = solid.</summary>
        public float[] Dashes = Array.Empty<float>();
        public float DashOffset;
        public bool Visible = true;
    }

    /// <summary>A path of cubic Bezier knots: per knot six numbers - in handle x, y, point x, y, out handle x, y.</summary>
    public sealed class ShapeContour
    {
        public bool Closed = true;
        public float[] Knots = Array.Empty<float>();
        public int Count => Knots.Length / 6;
        /// <summary>
        /// Bones bending the path (null = none: the path is rigid on its slot's bone). Three points per knot (in handle,
        /// point, out handle), each stored as a weighted mesh stores a vertex: <see cref="Bones"/> = for each point the
        /// number of bones, then their indices; <see cref="Weights"/> = for each influence x, y in that bone's space and the
        /// weight, of the point as placed (after the shape's X, Y and Rotation) when it was bound. <see cref="Knots"/> keep the
        /// path as it was bound, in the shape's own space (the editor's rest shape).
        /// </summary>
        public int[]? Bones;
        public float[]? Weights;
        public bool Weighted => Bones != null;

        /// <summary>True when <see cref="Bones"/> and <see cref="Weights"/> describe every point (3 per knot) with bones below <paramref name="boneCount"/>.</summary>
        public bool ValidWeights(int boneCount)
        {
            if (Bones == null) return Weights == null;
            if (Weights == null) return false;
            int bi = 0, wi = 0;
            for (int p = 0; p < Knots.Length / 2; p++)
            {
                if (bi >= Bones.Length) return false;
                int n = Bones[bi++];
                if (n < 1 || bi + n > Bones.Length || wi + n * 3 > Weights.Length) return false;
                for (int k = 0; k < n; k++) if ((uint)Bones[bi++] >= (uint)boneCount) return false;
                wi += n * 3;
            }
            return bi == Bones.Length && wi == Weights.Length;
        }

        internal ShapeContour Copy() => new() { Closed = Closed, Knots = (float[])Knots.Clone(), Bones = Bones, Weights = Weights };
    }

    /// <summary>
    /// A vector shape shown in a slot: a rectangle (rounded), ellipse, polygon, star, triangle or pen path, with fills and
    /// strokes. Placed at (X, Y), turned by Rotation, in its bone's space.
    /// </summary>
    public sealed class ShapeAttachment : Attachment
    {
        public ShapeKind Kind;
        public float X, Y, Rotation;
        public float Width = 100, Height = 100, CornerRadius;
        /// <summary>Polygon and star: how many corners or points.</summary>
        public int Sides = 5;
        /// <summary>Star: the inner radius as a fraction of the outer.</summary>
        public float InnerRadius = 0.5f;
        public readonly List<ShapeContour> Contours = new();
        /// <summary>Fills its bone's layout box (plan M10): its middle and size follow the box (a rectangle's corners stay).</summary>
        public bool FitLayout;
        public readonly List<ShapeFill> Fills = new();
        public readonly List<ShapeStroke> Strokes = new();
        public float Opacity = 1;

        public ShapeAttachment(string name) : base(name) { }

        // Triangles for up to eight pixel densities; a density within one step of a cached one reuses it, so props drawn
        // at many sizes in one scene (a crowd, a zoom) are built a few times, not every draw.
        readonly VectorMesh?[] _meshes = new VectorMesh?[8];
        readonly float[] _densities = new float[8];
        readonly int[] _used = new int[8];
        int _useClock;
        int _version;

        /// <summary>The triangles for <paramref name="density"/> (screen pixels per shape unit, already stepped), made when missing.</summary>
        internal VectorMesh MeshFor(float density)
        {
            lock (_meshes) return MeshForLocked(density);   // batch workers may draw the same shape at once
        }

        VectorMesh MeshForLocked(float density)
        {
            if (IsLive) return LiveMeshLocked(density);
            int slot = -1, near = -1;
            float nearRatio = 1.45f;
            for (int i = 0; i < _meshes.Length; i++)
            {
                if (_meshes[i] != null && _densities[i] == density) { _used[i] = ++_useClock; return _meshes[i]!; }
                if (_meshes[i] != null)
                {
                    float r = MathF.Max(_densities[i] / density, density / _densities[i]);
                    if (r < nearRatio) { nearRatio = r; near = i; }
                }
                if (slot < 0 || _meshes[i] == null && _meshes[slot] != null || (_meshes[slot] != null && _meshes[i] != null && _used[i] < _used[slot])) slot = i;
            }
            if (near >= 0) { _used[near] = ++_useClock; return _meshes[near]!; }
            var m = VectorMesh.Build(this, density);
            _meshes[slot] = m; _densities[slot] = density; _used[slot] = ++_useClock;
            return m;
        }

        /// <summary>True when a contour's points follow bones (<see cref="ShapeContour.Bones"/>): drawn through a slot's live copy.</summary>
        /// <remarks>Kept until <see cref="Changed"/>: call it after giving a contour bones.</remarks>
        public bool Weighted
        {
            get
            {
                if (_weightedVersion == _version) return _weighted;
                _weighted = false;
                for (int i = 0; i < Contours.Count; i++) _weighted |= Contours[i].Weighted;
                _weightedVersion = _version;
                return _weighted;
            }
        }
        bool _weighted;
        int _weightedVersion = -1;

        /// <summary>
        /// A copy that keys and bones change for one slot (<see cref="ShapeLive"/>): its own contours, fills, strokes and
        /// paints; bone weights are shared. Its meshes keep what a recolour needs.
        /// </summary>
        internal ShapeAttachment CopyForLive()
        {
            var c = new ShapeAttachment(Name)
            {
                Kind = Kind, X = X, Y = Y, Rotation = Rotation, Width = Width, Height = Height, CornerRadius = CornerRadius,
                Sides = Sides, InnerRadius = InnerRadius, Opacity = Opacity, IsLive = true,
            };
            for (int i = 0; i < Contours.Count; i++) c.Contours.Add(Contours[i].Copy());
            for (int i = 0; i < Fills.Count; i++)
            {
                var f = Fills[i];
                c.Fills.Add(new ShapeFill { Paint = f.Paint.Copy(), Rule = f.Rule, Feather = f.Feather, Blur = f.Blur, Visible = f.Visible });
            }
            for (int i = 0; i < Strokes.Count; i++)
            {
                var t = Strokes[i];
                c.Strokes.Add(new ShapeStroke
                {
                    Paint = t.Paint.Copy(), Width = t.Width, Cap = t.Cap, Join = t.Join, Align = t.Align, MiterLimit = t.MiterLimit,
                    TrimStart = t.TrimStart, TrimEnd = t.TrimEnd, TrimOffset = t.TrimOffset, Dashes = t.Dashes, DashOffset = t.DashOffset,
                    Visible = t.Visible,
                });
            }
            return c;
        }

        /// <summary>A slot's live copy (keys or bones change it every frame): never kept in static GPU blocks.</summary>
        internal bool IsLive { get; private init; }

        /// <summary>
        /// New colours for the cached triangles (fill / stroke colours, opacities, tints changed; nothing else): no new
        /// triangles, nothing allocated.
        /// </summary>
        internal void Recolor()
        {
            lock (_meshes)
                for (int i = 0; i < _meshes.Length; i++) _meshes[i]?.Recolor(this);
        }

        // A live copy keeps its meshes when it changes and builds them again in place (nothing new allocated per frame).
        readonly bool[] _stale = new bool[8];

        VectorMesh LiveMeshLocked(float density)
        {
            int slot = -1, near = -1;
            float nearRatio = 1.45f;
            for (int i = 0; i < _meshes.Length; i++)
            {
                if (_meshes[i] == null) { if (slot < 0) slot = i; continue; }
                float r = MathF.Max(_densities[i] / density, density / _densities[i]);
                if (r < nearRatio) { nearRatio = r; near = i; }
            }
            if (near >= 0)
            {
                if (_stale[near]) { _meshes[near]!.Rebuild(this, _densities[near]); _stale[near] = false; }
                _used[near] = ++_useClock;
                return _meshes[near]!;
            }
            if (slot < 0)
            {
                // all eight in use: the least recently used one is built again for this density
                slot = 0;
                for (int i = 1; i < _meshes.Length; i++) if (_used[i] < _used[slot]) slot = i;
                _meshes[slot]!.Rebuild(this, density);
            }
            else _meshes[slot] = VectorMesh.Build(this, density);
            _densities[slot] = density; _used[slot] = ++_useClock; _stale[slot] = false;
            return _meshes[slot]!;
        }

        // The outline written into contours kept on the shape (primitives and placed copies), under the mesh lock.
        readonly List<ShapeContour> _outlineBuf = new();
        readonly List<ShapeContour> _placedBuf = new();
        readonly ShapeContour _primitive = new();
        readonly List<float> _knotBuf = new();

        /// <summary>
        /// The outline into <paramref name="list"/> (cleared first), reusing contours this shape keeps: the result is only
        /// good until the next call, and only under the mesh lock (<see cref="MeshFor"/>).
        /// </summary>
        internal void OutlineInto(List<ShapeContour> list)
        {
            OutlinePlaced(list);
            if (Effect != null) ApplyEffect(list);
        }

        /// <summary>A path effect script changing this outline (set on a slot's live copy: plan M11).</summary>
        internal PathEffectScript? Effect;
        readonly List<ShapeContour> _effectBuf = new();
        PathWriter? _writer;

        void ApplyEffect(List<ShapeContour> list)
        {
            _writer ??= new PathWriter();
            while (_effectBuf.Count < list.Count) _effectBuf.Add(new ShapeContour());
            for (int c = 0; c < list.Count; c++)
            {
                var src = list[c];
                _writer.Begin(src.Closed);
                Effect!.Apply(src.Knots, src.Closed, _writer);
                var dst = _effectBuf[c];
                var k = _writer.Knots;
                if (dst.Knots.Length != k.Count) dst.Knots = new float[k.Count];
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(k).CopyTo(dst.Knots);
                dst.Closed = _writer.Closed;
                list[c] = dst;
            }
        }

        /// <summary>A shape drawn by a script (plan M11): built again in place when it changes.</summary>
        internal static ShapeAttachment ForScript(string name) => new(name) { IsLive = true, Kind = ShapeKind.Path };

        void OutlinePlaced(List<ShapeContour> list)
        {
            list.Clear();
            if (Kind == ShapeKind.Path) { for (int i = 0; i < Contours.Count; i++) list.Add(Contours[i]); }
            else
            {
                _knotBuf.Clear();
                switch (Kind)
                {
                    case ShapeKind.Rectangle: Paths.Rectangle(_knotBuf, Width, Height, CornerRadius); break;
                    case ShapeKind.Ellipse: Paths.Ellipse(_knotBuf, Width / 2, Height / 2); break;
                    case ShapeKind.Triangle:
                        Paths.Polygon(_knotBuf, stackalloc float[] { 0f, Height / 2, Width / 2, -Height / 2, -Width / 2, -Height / 2 }); break;
                    case ShapeKind.Polygon: Paths.Regular(_knotBuf, Math.Max(3, Sides), Width / 2, Height / 2, 1); break;
                    case ShapeKind.Star: Paths.Regular(_knotBuf, Math.Max(3, Sides), Width / 2, Height / 2, InnerRadius); break;
                }
                if (_primitive.Knots.Length != _knotBuf.Count) _primitive.Knots = new float[_knotBuf.Count];
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_knotBuf).CopyTo(_primitive.Knots);
                _primitive.Closed = true;
                list.Add(_primitive);
            }
            if (X == 0 && Y == 0 && Rotation == 0) return;
            float r = Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            while (_placedBuf.Count < list.Count) _placedBuf.Add(new ShapeContour());
            for (int c = 0; c < list.Count; c++)
            {
                var src = list[c]; var dst = _placedBuf[c];
                if (dst.Knots.Length != src.Knots.Length) dst.Knots = new float[src.Knots.Length];
                var k = dst.Knots;
                for (int i = 0; i < k.Length; i += 2)
                {
                    float x = src.Knots[i], y = src.Knots[i + 1];
                    k[i] = cos * x - sin * y + X; k[i + 1] = sin * x + cos * y + Y;
                }
                dst.Closed = src.Closed;
                list[c] = dst;
            }
        }

        /// <summary>Scales everything (a load-time scale): sizes, places, knots, stroke widths, paints, feathers, dashes.</summary>
        public void Scale(float s)
        {
            X *= s; Y *= s; Width *= s; Height *= s; CornerRadius *= s;
            foreach (var c in Contours)
            {
                for (int i = 0; i < c.Knots.Length; i++) c.Knots[i] *= s;
                if (c.Weights != null) for (int i = 0; i < c.Weights.Length; i += 3) { c.Weights[i] *= s; c.Weights[i + 1] *= s; }
            }
            static void P(Paint p, float s) { p.X0 *= s; p.Y0 *= s; p.X1 *= s; p.Y1 *= s; }
            foreach (var f in Fills) { f.Feather *= s; f.Blur *= s; P(f.Paint, s); }
            foreach (var t in Strokes) { t.Width *= s; t.DashOffset *= s; for (int i = 0; i < t.Dashes.Length; i++) t.Dashes[i] *= s; P(t.Paint, s); }
            Changed();
        }

        /// <summary>Call after changing the shape's settings: its triangles are made again on the next draw.</summary>
        public void Changed()
        {
            _version++;
            if (IsLive) { lock (_meshes) Array.Fill(_stale, true); return; }    // kept: built again in place when next drawn
            Array.Clear(_meshes);
            lock (ClipCuts) ClipCuts.Clear();
        }
        internal int Version => _version;

        System.Numerics.Vector4 _box;
        int _boxVersion = -1;

        /// <summary>
        /// The shape cut by a clip that stays put relative to it, in the shape's bone space: made once, kept while the clip
        /// keeps the same place relative to the bone (<see cref="DrawList.StaticShapes"/>). Shared by every skeleton.
        /// </summary>
        internal sealed class ClipCut
        {
            public VectorMesh Source = null!;
            public ClipAttachment Clip = null!;
            public float A, B, C, D, X, Y;
            public VectorMesh Result = null!;
        }
        internal readonly List<ClipCut> ClipCuts = new();

        /// <summary>
        /// The box the shape covers in its bone's space (min x, min y, max x, max y): the outline's knots, widened by half
        /// the widest stroke and a blur's reach. Kept until <see cref="Changed"/>.
        /// </summary>
        public System.Numerics.Vector4 Box
        {
            get
            {
                if (_boxVersion == _version) return _box;
                lock (_meshes)
                {
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    OutlineInto(_outlineBuf);
                    for (int ci = 0; ci < _outlineBuf.Count; ci++)
                    {
                        var c = _outlineBuf[ci];
                        for (int i = 0; i + 1 < c.Knots.Length; i += 2)
                        {
                            x0 = MathF.Min(x0, c.Knots[i]); x1 = MathF.Max(x1, c.Knots[i]);
                            y0 = MathF.Min(y0, c.Knots[i + 1]); y1 = MathF.Max(y1, c.Knots[i + 1]);
                        }
                    }
                    float pad = 0;
                    for (int i = 0; i < Strokes.Count; i++) { var t = Strokes[i]; if (t.Visible) pad = MathF.Max(pad, t.Width / 2 * t.MiterLimit); }
                    for (int i = 0; i < Fills.Count; i++) { var f = Fills[i]; if (f.Visible) pad = MathF.Max(pad, MathF.Max(f.Feather, 2 * f.Blur)); }
                    _box = x0 <= x1 ? new System.Numerics.Vector4(x0 - pad, y0 - pad, x1 + pad, y1 + pad) : default;
                    _boxVersion = _version;
                    return _box;
                }
            }
        }

        /// <summary>The outline as contours of knots in the shape's bone space (primitives are made here).</summary>
        public List<ShapeContour> Outline()
        {
            var list = new List<ShapeContour>();
            switch (Kind)
            {
                case ShapeKind.Path: foreach (var c in Contours) list.Add(c); break;
                case ShapeKind.Rectangle: list.Add(Paths.Rectangle(Width, Height, CornerRadius)); break;
                case ShapeKind.Ellipse: list.Add(Paths.Ellipse(Width / 2, Height / 2)); break;
                case ShapeKind.Triangle: list.Add(Paths.Polygon(new[] { 0f, Height / 2, Width / 2, -Height / 2, -Width / 2, -Height / 2 })); break;
                case ShapeKind.Polygon: list.Add(Paths.Regular(Math.Max(3, Sides), Width / 2, Height / 2, 1)); break;
                case ShapeKind.Star: list.Add(Paths.Regular(Math.Max(3, Sides), Width / 2, Height / 2, InnerRadius)); break;
            }
            if (X == 0 && Y == 0 && Rotation == 0) return list;
            float r = Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            var placed = new List<ShapeContour>(list.Count);
            foreach (var c in list)
            {
                var k = new float[c.Knots.Length];
                for (int i = 0; i < k.Length; i += 2)
                {
                    float x = c.Knots[i], y = c.Knots[i + 1];
                    k[i] = cos * x - sin * y + X; k[i + 1] = sin * x + cos * y + Y;
                }
                placed.Add(new ShapeContour { Closed = c.Closed, Knots = k });
            }
            return placed;
        }
    }

    /// <summary>Knots for the primitive shapes (centred on 0, 0).</summary>
    public static class Paths
    {
        const float Kappa = 0.5522848f;   // a quarter circle as one cubic

        static void Knot(List<float> k, float ix, float iy, float x, float y, float ox, float oy) { k.Add(ix); k.Add(iy); k.Add(x); k.Add(y); k.Add(ox); k.Add(oy); }

        static ShapeContour Of(List<float> k) => new() { Closed = true, Knots = k.ToArray() };

        public static ShapeContour Polygon(float[] points) { var k = new List<float>(); Polygon(k, points); return Of(k); }
        public static ShapeContour Ellipse(float rx, float ry) { var k = new List<float>(); Ellipse(k, rx, ry); return Of(k); }
        public static ShapeContour Rectangle(float w, float h, float radius) { var k = new List<float>(); Rectangle(k, w, h, radius); return Of(k); }
        public static ShapeContour Regular(int points, float rx, float ry, float inner) { var k = new List<float>(); Regular(k, points, rx, ry, inner); return Of(k); }

        /// <summary>A polygon's knots (corners, no curves) added to <paramref name="k"/>.</summary>
        public static void Polygon(List<float> k, ReadOnlySpan<float> points)
        {
            for (int i = 0; i < points.Length; i += 2) Knot(k, points[i], points[i + 1], points[i], points[i + 1], points[i], points[i + 1]);
        }

        public static void Ellipse(List<float> k, float rx, float ry)
        {
            // counter-clockwise in y-up, as every primitive turns: from the left, then the bottom, the right, the top
            Knot(k, -rx, ry * Kappa, -rx, 0, -rx, -ry * Kappa);
            Knot(k, -rx * Kappa, -ry, 0, -ry, rx * Kappa, -ry);
            Knot(k, rx, -ry * Kappa, rx, 0, rx, ry * Kappa);
            Knot(k, rx * Kappa, ry, 0, ry, -rx * Kappa, ry);
        }

        public static void Rectangle(List<float> k, float w, float h, float radius)
        {
            float hw = w / 2, hh = h / 2;
            float r = Math.Clamp(radius, 0, MathF.Min(hw, hh));
            if (r <= 0) { Polygon(k, stackalloc float[] { -hw, -hh, hw, -hh, hw, hh, -hw, hh }); return; }
            float c = r * Kappa;
            // counter-clockwise from the bottom edge (y-up): each corner is two knots joined by a quarter circle
            Knot(k, -hw + r - c, -hh, -hw + r, -hh, -hw + r, -hh);
            Knot(k, hw - r, -hh, hw - r, -hh, hw - r + c, -hh);
            Knot(k, hw, -hh + r - c, hw, -hh + r, hw, -hh + r);
            Knot(k, hw, hh - r, hw, hh - r, hw, hh - r + c);
            Knot(k, hw - r + c, hh, hw - r, hh, hw - r, hh);
            Knot(k, -hw + r, hh, -hw + r, hh, -hw + r - c, hh);
            Knot(k, -hw, hh - r + c, -hw, hh - r, -hw, hh - r);
            Knot(k, -hw, -hh + r, -hw, -hh + r, -hw, -hh + r - c);
        }

        /// <summary>A regular polygon (inner = 1) or a star (inner = the inner radius as a fraction), first point straight up.</summary>
        public static void Regular(List<float> k, int points, float rx, float ry, float inner)
        {
            bool star = inner < 0.999f;
            int n = star ? points * 2 : points;
            for (int i = 0; i < n; i++)
            {
                float a = MathF.PI / 2 + i * MathF.Tau / n;
                float f = star && i % 2 == 1 ? inner : 1;
                float x = MathF.Cos(a) * rx * f, y = MathF.Sin(a) * ry * f;
                Knot(k, x, y, x, y, x, y);
            }
        }

        public static ShapeContour Reverse(ShapeContour c)
        {
            int n = c.Count;
            var k = new float[c.Knots.Length];
            for (int i = 0; i < n; i++)
            {
                int s = (n - 1 - i) * 6, d = i * 6;
                k[d] = c.Knots[s + 4]; k[d + 1] = c.Knots[s + 5];       // in handle = the old out handle
                k[d + 2] = c.Knots[s + 2]; k[d + 3] = c.Knots[s + 3];
                k[d + 4] = c.Knots[s]; k[d + 5] = c.Knots[s + 1];
            }
            return new ShapeContour { Closed = c.Closed, Knots = k };
        }
    }
}
