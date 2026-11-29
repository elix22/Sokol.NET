// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_restitution.cpp
using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Restitution;

// Restitution is approximate since Box3D uses speculative collision
public unsafe class VaryingRestitution : Sample
{
    public enum ShapeType
    {
        e_sphereShape = 0,
        e_boxShape
    }

    public VaryingRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 25.0f, 85.0f, V3(0.0f, 20.0f, 0.0f));
        }

        AddGroundBox(50.0f);

        m_shapeType = ShapeType.e_sphereShape;

        CreateBodies();
    }

    void CreateBodies()
    {
        for (int i = 0; i < m_count; ++i)
        {
            if (B3_IS_NON_NULL(m_bodyIds[i]))
            {
                b3DestroyBody(m_bodyIds[i]);
                m_bodyIds[i] = b3_nullBodyId;
            }
        }

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        b3BoxHull box = b3MakeCubeHull(0.5f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;
        shapeDef.baseMaterial.restitution = 0.0f;
        shapeDef.baseMaterial.friction = 0.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        float dr = 1.0f / (m_count > 1 ? m_count - 1 : 1);
        float x = -1.0f * (m_count - 1);
        float dx = 2.0f;

        for (int i = 0; i < m_count; ++i)
        {
            bodyDef.name = CFormat.Format("%.2f", shapeDef.baseMaterial.restitution);
            bodyDef.position = V3(x, 40.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            m_bodyIds[i] = bodyId;

            if (m_shapeType == ShapeType.e_sphereShape)
            {
                b3CreateSphereShape(bodyId, in shapeDef, in sphere);
            }
            else
            {
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }

            shapeDef.baseMaterial.restitution += dr;
            x += dx;
        }
    }

    static readonly string[] s_shapeTypes = { "Sphere", "Box" };

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        bool changed = false;

        int shapeType = (int)m_shapeType;
        changed = changed || UI.Combo("Shape", ref shapeType, s_shapeTypes);
        m_shapeType = (ShapeType)shapeType;

        UI.PopItemWidth();

        // C: changed = changed || ImGui::Button( "Reset" ). The button is drawn every frame here so the
        // retained Sokol.GUI facade keeps its slot when the combo changed.
        bool reset = UI.Button("Reset");
        changed = changed || reset;

        if (changed)
        {
            CreateBodies();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        float h = 1.0f * m_count;
        DrawLine(V3(-h, 40.5f, 0.0f), V3(h, 40.5f, 0.0f), MakeColor(b3_colorRed));
    }

    const int m_count = 40;

    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_count];
    ShapeType m_shapeType;
}

// Tests how a single bouncing box behaves.
public unsafe class SingleBoxRestitution : Sample
{
    public SingleBoxRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 16.0f, V3(0.0f, 3.0f, 0.0f));
        }

        AddGroundBox(4.0f);

        m_height = 5.0f;
        m_maxY = 5.0f;

        b3BoxHull box = b3MakeCubeHull(0.5f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;
        shapeDef.baseMaterial.restitution = 1.0f;
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.enableHitEvents = true;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, m_height, 0.0f);
        bodyDef.safetyFactor = 0.01f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        fixed (b3BodyId* bodyIdPtr = &m_bodyId)
        {
            m_startEnergy = MeasureEnergy(m_worldId, bodyIdPtr, 1).Total();
        }
        m_peakEnergy = m_startEnergy;
    }

    public override void Step()
    {
        base.Step();

        DrawLine(V3(-4.0f, m_height + 0.5f, 0.0f), V3(4.0f, m_height + 0.5f, 0.0f), MakeColor(b3_colorRed));

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);

        b3Pos p = b3Body_GetPosition(m_bodyId);
        if (events.hitCount == 1)
        {
            m_maxY = (float)p.y;
        }
        else
        {
            m_maxY = b3MaxFloat(m_maxY, (float)p.y);
        }

        DrawTextLine("maxY = %.2f", m_maxY);

        MechanicalEnergy energy;
        fixed (b3BodyId* bodyIdPtr = &m_bodyId)
        {
            energy = MeasureEnergy(m_worldId, bodyIdPtr, 1);
        }
        float total = energy.Total();
        m_peakEnergy = b3MaxFloat(m_peakEnergy, total);

        float scale = m_startEnergy != 0.0f ? 100.0f / m_startEnergy : 0.0f;
        DrawTextLine("kinetic   = %.3f J linear + %.3f J angular", energy.linear, energy.angular);
        DrawTextLine("potential = %.3f J", energy.potential);
        DrawTextLine("total     = %.3f J (%.2f%% of start, peak %.2f%%)", total, scale * total, scale * m_peakEnergy);
    }

    b3BodyId m_bodyId;
    float m_maxY;
    float m_startEnergy = 0.0f;
    float m_peakEnergy = 0.0f;
    float m_height;
}

