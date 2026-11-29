using System;
using System.Collections.Generic;

namespace Sokol.GUI;

/// <summary>A single menu item (button, separator, or sub-menu header).</summary>
public sealed class MenuItem
{
    public string        Label     { get; set; } = string.Empty;
    /// <summary>Optional icon identifier for custom-rendered menu glyphs (e.g. "cube").</summary>
    public string?       IconId    { get; set; }
    public string?       Shortcut  { get; set; }
    public bool          IsSep     { get; set; }
    public bool          Enabled   { get; set; } = true;
    /// <summary>Drawn with a check mark: <see cref="Checked"/>'s answer when set, else the value given.</summary>
    public bool          IsChecked { get => Checked?.Invoke() ?? _isChecked; set => _isChecked = value; }
    private bool _isChecked;
    /// <summary>Asked each time the item is drawn (a state that changes elsewhere: a panel shown or closed).</summary>
    public Func<bool>?   Checked   { get; set; }
    public Action?       OnClick   { get; set; }
    /// <summary>Non-null → this item opens a sub-menu.</summary>
    public List<MenuItem>? SubItems { get; set; }
    /// <summary>Called once when the sub-menu is about to be shown (populate SubItems here).</summary>
    public Action?         OnOpen   { get; set; }
}

/// <summary>
/// A menu row (or menu-bar header) as it was last drawn, in screen space. Lets UI automation find a
/// menu item by its label path ("File/New Scene", "3D Object/Box") and click it with real input.
/// </summary>
public readonly record struct DrawnMenuItem(string Path, Rect ScreenRect, bool Enabled, bool HasSubItems, bool Checked = false);

/// <summary>
/// Horizontal menu bar with drop-down menus.
/// Each top-level entry is a string that opens a list of <see cref="MenuItem"/>s.
/// </summary>
public class MenuBar : Widget
{
    public sealed class MenuEntry
    {
        public string           Header  { get; set; } = string.Empty;
        public List<MenuItem>   Items   { get; }      = [];
    }

    private readonly List<MenuEntry> _menus   = [];
    private int        _openIdx        = -1;   // index of open top-level menu
    private int        _hoveredIdx     = -1;  // hovered top-level entry
    private int        _openSubItemIdx = -1;  // index (in items list) of item with open sub-menu
    private int        _subHoveredIdx  = -1;  // index of hovered item within the sub-menu

    public const float DefaultHeight = 26f;

    public IReadOnlyList<MenuEntry> Menus => _menus;

    // Headers (rebuilt by Draw) followed by the open drop-down's rows (appended by DrawPopupOverlay).
    private readonly List<DrawnMenuItem> _drawn = [];
    private int _drawnHeaders;   // DrawPopupOverlay may run more than once per frame: rows restart after the headers
    /// <summary>Headers and open drop-down rows as last drawn (see <see cref="DrawnMenuItem"/>).</summary>
    public IReadOnlyList<DrawnMenuItem> DrawnItems => _drawn;

    public Font?  Font     { get; set; }
    public float  FontSize { get; set; } = 0f;

    /// <summary>Toggle items (those with <see cref="MenuItem.Checked"/>) draw a check box at the left - empty when
    /// off, ticked when on - instead of a tick at the right only when on, so a toggle reads as one when it is off.</summary>
    public bool   ShowCheckBoxes { get; set; }

    private const float CheckGutter = 22f;

    // ─── API ─────────────────────────────────────────────────────────────────
    public MenuEntry AddMenu(string header)
    {
        var entry = new MenuEntry { Header = header };
        _menus.Add(entry);
        return entry;
    }

    // ─── PreferredSize ────────────────────────────────────────────────────────
    public override Vector2 PreferredSize(Renderer renderer)
        => FixedSize ?? new Vector2(Bounds.Width, DefaultHeight);

