// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_mesh.cpp

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Not "Box3DSamples.Samples.Mesh": a namespace named Mesh would shadow any `Mesh` identifier in the other sample files.
namespace Box3DSamples.Samples.MeshSamples;

public enum ShapeType
{
    sphere,
    capsule,
    box,
    cylinder
}

public unsafe class GridMesh : Sample
{
    public GridMesh(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, b3Pos_zero);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        m_gridMesh = b3CreateGridMesh(20, 20, 1.0f, 0, true);

        m_scale = b3Vec3_one;
        m_scale = V3(2.0f, 2.0f, 2.0f);
        // m_scale = { -1.2f, 2.0f, 4.0f };
        // m_scale = {  8.0f, 8.0f, 8.0f };
        // m_scale = {  0.5f, 0.5f, 0.5f };
        // m_scale = { 0.25f, 0.25f, 0.25f };

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_gridShapeId = b3CreateMeshShape(groundId, in shapeDef, in *m_gridMesh, m_scale);

        m_shapeType = ShapeType.cylinder;
        m_bodyId = b3_nullBodyId;
        m_cylinderHull = b3CreateCylinder(1.0f, 0.25f, 0.0f, 15);
        // m_cylinderHull = b3CreateCylinder( 0.5f, 0.2f, 0.0f, 15 );

        Spawn();

        GetGuiDraw()->forceScale = 0.01f;
    }

    public override void Dispose()
    {
        b3DestroyHull(m_cylinderHull);
        b3DestroyMesh(m_gridMesh);
        base.Dispose();
    }

    void Spawn()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        // bodyDef.position = { 0.5f, 2.0f, -0.5f };
        bodyDef.position = V3(0.1f, 1.0f, -0.1f);
        // bodyDef.enableContactRecycling = m_shapeType != ShapeType::cylinder;
        bodyDef.angularDamping = m_shapeType == ShapeType.cylinder ? 0.1f : 0.0f;

        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        switch (m_shapeType)
        {
            case ShapeType.sphere:
            {
                shapeDef.baseMaterial.rollingResistance = 0.05f;
                b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.5f };
                b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);
            }
            break;

            case ShapeType.capsule:
            {
                shapeDef.baseMaterial.rollingResistance = 0.05f;
                b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 1.276f), center2 = V3(0.0f, 0.0f, 0.476f), radius = 0.15f };
                b3CreateCapsuleShape(m_bodyId, in shapeDef, in capsule);
            }
            break;

            case ShapeType.box:
            {
                b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
                // shapeDef.baseMaterial.friction = 0.01f;
                b3CreateHullShape(m_bodyId, in shapeDef, in box._base);
            }
            break;

            case ShapeType.cylinder:
            {
                shapeDef.baseMaterial.rollingResistance = 0.02f;
                b3CreateHullShape(m_bodyId, in shapeDef, in *m_cylinderHull);
            }
            break;

            default:
                B3_ASSERT(false);
                break;
        }
    }

    public override bool DrawControls()
    {
        if (UI.RadioButton("Sphere", m_shapeType == ShapeType.sphere))
        {
            m_shapeType = ShapeType.sphere;
            Spawn();
        }

        if (UI.RadioButton("Capsule", m_shapeType == ShapeType.capsule))
        {
            m_shapeType = ShapeType.capsule;
            Spawn();
        }

        if (UI.RadioButton("Box", m_shapeType == ShapeType.box))
        {
            m_shapeType = ShapeType.box;
            Spawn();
        }

        if (UI.RadioButton("Cylinder", m_shapeType == ShapeType.cylinder))
        {
            m_shapeType = ShapeType.cylinder;
            Spawn();
        }

        b3Vec3 scale = m_scale;
        bool changed = false;
        changed = changed || UI.SliderFloat("Scale X", ref scale.x, -2.0f, 2.0f, "%.1f");
        changed = changed || UI.SliderFloat("Scale Z", ref scale.z, -2.0f, 2.0f, "%.1f");

        if (changed)
        {
            m_scale = scale;
            b3Shape_SetMesh(m_gridShapeId, in *m_gridMesh, m_scale);
        }

        return true;
    }

    public override void Render()
    {
        base.Render();

        DrawTextLine("triangle count = %d, bytes = %d", m_gridMesh->triangleCount, m_gridMesh->byteCount);
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);
    }

    public override void Step()
    {
        if (m_stepCount == 83)
        {
            // m_context->settings.pause = true;
        }

        if (m_stepCount < 100)
        {
            // b3Vec3 p = b3Body_GetPosition( m_bodyId );
            // printf( "%d : %g %g %g\n", m_stepCount, p.x, p.y, p.z );
        }

        base.Step();
    }

    b3HullData* m_cylinderHull;
    ShapeType m_shapeType;
    b3BodyId m_bodyId;
    b3MeshData* m_gridMesh;
    b3ShapeId m_gridShapeId;
    b3Vec3 m_scale;
}

public unsafe class BigBoxMesh : Sample
{
    public BigBoxMesh(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, b3Pos_zero);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
        m_boxMesh = b3CreateBoxMesh(V3(0.0f, -1.0f, 0.0f), V3(50.0f, 1.0f, 50.0f), true);
        m_scale = b3Vec3_one;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.5f;
        // shapeDef.baseMaterial.restitution = 0.5f;
        // shapeDef.baseMaterial.rollingResistance = 0.5f;
        m_gridShapeId = b3CreateMeshShape(groundId, in shapeDef, in *m_boxMesh, m_scale);

        m_shapeType = ShapeType.cylinder;
        m_bodyId = b3_nullBodyId;
        // m_cylinderHull = b3CreateCylinder( 0.5f, 0.2f, 0.0f, 15 );
        m_cylinderHull = b3CreateCylinder(0.3f, 0.15f, 0.0f, 32);

        m_stepWhilePaused = false;

