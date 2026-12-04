using System;
using System.Collections.Generic;

namespace Anim2D
{
    // ── Data ─────────────────────────────────────────────────────────────────────────────────────────

    public enum DataKind : byte { Number, Boolean, Text, Color, Trigger }

    public sealed class DataValueDef
    {
        public readonly string Name;
        public DataKind Kind;
        public float Number;
        public bool Boolean;
        public string Text = "";
        public Rgba Color = Rgba.White;
        public DataValueDef(string name, DataKind kind) { Name = name; Kind = kind; }
    }

    /// <summary>A named set of typed values a game sets and reads (a health bar's health, a menu's choice).</summary>
    public sealed class DataModelData
    {
        public readonly string Name;
        public readonly List<DataValueDef> Values = new();
        public readonly List<BindingData> Bindings = new();
        public DataModelData(string name) { Name = name; }
        public int Find(string value) => Values.FindIndex(v => v.Name == value);
    }

    public enum BindingTarget : byte { BoneX, BoneY, BoneRotation, BoneScaleX, BoneScaleY, SlotColor, SlotAlpha, ConstraintValue, MachineNumber, MachineBoolean, MachineTrigger }

    public enum BindingDirection : byte
    {
        /// <summary>The value sets the property every frame.</summary>
        ToTarget,
        /// <summary>The property sets the value every frame (the file reports to the game).</summary>
        ToSource,
        /// <summary>The value sets the property once, when the character is made.</summary>
        Once,
    }

    public enum ConverterKind : byte { Round, MapRange, Smooth, Add, Multiply, Toggle, Clamp }

    /// <summary>One step of a converter chain. Round: A = decimals. MapRange: A..B to C..D. Smooth: A = rate per second. Add / Multiply: A. Clamp: A..B.</summary>
    public struct ConverterData
    {
        public ConverterKind Kind;
        public float A, B, C, D;
    }

    public sealed class BindingData
    {
        public string Value = "";
        public BindingTarget Target;
        /// <summary>The bone, slot, constraint or state machine value the binding reaches.</summary>
        public string Name = "";
        /// <summary>For a constraint: which of its settings.</summary>
        public ConstraintValue Setting;
        /// <summary>For a state machine value: the machine.</summary>
        public string Machine = "";
        public BindingDirection Direction;
        public readonly List<ConverterData> Converters = new();
    }

    // ── Instance ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The values of one data model for one character, and its bindings resolved to direct reads and writes when made
    /// (nothing is looked up by name in a frame). Call <see cref="Apply"/> after the animation, before world transforms
    /// (or let the state machine call it). A changed value reaches its property at once; smoothing happens only where a
    /// Smooth converter says so.
    /// </summary>
    public sealed class DataInstance
    {
        public readonly DataModelData Model;
        readonly float[] _numbers;
        readonly bool[] _booleans, _triggered;
        readonly string[] _texts;
        readonly Rgba[] _colors;
        readonly List<Action<string>>?[] _observers;
        readonly Bound[] _bound;
        readonly float[] _smooth;

        sealed class Bound
        {
            public BindingData Data = null!;
            public int Value;
            public Bone? Bone;
            public SkeletonSlot? Slot;
            public Constraint? Constraint;
            public StateMachineInstance? Machine;
            public bool Done;
        }