    // ─── Draw ────────────────────────────────────────────────────────────────
    public override void Draw(Renderer renderer)
    {
        if (!Visible) return;

        var   theme = ThemeManager.Current;
        float w = Bounds.Width, h = Bounds.Height;

        renderer.FillRect(new Rect(0, 0, w, h), theme.SurfaceVariant);
        renderer.DrawLine(0, h, w, h, 1f, theme.BorderColor);

        ApplyFont(renderer, theme);

        bool rtl = ResolvedFlowDirection == FlowDirection.RightToLeft;
        // Measure total width for RTL start position
        float totalMenuW = 0;
        for (int i = 0; i < _menus.Count; i++)
            totalMenuW += renderer.MeasureText(_menus[i].Header) + 16f + 2f;

        float x = rtl ? (w - 4f - totalMenuW) : 4f;
        _drawn.Clear();
        _drawnHeaders = 0;
        var sp = ScreenPosition;
        for (int i = 0; i < _menus.Count; i++)
        {
            string header = _menus[i].Header;
            float  tw     = renderer.MeasureText(header);
            float  iw     = tw + 16f;
            var    itemR  = new Rect(x, 2f, iw, h - 4f);
            _drawn.Add(new DrawnMenuItem(header, new Rect(sp.X + x, sp.Y, iw, h), true, true));
            _drawnHeaders = _drawn.Count;

            bool open = i == _openIdx;
            bool hov  = i == _hoveredIdx;

            if (open)
                renderer.FillRoundedRect(itemR, 3f, theme.AccentColor);
            else if (hov)
                renderer.FillRoundedRect(itemR, 3f, theme.ButtonHoverColor.WithAlpha(0.4f));

            var textC = open ? UIColor.White : theme.TextColor;
            renderer.SetTextAlign(TextHAlign.Center);
            renderer.DrawText(x + iw * 0.5f, h * 0.5f, header, textC);

            x += iw + 2f;
        }
    }

    // ─── Drop-down geometry ──────────────────────────────────────────────────
    // A drop-down (and its sub-menu) taller than the space below the bar shows a scroll bar: the mouse wheel, a drag
    // of the list (touch) or of the bar scrolls it, and in such a list an item is chosen on release without a drag.
    // A list that fits behaves as before (chosen on press).
    private const float RowH = 26f, SepH = 8f, ScrollBarW = 8f;
    private float   _scrollY, _subScrollY;
    private int     _pressPanel;               // 0: none, 1: drop-down, 2: sub-menu - a press held in a scrollable list
    private bool    _pressOnBar, _pressDragged;
    private Vector2 _pressPos;
    private float   _pressScroll;

    private readonly struct DropPanel
    {
        public readonly List<MenuItem> Items;
        public readonly Rect  Rect;    // visible area (includes the scroll bar)
        public readonly float RowsW;   // width of the rows (the scroll bar is to their right)
        public readonly float FullH;   // height of all rows
        public DropPanel(List<MenuItem> items, Rect rect, float rowsW, float fullH)
        { Items = items; Rect = rect; RowsW = rowsW; FullH = fullH; }
        public bool  Scrolls   => FullH > Rect.Height + 0.5f;
        public float MaxScroll => MathF.Max(0f, FullH - Rect.Height);
    }

    /// <summary>The lowest local y a drop-down may reach: the screen's bottom edge, less a margin.</summary>
    private float DropBottom()
    {
        float sh = Screen.Instance?.LogicalHeight ?? 0f;
        return sh > 0f ? sh - ScreenPosition.Y - 4f : float.MaxValue;
    }

    private DropPanel MainPanel(Renderer renderer)
    {
        var   items = _menus[_openIdx].Items;
        float rowsW = CalcDropWidth(items, renderer, ThemeManager.Current);
        float fullH = CalcDropHeight(items, RowH, SepH);
        float top   = Bounds.Height;
        float visH  = MathF.Min(fullH, MathF.Max(RowH, DropBottom() - top));
        float w     = rowsW + (fullH > visH + 0.5f ? ScrollBarW : 0f);
        _scrollY = Math.Clamp(_scrollY, 0f, MathF.Max(0f, fullH - visH));
        return new DropPanel(items, new Rect(MenuHeaderX(_openIdx, renderer), top, w, visH), rowsW, fullH);
    }