        Spawn();
    }

    public override void Dispose()
    {
        b3DestroyHull(m_cylinderHull);
        b3DestroyMesh(m_boxMesh);
        base.Dispose();
    }

    void Spawn()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.5f, 0.0f, 0.0f);
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.05f;

        switch (m_shapeType)
        {
            case ShapeType.sphere:
            {
                b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.5f };
                b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);
            }
            break;

            case ShapeType.capsule:
            {
                b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
                // material.friction = 0.0f;
                // material.restitution = 1.0f;
                material.rollingResistance = 0.1f;
                shapeDef.materials = &material;
                shapeDef.materialCount = 1;
                b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 1.276f), center2 = V3(0.0f, 0.0f, 0.476f), radius = 0.15f };
                b3CreateCapsuleShape(m_bodyId, in shapeDef, in capsule);
            }
            break;

            case ShapeType.box:
            {
                b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
                // shapeDef.baseMaterial.friction = 0.01f;
                b3CreateHullShape(m_bodyId, in shapeDef, in box._base);
            }
            break;

            case ShapeType.cylinder:
            {
                b3CreateHullShape(m_bodyId, in shapeDef, in *m_cylinderHull);
            }
            break;

            default:
                B3_ASSERT(false);
                break;
        }
    }

    public override bool DrawControls()
    {
        if (UI.RadioButton("Sphere", m_shapeType == ShapeType.sphere))
        {
            m_shapeType = ShapeType.sphere;
            Spawn();
        }

        if (UI.RadioButton("Capsule", m_shapeType == ShapeType.capsule))
        {
            m_shapeType = ShapeType.capsule;
            Spawn();
        }

        if (UI.RadioButton("Box", m_shapeType == ShapeType.box))
        {
            m_shapeType = ShapeType.box;
            Spawn();
        }

        if (UI.RadioButton("Cylinder", m_shapeType == ShapeType.cylinder))
        {
            m_shapeType = ShapeType.cylinder;
            Spawn();
        }

        b3Vec3 scale = m_scale;
        bool changed = false;
        changed = changed || UI.SliderFloat("Scale X", ref scale.x, -2.0f, 2.0f, "%.1f");
        changed = changed || UI.SliderFloat("Scale Z", ref scale.z, -2.0f, 2.0f, "%.1f");

        if (changed)
        {
            m_scale = scale;
            b3Shape_SetMesh(m_gridShapeId, in *m_boxMesh, m_scale);
        }

        return true;
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);
    }

    public override void Step()
    {
        if (m_stepCount == 83)
        {
            // m_context->settings.pause = true;
        }

        if (m_stepCount < 100)
        {
            // b3Vec3 p = b3Body_GetPosition( m_bodyId );
            // printf( "%d : %g %g %g\n", m_stepCount, p.x, p.y, p.z );
        }

        base.Step();
    }

    b3HullData* m_cylinderHull;
    ShapeType m_shapeType;
    b3BodyId m_bodyId;
    b3MeshData* m_boxMesh;
    b3ShapeId m_gridShapeId;
    b3Vec3 m_scale;
}

public unsafe class BoxMesh : Sample
{
    public BoxMesh(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, b3Pos_zero);
        }

        AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.25f * B3_PI);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        m_boxMesh = b3CreateBoxMesh(V3(0.0f, 1.0f, 0.0f), V3(1.0f, 1.0f, 1.0f), true);
        // m_scale = { -0.6f, 1.0f, 2.0f };
        m_scale = b3Vec3_one;
        m_boxShapeId = b3CreateMeshShape(groundId, in shapeDef, in *m_boxMesh, m_scale);

        m_cylinderHull = b3CreateCylinder(1.0f, 0.75f, 0.0f, 8);

        m_shapeType = ShapeType.box;
        m_bodyId = b3_nullBodyId;

        Spawn();
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_boxMesh);
        b3DestroyHull(m_cylinderHull);
        base.Dispose();
    }

    void Spawn()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 1.5f, 0.0f);
        // bodyDef.position = { -0.2f, 1.5f, -1.25f };

        if (m_shapeType == ShapeType.cylinder)
        {
            bodyDef.position.y -= 0.5f;
        }

        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        switch (m_shapeType)
        {
            case ShapeType.sphere:
            {
                b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.5f };
                b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);
            }
            break;

            case ShapeType.capsule:
            {
                b3Capsule capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.1f };
                b3CreateCapsuleShape(m_bodyId, in shapeDef, in capsule);
            }
            break;

            case ShapeType.box:
            {
                b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
                // b3BoxHull box = b3MakeBoxHull( 0.1f, 1.0f, 0.1f );
                b3CreateHullShape(m_bodyId, in shapeDef, in box._base);
            }
            break;

            case ShapeType.cylinder:
            {
                b3CreateHullShape(m_bodyId, in shapeDef, in *m_cylinderHull);
            }
            break;

            default:
                B3_ASSERT(false);
                break;
        }
    }

    public override bool DrawControls()
    {
        if (UI.RadioButton("Sphere", m_shapeType == ShapeType.sphere))
        {
            m_shapeType = ShapeType.sphere;
            Spawn();
        }

        if (UI.RadioButton("Capsule", m_shapeType == ShapeType.capsule))
        {
            m_shapeType = ShapeType.capsule;
            Spawn();
        }

        if (UI.RadioButton("Box", m_shapeType == ShapeType.box))
        {
            m_shapeType = ShapeType.box;
            Spawn();
        }

        if (UI.RadioButton("Cylinder", m_shapeType == ShapeType.cylinder))
        {
            m_shapeType = ShapeType.cylinder;
            Spawn();
        }

        b3Vec3 scale = m_scale;
        bool changed = false;
        changed = changed || UI.SliderFloat("Scale X", ref scale.x, -2.0f, 2.0f, "%.1f");
        changed = changed || UI.SliderFloat("Scale Z", ref scale.z, -2.0f, 2.0f, "%.1f");

        if (changed)
        {
            m_scale = scale;
            b3Shape_SetMesh(m_boxShapeId, in *m_boxMesh, m_scale);
        }

        return true;
    }

    public override void Step()
    {
        if (m_stepCount == 83)
        {
            // m_context->settings.pause = true;
        }

        if (m_stepCount < 100)
        {
            // b3Vec3 p = b3Body_GetPosition( m_bodyId );
            // printf( "%d : %g %g %g\n", m_stepCount, p.x, p.y, p.z );
        }

        base.Step();
    }

    ShapeType m_shapeType;
    b3BodyId m_bodyId;
    b3MeshData* m_boxMesh;
    b3HullData* m_cylinderHull;
    b3ShapeId m_boxShapeId;
    b3Vec3 m_scale;
}

public unsafe class MeshReflection : Sample
{
    public const int e_humanCount = 20;

