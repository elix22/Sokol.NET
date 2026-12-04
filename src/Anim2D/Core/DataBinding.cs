using System;
using System.Collections.Generic;
using System.Globalization;

namespace Anim2D
{
    // ── Data ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// What a data value holds. Choice: one of <see cref="DataValueDef.Options"/> (its index is the number, its option the
    /// text). Image: the name of an attachment a slot shows. List: items of another model (<see cref="DataValueDef.ItemModel"/>).
    /// </summary>
    public enum DataKind : byte { Number, Boolean, Text, Color, Trigger, Choice, Image, List }

    public sealed class DataValueDef
    {
        public readonly string Name;
        public DataKind Kind;
        /// <summary>The start value of a number, the start index of a choice, the start item count of a list.</summary>
        public float Number;
        public bool Boolean;
        /// <summary>The start value of a text or image value.</summary>
        public string Text = "";
        public Rgba Color = Rgba.White;
        /// <summary>A choice's options.</summary>
        public string[] Options = Array.Empty<string>();
        /// <summary>A list's item model (a data model of the same file).</summary>
        public string ItemModel = "";
        public DataValueDef(string name, DataKind kind) { Name = name; Kind = kind; }
    }

    /// <summary>A named set of typed values a game sets and reads (a health bar's health, a menu's choice).</summary>
    public sealed class DataModelData
    {
        public readonly string Name;
        public readonly List<DataValueDef> Values = new();
        public readonly List<BindingData> Bindings = new();
        public DataModelData(string name) { Name = name; }
        public int Find(string value) => Find(value.AsSpan());
        public int Find(ReadOnlySpan<char> value)
        {
            for (int i = 0; i < Values.Count; i++) if (value.SequenceEqual(Values[i].Name)) return i;
            return -1;
        }
    }

    public enum BindingTarget : byte
    {
        BoneX, BoneY, BoneRotation, BoneScaleX, BoneScaleY, SlotColor, SlotAlpha, ConstraintValue, MachineNumber, MachineBoolean, MachineTrigger,
        /// <summary>The slot shows the attachment named by the text (an image value, a choice, a number made text). Empty text: nothing.</summary>
        SlotAttachment,
        /// <summary>A value of the nested part in the slot <see cref="BindingData.Name"/>: <see cref="BindingData.Inner"/>.</summary>
        NestedValue,
        /// <summary>A list value repeats the nested part of the slot <see cref="BindingData.Name"/> once per item.</summary>
        ListRepeat,
        /// <summary>A number sets how many items the list value <see cref="BindingData.Name"/> of the same model has.</summary>
        ListSize,
        /// <summary>The slot's text shows the value (a text value, or a number made text by a converter).</summary>
        SlotText,
        /// <summary>A setting of the script use <see cref="BindingData.Name"/> (plan M11): <see cref="BindingData.Inner"/> names it.</summary>
        ScriptSetting,
    }

    public enum BindingDirection : byte
    {
        /// <summary>The value sets the property every frame.</summary>
        ToTarget,
        /// <summary>The property sets the value every frame (the file reports to the game).</summary>
        ToSource,
        /// <summary>The value sets the property once, when the character is made.</summary>
        Once,
    }

    public enum ConverterKind : byte { Round, MapRange, Smooth, Add, Multiply, Toggle, Clamp, ToText, ToNumber, Pad, Trim, Template, ListLength, Script }

    /// <summary>
    /// One step of a converter chain. Round: A = decimals. MapRange: A..B to C..D. Smooth: A = rate per second. Add / Multiply: A.
    /// Clamp: A..B. ToText: A = decimals. Pad: to A characters with the first character of <see cref="Text"/> (a space when
    /// empty), B = 1 pads on the right. Template: <see cref="Text"/> with {0} replaced by the value. ListLength: the number of
    /// items of a list, or of characters of a text. Script: the converter script use named by <see cref="Text"/> (plan M11).
    /// </summary>
    public struct ConverterData
    {
        public ConverterKind Kind;
        public float A, B, C, D;
        public string? Text;
        public static bool MakesText(ConverterKind k) => k is ConverterKind.ToText or ConverterKind.Pad or ConverterKind.Trim or ConverterKind.Template;
    }

