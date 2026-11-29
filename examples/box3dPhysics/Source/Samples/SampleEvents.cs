// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_events.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Events;

public unsafe class SensorVisit : Sample
{
    public SensorVisit(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 20.0f, V3(0.0f, 5.0f, 0.0f));
        }

        // Visitor
        b3BoxHull dynamicBox = b3MakeBoxHull(0.5f, 0.5f, 0.5f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 12.5f, 0.0f);
        b3BodyId dynamicBody = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableSensorEvents = true;
        b3CreateHullShape(dynamicBody, in shapeDef, in dynamicBox._base);

        // Sensor
        b3BoxHull sensorBox = b3MakeBoxHull(2.0f, 2.0f, 2.0f);

        bodyDef.type = b3_kinematicBody;
        bodyDef.position = V3(0.0f, 2.0f, 0.0f);
        b3BodyId sensorBody = b3CreateBody(m_worldId, in bodyDef);
        shapeDef.isSensor = true;
        shapeDef.enableSensorEvents = true;
        m_sensorShapeId = b3CreateHullShape(sensorBody, in shapeDef, in sensorBox._base);
    }

    public override void Render()
    {
        DrawGroundGrid(10);
        base.Render();
    }

    public override void Step()
    {
        base.Step();

        b3SensorEvents events = b3World_GetSensorEvents(m_worldId);

        for (int i = 0; i < events.beginCount; ++i)
        {
            b3SensorBeginTouchEvent* @event = events.beginEvents + i;
            if (B3_ID_EQUALS(@event->sensorShapeId, m_sensorShapeId))
            {
                b3BodyId bodyId = b3Shape_GetBody(@event->visitorShapeId);
                b3DestroyBody(bodyId);
                break;
            }
        }
    }

    b3ShapeId m_sensorShapeId;
}

public unsafe class HitEvent : Sample
{
    public const int e_maxEvents = 32;

