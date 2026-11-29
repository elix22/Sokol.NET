// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_continuous.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Continuous;

public unsafe class ThinWall : Sample
{
    public ThinWall(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 30.0f, b3Pos_zero);
        }

        AddGroundBox(40.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position = V3(0.0f, 10.0f, 0.0f);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 90.0f * B3_DEG_TO_RAD);
        b3BodyId wallId = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull wallBox = b3MakeBoxHull(10.0f, 0.1f, 10.0f);
        b3CreateHullShape(wallId, in shapeDef, in wallBox._base);

        bodyDef.type = b3_dynamicBody;
        bodyDef.rotation = b3Quat_identity;
        shapeDef.baseMaterial.rollingResistance = 0.1f;

        bodyDef.position = V3(-5.0f, 10.0f, 20.0f);
        bodyDef.linearVelocity = V3(0.0f, 0.0f, -180.0f);
        bodyDef.angularVelocity = V3(20.0f, 0.0f, 0.0f);
        b3BodyId sphereBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.1f };
        b3CreateSphereShape(sphereBodyId, in shapeDef, in sphere);

        bodyDef.position = V3(0.0f, 10.0f, 20.0f);
        bodyDef.linearVelocity = V3(0.0f, 0.0f, -180.0f);
        bodyDef.angularVelocity = V3(20.0f, -5.0f, 0.0f);
        b3BodyId capsuleBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3Capsule capsule = new b3Capsule { center1 = V3(-0.3f, 0.0f, 0.0f), center2 = V3(0.3f, 0.0f, 0.0f), radius = 0.1f };
        b3CreateCapsuleShape(capsuleBodyId, in shapeDef, in capsule);

        bodyDef.position = V3(5.0f, 10.0f, 20.0f);
        bodyDef.linearVelocity = V3(0.0f, 0.0f, -180.0f);
        bodyDef.angularVelocity = V3(20.0f, 5.0f, 0.0f);
        b3BodyId boxBodyId = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull box = b3MakeBoxHull(0.4f, 0.1f, 0.1f);
        b3CreateHullShape(boxBodyId, in shapeDef, in box._base);
    }
}

public unsafe class BounceHouse : Sample
{
    public BounceHouse(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 45.0f, 50.0f, b3Pos_zero);
        }

        AddGroundBox(10.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();

        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        {
            b3Transform transform = T(V3(10.0f, 5.0f, 0.0f), b3Quat_identity);
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 10.0f, transform);
            b3CreateHullShape(groundBodyId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform = T(V3(-10.0f, 5.0f, 0.0f), b3Quat_identity);
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 10.0f, transform);
            b3CreateHullShape(groundBodyId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform = T(V3(0.0f, 5.0f, -10.0f), b3Quat_identity);
            b3BoxHull wallBox = b3MakeTransformedBoxHull(10.0f, 5.0f, 0.1f, transform);
            b3CreateHullShape(groundBodyId, in shapeDef, in wallBox._base);
        }

        {
            b3Transform transform = T(V3(0.0f, 5.0f, 10.0f), b3Quat_identity);
            b3BoxHull wallBox = b3MakeTransformedBoxHull(10.0f, 5.0f, 0.1f, transform);
            b3CreateHullShape(groundBodyId, in shapeDef, in wallBox._base);
        }

        bodyDef.type = b3_dynamicBody;
        bodyDef.gravityScale = 0.0f;
        bodyDef.position = V3(-8.0f, 4.0f, 0.0f);
        bodyDef.linearVelocity = V3(120.0f, 0.0f, 120.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        shapeDef.baseMaterial.friction = 0.0f;
        shapeDef.baseMaterial.restitution = 1.0f;
        b3CreateSphereShape(bodyId, in shapeDef, in sphere);

        // This mesh tries to collide with the hulls. Not a good setup.
        m_dummyMesh = b3CreateBoxMesh(b3Vec3_zero, V3(0.8f, 0.4f, 0.4f), true);
        // b3CreateMeshShape( bodyId, &shapeDef, m_dummyMesh, b3Vec3_one );
    }

    public override void Dispose()
    {
        if (m_dummyMesh != null)
        {
            b3DestroyMesh(m_dummyMesh);
            m_dummyMesh = null;
        }
        base.Dispose();
    }

    b3MeshData* m_dummyMesh;
}

