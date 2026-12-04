using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>Which of a bone's values physics moves.</summary>
    [Flags]
    public enum PhysicsAffects : byte { None = 0, X = 1, Y = 2, Rotate = 4, ScaleX = 8, ShearX = 16 }

    /// <summary>What physics does on an update (set on <see cref="SkeletonInstance.PhysicsMode"/>).</summary>
    public enum PhysicsMode : byte
    {
        /// <summary>Simulate the time that passed.</summary>
        Run,
        /// <summary>Keep the current lag without simulating (a paused game).</summary>
        Hold,
        /// <summary>Settle at once: no lag, no motion. The mode goes back to Run afterwards.</summary>
        Reset,
        /// <summary>Do not apply physics: bones show the animation only. The simulation state is kept.</summary>
        Skip,
    }

    /// <summary>
    /// A bone that lags behind its animated pose, swings and settles: a damped spring per simulated point, stepped at a
    /// fixed rate so the motion is the same at any frame rate. Physics is for looks only — game rules must never read a
    /// physics-driven bone (results can differ between devices).
    /// </summary>
    public sealed class PhysicsConstraintData : ConstraintData
    {
        public BoneData Bone = null!;
        public PhysicsAffects Affects = PhysicsAffects.Rotate;
        /// <summary>Simulation step in seconds.</summary>
        public float Step = 1f / 60f;
        /// <summary>0 to 1: how much of the bone's own movement is left behind (1 = all of it, 0 = none).</summary>
        public float Inertia = 1f;
        /// <summary>Spring stiffness: how hard the bone is pulled back to its animated pose.</summary>
        public float Strength = 100f;
        /// <summary>Damping ratio: 1 settles without overshoot, lower values swing longer.</summary>
        public float Damping = 0.4f;
        public float Mass = 1f;
        /// <summary>Strengths of the instance's wind and gravity on this bone (in reference sizes per second squared).</summary>
        public float Wind, Gravity;
        public float Mix = 1f;
        /// <summary>The furthest a simulated point may lag behind, in skeleton units.</summary>
        public float Limit = 5000f;

        public PhysicsConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new PhysicsConstraint(this, s);
    }

    public sealed class PhysicsConstraint : Constraint
    {
        public readonly PhysicsConstraintData Data;
        public readonly Bone Bone;
        public float Inertia, Strength, Damping, Mass, Wind, Gravity, Mix;

        // Two simulated points, as offsets from where the animation puts them, in skeleton units:
        // the bone's origin (for X and Y) and its tip (for rotation, scale and shear). Each keeps the state
        // of the last two steps, so the picture between steps is interpolated.
        Vector2 _origin, _originPrev, _originVel, _tip, _tipPrev, _tipVel;
        Vector2 _originTarget, _tipTarget;
        float _carry;
        bool _started;

        internal PhysicsConstraint(PhysicsConstraintData d, SkeletonInstance s)
        {
            Data = d;
            Bone = s.Bones[d.Bone.Index];
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        Bone[]? _constrained;
        public override IReadOnlyList<Bone> Constrained => _constrained ??= new[] { Bone };

        public override void SetToSetupPose()
        {
            Inertia = Data.Inertia; Strength = Data.Strength; Damping = Data.Damping; Mass = Data.Mass;
            Wind = Data.Wind; Gravity = Data.Gravity; Mix = Data.Mix;
        }

        /// <summary>Drops all lag and motion: the bone settles on its animated pose at once.</summary>
        public void Reset()
        {
            _origin = _originPrev = _originVel = Vector2.Zero;
            _tip = _tipPrev = _tipVel = Vector2.Zero;
            _carry = 0;
            _started = false;
        }

        /// <summary>The character was moved by <paramref name="delta"/> skeleton units; the bone lags behind by the inertia.</summary>
        internal void Moved(Vector2 delta)
        {
            _origin -= delta * Inertia; _originPrev -= delta * Inertia;
            _tip -= delta * Inertia; _tipPrev -= delta * Inertia;
        }

        /// <summary>The character was turned by <paramref name="degrees"/> about the skeleton origin.</summary>
        internal void Turned(float degrees)
        {
            if (!_started) return;
            float r = -degrees * Inertia * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            // A turn moves each point along a circle round the origin; leave the given share of that behind.
            Vector2 Turn(Vector2 at) => new(at.X * cos - at.Y * sin, at.X * sin + at.Y * cos);
            Vector2 ot = _originTarget, tt = _tipTarget;
            _origin += Turn(ot) - ot; _originPrev += Turn(ot) - ot;
            _tip += Turn(tt) - tt; _tipPrev += Turn(tt) - tt;
        }

        public override void Apply(SkeletonInstance skeleton)
        {
            var mode = skeleton.PhysicsMode;
            if (mode == PhysicsMode.Skip) return;
            if (mode == PhysicsMode.Reset) Reset();

            // Where the animation puts the bone's origin and tip, in skeleton units (independent of where and how big
            // the game draws the character).
            float len = Bone.Data.Length > 1e-3f ? Bone.Data.Length : 20f;
            var originTarget = ToModel(skeleton, new Vector2(Bone.WorldX, Bone.WorldY));
            var tipTarget = ToModel(skeleton, Bone.LocalToWorld(new Vector2(len, 0)));
            if (!_started)
            {
                _originTarget = originTarget; _tipTarget = tipTarget;
                _started = true;
            }

            float delta = mode == PhysicsMode.Run ? skeleton.PendingPhysicsDelta : 0f;
            float step = Data.Step > 1e-4f ? Data.Step : 1f / 60f;
            if (delta > 0f)
            {
                // The targets move in a straight line over the frame; each step sees where they were at its time.
                float total = _carry + delta;
                int steps = (int)(total / step);
                if (steps > 0)
                {
                    float t0 = _carry;   // time already carried from the last frame, before this frame's delta
                    Vector2 o0 = _originTarget, k0 = _tipTarget;
                    for (int i = 1; i <= steps; i++)
                    {
                        float f = Math.Clamp((i * step - t0) / delta, 0f, 1f);
                        var ot = Vector2.Lerp(o0, originTarget, f);
                        var tt = Vector2.Lerp(k0, tipTarget, f);
                        _originPrev = _origin; _tipPrev = _tip;
                        Simulate(ref _origin, ref _originVel, ot - _originTarget, skeleton, step);
                        Simulate(ref _tip, ref _tipVel, tt - _tipTarget, skeleton, step);
                        _originTarget = ot; _tipTarget = tt;
                    }
                    if (steps > 64) { _originPrev = _origin; _tipPrev = _tip; }   // a long stall: no smoothing across it
                }
                _carry = total - steps * step;
            }
            float alpha = Math.Clamp(_carry / step, 0f, 1f);
            var originLag = Vector2.Lerp(_originPrev, _origin, alpha);
            var tipLag = Vector2.Lerp(_tipPrev, _tip, alpha);
            // The lag is kept relative to the targets, so this frame's own target motion shows at the next step.
            if (Mix <= 0f) return;

            var a = Data.Affects;
            if ((a & (PhysicsAffects.X | PhysicsAffects.Y)) != 0)
            {
                var lag = new Vector2((a & PhysicsAffects.X) != 0 ? originLag.X : 0, (a & PhysicsAffects.Y) != 0 ? originLag.Y : 0);
                var want = ToWorld(skeleton, originTarget + lag * Mix);
                var local = Bone.Parent != null ? Bone.Parent.WorldToLocal(want)
                    : new Vector2((want.X - skeleton.X) / NonZero(skeleton.ScaleX), (want.Y - skeleton.Y) / NonZero(skeleton.ScaleY));
                Bone.Applied.X = local.X; Bone.Applied.Y = local.Y;
                Bone.UpdateWorldTransform();
            }
            if ((a & (PhysicsAffects.Rotate | PhysicsAffects.ScaleX | PhysicsAffects.ShearX)) != 0)
            {
                var o = new Vector2(Bone.WorldX, Bone.WorldY);
                var tipNow = Bone.LocalToWorld(new Vector2(len, 0));
                var tipSim = ToWorld(skeleton, tipTarget + tipLag);
                float now = MathF.Atan2(tipNow.Y - o.Y, tipNow.X - o.X) * M.RadDeg;
                float sim = MathF.Atan2(tipSim.Y - o.Y, tipSim.X - o.X) * M.RadDeg;
                float turn = M.WrapDeg(sim - now) * Mix;
                bool mirrored = Bone.Parent != null ? Bone.Parent.A * Bone.Parent.D - Bone.Parent.B * Bone.Parent.C < 0 : skeleton.ScaleX * skeleton.ScaleY < 0;
                if (mirrored) turn = -turn;
                if ((a & PhysicsAffects.Rotate) != 0) Bone.Applied.Rotation += turn;
                else if ((a & PhysicsAffects.ShearX) != 0) Bone.Applied.ShearX += turn;
                if ((a & PhysicsAffects.ScaleX) != 0)
                {
                    float dn = Vector2.Distance(tipNow, o);
                    if (dn > 1e-4f) Bone.Applied.ScaleX *= 1f + (Vector2.Distance(tipSim, o) / dn - 1f) * Mix;
                }
                Bone.UpdateWorldTransform();
            }
        }

        /// <summary>
        /// One step of a damped spring for a point lagging <paramref name="lag"/> behind its target, after the target
        /// moved by <paramref name="targetMove"/>. Implicit Euler: stable for any stiffness and step.
        /// </summary>
        void Simulate(ref Vector2 lag, ref Vector2 vel, Vector2 targetMove, SkeletonInstance s, float dt)
        {
            lag -= targetMove * Inertia;
            float m = MathF.Max(Mass, 1e-4f), k = MathF.Max(Strength, 0f);
            float c = 2f * MathF.Max(Damping, 0f) * MathF.Sqrt(k * m);
            float reference = s.Data.ReferenceScale;
            var force = (new Vector2(s.WindX, s.WindY) * Wind) * reference;
            var gravity = new Vector2(s.GravityX, s.GravityY) * (Gravity * reference);
            // Directions are given in the world; the simulation runs in skeleton units, which a mirrored skeleton flips.
            if (s.ScaleX < 0) { force.X = -force.X; gravity.X = -gravity.X; }
            if (s.ScaleY < 0) { force.Y = -force.Y; gravity.Y = -gravity.Y; }
            var accelFree = force / m + gravity;
            // v1 (1 + dt c/m + dt² k/m) = v0 + dt (-k x0 / m + a)
            vel = (vel + dt * (-k / m * lag + accelFree)) / (1f + dt * c / m + dt * dt * k / m);
            lag += vel * dt;
            float lim = Data.Limit;
            if (lim > 0f && lag.LengthSquared() > lim * lim)
            {
                lag = Vector2.Normalize(lag) * lim;
                vel = Vector2.Zero;
            }
        }

        static Vector2 ToModel(SkeletonInstance s, Vector2 world) =>
            new((world.X - s.X) / NonZero(s.ScaleX), (world.Y - s.Y) / NonZero(s.ScaleY));

        static Vector2 ToWorld(SkeletonInstance s, Vector2 model) => new(model.X * s.ScaleX + s.X, model.Y * s.ScaleY + s.Y);

        static float NonZero(float v) => MathF.Abs(v) < 1e-6f ? 1e-6f : v;
    }
}
