using System;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // Data models in a project file: "dataModels": [{ name, values: [...], bindings: [...] }].
    public static partial class RigJson
    {
        static readonly string[] DataKinds = { "number", "boolean", "text", "color", "trigger", "choice", "image", "list" };
        static readonly string[] Targets = { "boneX", "boneY", "boneRotation", "boneScaleX", "boneScaleY", "slotColor", "slotAlpha", "constraint", "machineNumber", "machineBoolean", "machineTrigger", "slotAttachment", "nested", "listRepeat", "listSize", "slotText", "scriptSetting" };
        static readonly string[] Directions = { "toTarget", "toSource", "once" };
        static readonly string[] ConverterKinds = { "round", "mapRange", "smooth", "add", "multiply", "toggle", "clamp", "toText", "toNumber", "pad", "trim", "template", "listLength", "script" };

        static DataModelData ReadDataModel(JsonElement de)
        {
            var m = new DataModelData(Str(de, "name") ?? "data");
            if (de.TryGetProperty("values", out var vals))
                foreach (var ve in vals.EnumerateArray())
                    m.Values.Add(new DataValueDef(Str(ve, "name") ?? "value", Pick<DataKind>(DataKinds, Str(ve, "kind") ?? "number", "data kind"))
                    {
                        Number = Float(ve, "number", 0), Boolean = Bool(ve, "boolean", false), Text = Str(ve, "text") ?? "",
                        Color = Str(ve, "color") is string c ? Rgba.FromHex(c) : Rgba.White,
                        Options = ve.TryGetProperty("options", out var os) ? ReadOptions(os) : Array.Empty<string>(),
                        ItemModel = Str(ve, "itemModel") ?? "",
                    });
            if (de.TryGetProperty("bindings", out var bs))
                foreach (var be in bs.EnumerateArray())
                {
                    var b = new BindingData
                    {
                        Value = Str(be, "value") ?? "", Target = Pick<BindingTarget>(Targets, Str(be, "target"), "binding target"), Name = Str(be, "name") ?? "",
                        Machine = Str(be, "machine") ?? "", Inner = Str(be, "inner") ?? "", Direction = Pick<BindingDirection>(Directions, Str(be, "direction") ?? "toTarget", "binding direction"),
                    };
                    if (m.Find(b.Value) < 0) throw new InvalidDataException($"data model '{m.Name}': a binding names no value '{b.Value}'");
                    if (Str(be, "setting") is string st)
                    {
                        if (!ConstraintValues.TryParse(st, out var cv)) throw new InvalidDataException($"data model '{m.Name}': unknown setting '{st}'");
                        b.Setting = cv;
                    }
                    if (be.TryGetProperty("converters", out var cs))
                        foreach (var ce in cs.EnumerateArray())
                            b.Converters.Add(new ConverterData
                            {
                                Kind = Pick<ConverterKind>(ConverterKinds, Str(ce, "kind"), "converter"),
                                A = Float(ce, "a", 0), B = Float(ce, "b", 0), C = Float(ce, "c", 0), D = Float(ce, "d", 0),
                                Text = Str(ce, "text"),
                            });
                    m.Bindings.Add(b);
                }
            return m;
        }

        static string[] ReadOptions(JsonElement os)
        {
            var list = new string[os.GetArrayLength()];
            int i = 0;
            foreach (var o in os.EnumerateArray()) list[i++] = o.GetString() ?? "";
            return list;
        }

        static void WriteDataModels(Utf8JsonWriter w, SkeletonData data)
        {
            w.WriteStartArray("dataModels");
            foreach (var m in data.DataModels)
            {
                w.WriteStartObject();
                w.WriteString("name", m.Name);
                w.WriteStartArray("values");
                foreach (var v in m.Values)
                {
                    w.WriteStartObject(); w.WriteString("name", v.Name); w.WriteString("kind", DataKinds[(int)v.Kind]);
                    Num(w, "number", v.Number, 0);
                    if (v.Boolean) w.WriteBoolean("boolean", true);
                    if (v.Text.Length > 0) w.WriteString("text", v.Text);
                    if (!v.Color.Equals(Rgba.White)) w.WriteString("color", v.Color.ToHex());
                    if (v.Options.Length > 0) { w.WriteStartArray("options"); foreach (var o in v.Options) w.WriteStringValue(o); w.WriteEndArray(); }
                    if (v.ItemModel.Length > 0) w.WriteString("itemModel", v.ItemModel);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteStartArray("bindings");
                foreach (var b in m.Bindings)
                {
                    w.WriteStartObject();
                    w.WriteString("value", b.Value); w.WriteString("target", Targets[(int)b.Target]);
                    if (b.Name.Length > 0) w.WriteString("name", b.Name);
                    if (b.Target == BindingTarget.ConstraintValue) w.WriteString("setting", ConstraintValues.Name(b.Setting));
                    if (b.Machine.Length > 0) w.WriteString("machine", b.Machine);
                    if (b.Inner.Length > 0) w.WriteString("inner", b.Inner);
                    if (b.Direction != BindingDirection.ToTarget) w.WriteString("direction", Directions[(int)b.Direction]);
                    if (b.Converters.Count > 0)
                    {
                        w.WriteStartArray("converters");
                        foreach (var c in b.Converters)
                        {
                            w.WriteStartObject(); w.WriteString("kind", ConverterKinds[(int)c.Kind]);
                            Num(w, "a", c.A, 0); Num(w, "b", c.B, 0); Num(w, "c", c.C, 0); Num(w, "d", c.D, 0);
                            if (!string.IsNullOrEmpty(c.Text)) w.WriteString("text", c.Text);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
    }
}
