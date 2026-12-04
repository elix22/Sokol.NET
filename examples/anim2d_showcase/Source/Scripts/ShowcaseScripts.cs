using System;
using System.Collections.Generic;
using Anim2D;

// Scene 17's scripts (plan M11): one class per hook, compiled into the game. The showcase registers them with one call each
// (ShowcaseScripts.Register); the editor project that made scripted.rig.json builds this same file.
namespace Showcase
{
    /// <summary>Sparks going round the bone, a glowing core; a tap sets them flying out.</summary>
    public class Sparks : NodeScript
    {
        float _t, _burst;
        readonly Paint _glow = new() { Kind = PaintKind.Radial };

        public override void Declare(List<ScriptSetting> s)
        {
            s.Add(ScriptSetting.NumberOf("count", 12, 3, 48));
            s.Add(ScriptSetting.NumberOf("radius", 70, 10, 300));
            s.Add(ScriptSetting.NumberOf("speed", 1, 0, 10));
            s.Add(ScriptSetting.ColorOf("colour", new Rgba(1f, 0.78f, 0.25f, 1f)));
        }

        public override void Start()
        {
            _glow.Stops.Add(new GradientStop { Position = 0, Color = new Rgba(1, 1, 1, 0.9f) });
            _glow.Stops.Add(new GradientStop { Position = 1, Color = new Rgba(1, 1, 1, 0) });
        }

        public override void Advance(float delta)
        {
            _t += delta * Number(2);
            _burst = MathF.Max(0, _burst - delta * 1.5f);
        }

        public override void Draw(ScriptCanvas c)
        {
            var colour = Color(3);
            float r = Number(1) * (1 + _burst * 0.8f);
            // the core: a radial glow tinted by the colour
            var glow = colour; glow.A *= 0.85f;
            _glow.Tint = glow; _glow.X0 = 0; _glow.Y0 = 0; _glow.X1 = r * 0.6f; _glow.Y1 = 0;
            c.BeginPath().Circle(0, 0, r * 0.6f).Fill(_glow);
            int n = (int)Number(0);
            for (int i = 0; i < n; i++)
            {
                float a = _t + i * MathF.Tau / n, size = 5 + 3 * MathF.Sin(_t * 3 + i);
                c.BeginPath().Circle(MathF.Cos(a) * r, MathF.Sin(a) * r, size).Fill(colour);
            }
            c.BeginPath().Circle(0, 0, r).Stroke(new Rgba(colour.R, colour.G, colour.B, 0.35f), 2);
        }

        public override bool Pointer(float x, float y, StateMachineInstance.PointerPhase phase)
        {
            if (phase != StateMachineInstance.PointerPhase.Down || x * x + y * y > Number(1) * Number(1)) return false;
            _burst = 1;
            return true;
        }
    }

