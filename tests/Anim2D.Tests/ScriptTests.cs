using System;
using System.Collections.Generic;
using System.Linq;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

/// <summary>Scripting (plan M11): the seven hooks, typed settings (saved, keyed, bound), the drawing interface, both file kinds, missing classes, tests.</summary>
public class ScriptTests
{
    // ── the scripts under test (a game's own classes, registered with one call each) ──

    sealed class Spinner : NodeScript
    {
        public int Starts, Taps;
        public override void Declare(List<ScriptSetting> s) { s.Add(ScriptSetting.NumberOf("speed", 90, 0, 1000)); s.Add(ScriptSetting.ColorOf("tint", new Rgba(1, 0, 0, 1))); s.Add(ScriptSetting.TextOf("label", "hi")); }
        public override void Start() => Starts++;
        public override void Advance(float delta) => Bone.Pose.Rotation += Number(0) * delta;
        public override void Draw(ScriptCanvas c)
        {
            c.BeginPath().Rect(-10, -10, 20, 20, 4).Fill(Color(1));
            c.BeginPath().MoveTo(0, 0).LineTo(30, 0).CubicTo(40, 0, 40, 10, 30, 10).Stroke(Rgba.White, 2);
        }
        public override bool Pointer(float x, float y, StateMachineInstance.PointerPhase phase)
        {
            if (phase != StateMachineInstance.PointerPhase.Down || MathF.Abs(x) > 10 || MathF.Abs(y) > 10) return false;
            Taps++;
            return true;
        }
    }

