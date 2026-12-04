using System;
using System.Numerics;

namespace Anim2D
{
    /// <summary>A slot's trail (plan M12): the points its place went through, newest last (a ring, reused).</summary>
    internal sealed class TrailState
    {
        public EffectAttachment? Attachment;
        public float[] X = new float[64], Y = new float[64], T = new float[64];
        public int Start, Count;

        public void Clear() { Start = 0; Count = 0; }

        public void Add(float x, float y, float t)
        {
            if (Count == X.Length)
            {
                // full: drop the oldest (the ring stays the size it grew to)
                Start = (Start + 1) % X.Length;
                Count--;
            }
            int i = (Start + Count) % X.Length;
            X[i] = x; Y[i] = y; T[i] = t;
            Count++;
        }

        public int At(int k) => (Start + k) % X.Length;
    }

    public sealed partial class SkeletonSlot
    {
        internal TrailState? Trail;
    }

    public sealed partial class DrawList
    {
        // The triangles of one effect, built here and handed to AddTriangles: grown when needed, never made per frame.
        float[] _fxPos = new float[256], _fxUv = new float[256];
        uint[] _fxLight = new uint[128], _fxDark = new uint[128];
        ushort[] _fxIdx = new ushort[384];
        int _fxV, _fxI;
        // a polyline: its points, half widths and, for a trail, a colour and an alpha at each point
        float[] _lx = new float[64], _ly = new float[64], _lw = new float[64], _lt = new float[64];
        float _fx0, _fy0, _fx1, _fy1;
        float[] _bx = new float[64], _by = new float[64];      // a bolt's points, for its branches
        // ribbons' cross sections (fractions of the half width); static: a constant stackalloc is not free in unoptimised code
        static readonly float[] Across2 = { -1, 1 }, Across3 = { -1, 0, 1 };

        /// <summary>A slot showing a beam, lightning or a trail: its triangles, in the slot's place in the draw order.</summary>
        void AddEffect(SkeletonInstance skeleton, SkeletonSlot slot, EffectAttachment fx, ref float bx0, ref float by0, ref float bx1, ref float by1)
        {
            var tint = skeleton.Color * slot.Color;
            if (tint.A <= 0f) return;
            var b = slot.Bone;
            var origin = b.LocalToWorld(new Vector2(fx.X, fx.Y));
            float angle = b.LocalToWorldRotation(fx.Rotation) * (MathF.PI / 180f);
            float scale = MathF.Sqrt(MathF.Abs(b.A * b.D - b.B * b.C));
            float time = skeleton.Time;
            _fxV = 0; _fxI = 0;
            _fx0 = _fy0 = float.MaxValue; _fx1 = _fy1 = float.MinValue;
            switch (fx.Kind)
            {
                case EffectKind.Beam: Beam(skeleton, fx, origin, angle, scale, time, tint); break;
                case EffectKind.Lightning: Lightning(skeleton, slot, fx, origin, angle, scale, time, tint); break;
                case EffectKind.Trail: Trail(slot, fx, origin, scale, time, tint); break;
            }
            if (_fxV == 0) return;
            bx0 = MathF.Min(bx0, _fx0); by0 = MathF.Min(by0, _fy0); bx1 = MathF.Max(bx1, _fx1); by1 = MathF.Max(by1, _fy1);
            if (Outside(_fx0, _fy0, _fx1, _fy1)) { Culled++; return; }
            // additive light when the slot says so; else blended over what is behind
            uint dark = slot.Data.Blend == SlotBlend.Additive ? new Rgba(0, 0, 0, 0).Pack() : Rgba.Black.Pack();
            for (int i = 0; i < _fxV; i++) _fxDark[i] = dark;
            var blend = slot.Data.Blend switch { SlotBlend.Multiply => BlendState.Multiply, SlotBlend.Screen => BlendState.Screen, _ => BlendState.Normal };
            AddTriangles(GradientRamps.Page, blend, _fxPos.AsSpan(0, _fxV * 2), _fxUv.AsSpan(0, _fxV * 2), _fxIdx.AsSpan(0, _fxI),
                         _fxLight.AsSpan(0, _fxV), _fxDark.AsSpan(0, _fxV));
        }

        // where a beam or lightning ends: its target bone's origin, else its length along its direction
        static Vector2 EndOf(SkeletonInstance skeleton, EffectAttachment fx, Vector2 origin, float angle, float scale, float length)
        {
            if (fx.Target.Length > 0 && skeleton.FindBone(fx.Target) is { } t) return new Vector2(t.WorldX, t.WorldY);
            return origin + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (length * scale);
        }

