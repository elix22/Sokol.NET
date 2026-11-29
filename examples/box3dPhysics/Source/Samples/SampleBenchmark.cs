// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_benchmark.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Benchmark;

public unsafe class BenchmarkLargePyramid : Sample
{
    public BenchmarkLargePyramid(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(40.0f, -10.0f, 110.0f, V3(0.0f, 40.0f, 0.0f));
        }

        m_shadowSplitFar = 180.0f;

        CreateLargePyramid(m_worldId);

        SetGroundShape(GetGroundShapeId());
    }
}

public unsafe class BenchmarkWidePyramid : Sample
{
    public BenchmarkWidePyramid(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 5.0f, 80.0f, V3(0.0f, 18.0f, 0.0f));
        }

        CreateWidePyramid(m_worldId);

        SetGroundShape(GetGroundShapeId());
    }
}

public unsafe class BenchmarkManyPyramids : Sample
{
    public BenchmarkManyPyramids(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-10.0f, 10.0f, 120.0f, V3(0.0f, 5.0f, 0.0f));
        }

        CreateManyPyramids(m_worldId);

        // float frictionTorque = 5.0f;
        // float hertz = 1.0f;
        // float dampingRatio = 0.7f;
        // bool colorize = true;

        // Human human = {};
        // b3Vec3 position = m_isDebug ? b3Vec3{ 0.0f, 20.0f, 0.0f } : b3Vec3{ 5.0f, 20.0f, 53.0f };
        // CreateHuman( &human, m_worldId, position, frictionTorque, hertz, dampingRatio, 0, nullptr, colorize );

        SetGroundShape(GetGroundShapeId());
    }
}

public unsafe class BenchmarkRain : Sample
{
    public BenchmarkRain(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(25.0f, 10.0f, 70.0f, b3Pos_zero);
            GetGuiDraw()->drawJoints = false;
        }

        b3Capacity capacity = default;
        GetRainCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateRain(m_worldId);
    }

    public override void Dispose()
    {
        DestroyRain();
        base.Dispose();
    }

    public override void Step()
    {
        StepRain(m_worldId, m_stepCount);

        // This is for testing adjustable worker count
        // if (m_stepCount == 200)
        //{
        //	m_scheduler->Initialize( 3 );
        //	b3World_SetWorkerCount( m_worldId, 3 );
        //}

        base.Step();
    }

    public override void Render()
    {
        base.Render();
        b3Transform t = T(V3(0.0f, 0.1f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(t), 2.0f);
    }
}

// The C keeps a second, disabled (#if 0) BenchmarkLargeWorld built on the rain scene. It is not compiled there,
// and its name collides with the real "Large World" below, so it is not ported.

public unsafe class BenchmarkJointGrid : Sample
{
    public BenchmarkJointGrid(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-25.0f, 25.0f, 94.0f, V3(30.0f, -30.0f, 30.0f));
        }

        CreateJointGrid(m_worldId);
    }

    public override void Render()
    {
        base.Render();
        b3Transform t = T(V3(0.0f, 0.1f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(t), 4.0f);
    }
}

public unsafe class FallingBoxes : Sample
{
    public FallingBoxes(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 10.0f, 80.0f, V3(0.0f, 20.0f, 0.0f));
        }

        AddGroundBox(100.0f);

        {
            const int n = m_isDebug ? 4 : 50;
            float a = 0.5f;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeCubeHull(a);

            for (int i = 0; i < n; ++i)
            {
                for (int j = 0; j < 8; ++j)
                {
                    for (int k = 0; k < 8; ++k)
                    {
                        bodyDef.position = V3(-16.0f * a + 4.0f * a * j, 4.0f * a * i + 5.0f * a, -16.0f * a + 4.0f * a * k);
                        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                        b3CreateHullShape(bodyId, in shapeDef, in box._base);
                    }
                }
            }
        }
    }
}

public unsafe class CandyCups : Sample
{
    public CandyCups(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            float radius = m_isDebug ? 20.0f : 70.0f;
            m_camera.SetView(45.0f, 20.0f, radius, b3Pos_zero);
        }

        AddGroundBox(60.0f);

        {
            const int n = m_isDebug ? 4 : 16;
            const int m = m_isDebug ? 4 : 16;

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_convex = CreateConvex(0.6f, 0.0f, 0.95f, 1.0f);
            for (int i = 0; i < n; ++i)
            {
                for (int j = 0; j < m; ++j)
                {
                    for (int k = 0; k < m; ++k)
                    {
                        bodyDef.position = V3(-10.0f + 2.5f * j, 1.0f * i, -10.0f + 2.5f * k);
                        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                        b3CreateHullShape(bodyId, in shapeDef, in *m_convex);
                    }
                }
            }
        }
    }

    public override void Dispose()
    {
        b3DestroyHull(m_convex);
        base.Dispose();
    }

    b3HullData* CreateConvex(float radius1, float height1, float radius2, float height2)
    {
        const int sideCount = 8;
        const float deltaAlpha = 2.0f * B3_PI / sideCount;

        int vertexCount = 2 * sideCount;
        b3Vec3* vertexBase = stackalloc b3Vec3[2 * sideCount];

        float alpha = 0.0f;
        for (int sideIndex = 0; sideIndex < sideCount; ++sideIndex)
        {
            b3CosSin cs = b3ComputeCosSin(alpha);

            float x1 = radius1 * cs.cosine;
            float z1 = radius1 * cs.sine;
            float x2 = radius2 * cs.cosine;
            float z2 = radius2 * cs.sine;

            vertexBase[2 * sideIndex + 0] = V3(x1, height1, z1);
            vertexBase[2 * sideIndex + 1] = V3(x2, height2, z2);
            alpha += deltaAlpha;
        }

        return b3CreateHull(in vertexBase[0], vertexCount, vertexCount);
    }

    b3HullData* m_convex;
}

