// SPDX-FileCopyrightText: 2022 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/determinism.h + determinism.c (Box3D samples): scenarios that settle and hash the
// final body transforms. The hashes are compared against the native goldens, so the operation order
// below follows the C code exactly.

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3BodyType;

namespace Box3DSamples;

[InlineArray( DeterminismLib.RAGDOLL_GROUP_SIZE )]
public struct HumanArray2
{
    private Human _e;
}

public struct RagdollGroup
{
    public HumanArray2 humans;
}

[InlineArray( DeterminismLib.RAGDOLL_GRID_COUNT * DeterminismLib.RAGDOLL_GRID_COUNT )]
public struct RagdollGroupArray4
{
    private RagdollGroup _e;
}

public unsafe struct FallingRagdollData
{
    public RagdollGroupArray4 groups;
    public b3MeshData* gridMesh;
    public b3MeshData* torusMesh;
    public int columnCount;
    public int columnIndex;
    public int stepCount;
    public int sleepStep;
    public uint hash;
}

[InlineArray( DeterminismLib.WAVE_PILE_BODY_COUNT )]
public struct b3BodyIdArray100
{
    private b3BodyId _e;
}

// Convex pile dropped on a wave height field. Spheres, capsules, boxes, and rocks with
// rolling resistance so the pile sleeps quickly.
public unsafe struct WavePileData
{
    public b3BodyIdArray100 bodies;
    public b3HeightFieldData* heightField;
    public int stepCount;
    public int sleepStep;
    public uint hash;
}

[InlineArray( DeterminismLib.QUERY_SPAWN_COUNT )]
public struct b3BodyIdArray50
{
    private b3BodyId _e;
}

// Query driven spawning in an empty zero gravity world. Each step casts a ray, overlaps an
// AABB, and casts a sphere, then spawns a shape whose position, type, and size depend on the
// query results. Any query divergence cascades into the final state.
public struct QuerySpawnData
{
    public b3BodyIdArray50 bodies;
    public int spawnCount;
    public int queryHitCount;
    public uint queryHash;
    public int stepCount;
    public int sleepStep;
    public uint hash;

    // Last query cycle, recorded for visualization
    public b3Pos rayOrigin;
    public b3Vec3 rayTranslation;
    public b3Pos rayPoint;
    public b3Vec3 rayNormal;
    public bool rayDidHit;
    public b3AABB overlapBounds;
    public int overlapCount;
    public float castFraction;
    public b3Pos lastSpawnPosition;
}

// A grid of short hinged columns that fall and settle. Light enough to step in a unit test
// and it exercises joints, sleeping islands, and island splitting.
public unsafe struct FallingHingeData
{
    public b3BodyId* bodyIds;
    public int bodyCount;
    public int stepCount;
    public int sleepStep;
    public uint hash;
}

public static unsafe class DeterminismLib
{
    public const int RAGDOLL_GROUP_SIZE = 2;
    public const int RAGDOLL_GRID_COUNT = 2;
    public const int WAVE_PILE_BODY_COUNT = 100;
    public const int QUERY_SPAWN_COUNT = 50;
    public const float QUERY_SPAWN_CAST_RADIUS = 0.5f;

    // Single precision values (the library is built single precision)
    public const int FALLING_HINGE_SLEEP_STEP = 248;
    public const uint FALLING_HINGE_HASH = 0xF4CAB37C;

    private const float GRID_SIZE = 15.0f;

    private static uint HashBytes( uint hash, void* data, int count )
    {
        return b3Hash( hash, in *(byte*)data, count );
    }

