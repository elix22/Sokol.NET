// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_character.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Character;

public unsafe class CapsulePlane : Sample
{
    public CapsulePlane(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        m_transform = T(V3(0.0f, 1.0f, 0.4f), b3Quat_identity);
        m_capsule = new b3Capsule { center1 = V3(0.0f, -0.5f, 0.0f), center2 = V3(0.0f, 0.5f, 0.0f), radius = 0.25f };

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, 1.0f, 1.0f);
        b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        b3CreateHullShape(body, in shapeDef, in box._base);

        m_baseTranslation = b3Pos_zero;
        m_baseX = 0;
        m_baseY = 0;
        m_origin = b3Pos_zero;
        m_tracking = false;
        m_planeCount = 0;

        // The callback context (C: this)
        m_self = GCHandle.Alloc(this);
    }

    public override void Dispose()
    {
        base.Dispose();

        // After the world is gone no query can call back into this sample
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }

    public void Solve()
    {
        b3PlaneSolverResult result;
        fixed (b3CollisionPlane* planes = m_planes)
        {
            result = b3SolvePlanes(b3Vec3_zero, planes, m_planeCount);
        }
        m_transform.p = m_transform.p + result.delta;
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 2.0f * b3Vec3_axisX), MakeColor(b3_colorRed));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 2.0f * b3Vec3_axisY), MakeColor(b3_colorGreen));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 2.0f * b3Vec3_axisZ), MakeColor(b3_colorBlue));
    }

    public override bool DrawControls()
    {
        if (UI.Button("Solve"))
        {
            Solve();
        }

        return true;
    }

    [UnmanagedCallersOnly]
#if WEB
    static byte PlaneResultFcn(b3ShapeId* shapeWebPtr, b3PlaneResult* results, int planeCount, void* context)
    {
        b3ShapeId shape = *shapeWebPtr;
#else
    static byte PlaneResultFcn(b3ShapeId shape, b3PlaneResult* results, int planeCount, void* context)
    {
#endif
        CapsulePlane self = (CapsulePlane)GCHandle.FromIntPtr((IntPtr)context).Target!;
        for (int i = 0; i < planeCount && self.m_planeCount < 3; ++i)
        {
            self.m_planes[self.m_planeCount] = new b3CollisionPlane
            {
                plane = results[i].plane,
                pushLimit = FLT_MAX,
                push = 0.0f,
                clipVelocity = true,
            };
            self.m_planeCount += 1;
        }
        return 1;
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0 && (modifiers & MOD_ALT) == 0)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            m_origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_baseTranslation = m_transform.p;
            m_tracking = true;
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        m_tracking = false;
    }

    public override void MouseMove(b3Vec2 p)
    {
        if (m_tracking)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3Pos origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_transform.p = m_baseTranslation + b3SubPos(origin, m_origin);
        }
    }

    public override void Step()
    {
        m_planeCount = 0;

        DrawSolidCapsule(m_transform, m_capsule, MakeColor(b3_colorGreen));
        b3QueryFilter filter = b3DefaultQueryFilter();

        b3Capsule capsule = new b3Capsule { center1 = m_capsule.center1, center2 = m_capsule.center2, radius = m_capsule.radius };
        b3World_CollideMover(m_worldId, m_transform.p, in capsule, filter,
#if WEB
                             (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#else
                             (IntPtr)(delegate* unmanaged<b3ShapeId, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#endif
                             (void*)GCHandle.ToIntPtr(m_self));

        for (int i = 0; i < m_planeCount; ++i)
        {
            b3Plane plane = m_planes[i].plane;
            b3Pos p1 = m_transform.p + (plane.offset - m_capsule.radius) * plane.normal;
            b3Pos p2 = p1 + 0.1f * plane.normal;
            DrawPoint(p1, 5.0f, MakeColor(b3_colorYellow));
            DrawLine(p1, p2, MakeColor(b3_colorYellow));
        }
    }

    public const int m_planeCapacity = 3;

    public b3WorldTransform m_transform;
    public b3Capsule m_capsule;
    public b3CollisionPlane[] m_planes = new b3CollisionPlane[m_planeCapacity];
    public int m_planeCount;

    public b3Pos m_baseTranslation;
    public b3Pos m_origin;
    public int m_baseX;
    public int m_baseY;
    public bool m_tracking;

    GCHandle m_self;
}

// Exercises the deep-overlap path of b3World_CollideMover against each primitive
// shape type: drag the mover capsule (yellow) into the static sphere, capsule,
// and box hull and watch the returned planes (lime arrows) and the solved
// push-out position (cyan). The HUD reports the count of planes and the count
// of degenerate (zero) normals; the latter must stay at 0 even when the mover
// is buried inside a shape.
public unsafe class MoverOverlap : Sample
{
    public MoverOverlap(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 25.0f, 10.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_capsule = new b3Capsule { center1 = V3(0.0f, -0.5f, 0.0f), center2 = V3(0.0f, 0.5f, 0.0f), radius = 0.35f };
        m_transform = T(V3(0.0f, 3.5f, 0.0f), b3Quat_identity);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // Static sphere
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-3.0f, 1.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.6f };
            b3CreateSphereShape(body, in shapeDef, in sphere);
        }

        // Static capsule
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 1.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, -0.7f), center2 = V3(0.0f, 0.0f, 0.7f), radius = 0.4f };
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }

        // Static box hull
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(3.0f, 1.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3BoxHull box = b3MakeBoxHull(0.6f, 0.6f, 0.6f);
            b3CreateHullShape(body, in shapeDef, in box._base);
        }

        m_baseTranslation = b3Pos_zero;
        m_origin = b3Pos_zero;
        m_tracking = false;
        m_planeCount = 0;
        m_zeroNormalCount = 0;

        // The callback context (C: this)
        m_self = GCHandle.Alloc(this);
    }

    public override void Dispose()
    {
        base.Dispose();

        // After the world is gone no query can call back into this sample
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }

    public override void Render()
    {
        base.Render();
        DrawGroundGrid(12);
    }

    [UnmanagedCallersOnly]
