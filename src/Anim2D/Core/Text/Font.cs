using System;
using System.Collections.Generic;
using System.Text;

namespace Anim2D
{
    /// <summary>A variable font's axis: its tag ('wght', 'wdth', ...), smallest, default and largest value.</summary>
    public readonly record struct FontAxis(string Tag, float Min, float Default, float Max);

    /// <summary>
    /// A TrueType font read in C# (plan M9, no native library): the character map (formats 4 and 12), metrics, kerning from
    /// the GPOS table's pair adjustments (formats 1 and 2, through extension lookups too) or an old 'kern' table, and glyph
    /// outlines (simple and composite glyphs) as cubic contours in font units, y up. CFF outlines (.otf with 'OTTO') are not
    /// read. A font is shared, read only after loading, and safe to use from several threads.
    /// </summary>
    public sealed class Font
    {
        readonly byte[] _d;
        readonly Dictionary<string, (int off, int len)> _tables = new(StringComparer.Ordinal);
        readonly int _loca, _glyf, _hmtx, _numHMetrics, _glyphCount, _cmap;
        readonly bool _longLoca;
        int _cmapKind;          // 4 or 12
        readonly Dictionary<int, int> _cmapCache = new();
        readonly Dictionary<int, ShapeContour[]> _outlines = new();
        readonly Dictionary<int, (float x0, float y0, float x1, float y1)> _boxes = new();
        // kerning: (left, right) glyph pairs, and class-based pair sets
        readonly Dictionary<long, short> _pairs = new();
        readonly List<ClassKern> _classKerns = new();
        // variable fonts: the axes, and for an instance its place on them (normalized, -1..1) and the advances it changes
        readonly FontAxis[] _axes = Array.Empty<FontAxis>();
        readonly float[]? _coords;
        readonly Dictionary<int, int> _advances = new();
        readonly Dictionary<string, Font> _instances = new(StringComparer.Ordinal);
        readonly Font? _base;

        public string Name { get; }
        public int UnitsPerEm { get; }
        /// <summary>Above the baseline (positive), below it (negative), the extra gap between lines: font units.</summary>
        public int Ascender { get; }
        public int Descender { get; }
        public int LineGap { get; }
        public int GlyphCount => _glyphCount;

        public static Font Load(byte[] ttf, string name = "font") => new(ttf, name);

        /// <summary>A variable font's axes (weight 'wght', width 'wdth', ...): empty for a plain font.</summary>
        public IReadOnlyList<FontAxis> Axes => _axes;

