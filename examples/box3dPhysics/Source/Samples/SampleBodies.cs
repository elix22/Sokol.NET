// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_bodies.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Bodies;

public unsafe class BodyType : Sample
{
    public BodyType(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 30.0f, V3(0.0f, 1.5f, 0.0f));
        }

        m_type = b3_dynamicBody;
        m_isEnabled = true;

        b3BodyId groundId = AddGroundBox(20.0f);

        // Define attachment
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-2.0f, 3.0f, 0.0f);
            bodyDef.name = "attach1";
            m_attachmentId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.5f, 2.0f, 0.5f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 1.0f;
            b3CreateHullShape(m_attachmentId, in shapeDef, in box._base);
        }

        // Define second attachment
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = m_type;
            bodyDef.isEnabled = m_isEnabled;
            bodyDef.position = V3(3.0f, 3.0f, 0.0f);
            bodyDef.name = "attach2";
            m_secondAttachmentId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.5f, 2.0f, 0.5f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 1.0f;
            b3CreateHullShape(m_secondAttachmentId, in shapeDef, in box._base);
        }

        // Define platform
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = m_type;
            bodyDef.isEnabled = m_isEnabled;
            bodyDef.position = V3(-4.0f, 5.0f, 0.0f);
            bodyDef.name = "platform";
            m_platformId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeTransformedBoxHull(
                0.5f, 4.0f, 0.5f, T(V3(4.0f, 0.0f, 0.0f), b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.5f * B3_PI)));

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.0f;
            b3CreateHullShape(m_platformId, in shapeDef, in box._base);

            b3RevoluteJointDef revoluteDef = b3DefaultRevoluteJointDef();
            b3Pos pivot = V3(-2.0f, 5.0f, 0.0f);
            revoluteDef._base.bodyIdA = m_attachmentId;
            revoluteDef._base.bodyIdB = m_platformId;
            revoluteDef._base.localFrameA.p = b3Body_GetLocalPoint(m_attachmentId, pivot);
            revoluteDef._base.localFrameB.p = b3Body_GetLocalPoint(m_platformId, pivot);
            revoluteDef.maxMotorTorque = 50.0f;
            revoluteDef.enableMotor = true;
            b3CreateRevoluteJoint(m_worldId, in revoluteDef);

            pivot = V3(3.0f, 5.0f, 0.0f);
            revoluteDef._base.bodyIdA = m_secondAttachmentId;
            revoluteDef._base.bodyIdB = m_platformId;
            revoluteDef._base.localFrameA.p = b3Body_GetLocalPoint(m_secondAttachmentId, pivot);
            revoluteDef._base.localFrameB.p = b3Body_GetLocalPoint(m_platformId, pivot);
            revoluteDef.maxMotorTorque = 50.0f;
            revoluteDef.enableMotor = true;
            b3CreateRevoluteJoint(m_worldId, in revoluteDef);

            b3PrismaticJointDef prismaticDef = b3DefaultPrismaticJointDef();
            b3Pos anchor = V3(0.0f, 5.0f, 0.0f);
            prismaticDef._base.bodyIdA = groundId;
            prismaticDef._base.bodyIdB = m_platformId;
            prismaticDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, anchor);
            prismaticDef._base.localFrameB.p = b3Body_GetLocalPoint(m_platformId, anchor);
            prismaticDef.maxMotorForce = 1000.0f;
            prismaticDef.motorSpeed = 0.0f;
            prismaticDef.enableMotor = true;
            prismaticDef.lowerTranslation = -10.0f;
            prismaticDef.upperTranslation = 10.0f;
            prismaticDef.enableLimit = true;

            b3CreatePrismaticJoint(m_worldId, in prismaticDef);

            m_speed = 3.0f;
        }

        // Create a payload
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-3.0f, 8.0f, 0.0f);
            bodyDef.name = "crate1";
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.75f, 0.75f, 0.75f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.0f;

            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }

        // Create a second payload
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = m_type;
            bodyDef.isEnabled = m_isEnabled;
            bodyDef.position = V3(2.0f, 8.0f, 0.0f);
            bodyDef.name = "crate2";
            m_secondPayloadId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.75f, 0.75f, 0.75f);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.0f;

            b3CreateHullShape(m_secondPayloadId, in shapeDef, in box._base);
        }

        // Create a separate body on the ground
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = m_type;
            bodyDef.isEnabled = m_isEnabled;
            bodyDef.position = V3(8.0f, 0.2f, 0.0f);
            bodyDef.name = "debris";
            m_touchingBodyId = b3CreateBody(m_worldId, in bodyDef);

            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 0.0f), center2 = V3(1.0f, 0.0f, 0.0f), radius = 0.25f };

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.0f;

            b3CreateCapsuleShape(m_touchingBodyId, in shapeDef, in capsule);
        }

        // Create a separate floating body
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = m_type;
            bodyDef.isEnabled = m_isEnabled;
            bodyDef.position = V3(-8.0f, 12.0f, 0.0f);
            bodyDef.gravityScale = 0.0f;
            bodyDef.name = "floater";
            m_floatingBodyId = b3CreateBody(m_worldId, in bodyDef);

            b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.5f, 0.0f), radius = 0.25f };

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.0f;

            b3CreateSphereShape(m_floatingBodyId, in shapeDef, in sphere);
        }
    }

    public override bool DrawControls()
    {
        if (UI.RadioButton("Static", m_type == b3_staticBody))
        {
            m_type = b3_staticBody;
            b3Body_SetType(m_platformId, b3_staticBody);
            b3Body_SetType(m_secondAttachmentId, b3_staticBody);
            b3Body_SetType(m_secondPayloadId, b3_staticBody);
            b3Body_SetType(m_touchingBodyId, b3_staticBody);
            b3Body_SetType(m_floatingBodyId, b3_staticBody);
        }

        if (UI.RadioButton("Kinematic", m_type == b3_kinematicBody))
        {
            m_type = b3_kinematicBody;
            b3Body_SetType(m_platformId, b3_kinematicBody);
            b3Body_SetLinearVelocity(m_platformId, V3(-m_speed, 0.0f, 0.0f));
            b3Body_SetAngularVelocity(m_platformId, b3Vec3_zero);

            b3Body_SetType(m_secondAttachmentId, b3_kinematicBody);
            b3Body_SetLinearVelocity(m_secondAttachmentId, b3Vec3_zero);
            b3Body_SetAngularVelocity(m_secondAttachmentId, b3Vec3_zero);

            b3Body_SetType(m_secondPayloadId, b3_kinematicBody);
            b3Body_SetType(m_touchingBodyId, b3_kinematicBody);
            b3Body_SetType(m_floatingBodyId, b3_kinematicBody);
        }

        if (UI.RadioButton("Dynamic", m_type == b3_dynamicBody))
        {
            m_type = b3_dynamicBody;
            b3Body_SetType(m_platformId, b3_dynamicBody);
            b3Body_SetType(m_secondAttachmentId, b3_dynamicBody);
            b3Body_SetType(m_secondPayloadId, b3_dynamicBody);
            b3Body_SetType(m_touchingBodyId, b3_dynamicBody);
            b3Body_SetType(m_floatingBodyId, b3_dynamicBody);
        }

        if (UI.Checkbox("Enable", ref m_isEnabled))
        {
            if (m_isEnabled)
            {
                b3Body_Enable(m_attachmentId);
                b3Body_Enable(m_secondPayloadId);
                b3Body_Enable(m_floatingBodyId);
            }
            else
            {
                b3Body_Disable(m_attachmentId);
                b3Body_Disable(m_secondPayloadId);
                b3Body_Disable(m_floatingBodyId);
            }
        }

        return true;
    }

    public override void Step()
    {
        // Drive the kinematic body.
        if (m_type == b3_kinematicBody)
        {
            b3Pos p = b3Body_GetPosition(m_platformId);
            b3Vec3 v = b3Body_GetLinearVelocity(m_platformId);

            if ((p.x < -14.0f && v.x < 0.0f) || (p.x > 6.0f && v.x > 0.0f))
            {
                v.x = -v.x;
                b3Body_SetLinearVelocity(m_platformId, v);
            }
        }

        base.Step();
    }

    b3BodyId m_attachmentId;
    b3BodyId m_secondAttachmentId;
    b3BodyId m_platformId;
    b3BodyId m_secondPayloadId;
    b3BodyId m_touchingBodyId;
    b3BodyId m_floatingBodyId;
    b3BodyType m_type;
    float m_speed;
    bool m_isEnabled;
}