    private static void CreateGroup( ref FallingRagdollData data, b3WorldId worldId, int rowIndex, int columnIndex )
    {
        B3_ASSERT( rowIndex < RAGDOLL_GRID_COUNT && columnIndex < RAGDOLL_GRID_COUNT );

        int groupIndex = rowIndex * RAGDOLL_GRID_COUNT + columnIndex;

        float span = RAGDOLL_GRID_COUNT * GRID_SIZE;
        float groupDistance = 1.0f * span / RAGDOLL_GRID_COUNT;

        b3Pos position;
        position.x = -0.5f * span + groupDistance * ( columnIndex + 0.5f );
        position.y = 15.0f;
        position.z = -0.5f * span + groupDistance * ( rowIndex + 0.5f );

        float frictionTorque = 5.0f;
        float hertz = 1.0f;
        float dampingRatio = 0.7f;
        bool colorize = false;

        for ( int i = 0; i < RAGDOLL_GROUP_SIZE; ++i )
        {
            ref Human human = ref data.groups[groupIndex].humans[i];
            CreateHuman( ref human, worldId, position, frictionTorque, hertz, dampingRatio, groupIndex, null, colorize );
            position.x += 0.75f;
        }
    }

    public static FallingRagdollData CreateFallingRagdolls( b3WorldId worldId )
    {
        FallingRagdollData data = default;

        int halfMeshGridRows = 4;
        float meshGridCellWidth = GRID_SIZE / ( 2.0f * halfMeshGridRows );
        data.gridMesh = b3CreateGridMesh( 2 * halfMeshGridRows, 2 * halfMeshGridRows, meshGridCellWidth, 0, true );
        data.torusMesh = b3CreateTorusMesh( 16, 16, 0.25f * GRID_SIZE, 1.0f );

        float span = GRID_SIZE * RAGDOLL_GRID_COUNT;
        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position.x = -0.5f * span + 0.5f * GRID_SIZE;
        for ( int i = 0; i < RAGDOLL_GRID_COUNT; ++i )
        {
            bodyDef.position.z = -0.5f * span + 0.5f * GRID_SIZE;
            for ( int j = 0; j < RAGDOLL_GRID_COUNT; ++j )
            {
                b3BodyId body = b3CreateBody( worldId, in bodyDef );
                b3CreateMeshShape( body, in shapeDef, in *data.gridMesh, b3Vec3_one );
                b3CreateMeshShape( body, in shapeDef, in *data.torusMesh, b3Vec3_one );

                CreateGroup( ref data, worldId, i, j );

                bodyDef.position.z += GRID_SIZE;
            }

            bodyDef.position.x += GRID_SIZE;
        }

        return data;
    }

    public static bool UpdateFallingRagdolls( b3WorldId worldId, ref FallingRagdollData data )
    {
        if ( data.hash == 0 )
        {
            b3BodyEvents bodyEvents = b3World_GetBodyEvents( worldId );

            if ( bodyEvents.moveCount == 0 )
            {
                int awakeCount = b3World_GetAwakeBodyCount( worldId );
                B3_ASSERT( awakeCount == 0 );

                data.hash = B3_HASH_INIT;
                for ( int i = 0; i < RAGDOLL_GRID_COUNT; ++i )
                {
                    for ( int j = 0; j < RAGDOLL_GRID_COUNT; ++j )
                    {
                        for ( int k = 0; k < RAGDOLL_GROUP_SIZE; ++k )
                        {
                            int groupIndex = i * RAGDOLL_GRID_COUNT + j;

                            ref Human human = ref data.groups[groupIndex].humans[k];

                            for ( int b = 0; b < (int)BoneId.bone_count; ++b )
                            {
                                b3BodyId bodyId = human.bones[b].bodyId;
                                b3WorldTransform xf = b3Body_GetTransform( bodyId );
                                data.hash = HashBytes( data.hash, &xf, sizeof( b3WorldTransform ) );
                            }
                        }
                    }
                }

                data.sleepStep = data.stepCount;
            }
        }

        data.stepCount += 1;

        return data.hash != 0;
    }

    public static void DestroyFallingRagdolls( ref FallingRagdollData data )
    {
        b3DestroyMesh( data.gridMesh );
        b3DestroyMesh( data.torusMesh );

        data.gridMesh = null;
        data.torusMesh = null;
    }