public unsafe class SingleSphereRestitution : Sample
{
    public SingleSphereRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 24.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(4.0f);

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;
        shapeDef.baseMaterial.restitution = 1.0f;
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.enableHitEvents = true;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 10.0f, 0.0f);
        bodyDef.safetyFactor = 0.01f;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateSphereShape(m_bodyId, in shapeDef, in sphere);

        m_maxY = (float)bodyDef.position.y;

        fixed (b3BodyId* bodyIdPtr = &m_bodyId)
        {
            m_startEnergy = MeasureEnergy(m_worldId, bodyIdPtr, 1).Total();
        }
        m_peakEnergy = m_startEnergy;
    }

    public override void Step()
    {
        base.Step();

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);

        b3Pos p = b3Body_GetPosition(m_bodyId);
        if (events.hitCount == 1)
        {
            m_maxY = (float)p.y;
        }
        else
        {
            m_maxY = b3MaxFloat(m_maxY, (float)p.y);
        }

        DrawLine(V3(-4.0f, 10.5f, 0.0f), V3(4.0f, 10.5f, 0.0f), MakeColor(b3_colorRed));

        DrawTextLine("maxY = %.2f", m_maxY);

        MechanicalEnergy energy;
        fixed (b3BodyId* bodyIdPtr = &m_bodyId)
        {
            energy = MeasureEnergy(m_worldId, bodyIdPtr, 1);
        }
        float total = energy.Total();
        m_peakEnergy = b3MaxFloat(m_peakEnergy, total);

        float scale = m_startEnergy != 0.0f ? 100.0f / m_startEnergy : 0.0f;
        DrawTextLine("kinetic   = %.3f J linear + %.3f J angular", energy.linear, energy.angular);
        DrawTextLine("potential = %.3f J", energy.potential);
        DrawTextLine("total     = %.3f J (%.2f%% of start, peak %.2f%%)", total, scale * total, scale * m_peakEnergy);
    }

    b3BodyId m_bodyId;
    float m_maxY;
    float m_startEnergy = 0.0f;
    float m_peakEnergy = 0.0f;
}

// Similar to the MeasureSupportedBounce unit test
public unsafe class SphereStackRestitution : Sample
{
    const float m_impactSpeed = 5.0f;
    const int m_maxStackCount = 3;

