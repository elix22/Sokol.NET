// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/debug_shapes.h + debug_shapes.c.
//
// Box3D -> gfx geometry-registry bridge for shapes with intrinsic
// topology (hulls, triangle meshes, heightfields).
//
// Each Acquire* function checks the registry for an existing entry under
// the Box3D struct's `hash` field (computed by Box3D at construction) and,
// on miss, builds a flat-shaded triangle list and registers it. On hit
// the existing entry's refcount is bumped. Symmetric Release* via the
// returned MeshHandle goes through ReleaseMeshReference directly.
//
// All three builders emit duplicated vertices (one per triangle corner)
// so the per-vertex normal is the face normal, flat shading falls out
// of the rasterizer without any extra shader logic. This costs ~3x the
// vertex memory of a deduplicated mesh, acceptable at this scale.
//
// Builders run from createDebugShape callbacks (Box3D path). They are NOT hot-path,
// running once per distinct geometry per renderer session, so transient build
// buffers use NativeMemory alloc/free rather than the frame arena.
//
// The data structs come in as `in` (by reference, like the Box3D bindings' own `in b3HullData`),
// so a caller holding a b3HullData* passes `*hull` and the port takes its address with `fixed`.
// Box3D's hull/mesh/heightfield data are variable-size blobs addressed by offsets from the
// struct start, so the reference MUST be the original native struct, never a copy.

using System.Runtime.InteropServices;

namespace Box3DSamples;

public static unsafe partial class DebugShapes
{
    // vertex/index buffer construction helpers

    private struct BuildBuffer
    {
        public MeshVertex* vertices;
        public int vertexCount;
        public int vertexCapacity;

        public uint* indices;
        public int indexCount;
        public int indexCapacity;
    }

    // Edge build record. Stored only on the CPU during shape acquire, sorted
    // and deduplicated in place, then expanded into EdgeVertex pairs at upload
    // time. `v0 < v1` after canonicalization so duplicate edges from adjacent
    // triangles compare equal regardless of which triangle emitted them.
    private struct EdgeRecord
    {
        public uint v0;
        public uint v1;
        public uint flags;
    }

    private struct EdgeBuilder
    {
        public EdgeRecord* edges;
        public int count;
        public int capacity;
    }

    // Render class carried in the edge flag. Convex must stay 1 so hull edges
    // (which emit 1u directly) keep their color. Concave stays 0 to match the
    // old binary flag value.
    private const uint EDGE_CONCAVE = 0;
    private const uint EDGE_CONVEX = 1;
    private const uint EDGE_FLAT = 2;

    // Collapse Box3D's two-bit edge flags to a render class. Concave bit clear
    // means convex, a true convex edge or an open boundary with neither bit.
    // Both bits set means nearly coplanar.
    private static uint ClassifyEdge(byte flags, b3MeshEdgeFlags concaveBit, b3MeshEdgeFlags inverseBit)
    {
        if ((flags & (int)concaveBit) != 0)
        {
            return (flags & (int)inverseBit) != 0 ? EDGE_FLAT : EDGE_CONCAVE;
        }
        return EDGE_CONVEX;
    }

    // Dedup priority when two adjacent triangles disagree on a shared edge. They
    // normally agree, this only matters at non-manifold joints. Convex wins as the
    // most prominent feature, then concave, then flat.
    private static uint EdgeClassRank(uint c)
    {
        if (c == EDGE_CONVEX)
        {
            return 2;
        }
        if (c == EDGE_CONCAVE)
        {
            return 1;
        }
        return 0;
    }

    private static bool EdgeBuilderReserve(ref EdgeBuilder b, int extra)
    {
        int need = b.count + extra;
        if (need <= b.capacity)
        {
            return true;
        }
        int newCap = b.capacity == 0 ? 64 : b.capacity;
        while (newCap < need)
        {
            newCap *= 2;
        }
        EdgeRecord* grown = (EdgeRecord*)NativeMemory.Realloc(b.edges, (nuint)newCap * (nuint)sizeof(EdgeRecord));
        if (grown == null)
        {
            SLog.Error($"error: edge buffer realloc failed (cap={newCap})", "box3d");
            return false;
        }
        b.edges = grown;
        b.capacity = newCap;
        return true;
    }

