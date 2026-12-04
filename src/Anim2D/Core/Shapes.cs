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
            var s140 = skeleton.Slots.AsSpan();
            for (int i140 = 0; i140 < s140.Length; i140++)
            {
                var slot = s140[i140];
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
            var s177 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_polys);
            for (int i177 = 0; i177 < s177.Length; i177++)
            {
                var (shape, slot, poly, count) = s177[i177];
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

        public bool Active => _active && _pieces.Count > 0;

        // The clip outline itself (counter-clockwise), for the fast paths: whole triangles inside pass untouched, and a
        // convex outline cuts a crossing triangle once against all its edges (no fragments from the ear-clipped pieces).
        readonly List<Vector2> _outline = new();
        bool _convex, _inverse, _hasInner;
        float _ox0, _oy0, _ox1, _oy1;
        // A convex outline's inner box: a triangle within it is kept with four comparisons (most of a big shape).
        float _ix0, _iy0, _ix1, _iy1;
        // Scratch reused from clip to clip, so clipping every frame allocates nothing once warmed up.
        readonly List<Vector2> _pts = new(), _work = new();
        readonly List<(Vector2 a, Vector2 b, Vector2 c)> _tris = new();
        readonly List<float[]> _spare = new();

        // The last outline clipped to: when the next Begin gets the same one (a clip that did not move), its pieces are kept.
        float[] _lastPoly = new float[64];
        int _lastCount = -1;
        bool _lastInverse, _active;

        public void Begin(ReadOnlySpan<float> polygon, int count, bool inverse = false)
        {
            if (count >= 3 && count == _lastCount && inverse == _lastInverse && polygon.Slice(0, count * 2).SequenceEqual(_lastPoly.AsSpan(0, count * 2)))
            {
                _active = true;
                return;
            }
            _active = false;
            _spare.AddRange(_pieces); _pieces.Clear(); _outline.Clear();
            _lastCount = -1;
            if (count < 3) return;
            if (_lastPoly.Length < count * 2) _lastPoly = new float[count * 2];
            polygon.Slice(0, count * 2).CopyTo(_lastPoly);
            _lastCount = count; _lastInverse = inverse; _active = true;
            var pts = _pts;
            pts.Clear();
            for (int i = 0; i < count; i++) pts.Add(new Vector2(polygon[i * 2], polygon[i * 2 + 1]));
            if (SignedArea(pts) < 0) pts.Reverse();
            _outline.Clear(); _outline.AddRange(pts);
            _inverse = inverse;
            _convex = IsConvex(_outline);
            _ox0 = _oy0 = float.MaxValue; _ox1 = _oy1 = float.MinValue;
            var s260 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_outline);
            for (int i260 = 0; i260 < s260.Length; i260++) { var q = s260[i260]; { _ox0 = MathF.Min(_ox0, q.X); _oy0 = MathF.Min(_oy0, q.Y); _ox1 = MathF.Max(_ox1, q.X); _oy1 = MathF.Max(_oy1, q.Y); } }
            _hasInner = false;
            if (_convex)
            {
                // shrink the bounding box towards its centre until its corners are inside (a few halvings)
                float cx = (_ox0 + _ox1) / 2, cy = (_oy0 + _oy1) / 2, lo = 0, hi = 1;
                for (int k = 0; k < 10; k++)
                {
                    float t = (lo + hi) / 2;
                    float x0 = cx + (_ox0 - cx) * t, x1 = cx + (_ox1 - cx) * t, y0 = cy + (_oy0 - cy) * t, y1 = cy + (_oy1 - cy) * t;
                    if (InOutline(x0, y0) && InOutline(x1, y0) && InOutline(x1, y1) && InOutline(x0, y1)) lo = t; else hi = t;
                }
                if (lo > 0.05f)
                {
                    _hasInner = true;
                    _ix0 = cx + (_ox0 - cx) * lo; _ix1 = cx + (_ox1 - cx) * lo; _iy0 = cy + (_oy0 - cy) * lo; _iy1 = cy + (_oy1 - cy) * lo;
                }
            }
            if (inverse) pts = Outside(pts);
            EarClip(pts, _tris, _work);
            var s280 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_tris);
            for (int i280 = 0; i280 < s280.Length; i280++)
            {
                var tri = s280[i280];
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

        /// <summary>Stops clipping (the outline's pieces are kept for a Begin with the same outline).</summary>
        public void End() { _active = false; }

        static bool IsConvex(List<Vector2> p)
        {
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count]; var c = p[(i + 2) % p.Count];
                if ((b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X) < -1e-6f) return false;
            }
            return true;
        }

        /// <summary>Whether a point is inside the clip outline (not its inverse).</summary>
        bool InOutline(float x, float y)
        {
            if (x < _ox0 || x > _ox1 || y < _oy0 || y > _oy1) return false;
            if (_convex)
            {
                for (int i = 0; i < _outline.Count; i++)
                {
                    var a = _outline[i]; var b = _outline[(i + 1) % _outline.Count];
                    if ((b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X) < 0) return false;
                }
                return true;
            }
            bool inside = false;
            for (int i = 0, j = _outline.Count - 1; i < _outline.Count; j = i++)
            {
                var a = _outline[i]; var b = _outline[j];
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        bool BoxApart(float x0, float y0, float x1, float y1) => x1 < _ox0 || x0 > _ox1 || y1 < _oy0 || y0 > _oy1;
        bool BoxInside(float x0, float y0, float x1, float y1) => _convex && InOutline(x0, y0) && InOutline(x1, y0) && InOutline(x1, y1) && InOutline(x0, y1);

        /// <summary>True when everything in the box is kept as it is (no clipping needed).</summary>
        public bool Keeps(float x0, float y0, float x1, float y1) => _active && _outline.Count > 0 && (_inverse ? BoxApart(x0, y0, x1, y1) : BoxInside(x0, y0, x1, y1));
        /// <summary>True when everything in the box is cut away.</summary>
        public bool Drops(float x0, float y0, float x1, float y1) => _active && _outline.Count > 0 && (_inverse ? BoxInside(x0, y0, x1, y1) : BoxApart(x0, y0, x1, y1));

        void Emit(int n)
        {
            int baseIndex = _outPos.Count / 2;
            for (int k = 0; k < n; k++)
            {
                _outPos.Add(_a[k * 4]); _outPos.Add(_a[k * 4 + 1]);
                _outUv.Add(_a[k * 4 + 2]); _outUv.Add(_a[k * 4 + 3]);
            }
            for (int k = 1; k < n - 1; k++) { _outIdx.Add((ushort)baseIndex); _outIdx.Add((ushort)(baseIndex + k)); _outIdx.Add((ushort)(baseIndex + k + 1)); }
        }

        public ReadOnlySpan<float> Positions => CollectionsMarshal.AsSpan(_outPos);
        public ReadOnlySpan<float> Uvs => CollectionsMarshal.AsSpan(_outUv);
        public ReadOnlySpan<ushort> Indices => CollectionsMarshal.AsSpan(_outIdx);

        /// <summary>Clips triangles (positions and uvs as x, y pairs); the result is in <see cref="Positions"/>, <see cref="Uvs"/>, <see cref="Indices"/>.</summary>
        public void Clip(ReadOnlySpan<float> pos, ReadOnlySpan<float> uv, ReadOnlySpan<ushort> idx)
        {
            _outPos.Clear(); _outUv.Clear(); _outIdx.Clear();
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int i0 = idx[t], i1 = idx[t + 1], i2 = idx[t + 2];
                float x0 = pos[i0 * 2], y0 = pos[i0 * 2 + 1], x1 = pos[i1 * 2], y1 = pos[i1 * 2 + 1], x2 = pos[i2 * 2], y2 = pos[i2 * 2 + 1];
                float bx0 = MathF.Min(x0, MathF.Min(x1, x2)), by0 = MathF.Min(y0, MathF.Min(y1, y2));
                float bx1 = MathF.Max(x0, MathF.Max(x1, x2)), by1 = MathF.Max(y0, MathF.Max(y1, y2));
                bool apart = BoxApart(bx0, by0, bx1, by1);
                bool inside = !apart && ((_hasInner && bx0 >= _ix0 && bx1 <= _ix1 && by0 >= _iy0 && by1 <= _iy1)
                                         || (InOutline(x0, y0) && InOutline(x1, y1) && InOutline(x2, y2) && (_convex || !EdgesCross(x0, y0, x1, y1, x2, y2))));
                bool keep = _inverse ? apart : inside, drop = _inverse ? inside : apart;
                if (drop) continue;
                if (keep || (_convex && !_inverse))
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = idx[t + k];
                        _a[k * 4] = pos[vi * 2]; _a[k * 4 + 1] = pos[vi * 2 + 1]; _a[k * 4 + 2] = uv[vi * 2]; _a[k * 4 + 3] = uv[vi * 2 + 1];
                    }
                    int n = 3;
                    if (!keep)
                        for (int e = 0; e < _outline.Count && n > 0; e++)
                        {
                            var a = _outline[e]; var b = _outline[(e + 1) % _outline.Count];
                            n = ClipEdge(_a, n, a.X, a.Y, b.X, b.Y, ref _b);
                            (_a, _b) = (_b, _a);
                        }
                    if (n >= 3) Emit(n);
                    continue;
                }
                var s408 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pieces);
                for (int i408 = 0; i408 < s408.Length; i408++)
                {
                    var piece = s408[i408];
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
                    Emit(n);
                }
            }
        }

        readonly List<float> _outV = new();
        float[] _ia = new float[64], _ib = new float[64];
        /// <summary>The result of <see cref="ClipInterleaved"/>: vertices of the same layout as the input.</summary>
        public ReadOnlySpan<float> InterleavedVertices => CollectionsMarshal.AsSpan(_outV);

        /// <summary>
        /// Clips triangles whose vertices carry <paramref name="stride"/> numbers each (x, y first; the rest - texture
        /// coordinates, colours - interpolated along with them) in one pass. Result: <see cref="InterleavedVertices"/>, <see cref="Indices"/>.
        /// </summary>
        public void ClipInterleaved(ReadOnlySpan<float> v, int stride, ReadOnlySpan<ushort> idx)
        {
            _outV.Clear(); _outIdx.Clear();
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int i0 = idx[t] * stride, i1 = idx[t + 1] * stride, i2 = idx[t + 2] * stride;
                float x0 = v[i0], y0 = v[i0 + 1], x1 = v[i1], y1 = v[i1 + 1], x2 = v[i2], y2 = v[i2 + 1];
                float bx0 = MathF.Min(x0, MathF.Min(x1, x2)), by0 = MathF.Min(y0, MathF.Min(y1, y2));
                float bx1 = MathF.Max(x0, MathF.Max(x1, x2)), by1 = MathF.Max(y0, MathF.Max(y1, y2));
                bool apart = BoxApart(bx0, by0, bx1, by1);
                bool inside = !apart && ((_hasInner && bx0 >= _ix0 && bx1 <= _ix1 && by0 >= _iy0 && by1 <= _iy1)
                                         || (InOutline(x0, y0) && InOutline(x1, y1) && InOutline(x2, y2) && (_convex || !EdgesCross(x0, y0, x1, y1, x2, y2))));
                bool keep = _inverse ? apart : inside, drop = _inverse ? inside : apart;
                if (drop) continue;
                if (_ia.Length < 3 * stride) _ia = new float[3 * stride * 4];
                v.Slice(i0, stride).CopyTo(_ia.AsSpan(0)); v.Slice(i1, stride).CopyTo(_ia.AsSpan(stride)); v.Slice(i2, stride).CopyTo(_ia.AsSpan(2 * stride));
                if (keep || (_convex && !_inverse))
                {
                    int n = 3;
                    if (!keep)
                        for (int e = 0; e < _outline.Count && n > 0; e++)
                        {
                            var a = _outline[e]; var b = _outline[(e + 1) % _outline.Count];
                            n = ClipEdgeN(_ia, n, stride, a.X, a.Y, b.X, b.Y, ref _ib);
                            (_ia, _ib) = (_ib, _ia);
                        }
                    if (n >= 3) EmitN(_ia, n, stride);
                    continue;
                }
                // a non-convex or inverse outline: against each convex piece
                if (_saveTri.Length < 3 * stride) _saveTri = new float[3 * stride];
                Array.Copy(_ia, _saveTri, 3 * stride);
                var s471 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pieces);
                for (int i471 = 0; i471 < s471.Length; i471++)
                {
                    var piece = s471[i471];
                    if (_ia.Length < 3 * stride) _ia = new float[3 * stride * 4];
                    Array.Copy(_saveTri, _ia, 3 * stride);
                    int n = 3;
                    for (int e = 0; e < 3 && n > 0; e++)
                    {
                        n = ClipEdgeN(_ia, n, stride, piece[e * 2], piece[e * 2 + 1], piece[(e + 1) % 3 * 2], piece[(e + 1) % 3 * 2 + 1], ref _ib);
                        (_ia, _ib) = (_ib, _ia);
                    }
                    if (n >= 3) EmitN(_ia, n, stride);
                }
            }
        }
        float[] _saveTri = new float[64];

        void EmitN(float[] poly, int n, int stride)
        {
            int baseIndex = _outV.Count / stride;
            for (int k = 0; k < n * stride; k++) _outV.Add(poly[k]);
            for (int k = 1; k < n - 1; k++) { _outIdx.Add((ushort)baseIndex); _outIdx.Add((ushort)(baseIndex + k)); _outIdx.Add((ushort)(baseIndex + k + 1)); }
        }

        static int ClipEdgeN(float[] input, int n, int stride, float ex, float ey, float fx, float fy, ref float[] output)
        {
            if (output.Length < (n + 1) * stride) output = new float[(n + 4) * stride * 2];
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float sx = input[i * stride], sy = input[i * stride + 1], px = input[j * stride], py = input[j * stride + 1];
                float ds = (fx - ex) * (sy - ey) - (fy - ey) * (sx - ex);
                float dp = (fx - ex) * (py - ey) - (fy - ey) * (px - ex);
                bool sIn = ds >= 0, pIn = dp >= 0;
                if (sIn) { Array.Copy(input, i * stride, output, m * stride, stride); m++; }
                if (sIn != pIn)
                {
                    float t = ds / (ds - dp);
                    for (int c = 0; c < stride; c++) output[m * stride + c] = input[i * stride + c] + (input[j * stride + c] - input[i * stride + c]) * t;
                    m++;
                }
            }
            return m;
        }

        /// <summary>Whether a triangle's edges cross the (non-convex) outline: its corners inside do not then mean it is inside.</summary>
        bool EdgesCross(float x0, float y0, float x1, float y1, float x2, float y2)
        {
            static bool Seg(float ax, float ay, float bx, float by, Vector2 c, Vector2 d)
            {
                float d1 = (d.X - c.X) * (ay - c.Y) - (d.Y - c.Y) * (ax - c.X), d2 = (d.X - c.X) * (by - c.Y) - (d.Y - c.Y) * (bx - c.X);
                float d3 = (bx - ax) * (c.Y - ay) - (by - ay) * (c.X - ax), d4 = (bx - ax) * (d.Y - ay) - (by - ay) * (d.X - ax);
                return d1 * d2 < 0 && d3 * d4 < 0;
            }
            for (int i = 0; i < _outline.Count; i++)
            {
                var c = _outline[i]; var d = _outline[(i + 1) % _outline.Count];
                if (Seg(x0, y0, x1, y1, c, d) || Seg(x1, y1, x2, y2, c, d) || Seg(x2, y2, x0, y0, c, d)) return true;
            }
            return false;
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
                    var s585 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(v);
                    for (int i585 = 0; i585 < s585.Length; i585++)
                    { var p = s585[i585];
                        if (p != a && p != b && p != c && InTri(p, a, b, c)) { empty = false; break; }
                    }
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
