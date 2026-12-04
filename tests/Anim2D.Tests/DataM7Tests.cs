using System;
using System.Collections.Generic;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>M7: text, choice, image and list values, text converters, nested parts with values, lists that repeat a part.</summary>
public class DataM7Tests
{
    static readonly TexturePage Page = new() { ImagePath = "x.png", Width = 64, Height = 64 };

    static RegionAttachment Image(string name)
    {
        var r = new RegionAttachment(name) { Region = new TextureRegion { Page = Page, Name = name, W = 8, H = 8, OriginalW = 8, OriginalH = 8 }, Width = 8, Height = 8 };
        r.UpdateGeometry();
        return r;
    }

    // A "badge": a bar bone scaled by its score, an icon slot showing an image by name, and a machine that reads its index.
    static SkeletonData Badge()
    {
        var d = new SkeletonData { Name = "badge" };
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "bar", d.Bones[0]) { Length = 10 });
        d.Slots.Add(new SlotData(0, "icon", d.Bones[0]) { AttachmentName = "star" });
        var skin = new SkinData("default");
        skin.Set(0, "star", Image("star"));
        skin.Set(0, "heart", Image("heart"));
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var machine = new StateMachineData("badge");
        machine.Values.Add(new ValueDef("level", ValueKind.Number));
        var layer = new LayerData("l"); layer.States.Add(new StateData("Entry", StateKind.Entry)); machine.Layers.Add(layer);
        d.StateMachines.Add(machine);
        var model = new DataModelData("badge");
        model.Values.Add(new DataValueDef("score", DataKind.Number) { Number = 1 });
        model.Values.Add(new DataValueDef("icon", DataKind.Image) { Text = "star" });
        model.Values.Add(new DataValueDef("index", DataKind.Number));
        model.Bindings.Add(new BindingData { Value = "score", Target = BindingTarget.BoneScaleX, Name = "bar" });
        model.Bindings.Add(new BindingData { Value = "icon", Target = BindingTarget.SlotAttachment, Name = "icon" });
        model.Bindings.Add(new BindingData { Value = "index", Target = BindingTarget.MachineNumber, Name = "level", Machine = "badge" });
        d.DataModels.Add(model);
        return d;
    }

    // A HUD: a row of badges repeated from a list, one more badge on its own, a digit slot and a mood slot.
    static SkeletonData Hud()
    {
        var d = new SkeletonData { Name = "hud" };
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "row", d.Bones[0]) { X = 100 });
        d.Slots.Add(new SlotData(0, "list", d.Bones[1]) { AttachmentName = "badge" });
        d.Slots.Add(new SlotData(1, "hero", d.Bones[0]) { AttachmentName = "badge" });
        d.Slots.Add(new SlotData(2, "digit", d.Bones[0]));
        d.Slots.Add(new SlotData(3, "title", d.Bones[0]));
        var skin = new SkinData("default");
        skin.Set(0, "badge", new NestedSkeletonAttachment("badge") { Skeleton = "badge", Machine = "badge", StepX = 50 });
        skin.Set(1, "badge", new NestedSkeletonAttachment("badge") { Skeleton = "badge", Machine = "badge", Y = -40 });
        for (int i = 0; i < 10; i++) skin.Set(2, "n00" + i, Image("n00" + i));
        skin.Set(3, "happy", Image("happy"));
        skin.Set(3, "sad", Image("sad"));
        d.Skins.Add(skin); d.DefaultSkin = skin;

        var item = new DataModelData("item");
        item.Values.Add(new DataValueDef("score", DataKind.Number) { Number = 0.5f });
        item.Values.Add(new DataValueDef("icon", DataKind.Image) { Text = "star" });
        d.DataModels.Add(item);

        var hud = new DataModelData("hud");
        hud.Values.Add(new DataValueDef("items", DataKind.List) { ItemModel = "item", Number = 2 });
        hud.Values.Add(new DataValueDef("level", DataKind.Number) { Number = 3 });
        hud.Values.Add(new DataValueDef("mood", DataKind.Choice) { Options = new[] { "happy", "sad" } });
        hud.Values.Add(new DataValueDef("heroScore", DataKind.Number) { Number = 0.25f });
        hud.Values.Add(new DataValueDef("heroBack", DataKind.Number));
        hud.Values.Add(new DataValueDef("count", DataKind.Number));
        hud.Bindings.Add(new BindingData { Value = "items", Target = BindingTarget.ListRepeat, Name = "list" });
        var digit = new BindingData { Value = "level", Target = BindingTarget.SlotAttachment, Name = "digit" };
        digit.Converters.Add(new ConverterData { Kind = ConverterKind.ToText, A = 0 });
        digit.Converters.Add(new ConverterData { Kind = ConverterKind.Pad, A = 3, Text = "0" });
        digit.Converters.Add(new ConverterData { Kind = ConverterKind.Template, Text = "n{0}" });
        hud.Bindings.Add(digit);
        hud.Bindings.Add(new BindingData { Value = "mood", Target = BindingTarget.SlotAttachment, Name = "title" });
        hud.Bindings.Add(new BindingData { Value = "heroScore", Target = BindingTarget.NestedValue, Name = "hero", Inner = "score" });
        var back = new BindingData { Value = "heroBack", Target = BindingTarget.NestedValue, Name = "hero", Inner = "score", Direction = BindingDirection.ToSource };
        back.Converters.Add(new ConverterData { Kind = ConverterKind.Multiply, A = 100 });
        hud.Bindings.Add(back);
        hud.Bindings.Add(new BindingData { Value = "count", Target = BindingTarget.ListSize, Name = "items", Direction = BindingDirection.ToSource });
        d.DataModels.Add(hud);
        d.Nested["badge"] = Badge();
        return d;
    }

    static (SkeletonInstance s, DataInstance data) Make()
    {
        var d = Hud();
        var s = new SkeletonInstance(d);
        var data = new DataInstance(s, d.DataModels.Find(m => m.Name == "hud")!);
        return (s, data);
    }

    static void Frame(SkeletonInstance s, DataInstance data, float dt = 1 / 60f)
    {
        s.Animate(dt);
        data.Apply(dt);
        s.UpdateWorldTransform();
    }

    [Fact]
    public void A_number_made_text_and_a_choice_pick_the_image_a_slot_shows()
    {
        var (s, data) = Make();
        Frame(s, data);
        Assert.Equal("n003", s.Slots[2].Attachment?.Name);          // 3 -> "3" -> "003" -> "n003"
        Assert.Equal("happy", s.Slots[3].Attachment?.Name);
        data.SetNumber("level", 7.4f);
        data.SetText("mood", "sad");
        Frame(s, data);
        Assert.Equal("n007", s.Slots[2].Attachment?.Name);
        Assert.Equal("sad", s.Slots[3].Attachment?.Name);
        Assert.Equal(1, data.GetNumber("mood"));                      // a choice's number is its option's index
        data.SetText("mood", "angry");                                // not an option: ignored
        Assert.Equal("sad", data.GetText("mood"));
        data.SetNumber("mood", 0);
        Assert.Equal("happy", data.GetText("mood"));
        data.SetNumber("level", 42);                                  // no image "n042": the slot shows nothing
        Frame(s, data);
        Assert.Null(s.Slots[2].Attachment);
    }

    [Fact]
    public void Text_converters_trim_parse_pad_and_count()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        var m = new DataModelData("m");
        m.Values.Add(new DataValueDef("label", DataKind.Text) { Text = "  42 " });
        m.Values.Add(new DataValueDef("word", DataKind.Text) { Text = "abcd" });
        m.Values.Add(new DataValueDef("shown", DataKind.Text));
        var x = new BindingData { Value = "label", Target = BindingTarget.BoneX, Name = "root" };
        x.Converters.Add(new ConverterData { Kind = ConverterKind.Trim });
        x.Converters.Add(new ConverterData { Kind = ConverterKind.ToNumber });
        m.Bindings.Add(x);
        var y = new BindingData { Value = "word", Target = BindingTarget.BoneY, Name = "root" };
        y.Converters.Add(new ConverterData { Kind = ConverterKind.ListLength });
        m.Bindings.Add(y);
        // The file reports the root's turn as text: "turned 12.5" padded right to 12 with dots.
        var back = new BindingData { Value = "shown", Target = BindingTarget.BoneRotation, Name = "root", Direction = BindingDirection.ToSource };
        back.Converters.Add(new ConverterData { Kind = ConverterKind.ToText, A = 1 });
        back.Converters.Add(new ConverterData { Kind = ConverterKind.Template, Text = "turned {0}" });
        back.Converters.Add(new ConverterData { Kind = ConverterKind.Pad, A = 14, B = 1, Text = "." });
        m.Bindings.Add(back);
        d.DataModels.Add(m);
        var s = new SkeletonInstance(d);
        var data = new DataInstance(s, m);
        s.Bones[0].Pose.Rotation = 12.5f;
        data.Apply(0);
        Assert.Equal(42, s.Bones[0].Pose.X);
        Assert.Equal(4, s.Bones[0].Pose.Y);
        Assert.Equal("turned 12.5...", data.GetText("shown"));
        data.SetText("label", "oops");                               // not a number: 0
        data.Apply(0);
        Assert.Equal(0, s.Bones[0].Pose.X);
    }

    [Fact]
    public void Values_are_found_by_path_through_lists_and_list_changes_are_observed()
    {
        var (_, data) = Make();
        var items = data.GetList("items");
        Assert.Equal(2, items.Count);                                 // the start count from the file
        Assert.Equal(0.5f, data.GetNumber("items/1/score"));
        data.SetNumber("items/1/score", 0.9f);
        Assert.Equal(0.9f, items[1].GetNumber("score"));
        var seen = new List<string>();
        data.Observe("items", n => seen.Add(n));
        items.Add().SetText("icon", "heart");
        Assert.Equal("heart", data.GetText("items/2/icon"));
        items.RemoveAt(0);
        Assert.Equal(new[] { "items", "items" }, seen);
        Assert.Throws<ArgumentException>(() => data.GetNumber("items/7/score"));
        Assert.Throws<ArgumentException>(() => data.GetNumber("items/x/score"));
        Assert.Throws<ArgumentException>(() => data.GetNumber("level/0/score"));
        Assert.Throws<ArgumentException>(() => data.GetNumber("items/0/nothing"));
    }

    [Fact]
    public void A_list_repeats_a_nested_part_per_item_and_each_copy_follows_its_item()
    {
        var (s, data) = Make();
        var items = data.GetList("items");
        items[0].SetNumber("score", 0.2f);
        items[1].SetNumber("score", 0.8f);
        items[1].SetText("icon", "heart");
        Frame(s, data);
        Frame(s, data);                                               // a value set by the parent reaches the part's own bindings next frame
        var list = s.Slots[0];
        Assert.True(list.Repeating);
        Assert.Null(list.Nested);
        Assert.Equal(2, list.Repeats.Count);
        Assert.Equal(100, list.Repeats[0].Skeleton.Bones[0].WorldX, 1e-3f);
        Assert.Equal(150, list.Repeats[1].Skeleton.Bones[0].WorldX, 1e-3f);   // one step further on
        Assert.Equal(0.2f, list.Repeats[0].Skeleton.Bones[1].Pose.ScaleX, 1e-5f);
        Assert.Equal(0.8f, list.Repeats[1].Skeleton.Bones[1].Pose.ScaleX, 1e-5f);
        Assert.Equal("heart", list.Repeats[1].Skeleton.Slots[0].Attachment?.Name);
        Assert.Equal(1, list.Repeats[1].Machine!.GetNumber("level"));         // its index reached its own state machine

        var draw = new DrawList();
        draw.Add(s);
        int two = draw.IndexCount;
        items.Add();
        Frame(s, data);
        draw.Clear(); draw.Add(s);
        Assert.Equal(3, list.Repeats.Count);
        Assert.Equal(two + 6, draw.IndexCount);                       // one more badge image

        items.RemoveAt(0);                                            // the copies stay; their values follow the items
        Frame(s, data); Frame(s, data);
        Assert.Equal(2, list.Repeats.Count);
        Assert.Equal(0.8f, list.Repeats[0].Skeleton.Bones[1].Pose.ScaleX, 1e-5f);
        Assert.Equal(0, list.Repeats[0].Machine!.GetNumber("level"));
        Assert.Equal(2, data.GetNumber("count"));                     // the list's length reported back
    }

    [Fact]
    public void A_parent_sets_and_reads_the_values_of_a_nested_part()
    {
        var (s, data) = Make();
        Frame(s, data); Frame(s, data);
        var hero = s.Slots[1].Part!;
        Assert.Equal(0.25f, hero.Values!.GetNumber("score"));
        Assert.Equal(0.25f, hero.Skeleton.Bones[1].Pose.ScaleX, 1e-5f);
        Assert.Equal(25, data.GetNumber("heroBack"), 1e-3f);
        hero.Values.SetNumber("score", 0.6f);                         // the part's own value, as its listener would set it
        data.SetNumber("heroScore", 0.6f);
        Frame(s, data);
        Assert.Equal(60, data.GetNumber("heroBack"), 1e-3f);
    }

    [Fact]
    public void A_number_sets_how_many_items_a_list_has()
    {
        var d = Hud();
        var hud = d.DataModels.Find(m => m.Name == "hud")!;
        hud.Bindings.RemoveAll(b => b.Target == BindingTarget.ListSize);
        hud.Bindings.Add(new BindingData { Value = "count", Target = BindingTarget.ListSize, Name = "items" });
        var s = new SkeletonInstance(d);
        var data = new DataInstance(s, hud);
        data.SetNumber("count", 5);
        Frame(s, data);
        Assert.Equal(5, data.GetList("items").Count);
        Frame(s, data);
        Assert.Equal(5, s.Slots[0].Repeats.Count);
    }

    [Fact]
    public void Bad_lists_and_list_targets_are_reported_when_made()
    {
        var d = Hud();
        d.DataModels.Find(m => m.Name == "hud")!.Values[0].ItemModel = "nothing";
        Assert.Throws<ArgumentException>(() => new DataInstance(new SkeletonInstance(d), d.DataModels.Find(m => m.Name == "hud")!));
        d = Hud();
        d.DataModels.Find(m => m.Name == "hud")!.Bindings.Add(new BindingData { Value = "level", Target = BindingTarget.ListRepeat, Name = "list" });
        Assert.Throws<ArgumentException>(() => new DataInstance(new SkeletonInstance(d), d.DataModels.Find(m => m.Name == "hud")!));
    }

    [Fact]
    public void The_new_values_bindings_and_parts_save_and_load_in_both_file_kinds()
    {
        var d = Hud();
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var hud = back.DataModels.Find(m => m.Name == "hud")!;
            Assert.Equal(DataKind.List, hud.Values[0].Kind);
            Assert.Equal("item", hud.Values[0].ItemModel);
            Assert.Equal(2, hud.Values[0].Number);
            Assert.Equal(new[] { "happy", "sad" }, hud.Values[2].Options);
            Assert.Equal(DataKind.Image, back.DataModels.Find(m => m.Name == "item")!.Values[1].Kind);
            Assert.Equal(BindingTarget.ListRepeat, hud.Bindings[0].Target);
            Assert.Equal(new[] { ConverterKind.ToText, ConverterKind.Pad, ConverterKind.Template }, hud.Bindings[1].Converters.ConvertAll(c => c.Kind));
            Assert.Equal("0", hud.Bindings[1].Converters[1].Text);
            Assert.Equal("n{0}", hud.Bindings[1].Converters[2].Text);
            Assert.Equal("score", hud.Bindings[3].Inner);
            Assert.Equal(BindingTarget.ListSize, hud.Bindings[5].Target);
            var a = Assert.IsType<NestedSkeletonAttachment>(back.DefaultSkin!.Get(0, "badge"));
            Assert.Equal("badge", a.Machine); Assert.Equal(50, a.StepX); Assert.Null(a.Model);
            // And it runs.
            back.Nested["badge"] = Badge();
            var s = new SkeletonInstance(back);
            var data = new DataInstance(s, hud);
            Frame(s, data);
            Assert.Equal(2, s.Slots[0].Repeats.Count);
            Assert.Equal("n003", s.Slots[2].Attachment?.Name);
        }
    }

    [Fact]
    public void Steady_values_allocate_nothing_per_frame_with_text_converters_and_repeated_parts()
    {
        var (s, data) = Make();
        var draw = new DrawList();
        for (int i = 0; i < 30; i++) { Frame(s, data); draw.Clear(); draw.Add(s); }
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) { Frame(s, data); draw.Clear(); draw.Add(s); }
        long per = (GC.GetAllocatedBytesForCurrentThread() - a0) / 600;
        Assert.True(per == 0, $"{per} bytes a frame");
    }
}

