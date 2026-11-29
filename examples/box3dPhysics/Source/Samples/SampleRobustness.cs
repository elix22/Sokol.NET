// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_robustness.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Robustness;

// Pyramid with heavy box on top
public unsafe class HighMassRatio1 : Sample
{
    public HighMassRatio1(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(30.0f, 15.0f, 70.0f, b3Pos_zero);
        }

        AddGroundBox(50.0f);

        float extent = 1.0f;

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            b3BoxHull box = b3MakeBoxHull(extent, extent, extent);
            b3ShapeDef shapeDef = b3DefaultShapeDef();

            for (int j = 0; j < 3; ++j)
            {
                int count = 10;
                float offset = -20.0f * extent + 2.0f * (count + 1.0f) * extent * j;
                float y = extent;
                while (count > 0)
                {
                    for (int i = 0; i < count; ++i)
                    {
                        float coeff = i - 0.5f * count;

                        float yy = count == 1 ? y + 2.0f : y;
                        bodyDef.position = V3(2.0f * coeff * extent + offset, yy, 0.0f);
                        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                        shapeDef.density = count == 1 ? (j + 1.0f) * 100.0f : 1.0f;
                        b3CreateHullShape(bodyId, in shapeDef, in box._base);
                    }

                    --count;
                    y += 2.0f * extent;
                }
            }
        }
    }
}

// A pyramid of 5cm boxes. Stacking tiny objects is challenging for physics engines due to rotational effects.
// This is also challenging for Box3D because of the AABB margin and linear slop are close to the shape size. This
// leads to many collision pairs and some shape overlap.
public unsafe class TinyPyramid : Sample
{
    public TinyPyramid(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-30.0f, 20.0f, 10.0f, V3(0.0f, 0.5f, 0.0f));
        }

        AddGroundBox(20.0f);

        {
            m_extent = 0.025f;
            int baseCount = 30;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            b3BoxHull box = b3MakeBoxHull(m_extent, m_extent, m_extent);

            for (int i = 0; i < baseCount; ++i)
            {
                float y = (2.0f * i + 1.0f) * m_extent;

                for (int j = i; j < baseCount; ++j)
                {
                    float x = (i + 1.0f) * m_extent + 2.0f * (j - i) * m_extent - baseCount * m_extent;
                    bodyDef.position = V3(x, y, 0.0f);

                    b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                    b3CreateHullShape(bodyId, in shapeDef, in box._base);
                }
            }
        }
    }

    public override void Step()
    {
        DrawTextLine("%.1fcm boxes", 200.0f * m_extent);
        base.Step();
    }

    float m_extent;
}

public unsafe class OverlapRecovery : Sample
{
    public OverlapRecovery(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 20.0f, 15.0f, b3Pos_zero);
        }

        m_bodyIds = null;
        m_bodyCount = 0;
        m_baseCount = 4;
        m_overlap = 0.25f;
        m_extent = 0.5f;
        m_speed = 3.0f;
        m_hertz = 30.0f;
        m_dampingRatio = 10.0f;

        AddGroundBox(20.0f);

        CreateScene();
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_bodyIds);
        m_bodyIds = null;
        base.Dispose();
    }

    void CreateScene()
    {
        for (int i = 0; i < m_bodyCount; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
        }

        b3World_SetContactTuning(m_worldId, m_hertz, m_dampingRatio, m_speed);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3BoxHull box = b3MakeBoxHull(m_extent, m_extent, m_extent);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 1.0f;

        m_bodyCount = m_baseCount * (m_baseCount + 1) / 2;
        m_bodyIds = (b3BodyId*)NativeMemory.Realloc(m_bodyIds, (nuint)(m_bodyCount * sizeof(b3BodyId)));

        int bodyIndex = 0;
        float fraction = 1.0f - m_overlap;
        float y = m_extent;
        for (int i = 0; i < m_baseCount; ++i)
        {
            float x = fraction * m_extent * (i - m_baseCount);
            for (int j = i; j < m_baseCount; ++j)
            {
                bodyDef.position = V3(x, y, 0.0f);
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                b3CreateHullShape(bodyId, in shapeDef, in box._base);

                m_bodyIds[bodyIndex++] = bodyId;

                x += 2.0f * fraction * m_extent;
            }

            y += 2.0f * fraction * m_extent;
        }

        B3_ASSERT(bodyIndex == m_bodyCount);
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        // C: changed = changed || ImGui::...  The C short circuit skips the controls after a changed one for that
        // frame. Here every control is drawn each frame (| not ||) so the retained Sokol.GUI widgets stay put; the
        // scene is still rebuilt once per frame when anything changed.
        bool changed = false;
        changed |= UI.SliderFloat("Extent", ref m_extent, 0.1f, 1.0f, "%.1f");
        changed |= UI.SliderInt("Base Count", ref m_baseCount, 1, 10);
        changed |= UI.SliderFloat("Overlap", ref m_overlap, 0.0f, 1.0f, "%.2f");
        changed |= UI.SliderFloat("Speed", ref m_speed, 0.0f, 10.0f, "%.1f");
        changed |= UI.SliderFloat("Hertz", ref m_hertz, 0.0f, 240.0f, "%.f");
        changed |= UI.SliderFloat("Damping Ratio", ref m_dampingRatio, 0.0f, 20.0f, "%.1f");
        changed |= UI.Button("Reset Scene");

        if (changed)
        {
            CreateScene();
        }

        UI.PopItemWidth();
        return true;
    }

    b3BodyId* m_bodyIds;
    int m_bodyCount;
    int m_baseCount;
    float m_overlap;
    float m_extent;
    float m_speed;
    float m_hertz;
    float m_dampingRatio;
}

// This forces a constraint graph color overflow
public unsafe class OverflowColorPile : Sample
{
    public OverflowColorPile(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(30.0f, 35.0f, 15.0f, b3Pos_zero);
        }

        m_data = CreateOverflowColorPile(m_worldId);

        SetGroundShape(m_data.groundShapeId);
    }

    public override void Step()
    {
        base.Step();

        b3Counters counters = b3World_GetCounters(m_worldId);
        int overflowContacts = counters.colorCounts[B3_GRAPH_COLOR_COUNT - 1];

        DrawTextLine("neighbors = %d", m_data.neighborCount);
        DrawTextLine("overflow contacts = %d", overflowContacts);
        DrawTextLine("total contacts = %d", counters.contactCount);
    }

    OverflowColorPileData m_data;
}

static class SampleRobustnessRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Robustness", "HighMassRatio1", c => new HighMassRatio1(c));
        SampleRegistry.RegisterSample("Robustness", "Tiny Pyramid", c => new TinyPyramid(c));
        SampleRegistry.RegisterSample("Robustness", "Overlap Recovery", c => new OverlapRecovery(c));
        SampleRegistry.RegisterSample("Robustness", "Overflow Color Pile", c => new OverflowColorPile(c));
    }
#pragma warning restore CA2255
}