    /// <summary>The open sub-menu: level with its row, moved up as far as it must to fit, scrolling if still too tall.</summary>
    private DropPanel? SubPanel(in DropPanel main, Renderer renderer)
    {
        if (_openSubItemIdx < 0 || _openSubItemIdx >= main.Items.Count) return null;
        var parent = main.Items[_openSubItemIdx];
        if (parent.SubItems == null) return null;
        float rowY   = main.Rect.Y - _scrollY + RowTop(main.Items, _openSubItemIdx);
        float rowsW  = CalcDropWidth(parent.SubItems, renderer, ThemeManager.Current);
        float fullH  = CalcDropHeight(parent.SubItems, RowH, SepH);
        float top    = Bounds.Height, bottom = DropBottom();
        float visH   = MathF.Min(fullH, MathF.Max(RowH, bottom - top));
        float y      = MathF.Max(top, MathF.Min(rowY, bottom - visH));
        float w      = rowsW + (fullH > visH + 0.5f ? ScrollBarW : 0f);
        _subScrollY = Math.Clamp(_subScrollY, 0f, MathF.Max(0f, fullH - visH));
        return new DropPanel(parent.SubItems, new Rect(main.Rect.Right, y, w, visH), rowsW, fullH);
    }

    private static float RowTop(List<MenuItem> items, int index)
    {
        float y = 0f;
        for (int i = 0; i < index; i++) y += items[i].IsSep ? SepH : RowH;
        return y;
    }

    /// <summary>The row of <paramref name="p"/> at <paramref name="local"/>; -1 outside it or on its scroll bar.</summary>
    private static int RowAt(in DropPanel p, float scroll, Vector2 local)
    {
        if (!p.Rect.Contains(local) || local.X >= p.Rect.X + p.RowsW) return -1;
        float y = p.Rect.Y - scroll;
        for (int i = 0; i < p.Items.Count; i++)
        {
            float h = p.Items[i].IsSep ? SepH : RowH;
            if (local.Y >= y && local.Y < y + h) return i;
            y += h;
        }
        return -1;
    }

    /// <summary>Renders the open drop-down menu as a popup overlay.</summary>
    public override void DrawPopupOverlay(Renderer renderer)
    {
        if (_openIdx < 0 || _openIdx >= _menus.Count) return;
        var theme = ThemeManager.Current;
        _drawn.RemoveRange(_drawnHeaders, _drawn.Count - _drawnHeaders);
        ApplyFont(renderer, theme);
        var main = MainPanel(renderer);
        DrawPanel(renderer, theme, main, _scrollY, _menus[_openIdx].Header + "/", _openSubItemIdx, -1, true);
        var sub = SubPanel(main, renderer);
        if (sub.HasValue)
            DrawPanel(renderer, theme, sub.Value, _subScrollY,
                _menus[_openIdx].Header + "/" + main.Items[_openSubItemIdx].Label + "/", -1, _subHoveredIdx, false);
    }

