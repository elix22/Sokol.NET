// SPDX-License-Identifier: MIT
// Immediate-mode controls facade over Sokol.GUI for the Box3D samples port.
//
// The C++ samples draw their controls with ImGui calls (SliderFloat, Checkbox, Button, Combo, ...). The C# samples keep
// those calls line for line, as `UI.SliderFloat(...)` etc., and this class maps them onto RETAINED Sokol.GUI widgets:
// every frame the sample's DrawControls() runs, each call claims the next slot; a slot whose kind and label match the
// previous frame keeps its widget (values are synced both ways), the first mismatch drops that slot and every later
// one and rebuilds them. So a control set only rebuilds when its structure changes (a checkbox that reveals more
// controls), never per frame.

using Sokol.GUI;
using GuiVector2 = Sokol.GUI.Vector2;

namespace Box3DSamples;

public static class UI
{
    enum Kind { Text, Button, Checkbox, SliderFloat, SliderInt, Combo, Radio, Separator, Header, InputInt, InputFloat, Progress, Plot, TextInput, Selectable, TreeLeaf }

    sealed class Slot
    {
        public Kind Kind;
        public string Label = "";
        public bool SameLine;
        public Panel Row = null!;            // the row the widget sits in
        public Widget Root = null!;          // what was added to the row
        public Widget Primary = null!;       // the interactive widget (tooltip / hover / click target)
        public Label? Caption;               // slider/combo label
        public Label? ValueText;             // slider value readout
        public bool Changed;                 // set by the widget's event, consumed by the call
        public bool Clicked;
        public bool WasPressed;
        public bool Released;
        public bool EditedSinceRelease;
        public float FloatValue;
        public int IntValue;
        public bool BoolValue;
        public bool Open;                    // header
        public string Extra = "";            // combo items signature / last text
        public PlotWidget? Plot;
    }

    /// <summary>The state of one column the facade builds into (info panel, a sample window, a metrics tab ...).</summary>
    sealed class HostState
    {
        public Panel? Host;
        public readonly List<Slot> Slots = new();
        public readonly List<Panel> Rows = new();
        public int Cursor;
        public bool SameLine;
        public Slot? Last;
        public readonly List<bool> HeaderStack = new();   // open state of enclosing headers (TreeNode nesting)
        public int HiddenDepth;                           // > 0 while inside a closed header
    }

    static HostState S = new HostState();
    static readonly Dictionary<Panel, HostState> s_states = new();
    static readonly Stack<HostState> s_hostStack = new();

    static Panel? s_host => S.Host;
    static List<Slot> s_slots => S.Slots;
    static List<Panel> s_rows => S.Rows;
    static int s_cursor { get => S.Cursor; set => S.Cursor = value; }
    static bool s_sameLine { get => S.SameLine; set => S.SameLine = value; }
    static Slot? s_last { get => S.Last; set => S.Last = value; }
    static List<bool> s_headerStack => S.HeaderStack;
    static int s_hiddenDepth { get => S.HiddenDepth; set => S.HiddenDepth = value; }
    static bool s_syncing;
    static readonly Stack<UIColor> s_textColors = new();

    public static float FontSize = 14f;

    // ── host ────────────────────────────────────────────────────────────────

    /// <summary>Makes <paramref name="host"/> the column the next calls build into (each host keeps its own slots).</summary>
    public static void SetHost(Panel? host)
    {
        if (host == null) { S = new HostState(); return; }
        if (!s_states.TryGetValue(host, out var state))
        {
            state = new HostState { Host = host };
            s_states[host] = state;
        }
        S = state;
    }

    /// <summary>Builds into <paramref name="host"/> until PopHost (sample windows, popups, metrics tabs).</summary>
    public static void PushHost(Panel host)
    {
        s_hostStack.Push(S);
        SetHost(host);
        BeginFrame();
    }

    public static void PopHost()
    {
        EndFrame();
        if (s_hostStack.Count > 0) S = s_hostStack.Pop();
    }

    /// <summary>Drops the current host's widgets.</summary>
    public static void Clear()
    {
        foreach (var row in s_rows) s_host?.RemoveChild(row);
        s_rows.Clear();
        s_slots.Clear();
        s_cursor = 0;
        s_last = null;
    }