    public HitEvent(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 100.0f, V3(0.0f, 5.0f, 0.0f));
        }

        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in groundDef);

            const int materialCount = 6;
            m_gridMesh = b3CreateGridMesh(20, 20, 8.0f, materialCount, true);
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();

            b3SurfaceMaterial* materials = stackalloc b3SurfaceMaterial[materialCount];
            for (int i = 0; i < materialCount; ++i)
            {
                materials[i] = b3DefaultSurfaceMaterial();
                materials[i].userMaterialId = (ulong)(i + 1);
            }

            groundShapeDef.materials = materials;
            groundShapeDef.materialCount = materialCount;

            b3CreateMeshShape(groundId, in groundShapeDef, in *m_gridMesh, b3Vec3_one);
            // b3BoxHull groundBox = b3MakeTransformedBoxHull( 80.0f, 1.0f, 80.0f, { { 0.0f, -1.0f, 0.0f }, b3Quat_identity } );
            // b3CreateHullShape( groundId, &shapeDef, &groundBox.base );
        }

        b3WeldJointDef jointDef = b3DefaultWeldJointDef();
        jointDef.angularHertz = 10.0f;
        jointDef.angularDampingRatio = 2.0f;

        float r = 0.75f;
        float y = r;
        float l = 1.5f;
        float offset = 0.05f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableHitEvents = true;
        shapeDef.baseMaterial.rollingResistance = 0.2f;
        shapeDef.baseMaterial.userMaterialId = 42;
        shapeDef.updateBodyMass = false;

        b3Vec3 origin = V3(0.0f, 0.0f, 0.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = b3OffsetPos(b3Pos_zero, origin);

        b3BodyId prevBodyId = default;
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
        int shapeCount = 22;
        float velocityScale = 0.5f;
        int shapesPerBody = 3;

        for (int i = 0; i < shapeCount; ++i)
        {
            b3Capsule capsule = new b3Capsule { center1 = V3(offset, y, 0.0f), center2 = V3(0.0f, y + l, -offset), radius = r };
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);

            if ((i + 1) % shapesPerBody == 0 || i == shapeCount - 1)
            {
                b3Body_ApplyMassFromShapes(bodyId);

                b3Pos center = b3Body_GetWorldCenter(bodyId);
                b3Vec3 omega = V3(0.0f, 0.0f, -1.0f * velocityScale);
                b3Vec3 v = b3Cross(omega, b3SubPos(center, b3OffsetPos(b3Pos_zero, origin)));
                b3Body_SetAngularVelocity(bodyId, omega);
                b3Body_SetLinearVelocity(bodyId, v);

                if (i < shapeCount - 1)
                {
                    prevBodyId = bodyId;

                    if (i < shapeCount - 1)
                    {
                        bodyId = b3CreateBody(m_worldId, in bodyDef);

                        if (B3_IS_NON_NULL(prevBodyId))
                        {
                            jointDef._base.bodyIdA = prevBodyId;
                            jointDef._base.bodyIdB = bodyId;
                            jointDef._base.localFrameA.p = V3(0.0f, y + l + r, 0.0f);
                            jointDef._base.localFrameB.p = V3(0.0f, y + l + r, 0.0f);

                            b3CreateWeldJoint(m_worldId, in jointDef);
                        }

                        velocityScale *= 0.75f;
                    }
                }
            }

            y += l + 2.0f * r;
            r = 0.95f * r;
            offset = -offset;
        }

        m_eventCount = 0;
    }

    public override void Dispose()
    {
        if (m_gridMesh != null)
        {
            b3DestroyMesh(m_gridMesh);
            m_gridMesh = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 0.1f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 4.0f);

        for (int i = 0; i < m_eventCount; ++i)
        {
            // void DrawLine(Scene * Scene, b3Vector3 Vertex1, b3Vector3 Vertex2, b3Color Color);
            // void DrawPoint(Scene * Scene, b3Vector3 Point, b3Color Color, float Size);

            b3Pos p1 = m_events[i].point;
            b3Pos p2 = b3OffsetPos(p1, -m_events[i].approachSpeed * m_events[i].normal);

            DrawPoint(p1, 10.0f, MakeColor(b3_colorYellow));
            DrawLine(p1, p2, MakeColor(b3_colorYellow));
            DrawString3D(p1, MakeColor(b3_colorWhite), CFormat.Format("%.1f, %d", m_events[i].approachSpeed,
                         (int)m_events[i].userMaterialIdA));
        }

        DrawTextLine("event count = %d", m_eventCount);
    }

    public override void Step()
    {
        base.Step();

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);
        for (int i = 0; i < events.hitCount && m_eventCount < e_maxEvents; ++i)
        {
            m_events[m_eventCount] = events.hitEvents[i];
            m_eventCount += 1;
        }
    }

    const int m_maxEvents = 32;
    b3MeshData* m_gridMesh;
    b3ContactHitEvent[] m_events = new b3ContactHitEvent[m_maxEvents];
    int m_eventCount;
}

public unsafe class MoveEvent : Sample
{
    public MoveEvent(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 40.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(40.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3Pos pivot = V3(0.0f, 1.0f, 0.0f);
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = pivot;
        bodyDef.name = "big box";
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        m_localPivot = b3Body_GetLocalPoint(m_bodyId, pivot);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableHitEvents = true;
        b3BoxHull dynamicBox = b3MakeTransformedBoxHull(0.5f, 10.0f, 0.5f, T(V3(0.0f, 10.0f, 0.0f), b3Quat_identity));
        b3CreateHullShape(m_bodyId, in shapeDef, in dynamicBox._base);

        b3Pos center = b3Body_GetWorldCenter(m_bodyId);

        b3Vec3 r = b3SubPos(pivot, center);
        float rr = b3LengthSquared(r);
        if (rr > 0.0f)
        {
            b3Vec3 v = V3(-10.0f, 0.0f, 0.0f);
            b3Vec3 omega = (1.0f / rr) * b3Cross(v, r);
            b3Body_SetAngularVelocity(m_bodyId, omega);
            b3Body_SetLinearVelocity(m_bodyId, v);
        }
    }

    public override void Render()
    {
        base.Render();

        b3Vec3 vp = b3Body_GetLocalPointVelocity(m_bodyId, m_localPivot);
        b3Vec3 v = b3Body_GetLinearVelocity(m_bodyId);
        b3Vec3 omega = b3Body_GetAngularVelocity(m_bodyId);

        DrawTextLine("vp = [%.2f, %.2f, %.2f], v = [%.2f, %.2f, %.2f], w = [%.2f, %.2f, %.2f]", vp.x, vp.y, vp.z, v.x, v.y, v.z,
                     omega.x, omega.y, omega.z);
    }

    public override void Step()
    {
        base.Step();

        b3BodyEvents moveEvents = b3World_GetBodyEvents(m_worldId);
        for (int i = 0; i < moveEvents.moveCount; ++i)
        {
            b3BodyId body = moveEvents.moveEvents[i].bodyId;
            if (moveEvents.moveEvents[i].fellAsleep)
            {
                DrawTextLine("%s fell asleep", b3Body_GetName(body));
            }
            else
            {
                DrawTextLine("%s moved", b3Body_GetName(body));
            }
        }
    }

    b3BodyId m_bodyId;
    b3Vec3 m_localPivot;
}

// This sample shows how to break joints when the internal reaction force becomes large. Instead of polling, this uses events.
public unsafe class JointEvent : Sample
{
    public const int e_count = 6;

