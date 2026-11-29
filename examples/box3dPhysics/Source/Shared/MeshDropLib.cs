// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/mesh_drop.h + mesh_drop.c (Box3D samples).
//
// Mesh Drop scene, shared by the Continuous / Mesh Drop sample and the headless mesh soak. A generation
// drops a grid of small bodies with random velocities on a wave mesh and steps until they sleep. A body
// that falls out of the world tunneled. The depth tracker measures how far each body sinks into the
// wave, which flags contact trouble far more often than tunnels do. The rough wave has bumps smaller than
// the bodies, so a body touches many triangles with different normals.

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3BodyType;
using static Box3DSamples.MeshDropShape;

namespace Box3DSamples;

public enum MeshDropShape
{
    e_meshDropBox,
    e_meshDropCapsule,
    e_meshDropCylinder,
    e_meshDropSphere,
    e_meshDropShapeCount
}

public struct MeshDropSettings
{
    public MeshDropShape shape;
    public float amplitude;

    // Fine bumps instead of the broad wave. The amplitude should be a few centimeters.
    public bool rough;

    // Let the bodies collide with each other. Off isolates mesh collision.
    public bool collide;

    // Create only this grid index, or -1 for all. Without body collision a body moves the same alone.
    public int soloIndex;
}

[InlineArray( MeshDropLib.MESH_DROP_MAX_PROBES )]
public struct b3Vec3Array16
{
    private b3Vec3 _e;
}

public unsafe struct MeshDropDepth
{
    // Wave height factors at the mesh vertices along x and z. A vertex height is their product times
    // the wave amplitude.
    public fixed float rowHeights[MeshDropLib.MESH_DROP_MAX_WAVE_COUNT + 1];
    public fixed float columnHeights[MeshDropLib.MESH_DROP_MAX_WAVE_COUNT + 1];
    public int waveCount;
    public float cellWidth;
    public float waveAmplitude;

    // Collision points in the body frame, rounded by the radius
    public b3Vec3Array16 probes;
    public int probeCount;
    public float radius;
    public float boundingRadius;
    public float amplitude;

    // Deepest sink of each body so far, positive when inside the wave
    public fixed float bodyDepths[MeshDropLib.MESH_DROP_BODY_COUNT];

    public float maxDepth;
    public int maxIndex;
    public int maxStep;
    public int stepCount;
}

public static unsafe class MeshDropLib
{
    // Bodies per axis. A debug build drops a smaller patch at the same spacing so the samples app stays
    // responsive. The soak tools run in release and keep the full grid.
    // Phones take the smaller patch too (with half the rough mesh below): the full rough drop needs ~0.5 GB natively,
    // ~1.5 GB with the GPU driver on Android, and a 4 GB phone killed the app.
#if !__ANDROID__ && !__IOS__ // native NDEBUG: the native library is a release build
    public const int MESH_DROP_GRID_COUNT = 32;
#else
    public const int MESH_DROP_GRID_COUNT = 16;
#endif

    public const int MESH_DROP_BODY_COUNT = MESH_DROP_GRID_COUNT * MESH_DROP_GRID_COUNT;
    public const int MESH_DROP_DEPTH_LEVEL_COUNT = 4;

    // Most wave mesh cells along x and z, reached by the rough wave
    public const int MESH_DROP_MAX_WAVE_COUNT = 640;

    // Enough for the cylinder hull
    public const int MESH_DROP_MAX_PROBES = 16;

    private const int WAVE_COUNT = 40;
    private const float WAVE_CELL_WIDTH = 1.0f;
    private const float WAVE_ROW_FREQUENCY = 0.1f;
    private const float WAVE_COLUMN_FREQUENCY = 0.2f;
    private const float WAVE_AMPLITUDE = 0.5f;

