// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_collision.cpp

using System.Runtime.CompilerServices;
using static Box3DSamples.Samples.Collision.CollisionCallbacks;

namespace Box3DSamples.Samples.Collision;

// C fixed arrays (b3Pos points[3] ...) inside an unmanaged context struct
[InlineArray(3)]
public struct Array3<T> where T : unmanaged
{
#pragma warning disable CS0169, IDE0051
    T _e0;
#pragma warning restore CS0169, IDE0051
}

// Context for ray cast callbacks. Do what you want with this.
public struct CastContext
{
    public Array3<b3Vec3> points;
    public Array3<b3Vec3> normals;
    public Array3<float> fractions;
    public Array3<ulong> materialIds;
    public Array3<int> triangleIndices;
    public Array3<int> childIndices;
    public int count;
    public bool initialOverlap;
}

// The C file-static cast callbacks, plus the function pointers handed to b3World_CastRay / b3World_CastShape.
public static unsafe class CollisionCallbacks
{
    public static IntPtr RayCastClosestFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&RayCastClosestCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&RayCastClosestCallback;
#endif

    public static IntPtr RayCastAnyFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&RayCastAnyCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&RayCastAnyCallback;
#endif

    public static IntPtr RayCastMultipleFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&RayCastMultipleCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&RayCastMultipleCallback;
#endif

    public static IntPtr RayCastSortedFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&RayCastSortedCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&RayCastSortedCallback;
#endif

    // This callback finds the closest hit. This is the most common callback used in games.
    [UnmanagedCallersOnly]
#if WEB
    public static float RayCastClosestCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong materialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float RayCastClosestCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong materialId,
                                               int triangleIndex, int childIndex, void* context)
    {
#endif
        CastContext* rayContext = (CastContext*)context;

        // Check for initial overlap
        if (rayContext->initialOverlap == false && fraction == 0.0f)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        // Ignore a specific shape. Also ignore initial overlap.
        nint ignoreFlag = (nint)b3Shape_GetUserData(shapeId);
        if (ignoreFlag == 1)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        rayContext->points[0] = point;
        rayContext->normals[0] = normal;
        rayContext->fractions[0] = fraction;
        rayContext->materialIds[0] = materialId;
        rayContext->triangleIndices[0] = triangleIndex;
        rayContext->childIndices[0] = childIndex;
        rayContext->count = 1;

        // By returning the current fraction, we instruct the calling code to clip the ray and
        // continue the ray-cast to the next shape. WARNING: do not assume that shapes
        // are reported in order. However, by clipping, we can always get the closest shape.
        return fraction;
    }

    // This callback finds any hit. For this type of query we are usually just checking for obstruction,
    // so the hit data is not relevant.
    // NOTE: shape hits are not ordered, so this may not return the closest hit
    [UnmanagedCallersOnly]
#if WEB
    public static float RayCastAnyCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong materialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float RayCastAnyCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong materialId,
                                           int triangleIndex, int childIndex, void* context)
    {
#endif
        CastContext* rayContext = (CastContext*)context;

        // Check for initial overlap
        if (rayContext->initialOverlap == false && fraction == 0.0f)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        nint ignoreFlag = (nint)b3Shape_GetUserData(shapeId);
        if (ignoreFlag == 1)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        rayContext->points[0] = point;
        rayContext->normals[0] = normal;
        rayContext->fractions[0] = fraction;
        rayContext->materialIds[0] = materialId;
        rayContext->triangleIndices[0] = triangleIndex;
        rayContext->childIndices[0] = childIndex;
        rayContext->count = 1;

        // At this point we have a hit, so we know the ray is obstructed.
        // By returning 0, we instruct the calling code to terminate the ray-cast.
        return 0.0f;
    }

    // This ray cast collects multiple hits along the ray.
    // The shapes are not necessary reported in order, so we might not capture
    // the closest shape.
    // NOTE: shape hits are not ordered, so this may return hits in any order. This means that
    // if you limit the number of results, you may discard the closest hit. You can see this
    // behavior in the sample.
    [UnmanagedCallersOnly]
#if WEB
    public static float RayCastMultipleCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong materialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float RayCastMultipleCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong materialId,
                                                int triangleIndex, int childIndex, void* context)
    {
#endif
        CastContext* rayContext = (CastContext*)context;

        // Check for initial overlap
        if (rayContext->initialOverlap == false && fraction == 0.0f)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        nint ignoreFlag = (nint)b3Shape_GetUserData(shapeId);
        if (ignoreFlag == 1)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        int count = rayContext->count;
        B3_ASSERT(count < 3);
        if (count >= 3)
        {
            // C would write past the buffer here (assert only). No exception may leave an unmanaged callback.
            return 0.0f;
        }

        rayContext->points[count] = point;
        rayContext->normals[count] = normal;
        rayContext->fractions[count] = fraction;
        rayContext->materialIds[count] = materialId;
        rayContext->triangleIndices[count] = triangleIndex;
        rayContext->childIndices[count] = childIndex;
        rayContext->count = count + 1;

        if (rayContext->count == 3)
        {
            // At this point the buffer is full.
            // By returning 0, we instruct the calling code to terminate the ray-cast.
            return 0.0f;
        }

        // By returning 1, we instruct the caller to continue without clipping the ray.
        return 1.0f;
    }

    // This ray cast collects multiple hits along the ray and sorts them.
    [UnmanagedCallersOnly]
#if WEB
    public static float RayCastSortedCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong materialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float RayCastSortedCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong materialId,
                                              int triangleIndex, int childIndex, void* context)
    {
#endif
        CastContext* rayContext = (CastContext*)context;

        // Check for initial overlap
        if (rayContext->initialOverlap == false && fraction == 0.0f)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        nint ignoreFlag = (nint)b3Shape_GetUserData(shapeId);
        if (ignoreFlag == 1)
        {
            // By returning -1, we instruct the calling code to ignore this shape and
            // continue the ray-cast to the next shape.
            return -1.0f;
        }

        int count = rayContext->count;
        B3_ASSERT(count <= 3);

        int index = 3;
        while (fraction < rayContext->fractions[index - 1])
        {
            index -= 1;

            if (index == 0)
            {
                break;
            }
        }

        if (index == 3)
        {
            // not closer, continue but tell the caller not to consider fractions further than the largest fraction acquired
            // this only happens once the buffer is full
            B3_ASSERT(rayContext->count == 3);
            B3_ASSERT(rayContext->fractions[2] <= 1.0f);
            return rayContext->fractions[2];
        }

        for (int j = 2; j > index; --j)
        {
            rayContext->points[j] = rayContext->points[j - 1];
            rayContext->normals[j] = rayContext->normals[j - 1];
            rayContext->fractions[j] = rayContext->fractions[j - 1];
            rayContext->materialIds[j] = rayContext->materialIds[j - 1];
            rayContext->triangleIndices[j] = rayContext->triangleIndices[j - 1];
            rayContext->childIndices[j] = rayContext->childIndices[j - 1];
        }

        rayContext->points[index] = point;
        rayContext->normals[index] = normal;
        rayContext->fractions[index] = fraction;
        rayContext->materialIds[index] = materialId;
        rayContext->triangleIndices[index] = triangleIndex;
        rayContext->childIndices[index] = childIndex;
        rayContext->count = count < 3 ? count + 1 : 3;

        if (rayContext->count == 3)
        {
            return rayContext->fractions[2];
        }

        // By returning 1, we instruct the caller to continue without clipping the ray.
        return 1.0f;
    }

    // C brace-initializes floats from double literals (no f suffix): convert like the C compiler does.
    public static b3Vec3 V3d(double x, double y, double z) => V3((float)x, (float)y, (float)z);
}

public unsafe class RayCurtain : Sample
{
    public RayCurtain(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 20.0f, b3Pos_zero);
        }

        b3BoxHull box = b3MakeBoxHull(0.6f, 0.6f, 0.6f);

        m_mesh = b3CreateTorusMesh(10, 12, 0.65f, 0.35f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_kinematicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position = V3(-6.0f, 3.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.8f, 0.4f, 0.8f);
        b3BodyId sphereBody = b3CreateBody(m_worldId, in bodyDef);
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.9f };
        b3CreateSphereShape(sphereBody, in shapeDef, in sphere);

        bodyDef.position = V3(-2.0f, 3.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.8f, 0.4f, 0.8f);
        b3BodyId capsuleBody = b3CreateBody(m_worldId, in bodyDef);
        b3Capsule capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.8f };
        b3CreateCapsuleShape(capsuleBody, in shapeDef, in capsule);

        bodyDef.position = V3(2.0f, 3.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.8f, 0.4f, 0.8f);
        b3BodyId hullBody = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(hullBody, in shapeDef, in box._base);

        bodyDef.position = V3(6.0f, 3.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.8f, 0.4f, 0.8f);
        b3BodyId meshBody = b3CreateBody(m_worldId, in bodyDef);
        b3CreateMeshShape(meshBody, in shapeDef, in *m_mesh, b3Vec3_one);

        m_absSpeed = 0.015f;
        m_offset = 2.0f;
        m_speed = -m_absSpeed;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisX), MakeColor(b3_colorRed));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisY), MakeColor(b3_colorGreen));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisZ), MakeColor(b3_colorBlue));

        for (float x = -8.0f; x <= 8.0f; x += 0.1f)
        {
            b3Pos rayOrigin = V3(x, 8.0f, m_offset);
            b3Pos rayEnd = V3(x, 0.0f, m_offset);
            b3Vec3 rayTranslation = b3SubPos(rayEnd, rayOrigin);

            b3RayResult result = b3World_CastRayClosest(m_worldId, rayOrigin, rayTranslation, b3DefaultQueryFilter());
            if (result.hit)
            {
                DrawLine(result.point, b3OffsetPos(result.point, 0.5f * result.normal), MakeColor(b3_colorGreen));
            }

            DrawPoint(rayOrigin, 4.0f, MakeColor(b3_colorGreen));
            DrawPoint(b3OffsetPos(rayOrigin, rayTranslation), 4.0f, MakeColor(b3_colorRed));
            DrawLine(rayOrigin, b3OffsetPos(rayOrigin, rayTranslation), MakeColor(b3_colorYellow));
        }

        if (m_offset > 2.0f)
        {
            m_speed = -m_absSpeed;
        }
        else if (m_offset < -2.0f)
        {
            m_speed = m_absSpeed;
        }

        if (m_context.pause == false)
        {
            m_offset += m_speed;
        }
    }

    float m_offset;
    float m_absSpeed;
    float m_speed;
    b3MeshData* m_mesh;
}

public unsafe class CastWorld : Sample
{
    const int e_any = 0;
    const int e_closest = 1;
    const int e_multiple = 2;
    const int e_sorted = 3;

    const int e_rayCast = 0;
    const int e_sphereCast = 1;
    const int e_capsuleCast = 2;
    const int e_boxCast = 3;

    const int e_maxCount = 64;

    static readonly string[] s_castTypes = { "Ray", "Sphere", "Capsule", "Box" };
    static readonly string[] s_modes = { "Any", "Closest", "Multiple", "Sorted" };

