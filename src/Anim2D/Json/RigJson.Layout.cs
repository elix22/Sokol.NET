using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Layouts in the project file (plan M10): "layouts": [{ bone, width, height (a number: fixed; "hug"; "fill"), min / max,
    // aspect, grow, margin, pin, direction, wrap, columns, gap, padding, align, justify, rtl, clip, scroll, snap, endless,
    // scrollBar }]; attachments that fit their box carry "fitLayout": true (an image "slice": [left, top, right, bottom]).
    public static partial class RigJson
    {
        static readonly string[] LayoutDirections = { "row", "column", "grid", "stack" };
        static readonly string[] LayoutAligns = { "start", "center", "end", "stretch" };
        static readonly string[] LayoutJustifies = { "start", "center", "end", "spaceBetween", "spaceAround", "spaceEvenly" };
        static readonly string[] ScrollAxes = { "none", "vertical", "horizontal" };

        static (LayoutSize mode, float value) ReadSize(JsonElement e, string name, float def)
        {
            if (!e.TryGetProperty(name, out var v)) return (LayoutSize.Hug, def);
            if (v.ValueKind == JsonValueKind.Number) return (LayoutSize.Fixed, v.GetSingle());
            return (v.GetString() == "fill" ? LayoutSize.Fill : LayoutSize.Hug, def);
        }

        static void WriteSize(Utf8JsonWriter w, string name, LayoutSize mode, float value)
        {
            if (mode == LayoutSize.Fixed) w.WriteNumber(name, value);
            else if (mode == LayoutSize.Fill) w.WriteString(name, "fill");
        }

        static Edges ReadEdges(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out var v)) return default;
            if (v.ValueKind == JsonValueKind.Number) return new Edges(v.GetSingle());
            var f = Floats(e, name);
            return f.Length == 4 ? new Edges(f[0], f[1], f[2], f[3]) : f.Length == 2 ? new Edges(f[0], f[1], f[0], f[1]) : default;
        }

        static void WriteEdges(Utf8JsonWriter w, string name, Edges m)
        {
            if (m.Left == 0 && m.Top == 0 && m.Right == 0 && m.Bottom == 0) return;
            w.WriteStartArray(name); w.WriteNumberValue(m.Left); w.WriteNumberValue(m.Top); w.WriteNumberValue(m.Right); w.WriteNumberValue(m.Bottom); w.WriteEndArray();
        }

        static void ReadLayouts(JsonElement root, SkeletonData data)
        {
            if (!root.TryGetProperty("layouts", out var ls)) return;
            foreach (var e in ls.EnumerateArray())
            {
                var bone = data.FindBone(Str(e, "bone") ?? "") ?? throw new InvalidDataException($"a layout names no bone '{Str(e, "bone")}'");
                if (data.FindLayout(bone) != null) throw new InvalidDataException($"bone '{bone.Name}' has two layouts");
                data.Layouts.Add(ReadLayout(e, bone));
            }
        }

        /// <summary>A layout from its project file object (an editor's commands); fields left out keep their defaults.</summary>
        public static LayoutData LayoutFromJson(string json, BoneData bone)
        {
            using var doc = JsonDocument.Parse(json);
            return ReadLayout(doc.RootElement, bone);
        }

        /// <summary>A layout as its project file object.</summary>
        public static string LayoutToJson(LayoutData l)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms)) WriteLayout(w, l);
            return System.Text.Encoding.UTF8.GetString(ms.ToArray());
        }

        static LayoutData ReadLayout(JsonElement e, BoneData bone)
        {
            {
                var l = new LayoutData(bone);
                (l.WidthMode, l.Width) = ReadSize(e, "width", 100);
                (l.HeightMode, l.Height) = ReadSize(e, "height", 100);
                l.MinWidth = Float(e, "minWidth", 0); l.MaxWidth = Float(e, "maxWidth", float.PositiveInfinity);
                l.MinHeight = Float(e, "minHeight", 0); l.MaxHeight = Float(e, "maxHeight", float.PositiveInfinity);
                l.Aspect = Float(e, "aspect", 0); l.Grow = Float(e, "grow", 1);
                l.Margin = ReadEdges(e, "margin"); l.Padding = ReadEdges(e, "padding");
                if (e.TryGetProperty("pin", out var pin))
                {
                    l.Pinned = true;
                    l.PinLeft = Float(pin, "left", float.NaN); l.PinTop = Float(pin, "top", float.NaN);
                    l.PinRight = Float(pin, "right", float.NaN); l.PinBottom = Float(pin, "bottom", float.NaN);
                }
                l.Direction = Pick<LayoutDirection>(LayoutDirections, Str(e, "direction") ?? "column", "layout direction");
                l.Wrap = Bool(e, "wrap", false); l.Columns = Math.Max(1, Int(e, "columns", 2));
                var gap = ReadEdges(e, "gap");
                if (e.TryGetProperty("gap", out var gv) && gv.ValueKind == JsonValueKind.Number) { l.GapX = l.GapY = gv.GetSingle(); }
                else { l.GapX = gap.Left; l.GapY = gap.Top; }
                l.AlignItems = Pick<LayoutAlign>(LayoutAligns, Str(e, "align") ?? "start", "layout align");
                l.Justify = Pick<LayoutJustify>(LayoutJustifies, Str(e, "justify") ?? "start", "layout justify");
                l.RightToLeft = Bool(e, "rtl", false); l.Clip = Bool(e, "clip", false);
                l.Scroll = Pick<ScrollAxis>(ScrollAxes, Str(e, "scroll") ?? "none", "scroll");
                l.Snap = Bool(e, "snap", false); l.Endless = Bool(e, "endless", false); l.ScrollBar = Bool(e, "scrollBar", true);
                return l;
            }
        }

        static void WriteLayouts(Utf8JsonWriter w, SkeletonData data)
        {
            if (data.Layouts.Count == 0) return;
            w.WriteStartArray("layouts");
            foreach (var l in data.Layouts) WriteLayout(w, l);
            w.WriteEndArray();
        }

        static void WriteLayout(Utf8JsonWriter w, LayoutData l)
        {
            {
                w.WriteStartObject();
                w.WriteString("bone", l.Bone.Name);
                WriteSize(w, "width", l.WidthMode, l.Width); WriteSize(w, "height", l.HeightMode, l.Height);
                Num(w, "minWidth", l.MinWidth, 0); if (!float.IsPositiveInfinity(l.MaxWidth)) w.WriteNumber("maxWidth", l.MaxWidth);
                Num(w, "minHeight", l.MinHeight, 0); if (!float.IsPositiveInfinity(l.MaxHeight)) w.WriteNumber("maxHeight", l.MaxHeight);
                Num(w, "aspect", l.Aspect, 0); Num(w, "grow", l.Grow, 1);
                WriteEdges(w, "margin", l.Margin); WriteEdges(w, "padding", l.Padding);
                if (l.Pinned)
                {
                    w.WriteStartObject("pin");
                    if (!float.IsNaN(l.PinLeft)) w.WriteNumber("left", l.PinLeft);
                    if (!float.IsNaN(l.PinTop)) w.WriteNumber("top", l.PinTop);
                    if (!float.IsNaN(l.PinRight)) w.WriteNumber("right", l.PinRight);
                    if (!float.IsNaN(l.PinBottom)) w.WriteNumber("bottom", l.PinBottom);
                    w.WriteEndObject();
                }
                if (l.Direction != LayoutDirection.Column) w.WriteString("direction", LayoutDirections[(int)l.Direction]);
                if (l.Wrap) w.WriteBoolean("wrap", true);
                if (l.Direction == LayoutDirection.Grid) w.WriteNumber("columns", l.Columns);
                if (l.GapX != 0 || l.GapY != 0) { w.WriteStartArray("gap"); w.WriteNumberValue(l.GapX); w.WriteNumberValue(l.GapY); w.WriteEndArray(); }
                if (l.AlignItems != LayoutAlign.Start) w.WriteString("align", LayoutAligns[(int)l.AlignItems]);
                if (l.Justify != LayoutJustify.Start) w.WriteString("justify", LayoutJustifies[(int)l.Justify]);
                if (l.RightToLeft) w.WriteBoolean("rtl", true);
                if (l.Clip) w.WriteBoolean("clip", true);
                if (l.Scroll != ScrollAxis.None) w.WriteString("scroll", ScrollAxes[(int)l.Scroll]);
                if (l.Snap) w.WriteBoolean("snap", true);
                if (l.Endless) w.WriteBoolean("endless", true);
                if (!l.ScrollBar) w.WriteBoolean("scrollBar", false);
                w.WriteEndObject();
            }
        }
    }
}
