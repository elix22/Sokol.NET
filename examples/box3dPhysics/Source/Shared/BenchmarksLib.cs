// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/benchmarks.h + benchmarks.c (Box3D samples).
// This allows benchmarks to be tested on the benchmark app and also visualized in the samples app.

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3BodyType;

namespace Box3DSamples;

public struct VillageCast
{
    public b3Pos origin;
    public b3Pos point;
    public b3Vec3 normal;
    public float fraction;
    public bool hit;
}

// The sphere casts from the latest village step, for drawing
public unsafe struct VillageCurtain
{
    public VillageCast* casts;
    public int castCount;
    public b3Vec3 translation;
    public float radius;
}

public static unsafe class BenchmarksLib
{
    // The native library is a release build, and Sample.m_isDebug is false: full-size scenes in every build
    private const bool BENCHMARK_DEBUG = false;

    public const int VILLAGE_STEP_COUNT = 600;

    private static b3ShapeId g_groundShapeId = default;

    // This is used by the sample app to draw a ground grid. Should only
    // be used for box hulls.
    public static b3ShapeId GetGroundShapeId()
    {
        return g_groundShapeId;
    }

    public static void ResetGroundShapeId()
    {
        g_groundShapeId = b3_nullShapeId;
    }

    public static void CreateJointGrid( b3WorldId worldId )
    {
        b3World_EnableSleeping( worldId, false );

        int n = BENCHMARK_DEBUG ? 10 : 100;

        // Allocate to avoid huge stack usage
        b3BodyId* bodies = (b3BodyId*)NativeMemory.Alloc( (nuint)( n * n * sizeof( b3BodyId ) ) );
        int index = 0;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.filter.categoryBits = 2;
        shapeDef.filter.maskBits = ~2u;

        b3Sphere sphere = MakeSphere( 0.0f, 0.0f, 0.0f, 0.4f );

        b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.enableSleep = false;

        for ( int k = 0; k < n; ++k )
        {
            for ( int i = 0; i < n; ++i )
            {
                float fk = (float)k;
                float fi = (float)i;

                if ( i == 0 )
                {
                    bodyDef.type = b3_staticBody;
                }
                else
                {
                    bodyDef.type = b3_dynamicBody;
                }

                bodyDef.position = V3( fk, -fi, 0.0f );

                b3BodyId body = b3CreateBody( worldId, in bodyDef );

                b3CreateSphereShape( body, in shapeDef, in sphere );

                if ( i > 0 )
                {
                    jointDef._base.bodyIdA = bodies[index - 1];
                    jointDef._base.bodyIdB = body;
                    jointDef._base.localFrameA.p = V3( 0.0f, -0.5f, 0.0f );
                    jointDef._base.localFrameB.p = V3( 0.0f, 0.5f, 0.0f );
                    b3CreateSphericalJoint( worldId, in jointDef );
                }

                if ( k > 0 )
                {
                    jointDef._base.bodyIdA = bodies[index - n];
                    jointDef._base.bodyIdB = body;
                    jointDef._base.localFrameA.p = V3( 0.5f, 0.0f, 0.0f );
                    jointDef._base.localFrameB.p = V3( -0.5f, 0.0f, 0.0f );
                    b3CreateSphericalJoint( worldId, in jointDef );
                }

                bodies[index++] = body;
            }
        }

        NativeMemory.Free( bodies );
    }

    // The 80 block version falls over after 1000 steps.
    public static void CreateLargePyramid( b3WorldId worldId )
    {
        b3World_EnableSleeping( worldId, false );

        int baseCount = BENCHMARK_DEBUG ? 20 : 100;

        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3BoxHull groundBox = b3MakeBoxHull( 400.0f, 1.0f, 400.0f );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            g_groundShapeId = b3CreateHullShape( groundId, in groundShapeDef, in groundBox._base );
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 100.0f;

        float h = 0.5f;
        b3BoxHull box = b3MakeBoxHull( h, h, h );

        float shift = 1.0f * h;

        for ( int i = 0; i < baseCount; ++i )
        {
            float y = ( 2.0f * i + 1.0f ) * shift;

            for ( int j = i; j < baseCount; ++j )
            {
                float x = ( i + 1.0f ) * shift + 2.0f * ( j - i ) * shift - h * baseCount;

                bodyDef.position = V3( x, y, 0.0f );

                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                b3CreateHullShape( bodyId, in shapeDef, in box._base );
            }
        }
    }

    public static void CreateWidePyramid( b3WorldId worldId )
    {
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3BoxHull groundBox = b3MakeBoxHull( 100.0f, 1.0f, 100.0f );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            g_groundShapeId = b3CreateHullShape( groundId, in groundShapeDef, in groundBox._base );
        }

        const float boxSize = 2.0f;
        const float boxSeparation = 0.5f;
        const float halfBoxSize = 0.5f * boxSize;
        const int pyramidHeight = BENCHMARK_DEBUG ? 5 : 15;

        // C: float h = halfBoxSize - 0.025; (double arithmetic, then truncated)
        float h = (float)( halfBoxSize - 0.025 );
        b3BoxHull box = b3MakeBoxHull( h, h, h );
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        for ( int i = 0; i < pyramidHeight; ++i )
        {
            for ( int j = i / 2; j < pyramidHeight - ( i + 1 ) / 2; ++j )
            {
                for ( int k = i / 2; k < pyramidHeight - ( i + 1 ) / 2; ++k )
                {
                    float x = -pyramidHeight + boxSize * j + ( ( i & 1 ) != 0 ? halfBoxSize : 0.0f );
                    float y = 1.0f + ( boxSize + boxSeparation ) * i;
                    float z = -pyramidHeight + boxSize * k + ( ( i & 1 ) != 0 ? halfBoxSize : 0.0f );
                    bodyDef.position = V3( x, y, z );

                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                    b3CreateHullShape( bodyId, in shapeDef, in box._base );
                }
            }
        }
    }

    private static void CreateSmallPyramid( b3WorldId worldId, int baseCount, float extent, float centerX, float baseZ )
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.enableSleep = false;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 100.0f;

        b3BoxHull box = b3MakeBoxHull( extent, extent, extent );

        for ( int i = 0; i < baseCount; ++i )
        {
            float y = ( 2.0f * i + 1.0f ) * extent;

            for ( int j = i; j < baseCount; ++j )
            {
                float x = ( i + 1.0f ) * extent + 2.0f * ( j - i ) * extent + centerX - 0.5f;
                bodyDef.position = V3( x, y, baseZ );

                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                b3CreateHullShape( bodyId, in shapeDef, in box._base );
            }
        }
    }

    public static void CreateManyPyramids( b3WorldId worldId )
    {
        int baseCount = 10;
        float extent = 0.5f;
        int rowCount = BENCHMARK_DEBUG ? 3 : 14;
        int columnCount = BENCHMARK_DEBUG ? 3 : 14;
        float groundExtent = extent * columnCount * ( baseCount + 1.0f );

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in bodyDef );

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeBoxHull( groundExtent, 1.0f, groundExtent );
            g_groundShapeId = b3CreateHullShape( groundId, in shapeDef, in box._base );
        }

        float baseWidth = 2.0f * extent * baseCount;
        float baseZ = -groundExtent + 2.0f * extent;
        float deltaZ = 2.0f * ( groundExtent - 2.0f * extent ) / ( rowCount - 1.0f );

        for ( int i = 0; i < rowCount; ++i )
        {
            for ( int j = 0; j < columnCount; ++j )
            {
                float centerX = -groundExtent + j * ( baseWidth + 2.0f * extent ) + 2.0f * extent;
                CreateSmallPyramid( worldId, baseCount, extent, centerX, baseZ );
            }

            baseZ += deltaZ;
        }
    }

    private const float RAIN_GRID_SIZE = 15.0f;
    private const int RAIN_LARGE_WORLD = 0;
