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

    /// <summary>The opaque area the skeleton draws (fringe triangles left out).</summary>
    static float DrawnArea(SkeletonData d)
    {
        var inst = new SkeletonInstance(d);
        inst.UpdateWorldTransform();
        var list = new DrawList { PixelsPerUnit = 4 };
        list.Add(inst);
        var v = list.Vertices; var ix = list.Indices;
        float a = 0;
        foreach (var run in list.Runs)
        {
            int baseV = run.VertexStart, at = run.IndexStart;
            for (int i = 0; i < run.IndexCount; i += 3)
            {
                var p = v[baseV + ix[at + i]]; var q = v[baseV + ix[at + i + 1]]; var r = v[baseV + ix[at + i + 2]];
                if ((p.Light >> 24) < 255 || (q.Light >> 24) < 255 || (r.Light >> 24) < 255) continue;
                a += MathF.Abs((q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y)) / 2;
            }
        }
        return a;
    }

    [Fact]
    public void Use_switch_and_other_programs_data_are_followed_or_left_quietly()
    {
        var r = Svg.Read(@"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'
                xmlns:sodipodi='http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd' xmlns:i='http://ns.adobe.com/AdobeIllustrator/10.0/'>
            <sodipodi:namedview id='base'/>
            <defs><rect id='tile' width='10' height='10'/><symbol id='sym'><circle r='5'/></symbol></defs>
            <use xlink:href='#tile' x='100' y='0'/>
            <use href='#tile' transform='scale(2)'/>
            <use xlink:href='#sym' x='-50'/>
            <switch>
              <foreignObject requiredExtensions='http://ns.adobe.com/AdobeIllustrator/10.0/'><i:pgfRef/></foreignObject>
              <g i:extraneous='self'><rect width='30' height='30'/></g>
            </switch>
          </svg>");
        Assert.Empty(r.Skipped);
        Assert.Equal(4, r.Data.Slots.Count);
        Assert.Equal(100 + 400 + MathF.PI * 25 + 900, DrawnArea(r.Data), 20f);
    }

    [Fact]
    public void A_clip_path_becomes_a_clip_slot_over_what_it_clips_only()
    {
        // a 100 x 100 square clipped by a circle of radius 40 inside it, then an unclipped 10 x 10 square
        var r = Svg.Read(@"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>
            <defs><circle id='c' cx='50' cy='50' r='40'/><clipPath id='round'><use xlink:href='#c'/></clipPath></defs>
            <g clip-path='url(#round)'><rect width='100' height='100'/></g>
            <rect x='200' y='0' width='10' height='10'/>
          </svg>");
        Assert.Empty(r.Skipped);
        var clip = Assert.IsType<ClipAttachment>(r.Data.DefaultSkin!.Get(0, r.Data.Slots[0].Name));
        Assert.Same(r.Data.Slots[1], clip.EndSlot);
        Assert.Equal(MathF.PI * 40 * 40 + 100, DrawnArea(r.Data), 40f);
        // the clip moves with the element's transform, and survives saving
        var moved = Svg.Read(@"<svg xmlns='http://www.w3.org/2000/svg'>
            <clipPath id='half'><rect width='50' height='100'/></clipPath>
            <rect width='100' height='100' transform='translate(10 0)' clip-path='url(#half)'/></svg>");
        Assert.Equal(50 * 100, DrawnArea(moved.Data), 5f);
        Assert.Equal(50 * 100, DrawnArea(RigBinary.Read(RigBinary.Write(moved.Data))), 5f);
    }

    [Fact]
    public void A_shape_bigger_than_one_piece_is_drawn_whole_in_pieces_without_garbage()
    {
        // 7000 separate squares (with a hole in each, even-odd) in one path: more vertices than 16-bit indices reach
        var d = new System.Text.StringBuilder();
        for (int i = 0; i < 7000; i++) { int x = i % 100 * 3, y = i / 100 * 3; d.Append($"M{x} {y}h2v2h-2z M{x + 0.5f} {y + 0.5f}h1v1h-1z "); }
        var r = Svg.Read($"<svg xmlns='http://www.w3.org/2000/svg'><path fill-rule='evenodd' d='{d}'/></svg>");
        var shape = (ShapeAttachment)r.Data.DefaultSkin!.Get(0, r.Data.Slots[0].Name)!;
        var mesh = shape.MeshFor(4);
        Assert.True(mesh.VertexCount > DrawList.MaxVerticesPerRun && mesh.Pieces.Count > 1);
        foreach (var p in mesh.Pieces) Assert.True(p.VertexCount <= DrawList.MaxVerticesPerRun);
        Assert.Equal(7000 * (4 - 1), DrawnArea(r.Data), 7000 * 0.02f);
        var inst = new SkeletonInstance(r.Data);
        var list = new DrawList { PixelsPerUnit = 4 };
        for (int i = 0; i < 3; i++) { inst.Update(1 / 60f); list.Clear(); list.Add(inst); }
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) { inst.X += 0.1f; inst.Update(1 / 60f); list.Clear(); list.Add(inst); }
        Assert.Equal(0, (GC.GetAllocatedBytesForCurrentThread() - a0) / 20);
    }

    [Fact]
    public void Style_sheets_apply_by_specificity_under_the_elements_own_style_and_a_blur_softens_the_edge()
    {
        var r = Svg.Read(@"<svg xmlns='http://www.w3.org/2000/svg'>
            <style type='text/css'>/* Illustrator */ .st0{fill:#FF0000;stroke:#00FF00;} rect.st0{fill:#0000ff} #special{fill:#ffffff}
              circle, .other{stroke-width:3} a:hover{fill:#123456} g .st0{fill:#000}</style>
            <defs><filter id='soft'><feGaussianBlur stdDeviation='2'/></filter><filter id='shadow'><feOffset dx='1'/><feGaussianBlur stdDeviation='1'/></filter></defs>
            <path class='st0' d='M0 0h10v10h-10z'/>
            <rect class='st0 other' width='10' height='10'/>
            <rect id='special' class='st0' width='10' height='10'/>
            <circle class='st0' r='5' style='fill:#ffff00'/>
            <g transform='scale(2)' filter='url(#soft)'><circle r='5'/></g>
            <circle r='5' filter='url(#shadow)'/>
          </svg>");
        ShapeAttachment At(int i) => (ShapeAttachment)r.Data.DefaultSkin!.Get(i, r.Data.Slots[i].Name)!;
        Assert.Equal(new Rgba(1, 0, 0).Pack(), At(0).Fills[0].Paint.Color.Pack());       // .st0
        Assert.Equal(new Rgba(0, 1, 0).Pack(), At(0).Strokes[0].Paint.Color.Pack());
        Assert.Equal(new Rgba(0, 0, 1).Pack(), At(1).Fills[0].Paint.Color.Pack());       // rect.st0 beats .st0
        Assert.Equal(3, At(1).Strokes[0].Width);                                         // .other, from a list of selectors
        Assert.Equal(new Rgba(1, 1, 1).Pack(), At(2).Fills[0].Paint.Color.Pack());       // #special beats both
        Assert.Equal(new Rgba(1, 1, 0).Pack(), At(3).Fills[0].Paint.Color.Pack());       // the element's own style wins
        Assert.Equal(2 * 2, At(4).Fills[0].Blur, 1e-4f);                                 // sigma, scaled with the drawing
        Assert.Equal(0, At(5).Fills[0].Blur);
        Assert.Contains("filter shadow", r.Skipped);                                     // not a lone blur: reported
    }

    [Fact]
    public void A_blurred_fill_keeps_its_coverage_half_on_the_outline_and_saves()
    {
        var sq = new ShapeAttachment("b") { Kind = ShapeKind.Path, Contours = { Paths.Rectangle(100, 100, 0) } };
        sq.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White), Blur = 5 });
        var m = VectorMesh.Build(sq, 4);
        // coverage summed over the area (each triangle: its area times its mean coverage) = the square's area
        float mass = 0, onEdge = 0;
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            int p = m.Indices[i], q = m.Indices[i + 1], r = m.Indices[i + 2];
            float x0 = m.Positions[p * 2], y0 = m.Positions[p * 2 + 1], x1 = m.Positions[q * 2], y1 = m.Positions[q * 2 + 1], x2 = m.Positions[r * 2], y2 = m.Positions[r * 2 + 1];
            mass += MathF.Abs((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)) / 2 * (m.Colors[p].A + m.Colors[q].A + m.Colors[r].A) / 3;
        }
        for (int i = 0; i < m.VertexCount; i++)
            if (MathF.Abs(MathF.Abs(m.Positions[i * 2 + 1]) - 50) < 1e-3f && MathF.Abs(MathF.Abs(m.Positions[i * 2]) - 50) < 1e-3f) onEdge = m.Colors[i].A;   // a corner
        Assert.Equal(100 * 100, mass, 100 * 100 * 0.02f);
        Assert.Equal(0.5f, onEdge, 1e-3f);
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "b", d.Bones[0]) { AttachmentName = "b" });
        var skin = new SkinData("default"); skin.Set(0, "b", sq); d.Skins.Add(skin); d.DefaultSkin = skin;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
            Assert.Equal(5, ((ShapeAttachment)back.DefaultSkin!.Get(0, "b")!).Fills[0].Blur);
    }

    [Fact]
    public void A_drawing_of_shapes_has_bounds_to_frame_it_by()
    {
        var r = Svg.Read("<svg xmlns='http://www.w3.org/2000/svg'><rect width='100' height='50'/><rect x='300' y='0' width='10' height='10' fill='none' stroke='red' stroke-width='4'/></svg>");
        var s = new SkeletonInstance(r.Data);
        s.UpdateWorldTransform();
        Assert.True(s.GetBounds(out var x0, out var y0, out var x1, out var y1));
        Assert.Equal(310 + 2 * 4, x1 - x0, 1e-3f);                  // half the stroke past each side (miter limit 4)
        Assert.Equal(50 + 8, y1 - y0, 1e-3f);                       // the filled one, and the stroked one's pad above the top
    }

    [Fact]
    public void Pictures_become_image_attachments_placed_by_their_box_and_transform()
    {
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3 };       // the bytes only travel: not decoded here
        string b64 = Convert.ToBase64String(png);
        var r = Svg.Read($@"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>
            <rect x='0' y='0' width='200' height='100'/>
            <image id='photo' x='10' y='20' width='40' height='30' xlink:href='data:image/png;base64,{b64.Insert(4, "\n  ")}'/>
            <image id='turned' width='20' height='10' transform='translate(100 50) rotate(90)' opacity='0.5' href='data:image/jpeg;base64,{b64}'/>
            <image id='mirrored' width='20' height='10' transform='translate(150 0) scale(-2 1)' href='pics/a.png'/>
            <image id='far' width='5' height='5' href='https://example.com/a.png'/>
          </svg>");
        Assert.Equal(3, r.Images.Count);
        Assert.Contains(r.Skipped, x => x.StartsWith("image far"));
        var photo = r.Images[0];
        Assert.Equal(png, photo.Bytes);
        Assert.Equal("xMidYMid meet", photo.Fit);
        var a = photo.Attachment;
        // the drawing (0..200 x 0..100) is centred: the photo's centre (30, 35) is at (-70, 15), y up
        Assert.Equal(-70, a.X, 1e-3f); Assert.Equal(15, a.Y, 1e-3f);
        Assert.Equal(40, a.Width); Assert.Equal(30, a.Height); Assert.Equal(0, a.Rotation, 1e-3f);
        var t = r.Images[1].Attachment;
        Assert.Equal(-90, t.Rotation, 1e-3f);                           // SVG turns clockwise on screen: y up, that is -90
        Assert.Equal(1, t.ScaleX, 1e-4f); Assert.Equal(1, t.ScaleY, 1e-4f);
        Assert.Equal(0.5f, t.Color.A, 1e-4f);
        var m = r.Images[2];
        Assert.Null(m.Bytes); Assert.Equal("pics/a.png", m.File);
        // mirrored: turned half round and flipped upright = the same as a flip left to right
        Assert.Equal(180, MathF.Abs(m.Attachment.Rotation), 1e-3f);
        Assert.Equal(2, m.Attachment.ScaleX, 1e-4f); Assert.Equal(-1, m.Attachment.ScaleY, 1e-4f);
        Assert.IsType<RegionAttachment>(r.Data.DefaultSkin!.Get(1, "photo"));
    }

    [Fact]
    public void A_plain_fill_shares_its_corners_with_its_edge_and_a_sub_quarter_pixel_stroke_is_left_out()
    {
        var circle = new ShapeAttachment("c") { Kind = ShapeKind.Ellipse, Width = 100, Height = 100 };
        circle.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        var m = VectorMesh.Build(circle, 1);
        int points = VectorMesh.Flatten(circle.Outline()[0], 0.3f).Count;
        Assert.InRange(m.VertexCount, 2 * points - 2, 2 * points + 2);         // corners + the edge's outer ring
        Assert.Equal(MathF.PI * 50 * 50, Area(circle), 40f);
        circle.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 0.2f });
        circle.Changed();
        Assert.Equal(m.VertexCount, VectorMesh.Build(circle, 1).VertexCount);   // 0.2 px: left out
        Assert.True(VectorMesh.Build(circle, 2).VertexCount > 2 * VectorMesh.Flatten(circle.Outline()[0], 0.15f).Count + 2);   // 0.4 px: drawn
    }

    [Fact]
    public void Band_fills_share_their_corners_and_separate_spots_fill_from_their_own()
    {
        // a ring (a hole: bands) - each outline point is used once by the fill and the smooth edge
        var ring = Only("<path fill-rule='evenodd' d='M0 0h100v100h-100z M30 30h40v40h-40z'/>");
        var m = VectorMesh.Build(ring, 1);
        Assert.Equal(100 * 100 - 40 * 40, Area(ring), 2f);
        Assert.True(m.VertexCount <= 8 * 2 + 4, $"8 outline points: inner ring shared with the bands' corners ({m.VertexCount})");
        // five separate squares in one path: each filled from its corners (2 vertices a point), as one would be alone
        var d = string.Concat(Enumerable.Range(0, 5).Select(i => $"M{i * 30} 0h20v20h-20z "));
        var spots = Only($"<path d='{d}'/>");
        Assert.Equal(5 * 20 * 20, Area(spots), 2f);
        Assert.Equal(5 * 4 * 2, VectorMesh.Build(spots, 1).VertexCount);
    }
}