    public JointEvent(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 40.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        for (int i = 0; i < e_count; ++i)
        {
            m_jointIds[i] = b3_nullJointId;
        }

        b3Vec3 position = V3(-12.5f, 10.0f, 0.0f);
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.enableSleep = false;

        b3BoxHull box = b3MakeBoxHull(1.0f, 1.0f, 0.5f);

        int index = 0;

        float forceThreshold = 3000.0f;
        float torqueThreshold = 10000.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;

        // distance joint
        {
            B3_ASSERT(index < e_count);

            bodyDef.position = b3OffsetPos(b3Pos_zero, position);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            float length = 2.0f;
            b3Pos pivot1 = V3(position.x, position.y + 1.0f + length, 0.0f);
            b3Pos pivot2 = V3(position.x, position.y + 1.0f, 0.0f);
            b3DistanceJointDef jointDef = b3DefaultDistanceJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot1);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot2);
            jointDef.length = length;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)index;
            m_jointIds[index] = b3CreateDistanceJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++index;

        // motor joint (#if 0 in the C sample)
        m_jointIds[index] = default;

        position.x += 5.0f;
        ++index;

        // prismatic joint
        {
            B3_ASSERT(index < e_count);

            bodyDef.position = b3OffsetPos(b3Pos_zero, position);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)index;
            m_jointIds[index] = b3CreatePrismaticJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++index;

        // revolute joint
        {
            B3_ASSERT(index < e_count);

            bodyDef.position = b3OffsetPos(b3Pos_zero, position);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)index;
            m_jointIds[index] = b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++index;

        // weld joint
        {
            B3_ASSERT(index < e_count);

            bodyDef.position = b3OffsetPos(b3Pos_zero, position);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3WeldJointDef jointDef = b3DefaultWeldJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef.angularHertz = 2.0f;
            jointDef.angularDampingRatio = 0.5f;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)index;
            m_jointIds[index] = b3CreateWeldJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++index;

        // wheel joint (#if 0 in the C sample)
        m_jointIds[index] = default;

        position.x += 5.0f;
        ++index;
    }

    public override void Step()
    {
        base.Step();

        // Process joint events
        b3JointEvents events = b3World_GetJointEvents(m_worldId);
        for (int i = 0; i < events.count; ++i)
        {
            // Destroy the joint if it is still valid
            b3JointEvent* @event = events.jointEvents + i;

            if (b3Joint_IsValid(@event->jointId))
            {
                int index = (int)(nint)@event->userData;
                B3_ASSERT(0 <= index && index < e_count);
                b3DestroyJoint(@event->jointId, true);
                m_jointIds[index] = b3_nullJointId;
            }
        }
    }

    b3JointId[] m_jointIds = new b3JointId[e_count];
}

public struct BodyUserData
{
    public int index;
}

// This shows how to use contact events to transfer shapes from one body to another.
public unsafe class ContactEvent : Sample
{
    public const int e_count = 200;

