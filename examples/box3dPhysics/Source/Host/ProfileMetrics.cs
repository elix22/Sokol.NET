// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// Left profile panel (I) and bottom metrics drawer (M): ports of Sample::DrawProfile and Sample::DrawMetrics from
// samples/sample.cpp. ImGui tables, ImDrawList bars and the ImPlot frame-time chart become custom-drawn Sokol.GUI
// widgets (NanoVG). Same rows, colors and numbers as the native panels.

using Sokol.GUI;
using GuiVector2 = Sokol.GUI.Vector2;

namespace Box3DSamples;

static class ProfileColors
{
    // Shared by the profile panel and the frame time plot so the two views read alike
    public static readonly UIColor Step = Rgb(230, 230, 230);
    public static readonly UIColor Pairs = Rgb(102, 153, 255);
    public static readonly UIColor Collide = Rgb(255, 140, 51);
    public static readonly UIColor Solve = Rgb(102, 204, 102);
    public static readonly UIColor SolveChild = Rgb(150, 190, 150);
    public static readonly UIColor ConstraintChild = Rgb(110, 200, 190);
    public static readonly UIColor Sensors = Rgb(200, 120, 220);
    public static readonly UIColor Other = Rgb(140, 140, 140);
    public static readonly UIColor Track = Rgb(70, 70, 74);
    public static readonly UIColor Text = Rgb(230, 230, 230);
    public static readonly UIColor Disabled = Rgb(128, 128, 128);
    public static readonly UIColor Back = new UIColor(0.11f, 0.11f, 0.13f, 0.92f);
    public static readonly UIColor RowAlt = new UIColor(1f, 1f, 1f, 0.04f);

    public static UIColor Rgb(int r, int g, int b) => new UIColor(r / 255f, g / 255f, b / 255f, 1f);

    public static UIColor FromHex(b3HexColor hex)
    {
        uint v = (uint)hex;
        return Rgb((int)((v >> 16) & 0xFF), (int)((v >> 8) & 0xFF), (int)(v & 0xFF));
    }
}

static class Paint
{
    public const float Font = 12f;

    public static void Text(Sokol.GUI.Renderer r, float x, float y, string text, UIColor color, TextHAlign align = TextHAlign.Left)
    {
        r.SetFont("sans");
        r.SetFontSize(Font);
        r.SetTextAlign(align, TextVAlign.Top);
        r.SetFillColor(color);
        r.DrawText(x, y, text);
    }

    public static void Rect(Sokol.GUI.Renderer r, float x, float y, float w, float h, UIColor color)
    {
        if (w <= 0f || h <= 0f) return;
        r.SetFillColor(color);
        r.FillRect(new Rect(x, y, w, h));
    }
}

public sealed class ProfilePanel : Widget
{
    public const float Width = 270f;

    const int kRowCount = 22;
    const int kNowWindow = 10;
    const float RowH = 16f;

    readonly float[] _now = new float[kRowCount];
    readonly float[] _avg = new float[kRowCount];
    readonly float[] _max = new float[kRowCount];
    Sample? _sample;
    float _hertz = 60f;
    Rect _resetRect;
    readonly Rect[] _barRects = new Rect[kRowCount];

    struct RowDef
    {
        public string name;
        public int indent;
        public UIColor color;
        public RowDef(string n, int i, UIColor c) { name = n; indent = i; color = c; }
    }

    static readonly RowDef[] s_rows =
    {
        new("step", 0, ProfileColors.Step),
        new("pairs", 0, ProfileColors.Pairs),
        new("collide", 0, ProfileColors.Collide),
        new("solve", 0, ProfileColors.Solve),
        new("setup", 1, ProfileColors.SolveChild),
        new("constraints", 1, ProfileColors.SolveChild),
        new("prepare", 2, ProfileColors.ConstraintChild),
        new("velocities", 2, ProfileColors.ConstraintChild),
        new("warm start", 2, ProfileColors.ConstraintChild),
        new("bias", 2, ProfileColors.ConstraintChild),
        new("positions", 2, ProfileColors.ConstraintChild),
        new("relax", 2, ProfileColors.ConstraintChild),
        new("restitution", 2, ProfileColors.ConstraintChild),
        new("store", 2, ProfileColors.ConstraintChild),
        new("split", 2, ProfileColors.ConstraintChild),
        new("transforms", 1, ProfileColors.SolveChild),
        new("joint events", 1, ProfileColors.SolveChild),
        new("hit events", 1, ProfileColors.SolveChild),
        new("refit BVH", 1, ProfileColors.SolveChild),
        new("sleep", 1, ProfileColors.SolveChild),
        new("bullets", 1, ProfileColors.SolveChild),
        new("sensors", 0, ProfileColors.Sensors),
    };

