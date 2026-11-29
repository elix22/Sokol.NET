// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/overflow_color.h + overflow_color.c (Box3D samples).

using static Sokol.Box3D.b3BodyType;

namespace Box3DSamples;

// One heavy dynamic hub surrounded by enough dynamic neighbors that the hub's
// degree in the dyn-dyn contact graph exceeds B3_DYNAMIC_COLOR_COUNT (= 20).
// The excess contacts land in the overflow color (B3_GRAPH_COLOR_COUNT - 1),
// exercising the b3*_Overflow solver path that no other scene reaches.
public struct OverflowColorPileData
{
    public b3ShapeId groundShapeId;
    public b3BodyId hubId;
    public int neighborCount;
}

public static unsafe class OverflowColorLib
{
    private const int OVERFLOW_PILE_RING_COUNT = 5;
    private const int OVERFLOW_PILE_PER_RING = 5;

    public static OverflowColorPileData CreateOverflowColorPile( b3WorldId worldId )
    {
        OverflowColorPileData data = default;
        data.neighborCount = OVERFLOW_PILE_RING_COUNT * OVERFLOW_PILE_PER_RING;

        // Static ground (top surface at y = 0)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3( 0.0f, -1.0f, 0.0f );
            b3BodyId groundId = b3CreateBody( worldId, in bodyDef );

            b3BoxHull box = b3MakeBoxHull( 20.0f, 1.0f, 20.0f );
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            data.groundShapeId = b3CreateHullShape( groundId, in shapeDef, in box._base );
        }

        // Tall, heavy hub. Tall so neighbors can ring around it in multiple
        // vertical layers; heavy so it stays roughly still under uneven inward
        // pressure from the ring.
        float hubHalfX = 0.5f;
        float hubHalfY = 2.5f;
        float hubHalfZ = 0.5f;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3( 0.0f, hubHalfY, 0.0f );
            data.hubId = b3CreateBody( worldId, in bodyDef );

            b3BoxHull box = b3MakeBoxHull( hubHalfX, hubHalfY, hubHalfZ );
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 50.0f;
            b3CreateHullShape( data.hubId, in shapeDef, in box._base );
        }

        // Neighbors: vertical rings around the hub, each box slightly overlapping
        // the hub so a contact exists on the very first step.
        float neighborHalf = 0.2f;
        float ringRadius = hubHalfX + neighborHalf - 0.03f;

        b3BoxHull neighborBox = b3MakeBoxHull( neighborHalf, neighborHalf, neighborHalf );
        b3ShapeDef neighborShape = b3DefaultShapeDef();

        float ringSpacing = 0.5f;
        float baseY = neighborHalf + 0.05f;

        for ( int ring = 0; ring < OVERFLOW_PILE_RING_COUNT; ++ring )
        {
            float y = baseY + ringSpacing * ring;

            // Offset alternate rings by half a slot so neighbors don't sit
            // directly above each other.
            float thetaOffset = ( ring & 1 ) != 0 ? ( B3_PI / OVERFLOW_PILE_PER_RING ) : 0.0f;

            for ( int slot = 0; slot < OVERFLOW_PILE_PER_RING; ++slot )
            {
                float theta = thetaOffset + ( 2.0f * B3_PI * slot ) / OVERFLOW_PILE_PER_RING;

                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3_dynamicBody;
                // C: cosf / sinf (libm). MathF matches plain cosf/sinf; Apple clang may fuse the pair into
                // __sincosf_stret, which can differ by 1 ulp.
                bodyDef.position = V3( ringRadius * MathF.Cos( theta ), y, ringRadius * MathF.Sin( theta ) );
                b3BodyId bodyId = b3CreateBody( worldId, in bodyDef );

                b3CreateHullShape( bodyId, in neighborShape, in neighborBox._base );
            }
        }

        return data;
    }
}