        public DataInstance(SkeletonInstance skeleton, DataModelData model, IReadOnlyList<StateMachineInstance>? machines = null)
        {
            Model = model;
            int n = model.Values.Count;
            _numbers = new float[n]; _booleans = new bool[n]; _triggered = new bool[n]; _texts = new string[n]; _colors = new Rgba[n];
            _observers = new List<Action<string>>?[n];
            for (int i = 0; i < n; i++)
            {
                var v = model.Values[i];
                _numbers[i] = v.Number; _booleans[i] = v.Boolean; _texts[i] = v.Text; _colors[i] = v.Color;
            }
            _bound = new Bound[model.Bindings.Count];
            _smooth = new float[model.Bindings.Count];
            for (int i = 0; i < _bound.Length; i++)
            {
                var b = model.Bindings[i];
                var r = new Bound { Data = b, Value = model.Find(b.Value) };
                if (r.Value < 0) throw new ArgumentException($"data model '{model.Name}': a binding names no value '{b.Value}'");
                switch (b.Target)
                {
                    case BindingTarget.BoneX or BindingTarget.BoneY or BindingTarget.BoneRotation or BindingTarget.BoneScaleX or BindingTarget.BoneScaleY:
                        r.Bone = skeleton.FindBone(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no bone '{b.Name}'"); break;
                    case BindingTarget.SlotColor or BindingTarget.SlotAlpha:
                        r.Slot = skeleton.FindSlot(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no slot '{b.Name}'"); break;
                    case BindingTarget.ConstraintValue:
                        r.Constraint = skeleton.FindConstraint(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no constraint '{b.Name}'");
                        if (!ConstraintValues.TrySetup(r.Constraint.DataBase, b.Setting, out _)) throw new ArgumentException($"constraint '{b.Name}' has no {b.Setting}");
                        break;
                    default:
                        if (machines != null) foreach (var m in machines) if (m.Data.Name == b.Machine) r.Machine = m;
                        if (r.Machine == null) throw new ArgumentException($"data model '{model.Name}': no state machine '{b.Machine}'");
                        break;
                }
                _bound[i] = r;
                _smooth[i] = float.NaN;
            }
        }

        int Index(string name)
        {
            int i = Model.Find(name);
            if (i < 0) throw new ArgumentException($"data model '{Model.Name}' has no value '{name}'");
            return i;
        }

        public float GetNumber(string name) => _numbers[Index(name)];
        public bool GetBoolean(string name) => _booleans[Index(name)];
        public string GetText(string name) => _texts[Index(name)];
        public Rgba GetColor(string name) => _colors[Index(name)];
        public void SetNumber(string name, float x) { int i = Index(name); if (_numbers[i] != x) { _numbers[i] = x; Changed(i); } }
        public void SetBoolean(string name, bool b) { int i = Index(name); if (_booleans[i] != b) { _booleans[i] = b; Changed(i); } }
        public void SetText(string name, string t) { int i = Index(name); if (_texts[i] != t) { _texts[i] = t; Changed(i); } }
        public void SetColor(string name, Rgba c) { int i = Index(name); if (!_colors[i].Equals(c)) { _colors[i] = c; Changed(i); } }
        public void Fire(string name) { int i = Index(name); _triggered[i] = true; Changed(i); }

        /// <summary>Calls <paramref name="onChange"/> with the value's name whenever it changes (set by the game or by a binding from the file).</summary>
        public void Observe(string name, Action<string> onChange) => (_observers[Index(name)] ??= new()).Add(onChange);

        void Changed(int i)
        {
            if (_observers[i] is { } list) foreach (var o in list) o(Model.Values[i].Name);
        }

        /// <summary>Moves values to properties and properties to values as the bindings say. <paramref name="delta"/> is for smoothing.</summary>
        public void Apply(float delta)
        {
            for (int i = 0; i < _bound.Length; i++)
            {
                var r = _bound[i];
                var b = r.Data;
                if (b.Direction == BindingDirection.ToSource) { ReadBack(r); continue; }
                if (b.Direction == BindingDirection.Once && r.Done) continue;
                r.Done = true;
                float x = b.Target == BindingTarget.MachineBoolean || Model.Values[r.Value].Kind == DataKind.Boolean
                    ? (_booleans[r.Value] ? 1 : 0) : _numbers[r.Value];
                x = Convert(b.Converters, x, i, delta);
                switch (b.Target)
                {
                    case BindingTarget.BoneX: r.Bone!.Pose.X = x; break;
                    case BindingTarget.BoneY: r.Bone!.Pose.Y = x; break;
                    case BindingTarget.BoneRotation: r.Bone!.Pose.Rotation = x; break;
                    case BindingTarget.BoneScaleX: r.Bone!.Pose.ScaleX = x; break;
                    case BindingTarget.BoneScaleY: r.Bone!.Pose.ScaleY = x; break;
                    case BindingTarget.SlotColor:
                    {
                        var c = _colors[r.Value];
                        r.Slot!.Color = new Rgba(c.R, c.G, c.B, r.Slot.Color.A);
                        break;
                    }
                    case BindingTarget.SlotAlpha: r.Slot!.Color.A = Math.Clamp(x, 0, 1); break;
                    case BindingTarget.ConstraintValue: ConstraintValues.Ref(r.Constraint!, b.Setting) = x; break;
                    case BindingTarget.MachineNumber: r.Machine!.SetNumber(b.Name, x); break;
                    case BindingTarget.MachineBoolean: r.Machine!.SetBoolean(b.Name, x != 0); break;
                    case BindingTarget.MachineTrigger:
                        if (_triggered[r.Value]) r.Machine!.Fire(b.Name);
                        break;
                }
            }
            Array.Clear(_triggered);
        }

        void ReadBack(Bound r)
        {
            var b = r.Data;
            float x = b.Target switch
            {
                BindingTarget.BoneX => r.Bone!.Pose.X, BindingTarget.BoneY => r.Bone!.Pose.Y, BindingTarget.BoneRotation => r.Bone!.Pose.Rotation,
                BindingTarget.BoneScaleX => r.Bone!.Pose.ScaleX, BindingTarget.BoneScaleY => r.Bone!.Pose.ScaleY,
                BindingTarget.SlotAlpha => r.Slot!.Color.A,
                BindingTarget.ConstraintValue => ConstraintValues.Ref(r.Constraint!, b.Setting),
                BindingTarget.MachineNumber => r.Machine!.GetNumber(b.Name),
                BindingTarget.MachineBoolean => r.Machine!.GetBoolean(b.Name) ? 1 : 0,
                _ => float.NaN,
            };
            if (float.IsNaN(x)) return;
            x = Convert(b.Converters, x, -1, 0);
            if (Model.Values[r.Value].Kind == DataKind.Boolean)
            {
                bool on = x != 0;
                if (_booleans[r.Value] != on) { _booleans[r.Value] = on; Changed(r.Value); }
            }
            else if (_numbers[r.Value] != x) { _numbers[r.Value] = x; Changed(r.Value); }
        }

        float Convert(List<ConverterData> chain, float x, int binding, float delta)
        {
            foreach (var c in chain)
                switch (c.Kind)
                {
                    case ConverterKind.Round: { float p = MathF.Pow(10, MathF.Round(c.A)); x = MathF.Round(x * p) / p; break; }
                    case ConverterKind.MapRange:
                    {
                        float f = MathF.Abs(c.B - c.A) < 1e-9f ? 0 : (x - c.A) / (c.B - c.A);
                        x = c.C + (c.D - c.C) * f;
                        break;
                    }
                    case ConverterKind.Add: x += c.A; break;
                    case ConverterKind.Multiply: x *= c.A; break;
                    case ConverterKind.Toggle: x = x != 0 ? 0 : 1; break;
                    case ConverterKind.Clamp: x = Math.Clamp(x, MathF.Min(c.A, c.B), MathF.Max(c.A, c.B)); break;
                    case ConverterKind.Smooth when binding >= 0:
                    {
                        // Eases toward the value at the given rate (per second): an author's choice, never automatic.
                        ref float s = ref _smooth[binding];
                        if (float.IsNaN(s)) s = x;
                        else s += (x - s) * MathF.Min(1f, delta * MathF.Max(c.A, 0));
                        x = s;
                        break;
                    }
                }
            return x;
        }
    }
}