        /// <summary>
        /// The font at a place on its axes (tag → value in the axis's own units, e.g. wght 700); axes not given stay at their
        /// default. The same instance for the same values (kept); the font itself when it has no axes or nothing changes.
        /// </summary>
        public Font Instance(IReadOnlyDictionary<string, float>? axes)
        {
            var root = _base ?? this;
            if (axes == null || axes.Count == 0 || root._axes.Length == 0) return root;
            var key = new StringBuilder();
            var coords = new float[root._axes.Length];
            bool any = false;
            for (int i = 0; i < root._axes.Length; i++)
            {
                var a = root._axes[i];
                float v = axes.TryGetValue(a.Tag, out var given) ? Math.Clamp(given, a.Min, a.Max) : a.Default;
                coords[i] = root.Normalize(i, v);
                if (coords[i] != 0) any = true;
                key.Append(a.Tag).Append('=').Append(v.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }
            if (!any) return root;
            lock (root._instances)
            {
                if (root._instances.TryGetValue(key.ToString(), out var f)) return f;
                f = new Font(root, coords, root.Name + "@" + key);
                root._instances[key.ToString()] = f;
                return f;
            }
        }

        /// <summary>An instance: the same tables, its own place on the axes and its own caches.</summary>
        Font(Font root, float[] coords, string name)
        {
            _d = root._d; _tables = root._tables; Name = name;
            _loca = root._loca; _glyf = root._glyf; _hmtx = root._hmtx; _numHMetrics = root._numHMetrics; _glyphCount = root._glyphCount;
            _cmap = root._cmap; _longLoca = root._longLoca; _cmapKind = root._cmapKind;
            UnitsPerEm = root.UnitsPerEm; Ascender = root.Ascender; Descender = root.Descender; LineGap = root.LineGap;
            _pairs = root._pairs; _classKerns = root._classKerns; _axes = root._axes;
            _coords = coords; _base = root;
        }

        float Normalize(int axis, float v)
        {
            var a = _axes[axis];
            float n = v < a.Default ? (a.Default > a.Min ? (v - a.Default) / (a.Default - a.Min) : 0)
                    : v > a.Default ? (a.Max > a.Default ? (v - a.Default) / (a.Max - a.Default) : 0) : 0;
            n = Math.Clamp(n, -1, 1);
            // the font's own mapping of the axis ('avar'), segment by segment
            if (_tables.TryGetValue("avar", out var avar))
            {
                int o = avar.off + 8;
                for (int i = 0; i < _axes.Length && o + 2 <= avar.off + avar.len; i++)
                {
                    int pairs = U16(o);
                    if (i == axis && pairs > 1)
                    {
                        float pf = F2(o + 2), pt = F2(o + 4);
                        if (n <= pf) return pt;
                        for (int k = 1; k < pairs; k++)
                        {
                            float f = F2(o + 2 + k * 4), t = F2(o + 4 + k * 4);
                            if (n <= f) return f > pf ? pt + (t - pt) * (n - pf) / (f - pf) : t;
                            pf = f; pt = t;
                        }
                        return pt;
                    }
                    o += 2 + pairs * 4;
                }
            }
            return n;
        }

        float F2(int o) => S16(o) / 16384f;

        FontAxis[] ReadAxes()
        {
            if (!_tables.TryGetValue("fvar", out var fv) || !_tables.ContainsKey("gvar")) return Array.Empty<FontAxis>();
            int o = fv.off, at = o + U16(o + 4), n = U16(o + 8), size = U16(o + 10);
            var axes = new FontAxis[n];
            for (int i = 0; i < n; i++)
            {
                int r = at + i * size;
                axes[i] = new FontAxis(Encoding.ASCII.GetString(_d, r, 4), (int)U32(r + 4) / 65536f, (int)U32(r + 8) / 65536f, (int)U32(r + 12) / 65536f);
            }
            return axes;
        }

        Font(byte[] d, string name)
        {
            _d = d;
            Name = name;
            if (d.Length < 12) throw new FormatException("not a font file");
            uint tag = U32(0);
            if (tag == 0x4F54544F) throw new FormatException($"{name}: CFF outlines (OpenType 'OTTO') are not read: use a TrueType (.ttf) font");
            if (tag == 0x74746366) throw new FormatException($"{name}: a font collection (.ttc): pick one font of it");
            int n = U16(4);
            for (int i = 0; i < n; i++)
            {
                int r = 12 + i * 16;
                _tables[Encoding.ASCII.GetString(d, r, 4)] = ((int)U32(r + 8), (int)U32(r + 12));
            }
            foreach (var t in new[] { "head", "hhea", "hmtx", "maxp", "cmap", "loca", "glyf" })
                if (!_tables.ContainsKey(t)) throw new FormatException($"{name}: no '{t}' table" + (t == "glyf" ? " (CFF outlines are not read)" : ""));
            int head = _tables["head"].off;
            UnitsPerEm = U16(head + 18);
            _longLoca = S16(head + 50) == 1;
            int hhea = _tables["hhea"].off;
            Ascender = S16(hhea + 4); Descender = S16(hhea + 6); LineGap = S16(hhea + 8);
            _numHMetrics = U16(hhea + 34);
            _glyphCount = U16(_tables["maxp"].off + 4);
            _hmtx = _tables["hmtx"].off; _loca = _tables["loca"].off; _glyf = _tables["glyf"].off;
            _cmap = FindCmap();
            _axes = ReadAxes();
            if (_tables.TryGetValue("GPOS", out var gpos)) ReadGposKerning(gpos.off);
            else if (_tables.TryGetValue("kern", out var kern)) ReadKern(kern.off);
        }

        // ── Bytes ──
        int U16(int o) => (_d[o] << 8) | _d[o + 1];
        short S16(int o) => (short)U16(o);
        uint U32(int o) => (uint)((_d[o] << 24) | (_d[o + 1] << 16) | (_d[o + 2] << 8) | _d[o + 3]);

        // ── Characters to glyphs ──
        int FindCmap()
        {
            int c = _tables["cmap"].off, n = U16(c + 2), best = -1, bestRank = -1;
            for (int i = 0; i < n; i++)
            {
                int pid = U16(c + 4 + i * 8), eid = U16(c + 6 + i * 8);
                int off = c + (int)U32(c + 8 + i * 8);
                int fmt = U16(off);
                // full Unicode (format 12) first, then the basic plane (format 4)
                int rank = fmt == 12 && (pid == 0 || (pid == 3 && eid == 10)) ? 3 : fmt == 4 && (pid == 0 || (pid == 3 && eid == 1)) ? 2 : -1;
                if (rank > bestRank) { bestRank = rank; best = off; _cmapKind = fmt; }
            }
            if (best < 0) throw new FormatException($"{Name}: no Unicode character map");
            return best;
        }

        /// <summary>The glyph drawn for a character (0: the font has none).</summary>
        public int GlyphIndex(int codepoint)
        {
            lock (_cmapCache)
            {
                if (_cmapCache.TryGetValue(codepoint, out int g)) return g;
                g = _cmapKind == 12 ? Cmap12(codepoint) : Cmap4(codepoint);
                _cmapCache[codepoint] = g;
                return g;
            }
        }

        int Cmap4(int cp)
        {
            if (cp > 0xFFFF) return 0;
            int o = _cmap, segX2 = U16(o + 6);
            int ends = o + 14, starts = ends + segX2 + 2, deltas = starts + segX2, ranges = deltas + segX2;
            int lo = 0, hi = segX2 / 2 - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                int end = U16(ends + mid * 2), start = U16(starts + mid * 2);
                if (cp > end) lo = mid + 1;
                else if (cp < start) hi = mid - 1;
                else
                {
                    int delta = S16(deltas + mid * 2), ro = U16(ranges + mid * 2);
                    if (ro == 0) return (cp + delta) & 0xFFFF;
                    int at = ranges + mid * 2 + ro + (cp - start) * 2;
                    int g = U16(at);
                    return g == 0 ? 0 : (g + delta) & 0xFFFF;
                }
            }
            return 0;
        }