public unsafe class SpinningStick : Sample
{
    public SpinningStick(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 20.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(10.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3(0.0f, 0.5f, 0.0f);
        b3BodyId wallBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull wallBox = b3MakeBoxHull(0.125f, 0.5f, 10.0f);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateHullShape(wallBodyId, in shapeDef, in wallBox._base);

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 20.0f, 0.5f);
        bodyDef.linearVelocity = V3(0.0f, -100.0f, 0.0f);
        b3Vec3 range = V3(50.0f, 50.0f, 50.0f);
        b3Vec3 omega = RandomVec3(-range, range);
        bodyDef.angularVelocity = omega;
        Log(CFormat.Format("%f, %f, %f", omega.x, omega.y, omega.z));
        b3BodyId stickBodyId = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull stickBox = b3MakeBoxHull(2.0f, 0.1f, 0.1f);
        shapeDef.baseMaterial.rollingResistance = 0.1f;
        b3CreateHullShape(stickBodyId, in shapeDef, in stickBox._base);
    }
}

// This tests bullets and chain reactions
public unsafe class BulletVersusStack : Sample
{
    public BulletVersusStack(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(15.0f, 20.0f, 30.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(50.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, -1.0f, 0.0f);
            b3BodyId groundBodyId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Transform transform = T(V3(-1.0f, 5.0f, 0.0f), b3Quat_identity);
            b3BoxHull wallBox = b3MakeTransformedBoxHull(0.1f, 5.0f, 10.0f, transform);
            b3CreateHullShape(groundBodyId, in shapeDef, in wallBox._base);
        }

        {
            b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            for (int row = 0; row < 10; ++row)
            {
                bodyDef.position = V3(0.0f, 0.5f + 1.1f * row, 0.0f);
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
        }

        m_bulletId = b3_nullBodyId;
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_bulletId))
        {
            b3DestroyBody(m_bulletId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.isBullet = true;
        bodyDef.position = V3(20.5f, 5.5f, 0.0f);
        bodyDef.linearVelocity = V3(-500.0f, 0.0f, 0.0f);
        m_bulletId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density *= 10.0f;
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
        b3CreateSphereShape(m_bulletId, in shapeDef, in sphere);
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (key == KEY_L)
        {
            Launch();
        }
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        if (UI.Button("Launch"))
        {
            Launch();
        }

        UI.PopItemWidth();

        return true;
    }

    b3BodyId m_bulletId;
}

public unsafe class NeedleMesh : Sample
{
    public NeedleMesh(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 4.0f, V3(0.0f, 1.2f, 0.0f));
        }