    static float Field(in b3Profile p, int row) => row switch
    {
        0 => p.step,
        1 => p.pairs,
        2 => p.collide,
        3 => p.solve,
        4 => p.solverSetup,
        5 => p.constraints,
        6 => p.prepareConstraints,
        7 => p.integrateVelocities,
        8 => p.warmStart,
        9 => p.solveImpulses,
        10 => p.integratePositions,
        11 => p.relaxImpulses,
        12 => p.restitution,
        13 => p.storeImpulses,
        14 => p.splitIslands,
        15 => p.transforms,
        16 => p.jointEvents,
        17 => p.hitEvents,
        18 => p.refit,
        19 => p.sleepIslands,
        20 => p.bullets,
        _ => p.sensors,
    };

    public void Update(Sample sample)
    {
        _sample = sample;
        _hertz = sample.m_context.hertz;
        int count = sample.m_profileWriteIndex - sample.m_profileReadIndex;
        int cap = Sample.m_profileCapacity;
        int nWin = count < kNowWindow ? count : kNowWindow;
        for (int r = 0; r < kRowCount; ++r)
        {
            float total = 0f, mx = 0f, recent = 0f;
            for (int i = 0; i < count; ++i)
            {
                float v = Field(sample.m_profiles[(sample.m_profileReadIndex + i) & (cap - 1)], r);
                total += v;
                if (v > mx) mx = v;
                if (i >= count - nWin) recent += v;
            }
            _avg[r] = count > 0 ? total / count : 0f;
            _max[r] = mx;
            _now[r] = nWin > 0 ? recent / nWin : 0f;
        }
    }

    public override GuiVector2 PreferredSize(Sokol.GUI.Renderer renderer) => FixedSize ?? new GuiVector2(Width, 420);

    public override bool OnMouseDown(MouseEvent e) => true;

    public override bool OnMouseUp(MouseEvent e)
    {
        if (_resetRect.Contains(e.LocalPosition)) _sample?.ResetProfile();
        return true;
    }

    public override bool OnMouseMove(MouseEvent e)
    {
        Tooltip = null;
        for (int r = 0; r < kRowCount; ++r)
        {
            if (!_barRects[r].Contains(e.LocalPosition)) continue;
            float stepNow = MathF.Max(_now[0], 0.001f);
            bool isBudget = r == 0 && _hertz > 0f;
            float reference = isBudget ? 1000f / _hertz : stepNow;
            Tooltip = isBudget
                ? CFormat.Format("%.0f%% of %.1f ms frame", 100f * _now[r] / reference, reference)
                : CFormat.Format("%.0f%% of step", 100f * _now[r] / reference);
        }
        return true;
    }

