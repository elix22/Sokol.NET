using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Shape keys in an animation: "shape": { skin: { slot: { shape: { "position": [...], "fill0.color": [...], "path": [...] } } } }.
    // A setting's keys hold "value" (one number), "values" (several) or "color" (a colour); path keys hold "offsets".
    public static partial class RigJson
    {
        static (ShapeProperty p, int index) ParseShapeKeyName(string name, string where) =>
            ShapeChannels.TryParse(name, out var p, out int index) ? (p, index) : throw new InvalidDataException($"{where}: unknown shape setting '{name}'");

        static void ReadShapeKeys(JsonElement ae, SkeletonData data, AnimationData anim)
        {
            if (!ae.TryGetProperty("shape", out var bySkin)) return;
            foreach (var kp in bySkin.EnumerateObject())
            {
                var skin = data.FindSkin(kp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no skin '{kp.Name}'");
                foreach (var sp in kp.Value.EnumerateObject())
                {
                    var slot = data.FindSlot(sp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no slot '{sp.Name}'");
                    foreach (var ap in sp.Value.EnumerateObject())
                    {
                        if (skin.Get(slot.Index, ap.Name) is not ShapeAttachment shape)
                            throw new InvalidDataException($"animation '{anim.Name}': no shape '{ap.Name}' in slot '{sp.Name}'");
                        foreach (var tp in ap.Value.EnumerateObject())
                        {
                            int n = tp.Value.GetArrayLength();
                            if (n == 0) continue;
                            string where = $"animation '{anim.Name}', shape '{ap.Name}'";
                            if (tp.Name == "path") { anim.Timelines.Add(ReadShapePath(tp.Value, n, slot.Index, shape, where)); continue; }
                            var (p, index) = ParseShapeKeyName(tp.Name, where);
                            if (ShapeChannels.Start(shape, p, index) < 0) throw new InvalidDataException($"{where}: no {tp.Name}");
                            var t = new ShapeTimeline(n, slot.Index, shape, p, index);
                            bool color = p is ShapeProperty.FillColor or ShapeProperty.StrokeColor;
                            ReadCurveKeys(t, tp.Value, (ke, vals) =>
                            {
                                if (color)
                                {
                                    var c = Color(ke, "color", Rgba.White);
                                    vals[0] = c.R; vals[1] = c.G; vals[2] = c.B; vals[3] = c.A;
                                }
                                else if (vals.Length == 1) vals[0] = Float(ke, "value", 0);
                                else
                                {
                                    var v = Floats(ke, "values");
                                    if (v.Length != vals.Length) throw new InvalidDataException($"{where}: {tp.Name} keys need {vals.Length} values");
                                    v.CopyTo(vals);
                                }
                            });
                            anim.Timelines.Add(t);
                        }
                    }
                }
            }
        }

        static ShapePathTimeline ReadShapePath(JsonElement keys, int n, int slot, ShapeAttachment shape, string where)
        {
            var t = new ShapePathTimeline(n, slot, shape);
            int k = 0, len = t.Length;
            var curves = new List<(int key, JsonElement c)>();
            foreach (var ke in keys.EnumerateArray())
            {
                float[]? offs = ke.TryGetProperty("offsets", out var oe) && oe.ValueKind == JsonValueKind.Array ? Floats(ke, "offsets") : null;
                if (offs != null && offs.Length != len) throw new InvalidDataException($"{where}: path keys need {len} offsets");
                var curve = CurveType.Linear;
                if (ke.TryGetProperty("curve", out var ce))
                {
                    if (ce.ValueKind == JsonValueKind.String && Curves.TryParse(ce.GetString(), out var named) && named != CurveType.Bezier) curve = named;
                    else if (ce.ValueKind == JsonValueKind.Array) { curve = CurveType.Bezier; curves.Add((k, ce)); }
                }
                t.SetKey(k++, Float(ke, "time", 0), offs, curve);
            }
            foreach (var (key, c) in curves)
                if (key < n - 1 && c.GetArrayLength() == 4)
                    t.Progress.SetBezier(key, 0, c[0].GetSingle(), c[1].GetSingle() + key, c[2].GetSingle(), c[3].GetSingle() + key);
            return t;
        }

        static void WriteShapeKeys(Utf8JsonWriter w, List<Timeline> shapeTls, Dictionary<Attachment, (string skin, string slot, string name)> owners)
        {
            if (shapeTls.Count == 0) return;
            // skin → slot → shape → timelines, in name order
            var tree = new SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, List<Timeline>>>>(StringComparer.Ordinal);
            foreach (var t in shapeTls)
            {
                var att = t is ShapeTimeline st ? st.Attachment : ((ShapePathTimeline)t).Attachment;
                if (!owners.TryGetValue(att, out var o)) throw new InvalidDataException("shape keys name a shape that is in no skin");
                if (!tree.TryGetValue(o.skin, out var bySlot)) tree[o.skin] = bySlot = new(StringComparer.Ordinal);
                if (!bySlot.TryGetValue(o.slot, out var byName)) bySlot[o.slot] = byName = new(StringComparer.Ordinal);
                if (!byName.TryGetValue(o.name, out var list)) byName[o.name] = list = new();
                list.Add(t);
            }
            w.WriteStartObject("shape");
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
                            if (t is ShapeTimeline s) WriteShapeTimeline(w, s);
                            else WriteShapePath(w, (ShapePathTimeline)t);
                        }
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }

        static void WriteShapeTimeline(Utf8JsonWriter w, ShapeTimeline t)
        {
            w.WriteStartArray(ShapeChannels.Name(t.Property, t.Index));
            bool color = t.Property is ShapeProperty.FillColor or ShapeProperty.StrokeColor;
            for (int k = 0; k < t.KeyCount; k++)
            {
                w.WriteStartObject();
                w.WriteNumber("time", t.Times[k]);
                int o = k * t.Channels;
                if (color) w.WriteString("color", new Rgba(t.Values[o], t.Values[o + 1], t.Values[o + 2], t.Values[o + 3]).ToHex());
                else if (t.Channels == 1) w.WriteNumber("value", t.Values[o]);
                else { w.WriteStartArray("values"); for (int c = 0; c < t.Channels; c++) w.WriteNumberValue(t.Values[o + c]); w.WriteEndArray(); }
                WriteCurve(w, t, k);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static void WriteShapePath(Utf8JsonWriter w, ShapePathTimeline t)
        {
            w.WriteStartArray("path");
            for (int k = 0; k < t.KeyCount; k++)
            {
                w.WriteStartObject();
                w.WriteNumber("time", t.Times[k]);
                var o = t.Offsets[k];
                if (o != null) { w.WriteStartArray("offsets"); foreach (var v in o) w.WriteNumberValue(v); w.WriteEndArray(); }
                if (k < t.KeyCount - 1)
                {
                    if (t.Progress.Curves[k] == CurveType.Stepped) w.WriteString("curve", "stepped");
                    else if (t.Progress.Curves[k] != CurveType.Linear && t.Progress.Curves[k] != CurveType.Bezier) w.WriteString("curve", Curves.Name(t.Progress.Curves[k]));
                    else if (t.Progress.TryGetBezier(k, 0, out var t1, out var v1, out var t2, out var v2))
                    {
                        w.WriteStartArray("curve");
                        w.WriteNumberValue(t1); w.WriteNumberValue(v1 - k); w.WriteNumberValue(t2); w.WriteNumberValue(v2 - k);
                        w.WriteEndArray();
                    }
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
    }
}
