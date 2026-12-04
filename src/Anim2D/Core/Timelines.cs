using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>How a timeline's value combines with the value already in the pose.</summary>
    public enum MixMode : byte
    {
        /// <summary>Move from the current value toward the keyed value by alpha.</summary>
        Replace,
        /// <summary>Add the keyed value's difference from the setup pose, times alpha.</summary>
        Add,
    }

    /// <summary>Script: a curve script (plan M11) eases the segment; the key names its use (<see cref="CurveTimeline.ScriptCurveName"/>).</summary>
    public enum CurveType : byte { Linear, Stepped, Bezier, EaseIn, EaseOut, EaseInOut, ElasticIn, ElasticOut, ElasticInOut, Script }

    /// <summary>The eased curves (cubic, and elastic with a spring's overshoot), and their names in project files.</summary>
    public static class Curves
    {
        static readonly string[] Names = { "linear", "stepped", "bezier", "easeIn", "easeOut", "easeInOut", "elasticIn", "elasticOut", "elasticInOut", "script" };

        public static string Name(CurveType c) => Names[(int)c];

        public static bool TryParse(string? name, out CurveType c)
        {
            int i = Array.IndexOf(Names, name);
            c = (CurveType)Math.Max(i, 0);
            return i >= 0;
        }

        /// <summary>Progress 0..1 along a segment for linear progress <paramref name="u"/> (elastic curves pass beyond 0..1).</summary>
        public static float Ease(CurveType c, float u)
        {
            const float period = 0.3f;
            switch (c)
            {
                case CurveType.EaseIn: return u * u * u;
                case CurveType.EaseOut: { float v = 1 - u; return 1 - v * v * v; }
                case CurveType.EaseInOut: return u < 0.5f ? 4 * u * u * u : 1 - MathF.Pow(-2 * u + 2, 3) / 2;
                case CurveType.ElasticOut:
                    if (u <= 0) return 0; if (u >= 1) return 1;
                    return MathF.Pow(2, -10 * u) * MathF.Sin((u - period / 4) * MathF.Tau / period) + 1;
                case CurveType.ElasticIn:
                    if (u <= 0) return 0; if (u >= 1) return 1;
                    return -MathF.Pow(2, 10 * (u - 1)) * MathF.Sin((u - 1 - period / 4) * MathF.Tau / period);
                case CurveType.ElasticInOut:
                    return u < 0.5f ? Ease(CurveType.ElasticIn, u * 2) / 2 : 0.5f + Ease(CurveType.ElasticOut, u * 2 - 1) / 2;
                default: return u;
            }
        }
    }

    /// <summary>Identifies one animatable property, so mixing can tell which properties an animation keys.</summary>
    public enum PropertyKind : byte
    {
        Rotate, X, Y, ScaleX, ScaleY, ShearX, ShearY, Inherit,
        Attachment, Rgb, Alpha, Dark, DrawOrder, Event, Deform, Sequence, ConstraintValue, PhysicsReset, Nested, Solo,
        /// <summary>A shape setting (<see cref="ShapeTimeline"/>); target = slot | setting &lt;&lt; 20 | index &lt;&lt; 24.</summary>
        Shape,
        /// <summary>A shape's knots (<see cref="ShapePathTimeline"/>); target = slot.</summary>
        ShapePath,
        /// <summary>A text's opacity or a modifier's number (<see cref="TextTimeline"/>); target = slot | setting &lt;&lt; 20 | modifier &lt;&lt; 24.</summary>
        Text,
        /// <summary>A script setting (<see cref="ScriptSettingTimeline"/>); target = script use * 256 + keyed setting.</summary>
        ScriptSetting,
    }

    public abstract class Timeline
    {
        /// <summary>Time of each key, ascending.</summary>
        public readonly float[] Times;
        protected Timeline(int keyCount)
        {
            if (keyCount < 1) throw new ArgumentOutOfRangeException(nameof(keyCount), "a timeline needs at least one key");
            Times = new float[keyCount];
        }

        public int KeyCount => Times.Length;
        public float Duration => Times[^1];

        /// <summary>Property ids this timeline writes (kind in the high 32 bits, target index in the low).</summary>
        public abstract IEnumerable<long> PropertyIds { get; }

        long[]? _idArray;
        /// <summary>Forgets <see cref="PropertyIdArray"/> (ids that depend on data read after the timeline: script keys).</summary>
        internal void ForgetIds() => _idArray = null;
        /// <summary><see cref="PropertyIds"/> as an array, made once: for loops that run every frame (no iterator, no garbage).</summary>
        public long[] PropertyIdArray => _idArray ??= System.Linq.Enumerable.ToArray(PropertyIds);

        /// <summary>True for timelines whose value jumps between keys (attachments, draw order, events, inherit switches).</summary>
        public virtual bool Discrete => false;

        public static long Id(PropertyKind kind, int target) => ((long)kind << 32) | (uint)target;

        /// <summary>Applies the value at <paramref name="time"/> to the skeleton.</summary>
        public abstract void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode);

        /// <summary>Index of the last key at or before <paramref name="time"/>, or -1 when time is before the first key.</summary>
        public int KeyIndex(float time)
        {
            var t = Times;
            if (time < t[0]) return -1;
            int lo = 0, hi = t.Length - 1;
            if (time >= t[hi]) return hi;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (t[mid] <= time) lo = mid; else hi = mid - 1;
            }
            return lo;
        }
    }

    /// <summary>A timeline of one or more float channels with a curve between each pair of keys.</summary>
    public abstract class CurveTimeline : Timeline
    {
        public const int BezierSamples = 10;

        public readonly int Channels;
        /// <summary>Values, <see cref="Channels"/> per key.</summary>
        public readonly float[] Values;
        public readonly CurveType[] Curves;
        /// <summary>Sampled Bezier points for each (key, channel): BezierSamples x then BezierSamples y, ending at the next key.</summary>
        float[]? _bezier;
        int[]? _bezierStart;
        float[]? _handles;   // the authored handles, 4 per (key, channel), for writers

        protected CurveTimeline(int keyCount, int channels) : base(keyCount)
        {
            Channels = channels;
            Values = new float[keyCount * channels];
            Curves = new CurveType[keyCount];
        }

        /// <summary>Multiplies every value and Bezier handle value (a skeleton read at another size).</summary>
        public void ScaleValues(float s)
        {
            for (int i = 0; i < Values.Length; i++) Values[i] *= s;
            if (_bezier != null && _bezierStart != null)
                for (int i = 0; i < _bezierStart.Length; i++)
                    if (_bezierStart[i] >= 0) for (int k = 0; k < BezierSamples; k++) _bezier[_bezierStart[i] + BezierSamples + k] *= s;
            if (_handles != null) for (int i = 1; i < _handles.Length; i += 2) _handles[i] *= s;
        }

        public void SetKey(int key, float time, ReadOnlySpan<float> values, CurveType curve = CurveType.Linear)
        {
            Times[key] = time;
            values.CopyTo(Values.AsSpan(key * Channels, Channels));
            Curves[key] = curve;
        }

        /// <summary>
        /// Sets a Bezier curve from <paramref name="key"/> to the next key for one channel. Handles are absolute
        /// (time, value) points; times are clamped to lie between the two keys. Call after both keys are set.
        /// </summary>
        public void SetBezier(int key, int channel, float t1, float v1, float t2, float v2)
        {
            if (key >= KeyCount - 1) return;
            Curves[key] = CurveType.Bezier;
            _bezierStart ??= Fill(new int[KeyCount * Channels], -1);
            _bezier ??= Array.Empty<float>();
            int start = _bezier.Length;
            Array.Resize(ref _bezier, start + BezierSamples * 2);
            _bezierStart[key * Channels + channel] = start;
            _handles ??= new float[KeyCount * Channels * 4];
            int h = (key * Channels + channel) * 4;
            _handles[h] = t1; _handles[h + 1] = v1; _handles[h + 2] = t2; _handles[h + 3] = v2;

            float t0 = Times[key], tEnd = Times[key + 1];
            float v0 = Values[key * Channels + channel], vEnd = Values[(key + 1) * Channels + channel];
            t1 = Math.Clamp(t1, t0, tEnd); t2 = Math.Clamp(t2, t0, tEnd);
            for (int i = 0; i < BezierSamples; i++)
            {
                float u = (i + 1) / (float)BezierSamples, iu = 1 - u;
                float b0 = iu * iu * iu, b1 = 3 * iu * iu * u, b2 = 3 * iu * u * u, b3 = u * u * u;
                _bezier[start + i] = b0 * t0 + b1 * t1 + b2 * t2 + b3 * tEnd;
                _bezier[start + BezierSamples + i] = b0 * v0 + b1 * v1 + b2 * v2 + b3 * vEnd;
            }
        }

        static int[] Fill(int[] a, int v) { Array.Fill(a, v); return a; }

        // curve scripts (plan M11): the use each key names, found in the data after the file is read
        string?[]? _curveScripts;
        ScriptData?[]? _curveUses;

        /// <summary>A curve script (the use named <paramref name="use"/>) eases from <paramref name="key"/> to the next key.</summary>
        public void SetScriptCurve(int key, string use)
        {
            Curves[key] = CurveType.Script;
            (_curveScripts ??= new string?[KeyCount])[key] = use;
            if (_curveUses != null) _curveUses[key] = null;
        }

        /// <summary>As <see cref="SetScriptCurve(int, string)"/> with the use already found (an editor copying keys).</summary>
        public void SetScriptCurve(int key, ScriptData use)
        {
            SetScriptCurve(key, use.Name);
            (_curveUses ??= new ScriptData?[KeyCount])[key] = use;
        }

        public string? ScriptCurveName(int key) => _curveScripts != null && (uint)key < (uint)_curveScripts.Length ? _curveScripts[key] : null;
        public ScriptData? ScriptCurveUse(int key) => _curveUses != null && (uint)key < (uint)_curveUses.Length ? _curveUses[key] : null;

        /// <summary>The keys' curve scripts looked up in <paramref name="data"/> (after reading a file).</summary>
        public void ResolveScripts(SkeletonData data)
        {
            if (_curveScripts == null) return;
            _curveUses = new ScriptData?[KeyCount];
            for (int k = 0; k < KeyCount; k++)
                if (_curveScripts[k] is { } name && data.FindScript(name) is var i && i >= 0) _curveUses[k] = data.Scripts[i];
        }

        float ScriptEase(int k, float u) => _curveUses?[k]?.SharedCurve() is { } c ? c.Ease(u) : u;

        /// <summary>Value of one channel at <paramref name="time"/>; before the first key the first key's value.</summary>
        public float ValueAt(float time, int channel)
        {
            int k = KeyIndex(time);
            if (k < 0) return Values[channel];
            if (k == KeyCount - 1) return Values[k * Channels + channel];
            float v0 = Values[k * Channels + channel];
            switch (Curves[k])
            {
                case CurveType.Stepped:
                    return v0;
                case CurveType.Bezier when _bezierStart != null && _bezierStart[k * Channels + channel] >= 0:
                {
                    int s = _bezierStart[k * Channels + channel];
                    var bz = _bezier!;
                    float px = Times[k], py = v0;
                    for (int i = 0; i < BezierSamples; i++)
                    {
                        float x = bz[s + i];
                        if (x >= time)
                        {
                            float y = bz[s + BezierSamples + i];
                            return x - px < 1e-9f ? y : py + (y - py) * (time - px) / (x - px);
                        }
                        px = x; py = bz[s + BezierSamples + i];
                    }
                    return py;
                }
                default:
                {
                    float t0 = Times[k], t1 = Times[k + 1];
                    float v1 = Values[(k + 1) * Channels + channel];
                    if (t1 - t0 < 1e-9f) return v1;
                    float u = (time - t0) / (t1 - t0);
                    return v0 + (v1 - v0) * (Curves[k] == CurveType.Script ? ScriptEase(k, u) : Anim2D.Curves.Ease(Curves[k], u));
                }
            }
        }

        /// <summary>The authored Bezier handles of a key and channel. False when that segment is not a Bezier.</summary>
        public bool TryGetBezier(int key, int channel, out float t1, out float v1, out float t2, out float v2)
        {
            t1 = v1 = t2 = v2 = 0;
            if (_handles == null || _bezierStart == null || Curves[key] != CurveType.Bezier) return false;
            if (_bezierStart[key * Channels + channel] < 0) return false;
            int h = (key * Channels + channel) * 4;
            t1 = _handles[h]; v1 = _handles[h + 1]; t2 = _handles[h + 2]; v2 = _handles[h + 3];
            return true;
        }
    }

    // ── Bone timelines ───────────────────────────────────────────────────────────────────────────────

    public enum BoneProperty : byte { Rotate, Translate, TranslateX, TranslateY, Scale, ScaleX, ScaleY, Shear, ShearX, ShearY }

    /// <summary>Animates one or two transform values of a bone, stored relative to the setup pose.</summary>
    public sealed class BoneTimeline : CurveTimeline
    {
        public readonly int BoneIndex;
        public readonly BoneProperty Property;

        public BoneTimeline(int keyCount, int boneIndex, BoneProperty property)
            : base(keyCount, property is BoneProperty.Translate or BoneProperty.Scale or BoneProperty.Shear ? 2 : 1)
        {
            BoneIndex = boneIndex; Property = property;
        }

        public override IEnumerable<long> PropertyIds
        {
            get
            {
                switch (Property)
                {
                    case BoneProperty.Rotate: yield return Id(PropertyKind.Rotate, BoneIndex); break;
                    case BoneProperty.Translate: yield return Id(PropertyKind.X, BoneIndex); yield return Id(PropertyKind.Y, BoneIndex); break;
                    case BoneProperty.TranslateX: yield return Id(PropertyKind.X, BoneIndex); break;
                    case BoneProperty.TranslateY: yield return Id(PropertyKind.Y, BoneIndex); break;
                    case BoneProperty.Scale: yield return Id(PropertyKind.ScaleX, BoneIndex); yield return Id(PropertyKind.ScaleY, BoneIndex); break;
                    case BoneProperty.ScaleX: yield return Id(PropertyKind.ScaleX, BoneIndex); break;
                    case BoneProperty.ScaleY: yield return Id(PropertyKind.ScaleY, BoneIndex); break;
                    case BoneProperty.Shear: yield return Id(PropertyKind.ShearX, BoneIndex); yield return Id(PropertyKind.ShearY, BoneIndex); break;
                    case BoneProperty.ShearX: yield return Id(PropertyKind.ShearX, BoneIndex); break;
                    case BoneProperty.ShearY: yield return Id(PropertyKind.ShearY, BoneIndex); break;
                }
            }
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            float none = 0;
            Apply(skeleton, time, alpha, mode, ref none, false);
        }

        /// <summary>
        /// Applies with rotation direction memory: during a fade, rotation keeps turning the way it started even
        /// when the short way flips sides. <paramref name="memory"/> belongs to the playing entry, never to shared data.
        /// </summary>
        public void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode, ref float memory, bool useMemory)
        {
            var bone = skeleton.Bones[BoneIndex];
            var d = bone.Data;
            ref var p = ref bone.Pose;
            switch (Property)
            {
                case BoneProperty.Rotate:
                {
                    float keyed = d.Rotation + ValueAt(time, 0);
                    if (mode == MixMode.Add) { p.Rotation += (keyed - d.Rotation) * alpha; break; }
                    float diff = M.WrapDeg(keyed - p.Rotation);
                    if (useMemory && alpha < 1f)
                    {
                        if (memory != 0 && MathF.Sign(memory) != MathF.Sign(diff) && MathF.Abs(memory) > 90f)
                            diff += diff > 0 ? -360f : 360f;
                        memory = diff;
                    }
                    p.Rotation += diff * alpha;
                    break;
                }
                case BoneProperty.Translate: Mix(ref p.X, d.X, ValueAt(time, 0), alpha, mode); Mix(ref p.Y, d.Y, ValueAt(time, 1), alpha, mode); break;
                case BoneProperty.TranslateX: Mix(ref p.X, d.X, ValueAt(time, 0), alpha, mode); break;
                case BoneProperty.TranslateY: Mix(ref p.Y, d.Y, ValueAt(time, 0), alpha, mode); break;
                case BoneProperty.Scale: MixScale(ref p.ScaleX, d.ScaleX, ValueAt(time, 0), alpha, mode); MixScale(ref p.ScaleY, d.ScaleY, ValueAt(time, 1), alpha, mode); break;
                case BoneProperty.ScaleX: MixScale(ref p.ScaleX, d.ScaleX, ValueAt(time, 0), alpha, mode); break;
                case BoneProperty.ScaleY: MixScale(ref p.ScaleY, d.ScaleY, ValueAt(time, 0), alpha, mode); break;
                case BoneProperty.Shear: Mix(ref p.ShearX, d.ShearX, ValueAt(time, 0), alpha, mode); Mix(ref p.ShearY, d.ShearY, ValueAt(time, 1), alpha, mode); break;
                case BoneProperty.ShearX: Mix(ref p.ShearX, d.ShearX, ValueAt(time, 0), alpha, mode); break;
                case BoneProperty.ShearY: Mix(ref p.ShearY, d.ShearY, ValueAt(time, 0), alpha, mode); break;
            }
        }

        // Translation and shear keys are offsets added to the setup value.
        static void Mix(ref float current, float setup, float key, float alpha, MixMode mode)
        {
            if (mode == MixMode.Add) current += key * alpha;
            else current += (setup + key - current) * alpha;
        }

        // Scale keys multiply the setup value.
        static void MixScale(ref float current, float setup, float key, float alpha, MixMode mode)
        {
            float keyed = setup * key;
            if (mode == MixMode.Add) current += (keyed - setup) * alpha;
            else current += (keyed - current) * alpha;
        }
    }

    /// <summary>Switches a bone's four inheritance flags (stepped).</summary>
    public sealed class InheritTimeline : Timeline
    {
        public readonly int BoneIndex;
        /// <summary>Per key: bit 0 translation, 1 rotation, 2 scale, 3 reflection.</summary>
        public readonly byte[] Flags;

        public InheritTimeline(int keyCount, int boneIndex) : base(keyCount) { BoneIndex = boneIndex; Flags = new byte[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Inherit, BoneIndex); } }

        public void SetKey(int key, float time, bool translation, bool rotation, bool scale, bool reflection)
        {
            Times[key] = time;
            Flags[key] = (byte)((translation ? 1 : 0) | (rotation ? 2 : 0) | (scale ? 4 : 0) | (reflection ? 8 : 0));
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int k = KeyIndex(time);
            if (k < 0) return;
            ref var p = ref skeleton.Bones[BoneIndex].Pose;
            byte f = Flags[k];
            p.InheritTranslation = (f & 1) != 0; p.InheritRotation = (f & 2) != 0;
            p.InheritScale = (f & 4) != 0; p.InheritReflection = (f & 8) != 0;
        }
    }

    // ── Slot timelines ───────────────────────────────────────────────────────────────────────────────

    public enum ColorChannels : byte { Rgba, Rgb, Alpha, RgbaDark, RgbDark }

    /// <summary>Animates a slot's colour, alpha, or colour plus dark colour.</summary>
    public sealed class SlotColorTimeline : CurveTimeline
    {
        public readonly int SlotIndex;
        public readonly ColorChannels Kind;

        public SlotColorTimeline(int keyCount, int slotIndex, ColorChannels kind)
            : base(keyCount, kind switch { ColorChannels.Rgba => 4, ColorChannels.Rgb => 3, ColorChannels.Alpha => 1, ColorChannels.RgbaDark => 7, _ => 6 })
        {
            SlotIndex = slotIndex; Kind = kind;
        }

        public override IEnumerable<long> PropertyIds
        {
            get
            {
                if (Kind != ColorChannels.Alpha) yield return Id(PropertyKind.Rgb, SlotIndex);
                if (Kind is ColorChannels.Rgba or ColorChannels.Alpha or ColorChannels.RgbaDark) yield return Id(PropertyKind.Alpha, SlotIndex);
                if (Kind is ColorChannels.RgbaDark or ColorChannels.RgbDark) yield return Id(PropertyKind.Dark, SlotIndex);
            }
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            ref var c = ref slot.Color;
            switch (Kind)
            {
                case ColorChannels.Alpha:
                    c.A += (ValueAt(time, 0) - c.A) * alpha;
                    break;
                case ColorChannels.Rgb:
                case ColorChannels.RgbDark:
                    c.R += (ValueAt(time, 0) - c.R) * alpha; c.G += (ValueAt(time, 1) - c.G) * alpha; c.B += (ValueAt(time, 2) - c.B) * alpha;
                    break;
                default:
                    c.R += (ValueAt(time, 0) - c.R) * alpha; c.G += (ValueAt(time, 1) - c.G) * alpha;
                    c.B += (ValueAt(time, 2) - c.B) * alpha; c.A += (ValueAt(time, 3) - c.A) * alpha;
                    break;
            }
            if (Kind is ColorChannels.RgbaDark or ColorChannels.RgbDark)
            {
                int o = Kind == ColorChannels.RgbaDark ? 4 : 3;
                ref var dk = ref slot.DarkColor;
                dk.R += (ValueAt(time, o) - dk.R) * alpha; dk.G += (ValueAt(time, o + 1) - dk.G) * alpha; dk.B += (ValueAt(time, o + 2) - dk.B) * alpha;
                dk.A = 1f;
                slot.HasDark = true;
            }
        }
    }

    /// <summary>Changes which attachment a slot shows (stepped). A null name hides the slot.</summary>
    public sealed class AttachmentTimeline : Timeline
    {
        public readonly int SlotIndex;
        public readonly string?[] Names;

        public AttachmentTimeline(int keyCount, int slotIndex) : base(keyCount) { SlotIndex = slotIndex; Names = new string?[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Attachment, SlotIndex); } }

        public void SetKey(int key, float time, string? name) { Times[key] = time; Names[key] = name; }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int k = KeyIndex(time);
            if (k < 0) return;
            var name = Names[k];
            skeleton.Slots[SlotIndex].Attachment = name == null ? null : skeleton.GetAttachment(SlotIndex, name);
        }
    }

    /// <summary>
    /// Moves a mesh's vertices. Each key holds offsets for the whole mesh (2 per vertex, or 2 per influence when
    /// weighted); between keys the offsets are blended along a curve. Applies only while the slot shows this mesh (or a
    /// linked mesh that inherits its keys).
    /// </summary>
    public sealed class DeformTimeline : Timeline
    {
        public readonly int SlotIndex;
        public readonly MeshAttachment Attachment;
        /// <summary>Offsets per key; null means no offset (the undeformed mesh).</summary>
        public readonly float[]?[] Offsets;
        /// <summary>Curve between keys: values are key indices, so the curve gives fractional progress.</summary>
        public readonly ProgressCurve Progress;

        public DeformTimeline(int keyCount, int slotIndex, MeshAttachment attachment) : base(keyCount)
        {
            SlotIndex = slotIndex; Attachment = attachment;
            Offsets = new float[]?[keyCount];
            Progress = new ProgressCurve(keyCount);
        }

        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Deform, SlotIndex); } }

        public void SetKey(int key, float time, float[]? offsets, CurveType curve = CurveType.Linear)
        {
            if (offsets != null && offsets.Length != Attachment.DeformLength)
                throw new ArgumentException($"mesh '{Attachment.Name}' needs {Attachment.DeformLength} offsets per key, got {offsets.Length}");
            Times[key] = time;
            Offsets[key] = offsets;
            Progress.SetKey(key, time, stackalloc float[] { key }, curve);
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            if (slot.Attachment is not MeshAttachment m || m.DeformSource != Attachment) return;
            int len = Attachment.DeformLength;
            var deform = slot.Deform;
            if (deform.Count != len) { deform.Clear(); for (int i = 0; i < len; i++) deform.Add(0f); }
            var d = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(deform);

            int k = KeyIndex(time);
            float f = k < 0 ? 0 : Progress.ValueAt(time, 0);
            int i0 = Math.Clamp((int)MathF.Floor(f), 0, KeyCount - 1), i1 = Math.Min(i0 + 1, KeyCount - 1);
            float t = Math.Clamp(f - i0, 0f, 1f);
            var a = Offsets[i0]; var b = Offsets[i1];
            for (int i = 0; i < len; i++)
            {
                float va = a?[i] ?? 0f, vb = b?[i] ?? 0f;
                float target = va + (vb - va) * t;
                if (mode == MixMode.Add) d[i] += target * alpha;
                else d[i] += (target - d[i]) * alpha;
            }
        }

        /// <summary>The curve driving a key-based timeline: a single channel whose key values are 0, 1, 2 …</summary>
        public sealed class ProgressCurve : CurveTimeline
        {
            public ProgressCurve(int keyCount) : base(keyCount, 1) { }
            public override IEnumerable<long> PropertyIds { get { yield break; } }
            public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode) { }
        }
    }

    public enum SequenceMode : byte { Hold, Once, Loop, PingPong, OnceReverse, LoopReverse, PingPongReverse }

    /// <summary>Plays an attachment's image sequence (stepped keys: mode, start frame and seconds per frame).</summary>
    public sealed class SequenceTimeline : Timeline
    {
        public readonly int SlotIndex;
        public readonly Attachment Attachment;
        public readonly SequenceMode[] Modes;
        public readonly int[] Indices;
        public readonly float[] Delays;

        public SequenceTimeline(int keyCount, int slotIndex, Attachment attachment) : base(keyCount)
        {
            SlotIndex = slotIndex; Attachment = attachment;
            Modes = new SequenceMode[keyCount]; Indices = new int[keyCount]; Delays = new float[keyCount];
        }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Sequence, SlotIndex); } }

        public void SetKey(int key, float time, SequenceMode mode, int index, float delay)
        {
            Times[key] = time; Modes[key] = mode; Indices[key] = index; Delays[key] = delay;
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            if (slot.Attachment != Attachment) return;
            var seq = Attachment switch { RegionAttachment r => r.Sequence, MeshAttachment m => m.Sequence, _ => null };
            if (seq == null) return;
            int k = KeyIndex(time);
            if (k < 0) { slot.SequenceIndex = -1; return; }
            int count = seq.Regions.Length;
            int index = Indices[k];
            float delay = Delays[k];
            var m2 = Modes[k];
            if (m2 != SequenceMode.Hold && delay > 0 && count > 0)
            {
                int step = (int)((time - Times[k]) / delay + 1e-4f);
                switch (m2)
                {
                    case SequenceMode.Once: index = Math.Min(count - 1, index + step); break;
                    case SequenceMode.Loop: index = (index + step) % count; break;
                    case SequenceMode.PingPong:
                    {
                        int n = (count << 1) - 2;
                        index = n <= 0 ? 0 : (index + step) % n;
                        if (index >= count) index = n - index;
                        break;
                    }
                    case SequenceMode.OnceReverse: index = Math.Max(0, count - 1 - index - step); break;
                    case SequenceMode.LoopReverse: index = count - 1 - (index + step) % count; break;
                    case SequenceMode.PingPongReverse:
                    {
                        int n = (count << 1) - 2;
                        index = n <= 0 ? 0 : (index + count - 1 + step) % n;
                        if (index >= count) index = n - index;
                        break;
                    }
                }
            }
            slot.SequenceIndex = Math.Clamp(index, 0, Math.Max(0, count - 1));
        }
    }

    // ── Skeleton timelines ───────────────────────────────────────────────────────────────────────────

    /// <summary>Reorders slots (stepped). A null order restores the setup order.</summary>
    public sealed class DrawOrderTimeline : Timeline
    {
        /// <summary>Per key: slot indices in draw order, or null for the setup order.</summary>
        public readonly int[]?[] Orders;

        public DrawOrderTimeline(int keyCount) : base(keyCount) { Orders = new int[]?[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.DrawOrder, 0); } }

        public void SetKey(int key, float time, int[]? order) { Times[key] = time; Orders[key] = order; }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int k = KeyIndex(time);
            if (k < 0) return;
            var order = Orders[k];
            var dst = skeleton.DrawOrder;
            if (order == null) { Array.Copy(skeleton.Slots, dst, dst.Length); return; }
            for (int i = 0; i < dst.Length; i++) dst[i] = skeleton.Slots[order[i]];
        }
    }

    /// <summary>Fires events. Applying it does nothing; the track player collects its events by time range.</summary>
    public sealed class EventTimeline : Timeline
    {
        public readonly AnimEvent[] Events;

        public EventTimeline(int keyCount) : base(keyCount) { Events = new AnimEvent[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Event, 0); } }

        public void SetKey(int key, AnimEvent e) { Times[key] = e.Time; Events[key] = e; }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode) { }

        /// <summary>Adds events with from &lt; time &lt;= to (or from &lt;= time when <paramref name="includeFrom"/>), in time order or reversed.</summary>
        public void Collect(float from, float to, bool includeFrom, bool reverse, List<AnimEvent> output)
        {
            if (!reverse)
            {
                for (int i = 0; i < Times.Length; i++)
                {
                    float t = Times[i];
                    if ((t > from || (includeFrom && t == from)) && t <= to) output.Add(Events[i]);
                }
            }
            else
            {
                for (int i = Times.Length - 1; i >= 0; i--)
                {
                    float t = Times[i];
                    if ((t > from || (includeFrom && t == from)) && t <= to) output.Add(Events[i]);
                }
            }
        }
    }

    /// <summary>A named set of timelines.</summary>
    public sealed class AnimationData
    {
        public readonly string Name;
        public readonly List<Timeline> Timelines = new();
        /// <summary>Length in seconds; defaults to the last key but may be set longer.</summary>
        public float Duration;
        HashSet<long>? _ids;
        long[] _idList = Array.Empty<long>();

        public AnimationData(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }

        /// <summary>Call after adding timelines (the loaders do).</summary>
        public void Seal()
        {
            _ids = new HashSet<long>();
            foreach (var t in Timelines)
            {
                foreach (var id in t.PropertyIds) _ids.Add(id);
                Duration = MathF.Max(Duration, t.Duration);
            }
            _ids.Remove(Timeline.Id(PropertyKind.Event, 0));
            _idList = new long[_ids.Count];
            _ids.CopyTo(_idList);
        }

        /// <summary>Every property this animation keys (events excluded).</summary>
        public ReadOnlySpan<long> PropertyIdList { get { if (_ids == null) Seal(); return _idList; } }

        public bool Keys(long propertyId) => (_ids ?? Sealed()).Contains(propertyId);

        HashSet<long> Sealed() { Seal(); return _ids!; }

        public override string ToString() => Name;
    }
}