    private void DrawPanel(Renderer renderer, Theme theme, in DropPanel p, float scroll, string pathPrefix,
                           int openRow, int hoverRow, bool isMain)
    {
        var r  = p.Rect;
        var sp = ScreenPosition;
        renderer.DrawDropShadow(r, 4f, new Vector2(2f, 3f), 8f, new UIColor(0f, 0f, 0f, 0.25f));
        renderer.FillRoundedRect(r, 4f, theme.SurfaceVariant);
        renderer.StrokeRoundedRect(r, 4f, 1f, theme.BorderColor);

        renderer.Save();
        renderer.IntersectClip(r);
        float gutter = Gutter(p.Items);
        float w      = p.RowsW;
        float y      = r.Y - scroll;
        var   mouse  = new Vector2(_lastMousePos.X, _lastMousePos.Y);
        for (int i = 0; i < p.Items.Count; i++)
        {
            var   item = p.Items[i];
            float h    = item.IsSep ? SepH : RowH;
            if (y + h <= r.Y || y >= r.Bottom) { y += h; continue; }   // scrolled out of view
            if (item.IsSep)
            {
                renderer.DrawLine(r.X + 6, y + SepH * 0.5f, r.X + w - 6, y + SepH * 0.5f,
                    1f, theme.BorderColor.WithAlpha(0.5f));
                y += h;
                continue;
            }
            var rowR = new Rect(r.X, y, w, RowH);
            _drawn.Add(isMain
                ? new DrawnMenuItem(pathPrefix + item.Label, new Rect(sp.X + r.X, sp.Y + y, w, RowH), item.Enabled,
                    item.SubItems != null, item.IsChecked)
                : new DrawnMenuItem(pathPrefix + item.Label, new Rect(sp.X + r.X, sp.Y + y, w, RowH), item.Enabled, false));
            bool hov = i == openRow || i == hoverRow || (_pressPanel == 0 && rowR.Contains(mouse) && r.Contains(mouse));
            if (hov && item.Enabled)
                renderer.FillRoundedRect(new Rect(r.X + 2, y, w - 4, RowH), 3f, theme.SelectionColor);

            var   textC = !item.Enabled ? theme.TextDisabledColor : theme.TextColor;
            float cy    = y + RowH * 0.5f;
            if (gutter > 0f && item.Checked != null)
                DrawCheckBox(renderer, theme, r.X + 10, cy, item.IsChecked, item.Enabled);
            renderer.SetTextAlign(TextHAlign.Left);
            renderer.DrawText(r.X + 10 + gutter, cy, item.Label, textC);

            if (item.SubItems != null)
            {
                DrawSubArrow(renderer, r.X + w - 9, cy, textC);
            }
            else
            {
                if (!string.IsNullOrEmpty(item.Shortcut))
                {
                    renderer.SetTextAlign(TextHAlign.Right);
                    renderer.DrawText(r.X + w - 10, cy, item.Shortcut, theme.TextMutedColor);
                }
                if (gutter == 0f && item.IsChecked)
                    DrawTick(renderer, r.X + w - 18, cy, 10f, theme.AccentColor);
            }
            y += h;
        }
        renderer.Restore();

        if (p.Scrolls)
        {
            float track  = r.Height - 8f;
            float thumbH = MathF.Max(24f, track * r.Height / p.FullH);
            float t      = p.MaxScroll > 0f ? scroll / p.MaxScroll : 0f;
            float bx     = r.Right - ScrollBarW + 2f;
            renderer.FillRoundedRect(new Rect(bx, r.Y + 4f, ScrollBarW - 4f, track), 2f, theme.BorderColor.WithAlpha(0.35f));
            renderer.FillRoundedRect(new Rect(bx, r.Y + 4f + (track - thumbH) * t, ScrollBarW - 4f, thumbH), 2f,
                theme.TextMutedColor);
        }
    }

    public override bool HitTest(Vector2 localPoint)
    {
        // Extend hit-test to include the drop-down area (and sub-menu if open)
        if (_openIdx >= 0 && Screen.Instance?.Renderer is { } renderer)
        {
            var main = MainPanel(renderer);
            if (main.Rect.Contains(localPoint)) return true;
            var sub = SubPanel(main, renderer);
            if (sub.HasValue && sub.Value.Rect.Contains(localPoint)) return true;
        }
        return base.HitTest(localPoint);
    }

    public override void OnPopupDismiss()
    {
        _openIdx        = -1;
        _hoveredIdx     = -1;
        _openSubItemIdx = -1;
        _subHoveredIdx  = -1;
        _pressPanel     = 0;
        _scrollY        = 0f;
        _subScrollY     = 0f;
    }

