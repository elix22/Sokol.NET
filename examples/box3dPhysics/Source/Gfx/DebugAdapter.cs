// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/debug_adapter.h + debug_adapter.c.
//
// The b3DebugDraw / b3WorldDef callbacks are native -> managed calls ([UnmanagedCallersOnly]).
// An exception escaping one of them kills the process, so every callback body is guarded.
// The per-shape userShape pointer handed to Box3D is the address of a slot in a fixed native
// pool (never relocates), exactly like the C static pool: no GCHandle per shape.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Box3DSamples;

public static unsafe partial class DebugAdapter
{
    // World-space minor-cell size of the procedural ground grid (meters). Major
    // lines fire every 10 cells inside the shader. Shared so the host can wrap the
    // draw origin to the grid period and keep the grid crisp far from the origin.
    public const float BOX3D_GROUND_GRID_CELL_SIZE = 1.0f;

    // Shapes carrying this name draw with the grid instead of a solid material.
    public const string BOX3D_GROUND_SHAPE_NAME = "ground";

    private const int BOX3D_USER_SHAPE_CAPACITY = 65536;
    private const int BOX3D_FREELIST_END = -1;
    private const int BOX3D_MATERIAL_OVERRIDE_CAPACITY = 256;

    private enum DebugShapeKind
    {
        Box3DUS_Free = 0,
        Box3DUS_Sphere,
        Box3DUS_Capsule,
        Box3DUS_Hull,
        Box3DUS_Mesh,
        Box3DUS_HeightField,
        Box3DUS_Compound,
    }

    private struct DebugSphere
    {
        public b3Vec3 center;
        public float radius;
    }

    private struct DebugCapsule
    {
        public b3Transform localFrame;
        public float halfLength;
        public float radius;
    }

    // A slice of a mesh holding the triangles that share one material color.
    // A zero color draws with the shape color.
    private struct DebugMeshPart
    {
        public MeshHandle handle;
        public uint color;
    }

    // Hull/mesh/heightfield. Scale only for mesh. A top-level mesh whose material
    // slots carry different custom colors is drawn as parts, one per color. The
    // slot colors are snapshot so a runtime material change rebuilds the parts.
    // The whole mesh handle is kept for highlight and material overrides.
    private struct DebugMesh
    {
        public MeshHandle handle;
        public b3Vec3 scale;
        public b3MeshData* data;
        public uint* slotColors;
        public int slotCount;
        public DebugMeshPart* parts;
        public int partCount;
    }

    // firstChild walks every child. To draw only the visible ones the
    // compound tree is queried by child index, so keep the source data
    // and a childIndex to pool slot map alongside the list head.
    private struct DebugCompound
    {
        public int firstChild;
        public b3CompoundData* data;
        public int* childMap;
        public int childMapCount;
    }

    // C: the anonymous union inside DebugShape.
    [StructLayout(LayoutKind.Explicit)]
    private struct DebugShapeUnion
    {
        [FieldOffset(0)] public DebugSphere sphere;
        [FieldOffset(0)] public DebugCapsule capsule;
        [FieldOffset(0)] public DebugMesh geom;
        [FieldOffset(0)] public DebugCompound compound;
    }

    private struct DebugShape
    {
        public DebugShapeKind kind;
        // valid only when kind == Box3DUS_Free
        public int nextFree;
        public b3BodyType bodyType;
        public bool isGround;
        public b3ShapeId shapeId;
        public b3BodyId bodyId;
        public bool hasMaterial;
        public Vec4 color;
        public float metallic;
        public float roughness;

        // Compound children are flattened into their own pool slots. A child links
        // to its sibling through nextChild and is placed by childTransform under the
        // owning body transform. Identity transform and no sibling for top-level shapes.
        public int nextChild;
        public b3Transform childTransform;
        public DebugShapeUnion u;
    }

    private struct MaterialOverride
    {
        public b3ShapeId shapeId;
        public Vec4 color;
        public float metallic;
        public float roughness;
    }

    // C: static AdapterState s_adapter. The pool, the overrides and guiDraw live in native memory
    // (allocated once, never freed or moved): Box3D keeps pointers into the pool, and GetGuiDraw
    // hands out a b3DebugDraw* that must stay valid.
    private struct AdapterState
    {
        public int firstFree;
        public int allocCount;

        // Per-shape PBR overrides
        public int materialOverrideCount;

        public b3BodyId selectedBodyId;
        public b3ShapeId selectedShapeId;

        public bool transparentDynamic;
        public bool transparentKinematic;

        // One body drawn with reduced alpha, such as a character the camera is close to
        public b3BodyId alphaBodyId;
        public float bodyAlpha;

        // View box for compound child culling, world space, refreshed once per frame.
        public b3AABB viewBounds;
        public bool hasViewBounds;

        // Compound children appended vs total this frame. Diagnostic readout.
        public int lastCompoundAppended;
        public int lastCompoundTotal;
    }

    private static AdapterState s_adapter;
    private static DebugShape* s_pool;                         // [BOX3D_USER_SHAPE_CAPACITY]
    private static MaterialOverride* s_materialOverrides;      // [BOX3D_MATERIAL_OVERRIDE_CAPACITY]

    // Function pointers, drawingBounds, and context inside this struct are NOT used.
    // Only used for settings
    private static b3DebugDraw* s_guiDraw;

    // Per-bodyType PBR material defaults. Indexed by b3BodyType
    // (b3_staticBody = 0, b3_kinematicBody = 1, b3_dynamicBody = 2).
    // static readonly arrays, not `ReadOnlySpan<float> X => [...]` properties: those call RuntimeHelpers.CreateSpan on
    // every read in unoptimized (Debug / debugger-attached) code - it was two thirds of Sample.Step there (per shape).
    private static readonly float[] kBodyTypeMetallic = [0.0f, 0.0f, 0.0f];
    private static readonly float[] kBodyTypeRoughness = [0.70f, 0.55f, 0.40f];

    // PBR presets packed into the debug color high byte. Indexed by b3DebugMaterial.
    // Default (0) is unused here, the caller falls back to the per-bodyType table.
    //                                                       default matte soft dead glossy metal
    private static readonly float[] kDebugMaterialMetallic = [0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.85f];
    private static readonly float[] kDebugMaterialRoughness = [0.50f, 0.85f, 0.65f, 0.95f, 0.30f, 0.35f];

    // The C statics are zero-initialized at load; allocate the native equivalents zeroed on first use.
    private static void EnsureAllocated()
    {
        if (s_pool != null)
        {
            return;
        }
        s_pool = (DebugShape*)NativeMemory.AllocZeroed((nuint)BOX3D_USER_SHAPE_CAPACITY, (nuint)sizeof(DebugShape));
        s_materialOverrides = (MaterialOverride*)NativeMemory.AllocZeroed((nuint)BOX3D_MATERIAL_OVERRIDE_CAPACITY,
            (nuint)sizeof(MaterialOverride));
        s_guiDraw = (b3DebugDraw*)NativeMemory.AllocZeroed((nuint)sizeof(b3DebugDraw));
    }

    private static void ReleaseMeshParts(DebugMesh* geom)
    {
        for (int i = 0; i < geom->partCount; ++i)
        {
            ReleaseMeshReference(geom->parts[i].handle);
        }
        NativeMemory.Free(geom->parts);
        NativeMemory.Free(geom->slotColors);
        geom->parts = null;
        geom->partCount = 0;
        geom->slotColors = null;
        geom->slotCount = 0;
    }