        int Cmap12(int cp)
        {
            int o = _cmap, n = (int)U32(o + 12);
            int lo = 0, hi = n - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2, g = o + 16 + mid * 12;
                uint start = U32(g), end = U32(g + 4);
                if (cp < start) hi = mid - 1;
                else if (cp > end) lo = mid + 1;
                else return (int)(U32(g + 8) + (cp - start));
            }
            return 0;
        }

        /// <summary>Every character the font maps (for glyph subsets).</summary>
        public IEnumerable<int> Characters()
        {
            if (_cmapKind == 12)
            {
                int n = (int)U32(_cmap + 12);
                for (int i = 0; i < n; i++)
                {
                    int g = _cmap + 16 + i * 12;
                    for (uint c = U32(g); c <= U32(g + 4); c++) yield return (int)c;
                }
                yield break;
            }
            int segX2 = U16(_cmap + 6), ends = _cmap + 14, starts = ends + segX2 + 2;
            for (int s = 0; s < segX2 / 2; s++)
                for (int c = U16(starts + s * 2); c <= U16(ends + s * 2) && c < 0xFFFF; c++)
                    if (Cmap4(c) != 0) yield return c;
        }

        // ── Metrics ──
        /// <summary>How far the pen moves after a glyph, in font units.</summary>
        public int Advance(int glyph)
        {
            if (_numHMetrics == 0) return 0;
            int adv = U16(_hmtx + Math.Min(glyph, _numHMetrics - 1) * 4);
            if (_coords == null) return adv;
            lock (_advances)
            {
                if (_advances.TryGetValue(glyph, out int a)) return a;
                // the variation of the advance: the phantom points' x deltas (right minus left)
                int points = PointCount(glyph);
                var d = Deltas(glyph, points + 4, null);
                a = d == null ? adv : adv + (int)MathF.Round(d.Value.dx[points + 1] - d.Value.dx[points]);
                _advances[glyph] = a;
                return a;
            }
        }

        /// <summary>How many outline points (or, for a composite, parts) a glyph has: what its variation deltas number.</summary>
        int PointCount(int glyph)
        {
            int at = GlyphOffset(glyph, out _);
            if (at < 0) return 0;
            int contours = S16(at);
            if (contours > 0) return U16(at + 10 + (contours - 1) * 2) + 1;
            if (contours == 0) return 0;
            int n = 0, q = at + 10;
            while (true)
            {
                int flags = U16(q);
                n++;
                q += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                if ((flags & 0x20) == 0) break;
            }
            return n;
        }

