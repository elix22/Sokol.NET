// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/ghost_collisions.h / ghost_collisions.c
using System.Runtime.CompilerServices;

namespace Box3DSamples;

// Ghost collision scenes, shared by the Mesh / Ghost Collisions sample and the headless ghost scan.
// Each ground is a profile in the xy-plane extruded along z and finely tessellated, so a sliding
// body crosses many internal edges. A manifold that pushes on the body is a ghost when its normal
// points outside the span of face normals under the body. Those are the ones that block or launch
// a body.

public enum GhostScene
{
    e_ghostFlat,
    e_ghostConcave,
    e_ghostCliff,
    e_ghostCrest,
    e_ghostBumps,
    e_ghostInternal,
    e_ghostChamfer,
    e_ghostRail,
    e_ghostBeams,
    e_ghostSceneCount
}

public enum GhostBody
{
    e_ghostBox,
    e_ghostHCapsule,
    e_ghostVCapsule,
    e_ghostSphere,
    e_ghostCylinder,
    e_ghostBodyCount
}

public struct GhostSettings
{
    public GhostScene scene;
    public GhostBody body;
    public int peelPreset;
    public bool mirror;

    // Build the ground from height fields instead of meshes. Each height field is its own shape.
    public bool heightField;

    public float cellSize;
    public float speed;

    // Degrees
    public float yaw;

    public float friction;
    public bool fixedRotation;
    public bool speculative;
}

public struct GhostReport
{
    public b3Pos point;
    public b3Vec3 normal;
    public float separation;
    public float impulse;
}

[InlineArray( GhostCollisionsLib.GHOST_MAX_PROFILE_POINTS )]
public struct b3Vec2Array128
{
    private b3Vec2 _e;
}

[InlineArray( 2 )]
public struct b3BodyIdArray2
{
    private b3BodyId _e;
}

// C: b3MeshData* meshes[2]. An InlineArray cannot hold a pointer type.
public unsafe struct b3MeshDataPtrArray2
{
    private b3MeshData* _e0;
    private b3MeshData* _e1;

    public b3MeshData* this[int index]
    {
        readonly get
        {
            B3_ASSERT( 0 <= index && index < 2 );
            return index == 0 ? _e0 : _e1;
        }
        set
        {
            B3_ASSERT( 0 <= index && index < 2 );
            if ( index == 0 )
            {
                _e0 = value;
            }
            else
            {
                _e1 = value;
            }
        }
    }
}

// C: b3HeightFieldData* heightFields[2]. An InlineArray cannot hold a pointer type.
public unsafe struct b3HeightFieldDataPtrArray2
{
    private b3HeightFieldData* _e0;
    private b3HeightFieldData* _e1;

    public b3HeightFieldData* this[int index]
    {
        readonly get
        {
            B3_ASSERT( 0 <= index && index < 2 );
            return index == 0 ? _e0 : _e1;
        }
        set
        {
            B3_ASSERT( 0 <= index && index < 2 );
            if ( index == 0 )
            {
                _e0 = value;
            }
            else
            {
                _e1 = value;
            }
        }
    }
}

public unsafe struct GhostCollisionsData
{
    public GhostSettings settings;
    public b3Vec2Array128 profile;
    public int profileCount;

    // The ground spans x in [-halfLength, halfLength] and z in [-halfWidth, halfWidth]
    public float halfLength;
    public float halfWidth;
    public b3MeshDataPtrArray2 meshes;
    public int meshCount;

    // A height field shape has no local transform, so each one gets its own static body
    public b3HeightFieldDataPtrArray2 heightFields;
    public b3BodyIdArray2 heightBodyIds;
    public int heightFieldCount;
    public b3HullData* cylinder;
    public b3HullData* peelCylinder;
    public b3BodyId groundId;
    public b3BodyId bodyId;
    public b3ShapeId shapeId;

    // Body bounds at the start of the step, where the contacts were computed. A fast body can cross a fold
    // within a step, so the bounds after the step can miss the face a contact came from.
    public b3AABB contactBounds;

    // Steps in the current run
    public int runSteps;

    // Completed runs, each ending when the body reaches the end or falls off
    public int runCount;

    public int runGhostCount;
    public int ghostCount;
}

public static unsafe class GhostCollisionsLib
{
    // A conveyor side rail along x, the floor is on the -z side
    public const float GHOST_RAIL_HEIGHT = 0.35f;
    public const float GHOST_RAIL_THICKNESS = 0.08f;

    // The beam ghost depends on how the body phases with the pits, at the default speed the box misses it
    public const float GHOST_BEAM_SPEED = 8.0f;

    // Mesh variants of the PEEL InternalEdges presets
    public const int GHOST_PEEL_PRESET_COUNT = 4;

    // Chamfer has the longest profile
    public const int GHOST_MAX_PROFILE_POINTS = 128;

    private const float GHOST_HALF_LENGTH = 20.0f;
    private const float GHOST_HALF_WIDTH = 3.0f;
    private const float GHOST_START_X = -16.0f;

    // The rail deflects the body sideways and the floor is frictionless, so a narrow floor ends the run off
    // the side instead of at the far end
    private const float GHOST_RAIL_HALF_LENGTH = ( 0.5f * GHOST_HALF_LENGTH );
    private const float GHOST_RAIL_HALF_WIDTH = ( 2.0f * GHOST_HALF_WIDTH );

    // A run takes about 144 steps, clear of 150 where the 900 step scan would flip between 5 and 6 runs
    private const float GHOST_RAIL_START_X = -5.3f;