    public SphereStackRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 12.0f, V3(0.0f, 2.5f, 0.0f));
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = 0.0f;
        b3BoxHull box = b3MakeBoxHull(40.0f, 1.0f, 40.0f);
        b3ShapeId groundShapeId = b3CreateHullShape(groundId, in shapeDef, in box._base);
        SetGroundShape(groundShapeId);

        CreateScene();
    }

    b3BodyId CreateBall(float y, float velocityY, float restitution, bool hitEvents)
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, y, 0.0f);
        bodyDef.linearVelocity = V3(0.0f, velocityY, 0.0f);
        bodyDef.enableSleep = false;
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = restitution;
        shapeDef.enableHitEvents = hitEvents;
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        b3CreateSphereShape(bodyId, in shapeDef, in sphere);

        return bodyId;
    }

    void CreateScene()
    {
        for (int i = 0; i < m_bodyCount; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
        }
        m_bodyCount = 0;

        if (m_gravity)
        {
            b3World_SetGravity(m_worldId, V3(0.0f, -10.0f, 0.0f));
        }
        else
        {
            b3World_SetGravity(m_worldId, b3Vec3_zero);
        }

        for (int i = 0; i < m_stackCount; ++i)
        {
            m_bodyIds[m_bodyCount] = CreateBall(0.5f + 1.0f * i, 0.0f, 0.0f, false);
            m_bodyCount += 1;
        }

        // Start half a step of travel above contact so the impact lands mid step, matching the test
        m_startHeight = 0.5f + 1.0f * m_stackCount + 0.5f * m_impactSpeed * (1.0f / 60.0f);

        m_impactorId = CreateBall(m_startHeight, -m_impactSpeed, m_restitution, true);
        m_bodyIds[m_bodyCount] = m_impactorId;
        m_bodyCount += 1;

        m_startEnergy = MeasureEnergy(m_worldId, m_bodyIds, m_bodyCount).Total();
        m_peakEnergy = m_startEnergy;

        m_coefficient = 0.0f;
        m_latched = false;
        m_hit = false;
    }

    public override bool DrawControls()
    {
        bool rebuild = false;

        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Restitution", ref m_restitution, 0.0f, 1.0f, "%.2f"))
        {
            rebuild = true;
        }

        if (UI.SliderInt("Stack", ref m_stackCount, 0, m_maxStackCount))
        {
            rebuild = true;
        }

        UI.PopItemWidth();

        if (UI.Checkbox("Gravity", ref m_gravity))
        {
            rebuild = true;
        }

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);
        if (events.hitCount > 0)
        {
            m_hit = true;
        }

        float vy = b3Body_GetLinearVelocity(m_impactorId).y;

        // The rebound only means something once the impact has happened and the impactor is leaving
        if (m_latched == false && m_hit && vy > 0.0f)
        {
            m_coefficient = vy / m_impactSpeed;
            m_latched = true;
        }

        float supportSpeed = 0.0f;
        for (int i = 0; i < m_stackCount; ++i)
        {
            supportSpeed = b3MaxFloat(supportSpeed, b3Length(b3Body_GetLinearVelocity(m_bodyIds[i])));
        }

        DrawLine(V3(-2.0f, m_startHeight, 0.0f), V3(2.0f, m_startHeight, 0.0f), MakeColor(b3_colorRed));

        MechanicalEnergy energy = MeasureEnergy(m_worldId, m_bodyIds, m_bodyCount);
        float total = energy.Total();
        m_peakEnergy = b3MaxFloat(m_peakEnergy, total);

        DrawTextLine("impactor vy = %.3f m/s", vy);

        DrawTextLine("coefficient = %.4f live (target %.2f)", vy / m_impactSpeed, m_restitution);

        if (m_latched)
        {
            DrawTextLine("coefficient = %.4f at first rebound", m_coefficient);
        }

        DrawTextLine("support speed = %.4f m/s", supportSpeed);

        float scale = m_startEnergy != 0.0f ? 100.0f / m_startEnergy : 0.0f;
        DrawTextLine("kinetic   = %.3f J linear + %.3f J angular", energy.linear, energy.angular);
        DrawTextLine("potential = %.3f J", energy.potential);
        DrawTextLine("total     = %.3f J (%.2f%% of start, peak %.2f%%)", total, scale * total, scale * m_peakEnergy);
    }

    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_maxStackCount + 1];
    b3BodyId m_impactorId = b3_nullBodyId;
    int m_bodyCount = 0;
    int m_stackCount = 2;
    float m_restitution = 1.0f;
    float m_startHeight = 0.0f;
    float m_coefficient = 0.0f;
    float m_startEnergy = 0.0f;
    float m_peakEnergy = 0.0f;
    bool m_gravity = false;
    bool m_latched = false;
    bool m_hit = false;
}

public unsafe class RestitutionPropagation : Sample
{
    const int m_columnCount = 3;
    const float m_dropHeight = 5.0f;

