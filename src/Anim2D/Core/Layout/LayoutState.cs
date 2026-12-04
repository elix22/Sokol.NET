using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// The layouts of one skeleton instance (plan M10): every laid-out bone's box for the instance's size
    /// (<see cref="SkeletonInstance.LayoutWidth"/>, <see cref="SkeletonInstance.LayoutHeight"/>), worked out each frame before
    /// world transforms (bones placed at their boxes' top lefts), scrolling (drag, wheel, fling, overscroll, snap, carousels)
    /// and what slots fitted to their boxes need. Nothing is allocated per frame.
    /// </summary>
    public sealed class LayoutState
    {
        readonly SkeletonInstance _s;
        readonly LayoutData?[] _node;
        readonly int[][] _children;              // laid-out child bones of each bone (empty for most)
        readonly int[] _clipOf;                  // the nearest clipping box of each bone: its own or an ancestor's (-1: none)
        readonly LaidBox[] _box;
        readonly ScrollState[] _scroll;
        readonly int[] _roots;
        // scratch for one container's items (no allocation per frame)
        float[] _main = new float[16], _cross = new float[16];
        // layout scripts (plan M11): the script use laying out each box (-1: none), and a placer per nesting depth
        readonly int[] _scriptOf;
        readonly List<LayoutPlacer> _placers = new();
        int _placerDepth;

        /// <summary>A scroll container's state: how far it is scrolled, how fast it moves, whether a finger holds it.</summary>
        public struct ScrollState
        {
            public float Offset, Velocity;
            public bool Dragging;
            public float LastPointer, LastTime, Shown;
            internal float PressAt, PressOffset;
            internal bool Moved;
        }

        internal LayoutState(SkeletonInstance s)
        {
            _s = s;
            var d = s.Data;
            int n = d.Bones.Count;
            _node = new LayoutData?[n];
            foreach (var l in d.Layouts) if (l.Bone.Index < n) _node[l.Bone.Index] = l;
            var kids = new List<int>[n];
            var roots = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (_node[i] == null) continue;
                var p = d.Bones[i].Parent;
                if (p != null && _node[p.Index] != null) (kids[p.Index] ??= new List<int>()).Add(i);
                else roots.Add(i);
            }
            _children = new int[n][];
            for (int i = 0; i < n; i++) _children[i] = kids[i]?.ToArray() ?? Array.Empty<int>();
            _roots = roots.ToArray();
            _clipOf = new int[n];
            for (int i = 0; i < n; i++)
            {
                // the nearest clipping box: the bone's own (a box clips its own slots too), else an ancestor's
                _clipOf[i] = -1;
                for (var b = d.Bones[i]; b != null; b = b.Parent)
                    if (_node[b.Index] is { } ln && (ln.Clip || ln.Scroll != ScrollAxis.None)) { _clipOf[i] = b.Index; break; }
            }
            _box = new LaidBox[n];
            _scroll = new ScrollState[n];
            _scriptOf = new int[n];
            Array.Fill(_scriptOf, -1);
            for (int i = 0; i < d.Scripts.Count; i++)
                if (d.Scripts[i].Kind == ScriptKind.Layout && d.FindBone(d.Scripts[i].Target) is { } sb && _node[sb.Index] != null) _scriptOf[sb.Index] = i;
        }

        LayoutScript? ScriptFor(int bone) => _scriptOf[bone] >= 0 ? _s.ScriptInstances[_scriptOf[bone]] as LayoutScript : null;

        /// <summary>A child's own size in a space this big (a layout script measuring it).</summary>
        internal (float w, float h) MeasureChild(int child, float w, float h)
        {
            var kn = _node[child]!;
            return Size(child, w, h, w - kn.Margin.X, h - kn.Margin.Y);
        }

        // the placer stays taken (its depth counted) until the caller is done with it: _placerDepth-- after reading
        LayoutPlacer RunScript(LayoutScript script, int box, int[] kids, float w, float h, bool measuring)
        {
            if (_placers.Count <= _placerDepth) _placers.Add(new LayoutPlacer());
            var p = _placers[_placerDepth++];
            p.Begin(this, box, kids, w, h, measuring);
            script.Arrange(p);
            return p;
        }

        public LayoutData? Node(int bone) => (uint)bone < (uint)_node.Length ? _node[bone] : null;
        public ref LaidBox Box(int bone) => ref _box[bone];
        public ref ScrollState Scroll(int bone) => ref _scroll[bone];
        /// <summary>The nearest box that clips a bone's slots (the bone itself, or a clipping or scrolling ancestor), or -1.</summary>
        public int ClipOf(int bone) => (uint)bone < (uint)_clipOf.Length ? _clipOf[bone] : -1;
        /// <summary>The clipping box around a clipping box <paramref name="clip"/> (the clips nest: a list in a scrolling page), or -1.</summary>
        public int OuterClipOf(int clip) => _s.Bones[clip].Parent is { } p ? ClipOf(p.Data.Index) : -1;

        /// <summary>Works out every box and places the laid-out bones (before world transforms).</summary>
        public void Update()
        {
            _placerDepth = 0;
            for (int r = 0; r < _roots.Length; r++)
            {
                int i = _roots[r];
                var n = _node[i]!;
                float w = n.WidthMode == LayoutSize.Fill || _s.Bones[i].Parent == null ? _s.LayoutWidth : 0;
                float h = n.HeightMode == LayoutSize.Fill || _s.Bones[i].Parent == null ? _s.LayoutHeight : 0;
                // a root's size: the instance's for the skeleton's root; else its own (fixed, hug)
                var (rw, rh) = Size(i, w, h, w, h);
                // the skeleton's root takes the screen, unless it is fixed in that direction (a list row 36 high)
                if (_s.Bones[i].Parent == null)
                {
                    if (n.WidthMode != LayoutSize.Fixed && _s.LayoutWidth > 0) rw = _s.LayoutWidth;
                    if (n.HeightMode != LayoutSize.Fixed && _s.LayoutHeight > 0) rh = _s.LayoutHeight;
                }
                ref var b = ref _box[i];
                b.Width = rw; b.Height = rh;
                Arrange(i);
            }
            FitSlots();
        }

        // ── measuring ──

        /// <summary>A box's own size given the space its parent offers (fill: all of it) and what it holds.</summary>
        (float w, float h) Size(int i, float availW, float availH, float fillW, float fillH)
        {
            var n = _node[i]!;
            float w = n.WidthMode switch { LayoutSize.Fixed => n.Width, LayoutSize.Fill => fillW, _ => float.NaN };
            float h = n.HeightMode switch { LayoutSize.Fixed => n.Height, LayoutSize.Fill => fillH, _ => float.NaN };
            if (float.IsNaN(w) || float.IsNaN(h))
            {
                var (cw, ch) = Content(i, float.IsNaN(w) ? availW : w, float.IsNaN(h) ? availH : h);
                if (float.IsNaN(w)) w = cw + n.Padding.X;
                if (float.IsNaN(h)) h = ch + n.Padding.Y;
            }
            if (n.Aspect > 0)
            {
                if (n.WidthMode != LayoutSize.Fixed && n.HeightMode == LayoutSize.Fixed) w = h * n.Aspect;
                else h = w / n.Aspect;
            }
            w = Math.Clamp(w, n.MinWidth, MathF.Max(n.MinWidth, n.MaxWidth));
            h = Math.Clamp(h, n.MinHeight, MathF.Max(n.MinHeight, n.MaxHeight));
            return (MathF.Max(0, w), MathF.Max(0, h));
        }

        /// <summary>What a box holds, laid out in a space this big: its child boxes (the flow), or its slots' natural size.</summary>
        (float w, float h) Content(int i, float availW, float availH)
        {
            var n = _node[i]!;
            var kids = _children[i];
            float innerW = availW - n.Padding.X, innerH = availH - n.Padding.Y;
            if (kids.Length == 0) return Natural(i, innerW);
            if (ScriptFor(i) is { } script)
            {
                var p = RunScript(script, i, kids, innerW, innerH, true);
                _placerDepth--;
                return (p.ContentWidth, p.ContentHeight);
            }
            float main = 0, cross = 0, lineMain = 0, lineCross = 0;
            int count = 0, inLine = 0;
            bool row = n.Direction == LayoutDirection.Row;
            if (n.Direction == LayoutDirection.Grid)
            {
                int cols = Math.Max(1, n.Columns);
                float cell = (innerW - n.GapX * (cols - 1)) / cols, rowH = 0, total = 0;
                int c = 0;
                for (int k = 0; k < kids.Length; k++)
                {
                    var kn = _node[kids[k]]!;
                    if (kn.Pinned) continue;
                    var (_, kh) = Size(kids[k], cell, innerH, cell - kn.Margin.X, innerH);
                    rowH = MathF.Max(rowH, kh + kn.Margin.Y);
                    if (++c == cols) { total += rowH + n.GapY; rowH = 0; c = 0; }
                }
                if (c > 0) total += rowH + n.GapY;
                return (innerW, MathF.Max(0, total - n.GapY));
            }
            for (int k = 0; k < kids.Length; k++)
            {
                var kn = _node[kids[k]]!;
                if (kn.Pinned) continue;
                var (kw, kh) = Size(kids[k], innerW, innerH, kn.WidthMode == LayoutSize.Fill ? 0 : innerW, kn.HeightMode == LayoutSize.Fill ? 0 : innerH);
                float m = row ? kw + kn.Margin.X : kh + kn.Margin.Y, c2 = row ? kh + kn.Margin.Y : kw + kn.Margin.X;
                if (n.Direction == LayoutDirection.Stack) { main = MathF.Max(main, kw + kn.Margin.X); cross = MathF.Max(cross, kh + kn.Margin.Y); continue; }
                float limit = row ? innerW : innerH;
                if (n.Wrap && inLine > 0 && lineMain + (row ? n.GapX : n.GapY) + m > limit)
                {
                    main = MathF.Max(main, lineMain); cross += lineCross + (row ? n.GapY : n.GapX);
                    lineMain = 0; lineCross = 0; inLine = 0;
                }
                lineMain += (inLine > 0 ? (row ? n.GapX : n.GapY) : 0) + m;
                lineCross = MathF.Max(lineCross, c2);
                inLine++; count++;
            }
            if (n.Direction == LayoutDirection.Stack) return (main, cross);
            main = MathF.Max(main, lineMain); cross += lineCross;
            return row ? (main, cross) : (cross, main);
        }

        /// <summary>A leaf box's natural size: its slots' text (wrapped to the width offered) or picture.</summary>
        (float w, float h) Natural(int bone, float availW)
        {
            float w = 0, h = 0;
            var slots = _s.Slots;
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                if (slot.Bone.Data.Index != bone) continue;
                switch (slot.Attachment)
                {
                    case TextAttachment t:
                    {
                        var (tw, th) = slot.TextFor(t).Measure(_s.Data, t.Sizing == TextSizing.AutoWidth || float.IsInfinity(availW) || availW <= 0 ? float.PositiveInfinity : availW);
                        w = MathF.Max(w, tw); h = MathF.Max(h, th);
                        break;
                    }
                    case RegionAttachment r when !r.FitLayout: w = MathF.Max(w, r.Width * MathF.Abs(r.ScaleX)); h = MathF.Max(h, r.Height * MathF.Abs(r.ScaleY)); break;
                    case ShapeAttachment sh when !sh.FitLayout:
                    {
                        var bx = sh.Box;
                        w = MathF.Max(w, bx.Z - bx.X); h = MathF.Max(h, bx.W - bx.Y);
                        break;
                    }
                }
            }
            return (w, h);
        }

        // ── placing ──

        /// <summary>Places a box's children inside it (its own size already set), then theirs.</summary>
        void Arrange(int i)
        {
            var n = _node[i]!;
            ref var box = ref _box[i];
            var kids = _children[i];
            float innerX = n.Padding.Left, innerY = n.Padding.Top;
            float innerW = MathF.Max(0, box.Width - n.Padding.X), innerH = MathF.Max(0, box.Height - n.Padding.Y);
            if (_main.Length < kids.Length) { _main = new float[kids.Length * 2]; _cross = new float[kids.Length * 2]; }
            float contentW = 0, contentH = 0;
            bool row = n.Direction == LayoutDirection.Row;
            var script = ScriptFor(i);
            if (script != null)
            {
                // a layout script: it places each child (one it leaves alone keeps its own size at the top left)
                var p = RunScript(script, i, kids, innerW, innerH, false);
                for (int k = 0; k < kids.Length; k++)
                {
                    int ci = kids[k];
                    ref var kb = ref _box[ci];
                    float pw = p.Placed[k * 4 + 2], ph = p.Placed[k * 4 + 3];
                    if (float.IsNaN(pw) || float.IsNaN(ph))
                    {
                        var (kw, kh) = MeasureChild(ci, innerW, innerH);
                        if (float.IsNaN(pw)) pw = kw;
                        if (float.IsNaN(ph)) ph = kh;
                    }
                    kb.Width = pw; kb.Height = ph;
                    kb.X = innerX + p.Placed[k * 4]; kb.Y = innerY + p.Placed[k * 4 + 1];
                }
                contentW = p.ContentWidth; contentH = p.ContentHeight;
                _placerDepth--;
            }
            else switch (n.Direction)
            {
                case LayoutDirection.Grid:
                {
                    int cols = Math.Max(1, n.Columns);
                    float cell = (innerW - n.GapX * (cols - 1)) / cols, y = 0, rowH = 0;
                    int c = 0;
                    for (int k = 0; k < kids.Length; k++)
                    {
                        int ci = kids[k];
                        var kn = _node[ci]!;
                        if (kn.Pinned) continue;
                        var (kw, kh) = Size(ci, cell - kn.Margin.X, innerH, cell - kn.Margin.X, innerH);
                        if (kn.WidthMode != LayoutSize.Fixed) kw = cell - kn.Margin.X;
                        ref var kb = ref _box[ci];
                        kb.Width = kw; kb.Height = kh;
                        int col = n.RightToLeft ? cols - 1 - c : c;
                        kb.X = innerX + col * (cell + n.GapX) + kn.Margin.Left; kb.Y = innerY + y + kn.Margin.Top;
                        rowH = MathF.Max(rowH, kh + kn.Margin.Y);
                        if (++c == cols) { y += rowH + n.GapY; rowH = 0; c = 0; }
                    }
                    contentW = innerW; contentH = y + rowH - (c == 0 && y > 0 ? n.GapY : 0);
                    break;
                }
                case LayoutDirection.Stack:
                    for (int k = 0; k < kids.Length; k++)
                    {
                        int ci = kids[k];
                        var kn = _node[ci]!;
                        if (kn.Pinned) continue;
                        var (kw, kh) = Size(ci, innerW, innerH, innerW - kn.Margin.X, innerH - kn.Margin.Y);
                        if (n.AlignItems == LayoutAlign.Stretch) { if (kn.WidthMode != LayoutSize.Fixed) kw = innerW - kn.Margin.X; if (kn.HeightMode != LayoutSize.Fixed) kh = innerH - kn.Margin.Y; }
                        ref var kb = ref _box[ci];
                        kb.Width = kw; kb.Height = kh;
                        kb.X = innerX + kn.Margin.Left + AlignOffset(n.Justify, innerW - kw - kn.Margin.X);
                        kb.Y = innerY + kn.Margin.Top + AlignOffset(n.AlignItems, innerH - kh - kn.Margin.Y);
                        contentW = MathF.Max(contentW, kw + kn.Margin.X); contentH = MathF.Max(contentH, kh + kn.Margin.Y);
                    }
                    break;
                default:
                {
                    // a row or a column, in lines when it wraps: fixed and hug items first, then fills share what is left
                    float mainSpace = row ? innerW : innerH, crossSpace = row ? innerH : innerW;
                    float gap = row ? n.GapX : n.GapY, lineGap = row ? n.GapY : n.GapX;
                    bool scrollMain = (row && n.Scroll == ScrollAxis.Horizontal) || (!row && n.Scroll == ScrollAxis.Vertical);
                    int start = 0;
                    float crossAt = 0;
                    while (start < kids.Length)
                    {
                        // one line: as many items as fit (all, without wrap)
                        int end = start;
                        float used = 0, grow = 0, lineCross = 0;
                        int inLine = 0;
                        for (; end < kids.Length; end++)
                        {
                            int ci = kids[end];
                            var kn = _node[ci]!;
                            if (kn.Pinned) { _main[end] = -1; continue; }
                            bool fillMain = (row ? kn.WidthMode : kn.HeightMode) == LayoutSize.Fill;
                            var (kw, kh) = Size(ci, row ? mainSpace : crossSpace, row ? crossSpace : mainSpace,
                                                row ? 0 : crossSpace - kn.Margin.X, row ? crossSpace - kn.Margin.Y : 0);
                            float m = fillMain ? 0 : (row ? kw : kh), mm = row ? kn.Margin.X : kn.Margin.Y;
                            // a fill takes at least its minimum on the line (so a wrapping row breaks before it)
                            float need = fillMain ? (row ? kn.MinWidth : kn.MinHeight) : m;
                            if (n.Wrap && inLine > 0 && used + gap + need + mm > mainSpace) break;
                            _main[end] = m; _cross[end] = row ? kh : kw;
                            used += (inLine > 0 ? gap : 0) + (fillMain ? need : m) + mm;
                            if (fillMain) grow += MathF.Max(0, kn.Grow);
                            inLine++;
                        }
                        if (end == start) end = start + 1;
                        // what is left goes to the fills (a scrolling line grows instead: fills get nothing)
                        float left = scrollMain ? 0 : MathF.Max(0, mainSpace - used);
                        for (int k = start; k < end; k++)
                        {
                            int ci = kids[k];
                            var kn = _node[ci]!;
                            if (kn.Pinned) continue;
                            bool fillMain = (row ? kn.WidthMode : kn.HeightMode) == LayoutSize.Fill;
                            if (fillMain && grow > 0) _main[k] = left * MathF.Max(0, kn.Grow) / grow;
                            bool stretch = n.AlignItems == LayoutAlign.Stretch && (row ? kn.HeightMode : kn.WidthMode) != LayoutSize.Fixed;
                            bool fillCross = (row ? kn.HeightMode : kn.WidthMode) == LayoutSize.Fill;
                            // a fill's other side may depend on its new width (wrapped text): asked again; a stretch wins
                            if (fillMain && row && kn.HeightMode == LayoutSize.Hug) _cross[k] = Size(ci, _main[k], crossSpace, _main[k], crossSpace).h;
                            if (stretch || fillCross) _cross[k] = (n.Wrap ? lineCross : crossSpace) - (row ? kn.Margin.Y : kn.Margin.X);
                            lineCross = MathF.Max(lineCross, _cross[k] + (row ? kn.Margin.Y : kn.Margin.X));
                        }
                        if (!n.Wrap) lineCross = MathF.Max(lineCross, crossSpace);
                        // where the line's items go along it
                        float total = 0; int items = 0;
                        for (int k = start; k < end; k++) if (!_node[kids[k]]!.Pinned) { var kn = _node[kids[k]]!; total += _main[k] + (row ? kn.Margin.X : kn.Margin.Y); items++; }
                        total += gap * Math.Max(0, items - 1);
                        float free = MathF.Max(0, mainSpace - total), at = 0, between = gap;
                        switch (n.Justify)
                        {
                            case LayoutJustify.Center: at = free / 2; break;
                            case LayoutJustify.End: at = free; break;
                            case LayoutJustify.SpaceBetween: if (items > 1) between = gap + free / (items - 1); break;
                            case LayoutJustify.SpaceAround: if (items > 0) { between = gap + free / items; at = free / items / 2; } break;
                            case LayoutJustify.SpaceEvenly: if (items > 0) { between = gap + free / (items + 1); at = free / (items + 1); } break;
                        }
                        if (scrollMain) at = 0;
                        for (int k = start; k < end; k++)
                        {
                            int ci = kids[k];
                            var kn = _node[ci]!;
                            if (kn.Pinned) continue;
                            float mainSize = _main[k], crossSize = _cross[k];
                            float m0 = row ? kn.Margin.Left : kn.Margin.Top, m1 = row ? kn.Margin.Right : kn.Margin.Bottom;
                            float c0 = row ? kn.Margin.Top : kn.Margin.Left, cm = row ? kn.Margin.Y : kn.Margin.X;
                            float crossOff = AlignOffset(n.AlignItems, (n.Wrap ? lineCross : crossSpace) - crossSize - cm);
                            ref var kb = ref _box[ci];
                            if (row)
                            {
                                kb.Width = mainSize; kb.Height = crossSize;
                                kb.X = innerX + at + m0; kb.Y = innerY + crossAt + c0 + crossOff;
                                if (n.RightToLeft && !scrollMain) kb.X = innerX + innerW - (at + m0 + mainSize);
                                else if (n.RightToLeft) kb.X = innerX + innerW - (at + m0 + mainSize);
                            }
                            else
                            {
                                kb.Width = crossSize; kb.Height = mainSize;
                                kb.X = innerX + crossAt + c0 + crossOff; kb.Y = innerY + at + m0;
                                if (n.RightToLeft) kb.X = innerX + innerW - (crossAt + c0 + crossOff + crossSize);
                            }
                            at += mainSize + m0 + m1 + between;
                        }
                        float lineMain = at - between;
                        if (row) { contentW = MathF.Max(contentW, lineMain); contentH = crossAt + lineCross; }
                        else { contentH = MathF.Max(contentH, lineMain); contentW = crossAt + lineCross; }
                        crossAt += lineCross + lineGap;
                        start = end;
                    }
                    break;
                }
            }
            // a list repeated on this box (a virtual list): as long as all its items
            if (n.Scroll != ScrollAxis.None) ListExtent(i, ref contentW, ref contentH);
            box.ContentWidth = contentW; box.ContentHeight = contentH;
            // pinned children: by their edges inside the padding box
            for (int k = 0; k < kids.Length; k++)
            {
                int ci = kids[k];
                var kn = _node[ci]!;
                if (!kn.Pinned) continue;
                ref var kb = ref _box[ci];
                bool l = !float.IsNaN(kn.PinLeft), r = !float.IsNaN(kn.PinRight), t = !float.IsNaN(kn.PinTop), b = !float.IsNaN(kn.PinBottom);
                var (kw, kh) = Size(ci, innerW, innerH, innerW, innerH);
                if (l && r) kw = MathF.Max(0, innerW - kn.PinLeft - kn.PinRight);
                if (t && b) kh = MathF.Max(0, innerH - kn.PinTop - kn.PinBottom);
                kb.Width = kw; kb.Height = kh;
                kb.X = innerX + (l ? kn.PinLeft : r ? innerW - kn.PinRight - kw : (innerW - kw) / 2);
                kb.Y = innerY + (t ? kn.PinTop : b ? innerH - kn.PinBottom - kh : (innerH - kh) / 2);
            }
            // scrolled: the flow moved by the offset (a carousel's items wrapped round)
            if (n.Scroll != ScrollAxis.None)
            {
                ref var sc = ref _scroll[i];
                bool vert = n.Scroll == ScrollAxis.Vertical;
                float content = vert ? contentH + n.Padding.Y : contentW + n.Padding.X, view = vert ? box.Height : box.Width;
                for (int k = 0; k < kids.Length; k++)
                {
                    int ci = kids[k];
                    if (_node[ci]!.Pinned) continue;
                    ref var kb = ref _box[ci];
                    if (vert) kb.Y -= sc.Offset; else kb.X -= sc.Offset;
                    if (n.Endless && content > 0)
                    {
                        float span = content + (vert ? n.GapY : n.GapX);
                        ref float p = ref vert ? ref kb.Y : ref kb.X;
                        float size = vert ? kb.Height : kb.Width;
                        p = ((p + size) % span + span) % span - size;
                        if (p + size < 0) p += span;
                        if (p > view) p -= span;
                    }
                }
            }
            // the bones: at their boxes' top lefts (y up in a bone)
            for (int k = 0; k < kids.Length; k++)
            {
                int ci = kids[k];
                var bone = _s.Bones[ci];
                bone.Pose.X = _box[ci].X;
                bone.Pose.Y = -_box[ci].Y;
                Arrange(ci);
            }
        }

        void ListExtent(int i, ref float w, ref float h)
        {
            var slots = _s.Slots;
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                if (slot.Bone.Data.Index != i || !slot.Repeating || slot.Attachment is not NestedSkeletonAttachment na) continue;
                int total = Math.Max(slot.RepeatTotal, slot.Repeats.Count);
                h = MathF.Max(h, -na.Y + MathF.Abs(na.StepY) * total - _node[i]!.Padding.Top);
                w = MathF.Max(w, na.X + MathF.Abs(na.StepX) * total - _node[i]!.Padding.Left);
            }
        }

        static float AlignOffset(LayoutAlign a, float free) => a switch { LayoutAlign.Center => free / 2, LayoutAlign.End => free, _ => 0 };
        static float AlignOffset(LayoutJustify j, float free) => j switch { LayoutJustify.Center => free / 2, LayoutJustify.End => free, _ => 0 };

        /// <summary>Slots fitted to their bone's box: a rectangle filling it, text wrapped to it (an image is sliced to it as it is drawn).</summary>
        void FitSlots()
        {
            var slots = _s.Slots;
            for (int s = 0; s < slots.Length; s++)
            {
                var slot = slots[s];
                int bi = slot.Bone.Data.Index;
                if (_node[bi] == null) continue;
                ref var b = ref _box[bi];
                switch (slot.Attachment)
                {
                    case ShapeAttachment sh when sh.FitLayout:
                    {
                        var live = slot.LiveFor(sh);
                        var v = live.Values;
                        // the shape's middle at the box's middle, its size the box's (in the bone's space: y up)
                        v[0] = b.Width / 2; v[1] = -b.Height / 2; v[3] = b.Width; v[4] = b.Height;
                        break;
                    }
                    case NestedSkeletonAttachment na when slot.Nested != null || slot.Repeats.Count > 0:
                    {
                        // a part laid out itself takes the box's size across (the same gap both sides): a list row as
                        // wide as the list; a single part the box's height too
                        float pw = MathF.Max(0, b.Width - 2 * na.X), ph = MathF.Max(0, b.Height + 2 * na.Y);
                        bool down = na.StepY != 0, across = na.StepX != 0;
                        if (slot.Nested is { Layout: not null } one) { one.LayoutWidth = pw; one.LayoutHeight = ph; }
                        for (int k = 0; k < slot.Repeats.Count; k++)
                        {
                            var part = slot.Repeats[k].Skeleton;
                            if (part.Layout == null) continue;
                            if (!across) part.LayoutWidth = pw;
                            if (!down) part.LayoutHeight = ph;
                        }
                        break;
                    }
                    case TextAttachment t when t.FitLayout:
                    {
                        // inside the box's padding
                        var live = slot.TextFor(t);
                        var pad = _node[bi]!.Padding;
                        live.FitWidth = MathF.Max(0, b.Width - pad.X); live.FitHeight = MathF.Max(0, b.Height - pad.Y);
                        live.FitX = pad.Left; live.FitY = -pad.Top;
                        break;
                    }
                }
            }
        }

        // ── scrolling ──

        /// <summary>Moves scrolling boxes on by their fling, springs them back inside their content, and snaps them to an item.</summary>
        public void Step(float dt)
        {
            if (dt <= 0) return;
            for (int i = 0; i < _node.Length; i++)
            {
                var n = _node[i];
                if (n == null || n.Scroll == ScrollAxis.None) continue;
                ref var sc = ref _scroll[i];
                ref var b = ref _box[i];
                sc.Shown = MathF.Max(0, sc.Shown - dt);
                if (sc.Dragging) continue;
                bool vert = n.Scroll == ScrollAxis.Vertical;
                float max = MathF.Max(0, (vert ? b.ContentHeight + n.Padding.Y - b.Height : b.ContentWidth + n.Padding.X - b.Width));
                sc.Offset += sc.Velocity * dt;
                sc.Velocity *= MathF.Exp(-dt * 3.5f);
                if (MathF.Abs(sc.Velocity) > 1) sc.Shown = 1;
                if (!n.Endless)
                {
                    float target = Math.Clamp(sc.Offset, 0, max);
                    if (target != sc.Offset)
                    {
                        // past an end: a spring pulls it back and the fling dies
                        sc.Offset += (target - sc.Offset) * (1 - MathF.Exp(-dt * 14));
                        sc.Velocity *= MathF.Exp(-dt * 20);
                        if (MathF.Abs(target - sc.Offset) < 0.25f) sc.Offset = target;
                    }
                }
                if (n.Snap && MathF.Abs(sc.Velocity) < 120)
                {
                    float snap = NearestItem(i, sc.Offset, vert);
                    if (!n.Endless) snap = Math.Clamp(snap, 0, max);
                    sc.Offset += (snap - sc.Offset) * (1 - MathF.Exp(-dt * 12));
                    sc.Velocity = 0;
                }
            }
        }

        /// <summary>The scroll offset that puts the nearest item's leading edge at the start.</summary>
        float NearestItem(int i, float offset, bool vert)
        {
            var kids = _children[i];
            var n = _node[i]!;
            float best = offset, bestD = float.MaxValue;
            for (int k = 0; k < kids.Length; k++)
            {
                ref var kb = ref _box[kids[k]];
                // the item's place unscrolled
                float at = (vert ? kb.Y : kb.X) + offset - (vert ? n.Padding.Top : n.Padding.Left);
                float d = MathF.Abs(at - offset);
                if (d < bestD) { bestD = d; best = at; }
            }
            return best;
        }

        int _held = -1;

        /// <summary>
        /// A pointer (world units) for the scrolling boxes: a press inside one picks it up, a move drags it, a release flings
        /// it. Returns true while a drag scrolls (the game then keeps the pointer from buttons under it).
        /// </summary>
        public bool Pointer(float x, float y, StateMachineInstance.PointerPhase phase, float time)
        {
            if (phase == StateMachineInstance.PointerPhase.Down)
            {
                _held = -1;
                for (int i = _node.Length - 1; i >= 0; i--)
                {
                    var n = _node[i];
                    if (n == null || n.Scroll == ScrollAxis.None || !Inside(i, x, y)) continue;
                    _held = i;
                    ref var sc = ref _scroll[i];
                    float p = Along(i, x, y);
                    sc.Dragging = true; sc.Velocity = 0; sc.LastPointer = p; sc.LastTime = time; sc.PressAt = p; sc.PressOffset = sc.Offset; sc.Moved = false;
                    return false;
                }
                return false;
            }
            if (_held < 0) return false;
            ref var s = ref _scroll[_held];
            float q = Along(_held, x, y);
            if (phase == StateMachineInstance.PointerPhase.Move)
            {
                if (!s.Moved && MathF.Abs(q - s.PressAt) < 6 / MathF.Max(1e-4f, UnitsPerPixel(_held))) return false;
                s.Moved = true;
                float dt = MathF.Max(1e-3f, time - s.LastTime);
                float v = -(q - s.LastPointer) / dt;
                s.Velocity = s.Velocity * 0.6f + v * 0.4f;
                float next = s.PressOffset - (q - s.PressAt);
                // past an end it moves at a third of the finger
                var n = _node[_held]!;
                ref var b = ref _box[_held];
                bool vert = n.Scroll == ScrollAxis.Vertical;
                float max = MathF.Max(0, (vert ? b.ContentHeight + n.Padding.Y - b.Height : b.ContentWidth + n.Padding.X - b.Width));
                if (!n.Endless) { if (next < 0) next /= 3; else if (next > max) next = max + (next - max) / 3; }
                s.Offset = next;
                s.LastPointer = q; s.LastTime = time; s.Shown = 1;
                return true;
            }
            // up: the fling goes on in Step
            bool moved = s.Moved;
            if (time - s.LastTime > 0.08f) s.Velocity = 0;
            s.Dragging = false;
            _held = -1;
            return moved;
        }

        /// <summary>A mouse wheel over a scrolling box (world point; dy in lines, positive: down).</summary>
        public bool Wheel(float x, float y, float dy)
        {
            for (int i = _node.Length - 1; i >= 0; i--)
            {
                var n = _node[i];
                if (n == null || n.Scroll == ScrollAxis.None || !Inside(i, x, y)) continue;
                ref var sc = ref _scroll[i];
                sc.Velocity += dy * 900;
                sc.Shown = 1;
                return true;
            }
            return false;
        }

        /// <summary>Scrolls a box straight to an offset (no fling).</summary>
        public void ScrollTo(int bone, float offset) { ref var sc = ref _scroll[bone]; sc.Offset = offset; sc.Velocity = 0; }

        float UnitsPerPixel(int i) => 1;

        /// <summary>The world point in the box's own space (x right, y down from its top left).</summary>
        (float x, float y) Local(int i, float x, float y)
        {
            var b = _s.Bones[i];
            var l = b.WorldToLocal(new System.Numerics.Vector2(x, y));
            return (l.X, -l.Y);
        }

        bool Inside(int i, float x, float y)
        {
            var (lx, ly) = Local(i, x, y);
            ref var b = ref _box[i];
            return lx >= 0 && ly >= 0 && lx <= b.Width && ly <= b.Height;
        }

        float Along(int i, float x, float y)
        {
            var (lx, ly) = Local(i, x, y);
            return _node[i]!.Scroll == ScrollAxis.Vertical ? ly : lx;
        }
    }
}