    private static void EdgeBuilderFree(ref EdgeBuilder b)
    {
        NativeMemory.Free(b.edges);
        b.edges = null;
        b.count = 0;
        b.capacity = 0;
    }

    // Push one canonicalized edge into the builder. Returns false on OOM.
    private static bool EmitEdge(ref EdgeBuilder b, uint a, uint c, uint flag)
    {
        if (!EdgeBuilderReserve(ref b, 1))
        {
            return false;
        }
        EdgeRecord* r = &b.edges[b.count++];
        if (a <= c)
        {
            r->v0 = a;
            r->v1 = c;
        }
        else
        {
            r->v0 = c;
            r->v1 = a;
        }
        r->flags = flag;
        return true;
    }

    // Expand a sorted, deduplicated EdgeRecord array into the EdgeVertex pair
    // layout the geometry registry wants. Two consecutive EdgeVertex entries per
    // edge (the two endpoints), each carrying the same `flags`. Returns null on
    // OOM (caller treats as "no edges").
    private static EdgeVertex* ExpandEdgesForUpload(EdgeRecord* edges, int edgeCount, b3Vec3* vertices)
    {
        if (edgeCount == 0)
        {
            return null;
        }

        EdgeVertex* output = (EdgeVertex*)NativeMemory.Alloc((nuint)(2 * edgeCount) * (nuint)sizeof(EdgeVertex));
        if (output == null)
        {
            SLog.Error($"error: edge upload buffer alloc failed (edges={edgeCount})", "box3d");
            return null;
        }

        for (int i = 0; i < edgeCount; ++i)
        {
            EdgeRecord r = edges[i];
            b3Vec3 a = vertices[r.v0];
            b3Vec3 c = vertices[r.v1];
            float flagF = (float)r.flags;
            output[2 * i + 0].position[0] = a.x;
            output[2 * i + 0].position[1] = a.y;
            output[2 * i + 0].position[2] = a.z;
            output[2 * i + 0].flag = flagF;
            output[2 * i + 1].position[0] = c.x;
            output[2 * i + 1].position[1] = c.y;
            output[2 * i + 1].position[2] = c.z;
            output[2 * i + 1].flag = flagF;
        }

        return output;
    }

    private static bool BufferReserveVertices(ref BuildBuffer b, int extra)
    {
        int need = b.vertexCount + extra;
        if (need <= b.vertexCapacity)
        {
            return true;
        }
        int newCap = b.vertexCapacity == 0 ? 256 : b.vertexCapacity;
        while (newCap < need)
        {
            newCap *= 2;
        }
        MeshVertex* grown = (MeshVertex*)NativeMemory.Realloc(b.vertices, (nuint)newCap * (nuint)sizeof(MeshVertex));
        if (grown == null)
        {
            SLog.Error($"error: vertex buffer realloc failed (cap={newCap})", "box3d");
            return false;
        }
        b.vertices = grown;
        b.vertexCapacity = newCap;
        return true;
    }

    private static bool BufferReserveIndices(ref BuildBuffer b, int extra)
    {
        int need = b.indexCount + extra;
        if (need <= b.indexCapacity)
        {
            return true;
        }
        int newCap = b.indexCapacity == 0 ? 384 : b.indexCapacity;
        while (newCap < need)
        {
            newCap *= 2;
        }
        uint* grown = (uint*)NativeMemory.Realloc(b.indices, (nuint)newCap * sizeof(uint));
        if (grown == null)
        {
            SLog.Error($"error: index buffer realloc failed (cap={newCap})", "box3d");
            return false;
        }
        b.indices = grown;
        b.indexCapacity = newCap;
        return true;
    }

    private static void BufferFree(ref BuildBuffer b)
    {
        NativeMemory.Free(b.vertices);
        NativeMemory.Free(b.indices);
        b.vertices = null;
        b.indices = null;
        b.vertexCount = 0;
        b.vertexCapacity = 0;
        b.indexCount = 0;
        b.indexCapacity = 0;
    }