        int slices = 8;
        m_needle1 = CreateNeedle(0.99f, 0.1f, V3(0.2f, 0.0f, 0.2f), slices);
        m_needle2 = CreateNeedle(1.01f, 0.1f, V3(0.2f, 0.0f, -0.2f), slices);
        m_needle3 = CreateNeedle(0.98f, 0.1f, V3(-0.2f, 0.0f, -0.2f), slices);
        m_needle4 = CreateNeedle(1.02f, 0.1f, V3(-0.2f, 0.0f, 0.2f), slices);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(groundBodyId, in shapeDef, in *m_needle1, b3Vec3_one);
        b3CreateMeshShape(groundBodyId, in shapeDef, in *m_needle2, b3Vec3_one);
        b3CreateMeshShape(groundBodyId, in shapeDef, in *m_needle3, b3Vec3_one);
        b3CreateMeshShape(groundBodyId, in shapeDef, in *m_needle4, b3Vec3_one);

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 5.0f, 0.0f);
        bodyDef.linearVelocity = V3(0.0f, -10.0f, 0.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull box = b3MakeBoxHull(0.3f, 0.01f, 0.3f);
        b3CreateHullShape(bodyId, in shapeDef, in box._base);
    }

    public override void Dispose()
    {
        if (m_needle1 != null)
        {
            b3DestroyMesh(m_needle4);
            b3DestroyMesh(m_needle3);
            b3DestroyMesh(m_needle2);
            b3DestroyMesh(m_needle1);
            m_needle1 = m_needle2 = m_needle3 = m_needle4 = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        DrawGroundGrid(10);
        base.Render();
    }

    b3MeshData* CreateNeedle(float height, float radius, b3Vec3 center, int slices)
    {
        // Vertices
        int vertexCount = slices + 1;
        b3Vec3* vertices = (b3Vec3*)NativeMemory.Alloc((nuint)(vertexCount * sizeof(b3Vec3)));
        B3_ASSERT(vertices != null);

        float alpha = 0.0f;
        float deltaAlpha = 2.0f * B3_PI / slices;

        vertices[0] = V3(0.0f, height, 0.0f) + center;
        for (int index = 1; index < vertexCount; ++index)
        {
            b3CosSin cs = b3ComputeCosSin(alpha);
            vertices[index] = V3(radius * cs.cosine, 0.0f, radius * cs.sine) + center;
            alpha += deltaAlpha;
        }

        // Indices
        int triangleCount = slices;
        int* indexBase = (int*)NativeMemory.Alloc((nuint)(3 * triangleCount * sizeof(int)));
        B3_ASSERT(indexBase != null);

        int index1 = vertexCount - 1;
        for (int index = 0; index < triangleCount; ++index)
        {
            int index2 = index + 1;
            indexBase[3 * index + 0] = 0;
            indexBase[3 * index + 1] = index2;
            indexBase[3 * index + 2] = index1;
            index1 = index2;
        }

        b3MeshDef def = default;
        def.vertexCount = vertexCount;
        def.vertices = vertices;
        def.triangleCount = triangleCount;
        def.indices = indexBase;
        def.useMedianSplit = true;

        // C: b3CreateMesh( &def, nullptr, 0 )
        b3MeshData* data = b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);

        NativeMemory.Free(vertices);
        NativeMemory.Free(indexBase);

        return data;
    }

    b3MeshData* m_needle1;
    b3MeshData* m_needle2;
    b3MeshData* m_needle3;
    b3MeshData* m_needle4;
#pragma warning disable CS0169 // unused in the C sample too
    b3HullData* mConvex;
#pragma warning restore CS0169
}

