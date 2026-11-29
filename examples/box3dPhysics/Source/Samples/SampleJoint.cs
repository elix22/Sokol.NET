// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_joint.cpp

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Box3DSamples.Samples.Joint;

// Test the distance joint and all options
public unsafe class DistanceJoint : Sample
{
    public DistanceJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 40.0f, V3(0.0f, 10.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            m_groundId = b3CreateBody(m_worldId, in bodyDef);
        }

        m_count = 0;
        m_hertz = 5.0f;
        m_dampingRatio = 0.5f;
        m_length = 1.0f;
        m_minLength = m_length;
        m_maxLength = m_length;
        m_tensionForce = 2000.0f;
        m_compressionForce = 100.0f;
        m_enableSpring = false;
        m_enableLimit = false;

        for (int i = 0; i < m_maxCount; ++i)
        {
            m_bodyIds[i] = b3_nullBodyId;
            m_jointIds[i] = b3_nullJointId;
        }

        CreateScene(1);
    }

    void CreateScene(int newCount)
    {
        for (int i = 0; i < m_count; ++i)
        {
            b3DestroyJoint(m_jointIds[i], false);
            m_jointIds[i] = b3_nullJointId;
        }

        for (int i = 0; i < m_count; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
            m_bodyIds[i] = b3_nullBodyId;
        }

        m_count = newCount;

        float radius = 0.25f;
        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = radius };

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 20.0f;

        float yOffset = 20.0f;

        b3DistanceJointDef jointDef = b3DefaultDistanceJointDef();
        jointDef.hertz = m_hertz;
        jointDef.dampingRatio = m_dampingRatio;
        jointDef.length = m_length;
        jointDef.lowerSpringForce = -m_tensionForce;
        jointDef.upperSpringForce = m_compressionForce;
        jointDef.minLength = m_minLength;
        jointDef.maxLength = m_maxLength;
        jointDef.enableSpring = m_enableSpring;
        jointDef.enableLimit = m_enableLimit;

        b3BodyId prevBodyId = m_groundId;
        for (int i = 0; i < m_count; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.angularDamping = 1.0f;
            bodyDef.position = V3(m_length * (i + 1.0f), yOffset, 0.0f);
            m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateSphereShape(m_bodyIds[i], in shapeDef, in sphere);

            b3Pos pivotA = V3(m_length * i, yOffset, 0.0f);
            b3Pos pivotB = V3(m_length * (i + 1.0f), yOffset, 0.0f);
            jointDef._base.bodyIdA = prevBodyId;
            jointDef._base.bodyIdB = m_bodyIds[i];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(prevBodyId, pivotA);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(m_bodyIds[i], pivotB);
            m_jointIds[i] = b3CreateDistanceJoint(m_worldId, in jointDef);

            prevBodyId = m_bodyIds[i];
        }
    }

    public override bool DrawControls()
    {
        if (UI.SliderFloat("Length", ref m_length, 0.1f, 4.0f, "%3.1f"))
        {
            for (int i = 0; i < m_count; ++i)
            {
                b3DistanceJoint_SetLength(m_jointIds[i], m_length);
                b3Joint_WakeBodies(m_jointIds[i]);
            }
        }

        if (UI.Checkbox("Spring", ref m_enableSpring))
        {
            for (int i = 0; i < m_count; ++i)
            {
                b3DistanceJoint_EnableSpring(m_jointIds[i], m_enableSpring);
                b3Joint_WakeBodies(m_jointIds[i]);
            }
        }

        if (m_enableSpring)
        {
            if (UI.SliderFloat("Tension##Spring", ref m_tensionForce, 0.0f, 4000.0f))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetSpringForceRange(m_jointIds[i], -m_tensionForce, m_compressionForce);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            if (UI.SliderFloat("Compression##Spring", ref m_compressionForce, 0.0f, 200.0f))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetSpringForceRange(m_jointIds[i], -m_tensionForce, m_compressionForce);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            if (UI.SliderFloat("Hertz##Spring", ref m_hertz, 0.0f, 15.0f, "%3.1f"))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetSpringHertz(m_jointIds[i], m_hertz);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            if (UI.SliderFloat("Damping##Spring", ref m_dampingRatio, 0.0f, 4.0f, "%3.1f"))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetSpringDampingRatio(m_jointIds[i], m_dampingRatio);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            UI.Separator();
        }

        if (UI.Checkbox("Limit", ref m_enableLimit))
        {
            for (int i = 0; i < m_count; ++i)
            {
                b3DistanceJoint_EnableLimit(m_jointIds[i], m_enableLimit);
                b3Joint_WakeBodies(m_jointIds[i]);
            }
        }

        if (m_enableLimit)
        {
            if (UI.SliderFloat("Min##Limit", ref m_minLength, 0.1f, 4.0f, "%3.1f"))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetLengthRange(m_jointIds[i], m_minLength, m_maxLength);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            if (UI.SliderFloat("Max##Limit", ref m_maxLength, 0.1f, 4.0f, "%3.1f"))
            {
                for (int i = 0; i < m_count; ++i)
                {
                    b3DistanceJoint_SetLengthRange(m_jointIds[i], m_minLength, m_maxLength);
                    b3Joint_WakeBodies(m_jointIds[i]);
                }
            }

            UI.Separator();
        }

        int count = m_count;
        if (UI.SliderInt("Count", ref count, 1, m_maxCount))
        {
            CreateScene(count);
        }

        return true;
    }

    const int m_maxCount = 20;

    b3BodyId m_groundId;
    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_maxCount];
    readonly b3JointId[] m_jointIds = new b3JointId[m_maxCount];
    int m_count;
    float m_hertz;
    float m_dampingRatio;
    float m_length;
    float m_tensionForce;
    float m_compressionForce;
    float m_minLength;
    float m_maxLength;
    bool m_enableSpring;
    bool m_enableLimit;
}

public unsafe class FilterJoint : Sample
{
    public FilterJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(2.0f, 4.0f, 0.0f);
        b3BodyId bodyId1 = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        b3CreateHullShape(bodyId1, in shapeDef, in box._base);

        bodyDef.position = V3(-2.0f, 4.0f, 0.0f);
        b3BodyId bodyId2 = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(bodyId2, in shapeDef, in box._base);

        b3FilterJointDef jointDef = b3DefaultFilterJointDef();
        jointDef._base.bodyIdA = bodyId1;
        jointDef._base.bodyIdB = bodyId2;
        b3CreateFilterJoint(m_worldId, in jointDef);
    }
}

/// This test shows how to use a motor joint. A motor joint
/// can be used to animate a dynamic body. With finite motor forces
/// the body can be blocked by collision with other bodies.
public unsafe class MotorJoint : Sample
{
    public MotorJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 25.0f, V3(0.0f, 8.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position.y = -1.0f;
            groundId = b3CreateBody(m_worldId, in bodyDef);
        }

        m_transform = T(V3(0.0f, 10.0f, 0.0f), b3Quat_identity);

        // Define a target body
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.position = m_transform.p;
            m_targetId = b3CreateBody(m_worldId, in bodyDef);
        }

        // Define motorized body
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = m_transform.p;
            m_bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(1.0f, 0.25f, 0.25f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

            m_maxForce = 400000.0f;
            m_maxTorque = 500000.0f;

            b3MotorJointDef jointDef = b3DefaultMotorJointDef();
            jointDef._base.bodyIdA = m_targetId;
            jointDef._base.bodyIdB = m_bodyId;
            jointDef.linearHertz = 4.0f;
            jointDef.linearDampingRatio = 0.7f;
            jointDef.angularHertz = 4.0f;
            jointDef.angularDampingRatio = 0.7f;
            jointDef.maxSpringForce = m_maxForce;
            jointDef.maxSpringTorque = m_maxTorque;

            m_jointId = b3CreateMotorJoint(m_worldId, in jointDef);
        }

        // Define spring body
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-2.0f, 2.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3MotorJointDef jointDef = b3DefaultMotorJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = V3(-1.75f, 3.25f, 0.0f);
            jointDef._base.localFrameB.p = V3(0.25f, 0.25f, 0.0f);
            jointDef._base.collideConnected = true;
            jointDef.linearHertz = 7.5f;
            jointDef.linearDampingRatio = 0.7f;
            jointDef.angularHertz = 7.5f;
            jointDef.angularDampingRatio = 0.7f;
            jointDef.maxSpringForce = 200000.0f;
            jointDef.maxSpringTorque = 10000.0f;

            b3CreateMotorJoint(m_worldId, in jointDef);
        }

        m_speed = 0.0f;
        m_time = 0.0f;
    }

    public override bool DrawControls()
    {
        if (UI.SliderFloat("Speed", ref m_speed, -5.0f, 5.0f, "%.0f"))
        {
        }

        if (UI.SliderFloat("Max Force", ref m_maxForce, 0.0f, 1000000.0f, "%.0f"))
        {
            b3MotorJoint_SetMaxSpringForce(m_jointId, m_maxForce);
        }

        if (UI.SliderFloat("Max Torque", ref m_maxTorque, 0.0f, 1000000.0f, "%.0f"))
        {
            b3MotorJoint_SetMaxSpringTorque(m_jointId, m_maxTorque);
        }

        if (UI.Button("Apply Impulse"))
        {
            b3Body_ApplyLinearImpulseToCenter(m_bodyId, V3(100000.0f, 0.0f, 0.0f), true);
        }

        return true;
    }

    public override void Step()
    {
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;

        if (m_context.pause)
        {
            if (m_context.singleStep == 0)
            {
                timeStep = 0.0f;
            }
        }

        if (timeStep > 0.0f)
        {
            m_time += m_speed * timeStep;

            b3Pos linearOffset;
            linearOffset.x = 6.0f * MathF.Sin(2.0f * m_time);
            linearOffset.y = 10.0f + 4.0f * MathF.Sin(1.0f * m_time);
            linearOffset.z = 0.0f;

            float angularOffset = 2.0f * m_time;
            m_transform = T(linearOffset, b3MakeQuatFromAxisAngle(b3Vec3_axisZ, angularOffset));

            b3Body_SetTargetTransform(m_targetId, m_transform, timeStep, true);
        }

        DrawAxes(m_transform, 1.0f);

        base.Step();

        b3Vec3 force = b3Joint_GetConstraintForce(m_jointId);
        b3Vec3 torque = b3Joint_GetConstraintTorque(m_jointId);

        DrawTextLine("force = %3.f, torque = %3.f", b3Length(force), b3Length(torque));
    }

    b3BodyId m_targetId;
    b3BodyId m_bodyId;
    b3JointId m_jointId;
    b3WorldTransform m_transform;
    float m_time;
    float m_speed;
    float m_maxForce;
    float m_maxTorque;
}

