using System.Collections.Generic;
using System.IO;

namespace Anim2D
{
    // State machines in a game data file: in the optional tail of the skeleton section (older files have none).
    public static partial class RigBinary
    {
        static void WriteStateMachines(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.StateMachines.Count);
            foreach (var m in d.StateMachines)
            {
                o.Str(m.Name, st);
                o.U32((uint)m.Values.Count);
                foreach (var v in m.Values) { o.Str(v.Name, st); o.U8((byte)v.Kind); o.F32(v.Number); o.U8(v.Boolean ? (byte)1 : (byte)0); }
                o.U32((uint)m.Layers.Count);
                foreach (var layer in m.Layers)
                {
                    o.Str(layer.Name, st);
                    o.U32((uint)layer.States.Count);
                    foreach (var s in layer.States)
                    {
                        o.Str(s.Name, st); o.U8((byte)s.Kind);
                        o.I32(s.Animation != null ? d.Animations.IndexOf(s.Animation) : -1);
                        o.F32(s.Speed); o.U8((byte)((s.Loop ? 1 : 0) | (s.SyncCycles ? 2 : 0))); o.Str(s.XValue, st); o.Str(s.YValue, st);   // the byte's bit 1: SyncCycles (older files: 0)
                        o.U32((uint)s.Points.Count);
                        foreach (var p in s.Points) { o.U32((uint)d.Animations.IndexOf(p.Animation)); o.F32(p.X); o.F32(p.Y); o.Str(p.Weight, st); }
                        Actions(o, s.OnEnter, st); Actions(o, s.OnExit, st);
                        o.U32((uint)s.Transitions.Count);
                        foreach (var t in s.Transitions)
                        {
                            o.U32((uint)t.To); o.F32(t.Duration); o.U8((byte)t.Easing); o.F32(t.ExitTime);
                            o.U8((byte)((t.ExitTimeIsFraction ? 1 : 0) | (t.PauseSource ? 2 : 0) | (t.Interruptible ? 4 : 0) | (t.Enabled ? 8 : 0)));
                            o.F32(t.Weight);
                            o.U32((uint)t.Conditions.Count);
                            foreach (var c in t.Conditions) { o.Str(c.Value, st); o.U8((byte)c.Op); o.F32(c.Number); }
                            Actions(o, t.Actions, st);
                        }
                    }
                }
                o.U32((uint)m.Joysticks.Count);
                foreach (var j in m.Joysticks)
                {
                    o.Str(j.XValue, st); o.Str(j.YValue, st);
                    o.I32(j.XAnimation != null ? d.Animations.IndexOf(j.XAnimation) : -1);
                    o.I32(j.YAnimation != null ? d.Animations.IndexOf(j.YAnimation) : -1);
                    o.F32(j.Min); o.F32(j.Max);
                }
                o.U32((uint)m.Listeners.Count);
                foreach (var l in m.Listeners) { o.Str(l.Target, st); o.U8((byte)l.Kind); o.U8(l.Blocks ? (byte)1 : (byte)0); Actions(o, l.Actions, st); }
            }
        }

        static void Actions(Out o, List<ActionData> actions, StringTable st)
        {
            o.U32((uint)actions.Count);
            foreach (var a in actions) { o.U8((byte)a.Kind); o.Str(a.Name, st); o.F32(a.Number); o.U8(a.Boolean ? (byte)1 : (byte)0); }
        }

        // After the data model extras (older files end before it): each listener's button and phase, in listener order.
        static void WriteListenerExtras(Out o, SkeletonData d)
        {
            o.U32((uint)d.StateMachines.Count);
            foreach (var m in d.StateMachines)
            {
                o.U32((uint)m.Listeners.Count);
                foreach (var l in m.Listeners) { o.U8((byte)l.Button); o.U8(l.Capture ? (byte)1 : (byte)0); }
            }
        }

        /// <summary>Key and gamepad listeners' codes (plan M10), in a block of their own after the fonts.</summary>
        static void WriteListenerKeys(Out o, SkeletonData d)
        {
            o.U32((uint)d.StateMachines.Count);
            foreach (var m in d.StateMachines) { o.U32((uint)m.Listeners.Count); foreach (var l in m.Listeners) o.I32(l.Key); }
        }

        static void ReadListenerKeys(ref In r, SkeletonData d)
        {
            if (r.Count() != d.StateMachines.Count) throw new InvalidDataException("damaged listener keys");
            foreach (var m in d.StateMachines)
            {
                if (r.Count() != m.Listeners.Count) throw new InvalidDataException("damaged listener keys");
                foreach (var l in m.Listeners) l.Key = r.I32();
            }
        }