    public MeshReflection(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 40.0f, b3Pos_zero);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            m_gridMesh = b3CreateGridMesh(20, 20, 2.0f, 2, true);
            b3CreateMeshShape(body, in shapeDef, in *m_gridMesh, b3Vec3_one);
        }

        {
            m_buildingMesh = CreateMeshData("data/meshes/building.obj", 1.0f, false, false, true, true);

            b3ShapeDef meshShapeDef = b3DefaultShapeDef();

            // C designated initializers: every other member is zero
            b3SurfaceMaterial* materials = stackalloc b3SurfaceMaterial[3];
            materials[0] = new b3SurfaceMaterial { friction = 0.6f };
            materials[1] = new b3SurfaceMaterial { friction = 0.0f, restitution = 0.95f, userMaterialId = 1 };
            materials[2] = new b3SurfaceMaterial { friction = 0.2f, restitution = 0.2f, userMaterialId = 2 };
            meshShapeDef.materials = materials;
            meshShapeDef.materialCount = 3;

            bodyDef.position = V3(-10.0f, 0.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            m_scale = V3(-1.0f, 1.0f, 1.0f);
            bodyDef.position = V3(10.0f, 0.0f, 0.0f);
            m_meshBodyId = b3CreateBody(m_worldId, in bodyDef);

            m_meshShapeId = b3_nullShapeId;
            if (m_buildingMesh != null)
            {
                b3CreateMeshShape(body, in meshShapeDef, in *m_buildingMesh, b3Vec3_one);
                m_meshShapeId = b3CreateMeshShape(m_meshBodyId, in meshShapeDef, in *m_buildingMesh, m_scale);
            }
        }

        bodyDef.type = b3_dynamicBody;
        {
            bodyDef.position = V3(6.0f, 15.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            shapeDef.baseMaterial.rollingResistance = 0.2f;
            shapeDef.baseMaterial.userMaterialId = 42;
            b3CreateSphereShape(body, in shapeDef, in sphere);
        }

        {
            bodyDef.position = V3(9.0f, 15.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.5f, 0.5f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.25f };
            shapeDef.baseMaterial.rollingResistance = 0.2f;
            shapeDef.baseMaterial.userMaterialId = 11;
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }

        {
            bodyDef.position = V3(12.0f, 15.0f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);
            b3BoxHull hull = b3MakeBoxHull(0.25f, 0.5f, 0.75f);
            shapeDef.baseMaterial.userMaterialId = 555;
            b3CreateHullShape(body, in shapeDef, in hull._base);
        }

        float frictionTorque = 5.0f;
        float hertz = 1.0f;
        float dampingRatio = 0.7f;
        bool colorize = false;
        for (int humanIndex = 0; humanIndex < e_humanCount; humanIndex += 1)
        {
            m_humans[humanIndex] = default;

            int groupIndex = humanIndex;
            b3Pos position = V3(-14.0f + 1.5f * humanIndex, 8.0f, 0.0f);
            CreateHuman(ref m_humans[humanIndex], m_worldId, position, frictionTorque, hertz, dampingRatio, groupIndex, null,
                        colorize);
        }
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_gridMesh);
        DestroyMeshData(m_buildingMesh);

        for (int i = 0; i < e_humanCount; ++i)
        {
            DestroyHuman(ref m_humans[i]);
        }

        base.Dispose();
    }

    public override bool DrawControls()
    {
        bool changed = false;
        b3Vec3 scale = m_scale;
        if (UI.RadioButton("Neg X", scale.x < 0.0f))
        {
            scale.x = -1.0f;
            changed = true;
        }

        UI.SameLine();

        if (UI.RadioButton("Pos X", scale.x > 0.0f))
        {
            scale.x = 1.0f;
            changed = true;
        }

        if (UI.RadioButton("Neg Y", scale.y < 0.0f))
        {
            scale.y = -1.0f;
            changed = true;
        }

        UI.SameLine();

        if (UI.RadioButton("Pos Y", scale.y > 0.0f))
        {
            scale.y = 1.0f;
            changed = true;
        }

        if (UI.RadioButton("Neg Z", scale.z < 0.0f))
        {
            scale.z = -1.0f;
            changed = true;
        }

        UI.SameLine();

        if (UI.RadioButton("Pos Z", scale.z > 0.0f))
        {
            scale.z = 1.0f;
            changed = true;
        }

        if (changed)
        {
            m_scale = scale;

            if (m_buildingMesh != null)
            {
                b3Shape_SetMesh(m_meshShapeId, in *m_buildingMesh, m_scale);
            }
        }

        return true;
    }

    public override void Render()
    {
        DrawTextLine("scale = (%.2g, %.2g, %.2g)", m_scale.x, m_scale.y, m_scale.z);
        DrawTextLine("surface type = %d", (int)m_userMaterialId);

        base.Render();
    }

    b3Vec3 m_scale;
    b3MeshData* m_gridMesh;
    b3MeshData* m_buildingMesh;
    b3BodyId m_meshBodyId;
    b3ShapeId m_meshShapeId;
    readonly Human[] m_humans = new Human[e_humanCount];
}

public struct CastContext
{
    public b3Pos point;
    public b3Vec3 normal;
    public float fraction;
    public bool hit;
}

public unsafe class HeightField : Sample
{
    public HeightField(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 40.0f, b3Pos_zero);
        }

        // C: 400 x 400 with NDEBUG, 10 x 10 in a debug build (the native library is always a release build here)
        m_rowCount = m_isDebug ? 10 : 400;
        m_columnCount = m_isDebug ? 10 : 400;

        m_groundId = default;
        m_bodyId1 = default;
        m_bodyId2 = default;
        m_amplitude = 0.75f;
        m_holes = false;

        // m_rayOrigin = { 1.4f, 2.0f, 1.5f };
        // m_rayTranslation = { -3.0f, -4.0f, 3.0f };
        // m_rayOrigin = { 30.0f, 2.0f, 0.0f };
        // m_rayTranslation = { -60.0f, -4.0f, 0.0f };

        m_rayOrigin = V3(5.5f, 4.0f, 1.01f);
        m_rayTranslation = V3(0.0f, -8.0f, 0.0f);
        m_radius = 0.2f;

        m_heightField = null;

        CreateScene();
    }

    public override void Dispose()
    {
        b3DestroyHeightField(m_heightField);
        base.Dispose();
    }

    void CreateScene()
    {
        if (B3_IS_NULL(m_groundId) == false)
        {
            b3DestroyBody(m_groundId);
            m_groundId = default;
        }

        if (B3_IS_NULL(m_bodyId1) == false)
        {
            b3DestroyBody(m_bodyId1);
            m_bodyId1 = default;
        }

        if (B3_IS_NULL(m_bodyId2) == false)
        {
            b3DestroyBody(m_bodyId2);
            m_bodyId2 = default;
        }

        if (m_heightField != null)
        {
            b3DestroyHeightField(m_heightField);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        m_scale = V3(2.0f, 2.0f * m_amplitude, 2.0f);

        if (m_amplitude == 0.0f)
        {
            m_heightField = b3CreateGrid(m_rowCount, m_columnCount, m_scale, m_holes);
        }
        else
        {
            m_heightField = b3CreateWave(m_rowCount, m_columnCount, m_scale, 0.1f, 0.03333f, m_holes);
        }

        bodyDef.position = V3(-0.5f * m_heightField->scale.x * (m_columnCount - 1), 0.0f,
                              -0.5f * m_heightField->scale.z * (m_rowCount - 1));
        // bodyDef.rotation = b3MakeQuatFromAxisAngle( b3Vec3_axisY, 0.25f * B3_PI );
        m_groundId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHeightFieldShape(m_groundId, in shapeDef, in *m_heightField);

        // C: an #if 0 block here creates a sphere and a sliding box (disabled in the native sample too)
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderInt("columns", ref m_columnCount, 1, 500))
        {
            CreateScene();
        }

        if (UI.SliderInt("rows", ref m_rowCount, 1, 500))
        {
            CreateScene();
        }

        if (UI.SliderFloat("amplitude", ref m_amplitude, 0.0f, 2.0f))
        {
            CreateScene();
        }

        if (UI.Checkbox("holes", ref m_holes))
        {
            CreateScene();
        }

        UI.SliderFloat("ray x", ref m_rayOrigin.x, -2.0f * m_radius - 0.5f * m_scale.x * (m_columnCount - 1),
                       2.0f * m_radius + 0.5f * m_scale.x * (m_columnCount - 1));
        UI.SliderFloat("ray z", ref m_rayOrigin.z, -2.0f * m_radius - 0.5f * m_scale.z * (m_rowCount - 1),
                       2.0f * m_radius + 0.5f * m_scale.z * (m_rowCount - 1));
        UI.SliderFloat("delta x", ref m_rayTranslation.x, -2.0f * m_scale.x * (m_columnCount - 1),
                       2.0f * m_scale.x * (m_columnCount - 1));
        UI.SliderFloat("delta z", ref m_rayTranslation.z, -2.0f * m_scale.z * (m_rowCount - 1),
                       2.0f * m_scale.z * (m_rowCount - 1));
        UI.SliderFloat("radius", ref m_radius, 0.0f, 1.0f);

        UI.PopItemWidth();
        return true;
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.1f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 0.5f);
    }

    static IntPtr CastFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&CastCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&CastCallback;
