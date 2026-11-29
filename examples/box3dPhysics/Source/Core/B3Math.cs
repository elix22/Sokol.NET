// Port of the Box3D header-only code that the generated bindings (ext/box3d/bindings/csharp/Box3D.cs)
// do not contain: the B3_INLINE / B3_FORCE_INLINE / static inline functions, the static const values,
// the id macros and the #define constants of math_functions.h, collision.h, base.h, id.h, constants.h
// and types.h. The library is built single precision, so b3Pos == b3Vec3 and
// b3WorldTransform == b3Transform.
//
// The bodies follow the C code operation by operation (Box3D is deterministic across platforms and is
// built with -ffp-contract=off), so keep the same operations and order when editing.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Box3DSamples;

using Sokol;
using static Sokol.Box3D;

public static unsafe class B3Math
{
    // ---------------------------------------------------------------------------------------------
    // C library float limits used by the Box3D headers (float.h). Note: C# float.Epsilon is NOT
    // FLT_EPSILON and float.MinValue is NOT FLT_MIN.
    // ---------------------------------------------------------------------------------------------
    public const float FLT_MIN = 1.17549435e-38f;
    public const float FLT_MAX = 3.40282347e+38f;
    public const float FLT_EPSILON = 1.19209290e-7f;

    // ---------------------------------------------------------------------------------------------
    // math_functions.h constants
    // ---------------------------------------------------------------------------------------------
    public const float B3_PI = 3.14159265359f;
    public const float B3_DEG_TO_RAD = 0.01745329251f;
    public const float B3_RAD_TO_DEG = 57.2957795131f;
    public const float B3_MIN_SCALE = 0.01f;

    // ---------------------------------------------------------------------------------------------
    // base.h constants
    // ---------------------------------------------------------------------------------------------
    public const int B3_NULL_INDEX = -1;
    public const uint B3_HASH_INIT = 5381;

    // ---------------------------------------------------------------------------------------------
    // constants.h (single precision build)
    // ---------------------------------------------------------------------------------------------
    public static float B3_HUGE => 1.0e5f * b3GetLengthUnitsPerMeter();
    public const int B3_MAX_WORKERS = 32;
    public const int B3_MAX_TASKS = 256;
    public const int B3_GRAPH_COLOR_COUNT = 24;
    public static float B3_LINEAR_SLOP => 0.005f * b3GetLengthUnitsPerMeter();
    public static float B3_MIN_CAPSULE_LENGTH => B3_LINEAR_SLOP;
    public const float B3_MIN_FRICTION_WEIGHT = 1e-10f;
    public static float B3_OVERLAP_SLOP => 0.1f * B3_LINEAR_SLOP;
    public const int B3_MAX_WORLDS = 128;
    public const float B3_MAX_ROTATION = 0.25f * B3_PI;
    public static float B3_SPECULATIVE_DISTANCE => 4.0f * B3_LINEAR_SLOP;
    public static float B3_MESH_REST_OFFSET => 1.0f * B3_LINEAR_SLOP;
    public static float B3_CONTACT_RECYCLE_DISTANCE => 10.0f * B3_LINEAR_SLOP;
    public const float B3_CONTACT_RECYCLE_ANGULAR_DISTANCE = 0.99240388f;
    public static float B3_MAX_AABB_MARGIN => 0.05f * b3GetLengthUnitsPerMeter();
    public const float B3_AABB_MARGIN_FRACTION = 0.125f;
    public const float B3_TIME_TO_SLEEP = 0.5f;
    public const int B3_MAX_RESTITUTION_ITERATIONS = 63;
    public const int B3_MAX_MANIFOLDS = 8;
    public const int B3_MAX_MANIFOLD_POINTS = 4;
    public const int B3_GYROSCOPIC_ITERATIONS = 1;
    public const int B3_MAX_HULL_VERTICES = 128;
    public const int B3_MAX_HULL_FACES = 128;
    public const int B3_MAX_HULL_EDGES = 128;
    public const float B3_PARALLEL_EDGE_TOL = 0.005f;
    public const int B3_MAX_SHAPE_CAST_POINTS = B3_MAX_HULL_VERTICES;
    public const int B3_SHAPE_POWER = 22;
    public const int B3_CHILD_POWER = 64 - 2 * B3_SHAPE_POWER;
    public const int B3_MAX_SHAPES = 1 << B3_SHAPE_POWER;
    public const int B3_MAX_CHILD_SHAPES = 1 << B3_CHILD_POWER;

    // ---------------------------------------------------------------------------------------------
    // types.h constants
    // ---------------------------------------------------------------------------------------------
    public const ulong B3_DEFAULT_CATEGORY_BITS = ulong.MaxValue;
    public const ulong B3_DEFAULT_MASK_BITS = ulong.MaxValue;
    public const ulong B3_DYNAMIC_TREE_VERSION = 0x1D6F4C2A73B80E91ul;
    public const ulong B3_HULL_VERSION = 0x6B1E39D4A87C25F3ul;
    public const ulong B3_MESH_VERSION = 0x24AA0BF74682501Dul;
    public const int B3_BOUNDARY_EDGE_ANGLE = -128;
    public const int B3_HEIGHT_FIELD_HOLE = 0xFF;
    public const ulong B3_HEIGHT_FIELD_VERSION = 0x5A69A297D7ACE1CDul;
    public const ulong B3_COMPOUND_VERSION = 0x9E4B17D3A25C68F1ul ^ B3_MESH_VERSION ^ B3_HULL_VERSION;

    // ---------------------------------------------------------------------------------------------
    // static const values
    // ---------------------------------------------------------------------------------------------
    public static readonly b3Vec3 b3Vec3_zero = V3( 0.0f, 0.0f, 0.0f );
    public static readonly b3Vec3 b3Vec3_one = V3( 1.0f, 1.0f, 1.0f );
    public static readonly b3Vec3 b3Vec3_axisX = V3( 1.0f, 0.0f, 0.0f );
    public static readonly b3Vec3 b3Vec3_axisY = V3( 0.0f, 1.0f, 0.0f );
    public static readonly b3Vec3 b3Vec3_axisZ = V3( 0.0f, 0.0f, 1.0f );
    public static readonly b3Quat b3Quat_identity = Q( 0.0f, 0.0f, 0.0f, 1.0f );
    public static readonly b3Transform b3Transform_identity = T( V3( 0.0f, 0.0f, 0.0f ), Q( 0.0f, 0.0f, 0.0f, 1.0f ) );
    public static readonly b3Matrix3 b3Mat3_zero = M3( V3( 0.0f, 0.0f, 0.0f ), V3( 0.0f, 0.0f, 0.0f ), V3( 0.0f, 0.0f, 0.0f ) );
    public static readonly b3Matrix3 b3Mat3_identity = M3( V3( 1.0f, 0.0f, 0.0f ), V3( 0.0f, 1.0f, 0.0f ), V3( 0.0f, 0.0f, 1.0f ) );
    public static readonly b3Vec3 b3Pos_zero = V3( 0.0f, 0.0f, 0.0f );
    public static readonly b3Transform b3WorldTransform_identity = T( V3( 0.0f, 0.0f, 0.0f ), Q( 0.0f, 0.0f, 0.0f, 1.0f ) );

    public static readonly b3WorldId b3_nullWorldId = default;
    public static readonly b3BodyId b3_nullBodyId = default;
    public static readonly b3ShapeId b3_nullShapeId = default;
    public static readonly b3JointId b3_nullJointId = default;
    public static readonly b3ContactId b3_nullContactId = default;