    public RestitutionPropagation(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 10.0f, 24.0f, V3(0.0f, 4.0f, 0.0f));
        }

        AddGroundBox(40.0f);

        CreateScene();
    }

    void CreateScene()
    {
        for (int i = 0; i < m_bodyCount; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
        }
        m_bodyCount = 0;
        m_crateCount = 0;
        m_kick = 0.0f;

        b3BoxHull box = b3MakeCubeHull(0.5f);
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };

        for (int column = 0; column < m_columnCount; ++column)
        {
            float x = 4.0f * (column - 1);

            for (int k = 0; k < column; ++k)
            {
                b3BodyDef crateDef = b3DefaultBodyDef();
                crateDef.type = b3_dynamicBody;
                crateDef.position = V3(x, 0.5f + 1.0f * k, 0.0f);
                crateDef.enableSleep = false;
                b3BodyId crateId = b3CreateBody(m_worldId, in crateDef);

                b3ShapeDef crateShapeDef = b3DefaultShapeDef();
                b3CreateHullShape(crateId, in crateShapeDef, in box._base);

                m_bodyIds[m_bodyCount++] = crateId;
                m_crateIds[m_crateCount++] = crateId;
            }

            m_restHeight[column] = 0.5f + 1.0f * column;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(x, m_restHeight[column] + m_dropHeight, 0.0f);
            bodyDef.enableSleep = false;
            b3BodyId ballId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.restitution = m_restitution;
            b3CreateSphereShape(ballId, in shapeDef, in sphere);

            m_bodyIds[m_bodyCount++] = ballId;
            m_ballIds[column] = ballId;
            m_apex[column] = 0.0f;
            m_rebounding[column] = false;
            m_done[column] = false;
        }
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());
        bool rebuild = UI.SliderFloat("Restitution", ref m_restitution, 0.0f, 1.0f, "%.2f");
        UI.PopItemWidth();

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            CreateScene();
        }

        return true;
    }

    static readonly string[] labels = { "ground", "one crate", "two crates" };

    public override void Step()
    {
        base.Step();

        for (int column = 0; column < m_columnCount; ++column)
        {
            b3Vec3 v = b3Body_GetLinearVelocity(m_ballIds[column]);
            float height = (float)b3Body_GetPosition(m_ballIds[column]).y - m_restHeight[column];

            // The ball starts at rest and falls, so upward velocity means it bounced
            if (m_rebounding[column] == false && v.y > 0.0f)
            {
                m_rebounding[column] = true;
            }

            if (m_rebounding[column] && m_done[column] == false)
            {
                m_apex[column] = b3MaxFloat(m_apex[column], height);
                if (v.y < 0.0f)
                {
                    m_done[column] = true;
                }
            }

            float x = 4.0f * (column - 1);
            float dropY = m_restHeight[column] + m_dropHeight;
            DrawLine(V3(x - 1.0f, dropY, 0.0f), V3(x + 1.0f, dropY, 0.0f), MakeColor(b3_colorRed));
            if (m_apex[column] > 0.0f)
            {
                float apexY = m_restHeight[column] + m_apex[column];
                DrawLine(V3(x - 1.0f, apexY, 0.0f), V3(x + 1.0f, apexY, 0.0f), MakeColor(b3_colorGreen));
            }

            DrawTextLine("%s: apex %.2f m (%.0f%% of drop)", labels[column], m_apex[column],
                         100.0f * m_apex[column] / m_dropHeight);
        }

        for (int i = 0; i < m_crateCount; ++i)
        {
            m_kick = b3MaxFloat(m_kick, b3Length(b3Body_GetLinearVelocity(m_crateIds[i])));
        }

        DrawTextLine("peak crate speed %.2f m/s", m_kick);
    }

    readonly b3BodyId[] m_bodyIds = new b3BodyId[2 * m_columnCount];
    readonly b3BodyId[] m_ballIds = new b3BodyId[m_columnCount];
    readonly b3BodyId[] m_crateIds = new b3BodyId[m_columnCount];
    readonly float[] m_restHeight = new float[m_columnCount];
    readonly float[] m_apex = new float[m_columnCount];
    readonly bool[] m_rebounding = new bool[m_columnCount];
    readonly bool[] m_done = new bool[m_columnCount];
    int m_bodyCount = 0;
    int m_crateCount = 0;
    float m_restitution = 0.9f;
    float m_kick = 0.0f;
}