public class NestedPointerTests
{
    // Each badge has a hit shape over its image and a listener that fires "picked" when clicked.
    static SkeletonData Clickable()
    {
        var d = new SkeletonData { Name = "hud" };
        d.Bones.Add(new BoneData(0, "root", null));
        d.Slots.Add(new SlotData(0, "list", d.Bones[0]) { AttachmentName = "badge" });
        var skin = new SkinData("default");
        skin.Set(0, "badge", new NestedSkeletonAttachment("badge") { Skeleton = "badge", Machine = "badge", StepX = 50 });
        d.Skins.Add(skin); d.DefaultSkin = skin;
        var hud = new DataModelData("hud");
        hud.Values.Add(new DataValueDef("items", DataKind.List) { ItemModel = "item", Number = 3 });
        hud.Bindings.Add(new BindingData { Value = "items", Target = BindingTarget.ListRepeat, Name = "list" });
        d.DataModels.Add(new DataModelData("item"));
        d.DataModels.Add(hud);
        var machine = new StateMachineData("hud");
        var layer = new LayerData("l"); layer.States.Add(new StateData("Entry", StateKind.Entry)); machine.Layers.Add(layer);
        d.StateMachines.Add(machine);

        var b = new SkeletonData { Name = "badge" };
        b.Bones.Add(new BoneData(0, "root", null));
        b.Slots.Add(new SlotData(0, "hit", b.Bones[0]) { AttachmentName = "hit" });
        var bs = new SkinData("default");
        var shape = new HitShapeAttachment("hit");
        shape.SetShape(HitShapeKind.Rectangle, 0, 0, 20, 20, 0);
        bs.Set(0, "hit", shape);
        b.Skins.Add(bs); b.DefaultSkin = bs;
        var bm = new StateMachineData("badge");
        var bl = new LayerData("l"); bl.States.Add(new StateData("Entry", StateKind.Entry)); bm.Layers.Add(bl);
        var click = new ListenerData { Target = "hit", Kind = ListenerKind.Click };
        click.Actions.Add(new ActionData { Kind = ActionKind.Event, Name = "picked" });
        bm.Listeners.Add(click);
        b.StateMachines.Add(bm);
        b.DataModels.Add(new DataModelData("badge"));
        d.Nested["badge"] = b;
        return d;
    }

