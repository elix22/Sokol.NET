using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>
    /// The distance-field glyph atlas shared by all text (plan M9): each glyph drawn once, on first use, as a signed distance
    /// field (<see cref="Em"/> pixels to the em, <see cref="Spread"/> pixels of distance either side of the edge), shelf
    /// packed into one page that grows taller when full. The renderer uploads <see cref="Pixels"/> again when
    /// <see cref="Version"/> changes. The shader turns the distance into a smooth edge at any scale (DrawVertex dark alpha
    /// <see cref="SdfFlag"/>). Thread-safe.
    /// </summary>
    public static class GlyphAtlas
    {
        public const int Width = 1024;
        /// <summary>Pixels to the em in the atlas, and pixels of distance kept either side of an edge.</summary>
        public const int Em = 48, Spread = 6;
        /// <summary>The dark colour's alpha byte that marks distance-field text in a vertex.</summary>
        public const byte SdfFlag = 204;

        public static readonly TexturePage Page = new() { ImagePath = "anim2d-glyphs", Width = Width, Height = 256, Premultiplied = true };
        public static byte[] Pixels { get; private set; } = new byte[Width * 256 * 4];
        public static int Height => Page.Height;
        public static int Version { get; private set; } = 1;

        /// <summary>A glyph's place: its pixel rectangle in the atlas and, in em units, the box it covers around its origin.</summary>
        public readonly struct Entry
        {
            public readonly int X, Y, W, H;
            public readonly float Left, Bottom, Right, Top;
            public Entry(int x, int y, int w, int h, float l, float b, float r, float t) { X = x; Y = y; W = w; H = h; Left = l; Bottom = b; Right = r; Top = t; }
            public bool Empty => W == 0;
        }

        static readonly Dictionary<(Font, int), Entry> _entries = new();
        static int _shelfX, _shelfY, _shelfH;
        static readonly object _lock = new();

        /// <summary>The glyph's entry, drawn into the atlas first when new.</summary>
        public static Entry Get(Font font, int glyph)
        {
            lock (_lock)
            {
                if (_entries.TryGetValue((font, glyph), out var e)) return e;
                e = Make(font, glyph);
                _entries[(font, glyph)] = e;
                return e;
            }
        }

        /// <summary>Forgets every glyph (a font was dropped, a test): the page starts empty.</summary>
        public static void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
                _shelfX = _shelfY = _shelfH = 0;
                Page.Height = 256;
                Pixels = new byte[Width * 256 * 4];
                Version++;
                TextLive.AtlasEpoch++;
            }
        }

        static Entry Make(Font font, int glyph)
        {
            var (bx0, by0, bx1, by1) = font.Box(glyph);
            var contours = font.Outline(glyph);
            if (contours.Length == 0 || bx1 <= bx0 || by1 <= by0) return default;
            float k = Em / (float)font.UnitsPerEm;
            // the cell: the glyph's box in atlas pixels with the spread around it
            int w = (int)MathF.Ceiling((bx1 - bx0) * k) + Spread * 2, h = (int)MathF.Ceiling((by1 - by0) * k) + Spread * 2;
            if (w > Width) return default;
            if (_shelfX + w > Width) { _shelfY += _shelfH + 1; _shelfX = 0; _shelfH = 0; }
            while (_shelfY + h > Page.Height) Grow();
            int px = _shelfX, py = _shelfY;
            _shelfX += w + 1; _shelfH = Math.Max(_shelfH, h);

            // the outline in cell pixels (y down in the picture): line segments
            float ox = bx0 * k - Spread, oy = by1 * k + Spread;     // the cell's top left in scaled font space
            var segs = new List<Vector4>(256);
            for (int c = 0; c < contours.Length; c++)
            {
                var pts = VectorMesh.Flatten(contours[c], 0.2f / k);
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    segs.Add(new Vector4(a.X * k - ox, oy - a.Y * k, b.X * k - ox, oy - b.Y * k));
                }
            }
            var px4 = Pixels;
            for (int y = 0; y < h; y++)
            {
                float sy = y + 0.5f;
                for (int x = 0; x < w; x++)
                {
                    float sx = x + 0.5f;
                    float best = float.MaxValue;
                    int wind = 0;
                    for (int s = 0; s < segs.Count; s++)
                    {
                        var g = segs[s];
                        float vx = g.Z - g.X, vy = g.W - g.Y, l2 = vx * vx + vy * vy;
                        float t = l2 > 1e-12f ? Math.Clamp(((sx - g.X) * vx + (sy - g.Y) * vy) / l2, 0, 1) : 0;
                        float dx = g.X + vx * t - sx, dy = g.Y + vy * t - sy, d2 = dx * dx + dy * dy;
                        if (d2 < best) best = d2;
                        // the non-zero rule: crossings of a ray to the right
                        if ((g.Y <= sy) != (g.W <= sy))
                        {
                            float cx = g.X + (sy - g.Y) / (g.W - g.Y) * vx;
                            if (cx > sx) wind += g.W > g.Y ? 1 : -1;
                        }
                    }
                    float dist = MathF.Sqrt(best) * (wind != 0 ? 1 : -1);
                    byte v = (byte)Math.Clamp((int)MathF.Round((0.5f + dist / (2 * Spread)) * 255), 0, 255);
                    int i4 = ((py + y) * Width + px + x) * 4;
                    px4[i4] = v; px4[i4 + 1] = v; px4[i4 + 2] = v; px4[i4 + 3] = v;
                }
            }
            Version++;
            float em = font.UnitsPerEm;
            // the cell's box around the glyph's origin, in ems
            return new Entry(px, py, w, h, (bx0 * k - Spread) / Em, (by0 * k - Spread) / Em,
                             (bx0 * k - Spread + w) / Em, (by1 * k + Spread) / Em);
        }

        static void Grow()
        {
            int h = Page.Height * 2;
            var n = new byte[Width * h * 4];
            Array.Copy(Pixels, n, Pixels.Length);
            Pixels = n;
            Page.Height = h;
            Version++;
        }
    }
}
