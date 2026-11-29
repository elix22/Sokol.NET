// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_compound.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Compound;

public unsafe class SimpleCompound : Sample
{
    public SimpleCompound(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 45.0f, b3Pos_zero);
        }

        {
            float a = 4.0f;
            b3Vec3 extents = V3(a, 0.125f * a, a);
            b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
            b3BoxHull box = b3MakeBoxHull(extents.x, extents.y, extents.z);

            b3Transform hullTransform;
            hullTransform.p = V3(1.0f, -0.125f * a, 0.0f);
            hullTransform.q = b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, 0.0f, 1.0f)), 0.0f * B3_PI);

            b3CompoundHullDef hullDef = new b3CompoundHullDef
            {
                hull = &box._base,
                transform = hullTransform,
                material = material,
            };

            b3CompoundDef def = default;
            def.hulls = &hullDef;
            def.hullCount = 1;

            m_compound = b3CreateCompound(in def);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(2.0f, -1.0f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), 0.25f * B3_PI);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);
        }

        b3World_SetContactRecycleDistance(m_worldId, 0.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 2.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
            b3CreateSphereShape(bodyId, in shapeDef, in sphere);
        }

        //{
        //	b3BodyDef bodyDef = b3DefaultBodyDef();
        //	bodyDef.type = b3_dynamicBody;
        //	bodyDef.position = { 0.0f, 10.0f, 2.0f };
        //	b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

        //	b3ShapeDef shapeDef = b3DefaultShapeDef();
        //	b3BoxHull box = b3MakeBoxHull( 0.2f, 0.3f, 0.4f );
        //	b3CreateHullShape( bodyId, &shapeDef, &box.base );
        //}

        m_launchSpeedScale = 1.0f;
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);

        int height = m_compound->treeHeight;
        DrawTextLine("compound tree height = %d", height);
    }

    b3CompoundData* m_compound;
}

public unsafe class CompoundSpheres : Sample
{
    public CompoundSpheres(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 45.0f, b3Pos_zero);
        }

        float h = 10.0f;
        b3Vec3 lower = V3(-h, -h, -h);
        b3Vec3 upper = V3(h, h, h);
        b3CompoundSphereDef* spheres = stackalloc b3CompoundSphereDef[m_count];
        for (int i = 0; i < m_count; ++i)
        {
            spheres[i].sphere.center = RandomVec3(lower, upper);
            spheres[i].sphere.radius = RandomFloatRange(0.01f * h, 0.05f * h);
            spheres[i].material = b3DefaultSurfaceMaterial();
        }

        b3CompoundDef def = default;
        def.spheres = spheres;
        def.sphereCount = m_count;

        m_compound = b3CreateCompound(in def);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);

        int height = m_compound->treeHeight;
        DrawTextLine("compound tree height = %d", height);
    }

    const int m_count = 20;
    b3CompoundData* m_compound;
}

public unsafe class CompoundHulls : Sample
{
    public CompoundHulls(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 45.0f, b3Pos_zero);
        }

        float h = 10.0f;
        b3Vec3 lower = V3(-h, -h, -h);
        b3Vec3 upper = V3(h, h, h);
        b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
        b3BoxHull* boxHulls = stackalloc b3BoxHull[m_count];
        b3CompoundHullDef* hulls = stackalloc b3CompoundHullDef[m_count];
        for (int i = 0; i < m_count; ++i)
        {
            b3Vec3 extents = V3(
                RandomFloatRange(0.01f * h, 0.05f * h),
                RandomFloatRange(0.01f * h, 0.05f * h),
                RandomFloatRange(0.01f * h, 0.05f * h));

            b3Transform transform;
            transform.p = RandomVec3(lower, upper);
            transform.q = RandomQuat();

            boxHulls[i] = b3MakeBoxHull(extents.x, extents.y, extents.z);
            hulls[i].hull = &boxHulls[i]._base;
            hulls[i].transform = transform;
            hulls[i].material = material;
        }

        b3CompoundDef def = default;
        def.hulls = hulls;
        def.hullCount = m_count;

        m_compound = b3CreateCompound(in def);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);

        int height = m_compound->treeHeight;
        DrawTextLine("compound tree height = %d", height);
    }

    const int m_count = 20;
    b3CompoundData* m_compound;
}

