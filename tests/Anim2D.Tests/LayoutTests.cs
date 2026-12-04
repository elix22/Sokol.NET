using System;
using System.Collections.Generic;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Layout and scrolling (plan M10): boxes, fitted slots, scrolling, virtual lists, keys, both file kinds.</summary>
public class LayoutTests
{
    /// <summary>A skeleton whose root bone is a layout box holding child boxes made by <paramref name="kids"/>.</summary>
    sealed class Rig
    {
        public readonly SkeletonData Data = new() { Name = "layout" };
        public readonly LayoutData Root;
        readonly SkinData _skin = new("default");

        public Rig(Action<LayoutData> root)
        {
            Data.Bones.Add(new BoneData(0, "root", null));
            Root = new LayoutData(Data.Bones[0]);
            root(Root);
            Data.Layouts.Add(Root);
            Data.Skins.Add(_skin); Data.DefaultSkin = _skin;
        }

        public LayoutData Box(string name, Action<LayoutData> set, string parent = "root")
        {
            var b = new BoneData(Data.Bones.Count, name, Data.FindBone(parent)!);
            Data.Bones.Add(b);
            var l = new LayoutData(b);
            set(l);
            Data.Layouts.Add(l);
            return l;
        }

        public void Show(string bone, Attachment a)
        {
            string name = Data.FindSlot(bone + "-slot") == null ? bone + "-slot" : bone + "-" + a.Name;
            var sd = new SlotData(Data.Slots.Count, name, Data.FindBone(bone)!) { AttachmentName = a.Name };
            Data.Slots.Add(sd);
            _skin.Set(sd.Index, a.Name, a);
        }

        public SkeletonInstance Make(float w, float h)
        {
            var s = new SkeletonInstance(Data) { LayoutWidth = w, LayoutHeight = h };
            s.UpdateWorldTransform();
            return s;
        }
    }

    static LaidBox B(SkeletonInstance s, string bone) => s.Layout!.Box(s.FindBone(bone)!.Data.Index);

    static TextAttachment Words(string text, float size = 20)
    {
        var t = new TextAttachment(text) { Text = text, Sizing = TextSizing.AutoHeight, FitLayout = true };
        t.Styles.Add(new TextStyle { Font = Fonts.Default, Size = size });
        return t;
    }

