using System;
using System.IO;

namespace Anim2D
{
    // Text in a game data file (plan M9): attachment type 14, text keys (TL.Text), and the fonts list in a block at the
    // end of the optional tail (older files simply have none).
    public static partial class RigBinary
    {
        static void WriteText(Out o, TextAttachment t, StringTable st)
        {
            o.Str(t.Text, st);
            o.F32(t.X); o.F32(t.Y); o.F32(t.Rotation); o.F32(t.Width); o.F32(t.Height); o.F32(t.LineHeight); o.F32(t.ParagraphSpacing);
            o.U8((byte)t.Align); o.U8((byte)t.VAlign); o.U8((byte)t.Sizing); o.U8((byte)t.Overflow); o.U8((byte)t.Direction); o.U8((byte)t.Render);
            o.U8(t.Wrap ? (byte)1 : (byte)0); o.F32(t.Opacity);
            o.U32((uint)t.Styles.Count);
            foreach (var s in t.Styles)
            {
                o.Str(s.Name, st); o.Str(s.Font, st);
                o.U32((uint)s.Fallbacks.Length); foreach (var f in s.Fallbacks) o.Str(f, st);
                o.F32(s.Size); o.Color(s.Color); o.F32(s.LetterSpacing);
                o.U32((uint)s.Axes.Count); foreach (var (tag, v) in s.Axes) { o.Str(tag, st); o.F32(v); }
            }
            o.U32((uint)t.Runs.Count);
            foreach (var r in t.Runs) { o.U32((uint)r.Start); o.U32((uint)r.Length); o.U32((uint)r.Style); }
            o.U32((uint)t.Modifiers.Count);
            foreach (var m in t.Modifiers)
            {
                o.U8((byte)m.Unit); o.U8((byte)m.Falloff);
                o.F32(m.From); o.F32(m.To); o.F32(m.Offset); o.F32(m.Softness); o.F32(m.Strength);
                o.F32(m.X); o.F32(m.Y); o.F32(m.Rotation); o.F32(m.Scale); o.F32(m.Opacity); o.Color(m.Tint);
                o.U8(m.AroundMiddle ? (byte)1 : (byte)0);
            }
            o.U8(t.Path == null ? (byte)0 : t.Path.Closed ? (byte)2 : (byte)1);
            if (t.Path != null) { o.U32((uint)t.Path.Knots.Length); foreach (var k in t.Path.Knots) o.F32(k); o.F32(t.PathStart); }
        }

        static TextAttachment ReadText(ref In r, string name)
        {
            var t = new TextAttachment(name) { Text = r.Str() ?? "" };
            t.X = r.F32(); t.Y = r.F32(); t.Rotation = r.F32(); t.Width = r.F32(); t.Height = r.F32(); t.LineHeight = r.F32(); t.ParagraphSpacing = r.F32();
            byte al = r.U8(), va = r.U8(), sz = r.U8(), ov = r.U8(), dir = r.U8(), rd = r.U8();
            if (al > 2 || va > 2 || sz > 2 || ov > 3 || dir > 2 || rd > 2) throw new InvalidDataException("damaged text");
            t.Align = (TextAlign)al; t.VAlign = (TextVAlign)va; t.Sizing = (TextSizing)sz; t.Overflow = (TextOverflow)ov; t.Direction = (TextDirection)dir; t.Render = (TextRender)rd;
            t.Wrap = r.U8() != 0; t.Opacity = r.F32();
            uint ns = r.Count();
            for (int i = 0; i < ns; i++)
            {
                var s = new TextStyle { Name = r.Str() ?? "", Font = r.Str() ?? "" };
                var fb = new string[r.Count()];
                for (int k = 0; k < fb.Length; k++) fb[k] = r.Str() ?? "";
                s.Fallbacks = fb;
                s.Size = r.F32(); s.Color = r.Color(); s.LetterSpacing = r.F32();
                uint na = r.Count();
                for (int k = 0; k < na; k++) { string tag = r.Str() ?? ""; s.Axes[tag] = r.F32(); }
                t.Styles.Add(s);
            }
            uint nr = r.Count();
            for (int i = 0; i < nr; i++)
            {
                var run = new TextRun((int)r.U32(), (int)r.U32(), (int)r.U32());
                if (run.Start < 0 || run.Length < 0 || run.Style < 0 || run.Style >= Math.Max(1, t.Styles.Count)) throw new InvalidDataException("damaged text run");
                t.Runs.Add(run);
            }
            uint nm = r.Count();
            for (int i = 0; i < nm; i++)
            {
                byte unit = r.U8(), falloff = r.U8();
                if (unit > 2 || falloff > 2) throw new InvalidDataException("damaged text modifier");
                t.Modifiers.Add(new TextModifier
                {
                    Unit = (ModifierUnit)unit, Falloff = (ModifierFalloff)falloff,
                    From = r.F32(), To = r.F32(), Offset = r.F32(), Softness = r.F32(), Strength = r.F32(),
                    X = r.F32(), Y = r.F32(), Rotation = r.F32(), Scale = r.F32(), Opacity = r.F32(), Tint = r.Color(), AroundMiddle = r.U8() != 0,
                });
            }
            byte path = r.U8();
            if (path > 2) throw new InvalidDataException("damaged text path");
            if (path != 0)
            {
                var k = new float[r.Count()];
                if (k.Length % 6 != 0) throw new InvalidDataException("damaged text path");
                for (int i = 0; i < k.Length; i++) k[i] = r.F32();
                t.Path = new ShapeContour { Closed = path == 2, Knots = k };
                t.PathStart = r.F32();
            }
            return t;
        }

        static void WriteFonts(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.FontFiles.Count);
            var names = new System.Collections.Generic.List<string>(d.FontFiles.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (var n in names) { o.Str(n, st); o.Str(d.FontFiles[n], st); }
        }

        static void ReadFonts(ref In r, SkeletonData d)
        {
            uint n = r.Count();
            for (int i = 0; i < n; i++) { string name = r.Str() ?? ""; d.FontFiles[name] = r.Str() ?? name + ".ttf"; }
        }
    }
}