    public ContactEvent(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 35.0f, 60.0f, b3Pos_zero);
        }

        // Body user data must stay at a fixed address: the bodies keep pointers into it.
        m_bodyUserData = (BodyUserData*)NativeMemory.AllocZeroed((nuint)m_capacity, (nuint)sizeof(BodyUserData));

        m_groundExtent = 80.0f;
        b3BodyId groundId = AddGroundBox(m_groundExtent);

        // The walls live on their own body so a contact can be told apart from the floor. The player
        // rides on the floor at all times, so treating every non-debris body as a wall would strip
        // each pickup the moment it dragged along the ground.
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "walls";
            m_wallsId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            float extent = m_groundExtent + 0.5f;
            float height = 5.0f;
            float thickness = 0.5f;

            b3BoxHull wall = b3MakeTransformedBoxHull(thickness, height, extent, T(V3(extent, height, 0.0f), b3Quat_identity));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);

            wall = b3MakeTransformedBoxHull(thickness, height, extent, T(V3(-extent, height, 0.0f), b3Quat_identity));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);

            wall = b3MakeTransformedBoxHull(extent, height, thickness, T(V3(0.0f, height, extent), b3Quat_identity));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);

            wall = b3MakeTransformedBoxHull(extent, height, thickness, T(V3(0.0f, height, -extent), b3Quat_identity));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);
        }

        // Player
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.name = "player";
            bodyDef.position = V3(0.0f, 1.0f, 0.0f);
            bodyDef.angularDamping = 0.1f;
            bodyDef.enableSleep = false;
            m_playerId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            // Contact events fire when either shape enables them, so opting in the player alone
            // still reports every collision it has while debris hitting debris stays silent.
            shapeDef.enableContactEvents = true;

            // Friction is what turns the drive torque into motion
            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            shapeDef.baseMaterial.customColor = b3MakeDebugColor(b3_colorPlum, b3_debugMaterialMetallic);

            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 1.0f };
            m_coreShapeId = b3CreateSphereShape(m_playerId, in shapeDef, in sphere);

            m_torque = 30000.0f;

            b3MotorJointDef jointDef = b3DefaultMotorJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_playerId;
            jointDef._base.collideConnected = true;
            jointDef.maxVelocityTorque = m_torque;
            m_motorId = b3CreateMotorJoint(m_worldId, in jointDef);
        }

        for (int i = 0; i < e_count; ++i)
        {
            m_debrisIds[i] = b3_nullBodyId;
            m_bodyUserData[i].index = i;
        }

        b3AABB bounds = b3Body_ComputeAABB(m_playerId);
        b3Vec3 extents = b3AABB_Extents(bounds);
        float mass = b3Body_GetMass(m_playerId);
        m_massExtent = (mass / 3.0f) * (extents.x + extents.y + extents.z);
        m_wait = 0.5f;
    }

    public override void Dispose()
    {
        base.Dispose();

        // Freed after the world, which holds pointers into it as body user data.
        if (m_bodyUserData != null)
        {
            NativeMemory.Free(m_bodyUserData);
            m_bodyUserData = null;
        }
    }

    void SpawnDebris()
    {
        int index = -1;
        for (int i = 0; i < e_count; ++i)
        {
            if (B3_IS_NULL(m_debrisIds[i]))
            {
                index = i;
                break;
            }
        }

        if (index == -1)
        {
            return;
        }

        float a = m_groundExtent - 2.0f;
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = RandomPos(V3(-a, 1.0f, -a), V3(a, 6.0f, a));
        bodyDef.rotation = RandomQuat();
        bodyDef.linearVelocity = RandomVec3Uniform(-2.0f, 2.0f);
        bodyDef.angularVelocity = RandomVec3Uniform(-1.0f, 1.0f);
        bodyDef.userData = m_bodyUserData + index;
        m_debrisIds[index] = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.restitution = 0.3f;

        if ((index + 1) % 3 == 0)
        {
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            b3CreateSphereShape(m_debrisIds[index], in shapeDef, in sphere);
        }
        else if ((index + 1) % 2 == 0)
        {
            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -0.25f, 0.0f), center2 = V3(0.0f, 0.25f, 0.0f), radius = 0.25f };
            b3CreateCapsuleShape(m_debrisIds[index], in shapeDef, in capsule);
        }
        else
        {
            b3BoxHull box = b3MakeBoxHull(0.4f, 0.6f, 0.5f);
            b3CreateHullShape(m_debrisIds[index], in shapeDef, in box._base);
        }
    }

    // Rebuild a debris shape in the player frame and destroy the body it came from
    void AttachDebris(int index)
    {
        b3BodyId debrisId = m_debrisIds[index];
        if (B3_IS_NULL(debrisId))
        {
            return;
        }

        b3WorldTransform playerTransform = b3Body_GetTransform(m_playerId);
        b3WorldTransform debrisTransform = b3Body_GetTransform(debrisId);
        b3Transform relativeTransform = b3InvMulWorldTransforms(playerTransform, debrisTransform);

        b3ShapeId shapeId;
        if (b3Body_GetShapes(debrisId, &shapeId, 1) == 0)
        {
            return;
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableContactEvents = true;
        shapeDef.baseMaterial.customColor = (uint)b3_colorGold;

        // Several shapes may land in one step, so take the mass update once at the end
        shapeDef.updateBodyMass = false;

        switch (b3Shape_GetType(shapeId))
        {
            case b3_sphereShape:
            {
                b3Sphere sphere = b3Shape_GetSphere(shapeId);
                sphere.center = b3TransformPoint(relativeTransform, sphere.center);

                b3CreateSphereShape(m_playerId, in shapeDef, in sphere);
            }
            break;

            case b3_capsuleShape:
            {
                b3Capsule capsule = b3Shape_GetCapsule(shapeId);
                capsule.center1 = b3TransformPoint(relativeTransform, capsule.center1);
                capsule.center2 = b3TransformPoint(relativeTransform, capsule.center2);

                b3CreateCapsuleShape(m_playerId, in shapeDef, in capsule);
            }
            break;

            case b3_hullShape:
            {
                // The hull is cloned and baked, so the source body can go away right after
                b3HullData* hull = b3Shape_GetHull(shapeId);
                b3CreateTransformedHullShape(m_playerId, in shapeDef, in *hull, relativeTransform, b3Vec3_one);
            }
            break;

            default:
                B3_ASSERT(false);
                break;
        }

        b3DestroyBody(debrisId);
        m_debrisIds[index] = b3_nullBodyId;
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());
        UI.SliderFloat("torque", ref m_torque, 0.0f, 60000.0f, "%.0f");
        UI.PopItemWidth();

        return true;
    }

    public override void Step()
    {
        // Drive relative to the camera so the controls hold up as the view orbits
        b3Vec2 throttle = V2(0.0f, 0.0f);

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

        b3Vec3 forward = -m_camera.GetForward();
        forward.y = 0.0f;
        forward = b3Normalize(forward);

        b3Vec3 right = m_camera.GetRight();
        right.y = 0.0f;
        right = b3Normalize(right);

        b3Vec3 direction = throttle.x * forward + throttle.y * right;
        if (b3LengthSquared(direction) > 0.0f)
        {
            b3AABB bounds = b3Body_ComputeAABB(m_playerId);
            b3Vec3 extents = b3AABB_Extents(bounds);
            float mass = b3Body_GetMass(m_playerId);
            float massExtent = (mass / 3.0f) * (extents.x + extents.y + extents.z);
            float scale = massExtent / m_massExtent;

            // Rolling without slipping spins about up cross velocity
            b3Vec3 axis = b3Cross(b3Vec3_axisY, b3Normalize(direction));
            float speed = 5.0f;
            b3MotorJoint_SetMaxVelocityTorque(m_motorId, scale * m_torque);
            b3MotorJoint_SetAngularVelocity(m_motorId, speed * axis);
        }
        else
        {
            b3MotorJoint_SetAngularVelocity(m_motorId, b3Vec3_zero);
        }

        base.Step();

        int* debrisToAttach = stackalloc int[e_count];
        b3ShapeId* shapesToDestroy = stackalloc b3ShapeId[e_count];
        int attachCount = 0;
        int destroyCount = 0;

        b3ContactEvents contactEvents = b3World_GetContactEvents(m_worldId);
        for (int i = 0; i < contactEvents.beginCount; ++i)
        {
            b3ContactBeginTouchEvent @event = contactEvents.beginEvents[i];

            b3ShapeId playerShapeId = @event.shapeIdA;
            b3ShapeId otherShapeId = @event.shapeIdB;
            if (B3_ID_EQUALS(b3Shape_GetBody(playerShapeId), m_playerId) == false)
            {
                playerShapeId = @event.shapeIdB;
                otherShapeId = @event.shapeIdA;
            }

            // Only the player enables contact events, so one side is always the player
            B3_ASSERT(B3_ID_EQUALS(b3Shape_GetBody(playerShapeId), m_playerId));

            b3BodyId otherBodyId = b3Shape_GetBody(otherShapeId);
            BodyUserData* userData = (BodyUserData*)b3Body_GetUserData(otherBodyId);

            if (userData != null)
            {
                if (attachCount < e_count)
                {
                    debrisToAttach[attachCount] = userData->index;
                    attachCount += 1;
                }
            }
            else if (B3_ID_EQUALS(otherBodyId, m_wallsId) && B3_ID_EQUALS(playerShapeId, m_coreShapeId) == false)
            {
                // An accreted shape scraped a wall. The core is exempt or the player would dissolve.
                bool found = false;
                for (int j = 0; j < destroyCount; ++j)
                {
                    if (B3_ID_EQUALS(playerShapeId, shapesToDestroy[j]))
                    {
                        found = true;
                        break;
                    }
                }

                // Avoid double deletion
                if (found == false && destroyCount < e_count)
                {
                    shapesToDestroy[destroyCount] = playerShapeId;
                    destroyCount += 1;
                }
            }
        }

        for (int i = 0; i < attachCount; ++i)
        {
            AttachDebris(debrisToAttach[i]);
        }

        for (int i = 0; i < destroyCount; ++i)
        {
            bool updateMass = false;
            b3DestroyShape(shapesToDestroy[i], updateMass);
        }

        if (attachCount > 0 || destroyCount > 0)
        {
            b3Body_ApplyMassFromShapes(m_playerId);
        }

        if (m_context.hertz > 0.0f && m_context.pause == false)
        {
            m_wait -= 1.0f / m_context.hertz;
            if (m_wait < 0.0f)
            {
                SpawnDebris();
                m_wait += 0.5f;
            }
        }

        DrawTextLine("move using WASD");
        DrawTextLine("player shape count = %d", b3Body_GetShapeCount(m_playerId));
    }

    const int m_capacity = 200;
    b3BodyId m_playerId;
    b3JointId m_motorId;
    b3BodyId m_wallsId;
    b3ShapeId m_coreShapeId;
    b3BodyId[] m_debrisIds = new b3BodyId[m_capacity];
    BodyUserData* m_bodyUserData;
    float m_groundExtent;
    float m_massExtent;
    float m_torque;
    float m_wait;
}