public unsafe class SpinningBooks : Sample
{
    public SpinningBooks(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 10.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(10.0f);

        b3BoxHull box = b3MakeBoxHull(0.35f, 0.08f, 0.5f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position = V3(-2.0f, 2.0f, 0.0f);
        bodyDef.angularVelocity = V3(5.0f, 0.01f, 0.01f);

        b3BodyId body1 = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(body1, in shapeDef, in box._base);

        bodyDef.position = V3(0.0f, 2.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.01f, 5.0f, 0.01f);

        b3BodyId body2 = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(body2, in shapeDef, in box._base);

        bodyDef.position = V3(2.0f, 2.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.01f, 0.01f, -5.0f);

        b3BodyId body3 = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(body3, in shapeDef, in box._base);
    }
}

// Dzhanibekov effect
public unsafe class GyroscopicTorque : Sample
{
    public GyroscopicTorque(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 20.0f, 4.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 2.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, -0.5f * B3_PI);
        bodyDef.gravityScale = 0.0f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.updateBodyMass = false;
        b3HullData* cylinder = b3CreateCylinder(0.6f, 0.15f, 0.0f, 32);
        b3BoxHull box = b3MakeBoxHull(1.0f, 0.05f, 0.1f);
        b3CreateHullShape(m_bodyId, in shapeDef, in *cylinder);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);
        b3Body_ApplyMassFromShapes(m_bodyId);

        // Set the angular velocity after creating the shapes and the local center of mass is fixed.
        b3Body_SetAngularVelocity(m_bodyId, V3(0.01f, 0.01f, 10.0f));

        b3DestroyHull(cylinder);
    }

    public override void Step()
    {
        base.Step();

        b3Pos c = b3Body_GetWorldCenter(m_bodyId);
        DrawTextLine("center %.3g %.3g %.3g", c.x, c.y, c.z);
    }

    b3BodyId m_bodyId;
}