#endif

    // This callback finds the closest hit.
    [UnmanagedCallersOnly]
#if WEB
    static float CastCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong surfaceType, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    static float CastCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong surfaceType,
                              int triangleIndex, int childIndex, void* context)
    {
#endif
        CastContext* castContext = (CastContext*)context;

        castContext->point = point;
        castContext->normal = normal;
        castContext->fraction = fraction;
        castContext->hit = true;

        // By returning the current fraction, we instruct the calling code to clip the ray and
        // continue the ray-cast to the next shape. WARNING: do not assume that shapes
        // are reported in order. However, by clipping, we can always get the closest shape.
        return fraction;
    }

    public override void Step()
    {
        base.Step();

        if (m_radius == 0.0f)
        {
            // m_rayOrigin = { 0.0f, -FLT_EPSILON, 0.0f };
            // m_rayTranslation = { -1000.0f, 0.0f, 0.0 };

            b3Pos origin = b3ToPos(m_rayOrigin);
            b3RayResult result = b3World_CastRayClosest(m_worldId, origin, m_rayTranslation, b3DefaultQueryFilter());

            DrawPoint(origin, 6.0f, MakeColor(b3_colorGreenYellow));
            DrawPoint(b3OffsetPos(origin, m_rayTranslation), 6.0f, MakeColor(b3_colorRed));
            DrawLine(origin, b3OffsetPos(origin, m_rayTranslation), MakeColor(b3_colorGray));

            if (result.hit)
            {
                b3Pos point = result.point;
                DrawLine(point, b3OffsetPos(point, 0.5f * result.normal), MakeColor(b3_colorGray));
                DrawPoint(point, 10.0f, MakeColor(b3_colorOrange));
            }
        }
        else
        {
            // C points the proxy at the m_rayOrigin member; a local copy keeps the pointer stable here.
            b3Vec3 rayOrigin = m_rayOrigin;
            b3ShapeProxy proxy = new b3ShapeProxy
            {
                points = &rayOrigin,
                count = 1,
                radius = m_radius,
            };

            CastContext result = default;
            result.fraction = 1.0f;

            b3World_CastShape(m_worldId, b3Pos_zero, in proxy, m_rayTranslation, b3DefaultQueryFilter(), CastFcn, &result);

            b3Pos origin = b3ToPos(m_rayOrigin);
            DrawPoint(origin, 2.0f, MakeColor(b3_colorGreen));
            DrawPoint(b3OffsetPos(origin, m_rayTranslation), 2.0f, MakeColor(b3_colorRed));
            DrawLine(origin, b3OffsetPos(origin, m_rayTranslation), MakeColor(b3_colorYellow));

            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_radius };
            b3Transform sphereXf = T(m_rayOrigin + result.fraction * m_rayTranslation, b3Quat_identity);
            DrawSolidSphere(b3MakeWorldTransform(sphereXf), sphere, MakeColor(b3_colorOrange));

            if (result.hit)
            {
                b3Pos point = result.point;
                DrawLine(point, b3OffsetPos(point, 0.5f * result.normal), MakeColor(b3_colorGreen));
                DrawPoint(point, 6.0f, MakeColor(b3_colorPurple));
            }
        }
    }

    b3BodyId m_groundId;
    b3BodyId m_bodyId1;
    b3BodyId m_bodyId2;
    float m_amplitude;
    b3Vec3 m_scale;
    b3Vec3 m_rayOrigin;
    b3Vec3 m_rayTranslation;
    b3HeightFieldData* m_heightField;
    float m_radius;
    int m_rowCount;
    int m_columnCount;
    bool m_holes;
}

static unsafe class MeshSampleUtils
{
    // b3MeshNode.data is the C bit-field union: bits 0-1 asNode.axis / asLeaf.type, bits 2-31 asNode.childOffset /
    // asLeaf.triangleCount.
    public static uint NodeAxis(b3MeshNode* node) => node->data & 3u;
    public static uint NodeChildOffset(b3MeshNode* node) => node->data >> 2;

    public static float ComputeInternalSurfaceArea(b3MeshData* data)
    {
        b3MeshNode* nodes = b3GetMeshNodes(data);
        int nodeCount = data->nodeCount;
        float area = 0.0f;
        for (int i = 1; i < nodeCount; ++i)
        {
            b3MeshNode* node = nodes + i;
            if (NodeAxis(node) == 3)
            {
                continue;
            }

            b3AABB box = AABB(node->lowerBound, node->upperBound);

            area += b3AABB_Area(box);
        }

        return area;
    }

    // C: def.vertices = mesh.vertices.data() ... b3CreateMesh( &def, ... ). The lists are pinned for the call only:
    // b3CreateMesh copies what it needs.
    public static b3MeshData* CreateMeshFromTemp(TempMesh mesh, b3MeshDef def, int* degenerateTriangles, int degenerateCapacity)
    {
        Span<b3Vec3> vertices = CollectionsMarshal.AsSpan(mesh.vertices);
        Span<int> indices = CollectionsMarshal.AsSpan(mesh.indices);
        Span<byte> materialIndices = CollectionsMarshal.AsSpan(mesh.materialIndices);
        fixed (b3Vec3* v = vertices)
        fixed (int* ix = indices)
        fixed (byte* m = materialIndices)
        {
            def.vertices = v;
            def.vertexCount = vertices.Length;
            def.indices = ix;
            def.triangleCount = indices.Length / 3;
            def.materialIndices = m;
            if (degenerateTriangles == null)
            {
                return b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);
            }
            return b3CreateMesh(in def, ref *degenerateTriangles, degenerateCapacity);
        }
    }
}