        /// <summary>
        /// The instance's point deltas for a glyph ('gvar'): x and y per point (the glyph's points then four phantom points),
        /// or null when nothing moves. <paramref name="orig"/> (the points' own places, x then y) lets untouched points be
        /// interpolated (IUP); without it they stay put.
        /// </summary>
        (float[] dx, float[] dy)? Deltas(int glyph, int count, (int[] xs, int[] ys, int[] ends)? orig)
        {
            if (_coords == null || !_tables.TryGetValue("gvar", out var gv) || count == 0) return null;
            int g = gv.off, axisCount = U16(g + 4), sharedCount = U16(g + 6), glyphs = U16(g + 12), flags = U16(g + 14);
            if (glyph >= glyphs || axisCount != _coords.Length) return null;
            int shared = g + (int)U32(g + 8), dataStart = g + (int)U32(g + 16);
            int a, b;
            if ((flags & 1) != 0) { a = (int)U32(g + 20 + glyph * 4); b = (int)U32(g + 24 + glyph * 4); }
            else { a = U16(g + 20 + glyph * 2) * 2; b = U16(g + 22 + glyph * 2) * 2; }
            if (b <= a) return null;
            int vd = dataStart + a;
            int tupleCount = U16(vd), countFlags = tupleCount;
            tupleCount &= 0x0FFF;
            int serialized = vd + U16(vd + 2);
            int[]? sharedPoints = null;
            int sp = serialized;
            if ((countFlags & 0x8000) != 0) sharedPoints = ReadPoints(ref sp);
            var dx = new float[count]; var dy = new float[count];
            bool moved = false;
            int header = vd + 4, data = sp;
            Span<float> peak = stackalloc float[axisCount], start = stackalloc float[axisCount], end = stackalloc float[axisCount];
            for (int t = 0; t < tupleCount; t++)
            {
                int size = U16(header), index = U16(header + 2);
                int h = header + 4;
                if ((index & 0x8000) != 0) { for (int i = 0; i < axisCount; i++) peak[i] = F2(h + i * 2); h += axisCount * 2; }
                else { int si = index & 0x0FFF; if (si >= sharedCount) return null; for (int i = 0; i < axisCount; i++) peak[i] = F2(shared + (si * axisCount + i) * 2); }
                bool inter = (index & 0x4000) != 0;
                if (inter) { for (int i = 0; i < axisCount; i++) { start[i] = F2(h + i * 2); end[i] = F2(h + axisCount * 2 + i * 2); } h += axisCount * 4; }
                header = h;
                float scalar = 1;
                for (int i = 0; i < axisCount && scalar != 0; i++)
                {
                    float p = peak[i], v = _coords[i];
                    if (p == 0) continue;
                    if (v == 0) { scalar = 0; break; }
                    if (inter)
                    {
                        if (v < start[i] || v > end[i]) scalar = 0;
                        else if (v < p) scalar *= p == start[i] ? 1 : (v - start[i]) / (p - start[i]);
                        else if (v > p) scalar *= p == end[i] ? 1 : (end[i] - v) / (end[i] - p);
                    }
                    else if (v < MathF.Min(0, p) || v > MathF.Max(0, p)) scalar = 0;
                    else scalar *= v / p;
                }
                int tupleData = data;
                data += size;
                if (scalar == 0) continue;
                int q = tupleData;
                int[]? points = (index & 0x2000) != 0 ? ReadPoints(ref q) : sharedPoints;
                int n = points == null || points.Length == 0 ? count : points.Length;
                var xd = ReadDeltas(ref q, n); var yd = ReadDeltas(ref q, n);
                if (points == null || points.Length == 0)
                {
                    for (int i = 0; i < count && i < n; i++) { dx[i] += xd[i] * scalar; dy[i] += yd[i] * scalar; }
                }
                else
                {
                    // only some points: the rest of each contour interpolated from them (IUP)
                    var tx = new float[count]; var ty = new float[count]; var touched = new bool[count];
                    for (int i = 0; i < n; i++) if (points[i] < count) { tx[points[i]] += xd[i]; ty[points[i]] += yd[i]; touched[points[i]] = true; }
                    if (orig is { } o) Iup(tx, ty, touched, o.xs, o.ys, o.ends);
                    for (int i = 0; i < count; i++) { dx[i] += tx[i] * scalar; dy[i] += ty[i] * scalar; }
                }
                moved = true;
            }
            return moved ? (dx, dy) : null;
        }

        int[] ReadPoints(ref int p)
        {
            int n = _d[p++];
            if ((n & 0x80) != 0) n = ((n & 0x7F) << 8) | _d[p++];
            var pts = new int[n];
            int i = 0, last = 0;
            while (i < n)
            {
                int c = _d[p++];
                bool words = (c & 0x80) != 0;
                int run = (c & 0x7F) + 1;
                for (int k = 0; k < run && i < n; k++)
                {
                    int v = words ? U16(p) : _d[p];
                    p += words ? 2 : 1;
                    last += v;
                    pts[i++] = last;
                }
            }
            return pts;
        }

