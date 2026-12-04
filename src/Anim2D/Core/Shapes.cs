using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Anim2D
{
    /// <summary>
    /// A polygon whose vertices are plain points in the slot's bone space or weighted to bones, like a mesh's.
    /// Base of hit shapes and clip polygons.
    /// </summary>
    public abstract class PolygonAttachment : Attachment
    {
        /// <summary>Unweighted: x, y per vertex. Weighted: bind x, bind y, weight per influence.</summary>
        public float[] Vertices = Array.Empty<float>();
        /// <summary>Null when unweighted; else per vertex the influence count, then that many bone indices.</summary>
        public int[]? Bones;
        public int VertexCount;
        public Rgba EditorColor = new(0.4f, 0.9f, 0.4f);

        protected PolygonAttachment(string name) : base(name) { }

        public int DeformLength => Bones == null ? VertexCount * 2 : Vertices.Length / 3 * 2;

        public void ComputeWorldVertices(SkeletonSlot slot, Span<float> world)
        {
            var deform = CollectionsMarshal.AsSpan(slot.Deform);
            bool useDeform = deform.Length == DeformLength;
            if (Bones == null)
            {
                var b = slot.Bone;
                for (int i = 0; i < VertexCount * 2; i += 2)
                {
                    float x = Vertices[i], y = Vertices[i + 1];
                    if (useDeform) { x += deform[i]; y += deform[i + 1]; }
                    world[i] = b.A * x + b.B * y + b.WorldX;
                    world[i + 1] = b.C * x + b.D * y + b.WorldY;
                }
                return;
            }
            var bones = slot.Bone.Skeleton.Bones;
            int bi = 0, fi = 0, di = 0;
            for (int v = 0; v < VertexCount; v++)
            {
                int n = Bones[bi++];
                float wx = 0, wy = 0;
                for (int k = 0; k < n; k++, fi += 3, di += 2)
                {
                    var b = bones[Bones[bi++]];
                    float x = Vertices[fi], y = Vertices[fi + 1], w = Vertices[fi + 2];
                    if (useDeform) { x += deform[di]; y += deform[di + 1]; }
                    wx += (b.A * x + b.B * y + b.WorldX) * w;
                    wy += (b.C * x + b.D * y + b.WorldY) * w;
                }
                world[v * 2] = wx; world[v * 2 + 1] = wy;
            }
        }
    }

    public enum HitShapeKind : byte { Polygon, Rectangle, Ellipse }

    /// <summary>
    /// A shape used only for hit tests; never drawn. A polygon, or a rectangle or ellipse placed on the bone (centre
    /// <see cref="X"/>, <see cref="Y"/>, size, turn); those keep a polygon too, for outlines and bounds, but an ellipse is
    /// tested exactly.
    /// </summary>
    public sealed class HitShapeAttachment : PolygonAttachment
    {
        public HitShapeKind Kind;
        public float X, Y, Width, Height, Rotation;

        public HitShapeAttachment(string name) : base(name) { }

        /// <summary>Makes this a rectangle or an ellipse and fills in its outline polygon (the bone's space).</summary>
        public void SetShape(HitShapeKind kind, float x, float y, float width, float height, float rotation)
        {
            Kind = kind; X = x; Y = y; Width = width; Height = height; Rotation = rotation;
            Bones = null;
            int n = kind == HitShapeKind.Ellipse ? 32 : 4;
            VertexCount = n;
            Vertices = new float[n * 2];
            float r = rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            for (int i = 0; i < n; i++)
            {
                float lx, ly;
                if (kind == HitShapeKind.Ellipse)
                {
                    float a = i * MathF.Tau / n;
                    lx = MathF.Cos(a) * width / 2; ly = MathF.Sin(a) * height / 2;
                }
                else { lx = (i == 1 || i == 2 ? 0.5f : -0.5f) * width; ly = (i >= 2 ? 0.5f : -0.5f) * height; }
                Vertices[i * 2] = x + lx * cos - ly * sin;
                Vertices[i * 2 + 1] = y + lx * sin + ly * cos;
            }
        }

        /// <summary>Whether a world point is inside: exact for an ellipse (tested in the bone's space).</summary>
        internal bool ContainsExact(SkeletonSlot slot, float x, float y)
        {
            var local = slot.Bone.WorldToLocal(new Vector2(x, y)) - new Vector2(X, Y);
            float r = -Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            float lx = local.X * cos - local.Y * sin, ly = local.X * sin + local.Y * cos;
            float rx = Width / 2, ry = Height / 2;
            if (rx <= 0 || ry <= 0) return false;
            return lx * lx / (rx * rx) + ly * ly / (ry * ry) <= 1f;
        }
    }

    /// <summary>Clips everything drawn from its slot up to and including <see cref="EndSlot"/> to its polygon.</summary>
    public sealed class ClipAttachment : PolygonAttachment
    {
        /// <summary>Last slot that is clipped, or null to clip to the end of the draw order.</summary>
        public SlotData? EndSlot;
        /// <summary>Inverse: what is inside the polygon is cut away, what is outside stays.</summary>
        public bool Inverse;
        public ClipAttachment(string name) : base(name) { EditorColor = new Rgba(0.9f, 0.3f, 0.3f); }
    }

    /// <summary>A position and angle on a bone, for spawning effects or aiming.</summary>
    public sealed class PointAttachment : Attachment
    {
        public float X, Y, Rotation;
        public PointAttachment(string name) : base(name) { }

        public Vector2 WorldPosition(Bone bone) => bone.LocalToWorld(new Vector2(X, Y));
        public float WorldRotation(Bone bone) => bone.LocalToWorldRotation(Rotation);
    }

    /// <summary>Hit tests against the visible hit shapes of a skeleton, in world space.</summary>
    public sealed class SkeletonHits
    {
        readonly List<(HitShapeAttachment shape, SkeletonSlot slot, float[] poly, int count)> _polys = new();
        float _minX, _minY, _maxX, _maxY;

        /// <summary>Collects the world polygons of every hit shape shown; call after world transforms are updated.</summary>
        public void Update(SkeletonInstance skeleton)
        {
            int used = 0;
            _minX = _minY = float.MaxValue; _maxX = _maxY = float.MinValue;
            foreach (var slot in skeleton.Slots)
            {
                if (slot.Attachment is not HitShapeAttachment h || !slot.Bone.Active || !skeleton.ShownBySolo(slot)) continue;
                float[] poly;
                if (used < _polys.Count && _polys[used].poly.Length >= h.VertexCount * 2) poly = _polys[used].poly;
                else poly = new float[h.VertexCount * 2];
                h.ComputeWorldVertices(slot, poly);
                var entry = (h, slot, poly, h.VertexCount);
                if (used < _polys.Count) _polys[used] = entry; else _polys.Add(entry);
                used++;
                for (int i = 0; i < h.VertexCount * 2; i += 2)
                {
                    _minX = MathF.Min(_minX, poly[i]); _maxX = MathF.Max(_maxX, poly[i]);
                    _minY = MathF.Min(_minY, poly[i + 1]); _maxY = MathF.Max(_maxY, poly[i + 1]);
                }
            }
            _polys.RemoveRange(used, _polys.Count - used);
        }

        public int Count => _polys.Count;

        /// <summary>The topmost hit shape containing the point, with its slot; null when none.</summary>
        public (HitShapeAttachment shape, SkeletonSlot slot)? HitTest(float x, float y)
        {
            if (_polys.Count == 0 || x < _minX || x > _maxX || y < _minY || y > _maxY) return null;
            for (int i = _polys.Count - 1; i >= 0; i--)
            {
                var (shape, slot, poly, count) = _polys[i];
                bool inside = shape.Kind == HitShapeKind.Ellipse ? shape.ContainsExact(slot, x, y) : Contains(poly, count, x, y);
                if (inside) return (shape, slot);
            }
            return null;
        }

        /// <summary>The first hit shape a line segment crosses; null when none.</summary>
        public (HitShapeAttachment shape, SkeletonSlot slot)? SegmentTest(float x1, float y1, float x2, float y2)
        {
            foreach (var (shape, slot, poly, count) in _polys)
            {
                for (int i = 0, j = count - 1; i < count; j = i++)
                    if (SegmentsCross(x1, y1, x2, y2, poly[j * 2], poly[j * 2 + 1], poly[i * 2], poly[i * 2 + 1])) return (shape, slot);
                if (Contains(poly, count, x1, y1)) return (shape, slot);
            }
            return null;
        }

        /// <summary>Even-odd point-in-polygon test.</summary>
        public static bool Contains(ReadOnlySpan<float> poly, int count, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                float xi = poly[i * 2], yi = poly[i * 2 + 1], xj = poly[j * 2], yj = poly[j * 2 + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }

        static bool SegmentsCross(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
        {
            float d1 = Cross(cx, cy, dx, dy, ax, ay), d2 = Cross(cx, cy, dx, dy, bx, by);
            float d3 = Cross(ax, ay, bx, by, cx, cy), d4 = Cross(ax, ay, bx, by, dx, dy);
            return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0));
        }

        static float Cross(float ax, float ay, float bx, float by, float px, float py) => (bx - ax) * (py - ay) - (by - ay) * (px - ax);
    }

    /// <summary>
    /// Cuts triangles against a clip polygon on the CPU. A concave polygon is split into triangles first (ear clipping);
    /// each input triangle is clipped against each convex piece (Sutherland–Hodgman), so no stencil or mask image is used.
    /// </summary>
    public sealed class TriangleClipper
    {
        readonly List<float[]> _pieces = new();   // convex pieces, x, y pairs, counter-clockwise
        readonly List<float> _outPos = new(), _outUv = new();
        readonly List<ushort> _outIdx = new();
        float[] _a = new float[64], _b = new float[64];

        public bool Active => _pieces.Count > 0;

        // Scratch reused from clip to clip, so clipping every frame allocates nothing once warmed up.
        readonly List<Vector2> _pts = new(), _work = new();
        readonly List<(Vector2 a, Vector2 b, Vector2 c)> _tris = new();
        readonly List<float[]> _spare = new();

        public void Begin(ReadOnlySpan<float> polygon, int count, bool inverse = false)
        {
            End();
            if (count < 3) return;
            var pts = _pts;
            pts.Clear();
            for (int i = 0; i < count; i++) pts.Add(new Vector2(polygon[i * 2], polygon[i * 2 + 1]));
            if (SignedArea(pts) < 0) pts.Reverse();
            if (inverse) pts = Outside(pts);
            EarClip(pts, _tris, _work);
            foreach (var tri in _tris)
            {
                float[] piece;
                if (_spare.Count > 0) { piece = _spare[^1]; _spare.RemoveAt(_spare.Count - 1); } else piece = new float[6];
                piece[0] = tri.a.X; piece[1] = tri.a.Y; piece[2] = tri.b.X; piece[3] = tri.b.Y; piece[4] = tri.c.X; piece[5] = tri.c.Y;
                _pieces.Add(piece);
            }
        }

        /// <summary>The convex pieces found by <see cref="Begin"/> (triangles, x, y pairs), for checks and outlines.</summary>
        public IReadOnlyList<float[]> Pieces => _pieces;

        /// <summary>
        /// The area outside a counter-clockwise polygon, within a large square round it, as one outline: the square, a
        /// bridge in to the polygon's rightmost point, the polygon backwards (a hole), and the bridge back out.
        /// </summary>
        static List<Vector2> Outside(List<Vector2> hole)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            int right = 0;
            for (int i = 0; i < hole.Count; i++)
            {
                var p = hole[i];
                minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X); minY = MathF.Min(minY, p.Y); maxY = MathF.Max(maxY, p.Y);
                if (p.X > hole[right].X) right = i;
            }
            float m = MathF.Max(maxX - minX, maxY - minY) * 50f + 10000f;
            float l = minX - m, b = minY - m, r = maxX + m, t = maxY + m;
            var h = hole[right];
            var o = new List<Vector2> { new(l, b), new(r, b), new(r, h.Y) };
            // The hole runs clockwise: from its rightmost point, backwards round.
            for (int k = 0; k <= hole.Count; k++) o.Add(hole[((right - k) % hole.Count + hole.Count) % hole.Count]);
            o.Add(new Vector2(r, h.Y + 1e-3f));
            o.Add(new(r, t)); o.Add(new(l, t));
            return o;
        }

        public void End() { _spare.AddRange(_pieces); _pieces.Clear(); }

        public ReadOnlySpan<float> Positions => CollectionsMarshal.AsSpan(_outPos);
        public ReadOnlySpan<float> Uvs => CollectionsMarshal.AsSpan(_outUv);
        public ReadOnlySpan<ushort> Indices => CollectionsMarshal.AsSpan(_outIdx);

        /// <summary>Clips triangles (positions and uvs as x, y pairs); the result is in <see cref="Positions"/>, <see cref="Uvs"/>, <see cref="Indices"/>.</summary>
        public void Clip(ReadOnlySpan<float> pos, ReadOnlySpan<float> uv, ReadOnlySpan<ushort> idx)
        {
            _outPos.Clear(); _outUv.Clear(); _outIdx.Clear();
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                foreach (var piece in _pieces)
                {
                    // polygon of (x, y, u, v) for this triangle
                    int n = 3;
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = idx[t + k];
                        _a[k * 4] = pos[vi * 2]; _a[k * 4 + 1] = pos[vi * 2 + 1]; _a[k * 4 + 2] = uv[vi * 2]; _a[k * 4 + 3] = uv[vi * 2 + 1];
                    }
                    for (int e = 0; e < 3 && n > 0; e++)
                    {
                        float ex = piece[e * 2], ey = piece[e * 2 + 1];
                        float fx = piece[(e + 1) % 3 * 2], fy = piece[(e + 1) % 3 * 2 + 1];
                        n = ClipEdge(_a, n, ex, ey, fx, fy, ref _b);
                        (_a, _b) = (_b, _a);
                    }
                    if (n < 3) continue;
                    int baseIndex = _outPos.Count / 2;
                    for (int k = 0; k < n; k++)
                    {
                        _outPos.Add(_a[k * 4]); _outPos.Add(_a[k * 4 + 1]);
                        _outUv.Add(_a[k * 4 + 2]); _outUv.Add(_a[k * 4 + 3]);
                    }
                    for (int k = 1; k < n - 1; k++) { _outIdx.Add((ushort)baseIndex); _outIdx.Add((ushort)(baseIndex + k)); _outIdx.Add((ushort)(baseIndex + k + 1)); }
                }
            }
        }

        // Keeps the part of the polygon left of the edge e->f (inside of a counter-clockwise piece).
        static int ClipEdge(float[] input, int n, float ex, float ey, float fx, float fy, ref float[] output)
        {
            if (output.Length < (n + 1) * 4) output = new float[(n + 4) * 8];
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float sx = input[i * 4], sy = input[i * 4 + 1], px = input[j * 4], py = input[j * 4 + 1];
                float ds = (fx - ex) * (sy - ey) - (fy - ey) * (sx - ex);
                float dp = (fx - ex) * (py - ey) - (fy - ey) * (px - ex);
                bool sIn = ds >= 0, pIn = dp >= 0;
                if (sIn) { Array.Copy(input, i * 4, output, m * 4, 4); m++; }
                if (sIn != pIn)
                {
                    float t = ds / (ds - dp);
                    for (int c = 0; c < 4; c++) output[m * 4 + c] = input[i * 4 + c] + (input[j * 4 + c] - input[i * 4 + c]) * t;
                    m++;
                }
            }
            return m;
        }

        static float SignedArea(List<Vector2> p)
        {
            float a = 0;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += (p[j].X * p[i].Y) - (p[i].X * p[j].Y);
            return a / 2;
        }

        /// <summary>Ear clipping of a simple counter-clockwise polygon.</summary>
        public static List<(Vector2 a, Vector2 b, Vector2 c)> EarClip(List<Vector2> poly)
        {
            var result = new List<(Vector2, Vector2, Vector2)>();
            EarClip(poly, result, new List<Vector2>());
            return result;
        }

        /// <summary>Ear clipping into <paramref name="result"/>, using <paramref name="v"/> as scratch (no allocation once they have grown).</summary>
        static void EarClip(List<Vector2> poly, List<(Vector2 a, Vector2 b, Vector2 c)> result, List<Vector2> v)
        {
            result.Clear();
            v.Clear(); v.AddRange(poly);
            int guard = 0;
            while (v.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < v.Count; i++)
                {
                    var a = v[(i + v.Count - 1) % v.Count]; var b = v[i]; var c = v[(i + 1) % v.Count];
                    if (Cross(a, b, c) <= 1e-9f) continue;              // reflex corner
                    bool empty = true;
                    foreach (var p in v)
                        if (p != a && p != b && p != c && InTri(p, a, b, c)) { empty = false; break; }
                    if (!empty) continue;
                    result.Add((a, b, c)); v.RemoveAt(i); clipped = true; break;
                }
                if (!clipped) break;   // not a simple polygon: keep what was found
            }
            if (v.Count == 3) result.Add((v[0], v[1], v[2]));
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 && Cross(c, a, p) >= 0;
    }
}
