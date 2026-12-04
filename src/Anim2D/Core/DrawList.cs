using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Anim2D
{
    /// <summary>One vertex of the draw list: world position, texture coordinate, light colour, dark colour.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct DrawVertex
    {
        public float X, Y, U, V;
        /// <summary>Straight RGBA, packed R in the low byte.</summary>
        public uint Light;
        /// <summary>Dark colour RGB for two-colour tinting; the alpha byte is 255 for normal blending and 0 for additive.</summary>
        public uint Dark;
    }

    /// <summary>Which fixed blend state a run needs. Additive shares <see cref="Normal"/> (it zeroes the output alpha).</summary>
    public enum BlendState : byte { Normal, Multiply, Screen }

    /// <summary>A range of indices drawn with one texture page and one blend state.</summary>
    public struct DrawRun
    {
        public TexturePage? Page;
        public BlendState Blend;
        /// <summary>First vertex of the run; indices are relative to it.</summary>
        public int VertexStart;
        public int VertexCount;
        public int IndexStart;
        public int IndexCount;
        /// <summary>
        /// A static block drawn as it is, moved by the bone transform below (world = A·x + B·y + X, C·x + D·y + Y); the run
        /// then has no vertices of its own in the list.
        /// </summary>
        public StaticBlock? Block;
        public float A, B, C, D, X, Y;
        /// <summary>
        /// A slot drawn through a layer (<see cref="SlotBlend.Overlay"/> and the modes after it): its blend mode, and a key
        /// shared by that slot's runs only (each such slot is its own layer). Normal: drawn straight.
        /// </summary>
        public SlotBlend Layer;
        public int LayerKey;
        /// <summary>The slot's glow (plan M12, <see cref="SlotData.Glow"/>) and its reach in pixels; its runs share a LayerKey.</summary>
        public float Glow, GlowRadius;
        /// <summary>The slot is lit (plan M12, <see cref="SlotData.Lit"/>): drawn with the batch's lights.</summary>
        public bool Lit;
        /// <summary>
        /// A particle effect drawn in this place (plan M12): the effects host's playing effect
        /// (<see cref="ParticleEffects.Host"/>); the run has no vertices. The renderer hands it to its effects drawer.
        /// </summary>
        public object? Effect;
        /// <summary>A layout's clip rectangle in world units (the renderer turns it into a scissor), when <see cref="Scissor"/>.</summary>
        public bool Scissor;
        public float ScissorX0, ScissorY0, ScissorX1, ScissorY1;
    }

    /// <summary>
    /// What the core hands a renderer: vertices in world space, 16-bit indices, and runs that share a texture and a
    /// blend state. A game with its own renderer can draw this list itself. Reused frame to frame without allocating.
    /// </summary>
    public sealed partial class DrawList
    {
        public const int MaxVerticesPerRun = 65535;

        DrawVertex[] _vertices = new DrawVertex[1024];
        ushort[] _indices = new ushort[1536];
        readonly List<DrawRun> _runs = new(64);     // room for a busy scene from the start: no growth mid-play

        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }

        // the layer the slot being added draws into (a blend mode drawn through a layer): its mode and a key of its own
        SlotBlend _layerMode;
        int _layerKey;
        float _glow, _glowRadius;
        static int _layerKeys;

        /// <summary>True when some run is drawn through a layer: the renderer needs its layer passes.</summary>
        public bool HasLayers
        {
            get
            {
                var runs = RunSpan;
                for (int i = 0; i < runs.Length; i++) if (runs[i].Layer != SlotBlend.Normal || runs[i].Glow > 0) return true;
                return false;
            }
        }

        /// <summary>Whether triangles of this page and blend join the last run.</summary>
        bool JoinsLast(TexturePage? page, BlendState blend, int vertices)
        {
            int last = _runs.Count - 1;
            if (last < 0) return false;
            var r = _runs[last];
            return r.Block == null && r.Effect == null && r.Page == page && r.Blend == blend && r.LayerKey == _layerKey && r.Lit == _lit && r.VertexCount + vertices <= MaxVerticesPerRun
                && r.Scissor == _scissorOn && (!_scissorOn || (r.ScissorX0 == _sx0 && r.ScissorY0 == _sy0 && r.ScissorX1 == _sx1 && r.ScissorY1 == _sy1));
        }
        public ReadOnlySpan<DrawVertex> Vertices => _vertices.AsSpan(0, VertexCount);
        public ReadOnlySpan<ushort> Indices => _indices.AsSpan(0, IndexCount);
        public IReadOnlyList<DrawRun> Runs => _runs;
        /// <summary>The runs as a span: walked with an index each frame (no enumerator, no garbage).</summary>
        public ReadOnlySpan<DrawRun> RunSpan => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_runs);

        public void Clear() { VertexCount = 0; IndexCount = 0; ClippedTriangles = 0; Culled = 0; StaticVertices = 0; _runs.Clear(); ClearLights(); }

        /// <summary>
        /// Untinted, unclipped vector shapes go as <see cref="StaticBlock"/> runs (bone space, a transform each) instead of
        /// world vertices: for a renderer that keeps blocks on the GPU. Off by default: the list then holds world vertices only.
        /// </summary>
        public bool StaticShapes;

        /// <summary>Vertices drawn from static blocks since the last <see cref="Clear"/> (not in <see cref="Vertices"/>).</summary>
        public int StaticVertices { get; private set; }

        // the clip in force (its slot and outline), for cutting static shapes in their own bone space
        SkeletonSlot? _clipSlot;
        ClipAttachment? _clipAtt;
        readonly TriangleClipper _localClipper = new();
        float[] _localPoly = new float[64];
        readonly List<float> _cutV = new();
        readonly List<ushort> _cutI = new();
        static readonly VectorMesh Nothing = new();

        // the static shapes gathered for the next block: on one bone, one blend, one after another
        readonly List<VectorMesh> _seg = new();
        Bone? _segBone;
        BlendState _segBlend;
        int _segVerts;

        /// <summary>
        /// Screen pixels per world unit where the list is drawn (the renderer sets it from its view): vector shapes size their
        /// curve detail and one-pixel smooth edge by it.
        /// </summary>
        public float PixelsPerUnit = 1;

        // A perspective view (a skeleton placed in a 3D scene): the skeleton's plane to clip space, and half the target's
        // size in pixels. Detail is then measured where each bone is: near parts get more, far parts less.
        bool _perspective;
        float _m11, _m12, _m14, _m21, _m22, _m24, _m41, _m42, _m44, _halfW, _halfH;

        /// <summary>
        /// Sets the skeleton plane's projection to clip space (row vectors: clip = (x, y, 0, 1) · m) and half the target's
        /// size in pixels. A perspective projection makes the shapes' detail follow each bone's distance; an orthographic one
        /// leaves <see cref="PixelsPerUnit"/> in charge.
        /// </summary>
        public void SetProjection(in System.Numerics.Matrix4x4 m, float halfWidth, float halfHeight)
        {
            // w varying over the plane, or the same everywhere but not 1 (a plane square on to a perspective camera: w is its
            // distance): pixels are measured through the divide
            _perspective = m.M14 != 0 || m.M24 != 0 || MathF.Abs(m.M44 - 1) > 1e-6f;
            _m11 = m.M11; _m12 = m.M12; _m14 = m.M14; _m21 = m.M21; _m22 = m.M22; _m24 = m.M24;
            _m41 = m.M41; _m42 = m.M42; _m44 = m.M44; _halfW = halfWidth; _halfH = halfHeight;
        }

        /// <summary>Screen pixels per unit of the skeleton's plane at (x, y): the larger of its two axes, after the perspective divide.</summary>
        float PixelsAt(float x, float y)
        {
            if (!_perspective) return PixelsPerUnit;
            float w = x * _m14 + y * _m24 + _m44;
            if (w <= 1e-5f) return 1e-3f;                           // behind the eye: the least detail
            float cx = x * _m11 + y * _m21 + _m41, cy = x * _m12 + y * _m22 + _m42;
            float iw = 1 / (w * w);
            float ax = _halfW * (_m11 * w - cx * _m14) * iw, ay = _halfH * (_m12 * w - cy * _m14) * iw;
            float bx = _halfW * (_m21 * w - cx * _m24) * iw, by = _halfH * (_m22 * w - cy * _m24) * iw;
            return MathF.Max(MathF.Sqrt(ax * ax + ay * ay), MathF.Sqrt(bx * bx + by * by));
        }

        // The visible part of the world (the renderer sets it from its view): attachments wholly outside it are skipped
        // before any vertex work. None set: everything is drawn.
        float _vx0, _vy0, _vx1, _vy1;
        bool _hasView;

        /// <summary>Only what overlaps this world rectangle is drawn (the renderer sets it from its view each batch).</summary>
        public void SetView(float x0, float y0, float x1, float y1) { _vx0 = x0; _vy0 = y0; _vx1 = x1; _vy1 = y1; _hasView = true; }
        public void ClearView() => _hasView = false;
        /// <summary>The same projection as <paramref name="other"/> (<see cref="SetProjection"/>).</summary>
        public void CopyProjection(DrawList other)
        {
            _perspective = other._perspective; _m11 = other._m11; _m12 = other._m12; _m14 = other._m14; _m21 = other._m21; _m22 = other._m22;
            _m24 = other._m24; _m41 = other._m41; _m42 = other._m42; _m44 = other._m44; _halfW = other._halfW; _halfH = other._halfH;
        }
        /// <summary>The same view as <paramref name="other"/> (or none).</summary>
        public void CopyView(DrawList other) { _vx0 = other._vx0; _vy0 = other._vy0; _vx1 = other._vx1; _vy1 = other._vy1; _hasView = other._hasView; }

        /// <summary>Appends another list's triangles after this one's (runs that match are joined), for lists filled in parallel.</summary>
        public void Append(DrawList other)
        {
            AppendLights(other);
            StaticVertices += other.StaticVertices;
            if (other._runs.Count == 0) { Culled += other.Culled; return; }
            EnsureCapacity(VertexCount + other.VertexCount, IndexCount + other.IndexCount);
            var s146 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(other._runs);
            for (int i146 = 0; i146 < s146.Length; i146++)
            {
                var src = s146[i146];
                if (src.Block != null || src.Effect != null)
                {
                    var s = src; s.VertexStart = VertexCount; s.IndexStart = IndexCount;
                    _runs.Add(s);
                    continue;
                }
                int runIndex = _runs.Count - 1;
                if (runIndex < 0 || _runs[runIndex].Block != null || _runs[runIndex].Effect != null || _runs[runIndex].Page != src.Page || _runs[runIndex].Blend != src.Blend
                    || _runs[runIndex].LayerKey != src.LayerKey || _runs[runIndex].Lit != src.Lit || _runs[runIndex].VertexCount + src.VertexCount > MaxVerticesPerRun
                    || _runs[runIndex].Scissor != src.Scissor || _runs[runIndex].ScissorX0 != src.ScissorX0 || _runs[runIndex].ScissorY0 != src.ScissorY0
                    || _runs[runIndex].ScissorX1 != src.ScissorX1 || _runs[runIndex].ScissorY1 != src.ScissorY1)
                {
                    _runs.Add(new DrawRun { Page = src.Page, Blend = src.Blend, VertexStart = VertexCount, IndexStart = IndexCount, Layer = src.Layer, LayerKey = src.LayerKey, Glow = src.Glow, GlowRadius = src.GlowRadius, Lit = src.Lit,
                        Scissor = src.Scissor, ScissorX0 = src.ScissorX0, ScissorY0 = src.ScissorY0, ScissorX1 = src.ScissorX1, ScissorY1 = src.ScissorY1 });
                    runIndex++;
                }
                var run = _runs[runIndex];
                Array.Copy(other._vertices, src.VertexStart, _vertices, VertexCount, src.VertexCount);
                int shift = run.VertexCount;
                for (int i = 0; i < src.IndexCount; i++) _indices[IndexCount + i] = (ushort)(other._indices[src.IndexStart + i] + shift);
                VertexCount += src.VertexCount; IndexCount += src.IndexCount;
                run.VertexCount += src.VertexCount; run.IndexCount += src.IndexCount;
                _runs[runIndex] = run;
            }
            ClippedTriangles += other.ClippedTriangles;
            Culled += other.Culled;
        }
        /// <summary>Attachments skipped since the last <see cref="Clear"/> because they were outside the view.</summary>
        public int Culled { get; private set; }

        bool Outside(float x0, float y0, float x1, float y1) => _hasView && (x1 < _vx0 || x0 > _vx1 || y1 < _vy0 || y0 > _vy1);

        static void Box(ReadOnlySpan<float> pos, ref float x0, ref float y0, ref float x1, ref float y1)
        {
            for (int i = 0; i + 1 < pos.Length; i += 2)
            {
                float x = pos[i], y = pos[i + 1];
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
        }
        uint[] _vpacked = new uint[128], _dpacked = new uint[128];
        float[] _inter = new float[1024], _world2 = new float[256], _uv2 = new float[256];

        /// <summary>Triangles that came out of clipping since the last <see cref="Clear"/>.</summary>
        public int ClippedTriangles { get; private set; }

        static readonly ushort[] QuadIndices = { 0, 1, 2, 2, 3, 0 };

        /// <summary>Appends a skeleton's visible attachments in draw order. Call after its world transforms are up to date.</summary>
        float[] _world = new float[256], _uvs = new float[256];
        readonly float[] _quad = new float[8], _quadUv = new float[8], _offs = new float[8];

        readonly TriangleClipper _clipper = new();
        float[] _clipPoly = new float[64];
        readonly List<float[]> _clipSaves = new();
        int _nestDepth;

        void AddTinted(SkeletonInstance nested, Rgba tint)
        {
            var keep = nested.Color;
            nested.Color = keep * tint;
            Add(nested);
            nested.Color = keep;
        }

        public void Add(SkeletonInstance skeleton)
        {
            GatherLights(skeleton);
            float[] quad = _quad, quadUv = _quadUv, offs = _offs;
            SlotData? clipEnd = null;
            bool clipping = false;
            int clipVerts = 0;
            bool clipInverse = false;
            float bx0 = float.MaxValue, by0 = float.MaxValue, bx1 = float.MinValue, by1 = float.MinValue;
            var s218 = skeleton.DrawOrder.AsSpan();
            for (int i218 = 0; i218 < s218.Length; i218++)
            {
                var slot = s218[i218];
                if (slot.ParticleEffect != null && (slot.Attachment != slot.ParticleAttachment || !slot.Bone.Active || !skeleton.ShownBySolo(slot)))
                    slot.StopParticles(false);
                if (slot.ParticleStarted && slot.Attachment != slot.ParticleAttachment) { slot.ParticleStarted = false; slot.ParticleAttachment = null; }
                if (!slot.Bone.Active || !skeleton.ShownBySolo(slot)) continue;
                if (slot.Data.Blend >= SlotBlend.Overlay) { _layerMode = slot.Data.Blend; _layerKey = System.Threading.Interlocked.Increment(ref _layerKeys); }
                else { _layerMode = SlotBlend.Normal; _layerKey = 0; }
                // a glowing slot: runs of its own (the renderer blurs them into its glow)
                if (slot.Data.Glow > 0) { _glow = slot.Data.Glow; _glowRadius = slot.Data.GlowRadius; if (_layerKey == 0) _layerKey = System.Threading.Interlocked.Increment(ref _layerKeys); }
                else _glow = 0;
                _lit = slot.Data.Lit;
                bool hadScissor = _scissorOn;
                LayoutScissor(skeleton, slot);
                // a clipped slot never joins a static block (its clip moves with the scrolling)
                if (_seg.Count > 0 && (_scissorOn || hadScissor)) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                if (_seg.Count > 0 && slot.Attachment is not (null or ShapeAttachment)) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                // a node script (plan M11) draws in the slot's place, under the slot's own picture
                if (skeleton.NodeScriptOf(slot) is { } nodeScript)
                {
                    if (_seg.Count > 0) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                    DrawScript(nodeScript, skeleton, slot, clipping);
                }
                if (slot.Attachment is ClipAttachment clip)
                {
                    if (_clipPoly.Length < clip.VertexCount * 2) _clipPoly = new float[clip.VertexCount * 2];
                    clip.ComputeWorldVertices(slot, _clipPoly);
                    _clipper.Begin(_clipPoly, clip.VertexCount, clip.Inverse);
                    _clipStamp = Stamp(_clipPoly.AsSpan(0, clip.VertexCount * 2), clip.Inverse);
                    _clipSlot = slot; _clipAtt = clip;
                    clipVerts = clip.VertexCount;
                    clipInverse = clip.Inverse;
                    clipping = true;
                    clipEnd = clip.EndSlot;
                    continue;
                }
                Rgba attColor;
                TextureRegion? region;
                ReadOnlySpan<float> positions, uvs;
                ReadOnlySpan<ushort> indices;
                switch (slot.Attachment)
                {
                    case RegionAttachment r:
                    {
                        attColor = r.Color;
                        region = r.Region;
                        if (r.Sequence is Sequence seq && seq.Regions.Length > 0)
                        {
                            int f = slot.SequenceIndex < 0 ? seq.SetupIndex : slot.SequenceIndex;
                            region = seq.Regions[Math.Clamp(f, 0, seq.Regions.Length - 1)] ?? r.Region;
                            r.Compute(region, offs, quadUv);
                            WorldVertices.Transform(slot.Bone, offs, quad);
                            uvs = quadUv;
                        }
                        else
                        {
                            WorldVertices.Region(slot.Bone, r, quad);
                            uvs = r.Uvs;
                        }
                        positions = quad;
                        indices = QuadIndices;
                        if (r.FitLayout && SlicedRegion(skeleton, slot, r, region, out var sp, out var su)) { positions = sp; uvs = su; indices = SliceIndices; }
                        break;
                    }
                    case MeshAttachment m:
                    {
                        attColor = m.Color;
                        region = m.Region;
                        int n = m.VertexCount * 2;
                        if (_world.Length < n) { _world = new float[n * 2]; _uvs = new float[n * 2]; }
                        m.ComputeWorldVertices(slot, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(slot.Deform), _world);
                        if (m.Sequence is Sequence seq && seq.Regions.Length > 0)
                        {
                            int f = slot.SequenceIndex < 0 ? seq.SetupIndex : slot.SequenceIndex;
                            region = seq.Regions[Math.Clamp(f, 0, seq.Regions.Length - 1)] ?? m.Region;
                            MeshAttachment.MapUvs(m.RegionUvs, region, _uvs.AsSpan(0, n));
                            uvs = _uvs.AsSpan(0, n);
                        }
                        else uvs = m.Uvs;
                        positions = _world.AsSpan(0, n);
                        indices = m.Triangles;
                        break;
                    }
                    case ShapeAttachment shared:
                    {
                        // keys or bones change it: the slot's own copy, drawn each frame (never a static block: its triangles change)
                        var shape = slot.Shown(shared);
                        var tint = skeleton.Color * slot.Color;
                        // untinted: gathered into a static block (culled as a whole when it is flushed); under a clip, the
                        // shape cut in its own bone space (kept while the clip keeps its place relative to the bone)
                        if (StaticShapes && !shape.IsLive && !_scissorOn && slot.Data.Glow <= 0 && !slot.Data.Lit && tint.R == 1 && tint.G == 1 && tint.B == 1 && tint.A == 1 && slot.Data.Blend is not SlotBlend.Additive and <= SlotBlend.Screen
                            && (!clipping || _clipAtt is { Bones: null }))
                        {
                            var sm = shape.MeshFor(Density(slot.Bone));
                            VectorMesh? use = sm.Pieces.Count == 1 ? sm : null;
                            if (use != null && clipping) use = CutLocal(shape, sm, slot.Bone);
                            if (sm.VertexCount == 0 || use != null)
                            {
                                if (use != null && use.VertexCount > 0)
                                {
                                    var sb = slot.Data.Blend == SlotBlend.Multiply ? BlendState.Multiply : slot.Data.Blend == SlotBlend.Screen ? BlendState.Screen : BlendState.Normal;
                                    if (_seg.Count > 0 && (_segBone != slot.Bone || _segBlend != sb || _segVerts + use.VertexCount > MaxVerticesPerRun))
                                        FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                                    if (_seg.Count == 0) { _segBone = slot.Bone; _segBlend = sb; }
                                    _seg.Add(use); _segVerts += use.VertexCount;
                                }
                                if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                                continue;
                            }
                        }
                        if (_seg.Count > 0) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                        // the cached mesh's box, moved by the bone: wholly outside the view, nothing is done
                        var b = slot.Bone;
                        var box = shape.MeshFor(Density(b)).Bounds;
                        float sx0 = float.MaxValue, sy0 = float.MaxValue, sx1 = float.MinValue, sy1 = float.MinValue;
                        for (int k = 0; k < 4; k++)
                        {
                            float lx = (k & 1) == 0 ? box.X : box.Z, ly = (k & 2) == 0 ? box.Y : box.W;
                            float wx = b.A * lx + b.B * ly + b.WorldX, wy = b.C * lx + b.D * ly + b.WorldY;
                            if (wx < sx0) sx0 = wx; if (wx > sx1) sx1 = wx; if (wy < sy0) sy0 = wy; if (wy > sy1) sy1 = wy;
                        }
                        bx0 = MathF.Min(bx0, sx0); by0 = MathF.Min(by0, sy0); bx1 = MathF.Max(bx1, sx1); by1 = MathF.Max(by1, sy1);
                        if (Outside(sx0, sy0, sx1, sy1)) Culled++;
                        else if (tint.A > 0) AddShape(shape, slot.Bone, tint, slot, clipping);
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    case EffectAttachment effect:
                    {
                        if (_seg.Count > 0) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                        AddEffect(skeleton, slot, effect, ref bx0, ref by0, ref bx1, ref by1);
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    case ParticleEffectAttachment particles:
                    {
                        if (_seg.Count > 0) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
                        AddParticles(skeleton, slot, particles);
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    case TextAttachment text:
                    {
                        var tint = skeleton.Color * slot.Color;
                        if (tint.A > 0) AddText(skeleton, slot, text, tint, clipping, ref bx0, ref by0, ref bx1, ref by1);
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    case NestedSkeletonAttachment when slot.Nested != null || (slot.Repeating && slot.Repeats.Count > 0):
                    {
                        // Drawn in place, tinted by this skeleton and slot. A clip range of this skeleton does not cut it.
                        // The clip outline is kept in a reused buffer (one per nesting depth) while the part draws.
                        float[]? saved = null;
                        if (clipping)
                        {
                            while (_clipSaves.Count <= _nestDepth) _clipSaves.Add(new float[64]);
                            if (_clipSaves[_nestDepth].Length < _clipPoly.Length) _clipSaves[_nestDepth] = new float[_clipPoly.Length];
                            saved = _clipSaves[_nestDepth];
                            Array.Copy(_clipPoly, saved, _clipPoly.Length);
                            _clipper.End();
                        }
                        _nestDepth++;
                        var tint = skeleton.Color * slot.Color;
                        // the part is clipped as its slot is (a list in a scrolling box)
                        bool oOn = _outerOn; float o0 = _ox0, o1 = _oy0, o2 = _ox1, o3 = _oy1;
                        _outerOn = _scissorOn; _ox0 = _sx0; _oy0 = _sy0; _ox1 = _sx1; _oy1 = _sy1;
                        if (slot.Repeating) for (int i338 = 0; i338 < slot.Repeats.Count; i338++) { var p = slot.Repeats[i338]; { AddTinted(p.Skeleton, tint); Grow(p.Skeleton); } }
                        else { AddTinted(slot.Nested!, tint); Grow(slot.Nested!); }
                        void Grow(SkeletonInstance n)
                        {
                            var nb = n.DrawnBounds;
                            if (nb.Z < nb.X) return;
                            bx0 = MathF.Min(bx0, nb.X); by0 = MathF.Min(by0, nb.Y); bx1 = MathF.Max(bx1, nb.Z); by1 = MathF.Max(by1, nb.W);
                        }
                        _nestDepth--;
                        _outerOn = oOn; _ox0 = o0; _oy0 = o1; _ox1 = o2; _oy1 = o3;
                        _scissorOn = _outerOn;
                        if (saved != null)
                        {
                            if (_clipPoly.Length < clipVerts * 2) _clipPoly = new float[saved.Length];
                            Array.Copy(saved, _clipPoly, clipVerts * 2);
                            _clipper.Begin(_clipPoly, clipVerts, clipInverse);
                            _clipStamp = Stamp(_clipPoly.AsSpan(0, clipVerts * 2), clipInverse);
                        }
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    default:
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                }
                {
                    float ax0 = float.MaxValue, ay0 = float.MaxValue, ax1 = float.MinValue, ay1 = float.MinValue;
                    Box(positions, ref ax0, ref ay0, ref ax1, ref ay1);
                    bx0 = MathF.Min(bx0, ax0); by0 = MathF.Min(by0, ay0); bx1 = MathF.Max(bx1, ax1); by1 = MathF.Max(by1, ay1);
                    if (Outside(ax0, ay0, ax1, ay1))
                    {
                        Culled++;
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                }
                var light = skeleton.Color * slot.Color * attColor;
                if (light.A <= 0f)
                {
                    if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                    continue;
                }
                uint lightPacked = light.Pack();
                var dark = slot.HasDark ? slot.DarkColor : Rgba.Black;
                dark.A = slot.Data.Blend == SlotBlend.Additive ? 0f : 1f;
                uint darkPacked = dark.Pack();
                var blend = slot.Data.Blend switch
                {
                    SlotBlend.Multiply => BlendState.Multiply,
                    SlotBlend.Screen => BlendState.Screen,
                    _ => BlendState.Normal,
                };
                if (clipping)
                {
                    _clipper.Clip(positions, uvs, indices);
                    if (_clipper.Indices.Length > 0)
                    {
                        AddTriangles(region?.Page, blend, _clipper.Positions, _clipper.Uvs, _clipper.Indices, lightPacked, darkPacked);
                        ClippedTriangles += _clipper.Indices.Length / 3;
                    }
                }
                else AddTriangles(region?.Page, blend, positions, uvs, indices, lightPacked, darkPacked);
                if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
            }
            if (_seg.Count > 0) FlushSegment(ref bx0, ref by0, ref bx1, ref by1);
            _clipper.End();
            _layerMode = SlotBlend.Normal; _layerKey = 0; _glow = 0; _lit = false;
            AddScrollBars(skeleton);
            _scissorOn = false;
            skeleton.DrawnBounds = bx0 <= bx1 ? new System.Numerics.Vector4(bx0, by0, bx1, by1) : default;
        }

        /// <summary>
        /// The shape's mesh cut by the clip in force, in the shape's bone space: from the shape's cache while the clip has
        /// the same place relative to the bone (always, when both are on one bone), else cut now and kept. Null when the cut
        /// would not fit one piece (the shape is then drawn the usual way).
        /// </summary>
        VectorMesh? CutLocal(ShapeAttachment shape, VectorMesh sm, Bone bone)
        {
            var clip = _clipAtt!;
            var cb = _clipSlot!.Bone;
            // R: the clip bone's space to the shape bone's space
            float ra = 1, rb = 0, rc = 0, rd = 1, rx = 0, ry = 0;
            if (cb != bone)
            {
                float det = bone.A * bone.D - bone.B * bone.C;
                if (MathF.Abs(det) < 1e-12f) return null;
                float ia = bone.D / det, ib = -bone.B / det, ic = -bone.C / det, id = bone.A / det;
                ra = ia * cb.A + ib * cb.C; rb = ia * cb.B + ib * cb.D; rc = ic * cb.A + id * cb.C; rd = ic * cb.B + id * cb.D;
                float tx = cb.WorldX - bone.WorldX, ty = cb.WorldY - bone.WorldY;
                rx = ia * tx + ib * ty; ry = ic * tx + id * ty;
            }
            lock (shape.ClipCuts)
            {
                bool cutBefore = false;
                for (int i = 0; i < shape.ClipCuts.Count; i++)
                {
                    var c = shape.ClipCuts[i];
                    if (c.Source != sm || c.Clip != clip) continue;
                    if (MathF.Abs(c.A - ra) < 1e-4f && MathF.Abs(c.B - rb) < 1e-4f && MathF.Abs(c.C - rc) < 1e-4f
                        && MathF.Abs(c.D - rd) < 1e-4f && MathF.Abs(c.X - rx) < 1e-3f && MathF.Abs(c.Y - ry) < 1e-3f)
                        return c.Result;
                    cutBefore = true;
                }
                // cut before in another place: the clip moves against the shape - no cut is kept, the shape is clipped where it
                // is drawn (that path reuses its buffers)
                if (cutBefore) return null;
            }
            int n = clip.VertexCount;
            if (_localPoly.Length < n * 2) _localPoly = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                float x = clip.Vertices[i * 2], y = clip.Vertices[i * 2 + 1];
                _localPoly[i * 2] = ra * x + rb * y + rx; _localPoly[i * 2 + 1] = rc * x + rd * y + ry;
            }
            _localClipper.Begin(_localPoly, n, clip.Inverse);
            var box = sm.Bounds;
            VectorMesh? result;
            if (_localClipper.Drops(box.X, box.Y, box.Z, box.W)) result = Nothing;
            else if (_localClipper.Keeps(box.X, box.Y, box.Z, box.W)) result = sm;
            else
            {
                const int stride = 10;
                int vc = sm.VertexCount;
                if (_inter.Length < vc * stride) Array.Resize(ref _inter, vc * stride);
                for (int i = 0; i < vc; i++)
                {
                    int o = i * stride;
                    var col = sm.Colors[i]; var dk = sm.Darks[i];
                    _inter[o] = sm.Positions[i * 2]; _inter[o + 1] = sm.Positions[i * 2 + 1]; _inter[o + 2] = sm.Uvs[i * 2]; _inter[o + 3] = sm.Uvs[i * 2 + 1];
                    _inter[o + 4] = col.R; _inter[o + 5] = col.G; _inter[o + 6] = col.B; _inter[o + 7] = col.A; _inter[o + 8] = dk.R; _inter[o + 9] = dk.A;
                }
                _cutV.Clear(); _cutI.Clear();
                var indices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sm.Indices);
                const int chunk = 3 * 4096;
                for (int from = 0; from < indices.Length; from += chunk)
                {
                    _localClipper.ClipInterleaved(_inter.AsSpan(0, vc * stride), stride, indices.Slice(from, Math.Min(chunk, indices.Length - from)));
                    int baseV = _cutV.Count / stride;
                    for (int i472 = 0; i472 < _localClipper.InterleavedVertices.Length; i472++) { var f = _localClipper.InterleavedVertices[i472]; _cutV.Add(f); }
                    for (int i473 = 0; i473 < _localClipper.Indices.Length; i473++) { var i = _localClipper.Indices[i473]; _cutI.Add((ushort)(i + baseV)); }
                    ClippedTriangles += _localClipper.Indices.Length / 3;
                }
                result = _cutV.Count / stride > MaxVerticesPerRun ? null : VectorMesh.FromInterleaved(_cutV, stride, _cutI);
            }
            _localClipper.End();
            if (result == null) return null;
            lock (shape.ClipCuts)
            {
                if (shape.ClipCuts.Count >= 8) shape.ClipCuts.RemoveAt(0);
                shape.ClipCuts.Add(new ShapeAttachment.ClipCut { Source = sm, Clip = clip, A = ra, B = rb, C = rc, D = rd, X = rx, Y = ry, Result = result });
            }
            return result;
        }

        /// <summary>The gathered static shapes as one block run (or culled as a whole when its box is off the view).</summary>
        void FlushSegment(ref float bx0, ref float by0, ref float bx1, ref float by1)
        {
            var block = StaticBlock.For(_seg);
            var b = _segBone!;
            var box = block.Bounds;
            float sx0 = float.MaxValue, sy0 = float.MaxValue, sx1 = float.MinValue, sy1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float lx = (k & 1) == 0 ? box.X : box.Z, ly = (k & 2) == 0 ? box.Y : box.W;
                float wx = b.A * lx + b.B * ly + b.WorldX, wy = b.C * lx + b.D * ly + b.WorldY;
                if (wx < sx0) sx0 = wx; if (wx > sx1) sx1 = wx; if (wy < sy0) sy0 = wy; if (wy > sy1) sy1 = wy;
            }
            bx0 = MathF.Min(bx0, sx0); by0 = MathF.Min(by0, sy0); bx1 = MathF.Max(bx1, sx1); by1 = MathF.Max(by1, sy1);
            if (Outside(sx0, sy0, sx1, sy1)) Culled += _seg.Count;
            else
            {
                _runs.Add(new DrawRun
                {
                    Page = GradientRamps.Page, Blend = _segBlend, VertexStart = VertexCount, IndexStart = IndexCount, Block = block,
                    A = b.A, B = b.B, C = b.C, D = b.D, X = b.WorldX, Y = b.WorldY,
                });
                StaticVertices += block.Vertices.Length;
            }
            _seg.Clear(); _segVerts = 0; _segBone = null;
        }

        /// <summary>A vector shape: its cached triangles (made again when the pixel density changes much) moved by the bone and tinted.</summary>
        int _clipStamp;

        /// <summary>The shape density for a bone: screen pixels per shape unit, in steps of half an octave.</summary>
        float Density(Bone bone)
        {
            float boneScale = MathF.Sqrt(MathF.Abs(bone.A * bone.D - bone.B * bone.C));
            return MathF.Pow(2, MathF.Round(MathF.Log2(MathF.Max(boneScale * PixelsAt(bone.WorldX, bone.WorldY), 1e-4f)) * 2) / 2);
        }

        static int Stamp(ReadOnlySpan<float> poly, bool inverse)
        {
            var h = new HashCode();
            for (int i528 = 0; i528 < poly.Length; i528++) { var f = poly[i528]; h.Add(f); }
            h.Add(inverse);
            return h.ToHashCode();
        }

        /// <summary>What a slot's shape drew last frame, and what it depended on.</summary>
        sealed class ShapeDrawn
        {
            public VectorMesh? Mesh;
            public float A, B, C, D, X, Y;
            public uint Tint;
            public int Stamp, Blend, Clipped, MeshStamp;
            public DrawVertex[] V = Array.Empty<DrawVertex>();
            public ushort[] I = Array.Empty<ushort>();
            public int VCount, ICount;
        }

        /// <summary>
        /// A shape whose mesh, bone, tint, blend and clip are as last frame produces the same vertices: they are copied as
        /// they are (a prop that does not move costs a block copy). Otherwise it is drawn and the result kept.
        /// </summary>
        void AddShape(ShapeAttachment shape, Bone bone, Rgba tint, SkeletonSlot slot, bool clipping)
        {
            var mesh = shape.MeshFor(Density(bone));
            var d = slot.ShapeDrawn as ShapeDrawn ?? (ShapeDrawn)(slot.ShapeDrawn = new ShapeDrawn());
            uint tintKey = tint.Pack();
            int stamp = clipping ? _clipStamp : 0, blendKey = (int)slot.Data.Blend;
            if (d.Mesh == mesh && d.MeshStamp == mesh.Stamp && d.A == bone.A && d.B == bone.B && d.C == bone.C && d.D == bone.D && d.X == bone.WorldX && d.Y == bone.WorldY
                && d.Tint == tintKey && d.Stamp == stamp && d.Blend == blendKey)
            {
                Replay(d, slot);
                return;
            }
            int v0 = VertexCount, i0 = IndexCount, runs0 = _runs.Count, clipped0 = ClippedTriangles;
            AddShapeNow(shape, bone, tint, slot, clipping);
            // Keep it, when it went into one run (a shape split over several runs is drawn each time).
            int newRuns = _runs.Count - runs0;
            d.Mesh = null;
            if (VertexCount == v0 || newRuns > 1 || (newRuns == 1 && _runs[^1].VertexStart != v0)) return;
            int runStart = _runs[^1].VertexStart;
            d.VCount = VertexCount - v0; d.ICount = IndexCount - i0;
            if (d.V.Length < d.VCount) d.V = new DrawVertex[d.VCount];
            if (d.I.Length < d.ICount) d.I = new ushort[d.ICount];
            Array.Copy(_vertices, v0, d.V, 0, d.VCount);
            int shift = v0 - runStart;
            for (int i = 0; i < d.ICount; i++) d.I[i] = (ushort)(_indices[i0 + i] - shift);
            d.Mesh = mesh; d.A = bone.A; d.B = bone.B; d.C = bone.C; d.D = bone.D; d.X = bone.WorldX; d.Y = bone.WorldY;
            d.Tint = tintKey; d.Stamp = stamp; d.Blend = blendKey; d.Clipped = ClippedTriangles - clipped0; d.MeshStamp = mesh.Stamp;
        }

        void Replay(ShapeDrawn d, SkeletonSlot slot)
        {
            var blend = slot.Data.Blend switch { SlotBlend.Multiply => BlendState.Multiply, SlotBlend.Screen => BlendState.Screen, _ => BlendState.Normal };
            int runIndex = _runs.Count - 1;
            if (!JoinsLast(GradientRamps.Page, blend, d.VCount))
            {
                _runs.Add(new DrawRun { Page = GradientRamps.Page, Blend = blend, VertexStart = VertexCount, IndexStart = IndexCount, Layer = _layerMode, LayerKey = _layerKey, Glow = _glow, GlowRadius = _glowRadius, Lit = _lit,
                    Scissor = _scissorOn, ScissorX0 = _sx0, ScissorY0 = _sy0, ScissorX1 = _sx1, ScissorY1 = _sy1 });
                runIndex++;
            }
            var run = _runs[runIndex];
            EnsureCapacity(VertexCount + d.VCount, IndexCount + d.ICount);
            Array.Copy(d.V, 0, _vertices, VertexCount, d.VCount);
            int baseIndex = run.VertexCount;
            for (int i = 0; i < d.ICount; i++) _indices[IndexCount + i] = (ushort)(baseIndex + d.I[i]);
            VertexCount += d.VCount; IndexCount += d.ICount;
            run.VertexCount += d.VCount; run.IndexCount += d.ICount;
            _runs[runIndex] = run;
            ClippedTriangles += d.Clipped;
        }

        void AddShapeNow(ShapeAttachment shape, Bone bone, Rgba tint, SkeletonSlot slot, bool clipping)
        {
            float boneScale = MathF.Sqrt(MathF.Abs(bone.A * bone.D - bone.B * bone.C));
            float ppu = MathF.Max(boneScale * PixelsAt(bone.WorldX, bone.WorldY), 1e-4f);
            // one cache per density step of half an octave (a step's smooth edge stays within 0.7 .. 1 pixel)
            float bucket = MathF.Pow(2, MathF.Round(MathF.Log2(ppu) * 2) / 2);
            var mesh = shape.MeshFor(bucket);
            int n = mesh.VertexCount;
            if (n == 0) return;
            if (_world.Length < n * 2) Array.Resize(ref _world, n * 2);
            if (_uvs.Length < n * 2) Array.Resize(ref _uvs, n * 2);
            if (_vpacked.Length < n) { Array.Resize(ref _vpacked, n); Array.Resize(ref _dpacked, n); }
            bool additive = slot.Data.Blend == SlotBlend.Additive;
            bool plain = tint.R == 1 && tint.G == 1 && tint.B == 1 && tint.A == 1 && !additive;
            var positions = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Positions);
            float A = bone.A, B = bone.B, C = bone.C, D = bone.D, wx = bone.WorldX, wy = bone.WorldY;
            for (int i = 0; i < n * 2; i += 2)
            {
                float x = positions[i], y = positions[i + 1];
                _world[i] = A * x + B * y + wx;
                _world[i + 1] = C * x + D * y + wy;
            }
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Uvs).CopyTo(_uvs);
            if (plain)
            {
                // untinted (the usual case): the colours packed when the shape was built are copied as they are
                mesh.PackedLights.AsSpan(0, n).CopyTo(_vpacked);
                mesh.PackedDarks.AsSpan(0, n).CopyTo(_dpacked);
            }
            else
                for (int i = 0; i < n; i++)
                {
                    _vpacked[i] = (mesh.Colors[i] * tint).Pack();
                    var dk = mesh.Darks[i];
                    if (additive && dk.A == 1f) dk.A = 0f;        // (a radial gradient keeps its own mark and draws normally)
                    _dpacked[i] = dk.Pack();
                }
            var blend = slot.Data.Blend switch { SlotBlend.Multiply => BlendState.Multiply, SlotBlend.Screen => BlendState.Screen, _ => BlendState.Normal };
            var allIndices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Indices);
            if (!clipping)
            {
                var s640 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Pieces);
                for (int i640 = 0; i640 < s640.Length; i640++)
                { var (vs, vc, ist, ic) = s640[i640];
                    AddTriangles(GradientRamps.Page, blend, _world.AsSpan(vs * 2, vc * 2), _uvs.AsSpan(vs * 2, vc * 2), allIndices.Slice(ist, ic), _vpacked.AsSpan(vs, vc), _dpacked.AsSpan(vs, vc));
                }
                return;
            }
            // Clipped: the clipper carries two numbers per vertex, so it runs three times on the same triangles (texture
            // coordinates, then red / green, then blue / alpha) and the colours come out exactly interpolated.
            // A shape wholly inside the clip (or wholly cut away) needs no clipping: the usual case for most of a scene.
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < n; i++) { float x = _world[i * 2], y = _world[i * 2 + 1]; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (_clipper.Drops(x0, y0, x1, y1)) return;
            if (_clipper.Keeps(x0, y0, x1, y1))
            {
                var s652 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Pieces);
                for (int i652 = 0; i652 < s652.Length; i652++)
                { var (vs, vc, ist, ic) = s652[i652];
                    AddTriangles(GradientRamps.Page, blend, _world.AsSpan(vs * 2, vc * 2), _uvs.AsSpan(vs * 2, vc * 2), allIndices.Slice(ist, ic), _vpacked.AsSpan(vs, vc), _dpacked.AsSpan(vs, vc));
                }
                return;
            }
            // Clipped in one pass with everything a vertex carries: x, y, u, v, light r g b a, dark r a.
            const int stride = 10;
            if (_inter.Length < n * stride) Array.Resize(ref _inter, n * stride);
            for (int i = 0; i < n; i++)
            {
                var c = mesh.Colors[i] * tint;
                var dk = mesh.Darks[i];
                if (additive && dk.A == 1f) dk.A = 0f;
                int o = i * stride;
                _inter[o] = _world[i * 2]; _inter[o + 1] = _world[i * 2 + 1]; _inter[o + 2] = _uvs[i * 2]; _inter[o + 3] = _uvs[i * 2 + 1];
                _inter[o + 4] = c.R; _inter[o + 5] = c.G; _inter[o + 6] = c.B; _inter[o + 7] = c.A; _inter[o + 8] = dk.R; _inter[o + 9] = dk.A;
            }
            // In chunks of triangles: the clipper gives each piece its own corners, so a big shape could outgrow one run.
            const int chunk = 3 * 4096;
            var s670 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Pieces);
            for (int i670 = 0; i670 < s670.Length; i670++)
            {
                var (vs, vc, ist, ic) = s670[i670];
                for (int from = 0; from < ic; from += chunk)
                {
                    _clipper.ClipInterleaved(_inter.AsSpan(vs * stride, vc * stride), stride, allIndices.Slice(ist + from, Math.Min(chunk, ic - from)));
                    var outV = _clipper.InterleavedVertices;
                    int m = outV.Length / stride;
                    if (m == 0) continue;
                    if (_world2.Length < m * 2) { Array.Resize(ref _world2, m * 2); Array.Resize(ref _uv2, m * 2); }
                    if (_vpacked.Length < m) { Array.Resize(ref _vpacked, m); Array.Resize(ref _dpacked, m); }
                    for (int i = 0; i < m; i++)
                    {
                        int o = i * stride;
                        _world2[i * 2] = outV[o]; _world2[i * 2 + 1] = outV[o + 1]; _uv2[i * 2] = outV[o + 2]; _uv2[i * 2 + 1] = outV[o + 3];
                        _vpacked[i] = new Rgba(outV[o + 4], outV[o + 5], outV[o + 6], outV[o + 7]).Pack();
                        _dpacked[i] = new Rgba(outV[o + 8], 0, 0, outV[o + 9]).Pack();
                    }
                    AddTriangles(GradientRamps.Page, blend, _world2.AsSpan(0, m * 2), _uv2.AsSpan(0, m * 2), _clipper.Indices, _vpacked.AsSpan(0, m), _dpacked.AsSpan(0, m));
                    ClippedTriangles += _clipper.Indices.Length / 3;
                }
            }
        }

        /// <summary>Appends triangles with a light and a dark colour per vertex (packed).</summary>
        public void AddTriangles(TexturePage? page, BlendState blend, ReadOnlySpan<float> positions, ReadOnlySpan<float> uvs,
                                 ReadOnlySpan<ushort> indices, ReadOnlySpan<uint> lights, ReadOnlySpan<uint> darks)
        {
            int start = VertexCount;
            AddTriangles(page, blend, positions, uvs, indices, 0u, 0u);
            for (int i = 0; i < lights.Length && start + i < VertexCount; i++) { _vertices[start + i].Light = lights[i]; _vertices[start + i].Dark = darks[i]; }
        }

        /// <summary>Appends triangles (positions and uvs as x, y pairs) with one colour pair.</summary>
        public void AddTriangles(TexturePage? page, BlendState blend, ReadOnlySpan<float> positions, ReadOnlySpan<float> uvs,
                                 ReadOnlySpan<ushort> indices, uint light, uint dark)
        {
            int vcount = positions.Length / 2;
            if (vcount == 0 || indices.Length == 0) return;
            if (vcount > MaxVerticesPerRun) throw new ArgumentException("too many vertices in one attachment");

            int runIndex = _runs.Count - 1;
            if (!JoinsLast(page, blend, vcount))
            {
                _runs.Add(new DrawRun { Page = page, Blend = blend, VertexStart = VertexCount, IndexStart = IndexCount, Layer = _layerMode, LayerKey = _layerKey, Glow = _glow, GlowRadius = _glowRadius, Lit = _lit,
                    Scissor = _scissorOn, ScissorX0 = _sx0, ScissorY0 = _sy0, ScissorX1 = _sx1, ScissorY1 = _sy1 });
                runIndex++;
            }
            var run = _runs[runIndex];

            EnsureCapacity(VertexCount + vcount, IndexCount + indices.Length);
            int baseIndex = run.VertexCount;
            for (int i = 0; i < vcount; i++)
            {
                ref var v = ref _vertices[VertexCount + i];
                v.X = positions[i * 2]; v.Y = positions[i * 2 + 1];
                v.U = uvs[i * 2]; v.V = uvs[i * 2 + 1];
                v.Light = light; v.Dark = dark;
            }
            for (int i = 0; i < indices.Length; i++) _indices[IndexCount + i] = (ushort)(baseIndex + indices[i]);

            VertexCount += vcount;
            IndexCount += indices.Length;
            run.VertexCount += vcount;
            run.IndexCount += indices.Length;
            _runs[runIndex] = run;
        }

        void EnsureCapacity(int vertices, int indices)
        {
            if (vertices > _vertices.Length) Array.Resize(ref _vertices, Math.Max(vertices, _vertices.Length * 2));
            if (indices > _indices.Length) Array.Resize(ref _indices, Math.Max(indices, _indices.Length * 2));
        }
    }
}