        float[] ReadDeltas(ref int p, int n)
        {
            var d = new float[n];
            int i = 0;
            while (i < n)
            {
                int c = _d[p++];
                int run = (c & 0x3F) + 1;
                if ((c & 0x80) != 0) { i += run; continue; }
                bool words = (c & 0x40) != 0;
                for (int k = 0; k < run && i < n; k++)
                {
                    d[i++] = words ? S16(p) : (sbyte)_d[p];
                    p += words ? 2 : 1;
                }
            }
            return d;
        }

        /// <summary>Untouched points of each contour moved by interpolating the touched ones around them (the 'IUP' of TrueType).</summary>
        static void Iup(float[] dx, float[] dy, bool[] touched, int[] xs, int[] ys, int[] ends)
        {
            int start = 0;
            for (int c = 0; c < ends.Length; c++)
            {
                int end = ends[c];
                int firstTouched = -1;
                for (int i = start; i <= end; i++) if (touched[i]) { firstTouched = i; break; }
                if (firstTouched >= 0)
                {
                    int count = end - start + 1;
                    int prev = firstTouched;
                    for (int k = 1; k <= count; k++)
                    {
                        int i = start + (firstTouched - start + k) % count;
                        if (!touched[i]) continue;
                        // the untouched points between prev and i
                        for (int m = start + (prev - start + 1) % count; m != i; m = start + (m - start + 1) % count)
                        {
                            dx[m] = Interp(xs[m], xs[prev], xs[i], dx[prev], dx[i]);
                            dy[m] = Interp(ys[m], ys[prev], ys[i], dy[prev], dy[i]);
                        }
                        prev = i;
                    }
                }
                start = end + 1;
            }
        }

        static float Interp(int v, int a, int b, float da, float db)
        {
            if (a == b) return da == db ? da : 0;
            if (a > b) { (a, b) = (b, a); (da, db) = (db, da); }
            if (v <= a) return da;
            if (v >= b) return db;
            return da + (db - da) * (v - a) / (b - a);
        }

        /// <summary>The extra space between two glyphs (font units, usually negative), from the font's kerning.</summary>
        public int Kerning(int left, int right)
        {
            if (_pairs.TryGetValue(((long)left << 32) | (uint)right, out var v)) return v;
            for (int i = 0; i < _classKerns.Count; i++)
            {
                var k = _classKerns[i];
                if (Coverage(k.Coverage, left) < 0) continue;
                int c1 = ClassOf(k.Class1, left), c2 = ClassOf(k.Class2, right);
                if (c1 < k.Count1 && c2 < k.Count2)
                {
                    int x = k.Values[c1 * k.Count2 + c2];
                    if (x != 0) return x;
                }
            }
            return 0;
        }

        sealed class ClassKern { public int Coverage, Class1, Class2, Count1, Count2; public short[] Values = Array.Empty<short>(); }

        void ReadGposKerning(int gpos)
        {
            int featureList = gpos + U16(gpos + 6), lookupList = gpos + U16(gpos + 8);
            var lookups = new SortedSet<int>();
            int nf = U16(featureList);
            for (int i = 0; i < nf; i++)
            {
                int rec = featureList + 2 + i * 6;
                if (Encoding.ASCII.GetString(_d, rec, 4) != "kern") continue;
                int f = featureList + U16(rec + 4), nl = U16(f + 2);
                for (int j = 0; j < nl; j++) lookups.Add(U16(f + 4 + j * 2));
            }
            foreach (int li in lookups)
            {
                if (li >= U16(lookupList)) continue;
                int l = lookupList + U16(lookupList + 2 + li * 2);
                int type = U16(l), ns = U16(l + 4);
                for (int s = 0; s < ns; s++)
                {
                    int sub = l + U16(l + 6 + s * 2), t = type;
                    if (t == 9) { t = U16(sub + 2); sub += (int)U32(sub + 4); }       // extension
                    if (t == 2) PairSubtable(sub);
                }
            }
        }

        static int ValueSize(int format) { int n = 0; for (int f = format; f != 0; f >>= 1) n += f & 1; return n * 2; }

