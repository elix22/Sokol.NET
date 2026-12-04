using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Vector shapes in a project file: { "type": "shape", "kind", x, y, rotation, width, height, cornerRadius, sides,
    // innerRadius, opacity, contours: [{ closed, knots }], fills: [{ rule, feather, paint }], strokes: [{ width, cap, join,
    // align, miterLimit, trimStart, trimEnd, trimOffset, dashes, dashOffset, paint }] }; paint: { kind, color, opacity,
    // from: [x, y], to: [x, y], stops: [{ at, color }] }.
    public static partial class RigJson
    {
        static readonly string[] ShapeKinds = { "path", "rectangle", "ellipse", "polygon", "star", "triangle" };
        static readonly string[] Rules = { "nonZero", "evenOdd" };
        static readonly string[] Caps = { "butt", "round", "square" };
        static readonly string[] Joins = { "miter", "round", "bevel" };
        static readonly string[] Aligns = { "center", "inside", "outside" };
        static readonly string[] PaintKinds = { "solid", "linear", "radial" };

        /// <summary>A shape from its project-file JSON (the "shape" attachment object), for tools that make shapes.</summary>
        public static ShapeAttachment ShapeFromJson(string json, string name)
        {
            using var doc = JsonDocument.Parse(json);
            return ReadShape(doc.RootElement, name);
        }

        static ShapeAttachment ReadShape(JsonElement e, string name)
        {
            var s = new ShapeAttachment(name)
            {
                Kind = Pick<ShapeKind>(ShapeKinds, Str(e, "kind") ?? "path", "shape kind"),
                X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0),
                Width = Float(e, "width", 100), Height = Float(e, "height", 100), CornerRadius = Float(e, "cornerRadius", 0),
                Sides = Int(e, "sides", 5), InnerRadius = Float(e, "innerRadius", 0.5f), Opacity = Float(e, "opacity", 1),
                FitLayout = Bool(e, "fitLayout", false),
            };
            if (e.TryGetProperty("contours", out var cs))
                foreach (var c in cs.EnumerateArray())
                {
                    var knots = Floats(c, "knots");
                    if (knots.Length % 6 != 0) throw new InvalidDataException($"shape '{name}': knots come in sixes");
                    var sc = new ShapeContour { Closed = Bool(c, "closed", true), Knots = knots };
                    if (c.TryGetProperty("bones", out var be))
                    {
                        var bones = new int[be.GetArrayLength()];
                        int i = 0;
                        foreach (var b in be.EnumerateArray()) bones[i++] = b.GetInt32();
                        sc.Bones = bones;
                        sc.Weights = Floats(c, "weights");
                    }
                    s.Contours.Add(sc);
                }
            if (e.TryGetProperty("fills", out var fs))
                foreach (var f in fs.EnumerateArray())
                    s.Fills.Add(new ShapeFill
                    {
                        Rule = Pick<FillRule>(Rules, Str(f, "rule") ?? "nonZero", "fill rule"), Feather = Float(f, "feather", 0),
                        Blur = Float(f, "blur", 0), Visible = Bool(f, "visible", true), Paint = ReadPaint(f),
                    });
            if (e.TryGetProperty("strokes", out var ss))
                foreach (var t in ss.EnumerateArray())
                    s.Strokes.Add(new ShapeStroke
                    {
                        Width = Float(t, "width", 1), Cap = Pick<StrokeCap>(Caps, Str(t, "cap") ?? "butt", "cap"), Join = Pick<StrokeJoin>(Joins, Str(t, "join") ?? "miter", "join"),
                        Align = Pick<StrokeAlign>(Aligns, Str(t, "align") ?? "center", "align"), MiterLimit = Float(t, "miterLimit", 4),
                        TrimStart = Float(t, "trimStart", 0), TrimEnd = Float(t, "trimEnd", 1), TrimOffset = Float(t, "trimOffset", 0),
                        Dashes = t.TryGetProperty("dashes", out _) ? Floats(t, "dashes") : Array.Empty<float>(), DashOffset = Float(t, "dashOffset", 0),
                        Visible = Bool(t, "visible", true), Paint = ReadPaint(t),
                    });
            return s;
        }

        static Paint ReadPaint(JsonElement owner)
        {
            if (!owner.TryGetProperty("paint", out var p)) return new Paint();
            var paint = new Paint
            {
                Kind = Pick<PaintKind>(PaintKinds, Str(p, "kind") ?? "solid", "paint kind"),
                Color = Str(p, "color") is string c ? Rgba.FromHex(c) : Rgba.White, Opacity = Float(p, "opacity", 1),
            };
            if (p.TryGetProperty("from", out _)) { var f = Floats(p, "from"); if (f.Length == 2) { paint.X0 = f[0]; paint.Y0 = f[1]; } }
            if (p.TryGetProperty("to", out _)) { var t = Floats(p, "to"); if (t.Length == 2) { paint.X1 = t[0]; paint.Y1 = t[1]; } }
            if (p.TryGetProperty("stops", out var stops))
                foreach (var st in stops.EnumerateArray())
                    paint.Stops.Add(new GradientStop(Float(st, "at", 0), Str(st, "color") is string sc ? Rgba.FromHex(sc) : Rgba.White));
            return paint;
        }

        static void WriteShape(Utf8JsonWriter w, ShapeAttachment s)
        {
            w.WriteString("kind", ShapeKinds[(int)s.Kind]);
            Num(w, "x", s.X, 0); Num(w, "y", s.Y, 0); Num(w, "rotation", s.Rotation, 0);
            if (s.Kind != ShapeKind.Path) { Num(w, "width", s.Width, 100); Num(w, "height", s.Height, 100); }
            Num(w, "cornerRadius", s.CornerRadius, 0);
            if (s.FitLayout) w.WriteBoolean("fitLayout", true);
            if (s.Kind is ShapeKind.Polygon or ShapeKind.Star) { w.WriteNumber("sides", s.Sides); Num(w, "innerRadius", s.InnerRadius, 0.5f); }
            Num(w, "opacity", s.Opacity, 1);
            if (s.Contours.Count > 0)
            {
                w.WriteStartArray("contours");
                foreach (var c in s.Contours)
                {
                    w.WriteStartObject();
                    if (!c.Closed) w.WriteBoolean("closed", false);
                    w.WriteStartArray("knots"); foreach (var k in c.Knots) w.WriteNumberValue(Math.Round(k, 3)); w.WriteEndArray();
                    if (c.Bones != null && c.Weights != null)
                    {
                        w.WriteStartArray("bones"); foreach (var b in c.Bones) w.WriteNumberValue(b); w.WriteEndArray();
                        w.WriteStartArray("weights"); foreach (var k in c.Weights) w.WriteNumberValue(Math.Round(k, 4)); w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            w.WriteStartArray("fills");
            foreach (var f in s.Fills)
            {
                w.WriteStartObject();
                if (f.Rule != FillRule.NonZero) w.WriteString("rule", Rules[(int)f.Rule]);
                Num(w, "feather", f.Feather, 0);
                Num(w, "blur", f.Blur, 0);
                if (!f.Visible) w.WriteBoolean("visible", false);
                WritePaint(w, f.Paint);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("strokes");
            foreach (var t in s.Strokes)
            {
                w.WriteStartObject();
                Num(w, "width", t.Width, 1);
                if (t.Cap != StrokeCap.Butt) w.WriteString("cap", Caps[(int)t.Cap]);
                if (t.Join != StrokeJoin.Miter) w.WriteString("join", Joins[(int)t.Join]);
                if (t.Align != StrokeAlign.Center) w.WriteString("align", Aligns[(int)t.Align]);
                Num(w, "miterLimit", t.MiterLimit, 4);
                Num(w, "trimStart", t.TrimStart, 0); Num(w, "trimEnd", t.TrimEnd, 1); Num(w, "trimOffset", t.TrimOffset, 0);
                if (t.Dashes.Length > 0) { w.WriteStartArray("dashes"); foreach (var d in t.Dashes) w.WriteNumberValue(d); w.WriteEndArray(); }
                Num(w, "dashOffset", t.DashOffset, 0);
                if (!t.Visible) w.WriteBoolean("visible", false);
                WritePaint(w, t.Paint);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static void WritePaint(Utf8JsonWriter w, Paint p)
        {
            w.WriteStartObject("paint");
            w.WriteString("kind", PaintKinds[(int)p.Kind]);
            if (p.Kind == PaintKind.Solid) w.WriteString("color", p.Color.ToHex());
            else
            {
                w.WriteStartArray("from"); w.WriteNumberValue(p.X0); w.WriteNumberValue(p.Y0); w.WriteEndArray();
                w.WriteStartArray("to"); w.WriteNumberValue(p.X1); w.WriteNumberValue(p.Y1); w.WriteEndArray();
                w.WriteStartArray("stops");
                foreach (var s in p.Stops) { w.WriteStartObject(); w.WriteNumber("at", s.Position); w.WriteString("color", s.Color.ToHex()); w.WriteEndObject(); }
                w.WriteEndArray();
            }
            Num(w, "opacity", p.Opacity, 1);
            w.WriteEndObject();
        }
    }
}
