// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/geometry_registry.h + geometry_registry.c.
// Ref-counted GPU buffer store for triangle geometries keyed by a uint64 content hash.
//
// Lifecycle:
//
//  handle = FindMesh(hash)
//  if (!IsMeshHandleValid(handle)) {
//      // Build CPU verts + indices, then:
//      handle = RegisterMesh(hash, verts, vc, index, ic, "label");
//  } else {
//      AddMeshReference(handle);
//  }
//  // ...later, when the owning shape is destroyed:
//  ReleaseMeshReference(handle);
//
// Per-frame:
//
//   ResetFrameForMeshes(); // reset all entry counts
//   AppendMesh(handle, &transform, scale, color); // many times, across handles
//
// Renderer drains via GetMeshDrawSpanCount + GetMeshDrawSpan.
//
// All instances across all entries land in one shared GPU storage buffer.
// Each draw call rebinds the entry's vbo/ibo and sets `inst_base` (the
// offset into the global instance array) via ub_draw so the shader can
// index correctly. sokol_gfx's sg_draw has no first_instance parameter,
// so the offset is plumbed as a per-draw uniform.

using System.Runtime.InteropServices;
using GeomInstance = geom_shader_cs_geom.Shaders.geom_instance_t;
#if WEB || __ANDROID__
using static Box3DSamples.WebInstancing;
#endif

namespace Box3DSamples;

public struct MeshHandle
{
    public int index;  // -1 means invalid
    public ulong hash; // for cheap validation against index reuse
}

// Per-vertex data uploaded to the GPU.
public unsafe struct MeshVertex
{
    public fixed float position[3];
    public fixed float normal[3];
}

// Per-edge-endpoint data for the edge overlay. Two consecutive entries
// per edge (the two endpoints). `flag` carries the Box3D edge classification
// as 0.0 = concave, 1.0 = convex/face boundary, 2.0 = flat (coplanar), used
// by the FS to pick between the concave/convex/flat color uniforms. Stored as
// a float (not uint) so the shader struct can be a flat vec4, sidesteps
// std430 vec3+uint padding ambiguity across GLSL/HLSL/MSL cross-compilers.
public unsafe struct EdgeVertex
{
    public fixed float position[3];
    public float flag;
}

// One draw span returned by the registry to the renderer. Spans are
// produced in registry-entry order. The renderer iterates and issues one
// sg_draw per span.
public struct MeshDrawSpan
{
    public sg_buffer vbo;
    public sg_buffer ibo;
    public int indexCount;
    public int firstInstance;
    public int instanceCount;
}

// Shape kind tag carried by a registry entry
public enum MeshKind
{
    MESH_KIND_UNKNOWN = 0,
    MESH_KIND_HULL,
    MESH_KIND_MESH,
    MESH_KIND_HEIGHTFIELD,
}

// Per-entry edge-draw batch produced by UploadMeshInstances. One batch
// per (entry x arena) with non-empty instance count and registered edges:
// up to two batches per entry (opaque + transparent). `firstInstance`
// indexes the opaque buffer when `isTransparent == false`, the xp buffer otherwise,
// the edge pass picks the matching storage view via
// GetMeshInstanceView / GetTransparentMeshInstanceView.
public struct MeshEdgeBatch
{
    public MeshKind kind;
    public sg_view edgeStorageView;
    public int edgeCount;
    public int firstInstance;
    public int instanceCount;
    public bool isTransparent;
}

// One transparent geom instance, ready to feed into the back-to-front
// sort and a per-instance draw. `firstInstance` indexes the shared
// transparent geom buffer (bound via GetTransparentMeshInstanceView). `origin` is
// the world-space position of the instance, recovered from xform_row*.w.
// The renderer uses it as the back-to-front sort key. `shadowCast` is 1.0
// when SHADOW_FULL, 0.0 otherwise.
public struct MeshXpInstance
{
    public sg_buffer vbo;
    public sg_buffer ibo;
    public int indexCount;
    public int firstInstance;
    public b3Vec3 origin;
    public float shadowCast;
}

// Direct GPU buffer accessor result (GetMeshBuffers).
public struct MeshBuffers
{
    public sg_buffer vbo;
    public sg_buffer ibo;
    public int indexCount;
}

// Material modes packed into the instance buffer's material.z slot. The
// fragment shader branches on this to either feed baseColor straight into
// the BRDF or run a procedural-grid shader first (used for ground planes
// tagged via the Box3D adapter).
public enum MeshMaterialMode
{
    MESH_MATERIAL_MODE_SOLID = 0,
    MESH_MATERIAL_MODE_GROUND_GRID = 1,
}

public static unsafe partial class GeometryRegistry
{
    // Upper bound on transparent mesh instances drained in a frame. Shared so the
    // renderer can size its sort scratch to match the registry cap.
    public const int MAX_GEOM_XP_INSTANCES_GLOBAL = 16 * 1024;

