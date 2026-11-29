// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/geometric_mover.h + geometric_mover.cpp

namespace Box3DSamples;

public struct GeometricMoverDef
{
    public GeometricMoverDef()
    {
    }

    public b3Pos position = default;
    public b3Capsule capsule = new b3Capsule { center1 = V3( 0.0f, -0.5f, 0.0f ), center2 = V3( 0.0f, 0.5f, 0.0f ), radius = 0.3f };
    public float jumpSpeed = 5.0f;
    public float maxSpeed = 6.0f;
    public float minSpeed = 0.01f;
    public float stopSpeed = 1.0f;
    public float accelerate = 30.0f;
    public float friction = 4.0f;
    public float gravity = 15.0f;
    public float pogoRestLength = 0.9f;
    public float pogoHertz = 4.0f;
    public float pogoDampingRatio = 0.7f;
}

// Optional shape user data read by GeometricMover when it gathers collision planes.
// Shapes without user data are treated as rigid, fully clipping, and pushable.
// (b3ShapeDef.userData points at one of these: keep it in native/pinned memory.)
public struct MoverShapeUserData
{
    // Distance limit on the push this surface may apply to the mover. FLT_MAX is rigid.
    public float maxPush;

    // False keeps the velocity along this surface, which is what soft collision needs.
    public bool clipVelocity;

    // False stops the mover from shoving this body.
    public bool canMoverPush;
}

// Extra data kept alongside each collision plane so the mover can push rigid bodies.
public struct PlaneExtra
{
    public b3Pos point;
    public b3ShapeId shapeId;
}

// Geometric character mover. The capsule is moved by casting and by solving collision
// planes, so the game keeps full control of the motion.
//
// A pogo spring holds the capsule above the ground so it can move up steps.
public unsafe class GeometricMover
{
    // Shared by MoverFilterCallback and PlaneResultFcn (C calls one callback from the other).
    private static bool MoverFilter( b3ShapeId shapeId, GeometricMover self )
    {
        for ( int i = 0; i < self.m_ignoreCount; ++i )
        {
            if ( B3_ID_EQUALS( shapeId, self.m_ignoreShapeIds[i] ) )
            {
                return false;
            }
        }

        return true;
    }