    // A 34 degree chamfer like the s&box beams
    private const float GHOST_CHAMFER_WIDTH = 0.05f;
    private const float GHOST_CHAMFER_DROP = ( GHOST_CHAMFER_WIDTH / 1.5f );

    private const float GHOST_RAIL_SKIRT = 0.4f;

    // The s&box beam floor at 1/30 m per inch, rounded to whole chamfer cells so a height field grid holds every
    // vertex. Beams with chamfered tops over deep pits, the 0.8 m hull always spans a pit.
    private const int GHOST_BEAM_COUNT = 20;
    private const float GHOST_BEAM_START_X = -8.0f;
    private const float GHOST_BEAM_PITCH = 0.75f;
    private const float GHOST_BEAM_WIDTH = 0.4f;
    private const float GHOST_BEAM_PIT_DEPTH = 0.8f;

    private struct PeelPreset
    {
        public int columnCount;
        public float scaleX;
        public float startZ;

        public PeelPreset( int columnCount, float scaleX, float startZ )
        {
            this.columnCount = columnCount;
            this.scaleX = scaleX;
            this.startZ = startZ;
        }
    }

    private static readonly PeelPreset[] s_peelPresets = {
        new PeelPreset( 4, 0.1f, -55.0f ),
        new PeelPreset( 4, 0.1f, -54.0f ),
        new PeelPreset( 4, 0.01f, -55.0f ),
        new PeelPreset( 16, 0.01f, -54.0f ),
    };

    public static readonly string[] g_ghostSceneNames = {
        "Flat", "Concave", "Cliff", "Crest", "Bumps", "Internal", "Chamfer", "Rail", "Beams",
    };

    public static readonly string[] g_ghostBodyNames = { "Box", "H Capsule", "V Capsule", "Sphere", "Cylinder" };

    public static readonly string[] g_ghostPeelPresetNames = {
        "4.1:-55",
        "4.1:-54",
        "4.01:-55",
        "16.01:-54",
    };

    public static GhostSettings GetDefaultGhostSettings()
    {
        GhostSettings settings = new GhostSettings
        {
            scene = GhostScene.e_ghostFlat,
            body = GhostBody.e_ghostBox,
            peelPreset = 0,
            mirror = false,
            heightField = false,
            cellSize = 0.25f,
            speed = 6.0f,
            yaw = 0.0f,
            friction = 0.0f,
            fixedRotation = false,
            speculative = true,
        };
        return settings;
    }

    private struct MeshBuilder
    {
        public b3Vec3* vertices;
        public int vertexCount;
        public int* indices;
        public int indexCount;
    }

    // The profile runs in +x with the solid below it. The mirror flips x in the data and the mesh
    // scale flips it back, so the world geometry is the same either way.
    private static void AddGrid( MeshBuilder* builder, b3Vec2* points, int pointCount, float halfWidth, int zCount, bool alternate,
                                 bool mirror )
    {
        float sign = mirror ? -1.0f : 1.0f;
        int stride = zCount + 1;
        int @base = builder->vertexCount;

        builder->vertices = (b3Vec3*)NativeMemory.Realloc( builder->vertices,
                                                           (nuint)( ( builder->vertexCount + pointCount * stride ) * sizeof( b3Vec3 ) ) );
        for ( int i = 0; i < pointCount; ++i )
        {
            for ( int j = 0; j <= zCount; ++j )
            {
                float z = -halfWidth + 2.0f * halfWidth * (float)j / (float)zCount;
                builder->vertices[builder->vertexCount++] = V3( sign * points[i].x, points[i].y, z );
            }
        }

        int triangleCount = 2 * ( pointCount - 1 ) * zCount;
        builder->indices = (int*)NativeMemory.Realloc( builder->indices,
                                                       (nuint)( ( builder->indexCount + 3 * triangleCount ) * sizeof( int ) ) );
        int* corners = stackalloc int[6];
        for ( int i = 0; i + 1 < pointCount; ++i )
        {
            for ( int j = 0; j < zCount; ++j )
            {
                int a = @base + i * stride + j;
                int b = a + 1;
                int c = a + stride + 1;
                int d = a + stride;

                corners[0] = a;
                corners[1] = b;
                corners[2] = c;
                corners[3] = c;
                corners[4] = d;
                corners[5] = a;

                // Alternate the diagonal like cooked level geometry
                if ( alternate && ( ( i + j ) & 1 ) != 0 )
                {
                    corners[0] = a;
                    corners[1] = b;
                    corners[2] = d;
                    corners[3] = b;
                    corners[4] = c;
                    corners[5] = d;
                }

                for ( int k = 0; k < 6; k += 3 )
                {
                    builder->indices[builder->indexCount++] = corners[k];
                    builder->indices[builder->indexCount++] = mirror ? corners[k + 2] : corners[k + 1];
                    builder->indices[builder->indexCount++] = mirror ? corners[k + 1] : corners[k + 2];
                }
            }
        }
    }

