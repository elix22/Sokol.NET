using System;
using System.Collections.Generic;
using static Sokol.NanoVG;

namespace Sokol.GUI;

/// <summary>
/// A see-through area: Sokol.GUI draws nothing under it, so a picture the app draws with the GPU into the same pass,
/// before the GUI, shows through. The dock and floating windows leave a hole in their background fill where a visible
/// GpuView sits. Draw your own overlays (handles, outlines) in an override of <see cref="DrawOverlay"/>; they land on
/// top of the GPU picture.
/// <para>Host loop: before the GUI draws, read <see cref="ScreenRect"/> and <see cref="WasDrawn"/>, draw the picture
/// into that rectangle (viewport + scissor, in framebuffer pixels = logical × the UI scale), then call
/// <see cref="ResetDrawn"/>.</para>
/// </summary>
public class GpuView : Widget
{
    /// <summary>True when the view was drawn in the last GUI frame (it is visible on screen).</summary>
    public bool WasDrawn { get; private set; }

    /// <summary>The view's rectangle in logical screen units, as of the last GUI frame.</summary>
    public Rect ScreenRect { get; private set; }

    public void ResetDrawn() => WasDrawn = false;

    public override void Draw(Renderer renderer)
    {
        if (!Visible) return;
        // The renderer's origin is this widget's top-left corner on screen. (ScreenPosition is not: docked content
        // has no parent chain up to the screen; the dock draws it translated.)
        var p = Origin(renderer);
        ScreenRect = new Rect(p.X, p.Y, Bounds.Width, Bounds.Height);
        WasDrawn = true;
        DrawOverlay(renderer);
        base.Draw(renderer);
    }

    /// <summary>Draws on top of the GPU picture, in this widget's local coordinates.</summary>
    protected virtual void DrawOverlay(Renderer renderer) { }

    /// <summary>Where the renderer's origin is on screen now, in logical units.</summary>
    public static unsafe Vector2 Origin(Renderer renderer)
    {
        float* t = stackalloc float[6];
        nvgCurrentTransform(renderer.VGContext, ref t[0]);
        return new Vector2(t[4], t[5]);
    }

    /// <summary>Screen rectangles (as last drawn) of every visible GpuView under <paramref name="root"/>.</summary>
    public static void CollectHoles(Widget root, List<Rect> holes)
    {
        if (!root.Visible) return;
        if (root is GpuView v && v.ScreenRect.Width > 0) holes.Add(v.ScreenRect);
        foreach (var c in root.Children) CollectHoles(c, holes);
    }

    /// <summary>Fills <paramref name="area"/> except where it overlaps <paramref name="holes"/> (all in the same space).</summary>
    public static void FillAround(Renderer renderer, Rect area, UIColor color, List<Rect> holes)
    {
        if (holes.Count == 0) { renderer.FillRect(area, color); return; }
        var pieces = new List<Rect> { area };
        var next = new List<Rect>();
        foreach (var h in holes)
        {
            next.Clear();
            foreach (var r in pieces) Subtract(r, h, next);
            (pieces, next) = (next, pieces);
        }
        foreach (var r in pieces) renderer.FillRect(r, color);
    }

    static void Subtract(Rect r, Rect h, List<Rect> output)
    {
        float l = MathF.Max(r.X, h.X), t = MathF.Max(r.Y, h.Y), rr = MathF.Min(r.Right, h.Right), b = MathF.Min(r.Bottom, h.Bottom);
        if (l >= rr || t >= b) { output.Add(r); return; }                     // no overlap
        if (t > r.Y) output.Add(new Rect(r.X, r.Y, r.Width, t - r.Y));          // above
        if (b < r.Bottom) output.Add(new Rect(r.X, b, r.Width, r.Bottom - b));  // below
        if (l > r.X) output.Add(new Rect(r.X, t, l - r.X, b - t));              // left
        if (rr < r.Right) output.Add(new Rect(rr, t, r.Right - rr, b - t));     // right
    }
}