    // Bare C enum names (C code uses them unqualified).
    public const MeshKind MESH_KIND_UNKNOWN = MeshKind.MESH_KIND_UNKNOWN;
    public const MeshKind MESH_KIND_HULL = MeshKind.MESH_KIND_HULL;
    public const MeshKind MESH_KIND_MESH = MeshKind.MESH_KIND_MESH;
    public const MeshKind MESH_KIND_HEIGHTFIELD = MeshKind.MESH_KIND_HEIGHTFIELD;
    public const MeshMaterialMode MESH_MATERIAL_MODE_SOLID = MeshMaterialMode.MESH_MATERIAL_MODE_SOLID;
    public const MeshMaterialMode MESH_MATERIAL_MODE_GROUND_GRID = MeshMaterialMode.MESH_MATERIAL_MODE_GROUND_GRID;

    // Header-inline in C, ported as-is.
    public static MeshHandle InvalidMeshHandle() => new MeshHandle { index = -1, hash = 0ul };
    public static bool IsMeshHandleValid(MeshHandle h) => h.index >= 0;

    private const int MAX_REGISTRY_ENTRIES = 4096;
    private const int MAX_GEOM_INSTANCES_GLOBAL = 65536;
    private const int INITIAL_PER_ENTRY_CAPACITY = 8;

    private struct Entry
    {
        public ulong hash;
        public int refCount; // 0 means free
        public sg_buffer vbo;
        public sg_buffer ibo;
        public int indexCount;
        public MeshKind kind; // shape-kind tag, default UNKNOWN

        // edge overlay data. edgeCount == 0 and edgeBuf.id == SG_INVALID_ID
        // means "no edges registered", HasEdges returns false. Otherwise
        // edgeBuf is a storage-buffer-usage GPU buffer of 2*edgeCount EdgeVertex
        // entries (two endpoints per edge), accessed via edgeStorageView.
        public sg_buffer edgeBuf;
        public sg_view edgeStorageView;
        public int edgeCount;
#if WEB || __ANDROID__
        // WebGL2 has no storage buffers: the endpoints live in an RGBA32F data texture (one EdgeVertex per texel,
        // row-major) read with texelFetch, and edgeStorageView is its texture view. edgeBuf stays invalid.
        public sg_image edgeImage;
#endif

        // per-entry xp-arena first instance offset, captured during the
        // xp upload loop. Valid for the rest of the frame when xpCount > 0.
        public int xpFirstInstance;

        // Per-frame CPU staging for the opaque path. instances grows on demand
        // (doubling) so the first frame for a given geometry may allocate,
        // later frames reuse the buffer.
        public GeomInstance* instances;
        public int count;
        public int capacity;

        // Set during UploadMeshInstances. Valid for the rest of the frame.
        public int firstInstance;

        // transparent path. Parallel arena per entry, packed into the
        // shared xp instance GPU buffer at upload time.
        public GeomInstance* xpInstances;
        public int xpCount;
        public int xpCapacity;
    }

    // C: static struct { ... } s_geom. The fixed arrays are allocated once (managed arrays of
    // unmanaged structs, never reallocated); per-entry instance arenas are native memory.
    private static class s_geom
    {
        public static readonly Entry[] entries = new Entry[MAX_REGISTRY_ENTRIES];
        public static int entryCount; // high-water mark, freed slots are reused

        // Shared GPU storage buffer for instance data across all entries.
        public static sg_buffer instBuf;
        public static sg_view instView;

        // Packing scratch: rebuilt every frame by UploadMeshInstances.
        public static GeomInstance* uploadScratch;
        public static int uploadScratchCap;

        // Draw spans for the frame. Rebuilt by UploadMeshInstances. drawSpans
        // holds positive-determinant runs (back-culled), mirrorDrawSpans holds
        // negative-determinant runs (front-culled). A mesh entry with a mix of
        // both contributes one span to each, so each list caps at one per entry.
        public static readonly MeshDrawSpan[] drawSpans = new MeshDrawSpan[MAX_REGISTRY_ENTRIES];
        public static int drawSpanCount;
        public static readonly MeshDrawSpan[] mirrorDrawSpans = new MeshDrawSpan[MAX_REGISTRY_ENTRIES];
        public static int mirrorDrawSpanCount;

        // transparent path. xpInstBuf holds at most
        // MAX_GEOM_XP_INSTANCES_GLOBAL instances, xpDraws[] is the per-
        // instance draw list the renderer's back-to-front sort consumes.
        public static sg_buffer xpInstBuf;
        public static sg_view xpInstView;
        public static GeomInstance* xpUploadScratch;
        public static int xpUploadScratchCap;
        public static readonly MeshXpInstance[] xpDraws = new MeshXpInstance[MAX_GEOM_XP_INSTANCES_GLOBAL];
        public static int xpDrawCount;