public unsafe class TileFloor : Sample
{
    public TileFloor(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 45.0f, b3Pos_zero);
        }

        {
            const int gridCount = 50;
            const int boxCount = gridCount * gridCount;

            float a = 4.0f;
            b3Vec3 extents = V3(a, 0.5f * a, a);
            b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
            b3BoxHull box = b3MakeBoxHull(extents.x, extents.y, extents.z);

            // Must allocate to avoid stack overflow
            b3CompoundHullDef* hulls = (b3CompoundHullDef*)NativeMemory.AllocZeroed((nuint)boxCount, (nuint)sizeof(b3CompoundHullDef));
            b3Transform transform = b3Transform_identity;

            int index = 0;
            for (int i = 0; i < gridCount; ++i)
            {
                transform.p.x = (2.0f * i - gridCount) * a;

                for (int j = 0; j < gridCount; ++j)
                {
                    transform.p.z = (2.0f * j - gridCount) * a;
                    transform.p.y = RandomFloatRange(-0.5f, 0.25f) * a;

                    B3_ASSERT(index < boxCount);

                    hulls[index].hull = &box._base;
                    hulls[index].transform = transform;
                    hulls[index].material = material;

                    index += 1;
                }
            }

            b3CompoundDef def = default;
            def.hulls = hulls;
            def.hullCount = boxCount;

            m_compound = b3CreateCompound(in def);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-2.0f, 1.0f, -3.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, -1.0f, 0.5f)), 0.0f);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);

            NativeMemory.Free(hulls);
            hulls = null;
        }

        // b3World_SetContactRecycleDistance( m_worldId, 0.0f );

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(3.0f, 12.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
            b3CreateSphereShape(bodyId, in shapeDef, in sphere);
        }

#if false
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = { 0.0f, 10.0f, 2.0f };
            b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeBoxHull( 0.2f, 0.3f, 0.4f );
            b3CreateHullShape( bodyId, &shapeDef, &box.base );
        }
#endif
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);

        DrawTextLine("compound hull count = %d, mesh count = %d", m_compound->hullCount, m_compound->meshCount);
        DrawTextLine("compound byte count = %d", m_compound->byteCount);

        int treeBytes = m_compound->nodeCount * sizeof(b3TreeNode);
        int height = m_compound->treeHeight;
        DrawTextLine("compound tree byte count = %d, height = %d", treeBytes, height);
    }

    b3CompoundData* m_compound;
}

public unsafe class MeshTile : Sample
{
    public MeshTile(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 45.0f, b3Pos_zero);
        }

        {
            const int gridCount = 2;
            const int boxCount = gridCount * gridCount;

            float a = 4.0f;
            b3Vec3 extents = V3(a, 0.5f * a, a);
            b3SurfaceMaterial material = b3DefaultSurfaceMaterial();

            b3MeshData* box = b3CreateBoxMesh(V3(0.0f, 0.0f, 0.0f), extents, true);
            b3CompoundMeshDef* meshes = (b3CompoundMeshDef*)NativeMemory.AllocZeroed((nuint)boxCount, (nuint)sizeof(b3CompoundMeshDef));
            b3Transform transform = b3Transform_identity;
            transform.p.y = -0.5f * a;

            int index = 0;
            for (int i = 0; i < gridCount; ++i)
            {
                transform.p.x = (2.0f * i - gridCount) * a;

                for (int j = 0; j < gridCount; ++j)
                {
                    transform.p.z = (2.0f * j - gridCount) * a;

                    transform.p.y = RandomFloatRange(-0.5f, 0.25f) * a;

                    B3_ASSERT(index < boxCount);

                    meshes[index].meshData = box;
                    meshes[index].transform = transform;
                    meshes[index].scale = V3(1.0f, 1.0f, 1.0f);
                    meshes[index].materials = &material;
                    meshes[index].materialCount = 1;

                    index += 1;
                }
            }

            b3CompoundDef def = default;
            def.meshes = meshes;
            def.meshCount = boxCount;

            m_compound = b3CreateCompound(in def);
            NativeMemory.Free(meshes);
            b3DestroyMesh(box);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);
        }