    // Append three vertices (one triangle) with a shared face normal and add
    // three consecutive indices that reference them. Returns false on OOM.
    private static bool EmitFlatTriangle(ref BuildBuffer b, b3Vec3 p0, b3Vec3 p1, b3Vec3 p2, b3Vec3 normal)
    {
        if (!BufferReserveVertices(ref b, 3) || !BufferReserveIndices(ref b, 3))
        {
            return false;
        }

        MeshVertex* v = &b.vertices[b.vertexCount];
        v[0].position[0] = p0.x;
        v[0].position[1] = p0.y;
        v[0].position[2] = p0.z;
        v[0].normal[0] = normal.x;
        v[0].normal[1] = normal.y;
        v[0].normal[2] = normal.z;
        v[1].position[0] = p1.x;
        v[1].position[1] = p1.y;
        v[1].position[2] = p1.z;
        v[1].normal[0] = normal.x;
        v[1].normal[1] = normal.y;
        v[1].normal[2] = normal.z;
        v[2].position[0] = p2.x;
        v[2].position[1] = p2.y;
        v[2].position[2] = p2.z;
        v[2].normal[0] = normal.x;
        v[2].normal[1] = normal.y;
        v[2].normal[2] = normal.z;

        uint @base = (uint)b.vertexCount;
        b.indices[b.indexCount + 0] = @base + 0u;
        b.indices[b.indexCount + 1] = @base + 1u;
        b.indices[b.indexCount + 2] = @base + 2u;

        b.vertexCount += 3;
        b.indexCount += 3;
        return true;
    }

    private static b3Vec3 TriangleNormal(b3Vec3 a, b3Vec3 b, b3Vec3 c)
    {
        float ex = b.x - a.x, ey = b.y - a.y, ez = b.z - a.z;
        float fx = c.x - a.x, fy = c.y - a.y, fz = c.z - a.z;
        b3Vec3 n;
        n.x = ey * fz - ez * fy;
        n.y = ez * fx - ex * fz;
        n.z = ex * fy - ey * fx;
        float lenSq = n.x * n.x + n.y * n.y + n.z * n.z;
        if (lenSq > 1.0e-20f)
        {
            float inv = 1.0f / MathF.Sqrt(lenSq);
            n.x *= inv;
            n.y *= inv;
            n.z *= inv;
        }
        else
        {
            n.x = 0.0f;
            n.y = 1.0f;
            n.z = 0.0f;
        }
        return n;
    }