        // per-entry edge batches, rebuilt by UploadMeshInstances.
        // Two slots per entry (opaque + xp) so the cap is 2 x MAX_REGISTRY.
        public static readonly MeshEdgeBatch[] edgeBatches = new MeshEdgeBatch[2 * MAX_REGISTRY_ENTRIES];
        public static int edgeBatchCount;
    }

    public static void CreateMeshRegistry()
    {
#if WEB || __ANDROID__
        s_geom.instBuf = MakeInstanceBuffer((nuint)MAX_GEOM_INSTANCES_GLOBAL * (nuint)sizeof(GeomInstance), "geom_instances");
        s_geom.xpInstBuf = MakeInstanceBuffer((nuint)MAX_GEOM_XP_INSTANCES_GLOBAL * (nuint)sizeof(GeomInstance), "geom_instances_xp");
#else
        sg_buffer_desc bdesc = default;
        bdesc.usage.storage_buffer = true;
        bdesc.usage.stream_update = true;
        bdesc.size = (nuint)MAX_GEOM_INSTANCES_GLOBAL * (nuint)sizeof(GeomInstance);
        bdesc.label = "geom_instances";
        s_geom.instBuf = sg_make_buffer(in bdesc);

        sg_view_desc vdesc = default;
        vdesc.storage_buffer.buffer = s_geom.instBuf;
        vdesc.label = "geom_instances_view";
        s_geom.instView = sg_make_view(in vdesc);

        sg_buffer_desc xpbdesc = default;
        xpbdesc.usage.storage_buffer = true;
        xpbdesc.usage.stream_update = true;
        xpbdesc.size = (nuint)MAX_GEOM_XP_INSTANCES_GLOBAL * (nuint)sizeof(GeomInstance);
        xpbdesc.label = "geom_instances_xp";
        s_geom.xpInstBuf = sg_make_buffer(in xpbdesc);

        sg_view_desc xpvdesc = default;
        xpvdesc.storage_buffer.buffer = s_geom.xpInstBuf;
        xpvdesc.label = "geom_instances_xp_view";
        s_geom.xpInstView = sg_make_view(in xpvdesc);
#endif

        s_geom.uploadScratch = null;
        s_geom.uploadScratchCap = 0;
        s_geom.xpUploadScratch = null;
        s_geom.xpUploadScratchCap = 0;
        s_geom.entryCount = 0;
        s_geom.drawSpanCount = 0;
        s_geom.mirrorDrawSpanCount = 0;
        s_geom.xpDrawCount = 0;
        s_geom.edgeBatchCount = 0;
    }

    public static void DestroyMeshRegistry()
    {
        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            ref Entry e = ref s_geom.entries[i];
            if (e.refCount > 0)
            {
                sg_destroy_buffer(e.ibo);
                sg_destroy_buffer(e.vbo);
                if (e.edgeCount > 0)
                {
                    sg_destroy_view(e.edgeStorageView);
                    sg_destroy_buffer(e.edgeBuf);
#if WEB || __ANDROID__
                    sg_destroy_image(e.edgeImage);
#endif
                }
            }
            NativeMemory.Free(e.instances);
            e.instances = null;
            e.capacity = 0;
            NativeMemory.Free(e.xpInstances);
            e.xpInstances = null;
            e.xpCapacity = 0;
        }
        s_geom.entryCount = 0;

        NativeMemory.Free(s_geom.uploadScratch);
        s_geom.uploadScratch = null;
        s_geom.uploadScratchCap = 0;
        NativeMemory.Free(s_geom.xpUploadScratch);
        s_geom.xpUploadScratch = null;
        s_geom.xpUploadScratchCap = 0;