    // Context is a GCHandle to the mover (allocated in Update around the queries).
    [UnmanagedCallersOnly]
#if WEB
    private static byte MoverFilterCallback(b3ShapeId* shapeIdWebPtr, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    private static byte MoverFilterCallback( b3ShapeId shapeId, void* context )
    {
#endif
        GeometricMover self = (GeometricMover)GCHandle.FromIntPtr( (IntPtr)context ).Target!;
        return MoverFilter( shapeId, self ) ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly]
#if WEB
    private static byte PlaneResultFcn(b3ShapeId* shapeIdWebPtr, b3PlaneResult* planeResults, int planeCount, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
#else
    private static byte PlaneResultFcn( b3ShapeId shapeId, b3PlaneResult* planeResults, int planeCount, void* context )
    {
#endif
        GeometricMover self = (GeometricMover)GCHandle.FromIntPtr( (IntPtr)context ).Target!;
        if ( MoverFilter( shapeId, self ) == false )
        {
            // ignore these planes but continue looking for more
            return 1;
        }

        float maxPush = FLT_MAX;
        bool clipVelocity = true;
        MoverShapeUserData* userData = (MoverShapeUserData*)b3Shape_GetUserData( shapeId );
        if ( userData != null )
        {
            maxPush = userData->maxPush;
            clipVelocity = userData->clipVelocity;
        }

        for ( int i = 0; i < planeCount && self.m_planeCount < GeometricMover.m_planeCapacity; ++i )
        {
            B3_ASSERT( b3IsValidPlane( planeResults[i].plane ) );
            self.m_planes[self.m_planeCount] = new b3CollisionPlane
            {
                plane = planeResults[i].plane,
                pushLimit = maxPush,
                push = 0.0f,
                clipVelocity = clipVelocity,
            };

            // The plane point is relative to the origin passed to the collide call
            self.m_planeExtras[self.m_planeCount] = new PlaneExtra
            {
                point = b3OffsetPos( self.m_position, planeResults[i].point ),
                shapeId = shapeId,
            };
            self.m_planeCount += 1;
        }

        return 1;
    }

    public GeometricMover()
    {
        GeometricMoverDef def = new GeometricMoverDef();
        m_jumpSpeed = def.jumpSpeed;
        m_maxSpeed = def.maxSpeed;
        m_minSpeed = def.minSpeed;
        m_stopSpeed = def.stopSpeed;
        m_accelerate = def.accelerate;
        m_friction = def.friction;
        m_gravity = def.gravity;
        m_pogoRestLength = def.pogoRestLength;
        m_pogoHertz = def.pogoHertz;
        m_pogoDampingRatio = def.pogoDampingRatio;
        m_clipVelocity = true;
        m_ignoreShapeIds = null;
        m_ignoreCount = 0;

        m_capsule = def.capsule;
        m_worldId = b3_nullWorldId;
        m_position = def.position;
        m_velocity = b3Vec3_zero;
        m_pogoVelocity = 0.0f;
        m_onGround = false;

        m_planeCount = 0;
        m_totalIterations = 0;

        m_pogoOrigin = b3Pos_zero;
        m_pogoTranslation = b3Vec3_zero;
        m_pogoPoint = b3Pos_zero;
        m_pogoHit = false;
    }

    public void Create( b3WorldId worldId, in GeometricMoverDef def )
    {
        m_capsule = def.capsule;
        m_jumpSpeed = def.jumpSpeed;
        m_maxSpeed = def.maxSpeed;
        m_minSpeed = def.minSpeed;
        m_stopSpeed = def.stopSpeed;
        m_accelerate = def.accelerate;
        m_friction = def.friction;
        m_gravity = def.gravity;
        m_pogoRestLength = def.pogoRestLength;
        m_pogoHertz = def.pogoHertz;
        m_pogoDampingRatio = def.pogoDampingRatio;

        m_worldId = worldId;
        m_position = def.position;
        m_velocity = b3Vec3_zero;
        m_pogoVelocity = 0.0f;
        m_onGround = false;
        m_planeCount = 0;
        m_totalIterations = 0;
        m_pogoHit = false;
    }

    // Jump if grounded. Returns false when airborne.
    public bool Jump()
    {
        if ( m_onGround == false )
        {
            return false;
        }

        m_velocity.y = m_jumpSpeed;
        m_onGround = false;
        return true;
    }

    // Solve a normal constraint between the mover and each touched rigid body. This is the
    // same velocity constraint the solver uses for a contact, except the mover is treated as
    // having infinite mass, so all of the impulse lands on the body.
    private void PushBodies()
    {
        for ( int i = 0; i < m_planeCount; ++i )
        {
            b3BodyId bodyId = b3Shape_GetBody( m_planeExtras[i].shapeId );
            if ( b3Body_GetType( bodyId ) != b3BodyType.b3_dynamicBody )
            {
                continue;
            }

            MoverShapeUserData* userData = (MoverShapeUserData*)b3Shape_GetUserData( m_planeExtras[i].shapeId );
            if ( userData != null && userData->canMoverPush == false )
            {
                continue;
            }

            // Plane normals point at the mover
            b3Pos point = m_planeExtras[i].point;
            b3Vec3 normal = b3Neg( m_planes[i].plane.normal );

            float invMassA = 0.0f;
            float invMassB = b3Body_GetInverseMass( bodyId );
            b3Matrix3 invIB = b3Body_GetWorldInverseRotationalInertia( bodyId );

            b3Pos centerB = b3Body_GetWorldCenter( bodyId );
            b3Vec3 rB = b3SubPos( point, centerB );

            b3Vec3 rnB = b3Cross( rB, normal );
            float kNormal = invMassA + invMassB + b3Dot( rnB, b3MulMV( invIB, rnB ) );
            float normalMass = kNormal > 0.0f ? 1.0f / kNormal : 0.0f;

            b3Vec3 vB = b3Body_GetLinearVelocity( bodyId );
            b3Vec3 omegaB = b3Body_GetAngularVelocity( bodyId );
            b3Vec3 vrB = b3Add( vB, b3Cross( omegaB, rB ) );
            float vn = b3Dot( b3Sub( vrB, m_velocity ), normal );

            // Push only, a separating body is left alone
            float impulse = b3MaxFloat( -normalMass * vn, 0.0f );

            b3Vec3 P = b3MulSV( impulse, normal );
            m_velocity = b3MulSub( m_velocity, invMassA, P );

            b3Body_ApplyLinearImpulse( bodyId, P, point, true );
        }
    }

    // C b3ClipVector (mover.c), same float operations. The binding takes `in b3CollisionPlane`, and
    // b3CollisionPlane holds a bool, so the runtime marshaller passes a copy of the first plane only.
    private static b3Vec3 ClipVector( b3Vec3 vector, b3CollisionPlane[] planes, int count )
    {
        b3Vec3 v = vector;

        for ( int planeIndex = 0; planeIndex < count; ++planeIndex )
        {
            ref b3CollisionPlane plane = ref planes[planeIndex];
            if ( plane.push == 0.0f || plane.clipVelocity == false )
            {
                continue;
            }

            v = b3MulSub( v, b3MinFloat( 0.0f, b3Dot( v, plane.plane.normal ) ), plane.plane.normal );
        }

        return v;
    }

    // Movement follows the Quake ground and air model:
    // https://github.com/id-Software/Quake/blob/master/QW/client/pmove.c#L390
    // Advance the mover. Throttle is the input along the forward and right directions on [-1, 1].
    public void Update( float timeStep, b3Vec3 forward, b3Vec3 right, b3Vec2 throttle, float speedScale )
    {
        // Friction
        float speed = b3Length( m_velocity );
        if ( speed < m_minSpeed )
        {
            m_velocity.x = 0.0f;
            m_velocity.z = 0.0f;
        }
        else
        {
            // Linear damping above stopSpeed and fixed reduction below stopSpeed
            float control = speed < m_stopSpeed ? m_stopSpeed : speed;

            // friction has units of 1/time
            float drop = control * m_friction * timeStep;
            float newSpeed = b3MaxFloat( 0.0f, speed - drop );
            float ratio = newSpeed / speed;
            m_velocity.x *= ratio;
            m_velocity.z *= ratio;
        }

        float maxSpeed = speedScale * m_maxSpeed;

        b3Vec3 desiredVelocity = maxSpeed * throttle.x * forward + maxSpeed * throttle.y * right;
        float desiredSpeed;
        b3Vec3 desiredDirection = b3GetLengthAndNormalize( out desiredSpeed, desiredVelocity );

        if ( desiredSpeed > maxSpeed )
        {
            desiredSpeed = maxSpeed;
        }

        if ( m_onGround )
        {
            m_velocity.y = 0.0f;
        }

        // Accelerate
        float currentSpeed = b3Dot( m_velocity, desiredDirection );
        float addSpeed = desiredSpeed - currentSpeed;
        if ( addSpeed > 0.0f )
        {
            float accelSpeed = m_accelerate * maxSpeed * timeStep;
            if ( accelSpeed > addSpeed )
            {
                accelSpeed = addSpeed;
            }

            m_velocity += accelSpeed * desiredDirection;
        }

        m_velocity.y -= m_gravity * timeStep;

        // The probe reaches past the rest length so the spring can be stretched
        float rayLength = m_pogoRestLength + m_capsule.radius;
        b3Pos rayOrigin = m_position + m_capsule.center1;
        b3Vec3 rayTranslation = -rayLength * b3Vec3_axisY;
        b3QueryFilter pogoFilter = new b3QueryFilter { categoryBits = 1, maskBits = ~2ul, id = 0, name = "pogo" };
        b3RayResult rayResult = b3World_CastRayClosest( m_worldId, rayOrigin, rayTranslation, pogoFilter );

        m_pogoOrigin = rayOrigin;
        m_pogoTranslation = rayTranslation;
        m_pogoPoint = rayResult.point;

        // After gravity was applied, disable pogo when still moving up.
        // Avoids getting pulled back to the ground when jumping.
        bool suppressPogo = m_velocity.y > 0.0f;

        if ( rayResult.hit == false || suppressPogo )
        {
            m_onGround = false;
            m_pogoVelocity = 0.0f;
        }
        else
        {
            m_onGround = true;
            float pogoCurrentLength = rayResult.fraction * rayLength;
            float offset = pogoCurrentLength - m_pogoRestLength;
            m_pogoVelocity = b3SpringDamper( m_pogoHertz, m_pogoDampingRatio, offset, m_pogoVelocity, timeStep );
        }

        m_pogoHit = m_onGround;

        b3Pos startPosition = m_position;
        b3Pos target = m_position + timeStep * m_velocity + timeStep * m_pogoVelocity * b3Vec3_axisY;

        // Want the mover to collide with allies
        b3QueryFilter moverFilter = new b3QueryFilter { categoryBits = 1, maskBits = ~0ul, id = 1, name = "mover_collide" };

        // The cast should ignore allies
        b3QueryFilter castFilter = new b3QueryFilter { categoryBits = 1, maskBits = ~2ul, id = 1, name = "mover_cast" };

        m_totalIterations = 0;
        float tolerance = 0.01f;

        // C passes `this` as the callback context
        GCHandle self = GCHandle.Alloc( this );
        void* context = (void*)GCHandle.ToIntPtr( self );
        try
        {
            for ( int iteration = 0; iteration < 5; ++iteration )
            {
                m_planeCount = 0;

                b3World_CollideMover( m_worldId, m_position, in m_capsule, moverFilter,
#if WEB
                                      (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#else
                                      (IntPtr)(delegate* unmanaged<b3ShapeId, b3PlaneResult*, int, void*, byte>)&PlaneResultFcn,
#endif
                                      context );

                b3Vec3 targetDelta = target - m_position;
                b3PlaneSolverResult result;
                fixed ( b3CollisionPlane* planes = m_planes )
                {
                    result = b3SolvePlanes( targetDelta, planes, m_planeCount );
                }

                m_totalIterations += result.iterationCount;

                float fraction = b3World_CastMover( m_worldId, m_position, in m_capsule, result.delta, castFilter,
#if WEB
                                                    (IntPtr)(void*)(delegate* unmanaged<b3ShapeId*, void*, byte>)&MoverFilterCallback,
#else
                                                    (IntPtr)(delegate* unmanaged<b3ShapeId, void*, byte>)&MoverFilterCallback,
#endif
                                                    context );

                b3Vec3 delta = fraction * result.delta;
                m_position = m_position + delta;

                if ( b3LengthSquared( delta ) < tolerance * tolerance )
                {
                    break;
                }
            }
        }
        finally
        {
            self.Free();
        }

        PushBodies();

        if ( m_clipVelocity )
        {
            // Stop pushing into surfaces so speed can't accumulate against a wall
            m_velocity = ClipVector( m_velocity, m_planes, m_planeCount );
        }
        else if ( timeStep > 0.0f )
        {
            m_velocity = ( 1.0f / timeStep ) * ( m_position - startPosition );
        }
    }

    public void Draw()
    {
        if ( m_pogoHit )
        {
            DrawLine( m_pogoOrigin, m_pogoPoint, MakeColor( b3HexColor.b3_colorGreen ) );
        }
        else
        {
            DrawLine( m_pogoOrigin, b3OffsetPos( m_pogoOrigin, m_pogoTranslation ), MakeColor( b3HexColor.b3_colorGray ) );
        }

        for ( int i = 0; i < m_planeCount; ++i )
        {
            b3Plane plane = m_planes[i].plane;
            b3Pos p1 = m_position + ( plane.offset - m_capsule.radius ) * plane.normal;
            b3Pos p2 = p1 + 0.1f * plane.normal;
            DrawPoint( p1, 5.0f, MakeColor( b3HexColor.b3_colorYellow ) );
            DrawLine( p1, p2, MakeColor( b3HexColor.b3_colorYellow ) );
        }

        DrawSolidCapsule( T( m_position, b3Quat_identity ), m_capsule, MakeColor( b3HexColor.b3_colorBlue ) );
        DrawLine( m_position, m_position + m_velocity, MakeColor( b3HexColor.b3_colorPurple ) );
    }

    public const int m_planeCapacity = 8;

    public float m_jumpSpeed;
    public float m_maxSpeed;
    public float m_minSpeed;
    public float m_stopSpeed;
    public float m_accelerate;

    // Friction in units of 1/time.
    public float m_friction;

    // The mover is not simulated so it needs its own gravity.
    public float m_gravity;

    public float m_pogoRestLength;
    public float m_pogoHertz;
    public float m_pogoDampingRatio;

    // The clipper avoids picking up velocity from soft collision depenetration. Otherwise the
    // velocity comes from the position delta, which is more intuitive in some cases.
    public bool m_clipVelocity;

    // Shapes the mover passes through. Set before calling Update.
    // (C: const b3ShapeId*; point it at native/pinned memory, the mover only reads it in Update.)
    public b3ShapeId* m_ignoreShapeIds;
    public int m_ignoreCount;

    // The capsule is relative to the mover position.
    public b3Capsule m_capsule;

    public b3WorldId m_worldId;

    public b3Pos m_position;
    public b3Vec3 m_velocity;
    public float m_pogoVelocity;
    public bool m_onGround;

    // Planes from the last solve, kept for debug drawing.
    public readonly b3CollisionPlane[] m_planes = new b3CollisionPlane[m_planeCapacity];
    public readonly PlaneExtra[] m_planeExtras = new PlaneExtra[m_planeCapacity];
    public int m_planeCount;
    public int m_totalIterations;

    public b3Pos m_pogoOrigin;
    public b3Vec3 m_pogoTranslation;
    public b3Pos m_pogoPoint;
    public bool m_pogoHit;
}