public unsafe class BenchmarkExplosion : Sample
{
    public BenchmarkExplosion(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            float radius = m_isDebug ? 15.0f : 30.0f;
            m_camera.SetView(45.0f, 20.0f, radius, V3(0.0f, 0.0f, 0.0f));
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_gridMesh = b3CreateGridMesh(40, 40, 1.0f, 0, true);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateMeshShape(groundId, in shapeDef, in *m_gridMesh, b3Vec3_one);

        float hy = 1.0f;

        {
            b3Transform transform;
            transform.p = V3(0.0f, hy, -20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, hy, 0.1f, transform);
            b3CreateHullShape(groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(0.0f, hy, 20.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(20.0f, hy, 0.1f, transform);
            b3CreateHullShape(groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(-20.0f, hy, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, hy, 20.0f, transform);
            b3CreateHullShape(groundId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform;
            transform.p = V3(20.0f, hy, 0.0f);
            transform.q = b3Quat_identity;
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, hy, 20.0f, transform);
            b3CreateHullShape(groundId, in shapeDef, in wallBox._base);
        }

        // Using 15 sides rather than 16 to avoid manifold degeneracies
        m_cylinder = b3CreateCylinder(0.5f, 0.2f, 0.0f, 15);

        const int n = m_isDebug ? 3 : 16;

        bodyDef.type = b3_dynamicBody;
        shapeDef.explosionScale = 2.0f;

        for (int i = -n; i <= n; ++i)
        {
            for (int k = -n; k <= n; ++k)
            {
                bodyDef.position = V3(1.0f * i, 0.0f, 1.0f * k);

                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in *m_cylinder);
            }
        }

        m_impulse = 1000.0f;

        m_stepWhilePaused = false;
    }

    public override void Dispose()
    {
        b3DestroyHull(m_cylinder);
        b3DestroyMesh(m_gridMesh);
        base.Dispose();
    }

    void Explode()
    {
        b3ExplosionDef def = b3DefaultExplosionDef();
        def.radius = 16.0f;
        def.position = V3(0.0f, -4.0f, 0.0f);
        def.impulsePerArea = m_impulse;

        b3World_Explode(m_worldId, in def);
    }

    public override bool DrawControls()
    {
        UI.SliderFloat("Magnitude", ref m_impulse, 0.0f, 2000.0f, "%.0f");

        if (UI.Button("Explode"))
        {
            Explode();
        }

        return true;
    }

    b3MeshData* m_gridMesh;
    b3HullData* m_cylinder;
    float m_impulse;
}

public unsafe class BenchmarkHeightField : Sample
{
    public struct Context
    {
        public b3Pos point;
        public b3Vec3 normal;
        public float fraction;
        public bool hit;
    }

    [UnmanagedCallersOnly]
#if WEB
    static float CastCallback(b3ShapeId* shapeIdWebPtr, b3Pos* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong userMaterialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Pos point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    static float CastCallback(b3ShapeId shapeId, b3Pos point, b3Vec3 normal, float fraction, ulong userMaterialId,
                              int triangleIndex, int childIndex, void* context)
    {
#endif
        Context* rayContext = (Context*)context;
        rayContext->point = point;
        rayContext->normal = normal;
        rayContext->fraction = fraction;
        rayContext->hit = true;
        return fraction;
    }

    static IntPtr CastFcn =>
#if WEB
        (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&CastCallback;
#else
        (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&CastCallback;
#endif

    public BenchmarkHeightField(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 20.0f, 50.0f, b3Pos_zero);
        }

        m_columnCount = 50;
        m_rowCount = 50;
        m_radius = 0.1f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(-0.5f * m_columnCount, 0.0f, -0.5f * m_rowCount);
        b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

        m_heightField = b3CreateWave(50, 50, b3Vec3_one, 0.02f, 0.04f, true);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateHeightFieldShape(body, in shapeDef, in *m_heightField);
    }

    public override void Dispose()
    {
        b3DestroyHeightField(m_heightField);
        base.Dispose();
    }

    public override bool DrawControls()
    {
        UI.SliderFloat("Radius", ref m_radius, 0.0f, 1.0f, "%.1f");
        return true;
    }

    public override void Render()
    {
        base.Render();

        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisX), MakeColor(b3_colorRed));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisY), MakeColor(b3_colorGreen));
        DrawLine(b3Pos_zero, b3OffsetPos(b3Pos_zero, 0.4f * b3Vec3_axisZ), MakeColor(b3_colorBlue));

        int hitCount = 0;
        int iterationCount = 0;
        int innerIterationCount = 0;

        float delta = m_isDebug ? 2.0f * 0.95f : 0.4f;

        float spanX = 0.94f * 0.5f * m_columnCount;
        float spanZ = 0.96f * 0.5f * m_rowCount;

        ulong startTick = b3GetTicks();

        b3Vec3 rayTranslation = V3(80000.0f, -80000.0f, 8.0f);

        int castCount = 0;

        // b3ShapeProxy holds a pointer to its points
        b3Vec3 zero = b3Vec3_zero;
        b3QueryFilter queryFilter = b3DefaultQueryFilter();

