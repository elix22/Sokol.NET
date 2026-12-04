using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>A bone value that can drive a slider's time.</summary>
    public enum SliderSource : byte { Rotate, X, Y, ScaleX, ScaleY }

    /// <summary>
    /// The animation slider: applies one animation at a chosen time, after the other animations, in constraint order. The
    /// time is a keyable value, or is read from a bone (time = value × scale + offset), so a dial, a lever or another
    /// animation can scrub it.
    /// </summary>
    public sealed class SliderConstraintData : ConstraintData
    {
        public AnimationData Animation = null!;
        public float Time, Mix = 1f;
        public bool Loop, Additive;
        /// <summary>When set, the time comes from this bone's value instead of <see cref="Time"/>.</summary>
        public BoneData? Bone;
        public SliderSource Property;
        public float Scale = 1f, Offset;
        /// <summary>Set by the file readers while the animations are still unread.</summary>
        internal string? PendingName;
        internal int PendingIndex = -1;

        public SliderConstraintData(string name) : base(name) { }
        internal override Constraint CreateInstance(SkeletonInstance s) => new SliderConstraint(this, s);
    }

    public sealed class SliderConstraint : Constraint
    {
        public readonly SliderConstraintData Data;
        public float Time, Mix;
        readonly Bone[] _bones;      // bones the animation keys, parents first
        readonly Bone? _source;

        internal SliderConstraint(SliderConstraintData d, SkeletonInstance s)
        {
            Data = d;
            var set = new SortedSet<int>();
            foreach (var t in d.Animation.Timelines)
                switch (t)
                {
                    case BoneTimeline bt: set.Add(bt.BoneIndex); break;
                    case InheritTimeline it: set.Add(it.BoneIndex); break;
                }
            _bones = new Bone[set.Count];
            int i = 0;
            foreach (var b in set) _bones[i++] = s.Bones[b];
            _source = d.Bone != null ? s.Bones[d.Bone.Index] : null;
            SetToSetupPose();
        }

        public override ConstraintData DataBase => Data;
        public override IReadOnlyList<Bone> Constrained => _bones;

        public override void SetToSetupPose() { Time = Data.Time; Mix = Data.Mix; }

        /// <summary>The animation time this frame: the keyed time, or the source bone's value mapped to time.</summary>
        public float CurrentTime
        {
            get
            {
                float t = Time;
                if (_source != null)
                {
                    var a = _source.Applied;
                    float v = Data.Property switch
                    {
                        SliderSource.Rotate => a.Rotation, SliderSource.X => a.X, SliderSource.Y => a.Y,
                        SliderSource.ScaleX => a.ScaleX, _ => a.ScaleY,
                    };
                    t = v * Data.Scale + Data.Offset;
                }
                float d = Data.Animation.Duration;
                if (d <= 0f) return 0f;
                if (Data.Loop) { t %= d; if (t < 0) t += d; }
                else t = Math.Clamp(t, 0f, d);
                return t;
            }
        }

        public override void Apply(SkeletonInstance skeleton)
        {
            if (Mix <= 0f) return;
            float time = CurrentTime;
            var mode = Data.Additive ? MixMode.Add : MixMode.Replace;
            // Timelines write the animated pose; here they must change the final pose, so each bone's final values are
            // lent to the animated pose for the call and the animated pose is put back after.
            Span<BonePose> saved = _bones.Length <= 64 ? stackalloc BonePose[_bones.Length] : new BonePose[_bones.Length];
            for (int i = 0; i < _bones.Length; i++) { saved[i] = _bones[i].Pose; _bones[i].Pose = _bones[i].Applied; }
            var s93 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Animation.Timelines);
            for (int i93 = 0; i93 < s93.Length; i93++)
            {
                var t = s93[i93];
                if (t is EventTimeline or PhysicsResetTimeline) continue;
                if (t is ConstraintTimeline ct && skeleton.ConstraintAt(ct.ConstraintIndex) == this) continue;
                t.Apply(skeleton, time, Mix, mode);
            }
            for (int i = 0; i < _bones.Length; i++)
            {
                var b = _bones[i];
                b.Applied = b.Pose;
                b.Pose = saved[i];
                b.UpdateWorldTransform();
            }
        }
    }
}
