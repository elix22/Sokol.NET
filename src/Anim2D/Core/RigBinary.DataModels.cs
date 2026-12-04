using System.IO;

namespace Anim2D
{
    // Data models in a game data file: after the state machines in the optional tail.
    public static partial class RigBinary
    {
        static void WriteDataModels(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.DataModels.Count);
            foreach (var m in d.DataModels)
            {
                o.Str(m.Name, st);
                o.U32((uint)m.Values.Count);
                foreach (var v in m.Values) { o.Str(v.Name, st); o.U8((byte)v.Kind); o.F32(v.Number); o.U8(v.Boolean ? (byte)1 : (byte)0); o.Str(v.Text, st); o.Color(v.Color); }
                o.U32((uint)m.Bindings.Count);
                foreach (var b in m.Bindings)
                {
                    o.Str(b.Value, st); o.U8((byte)b.Target); o.Str(b.Name, st); o.U8((byte)b.Setting); o.Str(b.Machine, st); o.U8((byte)b.Direction);
                    o.U32((uint)b.Converters.Count);
                    foreach (var c in b.Converters) { o.U8((byte)c.Kind); o.F32(c.A); o.F32(c.B); o.F32(c.C); o.F32(c.D); }
                }
            }
        }

        static void ReadDataModels(ref In r, SkeletonData d)
        {
            uint nm = r.Count();
            for (int mi = 0; mi < nm; mi++)
            {
                var m = new DataModelData(r.Str() ?? "data");
                uint nv = r.Count();
                for (int i = 0; i < nv; i++)
                {
                    string name = r.Str() ?? ""; byte k = r.U8();
                    if (k > (byte)DataKind.List) throw new InvalidDataException("damaged data value");
                    m.Values.Add(new DataValueDef(name, (DataKind)k) { Number = r.F32(), Boolean = r.U8() != 0, Text = r.Str() ?? "", Color = r.Color() });
                }
                uint nb = r.Count();
                for (int i = 0; i < nb; i++)
                {
                    var b = new BindingData { Value = r.Str() ?? "" };
                    byte t = r.U8();
                    if (t > (byte)BindingTarget.ScriptSetting) throw new InvalidDataException("damaged binding");
                    b.Target = (BindingTarget)t; b.Name = r.Str() ?? "";
                    byte s = r.U8();
                    if (s > (byte)ConstraintValue.Distance) throw new InvalidDataException("damaged binding");
                    b.Setting = (ConstraintValue)s; b.Machine = r.Str() ?? "";
                    byte dir = r.U8();
                    if (dir > (byte)BindingDirection.Once) throw new InvalidDataException("damaged binding");
                    b.Direction = (BindingDirection)dir;
                    uint nc = r.Count();
                    for (int c = 0; c < nc; c++)
                    {
                        byte ck = r.U8();
                        if (ck > (byte)ConverterKind.Script) throw new InvalidDataException("damaged converter");
                        b.Converters.Add(new ConverterData { Kind = (ConverterKind)ck, A = r.F32(), B = r.F32(), C = r.F32(), D = r.F32() });
                    }
                    m.Bindings.Add(b);
                }
                d.DataModels.Add(m);
            }
        }

        // After the data models (older files end before it): choice options, list item models, nested value names and
        // converter texts, in the order of the models, values, bindings and converters above.
        static void WriteDataExtras(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.DataModels.Count);
            foreach (var m in d.DataModels)
            {
                foreach (var v in m.Values)
                {
                    o.Str(v.ItemModel, st);
                    o.U32((uint)v.Options.Length);
                    foreach (var opt in v.Options) o.Str(opt, st);
                }
                foreach (var b in m.Bindings)
                {
                    o.Str(b.Inner, st);
                    foreach (var c in b.Converters) o.Str(c.Text, st);
                }
            }
        }

        static void ReadDataExtras(ref In r, SkeletonData d)
        {
            uint nm = r.Count();
            if (nm != d.DataModels.Count) throw new InvalidDataException("damaged data model extras");
            foreach (var m in d.DataModels)
            {
                foreach (var v in m.Values)
                {
                    v.ItemModel = r.Str() ?? "";
                    uint no = r.Count();
                    var options = new string[no];
                    for (int i = 0; i < no; i++) options[i] = r.Str() ?? "";
                    v.Options = options;
                }
                foreach (var b in m.Bindings)
                {
                    b.Inner = r.Str() ?? "";
                    for (int c = 0; c < b.Converters.Count; c++) { var cd = b.Converters[c]; cd.Text = r.Str(); b.Converters[c] = cd; }
                }
            }
        }
    }
}