public unsafe class TopDownFriction : Sample
{
    public TopDownFriction(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 26.0f, V3(0.0f, 10.0f, 0.0f));
        }

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundId = b3CreateBody(m_worldId, in groundDef);
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeTransformedBoxHull(10.0f, 0.5f, 4.0f, T(b3Vec3_zero, b3Quat_identity));
            b3CreateHullShape(groundId, in groundShapeDef, in box._base);

            box = b3MakeTransformedBoxHull(0.5f, 10.0f, 4.0f, T(V3(-10.0f, 10.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(groundId, in groundShapeDef, in box._base);

            box = b3MakeTransformedBoxHull(0.5f, 10.0f, 4.0f, T(V3(10.0f, 10.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(groundId, in groundShapeDef, in box._base);

            box = b3MakeTransformedBoxHull(10.0f, 0.5f, 4.0f, T(V3(00.0f, 20.0f, 0.0f), b3Quat_identity));
            b3CreateHullShape(groundId, in groundShapeDef, in box._base);
        }

        b3MotorJointDef jointDef = b3DefaultMotorJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.collideConnected = true;
        jointDef.maxVelocityForce = 1000.0f;
        jointDef.maxVelocityTorque = 1000.0f;

        b3Capsule capsule = new b3Capsule { center1 = V3(-0.25f, 0.0f, 0.0f), center2 = V3(0.25f, 0.0f, 0.0f), radius = 0.25f };
        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.35f };
        b3BoxHull cube = b3MakeBoxHull(0.35f, 0.35f, 0.35f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.0f;
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.restitution = 0.8f;

        int n = 10;
        float x = -5.0f, y = 15.0f;
        for (int i = 0; i < n; ++i)
        {
            for (int j = 0; j < n; ++j)
            {
                bodyDef.position = V3(x, y, 0.0f);
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                int remainder = (n * i + j) % 4;
                if (remainder == 0)
                {
                    b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
                }
                else if (remainder == 1)
                {
                    b3CreateSphereShape(bodyId, in shapeDef, in sphere);
                }
                else
                {
                    b3CreateHullShape(bodyId, in shapeDef, in cube._base);
                }

                jointDef._base.bodyIdB = bodyId;
                b3CreateMotorJoint(m_worldId, in jointDef);

                x += 1.0f;
            }

            x = -5.0f;
            y -= 1.0f;
        }
    }

    public override bool DrawControls()
    {
        if (UI.Button("Explode"))
        {
            b3Sphere sphere = new b3Sphere { center = V3(0.0f, 10.0f, 0.0f), radius = 10.0f };
            b3ExplosionDef def = b3DefaultExplosionDef();
            def.position = V3(0.0f, 10.0f, 0.0f);
            def.radius = sphere.radius;
            def.falloff = 5.0f;
            def.impulsePerArea = 10000.0f;
            b3World_Explode(m_worldId, in def);

            DrawSolidSphere(b3WorldTransform_identity, sphere, MakeColor(b3_colorWhite));
        }

        return true;
    }
}

public unsafe class PrismaticJoint : Sample
{
    public PrismaticJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_targetTranslation = 0.0f;
        m_motorSpeed = 0.0f;
        m_motorForce = 20.0f;
        m_hertz = 2.0f;
        m_dampingRatio = 0.7f;
        m_lowerTranslation = -1.0f;
        m_upperTranslation = 1.0f;
        m_enableSpring = true;
        m_enableMotor = false;
        m_enableLimit = false;

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.gravityScale = 0.0f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3BoxHull box = b3MakeBoxHull(0.5f, 1.5f, 0.25f);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.localFrameA.p = V3(0.0f, 6.5f, 0.0f);
        jointDef._base.localFrameB.p = V3(0.0f, 1.5f, 0.0f);
        jointDef._base.constraintHertz = 120.0f;
        jointDef.enableLimit = m_enableLimit;
        jointDef.lowerTranslation = m_lowerTranslation;
        jointDef.upperTranslation = m_upperTranslation;
        jointDef.enableSpring = m_enableSpring;
        jointDef.hertz = m_hertz;
        jointDef.dampingRatio = m_dampingRatio;
        jointDef.targetTranslation = m_targetTranslation;
        jointDef.enableMotor = m_enableMotor;
        jointDef.maxMotorForce = m_motorForce;
        jointDef.motorSpeed = m_motorSpeed;

        m_jointId = b3CreatePrismaticJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Limit", ref m_enableLimit))
        {
            b3PrismaticJoint_EnableLimit(m_jointId, m_enableLimit);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableLimit)
        {
            if (UI.SliderFloat("Lower Translation", ref m_lowerTranslation, -10.0f, 10.0f, "%.1f"))
            {
                m_lowerTranslation = b3MinFloat(m_lowerTranslation, m_upperTranslation);
                b3PrismaticJoint_SetLimits(m_jointId, m_lowerTranslation, m_upperTranslation);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Upper Translation", ref m_upperTranslation, -10.0f, 10.0f, "%.1f"))
            {
                m_upperTranslation = b3MaxFloat(m_upperTranslation, m_lowerTranslation);
                b3PrismaticJoint_SetLimits(m_jointId, m_lowerTranslation, m_upperTranslation);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Motor", ref m_enableMotor))
        {
            b3PrismaticJoint_EnableMotor(m_jointId, m_enableMotor);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableMotor)
        {
            if (UI.SliderFloat("Max Force", ref m_motorForce, 0.0f, 100000.0f, "%.0f"))
            {
                b3PrismaticJoint_SetMaxMotorForce(m_jointId, m_motorForce);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Speed", ref m_motorSpeed, -10.0f, 10.0f, "%.0f"))
            {
                b3PrismaticJoint_SetMotorSpeed(m_jointId, m_motorSpeed);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Spring", ref m_enableSpring))
        {
            b3PrismaticJoint_EnableSpring(m_jointId, m_enableSpring);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSpring)
        {
            if (UI.SliderFloat("Hertz", ref m_hertz, 0.0f, 10.0f, "%.1f"))
            {
                b3PrismaticJoint_SetSpringHertz(m_jointId, m_hertz);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Damping", ref m_dampingRatio, 0.0f, 2.0f, "%.1f"))
            {
                b3PrismaticJoint_SetSpringDampingRatio(m_jointId, m_dampingRatio);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Translation", ref m_targetTranslation, -20.0f, 20.0f, "%.1f"))
            {
                b3PrismaticJoint_SetTargetTranslation(m_jointId, m_targetTranslation);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        return true;
    }

    public override void Render()
    {
        base.Render();
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
    float m_targetTranslation;
    float m_motorSpeed;
    float m_motorForce;
    float m_hertz;
    float m_dampingRatio;
    float m_lowerTranslation;
    float m_upperTranslation;
    bool m_enableSpring;
    bool m_enableMotor;
    bool m_enableLimit;
}

public unsafe class SphericalJoint : Sample
{
    public SphericalJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.gravityScale = 0.0f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 100.0f;

        b3BoxHull box = b3MakeBoxHull(0.5f, 1.5f, 0.25f);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.drawScale = 2.0f;
        jointDef._base.localFrameA.p = V3(0.0f, 6.5f, 0.0f);
        jointDef._base.localFrameB.p = V3(0.0f, 1.5f, 0.0f);
        jointDef.enableConeLimit = m_enableConeLimit;
        jointDef.coneAngle = B3_DEG_TO_RAD * m_coneAngleDegrees;
        jointDef.enableTwistLimit = m_enableTwistLimit;
        jointDef.lowerTwistAngle = B3_DEG_TO_RAD * m_lowerTwistDegrees;
        jointDef.upperTwistAngle = B3_DEG_TO_RAD * m_upperTwistDegrees;
        jointDef.enableSpring = m_enableSpring;
        jointDef.hertz = m_hertz;
        jointDef.dampingRatio = m_dampingRatio;
        jointDef.enableMotor = m_enableMotor;
        jointDef.maxMotorTorque = m_motorTorque;
        jointDef.motorVelocity = m_motorVelocity;

        m_jointId = b3CreateSphericalJoint(m_worldId, in jointDef);
    }

    // ImGui::SliderFloat3: the facade has no 3-wide slider, so it is three stacked sliders (x, y, z).
    static bool SliderFloat3(string label, ref b3Vec3 v, float min, float max, string format)
    {
        bool changed = UI.SliderFloat(label + " X", ref v.x, min, max, format);
        changed |= UI.SliderFloat(label + " Y", ref v.y, min, max, format);
        changed |= UI.SliderFloat(label + " Z", ref v.z, min, max, format);
        return changed;
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Cone Limit", ref m_enableConeLimit))
        {
            b3SphericalJoint_EnableConeLimit(m_jointId, m_enableConeLimit);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableConeLimit)
        {
            if (UI.SliderFloat("Cone Angle", ref m_coneAngleDegrees, 0.0f, 90.0f, "%.0f"))
            {
                b3SphericalJoint_SetConeLimit(m_jointId, B3_DEG_TO_RAD * m_coneAngleDegrees);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Twist Limit", ref m_enableTwistLimit))
        {
            b3SphericalJoint_EnableTwistLimit(m_jointId, m_enableTwistLimit);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableTwistLimit)
        {
            if (UI.SliderFloat("Lower Twist", ref m_lowerTwistDegrees, -180.0f, 180.0f, "%.0f"))
            {
                m_lowerTwistDegrees = b3MinFloat(m_lowerTwistDegrees, m_upperTwistDegrees);
                b3SphericalJoint_SetTwistLimits(m_jointId, B3_DEG_TO_RAD * m_lowerTwistDegrees,
                                                B3_DEG_TO_RAD * m_upperTwistDegrees);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Upper Twist", ref m_upperTwistDegrees, -180.0f, 180.0f, "%.0f"))
            {
                m_upperTwistDegrees = b3MaxFloat(m_upperTwistDegrees, m_lowerTwistDegrees);
                b3SphericalJoint_SetTwistLimits(m_jointId, B3_DEG_TO_RAD * m_lowerTwistDegrees,
                                                B3_DEG_TO_RAD * m_upperTwistDegrees);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Motor", ref m_enableMotor))
        {
            b3SphericalJoint_EnableMotor(m_jointId, m_enableMotor);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableMotor)
        {
            if (UI.SliderFloat("Max Torque", ref m_motorTorque, 0.0f, 10000.0f, "%.0f"))
            {
                b3SphericalJoint_SetMaxMotorTorque(m_jointId, m_motorTorque);
                b3Joint_WakeBodies(m_jointId);
            }

            if (SliderFloat3("Velocity", ref m_motorVelocity, -10.0f, 10.0f, "%.0f"))
            {
                b3SphericalJoint_SetMotorVelocity(m_jointId, m_motorVelocity);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Spring", ref m_enableSpring))
        {
            b3SphericalJoint_EnableSpring(m_jointId, m_enableSpring);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSpring)
        {
            if (UI.SliderFloat("Hertz", ref m_hertz, 0.0f, 10.0f, "%.1f"))
            {
                b3SphericalJoint_SetSpringHertz(m_jointId, m_hertz);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Damping", ref m_dampingRatio, 0.0f, 2.0f, "%.1f"))
            {
                b3SphericalJoint_SetSpringDampingRatio(m_jointId, m_dampingRatio);
                b3Joint_WakeBodies(m_jointId);
            }

            if (SliderFloat3("Rotation", ref m_targetRotation, -180.0f, 180.0f, "%.0f"))
            {
                b3Quat qx = b3MakeQuatFromAxisAngle(b3Vec3_axisX, B3_DEG_TO_RAD * m_targetRotation.x);
                b3Quat qy = b3MakeQuatFromAxisAngle(b3Vec3_axisY, B3_DEG_TO_RAD * m_targetRotation.y);
                b3Quat qz = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, B3_DEG_TO_RAD * m_targetRotation.z);
                b3Quat q = b3MulQuat(qz, b3MulQuat(qy, qx));
                b3SphericalJoint_SetTargetRotation(m_jointId, q);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        return true;
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
    b3Vec3 m_targetRotation = b3Vec3_zero;
    b3Vec3 m_motorVelocity = b3Vec3_zero;
    float m_motorTorque = 20.0f;
    float m_hertz = 2.0f;
    float m_dampingRatio = 0.7f;
    float m_coneAngleDegrees = 30.0f;
    float m_lowerTwistDegrees = -35.0f;
    float m_upperTwistDegrees = 35.0f;
    bool m_enableSpring = true;
    bool m_enableMotor = false;
    bool m_enableTwistLimit = false;
    bool m_enableConeLimit = false;
}

// The spherical motor velocity is relative to body A's joint frame. A kinematic base spins and the head
// motor should track the target velocity in the base's frame, not in world space.
public unsafe class SphericalMotorFrame : Sample
{
    public SphericalMotorFrame(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 12.0f, V3(0.0f, 3.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.rotation = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisY, b3Vec3_axisX);
            bodyDef.position = V3(0.0f, 2.0f, 0.0f);
            bodyDef.angularVelocity = V3(0.0f, m_baseSpeed, 0.0f);
            m_baseId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull neck = b3MakeBoxHull(1.4f, 0.3f, 0.3f);
            b3CreateHullShape(m_baseId, in shapeDef, in neck._base);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 4.0f, 0.0f);
            bodyDef.rotation = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisY, b3Vec3_axisX);
            bodyDef.gravityScale = 0.0f;
            m_headId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull head = b3MakeCubeHull(0.5f);
            b3CreateHullShape(m_headId, in shapeDef, in head._base);

            b3BoxHull nose = b3MakeOffsetBoxHull(0.1f, 0.1f, 0.25f, V3(0.0f, 0.0f, 0.75f));
            b3CreateHullShape(m_headId, in shapeDef, in nose._base);
        }

        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        jointDef._base.bodyIdA = m_baseId;
        jointDef._base.bodyIdB = m_headId;
        jointDef._base.drawScale = 1.5f;
        jointDef._base.localFrameA.p = V3(-2.0f, 0.0f, 0.0f);
        jointDef.enableMotor = true;
        jointDef.maxMotorTorque = m_motorTorque;
        jointDef.motorVelocity = m_motorVelocity;
        m_jointId = b3CreateSphericalJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        if (UI.SliderFloat("Base Speed", ref m_baseSpeed, -5.0f, 5.0f, "%.1f"))
        {
            b3Body_SetAngularVelocity(m_baseId, V3(0.0f, m_baseSpeed, 0.0f));
        }

        if (UI.SliderFloat("Max Torque", ref m_motorTorque, 0.0f, 1000.0f, "%.0f"))
        {
            b3SphericalJoint_SetMaxMotorTorque(m_jointId, m_motorTorque);
            b3Joint_WakeBodies(m_jointId);
        }

        bool changed = UI.SliderFloat("Velocity X", ref m_motorVelocity.x, -5.0f, 5.0f, "%.1f");
        changed |= UI.SliderFloat("Velocity Y", ref m_motorVelocity.y, -5.0f, 5.0f, "%.1f");
        changed |= UI.SliderFloat("Velocity Z", ref m_motorVelocity.z, -5.0f, 5.0f, "%.1f");
        if (changed)
        {
            b3SphericalJoint_SetMotorVelocity(m_jointId, m_motorVelocity);
            b3Joint_WakeBodies(m_jointId);
        }

        return true;
    }

    public override void Render()
    {
        base.Render();

        b3Vec3 relativeVelocity = b3Sub(b3Body_GetAngularVelocity(m_headId), b3Body_GetAngularVelocity(m_baseId));
        b3Vec3 localVelocity = b3InvRotateVector(b3Body_GetRotation(m_baseId), relativeVelocity);
        DrawTextLine("target = (%.2f, %.2f, %.2f)", m_motorVelocity.x, m_motorVelocity.y, m_motorVelocity.z);
        DrawTextLine("relative in base frame = (%.2f, %.2f, %.2f)", localVelocity.x, localVelocity.y,
                     localVelocity.z);
    }

    b3BodyId m_baseId;
    b3BodyId m_headId;
    b3JointId m_jointId;
    b3Vec3 m_motorVelocity = V3(0.0f, 0.0f, 1.0f);
    float m_baseSpeed = 0.0f;
    float m_motorTorque = 1000.0f;
}

public unsafe class ParallelJoint : Sample
{
    public ParallelJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_hertz = 10.0f;
        m_dampingRatio = 0.7f;
        m_maxTorque = 5000.0f;

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        {
            b3Transform transform;
            transform.p = V3(0.0f, 5.0f, -20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, 5.0f, 0.1f, transform);
            b3ShapeDef wallDef = b3DefaultShapeDef();
            b3CreateHullShape(groundId, in wallDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(0.0f, 5.0f, 20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, 5.0f, 0.1f, transform);
            b3ShapeDef wallDef = b3DefaultShapeDef();
            b3CreateHullShape(groundId, in wallDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(-20.0f, 5.0f, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 20.0f, transform);
            b3ShapeDef wallDef = b3DefaultShapeDef();
            b3CreateHullShape(groundId, in wallDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(20.0f, 5.0f, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 20.0f, transform);
            b3ShapeDef wallDef = b3DefaultShapeDef();
            b3CreateHullShape(groundId, in wallDef, in wallBox._base);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.25f * B3_PI);
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3BoxHull box = b3MakeBoxHull(0.5f, 1.5f, 0.25f);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        b3ParallelJointDef jointDef = b3DefaultParallelJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.localFrameA.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
        jointDef._base.localFrameB.q = b3InvMulQuat(bodyDef.rotation, jointDef._base.localFrameA.q);

        jointDef._base.drawScale = 2.0f;
        jointDef._base.collideConnected = true;
        jointDef.hertz = m_hertz;
        jointDef.dampingRatio = m_dampingRatio;

        m_jointId = b3CreateParallelJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        if (UI.SliderFloat("Hertz", ref m_hertz, 0.0f, 5.0f, "%.1f"))
        {
            b3ParallelJoint_SetSpringHertz(m_jointId, m_hertz);
            b3Joint_WakeBodies(m_jointId);
        }

        if (UI.SliderFloat("Damping", ref m_dampingRatio, 0.0f, 2.0f, "%.1f"))
        {
            b3ParallelJoint_SetSpringDampingRatio(m_jointId, m_dampingRatio);
            b3Joint_WakeBodies(m_jointId);
        }

        return true;
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
#pragma warning disable CS0414 // assigned but never read, as in the C++
    float m_maxTorque;
#pragma warning restore CS0414
    float m_hertz;
    float m_dampingRatio;
}

public unsafe class RevoluteJoint : Sample
{
    public RevoluteJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_targetAngle = 0.0f;
        m_motorSpeed = 0.0f;
        m_motorTorque = 5000.0f;
        m_hertz = 2.0f;
        m_dampingRatio = 0.7f;
        m_lowerDegrees = -35.0f;
        m_upperDegrees = 35.0f;
        m_enableSpring = false;
        m_enableMotor = false;
        m_enableLimit = false;

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3BoxHull box = b3MakeBoxHull(0.5f, 1.5f, 0.25f);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.localFrameA.p = V3(0.0f, 6.5f, 0.0f);
        jointDef._base.localFrameB.p = V3(0.0f, 1.5f, 0.0f);
        jointDef._base.drawScale = 2.0f;
        jointDef.enableLimit = m_enableLimit;
        jointDef.lowerAngle = B3_DEG_TO_RAD * m_lowerDegrees;
        jointDef.upperAngle = B3_DEG_TO_RAD * m_upperDegrees;
        jointDef.enableSpring = m_enableSpring;
        jointDef.hertz = m_hertz;
        jointDef.dampingRatio = m_dampingRatio;
        jointDef.enableMotor = m_enableMotor;
        jointDef.maxMotorTorque = m_motorTorque;
        jointDef.motorSpeed = m_motorSpeed;

        m_jointId = b3CreateRevoluteJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Limit", ref m_enableLimit))
        {
            b3RevoluteJoint_EnableLimit(m_jointId, m_enableLimit);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableLimit)
        {
            if (UI.SliderFloat("Lower Angle", ref m_lowerDegrees, -180.0f, 180.0f, "%.0f"))
            {
                m_lowerDegrees = b3MinFloat(m_lowerDegrees, m_upperDegrees);
                b3RevoluteJoint_SetLimits(m_jointId, B3_DEG_TO_RAD * m_lowerDegrees, B3_DEG_TO_RAD * m_upperDegrees);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Upper Angle", ref m_upperDegrees, -180.0f, 180.0f, "%.0f"))
            {
                m_upperDegrees = b3MaxFloat(m_upperDegrees, m_lowerDegrees);
                b3RevoluteJoint_SetLimits(m_jointId, B3_DEG_TO_RAD * m_lowerDegrees, B3_DEG_TO_RAD * m_upperDegrees);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Motor", ref m_enableMotor))
        {
            b3RevoluteJoint_EnableMotor(m_jointId, m_enableMotor);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableMotor)
        {
            if (UI.SliderFloat("Max Torque", ref m_motorTorque, 0.0f, 50000.0f, "%.0f"))
            {
                b3RevoluteJoint_SetMaxMotorTorque(m_jointId, m_motorTorque);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Speed", ref m_motorSpeed, -10.0f, 10.0f, "%.0f"))
            {
                b3RevoluteJoint_SetMotorSpeed(m_jointId, m_motorSpeed);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Spring", ref m_enableSpring))
        {
            b3RevoluteJoint_EnableSpring(m_jointId, m_enableSpring);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSpring)
        {
            if (UI.SliderFloat("Hertz", ref m_hertz, 0.0f, 10.0f, "%.1f"))
            {
                b3RevoluteJoint_SetSpringHertz(m_jointId, m_hertz);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Damping", ref m_dampingRatio, 0.0f, 2.0f, "%.1f"))
            {
                b3RevoluteJoint_SetSpringDampingRatio(m_jointId, m_dampingRatio);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Rotation", ref m_targetAngle, -180.0f, 180.0f, "%.0f"))
            {
                b3RevoluteJoint_SetTargetAngle(m_jointId, B3_DEG_TO_RAD * m_targetAngle);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        return true;
    }

    public override void Render()
    {
        base.Render();

        b3MassData massData = b3Body_GetMassData(m_bodyId);
        b3Vec3 angularVelocity = b3Body_GetAngularVelocity(m_bodyId);
        b3Vec3 linearVelocity = b3Body_GetLinearVelocity(m_bodyId);
        float kineticEnergy = 0.5f * b3Dot(angularVelocity, b3MulMV(massData.inertia, angularVelocity));
        kineticEnergy += 0.5f * massData.mass * b3Dot(linearVelocity, linearVelocity);
        b3Pos center = b3Body_GetWorldCenter(m_bodyId);
        b3Vec3 gravity = b3World_GetGravity(m_worldId);
        float potentialEnergy = -massData.mass * center.y * gravity.y;
        DrawTextLine("kinetic energy = %g", kineticEnergy);
        DrawTextLine("potential energy = %g", potentialEnergy);
        DrawTextLine("total energy = %g", kineticEnergy + potentialEnergy);
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
    float m_targetAngle;
    float m_motorSpeed;
    float m_motorTorque;
    float m_hertz;
    float m_dampingRatio;
    float m_lowerDegrees;
    float m_upperDegrees;
    bool m_enableSpring;
    bool m_enableMotor;
    bool m_enableLimit;
}

public unsafe class WeldJoint : Sample
{
    public WeldJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.gravityScale = 0.0f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3BoxHull box = b3MakeBoxHull(0.5f, 1.5f, 0.25f);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        b3WeldJointDef jointDef = b3DefaultWeldJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.localFrameA.p = V3(0.0f, 6.5f, 0.0f);
        jointDef._base.localFrameB.p = V3(0.0f, 1.5f, 0.0f);
        jointDef._base.constraintHertz = 240.0f;
        jointDef.linearHertz = m_linearHertz;
        jointDef.linearDampingRatio = m_linearDampingRatio;
        jointDef.angularHertz = m_angularHertz;
        jointDef.angularDampingRatio = m_angularDampingRatio;
        jointDef._base.drawScale = 2.0f;

        m_jointId = b3CreateWeldJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Linear Hertz", ref m_linearHertz, 0.0f, 10.0f, "%.1f"))
        {
            b3WeldJoint_SetLinearHertz(m_jointId, m_linearHertz);
            b3Joint_WakeBodies(m_jointId);
        }

        if (UI.SliderFloat("Linear Damping", ref m_linearDampingRatio, 0.0f, 2.0f, "%.1f"))
        {
            b3WeldJoint_SetLinearDampingRatio(m_jointId, m_linearDampingRatio);
            b3Joint_WakeBodies(m_jointId);
        }

        if (UI.SliderFloat("Angular Hertz", ref m_angularHertz, 0.0f, 10.0f, "%.1f"))
        {
            b3WeldJoint_SetAngularHertz(m_jointId, m_angularHertz);
            b3Joint_WakeBodies(m_jointId);
        }

        if (UI.SliderFloat("Angular Damping", ref m_angularDampingRatio, 0.0f, 2.0f, "%.1f"))
        {
            b3WeldJoint_SetAngularDampingRatio(m_jointId, m_angularDampingRatio);
            b3Joint_WakeBodies(m_jointId);
        }

        UI.PopItemWidth();

        return true;
    }

    public override void Render()
    {
        base.Render();
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
    float m_linearHertz = 0.0f;
    float m_linearDampingRatio = 0.0f;
    float m_angularHertz = 2.0f;
    float m_angularDampingRatio = 0.7f;
}

public unsafe class WheelJoint : Sample
{
    public WheelJoint(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(25.0f, 20.0f, 7.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_spinSpeed = 0.0f;
        m_maxSpinTorque = 20.0f;
        m_suspensionHertz = 2.0f;
        m_suspensionDampingRatio = 0.7f;
        m_lowerTranslation = -1.0f;
        m_upperTranslation = 1.0f;
        m_enableSuspension = false;
        m_enableSpinMotor = false;
        m_enableSuspensionLimit = false;

        m_enableSteering = false;
        m_steeringHertz = 1.0f;
        m_steeringDampingRatio = 0.7f;
        m_enableSteeringLimit = false;
        m_lowerSteeringDegrees = -45.0f;
        m_upperSteeringDegrees = 45.0f;
        m_maxSteeringTorque = 20.0f;
        m_targetSteeringDegrees = 0.0f;

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 2.0f, 0.0f);
        bodyDef.rotation = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisY, b3Vec3_axisZ);
        // bodyDef.gravityScale = 0.0f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3HullData* hull = b3CreateCylinder(0.25f, 0.4f, 0.0f, 12);
        // b3BoxHull box = b3MakeBoxHull( 0.5f, 1.5f, 0.25f );
        b3CreateHullShape(m_bodyId, in shapeDef, in *hull);
        b3DestroyHull(hull);

        b3WheelJointDef jointDef = b3DefaultWheelJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = m_bodyId;
        jointDef._base.localFrameA.p = V3(0.0f, 3.0f, 0.0f);
        jointDef._base.localFrameA.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisX, b3Vec3_axisY);
        jointDef._base.localFrameB.p = V3(0.0f, 0.0f, 0.0f);
        jointDef._base.localFrameB.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
        jointDef._base.collideConnected = true;
        jointDef.enableSuspensionLimit = m_enableSuspensionLimit;
        jointDef.lowerSuspensionLimit = m_lowerTranslation;
        jointDef.upperSuspensionLimit = m_upperTranslation;
        jointDef.enableSuspensionSpring = m_enableSuspension;
        jointDef.suspensionHertz = m_suspensionHertz;
        jointDef.suspensionDampingRatio = m_suspensionDampingRatio;
        jointDef.enableSpinMotor = m_enableSpinMotor;
        jointDef.maxSpinTorque = m_maxSpinTorque;
        jointDef.spinSpeed = m_spinSpeed;
        jointDef.enableSteering = m_enableSteering;
        jointDef.steeringHertz = m_steeringHertz;
        jointDef.steeringDampingRatio = m_steeringDampingRatio;
        jointDef.targetSteeringAngle = B3_PI / 180.0f * m_targetSteeringDegrees;
        jointDef.maxSteeringTorque = m_maxSteeringTorque;
        jointDef.enableSteeringLimit = m_enableSteeringLimit;
        jointDef.lowerSteeringLimit = B3_PI / 180.0f * m_lowerSteeringDegrees;
        jointDef.upperSteeringLimit = B3_PI / 180.0f * m_upperSteeringDegrees;

        m_jointId = b3CreateWheelJoint(m_worldId, in jointDef);
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Suspension Limit", ref m_enableSuspensionLimit))
        {
            b3WheelJoint_EnableSuspensionLimit(m_jointId, m_enableSuspensionLimit);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSuspensionLimit)
        {
            if (UI.SliderFloat("Min##Limit", ref m_lowerTranslation, -10.0f, 10.0f, "%.1f"))
            {
                m_lowerTranslation = b3MinFloat(m_lowerTranslation, m_upperTranslation);
                b3WheelJoint_SetSuspensionLimits(m_jointId, m_lowerTranslation, m_upperTranslation);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Max##Limit", ref m_upperTranslation, -10.0f, 10.0f, "%.1f"))
            {
                m_upperTranslation = b3MaxFloat(m_upperTranslation, m_lowerTranslation);
                b3WheelJoint_SetSuspensionLimits(m_jointId, m_lowerTranslation, m_upperTranslation);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Motor", ref m_enableSpinMotor))
        {
            b3WheelJoint_EnableSpinMotor(m_jointId, m_enableSpinMotor);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSpinMotor)
        {
            if (UI.SliderFloat("Max Torque", ref m_maxSpinTorque, 0.0f, 100.0f, "%.0f"))
            {
                b3WheelJoint_SetMaxSpinTorque(m_jointId, m_maxSpinTorque);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Speed", ref m_spinSpeed, -10.0f, 10.0f, "%.0f"))
            {
                b3WheelJoint_SetSpinMotorSpeed(m_jointId, m_spinSpeed);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Suspension Spring", ref m_enableSuspension))
        {
            b3WheelJoint_EnableSuspension(m_jointId, m_enableSuspension);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSuspension)
        {
            if (UI.SliderFloat("Hertz##Suspension", ref m_suspensionHertz, 0.0f, 10.0f, "%.1f"))
            {
                b3WheelJoint_SetSuspensionHertz(m_jointId, m_suspensionHertz);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Damping##Suspension", ref m_suspensionDampingRatio, 0.0f, 2.0f, "%.1f"))
            {
                b3WheelJoint_SetSuspensionDampingRatio(m_jointId, m_suspensionDampingRatio);
                b3Joint_WakeBodies(m_jointId);
            }
        }

        UI.Separator();

        if (UI.Checkbox("Steering", ref m_enableSteering))
        {
            b3WheelJoint_EnableSteering(m_jointId, m_enableSteering);
            b3Joint_WakeBodies(m_jointId);
        }

        if (m_enableSteering)
        {
            if (UI.SliderFloat("Hertz##Steering", ref m_steeringHertz, 0.0f, 10.0f, "%.1f"))
            {
                b3WheelJoint_SetSteeringHertz(m_jointId, m_steeringHertz);
                b3Joint_WakeBodies(m_jointId);
            }

            // Kept as in the C++ sample: this slider writes the suspension damping ratio.
            if (UI.SliderFloat("Damping##Steering", ref m_steeringDampingRatio, 0.0f, 2.0f, "%.1f"))
            {
                b3WheelJoint_SetSuspensionDampingRatio(m_jointId, m_suspensionDampingRatio);
                b3Joint_WakeBodies(m_jointId);
            }

            if (UI.SliderFloat("Degrees##Steering", ref m_targetSteeringDegrees, -90.0f, 90.0f, "%.0f"))
            {
                b3WheelJoint_SetTargetSteeringAngle(m_jointId, m_targetSteeringDegrees * B3_PI / 180.0f);
                b3Joint_WakeBodies(m_jointId);
            }

            UI.Separator();

            if (UI.Checkbox("Steering Limit", ref m_enableSteeringLimit))
            {
                b3WheelJoint_EnableSteeringLimit(m_jointId, m_enableSteeringLimit);
                b3Joint_WakeBodies(m_jointId);
            }

            if (m_enableSteeringLimit)
            {
                if (UI.SliderFloat("Min Degrees", ref m_lowerSteeringDegrees, -90.0f, 0.0f, "%.0f"))
                {
                    b3WheelJoint_SetSteeringLimits(m_jointId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                                   B3_PI / 180.0f * m_upperSteeringDegrees);
                    b3Joint_WakeBodies(m_jointId);
                }

                if (UI.SliderFloat("Max Degrees", ref m_upperSteeringDegrees, 0.0f, 90.0f, "%.0f"))
                {
                    b3WheelJoint_SetSteeringLimits(m_jointId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                                   B3_PI / 180.0f * m_upperSteeringDegrees);
                    b3Joint_WakeBodies(m_jointId);
                }
            }
        }

        return true;
    }

    public override void Render()
    {
        base.Render();

        float angle = b3WheelJoint_GetSteeringAngle(m_jointId);
        DrawTextLine("steering degrees = %.1f", 180.0f / B3_PI * angle);
    }

    b3BodyId m_bodyId;
    b3JointId m_jointId;
    float m_spinSpeed;
    float m_maxSpinTorque;
    float m_suspensionHertz;
    float m_suspensionDampingRatio;
    float m_lowerTranslation;
    float m_upperTranslation;
    bool m_enableSuspension;
    bool m_enableSpinMotor;
    bool m_enableSuspensionLimit;
    bool m_enableSteering;
    float m_steeringHertz;
    float m_steeringDampingRatio;
    bool m_enableSteeringLimit;
    float m_lowerSteeringDegrees;
    float m_upperSteeringDegrees;
    float m_maxSteeringTorque;
    float m_targetSteeringDegrees;
}

public unsafe class BallAndChain : Sample
{
    public BallAndChain(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(180.0f, 15.0f, 50.0f, V3(0.0f, -20.0f, 0.0f));
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundBody = b3CreateBody(m_worldId, in bodyDef);

        float linkRadius = 0.125f;
        float linkExtent = 0.5f;
        b3Capsule capsule = new b3Capsule { center1 = V3(-linkExtent, 0.0f, 0.0f), center2 = V3(linkExtent, 0.0f, 0.0f), radius = linkRadius };
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        int linkCount = 32;

        bodyDef.type = b3_dynamicBody;
        b3BodyId parent = groundBody;
        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        jointDef._base.localFrameA = b3Transform_identity;
        jointDef._base.localFrameB = T(V3(-linkExtent, 0.0f, 0.0f), b3Quat_identity);
        jointDef.enableMotor = true;
        jointDef.maxMotorTorque = 10.0f;

        for (int i = 0; i < linkCount; ++i)
        {
            bodyDef.position = V3((1.0f + 2.0f * i) * linkExtent, 0.0f, 0.0f);
            b3BodyId linkId = b3CreateBody(m_worldId, in bodyDef);

            b3CreateCapsuleShape(linkId, in shapeDef, in capsule);

            jointDef._base.bodyIdA = parent;
            jointDef._base.bodyIdB = linkId;
            b3CreateSphericalJoint(m_worldId, in jointDef);

            jointDef._base.localFrameA = T(V3(linkExtent, 0.0f, 0.0f), b3Quat_identity);
            parent = linkId;
        }

        float sphereRadius = 2.0f;
        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = sphereRadius };

        bodyDef.position = V3((1.0f + 2.0f * linkCount) * linkExtent + sphereRadius - linkExtent, 0.0f, 0.0f);

        b3BodyId childId = b3CreateBody(m_worldId, in bodyDef);

        b3CreateSphereShape(childId, in shapeDef, in sphere);
        jointDef._base.bodyIdA = parent;
        jointDef._base.bodyIdB = childId;
        jointDef._base.localFrameB = T(V3(-sphereRadius, 0.0f, 0.0f), b3Quat_identity);
        b3CreateSphericalJoint(m_worldId, in jointDef);
    }
}

public unsafe class Door : Sample
{
    public Door(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_groundId = AddGroundBox(20.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 1.5f, 0.0f);
            bodyDef.gravityScale = 2.0f;
            m_doorId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 1000.0f;

            b3BoxHull box = b3MakeBoxHull(0.75f, 1.5f, 0.1f);
            b3CreateHullShape(m_doorId, in shapeDef, in box._base);
        }

        //{
        //	b3BoxHull cube = b3MakeBoxHull( 0.5f, 0.5f, 0.5f );
        //	b3BodyDef bodyDef = b3DefaultBodyDef();
        //	bodyDef.name = "cube";
        //	bodyDef.type = b3_dynamicBody;
        //	bodyDef.position = { 0.0f, 2.0f, 0.0f };
        //	bodyDef.gravityScale = 2.0f;
        //	b3BodyId bodyId = b3CreateBody( m_worldId, &bodyDef );

        //	b3ShapeDef shapeDef = b3DefaultShapeDef();
        //	b3CreateHullShape( bodyId, &shapeDef, &cube.base );
        //}

        m_magnitude = 50000.0f;
        m_twoJoints = true;
        m_constraintHertz = 120.0f;
        m_constraintDampingRatio = 0.0f;

        CreateJoints();
    }

    void CreateJoints()
    {
        if (b3Joint_IsValid(m_jointId1))
        {
            b3DestroyJoint(m_jointId1, false);
            m_jointId1 = b3_nullJointId;
        }

        if (b3Joint_IsValid(m_jointId2))
        {
            b3DestroyJoint(m_jointId2, false);
            m_jointId2 = b3_nullJointId;
        }

        b3Quat axisQuat = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);

        {
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = m_groundId;
            jointDef._base.bodyIdB = m_doorId;
            jointDef._base.localFrameA.p = V3(-0.75f, 1.0f, 0.0f);
            jointDef._base.localFrameA.q = axisQuat;
            jointDef._base.localFrameB.p = V3(-0.75f, -1.5f, 0.0f);
            jointDef._base.localFrameB.q = axisQuat;
            jointDef._base.constraintHertz = m_constraintHertz;
            jointDef._base.constraintDampingRatio = m_constraintDampingRatio;
            jointDef.enableLimit = true;
            jointDef.lowerAngle = B3_DEG_TO_RAD * -90.0f;
            jointDef.upperAngle = B3_DEG_TO_RAD * 90.0f;
            jointDef.enableSpring = true;
            jointDef.hertz = 1.0f;
            jointDef.dampingRatio = 0.5f;
            jointDef.enableMotor = false;
            jointDef.maxMotorTorque = 100.0f;
            jointDef.motorSpeed = 0.0f;
            jointDef._base.drawScale = 2.0f;

            m_jointId1 = b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        if (m_twoJoints)
        {
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = m_groundId;
            jointDef._base.bodyIdB = m_doorId;
            jointDef._base.localFrameA.p = V3(-0.75f, 4.0f, 0.0f);
            jointDef._base.localFrameA.q = axisQuat;
            jointDef._base.localFrameB.p = V3(-0.75f, 1.5f, 0.0f);
            jointDef._base.localFrameB.q = axisQuat;
            jointDef._base.constraintHertz = m_constraintHertz;
            jointDef._base.constraintDampingRatio = m_constraintDampingRatio;
            jointDef.enableLimit = true;
            jointDef.lowerAngle = B3_DEG_TO_RAD * -90.0f;
            jointDef.upperAngle = B3_DEG_TO_RAD * 90.0f;
            jointDef.enableSpring = true;
            jointDef.hertz = 1.0f;
            jointDef.dampingRatio = 0.5f;
            jointDef.enableMotor = false;
            jointDef.maxMotorTorque = 100.0f;
            jointDef.motorSpeed = 0.0f;
            jointDef._base.drawScale = 2.0f;

            m_jointId2 = b3CreateRevoluteJoint(m_worldId, in jointDef);
        }
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0 && modifiers == 2)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);

            b3RayResult result =
                b3World_CastRayClosest(m_worldId, pickRay.origin, pickRay.translation, b3DefaultQueryFilter());

            if (result.hit)
            {
                b3BodyId bodyId = b3Shape_GetBody(result.shapeId);

                b3Vec3 impulse = m_magnitude * b3Normalize(pickRay.translation);
                b3Body_ApplyLinearImpulse(bodyId, impulse, result.point, true);
            }
        }
        else
        {
            base.MouseDown(p, button, modifiers);
        }
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.Button("Impulse##Door"))
        {
            b3Pos p = b3Body_GetWorldPoint(m_doorId, V3(0.75f, 0.0f, 0.0f));
            b3Body_ApplyLinearImpulse(m_doorId, V3(0.0f, 0.0f, -m_magnitude), p, true);
            m_translationError1 = 0.0f;
            m_translationError2 = 0.0f;
        }

        UI.SliderFloat("Magnitude##Door", ref m_magnitude, 1000.0f, 100000.0f, "%.0f");

        if (UI.Checkbox("Limit##Door", ref m_enableLimit))
        {
            b3RevoluteJoint_EnableLimit(m_jointId1, m_enableLimit);

            if (b3Joint_IsValid(m_jointId2))
            {
                b3RevoluteJoint_EnableLimit(m_jointId2, m_enableLimit);
            }
        }

        if (UI.Checkbox("Two joints##Door", ref m_twoJoints))
        {
            CreateJoints();
        }

        if (UI.SliderFloat("Hertz##Door", ref m_constraintHertz, 15.0f, 240.0f, "%.0f"))
        {
            b3Joint_SetConstraintTuning(m_jointId1, m_constraintHertz, m_constraintDampingRatio);

            if (B3_IS_NON_NULL(m_jointId2))
            {
                b3Joint_SetConstraintTuning(m_jointId2, m_constraintHertz, m_constraintDampingRatio);
            }
        }

        if (UI.SliderFloat("Damping##Door", ref m_constraintDampingRatio, 0.0f, 10.0f, "%.1f"))
        {
            b3Joint_SetConstraintTuning(m_jointId1, m_constraintHertz, m_constraintDampingRatio);

            if (B3_IS_NON_NULL(m_jointId2))
            {
                b3Joint_SetConstraintTuning(m_jointId2, m_constraintHertz, m_constraintDampingRatio);
            }
        }

        UI.PopItemWidth();

        return true;
    }

    public override void Step()
    {
        base.Step();

        b3Pos p = b3Body_GetWorldPoint(m_doorId, V3(0.75f, 0.0f, 0.0f));
        DrawPoint(p, 10.0f, MakeColor(b3_colorDarkKhaki));

        float translationError1 = b3Joint_GetLinearSeparation(m_jointId1);
        m_translationError1 = b3MaxFloat(m_translationError1, translationError1);
        DrawTextLine("translation error 1 = %g", m_translationError1);

        if (B3_IS_NON_NULL(m_jointId2))
        {
            float translationError2 = b3Joint_GetLinearSeparation(m_jointId2);
            m_translationError2 = b3MaxFloat(m_translationError2, translationError2);
            DrawTextLine("translation error 2 = %g", m_translationError2);
        }
    }

    b3BodyId m_groundId;
    b3BodyId m_doorId;
    b3JointId m_jointId1;
    b3JointId m_jointId2;
    float m_magnitude;
    float m_translationError1;
    float m_translationError2;
    float m_constraintHertz;
    float m_constraintDampingRatio;
    bool m_enableLimit;
    bool m_twoJoints;
}

// A suspension bridge
public unsafe class Bridge : Sample
{
    public Bridge(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 20.0f, 35.0f, V3(0.0f, 10.0f, 0.0f));
        }

        AddGroundBox(60.0f);

        b3BodyId groundId = b3_nullBodyId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundId = b3CreateBody(m_worldId, in groundDef);
        }

        {
            float a = 0.125f;

            b3BoxHull box = b3MakeBoxHull(a, 0.125f, 0.5f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 20.0f;

            b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
            // b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.constraintHertz = 1000.0f;
            jointDef.enableSpring = true;
            jointDef.hertz = 2.0f;
            jointDef.dampingRatio = 1.0f;

            m_gravityScale = 1.0f;

            float xbase = -160.0f * a;

            b3BodyId prevBodyId = groundId;
            for (int i = 0; i < m_count; ++i)
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3_dynamicBody;
                bodyDef.position = V3(xbase + a * (1.0f + 2.0f * i), 20.0f, 0.0f);
                bodyDef.linearDamping = 0.1f;
                bodyDef.angularDamping = 0.1f;
                m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(m_bodyIds[i], in shapeDef, in box._base);

                {
                    b3Pos pivot = V3(xbase + 2.0f * a * i, 20.0f, -0.5f);
                    jointDef._base.bodyIdA = prevBodyId;
                    jointDef._base.bodyIdB = m_bodyIds[i];
                    jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
                    jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
                    b3CreateSphericalJoint(m_worldId, in jointDef);
                    // b3CreateRevoluteJoint( m_worldId, &jointDef );
                }

                {
                    b3Pos pivot = V3(xbase + 2.0f * a * i, 20.0f, 0.5f);
                    jointDef._base.bodyIdA = prevBodyId;
                    jointDef._base.bodyIdB = m_bodyIds[i];
                    jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
                    jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
                    b3CreateSphericalJoint(m_worldId, in jointDef);
                    // b3CreateRevoluteJoint( m_worldId, &jointDef );
                }

                prevBodyId = m_bodyIds[i];
            }

            {
                b3Pos pivot = V3(xbase + 2.0f * a * m_count, 20.0f, -0.5f);
                jointDef._base.bodyIdA = prevBodyId;
                jointDef._base.bodyIdB = groundId;
                jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
                jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
                b3CreateSphericalJoint(m_worldId, in jointDef);
                // b3CreateRevoluteJoint( m_worldId, &jointDef );
            }

            {
                b3Pos pivot = V3(xbase + 2.0f * a * m_count, 20.0f, 0.5f);
                jointDef._base.bodyIdA = prevBodyId;
                jointDef._base.bodyIdB = groundId;
                jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
                jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
                b3CreateSphericalJoint(m_worldId, in jointDef);
                // b3CreateRevoluteJoint( m_worldId, &jointDef );
            }
        }
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Gravity scale", ref m_gravityScale, -1.0f, 1.0f, "%.1f"))
        {
            for (int i = 0; i < m_count; ++i)
            {
                b3Body_SetGravityScale(m_bodyIds[i], m_gravityScale);
            }
        }

        UI.PopItemWidth();
        return true;
    }

    const int m_count = 150;
    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_count];
    float m_gravityScale;
}

public unsafe class FoldOut : Sample
{
    public FoldOut(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 28.0f, V3(0.0f, 7.0f, 0.0f));
        }

        float halfLength = 2.0f;
        float spacing = 1.0f;

        b3BoxHull box = b3MakeBoxHull(halfLength, 0.1f, 0.25f);

        b3Quat axisQuat = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);

        b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
        jointDef._base.localFrameA.p = V3(-halfLength, 1.0f, 0.0f);
        jointDef._base.localFrameA.q = axisQuat;
        jointDef._base.localFrameB.q = axisQuat;
        jointDef._base.drawScale = 0.5f;
        jointDef._base.constraintHertz = 240.0f;
        jointDef.enableMotor = true;
        jointDef.maxMotorTorque = 1000.0f;

        b3BodyId prevBodyId = AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position.y = 0.5f * spacing;
        bodyDef.type = b3_dynamicBody;
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density *= 2.0f;

        for (int i = 0; i < 6; ++i)
        {
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            float x = (i & 1) != 0 ? halfLength : -halfLength;

            jointDef._base.bodyIdA = prevBodyId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameB.p = V3(x, -0.5f * spacing, 0.0f);
            b3CreateRevoluteJoint(m_worldId, in jointDef);

            bodyDef.position.y += spacing;
            jointDef._base.localFrameA.p = V3(-x, 0.5f * spacing, 0.0f);
            prevBodyId = bodyId;
        }
    }
}

// This test ensures joints work correctly with bodies that have motion locks
public unsafe class LockedJoints : Sample
{
    public LockedJoints(SampleContext context) : base(context)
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

        m_flags = new MotionLockFlags { linearX = true, linearY = true, linearZ = true };
        m_rotation = (int)MotionRotation.e_freeRotation;

        for (int i = 0; i < m_capacity; ++i)
        {
            m_bodyIds[i] = b3_nullBodyId;
            m_lockIds[i] = b3_nullJointId;
        }

        b3Pos position = V3(-12.5f, 10.0f, 0.0f);
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.enableSleep = false;

        b3BoxHull box = b3MakeBoxHull(1.0f, 1.0f, 0.5f);

        m_count = 0;

        float forceThreshold = 20000.0f;
        float torqueThreshold = 10000.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;

        // distance joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "distance";
            bodyDef.position = position;
            bodyDef.angularDamping = 0.5f;

            m_bodyIds[m_count] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[m_count], in shapeDef, in box._base);

            float length = 2.0f;
            b3Pos pivot1 = V3(position.x, position.y + 1.0f + length, 0.0f);
            b3Pos pivot2 = V3(position.x, position.y + 1.0f, 0.0f);
            b3DistanceJointDef jointDef = b3DefaultDistanceJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[m_count];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot1);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot2);
            jointDef.length = length;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreateDistanceJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        // motor joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "motor";
            bodyDef.position = position;
            m_bodyIds[m_count] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[m_count], in shapeDef, in box._base);

            b3MotorJointDef jointDef = b3DefaultMotorJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[m_count];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, position);
            jointDef.maxSpringForce = 1000.0f;
            jointDef.maxSpringTorque = 20.0f;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreateMotorJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        // prismatic joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "prismatic";
            bodyDef.position = position;
            m_bodyIds[m_count] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[m_count], in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[m_count];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreatePrismaticJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        // revolute joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "revolute";
            bodyDef.position = position;
            m_bodyIds[m_count] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[m_count], in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[m_count];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        // weld joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "weld";
            bodyDef.position = position;
            m_bodyIds[m_count] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[m_count], in shapeDef, in box._base);

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3WeldJointDef jointDef = b3DefaultWeldJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[m_count];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef.angularHertz = 2.0f;
            jointDef.angularDampingRatio = 0.5f;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreateWeldJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        // wheel joint
        {
            B3_ASSERT(m_count < m_capacity);

            bodyDef.name = "wheel";
            bodyDef.position = position;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
            m_bodyIds[m_count] = bodyId;

            b3Pos pivot = V3(position.x - 1.0f, position.y, 0.0f);
            b3WheelJointDef jointDef = b3DefaultWheelJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(jointDef._base.bodyIdA, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(jointDef._base.bodyIdB, pivot);
            jointDef.suspensionHertz = 1.0f;
            jointDef.suspensionDampingRatio = 0.7f;
            jointDef.lowerSuspensionLimit = -1.0f;
            jointDef.upperSuspensionLimit = 1.0f;
            jointDef.enableSuspensionLimit = true;
            jointDef.enableSpinMotor = true;
            jointDef.maxSpinTorque = 10.0f;
            jointDef.spinSpeed = 1.0f;
            jointDef._base.forceThreshold = forceThreshold;
            jointDef._base.torqueThreshold = torqueThreshold;
            jointDef._base.collideConnected = true;
            jointDef._base.userData = (void*)(nint)m_count;
            b3CreateWheelJoint(m_worldId, in jointDef);
        }

        position.x += 5.0f;
        ++m_count;

        ApplyLocks();
    }

    void ApplyLocks()
    {
        MotionLockFlags flags = m_flags;
        flags.rotation = (MotionRotation)m_rotation;

        for (int i = 0; i < m_count; ++i)
        {
            if (B3_IS_NON_NULL(m_lockIds[i]))
            {
                b3DestroyJoint(m_lockIds[i], true);
            }

            m_lockIds[i] = LockMotion(m_bodyIds[i], flags);
            b3Body_SetAwake(m_bodyIds[i], true);
        }
    }

    static readonly string[] s_rotations = { "free", "spin x", "spin y", "spin z", "fixed" };

    public override bool DrawControls()
    {
        bool changed = false;
        changed = UI.Checkbox("Lock Linear X", ref m_flags.linearX) || changed;
        changed = UI.Checkbox("Lock Linear Y", ref m_flags.linearY) || changed;
        changed = UI.Checkbox("Lock Linear Z", ref m_flags.linearZ) || changed;

        changed = UI.Combo("Rotation", ref m_rotation, s_rotations, s_rotations.Length) || changed;

        if (changed)
        {
            ApplyLocks();
        }

        if (IsKeyDown(KEY_L))
        {
            b3Body_ApplyLinearImpulseToCenter(m_bodyIds[0], V3(100.0f, 0.0f, 0.0f), true);
        }

        return true;
    }

    const int m_capacity = 7;
    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_capacity];
    readonly b3JointId[] m_lockIds = new b3JointId[m_capacity];
    int m_count;
    MotionLockFlags m_flags;
    int m_rotation;
}

public unsafe class MotionLockJoint : Sample
{
    struct Preset
    {
        public string name;
        public bool x, y, z, rotation;
        public Preset(string name, bool x, bool y, bool z, bool rotation)
        {
            this.name = name;
            this.x = x;
            this.y = y;
            this.z = z;
            this.rotation = rotation;
        }
    }

    public MotionLockJoint(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 20.0f, 30.0f, V3(0.0f, 3.0f, 0.0f));
        }

        b3BodyId groundId = AddGroundBox(20.0f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(1.0f, 0.5f, 0.25f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.enableSleep = false;

        Preset[] presets =
        {
            new Preset("point-point", true, true, true, false),
            new Preset("point-line x", false, true, true, false),
            new Preset("point-plane xz", false, true, false, false),
            new Preset("planar xy", false, false, true, true),
        };

        for (int i = 0; i < e_count; ++i)
        {
            b3Pos position = V3(-9.0f + 6.0f * i, 4.0f, 0.0f);
            bodyDef.name = presets[i].name;
            bodyDef.position = position;
            m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[i], in shapeDef, in box._base);

            b3MotionLockJointDef jointDef = b3DefaultMotionLockJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[i];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, position);
            jointDef._base.collideConnected = true;
            jointDef.lockLinearX = presets[i].x;
            jointDef.lockLinearY = presets[i].y;
            jointDef.lockLinearZ = presets[i].z;
            jointDef.lockAngularXY = presets[i].rotation;
            m_jointIds[i] = b3CreateMotionLockJoint(m_worldId, in jointDef);
        }

        {
            b3Pos position = V3(0.0f, 8.0f, 6.0f);
            bodyDef.name = "spin z";
            bodyDef.position = position;
            b3BodyId platformId = b3CreateBody(m_worldId, in bodyDef);
            b3BoxHull platform = b3MakeBoxHull(2.0f, 0.05f, 0.5f);
            b3CreateHullShape(platformId, in shapeDef, in platform._base);

            b3MassData massData = b3Body_GetMassData(platformId);
            massData.inertia = b3MulSM(1.0f / massData.mass, massData.inertia);
            massData.mass = 1.0f;
            b3Body_SetMassData(platformId, massData);

            b3MotionLockJointDef jointDef = b3DefaultMotionLockJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = platformId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, position);
            jointDef.lockLinearX = true;
            jointDef.lockLinearY = true;
            jointDef.lockLinearZ = true;
            jointDef.lockAngularXY = true;
            b3CreateMotionLockJoint(m_worldId, in jointDef);

            bodyDef.name = null!;
            bodyDef.position = V3(0.0f, 9.0f, 6.0f);
            m_sphereId = b3CreateBody(m_worldId, in bodyDef);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
            b3CreateSphereShape(m_sphereId, in shapeDef, in sphere);

            massData = b3Body_GetMassData(m_sphereId);
            massData.inertia = b3MulSM(10.0f / massData.mass, massData.inertia);
            massData.mass = 10.0f;
            b3Body_SetMassData(m_sphereId, massData);
        }
    }

    public override void Step()
    {
        if (IsKeyDown(KEY_L))
        {
            for (int i = 0; i < e_count; ++i)
            {
                b3Body_ApplyLinearImpulseToCenter(m_bodyIds[i], V3(5.0f, 5.0f, 5.0f), true);
                b3Body_ApplyAngularImpulse(m_bodyIds[i], V3(2.0f, 2.0f, 2.0f), true);
            }
        }

        base.Step();
    }

    public override void Render()
    {
        base.Render();

        DrawTextLine("Line, plane, point, planar. Press L to push.");
        DrawTextLine("10 kg sphere on a 1 kg locked platform: gap = %.3f m",
                     (float)b3Body_GetPosition(m_sphereId).y - 8.55f);
    }

    const int e_count = 4;
    readonly b3BodyId[] m_bodyIds = new b3BodyId[e_count];
    readonly b3JointId[] m_jointIds = new b3JointId[e_count];
    b3BodyId m_sphereId;
}

public unsafe class Driving : Sample
{
    public Driving(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(25.0f, 20.0f, 7.0f, V3(0.0f, 2.0f, 0.0f));
        }

        m_spinSpeed = 30.0f;
        m_maxSpinTorque = 5.0f;
        m_suspensionHertz = 4.0f;
        m_suspensionDampingRatio = 0.7f;
        m_lowerTranslation = -0.2f;
        m_upperTranslation = 0.2f;
        m_steeringHertz = 10.0f;
        m_steeringDampingRatio = 0.7f;
        m_lowerSteeringDegrees = -45.0f;
        m_upperSteeringDegrees = 45.0f;
        m_maxSteeringTorque = 5.0f;
        m_targetSteeringDegrees = 0.0f;
        m_wheelType = WheelType.sphere;
        m_cylinderSides = 16;

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            // bodyDef.position = { 0.0f, -1.0f, 0.0f };
            groundDef.position = V3(-20.0f, 0.0f, -20.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);

            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            // b3BoxHull groundBox = b3MakeBoxHull( 200.0f, 1.0f, 200.0f );
            // b3CreateHullShape( groundId, &shapeDef, &groundBox.base );

            m_heightField = b3CreateWave(50, 50, V3(4.0f, 2.0f, 4.0f), 0.02f, 0.04f, false);
            // b3ShapeDef shapeDef = b3DefaultShapeDef();
            // b3SurfaceMaterial materials[3] = b3DefaultSurfaceMaterial();
            // materials[0] = { .friction = 0.6f, .restitution = 0.0f, 0 };
            // materials[1] = { .friction = 0.6f, .restitution = 1.0f, 1 };
            // materials[2] = { .friction = 0.6f, .restitution = 0.0f, 2 };
            // shapeDef.materials = materials;
            // shapeDef.materialCount = 3;

            b3CreateHeightFieldShape(groundId, in groundShapeDef, in *m_heightField);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            bodyDef.position = V3(0.0f, 2.5f, 0.0f);
            bodyDef.type = b3_dynamicBody;
            m_chassisId = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.density = 0.5f;
            b3BoxHull box = b3MakeBoxHull(2.0f, 0.5f, 1.0f);
            b3CreateHullShape(m_chassisId, in shapeDef, in box._base);
        }

        // Keep vehicle upright
        {
            b3ParallelJointDef parallelJointDef = b3DefaultParallelJointDef();
            parallelJointDef._base.bodyIdA = groundId;
            parallelJointDef._base.bodyIdB = m_chassisId;
            parallelJointDef._base.localFrameA.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
            parallelJointDef._base.localFrameB.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
            parallelJointDef._base.drawScale = 2.0f;
            parallelJointDef._base.collideConnected = true;
            parallelJointDef.hertz = 0.5f;
            parallelJointDef.dampingRatio = 1.0f;
            b3CreateParallelJoint(m_worldId, in parallelJointDef);
        }

        bodyDef.type = b3_dynamicBody;
        bodyDef.allowFastRotation = true;
        bodyDef.rotation = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisY, b3Vec3_axisZ);

        b3WheelJointDef jointDef = b3DefaultWheelJointDef();
        jointDef._base.bodyIdA = m_chassisId;
        jointDef._base.localFrameA.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisX, b3Vec3_axisY);
        jointDef._base.localFrameB.q = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);
        jointDef.enableSuspensionLimit = true;
        jointDef.lowerSuspensionLimit = m_lowerTranslation;
        jointDef.upperSuspensionLimit = m_upperTranslation;
        jointDef.enableSuspensionSpring = true;
        jointDef.suspensionHertz = m_suspensionHertz;
        jointDef.suspensionDampingRatio = m_suspensionDampingRatio;
        jointDef.enableSpinMotor = true;
        jointDef.maxSpinTorque = m_maxSpinTorque;
        jointDef.enableSteering = true;
        jointDef.steeringHertz = m_steeringHertz;
        jointDef.steeringDampingRatio = m_steeringDampingRatio;
        jointDef.targetSteeringAngle = 0.0f;
        jointDef.maxSteeringTorque = m_maxSteeringTorque;
        jointDef.enableSteeringLimit = true;
        jointDef.lowerSteeringLimit = B3_PI / 180.0f * m_lowerSteeringDegrees;
        jointDef.upperSteeringLimit = B3_PI / 180.0f * m_upperSteeringDegrees;

        {
            bodyDef.position = V3(1.5f, 2.0f, 0.8f);
            m_wheelIds[0] = b3CreateBody(m_worldId, in bodyDef);

            jointDef._base.bodyIdB = m_wheelIds[0];
            jointDef._base.localFrameA.p = V3(1.5f, -0.5f, 0.8f);
            jointDef.enableSteering = true;
            jointDef.enableSpinMotor = false;
            m_frontLeftId = b3CreateWheelJoint(m_worldId, in jointDef);
        }

        {
            bodyDef.position = V3(1.5f, 2.0f, -0.8f);
            m_wheelIds[1] = b3CreateBody(m_worldId, in bodyDef);

            jointDef._base.bodyIdB = m_wheelIds[1];
            jointDef._base.localFrameA.p = V3(1.5f, -0.5f, -0.8f);
            jointDef.enableSteering = true;
            jointDef.enableSpinMotor = false;
            m_frontRightId = b3CreateWheelJoint(m_worldId, in jointDef);
        }

        {
            bodyDef.position = V3(-1.5f, 2.0f, 0.8f);
            m_wheelIds[2] = b3CreateBody(m_worldId, in bodyDef);

            jointDef._base.bodyIdB = m_wheelIds[2];
            jointDef._base.localFrameA.p = V3(-1.5f, -0.5f, 0.8f);
            jointDef.enableSteering = false;
            jointDef.enableSpinMotor = true;
            m_rearLeftId = b3CreateWheelJoint(m_worldId, in jointDef);
        }

        {
            bodyDef.position = V3(-1.5f, 2.0f, -0.8f);
            m_wheelIds[3] = b3CreateBody(m_worldId, in bodyDef);

            jointDef._base.bodyIdB = m_wheelIds[3];
            jointDef._base.localFrameA.p = V3(-1.5f, -0.5f, -0.8f);
            jointDef.enableSteering = false;
            jointDef.enableSpinMotor = true;
            m_rearRightId = b3CreateWheelJoint(m_worldId, in jointDef);
        }

        for (int i = 0; i < 4; ++i)
        {
            m_wheelShapeIds[i] = b3_nullShapeId;
        }

        CreateWheelShapes();

        m_camera.m_thirdPerson = false;

        m_haveMouseLast = false;
        m_mouseLast = V2(0.0f, 0.0f);
        m_mouseDelta = V2(0.0f, 0.0f);
    }

    public override void Dispose()
    {
        if (m_camera.m_thirdPerson)
        {
            m_camera.m_thirdPerson = false;
            sapp_lock_mouse(false);
        }
        if (m_heightField != null)
        {
            b3DestroyHeightField(m_heightField);
            m_heightField = null;
        }
        base.Dispose();
    }

    void CreateWheelShapes()
    {
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 2.0f;
        shapeDef.baseMaterial.friction = 3.0f;

        float radius = 0.4f;
        float width = 0.25f;

        b3HullData* cylinder = null;
        if (m_wheelType == WheelType.cylinder)
        {
            float w = 1.5f * width;
            cylinder = b3CreateCylinder(w, radius, -0.5f * w, m_cylinderSides);
        }

        for (int i = 0; i < 4; ++i)
        {
            if (B3_IS_NON_NULL(m_wheelShapeIds[i]))
            {
                b3DestroyShape(m_wheelShapeIds[i], false);
            }

            b3BodyId bodyId = m_wheelIds[i];

            switch (m_wheelType)
            {
                case WheelType.sphere:
                {
                    b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = radius };
                    m_wheelShapeIds[i] = b3CreateSphereShape(bodyId, in shapeDef, in sphere);
                }
                break;

                case WheelType.capsule:
                {
                    b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -0.5f * width, 0.0f), center2 = V3(0.0f, 0.5f * width, 0.0f), radius = radius };
                    m_wheelShapeIds[i] = b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
                }
                break;

                case WheelType.cylinder:
                    m_wheelShapeIds[i] = b3CreateHullShape(bodyId, in shapeDef, in *cylinder);
                    break;
            }
        }

        if (cylinder != null)
        {
            b3DestroyHull(cylinder);
        }
    }

    public override void Keyboard(int key, int action, int modifiers)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }
    }

    public override bool DrawControls()
    {
        UI.Text("Wheels");
        if (UI.RadioButton("Sphere", m_wheelType == WheelType.sphere))
        {
            m_wheelType = WheelType.sphere;
            CreateWheelShapes();
        }

        if (UI.RadioButton("Capsule", m_wheelType == WheelType.capsule))
        {
            m_wheelType = WheelType.capsule;
            CreateWheelShapes();
        }

        if (UI.RadioButton("Cylinder", m_wheelType == WheelType.cylinder))
        {
            m_wheelType = WheelType.cylinder;
            CreateWheelShapes();
        }

        if (UI.SliderInt("Sides", ref m_cylinderSides, 3, 32) && m_wheelType == WheelType.cylinder)
        {
            CreateWheelShapes();
        }

        UI.Separator();

        UI.Text("Suspension");
        if (UI.SliderFloat("Min##Suspension", ref m_lowerTranslation, -10.0f, 10.0f, "%.1f"))
        {
            m_lowerTranslation = b3MinFloat(m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_frontLeftId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_frontRightId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_rearLeftId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_rearRightId, m_lowerTranslation, m_upperTranslation);
        }

        if (UI.SliderFloat("Max##Suspension", ref m_upperTranslation, -10.0f, 10.0f, "%.1f"))
        {
            m_upperTranslation = b3MaxFloat(m_upperTranslation, m_lowerTranslation);
            b3WheelJoint_SetSuspensionLimits(m_frontLeftId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_frontRightId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_rearLeftId, m_lowerTranslation, m_upperTranslation);
            b3WheelJoint_SetSuspensionLimits(m_rearRightId, m_lowerTranslation, m_upperTranslation);
        }

        if (UI.SliderFloat("Hertz##Suspension", ref m_suspensionHertz, 0.0f, 10.0f, "%.1f"))
        {
            b3WheelJoint_SetSuspensionHertz(m_frontLeftId, m_suspensionHertz);
            b3WheelJoint_SetSuspensionHertz(m_frontRightId, m_suspensionHertz);
            b3WheelJoint_SetSuspensionHertz(m_rearLeftId, m_suspensionHertz);
            b3WheelJoint_SetSuspensionHertz(m_rearRightId, m_suspensionHertz);
        }

        if (UI.SliderFloat("Damping##Suspension", ref m_suspensionDampingRatio, 0.0f, 2.0f, "%.1f"))
        {
            b3WheelJoint_SetSuspensionDampingRatio(m_frontLeftId, m_suspensionDampingRatio);
            b3WheelJoint_SetSuspensionDampingRatio(m_frontRightId, m_suspensionDampingRatio);
            b3WheelJoint_SetSuspensionDampingRatio(m_rearLeftId, m_suspensionDampingRatio);
            b3WheelJoint_SetSuspensionDampingRatio(m_rearRightId, m_suspensionDampingRatio);
        }

        UI.Separator();

        UI.Text("Motor");

        UI.SliderFloat("Max Torque", ref m_maxSpinTorque, 0.0f, 100.0f, "%.0f");
        UI.SliderFloat("Speed", ref m_spinSpeed, 0.0f, 100.0f, "%.0f");

        UI.Separator();

        UI.Text("Steering");

        if (UI.SliderFloat("Hertz##Steering", ref m_steeringHertz, 0.0f, 10.0f, "%.1f"))
        {
            b3WheelJoint_SetSteeringHertz(m_frontLeftId, m_steeringHertz);
            b3WheelJoint_SetSteeringHertz(m_frontRightId, m_steeringHertz);
        }

        if (UI.SliderFloat("Damping##Steering", ref m_steeringDampingRatio, 0.0f, 2.0f, "%.1f"))
        {
            b3WheelJoint_SetSteeringDampingRatio(m_frontLeftId, m_steeringDampingRatio);
            b3WheelJoint_SetSteeringDampingRatio(m_frontRightId, m_steeringDampingRatio);
        }

        if (UI.SliderFloat("Torque##Steering", ref m_maxSteeringTorque, 0.0f, 20.0f, "%.1f"))
        {
            b3WheelJoint_SetMaxSteeringTorque(m_frontLeftId, m_maxSteeringTorque);
            b3WheelJoint_SetMaxSteeringTorque(m_frontRightId, m_maxSteeringTorque);
        }

        if (UI.SliderFloat("Min Deg##Steering", ref m_lowerSteeringDegrees, -90.0f, 0.0f, "%.0f"))
        {
            b3WheelJoint_SetSteeringLimits(m_frontLeftId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                           B3_PI / 180.0f * m_upperSteeringDegrees);
            b3WheelJoint_SetSteeringLimits(m_frontRightId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                           B3_PI / 180.0f * m_upperSteeringDegrees);
        }

        if (UI.SliderFloat("Max Deg##Steering", ref m_upperSteeringDegrees, 0.0f, 90.0f, "%.0f"))
        {
            b3WheelJoint_SetSteeringLimits(m_frontLeftId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                           B3_PI / 180.0f * m_upperSteeringDegrees);
            b3WheelJoint_SetSteeringLimits(m_frontRightId, B3_PI / 180.0f * m_lowerSteeringDegrees,
                                           B3_PI / 180.0f * m_upperSteeringDegrees);
        }

        UI.Separator();

        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }

        return true;
    }

    public override void Render()
    {
        base.Render();

        b3Vec3 velocity = b3Body_GetLinearVelocity(m_chassisId);
        b3Quat quat = b3Body_GetRotation(m_chassisId);
        b3Vec3 forward = b3RotateVector(quat, V3(-1.0f, 0.0f, 0.0f));
        float speed = b3Dot(velocity, forward);
        DrawTextLine("speed = %.1f", speed);

        float leftSpeed = b3WheelJoint_GetSpinSpeed(m_rearLeftId);
        float rightSpeed = b3WheelJoint_GetSpinSpeed(m_rearRightId);
        DrawTextLine("spin speed = %.1f/%.1f", leftSpeed, rightSpeed);

        float leftSpinTorque = b3WheelJoint_GetSpinTorque(m_rearLeftId);
        float rightSpinTorque = b3WheelJoint_GetSpinTorque(m_rearRightId);
        DrawTextLine("spin torque = %.1f/%.1f", leftSpinTorque, rightSpinTorque);

        float angleLeft = b3WheelJoint_GetSteeringAngle(m_frontLeftId);
        float angleRight = b3WheelJoint_GetSteeringAngle(m_frontRightId);
        DrawTextLine("steering degrees = %.1f/%.1f", 180.0f / B3_PI * angleLeft, 180.0f / B3_PI * angleRight);

        float leftSteerTorque = b3WheelJoint_GetSteeringTorque(m_frontLeftId);
        float rightSteerTorque = b3WheelJoint_GetSteeringTorque(m_frontRightId);
        DrawTextLine("steering torque = %.1f/%.1f", leftSteerTorque, rightSteerTorque);

        b3WorldTransform transform = b3WorldTransform_identity;
        transform.p.y += 0.05f;
        DrawAxes(transform, 2.0f);
    }

    public override void Step()
    {
        b3Vec2 throttle = V2(0.0f, 0.0f);

        if (m_camera.m_thirdPerson)
        {
            if (IsKeyDown(KEY_W))
            {
                throttle.x += 1.0f;
                b3Body_SetAwake(m_chassisId, true);
            }

            if (IsKeyDown(KEY_S))
            {
                throttle.x -= 1.0f;
                b3Body_SetAwake(m_chassisId, true);
            }

            if (IsKeyDown(KEY_A))
            {
                throttle.y += 1.0f;
                b3Body_SetAwake(m_chassisId, true);
            }

            if (IsKeyDown(KEY_D))
            {
                throttle.y -= 1.0f;
                b3Body_SetAwake(m_chassisId, true);
            }
        }

        float maxSteeringAngle = 0.25f * B3_PI;
        b3WheelJoint_SetTargetSteeringAngle(m_frontLeftId, maxSteeringAngle * throttle.y);
        b3WheelJoint_SetTargetSteeringAngle(m_frontRightId, maxSteeringAngle * throttle.y);

        b3WheelJoint_SetSpinMotorSpeed(m_rearLeftId, -m_spinSpeed * throttle.x);
        b3WheelJoint_SetSpinMotorSpeed(m_rearRightId, -m_spinSpeed * throttle.x);

        if (m_camera.m_thirdPerson)
        {
            b3WorldTransform transform = b3Body_GetTransform(m_chassisId);
            m_camera.m_pivot = transform.p;
            m_camera.UpdateTransform();
        }

        base.Step();
    }

    enum WheelType
    {
        sphere,
        capsule,
        cylinder,
    }

    b3HeightFieldData* m_heightField;
    b3BodyId m_chassisId;
    readonly b3BodyId[] m_wheelIds = new b3BodyId[4];
    readonly b3ShapeId[] m_wheelShapeIds = new b3ShapeId[4];
    WheelType m_wheelType;
    int m_cylinderSides;
    b3JointId m_frontLeftId;
    b3JointId m_frontRightId;
    b3JointId m_rearLeftId;
    b3JointId m_rearRightId;

    float m_spinSpeed;
    float m_maxSpinTorque;
    float m_suspensionHertz;
    float m_suspensionDampingRatio;
    float m_lowerTranslation;
    float m_upperTranslation;
    float m_steeringHertz;
    float m_steeringDampingRatio;
    float m_lowerSteeringDegrees;
    float m_upperSteeringDegrees;
    float m_maxSteeringTorque;
#pragma warning disable CS0414 // assigned but never read, as in the C++
    float m_targetSteeringDegrees;

    // These shadow the Sample members, as in the C++ class.
    new b3Vec2 m_mouseLast;
    new b3Vec2 m_mouseDelta;
    new bool m_haveMouseLast;
#pragma warning restore CS0414
}

// https://www.linkedin.com/feed/update/urn:li:activity:7308603994082353153/
public unsafe class GearLift : Sample
{
    public GearLift(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(18.0f, 12.0f, 17.0f, V3(-1.5f, 4.5f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyId groundId;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            groundId = b3CreateBody(m_worldId, in bodyDef);
        }

        CreateMesh(groundId);

        // Gear cores shared by both shafts: a disk at each depth with an axle bridging
        // them, all cylinders along z so the gears spin about z.
        b3HullData* diskNear =
            MakeZCylinder(m_gearRadius, -m_gearZ - m_gearHalfDepth, -m_gearZ + m_gearHalfDepth, m_gearSides);
        b3HullData* diskFar =
            MakeZCylinder(m_gearRadius, m_gearZ - m_gearHalfDepth, m_gearZ + m_gearHalfDepth, m_gearSides);
        b3HullData* axle = MakeZCylinder(m_axleRadius, -m_gearZ, m_gearZ, m_axleSides);

        m_motorTorque = 30000.0f;
        m_motorSpeed = -0.3f;
        m_enableMotor = true;

        b3Pos gearPosition1 = V3(-4.25f, 9.75f, 0.0f);
        b3Pos gearPosition2 = V3(-2.25f, 10.75f, 0.0f);

        b3BodyId driverId = BuildGearBody(gearPosition1, m_gearRadius + m_toothHalfHeight, diskNear, diskFar, axle);
        b3BodyId followerId = BuildGearBody(gearPosition2, m_gearRadius + m_toothHalfWidth, diskNear, diskFar, axle);

        b3DestroyHull(diskNear);
        b3DestroyHull(diskFar);
        b3DestroyHull(axle);

        // Driver shaft, motorized
        {
            b3RevoluteJointDef revoluteDef = b3DefaultRevoluteJointDef();
            revoluteDef._base.bodyIdA = groundId;
            revoluteDef._base.bodyIdB = driverId;
            revoluteDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, gearPosition1);
            revoluteDef._base.localFrameB.p = V3(0.0f, 0.0f, 0.0f);
            revoluteDef.enableMotor = m_enableMotor;
            revoluteDef.maxMotorTorque = m_motorTorque;
            revoluteDef.motorSpeed = m_motorSpeed;
            m_driverId = b3CreateRevoluteJoint(m_worldId, in revoluteDef);
        }

        // Follower shaft, swept between angle limits
        {
            b3RevoluteJointDef revoluteDef = b3DefaultRevoluteJointDef();
            revoluteDef._base.bodyIdA = groundId;
            revoluteDef._base.bodyIdB = followerId;
            revoluteDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, gearPosition2);
            revoluteDef._base.localFrameA.q = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.25f * B3_PI);
            revoluteDef._base.localFrameB.p = V3(0.0f, 0.0f, 0.0f);
            revoluteDef.enableMotor = true;
            revoluteDef.maxMotorTorque = 0.5f;
            revoluteDef.lowerAngle = -0.3f * B3_PI;
            revoluteDef.upperAngle = 0.8f * B3_PI;
            revoluteDef.enableLimit = true;
            b3CreateRevoluteJoint(m_worldId, in revoluteDef);
        }

        // One chain hangs from the follower rim at each depth and both lift the gate.
        b3Pos linkAttach = V3(gearPosition2.x + m_gearRadius + 2.0f * m_toothHalfWidth + m_toothRadius, gearPosition2.y,
                              0.0f);
        b3Pos doorPosition = V3(linkAttach.x,
                                linkAttach.y - (2.0f * m_linkCount * m_linkHalfLength + m_doorHalfHeight), 0.0f);

        b3BodyId nearLink = CreateChain(followerId, V3(linkAttach.x, linkAttach.y, -m_gearZ));
        b3BodyId farLink = CreateChain(followerId, V3(linkAttach.x, linkAttach.y, m_gearZ));

        CreateDoor(groundId, doorPosition, nearLink, farLink);

        CreateDebris();
    }

    public override void Dispose()
    {
        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }
        base.Dispose();
    }

    // Silhouette of the Box2D stairwell traced as a closed loop (C++: static const local in CreateMesh).
    static readonly b3Vec2[] s_points =
    {
        V2(-11.3000f, -0.2167f), V2(9.3375f, -0.2167f), V2(9.3375f, 7.1917f),  V2(8.8083f, 7.1917f),
        V2(8.8083f, 0.3125f),    V2(0.3417f, 0.3125f),  V2(0.3417f, 0.8417f),  V2(-0.1875f, 0.8417f),
        V2(-0.1875f, 1.3708f),   V2(-0.7167f, 1.3708f), V2(-0.7167f, 1.9000f), V2(-1.2458f, 1.9000f),
        V2(-1.2458f, 2.4292f),   V2(-1.7750f, 2.4292f), V2(-1.7750f, 2.9583f), V2(-2.3042f, 2.9583f),
        V2(-2.3042f, 3.4875f),   V2(-2.8333f, 3.4875f), V2(-2.8333f, 4.0167f), V2(-3.3625f, 4.0167f),
        V2(-3.3625f, 4.5458f),   V2(-3.8917f, 4.5458f), V2(-3.8917f, 5.0750f), V2(-4.4208f, 5.0750f),
        V2(-4.4208f, 5.6042f),   V2(-4.9500f, 5.6042f), V2(-4.9500f, 6.1333f), V2(-5.4792f, 6.1333f),
        V2(-5.4792f, 6.6625f),   V2(-6.0083f, 6.6625f), V2(-6.0083f, 7.1917f), V2(-11.3000f, 7.1917f),
    };

    void CreateMesh(b3BodyId groundId)
    {
        // Silhouette of the Box2D stairwell traced as a closed loop. It is extruded
        // four meters along z into a single triangle mesh, the 3D analogue of a
        // b2Chain loop. The solid is inside the loop, so the windings face outward
        // to put the collision normals on the open basin side where the debris sits.
        b3Vec2[] points = s_points;

        float zMin = -2.0f; // four meters across z
        float zMax = 2.0f;

        // Two vertices per silhouette point, one at each depth.
        b3Vec3* vertices = stackalloc b3Vec3[64];
        for (int i = 0; i < 32; ++i)
        {
            vertices[2 * i + 0] = V3(points[i].x, points[i].y, zMin);
            vertices[2 * i + 1] = V3(points[i].x, points[i].y, zMax);
        }

        var indices = new List<int>();

        // Side walls: two triangles per silhouette edge, wound so the normal faces
        // the open basin. The lo ring sits at zMin, the hi ring at zMax.
        for (int i = 0; i < 32; ++i)
        {
            int j = (i + 1) % 32;
            int aLo = 2 * i, aHi = 2 * i + 1;
            int bLo = 2 * j, bHi = 2 * j + 1;

            indices.Add(aLo);
            indices.Add(bLo);
            indices.Add(bHi);

            indices.Add(aLo);
            indices.Add(bHi);
            indices.Add(aHi);
        }

        // End caps close the prism into a watertight manifold with no boundary edges.
        // The non convex silhouette is triangulated with earcut, then each triangle is
        // wound so the cap normal points out of the solid: the zMin cap faces -z and
        // the zMax cap faces +z. The two ring edges each gain a second owner this way.
        var ring = new List<EarcutPoint>(32);
        for (int i = 0; i < 32; ++i)
        {
            ring.Add(new EarcutPoint(points[i].x, points[i].y));
        }
        var polygon = new List<IReadOnlyList<EarcutPoint>> { ring };
        List<uint> cap = Earcut.Triangulate(polygon);

        for (int k = 0; k + 3 <= cap.Count; k += 3)
        {
            int r0 = (int)cap[k], r1 = (int)cap[k + 1], r2 = (int)cap[k + 2];
            PushCap(indices, points, r0, r1, r2, 1, true);  // zMax cap, +z out
            PushCap(indices, points, r0, r1, r2, 0, false); // zMin cap, -z out
        }

        int[] indexArray = indices.ToArray();
        fixed (int* indexPtr = indexArray)
        {
            b3MeshDef def = default;
            def.vertices = vertices;
            def.vertexCount = 64;
            def.indices = indexPtr;
            def.triangleCount = indexArray.Length / 3;
            def.identifyEdges = true;

            m_mesh = b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.customColor = (uint)b3_colorDarkSeaGreen;
        b3SurfaceMaterial material = shapeDef.baseMaterial;
        shapeDef.materials = &material;
        shapeDef.materialCount = 1;
        b3CreateMeshShape(groundId, in shapeDef, in *m_mesh, b3Vec3_one);

        // Back wall: a 0.1 m thick box closing the far side over the full mesh extent.
        b3Vec2 lower = points[0];
        b3Vec2 upper = points[0];
        for (int i = 1; i < 32; ++i)
        {
            lower.x = b3MinFloat(lower.x, points[i].x);
            lower.y = b3MinFloat(lower.y, points[i].y);
            upper.x = b3MaxFloat(upper.x, points[i].x);
            upper.y = b3MaxFloat(upper.y, points[i].y);
        }

        float wallHalfThick = 0.05f;
        b3Vec3 wallCenter = V3(0.5f * (lower.x + upper.x), 0.5f * (lower.y + upper.y), -zMax - wallHalfThick);
        b3BoxHull wall = b3MakeOffsetBoxHull(0.5f * (upper.x - lower.x), 0.5f * (upper.y - lower.y), wallHalfThick,
                                             wallCenter);
        b3CreateHullShape(groundId, in shapeDef, in wall._base);
    }

    // Push one cap triangle, flipping the winding so its z-normal has the wanted sign.
    static void PushCap(List<int> indices, b3Vec2[] poly, int r0, int r1, int r2, int vOffset, bool wantPositiveZ)
    {
        float cross = (poly[r1].x - poly[r0].x) * (poly[r2].y - poly[r0].y) -
                      (poly[r1].y - poly[r0].y) * (poly[r2].x - poly[r0].x);
        bool positive = cross > 0.0f;

        int v0 = 2 * r0 + vOffset;
        int v1 = 2 * r1 + vOffset;
        int v2 = 2 * r2 + vOffset;

        indices.Add(v0);
        if (positive == wantPositiveZ)
        {
            indices.Add(v1);
            indices.Add(v2);
        }
        else
        {
            indices.Add(v2);
            indices.Add(v1);
        }
    }

    // A cylinder built directly along z (depth) so it needs no reorientation.
    static b3HullData* MakeZCylinder(float radius, float zMin, float zMax, int sides)
    {
        b3Vec3* points = stackalloc b3Vec3[64];
        for (int i = 0; i < sides; ++i)
        {
            float angle = (2.0f * B3_PI * i) / sides;
            float c = MathF.Cos(angle);
            float s = MathF.Sin(angle);
            points[2 * i + 0] = V3(radius * c, radius * s, zMin);
            points[2 * i + 1] = V3(radius * c, radius * s, zMax);
        }

        return b3CreateHull(in points[0], 2 * sides, 2 * sides);
    }

    // One gear shaft: a disk and tooth ring at each depth joined by an axle, all on
    // one rigid body so the two depth gears share an angle and read as a clean gear.
    b3BodyId BuildGearBody(b3Pos position, float toothCenterRadius, b3HullData* diskNear, b3HullData* diskFar,
                           b3HullData* axle)
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = position;
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.1f;
        shapeDef.baseMaterial.customColor = (uint)b3_colorSaddleBrown;
        b3CreateHullShape(bodyId, in shapeDef, in *diskNear);
        b3CreateHullShape(bodyId, in shapeDef, in *diskFar);

        shapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
        b3CreateHullShape(bodyId, in shapeDef, in *axle);

        AddTeeth(bodyId, toothCenterRadius, -m_gearZ);
        AddTeeth(bodyId, toothCenterRadius, m_gearZ);

        return bodyId;
    }

    // Chain of capsule links hanging from a body down to the gate. Returns the last link.
    b3BodyId CreateChain(b3BodyId topBodyId, b3Pos attach)
    {
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -m_linkHalfLength, 0.0f), center2 = V3(0.0f, m_linkHalfLength, 0.0f), radius = m_linkRadius };

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.customColor = (uint)b3_colorLightSteelBlue;

        b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
        jointDef.maxMotorTorque = 0.05f;
        jointDef.enableMotor = true;
        jointDef._base.drawScale = 0.2f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        b3Pos position = V3(attach.x, attach.y - m_linkHalfLength, attach.z);

        b3BodyId prevBodyId = topBodyId;
        for (int i = 0; i < m_linkCount; ++i)
        {
            bodyDef.position = position;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);

            b3Pos pivot = V3(position.x, position.y + m_linkHalfLength, attach.z);
            jointDef._base.bodyIdA = prevBodyId;
            jointDef._base.bodyIdB = bodyId;
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(prevBodyId, pivot);
            jointDef._base.localFrameB.p = b3Body_GetLocalPoint(bodyId, pivot);
            b3CreateRevoluteJoint(m_worldId, in jointDef);

            position.y -= 2.0f * m_linkHalfLength;
            prevBodyId = bodyId;
        }

        return prevBodyId;
    }

    // A single gate box raised by both chains and held upright sliding along y.
    void CreateDoor(b3BodyId groundId, b3Pos doorPosition, b3BodyId nearLink, b3BodyId farLink)
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = doorPosition;
        b3BodyId doorId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density *= 0.5f;
        shapeDef.baseMaterial.friction = 0.1f;
        shapeDef.baseMaterial.customColor = b3MakeDebugColor(b3_colorDarkCyan, b3_debugMaterialMetallic);
        b3BoxHull box = b3MakeBoxHull(0.05f, m_doorHalfHeight, m_doorHalfDepth);
        b3CreateHullShape(doorId, in shapeDef, in box._base);

        // Hinge the gate to each chain at its depth.
        b3BodyId* links = stackalloc b3BodyId[2] { nearLink, farLink };
        float* depths = stackalloc float[2] { -m_gearZ, m_gearZ };
        for (int i = 0; i < 2; ++i)
        {
            b3Pos pivot = V3(doorPosition.x, doorPosition.y + m_doorHalfHeight, depths[i]);
            b3RevoluteJointDef hingeDef = b3DefaultRevoluteJointDef();
            hingeDef._base.bodyIdA = links[i];
            hingeDef._base.bodyIdB = doorId;
            hingeDef._base.localFrameA.p = b3Body_GetLocalPoint(links[i], pivot);
            hingeDef._base.localFrameB.p = V3(0.0f, m_doorHalfHeight, depths[i]);
            hingeDef.enableMotor = true;
            hingeDef.maxMotorTorque = 50.0f;
            b3CreateRevoluteJoint(m_worldId, in hingeDef);
        }

        // Prismatic axis is frame A local x, so rotate it onto world y.
        b3Quat slideAxis = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisX, b3Vec3_axisY);
        b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = doorId;
        jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, doorPosition);
        jointDef._base.localFrameA.q = slideAxis;
        jointDef._base.localFrameB.p = V3(0.0f, 0.0f, 0.0f);
        jointDef._base.localFrameB.q = slideAxis;
        jointDef.maxMotorForce = 200.0f;
        jointDef.enableMotor = true;
        jointDef._base.collideConnected = true;
        b3CreatePrismaticJoint(m_worldId, in jointDef);
    }

    // Ring of 16 teeth around the gear rim at depth zCenter, in the body frame. Box3D
    // has no rounded hulls, so each tooth tapers tangentially toward the tip to clear
    // the meshing teeth the way Box2D's rounded teeth do.
    static void AddTeeth(b3BodyId bodyId, float centerRadius, float zCenter)
    {
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.1f;
        shapeDef.baseMaterial.customColor = (uint)b3_colorGray;

        int count = 16;
        float deltaAngle = 2.0f * B3_PI / count;

        float hx = m_toothHalfWidth;                       // radial half extent
        float hz = m_gearHalfDepth;                        // depth half extent
        float baseHalf = m_toothHalfHeight;                // tangential half width at the base
        float tipHalf = m_toothHalfHeight - m_toothRadius; // narrower at the tip

        b3Vec3* local = stackalloc b3Vec3[8];
        b3Vec3* points = stackalloc b3Vec3[8];

        for (int i = 0; i < count; ++i)
        {
            b3Quat q = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, i * deltaAngle);
            b3Vec3 center = b3RotateVector(q, V3(centerRadius, 0.0f, 0.0f));
            center.z = zCenter;

            // Base at the inner radius, narrower tip at the outer radius.
            local[0] = V3(-hx, -baseHalf, -hz);
            local[1] = V3(-hx, baseHalf, -hz);
            local[2] = V3(-hx, baseHalf, hz);
            local[3] = V3(-hx, -baseHalf, hz);
            local[4] = V3(hx, -tipHalf, -hz);
            local[5] = V3(hx, tipHalf, -hz);
            local[6] = V3(hx, tipHalf, hz);
            local[7] = V3(hx, -tipHalf, hz);

            for (int k = 0; k < 8; ++k)
            {
                points[k] = b3Add(center, b3RotateVector(q, local[k]));
            }

            b3HullData* tooth = b3CreateHull(in points[0], 8, 8);
            b3CreateHullShape(bodyId, in shapeDef, in *tooth);
            b3DestroyHull(tooth);
        }
    }

    void CreateDebris()
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.3f;

        b3HexColor* colors = stackalloc b3HexColor[5]
        {
            b3_colorGray, b3_colorGainsboro, b3_colorLightGray, b3_colorLightSlateGray, b3_colorDarkGray,
        };

        b3HullData* rockHull = b3CreateRock(m_rockRadius);

        float x = -5.0f;
        int xCount = 12, yCount = 10;
        for (int i = 0; i < xCount; ++i)
        {
            float y = 6.5f - 0.25f * i;
            for (int j = 0; j < yCount; ++j)
            {
                // Spread the debris across the depth of the stairwell.
                bodyDef.position = V3(x, y, RandomFloatRange(-1.65f, 0.35f));
                bodyDef.rotation = RandomQuat();
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                shapeDef.baseMaterial.customColor = (uint)colors[(int)RandomIntRange(0, 4)];
                b3CreateHullShape(bodyId, in shapeDef, in *rockHull);

                y += 0.2f;
            }
            x += 0.3f;
        }

        b3DestroyHull(rockHull);
    }

    void SetMotorSpeed(float speed)
    {
        b3RevoluteJoint_SetMotorSpeed(m_driverId, speed);
        b3Joint_WakeBodies(m_driverId);
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Motor", ref m_enableMotor))
        {
            b3RevoluteJoint_EnableMotor(m_driverId, m_enableMotor);
            b3Joint_WakeBodies(m_driverId);
        }

        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Max Torque", ref m_motorTorque, 0.0f, 100000.0f, "%.0f"))
        {
            b3RevoluteJoint_SetMaxMotorTorque(m_driverId, m_motorTorque);
            b3Joint_WakeBodies(m_driverId);
        }

        if (UI.SliderFloat("Speed", ref m_motorSpeed, -0.3f, 0.3f, "%.2f"))
        {
            SetMotorSpeed(m_motorSpeed);
        }

        UI.PopItemWidth();

        return true;
    }

    const float m_gearRadius = 1.0f;
    const float m_gearHalfDepth = 0.125f; // 25 cm gear depth
    const float m_gearZ = 1.5f;           // near and far gear planes
    const float m_axleRadius = 0.2f;
    const float m_toothHalfWidth = 0.11f;
    const float m_toothHalfHeight = 0.09f;
    const float m_toothRadius = 0.03f;
    const float m_linkHalfLength = 0.07f;
    const float m_linkRadius = 0.05f;
    const int m_linkCount = 40;
    const float m_doorHalfHeight = 1.5f;
    const float m_doorHalfDepth = 1.95f;
    const int m_gearSides = 24;
    const int m_axleSides = 12;
    const float m_rockRadius = 0.3f;

    b3MeshData* m_mesh;
    b3JointId m_driverId;
    float m_motorTorque;
    float m_motorSpeed;
    bool m_enableMotor;
}

