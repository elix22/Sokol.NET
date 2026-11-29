// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_ragdoll.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Ragdoll;

public unsafe class RagdollOnBox : Sample
{
    public RagdollOnBox(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, b3Pos_zero);
        }

        AddGroundBox(20.0f);

        m_jointFrictionTorque = 5.0f;
        m_jointHertz = 1.0f;
        m_jointDampingRatio = 0.7f;

        m_human = default;

        Spawn();
    }

    void Spawn()
    {
        CreateHuman(ref m_human, m_worldId, V3(0.0f, 2.0f, 0.0f), m_jointFrictionTorque, m_jointHertz, m_jointDampingRatio, 1,
                    null, false);
        // Human_ApplyRandomAngularImpulse( &m_human, 10.0f );
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Joint Friction", ref m_jointFrictionTorque, 0.0f, 20.0f, "%3.0f"))
        {
            Human_SetJointFrictionTorque(ref m_human, m_jointFrictionTorque);
        }

        if (UI.SliderFloat("Hertz", ref m_jointHertz, 0.0f, 20.0f, "%3.1f"))
        {
            Human_SetJointSpringHertz(ref m_human, m_jointHertz);
        }

        if (UI.SliderFloat("Damping", ref m_jointDampingRatio, 0.0f, 4.0f, "%3.1f"))
        {
            Human_SetJointDampingRatio(ref m_human, m_jointDampingRatio);
        }

        if (UI.Button("Respawn"))
        {
            DestroyHuman(ref m_human);
            Spawn();
        }
        UI.PopItemWidth();
        return true;
    }

    Human m_human;
    float m_jointFrictionTorque;
    float m_jointHertz;
    float m_jointDampingRatio;
}

public unsafe class RagdollOnMesh : Sample
{
    public RagdollOnMesh(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, b3Pos_zero);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            m_groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_groundMesh = b3CreateGridMesh(20, 20, 2.0f, 2, true);
            b3CreateMeshShape(m_groundId, in shapeDef, in *m_groundMesh, b3Vec3_one);
        }

        {
            b3Transform transform;
            transform.p = V3(0.0f, 5.0f, -20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, 5.0f, 0.1f, transform);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(0.0f, 5.0f, 20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, 5.0f, 0.1f, transform);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(-20.0f, 5.0f, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 20.0f, transform);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(20.0f, 5.0f, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 20.0f, transform);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_groundId, in shapeDef, in wallBox._base);
        }

        m_jointFrictionTorque = 5.0f;
        m_jointHertz = 2.0f;
        m_jointDampingRatio = 0.7f;

        m_human = default;

        Spawn();
    }

    public override void Dispose()
    {
        if (m_groundMesh != null)
        {
            b3DestroyMesh(m_groundMesh);
            m_groundMesh = null;
        }
        base.Dispose();
    }

    void Spawn()
    {
        CreateHuman(ref m_human, m_worldId, V3(0.0f, 1.0f, 0.0f), m_jointFrictionTorque, m_jointHertz, m_jointDampingRatio, 1,
                    null, false);
        // Human_AlignSpring( &m_human, m_worldId, m_groundId, 25.0f, 1.0f );
        //  Human_ApplyRandomAngularImpulse( &m_human, 10.0f );
        // b3Body_SetType( m_human.bones[bone_thigh_l].bodyId, b3_kinematicBody );
        // b3Body_SetType( m_human.bones[bone_thigh_r].bodyId, b3_kinematicBody );
        // b3Body_SetType( m_human.bones[bone_pelvis].bodyId, b3_kinematicBody );
        // Human_CreateMotorAnchors( &m_human, m_worldId );
        Human_CreateParallelAnchors(ref m_human, m_worldId);
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Joint Friction", ref m_jointFrictionTorque, 0.0f, 20.0f, "%3.0f"))
        {
            Human_SetJointFrictionTorque(ref m_human, m_jointFrictionTorque);
        }

        if (UI.SliderFloat("Hertz", ref m_jointHertz, 0.0f, 20.0f, "%3.1f"))
        {
            Human_SetJointSpringHertz(ref m_human, m_jointHertz);
        }

        if (UI.SliderFloat("Damping", ref m_jointDampingRatio, 0.0f, 4.0f, "%3.1f"))
        {
            Human_SetJointDampingRatio(ref m_human, m_jointDampingRatio);
        }

        if (UI.Button("Respawn"))
        {
            DestroyHuman(ref m_human);
            Spawn();
        }
        UI.PopItemWidth();
        return true;
    }

    b3MeshData* m_groundMesh;
    b3BodyId m_groundId;
    Human m_human;
    float m_jointFrictionTorque;
    float m_jointHertz;
    float m_jointDampingRatio;
}