    // Group the mesh triangles by the custom color of their material slot. Slots
    // sharing a color share a part, so a conveyor with many belt slots of one
    // color costs one draw. Nothing is split when every used slot has one color.
    private static void BuildMeshParts(DebugShape* us)
    {
        DebugMesh* geom = &us->u.geom;
        ReleaseMeshParts(geom);

        b3MeshData* data = geom->data;
        byte* indices = data != null ? b3GetMeshMaterialIndices(data) : null;
        int slotCount = b3Shape_GetMeshMaterialCount(us->shapeId);
        if (indices == null || slotCount <= 1)
        {
            return;
        }

        geom->slotColors = (uint*)NativeMemory.Alloc((nuint)slotCount * sizeof(uint));
        byte* used = (byte*)NativeMemory.AllocZeroed((nuint)slotCount, 1);
        byte* mask = (byte*)NativeMemory.Alloc((nuint)slotCount);
        uint* colors = (uint*)NativeMemory.Alloc((nuint)slotCount * sizeof(uint));
        if (geom->slotColors == null || used == null || mask == null || colors == null)
        {
            NativeMemory.Free(used);
            NativeMemory.Free(mask);
            NativeMemory.Free(colors);
            NativeMemory.Free(geom->slotColors);
            geom->slotColors = null;
            return;
        }
        geom->slotCount = slotCount;

        for (int i = 0; i < slotCount; ++i)
        {
            geom->slotColors[i] = b3Shape_GetMeshSurfaceMaterial(us->shapeId, i).customColor;
        }

        for (int t = 0; t < data->triangleCount; ++t)
        {
            int slot = indices[t] < slotCount ? indices[t] : slotCount - 1;
            used[slot] = 1;
        }

        int colorCount = 0;
        for (int i = 0; i < slotCount; ++i)
        {
            if (used[i] == 0)
            {
                continue;
            }
            bool found = false;
            for (int j = 0; j < colorCount; ++j)
            {
                if (colors[j] == geom->slotColors[i])
                {
                    found = true;
                    break;
                }
            }
            if (found == false)
            {
                colors[colorCount++] = geom->slotColors[i];
            }
        }

        if (colorCount > 1)
        {
            geom->parts = (DebugMeshPart*)NativeMemory.Alloc((nuint)colorCount * (nuint)sizeof(DebugMeshPart));
            for (int j = 0; geom->parts != null && j < colorCount; ++j)
            {
                for (int i = 0; i < slotCount; ++i)
                {
                    mask[i] = (used[i] != 0 && geom->slotColors[i] == colors[j]) ? (byte)1 : (byte)0;
                }

                MeshHandle handle = FindOrAddMeshSubset(in *data, mask, slotCount);
                if (IsMeshHandleValid(handle) == false)
                {
                    // Fall back to drawing the whole mesh in the shape color
                    for (int k = 0; k < geom->partCount; ++k)
                    {
                        ReleaseMeshReference(geom->parts[k].handle);
                    }
                    NativeMemory.Free(geom->parts);
                    geom->parts = null;
                    geom->partCount = 0;
                    break;
                }

                geom->parts[geom->partCount].handle = handle;
                geom->parts[geom->partCount].color = colors[j];
                geom->partCount += 1;
            }
        }

        NativeMemory.Free(used);
        NativeMemory.Free(mask);
        NativeMemory.Free(colors);
    }

    // Rebuild the parts when a slot color changed since they were built
    private static void RefreshMeshParts(DebugShape* us)
    {
        DebugMesh* geom = &us->u.geom;
        if (geom->slotCount <= 1)
        {
            return;
        }

        for (int i = 0; i < geom->slotCount; ++i)
        {
            if (b3Shape_GetMeshSurfaceMaterial(us->shapeId, i).customColor != geom->slotColors[i])
            {
                BuildMeshParts(us);
                return;
            }
        }
    }

    public static void InitAdapter()
    {
        EnsureAllocated();
        for (int i = 0; i < BOX3D_USER_SHAPE_CAPACITY; ++i)
        {
            s_pool[i].kind = DebugShapeKind.Box3DUS_Free;
            s_pool[i].nextFree = (i + 1 < BOX3D_USER_SHAPE_CAPACITY) ? (i + 1) : BOX3D_FREELIST_END;
        }
        s_adapter.firstFree = 0;
        s_adapter.allocCount = 0;
        s_adapter.materialOverrideCount = 0;
        s_adapter.selectedBodyId = b3_nullBodyId;
        s_adapter.selectedShapeId = b3_nullShapeId;
        s_adapter.transparentDynamic = false;
        s_adapter.transparentKinematic = false;
        s_adapter.alphaBodyId = b3_nullBodyId;
        s_adapter.bodyAlpha = 1.0f;

        s_adapter.hasViewBounds = false;
        s_adapter.lastCompoundAppended = 0;
        s_adapter.lastCompoundTotal = 0;

        *s_guiDraw = b3DefaultDebugDraw();
        s_guiDraw->drawShapes = true;
    }

    // Unconditionally flush the debug-shape pool: release the GPU mesh references
    // held by live hull/mesh/heightfield shapes and rebuild the free list. Call
    // before b3DestroyWorld (or on scene switch). Defensive even when
    // destroyDebugShape already fired for every shape. After this,
    // GetDebugShapeCount() == 0 and the next world allocates from the pool bottom.
    public static void ResetAdapterPool()
    {
        EnsureAllocated();

        // Release GPU mesh refs still held by live geom shapes, then rebuild the
        // free list from scratch. Mirrors InitAdapter's pool setup. The O(capacity)
        // sweep is cheap and guarantees a clean slate even if a shape leaked a ref.
        for (int i = 0; i < BOX3D_USER_SHAPE_CAPACITY; ++i)
        {
            DebugShape* us = &s_pool[i];
            if (us->kind == DebugShapeKind.Box3DUS_Hull || us->kind == DebugShapeKind.Box3DUS_Mesh ||
                us->kind == DebugShapeKind.Box3DUS_HeightField)
            {
                ReleaseMeshParts(&us->u.geom);
                ReleaseMeshReference(us->u.geom.handle);
            }
            else if (us->kind == DebugShapeKind.Box3DUS_Compound)
            {
                // A scene switch can sweep the pool before the destroy callback fires,
                // so free the child map here too.
                NativeMemory.Free(us->u.compound.childMap);
                us->u.compound.childMap = null;
            }
            us->kind = DebugShapeKind.Box3DUS_Free;
            us->nextFree = (i + 1 < BOX3D_USER_SHAPE_CAPACITY) ? (i + 1) : BOX3D_FREELIST_END;
        }
        s_adapter.firstFree = 0;
        s_adapter.allocCount = 0;

        s_adapter.materialOverrideCount = 0;
        s_adapter.selectedBodyId = b3_nullBodyId;
        s_adapter.selectedShapeId = b3_nullShapeId;
        s_adapter.transparentDynamic = false;
        s_adapter.transparentKinematic = false;
        s_adapter.alphaBodyId = b3_nullBodyId;
        s_adapter.bodyAlpha = 1.0f;

        s_adapter.hasViewBounds = false;
        s_adapter.lastCompoundAppended = 0;
        s_adapter.lastCompoundTotal = 0;
    }

    public static b3DebugDraw* GetGuiDraw()
    {
        EnsureAllocated();
        return s_guiDraw;
    }

