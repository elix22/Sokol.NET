using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>How a layout places its child layouts: in a row, a column, a grid of columns, or on top of each other.</summary>
    public enum LayoutDirection : byte { Row, Column, Grid, Stack }
    /// <summary>A size: as set, as big as what is inside (hug), or a share of the space left (fill).</summary>
    public enum LayoutSize : byte { Fixed, Hug, Fill }
    public enum LayoutAlign : byte { Start, Center, End, Stretch }
    public enum LayoutJustify : byte { Start, Center, End, SpaceBetween, SpaceAround, SpaceEvenly }
    public enum ScrollAxis : byte { None, Vertical, Horizontal }

    /// <summary>Four distances: left, top, right, bottom.</summary>
    public struct Edges
    {
        public float Left, Top, Right, Bottom;
        public Edges(float all) { Left = Top = Right = Bottom = all; }
        public Edges(float l, float t, float r, float b) { Left = l; Top = t; Right = r; Bottom = b; }
        public readonly float X => Left + Right;
        public readonly float Y => Top + Bottom;
    }

    /// <summary>
    /// A bone laid out as a box (plan M10): its size in its parent layout, and, as a container, how it places the boxes of
    /// its child bones that have layouts. The box's top left is the bone's origin; it reaches right and down (y down in the
    /// box, up in the bone). Slots on the bone can fit it (a rectangle filling it, text wrapped to it, an image sliced to it).
    /// </summary>
    public sealed class LayoutData
    {
        public readonly BoneData Bone;
        public LayoutData(BoneData bone) { Bone = bone ?? throw new ArgumentNullException(nameof(bone)); }

        // ── as an item in its parent ──
        public LayoutSize WidthMode = LayoutSize.Hug, HeightMode = LayoutSize.Hug;
        public float Width = 100, Height = 100;
        public float MinWidth, MaxWidth = float.PositiveInfinity, MinHeight, MaxHeight = float.PositiveInfinity;
        /// <summary>Width over height kept (0: none): the free side follows the other.</summary>
        public float Aspect;
        /// <summary>A fill item's share of the space left (fills share it by these weights).</summary>
        public float Grow = 1;
        public Edges Margin;
        /// <summary>Pinned: out of the flow, placed by the edges set (NaN: not pinned to that edge) inside the parent's padding box.</summary>
        public bool Pinned;
        public float PinLeft = float.NaN, PinTop = float.NaN, PinRight = float.NaN, PinBottom = float.NaN;

        // ── as a container ──
        public LayoutDirection Direction = LayoutDirection.Column;
        public bool Wrap;
        public int Columns = 2;
        public float GapX, GapY;
        public Edges Padding;
        public LayoutAlign AlignItems = LayoutAlign.Start;
        public LayoutJustify Justify = LayoutJustify.Start;
        /// <summary>Rows run right to left (Hebrew, Arabic): the first item at the right.</summary>
        public bool RightToLeft;
        /// <summary>What lies outside the box is not drawn (a scroll container always clips).</summary>
        public bool Clip;

        // ── scrolling ──
        public ScrollAxis Scroll;
        /// <summary>Stops at an item's edge when it comes to rest.</summary>
        public bool Snap;
        /// <summary>A carousel: the items repeat round without end.</summary>
        public bool Endless;
        /// <summary>The thin bar along the scrolling edge while it moves.</summary>
        public bool ScrollBar = true;
    }

    /// <summary>One box as laid out for an instance: its place in its parent's box and its size (y down).</summary>
    public struct LaidBox
    {
        public float X, Y, Width, Height;
        /// <summary>The content's size (a scroll container: how far it scrolls).</summary>
        public float ContentWidth, ContentHeight;
    }
}