        for (float x = -spanX; x <= spanX; x += delta)
        {
            for (float z = -spanZ; z <= spanZ; z += delta)
            {
                b3Pos rayOrigin = V3(x, 2.0f, z);

                b3RayResult result = default;
                if (m_radius == 0.0f)
                {
                    result = b3World_CastRayClosest(m_worldId, rayOrigin, rayTranslation, queryFilter);
                }
                else
                {
                    Context context = default;
                    b3ShapeProxy proxy = new b3ShapeProxy { points = &zero, count = 1, radius = m_radius };
                    b3World_CastShape(m_worldId, rayOrigin, in proxy, rayTranslation, queryFilter, CastFcn, &context);

                    if (context.hit)
                    {
                        result.point = context.point;
                        result.normal = context.normal;
                        result.fraction = context.fraction;
                        result.hit = true;
                    }
                }

                castCount += 1;

                if (result.hit)
                {
                    hitCount += 1;
                    if (m_isDebug)
                    {
                        b3Pos point = result.point;
                        DrawLine(point, point + 0.5f * result.normal, MakeColor(b3_colorGreen));
                        DrawPoint(point, 10.0f, MakeColor(b3_colorGreen));

                        if (m_radius > 0.0f)
                        {
                            b3WorldTransform t = b3WorldTransform_identity;
                            t.p = rayOrigin + result.fraction * rayTranslation;
                            DrawSphereEx(t, m_radius, MakeColorAlpha(b3_colorPurple, 0.5f), 0.0f, 0.5f,
                                         TRANSPARENT_SHADOW_NONE);
                        }

                        b3Pos rayEnd = rayOrigin + result.fraction * rayTranslation;
                        DrawLine(rayOrigin, rayEnd, MakeColor(b3_colorYellow));
                        DrawPoint(rayOrigin, 2.0f, MakeColor(b3_colorRed));
                        DrawPoint(rayEnd, 2.0f, MakeColor(b3_colorRed));
                    }
                }
                else if (m_isDebug)
                {
                    b3Pos rayEnd = rayOrigin + rayTranslation;
                    DrawLine(rayOrigin, rayEnd, MakeColor(b3_colorYellow));
                    DrawPoint(rayOrigin, 2.0f, MakeColor(b3_colorRed));
                    DrawPoint(rayEnd, 2.0f, MakeColor(b3_colorRed));
                }
            }
        }

        float milliseconds = b3GetMilliseconds(startTick);
        int tickCount = (int)(b3GetTicks() - startTick);
        float aveIterations = (float)iterationCount / (float)castCount;
        float aveInner = (float)innerIterationCount / (float)castCount;

        float aveCastTime = 1000.0f * milliseconds / (float)castCount;

        DrawTextLine("count = %d, hit count = %d, iterations = %d, inner = %d, ticks = %d", castCount, hitCount, iterationCount,
                     innerIterationCount, tickCount);

        DrawTextLine("ave iterations = %.1f, ave inner = %.1f, ave cast us %.3f", aveIterations, aveInner, aveCastTime);
    }

    b3HeightFieldData* m_heightField;
    int m_columnCount;
    int m_rowCount;
    float m_radius;
}

public unsafe class BenchmarkFallingTrees : Sample
{
    public BenchmarkFallingTrees(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 0.0f, 140.0f, V3(0.0f, 15.0f, 0.0f));
        }

        m_gridSize = 100;
        CreateTrees100(m_worldId);
    }

    public override void Dispose()
    {
        DestroyTrees();
        base.Dispose();
    }

    void Generate()
    {
        ResetProfile();

        CreateWorld(null);

        DestroyTrees();

        if (m_gridSize == 100)
        {
            if (m_useHeightField) CreateTrees100HeightField(m_worldId); else CreateTrees100(m_worldId);
        }
        else if (m_gridSize == 50)
        {
            if (m_useHeightField) CreateTrees50HeightField(m_worldId); else CreateTrees50(m_worldId);
        }
        else
        {
            if (m_useHeightField) CreateTrees25HeightField(m_worldId); else CreateTrees25(m_worldId);
        }
    }

    public override bool DrawControls()
    {
        if (UI.Checkbox("Height Field", ref m_useHeightField))
        {
            Generate();
        }

        if (UI.RadioButton("100cm", ref m_gridSize, 100))
        {
            Generate();
        }

        if (UI.RadioButton("50cm", ref m_gridSize, 50))
        {
            Generate();
        }

        if (UI.RadioButton("25cm", ref m_gridSize, 25))
        {
            Generate();
        }

        return true;
    }

    int m_gridSize;
    bool m_useHeightField = false;
}

public unsafe class BenchmarkMeshDrop : Sample
{
    public BenchmarkMeshDrop(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 140.0f, b3Pos_zero);
            GetGuiDraw()->forceScale = 0.1f;
        }

        CreateMeshDropBenchmark(m_worldId);
    }

    public override void Dispose()
    {
        DestroyMeshDropBenchmark();
        base.Dispose();
    }
}

public unsafe class BenchmarkVillage : Sample
{
    public BenchmarkVillage(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 300.0f, b3Pos_zero);
        }

        b3Capacity capacity = default;
        GetVillageCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateVillage(m_worldId);
    }

    public override void Dispose()
    {
        DestroyVillage();
        base.Dispose();
    }

    public override void Step()
    {
        StepVillage(m_worldId, m_stepCount);
        base.Step();
    }

    public override bool DrawControls()
    {
        UI.Checkbox("Draw Casts", ref m_drawCasts);
        UI.Checkbox("Draw Spheres", ref m_drawSpheres);
        return true;
    }

    public override void Render()
    {
        base.Render();

        VillageCurtain curtain = GetVillageCurtain();

        int hitCount = 0;
        for (int i = 0; i < curtain.castCount; ++i)
        {
            ref readonly VillageCast cast = ref curtain.casts[i];
            hitCount += cast.hit ? 1 : 0;

            if (m_drawCasts == false)
            {
                continue;
            }

            b3Pos end = cast.origin + cast.fraction * curtain.translation;
            DrawLine(cast.origin, end, MakeColor(cast.hit ? b3_colorYellow : b3_colorGray));

            if (cast.hit == false)
            {
                continue;
            }

            DrawPoint(cast.point, 4.0f, MakeColor(b3_colorGreen));
            DrawLine(cast.point, cast.point + 0.5f * cast.normal, MakeColor(b3_colorGreen));

            if (m_drawSpheres)
            {
                b3WorldTransform transform = b3WorldTransform_identity;
                transform.p = end;
                DrawSphereEx(transform, curtain.radius, MakeColorAlpha(b3_colorPurple, 0.5f), 0.0f, 0.5f,
                             TRANSPARENT_SHADOW_NONE);
            }
        }

        DrawTextLine("casts = %d, hits = %d", curtain.castCount, hitCount);
    }

    bool m_drawCasts = true;
    bool m_drawSpheres = true;
}