// Similar to the MeasureFlatBounce and SpinTest unit tests
public unsafe class BoxRestitution : Sample
{
    const float m_impactSpeed = 5.0f;

    public BoxRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 14.0f, V3(0.0f, 3.0f, 0.0f));
        }

        // Gravity would bias the measured coefficient
        b3World_SetGravity(m_worldId, b3Vec3_zero);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = 0.0f;
        b3BoxHull box = b3MakeBoxHull(40.0f, 1.0f, 40.0f);
        b3ShapeId groundShapeId = b3CreateHullShape(groundId, in shapeDef, in box._base);
        SetGroundShape(groundShapeId);

        CreateScene();
    }

    void CreateScene()
    {
        if (B3_IS_NON_NULL(m_boxId))
        {
            b3DestroyBody(m_boxId);
        }

        // Start half a step of travel above contact so the impact lands mid step, matching the test
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 0.25f + 0.5f * m_impactSpeed * (1.0f / 60.0f), 0.0f);
        bodyDef.linearVelocity = V3(0.0f, -m_impactSpeed, 0.0f);
        bodyDef.angularVelocity = V3(0.0f, 0.0f, m_spin);
        bodyDef.enableSleep = false;
        m_boxId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = m_restitution;
        shapeDef.enableHitEvents = true;
        b3BoxHull box = b3MakeBoxHull(1.0f, 0.25f, 1.0f);
        b3CreateHullShape(m_boxId, in shapeDef, in box._base);

        fixed (b3BodyId* boxIdPtr = &m_boxId)
        {
            m_startEnergy = MeasureEnergy(m_worldId, boxIdPtr, 1).Total();
        }
        m_peakEnergy = m_startEnergy;

        m_coefficient = 0.0f;
        m_latched = false;
        m_hit = false;
    }

    public override bool DrawControls()
    {
        bool rebuild = false;

        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Restitution", ref m_restitution, 0.0f, 1.0f, "%.2f"))
        {
            rebuild = true;
        }

        if (UI.SliderFloat("Spin", ref m_spin, 0.0f, 2.0f, "%.2f"))
        {
            rebuild = true;
        }

        UI.PopItemWidth();

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);
        if (events.hitCount > 0)
        {
            m_hit = true;
        }

        float vy = b3Body_GetLinearVelocity(m_boxId).y;
        b3Vec3 w = b3Body_GetAngularVelocity(m_boxId);

        if (m_latched == false && m_hit && vy > 0.0f)
        {
            m_coefficient = vy / m_impactSpeed;
            m_latched = true;
        }

        Vec4 yellow = MakeColor(b3_colorYellow);
        DrawPoint(b3Body_GetWorldPoint(m_boxId, V3(-1.0f, -0.25f, -1.0f)), 8.0f, yellow);
        DrawPoint(b3Body_GetWorldPoint(m_boxId, V3(1.0f, -0.25f, -1.0f)), 8.0f, yellow);
        DrawPoint(b3Body_GetWorldPoint(m_boxId, V3(-1.0f, -0.25f, 1.0f)), 8.0f, yellow);
        DrawPoint(b3Body_GetWorldPoint(m_boxId, V3(1.0f, -0.25f, 1.0f)), 8.0f, yellow);

        MechanicalEnergy energy;
        fixed (b3BodyId* boxIdPtr = &m_boxId)
        {
            energy = MeasureEnergy(m_worldId, boxIdPtr, 1);
        }
        float total = energy.Total();
        m_peakEnergy = b3MaxFloat(m_peakEnergy, total);

        DrawTextLine("vy = %.3f m/s", vy);

        DrawTextLine("coefficient = %.4f live (target %.2f)", vy / m_impactSpeed, m_restitution);

        if (m_latched)
        {
            DrawTextLine("coefficient = %.4f at first rebound", m_coefficient);
        }

        // The spin is about z, so any x or y component is residual from the sequential point solve
        DrawTextLine("spin in = %.2f, spin out = %.4f (ideal %.2f at e = 1)", m_spin, w.z, -m_spin);
        DrawTextLine("off axis spin = %.4f rad/s", MathF.Sqrt(w.x * w.x + w.y * w.y));

        float scale = m_startEnergy != 0.0f ? 100.0f / m_startEnergy : 0.0f;
        DrawTextLine("kinetic   = %.3f J linear + %.3f J angular", energy.linear, energy.angular);
        DrawTextLine("potential = %.3f J", energy.potential);
        DrawTextLine("total     = %.3f J (%.2f%% of start, peak %.2f%%)", total, scale * total, scale * m_peakEnergy);
    }

    b3BodyId m_boxId = b3_nullBodyId;
    float m_restitution = 0.9f;
    float m_spin = 0.0f;
    float m_coefficient = 0.0f;
    float m_startEnergy = 0.0f;
    float m_peakEnergy = 0.0f;
    bool m_latched = false;
    bool m_hit = false;
}