    public static void ApplyGuiFlags(ref b3DebugDraw outDraw)
    {
        EnsureAllocated();
        outDraw.forceScale = s_guiDraw->forceScale;
        outDraw.jointScale = s_guiDraw->jointScale;
        outDraw.drawShapes = s_guiDraw->drawShapes;
        outDraw.drawJoints = s_guiDraw->drawJoints;
        outDraw.drawJointExtras = s_guiDraw->drawJointExtras;
        outDraw.drawBounds = s_guiDraw->drawBounds;
        outDraw.drawMass = s_guiDraw->drawMass;
        outDraw.drawSleep = s_guiDraw->drawSleep;
        outDraw.drawBodyNames = s_guiDraw->drawBodyNames;
        outDraw.drawContacts = s_guiDraw->drawContacts;
        outDraw.drawAnchorA = s_guiDraw->drawAnchorA;
        outDraw.drawGraphColors = s_guiDraw->drawGraphColors;
        outDraw.drawContactFeatures = s_guiDraw->drawContactFeatures;
        outDraw.drawContactNormals = s_guiDraw->drawContactNormals;
        outDraw.drawContactForces = s_guiDraw->drawContactForces;
        outDraw.drawIslands = s_guiDraw->drawIslands;
    }

    public static void SetTransparentDynamic(bool enabled)
    {
        s_adapter.transparentDynamic = enabled;
    }

    public static void SetTransparentKinematic(bool enabled)
    {
        s_adapter.transparentKinematic = enabled;
    }

    public static void SetBodyAlpha(b3BodyId bodyId, float alpha)
    {
        s_adapter.alphaBodyId = bodyId;
        s_adapter.bodyAlpha = alpha;
    }

    // View box for compound child culling, world space. Set once per frame before
    // b3World_Draw. A compound then submits only the children overlapping this box
    // instead of walking its entire child set.
    public static void SetViewBounds(b3AABB bounds)
    {
        s_adapter.viewBounds = bounds;
        s_adapter.hasViewBounds = true;

        // Called once per frame ahead of the draw walk, so clear the child tally here.
        s_adapter.lastCompoundAppended = 0;
        s_adapter.lastCompoundTotal = 0;
    }

    // Children appended in the last draw, and the total across drawn compounds.
    // C accepts outTotal == NULL; callers that passed NULL use `out _`.
    public static int GetLastCompoundDrawStats(out int outTotal)
    {
        outTotal = s_adapter.lastCompoundTotal;
        return s_adapter.lastCompoundAppended;
    }

    // Tag a Box3D shape so the renderer draws it with the procedural ground grid. The tag is the shape
    // name, which lives in the world rather than in the renderer, so it is captured by a recording and
    // comes back on replay. Ignores an invalid shape, which lets a scene hand over a ground it may not
    // have created.
    public static void SetGroundShape(b3ShapeId shapeId)
    {
        if (b3Shape_IsValid(shapeId) == false)
        {
            return;
        }

        b3Shape_SetName(shapeId, BOX3D_GROUND_SHAPE_NAME);
    }

    public static void SetShapeMaterial(b3ShapeId shapeId, Vec4 color, float metallic, float roughness)
    {
        EnsureAllocated();
        for (int i = 0; i < s_adapter.materialOverrideCount; ++i)
        {
            if (B3_ID_EQUALS(s_materialOverrides[i].shapeId, shapeId))
            {
                s_materialOverrides[i].color = color;
                s_materialOverrides[i].metallic = metallic;
                s_materialOverrides[i].roughness = roughness;
                return;
            }
        }

        if (s_adapter.materialOverrideCount >= BOX3D_MATERIAL_OVERRIDE_CAPACITY)
        {
            return;
        }

        int index = s_adapter.materialOverrideCount++;
        s_materialOverrides[index].shapeId = shapeId;
        s_materialOverrides[index].color = color;
        s_materialOverrides[index].metallic = metallic;
        s_materialOverrides[index].roughness = roughness;
    }

    public static int GetDebugShapeCount()
    {
        return s_adapter.allocCount;
    }

    public static void SetSelectedBody(b3BodyId bodyId)
    {
        s_adapter.selectedBodyId = b3Body_IsValid(bodyId) ? bodyId : b3_nullBodyId;
        s_adapter.selectedShapeId = b3_nullShapeId;
    }

    public static void SetSelectedShape(b3ShapeId shapeId)
    {
        s_adapter.selectedShapeId = b3Shape_IsValid(shapeId) ? shapeId : b3_nullShapeId;
        s_adapter.selectedBodyId = b3_nullBodyId;
    }

    public static void ClearSelection()
    {
        s_adapter.selectedBodyId = b3_nullBodyId;
        s_adapter.selectedShapeId = b3_nullShapeId;
    }

    public static b3BodyId GetSelectedBody()
    {
        return s_adapter.selectedBodyId;
    }

    public static bool IsBodySelected(b3BodyId bodyId)
    {
        if (B3_IS_NULL(s_adapter.selectedBodyId))
        {
            return false;
        }

        return B3_ID_EQUALS(s_adapter.selectedBodyId, bodyId);
    }

    private static bool IsShapeSelected(b3ShapeId shapeId)
    {
        if (B3_IS_NULL(s_adapter.selectedShapeId))
        {
            return false;
        }

        return B3_ID_EQUALS(s_adapter.selectedShapeId, shapeId);
    }

    private static HighlightKind ResolveHighlightKind(b3BodyId bodyId, b3ShapeId shapeId)
    {
        return (IsShapeSelected(shapeId) || IsBodySelected(bodyId)) ? HIGHLIGHT_KIND_SELECT : HIGHLIGHT_KIND_NONE;
    }

    private static int AllocDebugShape()
    {
        if (s_adapter.firstFree == BOX3D_FREELIST_END)
        {
            return -1;
        }
        int index = s_adapter.firstFree;
        s_adapter.firstFree = s_pool[index].nextFree;
        s_adapter.allocCount += 1;
        return index;
    }

    private static void FreeDebugShape(int index)
    {
        System.Diagnostics.Debug.Assert(index >= 0 && index < BOX3D_USER_SHAPE_CAPACITY);

        // A sample switch cleans the pool twice: ResetAdapterPool sweeps it, then
        // b3DestroyWorld fires the destroy callback per shape. Relinking a slot
        // that is already free loops the free list, and a later alloc then hands
        // one slot to two shapes so the second overwrites the first.
        if (s_pool[index].kind == DebugShapeKind.Box3DUS_Free)
        {
            return;
        }

        s_pool[index].kind = DebugShapeKind.Box3DUS_Free;
        s_pool[index].nextFree = s_adapter.firstFree;
        s_adapter.firstFree = index;
        s_adapter.allocCount -= 1;
    }

    // Color + transform helpers

    // b3HexColor is the SVG palette as 0xRRGGBB hex literals, sRGB-encoded,
    // like every CSS/SVG color.

    // sRGB values used directly as linear albedo for overlays and in world text
    private static Vec4 HexColorToVec4(b3HexColor color)
    {
        uint v = (uint)color;
        float r = (float)((v >> 16) & 0xFFu) * (1.0f / 255.0f);
        float g = (float)((v >> 8) & 0xFFu) * (1.0f / 255.0f);
        float b = (float)(v & 0xFFu) * (1.0f / 255.0f);
        return MakeVec4(r, g, b, 1.0f);
    }

