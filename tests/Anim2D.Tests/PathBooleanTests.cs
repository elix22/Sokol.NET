using System;
using System.Collections.Generic;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Merge and subtract of vector outlines (Clipper2 underneath).</summary>
public class PathBooleanTests
{
    static List<ShapeContour> Square(float x, float y, float s) => new() { Paths.Polygon(new[] { x, y, x + s, y, x + s, y + s, x, y + s }) };

    [Theory]
    [InlineData(PathOp.Union, 15000)]
    [InlineData(PathOp.Subtract, 5000)]
    [InlineData(PathOp.Intersect, 5000)]
    [InlineData(PathOp.Exclude, 10000)]
    public void Two_overlapping_squares_combine_to_the_right_area(PathOp op, double area)
    {
        var r = PathBoolean.Apply(Square(0, 0, 100), FillRule.NonZero, Square(50, 0, 100), FillRule.NonZero, op);
        Assert.Equal(area, PathBoolean.Area(r), 1);
        // squares stay squares: their corners kept sharp, no extra knots
        foreach (var c in r) Assert.InRange(c.Count, 4, 8);
        // the result draws as that area too (non-zero fill)
        var shape = new ShapeAttachment("r") { Kind = ShapeKind.Path };
        shape.Contours.AddRange(r);
        shape.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var m = shape.MeshFor(4);
        double drawn = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
            if (m.Colors[a].A < 1 || m.Colors[b].A < 1 || m.Colors[c].A < 1) continue;
            drawn += Math.Abs((m.Positions[b * 2] - m.Positions[a * 2]) * (m.Positions[c * 2 + 1] - m.Positions[a * 2 + 1])
                            - (m.Positions[c * 2] - m.Positions[a * 2]) * (m.Positions[b * 2 + 1] - m.Positions[a * 2 + 1])) / 2;
        }
        Assert.Equal(area, drawn, 1);
    }

    [Fact]
    public void A_disc_less_a_smaller_disc_is_a_ring_with_a_hole_and_curves_stay_smooth()
    {
        var big = new List<ShapeContour> { Paths.Ellipse(50, 50) };
        var small = new List<ShapeContour> { Paths.Ellipse(20, 20) };
        var ring = PathBoolean.Apply(big, FillRule.NonZero, small, FillRule.NonZero, PathOp.Subtract, 0.05f);
        Assert.Equal(2, ring.Count);                                         // the outline and the hole
        // within the fitting error (0.1) along both edges (a perimeter of 2 pi 70)
        double exact = Math.PI * (50 * 50 - 20 * 20), slack = 0.1 * 2 * Math.PI * 70;
        Assert.InRange(PathBoolean.Area(ring), exact - slack, exact + slack);
        // curves again, not a hundred points: few knots, and the drawn outline stays on the circles
        foreach (var c in ring)
        {
            Assert.InRange(c.Count, 3, 16);
            foreach (var p in VectorMesh.Flatten(c, 0.02f))
            {
                float r = p.Length();
                Assert.True(MathF.Abs(r - 50) < 0.2f || MathF.Abs(r - 20) < 0.2f, $"point at radius {r}");
            }
        }
    }

    [Fact]
    public void Each_side_keeps_its_own_fill_rule()
    {
        // a: a square with a square hole by the even-odd rule (both turning the same way); b fills that hole's middle
        var a = new List<ShapeContour> { Square(0, 0, 100)[0], Square(25, 25, 50)[0] };
        var b = Square(40, 40, 20);
        var merged = PathBoolean.Apply(a, FillRule.EvenOdd, b, FillRule.NonZero, PathOp.Union);
        Assert.Equal(100 * 100 - 50 * 50 + 20 * 20, PathBoolean.Area(merged), 1);
        Assert.Empty(PathBoolean.Apply(b, FillRule.NonZero, a, FillRule.EvenOdd, PathOp.Intersect));   // b lies in a's hole
    }
}