        /// <summary>The x advance in a value record (0 when the record has none).</summary>
        short XAdvance(int rec, int format)
        {
            if ((format & 4) == 0) return 0;
            int at = rec + ((format & 1) != 0 ? 2 : 0) + ((format & 2) != 0 ? 2 : 0);
            return S16(at);
        }

        void PairSubtable(int sub)
        {
            int fmt = U16(sub), cov = sub + U16(sub + 2), vf1 = U16(sub + 4), vf2 = U16(sub + 6);
            int size1 = ValueSize(vf1), size2 = ValueSize(vf2);
            if (fmt == 1)
            {
                int nsets = U16(sub + 8);
                var firsts = CoverageGlyphs(cov);
                for (int i = 0; i < nsets && i < firsts.Count; i++)
                {
                    int set = sub + U16(sub + 10 + i * 2), n = U16(set);
                    for (int j = 0; j < n; j++)
                    {
                        int rec = set + 2 + j * (2 + size1 + size2);
                        short x = XAdvance(rec + 2, vf1);
                        if (x != 0) _pairs.TryAdd(((long)firsts[i] << 32) | (uint)U16(rec), x);
                    }
                }
            }
            else if (fmt == 2)
            {
                var k = new ClassKern { Coverage = cov, Class1 = sub + U16(sub + 8), Class2 = sub + U16(sub + 10), Count1 = U16(sub + 12), Count2 = U16(sub + 14) };
                k.Values = new short[k.Count1 * k.Count2];
                int rec = sub + 16;
                for (int a = 0; a < k.Count1; a++)
                    for (int b = 0; b < k.Count2; b++, rec += size1 + size2)
                        k.Values[a * k.Count2 + b] = XAdvance(rec, vf1);
                _classKerns.Add(k);
            }
        }

        List<int> CoverageGlyphs(int cov)
        {
            var o = new List<int>();
            int fmt = U16(cov), n = U16(cov + 2);
            if (fmt == 1) for (int i = 0; i < n; i++) o.Add(U16(cov + 4 + i * 2));
            else for (int i = 0; i < n; i++) { int r = cov + 4 + i * 6; for (int g = U16(r); g <= U16(r + 2); g++) o.Add(g); }
            return o;
        }

        int Coverage(int cov, int glyph)
        {
            int fmt = U16(cov), n = U16(cov + 2);
            if (fmt == 1)
            {
                int lo = 0, hi = n - 1;
                while (lo <= hi) { int m = (lo + hi) / 2, g = U16(cov + 4 + m * 2); if (g == glyph) return m; if (g < glyph) lo = m + 1; else hi = m - 1; }
                return -1;
            }
            for (int i = 0; i < n; i++) { int r = cov + 4 + i * 6; if (glyph >= U16(r) && glyph <= U16(r + 2)) return U16(r + 4) + glyph - U16(r); }
            return -1;
        }

        int ClassOf(int cd, int glyph)
        {
            int fmt = U16(cd);
            if (fmt == 1)
            {
                int start = U16(cd + 2), n = U16(cd + 4);
                return glyph >= start && glyph < start + n ? U16(cd + 6 + (glyph - start) * 2) : 0;
            }
            int nr = U16(cd + 2), lo = 0, hi = nr - 1;
            while (lo <= hi)
            {
                int m = (lo + hi) / 2, r = cd + 4 + m * 6;
                if (glyph < U16(r)) hi = m - 1; else if (glyph > U16(r + 2)) lo = m + 1; else return U16(r + 4);
            }
            return 0;
        }

        void ReadKern(int k)
        {
            int n = U16(k + 2), at = k + 4;
            for (int t = 0; t < n; t++)
            {
                int len = U16(at + 2), cov = U16(at + 4);
                if ((cov >> 8) == 0 && (cov & 1) == 1)
                {
                    int pairs = U16(at + 6);
                    for (int i = 0; i < pairs; i++)
                    {
                        int r = at + 14 + i * 6;
                        _pairs.TryAdd(((long)U16(r) << 32) | (uint)U16(r + 2), S16(r + 4));
                    }
                }
                at += len;
            }
        }

        // ── Outlines ──
        int GlyphOffset(int g, out int length)
        {
            length = 0;
            if (g < 0 || g >= _glyphCount) return -1;
            int a, b;
            if (_longLoca) { a = (int)U32(_loca + g * 4); b = (int)U32(_loca + g * 4 + 4); }
            else { a = U16(_loca + g * 2) * 2; b = U16(_loca + g * 2 + 2) * 2; }
            length = b - a;
            return length > 0 ? _glyf + a : -1;
        }