public struct ShapeUserData
{
    public int row;
    public bool active;
}

public unsafe class BenchmarkSensor : Sample
{
    public BenchmarkSensor(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 250.0f, V3(0.0f, 110.0f, 0.0f));
        }

        // Shape user data points here, so it lives in native memory: [0, m_rowCount) passive, then the active one
        m_passiveSensors = (ShapeUserData*)NativeMemory.AllocZeroed((nuint)(m_rowCount + 1), (nuint)sizeof(ShapeUserData));
        m_activeSensor = m_passiveSensors + m_rowCount;

        m_self = GCHandle.Alloc(this);
        b3World_SetCustomFilterCallback(m_worldId, FilterFcnPtr, (void*)GCHandle.ToIntPtr(m_self));

        m_activeSensor->row = 0;
        m_activeSensor->active = true;

        {
            float gridSize = 3.0f;

            // These destroy anything they touch, including themselves.
            b3BoxHull box = b3MakeCubeHull(0.48f * gridSize);
            b3BodyDef bodyDef = b3DefaultBodyDef();

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.isSensor = true;
            shapeDef.enableSensorEvents = true;
            shapeDef.userData = m_activeSensor;
            shapeDef.baseMaterial.customColor = b3MakeDebugColor((b3HexColor)0x505050u, b3_debugMaterialMetallic);

            float y = 0.0f;
            float x = -40.0f * gridSize;
            for (int i = 0; i < 81; ++i)
            {
                bodyDef.position = V3(x, y, 0.0f);
                b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(groundId, in shapeDef, in box._base);
                x += gridSize;
            }
        }

        {
            g_randomSeed = 42;

            float shift = 5.0f;
            float xCenter = 0.5f * shift * m_columnCount;

            b3BodyDef bodyDef = b3DefaultBodyDef();

            b3BoxHull box = b3MakeCubeHull(0.5f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.isSensor = true;
            shapeDef.enableSensorEvents = true;

            float yStart = 10.0f;
            m_filterRow = m_rowCount >> 1;

            for (int j = 0; j < m_rowCount; ++j)
            {
                m_passiveSensors[j].row = j;
                m_passiveSensors[j].active = false;
                shapeDef.userData = m_passiveSensors + j;

                if (j == m_filterRow)
                {
                    shapeDef.enableCustomFiltering = true;
                    shapeDef.baseMaterial.customColor = (uint)b3_colorFuchsia;
                }
                else
                {
                    shapeDef.enableCustomFiltering = false;
                    shapeDef.baseMaterial.customColor = 0;
                }

                float y = j * shift + yStart;
                for (int i = 0; i < m_columnCount; ++i)
                {
                    float x = i * shift - xCenter;
                    bodyDef.position = V3(x, y, 0.0f);
                    b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
                    b3CreateHullShape(groundId, in shapeDef, in box._base);
                }
            }
        }

        m_maxBeginCount = 0;
        m_maxEndCount = 0;
        m_lastStepCount = 0;
    }

    public override void Dispose()
    {
        // The world goes first: it holds pointers to the user data and the filter context
        base.Dispose();
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
        NativeMemory.Free(m_passiveSensors);
        m_passiveSensors = null;
        m_activeSensor = null;
    }

    void CreateRow(float y)
    {
        float shift = 5.0f;
        float xCenter = 0.5f * shift * m_columnCount;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.0f;
        bodyDef.linearVelocity = V3(0.0f, -5.0f, 0.0f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.enableSensorEvents = true;

        b3Sphere sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.5f };
        for (int i = 0; i < m_columnCount; ++i)
        {
            // stagger bodies to avoid bunching up events into a single update
            float yOffset = RandomFloatRange(-1.0f, 1.0f);
            bodyDef.position = V3(shift * i - xCenter, y + yOffset, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3CreateSphereShape(bodyId, in shapeDef, in sphere);
        }
    }

    public override void Step()
    {
        base.Step();

        if (m_stepCount == m_lastStepCount)
        {
            return;
        }

        // std::set<b3BodyId> ordered by b3StoreBodyId: collect, sort and skip duplicates
        m_zombies.Clear();

        b3SensorEvents events = b3World_GetSensorEvents(m_worldId);
        for (int i = 0; i < events.beginCount; ++i)
        {
            b3SensorBeginTouchEvent* @event = events.beginEvents + i;

            // shapes on begin touch are always valid

            ShapeUserData* userData = (ShapeUserData*)b3Shape_GetUserData(@event->sensorShapeId);
            if (userData->active)
            {
                m_zombies.Add(b3StoreBodyId(b3Shape_GetBody(@event->visitorShapeId)));
            }
            else
            {
                // Check custom filter correctness
                B3_ASSERT(userData->row != m_filterRow);

                // Modify color while overlapped with a sensor
                b3SurfaceMaterial surfaceMaterial = b3Shape_GetSurfaceMaterial(@event->visitorShapeId);
                surfaceMaterial.customColor = (uint)b3_colorLime;
                b3Shape_SetSurfaceMaterial(@event->visitorShapeId, surfaceMaterial);
            }
        }

        for (int i = 0; i < events.endCount; ++i)
        {
            b3SensorEndTouchEvent* @event = events.endEvents + i;

            if (b3Shape_IsValid(@event->visitorShapeId) == false)
            {
                continue;
            }

            // Restore color to default
            b3SurfaceMaterial surfaceMaterial = b3Shape_GetSurfaceMaterial(@event->visitorShapeId);
            surfaceMaterial.customColor = 0;
            b3Shape_SetSurfaceMaterial(@event->visitorShapeId, surfaceMaterial);
        }

        m_zombies.Sort();
        for (int i = 0; i < m_zombies.Count; ++i)
        {
            if (i > 0 && m_zombies[i] == m_zombies[i - 1])
            {
                continue;
            }

            b3DestroyBody(b3LoadBodyId(m_zombies[i]));
        }

        int delay = 0x1F;

        if ((m_stepCount & delay) == 0)
        {
            CreateRow(10.0f + m_rowCount * 5.0f);
        }

        m_lastStepCount = m_stepCount;

        m_maxBeginCount = b3MaxInt(events.beginCount, m_maxBeginCount);
        m_maxEndCount = b3MaxInt(events.endCount, m_maxEndCount);
        DrawTextLine("max begin touch events = %d", m_maxBeginCount);
        DrawTextLine("max end touch events = %d", m_maxEndCount);
    }

    bool Filter(b3ShapeId idA, b3ShapeId idB)
    {
        ShapeUserData* userData = null;
        if (b3Shape_IsSensor(idA))
        {
            userData = (ShapeUserData*)b3Shape_GetUserData(idA);
        }
        else if (b3Shape_IsSensor(idB))
        {
            userData = (ShapeUserData*)b3Shape_GetUserData(idB);
        }

        if (userData != null)
        {
            return userData->active == true || userData->row != m_filterRow;
        }

        return true;
    }

    // C bool return: one byte
    [UnmanagedCallersOnly]
#if WEB
    static byte FilterFcn(b3ShapeId* idAWebPtr, b3ShapeId* idBWebPtr, void* context)
    {
        b3ShapeId idA = *idAWebPtr;
        b3ShapeId idB = *idBWebPtr;
#else
    static byte FilterFcn(b3ShapeId idA, b3ShapeId idB, void* context)
    {
#endif
        try
        {
            BenchmarkSensor self = (BenchmarkSensor)GCHandle.FromIntPtr((IntPtr)context).Target!;
            return self.Filter(idA, idB) ? (byte)1 : (byte)0;
        }
        catch
        {
            return 1;
        }
    }

#if WEB
    static IntPtr FilterFcnPtr => (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3ShapeId*, void*, byte>)&FilterFcn;
#else
    static IntPtr FilterFcnPtr => (IntPtr)(delegate* unmanaged<b3ShapeId, b3ShapeId, void*, byte>)&FilterFcn;
#endif

    const int m_columnCount = 40;
    const int m_rowCount = 40;
    int m_maxBeginCount;
    int m_maxEndCount;
    ShapeUserData* m_passiveSensors;
    ShapeUserData* m_activeSensor;
    int m_lastStepCount;
    int m_filterRow;
    GCHandle m_self;
    readonly List<ulong> m_zombies = new();
}

public unsafe class BenchmarkWasher : Sample
{
    public BenchmarkWasher(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(15.0f, 20.0f, 60.0f, V3(0.0f, 15.0f, 0.0f));
        }

        b3Capacity capacity = default;
        GetWasherCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateWasher(m_worldId);
        SetGroundShape(GetGroundShapeId());
    }
}