#if true // native NDEBUG: the native library is a release build
    // RAIN_LARGE_WORLD == 1: 700 / 1
    private const int RAIN_GRID_COUNT = 10;
    private const int RAIN_GROUP_SIZE = 3;
#else
    // RAIN_LARGE_WORLD == 1: 12 / 1
    private const int RAIN_GRID_COUNT = 3;
    private const int RAIN_GROUP_SIZE = 2;
#endif

    [InlineArray( RAIN_GROUP_SIZE )]
    private struct RainHumans
    {
        private Human _e;
    }

    private struct Group
    {
        public RainHumans humans;
    }

    private struct RainData
    {
        public Group* groups;
        public b3MeshData* gridMesh;
        public b3MeshData* torusMesh;
        public int columnCount;
        public int columnIndex;
    }

    private static RainData g_rainData;

    public static void GetRainCapacity( ref b3Capacity capacity )
    {
        // Only the RAIN_LARGE_WORLD == 1 configuration sets capacities (C: #if RAIN_LARGE_WORLD == 1)
#if RAIN_LARGE_WORLD
#if true // native NDEBUG: the native library is a release build
        capacity.staticShapeCount = 1000 * 1024;
        capacity.dynamicShapeCount = 2 * 1024;
        capacity.staticBodyCount = 500 * 1024;
        capacity.dynamicBodyCount = 2 * 1024;
#else
        capacity.staticShapeCount = 512;
        capacity.dynamicShapeCount = 128;
        capacity.staticBodyCount = 256;
        capacity.dynamicBodyCount = 128;
#endif
#endif
    }

    public static void CreateRain( b3WorldId worldId )
    {
        g_rainData = default;

        nuint groupBytes = (nuint)( RAIN_GRID_COUNT * RAIN_GRID_COUNT * sizeof( Group ) );
        g_rainData.groups = (Group*)NativeMemory.AllocZeroed( groupBytes );

        int halfMeshGridRows = 4;
        float meshGridCellWidth = RAIN_GRID_SIZE / ( 2.0f * halfMeshGridRows );
        g_rainData.gridMesh = b3CreateGridMesh( 2 * halfMeshGridRows, 2 * halfMeshGridRows, meshGridCellWidth, 1, true );
        g_rainData.torusMesh = b3CreateTorusMesh( 16, 16, 0.25f * RAIN_GRID_SIZE, 1.0f );

        float span = RAIN_GRID_SIZE * RAIN_GRID_COUNT;
        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position.x = -0.5f * span + 0.5f * RAIN_GRID_SIZE;
        for ( int i = 0; i < RAIN_GRID_COUNT; ++i )
        {
            bodyDef.position.z = -0.5f * span + 0.5f * RAIN_GRID_SIZE;
            for ( int j = 0; j < RAIN_GRID_COUNT; ++j )
            {
                b3BodyId body = b3CreateBody( worldId, in bodyDef );
                b3CreateMeshShape( body, in shapeDef, in *g_rainData.gridMesh, b3Vec3_one );
                b3CreateMeshShape( body, in shapeDef, in *g_rainData.torusMesh, b3Vec3_one );

                bodyDef.position.z += RAIN_GRID_SIZE;
            }

            bodyDef.position.x += RAIN_GRID_SIZE;
        }

        // b3World_SetJointTuning( worldId, 60.0f, 1.0f );
    }

    public static void DestroyRain()
    {
        b3DestroyMesh( g_rainData.gridMesh );
        b3DestroyMesh( g_rainData.torusMesh );

        NativeMemory.Free( g_rainData.groups );
        g_rainData.groups = null;
    }

    public static void CreateGroup( b3WorldId worldId, int rowIndex, int columnIndex )
    {
        B3_ASSERT( rowIndex < RAIN_GRID_COUNT && columnIndex < RAIN_GRID_COUNT );

        int groupIndex = rowIndex * RAIN_GRID_COUNT + columnIndex;

        float span = RAIN_GRID_COUNT * RAIN_GRID_SIZE;
        float groupDistance = 1.0f * span / RAIN_GRID_COUNT;

        b3Pos position;
        position.x = -0.5f * span + groupDistance * ( columnIndex + 0.5f );
        position.y = 20.0f;
        position.z = -0.5f * span + groupDistance * ( rowIndex + 0.5f );

        float frictionTorque = 5.0f;
        float hertz = 1.0f;
        float dampingRatio = 0.7f;
        bool colorize = false;

        for ( int i = 0; i < RAIN_GROUP_SIZE; ++i )
        {
            ref Human human = ref g_rainData.groups[groupIndex].humans[i];
            CreateHuman( ref human, worldId, position, frictionTorque, hertz, dampingRatio, groupIndex, null, colorize );
            position.x += 0.75f;
        }
    }

    public static void DestroyGroup( int rowIndex, int columnIndex )
    {
        B3_ASSERT( rowIndex < RAIN_GRID_COUNT && columnIndex < RAIN_GRID_COUNT );

        int groupIndex = rowIndex * RAIN_GRID_COUNT + columnIndex;

        for ( int i = 0; i < RAIN_GROUP_SIZE; ++i )
        {
            DestroyHuman( ref g_rainData.groups[groupIndex].humans[i] );
        }
    }

    public static void StepRain( b3WorldId worldId, int stepCount )
    {
        int delay = BENCHMARK_DEBUG ? 0x7F : 0x2F;
        int increment = RAIN_LARGE_WORLD != 0 ? 100 : 1;

        if ( ( stepCount & delay ) == 0 )
        {
            if ( g_rainData.columnCount < RAIN_GRID_COUNT )
            {
                for ( int i = 0; i < RAIN_GRID_COUNT; i += increment )
                {
                    CreateGroup( worldId, i, g_rainData.columnCount );
                }

                g_rainData.columnCount = b3MinInt( g_rainData.columnCount + increment, RAIN_GRID_COUNT );
            }
            else
            {
                for ( int i = 0; i < RAIN_GRID_COUNT; i += increment )
                {
                    DestroyGroup( i, g_rainData.columnIndex );
                    CreateGroup( worldId, i, g_rainData.columnIndex );
                }

                g_rainData.columnIndex = g_rainData.columnIndex + increment;
                if ( g_rainData.columnIndex >= RAIN_GRID_COUNT )
                {
                    g_rainData.columnIndex = 0;
                }
            }
        }
    }

    // Static Floor: a huge grid of static box bodies with b3ShapeDef::invokeContactCreation = true,
    // plus a small number of dynamic spheres that drop onto it staggered over time. The point of this
    // benchmark is to exercise the b3BroadPhase move buffer at steady state when it was once populated
    // with ~staticShapeCount entries and now sees only a handful of dynamic moves per step.
    private const float STATIC_FLOOR_CELL_SIZE = 10.0f;
#if false // native NDEBUG switch: the native library is a release build
    private const int STATIC_FLOOR_GRID = 32;
    private const int STATIC_FLOOR_SPHERES = 16;
    private const int STATIC_FLOOR_DROP_INTERVAL = 8;
#else
    private const int STATIC_FLOOR_GRID = 1000;
    private const int STATIC_FLOOR_SPHERES = 100;
    private const int STATIC_FLOOR_DROP_INTERVAL = 5;