        /// <summary>A glyph's box in font units (empty: zeros).</summary>
        public (float x0, float y0, float x1, float y1) Box(int glyph)
        {
            lock (_boxes)
            {
                if (_boxes.TryGetValue(glyph, out var b)) return b;
                int o = GlyphOffset(glyph, out _);
                b = o < 0 ? (0, 0, 0, 0) : (S16(o + 2), S16(o + 4), S16(o + 6), S16(o + 8));
                _boxes[glyph] = b;
                return b;
            }
        }

        /// <summary>A glyph's outline as closed cubic contours in font units (y up). Cached; do not change the result.</summary>
        public ShapeContour[] Outline(int glyph)
        {
            lock (_outlines)
            {
                if (_outlines.TryGetValue(glyph, out var c)) return c;
                var pts = new List<(float x, float y, bool on, bool end)>();
                Points(glyph, 1, 0, 0, 1, 0, 0, pts, 0);
                c = ToContours(pts);
                _outlines[glyph] = c;
                return c;
            }
        }

        /// <summary>A glyph's points (on and off the curve, contour ends marked), through a 2 x 2 transform and an offset.</summary>
        void Points(int glyph, float a, float b, float c, float d, float dx, float dy, List<(float, float, bool, bool)> o, int depth)
        {
            int at = GlyphOffset(glyph, out _);
            if (at < 0 || depth > 8) return;
            int contours = S16(at);
            if (contours >= 0)
            {
                int ends = at + 10;
                int n = contours == 0 ? 0 : U16(ends + (contours - 1) * 2) + 1;
                int ins = ends + contours * 2, flagsAt = ins + 2 + U16(ins);
                var flags = new byte[n];
                int p = flagsAt;
                for (int i = 0; i < n;)
                {
                    byte f = _d[p++];
                    flags[i++] = f;
                    if ((f & 8) != 0) { int r = _d[p++]; while (r-- > 0 && i < n) flags[i++] = f; }
                }
                var xs = new int[n]; var ys = new int[n];
                int v = 0;
                for (int i = 0; i < n; i++)
                {
                    byte f = flags[i];
                    if ((f & 2) != 0) { int dv = _d[p++]; v += (f & 16) != 0 ? dv : -dv; }
                    else if ((f & 16) == 0) { v += S16(p); p += 2; }
                    xs[i] = v;
                }
                v = 0;
                for (int i = 0; i < n; i++)
                {
                    byte f = flags[i];
                    if ((f & 4) != 0) { int dv = _d[p++]; v += (f & 32) != 0 ? dv : -dv; }
                    else if ((f & 32) == 0) { v += S16(p); p += 2; }
                    ys[i] = v;
                }
                float[]? vx = null, vy = null;
                if (_coords != null)
                {
                    var endList = new int[contours];
                    for (int c2 = 0; c2 < contours; c2++) endList[c2] = U16(ends + c2 * 2);
                    var gd = Deltas(glyph, n + 4, (xs, ys, endList));
                    if (gd != null) { vx = gd.Value.dx; vy = gd.Value.dy; }
                }
                int ci = 0, end = contours > 0 ? U16(ends) : -1;
                for (int i = 0; i < n; i++)
                {
                    float x = xs[i] + (vx?[i] ?? 0), y = ys[i] + (vy?[i] ?? 0);
                    bool last = i == end;
                    o.Add((a * x + c * y + dx, b * x + d * y + dy, (flags[i] & 1) != 0, last));
                    if (last && ++ci < contours) end = U16(ends + ci * 2);
                }
                return;
            }
            // a composite: its parts placed by offsets (and scales); an instance moves the offsets by its deltas
            var cd = _coords != null ? Deltas(glyph, PointCount(glyph) + 4, null) : null;
            int part0 = 0;
            int q = at + 10;
            while (true)
            {
                int flags = U16(q), part = U16(q + 2);
                q += 4;
                float ox, oy;
                if ((flags & 1) != 0) { ox = S16(q); oy = S16(q + 2); q += 4; }
                else { ox = (sbyte)_d[q]; oy = (sbyte)_d[q + 1]; q += 2; }
                float pa = 1, pb = 0, pc = 0, pd = 1;
                if ((flags & 8) != 0) { pa = pd = S16(q) / 16384f; q += 2; }
                else if ((flags & 0x40) != 0) { pa = S16(q) / 16384f; pd = S16(q + 2) / 16384f; q += 4; }
                else if ((flags & 0x80) != 0) { pa = S16(q) / 16384f; pb = S16(q + 2) / 16384f; pc = S16(q + 4) / 16384f; pd = S16(q + 6) / 16384f; q += 8; }
                if ((flags & 2) == 0) { ox = 0; oy = 0; }      // points matched by number: rare, placed at the origin
                else if (cd != null) { ox += cd.Value.dx[part0]; oy += cd.Value.dy[part0]; }
                part0++;
                // the part's transform, then this glyph's
                float na = a * pa + c * pb, nb = b * pa + d * pb, nc = a * pc + c * pd, nd = b * pc + d * pd;
                float ndx = a * ox + c * oy + dx, ndy = b * ox + d * oy + dy;
                Points(part, na, nb, nc, nd, ndx, ndy, o, depth + 1);
                if ((flags & 0x20) == 0) break;
            }
        }