    private static MeshHandle BuildHull(b3HullData* hull)
    {
        b3Vec3* points = b3GetHullPoints(hull);
        b3HullHalfEdge* edges = b3GetHullEdges(hull);
        b3HullFace* faces = b3GetHullFaces(hull);
        b3Plane* planes = b3GetHullPlanes(hull);
        if (points == null || edges == null || faces == null || planes == null)
        {
            SLog.Error($"error: hull missing arrays (hash=0x{hull->hash:x16})", "box3d");
            return InvalidMeshHandle();
        }

        BuildBuffer buf = default;
        EdgeBuilder eb = default;

        // Per-face fan triangulation. Each face's half-edges form a CCW loop
        // (viewed from outside, against the face's outward normal). The fan
        // pivot is the loop's first vertex, subsequent triangles are
        // (v0, v_i, v_{i+1}) for i from 1 to count-2. Plane normal carries
        // the outward direction.
        byte* loop = stackalloc byte[256];
        for (int faceIdx = 0; faceIdx < hull->faceCount; ++faceIdx)
        {
            b3HullFace face = faces[faceIdx];
            b3Vec3 normal = planes[faceIdx].normal;
            byte startEdge = face.edge;

            // First pass: count loop length so we know how to fan it. b3 hull
            // faces are bounded (max half-edge count fits a uint8_t) so this
            // terminates cleanly.
            byte e = startEdge;
            int loopLen = 0;
            do
            {
                loopLen += 1;
                e = edges[e].next;
                if (loopLen > 256)
                {
                    SLog.Error($"error: hull face loop runaway (hash=0x{hull->hash:x16})", "box3d");
                    BufferFree(ref buf);
                    return InvalidMeshHandle();
                }
            }
            while (e != startEdge);

            if (loopLen < 3)
            {
                continue;
            }

            // Second pass: emit fan. Collect the loop's vertex indices on the stack.
            // loopLen <= 256.
            e = startEdge;
            for (int i = 0; i < loopLen; ++i)
            {
                loop[i] = edges[e].origin;
                e = edges[e].next;
            }

            b3Vec3 p0 = points[loop[0]];
            for (int i = 1; i < loopLen - 1; ++i)
            {
                b3Vec3 p1 = points[loop[i]];
                b3Vec3 p2 = points[loop[i + 1]];
                if (!EmitFlatTriangle(ref buf, p0, p1, p2, normal))
                {
                    BufferFree(ref buf);
                    return InvalidMeshHandle();
                }
            }
        }

        if (buf.indexCount == 0)
        {
            BufferFree(ref buf);
            return InvalidMeshHandle();
        }

        // Emit hull edges. This automatically prevents duplicates. No sorting needed.
        int pairCount = hull->edgeCount / 2;
        for (int i = 0; i < pairCount; i += 1)
        {
            byte a = edges[2 * i + 0].origin;
            byte c = edges[2 * i + 1].origin;

            if (!EmitEdge(ref eb, (uint)a, (uint)c, 1u))
            {
                EdgeBuilderFree(ref eb);
                BufferFree(ref buf);
                return InvalidMeshHandle();
            }
        }

        MeshHandle h = RegisterMesh(hull->hash, buf.vertices, buf.vertexCount, buf.indices, buf.indexCount, "geom_hull");

        if (IsMeshHandleValid(h))
        {
            SetMeshKind(h, MESH_KIND_HULL);
            if (eb.count > 0)
            {
                EdgeVertex* upload = ExpandEdgesForUpload(eb.edges, eb.count, points);
                if (upload != null)
                {
                    RegisterMeshEdges(h, upload, eb.count, "geom_hull_edges");
                    NativeMemory.Free(upload);
                }
            }
        }

        EdgeBuilderFree(ref eb);
        BufferFree(ref buf);
        return h;
    }

    // Mesh edge sort/dedup. EdgeRecord is canonicalized (v0 <= v1) by EmitEdge,
    // so a shared interior edge from two adjacent triangles compares equal and
    // the unique pass drops the duplicate. Sort key is (v0, v1) lex order.
    private static bool MeshEdgeLess(EdgeRecord a, EdgeRecord b)
    {
        if (a.v0 != b.v0)
        {
            return a.v0 < b.v0;
        }
        return a.v1 < b.v1;
    }