    /// <summary>Drops every host's widgets (a new sample starts from scratch).</summary>
    public static void ClearAll()
    {
        var current = S;
        foreach (var state in s_states.Values)
        {
            S = state;
            Clear();
        }
        S = current;
        Clear();
    }

    public static void BeginFrame()
    {
        s_cursor = 0;
        s_sameLine = false;
        s_last = null;
        if (s_hostStack.Count == 0) s_textColors.Clear();
        s_headerStack.Clear();
        s_hiddenDepth = 0;
    }

    public static void EndFrame()
    {
        Truncate(s_cursor);
    }

    static void Truncate(int from)
    {
        for (int i = s_slots.Count - 1; i >= from; --i)
        {
            var slot = s_slots[i];
            slot.Row.RemoveChild(slot.Root);
            if (slot.Row.Children.Count == 0)
            {
                s_host?.RemoveChild(slot.Row);
                s_rows.Remove(slot.Row);
            }
            s_slots.RemoveAt(i);
        }
    }

    static string Display(string label)
    {
        int k = label.IndexOf("##", StringComparison.Ordinal);
        return k >= 0 ? label.Substring(0, k) : label;
    }

    static UIColor TextColor => s_textColors.Count > 0 ? s_textColors.Peek() : ThemeManager.Current.TextColor;

    /// <summary>Claims the next slot. Returns null while inside a closed header (the call is a no-op then).</summary>
    /// <summary>ImGui ids: "Text###id" is identified by "###id" alone, so its text may change without a rebuild.</summary>
    static string IdOf(string label)
    {
        int k = label.IndexOf("###", StringComparison.Ordinal);
        return k >= 0 ? label.Substring(k) : label;
    }