// Spinning tops. Ported from PEEL.
// Each top is tilted and spun about its symmetry axis. Gravity torque about the tip is what makes
// them precess instead of toppling. The first top carries a diagnostic that compares the measured
// precession rate against the classical heavy top solution.
public unsafe class GyroscopicPrecession : Sample
{
    public GyroscopicPrecession(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(40.0f, 30.0f, 75.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(40.0f);

        // Top shape: a wide n-gon rim up top and a point at the origin, so it balances on its tip.
        const int numSegs = 7;
        const float r = 2.0f;
        const float h = 2.0f;
        b3Vec3* hullPoints = stackalloc b3Vec3[numSegs + 1];
        const float dphi = 2.0f * B3_PI / numSegs;
        for (int i = 0; i < numSegs; ++i)
        {
            hullPoints[i] = V3(r * MathF.Cos(i * dphi), h, r * MathF.Sin(i * dphi));
        }
        hullPoints[numSegs] = b3Vec3_zero;
        b3HullData* hull = b3CreateHull(in hullPoints[0], numSegs + 1, numSegs + 1);

        // Capsule for testing alternate shapes. Keep this.
        //b3Capsule capsule = {{0.0f, -0.6f, 0.0f}, {0.0f, 0.6f, 0.0f }, 0.4f};

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.1f;

        // Tilt the top, then spin it about its own symmetry axis. Gravity does the rest.
        b3Quat rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 15.0f * B3_PI / 180.0f);
        b3Vec3 angularVelocity = b3RotateVector(rotation, V3(0.0f, 75.0f, 0.0f));

        const int count = 8;
        const float separation = 6.0f;
        for (int x = 0; x < count; ++x)
        {
            for (int z = 0; z < count; ++z)
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3_dynamicBody;
                bodyDef.position = V3((x - count / 2) * separation, h, (z - count / 2) * separation);
                bodyDef.rotation = rotation;

                // The spin rate exceeds the default cap, so bypass it as the test intends.
                bodyDef.allowFastRotation = true;

                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in *hull);

                //b3CreateCapsuleShape( bodyId, &shapeDef, &capsule );

                b3Body_SetAngularVelocity(bodyId, angularVelocity);

                if (x == 0 && z == 0)
                {
                    m_topId = bodyId;
                }
            }
        }

        b3DestroyHull(hull);

        // Mass properties of the measured top. The tip sits at the body origin, so the pivot distance is
        // just the height of the center of mass, and the symmetry axis is the local up axis.
        b3MassData massData = b3Body_GetMassData(m_topId);
        m_mass = massData.mass;
        m_pivotDistance = massData.center.y;
        m_spinInertia = massData.inertia.cy.y;

        // Transverse inertia belongs about the pivot, not the center of mass
        float transverse = 0.5f * (massData.inertia.cx.x + massData.inertia.cz.z);
        m_transverseInertia = transverse + m_mass * m_pivotDistance * m_pivotDistance;

        m_gravity = b3Length(b3World_GetGravity(m_worldId));

        m_azimuth = 0.0f;
        m_actualAngle = 0.0f;
        m_expectedAngle = 0.0f;
        m_elapsed = 0.0f;
        m_groundTime = 0.0f;
        m_rate = 0.0f;
        m_measuring = false;
    }

    // Steady precession rate of a heavy symmetric top about the vertical. The slow root of
    // I1 * W^2 * cos(tilt) - I3 * spin * W + M * g * d = 0. Goldstein 5.7.
    // Collapses to torque over spin momentum for a fast top.
    float ExpectedRate(float spin, float cosTilt)
    {
        float momentum = m_spinInertia * spin;
        float torque = m_mass * m_gravity * m_pivotDistance;
        if (momentum <= FLT_EPSILON)
        {
            return 0.0f;
        }

        float a = m_transverseInertia * cosTilt;
        float discriminant = momentum * momentum - 4.0f * a * torque;
        if (a <= FLT_EPSILON || discriminant < 0.0f)
        {
            // Axis at or past horizontal, or spinning too slowly to precess steadily
            return torque / momentum;
        }

        return (momentum - MathF.Sqrt(discriminant)) / (2.0f * a);
    }

    public override void Step()
    {
        base.Step();

        bool isAwake = b3Body_IsAwake(m_topId);
        if (isAwake == false)
        {
            DrawTextLine("top is sleeping");
            return;
        }

        b3Pos tip = b3Body_GetPosition(m_topId);
        b3Quat quat = b3Body_GetRotation(m_topId);
        b3Vec3 axis = b3RotateVector(quat, b3Vec3_axisY);
        b3Vec3 omega = b3Body_GetAngularVelocity(m_topId);
        float spin = b3Dot(omega, axis);
        float cosTilt = b3ClampFloat(axis.y, -1.0f, 1.0f);
        float expected = ExpectedRate(spin, cosTilt);

        if (m_didStep)
        {
            float timeStep = 1.0f / m_context.hertz;

            // Gravity exerts no torque about the center of mass while the top is airborne, so the pivot
            // solution only applies once the tip lands. Give the landing impulse time to wash out too,
            // otherwise it biases the average for the rest of the run.
            if (tip.y < 0.05f)
            {
                m_groundTime += timeStep;
            }

            if (m_measuring == false)
            {
                if (m_groundTime > 0.5f)
                {
                    m_measuring = true;
                    m_azimuth = b3Atan2(-axis.z, axis.x);
                }
            }
            else
            {
                // Right handed angle of the symmetry axis about the world up axis
                float azimuth = b3Atan2(-axis.z, axis.x);
                float delta = b3UnwindAngle(azimuth - m_azimuth);
                m_azimuth = azimuth;

                m_actualAngle += delta;
                m_expectedAngle += expected * timeStep;
                m_elapsed += timeStep;

                // Nutation swings the instantaneous rate between zero and twice the mean, so filter it
                // with a one second time constant.
                float alpha = timeStep / (timeStep + 1.0f);
                m_rate += alpha * (delta / timeStep - m_rate);
            }
        }

        DrawLine(tip, b3OffsetPos(tip, 5.0f * axis), MakeColor(b3_colorYellow));

        DrawTextLine("spin %.1f rad/s, tilt %.1f deg", spin, (180.0f / B3_PI) * MathF.Acos(cosTilt));
        DrawTextLine("precession: expected %.4f rad/s, actual %.4f rad/s", expected, m_rate);

        if (m_elapsed > 0.0f)
        {
            // Average both sides over the same window. The spin decays, so the expected rate drifts with it.
            float expectedAverage = m_expectedAngle / m_elapsed;
            float actualAverage = m_actualAngle / m_elapsed;
            float error = expectedAverage != 0.0f ? 100.0f * (actualAverage - expectedAverage) / expectedAverage : 0.0f;
            DrawTextLine("%.1f s average: expected %.4f, actual %.4f, error %+.1f%%", m_elapsed, expectedAverage, actualAverage,
                         error);
        }
        else
        {
            DrawTextLine("waiting for the tip to land");
        }
    }

    b3BodyId m_topId;
    float m_mass;
    float m_gravity;
    float m_pivotDistance;
    float m_spinInertia;
    float m_transverseInertia;
    float m_azimuth;
    float m_actualAngle;
    float m_expectedAngle;
    float m_elapsed;
    float m_groundTime;
    float m_rate;
    bool m_measuring;
}