    public static readonly b3SimplexCache b3_emptyDistanceCache = default;

    // ---------------------------------------------------------------------------------------------
    // Constructors for C brace literals such as { 1.0f, 2.0f, 3.0f }
    // ---------------------------------------------------------------------------------------------
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec2 V2( float x, float y )
    {
        b3Vec2 v;
        v.x = x;
        v.y = y;
        return v;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 V3( float x, float y, float z )
    {
        b3Vec3 v;
        v.x = x;
        v.y = y;
        v.z = z;
        return v;
    }

    /// Quaternion literal in C order: { { x, y, z }, s }.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Quat Q( float x, float y, float z, float s )
    {
        b3Quat q;
        q.v = V3( x, y, z );
        q.s = s;
        return q;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Quat Q( b3Vec3 v, float s )
    {
        b3Quat q;
        q.v = v;
        q.s = s;
        return q;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Transform T( b3Vec3 p, b3Quat q )
    {
        b3Transform t;
        t.p = p;
        t.q = q;
        return t;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Matrix3 M3( b3Vec3 cx, b3Vec3 cy, b3Vec3 cz )
    {
        b3Matrix3 m;
        m.cx = cx;
        m.cy = cy;
        m.cz = cz;
        return m;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3AABB AABB( b3Vec3 lo, b3Vec3 hi )
    {
        b3AABB a;
        a.lowerBound = lo;
        a.upperBound = hi;
        return a;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Plane Plane( b3Vec3 normal, float offset )
    {
        b3Plane p;
        p.normal = normal;
        p.offset = offset;
        return p;
    }

    // ---------------------------------------------------------------------------------------------
    // base.h macros
    // ---------------------------------------------------------------------------------------------

    /// B3_ASSERT: active in Debug builds only (C: active unless NDEBUG).
    [Conditional( "DEBUG" )]
    public static void B3_ASSERT( bool condition )
    {
        Debug.Assert( condition );
    }

    /// B3_VALIDATE: Box3D enables it only with BOX3D_VALIDATE, which the library is not built with.
    [Conditional( "BOX3D_VALIDATE" )]
    public static void B3_VALIDATE( bool condition )
    {
        Debug.Assert( condition );
    }

    // ---------------------------------------------------------------------------------------------
    // id.h macros and inline functions
    // ---------------------------------------------------------------------------------------------
    public static bool B3_IS_NULL( b3WorldId id ) => id.index1 == 0;
    public static bool B3_IS_NULL( b3BodyId id ) => id.index1 == 0;
    public static bool B3_IS_NULL( b3ShapeId id ) => id.index1 == 0;
    public static bool B3_IS_NULL( b3JointId id ) => id.index1 == 0;
    public static bool B3_IS_NULL( b3ContactId id ) => id.index1 == 0;

    public static bool B3_IS_NON_NULL( b3WorldId id ) => id.index1 != 0;
    public static bool B3_IS_NON_NULL( b3BodyId id ) => id.index1 != 0;
    public static bool B3_IS_NON_NULL( b3ShapeId id ) => id.index1 != 0;
    public static bool B3_IS_NON_NULL( b3JointId id ) => id.index1 != 0;
    public static bool B3_IS_NON_NULL( b3ContactId id ) => id.index1 != 0;

    // "Doesn't work for b3WorldId" in C (b3WorldId has no world0), so there is no b3WorldId overload.
    public static bool B3_ID_EQUALS( b3BodyId id1, b3BodyId id2 ) =>
        id1.index1 == id2.index1 && id1.world0 == id2.world0 && id1.generation == id2.generation;
    public static bool B3_ID_EQUALS( b3ShapeId id1, b3ShapeId id2 ) =>
        id1.index1 == id2.index1 && id1.world0 == id2.world0 && id1.generation == id2.generation;
    public static bool B3_ID_EQUALS( b3JointId id1, b3JointId id2 ) =>
        id1.index1 == id2.index1 && id1.world0 == id2.world0 && id1.generation == id2.generation;
    public static bool B3_ID_EQUALS( b3ContactId id1, b3ContactId id2 ) =>
        id1.index1 == id2.index1 && id1.world0 == id2.world0 && id1.generation == id2.generation;

    /// Store a world id into a uint32_t.
    public static uint b3StoreWorldId( b3WorldId id )
    {
        return ( (uint)id.index1 << 16 ) | (uint)id.generation;
    }

    /// Load a uint32_t into a world id.
    public static b3WorldId b3LoadWorldId( uint x )
    {
        b3WorldId id;
        id.index1 = (ushort)( x >> 16 );
        id.generation = (ushort)( x );
        return id;
    }

    /// Store a body id into a uint64_t.
    public static ulong b3StoreBodyId( b3BodyId id )
    {
        return ( (ulong)(long)id.index1 << 32 ) | ( (ulong)id.world0 ) << 16 | (ulong)id.generation;
    }

    /// Load a uint64_t into a body id.
    public static b3BodyId b3LoadBodyId( ulong x )
    {
        b3BodyId id;
        id.index1 = (int)( x >> 32 );
        id.world0 = (ushort)( x >> 16 );
        id.generation = (ushort)( x );
        return id;
    }

    /// Store a shape id into a uint64_t.
    public static ulong b3StoreShapeId( b3ShapeId id )
    {
        return ( (ulong)(long)id.index1 << 32 ) | ( (ulong)id.world0 ) << 16 | (ulong)id.generation;
    }

    /// Load a uint64_t into a shape id.
    public static b3ShapeId b3LoadShapeId( ulong x )
    {
        b3ShapeId id;
        id.index1 = (int)( x >> 32 );
        id.world0 = (ushort)( x >> 16 );
        id.generation = (ushort)( x );
        return id;
    }

    /// Store a joint id into a uint64_t.
    public static ulong b3StoreJointId( b3JointId id )
    {
        return ( (ulong)(long)id.index1 << 32 ) | ( (ulong)id.world0 ) << 16 | (ulong)id.generation;
    }

    /// Load a uint64_t into a joint id.
    public static b3JointId b3LoadJointId( ulong x )
    {
        b3JointId id;
        id.index1 = (int)( x >> 32 );
        id.world0 = (ushort)( x >> 16 );
        id.generation = (ushort)( x );
        return id;
    }

    /// Store a contact id into three uint32 values.
    public static void b3StoreContactId( b3ContactId id, Span<uint> values )
    {
        values[0] = (uint)id.index1;
        values[1] = (uint)id.world0;
        values[2] = (uint)id.generation;
    }

    /// Load a contact id from three uint32 values.
    public static b3ContactId b3LoadContactId( ReadOnlySpan<uint> values )
    {
        b3ContactId id;
        id.index1 = (int)values[0];
        id.world0 = (ushort)values[1];
        id.padding = 0;
        id.generation = (uint)values[2];
        return id;
    }

    // ---------------------------------------------------------------------------------------------
    // math_functions.h inline functions
    // ---------------------------------------------------------------------------------------------

    /// @return the minimum of two integers.
    public static int b3MinInt( int a, int b )
    {
        return a < b ? a : b;
    }

    /// @return the maximum of two integers.
    public static int b3MaxInt( int a, int b )
    {
        return a > b ? a : b;
    }

    /// @return an integer clamped between a lower and upper bound.
    public static int b3ClampInt( int a, int lower, int upper )
    {
        return a < lower ? lower : ( upper < a ? upper : a );
    }

    /// @return the absolute value of a float.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static float b3AbsFloat( float a )
    {
        return a < 0 ? -a : a;
    }

    /// @return the minimum of two floats.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static float b3MinFloat( float a, float b )
    {
        return a < b ? a : b;
    }

    /// @return the maximum of two floats.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static float b3MaxFloat( float a, float b )
    {
        return a > b ? a : b;
    }

    /// @return a float clamped between a lower and upper bound.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static float b3ClampFloat( float a, float lower, float upper )
    {
        return a < lower ? lower : ( upper < a ? upper : a );
    }

    /// Interpolate a scalar.
    public static float b3LerpFloat( float a, float b, float alpha )
    {
        return ( 1.0f - alpha ) * a + alpha * b;
    }

    /// Compute an approximate arctangent in the range [-pi, pi]
    /// This is hand coded for cross-platform determinism. The atan2f
    /// function in the standard library is not cross-platform deterministic.
    /// Accurate to around 0.0023 degrees.
    public static float b3Atan2( float y, float x )
    {
        // Added check for (0,0) to match atan2f and avoid NaN
        if ( x == 0.0f && y == 0.0f )
        {
            return 0.0f;
        }

        float ax = b3AbsFloat( x );
        float ay = b3AbsFloat( y );
        float mx = b3MaxFloat( ay, ax );
        float mn = b3MinFloat( ay, ax );
        float a = mn / mx;

        // Minimax polynomial approximation to atan(a) on [0,1]
        float s = a * a;
        float c = s * a;
        float q = s * s;
        float r = 0.024840285f * q + 0.18681418f;
        float t = -0.094097948f * q - 0.33213072f;
        r = r * s + t;
        r = r * c + a;

        // Map to full circle
        if ( ay > ax )
        {
            r = 1.57079637f - r;
        }

        if ( x < 0 )
        {
            r = 3.14159274f - r;
        }

        if ( y < 0 )
        {
            r = -r;
        }

        return r;
    }

    // b3ComputeCosSin is B3_API (bound in Box3D.cs).

    /// @deprecated
    public static float b3Sin( float radians )
    {
        b3CosSin cs = b3ComputeCosSin( radians );
        return cs.sine;
    }

    /// @deprecated
    public static float b3Cos( float radians )
    {
        b3CosSin cs = b3ComputeCosSin( radians );
        return cs.cosine;
    }

    /// Convert any angle into the range [-pi, pi].
    public static float b3UnwindAngle( float radians )
    {
        // remainderf: IEEE 754 remainder, an exact operation
        return MathF.IEEERemainder( radians, 2.0f * B3_PI );
    }

    /// Vector addition.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Add( b3Vec3 a, b3Vec3 b )
    {
        return V3( a.x + b.x, a.y + b.y, a.z + b.z );
    }

    /// Vector subtraction.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Sub( b3Vec3 a, b3Vec3 b )
    {
        return V3( a.x - b.x, a.y - b.y, a.z - b.z );
    }

    /// Vector component-wise multiplication.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Mul( b3Vec3 a, b3Vec3 b )
    {
        return V3( a.x * b.x, a.y * b.y, a.z * b.z );
    }

    /// Vector negation.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Neg( b3Vec3 a )
    {
        return V3( -a.x, -a.y, -a.z );
    }

    /// Vector dot product.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static float b3Dot( b3Vec3 a, b3Vec3 b )
    {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }

    /// Vector length.
    public static float b3Length( b3Vec3 v )
    {
        return MathF.Sqrt( b3Dot( v, v ) );
    }

    /// Vector length squared.
    public static float b3LengthSquared( b3Vec3 a )
    {
        return a.x * a.x + a.y * a.y + a.z * a.z;
    }

    /// Distance between two points.
    public static float b3Distance( b3Vec3 a, b3Vec3 b )
    {
        b3Vec3 dv = V3( b.x - a.x, b.y - a.y, b.z - a.z );
        return b3Length( dv );
    }

    /// Squared distance between two points.
    public static float b3DistanceSquared( b3Vec3 a, b3Vec3 b )
    {
        b3Vec3 dv = V3( b.x - a.x, b.y - a.y, b.z - a.z );
        return dv.x * dv.x + dv.y * dv.y + dv.z * dv.z;
    }

    /// Normalize a vector. Returns a zero vector if the input vector is very small.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Normalize( b3Vec3 a )
    {
        float lengthSquared = a.x * a.x + a.y * a.y + a.z * a.z;
        if ( lengthSquared > 1000.0f * FLT_MIN )
        {
            float s = 1.0f / MathF.Sqrt( lengthSquared );
            b3Vec3 u = V3( s * a.x, s * a.y, s * a.z );
            return u;
        }
        return V3( 0.0f, 0.0f, 0.0f );
    }

    /// Normalize a vector and return the length. Returns a zero vector
    /// if the input is very small.
    public static b3Vec3 b3GetLengthAndNormalize( out float length, b3Vec3 a )
    {
        float lengthSquared = a.x * a.x + a.y * a.y + a.z * a.z;
        if ( lengthSquared > 1000.0f * FLT_MIN )
        {
            length = MathF.Sqrt( lengthSquared );
            float s = 1.0f / length;
            b3Vec3 u = V3( s * a.x, s * a.y, s * a.z );
            return u;
        }

        length = 0.0f;
        return V3( 0.0f, 0.0f, 0.0f );
    }

    /// Get a unit vector that is perpendicular to the supplied vector.
    public static b3Vec3 b3Perp( b3Vec3 a )
    {
        // Suppose vector a has all equal components and is a unit vector: a = (s, s, s)
        // Then 3*s*s = 1, s = sqrt(1/3) = 0.57735. This means that at least one component
        // of a unit vector must be greater or equal to 0.57735.
        b3Vec3 p;
        if ( a.x < -0.5f || 0.5f < a.x )
        {
            p = V3( a.y, -a.x, 0.0f );
        }
        else
        {
            p = V3( 0.0f, a.z, -a.y );
        }

        return b3Normalize( p );
    }

    /// Is a vector normalized? In other words, does it have unit length?
    public static bool b3IsNormalized( b3Vec3 a )
    {
        float aa = b3Dot( a, a );
        return b3AbsFloat( 1.0f - aa ) < 100.0f * FLT_EPSILON;
    }

    /// a + s * b
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3MulAdd( b3Vec3 a, float s, b3Vec3 b )
    {
        return V3( a.x + s * b.x, a.y + s * b.y, a.z + s * b.z );
    }

    /// a - s * b
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3MulSub( b3Vec3 a, float s, b3Vec3 b )
    {
        return V3( a.x - s * b.x, a.y - s * b.y, a.z - s * b.z );
    }

    /// s * a
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3MulSV( float s, b3Vec3 a )
    {
        return V3( s * a.x, s * a.y, s * a.z );
    }

    /// https://en.wikipedia.org/wiki/Cross_product
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3Cross( b3Vec3 a, b3Vec3 b )
    {
        b3Vec3 c;
        c.x = a.y * b.z - a.z * b.y;
        c.y = a.z * b.x - a.x * b.z;
        c.z = a.x * b.y - a.y * b.x;
        return c;
    }

    /// Linearly interpolate between two vectors.
    public static b3Vec3 b3Lerp( b3Vec3 a, b3Vec3 b, float alpha )
    {
        B3_ASSERT( 0.0f <= alpha && alpha <= 1.0f );

        b3Vec3 c = V3(
            ( 1.0f - alpha ) * a.x + alpha * b.x,
            ( 1.0f - alpha ) * a.y + alpha * b.y,
            ( 1.0f - alpha ) * a.z + alpha * b.z );
        return c;
    }

    /// Blend two vectors: s * a + t * b
    public static b3Vec3 b3Blend2( float s, b3Vec3 a, float t, b3Vec3 b )
    {
        b3Vec3 d = V3(
            s * a.x + t * b.x,
            s * a.y + t * b.y,
            s * a.z + t * b.z );
        return d;
    }

    /// Component-wise absolute value.
    public static b3Vec3 b3Abs( b3Vec3 a )
    {
        return V3( b3AbsFloat( a.x ), b3AbsFloat( a.y ), b3AbsFloat( a.z ) );
    }

    /// Component-wise -1 or 1 (1 if zero).
    public static b3Vec3 b3Sign( b3Vec3 a )
    {
        return V3( a.x >= 0.0f ? 1.0f : -1.0f, a.y >= 0.0f ? 1.0f : -1.0f, a.z >= 0.0f ? 1.0f : -1.0f );
    }

    /// Component-wise minimum value.
    public static b3Vec3 b3Min( b3Vec3 a, b3Vec3 b )
    {
        return V3( b3MinFloat( a.x, b.x ), b3MinFloat( a.y, b.y ), b3MinFloat( a.z, b.z ) );
    }

    /// Component-wise maximum value.
    public static b3Vec3 b3Max( b3Vec3 a, b3Vec3 b )
    {
        return V3( b3MaxFloat( a.x, b.x ), b3MaxFloat( a.y, b.y ), b3MaxFloat( a.z, b.z ) );
    }

    /// Component-wise clamped value.
    public static b3Vec3 b3Clamp( b3Vec3 a, b3Vec3 lower, b3Vec3 upper )
    {
        b3Vec3 b;
        b.x = b3ClampFloat( a.x, lower.x, upper.x );
        b.y = b3ClampFloat( a.y, lower.y, upper.y );
        b.z = b3ClampFloat( a.z, lower.z, upper.z );
        return b;
    }

    /// Create a safe scaling value for scaling collision. This allows
    /// negative scale, but keeps scale sufficiently far from zero.
    public static b3Vec3 b3SafeScale( b3Vec3 a )
    {
        b3Vec3 absScale = b3Abs( a );
        b3Vec3 minScale = V3( B3_MIN_SCALE, B3_MIN_SCALE, B3_MIN_SCALE );
        b3Vec3 safeScale = b3Mul( b3Sign( a ), b3Max( absScale, minScale ) );
        return safeScale;
    }

    /// Does the supplied quaternion have unit length?
    public static bool b3IsNormalizedQuat( b3Quat q )
    {
        float qq = q.v.x * q.v.x + q.v.y * q.v.y + q.v.z * q.v.z + q.s * q.s;
        return 1.0f - 20.0f * FLT_EPSILON < qq && qq < 1.0f + 20.0f * FLT_EPSILON;
    }

    /// Rotate a vector.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3RotateVector( b3Quat q, b3Vec3 v )
    {
        // v + 2 * cross(q.v, cross(q.v, v) + q.s * v)
        b3Vec3 t1 = b3Cross( q.v, v );
        b3Vec3 t2 = b3MulAdd( t1, q.s, v );
        b3Vec3 t3 = b3Cross( q.v, t2 );
        return b3MulAdd( v, 2.0f, t3 );
    }

    /// Inverse rotate a vector.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3InvRotateVector( b3Quat q, b3Vec3 v )
    {
        // v + 2 * cross(q.v, cross(q.v, v) - q.s * v)
        b3Vec3 t1 = b3Cross( q.v, v );
        b3Vec3 t2 = b3MulSub( t1, q.s, v );
        b3Vec3 t3 = b3Cross( q.v, t2 );
        return b3MulAdd( v, 2.0f, t3 );
    }

    /// Compute dot product of two quaternions. Useful for polarity tests.
    public static float b3DotQuat( b3Quat a, b3Quat b )
    {
        return a.v.x * b.v.x + a.v.y * b.v.y + a.v.z * b.v.z + a.s * b.s;
    }

    /// Multiply two quaternions.
    public static b3Quat b3MulQuat( b3Quat q1, b3Quat q2 )
    {
        b3Vec3 t1 = b3Cross( q1.v, q2.v );
        b3Vec3 t2 = b3MulAdd( t1, q1.s, q2.v );
        b3Vec3 t3 = b3MulAdd( t2, q2.s, q1.v );
        b3Quat q = Q( t3, q1.s * q2.s - b3Dot( q1.v, q2.v ) );
        return q;
    }

    /// Compute a relative quaternion.
    /// inv(q1) * q2
    public static b3Quat b3InvMulQuat( b3Quat q1, b3Quat q2 )
    {
        b3Vec3 t1 = b3Cross( q2.v, q1.v );
        b3Vec3 t2 = b3MulAdd( t1, q1.s, q2.v );
        b3Vec3 t3 = b3MulSub( t2, q2.s, q1.v );
        b3Quat q = Q( t3, q1.s * q2.s + b3Dot( q1.v, q2.v ) );
        return q;
    }

    /// Quaternion conjugate (cheap inverse).
    public static b3Quat b3Conjugate( b3Quat q )
    {
        return Q( -q.v.x, -q.v.y, -q.v.z, q.s );
    }

    /// Component-wise quaternion negation.
    public static b3Quat b3NegateQuat( b3Quat q )
    {
        return Q( -q.v.x, -q.v.y, -q.v.z, -q.s );
    }

    /// Normalize a quaternion.
    public static b3Quat b3NormalizeQuat( b3Quat q )
    {
        float lengthSq = b3DotQuat( q, q );
        if ( lengthSq > 1000.0f * FLT_MIN )
        {
            float s = 1.0f / MathF.Sqrt( lengthSq );
            b3Quat qn = Q( s * q.v.x, s * q.v.y, s * q.v.z, s * q.s );
            return qn;
        }

        return b3Quat_identity;
    }

    /// Make a quaternion that is equivalent to rotating around an axis by a specified angle.
    public static b3Quat b3MakeQuatFromAxisAngle( b3Vec3 axis, float radians )
    {
        B3_ASSERT( b3IsNormalized( axis ) );
        b3CosSin cs = b3ComputeCosSin( 0.5f * radians );
        b3Quat q = Q( cs.sine * axis.x, cs.sine * axis.y, cs.sine * axis.z, cs.cosine );
        return q;
    }

    /// Get the axis and angle from a quaternion. Assumes the quaternion is normalized.
    public static b3Vec3 b3GetAxisAngle( out float radians, b3Quat q )
    {
        float length = MathF.Sqrt( q.v.x * q.v.x + q.v.y * q.v.y + q.v.z * q.v.z );
        radians = 2.0f * b3Atan2( length, q.s );
        if ( length > 0.0f )
        {
            float invLength = 1.0f / length;
            b3Vec3 axis = V3( invLength * q.v.x, invLength * q.v.y, invLength * q.v.z );
            return axis;
        }

        return b3Vec3_zero;
    }

    /// Get the angle for a quaternion in radians
    public static float b3GetQuatAngle( b3Quat q )
    {
        float length = MathF.Sqrt( q.v.x * q.v.x + q.v.y * q.v.y + q.v.z * q.v.z );
        return 2.0f * b3Atan2( length, q.s );
    }

    // b3MakeQuatFromMatrix and b3ComputeQuatBetweenUnitVectors are B3_API (bound in Box3D.cs).

    /// Twist angle around the z-axis, used for twist limit and revolute angle limit
    public static float b3GetTwistAngle( b3Quat q )
    {
        // Account for polarity to keep the twist angle in range.
        // This is simpler than asking the user to check polarity or unwinding.
        float twist = q.s < 0.0f ? b3Atan2( -q.v.z, -q.s ) : b3Atan2( q.v.z, q.s );
        twist *= 2.0f;
        B3_ASSERT( -B3_PI <= twist && twist <= B3_PI );
        return twist;
    }

    /// Swing angle used for cone limit
    public static float b3GetSwingAngle( b3Quat q )
    {
        // Polarity should not matter because all terms are squared.
        float x = MathF.Sqrt( q.v.z * q.v.z + q.s * q.s );
        float y = MathF.Sqrt( q.v.x * q.v.x + q.v.y * q.v.y );
        float swing = 2.0f * b3Atan2( y, x );
        B3_ASSERT( 0.0f <= swing && swing <= B3_PI );
        return swing;
    }

    /// Linearly interpolate and normalize between two quaternions
    public static b3Quat b3NLerp( b3Quat q1, b3Quat q2, float alpha )
    {
        B3_VALIDATE( 0.0f <= alpha && alpha <= 1.0f );
        if ( b3DotQuat( q1, q2 ) < 0.0f )
        {
            q1 = Q( -q1.v.x, -q1.v.y, -q1.v.z, -q1.s );
        }

        b3Quat q;
        q.v = b3Lerp( q1.v, q2.v, alpha );
        q.s = ( 1.0f - alpha ) * q1.s + alpha * q2.s;

        return b3NormalizeQuat( q );
    }

    /// Multiply two transforms. If the result is applied to a point p local to frame B,
    /// the transform would first convert p to a point local to frame A, then into a point
    /// in the world frame. This is useful if frame B is a child of frame A.
    public static b3Transform b3MulTransforms( b3Transform a, b3Transform b )
    {
        b3Transform @out;
        @out.p = b3Add( b3RotateVector( a.q, b.p ), a.p );
        @out.q = b3MulQuat( a.q, b.q );
        return @out;
    }

    /// Creates a transform that converts a local point in frame B to a local point in frame A.
    /// This is useful for transforming points between the local spaces of two frames that are
    /// in world space.
    public static b3Transform b3InvMulTransforms( b3Transform a, b3Transform b )
    {
        b3Transform @out;
        @out.p = b3InvRotateVector( a.q, b3Sub( b.p, a.p ) );
        @out.q = b3InvMulQuat( a.q, b.q );
        return @out;
    }

    /// Get the inverse of a transform.
    public static b3Transform b3InvertTransform( b3Transform t )
    {
        b3Transform @out;
        @out.p = b3InvRotateVector( t.q, b3Neg( t.p ) );
        @out.q = b3Conjugate( t.q );
        return @out;
    }

    /// Transform a point.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3TransformPoint( b3Transform t, b3Vec3 v )
    {
        b3Vec3 rv = b3RotateVector( t.q, v );
        return b3Add( rv, t.p );
    }

    /// Inverse transform a point.
    public static b3Vec3 b3InvTransformPoint( b3Transform t, b3Vec3 v )
    {
        return b3InvRotateVector( t.q, b3Sub( v, t.p ) );
    }

    // World position boundary (single precision: b3Pos == b3Vec3, b3WorldTransform == b3Transform).

    /// Convert a vector to a world position.
    public static b3Vec3 b3ToPos( b3Vec3 v )
    {
        return V3( v.x, v.y, v.z );
    }

    /// Lossy conversion of a world position to a float vector.
    public static b3Vec3 b3ToVec3( b3Vec3 p )
    {
        return V3( (float)p.x, (float)p.y, (float)p.z );
    }

    /// Narrow a world coordinate to float, rounding toward negative infinity.
    /// With large world mode off this is a plain conversion.
    public static float b3RoundDownFloat( double x )
    {
        return (float)x;
    }

    /// Narrow a world coordinate to float, rounding toward positive infinity.
    /// With large world mode off this is a plain conversion.
    public static float b3RoundUpFloat( double x )
    {
        return (float)x;
    }

    /// a - b, demoted to float. The primary precision boundary operation.
    public static b3Vec3 b3SubPos( b3Vec3 a, b3Vec3 b )
    {
        return V3( (float)( a.x - b.x ), (float)( a.y - b.y ), (float)( a.z - b.z ) );
    }

    /// p + d
    public static b3Vec3 b3OffsetPos( b3Vec3 p, b3Vec3 d )
    {
        return V3( p.x + d.x, p.y + d.y, p.z + d.z );
    }

    /// World position interpolation for sweeps and sampling.
    public static b3Vec3 b3LerpPosition( b3Vec3 a, b3Vec3 b, float t )
    {
        return V3(
            ( 1.0f - t ) * a.x + t * b.x,
            ( 1.0f - t ) * a.y + t * b.y,
            ( 1.0f - t ) * a.z + t * b.z );
    }

    /// Transform a local point to a world position.
    public static b3Vec3 b3TransformWorldPoint( b3Transform t, b3Vec3 p )
    {
        b3Vec3 r = b3RotateVector( t.q, p );
        return V3( t.p.x + r.x, t.p.y + r.y, t.p.z + r.z );
    }

    /// Transform a world position to a local point.
    public static b3Vec3 b3InvTransformWorldPoint( b3Transform t, b3Vec3 p )
    {
        b3Vec3 d = V3( (float)( p.x - t.p.x ), (float)( p.y - t.p.y ), (float)( p.z - t.p.z ) );
        return b3InvRotateVector( t.q, d );
    }

    /// Compose a world transform with a local transform.
    public static b3Transform b3MulWorldTransforms( b3Transform A, b3Transform B )
    {
        b3Transform C;
        C.q = b3MulQuat( A.q, B.q );
        b3Vec3 r = b3RotateVector( A.q, B.p );
        C.p = V3( A.p.x + r.x, A.p.y + r.y, A.p.z + r.z );
        return C;
    }

    /// Relative transform of frame B in frame A. The narrow phase boundary.
    public static b3Transform b3InvMulWorldTransforms( b3Transform A, b3Transform B )
    {
        b3Transform C;
        C.q = b3InvMulQuat( A.q, B.q );
        b3Vec3 d = V3( (float)( B.p.x - A.p.x ), (float)( B.p.y - A.p.y ), (float)( B.p.z - A.p.z ) );
        C.p = b3InvRotateVector( A.q, d );
        return C;
    }

    /// Shift a world transform into the frame of a base position.
    public static b3Transform b3ToRelativeTransform( b3Transform t, b3Vec3 @base )
    {
        b3Transform r;
        r.q = t.q;
        r.p = V3( (float)( t.p.x - @base.x ), (float)( t.p.y - @base.y ), (float)( t.p.z - @base.z ) );
        return r;
    }

    /// Promote a float transform to a world transform. Lossless.
    public static b3Transform b3MakeWorldTransform( b3Transform t )
    {
        b3Transform w;
        w.p = b3ToPos( t.p );
        w.q = t.q;
        return w;
    }

    /// Translate a local AABB by a world position. In single precision mode the rounding is a no-op.
    public static b3AABB b3OffsetAABB( b3AABB localBox, b3Vec3 origin )
    {
        b3AABB @out;
        @out.lowerBound.x = b3RoundDownFloat( origin.x + localBox.lowerBound.x );
        @out.lowerBound.y = b3RoundDownFloat( origin.y + localBox.lowerBound.y );
        @out.lowerBound.z = b3RoundDownFloat( origin.z + localBox.lowerBound.z );
        @out.upperBound.x = b3RoundUpFloat( origin.x + localBox.upperBound.x );
        @out.upperBound.y = b3RoundUpFloat( origin.y + localBox.upperBound.y );
        @out.upperBound.z = b3RoundUpFloat( origin.z + localBox.upperBound.z );
        return @out;
    }

    /// Compute the determinant of a 3-by-3 matrix.
    public static float b3Det( b3Matrix3 m )
    {
        return b3Dot( m.cx, b3Cross( m.cy, m.cz ) );
    }

    /// Multiply a matrix times a column vector.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Vec3 b3MulMV( b3Matrix3 m, b3Vec3 a )
    {
        b3Vec3 b = V3(
            m.cx.x * a.x + m.cy.x * a.y + m.cz.x * a.z,
            m.cx.y * a.x + m.cy.y * a.y + m.cz.y * a.z,
            m.cx.z * a.x + m.cy.z * a.y + m.cz.z * a.z );
        return b;
    }

    /// Negate a matrix.
    public static b3Matrix3 b3NegateMat3( b3Matrix3 a )
    {
        return M3(
            V3( -a.cx.x, -a.cx.y, -a.cx.z ),
            V3( -a.cy.x, -a.cy.y, -a.cy.z ),
            V3( -a.cz.x, -a.cz.y, -a.cz.z ) );
    }

    /// Matrix addition.
    /// @return a + b
    public static b3Matrix3 b3AddMM( b3Matrix3 a, b3Matrix3 b )
    {
        return M3(
            V3( a.cx.x + b.cx.x, a.cx.y + b.cx.y, a.cx.z + b.cx.z ),
            V3( a.cy.x + b.cy.x, a.cy.y + b.cy.y, a.cy.z + b.cy.z ),
            V3( a.cz.x + b.cz.x, a.cz.y + b.cz.y, a.cz.z + b.cz.z ) );
    }

    /// Matrix subtraction.
    /// @return a - b
    public static b3Matrix3 b3SubMM( b3Matrix3 a, b3Matrix3 b )
    {
        return M3(
            V3( a.cx.x - b.cx.x, a.cx.y - b.cx.y, a.cx.z - b.cx.z ),
            V3( a.cy.x - b.cy.x, a.cy.y - b.cy.y, a.cy.z - b.cy.z ),
            V3( a.cz.x - b.cz.x, a.cz.y - b.cz.y, a.cz.z - b.cz.z ) );
    }

    /// Multiply a matrix by a scalar, component-wise.
    public static b3Matrix3 b3MulSM( float s, b3Matrix3 a )
    {
        return M3(
            V3( s * a.cx.x, s * a.cx.y, s * a.cx.z ),
            V3( s * a.cy.x, s * a.cy.y, s * a.cy.z ),
            V3( s * a.cz.x, s * a.cz.y, s * a.cz.z ) );
    }

    /// Matrix multiplication.
    /// @return a * b
    public static b3Matrix3 b3MulMM( b3Matrix3 a, b3Matrix3 b )
    {
        b3Matrix3 @out;
        @out.cx = b3MulMV( a, b.cx );
        @out.cy = b3MulMV( a, b.cy );
        @out.cz = b3MulMV( a, b.cz );
        return @out;
    }

    /// Matrix transpose.
    public static b3Matrix3 b3Transpose( b3Matrix3 m )
    {
        b3Matrix3 @out;
        @out.cx = V3( m.cx.x, m.cy.x, m.cz.x );
        @out.cy = V3( m.cx.y, m.cy.y, m.cz.y );
        @out.cz = V3( m.cx.z, m.cy.z, m.cz.z );

        return @out;
    }

    /// General matrix inverse.
    public static b3Matrix3 b3InvertMatrix( b3Matrix3 m )
    {
        float det = b3Det( m );
        if ( b3AbsFloat( det ) > 1000.0f * FLT_MIN )
        {
            float invDet = 1.0f / det;
            b3Matrix3 @out;
            @out.cx = b3MulSV( invDet, b3Cross( m.cy, m.cz ) );
            @out.cy = b3MulSV( invDet, b3Cross( m.cz, m.cx ) );
            @out.cz = b3MulSV( invDet, b3Cross( m.cx, m.cy ) );

            return b3Transpose( @out );
        }

        return b3Mat3_zero;
    }

    /// Solve a matrix equation.
    /// @return inv(m) * a
    public static b3Vec3 b3Solve3( b3Matrix3 m, b3Vec3 a )
    {
        float det = b3Det( m );
        if ( b3AbsFloat( det ) > 1000.0f * FLT_MIN )
        {
            float invDet = 1.0f / det;
            b3Matrix3 s;
            s.cx = b3Cross( m.cy, m.cz );
            s.cy = b3Cross( m.cz, m.cx );
            s.cz = b3Cross( m.cx, m.cy );

            b3Vec3 b = V3(
                invDet * b3Dot( s.cx, a ),
                invDet * b3Dot( s.cy, a ),
                invDet * b3Dot( s.cz, a ) );

            return b;
        }

        return b3Vec3_zero;
    }

    /// Invert a matrix.
    public static b3Matrix3 b3InvertT( b3Matrix3 m )
    {
        float det = b3Det( m );
        if ( b3AbsFloat( det ) > 1000.0f * FLT_MIN )
        {
            float invDet = 1.0f / det;
            b3Matrix3 @out;
            @out.cx = b3MulSV( invDet, b3Cross( m.cy, m.cz ) );
            @out.cy = b3MulSV( invDet, b3Cross( m.cz, m.cx ) );
            @out.cz = b3MulSV( invDet, b3Cross( m.cx, m.cy ) );
            return @out;
        }

        return b3Mat3_zero;
    }

    /// Get the component-wise absolute value of a matrix.
    public static b3Matrix3 b3AbsMatrix3( b3Matrix3 m )
    {
        b3Matrix3 @out;
        @out.cx = b3Abs( m.cx );
        @out.cy = b3Abs( m.cy );
        @out.cz = b3Abs( m.cz );

        return @out;
    }

    /// Make a matrix from a quaternion. This is useful if you need to
    /// rotate many vectors.
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static b3Matrix3 b3MakeMatrixFromQuat( b3Quat q )
    {
        float xx = q.v.x * q.v.x;
        float yy = q.v.y * q.v.y;
        float zz = q.v.z * q.v.z;
        float xy = q.v.x * q.v.y;
        float xz = q.v.x * q.v.z;
        float xw = q.v.x * q.s;
        float yz = q.v.y * q.v.z;
        float yw = q.v.y * q.s;
        float zw = q.v.z * q.s;

        return M3(
            V3( 1.0f - 2.0f * ( yy + zz ), 2.0f * ( xy + zw ), 2.0f * ( xz - yw ) ),
            V3( 2.0f * ( xy - zw ), 1.0f - 2.0f * ( xx + zz ), 2.0f * ( yz + xw ) ),
            V3( 2.0f * ( xz + yw ), 2.0f * ( yz - xw ), 1.0f - 2.0f * ( xx + yy ) ) );
    }

    // b3Steiner is B3_API (bound in Box3D.cs).

    /// Get the AABB of a point cloud.
    public static b3AABB b3MakeAABB( b3Vec3* points, int count, float radius )
    {
        B3_ASSERT( count > 0 );
        b3AABB a = AABB( points[0], points[0] );
        for ( int i = 1; i < count; ++i )
        {
            a.lowerBound = b3Min( a.lowerBound, points[i] );
            a.upperBound = b3Max( a.upperBound, points[i] );
        }

        b3Vec3 r = V3( radius, radius, radius );
        a.lowerBound = b3Sub( a.lowerBound, r );
        a.upperBound = b3Add( a.upperBound, r );

        return a;
    }

    /// Get the AABB of a point cloud (span overload of the pointer version).
    public static b3AABB b3MakeAABB( ReadOnlySpan<b3Vec3> points, int count, float radius )
    {
        B3_ASSERT( count > 0 && count <= points.Length );
        fixed ( b3Vec3* p = points )
        {
            return b3MakeAABB( p, count, radius );
        }
    }

    /// Does a fully contain b?
    public static bool b3AABB_Contains( b3AABB a, b3AABB b )
    {
        if ( a.lowerBound.x > b.lowerBound.x || b.upperBound.x > a.upperBound.x )
            return false;
        if ( a.lowerBound.y > b.lowerBound.y || b.upperBound.y > a.upperBound.y )
            return false;
        if ( a.lowerBound.z > b.lowerBound.z || b.upperBound.z > a.upperBound.z )
            return false;

        return true;
    }

    /// Get the surface area of an axis-aligned bounding box.
    public static float b3AABB_Area( b3AABB a )
    {
        b3Vec3 delta = b3Sub( a.upperBound, a.lowerBound );
        return 2.0f * ( delta.x * delta.y + delta.y * delta.z + delta.z * delta.x );
    }

    /// Get the center of an axis-aligned bounding box.
    public static b3Vec3 b3AABB_Center( b3AABB a )
    {
        return b3MulSV( 0.5f, b3Add( a.upperBound, a.lowerBound ) );
    }

    /// Get the extents (half-widths) of an axis-aligned bounding box.
    public static b3Vec3 b3AABB_Extents( b3AABB a )
    {
        return b3MulSV( 0.5f, b3Sub( a.upperBound, a.lowerBound ) );
    }

    /// Get the union of two axis-aligned bounding boxes.
    public static b3AABB b3AABB_Union( b3AABB a, b3AABB b )
    {
        b3AABB @out;
        @out.lowerBound = b3Min( a.lowerBound, b.lowerBound );
        @out.upperBound = b3Max( a.upperBound, b.upperBound );
        return @out;
    }

    /// Add uniform padding to an axis-aligned bounding box.
    public static b3AABB b3AABB_Inflate( b3AABB a, float extension )
    {
        b3Vec3 radius = V3( extension, extension, extension );

        b3AABB @out;
        @out.lowerBound = b3Sub( a.lowerBound, radius );
        @out.upperBound = b3Add( a.upperBound, radius );
        return @out;
    }

    /// Do two axis-aligned boxes overlap?
    public static bool b3AABB_Overlaps( b3AABB a, b3AABB b )
    {
        // No intersection if separated along one axis
        if ( a.upperBound.x < b.lowerBound.x || a.lowerBound.x > b.upperBound.x )
            return false;
        if ( a.upperBound.y < b.lowerBound.y || a.lowerBound.y > b.upperBound.y )
            return false;
        if ( a.upperBound.z < b.lowerBound.z || a.lowerBound.z > b.upperBound.z )
            return false;

        // Overlapping on all axis means bounds are intersecting
        return true;
    }

    /// Transform an axis-aligned bounding box. This can create a larger box
    /// than if you recomputed the AABB of the original shape with the transform
    /// applied.
    public static b3AABB b3AABB_Transform( b3Transform transform, b3AABB a )
    {
        b3Vec3 center = b3TransformPoint( transform, b3AABB_Center( a ) );
        b3Matrix3 m = b3MakeMatrixFromQuat( transform.q );
        b3Vec3 extent = b3MulMV( b3AbsMatrix3( m ), b3AABB_Extents( a ) );
        b3AABB @out = AABB( b3Sub( center, extent ), b3Add( center, extent ) );
        return @out;
    }

    /// Get the closest point on an axis-aligned bounding box.
    public static b3Vec3 b3ClosestPointToAABB( b3Vec3 point, b3AABB a )
    {
        return b3Clamp( point, a.lowerBound, a.upperBound );
    }

    /// One-dimensional mass-spring-damper simulation. Returns the new velocity given the position and
    /// time step. You can then compute the new position using:
    /// position += timeStep * newVelocity
    public static float b3SpringDamper( float hertz, float dampingRatio, float position, float velocity, float timeStep )
    {
        float omega = 2.0f * B3_PI * hertz;
        float omegaH = omega * timeStep;
        return ( velocity - omega * omegaH * position ) / ( 1.0f + 2.0f * dampingRatio * omegaH + omegaH * omegaH );
    }

    // ---------------------------------------------------------------------------------------------
    // collision.h inline functions
    // ---------------------------------------------------------------------------------------------

    /// Get proxy user data
    public static ulong b3DynamicTree_GetUserData( b3DynamicTree* tree, int proxyId )
    {
        return tree->proxies[proxyId].userData;
    }

    /// Get proxy user data
    public static ulong b3DynamicTree_GetUserData( in b3DynamicTree tree, int proxyId )
    {
        return tree.proxies[proxyId].userData;
    }

    /// Get the AABB of a proxy
    public static b3AABB b3DynamicTree_GetAABB( b3DynamicTree* tree, int proxyId )
    {
        return tree->nodes[tree->proxies[proxyId].node].aabb;
    }

    /// Get the AABB of a proxy
    public static b3AABB b3DynamicTree_GetAABB( in b3DynamicTree tree, int proxyId )
    {
        return tree.nodes[tree.proxies[proxyId].node].aabb;
    }

    /// Get read only hull vertices.
    public static b3HullVertex* b3GetHullVertices( b3HullData* hull )
    {
        if ( hull->vertexOffset == 0 )
        {
            return null;
        }

        return (b3HullVertex*)( (byte*)hull + hull->vertexOffset );
    }

    /// Get read only hull points.
    public static b3Vec3* b3GetHullPoints( b3HullData* hull )
    {
        if ( hull->pointOffset == 0 )
        {
            return null;
        }

        return (b3Vec3*)( (byte*)hull + hull->pointOffset );
    }

    /// Get read only hull half edges.
    public static b3HullHalfEdge* b3GetHullEdges( b3HullData* hull )
    {
        if ( hull->edgeOffset == 0 )
        {
            return null;
        }

        return (b3HullHalfEdge*)( (byte*)hull + hull->edgeOffset );
    }

    /// Get read only hull planes.
    public static b3Plane* b3GetHullPlanes( b3HullData* hull )
    {
        if ( hull->planeOffset == 0 )
        {
            return null;
        }

        return (b3Plane*)( (byte*)hull + hull->planeOffset );
    }

    /// Get read only hull faces.
    public static b3HullFace* b3GetHullFaces( b3HullData* hull )
    {
        if ( hull->faceOffset == 0 )
        {
            return null;
        }

        return (b3HullFace*)( (byte*)hull + hull->faceOffset );
    }

    /// Get read only SOA vertices. This is an array of vertices with all x values,
    /// y values, and z values as separate arrays. The array lengths are padded to
    /// a multiple of 8. The padded values are repeats of the first value.
    public static float* b3GetHullSoaVertices( b3HullData* hull )
    {
        if ( hull->soaVertexOffset == 0 )
        {
            return null;
        }

        return (float*)( (byte*)hull + hull->soaVertexOffset );
    }

    /// Get read only SOA unit normal vectors. This is an array of normals with all x values,
    /// y values, and z values as separate arrays. The array lengths are padded to
    /// a multiple of 8. The padded values are 0.
    public static float* b3GetHullSoaNormals( b3HullData* hull )
    {
        if ( hull->soaNormalOffset == 0 )
        {
            return null;
        }

        return (float*)( (byte*)hull + hull->soaNormalOffset );
    }

    /// Get the dot products of the two adjacent face normals for each full edge.
    public static float* b3GetHullEdgeCosines( b3HullData* hull )
    {
        if ( hull->edgeCosineOffset == 0 )
        {
            return null;
        }

        return (float*)( (byte*)hull + hull->edgeCosineOffset );
    }

    /// Get read only mesh BVH nodes.
    public static b3MeshNode* b3GetMeshNodes( b3MeshData* mesh )
    {
        if ( mesh->nodeOffset == 0 )
        {
            return null;
        }

        return (b3MeshNode*)( (byte*)mesh + mesh->nodeOffset );
    }

    /// Get read only mesh vertices.
    public static b3Vec3* b3GetMeshVertices( b3MeshData* mesh )
    {
        if ( mesh->vertexOffset == 0 )
        {
            return null;
        }

        return (b3Vec3*)( (byte*)mesh + mesh->vertexOffset );
    }

    /// Get read only mesh triangles.
    public static b3MeshTriangle* b3GetMeshTriangles( b3MeshData* mesh )
    {
        if ( mesh->triangleOffset == 0 )
        {
            return null;
        }

        return (b3MeshTriangle*)( (byte*)mesh + mesh->triangleOffset );
    }

    /// Get read only mesh materials. The count is equal to the triangle count.
    public static byte* b3GetMeshMaterialIndices( b3MeshData* mesh )
    {
        if ( mesh->materialOffset == 0 )
        {
            return null;
        }

        return (byte*)mesh + mesh->materialOffset;
    }

    /// Get read only mesh flags. The count is equal to the triangle count.
    public static byte* b3GetMeshFlags( b3MeshData* mesh )
    {
        if ( mesh->flagsOffset == 0 )
        {
            return null;
        }

        return (byte*)mesh + mesh->flagsOffset;
    }

    /// Get read only quantized angles between neighboring triangle normals.
    public static sbyte* b3GetMeshEdgeAngles( b3MeshData* mesh )
    {
        if ( mesh->edgeAngleOffset == 0 )
        {
            return null;
        }

        return (sbyte*)( (byte*)mesh + mesh->edgeAngleOffset );
    }

    /// Get read only vertex flags.
    public static byte* b3GetMeshVertexFlags( b3MeshData* mesh )
    {
        if ( mesh->vertexFlagOffset == 0 )
        {
            return null;
        }

        return (byte*)mesh + mesh->vertexFlagOffset;
    }

    /// Get read only compressed heights. One uint16_t per grid point.
    public static ushort* b3GetHeightFieldCompressedHeights( b3HeightFieldData* hf )
    {
        if ( hf->heightsOffset == 0 )
        {
            return null;
        }

        return (ushort*)( (byte*)hf + hf->heightsOffset );
    }

    /// Get read only material indices. One uint8_t per cell.
    public static byte* b3GetHeightFieldMaterialIndices( b3HeightFieldData* hf )
    {
        if ( hf->materialOffset == 0 )
        {
            return null;
        }

        return (byte*)hf + hf->materialOffset;
    }

    /// Get read only triangle flags. One uint8_t per triangle.
    public static byte* b3GetHeightFieldFlags( b3HeightFieldData* hf )
    {
        if ( hf->flagsOffset == 0 )
        {
            return null;
        }

        return (byte*)hf + hf->flagsOffset;
    }

    // ---------------------------------------------------------------------------------------------
    // types.h inline functions
    // ---------------------------------------------------------------------------------------------

    /// Pack an RGB color with a material preset for debug draw. The preset rides in
    /// the high byte where the color converters ignore it.
    public static uint b3MakeDebugColor( b3HexColor rgb, b3DebugMaterial material )
    {
        return ( (uint)rgb & 0x00FFFFFFu ) | ( (uint)material << 24 );
    }
}

/// C# 14 extension operators mirroring the C++ operators at the end of math_functions.h.
/// The b3Pos operators of the double precision build collapse into these (b3Pos == b3Vec3).
/// Callers need `using Box3DSamples;` (or to live in namespace Box3DSamples) to see them.
public static class B3Operators
{
    extension( b3Vec3 )
    {
        /// Vector negation.
        public static b3Vec3 operator -( b3Vec3 a )
        {
            b3Vec3 r;
            r.x = -a.x;
            r.y = -a.y;
            r.z = -a.z;
            return r;
        }

        /// Vector scaling.
        public static b3Vec3 operator *( float s, b3Vec3 a )
        {
            b3Vec3 r;
            r.x = s * a.x;
            r.y = s * a.y;
            r.z = s * a.z;
            return r;
        }

        /// Vector scaling.
        public static b3Vec3 operator *( b3Vec3 a, float s )
        {
            b3Vec3 r;
            r.x = s * a.x;
            r.y = s * a.y;
            r.z = s * a.z;
            return r;
        }

        /// Component-wise vector multiplication.
        public static b3Vec3 operator *( b3Vec3 a, b3Vec3 b )
        {
            b3Vec3 r;
            r.x = a.x * b.x;
            r.y = a.y * b.y;
            r.z = a.z * b.z;
            return r;
        }

        /// Vector addition.
        public static b3Vec3 operator +( b3Vec3 a, b3Vec3 b )
        {
            b3Vec3 r;
            r.x = a.x + b.x;
            r.y = a.y + b.y;
            r.z = a.z + b.z;
            return r;
        }

        /// Vector subtraction.
        public static b3Vec3 operator -( b3Vec3 a, b3Vec3 b )
        {
            b3Vec3 r;
            r.x = a.x - b.x;
            r.y = a.y - b.y;
            r.z = a.z - b.z;
            return r;
        }
    }

    extension( ref b3Vec3 a )
    {
        /// Vector addition.
        public void operator +=( b3Vec3 b )
        {
            a.x += b.x;
            a.y += b.y;
            a.z += b.z;
        }

        /// Vector subtraction.
        public void operator -=( b3Vec3 b )
        {
            a.x -= b.x;
            a.y -= b.y;
            a.z -= b.z;
        }

        /// Vector scaling.
        public void operator *=( float s )
        {
            a.x *= s;
            a.y *= s;
            a.z *= s;
        }
    }
}