#endif

    private struct StaticFloorData
    {
        public int spheresDropped;
    }

    private static StaticFloorData g_staticFloorData;

    public static void GetLargeWorldCapacity( ref b3Capacity capacity )
    {
        int floorCount = STATIC_FLOOR_GRID * STATIC_FLOOR_GRID;
        capacity.staticShapeCount = floorCount;
        capacity.staticBodyCount = floorCount;
        capacity.dynamicShapeCount = STATIC_FLOOR_SPHERES;
        capacity.dynamicBodyCount = STATIC_FLOOR_SPHERES;
        capacity.contactCount = b3MaxInt( 1024, 8 * STATIC_FLOOR_SPHERES );
    }

    public static void CreateLargeWorld( b3WorldId worldId )
    {
        g_staticFloorData = default;

        float cell = STATIC_FLOOR_CELL_SIZE;
        int gridCount = STATIC_FLOOR_GRID;
        float halfSpan = 0.5f * cell * gridCount;

        b3BoxHull box = b3MakeBoxHull( 0.5f * cell, 0.25f, 0.5f * cell );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // The trigger: every static shape gets buffered into the move set on creation.
        shapeDef.invokeContactCreation = true;

        for ( int i = 0; i < gridCount; ++i )
        {
            float x = -halfSpan + ( i + 0.5f ) * cell;
            for ( int j = 0; j < gridCount; ++j )
            {
                float z = -halfSpan + ( j + 0.5f ) * cell;
                bodyDef.position = V3( x, 0.0f, z );
                b3BodyId body = b3CreateBody( worldId, in bodyDef );
                b3CreateHullShape( body, in shapeDef, in box._base );
            }
        }
    }

    public static void StepLargeWorld( b3WorldId worldId, int stepCount )
    {
        if ( g_staticFloorData.spheresDropped >= STATIC_FLOOR_SPHERES )
        {
            return;
        }

        if ( stepCount == 0 )
        {
            return;
        }

        if ( ( stepCount % STATIC_FLOOR_DROP_INTERVAL ) != 0 )
        {
            return;
        }

        // Spread spheres in a coarse grid across the floor so they don't all pile on one box.
        int side = 1;
        while ( side * side < STATIC_FLOOR_SPHERES )
        {
            side += 1;
        }

        int idx = g_staticFloorData.spheresDropped;
        int gi = idx % side;
        int gj = idx / side;

        float halfSpan = 0.5f * STATIC_FLOOR_CELL_SIZE * STATIC_FLOOR_GRID;
        // Confine drops to the inner 80% of the floor so spheres can't roll off the edge.
        float inset = 0.1f * 2.0f * halfSpan;
        float usable = 2.0f * halfSpan - 2.0f * inset;
        float x = -halfSpan + inset + ( gi + 0.5f ) * ( usable / side );
        float z = -halfSpan + inset + ( gj + 0.5f ) * ( usable / side );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3( x, 1.5f, z );

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3Sphere sphere = MakeSphere( 0.0f, 0.0f, 0.0f, 0.5f );

        b3BodyId body = b3CreateBody( worldId, in bodyDef );
        b3CreateSphereShape( body, in shapeDef, in sphere );

        g_staticFloorData.spheresDropped += 1;
    }

    public static void GetWasherCapacity( ref b3Capacity capacity )
    {
        capacity.staticShapeCount = 16;
        capacity.dynamicShapeCount = 10000;
        capacity.staticBodyCount = 16;
        capacity.dynamicBodyCount = 10000;
        capacity.contactCount = 60000;
    }

    public static void CreateWasher( b3WorldId worldId )
    {
        bool kinematic = true;

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position.y = -1.0f;
            groundId = b3CreateBody( worldId, in groundDef );

            b3BoxHull groundBox = b3MakeBoxHull( 60.0f, 1.0f, 60.0f );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            g_groundShapeId = b3CreateHullShape( groundId, in groundShapeDef, in groundBox._base );
        }

        {
            float motorSpeed = 25.0f;

            b3BodyDef drumDef = b3DefaultBodyDef();
            drumDef.position = V3( 0.0f, 21.0f, 0.0f );

            if ( kinematic == true )
            {
                drumDef.type = b3_kinematicBody;
                drumDef.angularVelocity = V3( 0.0f, 0.0f, ( B3_PI / 180.0f ) * motorSpeed );
                drumDef.linearVelocity = V3( 0.001f, -0.002f, 0.0f );
            }
            else
            {
                drumDef.type = b3_dynamicBody;
            }

            b3BodyId drumId = b3CreateBody( worldId, in drumDef );

            b3ShapeDef drumShapeDef = b3DefaultShapeDef();

            float r0 = 14.0f;
            float r1 = 16.0f;
            float r2 = 18.0f;
            b3Vec3 nd = V3( 0.0f, 0.0f, -10.0f );
            b3Vec3 pd = V3( 0.0f, 0.0f, 10.0f );

            float angle = B3_PI / 18.0f;
            b3Quat q = b3MakeQuatFromAxisAngle( b3Vec3_axisZ, angle );
            b3Quat qo = b3MakeQuatFromAxisAngle( b3Vec3_axisZ, 0.1f * angle );
            b3Vec3 u1 = V3( 1.0f, 0.0f, 0.0f );
            b3Vec3* points = stackalloc b3Vec3[8];
            for ( int i = 0; i < 36; ++i )
            {
                b3Vec3 u2;
                if ( i == 35 )
                {
                    u2 = V3( 1.0f, 0.0f, 0.0f );
                }
                else
                {
                    u2 = b3RotateVector( q, u1 );
                }

                {
                    b3Vec3 a1 = b3InvRotateVector( qo, u1 );
                    b3Vec3 a2 = b3RotateVector( qo, u2 );
                    points[0] = b3MulAdd( nd, r1, a1 );
                    points[1] = b3MulAdd( nd, r2, a1 );
                    points[2] = b3MulAdd( nd, r1, a2 );
                    points[3] = b3MulAdd( nd, r2, a2 );
                    points[4] = b3MulAdd( pd, r1, a1 );
                    points[5] = b3MulAdd( pd, r2, a1 );
                    points[6] = b3MulAdd( pd, r1, a2 );
                    points[7] = b3MulAdd( pd, r2, a2 );

                    b3HullData* hull = b3CreateHull( in *points, 8, 8 );
                    b3CreateHullShape( drumId, in drumShapeDef, in *hull );
                    b3DestroyHull( hull );
                }

                if ( i % 9 == 0 )
                {
                    points[0] = b3MulAdd( nd, r0, u1 );
                    points[1] = b3MulAdd( nd, r1, u1 );
                    points[2] = b3MulAdd( nd, r0, u2 );
                    points[3] = b3MulAdd( nd, r1, u2 );
                    points[4] = b3MulAdd( pd, r0, u1 );
                    points[5] = b3MulAdd( pd, r1, u1 );
                    points[6] = b3MulAdd( pd, r0, u2 );
                    points[7] = b3MulAdd( pd, r1, u2 );

                    b3HullData* hull = b3CreateHull( in *points, 8, 8 );
                    b3CreateHullShape( drumId, in drumShapeDef, in *hull );
                    b3DestroyHull( hull );
                }

                u1 = u2;
            }

            if ( kinematic == false )
            {
                b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
                jointDef._base.bodyIdA = groundId;
                jointDef._base.bodyIdB = drumId;
                jointDef._base.localFrameA.p.y = 10.0f;
                jointDef.motorSpeed = ( B3_PI / 180.0f ) * motorSpeed;
                jointDef.maxMotorTorque = 1e8f;
                jointDef.enableMotor = true;

                b3CreateRevoluteJoint( worldId, in jointDef );
            }
        }

        int gridCount = BENCHMARK_DEBUG ? 8 : 20;
        float a = 0.2f;

        b3BoxHull cube = b3MakeBoxHull( a, a, a );
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        float x = -2.0f * a * gridCount;
        for ( int i = 0; i < gridCount; ++i )
        {
            float y = -2.0f * a * gridCount + 21.0f;
            for ( int j = 0; j < gridCount; ++j )
            {
                float z = -2.0f * a * gridCount;
                for ( int k = 0; k < gridCount; ++k )
                {
                    bodyDef.position = V3( x, y, z );
                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                    b3CreateHullShape( bodyId, in shapeDef, in cube._base );
                    z += 4.0f * a;
                }

                y += 4.0f * a;
            }

            x += 4.0f * a;
        }
    }

    private struct TreeData
    {
        public b3MeshData* meshData;
        public b3HeightFieldData* heightField;
    }

    private static TreeData g_treeData;

    private static void CreateTrees( b3WorldId worldId, int scale, bool useHeightField )
    {
        g_treeData = default;

        // float tilt = 0.15f * B3_PI;
        float tilt = 0.0f * B3_PI;
        int xCount = scale * 150;
        // int zCount = BENCHMARK_DEBUG ? 100 : 400;
        int zCount = scale * 200;

        float cellWidth = 1.0f / scale;
        float amplitude = 0.4f;
        float rowHz = 0.05f;
        float columnHz = 0.1f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.position = V3( 0.0f, 0.0f, 0.0f );
        bodyDef.rotation = b3MakeQuatFromAxisAngle( V3( 1.0f, 0.0f, 0.0f ), tilt );
        if ( useHeightField )
        {
            b3Vec3 corner = V3( -0.5f * cellWidth * xCount, 0.0f, -0.5f * cellWidth * zCount );
            corner = b3RotateVector( bodyDef.rotation, corner );
            bodyDef.position = V3( corner.x, corner.y, corner.z );
        }
        b3BodyId groundId = b3CreateBody( worldId, in bodyDef );

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        if ( useHeightField )
        {
            int countX = xCount + 1;
            int countZ = zCount + 1;
            float* heights = (float*)NativeMemory.Alloc( (nuint)( countX * countZ * sizeof( float ) ) );
            byte* materialIndices = (byte*)NativeMemory.AllocZeroed( (nuint)( xCount * zCount ) );

            float omegaX = 2.0f * B3_PI * columnHz * cellWidth;
            float omegaZ = 2.0f * B3_PI * rowHz * cellWidth;
            for ( int iz = 0; iz < countZ; ++iz )
            {
                float sz = b3ComputeCosSin( omegaZ * iz ).sine;
                for ( int ix = 0; ix < countX; ++ix )
                {
                    float sx = b3ComputeCosSin( omegaX * ix ).sine;
                    heights[iz * countX + ix] = sx * sz;
                }
            }

            b3HeightFieldDef hfDef = default;
            hfDef.heights = heights;
            hfDef.materialIndices = materialIndices;
            hfDef.scale = V3( cellWidth, amplitude, cellWidth );
            hfDef.countX = countX;
            hfDef.countZ = countZ;
            hfDef.globalMinimumHeight = -1.0f;
            hfDef.globalMaximumHeight = 1.0f;
            hfDef.clockwiseWinding = false;

            g_treeData.heightField = b3CreateHeightField( in hfDef );
            NativeMemory.Free( heights );
            NativeMemory.Free( materialIndices );

            b3CreateHeightFieldShape( groundId, in shapeDef, in *g_treeData.heightField );
        }
        else
        {
            g_treeData.meshData = b3CreateWaveMesh( xCount, zCount, cellWidth, amplitude, rowHz, columnHz );
            b3CreateMeshShape( groundId, in shapeDef, in *g_treeData.meshData, b3Vec3_one );
        }

        bodyDef.type = b3_dynamicBody;
        bodyDef.sleepThreshold = 0.2f;
        bodyDef.rotation = b3Quat_identity;

        int bodyCount = BENCHMARK_DEBUG ? 10 : 50;

        shapeDef.baseMaterial.friction = 0.9f;
        shapeDef.baseMaterial.rollingResistance = 0.05f;
        shapeDef.updateBodyMass = false;
        shapeDef.density = 1.0f;

        const int hullCount = 22;
        b3HullData** hulls = stackalloc b3HullData*[22];

        float y = 1.0f;
        float r = 0.75f;
        float l = 1.5f;
        for ( int i = 0; i < hullCount; ++i )
        {
            hulls[i] = b3CreateCylinder( l + 2.0f * r, r, y - r, 6 );
            y += l + 2.0f * r;
            r = 0.95f * r;
        }

        float angularVelocity = -0.5f;
        float z = BENCHMARK_DEBUG ? -15.0f : -70.0f;
        b3CosSin cs = b3ComputeCosSin( tilt );
        float yTilt = cs.sine / cs.cosine;
        for ( int bodyIndex = 0; bodyIndex < bodyCount; ++bodyIndex )
        {
            bodyDef.position = V3( 0.0f, 1.0f - z * yTilt, z );
            b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

            for ( int shapeIndex = 0; shapeIndex < 22; ++shapeIndex )
            {
                // Random rotation provided no benefit to behavior.
                b3CreateHullShape( bodyId, in shapeDef, in *hulls[shapeIndex] );
            }

            float velocityScale = 0.5f + ( 0.5f * bodyIndex ) / bodyCount;
            b3Body_ApplyMassFromShapes( bodyId );
            b3Pos center = b3Body_GetWorldCenter( bodyId );
            b3Vec3 omega = V3( 0.0f, 0.0f, velocityScale * angularVelocity );
            b3Vec3 v = b3Cross( omega, b3SubPos( center, bodyDef.position ) );
            b3Body_SetAngularVelocity( bodyId, omega );
            b3Body_SetLinearVelocity( bodyId, v );

            z += 3.0f;
            angularVelocity = -angularVelocity;
        }

        for ( int i = 0; i < hullCount; ++i )
        {
            b3DestroyHull( hulls[i] );
        }
    }

    public static void CreateTrees25( b3WorldId worldId ) => CreateTrees( worldId, 4, false );
    public static void CreateTrees50( b3WorldId worldId ) => CreateTrees( worldId, 2, false );
    public static void CreateTrees100( b3WorldId worldId ) => CreateTrees( worldId, 1, false );
    public static void CreateTrees25HeightField( b3WorldId worldId ) => CreateTrees( worldId, 4, true );
    public static void CreateTrees50HeightField( b3WorldId worldId ) => CreateTrees( worldId, 2, true );
    public static void CreateTrees100HeightField( b3WorldId worldId ) => CreateTrees( worldId, 1, true );

    public static void DestroyTrees()
    {
        if ( g_treeData.meshData != null )
        {
            b3DestroyMesh( g_treeData.meshData );
        }

        if ( g_treeData.heightField != null )
        {
            b3DestroyHeightField( g_treeData.heightField );
        }

        g_treeData = default;
    }

    private static b3MeshData* g_meshDropMeshData;

    public static void CreateMeshDropBenchmark( b3WorldId worldId )
    {
        g_meshDropMeshData = null;

        int meshGridCount = 120;
        int borderCount = 10;
        float cellWidth = 1.0f;

        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            float rowHz = 0.1f;
            float columnHz = 0.2f;
            float groundAmplitude = 0.5f;

            g_meshDropMeshData = b3CreateWaveMesh( meshGridCount, meshGridCount, cellWidth, groundAmplitude, rowHz, columnHz );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            groundShapeDef.filter.categoryBits = 1;
            b3CreateMeshShape( groundId, in groundShapeDef, in *g_meshDropMeshData, b3Vec3_one );
        }

        {
            b3BoxHull box = b3MakeBoxHull( 0.02f, 0.2f, 0.04f );

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.rollingResistance = 0.1f;

            // Don't allow shapes to collide with each other.
            shapeDef.filter.categoryBits = 2;
            shapeDef.filter.maskBits = 1;

            g_randomSeed = 3963634789;

            int gridCount = BENCHMARK_DEBUG ? 20 : 100;
            float spacing = cellWidth * ( meshGridCount - 2 * borderCount ) / gridCount;
            float offset = 0.5f * spacing * ( 1 - gridCount );

            for ( int i = 0; i < gridCount; ++i )
            {
                for ( int j = 0; j < gridCount; ++j )
                {
                    b3Vec3 linearVelocity = RandomVec3Uniform( -1.0f, 1.0f );
                    b3Vec3 angularVelocity = RandomVec3Uniform( -5.0f, 5.0f );

                    bodyDef.position = V3( offset + spacing * i, 5.0f, offset + spacing * j );
                    bodyDef.linearVelocity = linearVelocity;
                    bodyDef.angularVelocity = angularVelocity;
                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                    b3CreateHullShape( bodyId, in shapeDef, in box._base );
                }
            }
        }
    }

    public static void DestroyMeshDropBenchmark()
    {
        b3DestroyMesh( g_meshDropMeshData );
        g_meshDropMeshData = null;
    }

    private struct JunkyardData
    {
        public b3BodyId pusherId;
        public float degrees;
        public float radius;
    }

    private static JunkyardData g_junkyardData;

    public static void CreateJunkyard( b3WorldId worldId )
    {
        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position.y = -1.0f;
            groundId = b3CreateBody( worldId, in groundDef );
        }

        {
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            {
                b3BoxHull box = b3MakeBoxHull( 120.0f, 1.0f, 120.0f );
                g_groundShapeId = b3CreateHullShape( groundId, in groundShapeDef, in box._base );
            }
            {
                b3Vec3 offset = V3( -50.0f, 8.0f, 0.0f );
                b3BoxHull box = b3MakeOffsetBoxHull( 1.0f, 8.0f, 50.0f, offset );
                b3CreateHullShape( groundId, in groundShapeDef, in box._base );
            }
            {
                b3Vec3 offset = V3( 50.0f, 8.0f, 0.0f );
                b3BoxHull box = b3MakeOffsetBoxHull( 1.0f, 8.0f, 50.0f, offset );
                b3CreateHullShape( groundId, in groundShapeDef, in box._base );
            }
            {
                b3Vec3 offset = V3( 0.0f, 8.0f, -50.0f );
                b3BoxHull box = b3MakeOffsetBoxHull( 50.0f, 8.0f, 1.0f, offset );
                b3CreateHullShape( groundId, in groundShapeDef, in box._base );
            }
            {
                b3Vec3 offset = V3( 0.0f, 8.0f, 50.0f );
                b3BoxHull box = b3MakeOffsetBoxHull( 50.0f, 8.0f, 1.0f, offset );
                b3CreateHullShape( groundId, in groundShapeDef, in box._base );
            }
        }
        {
            b3HullData* rockHull = b3CreateRock( 1.5f );

            int count = BENCHMARK_DEBUG ? 2 : 24;
            float height = 24.0f;
            b3BodyDef rockDef = b3DefaultBodyDef();
            rockDef.type = b3_dynamicBody;
            b3ShapeDef rockShapeDef = b3DefaultShapeDef();
            for ( int Y = 0; Y < count; ++Y )
            {
                for ( int X = 0; X <= 20; ++X )
                {
                    for ( int Z = 0; Z <= 20; ++Z )
                    {
                        rockDef.position.x = -40.0f + 4.0f * X;
                        rockDef.position.y = 4.0f * Y + height + 1.0f;
                        rockDef.position.z = -40.0f + 4.0f * Z;
                        b3BodyId bodyId = b3CreateBody( worldId, in rockDef );
                        b3CreateHullShape( bodyId, in rockShapeDef, in *rockHull );
                    }
                }
            }

            b3DestroyHull( rockHull );
        }

        g_junkyardData.radius = 35.0f;
        float mHeight = 24.0f;

        b3HullData* hull = b3CreateCylinder( mHeight, 4.0f, 0.0f, 16 );
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_kinematicBody;
        bodyDef.position = V3( g_junkyardData.radius, 0.0f, 0.0f );
        g_junkyardData.pusherId = b3CreateBody( worldId, in bodyDef );
        g_junkyardData.degrees = 0.0f;
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateHullShape( g_junkyardData.pusherId, in shapeDef, in *hull );
        b3DestroyHull( hull );
    }

    public static void GetJunkyardCapacity( ref b3Capacity capacity )
    {
#if true // native NDEBUG: the native library is a release build
        capacity.staticShapeCount = 16;
        capacity.dynamicShapeCount = 20 * 20 * 24 + 1;
        capacity.staticBodyCount = 16;
        capacity.dynamicBodyCount = 20 * 20 * 24 + 1;
        capacity.contactCount = 250 * 1024;
#else
        capacity.staticShapeCount = 16;
        capacity.dynamicShapeCount = 20 * 20 * 2 + 1;
        capacity.staticBodyCount = 16;
        capacity.dynamicBodyCount = 20 * 20 * 2 + 1;
#endif
    }

    public static void StepJunkyard( b3WorldId worldId, int stepCount )
    {
        float timeStep = 1.0f / 60.0f;
        const float omega = -6.0f;
        g_junkyardData.degrees += omega * timeStep;
        b3CosSin cs = b3ComputeCosSin( g_junkyardData.degrees * B3_PI / 180.0f );
        float r = g_junkyardData.radius;
        b3Pos targetPos = V3( r * cs.cosine, 0.0f, r * cs.sine );
        b3WorldTransform target = T( targetPos, b3Quat_identity );
        b3Body_SetTargetTransform( g_junkyardData.pusherId, target, timeStep, false );
    }

    // Huge pile of large convexes, ported from PEEL. Each convex is the hull of 32 random points on a
    // sphere. A fixed LCG seed makes the hull identical across runs so results compare directly.

    public static void GetConvexPileCapacity( ref b3Capacity capacity )
    {
#if true // native NDEBUG: the native library is a release build
        capacity.dynamicShapeCount = 5120;
        capacity.dynamicBodyCount = 5120;
        capacity.contactCount = 64 * 1024;
#endif
    }

    public static void CreateConvexPile( b3WorldId worldId )
    {
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3BoxHull box = b3MakeBoxHull( 250.0f, 1.0f, 250.0f );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            g_groundShapeId = b3CreateHullShape( groundId, in groundShapeDef, in box._base );
        }

        int countX = 8;
        int countZ = 8;
        int layers = BENCHMARK_DEBUG ? 10 : 80;
        float amplitude = 2.0f;
        float scatter = 2.0f * amplitude;

        b3HullData* convex = b3CreateComplexHull( amplitude );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // Grid tall enough to collapse into a pile
        for ( int layer = 0; layer < layers; ++layer )
        {
            for ( int z = 0; z < countZ; ++z )
            {
                for ( int x = 0; x < countX; ++x )
                {
                    float posX = ( (float)x - 0.5f * (float)countX ) * scatter;
                    float posZ = ( (float)z - 0.5f * (float)countZ ) * scatter;
                    float posY = amplitude + 2.0f * amplitude * (float)layer;

                    bodyDef.position = V3( posX, posY, posZ );
                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                    b3CreateHullShape( bodyId, in shapeDef, in *convex );
                }
            }
        }

        b3DestroyHull( convex );
    }

    private const int SPINNER_SEGMENT_COUNT = 90;

    private struct SpinnerData
    {
        public b3MeshData* cylinderMesh;
        public b3JointId spinnerId;
    }

    private static SpinnerData g_spinnerData;

    // An inward facing cylinder capped on both ends, axis along z. Every triangle is wound so its
    // normal points at the axis, which is what holds the contents in. The caps do the same job along
    // the axis that the 2D loop had for free.
    private static b3MeshData* CreateInwardCylinderMesh( float radius, float halfDepth, float yCenter, int segmentCount )
    {
        int vertexCount = 2 * segmentCount + 2;
        int triangleCount = 4 * segmentCount;

        b3Vec3* vertices = (b3Vec3*)NativeMemory.Alloc( (nuint)( vertexCount * sizeof( b3Vec3 ) ) );
        int* indices = (int*)NativeMemory.Alloc( (nuint)( 3 * triangleCount * sizeof( int ) ) );

        for ( int i = 0; i < segmentCount; ++i )
        {
            float angle = 2.0f * B3_PI * (float)i / (float)segmentCount;
            b3CosSin cs = b3ComputeCosSin( angle );
            float x = radius * cs.cosine;
            float y = radius * cs.sine + yCenter;
            vertices[2 * i + 0] = V3( x, y, -halfDepth );
            vertices[2 * i + 1] = V3( x, y, halfDepth );
        }

        int centerNegative = 2 * segmentCount;
        int centerPositive = 2 * segmentCount + 1;
        vertices[centerNegative] = V3( 0.0f, yCenter, -halfDepth );
        vertices[centerPositive] = V3( 0.0f, yCenter, halfDepth );

        int index = 0;
        for ( int i = 0; i < segmentCount; ++i )
        {
            int j = ( i + 1 ) % segmentCount;

            // Wall, normal towards the axis
            indices[index++] = 2 * i + 0;
            indices[index++] = 2 * i + 1;
            indices[index++] = 2 * j + 1;

            indices[index++] = 2 * i + 0;
            indices[index++] = 2 * j + 1;
            indices[index++] = 2 * j + 0;

            // Near cap, normal towards positive z
            indices[index++] = centerNegative;
            indices[index++] = 2 * i + 0;
            indices[index++] = 2 * j + 0;

            // Far cap, normal towards negative z
            indices[index++] = centerPositive;
            indices[index++] = 2 * j + 1;
            indices[index++] = 2 * i + 1;
        }

        B3_ASSERT( index == 3 * triangleCount );

        b3MeshDef meshDef = default;
        meshDef.vertices = vertices;
        meshDef.vertexCount = vertexCount;
        meshDef.indices = indices;
        meshDef.triangleCount = triangleCount;
        meshDef.identifyEdges = true;

        b3MeshData* meshData = b3CreateMesh( in meshDef, ref Unsafe.NullRef<int>(), 0 );

        NativeMemory.Free( vertices );
        NativeMemory.Free( indices );

        return meshData;
    }

    public static void GetSpinnerCapacity( ref b3Capacity capacity )
    {
        capacity.staticShapeCount = 4;
        capacity.staticBodyCount = 4;
        capacity.dynamicShapeCount = 2000;
        capacity.dynamicBodyCount = 2000;
        capacity.contactCount = 20000;
    }

    // A paddle on a motor churning a pile of small shapes inside a closed cylinder. The cylinder axis
    // is z so the cross section matches the 2D benchmark and the hinge, which turns about the local
    // frame z axis, lines up with it. The paddle circle is internally tangent to the cylinder at the
    // bottom, so the tip scrapes the floor.
    public static void CreateSpinner( b3WorldId worldId )
    {
        g_spinnerData = default;

        float radius = 12.0f;
        float halfDepth = 1.0f;
        float yCenter = radius;

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundId = b3CreateBody( worldId, in groundDef );

            g_spinnerData.cylinderMesh = CreateInwardCylinderMesh( radius, halfDepth, yCenter, SPINNER_SEGMENT_COUNT );

            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            groundShapeDef.baseMaterial.friction = 0.1f;
            b3CreateMeshShape( groundId, in groundShapeDef, in *g_spinnerData.cylinderMesh, b3Vec3_one );
        }

        {
            float halfLength = 0.5f * radius;

            b3BodyDef spinnerDef = b3DefaultBodyDef();
            spinnerDef.type = b3_dynamicBody;
            spinnerDef.position = V3( 0.0f, yCenter - halfLength, 0.0f );
            spinnerDef.enableSleep = false;

            b3BodyId spinnerId = b3CreateBody( worldId, in spinnerDef );

            b3BoxHull paddle = b3MakeBoxHull( 0.3f, halfLength + 0.1f, halfDepth + 0.1f );
            b3ShapeDef paddleShapeDef = b3DefaultShapeDef();
            paddleShapeDef.baseMaterial.friction = 0.0f;
            b3CreateHullShape( spinnerId, in paddleShapeDef, in paddle._base );

            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = groundId;
            jointDef._base.bodyIdB = spinnerId;
            jointDef._base.localFrameA.p = V3( 0.0f, yCenter - halfLength, 0.0f );
            jointDef.enableMotor = true;
            jointDef.motorSpeed = 8.0f;
            jointDef.maxMotorTorque = FLT_MAX;

            g_spinnerData.spinnerId = b3CreateRevoluteJoint( worldId, in jointDef );
        }

        b3Sphere sphere = MakeSphere( 0.0f, 0.0f, 0.0f, 0.2f );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.1f;
        shapeDef.baseMaterial.restitution = 0.1f;
        shapeDef.density = 0.25f;

        int bodyCount = BENCHMARK_DEBUG ? 500 : 1500;

        // The grid starts low where the cylinder is narrow, so the span has to fit the chord there
        float spacing = 0.55f;
        float yStart = 2.0f;
        float chordHalfWidth = MathF.Sqrt( radius * radius - ( yCenter - yStart ) * ( yCenter - yStart ) );
        float xLimit = chordHalfWidth - 2.0f * spacing;
        float zLimit = halfDepth - 2.0f * sphere.radius;

        float x = -xLimit;
        float y = yStart;
        float z = -zLimit;

        for ( int i = 0; i < bodyCount; ++i )
        {
            bodyDef.position = V3( x, y, z );
            b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

            b3CreateSphereShape( bodyId, in shapeDef, in sphere );

            z += spacing;

            if ( z > zLimit )
            {
                z = -zLimit;
                x += spacing;

                if ( x > xLimit )
                {
                    x = -xLimit;
                    y += spacing;
                }
            }
        }
    }

    public static void DestroySpinner()
    {
        if ( g_spinnerData.cylinderMesh != null )
        {
            b3DestroyMesh( g_spinnerData.cylinderMesh );
            g_spinnerData.cylinderMesh = null;
        }
    }

    // The motor is unbounded, so a healthy run holds the commanded speed and the angle advances
    // steadily. A stalling solver shows up here before it shows up in the step time.
    public static float GetSpinnerAngle()
    {
        if ( b3Joint_IsValid( g_spinnerData.spinnerId ) == false )
        {
            return 0.0f;
        }

        return b3RevoluteJoint_GetAngle( g_spinnerData.spinnerId );
    }

    private const int SLEEP_PYRAMID_COUNT = 10;

    private static readonly b3BodyId[] g_sleepBodyIdA = new b3BodyId[SLEEP_PYRAMID_COUNT];
    private static readonly b3BodyId[] g_sleepBodyIdB = new b3BodyId[SLEEP_PYRAMID_COUNT];

    // Reports two bodies that are certain to share a touching contact, so the filter joint below
    // always lands inside one island.
    private static void CreateSleepPyramid( b3WorldId worldId, int baseCount, float extent, float centerX, ref b3BodyId bodyIdA,
                                            ref b3BodyId bodyIdB )
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.sleepThreshold = 1.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull( extent, extent, extent );

        for ( int i = 0; i < baseCount; ++i )
        {
            float y = ( 2.0f * i + 1.0f ) * extent;

            for ( int j = i; j < baseCount; ++j )
            {
                float x = ( i + 1.0f ) * extent + 2.0f * ( j - i ) * extent + centerX;
                bodyDef.position = V3( x, y, 0.0f );

                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                b3CreateHullShape( bodyId, in shapeDef, in box._base );

                if ( i == 0 && j == 0 )
                {
                    bodyIdA = bodyId;
                }
                else if ( i == 1 && j == 1 )
                {
                    // Rests on the base body above, so the pair always has a touching contact
                    bodyIdB = bodyId;
                }
            }
        }
    }

    public static void GetSleepCapacity( ref b3Capacity capacity )
    {
        capacity.staticShapeCount = 4;
        capacity.staticBodyCount = 4;
        capacity.dynamicShapeCount = 2200;
        capacity.dynamicBodyCount = 2200;
        capacity.contactCount = 12000;
    }

    // Stress tests waking and sleeping. Each pyramid settles into its own island and the step below
    // wakes one of them again, so the island splitter never gets to rest.
    public static void CreateSleep( b3WorldId worldId )
    {
        Array.Clear( g_sleepBodyIdA );
        Array.Clear( g_sleepBodyIdB );

        int baseCount = BENCHMARK_DEBUG ? 8 : 20;
        float extent = 0.5f;

        float baseWidth = 2.0f * extent * baseCount;
        float pitch = baseWidth + 8.0f * extent;
        float span = pitch * ( SLEEP_PYRAMID_COUNT - 1 );

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in bodyDef );

            b3BoxHull box = b3MakeBoxHull( 0.5f * span + baseWidth, 1.0f, 4.0f );
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            g_groundShapeId = b3CreateHullShape( groundId, in shapeDef, in box._base );
        }

        for ( int i = 0; i < SLEEP_PYRAMID_COUNT; ++i )
        {
            float centerX = -0.5f * span + i * pitch - 0.5f * baseWidth;
            CreateSleepPyramid( worldId, baseCount, extent, centerX, ref g_sleepBodyIdA[i], ref g_sleepBodyIdB[i] );
        }
    }

    public static void StepSleep( b3WorldId worldId, int stepCount )
    {
        for ( int i = 0; i < SLEEP_PYRAMID_COUNT; ++i )
        {
            if ( b3Body_IsAwake( g_sleepBodyIdA[i] ) == false )
            {
                // Creating and destroying a joint engages the island splitter
                b3FilterJointDef jointDef = b3DefaultFilterJointDef();
                jointDef._base.bodyIdA = g_sleepBodyIdA[i];
                jointDef._base.bodyIdB = g_sleepBodyIdB[i];
                b3JointId jointId = b3CreateFilterJoint( worldId, in jointDef );

                // This wakes the island
                b3DestroyJoint( jointId, true );

                // Only one per step
                break;
            }
        }
    }

    private const int VILLAGE_TILE_WIDTH = 4;
    private const float VILLAGE_CAST_RADIUS = 0.05f;
    private const float VILLAGE_CAST_HEIGHT = 10.0f;
    private const float VILLAGE_CAST_LENGTH = 12.0f;

