using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    public enum DistanceMode : byte
    {
        /// <summary>The bone stays within the distance of the target (a leash).</summary>
        Closer,
        /// <summary>The bone stays at least the distance away (a bubble).</summary>
        Further,
        /// <summary>The bone stays exactly the distance away (a rod).</summary>
        Exact,
    }

    /// <summary>Keeps a bone's origin closer than, further than, or exactly at a distance from a target bone, by moving it.</summary>
    public sealed class DistanceConstraintData : ConstraintData
    {
        public BoneData Bone = null!;
        public BoneData Target = null!;
        public DistanceMode Mode;
        public float Distance = 100f, Mix = 1f;

        public DistanceConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new DistanceConstraint(this, s);
    }

    public sealed class DistanceConstraint : Constraint
    {
        public readonly DistanceConstraintData Data;
        public readonly Bone Bone, Target;
        public float Distance, Mix;

        internal DistanceConstraint(DistanceConstraintData d, SkeletonInstance s)
        {
            Data = d; Bone = s.Bones[d.Bone.Index]; Target = s.Bones[d.Target.Index];
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        Bone[]? _constrained;
        public override IReadOnlyList<Bone> Constrained => _constrained ??= new[] { Bone };
        public override void SetToSetupPose() { Distance = Data.Distance; Mix = Data.Mix; }

        public override void Apply(SkeletonInstance skeleton)
        {
            if (Mix <= 0f) return;
            var t = new Vector2(Target.WorldX, Target.WorldY);
            var p = new Vector2(Bone.WorldX, Bone.WorldY);
            var d = p - t;
            float len = d.Length();
            // Distances are in skeleton units: the world's are scaled by the skeleton.
            float scale = MathF.Sqrt(MathF.Abs(skeleton.ScaleX * skeleton.ScaleY));
            float want = Distance * (scale > 1e-6f ? scale : 1f);
            bool move = Data.Mode switch
            {
                DistanceMode.Closer => len > want,
                DistanceMode.Further => len < want,
                _ => MathF.Abs(len - want) > 1e-5f,
            };
            if (!move) return;
            var dir = len > 1e-6f ? d / len : new Vector2(1, 0);
            var target = Vector2.Lerp(p, t + dir * want, Mix);
            var local = Bone.Parent != null ? Bone.Parent.WorldToLocal(target)
                : new Vector2((target.X - skeleton.X) / NonZero(skeleton.ScaleX), (target.Y - skeleton.Y) / NonZero(skeleton.ScaleY));
            Bone.Applied.X = local.X; Bone.Applied.Y = local.Y;
            Bone.UpdateWorldTransform();
        }

        static float NonZero(float v) => MathF.Abs(v) < 1e-6f ? 1e-6f : v;
    }

    /// <summary>What a character costs: counted from what it shows now.</summary>
    public struct SkeletonCost
    {
        public int Bones, ActiveBones, Slots, VisibleSlots, Constraints, Timelines;
        public int Vertices, Triangles, ClippedTriangles, DrawCalls;

        public override string ToString() =>
            $"{Bones} bones, {Slots} slots ({VisibleSlots} shown), {Constraints} constraints, {Timelines} timelines playing, " +
            $"{Triangles} triangles ({ClippedTriangles} from clipping), {Vertices} vertices, {DrawCalls} draw calls";
    }

    /// <summary>Changes to make while a skeleton file is read: a size, where images come from, what each attachment becomes.</summary>
    public sealed class ReadOptions
    {
        /// <summary>Every length in the file is multiplied by this (a character drawn at another size than it was made).</summary>
        public float Scale = 1f;
        /// <summary>Finds an image by its path instead of the texture pages (a game's own atlas). Null result: keep the pages' answer.</summary>
        public Func<string, TextureRegion?>? FindRegion;
        /// <summary>Called for every attachment read: return it, a replacement, or null to leave it out.</summary>
        public Func<string, Attachment, Attachment?>? OnAttachment;   // (slot name, attachment)
    }
}

namespace Anim2D
{
    public static class ReadOptionsExtensions
    {
        /// <summary>Applies the hooks, then the scale, to freshly read data (both file readers call this).</summary>
        internal static void Apply(this ReadOptions o, SkeletonData d)
        {
            if (o.FindRegion != null || o.OnAttachment != null)
                foreach (var skin in d.Skins)
                    foreach (var (slot, name, att) in new List<(int, string, Attachment)>(skin.Entries()))
                    {
                        if (o.FindRegion != null) Rehome(att, o.FindRegion);
                        if (o.OnAttachment == null) continue;
                        var got = o.OnAttachment(d.Slots[slot].Name, att);
                        if (got == null) skin.Remove(slot, name);
                        else if (!ReferenceEquals(got, att)) skin.Set(slot, name, got);
                    }
            if (o.Scale != 1f) Scale(d, o.Scale);
        }