// This show that gyroscopic torque is necessary for plausible behavior on long skinny objects.
public unsafe class SpinningCapsule : Sample
{
    public SpinningCapsule(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(30.0f, 25.0f, 15.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_length = 4.0f;
        m_tolerance = b3World_GetIsotropicInertiaTolerance(m_worldId);
        CreateScene();
    }

    void CreateScene()
    {
        // The tolerance only applies to bodies created after it is set
        b3Capacity capacity = default;
        CreateWorld(&capacity);
        b3World_SetIsotropicInertiaTolerance(m_worldId, m_tolerance);

        AddGroundBox(20.0f);

        float radius = 0.2f;
        float halfLength = 0.5f * m_length;
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -halfLength, 0.0f), center2 = V3(0.0f, halfLength, 0.0f), radius = radius };

        // Stand on the lower cap, tilted about it
        b3Quat rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 15.0f * B3_PI / 180.0f);
        b3Vec3 axis = b3RotateVector(rotation, b3Vec3_axisY);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = b3OffsetPos(V3(0.0f, radius, 0.0f), halfLength * axis);
        bodyDef.rotation = rotation;
        bodyDef.angularVelocity = 20.0f * axis;
        m_capsuleId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateCapsuleShape(m_capsuleId, in shapeDef, in capsule);
    }

    public override bool DrawControls()
    {
        bool changed = false;

        UI.PushItemWidth(10.0f * UI.GetFontSize());
        changed |= UI.SliderFloat("Length", ref m_length, 0.0f, 8.0f, "%.1f");
        changed |= UI.SliderFloat("Tolerance", ref m_tolerance, 0.0f, 1.0f, "%.3f");
        UI.PopItemWidth();

        if (UI.Button("Reset") || changed)
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        // Same measure the world uses to skip the gyroscopic solve: the deviatoric part of the inertia
        // relative to its mean.
        b3Matrix3 inertia = b3Body_GetLocalRotationalInertia(m_capsuleId);
        float mean = (inertia.cx.x + inertia.cy.y + inertia.cz.z) / 3.0f;
        float dx = inertia.cx.x - mean;
        float dy = inertia.cy.y - mean;
        float dz = inertia.cz.z - mean;
        float offDiagonal = inertia.cy.x * inertia.cy.x + inertia.cz.x * inertia.cz.x + inertia.cz.y * inertia.cz.y;
        float deviation = dx * dx + dy * dy + dz * dz + 2.0f * offDiagonal;
        float anisotropy = mean > 0.0f ? MathF.Sqrt(2.0f * deviation / 3.0f) / mean : 0.0f;
        bool isGyroscopic = anisotropy > m_tolerance;

        b3Pos center = b3Body_GetWorldCenter(m_capsuleId);
        b3Vec3 axis = b3RotateVector(b3Body_GetRotation(m_capsuleId), b3Vec3_axisY);
        b3Vec3 omega = b3Body_GetAngularVelocity(m_capsuleId);
        float tilt = MathF.Acos(b3ClampFloat(b3AbsFloat(axis.y), 0.0f, 1.0f));

        DrawLine(center, b3OffsetPos(center, 0.2f * omega), MakeColor(b3_colorYellow));

        DrawTextLine("anisotropy %.2f, gyroscopic torque %s", anisotropy, isGyroscopic ? "on" : "off");
        DrawTextLine("tilt %.0f deg, spin %.1f rad/s", (180.0f / B3_PI) * tilt, b3Dot(omega, axis));
    }

    b3BodyId m_capsuleId;
    float m_length;
    float m_tolerance;
}