#if WEB
    static byte PlaneResultFcn(b3ShapeId* shapeWebPtr, b3PlaneResult* results, int planeCount, void* context)
    {
        b3ShapeId shape = *shapeWebPtr;
#else
    static byte PlaneResultFcn(b3ShapeId shape, b3PlaneResult* results, int planeCount, void* context)
    {
#endif
        MoverOverlap self = (MoverOverlap)GCHandle.FromIntPtr((IntPtr)context).Target!;
        for (int i = 0; i < planeCount && self.m_planeCount < m_planeCapacity; ++i)
        {
            self.m_results[self.m_planeCount] = results[i];
            self.m_planeCount += 1;
        }
        return 1;
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0 && (modifiers & MOD_ALT) == 0)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            m_origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_baseTranslation = m_transform.p;
            m_tracking = true;
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        m_tracking = false;
    }

    public override void MouseMove(b3Vec2 p)
    {
        if (m_tracking)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3Pos origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_transform.p = m_baseTranslation + b3SubPos(origin, m_origin);
        }
    }

    public override void Step()
    {
        // Query overlapping shapes. The mover capsule is relative to the body origin.
        b3Capsule mover = new b3Capsule { center1 = m_capsule.center1, center2 = m_capsule.center2, radius = m_capsule.radius };

        m_planeCount = 0;
        m_zeroNormalCount = 0;
        b3QueryFilter filter = b3DefaultQueryFilter();
        b3World_CollideMover(m_worldId, m_transform.p, in mover, filter,
#if WEB
                             (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#else
                             (IntPtr)(delegate* unmanaged<b3ShapeId, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#endif
                             (void*)GCHandle.ToIntPtr(m_self));

        // Mover at the queried position.
        DrawSolidCapsule(m_transform, m_capsule, MakeColor(b3_colorYellow));

        // One arrow per returned plane, drawn from the contact point along the
        // normal. A degenerate (zero) normal is drawn red to surface the bug.
        b3CollisionPlane* solverPlanes = stackalloc b3CollisionPlane[m_planeCapacity];
        for (int i = 0; i < m_planeCount; ++i)
        {
            b3PlaneResult r = m_results[i];
            bool valid = b3IsNormalized(r.plane.normal);
            b3HexColor color = valid ? b3_colorLimeGreen : b3_colorRed;
            b3Pos rp = b3OffsetPos(m_transform.p, r.point);
            DrawPoint(rp, 6.0f, MakeColor(color));
            DrawArrow(rp, b3OffsetPos(rp, 0.5f * r.plane.normal), MakeColor(color));
            if (valid == false)
            {
                m_zeroNormalCount += 1;
            }
            solverPlanes[i] = new b3CollisionPlane { plane = r.plane, pushLimit = FLT_MAX, push = 0.0f, clipVelocity = true };
        }

        // Solve the planes and show the pushed-out capsule pose.
        b3PlaneSolverResult solved = b3SolvePlanes(b3Vec3_zero, solverPlanes, m_planeCount);
        b3WorldTransform pushed = T(m_transform.p + solved.delta, m_transform.q);
        DrawSolidCapsule(pushed, m_capsule, MakeColor(b3_colorCyan));

        DrawTextLine("drag the capsule with the left mouse to push it into the shapes");
        DrawTextLine("yellow = queried pose, cyan = solved push-out, lime = valid plane normals");
        DrawTextLine("planes: %d   degenerate normals: %d", m_planeCount, m_zeroNormalCount);
    }

    public override bool DrawControls()
    {
        UI.Text("planes: %d", m_planeCount);
        UI.Text("degenerate normals: %d", m_zeroNormalCount);
        return true;
    }

    public const int m_planeCapacity = 32;

    public b3WorldTransform m_transform;
    public b3Capsule m_capsule;
    public b3PlaneResult[] m_results = new b3PlaneResult[m_planeCapacity];
    public int m_planeCount;
    public int m_zeroNormalCount;

    public b3Pos m_baseTranslation;
    public b3Pos m_origin;
    public bool m_tracking;

    GCHandle m_self;
}

// What the mover was last struck with. Stays on screen until the next hit.
public struct MoverImpact
{
    public b3Pos point;
    public b3Vec3 normal;
    public float speed;
    public bool valid;
}

public unsafe class GeometricMoverSample : Sample
{
    public GeometricMoverSample(SampleContext context) : base(context)
    {
        b3Pos moverPosition = V3(7.5f, 0.75f, 9.0f);

        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 5.0f, moverPosition);
        }

        // Shape user data and the ignore list are read through pointers by the mover, so they
        // live in native memory (C: members of the sample).
        m_ignoreShapeId = (b3ShapeId*)NativeMemory.AllocZeroed((nuint)sizeof(b3ShapeId));
        m_shapeUserData = (MoverShapeUserData*)NativeMemory.AllocZeroed(3, (nuint)sizeof(MoverShapeUserData));
        m_enemyShape = m_shapeUserData + 0;
        m_friendlyShape = m_shapeUserData + 1;
        m_treeShapeUserData = m_shapeUserData + 2;

        GeometricMoverDef moverDef = new GeometricMoverDef();
        moverDef.position = moverPosition;
        m_mover.Create(m_worldId, in moverDef);
        m_mover.m_ignoreShapeIds = m_ignoreShapeId;
        m_mover.m_ignoreCount = 1;

        {
            m_levelMesh = CreateMeshData("data/meshes/test_map01.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            if (m_levelMesh != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_levelMesh, b3Vec3_one);
            }

            // b3Transform transform = { { 0.0f, 1.0f, 14.0f }, b3MakeQuatFromAxisAngle(
            // b3Vec3_axisY, 0.75f * B3_PI ) }; b3BoxHull box =
            // b3MakeTransformedBoxHull( 5.0f, 1.0f, 0.5f, transform ); b3CreateHullShape( body,
            // &shapeDef, &box.base );

            {
                b3Transform transform = T(V3(4.0f, 1.0f, 14.0f), b3Quat_identity);
                b3BoxHull box = b3MakeTransformedBoxHull(1.0f, 1.0f, 1.0f, transform);
                b3CreateHullShape(body, in shapeDef, in box._base);
            }
            {
                b3Transform transform = T(V3(4.0f, 1.0f, 13.95f), b3Quat_identity);
                b3BoxHull box = b3MakeTransformedBoxHull(1.0f, 1.0f, 1.0f, transform);
                b3CreateHullShape(body, in shapeDef, in box._base);
            }
            {
                b3Transform transform = T(V3(5.8f, 1.0f, 13.7f), b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.1f * B3_PI));
                b3BoxHull box = b3MakeTransformedBoxHull(1.0f, 1.0f, 1.0f, transform);
                b3CreateHullShape(body, in shapeDef, in box._base);
            }
        }

        {
            m_stairs = CreateMeshData("data/meshes/stairs.obj", 1.0f, false, false, true, true);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-10.0f, 0.0f, 0.0f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            if (m_stairs != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_stairs, V3(0.75f, 0.75f, -1.5f));
            }
        }

        {
            m_torus = b3CreateTorusMesh(10, 12, 2.0f, 1.0f);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-10.0f, 1.0f, -8.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.5f * B3_PI);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateMeshShape(body, in shapeDef, in *m_torus, V3(-0.75f, 1.5f, 0.5f));
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(20.0f, 0.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            m_heightField = b3CreateWave(50, 50, b3Vec3_one, 0.02f, 0.04f, true);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHeightFieldShape(body, in shapeDef, in *m_heightField);
        }

        // The tree is longer than the height field is wide, so topple it along the diagonal.
        {
            b3Vec3 axis = V3(1.0f, 0.0f, -1.0f);
            m_treeSpin = 0.5f * b3Normalize(axis);
            m_treeSpawn = V3(22.0f, 1.5f, 2.0f);
            m_treeTimer = 0.0f;
            m_treeShapeUserData->maxPush = 10.0f;
            m_treeShapeUserData->clipVelocity = true;
            m_treeShapeUserData->canMoverPush = false;
            m_treeImpact = default;
            CreateFallingTree();
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 1.4f, 6.0f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_enemyShape->maxPush = 1.0f;
            m_enemyShape->clipVelocity = true;
            m_enemyShape->canMoverPush = false;

            b3Capsule capsule = new b3Capsule
            {
                center1 = V3(0.0f, -0.5f, 0.0f),
                center2 = V3(0.0f, 0.5f, 0.0f),
                radius = 0.3f,
            };

            // shapeDef.filter = { 2u, ~0u, 0 };
            shapeDef.userData = m_enemyShape;
            shapeDef.baseMaterial.customColor = (uint)b3_colorMediumVioletRed;
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 1.4f, 5.0f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_friendlyShape->maxPush = 0.01f;
            m_friendlyShape->clipVelocity = false;
            m_friendlyShape->canMoverPush = false;

            b3Capsule capsule = new b3Capsule
            {
                center1 = V3(0.0f, -0.5f, 0.0f),
                center2 = V3(0.0f, 0.5f, 0.0f),
                radius = 0.3f,
            };

            shapeDef.filter = new b3Filter { categoryBits = 2u, maskBits = ~0u, groupIndex = 0 };
            shapeDef.userData = m_friendlyShape;
            shapeDef.baseMaterial.customColor = (uint)b3_colorLimeGreen;
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(7.0f, 5.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            b3CreateSphereShape(body, in shapeDef, in sphere);
        }

        // Falls through the mover start position on a loop to feed the mover time of impact.
        {
            m_fallingExtent = V3(1.0f, 0.1f, 1.0f);
            m_fallingSpawn = V3(10.5f, 30.0f, 0.0f);
            m_fallingSpin = V3(0.0f, 0.0f, 0.0f);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = m_fallingSpawn;
            bodyDef.angularVelocity = m_fallingSpin;
            m_fallingBoxId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorGold;
            b3BoxHull box = b3MakeBoxHull(m_fallingExtent.x, m_fallingExtent.y, m_fallingExtent.z);
            b3CreateHullShape(m_fallingBoxId, in shapeDef, in box._base);

            m_respawnTimer = 0.0f;
            m_impactTransform = T(b3Pos_zero, b3Quat_identity);
            m_boxImpact = default;
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(7.0f, 2.0f, -3.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorFloralWhite;
            b3BoxHull box = b3MakeBoxHull(0.5f, 0.25f, 0.5f);
            *m_ignoreShapeId = b3CreateHullShape(body, in shapeDef, in box._base);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-2.0f, 1.6f, 0.0f);
            bodyDef.gravityScale = 2.0f;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 1000.0f;

            b3BoxHull box = b3MakeBoxHull(0.75f, 1.5f, 0.1f);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3Quat axisQuat = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
            b3Vec3 offset = V3(-0.75f, 0.0f, 0.0f);

            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3ToVec3(bodyDef.position + offset);
            jointDef._base.localFrameA.q = axisQuat;
            jointDef._base.localFrameB.p = offset;
            jointDef._base.localFrameB.q = axisQuat;

            jointDef.enableLimit = true;
            jointDef.lowerAngle = B3_DEG_TO_RAD * -90.0f;
            jointDef.upperAngle = B3_DEG_TO_RAD * 90.0f;
            jointDef.enableSpring = true;
            jointDef.hertz = 1.0f;
            jointDef.dampingRatio = 0.5f;
            jointDef.enableMotor = false;
            jointDef.maxMotorTorque = 100.0f;
            jointDef._base.drawScale = 2.0f;

            b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        //{
        //	b3BodyDef BodyDef = b3DefaultBodyDef();
        //	BodyDef.type = b3_dynamicBody;
        //	BodyDef.position = { 25.0f, 5.0f, 10.0f };
        //	b3BodyId Body = b3CreateBody(m_worldId, &bodyDef );

        //	b3ShapeDef ShapeDef = b3DefaultShapeDef();
        //	b3Sphere Sphere = { b3Vec3_zero, 0.5f };
        //	Body->AddSphere( &ShapeDef, Sphere );
        //}

        m_camera.m_thirdPerson = false;
        // sapp_lock_mouse( true );

        // m_haveMouseLast = false;
        // m_mouseLast = { 0.0f, 0.0f };
        // m_mouseDelta = { 0.0f, 0.0f };
    }

    public override void Dispose()
    {
        m_camera.m_thirdPerson = false;
        sapp_lock_mouse(false);
        DestroyMeshData(m_levelMesh);
        DestroyMeshData(m_stairs);
        DestroyMeshData(m_torus);
        b3DestroyHeightField(m_heightField);
        m_levelMesh = null;
        m_stairs = null;
        m_torus = null;
        m_heightField = null;

        base.Dispose();

        // The world held pointers to these, so free them after it is gone
        m_mover.m_ignoreShapeIds = null;
        m_mover.m_ignoreCount = 0;
        if (m_ignoreShapeId != null)
        {
            NativeMemory.Free(m_ignoreShapeId);
            m_ignoreShapeId = null;
        }
        if (m_shapeUserData != null)
        {
            NativeMemory.Free(m_shapeUserData);
            m_shapeUserData = null;
        }
    }

    public override void Render()
    {
        base.Render();
        DrawAxes(T(V3(0.0f, 0.0f, 0.02f), b3Quat_identity), 2.0f);
    }

    public override bool DrawControls()
    {
        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }

        UI.Checkbox("Clip Velocity", ref m_mover.m_clipVelocity);

        return true;
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }
    }

    public void CreateFallingTree()
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = m_treeSpawn;
        bodyDef.sleepThreshold = 0.2f;
        m_treeId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.9f;
        shapeDef.baseMaterial.rollingResistance = 0.05f;
        shapeDef.updateBodyMass = false;
        shapeDef.userData = m_treeShapeUserData;

        float y = 1.0f;
        float r = 0.75f;
        float l = 1.5f;
        for (int i = 0; i < 22; ++i)
        {
            b3HullData* hull = b3CreateCylinder(l + 2.0f * r, r, y - r, 6);
            b3CreateHullShape(m_treeId, in shapeDef, in *hull);
            b3DestroyHull(hull);

            y += l + 2.0f * r;
            r = 0.95f * r;
        }

        b3Body_ApplyMassFromShapes(m_treeId);

        b3Pos center = b3Body_GetWorldCenter(m_treeId);
        b3Body_SetAngularVelocity(m_treeId, m_treeSpin);
        b3Body_SetLinearVelocity(m_treeId, b3Cross(m_treeSpin, b3SubPos(center, m_treeSpawn)));
    }

    // Spin about the base so the trunk sweeps down through anything standing in the fall line.
    public void ResetFallingTree()
    {
        b3DestroyBody(m_treeId);
        CreateFallingTree();
    }

    // The normal points from the body to the mover, so approach gives a positive speed.
    public MoverImpact MakeImpact(b3BodyId bodyId, in b3BodyTOIResult toi)
    {
        b3Vec3 pointVelocity = b3Body_GetWorldPointVelocity(bodyId, toi.point);
        float speed = b3Dot(toi.normal, b3Sub(pointVelocity, m_mover.m_velocity));

        return new MoverImpact { point = toi.point, normal = toi.normal, speed = speed, valid = true };
    }

    public void DrawImpact(in MoverImpact impact, b3HexColor hexColor)
    {
        if (impact.valid == false)
        {
            return;
        }

        Vec4 color = MakeColor(hexColor);
        b3Pos tip = impact.point + 0.5f * impact.normal;

        DrawPoint(impact.point, 6.0f, color);
        DrawArrow(impact.point, tip, color);
        DrawString3D(tip, color, CFormat.Format(" %.1f m/s", impact.speed));
    }

    // True once the body has held still for a second.
    public bool SettledForOneSecond(b3BodyId bodyId, ref float timer)
    {
        if (b3Body_IsAwake(bodyId))
        {
            timer = 0.0f;
            return false;
        }

        timer += m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        if (timer < 1.0f)
        {
            return false;
        }

        timer = 0.0f;
        return true;
    }

    // Same sweep as the box, but the tree reports what the character was struck with.
    public void UpdateFallingTree(b3Pos moverStart, b3WorldTransform treeStart)
    {
        b3WorldTransform treeEnd = b3Body_GetTransform(m_treeId);
        b3Vec3 moverTranslation = b3SubPos(m_mover.m_position, moverStart);

        b3BodyTOIResult toi = b3Body_TimeOfImpactMover(m_treeId, moverStart, in m_mover.m_capsule, moverTranslation,
                                                       b3DefaultQueryFilter(), treeStart, treeEnd);

        if (toi.fraction < 1.0f)
        {
            m_treeImpact = MakeImpact(m_treeId, in toi);
        }

        if (SettledForOneSecond(m_treeId, ref m_treeTimer))
        {
            ResetFallingTree();
        }
    }

    // Sweep the mover capsule against the box motion from this step and keep the box pose at first
    // touch. Both sweeps cover the same interval, so the mover translation comes from this step
    // too.
    public void UpdateFallingBox(b3Pos moverStart, b3WorldTransform boxStart)
    {
        b3WorldTransform boxEnd = b3Body_GetTransform(m_fallingBoxId);
        b3Vec3 moverTranslation = b3SubPos(m_mover.m_position, moverStart);

        b3BodyTOIResult toi = b3Body_TimeOfImpactMover(m_fallingBoxId, moverStart, in m_mover.m_capsule,
                                                       moverTranslation, b3DefaultQueryFilter(), boxStart, boxEnd);

        if (toi.fraction < 1.0f)
        {
            m_impactTransform.p = boxStart.p + toi.fraction * b3SubPos(boxEnd.p, boxStart.p);
            m_impactTransform.q = b3NLerp(boxStart.q, boxEnd.q, toi.fraction);
            m_boxImpact = MakeImpact(m_fallingBoxId, in toi);
        }

        if (SettledForOneSecond(m_fallingBoxId, ref m_respawnTimer))
        {
            RespawnFallingBox();
        }
    }

    public void RespawnFallingBox()
    {
        b3Body_SetTransform(m_fallingBoxId, m_fallingSpawn, b3Quat_identity);
        b3Body_SetLinearVelocity(m_fallingBoxId, b3Vec3_zero);
        b3Body_SetAngularVelocity(m_fallingBoxId, m_fallingSpin);
        b3Body_SetAwake(m_fallingBoxId, true);
    }

    public override void Step()
    {
        b3Pos moverStart = m_mover.m_position;
        b3WorldTransform boxStart = b3Body_GetTransform(m_fallingBoxId);
        b3WorldTransform treeStart = b3Body_GetTransform(m_treeId);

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
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        m_mover.Update(timeStep, input.forward, input.right, input.throttle, speedScale);

        if (m_camera.m_thirdPerson)
        {
            m_camera.m_pivot = m_mover.m_position;
            m_camera.UpdateTransform();
        }

        SetDrawOrigin(m_camera.DrawOrigin());
        m_mover.Draw();

        DrawTextLine("third person (T) = %d", m_camera.m_thirdPerson);
        DrawTextLine("deltaX = %g, deltaY = %g", m_mouseDelta.x, m_mouseDelta.y);

        base.Step();

        if (m_didStep)
        {
            UpdateFallingBox(moverStart, boxStart);
            UpdateFallingTree(moverStart, treeStart);
        }

        if (m_boxImpact.valid)
        {
            DrawCube(m_impactTransform, 2.0f * m_fallingExtent, MakeColorAlpha(b3_colorYellow, 0.4f));
        }

        DrawImpact(in m_boxImpact, b3_colorYellow);
        DrawImpact(in m_treeImpact, b3_colorCyan);
    }

    public GeometricMover m_mover = new GeometricMover();
    public MoverShapeUserData* m_enemyShape;
    public MoverShapeUserData* m_friendlyShape;
    public MoverShapeUserData* m_treeShapeUserData;
    public b3MeshData* m_levelMesh;
    public b3MeshData* m_stairs;
    public b3MeshData* m_torus;
    public b3HeightFieldData* m_heightField;
    public b3ShapeId* m_ignoreShapeId;
    public b3BodyId m_fallingBoxId;
    public b3BodyId m_treeId;
    public b3WorldTransform m_impactTransform;
    public MoverImpact m_boxImpact;
    public MoverImpact m_treeImpact;
    public b3Pos m_treeSpawn;
    public b3Vec3 m_treeSpin;
    public float m_treeTimer;
    public b3Pos m_fallingSpawn;
    public b3Vec3 m_fallingExtent;
    public b3Vec3 m_fallingSpin;
    public float m_respawnTimer;

    // Native block holding the three MoverShapeUserData above
    MoverShapeUserData* m_shapeUserData;
}