public unsafe class MeshViewer : Sample
{
    public MeshViewer(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 50.0f, b3Pos_zero);
        }

        m_meshIndex = 0;
        m_mesh = null;
        m_bodyId = b3_nullBodyId;
        m_medianSplit = true;
        m_concaveEdges = true;
        m_weldVertices = true;
        m_weldToleranceMillimeters = 1.5f;
        m_area = 0.0f;
        m_drawLevel = -1;
        m_height = 0;
        m_buildTime = 0.0f;
        m_launchSpeedScale = 1.0f;

        LoadMesh();
    }

    public override void Dispose()
    {
        DestroyMeshData(m_mesh);
        base.Dispose();
    }

    static readonly string[] s_fileNames =
    {
        "voxel_mesh_01.obj",
        "voxel_mesh_02.obj",
        "voxel_mesh_03.obj",
        "voxel_mesh_04.obj",
    };

    void LoadMesh()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
            m_bodyId = b3_nullBodyId;
        }

        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);
        float scale = 0.01f;

        string buffer = CFormat.Format("data/meshes/%s", s_fileNames[m_meshIndex]);

        if (LoadTempMesh(buffer, m_tempMesh, scale, true) == false)
        {
            m_buildTime = 0.0f;
            m_area = 0.0f;
            m_height = 0;
            m_drawLevel = -1;
            return;
        }

        b3MeshDef def = default;
        def.useMedianSplit = m_medianSplit;
        def.identifyEdges = m_concaveEdges;
        def.weldVertices = m_weldVertices;
        def.weldTolerance = 0.001f * m_weldToleranceMillimeters;

        ulong startTicks = b3GetTicks();
        fixed (int* degenerate = m_degenerateTriangles)
        {
            m_mesh = MeshSampleUtils.CreateMeshFromTemp(m_tempMesh, def, degenerate, m_degenerateCapacity);
        }
        m_buildTime = b3GetMilliseconds(startTicks);

        if (m_mesh == null)
        {
            m_area = 0.0f;
            m_height = 0;
            m_drawLevel = -1;
            return;
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(m_bodyId, in shapeDef, in *m_mesh, b3Vec3_one);

        m_area = MeshSampleUtils.ComputeInternalSurfaceArea(m_mesh);
        m_height = b3GetHeight(in *m_mesh);
        m_drawLevel = b3ClampInt(m_drawLevel, -1, m_height);
    }

    const int colorCount = 20;
    static readonly b3HexColor[] s_colors =
    {
        b3_colorAliceBlue, b3_colorAntiqueWhite,   b3_colorAqua,           b3_colorAquamarine, b3_colorAzure,
        b3_colorBeige,     b3_colorBisque,         b3_colorBlanchedAlmond, b3_colorBlue,       b3_colorBlueViolet,
        b3_colorBrown,     b3_colorBurlywood,      b3_colorCadetBlue,      b3_colorChartreuse, b3_colorChocolate,
        b3_colorCoral,     b3_colorCornflowerBlue, b3_colorCornsilk,       b3_colorCrimson,    b3_colorCyan,
    };

    void DrawNodes()
    {
        if (m_drawLevel < 0 || m_mesh == null)
        {
            return;
        }

        int count = m_mesh->nodeCount;
        if (count == 0)
        {
            return;
        }

        b3MeshNode* nodes = b3GetMeshNodes(m_mesh);

        // Queue to store nodes along with their levels (node index into nodes, level).
        // Reused between frames: no per-frame allocation.
        Queue<(int node, int level)> q = m_nodeQueue;
        q.Clear();

        // Start with the root at level 0
        q.Enqueue((0, 0));

        while (q.Count > 0)
        {
            (int nodeIndex, int level) = q.Dequeue();
            b3MeshNode* node = nodes + nodeIndex;

            // If the current level matches the target level, add the node's data to the result
            if (level == m_drawLevel)
            {
                b3AABB box = AABB(node->lowerBound, node->upperBound);
                DrawBounds(box, 0.0f, MakeColor(s_colors[level % colorCount]));

                uint axis = MeshSampleUtils.NodeAxis(node);
                b3Vec3 center = b3AABB_Center(box);
                b3Pos centerPos = b3ToPos(center);
                if (axis == 0)
                {
                    DrawArrow(centerPos, b3OffsetPos(centerPos, 0.1f * b3Vec3_axisX), MakeColor(b3_colorRed));
                }
                else if (axis == 1)
                {
                    DrawArrow(centerPos, b3OffsetPos(centerPos, 0.1f * b3Vec3_axisY), MakeColor(b3_colorGreen));
                }
                else if (axis == 2)
                {
                    DrawArrow(centerPos, b3OffsetPos(centerPos, 0.1f * b3Vec3_axisZ), MakeColor(b3_colorBlue));
                }
                else
                {
                    DrawSolidSphere(b3WorldTransform_identity, new b3Sphere { center = center, radius = 0.03f }, MakeColor(b3_colorOrange));
                }
            }

            // If the current level exceeds the target level, stop processing
            if (level > m_drawLevel)
            {
                break;
            }

            bool isLeaf = MeshSampleUtils.NodeAxis(node) == 3;
            if (isLeaf == false)
            {
                // Enqueue the left and right children with their respective levels
                // I'm using some internal knowledge of how the node data is organized.
                q.Enqueue((nodeIndex + 1, level + 1));
                q.Enqueue((nodeIndex + (int)MeshSampleUtils.NodeChildOffset(node), level + 1));
            }
        }
    }

    public override bool DrawControls()
    {
        if (UI.SliderInt("index", ref m_meshIndex, 0, m_meshCount - 1))
        {
            LoadMesh();
        }

        if (UI.RadioButton("median split", m_medianSplit))
        {
            m_medianSplit = true;
            LoadMesh();
        }

        if (UI.RadioButton("sah binning", m_medianSplit == false))
        {
            m_medianSplit = false;
            LoadMesh();
        }

        if (UI.Checkbox("concave edges", ref m_concaveEdges))
        {
            LoadMesh();
        }

        if (UI.Checkbox("weld vertices", ref m_weldVertices))
        {
            LoadMesh();
        }

        if (UI.SliderFloat("tolerance", ref m_weldToleranceMillimeters, 0.0f, 10.0f, "%.1f"))
        {
            LoadMesh();
        }

        UI.SliderInt("draw level", ref m_drawLevel, -1, m_height);
        return true;
    }

    public override void Render()
    {
        base.Render();
        DrawAxes(b3WorldTransform_identity, 1.0f);

        if (m_mesh == null)
        {
            DrawTextLine("mesh failed to load");
            return;
        }

        DrawTextLine("triangle count = %d", m_mesh->triangleCount);
        DrawTextLine("vertex count = %d", m_mesh->vertexCount);
        DrawTextLine("degenerate count = %d", m_mesh->degenerateCount);
        DrawTextLine("node area = %g", m_area);
        DrawTextLine("height = %d", m_height);
        DrawTextLine("build time (ms) = %g", m_buildTime);

        DrawNodes();

        b3Vec3 offset = V3(0.01f, 0.01f, 0.01f);

        // C loops to degenerateCount, but b3CreateMesh only writes the first m_degenerateCapacity indices
        // (reading past them is undefined in C and would throw here).
        int degenerateCount = b3MinInt(m_mesh->degenerateCount, m_degenerateCapacity);
        for (int i = 0; i < degenerateCount; ++i)
        {
            int triangleIndex = m_degenerateTriangles[i];
            int i1 = m_tempMesh.indices[3 * triangleIndex + 0];
            int i2 = m_tempMesh.indices[3 * triangleIndex + 1];
            int i3 = m_tempMesh.indices[3 * triangleIndex + 2];
            b3Vec3 v1 = m_tempMesh.vertices[i1];
            b3Vec3 v2 = m_tempMesh.vertices[i2];
            b3Vec3 v3 = m_tempMesh.vertices[i3];

            float area = b3Length(b3Cross(v2 - v1, v3 - v1));
            _ = area;

            b3Vec3 p = (1.0f / 3.0f) * (v1 + v2 + v3);
            b3Pos pPos = b3ToPos(p);
            DrawPoint(pPos, 10.0f, MakeColor(b3_colorCyan));
            DrawString3D(b3OffsetPos(pPos, offset), MakeColor(b3_colorOrange), CFormat.Format("%d", triangleIndex));

            {
                b3Pos p1 = b3ToPos(v1);
                b3Pos p2 = b3ToPos(v2);
                b3Pos p3 = b3ToPos(v3);
                DrawPoint(p1, 10.0f, MakeColor(b3_colorRed));
                DrawPoint(p2, 10.0f, MakeColor(b3_colorGreen));
                DrawPoint(p3, 10.0f, MakeColor(b3_colorBlue));
                DrawString3D(b3OffsetPos(p1, offset), MakeColor(b3_colorRed), CFormat.Format("%d", i1));
                DrawString3D(b3OffsetPos(p2, offset), MakeColor(b3_colorGreen), CFormat.Format("%d", i2));
                DrawString3D(b3OffsetPos(p3, offset), MakeColor(b3_colorBlue), CFormat.Format("%d", i3));
            }
        }
    }

    const int m_meshCount = 4;
    const int m_degenerateCapacity = 64;
    readonly TempMesh m_tempMesh = new TempMesh();
    readonly Queue<(int node, int level)> m_nodeQueue = new Queue<(int node, int level)>();
    b3MeshData* m_mesh;
    b3BodyId m_bodyId;
    float m_area;
    float m_weldToleranceMillimeters;
    float m_buildTime;
    int m_meshIndex;
    readonly int[] m_degenerateTriangles = new int[m_degenerateCapacity];
    int m_drawLevel;
    int m_height;
    bool m_medianSplit;
    bool m_concaveEdges;
    bool m_weldVertices;
}

