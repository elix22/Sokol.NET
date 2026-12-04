using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;

namespace Anim2D
{
    /// <summary>
    /// Reads an SVG drawing into a skeleton: one slot with a vector shape per drawn element (path, rect, circle, ellipse,
    /// line, polyline, polygon), in document order, on the root bone. Group and element transforms are applied to the
    /// points; fills, strokes, opacity and linear / radial gradients are taken from attributes or "style". SVG's y runs down:
    /// it is turned up, and the drawing is centred on the root. Not read: text, images, filters, masks, clip paths, patterns,
    /// CSS style sheets - each is reported in <see cref="Result.Skipped"/>.
    /// </summary>
    public static class Svg
    {
        public sealed class Result
        {
            public SkeletonData Data = new();
            public readonly List<string> Skipped = new();
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Result Read(string svg, string name = "svg")
        {
            var doc = XDocument.Parse(svg);
            var root = doc.Root ?? throw new FormatException("an empty SVG");
            var r = new Result();
            var d = r.Data;
            d.Name = name;
            d.Bones.Add(new BoneData(0, "root", null));
            var skin = new SkinData("default");
            d.Skins.Add(skin); d.DefaultSkin = skin;
            var gradients = new Dictionary<string, XElement>();
            foreach (var e in root.Descendants())
                if (e.Name.LocalName is "linearGradient" or "radialGradient" && e.Attribute("id") is { } id) gradients[id.Value] = e;
            var shapes = new List<(ShapeAttachment shape, string name)>();
            Walk(root, Matrix3x2.Identity, Apply(root, new Style()), shapes, gradients, r.Skipped);
            // centre the drawing on the root, y up
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (s, _) in shapes)
                foreach (var c in s.Contours)
                    for (int i = 0; i < c.Knots.Length; i += 2) { x0 = MathF.Min(x0, c.Knots[i]); x1 = MathF.Max(x1, c.Knots[i]); y0 = MathF.Min(y0, c.Knots[i + 1]); y1 = MathF.Max(y1, c.Knots[i + 1]); }
            float cx = x0 <= x1 ? (x0 + x1) / 2 : 0, cy = y0 <= y1 ? (y0 + y1) / 2 : 0;
            var used = new HashSet<string>();
            foreach (var (s, n) in shapes)
            {
                foreach (var c in s.Contours)
                    for (int i = 0; i < c.Knots.Length; i += 2) { c.Knots[i] -= cx; c.Knots[i + 1] = cy - c.Knots[i + 1]; }
                foreach (var f in s.Fills) Flip(f.Paint, cx, cy);
                foreach (var t in s.Strokes) Flip(t.Paint, cx, cy);
                string slotName = n;
                for (int k = 2; !used.Add(slotName); k++) slotName = $"{n} {k}";
                var slot = new SlotData(d.Slots.Count, slotName, d.Bones[0]) { AttachmentName = slotName };
                d.Slots.Add(slot);
                var placed = new ShapeAttachment(slotName) { Kind = ShapeKind.Path, Opacity = s.Opacity };
                placed.Contours.AddRange(s.Contours); placed.Fills.AddRange(s.Fills); placed.Strokes.AddRange(s.Strokes);
                skin.Set(slot.Index, slotName, placed);
            }
            return r;
        }

        static void Flip(Paint p, float cx, float cy) { p.X0 -= cx; p.X1 -= cx; p.Y0 = cy - p.Y0; p.Y1 = cy - p.Y1; }

        // ── Styles (inherited down the tree) ──

        sealed class Style
        {
            public string Fill = "#000000", Stroke = "none", FillRule = "nonzero", Cap = "butt", Join = "miter";
            public float StrokeWidth = 1, Opacity = 1, FillOpacity = 1, StrokeOpacity = 1, MiterLimit = 4;
            public float[]? Dashes;
            public float DashOffset;
            public Style Copy() => (Style)MemberwiseClone();
        }

