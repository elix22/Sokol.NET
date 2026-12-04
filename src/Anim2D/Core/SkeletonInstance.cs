using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>Local transform values of a bone.</summary>
    public struct BonePose
    {
        public float X, Y, Rotation, ScaleX, ScaleY, ShearX, ShearY;
        public bool InheritTranslation, InheritRotation, InheritScale, InheritReflection;

        public static BonePose From(BoneData d) => new()
        {
            X = d.X, Y = d.Y, Rotation = d.Rotation, ScaleX = d.ScaleX, ScaleY = d.ScaleY, ShearX = d.ShearX, ShearY = d.ShearY,
            InheritTranslation = d.InheritTranslation, InheritRotation = d.InheritRotation,
            InheritScale = d.InheritScale, InheritReflection = d.InheritReflection,
        };
    }

    /// <summary>
    /// One bone of one character. <see cref="Pose"/> is the animated pose (set by animations and game code);
    /// <see cref="Applied"/> is the final pose after constraints, used for drawing. Setup values live in <see cref="Data"/>.
    /// </summary>
    public sealed class Bone
    {
        public readonly BoneData Data;
        public readonly SkeletonInstance Skeleton;
        public readonly Bone? Parent;
        /// <summary>False for a bone that only some skins have, while another skin is worn: not posed, its slots not drawn.</summary>
        public bool Active = true;
        internal readonly List<Bone> ChildList = new();
        public IReadOnlyList<Bone> Children => ChildList;

        public BonePose Pose;
        public BonePose Applied;

        /// <summary>World transform: columns (A, C) and (B, D) are the bone's X and Y axes, (WorldX, WorldY) its origin.</summary>
        public float A, B, C, D, WorldX, WorldY;

        internal Bone(BoneData data, SkeletonInstance skeleton, Bone? parent)
        {
            Data = data; Skeleton = skeleton; Parent = parent;
            Pose = BonePose.From(data);
            Applied = Pose;
        }

        public void SetToSetupPose() { Pose = BonePose.From(Data); Applied = Pose; }

        /// <summary>Computes the world transform from <see cref="Applied"/> and the parent's world transform.</summary>
        public void UpdateWorldTransform()
        {
            ref readonly var p = ref Applied;
            float rx = (p.Rotation + p.ShearX) * M.DegRad, ry = (p.Rotation + 90f + p.ShearY) * M.DegRad;
            float la = MathF.Cos(rx) * p.ScaleX, lc = MathF.Sin(rx) * p.ScaleX;
            float lb = MathF.Cos(ry) * p.ScaleY, ld = MathF.Sin(ry) * p.ScaleY;

            var sk = Skeleton;
            float sx = sk.ScaleX, sy = sk.ScaleY;
            // The skeleton's own placement: its turn and skew (identity unless nested in another skeleton), then its scale.
            float ra = sk.RootA * sx, rb = sk.RootB * sy, rc = sk.RootC * sx, rd = sk.RootD * sy;
            float pa, pb, pc, pd, px, py;
            if (Parent == null) { pa = ra; pb = rb; pc = rc; pd = rd; px = sk.X; py = sk.Y; }
            else { pa = Parent.A; pb = Parent.B; pc = Parent.C; pd = Parent.D; px = Parent.WorldX; py = Parent.WorldY; }

            if (p.InheritTranslation || Parent == null)
            {
                WorldX = pa * p.X + pb * p.Y + px;
                WorldY = pc * p.X + pd * p.Y + py;
            }
            else
            {
                // Placed in skeleton space, ignoring the parent.
                WorldX = ra * p.X + rb * p.Y + sk.X;
                WorldY = rc * p.X + rd * p.Y + sk.Y;
            }

            if (Parent == null || (p.InheritRotation && p.InheritScale && p.InheritReflection))
            {
                A = pa * la + pb * lc; B = pa * lb + pb * ld;
                C = pc * la + pd * lc; D = pc * lb + pd * ld;
                return;
            }

            // Some inheritance is switched off: decompose the parent relative to the skeleton,
            // keep only what is inherited, then put the skeleton's own scale and flip back.
            float rdet = ra * rd - rb * rc, ir = rdet == 0 ? 0 : 1f / rdet;
            float qa = (rd * pa - rb * pc) * ir, qb = (rd * pb - rb * pd) * ir;
            float qc = (ra * pc - rc * pa) * ir, qd = (ra * pd - rc * pb) * ir;
            float qsx = MathF.Sqrt(qa * qa + qc * qc);
            float det = qa * qd - qb * qc;
            float qsy = qsx > 1e-6f ? MathF.Abs(det) / qsx : MathF.Sqrt(qb * qb + qd * qd);
            float qrot = MathF.Atan2(qc, qa);

            float er = p.InheritRotation ? qrot : 0f;
            float esx = p.InheritScale ? qsx : 1f, esy = p.InheritScale ? qsy : 1f;
            if (p.InheritReflection && det < 0) esy = -esy;
            float cr = MathF.Cos(er), sr = MathF.Sin(er);
            // E' = R(er) * diag(esx, esy), then E = Root * E'.
            float e1a = cr * esx, e1b = -sr * esy, e1c = sr * esx, e1d = cr * esy;
            float ea = ra * e1a + rb * e1c, eb = ra * e1b + rb * e1d;
            float ec = rc * e1a + rd * e1c, ed = rc * e1b + rd * e1d;

            A = ea * la + eb * lc; B = ea * lb + eb * ld;
            C = ec * la + ed * lc; D = ec * lb + ed * ld;
        }

        /// <summary>World rotation of the bone's X axis, in degrees.</summary>
        public float WorldRotationX => MathF.Atan2(C, A) * M.RadDeg;
        public float WorldScaleX => MathF.Sqrt(A * A + C * C);
        public float WorldScaleY => MathF.Sqrt(B * B + D * D);

        public Vector2 LocalToWorld(Vector2 local) =>
            new(A * local.X + B * local.Y + WorldX, C * local.X + D * local.Y + WorldY);

        public Vector2 WorldToLocal(Vector2 world)
        {
            float det = A * D - B * C;
            if (MathF.Abs(det) < 1e-12f) return Vector2.Zero;
            float inv = 1f / det, x = world.X - WorldX, y = world.Y - WorldY;
            return new((x * D - y * B) * inv, (y * A - x * C) * inv);
        }

        /// <summary>Converts a world angle (degrees) to an angle in this bone's local space.</summary>
        public float WorldToLocalRotation(float worldDegrees)
        {
            float rad = worldDegrees * M.DegRad;
            var v = WorldToLocal(new Vector2(WorldX + MathF.Cos(rad), WorldY + MathF.Sin(rad)));
            return MathF.Atan2(v.Y, v.X) * M.RadDeg;
        }

        public float LocalToWorldRotation(float localDegrees)
        {
            float rad = localDegrees * M.DegRad;
            float x = MathF.Cos(rad), y = MathF.Sin(rad);
            return MathF.Atan2(C * x + D * y, A * x + B * y) * M.RadDeg;
        }

        public override string ToString() => Data.Name;
    }

    /// <summary>One slot of one character: which attachment it shows, and its colours.</summary>
    public sealed partial class SkeletonSlot
    {
        public readonly SlotData Data;
        public readonly Bone Bone;
        public Rgba Color;
        public Rgba DarkColor;
        public bool HasDark;
        /// <summary>Vertex offsets set by vertex keys for the shown mesh; empty when the mesh is not deformed.</summary>
        public readonly List<float> Deform = new();
        /// <summary>Frame of the shown attachment's image sequence, or -1 for its setup frame.</summary>
        public int SequenceIndex = -1;
        /// <summary>The instance of the nested skeleton this slot shows, when its attachment is a <see cref="NestedSkeletonAttachment"/>.</summary>
        public SkeletonInstance? Nested => Part?.Skeleton;
        /// <summary>The draw list's copy of this slot's last drawn shape (replayed while nothing about it changes).</summary>
        internal object? ShapeDrawn;
        /// <summary>The nested part this slot shows (its skeleton, state machine and data values), when it is not repeated.</summary>
        public NestedPart? Part { get; internal set; }
        internal NestedSkeletonAttachment? NestedFor;
        /// <summary>True when a list binding repeats the slot's nested part once per item (<see cref="Repeats"/>).</summary>
        public bool Repeating { get; internal set; }
        /// <summary>The copies of the nested part, one per list item, when <see cref="Repeating"/>.</summary>
        public readonly List<NestedPart> Repeats = new();
        // parts a virtual list's window gave back as it shrank (it grows and shrinks by a row as the list scrolls): kept,
        // not drawn, and used again before a new part is made - scrolling makes and drops nothing
        internal readonly List<NestedPart> SpareRepeats = new();
        internal NestedSkeletonAttachment? RepeatFor;
        /// <summary>
        /// A virtual list (plan M10): the list item <see cref="Repeats"/>[0] shows, and how many items the list has. Only the
        /// items in sight of the slot's scrolling layout box have parts; parts leaving the view are given to items coming in.
        /// </summary>
        public int RepeatFirst { get; internal set; }
        public int RepeatTotal { get; internal set; }
        Attachment? _attachment;
        List<ShapeLive>? _lives;

        /// <summary>This slot's live copy of <paramref name="shape"/> (made the first time keys or bones change it, then kept).</summary>
        public ShapeLive LiveFor(ShapeAttachment shape)
        {
            if (FindLive(shape) is { } found) return found;
            var live = new ShapeLive(shape);
            (_lives ??= new List<ShapeLive>(1)).Add(live);
            return live;
        }

        /// <summary>The live copy of <paramref name="shape"/>, or null when nothing has changed it in this slot.</summary>
        public ShapeLive? FindLive(ShapeAttachment shape)
        {
            if (_lives == null) return null;
            for (int i = 0; i < _lives.Count; i++) if (_lives[i].Source == shape) return _lives[i];
            return null;
        }

        /// <summary>
        /// The shape to draw for <paramref name="shape"/>: the slot's live copy with this frame's keys and bones (after the
        /// world transforms), or the shared shape when nothing changes it.
        /// </summary>
        public ShapeAttachment Shown(ShapeAttachment shape)
        {
            var effect = Bone.Skeleton.EffectOf(this, shape);
            var live = FindLive(shape);
            if (live == null)
            {
                if (!shape.Weighted && effect == null) return shape;
                live = LiveFor(shape);
            }
            var drawn = live.Commit(this);
            // a path effect (plan M11) on this slot's copy: built again when it changes, every frame when it moves
            if (drawn.Effect != effect) { drawn.Effect = effect; drawn.Changed(); }
            else if (effect != null && effect.Animated) drawn.Changed();
            return drawn;
        }

        internal void ResetLives()
        {
            if (_texts != null) for (int i = 0; i < _texts.Count; i++) _texts[i].ResetValues();
            if (_lives == null) return;
            for (int i = 0; i < _lives.Count; i++) _lives[i].ResetAll();
        }

        List<TextLive>? _texts;

        /// <summary>This slot's own state of a text: its text, keyed numbers and layout (made on first use, then kept).</summary>
        public TextLive TextFor(TextAttachment text)
        {
            if (_texts != null) for (int i = 0; i < _texts.Count; i++) if (_texts[i].Source == text) return _texts[i];
            var live = new TextLive(text);
            (_texts ??= new List<TextLive>(1)).Add(live);
            return live;
        }

        /// <summary>The text this slot shows now (its own, or the shown attachment's), or null when it shows no text.</summary>
        public string? ShownText => Attachment is TextAttachment t ? TextFor(t).Text : null;

        /// <summary>Sets the text this slot shows (a data binding, a game): only this slot's copy changes.</summary>
        public void SetText(string text)
        {
            if (Attachment is TextAttachment t) TextFor(t).Text = text;
        }

        internal SkeletonSlot(SlotData data, Bone bone)
        {
            Data = data; Bone = bone;
            Color = data.Color;
            HasDark = data.DarkColor.HasValue;
            DarkColor = data.DarkColor ?? Rgba.Black;
        }

        public Attachment? Attachment
        {
            get => _attachment;
            set
            {
                if (_attachment == value) return;
                // A different attachment starts undeformed and at its setup frame (linked meshes that share
                // vertex keys keep the deform).
                if (!(value is MeshAttachment nm && _attachment is MeshAttachment om && nm.DeformSource == om.DeformSource))
                    Deform.Clear();
                SequenceIndex = -1;
                _attachment = value;
            }
        }

        public override string ToString() => Data.Name;
    }

    /// <summary>
    /// One character on screen: its pose, skin and slot state, pointing at shared <see cref="SkeletonData"/>.
    /// </summary>
    public sealed partial class SkeletonInstance
    {
        public readonly SkeletonData Data;
        public readonly Bone[] Bones;
        public readonly SkeletonSlot[] Slots;
        /// <summary>Slots in current draw order (animated by draw order keys).</summary>
        public readonly SkeletonSlot[] DrawOrder;
        public SkinData? Skin { get; private set; }
        /// <summary>Constraints in update order.</summary>
        public readonly Constraint[] Constraints;
        public Rgba Color = Rgba.White;
        public float X, Y, ScaleX = 1, ScaleY = 1;
        /// <summary>The skeleton's turn and skew before its scale (set when it is nested inside another skeleton's slot).</summary>
        public float RootA = 1, RootB, RootC, RootD = 1;
        /// <summary>Seconds of game time this instance has been updated for.</summary>
        public float Time;
        /// <summary>The animations playing on this character.</summary>
        public readonly TrackPlayer Tracks = new();
        /// <summary>What physics does on the next world transform update. <see cref="PhysicsMode.Reset"/> goes back to Run after it.</summary>
        public PhysicsMode PhysicsMode = PhysicsMode.Run;
        /// <summary>Wind and gravity directions in the world; each physics constraint has its own strengths.</summary>
        public float WindX = 1, WindY, GravityX, GravityY = -1;
        /// <summary>Seconds passed since physics last ran (set by <see cref="Animate"/>, used up by <see cref="UpdateWorldTransform"/>).</summary>
        public float PendingPhysicsDelta { get; private set; }
        /// <summary>Counts <see cref="Animate"/> calls.</summary>
        public int Frame { get; private set; }
        internal readonly Dictionary<PhysicsResetTimeline, (float time, int frame)> ResetMemory = new();
        internal readonly Dictionary<NestedTimeline, (float time, int frame)> NestedMemory = new();
        /// <summary>How fast this character's animations run (a nested skeleton stopped by a key has 0).</summary>
        public float TimeScale = 1f;
        /// <summary>
        /// The world box (min x, min y, max x, max y) this character covered when it was last added to a draw list - drawn
        /// or skipped as off screen. A game may skip animating a character whose box is far outside its view.
        /// </summary>
        public System.Numerics.Vector4 DrawnBounds { get; internal set; }
        readonly Constraint[] _constraintsByData;
        readonly int[] _firstConstrained;
        /// <summary>Which child each solo group shows now (index into its slots; -1 none). Keys and the game set it.</summary>
        public readonly int[] SoloActive;
        /// <summary>Whether each draw rule is on (the data's <see cref="DrawRule.Active"/> at the start).</summary>
        public readonly bool[] DrawRuleOn;
        readonly int[] _soloOfSlot, _soloPlace;

        public SkeletonInstance(SkeletonData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Bones = new Bone[data.Bones.Count];
            for (int i = 0; i < Bones.Length; i++)
            {
                var bd = data.Bones[i];
                if (bd.Index != i) throw new InvalidOperationException($"bone '{bd.Name}' has index {bd.Index}, expected {i}");
                Bone? parent = null;
                if (bd.Parent != null)
                {
                    if (bd.Parent.Index >= i) throw new InvalidOperationException($"bone '{bd.Name}' is listed before its parent");
                    parent = Bones[bd.Parent.Index];
                }
                Bones[i] = new Bone(bd, this, parent);
                parent?.ChildList.Add(Bones[i]);
            }
            Slots = new SkeletonSlot[data.Slots.Count];
            DrawOrder = new SkeletonSlot[Slots.Length];
            for (int i = 0; i < Slots.Length; i++)
            {
                var sd = data.Slots[i];
                Slots[i] = new SkeletonSlot(sd, Bones[sd.Bone.Index]);
                DrawOrder[i] = Slots[i];
            }
            var cds = new List<ConstraintData>(data.Constraints);
            cds.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : data.Constraints.IndexOf(a).CompareTo(data.Constraints.IndexOf(b)));
            Constraints = new Constraint[cds.Count];
            for (int i = 0; i < cds.Count; i++) Constraints[i] = cds[i].CreateInstance(this);
            UpdateActive();
            MakeScripts();
            if (data.Layouts.Count > 0) Layout = new LayoutState(this);
            SoloActive = new int[data.Solos.Count];
            DrawRuleOn = new bool[data.DrawRules.Count];
            for (int i = 0; i < DrawRuleOn.Length; i++) DrawRuleOn[i] = data.DrawRules[i].Active;
            _soloOfSlot = new int[Slots.Length]; _soloPlace = new int[Slots.Length];
            Array.Fill(_soloOfSlot, -1);
            for (int g = 0; g < data.Solos.Count; g++)
            {
                SoloActive[g] = data.Solos[g].Active;
                for (int k = 0; k < data.Solos[g].Slots.Count; k++) { _soloOfSlot[data.Solos[g].Slots[k].Index] = g; _soloPlace[data.Solos[g].Slots[k].Index] = k; }
            }
            // The lowest bone each constraint moves: everything from there down is posed again after it (found once here,
            // so a frame does not walk the constraints' bone lists).
            _firstConstrained = new int[Constraints.Length];
            for (int i = 0; i < Constraints.Length; i++)
            {
                int first = int.MaxValue;
                for (int i286 = 0; i286 < Constraints[i].Constrained.Count; i286++) { var b = Constraints[i].Constrained[i286]; first = Math.Min(first, b.Data.Index); }
                _firstConstrained[i] = first;
            }
            _constraintsByData = new Constraint[cds.Count];
            var s290 = Constraints.AsSpan();
            for (int i290 = 0; i290 < s290.Length; i290++) { var c = s290[i290]; _constraintsByData[data.Constraints.IndexOf(c.DataBase)] = c; }
            SetSlotsToSetupPose();
            UpdateWorldTransform();
        }

        /// <summary>False when the slot is in a solo group and another child of it is shown.</summary>
        public bool ShownBySolo(SkeletonSlot slot)
        {
            int g = _soloOfSlot[slot.Data.Index];
            return g < 0 || SoloActive[g] == _soloPlace[slot.Data.Index];
        }

        /// <summary>Moves each slot with a draw rule that is on just above or below its target (after the draw order keys).</summary>
        public void ApplyDrawRules()
        {
            for (int r = 0; r < DrawRuleOn.Length; r++)
            {
                if (!DrawRuleOn[r]) continue;
                var rule = Data.DrawRules[r];
                int from = Array.FindIndex(DrawOrder, s => s.Data == rule.Slot);
                if (from < 0) continue;
                var moving = DrawOrder[from];
                Array.Copy(DrawOrder, from + 1, DrawOrder, from, DrawOrder.Length - from - 1);
                int at = Array.FindIndex(DrawOrder, 0, DrawOrder.Length - 1, s => s.Data == rule.Target);
                if (at < 0) { at = from; }
                else if (rule.Above) at++;
                Array.Copy(DrawOrder, at, DrawOrder, at + 1, DrawOrder.Length - at - 1);
                DrawOrder[at] = moving;
            }
        }

        /// <summary>The constraint made from <c>Data.Constraints[dataIndex]</c>.</summary>
        public Constraint ConstraintAt(int dataIndex) => _constraintsByData[dataIndex];

        public Constraint? FindConstraint(string name) { for (int i324 = 0; i324 < Constraints.Length; i324++) { var c = Constraints[i324]; if (c.DataBase.Name == name) return c; } return null; }

        /// <summary>
        /// Advances animations by <paramref name="delta"/> seconds, writes the animated pose and computes world
        /// transforms. A game that overrides bones afterwards calls <see cref="UpdateWorldTransform"/> again.
        /// </summary>
        public void Update(float delta)
        {
            Animate(delta);
            UpdateWorldTransform();
        }

        /// <summary>Advances the tracks and writes the animated pose, without computing world transforms.</summary>
        public void Animate(float delta)
        {
            delta *= TimeScale;
            Time += delta;
            Frame++;
            if (delta > 0) PendingPhysicsDelta += delta;
            Tracks.Update(delta);
            Tracks.Apply(this);
            AdvanceScripts(delta);
            Layout?.Step(delta);
            ApplyDrawRules();
            AnimateNested(delta);
        }

        /// <summary>
        /// Advances only the nested parts (their animations, machines and data), as <see cref="Animate"/> does after this
        /// skeleton's own tracks. For a tool that poses the skeleton itself and still wants its nested parts alive.
        /// </summary>
        public void AnimateNested(float delta)
        {
            var s355 = Slots.AsSpan();
            for (int i355 = 0; i355 < s355.Length; i355++)
            {
                var slot = s355[i355];
                if (slot.Repeating) { for (int i357 = 0; i357 < slot.Repeats.Count; i357++) { var p = slot.Repeats[i357]; p.Animate(delta); } continue; }
                SyncNested(slot)?.Animate(delta);
            }
        }

        public Bone? FindBone(string name) { for (int i362 = 0; i362 < Bones.Length; i362++) { var b = Bones[i362]; if (b.Data.Name == name) return b; } return null; }
        public SkeletonSlot? FindSlot(string name) { for (int i363 = 0; i363 < Slots.Length; i363++) { var s = Slots[i363]; if (s.Data.Name == name) return s; } return null; }

        /// <summary>
        /// Copies the animated pose into the final pose, computes world transforms parents first, then applies each
        /// active constraint in order, recomputing the bones it changed and their children.
        /// </summary>
        /// <summary>The size the root layout fills (plan M10): the screen or the area the game gives the skeleton, in its units.</summary>
        public float LayoutWidth = 360, LayoutHeight = 640;
        /// <summary>The instance's layouts (null when the skeleton has none): boxes, scrolling, pointer and wheel.</summary>
        public LayoutState? Layout { get; private set; }

        public void UpdateWorldTransform()
        {
            Layout?.Update();
            var s371 = Bones.AsSpan();
            for (int i371 = 0; i371 < s371.Length; i371++)
            {
                var b = s371[i371];
                if (!b.Active) continue;
                b.Applied = b.Pose;
                b.UpdateWorldTransform();
            }
            for (int ci = 0; ci < Constraints.Length; ci++)
            {
                var c = Constraints[ci];
                if (!c.Active) continue;
                c.Apply(this);
                int first = _firstConstrained[ci];
                for (int i = first + 1; i < Bones.Length; i++) if (Bones[i].Active) Bones[i].UpdateWorldTransform();
            }
            PendingPhysicsDelta = 0;
            if (PhysicsMode == PhysicsMode.Reset) PhysicsMode = PhysicsMode.Run;
            var s387 = Slots.AsSpan();
            for (int i387 = 0; i387 < s387.Length; i387++)
            {
                var slot = s387[i387];
                if (slot.Repeating)
                {
                    if (slot.Attachment != slot.RepeatFor) { slot.Repeats.Clear(); slot.RepeatFor = null; }
                    for (int i = 0; i < slot.Repeats.Count; i++) PlaceNested(slot, slot.Repeats[i].Skeleton, slot.RepeatFirst + i);
                    continue;
                }
                if (SyncNested(slot) is not { } p) continue;
                PlaceNested(slot, p.Skeleton, 0);
            }
        }

        void PlaceNested(SkeletonSlot slot, SkeletonInstance n, int item)
        {
            // a list on a scrolling layout box moves with its scrolling
            float sx = 0, sy = 0;
            if (Layout?.Node(slot.Bone.Data.Index) is { Scroll: not ScrollAxis.None } ln)
            {
                float off = Layout.Scroll(slot.Bone.Data.Index).Offset;
                if (ln.Scroll == ScrollAxis.Vertical) sy = off; else sx = -off;
            }
            ((NestedSkeletonAttachment)slot.Attachment!).Place(slot.Bone, n, item, sx, sy);
            n.PhysicsMode = PhysicsMode == PhysicsMode.Skip ? PhysicsMode.Skip : n.PhysicsMode;
            n.UpdateWorldTransform();
        }

        /// <summary>The slot's nested skeleton, made now if its attachment asks for one.</summary>
        internal SkeletonInstance? NestedOf(SkeletonSlot slot) => SyncNested(slot)?.Skeleton;

        /// <summary>The slot's nested part (not repeated), made now if its attachment asks for one.</summary>
        public NestedPart? PartOf(SkeletonSlot slot) => SyncNested(slot);

        /// <summary>Makes, keeps or drops the slot's nested part to match its attachment. Returns it, or null.</summary>
        NestedPart? SyncNested(SkeletonSlot slot)
        {
            if (slot.Repeating || slot.Attachment is not NestedSkeletonAttachment na || !Data.Nested.TryGetValue(na.Skeleton, out var nd))
            {
                slot.Part = null; slot.NestedFor = null;
                return null;
            }
            if (slot.NestedFor != na || slot.Part == null || slot.Part.Skeleton.Data != nd)
            {
                slot.Part = new NestedPart(nd, na); slot.NestedFor = na;
            }
            return slot.Part;
        }

        /// <summary>
        /// Shows the slot's nested part <paramref name="count"/> times, one copy per list item, each a step further on
        /// (<see cref="NestedSkeletonAttachment.StepX"/>, <see cref="NestedSkeletonAttachment.StepY"/>). Copies are made
        /// or dropped only when the count changes. A list binding calls this; a game may too.
        /// </summary>
        /// <summary>
        /// The items of a list repeated in <paramref name="slot"/> that need parts: all of them, or for a slot on a scrolling
        /// layout box only those in its sight (and one more each side).
        /// </summary>
        public (int first, int count) RepeatWindow(SkeletonSlot slot, int total)
        {
            if (Layout == null || slot.Attachment is not NestedSkeletonAttachment na) return (0, total);
            int bi = slot.Bone.Data.Index;
            var n = Layout.Node(bi);
            if (n == null || n.Scroll == ScrollAxis.None) return (0, total);
            bool vert = n.Scroll == ScrollAxis.Vertical;
            float step = MathF.Abs(vert ? na.StepY : na.StepX);
            if (step < 1e-3f) return (0, total);
            ref var b = ref Layout.Box(bi);
            float offset = Layout.Scroll(bi).Offset, view = vert ? b.Height : b.Width, origin = vert ? -na.Y : na.X;
            int first = Math.Max(0, (int)MathF.Floor((offset - origin) / step) - 1);
            int last = Math.Min(total - 1, (int)MathF.Ceiling((offset + view - origin) / step) + 1);
            return (first, Math.Max(0, last - first + 1));
        }

        /// <summary>
        /// Keeps parts for items [<paramref name="first"/>, first + <paramref name="count"/>) of a list of
        /// <paramref name="total"/>: parts of items still in the window stay with them, the rest go to the new items.
        /// </summary>
        public void SetRepeatWindow(SkeletonSlot slot, int first, int count, int total)
        {
            int shift = first - slot.RepeatFirst;
            if (slot.Repeats.Count > 0 && shift != 0 && Math.Abs(shift) < slot.Repeats.Count)
            {
                // the parts turned round: those that fell off one end serve the items coming in at the other
                if (shift > 0) for (int k = 0; k < shift; k++) { var p = slot.Repeats[0]; slot.Repeats.RemoveAt(0); slot.Repeats.Add(p); }
                else for (int k = 0; k < -shift; k++) { var p = slot.Repeats[^1]; slot.Repeats.RemoveAt(slot.Repeats.Count - 1); slot.Repeats.Insert(0, p); }
            }
            SetRepeatCount(slot, count);
            slot.RepeatFirst = first; slot.RepeatTotal = total;
        }

        public void SetRepeatCount(SkeletonSlot slot, int count)
        {
            if (!slot.Repeating) { slot.Repeating = true; slot.Part = null; slot.NestedFor = null; }
            if (slot.Attachment is not NestedSkeletonAttachment na || !Data.Nested.TryGetValue(na.Skeleton, out var nd))
            {
                slot.Repeats.Clear(); slot.SpareRepeats.Clear(); slot.RepeatFor = null;
                return;
            }
            if (slot.RepeatFor != na) { slot.Repeats.Clear(); slot.SpareRepeats.Clear(); slot.RepeatFor = na; }
            while (slot.Repeats.Count > count) { slot.SpareRepeats.Add(slot.Repeats[^1]); slot.Repeats.RemoveAt(slot.Repeats.Count - 1); }
            while (slot.Repeats.Count < count)
            {
                if (slot.SpareRepeats.Count > 0) { slot.Repeats.Add(slot.SpareRepeats[^1]); slot.SpareRepeats.RemoveAt(slot.SpareRepeats.Count - 1); }
                else slot.Repeats.Add(new NestedPart(nd, na));
            }
        }

        /// <summary>
        /// Tells physics the game moved the character by (<paramref name="dx"/>, <paramref name="dy"/>) world units, so
        /// hair and cloth lag behind. A teleport is not reported (or is followed by <see cref="ResetPhysics"/>).
        /// </summary>
        public void PhysicsMove(float dx, float dy)
        {
            var d = new System.Numerics.Vector2(dx / (MathF.Abs(ScaleX) < 1e-6f ? 1e-6f : ScaleX), dy / (MathF.Abs(ScaleY) < 1e-6f ? 1e-6f : ScaleY));
            var s453 = Constraints.AsSpan();
            for (int i453 = 0; i453 < s453.Length; i453++) { var c = s453[i453]; if (c is PhysicsConstraint p) p.Moved(d); }
        }

        /// <summary>Tells physics the game turned the character by <paramref name="degrees"/> about its origin.</summary>
        public void PhysicsTurn(float degrees)
        {
            var s459 = Constraints.AsSpan();
            for (int i459 = 0; i459 < s459.Length; i459++) { var c = s459[i459]; if (c is PhysicsConstraint p) p.Turned(degrees); }
        }

        /// <summary>What this character costs to show now (draws it into a scratch list to count).</summary>
        public SkeletonCost Cost()
        {
            var list = new DrawList();
            list.Add(this);
            var c = new SkeletonCost { Bones = Bones.Length, Slots = Slots.Length, Constraints = Constraints.Length };
            var s468 = Bones.AsSpan();
            for (int i468 = 0; i468 < s468.Length; i468++) { var b = s468[i468]; if (b.Active) c.ActiveBones++; }
            var s469 = Slots.AsSpan();
            for (int i469 = 0; i469 < s469.Length; i469++) { var s = s469[i469]; if (s.Attachment != null && s.Color.A > 0 && s.Bone.Active) c.VisibleSlots++; }
            for (int i470 = 0; i470 < Tracks.Tracks.Count; i470++) { var e = Tracks.Tracks[i470]; for (var f = e; f != null; f = f.MixingFrom) c.Timelines += f.Animation.Timelines.Count; }
            c.Vertices = list.VertexCount; c.Triangles = list.IndexCount / 3; c.ClippedTriangles = list.ClippedTriangles; c.DrawCalls = list.Runs.Count;
            return c;
        }

        /// <summary>Drops all physics lag and motion at once.</summary>
        public void ResetPhysics()
        {
            var s478 = Constraints.AsSpan();
            for (int i478 = 0; i478 < s478.Length; i478++) { var c = s478[i478]; if (c is PhysicsConstraint p) p.Reset(); }
        }

        public void SetToSetupPose() { SetBonesToSetupPose(); SetSlotsToSetupPose(); for (int i481 = 0; i481 < Constraints.Length; i481++) { var c = Constraints[i481]; c.SetToSetupPose(); } }

        public void SetBonesToSetupPose() { for (int i483 = 0; i483 < Bones.Length; i483++) { var b = Bones[i483]; b.SetToSetupPose(); } }

        public void SetSlotsToSetupPose()
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                var s = Slots[i];
                DrawOrder[i] = s;
                s.Color = s.Data.Color;
                s.HasDark = s.Data.DarkColor.HasValue;
                s.DarkColor = s.Data.DarkColor ?? Rgba.Black;
                s.Attachment = s.Data.AttachmentName == null ? null : GetAttachment(i, s.Data.AttachmentName);
                s.Deform.Clear();
                s.SequenceIndex = -1;
                s.ResetLives();
            }
            ApplyDrawRules();
        }

        /// <summary>Looks an attachment up in the current skin, then in the default skin.</summary>
        public Attachment? GetAttachment(int slotIndex, string placeholder)
        {
            if (Skin != null)
            {
                var a = Skin.Get(slotIndex, placeholder);
                if (a != null) return a;
            }
            return Data.DefaultSkin?.Get(slotIndex, placeholder);
        }

        /// <summary>
        /// Changes skin. Slots showing an attachment from the old skin switch to the new skin's attachment for the
        /// same placeholder; with no old skin, every slot shows its setup attachment from the new skin.
        /// </summary>
        public void SetSkin(SkinData? skin)
        {
            if (skin == Skin) return;
            if (skin != null)
            {
                if (Skin != null)
                {
                    foreach (var (slot, name, old) in Skin.Entries())
                    {
                        if (Slots[slot].Attachment != old) continue;
                        var repl = skin.Get(slot, name) ?? Data.DefaultSkin?.Get(slot, name);
                        Slots[slot].Attachment = repl;
                    }
                }
                else
                {
                    for (int i = 0; i < Slots.Length; i++)
                    {
                        var name = Slots[i].Data.AttachmentName;
                        if (name == null) continue;
                        var a = skin.Get(i, name);
                        if (a != null) Slots[i].Attachment = a;
                    }
                }
            }
            Skin = skin;
            UpdateActive();
        }

        /// <summary>
        /// Bones and constraints that belong to a skin are active only while it (or the default skin) is worn; a bone under
        /// an inactive bone is inactive, and so is a constraint that moves one.
        /// </summary>
        void UpdateActive()
        {
            bool Has(BoneData b) => (Skin?.Bones.Contains(b) ?? false) || (Data.DefaultSkin?.Bones.Contains(b) ?? false);
            var s552 = Bones.AsSpan();
            for (int i552 = 0; i552 < s552.Length; i552++)
            { var b = s552[i552];
                b.Active = (!b.Data.SkinRequired || Has(b.Data)) && (b.Parent == null || b.Parent.Active);
            }
            var s554 = Constraints.AsSpan();
            for (int i554 = 0; i554 < s554.Length; i554++)
            {
                var c = s554[i554];
                var d = c.DataBase;
                bool on = !d.SkinRequired || (Skin?.Constraints.Contains(d) ?? false) || (Data.DefaultSkin?.Constraints.Contains(d) ?? false);
                for (int i558 = 0; i558 < c.Constrained.Count; i558++) { var b = c.Constrained[i558]; if (!b.Active) on = false; }
                c.Active = on;
            }
        }

        public void SetSkin(string name) =>
            SetSkin(Data.FindSkin(name) ?? throw new ArgumentException("no skin named " + name, nameof(name)));

        /// <summary>Shows the named attachment in the named slot, or hides the slot when <paramref name="attachment"/> is null.</summary>
        public void SetAttachment(string slotName, string? attachment)
        {
            var slot = FindSlot(slotName) ?? throw new ArgumentException("no slot named " + slotName, nameof(slotName));
            if (attachment == null) { slot.Attachment = null; return; }
            slot.Attachment = GetAttachment(slot.Data.Index, attachment)
                ?? throw new ArgumentException($"no attachment '{attachment}' for slot '{slotName}'", nameof(attachment));
        }

        float[] _boundsScratch = new float[64];

        /// <summary>Axis-aligned bounds of every visible image, in world units.</summary>
        public bool GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = float.MaxValue; maxX = maxY = float.MinValue;
            float[] world = _boundsScratch;
            bool any = false;
            var s583 = DrawOrder.AsSpan();
            for (int i583 = 0; i583 < s583.Length; i583++)
            {
                var slot = s583[i583];
                int n;
                if (slot.Attachment is RegionAttachment r) { n = 8; WorldVertices.Region(slot.Bone, r, world); }
                else if (slot.Attachment is MeshAttachment m)
                {
                    n = m.VertexCount * 2;
                    if (world.Length < n) _boundsScratch = world = new float[n];
                    m.ComputeWorldVertices(slot, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(slot.Deform), world);
                }
                else if (slot.Attachment is ShapeAttachment sh0 && slot.Shown(sh0) is var sh && slot.Color.A > 0)
                {
                    var b = sh.Box;
                    if (b.Z < b.X) continue;
                    n = 8;
                    var bone = slot.Bone;
                    for (int c = 0; c < 4; c++)
                    {
                        float lx = (c & 1) == 0 ? b.X : b.Z, ly = c < 2 ? b.Y : b.W;
                        world[c * 2] = bone.A * lx + bone.B * ly + bone.WorldX;
                        world[c * 2 + 1] = bone.C * lx + bone.D * ly + bone.WorldY;
                    }
                }
                else continue;
                for (int i = 0; i < n; i += 2)
                {
                    minX = MathF.Min(minX, world[i]); maxX = MathF.Max(maxX, world[i]);
                    minY = MathF.Min(minY, world[i + 1]); maxY = MathF.Max(maxY, world[i + 1]);
                }
                any = true;
            }
            if (!any) { minX = minY = maxX = maxY = 0; }
            return any;
        }
    }

    public static class WorldVertices
    {
        /// <summary>Writes the four world corners (x, y pairs) of an image attachment on a bone.</summary>
        public static void Region(Bone bone, RegionAttachment r, Span<float> world) => Transform(bone, r.Offsets, world);

        /// <summary>Transforms x, y pairs from a bone's space to world space.</summary>
        public static void Transform(Bone bone, ReadOnlySpan<float> local, Span<float> world)
        {
            var o = local;
            for (int i = 0; i < o.Length; i += 2)
            {
                float x = o[i], y = o[i + 1];
                world[i] = bone.A * x + bone.B * y + bone.WorldX;
                world[i + 1] = bone.C * x + bone.D * y + bone.WorldY;
            }
        }
    }
}
