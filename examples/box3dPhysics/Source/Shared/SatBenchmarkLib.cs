// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/sat_benchmark.h + sat_benchmark.c (Box3D samples).
//
// Compares GJK (b3ShapeDistance) against SAT (b3ComputeSeparatingAxis) on hull pairs held
// inside the speculative margin, so neither query can exit early. SAT is internal, so this
// is only available when Box3D is linked statically, see BOX3D_INTERNAL_BENCHMARKS.
//
// The box3d shared library exports neither b3ComputeSeparatingAxis nor b3Get/SetSIMDWidth. Like the C,
// the SAT half is compiled only with BOX3D_INTERNAL_BENCHMARKS (a box3d build that exports them).
// Without it RunSatBenchmark measures the distance half only and reports zero SAT results.

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3SeparatingFeature;

namespace Box3DSamples;

public enum SatHullType
{
    satHull_complex,
    satHull_rock,
    satHull_cylinder,
    satHull_count
}

[InlineArray( SatBenchmarkLib.SAT_PAIR_COUNT )]
public struct b3TransformArray1000
{
    private b3Transform _e;
}

[InlineArray( SatBenchmarkLib.SAT_PAIR_COUNT )]
public struct b3SimplexCacheArray1000
{
    private b3SimplexCache _e;
}

public unsafe struct SatBenchmarkData
{
    public b3HullData* hullA;
    public b3HullData* hullB;
    public float innerRadiusA;
    public float innerRadiusB;

    // Hull A sits at the origin so these are the poses of B in the frame of A
    public b3TransformArray1000 transforms;

    // Converged GJK caches for a warm started distance query
    public b3SimplexCacheArray1000 caches;

    public float targetDistance;
    public float maxPlacementError;
}

public struct SatBenchmarkResult
{
    public float distanceMs;
    public float satMs;
    public int queryCount;
    public float averageDistance;
    public float averageSeparation;
    public float averageIterations;

    // Should be zero, otherwise the placement let SAT exit early
    public int earlyReturnCount;
}

public static unsafe class SatBenchmarkLib
{
    public const int SAT_PAIR_COUNT = 1000;

#if BOX3D_INTERNAL_BENCHMARKS
    public const bool SAT_AVAILABLE = true;
#else
    public const bool SAT_AVAILABLE = false;
#endif

#if BOX3D_INTERNAL_BENCHMARKS
    // src/manifold.h (internal)
    private struct b3SeparatingAxis
    {
        public b3Vec3 normal;
        public float separation;
        public int indexA;
        public int indexB;
        public b3SeparatingFeature type;
    }

    private struct b3AxisQuery
    {
        public b3SeparatingAxis faceA;
        public b3SeparatingAxis faceB;
        public b3SeparatingAxis edge;
        public b3SeparatingFeature separatedFeature;
    }

#if __IOS__
    private const string LibName = "@rpath/box3d.framework/box3d";
#else
    private const string LibName = "box3d";
#endif

    [DllImport( LibName, EntryPoint = "b3ComputeSeparatingAxis", CallingConvention = CallingConvention.Cdecl )]
    private static extern b3AxisQuery b3ComputeSeparatingAxis( b3HullData* hullA, b3HullData* hullB, b3Transform xfB, byte earlyReturn );

    [DllImport( LibName, EntryPoint = "b3GetSIMDWidth", CallingConvention = CallingConvention.Cdecl )]
    private static extern int b3GetSIMDWidth();

    [DllImport( LibName, EntryPoint = "b3SetSIMDWidth", CallingConvention = CallingConvention.Cdecl )]
    private static extern void b3SetSIMDWidth( int width );

    // src/manifold.h static inline
    private static b3SeparatingAxis b3GetBestAxis( b3AxisQuery* query )
    {
        if ( query->faceA.separation > query->faceB.separation )
        {
            if ( query->edge.separation > query->faceA.separation )
            {
                return query->edge;
            }

            return query->faceA;
        }

        if ( query->edge.separation > query->faceB.separation )
        {
            return query->edge;
        }

        return query->faceB;
    }
#endif

    public static string GetSatHullName( SatHullType type )
    {
        switch ( type )
        {
            case SatHullType.satHull_complex:
                return "complex";
            case SatHullType.satHull_rock:
                return "rock";
            case SatHullType.satHull_cylinder:
                return "cylinder";
            default:
                return "unknown";
        }
    }

    private static b3HullData* CreateSatHull( SatHullType type )
    {
        switch ( type )
        {
            case SatHullType.satHull_complex:
                return b3CreateComplexHull( 0.5f );
            case SatHullType.satHull_rock:
                return b3CreateRock( 0.5f );
            case SatHullType.satHull_cylinder:
                return b3CreateCylinder( 1.0f, 0.1f, -0.5f, 32 );
            default:
                B3_ASSERT( false );
                return null;
        }
    }

    private static float GetBoundingRadius( b3HullData* hull )
    {
        b3Vec3 center = b3AABB_Center( hull->aabb );
        b3Vec3 extents = b3AABB_Extents( hull->aabb );
        return b3Length( center ) + b3Length( extents );
    }

    private static b3ShapeProxy MakeProxy( b3HullData* hull )
    {
        b3ShapeProxy proxy;
        proxy.points = b3GetHullPoints( hull );
        proxy.count = hull->vertexCount;
        proxy.radius = 0.0f;
        return proxy;
    }

