using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Text (plan M9): the font reader, shaping, the bidirectional order, line breaks, sizing and overflow.</summary>
public class TextTests
{
    static Font Latin => Fonts.BuiltIn(Fonts.Default)!;
    static Font Hebrew => Fonts.BuiltIn(Fonts.Hebrew)!;
    static Font Arabic => Fonts.BuiltIn(Fonts.Arabic)!;

    static TextAttachment Text(string s, float width = 1000, TextSizing sizing = TextSizing.AutoHeight, float size = 40)
    {
        var t = new TextAttachment("t") { Text = s, Width = width, Sizing = sizing };
        t.Styles.Add(new TextStyle { Font = Fonts.Default, Size = size });
        return t;
    }

    static TextLayout Lay(TextAttachment t)
    {
        var l = new TextLayout();
        l.Build(t, t.Text, null);
        return l;
    }

    [Fact]
    public void BuiltInFontsRead()
    {
        Assert.Equal(2048, Latin.UnitsPerEm);
        int a = Latin.GlyphIndex('A');
        Assert.NotEqual(0, a);
        Assert.True(Latin.Advance(a) > 0);
        // pairs from the GPOS table: F and a comma close up by 273 units (a pair set), and class pairs exist too
        Assert.Equal(-273, Latin.Kerning(Latin.GlyphIndex('F'), Latin.GlyphIndex(',')));
        Assert.Equal(-33, Latin.Kerning(a, Latin.GlyphIndex('w')));
        Assert.Equal(0, Latin.Kerning(Latin.GlyphIndex('o'), Latin.GlyphIndex('o')));
        Assert.Equal(2, Latin.Outline(Latin.GlyphIndex('o')).Length);       // outside and the hole
        Assert.NotEqual(0, Hebrew.GlyphIndex('ש'));
        Assert.NotEqual(0, Arabic.GlyphIndex(0xFEB3));                        // seen, initial form
        Assert.Equal(0, Latin.GlyphIndex('ש'));
        // a composite glyph (é: e and an accent) has the parts' contours
        Assert.True(Latin.Outline(Latin.GlyphIndex('é')).Length >= 2);
    }

    [Fact]
    public void OneLineLeftToRight()
    {
        var l = Lay(Text("Hello world"));
        Assert.Single(l.Lines);
        Assert.Equal(10, l.Glyphs.Count);          // the space is not a glyph
        for (int i = 1; i < l.Glyphs.Count; i++) Assert.True(l.Glyphs[i].X > l.Glyphs[i - 1].X);
        Assert.Equal(2, l.Words);
        Assert.Equal(0, l.Missing);
    }

    [Fact]
    public void WrapsAtSpaces()
    {
        var t = Text("Hello wonderful world", width: 260);
        var l = Lay(t);
        Assert.True(l.Lines.Count >= 2);
        // each line fits; the second starts with a word's first letter
        foreach (var line in l.Lines) Assert.True(line.Right - line.Left <= 260.01f);
        var second = l.Lines[1];
        Assert.Equal(Latin.GlyphIndex('w'), l.Glyphs[second.First].Glyph);
        Assert.True(l.Glyphs[second.First].Y < l.Glyphs[0].Y);       // further down
    }

    [Fact]
    public void HebrewRunsRightToLeftAndStartsAtTheRight()
    {
        var t = Text("שלום עולם", width: 600, sizing: TextSizing.Fixed);
        var l = Lay(t);
        Assert.True(l.Lines[0].RightToLeft);
        // the first letter read (shin) is the rightmost; the line ends at the box's right edge (Start = right)
        var shin = l.Glyphs.Single(g => g.Char == 0);
        Assert.Equal(l.Glyphs.Max(g => g.X), shin.X);
        Assert.Equal(Hebrew, shin.Font);                       // the Hebrew letters from the fallback font
        Assert.Equal(600, l.Lines[0].Right, 1);
    }

    [Fact]
    public void NumbersAndEnglishKeepTheirOrderInsideRightToLeft()
    {
        var l = Lay(Text("שלום 123 abc"));
        float X(char c) => l.Glyphs.Single(g => g.Font == Latin && g.Glyph == Latin.GlyphIndex(c)).X;
        Assert.True(X('1') < X('2') && X('2') < X('3'));
        Assert.True(X('a') < X('b') && X('b') < X('c'));
        // the paragraph is right to left: the Hebrew word (read first) is at the right of everything
        float hebrewLeft = l.Glyphs.Where(g => g.Font == Hebrew).Min(g => g.X);
        Assert.True(hebrewLeft > X('3') && hebrewLeft > X('c'));
        // read order: the number before the English word, so the number is to its right
        Assert.True(X('1') > X('c'));
    }

