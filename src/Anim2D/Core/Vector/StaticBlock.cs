using System;
using System.Collections.Generic;
using System.Numerics;

namespace Anim2D
{
    /// <summary>
    /// Vector shapes drawn one after another on the same bone, untinted and unclipped, as one block of triangles in the
    /// bone's own space. A block is made once and shared by every skeleton that shows the same shapes at the same detail;
    /// a renderer that keeps it on the GPU draws it with the bone's transform, so moving it costs no vertex work at all
    /// (<see cref="DrawList.StaticShapes"/>).
    /// </summary>
    public sealed class StaticBlock
    {
        internal readonly VectorMesh[] Members;
        public readonly DrawVertex[] Vertices;
        public readonly ushort[] Indices;
        /// <summary>The block's box in its bone's space: min x, min y, max x, max y.</summary>
        public readonly Vector4 Bounds;

        /// <summary>The renderer's handles for the block's GPU copy (0 = none yet), and the frame it was last drawn in.</summary>
        public uint GpuVertices, GpuIndices;
        public long LastDrawn;

        StaticBlock(List<VectorMesh> members)
        {
            Members = members.ToArray();
            int nv = 0, ni = 0;
            var s29 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(members);
            for (int i29 = 0; i29 < s29.Length; i29++) { var m = s29[i29]; { nv += m.VertexCount; ni += m.Indices.Count; } }
            Vertices = new DrawVertex[nv];
            Indices = new ushort[ni];
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            int v = 0, i = 0;
            var s34 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(members);
            for (int i34 = 0; i34 < s34.Length; i34++)
            {
                var m = s34[i34];
                for (int k = 0; k < m.VertexCount; k++)
                {
                    ref var d = ref Vertices[v + k];
                    d.X = m.Positions[k * 2]; d.Y = m.Positions[k * 2 + 1];
                    d.U = m.Uvs[k * 2]; d.V = m.Uvs[k * 2 + 1];
                    d.Light = m.PackedLights[k]; d.Dark = m.PackedDarks[k];
                }
                for (int k = 0; k < m.Indices.Count; k++) Indices[i + k] = (ushort)(m.Indices[k] + v);
                var b = m.Bounds;
                if (m.VertexCount > 0) { x0 = MathF.Min(x0, b.X); y0 = MathF.Min(y0, b.Y); x1 = MathF.Max(x1, b.Z); y1 = MathF.Max(y1, b.W); }
                v += m.VertexCount; i += m.Indices.Count;
            }
            Bounds = x0 <= x1 ? new Vector4(x0, y0, x1, y1) : default;
        }

        /// <summary>The block of these meshes in this order (made when first asked for). Meshes come from one draw at one detail each.</summary>
        internal static StaticBlock For(List<VectorMesh> members)
        {
            var first = members[0];
            lock (first.Blocks)    // batch workers may ask for the same block at once
            {
                var s57 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(first.Blocks);
                for (int i57 = 0; i57 < s57.Length; i57++)
                {
                    var b = s57[i57];
                    if (b.Members.Length != members.Count) continue;
                    bool same = true;
                    for (int k = 1; k < members.Count && same; k++) same = ReferenceEquals(b.Members[k], members[k]);
                    if (same) return b;
                }
                var made = new StaticBlock(members);
                first.Blocks.Add(made);
                return made;
            }
        }
    }
}