        sg_destroy_view(s_geom.xpInstView);
        sg_destroy_buffer(s_geom.xpInstBuf);
        sg_destroy_view(s_geom.instView);
        sg_destroy_buffer(s_geom.instBuf);
    }

    public static MeshHandle FindMesh(ulong hash)
    {
        if (hash == 0u)
        {
            return InvalidMeshHandle();
        }

        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            ref Entry e = ref s_geom.entries[i];
            if (e.refCount > 0 && e.hash == hash)
            {
                return new MeshHandle { index = i, hash = hash };
            }
        }

        return InvalidMeshHandle();
    }

    private static int FindFreeSlot()
    {
        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            if (s_geom.entries[i].refCount == 0)
            {
                return i;
            }
        }
        if (s_geom.entryCount >= MAX_REGISTRY_ENTRIES)
        {
            return -1;
        }
        return s_geom.entryCount++;
    }

    public static MeshHandle RegisterMesh(ulong hash, MeshVertex* vertices, int vertexCount, uint* indices, int indexCount,
        string debugLabel)
    {
        System.Diagnostics.Debug.Assert(hash != 0);
        System.Diagnostics.Debug.Assert(vertexCount > 0);
        System.Diagnostics.Debug.Assert(indexCount > 0);

        int slot = FindFreeSlot();
        if (slot < 0)
        {
            SLog.Error($"error: registry full (cap={MAX_REGISTRY_ENTRIES}), dropping geometry", "box3d");
            return InvalidMeshHandle();
        }

        ref Entry e = ref s_geom.entries[slot];

        sg_buffer_desc vbDesc = default;
        vbDesc.usage.vertex_buffer = true;
        vbDesc.usage.immutable = true;
        vbDesc.data.ptr = vertices;
        vbDesc.data.size = (nuint)vertexCount * (nuint)sizeof(MeshVertex);
        vbDesc.label = debugLabel ?? "geom_vbo";
        sg_buffer vbo = sg_make_buffer(in vbDesc);

        sg_buffer_desc ibDesc = default;
        ibDesc.usage.index_buffer = true;
        ibDesc.usage.immutable = true;
        ibDesc.data.ptr = indices;
        ibDesc.data.size = (nuint)indexCount * sizeof(uint);
        ibDesc.label = debugLabel ?? "geom_ibo";
        sg_buffer ibo = sg_make_buffer(in ibDesc);

        // A full GPU buffer pool returns an invalid handle. Bail before committing
        // the slot so a huge recording drops geometry instead of crashing. The
        // slot stays free (refCount 0) for the next caller.
        if (sg_query_buffer_state(vbo) != sg_resource_state.SG_RESOURCESTATE_VALID ||
            sg_query_buffer_state(ibo) != sg_resource_state.SG_RESOURCESTATE_VALID)
        {
            sg_destroy_buffer(ibo);
            sg_destroy_buffer(vbo);
            return InvalidMeshHandle();
        }

        e.vbo = vbo;
        e.ibo = ibo;
        e.hash = hash;
        e.refCount = 1;
        e.indexCount = indexCount;
        e.kind = MESH_KIND_UNKNOWN;
        e.edgeBuf.id = SG_INVALID_ID;
        e.edgeStorageView.id = SG_INVALID_ID;
        e.edgeCount = 0;
        e.xpFirstInstance = 0;
        e.count = 0;
        e.xpCount = 0;
        // instances/xpInstances/capacities persist across re-registration in
        // the same slot.

        return new MeshHandle { index = slot, hash = hash };
    }

    // `edges` points to 2 * edgeCount EdgeVertex entries (two endpoints per edge).
    public static void RegisterMeshEdges(MeshHandle h, EdgeVertex* edges, int edgeCount, string debugLabel)
    {
        if (!IsMeshHandleValid(h))
        {
            return;
        }
        if (edges == null || edgeCount <= 0)
        {
            return;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return;
        }
        System.Diagnostics.Debug.Assert(e.edgeCount == 0, "RegisterMeshEdges already called for this entry");

#if WEB || __ANDROID__
        RegisterMeshEdgesWeb(ref e, edges, edgeCount, debugLabel);
    }

    // WebGL2: the 2 * edgeCount endpoints go into an RGBA32F texture (EdgeVertex is exactly one texel), rows of at
    // most EDGE_TEXTURE_WIDTH texels, the tail of the last row zero padded. Immutable like the storage buffer.
    private const int EDGE_TEXTURE_WIDTH = 2048;

    private static void RegisterMeshEdgesWeb(ref Entry e, EdgeVertex* edges, int edgeCount, string debugLabel)
    {
        int texels = 2 * edgeCount;
        int width = texels < EDGE_TEXTURE_WIDTH ? texels : EDGE_TEXTURE_WIDTH;
        int height = (texels + width - 1) / width;
        if (height > sg_query_limits().max_image_size_2d)
        {
            SLog.Warning($"edge overlay: {edgeCount} edges exceed the data texture limit, drawing without edges", "box3d");
            return;
        }
        nuint bytes = (nuint)(width * height) * (nuint)sizeof(EdgeVertex);
        EdgeVertex* padded = (EdgeVertex*)NativeMemory.AllocZeroed(bytes);
        NativeMemory.Copy(edges, padded, (nuint)texels * (nuint)sizeof(EdgeVertex));

        sg_image_desc idesc = default;
        idesc.width = width;
        idesc.height = height;
        idesc.pixel_format = SG_PIXELFORMAT_RGBA32F;
        idesc.data.mip_levels[0] = new sg_range { ptr = padded, size = bytes };
        idesc.label = debugLabel ?? "geom_edges";
        sg_image edgeImage = sg_make_image(in idesc);
        NativeMemory.Free(padded);
        if (sg_query_image_state(edgeImage) != sg_resource_state.SG_RESOURCESTATE_VALID)
        {
            sg_destroy_image(edgeImage);
            return;
        }

        sg_view_desc vdesc = default;
        vdesc.texture.image = edgeImage;
        vdesc.label = debugLabel ?? "geom_edges_view";
        sg_view edgeView = sg_make_view(in vdesc);
        if (sg_query_view_state(edgeView) != sg_resource_state.SG_RESOURCESTATE_VALID)
        {
            sg_destroy_view(edgeView);
            sg_destroy_image(edgeImage);
            return;
        }

        e.edgeImage = edgeImage;
        e.edgeStorageView = edgeView;
        e.edgeCount = edgeCount;
    }