// The rough wave has bumps smaller than the bodies, so a mesh contact reaches the manifold cap. Registered
// a second time as Rough Mesh Drop with that wave on.
public unsafe class MeshDrop : Sample
{
    public MeshDrop(SampleContext context, bool rough) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, rough ? 12.0f : 20.0f, b3Pos_zero);
            GetGuiDraw()->forceScale = 0.1f;
        }

        m_settings = GetDefaultMeshDropSettings();
        m_settings.rough = rough;
        m_settings.amplitude = GetMeshDropDefaultAmplitude(rough);
        m_groundId = b3_nullBodyId;
        m_groundMesh = null;
        CreateGround();

        for (int i = 0; i < MESH_DROP_BODY_COUNT; ++i)
        {
            m_bodies[i] = b3_nullBodyId;
        }

        m_cylinder = CreateMeshDropCylinder();
        m_seed = 0;
        m_runCount = 0;
        m_failure = false;
        m_autoGenerate = false;
        m_stepWhilePaused = true;

        Generate();
    }

    public override void Dispose()
    {
        if (m_cylinder != null)
        {
            b3DestroyHull(m_cylinder);
            m_cylinder = null;
        }
        if (m_groundMesh != null)
        {
            b3DestroyMesh(m_groundMesh);
            m_groundMesh = null;
        }
        base.Dispose();
    }

    void CreateGround()
    {
        if (B3_IS_NON_NULL(m_groundId))
        {
            b3DestroyBody(m_groundId);
            m_groundId = b3_nullBodyId;
        }

        if (m_groundMesh != null)
        {
            b3DestroyMesh(m_groundMesh);
            m_groundMesh = null;
        }

        m_groundMesh = CreateMeshDropMesh(m_settings);
        m_groundId = CreateMeshDropGround(m_worldId, m_groundMesh, m_settings);
    }

    void Generate()
    {
        for (int i = 0; i < MESH_DROP_BODY_COUNT; ++i)
        {
            if (B3_IS_NULL(m_bodies[i]))
            {
                continue;
            }

            b3DestroyBody(m_bodies[i]);
            m_bodies[i] = b3_nullBodyId;
        }

        // A non-zero seed replays a generation reported by the mesh_soak tool
        m_seed = m_replaySeed != 0 ? m_replaySeed : (uint)b3GetTicks();

        m_runCount += 1;
        m_stepCount = 0;
        Log(CFormat.Format("run %d seed %u", m_runCount, m_seed));

        MeshDropSettings settings = m_settings;
        if (m_solo[0] >= 0 && m_solo[1] >= 0)
        {
            settings.soloIndex = MESH_DROP_GRID_COUNT * m_solo[0] + m_solo[1];
        }

        fixed (b3BodyId* bodies = m_bodies)
        {
            CreateMeshDropBodies(m_worldId, settings, m_seed, m_cylinder, bodies);
        }
        ResetMeshDropDepth(ref m_depth, settings, m_cylinder);
    }

    public override bool DrawControls()
    {
        int shapeType = (int)m_settings.shape;
        if (UI.Combo("Type", ref shapeType, g_meshDropShapeNames, (int)e_meshDropShapeCount))
        {
            m_stepCount = 0;
            m_settings.shape = (MeshDropShape)shapeType;
            Generate();
        }

        if (UI.Checkbox("Rough", ref m_settings.rough))
        {
            m_settings.amplitude = GetMeshDropDefaultAmplitude(m_settings.rough);
            CreateGround();
            Generate();
        }

        // The rough mesh is slow to build, so wait for the slider to settle
        float maxAmplitude = m_settings.rough ? 0.05f : 1.0f;
        bool amplitudeChanged = UI.SliderFloat("Amplitude", ref m_settings.amplitude, 0.0f, maxAmplitude, "%.3f");
        if (m_settings.rough ? UI.IsItemDeactivatedAfterEdit() : amplitudeChanged)
        {
            CreateGround();
            Generate();
        }

        if (UI.Checkbox("Collide", ref m_settings.collide))
        {
            Generate();
        }

        // C: ImGui::InputScalar( "Seed", ImGuiDataType_U32, &m_replaySeed ). The facade's number input holds a
        // float, which cannot keep every 32 bit seed, so the seed is edited as text and parsed as a uint.
        // The text input shows no caption, so the label goes in front of it.
        UI.Text("Seed");
        UI.SameLine();
        if (UI.InputText("Seed", ref m_replaySeedText))
        {
            m_replaySeed = uint.TryParse(m_replaySeedText.Trim(), out uint seed) ? seed : 0;
        }

        // Drop only the body at these indices, -1 for all
        // C: ImGui::InputInt2( "Solo", m_solo ) - two inputs on one line
        bool soloChanged = UI.InputInt("Solo##0", ref m_solo[0]);
        UI.SameLine();
        soloChanged = UI.InputInt("##Solo1", ref m_solo[1]) || soloChanged;
        if (soloChanged)
        {
            m_solo[0] = b3ClampInt(m_solo[0], -1, MESH_DROP_GRID_COUNT - 1);
            m_solo[1] = b3ClampInt(m_solo[1], -1, MESH_DROP_GRID_COUNT - 1);
        }

        if (UI.Button("Generate"))
        {
            Generate();
        }

        if (UI.Button("Auto Generate"))
        {
            m_autoGenerate = !m_autoGenerate;
            m_stepCount = 0;
        }

        return true;
    }

    public override void Step()
    {
        int stepCount = m_stepCount;
        base.Step();

        if (m_stepCount != stepCount)
        {
            UpdateMeshDropDepth(m_worldId, ref m_depth);
        }

        {
            PickRay pickRay = m_camera.BuildPickRay(m_context.mouseX, m_context.mouseY);

            b3RayResult result =
                b3World_CastRayClosest(m_worldId, pickRay.origin, pickRay.translation, b3DefaultQueryFilter());

            if (result.hit)
            {
                b3BodyId bodyId = b3Shape_GetBody(result.shapeId);
                int index = GetMeshDropBodyIndex(b3Body_GetUserData(bodyId));
                if (index >= 0)
                {
                    DrawTextLine("indices: (%d, %d)", index / MESH_DROP_GRID_COUNT, index % MESH_DROP_GRID_COUNT);
                }
            }
        }

        DrawTextLine("seed %u", m_seed);

        // The last bucket is the cap, so it holds every contact that was reduced
        b3Counters counters = b3World_GetCounters(m_worldId);
        int contactCount = 0;
        for (int i = 0; i < B3_MAX_MANIFOLDS; ++i)
        {
            contactCount += counters.manifoldCounts[i];
        }
        DrawTextLine("contacts at the manifold cap: %d of %d", counters.manifoldCounts[B3_MAX_MANIFOLDS - 1],
                     contactCount);

        if (m_depth.maxIndex >= 0)
        {
            int index = m_depth.maxIndex;
            DrawTextLine("deepest: (%d, %d) %.1f slop at step %d", index / MESH_DROP_GRID_COUNT,
                         index % MESH_DROP_GRID_COUNT, m_depth.maxDepth / B3_LINEAR_SLOP, m_depth.maxStep);
        }

        float tunnelHeight = GetMeshDropTunnelHeight();
        for (int i = 0; i < MESH_DROP_BODY_COUNT && m_failure == false; i += 1)
        {
            b3BodyId bodyId = m_bodies[i];
            if (B3_IS_NULL(bodyId))
            {
                continue;
            }

            b3Pos massCenter = b3Body_GetWorldCenter(bodyId);
            if (massCenter.y < tunnelHeight)
            {
                Log(CFormat.Format("index1: %d - index2: %d", i / MESH_DROP_GRID_COUNT, i % MESH_DROP_GRID_COUNT));
                Log(CFormat.Format("(%6.2f, %6.2f, %6.2f)", massCenter.x, massCenter.y, massCenter.z));
                m_context.pause = true;
                m_failure = true;
                m_autoGenerate = false;
            }
        }

        if (m_autoGenerate)
        {
            b3BodyEvents bodyEvents = b3World_GetBodyEvents(m_worldId);
            if (bodyEvents.moveCount == 0)
            {
                Generate();
            }

            float timeStep = 0.0f;
            if (m_context.pause == false || m_context.singleStep > 0)
            {
                timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
                m_context.singleStep = b3MaxInt(0, m_context.singleStep - 1);
            }

            // Many steps
            if (timeStep > 0.0f)
            {
                int n = 20;
                for (int i = 0; i < n; ++i)
                {
                    b3World_Step(m_worldId, timeStep, m_context.subStepCount);
                    UpdateMeshDropDepth(m_worldId, ref m_depth);
                }

                m_stepCount += n;
            }

            if (m_stepCount > GetMeshDropStepLimit(m_settings.shape))
            {
                m_context.pause = true;
                m_failure = true;
                m_autoGenerate = false;
            }
        }
    }

    MeshDropSettings m_settings;
    MeshDropDepth m_depth;
    b3MeshData* m_groundMesh;
    b3BodyId m_groundId;
    b3HullData* m_cylinder;
    b3BodyId[] m_bodies = new b3BodyId[MESH_DROP_BODY_COUNT];
    uint m_seed;
    int m_runCount;
    bool m_failure;
    bool m_autoGenerate;
    uint m_replaySeed = 0;
    string m_replaySeedText = "0";
    int[] m_solo = { -1, -1 };
}