        void Beam(SkeletonInstance skeleton, EffectAttachment fx, Vector2 origin, float angle, float scale, float time, Rgba tint)
        {
            var v = fx.Values;
            float progress = Val(fx, "progress");
            var end = EndOf(skeleton, fx, origin, angle, scale, Val(fx, "length"));
            var axis = end - origin;
            float len = axis.Length() * progress;
            if (len < 1e-3f) return;
            var dir = axis / axis.Length();
            var normal = new Vector2(-dir.Y, dir.X);
            int segs = Math.Clamp((int)Val(fx, "segments"), 1, 256);
            float width = Val(fx, "width") * scale, taper = Val(fx, "taper");
            float wave = Val(fx, "wave") * scale, waveLen = MathF.Max(1f, Val(fx, "waveLength") * scale), waveSpeed = Val(fx, "waveSpeed");
            float flicker = Val(fx, "flicker"), flickerSpeed = Val(fx, "flickerSpeed");
            // the flicker: two sines at unrelated rates, 0 .. 1
            float n = 0.5f + 0.25f * MathF.Sin(time * flickerSpeed) + 0.25f * MathF.Sin(time * flickerSpeed * 0.37f + 1.3f);
            float bright = 1f - flicker * n;
            Room(segs + 1);
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs, s = t * len;
                // the wave grows from the source (the beam leaves it straight)
                float off = wave == 0 ? 0 : wave * t * MathF.Sin(MathF.Tau * s / waveLen - time * waveSpeed);
                var p = origin + dir * s + normal * off;
                _lx[i] = p.X; _ly[i] = p.Y;
                _lw[i] = 0.5f * width * (1f + (taper - 1f) * t) * (1f - 0.35f * flicker * n);
            }
            float core = Math.Clamp(Val(fx, "core"), 0f, 1f), mid = (1f + core) * 0.5f;
            var cc = Col(fx, "coreColor") * tint; cc.A *= bright;
            var gc = Col(fx, "glowColor") * tint; gc.A *= bright;
            var g0 = gc; g0.A = 0;
            Span<float> across = stackalloc float[] { -1, -mid, -core, core, mid, 1 };
            Span<uint> colors = stackalloc uint[] { g0.Pack(), gc.Pack(), cc.Pack(), cc.Pack(), gc.Pack(), g0.Pack() };
            Strip(segs + 1, across, colors, null);
        }

        void Lightning(SkeletonInstance skeleton, SkeletonSlot slot, EffectAttachment fx, Vector2 origin, float angle, float scale, float time, Rgba tint)
        {
            float progress = Val(fx, "progress");
            var end = EndOf(skeleton, fx, origin, angle, scale, Val(fx, "length"));
            var axis = end - origin;
            float full = axis.Length();
            if (full * progress < 1e-3f) return;
            int segs = Math.Clamp((int)Val(fx, "segments"), 2, 128);
            float jag = Val(fx, "jag") * scale, strikes = Val(fx, "strikes");
            // a new bolt each strike; the same bolt between strikes (and in every view of the frame)
            uint seed = (uint)(strikes > 0 ? (int)MathF.Floor(time * strikes) : 0) * 2654435761u ^ (uint)(slot.Data.Index * 40503 + 17);
            var cc = Col(fx, "color") * tint;
            var gc = Col(fx, "glowColor") * tint;
            var g0 = gc; g0.A = 0;
            float coreHalf = 0.5f * Val(fx, "width") * scale, glowHalf = 0.5f * Val(fx, "glowWidth") * scale;
            int mainPoints = Bolt(origin, end, segs, jag, progress, seed, coreHalf, glowHalf, cc, gc, g0);
            // the branches leave from points of the bolt as drawn (Bolt reuses _lx / _ly: keep them)
            if (_bx.Length < mainPoints) { Array.Resize(ref _bx, mainPoints * 2); Array.Resize(ref _by, mainPoints * 2); }
            Array.Copy(_lx, _bx, mainPoints); Array.Copy(_ly, _by, mainPoints);
            int branches = Math.Clamp((int)Val(fx, "branches"), 0, 16);
            float branchLen = Val(fx, "branchLength");
            var dir = axis / full;
            for (int k = 0; mainPoints >= 2 && k < branches; k++)
            {
                uint bs = Hash(seed, 1000u + (uint)k);
                float at = 0.15f + 0.6f * Unit(bs);                                   // where on the bolt it leaves
                if (at > progress) continue;
                float side = (Hash(bs, 7) & 1) == 0 ? 1f : -1f;
                float turn = side * (0.35f + 0.45f * Unit(Hash(bs, 3)));               // 20 to 45 degrees off
                int from = Math.Clamp((int)MathF.Round(at * segs), 1, mainPoints - 1);
                var start = new Vector2(_bx[from], _by[from]);
                float bl = full * branchLen * (1f - at);
                var bd = new Vector2(dir.X * MathF.Cos(turn) - dir.Y * MathF.Sin(turn), dir.X * MathF.Sin(turn) + dir.Y * MathF.Cos(turn));
                Bolt(start, start + bd * bl, Math.Max(2, segs / 2), jag * 0.6f, 1f, Hash(bs, 11), coreHalf * 0.6f, glowHalf * 0.6f, cc, gc, g0);
            }
        }