    [Fact]
    public void ArabicJoinsAndLamAlefBecomesOne()
    {
        var l = Lay(Text("سلام"));
        // seen begins the word: its initial form, the rightmost letter
        var seen = l.Glyphs.Single(g => g.Char == 0);
        Assert.Equal(Arabic.GlyphIndex(0xFEB3), seen.Glyph);
        Assert.Equal(l.Glyphs.Max(g => g.X), seen.X);
        // lam + alef: one ligature glyph for two letters
        var la = Lay(Text("لا"));
        Assert.Single(la.Glyphs);
        Assert.Equal(Arabic.GlyphIndex(0xFEFB), la.Glyphs[0].Glyph);
    }

    [Fact]
    public void BracketsMirrorInRightToLeft()
    {
        var l = Lay(Text("(שלום)"));
        var left = l.Glyphs.OrderBy(g => g.X).First();
        var right = l.Glyphs.OrderBy(g => g.X).Last();
        // shown as "(םולש)": the opening bracket read first sits at the right, drawn as ")"
        Assert.Equal(Latin.GlyphIndex('('), left.Glyph);
        Assert.Equal(Latin.GlyphIndex(')'), right.Glyph);
        Assert.Equal(0, right.Char);
    }

    [Fact]
    public void EllipsisEndsTheLastLineThatFits()
    {
        var t = Text("The quick brown fox jumps over the lazy dog again and again", width: 300, sizing: TextSizing.Fixed);
        t.Height = 50;                 // one line
        t.Overflow = TextOverflow.Ellipsis;
        var l = Lay(t);
        Assert.Single(l.Lines);
        Assert.True(l.Lines[0].Right - l.Lines[0].Left <= 300.01f);
        var last = l.Glyphs.OrderBy(g => g.X).Last();
        Assert.Equal(Latin.GlyphIndex('…'), last.Glyph);
    }

    [Fact]
    public void FitShrinksUntilItFits()
    {
        var t = Text("A long sentence that needs several lines in a small box", width: 200, sizing: TextSizing.Fixed);
        t.Height = 60;
        t.Overflow = TextOverflow.Fit;
        var l = Lay(t);
        Assert.True(l.FitScale < 1);
        Assert.True(-l.Lines[^1].Bottom <= 60.01f);
        Assert.All(l.Lines, line => Assert.True(line.Right - line.Left <= 200.01f));
    }

    [Fact]
    public void AutoWidthIsOneLinePerParagraph()
    {
        var t = Text("one two three\nfour", sizing: TextSizing.AutoWidth);
        var l = Lay(t);
        Assert.Equal(2, l.Lines.Count);
        Assert.Equal(l.Lines.Max(x => x.Right - x.Left), l.BoxWidth, 2);
    }

    [Fact]
    public void RunsPickStyles()
    {
        var t = Text("big small");
        t.Styles.Add(new TextStyle { Font = Fonts.Default, Size = 20, Color = new Rgba(1, 0, 0, 1) });
        t.Runs.Add(new TextRun(4, 5, 1));
        var l = Lay(t);
        Assert.Equal(40, l.Glyphs[0].Size);
        var s = l.Glyphs.Single(g => g.Char == 4);
        Assert.Equal(20, s.Size);
        Assert.Equal(1, s.Style);
    }

    [Fact]
    public void GlyphAtlasHoldsDistances()
    {
        var e = GlyphAtlas.Get(Latin, Latin.GlyphIndex('O'));
        Assert.False(e.Empty);
        // the middle of the O's ring is outside (far from ink inside the hole: below one half), its stroke inside
        int cx = e.X + e.W / 2, cy = e.Y + e.H / 2;
        byte hole = GlyphAtlas.Pixels[(cy * GlyphAtlas.Width + cx) * 4 + 3];
        Assert.True(hole < 128);
        // a cell's corner is outside the spread: zero
        Assert.Equal(0, GlyphAtlas.Pixels[(e.Y * GlyphAtlas.Width + e.X) * 4 + 3]);
    }