public unsafe class PersistentContact : Sample
{
    public PersistentContact(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 40.0f, V3(0.0f, 5.0f, 0.0f));
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
            m_meshData = b3CreateGridMesh(20, 20, 2.0f, 2, true);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateMeshShape(groundId, in shapeDef, in *m_meshData, b3Vec3_one);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-18.0f, 1.0f, 0.5f);
            bodyDef.linearVelocity = V3(4.0f, 0.0f, 0.0f);

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 20.0f;
            shapeDef.enableContactEvents = true;
            shapeDef.baseMaterial.rollingResistance = 0.01f;
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            b3CreateSphereShape(bodyId, in shapeDef, in sphere);
        }

        m_contactId = b3_nullContactId;
    }

    public override void Dispose()
    {
        if (m_meshData != null)
        {
            b3DestroyMesh(m_meshData);
            m_meshData = null;
        }
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);
        for (int i = 0; i < events.beginCount && i < 1; ++i)
        {
            m_contactId = events.beginEvents[i].contactId;
        }

        for (int i = 0; i < events.endCount; ++i)
        {
            if (B3_ID_EQUALS(m_contactId, events.endEvents[i].contactId))
            {
                m_contactId = b3_nullContactId;
                break;
            }
        }

        if (B3_IS_NON_NULL(m_contactId) && b3Contact_IsValid(m_contactId))
        {
            b3ContactData data = b3Contact_GetData(m_contactId);
            b3Pos centerOfMass = b3Body_GetWorldCenter(b3Shape_GetBody(data.shapeIdA));

            for (int i = 0; i < data.manifoldCount; ++i)
            {
                b3Manifold* manifold = data.manifolds + i;
                b3Vec3 normal = manifold->normal;
                for (int j = 0; j < manifold->pointCount; ++j)
                {
                    ref b3ManifoldPoint manifoldPoint = ref manifold->points[j];
                    b3Pos p1 = b3OffsetPos(centerOfMass, manifoldPoint.anchorA);
                    b3Pos p2 = b3OffsetPos(p1, manifoldPoint.totalNormalImpulse * normal);
                    DrawLine(p1, p2, MakeColor(b3_colorCrimson));
                    DrawPoint(p1, 6.0f, MakeColor(b3_colorCrimson));
                    DrawString3D(p1, MakeColor(b3_colorGray), CFormat.Format("%.2f", manifoldPoint.totalNormalImpulse));
                }
            }
        }
        else
        {
            m_contactId = b3_nullContactId;
        }
    }

    b3ContactId m_contactId;
    b3MeshData* m_meshData;
}

