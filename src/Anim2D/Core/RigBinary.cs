using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Anim2D
{
    /// <summary>
    /// The compact game data file (<c>.rigb</c>) written by the editor's export and read by games.
    /// Layout (little-endian):
    /// <code>
    ///   "A2DB"  u16 version  u16 minReader  u32 sectionCount  { u32 tag, u32 offset, u32 length } * sectionCount
    ///   STRS: u32 count, then per string u16 byte length + UTF-8 bytes   (index 0 is the empty / null string)
    ///   SKEL: the skeleton structure and animations, strings as u32 indexes into STRS
    /// </code>
    /// Unknown sections are skipped, so later versions can add sections that older readers ignore.
    /// </summary>
    public static partial class RigBinary
    {
        public const ushort FormatVersion = 1;
        static ReadOnlySpan<byte> Magic => "A2DB"u8;
        const uint TagStrings = 0x53525453; // "STRS"
        const uint TagSkeleton = 0x4c454b53; // "SKEL"
        const uint TagLights = 0x4554494c;   // "LITE": 2D lights (plan M12): ambient, the lit slots, the lights
        const uint TagGlow = 0x574f4c47;     // "GLOW": the slots that glow (plan M12): u32 count, { u32 slot, f32 glow, f32 radius }

        // ── Writing ──────────────────────────────────────────────────────────────────────────────────────

        public static byte[] Write(SkeletonData data)
        {
            var strings = new StringTable();
            var skel = new Out();
            WriteSkeleton(skel, data, strings);
            // the lights section's names join the string table, so it is made before the table is written
            Out? lite = null;
            int litSlots = 0;
            foreach (var s in data.Slots) if (s.Lit) litSlots++;
            if (litSlots > 0 || data.Lights.Count > 0)
            {
                lite = new Out();
                lite.Color(data.Ambient);
                lite.U32((uint)litSlots); foreach (var s in data.Slots) if (s.Lit) lite.U32((uint)s.Index);
                lite.U32((uint)data.Lights.Count);
                foreach (var l in data.Lights)
                {
                    lite.Str(l.Name, strings); lite.U32((uint)l.Bone.Index); lite.U8((byte)l.Kind); lite.Color(l.Color);
                    lite.F32(l.X); lite.F32(l.Y); lite.F32(l.Rotation); lite.F32(l.Intensity); lite.F32(l.Radius); lite.F32(l.Falloff);
                    lite.F32(l.Cone); lite.F32(l.Softness); lite.F32(l.Height);
                }
            }


            var strs = new Out();
            strs.U32((uint)strings.List.Count);
            foreach (var s in strings.List)
            {
                var b = Encoding.UTF8.GetBytes(s ?? "");
                if (b.Length > ushort.MaxValue) throw new InvalidDataException("a name is too long");
                strs.U16((ushort)b.Length); strs.Bytes(b);
            }

            // a section of its own, so that readers from before it read the file (without the glow)
            Out? glow = null;
            int glowing = 0;
            foreach (var s in data.Slots) if (s.Glow > 0) glowing++;
            if (glowing > 0)
            {
                glow = new Out();
                glow.U32((uint)glowing);
                foreach (var s in data.Slots) if (s.Glow > 0) { glow.U32((uint)s.Index); glow.F32(s.Glow); glow.F32(s.GlowRadius); }
            }

            var file = new Out();
            file.Bytes(Magic);
            file.U16(FormatVersion); file.U16(1);
            uint sections = 2u + (glow == null ? 0u : 1u) + (lite == null ? 0u : 1u);
            file.U32(sections);
            uint headerEnd = 4 + 2 + 2 + 4 + sections * 12;
            file.U32(TagStrings); file.U32(headerEnd); file.U32((uint)strs.Length);
            file.U32(TagSkeleton); file.U32(headerEnd + (uint)strs.Length); file.U32((uint)skel.Length);
            uint at = headerEnd + (uint)strs.Length + (uint)skel.Length;
            if (glow != null) { file.U32(TagGlow); file.U32(at); file.U32((uint)glow.Length); at += (uint)glow.Length; }
            if (lite != null) { file.U32(TagLights); file.U32(at); file.U32((uint)lite.Length); }
            file.Bytes(strs.Span); file.Bytes(skel.Span);
            if (glow != null) file.Bytes(glow.Span);
            if (lite != null) file.Bytes(lite.Span);
            return file.ToArray();
        }

        static void WriteSkeleton(Out o, SkeletonData d, StringTable st)
        {
            o.Str(d.Name, st); o.F32(d.Fps);
            var owners = new Dictionary<Attachment, (int skin, int slot, string name)>(ReferenceEqualityComparer.Instance);
            for (int si = 0; si < d.Skins.Count; si++)
                foreach (var (slot, name, a) in d.Skins[si].Entries()) owners.TryAdd(a, (si, slot, name));

            o.U32((uint)d.Bones.Count);
            foreach (var b in d.Bones)
            {
                o.Str(b.Name, st); o.I32(b.Parent?.Index ?? -1);
                o.F32(b.Length); o.F32(b.X); o.F32(b.Y); o.F32(b.Rotation); o.F32(b.ScaleX); o.F32(b.ScaleY); o.F32(b.ShearX); o.F32(b.ShearY);
                o.U8((byte)((b.InheritTranslation ? 1 : 0) | (b.InheritRotation ? 2 : 0) | (b.InheritScale ? 4 : 0) | (b.InheritReflection ? 8 : 0) | (b.SkinRequired ? 16 : 0)));
            }

            o.U32((uint)d.Slots.Count);
            foreach (var s in d.Slots)
            {
                o.Str(s.Name, st); o.U32((uint)s.Bone.Index); o.Color(s.Color);
                o.U8(s.DarkColor.HasValue ? (byte)1 : (byte)0);
                if (s.DarkColor is Rgba dk) o.Color(dk);
                o.Str(s.AttachmentName, st); o.U8((byte)s.Blend);
            }

            o.U32((uint)d.Skins.Count);
            foreach (var skin in d.Skins)
            {
                o.Str(skin.Name, st);
                var entries = new List<(int slot, string name, Attachment a)>(skin.Entries());
                entries.Sort((x, y) => x.slot != y.slot ? x.slot.CompareTo(y.slot) : string.CompareOrdinal(x.name, y.name));
                o.U32((uint)entries.Count);
                foreach (var (slot, name, a) in entries)
                {
                    o.U32((uint)slot); o.Str(name, st);
                    switch (a)
                    {
                        case RegionAttachment r:
                            o.U8(0); o.Str(r.Name, st); o.Str(r.Path, st);
                            o.F32(r.X); o.F32(r.Y); o.F32(r.Rotation); o.F32(r.ScaleX); o.F32(r.ScaleY); o.F32(r.Width); o.F32(r.Height);
                            o.Color(r.Color);
                            WriteSeq(o, r.Sequence);
                            break;
                        case HitShapeAttachment hs when hs.Kind != HitShapeKind.Polygon:
                            o.U8(hs.Kind == HitShapeKind.Ellipse ? (byte)10 : (byte)9); o.Str(hs.Name, st);
                            o.F32(hs.X); o.F32(hs.Y); o.F32(hs.Width); o.F32(hs.Height); o.F32(hs.Rotation); o.Color(hs.EditorColor);
                            break;
                        case PolygonAttachment poly:
                            o.U8(poly switch { ClipAttachment { Inverse: true } => (byte)11, ClipAttachment => (byte)4, PathAttachment pa => pa.Closed ? (byte)7 : (byte)6, _ => (byte)3 }); o.Str(poly.Name, st);
                            o.I32(poly is ClipAttachment { EndSlot: not null } ca ? ca.EndSlot.Index : -1);
                            o.U32((uint)poly.VertexCount);
                            o.U8(poly.Bones == null ? (byte)0 : (byte)1);
                            if (poly.Bones != null) { o.U32((uint)poly.Bones.Length); foreach (var b in poly.Bones) o.U32((uint)b); }
                            o.U32((uint)poly.Vertices.Length); foreach (var v in poly.Vertices) o.F32(v);
                            o.Color(poly.EditorColor);
                            break;
                        case ShapeAttachment sh:
                            o.U8(13); o.Str(sh.Name, st); WriteShape(o, sh);
                            break;
                        case TextAttachment tx:
                            o.U8(14); o.Str(tx.Name, st); WriteText(o, tx, st);
                            break;
                        case PointAttachment pt:
                            o.U8(5); o.Str(pt.Name, st); o.F32(pt.X); o.F32(pt.Y); o.F32(pt.Rotation);
                            break;
                        case EffectAttachment fx:
                            // the values' count first: a reader skips settings added after it was written, and takes defaults for missing ones
                            o.U8(16); o.Str(fx.Name, st); o.U8((byte)fx.Kind); o.F32(fx.X); o.F32(fx.Y); o.F32(fx.Rotation); o.Str(fx.Target, st);
                            o.U32((uint)fx.Values.Length); foreach (var v in fx.Values) o.F32(v);
                            break;
                        case ParticleEffectAttachment pe:
                            o.U8(15); o.Str(pe.Name, st); o.Str(pe.Effect, st);
                            o.F32(pe.X); o.F32(pe.Y); o.F32(pe.Rotation); o.F32(pe.Scale); o.F32(pe.Speed);
                            o.U8((byte)((pe.Loop ? 1 : 0) | (pe.ZForward ? 2 : 0))); o.Color(pe.Color);
                            break;
                        case NestedSkeletonAttachment ns:
                        {
                            // Type 12 adds the machine, model and repeat step; files without them keep type 8.
                            bool more = ns.Machine != null || ns.Model != null || ns.StepX != 0 || ns.StepY != 0;
                            o.U8(more ? (byte)12 : (byte)8); o.Str(ns.Name, st); o.Str(ns.Skeleton, st); o.Str(ns.Animation, st); o.Str(ns.Skin, st); o.U8(ns.Loop ? (byte)1 : (byte)0);
                            o.F32(ns.X); o.F32(ns.Y); o.F32(ns.Rotation); o.F32(ns.ScaleX); o.F32(ns.ScaleY);
                            if (more) { o.Str(ns.Machine, st); o.Str(ns.Model, st); o.F32(ns.StepX); o.F32(ns.StepY); }
                            break;
                        }
                        case MeshAttachment m when m.ParentMesh != null:
                        {
                            o.U8(2); o.Str(m.Name, st); o.Str(m.Path, st); o.Color(m.Color); o.U8(m.InheritDeform ? (byte)1 : (byte)0);
                            var (ps, pl, pn) = owners[m.ParentMesh];
                            o.U32((uint)ps); o.U32((uint)pl); o.Str(pn, st);
                            WriteSeq(o, m.Sequence);
                            break;
                        }
                        case MeshAttachment m:
                            o.U8(1); o.Str(m.Name, st); o.Str(m.Path, st); o.Color(m.Color); o.F32(m.Width); o.F32(m.Height);
                            o.U32((uint)m.VertexCount); o.U32((uint)m.HullLength);
                            foreach (var v in m.RegionUvs) o.F32(v);
                            o.U32((uint)m.Triangles.Length); foreach (var t in m.Triangles) o.U16(t);
                            o.U8(m.Bones == null ? (byte)0 : (byte)1);
                            if (m.Bones == null) foreach (var v in m.Vertices) o.F32(v);
                            else
                            {
                                o.U32((uint)m.Bones.Length); foreach (var b in m.Bones) o.U32((uint)b);
                                o.U32((uint)m.Vertices.Length); foreach (var v in m.Vertices) o.F32(v);
                            }
                            o.U32((uint)(m.Edges?.Length ?? 0)); if (m.Edges != null) foreach (var e in m.Edges) o.U32((uint)e);
                            WriteSeq(o, m.Sequence);
                            break;
                        default:
                            throw new NotSupportedException("cannot write attachment type " + a.GetType().Name);
                    }
                }
            }
            o.I32(d.DefaultSkin == null ? -1 : d.Skins.IndexOf(d.DefaultSkin));

            o.U32((uint)d.Events.Count);
            foreach (var e in d.Events)
            {
                o.Str(e.Name, st); o.I32(e.Int); o.F32(e.Float); o.Str(e.String, st); o.Str(e.AudioPath, st); o.F32(e.Volume); o.F32(e.Balance);
            }

            o.U32((uint)d.Constraints.Count);
            foreach (var c in d.Constraints)
            {
                o.Str(c.Name, st); o.I32(c.Order); o.U8(c.SkinRequired ? (byte)1 : (byte)0);
                switch (c)
                {
                    case IkConstraintData ik:
                        o.U8(0);
                        o.U32((uint)ik.Bones.Count); foreach (var b in ik.Bones) o.U32((uint)b.Index);
                        o.U32((uint)ik.Target.Index); o.F32(ik.Mix); o.F32(ik.Softness);
                        o.U8((byte)((ik.BendPositive ? 1 : 0) | (ik.Stretch ? 2 : 0) | (ik.Compress ? 4 : 0) | (ik.KeepVolume ? 8 : 0)));
                        o.I32(ik.Iterations); o.F32(ik.Tolerance);
                        break;
                    case TransformConstraintData tc:
                        o.U8(1);
                        o.U32((uint)tc.Source.Index);
                        o.U32((uint)tc.Bones.Count); foreach (var b in tc.Bones) o.U32((uint)b.Index);
                        o.U8((byte)((tc.LocalSource ? 1 : 0) | (tc.LocalTarget ? 2 : 0) | (tc.Additive ? 4 : 0)));
                        o.F32(tc.MixRotate); o.F32(tc.MixX); o.F32(tc.MixY); o.F32(tc.MixScaleX); o.F32(tc.MixScaleY); o.F32(tc.MixShearY);
                        o.U32((uint)tc.Maps.Count);
                        foreach (var m in tc.Maps)
                        {
                            o.U8((byte)m.From); o.U8((byte)m.To); o.F32(m.Offset); o.F32(m.Scale);
                            o.U8(m.Clamp ? (byte)1 : (byte)0); o.F32(m.Min); o.F32(m.Max);
                        }
                        break;
                    case DistanceConstraintData dc:
                        o.U8(5);
                        o.U32((uint)dc.Bone.Index); o.U32((uint)dc.Target.Index); o.U8((byte)dc.Mode); o.F32(dc.Distance); o.F32(dc.Mix);
                        break;
                    case SliderConstraintData sl:
                        o.U8(4);
                        o.U32((uint)d.Animations.IndexOf(sl.Animation)); o.F32(sl.Time); o.F32(sl.Mix);
                        o.U8((byte)((sl.Loop ? 1 : 0) | (sl.Additive ? 2 : 0) | (sl.Bone != null ? 4 : 0)));
                        if (sl.Bone != null) { o.U32((uint)sl.Bone.Index); o.U8((byte)sl.Property); o.F32(sl.Scale); o.F32(sl.Offset); }
                        break;
                    case PhysicsConstraintData ph:
                        o.U8(3);
                        o.U32((uint)ph.Bone.Index); o.U8((byte)ph.Affects);
                        o.F32(ph.Step); o.F32(ph.Inertia); o.F32(ph.Strength); o.F32(ph.Damping); o.F32(ph.Mass);
                        o.F32(ph.Wind); o.F32(ph.Gravity); o.F32(ph.Mix); o.F32(ph.Limit);
                        break;
                    case PathConstraintData pc:
                        o.U8(2);
                        o.U32((uint)pc.Bones.Count); foreach (var b in pc.Bones) o.U32((uint)b.Index);
                        o.U32((uint)pc.Target.Index);
                        o.U8((byte)pc.PositionMode); o.U8((byte)pc.SpacingMode); o.U8((byte)pc.RotateMode);
                        o.F32(pc.OffsetRotation); o.F32(pc.Position); o.F32(pc.Spacing); o.F32(pc.MixRotate); o.F32(pc.MixX); o.F32(pc.MixY);
                        break;
                    default:
                        throw new NotSupportedException("cannot write constraint type " + c.GetType().Name);
                }
            }

            o.U32((uint)d.Animations.Count);
            foreach (var a in d.Animations)
            {
                o.Str(a.Name, st); o.F32(a.Duration);
                o.U32((uint)a.Timelines.Count);
                foreach (var t in a.Timelines) WriteTimeline(o, t, d, st, owners);
            }
            // Added after the first files were written: readers take them only when present.
            o.F32(d.ReferenceScale);
            o.U32((uint)d.Skins.Count);
            foreach (var skin in d.Skins)
            {
                o.U32((uint)skin.Bones.Count); foreach (var b in skin.Bones) o.U32((uint)b.Index);
                o.U32((uint)skin.Constraints.Count); foreach (var c in skin.Constraints) o.U32((uint)d.Constraints.IndexOf(c));
            }
            o.U32((uint)d.DrawRules.Count);
            foreach (var rule in d.DrawRules)
            {
                o.U32((uint)rule.Slot.Index); o.U32((uint)rule.Target.Index);
                o.U8((byte)((rule.Above ? 1 : 0) | (rule.Active ? 2 : 0)));
            }
            o.U32((uint)d.Solos.Count);
            foreach (var so in d.Solos)
            {
                o.Str(so.Name, st); o.U32((uint)so.Slots.Count); foreach (var sl in so.Slots) o.U32((uint)sl.Index); o.I32(so.Active);
            }
            WriteStateMachines(o, d, st);
            WriteDataModels(o, d, st);
            WriteDataExtras(o, d, st);
            WriteListenerExtras(o, d);
            WriteFonts(o, d, st);
            WriteListenerKeys(o, d);
            WriteLayouts(o, d, st);
            WriteScripts(o, d, st);
        }

        static void WriteSeq(Out o, Sequence? seq)
        {
            if (seq == null) { o.U8(0); return; }
            o.U8(1); o.U32((uint)seq.Regions.Length); o.I32(seq.Start); o.I32(seq.Digits); o.I32(seq.SetupIndex);
        }

        enum TL : byte { Bone, Inherit, Color, Attachment, DrawOrder, Event, Deform, Sequence, Constraint, PhysicsReset, Nested, DrawOrderGroup, Solo, Shape, ShapePath, Text, ScriptSetting }

        static void WriteTimeline(Out o, Timeline t, SkeletonData d, StringTable st, Dictionary<Attachment, (int skin, int slot, string name)> owners)
        {
            switch (t)
            {
                case DeformTimeline df:
                {
                    o.U8((byte)TL.Deform);
                    var (sk, sl, nm) = owners[df.Attachment];
                    o.U32((uint)sk); o.U32((uint)sl); o.Str(nm, st);
                    o.U32((uint)df.KeyCount);
                    for (int k = 0; k < df.KeyCount; k++)
                    {
                        o.F32(df.Times[k]);
                        var off = df.Offsets[k];
                        o.U8(off == null ? (byte)0 : (byte)1);
                        if (off != null) foreach (var v in off) o.F32(v);
                        o.U8((byte)df.Progress.Curves[k]);
                        if (df.Progress.Curves[k] == CurveType.Bezier && k < df.KeyCount - 1)
                        {
                            df.Progress.TryGetBezier(k, 0, out var t1, out var v1, out var t2, out var v2);
                            o.F32(t1); o.F32(v1); o.F32(t2); o.F32(v2);
                        }
                    }
                    break;
                }
                case ShapeTimeline sh:
                {
                    o.U8((byte)TL.Shape);
                    var (sk, sl, nm) = owners[sh.Attachment];
                    o.U32((uint)sk); o.U32((uint)sl); o.Str(nm, st);
                    o.U8((byte)sh.Property); o.U32((uint)sh.Index);
                    WriteCurveKeys(o, sh, st);
                    break;
                }
                case TextTimeline tt:
                {
                    o.U8((byte)TL.Text);
                    var (sk, sl, nm) = owners[tt.Attachment];
                    o.U32((uint)sk); o.U32((uint)sl); o.Str(nm, st);
                    o.U8((byte)tt.Property); o.U32((uint)tt.Modifier);
                    WriteCurveKeys(o, tt, st);
                    break;
                }
                case ScriptSettingTimeline sst:
                    o.U8((byte)TL.ScriptSetting); o.Str(sst.Script, st); o.Str(sst.Setting, st); o.U8((byte)sst.Channels);
                    WriteCurveKeys(o, sst, st);
                    break;
                case ShapePathTimeline sp:
                {
                    o.U8((byte)TL.ShapePath);
                    var (sk, sl, nm) = owners[sp.Attachment];
                    o.U32((uint)sk); o.U32((uint)sl); o.Str(nm, st);
                    o.U32((uint)sp.KeyCount);
                    for (int k = 0; k < sp.KeyCount; k++)
                    {
                        o.F32(sp.Times[k]);
                        var off = sp.Offsets[k];
                        o.U8(off == null ? (byte)0 : (byte)1);
                        if (off != null) foreach (var v in off) o.F32(v);
                        o.U8((byte)sp.Progress.Curves[k]);
                        if (sp.Progress.Curves[k] == CurveType.Bezier && k < sp.KeyCount - 1)
                        {
                            sp.Progress.TryGetBezier(k, 0, out var t1, out var v1, out var t2, out var v2);
                            o.F32(t1); o.F32(v1); o.F32(t2); o.F32(v2);
                        }
                    }
                    break;
                }
                case SequenceTimeline sq:
                {
                    o.U8((byte)TL.Sequence);
                    var (sk, sl, nm) = owners[sq.Attachment];
                    o.U32((uint)sk); o.U32((uint)sl); o.Str(nm, st);
                    o.U32((uint)sq.KeyCount);
                    for (int k = 0; k < sq.KeyCount; k++) { o.F32(sq.Times[k]); o.U8((byte)sq.Modes[k]); o.I32(sq.Indices[k]); o.F32(sq.Delays[k]); }
                    break;
                }
                case BoneTimeline bt: o.U8((byte)TL.Bone); o.U32((uint)bt.BoneIndex); o.U8((byte)bt.Property); WriteCurveKeys(o, bt, st); break;
                case ConstraintTimeline cv: o.U8((byte)TL.Constraint); o.U32((uint)cv.ConstraintIndex); o.U8((byte)cv.Value); WriteCurveKeys(o, cv, st); break;
                case DrawOrderGroupTimeline gt:
                    o.U8((byte)TL.DrawOrderGroup); o.U32((uint)gt.Group.Length); foreach (int i in gt.Group) o.U32((uint)i);
                    o.U32((uint)gt.KeyCount);
                    for (int k = 0; k < gt.KeyCount; k++)
                    {
                        o.F32(gt.Times[k]); var order = gt.Orders[k];
                        o.U8(order == null ? (byte)0 : (byte)1);
                        if (order != null) foreach (int i in order) o.U32((uint)i);
                    }
                    break;
                case SoloTimeline sot:
                    o.U8((byte)TL.Solo); o.U32((uint)sot.SoloIndex); o.U32((uint)sot.KeyCount);
                    for (int k = 0; k < sot.KeyCount; k++) { o.F32(sot.Times[k]); o.I32(sot.Values[k]); }
                    break;
                case NestedTimeline nt:
                    o.U8((byte)TL.Nested); o.U32((uint)nt.SlotIndex); o.U32((uint)nt.KeyCount);
                    for (int k = 0; k < nt.KeyCount; k++)
                    {
                        var key = nt.Keys[k];
                        o.F32(nt.Times[k]); o.U8((byte)key.Action); o.Str(key.Animation, st); o.U8(key.Loop ? (byte)1 : (byte)0); o.F32(key.Time);
                    }
                    break;
                case PhysicsResetTimeline pr:
                    o.U8((byte)TL.PhysicsReset); o.I32(pr.ConstraintIndex); o.U32((uint)pr.KeyCount);
                    foreach (var t2 in pr.Times) o.F32(t2);
                    break;
                case SlotColorTimeline ct: o.U8((byte)TL.Color); o.U32((uint)ct.SlotIndex); o.U8((byte)ct.Kind); WriteCurveKeys(o, ct, st); break;
                case InheritTimeline it:
                    o.U8((byte)TL.Inherit); o.U32((uint)it.BoneIndex); o.U32((uint)it.KeyCount);
                    for (int k = 0; k < it.KeyCount; k++) { o.F32(it.Times[k]); o.U8(it.Flags[k]); }
                    break;
                case AttachmentTimeline at:
                    o.U8((byte)TL.Attachment); o.U32((uint)at.SlotIndex); o.U32((uint)at.KeyCount);
                    for (int k = 0; k < at.KeyCount; k++) { o.F32(at.Times[k]); o.Str(at.Names[k], st); }
                    break;
                case DrawOrderTimeline dt:
                    o.U8((byte)TL.DrawOrder); o.U32((uint)dt.KeyCount);
                    for (int k = 0; k < dt.KeyCount; k++)
                    {
                        o.F32(dt.Times[k]);
                        var order = dt.Orders[k];
                        o.U8(order == null ? (byte)0 : (byte)1);
                        if (order != null) foreach (int i in order) o.U32((uint)i);
                    }
                    break;
                case EventTimeline et:
                    o.U8((byte)TL.Event); o.U32((uint)et.KeyCount);
                    foreach (var e in et.Events)
                    {
                        o.F32(e.Time); o.U32((uint)d.Events.IndexOf(e.Data));
                        o.I32(e.Int); o.F32(e.Float); o.Str(e.String, st); o.F32(e.Volume); o.F32(e.Balance);
                    }
                    break;
                default:
                    throw new NotSupportedException("cannot write timeline type " + t.GetType().Name);
            }
        }

        static void WriteCurveKeys(Out o, CurveTimeline t, StringTable st)
        {
            o.U32((uint)t.KeyCount);
            for (int k = 0; k < t.KeyCount; k++)
            {
                o.F32(t.Times[k]);
                for (int c = 0; c < t.Channels; c++) o.F32(t.Values[k * t.Channels + c]);
                o.U8((byte)t.Curves[k]);
                if (t.Curves[k] == CurveType.Script) o.Str(t.ScriptCurveName(k) ?? "", st);
                if (t.Curves[k] == CurveType.Bezier && k < t.KeyCount - 1)
                {
                    for (int c = 0; c < t.Channels; c++)
                    {
                        if (t.TryGetBezier(k, c, out var t1, out var v1, out var t2, out var v2)) { o.U8(1); o.F32(t1); o.F32(v1); o.F32(t2); o.F32(v2); }
                        else o.U8(0);
                    }
                }
            }
        }

        // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

        public static SkeletonData Read(ReadOnlySpan<byte> bytes, TexturePages? pages = null, ReadOptions? options = null)
        {
            if (bytes.Length < 12 || !bytes[..4].SequenceEqual(Magic)) throw new InvalidDataException("not a skeleton game data file");
            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
            ushort minReader = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
            if (minReader > FormatVersion)
                throw new InvalidDataException($"this skeleton file needs reader version {minReader}; this runtime reads version {FormatVersion}");
            _ = version;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
            if (count > 64 || 12 + count * 12 > bytes.Length) throw new InvalidDataException("damaged section table");

            ReadOnlySpan<byte> strs = default, skel = default, glowSection = default, liteSection = default;
            for (int i = 0; i < count; i++)
            {
                var e = bytes.Slice(12 + i * 12, 12);
                uint tag = BinaryPrimitives.ReadUInt32LittleEndian(e);
                uint off = BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
                uint len = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]);
                if ((ulong)off + len > (ulong)bytes.Length) throw new InvalidDataException("damaged section table");
                if (tag == TagStrings) strs = bytes.Slice((int)off, (int)len);
                else if (tag == TagSkeleton) skel = bytes.Slice((int)off, (int)len);
                else if (tag == TagGlow) glowSection = bytes.Slice((int)off, (int)len);
                else if (tag == TagLights) liteSection = bytes.Slice((int)off, (int)len);
            }
            if (skel.IsEmpty) throw new InvalidDataException("no skeleton section");

            var si = new In(strs);
            uint ns = si.U32();
            if (ns > (uint)strs.Length) throw new InvalidDataException("damaged string table");
            var strings = new string?[ns];
            for (int i = 0; i < ns; i++) { int n = si.U16(); strings[i] = i == 0 ? null : Encoding.UTF8.GetString(si.Bytes(n)); }

            var r = new In(skel) { Strings = strings };
            var d = new SkeletonData { Name = r.Str() ?? "", Fps = r.F32() };

            uint nb = r.Count();
            for (int i = 0; i < nb; i++)
            {
                string name = r.Str() ?? throw new InvalidDataException("a bone has no name");
                int parent = r.I32();
                if (parent >= i) throw new InvalidDataException($"bone '{name}' is listed before its parent");
                var b = new BoneData(i, name, parent < 0 ? null : d.Bones[parent])
                {
                    Length = r.F32(), X = r.F32(), Y = r.F32(), Rotation = r.F32(), ScaleX = r.F32(), ScaleY = r.F32(), ShearX = r.F32(), ShearY = r.F32(),
                };
                byte f = r.U8();
                b.InheritTranslation = (f & 1) != 0; b.InheritRotation = (f & 2) != 0; b.InheritScale = (f & 4) != 0; b.InheritReflection = (f & 8) != 0;
                b.SkinRequired = (f & 16) != 0;
                d.Bones.Add(b);
            }

            uint nsl = r.Count();
            for (int i = 0; i < nsl; i++)
            {
                string name = r.Str() ?? throw new InvalidDataException("a slot has no name");
                var s = new SlotData(i, name, d.Bones[r.Index(d.Bones.Count)]) { Color = r.Color() };
                if (r.U8() != 0) s.DarkColor = r.Color();
                s.AttachmentName = r.Str();
                byte blend = r.U8();
                if (blend > (byte)SlotBlend.Luminosity) throw new InvalidDataException("unknown blend mode");
                s.Blend = (SlotBlend)blend;
                d.Slots.Add(s);
            }

            var pendingLinks = new List<(MeshAttachment mesh, int skin, int slot, string name)>();
            uint nk = r.Count();
            for (int i = 0; i < nk; i++)
            {
                var skin = new SkinData(r.Str() ?? "");
                uint ne = r.Count();
                for (int k = 0; k < ne; k++)
                {
                    int slot = r.Index(d.Slots.Count);
                    string placeholder = r.Str() ?? "";
                    byte type = r.U8();
                    Attachment result;
                    if (type == 0)
                    {
                        var att = new RegionAttachment(r.Str() ?? placeholder)
                        {
                            Path = r.Str() ?? placeholder,
                            X = r.F32(), Y = r.F32(), Rotation = r.F32(), ScaleX = r.F32(), ScaleY = r.F32(), Width = r.F32(), Height = r.F32(),
                            Color = r.Color(),
                        };
                        att.Sequence = ReadSeq(ref r, att.Path, pages);
                        att.Region = pages?.Find(att.Path) ?? att.Sequence?.Regions[att.Sequence.SetupIndex];
                        att.UpdateGeometry();
                        result = att;
                    }
                    else if (type == 1)
                    {
                        var m = new MeshAttachment(r.Str() ?? placeholder) { Path = r.Str() ?? placeholder, Color = r.Color(), Width = r.F32(), Height = r.F32() };
                        m.VertexCount = (int)r.Count(); m.HullLength = (int)r.U32();
                        m.RegionUvs = new float[m.VertexCount * 2];
                        for (int q = 0; q < m.RegionUvs.Length; q++) m.RegionUvs[q] = r.F32();
                        m.Triangles = new ushort[r.Count()];
                        for (int q = 0; q < m.Triangles.Length; q++)
                        {
                            m.Triangles[q] = r.U16();
                            if (m.Triangles[q] >= m.VertexCount) throw new InvalidDataException("damaged triangle index");
                        }
                        if (r.U8() == 0)
                        {
                            m.Vertices = new float[m.VertexCount * 2];
                            for (int q = 0; q < m.Vertices.Length; q++) m.Vertices[q] = r.F32();
                        }
                        else
                        {
                            m.Bones = new int[r.Count()];
                            for (int q = 0; q < m.Bones.Length; q++) m.Bones[q] = (int)r.U32();
                            m.Vertices = new float[r.Count()];
                            for (int q = 0; q < m.Vertices.Length; q++) m.Vertices[q] = r.F32();
                            ValidateWeights(m, d.Bones.Count);
                        }
                        uint ne2 = r.Count();
                        if (ne2 > 0) { m.Edges = new int[ne2]; for (int q = 0; q < ne2; q++) m.Edges[q] = (int)r.U32(); }
                        m.Sequence = ReadSeq(ref r, m.Path, pages);
                        m.Region = pages?.Find(m.Path) ?? m.Sequence?.Regions[m.Sequence.SetupIndex];
                        m.UpdateUvs();
                        result = m;
                    }
                    else if (type == 2)
                    {
                        var m = new MeshAttachment(r.Str() ?? placeholder) { Path = r.Str() ?? placeholder, Color = r.Color(), InheritDeform = r.U8() != 0 };
                        int ps = (int)r.U32(), pl = (int)r.U32();
                        string pn = r.Str() ?? "";
                        m.Sequence = ReadSeq(ref r, m.Path, pages);
                        m.Region = pages?.Find(m.Path) ?? m.Sequence?.Regions[m.Sequence.SetupIndex];
                        pendingLinks.Add((m, ps, pl, pn));
                        result = m;
                    }
                    else if (type == 3 || type == 4 || type == 6 || type == 7 || type == 11)
                    {
                        string an = r.Str() ?? placeholder;
                        int end = r.I32();
                        PolygonAttachment poly = type switch
                        {
                            4 or 11 => new ClipAttachment(an) { Inverse = type == 11, EndSlot = end < 0 ? null : end < d.Slots.Count ? d.Slots[end] : throw new InvalidDataException("damaged clip end") },
                            6 or 7 => new PathAttachment(an) { Closed = type == 7 },
                            _ => new HitShapeAttachment(an),
                        };
                        poly.VertexCount = (int)r.Count();
                        if (r.U8() != 0) { poly.Bones = new int[r.Count()]; for (int q = 0; q < poly.Bones.Length; q++) poly.Bones[q] = (int)r.U32(); }
                        poly.Vertices = new float[r.Count()];
                        for (int q = 0; q < poly.Vertices.Length; q++) poly.Vertices[q] = r.F32();
                        poly.EditorColor = r.Color();
                        if (poly.Bones == null ? poly.Vertices.Length != poly.VertexCount * 2 : !ValidPolygonWeights(poly, d.Bones.Count))
                            throw new InvalidDataException("damaged polygon");
                        result = poly;
                    }
                    else if (type == 13)
                    {
                        var shape = ReadShape(ref r, r.Str() ?? placeholder);
                        foreach (var c in shape.Contours) if (!c.ValidWeights(d.Bones.Count)) throw new InvalidDataException("damaged shape weights");
                        result = shape;
                    }
                    else if (type == 14)
                        result = ReadText(ref r, r.Str() ?? placeholder);
                    else if (type == 5)
                        result = new PointAttachment(r.Str() ?? placeholder) { X = r.F32(), Y = r.F32(), Rotation = r.F32() };
                    else if (type == 16)
                    {
                        string fname = r.Str() ?? placeholder;
                        int kind = r.U8();
                        if (kind > (int)EffectKind.Trail) throw new InvalidDataException("damaged effect kind");
                        var fx = new EffectAttachment(fname, (EffectKind)kind) { X = r.F32(), Y = r.F32(), Rotation = r.F32() };
                        fx.Target = r.Str() ?? "";
                        uint valueCount = r.U32();
                        if (valueCount > 4096) throw new InvalidDataException("damaged effect values");
                        for (uint vi = 0; vi < valueCount; vi++) { float v = r.F32(); if (vi < fx.Values.Length) fx.Values[vi] = v; }
                        result = fx;
                    }
                    else if (type == 15)
                    {
                        var pe = new ParticleEffectAttachment(r.Str() ?? placeholder)
                        {
                            Effect = r.Str() ?? "", X = r.F32(), Y = r.F32(), Rotation = r.F32(), Scale = r.F32(), Speed = r.F32(),
                        };
                        int flags = r.U8();
                        pe.Loop = (flags & 1) != 0; pe.ZForward = (flags & 2) != 0;
                        pe.Color = r.Color();
                        result = pe;
                    }
                    else if (type is 9 or 10)
                    {
                        var hs = new HitShapeAttachment(r.Str() ?? placeholder);
                        float hx = r.F32(), hy = r.F32(), hw = r.F32(), hh = r.F32(), hr = r.F32();
                        hs.SetShape(type == 10 ? HitShapeKind.Ellipse : HitShapeKind.Rectangle, hx, hy, hw, hh, hr);
                        hs.EditorColor = r.Color();
                        result = hs;
                    }
                    else if (type is 8 or 12)
                    {
                        var nest = new NestedSkeletonAttachment(r.Str() ?? placeholder);
                        nest.Skeleton = r.Str() ?? nest.Name; nest.Animation = r.Str(); nest.Skin = r.Str(); nest.Loop = r.U8() != 0;
                        nest.X = r.F32(); nest.Y = r.F32(); nest.Rotation = r.F32(); nest.ScaleX = r.F32(); nest.ScaleY = r.F32();
                        if (type == 12) { nest.Machine = r.Str(); nest.Model = r.Str(); nest.StepX = r.F32(); nest.StepY = r.F32(); }
                        result = nest;
                    }
                    else throw new InvalidDataException("unknown attachment type " + type);
                    skin.Set(slot, placeholder, result);
                }
                d.Skins.Add(skin);
            }
            foreach (var (mesh, ps, pl, pn) in pendingLinks)
            {
                if (ps >= d.Skins.Count || pl >= d.Slots.Count || d.Skins[ps].Get(pl, pn) is not MeshAttachment parent || parent.ParentMesh != null)
                    throw new InvalidDataException("damaged linked mesh");
                mesh.LinkTo(parent);
                mesh.UpdateUvs();
            }
            int def = r.I32();
            if (def >= d.Skins.Count) throw new InvalidDataException("damaged default skin index");
            if (def >= 0) d.DefaultSkin = d.Skins[def];

            uint nev = r.Count();
            for (int i = 0; i < nev; i++)
                d.Events.Add(new EventData(r.Str() ?? "") { Int = r.I32(), Float = r.F32(), String = r.Str(), AudioPath = r.Str(), Volume = r.F32(), Balance = r.F32() });

            uint nc = r.Count();
            for (int i = 0; i < nc; i++)
            {
                string cname = r.Str() ?? ""; int order = r.I32(); bool skinReq = r.U8() != 0;
                byte type = r.U8();
                ConstraintData c;
                if (type == 0)
                {
                    var ik = new IkConstraintData(cname);
                    uint nb2 = r.Count();
                    if (nb2 == 0) throw new InvalidDataException("IK without bones");
                    for (int k = 0; k < nb2; k++) ik.Bones.Add(d.Bones[r.Index(d.Bones.Count)]);
                    ik.Target = d.Bones[r.Index(d.Bones.Count)]; ik.Mix = r.F32(); ik.Softness = r.F32();
                    byte f = r.U8();
                    ik.BendPositive = (f & 1) != 0; ik.Stretch = (f & 2) != 0; ik.Compress = (f & 4) != 0; ik.KeepVolume = (f & 8) != 0;
                    ik.Iterations = r.I32(); ik.Tolerance = r.F32();
                    c = ik;
                }
                else if (type == 1)
                {
                    var tc = new TransformConstraintData(cname) { Source = d.Bones[r.Index(d.Bones.Count)] };
                    uint nb2 = r.Count();
                    for (int k = 0; k < nb2; k++) tc.Bones.Add(d.Bones[r.Index(d.Bones.Count)]);
                    byte f = r.U8();
                    tc.LocalSource = (f & 1) != 0; tc.LocalTarget = (f & 2) != 0; tc.Additive = (f & 4) != 0;
                    tc.MixRotate = r.F32(); tc.MixX = r.F32(); tc.MixY = r.F32(); tc.MixScaleX = r.F32(); tc.MixScaleY = r.F32(); tc.MixShearY = r.F32();
                    uint nm = r.Count();
                    for (int k = 0; k < nm; k++)
                    {
                        byte from = r.U8(), to = r.U8();
                        if (from > (byte)TransformProperty.ShearY || to > (byte)TransformProperty.ShearY) throw new InvalidDataException("damaged transform map");
                        tc.Maps.Add(new PropertyMap { From = (TransformProperty)from, To = (TransformProperty)to, Offset = r.F32(), Scale = r.F32(), Clamp = r.U8() != 0, Min = r.F32(), Max = r.F32() });
                    }
                    c = tc;
                }
                else if (type == 2)
                {
                    var pc = new PathConstraintData(cname);
                    uint nb2 = r.Count();
                    for (int k = 0; k < nb2; k++) pc.Bones.Add(d.Bones[r.Index(d.Bones.Count)]);
                    pc.Target = d.Slots[r.Index(d.Slots.Count)];
                    byte pm = r.U8(), sm = r.U8(), rm = r.U8();
                    if (pm > 1 || sm > 2 || rm > 2) throw new InvalidDataException("damaged path constraint");
                    pc.PositionMode = (PathPositionMode)pm; pc.SpacingMode = (PathSpacingMode)sm; pc.RotateMode = (PathRotateMode)rm;
                    pc.OffsetRotation = r.F32(); pc.Position = r.F32(); pc.Spacing = r.F32(); pc.MixRotate = r.F32(); pc.MixX = r.F32(); pc.MixY = r.F32();
                    c = pc;
                }
                else if (type == 3)
                {
                    var ph = new PhysicsConstraintData(cname) { Bone = d.Bones[r.Index(d.Bones.Count)] };
                    byte af = r.U8();
                    if (af > 31) throw new InvalidDataException("damaged physics constraint");
                    ph.Affects = (PhysicsAffects)af;
                    ph.Step = r.F32(); ph.Inertia = r.F32(); ph.Strength = r.F32(); ph.Damping = r.F32(); ph.Mass = r.F32();
                    ph.Wind = r.F32(); ph.Gravity = r.F32(); ph.Mix = r.F32(); ph.Limit = r.F32();
                    c = ph;
                }
                else if (type == 5)
                {
                    var dc = new DistanceConstraintData(cname) { Bone = d.Bones[r.Index(d.Bones.Count)], Target = d.Bones[r.Index(d.Bones.Count)] };
                    byte m = r.U8();
                    if (m > (byte)DistanceMode.Exact) throw new InvalidDataException("damaged distance constraint");
                    dc.Mode = (DistanceMode)m; dc.Distance = r.F32(); dc.Mix = r.F32();
                    c = dc;
                }
                else if (type == 4)
                {
                    var sl = new SliderConstraintData(cname) { PendingIndex = (int)r.U32(), Time = r.F32(), Mix = r.F32() };
                    byte f = r.U8();
                    sl.Loop = (f & 1) != 0; sl.Additive = (f & 2) != 0;
                    if ((f & 4) != 0)
                    {
                        sl.Bone = d.Bones[r.Index(d.Bones.Count)];
                        byte p = r.U8();
                        if (p > (byte)SliderSource.ScaleY) throw new InvalidDataException("damaged slider");
                        sl.Property = (SliderSource)p; sl.Scale = r.F32(); sl.Offset = r.F32();
                    }
                    c = sl;
                }
                else throw new InvalidDataException("unknown constraint type " + type);
                c.Order = order; c.SkinRequired = skinReq;
                d.Constraints.Add(c);
            }

            uint na = r.Count();
            for (int i = 0; i < na; i++)
            {
                var a = new AnimationData(r.Str() ?? "");
                float duration = r.F32();
                uint nt = r.Count();
                for (int t = 0; t < nt; t++) a.Timelines.Add(ReadTimeline(ref r, d));
                a.Seal();
                a.Duration = MathF.Max(a.Duration, duration);
                d.Animations.Add(a);
            }
            if (r.Left >= 4) d.ReferenceScale = r.F32();
            if (r.Left >= 4)
            {
                uint nsk = r.Count();
                if (nsk != d.Skins.Count) throw new InvalidDataException("damaged skin lists");
                foreach (var skin in d.Skins)
                {
                    uint nbs = r.Count(); for (int k = 0; k < nbs; k++) skin.Bones.Add(d.Bones[r.Index(d.Bones.Count)]);
                    uint ncs = r.Count(); for (int k = 0; k < ncs; k++) skin.Constraints.Add(d.Constraints[r.Index(d.Constraints.Count)]);
                }
            }
            if (r.Left >= 4)
            {
                uint nr = r.Count();
                for (int k = 0; k < nr; k++)
                {
                    var rule = new DrawRule { Slot = d.Slots[r.Index(d.Slots.Count)], Target = d.Slots[r.Index(d.Slots.Count)] };
                    byte f = r.U8();
                    rule.Above = (f & 1) != 0; rule.Active = (f & 2) != 0;
                    d.DrawRules.Add(rule);
                }
                uint nso = r.Count();
                for (int k = 0; k < nso; k++)
                {
                    var so = new SoloData(r.Str() ?? "solo");
                    uint nm = r.Count();
                    for (int q = 0; q < nm; q++) so.Slots.Add(d.Slots[r.Index(d.Slots.Count)]);
                    so.Active = r.I32();
                    d.Solos.Add(so);
                }
            }
            if (r.Left >= 4) ReadStateMachines(ref r, d);
            if (r.Left >= 4) ReadDataModels(ref r, d);
            if (r.Left >= 4) ReadDataExtras(ref r, d);
            if (r.Left >= 4) ReadListenerExtras(ref r, d);
            if (r.Left >= 4) ReadFonts(ref r, d);
            if (r.Left >= 4) ReadListenerKeys(ref r, d);
            if (r.Left >= 4) ReadLayouts(ref r, d);
            if (r.Left >= 4) ReadScripts(ref r, d);
            RigJson.ResolveScriptCurves(d);
            foreach (var a in d.Animations)
                foreach (var t in a.Timelines)
                    if (t is SoloTimeline sol && (sol.SoloIndex < 0 || sol.SoloIndex >= d.Solos.Count)) throw new InvalidDataException("damaged solo key");
            foreach (var c in d.Constraints)
                if (c is SliderConstraintData sl)
                {
                    if (sl.PendingIndex < 0 || sl.PendingIndex >= d.Animations.Count) throw new InvalidDataException("damaged slider animation");
                    sl.Animation = d.Animations[sl.PendingIndex];
                }
            if (!liteSection.IsEmpty)
            {
                var g = new In(liteSection) { Strings = strings };
                d.Ambient = g.Color();
                uint lit = g.U32();
                if (lit > (uint)d.Slots.Count) throw new InvalidDataException("damaged lights section");
                for (uint i = 0; i < lit; i++) { int si2 = (int)g.U32(); if (si2 < 0 || si2 >= d.Slots.Count) throw new InvalidDataException("damaged lights section"); d.Slots[si2].Lit = true; }
                uint nl = g.U32();
                if (nl > 4096) throw new InvalidDataException("damaged lights section");
                for (uint i = 0; i < nl; i++)
                {
                    string lname = g.Str() ?? "light";
                    int bi = (int)g.U32();
                    if (bi < 0 || bi >= d.Bones.Count) throw new InvalidDataException("damaged lights section");
                    var l = new LightData(lname, d.Bones[bi]) { Kind = g.U8() == 1 ? LightKind.Spot : LightKind.Point, Color = g.Color() };
                    l.X = g.F32(); l.Y = g.F32(); l.Rotation = g.F32(); l.Intensity = g.F32(); l.Radius = g.F32(); l.Falloff = g.F32();
                    l.Cone = g.F32(); l.Softness = g.F32(); l.Height = g.F32();
                    d.Lights.Add(l);
                }
            }
            if (!glowSection.IsEmpty)
            {
                var g = new In(glowSection);
                uint n = g.U32();
                if (n > (uint)d.Slots.Count) throw new InvalidDataException("damaged glow section");
                for (uint i = 0; i < n; i++)
                {
                    int slot = (int)g.U32();
                    if (slot < 0 || slot >= d.Slots.Count) throw new InvalidDataException("damaged glow section");
                    d.Slots[slot].Glow = MathF.Max(0, g.F32()); d.Slots[slot].GlowRadius = MathF.Max(0, g.F32());
                }
            }
            options?.Apply(d);
            return d;
        }

        static Timeline ReadTimeline(ref In r, SkeletonData d)
        {
            var kind = (TL)r.U8();
            switch (kind)
            {
                case TL.Bone:
                {
                    int bone = r.Index(d.Bones.Count);
                    byte p = r.U8();
                    if (p > (byte)BoneProperty.ShearY) throw new InvalidDataException("unknown bone property");
                    int n = r.KeyCount();
                    var t = new BoneTimeline(n, bone, (BoneProperty)p);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.Constraint:
                {
                    int ci = r.Index(d.Constraints.Count);
                    byte v = r.U8();
                    if (v > (byte)ConstraintValue.Distance || !ConstraintValues.TrySetup(d.Constraints[ci], (ConstraintValue)v, out _))
                        throw new InvalidDataException("damaged constraint timeline");
                    int n = r.KeyCount();
                    var t = new ConstraintTimeline(n, ci, (ConstraintValue)v);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.DrawOrderGroup:
                {
                    uint ng = r.Count();
                    if (ng == 0) throw new InvalidDataException("empty draw order group");
                    var group = new int[ng];
                    for (int i = 0; i < ng; i++) group[i] = r.Index(d.Slots.Count);
                    int n = r.KeyCount();
                    var t = new DrawOrderGroupTimeline(n, group);
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32();
                        int[]? order = null;
                        if (r.U8() != 0) { order = new int[ng]; for (int i = 0; i < ng; i++) order[i] = r.Index(d.Slots.Count); }
                        t.SetKey(k, time, order);
                    }
                    return t;
                }
                case TL.Solo:
                {
                    // The solo groups come later in the file (after the animations): checked once they are read.
                    int si = (int)r.U32(), n = r.KeyCount();
                    var t = new SoloTimeline(n, si);
                    for (int k = 0; k < n; k++) t.SetKey(k, r.F32(), r.I32());
                    return t;
                }
                case TL.Nested:
                {
                    int slot = r.Index(d.Slots.Count), n = r.KeyCount();
                    var t = new NestedTimeline(n, slot);
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32(); byte action = r.U8();
                        if (action > (byte)NestedAction.Seek) throw new InvalidDataException("damaged nested key");
                        t.SetKey(k, time, new NestedKey { Action = (NestedAction)action, Animation = r.Str(), Loop = r.U8() != 0, Time = r.F32() });
                    }
                    return t;
                }
                case TL.PhysicsReset:
                {
                    int ci = r.I32();
                    if (ci < -1 || ci >= d.Constraints.Count || (ci >= 0 && d.Constraints[ci] is not PhysicsConstraintData))
                        throw new InvalidDataException("damaged physics reset timeline");
                    int n = r.KeyCount();
                    var t = new PhysicsResetTimeline(n, ci);
                    for (int k = 0; k < n; k++) t.SetKey(k, r.F32());
                    return t;
                }
                case TL.Color:
                {
                    int slot = r.Index(d.Slots.Count);
                    byte k = r.U8();
                    if (k > (byte)ColorChannels.RgbDark) throw new InvalidDataException("unknown colour timeline");
                    int n = r.KeyCount();
                    var t = new SlotColorTimeline(n, slot, (ColorChannels)k);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.Inherit:
                {
                    int bone = r.Index(d.Bones.Count), n = r.KeyCount();
                    var t = new InheritTimeline(n, bone);
                    for (int k = 0; k < n; k++) { t.Times[k] = r.F32(); t.Flags[k] = r.U8(); }
                    return t;
                }
                case TL.Attachment:
                {
                    int slot = r.Index(d.Slots.Count), n = r.KeyCount();
                    var t = new AttachmentTimeline(n, slot);
                    for (int k = 0; k < n; k++) t.SetKey(k, r.F32(), r.Str());
                    return t;
                }
                case TL.DrawOrder:
                {
                    int n = r.KeyCount();
                    var t = new DrawOrderTimeline(n);
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32();
                        int[]? order = null;
                        if (r.U8() != 0)
                        {
                            order = new int[d.Slots.Count];
                            for (int i = 0; i < order.Length; i++) order[i] = r.Index(d.Slots.Count);
                        }
                        t.SetKey(k, time, order);
                    }
                    return t;
                }
                case TL.Event:
                {
                    int n = r.KeyCount();
                    var t = new EventTimeline(n);
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32();
                        var e = new AnimEvent(time, d.Events[r.Index(d.Events.Count)])
                        {
                            Int = r.I32(), Float = r.F32(), String = r.Str(), Volume = r.F32(), Balance = r.F32(),
                        };
                        t.SetKey(k, e);
                    }
                    return t;
                }
                case TL.Deform:
                {
                    var att = OwnedAttachment(ref r, d);
                    if (att.att is not MeshAttachment mesh) throw new InvalidDataException("deform keys on a non-mesh");
                    int n = r.KeyCount();
                    var t = new DeformTimeline(n, att.slot, mesh);
                    var beziers = new List<(int k, float t1, float v1, float t2, float v2)>();
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32();
                        float[]? offs = null;
                        if (r.U8() != 0) { offs = new float[mesh.DeformLength]; for (int q = 0; q < offs.Length; q++) offs[q] = r.F32(); }
                        byte c = r.U8();
                        if (c > (byte)CurveType.ElasticInOut) throw new InvalidDataException("unknown curve type");
                        t.SetKey(k, time, offs, (CurveType)c);
                        if (c == (byte)CurveType.Bezier && k < n - 1) beziers.Add((k, r.F32(), r.F32(), r.F32(), r.F32()));
                    }
                    foreach (var b in beziers) t.Progress.SetBezier(b.k, 0, b.t1, b.v1, b.t2, b.v2);
                    return t;
                }
                case TL.Shape:
                {
                    var att = OwnedAttachment(ref r, d);
                    if (att.att is not ShapeAttachment shape) throw new InvalidDataException("shape keys on a non-shape");
                    byte prop = r.U8();
                    uint index = r.U32();
                    if (prop > (byte)ShapeProperty.StrokeDashOffset || ShapeChannels.Start(shape, (ShapeProperty)prop, (int)Math.Min(index, int.MaxValue)) < 0)
                        throw new InvalidDataException("damaged shape timeline");
                    int n = r.KeyCount();
                    var t = new ShapeTimeline(n, att.slot, shape, (ShapeProperty)prop, (int)index);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.ScriptSetting:
                {
                    string use = r.Str() ?? "", setting = r.Str() ?? "";
                    int ch = r.U8();
                    if (ch != 1 && ch != 4) throw new InvalidDataException("damaged script key");
                    int n = r.KeyCount();
                    var t = new ScriptSettingTimeline(n, d, use, setting, ch);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.Text:
                {
                    var att = OwnedAttachment(ref r, d);
                    if (att.att is not TextAttachment text) throw new InvalidDataException("text keys on a non-text");
                    byte prop = r.U8();
                    uint mod = r.U32();
                    if (prop > (byte)TextProperty.ModifierTint || TextChannels.Start(text, (TextProperty)prop, (int)Math.Min(mod, int.MaxValue)) < 0)
                        throw new InvalidDataException("damaged text timeline");
                    int n = r.KeyCount();
                    var t = new TextTimeline(n, att.slot, text, (TextProperty)prop, (int)mod);
                    ReadCurveKeys(ref r, t, n);
                    return t;
                }
                case TL.ShapePath:
                {
                    var att = OwnedAttachment(ref r, d);
                    if (att.att is not ShapeAttachment shape) throw new InvalidDataException("path keys on a non-shape");
                    int n = r.KeyCount();
                    var t = new ShapePathTimeline(n, att.slot, shape);
                    int len = t.Length;
                    var beziers = new List<(int k, float t1, float v1, float t2, float v2)>();
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32();
                        float[]? offs = null;
                        if (r.U8() != 0) { offs = new float[len]; for (int q = 0; q < len; q++) offs[q] = r.F32(); }
                        byte c = r.U8();
                        if (c > (byte)CurveType.ElasticInOut) throw new InvalidDataException("unknown curve type");
                        t.SetKey(k, time, offs, (CurveType)c);
                        if (c == (byte)CurveType.Bezier && k < n - 1) beziers.Add((k, r.F32(), r.F32(), r.F32(), r.F32()));
                    }
                    foreach (var b in beziers) t.Progress.SetBezier(b.k, 0, b.t1, b.v1, b.t2, b.v2);
                    return t;
                }
                case TL.Sequence:
                {
                    var att = OwnedAttachment(ref r, d);
                    int n = r.KeyCount();
                    var t = new SequenceTimeline(n, att.slot, att.att);
                    for (int k = 0; k < n; k++)
                    {
                        float time = r.F32(); byte mode = r.U8();
                        if (mode > (byte)SequenceMode.PingPongReverse) throw new InvalidDataException("unknown sequence mode");
                        t.SetKey(k, time, (SequenceMode)mode, r.I32(), r.F32());
                    }
                    return t;
                }
                default:
                    throw new InvalidDataException("unknown timeline type " + (byte)kind);
            }
        }

        static (int slot, Attachment att) OwnedAttachment(ref In r, SkeletonData d)
        {
            int skin = r.Index(d.Skins.Count), slot = r.Index(d.Slots.Count);
            string name = r.Str() ?? "";
            var att = d.Skins[skin].Get(slot, name) ?? throw new InvalidDataException("keys name a missing attachment");
            return (slot, att);
        }

        static Sequence? ReadSeq(ref In r, string path, TexturePages? pages)
        {
            if (r.U8() == 0) return null;
            uint count = r.Count();
            if (count == 0) throw new InvalidDataException("empty sequence");
            var seq = new Sequence((int)count) { Start = r.I32(), Digits = r.I32(), SetupIndex = r.I32() };
            if (seq.SetupIndex < 0 || seq.SetupIndex >= count || seq.Digits < 0 || seq.Digits > 10) throw new InvalidDataException("damaged sequence");
            for (int i = 0; i < count; i++) seq.Regions[i] = pages?.Find(seq.FramePath(path, i));
            return seq;
        }

        static bool ValidPolygonWeights(PolygonAttachment p, int boneCount)
        {
            int bi = 0, fi = 0;
            for (int v = 0; v < p.VertexCount; v++)
            {
                if (bi >= p.Bones!.Length) return false;
                int n = p.Bones[bi++];
                if (n < 1 || bi + n > p.Bones.Length || fi + n * 3 > p.Vertices.Length) return false;
                for (int k = 0; k < n; k++) if ((uint)p.Bones[bi++] >= (uint)boneCount) return false;
                fi += n * 3;
            }
            return true;
        }

        static void ValidateWeights(MeshAttachment m, int boneCount)
        {
            int bi = 0, fi = 0;
            for (int v = 0; v < m.VertexCount; v++)
            {
                if (bi >= m.Bones!.Length) throw new InvalidDataException("damaged weights");
                int n = m.Bones[bi++];
                if (n < 1 || bi + n > m.Bones.Length || fi + n * 3 > m.Vertices.Length) throw new InvalidDataException("damaged weights");
                for (int k = 0; k < n; k++) if ((uint)m.Bones[bi++] >= (uint)boneCount) throw new InvalidDataException("damaged weights");
                fi += n * 3;
            }
        }

        static void ReadCurveKeys(ref In r, CurveTimeline t, int n)
        {
            Span<float> vals = stackalloc float[t.Channels];
            var pending = new List<(int key, int ch, float t1, float v1, float t2, float v2)>();
            for (int k = 0; k < n; k++)
            {
                float time = r.F32();
                for (int c = 0; c < t.Channels; c++) vals[c] = r.F32();
                byte curve = r.U8();
                if (curve > (byte)CurveType.Script) throw new InvalidDataException("unknown curve type");
                t.SetKey(k, time, vals, (CurveType)curve);
                if (curve == (byte)CurveType.Script) t.SetScriptCurve(k, r.Str() ?? "");
                if (curve == (byte)CurveType.Bezier && k < n - 1)
                    for (int c = 0; c < t.Channels; c++)
                        if (r.U8() != 0) pending.Add((k, c, r.F32(), r.F32(), r.F32(), r.F32()));
            }
            foreach (var p in pending) t.SetBezier(p.key, p.ch, p.t1, p.v1, p.t2, p.v2);
        }

        // ── Buffers ──────────────────────────────────────────────────────────────────────────────────────

        sealed class StringTable
        {
            public readonly List<string?> List = new() { null };
            readonly Dictionary<string, uint> _index = new(StringComparer.Ordinal);
            public uint Get(string? s)
            {
                if (s == null) return 0;
                if (_index.TryGetValue(s, out var i)) return i;
                i = (uint)List.Count; List.Add(s); _index[s] = i;
                return i;
            }
        }

        sealed class Out
        {
            byte[] _b = new byte[4096];
            public int Length { get; private set; }
            public ReadOnlySpan<byte> Span => _b.AsSpan(0, Length);
            public byte[] ToArray() => _b.AsSpan(0, Length).ToArray();
            Span<byte> Take(int n)
            {
                if (Length + n > _b.Length) Array.Resize(ref _b, Math.Max(_b.Length * 2, Length + n));
                var s = _b.AsSpan(Length, n); Length += n; return s;
            }
            public void U8(byte v) => Take(1)[0] = v;
            public void U16(ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(Take(2), v);
            public void U32(uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Take(4), v);
            public void I32(int v) => BinaryPrimitives.WriteInt32LittleEndian(Take(4), v);
            public void F32(float v) => BinaryPrimitives.WriteSingleLittleEndian(Take(4), v);
            public void Bytes(ReadOnlySpan<byte> b) => b.CopyTo(Take(b.Length));
            public void Str(string? s, StringTable st) => U32(st.Get(s));
            public void Color(Rgba c) { F32(c.R); F32(c.G); F32(c.B); F32(c.A); }
        }

        ref struct In
        {
            readonly ReadOnlySpan<byte> _b;
            int _p;
            public string?[] Strings;
            public In(ReadOnlySpan<byte> b) { _b = b; _p = 0; Strings = Array.Empty<string?>(); }
            ReadOnlySpan<byte> Take(int n)
            {
                if (n < 0 || _p + n > _b.Length) throw new InvalidDataException("the file ends early");
                var s = _b.Slice(_p, n); _p += n; return s;
            }
            public int Left => _b.Length - _p;
            public byte U8() => Take(1)[0];
            public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
            public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
            public int I32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
            public float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
            public ReadOnlySpan<byte> Bytes(int n) => Take(n);
            public string? Str()
            {
                uint i = U32();
                if (i >= Strings.Length) throw new InvalidDataException("damaged string index");
                return Strings[i];
            }
            public Rgba Color() => new(F32(), F32(), F32(), F32());
            /// <summary>An element count, sanity-checked against the bytes left.</summary>
            public uint Count()
            {
                uint n = U32();
                if (n > (uint)(_b.Length - _p)) throw new InvalidDataException("damaged count");
                return n;
            }
            public int KeyCount()
            {
                uint n = Count();
                if (n == 0) throw new InvalidDataException("a timeline needs at least one key");
                return (int)n;
            }
            public int Index(int limit)
            {
                uint i = U32();
                if (i >= (uint)limit) throw new InvalidDataException("damaged index");
                return (int)i;
            }
        }
    }
}
