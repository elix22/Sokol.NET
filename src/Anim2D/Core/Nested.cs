using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// Another skeleton shown inside a slot, with its own animations: a character carrying a pet, a prop with its own rig.
    /// The game hands the other skeleton's data to <see cref="SkeletonData.Nested"/> under <see cref="Skeleton"/>; each
    /// character then makes its own instance of it (<see cref="SkeletonSlot.Nested"/>), placed by the slot's bone.
    /// </summary>
    public sealed class NestedSkeletonAttachment : Attachment
    {
        /// <summary>The name the other skeleton's data is found under in <see cref="SkeletonData.Nested"/>.</summary>
        public string Skeleton;
        /// <summary>The animation the nested skeleton plays when it appears (none: its setup pose).</summary>
        public string? Animation;
        /// <summary>The nested skeleton's skin (none: only its default skin's images show).</summary>
        public string? Skin;
        public bool Loop = true;
        public float X, Y, Rotation, ScaleX = 1, ScaleY = 1;
        /// <summary>The nested skeleton's state machine that runs it (none: <see cref="Animation"/> plays).</summary>
        public string? Machine;
        /// <summary>The nested skeleton's data model whose values the parent can set and read (none: its first model).</summary>
        public string? Model;
        /// <summary>When the slot repeats the part once per list item: how far apart the copies are, in the bone's space.</summary>
        public float StepX, StepY;

        public NestedSkeletonAttachment(string name) : base(name) { Skeleton = name; }

        /// <summary>Places the nested instance at the bone, by this attachment's offset, turn and scale (copy <paramref name="item"/> of a list one step further on).</summary>
        internal void Place(Bone bone, SkeletonInstance nested, int item = 0, float dx = 0, float dy = 0)
        {
            float r = Rotation * M.DegRad, cos = MathF.Cos(r), sin = MathF.Sin(r);
            float la = cos * ScaleX, lb = -sin * ScaleY, lc = sin * ScaleX, ld = cos * ScaleY;
            float x = X + StepX * item + dx, y = Y + StepY * item + dy;
            nested.X = bone.A * x + bone.B * y + bone.WorldX;
            nested.Y = bone.C * x + bone.D * y + bone.WorldY;
            nested.ScaleX = 1; nested.ScaleY = 1;
            nested.RootA = bone.A * la + bone.B * lc; nested.RootB = bone.A * lb + bone.B * ld;
            nested.RootC = bone.C * la + bone.D * lc; nested.RootD = bone.C * lb + bone.D * ld;
        }
    }
}

namespace Anim2D
{
    /// <summary>
    /// One nested skeleton shown in a slot: its instance, the state machine that runs it (if its attachment names one) and
    /// its data values (if its skeleton has a data model), which the parent sets and reads through bindings.
    /// </summary>
    public sealed class NestedPart
    {
        public readonly SkeletonInstance Skeleton;
        public readonly StateMachineInstance? Machine;
        public readonly DataInstance? Values;
        // A repeated part: which list item model its values were matched to, and the match (part value -> item value).
        internal DataModelData? MappedFrom;
        internal int[]? Map;
        internal int IndexValue = -1;

        internal NestedPart(SkeletonData data, NestedSkeletonAttachment na)
        {
            Skeleton = new SkeletonInstance(data);
            if (na.Skin != null && data.FindSkin(na.Skin) is { } skin) { Skeleton.SetSkin(skin); Skeleton.SetSlotsToSetupPose(); }
            StateMachineData? md = null;
            if (na.Machine != null) foreach (var m in data.StateMachines) if (m.Name == na.Machine) md = m;
            if (md != null) Machine = new StateMachineInstance(Skeleton, md);
            else if (na.Animation != null && data.FindAnimation(na.Animation) is { } anim) Skeleton.Tracks.Play(0, anim, na.Loop);
            DataModelData? model = null;
            foreach (var m in data.DataModels) if (na.Model == null ? model == null : m.Name == na.Model) model = m;
            if (model != null) Values = new DataInstance(Skeleton, model, Machine == null ? null : new[] { Machine });
            if (Machine != null) Machine.Bound = Values;
        }

        internal void Animate(float delta)
        {
            if (Machine != null) { Machine.Step(delta, false); return; }
            Skeleton.Animate(delta);
            Values?.Apply(delta);
        }
    }

    public enum NestedAction : byte
    {
        /// <summary>Play <see cref="NestedKey.Animation"/> on track 0 (from its start, or from <see cref="NestedKey.Time"/>).</summary>
        Play,
        /// <summary>Stop: the nested skeleton holds the pose it has.</summary>
        Stop,
        /// <summary>Jump the playing animation to <see cref="NestedKey.Time"/>.</summary>
        Seek,
    }

    public struct NestedKey
    {
        public NestedAction Action;
        public string? Animation;
        public bool Loop;
        public float Time;
    }

    /// <summary>Keys that play, stop or jump the animations of the skeleton nested in a slot.</summary>
    public sealed class NestedTimeline : Timeline
    {
        public readonly int SlotIndex;
        public readonly NestedKey[] Keys;

        public NestedTimeline(int keyCount, int slotIndex) : base(keyCount) { SlotIndex = slotIndex; Keys = new NestedKey[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Nested, SlotIndex); } }

        public void SetKey(int key, float time, NestedKey k) { Times[key] = time; Keys[key] = k; }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            // Like events: keys crossed since this character last applied the timeline (on the previous frame) act once.
            var memory = skeleton.NestedMemory;
            bool fresh = !memory.TryGetValue(this, out var last) || last.frame < skeleton.Frame - 1;
            memory[this] = (time, skeleton.Frame);
            if (!fresh && last.frame == skeleton.Frame) return;
            float from = fresh ? -1f : last.time;
            var slot = skeleton.Slots[SlotIndex];
            for (int i = 0; i < Times.Length; i++)
            {
                float t = Times[i];
                bool crossed = time >= from ? t > from && t <= time : t > from || t <= time;
                if (!crossed) continue;
                var n = skeleton.NestedOf(slot);
                if (n == null) continue;
                var k = Keys[i];
                switch (k.Action)
                {
                    case NestedAction.Play when k.Animation != null && n.Data.FindAnimation(k.Animation) is { } a:
                        var e = n.Tracks.Play(0, a, k.Loop);
                        e.TrackTime = k.Time;
                        n.TimeScale = 1;
                        break;
                    case NestedAction.Stop:
                        n.TimeScale = 0;
                        break;
                    case NestedAction.Seek when n.Tracks.GetCurrent(0) is { } cur:
                        cur.TrackTime = k.Time;
                        n.TimeScale = n.TimeScale == 0 ? 0 : 1;
                        break;
                }
            }
        }
    }
}