        static Style Apply(XElement e, Style parent)
        {
            var s = parent.Copy();
            s.Opacity = 1;                       // opacity is not inherited: it multiplies down the tree (handled by the walk)
            void Set(string key, string v)
            {
                v = v.Trim();
                switch (key)
                {
                    case "fill": s.Fill = v; break;
                    case "stroke": s.Stroke = v; break;
                    case "fill-rule": s.FillRule = v; break;
                    case "stroke-linecap": s.Cap = v; break;
                    case "stroke-linejoin": s.Join = v; break;
                    case "stroke-width": s.StrokeWidth = Num(v, 1); break;
                    case "stroke-miterlimit": s.MiterLimit = Num(v, 4); break;
                    case "opacity": s.Opacity = Num(v, 1); break;
                    case "fill-opacity": s.FillOpacity = Num(v, 1); break;
                    case "stroke-opacity": s.StrokeOpacity = Num(v, 1); break;
                    case "stroke-dasharray": s.Dashes = v == "none" ? null : Numbers(v).ToArray(); break;
                    case "stroke-dashoffset": s.DashOffset = Num(v, 0); break;
                }
            }
            foreach (var a in e.Attributes()) Set(a.Name.LocalName, a.Value);
            if (e.Attribute("style") is { } st)
                foreach (var part in st.Value.Split(';'))
                {
                    int colon = part.IndexOf(':');
                    if (colon > 0) Set(part[..colon].Trim(), part[(colon + 1)..]);
                }
            return s;
        }

        static void Walk(XElement e, Matrix3x2 m, Style parent, List<(ShapeAttachment, string)> shapes, Dictionary<string, XElement> gradients, List<string> skipped, float opacity = 1)
        {
            foreach (var c in e.Elements())
            {
                string tag = c.Name.LocalName;
                if (tag is "defs" or "linearGradient" or "radialGradient" or "title" or "desc" or "metadata" or "style") continue;
                if (c.Attribute("display")?.Value == "none" || c.Attribute("visibility")?.Value == "hidden") continue;
                var s = Apply(c, parent);
                var cm = Transform(c.Attribute("transform")?.Value) * m;
                float op = opacity * s.Opacity;
                if (tag is "g" or "svg" or "a") { Walk(c, cm, s, shapes, gradients, skipped, op); continue; }
                var contours = Geometry(c);
                if (contours == null) { skipped.Add(tag + (c.Attribute("id") is { } sid ? " " + sid.Value : "")); continue; }
                // paints first: a gradient in the element's box units needs the points before the transform
                var fp = Paint(s.Fill, s.FillOpacity, gradients, contours, cm);
                var sp = Paint(s.Stroke, s.StrokeOpacity, gradients, contours, cm);
                foreach (var ct in contours)
                    for (int i = 0; i < ct.Knots.Length; i += 2)
                    {
                        var p = Vector2.Transform(new Vector2(ct.Knots[i], ct.Knots[i + 1]), cm);
                        ct.Knots[i] = p.X; ct.Knots[i + 1] = p.Y;
                    }
                var shape = new ShapeAttachment("s") { Kind = ShapeKind.Path, Opacity = op };
                shape.Contours.AddRange(contours);
                float scale = MathF.Sqrt(MathF.Abs(cm.M11 * cm.M22 - cm.M12 * cm.M21));
                if (fp != null && tag is not ("line" or "polyline"))
                    shape.Fills.Add(new ShapeFill { Paint = fp, Rule = s.FillRule == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero });
                if (sp != null && s.StrokeWidth > 0)
                    shape.Strokes.Add(new ShapeStroke
                    {
                        Paint = sp, Width = s.StrokeWidth * scale, MiterLimit = s.MiterLimit,
                        Cap = s.Cap switch { "round" => StrokeCap.Round, "square" => StrokeCap.Square, _ => StrokeCap.Butt },
                        Join = s.Join switch { "round" => StrokeJoin.Round, "bevel" => StrokeJoin.Bevel, _ => StrokeJoin.Miter },
                        Dashes = s.Dashes is { Length: > 0 } ds ? Array.ConvertAll(ds, x => x * scale) : Array.Empty<float>(), DashOffset = s.DashOffset * scale,
                    });
                if (shape.Fills.Count + shape.Strokes.Count == 0) continue;
                shapes.Add((shape, c.Attribute("id")?.Value ?? tag));
            }
        }