    private static void AddStrip( MeshBuilder* builder, b3Vec2* profile, int count, float cellSize, float zCell, bool mirror )
    {
        int pointCount = 1;
        for ( int k = 0; k + 1 < count; ++k )
        {
            b3Vec2 a = profile[k];
            b3Vec2 b = profile[k + 1];
            float length = MathF.Sqrt( ( b.x - a.x ) * ( b.x - a.x ) + ( b.y - a.y ) * ( b.y - a.y ) );
            pointCount += b3MaxInt( 1, (int)MathF.Ceiling( length / cellSize - 0.01f ) );
        }

        b3Vec2* points = (b3Vec2*)NativeMemory.Alloc( (nuint)( pointCount * sizeof( b3Vec2 ) ) );
        int index = 0;
        points[index++] = profile[0];
        for ( int k = 0; k + 1 < count; ++k )
        {
            b3Vec2 a = profile[k];
            b3Vec2 b = profile[k + 1];
            float length = MathF.Sqrt( ( b.x - a.x ) * ( b.x - a.x ) + ( b.y - a.y ) * ( b.y - a.y ) );
            int n = b3MaxInt( 1, (int)MathF.Ceiling( length / cellSize - 0.01f ) );
            for ( int s = 1; s <= n; ++s )
            {
                float t = (float)s / (float)n;
                points[index++] = V2( a.x + t * ( b.x - a.x ), a.y + t * ( b.y - a.y ) );
            }
        }

        int zCount = b3MaxInt( 1, (int)MathF.Ceiling( 2.0f * GHOST_HALF_WIDTH / zCell - 0.01f ) );
        AddGrid( builder, points, pointCount, GHOST_HALF_WIDTH, zCount, true, mirror );
        NativeMemory.Free( points );
    }

    // The rail cross section is a profile in zy extruded along x. Each quad side is its edge direction along
    // the section crossed with x, which is the outward normal for a section traversed with air on the left.
    private static void AddRail( MeshBuilder* builder, b3Vec2* section, int count, float halfLength, float cellSize, bool mirror )
    {
        float sign = mirror ? -1.0f : 1.0f;
        int xCount = b3MaxInt( 1, (int)MathF.Ceiling( 2.0f * halfLength / cellSize - 0.01f ) );
        int stride = xCount + 1;

        int pointCount = 1;
        for ( int k = 0; k + 1 < count; ++k )
        {
            float dz = section[k + 1].x - section[k].x;
            float dy = section[k + 1].y - section[k].y;
            pointCount += b3MaxInt( 1, (int)MathF.Ceiling( MathF.Sqrt( dz * dz + dy * dy ) / cellSize - 0.01f ) );
        }

        builder->vertices = (b3Vec3*)NativeMemory.Realloc( builder->vertices, (nuint)( pointCount * stride * sizeof( b3Vec3 ) ) );
        int index = 0;
        for ( int k = 0; k < count; ++k )
        {
            int n = 1;
            if ( k + 1 < count )
            {
                float dz = section[k + 1].x - section[k].x;
                float dy = section[k + 1].y - section[k].y;
                n = b3MaxInt( 1, (int)MathF.Ceiling( MathF.Sqrt( dz * dz + dy * dy ) / cellSize - 0.01f ) );
            }

            // The last point only closes the final segment
            int last = k + 1 < count ? n : 1;
            for ( int s = 0; s < last; ++s )
            {
                float t = k + 1 < count ? (float)s / (float)n : 0.0f;
                b3Vec2 a = section[k];
                b3Vec2 b = k + 1 < count ? section[k + 1] : a;
                float z = a.x + t * ( b.x - a.x );
                float y = a.y + t * ( b.y - a.y );
                for ( int j = 0; j <= xCount; ++j )
                {
                    float x = -halfLength + 2.0f * halfLength * (float)j / (float)xCount;
                    builder->vertices[index++] = V3( sign * x, y, z );
                }
            }
        }

        builder->vertexCount = index;

        int triangleCount = 2 * ( pointCount - 1 ) * xCount;
        builder->indices = (int*)NativeMemory.Realloc( builder->indices, (nuint)( 3 * triangleCount * sizeof( int ) ) );
        builder->indexCount = 0;
        int* corners = stackalloc int[6];
        for ( int i = 0; i + 1 < pointCount; ++i )
        {
            for ( int j = 0; j < xCount; ++j )
            {
                int a = i * stride + j;
                int b = a + 1;
                int c = a + stride + 1;
                int d = a + stride;

                corners[0] = a;
                corners[1] = d;
                corners[2] = c;
                corners[3] = c;
                corners[4] = b;
                corners[5] = a;
                if ( ( ( i + j ) & 1 ) != 0 )
                {
                    corners[0] = a;
                    corners[1] = d;
                    corners[2] = b;
                    corners[3] = d;
                    corners[4] = c;
                    corners[5] = b;
                }

                for ( int k = 0; k < 6; k += 3 )
                {
                    builder->indices[builder->indexCount++] = corners[k];
                    builder->indices[builder->indexCount++] = mirror ? corners[k + 2] : corners[k + 1];
                    builder->indices[builder->indexCount++] = mirror ? corners[k + 1] : corners[k + 2];
                }
            }
        }
    }

    private static float EvaluateRail( float z, float cellZ )
    {
        if ( z < -0.5f * cellZ )
        {
            return 0.0f;
        }

        return z < 0.5f * cellZ ? GHOST_RAIL_HEIGHT : -GHOST_RAIL_SKIRT;
    }

    private static void AddMesh( GhostCollisionsData* data, MeshBuilder* builder, bool frictionless )
    {
        b3MeshDef meshDef = default;
        meshDef.vertices = builder->vertices;
        meshDef.indices = builder->indices;
        meshDef.vertexCount = builder->vertexCount;
        meshDef.triangleCount = builder->indexCount / 3;
        meshDef.weldVertices = true;
        meshDef.weldTolerance = 0.001f;
        meshDef.identifyEdges = true;

        // C: b3CreateMesh( &meshDef, NULL, 0 )
        b3MeshData* mesh = b3CreateMesh( in meshDef, ref Unsafe.NullRef<int>(), 0 );
        data->meshes[data->meshCount++] = mesh;

        b3Vec3 scale = data->settings.mirror ? V3( -1.0f, 1.0f, 1.0f ) : b3Vec3_one;
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        if ( frictionless )
        {
            shapeDef.baseMaterial.friction = 0.0f;
        }
        b3CreateMeshShape( data->groundId, in shapeDef, in *mesh, scale );

        builder->vertexCount = 0;
        builder->indexCount = 0;
    }