    public override void Draw(Sokol.GUI.Renderer r)
    {
        if (!Visible) return;
        float w = Bounds.Width, h = Bounds.Height;
        r.SetFillColor(ProfileColors.Back);
        r.FillRoundedRect(new Rect(0, 0, w, h), new CornerRadius(6));

        float pad = 8f;
        float y = pad;

        // Reset button + "step" readout
        _resetRect = new Rect(pad, y, 48, 20);
        r.SetFillColor(new UIColor(0.25f, 0.27f, 0.32f, 1f));
        r.FillRoundedRect(_resetRect, new CornerRadius(3));
        Paint.Text(r, pad + 24, y + 3, "Reset", ProfileColors.Text, TextHAlign.Center);
        Paint.Text(r, pad + 56, y + 3, CFormat.Format(" step %.2f ms", _now[0]), ProfileColors.Text);
        y += 26f;

        // Flame strip: step subdivided by top-level children.
        float stepNowAll = MathF.Max(_now[0], 0.001f);
        {
            float avail = w - 2 * pad;
            float barH = 18f;
            float x = pad;
            float other = MathF.Max(stepNowAll - _now[1] - _now[2] - _now[3] - _now[21], 0f);
            void Seg(float t, UIColor c)
            {
                float sw = avail * (t / stepNowAll);
                if (sw > 0f) { Paint.Rect(r, x, y, sw, barH, c); x += sw; }
            }
            Seg(_now[1], ProfileColors.Pairs);
            Seg(_now[2], ProfileColors.Collide);
            Seg(_now[3], ProfileColors.Solve);
            Seg(_now[21], ProfileColors.Sensors);
            Seg(other, ProfileColors.Other);
            y += barH + 6f;
        }

        // table: section | now | avg | max | %
        float colSection = pad, colNow = pad + 96f, colAvg = colNow + 40f, colMax = colAvg + 40f, colBar = colMax + 44f;
        float barW = MathF.Max(10f, w - pad - colBar);
        Paint.Text(r, colSection, y, "section", ProfileColors.Disabled);
        Paint.Text(r, colNow + 34, y, "now", ProfileColors.Disabled, TextHAlign.Right);
        Paint.Text(r, colAvg + 34, y, "avg", ProfileColors.Disabled, TextHAlign.Right);
        Paint.Text(r, colMax + 34, y, "max", ProfileColors.Disabled, TextHAlign.Right);
        Paint.Text(r, colBar, y, "%", ProfileColors.Disabled);
        y += RowH;

        for (int row = 0; row < kRowCount; ++row)
        {
            if (y + RowH > h) break;
            var d = s_rows[row];
            if ((row & 1) == 1) Paint.Rect(r, pad - 4, y - 1, w - 2 * pad + 8, RowH, ProfileColors.RowAlt);
            Paint.Text(r, colSection + d.indent * 9f, y, d.name, d.color);

            // Dim rows that would print as zero so the costly sections stand out
            UIColor vc = _avg[row] < 0.005f ? ProfileColors.Disabled : ProfileColors.Text;
            Paint.Text(r, colNow + 34, y, CFormat.Format("%6.2f", _now[row]), vc, TextHAlign.Right);
            Paint.Text(r, colAvg + 34, y, CFormat.Format("%6.2f", _avg[row]), vc, TextHAlign.Right);
            Paint.Text(r, colMax + 34, y, CFormat.Format("%6.2f", _max[row]), vc, TextHAlign.Right);

            // The step itself is measured against the frame budget to show headroom
            bool isBudget = row == 0 && _hertz > 0f;
            float reference = isBudget ? 1000f / _hertz : stepNowAll;
            float frac = Math.Clamp(_now[row] / reference, 0f, 1f);
            float bh = RowH - 4f;
            _barRects[row] = new Rect(colBar, y + 1, barW, bh);
            Paint.Rect(r, colBar, y + 1, barW, bh, ProfileColors.Track);
            Paint.Rect(r, colBar, y + 1, frac * barW, bh, d.color);
            y += RowH;
        }
    }
}

public sealed class MetricsDrawer : Widget
{
    public const float Height = 230f;

    static readonly string[] s_tabs = { "Frame Time", "Counters", "Renderer" };
    int _tab;
    readonly Rect[] _tabRects = new Rect[3];
    Sample? _sample;

    // Sample tabs (Sample.DrawMetricsTab, e.g. the Replay viewer's Timeline): built with the UI facade into this column.
    readonly List<string> _sampleTabs = new();
    readonly List<string> _seenTabs = new();
    readonly List<Rect> _sampleTabRects = new();
    string? _activeSampleTab;
    readonly Panel _sampleColumn = new Panel { Layout = new BoxLayout(Orientation.Vertical, Alignment.Stretch, 3f) };
    readonly ScrollView _sampleScroll;

    public MetricsDrawer()
    {
        _sampleScroll = new ScrollView { Content = _sampleColumn, CanScrollHorizontal = false, Visible = false };
        AddChild(_sampleScroll);
    }

    /// <summary>UI.BeginTabItem from Sample.DrawMetricsTab: registers the tab; true while it is the active one.</summary>
    public bool SampleTab(string label)
    {
        if (!_seenTabs.Contains(label)) _seenTabs.Add(label);
        return _activeSampleTab == label;
    }

    const int Cap = Sample.m_profileCapacity;
    readonly float[] _step = new float[Cap], _pairs = new float[Cap], _collide = new float[Cap], _solve = new float[Cap], _sensors = new float[Cap];
    int _count;
    float _maxValue;
    b3Counters _counters;
    b3Capacity _capacity;
    RenderStats _stats;
    float _smoothedFrameMs, _smoothedCpuMs;

    public void Reset()
    {
        _smoothedFrameMs = 0f;
        _smoothedCpuMs = 0f;
    }