public unsafe class DynamicMoverSample : Sample
{
    public DynamicMoverSample(SampleContext context) : base(context)
    {
        b3Pos startPosition = V3(0.0f, 1.5f, 0.0f);

        if (m_context.restart == false)
        {
            m_camera.SetView(180.0f, 20.0f, 6.0f, startPosition);
        }

        b3BodyId groundId = AddGroundBox(80.0f);

        {
            DynamicMoverDef def = new DynamicMoverDef();
            def.position = startPosition;
            def.filter = new b3Filter { categoryBits = MoverBit, maskBits = AllBits & ~DebrisBit, groupIndex = 0 };
            def.platformMaterialId = m_platformMaterial;
            def.enableSensorEvents = true;
            m_mover.Create(m_worldId, in def);
        }

        // Stairs up to the bridge
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId stairsId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorOliveDrab;

            for (int i = 0; i < 10; ++i)
            {
                float halfHeight = 0.1f * (i + 1);
                b3Transform transform = T(V3(-6.0f, halfHeight, 3.3f + 0.6f * i), b3Quat_identity);
                b3BoxHull box = b3MakeTransformedBoxHull(1.5f, halfHeight, 0.3f, transform);
                b3CreateHullShape(stairsId, in shapeDef, in box._base);
            }
        }

        // Platforms next to the bridge
        b3BodyId* towerIds = stackalloc b3BodyId[2];
        for (int i = 0; i < 2; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(i == 0 ? -6.0f : 6.0f, 1.0f, 11.0f);
            towerIds[i] = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
            b3BoxHull box = b3MakeBoxHull(1.5f, 1.0f, 2.0f);
            b3CreateHullShape(towerIds[i], in shapeDef, in box._base);
        }

        // Suspension bridge
        {
            int plankCount = 18;
            float plankLength = 9.0f / plankCount;
            float xBase = -4.5f;
            float y = 1.95f;
            float z = 11.0f;

            b3ShapeDef plankShapeDef = b3DefaultShapeDef();
            plankShapeDef.density = 300.0f;
            plankShapeDef.baseMaterial.customColor = (uint)b3_colorBurlywood;
            b3BoxHull plank = b3MakeBoxHull(0.5f * plankLength - 0.01f, 0.05f, 0.75f);

            // The hinge is the local z-axis, across the bridge
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef.enableMotor = true;
            jointDef.maxMotorTorque = 50.0f;

            b3BodyId prevId = towerIds[0];
            for (int i = 0; i < plankCount; ++i)
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3_dynamicBody;
                bodyDef.position = V3(xBase + plankLength * (i + 0.5f), y, z);
                bodyDef.angularDamping = 0.5f;
                b3BodyId plankId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(plankId, in plankShapeDef, in plank._base);

                b3Pos pivot = V3(xBase + plankLength * i, y, z);
                jointDef._base.bodyIdA = prevId;
                jointDef._base.bodyIdB = plankId;
                jointDef._base.localFrameA.p = b3Body_GetLocalPoint(prevId, pivot);
                jointDef._base.localFrameB.p = b3Body_GetLocalPoint(plankId, pivot);
                b3CreateRevoluteJoint(m_worldId, in jointDef);

                prevId = plankId;
            }