    // A null slotMask builds every triangle. Otherwise only triangles whose material
    // slot has a nonzero mask entry are emitted, and their edges with them.
    private static MeshHandle BuildMeshData(b3MeshData* meshData, ulong hash, byte* slotMask, int slotCount)
    {
        b3Vec3* verts = b3GetMeshVertices(meshData);
        b3MeshTriangle* tris = b3GetMeshTriangles(meshData);
        byte* flags = b3GetMeshFlags(meshData);
        byte* materialIndices = slotMask != null ? b3GetMeshMaterialIndices(meshData) : null;
        if (verts == null || tris == null || meshData->triangleCount <= 0)
        {
            SLog.Error($"error: mesh missing arrays or empty (hash=0x{meshData->hash:x16})", "box3d");
            return InvalidMeshHandle();
        }

        BuildBuffer buf = default;
        EdgeBuilder eb = default;

        for (int t = 0; t < meshData->triangleCount; ++t)
        {
            if (materialIndices != null)
            {
                int slot = materialIndices[t] < slotCount ? materialIndices[t] : slotCount - 1;
                if (slotMask[slot] == 0)
                {
                    continue;
                }
            }

            b3MeshTriangle tri = tris[t];
            b3Vec3 a = verts[tri.index1];
            b3Vec3 b = verts[tri.index2];
            b3Vec3 c = verts[tri.index3];
            b3Vec3 n = TriangleNormal(a, b, c);
            if (!EmitFlatTriangle(ref buf, a, b, c, n))
            {
                EdgeBuilderFree(ref eb);
                BufferFree(ref buf);
                return InvalidMeshHandle();
            }

            // Emit all three edges, classified by convexity
            byte f = flags != null ? flags[t] : (byte)0;
            bool ok = EmitEdge(ref eb, (uint)tri.index1, (uint)tri.index2,
                ClassifyEdge(f, b3MeshEdgeFlags.b3_concaveEdge1, b3MeshEdgeFlags.b3_inverseConcaveEdge1));
            if (ok)
            {
                ok = EmitEdge(ref eb, (uint)tri.index2, (uint)tri.index3,
                    ClassifyEdge(f, b3MeshEdgeFlags.b3_concaveEdge2, b3MeshEdgeFlags.b3_inverseConcaveEdge2));
            }

            if (ok)
            {
                ok = EmitEdge(ref eb, (uint)tri.index3, (uint)tri.index1,
                    ClassifyEdge(f, b3MeshEdgeFlags.b3_concaveEdge3, b3MeshEdgeFlags.b3_inverseConcaveEdge3));
            }

            if (!ok)
            {
                EdgeBuilderFree(ref eb);
                BufferFree(ref buf);
                return InvalidMeshHandle();
            }
        }

        if (buf.indexCount == 0)
        {
            EdgeBuilderFree(ref eb);
            BufferFree(ref buf);
            return InvalidMeshHandle();
        }

        // Sort + unique on the canonicalized (v0, v1) key. Runs once at acquire,
        // not per frame. The sort is unstable like the C quicksort; equal keys are
        // merged by rank below, so the result does not depend on their order.
        if (eb.count > 1)
        {
            QSORT(eb.edges, eb.count, MeshEdgeLess);

            // In-place unique. Two records compare equal when (v0, v1) match.
            // On a flag tie the higher-rank class wins so the overlay renders the
            // edge in the more prominent color when the two triangles' bits
            // disagree (rare but possible at non-manifold joints).
            int write = 0;
            for (int read = 1; read < eb.count; ++read)
            {
                EdgeRecord* w = &eb.edges[write];
                EdgeRecord* r = &eb.edges[read];
                if (w->v0 == r->v0 && w->v1 == r->v1)
                {
                    if (EdgeClassRank(r->flags) > EdgeClassRank(w->flags))
                    {
                        w->flags = r->flags;
                    }
                }
                else
                {
                    ++write;
                    eb.edges[write] = *r;
                }
            }
            eb.count = write + 1;
        }

        MeshHandle h = RegisterMesh(hash, buf.vertices, buf.vertexCount, buf.indices, buf.indexCount, "geom_mesh");

        if (IsMeshHandleValid(h))
        {
            SetMeshKind(h, MESH_KIND_MESH);
            if (eb.count > 0)
            {
                EdgeVertex* upload = ExpandEdgesForUpload(eb.edges, eb.count, verts);
                if (upload != null)
                {
                    RegisterMeshEdges(h, upload, eb.count, "geom_mesh_edges");
                    NativeMemory.Free(upload);
                }
            }
        }

        EdgeBuilderFree(ref eb);
        BufferFree(ref buf);
        return h;
    }

    private static b3Vec3 HeightFieldSample(b3HeightFieldData* hf, int row, int col)
    {
        int index = row * hf->columnCount + col;
        float decoded = hf->minHeight + hf->heightScale * (float)b3GetHeightFieldCompressedHeights(hf)[index];
        b3Vec3 scale = hf->scale;
        b3Vec3 v;
        v.x = scale.x * (float)col;
        v.y = scale.y * decoded;
        v.z = scale.z * (float)row;
        return v;
    }