    [Fact]
    public void A_tap_on_one_copy_of_a_repeated_part_reaches_its_machine_and_the_parent_hears_which()
    {
        var d = Clickable();
        var s = new SkeletonInstance(d);
        var m = new StateMachineInstance(s, d.StateMachines[0]);
        m.Bound = new DataInstance(s, d.DataModels[1], new[] { m });
        m.Update(1 / 60f); m.Update(1 / 60f);
        Assert.Equal(3, s.Slots[0].Repeats.Count);
        Assert.Equal(StateMachineInstance.PointerResult.Blocked, m.Pointer(0, 101, 1, StateMachineInstance.PointerPhase.Down));   // the third badge, at x 100
        m.Pointer(0, 101, 1, StateMachineInstance.PointerPhase.Up);
        m.Update(1 / 60f);
        Assert.Contains("list/2/picked", m.Events);
        Assert.Equal(StateMachineInstance.PointerResult.Miss, m.Pointer(0, 30, 1, StateMachineInstance.PointerPhase.Down));       // between badges
    }

    // The parent's own hit shape over the first badge (x 0), with a listener of the given phase and button.
    static (SkeletonInstance s, StateMachineInstance m) WithParentShape(bool capture, PointerButton button, bool blocks = true)
    {
        var d = Clickable();
        d.Slots.Add(new SlotData(1, "cover", d.Bones[0]) { AttachmentName = "cover" });
        var shape = new HitShapeAttachment("cover");
        shape.SetShape(HitShapeKind.Rectangle, 0, 0, 30, 30, 0);
        d.DefaultSkin!.Set(1, "cover", shape);
        var l = new ListenerData { Target = "cover", Kind = ListenerKind.Click, Capture = capture, Button = button, Blocks = blocks };
        l.Actions.Add(new ActionData { Kind = Anim2D.ActionKind.Event, Name = "cover" });
        d.StateMachines[0].Listeners.Add(l);
        var s = new SkeletonInstance(d);
        var m = new StateMachineInstance(s, d.StateMachines[0]);
        m.Bound = new DataInstance(s, d.DataModels[1], new[] { m });
        m.Update(1 / 60f); m.Update(1 / 60f);
        return (s, m);
    }