            {
                b3Pos pivot = V3(xBase + plankLength * plankCount, y, z);
                jointDef._base.bodyIdA = prevId;
                jointDef._base.bodyIdB = towerIds[1];
                jointDef._base.localFrameA.p = b3Body_GetLocalPoint(prevId, pivot);
                jointDef._base.localFrameB.p = b3Body_GetLocalPoint(towerIds[1], pivot);
                b3CreateRevoluteJoint(m_worldId, in jointDef);
            }
        }

        // Ramp to bridge.
        AddRamp(V3(6.0f, 2.0f, 9.0f), V3(6.0f, 0.0f, 3.5f), 1.5f, b3_colorOliveDrab);

        // Wall
        AddRamp(V3(20.0f, 3.0f, -40.0f), V3(20.0f, -0.5f, -40.0f), 5.0f, b3_colorLightSteelBlue);

        // Ramp
        AddRamp(V3(35.0f, 3.0f, -46.0f), V3(35.0f, -0.5f, -39.5f), 5.0f, b3_colorLightSteelBlue);

        // Steep
        AddRamp(V3(50.0f, 3.0f, -42.5f), V3(50.0f, -0.5f, -39.5f), 5.0f, b3_colorLightSteelBlue);

        // Curb
        AddRamp(V3(65.0f, 0.25f, -40.0f), V3(65.0f, -0.5f, -40.0f), 5.0f, b3_colorLightSteelBlue);

        // Ledges
        for (int i = 0; i < 2; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(i == 0 ? 18.0f : 32.0f, 2.0f, 0.0f);
            b3BodyId ledgeId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorDarkSlateGray;
            b3BoxHull box = b3MakeBoxHull(2.0f, 2.0f, 2.0f);
            b3CreateHullShape(ledgeId, in shapeDef, in box._base);
        }

        // Moving platforms
        for (int i = 0; i < m_platformCount; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.position = GetPlatformPosition(i, 0.0f);
            m_platformIds[i] = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef platformShapeDef = b3DefaultShapeDef();
            platformShapeDef.filter.categoryBits = DynamicBit;
            platformShapeDef.baseMaterial.userMaterialId = m_platformMaterial;
            platformShapeDef.baseMaterial.customColor = (uint)b3_colorGoldenRod;
            b3BoxHull box = b3MakeBoxHull(1.5f, 0.1f, 1.5f);
            b3CreateHullShape(m_platformIds[i], in platformShapeDef, in box._base);
        }

        // Seesaw
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-14.0f, 0.4f, 0.0f);
            b3BodyId fulcrumId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
            b3BoxHull fulcrum = b3MakeBoxHull(0.25f, 0.4f, 0.75f);
            b3CreateHullShape(fulcrumId, in shapeDef, in fulcrum._base);

            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-14.0f, 0.9f, 0.0f);
            b3BodyId plankId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef plankShapeDef = b3DefaultShapeDef();
            plankShapeDef.filter.categoryBits = DynamicBit;
            plankShapeDef.density = 200.0f;
            plankShapeDef.baseMaterial.customColor = (uint)b3_colorBurlywood;
            b3BoxHull plank = b3MakeBoxHull(3.5f, 0.1f, 0.8f);
            b3CreateHullShape(plankId, in plankShapeDef, in plank._base);

            b3Pos pivot = V3(-14.0f, 0.8f, 0.0f);
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = fulcrumId;
            jointDef._base.bodyIdB = plankId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(fulcrumId, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(plankId, pivot);
            jointDef.enableLimit = true;
            jointDef.lowerAngle = -0.3f;
            jointDef.upperAngle = 0.3f;
            b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        // Large pyramid past the seesaw, standing in the yz plane
        {
            int baseCount = m_isDebug ? 20 : 100;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;

            b3ShapeDef boxShapeDef = b3DefaultShapeDef();
            boxShapeDef.filter.categoryBits = DynamicBit;
            boxShapeDef.density = 50.0f;

            float h = 0.25f;
            b3BoxHull box = b3MakeCubeHull(h);

            for (int i = 0; i < baseCount; ++i)
            {
                float y = (2.0f * i + 1.0f) * h;

                for (int j = i; j < baseCount; ++j)
                {
                    float z = (i + 1.0f) * h + 2.0f * (j - i) * h - h * baseCount;

                    bodyDef.position = V3(-50.0f, y, z);
                    b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                    b3CreateHullShape(bodyId, in boxShapeDef, in box._base);
                }
            }
        }

        // Door
        {
            b3Pos doorPosition = V3(-10.0f, 1.6f, -8.0f);
            float doorHalfWidth = 0.75f;
            float doorHalfHeight = 1.5f;

            // The door fits the frame tightly. The joint keeps the two from colliding.
            b3BodyDef frameDef = b3DefaultBodyDef();
            frameDef.position = doorPosition;
            b3BodyId frameId = b3CreateBody(m_worldId, in frameDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;

            float frameHalfWidth = 0.3f;
            float postBottom = -doorPosition.y;
            float postHalfHeight = 0.5f * (doorHalfHeight - postBottom);
            float postOffset = doorHalfWidth + frameHalfWidth;

            foreach (float side in s_doorSides)
            {
                b3Transform postTransform = T(V3(side * postOffset, postBottom + postHalfHeight, 0.0f), b3Quat_identity);
                b3BoxHull post = b3MakeTransformedBoxHull(frameHalfWidth, postHalfHeight, 0.2f, postTransform);
                b3CreateHullShape(frameId, in shapeDef, in post._base);
            }

            b3Transform transform = T(V3(0.0f, doorHalfHeight + frameHalfWidth, 0.0f), b3Quat_identity);
            b3BoxHull lintel = b3MakeTransformedBoxHull(postOffset + frameHalfWidth, frameHalfWidth, 0.2f, transform);
            b3CreateHullShape(frameId, in shapeDef, in lintel._base);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = doorPosition;
            bodyDef.gravityScale = 2.0f;
            b3BodyId doorId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef doorShapeDef = b3DefaultShapeDef();
            doorShapeDef.filter.categoryBits = DynamicBit;
            doorShapeDef.density = 100.0f;
            doorShapeDef.baseMaterial.customColor = (uint)b3_colorPeru;
            b3BoxHull box = b3MakeBoxHull(doorHalfWidth, doorHalfHeight, 0.1f);
            b3CreateHullShape(doorId, in doorShapeDef, in box._base);

            b3Quat axisQuat = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
            b3Vec3 offset = V3(-doorHalfWidth, 0.0f, 0.0f);

            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = frameId;
            jointDef._base.bodyIdB = doorId;
            jointDef._base.localFrameA = T(offset, axisQuat);
            jointDef._base.localFrameB = T(offset, axisQuat);
            jointDef.enableLimit = true;
            jointDef.lowerAngle = B3_DEG_TO_RAD * -90.0f;
            jointDef.upperAngle = B3_DEG_TO_RAD * 90.0f;
            jointDef.enableSpring = true;
            jointDef.hertz = 1.0f;
            jointDef.dampingRatio = 0.5f;
            jointDef._base.drawScale = 2.0f;
            b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        // Ball pit
        {
            b3ShapeDef sphereShapeDef = b3DefaultShapeDef();
            sphereShapeDef.density = 100.0f;
            sphereShapeDef.baseMaterial.friction = 0.2f;
            sphereShapeDef.baseMaterial.customColor = (uint)b3_colorLightSeaGreen;
            sphereShapeDef.filter.categoryBits = DynamicBit;
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.35f };

            b3WeldJointDef jointDef = b3DefaultWeldJointDef();
            jointDef.linearHertz = 0.5f;
            jointDef.linearDampingRatio = 0.2f;
            jointDef._base.bodyIdA = groundId;
            jointDef._base.collideConnected = true;

            int gridCount = 20;
            for (int i = 0; i < gridCount; ++i)
            {
                for (int j = 0; j < gridCount; ++j)
                {
                    b3Pos position = V3(-9.5f + 1.0f * i, 1.3f, 17.0f + 1.0f * j);

                    b3BodyDef bodyDef = b3DefaultBodyDef();
                    bodyDef.type = b3_dynamicBody;
                    bodyDef.position = position;
                    bodyDef.gravityScale = 0.0f;
                    b3BodyId sphereId = b3CreateBody(m_worldId, in bodyDef);
                    b3CreateSphereShape(sphereId, in sphereShapeDef, in sphere);

                    jointDef._base.bodyIdB = sphereId;
                    jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, position);
                    jointDef._base.localFrameB.p = b3Vec3_zero;
                    b3CreateWeldJoint(m_worldId, in jointDef);
                }
            }
        }

        // Pressure plate
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = m_plateCenter;
            b3BodyId plateId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef plateShapeDef = b3DefaultShapeDef();
            plateShapeDef.density = 20.0f;
            plateShapeDef.baseMaterial.customColor = (uint)b3_colorFireBrick;
            // Only allow the mover to press this.
            plateShapeDef.filter = new b3Filter { categoryBits = DynamicBit, maskBits = MoverBit, groupIndex = 0 };
            plateShapeDef.explosionScale = 0.0f;

            b3BoxHull plate = b3MakeBoxHull(1.5f, 0.1f, 1.5f);
            b3CreateHullShape(plateId, in plateShapeDef, in plate._base);

            // The motor force works like a preloaded spring. The plate holds its own weight but
            // sinks under the mover.
            float gravity = b3Length(b3World_GetGravity(m_worldId));
            float plateWeight = gravity * b3Body_GetMass(plateId);
            float moverWeight = m_mover.m_gravityScale * gravity * b3Body_GetMass(m_mover.GetBodyId());

            // The prismatic axis is the local x-axis, so turn it upright
            b3Quat upright = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.5f * B3_PI);

            b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = plateId;
            jointDef._base.localFrameA = T(b3Body_GetLocalPoint(groundId, m_plateCenter), upright);
            jointDef._base.localFrameB = T(b3Vec3_zero, upright);
            jointDef.enableLimit = true;
            jointDef.lowerTranslation = -m_plateTravel;
            jointDef.upperTranslation = 0.0f;
            jointDef.enableMotor = true;
            jointDef.motorSpeed = 0.5f;
            jointDef.maxMotorForce = plateWeight + 0.5f * moverWeight;
            m_plateJointId = b3CreatePrismaticJoint(m_worldId, in jointDef);
            m_plateArmed = true;
        }

        // Skittles
        if (m_isDebug == false)
        {
            b3ShapeDef boxShapeDef = b3DefaultShapeDef();

            // Debris doesn't collide with the mover or other debris.
            boxShapeDef.filter.categoryBits = DebrisBit;
            boxShapeDef.filter.maskBits = DebrisBit | ProjectileBit | DynamicBit | StaticBit;
            boxShapeDef.density = 100.0f;
            boxShapeDef.explosionScale = 0.05f;

            b3HexColor* colors = stackalloc b3HexColor[5]
            {
                b3_colorCrimson, b3_colorDarkOrange, b3_colorGold, b3_colorLimeGreen, b3_colorRebeccaPurple,
            };

            const int sides = 6;
            float radius = 0.1f;
            float halfHeight = 0.05f;
            float bulge = 1.3f;
            b3Vec3* points = stackalloc b3Vec3[3 * sides];
            for (int i = 0; i < sides; ++i)
            {
                b3CosSin cs = b3ComputeCosSin(2.0f * B3_PI * i / sides);
                b3Vec3 rim = V3(radius * cs.cosine, 0.0f, radius * cs.sine);
                points[3 * i + 0] = V3(rim.x, -halfHeight, rim.z);
                points[3 * i + 1] = V3(bulge * rim.x, 0.0f, bulge * rim.z);
                points[3 * i + 2] = V3(rim.x, halfHeight, rim.z);
            }

            b3HullData* skittle = b3CreateHull(in points[0], 3 * sides, 3 * sides);

            int gridCount = 32;
            int layerCount = 3;
            float spacing = 0.5f;
            float offset = -0.5f * spacing * (gridCount - 1);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.isAwake = false;

            for (int layer = 0; layer < layerCount; ++layer)
            {
                for (int i = 0; i < gridCount; ++i)
                {
                    for (int j = 0; j < gridCount; ++j)
                    {
                        bodyDef.position = V3(m_plateCenter.x + offset + spacing * i,
                                              8.0f + spacing * layer,
                                              m_plateCenter.z + offset + spacing * j);
                        b3BodyId boxId = b3CreateBody(m_worldId, in bodyDef);
                        boxShapeDef.baseMaterial.customColor = (uint)colors[(i + 3 * j) % 5];
                        b3CreateHullShape(boxId, in boxShapeDef, in *skittle);
                    }
                }
            }

            b3DestroyHull(skittle);
        }

        // Big sphere
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(6.0f, 1.0f, -6.0f);
            b3BodyId ballId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef ballShapeDef = b3DefaultShapeDef();
            ballShapeDef.filter.categoryBits = DynamicBit;
            ballShapeDef.density = 30.0f;
            ballShapeDef.baseMaterial.rollingResistance = 0.05f;
            ballShapeDef.baseMaterial.customColor = (uint)b3_colorTomato;
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 1.0f };
            b3CreateSphereShape(ballId, in ballShapeDef, in sphere);
        }

        // Sweeper
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = m_sweeperCenter;
            b3BodyId sweeperId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.filter.categoryBits = DynamicBit;
            shapeDef.baseMaterial.customColor = (uint)b3_colorCrimson;

            b3BoxHull post = b3MakeTransformedBoxHull(0.3f, 0.6f, 0.3f, T(V3(0.0f, 0.6f, 0.0f), b3Quat_identity));
            b3CreateHullShape(sweeperId, in shapeDef, in post._base);

            b3BoxHull armX = b3MakeTransformedBoxHull(5.0f, 0.25f, 0.1f, T(V3(0.0f, 1.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(sweeperId, in shapeDef, in armX._base);

            b3BoxHull armZ = b3MakeTransformedBoxHull(0.1f, 0.25f, 5.0f, T(V3(0.0f, 1.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(sweeperId, in shapeDef, in armZ._base);

            b3Quat upright = b3MakeQuatFromAxisAngle(b3Vec3_axisX, -0.5f * B3_PI);

            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = sweeperId;
            jointDef._base.localFrameA = T(b3Body_GetLocalPoint(groundId, m_sweeperCenter), upright);
            jointDef._base.localFrameB = T(b3Vec3_zero, upright);
            jointDef.enableMotor = true;
            jointDef.motorSpeed = 1.0f;
            jointDef.maxMotorTorque = 3000.0f;

            b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        // Jump puzzle
        for (int i = 0; i < m_pillarCount; ++i)
        {
            b3Pos top = GetPillarTop(i);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(top.x, 0.0f, top.z);
            b3BodyId pillarId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.customColor = (uint)b3_colorMediumPurple;
            b3HullData* pillar = b3CreateCylinder((float)top.y, 0.75f, 0.0f, 12);
            b3CreateHullShape(pillarId, in shapeDef, in *pillar);
            b3DestroyHull(pillar);
        }

        SpawnGems();

        m_camera.m_thirdPerson = true;
        sapp_lock_mouse(true);

        m_jumpReleased = true;
        m_drawProbes = true;
        m_useBox = false;

        for (int i = 0; i < m_ballCapacity; ++i)
        {
            m_ballIds[i] = b3_nullBodyId;
        }

        m_ballIndex = 0;
        m_ballSpeed = 50.0f;
        m_aiming = false;
        m_aimBlend = 0.0f;
        m_shootRequested = false;

        // Flat ended so the muzzle sits at the front face
        float launcherLength = m_launcherBack + m_launcherFront + m_launcherRadius;
        m_launcherHull = b3CreateCylinder(launcherLength, m_launcherRadius, -m_launcherBack, 5);
        m_launcherMesh = FindOrAddHull(in *m_launcherHull);
        m_time = 0.0f;
    }

    public override void Dispose()
    {
        ReleaseMeshReference(m_launcherMesh);
        b3DestroyHull(m_launcherHull);
        m_launcherHull = null;

        m_camera.m_thirdPerson = false;
        sapp_lock_mouse(false);

        base.Dispose();
    }

    public void AddRamp(b3Vec3 high, b3Vec3 low, float halfWidth, b3HexColor color)
    {
        b3Vec3 axis = b3Sub(high, low);
        float length = b3Length(axis);
        axis = b3MulSV(1.0f / length, axis);

        b3Quat rotation = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, axis);
        b3Vec3 normal = b3RotateVector(rotation, b3Vec3_axisY);

        float halfThickness = 0.1f;
        b3Vec3 center = b3MulAdd(b3Lerp(low, high, 0.5f), -halfThickness, normal);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId rampId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.customColor = (uint)color;
        b3BoxHull box = b3MakeTransformedBoxHull(halfWidth, halfThickness, 0.5f * length, T(center, rotation));
        b3CreateHullShape(rampId, in shapeDef, in box._base);
    }

    public b3Pos GetPlatformPosition(int index, float time)
    {
        if (index == 0)
        {
            // Vertical
            float y = 1.95f - 1.95f * MathF.Cos(0.6f * time);
            return V3(14.0f, y, 0.0f);
        }

        // Horizontal
        float x = 25.0f - 3.5f * MathF.Cos(0.5f * time);
        return V3(x, 3.9f, 0.0f);
    }

    public b3Pos GetPillarTop(int index)
    {
        return V3(-20.0f, 0.5f + 0.6f * index, -3.0f - 5.0f * index);
    }

    public void SpawnGems()
    {
        b3Pos* positions = stackalloc b3Pos[m_gemCount]
        {
            V3(0.0f, 1.2f, 5.0f),   V3(-6.0f, 2.2f, 6.0f),   V3(-6.0f, 3.2f, 11.0f),
            V3(0.0f, 3.2f, 11.0f),  V3(6.0f, 3.2f, 11.0f),   V3(6.0f, 2.2f, 6.0f),
            V3(18.0f, 5.2f, 0.0f),  V3(25.0f, 5.2f, 0.0f),   V3(32.0f, 5.2f, 0.0f),
            V3(-17.0f, 2.2f, 0.0f), V3(-10.0f, 4.4f, -8.0f), V3(6.0f, 1.2f, -9.5f),
            V3(3.0f, 1.2f, -16.0f), V3(-3.0f, 1.2f, -16.0f), V3(0.0f, 1.2f, -19.0f),
            V3(0.0f, 1.2f, -13.0f), V3(-20.0f, 0.0f, 0.0f),
        };

        positions[m_gemCount - 1] = GetPillarTop(m_pillarCount - 1);
        positions[m_gemCount - 1].y += 1.2f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.isSensor = true;
        shapeDef.enableSensorEvents = true;
        shapeDef.filter = new b3Filter { categoryBits = GemBit, maskBits = MoverBit, groupIndex = 0 };
        shapeDef.baseMaterial.customColor = (uint)b3_colorGold;

        b3Quat tilt = b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, 0.0f, -1.0f)), 0.9553f);
        b3BoxHull gem = b3MakeTransformedBoxHull(0.2f, 0.2f, 0.2f, T(b3Vec3_zero, tilt));

        for (int i = 0; i < m_gemCount; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.position = positions[i];
            bodyDef.angularVelocity = V3(0.0f, 2.0f, 0.0f);
            m_gemIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_gemIds[i], in shapeDef, in gem._base);
        }
    }

    public void UpdatePressurePlate()
    {
        float translation = b3PrismaticJoint_GetTranslation(m_plateJointId);

        if (m_plateArmed && translation < -m_plateTravel + 0.01f)
        {
            b3ExplosionDef def = b3DefaultExplosionDef();
            def.position = b3OffsetPos(m_plateCenter, V3(0.0f, -0.1f, 0.0f));
            def.radius = 10.0f;
            def.falloff = 10.0f;
            def.impulsePerArea = 3000.0f;
            b3World_Explode(m_worldId, in def);

            m_mover.Launch();
            m_plateArmed = false;
        }
        else if (m_plateArmed == false && translation > -0.01f)
        {
            m_plateArmed = true;
        }
    }

    public void CollectGems()
    {
        b3SensorEvents events = b3World_GetSensorEvents(m_worldId);
        for (int i = 0; i < events.beginCount; ++i)
        {
            b3SensorBeginTouchEvent* @event = events.beginEvents + i;
            if (b3Shape_IsValid(@event->visitorShapeId) == false || b3Shape_IsValid(@event->sensorShapeId) == false)
            {
                continue;
            }

            b3BodyId visitorId = b3Shape_GetBody(@event->visitorShapeId);
            if (B3_ID_EQUALS(visitorId, m_mover.GetBodyId()) == false)
            {
                continue;
            }

            b3BodyId gemId = b3Shape_GetBody(@event->sensorShapeId);
            for (int k = 0; k < m_gemCount; ++k)
            {
                ref b3BodyId id = ref m_gemIds[k];
                if (B3_ID_EQUALS(id, gemId))
                {
                    b3DestroyBody(id);
                    id = b3_nullBodyId;
                    break;
                }
            }
        }
    }

    public void SwapMoverShape()
    {
        b3BodyId bodyId = m_mover.GetBodyId();

        b3ShapeId shapeId;
        b3Body_GetShapes(bodyId, &shapeId, 1);
        float density = b3Shape_GetDensity(shapeId);
        b3DestroyShape(shapeId, false);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = 0.0f;
        shapeDef.filter = new b3Filter { categoryBits = MoverBit, maskBits = AllBits, groupIndex = 0 };
        shapeDef.enableSensorEvents = true;

        b3Capsule capsule = m_mover.m_capsule;
        if (m_useBox)
        {
            float r = capsule.radius;
            float hy = 0.5f * b3Length(capsule.center2 - capsule.center1) + r;
            b3Vec3 c = b3Lerp(capsule.center1, capsule.center2, 0.5f);
            b3BoxHull box = b3MakeOffsetBoxHull(r, hy, r, c);
            shapeDef.density = density;
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }
        else
        {
            shapeDef.density = density;
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
        }
    }

    public struct Aim
    {
        public b3Pos shoulder;
        public b3Pos muzzle;
        public b3Vec3 direction;
        public b3Vec3 right;
        public b3Vec3 velocity;
    }

    public Aim ComputeAim()
    {
        b3Capsule capsule = m_mover.m_capsule;

        b3Vec3 right = m_camera.GetRight();
        right.y = 0.0f;
        right = b3Normalize(right);

        Aim aim = default;
        aim.right = right;

        b3Vec3 shoulderOffset = capsule.center2 + (capsule.radius + m_launcherRadius) * right;
        aim.shoulder = b3Body_GetPosition(m_mover.GetBodyId()) + shoulderOffset;
        aim.direction = -m_camera.GetForward();
        aim.muzzle = aim.shoulder + (m_launcherFront + m_launcherRadius) * aim.direction;
        aim.velocity = m_ballSpeed * aim.direction;

        return aim;
    }

    public void ShootBall(in Aim aim, float leadTime)
    {
        ref b3BodyId ballId = ref m_ballIds[m_ballIndex];
        if (b3Body_IsValid(ballId))
        {
            b3DestroyBody(ballId);
        }

        // Back up the spawn point so we see it drawn at the muzzle.
        float backDistance = b3MinFloat(m_ballSpeed * leadTime, m_launcherFront + m_launcherRadius);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = aim.muzzle - backDistance * aim.direction;
        bodyDef.linearVelocity = aim.velocity;

        // This is good use case for the bullet setting because this is a fast projectile.
        bodyDef.isBullet = true;
        bodyDef.name = "ball";
        ballId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 4000.0f;
        shapeDef.baseMaterial.friction = 0.2f;
        shapeDef.baseMaterial.restitution = 0.5f;
        shapeDef.baseMaterial.rollingResistance = 0.1f;
        shapeDef.baseMaterial.customColor = (uint)b3_colorOrangeRed;
        shapeDef.filter = new b3Filter { categoryBits = ProjectileBit, maskBits = AllBits & ~MoverBit, groupIndex = 0 };
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_ballRadius };
        b3CreateSphereShape(ballId, in shapeDef, in sphere);

        m_ballIndex = (m_ballIndex + 1) % m_ballCapacity;
    }

    public void DrawWeapon(in Aim aim)
    {
        // The cylinder axis is local y. Roll with the camera to keep it steady.
        b3Matrix3 basis = M3(aim.right, aim.direction, b3Cross(aim.right, aim.direction));
        b3WorldTransform launcherTransform = T(aim.shoulder, b3MakeQuatFromMatrix(in basis));
        b3Transform relative = b3ToRelativeTransform(launcherTransform, GetDrawOrigin());
        AppendMesh(m_launcherMesh, relative, b3Vec3_one, MakeColor(b3_colorDimGray), 0.6f, 0.35f,
                   MESH_MATERIAL_MODE_SOLID, 0.0f, TRANSPARENT_SHADOW_FULL);
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (m_camera.m_thirdPerson)
        {
            if (button == 1)
            {
                m_aiming = true;
            }
            else if (button == 0 && m_aiming)
            {
                m_shootRequested = true;
            }

            return;
        }

        base.MouseDown(p, button, modifiers);
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        if (button == 1)
        {
            m_aiming = false;
        }

        base.MouseUp(p, button);
    }

    // Pull the boom in when the view to the mover is blocked
    public void FollowMover(b3Pos position)
    {
        if (m_camera.m_thirdPerson == false)
        {
            m_aiming = false;
            m_aimBlend = 0.0f;
            SetBodyAlpha(b3_nullBodyId, 1.0f);
            return;
        }

        // Frame time so the blend still runs while paused (C: ImGui::GetIO().DeltaTime)
        float blendTime = 0.2f;
        float blendStep = (float)sapp_frame_duration() / blendTime;
        m_aimBlend = b3ClampFloat(m_aimBlend + (m_aiming ? blendStep : -blendStep), 0.0f, 1.0f);
        float blend = m_aimBlend * m_aimBlend * (3.0f - 2.0f * m_aimBlend);

        // The zoomed camera sits right behind the mover, so fade it to see past
        SetBodyAlpha(m_mover.GetBodyId(), 1.0f - 0.7f * blend);

        // The wheel zoom stays in the camera radius, aiming only overrides it for this frame
        float savedRadius = m_camera.m_radius;
        float aimRadius = b3MinFloat(savedRadius, 0.8f);
        m_camera.m_radius = savedRadius + blend * (aimRadius - savedRadius);

        m_camera.m_pivot = position;
        m_camera.UpdateTransform();

        // Over the shoulder so the mover and launcher sit low and left of the crosshair
        if (blend > 0.0f)
        {
            b3Vec3 shoulder = 0.75f * b3Vec3_axisY + 0.6f * m_camera.GetRight();
            m_camera.m_pivot = position + blend * shoulder;
            m_camera.UpdateTransform();
        }

        b3Vec3 translation = b3SubPos(m_camera.m_worldEye, position);
        float distance = b3Length(translation);
        if (distance > 0.01f)
        {
            b3QueryFilter filter = new b3QueryFilter { categoryBits = StaticBit, maskBits = StaticBit, id = 0, name = "camera" };
            b3RayResult result = b3World_CastRayClosest(m_worldId, position, translation, filter);
            if (result.hit)
            {
                m_camera.m_radius = b3MaxFloat(0.1f, result.fraction * distance - 0.15f);
                m_camera.UpdateTransform();
            }
        }

        m_camera.m_radius = savedRadius;
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }

        // Align movement for video
        if (key == KEY_K && action == ACTION_PRESS)
        {
            float quarterTurn = 0.5f * B3_PI;
            m_camera.m_yaw = quarterTurn * MathF.Round(m_camera.m_yaw / quarterTurn, MidpointRounding.AwayFromZero);
            m_camera.m_pitch = 15.0f * B3_DEG_TO_RAD;

            b3BodyId bodyId = m_mover.GetBodyId();
            b3Pos position = b3Body_GetPosition(bodyId);
            position.x = MathF.Round(position.x, MidpointRounding.AwayFromZero);
            position.z = MathF.Round(position.z, MidpointRounding.AwayFromZero);
            b3Body_SetTransform(bodyId, position, b3Body_GetRotation(bodyId));
            b3Body_SetLinearVelocity(bodyId, b3Vec3_zero);
        }
    }

    public override bool DrawControls()
    {
        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }

        UI.Checkbox("Skirt Pogo", ref m_mover.m_enableSkirtPogo);
        UI.Checkbox("Draw Probes", ref m_drawProbes);

        if (UI.Checkbox("Box Mover", ref m_useBox))
        {
            SwapMoverShape();
        }

        UI.Separator();

        UI.SliderFloat("Jump Speed", ref m_mover.m_jumpSpeed, 0.0f, 20.0f, "%.1f");
        UI.SliderFloat("Max Speed", ref m_mover.m_maxSpeed, 0.0f, 20.0f, "%.0f");
        UI.SliderFloat("Accelerate", ref m_mover.m_accelerate, 0.0f, 100.0f, "%.0f");
        UI.SliderFloat("Friction", ref m_mover.m_friction, 0.0f, 20.0f, "%.1f");
        UI.SliderFloat("Air Steer", ref m_mover.m_airSteer, 0.0f, 1.0f, "%.2f");

        float gravityScale = m_mover.m_gravityScale;
        if (UI.SliderFloat("Gravity Scale", ref gravityScale, 0.0f, 4.0f, "%.1f"))
        {
            m_mover.SetGravityScale(gravityScale);
        }

        UI.SliderFloat("Pogo Hertz", ref m_mover.m_pogoHertz, 0.0f, 30.0f, "%.0f");
        UI.SliderFloat("Pogo Damping", ref m_mover.m_pogoDampingRatio, 0.0f, 4.0f, "%.1f");
        UI.SliderFloat("Ground Force", ref m_mover.m_maxGroundForce, 0.0f, 20000.0f, "%.0f");

        UI.Separator();

        UI.SliderFloat("Ball Speed", ref m_ballSpeed, 10.0f, 200.0f, "%.0f");

        return true;
    }

    public override void Step()
    {
        bool pause = m_context.pause && m_context.singleStep == 0;
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;

        if (pause == false && timeStep > 0.0f)
        {
            m_time += timeStep;

            for (int i = 0; i < m_platformCount; ++i)
            {
                b3WorldTransform target = T(GetPlatformPosition(i, m_time), b3Quat_identity);
                b3Body_SetTargetTransform(m_platformIds[i], target, timeStep, true);
            }

            MoverInput input = GetMoverInput();

            // Jumping again needs a fresh press
            if (input.jump)
            {
                if (m_jumpReleased && m_mover.Jump())
                {
                    m_jumpReleased = false;
                }
            }
            else
            {
                m_jumpReleased = true;
            }

            float speedScale = 1.0f;
            if (input.walk || m_aiming)
            {
                speedScale = 0.25f;
            }
            else if (input.sprint)
            {
                speedScale = 1.5f;
            }
            m_mover.Update(timeStep, input.forward, input.right, input.throttle, speedScale);
        }

        // The base step draws the world, so the camera has to be placed before it. Otherwise the
        // world renders from the previous eye and the overlay from the new one.
        FollowMover(b3Body_GetPosition(m_mover.GetBodyId()));

        // Shoot before the step so the ball is in the world when it is drawn
        if (m_aiming && m_shootRequested)
        {
            float leadTime = pause == false ? timeStep : 0.0f;
            ShootBall(ComputeAim(), leadTime);
        }

        m_shootRequested = false;

        base.Step();

        if (m_didStep)
        {
            CollectGems();
            UpdatePressurePlate();
        }

        if (m_drawProbes)
        {
            m_mover.Draw();
        }

        if (m_aiming)
        {
            Aim aim = ComputeAim();
            DrawWeapon(in aim);
        }

        DrawTextLine("WASD = move, Space = jump, Shift = sprint, Ctrl = walk");
        DrawTextLine("T = camera, RMB = aim, LMB = shoot");

        float normalY = m_mover.m_castResult.hit ? m_mover.m_castResult.normal.y : 0.0f;
        DrawTextLine("on ground %d, walkable %d, normal y %.2f", m_mover.m_onGround ? 1 : 0,
                     m_mover.m_walkable ? 1 : 0, normalY);
        DrawTextLine("pogo length %.2f / %.2f", m_mover.m_pogoLength, m_mover.m_pogoRestLength);

        DrawTextLine("time sliding %.2f", m_mover.m_timeSliding);
    }

    public const ulong StaticBit = 0x1;
    public const ulong MoverBit = 0x2;
    public const ulong GemBit = 0x4;
    public const ulong DynamicBit = 0x10;
    public const ulong ProjectileBit = 0x20;
    public const ulong DebrisBit = 0x40;
    public const ulong AllBits = ~0ul;

    public const int m_ballCapacity = 50;

    public const float m_launcherRadius = 0.03f;
    public const float m_launcherBack = 0.05f;
    public const float m_launcherFront = 0.55f;
    public const float m_ballRadius = 0.1f;

    public const ulong m_platformMaterial = 7;
    public const int m_platformCount = 2;
    public const int m_pillarCount = 6;
    public const int m_gemCount = 17;
    public static readonly b3Pos m_sweeperCenter = V3(0.0f, 0.0f, -16.0f);
    public static readonly b3Pos m_plateCenter = V3(0.0f, 0.05f, 26.5f);
    public const float m_plateTravel = 0.1f;

    static readonly float[] s_doorSides = { -1.0f, 1.0f };

    public DynamicMover m_mover = new DynamicMover();
    public b3JointId m_plateJointId;
    public bool m_plateArmed;
    public b3BodyId[] m_platformIds = new b3BodyId[m_platformCount];
    public b3BodyId[] m_gemIds = new b3BodyId[m_gemCount];
    public float m_time;
    public bool m_jumpReleased;
    public bool m_drawProbes;
    public bool m_useBox;

    public b3BodyId[] m_ballIds = new b3BodyId[m_ballCapacity];
    public int m_ballIndex;
    public float m_ballSpeed;
    public bool m_aiming;
    public float m_aimBlend;
    public bool m_shootRequested;
    public b3HullData* m_launcherHull;
    public MeshHandle m_launcherMesh;
}