    public void Update(Sample sample)
    {
        _sample = sample;
        bool hasProfile = sample.HasProfile();
        if (!hasProfile && _tab == 0) _tab = 1;

        _count = sample.m_profileWriteIndex - sample.m_profileReadIndex;
        _maxValue = 0f;
        for (int i = 0; i < _count; ++i)
        {
            int index = (sample.m_profileReadIndex + i) & (Cap - 1);
            ref b3Profile p = ref sample.m_profiles[index];
            _step[i] = p.step;
            _pairs[i] = p.pairs;
            _collide[i] = p.collide;
            _solve[i] = p.solve;
            _sensors[i] = p.sensors;
            _maxValue = MathF.Max(_step[i], _maxValue);
        }

        b3WorldId worldId = sample.GetMetricsWorldId();
        if (B3_IS_NON_NULL(worldId) && b3World_IsValid(worldId))
        {
            _counters = b3World_GetCounters(worldId);
            _capacity = b3World_GetMaxCapacity(worldId);
        }
        _stats = GetRenderStats();

        _seenTabs.Clear();
        UI.PushHost(_sampleColumn);
        try
        {
            sample.DrawMetricsTab();
        }
        catch (Exception ex)
        {
            Automation.ReportException(ex, "DrawMetricsTab");
        }
        UI.PopHost();
        _sampleTabs.Clear();
        _sampleTabs.AddRange(_seenTabs);
        if (_activeSampleTab != null && !_sampleTabs.Contains(_activeSampleTab)) _activeSampleTab = null;
        _sampleScroll.Visible = _activeSampleTab != null;
        _sampleScroll.Position = new GuiVector2(8, 32);
        _sampleScroll.FixedSize = new GuiVector2(MathF.Max(10f, Bounds.Width - 16f), MathF.Max(10f, Bounds.Height - 40f));

        float frameMs = (float)(sapp_frame_duration() * 1000.0);
        _smoothedFrameMs = (_smoothedFrameMs <= 0f) ? frameMs : _smoothedFrameMs * 0.9f + frameMs * 0.1f;
        _smoothedCpuMs = (_smoothedCpuMs <= 0f) ? _stats.frameTimeMs : _smoothedCpuMs * 0.9f + _stats.frameTimeMs * 0.1f;
    }

    public override GuiVector2 PreferredSize(Sokol.GUI.Renderer renderer) => FixedSize ?? new GuiVector2(400, Height);

    public override bool OnMouseDown(MouseEvent e) => true;

    public override bool OnMouseUp(MouseEvent e)
    {
        for (int i = 0; i < _tabRects.Length; ++i)
        {
            if (_tabRects[i].Contains(e.LocalPosition) && (i != 0 || _sample == null || _sample.HasProfile())) { _tab = i; _activeSampleTab = null; }
        }
        for (int i = 0; i < _sampleTabRects.Count && i < _sampleTabs.Count; ++i)
        {
            if (_sampleTabRects[i].Contains(e.LocalPosition)) _activeSampleTab = _sampleTabs[i];
        }
        return true;
    }

    public override void Draw(Sokol.GUI.Renderer r)
    {
        if (!Visible || _sample == null) return;
        float w = Bounds.Width, h = Bounds.Height;
        r.SetFillColor(ProfileColors.Back);
        r.FillRoundedRect(new Rect(0, 0, w, h), new CornerRadius(6));

        // tab bar
        float x = 8f;
        for (int i = 0; i < s_tabs.Length; ++i)
        {
            if (i == 0 && !_sample.HasProfile()) { _tabRects[i] = default; continue; }
            r.SetFont("sans");
            r.SetFontSize(Paint.Font);
            float tw = r.MeasureText(s_tabs[i]) + 16f;
            _tabRects[i] = new Rect(x, 6, tw, 20);
            r.SetFillColor(i == _tab && _activeSampleTab == null ? new UIColor(0.26f, 0.42f, 0.68f, 1f) : new UIColor(0.2f, 0.22f, 0.26f, 1f));
            r.FillRoundedRect(_tabRects[i], new CornerRadius(3));
            Paint.Text(r, x + tw * 0.5f, 9, s_tabs[i], ProfileColors.Text, TextHAlign.Center);
            x += tw + 4f;
        }
        _sampleTabRects.Clear();
        foreach (string label in _sampleTabs)
        {
            float tw = r.MeasureText(label) + 16f;
            var rect = new Rect(x, 6, tw, 20);
            _sampleTabRects.Add(rect);
            r.SetFillColor(label == _activeSampleTab ? new UIColor(0.26f, 0.42f, 0.68f, 1f) : new UIColor(0.2f, 0.22f, 0.26f, 1f));
            r.FillRoundedRect(rect, new CornerRadius(3));
            Paint.Text(r, x + tw * 0.5f, 9, label, ProfileColors.Text, TextHAlign.Center);
            x += tw + 4f;
        }

        if (_activeSampleTab != null)
        {
            base.Draw(r);
            return;
        }

        var area = new Rect(8, 32, w - 16, h - 40);
        switch (_tab)
        {
            case 0: DrawFrameTime(r, area); break;
            case 1: DrawCounters(r, area); break;
            default: DrawRenderer(r, area); break;
        }
    }