public unsafe class Weeble : Sample
{
    public Weeble(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 25.0f, b3Pos_zero);
        }

        AddGroundBox(30.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 3.0f, 0.0f);
        m_weebleId = b3CreateBody(m_worldId, in bodyDef);

        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -1.0f, 0.0f), center2 = V3(0.0f, 1.0f, 0.0f), radius = 1.0f };
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.1f;
        b3CreateCapsuleShape(m_weebleId, in shapeDef, in capsule);

        float mass = b3Body_GetMass(m_weebleId);
        b3Matrix3 inertiaTensor = b3Body_GetLocalRotationalInertia(m_weebleId);

        b3Vec3 offset = V3(0.0f, -1.5f, 0.0f);

        // See: https://en.wikipedia.org/wiki/Parallel_axis_theorem
        inertiaTensor = b3AddMM(inertiaTensor, b3Steiner(mass, offset));

        b3MassData massData = new b3MassData
        {
            mass = mass,
            center = offset,
            inertia = inertiaTensor,
        };

        b3Body_SetMassData(m_weebleId, massData);

        m_explosionPosition = V3(0.0f, -0.1f, 0.0f);
        m_explosionRadius = 8.0f;
        m_explosionMagnitude = 20000.0f;
    }

    public override bool DrawControls()
    {
        if (UI.Button("Teleport"))
        {
            b3Body_SetTransform(m_weebleId, V3(0.0f, 5.0f, 0.0f), b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.95f * B3_PI));
            b3Body_SetAwake(m_weebleId, true);
        }

        if (UI.Button("Explode"))
        {
            b3ExplosionDef def = b3DefaultExplosionDef();
            def.position = m_explosionPosition;
            def.radius = m_explosionRadius;
            def.falloff = 0.1f;
            def.impulsePerArea = m_explosionMagnitude;
            b3World_Explode(m_worldId, in def);
        }
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        UI.SliderFloat("Magnitude", ref m_explosionMagnitude, -100000.0f, 100000.0f, "%.0f");

        UI.PopItemWidth();
        return true;
    }

    public override void Step()
    {
        base.Step();

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_explosionRadius };
        DrawWireSphere(T(m_explosionPosition, b3Quat_identity), in sphere, 64, MakeColor(b3_colorAzure));

        // This shows how to get the velocity of a point on a body
        b3Vec3 localPoint = V3(0.0f, 2.0f, 0.0f);
        b3Pos worldPoint = b3Body_GetWorldPoint(m_weebleId, localPoint);

        b3Vec3 v1 = b3Body_GetLocalPointVelocity(m_weebleId, localPoint);
        b3Vec3 v2 = b3Body_GetWorldPointVelocity(m_weebleId, worldPoint);

        b3Vec3 offset = V3(0.05f, 0.0f, 0.0f);
        DrawLine(worldPoint, worldPoint + v1, MakeColor(b3_colorRed));
        DrawLine(worldPoint + offset, worldPoint + v2 + offset, MakeColor(b3_colorGreen));
    }

    b3BodyId m_weebleId;
    b3Pos m_explosionPosition;
    float m_explosionRadius;
    float m_explosionMagnitude;
}

public unsafe class DisableBody : Sample
{
    public const int e_count = 4;