#if false
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = { 3.0f, 12.0f, 0.0f };
            b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Sphere sphere = { b3Vec3_zero, 0.25f };
            b3CreateSphereShape( bodyId, &shapeDef, &sphere );
        }
#endif
        //{
        //	b3BodyDef bodyDef = b3DefaultBodyDef();
        //	bodyDef.type = b3_dynamicBody;
        //	bodyDef.position = { 0.0f, 10.0f, 2.0f };
        //	b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

        //	b3ShapeDef shapeDef = b3DefaultShapeDef();
        //	b3BoxHull box = b3MakeBoxHull( 0.2f, 0.3f, 0.4f );
        //	b3CreateHullShape( bodyId, &shapeDef, &box.base );
        //}
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);

        DrawTextLine("compound instance count = %d, byte count = %d", m_compound->meshCount, m_compound->byteCount);

        int treeBytes = m_compound->nodeCount * sizeof(b3TreeNode);
        int height = m_compound->treeHeight;
        DrawTextLine("compound tree byte count = %d, height = %d", treeBytes, height);
    }

    b3CompoundData* m_compound;
}

public struct VillageBoxQuery
{
    public b3AABB aabb;
    public int shapeCount;
    public int childCount;
}

// The C file-static query callbacks of sample_compound.cpp
public static unsafe class CompoundCallbacks
{
#if WEB
    public static IntPtr OverlapResultFcnPtr => (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, void*, byte>)&OverlapResultFcn;
#else
    public static IntPtr OverlapResultFcnPtr => (IntPtr)(delegate* unmanaged<b3ShapeId, void*, byte>)&OverlapResultFcn;
#endif
#if WEB
    public static IntPtr VillageBoxQueryFcnPtr => (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, void*, byte>)&VillageBoxQueryFcn;
#else
    public static IntPtr VillageBoxQueryFcnPtr => (IntPtr)(delegate* unmanaged<b3ShapeId, void*, byte>)&VillageBoxQueryFcn;
#endif
    public static IntPtr CastClosestFcnPtr =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&Sample.CastClosestCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&Sample.CastClosestCallback;
#endif

