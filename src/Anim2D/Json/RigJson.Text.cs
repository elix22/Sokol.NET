using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Text in the project file (plan M9): "type": "text" attachments, the skeleton's "fonts" list, and text keys in an
    // animation: "text": { skin: { slot: { text: { "opacity" | "modifier0.offset" | "modifier1.tint": keys } } } }.
    public static partial class RigJson
    {
        static readonly string[] TextAligns = { "start", "center", "end" };
        static readonly string[] VAligns = { "top", "middle", "bottom" };
        static readonly string[] Sizings = { "fixed", "autoWidth", "autoHeight" };
        static readonly string[] Overflows = { "visible", "clip", "ellipsis", "fit" };
        static readonly string[] TextDirections = { "auto", "ltr", "rtl" };
        static readonly string[] Renders = { "auto", "atlas", "outline" };
        static readonly string[] Units = { "letters", "words", "lines" };
        static readonly string[] Falloffs = { "linear", "smooth", "step" };

        /// <summary>A text attachment from its project file object (an editor's commands).</summary>
        public static TextAttachment TextFromJson(string json, string name)
        {
            using var doc = JsonDocument.Parse(json);
            return ReadText(doc.RootElement, name);
        }

        /// <summary>A text attachment as its project file object.</summary>
        public static string TextToJson(TextAttachment t)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); WriteText(w, t); w.WriteEndObject(); }
            return System.Text.Encoding.UTF8.GetString(ms.ToArray());
        }

        static TextAttachment ReadText(JsonElement e, string name)
        {
            var t = new TextAttachment(name)
            {
                Text = Str(e, "text") ?? "",
                X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0),
                Width = Float(e, "width", 300), Height = Float(e, "height", 100),
                LineHeight = Float(e, "lineHeight", 1), ParagraphSpacing = Float(e, "paragraphSpacing", 0),
                Align = Pick<TextAlign>(TextAligns, Str(e, "align") ?? "start", "text alignment"),
                VAlign = Pick<TextVAlign>(VAligns, Str(e, "valign") ?? "top", "text vertical alignment"),
                Sizing = Pick<TextSizing>(Sizings, Str(e, "sizing") ?? "autoHeight", "text sizing"),
                Overflow = Pick<TextOverflow>(Overflows, Str(e, "overflow") ?? "visible", "text overflow"),
                Direction = Pick<TextDirection>(TextDirections, Str(e, "direction") ?? "auto", "text direction"),
                Render = Pick<TextRender>(Renders, Str(e, "render") ?? "auto", "text render"),
                Wrap = Bool(e, "wrap", true), Opacity = Float(e, "opacity", 1), PathStart = Float(e, "pathStart", 0),
                FitLayout = Bool(e, "fitLayout", false),
            };
            if (e.TryGetProperty("styles", out var ss))
                foreach (var se in ss.EnumerateArray())
                {
                    var st = new TextStyle
                    {
                        Name = Str(se, "name") ?? "", Font = Str(se, "font") ?? "", Size = Float(se, "size", 32),
                        Color = Color(se, "color", Rgba.White), LetterSpacing = Float(se, "letterSpacing", 0),
                    };
                    if (se.TryGetProperty("axes", out var ax)) foreach (var a in ax.EnumerateObject()) st.Axes[a.Name] = (float)a.Value.GetDouble();
                    if (se.TryGetProperty("fallbacks", out var fb))
                    {
                        var list = new List<string>();
                        foreach (var f in fb.EnumerateArray()) list.Add(f.GetString() ?? "");
                        st.Fallbacks = list.ToArray();
                    }
                    t.Styles.Add(st);
                }
            if (e.TryGetProperty("runs", out var rs))
                foreach (var re in rs.EnumerateArray())
                {
                    var r = new TextRun(Int(re, "start", 0), Int(re, "length", 0), Int(re, "style", 0));
                    if (r.Start < 0 || r.Length < 0 || r.Style < 0 || r.Style >= Math.Max(1, t.Styles.Count))
                        throw new InvalidDataException($"text '{name}': a run names no style or a bad stretch");
                    t.Runs.Add(r);
                }
            if (e.TryGetProperty("modifiers", out var ms))
                foreach (var me in ms.EnumerateArray())
                    t.Modifiers.Add(new TextModifier
                    {
                        Unit = Pick<ModifierUnit>(Units, Str(me, "unit") ?? "letters", "modifier unit"),
                        Falloff = Pick<ModifierFalloff>(Falloffs, Str(me, "falloff") ?? "smooth", "modifier falloff"),
                        From = Float(me, "from", 0), To = Float(me, "to", 1), Offset = Float(me, "offset", 0), Softness = Float(me, "softness", 0),
                        Strength = Float(me, "strength", 1), X = Float(me, "x", 0), Y = Float(me, "y", 0), Rotation = Float(me, "rotation", 0),
                        Scale = Float(me, "scale", 1), Opacity = Float(me, "opacity", 1), Tint = Color(me, "tint", new Rgba(1, 1, 1, 0)),
                        AroundMiddle = Bool(me, "aroundMiddle", true),
                    });
            if (e.TryGetProperty("path", out var pe))
            {
                var knots = Floats(pe, "knots");
                if (knots.Length % 6 != 0) throw new InvalidDataException($"text '{name}': path knots come in sixes");
                t.Path = new ShapeContour { Closed = Bool(pe, "closed", false), Knots = knots };
            }
            return t;
        }

        static void WriteText(Utf8JsonWriter w, TextAttachment t)
        {
            w.WriteString("text", t.Text);
            Num(w, "x", t.X, 0); Num(w, "y", t.Y, 0); Num(w, "rotation", t.Rotation, 0);
            Num(w, "width", t.Width, 300); Num(w, "height", t.Height, 100);
            Num(w, "lineHeight", t.LineHeight, 1); Num(w, "paragraphSpacing", t.ParagraphSpacing, 0);
            if (t.Align != TextAlign.Start) w.WriteString("align", TextAligns[(int)t.Align]);
            if (t.VAlign != TextVAlign.Top) w.WriteString("valign", VAligns[(int)t.VAlign]);
            if (t.Sizing != TextSizing.AutoHeight) w.WriteString("sizing", Sizings[(int)t.Sizing]);
            if (t.Overflow != TextOverflow.Visible) w.WriteString("overflow", Overflows[(int)t.Overflow]);
            if (t.Direction != TextDirection.Auto) w.WriteString("direction", TextDirections[(int)t.Direction]);
            if (t.Render != TextRender.Auto) w.WriteString("render", Renders[(int)t.Render]);
            if (!t.Wrap) w.WriteBoolean("wrap", false);
            if (t.FitLayout) w.WriteBoolean("fitLayout", true);
            Num(w, "opacity", t.Opacity, 1);
            w.WriteStartArray("styles");
            foreach (var s in t.Styles)
            {
                w.WriteStartObject();
                if (s.Name.Length > 0) w.WriteString("name", s.Name);
                if (s.Font.Length > 0) w.WriteString("font", s.Font);
                if (s.Fallbacks.Length > 0) { w.WriteStartArray("fallbacks"); foreach (var f in s.Fallbacks) w.WriteStringValue(f); w.WriteEndArray(); }
                w.WriteNumber("size", s.Size);
                if (!s.Color.Equals(Rgba.White)) w.WriteString("color", s.Color.ToHex());
                Num(w, "letterSpacing", s.LetterSpacing, 0);
                if (s.Axes.Count > 0) { w.WriteStartObject("axes"); foreach (var (tag, v) in s.Axes) w.WriteNumber(tag, v); w.WriteEndObject(); }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (t.Runs.Count > 0)
            {
                w.WriteStartArray("runs");
                foreach (var r in t.Runs) { w.WriteStartObject(); w.WriteNumber("start", r.Start); w.WriteNumber("length", r.Length); w.WriteNumber("style", r.Style); w.WriteEndObject(); }
                w.WriteEndArray();
            }
            if (t.Modifiers.Count > 0)
            {
                w.WriteStartArray("modifiers");
                foreach (var m in t.Modifiers)
                {
                    w.WriteStartObject();
                    w.WriteString("unit", Units[(int)m.Unit]);
                    if (m.Falloff != ModifierFalloff.Smooth) w.WriteString("falloff", Falloffs[(int)m.Falloff]);
                    Num(w, "from", m.From, 0); Num(w, "to", m.To, 1); Num(w, "offset", m.Offset, 0); Num(w, "softness", m.Softness, 0);
                    Num(w, "strength", m.Strength, 1); Num(w, "x", m.X, 0); Num(w, "y", m.Y, 0); Num(w, "rotation", m.Rotation, 0);
                    Num(w, "scale", m.Scale, 1); Num(w, "opacity", m.Opacity, 1);
                    if (m.Tint.A > 0) w.WriteString("tint", m.Tint.ToHex().Length == 6 ? m.Tint.ToHex() + "ff" : m.Tint.ToHex());
                    if (!m.AroundMiddle) w.WriteBoolean("aroundMiddle", false);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (t.Path != null)
            {
                w.WriteStartObject("path");
                if (t.Path.Closed) w.WriteBoolean("closed", true);
                w.WriteStartArray("knots"); foreach (var k in t.Path.Knots) w.WriteNumberValue(k); w.WriteEndArray();
                w.WriteEndObject();
                Num(w, "pathStart", t.PathStart, 0);
            }
        }

        static void ReadFonts(JsonElement root, SkeletonData data)
        {
            if (!root.TryGetProperty("fonts", out var fs)) return;
            foreach (var f in fs.EnumerateArray())
            {
                string name = Str(f, "name") ?? throw new InvalidDataException("a font has no name");
                data.FontFiles[name] = Str(f, "file") ?? name + ".ttf";
            }
        }

        static void WriteFonts(Utf8JsonWriter w, SkeletonData data)
        {
            if (data.FontFiles.Count == 0) return;
            w.WriteStartArray("fonts");
            var names = new List<string>(data.FontFiles.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (var n in names) { w.WriteStartObject(); w.WriteString("name", n); w.WriteString("file", data.FontFiles[n]); w.WriteEndObject(); }
            w.WriteEndArray();
        }

        static void ReadTextKeys(JsonElement ae, SkeletonData data, AnimationData anim)
        {
            if (!ae.TryGetProperty("text", out var bySkin)) return;
            foreach (var kp in bySkin.EnumerateObject())
            {
                var skin = data.FindSkin(kp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no skin '{kp.Name}'");
                foreach (var sp in kp.Value.EnumerateObject())
                {
                    var slot = data.FindSlot(sp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no slot '{sp.Name}'");
                    foreach (var ap in sp.Value.EnumerateObject())
                    {
                        if (skin.Get(slot.Index, ap.Name) is not TextAttachment text)
                            throw new InvalidDataException($"animation '{anim.Name}': no text '{ap.Name}' in slot '{sp.Name}'");
                        foreach (var tp in ap.Value.EnumerateObject())
                        {
                            int n = tp.Value.GetArrayLength();
                            if (n == 0) continue;
                            string where = $"animation '{anim.Name}', text '{ap.Name}'";
                            if (!TextChannels.TryParse(tp.Name, out var p, out int mod) || TextChannels.Start(text, p, mod) < 0)
                                throw new InvalidDataException($"{where}: no {tp.Name}");
                            var t = new TextTimeline(n, slot.Index, text, p, mod);
                            ReadCurveKeys(t, tp.Value, (ke, vals) =>
                            {
                                if (p == TextProperty.ModifierTint) { var c = Color(ke, "color", Rgba.White); vals[0] = c.R; vals[1] = c.G; vals[2] = c.B; vals[3] = c.A; }
                                else vals[0] = Float(ke, "value", 0);
                            });
                            anim.Timelines.Add(t);
                        }
                    }
                }
            }
        }

        static void WriteTextKeys(Utf8JsonWriter w, List<Timeline> textTls, Dictionary<Attachment, (string skin, string slot, string name)> owners)
        {
            if (textTls.Count == 0) return;
            var tree = new SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, List<TextTimeline>>>>(StringComparer.Ordinal);
            foreach (TextTimeline t in textTls)
            {
                if (!owners.TryGetValue(t.Attachment, out var o)) throw new InvalidDataException("text keys name a text that is in no skin");
                if (!tree.TryGetValue(o.skin, out var bySlot)) tree[o.skin] = bySlot = new(StringComparer.Ordinal);
                if (!bySlot.TryGetValue(o.slot, out var byName)) bySlot[o.slot] = byName = new(StringComparer.Ordinal);
                if (!byName.TryGetValue(o.name, out var list)) byName[o.name] = list = new();
                list.Add(t);
            }
            w.WriteStartObject("text");
            foreach (var sk in tree)
            {
                w.WriteStartObject(sk.Key);
                foreach (var sl in sk.Value)
                {
                    w.WriteStartObject(sl.Key);
                    foreach (var at in sl.Value)
                    {
                        w.WriteStartObject(at.Key);
                        foreach (var t in at.Value)
                        {
                            w.WriteStartArray(TextChannels.Name(t.Property, t.Modifier));
                            for (int k = 0; k < t.KeyCount; k++)
                            {
                                w.WriteStartObject();
                                w.WriteNumber("time", t.Times[k]);
                                int o = k * t.Channels;
                                if (t.Property == TextProperty.ModifierTint)
                                {
                                    var c = new Rgba(t.Values[o], t.Values[o + 1], t.Values[o + 2], t.Values[o + 3]);
                                    w.WriteString("color", c.A >= 1 ? c.ToHex() : c.ToHex());
                                }
                                else w.WriteNumber("value", t.Values[o]);
                                WriteCurve(w, t, k);
                                w.WriteEndObject();
                            }
                            w.WriteEndArray();
                        }
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
    }
}