static class SampleJointRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Joints", "Distance Joint", c => new DistanceJoint(c));
        SampleRegistry.RegisterSample("Joints", "Filter", c => new FilterJoint(c));
        SampleRegistry.RegisterSample("Joints", "Motor Joint", c => new MotorJoint(c));
        SampleRegistry.RegisterSample("Joints", "Top Down Friction", c => new TopDownFriction(c));
        SampleRegistry.RegisterSample("Joints", "Prismatic", c => new PrismaticJoint(c));
        SampleRegistry.RegisterSample("Joints", "Spherical", c => new SphericalJoint(c));
        SampleRegistry.RegisterSample("Joints", "Spherical Motor Frame", c => new SphericalMotorFrame(c));
        SampleRegistry.RegisterSample("Joints", "Parallel Spring", c => new ParallelJoint(c));
        SampleRegistry.RegisterSample("Joints", "Revolute", c => new RevoluteJoint(c));
        SampleRegistry.RegisterSample("Joints", "Weld", c => new WeldJoint(c));
        SampleRegistry.RegisterSample("Joints", "Wheel", c => new WheelJoint(c));
        SampleRegistry.RegisterSample("Joints", "Ball and Chain", c => new BallAndChain(c));
        SampleRegistry.RegisterSample("Joints", "Door", c => new Door(c));
        SampleRegistry.RegisterSample("Joints", "Bridge", c => new Bridge(c));
        SampleRegistry.RegisterSample("Joints", "Fold Out", c => new FoldOut(c));
        SampleRegistry.RegisterSample("Joints", "Locked Joints", c => new LockedJoints(c));
        SampleRegistry.RegisterSample("Joints", "Motion Lock Joint", c => new MotionLockJoint(c));
        SampleRegistry.RegisterSample("Joints", "Driving", c => new Driving(c));
        SampleRegistry.RegisterSample("Joints", "Gear Lift", c => new GearLift(c));
    }
#pragma warning restore CA2255
}