    private const int WAVE_PILE_GRID = 5;
    private const int WAVE_PILE_LAYERS = 4;

    public static WavePileData CreateWavePile( b3WorldId worldId )
    {
        WavePileData data = default;

        g_randomSeed = 52977;

        // Height fields grow from a corner, offset the body to center the patch.
        int fieldCount = 21;
        b3Vec3 fieldScale = V3( 1.0f, 0.6f, 1.0f );
        data.heightField = b3CreateWave( fieldCount, fieldCount, fieldScale, 0.08f, 0.06f, false );

        {
            float extent = fieldScale.x * ( fieldCount - 1 );
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position.x = -0.5f * extent;
            groundDef.position.z = -0.5f * extent;
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            b3CreateHeightFieldShape( groundId, in groundShapeDef, in *data.heightField );
        }

        b3HullData* rock = b3CreateRock( 0.55f );
        b3BoxHull box = b3MakeBoxHull( 0.45f, 0.3f, 0.55f );
        b3Sphere sphere;
        sphere.center = b3Vec3_zero;
        sphere.radius = 0.5f;
        b3Capsule capsule;
        capsule.center1 = V3( 0.0f, -0.3f, 0.0f );
        capsule.center2 = V3( 0.0f, 0.3f, 0.0f );
        capsule.radius = 0.35f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        // Rolling resistance so the pile sleeps quickly.
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.3f;

        float spacing = 1.7f;
        int index = 0;
        for ( int layer = 0; layer < WAVE_PILE_LAYERS; ++layer )
        {
            for ( int i = 0; i < WAVE_PILE_GRID; ++i )
            {
                for ( int j = 0; j < WAVE_PILE_GRID; ++j )
                {
                    b3Vec3 jitter = RandomVec3Uniform( -0.3f, 0.3f );
                    bodyDef.position.x = spacing * ( i - 0.5f * ( WAVE_PILE_GRID - 1 ) ) + jitter.x;
                    bodyDef.position.y = 2.5f + 1.6f * layer + 0.3f * jitter.y;
                    bodyDef.position.z = spacing * ( j - 0.5f * ( WAVE_PILE_GRID - 1 ) ) + jitter.z;
                    bodyDef.rotation = RandomQuat();

                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                    data.bodies[index] = bodyId;

                    switch ( index % 4 )
                    {
                        case 0:
                            b3CreateSphereShape( bodyId, in shapeDef, in sphere );
                            break;
                        case 1:
                            b3CreateCapsuleShape( bodyId, in shapeDef, in capsule );
                            break;
                        case 2:
                            b3CreateHullShape( bodyId, in shapeDef, in box._base );
                            break;
                        default:
                            b3CreateHullShape( bodyId, in shapeDef, in *rock );
                            break;
                    }

                    index += 1;
                }
            }
        }

        B3_ASSERT( index == WAVE_PILE_BODY_COUNT );

        // The world keeps its own copy.
        b3DestroyHull( rock );

        return data;
    }

    public static bool UpdateWavePile( b3WorldId worldId, ref WavePileData data )
    {
        if ( data.hash == 0 )
        {
            if ( b3World_GetAwakeBodyCount( worldId ) == 0 )
            {
                data.hash = B3_HASH_INIT;
                for ( int i = 0; i < WAVE_PILE_BODY_COUNT; ++i )
                {
                    b3WorldTransform xf = b3Body_GetTransform( data.bodies[i] );
                    data.hash = HashBytes( data.hash, &xf, sizeof( b3WorldTransform ) );
                }

                data.sleepStep = data.stepCount;
            }
        }

        data.stepCount += 1;

        return data.hash != 0;
    }

    public static void DestroyWavePile( ref WavePileData data )
    {
        b3DestroyHeightField( data.heightField );
        data.heightField = null;
    }