public unsafe class SensorHits : Sample
{
    public SensorHits(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 40.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(10.0f);

        b3BodyId groundId;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "ground";

            groundId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();

            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 5.0f, T(V3(10.0f, 5.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(groundId, in shapeDef, in wallBox._base);
        }

        m_gridMesh = b3CreateGridMesh(2, 2, 5.0f, 0, true);

        // Static sensor
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "static sensor";
            bodyDef.position = V3(-4.0f, 6.0f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.5f * B3_PI);

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.isSensor = true;
            shapeDef.enableSensorEvents = true;

            m_staticSensorId = b3CreateMeshShape(bodyId, in shapeDef, in *m_gridMesh, b3Vec3_one);
        }

        // Kinematic sensor
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "kinematic sensor";
            bodyDef.type = b3_kinematicBody;
            bodyDef.position = V3(0.0f, 6.0f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.5f * B3_PI);
            bodyDef.linearVelocity = V3(0.5f, 0.0f, 0.0f);

            m_kinematicBodyId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.isSensor = true;
            shapeDef.enableSensorEvents = true;

            m_kinematicSensorId = b3CreateMeshShape(m_kinematicBodyId, in shapeDef, in *m_gridMesh, b3Vec3_one);
        }

        // Dynamic sensor
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "dynamic sensor";
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(4.0f, 1.0f, 0.0f);