    [UnmanagedCallersOnly]
#if WEB
    public static byte OverlapResultFcn(b3ShapeId* shapeIdWebPtr, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    public static byte OverlapResultFcn(b3ShapeId shapeId, void* context)
    {
#endif
        bool* overlap = (bool*)context;
        *overlap = true;
        return 0;
    }

    [UnmanagedCallersOnly]
    public static byte CountCompoundChildFcn(b3CompoundData* compound, int childIndex, void* context)
    {
        int* count = (int*)context;
        *count += 1;
        return 1;
    }

    // The world query only reaches the compound as a whole, so descend into its children like a game would
    [UnmanagedCallersOnly]
#if WEB
    public static byte VillageBoxQueryFcn(b3ShapeId* shapeIdWebPtr, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    public static byte VillageBoxQueryFcn(b3ShapeId shapeId, void* context)
    {
#endif
        VillageBoxQuery* query = (VillageBoxQuery*)context;
        query->shapeCount += 1;

        if (b3Shape_GetType(shapeId) == b3_compoundShape)
        {
            b3WorldTransform bodyTransform = b3Body_GetTransform(b3Shape_GetBody(shapeId));
            b3Transform worldToLocal = b3InvMulWorldTransforms(bodyTransform, b3WorldTransform_identity);
            b3AABB localBox = b3AABB_Transform(worldToLocal, query->aabb);
            b3QueryCompound(in *b3Shape_GetCompound(shapeId), localBox,
                            (IntPtr)(delegate* unmanaged<b3CompoundData*, int, void*, byte>)&CountCompoundChildFcn,
                            &query->childCount);
        }

        return 1;
    }
}

public unsafe class Village : Sample
{
    public Village(SampleContext context) : base(context)
    {
        const int gridCount = m_isDebug ? 8 : 200;
        const float a = 4.0f;
        m_worldWidth = 2.0f * gridCount * a;

        b3Pos position = V3(0.0f, 10.0f, 0.0f);
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 10.0f, 5.0f, position);
        }

        m_launchSpeedScale = 2.0f;
        GeometricMoverDef moverDef = new GeometricMoverDef();
        moverDef.position = position;
        m_mover.Create(m_worldId, in moverDef);

        {
            const int capsuleCapacity = gridCount * gridCount / 8 + 1;
            const int hullCount = gridCount * gridCount;
            const int sphereCapacity = gridCount * gridCount / 8 + 1;

            b3Vec3 extents = V3(a, 0.5f * a, a);
            b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
            b3BoxHull box = b3MakeBoxHull(extents.x, extents.y, extents.z);

            // Must allocate to avoid stack overflow
            b3CompoundCapsuleDef* capsules = (b3CompoundCapsuleDef*)NativeMemory.AllocZeroed((nuint)capsuleCapacity, (nuint)sizeof(b3CompoundCapsuleDef));
            b3CompoundHullDef* hulls = (b3CompoundHullDef*)NativeMemory.AllocZeroed((nuint)hullCount, (nuint)sizeof(b3CompoundHullDef));
            b3CompoundSphereDef* spheres = (b3CompoundSphereDef*)NativeMemory.AllocZeroed((nuint)sphereCapacity, (nuint)sizeof(b3CompoundSphereDef));

            b3Transform transform = b3Transform_identity;

            int capsuleIndex = 0;
            int hullIndex = 0;
            int sphereIndex = 0;

            for (int i = 0; i < gridCount; ++i)
            {
                transform.p.x = (2.0f * i - gridCount) * a;

                for (int j = 0; j < gridCount; ++j)
                {
                    transform.p.z = (2.0f * j - gridCount) * a;
                    transform.p.y = RandomFloatRange(-0.25f, 0.125f) * a;

                    B3_ASSERT(hullIndex < hullCount);

                    if ((i & 1) != 0 && (j & 1) != 0)
                    {
                        b3Vec3 p1 = transform.p + RandomVec3(V3(-a, a, -a), V3(a, 2.0f * a, a));
                        b3Vec3 p2 = transform.p + RandomVec3(V3(-a, a, -a), V3(a, 2.0f * a, a));
                        float radius = RandomFloatRange(0.1f, 0.5f);

                        if (capsuleIndex < sphereIndex)
                        {
                            B3_ASSERT(capsuleIndex < capsuleCapacity);
                            capsules[capsuleIndex].capsule = new b3Capsule { center1 = p1, center2 = p2, radius = radius };
                            capsules[capsuleIndex].material = material;
                            capsules[capsuleIndex].material.userMaterialId = 1;
                            capsuleIndex += 1;
                        }
                        else
                        {
                            B3_ASSERT(sphereIndex < capsuleCapacity);
                            spheres[sphereIndex].sphere = new b3Sphere { center = p1, radius = radius };
                            spheres[sphereIndex].material = material;
                            spheres[sphereIndex].material.userMaterialId = 2;
                            sphereIndex += 1;
                        }
                    }

                    hulls[hullIndex].hull = &box._base;
                    hulls[hullIndex].transform = transform;
                    hulls[hullIndex].material = material;
                    hulls[hullIndex].material.userMaterialId = 3;

                    hullIndex += 1;
                }
            }

            B3_ASSERT(capsuleIndex <= capsuleCapacity);
            B3_ASSERT(hullIndex == hullCount);
            B3_ASSERT(sphereIndex <= sphereCapacity);

            const int meshGridCount = gridCount / 4;
            const int meshCount = meshGridCount * meshGridCount;
            const float b = 4.0f * a;
            const int materialCapacity = 5;

            b3SurfaceMaterial* meshMaterials = stackalloc b3SurfaceMaterial[materialCapacity];

            // Without the building mesh the village still stands, just with no buildings
            b3MeshData* buildingMesh = CreateMeshData("data/meshes/building.obj", 1.0f, false, false, true, true);

            int materialCount = buildingMesh != null ? buildingMesh->materialCount : 0;
            B3_ASSERT(materialCount <= materialCapacity);

            for (int i = 0; i < materialCount; ++i)
            {
                meshMaterials[i] = b3DefaultSurfaceMaterial();
                if (i == 0)
                {
                    meshMaterials[i].friction = 0.0f;
                }
                else if (i == 1)
                {
                    meshMaterials[i].restitution = 0.5f;
                }
                meshMaterials[i].userMaterialId = (ulong)(i + 42);
            }

            b3CompoundMeshDef* meshes = buildingMesh != null
                ? (b3CompoundMeshDef*)NativeMemory.AllocZeroed((nuint)meshCount, (nuint)sizeof(b3CompoundMeshDef))
                : null;
            transform = b3Transform_identity;

            int meshIndex = 0;
            for (int i = 0; meshes != null && i < meshGridCount; ++i)
            {
                transform.p.x = (2.0f * i - meshGridCount) * b + 0.5f * b;

                for (int j = 0; j < meshGridCount; ++j)
                {
                    transform.p.y = 0.5f * a;
                    transform.p.z = (2.0f * j - meshGridCount) * b + 0.5f * b;
                    transform.q = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), RandomFloatRange(-B3_PI, B3_PI));

                    B3_ASSERT(meshIndex < meshCount);

                    meshes[meshIndex].meshData = buildingMesh;
                    meshes[meshIndex].transform = transform;
                    meshes[meshIndex].scale = RandomVec3(V3(0.5f, 0.5f, 0.5f), V3(2.0f, 2.0f, 2.0f));

                    if ((meshIndex & 1) != 0)
                    {
                        meshes[meshIndex].scale.x = -meshes[meshIndex].scale.x;
                    }

                    if ((meshIndex & 3) != 0)
                    {
                        meshes[meshIndex].scale.z = -meshes[meshIndex].scale.z;
                    }

                    meshes[meshIndex].materials = meshMaterials;
                    meshes[meshIndex].materialCount = materialCount;

                    meshIndex += 1;
                }
            }

