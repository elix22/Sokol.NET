using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>Easing of a crossfade's progress.</summary>
    public enum MixEase : byte { Linear, Smooth, EaseIn, EaseOut }

    /// <summary>Crossfade durations: a default, and one per ordered pair of animations.</summary>
    public sealed class MixTable
    {
        public float DefaultMix;
        readonly Dictionary<(AnimationData from, AnimationData to), float> _pairs = new();

        public void Set(AnimationData from, AnimationData to, float seconds) => _pairs[(from, to)] = seconds;
        public void Set(SkeletonData data, string from, string to, float seconds) =>
            Set(data.FindAnimation(from) ?? throw new ArgumentException("no animation " + from),
                data.FindAnimation(to) ?? throw new ArgumentException("no animation " + to), seconds);

        public float Get(AnimationData from, AnimationData to) => _pairs.TryGetValue((from, to), out var s) ? s : DefaultMix;
    }

    /// <summary>
    /// One animation playing (or queued) on one track. Entries are reused (no garbage when animations change): once an
    /// entry's <see cref="Disposed"/> has been raised it goes back to its player's pool and a later Play may hand it out
    /// again, so do not keep one past that.
    /// </summary>
    public sealed class TrackEntry
    {
        public AnimationData Animation { get; private set; }
        public int Track { get; private set; }
        public bool Loop;
        public bool Reverse;
        public bool Additive;
        public float TimeScale = 1f;
        /// <summary>Strength from 0 to 1.</summary>
        public float Alpha = 1f;
        /// <summary>Seconds to wait before starting (counted from when the entry becomes current).</summary>
        public float Delay;
        /// <summary>Seconds this entry has played.</summary>
        public float TrackTime;
        /// <summary>Track time at which the entry ends by itself; infinite by default.</summary>
        public float TrackEnd = float.PositiveInfinity;
        public float AnimationStart, AnimationEnd;
        /// <summary>Crossfade length in seconds; negative means "take it from the mix table".</summary>
        public float MixDuration = -1f;
        public float MixTime;
        public MixEase MixEase;
        /// <summary>While this entry fades out, its events still fire until the fade passes this fraction.</summary>
        public float EventThreshold;
        /// <summary>While this entry fades out, its attachment keys still apply until the fade passes this fraction.</summary>
        public float AttachmentThreshold;
        /// <summary>While this entry fades out, its draw order keys still apply until the fade passes this fraction.</summary>
        public float DrawOrderThreshold;
        /// <summary>Bones this entry may move (by bone index), or null for all. Slots follow their bone.</summary>
        public bool[]? BoneMask;
        /// <summary>A group name: <see cref="TrackPlayer.FadeOutGroup"/> fades every entry of a group at once.</summary>
        public string? Group;
        /// <summary>When above 0, the animation is shown at whole frames of this rate (a stepped, hand-drawn look).</summary>
        public float FrameRate;

        /// <summary>Limits the entry to the named bones (and, with <paramref name="withChildren"/>, everything under them).</summary>
        public TrackEntry SetBoneMask(SkeletonData data, IReadOnlyList<string> bones, bool withChildren = true)
        {
            var mask = new bool[data.Bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                var b = data.FindBone(bones[i]) ?? throw new ArgumentException("no bone named " + bones[i]);
                mask[b.Index] = true;
            }
            if (withChildren)
                for (int i = 0; i < data.Bones.Count; i++)   // parents come first, so one pass reaches every descendant
                    if (data.Bones[i].Parent is { } parent && mask[parent.Index]) mask[i] = true;
            BoneMask = mask;
            return this;
        }

        bool AllowsBone(int bone) => BoneMask == null || (bone < BoneMask.Length && BoneMask[bone]);

        /// <summary>Whether the bone mask lets this entry write a property (bone kinds by bone, slot kinds by the slot's bone).</summary>
        internal bool Allows(SkeletonInstance s, long id)
        {
            if (BoneMask == null) return true;
            var kind = (PropertyKind)(id >> 32);
            int idx = (int)(id & 0xffffffff);
            switch (kind)
            {
                case PropertyKind.Rotate: case PropertyKind.X: case PropertyKind.Y: case PropertyKind.ScaleX: case PropertyKind.ScaleY:
                case PropertyKind.ShearX: case PropertyKind.ShearY: case PropertyKind.Inherit:
                    return AllowsBone(idx);
                case PropertyKind.Attachment: case PropertyKind.Rgb: case PropertyKind.Alpha: case PropertyKind.Dark:
                case PropertyKind.Deform: case PropertyKind.Sequence: case PropertyKind.ShapePath:
                    return idx < s.Slots.Length && AllowsBone(s.Slots[idx].Bone.Data.Index);
                case PropertyKind.Shape: case PropertyKind.Text:
                    idx &= 0xfffff;
                    return idx < s.Slots.Length && AllowsBone(s.Slots[idx].Bone.Data.Index);
                default:
                    return true;
            }
        }

        public TrackEntry? MixingFrom { get; internal set; }
        public TrackEntry? MixingTo { get; internal set; }
        public TrackEntry? Next { get; internal set; }

        public event Action<TrackEntry>? Started, Interrupted, Ended, Completed, Disposed;
        public event Action<TrackEntry, AnimEvent>? EventFired;

        internal float LastTrackTime = -1f;   // track time at the last apply; -1 before the first
        internal bool StartedFired;
        internal float[] RotationMemory;

        internal bool Pooled;

        internal TrackEntry(AnimationData animation, int track)
        {
            Animation = animation; Track = track;
            AnimationEnd = animation.Duration;
            RotationMemory = new float[animation.Timelines.Count];
        }

        /// <summary>Makes a pooled entry as new for <paramref name="animation"/>: every setting back to its default.</summary>
        internal void Reset(AnimationData animation, int track)
        {
            Animation = animation; Track = track;
            Loop = Reverse = Additive = false;
            TimeScale = 1f; Alpha = 1f; Delay = 0f; TrackTime = 0f; TrackEnd = float.PositiveInfinity;
            AnimationStart = 0f; AnimationEnd = animation.Duration;
            MixDuration = -1f; MixTime = 0f; MixEase = default;
            EventThreshold = AttachmentThreshold = DrawOrderThreshold = 0f;
            BoneMask = null; Group = null; FrameRate = 0f;
            MixingFrom = MixingTo = Next = null;
            Started = Interrupted = Ended = Completed = Disposed = null; EventFired = null;
            LastTrackTime = -1f; StartedFired = false; Pooled = false;
            if (RotationMemory.Length < animation.Timelines.Count) RotationMemory = new float[animation.Timelines.Count];
            else Array.Clear(RotationMemory);
        }

        public float AnimationLength => MathF.Max(0f, AnimationEnd - AnimationStart);

        /// <summary>The animation time for the current track time (looping and reverse applied).</summary>
        public float AnimationTime => TimeAt(TrackTime);

        public bool IsComplete => !Loop && TrackTime >= AnimationLength;

        internal float TimeAt(float trackTime)
        {
            float len = AnimationLength, local;
            if (len <= 0f) local = 0f;
            else if (Loop) { local = trackTime % len; if (local < 0) local += len; }
            else local = Math.Clamp(trackTime, 0f, len);
            if (FrameRate > 0f) local = MathF.Floor(local * FrameRate + 1e-4f) / FrameRate;
            return Reverse ? AnimationEnd - local : AnimationStart + local;
        }

        internal float MixProgress()
        {
            if (MixingFrom == null) return 1f;
            if (MixDuration <= 0f) return 1f;
            float t = Math.Clamp(MixTime / MixDuration, 0f, 1f);
            return MixEase switch
            {
                MixEase.Smooth => t * t * (3f - 2f * t),
                MixEase.EaseIn => t * t,
                MixEase.EaseOut => 1f - (1f - t) * (1f - t),
                _ => t,
            };
        }

        internal void RaiseStarted() => Started?.Invoke(this);
        internal void RaiseInterrupted() => Interrupted?.Invoke(this);
        internal void RaiseEnded() => Ended?.Invoke(this);
        internal void RaiseCompleted() => Completed?.Invoke(this);
        internal void RaiseDisposed() => Disposed?.Invoke(this);
        internal void RaiseEvent(AnimEvent e) => EventFired?.Invoke(this, e);

        public override string ToString() => Animation.Name;
    }

    /// <summary>
    /// Plays animations on numbered tracks and mixes them into a skeleton's pose. Lower tracks apply first;
    /// a higher track overrides only the properties it keys. Listener calls are queued and made after the
    /// pose is applied, in order, so a listener may safely start another animation.
    /// </summary>
    public sealed class TrackPlayer
    {
        public static readonly AnimationData Empty = CreateEmpty();
        static AnimationData CreateEmpty() { var a = new AnimationData("<empty>"); a.Seal(); return a; }

        readonly List<TrackEntry?> _tracks = new();
        public MixTable Mixes;
        public float TimeScale = 1f;

        public event Action<TrackEntry>? Started, Interrupted, Ended, Completed, Disposed;
        public event Action<TrackEntry, AnimEvent>? EventFired;

        enum Note : byte { Start, Interrupt, End, Complete, Dispose, Event }
        readonly List<(Note note, TrackEntry entry, AnimEvent? e)> _queue = new();
        bool _draining;

        readonly HashSet<long> _touchedLast = new(), _touchedNow = new();
        // the same ids as lists, walked with an index (the sets answer "is it in")
        readonly List<long> _lastList = new(), _nowList = new();
        readonly List<AnimEvent> _events = new();

        public TrackPlayer(MixTable? mixes = null) { Mixes = mixes ?? new MixTable(); }

        public IReadOnlyList<TrackEntry?> Tracks => _tracks;

        public TrackEntry? GetCurrent(int track) => track < _tracks.Count ? _tracks[track] : null;

        /// <summary>Plays an animation now, crossfading from whatever the track was playing.</summary>
        public TrackEntry Play(int track, AnimationData animation, bool loop)
        {
            ArgumentNullException.ThrowIfNull(animation);
            var e = Obtain(animation, track); e.Loop = loop;
            SetCurrent(track, e);
            return e;
        }

        public TrackEntry Play(int track, SkeletonData data, string animation, bool loop) =>
            Play(track, data.FindAnimation(animation) ?? throw new ArgumentException("no animation " + animation, nameof(animation)), loop);

        /// <summary>
        /// Queues an animation after the last one on the track. With <paramref name="delay"/> &lt;= 0 it starts when the
        /// previous entry's animation has played once, minus the crossfade, plus <paramref name="delay"/>.
        /// </summary>
        public TrackEntry Queue(int track, AnimationData animation, bool loop, float delay = 0f)
        {
            ArgumentNullException.ThrowIfNull(animation);
            Grow(track);
            var last = _tracks[track];
            if (last == null) { var first = Play(track, animation, loop); first.Delay = MathF.Max(0f, delay); return first; }
            while (last.Next != null) last = last.Next;
            var e = Obtain(animation, track); e.Loop = loop;
            e.MixDuration = Mixes.Get(last.Animation, animation);
            if (delay <= 0f)
            {
                float playOnce = last.TimeScale != 0f ? last.AnimationLength / MathF.Abs(last.TimeScale) : 0f;
                delay = MathF.Max(0f, playOnce - e.MixDuration + delay);
            }
            e.Delay = delay;
            last.Next = e;
            return e;
        }

        public TrackEntry Queue(int track, SkeletonData data, string animation, bool loop, float delay = 0f) =>
            Queue(track, data.FindAnimation(animation) ?? throw new ArgumentException("no animation " + animation, nameof(animation)), loop, delay);

        /// <summary>Fades the track to the setup pose (or, on higher tracks, to what lower tracks show).</summary>
        public TrackEntry PlayEmpty(int track, float mixDuration)
        {
            var e = Obtain(Empty, track); e.MixDuration = mixDuration;
            SetCurrent(track, e);
            return e;
        }

        public TrackEntry QueueEmpty(int track, float mixDuration, float delay = 0f)
        {
            var e = Queue(track, Empty, false, delay);
            e.MixDuration = mixDuration;
            return e;
        }

        /// <summary>Stops a track at once, with no fade.</summary>
        public void Clear(int track)
        {
            if (track >= _tracks.Count || _tracks[track] == null) return;
            var e = _tracks[track]!;
            _tracks[track] = null;
            for (var f = e; f != null; f = f.MixingFrom) { Post(Note.End, f); Post(Note.Dispose, f); }
            for (var n = e.Next; n != null; n = n.Next) Post(Note.Dispose, n);
            Drain();
        }

        public void ClearAll() { for (int i = 0; i < _tracks.Count; i++) Clear(i); }

        void Grow(int track)
        {
            if (track < 0) throw new ArgumentOutOfRangeException(nameof(track));
            while (_tracks.Count <= track) _tracks.Add(null);
        }

        void SetCurrent(int track, TrackEntry e)
        {
            Grow(track);
            var old = _tracks[track];
            _tracks[track] = e;
            if (old != null)
            {
                for (var n = old.Next; n != null; n = n.Next) Post(Note.Dispose, n);
                old.Next = null;
                Post(Note.Interrupt, old);
                if (e.MixDuration < 0f) e.MixDuration = Mixes.Get(old.Animation, e.Animation);
                if (old.LastTrackTime >= 0f)
                {
                    e.MixingFrom = old;
                    old.MixingTo = e;
                    e.MixTime = 0f;
                }
                else
                {
                    for (var f = old; f != null; f = f.MixingFrom) { Post(Note.End, f); Post(Note.Dispose, f); }
                }
            }
            Post(Note.Start, e);
            Drain();
        }

        /// <summary>Advances every track by <paramref name="delta"/> seconds of game time.</summary>
        public void Update(float delta)
        {
            delta *= TimeScale;
            for (int i = 0; i < _tracks.Count; i++)
            {
                var e = _tracks[i];
                if (e == null) continue;
                float d = delta * e.TimeScale;
                if (e.Delay > 0f)
                {
                    e.Delay -= delta;
                    if (e.Delay > 0f) continue;
                    d = -e.Delay * e.TimeScale;
                    e.Delay = 0f;
                }

                // A queued entry takes over once the current one has played long enough.
                var next = e.Next;
                if (next != null && e.TrackTime + d / MathF.Max(1e-6f, MathF.Abs(e.TimeScale)) >= next.Delay)
                {
                    float over = e.TrackTime + d - next.Delay;
                    e.Next = null;
                    next.Delay = 0f;
                    e.TrackTime += d;
                    UpdateMixingFrom(e, delta);
                    SetCurrent(i, next);
                    next.TrackTime = MathF.Max(0f, over) * next.TimeScale;
                    if (next.MixingFrom != null) next.MixTime = MathF.Max(0f, over);
                    continue;
                }

                e.TrackTime += d;
                UpdateMixingFrom(e, delta);

                if (e.TrackTime >= e.TrackEnd && e.MixingFrom == null)
                {
                    _tracks[i] = null;
                    Post(Note.End, e);
                    Post(Note.Dispose, e);
                }
            }
            Drain();
        }

        void UpdateMixingFrom(TrackEntry to, float delta)
        {
            var from = to.MixingFrom;
            if (from == null) return;
            UpdateMixingFrom(from, delta);
            from.TrackTime += delta * from.TimeScale;
            to.MixTime += delta;
            if (to.MixTime >= to.MixDuration && from.MixingFrom == null)
            {
                to.MixingFrom = null;
                from.MixingTo = null;
                Post(Note.End, from);
                Post(Note.Dispose, from);
            }
        }

        /// <summary>Writes the mixed pose of every track into the skeleton's animated pose.</summary>
        public void Apply(SkeletonInstance skeleton)
        {
            // Properties keyed now or last frame start from the setup pose; properties no animation touches are
            // left to game code.
            _touchedNow.Clear(); _nowList.Clear();
            for (int t = 0; t < _tracks.Count; t++)
                for (var f = _tracks[t]; f != null; f = f.MixingFrom)
                {
                    if (f.Delay > 0f) continue;
                    var ids = f.Animation.PropertyIdList;
                    for (int k = 0; k < ids.Length; k++) if (f.Allows(skeleton, ids[k]) && _touchedNow.Add(ids[k])) _nowList.Add(ids[k]);
                }
            for (int k = 0; k < _lastList.Count; k++) ResetToSetup(skeleton, _lastList[k]);
            for (int k = 0; k < _nowList.Count; k++) if (!_touchedLast.Contains(_nowList[k])) ResetToSetup(skeleton, _nowList[k]);
            _touchedLast.Clear(); _lastList.Clear();
            for (int k = 0; k < _nowList.Count; k++) { _touchedLast.Add(_nowList[k]); _lastList.Add(_nowList[k]); }

            for (int i = 0; i < _tracks.Count; i++)
            {
                var e = _tracks[i];
                if (e == null || e.Delay > 0f) continue;
                float m = e.MixProgress();
                if (e.MixingFrom != null) ApplyMixingFrom(skeleton, e.MixingFrom, e, m);
                ApplyEntry(skeleton, e, e.Alpha * m, true, 1f);
            }
            Drain();
        }

        void ApplyMixingFrom(SkeletonInstance skeleton, TrackEntry from, TrackEntry to, float m)
        {
            if (from.MixingFrom != null) ApplyMixingFrom(skeleton, from.MixingFrom, from, from.MixProgress());
            ApplyEntry(skeleton, from, from.Alpha, false, m, to);
        }

        /// <param name="current">True for the track's current entry; false for an entry fading out.</param>
        /// <param name="m">For a fading entry, how far the fade into <paramref name="to"/> has gone.</param>
        void ApplyEntry(SkeletonInstance skeleton, TrackEntry e, float alpha, bool current, float m, TrackEntry? to = null)
        {
            var anim = e.Animation;
            float time = e.AnimationTime;
            var mode = e.Additive ? MixMode.Add : MixMode.Replace;
            var timelines = anim.Timelines;
            for (int t = 0; t < timelines.Count; t++)
            {
                var tl = timelines[t];
                if (tl is EventTimeline) continue;
                if (e.BoneMask != null && !AllowedByMask(skeleton, e, tl)) continue;
                float a = alpha;
                if (!current)
                {
                    if (tl is AttachmentTimeline or InheritTimeline or SequenceTimeline) { if (m >= e.AttachmentThreshold) continue; }
                    else if (tl is DrawOrderTimeline) { if (m >= e.DrawOrderThreshold) continue; }
                    else
                    {
                        // A property the incoming entry also keys stays at full strength so the fade never dips;
                        // a property only this entry keys fades out with the mix.
                        bool shared = to != null && SharedWith(tl, to.Animation);
                        a = e.Additive ? alpha * (1f - m) : (shared ? alpha : alpha * (1f - m));
                    }
                }
                else if (tl.Discrete && alpha <= 0f && tl is not DrawOrderTimeline) continue;

                if (tl is BoneTimeline bt && bt.Property == BoneProperty.Rotate)
                    bt.Apply(skeleton, time, a, mode, ref e.RotationMemory[t], a < 1f);
                else
                    tl.Apply(skeleton, time, a, mode);
            }

            // An entry that shows nothing (a blend animation at weight 0) fires no events, but its clock moves on.
            if (alpha > 0f && (current || m < e.EventThreshold)) CollectEvents(e);
            else MarkApplied(e);
        }

        static bool AllowedByMask(SkeletonInstance s, TrackEntry e, Timeline tl)
        {
            var ids = tl.PropertyIdArray;
            for (int i = 0; i < ids.Length; i++) if (!e.Allows(s, ids[i])) return false;
            return true;
        }

        /// <summary>Fades out every track whose current entry is in <paramref name="group"/>, over <paramref name="mixDuration"/> seconds.</summary>
        public void FadeOutGroup(string group, float mixDuration)
        {
            for (int i = 0; i < _tracks.Count; i++)
                if (_tracks[i] is { } e && e.Group == group && e.Animation != Empty) PlayEmpty(i, mixDuration);
        }

        static bool SharedWith(Timeline tl, AnimationData other)
        {
            var ids = tl.PropertyIdArray;
            for (int i = 0; i < ids.Length; i++) if (other.Keys(ids[i])) return true;
            return false;
        }

        void MarkApplied(TrackEntry e)
        {
            if (!e.StartedFired) e.StartedFired = true;
            e.LastTrackTime = e.TrackTime;
        }

        void CollectEvents(TrackEntry e)
        {
            float prev = e.LastTrackTime, now = e.TrackTime;
            bool first = prev < 0f;
            if (first) prev = 0f;
            e.LastTrackTime = now;
            if (now < prev) return;

            float len = e.AnimationLength;
            EventTimeline? et = null;
            var tls = e.Animation.Timelines;
            for (int i = 0; i < tls.Count; i++) if (tls[i] is EventTimeline x) { et = x; break; }

            if (len <= 0f) { if (first && et != null) { _events.Clear(); et.Collect(0, 0, true, false, _events); PostEvents(e); } return; }

            if (!e.Loop)
            {
                float a = MathF.Min(prev, len), b = MathF.Min(now, len);
                if (et != null && (b > a || first)) { _events.Clear(); CollectLocal(et, e, a, b, first); PostEvents(e); }
                if (prev < len && now >= len) Post(Note.Complete, e);
                return;
            }

            int c0 = (int)MathF.Floor(prev / len), c1 = (int)MathF.Floor(now / len);
            if (c1 - c0 > 64) c0 = c1 - 64; // a huge time jump: do not replay hundreds of loops
            for (int c = c0; c <= c1; c++)
            {
                float a = c == c0 ? prev - c * len : 0f;
                float b = c == c1 ? now - c * len : len;
                if (et != null) { _events.Clear(); CollectLocal(et, e, a, b, (first && c == c0) || c > c0); PostEvents(e); }
                if (c < c1) Post(Note.Complete, e);
            }
        }

        void CollectLocal(EventTimeline et, TrackEntry e, float a, float b, bool includeStart)
        {
            if (!e.Reverse) et.Collect(e.AnimationStart + a, e.AnimationStart + b, includeStart, false, _events);
            else
            {
                // Played backwards: local time a..b maps to end-b..end-a, events in descending order.
                float hi = e.AnimationEnd - a, lo = e.AnimationEnd - b;
                CollectDescending(et, lo, hi, includeStart, _events);
            }
        }

        /// <summary>The events in lo..hi (hi too when asked), latest first, added to <paramref name="into"/>.</summary>
        static void CollectDescending(EventTimeline et, float lo, float hi, bool includeHi, List<AnimEvent> into)
        {
            for (int i = et.Times.Length - 1; i >= 0; i--)
            {
                float t = et.Times[i];
                if (t >= lo && (t < hi || (includeHi && t == hi))) into.Add(et.Events[i]);
            }
        }

        void PostEvents(TrackEntry e) { for (int i = 0; i < _events.Count; i++) _queue.Add((Note.Event, e, _events[i])); }

        void Post(Note n, TrackEntry e)
        {
            if (n == Note.Start) e.StartedFired = true;
            _queue.Add((n, e, null));
        }

        /// <summary>
        /// Set on a <see cref="SkeletonBatch"/> worker thread: notes (start, end, events...) are kept, not sent, so game
        /// callbacks never run off the game thread; the batch sends them afterwards with <see cref="SendNotes"/>.
        /// </summary>
        [ThreadStatic] internal static bool HoldNotes;

        /// <summary>Sends the notes kept while a batch worker updated this player (on the calling thread, in order).</summary>
        public void SendNotes() => Drain();

        void Drain()
        {
            if (_draining || HoldNotes) return;
            _draining = true;
            try
            {
                for (int i = 0; i < _queue.Count; i++)
                {
                    var (n, e, ev) = _queue[i];
                    switch (n)
                    {
                        case Note.Start: e.RaiseStarted(); Started?.Invoke(e); break;
                        case Note.Interrupt: e.RaiseInterrupted(); Interrupted?.Invoke(e); break;
                        case Note.End: e.RaiseEnded(); Ended?.Invoke(e); break;
                        case Note.Complete: e.RaiseCompleted(); Completed?.Invoke(e); break;
                        case Note.Dispose: e.RaiseDisposed(); Disposed?.Invoke(e); _disposed.Add(e); break;
                        case Note.Event: e.RaiseEvent(ev!); EventFired?.Invoke(e, ev!); break;
                    }
                }
                _queue.Clear();
                // the disposed entries, their notices delivered, go back to the pool
                for (int i = 0; i < _disposed.Count; i++)
                {
                    var d = _disposed[i];
                    if (!d.Pooled && _pool.Count < MaxPooled && !InUse(d)) { d.Pooled = true; _pool.Push(d); }
                }
                _disposed.Clear();
            }
            finally { _draining = false; }
        }

        const int MaxPooled = 32;
        readonly Stack<TrackEntry> _pool = new();
        readonly List<TrackEntry> _disposed = new();

        TrackEntry Obtain(AnimationData animation, int track)
        {
            if (_pool.Count == 0) return new TrackEntry(animation, track);
            var e = _pool.Pop();
            e.Reset(animation, track);
            return e;
        }

        // still on a track, mixing or queued (a disposed entry must not be handed out again while anything links to it)
        bool InUse(TrackEntry d)
        {
            foreach (var cur in _tracks)
                for (var e = cur; e != null; e = e.Next)
                    for (var f = e; f != null; f = f.MixingFrom)
                        if (ReferenceEquals(f, d)) return true;
            return false;
        }

        internal static void ResetToSetup(SkeletonInstance s, long id)
        {
            var kind = (PropertyKind)(id >> 32);
            int idx = (int)(id & 0xffffffff);
            switch (kind)
            {
                case PropertyKind.Rotate: s.Bones[idx].Pose.Rotation = s.Bones[idx].Data.Rotation; break;
                case PropertyKind.X: s.Bones[idx].Pose.X = s.Bones[idx].Data.X; break;
                case PropertyKind.Y: s.Bones[idx].Pose.Y = s.Bones[idx].Data.Y; break;
                case PropertyKind.ScaleX: s.Bones[idx].Pose.ScaleX = s.Bones[idx].Data.ScaleX; break;
                case PropertyKind.ScaleY: s.Bones[idx].Pose.ScaleY = s.Bones[idx].Data.ScaleY; break;
                case PropertyKind.ShearX: s.Bones[idx].Pose.ShearX = s.Bones[idx].Data.ShearX; break;
                case PropertyKind.ShearY: s.Bones[idx].Pose.ShearY = s.Bones[idx].Data.ShearY; break;
                case PropertyKind.Inherit:
                {
                    ref var p = ref s.Bones[idx].Pose; var d = s.Bones[idx].Data;
                    p.InheritTranslation = d.InheritTranslation; p.InheritRotation = d.InheritRotation;
                    p.InheritScale = d.InheritScale; p.InheritReflection = d.InheritReflection;
                    break;
                }
                case PropertyKind.Attachment:
                {
                    var slot = s.Slots[idx];
                    var name = slot.Data.AttachmentName;
                    slot.Attachment = name == null ? null : s.GetAttachment(idx, name);
                    break;
                }
                case PropertyKind.Rgb:
                {
                    var c = s.Slots[idx].Data.Color; ref var sc = ref s.Slots[idx].Color;
                    sc.R = c.R; sc.G = c.G; sc.B = c.B; break;
                }
                case PropertyKind.Alpha: s.Slots[idx].Color.A = s.Slots[idx].Data.Color.A; break;
                case PropertyKind.Dark:
                {
                    var slot = s.Slots[idx];
                    slot.HasDark = slot.Data.DarkColor.HasValue;
                    slot.DarkColor = slot.Data.DarkColor ?? Rgba.Black;
                    break;
                }
                case PropertyKind.DrawOrder: Array.Copy(s.Slots, s.DrawOrder, s.DrawOrder.Length); break;
                case PropertyKind.Solo: s.SoloActive[idx] = s.Data.Solos[idx].Active; break;
                case PropertyKind.ConstraintValue:
                {
                    var c = s.ConstraintAt(idx / 32);
                    var v = (ConstraintValue)(idx % 32);
                    if (ConstraintValues.TrySetup(c.DataBase, v, out float setup)) ConstraintValues.Ref(c, v) = setup;
                    break;
                }
                case PropertyKind.Deform: s.Slots[idx].Deform.Clear(); break;
                case PropertyKind.Sequence: s.Slots[idx].SequenceIndex = -1; break;
                case PropertyKind.Shape: ShapeTimeline.ResetSlot(s, idx); break;
                case PropertyKind.Text: TextTimeline.ResetSlot(s, idx); break;
                case PropertyKind.ScriptSetting: ScriptSettingTimeline.Reset(s, idx); break;
                case PropertyKind.ShapePath:
                    if (s.Slots[idx].Attachment is ShapeAttachment sh && s.Slots[idx].FindLive(sh) is { } live) live.ResetKnots();
                    break;
            }
        }
    }
}
