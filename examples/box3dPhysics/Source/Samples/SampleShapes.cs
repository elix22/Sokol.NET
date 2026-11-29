// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_shapes.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Shapes;

public unsafe class InclinedPlane : Sample
{
    public InclinedPlane(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-55.0f, 30.0f, 60.0f, V3(0.0f, 7.5f, 0.0f));
        }

        AddGroundBox(50.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, 7.5f, -5.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(V3(1.0f, 0.0f, 0.0f), 40.0f * B3_DEG_TO_RAD);
        b3BodyId planeBody = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull planeBox = b3MakeBoxHull(16.0f, 0.5f, 10.0f);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 1.0f;
        b3CreateHullShape(planeBody, in shapeDef, in planeBox._base);

        b3BoxHull box = b3MakeBoxHull(1.0f, 1.0f, 1.0f);
        bodyDef.type = b3_dynamicBody;
        for (int index = 0; index < m_boxCount; ++index)
        {
            bodyDef.position = V3(-10.0f + 5.0f * index, 14.25f, -10.6f);
            b3BodyId boxBody = b3CreateBody(m_worldId, in bodyDef);
            shapeDef.baseMaterial.friction = (index + 1) * (index + 1) * 0.04f;
            b3CreateHullShape(boxBody, in shapeDef, in box._base);
        }
    }

    const int m_boxCount = 5;
}

public unsafe class RollingResistance : Sample
{
    public RollingResistance(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-140.0f, 17.0f, 60.0f, V3(0.0f, 7.5f, 0.0f));
        }

        AddGroundBox(80.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position = V3(0.0f, 2.0f, -20.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(V3(1.0f, 0.0f, 0.0f), 10.0f * B3_DEG_TO_RAD);
        b3BodyId planeBody = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull plane = b3MakeBoxHull(32.0f, 0.5f, 15.0f);
        b3CreateHullShape(planeBody, in shapeDef, in plane._base);

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 1.0f };
        bodyDef.type = b3_dynamicBody;
        for (int index = 0; index < m_count; ++index)
        {
            bodyDef.position = V3(-25.0f + 5.0f * index, 8.0f, -24.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.baseMaterial.rollingResistance = 0.05f * index;
            b3CreateSphereShape(body, in shapeDef, in sphere);
        }

        b3Capsule capsule = new b3Capsule { center1 = V3(-1.0f, 0.0f, 0.0f), center2 = V3(1.0f, 0.0f, 0.0f), radius = 0.5f };
        bodyDef.type = b3_dynamicBody;
        for (int index = 0; index < m_count; ++index)
        {
            bodyDef.position = V3(2.0f + 5.0f * index, 8.0f, -24.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.baseMaterial.rollingResistance = 0.05f * index;
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }
    }

    const int m_count = 5;
}

public unsafe class HighResistance : Sample
{
    public HighResistance(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 5.0f, 40.0f, V3(0.0f, 7.5f, 0.0f));
        }

        AddGroundBox(50.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -1.0f, 0.0f), center2 = V3(0.0f, 1.0f, 0.0f), radius = 0.5f };
        bodyDef.type = b3_dynamicBody;
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, B3_DEG_TO_RAD * 30.0f);
        for (int index = 0; index < m_count; ++index)
        {
            bodyDef.position = V3(-22.0f + 5.0f * index, 1.5f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.baseMaterial.rollingResistance = 0.2f * index;
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }
    }

    const int m_count = 10;
}

public unsafe class IsotropicFriction : Sample
{
    public IsotropicFriction(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 150.0f, b3Pos_zero);
        }

        AddGroundBox(100.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BoxHull box = b3MakeBoxHull(1.0f, 1.0f, 1.0f);
        bodyDef.type = b3_dynamicBody;
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.6f;
        for (int index = 0; index < m_boxCount; ++index)
        {
            float alpha = B3_PI / 16.0f * index;
            b3CosSin cs = b3ComputeCosSin(alpha);
            b3Pos position = V3(15.0f * cs.cosine, 1.0f, 15.0f * cs.sine);
            b3Quat orientation = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), -alpha);
            b3Vec3 velocity = V3(25.0f * cs.cosine, 0.0f, 25.0f * cs.sine);

            bodyDef.position = position;
            bodyDef.rotation = orientation;
            bodyDef.linearVelocity = velocity;
            b3BodyId boxBody = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(boxBody, in shapeDef, in box._base);
        }
    }

    const int m_boxCount = 32;
}