public unsafe class BenchmarkLargeWorld : Sample
{
    public BenchmarkLargeWorld(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 10.0f, 250.0f, b3Pos_zero);
        }

        b3Capacity capacity = default;
        GetLargeWorldCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateLargeWorld(m_worldId);
    }

    public override void Step()
    {
        StepLargeWorld(m_worldId, m_stepCount);
        base.Step();
    }
}

public unsafe class BenchmarkHull : Sample
{
    public BenchmarkHull(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        g_randomSeed = 42;

        for (int i = 0; i < m_capacity; ++i)
        {
            m_points[i] = RandomVec3(V3(-1.0f, -1.0f, -1.0f), V3(1.0f, 1.0f, 1.0f));
        }

        m_hull = b3CreateHull(in m_points[0], m_capacity, m_count);
        m_scale = V3(-1.0f, 1.0f, 1.0f);
        m_transformedHull = b3CloneAndTransformHull(in *m_hull, b3Transform_identity, m_scale);
    }

    public override void Dispose()
    {
        b3DestroyHull(m_hull);
        b3DestroyHull(m_transformedHull);
        base.Dispose();
    }

    public override void Render()
    {
        b3Transform t1 = T(V3(-2.0f, 0.0f, 0.0f), b3Quat_identity);
        b3Transform t2 = T(V3(2.0f, 0.0f, 0.0f), b3Quat_identity);

        DrawHull(b3MakeWorldTransform(t1), in *m_hull, MakeColor(b3_colorGreen));
        DrawHull(b3MakeWorldTransform(t2), in *m_transformedHull, MakeColor(b3_colorYellow));

        base.Render();
    }

    public override void Step()
    {
        ulong startTick = b3GetTicks();
        float area = 0.0f;
        int trials = m_isDebug ? 200 : 2000;

        for (int i = 0; i < trials; ++i)
        {
            b3HullData* hull = b3CreateHull(in m_points[0], m_capacity, m_count);
            area += hull->surfaceArea;
            b3DestroyHull(hull);
        }

        float createTime = b3GetMillisecondsAndReset(ref startTick);

        float scaledArea = 0.0f;
        for (int i = 0; i < trials; ++i)
        {
            b3HullData* hull = b3CloneAndTransformHull(in *m_hull, b3Transform_identity, m_scale);
            scaledArea += hull->surfaceArea;
            b3DestroyHull(hull);
        }

        float cloneTime = b3GetMilliseconds(startTick);

        DrawTextLine("trials = %d", trials);
        DrawTextLine("createTime (us) = %.2f, area = %.2f", 1000.0f * createTime / trials, area / trials);
        DrawTextLine("cloneTime (us) = %.2f, area = %.2f", 1000.0f * cloneTime / trials, scaledArea / trials);
        DrawTextLine("createTime / cloneTime = %.2f", createTime / cloneTime);
        base.Step();
    }

    const int m_capacity = 100;
    const int m_count = 16;
    b3HullData* m_hull;
    b3HullData* m_transformedHull;
    b3Vec3 m_scale;
    readonly b3Vec3[] m_points = new b3Vec3[m_capacity];
}

