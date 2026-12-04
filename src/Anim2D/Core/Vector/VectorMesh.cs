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
        public readonly List<ushort> Indices = new();
        public int VertexCount => Colors.Count;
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
            PackedLights = new uint[VertexCount]; PackedDarks = new uint[VertexCount];
            for (int i = 0; i < VertexCount; i++) { PackedLights[i] = Colors[i].Pack(); PackedDarks[i] = Darks[i].Pack(); }
        }

        int Add(Vector2 p, float coverage)
        {
            Positions.Add(p.X); Positions.Add(p.Y);
            Colors.Add(new Rgba(1, 1, 1, coverage));
            Darks.Add(Rgba.Black);
            Uvs.Add(0); Uvs.Add(0);
            return Colors.Count - 1;
        }

        void Tri(int a, int b, int c) { Indices.Add((ushort)a); Indices.Add((ushort)b); Indices.Add((ushort)c); }

        // ── Building ──

        /// <summary>
        /// Triangles for <paramref name="shape"/> at <paramref name="pixelsPerUnit"/> (shape units to screen pixels): curve
        /// detail and the smooth edge are sized for that. Fills first, then strokes, in their order.
        /// </summary>
        public static VectorMesh Build(ShapeAttachment shape, float pixelsPerUnit)
        {
            float px = 1f / MathF.Max(pixelsPerUnit, 1e-4f);    // one pixel, in shape units
            var mesh = new VectorMesh();
            var outline = shape.Outline();
            var lines = new List<(List<Vector2> pts, bool closed)>();
            foreach (var c in outline) lines.Add((Flatten(c, 0.3f * px), c.Closed));
            foreach (var f in shape.Fills)
            {
                if (!f.Visible) continue;
                int start = mesh.VertexCount;
                mesh.Fill(lines, f.Rule, MathF.Max(px, f.Feather));
                mesh.Paint(start, Placed(f.Paint, shape), shape.Opacity, px);
            }
            foreach (var s in shape.Strokes)
            {
                if (!s.Visible || s.Width <= 0) continue;
                int start = mesh.VertexCount;
                var parts = lines;
                if (s.TrimStart > 0 || s.TrimEnd < 1 || s.TrimOffset != 0) parts = Trim(parts, s.TrimStart, s.TrimEnd, s.TrimOffset);
                if (s.Dashes.Length > 0) parts = Dash(parts, s.Dashes, s.DashOffset);
                float width = s.Width, cover = 1;
                if (width < px) { cover = width / px; width = px; }     // a hairline: one pixel wide, fainter
                foreach (var (pts, closed) in parts)
                    mesh.Stroke(pts, closed && parts == lines, width, s, px, lines);
                mesh.Paint(start, Placed(s.Paint, shape), shape.Opacity * cover, px);
            }
            if (mesh.VertexCount > DrawList.MaxVerticesPerRun) throw new InvalidOperationException($"shape '{shape.Name}' needs too many triangles");
            mesh.Pack();
            return mesh;
        }

        /// <summary>A paint's points are in the shape's own space: moved and turned with the shape into its bone's space, as its outline is.</summary>
        static Paint Placed(Paint p, ShapeAttachment s)
        {
            if (p.Kind == PaintKind.Solid || (s.X == 0 && s.Y == 0 && s.Rotation == 0)) return p;
            float r = s.Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            var q = new Paint { Kind = p.Kind, Color = p.Color, Opacity = p.Opacity,
                X0 = cos * p.X0 - sin * p.Y0 + s.X, Y0 = sin * p.X0 + cos * p.Y0 + s.Y,
                X1 = cos * p.X1 - sin * p.Y1 + s.X, Y1 = sin * p.X1 + cos * p.Y1 + s.Y };
            q.Stops.AddRange(p.Stops);
            return q;
        }

        /// <summary>Colours (and ramp coordinates) for the vertices from <paramref name="start"/> on; radial gradients are cut finer first.</summary>
        void Paint(int start, Paint paint, float opacity, float px)
        {
            bool gradient = paint.Kind != PaintKind.Solid && paint.Stops.Count > 0;
            int row = gradient ? GradientRamps.RowOf(paint) : 0;
            float dx = paint.X1 - paint.X0, dy = paint.Y1 - paint.Y0, l2 = MathF.Max(dx * dx + dy * dy, 1e-12f);
            for (int i = start; i < VertexCount; i++)
            {
                float x = Positions[i * 2], y = Positions[i * 2 + 1];
                float coverage = Colors[i].A;
                if (!gradient)
                {
                    var c = paint.Color;
                    Colors[i] = new Rgba(c.R, c.G, c.B, c.A * paint.Opacity * opacity * coverage);
                    Uvs[i * 2] = GradientRamps.WhiteU; Uvs[i * 2 + 1] = GradientRamps.RowV(0);
                    continue;
                }
                Colors[i] = new Rgba(1, 1, 1, paint.Opacity * opacity * coverage);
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

        /// <summary>Cuts the triangles from <paramref name="start"/> on until no edge is longer than <paramref name="max"/>.</summary>
        void Subdivide(int start, float max)
        {
            int firstIndex = Indices.FindIndex(i => i >= start);
            if (firstIndex < 0) return;
            var tris = Indices.GetRange(firstIndex, Indices.Count - firstIndex);
            Indices.RemoveRange(firstIndex, Indices.Count - firstIndex);
            float m2 = max * max;
            void Cut(int a, int b, int c, int depth)
            {
                Vector2 A = P(a), B = P(b), C = P(c);
                float ab = Vector2.DistanceSquared(A, B), bc = Vector2.DistanceSquared(B, C), ca = Vector2.DistanceSquared(C, A);
                if (depth >= 14 || (ab <= m2 && bc <= m2 && ca <= m2) || VertexCount > DrawList.MaxVerticesPerRun - 8) { Tri(a, b, c); return; }
                // split the longest edge
                if (ab >= bc && ab >= ca) { int m = Mid(a, b); Cut(a, m, c, depth + 1); Cut(m, b, c, depth + 1); }
                else if (bc >= ca) { int m = Mid(b, c); Cut(a, b, m, depth + 1); Cut(a, m, c, depth + 1); }
                else { int m = Mid(c, a); Cut(a, b, m, depth + 1); Cut(m, b, c, depth + 1); }
            }
            for (int i = 0; i < tris.Count; i += 3) Cut(tris[i], tris[i + 1], tris[i + 2], 0);
        }

        Vector2 P(int i) => new(Positions[i * 2], Positions[i * 2 + 1]);
        int Mid(int a, int b) => Add((P(a) + P(b)) * 0.5f, (Colors[a].A + Colors[b].A) * 0.5f);

        // ── Flattening ──

        /// <summary>The contour's curves as a polyline, no point farther than <paramref name="tolerance"/> from the curve.</summary>
        public static List<Vector2> Flatten(ShapeContour c, float tolerance)
        {
            var pts = new List<Vector2>();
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

        struct Edge { public float X0, Y0, X1, Y1; public int Dir; }

        void Fill(List<(List<Vector2> pts, bool closed)> lines, FillRule rule, float fringe)
        {
            // One outline that does not cross itself (most shapes): ear clipping, corners shared - far fewer vertices than
            // bands. Holes and self-crossing outlines take the bands, which follow the fill rule.
            if (lines.Count == 1 && lines[0].pts.Count >= 3 && lines[0].pts.Count <= 4000 && Simple(lines[0].pts))
            {
                EarFill(lines[0].pts);
                AddFringe(lines, rule, fringe);
                return;
            }
            var edges = new List<Edge>();
            foreach (var (pts, _) in lines)      // a fill closes open paths too
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if (MathF.Abs(a.Y - b.Y) < 1e-9f) continue;
                    edges.Add(a.Y < b.Y ? new Edge { X0 = a.X, Y0 = a.Y, X1 = b.X, Y1 = b.Y, Dir = 1 } : new Edge { X0 = b.X, Y0 = b.Y, X1 = a.X, Y1 = a.Y, Dir = -1 });
                }
            if (edges.Count < 2) return;
            var ys = new List<float>();
            foreach (var e in edges) { ys.Add(e.Y0); ys.Add(e.Y1); }
            // Crossings make bands too, so inside a band edges keep their order.
            edges.Sort((p, q) => p.Y0.CompareTo(q.Y0));
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                for (int j = i + 1; j < edges.Count && edges[j].Y0 < e.Y1; j++)
                    if (Cross(e, edges[j], out float y)) ys.Add(y);
            }
            ys.Sort();
            var active = new List<(float xm, float xa, float xb, int dir)>();
            float prev = float.NaN;
            for (int bi = 0; bi + 1 < ys.Count; bi++)
            {
                float ya = ys[bi], yb = ys[bi + 1];
                if (yb - ya < 1e-7f || ya == prev) continue;
                prev = ya;
                float ym = (ya + yb) / 2;
                active.Clear();
                for (int i = 0; i < edges.Count; i++)
                {
                    var e = edges[i];
                    if (e.Y0 > ym) break;
                    if (e.Y1 < ym) continue;
                    float k = (e.X1 - e.X0) / (e.Y1 - e.Y0);
                    active.Add((e.X0 + (ym - e.Y0) * k, e.X0 + (ya - e.Y0) * k, e.X0 + (yb - e.Y0) * k, e.Dir));
                }
                active.Sort((p, q) => p.xm.CompareTo(q.xm));
                int wind = 0;
                for (int i = 0; i + 1 < active.Count; i++)
                {
                    wind += active[i].dir;
                    bool inside = rule == FillRule.NonZero ? wind != 0 : (wind & 1) != 0;
                    if (!inside) continue;
                    var l = active[i]; var r = active[i + 1];
                    if (r.xm - l.xm < 1e-9f) continue;
                    int v0 = Add(new Vector2(l.xa, ya), 1), v1 = Add(new Vector2(r.xa, ya), 1);
                    int v2 = Add(new Vector2(r.xb, yb), 1), v3 = Add(new Vector2(l.xb, yb), 1);
                    Tri(v0, v1, v2); Tri(v2, v3, v0);
                }
            }
            AddFringe(lines, rule, fringe);
        }

        void AddFringe(List<(List<Vector2> pts, bool closed)> lines, FillRule rule, float fringe)
        {
            // The smooth edge: a strip from each outline (coverage 1) outwards (coverage 0).
            foreach (var (pts, _) in lines)
            {
                if (pts.Count < 3) continue;
                float side = OutwardSide(pts, lines, rule);
                if (side == 0) continue;
                int n = pts.Count;
                int first = VertexCount;
                for (int i = 0; i < n; i++)
                {
                    var nrm = VertexNormal(pts[(i + n - 1) % n], pts[i], pts[(i + 1) % n]) * side;
                    Add(pts[i], 1);
                    Add(pts[i] + nrm * fringe, 0);
                }
                for (int i = 0; i < n; i++)
                {
                    int a = first + i * 2, b = first + (i + 1) % n * 2;
                    Tri(a, a + 1, b + 1); Tri(b + 1, b, a);
                }
            }
        }

        /// <summary>No two edges of the closed outline cross (neighbours share a corner and are not tested).</summary>
        static bool Simple(List<Vector2> p)
        {
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                var a = p[i]; var b = p[(i + 1) % n];
                float minX = MathF.Min(a.X, b.X), maxX = MathF.Max(a.X, b.X), minY = MathF.Min(a.Y, b.Y), maxY = MathF.Max(a.Y, b.Y);
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    var c = p[j]; var d = p[(j + 1) % n];
                    if (MathF.Max(c.X, d.X) < minX || MathF.Min(c.X, d.X) > maxX || MathF.Max(c.Y, d.Y) < minY || MathF.Min(c.Y, d.Y) > maxY) continue;
                    float d1 = Cross2(d - c, a - c), d2 = Cross2(d - c, b - c), d3 = Cross2(b - a, c - a), d4 = Cross2(b - a, d - a);
                    if (d1 * d2 < 0 && d3 * d4 < 0) return false;
                }
            }
            return true;
        }

        static float Cross2(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

        /// <summary>Ear clipping of a simple polygon; the corners are shared vertices.</summary>
        void EarFill(List<Vector2> pts)
        {
            int n = pts.Count, first = VertexCount;
            foreach (var q in pts) Add(q, 1);
            float area = 0;
            for (int i = 0; i < n; i++) area += Cross2(pts[i], pts[(i + 1) % n]);
            var idx = new List<int>(n);
            for (int i = 0; i < n; i++) idx.Add(area >= 0 ? i : n - 1 - i);     // counter-clockwise
            int guard = n * n;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool cut = false;
                for (int k = 0; k < idx.Count; k++)
                {
                    int ia = idx[(k + idx.Count - 1) % idx.Count], ib = idx[k], ic = idx[(k + 1) % idx.Count];
                    Vector2 a = pts[ia], b = pts[ib], c = pts[ic];
                    if (Cross2(b - a, c - b) <= 1e-12f) continue;          // a reflex or flat corner is no ear
                    bool empty = true;
                    for (int m = 0; m < idx.Count && empty; m++)
                    {
                        int iq = idx[m];
                        if (iq == ia || iq == ib || iq == ic) continue;
                        var q = pts[iq];
                        if (Cross2(b - a, q - a) >= 0 && Cross2(c - b, q - b) >= 0 && Cross2(a - c, q - c) >= 0) empty = false;
                    }
                    if (!empty) continue;
                    Tri(first + ia, first + ib, first + ic);
                    idx.RemoveAt(k);
                    cut = true;
                    break;
                }
                if (!cut) break;                                            // numerically stuck: the rest goes as a fan
            }
            for (int k = 1; k + 1 < idx.Count; k++) Tri(first + idx[0], first + idx[k], first + idx[k + 1]);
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
            foreach (var (pts, _) in all)
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if ((a.Y <= p.Y) != (b.Y <= p.Y))
                    {
                        float x = a.X + (p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                        if (x > p.X) wind += b.Y > a.Y ? 1 : -1;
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
                p = new List<Vector2>(pts);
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
            // At a smooth point the four side vertices (outer fringe, left, right, outer fringe) are made once and shared by
            // both segments; at a corner each segment has its own.
            var shared = new int[n];
            Array.Fill(shared, -1);
            int Side(int i, Vector2 nl)
            {
                bool smooth = Smooth(i);
                if (smooth && shared[i] >= 0) return shared[i];
                var m = Offset(i, nl);
                var at = p[i];
                int v = Add(at + m * (left + px), 0);
                Add(at + m * left, 1); Add(at - m * right, 1); Add(at - m * (right + px), 0);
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
        static List<Vector2> Piece(List<Vector2> pts, bool closed, float from, float to)
        {
            var o = new List<Vector2>();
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
        public static List<(List<Vector2> pts, bool closed)> Trim(List<(List<Vector2> pts, bool closed)> lines, float start, float end, float offset)
        {
            var o = new List<(List<Vector2>, bool)>();
            float total = 0;
            foreach (var (p, c) in lines) total += Length(p, c);
            float span = Math.Clamp(end - start, 0, 1);
            if (span <= 0 || total <= 0) return o;
            float s = ((start + offset) % 1 + 1) % 1 * total, e = s + span * total;
            void Range(float from, float to)
            {
                float at = 0;
                foreach (var (p, c) in lines)
                {
                    float l = Length(p, c);
                    if (to > at && from < at + l)
                    {
                        var piece = Piece(p, c, MathF.Max(0, from - at), MathF.Min(l, to - at));
                        if (piece.Count > 1) o.Add((piece, false));
                    }
                    at += l;
                }
            }
            Range(s, MathF.Min(e, total));
            if (e > total) Range(0, e - total);
            return o;
        }

        public static List<(List<Vector2> pts, bool closed)> Dash(List<(List<Vector2> pts, bool closed)> lines, float[] dashes, float offset)
        {
            float cycle = 0;
            foreach (var d in dashes) cycle += MathF.Max(0, d);
            if (cycle <= 0) return lines;
            var o = new List<(List<Vector2>, bool)>();
            foreach (var (p, c) in lines)
            {
                float l = Length(p, c);
                float at = -((offset % cycle + cycle) % cycle);
                int k = 0;
                while (at < l && o.Count < 4096)
                {
                    float d = MathF.Max(0, dashes[k % dashes.Length]);
                    if (k % 2 == 0 && at + d > 0)
                    {
                        var piece = Piece(p, c, MathF.Max(0, at), MathF.Min(l, at + d));
                        if (piece.Count > 1) o.Add((piece, false));
                    }
                    at += d; k++;
                }
            }
            return o;
        }
    }
}