// todo what is the point of this?
public unsafe class SlideTwist : Sample
{
    public SlideTwist(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-30.0f, 17.0f, 30.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(50.0f);

        b3Quat orientation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 20.0f * B3_DEG_TO_RAD);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 1.0f;

        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.rotation = orientation;
        b3BodyId planeBody = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull plane = b3MakeBoxHull(10.0f, 0.5f, 10.0f);
        shapeDef.baseMaterial.friction = 0.6f;
        b3CreateHullShape(planeBody, in shapeDef, in plane._base);

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 5.0f, 0.0f);
        bodyDef.rotation = orientation;
        bodyDef.angularVelocity = 25.0f * b3RotateVector(orientation, b3Vec3_axisY);
        b3BodyId boxBody = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull mBox = b3MakeBoxHull(1.0f, 0.5f, 1.0f);
        shapeDef.baseMaterial.friction = 0.3f;
        b3CreateHullShape(boxBody, in shapeDef, in mBox._base);
    }
}

// This shows an optimization when creating many static shapes you can skip having them invoke collision, assuming
// dynamic bodies are added after the static bodies.
public unsafe class StaticInvoke : Sample
{
    public StaticInvoke(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 25.0f, 10.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.25f, 1.0f, 0.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.2f;
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        b3CreateSphereShape(bodyId, in shapeDef, in sphere);

        m_invoke = false;
        m_bodyId = default;
    }

    void CreateStatic()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
            m_bodyId = b3_nullBodyId;
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, 0.5f, 0.0f);
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.invokeContactCreation = m_invoke;

        b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);
    }

    public override bool DrawControls()
    {
        if (UI.RadioButton("Invoke", m_invoke == true))
        {
            m_invoke = true;
        }

        if (UI.RadioButton("Passive", m_invoke == false))
        {
            m_invoke = false;
        }

        if (B3_IS_NULL(m_bodyId))
        {
            if (UI.Button("Create"))
            {
                CreateStatic();
            }
        }
        else
        {
            if (UI.Button("Destroy"))
            {
                b3DestroyBody(m_bodyId);
                m_bodyId = default;
            }
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        if (m_stepCount == 20)
        {
            CreateStatic();
        }
    }

    b3BodyId m_bodyId;
    bool m_invoke;
}

public unsafe class ConveyorBelt : Sample
{
    public ConveyorBelt(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 25.0f, 40.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        // Platform
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-5.0f, 5.0f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.2f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(10.0f, 0.25f, 2.0f);

            b3ShapeDef platformDef = b3DefaultShapeDef();
            platformDef.baseMaterial.friction = 0.8f;
            platformDef.baseMaterial.tangentVelocity = V3(2.0f, 0.0f, 0.0f);
            b3CreateHullShape(bodyId, in platformDef, in box._base);
        }

        // Boxes
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull cube = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        for (int i = 0; i < 5; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-10.0f + 2.0f * i, 7.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3CreateHullShape(bodyId, in shapeDef, in cube._base);
        }
    }
}