    void DrawFrameTime(Sokol.GUI.Renderer r, Rect a)
    {
        Paint.Rect(r, a.X, a.Y, a.Width, a.Height, new UIColor(0.07f, 0.07f, 0.09f, 1f));
        float yMax = MathF.Max(_maxValue, 1f) * 1.05f;
        float xSpan = Cap / 60f;
        float left = a.X + 34f, bottom = a.Y + a.Height - 14f, top = a.Y + 4f, right = a.X + a.Width - 6f;
        float pw = right - left, ph = bottom - top;

        // grid: every half second, and the value axis in ms
        for (float t = 0f; t <= xSpan + 0.001f; t += 0.5f)
        {
            float gx = left + pw * (t / xSpan);
            Paint.Rect(r, gx, top, 1f, ph, new UIColor(1f, 1f, 1f, MathF.Abs(t % 5f) < 0.01f ? 0.12f : 0.06f));
            if (MathF.Abs(t % 1f) < 0.01f) Paint.Text(r, gx, bottom + 1f, CFormat.Format("%.0f", t), ProfileColors.Disabled, TextHAlign.Center);
        }
        for (int i = 0; i <= 4; ++i)
        {
            float v = yMax * i / 4f;
            float gy = bottom - ph * i / 4f;
            Paint.Rect(r, left, gy, pw, 1f, new UIColor(1f, 1f, 1f, 0.06f));
            Paint.Text(r, left - 4f, gy - 6f, CFormat.Format("%.1f", v), ProfileColors.Disabled, TextHAlign.Right);
        }
        Paint.Text(r, a.X + 2f, top, "ms", ProfileColors.Disabled);

        void Line(float[] values, UIColor c)
        {
            if (_count < 2) return;
            r.BeginPath();
            for (int i = 0; i < _count; ++i)
            {
                float px = left + pw * ((i / 60f) / xSpan);
                float py = bottom - ph * Math.Clamp(values[i] / yMax, 0f, 1f);
                if (i == 0) r.MoveTo(px, py); else r.LineTo(px, py);
            }
            r.SetStrokeColor(c);
            r.SetStrokeWidth(1.5f);
            r.Stroke();
        }
        Line(_step, ProfileColors.Step);
        Line(_pairs, ProfileColors.Pairs);
        Line(_collide, ProfileColors.Collide);
        Line(_solve, ProfileColors.Solve);
        Line(_sensors, ProfileColors.Sensors);

        // legend
        float lx = right - 300f;
        (string n, UIColor c)[] legend = { ("step", ProfileColors.Step), ("pairs", ProfileColors.Pairs), ("collide", ProfileColors.Collide), ("solve", ProfileColors.Solve), ("sensors", ProfileColors.Sensors) };
        foreach (var (n, c) in legend)
        {
            Paint.Rect(r, lx, top + 4f, 10f, 3f, c);
            Paint.Text(r, lx + 14f, top - 2f, n, ProfileColors.Text);
            lx += 60f;
        }
    }