    /// <summary>The box's children placed round a circle (a radial menu).</summary>
    public class Ring : LayoutScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("turn", 0));

        public override void Arrange(LayoutPlacer p)
        {
            float cx = p.Width / 2, cy = p.Height / 2;
            for (int i = 0; i < p.Count; i++)
            {
                var (w, h) = p.Measure(i, p.Width, p.Height);
                float rx = cx - w / 2, ry = cy - h / 2;
                float a = (Number(0) - 90 + i * 360f / p.Count) * MathF.PI / 180;
                p.Place(i, cx + MathF.Cos(a) * rx - w / 2, cy + MathF.Sin(a) * ry - h / 2, w, h);
            }
            p.ContentWidth = p.Width; p.ContentHeight = p.Height;
        }
    }

    /// <summary>A shape's outline breathing in and out along a wave that runs round it.</summary>
    public class Wobble : PathEffectScript
    {
        public override bool Animated => true;
        public override void Declare(List<ScriptSetting> s) { s.Add(ScriptSetting.NumberOf("depth", 0.12f, 0, 0.5f)); s.Add(ScriptSetting.NumberOf("speed", 2, 0, 10)); }

        public override void Apply(ReadOnlySpan<float> k, bool closed, PathWriter o)
        {
            float t = (Skeleton?.Time ?? 0) * Number(1), d = Number(0);
            int n = k.Length / 6;
            for (int i = 0; i < n; i++)
            {
                float f = 1 + d * MathF.Sin(t + i * MathF.Tau * 2 / n);
                int j = i * 6;
                o.Knot(k[j] * f, k[j + 1] * f, k[j + 2] * f, k[j + 3] * f, k[j + 4] * f, k[j + 5] * f);
            }
            o.Close(closed);
        }
    }

    /// <summary>A number put on steps (a bar that fills a notch at a time), both ways.</summary>
    public class Steps : ConverterScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("steps", 4, 1, 100));
        public override float Convert(float v) => MathF.Round(Math.Clamp(v, 0, 1) * Number(0)) / Number(0);
        public override float ConvertBack(float v) => v;
    }

    /// <summary>Lets the machine move on when its energy has reached the threshold.</summary>
    public class Charged : ConditionScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("threshold", 1, 0, 10));
        public override bool Test(StateMachineInstance m) => m.GetNumber("energy") >= Number(0) - 1e-4f;
    }

    /// <summary>Counts a pulse and spends the energy.</summary>
    public class Pulse : ActionScript
    {
        public override void Run(StateMachineInstance m)
        {
            m.SetNumber("pulses", m.GetNumber("pulses") + 1);
            m.SetNumber("energy", 0);
        }
    }

    /// <summary>An ease that springs past the key and settles (bounces: how many times it swings).</summary>
    public class Springy : CurveScript
    {
        public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("bounces", 3, 0.5f, 10));
        public override float Ease(float u) => 1 - MathF.Cos(u * MathF.PI * Number(0)) * MathF.Pow(1 - u, 2);
    }

    /// <summary>The scripts' own tests (the editor runs them; so does ANIM2D_SCRIPT_TESTS=1 for the showcase).</summary>
    public static class ScriptChecks
    {
        [Anim2DTest]
        public static void StepsRoundToNotches(ScriptTest t)
        {
            var s = t.Run("Showcase.Steps", ScriptTest.Number("steps", 4));
            if (!t.Check(s.FindScript("script") is Steps, "a Steps converter is made")) return;
            var steps = (Steps)s.FindScript("script")!;
            t.Near(steps.Convert(0.6f), 0.5f, 1e-5f, "0.6 on four notches");
            t.Near(steps.Convert(2f), 1f, 1e-5f, "past the end: full");
        }

        [Anim2DTest]
        public static void SpringySettlesOnTheKey(ScriptTest t)
        {
            var d = new SkeletonData();
            d.Bones.Add(new BoneData(0, "root", null));
            var use = new ScriptData("springy", "Showcase.Springy", ScriptKind.Curve);
            d.Scripts.Add(use);
            var tl = new BoneTimeline(2, 0, BoneProperty.TranslateY);
            tl.SetKey(0, 0, new float[] { 0 }); tl.SetKey(1, 1, new float[] { 10 });
            tl.SetScriptCurve(0, use);
            t.Near(tl.ValueAt(0, 0), 0, 1e-4f, "starts on the first key");
            t.Near(tl.ValueAt(0.999f, 0), 10, 0.05f, "settles on the second");
            t.Check(tl.ValueAt(0.35f, 0) > 10, "and springs past it on the way");
        }

        [Anim2DTest]
        public static void SparksTakeATapInside(ScriptTest t)
        {
            var s = t.Run("Showcase.Sparks", ScriptTest.Number("radius", 50));
            t.Check(s.ScriptPointer(10, 10, StateMachineInstance.PointerPhase.Down), "a tap inside is taken");
            t.Check(!s.ScriptPointer(80, 80, StateMachineInstance.PointerPhase.Down), "a tap outside is not");
        }
    }

    public static class ShowcaseScripts
    {
        /// <summary>The plain game's registration: one call per class, and its tests.</summary>
        public static void Register()
        {
            Scripts.Register("Showcase.Sparks", () => new Sparks());
            Scripts.Register("Showcase.Ring", () => new Ring());
            Scripts.Register("Showcase.Wobble", () => new Wobble());
            Scripts.Register("Showcase.Steps", () => new Steps());
            Scripts.Register("Showcase.Charged", () => new Charged());
            Scripts.Register("Showcase.Pulse", () => new Pulse());
            Scripts.Register("Showcase.Springy", () => new Springy());
            Scripts.RegisterTest("Showcase.ScriptChecks.StepsRoundToNotches", ScriptChecks.StepsRoundToNotches);
            Scripts.RegisterTest("Showcase.ScriptChecks.SpringySettlesOnTheKey", ScriptChecks.SpringySettlesOnTheKey);
            Scripts.RegisterTest("Showcase.ScriptChecks.SparksTakeATapInside", ScriptChecks.SparksTakeATapInside);
        }
    }
}