    public CastWorld(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 20.0f, b3Pos_zero);
        }

        m_sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.9f };
        m_capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.8f };
        m_box = b3MakeBoxHull(0.6f, 0.6f, 0.6f);
        m_mesh = b3CreateTorusMesh(10, 12, 0.65f, 0.35f);

        m_heightField = b3CreateWave(10, 10, 0.5f * b3Vec3_one, 0.03f, 0.09f, false);

        m_bodyIndex = 0;

        for (int i = 0; i < e_maxCount; ++i)
        {
            m_bodies[i] = default;
        }

        m_mode = e_closest;

        m_castType = e_rayCast;
        m_castRadius = 0.5f;

        m_origin = V3(-20.0f, 10.0f, 0.0f);
        m_translation = V3(20.0f, 10.0f, 0.0f);

        m_castContext = default;
        m_initialOverlap = false;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        b3DestroyHeightField(m_heightField);
        base.Dispose();
    }

    void CreateShapes(b3ShapeType shapeType, int count)
    {
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.gravityScale = 0.0f;

        // C: b3SurfaceMaterial materials[3] in the height field case (hoisted: no stackalloc in a loop)
        b3SurfaceMaterial* materials = stackalloc b3SurfaceMaterial[3];

        for (int i = 0; i < count; ++i)
        {
            if (B3_IS_NULL(m_bodies[m_bodyIndex]) == false)
            {
                b3DestroyBody(m_bodies[m_bodyIndex]);
                m_bodies[m_bodyIndex] = b3_nullBodyId;
            }

            if (m_bodyIndex % 3 == 0)
            {
                bodyDef.type = b3_kinematicBody;
            }
            else if (m_bodyIndex % 2 == 0)
            {
                bodyDef.type = b3_dynamicBody;
            }
            else
            {
                bodyDef.type = b3_staticBody;
            }

            // Heightfield must be a static body
            if (shapeType == b3_heightShape)
            {
                bodyDef.type = b3_staticBody;
            }

            bodyDef.position = b3OffsetPos(b3Pos_zero, RandomVec3Uniform(-20.0f, 20.0f));

            b3Vec3 axis = RandomVec3Uniform(-1.0f, 1.0f);
            axis = b3Normalize(axis);
            float angle = RandomFloatRange(-B3_PI, B3_PI);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(axis, angle);

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            int flag = (m_bodyIndex & m_ignoreBase) == m_ignoreBase ? 1 : 0;
            shapeDef.userData = (void*)(nint)flag;

            switch (shapeType)
            {
                case b3_sphereShape:
                    shapeDef.baseMaterial.userMaterialId = 11;
                    b3CreateSphereShape(bodyId, in shapeDef, in m_sphere);
                    break;

                case b3_capsuleShape:
                    shapeDef.baseMaterial.userMaterialId = 22;
                    b3CreateCapsuleShape(bodyId, in shapeDef, in m_capsule);
                    break;

                case b3_hullShape:
                    shapeDef.baseMaterial.userMaterialId = 33;
                    b3CreateHullShape(bodyId, in shapeDef, in m_box._base);
                    break;

                case b3_meshShape:
                    shapeDef.baseMaterial.userMaterialId = 44;
                    b3CreateMeshShape(bodyId, in shapeDef, in *m_mesh, V3(4.0f, 3.0f, -2.0f));
                    break;

                case b3_heightShape:
                {
                    shapeDef.baseMaterial.userMaterialId = 55;
                    materials[0] = new b3SurfaceMaterial { userMaterialId = 111 };
                    materials[1] = new b3SurfaceMaterial { userMaterialId = 222 };
                    materials[2] = new b3SurfaceMaterial { userMaterialId = 333 };
                    shapeDef.materials = materials;
                    shapeDef.materialCount = 3;

                    b3CreateHeightFieldShape(bodyId, in shapeDef, in *m_heightField);
                }
                break;

                default:
                    B3_ASSERT(false);
                    break;
            }

            m_bodies[m_bodyIndex] = bodyId;

            m_bodyIndex = (m_bodyIndex + 1) % e_maxCount;
        }
    }

    void DestroyBody()
    {
        for (int i = 0; i < e_maxCount; ++i)
        {
            if (B3_IS_NULL(m_bodies[i]) == false)
            {
                b3DestroyBody(m_bodies[i]);
                m_bodies[i] = b3_nullBodyId;
                return;
            }
        }
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0 && modifiers == MOD_CTRL)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            m_origin = pickRay.origin;
            m_translation = 100.0f * b3Normalize(pickRay.translation);
        }
    }

    public override bool DrawControls()
    {
        if (UI.Combo("Cast Type", ref m_castType, s_castTypes))
        {
        }

        if (m_castType != e_rayCast && m_castType != e_boxCast)
        {
            UI.SliderFloat("Radius", ref m_castRadius, 0.1f, 2.0f, "%.1f");
        }

        if (UI.Combo("Mode", ref m_mode, s_modes))
        {
        }

        UI.Checkbox("Initial Overlap", ref m_initialOverlap);

        if (UI.Button("Spheres"))
        {
            CreateShapes(b3_sphereShape, 10);
        }

        if (UI.Button("Capsules"))
        {
            CreateShapes(b3_capsuleShape, 10);
        }

        if (UI.Button("Hulls"))
        {
            CreateShapes(b3_hullShape, 10);
        }

        if (UI.Button("Meshes"))
        {
            CreateShapes(b3_meshShape, 1);
        }

        if (UI.Button("Height Field"))
        {
            CreateShapes(b3_heightShape, 1);
        }

        if (UI.Button("Destroy Shape"))
        {
            DestroyBody();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        b3HexColor color1 = b3_colorOrange;
        b3HexColor color2 = b3_colorAqua;
        b3HexColor green = b3_colorGreen;
        b3HexColor gray = b3_colorGray;

        IntPtr* functions = stackalloc IntPtr[] { RayCastAnyFcn, RayCastClosestFcn, RayCastMultipleFcn, RayCastSortedFcn };
        IntPtr modeFcn = functions[m_mode];

        m_castContext = default;
        m_castContext.initialOverlap = m_initialOverlap;

        // Must initialize fractions for sorting
        m_castContext.fractions[0] = FLT_MAX;
        m_castContext.fractions[1] = FLT_MAX;
        m_castContext.fractions[2] = FLT_MAX;

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_castRadius };
        b3Capsule capsule = new b3Capsule { center1 = b3Vec3_zero, center2 = V3(0.0f, 1.0f, 0.0f), radius = m_castRadius };
        b3BoxHull box = default;

        b3Vec3* pointBuffer = stackalloc b3Vec3[2];

        b3ShapeProxy proxy = default;

        switch (m_castType)
        {
            case e_rayCast:
                proxy.count = 0;
                break;

            case e_sphereCast:
                proxy.count = 1;
                proxy.radius = m_castRadius;
                proxy.points = &sphere.center;
                break;

            case e_capsuleCast:
                proxy.count = 2;
                proxy.radius = m_castRadius;
                pointBuffer[0] = capsule.center1;
                pointBuffer[1] = capsule.center2;
                proxy.points = pointBuffer;
                break;

            case e_boxCast:
            {
                b3Vec3 extent = V3(m_castRadius, 0.5f * m_castRadius, 0.25f * m_castRadius);
                b3Transform boxXf = T(b3Vec3_zero, b3Quat_identity);
                box = b3MakeTransformedBoxHull(extent.x, extent.y, extent.z, boxXf);
                proxy.points = (b3Vec3*)&box.boxPoints;
                proxy.count = box._base.vertexCount;
            }
            break;

            default:
                B3_ASSERT(false);
                break;
        }

        b3QueryFilter filter = b3DefaultQueryFilter();
        filter.name = "cast_world";
        fixed (CastContext* castContext = &m_castContext)
        {
            if (m_castType == e_rayCast)
            {
                b3World_CastRay(m_worldId, m_origin, m_translation, filter, modeFcn, castContext);
            }
            else
            {
                b3World_CastShape(m_worldId, m_origin, in proxy, m_translation, filter, modeFcn, castContext);
            }
        }

        if (m_castContext.count > 0)
        {
            B3_ASSERT(m_castContext.count <= 3);
            b3HexColor* colors = stackalloc b3HexColor[] { b3_colorRed, b3_colorGreen, b3_colorBlue };
            DrawLine(m_origin, b3OffsetPos(m_origin, m_translation), MakeColor(color2));

            for (int i = 0; i < m_castContext.count; ++i)
            {
                b3Pos point = m_castContext.points[i];
                b3Vec3 normal = m_castContext.normals[i];
                DrawPoint(point, 10.0f, MakeColor(colors[i]));
                b3Pos head = b3OffsetPos(point, 0.5f * normal);

                b3WorldTransform transform = T(m_origin + m_castContext.fractions[i] * m_translation, b3Quat_identity);

                if (m_castType == e_rayCast)
                {
                    DrawLine(point, head, MakeColor(colors[i]));
                }
                else if (m_castType == e_sphereCast)
                {
                    DrawLine(point, head, MakeColor(color1));
                    // DrawWireSphere( transform, &sphere, 32, MakeColorAlpha( colors[i], 0.5f ) );
                    DrawSolidSphere(transform, sphere, MakeColorAlpha(colors[i], 0.5f));
                }
                else if (m_castType == e_capsuleCast)
                {
                    DrawLine(point, head, MakeColor(color1));
                    DrawSolidCapsule(transform, capsule, MakeColor(colors[i]));
                }
                else if (m_castType == e_boxCast)
                {
                    DrawLine(point, head, MakeColor(color1));
                    DrawHull(transform, in box._base, MakeColor(colors[i]));
                }
            }
        }
        else
        {
            DrawLine(m_origin, b3OffsetPos(m_origin, m_translation), MakeColor(color2));

            b3WorldTransform transform = T(m_origin + m_translation, b3Quat_identity);

            if (m_castType == e_sphereCast)
            {
                DrawSolidSphere(transform, sphere, MakeColor(gray));
            }
            else if (m_castType == e_capsuleCast)
            {
                DrawSolidCapsule(transform, capsule, MakeColor(gray));
            }
            else if (m_castType == e_boxCast)
            {
                DrawHull(transform, in box._base, MakeColor(gray));
            }
        }

        DrawPoint(m_origin, 10.0f, MakeColor(green));

        DrawTextLine("Ctrl + left mouse to cast through cursor");
        DrawTextLine("Shapes drawn in yellow boxes are ignored by the ray");

        // Outline the bodies the cast ignores
        for (int i = 0; i < m_maxCount; ++i)
        {
            if ((i & m_ignoreBase) == m_ignoreBase && B3_IS_NULL(m_bodies[i]) == false)
            {
                b3AABB bounds = b3Body_ComputeAABB(m_bodies[i]);
                DrawBounds(bounds, 0.0f, MakeColor(b3_colorYellow));
            }
        }

        switch (m_mode)
        {
            case e_any:
                DrawTextLine("Cast mode: any - check for obstruction - unsorted");
                break;

            case e_closest:
                DrawTextLine("Cast mode: closest - find closest shape along the cast");
                break;

            case e_multiple:
                DrawTextLine("Cast mode: multiple - gather multiple shapes - unsorted");
                break;

            case e_sorted:
                DrawTextLine("Cast mode: sorted - gather multiple shapes sorted by closeness");
                break;

            default:
                B3_ASSERT(false);
                break;
        }

        for (int i = 0; i < m_castContext.count; ++i)
        {
            DrawTextLine("material = %d, triangle = %d", (int)m_castContext.materialIds[i], m_castContext.triangleIndices[i]);
        }

        DrawGroundGrid(10);
        DrawAxes(b3WorldTransform_identity, 1.0f);
    }

    const int m_maxCount = 64;
    const int m_ignoreBase = 0x7;

    b3Capsule m_capsule;
    b3Sphere m_sphere;
    b3BoxHull m_box;
    b3MeshData* m_mesh;
    b3HeightFieldData* m_heightField;

    b3BodyId[] m_bodies = new b3BodyId[m_maxCount];
    int m_bodyIndex;
    int m_mode;
    int m_castType;
    float m_castRadius;
    bool m_initialOverlap;

    b3Pos m_origin;
    b3Vec3 m_translation;

    CastContext m_castContext;
}

public unsafe class MeshScale : Sample
{
    public MeshScale(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 20.0f, b3Pos_zero);
        }

        m_mesh = b3CreateBoxMesh(V3(0.0f, 0.0f, 0.0f), V3(0.5f, 0.5f, 0.5f), true);
        m_scale = V3(1.0f, 1.0f, 1.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        m_meshBodyId = b3CreateBody(m_worldId, in bodyDef);
        m_meshShapeId = b3CreateMeshShape(m_meshBodyId, in shapeDef, in *m_mesh, m_scale);
        m_start = V3(-2.0f, 0.0f, 0.0f);
        m_sphereCast = true;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        b3Vec3 scale = m_scale;
        bool changed = false;
        // C: changed = changed || ImGui::SliderFloat(...). Non-short-circuit here so every slider is claimed each
        // frame (the retained UI facade would otherwise rebuild the later sliders on the frame one changes).
        changed |= UI.SliderFloat("Scale X", ref scale.x, -2.0f, 2.0f, "%.1f");
        changed |= UI.SliderFloat("Scale Y", ref scale.y, -2.0f, 2.0f, "%.1f");
        changed |= UI.SliderFloat("Scale Z", ref scale.z, -2.0f, 2.0f, "%.1f");

        if (changed)
        {
            m_scale = scale;
            b3Shape_SetMesh(m_meshShapeId, in *m_mesh, m_scale);
        }

        b3Vec3 delta = b3SubPos(m_start, b3Pos_zero);
        UI.SliderFloat("Start Y", ref delta.y, -2.0f, 2.0f, "%.1f");
        UI.SliderFloat("Start Z", ref delta.z, -2.0f, 2.0f, "%.1f");
        m_start = b3OffsetPos(b3Pos_zero, delta);

        UI.Checkbox("sphere Cast", ref m_sphereCast);

        return true;
    }

    public override void Step()
    {
        b3Pos rayOrigin = m_start;
        b3Vec3 rayTranslation = V3(4.0f, 0.0f, 0.0f);

        DrawPoint(rayOrigin, 8.0f, MakeColor(b3_colorGreen));
        DrawPoint(b3OffsetPos(rayOrigin, rayTranslation), 8.0f, MakeColor(b3_colorRed));
        DrawLine(rayOrigin, b3OffsetPos(rayOrigin, rayTranslation), MakeColor(b3_colorWhite));

        if (m_sphereCast)
        {
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };

            CastContext context = default;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &sphere.center, count = 1, radius = sphere.radius };
            b3World_CastShape(m_worldId, m_start, in proxy, rayTranslation, b3DefaultQueryFilter(), RayCastClosestFcn,
                              &context);

            if (context.count > 0)
            {
                b3WorldTransform transform = b3MakeWorldTransform(T(context.fractions[0] * rayTranslation, b3Quat_identity));
                DrawSolidSphere(transform, sphere, MakeColor(b3_colorYellow));

                b3Pos point = context.points[0];
                DrawLine(point, b3OffsetPos(point, 0.5f * context.normals[0]), MakeColor(b3_colorGreen));
                DrawPoint(point, 5.0f, MakeColor(b3_colorYellow));
            }
            else
            {
                b3WorldTransform transform = b3MakeWorldTransform(T(rayTranslation, b3Quat_identity));
                DrawSolidSphere(transform, sphere, MakeColor(b3_colorGray));
            }
        }
        else
        {
            b3RayResult result = b3World_CastRayClosest(m_worldId, rayOrigin, rayTranslation, b3DefaultQueryFilter());
            if (result.hit)
            {
                DrawLine(result.point, b3OffsetPos(result.point, 0.5f * result.normal), MakeColor(b3_colorGreen));
                DrawPoint(result.point, 5.0f, MakeColor(b3_colorYellow));
            }
        }
    }

    b3Vec3 m_scale;
    b3MeshData* m_mesh;
    b3BodyId m_meshBodyId;
    b3ShapeId m_meshShapeId;
    b3Pos m_start;
    bool m_sphereCast;
}

