using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Anim2D
{
    /// <summary>A letter placed by a <see cref="TextLayout"/>: its font and glyph, its pen origin on the baseline (text space, y up).</summary>
    public struct PlacedGlyph
    {
        public Font Font;
        public int Glyph;
        /// <summary>The pen origin on the baseline, and the em size (the text's units).</summary>
        public float X, Y, Size;
        /// <summary>The letter's own turn (degrees; text on a path).</summary>
        public float Rotation;
        public float Advance;
        public Rgba Color;
        public int Style;
        /// <summary>Where it came from in the text (UTF-16 index), and its letter, word and line in reading order.</summary>
        public int Char, Letter, Word, Line;
    }

    /// <summary>One laid-out line: its baseline, its horizontal span, the glyphs it holds.</summary>
    public struct LaidLine
    {
        public float Baseline, Left, Right, Top, Bottom;
        public int First, Count;
        public bool RightToLeft;
    }

    /// <summary>
    /// Text set into lines (plan M9): Arabic joining forms (the engine's ArabicShaper, presentation forms), the Unicode
    /// bidirectional order per line (BidiSharp, UAX #9, mirrored brackets), font fallback per letter, kerning (GPOS pairs),
    /// word wrap, alignment, the three sizings and four overflow modes, runs of styles, and text along a path. Made again
    /// only when the text or its settings change; never per frame.
    /// </summary>
    public sealed class TextLayout
    {
        public readonly List<PlacedGlyph> Glyphs = new();
        public readonly List<LaidLine> Lines = new();
        /// <summary>The box the text sets in (its own space; top left at 0, 0, y up): as wide and tall as sizing makes it.</summary>
        public float BoxWidth, BoxHeight;
        /// <summary>Glyphs outside the box are cut (Clip overflow).</summary>
        public bool Clip;
        /// <summary>The size factor Fit overflow chose (1: none).</summary>
        public float FitScale = 1;
        public int Letters, Words;
        /// <summary>Characters with no glyph in any of their style's fonts (drawn as nothing).</summary>
        public int Missing;

        /// <summary>What the layout was made from (made again when it changes).</summary>
        internal int Version = -1;
        internal string? Source;
        internal float SourceWidth = float.NaN;

        const char Ellipsis = '…';

        /// <summary>Lays <paramref name="text"/> out with the attachment's settings; fonts from <paramref name="data"/> or <see cref="Fonts"/>.</summary>
        public void Build(TextAttachment t, string text, SkeletonData? data) => Build(t, text, data, float.NaN, float.NaN);

        /// <summary>
        /// As <see cref="Build(TextAttachment, string, SkeletonData?)"/> with a layout box's width and height in place of the
        /// text's own (NaN: its own). <paramref name="measuring"/>: only the lines' sizes are wanted (a hug size).
        /// </summary>
        public void Build(TextAttachment t, string text, SkeletonData? data, float fitWidth, float fitHeight, bool measuring = false)
        {
            _fitW = measuring ? fitWidth : float.IsNaN(fitWidth) ? t.Width : fitWidth;
            _fitH = float.IsNaN(fitHeight) ? t.Height : fitHeight;
            _measuring = measuring;
            FitScale = 1;
            Make(t, text, data, 1);
            if (t.Sizing == TextSizing.Fixed && t.Overflow == TextOverflow.Fit && !Fits(t))
            {
                // the largest size that fits: halved until it does, then narrowed down
                float lo = 0.05f, hi = 1;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (lo + hi) / 2;
                    Make(t, text, data, mid);
                    if (Fits(t)) lo = mid; else hi = mid;
                }
                Make(t, text, data, lo);
                FitScale = lo;
            }
            Clip = t.Overflow == TextOverflow.Clip && t.Sizing == TextSizing.Fixed;
            if (t.Path != null) OnPath(t);
        }

        float _fitW, _fitH;
        bool _measuring;

        bool Fits(TextAttachment t)
        {
            if (Lines.Count == 0) return true;
            float bottom = Lines[^1].Bottom;
            if (-bottom > _fitH + 0.01f) return false;
            for (int i = 0; i < Lines.Count; i++) if (Lines[i].Right - Lines[i].Left > _fitW + 0.01f) return false;
            return true;
        }

        // scratch for one paragraph (layout is not per frame: plain lists are fine)
        readonly List<float> _widths = new();
        readonly List<int> _logical = new();
        readonly StringBuilder _line = new();
        // the plain route (no right-to-left or Arabic letters): scratch kept between builds, so a label that changes as a
        // list scrolls is laid out again without new arrays or strings
        int[] _identity = Array.Empty<int>(), _wordOf = Array.Empty<int>(), _letterOf = Array.Empty<int>();
        char[] _lineChars = Array.Empty<char>();

        int[] Identity(int n)
        {
            if (_identity.Length < n)
            {
                _identity = new int[Math.Max(n, _identity.Length * 2)];
                for (int i = 0; i < _identity.Length; i++) _identity[i] = i;
            }
            return _identity;
        }

        /// <summary>True when [a, b) of <paramref name="s"/> needs no Arabic joining and no bidirectional reordering.</summary>
        static bool Plain(string s, int a, int b)
        {
            for (int i = a; i < b; i++)
            {
                char c = s[i];
                if (c < 0x0590) continue;
                if (c <= 0x08FF || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFF) || c is '\u200E' or '\u200F'
                    || (c >= 0x202A && c <= 0x202E) || (c >= 0x2066 && c <= 0x2069) || char.IsSurrogate(c)) return false;
            }
            return true;
        }

        void Make(TextAttachment t, string text, SkeletonData? data, float scale)
        {
            Glyphs.Clear(); Lines.Clear(); _sources.Clear();
            Letters = Words = Missing = 0;
            // text on a path runs along it as one line (each paragraph a line further out)
            float maxWidth = _measuring ? _fitW : t.Sizing == TextSizing.AutoWidth || !t.Wrap || t.Path != null ? float.PositiveInfinity : _fitW;
            float y = 0;
            int start = 0, word = 0, letter = 0;
            while (start <= text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                string para = (start == 0 && end == text.Length ? text : text.Substring(start, end - start)).TrimEnd('\r');
                y = Paragraph(t, para, start, data, scale, maxWidth, y, ref word, ref letter);
                y -= t.ParagraphSpacing * scale;
                start = end + 1;
                if (end == text.Length) break;
            }
            Letters = letter; Words = word;
            if (t.Sizing == TextSizing.Fixed && t.Overflow == TextOverflow.Ellipsis && !_measuring) Ellipsize(t, data, scale);
            // the box, then the lines placed in it
            float widest = 0;
            for (int i = 0; i < Lines.Count; i++) widest = MathF.Max(widest, Lines[i].Right - Lines[i].Left);
            float contentH = Lines.Count > 0 ? -Lines[^1].Bottom : 0;
            BoxWidth = t.Sizing == TextSizing.AutoWidth || _measuring ? widest : _fitW;
            BoxHeight = t.Sizing == TextSizing.Fixed && !_measuring ? _fitH : contentH;
            float dy = t.Sizing != TextSizing.Fixed || _measuring ? 0 : t.VAlign switch
            {
                TextVAlign.Middle => -(_fitH - contentH) / 2,
                TextVAlign.Bottom => -(_fitH - contentH),
                _ => 0,
            };
            for (int li = 0; li < Lines.Count; li++)
            {
                var l = Lines[li];
                float w = l.Right - l.Left;
                var align = t.Align;
                // Start and End follow the paragraph's direction
                bool toRight = l.RightToLeft ? align == TextAlign.Start : align == TextAlign.End;
                float dx = align == TextAlign.Center ? (BoxWidth - w) / 2 : toRight ? BoxWidth - w : 0;
                dx -= l.Left;
                for (int g = l.First; g < l.First + l.Count; g++)
                {
                    var pg = Glyphs[g];
                    pg.X += dx; pg.Y += dy;
                    Glyphs[g] = pg;
                }
                l.Left += dx; l.Right += dx; l.Baseline += dy; l.Top += dy; l.Bottom += dy;
                Lines[li] = l;
            }
        }

        /// <summary>One paragraph's lines from <paramref name="y"/> (the top) down; returns the new top.</summary>
        float Paragraph(TextAttachment t, string para, int offset, SkeletonData? data, float scale, float maxWidth, float y, ref int word, ref int letter)
        {
            bool rtl = t.Direction == TextDirection.RightToLeft || (t.Direction == TextDirection.Auto && FirstStrongIsRtl(para));
            string shaped;
            int[] toLogical;
            if (Plain(para, 0, para.Length)) { shaped = para; toLogical = Identity(para.Length); }      // nothing to join
            else shaped = Sokol.GUI.ArabicShaper.Shape(para, out toLogical);
            // each shaped letter's width (for breaking; kerning is added once lines are ordered)
            _widths.Clear();
            for (int i = 0; i < shaped.Length; i++)
            {
                var style = t.StyleAt(offset + toLogical[i]);
                int cp = CodePoint(shaped, i, out int units);
                var (font, glyph) = Pick(style, cp, data);
                float w = font == null ? 0 : font.Advance(glyph) * style.Size * scale / font.UnitsPerEm + style.LetterSpacing * scale;
                _widths.Add(w);
                for (int u = 1; u < units; u++) { _widths.Add(0); i++; }
            }
            if (shaped.Length == 0)
            {
                // an empty paragraph still takes a line
                var (a, d, g) = Metrics(t.StyleAt(offset), data, scale);
                float h = (a - d + g) * t.LineHeight;
                Lines.Add(new LaidLine { Top = y, Baseline = y - a * t.LineHeight, Bottom = y - h, First = Glyphs.Count, Count = 0, RightToLeft = rtl });
                _sources.Add((shaped, toLogical, offset, 0, 0, rtl, y, word, letter));
                return y - h;
            }
            // greedy breaking at the chances (after spaces, after a hyphen, around ideographs)
            int lineStart = 0;
            while (lineStart < shaped.Length)
            {
                int lineEnd = lineStart, lastChance = -1;
                float width = 0;
                while (lineEnd < shaped.Length)
                {
                    char c = shaped[lineEnd];
                    float w = _widths[lineEnd];
                    bool space = c == ' ' || c == '\t' || c == '　';
                    if (!space && width + w > maxWidth && lineEnd > lineStart)
                    {
                        if (lastChance > lineStart) lineEnd = lastChance;
                        break;
                    }
                    width += w;
                    lineEnd++;
                    if (space || c == '-' || c == '‐' || IsIdeograph(c) || (lineEnd < shaped.Length && IsIdeograph(shaped[lineEnd]))) lastChance = lineEnd;
                }
                // spaces at the line's end hang outside it
                int visibleEnd = lineEnd;
                while (visibleEnd > lineStart && (shaped[visibleEnd - 1] == ' ' || shaped[visibleEnd - 1] == '\t')) visibleEnd--;
                y = Line(t, shaped, toLogical, offset, lineStart, visibleEnd, rtl, data, scale, y, ref word, ref letter);
                lineStart = lineEnd;
                while (lineStart < shaped.Length && shaped[lineStart] == ' ') lineStart++;
            }
            return y;
        }

        /// <summary>One line [a, b) of the shaped paragraph: ordered for display, placed from x = 0; returns the next line's top.</summary>
        float Line(TextAttachment t, string shaped, int[] toLogical, int offset, int a, int b, bool rtl, SkeletonData? data, float scale, float top,
                   ref int word, ref int letter, string? tail = null)
        {
            ReadOnlySpan<char> logicalLine, visual;
            int[] map;
            if (!rtl && Plain(shaped, a, b) && (tail == null || Plain(tail, 0, tail.Length)))
            {
                // left to right throughout: the order is the reading order (nothing new made)
                int n = 1 + (b - a) + (tail?.Length ?? 0);
                if (_lineChars.Length < n) _lineChars = new char[Math.Max(n, _lineChars.Length * 2)];
                _lineChars[0] = '\u200E';
                shaped.AsSpan(a, b - a).CopyTo(_lineChars.AsSpan(1));
                tail?.AsSpan().CopyTo(_lineChars.AsSpan(1 + b - a));
                logicalLine = visual = _lineChars.AsSpan(0, n);
                map = Identity(n);
            }
            else
            {
                _line.Clear();
                _line.Append(rtl ? '‏' : '‎');           // the paragraph's direction, fixed for this line
                _line.Append(shaped, a, b - a);
                if (tail != null) _line.Append(tail);
                string line = _line.ToString();
                var (v, m) = BidiSharp.Bidi.LogicalToVisualWithMap(line);
                logicalLine = line; visual = v; map = m;
            }
            int first = Glyphs.Count;
            float x = 0, ascent = 0, descent = 0, gap = 0;
            Font? prevFont = null; int prevGlyph = -1;
            // words and letters count in reading order: the line's letters numbered first, then placed in visual order
            int lineIndex = Lines.Count;
            int wordStart = word, letterStart = letter;
            if (_wordOf.Length < logicalLine.Length) { _wordOf = new int[Math.Max(logicalLine.Length, _wordOf.Length * 2)]; _letterOf = new int[_wordOf.Length]; }
            var wordOf = _wordOf;
            var letterOf = _letterOf;
            bool inWord = false;
            for (int i = 1; i < logicalLine.Length; i++)
            {
                char c = logicalLine[i];
                bool space = c == ' ' || c == '\t';
                if (!space && !inWord) { word++; inWord = true; }
                if (space) inWord = false;
                wordOf[i] = word - 1;
                letterOf[i] = letter;
                if (!space) letter++;
            }
            if (wordStart == word && logicalLine.Length > 1) word++;    // a line of spaces only still counts as one
            for (int v = 0; v < visual.Length; v++)
            {
                int li = map[v];
                if (li == 0) continue;               // the direction mark
                char vc = visual[v];
                if (char.IsLowSurrogate(vc)) continue;
                int cp = char.IsHighSurrogate(vc) && v + 1 < visual.Length ? char.ConvertToUtf32(vc, visual[v + 1]) : vc;
                int sIndex = a + li - 1;
                int logical = sIndex < shaped.Length && sIndex - a < b - a ? offset + toLogical[Math.Min(sIndex, toLogical.Length - 1)] : offset + toLogical[Math.Max(0, Math.Min(b - 1, toLogical.Length - 1))];
                var style = t.StyleAt(logical);
                var (font, glyph) = Pick(style, cp, data);
                if (font == null) { Missing++; continue; }
                float k = style.Size * scale / font.UnitsPerEm;
                if (font == prevFont && prevGlyph >= 0) x += font.Kerning(prevGlyph, glyph) * k;
                float adv = font.Advance(glyph) * k + style.LetterSpacing * scale;
                if (!IsSpace(cp))
                    Glyphs.Add(new PlacedGlyph
                    {
                        Font = font, Glyph = glyph, X = x, Size = style.Size * scale, Advance = adv, Color = style.Color,
                        Style = StyleIndex(t, style), Char = logical, Letter = letterOf[li], Word = wordOf[li], Line = lineIndex,
                    });
                if (glyph == 0 && !IsSpace(cp)) Missing++;
                x += adv;
                ascent = MathF.Max(ascent, font.Ascender * k);
                descent = MathF.Min(descent, font.Descender * k);
                gap = MathF.Max(gap, font.LineGap * k);
                prevFont = font; prevGlyph = glyph;
            }
            if (ascent == 0 && descent == 0) { var (aa, dd, gg) = Metrics(t.StyleAt(offset + a), data, scale); ascent = aa; descent = dd; gap = gg; }
            float lineH = (ascent - descent + gap) * t.LineHeight;
            float baseline = top - (ascent + gap / 2) * t.LineHeight;
            for (int g = first; g < Glyphs.Count; g++) { var pg = Glyphs[g]; pg.Y = baseline; Glyphs[g] = pg; }
            // the span the line covers (its ink and pen)
            Lines.Add(new LaidLine { Top = top, Baseline = baseline, Bottom = top - lineH, Left = 0, Right = x, First = first, Count = Glyphs.Count - first, RightToLeft = rtl });
            if (tail == null) _sources.Add((shaped, toLogical, offset, a, b, rtl, top, wordStart, letterStart));
            return top - lineH;
        }

        // what each line was made from (Ellipsis lays lines again, shorter)
        readonly List<(string shaped, int[] toLogical, int offset, int a, int b, bool rtl, float top, int word, int letter)> _sources = new();

        /// <summary>
        /// Ellipsis overflow: lines below the box dropped; the last kept one (and any line wider than the box) shortened
        /// until "…" fits at its end.
        /// </summary>
        void Ellipsize(TextAttachment t, SkeletonData? data, float scale)
        {
            int keep = 0;
            while (keep < Lines.Count && -Lines[keep].Bottom <= _fitH + 0.01f) keep++;
            if (keep == 0) keep = 1;
            bool dropped = keep < Lines.Count;
            if (dropped)
            {
                Glyphs.RemoveRange(Lines[keep].First, Glyphs.Count - Lines[keep].First);
                Lines.RemoveRange(keep, Lines.Count - keep);
            }
            for (int li = 0; li < Lines.Count; li++)
            {
                bool wide = Lines[li].Right - Lines[li].Left > _fitW + 0.01f;
                if (!wide && !(dropped && li == Lines.Count - 1)) continue;
                var (shaped, toLogical, offset, a, b, rtl, top, w0, l0) = _sources[li];
                // the line laid again with fewer letters until it and the ellipsis fit; the rest moved up into place
                var old = Lines[li];
                int restFirst = old.First + old.Count;
                var rest = Glyphs.GetRange(restFirst, Glyphs.Count - restFirst);
                var restLines = Lines.GetRange(li + 1, Lines.Count - li - 1);
                Glyphs.RemoveRange(old.First, Glyphs.Count - old.First);
                Lines.RemoveRange(li, Lines.Count - li);
                for (int end = b; ; end--)
                {
                    while (end > a && shaped[end - 1] == ' ') end--;
                    int g0 = Glyphs.Count;
                    int word = w0, letter = l0;
                    Line(t, shaped, toLogical, offset, a, end, rtl, data, scale, top, ref word, ref letter, Ellipsis.ToString());
                    if (Lines[^1].Right - Lines[^1].Left <= _fitW + 0.01f || end <= a) break;
                    Glyphs.RemoveRange(g0, Glyphs.Count - g0);
                    Lines.RemoveAt(Lines.Count - 1);
                }
                int shift = Glyphs.Count - restFirst;
                Glyphs.AddRange(rest);
                foreach (var rl in restLines) { var m = rl; m.First += shift; Lines.Add(m); }
            }
        }

        /// <summary>Text along a path: each letter's middle placed at its distance along it, turned with it; lines below sit further out.</summary>
        void OnPath(TextAttachment t)
        {
            var pts = VectorMesh.Flatten(t.Path!, 0.25f);
            if (pts.Count < 2) return;
            if (t.Path!.Closed) pts.Add(pts[0]);
            var lens = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) lens[i] = lens[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            float total = lens[^1];
            if (total <= 0) return;
            float firstBaseline = Lines.Count > 0 ? Lines[0].Baseline : 0;
            for (int g = 0; g < Glyphs.Count; g++)
            {
                var pg = Glyphs[g];
                float s = t.PathStart * total + pg.X + pg.Advance / 2;
                if (t.Path.Closed) s = ((s % total) + total) % total;
                else s = Math.Clamp(s, 0, total);
                int i = Array.BinarySearch(lens, s);
                if (i < 0) i = ~i;
                i = Math.Clamp(i, 1, pts.Count - 1);
                float f = (s - lens[i - 1]) / MathF.Max(lens[i] - lens[i - 1], 1e-6f);
                var p = Vector2.Lerp(pts[i - 1], pts[i], f);
                var dir = Vector2.Normalize(pts[i] - pts[i - 1]);
                var normal = new Vector2(-dir.Y, dir.X);
                float rise = pg.Y - firstBaseline;          // lines after the first: further from the path
                // the letter's baseline middle on the path (its pen origin half an advance before it, unturned)
                var at = p + normal * rise;
                pg.X = at.X - pg.Advance / 2; pg.Y = at.Y;
                pg.Rotation = MathF.Atan2(dir.Y, dir.X) * 180 / MathF.PI;
                Glyphs[g] = pg;
            }
        }

        static int StyleIndex(TextAttachment t, TextStyle s)
        {
            for (int i = 0; i < t.Styles.Count; i++) if (t.Styles[i] == s) return i;
            return 0;
        }

        /// <summary>The style's font that has the character: its own, then its fallbacks, then any font that does.</summary>
        static (Font? font, int glyph) Pick(TextStyle style, int cp, SkeletonData? data)
        {
            Font? first = null;
            var f = string.IsNullOrEmpty(style.Font) ? Fonts.Any(data) : Fonts.Find(style.Font, data);
            if (f != null && style.Axes.Count > 0) f = f.Instance(style.Axes);      // a variable font at the style's axes
            if (f != null)
            {
                first = f;
                int g = f.GlyphIndex(cp);
                if (g != 0 || IsSpace(cp)) return (f, g);
            }
            for (int i = 0; i < style.Fallbacks.Length; i++)
            {
                var fb = Fonts.Find(style.Fallbacks[i], data);
                if (fb == null) continue;
                first ??= fb;
                int g = fb.GlyphIndex(cp);
                if (g != 0) return (fb, g);
            }
            // then the built-in fonts (Latin, Hebrew, Arabic)
            for (int i = 0; i < Fonts.BuiltInNames.Length; i++)
            {
                var bf = Fonts.BuiltIn(Fonts.BuiltInNames[i]);
                if (bf == null || bf == f) continue;
                first ??= bf;
                int g = bf.GlyphIndex(cp);
                if (g != 0) return (bf, g);
            }
            // a presentation form the fonts lack: the plain letter
            int plain = PlainArabic(cp);
            if (plain != cp) return Pick(style, plain, data);
            return (first, 0);
        }

        static (float ascent, float descent, float gap) Metrics(TextStyle style, SkeletonData? data, float scale)
        {
            var f = string.IsNullOrEmpty(style.Font) ? Fonts.Any(data) : Fonts.Find(style.Font, data) ?? Fonts.Any(data);
            if (f == null) return (style.Size * scale * 0.8f, -style.Size * scale * 0.2f, 0);
            float k = style.Size * scale / f.UnitsPerEm;
            return (f.Ascender * k, f.Descender * k, f.LineGap * k);
        }

        static bool IsSpace(int cp) => cp == ' ' || cp == '\t' || cp == 0x3000 || cp == 0x200E || cp == 0x200F;

        static bool IsIdeograph(char c) => (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xAC00 && c <= 0xD7AF) || (c >= 0xF900 && c <= 0xFAFF);

        static int CodePoint(string s, int i, out int units)
        {
            units = 1;
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { units = 2; return char.ConvertToUtf32(s[i], s[i + 1]); }
            return s[i];
        }

        /// <summary>The paragraph's direction from its first strong letter (Hebrew, Arabic and their kin: right to left).</summary>
        public static bool FirstStrongIsRtl(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFF)) return true;
                if (char.IsLetter(c)) return false;
            }
            return false;
        }

        /// <summary>An Arabic presentation form's plain letter (for fonts without presentation forms), else the same character.</summary>
        static int PlainArabic(int cp)
        {
            if (cp < 0xFE70 || cp > 0xFEFC) return cp;
            // the FE70 block: each letter's forms in order isolated, final[, initial, medial]
            ReadOnlySpan<int> starts = stackalloc int[] { 0xFE80, 0xFE81, 0xFE83, 0xFE85, 0xFE87, 0xFE89, 0xFE8D, 0xFE8F, 0xFE93, 0xFE95, 0xFE99, 0xFE9D, 0xFEA1, 0xFEA5, 0xFEA9, 0xFEAB, 0xFEAD, 0xFEAF, 0xFEB1, 0xFEB5, 0xFEB9, 0xFEBD, 0xFEC1, 0xFEC5, 0xFEC9, 0xFECD, 0xFED1, 0xFED5, 0xFED9, 0xFEDD, 0xFEE1, 0xFEE5, 0xFEE9, 0xFEED, 0xFEEF, 0xFEF1 };
            ReadOnlySpan<int> plain = stackalloc int[] { 0x0621, 0x0622, 0x0623, 0x0624, 0x0625, 0x0626, 0x0627, 0x0628, 0x0629, 0x062A, 0x062B, 0x062C, 0x062D, 0x062E, 0x062F, 0x0630, 0x0631, 0x0632, 0x0633, 0x0634, 0x0635, 0x0636, 0x0637, 0x0638, 0x0639, 0x063A, 0x0641, 0x0642, 0x0643, 0x0644, 0x0645, 0x0646, 0x0647, 0x0648, 0x0649, 0x064A };
            for (int i = starts.Length - 1; i >= 0; i--) if (cp >= starts[i]) return plain[i];
            return cp;
        }
    }
}