    // ─── Input ───────────────────────────────────────────────────────────────
    private Vector2 _lastMousePos;

    public override bool OnMouseEnter(MouseEvent e) { IsHovered = true;  return true; }
    public override bool OnMouseLeave(MouseEvent e)
    {
        IsHovered = false;
        if (_openIdx < 0) _hoveredIdx = -1;
        return false;
    }

    public override bool OnMouseMove(MouseEvent e)
    {
        _lastMousePos = e.LocalPosition;
        if (_pressPanel != 0)
        {
            DragScroll(e.LocalPosition);
            return true;
        }

        int idx = HitHeader(e.Position);
        if (idx >= 0) _hoveredIdx = idx;

        // If a menu is open and user hovers another header → switch to it
        if (_openIdx >= 0 && idx >= 0 && idx != _openIdx)
        {
            _openIdx        = idx;
            _hoveredIdx     = idx;
            _openSubItemIdx = -1;
            _subHoveredIdx  = -1;
            _scrollY        = 0f;
            _subScrollY     = 0f;
        }

        // Track sub-menu state when a dropdown is open and no header is hovered
        if (_openIdx >= 0 && idx < 0 && Screen.Instance?.Renderer is { } renderer)
        {
            var local = _lastMousePos;
            var main  = MainPanel(renderer);

            // If in the sub-menu area, track which sub-item is hovered
            var sub = SubPanel(main, renderer);
            if (sub.HasValue && sub.Value.Rect.Contains(local))
            {
                _subHoveredIdx = RowAt(sub.Value, _subScrollY, local);
                return true;
            }

            // In the main drop-down: update which sub-menu (if any) is open
            int newSubIdx = RowAt(main, _scrollY, local);
            if (newSubIdx >= 0)
            {
                var item = main.Items[newSubIdx];
                if (item.SubItems != null)
                {
                    if (_openSubItemIdx != newSubIdx)
                    {
                        _openSubItemIdx = newSubIdx;
                        _subHoveredIdx  = -1;
                        _subScrollY     = 0f;
                        item.OnOpen?.Invoke();
                    }
                }
                else
                {
                    _openSubItemIdx = -1;
                    _subHoveredIdx  = -1;
                }
            }
        }

        return true;
    }

    /// <summary>A press held in a scrollable list moves it: by the drag (the list follows the finger) or, on the
    /// scroll bar, by the thumb.</summary>
    private void DragScroll(Vector2 local)
    {
        if (_openIdx < 0 || Screen.Instance?.Renderer is not { } renderer) return;
        var main = MainPanel(renderer);
        var p    = main;
        if (_pressPanel == 2)
        {
            var sub = SubPanel(main, renderer);
            if (!sub.HasValue) return;
            p = sub.Value;
        }
        float dy = local.Y - _pressPos.Y;
        if (!_pressDragged && !_pressOnBar && MathF.Abs(dy) < 6f) return;
        _pressDragged = true;
        float s = _pressOnBar ? _pressScroll + dy * p.FullH / p.Rect.Height : _pressScroll - dy;
        s = Math.Clamp(s, 0f, p.MaxScroll);
        if (_pressPanel == 1) _scrollY = s; else { _subScrollY = s; _subHoveredIdx = -1; }
    }

    public override bool OnMouseScroll(MouseEvent e)
    {
        if (_openIdx < 0 || Screen.Instance?.Renderer is not { } renderer) return false;
        var   local = e.LocalPosition;
        var   main  = MainPanel(renderer);
        var   sub   = SubPanel(main, renderer);
        float step  = -e.Scroll.Y * RowH;
        if (sub.HasValue && sub.Value.Rect.Contains(local))
        {
            if (sub.Value.Scrolls) _subScrollY = Math.Clamp(_subScrollY + step, 0f, sub.Value.MaxScroll);
            _subHoveredIdx = -1;   // the rows moved under the pointer: the row it is over now is highlighted instead
            return true;
        }
        if (main.Rect.Contains(local))
        {
            if (main.Scrolls) _scrollY = Math.Clamp(_scrollY + step, 0f, main.MaxScroll);
            return true;
        }
        return false;
    }