    // Bumps about 20 cm across, close to the curvature of the bodies, on cells a few times smaller. The cell
    // width is a power of two so the mesh builder steps to the same vertices the depth tracker computes.
#if __ANDROID__ || __IOS__
    // half the rough patch (10 m, a quarter of the memory) on phones; the 16 x 16 drop (8 m) still fits inside it
    private const int ROUGH_WAVE_COUNT = 320;
#else
    private const int ROUGH_WAVE_COUNT = 640;
#endif
    private const float ROUGH_CELL_WIDTH = 0.03125f;
    private const float ROUGH_ROW_FREQUENCY = 4.7f;
    private const float ROUGH_COLUMN_FREQUENCY = 5.9f;
    private const float ROUGH_AMPLITUDE = 0.015f;
    private const float DROP_SPACING = 0.5f;
    private const float DROP_HEIGHT = 5.0f;
    private const float BODY_RADIUS = 0.05f;
    private const float CAPSULE_HALF_LENGTH = 0.2f;

    public static readonly string[] g_meshDropShapeNames = { "box", "capsule", "cylinder", "sphere" };

    // Sink depth thresholds in linear slop
    public static readonly float[] g_meshDropDepthLevels = { 4.0f, 8.0f, 16.0f, 32.0f };

    // Same XorShift32 and mapping as the samples, but with local state so worlds can run on many threads
    private static float RandomFloatRange( uint* state, float lo, float hi )
    {
        uint x = *state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        *state = x;

        int i = (int)( x % 32768 );
        float r = (float)( i & 32767 ) / 32767.0f;
        return ( hi - lo ) * r + lo;
    }

    private static b3Vec3 RandomVec3Uniform( uint* state, float lo, float hi )
    {
        b3Vec3 v;
        v.x = RandomFloatRange( state, lo, hi );
        v.y = RandomFloatRange( state, lo, hi );
        v.z = RandomFloatRange( state, lo, hi );
        return v;
    }