    private static MeshHandle BuildHeightField(b3HeightFieldData* hf)
    {
        if (hf->columnCount < 2 || hf->rowCount < 2)
        {
            SLog.Error($"error: heightfield degenerate (hash=0x{hf->hash:x16})", "box3d");
            return InvalidMeshHandle();
        }

        BuildBuffer buf = default;
        EdgeBuilder eb = default;

        int cols = hf->columnCount;
        int rows = hf->rowCount;
        byte* materials = b3GetHeightFieldMaterialIndices(hf); // may be null if all solid
        byte* edgeFlags = b3GetHeightFieldFlags(hf);           // per-triangle concave bits
        bool clockwise = hf->clockwise != 0;

        // Build a (rows x cols) grid vertex array up front. Triangle emission
        // stays per-cell with duplicated corners for flat shading, the edge
        // builder refers to grid indices, so it needs a contiguous grid array
        // to expand against at upload time.
        b3Vec3* gridVertices = (b3Vec3*)NativeMemory.Alloc((nuint)(rows * cols) * (nuint)sizeof(b3Vec3));
        if (gridVertices == null)
        {
            SLog.Error($"error: hf grid alloc failed (rows={rows} cols={cols})", "box3d");
            return InvalidMeshHandle();
        }
        for (int row = 0; row < rows; ++row)
        {
            for (int col = 0; col < cols; ++col)
            {
                gridVertices[row * cols + col] = HeightFieldSample(hf, row, col);
            }
        }

        // Each cell (row, col) covers world rectangle:
        //   x in [scale.x * col,     scale.x * (col + 1)]
        //   z in [scale.z * row,     scale.z * (row + 1)]
        // with corner heights at the four grid corners. b3HeightFieldData holds
        // per-cell material. B3_HEIGHT_FIELD_HOLE (0xFF) marks a hole, skip
        // both triangles for that cell. Triangulation matches Box3D's collision
        // triangulation (see height_field.c line 228+):
        //
        //   tri0: (col, row),     (col, row+1),     (col+1, row)
        //   tri1: (col+1, row+1), (col+1, row),     (col, row+1)
        //
        // Box3D's `clockwise` flag flips the index order. The "clockwise"
        // terminology is the source-side winding seen from +Y above, the
        // renderer wants CCW-from-outside (which for an upward-facing
        // heightfield means CCW from +Y). When clockwise=true we mirror the
        // indices to flip the winding.
        for (int row = 0; row < rows - 1; ++row)
        {
            for (int col = 0; col < cols - 1; ++col)
            {
                int cellIndex = row * (cols - 1) + col;
                if (materials != null && materials[cellIndex] == B3_HEIGHT_FIELD_HOLE)
                {
                    continue;
                }

                uint i00 = (uint)(row * cols + col);
                uint i10 = (uint)(row * cols + col + 1);
                uint i01 = (uint)((row + 1) * cols + col);
                uint i11 = (uint)((row + 1) * cols + col + 1);

                b3Vec3 p00 = gridVertices[i00];
                b3Vec3 p10 = gridVertices[i10];
                b3Vec3 p01 = gridVertices[i01];
                b3Vec3 p11 = gridVertices[i11];

                b3Vec3 a0, b0, c0, a1, b1, c1;
                if (clockwise)
                {
                    a0 = p00;
                    b0 = p10;
                    c0 = p01;
                    a1 = p11;
                    b1 = p01;
                    c1 = p10;
                }
                else
                {
                    a0 = p00;
                    b0 = p01;
                    c0 = p10;
                    a1 = p11;
                    b1 = p10;
                    c1 = p01;
                }

                b3Vec3 n0 = TriangleNormal(a0, b0, c0);
                b3Vec3 n1 = TriangleNormal(a1, b1, c1);
                if (!EmitFlatTriangle(ref buf, a0, b0, c0, n0) || !EmitFlatTriangle(ref buf, a1, b1, c1, n1))
                {
                    EdgeBuilderFree(ref eb);
                    BufferFree(ref buf);
                    NativeMemory.Free(gridVertices);
                    return InvalidMeshHandle();
                }

                // Diagonal edge (shared between tri0 and tri1), classified by
                // convexity. b3's flag interpretation is fixed to the
                // source-order triangulation, independent of our render-side
                // clockwise flip.
                int tri0 = 2 * cellIndex;
                byte f0 = edgeFlags != null ? edgeFlags[tri0] : (byte)0;
                if (!EmitEdge(ref eb, i10, i01,
                        ClassifyEdge(f0, b3MeshEdgeFlags.b3_concaveEdge2, b3MeshEdgeFlags.b3_inverseConcaveEdge2)))
                {
                    EdgeBuilderFree(ref eb);
                    BufferFree(ref buf);
                    NativeMemory.Free(gridVertices);
                    return InvalidMeshHandle();
                }
            }
        }

        if (buf.indexCount == 0)
        {
            EdgeBuilderFree(ref eb);
            BufferFree(ref buf);
            NativeMemory.Free(gridVertices);
            return InvalidMeshHandle();
        }

        // Row edges (horizontal, between (row, col) and (row, col+1)). Iterate
        // every grid row including the outer two. Flag from concaveEdge3 of the
        // adjacent tri0 (cell below the edge) or, on the boundary row, of the
        // adjacent tri1 (cell above). Skip edges whose only adjacent cell is a
        // hole.
        for (int row = 0; row < rows; ++row)
        {
            for (int col = 0; col < cols - 1; ++col)
            {
                int triangleIndex = -1;
                if (row < rows - 1)
                {
                    int cellIndex = row * (cols - 1) + col;
                    if (materials == null || materials[cellIndex] != B3_HEIGHT_FIELD_HOLE)
                    {
                        triangleIndex = 2 * cellIndex;
                    }
                }
                if (triangleIndex < 0 && row > 0)
                {
                    int cellIndex = (row - 1) * (cols - 1) + col;
                    if (materials == null || materials[cellIndex] != B3_HEIGHT_FIELD_HOLE)
                    {
                        triangleIndex = 2 * cellIndex + 1;
                    }
                }
                if (triangleIndex < 0)
                {
                    continue;
                }

                byte f = edgeFlags != null ? edgeFlags[triangleIndex] : (byte)0;
                uint i0 = (uint)(row * cols + col);
                uint i1 = (uint)(row * cols + col + 1);
                if (!EmitEdge(ref eb, i0, i1,
                        ClassifyEdge(f, b3MeshEdgeFlags.b3_concaveEdge3, b3MeshEdgeFlags.b3_inverseConcaveEdge3)))
                {
                    EdgeBuilderFree(ref eb);
                    BufferFree(ref buf);
                    NativeMemory.Free(gridVertices);
                    return InvalidMeshHandle();
                }
            }
        }

        // Column edges (vertical, between (row, col) and (row+1, col)). Same
        // flag-sourcing logic, looking at the cell to the right (concaveEdge1
        // of its tri0) or, on the boundary column, the cell to the left
        // (concaveEdge1 of its tri1).
        for (int col = 0; col < cols; ++col)
        {
            for (int row = 0; row < rows - 1; ++row)
            {
                int triangleIndex = -1;
                if (col < cols - 1)
                {
                    int cellIndex = row * (cols - 1) + col;
                    if (materials == null || materials[cellIndex] != B3_HEIGHT_FIELD_HOLE)
                    {
                        triangleIndex = 2 * cellIndex;
                    }
                }
                if (triangleIndex < 0 && col > 0)
                {
                    int cellIndex = row * (cols - 1) + col - 1;
                    if (materials == null || materials[cellIndex] != B3_HEIGHT_FIELD_HOLE)
                    {
                        triangleIndex = 2 * cellIndex + 1;
                    }
                }
                if (triangleIndex < 0)
                {
                    continue;
                }

                byte f = edgeFlags != null ? edgeFlags[triangleIndex] : (byte)0;
                uint i0 = (uint)(row * cols + col);
                uint i1 = (uint)((row + 1) * cols + col);
                if (!EmitEdge(ref eb, i0, i1,
                        ClassifyEdge(f, b3MeshEdgeFlags.b3_concaveEdge1, b3MeshEdgeFlags.b3_inverseConcaveEdge1)))
                {
                    EdgeBuilderFree(ref eb);
                    BufferFree(ref buf);
                    NativeMemory.Free(gridVertices);
                    return InvalidMeshHandle();
                }
            }
        }

        MeshHandle h = RegisterMesh(hf->hash, buf.vertices, buf.vertexCount, buf.indices, buf.indexCount, "geom_heightfield");

        if (IsMeshHandleValid(h))
        {
            SetMeshKind(h, MESH_KIND_HEIGHTFIELD);
            if (eb.count > 0)
            {
                EdgeVertex* upload = ExpandEdgesForUpload(eb.edges, eb.count, gridVertices);
                if (upload != null)
                {
                    RegisterMeshEdges(h, upload, eb.count, "geom_heightfield_edges");
                    NativeMemory.Free(upload);
                }
            }
        }

        EdgeBuilderFree(ref eb);
        BufferFree(ref buf);
        NativeMemory.Free(gridVertices);
        return h;
    }