#if false // native NDEBUG switch: the native library is a release build
    private const int VILLAGE_GRID = 10;
    private const int VILLAGE_BODY_GRID = 10;
#else
    private const int VILLAGE_GRID = 100;
    private const int VILLAGE_BODY_GRID = 70;
#endif

    // One cast per meter across the full span
    private const int VILLAGE_MAX_CASTS = VILLAGE_GRID * VILLAGE_TILE_WIDTH + 1;

    private struct VillageData
    {
        public b3CompoundData* compound;
        public b3Quat rotation;
        public float halfSpan;
        public b3Vec3 castTranslation;
        public int castCount;
    }

    private static VillageData g_villageData;

    // VillageData::casts. Native so GetVillageCurtain can hand out a stable pointer (C: static storage).
    private static VillageCast* g_villageCasts;

    public static void GetVillageCapacity( ref b3Capacity capacity )
    {
        int bodyCount = VILLAGE_BODY_GRID * VILLAGE_BODY_GRID;
        capacity.staticShapeCount = 1;
        capacity.staticBodyCount = 1;
        capacity.dynamicShapeCount = bodyCount;
        capacity.dynamicBodyCount = bodyCount;
        capacity.contactCount = 4 * bodyCount;
    }

    // The binding takes b3ShapeDef* for this call. On native targets b3ShapeDef carries a marshalled string, so
    // its managed layout is not the C layout: marshal it to native memory first. On WEB the struct is blittable.
    private static b3ShapeId CreateBakedCompoundShape( b3BodyId bodyId, in b3ShapeDef shapeDef, b3CompoundData* compound )
    {
#if WEB
        b3ShapeDef def = shapeDef;
        return b3CreateBakedCompoundShape( bodyId, &def, in *compound );
#else
        IntPtr native = Marshal.AllocHGlobal( Marshal.SizeOf<b3ShapeDef>() );
        Marshal.StructureToPtr( shapeDef, native, false );
#pragma warning disable CS8500 // pointer to a managed type: the pointee is the marshalled native copy
        b3ShapeId shapeId = b3CreateBakedCompoundShape( bodyId, (b3ShapeDef*)native, in *compound );
#pragma warning restore CS8500
        Marshal.DestroyStructure<b3ShapeDef>( native );
        Marshal.FreeHGlobal( native );
        return shapeId;
#endif
    }

    public static void CreateVillage( b3WorldId worldId )
    {
        g_villageData = default;
        if ( g_villageCasts == null )
        {
            g_villageCasts = (VillageCast*)NativeMemory.AllocZeroed( (nuint)( VILLAGE_MAX_CASTS * sizeof( VillageCast ) ) );
        }
        else
        {
            NativeMemory.Clear( g_villageCasts, (nuint)( VILLAGE_MAX_CASTS * sizeof( VillageCast ) ) );
        }

        g_randomSeed = 2718281828;

        int gridCount = VILLAGE_GRID;
        float tileWidth = VILLAGE_TILE_WIDTH;
        float halfSpan = 0.5f * tileWidth * gridCount;
        g_villageData.halfSpan = halfSpan;

        {
            int tileCount = gridCount * gridCount;
            int propCapacity = tileCount / 8 + 1;

            b3CompoundHullDef* hulls = (b3CompoundHullDef*)NativeMemory.Alloc( (nuint)( tileCount * sizeof( b3CompoundHullDef ) ) );
            b3CompoundMeshDef* meshes = (b3CompoundMeshDef*)NativeMemory.Alloc( (nuint)( tileCount * sizeof( b3CompoundMeshDef ) ) );
            b3CompoundCapsuleDef* capsules =
                (b3CompoundCapsuleDef*)NativeMemory.Alloc( (nuint)( propCapacity * sizeof( b3CompoundCapsuleDef ) ) );
            b3CompoundSphereDef* spheres =
                (b3CompoundSphereDef*)NativeMemory.Alloc( (nuint)( propCapacity * sizeof( b3CompoundSphereDef ) ) );

            b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
            b3BoxHull tile = b3MakeBoxHull( 0.5f * tileWidth, 0.5f, 0.5f * tileWidth );

            // A wave patch replaces a sparse set of tiles so the compound carries mesh children
            b3MeshData* wave = b3CreateWaveMesh( 8, 8, tileWidth / 8.0f, 0.25f, 0.25f, 0.25f );

            int hullCount = 0;
            int meshCount = 0;
            int capsuleCount = 0;
            int sphereCount = 0;

            for ( int i = 0; i < gridCount; ++i )
            {
                float x = -halfSpan + ( i + 0.5f ) * tileWidth;

                for ( int j = 0; j < gridCount; ++j )
                {
                    float z = -halfSpan + ( j + 0.5f ) * tileWidth;

                    if ( i % 16 == 8 && j % 16 == 8 )
                    {
                        b3CompoundMeshDef meshDef = default;
                        meshDef.meshData = wave;
                        meshDef.transform = T( V3( x, 0.0f, z ), b3Quat_identity );
                        meshDef.scale = b3Vec3_one;
                        meshDef.materials = &material;
                        meshDef.materialCount = 1;
                        meshes[meshCount] = meshDef;
                        meshCount += 1;
                        continue;
                    }

                    b3CompoundHullDef hullDef = default;
                    hullDef.hull = &tile._base;
                    hullDef.transform = T( V3( x, -0.5f, z ), b3Quat_identity );
                    hullDef.material = material;
                    hulls[hullCount] = hullDef;
                    hullCount += 1;

                    int tileIndex = i * gridCount + j;
                    if ( tileIndex % 8 != 0 )
                    {
                        continue;
                    }

                    if ( ( ( tileIndex / 8 ) & 1 ) != 0 )
                    {
                        float radius = 0.25f;
                        b3CompoundCapsuleDef capsuleDef = default;
                        capsuleDef.capsule.center1 = V3( x - 1.0f, radius, z );
                        capsuleDef.capsule.center2 = V3( x + 1.0f, radius, z );
                        capsuleDef.capsule.radius = radius;
                        capsuleDef.material = material;
                        capsules[capsuleCount] = capsuleDef;
                        capsuleCount += 1;
                    }
                    else
                    {
                        float radius = 0.5f;
                        b3CompoundSphereDef sphereDef = default;
                        sphereDef.sphere = MakeSphere( x, radius, z, radius );
                        sphereDef.material = material;
                        spheres[sphereCount] = sphereDef;
                        sphereCount += 1;
                    }
                }
            }

            b3CompoundDef def = default;
            def.capsules = capsules;
            def.capsuleCount = capsuleCount;
            def.hulls = hulls;
            def.hullCount = hullCount;
            def.meshes = meshes;
            def.meshCount = meshCount;
            def.spheres = spheres;
            def.sphereCount = sphereCount;

            g_villageData.compound = b3CreateCompound( in def );

            // The compound clones its inputs
            b3DestroyMesh( wave );
            NativeMemory.Free( hulls );
            NativeMemory.Free( meshes );
            NativeMemory.Free( capsules );
            NativeMemory.Free( spheres );

            // Rotated so broad-phase lookups transform into the compound frame
            g_villageData.rotation = b3MakeQuatFromAxisAngle( V3( 0.0f, 1.0f, 0.0f ), -1.15f * B3_PI );

            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.rotation = g_villageData.rotation;
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            CreateBakedCompoundShape( groundId, in groundShapeDef, g_villageData.compound );
        }

        {
            b3Sphere sphere = MakeSphere( 0.0f, 0.0f, 0.0f, 0.3f );
            b3Capsule capsule;
            capsule.center1 = V3( -0.3f, 0.0f, 0.0f );
            capsule.center2 = V3( 0.3f, 0.0f, 0.0f );
            capsule.radius = 0.2f;
            b3BoxHull box = b3MakeCubeHull( 0.3f );

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            b3ShapeDef shapeDef = b3DefaultShapeDef();

            int bodyGrid = VILLAGE_BODY_GRID;
            float spacing = 1.6f;
            float offset = 0.5f * spacing * ( 1 - bodyGrid );

            for ( int i = 0; i < bodyGrid; ++i )
            {
                for ( int j = 0; j < bodyGrid; ++j )
                {
                    int index = i * bodyGrid + j;

                    // C evaluates the initializer elements in order, so the random height comes first
                    float px = offset + spacing * i;
                    float py = RandomFloatRange( 2.0f, 6.0f );
                    float pz = offset + spacing * j;
                    bodyDef.position = V3( px, py, pz );
                    bodyDef.linearVelocity = b3Vec3_zero;
                    bodyDef.angularVelocity = RandomVec3Uniform( -2.0f, 2.0f );

                    // Fast enough to need continuous collision against the compound
                    if ( index % 20 == 0 )
                    {
                        bodyDef.position.y = 20.0f;
                        bodyDef.linearVelocity = V3( 0.0f, -80.0f, 0.0f );
                    }

                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                    switch ( index % 3 )
                    {
                        case 0:
                            b3CreateSphereShape( bodyId, in shapeDef, in sphere );
                            break;
                        case 1:
                            b3CreateCapsuleShape( bodyId, in shapeDef, in capsule );
                            break;
                        default:
                            b3CreateHullShape( bodyId, in shapeDef, in box._base );
                            break;
                    }
                }
            }
        }
    }

    [UnmanagedCallersOnly]