public unsafe class ShapeCast : Sample
{
    public ShapeCast(SampleContext context) : base(context)
    {
        m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));

        b3BoxHull box = b3MakeBoxHull(0.6f, 0.6f, 0.6f);
        m_mesh = b3CreateTorusMesh(10, 12, 0.65f, 0.35f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        for (int index = 0; index < 3; ++index)
        {
            bodyDef.position = V3(-6.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);
            b3BodyId sphereBody = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.9f };
            b3CreateSphereShape(sphereBody, in shapeDef, in sphere);

            bodyDef.position = V3(-2.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);
            b3BodyId capsuleBody = b3CreateBody(m_worldId, in bodyDef);
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.7f };
            b3CreateCapsuleShape(capsuleBody, in shapeDef, in capsule);

            bodyDef.position = V3(2.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);
            b3BodyId hullBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(hullBody, in shapeDef, in box._base);

            bodyDef.position = V3(6.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);
            b3BodyId meshBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateMeshShape(meshBody, in shapeDef, in *m_mesh, b3Vec3_one);

            // todo add height field
        }

        m_baseX = 0;
        m_baseY = 0;
        m_castOffset = default;
        m_trackingX = false;
        m_trackingY = false;
        m_initialOverlap = false;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    void CastSpheres()
    {
        for (int castIndex = 0; castIndex < 4; ++castIndex)
        {
            // World space sweep
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.3f };
            b3Vec3 offset = V3(-6.0f + 4.0f * castIndex, 3.0f, -5.0f) + m_castOffset;
            sphere.center += offset;
            b3Vec3 translation = 10.0f * b3Vec3_axisZ;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &sphere.center, count = 1, radius = sphere.radius };

            CastContext context = default;
            context.initialOverlap = m_initialOverlap;

            b3World_CastShape(m_worldId, b3Pos_zero, in proxy, translation, b3DefaultQueryFilter(), RayCastClosestFcn,
                              &context);

            DrawSolidSphere(b3WorldTransform_identity, sphere, MakeColor(b3_colorGreen));

            if (context.count > 0)
            {
                b3Pos point = context.points[0];
                b3Vec3 normal = context.normals[0];
                float fraction = context.fractions[0];

                // final position with overlap resolution
                DrawSolidSphere(b3MakeWorldTransform(T(fraction * translation, b3Quat_identity)), sphere,
                                MakeColor(b3_colorRed));

                DrawPoint(point, 2.0f, MakeColor(b3_colorRed));
                DrawLine(point, b3OffsetPos(point, 0.2f * normal), MakeColor(b3_colorYellow));
            }
            else
            {
                DrawSolidSphere(b3MakeWorldTransform(T(translation, b3Quat_identity)), sphere, MakeColor(b3_colorGray));
            }
        }
    }

    void CastCapsules()
    {
        for (int castIndex = 0; castIndex < 4; ++castIndex)
        {
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.2f, -0.2f, -0.2f), center2 = V3(0.2f, 0.2f, 0.2f), radius = 0.2f };
            b3Vec3 offset = V3(-6.0f + 4.0f * castIndex, 5.0f, -5.0f) + m_castOffset;
            capsule.center1 += offset;
            capsule.center2 += offset;
            b3Vec3 translation = 10.0f * b3Vec3_axisZ;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &capsule.center1, count = 2, radius = capsule.radius };

            CastContext context = default;
            context.initialOverlap = m_initialOverlap;

            b3World_CastShape(m_worldId, b3Pos_zero, in proxy, translation, b3DefaultQueryFilter(), RayCastClosestFcn,
                              &context);

            DrawSolidCapsule(b3WorldTransform_identity, capsule, MakeColor(b3_colorGreen));

            if (context.count > 0)
            {
                b3Pos point = context.points[0];
                b3Vec3 normal = context.normals[0];
                float fraction = context.fractions[0];

                DrawSolidCapsule(b3MakeWorldTransform(T(fraction * translation, b3Quat_identity)), capsule,
                                 MakeColor(b3_colorRed));

                DrawPoint(point, 2.0f, MakeColor(b3_colorRed));
                DrawLine(point, b3OffsetPos(point, 0.2f * normal), MakeColor(b3_colorYellow));
            }
            else
            {
                DrawSolidCapsule(b3MakeWorldTransform(T(translation, b3Quat_identity)), capsule, MakeColor(b3_colorGray));
            }
        }
    }

    void CastHulls()
    {
        for (int castIndex = 0; castIndex < 4; ++castIndex)
        {
            b3Vec3 offset = V3(-6.0f + 4.0f * castIndex, 7.0f, -5.0f) + m_castOffset;
            b3Quat qx = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.25f * B3_PI);
            b3Quat qy = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.25f * B3_PI);
            b3Quat qz = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);

            b3Quat q = b3MulQuat(qx, b3MulQuat(qy, qz));

            b3Transform transform = T(offset, q);

            b3BoxHull box = b3MakeTransformedBoxHull(0.3f, 0.3f, 0.3f, transform);

            b3Vec3 translation = 10.0f * b3Vec3_axisZ;
            b3ShapeProxy proxy = new b3ShapeProxy { points = (b3Vec3*)&box.boxPoints, count = box._base.vertexCount, radius = 0.0f };

            CastContext context = default;
            context.initialOverlap = m_initialOverlap;

            b3World_CastShape(m_worldId, b3Pos_zero, in proxy, translation, b3DefaultQueryFilter(), RayCastClosestFcn,
                              &context);

            DrawHull(b3WorldTransform_identity, in box._base, MakeColor(b3_colorGreen));

            if (context.count > 0)
            {
                b3Pos point = context.points[0];
                b3Vec3 normal = context.normals[0];
                float fraction = context.fractions[0];

                // final position with overlap resolution
                DrawHull(b3MakeWorldTransform(T(fraction * translation, b3Quat_identity)), in box._base,
                         MakeColor(b3_colorRed));

                DrawPoint(point, 2.0f, MakeColor(b3_colorRed));
                DrawLine(point, b3OffsetPos(point, 0.2f * normal), MakeColor(b3_colorYellow));
            }
            else
            {
                DrawHull(b3MakeWorldTransform(T(translation, b3Quat_identity)), in box._base, MakeColor(b3_colorGray));
            }
        }
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        UI.Checkbox("Initial Overlap", ref m_initialOverlap);
        return true;
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0)
        {
            if (modifiers == MOD_SHIFT)
            {
                m_trackingX = true;
                m_baseX = (int)p.x;
            }
            else if (modifiers == MOD_CTRL)
            {
                m_trackingY = true;
                m_baseY = (int)p.y;
            }
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        if (button == 0)
        {
            m_trackingX = false;
            m_trackingY = false;
        }
    }

    public override void MouseMove(b3Vec2 p)
    {
        if (m_trackingX)
        {
            m_castOffset.z = 0.05f * (m_baseX - p.x);
        }

        if (m_trackingY)
        {
            m_castOffset.y = 0.05f * (m_baseY - p.y);
        }
    }

    public override void Step()
    {
        base.Step();

        CastSpheres();
        CastCapsules();
        CastHulls();
        DrawTextLine("Shift + LMB and drag to shift start position");

        DrawGroundGrid(10);
        DrawAxes(b3WorldTransform_identity, 1.0f);
    }

    b3MeshData* m_mesh;
    int m_baseX;
    int m_baseY;
    b3Vec3 m_castOffset;
    bool m_trackingX;
    bool m_trackingY;
    bool m_initialOverlap;
}

// Tests shape overlap versus world
public unsafe class OverlapWorld : Sample
{
    public const int BODY_COUNT = 12;

    public OverlapWorld(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {

            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        b3World_SetGravity(m_worldId, b3Vec3_zero);

        m_box = b3MakeBoxHull(0.6f, 0.6f, 0.6f);
        m_mesh = b3CreateTorusMesh(10, 12, 0.65f, 0.35f);

        m_heightField = b3CreateWave(10, 10, 0.2f * b3Vec3_one, 0.03f, 0.09f, false);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        for (int index = 0; index < 3; ++index)
        {
            b3BodyType type = (b3BodyType)index;

            bodyDef.type = type;
            bodyDef.position = V3(-6.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);
            b3BodyId sphereBody = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.8f };
            b3CreateSphereShape(sphereBody, in shapeDef, in sphere);

            bodyDef.type = type;
            bodyDef.position = V3(-3.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);
            b3BodyId capsuleBody = b3CreateBody(m_worldId, in bodyDef);
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.5f };
            b3CreateCapsuleShape(capsuleBody, in shapeDef, in capsule);

            bodyDef.type = type;
            bodyDef.position = V3(0.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);
            b3BodyId hullBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(hullBody, in shapeDef, in m_box._base);

            bodyDef.type = type;
            bodyDef.position = V3(3.0f, 3.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);
            b3BodyId meshBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateMeshShape(meshBody, in shapeDef, in *m_mesh, V3(-0.5f, 1.5f, -1.0f));

            // Height fields only on static bodies
            bodyDef.type = b3_staticBody;
            bodyDef.position = V3(5.0f, 2.0f + 2.0f * index, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, -0.5f * B3_PI);
            b3BodyId heightBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHeightFieldShape(heightBody, in shapeDef, in *m_heightField);
        }

        m_baseX = 0;
        m_castOffset = 0.0f;
        m_tracking = false;
    }

    public override void Dispose()
    {
        b3DestroyHeightField(m_heightField);
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    // C: static bool OverlapResultFcn( b3ShapeId, void* ). bool is not allowed in an unmanaged signature: C bool is one byte.
    [UnmanagedCallersOnly]
#if WEB
    static byte OverlapResultFcn(b3ShapeId* shapeIdWebPtr, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    static byte OverlapResultFcn(b3ShapeId shapeId, void* context)
    {
#endif
        b3HexColor* color = (b3HexColor*)context;
        *color = b3_colorRed;

        // terminate the query
        return 0;
    }

#if WEB
    static IntPtr OverlapResultFcnPtr => (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, void*, byte>)&OverlapResultFcn;
#else
    static IntPtr OverlapResultFcnPtr => (IntPtr)(delegate* unmanaged<b3ShapeId, void*, byte>)&OverlapResultFcn;
#endif

    void OverlapSpheres()
    {
        for (int i = 0; i < 5; ++i)
        {
            b3Sphere sphere = new b3Sphere { center = V3(-6.0f + 3.0f * i, 3.0f, -5.0f + m_castOffset), radius = 0.3f };
            b3ShapeProxy proxy = new b3ShapeProxy { points = &sphere.center, count = 1, radius = sphere.radius };
            b3HexColor color = b3_colorGreen;
            b3World_OverlapShape(m_worldId, b3Pos_zero, in proxy, b3DefaultQueryFilter(), OverlapResultFcnPtr, &color);
            DrawSolidSphere(b3WorldTransform_identity, sphere, MakeColor(color));
        }
    }

    void OverlapCapsules()
    {

        for (int i = 0; i < 5; ++i)
        {
            b3Vec3 offset = V3(-6.0f + 3.0f * i, 5.0f, -5.0f + m_castOffset);
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.2f, -0.2f, -0.2f), center2 = V3(0.2f, 0.2f, 0.2f), radius = 0.2f };
            capsule.center1 += offset;
            capsule.center2 += offset;
            b3ShapeProxy proxy = new b3ShapeProxy { points = &capsule.center1, count = 2, radius = capsule.radius };
            b3HexColor color = b3_colorGreen;
            b3World_OverlapShape(m_worldId, b3Pos_zero, in proxy, b3DefaultQueryFilter(), OverlapResultFcnPtr, &color);
            DrawSolidCapsule(b3WorldTransform_identity, capsule, MakeColor(color));
        }
    }

    void OverlapHulls()
    {
        for (int i = 0; i < 5; ++i)
        {
            b3Transform transform = T(V3(-6.0f + 3.0f * i, 7.0f, -5.0f + m_castOffset), b3Quat_identity);
            b3BoxHull box = b3MakeTransformedBoxHull(0.3f, 0.3f, 0.3f, transform);
            b3ShapeProxy proxy = new b3ShapeProxy { points = (b3Vec3*)&box.boxPoints, count = box._base.vertexCount, radius = 0.0f };
            b3HexColor color = b3_colorGreen;
            b3World_OverlapShape(m_worldId, b3Pos_zero, in proxy, b3DefaultQueryFilter(), OverlapResultFcnPtr, &color);
            DrawHull(b3WorldTransform_identity, in box._base, MakeColor(color));
        }
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0)
        {
            if (modifiers == MOD_SHIFT)
            {
                m_tracking = true;
                m_baseX = (int)p.x;
            }
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        if (button == 0)
        {
            m_tracking = false;
        }
    }

    public override void MouseMove(b3Vec2 p)
    {
        if (m_tracking)
        {
            m_castOffset = 0.05f * (m_baseX - p.x);
        }
    }

    public override void Step()
    {
        base.Step();

        OverlapSpheres();
        OverlapCapsules();
        OverlapHulls();
        DrawTextLine("Shift + LMB and drag to move shapes");

        DrawGroundGrid(10);
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisX), MakeColor(b3_colorRed));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisY), MakeColor(b3_colorGreen));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisZ), MakeColor(b3_colorBlue));
    }

    b3BoxHull m_box;
    b3MeshData* m_mesh;
    b3HeightFieldData* m_heightField;
    int m_baseX;
    float m_castOffset;
    bool m_tracking;
}

