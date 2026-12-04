using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>SVG import: elements, path commands (arcs, curves, relative, compact numbers), transforms, styles, gradients.</summary>
public class SvgTests
{
    static float Area(ShapeAttachment s)
    {
        var m = VectorMesh.Build(s, 4);
        float a = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int p = m.Indices[i], q = m.Indices[i + 1], r = m.Indices[i + 2];
            if (m.Colors[p].A < 0.999f || m.Colors[q].A < 0.999f || m.Colors[r].A < 0.999f) continue;
            float x0 = m.Positions[p * 2], y0 = m.Positions[p * 2 + 1], x1 = m.Positions[q * 2], y1 = m.Positions[q * 2 + 1], x2 = m.Positions[r * 2], y2 = m.Positions[r * 2 + 1];
            a += MathF.Abs((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)) / 2;
        }
        return a;
    }

    static ShapeAttachment Only(string body)
    {
        var r = Svg.Read($"<svg xmlns='http://www.w3.org/2000/svg'>{body}</svg>");
        return Assert.IsType<ShapeAttachment>(r.Data.DefaultSkin!.Get(0, r.Data.Slots[0].Name));
    }

    [Fact]
    public void Basic_elements_become_shapes_of_their_exact_area()
    {
        Assert.Equal(100 * 50, Area(Only("<rect x='10' y='20' width='100' height='50' fill='red'/>")), 1f);
        Assert.Equal(MathF.PI * 40 * 40, Area(Only("<circle cx='5' cy='5' r='40'/>")), 15f);
        Assert.Equal(MathF.PI * 60 * 30, Area(Only("<ellipse cx='0' cy='0' rx='60' ry='30'/>")), 15f);
        Assert.Equal(100 * 100 / 2f, Area(Only("<polygon points='0,0 100,0 0,100'/>")), 1f);
        var rounded = Only("<rect width='100' height='60' rx='10'/>");
        Assert.Equal(100 * 60 - (4 - MathF.PI) * 100, Area(rounded), 10f);
    }

    [Fact]
    public void Path_commands_absolute_relative_arcs_and_compact_numbers()
    {
        Assert.Equal(80 * 80, Area(Only("<path d='m10 10 h80 v80 h-80z'/>")), 1f);
        Assert.Equal(80 * 80, Area(Only("<path d='M10,10L90,10L90,90L10,90Z'/>")), 1f);
        Assert.Equal(MathF.PI * 50 * 50, Area(Only("<path d='M0 50A50 50 0 1 0 100 50A50 50 0 1 0 0 50z'/>")), 20f);   // a circle from two arcs
        Assert.Equal(20 * 20, Area(Only("<path d='M0 0h20v20h-20z'/>")), 1f);
        var compact = Svg.PathData("M1.5.5L-2-3");                                                               // 1.5 .5 then -2 -3
        Assert.Equal(new[] { 1.5f, 0.5f }, compact[0].Knots.Skip(2).Take(2));
        Assert.Equal(new[] { -2f, -3f }, compact[0].Knots.Skip(8).Take(2));
        // quadratic and smooth curves parse into one closed contour of cubic knots
        var q = Svg.PathData("M0 0 Q 50 100 100 0 T 200 0 C 250 50 300 50 350 0 S 450 -50 500 0 Z");
        Assert.Single(q);
        Assert.True(q[0].Closed);
    }

    [Fact]
    public void Group_and_element_transforms_are_applied()
    {
        Assert.Equal(4 * 100 * 50, Area(Only("<g transform='translate(30 40) scale(2)'><rect width='100' height='50'/></g>")), 2f);
        Assert.Equal(100 * 50, Area(Only("<rect width='100' height='50' transform='rotate(30 50 25)'/>")), 2f);
        Assert.Equal(6 * 100 * 50, Area(Only("<rect width='100' height='50' transform='matrix(2 0 0 3 0 0)'/>")), 3f);
    }

    [Fact]
    public void Styles_fill_rules_strokes_and_colours()
    {
        var ring = Only("<path fill-rule='evenodd' d='M0 0h100v100h-100z M25 25h50v50h-50z' style='fill:#00ff00;stroke:navy;stroke-width:4;stroke-linejoin:round'/>");
        Assert.Equal(FillRule.EvenOdd, ring.Fills[0].Rule);
        Assert.Equal(100 * 100 - 50 * 50, Area(new ShapeAttachment("f") { Kind = ShapeKind.Path, Contours = { ring.Contours[0], ring.Contours[1] }, Fills = { ring.Fills[0] } }), 2f);
        Assert.Equal(new Rgba(0, 1, 0).Pack(), ring.Fills[0].Paint.Color.Pack());
        Assert.Equal(4, ring.Strokes[0].Width);
        Assert.Equal(StrokeJoin.Round, ring.Strokes[0].Join);
        Assert.Equal(new Rgba(0, 0, 128 / 255f).Pack(), ring.Strokes[0].Paint.Color.Pack());
        var line = Only("<line x1='0' y1='0' x2='10' y2='0' stroke='rgb(255,0,0)' stroke-width='2' stroke-dasharray='3 1' opacity='0.5'/>");
        Assert.Empty(line.Fills);                                   // a line has no fill
        Assert.Equal(new float[] { 3, 1 }, line.Strokes[0].Dashes);
        Assert.Equal(0.5f, line.Opacity, 1e-5f);
        var scaled = Only("<g transform='scale(3)'><circle r='5' fill='none' stroke='#f00' stroke-width='2'/></g>");
        Assert.Equal(6, scaled.Strokes[0].Width, 1e-4f);              // the stroke scales with the drawing
        Assert.Empty(scaled.Fills);
    }

    [Fact]
    public void Gradients_in_box_and_user_units_with_stops_from_another_gradient()
    {
        var r = Svg.Read(@"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>
            <defs>
              <linearGradient id='base'><stop offset='0' stop-color='#ff0000'/><stop offset='100%' style='stop-color:#0000ff;stop-opacity:0.5'/></linearGradient>
              <linearGradient id='g' xlink:href='#base' x1='0' y1='0' x2='1' y2='0'/>
              <radialGradient id='rg' gradientUnits='userSpaceOnUse' cx='50' cy='50' r='50'><stop offset='0' stop-color='white'/><stop offset='1' stop-color='black'/></radialGradient>
            </defs>
            <rect x='0' y='0' width='200' height='100' fill='url(#g)'/>
            <circle cx='50' cy='50' r='50' fill='url(#rg)'/>
            <text x='0' y='0'>hello</text>
          </svg>");
        var rect = (ShapeAttachment)r.Data.DefaultSkin!.Get(0, r.Data.Slots[0].Name)!;
        var lin = rect.Fills[0].Paint;
        Assert.Equal(PaintKind.Linear, lin.Kind);
        Assert.Equal(2, lin.Stops.Count);
        Assert.Equal(0.5f, lin.Stops[1].Color.A, 1e-3f);
        Assert.Equal(200, lin.X1 - lin.X0, 1e-3f);                  // the rectangle's width (box units), left to right
        var circle = (ShapeAttachment)r.Data.DefaultSkin!.Get(1, r.Data.Slots[1].Name)!;
        var rad = circle.Fills[0].Paint;
        Assert.Equal(PaintKind.Radial, rad.Kind);
        Assert.Equal(50, MathF.Sqrt((rad.X1 - rad.X0) * (rad.X1 - rad.X0) + (rad.Y1 - rad.Y0) * (rad.Y1 - rad.Y0)), 1e-3f);
        Assert.Contains("text", r.Skipped);
    }

    [Fact]
    public void An_imported_drawing_is_centred_y_up_and_saves_in_both_file_kinds()
    {
        var r = Svg.Read("<svg xmlns='http://www.w3.org/2000/svg'><rect id='top' x='0' y='0' width='10' height='10'/><rect id='bottom' x='0' y='90' width='10' height='10'/></svg>");
        var top = (ShapeAttachment)r.Data.DefaultSkin!.Get(0, "top")!;
        var bottom = (ShapeAttachment)r.Data.DefaultSkin!.Get(1, "bottom")!;
        Assert.True(top.Contours[0].Knots[3] > 0 && bottom.Contours[0].Knots[3] < 0, "SVG's top is up");
        foreach (var back in new[] { RigJson.Read(RigJson.Write(r.Data)), RigBinary.Read(RigBinary.Write(r.Data)) })
            Assert.Equal(top.Contours[0].Knots, ((ShapeAttachment)back.DefaultSkin!.Get(0, "top")!).Contours[0].Knots);
    }
}
