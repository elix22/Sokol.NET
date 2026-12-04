using System;
using System.IO;

namespace Anim2D
{
    // Vector shapes in a game data file: attachment type 13.
    public static partial class RigBinary
    {
        static void WriteShape(Out o, ShapeAttachment s)
        {
            o.U8((byte)s.Kind); o.F32(s.X); o.F32(s.Y); o.F32(s.Rotation); o.F32(s.Width); o.F32(s.Height); o.F32(s.CornerRadius);
            o.I32(s.Sides); o.F32(s.InnerRadius); o.F32(s.Opacity);
            o.U32((uint)s.Contours.Count);
            foreach (var c in s.Contours)
            {
                // flags: 1 closed, 2 bone weights follow the knots
                bool weighted = c.Bones != null && c.Weights != null;
                o.U8((byte)((c.Closed ? 1 : 0) | (weighted ? 2 : 0))); o.U32((uint)c.Knots.Length); foreach (var k in c.Knots) o.F32(k);
                if (weighted)
                {
                    o.U32((uint)c.Bones!.Length); foreach (var b in c.Bones) o.U32((uint)b);
                    o.U32((uint)c.Weights!.Length); foreach (var w in c.Weights) o.F32(w);
                }
            }
            o.U32((uint)s.Fills.Count);
            foreach (var f in s.Fills)
            {
                // flags: 1 visible, 2 a blur follows
                o.U8((byte)f.Rule); o.F32(f.Feather); o.U8((byte)((f.Visible ? 1 : 0) | (f.Blur > 0 ? 2 : 0)));
                if (f.Blur > 0) o.F32(f.Blur);
                WritePaint(o, f.Paint);
            }
            o.U32((uint)s.Strokes.Count);
            foreach (var t in s.Strokes)
            {
                o.F32(t.Width); o.U8((byte)t.Cap); o.U8((byte)t.Join); o.U8((byte)t.Align); o.F32(t.MiterLimit);
                o.F32(t.TrimStart); o.F32(t.TrimEnd); o.F32(t.TrimOffset);
                o.U32((uint)t.Dashes.Length); foreach (var d in t.Dashes) o.F32(d);
                o.F32(t.DashOffset); o.U8(t.Visible ? (byte)1 : (byte)0);
                WritePaint(o, t.Paint);
            }
        }

        static void WritePaint(Out o, Paint p)
        {
            o.U8((byte)p.Kind); o.Color(p.Color); o.F32(p.Opacity); o.F32(p.X0); o.F32(p.Y0); o.F32(p.X1); o.F32(p.Y1);
            o.U32((uint)p.Stops.Count);
            foreach (var s in p.Stops) { o.F32(s.Position); o.Color(s.Color); }
        }

        static ShapeAttachment ReadShape(ref In r, string name)
        {
            byte kind = r.U8();
            if (kind > (byte)ShapeKind.Triangle) throw new InvalidDataException("damaged shape");
            var s = new ShapeAttachment(name)
            {
                Kind = (ShapeKind)kind, X = r.F32(), Y = r.F32(), Rotation = r.F32(), Width = r.F32(), Height = r.F32(), CornerRadius = r.F32(),
                Sides = r.I32(), InnerRadius = r.F32(), Opacity = r.F32(),
            };
            uint nc = r.Count();
            for (int i = 0; i < nc; i++)
            {
                byte flags = r.U8();
                if (flags > 3) throw new InvalidDataException("damaged shape");
                var c = new ShapeContour { Closed = (flags & 1) != 0 };
                uint nk = r.Count();
                if (nk % 6 != 0) throw new InvalidDataException("damaged shape");
                c.Knots = new float[nk];
                for (int k = 0; k < nk; k++) c.Knots[k] = r.F32();
                if ((flags & 2) != 0)
                {
                    uint nb = r.Count();
                    c.Bones = new int[nb];
                    for (int k = 0; k < nb; k++) c.Bones[k] = (int)r.U32();
                    uint nw = r.Count();
                    c.Weights = new float[nw];
                    for (int k = 0; k < nw; k++) c.Weights[k] = r.F32();
                }
                s.Contours.Add(c);
            }
            uint nf = r.Count();
            for (int i = 0; i < nf; i++)
            {
                byte rule = r.U8();
                if (rule > (byte)FillRule.EvenOdd) throw new InvalidDataException("damaged fill");
                var f = new ShapeFill { Rule = (FillRule)rule, Feather = r.F32() };
                byte flags = r.U8();
                f.Visible = (flags & 1) != 0;
                if ((flags & 2) != 0) f.Blur = r.F32();
                f.Paint = ReadPaint(ref r);
                s.Fills.Add(f);
            }
            uint ns = r.Count();
            for (int i = 0; i < ns; i++)
            {
                var t = new ShapeStroke { Width = r.F32() };
                byte cap = r.U8(), join = r.U8(), align = r.U8();
                if (cap > 2 || join > 2 || align > 2) throw new InvalidDataException("damaged stroke");
                t.Cap = (StrokeCap)cap; t.Join = (StrokeJoin)join; t.Align = (StrokeAlign)align; t.MiterLimit = r.F32();
                t.TrimStart = r.F32(); t.TrimEnd = r.F32(); t.TrimOffset = r.F32();
                uint nd = r.Count();
                t.Dashes = new float[nd];
                for (int k = 0; k < nd; k++) t.Dashes[k] = r.F32();
                t.DashOffset = r.F32(); t.Visible = r.U8() != 0;
                t.Paint = ReadPaint(ref r);
                s.Strokes.Add(t);
            }
            return s;
        }

        static Paint ReadPaint(ref In r)
        {
            byte kind = r.U8();
            if (kind > (byte)PaintKind.Radial) throw new InvalidDataException("damaged paint");
            var p = new Paint { Kind = (PaintKind)kind, Color = r.Color(), Opacity = r.F32(), X0 = r.F32(), Y0 = r.F32(), X1 = r.F32(), Y1 = r.F32() };
            uint n = r.Count();
            for (int i = 0; i < n; i++) p.Stops.Add(new GradientStop(r.F32(), r.Color()));
            return p;
        }
    }
}