    public DisableBody(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 10.0f, b3Pos_zero);
        }

        AddGroundBox(20.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        float linkRadius = 0.1f;
        float linkLength = 5.0f * linkRadius;
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 0.0f), center2 = V3(0.0f, -linkLength, 0.0f), radius = linkRadius };

        b3BodyId parentId = default;
        for (int link = 0; link < e_count; ++link)
        {
            bodyDef.position = V3(0.0f, ((float)e_count - link) * linkLength + 1.0f, 0.0f);
            bodyDef.type = B3_IS_NULL(parentId) ? b3_kinematicBody : b3_dynamicBody;
            b3BodyId childId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(childId, in shapeDef, in capsule);
            m_bodyIds[link] = childId;

            if (B3_IS_NON_NULL(parentId))
            {
                b3WeldJointDef jointDef = b3DefaultWeldJointDef();
                jointDef._base.bodyIdA = parentId;
                jointDef._base.bodyIdB = childId;
                jointDef._base.localFrameA.p = V3(0.0f, -linkLength, 0.0f);
                jointDef.angularHertz = 10.0f;
                jointDef.angularDampingRatio = 1.0f;
                b3CreateWeldJoint(m_worldId, in jointDef);
            }

            parentId = childId;
        }

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(3.0f, 3.0f, 0.0f);
        m_ballId = b3CreateBody(m_worldId, in bodyDef);

        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.5f };
        b3CreateSphereShape(m_ballId, in shapeDef, in sphere);
    }

    public override bool DrawControls()
    {
        {
            bool enabled = b3Body_IsEnabled(m_bodyIds[2]);
            if (UI.Checkbox("Enable Link", ref enabled))
            {
                if (enabled)
                {
                    b3Body_Enable(m_bodyIds[2]);
                }
                else
                {
                    b3Body_Disable(m_bodyIds[2]);
                }
            }
        }

        {
            bool enabled = b3Body_IsEnabled(m_ballId);
            if (UI.Checkbox("Enable Ball", ref enabled))
            {
                if (enabled)
                {
                    b3Body_Enable(m_ballId);
                }
                else
                {
                    b3Body_Disable(m_ballId);
                }
            }
        }

        return true;
    }

    public override void Step()
    {
        b3Body_ApplyLinearImpulseToCenter(m_bodyIds[2], V3(0.0f, 0.1f, 0.0f), true);

        base.Step();
    }

    b3BodyId[] m_bodyIds = new b3BodyId[e_count];
    b3BodyId m_ballId;
}

public unsafe class BodyCast : Sample
{
    public BodyCast(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(120.0f, 30.0f, 20.0f, V3(0.0f, 1.5f, 0.0f));
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_kinematicBody;
        bodyDef.position = V3(5.0f, 5.0f, 0.0f);
        bodyDef.angularVelocity = V3(0.1f, -0.1f, 0.1f);
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        m_cylinder = b3CreateCylinder(2.0f, 0.5f, 0.0f, 16);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateHullShape(m_bodyId, in shapeDef, in *m_cylinder);

        m_transform.p = V3(-10.0f, 2.0f, 0.0f);
        m_transform.q = b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, -2.0f, 3.0f)), 0.75f * B3_PI);

        m_baseTranslation = b3Pos_zero;
        m_baseX = 0;
        m_baseY = 0;
        m_origin = b3Pos_zero;
        m_tracking = false;
    }

    public override void Dispose()
    {
        if (m_cylinder != null)
        {
            b3DestroyHull(m_cylinder);
            m_cylinder = null;
        }
        base.Dispose();
    }

    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (button == 0 && modifiers == MOD_SHIFT)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            m_origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_baseTranslation = m_transform.p;
            m_tracking = true;
        }
        else
        {
            m_tracking = false;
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
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3Pos origin = pickRay.origin + 10.0f * b3Normalize(pickRay.translation);
            m_transform.p = m_baseTranslation + b3SubPos(origin, m_origin);
        }
    }

    public override void Render()
    {
        base.Render();

        DrawGroundGrid(10);
        b3WorldTransform t = T(V3(0.0f, 0.1f, 0.0f), b3Quat_identity);
        DrawAxes(t, 4.0f);

        DrawHull(m_transform, in *m_cylinder, MakeColor(b3_colorBlue));
    }

    public override void Step()
    {
        // Cast ray
        {
            b3Pos origin = V3(-9.75f, 3.0f, -4.0f);
            b3Vec3 translation = V3(0.0f, 0.0f, 8.0f);
            b3QueryFilter filter = b3DefaultQueryFilter();
            float maxFraction = 1.0f;
            b3BodyCastResult result = b3Body_CastRay(m_bodyId, origin, translation, filter, maxFraction, m_transform);

            DrawLine(origin, origin + maxFraction * translation, MakeColor(b3_colorCyan));

            if (result.hit)
            {
                b3Pos hitPoint = result.point;
                DrawLine(hitPoint, hitPoint + 0.2f * result.normal, MakeColor(b3_colorYellow));
                DrawPoint(hitPoint, 10.0f, MakeColor(b3_colorYellow));
            }

            DrawPoint(origin, 10.0f, MakeColor(b3_colorGreen));
            DrawPoint(origin + translation, 10.0f, MakeColor(b3_colorRed));
        }

        // Cast sphere
        {
            b3Pos origin = V3(-14.5f, 2.5f, 0.5f);
            b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.2f };

            b3ShapeProxy proxy = new b3ShapeProxy { points = &sphere.center, count = 1, radius = sphere.radius };
            b3Vec3 translation = V3(8.0f, 0.0f, 0.0f);
            b3QueryFilter filter = b3DefaultQueryFilter();
            float maxFraction = 1.0f;
            bool canEncroach = true;
            b3BodyCastResult result =
                b3Body_CastShape(m_bodyId, origin, in proxy, translation, filter, maxFraction, canEncroach, m_transform);

            b3Pos sphereCenter = b3OffsetPos(origin, sphere.center);
            if (result.hit)
            {
                b3WorldTransform t = T(origin + result.fraction * translation, b3Quat_identity);
                DrawSolidSphere(t, sphere, MakeColor(b3_colorGreen));
                b3Pos hitPoint = result.point;
                DrawLine(hitPoint, hitPoint + 0.2f * result.normal, MakeColor(b3_colorYellow));
            }
            else
            {
                b3WorldTransform t = T(origin + maxFraction * translation, b3Quat_identity);
                DrawSolidSphere(t, sphere, MakeColor(b3_colorWhite));
            }

            DrawLine(sphereCenter, sphereCenter + maxFraction * translation, MakeColor(b3_colorWhite));
            DrawPoint(sphereCenter, 10.0f, MakeColor(b3_colorGreen));
            DrawPoint(sphereCenter + maxFraction * translation, 10.0f, MakeColor(b3_colorRed));
        }

        // Overlap capsule
        {
            b3Pos origin = V3(-10.0f, 1.0f, 0.5f);
            b3Capsule capsule = new b3Capsule { center1 = V3(-.5f, 1.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.5f };
            b3ShapeProxy proxy = new b3ShapeProxy { points = &capsule.center1, count = 2, radius = capsule.radius };
            bool overlaps = b3Body_OverlapShape(m_bodyId, origin, in proxy, b3DefaultQueryFilter(), m_transform);

            if (overlaps)
            {
                DrawSolidCapsule(T(origin, b3Quat_identity), capsule, MakeColor(b3_colorGreen));
            }
            else
            {
                DrawSolidCapsule(T(origin, b3Quat_identity), capsule, MakeColor(b3_colorGray));
            }
        }

        // Collide capsule
        {
            b3Pos origin = V3(-10.0f, 2.0f, -0.75f);
            b3Capsule capsule = new b3Capsule { center1 = V3(-0.25f, 0.0f, 0.0f), center2 = V3(0.25f, 1.0f, 0.0f), radius = 0.3f };
            b3BodyPlaneResult* bodyPlanes = stackalloc b3BodyPlaneResult[4];
            int count = b3Body_CollideMover(m_bodyId, bodyPlanes, 4, origin, in capsule, b3DefaultQueryFilter(), m_transform);
            DrawSolidCapsule(T(origin, b3Quat_identity), capsule, MakeColor(b3_colorPurple));

            for (int i = 0; i < count; ++i)
            {
                b3PlaneResult result = bodyPlanes[i].result;
                DrawPlane(result.plane.normal, b3ToPos(result.point), MakeColor(b3_colorOrange));
            }
        }
    }

    b3HullData* m_cylinder;
    b3BodyId m_bodyId;
    b3WorldTransform m_transform;

    b3Pos m_baseTranslation;
    b3Pos m_origin;
