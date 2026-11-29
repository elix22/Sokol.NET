// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_world.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.World;

// Builds an identical box stack a long way from the origin to show off double precision world
// positions. With double precision on, a stack at 1e7 settles exactly like one at the origin and
// renders crisply because the debug draw origin tracks the content. A float build of the same
// sample keeps full speed but loses sub-meter resolution far out, so the stack snaps to a coarse
// grid and jitters. The settled height readout stays put at any offset in double, and drifts in float.
public unsafe class FarStack : Sample
{
    public const float m_maxOffset = 10000.0f;

    static readonly float[] s_presets = { 0.0f, 10.0f, 100.0f, 1000.0f, m_maxOffset };
    static readonly string[] s_labels = { "origin", "10km", "100km", "1000km", "10000km" };

    public FarStack(SampleContext context) : base(context)
    {
        // Double precision opens at the dramatic offset, float opens at the origin so it is usable
        // out of the box. Either way the slider sweeps the full range.
        m_offsetKilometers = b3IsDoublePrecision() ? m_maxOffset : 0.0f;
        m_columnCount = 6;

        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 8.0f, 16.0f, V3(0.0f, 2.0f, 0.0f));
        }

        BuildScene();
    }

    // Place the ground and stack at the current offset and aim the camera at them. The draw origin
    // rides the camera eye, so the float renderer works in a small relative frame near the content
    // no matter how large the offset.
    void BuildScene()
    {
        b3Pos basePos = V3(1000.0f * m_offsetKilometers, 0.0f, 0.0f);
        m_base = basePos;
        m_camera.m_pivot = b3OffsetPos(basePos, V3(0.0f, 2.0f, 0.0f));
        m_camera.UpdateTransform();

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "ground";
        bodyDef.position = b3OffsetPos(basePos, V3(0.0f, -1.0f, 0.0f));
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull groundHull = b3MakeBoxHull(12.0f, 1.0f, 12.0f);
        b3ShapeId groundShapeId = b3CreateHullShape(groundId, in shapeDef, in groundHull._base);
        SetGroundShape(groundShapeId);

        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        b3BodyDef boxDef = b3DefaultBodyDef();
        boxDef.type = b3_dynamicBody;
        b3ShapeDef boxShape = b3DefaultShapeDef();

        m_topBodyId = b3_nullBodyId;
        for (int i = 0; i < m_columnCount; ++i)
        {
            // A small alternating skew so a float build visibly drifts rather than balancing by luck.
            float skew = 0.02f * ((i & 1) != 0 ? 1.0f : -1.0f);
            boxDef.position = b3OffsetPos(basePos, V3(skew, 0.5f + 1.0f * i, 0.0f));
            b3BodyId body = b3CreateBody(m_worldId, in boxDef);
            b3CreateHullShape(body, in boxShape, in box._base);
            m_topBodyId = body;
        }
    }

    void Rebuild()
    {
        b3Capacity capacity = default;
        CreateWorld(&capacity);
        BuildScene();
    }

    public override bool DrawControls()
    {
        for (int i = 0; i < 5; ++i)
        {
            if (UI.Button(s_labels[i]))
            {
                m_offsetKilometers = s_presets[i];
                Rebuild();
            }
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        // Height of the top box above the ground, measured in the offset's own frame. This holds
        // steady at any offset under double precision and drifts once float runs out of resolution.
        b3Vec3 top = b3SubPos(b3Body_GetWorldCenter(m_topBodyId), m_base);

        DrawTextLine("double precision: %s", b3IsDoublePrecision() ? "ON" : "OFF");
        DrawTextLine("world offset: %.1f km", m_offsetKilometers);
        DrawTextLine("top box height above ground: %.4f m", top.y);
    }

    float m_offsetKilometers;
    int m_columnCount;
    b3BodyId m_topBodyId;
    b3Pos m_base; // world position of the offset content, the frame the height readout uses
}

// Motion lock joints on bodies far from the static ground body's center. The ground sits at the world
// origin and the locks sit at the offset, so each joint spans the whole distance. The joint keeps the anchor
// separation in double precision and the error readout stays at solver noise at any offset. Subtracting the
// two body centers in float instead lets gravity sag the bodies by up to half a float step of the offset,
// about half a meter at 10000 km.
public unsafe class FarMotionLock : Sample
{
    public const float m_maxOffset = 10000.0f;
    public const int e_count = 4;

    static readonly float[] s_presets = { 0.0f, 10.0f, 1000.0f, m_maxOffset };
    static readonly string[] s_labels = { "origin", "10km", "1000km", "10000km" };
    static readonly string[] s_names = { "line", "plane", "point at corner", "planar" };

    struct Preset
    {
        public bool x, y, z, rotation;
        public b3Vec3 localAnchor;