public unsafe class ConveyorMesh : Sample
{
    public ConveyorMesh(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(65.0f, 25.0f, 28.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        // Mesh
        m_meshData = CreateMeshData("data/meshes/conveyor.obj", 1.0f, false, true, true, true);

        if (m_meshData != null)
        {
            int triangleCount = m_meshData->triangleCount;

            byte* materialIndices = (byte*)((nint)m_meshData + m_meshData->materialOffset);

            new Span<byte>(materialIndices, triangleCount).Clear();
            m_velocities[0] = V3(0.0f, 0.0f, 0.0f);

            // +x -z
            materialIndices[0] = 1;
            materialIndices[4] = 1;
            m_velocities[1] = V3(0.7f, 0.0f, -0.2f);

            // +x +z
            materialIndices[9] = 2;
            materialIndices[12] = 2;
            m_velocities[2] = V3(0.6f, 0.0f, 0.4f);

            // +z
            materialIndices[21] = 3;
            materialIndices[38] = 3;
            m_velocities[3] = V3(0.0f, 0.0f, 1.3f);

            // -x +z
            materialIndices[43] = 4;
            materialIndices[46] = 4;
            m_velocities[4] = V3(-0.6f, 0.0f, 0.4f);

            // -x -z
            materialIndices[30] = 5;
            materialIndices[33] = 5;
            m_velocities[5] = V3(-0.75f, 0.0f, -0.4f);

            // -z
            materialIndices[18] = 6;
            materialIndices[24] = 6;
            m_velocities[6] = V3(0.0f, 0.0f, -1.3f);

            b3HexColor* colors = stackalloc b3HexColor[7]
            {
                b3_colorGreen,     b3_colorGreenYellow, b3_colorHoneyDew, b3_colorHotPink,
                b3_colorIndianRed, b3_colorIndigo,      b3_colorIvory,
            };

            b3SurfaceMaterial* materials = stackalloc b3SurfaceMaterial[7];
            for (int i = 0; i < 7; ++i)
            {
                materials[i] = b3DefaultSurfaceMaterial();
                materials[i].friction = 0.8f;
                materials[i].tangentVelocity = 2.0f * m_velocities[i];
                materials[i].customColor = (uint)colors[i];
            }

            m_meshTransform.p = V3(0.0f, 0.5f, 6.0f);
            m_meshTransform.q = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.5f * B3_PI);
            // m_meshTransform.q = b3Quat_identity;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = m_meshTransform.p;
            bodyDef.rotation = m_meshTransform.q;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef meshDef = b3DefaultShapeDef();
            meshDef.materials = materials;
            meshDef.materialCount = 7;
            b3CreateMeshShape(bodyId, in meshDef, in *m_meshData, b3Vec3_one);
        }

        // High number of sides to stress the collision code
        // Normally the number of sides should be 16 or less.
        m_cylinderHull = b3CreateCylinder(0.3f, 0.15f, 0.0f, 32);
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // Cylinders
        for (int i = 0; i < 20; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-8.5f + 0.9f * i, 1.5f, -5.5f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3CreateHullShape(bodyId, in shapeDef, in *m_cylinderHull);
        }

#if false
        // Boxes
        b3BoxHull cube = b3MakeBoxHull( 0.5f, 0.5f, 0.5f );
        for ( int i = 0; i < 5; ++i )
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = { -8.5f + 3.0f * i, 2.0f, -7.0f };
            b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

            b3CreateHullShape( bodyId, &shapeDef, &cube.base );
        }
        b3Sphere sphere = { b3Vec3_zero, 0.25f };
        shapeDef.baseMaterial.rollingResistance = 0.1f;
        for ( int i = 0; i < 10; ++i )
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = { -8.5f + 2.0f * i, 2.0f, -6.0f };
            b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

            b3CreateSphereShape( bodyId, &shapeDef, &sphere );
        }
#endif

#if false
        for ( int i = 0; i < 10; ++i )
        {
            Human human = {};
            CreateHuman( &human, m_worldId, { -8.0f + 2.0f * i, 3.0f, -5.5f }, 10.0f, 1.0f, 1.0f, 0, nullptr, true );
        }
#endif
    }

    public override void Dispose()
    {
        DestroyMeshData(m_meshData);
        m_meshData = null;
        if (m_cylinderHull != null)
        {
            b3DestroyHull(m_cylinderHull);
            m_cylinderHull = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();

        if (m_meshData == null)
        {
            return;
        }

        int triangleCount = m_meshData->triangleCount;
        b3MeshTriangle* triangles = b3GetMeshTriangles(m_meshData);
        b3Vec3* vertices = b3GetMeshVertices(m_meshData);
        byte* materialIndices = b3GetMeshMaterialIndices(m_meshData);

        for (int i = 0; i < triangleCount; ++i)
        {
            b3MeshTriangle* t = triangles + i;
            b3Vec3 v1 = vertices[t->index1];
            b3Vec3 v2 = vertices[t->index2];
            b3Vec3 v3 = vertices[t->index3];

            b3Vec3 n = b3Cross(v2 - v1, v3 - v1);
            n = b3Normalize(n);

            if (n.y < 0.9f)
            {
                continue;
            }

            b3Pos p = b3TransformWorldPoint(m_meshTransform, 1.0f / 3.0f * (v1 + v2 + v3));

            DrawString3D(p, MakeColor(b3_colorAqua), CFormat.Format("%d", i));

            int materialIndex = materialIndices[i];

            b3Vec3 v = b3RotateVector(m_meshTransform.q, m_velocities[materialIndex]);
            DrawLine(p, p + v, MakeColor(b3_colorBlueViolet));
        }

        DrawAxes(b3WorldTransform_identity, 0.5f);
    }

    b3WorldTransform m_meshTransform;
    b3MeshData* m_meshData;
    b3HullData* m_cylinderHull;
    readonly b3Vec3[] m_velocities = new b3Vec3[7];
}