        // ── Paint: a colour or a gradient reference ──

        static Paint? Paint(string v, float opacity, Dictionary<string, XElement> gradients, List<ShapeContour> contours, Matrix3x2 m)
        {
            v = v.Trim();
            if (v is "none" or "transparent" or "") return null;
            if (v.StartsWith("url(", StringComparison.Ordinal))
            {
                int h = v.IndexOf('#'), close = v.IndexOf(')');
                string id = h >= 0 && close > h ? v[(h + 1)..close] : "";
                if (!gradients.TryGetValue(id, out var g)) return new Paint { Color = Rgba.Black, Opacity = opacity };
                return Gradient(g, gradients, opacity, contours, m);
            }
            return Color(v) is { } c ? new Paint { Color = c, Opacity = opacity } : null;
        }

        static Paint Gradient(XElement g, Dictionary<string, XElement> all, float opacity, List<ShapeContour> contours, Matrix3x2 m)
        {
            // stops may come from a gradient this one refers to (xlink:href)
            var stopsFrom = g;
            for (int i = 0; i < 4 && !HasStops(stopsFrom); i++)
            {
                var href = stopsFrom.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value;
                if (href == null || !href.StartsWith('#') || !all.TryGetValue(href[1..], out var next)) break;
                stopsFrom = next;
            }
            var p = new Paint { Kind = g.Name.LocalName == "radialGradient" ? PaintKind.Radial : PaintKind.Linear, Opacity = opacity };
            foreach (var st in stopsFrom.Elements())
            {
                if (st.Name.LocalName != "stop") continue;
                string color = st.Attribute("stop-color")?.Value ?? StyleValue(st, "stop-color") ?? "#000000";
                float so = Num(st.Attribute("stop-opacity")?.Value ?? StyleValue(st, "stop-opacity") ?? "1", 1);
                var c = Color(color) ?? Rgba.Black;
                c.A *= so;
                string off = st.Attribute("offset")?.Value ?? "0";
                float at = off.EndsWith('%') ? Num(off[..^1], 0) / 100 : Num(off, 0);
                p.Stops.Add(new GradientStop(Math.Clamp(at, 0, 1), c));
            }
            bool box = g.Attribute("gradientUnits")?.Value != "userSpaceOnUse";
            float Get(string a, float def) { var v = g.Attribute(a)?.Value; return v == null ? def : v.EndsWith('%') ? Num(v[..^1], 0) / 100 : Num(v, def); }
            Vector2 a0, a1;
            if (p.Kind == PaintKind.Linear) { a0 = new(Get("x1", 0), Get("y1", 0)); a1 = new(Get("x2", box ? 1 : 0), Get("y2", 0)); }
            else { float cx = Get("cx", 0.5f), cy = Get("cy", 0.5f), r = Get("r", 0.5f); a0 = new(cx, cy); a1 = new(cx + r, cy); }   // (a focal point is not kept)
            var gt = Transform(g.Attribute("gradientTransform")?.Value);
            a0 = Vector2.Transform(a0, gt); a1 = Vector2.Transform(a1, gt);
            if (box)
            {
                // the element's own box (before its transform: the contours are not transformed yet here)
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (var c in contours)
                    for (int i = 0; i < c.Knots.Length; i += 2) { x0 = MathF.Min(x0, c.Knots[i]); x1 = MathF.Max(x1, c.Knots[i]); y0 = MathF.Min(y0, c.Knots[i + 1]); y1 = MathF.Max(y1, c.Knots[i + 1]); }
                a0 = new(x0 + a0.X * (x1 - x0), y0 + a0.Y * (y1 - y0));
                a1 = new(x0 + a1.X * (x1 - x0), y0 + a1.Y * (y1 - y0));
            }
            a0 = Vector2.Transform(a0, m); a1 = Vector2.Transform(a1, m);
            p.X0 = a0.X; p.Y0 = a0.Y; p.X1 = a1.X; p.Y1 = a1.Y;
            if (p.Stops.Count == 0) { p.Kind = PaintKind.Solid; p.Color = Rgba.Black; }
            return p;
        }

