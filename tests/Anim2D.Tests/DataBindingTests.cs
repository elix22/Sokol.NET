using System;
using System.Collections.Generic;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

public class DataBindingTests
{
    // A health bar: a "fill" bone whose X scale is the health, a "bar" slot tinted by a colour, a "dial" bone the file turns.
    static (SkeletonInstance s, DataModelData model, StateMachineInstance m) Hud()
    {
        var d = new SkeletonData();
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "fill", d.Bones[0]) { Length = 100 });
        d.Bones.Add(new BoneData(2, "dial", d.Bones[0]));
        d.Slots.Add(new SlotData(0, "bar", d.Bones[1]));
        var machine = new StateMachineData("hud");
        machine.Values.Add(new ValueDef("hurt", ValueKind.Trigger));
        machine.Values.Add(new ValueDef("low", ValueKind.Boolean));
        var layer = new LayerData("l"); layer.States.Add(new StateData("Entry", StateKind.Entry)); machine.Layers.Add(layer);
        d.StateMachines.Add(machine);

        var model = new DataModelData("player");
        model.Values.Add(new DataValueDef("health", DataKind.Number) { Number = 1 });
        model.Values.Add(new DataValueDef("tint", DataKind.Color));
        model.Values.Add(new DataValueDef("hit", DataKind.Trigger));
        model.Values.Add(new DataValueDef("low", DataKind.Boolean));
        model.Values.Add(new DataValueDef("angle", DataKind.Number));
        model.Values.Add(new DataValueDef("percent", DataKind.Number));
        var bar = new BindingData { Value = "health", Target = BindingTarget.BoneScaleX, Name = "fill" };
        bar.Converters.Add(new ConverterData { Kind = ConverterKind.Clamp, A = 0, B = 1 });
        model.Bindings.Add(bar);
        model.Bindings.Add(new BindingData { Value = "tint", Target = BindingTarget.SlotColor, Name = "bar" });
        model.Bindings.Add(new BindingData { Value = "hit", Target = BindingTarget.MachineTrigger, Name = "hurt", Machine = "hud" });
        model.Bindings.Add(new BindingData { Value = "low", Target = BindingTarget.MachineBoolean, Name = "low", Machine = "hud" });
        model.Bindings.Add(new BindingData { Value = "angle", Target = BindingTarget.BoneRotation, Name = "dial", Direction = BindingDirection.ToSource });
        var pct = new BindingData { Value = "percent", Target = BindingTarget.BoneScaleX, Name = "fill", Direction = BindingDirection.ToSource };
        pct.Converters.Add(new ConverterData { Kind = ConverterKind.MapRange, A = 0, B = 1, C = 0, D = 100 });
        pct.Converters.Add(new ConverterData { Kind = ConverterKind.Round, A = 0 });
        model.Bindings.Add(pct);
        d.DataModels.Add(model);
        var s = new SkeletonInstance(d);
        return (s, model, new StateMachineInstance(s, machine));
    }

    [Fact]
    public void A_bound_value_sets_its_property_at_once_and_converters_shape_it()
    {
        var (s, model, m) = Hud();
        var data = new DataInstance(s, model, new[] { m });
        data.SetNumber("health", 0.4f);
        data.Apply(1 / 60f);
        Assert.Equal(0.4f, s.Bones[1].Pose.ScaleX, 1e-5f);
        data.SetNumber("health", 1.7f);                     // clamped
        data.Apply(1 / 60f);
        Assert.Equal(1f, s.Bones[1].Pose.ScaleX, 1e-5f);
        data.SetColor("tint", new Rgba(1, 0, 0, 1));
        data.Apply(1 / 60f);
        Assert.Equal(new Rgba(1, 0, 0, 1), s.Slots[0].Color);
    }

    [Fact]
    public void Values_reach_the_state_machine_and_the_file_reports_back()
    {
        var (s, model, m) = Hud();
        var data = new DataInstance(s, model, new[] { m });
        var seen = new List<string>();
        data.Observe("angle", n => seen.Add(n));
        data.SetBoolean("low", true);
        data.Apply(0);
        Assert.True(m.GetBoolean("low"));
        s.Bones[2].Pose.Rotation = 33;                       // the file (an animation, a listener) turns the dial
        data.SetNumber("health", 0.256f);
        data.Apply(0);
        Assert.Equal(33, data.GetNumber("angle"));
        Assert.Equal(new[] { "angle" }, seen);
        Assert.Equal(26, data.GetNumber("percent"));         // scale 0.256 as a whole percent
    }

    [Fact]
    public void A_smooth_converter_eases_and_once_sets_only_at_the_start()
    {
        var (s, model, m) = Hud();
        model.Bindings[0].Converters.Add(new ConverterData { Kind = ConverterKind.Smooth, A = 5 });
        model.Bindings[1].Direction = BindingDirection.Once;
        var data = new DataInstance(s, model, new[] { m });
        data.Apply(0.1f);                                      // starts where the value is
        data.SetNumber("health", 0);
        data.Apply(0.1f);
        Assert.Equal(0.5f, s.Bones[1].Pose.ScaleX, 1e-4f);    // half way at 5 per second for 0.1 s
        for (int i = 0; i < 60; i++) data.Apply(0.1f);
        Assert.Equal(0, s.Bones[1].Pose.ScaleX, 1e-3f);
        data.SetColor("tint", new Rgba(0, 1, 0, 1));
        data.Apply(0.1f);
        Assert.Equal(Rgba.White, s.Slots[0].Color);            // "once": the start value only
    }

    [Fact]
    public void A_bound_trigger_fires_the_machine_once()
    {
        var (s, model, m) = Hud();
        // Entry -> Ouch on "hurt"; Ouch -> Entry at once (so a second firing would show as a second visit).
        var layer = m.Data.Layers[0];
        layer.States.Add(new StateData("Ouch", StateKind.Entry));
        var go = new TransitionData { To = 1 };
        go.Conditions.Add(new ConditionData { Value = "hurt", Op = ConditionOp.Triggered });
        layer.States[0].Transitions.Add(go);
        layer.States[1].Transitions.Add(new TransitionData { To = 0, ExitTime = 0.05f });
        var data = new DataInstance(s, model, new[] { m });
        m.Update(0);
        Assert.Equal("Entry", m.CurrentState(0));
        data.Fire("hit");
        data.Apply(0);
        m.Update(0.1f);
        Assert.Equal("Ouch", m.CurrentState(0));
        data.Apply(0);                                         // the data side does not fire it again
        m.Update(0.1f);
        m.Update(0.1f);
        Assert.Equal("Entry", m.CurrentState(0));
    }

    [Fact]
    public void Data_models_save_and_load()
    {
        var (s, _, _) = Hud();
        var d = s.Data;
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var m = Assert.Single(back.DataModels);
            Assert.Equal(6, m.Values.Count);
            Assert.Equal(DataKind.Color, m.Values[1].Kind);
            Assert.Equal(BindingTarget.MachineTrigger, m.Bindings[2].Target); Assert.Equal("hud", m.Bindings[2].Machine);
            Assert.Equal(BindingDirection.ToSource, m.Bindings[4].Direction);
            Assert.Equal(ConverterKind.MapRange, m.Bindings[5].Converters[0].Kind); Assert.Equal(100, m.Bindings[5].Converters[0].D);
        }
    }

    [Fact]
    public void A_binding_to_something_missing_is_refused_when_the_character_is_made()
    {
        var (s, model, m) = Hud();
        model.Bindings.Add(new BindingData { Value = "health", Target = BindingTarget.BoneX, Name = "nope" });
        Assert.Throws<ArgumentException>(() => new DataInstance(s, model, new[] { m }));
    }
}