#pragma warning disable CS0414 // unused in the C sample too
    int m_baseX;
    int m_baseY;
#pragma warning restore CS0414
    bool m_tracking;
}

// This shows how to drive a kinematic body to reach a target
public unsafe class Kinematic : Sample
{
    public Kinematic(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 10.0f, V3(0.0f, 1.5f, 0.0f));
        }

        AddGroundBox(20.0f);

        m_amplitude = 2.0f;

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.position.x = 2.0f * m_amplitude;
            bodyDef.position.y = m_amplitude + 1.0f;

            m_bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.1f, 1.0f, 0.2f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_bodyId, in shapeDef, in box._base);
        }

        m_time = 0.0f;
    }

    public override void Step()
    {
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        if (m_context.pause && m_context.singleStep == 0)
        {
            timeStep = 0.0f;
        }

        float delay = 2.0f;

        if (timeStep > 0.0f && m_time > delay)
        {
            float t = m_time - delay;

            b3Pos point;
            point.x = 2.0f * m_amplitude * MathF.Cos(t);
            point.y = m_amplitude * (MathF.Sin(2.0f * t) + 1.0f) + 1.0f;
            point.z = 0.0f;
            b3Quat rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 2.0f * t);

            b3Vec3 axis = b3RotateVector(rotation, V3(0.0f, 1.0f, 0.0f));
            DrawLine(point - 0.5f * axis, point + 0.5f * axis, MakeColor(b3_colorPlum));
            DrawPoint(point, 10.0f, MakeColor(b3_colorPlum));

            b3Body_SetTargetTransform(m_bodyId, T(point, rotation), timeStep, true);
        }

        base.Step();

        m_time += timeStep;
    }

    b3BodyId m_bodyId;
    float m_amplitude;
    float m_time;
}

// A fully rotation locked body uses a zero inverse inertia tensor
public unsafe class FixedRotation : Sample
{
    public FixedRotation(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 10.0f, b3Pos_zero);
        }

        AddGroundBox(20.0f);

        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 0.0f), center2 = V3(0.0f, 1.0f, 0.0f), radius = 0.3f };
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 0.5f, 0.0f);

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.3f, 0.5f, 0.0f);
            bodyDef.type = b3_dynamicBody;
            bodyDef.gravityScale = 0.0f;
            bodyDef.enableSleep = false;
            bodyDef.fixedRotation = true;

            capsule.radius = 0.2f;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
        }
    }
}