public unsafe class BenchmarkChains : Sample
{
    public BenchmarkChains(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 50.0f, V3(0.0f, 5.0f, 0.0f));
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        m_meshData = b3CreateWaveMesh(80, 80, 1.0f, 0.5f, 0.05f, 0.01f);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(groundId, in shapeDef, in *m_meshData, b3Vec3_one);

        float linkRadius = 0.125f;
        float linkExtent = 0.25f;
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -linkExtent, 0.0f), center2 = V3(0.0f, linkExtent, 0.0f), radius = linkRadius };

        bodyDef.enableSleep = false;

        int linkCount = 4;

        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        jointDef._base.localFrameA = T(V3(0.0f, -linkExtent, 0.0f), b3Quat_identity);
        jointDef._base.localFrameB = T(V3(0.0f, linkExtent, 0.0f), b3Quat_identity);
        jointDef.enableSpring = true;
        jointDef.hertz = 1.0f;
        jointDef.dampingRatio = 0.7f;
        jointDef.enableMotor = true;
        jointDef.maxMotorTorque = 1.0f;

        int shapeIndex = 0;

        float x = -1.0f * m_gridCount;
        for (int rowIndex = 0; rowIndex < m_gridCount; ++rowIndex)
        {
            float z = -1.0f * m_gridCount;
            for (int columnIndex = 0; columnIndex < m_gridCount; ++columnIndex)
            {
                for (int i = 0; i < linkCount; ++i)
                {
                    bodyDef.position = V3(x, (1.0f - 2.0f * i) * linkExtent + 3.0f, z);

                    bodyDef.type = i == 0 ? b3_staticBody : b3_dynamicBody;

                    b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                    b3ShapeId shapeId = b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
                    if (i == linkCount - 1)
                    {
                        m_shapeIds[shapeIndex] = shapeId;
                        shapeIndex += 1;
                    }

                    if (i > 0)
                    {
                        jointDef._base.bodyIdB = bodyId;
                        b3CreateSphericalJoint(m_worldId, in jointDef);
                    }

                    jointDef._base.bodyIdA = bodyId;
                }

                z += 2.0f;
            }

            x += 2.0f;
        }

        m_noise = default;
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_meshData);
        base.Dispose();
    }

    public override void Step()
    {
        b3Vec3 baseWind = V3(20.0f, 0.0f, 0.0f);
        float speed;
        b3Vec3 direction = b3GetLengthAndNormalize(out speed, baseWind);
        b3Vec3 wind = b3MulSV(speed, b3Add(direction, m_noise));

        for (int i = 0; i < m_gridCount * m_gridCount; ++i)
        {
            b3Shape_ApplyWind(m_shapeIds[i], wind, 1.0f, 1.0f, 20.0f, false);
        }

        b3Vec3 rand = RandomVec3(V3(-0.3f, -0.3f, -0.3f), V3(0.3f, 0.3f, 0.3f));
        m_noise = b3Lerp(m_noise, rand, 0.05f);

        base.Step();
    }

    const int m_gridCount = m_isDebug ? 10 : 25;
    readonly b3ShapeId[] m_shapeIds = new b3ShapeId[m_gridCount * m_gridCount];
    b3MeshData* m_meshData;
    b3Vec3 m_noise;
}

public unsafe class BenchmarkDestruction : Sample
{
    public BenchmarkDestruction(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            if (m_small)
            {
                m_camera.SetView(0.0f, 40.0f, 20.0f, V3(0.0f, 0.0f, 0.0f));
            }
            else
            {
                m_camera.SetView(0.0f, 40.0f, 30.0f, V3(0.0f, 0.0f, 0.0f));
            }
        }

        int bodyCapacity = m_gridCount * m_gridCount * m_gridCount;

        b3Capacity capacity = default;
        capacity.dynamicShapeCount = bodyCapacity;
        capacity.dynamicBodyCount = bodyCapacity;
        capacity.contactCount = m_small ? 10000 : 50000;
        CreateWorld(&capacity);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        m_gridMesh = b3CreateGridMesh(40, 40, 1.0f, 0, true);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateMeshShape(groundId, in shapeDef, in *m_gridMesh, b3Vec3_one);

        // (The C keeps four walls here under #if 0.)

        m_bodyIds = (b3BodyId*)NativeMemory.AllocZeroed((nuint)bodyCapacity, (nuint)sizeof(b3BodyId));
        m_bodyCount = 0;

        m_explosionDef = b3DefaultExplosionDef();
        m_explosionDef.radius = m_extent;
        m_explosionDef.falloff = 0.5f * m_extent;
        m_explosionDef.position = V3(0.0f, 2.0f * m_extent, 0.0f);
        m_explosionDef.impulsePerArea = m_small ? 200.0f : 1000.0f;

        m_spawnMilliseconds = 0.0f;
        m_destroyMilliseconds = 0.0f;