public unsafe class Wind : Sample
{
    public enum ShapeType
    {
        e_sphereShape = 0,
        e_capsuleShape,
        e_boxShape
    }

    public Wind(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 5.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            m_groundId = b3CreateBody(m_worldId, in bodyDef);
        }

        m_shapeType = ShapeType.e_boxShape;
        m_wind = V3(6.0f, 0.0f, 0.0f);
        m_drag = 1.0f;
        m_lift = 0.75f;
        m_count = 10;
        m_noise = V3(0.0f, 0.0f, 0.0f);

        // Need this to be false for debug draw to work
        m_stepWhilePaused = false;

        CreateScene();
    }

    void CreateScene()
    {
        for (int i = 0; i < m_maxCount; ++i)
        {
            if (B3_IS_NON_NULL(m_bodyIds[i]))
            {
                b3DestroyBody(m_bodyIds[i]);
                m_bodyIds[i] = b3_nullBodyId;
            }
        }

        float radius = 0.1f;
        float verticalOffset = 2.0f;

        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = radius };
        b3Capsule capsule = new b3Capsule { center1 = V3(-radius, 0.0f, 0.0f), center2 = V3(radius, 0.0f, 0.0f), radius = 0.5f * radius };
        b3BoxHull box = b3MakeBoxHull(1.25f * radius, 0.75f * radius, 0.125f * radius);

        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        jointDef._base.bodyIdA = m_groundId;
        jointDef._base.localFrameA.p = V3(0.0f, verticalOffset, 0.0f);
        jointDef._base.drawScale = 0.1f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 20.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.5f;
        bodyDef.enableSleep = false;

        for (int i = 0; i < m_count; ++i)
        {
            bodyDef.position = V3((2.0f * i + 1.0f) * radius, verticalOffset, 0.0f);
            m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);

            if (m_shapeType == ShapeType.e_sphereShape)
            {
                b3CreateSphereShape(m_bodyIds[i], in shapeDef, in sphere);
            }
            else if (m_shapeType == ShapeType.e_capsuleShape)
            {
                b3CreateCapsuleShape(m_bodyIds[i], in shapeDef, in capsule);
            }
            else
            {
                b3CreateHullShape(m_bodyIds[i], in shapeDef, in box._base);
            }

            jointDef._base.bodyIdB = m_bodyIds[i];
            jointDef._base.localFrameB.p = V3(-radius, 0.0f, 0.0f);
            b3CreateSphericalJoint(m_worldId, in jointDef);

            jointDef._base.bodyIdA = m_bodyIds[i];
            jointDef._base.localFrameA.p = V3(radius, 0.0f, 0.0f);
        }
    }

    static readonly string[] s_shapeTypes = { "Circle", "Capsule", "Box" };

    public override bool DrawControls()
    {
        int shapeType = (int)m_shapeType;
        if (UI.Combo("Shape", ref shapeType, s_shapeTypes, s_shapeTypes.Length))
        {
            m_shapeType = (ShapeType)shapeType;
            CreateScene();
        }

        UI.SliderFloat("Wind", ref m_wind.x, -50.0f, 50.0f, "%.1f");
        UI.SliderFloat("Drag", ref m_drag, 0.0f, 1.0f, "%.2f");
        UI.SliderFloat("Lift", ref m_lift, 0.0f, 4.0f, "%.2f");
        if (UI.SliderInt("Count", ref m_count, 1, m_maxCount, "%d"))
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        bool shouldStep = m_context.pause == false || m_context.singleStep > 0;
        base.Step();

        if (shouldStep == true)
        {
            b3Vec3 direction = b3GetLengthAndNormalize(out float speed, m_wind);
            b3Vec3 wind = b3MulSV(speed, b3Add(direction, m_noise));

            // C declares shapeIds[1] inside the loop; one stack slot is reused here (no stackalloc in a loop).
            b3ShapeId* shapeIds = stackalloc b3ShapeId[1];
            for (int i = 0; i < m_count; ++i)
            {
                int count = b3Body_GetShapes(m_bodyIds[i], shapeIds, 1);
                for (int j = 0; j < count; ++j)
                {
                    b3Shape_ApplyWind(shapeIds[j], wind, m_drag, m_lift, 10.0f, true);
                }
            }

            b3Vec3 rand = RandomVec3(V3(-0.3f, -0.3f, -0.3f), V3(0.3f, 0.3f, 0.3f));
            m_noise = b3Lerp(m_noise, rand, 0.05f);

            b3Pos p1 = V3(0.0f, 0.5f, 0.0f);
            b3Pos p2 = p1 + b3MulSV(0.2f, wind);
            DrawArrow(p1, p2, MakeColor(b3_colorFuchsia));
        }
    }

    const int m_maxCount = 60;

    ShapeType m_shapeType;
    b3Vec3 m_wind;
    float m_drag;
    float m_lift;
    b3Vec3 m_noise;
    b3BodyId m_groundId;
    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_maxCount];
    int m_count;
}