    static Slot? Claim(Kind kind, string label, Func<Slot, Widget> build)
    {
        if (s_hiddenDepth > 0 || s_host == null) { s_sameLine = false; return null; }
        label = IdOf(label);

        bool sameLine = s_sameLine;
        s_sameLine = false;

        if (s_cursor < s_slots.Count)
        {
            var existing = s_slots[s_cursor];
            if (existing.Kind == kind && existing.Label == label && existing.SameLine == sameLine)
            {
                s_cursor++;
                s_last = existing;
                return existing;
            }
            Truncate(s_cursor);
        }

        var slot = new Slot { Kind = kind, Label = label, SameLine = sameLine };
        Panel row;
        if (sameLine && s_slots.Count > 0)
        {
            row = s_slots[s_slots.Count - 1].Row;
        }
        else
        {
            row = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f) };
            s_host.AddChild(row);
            s_rows.Add(row);
        }
        slot.Row = row;
        slot.Root = build(slot);
        if (slot.Primary == null) slot.Primary = slot.Root;
        row.AddChild(slot.Root);
        s_slots.Add(slot);
        s_cursor++;
        s_last = slot;
        return slot;
    }

    static void TrackPress(Slot slot)
    {
        bool pressed = slot.Primary.IsPressed;
        slot.Released = slot.WasPressed && !pressed;
        slot.WasPressed = pressed;
    }

    // ── layout helpers (ImGui names) ────────────────────────────────────────

    public static void SameLine(float offset = 0f, float spacing = -1f) => s_sameLine = true;
    public static void Separator() => Claim(Kind.Separator, "", s => new Separator { Margin = new Thickness(0, 4, 0, 4), Expand = true }).Touch();
    public static void Spacing() { }
    public static void PushItemWidth(float width) { }
    public static void PopItemWidth() { }
    public static void SetNextItemWidth(float width) { }
    public static void Indent(float w = 0f) { }
    public static void Unindent(float w = 0f) { }
    public static float GetFontSize() => FontSize;
    public static float GetFrameHeight() => FontSize + 8f;

    public static void PushStyleColor(Vec4 color) => s_textColors.Push(ToUi(color));
    public static void PushStyleColor(b3HexColor color) => s_textColors.Push(ToUi(color));
    public static void PopStyleColor(int count = 1) { for (int i = 0; i < count && s_textColors.Count > 0; ++i) s_textColors.Pop(); }

    public static UIColor ToUi(Vec4 c) => new UIColor(LinearToSrgb(c.x), LinearToSrgb(c.y), LinearToSrgb(c.z), c.w);

    public static UIColor ToUi(b3HexColor hex)
    {
        uint v = (uint)hex;
        return new UIColor(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f, 1f);
    }

    static float LinearToSrgb(float c) => c <= 0.0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;

    // ── item queries (apply to the last claimed control) ────────────────────

    public static void SetItemTooltip(string text)
    {
        if (s_last != null) s_last.Primary.Tooltip = text;
    }

    public static void SetItemTooltip(string fmt, params object?[] args) => SetItemTooltip(CFormat.Format(fmt, args));

    public static bool IsItemHovered() => s_last != null && s_last.Primary.IsHovered;
    public static bool IsItemActive() => s_last != null && s_last.Primary.IsPressed;
    public static bool IsItemClicked() => s_last != null && s_last.Released && s_last.Primary.IsHovered;

    /// <summary>True on the frame a slider/input that changed its value is let go.</summary>
    public static bool IsItemDeactivatedAfterEdit()
    {
        if (s_last == null) return false;
        if (s_last.Released && s_last.EditedSinceRelease)
        {
            s_last.EditedSinceRelease = false;
            return true;
        }
        return false;
    }

    // ── text ────────────────────────────────────────────────────────────────

    public static void Text(string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), TextColor, false);
    public static void TextUnformatted(string text) => TextImpl(text, TextColor, false);
    public static void TextWrapped(string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), TextColor, true);
    public static void TextDisabled(string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), new UIColor(0.5f, 0.5f, 0.5f, 1f), false);
    public static void TextColored(Vec4 color, string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), ToUi(color), false);
    public static void TextColored(b3HexColor color, string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), ToUi(color), false);
    public static void TextColored(UIColor color, string fmt, params object?[] args) => TextImpl(args.Length == 0 ? fmt : CFormat.Format(fmt, args), color, false);

    static void TextImpl(string text, UIColor color, bool wrap)
    {
        var slot = Claim(Kind.Text, wrap ? "w" : "", s => new Label { Wrap = wrap ? TextWrap.Wrap : TextWrap.None, Expand = wrap });
        if (slot == null) return;
        var label = (Label)slot.Root;
        if (slot.Extra != text) { slot.Extra = text; label.Text = text; label.InvalidateLayout(); }
        label.ForeColor = color;
    }

    // ── buttons / toggles ───────────────────────────────────────────────────

    public static bool Button(string label) => ButtonImpl(label, false);
    public static bool SmallButton(string label) => ButtonImpl(label, true);
    public static bool Button(string label, float width, float height) => ButtonImpl(label, false);

    static bool ButtonImpl(string label, bool small)
    {
        var slot = Claim(Kind.Button, label, s =>
        {
            var b = new Button(Display(label)) { CornerRadius = 4 };
            b.Clicked += () => s.Clicked = true;
            return b;
        });
        if (slot == null) return false;
        TrackPress(slot);
        var button = (Button)slot.Root;
        string text = Display(label);
        if (button.Text != text) button.Text = text;
        ApplyTextColor(button);
        bool clicked = slot.Clicked;
        slot.Clicked = false;
        return clicked;
    }

    public static bool Checkbox(string label, ref bool v)
    {
        var slot = Claim(Kind.Checkbox, label, s =>
        {
            var cb = new CheckBox { Label = Display(label) };
            cb.CheckedChanged += value => { if (!s_syncing) { s.Changed = true; s.BoolValue = value; } };
            return cb;
        });
        if (slot == null) return false;
        var box = (CheckBox)slot.Root;
        TrackPress(slot);
        if (slot.Changed)
        {
            slot.Changed = false;
            v = slot.BoolValue;
            return true;
        }
        if (box.IsChecked != v) { s_syncing = true; box.IsChecked = v; s_syncing = false; }
        return false;
    }

    /// <summary>ImGui::CheckboxFlags: toggles <paramref name="bit"/> in <paramref name="flags"/>.</summary>
    public static bool CheckboxFlags(string label, ref int flags, int bit)
    {
        bool on = (flags & bit) == bit;
        if (Checkbox(label, ref on))
        {
            flags = on ? flags | bit : flags & ~bit;
            return true;
        }
        return false;
    }

    public static bool CheckboxFlags(string label, ref uint flags, uint bit)
    {
        bool on = (flags & bit) == bit;
        if (Checkbox(label, ref on))
        {
            flags = on ? flags | bit : flags & ~bit;
            return true;
        }
        return false;
    }

    /// <summary>ImGui::RadioButton(label, active): returns true when clicked.</summary>
    public static bool RadioButton(string label, bool active)
    {
        var slot = Claim(Kind.Radio, label, s =>
        {
            var rb = new Sokol.GUI.RadioButton(new RadioGroup(), Display(label));
            rb.Clicked += () => s.Clicked = true;
            return rb;
        });
        if (slot == null) return false;
        var radio = (Sokol.GUI.RadioButton)slot.Root;
        TrackPress(slot);
        bool clicked = slot.Clicked;
        slot.Clicked = false;
        bool show = clicked || active;
        if (radio.IsChecked != show)
        {
            s_syncing = true;
            if (show) radio.IsChecked = true; else radio.IsChecked = false;
            s_syncing = false;
        }
        return clicked;
    }

    /// <summary>ImGui::RadioButton(label, &v, value).</summary>
    public static bool RadioButton(string label, ref int v, int value)
    {
        if (RadioButton(label, v == value))
        {
            v = value;
            return true;
        }
        return false;
    }


    // ── sliders / inputs ────────────────────────────────────────────────────

    public static bool SliderFloat(string label, ref float v, float min, float max, string format = "%.3f")
    {
        var slot = Claim(Kind.SliderFloat, label, s => BuildSlider(s, label, false));
        if (slot == null) return false;
        return SyncSlider(slot, ref v, min, max, format, 0f);
    }

    public static bool SliderInt(string label, ref int v, int min, int max, string format = "%d")
    {
        var slot = Claim(Kind.SliderInt, label, s => BuildSlider(s, label, true));
        if (slot == null) return false;
        float f = v;
        bool changed = SyncSlider(slot, ref f, min, max, format, 1f);
        if (changed) v = (int)MathF.Round(f);
        return changed;
    }

    /// <summary>ImGui::SliderFloat3 on a b3Vec3: three rows label.x / .y / .z.</summary>
    public static bool SliderFloat3(string label, ref b3Vec3 v, float min, float max, string format = "%.3f")
    {
        string d = Display(label);
        bool changed = SliderFloat(d + ".x##" + label, ref v.x, min, max, format);
        changed |= SliderFloat(d + ".y##" + label, ref v.y, min, max, format);
        changed |= SliderFloat(d + ".z##" + label, ref v.z, min, max, format);
        return changed;
    }

    /// <summary>ImGui::SliderAngle: value in radians, shown in degrees.</summary>
    public static bool SliderAngle(string label, ref float radians, float minDegrees = -360f, float maxDegrees = 360f, string format = "%.0f deg")
    {
        float deg = radians * (180f / MathF.PI);
        if (SliderFloat(label, ref deg, minDegrees, maxDegrees, format))
        {
            radians = deg * (MathF.PI / 180f);
            return true;
        }
        return false;
    }

    public static bool DragFloat(string label, ref float v, float speed = 1f, float min = 0f, float max = 0f, string format = "%.3f")
    {
        if (max <= min) return InputFloat(label, ref v, speed, speed * 10f, format);
        return SliderFloat(label, ref v, min, max, format);
    }

    public static bool DragInt(string label, ref int v, float speed = 1f, int min = 0, int max = 0)
    {
        if (max <= min) return InputInt(label, ref v);
        return SliderInt(label, ref v, min, max);
    }

    static Widget BuildSlider(Slot s, string label, bool integer)
    {
        var row = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f), Expand = true };
        var slider = new Slider { Expand = true, Step = integer ? 1f : 0f, FixedSize = new GuiVector2(0, 22) };
        var value = new Label { FixedSize = new GuiVector2(64, 0), Align = TextAlign.Right };
        var caption = new Label { Text = Display(label), FixedSize = new GuiVector2(104, 0) };
        slider.ValueChanged += f =>
        {
            if (s_syncing) return;
            s.Changed = true;
            s.EditedSinceRelease = true;
            s.FloatValue = f;
        };
        row.AddChild(caption);
        row.AddChild(slider);
        row.AddChild(value);
        s.Primary = slider;
        s.Caption = caption;
        s.ValueText = value;
        return row;
    }

    static bool SyncSlider(Slot slot, ref float v, float min, float max, string format, float step)
    {
        var slider = (Slider)slot.Primary;
        TrackPress(slot);
        s_syncing = true;
        if (slider.Min != min) slider.Min = min;
        if (slider.Max != max) slider.Max = max;
        s_syncing = false;

        bool changed = false;
        if (slot.Changed)
        {
            slot.Changed = false;
            float nv = step > 0f ? MathF.Round(slot.FloatValue) : slot.FloatValue;
            if (nv != v) { v = nv; changed = true; }
        }
        else if (slider.Value != v)
        {
            s_syncing = true;
            slider.Value = v;
            s_syncing = false;
        }

        string text = step > 0f ? CFormat.Format(format, (int)MathF.Round(v)) : CFormat.Format(format, v);
        if (slot.ValueText != null && slot.Extra != text) { slot.Extra = text; slot.ValueText.Text = text; }
        return changed;
    }

    public static bool InputInt(string label, ref int v, int step = 1, int stepFast = 100)
    {
        var slot = Claim(Kind.InputInt, label, s => BuildNumber(s, label, 0, step));
        if (slot == null) return false;
        float f = v;
        bool changed = SyncNumber(slot, ref f);
        if (changed) v = (int)MathF.Round(f);
        return changed;
    }

    public static bool InputFloat(string label, ref float v, float step = 0f, float stepFast = 0f, string format = "%.3f")
    {
        int decimals = 3;
        int dot = format.IndexOf('.');
        if (dot >= 0 && dot + 1 < format.Length && char.IsDigit(format[dot + 1])) decimals = format[dot + 1] - '0';
        var slot = Claim(Kind.InputFloat, label, s => BuildNumber(s, label, decimals, step > 0f ? step : 0.1f));
        if (slot == null) return false;
        return SyncNumber(slot, ref v);
    }

    static Widget BuildNumber(Slot s, string label, int decimals, float step)
    {
        var row = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f), Expand = true };
        var caption = new Label { Text = Display(label), FixedSize = new GuiVector2(104, 0) };
        var input = new NumberInput { DecimalPlaces = decimals, Step = step, Expand = true };
        input.ValueChanged += f =>
        {
            if (s_syncing) return;
            s.Changed = true;
            s.EditedSinceRelease = true;
            s.FloatValue = f;
        };
        row.AddChild(caption);
        row.AddChild(input);
        s.Primary = input;
        s.Caption = caption;
        return row;
    }

    static bool SyncNumber(Slot slot, ref float v)
    {
        var input = (NumberInput)slot.Primary;
        TrackPress(slot);
        if (slot.Changed)
        {
            slot.Changed = false;
            slot.Released = true; // an input commits on enter / focus loss
            if (slot.FloatValue != v) { v = slot.FloatValue; return true; }
            return false;
        }
        if (input.Value != v && !input.IsFocused) { s_syncing = true; input.Value = v; s_syncing = false; }
        return false;
    }

    // ── combo ───────────────────────────────────────────────────────────────

    public static bool Combo(string label, ref int current, string[] items) => Combo(label, ref current, items, items.Length);

    public static bool Combo(string label, ref int current, string[] items, int count)
    {
        var slot = Claim(Kind.Combo, label, s =>
        {
            var row = new Panel { Layout = new BoxLayout(Orientation.Horizontal, Alignment.Center, 6f), Expand = true };
            var caption = new Label { Text = Display(label), FixedSize = new GuiVector2(104, 0) };
            var combo = new ComboBox { Expand = true };
            combo.SelectionChanged += (index, _) =>
            {
                if (s_syncing) return;
                s.Changed = true;
                s.IntValue = index;
            };
            row.AddChild(caption);
            row.AddChild(combo);
            s.Primary = combo;
            s.Caption = caption;
            return row;
        });
        if (slot == null) return false;
        var box = (ComboBox)slot.Primary;
        TrackPress(slot);

        string sig = count.ToString();
        for (int i = 0; i < count; ++i) sig += "|" + items[i];
        if (slot.Extra != sig)
        {
            slot.Extra = sig;
            s_syncing = true;
            box.SetItems(items.Take(count));
            box.SelectedIndex = current;
            s_syncing = false;
        }

        if (slot.Changed)
        {
            slot.Changed = false;
            if (slot.IntValue != current && slot.IntValue >= 0) { current = slot.IntValue; return true; }
            return false;
        }
        if (box.SelectedIndex != current) { s_syncing = true; box.SelectedIndex = current; s_syncing = false; }
        return false;
    }

    /// <summary>Combo with items separated by '\0' (ImGui's "a\0b\0c\0" form).</summary>
    public static bool Combo(string label, ref int current, string zeroSeparated)
    {
        var items = zeroSeparated.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return Combo(label, ref current, items, items.Length);
    }

    // ── sections ────────────────────────────────────────────────────────────

    /// <summary>A header toggle; returns its open state (the caller skips the content when closed, as with ImGui).</summary>
    public static bool CollapsingHeader(string label, bool defaultOpen = true) => HeaderImpl(label, defaultOpen, false);

    /// <summary>ImGui::TreeNode: a toggle; when it returns true the caller must call TreePop().</summary>
    public static bool TreeNode(string label, bool defaultOpen = false) => HeaderImpl(label, defaultOpen, true);

    public static void TreePop() => PopHeader();

    static void PopHeader()
    {
        if (s_headerStack.Count > 0) s_headerStack.RemoveAt(s_headerStack.Count - 1);
    }

    static bool HeaderImpl(string label, bool defaultOpen, bool tree)
    {
        bool? forced = s_nextItemOpen;
        s_nextItemOpen = null;
        var slot = Claim(Kind.Header, label, s =>
        {
            s.Open = forced ?? defaultOpen;
            var b = new Button(HeaderText(label, s.Open)) { Align = TextAlign.Left, Expand = true, CornerRadius = 3 };
            b.Clicked += () => s.Clicked = true;
            return b;
        });
        if (slot == null) return false;
        TrackPress(slot);
        if (forced.HasValue) slot.Open = forced.Value;
        if (slot.Clicked)
        {
            slot.Clicked = false;
            slot.Open = !slot.Open;
        }
        var button = (Button)slot.Root;
        string text = HeaderText(label, slot.Open);
        if (button.Text != text) button.Text = text;
        ApplyTextColor(button);
        if (tree && slot.Open) s_headerStack.Add(true);
        return slot.Open;
    }

    static void ApplyTextColor(Button b)
    {
        UIColor? c = s_textColors.Count > 0 ? s_textColors.Peek() : null;
        if (!Equals(b.ForeColor, c)) b.ForeColor = c;
    }

    static string HeaderText(string label, bool open) => (open ? "- " : "+ ") + Display(label);

    // ── progress / plot ─────────────────────────────────────────────────────

    public static void ProgressBar(float fraction, string? overlay = null)
    {
        var slot = Claim(Kind.Progress, "", s => new Sokol.GUI.ProgressBar { Expand = true, ShowLabel = overlay != null });
        if (slot == null) return;
        var bar = (Sokol.GUI.ProgressBar)slot.Root;
        bar.Value = Math.Clamp(fraction, 0f, 1f);
    }

    /// <summary>ImGui::PlotLines: values[offset..] wrap around (a ring buffer).</summary>
    public static unsafe void PlotLines(string label, float* values, int count, int offset = 0, string? overlay = null,
                                        float scaleMin = float.MaxValue, float scaleMax = float.MaxValue, float height = 60f)
    {
        var slot = Claim(Kind.Plot, label, s =>
        {
            var p = new PlotWidget { Expand = true, FixedSize = new GuiVector2(0, height) };
            s.Plot = p;
            return p;
        });
        if (slot == null || slot.Plot == null) return;
        slot.Plot.Set(values, count, offset, overlay ?? Display(label), scaleMin, scaleMax);
    }

    public static unsafe void PlotLines(string label, float[] values, int count, int offset = 0, string? overlay = null,
                                        float scaleMin = float.MaxValue, float scaleMax = float.MaxValue, float height = 60f)
    {
        fixed (float* p = values) PlotLines(label, p, count, offset, overlay, scaleMin, scaleMax, height);
    }

    public sealed class PlotWidget : Widget
    {
        float[] _values = Array.Empty<float>();
        int _count;
        string _overlay = "";
        float _min, _max;

        public unsafe void Set(float* values, int count, int offset, string overlay, float scaleMin, float scaleMax)
        {
            if (_values.Length < count) _values = new float[count];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < count; ++i)
            {
                float v = values[(offset + i) % Math.Max(1, count)];
                _values[i] = v;
                lo = MathF.Min(lo, v);
                hi = MathF.Max(hi, v);
            }
            _count = count;
            _overlay = overlay;
            _min = scaleMin != float.MaxValue ? scaleMin : lo;
            _max = scaleMax != float.MaxValue ? scaleMax : hi;
        }

        public override GuiVector2 PreferredSize(Sokol.GUI.Renderer renderer) => FixedSize ?? new GuiVector2(200, 60);

        public override void Draw(Sokol.GUI.Renderer r)
        {
            if (!Visible) return;
            float w = Bounds.Width, h = Bounds.Height;
            r.SetFillColor(new UIColor(0.12f, 0.12f, 0.14f, 1f));
            r.FillRect(new Rect(0, 0, w, h));
            if (_count > 1 && _max > _min)
            {
                r.BeginPath();
                for (int i = 0; i < _count; ++i)
                {
                    float x = w * i / (_count - 1);
                    float t = (_values[i] - _min) / (_max - _min);
                    float y = h - 2f - (h - 4f) * Math.Clamp(t, 0f, 1f);
                    if (i == 0) r.MoveTo(x, y); else r.LineTo(x, y);
                }
                r.SetStrokeColor(new UIColor(0.61f, 0.85f, 0.39f, 1f));
                r.SetStrokeWidth(1.5f);
                r.Stroke();
            }
            if (_overlay.Length > 0)
            {
                r.SetFillColor(ThemeManager.Current.TextColor);
                r.DrawText(4f, 4f, _overlay);
            }
        }
    }
    // ── selectable rows / trees ─────────────────────────────────────────────

    public const int TreeNodeFlags_None = 0;
    public const int TreeNodeFlags_Selected = 1 << 0;
    public const int TreeNodeFlags_DefaultOpen = 1 << 5;
    public const int TreeNodeFlags_OpenOnArrow = 1 << 7;
    public const int TreeNodeFlags_Leaf = 1 << 8;
    public const int TreeNodeFlags_SpanAvailWidth = 1 << 11;
    public const int TreeNodeFlags_NoTreePushOnOpen = 1 << 3;

    /// <summary>ImGui::Selectable: a full-width row, highlighted when selected; returns true when clicked.</summary>
    public static bool Selectable(string label, bool selected = false)
    {
        var slot = Claim(Kind.Selectable, label, s =>
        {
            var b = new Button(Display(label)) { Align = TextAlign.Left, Expand = true, CornerRadius = 2, BorderWidth = 0f };
            b.Clicked += () => s.Clicked = true;
            return b;
        });
        if (slot == null) return false;
        TrackPress(slot);
        var button = (Button)slot.Root;
        var back = selected ? new UIColor(0.26f, 0.42f, 0.68f, 1f) : new UIColor(0f, 0f, 0f, 0f);
        if (button.BackColor != back) button.BackColor = back;
        string text = Display(label);
        if (button.Text != text) button.Text = text;
        ApplyTextColor(button);
        bool clicked = slot.Clicked;
        slot.Clicked = false;
        return clicked;
    }

    public static bool Selectable(string label, ref bool selected)
    {
        if (Selectable(label, selected)) { selected = !selected; return true; }
        return false;
    }

    /// <summary>ImGui::TreeNodeEx. A leaf is a selectable row (returns false unless it pushes); a branch is a toggle.</summary>
    public static bool TreeNodeEx(string label, int flags = 0)
    {
        bool selected = (flags & TreeNodeFlags_Selected) != 0;
        bool leaf = (flags & TreeNodeFlags_Leaf) != 0;
        bool noPush = (flags & TreeNodeFlags_NoTreePushOnOpen) != 0;
        if (leaf)
        {
            Selectable("  " + label, selected);
            if (!noPush) { s_headerStack.Add(true); return true; }
            return false;
        }
        bool open = HeaderImpl(label, (flags & TreeNodeFlags_DefaultOpen) != 0, !noPush);
        if (s_last != null && s_last.Kind == Kind.Header)
        {
            var b = (Button)s_last.Root;
            var back = selected ? new UIColor(0.26f, 0.42f, 0.68f, 1f) : (UIColor?)null;
            b.BackColor = back;
        }
        return open;
    }

    public static bool TreeNodeEx(string label, int flags, string fmt, params object?[] args) => TreeNodeEx(label + "##" + CFormat.Format(fmt, args), flags);

    public static void SetNextItemOpen(bool open) { s_nextItemOpen = open; }
    static bool? s_nextItemOpen;

    public static bool IsItemToggledOpen() => s_last != null && s_last.Kind == Kind.Header && s_last.Released;

    // ── text input ──────────────────────────────────────────────────────────

    public static bool InputText(string label, ref string text) => InputTextWithHint(label, "", ref text);

    public static bool InputTextWithHint(string label, string hint, ref string text)
    {
        var slot = Claim(Kind.TextInput, label, s =>
        {
            var box = new TextBox { Expand = true, Placeholder = hint };
            box.TextChanged += t => { if (!s_syncing) { s.Changed = true; s.Extra = t; } };
            return box;
        });
        if (slot == null) return false;
        var tb = (TextBox)slot.Root;
        TrackPress(slot);
        if (slot.Changed)
        {
            slot.Changed = false;
            text = slot.Extra;
            return true;
        }
        if (tb.Text != text && !tb.IsFocused) { s_syncing = true; tb.Text = text; s_syncing = false; }
        return false;
    }

    // ── windows, popups, children, tabs (hosted by the Shell) ───────────────

    /// <summary>Set by the Shell: returns the column of the named sample window (created on first use).</summary>
    public static Func<string, WindowKind, Panel?>? WindowProvider;
    /// <summary>Set by the Shell: whether the named sample tab of the metrics drawer is the active one.</summary>
    public static Func<string, bool>? TabProvider;

    public enum WindowKind { Window, Popup }

    static float? s_nextX, s_nextY, s_nextW, s_nextH;
    public static (float? x, float? y, float? w, float? h) TakeNextWindowPlacement()
    {
        var r = (s_nextX, s_nextY, s_nextW, s_nextH);
        s_nextX = s_nextY = s_nextW = s_nextH = null;
        return r;
    }

    public static void SetNextWindowPos(float x, float y) { s_nextX = x; s_nextY = y; }
    public static void SetNextWindowSize(float w, float h) { s_nextW = w; s_nextH = h; }

    /// <summary>ImGui::Begin: a floating sample window. Always pair with End().</summary>
    public static bool Begin(string title)
    {
        Panel? column = WindowProvider?.Invoke(title, WindowKind.Window);
        if (column == null) { s_hostStack.Push(S); S = new HostState(); return false; }
        PushHost(column);
        return true;
    }

    public static void End() => PopHost();

    /// <summary>ImGui::BeginChild: content flows into the enclosing window (which scrolls).</summary>
    public static bool BeginChild(string id, float w = 0f, float h = 0f) => true;
    public static void EndChild() { }

    static readonly HashSet<string> s_openPopups = new();

    public static void OpenPopup(string id) => s_openPopups.Add(id);
    public static bool IsPopupOpen(string id) => s_openPopups.Contains(id);
    static string? s_currentPopup;

    public static bool BeginPopupModal(string id) => BeginPopup(id);

    public static bool BeginPopup(string id)
    {
        if (!s_openPopups.Contains(id)) { WindowProvider?.Invoke(id, WindowKind.Popup); return false; }
        Panel? column = WindowProvider?.Invoke(id, WindowKind.Popup);
        if (column == null) return false;
        s_currentPopup = id;
        PushHost(column);
        return true;
    }

    public static void EndPopup()
    {
        PopHost();
        s_currentPopup = null;
    }

    public static void CloseCurrentPopup()
    {
        if (s_currentPopup != null) s_openPopups.Remove(s_currentPopup);
    }

    public static bool BeginTabBar(string id) => true;
    public static void EndTabBar() { }

    /// <summary>A sample tab of the metrics drawer (Sample.DrawMetricsTab): true while it is the active tab.</summary>
    public static bool BeginTabItem(string label) => TabProvider?.Invoke(label) ?? false;
    public static void EndTabItem() { }

    /// <summary>ImGui::SetTooltip: the hover text of the last control.</summary>
    public static void SetTooltip(string fmt, params object?[] args) => SetItemTooltip(args.Length == 0 ? fmt : CFormat.Format(fmt, args));
}

static class UISlotExtensions
{
    // Lets "Claim(...).Touch()" read as a statement for controls that return nothing.
    public static void Touch(this object? _) { }
}