// Casts very long rays at a row of shapes to exercise the far-origin accuracy of the ray cast
// solvers. Each ray sweeps a small cone over time, so an accurate solver traces a smooth loop of
// hit points and normals even when the origin is kilometers away.
public unsafe class LongRayCast : Sample
{
    public const int SHAPE_COUNT = 5;
    public const int TRAIL_COUNT = 180;

    public LongRayCast(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-35.0f, 22.0f, 34.0f, V3(0.0f, 1.0f, 0.0f));
        }

        b3World_SetGravity(m_worldId, b3Vec3_zero);

        m_hull = b3CreateRock(1.0f);
        m_mesh = b3CreateWaveMesh(8, 8, 0.5f, 0.25f, 0.2f, 0.2f);

        int hfCount = 9;
        b3Vec3 hfScale = 0.5f * b3Vec3_one;
        m_heightField = b3CreateWave(hfCount, hfCount, hfScale, 0.08f, 0.16f, false);

        // Aim each ray at a point above its shape so the cone sweeps the hit across the surface.
        float spacing = 5.0f;
        float aimHeight = 2.5f;
        for (int i = 0; i < SHAPE_COUNT; ++i)
        {
            float x = (i - 2) * spacing;
            m_targets[i] = V3(x, aimHeight, 0.0f);
            m_trailNext[i] = 0;
            m_trailCount[i] = 0;
            m_failRate[i] = 0.0f;
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_staticBody;
        // bodyDef.position.y = 1.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // Sphere
        bodyDef.position.x = m_targets[0].x;
        {
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 1.0f };
            b3CreateSphereShape(body, in shapeDef, in sphere);
        }

        // Capsule along the x-axis
        bodyDef.position.x = m_targets[1].x;
        {
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Capsule capsule = new b3Capsule { center1 = V3(-1.0f, 0.0f, 0.0f), center2 = V3(1.0f, 0.0f, 0.0f), radius = 0.7f };
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }

        // Hull
        bodyDef.position.x = m_targets[2].x;
        {
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(body, in shapeDef, in *m_hull);
        }

        // Wave mesh, centered on its origin and facing up
        bodyDef.position.x = m_targets[3].x;
        {
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateMeshShape(body, in shapeDef, in *m_mesh, b3Vec3_one);
        }

        // Height field grows from a corner, so offset the body to center the patch under the ray
        {
            float extentX = hfScale.x * (hfCount - 1);
            float extentZ = hfScale.z * (hfCount - 1);
            bodyDef.position = V3(m_targets[4].x - 0.5f * extentX, 0.0f, -0.5f * extentZ);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHeightFieldShape(body, in shapeDef, in *m_heightField);
        }

        m_rayLengthKilometers = 1.0f;
        m_coneAngle = 5.0f;
        m_phase = 0.0f;

        // C: memset( m_trail, 0, sizeof( m_trail ) ) - a new managed array is already zeroed
    }

    public override void Dispose()
    {
        b3DestroyHull(m_hull);
        b3DestroyMesh(m_mesh);
        b3DestroyHeightField(m_heightField);
        base.Dispose();
    }

    public override bool DrawControls()
    {
        // C passes ImGuiSliderFlags_Logarithmic; the UI facade has no flags, so this slider is linear.
        UI.SliderFloat("Ray Length", ref m_rayLengthKilometers, 1.0f, 10000.0f, "%.0f km");
        UI.SliderFloat("Cone Angle", ref m_coneAngle, 0.0f, 12.0f, "%.1f deg");
        return true;
    }

    public override void Step()
    {
        base.Step();

        // Advance the cone so it completes one loop per trail buffer.
        m_phase += 2.0f * B3_PI / (float)TRAIL_COUNT;
        if (m_phase > 2.0f * B3_PI)
        {
            m_phase -= 2.0f * B3_PI;
        }

        // Unit direction precessing on a small cone about the up axis.
        float halfAngle = m_coneAngle * (B3_PI / 180.0f);
        b3Vec3 tilted = b3RotateVector(b3MakeQuatFromAxisAngle(b3Vec3_axisX, halfAngle), b3Vec3_axisY);
        b3Vec3 coneDir = b3RotateVector(b3MakeQuatFromAxisAngle(b3Vec3_axisY, m_phase), tilted);

        float reach = 5.0f;
        float farDistance = 1000.0f * m_rayLengthKilometers;
        b3QueryFilter filter = b3DefaultQueryFilter();

        for (int i = 0; i < SHAPE_COUNT; ++i)
        {
            // The long ray under test and a short ray on the same line. The short ray is near
            // enough to be accurate, so it is the ground truth: if it hits where the long ray
            // misses, the miss is an accuracy failure, not the cone tilting off the shape.
            CastHit truth = CastAlong(m_targets[i], coneDir, 50.0f, reach, filter);
            CastHit cast = CastAlong(m_targets[i], coneDir, farDistance, reach, filter);

            float fail = 0.0f;

            if (cast.hit)
            {
                // Color the hit by how far it drifts from the ground truth.
                float error = truth.hit ? b3Length(cast.point - truth.point) : 0.0f;
                b3HexColor color = error < 0.05f ? b3_colorGreen : b3_colorOrange;

                m_trail[i, m_trailNext[i]] = cast.point;
                m_trailNext[i] = (m_trailNext[i] + 1) % TRAIL_COUNT;
                if (m_trailCount[i] < TRAIL_COUNT)
                {
                    m_trailCount[i] += 1;
                }

                DrawLine(b3OffsetPos(cast.point, b3MulSV(3.0f, coneDir)), cast.point, MakeColor(b3_colorAqua));
                DrawLine(cast.point, b3OffsetPos(cast.point, b3MulSV(1.5f, cast.normal)), MakeColor(b3_colorYellow));
                DrawPoint(cast.point, 8.0f, MakeColor(color));
            }
            else if (truth.hit)
            {
                // Accuracy failure: the line does hit, but single precision lost it at distance.
                // Mark where the hit should have been and slash the empty ray red.
                fail = 1.0f;
                b3Pos expected = truth.point;
                DrawPoint(expected, 14.0f, MakeColor(b3_colorRed));
                DrawLine(b3OffsetPos(expected, b3MulSV(2.0f, coneDir)), b3OffsetPos(expected, b3MulSV(-2.0f, coneDir)),
                         MakeColor(b3_colorRed));
            }
            else
            {
                // Geometric miss: the cone tilted the ray off the shape. Not an accuracy problem.
                b3Pos aim = m_targets[i];
                DrawLine(b3OffsetPos(aim, b3MulSV(2.0f, coneDir)), b3OffsetPos(aim, b3MulSV(-4.0f, coneDir)),
                         MakeColorAlpha(b3_colorGray, 0.4f));
            }

            m_failRate[i] = 0.95f * m_failRate[i] + 0.05f * fail;

            // Fade the trail from oldest to newest so the loop reads as a path.
            int start = (m_trailNext[i] - m_trailCount[i] + TRAIL_COUNT) % TRAIL_COUNT;
            for (int j = 0; j < m_trailCount[i]; ++j)
            {
                int index = (start + j) % TRAIL_COUNT;
                float alpha = (float)(j + 1) / (float)m_trailCount[i];
                DrawPoint(m_trail[i, index], 4.0f, MakeColorAlpha(b3_colorGreen, alpha));
            }
        }

        DrawTextLine("Long ray casts");
        DrawTextLine("Origin %.0f km. Green: accurate, Orange: drifting, Red: miss.",
                     m_rayLengthKilometers);
        DrawTextLine("Failures: sphere %.0f%%  capsule %.0f%%  hull %.0f%%  mesh %.0f%%  hf %.0f%%",
                     100.0f * m_failRate[0], 100.0f * m_failRate[1], 100.0f * m_failRate[2], 100.0f * m_failRate[3],
                     100.0f * m_failRate[4]);
    }

    struct CastHit
    {
        public b3Pos point;
        public b3Vec3 normal;
        public bool hit;
    }

    // Cast a ray that passes through the aim point along a cone direction, starting at the given
    // distance above it. Returns the closest hit.
    CastHit CastAlong(b3Pos aim, b3Vec3 coneDir, float distance, float reach, b3QueryFilter filter)
    {
        b3Pos origin = b3OffsetPos(aim, b3MulSV(distance, coneDir));
        b3Vec3 translation = b3MulSV(-(distance + reach), coneDir);

        CastContext context = default;
        context.fractions[0] = FLT_MAX;
        context.fractions[1] = FLT_MAX;
        context.fractions[2] = FLT_MAX;
        b3World_CastRay(m_worldId, origin, translation, filter, RayCastClosestFcn, &context);

        CastHit output = default;
        output.hit = context.count > 0;
        if (output.hit)
        {
            output.point = context.points[0];
            output.normal = context.normals[0];
        }
        return output;
    }

    b3HullData* m_hull;
    b3MeshData* m_mesh;
    b3HeightFieldData* m_heightField;

    b3Pos[] m_targets = new b3Pos[SHAPE_COUNT];
    b3Pos[,] m_trail = new b3Pos[SHAPE_COUNT, TRAIL_COUNT];
    int[] m_trailNext = new int[SHAPE_COUNT];
    int[] m_trailCount = new int[SHAPE_COUNT];
    float[] m_failRate = new float[SHAPE_COUNT];

    float m_rayLengthKilometers;
    float m_coneAngle;
    float m_phase;
}

public unsafe class InitialOverlap : Sample
{
    public InitialOverlap(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-140.0f, 10.0f, 10.0f, V3(0.0f, 0.0f, 0.0f));
        }

        int* indices = stackalloc int[] { 0, 1, 2, 2, 3, 0 };

        b3Vec3* vertices = stackalloc b3Vec3[]
        {
            V3(-0.5f, 0.5f, 0.5f), V3(-0.5f, 0.5f, -0.5f), V3(-0.5f, -0.5f, -0.5f), V3(-0.5f, -0.5f, 0.5f)
        };

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, 0.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 10.0f * B3_DEG_TO_RAD);
        b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        // m_mesh = b3CreateBoxMesh( { 0.0f, 0.0f, 0.0f }, { 0.5f, 0.5f, 0.5f } );
        b3MeshDef def = default;
        def.triangleCount = 2;
        def.indices = indices;
        def.vertexCount = 4;
        def.vertices = vertices;
        def.materialIndices = null;
        def.useMedianSplit = false;

        // C: b3CreateMesh( &def, nullptr, 0 )
        m_mesh = b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);
        b3CreateMeshShape(body, in shapeDef, in *m_mesh, 4.0f * b3Vec3_one);

        m_initialOverlap = true;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        DrawAxes(b3WorldTransform_identity, 1.0f);
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        UI.Checkbox("initial overlap", ref m_initialOverlap);
        return true;
    }

    public override void Step()
    {
        base.Step();

        b3Vec3 offset = V3(-2.1f, -0.8f, 0.95f);

        CastContext context = default;
        context.initialOverlap = m_initialOverlap;

        b3Capsule capsule = new b3Capsule
        {
            center1 = offset,
            center2 = offset + V3(0.0f, 1.0f, 0.0f),
            radius = 0.25f,
        };

        // zero length cast
        b3Vec3 translation = V3(0.0f, 0.0f, 0.0f);

        b3ShapeProxy proxy = new b3ShapeProxy { points = &capsule.center1, count = 2, radius = capsule.radius };

        DrawSolidCapsule(b3WorldTransform_identity, capsule, MakeColor(b3_colorGreen));

        b3World_CastShape(m_worldId, b3Pos_zero, in proxy, translation, b3DefaultQueryFilter(), RayCastClosestFcn, &context);

        float fraction = context.count > 0 ? context.fractions[0] : 1.0f;
        b3WorldTransform shapeEnd = b3MakeWorldTransform(T(fraction * translation, b3Quat_identity));
        DrawSolidCapsule(shapeEnd, capsule, MakeColor(context.count > 0 ? b3_colorRed : b3_colorGreen));

        if (context.count > 0)
        {
            b3Pos p = context.points[0];
            b3Vec3 n = context.normals[0];
            DrawLine(p, b3OffsetPos(p, 0.5f * n), MakeColor(b3_colorAliceBlue));
            DrawPoint(p, 8.0f, MakeColor(b3_colorAliceBlue));
        }
    }

    b3MeshData* m_mesh;
    bool m_initialOverlap;
}