        static void ReadListenerExtras(ref In r, SkeletonData d)
        {
            if (r.Count() != d.StateMachines.Count) throw new InvalidDataException("damaged listener extras");
            foreach (var m in d.StateMachines)
            {
                if (r.Count() != m.Listeners.Count) throw new InvalidDataException("damaged listener extras");
                foreach (var l in m.Listeners)
                {
                    byte b = r.U8();
                    if (b > (byte)PointerButton.Middle) throw new InvalidDataException("damaged listener");
                    l.Button = (PointerButton)b; l.Capture = r.U8() != 0;
                }
            }
        }

        static void ReadStateMachines(ref In r, SkeletonData d)
        {
            AnimationData? Anim(int i) => i < 0 ? null : i < d.Animations.Count ? d.Animations[i] : throw new InvalidDataException("damaged state machine animation");
            uint nm = r.Count();
            for (int mi = 0; mi < nm; mi++)
            {
                var m = new StateMachineData(r.Str() ?? "state machine");
                uint nv = r.Count();
                for (int i = 0; i < nv; i++)
                {
                    string name = r.Str() ?? ""; byte k = r.U8();
                    if (k > (byte)ValueKind.Trigger) throw new InvalidDataException("damaged value");
                    m.Values.Add(new ValueDef(name, (ValueKind)k) { Number = r.F32(), Boolean = r.U8() != 0 });
                }
                uint nl = r.Count();
                for (int li = 0; li < nl; li++)
                {
                    var layer = new LayerData(r.Str() ?? "layer");
                    uint ns = r.Count();
                    for (int si = 0; si < ns; si++)
                    {
                        string name = r.Str() ?? ""; byte kind = r.U8();
                        if (kind > (byte)StateKind.BlendDirect) throw new InvalidDataException("damaged state");
                        var s = new StateData(name, (StateKind)kind) { Animation = Anim(r.I32()), Speed = r.F32() };
                        byte flags = r.U8();
                        s.Loop = (flags & 1) != 0; s.SyncCycles = (flags & 2) != 0; s.XValue = r.Str(); s.YValue = r.Str();
                        uint np = r.Count();
                        for (int pi = 0; pi < np; pi++)
                            s.Points.Add(new BlendPoint { Animation = Anim(r.Index(d.Animations.Count))!, X = r.F32(), Y = r.F32(), Weight = r.Str() });
                        ReadActions(ref r, s.OnEnter); ReadActions(ref r, s.OnExit);
                        uint nt = r.Count();
                        for (int ti = 0; ti < nt; ti++)
                        {
                            var t = new TransitionData { To = (int)r.U32(), Duration = r.F32() };
                            byte ease = r.U8();
                            if (ease > (byte)MixEase.EaseOut) throw new InvalidDataException("damaged transition");
                            t.Easing = (MixEase)ease; t.ExitTime = r.F32();
                            byte f = r.U8();
                            t.ExitTimeIsFraction = (f & 1) != 0; t.PauseSource = (f & 2) != 0; t.Interruptible = (f & 4) != 0; t.Enabled = (f & 8) != 0;
                            t.Weight = r.F32();
                            uint nc = r.Count();
                            for (int ci = 0; ci < nc; ci++)
                            {
                                string v = r.Str() ?? ""; byte op = r.U8();
                                if (op > (byte)ConditionOp.Script) throw new InvalidDataException("damaged condition");
                                t.Conditions.Add(new ConditionData { Value = v, Op = (ConditionOp)op, Number = r.F32() });
                            }
                            ReadActions(ref r, t.Actions);
                            s.Transitions.Add(t);
                        }
                        layer.States.Add(s);
                    }
                    foreach (var s in layer.States)
                        foreach (var t in s.Transitions)
                            if (t.To < 0 || t.To >= layer.States.Count) throw new InvalidDataException("damaged transition target");
                    m.Layers.Add(layer);
                }
                uint nj = r.Count();
                for (int ji = 0; ji < nj; ji++)
                    m.Joysticks.Add(new JoystickData { XValue = r.Str() ?? "", YValue = r.Str() ?? "", XAnimation = Anim(r.I32()), YAnimation = Anim(r.I32()), Min = r.F32(), Max = r.F32() });
                uint nls = r.Count();
                for (int li = 0; li < nls; li++)
                {
                    var l = new ListenerData { Target = r.Str() ?? "" };
                    byte k = r.U8();
                    if (k > (byte)ListenerKind.ButtonUp) throw new InvalidDataException("damaged listener");
                    l.Kind = (ListenerKind)k; l.Blocks = r.U8() != 0;
                    ReadActions(ref r, l.Actions);
                    m.Listeners.Add(l);
                }
                d.StateMachines.Add(m);
            }
        }

        static void ReadActions(ref In r, List<ActionData> into)
        {
            uint n = r.Count();
            for (int i = 0; i < n; i++)
            {
                byte k = r.U8();
                if (k > (byte)ActionKind.Script) throw new InvalidDataException("damaged action");
                into.Add(new ActionData { Kind = (ActionKind)k, Name = r.Str() ?? "", Number = r.F32(), Boolean = r.U8() != 0 });
            }
        }
    }
}
