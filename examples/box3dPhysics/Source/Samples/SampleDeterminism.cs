// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_determinism.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Determinism;

public unsafe class FallingRagdolls : Sample
{
    public FallingRagdolls(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 40.0f, b3Pos_zero);
        }

        m_data = CreateFallingRagdolls(m_worldId);
        m_done = false;
    }

    public override void Dispose()
    {
        DestroyFallingRagdolls(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        if (m_done == false && (m_context.pause == false || m_context.singleStep > 0))
        {
            m_done = UpdateFallingRagdolls(m_worldId, ref m_data);
            if (m_done)
            {
                Log(CFormat.Format("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash));
            }
        }
        else
        {
            DrawTextLine("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash);
        }
    }

    FallingRagdollData m_data;
    bool m_done;
}

public unsafe class WavePile : Sample
{
    public WavePile(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 25.0f, b3Pos_zero);
        }

        m_data = CreateWavePile(m_worldId);
        m_done = false;
    }

    public override void Dispose()
    {
        DestroyWavePile(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        if (m_done == false)
        {
            // Only advance the scenario on real steps, else pausing would skew the step count
            if (m_didStep)
            {
                m_done = UpdateWavePile(m_worldId, ref m_data);
                if (m_done)
                {
                    Log(CFormat.Format("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash));
                }
            }
        }
        else
        {
            DrawTextLine("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash);
        }
    }

    WavePileData m_data;
    bool m_done;
}

public unsafe class QuerySpawn : Sample
{
    public QuerySpawn(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 30.0f, b3Pos_zero);
        }

        m_data = CreateQuerySpawn(m_worldId);
        m_frameCount = 0;
        m_done = false;
    }

    public override void Dispose()
    {
        DestroyQuerySpawn(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        if (m_done == false)
        {
            // Advance every 10th step so each query lingers on screen. This diverges from
            // the unit test cadence, so the hashes differ from the pinned constants.
            if (m_didStep)
            {
                m_frameCount += 1;
                if (m_frameCount % 10 == 1)
                {
                    m_done = UpdateQuerySpawn(m_worldId, ref m_data);
                    if (m_done)
                    {
                        Log(CFormat.Format("sleep step = %d, hash = 0x%08X, hits = %d, query hash = 0x%08X", m_data.sleepStep,
                                           m_data.hash, m_data.queryHitCount, m_data.queryHash));
                    }
                }
            }

            DrawTextLine("spawned = %d of %d, query hits = %d", m_data.spawnCount, QUERY_SPAWN_COUNT, m_data.queryHitCount);
            DrawTextLine("ray = yellow, overlap box = magenta, sphere cast = cyan, spawn = white");
        }
        else
        {
            DrawTextLine("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash);
            DrawTextLine("query hits = %d, query hash = 0x%08X", m_data.queryHitCount, m_data.queryHash);
        }
    }

    public override void Render()
    {
        base.Render();

        if (m_data.spawnCount == 0)
        {
            return;
        }

        // Ray with hit point and normal, red end point on a miss
        DrawLine(m_data.rayOrigin, m_data.rayPoint, MakeColor(b3_colorYellow));
        DrawPoint(m_data.rayOrigin, 5.0f, MakeColor(b3_colorYellow));
        if (m_data.rayDidHit)
        {
            DrawPoint(m_data.rayPoint, 8.0f, MakeColor(b3_colorGreen));
            DrawLine(m_data.rayPoint, b3OffsetPos(m_data.rayPoint, m_data.rayNormal), MakeColor(b3_colorGreen));
        }
        else
        {
            DrawPoint(m_data.rayPoint, 5.0f, MakeColor(b3_colorRed));
        }

        DrawBounds(m_data.overlapBounds, 0.0f, MakeColor(b3_colorMagenta));

        // Swept sphere stopped at its cast fraction, gray when it reached full length
        b3Pos castCenter = b3OffsetPos(m_data.rayOrigin, b3MulSV(m_data.castFraction, m_data.rayTranslation));
        b3Sphere castSphere = new b3Sphere { center = b3Vec3_zero, radius = QUERY_SPAWN_CAST_RADIUS };
        Vec4 castColor = m_data.castFraction < 1.0f ? MakeColor(b3_colorCyan) : MakeColor(b3_colorGray);
        DrawWireSphere(T(castCenter, b3Quat_identity), in castSphere, 24, castColor);

        DrawCross(m_data.lastSpawnPosition, 0.5f, MakeColor(b3_colorWhite));
    }

    QuerySpawnData m_data;
    int m_frameCount;
    bool m_done;
}

public unsafe class MeshDropDeterminism : Sample
{
    public MeshDropDeterminism(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 20.0f, b3Pos_zero);
            GetGuiDraw()->forceScale = 0.1f;
        }

        m_data = CreateMeshDrop(m_worldId, b3Pos_zero);
        m_done = false;
    }

    public override void Dispose()
    {
        DestroyMeshDrop(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        if (m_done == false)
        {
            if (m_didStep)
            {
                m_done = UpdateMeshDrop(m_worldId, ref m_data);
                if (m_done)
                {
                    Log(CFormat.Format("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash));
                }
            }
        }
        else
        {
            DrawTextLine("sleep step = %d, hash = 0x%08X", m_data.sleepStep, m_data.hash);
        }
    }

    MeshDropData m_data;
    bool m_done;
}

static class SampleDeterminismRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Determinism", "Falling Ragdolls", c => new FallingRagdolls(c));
        SampleRegistry.RegisterSample("Determinism", "Wave Pile", c => new WavePile(c));
        SampleRegistry.RegisterSample("Determinism", "Query Spawn", c => new QuerySpawn(c));
        SampleRegistry.RegisterSample("Determinism", "Mesh Drop", c => new MeshDropDeterminism(c));
    }
#pragma warning restore CA2255
}
