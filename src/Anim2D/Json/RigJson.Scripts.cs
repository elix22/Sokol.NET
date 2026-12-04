using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Scripts in the project file (plan M11): "scripts": [{ name, class, kind, target, attachment, settings: [{ name, number |
    // toggle | color | text }] }]; their keys in an animation: "scripts": { use: { setting: [{ time, value (a number, or
    // [r, g, b, a] for a colour), curve }] } }.
    public static partial class RigJson
    {
        public static readonly string[] ScriptKindNames = { "node", "layout", "converter", "pathEffect", "condition", "action", "curve" };

        static void ReadScripts(JsonElement root, SkeletonData data)
        {
            if (!root.TryGetProperty("scripts", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
            foreach (var e in arr.EnumerateArray())
            {
                string name = Str(e, "name") ?? throw new InvalidDataException("a script has no name");
                string cls = Str(e, "class") ?? throw new InvalidDataException($"script '{name}' names no class");
                var use = new ScriptData(name, cls, Pick<ScriptKind>(ScriptKindNames, Str(e, "kind") ?? "node", "script kind"))
                {
                    Target = Str(e, "target") ?? "", Attachment = Str(e, "attachment") ?? "",
                };
                if (e.TryGetProperty("settings", out var se) && se.ValueKind == JsonValueKind.Array)
                    foreach (var s in se.EnumerateArray())
                    {
                        var v = new ScriptSettingValue { Name = Str(s, "name") ?? "" };
                        if (s.TryGetProperty("toggle", out _)) { v.Kind = ScriptSettingKind.Toggle; v.Number = Bool(s, "toggle", false) ? 1 : 0; }
                        else if (Str(s, "color") is { } c) { v.Kind = ScriptSettingKind.Color; v.Color = Rgba.FromHex(c); }
                        else if (Str(s, "text") is { } t) { v.Kind = ScriptSettingKind.Text; v.Text = t; }
                        else { v.Kind = ScriptSettingKind.Number; v.Number = Float(s, "number", 0); }
                        use.Set(v);
                    }
                data.Scripts.Add(use);
            }
        }

        static void WriteScripts(Utf8JsonWriter w, SkeletonData data)
        {
            if (data.Scripts.Count == 0) return;
            w.WriteStartArray("scripts");
            foreach (var use in data.Scripts)
            {
                w.WriteStartObject();
                w.WriteString("name", use.Name);
                w.WriteString("class", use.Class);
                w.WriteString("kind", ScriptKindNames[(int)use.Kind]);
                if (use.Target.Length > 0) w.WriteString("target", use.Target);
                if (use.Attachment.Length > 0) w.WriteString("attachment", use.Attachment);
                if (use.Settings.Count > 0)
                {
                    w.WriteStartArray("settings");
                    foreach (var v in use.Settings)
                    {
                        w.WriteStartObject();
                        w.WriteString("name", v.Name);
                        switch (v.Kind)
                        {
                            case ScriptSettingKind.Toggle: w.WriteBoolean("toggle", v.Number >= 0.5f); break;
                            case ScriptSettingKind.Color: w.WriteString("color", v.Color.ToHex()); break;
                            case ScriptSettingKind.Text: w.WriteString("text", v.Text ?? ""); break;
                            default: w.WriteNumber("number", v.Number); break;
                        }
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static void ReadScriptKeys(JsonElement ae, SkeletonData data, AnimationData anim)
        {
            if (!ae.TryGetProperty("scripts", out var scripts)) return;
            foreach (var sp in scripts.EnumerateObject())
            {
                if (data.FindScript(sp.Name) < 0) throw new InvalidDataException($"animation '{anim.Name}': no script '{sp.Name}'");
                foreach (var tp in sp.Value.EnumerateObject())
                {
                    int n = tp.Value.GetArrayLength();
                    if (n == 0) continue;
                    int channels = 1;
                    foreach (var ke in tp.Value.EnumerateArray())
                    {
                        if (ke.TryGetProperty("value", out var v0) && v0.ValueKind == JsonValueKind.Array) channels = 4;
                        break;
                    }
                    var tl = new ScriptSettingTimeline(n, data, sp.Name, tp.Name, channels);
                    ReadCurveKeys(tl, tp.Value, (ke, vals) =>
                    {
                        if (!ke.TryGetProperty("value", out var v)) return;
                        if (v.ValueKind == JsonValueKind.Number) vals[0] = v.GetSingle();
                        else if (v.ValueKind == JsonValueKind.Array) { int i = 0; foreach (var x in v.EnumerateArray()) if (i < vals.Length) vals[i++] = x.GetSingle(); }
                    });
                    anim.Timelines.Add(tl);
                }
            }
        }

        static void WriteScriptKeys(Utf8JsonWriter w, List<ScriptSettingTimeline> tls)
        {
            if (tls.Count == 0) return;
            w.WriteStartObject("scripts");
            var byUse = new Dictionary<string, List<ScriptSettingTimeline>>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var t in tls)
            {
                if (!byUse.TryGetValue(t.Script, out var l)) { byUse[t.Script] = l = new List<ScriptSettingTimeline>(); order.Add(t.Script); }
                l.Add(t);
            }
            foreach (var use in order)
            {
                w.WriteStartObject(use);
                foreach (var t in byUse[use])
                {
                    w.WriteStartArray(t.Setting);
                    for (int k = 0; k < t.KeyCount; k++)
                    {
                        w.WriteStartObject();
                        w.WriteNumber("time", t.Times[k]);
                        if (t.Channels == 1) w.WriteNumber("value", t.Values[k]);
                        else
                        {
                            w.WriteStartArray("value");
                            for (int c = 0; c < t.Channels; c++) w.WriteNumberValue(t.Values[k * t.Channels + c]);
                            w.WriteEndArray();
                        }
                        WriteCurve(w, t, k);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }

        /// <summary>
        /// Every curve timeline's script curves and every script setting key looked up (after a file is read: the scripts
        /// may come after the animations), the animations' property lists made again.
        /// </summary>
        internal static void ResolveScriptCurves(SkeletonData data)
        {
            foreach (var a in data.Animations)
            {
                bool keys = false;
                foreach (var t in a.Timelines)
                {
                    if (t is ScriptSettingTimeline st) { st.Resolve(); keys = true; }
                    if (t is CurveTimeline c) c.ResolveScripts(data);
                }
                if (keys) a.Seal();
            }
        }
    }
}