    public sealed class BindingData
    {
        public string Value = "";
        public BindingTarget Target;
        /// <summary>The bone, slot, constraint, state machine value or list value the binding reaches.</summary>
        public string Name = "";
        /// <summary>For a constraint: which of its settings.</summary>
        public ConstraintValue Setting;
        /// <summary>For a state machine value: the machine.</summary>
        public string Machine = "";
        /// <summary>For a nested part's value: its name in the part's data model.</summary>
        public string Inner = "";
        public BindingDirection Direction;
        public readonly List<ConverterData> Converters = new();
    }

    // ── Instance ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The items of a list value: each is a set of values of the list's item model.</summary>
    public sealed class DataList
    {
        public readonly DataModelData ItemModel;
        readonly IReadOnlyList<DataModelData> _models;
        readonly List<DataInstance> _items = new();
        internal Action? Changed;

        internal DataList(DataModelData itemModel, IReadOnlyList<DataModelData> models, int count)
        {
            ItemModel = itemModel; _models = models;
            for (int i = 0; i < count; i++) _items.Add(new DataInstance(itemModel, models));
        }

        public int Count => _items.Count;
        public DataInstance this[int index] => _items[index];

        public DataInstance Add() { var d = new DataInstance(ItemModel, _models); _items.Add(d); Changed?.Invoke(); return d; }
        public DataInstance Insert(int index) { var d = new DataInstance(ItemModel, _models); _items.Insert(index, d); Changed?.Invoke(); return d; }
        public void RemoveAt(int index) { _items.RemoveAt(index); Changed?.Invoke(); }
        public void Clear() { if (_items.Count == 0) return; _items.Clear(); Changed?.Invoke(); }
        public void Move(int from, int to) { var d = _items[from]; _items.RemoveAt(from); _items.Insert(to, d); Changed?.Invoke(); }