#else
        sg_buffer_desc bdesc = default;
        bdesc.usage.storage_buffer = true;
        bdesc.usage.immutable = true;
        bdesc.data.ptr = edges;
        bdesc.data.size = (nuint)(2 * edgeCount) * (nuint)sizeof(EdgeVertex);
        bdesc.label = debugLabel ?? "geom_edges";
        sg_buffer edgeBuf = sg_make_buffer(in bdesc);

        // On a full pool the edge buffer is invalid. Passing it to sg_make_view
        // trips a sokol assert (no active view type), so skip the overlay and let
        // the shape draw without edges.
        if (sg_query_buffer_state(edgeBuf) != sg_resource_state.SG_RESOURCESTATE_VALID)
        {
            sg_destroy_buffer(edgeBuf);
            return;
        }

        sg_view_desc vdesc = default;
        vdesc.storage_buffer.buffer = edgeBuf;
        vdesc.label = debugLabel ?? "geom_edges_view";
        sg_view edgeView = sg_make_view(in vdesc);
        if (sg_query_view_state(edgeView) != sg_resource_state.SG_RESOURCESTATE_VALID)
        {
            sg_destroy_view(edgeView);
            sg_destroy_buffer(edgeBuf);
            return;
        }

        e.edgeBuf = edgeBuf;
        e.edgeStorageView = edgeView;
        e.edgeCount = edgeCount;
    }