        Spawn();
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_gridMesh);
        NativeMemory.Free(m_bodyIds);
        m_bodyIds = null;
        base.Dispose();
    }

    void DestroyBodies()
    {
        ulong ticks = b3GetTicks();

        for (int i = 0; i < m_bodyCount; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
        }

        m_destroyMilliseconds = b3GetMilliseconds(ticks);
    }

    void Spawn()
    {
        ulong ticks = b3GetTicks();

        float a = m_extent / m_gridCount;
        b3BoxHull box = b3MakeBoxHull(0.8f * a, 0.8f * a, 0.8f * a);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        int randomRange = m_small ? 3 : 2;
        m_bodyCount = 0;
        for (int i = 0; i < m_gridCount; ++i)
        {
            for (int j = 0; j < m_gridCount; ++j)
            {
                for (int k = 0; k < m_gridCount; ++k)
                {
                    if (RandomIntRange(1, randomRange) == 1)
                    {
                        continue;
                    }

                    bodyDef.position = V3((2.0f * i - m_gridCount + 1.0f) * a, (2.0f * j + 1.0f) * a,
                                          (2.0f * k - m_gridCount + 1.0f) * a);

                    b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                    b3CreateHullShape(bodyId, in shapeDef, in box._base);

                    m_bodyIds[m_bodyCount] = bodyId;
                    m_bodyCount += 1;
                }
            }
        }

        b3World_Explode(m_worldId, in m_explosionDef);

        m_spawnMilliseconds = b3GetMilliseconds(ticks);
    }

    public override void Render()
    {
        base.Render();

        DrawTextLine("spawn = %.2f ms", m_spawnMilliseconds);
        DrawTextLine("destroy = %.2f ms", m_destroyMilliseconds);

        float r = m_explosionDef.radius;
        b3Sphere sphere1 = new b3Sphere { center = b3Vec3_zero, radius = r };
        DrawWireSphere(T(m_explosionDef.position, b3Quat_identity), in sphere1, 24, MakeColor(b3_colorAqua));

        float rf = r + m_explosionDef.falloff;
        b3Sphere sphere2 = new b3Sphere { center = b3Vec3_zero, radius = rf };
        DrawWireSphere(T(m_explosionDef.position, b3Quat_identity), in sphere2, 24, MakeColor(b3_colorCornsilk));
    }

    public override void Step()
    {
        base.Step();

        int spawnStep = m_small ? 80 : 140;
        if (m_stepCount % spawnStep == 0)
        {
            DestroyBodies();
            Spawn();
        }
    }

    const bool m_small = m_isDebug;
    const int m_gridCount = m_small ? 6 : 20;
    const float m_extent = m_small ? 0.75f : 2.5f;

    b3BodyId* m_bodyIds;
    int m_bodyCount;
    b3ExplosionDef m_explosionDef;
    b3MeshData* m_gridMesh;
    float m_spawnMilliseconds;
    float m_destroyMilliseconds;
}

public unsafe class BenchmarkJunkyard : Sample
{
    public BenchmarkJunkyard(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 125.0f, b3Pos_zero);
            GetGuiDraw()->drawJoints = false;
        }

        b3Capacity capacity = default;
        GetJunkyardCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateJunkyard(m_worldId);

        SetGroundShape(GetGroundShapeId());
    }

    public override void Step()
    {
        if (m_context.pause == false || m_context.singleStep > 0)
        {
            StepJunkyard(m_worldId, m_stepCount);
        }

        base.Step();
    }
}

public unsafe class BenchmarkConvexPile : Sample
{
    public BenchmarkConvexPile(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 20.0f, 150.0f, V3(0.0f, 15.0f, 0.0f));
        }

        // Watched from 150 m out, so the settled pile sits between 100 and 180 m
        // of view depth and the guessed range stops less than halfway into it.
        m_shadowSplitFar = 180.0f;

        b3Capacity capacity = default;
        GetConvexPileCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateConvexPile(m_worldId);

        SetGroundShape(GetGroundShapeId());
    }
}

public unsafe class BenchmarkSpinner : Sample
{
    public BenchmarkSpinner(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 12.0f, 45.0f, V3(0.0f, 12.0f, 0.0f));
        }

        b3Capacity capacity = default;
        GetSpinnerCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateSpinner(m_worldId);
    }

    public override void Dispose()
    {
        DestroySpinner();
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        DrawTextLine("spinner angle = %.2f", GetSpinnerAngle());
    }
}

public unsafe class BenchmarkSleep : Sample
{
    public BenchmarkSleep(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(-10.0f, 25.0f, 100.0f, V3(0.0f, 3.0f, 0.0f));
        }

        b3Capacity capacity = default;
        GetSleepCapacity(ref capacity);
        CreateWorld(&capacity);

        CreateSleep(m_worldId);
        SetGroundShape(GetGroundShapeId());
    }

    public override void Step()
    {
        if (m_context.pause == false || m_context.singleStep > 0)
        {
            StepSleep(m_worldId, m_stepCount);
        }

        base.Step();
    }
}

#if BOX3D_INTERNAL_BENCHMARKS