    /// <summary>A skeleton with one slot showing <paramref name="t"/> on the root.</summary>
    static SkeletonData Rig(TextAttachment t)
    {
        var d = new SkeletonData { Name = "text" };
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "label", d.Bones[0]) { AttachmentName = t.Name });
        var skin = new SkinData("default");
        skin.Set(0, t.Name, t);
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static DrawList Draw(SkeletonInstance s, float ppu = 1)
    {
        s.UpdateWorldTransform();
        var l = new DrawList { PixelsPerUnit = ppu };
        l.Add(s);
        return l;
    }

    [Fact]
    public void DrawsAQuadPerLetterFromTheAtlas()
    {
        var t = Text("Hi there");
        var s = new SkeletonInstance(Rig(t));
        var l = Draw(s);
        Assert.Equal(7 * 4, l.VertexCount);
        Assert.All(l.RunSpan.ToArray(), r => Assert.Same(GlyphAtlas.Page, r.Page));
        // the distance-field flag in every vertex's dark alpha
        Assert.All(l.Vertices.ToArray(), v => Assert.Equal(GlyphAtlas.SdfFlag, (byte)(v.Dark >> 24)));
    }

    [Fact]
    public void ModifierKeysSweepThroughTheLetters()
    {
        var t = Text("abcdefgh");
        t.Modifiers.Add(new TextModifier { Unit = ModifierUnit.Letters, From = 0, To = 0.125f, Softness = 0.01f, Y = 50 });
        var d = Rig(t);
        // offset keyed 0 at 0 s, 0.875 at 1 s: the raised letter runs from the first to the last
        var tl = new TextTimeline(2, 0, t, TextProperty.ModifierOffset, 0);
        tl.SetKey(0, 0, new[] { 0f }); tl.SetKey(1, 1, new[] { 0.875f });
        var anim = new AnimationData("wave"); anim.Timelines.Add(tl); anim.Seal(); d.Animations.Add(anim);
        var s = new SkeletonInstance(d);
        float Raised(float time)
        {
            s.SetBonesToSetupPose(); s.SetSlotsToSetupPose();
            foreach (var tline in anim.Timelines) tline.Apply(s, time, 1f, MixMode.Replace);
            var l = Draw(s);
            // the letter whose cell is highest: its left edge
            float best = float.MinValue, x = 0;
            var v = l.Vertices;
            for (int q = 0; q + 3 < v.Length; q += 4) if (v[q + 2].Y > best) { best = v[q + 2].Y; x = v[q].X; }
            return x;
        }
        Assert.True(Raised(1) > Raised(0) + 100, "the raised letter moved along the text");
    }

    [Fact]
    public void DrawingTextAllocatesNothingPerFrame()
    {
        var t = Text("Steady text with a modifier");
        t.Modifiers.Add(new TextModifier { Unit = ModifierUnit.Words, To = 0.5f, Softness = 0.2f, Rotation = 10, Scale = 1.2f });
        var s = new SkeletonInstance(Rig(t));
        var l = new DrawList { PixelsPerUnit = 1 };
        s.UpdateWorldTransform();
        for (int i = 0; i < 5; i++) { l.Clear(); l.Add(s); }
        long best = long.MaxValue;
        for (int w = 0; w < 3; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) { s.SetSlotsToSetupPose(); s.UpdateWorldTransform(); l.Clear(); l.Add(s); }
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, best);
    }

    [Fact]
    public void EachSlotHasItsOwnText()
    {
        var t = Text("shared");
        var d = Rig(t);
        var a = new SkeletonInstance(d); var b = new SkeletonInstance(d);
        a.Slots[0].SetText("mine");
        Assert.Equal("mine", a.Slots[0].ShownText);
        Assert.Equal("shared", b.Slots[0].ShownText);
        Assert.Equal("shared", t.Text);
        Assert.Equal(4 * 4, Draw(a).VertexCount);
    }

    [Fact]
    public void TextFollowsAPath()
    {
        var t = Text("ARC", sizing: TextSizing.AutoWidth);
        // a half circle of radius 200 (counter-clockwise from the right): letters turn along it
        t.Path = new ShapeContour { Closed = false, Knots = new float[] { 200, -110, 200, 0, 200, 110, 110, 200, 0, 200, -110, 200 } };
        var l = new TextLayout();
        l.Build(t, t.Text, null);
        Assert.All(l.Glyphs, g => Assert.True(MathF.Abs(MathF.Sqrt(g.X * g.X + g.Y * g.Y) - 200) < 40));
        Assert.True(l.Glyphs[2].Rotation > l.Glyphs[0].Rotation + 10, "letters turn with the path");
    }

    [Fact]
    public void LargeTextIsDrawnAsOutlines()
    {
        var t = Text("Big", size: 200);
        var s = new SkeletonInstance(Rig(t));
        var l = Draw(s, ppu: 2);                          // 400 pixels to the em: above the outline size
        Assert.DoesNotContain(l.RunSpan.ToArray(), r => r.Page == GlyphAtlas.Page);
        Assert.True(l.VertexCount > 50);
        t.Render = TextRender.Atlas; t.Changed();
        Assert.Equal(3 * 4, Draw(s, ppu: 2).VertexCount);
    }

    [Fact]
    public void TextSurvivesBothFileKinds()
    {
        var t = Text("שלום world", width: 333, sizing: TextSizing.Fixed);
        t.Height = 77; t.Align = TextAlign.Center; t.Overflow = TextOverflow.Ellipsis; t.Direction = TextDirection.RightToLeft;
        t.Styles[0].Fallbacks = new[] { "hebrew" };
        t.Styles.Add(new TextStyle { Name = "accent", Font = "default", Size = 20, Color = new Rgba(1, 0, 0, 1), LetterSpacing = 2 });
        t.Runs.Add(new TextRun(5, 5, 1));
        t.Modifiers.Add(new TextModifier { Unit = ModifierUnit.Words, Falloff = ModifierFalloff.Step, To = 0.5f, Rotation = 15, Tint = new Rgba(0, 1, 0, 1) });
        t.Path = new ShapeContour { Closed = true, Knots = new float[] { 0, 0, 0, 0, 0, 0, 100, 0, 100, 0, 100, 0, 50, 80, 50, 80, 50, 80 } };
        var d = Rig(t);
        d.FontFiles["display"] = "Display.ttf";
        var tl = new TextTimeline(2, 0, t, TextProperty.ModifierTint, 0);
        tl.SetKey(0, 0, new[] { 1f, 0, 0, 1 }); tl.SetKey(1, 1, new[] { 0f, 0, 1, 1 });
        var anim = new AnimationData("tint"); anim.Timelines.Add(tl); anim.Seal(); d.Animations.Add(anim);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var b = (TextAttachment)back.DefaultSkin!.Get(0, t.Name)!;
            Assert.Equal(t.Text, b.Text);
            Assert.Equal(333, b.Width); Assert.Equal(77, b.Height);
            Assert.Equal(TextAlign.Center, b.Align); Assert.Equal(TextOverflow.Ellipsis, b.Overflow); Assert.Equal(TextDirection.RightToLeft, b.Direction);
            Assert.Equal(2, b.Styles.Count); Assert.Equal("hebrew", b.Styles[0].Fallbacks[0]); Assert.Equal(2, b.Styles[1].LetterSpacing);
            Assert.Equal(new TextRun(5, 5, 1), b.Runs[0]);
            Assert.Equal(15, b.Modifiers[0].Rotation); Assert.Equal(ModifierFalloff.Step, b.Modifiers[0].Falloff);
            Assert.True(b.Path!.Closed); Assert.Equal(18, b.Path.Knots.Length);
            Assert.Equal("Display.ttf", back.FontFiles["display"]);
            var bt = back.Animations[0].Timelines.OfType<TextTimeline>().Single();
            Assert.Equal(TextProperty.ModifierTint, bt.Property);
        }
    }

    [Fact]
    public void ADataValueSetsTheText()
    {
        var t = Text("Score: 0");
        var d = Rig(t);
        var m = new DataModelData("hud");
        m.Values.Add(new DataValueDef("score", DataKind.Number) { Number = 7 });
        var b = new BindingData { Value = "score", Target = BindingTarget.SlotText, Name = "label" };
        b.Converters.Add(new ConverterData { Kind = ConverterKind.ToText, A = 0 });
        b.Converters.Add(new ConverterData { Kind = ConverterKind.Template, Text = "Score: {0}" });
        m.Bindings.Add(b);
        d.DataModels.Add(m);
        var s = new SkeletonInstance(d);
        var data = new DataInstance(s, m, null);
        data.Apply(0);
        Assert.Equal("Score: 7", s.Slots[0].ShownText);
        data.SetNumber("score", 12);
        data.Apply(0);
        Assert.Equal("Score: 12", s.Slots[0].ShownText);
        Assert.Equal("Score: 0", t.Text);
        var back = RigJson.Read(RigJson.Write(d));
        Assert.Equal(BindingTarget.SlotText, back.DataModels[0].Bindings[0].Target);
        Assert.Equal(BindingTarget.SlotText, RigBinary.Read(RigBinary.Write(d)).DataModels[0].Bindings[0].Target);
    }

    [Fact]
    public void GlyphSubsetsKeepOnlyWhatTheTextNeeds()
    {
        var chars = FontSubset.CharactersFor(new[] { "Héllo", "سلام" });
        Assert.Contains(0xFEB3, chars);                           // the Arabic letter's joining form
        var bytes = FontSubset.Make(Latin, chars);
        Assert.True(bytes.Length < Latin.Bytes.Length / 2, $"{bytes.Length} of {Latin.Bytes.Length} bytes");
        var cut = Font.Load(bytes, "cut");
        Assert.Equal(Latin.GlyphCount, cut.GlyphCount);
        Assert.Equal(Latin.Outline(Latin.GlyphIndex('é')).Length, cut.Outline(cut.GlyphIndex('é')).Length);   // a composite kept with its parts
        Assert.Empty(cut.Outline(cut.GlyphIndex('ß')));          // not used: empty
        Assert.Equal(Latin.Advance(Latin.GlyphIndex('ß')), cut.Advance(cut.GlyphIndex('ß')));
        Assert.Equal(-273, cut.Kerning(cut.GlyphIndex('F'), cut.GlyphIndex(',')));
    }

    [Fact]
    public void LatinWithNumbersKeepsItsOrderInHebrew()
    {
        var l = Lay(Text("על iPhone 7, בגרסה 1.0.6."));
        float X(int ch) => l.Glyphs.Single(g => g.Char == ch).X;
        string s = "על iPhone 7, בגרסה 1.0.6.";
        int i = s.IndexOf('i'), seven = s.IndexOf('7'), dot = s.Length - 1, one = s.IndexOf("1.0.6");
        Assert.True(X(i) < X(seven), "iPhone 7 reads left to right");
        Assert.True(X(seven) < X(s.IndexOf('ע')), "the Hebrew word read first is to its right");
        Assert.True(X(dot) < X(one), "the closing full stop ends the line at the left");
        Assert.True(X(one) < X(one + 4), "1.0.6 reads left to right");
    }

    static Font Nunito => _nunito ??= Font.Load(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory, "Fonts", "Nunito-VariableFont_wght.ttf")), "nunito");
    static Font? _nunito;

    [Fact]
    public void VariableFontAxesChangeTheLetters()
    {
        var wght = Nunito.Axes.Single(a => a.Tag == "wght");
        Assert.True(wght.Min <= wght.Default && wght.Default < wght.Max);
        var thin = Nunito.Instance(new System.Collections.Generic.Dictionary<string, float> { ["wght"] = wght.Min });
        var bold = Nunito.Instance(new System.Collections.Generic.Dictionary<string, float> { ["wght"] = wght.Max });
        Assert.Same(bold, Nunito.Instance(new System.Collections.Generic.Dictionary<string, float> { ["wght"] = wght.Max }));
        Assert.Same(Nunito, Nunito.Instance(new System.Collections.Generic.Dictionary<string, float> { ["wght"] = wght.Default }));
        int l = Nunito.GlyphIndex('l'), o = Nunito.GlyphIndex('o');
        // bold letters are wider and their strokes thicker
        Assert.True(bold.Advance(o) > thin.Advance(o), $"advance {thin.Advance(o)} -> {bold.Advance(o)}");
        float Width(Font f, int g) { var k = f.Outline(g)[0].Knots; float a = float.MaxValue, b = float.MinValue; for (int i = 2; i < k.Length; i += 6) { a = MathF.Min(a, k[i]); b = MathF.Max(b, k[i]); } return b - a; }
        Assert.True(Width(bold, l) > Width(thin, l) * 1.5f, $"the l's stroke {Width(thin, l)} -> {Width(bold, l)}");
        // a style's axes reach the layout, and both file kinds keep them
        Fonts.Register("nunito", Nunito);
        var t = Text("loop");
        t.Styles[0].Font = "nunito"; t.Styles[0].Axes["wght"] = wght.Max;
        var lay = Lay(t);
        Assert.Same(bold, lay.Glyphs[0].Font);
        var d = Rig(t);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
            Assert.Equal(wght.Max, ((TextAttachment)back.DefaultSkin!.Get(0, t.Name)!).Styles[0].Axes["wght"]);
    }
}