#endif

    public static bool HasEdges(MeshHandle h)
    {
        if (!IsMeshHandleValid(h))
        {
            return false;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return false;
        }
        return e.edgeCount > 0;
    }

    public static int GetEdgeCount(MeshHandle h)
    {
        if (!IsMeshHandleValid(h))
        {
            return 0;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return 0;
        }
        return e.edgeCount;
    }

    public static sg_view GetEdgeStorageView(MeshHandle h)
    {
        sg_view invalid = new sg_view { id = SG_INVALID_ID };
        if (!IsMeshHandleValid(h))
        {
            return invalid;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash || e.edgeCount == 0)
        {
            return invalid;
        }
        return e.edgeStorageView;
    }

    public static void SetMeshKind(MeshHandle h, MeshKind kind)
    {
        if (!IsMeshHandleValid(h))
        {
            return;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return;
        }
        e.kind = kind;
    }

    public static MeshKind GetMeshKind(MeshHandle h)
    {
        if (!IsMeshHandleValid(h))
        {
            return MESH_KIND_UNKNOWN;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return MESH_KIND_UNKNOWN;
        }
        return e.kind;
    }

    // Returns false on an invalid handle. C leaves *out untouched then; C# `out` gets default.
    public static bool GetMeshBuffers(MeshHandle h, out MeshBuffers outBuffers)
    {
        outBuffers = default;
        if (!IsMeshHandleValid(h))
        {
            return false;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            return false;
        }
        outBuffers.vbo = e.vbo;
        outBuffers.ibo = e.ibo;
        outBuffers.indexCount = e.indexCount;
        return true;
    }

    public static void AddMeshReference(MeshHandle h)
    {
        if (!IsMeshHandleValid(h))
        {
            return;
        }
        ref Entry e = ref s_geom.entries[h.index];
        System.Diagnostics.Debug.Assert(e.refCount > 0 && e.hash == h.hash);
        e.refCount += 1;
    }

    public static void ReleaseMeshReference(MeshHandle h)
    {
        if (!IsMeshHandleValid(h))
        {
            return;
        }
        ref Entry e = ref s_geom.entries[h.index];
        System.Diagnostics.Debug.Assert(e.refCount > 0 && e.hash == h.hash);
        e.refCount -= 1;
        if (e.refCount == 0)
        {
            sg_destroy_buffer(e.ibo);
            sg_destroy_buffer(e.vbo);
            if (e.edgeCount > 0)
            {
                sg_destroy_view(e.edgeStorageView);
                sg_destroy_buffer(e.edgeBuf);
#if WEB || __ANDROID__
                sg_destroy_image(e.edgeImage);
#endif
            }
            e.hash = 0;
            e.indexCount = 0;
            e.edgeBuf.id = SG_INVALID_ID;
            e.edgeStorageView.id = SG_INVALID_ID;
            e.edgeCount = 0;
            e.count = 0;
            e.xpCount = 0;
            // Keep instances/xpInstances/capacities for the slot's next tenant.
        }
    }

    public static void ResetFrameForMeshes()
    {
        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            s_geom.entries[i].count = 0;
            s_geom.entries[i].xpCount = 0;
        }
        s_geom.drawSpanCount = 0;
        s_geom.mirrorDrawSpanCount = 0;
        s_geom.xpDrawCount = 0;
        s_geom.edgeBatchCount = 0;
    }

    private static void PackMat4ToInstance(in Mat4 transform, b3Vec3 scale, Vec4 baseColor, float metallic, float roughness,
        MeshMaterialMode materialMode, float gridCellSize, TransparentShadowCast shadowCast, GeomInstance* inst)
    {
        // 3x4 affine pack identical to PackXformRows in renderer.c. Rotation
        // rows in .xyz, translation column in .w of each row.
        inst->xform_row0.x = transform.cx.x;
        inst->xform_row0.y = transform.cy.x;
        inst->xform_row0.z = transform.cz.x;
        inst->xform_row0.w = transform.cw.x;
        inst->xform_row1.x = transform.cx.y;
        inst->xform_row1.y = transform.cy.y;
        inst->xform_row1.z = transform.cz.y;
        inst->xform_row1.w = transform.cw.y;
        inst->xform_row2.x = transform.cx.z;
        inst->xform_row2.y = transform.cy.z;
        inst->xform_row2.z = transform.cz.z;
        inst->xform_row2.w = transform.cw.z;

        inst->base_color = baseColor;

        inst->scale.x = scale.x;
        inst->scale.y = scale.y;
        inst->scale.z = scale.z;
        inst->scale.w = 0.0f;

        // overload material.w with the shadow-cast bit for SOLID shapes.
        // GROUND_GRID's gridCellSize stays put, the geom FS reads material.w
        // only inside the GROUND_GRID branch (`v_material.z > 0.5`), so SOLID
        // shapes can repurpose the slot. Ground shapes are always opaque +
        // FULL by usage, the dual use is safe by construction. Renderer-side
        // shadow-cast queries go through MeshXpInstance.shadowCast, not
        // material.w, so this packing is purely about keeping the GPU
        // instance-struct stride unchanged.
        bool isGround = (materialMode == MESH_MATERIAL_MODE_GROUND_GRID);
        inst->material.x = metallic;
        inst->material.y = roughness;
        inst->material.z = (float)materialMode;
        inst->material.w = isGround ? gridCellSize : ((shadowCast == TRANSPARENT_SHADOW_FULL) ? 1.0f : 0.0f);
    }

    private static b3Vec3 GetOriginFromInstance(GeomInstance* inst)
    {
        return V3(inst->xform_row0.w, inst->xform_row1.w, inst->xform_row2.w);
    }

    public static void AppendMesh(MeshHandle h, b3Transform transform, b3Vec3 scale, Vec4 baseColor, float metallic,
        float roughness, MeshMaterialMode materialMode, float gridCellSize, TransparentShadowCast shadowCast)
    {
        if (!IsMeshHandleValid(h))
        {
            return;
        }
        ref Entry e = ref s_geom.entries[h.index];
        if (e.refCount == 0 || e.hash != h.hash)
        {
            // Stale handle, slot got reused. Caller messed up retain/release.
            return;
        }

        bool xp = baseColor.w < 1.0f;
        ref GeomInstance* arr = ref (xp ? ref e.xpInstances : ref e.instances);
        ref int cnt = ref (xp ? ref e.xpCount : ref e.count);
        ref int cap = ref (xp ? ref e.xpCapacity : ref e.capacity);

        if (cnt >= cap)
        {
            int newCap = cap == 0 ? INITIAL_PER_ENTRY_CAPACITY : cap * 2;
            GeomInstance* grown = (GeomInstance*)NativeMemory.Realloc(arr, (nuint)newCap * (nuint)sizeof(GeomInstance));
            if (grown == null)
            {
                SLog.Error($"error: per-entry{(xp ? "(xp)" : "")} grow failed (newCap={newCap})", "box3d");
                return;
            }
            arr = grown;
            cap = newCap;
        }
        Mat4 m = MakeMat4FromTransform(transform, b3Vec3_one);
        PackMat4ToInstance(in m, scale, baseColor, metallic, roughness, materialMode, gridCellSize, shadowCast,
            &arr[cnt++]);
    }

    // Pack per-entry instances into the global GPU buffer. Called once per
    // frame by the renderer before draw. Returns the total instance count
    // (opaque + transparent combined, transparent instances live in a
    // separate GPU buffer accessed through GetTransparentMeshInstanceView).
    public static int UploadMeshInstances()
    {
        // Opaque pack
        int total = 0;
        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            total += s_geom.entries[i].count;
        }
        s_geom.drawSpanCount = 0;
        if (total > MAX_GEOM_INSTANCES_GLOBAL)
        {
            SLog.Error($"error: {total} opaque instances exceeds global cap {MAX_GEOM_INSTANCES_GLOBAL}", "box3d");
            total = MAX_GEOM_INSTANCES_GLOBAL;
        }
        int opaqueCursor = 0;
        if (total > 0)
        {
            if (total > s_geom.uploadScratchCap)
            {
                GeomInstance* grown = (GeomInstance*)NativeMemory.Realloc(s_geom.uploadScratch,
                    (nuint)total * (nuint)sizeof(GeomInstance));
                if (grown == null)
                {
                    SLog.Error("error: upload scratch grow failed", "box3d");
                    return 0;
                }
                s_geom.uploadScratch = grown;
                s_geom.uploadScratchCap = total;
            }

            for (int i = 0; i < s_geom.entryCount && opaqueCursor < total; ++i)
            {
                ref Entry e = ref s_geom.entries[i];
                if (e.refCount == 0 || e.count == 0)
                {
                    continue;
                }
                int take = e.count;
                if (opaqueCursor + take > total)
                {
                    take = total - opaqueCursor;
                }

                // Stable-partition the run, positive-determinant instances first
                // then mirror-scaled ones. Rotation is proper so sign(scale.x*y*z)
                // is the winding sign. The two sub-runs stay contiguous, the
                // renderer draws the front part back-culled and the tail (mirror)
                // front-culled.
                GeomInstance* dst = &s_geom.uploadScratch[opaqueCursor];
                int posCount = 0;
                for (int k = 0; k < take; ++k)
                {
                    GeomInstance* inst = &e.instances[k];
                    if (inst->scale.x * inst->scale.y * inst->scale.z >= 0.0f)
                    {
                        dst[posCount++] = *inst;
                    }
                }
                int negCount = 0;
                for (int k = 0; k < take; ++k)
                {
                    GeomInstance* inst = &e.instances[k];
                    if (inst->scale.x * inst->scale.y * inst->scale.z < 0.0f)
                    {
                        dst[posCount + negCount++] = *inst;
                    }
                }
                e.firstInstance = opaqueCursor;

                if (posCount > 0)
                {
                    MeshDrawSpan span;
                    span.vbo = e.vbo;
                    span.ibo = e.ibo;
                    span.indexCount = e.indexCount;
                    span.firstInstance = opaqueCursor;
                    span.instanceCount = posCount;
                    s_geom.drawSpans[s_geom.drawSpanCount++] = span;
                }
                if (negCount > 0)
                {
                    MeshDrawSpan span;
                    span.vbo = e.vbo;
                    span.ibo = e.ibo;
                    span.indexCount = e.indexCount;
                    span.firstInstance = opaqueCursor + posCount;
                    span.instanceCount = negCount;
                    s_geom.mirrorDrawSpans[s_geom.mirrorDrawSpanCount++] = span;
                }

                // Edge batch covers the whole run, partition order is irrelevant
                // to the edge pass (each instance draws via firstInstance + index).
                if (e.edgeCount > 0)
                {
                    MeshEdgeBatch eb;
                    eb.kind = e.kind;
                    eb.edgeStorageView = e.edgeStorageView;
                    eb.edgeCount = e.edgeCount;
                    eb.firstInstance = opaqueCursor;
                    eb.instanceCount = take;
                    eb.isTransparent = false;
                    s_geom.edgeBatches[s_geom.edgeBatchCount++] = eb;
                }

                opaqueCursor += take;
            }

            sg_range r;
            r.ptr = s_geom.uploadScratch;
            r.size = (nuint)opaqueCursor * (nuint)sizeof(GeomInstance);
            sg_update_buffer(s_geom.instBuf, in r);
        }

        // Transparent pack
        int xpTotal = 0;
        for (int i = 0; i < s_geom.entryCount; ++i)
        {
            xpTotal += s_geom.entries[i].xpCount;
        }
        s_geom.xpDrawCount = 0;
        if (xpTotal > MAX_GEOM_XP_INSTANCES_GLOBAL)
        {
            SLog.Error($"error: {xpTotal} transparent instances exceeds cap {MAX_GEOM_XP_INSTANCES_GLOBAL}", "box3d");
            xpTotal = MAX_GEOM_XP_INSTANCES_GLOBAL;
        }
        int xpCursor = 0;
        if (xpTotal > 0)
        {
            if (xpTotal > s_geom.xpUploadScratchCap)
            {
                GeomInstance* grown = (GeomInstance*)NativeMemory.Realloc(s_geom.xpUploadScratch,
                    (nuint)xpTotal * (nuint)sizeof(GeomInstance));
                if (grown == null)
                {
                    SLog.Error("error: xp upload scratch grow failed", "box3d");
                    return opaqueCursor;
                }
                s_geom.xpUploadScratch = grown;
                s_geom.xpUploadScratchCap = xpTotal;
            }

            // Walk each entry's xpInstances and emit one xpDraws entry per
            // instance. The xp draw list is a flat per-instance enumeration,
            // the renderer's back-to-front sort consumes individual entries,
            // not per-entry spans (transparent draws can't share a single
            // sg_draw across entries with different vbo/ibo).
            for (int i = 0; i < s_geom.entryCount && xpCursor < xpTotal; ++i)
            {
                ref Entry e = ref s_geom.entries[i];
                if (e.refCount == 0 || e.xpCount == 0)
                {
                    continue;
                }
                int take = e.xpCount;
                if (xpCursor + take > xpTotal)
                {
                    take = xpTotal - xpCursor;
                }
                NativeMemory.Copy(e.xpInstances, &s_geom.xpUploadScratch[xpCursor], (nuint)take * (nuint)sizeof(GeomInstance));
                e.xpFirstInstance = xpCursor;
                for (int k = 0; k < take && s_geom.xpDrawCount < MAX_GEOM_XP_INSTANCES_GLOBAL; ++k)
                {
                    GeomInstance* src = &e.xpInstances[k];
                    MeshXpInstance d;
                    d.vbo = e.vbo;
                    d.ibo = e.ibo;
                    d.indexCount = e.indexCount;
                    d.firstInstance = xpCursor + k;
                    d.origin = GetOriginFromInstance(src);
                    // shadowCast is packed into material.w for SOLID shapes,
                    // GROUND_GRID can't be transparent in practice (ground
                    // shapes are submitted opaque), so reading material.w as
                    // the cast bit is safe for everything that lands here.
                    d.shadowCast = src->material.w;
                    s_geom.xpDraws[s_geom.xpDrawCount++] = d;
                }

                // Edge batch for this entry's xp run. The edge pass draws all
                // xp instances of an entry in a single sg_draw, it doesn't
                // need per-instance back-to-front ordering (depth test handles
                // occlusion against opaque scene, edges over transparent
                // shapes blend additively without ordering concerns).
                if (e.edgeCount > 0)
                {
                    MeshEdgeBatch eb;
                    eb.kind = e.kind;
                    eb.edgeStorageView = e.edgeStorageView;
                    eb.edgeCount = e.edgeCount;
                    eb.firstInstance = xpCursor;
                    eb.instanceCount = take;
                    eb.isTransparent = true;
                    s_geom.edgeBatches[s_geom.edgeBatchCount++] = eb;
                }

                xpCursor += take;
            }

            sg_range xr;
            xr.ptr = s_geom.xpUploadScratch;
            xr.size = (nuint)xpCursor * (nuint)sizeof(GeomInstance);
            sg_update_buffer(s_geom.xpInstBuf, in xr);
        }

        return opaqueCursor + xpCursor;
    }

    public static int GetMeshDrawSpanCount()
    {
        return s_geom.drawSpanCount;
    }

    public static MeshDrawSpan GetMeshDrawSpan(int i)
    {
        System.Diagnostics.Debug.Assert(i >= 0 && i < s_geom.drawSpanCount);
        return s_geom.drawSpans[i];
    }

    // Mirror spans carry negative-determinant (mirror-scaled) instances. Their
    // flipped winding needs the opposite cull face, so the renderer draws them
    // with a front-cull pipeline after the back-cull pass over the normal spans.
    // Usually empty, only a few sample scenes mirror a mesh.
    public static int GetMeshMirrorDrawSpanCount()
    {
        return s_geom.mirrorDrawSpanCount;
    }

    public static MeshDrawSpan GetMeshMirrorDrawSpan(int i)
    {
        System.Diagnostics.Debug.Assert(i >= 0 && i < s_geom.mirrorDrawSpanCount);
        return s_geom.mirrorDrawSpans[i];
    }

    // Bound to the geom pipeline by the renderer. Exposed so renderer.c can
    // bind a single view across all draws without recreating it per span.
    public static sg_view GetMeshInstanceView()
    {
        return s_geom.instView;
    }

    // Transparent geom queries. Returns the count of transparent geom
    // instances submitted this frame (after UploadMeshInstances) and the
    // per-instance metadata for each.
    public static int GetTransparentMeshInstanceCount()
    {
        return s_geom.xpDrawCount;
    }

    public static MeshXpInstance GetTransparentMeshInstance(int i)
    {
        System.Diagnostics.Debug.Assert(i >= 0 && i < s_geom.xpDrawCount);
        return s_geom.xpDraws[i];
    }

    public static sg_view GetTransparentMeshInstanceView()
    {
        return s_geom.xpInstView;
    }

#if WEB || __ANDROID__
    // WebGL2: the instance streams are per-instance vertex buffers (see WebInstancing.cs).
    public static sg_buffer GetMeshInstanceBuffer()
    {
        return s_geom.instBuf;
    }

    public static sg_buffer GetTransparentMeshInstanceBuffer()
    {
        return s_geom.xpInstBuf;
    }
#endif

    // Per-entry edge-draw batches built during UploadMeshInstances.
    public static int GetMeshEdgeBatchCount()
    {
        return s_geom.edgeBatchCount;
    }

    public static MeshEdgeBatch GetMeshEdgeBatch(int i)
    {
        System.Diagnostics.Debug.Assert(i >= 0 && i < s_geom.edgeBatchCount);
        return s_geom.edgeBatches[i];
    }

    // Total registry entry count for diagnostics.
    public static int GetMeshEntryCount()
    {
        return s_geom.entryCount;
    }
}
