using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Anim2D
{
    /// <summary>
    /// Glyph subsets for shipping (plan M9): a copy of a TrueType font that keeps the outlines of only the glyphs some
    /// characters need (and the parts of composite glyphs they use), every other glyph left empty. Glyph numbers do not
    /// change, so the character map, metrics, kerning and the rest of the tables stay valid as they are; only the outline
    /// tables shrink. The text a game shows must use the characters given.
    /// </summary>
    public static class FontSubset
    {
        /// <summary>
        /// The characters text needs to show <paramref name="texts"/>: their own, the Arabic joining forms they take, mirrored
        /// brackets, the ellipsis, and printable ASCII (numbers and words a game sets at run time).
        /// </summary>
        public static SortedSet<int> CharactersFor(IEnumerable<string> texts)
        {
            var set = new SortedSet<int>();
            for (int c = 0x20; c <= 0x7E; c++) set.Add(c);
            set.Add(0x2026); set.Add(0x200E); set.Add(0x200F);
            foreach (var t in texts)
            {
                if (string.IsNullOrEmpty(t)) continue;
                Add(set, t);
                Add(set, Sokol.GUI.ArabicShaper.Shape(t));
            }
            return set;

            static void Add(SortedSet<int> s, string t)
            {
                for (int i = 0; i < t.Length; i++)
                {
                    int cp = char.IsHighSurrogate(t[i]) && i + 1 < t.Length ? char.ConvertToUtf32(t[i], t[++i]) : t[i];
                    s.Add(cp);
                    int m = Mirror(cp);
                    if (m != cp) s.Add(m);
                }
            }
        }

        static int Mirror(int c) => c switch { '(' => ')', ')' => '(', '[' => ']', ']' => '[', '{' => '}', '}' => '{', '<' => '>', '>' => '<', '«' => '»', '»' => '«', _ => c };

        /// <summary>The font's bytes with only the glyphs <paramref name="characters"/> need kept (glyph 0, the missing-letter box, always).</summary>
        public static byte[] Make(Font font, IEnumerable<int> characters)
        {
            var keep = new HashSet<int> { 0 };
            foreach (int c in characters) { int g = font.GlyphIndex(c); if (g != 0) keep.Add(g); }
            var src = font.Bytes;
            var tables = ReadTables(src);
            var (glyfOff, _) = tables["glyf"];
            var (locaOff, _) = tables["loca"];
            var (headOff, headLen) = tables["head"];
            bool longLoca = BinaryPrimitives.ReadInt16BigEndian(src.AsSpan(headOff + 50)) == 1;
            int n = font.GlyphCount;
            int Offset(int g) => longLoca ? (int)BinaryPrimitives.ReadUInt32BigEndian(src.AsSpan(locaOff + g * 4)) : BinaryPrimitives.ReadUInt16BigEndian(src.AsSpan(locaOff + g * 2)) * 2;
            // the parts of kept composite glyphs are kept too
            var stack = new Stack<int>(keep);
            while (stack.Count > 0)
            {
                int g = stack.Pop();
                if (g >= n) continue;
                int a = Offset(g), b = Offset(g + 1);
                if (b <= a) continue;
                int at = glyfOff + a;
                if (BinaryPrimitives.ReadInt16BigEndian(src.AsSpan(at)) >= 0) continue;
                int q = at + 10;
                while (true)
                {
                    int flags = BinaryPrimitives.ReadUInt16BigEndian(src.AsSpan(q)), part = BinaryPrimitives.ReadUInt16BigEndian(src.AsSpan(q + 2));
                    if (keep.Add(part)) stack.Push(part);
                    q += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                    if ((flags & 0x20) == 0) break;
                }
            }
            // new outline tables: kept glyphs copied (4-byte aligned), the rest empty; long offsets
            var glyf = new List<byte>();
            var loca = new byte[(n + 1) * 4];
            for (int g = 0; g < n; g++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(g * 4), (uint)glyf.Count);
                if (!keep.Contains(g)) continue;
                int a = Offset(g), b = Offset(g + 1);
                if (b <= a) continue;
                for (int i = a; i < b; i++) glyf.Add(src[glyfOff + i]);
                while ((glyf.Count & 3) != 0) glyf.Add(0);
            }
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(n * 4), (uint)glyf.Count);
            var head = src.AsSpan(headOff, headLen).ToArray();
            BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 1);         // long loca offsets
            BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0);         // checksum adjustment: set below

            var outTables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var (tag, (off, len)) in tables) outTables[tag] = src.AsSpan(off, len).ToArray();
            outTables["glyf"] = glyf.ToArray(); outTables["loca"] = loca; outTables["head"] = head;
            outTables.Remove("hdmx"); outTables.Remove("LTSH");               // per-glyph device tables: not needed
            return Write(outTables);
        }

        static Dictionary<string, (int off, int len)> ReadTables(byte[] d)
        {
            var t = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            int n = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(4));
            for (int i = 0; i < n; i++)
            {
                int r = 12 + i * 16;
                t[Encoding.ASCII.GetString(d, r, 4)] = ((int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(r + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(r + 12)));
            }
            return t;
        }

        static uint Sum(ReadOnlySpan<byte> b)
        {
            uint s = 0;
            for (int i = 0; i < b.Length; i += 4)
            {
                uint v = 0;
                for (int k = 0; k < 4; k++) v = (v << 8) | (i + k < b.Length ? b[i + k] : 0u);
                s += v;
            }
            return s;
        }

        static byte[] Write(SortedDictionary<string, byte[]> tables)
        {
            int n = tables.Count;
            int entrySelector = 0; while ((1 << (entrySelector + 1)) <= n) entrySelector++;
            int searchRange = (1 << entrySelector) * 16;
            int size = 12 + n * 16;
            foreach (var t in tables.Values) size += (t.Length + 3) & ~3;
            var o = new byte[size];
            BinaryPrimitives.WriteUInt32BigEndian(o, 0x00010000);
            BinaryPrimitives.WriteUInt16BigEndian(o.AsSpan(4), (ushort)n);
            BinaryPrimitives.WriteUInt16BigEndian(o.AsSpan(6), (ushort)searchRange);
            BinaryPrimitives.WriteUInt16BigEndian(o.AsSpan(8), (ushort)entrySelector);
            BinaryPrimitives.WriteUInt16BigEndian(o.AsSpan(10), (ushort)(n * 16 - searchRange));
            int at = 12 + n * 16, rec = 12, headAt = -1;
            foreach (var (tag, data) in tables)
            {
                Encoding.ASCII.GetBytes(tag, 0, 4, o, rec);
                BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(rec + 4), Sum(data));
                BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(rec + 8), (uint)at);
                BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(rec + 12), (uint)data.Length);
                data.CopyTo(o, at);
                if (tag == "head") headAt = at;
                at += (data.Length + 3) & ~3;
                rec += 16;
            }
            if (headAt >= 0) BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(headAt + 8), 0xB1B0AFBA - Sum(o));
            return o;
        }
    }
}