#if WEB
    private static float VillageCastCallback(b3ShapeId* shapeIdWebPtr, b3Vec3* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong userMaterialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Vec3 point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    private static float VillageCastCallback( b3ShapeId shapeId, b3Vec3 point, b3Vec3 normal, float fraction, ulong userMaterialId,
                                              int triangleIndex, int childIndex, void* context )
    {
#endif
        // Clipping makes each report closer than the last, so the final one is the closest
        VillageCast* cast = (VillageCast*)context;
        cast->point = point;
        cast->normal = normal;
        cast->fraction = fraction;
        cast->hit = true;
        return fraction;
    }

    // A curtain of tilted sphere casts, one per meter, sweeps across the compound once per run.
    public static void StepVillage( b3WorldId worldId, int stepIndex )
    {
        float halfSpan = g_villageData.halfSpan;
        float t = (float)( stepIndex % VILLAGE_STEP_COUNT ) / (float)( VILLAGE_STEP_COUNT - 1 );
        float x = -halfSpan + 2.0f * halfSpan * t;

        b3CosSin tilt = b3ComputeCosSin( ( 20.0f / 180.0f ) * B3_PI );
        b3Vec3 localTranslation = V3( VILLAGE_CAST_LENGTH * tilt.sine, -VILLAGE_CAST_LENGTH * tilt.cosine, 0.0f );

        // The curtain is laid out in the compound frame
        b3Quat q = g_villageData.rotation;
        b3Vec3 translation = b3RotateVector( q, localTranslation );

        b3Vec3 point = b3Vec3_zero;
        b3ShapeProxy proxy;
        proxy.points = &point;
        proxy.count = 1;
        proxy.radius = VILLAGE_CAST_RADIUS;
        b3QueryFilter filter = b3DefaultQueryFilter();

        int castCount = (int)( 2.0f * halfSpan ) + 1;
        B3_ASSERT( castCount <= VILLAGE_MAX_CASTS );

#if WEB
        var callback = (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&VillageCastCallback;
#else
        var callback = (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&VillageCastCallback;
#endif

        for ( int i = 0; i < castCount; ++i )
        {
            b3Vec3 localOrigin = V3( x, VILLAGE_CAST_HEIGHT, -halfSpan + (float)i );

            VillageCast* cast = g_villageCasts + i;
            *cast = default;
            cast->origin = b3ToPos( b3RotateVector( q, localOrigin ) );
            cast->fraction = 1.0f;

            b3World_CastShape( worldId, cast->origin, in proxy, translation, filter, callback, cast );
        }

        g_villageData.castTranslation = translation;
        g_villageData.castCount = castCount;
    }

    public static VillageCurtain GetVillageCurtain()
    {
        VillageCurtain curtain;
        curtain.casts = g_villageCasts;
        curtain.castCount = g_villageData.castCount;
        curtain.translation = g_villageData.castTranslation;
        curtain.radius = VILLAGE_CAST_RADIUS;
        return curtain;
    }

    public static void DestroyVillage()
    {
        b3DestroyCompound( g_villageData.compound );
        g_villageData = default;
        if ( g_villageCasts != null )
        {
            NativeMemory.Clear( g_villageCasts, (nuint)( VILLAGE_MAX_CASTS * sizeof( VillageCast ) ) );
        }
    }

    private static b3Sphere MakeSphere( float x, float y, float z, float radius )
    {
        b3Sphere s;
        s.center = V3( x, y, z );
        s.radius = radius;
        return s;
    }
}
