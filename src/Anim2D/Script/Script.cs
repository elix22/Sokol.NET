using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>What a script does (plan M11): the seven hooks a script class can fill.</summary>
    public enum ScriptKind : byte { Node, Layout, Converter, PathEffect, Condition, Action, Curve }

    public enum ScriptSettingKind : byte { Number, Toggle, Color, Text }

    /// <summary>
    /// A setting a script declares (<see cref="Script.Declare"/>): shown in the editor's Inspector, saved with the script's
    /// use in the file; numbers, toggles and colours can be keyed and bound.
    /// </summary>
    public sealed class ScriptSetting
    {
        public readonly string Name;
        public readonly ScriptSettingKind Kind;
        public float Number, Min = float.NegativeInfinity, Max = float.PositiveInfinity;
        public Rgba Color = Rgba.White;
        public string Text = "";

        ScriptSetting(string name, ScriptSettingKind kind) { Name = name; Kind = kind; }

        public static ScriptSetting NumberOf(string name, float value, float min = float.NegativeInfinity, float max = float.PositiveInfinity) =>
            new(name, ScriptSettingKind.Number) { Number = value, Min = min, Max = max };
        public static ScriptSetting ToggleOf(string name, bool on) => new(name, ScriptSettingKind.Toggle) { Number = on ? 1 : 0, Min = 0, Max = 1 };
        public static ScriptSetting ColorOf(string name, Rgba color) => new(name, ScriptSettingKind.Color) { Color = color };
        public static ScriptSetting TextOf(string name, string text) => new(name, ScriptSettingKind.Text) { Text = text ?? "" };

        /// <summary>How many numbers the setting takes in a script's values (a colour: four).</summary>
        public int Channels => Kind == ScriptSettingKind.Color ? 4 : Kind == ScriptSettingKind.Text ? 0 : 1;
    }

    /// <summary>A setting's value saved in a file (by the setting's name).</summary>
    public struct ScriptSettingValue
    {
        public string Name;
        public ScriptSettingKind Kind;
        public float Number;
        public Rgba Color;
        public string? Text;
    }

    /// <summary>
    /// A script used by a skeleton (saved in both file kinds): the registered class that runs, the name the hooks refer to,
    /// what it is attached to and its settings. Node: <see cref="Target"/> = the slot it draws in (its bone moves it).
    /// Layout: the layout box's bone. Path effect: the slot, and <see cref="Attachment"/> the shape it changes. Converter,
    /// condition, action and curve scripts are named by the converter step, condition, action or key that uses them.
    /// </summary>
    public sealed class ScriptData
    {
        public string Name;
        public string Class;
        public ScriptKind Kind;
        public string Target = "";
        public string Attachment = "";
        public readonly List<ScriptSettingValue> Settings = new();
        /// <summary>The settings keyed by animations, by name (a key's property id holds the index here).</summary>
        public readonly List<string> Keyed = new();

        public ScriptData(string name, string className, ScriptKind kind) { Name = name; Class = className; Kind = kind; }

        public int FindSetting(string name) { for (int i = 0; i < Settings.Count; i++) if (Settings[i].Name == name) return i; return -1; }

        /// <summary>Sets (or adds) a saved setting value.</summary>
        public void Set(ScriptSettingValue v)
        {
            int i = FindSetting(v.Name);
            if (i >= 0) Settings[i] = v; else Settings.Add(v);
        }

        public int KeyedIndex(string setting)
        {
            int i = Keyed.IndexOf(setting);
            if (i < 0) { Keyed.Add(setting); i = Keyed.Count - 1; }
            return i;
        }

        // the shared copy of a curve script (curves belong to the data, as the timelines do)
        CurveScript? _curve;
        int _curveVersion = -1;

        internal CurveScript? SharedCurve()
        {
            if (_curveVersion == Scripts.Version) return _curve;
            _curveVersion = Scripts.Version;
            _curve = Scripts.Create(Class) as CurveScript;
            _curve?.Init(null, this);
            return _curve;
        }
    }

    /// <summary>
    /// A script: a class compiled into the game (no interpreter, no reflection). The file names it; the game registers it
    /// (<see cref="Scripts.Register"/>, or the Framework's generated registry). Derive from one of the hook classes:
    /// <see cref="NodeScript"/>, <see cref="LayoutScript"/>, <see cref="ConverterScript"/>, <see cref="PathEffectScript"/>,
    /// <see cref="ConditionScript"/>, <see cref="ActionScript"/> or <see cref="CurveScript"/>.
    /// </summary>
    public abstract class Script
    {
        public abstract ScriptKind Kind { get; }

        /// <summary>The settings the script has, in order (called once, when the script is made).</summary>
        public virtual void Declare(List<ScriptSetting> settings) { }

        /// <summary>The skeleton it runs in (null for a curve script: curves belong to the data).</summary>
        public SkeletonInstance? Skeleton { get; private set; }
        /// <summary>Its use in the file: name, target, saved settings.</summary>
        public ScriptData Data { get; private set; } = null!;

        ScriptSetting[] _declared = Array.Empty<ScriptSetting>();
        int[] _at = Array.Empty<int>();
        float[] _values = Array.Empty<float>(), _setup = Array.Empty<float>();
        string[] _texts = Array.Empty<string>();

        public IReadOnlyList<ScriptSetting> Settings => _declared;

        internal void Init(SkeletonInstance? skeleton, ScriptData data)
        {
            Skeleton = skeleton; Data = data;
            var list = new List<ScriptSetting>();
            Declare(list);
            _declared = list.ToArray();
            _at = new int[_declared.Length];
            int n = 0;
            for (int i = 0; i < _declared.Length; i++) { _at[i] = n; n += _declared[i].Channels; }
            _values = new float[n]; _setup = new float[n];
            _texts = new string[_declared.Length];
            for (int i = 0; i < _declared.Length; i++)
            {
                var d = _declared[i];
                int saved = data.FindSetting(d.Name);
                var v = saved >= 0 ? data.Settings[saved] : default;
                bool has = saved >= 0 && v.Kind == d.Kind;
                switch (d.Kind)
                {
                    case ScriptSettingKind.Number:
                    case ScriptSettingKind.Toggle: _setup[_at[i]] = Math.Clamp(has ? v.Number : d.Number, d.Min, MathF.Max(d.Min, d.Max)); break;
                    case ScriptSettingKind.Color:
                    {
                        var c = has ? v.Color : d.Color;
                        _setup[_at[i]] = c.R; _setup[_at[i] + 1] = c.G; _setup[_at[i] + 2] = c.B; _setup[_at[i] + 3] = c.A;
                        break;
                    }
                    case ScriptSettingKind.Text: _texts[i] = has ? v.Text ?? "" : d.Text; break;
                }
            }
            _setup.CopyTo(_values, 0);
        }

        /// <summary>The setting's index (<see cref="Settings"/>), or -1.</summary>
        public int SettingIndex(string name) { for (int i = 0; i < _declared.Length; i++) if (_declared[i].Name == name) return i; return -1; }

        public float Number(int setting) => (uint)setting < (uint)_at.Length && _declared[setting].Channels == 1 ? _values[_at[setting]] : 0;
        public float Number(string name) => Number(SettingIndex(name));
        public bool Toggle(int setting) => Number(setting) >= 0.5f;
        public bool Toggle(string name) => Toggle(SettingIndex(name));
        public Rgba Color(int setting)
        {
            if ((uint)setting >= (uint)_at.Length || _declared[setting].Kind != ScriptSettingKind.Color) return Rgba.White;
            int o = _at[setting];
            return new Rgba(_values[o], _values[o + 1], _values[o + 2], _values[o + 3]);
        }
        public Rgba Color(string name) => Color(SettingIndex(name));
        public string Text(int setting) => (uint)setting < (uint)_texts.Length ? _texts[setting] ?? "" : "";
        public string Text(string name) => Text(SettingIndex(name));

        public void SetNumber(int setting, float value)
        {
            if ((uint)setting >= (uint)_at.Length || _declared[setting].Channels != 1) return;
            var d = _declared[setting];
            _values[_at[setting]] = Math.Clamp(value, d.Min, MathF.Max(d.Min, d.Max));
        }
        public void SetColor(int setting, Rgba c)
        {
            if ((uint)setting >= (uint)_at.Length || _declared[setting].Kind != ScriptSettingKind.Color) return;
            int o = _at[setting];
            _values[o] = c.R; _values[o + 1] = c.G; _values[o + 2] = c.B; _values[o + 3] = c.A;
        }
        public void SetText(int setting, string text) { if ((uint)setting < (uint)_texts.Length) _texts[setting] = text ?? ""; }

        /// <summary>The setting's numbers (one, or four for a colour) for keys and bindings; empty for text.</summary>
        internal Span<float> Channels(int setting) =>
            (uint)setting < (uint)_at.Length ? _values.AsSpan(_at[setting], _declared[setting].Channels) : Span<float>.Empty;
        internal ReadOnlySpan<float> SetupChannels(int setting) =>
            (uint)setting < (uint)_at.Length ? _setup.AsSpan(_at[setting], _declared[setting].Channels) : ReadOnlySpan<float>.Empty;
        internal void ResetSetting(int setting) { if ((uint)setting < (uint)_at.Length) SetupChannels(setting).CopyTo(Channels(setting)); }
    }

    /// <summary>
    /// A script on a node: it starts, advances each frame, draws in its slot's place (under the slot's own picture, moved
    /// by the slot's bone) and hears the pointer in the bone's space.
    /// </summary>
    public abstract class NodeScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Node;
        public SkeletonSlot Slot { get; internal set; } = null!;
        public Bone Bone => Slot.Bone;
        internal bool Started;
        internal List<CanvasShape>? CanvasShapes;

        /// <summary>Called once before the first <see cref="Advance"/>.</summary>
        public virtual void Start() { }
        /// <summary>Each frame, after the animations and before the world transforms.</summary>
        public virtual void Advance(float delta) { }
        /// <summary>Each draw: paths, paints, images, meshes, in the bone's space.</summary>
        public virtual void Draw(ScriptCanvas canvas) { }
        /// <summary>A pointer in the bone's space. True: the script took it (what lies behind is not touched).</summary>
        public virtual bool Pointer(float x, float y, StateMachineInstance.PointerPhase phase) => false;
    }

    /// <summary>A layout box laid out by a script: it measures the children it likes and places each one.</summary>
    public abstract class LayoutScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Layout;
        public abstract void Arrange(LayoutPlacer placer);
    }

    /// <summary>A converter step of a data binding: a number in, a number out, both ways.</summary>
    public abstract class ConverterScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Converter;
        /// <summary>From the data model's value to the property.</summary>
        public abstract float Convert(float value);
        /// <summary>From the property back to the data model (two-way and read-back bindings).</summary>
        public virtual float ConvertBack(float value) => value;
    }

    /// <summary>Changes a shape's outline before it is drawn, a contour at a time.</summary>
    public abstract class PathEffectScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.PathEffect;
        /// <summary>True when the effect changes with time or settings: the shape is built again every frame.</summary>
        public virtual bool Animated => false;
        /// <summary>One contour (knots of six numbers: in handle, point, out handle) written anew into <paramref name="output"/>.</summary>
        public abstract void Apply(ReadOnlySpan<float> knots, bool closed, PathWriter output);
    }

    /// <summary>Decides whether a transition may fire.</summary>
    public abstract class ConditionScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Condition;
        public abstract bool Test(StateMachineInstance machine);
    }

    /// <summary>Runs when a listener, a state's entry or exit, or a transition fires.</summary>
    public abstract class ActionScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Action;
        public abstract void Run(StateMachineInstance machine);
    }

    /// <summary>A custom easing between two keys: progress 0..1 in, eased progress out (it may pass beyond 0..1).</summary>
    public abstract class CurveScript : Script
    {
        public sealed override ScriptKind Kind => ScriptKind.Curve;
        public abstract float Ease(float u);
    }

    /// <summary>Writes a path effect's contour: knots (in handle, point, out handle) and whether it closes.</summary>
    public sealed class PathWriter
    {
        internal readonly List<float> Knots = new();
        internal bool Closed;
        internal void Begin(bool closed) { Knots.Clear(); Closed = closed; }

        /// <summary>A knot with its handles (absolute, in the shape's space).</summary>
        public void Knot(float inX, float inY, float x, float y, float outX, float outY)
        {
            Knots.Add(inX); Knots.Add(inY); Knots.Add(x); Knots.Add(y); Knots.Add(outX); Knots.Add(outY);
        }
        /// <summary>A corner (no handles).</summary>
        public void Point(float x, float y) => Knot(x, y, x, y, x, y);
        public void Close(bool closed) => Closed = closed;
        public int Count => Knots.Count / 6;
    }

    /// <summary>
    /// What a layout script works with: the space inside the box (after its padding), its children (measured on asking),
    /// and where it puts them. While <see cref="Measuring"/>, places only count towards the content size.
    /// </summary>
    public sealed class LayoutPlacer
    {
        internal LayoutState? State;
        internal int Box;
        internal int[] Children = Array.Empty<int>();
        internal float[] Placed = new float[16];

        /// <summary>True while the box's own size is being worked out (a hugging box): <see cref="Width"/> may be infinite.</summary>
        public bool Measuring { get; internal set; }
        public float Width { get; internal set; }
        public float Height { get; internal set; }
        public int Count => Children.Length;
        /// <summary>The content's size: set by the script, or the extent of what it placed.</summary>
        public float ContentWidth, ContentHeight;

        /// <summary>A child's own size in a space this big (a filling child fills it).</summary>
        public (float Width, float Height) Measure(int child, float width, float height) =>
            (uint)child < (uint)Children.Length ? State!.MeasureChild(Children[child], width, height) : (0, 0);

        /// <summary>Puts a child at (x, y) inside the box's padding (y down), this big.</summary>
        public void Place(int child, float x, float y, float width, float height)
        {
            if ((uint)child >= (uint)Children.Length) return;
            int o = child * 4;
            Placed[o] = x; Placed[o + 1] = y; Placed[o + 2] = width; Placed[o + 3] = height;
            ContentWidth = MathF.Max(ContentWidth, x + width); ContentHeight = MathF.Max(ContentHeight, y + height);
        }

        internal void Begin(LayoutState state, int box, int[] children, float w, float h, bool measuring)
        {
            State = state; Box = box; Children = children; Width = w; Height = h; Measuring = measuring;
            ContentWidth = 0; ContentHeight = 0;
            if (Placed.Length < children.Length * 4) Placed = new float[children.Length * 8];
            for (int i = 0; i < children.Length * 4; i += 4) { Placed[i] = 0; Placed[i + 1] = 0; Placed[i + 2] = float.NaN; Placed[i + 3] = float.NaN; }
        }
    }
}