public unsafe class WindDrop : Sample
{
    public WindDrop(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-45.0f, 15.0f, 20.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(15.0f);

        m_drag = 1.0f;
        m_lift = 4.0f;

        // Need this to be false for debug draw to work
        m_stepWhilePaused = false;

        float radius = 0.1f;
        // b3BoxHull box = b3MakeBoxHull( 0.25f * radius, 1.25f * radius, 0.25f * radius );
        b3BoxHull box = b3MakeBoxHull(4.0f * radius, 0.1f * radius, 4.0f * radius);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 2.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.linearVelocity = V3(0.0f, 0.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.25f);
        bodyDef.gravityScale = 0.5f;

        bodyDef.position = V3(0.0f, 10.0f, 0.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        m_shapeId = b3CreateHullShape(bodyId, in shapeDef, in box._base);
    }

    public override void Step()
    {
        bool shouldStep = m_context.pause == false || m_context.singleStep > 0;
        base.Step();

        if (shouldStep == true)
        {
            b3Shape_ApplyWind(m_shapeId, b3Vec3_zero, m_drag, m_lift, 10.0f, true);
        }
    }

    float m_drag;
    float m_lift;
    b3ShapeId m_shapeId;
}

public unsafe class WindFlap : Sample
{
    public WindFlap(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-35.0f, 15.0f, 65.0f, V3(0.0f, 5.0f, 10.0f));
        }

        AddGroundBox(50.0f);

        m_drag = 1.0f;
        m_lift = 2.0f;

        // Need this to be false for debug draw to work
        m_stepWhilePaused = false;