        static bool HasStops(XElement g) { foreach (var e in g.Elements()) if (e.Name.LocalName == "stop") return true; return false; }

        static string? StyleValue(XElement e, string key)
        {
            if (e.Attribute("style") is not { } st) return null;
            foreach (var part in st.Value.Split(';'))
            {
                int colon = part.IndexOf(':');
                if (colon > 0 && part[..colon].Trim() == key) return part[(colon + 1)..].Trim();
            }
            return null;
        }

        static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase)
        {
            ["black"] = "#000000", ["white"] = "#ffffff", ["red"] = "#ff0000", ["green"] = "#008000", ["blue"] = "#0000ff",
            ["yellow"] = "#ffff00", ["orange"] = "#ffa500", ["purple"] = "#800080", ["gray"] = "#808080", ["grey"] = "#808080",
            ["pink"] = "#ffc0cb", ["brown"] = "#a52a2a", ["cyan"] = "#00ffff", ["magenta"] = "#ff00ff", ["lime"] = "#00ff00",
            ["navy"] = "#000080", ["teal"] = "#008080", ["silver"] = "#c0c0c0", ["gold"] = "#ffd700", ["maroon"] = "#800000",
        };

        static Rgba? Color(string v)
        {
            v = v.Trim();
            if (Named.TryGetValue(v, out var hex)) v = hex;
            if (v.StartsWith('#'))
            {
                string h = v[1..];
                if (h.Length == 3) h = $"{h[0]}{h[0]}{h[1]}{h[1]}{h[2]}{h[2]}";
                if (h.Length is 6 or 8 && uint.TryParse(h, NumberStyles.HexNumber, Inv, out uint x))
                {
                    if (h.Length == 6) x = (x << 8) | 0xff;
                    return new Rgba(((x >> 24) & 255) / 255f, ((x >> 16) & 255) / 255f, ((x >> 8) & 255) / 255f, (x & 255) / 255f);
                }
                return null;
            }
            if (v.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
            {
                int open = v.IndexOf('('), close = v.IndexOf(')');
                if (open < 0 || close < open) return null;
                var parts = v[(open + 1)..close].Split(',');
                float Ch(int i) => i < parts.Length ? (parts[i].Trim().EndsWith('%') ? Num(parts[i].Trim()[..^1], 0) / 100 : Num(parts[i], 0) / 255) : 1;
                float alpha = parts.Length > 3 ? Num(parts[3], 1) : 1;
                return new Rgba(Ch(0), Ch(1), Ch(2), alpha);
            }
            return null;
        }

        // ── Geometry: every element as contours of cubic knots ──

        static List<ShapeContour>? Geometry(XElement e)
        {
            float A(string n, float def = 0) => Num(e.Attribute(n)?.Value, def);
            switch (e.Name.LocalName)
            {
                case "path": return PathData(e.Attribute("d")?.Value ?? "");
                case "rect":
                {
                    float x = A("x"), y = A("y"), w = A("width"), h = A("height");
                    if (w <= 0 || h <= 0) return new();
                    float rx = A("rx", -1), ry = A("ry", -1);
                    if (rx < 0) rx = ry; if (ry < 0) ry = rx;
                    float r = MathF.Max(0, MathF.Min(MathF.Max(rx, 0), MathF.Max(ry, 0)));
                    var c = Paths.Rectangle(w, h, r);
                    Move(c, x + w / 2, y + h / 2);
                    return new() { c };
                }
                case "circle": { var c = Paths.Ellipse(A("r"), A("r")); Move(c, A("cx"), A("cy")); return new() { c }; }
                case "ellipse": { var c = Paths.Ellipse(A("rx"), A("ry")); Move(c, A("cx"), A("cy")); return new() { c }; }
                case "line": return new() { Open(new[] { A("x1"), A("y1"), A("x2"), A("y2") }) };
                case "polyline": return new() { Open(Numbers(e.Attribute("points")?.Value ?? "").ToArray()) };
                case "polygon": { var c = Open(Numbers(e.Attribute("points")?.Value ?? "").ToArray()); c.Closed = true; return new() { c }; }
                default: return null;
            }
        }

        static void Move(ShapeContour c, float dx, float dy) { for (int i = 0; i < c.Knots.Length; i += 2) { c.Knots[i] += dx; c.Knots[i + 1] += dy; } }

        static ShapeContour Open(float[] pts)
        {
            var k = new List<float>();
            for (int i = 0; i + 1 < pts.Length; i += 2) { k.Add(pts[i]); k.Add(pts[i + 1]); k.Add(pts[i]); k.Add(pts[i + 1]); k.Add(pts[i]); k.Add(pts[i + 1]); }
            return new ShapeContour { Closed = false, Knots = k.ToArray() };
        }

        /// <summary>SVG path data (M L H V C S Q T A Z, absolute and relative) as contours of cubic knots.</summary>
        public static List<ShapeContour> PathData(string d)
        {
            var result = new List<ShapeContour>();
            var knots = new List<float>();
            Vector2 cur = Vector2.Zero, start = Vector2.Zero, lastCtrl = Vector2.Zero;
            char lastCmd = ' ';
            int i = 0;
            void Flush(bool closed)
            {
                if (knots.Count >= 12)
                {
                    if (closed && knots.Count >= 12)
                    {
                        // a closing point on the first: the two become one knot (the last's in handle is kept)
                        int n = knots.Count;
                        if (MathF.Abs(knots[n - 4] - knots[2]) < 1e-4f && MathF.Abs(knots[n - 3] - knots[3]) < 1e-4f)
                        {
                            knots[0] = knots[n - 6]; knots[1] = knots[n - 5];
                            knots.RemoveRange(n - 6, 6);
                        }
                    }
                    result.Add(new ShapeContour { Closed = closed, Knots = knots.ToArray() });
                }
                knots.Clear();
            }
            void Point(Vector2 p) { knots.Add(p.X); knots.Add(p.Y); knots.Add(p.X); knots.Add(p.Y); knots.Add(p.X); knots.Add(p.Y); }
            void Curve(Vector2 c1, Vector2 c2, Vector2 p)
            {
                if (knots.Count < 6) Point(cur);
                knots[^2] = c1.X; knots[^1] = c1.Y;            // the previous knot's out handle
                knots.Add(c2.X); knots.Add(c2.Y); knots.Add(p.X); knots.Add(p.Y); knots.Add(p.X); knots.Add(p.Y);
            }
            char cmd = ' ';
            while (true)
            {
                SkipSpace(d, ref i);
                if (i >= d.Length) break;
                if (char.IsLetter(d[i])) { cmd = d[i++]; }
                else if (cmd == ' ') break;
                bool rel = char.IsLower(cmd);
                Vector2 Pt() { float x = Next(d, ref i), y = Next(d, ref i); return rel ? cur + new Vector2(x, y) : new Vector2(x, y); }
                switch (char.ToUpperInvariant(cmd))
                {
                    case 'M':
                        Flush(false);
                        cur = Pt(); start = cur; Point(cur);
                        cmd = rel ? 'l' : 'L';               // more pairs after a move are lines
                        break;
                    case 'L': { var p = Pt(); if (knots.Count < 6) Point(cur); Point(p); cur = p; break; }
                    case 'H': { float x = Next(d, ref i); var p = new Vector2(rel ? cur.X + x : x, cur.Y); if (knots.Count < 6) Point(cur); Point(p); cur = p; break; }
                    case 'V': { float y = Next(d, ref i); var p = new Vector2(cur.X, rel ? cur.Y + y : y); if (knots.Count < 6) Point(cur); Point(p); cur = p; break; }
                    case 'C': { var c1 = Pt(); var c2 = Pt(); var p = Pt(); Curve(c1, c2, p); lastCtrl = c2; cur = p; break; }
                    case 'S':
                    {
                        var c1 = lastCmd is 'C' or 'c' or 'S' or 's' ? 2 * cur - lastCtrl : cur;
                        var c2 = Pt(); var p = Pt(); Curve(c1, c2, p); lastCtrl = c2; cur = p; break;
                    }
                    case 'Q':
                    {
                        var q = Pt(); var p = Pt();
                        Curve(cur + 2f / 3 * (q - cur), p + 2f / 3 * (q - p), p); lastCtrl = q; cur = p; break;
                    }
                    case 'T':
                    {
                        var q = lastCmd is 'Q' or 'q' or 'T' or 't' ? 2 * cur - lastCtrl : cur;
                        var p = Pt(); Curve(cur + 2f / 3 * (q - cur), p + 2f / 3 * (q - p), p); lastCtrl = q; cur = p; break;
                    }
                    case 'A':
                    {
                        float rx = Next(d, ref i), ry = Next(d, ref i), rot = Next(d, ref i);
                        bool large = Flag(d, ref i), sweep = Flag(d, ref i);
                        var p = Pt();
                        Arc(cur, p, rx, ry, rot, large, sweep, Curve);
                        cur = p; break;
                    }
                    case 'Z':
                        if (knots.Count >= 6 && Vector2.Distance(cur, start) > 1e-4f) Point(start);
                        Flush(true);
                        cur = start;
                        break;
                    default: i++; break;
                }
                lastCmd = cmd;
            }
            Flush(false);
            return result;
        }

        /// <summary>An SVG elliptical arc from <paramref name="p0"/> to <paramref name="p1"/> as cubic curves (the standard centre conversion).</summary>
        static void Arc(Vector2 p0, Vector2 p1, float rx, float ry, float rotDeg, bool large, bool sweep, Action<Vector2, Vector2, Vector2> curve)
        {
            rx = MathF.Abs(rx); ry = MathF.Abs(ry);
            if (rx < 1e-6f || ry < 1e-6f || p0 == p1) { curve(p0, p1, p1); return; }
            float phi = rotDeg * MathF.PI / 180, cos = MathF.Cos(phi), sin = MathF.Sin(phi);
            var d = (p0 - p1) / 2;
            var p = new Vector2(cos * d.X + sin * d.Y, -sin * d.X + cos * d.Y);
            float lambda = p.X * p.X / (rx * rx) + p.Y * p.Y / (ry * ry);
            if (lambda > 1) { float s = MathF.Sqrt(lambda); rx *= s; ry *= s; }
            float num = rx * rx * ry * ry - rx * rx * p.Y * p.Y - ry * ry * p.X * p.X, den = rx * rx * p.Y * p.Y + ry * ry * p.X * p.X;
            float coef = (large == sweep ? -1 : 1) * MathF.Sqrt(MathF.Max(0, num / den));
            var cp = new Vector2(coef * rx * p.Y / ry, -coef * ry * p.X / rx);
            var c = new Vector2(cos * cp.X - sin * cp.Y, sin * cp.X + cos * cp.Y) + (p0 + p1) / 2;
            float Angle(Vector2 u, Vector2 v) => MathF.Atan2(u.X * v.Y - u.Y * v.X, Vector2.Dot(u, v));
            var u0 = new Vector2((p.X - cp.X) / rx, (p.Y - cp.Y) / ry);
            var u1 = new Vector2((-p.X - cp.X) / rx, (-p.Y - cp.Y) / ry);
            float t0 = Angle(Vector2.UnitX, u0), dt = Angle(u0, u1);
            if (!sweep && dt > 0) dt -= MathF.Tau; else if (sweep && dt < 0) dt += MathF.Tau;
            int segs = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(dt) / (MathF.PI / 2)));
            float step = dt / segs, k = 4f / 3 * MathF.Tan(step / 4);
            Vector2 At(float t) { float ct = MathF.Cos(t), st = MathF.Sin(t); return c + new Vector2(cos * rx * ct - sin * ry * st, sin * rx * ct + cos * ry * st); }
            Vector2 Tangent(float t) { float ct = MathF.Cos(t), st = MathF.Sin(t); return new Vector2(-cos * rx * st - sin * ry * ct, -sin * rx * st + cos * ry * ct); }
            for (int s = 0; s < segs; s++)
            {
                float a = t0 + s * step, b = a + step;
                var e = s == segs - 1 ? p1 : At(b);
                curve(At(a) + k * Tangent(a), At(b) - k * Tangent(b), e);
            }
        }

        // ── Small parsers ──

        static Matrix3x2 Transform(string? t)
        {
            var m = Matrix3x2.Identity;
            if (string.IsNullOrWhiteSpace(t)) return m;
            int i = 0;
            while (i < t.Length)
            {
                while (i < t.Length && !char.IsLetter(t[i])) i++;
                int start = i;
                while (i < t.Length && char.IsLetter(t[i])) i++;
                string name = t[start..i];
                int open = t.IndexOf('(', i), close = open < 0 ? -1 : t.IndexOf(')', open);
                if (open < 0 || close < 0) break;
                var a = Numbers(t[(open + 1)..close]);
                i = close + 1;
                Matrix3x2 x = name switch
                {
                    "translate" => Matrix3x2.CreateTranslation(a.Count > 0 ? a[0] : 0, a.Count > 1 ? a[1] : 0),
                    "scale" => Matrix3x2.CreateScale(a.Count > 0 ? a[0] : 1, a.Count > 1 ? a[1] : (a.Count > 0 ? a[0] : 1)),
                    "rotate" => a.Count >= 3
                        ? Matrix3x2.CreateRotation(a[0] * MathF.PI / 180, new Vector2(a[1], a[2]))
                        : Matrix3x2.CreateRotation((a.Count > 0 ? a[0] : 0) * MathF.PI / 180),
                    "skewX" => Matrix3x2.CreateSkew(MathF.Tan((a.Count > 0 ? a[0] : 0) * MathF.PI / 180), 0),
                    "skewY" => Matrix3x2.CreateSkew(0, MathF.Tan((a.Count > 0 ? a[0] : 0) * MathF.PI / 180)),
                    "matrix" when a.Count >= 6 => new Matrix3x2(a[0], a[1], a[2], a[3], a[4], a[5]),
                    _ => Matrix3x2.Identity,
                };
                m = x * m;   // later transforms in the list apply first
            }
            return m;
        }

        static float Num(string? v, float def)
        {
            if (string.IsNullOrWhiteSpace(v)) return def;
            v = v.Trim();
            int end = 0;
            while (end < v.Length && (char.IsDigit(v[end]) || v[end] is '.' or '-' or '+' or 'e' or 'E')) end++;
            return float.TryParse(v[..end], NumberStyles.Float, Inv, out float f) ? f : def;
        }

        static List<float> Numbers(string s)
        {
            var list = new List<float>();
            int i = 0;
            while (true)
            {
                SkipSpace(s, ref i);
                if (i >= s.Length) break;
                if (!(char.IsDigit(s[i]) || s[i] is '.' or '-' or '+')) { i++; continue; }
                list.Add(Next(s, ref i));
            }
            return list;
        }

        static void SkipSpace(string s, ref int i) { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',')) i++; }

        static bool Flag(string s, ref int i) { SkipSpace(s, ref i); bool f = i < s.Length && s[i] == '1'; if (i < s.Length) i++; return f; }

        /// <summary>The next number (SVG's compact forms too: "1.5.5" is 1.5 and .5, "1-2" is 1 and -2).</summary>
        static float Next(string s, ref int i)
        {
            SkipSpace(s, ref i);
            int start = i;
            if (i < s.Length && s[i] is '-' or '+') i++;
            bool dot = false, exp = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsDigit(c)) { i++; continue; }
                if (c == '.' && !dot && !exp) { dot = true; i++; continue; }
                if ((c == 'e' || c == 'E') && !exp && i > start) { exp = true; i++; if (i < s.Length && s[i] is '-' or '+') i++; continue; }
                break;
            }
            return float.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, Inv, out float f) ? f : 0;
        }
    }
}