    // Acquire a registry handle for the given Box3D hull. Returns an invalid
    // handle on registry-full or zero hash. The caller owns one refcount. Pair
    // each Acquire with a single ReleaseMeshReference when the consumer goes away.
    public static MeshHandle FindOrAddHull(in b3HullData hull)
    {
        fixed (b3HullData* p = &hull)
        {
            if (p == null || p->hash == 0)
            {
                return InvalidMeshHandle();
            }

            MeshHandle existing = FindMesh(p->hash);
            if (IsMeshHandleValid(existing))
            {
                AddMeshReference(existing);
                return existing;
            }

            return BuildHull(p);
        }
    }

    // Acquire for b3MeshData. The b3Mesh struct's per-instance `scale` is NOT
    // part of the geometry, callers pass it as the per-instance scale at
    // draw time. Two b3Mesh sharing the same b3MeshData share one entry.
    public static MeshHandle FindOrAddMesh(in b3MeshData meshData)
    {
        fixed (b3MeshData* p = &meshData)
        {
            if (p == null || p->hash == 0)
            {
                return InvalidMeshHandle();
            }

            MeshHandle existing = FindMesh(p->hash);
            if (IsMeshHandleValid(existing))
            {
                AddMeshReference(existing);
                return existing;
            }

            return BuildMeshData(p, p->hash, null, 0);
        }
    }