    // The bodies holding height field shapes must go first
    private static void DestroyGhostGroundData( GhostCollisionsData* data )
    {
        for ( int i = 0; i < data->meshCount; ++i )
        {
            b3DestroyMesh( data->meshes[i] );
            data->meshes[i] = null;
        }
        data->meshCount = 0;

        for ( int i = 0; i < data->heightFieldCount; ++i )
        {
            b3DestroyHeightField( data->heightFields[i] );
            data->heightFields[i] = null;
        }
        data->heightFieldCount = 0;
    }

    private static void PushProfile( GhostCollisionsData* data, float x, float y )
    {
        if ( data->profileCount < GHOST_MAX_PROFILE_POINTS )
        {
            data->profile[data->profileCount++] = V2( x, y );
        }
    }

    // The profile is a function of x, a vertical step has two points at the same x
    private static float EvaluateProfile( GhostCollisionsData* data, float x )
    {
        b3Vec2* profile = (b3Vec2*)&data->profile;
        int count = data->profileCount;
        for ( int k = 0; k + 1 < count; ++k )
        {
            if ( x <= profile[k + 1].x )
            {
                float dx = profile[k + 1].x - profile[k].x;
                float t = dx > 0.0f ? b3ClampFloat( ( x - profile[k].x ) / dx, 0.0f, 1.0f ) : 1.0f;
                return profile[k].y + t * ( profile[k + 1].y - profile[k].y );
            }
        }

        return profile[count - 1].y;
    }

    private static int GetCellCount( float length, float cellSize )
    {
        return b3MaxInt( 1, (int)MathF.Ceiling( length / cellSize - 0.01f ) );
    }

    // Samples the profile on a grid spanning x0 to x1. The mirror samples in reverse and turns the body half
    // way around y, so the world geometry is the same either way. All tiles of a scene share one height range
    // so their quantized heights line up at a seam.
    private static void AddHeightField( b3WorldId worldId, GhostCollisionsData* data, float x0, float x1, int cellCountX, float halfWidth,
                                        int cellCountZ, bool frictionless )
    {
        float minHeight = FLT_MAX;
        float maxHeight = -FLT_MAX;
        for ( int k = 0; k < data->profileCount; ++k )
        {
            minHeight = b3MinFloat( minHeight, data->profile[k].y );
            maxHeight = b3MaxFloat( maxHeight, data->profile[k].y );
        }

        bool mirror = data->settings.mirror;
        int countX = cellCountX + 1;
        int countZ = cellCountZ + 1;
        float cellX = ( x1 - x0 ) / (float)cellCountX;
        float cellZ = 2.0f * halfWidth / (float)cellCountZ;

        // The mirror turns the body half way around y, which also reverses z
        bool rail = data->settings.scene == GhostScene.e_ghostRail;
        float* heights = (float*)NativeMemory.Alloc( (nuint)( countX * countZ * sizeof( float ) ) );
        for ( int row = 0; row < countZ; ++row )
        {
            float z = mirror ? halfWidth - cellZ * (float)row : -halfWidth + cellZ * (float)row;
            for ( int column = 0; column < countX; ++column )
            {
                float x = mirror ? x1 - cellX * (float)column : x0 + cellX * (float)column;
                heights[row * countX + column] = rail ? EvaluateRail( z, cellZ ) : EvaluateProfile( data, x );
            }
        }

        b3HeightFieldDef def = default;
        def.heights = heights;
        def.scale = V3( cellX, 1.0f, cellZ );
        def.countX = countX;
        def.countZ = countZ;
        def.globalMinimumHeight = minHeight;
        def.globalMaximumHeight = maxHeight;
        b3HeightFieldData* heightField = b3CreateHeightField( in def );
        NativeMemory.Free( heights );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        if ( mirror )
        {
            bodyDef.position = V3( x1, 0.0f, halfWidth );
            bodyDef.rotation = Q( 0.0f, 1.0f, 0.0f, 0.0f );
        }
        else
        {
            bodyDef.position = V3( x0, 0.0f, -halfWidth );
        }

        b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        if ( frictionless )
        {
            shapeDef.baseMaterial.friction = 0.0f;
        }
        b3CreateHeightFieldShape( bodyId, in shapeDef, in *heightField );

        data->heightFields[data->heightFieldCount] = heightField;
        data->heightBodyIds[data->heightFieldCount] = bodyId;
        data->heightFieldCount += 1;
    }

    // Rebuild the ground after a scene, preset, mirror, height field or cell size change. Relaunch after this.
    public static void CreateGhostGround( b3WorldId worldId, ref GhostCollisionsData data )
    {
        fixed ( GhostCollisionsData* d = &data )
        {
            CreateGhostGround( worldId, d );
        }
    }