public unsafe class RagdollPile : Sample
{
    public RagdollPile(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(180.0f, 30.0f, 20.0f, b3Pos_zero);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_groundMesh = b3CreateGridMesh(20, 20, 1.0f, 1, true);
        b3CreateMeshShape(groundId, in shapeDef, in *m_groundMesh, b3Vec3_one);

        g_randomSeed = 42;
        float a = 0.1f * m_count;
        b3Vec3 lower = V3(-a, -a, -a);
        b3Vec3 upper = V3(a, a, a);
        for (int i = 0; i < m_count; ++i)
        {
            b3Vec3 offset = RandomVec3(lower, upper);
            b3Pos position = V3(offset.x, 2.0f, offset.z);
            float torque = 10.0f;
            float hertz = 0.5f;
            float damping = 0.7f;
            int groupIndex = i;
            void* userData = null;
            bool colorize = false;
            CreateHuman(ref m_humans[i], m_worldId, position, torque, hertz, damping, groupIndex, userData, colorize);
        }
    }

    public override void Dispose()
    {
        if (m_groundMesh != null)
        {
            b3DestroyMesh(m_groundMesh);
            m_groundMesh = null;
        }
        base.Dispose();
    }

    public const int m_count = m_isDebug ? 8 : 20;
    b3MeshData* m_groundMesh;
    Human[] m_humans = new Human[m_count];
}

public unsafe class RagdollIncline : Sample
{
    public RagdollIncline(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-20.0f, 30.0f, 25.0f, b3Pos_zero);
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_groundMesh = b3CreateGridMesh(4, 4, 2.0f, 1, true);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-10.0f, 2.0f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, -0.2f * B3_PI);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateMeshShape(groundId, in shapeDef, in *m_groundMesh, b3Vec3_one);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 0.0f, 0.0f);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
            b3Vec3 scale = V3(4.0f, 4.0f, 4.0f);
            b3CreateMeshShape(groundId, in shapeDef, in *m_groundMesh, scale);
        }

        m_human = default;
        b3Pos position = V3(-12.0f, 6.0f, 0.0f);
        float torque = 10.0f;
        float hertz = 2.0f;
        float damping = 0.7f;
        int groupIndex = 1;
        void* userData = null;
        bool colorize = false;
        CreateHuman(ref m_human, m_worldId, position, torque, hertz, damping, groupIndex, userData, colorize);
        m_time = 0.0f;
        m_motorized = true;
    }

    public override void Dispose()
    {
        if (m_groundMesh != null)
        {
            b3DestroyMesh(m_groundMesh);
            m_groundMesh = null;
        }
        base.Dispose();
    }

    public override void Step()
    {
        if (m_time > 2.0f && m_motorized == true)
        {
            Human_SetJointFrictionTorque(ref m_human, 0.5f);
            Human_SetJointSpringHertz(ref m_human, 0.5f);
            m_motorized = false;
        }

        m_time += m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;

        base.Step();
    }

    b3MeshData* m_groundMesh;
    Human m_human;
    float m_time;
    bool m_motorized;
}

// The C file's RagdollPose sample sits inside #if 0 (it uses an older API), so it is not ported.

static class SampleRagdollRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Ragdoll", "Box", c => new RagdollOnBox(c));
        SampleRegistry.RegisterSample("Ragdoll", "Mesh", c => new RagdollOnMesh(c));
        SampleRegistry.RegisterSample("Ragdoll", "Pile", c => new RagdollPile(c));
        SampleRegistry.RegisterSample("Ragdoll", "Incline", c => new RagdollIncline(c));
    }
#pragma warning restore CA2255
}