    public static SatBenchmarkData* CreateSatBenchmark( SatHullType typeA, SatHullType typeB )
    {
        SatBenchmarkData* data = (SatBenchmarkData*)NativeMemory.AllocZeroed( 1, (nuint)sizeof( SatBenchmarkData ) );
        data->hullA = CreateSatHull( typeA );
        data->hullB = CreateSatHull( typeB );
        data->innerRadiusA = data->hullA->innerRadius;
        data->innerRadiusB = data->hullB->innerRadius;

        b3HullData* hullA = data->hullA;
        b3HullData* hullB = data->hullB;

        b3DistanceInput input = default;
        input.proxyA = MakeProxy( hullA );
        input.proxyB = MakeProxy( hullB );
        input.useRadii = false;

        float target = 0.5f * B3_SPECULATIVE_DISTANCE;
        float tolerance = 0.01f * target;
        float reach = GetBoundingRadius( hullA ) + GetBoundingRadius( hullB ) + 0.5f;

        data->targetDistance = target;
        data->maxPlacementError = 0.0f;

        uint savedSeed = g_randomSeed;
        g_randomSeed = 1234;

        for ( int i = 0; i < SAT_PAIR_COUNT; ++i )
        {
            b3Quat q = RandomQuat();
            b3Vec3 direction = b3RotateVector( RandomQuat(), b3Vec3_axisX );
            b3Transform transform = T( b3MulSV( reach, direction ), q );

            // Newton iteration, the gradient of distance with respect to the position of B is the
            // normal. Distance is 1-Lipschitz so each step lands at or above the target and never overlaps.
            b3SimplexCache cache = default;
            float error = 0.0f;
            for ( int iteration = 0; iteration < 20; ++iteration )
            {
                input.transform = transform;
                b3DistanceOutput output = b3ShapeDistance( in input, &cache, null, 0 );
                error = output.distance - target;
                if ( b3AbsFloat( error ) < tolerance )
                {
                    break;
                }

                transform.p = b3MulSub( transform.p, error, output.normal );
            }

            data->transforms[i] = transform;
            data->caches[i] = cache;
            data->maxPlacementError = b3MaxFloat( data->maxPlacementError, b3AbsFloat( error ) );
        }

        g_randomSeed = savedSeed;

        return data;
    }

    public static void DestroySatBenchmark( SatBenchmarkData* data )
    {
        b3DestroyHull( data->hullA );
        b3DestroyHull( data->hullB );
        NativeMemory.Free( data );
    }

    // Disabling the inscribed sphere bound makes SAT evaluate every face and edge candidate
    public static void EnableSatInscribedSphere( SatBenchmarkData* data, bool flag )
    {
        // A hugely negative radius drives the SAT upper bound so high that no candidate is skipped.
        // It must stay finite or the bound becomes NaN.
        float disabledRadius = -B3_HUGE;
        data->hullA->innerRadius = flag ? data->innerRadiusA : disabledRadius;
        data->hullB->innerRadius = flag ? data->innerRadiusB : disabledRadius;
    }

    public static SatBenchmarkResult RunSatBenchmark( SatBenchmarkData* data, int repeatCount, bool warmStartDistance )
    {
        b3HullData* hullA = data->hullA;
        b3HullData* hullB = data->hullB;

        b3DistanceInput input = default;
        input.proxyA = MakeProxy( hullA );
        input.proxyB = MakeProxy( hullB );
        input.useRadii = false;

        float distanceSum = 0.0f;
        int iterationSum = 0;

        ulong ticks = b3GetTicks();

        for ( int repeat = 0; repeat < repeatCount; ++repeat )
        {
            for ( int i = 0; i < SAT_PAIR_COUNT; ++i )
            {
                input.transform = data->transforms[i];
                b3SimplexCache cache = warmStartDistance ? data->caches[i] : default;
                b3DistanceOutput output = b3ShapeDistance( in input, &cache, null, 0 );
                distanceSum += output.distance;
                iterationSum += output.iterations;
            }
        }

        float distanceMs = b3GetMillisecondsAndReset( ref ticks );

        float separationSum = 0.0f;
        int earlyReturnCount = 0;

#if BOX3D_INTERNAL_BENCHMARKS
        for ( int repeat = 0; repeat < repeatCount; ++repeat )
        {
            for ( int i = 0; i < SAT_PAIR_COUNT; ++i )
            {
                // Early return enabled to match the manifold path. The placement keeps it from firing.
                b3AxisQuery query = b3ComputeSeparatingAxis( hullA, hullB, data->transforms[i], 1 );
                b3SeparatingAxis axis = b3GetBestAxis( &query );
                separationSum += axis.separation;
                earlyReturnCount += query.separatedFeature != b3_invalidAxis ? 1 : 0;
            }
        }
#endif

        float satMs = b3GetMilliseconds( ticks );

        int queryCount = repeatCount * SAT_PAIR_COUNT;
        SatBenchmarkResult result;
        result.distanceMs = distanceMs;
        result.satMs = satMs;
        result.queryCount = queryCount;
        result.averageDistance = distanceSum / queryCount;
        result.averageSeparation = separationSum / queryCount;
        result.averageIterations = (float)iterationSum / queryCount;
        result.earlyReturnCount = earlyReturnCount;
        return result;
    }

    public static void SetSimdWidth( int width )
    {
#if BOX3D_INTERNAL_BENCHMARKS
        b3SetSIMDWidth( width );
#endif
    }

    // 0 when the box3d library does not export b3GetSIMDWidth
    public static int GetSimdWidth()
    {
#if BOX3D_INTERNAL_BENCHMARKS
        return b3GetSIMDWidth();
#else
        return 0;
#endif
    }
}