// C: b3ShapeId ignoreShapes[16]
[InlineArray(16)]
public struct ShapeIdArray16
{
    b3ShapeId m_element0;
}

public struct ClosestShapeCastContext
{
    public ShapeIdArray16 ignoreShapes;
    public int ignoreCount;
    public float closestFraction;
    public b3Vec3 closestNormal;
    public b3Pos closestPoint;
    public b3ShapeId closestShape;
    public bool hit;
    public bool startedSolid;
}

public static unsafe class SampleCharacterCallbacks
{
    [UnmanagedCallersOnly]
#if WEB
    public static float ClosestShapeCastCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong userMaterialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float ClosestShapeCastCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction,
                                                 ulong userMaterialId, int triangleIndex, int childIndex, void* context)
    {
#endif
        ClosestShapeCastContext* ctx = (ClosestShapeCastContext*)context;

        for (int i = 0; i < ctx->ignoreCount; ++i)
        {
            if (B3_ID_EQUALS(shapeId, ctx->ignoreShapes[i]))
            {
                return -1.0f;
            }
        }

        if (fraction == 0.0f)
        {
            ctx->startedSolid = true;
            return -1.0f;
        }

        if (fraction < ctx->closestFraction)
        {
            ctx->closestFraction = fraction;
            ctx->closestNormal = normal;
            ctx->closestPoint = point;
            ctx->closestShape = shapeId;
            ctx->hit = true;
        }

        return ctx->closestFraction;
    }
}