// pointA[0] = {0.000000000, 0.000000000, 0.000000000}
// pointA[1] = {0.000000000, -6400.000000000, 0.000000000}
// pointA[2] = {6400.000000000, 0.000000000, 22.609375000}
// pointB[i] = {43616.210937500, -100213.000000000, 132631.812500000}
// pointB[i] = {342231.968750000, 359711.687500000, 132631.812500000}
// radiusB = 40.0f
// xfA = {{0.000000000, 0.000000000, 0.000000000}, {{0.000000000, 0.000000000, 0.000000000}, 1.000000000}
// xfB = {{-115200.000000000, -19200.000000000, -202755.000000000}, {{0.000000000, 0.000000000, 0.000000000}, 1.000000000}
// t = {0.008614914, 0.000000000, 72267.117187500}
// maxFraction = 0.970617533, canEncroach = 0
public unsafe class ShapeCastDebug : Sample
{
    public ShapeCastDebug(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        // this triggers an assert with scale of 1 and b3_lengthUnitsPerMeter of 100
        float scale = 0.01f;
        m_triangle[0] = scale * V3d(0.000000000, 0.000000000, 0.000000000);
        m_triangle[1] = scale * V3d(0.000000000, -6400.000000000, 0.000000000);
        m_triangle[2] = scale * V3d(6400.000000000, 0.000000000, 22.609375000);

        b3Vec3 origin = m_triangle[0];
        m_triangle[0] = b3Vec3_zero;
        m_triangle[1] -= origin;
        m_triangle[2] -= origin;

        m_points[0] = scale * V3d(200.305283, 200.460999, 9.53760529);
        m_points[1] = scale * V3d(-200.305283, 200.460999, 9.53760529);
        m_points[2] = scale * V3d(-200.305283, -200.460999, 9.53760529);
        m_points[3] = scale * V3d(200.305283, -200.460999, 9.53760529);
        m_points[4] = scale * V3d(200.305283, 200.460999, -9.53760529);
        m_points[5] = scale * V3d(-200.305283, 200.460999, -9.53760529);
        m_points[6] = scale * V3d(-200.305283, -200.460999, -9.53760529);
        m_points[7] = scale * V3d(200.305283, -200.460999, -9.53760529);

        m_capsule.center1 = scale * V3d(43616.210937500, -100213.000000000, 132631.812500000);
        m_capsule.center2 = scale * V3d(342231.968750000, 359711.687500000, 132631.812500000);
        m_capsule.radius = scale * 1.0f;

        float length = b3Distance(m_capsule.center1, m_capsule.center2);
        _ = length;

        m_transform = T(scale * V3d(-115200.000000000, -19200.000000000, -202755.000000000) - origin,
                        Q(V3d(0.00000000, 0.00000000, 0.0f), 1.0f));

        m_translation = scale * V3d(0.008614914, 0.000000000, 72267.117187500);

        m_box = b3CreateHull(in m_points[0], 8, 8);
    }

    public override void Dispose()
    {
        b3DestroyHull(m_box);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        DrawAxes(b3WorldTransform_identity, 1.0f);

        b3CastOutput output;
        fixed (b3Vec3* triangle = m_triangle)
        fixed (b3Capsule* capsule = &m_capsule)
        {
#if WEB
            b3ShapeCastPairInput input = default; // WEB binding: a bool member is a byte-backed property, so the struct must be assigned before it is set
#else
            b3ShapeCastPairInput input;
#endif
            input.proxyA = new b3ShapeProxy { points = triangle, count = 3, radius = 0.0f };
            // input.proxyB = { m_points, 8, 0.0f };
            input.proxyB = new b3ShapeProxy { points = &capsule->center1, count = 2, radius = m_capsule.radius };
            input.transform = m_transform;
            input.translationB = m_translation;
            input.maxFraction = (float)0.970617533;
            input.canEncroach = false;

            output = b3ShapeCast(in input);
        }

        DrawTriangle(b3WorldTransform_identity, m_triangle[0], m_triangle[1], m_triangle[2], MakeColor(b3_colorCyan));
        // DrawHull( m_scene, m_transform, m_box, b3_colorGreen, false );
        DrawSolidCapsule(b3MakeWorldTransform(m_transform), m_capsule, MakeColor(b3_colorGreen));

        if (output.hit)
        {
            // final position with overlap resolution
            // (C names this inner local shapeEnd too; C# forbids reusing the outer scope's name)
            b3Vec3 hitEnd = m_transform.p + output.fraction * m_translation;
            // DrawHull( m_scene, { shapeEnd, m_transform.q }, m_box, b3_colorRed, false );
            DrawSolidCapsule(b3MakeWorldTransform(T(hitEnd, m_transform.q)), m_capsule, MakeColor(b3_colorRed));
        }

        b3Vec3 shapeEnd = m_transform.p + m_translation;
        // DrawHull( m_scene, { shapeEnd, m_transform.q }, m_box, b3_colorGray, false );
        DrawSolidCapsule(b3MakeWorldTransform(T(shapeEnd, m_transform.q)), m_capsule, MakeColor(b3_colorGray));
    }

    b3Transform m_transform;
    b3Vec3 m_translation;
    b3Capsule m_capsule;
    b3HullData* m_box;
    b3Vec3[] m_points = new b3Vec3[8];
    b3Vec3[] m_triangle = new b3Vec3[3];
}

// Box resting a few millimeters above a ground box, inside the cast target distance.
// With encroach enabled the box can be cast away from the surface. Without it the
// cast reports an initial overlap and the box is stuck.
public unsafe class EncroachCast : Sample
{
    public EncroachCast(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(120.0f, 25.0f, 8.0f, V3(0.0f, 0.5f, 0.0f));
        }

        m_ground = b3MakeTransformedBoxHull(3.0f, 0.25f, 3.0f, T(V3(0.0f, -0.25f, 0.0f), b3Quat_identity));
        m_box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        m_gap = 4.0f;
        m_angle = 0.5f;
        m_distance = 2.0f;
        m_canEncroach = true;
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        UI.Checkbox("Can Encroach", ref m_canEncroach);
        UI.PushItemWidth(12.0f * UI.GetFontSize());
        UI.SliderFloat("Gap (mm)", ref m_gap, 0.0f, 20.0f, "%.1f");
        UI.SliderFloat("Angle", ref m_angle, -5.0f, 5.0f, "%.1f deg");
        UI.SliderFloat("Distance", ref m_distance, 0.0f, 4.0f, "%.1f");
        UI.PopItemWidth();
        return true;
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(20);

        b3Transform transform = T(V3(0.0f, 0.5f + 0.001f * m_gap, 0.0f), b3Quat_identity);
        float radians = m_angle * B3_DEG_TO_RAD;
        b3Vec3 translation = m_distance * V3(MathF.Cos(radians), MathF.Sin(radians), 0.0f);

        b3CastOutput output;
        fixed (b3BoxHull* ground = &m_ground)
        fixed (b3BoxHull* box = &m_box)
        {
            b3ShapeCastPairInput input = default;
            input.proxyA = new b3ShapeProxy { points = (b3Vec3*)&ground->boxPoints, count = m_ground._base.vertexCount, radius = 0.0f };
            input.proxyB = new b3ShapeProxy { points = (b3Vec3*)&box->boxPoints, count = m_box._base.vertexCount, radius = 0.0f };
            input.transform = transform;
            input.translationB = translation;
            input.maxFraction = 1.0f;
            input.canEncroach = m_canEncroach;

            output = b3ShapeCast(in input);
        }

        DrawHull(b3WorldTransform_identity, in m_ground._base, MakeColor(b3_colorSteelBlue));
        DrawHull(b3MakeWorldTransform(transform), in m_box._base, MakeColor(b3_colorGreen));

        float fraction = output.hit ? output.fraction : 1.0f;
        b3Transform end = T(transform.p + fraction * translation, transform.q);
        DrawHull(b3MakeWorldTransform(end), in m_box._base, MakeColor(output.hit ? b3_colorRed : b3_colorGray));
        DrawLine(b3ToPos(transform.p), b3ToPos(transform.p + translation), MakeColor(b3_colorWhite));

        if (output.hit)
        {
            b3Pos p = b3ToPos(output.point);
            DrawPoint(p, 8.0f, MakeColor(b3_colorRed));
            DrawLine(p, b3OffsetPos(p, 0.5f * output.normal), MakeColor(b3_colorYellow));
        }

        DrawTextLine("hit = %s, fraction = %.3f, iterations = %d", output.hit ? "true" : "false", output.fraction,
                     output.iterations);
        DrawTextLine("Encroach applies to gaps up to %.2f mm", 1250.0f * B3_LINEAR_SLOP);
    }

    b3BoxHull m_ground;
    b3BoxHull m_box;
    float m_gap;
    float m_angle;
    float m_distance;
    bool m_canEncroach;
}

public unsafe class DistanceDebug : Sample
{
    public DistanceDebug(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        // this triggers an assert with scale of 1 and b3_lengthUnitsPerMeter of 100
        float scale = 0.01f;
        m_triangle[0] = scale * V3d(1400.00000, 1600.00000, 70.1534424);
        m_triangle[1] = scale * V3d(1400.00000, 1500.00000, 66.1250000);
        m_triangle[2] = scale * V3d(1500.00000, 1600.00000, 72.3507080);

        // shifting to the origin give more accuracy
        b3Vec3 origin = m_triangle[0];
        m_triangle[0] = b3Vec3_zero;
        m_triangle[1] -= origin;
        m_triangle[2] -= origin;

        m_points[0] = scale * V3d(200.305283, 200.460999, 9.53760529);
        m_points[1] = scale * V3d(-200.305283, 200.460999, 9.53760529);
        m_points[2] = scale * V3d(-200.305283, -200.460999, 9.53760529);
        m_points[3] = scale * V3d(200.305283, -200.460999, 9.53760529);
        m_points[4] = scale * V3d(200.305283, 200.460999, -9.53760529);
        m_points[5] = scale * V3d(-200.305283, 200.460999, -9.53760529);
        m_points[6] = scale * V3d(-200.305283, -200.460999, -9.53760529);
        m_points[7] = scale * V3d(200.305283, -200.460999, -9.53760529);

        m_boxA = b3MakeBoxHull(40.0f, 1.0f, 40.0f);
        m_boxB = b3MakeTransformedBoxHull(0.5f, 10.0f, 0.5f, T(V3(0.0f, 10.0f, 0.0f), b3Quat_identity));

        // m_transformA = {
        //	.p = { 0.0f, -1.0f, 0.0f },
        //	.q = b3Quat_identity,
        // };

        m_transformA = b3WorldTransform_identity;
        m_transformB = T(V3d(-1.64657831e-06, 1.00989532471, 0.0f),
                         Q(V3d(0.00000000, 0.00000000, 0.00494779600), (float)0.999987781));

        m_box = b3CreateHull(in m_points[0], 8, 8);

        m_simplexCount = 0;
        m_simplexIndex = 0;

        // C: memset( m_simplexes, 0, sizeof( m_simplexes ) ) - a new managed array is already zeroed
    }

    public override void Dispose()
    {
        b3DestroyHull(m_box);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        DrawAxes(b3WorldTransform_identity, 1.0f);
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        UI.SliderInt("simplex index", ref m_simplexIndex, 0, m_simplexCount - 1);

        return true;
    }

    static void BuildWitnessPoints(b3Simplex* simplex, ref b3Vec3 vertexA, ref b3Vec3 vertexB)
    {
        b3SimplexVertex* vs = (b3SimplexVertex*)&simplex->vertices;
        int count = simplex->count;
        B3_ASSERT(1 <= count && count <= 4);

        switch (count)
        {
            case 1:
                vertexA = vs[0].wA;
                vertexB = vs[0].wB;
                break;

            case 2:
                vertexA = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA;
                vertexB = vs[0].a * vs[0].wB + vs[1].a * vs[1].wB;
                break;

            case 3:
                vertexA = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA + vs[2].a * vs[2].wA;
                vertexB = vs[0].a * vs[0].wB + vs[1].a * vs[1].wB + vs[2].a * vs[2].wB;
                break;

            case 4:
                // Force identical points and *zero* distance
                vertexA = vertexB = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA + vs[2].a * vs[2].wA + vs[3].a * vs[3].wA;
                break;

            default:
                B3_ASSERT(false); // "Should never get here!"
                break;
        }
    }

    static b3Vec3 GetClosestPoint(b3Simplex* simplex)
    {
        int count = simplex->count;
        B3_ASSERT(1 <= count && count <= 4);

        b3SimplexVertex* vs = (b3SimplexVertex*)&simplex->vertices;

        switch (count)
        {
            case 1:
                return simplex->vertices[0].w;

            case 2:
                return vs[0].a * vs[0].w + vs[1].a * vs[1].w;

            case 3:
                return vs[0].a * vs[0].w + vs[1].a * vs[1].w + vs[2].a * vs[2].w;

            case 4:
                return vs[0].a * vs[0].w + vs[1].a * vs[1].w + vs[2].a * vs[2].w + vs[3].a * vs[3].w;

            default:
                B3_ASSERT(false); // "Should never get here!"
                break;
        }

        return b3Vec3_zero;
    }