    void DrawCounters(Sokol.GUI.Renderer r, Rect a)
    {
        ref b3Counters s = ref _counters;
        ref b3Capacity c = ref _capacity;
        float line = 15f;
        float colW = MathF.Max(130f, a.Width / 4f);

        float x = a.X, y = a.Y;
        void T(string text, UIColor? color = null) { Paint.Text(r, x, y, text, color ?? ProfileColors.Text); y += line; }

        T(CFormat.Format("bodies   %d / %d", s.bodyCount, c.staticBodyCount + c.dynamicBodyCount));
        T(CFormat.Format("shapes   %d / %d", s.shapeCount, c.staticShapeCount + c.dynamicShapeCount));
        T(CFormat.Format("contacts %d / %d", s.contactCount, c.contactCount));
        T(CFormat.Format("joints   %d", s.jointCount));
        T(CFormat.Format("islands  %d", s.islandCount));
        T(CFormat.Format("tasks    %d / %d", s.enqueueCount, s.taskCount));

        x += colW; y = a.Y;
        T(CFormat.Format("static tree  %d", s.staticTreeHeight));
        T(CFormat.Format("movable tree %d", s.treeHeight));
        T(CFormat.Format("world %d K", (long)(s.byteCount / 1024)));
        T(CFormat.Format("stack %d K", s.stackUsed / 1024));
        T(CFormat.Format("arena %d K", s.arenaCapacity / 1024));

        x += colW; y = a.Y;
        T(CFormat.Format("sat %d / %d", s.satCallCount, s.satCacheHitCount));
        T(CFormat.Format("toi %d / %d / %d", s.distanceIterations, s.pushBackIterations, s.rootIterations));
        T("manifolds per pair", ProfileColors.Disabled);
        {
            int bucketCount = B3_MAX_MANIFOLDS;
            int maxManifolds = 0;
            for (int i = 0; i < bucketCount; ++i) maxManifolds = Math.Max(maxManifolds, s.manifoldCounts[i]);
            Bars(r, x, y, colW - 10f, 4f * 14f, bucketCount, i => s_manifold(ref _counters, i), _ => ProfileColors.Pairs, maxManifolds);
        }

        x += colW; y = a.Y;
        {
            const int colorCount = 24;
            const int overflowIndex = colorCount - 1;
            int totalCount = 0, maxCount = 0;
            for (int i = 0; i < colorCount; ++i)
            {
                totalCount += s.colorCounts[i];
                if (i != overflowIndex) maxCount = Math.Max(maxCount, s.colorCounts[i]);
            }
            int overflowCount = s.colorCounts[overflowIndex];
            T(CFormat.Format("%d constraints across %d colors", totalCount, overflowIndex));
            float bw = a.X + a.Width - x;
            Bars(r, x, y, bw, 5f * 14f, overflowIndex, i => s_color(ref _counters, i), i => ProfileColors.FromHex(b3GetGraphColor(i)), maxCount);
            y += 5f * 14f + 6f;

            float half = 0.5f * (bw - 6f);
            float overflowFrac = totalCount > 0 ? (float)overflowCount / totalCount : 0f;
            Progress(r, x, y, half, overflowFrac, CFormat.Format("overflow %d", overflowCount), ProfileColors.Rgb(220, 60, 60));
            float recycledFrac = s.awakeContactCount > 0 ? Math.Clamp((float)s.recycledContactCount / s.awakeContactCount, 0f, 1f) : 0f;
            Progress(r, x + half + 6f, y, half, recycledFrac, CFormat.Format("recycled %d / %d", s.recycledContactCount, s.awakeContactCount), ProfileColors.Pairs);
        }
    }

    static int s_manifold(ref b3Counters c, int i) => c.manifoldCounts[i];
    static int s_color(ref b3Counters c, int i) => c.colorCounts[i];

    static void Bars(Sokol.GUI.Renderer r, float x, float y, float w, float h, int count, Func<int, int> value, Func<int, UIColor> color, int scaleMax)
    {
        float slot = w / count;
        float gap = MathF.Min(2f, 0.25f * slot);
        float invMax = scaleMax > 0 ? 1f / scaleMax : 0f;
        for (int i = 0; i < count; ++i)
        {
            float x0 = x + i * slot;
            Paint.Rect(r, x0, y, slot - gap, h, ProfileColors.Track);
            int v = value(i);
            if (v > 0)
            {
                float bh = MathF.Max(Math.Clamp(v * invMax, 0f, 1f) * h, 1f);
                Paint.Rect(r, x0, y + h - bh, slot - gap, bh, color(i));
            }
        }
    }

    static void Progress(Sokol.GUI.Renderer r, float x, float y, float w, float frac, string text, UIColor color)
    {
        Paint.Rect(r, x, y, w, 18f, ProfileColors.Track);
        Paint.Rect(r, x, y, frac * w, 18f, color);
        Paint.Text(r, x + 0.5f * w, y + 3f, text, ProfileColors.Text, TextHAlign.Center);
    }