public unsafe class RotatedBoxRestitution : Sample
{
    const int m_count = 12;
    const float m_dropHeight = 10.0f;

    public RotatedBoxRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 36.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(2.0f * m_count + 1.0f);

        CreateScene();
    }

    void CreateScene()
    {
        for (int i = 0; i < m_count; ++i)
        {
            if (B3_IS_NON_NULL(m_bodyIds[i]))
            {
                b3DestroyBody(m_bodyIds[i]);
                m_bodyIds[i] = b3_nullBodyId;
            }
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.safetyFactor = m_safetyFactor;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = m_friction;
        shapeDef.baseMaterial.restitution = m_restitution;

        // Boxes in a negative group never collide with each other
        shapeDef.filter.groupIndex = -1;

        b3BoxHull box = b3MakeCubeHull(0.5f);

        // A cube repeats every quarter turn
        float dq = 0.5f * B3_PI / m_count;
        float x = -1.0f * (m_count - 1);

        for (int i = 0; i < m_count; ++i)
        {
            bodyDef.position = V3(x, m_dropHeight, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, i * dq);
            m_bodyIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(m_bodyIds[i], in shapeDef, in box._base);

            fixed (b3BodyId* bodyIdPtr = &m_bodyIds[i])
            {
                m_startEnergy[i] = MeasureEnergy(m_worldId, bodyIdPtr, 1).Total();
            }

            x += 2.0f;
        }
    }

    public override bool DrawControls()
    {
        bool rebuild = false;

        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Restitution", ref m_restitution, 0.0f, 1.0f, "%.1f"))
        {
            rebuild = true;
        }

        if (UI.SliderFloat("Friction", ref m_friction, 0.0f, 1.0f, "%.1f"))
        {
            rebuild = true;
        }

        if (UI.SliderFloat("Safety Factor", ref m_safetyFactor, 0.01f, 0.5f, "%.2f"))
        {
            rebuild = true;
        }

        UI.PopItemWidth();

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        float h = 1.0f * m_count;
        DrawLine(V3(-h, m_dropHeight + 0.5f, 0.0f), V3(h, m_dropHeight + 0.5f, 0.0f), MakeColor(b3_colorRed));

        float minPercent = 0.0f;
        float maxPercent = 0.0f;
        float x = -1.0f * (m_count - 1);
        Vec4 white = MakeColor(b3_colorWhite);

        for (int i = 0; i < m_count; ++i)
        {
            float total;
            fixed (b3BodyId* bodyIdPtr = &m_bodyIds[i])
            {
                total = MeasureEnergy(m_worldId, bodyIdPtr, 1).Total();
            }

            float percent = m_startEnergy[i] != 0.0f ? 100.0f * total / m_startEnergy[i] : 0.0f;
            minPercent = i == 0 ? percent : b3MinFloat(minPercent, percent);
            maxPercent = i == 0 ? percent : b3MaxFloat(maxPercent, percent);

            DrawString3D(V3(x - 0.5f, m_dropHeight + 1.5f, 0.0f), white, CFormat.Format("%.1f%%", percent));
            x += 2.0f;
        }

        DrawTextLine("energy: min %.2f%%, max %.2f%% of start", minPercent, maxPercent);
    }

    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_count];
    readonly float[] m_startEnergy = new float[m_count];
    float m_restitution = 0.9f;
    float m_friction = 0.0f;
    float m_safetyFactor = 0.5f;
}