    public override void Step()
    {
        fixed (b3BoxHull* boxA = &m_boxA)
        fixed (b3BoxHull* boxB = &m_boxB)
        fixed (b3Simplex* simplexes = m_simplexes)
        {
#if WEB
            b3DistanceInput input = default; // WEB binding: a bool member is a byte-backed property, so the struct must be assigned before it is set
#else
            b3DistanceInput input;
#endif
            input.proxyA = new b3ShapeProxy { points = (b3Vec3*)&boxA->boxPoints, count = 8, radius = 0.0f };
            input.proxyB = new b3ShapeProxy { points = (b3Vec3*)&boxB->boxPoints, count = 8, radius = 0.0f };
            input.transform = b3InvMulWorldTransforms(m_transformA, m_transformB);
            input.useRadii = false;

            b3SimplexCache cache = default;
            b3DistanceOutput output = b3ShapeDistance(in input, &cache, simplexes, 32);
            m_simplexCount = output.simplexCount;

            // DrawFace( m_scene, m_triangle[0], m_triangle[1], m_triangle[2], b3_colorCyan );
            // DrawHull( m_scene, m_transformB, m_box, b3_colorGreen, false );

            DrawHull(m_transformA, in m_boxA._base, MakeColor(b3_colorGreen));
            DrawHull(m_transformB, in m_boxB._base, MakeColor(b3_colorCyan));

            for (int i = 0; i < m_boxB._base.vertexCount; ++i)
            {
                b3Pos p = b3TransformWorldPoint(m_transformB, m_boxB.boxPoints[i]);
                DrawString3D(p, MakeColor(b3_colorAliceBlue), CFormat.Format(" %d", i));
            }

            b3Pos pA = b3TransformWorldPoint(m_transformA, output.pointA);
            b3Pos pB = b3TransformWorldPoint(m_transformA, output.pointB);
            DrawPoint(pA, 5.0f, MakeColor(b3_colorWhite));
            DrawPoint(pB, 5.0f, MakeColor(b3_colorWhite));
            b3Vec3 normal = b3RotateVector(m_transformA.q, output.normal);
            DrawLine(pA, b3OffsetPos(pA, 1.0f * normal), MakeColor(b3_colorWhite));

            DrawTextLine("distance = %g, normal = %g, %g, %g", output.distance, normal.x, normal.y, normal.z);

            B3_ASSERT(output.distance > 0.0f && b3IsNormalized(output.normal));

            if (m_simplexCount > 0)
            {
                b3Simplex* simplex = simplexes + m_simplexIndex;

                b3Vec3 v1 = default, v2 = default;
                BuildWitnessPoints(simplex, ref v1, ref v2);

                b3Pos wv1 = b3TransformWorldPoint(m_transformA, v1);
                b3Pos wv2 = b3TransformWorldPoint(m_transformA, v2);
                DrawPoint(wv1, 10.0f, MakeColor(b3_colorGreen));
                DrawPoint(wv2, 10.0f, MakeColor(b3_colorGreen));

                for (int i = 0; i < simplex->count; ++i)
                {
                    b3Pos wA = b3TransformWorldPoint(m_transformA, simplex->vertices[i].wA);
                    b3Pos wB = b3TransformWorldPoint(m_transformA, simplex->vertices[i].wB);
                    DrawPoint(wA, 5.0f, MakeColor(b3_colorRed));
                    DrawPoint(wB, 5.0f, MakeColor(b3_colorRed));
                }

                b3Vec3 p = GetClosestPoint(simplex);
                float distance = b3Length(p);

                DrawTextLine("current distance = %.5f", distance);
            }

            for (int i = 0; i < m_simplexCount; ++i)
            {
                b3Simplex* simplex = simplexes + i;
                b3SimplexVertex* vertices = (b3SimplexVertex*)&simplex->vertices;

                if (simplex->count == 1)
                {
                    b3SimplexVertex* v1 = vertices + 0;
                    DrawTextLine("v1s : %d, v2s : %d", v1->indexA, v1->indexB);
                }
                else if (simplex->count == 2)
                {
                    b3SimplexVertex* v1 = vertices + 0;
                    b3SimplexVertex* v2 = vertices + 1;
                    DrawTextLine("v1s : %d/%d, v2s : %d/%d", v1->indexA, v2->indexA, v1->indexB, v2->indexB);
                }
                else if (simplex->count == 3)
                {
                    b3SimplexVertex* v1 = vertices + 0;
                    b3SimplexVertex* v2 = vertices + 1;
                    b3SimplexVertex* v3 = vertices + 2;
                    DrawTextLine("v1s : %d/%d/%d, v2s : %d/%d/%d", v1->indexA, v2->indexA, v3->indexA, v1->indexB, v2->indexB,
                                 v3->indexB);
                }
                // C repeats `count == 3` here, so the four-vertex line never prints. Kept as in C.
                else if (simplex->count == 3)
                {
                    b3SimplexVertex* v1 = vertices + 0;
                    b3SimplexVertex* v2 = vertices + 1;
                    b3SimplexVertex* v3 = vertices + 2;
                    b3SimplexVertex* v4 = vertices + 3;
                    DrawTextLine("v1s : %d/%d/%d/%d, v2s : %d/%d/%d/%d", v1->indexA, v2->indexA, v3->indexA, v4->indexA, v1->indexB,
                                 v2->indexB, v3->indexB, v4->indexB);
                }
            }
        }
    }

    b3WorldTransform m_transformA;
    b3WorldTransform m_transformB;
    b3HullData* m_box;
    b3BoxHull m_boxA;
    b3BoxHull m_boxB;
    b3Vec3[] m_points = new b3Vec3[8];
    b3Vec3[] m_triangle = new b3Vec3[3];
    b3Simplex[] m_simplexes = new b3Simplex[32];
    int m_simplexIndex;
    int m_simplexCount;
}

public unsafe class ShapeDistance : Sample
{
    public enum ShapeType
    {
        e_point,
        e_segment,
        e_triangle,
        e_box
    }

    static readonly string[] s_shapeTypes = { "point", "segment", "triangle", "box" };

    public ShapeDistance(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-45.0f, 10.0f, 5.0f, V3(0.0f, 0.0f, 0.0f));
        }

        // The proxies keep pointers into this geometry (C: class members), so it lives in native memory.
        m_box = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));
        m_vectors = (b3Vec3*)NativeMemory.AllocZeroed((nuint)(6 * sizeof(b3Vec3)));
        m_triangle = m_vectors;
        m_point = m_vectors + 3;
        m_segment = m_vectors + 4;

        *m_point = b3Vec3_zero;
        m_segment[0] = V3(-0.5f, 0.0f, 0.0f);
        m_segment[1] = V3(0.5f, 0.0f, 0.0f);

        m_triangle[0] = V3(-1.5f, 0.0f, 0.0f);
        m_triangle[1] = V3(1.5f, 0.0f, 0.0f);
        m_triangle[2] = V3(0.0f, 0.0f, 2.0f);
        *m_box = b3MakeBoxHull(0.125f, 0.25f, 0.5f);

        m_transformA = b3WorldTransform_identity;
        m_transformB = T(V3(0.0f, 1.0f, 0.0f), b3Quat_identity);

        m_cache = default;
        m_simplexCount = 0;
        m_simplexIndex = 0;
        m_dragStart = V3(0.0f, 0.0f, 0.0f);
        m_basePosition = V3(0.0f, 0.0f, 0.0f);
        m_baseQuat = Q(0.0f, 0.0f, 1.0f, 0.0f); // C: { .v = { .z = 1.0f } }

        m_dragging = false;
        m_rotating = false;
        m_showIndices = false;
        m_useCache = false;
        m_drawSimplex = false;

        m_typeA = ShapeType.e_triangle;
        m_typeB = ShapeType.e_box;
        m_radiusA = 0.0f;
        m_radiusB = 0.0f;

        m_proxyA = MakeProxy(m_typeA, m_radiusA);
        m_proxyB = MakeProxy(m_typeB, m_radiusB);
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_vectors);
        NativeMemory.Free(m_box);
        m_vectors = null;
        m_box = null;
        base.Dispose();
    }

    b3ShapeProxy MakeProxy(ShapeType type, float radius)
    {
        b3ShapeProxy proxy = default;
        proxy.radius = radius;

        switch (type)
        {
            case ShapeType.e_point:
                proxy.points = m_point;
                proxy.count = 1;
                break;

            case ShapeType.e_segment:
                proxy.points = m_segment;
                proxy.count = 2;
                break;

            case ShapeType.e_triangle:
                proxy.points = m_triangle;
                proxy.count = 3;
                break;

            case ShapeType.e_box:
                proxy.points = b3GetHullPoints(&m_box->_base);
                proxy.count = m_box->_base.vertexCount;
                break;

            default:
                B3_ASSERT(false);
                break;
        }

        return proxy;
    }

    void DrawShape(ShapeType type, b3WorldTransform transform, float radius, b3HexColor color)
    {
        switch (type)
        {
            case ShapeType.e_point:
            {
                if (radius > 0.0f)
                {
                    b3Sphere sphere = new b3Sphere
                    {
                        center = *m_point,
                        radius = radius,
                    };
                    DrawSolidSphere(transform, sphere, MakeColor(color));
                }
                else
                {
                    b3Pos p = b3TransformWorldPoint(transform, *m_point);
                    DrawPoint(p, 5.0f, MakeColor(color));
                }
            }
            break;

            case ShapeType.e_segment:
            {
                if (radius > 0.0f)
                {
                    b3Capsule capsule = new b3Capsule
                    {
                        center1 = m_segment[0],
                        center2 = m_segment[1],
                        radius = radius,
                    };

                    DrawSolidCapsule(transform, capsule, MakeColor(color));
                }
                else
                {
                    b3Pos p1 = b3TransformWorldPoint(transform, m_segment[0]);
                    b3Pos p2 = b3TransformWorldPoint(transform, m_segment[1]);
                    DrawLine(p1, p2, MakeColor(color));
                }
            }
            break;

            case ShapeType.e_triangle:
            {
                b3Pos p1 = b3TransformWorldPoint(transform, m_triangle[0]);
                b3Pos p2 = b3TransformWorldPoint(transform, m_triangle[1]);
                b3Pos p3 = b3TransformWorldPoint(transform, m_triangle[2]);
                DrawLine(p1, p2, MakeColor(color));
                DrawLine(p2, p3, MakeColor(color));
                DrawLine(p3, p1, MakeColor(color));
            }
            break;

            case ShapeType.e_box:
                DrawHull(transform, in m_box->_base, MakeColor(color));
                break;

            default:
                B3_ASSERT(false);
                break;
        }
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        int shapeType = (int)m_typeA;
        if (UI.Combo("shape A", ref shapeType, s_shapeTypes))
        {
            m_typeA = (ShapeType)shapeType;
            m_proxyA = MakeProxy(m_typeA, m_radiusA);
        }

        if ((m_typeA == ShapeType.e_point || m_typeA == ShapeType.e_segment) &&
            UI.SliderFloat("radius A", ref m_radiusA, 0.0f, 0.5f, "%.2f"))
        {
            m_proxyA.radius = m_radiusA;
        }

        shapeType = (int)m_typeB;
        if (UI.Combo("shape B", ref shapeType, s_shapeTypes))
        {
            m_typeB = (ShapeType)shapeType;
            m_proxyB = MakeProxy(m_typeB, m_radiusB);
        }

        if ((m_typeB == ShapeType.e_point || m_typeB == ShapeType.e_segment) &&
            UI.SliderFloat("radius B", ref m_radiusB, 0.0f, 0.5f, "%.2f"))
        {
            m_proxyB.radius = m_radiusB;
        }

        UI.Separator();

        UI.Checkbox("show indices", ref m_showIndices);
        UI.Checkbox("use cache", ref m_useCache);

        UI.Separator();

        if (UI.Checkbox("draw simplex", ref m_drawSimplex))
        {
            m_simplexIndex = 0;
        }

        if (m_drawSimplex && m_simplexCount > 0)
        {
            UI.SliderInt("index", ref m_simplexIndex, 0, m_simplexCount - 1);
            m_simplexIndex = b3ClampInt(m_simplexIndex, 0, m_simplexCount - 1);
        }

        return true;
    }

    public override void MouseDown(b3Vec2 ps, int button, int mods)
    {
        if (button == MOUSE_LEFT)
        {
            if (mods == 0 && m_rotating == false)
            {
                m_dragging = true;
                PickRay ray = m_camera.BuildPickRay(ps.x, ps.y);
                b3Vec3 d = b3Normalize(ray.translation);

                // Intersect with plane going through origin
                // p = c + alpha * d
                // dot(p, d) = 0
                // dot(c, d) + alpha = 0
                // p = c - dot(c, d) * d
                m_dragStart = ray.origin - b3Dot(b3SubPos(ray.origin, b3Pos_zero), d) * d;
                m_basePosition = m_transformB.p;
            }
            else if (mods == MOD_SHIFT && m_dragging == false)
            {
                m_rotating = true;
                m_rotateStart = ps.x;
                m_baseQuat = m_transformB.q;
            }
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        if (button == MOUSE_LEFT)
        {
            m_dragging = false;
            m_rotating = false;
        }
    }

    public override void MouseMove(b3Vec2 ps)
    {
        if (m_dragging)
        {
            PickRay ray = m_camera.BuildPickRay(ps.x, ps.y);
            b3Vec3 d = b3Normalize(ray.translation);
            b3Pos p = ray.origin - b3Dot(b3SubPos(ray.origin, b3Pos_zero), d) * d;
            m_transformB.p = m_basePosition + (p - m_dragStart);
        }
        else if (m_rotating && m_camera.m_width > 0.0f)
        {
            float dx = (ps.x - m_rotateStart) / m_camera.m_width;
            float angle = b3ClampFloat(2.0f * dx, -B3_PI, B3_PI);
            b3Vec3 axis = m_camera.GetForward();
            b3Quat deltaQuat = b3MakeQuatFromAxisAngle(axis, angle);
            m_transformB.q = b3MulQuat(deltaQuat, m_baseQuat);
        }
    }

    static void ComputeWitnessPoints(b3Vec3* a, b3Vec3* b, b3Simplex* s)
    {
        b3SimplexVertex* vs = (b3SimplexVertex*)&s->vertices;
        int count = s->count;
        B3_ASSERT(1 <= count && count <= 4);

        switch (count)
        {
            case 1:
                *a = vs[0].wA;
                *b = vs[0].wB;
                break;

            case 2:
                *a = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA;
                *b = vs[0].a * vs[0].wB + vs[1].a * vs[1].wB;
                break;

            case 3:
                *a = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA + vs[2].a * vs[2].wA;
                *b = vs[0].a * vs[0].wB + vs[1].a * vs[1].wB + vs[2].a * vs[2].wB;
                break;

            case 4:
                // Force identical points and *zero* distance
                *a = *b = vs[0].a * vs[0].wA + vs[1].a * vs[1].wA + vs[2].a * vs[2].wA + vs[3].a * vs[3].wA;
                break;

            default:
                B3_ASSERT(false); // "Should never get here!"
                break;
        }
    }

    public override void Render()
    {
        DrawAxes(b3WorldTransform_identity, 0.5f);
        base.Render();
    }

    public override void Step()
    {
#if WEB
        b3DistanceInput input = default; // WEB binding: a bool member is a byte-backed property, so the struct must be assigned before it is set
#else
        b3DistanceInput input;
#endif
        input.proxyA = m_proxyA;
        input.proxyB = m_proxyB;
        input.transform = b3InvMulWorldTransforms(m_transformA, m_transformB);
        input.useRadii = m_radiusA > 0.0f || m_radiusB > 0.0f;

        if (m_useCache == false)
        {
            m_cache.count = 0;
        }

        b3DistanceOutput output;
        fixed (b3SimplexCache* cache = &m_cache)
        fixed (b3Simplex* simplexes = m_simplexes)
        {
            output = b3ShapeDistance(in input, cache, simplexes, m_simplexCapacity);
        }

        if (output.distance > 0.0f)
        {
            B3_ASSERT(b3IsNormalized(output.normal));
            b3Vec3 d = b3Sub(output.pointB, output.pointA);
            float length = b3Length(d);
            B3_ASSERT(b3AbsFloat(length - output.distance) < 10.0f * FLT_EPSILON);
            b3Vec3 n = b3Normalize(d);
            B3_ASSERT(b3AbsFloat(n.x - output.normal.x) < 0.0001f);
            B3_ASSERT(b3AbsFloat(n.y - output.normal.y) < 0.0001f);
            B3_ASSERT(b3AbsFloat(n.z - output.normal.z) < 0.0001f);
        }

        m_simplexCount = output.simplexCount;

        DrawShape(m_typeA, b3WorldTransform_identity, m_radiusA, b3_colorCyan);
        DrawShape(m_typeB, m_transformB, m_radiusB, b3_colorBisque);

        if (m_drawSimplex)
        {
            fixed (b3Simplex* simplexes = m_simplexes)
            {
                b3Simplex* simplex = simplexes + m_simplexIndex;
                b3SimplexVertex* vertices = (b3SimplexVertex*)&simplex->vertices;

                if (m_simplexIndex > 0)
                {
                    // The first recorded simplex does not have valid barycentric coordinates
                    b3Vec3 pointA, pointB;
                    ComputeWitnessPoints(&pointA, &pointB, simplex);

                    b3Pos pA = b3TransformWorldPoint(m_transformA, pointA);
                    b3Pos pB = b3TransformWorldPoint(m_transformA, pointB);
                    DrawLine(pA, pB, MakeColor(b3_colorWhite));
                    DrawPoint(pA, 10.0f, MakeColor(b3_colorLightGreen));
                    DrawPoint(pB, 10.0f, MakeColor(b3_colorLightBlue));
                }

                b3HexColor* colors = stackalloc b3HexColor[] { b3_colorRed, b3_colorGreen, b3_colorBlue };

                for (int i = 0; i < simplex->count; ++i)
                {
                    b3SimplexVertex* vertex = vertices + i;
                    b3Pos wA = b3TransformWorldPoint(m_transformA, vertex->wA);
                    b3Pos wB = b3TransformWorldPoint(m_transformA, vertex->wB);
                    DrawPoint(wA, 10.0f, MakeColor(colors[i]));
                    DrawPoint(wB, 10.0f, MakeColor(colors[i]));
                }
            }
        }
        else
        {
            b3Pos pA = b3TransformWorldPoint(m_transformA, output.pointA);
            b3Pos pB = b3TransformWorldPoint(m_transformA, output.pointB);
            DrawLine(pA, pB, MakeColor(b3_colorDimGray));
            DrawPoint(pA, 10.0f, MakeColor(b3_colorLightGreen));
            DrawPoint(pB, 10.0f, MakeColor(b3_colorLightBlue));

            b3Vec3 normal = b3RotateVector(m_transformA.q, output.normal);
            DrawLine(pA, b3OffsetPos(pA, 0.5f * normal), MakeColor(b3_colorYellow));
        }

        if (m_showIndices)
        {
            for (int i = 0; i < m_proxyA.count; ++i)
            {
                b3Pos p = b3TransformWorldPoint(m_transformA, m_proxyA.points[i]);
                DrawString3D(p, MakeColor(b3_colorWhite), CFormat.Format(" %d", i));
            }

            for (int i = 0; i < m_proxyB.count; ++i)
            {
                b3Pos p = b3TransformWorldPoint(m_transformB, m_proxyB.points[i]);
                DrawString3D(p, MakeColor(b3_colorWhite), CFormat.Format(" %d", i));
            }
        }

        DrawTextLine("mouse button 1: drag");
        DrawTextLine("mouse button 1 + shift: rotate");
        DrawTextLine("distance = %.4f, iterations = %d", output.distance, output.iterations);

        if (m_cache.count == 1)
        {
            DrawTextLine("cache = {%d}, {%d}", (int)m_cache.indexA[0], (int)m_cache.indexB[0]);
        }
        else if (m_cache.count == 2)
        {
            DrawTextLine("cache = {%d, %d}, {%d, %d}", (int)m_cache.indexA[0], (int)m_cache.indexA[1], (int)m_cache.indexB[0],
                         (int)m_cache.indexB[1]);
        }
        else if (m_cache.count == 3)
        {
            DrawTextLine("cache = {%d, %d, %d}, {%d, %d, %d}", (int)m_cache.indexA[0], (int)m_cache.indexA[1], (int)m_cache.indexA[2],
                         (int)m_cache.indexB[0], (int)m_cache.indexB[1], (int)m_cache.indexB[2]);
        }
    }

    const int m_simplexCapacity = 20;

    // C: b3BoxHull m_box; b3Vec3 m_triangle[3]; b3Vec3 m_point; b3Vec3 m_segment[2]; (native, see the constructor)
    b3BoxHull* m_box;
    b3Vec3* m_vectors;
    b3Vec3* m_triangle;
    b3Vec3* m_point;
    b3Vec3* m_segment;

    ShapeType m_typeA;
    ShapeType m_typeB;
    float m_radiusA;
    float m_radiusB;
    b3ShapeProxy m_proxyA;
    b3ShapeProxy m_proxyB;

    b3SimplexCache m_cache;
    b3Simplex[] m_simplexes = new b3Simplex[m_simplexCapacity];
    int m_simplexCount;
    int m_simplexIndex;

    b3WorldTransform m_transformA;
    b3WorldTransform m_transformB;

    b3Pos m_basePosition;
    b3Pos m_dragStart;

    b3Quat m_baseQuat;
    float m_rotateStart;

    bool m_dragging;
    bool m_rotating;
    bool m_showIndices;
    bool m_useCache;
    bool m_drawSimplex;
}

