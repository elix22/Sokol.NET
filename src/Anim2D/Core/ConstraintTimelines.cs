using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>A constraint setting an animation can key.</summary>
    public enum ConstraintValue : byte
    {
        Mix, Softness, Position, Spacing, MixRotate, MixX, MixY, MixScaleX, MixScaleY, MixShearY,
        Inertia, Strength, Damping, Mass, Wind, Gravity, Time, Distance,
    }

    public static class ConstraintValues
    {
        public static readonly string[] Names =
        {
            "mix", "softness", "position", "spacing", "mixRotate", "mixX", "mixY", "mixScaleX", "mixScaleY", "mixShearY",
            "inertia", "strength", "damping", "mass", "wind", "gravity", "time", "distance",
        };

        public static string Name(ConstraintValue v) => Names[(int)v];

        public static bool TryParse(string name, out ConstraintValue v)
        {
            int i = Array.IndexOf(Names, name);
            v = (ConstraintValue)Math.Max(i, 0);
            return i >= 0;
        }

        /// <summary>Whether constraints of this kind have the setting, and its value in the data.</summary>
        public static bool TrySetup(ConstraintData d, ConstraintValue v, out float value)
        {
            value = 0;
            switch (d)
            {
                case IkConstraintData ik:
                    if (v == ConstraintValue.Mix) { value = ik.Mix; return true; }
                    if (v == ConstraintValue.Softness) { value = ik.Softness; return true; }
                    return false;
                case TransformConstraintData tc:
                    switch (v)
                    {
                        case ConstraintValue.MixRotate: value = tc.MixRotate; return true;
                        case ConstraintValue.MixX: value = tc.MixX; return true;
                        case ConstraintValue.MixY: value = tc.MixY; return true;
                        case ConstraintValue.MixScaleX: value = tc.MixScaleX; return true;
                        case ConstraintValue.MixScaleY: value = tc.MixScaleY; return true;
                        case ConstraintValue.MixShearY: value = tc.MixShearY; return true;
                    }
                    return false;
                case PathConstraintData pc:
                    switch (v)
                    {
                        case ConstraintValue.Position: value = pc.Position; return true;
                        case ConstraintValue.Spacing: value = pc.Spacing; return true;
                        case ConstraintValue.MixRotate: value = pc.MixRotate; return true;
                        case ConstraintValue.MixX: value = pc.MixX; return true;
                        case ConstraintValue.MixY: value = pc.MixY; return true;
                    }
                    return false;
                case DistanceConstraintData dc:
                    if (v == ConstraintValue.Mix) { value = dc.Mix; return true; }
                    if (v == ConstraintValue.Distance) { value = dc.Distance; return true; }
                    return false;
                case SliderConstraintData sl:
                    if (v == ConstraintValue.Mix) { value = sl.Mix; return true; }
                    if (v == ConstraintValue.Time) { value = sl.Time; return true; }
                    return false;
                case PhysicsConstraintData ph:
                    switch (v)
                    {
                        case ConstraintValue.Mix: value = ph.Mix; return true;
                        case ConstraintValue.Inertia: value = ph.Inertia; return true;
                        case ConstraintValue.Strength: value = ph.Strength; return true;
                        case ConstraintValue.Damping: value = ph.Damping; return true;
                        case ConstraintValue.Mass: value = ph.Mass; return true;
                        case ConstraintValue.Wind: value = ph.Wind; return true;
                        case ConstraintValue.Gravity: value = ph.Gravity; return true;
                    }
                    return false;
            }
            return false;
        }

        /// <summary>Changes the setting in the data (an editor's change; characters made afterwards start from it).</summary>
        public static bool TrySetSetup(ConstraintData d, ConstraintValue v, float value)
        {
            if (!TrySetup(d, v, out _)) return false;
            switch (d)
            {
                case IkConstraintData ik: if (v == ConstraintValue.Mix) ik.Mix = value; else ik.Softness = value; break;
                case SliderConstraintData sl: if (v == ConstraintValue.Mix) sl.Mix = value; else sl.Time = value; break;
                case DistanceConstraintData dc: if (v == ConstraintValue.Mix) dc.Mix = value; else dc.Distance = value; break;
                case TransformConstraintData tc:
                    switch (v)
                    {
                        case ConstraintValue.MixRotate: tc.MixRotate = value; break;
                        case ConstraintValue.MixX: tc.MixX = value; break;
                        case ConstraintValue.MixY: tc.MixY = value; break;
                        case ConstraintValue.MixScaleX: tc.MixScaleX = value; break;
                        case ConstraintValue.MixScaleY: tc.MixScaleY = value; break;
                        default: tc.MixShearY = value; break;
                    }
                    break;
                case PathConstraintData pc:
                    switch (v)
                    {
                        case ConstraintValue.Position: pc.Position = value; break;
                        case ConstraintValue.Spacing: pc.Spacing = value; break;
                        case ConstraintValue.MixRotate: pc.MixRotate = value; break;
                        case ConstraintValue.MixX: pc.MixX = value; break;
                        default: pc.MixY = value; break;
                    }
                    break;
                case PhysicsConstraintData ph:
                    switch (v)
                    {
                        case ConstraintValue.Mix: ph.Mix = value; break;
                        case ConstraintValue.Inertia: ph.Inertia = value; break;
                        case ConstraintValue.Strength: ph.Strength = value; break;
                        case ConstraintValue.Damping: ph.Damping = value; break;
                        case ConstraintValue.Mass: ph.Mass = value; break;
                        case ConstraintValue.Wind: ph.Wind = value; break;
                        default: ph.Gravity = value; break;
                    }
                    break;
            }
            return true;
        }

        /// <summary>The setting's current value on one character.</summary>
        public static ref float Ref(Constraint c, ConstraintValue v)
        {
            switch (c)
            {
                case IkConstraint ik:
                    if (v == ConstraintValue.Softness) return ref ik.Softness;
                    return ref ik.Mix;
                case TransformConstraint tc:
                    if (v == ConstraintValue.MixX) return ref tc.MixX;
                    if (v == ConstraintValue.MixY) return ref tc.MixY;
                    if (v == ConstraintValue.MixScaleX) return ref tc.MixScaleX;
                    if (v == ConstraintValue.MixScaleY) return ref tc.MixScaleY;
                    if (v == ConstraintValue.MixShearY) return ref tc.MixShearY;
                    return ref tc.MixRotate;
                case PathConstraint pc:
                    if (v == ConstraintValue.Position) return ref pc.Position;
                    if (v == ConstraintValue.Spacing) return ref pc.Spacing;
                    if (v == ConstraintValue.MixX) return ref pc.MixX;
                    if (v == ConstraintValue.MixY) return ref pc.MixY;
                    return ref pc.MixRotate;
                case DistanceConstraint dc:
                    if (v == ConstraintValue.Distance) return ref dc.Distance;
                    return ref dc.Mix;
                case SliderConstraint sl:
                    if (v == ConstraintValue.Time) return ref sl.Time;
                    return ref sl.Mix;
                case PhysicsConstraint ph:
                    if (v == ConstraintValue.Inertia) return ref ph.Inertia;
                    if (v == ConstraintValue.Strength) return ref ph.Strength;
                    if (v == ConstraintValue.Damping) return ref ph.Damping;
                    if (v == ConstraintValue.Mass) return ref ph.Mass;
                    if (v == ConstraintValue.Wind) return ref ph.Wind;
                    if (v == ConstraintValue.Gravity) return ref ph.Gravity;
                    return ref ph.Mix;
            }
            throw new NotSupportedException(c.GetType().Name);
        }
    }

    /// <summary>Keys one setting of one constraint (a mix, a path position, a physics strength…).</summary>
    public sealed class ConstraintTimeline : CurveTimeline
    {
        /// <summary>Index of the constraint in <see cref="SkeletonData.Constraints"/>.</summary>
        public readonly int ConstraintIndex;
        public readonly ConstraintValue Value;

        public ConstraintTimeline(int keyCount, int constraintIndex, ConstraintValue value) : base(keyCount, 1)
        {
            ConstraintIndex = constraintIndex; Value = value;
        }

        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.ConstraintValue, ConstraintIndex * 32 + (int)Value); } }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var c = skeleton.ConstraintAt(ConstraintIndex);
            ref float cur = ref ConstraintValues.Ref(c, Value);
            float v = ValueAt(time, 0);
            if (mode == MixMode.Add)
            {
                ConstraintValues.TrySetup(c.DataBase, Value, out float setup);
                cur += (v - setup) * alpha;
            }
            else cur += (v - cur) * alpha;
        }
    }

    /// <summary>Keys that drop the lag and motion of one physics constraint, or of all of them.</summary>
    public sealed class PhysicsResetTimeline : Timeline
    {
        /// <summary>Index of the constraint in <see cref="SkeletonData.Constraints"/>, or -1 for every physics constraint.</summary>
        public readonly int ConstraintIndex;

        public PhysicsResetTimeline(int keyCount, int constraintIndex) : base(keyCount) { ConstraintIndex = constraintIndex; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.PhysicsReset, ConstraintIndex + 1); } }

        public void SetKey(int key, float time) => Times[key] = time;

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            // Keys crossed since this character last applied this timeline (on the previous frame) fire once.
            var memory = skeleton.ResetMemory;
            bool fresh = !memory.TryGetValue(this, out var last) || last.frame < skeleton.Frame - 1;
            memory[this] = (time, skeleton.Frame);
            if (!fresh && last.frame == skeleton.Frame) return;
            float from = fresh ? -1f : last.time;
            bool fire = false;
            var s221 = Times.AsSpan();
            for (int i221 = 0; i221 < s221.Length; i221++)
            {
                var t = s221[i221];
                if (time >= from) { if (t > from && t <= time) fire = true; }
                else if (t > from || t <= time) fire = true;   // looped back to the start
            }
            if (!fire) return;
            if (ConstraintIndex < 0) skeleton.ResetPhysics();
            else if (skeleton.ConstraintAt(ConstraintIndex) is PhysicsConstraint p) p.Reset();
        }
    }
}
