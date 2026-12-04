using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// Keys a number, toggle or colour setting of one script use (plan M11). The use and setting are named, and found when
    /// the keys are applied: a game file lists its scripts after its animations.
    /// </summary>
    public sealed class ScriptSettingTimeline : CurveTimeline
    {
        public readonly SkeletonData Data;
        public readonly string Script, Setting;
        int _use = -2;
        Script? _script;
        int _setting = -1;

        public ScriptSettingTimeline(int keyCount, SkeletonData data, string script, string setting, int channels) : base(keyCount, channels)
        {
            Data = data; Script = script; Setting = setting;
        }

        int Use => _use == -2 ? _use = Data.FindScript(Script) : _use;

        /// <summary>The use looked up again (a game file lists its scripts after its animations).</summary>
        internal void Resolve() { _use = -2; _script = null; _setting = -1; ForgetIds(); }

        public override IEnumerable<long> PropertyIds
        {
            get { int u = Use; yield return Id(PropertyKind.ScriptSetting, u < 0 ? -1 : u * 256 + Data.Scripts[u].KeyedIndex(Setting)); }
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int u = Use;
            if (u < 0 || u >= skeleton.ScriptInstances.Length || skeleton.ScriptInstances[u] is not { } script) return;
            if (!ReferenceEquals(script, _script)) { _script = script; _setting = script.SettingIndex(Setting); }
            if (_setting < 0) return;
            var cur = script.Channels(_setting);
            if (cur.Length != Channels) return;
            var setup = script.SetupChannels(_setting);
            for (int c = 0; c < Channels; c++)
            {
                float v = ValueAt(time, c);
                if (mode == MixMode.Add) cur[c] += (v - setup[c]) * alpha;
                else cur[c] += (v - cur[c]) * alpha;
            }
            // a number setting stays inside its range
            if (Channels == 1) script.SetNumber(_setting, cur[0]);
        }

        /// <summary>The setting of a property id back to its saved value (no key holds it any more).</summary>
        internal static void Reset(SkeletonInstance s, int target)
        {
            if (target < 0) return;
            int u = target / 256, k = target % 256;
            if (u >= s.Data.Scripts.Count || u >= s.ScriptInstances.Length || s.ScriptInstances[u] is not { } script) return;
            var keyed = s.Data.Scripts[u].Keyed;
            if (k < keyed.Count) script.ResetSetting(script.SettingIndex(keyed[k]));
        }
    }
}
