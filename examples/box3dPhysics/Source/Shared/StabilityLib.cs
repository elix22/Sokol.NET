// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/stability.h + stability.c (Box3D samples).

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3BodyType;

namespace Box3DSamples;

[InlineArray( MeshDropData.MESH_DROP_GRID_COUNT * MeshDropData.MESH_DROP_GRID_COUNT )]
public struct b3BodyIdArray400
{
    private b3BodyId _e;
}

// Thin fast boxes dropped on a wave mesh. Stresses continuous collision and mesh contact
// stability, and doubles as a determinism scenario via the sleep hash.
public unsafe struct MeshDropData
{
    // C: #define MESH_DROP_GRID_COUNT 20 in stability.h. Kept on the struct because mesh_drop.h defines a
    // different MESH_DROP_GRID_COUNT (MeshDropLib), and both Lib classes are imported with global using static.
    public const int MESH_DROP_GRID_COUNT = 20;

    public b3MeshData* mesh;
    public b3BodyIdArray400 bodies;
    public int stepCount;
    public int sleepStep;
    public uint hash;
}

public static unsafe class StabilityLib
{
    public static MeshDropData CreateMeshDrop( b3WorldId worldId, b3Pos origin )
    {
        MeshDropData data = default;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = origin;
            b3BodyId groundId = b3CreateBody( worldId, in groundDef );

            int meshGridCount = 40;
            float cellWidth = 1.0f;
            float rowHz = 0.1f;
            float columnHz = 0.2f;
            float groundAmplitude = 0.5f;

            data.mesh = b3CreateWaveMesh( meshGridCount, meshGridCount, cellWidth, groundAmplitude, rowHz, columnHz );
            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            groundShapeDef.filter.categoryBits = 1;
            b3CreateMeshShape( groundId, in groundShapeDef, in *data.mesh, b3Vec3_one );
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

            int gridCount = MeshDropData.MESH_DROP_GRID_COUNT;

            for ( int i = 0; i < gridCount; ++i )
            {
                for ( int j = 0; j < gridCount; ++j )
                {
                    b3Vec3 linearVelocity = RandomVec3Uniform( -1.0f, 1.0f );
                    b3Vec3 angularVelocity = RandomVec3Uniform( -5.0f, 5.0f );

                    bodyDef.position =
                        b3OffsetPos( origin, V3( 0.5f * ( i - 0.5f * gridCount ), 5.0f, 0.5f * ( j - 0.5f * gridCount ) ) );
                    bodyDef.linearVelocity = linearVelocity;
                    bodyDef.angularVelocity = angularVelocity;
                    b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );
                    data.bodies[i * gridCount + j] = bodyId;

                    b3CreateHullShape( bodyId, in shapeDef, in box._base );
                }
            }
        }

        return data;
    }

    public static bool UpdateMeshDrop( b3WorldId worldId, ref MeshDropData data )
    {
        if ( data.hash == 0 )
        {
            if ( b3World_GetAwakeBodyCount( worldId ) == 0 )
            {
                data.hash = B3_HASH_INIT;
                int bodyCount = MeshDropData.MESH_DROP_GRID_COUNT * MeshDropData.MESH_DROP_GRID_COUNT;
                for ( int i = 0; i < bodyCount; ++i )
                {
                    b3WorldTransform xf = b3Body_GetTransform( data.bodies[i] );
                    data.hash = b3Hash( data.hash, in *(byte*)&xf, sizeof( b3WorldTransform ) );
                }

                data.sleepStep = data.stepCount;
            }
        }

        data.stepCount += 1;

        return data.hash != 0;
    }

    public static void DestroyMeshDrop( ref MeshDropData data )
    {
        b3DestroyMesh( data.mesh );
    }
}