// Results 9/29/25
// base median split: 0.222 ms per mesh
// weld: 0.526
// weld + edge: 0.755
public unsafe class MeshCreationBenchmark : Sample
{
    public MeshCreationBenchmark(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 40.0f, b3Pos_zero);
        }

        for (int i = 0; i < m_meshCount; ++i)
        {
            m_tempMeshes[i] = new TempMesh();
        }

        LoadTempMesh("data/meshes/voxel_mesh_01.obj", m_tempMeshes[0], 0.01f, true);
        LoadTempMesh("data/meshes/voxel_mesh_02.obj", m_tempMeshes[1], 0.01f, true);
        LoadTempMesh("data/meshes/voxel_mesh_03.obj", m_tempMeshes[2], 0.01f, true);
        LoadTempMesh("data/meshes/voxel_mesh_04.obj", m_tempMeshes[3], 0.01f, true);

        m_time = FLT_MAX;
    }

    public override void Step()
    {
        bool computeArea = false;
        int iterations = m_isDebug ? 1 : 10;
        int meshCount = m_meshCount;
        int triangleCount = 0;
        float area = 0.0f;

        for (int i = 0; i < iterations; ++i)
        {
            ulong startTicks = b3GetTicks();

            for (int j = 0; j < meshCount; ++j)
            {
                TempMesh mesh = m_tempMeshes[j];
                b3MeshDef def = default;
                def.useMedianSplit = true;
                def.identifyEdges = false;
                def.weldVertices = true;
                def.weldTolerance = 0.0015f;

                b3MeshData* meshData = MeshSampleUtils.CreateMeshFromTemp(mesh, def, null, 0);
                if (meshData == null)
                {
                    continue;
                }

                triangleCount += i == 0 ? meshData->triangleCount : 0;

                if (computeArea && i == 0)
                {
                    area += MeshSampleUtils.ComputeInternalSurfaceArea(meshData);
                }

                b3DestroyMesh(meshData);
            }

            float ms = b3GetMilliseconds(startTicks);
            m_time = b3MinFloat(m_time, ms);
        }

        DrawTextLine("triangle count = %d, area = %g", triangleCount, area);
        DrawTextLine("total time = %.4f ms", m_time);
        DrawTextLine("time per mesh = %.4f ms", m_time / meshCount);
    }

    const int m_meshCount = 4;
    readonly TempMesh[] m_tempMeshes = new TempMesh[m_meshCount];
    float m_time;
}

public unsafe class VoxelMesh : Sample
{
    public VoxelMesh(SampleContext context) : base(context)
    {
        b3Pos origin = V3(5000.0f, 3500.0f, -7000.0f);

        if (context.restart == false)
        {
            m_camera.SetView(-115.0f, 5.0f, 5.0f, b3OffsetPos(origin, V3(0.0f, 10.0f, 0.0f)));
        }

        m_launchSpeedScale = 1.0f;

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "ground";
            bodyDef.position = origin;
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            float scale = 0.01f;
            TempMesh tempMesh = new TempMesh();
            string fileName = "data/meshes/collision_mesh_01.obj";
            LoadTempMesh(fileName, tempMesh, scale, true);

            b3MeshDef def = default;
            def.useMedianSplit = true;

            // this has a big impact on stability because the faces are nearly coplanar
            def.identifyEdges = true;

            def.weldVertices = true;
            def.weldTolerance = 0.002f;

            m_meshData = MeshSampleUtils.CreateMeshFromTemp(tempMesh, def, null, 0);

            if (m_meshData != null)
            {
                b3ShapeDef shapeDef = b3DefaultShapeDef();
                b3CreateMeshShape(groundId, in shapeDef, in *m_meshData, b3Vec3_one);
            }
        }