// Based on https://github.com/erincatto/box2d/discussions/957
public unsafe class TwoBoxRestitution : Sample
{
    public TwoBoxRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 14.0f, V3(0.0f, 3.0f, 0.0f));
        }

        AddGroundBox(10.0f);

        b3BoxHull box = b3MakeCubeHull(0.5f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.restitution = 0.9f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        bodyDef.position.y = 0.5f;
        m_bodyIds[0] = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(m_bodyIds[0], in shapeDef, in box._base);

        bodyDef.position.x += 0.1f;
        bodyDef.position.y = 6.0f;
        m_bodyIds[1] = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(m_bodyIds[1], in shapeDef, in box._base);

        m_startEnergy = MeasureEnergy(m_worldId, m_bodyIds, 2).Total();
        m_peakEnergy = m_startEnergy;
    }

    public override void Step()
    {
        base.Step();

        MechanicalEnergy energy = MeasureEnergy(m_worldId, m_bodyIds, 2);
        float total = energy.Total();
        m_peakEnergy = b3MaxFloat(m_peakEnergy, total);

        float scale = m_startEnergy != 0.0f ? 100.0f / m_startEnergy : 0.0f;
        DrawTextLine("kinetic   = %.3f J linear + %.3f J angular", energy.linear, energy.angular);
        DrawTextLine("potential = %.3f J", energy.potential);
        DrawTextLine("total     = %.3f J (%.2f%% of start, peak %.2f%%)", total, scale * total, scale * m_peakEnergy);
    }

    readonly b3BodyId[] m_bodyIds = new b3BodyId[2];
    float m_startEnergy = 0.0f;
    float m_peakEnergy = 0.0f;
}

public unsafe class SphereRestitution : Sample
{
    public SphereRestitution(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 30.0f, V3(0.0f, 3.0f, 0.0f));
        }

        AddGroundBox(2.0f * m_count);

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;
        shapeDef.baseMaterial.restitution = 0.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        float dr = 1.0f / (m_count > 1 ? m_count - 1 : 1);
        float x = -1.0f * (m_count - 1);
        float dx = 2.0f;

        for (int i = 0; i < m_count; ++i)
        {
            bodyDef.name = CFormat.Format("%.2f", shapeDef.baseMaterial.restitution);

            bodyDef.position = V3(x, 1.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateSphereShape(bodyId, in shapeDef, in sphere);

            bodyDef.position = V3(x, 4.0f, 0.0f);
            bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateSphereShape(bodyId, in shapeDef, in sphere);

            shapeDef.baseMaterial.restitution += dr;
            x += dx;
        }
    }

    const int m_count = 10;
}