    static void Click(StateMachineInstance m, float x, float y, PointerButton b = PointerButton.Left)
    {
        m.Pointer(0, x, y, StateMachineInstance.PointerPhase.Down, b);
        m.Pointer(0, x, y, StateMachineInstance.PointerPhase.Up, b);
        m.Update(1 / 60f);
    }

    [Fact]
    public void Bubble_by_default_the_nested_part_hears_the_tap_first_and_keeps_it()
    {
        var (_, m) = WithParentShape(capture: false, PointerButton.Any);
        Click(m, 1, 1);
        Assert.Contains("list/0/picked", m.Events);
        Assert.DoesNotContain("cover", m.Events);     // the badge blocks: the parent's shape under it does not hear it
    }

    [Fact]
    public void A_capture_listener_hears_the_tap_first_and_keeps_it_from_the_nested_part()
    {
        var (_, m) = WithParentShape(capture: true, PointerButton.Any);
        Click(m, 1, 1);
        Assert.Contains("cover", m.Events);
        Assert.DoesNotContain("list/0/picked", m.Events);
        var (_, open) = WithParentShape(capture: true, PointerButton.Any, blocks: false);   // a capture listener that lets it through
        Click(open, 1, 1);
        Assert.Contains("cover", open.Events);
        Assert.Contains("list/0/picked", open.Events);
    }

