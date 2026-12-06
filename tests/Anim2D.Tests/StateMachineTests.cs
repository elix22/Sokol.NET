using System;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class StateMachineTests
{
    // One bone, "arm"; animations turn it over 1 s: idle to 0, walk to 30, run to 90; "jump" lifts it once (y 0 -> 50 -> 0).
    static SkeletonData Rig()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "arm", d.Bones[0]) { Length = 10 });
        AnimationData Turn(string name, float to)
        {
            var a = new AnimationData(name);
            var t = new BoneTimeline(2, 1, BoneProperty.Rotate);
            t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, 1, new[] { to });
            a.Timelines.Add(t); a.Seal();
            return a;
        }
        d.Animations.Add(Turn("idle", 0)); d.Animations.Add(Turn("walk", 30)); d.Animations.Add(Turn("run", 90));
        var jump = new AnimationData("jump");
        var y = new BoneTimeline(3, 1, BoneProperty.TranslateY);
        y.SetKey(0, 0, new[] { 0f }); y.SetKey(1, 0.5f, new[] { 50f }); y.SetKey(2, 1, new[] { 0f });
        jump.Timelines.Add(y); jump.Seal();
        d.Animations.Add(jump);
        return d;
    }

    static TransitionData To(int state, params ConditionData[] conditions)
    {
        var t = new TransitionData { To = state };
        t.Conditions.AddRange(conditions);
        return t;
    }

    static ConditionData If(string value, ConditionOp op, float n = 0) => new() { Value = value, Op = op, Number = n };

    // States: 0 entry, 1 any, 2 locomotion (blend by speed), 3 jump (once; back after it ends), 4 crouch (while crouch is on).
    static StateMachineData Machine(SkeletonData d)
    {
        var m = new StateMachineData("move");
        m.Values.Add(new ValueDef("speed", ValueKind.Number));
        m.Values.Add(new ValueDef("jump", ValueKind.Trigger));
        m.Values.Add(new ValueDef("crouch", ValueKind.Boolean));
        m.Values.Add(new ValueDef("landed", ValueKind.Number));
        var layer = new LayerData("body");
        var entry = new StateData("entry", StateKind.Entry);
        var any = new StateData("any", StateKind.Any);
        var loco = new StateData("locomotion", StateKind.Blend1D) { XValue = "speed", SyncCycles = true };   // all 1 s: no change
        foreach (var (n, x) in new[] { ("idle", 0f), ("walk", 1f), ("run", 2f) }) loco.Points.Add(new BlendPoint { Animation = d.FindAnimation(n)!, X = x });
        var jump = new StateData("jump", StateKind.Animation) { Animation = d.FindAnimation("jump"), Loop = false };
        jump.OnExit.Add(new ActionData { Kind = ActionKind.SetNumber, Name = "landed", Number = 1 });
        jump.OnEnter.Add(new ActionData { Kind = ActionKind.Event, Name = "takeoff" });
        var crouch = new StateData("crouch", StateKind.Animation) { Animation = d.FindAnimation("idle") };
        entry.Transitions.Add(To(2));
        loco.Transitions.Add(To(3, If("jump", ConditionOp.Triggered)));
        loco.Transitions.Add(To(4, If("crouch", ConditionOp.IsTrue)));
        jump.Transitions.Add(new TransitionData { To = 2, ExitTime = 1, ExitTimeIsFraction = true });
        crouch.Transitions.Add(To(2, If("crouch", ConditionOp.IsFalse)));
        foreach (var s in new[] { entry, any, loco, jump, crouch }) layer.States.Add(s);
        m.Layers.Add(layer);
        return m;
    }

    static (SkeletonInstance s, StateMachineInstance m) Make()
    {
        var d = Rig();
        var data = Machine(d);
        d.StateMachines.Add(data);
        var s = new SkeletonInstance(d);
        return (s, new StateMachineInstance(s, data));
    }

    [Fact]
    public void Synced_blend_points_share_one_cycle()
    {
        // walk 0.5 s, run 0.4 s, run_fast 0.33 s (quality implementation N-2): synced, after 10 s all three are at one phase
        static float Gap(float a, float b) { float g = MathF.Abs(a - b) % 1f; return MathF.Min(g, 1f - g); }
        foreach (bool sync in new[] { true, false })
        {
            var d = new SkeletonData();
            d.Bones.Add(new BoneData(0, "root", null));
            d.Bones.Add(new BoneData(1, "arm", d.Bones[0]) { Length = 10 });
            foreach (var (n, len) in new[] { ("walk", 0.5f), ("run", 0.4f), ("run_fast", 0.33f) })
            {
                var a = new AnimationData(n);
                var t = new BoneTimeline(2, 1, BoneProperty.Rotate);
                t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, len, new[] { 90f });
                a.Timelines.Add(t); a.Seal();
                d.Animations.Add(a);
            }
            var data = new StateMachineData("move");
            data.Values.Add(new ValueDef("speed", ValueKind.Number));
            var layer = new LayerData("body");
            var entry = new StateData("entry", StateKind.Entry);
            var loco = new StateData("locomotion", StateKind.Blend1D) { XValue = "speed", SyncCycles = sync };
            float x = 1;
            foreach (var n in new[] { "walk", "run", "run_fast" }) loco.Points.Add(new BlendPoint { Animation = d.FindAnimation(n)!, X = x++ });
            entry.Transitions.Add(To(1));
            layer.States.Add(entry); layer.States.Add(loco);
            data.Layers.Add(layer);
            d.StateMachines.Add(data);
            var s = new SkeletonInstance(d);
            var m = new StateMachineInstance(s, data);
            m.SetNumber("speed", 1.6f);
            for (int i = 0; i < 600; i++) m.Update(1f / 60);
            float Phase(int track) { var e = s.Tracks.GetCurrent(track)!; return e.TrackTime / e.Animation.Duration % 1f; }
            if (sync)
            {
                Assert.True(Gap(Phase(0), Phase(1)) < 1e-3f, $"walk {Phase(0)}, run {Phase(1)}");
                Assert.True(Gap(Phase(0), Phase(2)) < 1e-3f, $"walk {Phase(0)}, run_fast {Phase(2)}");
                // the cycle is the weighted mean: 0.4 · 0.5 + 0.6 · 0.4 = 0.44 s at speed 1.6 (walk and run share it)
                Assert.Equal(0.5f / 0.44f, s.Tracks.GetCurrent(0)!.TimeScale, 3);
            }
            else Assert.True(Gap(Phase(0), Phase(1)) > 0.01f || Gap(Phase(0), Phase(2)) > 0.01f);
        }
    }

    [Fact]
    public void A_blend_state_mixes_its_animations_by_a_value()
    {
        var (s, m) = Make();
        m.Update(0);
        Assert.Equal("locomotion", m.CurrentState(0));
        m.SetNumber("speed", 1.5f);
        m.Update(0.5f);                                  // walk at 0.5 s is 15, run is 45: half way, 30
        Assert.Equal(30, s.Bones[1].Pose.Rotation, 0.01f);
        m.SetNumber("speed", 0.5f);
        m.Update(0f);                                    // idle 0 and walk 15: 7.5
        Assert.Equal(7.5f, s.Bones[1].Pose.Rotation, 0.01f);
        m.SetNumber("speed", 5f);
        m.Update(0f);                                    // beyond the last point: run alone
        Assert.Equal(45, s.Bones[1].Pose.Rotation, 0.01f);
        Assert.False(m.Settled);
    }

    [Fact]
    public void An_animation_at_weight_zero_in_a_blend_fires_no_events()
    {
        var d = Rig();
        var step = new EventData("step");
        d.Events.Add(step);
        var et = new EventTimeline(1); et.SetKey(0, new AnimEvent(0.5f, step));
        d.FindAnimation("walk")!.Timelines.Add(et); d.FindAnimation("walk")!.Seal();
        var data = Machine(d);
        var s = new SkeletonInstance(d);
        var m = new StateMachineInstance(s, data);
        m.Update(0);
        int heard = 0;
        for (int i = 0; i < 30; i++) { m.Update(0.1f); heard += m.Events.Count(e => e == "step"); }
        Assert.Equal(0, heard);                          // speed 0: idle only
        m.SetNumber("speed", 1);
        for (int i = 0; i < 20; i++) { m.Update(0.1f); heard += m.Events.Count(e => e == "step"); }
        Assert.InRange(heard, 1, 3);                     // walking: once a second, and no backlog from before
    }

    [Fact]
    public void A_trigger_starts_a_transition_once_and_an_exit_time_brings_it_back()
    {
        var (s, m) = Make();
        m.Update(0);
        m.Fire("jump");
        m.Update(0.25f);
        Assert.Equal("jump", m.CurrentState(0));
        Assert.Contains("takeoff", m.Events);
        Assert.Equal(25, s.Bones[1].Pose.Y, 0.01f);
        m.Update(0.5f);
        Assert.Equal("jump", m.CurrentState(0));        // the trigger was used up: no second jump, and 0.75 s < 1 s
        m.Update(0.3f);                                  // 1.05 s: the exit time is reached on the next choice
        m.Update(0f);
        Assert.Equal("locomotion", m.CurrentState(0));
        Assert.Equal(1, m.GetNumber("landed"));          // the jump state's exit action ran
    }

    [Fact]
    public void A_boolean_condition_holds_a_state_while_it_is_true()
    {
        var (_, m) = Make();
        m.Update(0);
        m.SetBoolean("crouch", true);
        m.Update(0.1f);
        Assert.Equal("crouch", m.CurrentState(0));
        m.Update(0.1f);
        Assert.Equal("crouch", m.CurrentState(0));
        m.SetBoolean("crouch", false);
        m.Update(0.1f);
        Assert.Equal("locomotion", m.CurrentState(0));
    }

    [Fact]
    public void Weighted_transitions_are_chosen_at_random_by_weight_and_repeatably()
    {
        int Count(int seed)
        {
            var d = Rig();
            var data = new StateMachineData("pick");
            data.Values.Add(new ValueDef("go", ValueKind.Trigger));
            var layer = new LayerData("l");
            var entry = new StateData("entry", StateKind.Entry);
            var wait = new StateData("wait", StateKind.Animation) { Animation = d.FindAnimation("idle") };
            var a = new StateData("a", StateKind.Animation) { Animation = d.FindAnimation("walk") };
            var b = new StateData("b", StateKind.Animation) { Animation = d.FindAnimation("run") };
            entry.Transitions.Add(To(1));
            var ta = To(2, If("go", ConditionOp.Triggered)); ta.Weight = 1;
            var tb = To(3, If("go", ConditionOp.Triggered)); tb.Weight = 3;
            wait.Transitions.Add(ta); wait.Transitions.Add(tb);
            a.Transitions.Add(new TransitionData { To = 1, ExitTime = 0.005f }); b.Transitions.Add(new TransitionData { To = 1, ExitTime = 0.005f });
            foreach (var st in new[] { entry, wait, a, b }) layer.States.Add(st);
            data.Layers.Add(layer);
            var m = new StateMachineInstance(new SkeletonInstance(d), data, seed);
            m.Update(0);
            int bs = 0;
            for (int i = 0; i < 400; i++)
            {
                m.Fire("go");
                m.Update(0.01f);
                if (m.CurrentState(0) == "b") bs++;
                m.Update(0.01f);                          // back to wait
            }
            return bs;
        }
        int n = Count(7);
        Assert.InRange(n, 260, 340);                      // about three in four
        Assert.Equal(n, Count(7));                        // the same seed, the same choices
    }

    [Fact]
    public void A_transition_that_cannot_be_interrupted_finishes_its_fade_first()
    {
        var (_, m) = Make();
        m.Update(0);
        var t = m.Data.Layers[0].States[2].Transitions[1];   // locomotion -> crouch
        t.Duration = 0.5f; t.Interruptible = false;
        m.Data.Layers[0].States[4].Transitions[0].Duration = 0.2f;
        m.SetBoolean("crouch", true);
        m.Update(0.1f);
        m.SetBoolean("crouch", false);
        m.Update(0.1f);
        Assert.Equal("crouch", m.CurrentState(0));        // still fading in: the way back waits
        m.Update(0.4f);
        m.Update(0.01f);
        Assert.Equal("locomotion", m.CurrentState(0));
    }

    [Fact]
    public void A_machine_settles_when_nothing_is_left_to_animate()
    {
        var d = Rig();
        var data = new StateMachineData("once");
        var layer = new LayerData("l");
        var entry = new StateData("entry", StateKind.Entry);
        var hop = new StateData("hop", StateKind.Animation) { Animation = d.FindAnimation("jump"), Loop = false };
        entry.Transitions.Add(To(1));
        layer.States.Add(entry); layer.States.Add(hop);
        data.Layers.Add(layer);
        var m = new StateMachineInstance(new SkeletonInstance(d), data);
        m.Update(0.5f);
        Assert.False(m.Settled);
        m.Update(0.6f);
        Assert.True(m.Settled);
    }

    [Fact]
    public void A_two_axis_control_scrubs_two_animations_by_two_values()
    {
        var d = Rig();
        var data = new StateMachineData("look");
        data.Values.Add(new ValueDef("x", ValueKind.Number));
        data.Values.Add(new ValueDef("y", ValueKind.Number));
        data.Joysticks.Add(new JoystickData { XValue = "x", YValue = "y", XAnimation = d.FindAnimation("run"), YAnimation = d.FindAnimation("jump") });
        var s = new SkeletonInstance(d);
        var m = new StateMachineInstance(s, data);
        m.SetNumber("x", 0); m.SetNumber("y", 0);         // the middle: run at 0.5 s (45), jump at 0.5 s (50)
        m.Update(0);
        Assert.Equal(45, s.Bones[1].Pose.Rotation, 0.01f);
        Assert.Equal(50, s.Bones[1].Pose.Y, 0.01f);
        m.SetNumber("x", 1);
        m.Update(0);
        Assert.Equal(90, s.Bones[1].Pose.Rotation, 0.01f);
    }

    [Fact]
    public void State_machines_save_and_load_and_behave_the_same()
    {
        var d = Rig();
        var data = Machine(d);
        data.Layers[0].States[2].Transitions[1].Duration = 0.2f;
        data.Layers[0].States[2].Transitions[1].Easing = MixEase.Smooth;
        data.Layers[0].States[2].Transitions[1].Interruptible = false;
        data.Joysticks.Add(new JoystickData { XValue = "speed", YValue = "landed", XAnimation = d.FindAnimation("walk"), Min = 0, Max = 2 });
        d.StateMachines.Add(data);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var m2 = Assert.Single(back.StateMachines);
            Assert.Equal(4, m2.Values.Count);
            Assert.Equal(ValueKind.Trigger, m2.FindValue("jump")!.Kind);
            var loco = m2.Layers[0].States[2];
            Assert.Equal(StateKind.Blend1D, loco.Kind); Assert.Equal("speed", loco.XValue); Assert.True(loco.SyncCycles); Assert.Equal(3, loco.Points.Count);
            var t = loco.Transitions[1];
            Assert.Equal(4, t.To); Assert.Equal(0.2f, t.Duration); Assert.Equal(MixEase.Smooth, t.Easing); Assert.False(t.Interruptible);
            Assert.Equal(ConditionOp.IsTrue, t.Conditions[0].Op);
            var jump = m2.Layers[0].States[3];
            Assert.True(jump.Transitions[0].ExitTimeIsFraction); Assert.False(jump.Loop);
            Assert.Equal(ActionKind.SetNumber, jump.OnExit[0].Kind); Assert.Equal(ActionKind.Event, jump.OnEnter[0].Kind);
            Assert.Equal("walk", Assert.Single(m2.Joysticks).XAnimation!.Name);
            // The same behaviour: a jump from the reloaded file.
            var s = new SkeletonInstance(back);
            m2.Joysticks.Clear();
            var mi = new StateMachineInstance(s, m2);
            mi.Update(0);
            mi.Fire("jump");
            mi.Update(0.25f);
            Assert.Equal("jump", mi.CurrentState(0));
            Assert.Equal(25, s.Bones[1].Pose.Y, 0.01f);
        }
    }

    [Theory]
    [InlineData(CurveType.EaseIn, 0.5f, 0.125f)]
    [InlineData(CurveType.EaseOut, 0.5f, 0.875f)]
    [InlineData(CurveType.EaseInOut, 0.25f, 0.0625f)]
    [InlineData(CurveType.ElasticOut, 1f, 1f)]
    public void Eased_curves_follow_their_formulas(CurveType c, float u, float expected)
    {
        Assert.Equal(expected, Curves.Ease(c, u), 1e-4f);
        var t = new BoneTimeline(2, 0, BoneProperty.Rotate);
        t.SetKey(0, 0, new[] { 0f }, c); t.SetKey(1, 1, new[] { 100f });
        Assert.Equal(expected * 100, t.ValueAt(u, 0), 0.01f);
    }

    [Fact]
    public void An_elastic_curve_overshoots_and_curves_save_and_load()
    {
        float most = 0;
        for (float u = 0; u <= 1; u += 0.01f) most = MathF.Max(most, Curves.Ease(CurveType.ElasticOut, u));
        Assert.True(most > 1.1f, $"elastic out overshoots ({most})");
        var d = Rig();
        ((CurveTimeline)d.Animations[1].Timelines[0]).Curves[0] = CurveType.ElasticInOut;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
            Assert.Equal(CurveType.ElasticInOut, ((CurveTimeline)back.Animations[1].Timelines[0]).Curves[0]);
    }
}