// --- Trace result matching s&box's SceneTraceResult ---

public struct TraceResult
{
    public b3Pos endPosition;
    public b3Vec3 normal;
    public b3Pos hitPoint;
    public float fraction;
    public bool hit;
    public bool startedSolid;
}

// --- RigidbodyCharacter ---

public unsafe class RigidbodyCharacter
{
    // s&box unit conversion: 1 unit = 1 inch = 0.0254m (40 units per meter)
    public const float SRC = 0.0254f;

    // Tuning — s&box defaults (converted to meters)
    public const float m_walkSpeed = 230.0f * SRC;
    public const float m_runSpeed = 350.0f * SRC;
    public const float m_jumpSpeed = 300.0f * SRC;
    public const float m_maxSlopeAngle = 45.0f;
    public const float m_characterGravity = 15.0f;
    public const float m_characterMass = 500.0f;
    public const float m_jumpCooldownTime = 0.2f;

    // s&box PlayerController parameters
    public const float m_stepUpHeight = 18.0f * SRC;
    public const float m_stepDownHeight = 18.0f * SRC;
    public const float m_skin = 0.095f * SRC;
    public const float m_brakePower = 0.2f;
    public const float m_surfaceFriction = 0.6f;
    public const float m_airFriction = 0.1f;

    // Character dimensions (radius=16, height=72 in s&box units)
    public const float m_bodyRadius = 16.0f * SRC;
    public const float m_totalHeight = 72.0f * SRC;
    public const float m_feetHeight = m_totalHeight * 0.5f;

    // Physics handles
    public b3BodyId m_bodyId;
    public b3ShapeId m_bodyCapsuleId;
    public b3ShapeId m_feetBoxId;

    // All shapes on this body (for ignore list in traces)
    public b3ShapeId[] m_ownShapes = new b3ShapeId[4];
    public int m_ownShapeCount;

    // State
    public b3Vec3 m_groundNormal;
    public b3Vec3 m_groundVelocity;
    public float m_jumpCooldown;
    public bool m_onGround;
    public bool m_sprint;

    // Step-up state: position to restore after physics step
    public bool m_didStep;
    public b3Pos m_stepPosition;

    // Debug readouts
    public b3Vec3 m_lastWishVelocity;
    public b3Pos m_massCenterWorld;

    public Sample? m_sample;

    public void Initialize(Sample sample, b3Pos position)
    {
        m_sample = sample;
        m_onGround = false;
        m_sprint = false;
        m_jumpCooldown = 0.0f;
        m_groundNormal = b3Vec3_axisY;
        m_groundVelocity = b3Vec3_zero;
        m_lastWishVelocity = b3Vec3_zero;
        m_didStep = false;
        m_stepPosition = b3Pos_zero;

        // Create dynamic body with all rotation locked
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = position;
        m_massCenterWorld = bodyDef.position;
        bodyDef.fixedRotation = true;
        bodyDef.enableSleep = false;
        bodyDef.enableContactRecycling = false;
        bodyDef.name = "character";

        bodyDef.gravityScale = m_characterGravity / 10.0f;

        m_bodyId = b3CreateBody(sample.m_worldId, in bodyDef);

        // --- Feet box (lower half): dynamic friction for braking/sliding ---
        // s&box BodyBox: half-extent = BodyRadius * 0.5 (box width = BodyRadius)
        {
            float halfExtX = m_bodyRadius * 0.5f;
            float halfExtY = m_feetHeight * 0.5f;
            float halfExtZ = m_bodyRadius * 0.5f;

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.friction = 0.0f;
            shapeDef.baseMaterial.restitution = 0.0f;
            shapeDef.baseMaterial.customColor = (uint)b3_colorLimeGreen;

            float feetVolume = 8.0f * halfExtX * halfExtY * halfExtZ;
            shapeDef.density = (m_characterMass * 0.4f) / feetVolume;

            b3Transform feetTransform = T(V3(0.0f, -m_totalHeight * 0.5f + halfExtY, 0.0f), b3Quat_identity);
            b3BoxHull feetBox = b3MakeTransformedBoxHull(halfExtX, halfExtY, halfExtZ, feetTransform);
            m_feetBoxId = b3CreateHullShape(m_bodyId, in shapeDef, in feetBox._base);
        }

        // --- Body capsule (upper half): zero friction so we slide on walls ---
        {
            float capsuleRadius = m_bodyRadius * 0.707f;
            float capsuleBottom = -m_totalHeight * 0.5f + m_feetHeight * 0.5f + capsuleRadius;
            float capsuleTop = m_totalHeight * 0.5f - capsuleRadius;

            if (capsuleTop > capsuleBottom)
            {
                b3Capsule capsule = new b3Capsule
                {
                    center1 = V3(0.0f, capsuleBottom, 0.0f),
                    center2 = V3(0.0f, capsuleTop, 0.0f),
                    radius = capsuleRadius,
                };

                b3ShapeDef shapeDef = b3DefaultShapeDef();
                shapeDef.baseMaterial.friction = 0.0f;
                shapeDef.baseMaterial.restitution = 0.0f;
                shapeDef.baseMaterial.customColor = (uint)b3_colorCornflowerBlue;

                float h = capsuleTop - capsuleBottom;
                float r = capsuleRadius;
                float capsuleVolume = B3_PI * r * r * (h + 4.0f * r / 3.0f);
                shapeDef.density = (m_characterMass * 0.6f) / capsuleVolume;

                m_bodyCapsuleId = b3CreateCapsuleShape(m_bodyId, in shapeDef, in capsule);
            }
        }

        // Cache own shapes for ignore list
        fixed (b3ShapeId* ownShapes = m_ownShapes)
        {
            m_ownShapeCount = b3Body_GetShapes(m_bodyId, ownShapes, 4);
        }

        UpdateMassCenter(0.0f);
    }

    // --- TraceBody: box shape cast matching s&box's TraceBody ---
    // Casts a box from `from` to `to` with given radius and height scale.
    public TraceResult TraceBody(b3Pos from, b3Pos to, float radiusScale = 1.0f, float heightScale = 1.0f)
    {
        TraceResult result = default;
        result.endPosition = to;
        result.normal = b3Vec3_axisY;
        result.hitPoint = to;
        result.fraction = 1.0f;
        result.hit = false;
        result.startedSolid = false;

        b3Vec3 translation = to - from;
        float translationLen = b3Length(translation);
        if (translationLen < 1e-6f)
        {
            return result;
        }

        // Build box half extents matching s&box's BodyBox
        float halfW = m_bodyRadius * 0.5f * radiusScale;
        float halfH = m_totalHeight * heightScale * 0.5f;
        float halfD = m_bodyRadius * 0.5f * radiusScale;

        // 8 corners of the box centered at `from`, with box bottom at from.y
        // s&box BodyBox: min=(−r*0.5*s, −r*0.5*s, 0), max=(r*0.5*s, r*0.5*s, height*hScale)
        // In box3d Y is up, so min.y=0 (feet), max.y=height*hScale (top)
        float boxMinY = 0.0f;
        float boxMaxY = m_totalHeight * heightScale;
        float boxCenterY = (boxMinY + boxMaxY) * 0.5f;

        b3Vec3* points = stackalloc b3Vec3[8];
        for (int i = 0; i < 8; ++i)
        {
            float sx = (i & 1) != 0 ? halfW : -halfW;
            float sy = (i & 2) != 0 ? halfH : -halfH;
            float sz = (i & 4) != 0 ? halfD : -halfD;
            points[i] = V3(sx, boxCenterY + sy, sz);
        }

        b3ShapeProxy proxy;
        proxy.points = points;
        proxy.count = 8;
        proxy.radius = 0.0f;

        ClosestShapeCastContext ctx = default;
        for (int i = 0; i < m_ownShapeCount; ++i)
        {
            ctx.ignoreShapes[i] = m_ownShapes[i];
        }
        ctx.ignoreCount = m_ownShapeCount;
        ctx.closestFraction = 1.0f;
        ctx.hit = false;
        ctx.startedSolid = false;
        ctx.closestShape = b3_nullShapeId;

        b3QueryFilter filter = b3DefaultQueryFilter();
        b3World_CastShape(m_sample!.m_worldId, from, in proxy, translation, filter,
#if WEB
                          (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Pos*, b3Vec3*, float, ulong, int, int, void*, float>)
                              &SampleCharacterCallbacks.ClosestShapeCastCallback,
#else
                          (IntPtr)(delegate* unmanaged<b3ShapeId, b3Pos, b3Vec3, float, ulong, int, int, void*, float>)
                              &SampleCharacterCallbacks.ClosestShapeCastCallback,
#endif
                          &ctx);

        result.startedSolid = ctx.startedSolid;
        if (ctx.hit)
        {
            result.hit = true;
            result.fraction = ctx.closestFraction;
            result.normal = ctx.closestNormal;
            result.hitPoint = ctx.closestPoint;
            result.endPosition = from + ctx.closestFraction * translation;
        }

        return result;
    }

    public bool IsStandableSurface(b3Vec3 normal)
    {
        float maxSlopeCos = MathF.Cos(m_maxSlopeAngle * B3_PI / 180.0f);
        return b3Dot(normal, b3Vec3_axisY) >= maxSlopeCos;
    }

    // Get feet position from body center position
    public b3Pos GetFeetPosition()
    {
        b3Pos pos = b3Body_GetPosition(m_bodyId);
        return V3(pos.x, pos.y - m_totalHeight * 0.5f, pos.z);
    }

    // --- CategorizeGround: s&box-style box cast with radius shrinking ---
    public void CategorizeGround()
    {
        b3Pos feet = GetFeetPosition();

        // s&box: from = WorldPosition + Up*4, to = WorldPosition + Down*2 (Source units)
        b3Pos from = V3(feet.x, feet.y + 4.0f * SRC, feet.z);
        b3Pos to = V3(feet.x, feet.y - 2.0f * SRC, feet.z);

        float radiusScale = 1.0f;
        TraceResult tr = TraceBody(from, to, radiusScale, 0.5f);

        // Shrink radius if started solid or hit non-standable surface
        while (tr.startedSolid || (tr.hit && !IsStandableSurface(tr.normal)))
        {
            radiusScale -= 0.1f;
            if (radiusScale < 0.7f)
            {
                UpdateGround(false, b3Vec3_axisY);
                DrawLine(from, to, MakeColor(b3_colorRed));
                return;
            }
            tr = TraceBody(from, to, radiusScale, 0.5f);
        }

        if (!tr.startedSolid && tr.hit && IsStandableSurface(tr.normal) && m_jumpCooldown <= 0.0f)
        {
            UpdateGround(true, tr.normal);
            DrawLine(from, tr.hitPoint, MakeColor(b3_colorGreen));
            DrawPoint(tr.hitPoint, 5.0f, MakeColor(b3_colorGreen));
        }
        else
        {
            UpdateGround(false, b3Vec3_axisY);
            DrawLine(from, to, MakeColor(b3_colorGray));
        }
    }