        float a = 0.4f;
        // b3BoxHull box = b3MakeBoxHull( 0.25f * radius, 1.25f * radius, 0.25f * radius );
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, -a), center2 = V3(0.0f, 0.0f, a), radius = 0.25f * a };
        // b3BoxHull box = b3MakeBoxHull( 2.0f * a, 0.01f, a );
        b3Transform wingTransform1 = T(b3Vec3_zero, b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.1f));
        b3BoxHull box1 = b3MakeTransformedBoxHull(2.0f * a, 0.01f, a, wingTransform1);
        b3Transform wingTransform2 = T(b3Vec3_zero, b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.1f));
        b3BoxHull box2 = b3MakeTransformedBoxHull(2.0f * a, 0.01f, a, wingTransform2);

        float y = 20.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        // bodyDef.gravityScale = 0.5f;

        shapeDef.density = 5.0f;
        bodyDef.position = V3(-2.0f * a, y, 0.0f);
        b3BodyId wingBodyId1 = b3CreateBody(m_worldId, in bodyDef);
        m_shapeId1 = b3CreateHullShape(wingBodyId1, in shapeDef, in box1._base);

        bodyDef.position = V3(2.0f * a, y, 0.0f);
        b3BodyId wingBodyId2 = b3CreateBody(m_worldId, in bodyDef);
        m_shapeId2 = b3CreateHullShape(wingBodyId2, in shapeDef, in box2._base);

        bodyDef.position = V3(0.0f, y, 0.0f);
        // bodyDef.type = b3_staticBody;
        b3BodyId torsoBodyId = b3CreateBody(m_worldId, in bodyDef);

        shapeDef.density = 10.0f;
        m_torsoShapeId = b3CreateCapsuleShape(torsoBodyId, in shapeDef, in capsule);

        b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
        jointDef._base.drawScale = 0.1f;
        jointDef._base.bodyIdA = torsoBodyId;
        jointDef._base.localFrameA.p = V3(0.0f, 0.0f, 0.0f);
        jointDef._base.bodyIdB = wingBodyId1;
        jointDef._base.localFrameB.p = V3(2.0f * a, 0.0f, 0.0f);
        jointDef.enableSpring = true;
        jointDef.hertz = 6.0f;
        jointDef.dampingRatio = 0.5f;
        jointDef.enableLimit = true;
        jointDef.lowerAngle = -30.0f * B3_PI / 180.0f;
        jointDef.upperAngle = 30.0f * B3_PI / 180.0f;
        m_jointId1 = b3CreateRevoluteJoint(m_worldId, in jointDef);

        jointDef._base.bodyIdB = wingBodyId2;
        jointDef._base.localFrameB.p = V3(-2.0f * a, 0.0f, 0.0f);
        m_jointId2 = b3CreateRevoluteJoint(m_worldId, in jointDef);

        b3FilterJointDef filterDef = b3DefaultFilterJointDef();
        filterDef._base.bodyIdA = wingBodyId1;
        filterDef._base.bodyIdB = wingBodyId2;
        b3CreateFilterJoint(m_worldId, in filterDef);

        m_time = 0.0f;
    }

    public override void Step()
    {
        bool shouldStep = m_context.pause == false || m_context.singleStep > 0;
        base.Step();

        if (shouldStep == true)
        {
            float maxSpeed = 10.0f;
            bool wake = false;
            b3Shape_ApplyWind(m_shapeId1, b3Vec3_zero, m_drag, m_lift, maxSpeed, wake);
            b3Shape_ApplyWind(m_shapeId2, b3Vec3_zero, m_drag, m_lift, maxSpeed, wake);
            // b3Shape_ApplyWind( m_torsoShapeId, b3Vec3_zero, m_drag, m_lift, maxSpeed, wake );

            float angle = b3Sin(10.0f * m_time);
            b3RevoluteJoint_SetTargetAngle(m_jointId1, angle);
            b3RevoluteJoint_SetTargetAngle(m_jointId2, -angle);

            m_time += m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        }
    }

    float m_time;
    float m_drag;
    float m_lift;
    b3ShapeId m_shapeId1;
    b3ShapeId m_shapeId2;
#pragma warning disable CS0414 // kept from the C sample (only used by the commented-out torso wind)
    b3ShapeId m_torsoShapeId;
#pragma warning restore CS0414
    b3JointId m_jointId1;
    b3JointId m_jointId2;
}

static class SampleShapesRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Shapes", "Inclined Plane", c => new InclinedPlane(c));
        SampleRegistry.RegisterSample("Shapes", "Rolling Resistance", c => new RollingResistance(c));
        SampleRegistry.RegisterSample("Shapes", "High Resistance", c => new HighResistance(c));
        SampleRegistry.RegisterSample("Shapes", "Isotropic Friction", c => new IsotropicFriction(c));
        SampleRegistry.RegisterSample("Shapes", "Slide Twist", c => new SlideTwist(c));
        SampleRegistry.RegisterSample("Shapes", "Static Invoke", c => new StaticInvoke(c));
        SampleRegistry.RegisterSample("Shapes", "Conveyor Belt", c => new ConveyorBelt(c));
        SampleRegistry.RegisterSample("Shapes", "Conveyor Mesh", c => new ConveyorMesh(c));
        SampleRegistry.RegisterSample("Shapes", "Wind", c => new Wind(c));
        SampleRegistry.RegisterSample("Shapes", "Wind Drop", c => new WindDrop(c));
        SampleRegistry.RegisterSample("Shapes", "Wind Flap", c => new WindFlap(c));
    }
#pragma warning restore CA2255
}