// GJK versus SAT on hull pairs held inside the speculative margin. Times are per query and smoothed over frames.
public unsafe class BenchmarkSeparatingAxis : Sample
{
    public BenchmarkSeparatingAxis(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 4.0f, b3Pos_zero);
        }

        m_data = CreateSatBenchmark((SatHullType)m_typeA, (SatHullType)m_typeB);
    }

    public override void Dispose()
    {
        DestroySatBenchmark(m_data);
        base.Dispose();
    }

    public override bool HasSolverControls() => false;

    public override bool HasProfile() => false;

    static readonly string[] s_hullNames = { "Complex", "Rock", "Cylinder" };

    public override bool DrawControls()
    {
        string[] hullNames = s_hullNames;
        B3_ASSERT(hullNames.Length == (int)SatHullType.satHull_count);

        UI.PushItemWidth(8.0f * UI.GetFontSize());

        bool changed = UI.Combo("Hull A", ref m_typeA, hullNames, hullNames.Length);
        changed = UI.Combo("Hull B", ref m_typeB, hullNames, hullNames.Length) || changed;
        if (changed)
        {
            DestroySatBenchmark(m_data);
            m_data = CreateSatBenchmark((SatHullType)m_typeA, (SatHullType)m_typeB);
            m_resetAverage = true;
        }

        m_resetAverage = UI.Checkbox("Inscribed Sphere", ref m_inscribedSphere) || m_resetAverage;
        m_resetAverage = UI.Checkbox("Warm Start GJK", ref m_warmStart) || m_resetAverage;
        UI.SliderInt("Pair", ref m_pairIndex, 0, SAT_PAIR_COUNT - 1);

        UI.PopItemWidth();
        return true;
    }

    public override void Render()
    {
        b3Transform transformB = m_data->transforms[m_pairIndex];
        b3WorldTransform worldA = b3MakeWorldTransform(b3Transform_identity);
        b3WorldTransform worldB = b3MakeWorldTransform(transformB);

        DrawHull(worldA, in *m_data->hullA, MakeColor(b3_colorGreen));
        DrawHull(worldB, in *m_data->hullB, MakeColor(b3_colorCyan));

        b3DistanceInput input = default;
        input.proxyA = new b3ShapeProxy { points = b3GetHullPoints(m_data->hullA), count = m_data->hullA->vertexCount, radius = 0.0f };
        input.proxyB = new b3ShapeProxy { points = b3GetHullPoints(m_data->hullB), count = m_data->hullB->vertexCount, radius = 0.0f };
        input.transform = transformB;
        input.useRadii = false;

        b3SimplexCache cache = default;
        b3DistanceOutput output = b3ShapeDistance(in input, &cache, null, 0);

        b3Pos pA = b3TransformWorldPoint(worldA, output.pointA);
        b3Pos pB = b3TransformWorldPoint(worldA, output.pointB);
        DrawPoint(pA, 8.0f, MakeColor(b3_colorRed));
        DrawPoint(pB, 8.0f, MakeColor(b3_colorYellow));
        DrawLine(pA, pB, MakeColor(b3_colorWhite));

        base.Render();
    }

    public override void Step()
    {
        EnableSatInscribedSphere(m_data, m_inscribedSphere);

        int repeatCount = m_isDebug ? 1 : 10;
        SatBenchmarkResult result = RunSatBenchmark(m_data, repeatCount, m_warmStart);

        float scale = 1000.0f / result.queryCount;
        float distanceTime = scale * result.distanceMs;
        float satTime = scale * result.satMs;

        if (m_resetAverage)
        {
            m_distanceTime = distanceTime;
            m_satTime = satTime;
            m_resetAverage = false;
        }
        else
        {
            float alpha = 0.05f;
            m_distanceTime = b3LerpFloat(m_distanceTime, distanceTime, alpha);
            m_satTime = b3LerpFloat(m_satTime, satTime, alpha);
        }

        DrawTextLine("pairs = %d, queries per frame = %d", SAT_PAIR_COUNT, result.queryCount);
        DrawTextLine("GJK (us) = %.3f, iterations = %.2f", m_distanceTime, result.averageIterations);
        DrawTextLine("SAT (us) = %.3f", m_satTime);
        DrawTextLine("SAT / GJK = %.2f", m_satTime / m_distanceTime);
        DrawTextLine("target dist = %.4f, avg dist = %.4f, avg sep = %.4f", m_data->targetDistance,
                     result.averageDistance, result.averageSeparation);

        if (result.earlyReturnCount > 0)
        {
            DrawTextLine("SAT early returns = %d", result.earlyReturnCount);
        }

        base.Step();
    }

    SatBenchmarkData* m_data;
    int m_typeA = (int)SatHullType.satHull_complex;
    int m_typeB = (int)SatHullType.satHull_complex;
    int m_pairIndex = 0;
    bool m_inscribedSphere = true;
    bool m_warmStart = false;
    bool m_resetAverage = true;
    float m_distanceTime = 0.0f;
    float m_satTime = 0.0f;
}

#endif

static class SampleBenchmarkRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Benchmark", "Large Pyramid", c => new BenchmarkLargePyramid(c));
        SampleRegistry.RegisterSample("Benchmark", "Wide Pyramid", c => new BenchmarkWidePyramid(c));
        SampleRegistry.RegisterSample("Benchmark", "Many Pyramids", c => new BenchmarkManyPyramids(c));
        SampleRegistry.RegisterSample("Benchmark", "Rain", c => new BenchmarkRain(c));
        SampleRegistry.RegisterSample("Benchmark", "Joint Grid", c => new BenchmarkJointGrid(c));
        SampleRegistry.RegisterSample("Benchmark", "Falling Boxes", c => new FallingBoxes(c));
        SampleRegistry.RegisterSample("Benchmark", "Candy Cups", c => new CandyCups(c));
        SampleRegistry.RegisterSample("Benchmark", "Explosion", c => new BenchmarkExplosion(c));
        SampleRegistry.RegisterSample("Benchmark", "Height Field", c => new BenchmarkHeightField(c));
        SampleRegistry.RegisterSample("Benchmark", "Falling Trees", c => new BenchmarkFallingTrees(c));
        SampleRegistry.RegisterSample("Benchmark", "Mesh Drop", c => new BenchmarkMeshDrop(c));
        SampleRegistry.RegisterSample("Benchmark", "Village", c => new BenchmarkVillage(c));
        SampleRegistry.RegisterSample("Benchmark", "Sensor", c => new BenchmarkSensor(c));
        SampleRegistry.RegisterSample("Benchmark", "Washer", c => new BenchmarkWasher(c));
        SampleRegistry.RegisterSample("Benchmark", "Large World", c => new BenchmarkLargeWorld(c));
        SampleRegistry.RegisterSample("Benchmark", "Hull", c => new BenchmarkHull(c));
        SampleRegistry.RegisterSample("Benchmark", "Chains", c => new BenchmarkChains(c));
        SampleRegistry.RegisterSample("Benchmark", "Destruction", c => new BenchmarkDestruction(c));
        SampleRegistry.RegisterSample("Benchmark", "Junkyard", c => new BenchmarkJunkyard(c));
        SampleRegistry.RegisterSample("Benchmark", "Convex Pile", c => new BenchmarkConvexPile(c));
        SampleRegistry.RegisterSample("Benchmark", "Spinner", c => new BenchmarkSpinner(c));
        SampleRegistry.RegisterSample("Benchmark", "Sleep", c => new BenchmarkSleep(c));
#if BOX3D_INTERNAL_BENCHMARKS
        SampleRegistry.RegisterSample("Benchmark", "SAT vs GJK", c => new BenchmarkSeparatingAxis(c));
#endif
    }
#pragma warning restore CA2255
}