    private static void CreateGhostGround( b3WorldId worldId, GhostCollisionsData* data )
    {
        if ( B3_IS_NON_NULL( data->groundId ) )
        {
            b3DestroyBody( data->groundId );
        }

        for ( int i = 0; i < data->heightFieldCount; ++i )
        {
            b3DestroyBody( data->heightBodyIds[i] );
        }

        DestroyGhostGroundData( data );

        b3BodyDef bodyDef = b3DefaultBodyDef();
        data->groundId = b3CreateBody( worldId, in bodyDef );

        GhostSettings* settings = &data->settings;
        bool rail = settings->scene == GhostScene.e_ghostRail;
        float h = rail ? GHOST_RAIL_HALF_LENGTH : GHOST_HALF_LENGTH;
        data->profileCount = 0;
        data->halfLength = h;
        data->halfWidth = rail ? GHOST_RAIL_HALF_WIDTH : GHOST_HALF_WIDTH;

        switch ( settings->scene )
        {
            case GhostScene.e_ghostConcave:
            {
                float slope = 8.0f * B3_PI / 180.0f;
                PushProfile( data, -h, h * MathF.Tan( slope ) );
                PushProfile( data, 0.0f, 0.0f );
                PushProfile( data, h, 0.0f );
            }
            break;

            case GhostScene.e_ghostCliff:
                // A height field cannot hold a vertical wall, so there the drop takes one cell
                PushProfile( data, -h, 3.0f );
                PushProfile( data, 0.0f, 3.0f );
                PushProfile( data, settings->heightField ? settings->cellSize : 0.0f, 0.0f );
                PushProfile( data, h, 0.0f );
                break;

            case GhostScene.e_ghostCrest:
                PushProfile( data, -h, 0.0f );
                PushProfile( data, -10.0f, 0.0f );
                PushProfile( data, 0.0f, 1.0f );
                PushProfile( data, 10.0f, 0.0f );
                PushProfile( data, h, 0.0f );
                break;

            case GhostScene.e_ghostBumps:
                // Gentle folds of a few degrees, the range that only flat edge suppression misses
                for ( int i = 0; i <= 80; ++i )
                {
                    float x = -h + 0.5f * (float)i;
                    float y = x < -10.0f ? 0.0f : 0.05f * ( 1.0f - MathF.Cos( B3_PI * x ) );
                    PushProfile( data, x, y );
                }
                break;

            case GhostScene.e_ghostInternal:
                // PEEL's curved mesh: 32 rows 4 m apart, each step up 1.25 times the last, sliding toward +x
                for ( int i = 31; i >= 0; --i )
                {
                    PushProfile( data, 62.0f - 4.0f * (float)i, 1.0f + 0.1f * MathF.Pow( 1.25f, (float)i ) );
                }
                break;

            case GhostScene.e_ghostChamfer:
                // Flat tops at y = 0 with a chamfered notch every meter. A body crossing a notch overhangs both
                // chamfers while its bottom rests on the convex top edges.
                PushProfile( data, -h, 0.0f );
                for ( int i = 0; i < 30; ++i )
                {
                    float x = -8.0f + (float)i;
                    PushProfile( data, x, 0.0f );
                    PushProfile( data, x + GHOST_CHAMFER_WIDTH, -GHOST_CHAMFER_DROP );
                    PushProfile( data, x + 2.0f * GHOST_CHAMFER_WIDTH, -GHOST_CHAMFER_DROP );
                    PushProfile( data, x + 3.0f * GHOST_CHAMFER_WIDTH, 0.0f );
                }
                PushProfile( data, h, 0.0f );
                break;

            case GhostScene.e_ghostRail:
                // Cross section in zy, from the floor up the inner wall, over the top and down the outer skirt
                PushProfile( data, -data->halfWidth, 0.0f );
                PushProfile( data, 0.0f, 0.0f );
                PushProfile( data, 0.0f, GHOST_RAIL_HEIGHT );
                PushProfile( data, GHOST_RAIL_THICKNESS, GHOST_RAIL_HEIGHT );
                PushProfile( data, GHOST_RAIL_THICKNESS, -GHOST_RAIL_SKIRT );
                break;

            case GhostScene.e_ghostBeams:
            {
                // A height field cannot hold the vertical pit walls, so there each wall takes one cell
                float wallRun = settings->heightField ? GHOST_CHAMFER_WIDTH : 0.0f;
                PushProfile( data, -h, 0.0f );
                for ( int i = 0; i + 1 < GHOST_BEAM_COUNT; ++i )
                {
                    float pitLeft = GHOST_BEAM_START_X + GHOST_BEAM_PITCH * (float)i + GHOST_BEAM_WIDTH;
                    float pitRight = GHOST_BEAM_START_X + GHOST_BEAM_PITCH * (float)( i + 1 );
                    PushProfile( data, pitLeft - GHOST_CHAMFER_WIDTH, 0.0f );
                    PushProfile( data, pitLeft, -GHOST_CHAMFER_DROP );
                    PushProfile( data, pitLeft + wallRun, -GHOST_BEAM_PIT_DEPTH );
                    PushProfile( data, pitRight - wallRun, -GHOST_BEAM_PIT_DEPTH );
                    PushProfile( data, pitRight, -GHOST_CHAMFER_DROP );
                    PushProfile( data, pitRight + GHOST_CHAMFER_WIDTH, 0.0f );
                }
                PushProfile( data, h, 0.0f );
            }
            break;

            default:
                PushProfile( data, -h, 0.0f );
                PushProfile( data, h, 0.0f );
                break;
        }

        MeshBuilder builder = default;
        float cellSize = settings->cellSize;
        bool mirror = settings->mirror;
        float groundHalfWidth = data->halfWidth;
        int cellCountZ = GetCellCount( 2.0f * groundHalfWidth, cellSize );
        b3Vec2* profile = (b3Vec2*)&data->profile;

        if ( settings->heightField )
        {
            if ( settings->scene == GhostScene.e_ghostInternal )
            {
                // One grid line per profile row, as in the mesh
                PeelPreset preset = s_peelPresets[settings->peelPreset];
                int zCount = preset.columnCount - 1;
                data->halfWidth = 20.0f * preset.scaleX * (float)zCount;
                float x0 = data->profile[0].x;
                float x1 = data->profile[data->profileCount - 1].x;
                AddHeightField( worldId, data, x0, x1, data->profileCount - 1, data->halfWidth, zCount, true );

                b3BoxHull box = b3MakeOffsetBoxHull( 140.0f, 1.0f, 30.0f, V3( 65.0f, -1.0f, 0.0f ) );
                b3ShapeDef shapeDef = b3DefaultShapeDef();
                b3CreateHullShape( data->groundId, in shapeDef, in box._base );
            }
            else if ( settings->scene == GhostScene.e_ghostChamfer || settings->scene == GhostScene.e_ghostBeams )
            {
                // One cell per chamfer puts every notch vertex on the grid
                AddHeightField( worldId, data, -h, h, GetCellCount( 2.0f * h, GHOST_CHAMFER_WIDTH ), groundHalfWidth, cellCountZ,
                                false );
            }
            else
            {
                AddHeightField( worldId, data, -h, h, GetCellCount( 2.0f * h, cellSize ), groundHalfWidth, cellCountZ, false );
            }
        }
        else if ( settings->scene == GhostScene.e_ghostRail )
        {
            AddRail( &builder, profile, data->profileCount, h, cellSize, mirror );
            AddMesh( data, &builder, false );
        }
        else if ( settings->scene == GhostScene.e_ghostInternal )
        {
            // The mesh has no friction and the ground plane under it does, as in PEEL
            PeelPreset preset = s_peelPresets[settings->peelPreset];
            int zCount = preset.columnCount - 1;
            float halfWidth = 20.0f * preset.scaleX * (float)zCount;
            AddGrid( &builder, profile, data->profileCount, halfWidth, zCount, false, mirror );
            data->halfWidth = halfWidth;
            AddMesh( data, &builder, true );

            b3BoxHull box = b3MakeOffsetBoxHull( 140.0f, 1.0f, 30.0f, V3( 65.0f, -1.0f, 0.0f ) );
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape( data->groundId, in shapeDef, in box._base );
        }
        else
        {
            AddStrip( &builder, profile, data->profileCount, cellSize, cellSize, mirror );
            AddMesh( data, &builder, false );
        }

        NativeMemory.Free( builder.vertices );
        NativeMemory.Free( builder.indices );
    }