    void DrawRenderer(Sokol.GUI.Renderer r, Rect a)
    {
        ref RenderStats st = ref _stats;
        float fps = _smoothedFrameMs > 0f ? 1000f / _smoothedFrameMs : 0f;
        string backend = sg_query_backend() switch
        {
            sg_backend.SG_BACKEND_D3D11 => "D3D11",
            sg_backend.SG_BACKEND_METAL_MACOS => "Metal",
            sg_backend.SG_BACKEND_METAL_IOS => "Metal",
            sg_backend.SG_BACKEND_GLCORE => "GLCORE",
            sg_backend.SG_BACKEND_GLES3 => "GLES3",
            sg_backend.SG_BACKEND_WGPU => "WGPU",
            _ => "?",
        };
        float x = a.X, y = a.Y, line = 16f;
        Paint.Text(r, x, y, CFormat.Format("%s   %.2f ms  (%.0f FPS)   CPU %.2f ms", backend, _smoothedFrameMs, fps, _smoothedCpuMs), ProfileColors.Text); y += line;
        Paint.Text(r, x, y, CFormat.Format("draw calls %d  (approx)", st.drawCallCount), ProfileColors.Text); y += line + 4f;
        Paint.Rect(r, x, y, a.Width, 1f, new UIColor(1f, 1f, 1f, 0.15f)); y += 5f;
        Paint.Text(r, x, y, CFormat.Format("opaque   cubes %d  spheres %d  capsules %d  geom %d (%d spans)", st.cubeCount, st.sphereCount, st.capsuleCount, st.geomInstanceCount, st.geomSpanCount), ProfileColors.Text); y += line;
        Paint.Text(r, x, y, CFormat.Format("transp.  cubes %d  spheres %d  capsules %d  geom %d", st.cubeCountXp, st.sphereCountXp, st.capsuleCountXp, st.geomInstanceCountXp), ProfileColors.Text); y += line;
        Paint.Text(r, x, y, CFormat.Format("overlays lines %d  points %d", st.lineCount, st.pointCount), ProfileColors.Text);
    }
}

public static class ReplayFiles
{
    /// <summary>
    /// Replay > Open: the system's file picker (FilePicker plugin: macOS / iOS / Android / Windows / Linux). The picked
    /// recording may live in a cloud provider, so it is read on a worker, copied into the app's data folder, and the
    /// replay viewer opens that copy. Where there is no picker (web) the list of local recordings shows instead.
    /// </summary>
    public static void OpenPicker(SampleContext context)
    {
        if (!FilePicker.Supported || !FilePicker.Open(new[] { "b3rec" }, r =>
            {
                if (r.Status != FilePickerStatus.Picked || r.Handle == null) return;
                string handle = r.Handle;
                string name = string.IsNullOrEmpty(r.Name) ? "picked.b3rec" : System.IO.Path.GetFileName(r.Name);
                System.Threading.Tasks.Task.Run(() =>
                {
                    byte[]? bytes = FilePicker.Read(handle);
                    SampleHost.RunOnMainThread(() =>
                    {
                        if (bytes == null) { SampleHost.Log($"could not read {name}"); return; }
                        string path = System.IO.Path.Combine(SampleContext.DataFolder, name);
                        try { System.IO.File.WriteAllBytes(path, bytes); }
                        catch (Exception ex) { SampleHost.Log($"could not copy {name}: {ex.Message}"); return; }
                        context.replayFile = path;
                        if (SampleRegistry.ReplayIndex >= 0) SampleHost.SelectSample(context, SampleRegistry.ReplayIndex, false);
                    });
                });
            }))
        {
            Shell.OpenReplayPicker();
        }
    }

    /// <summary>Recording > Export: saves the last recording wherever the user picks (Files, Drive, a USB stick ...).</summary>
    public static void Export(SampleContext context)
    {
        string path = context.savedRecordingFile;
        if (path.Length == 0 || !FilePicker.Supported) return;
        byte[] bytes;
        try { bytes = System.IO.File.ReadAllBytes(path); }
        catch (Exception ex) { SampleHost.Log($"could not read {path}: {ex.Message}"); return; }
        FilePicker.Save(System.IO.Path.GetFileName(path), bytes, new[] { "b3rec" }, r =>
        {
            if (r.Status == FilePickerStatus.Failed) SampleHost.Log("export failed");
        });
    }
}