    public void UpdateGround(bool onGround, b3Vec3 normal)
    {
        m_onGround = onGround;
        m_groundNormal = normal;
        if (!onGround)
        {
            m_groundVelocity = b3Vec3_zero;
        }
    }

    // --- Reground / StickToGround: snap character to surface when on ground ---
    public void Reground(float stepSize)
    {
        if (!m_onGround)
        {
            return;
        }

        b3Pos pos = b3Body_GetPosition(m_bodyId);

        b3Pos from = V3(pos.x, pos.y + 0.05f, pos.z);
        b3Pos to = V3(pos.x, pos.y - stepSize, pos.z);

        float radiusScale = 1.0f;
        TraceResult tr = TraceBody(from, to, radiusScale, 0.5f);

        while (tr.startedSolid)
        {
            radiusScale -= 0.1f;
            if (radiusScale < 0.7f)
            {
                return;
            }
            tr = TraceBody(from, to, radiusScale, 0.5f);
        }

        if (tr.hit)
        {
            b3Pos targetPos = V3(tr.endPosition.x, tr.endPosition.y + 0.01f, tr.endPosition.z);
            float deltaY = targetPos.y - pos.y;

            b3Quat rot = b3Body_GetRotation(m_bodyId);
            b3Body_SetTransform(m_bodyId, targetPos, rot);

            // If we moved upward, kill vertical velocity to prevent bouncing
            if (deltaY > 0.01f)
            {
                b3Vec3 vel = b3Body_GetLinearVelocity(m_bodyId);
                vel.y = 0.0f;
                b3Body_SetLinearVelocity(m_bodyId, vel);
            }

            DrawLine(from, tr.endPosition, MakeColor(b3_colorCyan));
        }
    }

    // --- TryStep: 4-phase trace-based step-up algorithm ---
    // Returns true if a step was taken and m_stepPosition was set.
    public bool TryStep(float maxStepHeight)
    {
        b3Pos pos = b3Body_GetPosition(m_bodyId);
        b3Vec3 vel = b3Body_GetLinearVelocity(m_bodyId);

        // Only step when on ground and moving
        if (!m_onGround)
        {
            return false;
        }

        // Horizontal velocity direction
        b3Vec3 hVel = V3(vel.x, 0.0f, vel.z);
        float hSpeed = b3Length(hVel);
        if (hSpeed < 0.01f)
        {
            return false;
        }
        b3Vec3 moveDir = V3(hVel.x / hSpeed, 0.0f, hVel.z / hSpeed);

        // Phase 1 — FORWARD: trace body forward in velocity direction
        // Start slightly behind (offset by skin)
        float forwardDist = hSpeed * (1.0f / 60.0f) + m_bodyRadius; // one frame of movement + radius
        b3Pos forwardFrom = pos - m_skin * moveDir;
        b3Pos forwardTo = pos + forwardDist * moveDir;

        float radiusScale = 1.0f;
        TraceResult trForward = TraceBody(forwardFrom, forwardTo, radiusScale);

        while (trForward.startedSolid)
        {
            radiusScale -= 0.1f;
            if (radiusScale < 0.6f)
            {
                DrawLine(forwardFrom, forwardTo, MakeColor(b3_colorRed));
                return false;
            }
            trForward = TraceBody(forwardFrom, forwardTo, radiusScale);
        }

        if (!trForward.hit)
        {
            // No obstacle ahead, no step needed
            return false;
        }

        DrawLine(forwardFrom, trForward.endPosition, MakeColor(b3_colorYellow));

        // Remaining velocity direction after hit
        b3Pos hitPos = trForward.endPosition;

        // Phase 2 — UP: trace straight up from hit position
        b3Pos upFrom = hitPos;
        b3Pos upTo = V3(hitPos.x, hitPos.y + maxStepHeight, hitPos.z);
        TraceResult trUp = TraceBody(upFrom, upTo, radiusScale);

        if (trUp.startedSolid)
        {
            DrawLine(upFrom, upTo, MakeColor(b3_colorRed));
            return false;
        }

        b3Pos topPos = trUp.hit ? trUp.endPosition : upTo;
        float upDistance = topPos.y - upFrom.y;
        if (upDistance < 0.005f)
        {
            // Too tight to step up
            DrawLine(upFrom, topPos, MakeColor(b3_colorRed));
            return false;
        }

        DrawLine(upFrom, topPos, MakeColor(b3_colorYellow));

        // Phase 3 — ACROSS: from top position, trace in move direction
        float acrossDist = forwardDist * (1.0f - trForward.fraction) + m_bodyRadius * 0.5f;
        b3Pos acrossFrom = topPos;
        b3Pos acrossTo = topPos + acrossDist * moveDir;
        TraceResult trAcross = TraceBody(acrossFrom, acrossTo, radiusScale);

        if (trAcross.startedSolid)
        {
            DrawLine(acrossFrom, acrossTo, MakeColor(b3_colorRed));
            return false;
        }

        b3Pos acrossPos = trAcross.hit ? trAcross.endPosition : acrossTo;
        DrawLine(acrossFrom, acrossPos, MakeColor(b3_colorYellow));

        // Phase 4 — DOWN: from across position, trace straight down
        b3Pos downFrom = acrossPos;
        b3Pos downTo = V3(acrossPos.x, acrossPos.y - maxStepHeight, acrossPos.z);
        TraceResult trDown = TraceBody(downFrom, downTo, radiusScale);

        if (!trDown.hit)
        {
            DrawLine(downFrom, downTo, MakeColor(b3_colorRed));
            return false;
        }

        if (!IsStandableSurface(trDown.normal))
        {
            DrawLine(downFrom, trDown.endPosition, MakeColor(b3_colorRed));
            return false;
        }

        // Check we actually stepped up (not just laterally)
        float stepHeight = trDown.endPosition.y - pos.y;
        if (stepHeight < 0.01f)
        {
            return false;
        }

        DrawLine(downFrom, trDown.endPosition, MakeColor(b3_colorYellow));
        DrawPoint(trDown.endPosition, 8.0f, MakeColor(b3_colorYellow));

        // Teleport body to step position
        b3Pos stepPos = V3(trDown.endPosition.x, trDown.endPosition.y + 0.01f, trDown.endPosition.z);
        b3Quat rot = b3Body_GetRotation(m_bodyId);
        b3Body_SetTransform(m_bodyId, stepPos, rot);

        // Kill vertical velocity, scale horizontal by 0.9
        b3Vec3 newVel = b3Body_GetLinearVelocity(m_bodyId);
        newVel.x *= 0.9f;
        newVel.y = 0.0f;
        newVel.z *= 0.9f;
        b3Body_SetLinearVelocity(m_bodyId, newVel);

        m_stepPosition = stepPos;
        return true;
    }

    public void RestoreStep()
    {
        if (!m_didStep)
        {
            return;
        }

        // After physics, restore to step position to prevent double-velocity
        b3Quat rot = b3Body_GetRotation(m_bodyId);
        b3Body_SetTransform(m_bodyId, m_stepPosition, rot);
        m_didStep = false;
    }

    // --- AddClamped: add vector but cap the addition's magnitude ---
    public static b3Vec3 AddClamped(b3Vec3 current, b3Vec3 add, float maxAddLength)
    {
        float addLen = b3Length(add);
        if (addLen > maxAddLength && addLen > 0.0f)
        {
            add = (maxAddLength / addLen) * add;
        }
        return current + add;
    }

    // --- UpdateMassCenter: s&box formula ---
    public void UpdateMassCenter(float wishSpeed)
    {
        b3MassData massData = b3Body_GetMassData(m_bodyId);
        float halfHeight = m_totalHeight * 0.5f;

        if (m_onGround)
        {
            // s&box: massCenter = clamp(WishSpeed, 0, halfHeight)
            float centerOffset = b3ClampFloat(wishSpeed, 0.0f, halfHeight);
            massData.center = V3(0.0f, centerOffset - halfHeight, 0.0f);
        }
        else
        {
            massData.center = V3(0.0f, 0.0f, 0.0f);
        }

        b3Body_SetMassData(m_bodyId, massData);
    }

    // --- UpdateBody: set friction, gravity, damping per s&box ---
    public void UpdateBody(b3Vec3 wishVelocity)
    {
        float wishLen = b3Length(wishVelocity);
        b3Vec3 vel = b3Body_GetLinearVelocity(m_bodyId);
        float velLen = b3Length(vel);

        // Feet friction — s&box: wantsBrakes when wish < 5 Source/s or wish < vel * 0.9
        float feetFriction = 0.0f;
        if (m_onGround)
        {
            bool wantsBrakes = wishLen < (5.0f * SRC) || wishLen < velLen * 0.9f;
            if (wantsBrakes)
            {
                // s&box: 1 + 100 * BrakePower * GroundFriction = 1 + 100 * 0.2 * 0.6 = 13.0
                feetFriction = 1.0f + 100.0f * m_brakePower * m_surfaceFriction;
            }
        }
        b3Shape_SetFriction(m_feetBoxId, feetFriction);

        // Mass center
        UpdateMassCenter(wishLen);

        // Gravity: s&box disables gravity when stationary on stable ground
        // s&box: wantsGravity if !onGround || velocity > 1 Source/s || groundVel > 1 Source/s
        bool wantsGravity = false;
        if (!m_onGround)
            wantsGravity = true;
        if (velLen > (1.0f * SRC))
            wantsGravity = true;
        if (b3Length(m_groundVelocity) > (1.0f * SRC))
            wantsGravity = true;
        b3Body_SetGravityScale(m_bodyId, wantsGravity ? (m_characterGravity / 10.0f) : 0.0f);

        // Linear damping — s&box: brakes when wish < 1 unit/s && groundVel < 1 unit/s
        bool wantsDamping = m_onGround && wishLen < (1.0f * SRC) && b3Length(m_groundVelocity) < (1.0f * SRC);
        b3Body_SetLinearDamping(m_bodyId, wantsDamping ? 10.0f * m_brakePower : m_airFriction);
    }

    // --- AddVelocity: s&box's MoveMode.Walk velocity model ---
    public void AddVelocity(b3Vec3 wishVelocity)
    {
        // Walk mode strips vertical component
        b3Vec3 wish = V3(wishVelocity.x, 0.0f, wishVelocity.z);
        float wishLen = b3Length(wish);
        if (wishLen < 0.001f)
        {
            return;
        }

        float groundFrictionFactor = 0.25f + m_surfaceFriction * 10.0f;
        b3Vec3 vel = b3Body_GetLinearVelocity(m_bodyId);
        float savedY = vel.y;

        b3Vec3 velocity = vel - m_groundVelocity;
        float speed = b3Length(velocity);
        float maxSpeed = b3MaxFloat(wishLen, speed);

        if (m_onGround)
        {
            float amount = 1.0f * groundFrictionFactor;
            velocity = AddClamped(velocity, amount * wish, wishLen * amount);
        }
        else
        {
            float amount = 0.05f;
            velocity = AddClamped(velocity, amount * wish, wishLen);
        }

        // Cap at max speed
        float newSpeed = b3Length(velocity);
        if (newSpeed > maxSpeed && newSpeed > 0.0f)
        {
            velocity = (maxSpeed / newSpeed) * velocity;
        }

        velocity = velocity + m_groundVelocity;
        if (m_onGround)
        {
            velocity.y = savedY;
        }

        b3Body_SetLinearVelocity(m_bodyId, velocity);
    }

    // --- PreStep: UpdateBody + AddVelocity + TryStep ---
    public void PreStep(float timeStep, b3Vec3 forward, b3Vec3 right, b3Vec2 throttle)
    {
        if (m_jumpCooldown > 0.0f)
        {
            m_jumpCooldown -= timeStep;
        }

        // Compute wish velocity from input
        float maxSpeed = m_sprint ? m_runSpeed : m_walkSpeed;
        b3Vec3 wishVelocity = maxSpeed * throttle.x * forward + maxSpeed * throttle.y * right;
        float wishSpeed = b3Length(wishVelocity);
        if (wishSpeed > maxSpeed)
        {
            wishVelocity = (maxSpeed / wishSpeed) * wishVelocity;
        }
        m_lastWishVelocity = wishVelocity;

        // 1. UpdateBody — set friction, mass center, gravity, damping
        UpdateBody(wishVelocity);

        // 2. AddVelocity — apply wish velocity (s&box model)
        AddVelocity(wishVelocity);

        // 3. TryStep — 4-phase step-up
        m_didStep = TryStep(m_stepUpHeight);

        m_massCenterWorld = b3Body_GetWorldCenter(m_bodyId);
    }