        static void Rehome(Attachment att, Func<string, TextureRegion?> find)
        {
            switch (att)
            {
                case RegionAttachment r:
                    if (find(r.Path) is { } region) r.Region = region;
                    if (r.Sequence != null) for (int i = 0; i < r.Sequence.Regions.Length; i++) r.Sequence.Regions[i] = find(r.Sequence.FramePath(r.Path, i)) ?? r.Sequence.Regions[i];
                    r.UpdateGeometry();
                    break;
                case MeshAttachment m:
                    if (find(m.Path) is { } mr) { m.Region = mr; m.Uvs = new float[m.RegionUvs.Length]; MeshAttachment.MapUvs(m.RegionUvs, mr, m.Uvs); }
                    if (m.Sequence != null) for (int i = 0; i < m.Sequence.Regions.Length; i++) m.Sequence.Regions[i] = find(m.Sequence.FramePath(m.Path, i)) ?? m.Sequence.Regions[i];
                    break;
            }
        }

        /// <summary>Multiplies every length: positions, bone lengths, image sizes, vertices, position keys, deform keys, distances.</summary>
        public static void Scale(SkeletonData d, float s)
        {
            foreach (var b in d.Bones) { b.X *= s; b.Y *= s; b.Length *= s; }
            var done = new HashSet<Attachment>();
            foreach (var skin in d.Skins)
                foreach (var (_, _, att) in skin.Entries())
                {
                    if (!done.Add(att)) continue;
                    switch (att)
                    {
                        case RegionAttachment r: r.X *= s; r.Y *= s; r.Width *= s; r.Height *= s; r.UpdateGeometry(); break;
                        case MeshAttachment m when m.ParentMesh == null:
                            m.Width *= s; m.Height *= s;
                            if (m.Bones == null) for (int i = 0; i < m.Vertices.Length; i++) m.Vertices[i] *= s;
                            else for (int i = 0; i + 2 < m.Vertices.Length; i += 3) { m.Vertices[i] *= s; m.Vertices[i + 1] *= s; }
                            break;
                        case PolygonAttachment p:
                            if (p.Bones == null) for (int i = 0; i < p.Vertices.Length; i++) p.Vertices[i] *= s;
                            else for (int i = 0; i + 2 < p.Vertices.Length; i += 3) { p.Vertices[i] *= s; p.Vertices[i + 1] *= s; }
                            break;
                        case PointAttachment pt: pt.X *= s; pt.Y *= s; break;
                        case ShapeAttachment sh: sh.Scale(s); break;
                        case TextAttachment tx: tx.Scale(s); break;
                        case NestedSkeletonAttachment ns: ns.X *= s; ns.Y *= s; ns.ScaleX *= s; ns.ScaleY *= s; break;
                    }
                }
            foreach (var c in d.Constraints)
                switch (c)
                {
                    case IkConstraintData ik: ik.Softness *= s; break;
                    case PathConstraintData pc:
                        if (pc.PositionMode == PathPositionMode.Fixed) pc.Position *= s;
                        if (pc.SpacingMode is PathSpacingMode.Length or PathSpacingMode.Fixed) pc.Spacing *= s;
                        break;
                    case DistanceConstraintData dc: dc.Distance *= s; break;
                    case PhysicsConstraintData ph: ph.Limit *= s; break;
                    case TransformConstraintData tc:
                        for (int i = 0; i < tc.Maps.Count; i++)
                        {
                            var m = tc.Maps[i];
                            if (m.To is TransformProperty.X or TransformProperty.Y) { m.Offset *= s; if (m.Clamp) { m.Min *= s; m.Max *= s; } }
                            tc.Maps[i] = m;
                        }
                        break;
                }
            d.ReferenceScale *= s;
            foreach (var a in d.Animations)
                foreach (var t in a.Timelines)
                    switch (t)
                    {
                        case BoneTimeline bt when bt.Property is BoneProperty.Translate or BoneProperty.TranslateX or BoneProperty.TranslateY:
                            bt.ScaleValues(s); break;
                        case DeformTimeline df:
                            foreach (var o in df.Offsets) if (o != null) for (int i = 0; i < o.Length; i++) o[i] *= s;
                            break;
                        case ConstraintTimeline ct when ct.Value is ConstraintValue.Distance or ConstraintValue.Softness:
                            ct.ScaleValues(s); break;
                        // lengths only: rotation, opacity, colours and trim fractions keep their numbers
                        case ShapeTimeline st when st.Property is ShapeProperty.Position or ShapeProperty.Size or ShapeProperty.CornerRadius
                                                   or ShapeProperty.FillFeather or ShapeProperty.FillBlur or ShapeProperty.StrokeWidth
                                                   or ShapeProperty.StrokeDashOffset:
                            st.ScaleValues(s); break;
                        case ShapePathTimeline sp:
                            foreach (var o in sp.Offsets) if (o != null) for (int i = 0; i < o.Length; i++) o[i] *= s;
                            break;
                    }
        }
    }
}