        /// <summary>Adds or drops items at the end until there are <paramref name="count"/>.</summary>
        public void Resize(int count)
        {
            count = Math.Max(0, count);
            if (count == _items.Count) return;
            if (_items.Count > count) _items.RemoveRange(count, _items.Count - count);
            while (_items.Count < count) _items.Add(new DataInstance(ItemModel, _models));
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The values of one data model for one character, and its bindings resolved to direct reads and writes when made
    /// (nothing is looked up by name in a frame). Call <see cref="Apply"/> after the animation, before world transforms
    /// (or let the state machine call it). A changed value reaches its property at once; smoothing happens only where a
    /// Smooth converter says so. Values are found by name, or by path through lists: "items/2/score".
    /// Text made by converters is cached per step, so steady values allocate nothing per frame.
    /// </summary>
    public sealed class DataInstance
    {
        public readonly DataModelData Model;
        readonly float[] _numbers;
        readonly bool[] _booleans, _triggered;
        readonly string[] _texts;
        readonly Rgba[] _colors;
        readonly DataList?[] _lists;
        readonly List<Action<string>>?[] _observers;
        readonly Bound[] _bound;
        readonly float[] _smooth;

        /// <summary>A value on its way through a converter chain: a number, a text (null when none), a colour.</summary>
        struct V { public float N; public string? T; public Rgba C; }

        /// <summary>The last input and output of a text-making converter step.</summary>
        struct StepCache { public bool Has; public float N; public string? In, Out; }

        sealed class Bound
        {
            public BindingData Data = null!;
            public int Value;
            public Bone? Bone;
            public SkeletonSlot? Slot;
            public Constraint? Constraint;
            public StateMachineInstance? Machine;
            public SkeletonInstance? Skeleton;
            public int Other = -1;
            public StepCache[]? Cache;
            public string? ShownName;
            public Attachment? Shown;
            public NestedPart? Part;
            public int PartValue = -1;
            public bool Done;
            public Script? Script;
            public int Setting = -1;
        }

        /// <summary>An item of a list, or a model used without a character: values only, its bindings are not resolved.</summary>
        internal DataInstance(DataModelData model, IReadOnlyList<DataModelData> models) : this(null, model, null, models) { }

        public DataInstance(SkeletonInstance skeleton, DataModelData model, IReadOnlyList<StateMachineInstance>? machines = null)
            : this(skeleton ?? throw new ArgumentNullException(nameof(skeleton)), model, machines, skeleton.Data.DataModels) { }

        DataInstance(SkeletonInstance? skeleton, DataModelData model, IReadOnlyList<StateMachineInstance>? machines, IReadOnlyList<DataModelData> models)
        {
            Model = model;
            int n = model.Values.Count;
            _numbers = new float[n]; _booleans = new bool[n]; _triggered = new bool[n]; _texts = new string[n]; _colors = new Rgba[n];
            _lists = new DataList?[n];
            _observers = new List<Action<string>>?[n];
            for (int i = 0; i < n; i++)
            {
                var v = model.Values[i];
                _numbers[i] = v.Number; _booleans[i] = v.Boolean; _texts[i] = v.Text; _colors[i] = v.Color;
                if (v.Kind == DataKind.Choice) SetChoice(i, (int)MathF.Round(v.Number), notify: false);
                if (v.Kind == DataKind.List)
                {
                    DataModelData? item = null;
                    foreach (var m in models) if (m.Name == v.ItemModel) item = m;
                    if (item == null) throw new ArgumentException($"data model '{model.Name}': list '{v.Name}' names no item model '{v.ItemModel}'");
                    if (item == model) throw new ArgumentException($"data model '{model.Name}': list '{v.Name}' cannot hold its own model");
                    int index = i;
                    _lists[i] = new DataList(item, models, Math.Max(0, (int)v.Number)) { Changed = () => Changed(index) };
                }
            }
            if (skeleton == null) { _bound = Array.Empty<Bound>(); _smooth = Array.Empty<float>(); return; }
            _bound = new Bound[model.Bindings.Count];
            _smooth = new float[model.Bindings.Count];
            for (int i = 0; i < _bound.Length; i++)
            {
                var b = model.Bindings[i];
                var r = new Bound { Data = b, Value = model.Find(b.Value), Skeleton = skeleton };
                if (r.Value < 0) throw new ArgumentException($"data model '{model.Name}': a binding names no value '{b.Value}'");
                switch (b.Target)
                {
                    case BindingTarget.BoneX or BindingTarget.BoneY or BindingTarget.BoneRotation or BindingTarget.BoneScaleX or BindingTarget.BoneScaleY:
                        r.Bone = skeleton.FindBone(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no bone '{b.Name}'"); break;
                    case BindingTarget.SlotColor or BindingTarget.SlotAlpha or BindingTarget.SlotAttachment or BindingTarget.NestedValue or BindingTarget.ListRepeat or BindingTarget.SlotText:
                        r.Slot = skeleton.FindSlot(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no slot '{b.Name}'");
                        if (b.Target == BindingTarget.ListRepeat && _lists[r.Value] == null)
                            throw new ArgumentException($"data model '{model.Name}': '{b.Value}' repeats a part but is not a list");
                        break;
                    case BindingTarget.ConstraintValue:
                        r.Constraint = skeleton.FindConstraint(b.Name) ?? throw new ArgumentException($"data model '{model.Name}': no constraint '{b.Name}'");
                        if (!ConstraintValues.TrySetup(r.Constraint.DataBase, b.Setting, out _)) throw new ArgumentException($"constraint '{b.Name}' has no {b.Setting}");
                        break;
                    case BindingTarget.ScriptSetting:
                        r.Other = skeleton.Data.FindScript(b.Name);
                        if (r.Other < 0) throw new ArgumentException($"data model '{model.Name}': no script '{b.Name}'");
                        break;
                    case BindingTarget.ListSize:
                        r.Other = model.Find(b.Name);
                        if (r.Other < 0 || _lists[r.Other] == null) throw new ArgumentException($"data model '{model.Name}': no list '{b.Name}'");
                        break;
                    default:
                        if (machines != null) foreach (var m in machines) if (m.Data.Name == b.Machine) r.Machine = m;
                        if (r.Machine == null) throw new ArgumentException($"data model '{model.Name}': no state machine '{b.Machine}'");
                        break;
                }
                foreach (var c in b.Converters) if (ConverterData.MakesText(c.Kind)) { r.Cache = new StepCache[b.Converters.Count]; break; }
                _bound[i] = r;
                _smooth[i] = float.NaN;
            }
        }

        // ── Finding values ──

        /// <summary>The instance that holds the value at <paramref name="path"/> ("name" or "list/item/name", lists nest) and its index there.</summary>
        DataInstance Locate(ReadOnlySpan<char> path, out int index)
        {
            var at = this;
            while (true)
            {
                int slash = path.IndexOf('/');
                if (slash < 0)
                {
                    index = at.Model.Find(path);
                    if (index < 0) throw new ArgumentException($"data model '{at.Model.Name}' has no value '{path.ToString()}'");
                    return at;
                }
                int li = at.Model.Find(path[..slash]);
                if (li < 0 || at._lists[li] is not { } list) throw new ArgumentException($"data model '{at.Model.Name}' has no list '{path[..slash].ToString()}'");
                path = path[(slash + 1)..];
                int s2 = path.IndexOf('/');
                if (s2 < 0 || !int.TryParse(path[..s2], NumberStyles.None, CultureInfo.InvariantCulture, out int item) || item >= list.Count)
                    throw new ArgumentException($"list '{at.Model.Values[li].Name}' has no item '{(s2 < 0 ? path : path[..s2]).ToString()}' ({list.Count} items)");
                at = list[item];
                path = path[(s2 + 1)..];
            }
        }

        public float GetNumber(string path) { var d = Locate(path, out int i); return d._numbers[i]; }
        public bool GetBoolean(string path) { var d = Locate(path, out int i); return d._booleans[i]; }
        /// <summary>A text or image value, or the option a choice has.</summary>
        public string GetText(string path) { var d = Locate(path, out int i); return d._texts[i]; }
        public Rgba GetColor(string path) { var d = Locate(path, out int i); return d._colors[i]; }
        public DataList GetList(string path)
        {
            var d = Locate(path, out int i);
            return d._lists[i] ?? throw new ArgumentException($"'{path}' is not a list");
        }

        /// <summary>A number, or the index of a choice's option.</summary>
        public void SetNumber(string path, float x)
        {
            var d = Locate(path, out int i);
            if (d.Model.Values[i].Kind == DataKind.Choice) d.SetChoice(i, (int)MathF.Round(x), notify: true);
            else if (d._numbers[i] != x) { d._numbers[i] = x; d.Changed(i); }
        }
        public void SetBoolean(string path, bool b) { var d = Locate(path, out int i); if (d._booleans[i] != b) { d._booleans[i] = b; d.Changed(i); } }
        /// <summary>A text or image value (an attachment name), or a choice by its option (unknown options are ignored).</summary>
        public void SetText(string path, string t) { var d = Locate(path, out int i); d.SetTextAt(i, t ?? ""); }
        public void SetColor(string path, Rgba c) { var d = Locate(path, out int i); if (!d._colors[i].Equals(c)) { d._colors[i] = c; d.Changed(i); } }
        public void Fire(string path) { var d = Locate(path, out int i); d._triggered[i] = true; d.Changed(i); }

        /// <summary>Calls <paramref name="onChange"/> with the value's name whenever it changes (set by the game or by a binding from the file).</summary>
        public void Observe(string path, Action<string> onChange)
        {
            var d = Locate(path, out int i);
            (d._observers[i] ??= new()).Add(onChange);
        }

        void SetTextAt(int i, string t)
        {
            if (Model.Values[i].Kind == DataKind.Choice)
            {
                int o = Array.IndexOf(Model.Values[i].Options, t);
                if (o >= 0) SetChoice(i, o, notify: true);
                return;
            }
            if (_texts[i] != t) { _texts[i] = t; Changed(i); }
        }

        void SetChoice(int i, int option, bool notify)
        {
            var options = Model.Values[i].Options;
            option = options.Length == 0 ? 0 : Math.Clamp(option, 0, options.Length - 1);
            string text = options.Length == 0 ? "" : options[option];
            if (_numbers[i] == option && _texts[i] == text) return;
            _numbers[i] = option; _texts[i] = text;
            if (notify) Changed(i);
        }

        void Changed(int i)
        {
            if (_observers[i] is { } list) for (int i325 = 0; i325 < list.Count; i325++) { var o = list[i325]; o(Model.Values[i].Name); }
        }

        // ── Moving values ──

        V Read(int i) => Model.Values[i].Kind switch
        {
            DataKind.Boolean => new V { N = _booleans[i] ? 1 : 0 },
            DataKind.Text or DataKind.Image => new V { T = _texts[i] },
            DataKind.Choice => new V { N = _numbers[i], T = _texts[i] },
            DataKind.Color => new V { N = _colors[i].A, C = _colors[i] },
            DataKind.Trigger => new V { N = _triggered[i] ? 1 : 0 },
            DataKind.List => new V { N = _lists[i]!.Count },
            _ => new V { N = _numbers[i] },
        };

        /// <summary>Stores a value that arrived through a binding, as this value's kind takes it.</summary>
        void Write(int i, in V v)
        {
            switch (Model.Values[i].Kind)
            {
                case DataKind.Number: if (_numbers[i] != v.N) { _numbers[i] = v.N; Changed(i); } break;
                case DataKind.Boolean: { bool on = v.N != 0; if (_booleans[i] != on) { _booleans[i] = on; Changed(i); } break; }
                case DataKind.Text or DataKind.Image: if (v.T != null) SetTextAt(i, v.T); break;
                case DataKind.Choice: if (v.T != null) SetTextAt(i, v.T); else SetChoice(i, (int)MathF.Round(v.N), notify: true); break;
                case DataKind.Color: if (!_colors[i].Equals(v.C)) { _colors[i] = v.C; Changed(i); } break;
                case DataKind.Trigger: if (v.N != 0) { _triggered[i] = true; Changed(i); } break;
                case DataKind.List: _lists[i]!.Resize((int)MathF.Round(v.N)); break;
            }
        }

        internal void ClearTriggers() => Array.Clear(_triggered);

        /// <summary>Moves values to properties and properties to values as the bindings say. <paramref name="delta"/> is for smoothing.</summary>
        public void Apply(float delta)
        {
            for (int i = 0; i < _bound.Length; i++)
            {
                var r = _bound[i];
                var b = r.Data;
                if (b.Direction == BindingDirection.ToSource) { ReadBack(r, i); continue; }
                if (b.Direction == BindingDirection.Once && r.Done) continue;
                r.Done = true;
                var v = Read(r.Value);
                Convert(r, ref v, i, delta);
                float x = v.N;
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
                    case BindingTarget.SlotAttachment:
                        if (v.T == null) break;
                        if (!ReferenceEquals(v.T, r.ShownName) || r.Slot!.Attachment != r.Shown)
                        {
                            r.ShownName = v.T;
                            r.Shown = v.T.Length == 0 ? null : r.Skeleton!.GetAttachment(r.Slot!.Data.Index, v.T);
                        }
                        r.Slot!.Attachment = r.Shown;
                        break;
                    case BindingTarget.NestedValue:
                        if (FindPartValue(r) is { } part) part.Values!.Write(r.PartValue, v);
                        break;
                    case BindingTarget.ListRepeat: Repeat(r); break;
                    case BindingTarget.ListSize: _lists[r.Other]!.Resize((int)MathF.Round(x)); break;
                    case BindingTarget.ScriptSetting:
                    {
                        if (ScriptOf(r) is not { } script) break;
                        switch (script.Settings[r.Setting].Kind)
                        {
                            case ScriptSettingKind.Color: script.SetColor(r.Setting, _colors[r.Value]); break;
                            case ScriptSettingKind.Text: if (v.T != null) script.SetText(r.Setting, v.T); break;
                            default: script.SetNumber(r.Setting, x); break;
                        }
                        break;
                    }
                    case BindingTarget.SlotText:
                        // the same string object while the value stays the same: the layout is not made again
                        if (v.T != null && r.Slot!.Attachment is TextAttachment ta) { var live = r.Slot.TextFor(ta); if (!ReferenceEquals(live.Text, v.T)) live.Text = v.T; }
                        break;
                }
            }
            Array.Clear(_triggered);
        }

        /// <summary>The script a binding sets and its setting's index, found again only when the script is made anew.</summary>
        static Script? ScriptOf(Bound r)
        {
            var scripts = r.Skeleton!.ScriptInstances;
            var script = r.Other < scripts.Length ? scripts[r.Other] : null;
            if (script == null) return null;
            if (!ReferenceEquals(script, r.Script)) { r.Script = script; r.Setting = script.SettingIndex(r.Data.Inner); }
            return r.Setting >= 0 ? script : null;
        }

        /// <summary>The nested part of the binding's slot and the index of its value, found again only when the part changes.</summary>
        static NestedPart? FindPartValue(Bound r)
        {
            var part = r.Skeleton!.PartOf(r.Slot!);
            if (part?.Values == null) return null;
            if (part != r.Part) { r.Part = part; r.PartValue = part.Values.Model.Find(r.Data.Inner); }
            return r.PartValue < 0 ? null : part;
        }

        /// <summary>One copy of the slot's nested part per list item; each copy's values follow its item's values of the same name.</summary>
        void Repeat(Bound r)
        {
            var list = _lists[r.Value]!;
            var slot = r.Slot!;
            var (first, count) = r.Skeleton!.RepeatWindow(slot, list.Count);
            r.Skeleton.SetRepeatWindow(slot, first, count, list.Count);
            for (int k = 0; k < slot.Repeats.Count; k++)
            {
                var part = slot.Repeats[k];
                var item = list[first + k];
                if (part.Values is not { } pv) { item.ClearTriggers(); continue; }
                if (part.MappedFrom != list.ItemModel)
                {
                    part.MappedFrom = list.ItemModel;
                    part.Map = new int[pv.Model.Values.Count];
                    for (int j = 0; j < part.Map.Length; j++) part.Map[j] = list.ItemModel.Find(pv.Model.Values[j].Name);
                    part.IndexValue = pv.Model.Find("index");
                    if (part.IndexValue >= 0 && part.Map[part.IndexValue] >= 0) part.IndexValue = -1;   // the item has its own "index"
                }
                for (int j = 0; j < part.Map!.Length; j++) { int from = part.Map[j]; if (from >= 0) pv.Write(j, item.Read(from)); }
                if (part.IndexValue >= 0) pv.Write(part.IndexValue, new V { N = first + k });
                item.ClearTriggers();
            }
        }

        void ReadBack(Bound r, int binding)
        {
            var b = r.Data;
            V v = default;
            switch (b.Target)
            {
                case BindingTarget.BoneX: v.N = r.Bone!.Pose.X; break;
                case BindingTarget.BoneY: v.N = r.Bone!.Pose.Y; break;
                case BindingTarget.BoneRotation: v.N = r.Bone!.Pose.Rotation; break;
                case BindingTarget.BoneScaleX: v.N = r.Bone!.Pose.ScaleX; break;
                case BindingTarget.BoneScaleY: v.N = r.Bone!.Pose.ScaleY; break;
                case BindingTarget.SlotColor: v.C = r.Slot!.Color; v.N = v.C.A; break;
                case BindingTarget.SlotAlpha: v.N = r.Slot!.Color.A; break;
                case BindingTarget.SlotAttachment: v.T = r.Slot!.Attachment?.Name ?? ""; break;
                case BindingTarget.SlotText: v.T = r.Slot!.ShownText ?? ""; break;
                case BindingTarget.ConstraintValue: v.N = ConstraintValues.Ref(r.Constraint!, b.Setting); break;
                case BindingTarget.MachineNumber: v.N = r.Machine!.GetNumber(b.Name); break;
                case BindingTarget.MachineBoolean: v.N = r.Machine!.GetBoolean(b.Name) ? 1 : 0; break;
                case BindingTarget.NestedValue:
                    if (FindPartValue(r) is not { } part) return;
                    v = part.Values!.Read(r.PartValue);
                    break;
                case BindingTarget.ListSize: v.N = _lists[r.Other]!.Count; break;
                case BindingTarget.ScriptSetting:
                    if (ScriptOf(r) is not { } script) return;
                    if (script.Settings[r.Setting].Kind == ScriptSettingKind.Color) { v.C = script.Color(r.Setting); v.N = v.C.A; }
                    else if (script.Settings[r.Setting].Kind == ScriptSettingKind.Text) v.T = script.Text(r.Setting);
                    else v.N = script.Number(r.Setting);
                    break;
                default: return;
            }
            Convert(r, ref v, -1, 0);
            Write(r.Value, v);
        }

        static readonly string[] Fixed = { "F0", "F1", "F2", "F3", "F4", "F5", "F6" };

        void Convert(Bound r, ref V v, int binding, float delta)
        {
            var chain = r.Data.Converters;
            for (int s = 0; s < chain.Count; s++)
            {
                var c = chain[s];
                switch (c.Kind)
                {
                    case ConverterKind.Round: { float p = MathF.Pow(10, MathF.Round(c.A)); v.N = MathF.Round(v.N * p) / p; break; }
                    case ConverterKind.MapRange:
                    {
                        float f = MathF.Abs(c.B - c.A) < 1e-9f ? 0 : (v.N - c.A) / (c.B - c.A);
                        v.N = c.C + (c.D - c.C) * f;
                        break;
                    }
                    case ConverterKind.Add: v.N += c.A; break;
                    case ConverterKind.Multiply: v.N *= c.A; break;
                    case ConverterKind.Toggle: v.N = v.N != 0 ? 0 : 1; break;
                    case ConverterKind.Clamp: v.N = Math.Clamp(v.N, MathF.Min(c.A, c.B), MathF.Max(c.A, c.B)); break;
                    case ConverterKind.Smooth when binding >= 0:
                    {
                        // Eases toward the value at the given rate (per second): an author's choice, never automatic.
                        ref float sm = ref _smooth[binding];
                        if (float.IsNaN(sm)) sm = v.N;
                        else sm += (v.N - sm) * MathF.Min(1f, delta * MathF.Max(c.A, 0));
                        v.N = sm;
                        break;
                    }
                    case ConverterKind.ToNumber:
                        if (v.T != null) v.N = float.TryParse(v.T.AsSpan().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : 0;
                        v.T = null;
                        break;
                    case ConverterKind.ListLength:
                        if (v.T != null) v.N = v.T.Length;
                        v.T = null;
                        break;
                    case ConverterKind.Script:
                        // a converter script (plan M11): toward the property, or back when reading it into the model
                        if (r.Skeleton?.FindScript(c.Text ?? "") is ConverterScript cs) v.N = binding >= 0 ? cs.Convert(v.N) : cs.ConvertBack(v.N);
                        break;
                    default:
                        v.T = MakeText(ref r.Cache![s], c, v);
                        break;
                }
            }
        }

        /// <summary>A text-making step; it allocates only when its input changed since the last frame.</summary>
        static string MakeText(ref StepCache cache, in ConverterData c, in V v)
        {
            if (cache.Has && ReferenceEquals(cache.In, v.T) && (v.T != null || cache.N.Equals(v.N))) return cache.Out!;
            string input = v.T ?? v.N.ToString(c.Kind == ConverterKind.ToText ? Fixed[Math.Clamp((int)MathF.Round(c.A), 0, 6)] : "G", CultureInfo.InvariantCulture);
            string output = c.Kind switch
            {
                ConverterKind.Pad => c.B >= 0.5f
                    ? input.PadRight((int)c.A, string.IsNullOrEmpty(c.Text) ? ' ' : c.Text[0])
                    : input.PadLeft((int)c.A, string.IsNullOrEmpty(c.Text) ? ' ' : c.Text[0]),
                ConverterKind.Trim => input.Trim(),
                ConverterKind.Template => (c.Text ?? "{0}").Replace("{0}", input),
                _ => input,
            };
            cache = new StepCache { Has = true, N = v.N, In = v.T, Out = output };
            return output;
        }
    }
}