    // Launch a new body from the start, after a body, speed, yaw, friction or rotation change
    public static void LaunchGhostBody( b3WorldId worldId, ref GhostCollisionsData data )
    {
        fixed ( GhostCollisionsData* d = &data )
        {
            LaunchGhostBody( worldId, d );
        }
    }

    private static void LaunchGhostBody( b3WorldId worldId, GhostCollisionsData* data )
    {
        if ( B3_IS_NON_NULL( data->bodyId ) )
        {
            b3DestroyBody( data->bodyId );
        }

        GhostSettings* settings = &data->settings;

        // PEEL drops its bodies from rest, sized in meters rather than tenths
        bool peel = settings->scene == GhostScene.e_ghostInternal;
        float boxHalf = peel ? 1.0f : 0.2f;
        float capsuleRadius = peel ? 1.0f : 0.2f;
        float capsuleHalf = peel ? 2.0f : 0.4f;
        float sphereRadius = peel ? 1.0f : 0.25f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3BodyType.b3_dynamicBody;
        bodyDef.enableContactRecycling = false;
        b3Quat yaw = b3MakeQuatFromAxisAngle( b3Vec3_axisY, settings->yaw * B3_PI / 180.0f );

        if ( peel )
        {
            bodyDef.position = V3( s_peelPresets[settings->peelPreset].startZ, 80.0f, 0.0f );
            bodyDef.rotation = yaw;
        }
        else if ( settings->scene == GhostScene.e_ghostRail )
        {
            // Dropped across the rail top, pitched so a box face sweeps into the rail edge at an angle. The real
            // contact is edge on edge and perpendicular to the rail, a face normal there leans along the rail
            // and catches the body. Found in the Conveyor Circuit sample.
            b3Quat pitch = b3MakeQuatFromAxisAngle( b3Vec3_axisZ, 60.0f * B3_PI / 180.0f );
            bodyDef.position = V3( GHOST_RAIL_START_X, GHOST_RAIL_HEIGHT + 0.45f, -0.15f );
            bodyDef.rotation = b3MulQuat( pitch, yaw );
            bodyDef.linearVelocity = V3( settings->speed, 0.0f, 0.0f );
        }
        else
        {
            int segment = 0;
            for ( int k = 0; k + 1 < data->profileCount; ++k )
            {
                if ( data->profile[k].x <= GHOST_START_X && GHOST_START_X < data->profile[k + 1].x )
                {
                    segment = k;
                    break;
                }
            }

            b3Vec2 a = data->profile[segment];
            b3Vec2 b = data->profile[segment + 1];
            float length = MathF.Sqrt( ( b.x - a.x ) * ( b.x - a.x ) + ( b.y - a.y ) * ( b.y - a.y ) );
            b3Vec2 d = V2( ( b.x - a.x ) / length, ( b.y - a.y ) / length );
            b3Vec2 n = V2( -d.y, d.x );
            float y = a.y + ( GHOST_START_X - a.x ) * d.y / d.x;

            float lift = boxHalf;
            if ( settings->body == GhostBody.e_ghostSphere )
            {
                lift = sphereRadius;
            }
            else if ( settings->body == GhostBody.e_ghostVCapsule )
            {
                lift = capsuleHalf + capsuleRadius;
            }
            lift += 0.01f;

            bodyDef.position = V3( GHOST_START_X + lift * n.x, y + lift * n.y, 0.0f );
            b3Quat slope = b3MakeQuatFromAxisAngle( b3Vec3_axisZ, MathF.Atan2( d.y, d.x ) );
            bodyDef.rotation = b3MulQuat( slope, yaw );
            bodyDef.linearVelocity = V3( settings->speed * d.x, settings->speed * d.y, 0.0f );
        }

        bodyDef.fixedRotation = settings->fixedRotation;
        bodyDef.enableSleep = false;
        bodyDef.name = "slider";
        data->bodyId = b3CreateBody( worldId, in bodyDef );

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = settings->friction;
        shapeDef.enableSpeculativeContact = settings->speculative;

        switch ( settings->body )
        {
            case GhostBody.e_ghostBox:
            {
                b3BoxHull box = peel ? b3MakeBoxHull( 1.0f, 1.0f, 1.0f ) : b3MakeBoxHull( 0.4f, 0.2f, 0.4f );
                data->shapeId = b3CreateHullShape( data->bodyId, in shapeDef, in box._base );
            }
            break;

            case GhostBody.e_ghostHCapsule:
            {
                b3Capsule capsule = new b3Capsule { center1 = V3( 0.0f, 0.0f, -capsuleHalf ), center2 = V3( 0.0f, 0.0f, capsuleHalf ), radius = capsuleRadius };
                data->shapeId = b3CreateCapsuleShape( data->bodyId, in shapeDef, in capsule );
            }
            break;

            case GhostBody.e_ghostVCapsule:
            {
                b3Capsule capsule = new b3Capsule { center1 = V3( 0.0f, -capsuleHalf, 0.0f ), center2 = V3( 0.0f, capsuleHalf, 0.0f ), radius = capsuleRadius };
                data->shapeId = b3CreateCapsuleShape( data->bodyId, in shapeDef, in capsule );
            }
            break;

            case GhostBody.e_ghostSphere:
            {
                b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = sphereRadius };
                data->shapeId = b3CreateSphereShape( data->bodyId, in shapeDef, in sphere );
            }
            break;

            default:
                data->shapeId = b3CreateHullShape( data->bodyId, in shapeDef, in *( peel ? data->peelCylinder : data->cylinder ) );
                break;
        }