    [Fact]
    public void ARowSharesItsWidth()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Row; l.Padding = new Edges(10); l.GapX = 5; l.AlignItems = LayoutAlign.Stretch; });
        r.Box("icon", l => { l.WidthMode = LayoutSize.Fixed; l.Width = 40; l.HeightMode = LayoutSize.Fixed; l.Height = 40; });
        r.Box("title", l => { l.WidthMode = LayoutSize.Fill; });
        r.Box("badge", l => { l.WidthMode = LayoutSize.Fixed; l.Width = 30; });
        var s = r.Make(360, 60);
        Assert.Equal(10, B(s, "icon").X); Assert.Equal(40, B(s, "icon").Width);
        Assert.Equal(55, B(s, "title").X);
        Assert.Equal(360 - 10, B(s, "badge").X + B(s, "badge").Width, 3);
        Assert.Equal(360 - 20 - 40 - 30 - 10, B(s, "title").Width, 3);
        Assert.Equal(40, B(s, "title").Height);                       // stretched to the row (60 less the padding)
        // bones sit at their boxes' top lefts (y up)
        Assert.Equal(-10, s.FindBone("icon")!.Pose.Y);
    }

    [Fact]
    public void WrappedCardsTakeMoreRowsOnAPhone()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Row; l.Wrap = true; l.GapX = l.GapY = 10; l.Padding = new Edges(10); });
        for (int i = 0; i < 6; i++) r.Box("card" + i, l => { l.WidthMode = LayoutSize.Fixed; l.Width = 150; l.HeightMode = LayoutSize.Fixed; l.Height = 90; });
        var phone = r.Make(360, 800);
        var tablet = r.Make(1024, 768);
        // a phone: two to a row (150 + 10 + 150 fits 340), three rows; a tablet: all six in one row
        Assert.Equal(B(phone, "card0").Y, B(phone, "card1").Y);
        Assert.True(B(phone, "card2").Y > B(phone, "card1").Y);
        Assert.Equal(10 + 2 * (90 + 10), B(phone, "card4").Y, 3);
        Assert.Equal(B(tablet, "card0").Y, B(tablet, "card5").Y);
        Assert.Equal(10 + 5 * 160, B(tablet, "card5").X, 3);
    }

    [Fact]
    public void GridStackAndPins()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Grid; l.Columns = 3; l.GapX = 6; l.GapY = 4; });
        for (int i = 0; i < 5; i++) r.Box("cell" + i, l => { l.HeightMode = LayoutSize.Fixed; l.Height = 50; });
        r.Box("close", l => { l.Pinned = true; l.PinRight = 8; l.PinTop = 8; l.WidthMode = LayoutSize.Fixed; l.Width = 24; l.HeightMode = LayoutSize.Fixed; l.Height = 24; });
        var s = r.Make(300, 200);
        float cell = (300 - 12) / 3f;
        Assert.Equal(cell, B(s, "cell0").Width, 3);
        Assert.Equal(cell + 6, B(s, "cell1").X, 3);
        Assert.Equal(54, B(s, "cell3").Y, 3);                    // the second row
        Assert.Equal(300 - 8 - 24, B(s, "close").X, 3);
        Assert.Equal(8, B(s, "close").Y, 3);
    }

    [Fact]
    public void RightToLeftRowsStartAtTheRight()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Row; l.RightToLeft = true; l.GapX = 10; });
        r.Box("first", l => { l.WidthMode = LayoutSize.Fixed; l.Width = 50; });
        r.Box("second", l => { l.WidthMode = LayoutSize.Fixed; l.Width = 70; });
        var s = r.Make(400, 50);
        Assert.Equal(350, B(s, "first").X, 3);
        Assert.Equal(270, B(s, "second").X, 3);
    }

    [Fact]
    public void HugsTextAndFitsShapesAndText()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Column; l.Padding = new Edges(12); l.GapY = 8; l.AlignItems = LayoutAlign.Stretch; });
        r.Box("label", l => { });
        r.Show("label", Words("A heading that wraps onto two lines on a narrow phone", 24));
        r.Box("panel", l => { l.HeightMode = LayoutSize.Fixed; l.Height = 80; });
        var bg = new ShapeAttachment("bg") { Kind = ShapeKind.Rectangle, FitLayout = true, CornerRadius = 8 };
        bg.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        r.Show("panel", bg);
        var phone = r.Make(300, 600);
        var wide = r.Make(1000, 600);
        // the text's box hugs its lines: taller where it wraps
        Assert.True(B(phone, "label").Height > B(wide, "label").Height * 1.6f, $"{B(phone, "label").Height} vs {B(wide, "label").Height}");
        Assert.Equal(B(phone, "label").Y + B(phone, "label").Height + 8, B(phone, "panel").Y, 3);
        // the fitted rectangle is the panel's box; the fitted text is wrapped to its box
        var shown = phone.FindSlot("panel-slot")!.Shown(bg);
        Assert.Equal(276, shown.Width, 3); Assert.Equal(80, shown.Height, 3);
        Assert.Equal(138, shown.X, 3); Assert.Equal(-40, shown.Y, 3);
        var live = phone.FindSlot("label-slot")!.TextFor((TextAttachment)phone.FindSlot("label-slot")!.Attachment!);
        live.Refresh(phone.Data);
        Assert.True(live.Layout.Lines.Count >= 2 && live.Layout.Lines.All(l => l.Right - l.Left <= 276.01f));
    }

    [Fact]
    public void ScrollingDragsFlingsSpringsBackAndSnaps()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Column; l.Scroll = ScrollAxis.Vertical; l.GapY = 0; l.AlignItems = LayoutAlign.Stretch; });
        for (int i = 0; i < 20; i++) r.Box("row" + i, l => { l.HeightMode = LayoutSize.Fixed; l.Height = 50; });
        var s = r.Make(300, 400);
        var lay = s.Layout!;
        Assert.Equal(1000, B(s, "root").ContentHeight, 3);
        // a drag up by 120 (world y up: the finger moves down the screen = up in y... the box's y runs down)
        lay.Pointer(150, -300, StateMachineInstance.PointerPhase.Down, 0);
        for (int k = 1; k <= 6; k++) lay.Pointer(150, -300 + 20 * k, StateMachineInstance.PointerPhase.Move, k * 0.016f);
        Assert.Equal(120, lay.Scroll(0).Offset, 1);
        lay.Pointer(150, -180, StateMachineInstance.PointerPhase.Up, 0.1f);
        s.UpdateWorldTransform();
        Assert.Equal(50 - 120, B(s, "row1").Y, 1);                      // the rows moved with it
        // the fling goes on, then stops
        float before = lay.Scroll(0).Offset;
        for (int k = 0; k < 30; k++) lay.Step(1 / 60f);
        Assert.True(lay.Scroll(0).Offset > before + 20);
        // pulled past the end: it springs back to the end
        lay.ScrollTo(0, 900);
        for (int k = 0; k < 120; k++) lay.Step(1 / 60f);
        Assert.Equal(600, lay.Scroll(0).Offset, 1);
        // snapping: at rest on a row's edge
        r.Root.Snap = true;
        lay.ScrollTo(0, 137);
        for (int k = 0; k < 120; k++) { lay.Step(1 / 60f); s.UpdateWorldTransform(); }
        Assert.Equal(150, lay.Scroll(0).Offset, 0);
    }

    [Fact]
    public void ACarouselGoesRoundWithoutEnd()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Row; l.Scroll = ScrollAxis.Horizontal; l.Endless = true; l.GapX = 0; });
        for (int i = 0; i < 4; i++) r.Box("slide" + i, l => { l.WidthMode = LayoutSize.Fixed; l.Width = 300; l.HeightMode = LayoutSize.Fixed; l.Height = 200; });
        var s = r.Make(300, 200);
        s.Layout!.ScrollTo(0, 1200 + 300);              // past the end: slide 1 is in view again
        s.UpdateWorldTransform();
        Assert.Equal(0, B(s, "slide1").X, 1);
        Assert.True(B(s, "slide0").X >= -300 && B(s, "slide0").X <= 900);
    }

    [Fact]
    public void AVirtualListBuildsOnlyWhatIsInSight()
    {
        // the item: a tiny skeleton with a number value
        var item = new SkeletonData { Name = "row" };
        item.Bones.Add(new BoneData(0, "root", null));
        var im = new DataModelData("row");
        im.Values.Add(new DataValueDef("index", DataKind.Number));
        item.DataModels.Add(im);
        var r = new Rig(l => { l.Scroll = ScrollAxis.Vertical; l.WidthMode = LayoutSize.Fill; l.HeightMode = LayoutSize.Fill; });
        r.Data.Nested["row"] = item;
        var na = new NestedSkeletonAttachment("rows") { Skeleton = "row", StepY = -40, Model = "row" };
        r.Show("root", na);
        var itemModel = new DataModelData("item");
        itemModel.Values.Add(new DataValueDef("score", DataKind.Number));
        r.Data.DataModels.Add(itemModel);
        var m = new DataModelData("list");
        m.Values.Add(new DataValueDef("items", DataKind.List) { ItemModel = "item" });
        m.Bindings.Add(new BindingData { Value = "items", Target = BindingTarget.ListRepeat, Name = "root-slot" });
        r.Data.DataModels.Add(m);
        var s = r.Make(320, 400);
        var data = new DataInstance(s, m, null);
        data.GetList("items").Resize(1000);
        data.Apply(0); s.UpdateWorldTransform();
        var slot = s.FindSlot("root-slot")!;
        Assert.Equal(1000, slot.RepeatTotal);
        Assert.InRange(slot.Repeats.Count, 10, 14);                  // 400 / 40 in sight, one more each side
        Assert.Equal(40000, B(s, "root").ContentHeight, 1);
        // scrolled to the middle: the parts serve items there (their index values say so)
        s.Layout!.ScrollTo(0, 20000);
        data.Apply(0); s.UpdateWorldTransform();
        Assert.InRange(slot.RepeatFirst, 498, 500);
        Assert.Equal(slot.RepeatFirst, (int)slot.Repeats[0].Values!.GetNumber("index"));
        Assert.InRange(slot.Repeats.Count, 10, 14);
    }

    [Fact]
    public void KeysAndGamepadButtonsRunListeners()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        var m = new StateMachineData("ui");
        m.Values.Add(new ValueDef("presses", ValueKind.Number));
        var key = new ListenerData { Kind = ListenerKind.KeyDown, Key = 32 };
        key.Actions.Add(new ActionData { Kind = ActionKind.SetNumber, Name = "presses", Number = 1 });
        var pad = new ListenerData { Kind = ListenerKind.ButtonDown, Key = 0 };
        pad.Actions.Add(new ActionData { Kind = ActionKind.SetNumber, Name = "presses", Number = 2 });
        m.Listeners.Add(key); m.Listeners.Add(pad);
        var layer = new LayerData("base"); layer.States.Add(new StateData("Entry", StateKind.Entry)); m.Layers.Add(layer);
        d.StateMachines.Add(m);
        var s = new SkeletonInstance(d);
        var mi = new StateMachineInstance(s, m);
        Assert.False(mi.Key(65, true));
        Assert.True(mi.Key(32, true));
        Assert.Equal(1, mi.GetNumber("presses"));
        Assert.True(mi.GamepadButton(3, true));
        Assert.Equal(2, mi.GetNumber("presses"));
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            Assert.Equal(32, back.StateMachines[0].Listeners[0].Key);
            Assert.Equal(ListenerKind.ButtonDown, back.StateMachines[0].Listeners[1].Kind);
        }
    }

    [Fact]
    public void LayoutsSurviveBothFileKinds()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Grid; l.Columns = 4; l.GapX = 3; l.GapY = 7; l.Padding = new Edges(1, 2, 3, 4); l.Scroll = ScrollAxis.Vertical; l.Snap = true; l.RightToLeft = true; });
        r.Box("a", l => { l.WidthMode = LayoutSize.Fill; l.HeightMode = LayoutSize.Fixed; l.Height = 33; l.MaxWidth = 200; l.Aspect = 1.5f; l.Margin = new Edges(5); });
        r.Box("b", l => { l.Pinned = true; l.PinLeft = 4; l.PinBottom = 6; });
        var bg = new ShapeAttachment("bg") { Kind = ShapeKind.Rectangle, FitLayout = true };
        r.Show("a", bg);
        var img = new RegionAttachment("frame") { FitLayout = true, Slice = new Edges(8, 9, 10, 11), Width = 32, Height = 32 };
        r.Show("b", img);
        var txt = Words("hi");
        r.Show("b", txt);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(r.Data)), RigBinary.Read(RigBinary.Write(r.Data)) })
        {
            var root = back.FindLayout(back.FindBone("root")!)!;
            Assert.Equal(LayoutDirection.Grid, root.Direction); Assert.Equal(4, root.Columns); Assert.Equal(7, root.GapY);
            Assert.Equal(4, root.Padding.Bottom); Assert.True(root.Snap && root.RightToLeft); Assert.Equal(ScrollAxis.Vertical, root.Scroll);
            var a = back.FindLayout(back.FindBone("a")!)!;
            Assert.Equal(LayoutSize.Fill, a.WidthMode); Assert.Equal(33, a.Height); Assert.Equal(200, a.MaxWidth); Assert.Equal(1.5f, a.Aspect); Assert.Equal(5, a.Margin.Left);
            var b = back.FindLayout(back.FindBone("b")!)!;
            Assert.True(b.Pinned); Assert.Equal(4, b.PinLeft); Assert.True(float.IsNaN(b.PinTop)); Assert.Equal(6, b.PinBottom);
            Assert.True(((ShapeAttachment)back.DefaultSkin!.Get(0, "bg")!).FitLayout);
            var f = (RegionAttachment)back.DefaultSkin.Get(1, "frame")!;
            Assert.True(f.FitLayout); Assert.Equal(11, f.Slice.Bottom);
            Assert.True(((TextAttachment)back.DefaultSkin.Get(2, "hi")!).FitLayout);
        }
    }

    [Fact]
    public void AScrollingVirtualListMakesNoPartsAndLaysPlainLabelsOutWithoutAllocating()
    {
        // the rows: a label bound to the row's index through a template ("Row 12"); the window grows and shrinks by a row
        // as the list scrolls: the parts it gives back are kept and used again (before: a part made and dropped each time)
        var item = new SkeletonData { Name = "row" };
        item.Bones.Add(new BoneData(0, "root", null));
        var skin = new SkinData("default"); item.Skins.Add(skin); item.DefaultSkin = skin;
        var label = Words("Row");
        label.Sizing = TextSizing.AutoWidth; label.FitLayout = false;
        item.Slots.Add(new SlotData(0, "label", item.Bones[0]) { AttachmentName = label.Name });
        skin.Set(0, label.Name, label);
        var im = new DataModelData("row");
        im.Values.Add(new DataValueDef("index", DataKind.Number));
        var b = new BindingData { Value = "index", Target = BindingTarget.SlotText, Name = "label" };
        b.Converters.Add(new ConverterData { Kind = ConverterKind.ToText, A = 0 });
        b.Converters.Add(new ConverterData { Kind = ConverterKind.Template, Text = "Row {0}" });
        im.Bindings.Add(b);
        item.DataModels.Add(im);
        var r = new Rig(l => { l.Scroll = ScrollAxis.Vertical; });
        r.Data.Nested["row"] = item;
        r.Show("root", new NestedSkeletonAttachment("rows") { Skeleton = "row", StepY = -44, Model = "row" });
        var itemModel = new DataModelData("item");
        itemModel.Values.Add(new DataValueDef("score", DataKind.Number));
        r.Data.DataModels.Add(itemModel);
        var m = new DataModelData("list");
        m.Values.Add(new DataValueDef("items", DataKind.List) { ItemModel = "item" });
        m.Bindings.Add(new BindingData { Value = "items", Target = BindingTarget.ListRepeat, Name = "root-slot" });
        r.Data.DataModels.Add(m);
        var s = r.Make(360, 300);
        var data = new DataInstance(s, m, null);
        data.GetList("items").Resize(5000);
        var slot = s.FindSlot("root-slot")!;
        var draw = new DrawList { PixelsPerUnit = 1 };
        var parts = new HashSet<NestedPart>();
        float off = 0;
        void Frame(float step)
        {
            off += step;
            s.Layout!.ScrollTo(0, off);
            data.Apply(1 / 60f); s.Animate(1 / 60f); s.UpdateWorldTransform();
            draw.Clear(); draw.Add(s);
            foreach (var p in slot.Repeats) parts.Add(p);
        }
        for (int i = 0; i < 400; i++) Frame(i % 2 == 0 ? 7 : 13);      // every place in a row seen: parts and labels made
        int made = parts.Count;
        Assert.InRange(made, 7, 12);                                     // the most ever in sight (and a row each side)
        // a slow scroll: rows move, the window grows and shrinks, a label changes now and then: nothing new but the labels' text
        long best = long.MaxValue;
        for (int w = 0; w < 3; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) Frame(3);
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.InRange(best / 60, 0, 40);                               // a few new "Row n" strings in a second, nothing else
        Assert.Equal(made, parts.Count);                                 // no part made while scrolling
    }

    [Fact]
    public void ListRowsLaidOutThemselvesTakeTheListsWidth()
    {
        // the row: its root a box as wide as it is given and 36 high, a bar fitted to it
        var item = new SkeletonData { Name = "row" };
        item.Bones.Add(new BoneData(0, "root", null));
        item.Layouts.Add(new LayoutData(item.Bones[0]) { WidthMode = LayoutSize.Fill, HeightMode = LayoutSize.Fixed, Height = 36 });
        var skin = new SkinData("default");
        item.Skins.Add(skin); item.DefaultSkin = skin;
        var bar = new ShapeAttachment("bar") { Kind = ShapeKind.Rectangle, FitLayout = true };
        bar.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(1, 1, 1, 1)) });
        item.Slots.Add(new SlotData(0, "bar", item.Bones[0]) { AttachmentName = "bar" });
        skin.Set(0, "bar", bar);
        var im = new DataModelData("row");
        im.Values.Add(new DataValueDef("index", DataKind.Number));
        item.DataModels.Add(im);
        var r = new Rig(l => { l.Scroll = ScrollAxis.Vertical; });
        r.Data.Nested["row"] = item;
        r.Show("root", new NestedSkeletonAttachment("rows") { Skeleton = "row", X = 8, Y = -6, StepY = -44, Model = "row" });
        var itemModel = new DataModelData("item");
        itemModel.Values.Add(new DataValueDef("score", DataKind.Number));
        r.Data.DataModels.Add(itemModel);
        var m = new DataModelData("list");
        m.Values.Add(new DataValueDef("items", DataKind.List) { ItemModel = "item" });
        m.Bindings.Add(new BindingData { Value = "items", Target = BindingTarget.ListRepeat, Name = "root-slot" });
        r.Data.DataModels.Add(m);
        foreach (var (w, rowW) in new[] { (360f, 344f), (1024f, 1008f) })
        {
            var s = r.Make(w, 640);
            var data = new DataInstance(s, m, null);
            data.GetList("items").Resize(100);
            data.Apply(0); s.UpdateWorldTransform();
            var part = s.FindSlot("root-slot")!.Repeats[0].Skeleton;
            Assert.Equal(rowW, B(part, "root").Width, 1);
            Assert.Equal(36, B(part, "root").Height, 1);                 // fixed: not the screen's height
            Assert.Equal(rowW, part.FindSlot("bar")!.LiveFor(bar).Values[3], 1);
        }
    }

    [Fact]
    public void AListsScrollBarIsCutByThePageAroundIt()
    {
        // a scrolling list running past the bottom of a scrolling phone page: its bar is cut at the list and at the page
        var r = new Rig(l => { l.Direction = LayoutDirection.Column; l.Scroll = ScrollAxis.Vertical; l.Padding = new Edges(10); l.AlignItems = LayoutAlign.Stretch; });
        r.Box("head", l => { l.HeightMode = LayoutSize.Fixed; l.Height = 500; });
        r.Box("list", l => { l.HeightMode = LayoutSize.Fixed; l.Height = 300; l.Scroll = ScrollAxis.Vertical; l.Direction = LayoutDirection.Column; });
        for (int i = 0; i < 20; i++) r.Box("row" + i, l => { l.HeightMode = LayoutSize.Fixed; l.Height = 44; l.WidthMode = LayoutSize.Fixed; l.Width = 100; }, "list");
        var s = r.Make(360, 640);
        int list = s.FindBone("list")!.Data.Index;
        s.Layout!.ScrollTo(list, 500);
        s.Layout.Scroll(list).Shown = 1;
        s.UpdateWorldTransform();
        var draw = new DrawList { PixelsPerUnit = 1 };
        draw.Add(s);
        var bar = draw.RunSpan[^1];                                   // the bars come last
        Assert.True(bar.Scissor);
        Assert.Equal(-640, bar.ScissorY0, 2); Assert.Equal(-510, bar.ScissorY1, 2);   // the page's bottom, the list's top
        Assert.Equal(10, bar.ScissorX0, 2); Assert.Equal(350, bar.ScissorX1, 2);
        // the thumb runs along the part in sight (y -510 .. -640), not the whole list: scrolled to the end it sits at the
        // bottom of what is seen, never below it
        float Lowest(DrawList dl) { var r = dl.RunSpan[^1]; float m = float.MaxValue; for (int v = r.VertexStart; v < r.VertexStart + 4; v++) m = MathF.Min(m, dl.Vertices[v].Y); return m; }
        float Highest(DrawList dl) { var r = dl.RunSpan[^1]; float m = float.MinValue; for (int v = r.VertexStart; v < r.VertexStart + 4; v++) m = MathF.Max(m, dl.Vertices[v].Y); return m; }
        s.Layout.ScrollTo(list, 880 - 300);
        s.UpdateWorldTransform();
        draw.Clear(); draw.Add(s);
        Assert.Equal(-638, Lowest(draw), 1);
        s.Layout.ScrollTo(list, 0);
        s.UpdateWorldTransform();
        draw.Clear(); draw.Add(s);
        Assert.Equal(-512, Highest(draw), 1);
    }

    [Fact]
    public void AClippingBoxInAScrollingPageClipsItsOwnSlotsToItself()
    {
        // a list (clips) inside a page that scrolls: the list's slots are cut at the list, not only at the page
        var r = new Rig(l => { l.Direction = LayoutDirection.Column; l.Scroll = ScrollAxis.Vertical; l.Padding = new Edges(10); l.AlignItems = LayoutAlign.Stretch; });
        r.Box("head", l => { l.HeightMode = LayoutSize.Fixed; l.Height = 100; });
        r.Box("list", l => { l.HeightMode = LayoutSize.Fixed; l.Height = 200; l.Clip = true; });
        var bg = new ShapeAttachment("bg") { Kind = ShapeKind.Rectangle, FitLayout = true };
        bg.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(0.2f, 0.3f, 0.4f, 1)) });
        r.Show("list", bg);
        var s = r.Make(360, 640);
        var list = new DrawList { PixelsPerUnit = 1 };
        list.Add(s);
        var run = list.RunSpan.ToArray().Single(x => x.Scissor);
        // the list's box: x 10..350, y -110..-310 (boxes go down from the root's top left)
        Assert.Equal(10, run.ScissorX0, 2); Assert.Equal(350, run.ScissorX1, 2);
        Assert.Equal(-310, run.ScissorY0, 2); Assert.Equal(-110, run.ScissorY1, 2);
        // scrolled 150 up: the list's top is cut by the page's top (y 0)
        s.Layout!.ScrollTo(0, 150);
        s.UpdateWorldTransform();
        list.Clear(); list.Add(s);
        run = list.RunSpan.ToArray().Single(x => x.Scissor);
        Assert.Equal(-160, run.ScissorY0, 2); Assert.Equal(0, run.ScissorY1, 2);
    }

    [Fact]
    public void LayingOutAndScrollingAllocateNothingPerFrame()
    {
        var r = new Rig(l => { l.Direction = LayoutDirection.Column; l.Scroll = ScrollAxis.Vertical; l.GapY = 4; l.Padding = new Edges(8); l.AlignItems = LayoutAlign.Stretch; });
        for (int i = 0; i < 30; i++)
        {
            r.Box("row" + i, l => { l.Direction = LayoutDirection.Row; l.HeightMode = LayoutSize.Fixed; l.Height = 44; l.GapX = 6; });
            var bg = new ShapeAttachment("bg" + i) { Kind = ShapeKind.Rectangle, FitLayout = true };
            bg.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(0.2f, 0.3f, 0.4f, 1)) });
            r.Show("row" + i, bg);
            r.Box("label" + i, l => { l.WidthMode = LayoutSize.Fill; }, "row" + i);
            r.Show("label" + i, Words("Row " + i));
        }
        var s = r.Make(360, 640);
        var list = new DrawList { PixelsPerUnit = 1 };
        void Frame(int k)
        {
            s.Layout!.ScrollTo(0, (k * 7) % 900);
            s.Layout.Step(1 / 60f);
            s.UpdateWorldTransform();
            list.Clear(); list.Add(s);
        }
        for (int k = 0; k < 200; k++) Frame(k);       // every scroll place seen once: text and shapes made
        long best = long.MaxValue;
        for (int w = 0; w < 3; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 129; k++) Frame(k);
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, best);
        Assert.Contains(list.RunSpan.ToArray(), run => run.Scissor);
    }

    [Fact]
    public void ASlicedImageKeepsItsCorners()
    {
        var page = new TexturePage { Width = 64, Height = 64 };
        var region = new TextureRegion { Page = page, X = 0, Y = 0, W = 64, H = 64 };
        var r = new Rig(l => { l.WidthMode = LayoutSize.Fixed; l.Width = 300; l.HeightMode = LayoutSize.Fixed; l.Height = 100; });
        var img = new RegionAttachment("panel") { Region = region, Width = 64, Height = 64, FitLayout = true, Slice = new Edges(16) };
        img.UpdateGeometry();
        r.Show("root", img);
        var s = r.Make(300, 100);
        var l = new DrawList { PixelsPerUnit = 1 };
        l.Add(s);
        Assert.Equal(16, l.VertexCount);
        var v = l.Vertices.ToArray();
        // the second column of points is 16 units in, at the slice's own texture place (16 / 64)
        Assert.Equal(16, v[1].X, 3); Assert.Equal(0.25f, v[1].U, 3);
        Assert.Equal(284, v[2].X, 3); Assert.Equal(300, v[3].X, 3);
    }

}