        public Preset(bool x, bool y, bool z, bool rotation, b3Vec3 localAnchor)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.rotation = rotation;
            this.localAnchor = localAnchor;
        }
    }

    public FarMotionLock(SampleContext context) : base(context)
    {
        m_offsetKilometers = b3IsDoublePrecision() ? m_maxOffset : 0.0f;

        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 20.0f, 30.0f, V3(0.0f, 0.0f, 0.0f));
        }

        BuildScene();
    }

    void BuildScene()
    {
        // Every coordinate is an integer number of meters so the ground's float anchors are exact at 1e7
        float offset = 1000.0f * m_offsetKilometers;
        b3Pos basePos = V3(offset, offset, offset);
        m_camera.m_pivot = b3OffsetPos(basePos, V3(0.0f, -2.0f, 0.0f));
        m_camera.UpdateTransform();

        b3BodyDef groundDef = b3DefaultBodyDef();
        groundDef.name = "ground";
        b3BodyId groundId = b3CreateBody(m_worldId, in groundDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.enableSleep = false;

        Preset* presets = stackalloc Preset[e_count];
        presets[0] = new Preset(true, true, false, false, V3(0.0f, 0.0f, 0.0f));
        presets[1] = new Preset(false, true, false, false, V3(0.0f, 0.0f, 0.0f));
        presets[2] = new Preset(true, true, true, false, V3(0.5f, 0.5f, 0.5f));
        presets[3] = new Preset(false, false, true, true, V3(0.0f, 0.0f, 0.0f));

        for (int i = 0; i < e_count; ++i)
        {
            b3Pos anchor = b3OffsetPos(basePos, V3(-6.0f + 4.0f * i, 0.0f, 0.0f));
            bodyDef.position = b3OffsetPos(anchor, b3Neg(presets[i].localAnchor));
            m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[i], in shapeDef, in box._base);

            b3MotionLockJointDef jointDef = b3DefaultMotionLockJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = m_bodyIds[i];
            jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, anchor);
            jointDef._base.localFrameB.p = presets[i].localAnchor;
            jointDef.lockLinearX = presets[i].x;
            jointDef.lockLinearY = presets[i].y;
            jointDef.lockLinearZ = presets[i].z;
            jointDef.lockAngularXY = presets[i].rotation;
            m_jointIds[i] = b3CreateMotionLockJoint(m_worldId, in jointDef);

            m_maxSeparation[i] = 0.0f;
        }

        m_stepIndex = 0;
    }

    void Rebuild()
    {
        b3Capacity capacity = default;
        CreateWorld(&capacity);
        BuildScene();
    }

    public override bool DrawControls()
    {
        for (int i = 0; i < 4; ++i)
        {
            if (UI.Button(s_labels[i]))
            {
                m_offsetKilometers = s_presets[i];
                Rebuild();
            }
        }

        return true;
    }

    public override void Step()
    {
        if (m_context.pause == false || m_context.singleStep > 0)
        {
            // Bounded back and forth push along the free axes
            float push = 2.0f * MathF.Cos(m_stepIndex / 60.0f);
            for (int i = 0; i < e_count; ++i)
            {
                b3Body_ApplyForceToCenter(m_bodyIds[i], V3(push, 0.0f, -push), true);
            }
            m_stepIndex += 1;
        }

        base.Step();

        for (int i = 0; i < e_count; ++i)
        {
            m_maxSeparation[i] = b3MaxFloat(m_maxSeparation[i], b3Joint_GetLinearSeparation(m_jointIds[i]));
        }
    }

    public override void Render()
    {
        base.Render();

        DrawTextLine("double precision: %s", b3IsDoublePrecision() ? "ON" : "OFF");
        DrawTextLine("locks %.0f km from the ground body center", m_offsetKilometers);

        for (int i = 0; i < e_count; ++i)
        {
            DrawTextLine("%s: max lock error %.4f mm", s_names[i], 1000.0f * m_maxSeparation[i]);
        }
    }

    float m_offsetKilometers;
    int m_stepIndex;
    b3BodyId[] m_bodyIds = new b3BodyId[e_count];
    b3JointId[] m_jointIds = new b3JointId[e_count];
    float[] m_maxSeparation = new float[e_count];
}

public unsafe class FarPyramid : Sample
{
    public const float m_offsetKilometers = 10000.0f;