    // --- PostStep: RestoreStep + Reground + CategorizeGround ---
    public void PostStep(float timeStep)
    {
        // 1. RestoreStep — teleport back to step position if we stepped
        RestoreStep();

        // 2. Reground / StickToGround
        Reground(m_stepDownHeight);

        // 3. CategorizeGround
        CategorizeGround();
    }

    public void Jump()
    {
        if (m_onGround && m_jumpCooldown <= 0.0f)
        {
            b3Vec3 velocity = b3Body_GetLinearVelocity(m_bodyId);
            velocity.y = m_jumpSpeed;
            b3Body_SetLinearVelocity(m_bodyId, velocity);
            m_onGround = false;
            m_jumpCooldown = m_jumpCooldownTime;
        }
    }

    public void Step(float timeStep, b3Vec3 forward, b3Vec3 right, b3Vec2 throttle)
    {
        PreStep(timeStep, forward, right, throttle);
    }

    public void LateStep(float timeStep)
    {
        PostStep(timeStep);
    }

    public void DrawDebug()
    {
        b3Pos pos = b3Body_GetPosition(m_bodyId);
        b3Vec3 vel = b3Body_GetLinearVelocity(m_bodyId);

        // Draw velocity vector (purple)
        DrawLine(pos, b3OffsetPos(pos, vel), MakeColor(b3_colorPurple));

        // Draw wish velocity (orange)
        DrawLine(pos, b3OffsetPos(pos, m_lastWishVelocity), MakeColor(b3_colorOrange));

        // Draw mass center (yellow dot)
        DrawPoint(m_massCenterWorld, 8.0f, MakeColor(b3_colorYellow));

        // Draw ground indicator
        if (m_onGround)
        {
            b3Pos bottom = V3(pos.x, pos.y - m_totalHeight * 0.5f, pos.z);
            DrawLine(bottom, b3OffsetPos(bottom, 0.3f * m_groundNormal), MakeColor(b3_colorGreen));
        }
    }
}

public unsafe class RigidBodyCharacter : Sample
{
    public RigidBodyCharacter(SampleContext context) : base(context)
    {
        b3Pos startPosition = V3(7.5f, 2.0f, 9.0f);

        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 5.0f, startPosition);
        }

        m_character.Initialize(this, startPosition);

        // --- Main level mesh (test_map01) ---
        {
            m_levelMesh = CreateMeshData("data/meshes/test_map01.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            if (m_levelMesh != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_levelMesh, b3Vec3_one);
            }
        }

        // --- Stairs mesh ---
        {
            m_stairs = CreateMeshData("data/meshes/stairs.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-10.0f, 0.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (m_stairs != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_stairs, V3(0.75f, 0.75f, -1.5f));
            }
        }

        // --- High-poly building mesh ---
        {
            m_building = CreateMeshData("data/meshes/building.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-5.0f, 0.0f, -10.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (m_building != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_building, b3Vec3_one);
            }
        }

        // --- Voxel meshes (dense tri terrain) ---
        {
            m_voxel01 = CreateMeshData("data/meshes/voxel_mesh_01.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(10.0f, 0.0f, -10.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (m_voxel01 != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_voxel01, b3Vec3_one);
            }
        }
        {
            m_voxel02 = CreateMeshData("data/meshes/voxel_mesh_02.obj", 1.0f, false, false, true, true);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(10.0f, 0.0f, 10.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (m_voxel02 != null)
            {
                b3CreateMeshShape(body, in shapeDef, in *m_voxel02, b3Vec3_one);
            }
        }

        // --- Height field terrain ---
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(20.0f, 0.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            m_heightField = b3CreateWave(50, 50, b3Vec3_one, 0.02f, 0.04f, true);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHeightFieldShape(body, in shapeDef, in *m_heightField);
        }

        // --- Hull obstacles on top of mesh level ---
        b3ShapeDef hullShapeDef = b3DefaultShapeDef();
        hullShapeDef.baseMaterial.friction = 0.6f;

        // Ramp (tilted box)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(6.0f, 1.0f, 4.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, -20.0f * B3_DEG_TO_RAD);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorOliveDrab;
            b3BoxHull box = b3MakeBoxHull(3.0f, 0.15f, 1.5f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Steep ramp (too steep to stand on)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(6.0f, 2.0f, -4.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, -50.0f * B3_DEG_TO_RAD);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorIndianRed;
            b3BoxHull box = b3MakeBoxHull(2.5f, 0.15f, 1.5f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Elevated platforms with gaps
        for (int i = 0; i < 3; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-4.0f + 3.5f * i, 1.2f, -5.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
            b3BoxHull box = b3MakeBoxHull(1.2f, 0.15f, 1.2f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Step-height test (increasing lip heights)
        for (int i = 0; i < 5; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            float lipHeight = 0.05f + 0.08f * i;
            bodyDef.position = V3(-8.0f, lipHeight, -1.0f + 2.0f * i);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorCornflowerBlue;
            b3BoxHull box = b3MakeBoxHull(1.0f, lipHeight, 0.6f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Wall
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 1.5f, 10.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorDarkSlateGray;
            b3BoxHull box = b3MakeBoxHull(4.0f, 1.5f, 0.2f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Dynamic boxes to push around
        for (int i = 0; i < 3; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(3.0f + 1.5f * i, 0.5f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorGold;
            b3BoxHull box = b3MakeBoxHull(0.4f, 0.4f, 0.4f);
            b3CreateHullShape(body, in hullShapeDef, in box._base);
        }

        // Dynamic sphere
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-3.0f, 1.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            hullShapeDef.baseMaterial.customColor = (uint)b3_colorOrange;
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            b3CreateSphereShape(body, in hullShapeDef, in sphere);
        }

        m_camera.m_thirdPerson = true;
        m_showDebug = true;
        sapp_lock_mouse(true);
    }

    public override void Dispose()
    {
        m_camera.m_thirdPerson = false;
        sapp_lock_mouse(false);
        DestroyMeshData(m_levelMesh);
        DestroyMeshData(m_stairs);
        DestroyMeshData(m_building);
        DestroyMeshData(m_voxel01);
        DestroyMeshData(m_voxel02);
        b3DestroyHeightField(m_heightField);
        m_levelMesh = null;
        m_stairs = null;
        m_building = null;
        m_voxel01 = null;
        m_voxel02 = null;
        m_heightField = null;

        base.Dispose();
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }

        if (key == KEY_V && action == ACTION_PRESS)
        {
            m_showDebug = !m_showDebug;
        }
    }

    public override void Step()
    {
        float hertz = m_context.hertz;
        float timeStep = hertz > 0.0f ? 1.0f / hertz : 0.0f;

        // Read input
        b3Vec2 throttle = V2(0.0f, 0.0f);
        b3Vec3 forward = -m_camera.GetForward();
        b3Vec3 right = m_camera.GetRight();
        forward.y = 0.0f;

        // Normalize forward to horizontal plane
        float forwardLen = b3Length(forward);
        if (forwardLen > 0.001f)
        {
            forward *= 1.0f / forwardLen;
        }

        if (m_camera.m_thirdPerson)
        {
            if (IsKeyDown(KEY_W))
            {
                throttle.x += 1.0f;
            }
            if (IsKeyDown(KEY_S))
            {
                throttle.x -= 1.0f;
            }
            if (IsKeyDown(KEY_A))
            {
                throttle.y -= 1.0f;
            }
            if (IsKeyDown(KEY_D))
            {
                throttle.y += 1.0f;
            }

            // Touch: the on-screen stick and buttons feed the same input (Host/TouchControls), as in
            // Sample.GetMoverInput. Zero without touch, so the desktop path is the C one.
            throttle.x += TouchControls.Throttle.x;
            throttle.y += TouchControls.Throttle.y;

            if (IsKeyDown(KEY_SPACE) || TouchControls.Jump)
            {
                m_character.Jump();
            }

            m_character.m_sprint = m_character.m_onGround && (IsKeyDown(KEY_LEFT_SHIFT) || TouchControls.Sprint);
        }

        // Pre-step: manipulate velocity before physics
        m_character.Step(timeStep, forward, right, throttle);

        // Run physics
        base.Step();

        // Post-step: re-categorize ground and apply corrections
        m_character.LateStep(timeStep);

        // Follow the character with the camera.
        b3Pos charPos = b3Body_GetPosition(m_character.m_bodyId);
        b3Pos pos = charPos;
        if (m_camera.m_thirdPerson)
        {
            m_camera.m_pivot = charPos;
            m_camera.UpdateTransform();

            // Keep the eye from clipping through geometry. Cast from the character toward the eye
            // and, on a hit, shorten the boom for this frame only. Restoring the radius lets the
            // next frame start from the user's chosen distance instead of ratcheting inward.
            float cameraRadius = 0.15f;
            b3Vec3 translation = b3SubPos(m_camera.m_worldEye, charPos);
            float desiredDist = b3Length(translation);

            if (desiredDist > 0.01f)
            {
                b3QueryFilter filter = b3DefaultQueryFilter();
                b3RayResult rayResult = b3World_CastRayClosest(m_worldId, charPos, translation, filter);

                if (rayResult.hit)
                {
                    float clampedDist = rayResult.fraction * desiredDist - cameraRadius;
                    if (clampedDist < 0.1f)
                        clampedDist = 0.1f;

                    float savedRadius = m_camera.m_radius;
                    m_camera.m_radius = b3MinFloat(savedRadius, clampedDist);
                    m_camera.UpdateTransform();
                    m_camera.m_radius = savedRadius;
                }
            }
        }

        // Latch the draw origin to the followed eye so the debug overlays demote against the same
        // point the view renders from.
        SetDrawOrigin(m_camera.DrawOrigin());

        // Debug visualization
        if (m_showDebug)
        {
            m_character.DrawDebug();
        }

        // HUD text
        b3Vec3 vel = b3Body_GetLinearVelocity(m_character.m_bodyId);
        float speed = MathF.Sqrt(vel.x * vel.x + vel.z * vel.z);
        DrawTextLine("Rigid Body Character (s&box-style)");
        DrawTextLine("position: %.2f %.2f %.2f", pos.x, pos.y, pos.z);
        DrawTextLine("velocity: %.2f %.2f %.2f (horizontal: %.2f)", vel.x, vel.y, vel.z, speed);
        DrawTextLine("on ground: %s | sprint: %s", m_character.m_onGround ? "yes" : "no",
                     m_character.m_sprint ? "yes" : "no");
        DrawTextLine("WASD=move Space=jump Shift=sprint T=camera V=debug");
    }

    public override void Render()
    {
        base.Render();
        DrawAxes(T(V3(0.0f, 0.0f, 0.02f), b3Quat_identity), 2.0f);
    }

    public override bool DrawControls()
    {
        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }

        UI.Checkbox("Debug (V)", ref m_showDebug);

        UI.Separator();
        UI.Text("Ground: %s", m_character.m_onGround ? "YES" : "NO");

        b3Vec3 vel = b3Body_GetLinearVelocity(m_character.m_bodyId);
        float hSpeed = MathF.Sqrt(vel.x * vel.x + vel.z * vel.z);
        UI.Text("Speed: %.2f m/s", hSpeed);
        UI.Text("Vertical: %.2f m/s", vel.y);

        b3Pos mc = m_character.m_massCenterWorld;
        b3Pos pos = b3Body_GetPosition(m_character.m_bodyId);
        UI.Text("Mass center offset: %.2f", mc.y - pos.y);

        return true;
    }

    public RigidbodyCharacter m_character = new RigidbodyCharacter();
    public b3MeshData* m_levelMesh;
    public b3MeshData* m_stairs;
    public b3MeshData* m_building;
    public b3MeshData* m_voxel01;
    public b3MeshData* m_voxel02;
    public b3HeightFieldData* m_heightField;
    public bool m_showDebug;
}

static class SampleCharacterRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Character", "CapsulePlane", c => new CapsulePlane(c));
        SampleRegistry.RegisterSample("Character", "MoverOverlap", c => new MoverOverlap(c));
        SampleRegistry.RegisterSample("Character", "Geometric Mover", c => new GeometricMoverSample(c));
        SampleRegistry.RegisterSample("Character", "Dynamic Mover", c => new DynamicMoverSample(c));
        SampleRegistry.RegisterSample("Character", "Rigid Body", c => new RigidBodyCharacter(c));
    }
#pragma warning restore CA2255
}