        /// <summary>A jagged bolt from a to b (drawn up to progress); returns how many points it has (in _lx / _ly).</summary>
        int Bolt(Vector2 a, Vector2 b, int segs, float jag, float progress, uint seed, float coreHalf, float glowHalf, Rgba cc, Rgba gc, Rgba g0)
        {
            var axis = b - a;
            float len = axis.Length();
            if (len < 1e-3f) return 0;
            var normal = new Vector2(-axis.Y, axis.X) / len;
            int n = Math.Max(2, (int)MathF.Ceiling(segs * progress) + 1);
            Room(n);
            for (int i = 0; i < n; i++)
            {
                float t = MathF.Min(i / (float)segs, progress);
                // the ends stay on the line; the middle wanders
                float off = i == 0 || t >= 1f ? 0f : jag * (Unit(Hash(seed, (uint)i)) * 2f - 1f) * MathF.Sin(MathF.PI * t);
                var p = a + axis * t + normal * off;
                _lx[i] = p.X; _ly[i] = p.Y;
            }
            Span<uint> glowColors = stackalloc uint[] { g0.Pack(), gc.Pack(), g0.Pack() };
            for (int i = 0; i < n; i++) _lw[i] = glowHalf;
            if (glowHalf > 0) Strip(n, Across3, glowColors, null);
            Span<uint> coreColors = stackalloc uint[] { cc.Pack(), cc.Pack() };
            for (int i = 0; i < n; i++) _lw[i] = coreHalf;
            if (coreHalf > 0) Strip(n, Across2, coreColors, null);
            return n;
        }

        void Trail(SkeletonSlot slot, EffectAttachment fx, Vector2 head, float scale, float time, Rgba tint)
        {
            var tr = slot.Trail ??= new TrailState();
            if (tr.Attachment != fx) { tr.Clear(); tr.Attachment = fx; }
            float life = MathF.Max(0.02f, Val(fx, "time")), spacing = MathF.Max(0.5f, Val(fx, "spacing") * scale);
            // time went back (a new play of the animation): start again
            if (tr.Count > 0 && tr.T[tr.At(tr.Count - 1)] > time) tr.Clear();
            while (tr.Count > 0 && time - tr.T[tr.At(0)] > life) { tr.Start = (tr.Start + 1) % tr.X.Length; tr.Count--; }
            if (tr.Count == 0) tr.Add(head.X, head.Y, time);
            else
            {
                int last = tr.At(tr.Count - 1);
                float dx = head.X - tr.X[last], dy = head.Y - tr.Y[last];
                if (dx * dx + dy * dy >= spacing * spacing)
                {
                    if (tr.Count == tr.X.Length && tr.X.Length < 1024) Grow(tr);
                    tr.Add(head.X, head.Y, time);
                }
            }
            int n = tr.Count + 1;                                   // the stored points, then the head where it is now
            if (n < 2) return;
            Room(n);
            float w0 = Val(fx, "widthStart") * scale * 0.5f, w1 = Val(fx, "widthEnd") * scale * 0.5f;
            var c0 = Col(fx, "colorStart") * tint; var c1 = Col(fx, "colorEnd") * tint;
            for (int k = 0; k < n; k++)
            {
                float x, y, t;
                if (k < tr.Count) { int i = tr.At(k); x = tr.X[i]; y = tr.Y[i]; t = tr.T[i]; }
                else { x = head.X; y = head.Y; t = time; }
                float age = Math.Clamp((time - t) / life, 0f, 1f);       // 0 at the head, 1 at the tail
                _lx[k] = x; _ly[k] = y; _lw[k] = w0 + (w1 - w0) * age; _lt[k] = age;
            }
            Strip(n, Across3, default, (c1, c0));
        }