    public override bool OnMouseDown(MouseEvent e)
    {
        if (e.Button != MouseButton.Left) return false;

        int idx = HitHeader(e.Position);

        if (_openIdx >= 0)
        {
            if (Screen.Instance?.Renderer is { } renderer)
            {
                var local = ToLocal(e.Position);
                var main  = MainPanel(renderer);
                var sub   = SubPanel(main, renderer);
                int panel = sub.HasValue && sub.Value.Rect.Contains(local) ? 2 : main.Rect.Contains(local) ? 1 : 0;
                var p     = panel == 2 ? sub!.Value : main;
                if (panel != 0 && p.Scrolls)
                {
                    // A scrollable list: a drag scrolls it; the item is chosen on release (OnMouseUp) without a drag.
                    _pressPanel   = panel;
                    _pressPos     = local;
                    _pressDragged = false;
                    _pressOnBar   = local.X >= p.Rect.X + p.RowsW;
                    _pressScroll  = panel == 1 ? _scrollY : _subScrollY;
                    return true;
                }
            }
            return Activate(e.Position);
        }

        if (idx >= 0)
        {
            _openIdx    = idx;
            _hoveredIdx = idx;
            _scrollY    = 0f;
            _subScrollY = 0f;
            Screen.SetActivePopup(this);
            return true;
        }
        return false;
    }

    public override bool OnMouseUp(MouseEvent e)
    {
        if (_pressPanel == 0) return false;
        bool tap = !_pressDragged && !_pressOnBar;
        _pressPanel = 0;
        if (tap) Activate(e.Position);
        return true;
    }