public unsafe class TimeOfImpact : Sample
{
    public enum ShapeType
    {
        e_box,
        e_capsule,
        e_triangle,
    }

    // C lists four names for three shape types (picking "box" hits the MakeProxy assert). Kept as in C.
    static readonly string[] s_shapeTypes = { "point", "segment", "triangle", "box" };

    public TimeOfImpact(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-90.0f, 0.0f, 10.0f, V3(0.0f, 0.0f, 0.0f));
        }

        // The proxies keep pointers into this geometry (C: class members), so it lives in native memory.
        m_box = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));
        m_triangle = (b3Vec3*)NativeMemory.AllocZeroed((nuint)(3 * sizeof(b3Vec3)));
        m_capsule = (b3Capsule*)NativeMemory.AllocZeroed((nuint)sizeof(b3Capsule));

        *m_box = b3MakeBoxHull(0.02f, 0.2f, 0.04f);
        *m_capsule = new b3Capsule { center1 = V3(0.0f, -0.2f, 0.0f), center2 = V3(0.0f, 0.2f, 0.0f), radius = 0.02f };
        m_triangle[0] = V3(-4.0f, 0.0f, -4.0f);
        m_triangle[1] = V3(-4.0f, 0.0f, -8.0f);
        m_triangle[2] = V3(-8.0f, 0.0f, -8.0f);

        m_typeA = ShapeType.e_triangle;
        m_typeB = ShapeType.e_capsule;

        m_proxyA = MakeProxy(m_typeA);
        m_proxyB = MakeProxy(m_typeB);

        m_sweepA = default;
        m_sweepA.q1.s = 1.0f;
        m_sweepA.q2.s = 1.0f;

        m_sweepB = default;
        m_sweepB.c1 = V3d(-4.06512070, 0.101333618, -7.87591267);
        m_sweepB.c2 = V3d(-4.15895557, 0.0356027633, -7.69682646);
        m_sweepB.q1 = Q(V3d(-0.860495985, -0.272824734, 0.0724888667), (float)0.424097389);
        m_sweepB.q2 = Q(V3d(-0.604184389, -0.424355596, 0.0457959622), (float)0.672894001);
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_box);
        NativeMemory.Free(m_triangle);
        NativeMemory.Free(m_capsule);
        m_box = null;
        m_triangle = null;
        m_capsule = null;
        base.Dispose();
    }

    b3ShapeProxy MakeProxy(ShapeType type)
    {
        b3ShapeProxy proxy = default;

        switch (type)
        {
            case ShapeType.e_capsule:
                proxy.points = &m_capsule->center1;
                proxy.radius = m_capsule->radius;
                proxy.count = 2;
                break;

            case ShapeType.e_triangle:
                proxy.points = m_triangle;
                proxy.count = 3;
                break;

            case ShapeType.e_box:
                proxy.points = b3GetHullPoints(&m_box->_base);
                proxy.count = m_box->_base.vertexCount;
                break;

            default:
                B3_ASSERT(false);
                break;
        }

        return proxy;
    }

    void DrawShape(ShapeType type, b3WorldTransform transform, b3HexColor color)
    {
        switch (type)
        {
            case ShapeType.e_capsule:
            {
                DrawSolidCapsule(transform, *m_capsule, MakeColor(color));
                b3Vec3 center = b3Lerp(m_capsule->center1, m_capsule->center2, 0.5f);
                b3WorldTransform xf = T(b3TransformWorldPoint(transform, center), transform.q);
                DrawAxes(xf, 0.025f);
            }
            break;

            case ShapeType.e_triangle:
            {
                b3Pos p1 = b3TransformWorldPoint(transform, m_triangle[0]);
                b3Pos p2 = b3TransformWorldPoint(transform, m_triangle[1]);
                b3Pos p3 = b3TransformWorldPoint(transform, m_triangle[2]);
                DrawLine(p1, p2, MakeColor(color));
                DrawLine(p2, p3, MakeColor(color));
                DrawLine(p3, p1, MakeColor(color));
                DrawString3D(p1, MakeColor(b3_colorWhite), "0");
                DrawString3D(p2, MakeColor(b3_colorWhite), "1");
                DrawString3D(p3, MakeColor(b3_colorWhite), "2");
            }
            break;

            case ShapeType.e_box:
                DrawHull(transform, in m_box->_base, MakeColor(color));
                break;

            default:
                B3_ASSERT(false);
                break;
        }
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        int shapeType = (int)m_typeA;
        if (UI.Combo("shape A", ref shapeType, s_shapeTypes))
        {
            m_typeA = (ShapeType)shapeType;
            m_proxyA = MakeProxy(m_typeA);
        }

        shapeType = (int)m_typeB;
        if (UI.Combo("shape B", ref shapeType, s_shapeTypes))
        {
            m_typeB = (ShapeType)shapeType;
            m_proxyB = MakeProxy(m_typeB);
        }

        return true;
    }

    public override void Render()
    {
        DrawAxes(b3WorldTransform_identity, 0.5f);
        base.Render();
    }

    public override void Step()
    {
        b3TOIInput input = default;
        input.proxyA = m_proxyA;
        input.proxyB = m_proxyB;
        input.sweepA = m_sweepA;
        input.sweepB = m_sweepB;
        input.maxFraction = 1.0f;

        b3TOIOutput output = b3TimeOfImpact(in input);

        DrawShape(m_typeA, b3WorldTransform_identity, b3_colorCyan);

        b3Transform transform1 = b3GetSweepTransform(in m_sweepB, 0.0f);
        b3Transform transform2 = b3GetSweepTransform(in m_sweepB, 1.0f);

        // qr = inv(q1) * q2
        b3Quat qr = b3InvMulQuat(transform1.q, transform2.q);
        float angle;
        _ = b3GetAxisAngle(out angle, qr);
        DrawTextLine("angle = %g", 180.0f * angle / B3_PI);

        DrawShape(m_typeB, b3MakeWorldTransform(transform1), b3_colorLightGreen);
        DrawShape(m_typeB, b3MakeWorldTransform(transform2), b3_colorLightCoral);

        if (output.fraction < 1.0f)
        {
            b3Transform transformHit = b3GetSweepTransform(in m_sweepB, output.fraction);
            DrawShape(m_typeB, b3MakeWorldTransform(transformHit), b3_colorLightCyan);
        }

        if (output.state == b3_toiStateHit || output.state == b3_toiStateFailed)
        {
            b3Pos p = b3ToPos(output.point);
            DrawLine(p, b3OffsetPos(p, 0.5f * output.normal), MakeColor(b3_colorDimGray));
            DrawPoint(p, 10.0f, MakeColor(b3_colorLightGreen));
        }

        switch (output.state)
        {
            case b3_toiStateUnknown:
                DrawTextLine("unknown");
                break;

            case b3_toiStateFailed:
                DrawTextLine("failed");
                break;

            case b3_toiStateOverlapped:
                DrawTextLine("overlapped");
                break;

            case b3_toiStateHit:
                DrawTextLine("hit %g", output.fraction);
                break;

            case b3_toiStateSeparated:
                DrawTextLine("separated");
                break;

            default:
                B3_ASSERT(false);
                break;
        }

        DrawTextLine("iterations / push / root = %d / %d / %d", output.distanceIterations, output.pushBackIterations,
                     output.rootIterations);
    }

    // C: b3BoxHull m_box; b3Vec3 m_triangle[3]; b3Capsule m_capsule; (native, see the constructor)
    b3BoxHull* m_box;
    b3Vec3* m_triangle;
    b3Capsule* m_capsule;

    ShapeType m_typeA;
    ShapeType m_typeB;
    b3ShapeProxy m_proxyA;
    b3ShapeProxy m_proxyB;
    b3Sweep m_sweepA;
    b3Sweep m_sweepB;
}

