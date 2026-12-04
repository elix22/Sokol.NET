using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>
    /// Gradient stops as rows of one small texture (row 0 is white, for solid paints), so every vector shape draws in the
    /// same run. The GPU samples it per pixel: a linear gradient is exact at any size. Rows are made once per distinct
    /// gradient; the renderer uploads the texture again when <see cref="Version"/> changes.
    /// </summary>
    public static class GradientRamps
    {
        public const int Width = 256, Height = 64;
        public static readonly TexturePage Page = new() { ImagePath = "anim2d-gradients", Width = Width, Height = Height, Premultiplied = true };
        /// <summary>Premultiplied RGBA8, top row first.</summary>
        public static readonly byte[] Pixels = new byte[Width * Height * 4];
        public static int Version { get; private set; } = 1;
        static readonly Dictionary<string, int> _rows = new(StringComparer.Ordinal);
        static int _next = 1;

        static GradientRamps() { Array.Fill(Pixels, (byte)255, 0, Width * 4); }

        public static float WhiteU => 0.5f / Width;
        public static float RowV(int row) => (row + 0.5f) / Height;
        public static float U(float t) => (0.5f + t * (Width - 1)) / Width;

        /// <summary>The row holding a gradient's stops (made now when new; the last row is reused when they run out).</summary>
        static readonly object _lock = new();

        public static int RowOf(Paint p)
        {
            lock (_lock) return RowOfLocked(p);
        }

        /// <summary>
        /// <see cref="RowOf"/>, remembered on the paint while its stops stay the same (checked by a hash: no text made, no
        /// lock taken, when nothing changed).
        /// </summary>
        internal static int CachedRow(Paint p)
        {
            var h = new HashCode();
            var stops = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(p.Stops);
            for (int i = 0; i < stops.Length; i++) { h.Add(stops[i].Position); h.Add(stops[i].Color.R); h.Add(stops[i].Color.G); h.Add(stops[i].Color.B); h.Add(stops[i].Color.A); }
            int key = h.ToHashCode();
            if (p.RampRow >= 0 && p.RampKey == key) return p.RampRow;
            p.RampRow = RowOf(p); p.RampKey = key;
            return p.RampRow;
        }

        static int RowOfLocked(Paint p)
        {
            var key = string.Join(";", p.Stops.ConvertAll(s => $"{s.Position:R},{s.Color.R:R},{s.Color.G:R},{s.Color.B:R},{s.Color.A:R}"));
            if (_rows.TryGetValue(key, out int row)) return row;
            row = Math.Min(_next, Height - 1);
            if (_next < Height) _next++;
            _rows[key] = row;
            var probe = new Paint { Kind = PaintKind.Linear, X1 = 1 };
            probe.Stops.AddRange(p.Stops);
            for (int x = 0; x < Width; x++)
            {
                var c = probe.At(x / (float)(Width - 1), 0);
                int o = (row * Width + x) * 4;
                Pixels[o] = (byte)(Math.Clamp(c.R * c.A, 0, 1) * 255 + 0.5f);
                Pixels[o + 1] = (byte)(Math.Clamp(c.G * c.A, 0, 1) * 255 + 0.5f);
                Pixels[o + 2] = (byte)(Math.Clamp(c.B * c.A, 0, 1) * 255 + 0.5f);
                Pixels[o + 3] = (byte)(Math.Clamp(c.A, 0, 1) * 255 + 0.5f);
            }
            Version++;
            return row;
        }
    }

    /// <summary>A shape's triangles in its bone's space: positions, ramp texture coordinates, straight colours (alpha = coverage × opacity).</summary>
    public sealed class VectorMesh
    {
        public readonly List<float> Positions = new(), Uvs = new();
        public readonly List<Rgba> Colors = new();
        /// <summary>Per vertex: black for solid and linear paints; for a radial gradient (ramp row / 255, 0, 0, 0.5): the shader then reads the texture coordinate as the place in the gradient.</summary>
        public readonly List<Rgba> Darks = new();
        /// <summary>Per piece, relative to the piece's first vertex (see <see cref="Pieces"/>).</summary>
        public readonly List<ushort> Indices = new();
        public int VertexCount => Colors.Count;
        /// <summary>
        /// Vertex and index ranges a renderer draws one at a time: one piece, unless the shape needs more vertices than 16-bit
        /// indices reach (a huge imported drawing), when its parts are built as separate pieces.
        /// </summary>
        public readonly List<(int VertexStart, int VertexCount, int IndexStart, int IndexCount)> Pieces = new();
        /// <summary>The static blocks that start with this mesh (<see cref="StaticBlock.For"/>).</summary>
        internal readonly List<StaticBlock> Blocks = new();
        int _pieceStart;
        /// <summary>
        /// For a live shape (<see cref="ShapeAttachment.IsLive"/>): the vertex range each fill (layer &gt;= 0) or stroke
        /// (layer = -1 - index) painted and its extra cover, and every vertex's coverage, so colours can change alone.
        /// </summary>
        readonly List<(int Start, int End, int Layer, float Cover)> _layers = new();
        readonly List<float> _coverage = new();
        bool _keepCoverage;
        /// <summary>Changes when <see cref="Recolor"/> gives the vertices new colours (a draw list's copy is then stale).</summary>
        internal int Stamp;
        /// <summary>The colours packed once (light and dark), for drawing without a tint: copied, not computed, each frame.</summary>
        internal uint[] PackedLights = Array.Empty<uint>(), PackedDarks = Array.Empty<uint>();

        /// <summary>The mesh's box in its bone's space: min x, min y, max x, max y.</summary>
        public System.Numerics.Vector4 Bounds { get; private set; }

        internal void Pack()
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i + 1 < Positions.Count; i += 2)
            {
                float x = Positions[i], y = Positions[i + 1];
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
            Bounds = x0 <= x1 ? new System.Numerics.Vector4(x0, y0, x1, y1) : default;
            // grown only: a live shape built again keeps its arrays (read the first VertexCount)
            if (PackedLights.Length < VertexCount) { PackedLights = new uint[VertexCount]; PackedDarks = new uint[VertexCount]; }
            for (int i = 0; i < VertexCount; i++) { PackedLights[i] = Colors[i].Pack(); PackedDarks[i] = Darks[i].Pack(); }
        }

        /// <summary>A mesh from clipped vertices (x, y, u, v, light r g b a, dark r a), one piece.</summary>
        internal static VectorMesh FromInterleaved(List<float> v, int stride, List<ushort> indices)
        {
            var m = new VectorMesh();
            int n = v.Count / stride;
            for (int i = 0; i < n; i++)
            {
                int o = i * stride;
                m.Positions.Add(v[o]); m.Positions.Add(v[o + 1]);
                m.Uvs.Add(v[o + 2]); m.Uvs.Add(v[o + 3]);
                m.Colors.Add(new Rgba(v[o + 4], v[o + 5], v[o + 6], v[o + 7]));
                m.Darks.Add(new Rgba(v[o + 8], 0, 0, v[o + 9]));
            }
            m.Indices.AddRange(indices);
            m.Pieces.Add((0, n, 0, indices.Count));
            m.Pack();
            return m;
        }

        int Add(Vector2 p, float coverage)
        {
            Positions.Add(p.X); Positions.Add(p.Y);
            Colors.Add(new Rgba(1, 1, 1, coverage));
            Darks.Add(Rgba.Black);
            Uvs.Add(0); Uvs.Add(0);
            return Colors.Count - 1;
        }

        void Tri(int a, int b, int c) { Indices.Add((ushort)(a - _pieceStart)); Indices.Add((ushort)(b - _pieceStart)); Indices.Add((ushort)(c - _pieceStart)); }

        // ── Building ──

        /// <summary>
        /// Triangles for <paramref name="shape"/> at <paramref name="pixelsPerUnit"/> (shape units to screen pixels): curve
        /// detail and the smooth edge are sized for that. Fills first, then strokes, in their order.
        /// </summary>
        public static VectorMesh Build(ShapeAttachment shape, float pixelsPerUnit)
        {
            var mesh = new VectorMesh();
            mesh.Rebuild(shape, pixelsPerUnit);
            return mesh;
        }

        /// <summary>
        /// This mesh made again for <paramref name="shape"/> in place (a live shape whose keys or bones changed it): the
        /// lists keep their room and the working lists come from a pool, so a steady animation allocates nothing.
        /// </summary>
        internal void Rebuild(ShapeAttachment shape, float pixelsPerUnit)
        {
            float px = 1f / MathF.Max(pixelsPerUnit, 1e-4f);    // one pixel, in shape units
            Positions.Clear(); Uvs.Clear(); Colors.Clear(); Darks.Clear(); Indices.Clear(); Pieces.Clear();
            _layers.Clear(); _coverage.Clear(); _corners.Clear();
            _keepCoverage = shape.IsLive;
            var sc = Scratch.Get();
            sc.Reset();
            shape.OutlineInto(sc.Outline);
            AddPiece(shape, sc.Outline, px, 0);
            Pack();
            Stamp++;
        }

        /// <summary>Working lists for building, one set per thread (batch workers build at once), reused build after build.</summary>
        sealed class Scratch
        {
            [ThreadStatic] static Scratch? _mine;
            public static Scratch Get() => _mine ??= new Scratch();

            public readonly List<ShapeContour> Outline = new();
            readonly List<List<Vector2>> _points = new();
            readonly List<List<(List<Vector2> pts, bool closed)>> _lines = new();
            int _pointsUsed, _linesUsed;
            public readonly List<Edge> Edges = new();
            public readonly List<float> Ys = new();
            public readonly List<(float xm, int edge)> Active = new();
            public readonly List<int> Live = new();
            public readonly Dictionary<(int l, int r), float> Open = new();
            public readonly HashSet<(int l, int r)> Seen = new();
            public readonly List<(int l, int r)> Closing = new();
            public readonly List<int> Index = new();
            public readonly List<(List<Vector2> pts, List<Vector2> nrm)> Normals = new();
            public (float x0, float y0, float x1, float y1)[] Boxes = new (float, float, float, float)[16];
            public int[] Shared = new int[64];
            public int[] Prev = new int[64], Next = new int[64];
            public bool[] Reflex = new bool[64];
            public int[] ReflexList = new int[64];
            public float[] EdgeBoxes = new float[256];
            public readonly Paint Placed = new();

            public void Reset() { _pointsUsed = 0; _linesUsed = 0; }

            /// <summary>An empty list of points, good until the next <see cref="Reset"/>.</summary>
            public List<Vector2> Points()
            {
                if (_pointsUsed == _points.Count) _points.Add(new List<Vector2>());
                var l = _points[_pointsUsed++];
                l.Clear();
                return l;
            }

            public List<(List<Vector2> pts, bool closed)> Lines()
            {
                if (_linesUsed == _lines.Count) _lines.Add(new List<(List<Vector2>, bool)>());
                var l = _lines[_linesUsed++];
                l.Clear();
                return l;
            }
        }

        /// <summary>
        /// Builds <paramref name="outline"/> as a piece; when it needs more vertices than a piece holds, its contours are
        /// split into groups that do not overlap (so no group changes another's fill) and each is built as its own piece;
        /// one contour too big alone is built coarser.
        /// </summary>
        void AddPiece(ShapeAttachment shape, List<ShapeContour> outline, float px, int depth)
        {
            int v0 = VertexCount, i0 = Indices.Count;
            _pieceStart = v0;
            BuildInto(shape, outline, px);
            if (VertexCount - v0 <= DrawList.MaxVerticesPerRun) { Pieces.Add((v0, VertexCount - v0, i0, Indices.Count - i0)); return; }
            Truncate(v0, i0);
            if (depth > 12) throw new InvalidOperationException($"shape '{shape.Name}' needs too many triangles");
            bool trimmed = false;
            for (int si = 0; si < shape.Strokes.Count; si++) { var st = shape.Strokes[si]; trimmed |= st.TrimStart > 0 || st.TrimEnd < 1 || st.TrimOffset != 0; }
            var groups = trimmed ? null : Halves(outline);   // a trim runs along all contours together: kept whole
            if (groups == null) { AddPiece(shape, outline, px * 2, depth + 1); return; }
            AddPiece(shape, groups.Value.a, px, depth + 1);
            AddPiece(shape, groups.Value.b, px, depth + 1);
        }

        void Truncate(int v, int i)
        {
            Positions.RemoveRange(v * 2, Positions.Count - v * 2); Uvs.RemoveRange(v * 2, Uvs.Count - v * 2);
            Colors.RemoveRange(v, Colors.Count - v); Darks.RemoveRange(v, Darks.Count - v);
            Indices.RemoveRange(i, Indices.Count - i);
            _layers.RemoveAll(l => l.Start >= v);
            if (_coverage.Count > v) _coverage.RemoveRange(v, _coverage.Count - v);
        }

        /// <summary>
        /// The contours in two halves of about equal size, keeping contours whose boxes overlap together (a hole stays
        /// with what it cuts); null when they all overlap.
        /// </summary>
        static (List<ShapeContour> a, List<ShapeContour> b)? Halves(List<ShapeContour> outline)
        {
            int n = outline.Count;
            if (n < 2) return null;
            var box = new (float x0, float y0, float x1, float y1)[n];
            for (int i = 0; i < n; i++)
            {
                var k = outline[i].Knots;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int j = 0; j + 1 < k.Length; j += 2) { x0 = MathF.Min(x0, k[j]); x1 = MathF.Max(x1, k[j]); y0 = MathF.Min(y0, k[j + 1]); y1 = MathF.Max(y1, k[j + 1]); }
                box[i] = (x0, y0, x1, y1);
            }
            // groups of overlapping boxes: sweep along x, union what overlaps
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, (p, q) => box[p].x0.CompareTo(box[q].x0));
            var open = new List<int>();
            foreach (int i in order)
            {
                open.RemoveAll(j => box[j].x1 < box[i].x0);
                foreach (int j in open)
                    if (box[j].y0 <= box[i].y1 && box[i].y0 <= box[j].y1) parent[Find(i)] = Find(j);
                open.Add(i);
            }
            var groups = new Dictionary<int, List<ShapeContour>>();
            var firsts = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (!groups.TryGetValue(r, out var g)) { groups[r] = g = new(); firsts.Add(r); }
                g.Add(outline[i]);
            }
            if (groups.Count < 2) return null;
            int total = 0;
            foreach (var c in outline) total += c.Knots.Length;
            var a = new List<ShapeContour>(); var b = new List<ShapeContour>();
            int inA = 0;
            foreach (int r in firsts)
            {
                int size = 0;
                foreach (var c in groups[r]) size += c.Knots.Length;
                if (inA < total / 2 || b.Count == 0 && r == firsts[^1] && a.Count == 0) { a.AddRange(groups[r]); inA += size; }
                else b.AddRange(groups[r]);
            }
            if (b.Count == 0) { b.AddRange(groups[firsts[^1]]); a.RemoveAll(c => b.Contains(c)); }
            return (a, b);
        }

        void BuildInto(ShapeAttachment shape, List<ShapeContour> outline, float px)
        {
            var sc = Scratch.Get();
            var lines = sc.Lines();
            for (int ci = 0; ci < outline.Count; ci++) { var c = outline[ci]; lines.Add((Flatten(c, 0.3f * px, sc.Points()), c.Closed)); }
            for (int fi = 0; fi < shape.Fills.Count; fi++)
            {
                var f = shape.Fills[fi];
                if (!f.Visible) continue;
                int start = VertexCount;
                if (f.Blur > 0) BlurFill(lines, f.Rule, MathF.Max(f.Blur, px / 2));
                else Fill(lines, f.Rule, MathF.Max(px, f.Feather));
                Remember(start, fi, 1);
                Paint(start, Placed(f.Paint, shape), shape.Opacity, px);
            }
            for (int si = 0; si < shape.Strokes.Count; si++)
            {
                var s = shape.Strokes[si];
                // thinner than a quarter pixel at this size: it would add next to nothing (it comes back when zoomed in)
                if (!s.Visible || s.Width < px * 0.25f) continue;
                int start = VertexCount;
                var parts = lines;
                if (s.TrimStart > 0 || s.TrimEnd < 1 || s.TrimOffset != 0) parts = Trim(parts, s.TrimStart, s.TrimEnd, s.TrimOffset, sc);
                if (s.Dashes.Length > 0) parts = Dash(parts, s.Dashes, s.DashOffset, sc);
                float width = s.Width, cover = 1;
                if (width < px) { cover = width / px; width = px; }     // a hairline: one pixel wide, fainter
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    var (pts, closed) = parts[pi];
                    Stroke(pts, closed && parts == lines, width, s, px, lines);
                }
                Remember(start, -1 - si, cover);
                Paint(start, Placed(s.Paint, shape), shape.Opacity * cover, px);
            }
        }

        /// <summary>The paint moved with the shape's place and turn (a gradient's ends); the scratch paint, good until the next call.</summary>
        static Paint Placed(Paint p, ShapeAttachment s)
        {
            if (p.Kind == PaintKind.Solid || (s.X == 0 && s.Y == 0 && s.Rotation == 0)) return p;
            float r = s.Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            var q = Scratch.Get().Placed;
            q.Kind = p.Kind; q.Color = p.Color; q.Opacity = p.Opacity; q.Tint = p.Tint;
            q.X0 = cos * p.X0 - sin * p.Y0 + s.X; q.Y0 = sin * p.X0 + cos * p.Y0 + s.Y;
            q.X1 = cos * p.X1 - sin * p.Y1 + s.X; q.Y1 = sin * p.X1 + cos * p.Y1 + s.Y;
            q.Stops.Clear(); q.Stops.AddRange(p.Stops);
            if (p.Stops.Count > 0) GradientRamps.CachedRow(p);   // kept on the shape's own paint (the scratch one is shared)
            q.RampRow = p.RampRow; q.RampKey = p.RampKey;
            return q;
        }

        /// <summary>Colours (and ramp coordinates) for the vertices from <paramref name="start"/> on; radial gradients are cut finer first.</summary>
        void Paint(int start, Paint paint, float opacity, float px)
        {
            bool gradient = paint.Kind != PaintKind.Solid && paint.Stops.Count > 0;
            int row = gradient ? GradientRamps.CachedRow(paint) : 0;
            float dx = paint.X1 - paint.X0, dy = paint.Y1 - paint.Y0, l2 = MathF.Max(dx * dx + dy * dy, 1e-12f);
            for (int i = start; i < VertexCount; i++)
            {
                float x = Positions[i * 2], y = Positions[i * 2 + 1];
                float coverage = Colors[i].A;
                if (!gradient)
                {
                    var c = paint.Color * paint.Tint;
                    Colors[i] = new Rgba(c.R, c.G, c.B, c.A * paint.Opacity * opacity * coverage);
                    Uvs[i * 2] = GradientRamps.WhiteU; Uvs[i * 2 + 1] = GradientRamps.RowV(0);
                    continue;
                }
                var tn = paint.Tint;
                Colors[i] = new Rgba(tn.R, tn.G, tn.B, tn.A * paint.Opacity * opacity * coverage);
                if (paint.Kind == PaintKind.Linear)
                {
                    float t = ((x - paint.X0) * dx + (y - paint.Y0) * dy) / l2;
                    Uvs[i * 2] = GradientRamps.U(t); Uvs[i * 2 + 1] = GradientRamps.RowV(row);
                }
                else
                {
                    // radial: the point's place in the gradient's own space (its length is the position), worked out per pixel
                    float r = MathF.Sqrt(l2);
                    Uvs[i * 2] = (x - paint.X0) / r; Uvs[i * 2 + 1] = (y - paint.Y0) / r;
                    Darks[i] = new Rgba(row / 255f, 0, 0, 0.5f);
                }
            }
        }

        /// <summary>A live shape's layer: its vertex range and every vertex's coverage, kept before painting.</summary>
        void Remember(int start, int layer, float cover)
        {
            if (!_keepCoverage) return;
            _layers.Add((start, VertexCount, layer, cover));
            for (int i = _coverage.Count; i < start; i++) _coverage.Add(1);
            for (int i = start; i < VertexCount; i++) _coverage.Add(Colors[i].A);
        }

        /// <summary>
        /// New colours from the shape's paints and opacities (positions unchanged): every layer's vertices painted again
        /// from the coverage kept when built, and packed again. Allocates nothing.
        /// </summary>
        internal void Recolor(ShapeAttachment shape)
        {
            if (!_keepCoverage) return;
            var layers = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_layers);
            var colors = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Colors);
            var cov = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_coverage);
            for (int l = 0; l < layers.Length; l++)
            {
                var (start, end, layer, cover) = layers[l];
                var paint = layer >= 0 ? shape.Fills[layer].Paint : shape.Strokes[-1 - layer].Paint;
                float a = paint.Opacity * shape.Opacity * cover;
                bool gradient = paint.Kind != PaintKind.Solid && paint.Stops.Count > 0;
                var c = gradient ? paint.Tint : paint.Color * paint.Tint;
                for (int i = start; i < end; i++)
                {
                    colors[i] = new Rgba(c.R, c.G, c.B, c.A * a * cov[i]);
                    PackedLights[i] = colors[i].Pack();
                }
            }
            Stamp++;
        }

        // ── Flattening ──

        /// <summary>The contour's curves as a polyline, no point farther than <paramref name="tolerance"/> from the curve.</summary>
        public static List<Vector2> Flatten(ShapeContour c, float tolerance) => Flatten(c, tolerance, new List<Vector2>());

        static List<Vector2> Flatten(ShapeContour c, float tolerance, List<Vector2> pts)
        {
            int n = c.Count;
            if (n == 0) return pts;
            var k = c.Knots;
            pts.Add(new Vector2(k[2], k[3]));
            int segments = c.Closed ? n : n - 1;
            for (int i = 0; i < segments; i++)
            {
                int a = i * 6, b = (i + 1) % n * 6;
                var p0 = new Vector2(k[a + 2], k[a + 3]); var p1 = new Vector2(k[a + 4], k[a + 5]);
                var p2 = new Vector2(k[b], k[b + 1]); var p3 = new Vector2(k[b + 2], k[b + 3]);
                if (p1 == p0 && p2 == p3) pts.Add(p3);
                else Cubic(pts, p0, p1, p2, p3, tolerance, 0);
            }
            // closed: drop the repeated first point; both: drop repeats
            for (int i = pts.Count - 1; i > 0; i--) if (Vector2.DistanceSquared(pts[i], pts[i - 1]) < 1e-12f) pts.RemoveAt(i);
            if (c.Closed && pts.Count > 1 && Vector2.DistanceSquared(pts[0], pts[^1]) < 1e-12f) pts.RemoveAt(pts.Count - 1);
            return pts;
        }

        static void Cubic(List<Vector2> pts, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tol, int depth)
        {
            // flat enough when the control points are near the chord (a standard bound)
            var u = 3 * p1 - 2 * p0 - p3; var v = 3 * p2 - p0 - 2 * p3;
            float d = MathF.Max(u.X * u.X, v.X * v.X) + MathF.Max(u.Y * u.Y, v.Y * v.Y);
            if (depth >= 12 || d <= 16 * tol * tol) { pts.Add(p3); return; }
            var p01 = (p0 + p1) / 2; var p12 = (p1 + p2) / 2; var p23 = (p2 + p3) / 2;
            var p012 = (p01 + p12) / 2; var p123 = (p12 + p23) / 2; var m = (p012 + p123) / 2;
            Cubic(pts, p0, p01, p012, m, tol, depth + 1);
            Cubic(pts, m, p123, p23, p3, tol, depth + 1);
        }

        // ── Fill: bands between every vertex and crossing height, filled where the rule says inside ──

        // an edge's x at height y: exactly its end points at its ends, so corners there meet the outline's own points
        struct Edge { public float X0, Y0, X1, Y1; public int Dir; public readonly float At(float y) => y == Y0 ? X0 : y == Y1 ? X1 : X0 + (y - Y0) * (X1 - X0) / (Y1 - Y0); }

        // a band fill's corners: one vertex per place, shared by the trapezoids that meet there and by the smooth edge's
        // inner ring (the outline's points are corners too)
        readonly Dictionary<Vector2, int> _corners = new();

        int Corner(List<Edge> edges, int e, float y)
        {
            var at = new Vector2(edges[e].At(y), y);
            if (_corners.TryGetValue(at, out int v)) return v;
            v = Add(at, 1);
            _corners[at] = v;
            return v;
        }

        void Trapezoid(List<Edge> edges, int l, int r, float ya, float yb)
        {
            if (yb - ya < 1e-7f) return;
            int v0 = Corner(edges, l, ya), v1 = Corner(edges, r, ya);
            int v2 = Corner(edges, r, yb), v3 = Corner(edges, l, yb);
            Tri(v0, v1, v2); Tri(v2, v3, v0);
        }

        void Fill(List<(List<Vector2> pts, bool closed)> lines, FillRule rule, float fringe)
        {
            // Outlines that touch no other outline of the shape (spots, letters, separate parts) are islands: inside each
            // the fill rule makes no difference, so each is filled from its own corners, which its smooth edge shares - far
            // fewer vertices than bands. The rest (holes, crossings) are filled together by bands.
            if (lines.Count > 1)
            {
                var sc = Scratch.Get();
                var rest = sc.Lines();
                var one = sc.Lines();
                if (sc.Boxes.Length < lines.Count) sc.Boxes = new (float, float, float, float)[lines.Count * 2];
                var box = sc.Boxes;
                for (int i = 0; i < lines.Count; i++)
                {
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    var lp = lines[i].pts;
                    for (int qi = 0; qi < lp.Count; qi++) { var q = lp[qi]; x0 = MathF.Min(x0, q.X); x1 = MathF.Max(x1, q.X); y0 = MathF.Min(y0, q.Y); y1 = MathF.Max(y1, q.Y); }
                    box[i] = (x0, y0, x1, y1);
                }
                for (int i = 0; i < lines.Count; i++)
                {
                    var pts = lines[i].pts;
                    bool alone = pts.Count >= 3 && pts.Count <= 4000;
                    for (int j = 0; j < lines.Count && alone; j++)
                        alone = j == i || box[j].x1 < box[i].x0 || box[j].x0 > box[i].x1 || box[j].y1 < box[i].y0 || box[j].y0 > box[i].y1;
                    if (alone && Simple(pts))
                    {
                        one.Clear(); one.Add(lines[i]);
                        int c = VertexCount;
                        EarFill(pts);
                        AddFringe(one, rule, fringe, c);
                    }
                    else rest.Add(lines[i]);
                }
                if (rest.Count == 0) return;
                lines = rest;
            }
            int corners = Inside(lines, rule);
            AddFringe(lines, rule, fringe, corners);
        }

        // A Gaussian's coverage at -2, -1, 0, 1, 2 sigma from the outline (outwards): the blurred edge's rings.
        static readonly float[] BlurAt = { -2, -1, 0, 1, 2 }, BlurCover = { 1, 0.841f, 0.5f, 0.159f, 0 };

        /// <summary>
        /// A blurred fill: the inside up to 2 sigma within the outline, then rings that follow the Gaussian's edge to
        /// 2 sigma outside it. The inward step is kept below half the shape's narrow side, so small shapes stay whole.
        /// </summary>
        void BlurFill(List<(List<Vector2> pts, bool closed)> lines, FillRule rule, float sigma)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int li = 0; li < lines.Count; li++) { var lp = lines[li].pts; for (int qi = 0; qi < lp.Count; qi++) { var p = lp[qi]; x0 = MathF.Min(x0, p.X); x1 = MathF.Max(x1, p.X); y0 = MathF.Min(y0, p.Y); y1 = MathF.Max(y1, p.Y); } }
            float inward = MathF.Min(2 * sigma, MathF.Min(x1 - x0, y1 - y0) * 0.25f);
            var sc = Scratch.Get();
            var inner = sc.Lines();
            var normals = sc.Normals;
            normals.Clear();
            for (int li = 0; li < lines.Count; li++)
            {
                var (pts, closed) = lines[li];
                if (pts.Count < 3) continue;
                float side = OutwardSide(pts, lines, rule);
                int n = pts.Count;
                var nrm = sc.Points();
                for (int i = 0; i < n; i++) nrm.Add(side == 0 ? Vector2.Zero : VertexNormal(pts[(i + n - 1) % n], pts[i], pts[(i + 1) % n]) * side);
                var shrunk = sc.Points();
                for (int i = 0; i < n; i++) shrunk.Add(pts[i] - nrm[i] * inward);
                inner.Add((shrunk, closed));
                if (side != 0) normals.Add((pts, nrm));
            }
            Inside(inner, rule);
            _corners.Clear();
            for (int ni = 0; ni < normals.Count; ni++)
            {
                var (pts, nrm) = normals[ni];
                int n = pts.Count, first = VertexCount;
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < BlurAt.Length; k++)
                    {
                        float d = k == 0 ? -inward : BlurAt[k] * sigma;
                        Add(pts[i] + nrm[i] * d, BlurCover[k]);
                    }
                int rings = BlurAt.Length;
                for (int i = 0; i < n; i++)
                {
                    int a = first + i * rings, b = first + (i + 1) % n * rings;
                    for (int k = 0; k + 1 < rings; k++) { Tri(a + k, a + k + 1, b + k + 1); Tri(b + k + 1, b + k, a + k); }
                }
            }
        }

        /// <summary>
        /// The filled inside, without the smooth edge. Returns the first of the outline's own corner vertices when the
        /// fill is made of them (one simple outline: the smooth edge then shares them), else -1.
        /// </summary>
        int Inside(List<(List<Vector2> pts, bool closed)> lines, FillRule rule)
        {
            // One outline that does not cross itself (most shapes): ear clipping, corners shared - far fewer vertices than
            // bands. Holes and self-crossing outlines take the bands, which follow the fill rule.
            if (lines.Count == 1 && lines[0].pts.Count >= 3 && lines[0].pts.Count <= 4000 && Simple(lines[0].pts))
            {
                int first = VertexCount;
                EarFill(lines[0].pts);
                return first;
            }
            var sc = Scratch.Get();
            var edges = sc.Edges;
            edges.Clear();
            for (int li = 0; li < lines.Count; li++)      // a fill closes open paths too
            {
                var pts = lines[li].pts;
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if (MathF.Abs(a.Y - b.Y) < 1e-9f) continue;
                    edges.Add(a.Y < b.Y ? new Edge { X0 = a.X, Y0 = a.Y, X1 = b.X, Y1 = b.Y, Dir = 1 } : new Edge { X0 = b.X, Y0 = b.Y, X1 = a.X, Y1 = a.Y, Dir = -1 });
                }
            }
            if (edges.Count < 2) return -1;
            var ys = sc.Ys;
            ys.Clear();
            for (int ei = 0; ei < edges.Count; ei++) { ys.Add(edges[ei].Y0); ys.Add(edges[ei].Y1); }
            // Crossings make bands too, so inside a band edges keep their order.
            edges.Sort(ByTop);
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                for (int j = i + 1; j < edges.Count && edges[j].Y0 < e.Y1; j++)
                    if (Cross(e, edges[j], out float y)) ys.Add(y);
            }
            ys.Sort();
            _corners.Clear();
            // A sweep down the bands. Between two neighbouring edges that bound the inside, a region stays open while the
            // same two edges bound it, and becomes one trapezoid when either changes: vertices come from the outline's own
            // corners and crossings, not from every band times every edge.
            var active = sc.Active; var live = sc.Live; var open = sc.Open; var seen = sc.Seen; var closing = sc.Closing;
            active.Clear(); live.Clear(); open.Clear(); seen.Clear(); closing.Clear();
            int nextEdge = 0;
            float prev = float.NaN, last = float.NaN;
            for (int bi = 0; bi + 1 < ys.Count; bi++)
            {
                float ya = ys[bi], yb = ys[bi + 1];
                if (yb - ya < 1e-7f || ya == prev) continue;
                prev = ya;
                float ym = (ya + yb) / 2;
                while (nextEdge < edges.Count && edges[nextEdge].Y0 <= ym) live.Add(nextEdge++);
                int keep = 0;
                for (int li = 0; li < live.Count; li++) if (edges[live[li]].Y1 >= ym) live[keep++] = live[li];
                live.RemoveRange(keep, live.Count - keep);
                active.Clear();
                for (int li = 0; li < live.Count; li++)
                {
                    int i = live[li];
                    var e = edges[i];
                    active.Add((e.X0 + (ym - e.Y0) * (e.X1 - e.X0) / (e.Y1 - e.Y0), i));
                }
                active.Sort(ByX);
                seen.Clear();
                int wind = 0;
                for (int i = 0; i + 1 < active.Count; i++)
                {
                    wind += edges[active[i].edge].Dir;
                    bool inside = rule == FillRule.NonZero ? wind != 0 : (wind & 1) != 0;
                    if (!inside || active[i + 1].xm - active[i].xm < 1e-9f) continue;
                    var key = (active[i].edge, active[i + 1].edge);
                    seen.Add(key);
                    open.TryAdd(key, ya);
                }
                closing.Clear();
                foreach (var kv in open) if (!seen.Contains(kv.Key)) closing.Add(kv.Key);     // a struct enumerator: no garbage
                for (int ci = 0; ci < closing.Count; ci++) { var k = closing[ci]; Trapezoid(edges, k.l, k.r, open[k], ya); open.Remove(k); }
                last = yb;
            }
            foreach (var kv in open) Trapezoid(edges, kv.Key.l, kv.Key.r, kv.Value, last);
            return -1;
        }

        static readonly Comparison<Edge> ByTop = (p, q) => p.Y0.CompareTo(q.Y0);
        static readonly Comparison<(float xm, int edge)> ByX = (p, q) => p.xm.CompareTo(q.xm);

        void AddFringe(List<(List<Vector2> pts, bool closed)> lines, FillRule rule, float fringe, int corners = -1)
        {
            // One simple outline filled from its own corners: the strip's inner side is those corners (shared).
            if (corners >= 0 && lines.Count == 1 && lines[0].pts.Count >= 3)
            {
                var p = lines[0].pts;
                float sd = OutwardSide(p, lines, rule);
                if (sd != 0)
                {
                    int m = p.Count, outer = VertexCount;
                    for (int i = 0; i < m; i++) Add(p[i] + VertexNormal(p[(i + m - 1) % m], p[i], p[(i + 1) % m]) * sd * fringe, 0);
                    for (int i = 0; i < m; i++)
                    {
                        int j = (i + 1) % m;
                        Tri(corners + i, outer + i, outer + j); Tri(outer + j, corners + j, corners + i);
                    }
                    return;
                }
            }
            // The smooth edge: a strip from each outline (coverage 1) outwards (coverage 0).
            for (int li = 0; li < lines.Count; li++)
            {
                var pts = lines[li].pts;
                if (pts.Count < 3) continue;
                float side = OutwardSide(pts, lines, rule);
                if (side == 0) continue;
                int n = pts.Count;
                if (_ring.Length < n * 2) _ring = new int[n * 2];
                for (int i = 0; i < n; i++)
                {
                    var nrm = VertexNormal(pts[(i + n - 1) % n], pts[i], pts[(i + 1) % n]) * side;
                    // the inner point: the fill's corner already there (bands), or a new one
                    _ring[i * 2] = _corners.TryGetValue(pts[i], out int c) ? c : Add(pts[i], 1);
                    _ring[i * 2 + 1] = Add(pts[i] + nrm * fringe, 0);
                }
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    int a = _ring[i * 2], ao = _ring[i * 2 + 1], b = _ring[j * 2], bo = _ring[j * 2 + 1];
                    Tri(a, ao, bo); Tri(bo, b, a);
                }
            }
            _corners.Clear();
        }

        int[] _ring = new int[64];

        /// <summary>No two edges of the closed outline cross (neighbours share a corner and are not tested).</summary>
        static bool Simple(List<Vector2> list)
        {
            // every pair of edges that are not neighbours, boxes first (worked out once per edge)
            var p = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
            int n = p.Length;
            var sc = Scratch.Get();
            if (sc.EdgeBoxes.Length < n * 4) sc.EdgeBoxes = new float[n * 8];
            var box = sc.EdgeBoxes;
            for (int i = 0; i < n; i++)
            {
                var a = p[i]; var b = p[i + 1 == n ? 0 : i + 1];
                box[i * 4] = MathF.Min(a.X, b.X); box[i * 4 + 1] = MathF.Max(a.X, b.X);
                box[i * 4 + 2] = MathF.Min(a.Y, b.Y); box[i * 4 + 3] = MathF.Max(a.Y, b.Y);
            }
            for (int i = 0; i < n; i++)
            {
                float minX = box[i * 4], maxX = box[i * 4 + 1], minY = box[i * 4 + 2], maxY = box[i * 4 + 3];
                var a = p[i]; var b = p[i + 1 == n ? 0 : i + 1];
                for (int j = i + 2; j < n; j++)
                {
                    if (box[j * 4 + 1] < minX || box[j * 4] > maxX || box[j * 4 + 3] < minY || box[j * 4 + 2] > maxY) continue;
                    if (i == 0 && j == n - 1) continue;
                    var c = p[j]; var d = p[j + 1 == n ? 0 : j + 1];
                    float d1 = Cross2(d - c, a - c), d2 = Cross2(d - c, b - c), d3 = Cross2(b - a, c - a), d4 = Cross2(b - a, d - a);
                    if (d1 * d2 < 0 && d3 * d4 < 0) return false;
                }
            }
            return true;
        }

        static float Cross2(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

        /// <summary>Ear clipping of a simple polygon; the corners are shared vertices.</summary>
        void EarFill(List<Vector2> list)
        {
            // Ear clipping over a ring of links: after an ear is cut the walk goes on from its neighbour (no restart), and
            // only reflex (or flat) corners are tested for lying inside an ear - no other corner can be the first inside.
            var pts = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
            int n = pts.Length, first = VertexCount;
            for (int i = 0; i < n; i++) Add(pts[i], 1);
            float area = 0;
            for (int i = 0; i < n; i++) area += Cross2(pts[i], pts[i + 1 == n ? 0 : i + 1]);
            var sc = Scratch.Get();
            if (sc.Prev.Length < n) { sc.Prev = new int[n * 2]; sc.Next = new int[n * 2]; sc.Reflex = new bool[n * 2]; }
            var prev = sc.Prev; var next = sc.Next; var reflex = sc.Reflex;
            bool ccw = area >= 0;
            // links walk counter-clockwise
            for (int i = 0; i < n; i++)
            {
                int a = i == 0 ? n - 1 : i - 1, b = i + 1 == n ? 0 : i + 1;
                prev[i] = ccw ? a : b; next[i] = ccw ? b : a;
            }
            // the reflex (or flat) corners, listed once: cutting ears only ever turns one convex, never the other way
            if (sc.ReflexList.Length < n) sc.ReflexList = new int[n * 2];
            var rl = sc.ReflexList;
            int nr = 0;
            for (int i = 0; i < n; i++)
            {
                reflex[i] = Cross2(pts[i] - pts[prev[i]], pts[next[i]] - pts[i]) <= 1e-12f;
                if (reflex[i]) rl[nr++] = i;
            }
            int count = n, at = 0, misses = 0;
            while (count > 3 && misses < count)
            {
                int ia = prev[at], ic = next[at];
                if (!reflex[at] && Empty(pts, reflex, rl.AsSpan(0, nr), ia, at, ic))
                {
                    Tri(first + ia, first + at, first + ic);
                    next[ia] = ic; prev[ic] = ia; count--;
                    reflex[ia] = Cross2(pts[ia] - pts[prev[ia]], pts[ic] - pts[ia]) <= 1e-12f;
                    reflex[ic] = Cross2(pts[ic] - pts[ia], pts[next[ic]] - pts[ic]) <= 1e-12f;
                    at = ia;
                    misses = 0;
                }
                else { at = ic; misses++; }
            }
            // three left (or numerically stuck: the rest goes as a fan)
            int f0 = at;
            for (int k = next[f0]; next[k] != f0; k = next[k]) Tri(first + f0, first + k, first + next[k]);
        }

        /// <summary>No reflex or flat corner still in the ring (other than the ear's own) lies in the triangle a, b, c.</summary>
        static bool Empty(ReadOnlySpan<Vector2> pts, bool[] reflex, ReadOnlySpan<int> reflexList, int ia, int ib, int ic)
        {
            Vector2 a = pts[ia], b = pts[ib], c = pts[ic];
            for (int r = 0; r < reflexList.Length; r++)
            {
                int q = reflexList[r];
                if (!reflex[q] || q == ia || q == ic) continue;     // turned convex (it may be cut since), or the ear's own
                var p = pts[q];
                if (Cross2(b - a, p - a) >= 0 && Cross2(c - b, p - b) >= 0 && Cross2(a - c, p - c) >= 0) return false;
            }
            return true;
        }

        static bool Cross(Edge a, Edge b, out float y)
        {
            y = 0;
            float lo = MathF.Max(a.Y0, b.Y0), hi = MathF.Min(a.Y1, b.Y1);
            if (hi - lo < 1e-7f) return false;
            float ka = (a.X1 - a.X0) / (a.Y1 - a.Y0), kb = (b.X1 - b.X0) / (b.Y1 - b.Y0);
            float da = a.X0 + (lo - a.Y0) * ka - (b.X0 + (lo - b.Y0) * kb);
            float db = a.X0 + (hi - a.Y0) * ka - (b.X0 + (hi - b.Y0) * kb);
            if (da * db >= 0) return false;
            y = lo + (hi - lo) * da / (da - db);
            return y > lo + 1e-7f && y < hi - 1e-7f;
        }

        /// <summary>The right-hand normal of the turn at <paramref name="p"/> (unit at straight parts, longer at corners, capped).</summary>
        static Vector2 VertexNormal(Vector2 prev, Vector2 p, Vector2 next)
        {
            var d0 = p - prev; var d1 = next - p;
            var n0 = d0.LengthSquared() > 0 ? Vector2.Normalize(new Vector2(d0.Y, -d0.X)) : Vector2.Zero;
            var n1 = d1.LengthSquared() > 0 ? Vector2.Normalize(new Vector2(d1.Y, -d1.X)) : Vector2.Zero;
            var s = n0 + n1;
            if (s.LengthSquared() < 1e-12f) return n0;
            s = Vector2.Normalize(s);
            float cos = Vector2.Dot(s, n0 == Vector2.Zero ? n1 : n0);
            return s / MathF.Max(cos, 0.35f);
        }

        /// <summary>+1 when the right-hand side of the outline is outside the filled area, -1 when the left is, 0 when unclear.</summary>
        static float OutwardSide(List<Vector2> pts, List<(List<Vector2> pts, bool closed)> all, FillRule rule)
        {
            // the middle of the longest edge, a small step to its right: outside the fill?
            int best = 0; float len = -1;
            for (int i = 0; i < pts.Count; i++) { float l = Vector2.DistanceSquared(pts[i], pts[(i + 1) % pts.Count]); if (l > len) { len = l; best = i; } }
            var a = pts[best]; var b = pts[(best + 1) % pts.Count];
            var mid = (a + b) / 2;
            var right = Vector2.Normalize(new Vector2(b.Y - a.Y, -(b.X - a.X)));
            float step = MathF.Max(MathF.Sqrt(len) * 1e-3f, 1e-4f);
            bool rightIn = Inside(mid + right * step, all, rule), leftIn = Inside(mid - right * step, all, rule);
            if (rightIn == leftIn) return 0;
            return rightIn ? -1 : 1;
        }

        static bool Inside(Vector2 p, List<(List<Vector2> pts, bool closed)> all, FillRule rule)
        {
            int wind = 0;
            for (int li = 0; li < all.Count; li++)
            {
                var pts = all[li].pts;
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if ((a.Y <= p.Y) != (b.Y <= p.Y))
                    {
                        float x = a.X + (p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                        if (x > p.X) wind += b.Y > a.Y ? 1 : -1;
                    }
                }
            }
            return rule == FillRule.NonZero ? wind != 0 : (wind & 1) != 0;
        }

        // ── Stroke ──

        void Stroke(List<Vector2> pts, bool closed, float width, ShapeStroke s, float px, List<(List<Vector2> pts, bool closed)> all)
        {
            int n = pts.Count;
            if (n < 2) return;
            // How far each side lies from the line (left along the left normal, right along the right normal).
            float hw = width / 2, left = hw, right = hw;
            if (closed && s.Align != StrokeAlign.Center && n >= 3)
            {
                float outward = OutwardSide(pts, all, FillRule.NonZero);   // +1: the right-hand side is outside
                bool outsideRight = outward >= 0;
                bool wantOutside = s.Align == StrokeAlign.Outside;
                if (wantOutside == outsideRight) { left = 0; right = width; } else { left = width; right = 0; }
            }
            var p = pts;
            if (!closed && s.Cap == StrokeCap.Square)
            {
                p = Scratch.Get().Points();
                p.AddRange(pts);
                var d0 = Vector2.Normalize(p[1] - p[0]); p[0] -= d0 * hw;
                var d1 = Vector2.Normalize(p[^1] - p[^2]); p[^1] += d1 * hw;
            }
            int segs = closed ? n : n - 1;
            // A gentle bend (a flattened curve) shares its side points between the two segments, offset along the averaged
            // normal: one unbroken strip, nothing drawn twice (a see-through stroke stays even). A sharp corner keeps each
            // segment's own ends and gets join geometry.
            bool Smooth(int i)
            {
                if (!closed && (i == 0 || i == n - 1)) return false;
                var d0 = p[i] - p[(i + n - 1) % n]; var d1 = p[(i + 1) % n] - p[i];
                if (d0.LengthSquared() < 1e-14f || d1.LengthSquared() < 1e-14f) return false;
                return Vector2.Dot(Vector2.Normalize(d0), Vector2.Normalize(d1)) > 0.94f;     // under about 20 degrees
            }
            Vector2 Offset(int i, Vector2 segNormal)
            {
                if (!Smooth(i)) return segNormal;
                var d0 = Vector2.Normalize(p[i] - p[(i + n - 1) % n]); var d1 = Vector2.Normalize(p[(i + 1) % n] - p[i]);
                var m = Vector2.Normalize(new Vector2(-d0.Y, d0.X) + new Vector2(-d1.Y, d1.X));
                return m / Vector2.Dot(m, segNormal);
            }
            // At a smooth point the side vertices are made once and shared by both segments; at a corner each segment has
            // its own. A stroke wider than two pixels: four (outer fringe, left, right, outer fringe). A thin one: three - the
            // fringes and a middle row whose strength keeps the line's weight (its two sides would lie under a pixel apart).
            bool thin = left + right <= 2 * px;
            float centre = (left - right) / 2;                      // the middle row's offset (inside / outside strokes)
            // a wide stroke's profile holds width + one pixel of ink across it; a tent of full strength holds as much when its
            // fringes lie width + one pixel from the middle: the line keeps its weight
            float reach = left + right + px;
            var sc = Scratch.Get();
            if (sc.Shared.Length < n) sc.Shared = new int[n * 2];
            var shared = sc.Shared;
            Array.Fill(shared, -1, 0, n);
            int Side(int i, Vector2 nl)
            {
                bool smooth = Smooth(i);
                if (smooth && shared[i] >= 0) return shared[i];
                var m = Offset(i, nl);
                var at = p[i];
                int v;
                if (thin)
                {
                    v = Add(at + m * (centre + reach), 0);
                    Add(at + m * centre, 1); Add(at + m * (centre - reach), 0);
                }
                else
                {
                    v = Add(at + m * (left + px), 0);
                    Add(at + m * left, 1); Add(at - m * right, 1); Add(at - m * (right + px), 0);
                }
                if (smooth) shared[i] = v;
                return v;
            }
            for (int i = 0; i < segs; i++)
            {
                int ib = (i + 1) % n;
                var a = p[i]; var b = p[ib];
                var d = b - a;
                if (d.LengthSquared() < 1e-14f) continue;
                d = Vector2.Normalize(d);
                var nl = new Vector2(-d.Y, d.X);
                int sa = Side(i, nl), sb = Side(ib, nl);
                if (thin)
                {
                    // fringe, middle, fringe: two strips
                    Tri(sa, sb, sb + 1); Tri(sb + 1, sa + 1, sa);
                    Tri(sa + 1, sb + 1, sb + 2); Tri(sb + 2, sa + 2, sa + 1);
                    continue;
                }
                int fla = sa, la = sa + 1, ra = sa + 2, fra = sa + 3, flb = sb, lb = sb + 1, rb = sb + 2, frb = sb + 3;
                Tri(la, lb, rb); Tri(rb, ra, la);
                // smooth edges on both sides
                Tri(fla, flb, lb); Tri(lb, la, fla);
                Tri(ra, rb, frb); Tri(frb, fra, ra);
            }
            // joins, at the sharp corners only
            int joins = closed ? n : n - 2;
            for (int j = 0; j < joins; j++)
            {
                int i = closed ? j : j + 1;
                if (Smooth(i)) continue;
                var prev = p[(i + n - 1) % n]; var at = p[i]; var next = p[(i + 1) % n];
                var d0 = at - prev; var d1 = next - at;
                if (d0.LengthSquared() < 1e-14f || d1.LengthSquared() < 1e-14f) continue;
                d0 = Vector2.Normalize(d0); d1 = Vector2.Normalize(d1);
                float cross = d0.X * d1.Y - d0.Y * d1.X;
                if (MathF.Abs(cross) < 1e-6f && Vector2.Dot(d0, d1) > 0) continue;
                var n0 = new Vector2(-d0.Y, d0.X); var n1 = new Vector2(-d1.Y, d1.X);
                // the outer side of the turn: right when turning left (cross > 0)
                float sign = cross > 0 ? -1 : 1; float dist = cross > 0 ? right : left;
                if (dist <= 0) continue;
                var o0 = at + n0 * sign * dist; var o1 = at + n1 * sign * dist;
                int c = Add(at, 1);
                switch (s.Join)
                {
                    case StrokeJoin.Round:
                    {
                        float a0 = MathF.Atan2((o0 - at).Y, (o0 - at).X), a1 = MathF.Atan2((o1 - at).Y, (o1 - at).X);
                        float sweep = a1 - a0;
                        while (sweep > MathF.PI) sweep -= MathF.Tau;
                        while (sweep < -MathF.PI) sweep += MathF.Tau;
                        int steps = Math.Clamp((int)MathF.Ceiling(MathF.Abs(sweep) * MathF.Sqrt(dist / px) / 1.5f), 1, 32);
                        int last = Add(o0, 1);
                        for (int k = 1; k <= steps; k++)
                        {
                            float ang = a0 + sweep * k / steps;
                            int v = Add(at + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, 1);
                            Tri(c, last, v); last = v;
                        }
                        break;
                    }
                    case StrokeJoin.Miter:
                    {
                        var mid = Vector2.Normalize(n0 + n1) * sign;
                        float cos = Vector2.Dot(mid, n0 * sign);
                        if (cos > 1e-4f && 1 / cos <= s.MiterLimit)
                        {
                            int m = Add(at + mid * (dist / cos), 1);
                            Tri(c, Add(o0, 1), m); Tri(c, m, Add(o1, 1));
                            break;
                        }
                        goto default;
                    }
                    default:
                        Tri(c, Add(o0, 1), Add(o1, 1));
                        break;
                }
            }
            if (!closed && s.Cap == StrokeCap.Round)
            {
                RoundCap(p[0], Vector2.Normalize(p[0] - p[1]), hw, px);
                RoundCap(p[^1], Vector2.Normalize(p[^1] - p[^2]), hw, px);
            }
        }

        void RoundCap(Vector2 at, Vector2 dir, float r, float px)
        {
            var nl = new Vector2(-dir.Y, dir.X);
            int steps = Math.Clamp((int)MathF.Ceiling(MathF.PI * MathF.Sqrt(r / px) / 1.5f), 2, 32);
            int c = Add(at, 1), last = Add(at + nl * r, 1);
            for (int k = 1; k <= steps; k++)
            {
                float ang = MathF.PI * k / steps;
                var v = nl * MathF.Cos(ang) + dir * MathF.Sin(ang);
                int cur = Add(at + v * r, 1);
                Tri(c, last, cur); last = cur;
            }
        }

        // ── Trim and dashes (on the flattened outline, before stroking) ──

        static float Length(List<Vector2> pts, bool closed)
        {
            float l = 0;
            for (int i = 0; i + 1 < pts.Count; i++) l += Vector2.Distance(pts[i], pts[i + 1]);
            if (closed && pts.Count > 1) l += Vector2.Distance(pts[^1], pts[0]);
            return l;
        }

        /// <summary>The part of a polyline from distance <paramref name="from"/> to <paramref name="to"/> along it.</summary>
        static List<Vector2> Piece(List<Vector2> pts, bool closed, float from, float to, List<Vector2> o)
        {
            float at = 0;
            int segs = closed ? pts.Count : pts.Count - 1;
            for (int i = 0; i < segs; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                float l = Vector2.Distance(a, b);
                float s0 = Math.Clamp((from - at) / MathF.Max(l, 1e-9f), 0, 1), s1 = Math.Clamp((to - at) / MathF.Max(l, 1e-9f), 0, 1);
                if (s1 > s0)
                {
                    var pa = Vector2.Lerp(a, b, s0); var pb = Vector2.Lerp(a, b, s1);
                    if (o.Count == 0 || Vector2.DistanceSquared(o[^1], pa) > 1e-12f) o.Add(pa);
                    o.Add(pb);
                }
                at += l;
                if (at >= to) break;
            }
            return o;
        }

        /// <summary>Trim over all the outlines as one line (start..end fractions, moved along by offset, wrapping).</summary>
        public static List<(List<Vector2> pts, bool closed)> Trim(List<(List<Vector2> pts, bool closed)> lines, float start, float end, float offset) =>
            Trim(lines, start, end, offset, null);

        static List<(List<Vector2> pts, bool closed)> Trim(List<(List<Vector2> pts, bool closed)> lines, float start, float end, float offset, Scratch? sc)
        {
            var o = sc?.Lines() ?? new List<(List<Vector2>, bool)>();
            float total = 0;
            for (int i = 0; i < lines.Count; i++) total += Length(lines[i].pts, lines[i].closed);
            float span = Math.Clamp(end - start, 0, 1);
            if (span <= 0 || total <= 0) return o;
            float s = ((start + offset) % 1 + 1) % 1 * total, e = s + span * total;
            TrimRange(lines, s, MathF.Min(e, total), o, sc);
            if (e > total) TrimRange(lines, 0, e - total, o, sc);
            return o;
        }

        static void TrimRange(List<(List<Vector2> pts, bool closed)> lines, float from, float to, List<(List<Vector2> pts, bool closed)> o, Scratch? sc)
        {
            float at = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var (p, c) = lines[i];
                float l = Length(p, c);
                if (to > at && from < at + l)
                {
                    var piece = Piece(p, c, MathF.Max(0, from - at), MathF.Min(l, to - at), sc?.Points() ?? new List<Vector2>());
                    if (piece.Count > 1) o.Add((piece, false));
                }
                at += l;
            }
        }

        public static List<(List<Vector2> pts, bool closed)> Dash(List<(List<Vector2> pts, bool closed)> lines, float[] dashes, float offset) =>
            Dash(lines, dashes, offset, null);

        static List<(List<Vector2> pts, bool closed)> Dash(List<(List<Vector2> pts, bool closed)> lines, float[] dashes, float offset, Scratch? sc)
        {
            float cycle = 0;
            for (int i = 0; i < dashes.Length; i++) cycle += MathF.Max(0, dashes[i]);
            if (cycle <= 0) return lines;
            var o = sc?.Lines() ?? new List<(List<Vector2>, bool)>();
            for (int li = 0; li < lines.Count; li++)
            {
                var (p, c) = lines[li];
                float l = Length(p, c);
                float at = -((offset % cycle + cycle) % cycle);
                int k = 0;
                while (at < l && o.Count < 4096)
                {
                    float d = MathF.Max(0, dashes[k % dashes.Length]);
                    if (k % 2 == 0 && at + d > 0)
                    {
                        var piece = Piece(p, c, MathF.Max(0, at), MathF.Min(l, at + d), sc?.Points() ?? new List<Vector2>());
                        if (piece.Count > 1) o.Add((piece, false));
                    }
                    at += d; k++;
                }
            }
            return o;
        }
    }
}