    private static Vec4 HexColorAToVec4(b3HexColor color, float alpha)
    {
        uint v = (uint)color;
        float r = (float)((v >> 16) & 0xFFu) * (1.0f / 255.0f);
        float g = (float)((v >> 8) & 0xFFu) * (1.0f / 255.0f);
        float b = (float)(v & 0xFFu) * (1.0f / 255.0f);
        return MakeVec4(r, g, b, alpha);
    }

    // sRGB EOTF, the standard piecewise curve (IEC 61966-2-1), one channel.
    private static float SRGBToLinear(float c)
    {
        return (c <= 0.04045f) ? (c * (1.0f / 12.92f)) : MathF.Pow((c + 0.055f) * (1.0f / 1.055f), 2.4f);
    }

    // sRGB 0xRRGGBB -> linear RGBA. Alpha carries no transfer function. Used
    // for lit shape base colors, see the HexColorToVec4 note above.
    private static Vec4 HexColorToLinear(b3HexColor color)
    {
        Vec4 s = HexColorToVec4(color);
        return MakeVec4(SRGBToLinear(s.x), SRGBToLinear(s.y), SRGBToLinear(s.z), s.w);
    }

    // Get a capsule transform to represent axial spin
    private static b3Transform GetCapsuleLocalFrame(b3Vec3 c1, b3Vec3 c2, out float outHalfLength)
    {
        b3Vec3 d = b3Sub(c2, c1);
        float length = b3Length(d);
        outHalfLength = 0.5f * length;

        b3Transform t;
        t.q = b3Quat_identity;
        if (length > 1.0e-6f)
        {
            b3Vec3 axis = b3MulSV(1.0f / length, d);

            // For rendering, the capsule axis is along x
            t.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisX, axis);
        }
        t.p = b3Lerp(c1, c2, 0.5f);
        return t;
    }

    private static void RefreshMaterialFromOverride(DebugShape* us)
    {
        us->hasMaterial = false;
        for (int i = 0; i < s_adapter.materialOverrideCount; ++i)
        {
            if (B3_ID_EQUALS(s_materialOverrides[i].shapeId, us->shapeId))
            {
                us->hasMaterial = true;
                us->color = s_materialOverrides[i].color;
                us->metallic = s_materialOverrides[i].metallic;
                us->roughness = s_materialOverrides[i].roughness;
                return;
            }
        }
    }

    private static void PopulateCommonFields(DebugShape* us, b3DebugShape* debugShape)
    {
        b3BodyId bodyId = b3Shape_GetBody(debugShape->shapeId);
        us->bodyType = b3Body_GetType(bodyId);
        // C strcmp; the binding marshals the name to a string (create path only, not per frame).
        us->isGround = b3Shape_GetName(debugShape->shapeId) == BOX3D_GROUND_SHAPE_NAME;
        us->shapeId = debugShape->shapeId;
        us->bodyId = bodyId;
        RefreshMaterialFromOverride(us);
    }

    // Resolve one compound child into its own pool slot, mirroring the top-level
    // create path. Hull and mesh children take a mesh reference released on destroy.
    // Common fields are inherited from the parent so material and highlight stay
    // keyed to the compound's single shape. Returns the pool index, or -1 if the
    // pool is full or the geometry could not be registered.
    private static int CreateCompoundChild(b3ChildShape* child, DebugShape* parent)
    {
        bool needsHandle = (child->type == b3ShapeType.b3_hullShape || child->type == b3ShapeType.b3_meshShape);
        MeshHandle handle = InvalidMeshHandle();
        if (child->type == b3ShapeType.b3_hullShape)
        {
            handle = FindOrAddHull(in *child->shape.hull);
        }
        else if (child->type == b3ShapeType.b3_meshShape)
        {
            handle = FindOrAddMesh(in *child->shape.mesh.data);
        }
        if (needsHandle && !IsMeshHandleValid(handle))
        {
            return -1;
        }

        int index = AllocDebugShape();
        if (index < 0)
        {
            if (needsHandle)
            {
                ReleaseMeshReference(handle);
            }
            return -1;
        }

        DebugShape* us = &s_pool[index];
        us->bodyType = parent->bodyType;
        us->isGround = parent->isGround;
        us->shapeId = parent->shapeId;
        us->bodyId = parent->bodyId;
        us->hasMaterial = parent->hasMaterial;
        us->color = parent->color;
        us->metallic = parent->metallic;
        us->roughness = parent->roughness;

        switch (child->type)
        {
            case b3ShapeType.b3_sphereShape:
                us->kind = DebugShapeKind.Box3DUS_Sphere;
                us->u.sphere.center = child->shape.sphere.center;
                us->u.sphere.radius = child->shape.sphere.radius;
                break;
            case b3ShapeType.b3_capsuleShape:
                us->kind = DebugShapeKind.Box3DUS_Capsule;
                us->u.capsule.localFrame =
                    GetCapsuleLocalFrame(child->shape.capsule.center1, child->shape.capsule.center2, out us->u.capsule.halfLength);
                us->u.capsule.radius = child->shape.capsule.radius;
                break;
            case b3ShapeType.b3_hullShape:
                us->kind = DebugShapeKind.Box3DUS_Hull;
                us->u.geom = default;
                us->u.geom.handle = handle;
                us->u.geom.scale = b3Vec3_one;
                break;
            case b3ShapeType.b3_meshShape:
                us->kind = DebugShapeKind.Box3DUS_Mesh;
                us->u.geom = default;
                us->u.geom.handle = handle;
                us->u.geom.scale = V3(child->shape.mesh.scale.x, child->shape.mesh.scale.y, child->shape.mesh.scale.z);
                break;
            default:
                System.Diagnostics.Debug.Assert(false);
                break;
        }

        us->childTransform = child->transform;
        us->nextChild = -1;
        return index;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void* AdapterCreateDebugShape(b3DebugShape* debugShape, void* context)
    {
        try
        {
            return CreateDebugShapeImpl(debugShape);
        }
        catch (Exception e)
        {
            SLog.Error($"createDebugShape: {e.Message}", "box3d");
            return null;
        }
    }

    private static void* CreateDebugShapeImpl(b3DebugShape* debugShape)
    {
        System.Diagnostics.Debug.Assert(debugShape != null);
        if (debugShape == null || s_pool == null)
        {
            return null; // InitAdapter has not run: skip the draw
        }

        if (debugShape->type == b3ShapeType.b3_sphereShape)
        {
            int index = AllocDebugShape();
            if (index < 0)
            {
                return null; // pool exhausted, Box3D treats NULL as "skip draw"
            }
            b3Sphere* sphere = (b3Sphere*)debugShape->shape;
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_Sphere;
            PopulateCommonFields(us, debugShape);
            us->u.sphere.center = sphere->center;
            us->u.sphere.radius = sphere->radius;
            return us;
        }

        if (debugShape->type == b3ShapeType.b3_capsuleShape)
        {
            int index = AllocDebugShape();
            if (index < 0)
            {
                return null;
            }
            b3Capsule* cap = (b3Capsule*)debugShape->shape;
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_Capsule;
            PopulateCommonFields(us, debugShape);
            us->u.capsule.localFrame = GetCapsuleLocalFrame(cap->center1, cap->center2, out us->u.capsule.halfLength);
            us->u.capsule.radius = cap->radius;
            return us;
        }

        if (debugShape->type == b3ShapeType.b3_hullShape)
        {
            b3HullData* hull = (b3HullData*)debugShape->shape;
            MeshHandle handle = FindOrAddHull(in *hull);
            if (!IsMeshHandleValid(handle))
            {
                return null;
            }
            int index = AllocDebugShape();
            if (index < 0)
            {
                ReleaseMeshReference(handle);
                return null;
            }
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_Hull;
            PopulateCommonFields(us, debugShape);
            us->u.geom = default;
            us->u.geom.handle = handle;
            us->u.geom.scale = b3Vec3_one;
            return us;
        }

        if (debugShape->type == b3ShapeType.b3_meshShape)
        {
            b3Mesh* mesh = (b3Mesh*)debugShape->shape;
            MeshHandle handle = FindOrAddMesh(in *mesh->data);
            if (!IsMeshHandleValid(handle))
            {
                return null;
            }
            int index = AllocDebugShape();
            if (index < 0)
            {
                ReleaseMeshReference(handle);
                return null;
            }
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_Mesh;
            PopulateCommonFields(us, debugShape);
            us->u.geom = default;
            us->u.geom.handle = handle;
            us->u.geom.scale = V3(mesh->scale.x, mesh->scale.y, mesh->scale.z);
            us->u.geom.data = mesh->data;
            BuildMeshParts(us);
            return us;
        }

        if (debugShape->type == b3ShapeType.b3_heightShape)
        {
            b3HeightFieldData* hf = (b3HeightFieldData*)debugShape->shape;
            MeshHandle handle = FindOrAddHeightField(in *hf);
            if (!IsMeshHandleValid(handle))
            {
                return null;
            }
            int index = AllocDebugShape();
            if (index < 0)
            {
                ReleaseMeshReference(handle);
                return null;
            }
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_HeightField;
            PopulateCommonFields(us, debugShape);
            us->u.geom = default;
            us->u.geom.handle = handle;
            us->u.geom.scale = b3Vec3_one;
            return us;
        }

        if (debugShape->type == b3ShapeType.b3_compoundShape)
        {
            int index = AllocDebugShape();
            if (index < 0)
            {
                return null;
            }
            DebugShape* us = &s_pool[index];
            us->kind = DebugShapeKind.Box3DUS_Compound;
            PopulateCommonFields(us, debugShape);

            // Flatten the children once. The fixed pool never relocates, so the
            // parent pointer stays valid while children are allocated.
            b3CompoundData* compound = (b3CompoundData*)debugShape->shape;
            int total = compound->capsuleCount + compound->hullCount + compound->meshCount + compound->sphereCount;

            // Keep the source data for the cull query and map each tree child index to
            // its pool slot. A null map falls back to walking every child.
            us->u.compound.firstChild = -1;
            us->u.compound.data = compound;
            us->u.compound.childMapCount = total;
            us->u.compound.childMap = (total > 0) ? (int*)NativeMemory.Alloc((nuint)total * sizeof(int)) : null;
            if (us->u.compound.childMap != null)
            {
                for (int i = 0; i < total; ++i)
                {
                    us->u.compound.childMap[i] = -1;
                }
            }

            int prev = -1;
            for (int i = 0; i < total; ++i)
            {
                b3ChildShape child = b3GetCompoundChild(in *compound, i);
                int childIndex = CreateCompoundChild(&child, us);
                if (childIndex < 0)
                {
                    continue; // skip a child we couldn't register, keep the rest
                }
                if (us->u.compound.childMap != null)
                {
                    us->u.compound.childMap[i] = childIndex;
                }
                if (prev < 0)
                {
                    us->u.compound.firstChild = childIndex;
                }
                else
                {
                    s_pool[prev].nextChild = childIndex;
                }
                prev = childIndex;
            }
            return us;
        }

        // Unknown shape type. Return null so Box3D skips drawing it.
        return null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void DestroyDebugShape(void* userShape, void* context)
    {
        try
        {
            DestroyDebugShapeImpl(userShape);
        }
        catch (Exception e)
        {
            SLog.Error($"destroyDebugShape: {e.Message}", "box3d");
        }
    }

    private static void DestroyDebugShapeImpl(void* userShape)
    {
        if (userShape == null)
        {
            return;
        }
        DebugShape* us = (DebugShape*)userShape;

        if (us->kind == DebugShapeKind.Box3DUS_Compound)
        {
            int ci = us->u.compound.firstChild;
            while (ci != -1)
            {
                DebugShape* child = &s_pool[ci];
                int next = child->nextChild;
                if (child->kind == DebugShapeKind.Box3DUS_Hull || child->kind == DebugShapeKind.Box3DUS_Mesh ||
                    child->kind == DebugShapeKind.Box3DUS_HeightField)
                {
                    ReleaseMeshReference(child->u.geom.handle);
                }
                FreeDebugShape(ci);
                ci = next;
            }
            NativeMemory.Free(us->u.compound.childMap);
            us->u.compound.childMap = null;
        }
        else if (us->kind == DebugShapeKind.Box3DUS_Hull || us->kind == DebugShapeKind.Box3DUS_Mesh ||
                 us->kind == DebugShapeKind.Box3DUS_HeightField)
        {
            ReleaseMeshParts(&us->u.geom);
            ReleaseMeshReference(us->u.geom.handle);
        }

        int index = (int)(us - s_pool);
        FreeDebugShape(index);
    }

    // BOX3D_GROUND_GRID_CELL_SIZE lives at the top so the host can wrap the draw
    // origin to the same grid period.

    // Alpha applied to non-static shapes when SetTransparentDynamic is on.
    private const float BOX3D_TRANSPARENT_ALPHA = 0.5f;

    // Emit one resolved primitive at baseTransform. The per-kind offset (sphere
    // center, capsule frame) layers on top of baseTransform, so the same path
    // serves a top-level shape (base = body transform) and a compound child
    // (base = body transform composed with the child transform).
    private static void AppendResolvedShape(DebugShape* us, b3Transform baseTransform, Vec4 c, float metallic,
        float roughness, TransparentShadowCast shadowCast, HighlightKind hk)
    {
        if (us->kind == DebugShapeKind.Box3DUS_Sphere)
        {
            b3Transform transform = T(b3TransformPoint(baseTransform, us->u.sphere.center), baseTransform.q);
            AppendSphere(transform, us->u.sphere.radius, c, metallic, roughness, shadowCast);
            if (hk != HIGHLIGHT_KIND_NONE)
            {
                AppendHighlightSphere(transform, us->u.sphere.radius, hk);
            }
        }
        else if (us->kind == DebugShapeKind.Box3DUS_Capsule)
        {
            b3Transform transform = b3MulTransforms(baseTransform, us->u.capsule.localFrame);
            AppendCapsule(transform, us->u.capsule.halfLength, us->u.capsule.radius, c, metallic, roughness, shadowCast);
            if (hk != HIGHLIGHT_KIND_NONE)
            {
                AppendHighlightCapsule(transform, us->u.capsule.halfLength, us->u.capsule.radius, hk);
            }
        }
        else if (us->kind == DebugShapeKind.Box3DUS_Hull || us->kind == DebugShapeKind.Box3DUS_Mesh ||
                 us->kind == DebugShapeKind.Box3DUS_HeightField)
        {
            MeshMaterialMode mode = us->isGround ? MESH_MATERIAL_MODE_GROUND_GRID : MESH_MATERIAL_MODE_SOLID;
            float cell = us->isGround ? BOX3D_GROUND_GRID_CELL_SIZE : 0.0f;
            if (us->u.geom.partCount > 0 && us->hasMaterial == false)
            {
                for (int i = 0; i < us->u.geom.partCount; ++i)
                {
                    DebugMeshPart* part = &us->u.geom.parts[i];
                    Vec4 pc = c;
                    if (part->color != 0)
                    {
                        pc = HexColorToLinear((b3HexColor)part->color);
                        pc.w = c.w;
                    }
                    AppendMesh(part->handle, baseTransform, us->u.geom.scale, pc, metallic, roughness, mode, cell, shadowCast);
                }
            }
            else
            {
                AppendMesh(us->u.geom.handle, baseTransform, us->u.geom.scale, c, metallic, roughness, mode, cell, shadowCast);
            }
            if (hk != HIGHLIGHT_KIND_NONE)
            {
                AppendHighlightGeometry(us->u.geom.handle, baseTransform, us->u.geom.scale, hk);
            }
        }
    }

    // Context for the compound cull query. Carries the resolved material and the body relative transform so each visited
    // child appends exactly as the full walk would.
    private struct CompoundCullContext
    {
        public DebugShape* parent;
        public b3Transform shapeRelative;
        public Vec4 color;
        public float metallic;
        public float roughness;
        public TransparentShadowCast shadowCast;
        public HighlightKind hk;
        public int appended;
    }

    // The compound tree stores child indices. Remap to the pool slot the flatten
    // pass assigned, then append the child under the body transform.
    // C returns bool; a blittable byte (1 = keep going) carries it across the native boundary.
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static byte CompoundCullCallback(b3CompoundData* compound, int childIndex, void* context)
    {
        try
        {
            CompoundCullContext* ctx = (CompoundCullContext*)context;
            if (childIndex < 0 || childIndex >= ctx->parent->u.compound.childMapCount)
            {
                return 1;
            }
            int slot = ctx->parent->u.compound.childMap[childIndex];
            if (slot < 0)
            {
                return 1; // child could not be registered at create
            }
            DebugShape* child = &s_pool[slot];
            b3Transform @base = b3MulTransforms(ctx->shapeRelative, child->childTransform);
            AppendResolvedShape(child, @base, ctx->color, ctx->metallic, ctx->roughness, ctx->shadowCast, ctx->hk);
            ctx->appended += 1;
            return 1;
        }
        catch (Exception e)
        {
            SLog.Error($"compound cull: {e.Message}", "box3d");
            return 1;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawShape(void* userShape, b3WorldTransform* shapeTransformPtr, b3HexColor color, void* context)
    {
        b3WorldTransform shapeTransform = *shapeTransformPtr;
#else
    private static void DrawShape(void* userShape, b3WorldTransform shapeTransform, b3HexColor color, void* context)
    {
#endif
        try
        {
            DrawShapeImpl(userShape, shapeTransform, color);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawShape: {e.Message}", "box3d");
        }
    }

    private static void DrawShapeImpl(void* userShape, b3WorldTransform shapeTransform, b3HexColor color)
    {
        if (userShape == null)
        {
            return;
        }

        // Shift the world transform into the camera relative frame the primitives render in
        b3Transform shapeRelative = b3ToRelativeTransform(shapeTransform, GetDrawOrigin());

        DebugShape* us = (DebugShape*)userShape;

        RefreshMaterialFromOverride(us);

        if (us->kind == DebugShapeKind.Box3DUS_Mesh)
        {
            RefreshMeshParts(us);
        }

        Vec4 c;
        float metallic;
        float roughness;
        if (us->hasMaterial)
        {
            c = us->color;
            metallic = us->metallic;
            roughness = us->roughness;
        }
        else
        {
            c = HexColorToLinear(color);

            // State-driven preset rides in the color high byte. Default falls back to
            // the per-bodyType material.
            b3DebugMaterial preset = (b3DebugMaterial)(((uint)color >> 24) & 0xFFu);
            if (preset > b3DebugMaterial.b3_debugMaterialDefault && preset <= b3DebugMaterial.b3_debugMaterialMetallic)
            {
                metallic = kDebugMaterialMetallic[(int)preset];
                roughness = kDebugMaterialRoughness[(int)preset];
            }
            else
            {
                int type = (int)us->bodyType;
                metallic = (type >= 0 && type < 3) ? kBodyTypeMetallic[type] : 0.0f;
                roughness = (type >= 0 && type < 3) ? kBodyTypeRoughness[type] : 0.5f;
            }
        }

        if (s_adapter.transparentDynamic && us->bodyType == b3BodyType.b3_dynamicBody)
        {
            c.w = BOX3D_TRANSPARENT_ALPHA;
        }

        if (s_adapter.bodyAlpha < 1.0f && B3_ID_EQUALS(us->bodyId, s_adapter.alphaBodyId))
        {
            c.w = b3MinFloat(c.w, s_adapter.bodyAlpha);
        }

        if (s_adapter.transparentKinematic && us->bodyType == b3BodyType.b3_kinematicBody)
        {
            c.w = BOX3D_TRANSPARENT_ALPHA;
        }

        TransparentShadowCast shadowCast = TRANSPARENT_SHADOW_NONE;

        // Resolve selection state once. A selected shape outlines alone, a selected
        // body outlines all its shapes, compound children included.
        HighlightKind hk = ResolveHighlightKind(us->bodyId, us->shapeId);

        if (us->kind == DebugShapeKind.Box3DUS_Compound)
        {
            bool cull = s_adapter.hasViewBounds && us->u.compound.data != null && us->u.compound.childMap != null;

            b3AABB viewRel = s_adapter.viewBounds;
            if (cull)
            {
                // Shift the view box into the draw origin frame the primitives render in.
                b3Pos origin = GetDrawOrigin();
                viewRel.lowerBound = b3SubPos(b3ToPos(s_adapter.viewBounds.lowerBound), origin);
                viewRel.upperBound = b3SubPos(b3ToPos(s_adapter.viewBounds.upperBound), origin);

                // If the whole compound sits inside the view the query returns every child,
                // so walking the list is cheaper. Both boxes are in the draw origin frame.
                b3AABB rootRel = b3AABB_Transform(shapeRelative, us->u.compound.data->bounds);
                if (b3AABB_Contains(viewRel, rootRel))
                {
                    cull = false;
                }
            }

            if (cull)
            {
                // Rotate the view box into compound local space to query the child tree.
                b3AABB localCull = b3AABB_Transform(b3InvertTransform(shapeRelative), viewRel);

                CompoundCullContext ctx;
                ctx.parent = us;
                ctx.shapeRelative = shapeRelative;
                ctx.color = c;
                ctx.metallic = metallic;
                ctx.roughness = roughness;
                ctx.shadowCast = shadowCast;
                ctx.hk = hk;
                ctx.appended = 0;
                b3QueryCompound(in *us->u.compound.data, localCull,
                    (IntPtr)(delegate* unmanaged[Cdecl]<b3CompoundData*, int, void*, byte>)&CompoundCullCallback, &ctx);

                s_adapter.lastCompoundAppended += ctx.appended;
                s_adapter.lastCompoundTotal += us->u.compound.childMapCount;
            }
            else
            {
                for (int ci = us->u.compound.firstChild; ci != -1; ci = s_pool[ci].nextChild)
                {
                    b3Transform @base = b3MulTransforms(shapeRelative, s_pool[ci].childTransform);
                    AppendResolvedShape(&s_pool[ci], @base, c, metallic, roughness, shadowCast, hk);
                }
                s_adapter.lastCompoundAppended += us->u.compound.childMapCount;
                s_adapter.lastCompoundTotal += us->u.compound.childMapCount;
            }
        }
        else
        {
            AppendResolvedShape(us, shapeRelative, c, metallic, roughness, shadowCast, hk);
        }
    }

    private const float BOX3D_LINE_THICKNESS_PX = 2.5f;
    private static float BOX3D_TRANSFORM_LENGTH => 0.25f * b3GetLengthUnitsPerMeter();

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawSegmentFcn(b3Pos* p1Ptr, b3Pos* p2Ptr, b3HexColor color, void* context)
    {
        b3Pos p1 = *p1Ptr;
        b3Pos p2 = *p2Ptr;
#else
    private static void DrawSegmentFcn(b3Pos p1, b3Pos p2, b3HexColor color, void* context)
    {
#endif
        try
        {
            b3Pos o = GetDrawOrigin();
            OverlayAppendLine(b3SubPos(p1, o), b3SubPos(p2, o), HexColorToVec4(color), BOX3D_LINE_THICKNESS_PX,
                OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_HIDE);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawSegment: {e.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawTransformFcn(b3WorldTransform* transformPtr, void* context)
    {
        b3WorldTransform transform = *transformPtr;
#else
    private static void DrawTransformFcn(b3WorldTransform transform, void* context)
    {
#endif
        try
        {
            b3Transform local = b3ToRelativeTransform(transform, GetDrawOrigin());
            b3Vec3 origin = local.p;
            b3Matrix3 basis = b3MakeMatrixFromQuat(local.q);
            float L = BOX3D_TRANSFORM_LENGTH;
            Vec4 red = MakeVec4(1.0f, 0.0f, 0.0f, 1.0f);
            Vec4 green = MakeVec4(0.0f, 1.0f, 0.0f, 1.0f);
            Vec4 blue = MakeVec4(0.0f, 0.0f, 1.0f, 1.0f);
            OverlayAppendLine(origin, b3MulAdd(origin, L, basis.cx), red, BOX3D_LINE_THICKNESS_PX, OVERLAY_THICKNESS_PIXELS,
                OVERLAY_OCCLUSION_HIDE);
            OverlayAppendLine(origin, b3MulAdd(origin, L, basis.cy), green, BOX3D_LINE_THICKNESS_PX,
                OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_HIDE);
            OverlayAppendLine(origin, b3MulAdd(origin, L, basis.cz), blue, BOX3D_LINE_THICKNESS_PX, OVERLAY_THICKNESS_PIXELS,
                OVERLAY_OCCLUSION_HIDE);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawTransform: {e.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawPointFcn(b3Pos* pPtr, float size, b3HexColor color, void* context)
    {
        b3Pos p = *pPtr;
#else
    private static void DrawPointFcn(b3Pos p, float size, b3HexColor color, void* context)
    {
#endif
        try
        {
            OverlayAppendPoint(b3SubPos(p, GetDrawOrigin()), HexColorToVec4(color), size, OVERLAY_THICKNESS_PIXELS,
                OVERLAY_OCCLUSION_HIDE);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawPoint: {e.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawSphereFcn(b3Pos* pPtr, float radius, b3HexColor color, float alpha, void* context)
    {
        b3Pos p = *pPtr;
#else
    private static void DrawSphereFcn(b3Pos p, float radius, b3HexColor color, float alpha, void* context)
    {
#endif
        try
        {
            DrawSphereEx(T(p, b3Quat_identity), radius, HexColorAToVec4(color, alpha), DEFAULT_METALLIC,
                DEFAULT_ROUGHNESS, TRANSPARENT_SHADOW_NONE);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawSphere: {e.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawCapsuleFcn(b3Pos* p1Ptr, b3Pos* p2Ptr, float radius, b3HexColor color, float alpha, void* context)
    {
        b3Pos p1 = *p1Ptr;
        b3Pos p2 = *p2Ptr;
#else
    private static void DrawCapsuleFcn(b3Pos p1, b3Pos p2, float radius, b3HexColor color, float alpha, void* context)
    {
#endif
        try
        {
            b3Vec3 e = b3SubPos(p2, p1);
            float length = b3Length(e);
            if (length < FLT_EPSILON)
            {
                DrawSphereEx(T(p1, b3Quat_identity), radius, HexColorAToVec4(color, alpha),
                    DEFAULT_METALLIC, DEFAULT_ROUGHNESS, TRANSPARENT_SHADOW_NONE);
                return;
            }

            b3Vec3 en = b3MulSV(1.0f / length, e);
            b3WorldTransform transform;
            transform.p = b3OffsetPos(p1, b3MulSV(0.5f, e));
            transform.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisX, en);

            DrawCapsuleEx(transform, 0.5f * length, radius, HexColorAToVec4(color, alpha), DEFAULT_METALLIC,
                DEFAULT_ROUGHNESS, TRANSPARENT_SHADOW_NONE);
        }
        catch (Exception ex)
        {
            SLog.Error($"DrawCapsule: {ex.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawBoundsFcn(b3AABB* aabbPtr, b3HexColor color, void* context)
    {
        b3AABB aabb = *aabbPtr;
#else
    private static void DrawBoundsFcn(b3AABB aabb, b3HexColor color, void* context)
    {
#endif
        try
        {
            // The fat AABB is float world space, difference against the origin in double before the corners demote
            b3Pos origin = GetDrawOrigin();
            b3Vec3 lower = b3SubPos(b3ToPos(aabb.lowerBound), origin);
            b3Vec3 upper = b3SubPos(b3ToPos(aabb.upperBound), origin);
            Vec4 c = HexColorToVec4(color);

            b3Vec3 c000 = V3(lower.x, lower.y, lower.z);
            b3Vec3 c100 = V3(upper.x, lower.y, lower.z);
            b3Vec3 c010 = V3(lower.x, upper.y, lower.z);
            b3Vec3 c110 = V3(upper.x, upper.y, lower.z);
            b3Vec3 c001 = V3(lower.x, lower.y, upper.z);
            b3Vec3 c101 = V3(upper.x, lower.y, upper.z);
            b3Vec3 c011 = V3(lower.x, upper.y, upper.z);
            b3Vec3 c111 = V3(upper.x, upper.y, upper.z);

            float th = BOX3D_LINE_THICKNESS_PX;
            OverlayThicknessUnit u = OVERLAY_THICKNESS_PIXELS;
            OverlayOcclusionMode o = OVERLAY_OCCLUSION_HIDE;

            // Bottom face
            OverlayAppendLine(c000, c100, c, th, u, o);
            OverlayAppendLine(c100, c101, c, th, u, o);
            OverlayAppendLine(c101, c001, c, th, u, o);
            OverlayAppendLine(c001, c000, c, th, u, o);

            // Top face
            OverlayAppendLine(c010, c110, c, th, u, o);
            OverlayAppendLine(c110, c111, c, th, u, o);
            OverlayAppendLine(c111, c011, c, th, u, o);
            OverlayAppendLine(c011, c010, c, th, u, o);

            // Vertical edges
            OverlayAppendLine(c000, c010, c, th, u, o);
            OverlayAppendLine(c100, c110, c, th, u, o);
            OverlayAppendLine(c101, c111, c, th, u, o);
            OverlayAppendLine(c001, c011, c, th, u, o);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawBounds: {e.Message}", "box3d");
        }
    }

    // Edges: bit-pattern walk where each edge connects two corner indices
    // that differ in exactly one axis bit. Pairs flattened: edge i = (k[2i], k[2i+1]).
    private static ReadOnlySpan<byte> kBoxEdges =>
    [
        0, 4, 4, 5, 5, 1, 1, 0, // bottom face (yi = 0)
        2, 6, 6, 7, 7, 3, 3, 2, // top face (yi = 1)
        0, 2, 4, 6, 5, 7, 1, 3, // verticals (yi differs)
    ];

    // Oriented box: 8 corners are transform * (+/-ex, +/-ey, +/-ez). 12 edges
    // connect adjacent corners along each axis.
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawBoxFcn(b3Vec3* extentsPtr, b3WorldTransform* transformPtr, b3HexColor color, void* context)
    {
        b3Vec3 extents = *extentsPtr;
        b3WorldTransform transform = *transformPtr;
#else
    private static void DrawBoxFcn(b3Vec3 extents, b3WorldTransform transform, b3HexColor color, void* context)
    {
#endif
        try
        {
            Vec4 c = HexColorToVec4(color);

            // Shift into the camera relative frame, then transform the local corners
            b3Transform local = b3ToRelativeTransform(transform, GetDrawOrigin());

            // Local-space corners (8 = 2^3 sign combinations along each axis).
            float* signs = stackalloc float[2] { -1.0f, 1.0f };
            b3Vec3* corners = stackalloc b3Vec3[8];
            for (int xi = 0; xi < 2; ++xi)
            {
                for (int yi = 0; yi < 2; ++yi)
                {
                    for (int zi = 0; zi < 2; ++zi)
                    {
                        float lx = signs[xi] * extents.x;
                        float ly = signs[yi] * extents.y;
                        float lz = signs[zi] * extents.z;
                        corners[(xi << 2) | (yi << 1) | zi] = b3TransformPoint(local, V3(lx, ly, lz));
                    }
                }
            }

            float th = BOX3D_LINE_THICKNESS_PX;
            OverlayThicknessUnit u = OVERLAY_THICKNESS_PIXELS;
            OverlayOcclusionMode o = OVERLAY_OCCLUSION_HIDE;

            ReadOnlySpan<byte> edges = kBoxEdges;
            for (int i = 0; i < 12; ++i)
            {
                OverlayAppendLine(corners[edges[2 * i]], corners[edges[2 * i + 1]], c, th, u, o);
            }
        }
        catch (Exception e)
        {
            SLog.Error($"DrawBox: {e.Message}", "box3d");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
#if WEB
    private static void DrawStringFcn(b3Pos* pPtr, byte* s, b3HexColor color, void* context)
    {
        b3Pos p = *pPtr;
#else
    private static void DrawStringFcn(b3Pos p, byte* s, b3HexColor color, void* context)
    {
#endif
        try
        {
            if (s == null)
            {
                return;
            }
            // Text.DrawString takes a managed string, so the C string is marshalled here.
            string text = Marshal.PtrToStringUTF8((IntPtr)s) ?? string.Empty;
            DrawString(b3SubPos(p, GetDrawOrigin()), HexColorToVec4(color), text);
        }
        catch (Exception e)
        {
            SLog.Error($"DrawString: {e.Message}", "box3d");
        }
    }

    public static void AttachToWorldDef(ref b3WorldDef def)
    {
        def.createDebugShape = (IntPtr)(delegate* unmanaged[Cdecl]<b3DebugShape*, void*, void*>)&AdapterCreateDebugShape;
        def.destroyDebugShape = (IntPtr)(delegate* unmanaged[Cdecl]<void*, void*, void>)&DestroyDebugShape;
        def.userDebugShapeContext = null;
    }

    public static void MakeDebugDraw(out b3DebugDraw outDraw)
    {
        outDraw = b3DefaultDebugDraw();

        // The binding fields are `delegate* unmanaged<...>` (platform default convention); the
        // callbacks are declared Cdecl, which is the platform default on every target, so the
        // pointers are converted explicitly.
#if WEB
        // wasm C ABI: a struct argument (b3Vec3, b3Transform, b3AABB) is passed as a pointer to a copy, and the
        // .NET wasm runtime hands it to an [UnmanagedCallersOnly] method as the raw pointer, so on the web the
        // callbacks take pointers (signature swap above) and the binding's typed slots get them through void*.
        outDraw.DrawShapeFcn = (delegate* unmanaged<void*, b3Transform, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<void*, b3Transform*, b3HexColor, void*, void>)&DrawShape;
        outDraw.DrawSegmentFcn = (delegate* unmanaged<b3Vec3, b3Vec3, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, b3Vec3*, b3HexColor, void*, void>)&DrawSegmentFcn;
        outDraw.DrawTransformFcn = (delegate* unmanaged<b3Transform, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Transform*, void*, void>)&DrawTransformFcn;
        outDraw.DrawPointFcn = (delegate* unmanaged<b3Vec3, float, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, float, b3HexColor, void*, void>)&DrawPointFcn;
        outDraw.DrawSphereFcn = (delegate* unmanaged<b3Vec3, float, b3HexColor, float, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, float, b3HexColor, float, void*, void>)&DrawSphereFcn;
        outDraw.DrawCapsuleFcn = (delegate* unmanaged<b3Vec3, b3Vec3, float, b3HexColor, float, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, b3Vec3*, float, b3HexColor, float, void*, void>)&DrawCapsuleFcn;
        outDraw.DrawBoundsFcn = (delegate* unmanaged<b3AABB, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3AABB*, b3HexColor, void*, void>)&DrawBoundsFcn;
        outDraw.DrawBoxFcn = (delegate* unmanaged<b3Vec3, b3Transform, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, b3Transform*, b3HexColor, void*, void>)&DrawBoxFcn;
        outDraw.DrawStringFcn = (delegate* unmanaged<b3Vec3, byte*, b3HexColor, void*, void>)
            (void*)(delegate* unmanaged[Cdecl]<b3Vec3*, byte*, b3HexColor, void*, void>)&DrawStringFcn;
#else
        outDraw.DrawShapeFcn = (delegate* unmanaged<void*, b3Transform, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<void*, b3Transform, b3HexColor, void*, void>)&DrawShape;
        outDraw.DrawSegmentFcn = (delegate* unmanaged<b3Vec3, b3Vec3, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, b3Vec3, b3HexColor, void*, void>)&DrawSegmentFcn;
        outDraw.DrawTransformFcn = (delegate* unmanaged<b3Transform, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Transform, void*, void>)&DrawTransformFcn;
        outDraw.DrawPointFcn = (delegate* unmanaged<b3Vec3, float, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, float, b3HexColor, void*, void>)&DrawPointFcn;
        outDraw.DrawSphereFcn = (delegate* unmanaged<b3Vec3, float, b3HexColor, float, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, float, b3HexColor, float, void*, void>)&DrawSphereFcn;
        outDraw.DrawCapsuleFcn = (delegate* unmanaged<b3Vec3, b3Vec3, float, b3HexColor, float, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, b3Vec3, float, b3HexColor, float, void*, void>)&DrawCapsuleFcn;
        outDraw.DrawBoundsFcn = (delegate* unmanaged<b3AABB, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<b3AABB, b3HexColor, void*, void>)&DrawBoundsFcn;
        outDraw.DrawBoxFcn = (delegate* unmanaged<b3Vec3, b3Transform, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, b3Transform, b3HexColor, void*, void>)&DrawBoxFcn;
        outDraw.DrawStringFcn = (delegate* unmanaged<b3Vec3, byte*, b3HexColor, void*, void>)
            (delegate* unmanaged[Cdecl]<b3Vec3, byte*, b3HexColor, void*, void>)&DrawStringFcn;
#endif

        // No context needed because globals are used
        outDraw.context = null;
    }
}