        {
            // The C literals are doubles converted to float: keep that rounding.
            static b3Vec3 D(double x, double y, double z) => V3((float)x, (float)y, (float)z);

            b3Vec3* points = stackalloc b3Vec3[16];
            points[0] = D(-3.13548756, 3.81141949, 237.289047);
            points[1] = D(-16.2333279, -23.4977913, 235.486603);
            points[2] = D(-13.8834839, 6.20244455, 23.7760544);
            points[3] = D(14.0794125, 4.63170528, 24.9530792);
            points[4] = D(3.98322797, -16.4192238, 236.704071);
            points[5] = D(-23.3520412, -3.26714420, 236.071594);
            points[6] = D(13.4517860, -6.94963741, 24.4085312);
            points[7] = D(-5.24953651, 13.9316301, 24.5058060);
            points[8] = D(-4.65071201, -24.1484108, 235.974121);
            points[9] = D(-14.5111103, -5.37889385, 23.2315063);
            points[10] = D(6.33307076, 13.2810068, 24.9935150);
            points[11] = D(4.81784487, -14.6788225, 23.6787796);
            points[12] = D(-14.7180958, 4.46204281, 236.801331);
            points[13] = D(-23.9796677, -14.8484812, 235.527039);
            points[14] = D(4.61085415, -4.83788204, 237.248611);
            points[15] = D(-6.76476669, -14.0281992, 23.1910706);

            for (int i = 0; i < 16; ++i)
            {
                b3Vec3 p = points[i];
                points[i] = b3MulSV(0.01f, V3(p.y, p.z, p.x));
            }

            b3HullData* hull = b3CreateHull(in points[0], 16, 16);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "cylinder";
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(5020.27734f, 3506.22559f, -6986.48584f);
            bodyDef.rotation = Q((float)0.664546967, (float)0.669287264, (float)0.135021493, (float)0.303646326);

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3CreateHullShape(bodyId, in shapeDef, in *hull);
            b3DestroyHull(hull);
        }

        // float jointFrictionTorque = 5.0f;
        // float jointHertz = 1.0f;
        // float jointDampingRatio = 0.7f;

        m_human = default;
        // CreateHuman( &m_human, m_worldId, b3Vec3{ 15.0f, 10.0f, 15.0f } + origin, jointFrictionTorque, jointHertz,
        // jointDampingRatio, 1, nullptr, 			 false );
    }

    public override void Dispose()
    {
        DestroyMeshData(m_meshData);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();
    }

    b3MeshData* m_meshData;
#pragma warning disable CS0414 // kept for the commented-out ragdoll above, as in the C
    Human m_human;
#pragma warning restore CS0414
}

// Pause this to check contact manifolds for axis aligned collisions.
public unsafe class HollowBox : Sample
{
    public HollowBox(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 30.0f, b3Pos_zero);
        }

        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in groundDef);

            m_mesh = b3CreateHollowBoxMesh(V3(0.0f, 0.0f, 0.0f), V3(10.0f, 10.0f, 10.0f));
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            b3CreateMeshShape(groundId, in groundShapeDef, in *m_mesh, b3Vec3_one);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.0f;
        bodyDef.enableSleep = false;
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            b3HullData* cylinderHull = b3CreateCylinder(1.0f, 0.25f, 0.0f, 8);

            b3Pos* positions = stackalloc b3Pos[6]
            {
                V3(0.0f, -10.2f, 0.0f), V3(0.0f, 9.2f, 0.0f), V3(-9.8f, 0.0f, 0.0f),
                V3(9.8f, 0.0f, 0.0f), V3(0.0f, 0.0f, -9.8f), V3(0.0f, 0.0f, 9.8f),
            };

            for (int i = 0; i < 6; ++i)
            {
                bodyDef.position = positions[i];
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in *cylinderHull);
            }

            b3DestroyHull(cylinderHull);
        }

        {
            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 0.0f), center2 = V3(0.0f, 1.0f, 0.0f), radius = 0.25f };
            b3Pos* positions = stackalloc b3Pos[8]
            {
                V3(0.0f, -10.2f, 2.0f), V3(0.0f, 9.2f, 2.0f),
                V3(0.0f, -9.9f, 4.0f), V3(0.0f, 8.9f, 4.0f),
                V3(-9.8f, 2.0f, 0.0f),
                V3(9.8f, 2.0f, 0.0f), V3(0.0f, 2.0f, -9.8f), V3(0.0f, 2.0f, 9.8f),
            };

            for (int i = 0; i < 8; ++i)
            {
                bodyDef.position = positions[i];
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
        }
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        b3Transform transform = T(V3(0.0f, 0.01f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 1.0f);
    }

    public override void Step()
    {
        base.Step();
    }

    b3MeshData* m_mesh;
}