    private struct QuerySpawnOverlapContext
    {
        public QuerySpawnData* data;
        public int count;
    }

    // C returns bool, a byte here (UnmanagedCallersOnly)
    [UnmanagedCallersOnly]
#if WEB
    private static byte QuerySpawnOverlapCallback(b3ShapeId* shapeIdWebPtr, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    private static byte QuerySpawnOverlapCallback( b3ShapeId shapeId, void* context )
    {
#endif
        QuerySpawnOverlapContext* overlap = (QuerySpawnOverlapContext*)context;
        overlap->count += 1;
        overlap->data->queryHitCount += 1;
        overlap->data->queryHash = HashBytes( overlap->data->queryHash, &shapeId.index1, sizeof( int ) );
        return 1;
    }

    [UnmanagedCallersOnly]
#if WEB
    private static float QuerySpawnCastCallback(b3ShapeId* shapeIdWebPtr, b3Vec3* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong userMaterialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Vec3 point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    private static float QuerySpawnCastCallback( b3ShapeId shapeId, b3Vec3 point, b3Vec3 normal, float fraction, ulong userMaterialId,
                                                 int triangleIndex, int childIndex, void* context )
    {
#endif
        float* closest = (float*)context;
        *closest = fraction;
        return fraction;
    }

    private static void QuerySpawnOnce( b3WorldId worldId, QuerySpawnData* data )
    {
        b3QueryFilter filter = b3DefaultQueryFilter();

        // Ray result decides the spawn position, a miss seeds the cloud near the origin.
        b3Pos rayOrigin = RandomPos( V3( -12.0f, -12.0f, -12.0f ), V3( 12.0f, 12.0f, 12.0f ) );
        b3Vec3 rayTranslation = b3MulSV( 30.0f, RandomUnitVector() );

        b3Pos spawnPosition;
        b3RayResult ray = b3World_CastRayClosest( worldId, rayOrigin, rayTranslation, filter );
        if ( ray.hit )
        {
            data->queryHitCount += 1;
            data->queryHash = HashBytes( data->queryHash, &ray.fraction, sizeof( float ) );
            data->queryHash = HashBytes( data->queryHash, &ray.normal, sizeof( b3Vec3 ) );
            spawnPosition = b3OffsetPos( ray.point, b3MulSV( 1.2f, ray.normal ) );
        }
        else
        {
            spawnPosition = RandomPos( V3( -6.0f, -6.0f, -6.0f ), V3( 6.0f, 6.0f, 6.0f ) );
        }

        data->rayOrigin = rayOrigin;
        data->rayTranslation = rayTranslation;
        data->rayDidHit = ray.hit;
        data->rayPoint = ray.hit ? ray.point : b3OffsetPos( rayOrigin, rayTranslation );
        data->rayNormal = ray.hit ? ray.normal : b3Vec3_zero;

        // Overlap count picks the shape type.
        b3Vec3 center = RandomVec3Uniform( -10.0f, 10.0f );
        float extent = RandomFloatRange( 1.0f, 4.0f );
        b3AABB aabb;
        aabb.lowerBound = V3( center.x - extent, center.y - extent, center.z - extent );
        aabb.upperBound = V3( center.x + extent, center.y + extent, center.z + extent );

        QuerySpawnOverlapContext overlap;
        overlap.data = data;
        overlap.count = 0;
#if WEB
        b3World_OverlapAABB( worldId, aabb, filter, (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, void*, byte>)&QuerySpawnOverlapCallback,
#else
        b3World_OverlapAABB( worldId, aabb, filter, (IntPtr)(delegate* unmanaged<b3ShapeId, void*, byte>)&QuerySpawnOverlapCallback,
#endif
                             &overlap );

        data->overlapBounds = aabb;
        data->overlapCount = overlap.count;

        // Sphere cast fraction sets the spawn size.
        float fraction = 1.0f;
        b3Vec3 proxyPoint = b3Vec3_zero;
        b3ShapeProxy proxy;
        proxy.points = &proxyPoint;
        proxy.count = 1;
        proxy.radius = QUERY_SPAWN_CAST_RADIUS;
        b3World_CastShape( worldId, rayOrigin, in proxy, rayTranslation, filter,
#if WEB
                           (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3Vec3*, b3Vec3*, float, ulong, int, int, void*, float>)&QuerySpawnCastCallback,
#else
                           (IntPtr)(delegate* unmanaged<b3ShapeId, b3Vec3, b3Vec3, float, ulong, int, int, void*, float>)&QuerySpawnCastCallback,
#endif
                           &fraction );
        if ( fraction < 1.0f )
        {
            data->queryHitCount += 1;
            data->queryHash = HashBytes( data->queryHash, &fraction, sizeof( float ) );
        }

        data->castFraction = fraction;

        float size = 0.3f + 0.2f * fraction;

        // Damping guarantees everything comes to rest.
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = spawnPosition;
        bodyDef.rotation = RandomQuat();
        bodyDef.linearVelocity = RandomVec3Uniform( -0.2f, 0.2f );
        bodyDef.angularVelocity = RandomVec3Uniform( -0.5f, 0.5f );
        bodyDef.linearDamping = 1.0f;
        bodyDef.angularDamping = 1.0f;

        b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.rollingResistance = 0.2f;

        switch ( ( data->spawnCount + overlap.count ) % 3 )
        {
            case 0:
            {
                b3Sphere sphere;
                sphere.center = b3Vec3_zero;
                sphere.radius = size;
                b3CreateSphereShape( bodyId, in shapeDef, in sphere );
                break;
            }
            case 1:
            {
                b3Capsule capsule;
                capsule.center1 = V3( 0.0f, -size, 0.0f );
                capsule.center2 = V3( 0.0f, size, 0.0f );
                capsule.radius = 0.7f * size;
                b3CreateCapsuleShape( bodyId, in shapeDef, in capsule );
                break;
            }
            default:
            {
                b3BoxHull box = b3MakeBoxHull( size, 0.7f * size, 0.5f * size );
                b3CreateHullShape( bodyId, in shapeDef, in box._base );
                break;
            }
        }

        data->bodies[data->spawnCount] = bodyId;
        data->spawnCount += 1;
        data->lastSpawnPosition = spawnPosition;
    }

    public static QuerySpawnData CreateQuerySpawn( b3WorldId worldId )
    {
        QuerySpawnData data = default;

        g_randomSeed = 71689;

        // Empty space, motion comes only from spawn velocities and overlap pushes.
        b3World_SetGravity( worldId, b3Vec3_zero );

        return data;
    }

    public static bool UpdateQuerySpawn( b3WorldId worldId, ref QuerySpawnData data )
    {
        if ( data.spawnCount < QUERY_SPAWN_COUNT )
        {
            // The overlap callback writes through a pointer: pin the caller's struct (it may be a class field)
            fixed ( QuerySpawnData* p = &data )
            {
                QuerySpawnOnce( worldId, p );
            }
        }
        else if ( data.hash == 0 && b3World_GetAwakeBodyCount( worldId ) == 0 )
        {
            data.hash = B3_HASH_INIT;
            for ( int i = 0; i < QUERY_SPAWN_COUNT; ++i )
            {
                b3WorldTransform xf = b3Body_GetTransform( data.bodies[i] );
                data.hash = HashBytes( data.hash, &xf, sizeof( b3WorldTransform ) );
            }

            data.sleepStep = data.stepCount;
        }

        data.stepCount += 1;

        return data.hash != 0;
    }

    public static void DestroyQuerySpawn( ref QuerySpawnData data )
    {
    }

    public static FallingHingeData CreateFallingHinges( b3WorldId worldId )
    {
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            b3BoxHull groundBox = b3MakeBoxHull( 40.0f, 1.0f, 40.0f );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            b3CreateHullShape( groundId, in groundShapeDef, in groundBox._base );
        }

        int columnCount = 4;
        int rowCount = 20;
        int bodyCount = rowCount * columnCount;

        b3BodyId* bodyIds = (b3BodyId*)NativeMemory.AllocZeroed( (nuint)bodyCount, (nuint)sizeof( b3BodyId ) );

        float h = 0.25f;
        b3BoxHull box = b3MakeBoxHull( h, h, h );

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
        jointDef.enableLimit = true;
        jointDef.lowerAngle = -0.1f * B3_PI;
        jointDef.upperAngle = 0.2f * B3_PI;
        jointDef.enableSpring = true;
        jointDef.hertz = 1.0f;
        jointDef.dampingRatio = 1.0f;
        jointDef.enableMotor = true;
        jointDef.maxMotorTorque = 0.25f;
        jointDef._base.localFrameA.p = V3( -h, h, 0.0f );
        jointDef._base.localFrameB.p = V3( -h, -h, 0.0f );
        jointDef._base.constraintHertz = 60.0f;
        jointDef._base.constraintDampingRatio = 0.0f;
        jointDef._base.drawScale = 0.5f;

        int bodyIndex = 0;
        float offset = 0.4f * h;
        float dx = 10.0f * h;
        float xBase = -0.5f * dx * ( columnCount - 1.0f );

        for ( int j = 0; j < columnCount; ++j )
        {
            float x = xBase + j * dx;

            b3BodyId prevBodyId = b3_nullBodyId;

            for ( int i = 0; i < rowCount; ++i )
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3_dynamicBody;

                bodyDef.position.x = x + offset * i;
                bodyDef.position.y = h + 2.0f * h * i;

                // this tests the deterministic cosine and sine functions
                float angle = ( i & 1 ) == 0 ? -0.1f : 0.1f;
                bodyDef.rotation = b3MakeQuatFromAxisAngle( b3Vec3_axisZ, angle );

                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                if ( ( i & 1 ) == 0 )
                {
                    prevBodyId = bodyId;
                }
                else
                {
                    jointDef._base.bodyIdA = prevBodyId;
                    jointDef._base.bodyIdB = bodyId;
                    b3CreateRevoluteJoint( worldId, in jointDef );
                    prevBodyId = b3_nullBodyId;
                }

                b3CreateHullShape( bodyId, in shapeDef, in box._base );

                B3_ASSERT( bodyIndex < bodyCount );
                bodyIds[bodyIndex] = bodyId;

                bodyIndex += 1;
            }
        }

        B3_ASSERT( bodyIndex == bodyCount );

        FallingHingeData data;
        data.bodyIds = bodyIds;
        data.bodyCount = bodyCount;
        data.stepCount = 0;
        data.sleepStep = -1;
        data.hash = 0;
        return data;
    }

    public static bool UpdateFallingHinges( b3WorldId worldId, ref FallingHingeData data )
    {
        if ( data.hash == 0 )
        {
            b3BodyEvents bodyEvents = b3World_GetBodyEvents( worldId );

            if ( bodyEvents.moveCount == 0 )
            {
                B3_ASSERT( b3World_GetAwakeBodyCount( worldId ) == 0 );

                data.hash = B3_HASH_INIT;
                for ( int i = 0; i < data.bodyCount; ++i )
                {
                    b3WorldTransform transform = b3Body_GetTransform( data.bodyIds[i] );
                    data.hash = HashBytes( data.hash, &transform, sizeof( b3WorldTransform ) );
                }

                data.sleepStep = data.stepCount;
            }
        }

        data.stepCount += 1;

        return data.hash != 0;
    }

    public static void DestroyFallingHinges( ref FallingHingeData data )
    {
        NativeMemory.Free( data.bodyIds );
        data.bodyIds = null;
    }
}