    private static uint HashSeed( uint x )
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
        }
        return x != 0 ? x : 1;
    }

    // C fmaxf: a NaN argument yields the other one (MathF.Max propagates NaN)
    private static float fmaxf( float x, float y )
    {
        if ( float.IsNaN( x ) )
        {
            return y;
        }

        if ( float.IsNaN( y ) )
        {
            return x;
        }

        return x > y ? x : y;
    }

    private struct WaveGrid
    {
        public int count;
        public float cellWidth;
        public float rowFrequency;
        public float columnFrequency;
    }

    private static WaveGrid GetWaveGrid( bool rough )
    {
        WaveGrid grid;
        if ( rough )
        {
            grid.count = ROUGH_WAVE_COUNT;
            grid.cellWidth = ROUGH_CELL_WIDTH;
            grid.rowFrequency = ROUGH_ROW_FREQUENCY;
            grid.columnFrequency = ROUGH_COLUMN_FREQUENCY;
            return grid;
        }

        grid.count = WAVE_COUNT;
        grid.cellWidth = WAVE_CELL_WIDTH;
        grid.rowFrequency = WAVE_ROW_FREQUENCY;
        grid.columnFrequency = WAVE_COLUMN_FREQUENCY;
        return grid;
    }

    private static b3BoxHull MakeDropBox()
    {
        // The soft contact solver cannot always resolve a smaller box at 4 sub-steps, and its size gets
        // close to the time of impact tolerances
        return b3MakeBoxHull( 0.02f, 0.2f, 0.04f );
    }

    public static MeshDropSettings GetDefaultMeshDropSettings()
    {
        MeshDropSettings settings;
        settings.shape = e_meshDropBox;
        settings.amplitude = WAVE_AMPLITUDE;
        settings.rough = false;
        settings.collide = false;
        settings.soloIndex = -1;
        return settings;
    }

    public static float GetMeshDropDefaultAmplitude( bool rough )
    {
        return rough ? ROUGH_AMPLITUDE : WAVE_AMPLITUDE;
    }

    // Hashes the base before adding the generation, so nearby base seeds share no generations
    public static uint GetMeshDropSeed( uint baseSeed, int generation )
    {
        return HashSeed( unchecked( HashSeed( baseSeed ) + (uint)generation ) );
    }

    // Steps a generation may take to fall asleep
    public static int GetMeshDropStepLimit( MeshDropShape shape )
    {
        return shape == e_meshDropCapsule ? 3000 : 1000;
    }

    // A body below this height tunneled
    public static float GetMeshDropTunnelHeight()
    {
        return -2.0f;
    }

    public static b3MeshData* CreateMeshDropMesh( MeshDropSettings settings )
    {
        WaveGrid grid = GetWaveGrid( settings.rough );
        return b3CreateWaveMesh( grid.count, grid.count, grid.cellWidth, settings.amplitude, grid.rowFrequency,
                                 grid.columnFrequency );
    }

    public static b3HullData* CreateMeshDropCylinder()
    {
        return b3CreateCylinder( 0.4f, BODY_RADIUS, 0.0f, 6 );
    }

    // Creates a static body with the wave mesh and four walls
    public static b3BodyId CreateMeshDropGround( b3WorldId worldId, b3MeshData* mesh, MeshDropSettings settings )
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3BodyId groundId = b3CreateBody( worldId, in bodyDef );

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.filter.categoryBits = 1;
        b3CreateMeshShape( groundId, in shapeDef, in *mesh, b3Vec3_one );

        WaveGrid grid = GetWaveGrid( settings.rough );
        float extent = 0.5f * grid.count * grid.cellWidth;
        float halfHeight = 1.0f;

        b3Transform* transforms = stackalloc b3Transform[4];
        transforms[0] = T( V3( 0.0f, halfHeight, -extent ), b3Quat_identity );
        transforms[1] = T( V3( 0.0f, halfHeight, extent ), b3Quat_identity );
        transforms[2] = T( V3( -extent, halfHeight, 0.0f ), b3Quat_identity );
        transforms[3] = T( V3( extent, halfHeight, 0.0f ), b3Quat_identity );

        for ( int i = 0; i < 4; ++i )
        {
            float hx = i < 2 ? extent : 0.1f;
            float hz = i < 2 ? 0.1f : extent;
            b3BoxHull wallBox = b3MakeTransformedBoxHull( hx, halfHeight, hz, transforms[i] );
            b3CreateHullShape( groundId, in shapeDef, in wallBox._base );
        }

        return groundId;
    }

    // Creates the bodies of one generation in grid order. Bodies left out by the solo index are null. The
    // body user data encodes the grid index, see GetMeshDropBodyIndex.
    public static void CreateMeshDropBodies( b3WorldId worldId, MeshDropSettings settings, uint seed, b3HullData* cylinder,
                                             b3BodyId* bodies )
    {
        b3BoxHull box = MakeDropBox();
        b3Capsule capsule;
        capsule.center1 = V3( 0.0f, -CAPSULE_HALF_LENGTH, 0.0f );
        capsule.center2 = V3( 0.0f, CAPSULE_HALF_LENGTH, 0.0f );
        capsule.radius = BODY_RADIUS;
        b3Sphere sphere;
        sphere.center = b3Vec3_zero;
        sphere.radius = BODY_RADIUS;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        bool round = settings.shape == e_meshDropCapsule || settings.shape == e_meshDropSphere;
        shapeDef.baseMaterial.rollingResistance = round ? 0.4f : 0.1f;

        if ( settings.collide == false )
        {
            shapeDef.filter.categoryBits = 2;
            shapeDef.filter.maskBits = 1;
        }

        uint state = seed;
        int index = 0;
        for ( int i = 0; i < MESH_DROP_GRID_COUNT; ++i )
        {
            for ( int j = 0; j < MESH_DROP_GRID_COUNT; ++j )
            {
                // Draw for every body so a solo body gets the same velocity it has in the full drop
                b3Vec3 linearVelocity = RandomVec3Uniform( &state, -1.0f, 1.0f );
                b3Vec3 angularVelocity = RandomVec3Uniform( &state, -5.0f, 5.0f );

                if ( settings.soloIndex >= 0 && settings.soloIndex != index )
                {
                    bodies[index] = b3_nullBodyId;
                    index += 1;
                    continue;
                }

                bodyDef.position = V3( DROP_SPACING * ( i - 0.5f * MESH_DROP_GRID_COUNT ), DROP_HEIGHT,
                                       DROP_SPACING * ( j - 0.5f * MESH_DROP_GRID_COUNT ) );
                bodyDef.linearVelocity = linearVelocity;
                bodyDef.angularVelocity = angularVelocity;
                bodyDef.userData = (void*)(nint)( index + 1 );
                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                switch ( settings.shape )
                {
                    case e_meshDropBox:
                        b3CreateHullShape( bodyId, in shapeDef, in box._base );
                        break;
                    case e_meshDropCapsule:
                        b3CreateCapsuleShape( bodyId, in shapeDef, in capsule );
                        break;
                    case e_meshDropCylinder:
                        b3CreateHullShape( bodyId, in shapeDef, in *cylinder );
                        break;
                    default:
                        b3CreateSphereShape( bodyId, in shapeDef, in sphere );
                        break;
                }

                bodies[index] = bodyId;
                index += 1;
            }
        }
    }

    // Grid index from body user data, or -1 if the body is not part of the drop
    public static int GetMeshDropBodyIndex( void* userData )
    {
        nint value = (nint)userData;
        return 1 <= value && value <= MESH_DROP_BODY_COUNT ? (int)value - 1 : -1;
    }

    // Starts tracking a new generation
    public static void ResetMeshDropDepth( ref MeshDropDepth depth, MeshDropSettings settings, b3HullData* cylinder )
    {
        // Same heights as b3CreateWaveMesh
        WaveGrid grid = GetWaveGrid( settings.rough );
        float omegaZ = 2.0f * B3_PI * grid.rowFrequency * grid.cellWidth;
        float omegaX = 2.0f * B3_PI * grid.columnFrequency * grid.cellWidth;
        for ( int i = 0; i <= grid.count; ++i )
        {
            depth.rowHeights[i] = b3ComputeCosSin( omegaX * i ).sine;
            depth.columnHeights[i] = b3ComputeCosSin( omegaZ * i ).sine;
        }

        depth.waveCount = grid.count;
        depth.cellWidth = grid.cellWidth;
        depth.waveAmplitude = settings.amplitude;
        depth.amplitude = MathF.Abs( settings.amplitude );
        depth.probeCount = 0;
        depth.radius = 0.0f;

        switch ( settings.shape )
        {
            case e_meshDropBox:
            case e_meshDropCylinder:
            {
                b3BoxHull box = MakeDropBox();
                b3HullData* hull = settings.shape == e_meshDropBox ? &box._base : cylinder;
                b3Vec3* points = b3GetHullPoints( hull );
                int count = hull->vertexCount < MESH_DROP_MAX_PROBES ? hull->vertexCount : MESH_DROP_MAX_PROBES;
                for ( int i = 0; i < count; ++i )
                {
                    depth.probes[i] = points[i];
                }
                depth.probeCount = count;
            }
            break;

            case e_meshDropCapsule:
                depth.probes[0] = V3( 0.0f, -CAPSULE_HALF_LENGTH, 0.0f );
                depth.probes[1] = V3( 0.0f, CAPSULE_HALF_LENGTH, 0.0f );
                depth.probeCount = 2;
                depth.radius = BODY_RADIUS;
                break;

            default:
                depth.probes[0] = b3Vec3_zero;
                depth.probeCount = 1;
                depth.radius = BODY_RADIUS;
                break;
        }

        float maxLength = 0.0f;
        for ( int i = 0; i < depth.probeCount; ++i )
        {
            maxLength = fmaxf( maxLength, b3Length( depth.probes[i] ) );
        }
        depth.boundingRadius = maxLength + depth.radius;

        for ( int i = 0; i < MESH_DROP_BODY_COUNT; ++i )
        {
            depth.bodyDepths[i] = -FLT_MAX;
        }

        depth.maxDepth = -FLT_MAX;
        depth.maxIndex = -1;
        depth.maxStep = 0;
        depth.stepCount = 0;
    }

    // Signed distance to the plane of the wave triangle under the point. Exact away from the folds, where
    // it reads a little deep on a crest and shallow in a valley.
    private static float GetWaveDistance( ref MeshDropDepth depth, b3Vec3 p )
    {
        float w = depth.cellWidth;
        float origin = -0.5f * depth.waveCount * w;
        float u = ( p.x - origin ) / w;
        float v = ( p.z - origin ) / w;
        int ix = b3ClampInt( (int)MathF.Floor( u ), 0, depth.waveCount - 1 );
        int iz = b3ClampInt( (int)MathF.Floor( v ), 0, depth.waveCount - 1 );

        float amplitude = depth.waveAmplitude;
        float ha = amplitude * depth.rowHeights[ix] * depth.columnHeights[iz];
        float hb = amplitude * depth.rowHeights[ix] * depth.columnHeights[iz + 1];
        float hc = amplitude * depth.rowHeights[ix + 1] * depth.columnHeights[iz + 1];
        float hd = amplitude * depth.rowHeights[ix + 1] * depth.columnHeights[iz];

        // The cell diagonal runs from a to c, matching b3CreateWaveMesh
        b3Vec3 a = V3( origin + ix * w, ha, origin + iz * w );
        b3Vec3 ac = V3( w, hc - ha, w );
        b3Vec3 side = v - iz >= u - ix ? V3( 0.0f, hb - ha, w ) : V3( w, hd - ha, 0.0f );
        b3Vec3 normal = b3Normalize( b3Cross( side, ac ) );
        if ( normal.y < 0.0f )
        {
            normal = b3Neg( normal );
        }

        return b3Dot( normal, b3Sub( p, a ) );
    }

    // Call after each world step
    public static void UpdateMeshDropDepth( b3WorldId worldId, ref MeshDropDepth depth )
    {
        depth.stepCount += 1;

        b3BodyEvents events = b3World_GetBodyEvents( worldId );
        for ( int i = 0; i < events.moveCount; ++i )
        {
            b3BodyMoveEvent* moveEvent = events.moveEvents + i;
            int index = GetMeshDropBodyIndex( moveEvent->userData );
            if ( index < 0 )
            {
                continue;
            }

            b3WorldTransform transform = moveEvent->transform;
            if ( (float)transform.p.y - depth.boundingRadius > depth.amplitude )
            {
                continue;
            }

            float sink = -FLT_MAX;
            for ( int j = 0; j < depth.probeCount; ++j )
            {
                b3Pos point = b3TransformWorldPoint( transform, depth.probes[j] );
                b3Vec3 p = V3( (float)point.x, (float)point.y, (float)point.z );
                sink = fmaxf( sink, depth.radius - GetWaveDistance( ref depth, p ) );
            }

            if ( sink > depth.bodyDepths[index] )
            {
                depth.bodyDepths[index] = sink;
            }

            if ( sink > depth.maxDepth )
            {
                depth.maxDepth = sink;
                depth.maxIndex = index;
                depth.maxStep = depth.stepCount;
            }
        }
    }

    // Number of bodies that sank deeper than each depth level. counts holds MESH_DROP_DEPTH_LEVEL_COUNT entries.
    public static void GetMeshDropDepthCounts( in MeshDropDepth depth, Span<int> counts )
    {
        for ( int level = 0; level < MESH_DROP_DEPTH_LEVEL_COUNT; ++level )
        {
            float threshold = g_meshDropDepthLevels[level] * B3_LINEAR_SLOP;
            int count = 0;
            for ( int i = 0; i < MESH_DROP_BODY_COUNT; ++i )
            {
                count += depth.bodyDepths[i] > threshold ? 1 : 0;
            }
            counts[level] = count;
        }
    }
}