// A sphere fitted inside an inward facing sphere mesh. Every triangle is in range and every contact
// normal is different, so the manifolds cannot be merged. From a voxel cavity filled with wedged debris.
// The sphere should stay inside and go to sleep.
public unsafe class WedgedSphere : Sample
{
    public WedgedSphere(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 20.0f, 4.0f, b3Pos_zero);
        }

        m_mesh = null;
        m_groundId = b3_nullBodyId;
        m_bodyId = b3_nullBodyId;
        m_subdivisions = 3;
        m_fit = 5.0f;

        Build();
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    static void Subdivide(List<b3Vec3> vertices, b3Vec3 a, b3Vec3 b, b3Vec3 c, int depth)
    {
        if (depth == 0)
        {
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            return;
        }

        b3Vec3 ab = b3Normalize(b3Add(a, b));
        b3Vec3 bc = b3Normalize(b3Add(b, c));
        b3Vec3 ca = b3Normalize(b3Add(c, a));
        Subdivide(vertices, a, ab, ca, depth - 1);
        Subdivide(vertices, ab, b, bc, depth - 1);
        Subdivide(vertices, ca, bc, c, depth - 1);
        Subdivide(vertices, ab, bc, ca, depth - 1);
    }

    static readonly int[,] s_faces =
    {
        { 0, 11, 5 },  { 0, 5, 1 },  { 0, 1, 7 },  { 0, 7, 10 }, { 0, 10, 11 }, { 1, 5, 9 }, { 5, 11, 4 },
        { 11, 10, 2 }, { 10, 7, 6 }, { 7, 1, 8 },  { 3, 9, 4 },  { 3, 4, 2 },   { 3, 2, 6 }, { 3, 6, 8 },
        { 3, 8, 9 },   { 4, 9, 5 },  { 2, 4, 11 }, { 6, 2, 10 }, { 8, 6, 7 },   { 9, 8, 1 },
    };

    void Build()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
            b3DestroyBody(m_groundId);
            b3DestroyMesh(m_mesh);
        }

        // Unit icosphere as a triangle soup, welded by the mesh builder
        float t = 0.5f * (1.0f + MathF.Sqrt(5.0f));
        b3Vec3* corners = stackalloc b3Vec3[12]
        {
            V3(-1.0f, t, 0.0f), V3(1.0f, t, 0.0f), V3(-1.0f, -t, 0.0f), V3(1.0f, -t, 0.0f),
            V3(0.0f, -1.0f, t), V3(0.0f, 1.0f, t), V3(0.0f, -1.0f, -t), V3(0.0f, 1.0f, -t),
            V3(t, 0.0f, -1.0f), V3(t, 0.0f, 1.0f), V3(-t, 0.0f, -1.0f), V3(-t, 0.0f, 1.0f),
        };

        List<b3Vec3> vertices = new List<b3Vec3>();
        for (int i = 0; i < 20; ++i)
        {
            Subdivide(vertices, b3Normalize(corners[s_faces[i, 0]]), b3Normalize(corners[s_faces[i, 1]]),
                      b3Normalize(corners[s_faces[i, 2]]), m_subdivisions);
        }

        m_triangleCount = vertices.Count / 3;

        // The flat faces sit inside the unit sphere. The closest one bounds the largest sphere that fits.
        m_inscribedRadius = 1.0f;
        int[] indices = new int[vertices.Count];
        for (int i = 0; i < m_triangleCount; ++i)
        {
            b3Vec3 a = vertices[3 * i + 0];
            b3Vec3 b = vertices[3 * i + 1];
            b3Vec3 c = vertices[3 * i + 2];
            b3Vec3 normal = b3Normalize(b3Cross(b3Sub(b, a), b3Sub(c, a)));
            m_inscribedRadius = b3MinFloat(m_inscribedRadius, b3AbsFloat(b3Dot(normal, a)));

            // Reverse the winding so the triangles face the center
            indices[3 * i + 0] = 3 * i + 0;
            indices[3 * i + 1] = 3 * i + 2;
            indices[3 * i + 2] = 3 * i + 1;
        }

        Span<b3Vec3> vertexSpan = CollectionsMarshal.AsSpan(vertices);
        fixed (b3Vec3* v = vertexSpan)
        fixed (int* ix = indices)
        {
            b3MeshDef meshDef = default;
            meshDef.vertices = v;
            meshDef.indices = ix;
            meshDef.vertexCount = vertexSpan.Length;
            meshDef.triangleCount = m_triangleCount;
            meshDef.weldVertices = true;
            meshDef.weldTolerance = 1.0e-4f;
            meshDef.identifyEdges = true;
            m_mesh = b3CreateMesh(in meshDef, ref Unsafe.NullRef<int>(), 0);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        m_groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(m_groundId, in shapeDef, in *m_mesh, b3Vec3_one);

        bodyDef.type = b3_dynamicBody;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        m_radius = m_inscribedRadius + 0.001f * m_fit;
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_radius };
        b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);

        m_buildStep = m_stepCount;
        m_sleepStep = -1;
        m_maxManifoldCount = 0;
        m_maxOffset = 0.0f;
        m_maxSpeed = 0.0f;
    }

    public override bool DrawControls()
    {
        bool rebuild = false;

        if (UI.RadioButton("320 triangles", m_subdivisions == 2))
        {
            m_subdivisions = 2;
            rebuild = true;
        }

        if (UI.RadioButton("1280 triangles", m_subdivisions == 3))
        {
            m_subdivisions = 3;
            rebuild = true;
        }

        if (UI.RadioButton("5120 triangles", m_subdivisions == 4))
        {
            m_subdivisions = 4;
            rebuild = true;
        }

        // Positive is a sphere larger than the cavity
        UI.SliderFloat("Fit (mm)", ref m_fit, -20.0f, 20.0f, "%.0f");
        rebuild = rebuild || UI.IsItemDeactivatedAfterEdit();

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            Build();
        }

        if (UI.Button("Kick"))
        {
            b3Body_SetLinearVelocity(m_bodyId, V3(6.0f, 7.0f, 3.9f));
            b3Body_SetAwake(m_bodyId, true);
            m_sleepStep = -1;
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        int manifoldCount = 0;
        b3ContactData contactData;
        if (b3Body_GetContactData(m_bodyId, &contactData, 1) == 1)
        {
            manifoldCount = contactData.manifoldCount;
        }

        // Surface speed counts spin
        b3Vec3 v = b3Body_GetLinearVelocity(m_bodyId);
        b3Vec3 w = b3Body_GetAngularVelocity(m_bodyId);
        float speed = b3Length(v) + m_radius * b3Length(w);
        float offset = b3Length(b3SubPos(b3Body_GetPosition(m_bodyId), b3Pos_zero));
        bool awake = b3Body_IsAwake(m_bodyId);

        m_maxManifoldCount = b3MaxInt(m_maxManifoldCount, manifoldCount);
        m_maxOffset = b3MaxFloat(m_maxOffset, offset);
        m_maxSpeed = b3MaxFloat(m_maxSpeed, speed);

        if (awake)
        {
            m_sleepStep = -1;
        }
        else if (m_sleepStep < 0)
        {
            m_sleepStep = m_stepCount - m_buildStep;
        }

        DrawTextLine("triangles = %d, sphere radius = %.4f m, cavity radius = %.4f m", m_triangleCount, m_radius,
                     m_inscribedRadius);
        DrawTextLine("manifolds = %d, max %d", manifoldCount, m_maxManifoldCount);
        DrawTextLine("speed = %.3f m/s, max %.3f", speed, m_maxSpeed);
        DrawTextLine("center offset = %.1f mm, max %.1f", 1000.0f * offset, 1000.0f * m_maxOffset);

        if (awake)
        {
            DrawTextLine("awake for %d steps", m_stepCount - m_buildStep);
        }
        else
        {
            DrawTextLine("asleep after %d steps", m_sleepStep);
        }

        // The center cannot leave the cavity unless the sphere tunnels
        if (m_maxOffset > m_inscribedRadius)
        {
            DrawTextLine("FAIL: tunneled");
        }
    }

    b3MeshData* m_mesh;
    b3BodyId m_groundId;
    b3BodyId m_bodyId;
    int m_subdivisions;
    int m_triangleCount;
    int m_buildStep;
    int m_sleepStep;
    int m_maxManifoldCount;
    float m_fit;
    float m_radius;
    float m_inscribedRadius;
    float m_maxOffset;
    float m_maxSpeed;
}

static class SampleMeshRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Mesh", "Grid", c => new GridMesh(c));
        SampleRegistry.RegisterSample("Mesh", "Big Box", c => new BigBoxMesh(c));
        SampleRegistry.RegisterSample("Mesh", "Box", c => new BoxMesh(c));
        SampleRegistry.RegisterSample("Mesh", "Reflection", c => new MeshReflection(c));
        SampleRegistry.RegisterSample("Mesh", "Height Field", c => new HeightField(c));
        SampleRegistry.RegisterSample("Mesh", "Viewer", c => new MeshViewer(c));
        SampleRegistry.RegisterSample("Mesh", "Creation Benchmark", c => new MeshCreationBenchmark(c));
        SampleRegistry.RegisterSample("Mesh", "Voxel", c => new VoxelMesh(c));
        SampleRegistry.RegisterSample("Mesh", "Hollow Box", c => new HollowBox(c));
        SampleRegistry.RegisterSample("Mesh", "Wedged Sphere", c => new WedgedSphere(c));
    }
#pragma warning restore CA2255
}