    // Acquire the subset of a mesh whose triangles sit in a material slot with a
    // nonzero slotMask entry. Keyed by the mesh hash mixed with the mask, so shapes
    // sharing a mesh and a slot grouping share one entry. Falls back to the whole
    // mesh when the mesh carries no material indices.
    // slotMask has slotCount entries; nonzero selects the material slot.
    public static MeshHandle FindOrAddMeshSubset(in b3MeshData meshData, byte* slotMask, int slotCount)
    {
        fixed (b3MeshData* p = &meshData)
        {
            if (p == null || p->hash == 0 || slotMask == null || slotCount <= 0 ||
                b3GetMeshMaterialIndices(p) == null)
            {
                return FindOrAddMesh(in meshData);
            }

            // FNV-1a over the mask, seeded with the mesh hash
            ulong hash = p->hash ^ 0xcbf29ce484222325ul;
            for (int i = 0; i < slotCount; ++i)
            {
                hash ^= slotMask[i] != 0 ? 1u : 0u;
                hash *= 0x100000001b3ul;
            }
            if (hash == 0 || hash == p->hash)
            {
                hash += 1;
            }

            MeshHandle existing = FindMesh(hash);
            if (IsMeshHandleValid(existing))
            {
                AddMeshReference(existing);
                return existing;
            }

            return BuildMeshData(p, hash, slotMask, slotCount);
        }
    }

    // Acquire for b3HeightFieldData. The `scale` vector is part of the height
    // field's hash (folded into construction), so two heightfields with
    // different scales hash to different entries, per-instance scale stays
    // at (1, 1, 1) for heightfield draws.
    public static MeshHandle FindOrAddHeightField(in b3HeightFieldData heightField)
    {
        fixed (b3HeightFieldData* p = &heightField)
        {
            if (p == null || p->hash == 0)
            {
                return InvalidMeshHandle();
            }
            MeshHandle existing = FindMesh(p->hash);
            if (IsMeshHandleValid(existing))
            {
                AddMeshReference(existing);
                return existing;
            }
            return BuildHeightField(p);
        }
    }
}