            m_dynamicBodyId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.isSensor = true;
            shapeDef.enableSensorEvents = true;

            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 1.0f, 0.0f), center2 = V3(0.0f, 9.0f, 0.0f), radius = 0.1f };
            m_dynamicSensorId = b3CreateCapsuleShape(m_dynamicBodyId, in shapeDef, in capsule);

            b3Pos pivot = b3OffsetPos(bodyDef.position, V3(0.0f, 6.0f, 0.0f));
            b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_dynamicBodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(m_dynamicBodyId, pivot);
            jointDef.enableMotor = true;
            jointDef.maxMotorForce = 1000.0f;
            jointDef.motorSpeed = 0.5f;

            m_jointId = b3CreatePrismaticJoint(m_worldId, in jointDef);
        }

        m_beginCount = 0;
        m_endCount = 0;
        m_bodyId = default;
        m_shapeId = default;
        m_transformCount = 0;
        m_isBullet = true;

        Launch();
    }

    public override void Dispose()
    {
        if (m_gridMesh != null)
        {
            b3DestroyMesh(m_gridMesh);
            m_gridMesh = null;
        }
        base.Dispose();
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
        }

        m_transformCount = 0;
        m_beginCount = 0;
        m_endCount = 0;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(-26.7f, 6.0f, 0.0f);
        float speed = RandomFloatRange(200.0f, 300.0f);
        bodyDef.linearVelocity = V3(speed, 0.0f, 0.0f);
        bodyDef.isBullet = m_isBullet;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableSensorEvents = true;
        shapeDef.baseMaterial.friction = 0.8f;
        shapeDef.baseMaterial.rollingResistance = 0.01f;
        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.25f };
        m_shapeId = b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);
    }

    public override bool DrawControls()
    {
        UI.Checkbox("Bullet", ref m_isBullet);

        if (UI.Button("Launch") || IsKeyDown(KEY_B))
        {
            Launch();
        }

        return true;
    }

    void CollectTransforms(b3ShapeId sensorShapeId)
    {
        const int capacity = 5;
        b3ShapeId* visitorIds = stackalloc b3ShapeId[capacity];
        int count = b3Shape_GetSensorData(sensorShapeId, visitorIds, capacity);

        for (int i = 0; i < count && m_transformCount < m_transformCapacity; ++i)
        {
            b3BodyId sensorBodyId = b3Shape_GetBody(sensorShapeId);
            b3WorldTransform t = b3Body_GetTransform(sensorBodyId);
            t.p = b3Body_GetWorldCenter(sensorBodyId);
            m_transforms[m_transformCount] = t;
            m_transformCount += 1;
        }
    }

    public override void Step()
    {
        b3Pos p = b3Body_GetPosition(m_kinematicBodyId);
        if (p.x > 1.0f)
        {
            b3Body_SetLinearVelocity(m_kinematicBodyId, V3(-0.5f, 0.0f, 0.0f));
        }
        else if (p.x < -1.0f)
        {
            b3Body_SetLinearVelocity(m_kinematicBodyId, V3(0.5f, 0.0f, 0.0f));
        }

        float x = b3PrismaticJoint_GetTranslation(m_jointId);
        if (x > 1.0f)
        {
            b3PrismaticJoint_SetMotorSpeed(m_jointId, -0.5f);
        }
        else if (x < -1.0f)
        {
            b3PrismaticJoint_SetMotorSpeed(m_jointId, 0.5f);
        }

        base.Step();

        for (int i = 0; i < m_transformCount; ++i)
        {
            DrawAxes(m_transforms[i], 0.1f);
        }

        b3SensorEvents sensorEvents = b3World_GetSensorEvents(m_worldId);
        m_beginCount += sensorEvents.beginCount;
        m_endCount += sensorEvents.endCount;

        for (int i = 0; i < sensorEvents.beginCount; ++i)
        {
            b3SensorBeginTouchEvent* @event = sensorEvents.beginEvents + i;
            CollectTransforms(@event->sensorShapeId);
        }

        DrawTextLine("begin touch count = %d", m_beginCount);
        DrawTextLine("end touch count = %d", m_endCount);
    }

    b3MeshData* m_gridMesh;

    b3ShapeId m_staticSensorId;
    b3ShapeId m_kinematicSensorId;
    b3ShapeId m_dynamicSensorId;

    b3BodyId m_kinematicBodyId;
    b3BodyId m_dynamicBodyId;
    b3JointId m_jointId;

    b3BodyId m_bodyId;
    b3ShapeId m_shapeId;

    const int m_transformCapacity = 20;
    int m_transformCount;
    b3WorldTransform[] m_transforms = new b3WorldTransform[m_transformCapacity];

    bool m_isBullet;
    int m_beginCount;
    int m_endCount;
}

static class SampleEventsRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Events", "Sensor Visit", c => new SensorVisit(c));
        SampleRegistry.RegisterSample("Events", "Hit", c => new HitEvent(c));
        SampleRegistry.RegisterSample("Events", "Move", c => new MoveEvent(c));
        SampleRegistry.RegisterSample("Events", "Joint", c => new JointEvent(c));
        SampleRegistry.RegisterSample("Events", "Contact", c => new ContactEvent(c));
        SampleRegistry.RegisterSample("Events", "Persistent Contact", c => new PersistentContact(c));
        SampleRegistry.RegisterSample("Events", "Sensor Hits", c => new SensorHits(c));
    }
#pragma warning restore CA2255
}