public unsafe class CapsuleCastRay : Sample
{
    public CapsuleCastRay(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_kinematicBody;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        m_scale = 1.0f;

        // b3Capsule Capsule = {
        //	{ 1.88094640f, 1.13457823f, 30.2966614f }, { -1.37514091f, -2.26233172f, 848.671997f }, 51.7184296f
        // };

        b3Capsule capsule = new b3Capsule
        {
            center1 = V3(0.0f, 0.0f, 0.0f),
            center2 = V3(0.0f, 1.0f, 0.0f),
            radius = 0.5f,
        };

        m_offset = capsule.center1;

        b3CreateCapsuleShape(m_bodyId, in shapeDef, in capsule);
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisX), MakeColor(b3_colorRed));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisY), MakeColor(b3_colorGreen));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisZ), MakeColor(b3_colorBlue));

        b3Pos origin = V3(-1.0f, 0.5f, 0.0f);
        b3Vec3 translation = V3(2.0f, 0.0f, 0.0f);
        b3QueryFilter filter = b3DefaultQueryFilter();
        float maxFraction = 1.0f;
        b3WorldTransform bodyTransform = b3WorldTransform_identity;

        b3BodyCastResult result = b3Body_CastRay(m_bodyId, origin, translation, filter, maxFraction, bodyTransform);

        b3Pos rayEnd = origin + translation;
        DrawLine(origin, rayEnd, MakeColor(b3_colorGray));
        DrawPoint(origin, 4.0f, MakeColor(b3_colorGreen));
        DrawPoint(rayEnd, 4.0f, MakeColor(b3_colorRed));

        if (result.hit)
        {
            DrawPoint(result.point, 4.0f, MakeColor(b3_colorOrange));
        }
    }

    public b3BodyId m_bodyId;
    public b3Vec3 m_offset;
    public float m_scale;
}

// The 2D manifold point reduction that runs when B3_MAX_MANIFOLD_POINTS is more than 4.
// Cyan is the convex hull and yellow the simplified version.
public unsafe class Hull2D : Sample
{
    // C: enum SourceMode (compared against the int m_sourceMode)
    const int e_random = 0;
    const int e_circle = 1;
    const int e_sliver = 2;
    const int e_grid = 3;

    static readonly string[] s_modes = { "Random", "Circle", "Sliver", "Grid" };

    public Hull2D(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 20.0f, b3Pos_zero);
        }

        m_sourceMode = e_random;
        m_inputCount = 0;
        m_hullCount = 0;
        m_simplifiedCount = 0;
        m_targetCount = 6;
        m_pointCount = 20;
        m_drawScale = 1.0f;
        m_drawLabels = true;
        m_hullFlags = 0;

        Generate();
    }

    void Generate()
    {
        if (m_sourceMode == e_random)
        {
            m_drawScale = 1.0f;
            m_inputCount = m_pointCount;

            for (int i = 0; i < m_inputCount; ++i)
            {
                // C evaluates the two RandomFloatRange calls of the initializer list left to right
                float px = RandomFloatRange(-5.0f, 5.0f);
                float py = RandomFloatRange(-5.0f, 5.0f);
                m_inputPoints[i].p = V2(px, py);
                m_inputPoints[i].separation = 0.0f;
                m_inputPoints[i].originalIndex = i;
            }
        }
        else if (m_sourceMode == e_circle)
        {
            // Every vertex of a regular polygon contributes the same area, so this is the case
            // where the simplification has nothing but its pecking order to break ties with.
            // libm rather than b3ComputeCosSin, whose rational approximation is coarse enough
            // to make the areas unequal and hide that.
            m_drawScale = 1.0f;
            m_inputCount = m_pointCount;

            float radius = 5.0f;
            float delta = 2.0f * B3_PI / (float)m_inputCount;

            for (int i = 0; i < m_inputCount; ++i)
            {
                float angle = delta * (float)i;
                m_inputPoints[i].p = V2(radius * MathF.Cos(angle), radius * MathF.Sin(angle));
                m_inputPoints[i].separation = 0.0f;
                m_inputPoints[i].originalIndex = i;
            }
        }
        else if (m_sourceMode == e_grid)
        {
            // Every border point is collinear with its neighbors, so the hull keeps them only with
            // the collinear flag
            m_drawScale = 1.0f;
            m_inputCount = 36;

            for (int i = 0; i < m_inputCount; ++i)
            {
                m_inputPoints[i].p = V2(-5.0f + 2.0f * (float)(i % 6), -5.0f + 2.0f * (float)(i / 6));
                m_inputPoints[i].separation = 0.0f;
                m_inputPoints[i].originalIndex = i;
            }
        }
        else
        {
            // A near degenerate sliver with a duplicate pair. Welding and collinear removal have
            // to survive this without producing a zero area hull.
            const int pointsCount = 5;
            b3Vec2* points = stackalloc b3Vec2[pointsCount]
            {
                V2(0.0f, 0.0f),
                V2(-0.00305632968f, 0.0000554900616f),
                V2(-0.00305632968f, 0.0246563386f),
                V2(-0.00305632968f, 0.0246562902f),
                V2(-0.00305632968f, 0.0800221488f),
            };

            m_drawScale = 50.0f;
            m_inputCount = pointsCount;

            for (int i = 0; i < m_inputCount; ++i)
            {
                m_inputPoints[i].p = points[i];
                m_inputPoints[i].separation = 0.0f;
                m_inputPoints[i].originalIndex = i;
            }
        }

        m_targetCount = b3ClampInt(m_targetCount, 3, m_inputCount);
    }

    public override void Step()
    {
        m_targetCount = b3ClampInt(m_targetCount, 3, m_inputCount);

        // b3Hull2D sorts and welds in place, so it needs a scratch copy of the input
        b3Point2D* scratch = stackalloc b3Point2D[m_pointCapacity];
        for (int i = 0; i < m_inputCount; ++i)
        {
            scratch[i] = m_inputPoints[i];
        }

        fixed (b3Point2D* hullPoints = m_hullPoints)
        {
            m_hullCount = b3Hull2D(scratch, m_inputCount, hullPoints, m_hullFlags);
        }

        for (int i = 0; i < m_hullCount; ++i)
        {
            m_simplifiedPoints[i] = m_hullPoints[i];
        }

        fixed (b3Point2D* simplifiedPoints = m_simplifiedPoints)
        {
            m_simplifiedCount = b3SimplifyHull2D(simplifiedPoints, m_hullCount, m_targetCount);
        }
    }

    public override bool DrawControls()
    {
        if (UI.Combo("Source", ref m_sourceMode, s_modes))
        {
            Generate();
        }

        if (m_sourceMode == e_random || m_sourceMode == e_circle)
        {
            if (UI.SliderInt("Point Count", ref m_pointCount, 4, m_pointCapacity))
            {
                Generate();
            }
        }

        if (m_sourceMode == e_random)
        {
            if (UI.Button("Regenerate"))
            {
                Generate();
            }
        }

        UI.SliderInt("Target Count", ref m_targetCount, 3, m_inputCount);
        UI.CheckboxFlags("Keep Collinear", ref m_hullFlags, (int)b3_hull2DKeepCollinear);
        UI.CheckboxFlags("Exact Merge", ref m_hullFlags, (int)b3_hull2DExactMerge);
        UI.Checkbox("Draw Labels", ref m_drawLabels);

        return true;
    }

    public override void Render()
    {
        base.Render();

        DrawTextLine("input = %d, hull = %d, simplified = %d", m_inputCount, m_hullCount, m_simplifiedCount);

        DrawAxes(b3WorldTransform_identity, 0.4f);

        bool* onHull = stackalloc bool[m_pointCapacity];
        for (int i = 0; i < m_pointCapacity; ++i)
        {
            onHull[i] = false;
        }

        for (int i = 0; i < m_hullCount; ++i)
        {
            onHull[m_hullPoints[i].originalIndex] = true;
        }

        for (int i = 0; i < m_inputCount; ++i)
        {
            if (onHull[i])
            {
                continue;
            }

            b3Pos p = ToWorld(m_inputPoints[i].p, 0.0f);
            DrawPoint(p, 4.0f, MakeColor(b3_colorGray));

            if (m_drawLabels)
            {
                DrawString3D(p, MakeColor(b3_colorGray), CFormat.Format("  %d", i));
            }
        }

        for (int i = 0; i < m_hullCount; ++i)
        {
            int next = (i + 1) % m_hullCount;
            b3Pos p1 = ToWorld(m_hullPoints[i].p, 0.0f);
            b3Pos p2 = ToWorld(m_hullPoints[next].p, 0.0f);
            DrawLine(p1, p2, MakeColor(b3_colorCyan));
            DrawPoint(p1, 6.0f, MakeColor(b3_colorCyan));

            if (m_drawLabels)
            {
                DrawString3D(p1, MakeColor(b3_colorCyan), CFormat.Format("  %d", m_hullPoints[i].originalIndex));
            }
        }

        // Lifted so the survivors read on top of the hull they came from
        for (int i = 0; i < m_simplifiedCount; ++i)
        {
            int next = (i + 1) % m_simplifiedCount;
            b3Pos p1 = ToWorld(m_simplifiedPoints[i].p, 0.01f);
            b3Pos p2 = ToWorld(m_simplifiedPoints[next].p, 0.01f);
            DrawLine(p1, p2, MakeColor(b3_colorYellow));
            DrawPoint(p1, 10.0f, MakeColor(b3_colorYellow));
        }
    }

    b3Pos ToWorld(b3Vec2 p, float z)
    {
        return V3(m_drawScale * p.x, m_drawScale * p.y, z);
    }

    const int m_pointCapacity = 64;

    b3Point2D[] m_inputPoints = new b3Point2D[m_pointCapacity];
    b3Point2D[] m_hullPoints = new b3Point2D[2 * m_pointCapacity];
    b3Point2D[] m_simplifiedPoints = new b3Point2D[2 * m_pointCapacity];
    float m_drawScale;
    int m_sourceMode;
    int m_inputCount;
    int m_hullCount;
    int m_simplifiedCount;
    int m_targetCount;
    int m_pointCount;
    int m_hullFlags;
    bool m_drawLabels;
}

static class SampleCollisionRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Collision", "Ray Curtain", c => new RayCurtain(c));
        SampleRegistry.RegisterSample("Collision", "Cast World", c => new CastWorld(c));
        SampleRegistry.RegisterSample("Collision", "Mesh Scale", c => new MeshScale(c));
        SampleRegistry.RegisterSample("Collision", "Shape Cast", c => new ShapeCast(c));
        SampleRegistry.RegisterSample("Collision", "Overlap World", c => new OverlapWorld(c));
        SampleRegistry.RegisterSample("Collision", "Long Ray Cast", c => new LongRayCast(c));
        SampleRegistry.RegisterSample("Collision", "Initial Overlap", c => new InitialOverlap(c));
        SampleRegistry.RegisterSample("Collision", "Shape Cast Debug", c => new ShapeCastDebug(c));
        SampleRegistry.RegisterSample("Collision", "Encroach Cast", c => new EncroachCast(c));
        SampleRegistry.RegisterSample("Collision", "Distance Debug", c => new DistanceDebug(c));
        SampleRegistry.RegisterSample("Collision", "Shape Distance", c => new ShapeDistance(c));
        SampleRegistry.RegisterSample("Collision", "Time of Impact", c => new TimeOfImpact(c));
        SampleRegistry.RegisterSample("Collision", "Capsule Cast Ray", c => new CapsuleCastRay(c));
        SampleRegistry.RegisterSample("Collision", "Hull 2D", c => new Hull2D(c));
    }
#pragma warning restore CA2255
}