// A spinning class ring flips its heavy gem from bottom to top, like this video:
// https://www.youtube.com/watch?v=_up0BiLCliA
// This is a fiddley test and requires careful tuning.
public unsafe class ClassRing : Sample
{
    public ClassRing(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(40.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(100.0f);

        const int n = 24;
        const float r = 1.0f;
        const float tubeRadius = 0.1f * r;
        const float axisRadius = r - tubeRadius;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, r, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 13.0f * B3_PI / 180.0f);
        bodyDef.allowFastRotation = true;
        bodyDef.enableContactRecycling = false;
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;

        // Band built from a loop of capsules.
        b3Vec3* vertices = stackalloc b3Vec3[n];
        float deltaAngle = 2.0f * B3_PI / n;
        b3CosSin cs = b3ComputeCosSin(deltaAngle);
        float x = axisRadius, y = 0.0f;
        for (int i = 0; i < n; ++i)
        {
            vertices[i] = V3(x, y, 0.0f);
            float x2 = cs.cosine * x - cs.sine * y;
            float y2 = cs.sine * x + cs.cosine * y;
            x = x2;
            y = y2;
        }

        for (int i = 0; i < n; ++i)
        {
            b3Capsule capsule = new b3Capsule { center1 = vertices[i], center2 = vertices[(i + 1) % n], radius = tubeRadius };
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
        }

        // Heavy gem provides the mass asymmetry that drives the inversion
        shapeDef.density = 2.0f;
        b3Sphere sphere = new b3Sphere { center = V3(0.0f, -0.65f * r, 0.0f), radius = 0.3f };
        b3CreateSphereShape(bodyId, in shapeDef, in sphere);

        b3Vec3 angularVelocity = b3RotateVector(bodyDef.rotation, V3(0.0f, 100.0f, 0.0f));
        b3Body_SetAngularVelocity(bodyId, angularVelocity);

        m_ringId = bodyId;
    }

    public override void Step()
    {
        // This needs a high simulation rate so that contact points keep up with the high speed rotation.
        float hertz = m_context.hertz;
        int subStepCount = m_context.subStepCount;

        // 960Hz simulation
        int multiplier = 16;
        m_context.hertz = multiplier * 60.0f;
        m_context.subStepCount = 8;

        // Multiple hidden steps to keep the render real-time.
        for (int i = 0; i < multiplier - 1; ++i)
        {
            b3World_Step(m_worldId, 1.0f / m_context.hertz, m_context.subStepCount);
        }

        base.Step();

        m_context.hertz = hertz;
        m_context.subStepCount = subStepCount;
    }

    b3BodyId m_ringId;
}

/*
mandude — 9:34 AM
I've run into a minor, and admittedly pretty niche, issue with kinematic bodies. Because box3d will skip mass computations on
kinematic bodies, the center of mass is never set. This means if the origin of a shape attached to the body isn't in the center of
the shape, and you add an angular velocity, the shape will rotate about whatever the shape's origin is. For a simple example, if
you have a cube as a mesh, with opposing corners at (0, 0, 0) and (1, 1, 1), rotation will happen about the corner of the cube.
It's possible to work around this by calling setMassData with zero mass, a custom center of mass, and an identity matrix for the
inertia tensor. That function tries to preserve momentum, so it can have unexpected effects on the velocity if the body is already
moving, so perhaps it would be useful to have a more direct way to specify a custom offset for the origin of a kinematic body?
 */
public unsafe class OffsetKinematic : Sample
{
    public OffsetKinematic(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 10.0f, V3(0.0f, 1.5f, 0.0f));
        }

        AddGroundBox(20.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "kinematic";
            bodyDef.type = b3_kinematicBody;
            bodyDef.position.y = 3.0f;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3Vec3 offset = V3(0.5f, 0.5f, 1.0f);
            b3BoxHull box = b3MakeTransformedBoxHull(0.5f, 0.5f, 1.0f, T(offset, b3Quat_identity));
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            b3MassData massData = b3Body_GetMassData(bodyId);
            massData.center = offset;
            b3Body_SetMassData(bodyId, massData);

            b3Vec3 angularVelocity = V3(1.0f, -1.0f, 2.0f);
            b3Body_SetAngularVelocity(bodyId, angularVelocity);
        }
    }
}

static class SampleBodiesRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Bodies", "Body Type", c => new BodyType(c));
        SampleRegistry.RegisterSample("Bodies", "Spinning Book", c => new SpinningBooks(c));
        SampleRegistry.RegisterSample("Bodies", "Gyroscopic Torque", c => new GyroscopicTorque(c));
        SampleRegistry.RegisterSample("Bodies", "Gyroscopic Precession", c => new GyroscopicPrecession(c));
        SampleRegistry.RegisterSample("Bodies", "Spinning Capsule", c => new SpinningCapsule(c));
        SampleRegistry.RegisterSample("Bodies", "Weeble", c => new Weeble(c));
        SampleRegistry.RegisterSample("Bodies", "Disable", c => new DisableBody(c));
        SampleRegistry.RegisterSample("Bodies", "Cast", c => new BodyCast(c));
        SampleRegistry.RegisterSample("Bodies", "Kinematic", c => new Kinematic(c));
        SampleRegistry.RegisterSample("Bodies", "Fixed Rotation", c => new FixedRotation(c));
        SampleRegistry.RegisterSample("Bodies", "Class Ring", c => new ClassRing(c));
        SampleRegistry.RegisterSample("Bodies", "Offset Kinematic", c => new OffsetKinematic(c));
    }
#pragma warning restore CA2255
}