        data->contactBounds = b3Shape_GetAABB( data->shapeId );
        data->runGhostCount = 0;
        data->runSteps = 0;
    }

    // Creates the ground and launches the body
    public static GhostCollisionsData CreateGhostCollisions( b3WorldId worldId, GhostSettings settings )
    {
        GhostCollisionsData data = default;
        data.settings = settings;
        data.cylinder = b3CreateCylinder( 0.4f, 0.4f, -0.2f, 16 );
        data.peelCylinder = b3CreateCylinder( 2.0f, 1.0f, -1.0f, 16 );
        data.groundId = b3_nullBodyId;
        data.bodyId = b3_nullBodyId;
        data.shapeId = b3_nullShapeId;

        CreateGhostGround( worldId, &data );
        LaunchGhostBody( worldId, &data );
        return data;
    }

    private static float SegmentAngle( GhostCollisionsData* data, int k )
    {
        b3Vec2 a = data->profile[k];
        b3Vec2 b = data->profile[k + 1];
        return MathF.Atan2( b.x - a.x, a.y - b.y );
    }

    // The normal points from the ground to the body. A hull face can be the reference face, so any
    // normal within the span of face normals under the body is valid. At a side edge of the ground the
    // normal may also lean off that side, perpendicular to the edge.
    private static bool IsGhost( GhostCollisionsData* data, b3Vec3 normal, float xMin, float xMax, float zMin, float zMax )
    {
        float tolerance = 5.0f * B3_PI / 180.0f;
        float sinTolerance = MathF.Sin( tolerance );
        if ( b3AbsFloat( normal.z ) > sinTolerance )
        {
            // The manifold must reach the side it leans off
            float margin = 0.05f;
            bool atSide = normal.z < 0.0f ? zMin < -data->halfWidth + margin : zMax > data->halfWidth - margin;
            if ( atSide == false )
            {
                return true;
            }
        }

        // A normal leaning off a side has a short projection, which leaves little room to lean along the edge
        float planarLength = MathF.Sqrt( normal.x * normal.x + normal.y * normal.y );
        if ( planarLength < sinTolerance )
        {
            return false;
        }

        GhostBody body = data->settings.body;
        bool chamferScene = data->settings.scene == GhostScene.e_ghostChamfer || data->settings.scene == GhostScene.e_ghostBeams;
        bool chamferHull = chamferScene && ( body == GhostBody.e_ghostBox || body == GhostBody.e_ghostCylinder );

        float lower = B3_PI;
        float upper = -B3_PI;
        int segmentCount = data->profileCount - 1;
        for ( int k = 0; k < segmentCount; ++k )
        {
            float x0 = b3MinFloat( data->profile[k].x, data->profile[k + 1].x );
            float x1 = b3MaxFloat( data->profile[k].x, data->profile[k + 1].x );
            if ( x1 < xMin || xMax < x0 )
            {
                continue;
            }

            // A flat hull bottom resting on the top edges must keep its own normal, so for a hull only the tops
            // count. A round body's normal comes from the closest ground feature, which can be a top edge.
            if ( chamferHull && ( data->profile[k].y < 0.0f || data->profile[k + 1].y < 0.0f ) )
            {
                continue;
            }

            float segmentAngle = SegmentAngle( data, k );
            lower = b3MinFloat( lower, segmentAngle );
            upper = b3MaxFloat( upper, segmentAngle );
        }

        float angle = MathF.Atan2( normal.y, normal.x );
        float deviation = b3MaxFloat( lower - angle, angle - upper );
        if ( deviation <= 0.0f )
        {
            return false;
        }

        // Measure the lean outside the span in 3D so a steep side normal is not over counted
        return deviation > 0.5f * B3_PI || planarLength * MathF.Sin( deviation ) > sinTolerance;
    }

    // Call after each world step. Relaunches a body that finished its run, then counts the ghost
    // manifolds on the body. Returns the ghost count for this step and writes up to capacity reports.
    // reports may be null when capacity is 0.
    public static int UpdateGhostCollisions( b3WorldId worldId, ref GhostCollisionsData data, GhostReport* reports, int capacity )
    {
        fixed ( GhostCollisionsData* d = &data )
        {
            return UpdateGhostCollisions( worldId, d, reports, capacity );
        }
    }

    private static int UpdateGhostCollisions( b3WorldId worldId, GhostCollisionsData* data, GhostReport* reports, int capacity )
    {
        b3Pos center = b3Body_GetWorldCenter( data->bodyId );
        bool done = center.x > data->halfLength - 1.0f || center.y < -3.0f;
        if ( data->settings.scene == GhostScene.e_ghostInternal )
        {
            // Run out onto the ground plane, or give up on a body knocked off the side
            done = center.x > 100.0f || center.y < -3.0f || data->runSteps > 900;
        }

        if ( done )
        {
            data->runCount += 1;
            LaunchGhostBody( worldId, data );
            center = b3Body_GetWorldCenter( data->bodyId );
        }

        data->runSteps += 1;

        b3AABB bounds = data->contactBounds;
        float xMin = (float)bounds.lowerBound.x - 0.1f;
        float xMax = (float)bounds.upperBound.x + 0.1f;
        data->contactBounds = b3Shape_GetAABB( data->shapeId );

        int ghostCount = 0;
        b3ContactData* contacts = stackalloc b3ContactData[8];
        int contactCount = b3Body_GetContactData( data->bodyId, contacts, 8 );
        for ( int i = 0; i < contactCount; ++i )
        {
            bool bodyIsA = B3_ID_EQUALS( contacts[i].shapeIdA, data->shapeId );
            b3ShapeId otherId = bodyIsA ? contacts[i].shapeIdB : contacts[i].shapeIdA;
            b3ShapeType otherType = b3Shape_GetType( otherId );
            if ( otherType != b3ShapeType.b3_meshShape && otherType != b3ShapeType.b3_heightShape )
            {
                continue;
            }

            for ( int j = 0; j < contacts[i].manifoldCount; ++j )
            {
                b3Manifold* manifold = contacts[i].manifolds + j;

                // Speculative points that never pushed are harmless
                float impulse = 0.0f;
                for ( int k = 0; k < manifold->pointCount; ++k )
                {
                    impulse += manifold->points[k].totalNormalImpulse;
                }

                if ( manifold->pointCount == 0 || impulse <= 0.0f )
                {
                    continue;
                }

                float zMin = FLT_MAX;
                float zMax = -FLT_MAX;
                for ( int k = 0; k < manifold->pointCount; ++k )
                {
                    b3Vec3 anchor = bodyIsA ? manifold->points[k].anchorA : manifold->points[k].anchorB;
                    float z = (float)center.z + anchor.z;
                    zMin = b3MinFloat( zMin, z );
                    zMax = b3MaxFloat( zMax, z );
                }

                b3Vec3 normal = bodyIsA ? b3Neg( manifold->normal ) : manifold->normal;
                if ( data->settings.scene == GhostScene.e_ghostRail )
                {
                    // The rail is the same all along x, so no valid normal leans along it
                    if ( b3AbsFloat( normal.x ) <= MathF.Sin( 5.0f * B3_PI / 180.0f ) )
                    {
                        continue;
                    }
                }
                else if ( IsGhost( data, normal, xMin, xMax, zMin, zMax ) == false )
                {
                    continue;
                }

                if ( ghostCount < capacity )
                {
                    b3Vec3 anchor = bodyIsA ? manifold->points[0].anchorA : manifold->points[0].anchorB;
                    reports[ghostCount] = new GhostReport
                    {
                        point = b3OffsetPos( center, anchor ),
                        normal = normal,
                        separation = manifold->points[0].separation,
                        impulse = impulse,
                    };
                }

                ghostCount += 1;
            }
        }

        data->runGhostCount += ghostCount;
        data->ghostCount += ghostCount;
        return ghostCount;
    }

    public static void DestroyGhostCollisions( ref GhostCollisionsData data )
    {
        fixed ( GhostCollisionsData* d = &data )
        {
            DestroyGhostGroundData( d );
            b3DestroyHull( d->cylinder );
            b3DestroyHull( d->peelCylinder );
            d->cylinder = null;
            d->peelCylinder = null;
        }
    }
}