    sealed class Diagonal : LayoutScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("step", 10));
        public override void Arrange(LayoutPlacer p)
        {
            float x = 0, y = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var (w, h) = p.Measure(i, p.Width, p.Height);
                p.Place(i, x, y, w, h);
                x += w + Number(0); y += h + Number(0);
            }
        }
    }

    sealed class Doubler : ConverterScript
    {
        public override float Convert(float v) => v * 2;
        public override float ConvertBack(float v) => v / 2;
    }

    sealed class Shrink : PathEffectScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("scale", 0.5f, 0, 1));
        public override void Apply(ReadOnlySpan<float> knots, bool closed, PathWriter output)
        {
            float f = Number(0);
            for (int i = 0; i < knots.Length; i += 6) output.Knot(knots[i] * f, knots[i + 1] * f, knots[i + 2] * f, knots[i + 3] * f, knots[i + 4] * f, knots[i + 5] * f);
            output.Close(closed);
        }
    }

    sealed class Above : ConditionScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("limit", 5));
        public override bool Test(StateMachineInstance m) => m.GetNumber("score") > Number(0);
    }

    sealed class Bump : ActionScript
    {
        public override void Run(StateMachineInstance m) => m.SetNumber("bumps", m.GetNumber("bumps") + 1);
    }

    sealed class Square : CurveScript
    {
        public override float Ease(float u) => u * u;
    }

    static ScriptTests()
    {
        Scripts.Register("Test.Spinner", () => new Spinner());
        Scripts.Register("Test.Diagonal", () => new Diagonal());
        Scripts.Register("Test.Doubler", () => new Doubler());
        Scripts.Register("Test.Shrink", () => new Shrink());
        Scripts.Register("Test.Above", () => new Above());
        Scripts.Register("Test.Bump", () => new Bump());
        Scripts.Register("Test.Square", () => new Square());
    }

    static SkeletonData Rig()
    {
        var d = new SkeletonData { Name = "scripted" };
        d.Bones.Add(new BoneData(0, "root", null));
        d.Bones.Add(new BoneData(1, "arm", d.Bones[0]));
        d.Slots.Add(new SlotData(0, "body", d.Bones[1]));
        var skin = new SkinData("default");
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static SkeletonData NodeRig(float speed = 90)
    {
        var d = Rig();
        var use = new ScriptData("spin", "Test.Spinner", ScriptKind.Node) { Target = "body" };
        use.Set(new ScriptSettingValue { Name = "speed", Kind = ScriptSettingKind.Number, Number = speed });
        d.Scripts.Add(use);
        return d;
    }

    [Fact]
    public void ANodeScriptStartsAdvancesDrawsAndTakesThePointer()
    {
        var s = new SkeletonInstance(NodeRig(speed: 180));
        var spin = (Spinner)s.FindScript("spin")!;
        Assert.Equal("hi", spin.Text("label"));
        Assert.Equal(new Rgba(1, 0, 0, 1), spin.Color("tint"));
        s.Update(0.5f);
        s.Update(0.5f);
        Assert.Equal(1, spin.Starts);
        Assert.Equal(180, s.FindBone("arm")!.Pose.Rotation, 2);
        var list = new DrawList { PixelsPerUnit = 1 };
        list.Add(s);
        Assert.True(list.VertexCount > 8);                                       // a rounded square and a stroked curve
        // the pointer in the bone's space: the bone is turned half round, so world (5, 5) is the bone's (-5, -5)
        Assert.True(s.ScriptPointer(5, 5, StateMachineInstance.PointerPhase.Down));
        Assert.False(s.ScriptPointer(50, 50, StateMachineInstance.PointerPhase.Down));
        Assert.Equal(1, spin.Taps);
    }

    [Fact]
    public void ALayoutScriptPlacesTheChildren()
    {
        var d = Rig();
        var root = new LayoutData(d.Bones[0]) { WidthMode = LayoutSize.Fixed, Width = 300, HeightMode = LayoutSize.Fixed, Height = 300, Padding = new Edges(5) };
        d.Layouts.Add(root);
        for (int i = 0; i < 3; i++)
        {
            var b = new BoneData(d.Bones.Count, "kid" + i, d.Bones[0]);
            d.Bones.Add(b);
            d.Layouts.Add(new LayoutData(b) { WidthMode = LayoutSize.Fixed, Width = 40, HeightMode = LayoutSize.Fixed, Height = 20 });
        }
        var use = new ScriptData("diag", "Test.Diagonal", ScriptKind.Layout) { Target = "root" };
        use.Set(new ScriptSettingValue { Name = "step", Kind = ScriptSettingKind.Number, Number = 5 });
        d.Scripts.Add(use);
        var s = new SkeletonInstance(d) { LayoutWidth = 360, LayoutHeight = 640 };
        s.UpdateWorldTransform();
        var lay = s.Layout!;
        for (int i = 0; i < 3; i++)
        {
            ref var b = ref lay.Box(s.FindBone("kid" + i)!.Data.Index);
            Assert.Equal(5 + i * 45, b.X, 2); Assert.Equal(5 + i * 25, b.Y, 2);
            Assert.Equal(40, b.Width, 2);
        }
    }

    [Fact]
    public void AConverterScriptWorksBothWays()
    {
        var d = Rig();
        d.Scripts.Add(new ScriptData("double", "Test.Doubler", ScriptKind.Converter));
        var m = new DataModelData("m");
        m.Values.Add(new DataValueDef("x", DataKind.Number) { Number = 21 });
        m.Values.Add(new DataValueDef("back", DataKind.Number));
        var to = new BindingData { Value = "x", Target = BindingTarget.BoneX, Name = "arm" };
        to.Converters.Add(new ConverterData { Kind = ConverterKind.Script, Text = "double" });
        var from = new BindingData { Value = "back", Target = BindingTarget.BoneY, Name = "arm", Direction = BindingDirection.ToSource };
        from.Converters.Add(new ConverterData { Kind = ConverterKind.Script, Text = "double" });
        m.Bindings.Add(to); m.Bindings.Add(from);
        d.DataModels.Add(m);
        var s = new SkeletonInstance(d);
        s.FindBone("arm")!.Pose.Y = 50;
        var data = new DataInstance(s, m);
        data.Apply(0);
        Assert.Equal(42, s.FindBone("arm")!.Pose.X, 3);
        Assert.Equal(25, data.GetNumber("back"), 3);
    }

    [Fact]
    public void APathEffectChangesTheOutline()
    {
        var d = Rig();
        var box = new ShapeAttachment("box") { Kind = ShapeKind.Rectangle, Width = 100, Height = 60 };
        box.Fills.Add(new ShapeFill { Paint = Paint.Solid(Rgba.White) });
        d.DefaultSkin!.Set(0, "box", box);
        d.Slots[0].AttachmentName = "box";
        var s0 = new SkeletonInstance(d);
        var plain = s0.Slots[0].Shown(box).MeshFor(1).Bounds;
        d.Scripts.Add(new ScriptData("shrink", "Test.Shrink", ScriptKind.PathEffect) { Target = "body", Attachment = "box" });
        var s = new SkeletonInstance(d);
        var shown = s.Slots[0].Shown(box);
        Assert.NotSame(box, shown);
        var b = shown.MeshFor(1).Bounds;
        // half as big: 50 x 30 plus the one-pixel smooth edge on each side (the plain one: 100 x 60 plus it)
        Assert.InRange(plain.Z - plain.X, 100, 104); Assert.InRange(b.Z - b.X, 50, 54);
        Assert.InRange(plain.W - plain.Y, 60, 64); Assert.InRange(b.W - b.Y, 30, 34);
    }

    [Fact]
    public void ConditionAndActionScriptsDriveAMachine()
    {
        var d = Rig();
        var limit = new ScriptData("above", "Test.Above", ScriptKind.Condition);
        limit.Set(new ScriptSettingValue { Name = "limit", Kind = ScriptSettingKind.Number, Number = 3 });
        d.Scripts.Add(limit);
        d.Scripts.Add(new ScriptData("bump", "Test.Bump", ScriptKind.Action));
        var m = new StateMachineData("game");
        m.Values.Add(new ValueDef("score", ValueKind.Number));
        m.Values.Add(new ValueDef("bumps", ValueKind.Number));
        var layer = new LayerData("base");
        var entry = new StateData("entry", StateKind.Entry);
        var idle = new StateData("idle", StateKind.Animation);
        var won = new StateData("won", StateKind.Animation);
        entry.Transitions.Add(new TransitionData { To = 1 });
        var go = new TransitionData { To = 2 };
        go.Conditions.Add(new ConditionData { Op = ConditionOp.Script, Value = "above" });
        go.Actions.Add(new ActionData { Kind = ActionKind.Script, Name = "bump" });
        idle.Transitions.Add(go);
        layer.States.Add(entry); layer.States.Add(idle); layer.States.Add(won);
        m.Layers.Add(layer);
        d.StateMachines.Add(m);
        var s = new SkeletonInstance(d);
        var mi = new StateMachineInstance(s, m);
        mi.SetNumber("score", 2);
        mi.Update(0.1f); mi.Update(0.1f);
        Assert.Equal("idle", mi.CurrentState(0));
        mi.SetNumber("score", 4);
        mi.Update(0.1f);
        Assert.Equal("won", mi.CurrentState(0));
        Assert.Equal(1, mi.GetNumber("bumps"));
    }

    [Fact]
    public void ACurveScriptEasesBetweenKeys()
    {
        var d = Rig();
        d.Scripts.Add(new ScriptData("square", "Test.Square", ScriptKind.Curve));
        var tl = new BoneTimeline(2, 1, BoneProperty.TranslateX);
        tl.SetKey(0, 0, new float[] { 0 });
        tl.SetKey(1, 1, new float[] { 100 });
        tl.SetScriptCurve(0, "square");
        tl.ResolveScripts(d);
        Assert.Equal(25, tl.ValueAt(0.5f, 0), 3);
        Assert.Equal(100, tl.ValueAt(1, 0), 3);
    }

    [Fact]
    public void SettingsAreKeyedAndBound()
    {
        var d = NodeRig(speed: 0);
        var keys = new ScriptSettingTimeline(2, d, "spin", "speed", 1);
        keys.SetKey(0, 0, new float[] { 0 });
        keys.SetKey(1, 1, new float[] { 100 });
        var tint = new ScriptSettingTimeline(1, d, "spin", "tint", 4);
        tint.SetKey(0, 0, new float[] { 0, 1, 0, 1 });
        var a = new AnimationData("speed up");
        a.Timelines.Add(keys); a.Timelines.Add(tint);
        a.Seal();
        d.Animations.Add(a);
        var m = new DataModelData("m");
        m.Values.Add(new DataValueDef("label", DataKind.Text) { Text = "bound" });
        m.Bindings.Add(new BindingData { Value = "label", Target = BindingTarget.ScriptSetting, Name = "spin", Inner = "label" });
        d.DataModels.Add(m);
        var s = new SkeletonInstance(d);
        s.Tracks.Play(0, d, "speed up", loop: false);
        s.Update(0.5f);
        var spin = (Spinner)s.FindScript("spin")!;
        Assert.Equal(50, spin.Number("speed"), 2);
        Assert.Equal(new Rgba(0, 1, 0, 1), spin.Color("tint"));
        new DataInstance(s, m).Apply(0);
        Assert.Equal("bound", spin.Text("label"));
        // no key holds it any more: back to the saved value
        s.Tracks.ClearAll();
        s.Update(0.1f);
        Assert.Equal(0, spin.Number("speed"), 3);
    }

    [Fact]
    public void ScriptsSurviveBothFileKinds()
    {
        var d = NodeRig(speed: 33);
        d.Scripts[0].Set(new ScriptSettingValue { Name = "tint", Kind = ScriptSettingKind.Color, Color = new Rgba(0, 0, 1, 1) });
        d.Scripts[0].Set(new ScriptSettingValue { Name = "label", Kind = ScriptSettingKind.Text, Text = "saved" });
        d.Scripts.Add(new ScriptData("square", "Test.Square", ScriptKind.Curve));
        var tl = new BoneTimeline(2, 1, BoneProperty.TranslateX);
        tl.SetKey(0, 0, new float[] { 0 }); tl.SetKey(1, 1, new float[] { 100 });
        tl.SetScriptCurve(0, "square");
        var keys = new ScriptSettingTimeline(2, d, "spin", "speed", 1);
        keys.SetKey(0, 0, new float[] { 1 }); keys.SetKey(1, 1, new float[] { 2 });
        var a = new AnimationData("go");
        a.Timelines.Add(tl); a.Timelines.Add(keys);
        a.Seal();
        d.Animations.Add(a);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            Assert.Equal(2, back.Scripts.Count);
            var use = back.Scripts[0];
            Assert.Equal("Test.Spinner", use.Class); Assert.Equal(ScriptKind.Node, use.Kind); Assert.Equal("body", use.Target);
            var s = new SkeletonInstance(back);
            var spin = (Spinner)s.FindScript("spin")!;
            Assert.Equal(33, spin.Number("speed"));
            Assert.Equal(new Rgba(0, 0, 1, 1), spin.Color("tint"));
            Assert.Equal("saved", spin.Text("label"));
            var bt = back.Animations[0].Timelines.OfType<BoneTimeline>().Single();
            Assert.Equal(CurveType.Script, bt.Curves[0]);
            Assert.Equal(25, bt.ValueAt(0.5f, 0), 3);
            var st = back.Animations[0].Timelines.OfType<ScriptSettingTimeline>().Single();
            Assert.Equal("speed", st.Setting); Assert.Equal(2, st.Values[1]);
            // the keys reach the script (a game file lists its scripts after its animations: looked up after reading)
            s.Tracks.Play(0, back, "go", loop: false);
            s.Update(0.5f);
            Assert.Equal(1.5f, spin.Number("speed"), 3);
        }
    }

    [Fact]
    public void ScriptConvertersConditionsActionsAndSettingBindingsSurviveBothFileKinds()
    {
        var d = NodeRig();
        d.Scripts.Add(new ScriptData("double", "Test.Doubler", ScriptKind.Converter));
        d.Scripts.Add(new ScriptData("above", "Test.Above", ScriptKind.Condition));
        d.Scripts.Add(new ScriptData("bump", "Test.Bump", ScriptKind.Action));
        var m = new DataModelData("m");
        m.Values.Add(new DataValueDef("x", DataKind.Number));
        var b = new BindingData { Value = "x", Target = BindingTarget.ScriptSetting, Name = "spin", Inner = "speed" };
        b.Converters.Add(new ConverterData { Kind = ConverterKind.Script, Text = "double" });
        m.Bindings.Add(b);
        d.DataModels.Add(m);
        var sm = new StateMachineData("g");
        sm.Values.Add(new ValueDef("score", ValueKind.Number));
        var layer = new LayerData("base");
        var entry = new StateData("entry", StateKind.Entry);
        var t = new TransitionData { To = 1 };
        t.Conditions.Add(new ConditionData { Op = ConditionOp.Script, Value = "above" });
        t.Actions.Add(new ActionData { Kind = ActionKind.Script, Name = "bump" });
        entry.Transitions.Add(t);
        layer.States.Add(entry); layer.States.Add(new StateData("on", StateKind.Animation));
        sm.Layers.Add(layer);
        d.StateMachines.Add(sm);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var bb = back.DataModels[0].Bindings[0];
            Assert.Equal(BindingTarget.ScriptSetting, bb.Target); Assert.Equal("speed", bb.Inner);
            Assert.Equal(ConverterKind.Script, bb.Converters[0].Kind); Assert.Equal("double", bb.Converters[0].Text);
            var bt = back.StateMachines[0].Layers[0].States[0].Transitions[0];
            Assert.Equal(ConditionOp.Script, bt.Conditions[0].Op); Assert.Equal("above", bt.Conditions[0].Value);
            Assert.Equal(ActionKind.Script, bt.Actions[0].Kind); Assert.Equal("bump", bt.Actions[0].Name);
        }
    }

    [Fact]
    public void AMissingClassLoadsDoesNothingAndWarnsOnce()
    {
        var d = Rig();
        d.Scripts.Add(new ScriptData("gone", "Test.NotThere", ScriptKind.Node) { Target = "body" });
        var warnings = new List<string>();
        void On(string w) { lock (warnings) warnings.Add(w); }
        Scripts.Warned += On;
        try
        {
            var back = RigBinary.Read(RigBinary.Write(d));
            var s1 = new SkeletonInstance(back);
            var s2 = new SkeletonInstance(back);
            s1.Update(0.1f); s2.Update(0.1f);
            Assert.Null(s1.FindScript("gone"));
            var list = new DrawList { PixelsPerUnit = 1 };
            list.Add(s1);
            lock (warnings) Assert.Single(warnings, w => w.Contains("Test.NotThere"));
        }
        finally { Scripts.Warned -= On; }
    }

    [Fact]
    public void ANodeScriptDrawingAllocatesNothingPerFrame()
    {
        var s = new SkeletonInstance(NodeRig());
        var list = new DrawList { PixelsPerUnit = 1 };
        void Frame() { s.Update(1 / 60f); list.Clear(); list.Add(s); }
        for (int i = 0; i < 120; i++) Frame();
        long best = long.MaxValue;
        for (int w = 0; w < 3; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) Frame();
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, best);
    }

    [Fact]
    public void ScriptTestsRunAndReport()
    {
        Scripts.RegisterTest("Test.Spinner turns", t =>
        {
            var s = t.Run("Test.Spinner", ScriptTest.Number("speed", 10));
            s.Update(1);
            t.Near(s.FindBone("root")!.Pose.Rotation, 10, 0.01f, "the bone turned");
        });
        Scripts.RegisterTest("Test.failing", t => t.Check(false, "meant to fail"));
        var results = Scripts.RunTests("Test.");
        Assert.True(results.Single(r => r.Name == "Test.Spinner turns").Passed);
        var bad = results.Single(r => r.Name == "Test.failing");
        Assert.False(bad.Passed); Assert.Equal("meant to fail", bad.Message);
    }
}