// This sample shows that clustering based on the manifold normal can lead to clipping and/or tunneling.
public unsafe class HumpMesh : Sample
{
    public HumpMesh(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 25.0f, 10.0f, V3(0.0f, 1.2f, 0.0f));
        }

        AddGroundBox(20.0f);

        m_hump = CreateHump(8.0f);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundBodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(groundBodyId, in shapeDef, in *m_hump, b3Vec3_one);

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, 5.0f, 0.0f);
        bodyDef.linearVelocity = V3(0.0f, -50.0f, 0.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull box = b3MakeBoxHull(0.5f, 0.05f, 1.0f);
        b3CreateHullShape(bodyId, in shapeDef, in box._base);
    }

    public override void Dispose()
    {
        if (m_hump != null)
        {
            b3DestroyMesh(m_hump);
            m_hump = null;
        }
        base.Dispose();
    }

    b3MeshData* CreateHump(float cellWidth)
    {
        // Vertices
        b3Vec3* vertices = stackalloc b3Vec3[6];

        int index = 0;
        float x = -0.5f * cellWidth;
        for (int ix = 0; ix <= 1; ++ix)
        {
            float z = -cellWidth;
            for (int iz = 0; iz <= 2; ++iz)
            {
                vertices[index] = V3(x, 0.0f, z);
                if (iz == 1)
                {
                    vertices[index].y = 0.05f * cellWidth;
                }
                z += cellWidth;
                index += 1;
            }
            x += cellWidth;
        }
        B3_ASSERT(index == 6);

        int triangleCount = 4;
        int* indices = stackalloc int[3 * 4];

        index = 0;
        for (int ix = 0; ix < 1; ++ix)
        {
            for (int iz = 0; iz < 2; ++iz)
            {
                int index1 = iz + 3 * ix;
                int index2 = index1 + 1;
                int index3 = index2 + 3;
                int index4 = index3 - 1;

                B3_ASSERT(index1 < 6);
                B3_ASSERT(index2 < 6);
                B3_ASSERT(index3 < 6);
                B3_ASSERT(index4 < 6);

                indices[index + 0] = index1;
                indices[index + 1] = index2;
                indices[index + 2] = index3;

                indices[index + 3] = index3;
                indices[index + 4] = index4;
                indices[index + 5] = index1;

                index += 6;
            }
        }
        B3_ASSERT(index == 3 * triangleCount);

        b3MeshDef def = default;
        def.vertexCount = 6;
        def.vertices = vertices;
        def.triangleCount = 4;
        def.indices = indices;
        def.useMedianSplit = true;
        def.identifyEdges = true;

        // C: b3CreateMesh( &def, nullptr, 0 )
        b3MeshData* meshData = b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);
        return meshData;
    }

    b3MeshData* m_hump;
}

