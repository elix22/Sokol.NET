using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    // State machines in a project file: "stateMachines": [{ name, values, layers: [{ name, states: [...] }], joysticks }].
    // States and transitions name their animations and target states; read after the animations.
    public static partial class RigJson
    {
        static readonly string[] StateKinds = { "entry", "exit", "any", "animation", "blend1d", "blend2d", "blendDirect" };
        static readonly string[] Ops = { "==", "!=", "<", "<=", ">", ">=", "true", "false", "triggered", "script" };
        static readonly string[] ActionKinds = { "setNumber", "setBoolean", "fire", "event", "moveBoneToPointer", "script" };
        static readonly string[] ListenerKinds = { "enter", "exit", "move", "down", "up", "click", "dragStart", "drag", "dragEnd", "keyDown", "keyUp", "buttonDown", "buttonUp" };
        static readonly string[] Buttons = { "any", "left", "right", "middle" };
        static readonly string[] Eases = { "linear", "smooth", "easeIn", "easeOut" };

        static T Pick<T>(string[] names, string? s, string what) where T : struct, Enum
        {
            int i = Array.IndexOf(names, s);
            if (i < 0) throw new InvalidDataException($"unknown {what} '{s}'");
            return (T)Enum.ToObject(typeof(T), i);
        }

        static StateMachineData ReadStateMachine(JsonElement me, SkeletonData data)
        {
            var m = new StateMachineData(Str(me, "name") ?? "state machine");
            AnimationData Anim(string? n) => data.FindAnimation(n ?? "") ?? throw new InvalidDataException($"state machine '{m.Name}': no animation '{n}'");
            if (me.TryGetProperty("values", out var vals))
                foreach (var ve in vals.EnumerateArray())
                {
                    var kind = Str(ve, "kind") switch { "boolean" => ValueKind.Boolean, "trigger" => ValueKind.Trigger, _ => ValueKind.Number };
                    m.Values.Add(new ValueDef(Str(ve, "name") ?? "value", kind) { Number = Float(ve, "number", 0), Boolean = Bool(ve, "boolean", false) });
                }
            if (me.TryGetProperty("layers", out var layers))
                foreach (var le in layers.EnumerateArray())
                {
                    var layer = new LayerData(Str(le, "name") ?? "layer");
                    var pending = new List<(TransitionData t, string to)>();
                    foreach (var se in le.GetProperty("states").EnumerateArray())
                    {
                        var s = new StateData(Str(se, "name") ?? "state", Pick<StateKind>(StateKinds, Str(se, "kind") ?? "animation", "state kind"))
                        {
                            Speed = Float(se, "speed", 1), Loop = Bool(se, "loop", true), XValue = Str(se, "x"), YValue = Str(se, "y"),
                            SyncCycles = Bool(se, "syncCycles", false),
                            GraphX = Float(se, "graphX", 0), GraphY = Float(se, "graphY", 0),
                        };
                        if (Str(se, "animation") is string an) s.Animation = Anim(an);
                        if (se.TryGetProperty("points", out var pts))
                            foreach (var pe in pts.EnumerateArray())
                                s.Points.Add(new BlendPoint { Animation = Anim(Str(pe, "animation")), X = Float(pe, "x", 0), Y = Float(pe, "y", 0), Weight = Str(pe, "weight") });
                        ReadActions(se, "onEnter", s.OnEnter);
                        ReadActions(se, "onExit", s.OnExit);
                        if (se.TryGetProperty("transitions", out var trs))
                            foreach (var te in trs.EnumerateArray())
                            {
                                var t = new TransitionData
                                {
                                    Duration = Float(te, "duration", 0), Easing = Pick<MixEase>(Eases, Str(te, "easing") ?? "linear", "easing"),
                                    ExitTime = Float(te, "exitTime", -1), ExitTimeIsFraction = Bool(te, "exitFraction", false),
                                    PauseSource = Bool(te, "pauseSource", false), Interruptible = Bool(te, "interruptible", true),
                                    Enabled = Bool(te, "enabled", true), Weight = Float(te, "weight", 1),
                                };
                                if (te.TryGetProperty("conditions", out var cs))
                                    foreach (var ce in cs.EnumerateArray())
                                        t.Conditions.Add(new ConditionData { Value = Str(ce, "value") ?? "", Op = Pick<ConditionOp>(Ops, Str(ce, "op") ?? "==", "condition"), Number = Float(ce, "number", 0) });
                                ReadActions(te, "actions", t.Actions);
                                pending.Add((t, Str(te, "to") ?? throw new InvalidDataException($"state machine '{m.Name}': a transition goes nowhere")));
                                s.Transitions.Add(t);
                            }
                        layer.States.Add(s);
                    }
                    foreach (var (t, to) in pending)
                    {
                        t.To = layer.Find(to);
                        if (t.To < 0) throw new InvalidDataException($"state machine '{m.Name}', layer '{layer.Name}': no state '{to}'");
                    }
                    if (layer.Entry < 0) throw new InvalidDataException($"state machine '{m.Name}', layer '{layer.Name}' has no entry state");
                    m.Layers.Add(layer);
                }
            if (me.TryGetProperty("joysticks", out var js))
                foreach (var je in js.EnumerateArray())
                    m.Joysticks.Add(new JoystickData
                    {
                        XValue = Str(je, "x") ?? "", YValue = Str(je, "y") ?? "", Min = Float(je, "min", -1), Max = Float(je, "max", 1),
                        XAnimation = Str(je, "xAnimation") is string xa ? Anim(xa) : null, YAnimation = Str(je, "yAnimation") is string ya ? Anim(ya) : null,
                    });
            if (me.TryGetProperty("listeners", out var ls))
                foreach (var le in ls.EnumerateArray())
                {
                    var l = new ListenerData
                    {
                        Target = Str(le, "target") ?? "", Kind = Pick<ListenerKind>(ListenerKinds, Str(le, "on") ?? "click", "listener"), Blocks = Bool(le, "blocks", true),
                        Button = Pick<PointerButton>(Buttons, Str(le, "button") ?? "any", "button"), Capture = Bool(le, "capture", false), Key = Int(le, "key", 0),
                    };
                    if (!l.IsKeyOrButton && data.FindSlot(l.Target) == null) throw new InvalidDataException($"state machine '{m.Name}': a listener names no slot '{l.Target}'");
                    ReadActions(le, "actions", l.Actions);
                    m.Listeners.Add(l);
                }
            return m;
        }

        static void ReadActions(JsonElement e, string key, List<ActionData> into)
        {
            if (!e.TryGetProperty(key, out var arr)) return;
            foreach (var ae in arr.EnumerateArray())
                into.Add(new ActionData
                {
                    Kind = Pick<ActionKind>(ActionKinds, Str(ae, "do") ?? "event", "action"), Name = Str(ae, "name") ?? "",
                    Number = Float(ae, "number", 0), Boolean = Bool(ae, "boolean", false),
                });
        }

        static void WriteStateMachines(Utf8JsonWriter w, SkeletonData data)
        {
            w.WriteStartArray("stateMachines");
            foreach (var m in data.StateMachines)
            {
                w.WriteStartObject();
                w.WriteString("name", m.Name);
                w.WriteStartArray("values");
                foreach (var v in m.Values)
                {
                    w.WriteStartObject(); w.WriteString("name", v.Name);
                    w.WriteString("kind", v.Kind switch { ValueKind.Boolean => "boolean", ValueKind.Trigger => "trigger", _ => "number" });
                    Num(w, "number", v.Number, 0);
                    if (v.Boolean) w.WriteBoolean("boolean", true);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteStartArray("layers");
                foreach (var layer in m.Layers)
                {
                    w.WriteStartObject(); w.WriteString("name", layer.Name);
                    w.WriteStartArray("states");
                    foreach (var s in layer.States)
                    {
                        w.WriteStartObject();
                        w.WriteString("name", s.Name); w.WriteString("kind", StateKinds[(int)s.Kind]);
                        Num(w, "graphX", s.GraphX, 0); Num(w, "graphY", s.GraphY, 0);
                        if (s.Animation != null) w.WriteString("animation", s.Animation.Name);
                        Num(w, "speed", s.Speed, 1);
                        if (!s.Loop) w.WriteBoolean("loop", false);
                        if (s.SyncCycles) w.WriteBoolean("syncCycles", true);
                        if (s.XValue != null) w.WriteString("x", s.XValue);
                        if (s.YValue != null) w.WriteString("y", s.YValue);
                        if (s.Points.Count > 0)
                        {
                            w.WriteStartArray("points");
                            foreach (var p in s.Points)
                            {
                                w.WriteStartObject(); w.WriteString("animation", p.Animation.Name);
                                Num(w, "x", p.X, 0); Num(w, "y", p.Y, 0);
                                if (p.Weight != null) w.WriteString("weight", p.Weight);
                                w.WriteEndObject();
                            }
                            w.WriteEndArray();
                        }
                        WriteActions(w, "onEnter", s.OnEnter);
                        WriteActions(w, "onExit", s.OnExit);
                        if (s.Transitions.Count > 0)
                        {
                            w.WriteStartArray("transitions");
                            foreach (var t in s.Transitions)
                            {
                                w.WriteStartObject();
                                w.WriteString("to", layer.States[t.To].Name);
                                Num(w, "duration", t.Duration, 0);
                                if (t.Easing != MixEase.Linear) w.WriteString("easing", Eases[(int)t.Easing]);
                                Num(w, "exitTime", t.ExitTime, -1);
                                if (t.ExitTimeIsFraction) w.WriteBoolean("exitFraction", true);
                                if (t.PauseSource) w.WriteBoolean("pauseSource", true);
                                if (!t.Interruptible) w.WriteBoolean("interruptible", false);
                                if (!t.Enabled) w.WriteBoolean("enabled", false);
                                Num(w, "weight", t.Weight, 1);
                                if (t.Conditions.Count > 0)
                                {
                                    w.WriteStartArray("conditions");
                                    foreach (var c in t.Conditions)
                                    {
                                        w.WriteStartObject(); w.WriteString("value", c.Value); w.WriteString("op", Ops[(int)c.Op]);
                                        Num(w, "number", c.Number, 0);
                                        w.WriteEndObject();
                                    }
                                    w.WriteEndArray();
                                }
                                WriteActions(w, "actions", t.Actions);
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
                if (m.Listeners.Count > 0)
                {
                    w.WriteStartArray("listeners");
                    foreach (var l in m.Listeners)
                    {
                        w.WriteStartObject(); w.WriteString("target", l.Target); w.WriteString("on", ListenerKinds[(int)l.Kind]);
                        if (!l.Blocks) w.WriteBoolean("blocks", false);
                        if (l.Button != PointerButton.Any) w.WriteString("button", Buttons[(int)l.Button]);
                        if (l.Capture) w.WriteBoolean("capture", true);
                        if (l.Key != 0) w.WriteNumber("key", l.Key);
                        WriteActions(w, "actions", l.Actions);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                if (m.Joysticks.Count > 0)
                {
                    w.WriteStartArray("joysticks");
                    foreach (var j in m.Joysticks)
                    {
                        w.WriteStartObject(); w.WriteString("x", j.XValue); w.WriteString("y", j.YValue);
                        if (j.XAnimation != null) w.WriteString("xAnimation", j.XAnimation.Name);
                        if (j.YAnimation != null) w.WriteString("yAnimation", j.YAnimation.Name);
                        Num(w, "min", j.Min, -1); Num(w, "max", j.Max, 1);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static void WriteActions(Utf8JsonWriter w, string key, List<ActionData> actions)
        {
            if (actions.Count == 0) return;
            w.WriteStartArray(key);
            foreach (var a in actions)
            {
                w.WriteStartObject(); w.WriteString("do", ActionKinds[(int)a.Kind]); w.WriteString("name", a.Name);
                Num(w, "number", a.Number, 0);
                if (a.Boolean) w.WriteBoolean("boolean", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
    }
}
