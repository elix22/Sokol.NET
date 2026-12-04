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
    }

    /// <summary>
    /// What the core hands a renderer: vertices in world space, 16-bit indices, and runs that share a texture and a
    /// blend state. A game with its own renderer can draw this list itself. Reused frame to frame without allocating.
    /// </summary>
    public sealed class DrawList
    {
        public const int MaxVerticesPerRun = 65535;

        DrawVertex[] _vertices = new DrawVertex[1024];
        ushort[] _indices = new ushort[1536];
        readonly List<DrawRun> _runs = new();

        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }
        public ReadOnlySpan<DrawVertex> Vertices => _vertices.AsSpan(0, VertexCount);
        public ReadOnlySpan<ushort> Indices => _indices.AsSpan(0, IndexCount);
        public IReadOnlyList<DrawRun> Runs => _runs;

        public void Clear() { VertexCount = 0; IndexCount = 0; ClippedTriangles = 0; _runs.Clear(); }

        /// <summary>Triangles that came out of clipping since the last <see cref="Clear"/>.</summary>
        public int ClippedTriangles { get; private set; }

        static readonly ushort[] QuadIndices = { 0, 1, 2, 2, 3, 0 };

        /// <summary>Appends a skeleton's visible attachments in draw order. Call after its world transforms are up to date.</summary>
        float[] _world = new float[256], _uvs = new float[256];
        readonly float[] _quad = new float[8], _quadUv = new float[8], _offs = new float[8];

        readonly TriangleClipper _clipper = new();
        float[] _clipPoly = new float[64];

        void AddTinted(SkeletonInstance nested, Rgba tint)
        {
            var keep = nested.Color;
            nested.Color = keep * tint;
            Add(nested);
            nested.Color = keep;
        }

        public void Add(SkeletonInstance skeleton)
        {
            float[] quad = _quad, quadUv = _quadUv, offs = _offs;
            SlotData? clipEnd = null;
            bool clipping = false;
            int clipVerts = 0;
            bool clipInverse = false;
            foreach (var slot in skeleton.DrawOrder)
            {
                if (!slot.Bone.Active || !skeleton.ShownBySolo(slot)) continue;
                if (slot.Attachment is ClipAttachment clip)
                {
                    if (_clipPoly.Length < clip.VertexCount * 2) _clipPoly = new float[clip.VertexCount * 2];
                    clip.ComputeWorldVertices(slot, _clipPoly);
                    _clipper.Begin(_clipPoly, clip.VertexCount, clip.Inverse);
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
                    case NestedSkeletonAttachment when slot.Nested != null || (slot.Repeating && slot.Repeats.Count > 0):
                    {
                        // Drawn in place, tinted by this skeleton and slot. A clip range of this skeleton does not cut it.
                        float[]? clipCopy = clipping ? (float[])_clipPoly.Clone() : null;
                        if (clipping) _clipper.End();
                        var tint = skeleton.Color * slot.Color;
                        if (slot.Repeating) foreach (var p in slot.Repeats) AddTinted(p.Skeleton, tint);
                        else AddTinted(slot.Nested!, tint);
                        if (clipCopy != null) { _clipPoly = clipCopy; _clipper.Begin(_clipPoly, clipVerts, clipInverse); }
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
                    }
                    default:
                        if (clipping && clipEnd != null && slot.Data == clipEnd) { clipping = false; _clipper.End(); }
                        continue;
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
            _clipper.End();
        }

        /// <summary>Appends triangles (positions and uvs as x, y pairs) with one colour pair.</summary>
        public void AddTriangles(TexturePage? page, BlendState blend, ReadOnlySpan<float> positions, ReadOnlySpan<float> uvs,
                                 ReadOnlySpan<ushort> indices, uint light, uint dark)
        {
            int vcount = positions.Length / 2;
            if (vcount == 0 || indices.Length == 0) return;
            if (vcount > MaxVerticesPerRun) throw new ArgumentException("too many vertices in one attachment");

            int runIndex = _runs.Count - 1;
            if (runIndex < 0 || _runs[runIndex].Page != page || _runs[runIndex].Blend != blend
                || _runs[runIndex].VertexCount + vcount > MaxVerticesPerRun)
            {
                _runs.Add(new DrawRun { Page = page, Blend = blend, VertexStart = VertexCount, IndexStart = IndexCount });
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