    /// <summary>A press (or a tap released in a scrollable list) on the open drop-down: a sub-menu parent opens its
    /// sub-menu and stays, an item runs and the menu closes, anything else closes the menu.</summary>
    private bool Activate(Vector2 screenPos)
    {
        if (Screen.Instance?.Renderer is { } renderer && HitDropItem(screenPos, renderer, out var item, out int mainIndex))
        {
            // Sub-menu parent: keep menu open (sub-menu opens on hover, not click)
            if (item != null && item.SubItems != null)
            {
                if (mainIndex >= 0 && _openSubItemIdx != mainIndex)
                {
                    _openSubItemIdx = mainIndex;   // a tap (no hover on touch) opens it too
                    _subHoveredIdx  = -1;
                    _subScrollY     = 0f;
                    item.OnOpen?.Invoke();
                }
                return true;
            }
            if (item != null && item.Enabled && !item.IsSep)
                item.OnClick?.Invoke();
        }
        _openIdx        = -1;
        _hoveredIdx     = -1;
        _openSubItemIdx = -1;
        _subHoveredIdx  = -1;
        Screen.SetActivePopup(null);
        return true;
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private float MenuHeaderX(int idx, Renderer renderer)
    {
        ApplyFont(renderer, ThemeManager.Current);   // the headers are measured in the font they are drawn in
        float x = 4f;
        for (int i = 0; i < idx; i++)
        {
            float tw = renderer.MeasureText(_menus[i].Header);
            x += tw + 16f + 2f;
        }
        return x;
    }

    private int HitHeader(Vector2 screenPos)
    {
        var   local = ToLocal(screenPos);
        var   renderer = Screen.Instance?.Renderer;
        if (renderer == null) return -1;
        ApplyFont(renderer, ThemeManager.Current);   // the headers are measured in the font they are drawn in

        float x = 4f;
        float h = Bounds.Height;
        for (int i = 0; i < _menus.Count; i++)
        {
            float tw = renderer.MeasureText(_menus[i].Header);
            float iw = tw + 16f;
            var   r  = new Rect(x, 0, iw, h);
            if (r.Contains(local)) return i;
            x += iw + 2f;
        }
        return -1;
    }

    private bool HitDropItem(Vector2 screenPos, Renderer renderer, out MenuItem? item, out int mainIndex)
    {
        item      = null;
        mainIndex = -1;
        if (_openIdx < 0) return false;
        var local = ToLocal(screenPos);
        var main  = MainPanel(renderer);

        // Check sub-menu first (takes priority over the main dropdown)
        var sub = SubPanel(main, renderer);
        if (sub.HasValue && sub.Value.Rect.Contains(local))
        {
            int j = RowAt(sub.Value, _subScrollY, local);
            if (j < 0) return false;
            item = sub.Value.Items[j];
            return true;
        }

        // Main dropdown
        int i = RowAt(main, _scrollY, local);
        if (i < 0) return false;
        item      = main.Items[i];
        mainIndex = i;
        return true;
    }

    private float CalcDropWidth(List<MenuItem> items, Renderer renderer, Theme theme)
    {
        float max = 120f;
        float gutter = Gutter(items);
        foreach (var it in items)
        {
            if (it.IsSep) continue;
            float w = renderer.MeasureText(it.Label) + 20f + gutter;
            if (gutter == 0f && it.Checked != null && it.SubItems == null)
                w += 18f;  // space for the tick
            if (it.SubItems != null)
                w += 20f;  // space for ▶ arrow
            else if (!string.IsNullOrEmpty(it.Shortcut))
                w += renderer.MeasureText(it.Shortcut) + 20f;
            if (w > max) max = w;
        }
        return max;
    }

    /// <summary>Width of the check-box column of a drop-down (0 when it has no toggle or the boxes are off).</summary>
    private float Gutter(List<MenuItem> items)
    {
        if (!ShowCheckBoxes) return 0f;
        foreach (var it in items)
            if (!it.IsSep && it.Checked != null) return CheckGutter;
        return 0f;
    }

    // Marks are drawn as shapes, not glyphs: a GUI font need not have ✓ or ▶.
    private static void DrawTick(Renderer renderer, float x, float cy, float size, UIColor color)
    {
        renderer.DrawLine(x, cy, x + size * 0.38f, cy + size * 0.35f, 2f, color);
        renderer.DrawLine(x + size * 0.38f, cy + size * 0.35f, x + size, cy - size * 0.4f, 2f, color);
    }

    private static void DrawCheckBox(Renderer renderer, Theme theme, float x, float cy, bool on, bool enabled)
    {
        const float size = 14f;
        var box = new Rect(x, cy - size * 0.5f, size, size);
        if (on)
        {
            renderer.FillRoundedRect(box, 3f, enabled ? theme.AccentColor : theme.TextDisabledColor);
            DrawTick(renderer, x + 3f, cy, size - 6f, theme.ButtonTextColor);
        }
        else
        {
            renderer.StrokeRoundedRect(box, 3f, 1.25f, enabled ? theme.TextMutedColor : theme.TextDisabledColor);
        }
    }

    private static void DrawSubArrow(Renderer renderer, float right, float cy, UIColor color)
    {
        renderer.FillTriangle(new Vector2(right - 5f, cy - 4.5f), new Vector2(right, cy), new Vector2(right - 5f, cy + 4.5f), color);
    }

    private static float CalcDropHeight(List<MenuItem> items, float itemH, float sepH)
    {
        float h = 0f;
        foreach (var it in items) h += it.IsSep ? sepH : itemH;
        return h;
    }

    private void ApplyFont(Renderer renderer, Theme theme)
    {
        renderer.SetFont(Font?.Name ?? theme.DefaultFont);
        renderer.SetFontSize(FontSize > 0f ? FontSize : theme.MenuFontSize);
    }
}