    [Fact]
    public void A_listener_for_one_mouse_button_ignores_the_others()
    {
        var (_, m) = WithParentShape(capture: true, PointerButton.Right);
        Click(m, 1, 1, PointerButton.Left);
        Assert.DoesNotContain("cover", m.Events);
        Assert.Contains("list/0/picked", m.Events);   // the right-button listener did not capture a left click
        Click(m, 1, 1, PointerButton.Right);
        Assert.Contains("cover", m.Events);
    }

    [Fact]
    public void Conditions_test_the_view_size_and_bone_and_slot_properties()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "head", d.Bones[0]));
        d.Slots.Add(new SlotData(0, "ring", d.Bones[0]));
        var machine = new StateMachineData("m");
        var layer = new LayerData("l");
        layer.States.Add(new StateData("Entry", StateKind.Entry));
        layer.States.Add(new StateData("Wide", StateKind.Animation));
        layer.States.Add(new StateData("Tilted", StateKind.Animation));
        var wide = new TransitionData { To = 1 };
        wide.Conditions.Add(new ConditionData { Value = "@width", Op = ConditionOp.Greater, Number = 800 });
        layer.States[0].Transitions.Add(wide);
        var tilt = new TransitionData { To = 2 };
        tilt.Conditions.Add(new ConditionData { Value = "@bone.head.rotation", Op = ConditionOp.Greater, Number = 30 });
        tilt.Conditions.Add(new ConditionData { Value = "@slot.ring.alpha", Op = ConditionOp.GreaterOrEqual, Number = 1 });
        layer.States[1].Transitions.Add(tilt);
        machine.Layers.Add(layer);
        d.StateMachines.Add(machine);
        var s = new SkeletonInstance(d);
        var m = new StateMachineInstance(s, machine);
        m.SetViewSize(640, 360);
        m.Update(0.1f);
        Assert.Equal("Entry", m.CurrentState(0));
        m.SetViewSize(1024, 600);
        m.Update(0.1f);
        Assert.Equal("Wide", m.CurrentState(0));
        s.Bones[1].Pose.Rotation = 45;          // set by the game or a listener: persists, nothing animates it here
        m.Update(0.1f); m.Update(0.1f);
        Assert.Equal("Tilted", m.CurrentState(0));
    }

    [Fact]
    public void Listener_buttons_phases_and_graph_places_save_and_load_in_both_file_kinds()
    {
        var d = Clickable();
        d.StateMachines[0].Listeners.Add(new ListenerData { Target = "list", Kind = ListenerKind.Down, Button = PointerButton.Middle, Capture = true });
        d.StateMachines[0].Layers[0].States[0].GraphX = -120; d.StateMachines[0].Layers[0].States[0].GraphY = 40;
        foreach (var (back, file) in new[] { (RigJson.Read(RigJson.Write(d)), "json"), (RigBinary.Read(RigBinary.Write(d)), "binary") })
        {
            var l = back.StateMachines[0].Listeners[0];
            Assert.Equal(PointerButton.Middle, l.Button);
            Assert.True(l.Capture);
            if (file == "json") Assert.Equal(-120, back.StateMachines[0].Layers[0].States[0].GraphX);   // editor layout: project file only
        }
    }
}
