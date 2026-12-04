using System;
using System.Linq;
using Anim2D;
using Xunit;
using static Anim2D.StateMachineInstance;

namespace SokolAnim2DTests;

public class ListenerTests
{
    // A round button at (0, 0) radius 20, a knob bone with a small hit shape at (100, 0), a big panel behind (not blocking).
    static (SkeletonInstance s, StateMachineInstance m) Make()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "knob", d.Bones[0]) { X = 100 });
        var skin = new SkinData("default");
        void Shape(string slot, BoneData bone, HitShapeKind kind, float x, float y, float w, float h)
        {
            var sd = new SlotData(d.Slots.Count, slot, bone) { AttachmentName = slot };
            d.Slots.Add(sd);
            var hs = new HitShapeAttachment(slot); hs.SetShape(kind, x, y, w, h, 0);
            skin.Set(sd.Index, slot, hs);
        }
        Shape("panel", d.Bones[0], HitShapeKind.Rectangle, 0, 0, 400, 200);
        Shape("button", d.Bones[0], HitShapeKind.Ellipse, 0, 0, 40, 40);
        Shape("knob", d.Bones[1], HitShapeKind.Ellipse, 0, 0, 20, 20);
        d.Skins.Add(skin); d.DefaultSkin = skin;

        var m = new StateMachineData("ui");
        m.Values.Add(new ValueDef("hover", ValueKind.Boolean));
        m.Values.Add(new ValueDef("presses", ValueKind.Number));
        m.Values.Add(new ValueDef("press", ValueKind.Trigger));
        var layer = new LayerData("l"); layer.States.Add(new StateData("Entry", StateKind.Entry)); m.Layers.Add(layer);
        ListenerData L(string target, ListenerKind kind, bool blocks, params ActionData[] actions)
        {
            var l = new ListenerData { Target = target, Kind = kind, Blocks = blocks }; l.Actions.AddRange(actions); return l;
        }
        m.Listeners.Add(L("button", ListenerKind.Enter, true, new ActionData { Kind = ActionKind.SetBoolean, Name = "hover", Boolean = true }));
        m.Listeners.Add(L("button", ListenerKind.Exit, true, new ActionData { Kind = ActionKind.SetBoolean, Name = "hover", Boolean = false }));
        m.Listeners.Add(L("button", ListenerKind.Click, true, new ActionData { Kind = ActionKind.Event, Name = "clicked" }));
        m.Listeners.Add(L("knob", ListenerKind.Drag, true, new ActionData { Kind = ActionKind.MoveBoneToPointer, Name = "knob" }));
        m.Listeners.Add(L("knob", ListenerKind.DragEnd, true, new ActionData { Kind = ActionKind.Event, Name = "dropped" }));
        m.Listeners.Add(L("panel", ListenerKind.Down, false, new ActionData { Kind = ActionKind.Event, Name = "panel" }));
        d.StateMachines.Add(m);
        var s = new SkeletonInstance(d);
        var mi = new StateMachineInstance(s, m);
        mi.Update(0);
        return (s, mi);
    }

    [Fact]
    public void Hovering_and_clicking_a_shape_runs_its_listeners_and_blocks()
    {
        var (_, m) = Make();
        Assert.Equal(PointerResult.Blocked, m.Pointer(0, 5, 5, PointerPhase.Move));    // enters the button
        Assert.True(m.GetBoolean("hover"));
        m.Pointer(0, 5, 5, PointerPhase.Down);
        m.Pointer(0, 6, 4, PointerPhase.Up);
        m.Update(0);                                                                    // pointer events come with the next update
        Assert.Contains("clicked", m.Events);
        m.Update(0);
        Assert.DoesNotContain("clicked", m.Events);                                     // once
        Assert.Equal(PointerResult.Hit, m.Pointer(0, 150, 50, PointerPhase.Move));      // on the panel: not blocking
        Assert.False(m.GetBoolean("hover"));                                            // left the button
        Assert.Equal(PointerResult.Miss, m.Pointer(0, 900, 900, PointerPhase.Move));
    }

    [Fact]
    public void A_press_that_ends_off_the_shape_is_not_a_click()
    {
        var (_, m) = Make();
        m.Pointer(0, 0, 0, PointerPhase.Down);
        m.Pointer(0, 300, 0, PointerPhase.Up);
        m.Update(0);
        Assert.DoesNotContain("clicked", m.Events);
    }

    [Fact]
    public void Dragging_moves_a_bone_to_the_pointer_and_ends_with_drag_end()
    {
        var (s, m) = Make();
        m.Pointer(0, 100, 0, PointerPhase.Down);
        m.Pointer(0, 103, 0, PointerPhase.Move);                // under the drag threshold: not yet a drag
        Assert.Equal(100, s.Bones[1].Pose.X, 1e-3f);
        m.Pointer(0, 140, 30, PointerPhase.Move);
        Assert.Equal(140, s.Bones[1].Pose.X, 1e-3f); Assert.Equal(30, s.Bones[1].Pose.Y, 1e-3f);
        m.Pointer(0, 150, 30, PointerPhase.Up);
        m.Update(0);
        Assert.Contains("dropped", m.Events);
        Assert.DoesNotContain("clicked", m.Events);
    }

    [Fact]
    public void Two_fingers_are_followed_apart()
    {
        var (_, m) = Make();
        m.Pointer(1, 0, 0, PointerPhase.Down);                  // finger 1 on the button
        m.Pointer(2, 150, 50, PointerPhase.Down);               // finger 2 on the panel
        m.Update(0);
        Assert.Contains("panel", m.Events);
        m.Pointer(2, 150, 50, PointerPhase.Up);
        m.Update(0);
        Assert.DoesNotContain("clicked", m.Events);
        m.Pointer(1, 1, 1, PointerPhase.Up);
        m.Update(0);
        Assert.Contains("clicked", m.Events);
    }

    [Fact]
    public void Listeners_save_and_load()
    {
        var (s, _) = Make();
        var d = s.Data;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var ls = back.StateMachines[0].Listeners;
            Assert.Equal(6, ls.Count);
            Assert.Equal(ListenerKind.Drag, ls[3].Kind); Assert.Equal("knob", ls[3].Target);
            Assert.Equal(ActionKind.MoveBoneToPointer, ls[3].Actions[0].Kind);
            Assert.False(ls[5].Blocks);
        }
    }
}