// Similar to the ImpulseTest unit test. The hit event marks the bounce and carries the approach speed,
// so the impulse the contact reports can be checked against reversing that speed at the coefficient.
// The total runs a little over because the contact also carries the weight for the part of the step
// it is active.
public unsafe class BounceImpulse : Sample
{
    public BounceImpulse(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 36.0f, V3(0.0f, 8.0f, 0.0f));
        }

        b3World_SetGravity(m_worldId, V3(0.0f, -10.0f, 0.0f));

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = 0.0f;
        b3BoxHull box = b3MakeBoxHull(40.0f, 1.0f, 40.0f);
        b3ShapeId groundShapeId = b3CreateHullShape(groundId, in shapeDef, in box._base);
        SetGroundShape(groundShapeId);

        CreateScene();
    }

    void CreateScene()
    {
        if (B3_IS_NON_NULL(m_ballId))
        {
            b3DestroyBody(m_ballId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 0.5f + m_dropHeight, 0.0f);
        bodyDef.enableSleep = false;
        m_ballId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = m_restitution;
        shapeDef.enableHitEvents = true;
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        b3CreateSphereShape(m_ballId, in shapeDef, in sphere);

        m_mass = b3Body_GetMass(m_ballId);

        m_approachSpeed = 0.0f;
        m_totalImpulse = 0.0f;
        m_expectedImpulse = 0.0f;
        m_contactSteps = 0;
        m_hit = false;
        m_bouncing = false;
    }

    public override bool DrawControls()
    {
        bool rebuild = false;

        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.SliderFloat("Restitution", ref m_restitution, 0.0f, 1.0f, "%.2f"))
        {
            rebuild = true;
        }

        if (UI.SliderFloat("Height", ref m_dropHeight, 0.5f, 50.0f, "%.1f"))
        {
            rebuild = true;
        }

        UI.PopItemWidth();

        if (UI.Button("Reset"))
        {
            rebuild = true;
        }

        if (rebuild)
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        base.Step();

        if (m_didStep)
        {
            b3ContactEvents events = b3World_GetContactEvents(m_worldId);
            if (m_hit == false && events.hitCount > 0)
            {
                m_hit = true;
                m_bouncing = true;
                m_approachSpeed = events.hitEvents[0].approachSpeed;
                m_expectedImpulse = (1.0f + m_restitution) * m_mass * m_approachSpeed;
            }

            // Keep summing until the contact lets go, a slow bounce can take a few steps to leave
            if (m_bouncing)
            {
                b3ContactData* contactData = stackalloc b3ContactData[4];
                int contactCount = b3Body_GetContactData(m_ballId, contactData, 4);
                for (int c = 0; c < contactCount; ++c)
                {
                    for (int m = 0; m < contactData[c].manifoldCount; ++m)
                    {
                        b3Manifold* manifold = contactData[c].manifolds + m;
                        for (int p = 0; p < manifold->pointCount; ++p)
                        {
                            m_totalImpulse += manifold->points[p].totalNormalImpulse;
                        }
                    }
                }

                if (contactCount > 0)
                {
                    m_contactSteps += 1;
                }
                else
                {
                    m_bouncing = false;
                }
            }
        }

        float startHeight = 0.5f + m_dropHeight;
        DrawLine(V3(-2.0f, startHeight, 0.0f), V3(2.0f, startHeight, 0.0f), MakeColor(b3_colorRed));

        DrawTextLine("vy = %.3f m/s", b3Body_GetLinearVelocity(m_ballId).y);

        if (m_hit)
        {
            DrawTextLine("approach speed = %.3f m/s", m_approachSpeed);
            DrawTextLine("total impulse = %.2f N s over %d steps", m_totalImpulse, m_contactSteps);
            DrawTextLine("expected impulse = %.2f N s", m_expectedImpulse);
        }
        else
        {
            DrawTextLine("waiting for the hit");
        }
    }

    b3BodyId m_ballId = b3_nullBodyId;
    float m_restitution = 0.5f;
    float m_dropHeight = 20.0f;
    float m_mass = 0.0f;
    float m_approachSpeed = 0.0f;
    float m_totalImpulse = 0.0f;
    float m_expectedImpulse = 0.0f;
    int m_contactSteps = 0;
    bool m_hit = false;
    bool m_bouncing = false;
}

static class SampleRestitutionRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Restitution", "Varying", c => new VaryingRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Single Box Restitution", c => new SingleBoxRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Single Sphere Restitution", c => new SingleSphereRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Sphere Stack Restitution", c => new SphereStackRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Restitution Propagation", c => new RestitutionPropagation(c));
        SampleRegistry.RegisterSample("Restitution", "Box Restitution", c => new BoxRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Rotated Box Restitution", c => new RotatedBoxRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Two Box Restitution", c => new TwoBoxRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Sphere Restitution", c => new SphereRestitution(c));
        SampleRegistry.RegisterSample("Restitution", "Bounce Impulse", c => new BounceImpulse(c));
    }
#pragma warning restore CA2255
}