public unsafe class IsFast : Sample
{
    public IsFast(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 50.0f, V3(0.0f, 15.0f, 0.0f));
        }

        AddGroundBox(40.0f);

        b3BoxHull box = b3MakeBoxHull(0.5f, 10.0f, 0.5f);
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -9.5f, 0.0f), center2 = V3(0.0f, 9.5f, 0.0f), radius = 0.5f };

        bool useCapsule = false;

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-12.0f, 20.0f, 0.0f);
            bodyDef.gravityScale = 0.0f;
            bodyDef.angularVelocity = V3(0.0f, 0.0f, 4.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (useCapsule)
            {
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
            else
            {
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 20.0f, 0.0f);
            bodyDef.gravityScale = 0.0f;
            bodyDef.angularVelocity = V3(0.0f, 4.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (useCapsule)
            {
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
            else
            {
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(12.0f, 20.0f, 0.0f);
            bodyDef.gravityScale = 0.0f;
            bodyDef.angularVelocity = V3(4.0f, 0.0f, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if (useCapsule)
            {
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
            else
            {
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
        }
    }
}

// CCD versus a dense mesh can stall the solver. CCD does an AABB query so it considers
// along the sweep.
public unsafe class Stall : Sample
{
    public Stall(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(130.0f, 15.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(500.0f);

        {
            m_mesh = b3CreateTorusMesh(200, 200, 2.0f, 1.0f);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "torus";
            bodyDef.position.y = 2.0f;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateMeshShape(bodyId, in shapeDef, in *m_mesh, b3Vec3_one);
        }

        Launch();
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_bulletId))
        {
            b3DestroyBody(m_bulletId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.isBullet = true;
        bodyDef.name = "rock";
        bodyDef.position = V3(0.0f, 1.0f, -10.0f);
        // This exceeds the default maximum speed.
        bodyDef.linearVelocity = V3(0.0f, 0.0f, 600.0f);
        bodyDef.angularVelocity = V3(0.0f, 0.0f, 20.0f);
        m_bulletId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3HullData* rock = b3CreateRock(0.25f);
        b3CreateHullShape(m_bulletId, in shapeDef, in *rock);
        b3DestroyHull(rock);
    }

    public override bool DrawControls()
    {
        if (UI.Button("Launch"))
        {
            Launch();
        }

        return true;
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

    b3MeshData* m_mesh = null;
    b3BodyId m_bulletId = b3_nullBodyId;
}

// This shows how adjusting the CCD safety factor can engage continuous collision at
// lower speeds to avoid the slight overlap that happens with discrete collision detection.
// The best way to run this sample is:
// 1. press pause (P)
// 2. restart (R) or press the Drop button
// 3. then single step (.)
// Then look at the metrics and overlap. The shape is drawn orange while it is using
// continuous collision detection.
public unsafe class SafetyFactor : Sample
{
    public SafetyFactor(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 3.0f, 8.0f, V3(0.0f, 1.0f, 0.0f));
        }

        AddGroundBox(20.0f);

        m_bodyId = b3_nullBodyId;
        m_extent = 0.5f;
        m_height = 0.3f;
        m_safetyFactor = 0.1f;
        m_overlap = 0.0f;

        Launch();
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_bodyId))
        {
            b3DestroyBody(m_bodyId);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(0.0f, m_height + m_extent, 0.0f);
        bodyDef.safetyFactor = m_safetyFactor;
        m_bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(m_extent, m_extent, m_extent);
        b3CreateHullShape(m_bodyId, in shapeDef, in box._base);

        m_overlap = 0.0f;
    }

    public override void Step()
    {
        base.Step();

        if (m_didStep)
        {
            // Contacts are computed at the beginning of the step, so the manifold holds the initial separation.
            b3ContactData data;
            int count = b3Body_GetContactData(m_bodyId, &data, 1);
            if (count == 1)
            {
                for (int i = 0; i < data.manifoldCount; ++i)
                {
                    b3Manifold* manifold = data.manifolds + i;
                    for (int j = 0; j < manifold->pointCount; ++j)
                    {
                        m_overlap = b3MaxFloat(m_overlap, -manifold->points[j].separation);
                    }
                }
            }
        }

        // The overlap line sits below the ground surface, so dash it where the ground hides it
        DrawLineEx(V3(-3.0f, -m_overlap, 0.0f), V3(3.0f, -m_overlap, 0.0f), MakeColor(b3_colorRed),
                   DEFAULT_LINE_THICKNESS_PX, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DASHED);

        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        float motion = timeStep * b3Length(b3Body_GetLinearVelocity(m_bodyId));

        DrawTextLine("actual movement = %.3f m", motion);
        DrawTextLine("fast movement = %.3f m", m_safetyFactor * m_extent);
        DrawTextLine("overlap = %.4f m", m_overlap);
    }

    public override bool DrawControls()
    {
        bool changed = false;

        UI.PushItemWidth(10.0f * UI.GetFontSize());
        changed |= UI.SliderFloat("Height", ref m_height, 0.0f, 2.0f, "%.2f");
        changed |= UI.SliderFloat("Safety", ref m_safetyFactor, 0.0f, 1.0f, "%.2f");
        UI.PopItemWidth();

        if (UI.Button("Drop") || changed)
        {
            Launch();
        }

        return true;
    }

    b3BodyId m_bodyId;
    float m_extent;
    float m_height;
    float m_safetyFactor;
    float m_overlap;
}

static class SampleContinuousRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Continuous", "Thin Wall", c => new ThinWall(c));
        SampleRegistry.RegisterSample("Continuous", "Bounce House", c => new BounceHouse(c));
        SampleRegistry.RegisterSample("Continuous", "Spinning Stick", c => new SpinningStick(c));
        SampleRegistry.RegisterSample("Continuous", "Bullet vs Stack", c => new BulletVersusStack(c));
        SampleRegistry.RegisterSample("Continuous", "Needle Mesh", c => new NeedleMesh(c));
        SampleRegistry.RegisterSample("Continuous", "Mesh Drop", c => new MeshDrop(c, false));
        SampleRegistry.RegisterSample("Continuous", "Rough Mesh Drop", c => new MeshDrop(c, true));
        SampleRegistry.RegisterSample("Continuous", "Hump Mesh", c => new HumpMesh(c));
        SampleRegistry.RegisterSample("Continuous", "Is Fast", c => new IsFast(c));
        SampleRegistry.RegisterSample("Continuous", "Stall", c => new Stall(c));
        SampleRegistry.RegisterSample("Continuous", "Safety Factor", c => new SafetyFactor(c));
    }
#pragma warning restore CA2255
}