        static void Grow(TrailState tr)
        {
            int size = tr.X.Length * 2;
            var x = new float[size]; var y = new float[size]; var t = new float[size];
            for (int k = 0; k < tr.Count; k++) { int i = tr.At(k); x[k] = tr.X[i]; y[k] = tr.Y[i]; t[k] = tr.T[i]; }
            tr.X = x; tr.Y = y; tr.T = t; tr.Start = 0;
        }

        /// <summary>
        /// A ribbon along the polyline (_lx, _ly; half widths _lw): one row of vertices across each point, at the fractions
        /// <paramref name="across"/> of the half width, coloured <paramref name="colors"/> - or, for a trail, the colour
        /// at each point's age (_lt) between <paramref name="ramp"/>'s two, the ribbon's edges clear.
        /// </summary>
        void Strip(int n, ReadOnlySpan<float> across, ReadOnlySpan<uint> colors, (Rgba Old, Rgba New)? ramp)
        {
            int p = across.Length, v0 = _fxV;
            Reserve(n * p, (n - 1) * (p - 1) * 6);
            float u = GradientRamps.WhiteU, vv = GradientRamps.RowV(0);
            for (int i = 0; i < n; i++)
            {
                // the normal at a point: across the mean of its two segments (a smooth joint)
                int a = Math.Max(0, i - 1), b = Math.Min(n - 1, i + 1);
                float tx = _lx[b] - _lx[a], ty = _ly[b] - _ly[a];
                float tl = MathF.Sqrt(tx * tx + ty * ty);
                float nx = tl > 1e-6f ? -ty / tl : 0f, ny = tl > 1e-6f ? tx / tl : 1f;
                uint mid = 0, edge = 0;
                if (ramp is { } r)
                {
                    var c = Rgba.Lerp(r.New, r.Old, _lt[i]);
                    mid = c.Pack(); c.A = 0; edge = c.Pack();
                }
                for (int k = 0; k < p; k++)
                {
                    int o = _fxV * 2;
                    float x = _lx[i] + nx * _lw[i] * across[k], y = _ly[i] + ny * _lw[i] * across[k];
                    _fxPos[o] = x; _fxPos[o + 1] = y;
                    _fxUv[o] = u; _fxUv[o + 1] = vv;
                    _fxLight[_fxV] = ramp != null ? (k == 0 || k == p - 1 ? edge : mid) : colors[k];
                    if (x < _fx0) _fx0 = x; if (x > _fx1) _fx1 = x; if (y < _fy0) _fy0 = y; if (y > _fy1) _fy1 = y;
                    _fxV++;
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int k = 0; k < p - 1; k++)
                {
                    int q = v0 + i * p + k;
                    _fxIdx[_fxI++] = (ushort)q; _fxIdx[_fxI++] = (ushort)(q + p); _fxIdx[_fxI++] = (ushort)(q + 1);
                    _fxIdx[_fxI++] = (ushort)(q + 1); _fxIdx[_fxI++] = (ushort)(q + p); _fxIdx[_fxI++] = (ushort)(q + p + 1);
                }
        }

        void Room(int points)
        {
            if (_lx.Length >= points) return;
            int size = Math.Max(points, _lx.Length * 2);
            Array.Resize(ref _lx, size); Array.Resize(ref _ly, size); Array.Resize(ref _lw, size); Array.Resize(ref _lt, size);
        }

        void Reserve(int vertices, int indices)
        {
            int v = _fxV + vertices, i = _fxI + indices;
            if (_fxLight.Length < v)
            {
                int size = Math.Max(v, _fxLight.Length * 2);
                Array.Resize(ref _fxPos, size * 2); Array.Resize(ref _fxUv, size * 2);
                Array.Resize(ref _fxLight, size); Array.Resize(ref _fxDark, size);
            }
            if (_fxIdx.Length < i) Array.Resize(ref _fxIdx, Math.Max(i, _fxIdx.Length * 2));
        }

        static float Val(EffectAttachment fx, string name) => EffectSettings.Find(fx.Kind, name) is { } s ? fx.Values[s.Offset] : 0f;

        static Rgba Col(EffectAttachment fx, string name) => fx.GetColor(name);

        static uint Hash(uint a, uint b)
        {
            uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u + (a << 6) + (a >> 2));
            h ^= h >> 16; h *= 0x85EBCA6Bu; h ^= h >> 13; h *= 0xC2B2AE35u; h ^= h >> 16;
            return h;
        }

        static float Unit(uint h) => (h & 0xFFFFFF) / 16777216f;
    }
}
