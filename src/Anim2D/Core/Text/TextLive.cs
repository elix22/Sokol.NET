using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>What a text's keys can change: its opacity, and each modifier's numbers.</summary>
    public enum TextProperty : byte
    {
        Opacity,
        ModifierFrom, ModifierTo, ModifierOffset, ModifierSoftness, ModifierStrength,
        ModifierX, ModifierY, ModifierRotation, ModifierScale, ModifierOpacity, ModifierTint,
    }

    /// <summary>The keyable numbers of a text, laid out in one array: opacity, then per modifier 14 (tint is four).</summary>
    public static class TextChannels
    {
        public const int Head = 1, PerModifier = 14;

        public static int Count(TextProperty p) => p == TextProperty.ModifierTint ? 4 : 1;

        public static int Start(TextAttachment t, TextProperty p, int modifier)
        {
            if (p == TextProperty.Opacity) return 0;
            if (modifier < 0 || modifier >= t.Modifiers.Count) return -1;
            return Head + modifier * PerModifier + ((int)p - (int)TextProperty.ModifierFrom);
        }

        public static int Total(TextAttachment t) => Head + t.Modifiers.Count * PerModifier;

        static readonly string[] Names = { "opacity", "from", "to", "offset", "softness", "strength", "x", "y", "rotation", "scale", "opacity", "tint" };

        /// <summary>A setting's name in files: "opacity", "modifier0.offset", "modifier1.tint".</summary>
        public static string Name(TextProperty p, int modifier) => p == TextProperty.Opacity ? "opacity" : $"modifier{modifier}.{Names[(int)p]}";

        public static bool TryParse(string name, out TextProperty p, out int modifier)
        {
            p = TextProperty.Opacity; modifier = 0;
            if (name == "opacity") return true;
            int dot = name.IndexOf('.');
            if (dot < 0 || !name.StartsWith("modifier", StringComparison.Ordinal) || !int.TryParse(name.AsSpan(8, dot - 8), out modifier)) return false;
            var prop = name[(dot + 1)..];
            for (int i = 1; i < Names.Length; i++) if (Names[i] == prop) { p = (TextProperty)i; return true; }
            return false;
        }

        /// <summary>The attachment's own values (the setup).</summary>
        public static void Read(TextAttachment t, Span<float> v)
        {
            v[0] = t.Opacity;
            for (int m = 0; m < t.Modifiers.Count; m++)
            {
                var d = t.Modifiers[m];
                int o = Head + m * PerModifier;
                v[o] = d.From; v[o + 1] = d.To; v[o + 2] = d.Offset; v[o + 3] = d.Softness; v[o + 4] = d.Strength;
                v[o + 5] = d.X; v[o + 6] = d.Y; v[o + 7] = d.Rotation; v[o + 8] = d.Scale; v[o + 9] = d.Opacity;
                v[o + 10] = d.Tint.R; v[o + 11] = d.Tint.G; v[o + 12] = d.Tint.B; v[o + 13] = d.Tint.A;
            }
        }
    }

    /// <summary>A letter ready to draw: its cell in text space, its atlas pixels, the unit it counts in, colour.</summary>
    internal struct GlyphQuad
    {
        public float X0, Y0, X1, Y1;        // the cell (text space)
        public float Cx, Cy;                // the letter's middle
        public float Rotation;              // its own turn (text on a path)
        public int Px, Py, Pw, Ph;          // atlas pixels
        public int Letter, Word, Line;
        public Rgba Color;
    }

    /// <summary>
    /// A slot's own state of a <see cref="TextAttachment"/>: its text (a data binding can set it), the keyed numbers, the
    /// layout and what drawing needs from it. Made again only when the text, the attachment or the fonts change.
    /// </summary>
    public sealed class TextLive
    {
        public readonly TextAttachment Source;
        /// <summary>The text shown (the attachment's until something sets it).</summary>
        public string Text;
        /// <summary>A layout box's size the text is wrapped to (NaN: its own), set by the layout each frame.</summary>
        public float FitWidth = float.NaN, FitHeight = float.NaN;
        /// <summary>Where a fitted text's box starts in its bone's space (inside the layout box's padding).</summary>
        public float FitX, FitY;
        float _builtFitW = float.NaN, _builtFitH = float.NaN;
        // hug sizes measured at a few widths (a layout asks at more than one while it works out a row)
        readonly (float width, int built, string? text, float w, float h)[] _measured = new (float, int, string?, float, float)[4];
        int _measureNext;
        readonly TextLayout _measure = new();
        public readonly TextLayout Layout = new();
        /// <summary>The keyed numbers (<see cref="TextChannels"/>): reset to the attachment's each frame before keys apply.</summary>
        public float[] Values;
        internal float[] Setup;

        internal GlyphQuad[] Quads = Array.Empty<GlyphQuad>();
        internal int QuadCount;
        /// <summary>Each unit's middle (text space): letters, words, lines; for modifiers that turn or scale around it.</summary>
        internal float[] LetterMid = Array.Empty<float>(), WordMid = Array.Empty<float>(), LineMid = Array.Empty<float>();
        internal float MaxSize;
        // the outline route: one vector shape per colour, made from the layout
        internal readonly List<ShapeAttachment> Outlines = new();
        internal int OutlinesBuilt = -1;
        int _built = -1, _builtAtlas = -1, _builtMods = -1;
        string? _builtText;
        SkeletonData? _builtData;
        int _stamp;

        /// <summary>Changed each time the layout is made again.</summary>
        public int Stamp => _stamp;

        public TextLive(TextAttachment source)
        {
            Source = source;
            Text = source.Text;
            Values = new float[TextChannels.Total(source)];
            Setup = new float[Values.Length];
            TextChannels.Read(source, Setup);
            Setup.CopyTo(Values, 0);
            _builtMods = source.Version;
        }

        /// <summary>The keyed numbers back to the attachment's (each frame, before keys apply).</summary>
        public void ResetValues()
        {
            if (Values.Length != TextChannels.Total(Source) || _builtMods != Source.Version)
            {
                Values = new float[TextChannels.Total(Source)];
                Setup = new float[Values.Length];
                TextChannels.Read(Source, Setup);
                _builtMods = Source.Version;
            }
            Setup.AsSpan().CopyTo(Values);
        }

        /// <summary>Makes the layout again when the text, the attachment or the atlas changed.</summary>
        public void Refresh(SkeletonData? data)
        {
            if (_built == Source.Version && ReferenceEquals(_builtText, Text) && _builtData == data && _builtAtlas == AtlasEpoch
                && SameFit(_builtFitW, FitWidth) && SameFit(_builtFitH, FitHeight)) return;
            _built = Source.Version; _builtText = Text; _builtData = data; _builtAtlas = AtlasEpoch; _builtFitW = FitWidth; _builtFitH = FitHeight;
            // the modifiers were changed (an editor): their numbers made again (keys apply again next frame)
            if (Values.Length != TextChannels.Total(Source)) ResetValues();
            Layout.Build(Source, Text, data, FitWidth, FitHeight);
            var g = Layout.Glyphs;
            if (Quads.Length < g.Count) Quads = new GlyphQuad[Math.Max(g.Count, Quads.Length * 2)];
            QuadCount = 0;
            MaxSize = 0;
            for (int i = 0; i < g.Count; i++)
            {
                var pg = g[i];
                var e = GlyphAtlas.Get(pg.Font, pg.Glyph);
                if (e.Empty) continue;
                MaxSize = MathF.Max(MaxSize, pg.Size);
                ref var q = ref Quads[QuadCount++];
                q.X0 = pg.X + e.Left * pg.Size; q.X1 = pg.X + e.Right * pg.Size;
                q.Y0 = pg.Y + e.Bottom * pg.Size; q.Y1 = pg.Y + e.Top * pg.Size;
                // the letter's middle (a letter on a path: its baseline middle, which lies on the path)
                q.Cx = pg.X + pg.Advance / 2; q.Cy = pg.Rotation != 0 ? pg.Y : pg.Y + pg.Size * 0.35f;
                q.Rotation = pg.Rotation;
                q.Px = e.X; q.Py = e.Y; q.Pw = e.W; q.Ph = e.H;
                q.Letter = pg.Letter; q.Word = pg.Word; q.Line = pg.Line;
                q.Color = pg.Color;
            }
            // unit middles
            LetterMid = Middles(LetterMid, Layout.Letters, q => q.Letter);
            WordMid = Middles(WordMid, Layout.Words, q => q.Word);
            LineMid = Middles(LineMid, Layout.Lines.Count, q => q.Line);
            OutlinesBuilt = -1;
            _stamp++;
        }

        static bool SameFit(float a, float b) => a == b || (float.IsNaN(a) && float.IsNaN(b)) || MathF.Abs(a - b) < 0.01f;

        /// <summary>The text's size wrapped to <paramref name="width"/> (infinity: one line per paragraph): a layout's hug size. Kept until the text or width change.</summary>
        public (float w, float h) Measure(SkeletonData? data, float width)
        {
            for (int k = 0; k < _measured.Length; k++)
            {
                ref var m = ref _measured[k];
                if (m.text != null && SameFit(m.width, width) && m.built == Source.Version && ReferenceEquals(m.text, Text)) return (m.w, m.h);
            }
            _measure.Build(Source, Text, data, width, float.NaN, measuring: true);
            float w = 0;
            for (int i = 0; i < _measure.Lines.Count; i++) w = MathF.Max(w, _measure.Lines[i].Right - _measure.Lines[i].Left);
            float h = _measure.Lines.Count > 0 ? -_measure.Lines[^1].Bottom : 0;
            _measured[_measureNext] = (width, Source.Version, Text, w, h);
            _measureNext = (_measureNext + 1) % _measured.Length;
            return (w, h);
        }

        float[] Middles(float[] into, int count, Func<GlyphQuad, int> unit)
        {
            if (into.Length < count * 2) into = new float[count * 2];
            Span<int> n = count <= 512 ? stackalloc int[count] : new int[count];
            into.AsSpan(0, count * 2).Clear();
            for (int i = 0; i < QuadCount; i++)
            {
                int u = unit(Quads[i]);
                if ((uint)u >= (uint)count) continue;
                into[u * 2] += Quads[i].Cx; into[u * 2 + 1] += Quads[i].Cy; n[u]++;
            }
            for (int u = 0; u < count; u++) if (n[u] > 0) { into[u * 2] /= n[u]; into[u * 2 + 1] /= n[u]; }
            return into;
        }

        /// <summary>The outline route's shapes (one per colour), made from the layout when it changed.</summary>
        internal List<ShapeAttachment> OutlineShapes()
        {
            if (OutlinesBuilt == _stamp) return Outlines;
            OutlinesBuilt = _stamp;
            Outlines.Clear();
            var g = Layout.Glyphs;
            for (int i = 0; i < g.Count; i++)
            {
                var pg = g[i];
                ShapeAttachment? shape = null;
                for (int s = 0; s < Outlines.Count; s++) if (Outlines[s].Fills[0].Paint.Color.Equals(pg.Color)) { shape = Outlines[s]; break; }
                if (shape == null)
                {
                    shape = new ShapeAttachment(Source.Name + "#" + Outlines.Count) { Kind = ShapeKind.Path };
                    shape.Fills.Add(new ShapeFill { Paint = Paint.Solid(pg.Color) });
                    Outlines.Add(shape);
                }
                float k = pg.Size / pg.Font.UnitsPerEm, r = pg.Rotation * MathF.PI / 180, cs = MathF.Cos(r), sn = MathF.Sin(r);
                foreach (var c in pg.Font.Outline(pg.Glyph))
                {
                    var kn = new float[c.Knots.Length];
                    for (int j = 0; j < kn.Length; j += 2)
                    {
                        // turned around the baseline middle (on the path, for text along one)
                        float x = c.Knots[j] * k - pg.Advance / 2, y = c.Knots[j + 1] * k;
                        kn[j] = pg.X + pg.Advance / 2 + cs * x - sn * y; kn[j + 1] = pg.Y + sn * x + cs * y;
                    }
                    shape.Contours.Add(new ShapeContour { Closed = true, Knots = kn });
                }
            }
            // placed like the text: its turn and place in the bone's space (fitted to a layout box: at its top left)
            bool fitted = Source.FitLayout && !float.IsNaN(FitWidth);
            for (int s = 0; s < Outlines.Count; s++) { Outlines[s].X = fitted ? FitX : Source.X; Outlines[s].Y = fitted ? FitY : Source.Y; Outlines[s].Rotation = Source.Rotation; Outlines[s].Changed(); }
            return Outlines;
        }

        /// <summary>The atlas was cleared: layouts are made again (their glyph places changed).</summary>
        internal static int AtlasEpoch;
    }
}