    public FarPyramid(SampleContext context) : base(context)
    {
        b3Pos basePos = V3(1000.0f * m_offsetKilometers, 0.0f, 0.0f);

        if (context.restart == false)
        {
            m_camera.SetView(40.0f, -10.0f, 60.0f, b3OffsetPos(basePos, V3(0.0f, 20.0f, 0.0f)));
        }

        int baseCount = 40;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = b3OffsetPos(basePos, V3(0.0f, -1.0f, 0.0f));
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull groundHull = b3MakeBoxHull(400.0f, 1.0f, 400.0f);
        b3ShapeId groundShapeId = b3CreateHullShape(groundId, in shapeDef, in groundHull._base);
        SetGroundShape(groundShapeId);

        float h = 0.5f;
        float shift = h;
        b3BoxHull box = b3MakeBoxHull(h, h, h);
        shapeDef.density = 100.0f;
        bodyDef.type = b3_dynamicBody;
        for (int i = 0; i < baseCount; ++i)
        {
            float y = (2.0f * i + 1.0f) * shift;
            for (int j = i; j < baseCount; ++j)
            {
                float x = (i + 1.0f) * shift + 2.0f * (j - i) * shift - h * baseCount;
                bodyDef.position = b3OffsetPos(basePos, V3(x, y, 0.0f));
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
        }
    }

    public override void Step()
    {
        base.Step();

        DrawTextLine("double precision: %s", b3IsDoublePrecision() ? "ON" : "OFF");
        DrawTextLine("pyramid built %.0f km from the world origin", m_offsetKilometers);
    }
}

public unsafe class FarRagdolls : Sample
{
    public const int m_count = 20;
    public const float m_offsetKilometers = 1000.0f;

    public FarRagdolls(SampleContext context) : base(context)
    {
        b3Pos basePos = V3(1000.0f * m_offsetKilometers, 0.0f, 0.0f);

        if (context.restart == false)
        {
            m_camera.SetView(180.0f, 30.0f, 20.0f, basePos);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = b3OffsetPos(basePos, V3(0.0f, -1.0f, 0.0f));
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_groundMesh = b3CreateGridMesh(20, 20, 1.0f, 1, true);
        b3CreateMeshShape(groundId, in shapeDef, in *m_groundMesh, b3Vec3_one);

        for (int i = 0; i < m_count; ++i)
        {
            b3Vec3 offset = V3(
                0.15f * (i - 0.5f * m_count),
                2.0f + 0.25f * i,
                0.15f * (0.5f * m_count - i));
            b3Pos position = b3OffsetPos(basePos, offset);
            float torque = 10.0f;
            float hertz = 0.5f;
            float damping = 0.7f;
            CreateHuman(ref m_humans[i], m_worldId, position, torque, hertz, damping, i, null, false);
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

    public override void Step()
    {
        base.Step();

        DrawTextLine("double precision: %s", b3IsDoublePrecision() ? "ON" : "OFF");
        DrawTextLine("%d ragdolls piled %.0f km from the world origin", m_count, m_offsetKilometers);
    }

    b3MeshData* m_groundMesh;
    Human[] m_humans = new Human[m_count];
}

// The Mesh Drop unit test, run 1000 km out in both x and z. A field of thin boxes rains onto a
// wave mesh and must come to rest. Continuous collision and the contact solver work in delta
// space, so the pile settles far from the origin exactly as it does at the origin. Past 300 steps
// any body still moving trips the failure readout, the same check the unit test uses.
public unsafe class FarMeshDrop : Sample
{
    public const float m_offsetKilometers = 1000.0f;

    public FarMeshDrop(SampleContext context) : base(context)
    {
        b3Pos basePos = V3(1000.0f * m_offsetKilometers, 0.0f, 1000.0f * m_offsetKilometers);

        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 20.0f, basePos);
            GetGuiDraw()->forceScale = 0.1f;
        }

        m_data = CreateMeshDrop(m_worldId, basePos);
        m_failed = false;
    }

    public override void Dispose()
    {
        DestroyMeshDrop(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        // Once the pile should have settled, any remaining body motion means it did not come to
        // rest far from the origin.
        if (m_failed == false && m_stepCount >= 300)
        {
            b3BodyEvents bodyEvents = b3World_GetBodyEvents(m_worldId);
            if (bodyEvents.moveCount > 0)
            {
                m_failed = true;
            }
        }

        DrawTextLine("double precision: %s", b3IsDoublePrecision() ? "ON" : "OFF");
        DrawTextLine("mesh drop running %.0f km from the world origin", m_offsetKilometers);
        if (m_failed)
        {
            DrawTextLine("failed!");
        }
    }

    MeshDropData m_data;
    bool m_failed;
}

static class SampleWorldRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("World", "Far Stack", c => new FarStack(c));
        SampleRegistry.RegisterSample("World", "Far Motion Lock", c => new FarMotionLock(c));
        SampleRegistry.RegisterSample("World", "Far Pyramid", c => new FarPyramid(c));
        SampleRegistry.RegisterSample("World", "Far Ragdolls", c => new FarRagdolls(c));
        SampleRegistry.RegisterSample("World", "Far Mesh Drop", c => new FarMeshDrop(c));
    }
#pragma warning restore CA2255
}
