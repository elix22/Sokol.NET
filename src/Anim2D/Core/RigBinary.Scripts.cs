using System;
using System.IO;

namespace Anim2D
{
    // Scripts in a game data file (plan M11): a block at the end of the optional tail. Their keys are timelines like any
    // other (TL.ScriptSetting, naming the use and the setting).
    public static partial class RigBinary
    {
        static void WriteScripts(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.Scripts.Count);
            foreach (var use in d.Scripts)
            {
                o.Str(use.Name, st); o.Str(use.Class, st); o.U8((byte)use.Kind); o.Str(use.Target, st); o.Str(use.Attachment, st);
                o.U32((uint)use.Settings.Count);
                foreach (var v in use.Settings) { o.Str(v.Name, st); o.U8((byte)v.Kind); o.F32(v.Number); o.Color(v.Color); o.Str(v.Text, st); }
            }
        }

        static void ReadScripts(ref In r, SkeletonData d)
        {
            uint n = r.Count();
            for (uint i = 0; i < n; i++)
            {
                string name = r.Str() ?? "", cls = r.Str() ?? "";
                byte kind = r.U8();
                if (kind > (byte)ScriptKind.Curve) throw new InvalidDataException("unknown script kind");
                var use = new ScriptData(name, cls, (ScriptKind)kind) { Target = r.Str() ?? "", Attachment = r.Str() ?? "" };
                uint m = r.Count();
                for (uint k = 0; k < m; k++)
                {
                    var v = new ScriptSettingValue { Name = r.Str() ?? "" };
                    byte sk = r.U8();
                    if (sk > (byte)ScriptSettingKind.Text) throw new InvalidDataException("unknown script setting kind");
                    v.Kind = (ScriptSettingKind)sk; v.Number = r.F32(); v.Color = r.Color(); v.Text = r.Str();
                    use.Set(v);
                }
                d.Scripts.Add(use);
            }
        }
    }
}
