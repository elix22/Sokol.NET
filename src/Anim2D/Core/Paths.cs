using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>
    /// A Bezier path that bones can follow. Vertices hold, per knot, the incoming handle, the knot and the outgoing handle
    /// (three points per knot), plain or weighted like a mesh. Segment i runs from knot i to knot i+1 through out-handle i and
    /// in-handle i+1; a closed path also joins the last knot to the first.
    /// </summary>
    public sealed class PathAttachment : PolygonAttachment
    {
        public bool Closed;
        public PathAttachment(string name) : base(name) { EditorColor = new Rgba(1f, 0.6f, 0.2f); }
        public int KnotCount => VertexCount / 3;
    }

    /// <summary>World-space path measured by arc length, built from a path attachment each frame.</summary>
    public sealed class PathSampler
    {
        const int Steps = 24;
        float[] _world = Array.Empty<float>();
        readonly List<Vector2> _pts = new();
        readonly List<float> _len = new();
        public float Length { get; private set; }
        public bool Closed { get; private set; }

        public void Build(PathAttachment path, SkeletonSlot slot)
        {
            int n = path.VertexCount * 2;
            if (_world.Length < n) _world = new float[n];
            path.ComputeWorldVertices(slot, _world);
            _pts.Clear(); _len.Clear();
            Closed = path.Closed;
            int knots = path.KnotCount;
            if (knots < 2) { Length = 0; return; }
            Vector2 P(int v) => new(_world[v * 2], _world[v * 2 + 1]);
            int segs = Closed ? knots : knots - 1;
            float total = 0;
            _pts.Add(P(1)); _len.Add(0);
            for (int s = 0; s < segs; s++)
            {
                int k0 = s, k1 = (s + 1) % knots;
                Vector2 p0 = P(k0 * 3 + 1), c0 = P(k0 * 3 + 2), c1 = P(k1 * 3), p1 = P(k1 * 3 + 1);
                var prev = p0;
                for (int i = 1; i <= Steps; i++)
                {
                    float t = i / (float)Steps, u = 1 - t;
                    var p = u * u * u * p0 + 3 * u * u * t * c0 + 3 * u * t * t * c1 + t * t * t * p1;
                    total += Vector2.Distance(prev, p);
                    _pts.Add(p); _len.Add(total);
                    prev = p;
                }
            }
            Length = total;
        }

        /// <summary>Point and direction (degrees) at arc distance <paramref name="d"/>; an open path extends in a straight line past its ends.</summary>
        public (Vector2 point, float angle) At(float d)
        {
            if (_pts.Count < 2) return (_pts.Count == 1 ? _pts[0] : Vector2.Zero, 0);
            if (Closed && Length > 0) { d %= Length; if (d < 0) d += Length; }
            if (!Closed && d <= 0)
            {
                var dir = Vector2.Normalize(_pts[1] - _pts[0]);
                return (_pts[0] + dir * d, MathF.Atan2(dir.Y, dir.X) * M.RadDeg);
            }
            if (!Closed && d >= Length)
            {
                var dir = Vector2.Normalize(_pts[^1] - _pts[^2]);
                return (_pts[^1] + dir * (d - Length), MathF.Atan2(dir.Y, dir.X) * M.RadDeg);
            }
            int lo = 0, hi = _len.Count - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (_len[mid] <= d) lo = mid; else hi = mid; }
            float seg = _len[hi] - _len[lo];
            float t = seg > 1e-6f ? (d - _len[lo]) / seg : 0;
            var a = _pts[lo]; var b = _pts[hi];
            return (Vector2.Lerp(a, b, t), MathF.Atan2(b.Y - a.Y, b.X - a.X) * M.RadDeg);
        }
    }

    public enum PathPositionMode : byte { Fixed, Percent }
    public enum PathSpacingMode : byte { Length, Fixed, Percent }
    public enum PathRotateMode : byte { Tangent, Chain, ChainScale }

    public sealed class PathConstraintData : ConstraintData
    {
        public readonly List<BoneData> Bones = new();
        /// <summary>The slot whose current attachment is the path.</summary>
        public SlotData Target = null!;
        public PathPositionMode PositionMode = PathPositionMode.Percent;
        public PathSpacingMode SpacingMode = PathSpacingMode.Length;
        public PathRotateMode RotateMode = PathRotateMode.Tangent;
        public float OffsetRotation, Position, Spacing;
        public float MixRotate = 1, MixX = 1, MixY = 1;

        public PathConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new PathConstraint(this, s);
    }

    public sealed class PathConstraint : Constraint
    {
        public readonly PathConstraintData Data;
        public readonly Bone[] Bones;
        public readonly SkeletonSlot Target;
        public float Position, Spacing, MixRotate, MixX, MixY;
        readonly PathSampler _sampler = new();

        internal PathConstraint(PathConstraintData d, SkeletonInstance s)
        {
            Data = d;
            Bones = new Bone[d.Bones.Count];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = s.Bones[d.Bones[i].Index];
            Target = s.Slots[d.Target.Index];
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        public override IReadOnlyList<Bone> Constrained => Bones;

        public override void SetToSetupPose()
        {
            Position = Data.Position; Spacing = Data.Spacing; MixRotate = Data.MixRotate; MixX = Data.MixX; MixY = Data.MixY;
        }

        public override void Apply(SkeletonInstance skeleton)
        {
            if (Target.Attachment is not PathAttachment path || Bones.Length == 0) return;
            if (MixRotate == 0 && MixX == 0 && MixY == 0) return;
            _sampler.Build(path, Target);
            float total = _sampler.Length;
            if (total <= 0) return;
            float d = Data.PositionMode == PathPositionMode.Percent ? Position * total : Position;
            for (int i = 0; i < Bones.Length; i++)
            {
                var b = Bones[i];
                var (pt, ang) = _sampler.At(d);
                // Place the bone on the path.
                var world = new Vector2(b.WorldX, b.WorldY);
                var want = new Vector2(M.Lerp(world.X, pt.X, MixX), M.Lerp(world.Y, pt.Y, MixY));
                var local = b.Parent != null ? b.Parent.WorldToLocal(want)
                    : new Vector2((want.X - skeleton.X) / NZ(skeleton.ScaleX), (want.Y - skeleton.Y) / NZ(skeleton.ScaleY));
                b.Applied.X = local.X; b.Applied.Y = local.Y;
                b.UpdateWorldTransform();

                float step = Data.SpacingMode switch
                {
                    PathSpacingMode.Length => b.Data.Length * b.WorldScaleX + Spacing,
                    PathSpacingMode.Fixed => Spacing,
                    _ => Spacing * total,
                };
                float angle = ang;
                if (Data.RotateMode != PathRotateMode.Tangent)
                {
                    // Point at where the next bone will sit.
                    var (next, _) = _sampler.At(d + step);
                    angle = MathF.Atan2(next.Y - pt.Y, next.X - pt.X) * M.RadDeg;
                    if (Data.RotateMode == PathRotateMode.ChainScale && b.Data.Length > 0)
                    {
                        float len = b.Data.Length * b.WorldScaleX;
                        float dist = Vector2.Distance(next, pt);
                        if (len > 1e-5f) b.Applied.ScaleX *= 1 + (dist / len - 1) * MixRotate;
                    }
                }
                angle += Data.OffsetRotation;
                float diff = M.WrapDeg(angle - b.WorldRotationX);
                bool mirrored = b.Parent != null ? b.Parent.A * b.Parent.D - b.Parent.B * b.Parent.C < 0 : skeleton.ScaleX * skeleton.ScaleY < 0;
                b.Applied.Rotation += diff * MixRotate * (mirrored ? -1 : 1);
                b.UpdateWorldTransform();
                d += step;
            }
        }

        static float NZ(float v) => MathF.Abs(v) < 1e-6f ? 1e-6f : v;
    }
}