        /// <summary>Quadratic TrueType contours (implied on-curve points between two off-curve ones) as cubic knots.</summary>
        static ShapeContour[] ToContours(List<(float x, float y, bool on, bool end)> pts)
        {
            var o = new List<ShapeContour>();
            int start = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!pts[i].end) continue;
                int n = i - start + 1;
                if (n >= 2) o.Add(Contour(pts, start, n));
                start = i + 1;
            }
            return o.ToArray();
        }

        static ShapeContour Contour(List<(float x, float y, bool on, bool end)> pts, int start, int n)
        {
            // every point on the curve, with the quadratic control between each pair (or none for a straight segment)
            var on = new List<(float x, float y)>();
            var ctrl = new List<(float x, float y, bool has)>();
            int first = -1;
            for (int i = 0; i < n; i++) if (pts[start + i].on) { first = i; break; }
            (float x, float y) P(int i) { var p = pts[start + ((i % n) + n) % n]; return (p.x, p.y); }
            bool On(int i) => pts[start + ((i % n) + n) % n].on;
            int begin = first;
            if (first < 0)
            {
                // all off the curve: start at the midpoint of the first two
                var a0 = P(0); var b0 = P(1);
                on.Add(((a0.x + b0.x) / 2, (a0.y + b0.y) / 2));
                begin = 0;
                for (int k = 1; k <= n; k++)
                {
                    var c = P(k); var nx = P(k + 1);
                    ctrl.Add((c.x, c.y, true));
                    on.Add(((c.x + nx.x) / 2, (c.y + nx.y) / 2));
                }
            }
            else
            {
                on.Add(P(begin));
                for (int k = 1; k <= n; k++)
                {
                    int i = begin + k;
                    if (On(i)) { ctrl.Add((0, 0, false)); on.Add(P(i)); continue; }
                    var c = P(i);
                    if (On(i + 1)) { ctrl.Add((c.x, c.y, true)); on.Add(P(i + 1)); k++; }
                    else { var nx = P(i + 1); ctrl.Add((c.x, c.y, true)); on.Add(((c.x + nx.x) / 2, (c.y + nx.y) / 2)); }
                }
            }
            // on[last] == on[0] (closed): knots for on[0 .. m-1]
            int m = on.Count - 1;
            var k6 = new float[m * 6];
            for (int i = 0; i < m; i++)
            {
                var p = on[i];
                // out handle: two thirds of the way to this segment's control; in handle: from the previous segment's
                var cOut = ctrl[i]; var cIn = ctrl[(i - 1 + m) % m];
                var pn = on[i + 1]; var pp = on[(i - 1 + m) % m];
                float ox = cOut.has ? p.x + (cOut.x - p.x) * 2 / 3 : p.x, oy = cOut.has ? p.y + (cOut.y - p.y) * 2 / 3 : p.y;
                float ix = cIn.has ? p.x + (cIn.x - p.x) * 2 / 3 : p.x, iy = cIn.has ? p.y + (cIn.y - p.y) * 2 / 3 : p.y;
                k6[i * 6] = ix; k6[i * 6 + 1] = iy; k6[i * 6 + 2] = p.x; k6[i * 6 + 3] = p.y; k6[i * 6 + 4] = ox; k6[i * 6 + 5] = oy;
                _ = pn; _ = pp;
            }
            return new ShapeContour { Closed = true, Knots = k6 };
        }

        /// <summary>The raw table bytes (for glyph subsets at export), or null.</summary>
        public ReadOnlySpan<byte> Table(string tag) => _tables.TryGetValue(tag, out var t) ? _d.AsSpan(t.off, t.len) : default;
        public byte[] Bytes => _d;
    }
}
