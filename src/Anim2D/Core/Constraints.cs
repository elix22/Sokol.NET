using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>Shared data of a constraint: its name and place in the update order.</summary>
    public abstract class ConstraintData
    {
        public readonly string Name;
        /// <summary>Position in the update order (lower first). Equal orders keep list order.</summary>
        public int Order;
        /// <summary>When true, the constraint is active only while a skin that lists it is worn (milestone 4 skins).</summary>
        public bool SkinRequired;
        protected ConstraintData(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }
        public override string ToString() => Name;
        internal abstract Constraint CreateInstance(SkeletonInstance s);
    }

    /// <summary>A constraint on one character. Its keyable values start at the data's values.</summary>
    public abstract class Constraint
    {
        public bool Active = true;
        public abstract ConstraintData DataBase { get; }
        public abstract void SetToSetupPose();
        /// <summary>Adjusts the final pose of the constrained bones and recomputes their world transforms.</summary>
        public abstract void Apply(SkeletonInstance skeleton);
        /// <summary>Bones this constraint writes, for recomputing their children.</summary>
        /// <summary>The bones the constraint moves (a list: walked with an index, no iterator).</summary>
        public abstract IReadOnlyList<Bone> Constrained { get; }
    }

    // ── IK ────────────────────────────────────────────────────────────────────────────────────────────

    public sealed class IkConstraintData : ConstraintData
    {
        /// <summary>One bone, two bones (parent then child), or a longer chain (root first).</summary>
        public readonly List<BoneData> Bones = new();
        public BoneData Target = null!;
        public float Mix = 1f;
        /// <summary>Two-bone: true bends one way, false the other.</summary>
        public bool BendPositive = true;
        /// <summary>Two-bone: distance from full reach over which the limb eases instead of snapping straight.</summary>
        public float Softness;
        /// <summary>Lengthen the bones when the target is out of reach.</summary>
        public bool Stretch;
        /// <summary>One-bone: shorten the bone when the target is closer than its length.</summary>
        public bool Compress;
        /// <summary>When stretching or compressing, scale the bone's thickness too, keeping its area.</summary>
        public bool KeepVolume;
        /// <summary>Chains of three or more: passes and how close is close enough.</summary>
        public int Iterations = 10;
        public float Tolerance = 0.01f;

        public IkConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new IkConstraint(this, s);
    }

    public sealed class IkConstraint : Constraint
    {
        public readonly IkConstraintData Data;
        public readonly Bone[] Bones;
        public readonly Bone Target;
        public float Mix, Softness;
        public bool BendPositive, Stretch, Compress;

        internal IkConstraint(IkConstraintData d, SkeletonInstance s)
        {
            Data = d;
            if (d.Bones.Count == 0) throw new InvalidOperationException($"IK '{d.Name}' has no bones");
            Bones = new Bone[d.Bones.Count];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = s.Bones[d.Bones[i].Index];
            Target = s.Bones[d.Target.Index];
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        public override IReadOnlyList<Bone> Constrained => Bones;

        public override void SetToSetupPose()
        {
            Mix = Data.Mix; Softness = Data.Softness; BendPositive = Data.BendPositive; Stretch = Data.Stretch; Compress = Data.Compress;
        }

        public override void Apply(SkeletonInstance skeleton)
        {
            if (Mix <= 0f) return;
            var t = new Vector2(Target.WorldX, Target.WorldY);
            switch (Bones.Length)
            {
                case 1: One(Bones[0], t); break;
                case 2: Two(Bones[0], Bones[1], t); break;
                default: Chain(t); break;
            }
        }

        void One(Bone b, Vector2 t)
        {
            float desired = MathF.Atan2(t.Y - b.WorldY, t.X - b.WorldX) * M.RadDeg;
            Rotate(b, desired, Mix);
            if ((Stretch || Compress) && b.Data.Length > 0)
            {
                float dist = Vector2.Distance(t, new Vector2(b.WorldX, b.WorldY));
                float len = b.Data.Length * b.WorldScaleX;
                if (len > 1e-5f && ((Stretch && dist > len) || (Compress && dist < len)))
                    ScaleLength(b, 1f + (dist / len - 1f) * Mix);
            }
            b.UpdateWorldTransform();
        }

        /// <summary>Turns a bone so its X axis points at <paramref name="worldDeg"/>, by <paramref name="mix"/>.</summary>
        static void Rotate(Bone b, float worldDeg, float mix)
        {
            float current = b.WorldRotationX;
            float diff = M.WrapDeg(worldDeg - current);
            // Convert the world turn into the bone's local rotation (a mirrored parent turns the other way).
            float sign = 1f;
            if (b.Parent != null)
            {
                var p = b.Parent;
                if (p.A * p.D - p.B * p.C < 0) sign = -1f;
            }
            else if (b.Skeleton.ScaleX * b.Skeleton.ScaleY < 0) sign = -1f;
            b.Applied.Rotation += diff * mix * sign;
        }

        void ScaleLength(Bone b, float factor)
        {
            b.Applied.ScaleX *= factor;
            if (Data.KeepVolume && factor > 1e-4f) b.Applied.ScaleY /= MathF.Sqrt(factor);
        }

        void Two(Bone parent, Bone child, Vector2 t)
        {
            var p0 = new Vector2(parent.WorldX, parent.WorldY);
            var c0 = new Vector2(child.WorldX, child.WorldY);
            float l1 = Vector2.Distance(p0, c0);
            float l2 = child.Data.Length * child.WorldScaleX;
            if (l1 < 1e-5f || l2 < 1e-5f) { One(parent, t); return; }

            float d = Vector2.Distance(p0, t);
            float reach = l1 + l2;
            // Softness: within `softness` of full reach, ease the distance so the limb never snaps straight.
            float sd = Softness * MathF.Max(0f, 1f);
            if (sd > 0f && d > reach - sd)
            {
                float x = d - (reach - sd);
                d = reach - sd + sd * (1f - MathF.Exp(-x / sd));
            }
            if (Stretch && d > reach && Softness <= 0f)
            {
                float f = 1f + (d / reach - 1f) * Mix;
                ScaleLength(parent, f);
                // A child that inherits scale is already lengthened by its parent.
                if (!child.Applied.InheritScale) ScaleLength(child, f);
                l1 *= f; l2 *= f; reach = l1 + l2;
            }
            d = Math.Clamp(d, MathF.Abs(l1 - l2) + 1e-4f, reach - 1e-4f);

            // Law of cosines: angle at the parent between the target line and the upper bone.
            float cosA = (l1 * l1 + d * d - l2 * l2) / (2f * l1 * d);
            float a = MathF.Acos(Math.Clamp(cosA, -1f, 1f));
            float toTarget = MathF.Atan2(t.Y - p0.Y, t.X - p0.X);
            float bend = BendPositive ? 1f : -1f;
            if (parent.Skeleton.ScaleX * parent.Skeleton.ScaleY < 0) bend = -bend;
            float upper = (toTarget + a * bend) * M.RadDeg;

            // The child's start is offset from the parent's X axis by a fixed angle (where it is attached).
            float attach = MathF.Atan2(c0.Y - p0.Y, c0.X - p0.X) * M.RadDeg - parent.WorldRotationX;
            Rotate(parent, upper - attach, Mix);
            parent.UpdateWorldTransform();
            child.UpdateWorldTransform();
            var c1 = new Vector2(child.WorldX, child.WorldY);
            float lower = MathF.Atan2(t.Y - c1.Y, t.X - c1.X) * M.RadDeg;
            Rotate(child, lower, Mix);
            child.UpdateWorldTransform();
        }

        void Chain(Vector2 t)
        {
            // FABRIK on joint positions, then turn each bone to match.
            int n = Bones.Length;
            Span<Vector2> j = stackalloc Vector2[n + 1];
            Span<float> len = stackalloc float[n];
            for (int i = 0; i < n; i++) j[i] = new Vector2(Bones[i].WorldX, Bones[i].WorldY);
            var last = Bones[n - 1];
            j[n] = last.LocalToWorld(new Vector2(last.Data.Length, 0));
            float total = 0;
            for (int i = 0; i < n; i++) { len[i] = Vector2.Distance(j[i], j[i + 1]); total += len[i]; }
            var root = j[0];
            if (Vector2.Distance(root, t) >= total)
            {
                var dir = Vector2.Normalize(t - root);
                for (int i = 1; i <= n; i++) j[i] = j[i - 1] + dir * len[i - 1];
            }
            else
            {
                for (int it = 0; it < Data.Iterations; it++)
                {
                    j[n] = t;
                    for (int i = n - 1; i >= 0; i--) j[i] = j[i + 1] + SafeDir(j[i] - j[i + 1]) * len[i];
                    j[0] = root;
                    for (int i = 1; i <= n; i++) j[i] = j[i - 1] + SafeDir(j[i] - j[i - 1]) * len[i - 1];
                    if (Vector2.Distance(j[n], t) < Data.Tolerance) break;
                }
            }
            for (int i = 0; i < n; i++)
            {
                var b = Bones[i];
                b.UpdateWorldTransform();
                var from = new Vector2(b.WorldX, b.WorldY);
                float desired = MathF.Atan2(j[i + 1].Y - from.Y, j[i + 1].X - from.X) * M.RadDeg;
                Rotate(b, desired, Mix);
                b.UpdateWorldTransform();
            }
        }

        static Vector2 SafeDir(Vector2 v) { float l = v.Length(); return l < 1e-6f ? new Vector2(1, 0) : v / l; }
    }

    // ── Transform ─────────────────────────────────────────────────────────────────────────────────────

    public enum TransformProperty : byte { Rotate, X, Y, ScaleX, ScaleY, ShearY }

    /// <summary>One source property mapped onto one target property: target += (source * scale + offset), clamped.</summary>
    public struct PropertyMap
    {
        public TransformProperty From, To;
        public float Offset, Scale;
        public float Min, Max;
        public bool Clamp;
    }

    public sealed class TransformConstraintData : ConstraintData
    {
        public BoneData Source = null!;
        public readonly List<BoneData> Bones = new();
        public readonly List<PropertyMap> Maps = new();
        /// <summary>Read the source in its local space instead of world space.</summary>
        public bool LocalSource;
        /// <summary>Write the targets in their local space instead of world space.</summary>
        public bool LocalTarget;
        /// <summary>Add to the targets' own values instead of replacing them.</summary>
        public bool Additive;
        /// <summary>One mix per target property.</summary>
        public float MixRotate = 1, MixX = 1, MixY = 1, MixScaleX = 1, MixScaleY = 1, MixShearY = 1;

        public TransformConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new TransformConstraint(this, s);

        /// <summary>The common case: copy all six properties one to one.</summary>
        public void CopyAll()
        {
            Maps.Clear();
            foreach (TransformProperty p in Enum.GetValues<TransformProperty>())
                Maps.Add(new PropertyMap { From = p, To = p, Scale = 1 });
        }
    }

    public sealed class TransformConstraint : Constraint
    {
        public readonly TransformConstraintData Data;
        public readonly Bone Source;
        public readonly Bone[] Bones;
        public float MixRotate, MixX, MixY, MixScaleX, MixScaleY, MixShearY;

        internal TransformConstraint(TransformConstraintData d, SkeletonInstance s)
        {
            Data = d;
            Source = s.Bones[d.Source.Index];
            Bones = new Bone[d.Bones.Count];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = s.Bones[d.Bones[i].Index];
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        public override IReadOnlyList<Bone> Constrained => Bones;

        public override void SetToSetupPose()
        {
            MixRotate = Data.MixRotate; MixX = Data.MixX; MixY = Data.MixY;
            MixScaleX = Data.MixScaleX; MixScaleY = Data.MixScaleY; MixShearY = Data.MixShearY;
        }

        float Read(TransformProperty p)
        {
            if (Data.LocalSource)
            {
                var a = Source.Applied;
                return p switch
                {
                    TransformProperty.Rotate => a.Rotation, TransformProperty.X => a.X, TransformProperty.Y => a.Y,
                    TransformProperty.ScaleX => a.ScaleX, TransformProperty.ScaleY => a.ScaleY, _ => a.ShearY,
                };
            }
            return p switch
            {
                TransformProperty.Rotate => Source.WorldRotationX,
                TransformProperty.X => Source.WorldX,
                TransformProperty.Y => Source.WorldY,
                TransformProperty.ScaleX => Source.WorldScaleX,
                TransformProperty.ScaleY => Source.WorldScaleY,
                _ => MathF.Atan2(Source.D, Source.B) * M.RadDeg - Source.WorldRotationX - 90f,
            };
        }

        float MixOf(TransformProperty p) => p switch
        {
            TransformProperty.Rotate => MixRotate, TransformProperty.X => MixX, TransformProperty.Y => MixY,
            TransformProperty.ScaleX => MixScaleX, TransformProperty.ScaleY => MixScaleY, _ => MixShearY,
        };

        public override void Apply(SkeletonInstance skeleton)
        {
            var s315 = Bones.AsSpan();
            for (int i315 = 0; i315 < s315.Length; i315++)
            {
                var b = s315[i315];
                var s317 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Maps);
                for (int i317 = 0; i317 < s317.Length; i317++)
                {
                    var map = s317[i317];
                    float mix = MixOf(map.To);
                    if (mix == 0) continue;
                    float v = Read(map.From) * map.Scale + map.Offset;
                    if (map.Clamp) v = Math.Clamp(v, map.Min, map.Max);
                    Write(b, map.To, v, mix);
                }
                b.UpdateWorldTransform();
            }
        }

        void Write(Bone b, TransformProperty p, float v, float mix)
        {
            ref var a = ref b.Applied;
            if (Data.LocalTarget)
            {
                switch (p)
                {
                    case TransformProperty.Rotate: a.Rotation = Data.Additive ? a.Rotation + v * mix : a.Rotation + M.WrapDeg(v - a.Rotation) * mix; break;
                    case TransformProperty.X: a.X = Data.Additive ? a.X + v * mix : M.Lerp(a.X, v, mix); break;
                    case TransformProperty.Y: a.Y = Data.Additive ? a.Y + v * mix : M.Lerp(a.Y, v, mix); break;
                    case TransformProperty.ScaleX: a.ScaleX = Data.Additive ? a.ScaleX * (1 + (v - 1) * mix) : M.Lerp(a.ScaleX, v, mix); break;
                    case TransformProperty.ScaleY: a.ScaleY = Data.Additive ? a.ScaleY * (1 + (v - 1) * mix) : M.Lerp(a.ScaleY, v, mix); break;
                    case TransformProperty.ShearY: a.ShearY = Data.Additive ? a.ShearY + v * mix : M.Lerp(a.ShearY, v, mix); break;
                }
                return;
            }
            // World space: express the wanted world value as a change of the local value.
            switch (p)
            {
                case TransformProperty.Rotate:
                {
                    float target = Data.Additive ? b.WorldRotationX + v : v;
                    float diff = M.WrapDeg(target - b.WorldRotationX);
                    bool mirrored = b.Parent != null ? b.Parent.A * b.Parent.D - b.Parent.B * b.Parent.C < 0 : b.Skeleton.ScaleX * b.Skeleton.ScaleY < 0;
                    a.Rotation += diff * mix * (mirrored ? -1 : 1);
                    break;
                }
                case TransformProperty.X:
                case TransformProperty.Y:
                {
                    var world = new Vector2(b.WorldX, b.WorldY);
                    var want = world;
                    if (p == TransformProperty.X) want.X = Data.Additive ? world.X + v : v; else want.Y = Data.Additive ? world.Y + v : v;
                    var target = Vector2.Lerp(world, want, mix);
                    var local = b.Parent != null ? b.Parent.WorldToLocal(target)
                        : new Vector2((target.X - b.Skeleton.X) / NonZero(b.Skeleton.ScaleX), (target.Y - b.Skeleton.Y) / NonZero(b.Skeleton.ScaleY));
                    a.X = local.X; a.Y = local.Y;
                    break;
                }
                case TransformProperty.ScaleX:
                {
                    float cur = b.WorldScaleX;
                    if (cur > 1e-6f) a.ScaleX *= 1 + ((Data.Additive ? cur * v : v) / cur - 1) * mix;
                    break;
                }
                case TransformProperty.ScaleY:
                {
                    float cur = b.WorldScaleY;
                    if (cur > 1e-6f) a.ScaleY *= 1 + ((Data.Additive ? cur * v : v) / cur - 1) * mix;
                    break;
                }
                case TransformProperty.ShearY:
                    a.ShearY = Data.Additive ? a.ShearY + v * mix : M.Lerp(a.ShearY, v, mix);
                    break;
            }
        }

        static float NonZero(float v) => MathF.Abs(v) < 1e-6f ? 1e-6f : v;
    }
}