            B3_ASSERT(meshes == null || meshIndex == meshCount);

            b3CompoundDef def = default;
            def.capsules = capsules;
            def.capsuleCount = capsuleIndex;
            def.hullCount = hullCount;
            def.hulls = hulls;
            def.hullCount = hullCount;
            def.meshes = meshes;
            def.meshCount = meshIndex;
            def.spheres = spheres;
            def.sphereCount = sphereIndex;

            m_compound = b3CreateCompound(in def);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-1.0f, -0.5f, 2.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), -1.15f * B3_PI);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateBakedCompoundShape(groundId, &shapeDef, in *m_compound);

            NativeMemory.Free(capsules);
            capsules = null;

            NativeMemory.Free(hulls);
            hulls = null;

            NativeMemory.Free(meshes);
            meshes = null;

            NativeMemory.Free(spheres);
            spheres = null;

            DestroyMeshData(buildingMesh);
        }

        m_rayOrigin = V3(-0.45f * m_worldWidth, 20.0f, -0.45f * m_worldWidth);
    }

    public override void Dispose()
    {
        if (m_compound != null)
        {
            b3DestroyCompound(m_compound);
            m_compound = null;
        }
        base.Dispose();
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }
    }

    // Fixed seed so timings compare across runs and builds
    void CreateStressQueries()
    {
        uint savedSeed = g_randomSeed;
        g_randomSeed = 271828;

        float h = 0.45f * m_worldWidth;

        m_stressRays = new StressRay[m_stressRayCount];
        for (int i = 0; i < m_stressRays.Length; ++i)
        {
            ref StressRay ray = ref m_stressRays[i];
            ray.origin = V3(RandomFloatRange(-h, h), 20.0f, RandomFloatRange(-h, h));
            ray.translation = V3(RandomFloatRange(-10.0f, 10.0f), -40.0f, RandomFloatRange(-10.0f, 10.0f));
        }

        m_stressBoxes = new b3AABB[m_stressBoxCount];
        for (int i = 0; i < m_stressBoxes.Length; ++i)
        {
            b3Vec3 center = V3(RandomFloatRange(-h, h), RandomFloatRange(0.0f, 8.0f), RandomFloatRange(-h, h));
            b3Vec3 extents = RandomVec3(V3(0.5f, 0.5f, 0.5f), V3(4.0f, 4.0f, 4.0f));
            m_stressBoxes[i] = AABB(center - extents, center + extents);
        }

        g_randomSeed = savedSeed;
    }

    void RunStressQueries()
    {
        b3QueryFilter filter = b3DefaultQueryFilter();

        ulong ticks = b3GetTicks();

        int rayHitCount = 0;
        for (int i = 0; i < m_stressRays.Length; ++i)
        {
            StressRay ray = m_stressRays[i];
            CastClosestContext context = default;
            b3World_CastRay(m_worldId, ray.origin, ray.translation, filter, CompoundCallbacks.CastClosestFcnPtr, &context);
            rayHitCount += context.hit ? 1 : 0;
        }

        float rayTime = b3GetMillisecondsAndReset(ref ticks);

        VillageBoxQuery query = default;
        for (int i = 0; i < m_stressBoxes.Length; ++i)
        {
            b3AABB box = m_stressBoxes[i];
            query.aabb = box;
            b3World_OverlapAABB(m_worldId, box, filter, CompoundCallbacks.VillageBoxQueryFcnPtr, &query);
        }

        float boxTime = b3GetMilliseconds(ticks);

        int rayCount = m_stressRays.Length;
        int boxCount = m_stressBoxes.Length;

        DrawTextLine("rays = %d, hits = %d", rayCount, rayHitCount);
        DrawTextLine("ray time = %.3f ms, ave = %.3f us", rayTime, 1000.0f * rayTime / rayCount);
        DrawTextLine("aabb queries = %d, shapes = %d, children = %d", boxCount, query.shapeCount, query.childCount);
        DrawTextLine("aabb time = %.3f ms, ave = %.3f us", boxTime, 1000.0f * boxTime / boxCount);
    }

    public override bool DrawControls()
    {
        bool changed = UI.Checkbox("Query Stress", ref m_stressQueries);
        changed = UI.SliderInt("Rays", ref m_stressRayCount, 1, 100000) || changed;
        changed = UI.SliderInt("AABB Queries", ref m_stressBoxCount, 1, 100000) || changed;

        if (changed && m_stressQueries)
        {
            CreateStressQueries();
        }

        return true;
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 4.0f);

        DrawTextLine("surface type = %d", (int)m_userMaterialId);
        DrawTextLine("compound capsules/hulls/meshes/sphere = %d / %d / %d / %d", m_compound->capsuleCount,
                     m_compound->hullCount, m_compound->meshCount, m_compound->sphereCount);
        DrawTextLine("compound byte count = %d", m_compound->byteCount);

        int treeBytes = m_compound->nodeCount * sizeof(b3TreeNode);
        int height = m_compound->treeHeight;
        DrawTextLine("compound tree byte count = %d, height = %d", treeBytes, height);

        int total = 0;
        int drawn = GetLastCompoundDrawStats(out total);
        DrawTextLine("compound children drawn = %d / %d", drawn, total);
    }

    public override void Step()
    {
        MoverInput input = GetMoverInput();
        if (input.jump)
        {
            m_mover.Jump();
        }

        float speedScale = 1.0f;
        if (input.walk)
        {
            speedScale = 0.25f;
        }
        else if (m_mover.m_onGround && input.sprint)
        {
            speedScale = 1.5f;
        }
        float moverTimeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        m_mover.Update(moverTimeStep, input.forward, input.right, input.throttle, speedScale);

        if (m_camera.m_thirdPerson)
        {
            m_camera.m_pivot = m_mover.m_position;
            m_camera.UpdateTransform();
        }

        SetDrawOrigin(m_camera.DrawOrigin());
        m_mover.Draw();

        DrawTextLine("third person (T) = %d", m_camera.m_thirdPerson);

        if (m_stressQueries)
        {
            RunStressQueries();
        }

        b3Vec3 translation = V3(10.0f, -40.0f, -5.0f);
        b3QueryFilter filter = b3DefaultQueryFilter();

        {
            CastClosestContext context = default;
            b3World_CastRay(m_worldId, m_rayOrigin, translation, filter, CompoundCallbacks.CastClosestFcnPtr, &context);

            DrawLine(m_rayOrigin, b3OffsetPos(m_rayOrigin, translation), MakeColor(b3_colorAliceBlue));
            if (context.hit)
            {
                b3Pos p1 = context.point;
                b3Pos p2 = p1 + 0.5f * context.normal;
                DrawLine(p1, p2, MakeColor(b3_colorYellow));
                DrawPoint(p1, 8.0f, MakeColor(b3_colorLightCoral));
                DrawTextLine("ray hit triangle/child/material = %d / %d / %d", context.triangleIndex, context.childIndex,
                             (int)context.materialId);
            }
            else
            {
                DrawTextLine("ray miss");
            }
        }

        {
            CastClosestContext context = default;
            b3Pos origin = m_rayOrigin - V3(1.0f, 0.0f, 1.0f);
            b3Vec3 zero = b3Vec3_zero;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &zero, count = 1, radius = 0.25f };
            b3World_CastShape(m_worldId, origin, in proxy, translation, filter, CompoundCallbacks.CastClosestFcnPtr, &context);

            DrawLine(origin, b3OffsetPos(origin, translation), MakeColor(b3_colorAliceBlue));
            if (context.hit)
            {
                b3Pos position = b3OffsetPos(origin, context.fraction * translation);
                b3Pos p1 = context.point;
                b3Pos p2 = p1 + 0.5f * context.normal;
                DrawLine(p1, p2, MakeColor(b3_colorYellow));
                DrawPoint(p1, 8.0f, MakeColor(b3_colorLightCoral));
                b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
                DrawSolidSphere(T(position, b3Quat_identity), sphere, MakeColor(b3_colorOrchid));
                DrawTextLine("shape hit triangle/child/material = %d / %d / %d", context.triangleIndex, context.childIndex,
                             (int)context.materialId);
            }
            else
            {
                DrawTextLine("shape miss");
            }
        }

        {
            bool overlap = false;
            b3Pos origin = V3(m_rayOrigin.x - 1.0f, 2.0f, m_rayOrigin.z - 1.0f);
            b3Vec3 zero = b3Vec3_zero;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &zero, count = 1, radius = 0.3f };
            b3World_OverlapShape(m_worldId, origin, in proxy, filter, CompoundCallbacks.OverlapResultFcnPtr, &overlap);

            b3HexColor color = overlap ? b3_colorDarkMagenta : b3_colorDarkSeaGreen;
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.3f };
            DrawSolidSphere(T(origin, b3Quat_identity), sphere, MakeColor(color));
        }

        if (m_rayOrigin.x > 0.45f * m_worldWidth)
        {
            m_rayOrigin.x = -0.45f * m_worldWidth;
            m_rayOrigin.z += 8.0f;
        }

        if (m_rayOrigin.z > 0.45f * m_worldWidth)
        {
            m_rayOrigin.z = -0.45f * m_worldWidth;
        }

        float timeStep = 0.0f;
        if (m_context.pause == false || m_context.singleStep > 0)
        {
            timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        }

        m_rayOrigin.x += 2.0f * timeStep;

        base.Step();
    }

    struct StressRay
    {
        public b3Pos origin;
        public b3Vec3 translation;
    }

    b3CompoundData* m_compound;
    GeometricMover m_mover = new GeometricMover();
    float m_worldWidth;
    b3Pos m_rayOrigin;

    StressRay[] m_stressRays = Array.Empty<StressRay>();
    b3AABB[] m_stressBoxes = Array.Empty<b3AABB>();
    int m_stressRayCount = 1000;
    int m_stressBoxCount = 1000;
    bool m_stressQueries = false;
}

static class SampleCompoundRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Compound", "Simple", c => new SimpleCompound(c));
        SampleRegistry.RegisterSample("Compound", "Spheres", c => new CompoundSpheres(c));
        SampleRegistry.RegisterSample("Compound", "Hulls", c => new CompoundHulls(c));
        SampleRegistry.RegisterSample("Compound", "Tile Floor", c => new TileFloor(c));
        SampleRegistry.RegisterSample("Compound", "Mesh Tile", c => new MeshTile(c));
        SampleRegistry.RegisterSample("Compound", "Village", c => new Village(c));
    }
#pragma warning restore CA2255
}
