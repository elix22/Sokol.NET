// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/utils.h + utils.c (Box3D samples): the deterministic xorshift random helpers.
// Named SampleUtils because Sokol.Utils already exists.

namespace Box3DSamples;

public static class SampleUtils
{
    public const int RAND_LIMIT = 32767;
    public const uint RAND_SEED = 12345;

    public static uint g_randomSeed = RAND_SEED;

    public static int GetNumberOfCores() => Environment.ProcessorCount;

    public static int RandomInt()
    {
        uint x = g_randomSeed;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        g_randomSeed = x;
        return (int)(x % (RAND_LIMIT + 1));
    }

    // Returns float like the C (lo + int), keeps the same rounding.
    public static float RandomIntRange(int lo, int hi) => lo + RandomInt() % (hi - lo + 1);

    public static float RandomFloat()
    {
        float r = (float)(RandomInt() & RAND_LIMIT);
        r /= RAND_LIMIT;
        r = 2.0f * r - 1.0f;
        return r;
    }

    public static float RandomFloatRange(float lo, float hi)
    {
        float r = (float)(RandomInt() & RAND_LIMIT);
        r /= RAND_LIMIT;
        r = (hi - lo) * r + lo;
        return r;
    }

    public static b3Vec3 RandomVec3(b3Vec3 lo, b3Vec3 hi)
    {
        b3Vec3 v;
        v.x = RandomFloatRange(lo.x, hi.x);
        v.y = RandomFloatRange(lo.y, hi.y);
        v.z = RandomFloatRange(lo.z, hi.z);
        return v;
    }

    public static b3Pos RandomPos(b3Vec3 lo, b3Vec3 hi)
    {
        b3Pos v;
        v.x = RandomFloatRange(lo.x, hi.x);
        v.y = RandomFloatRange(lo.y, hi.y);
        v.z = RandomFloatRange(lo.z, hi.z);
        return v;
    }

    public static b3Vec3 RandomVec3Uniform(float lo, float hi)
    {
        b3Vec3 v;
        v.x = RandomFloatRange(lo, hi);
        v.y = RandomFloatRange(lo, hi);
        v.z = RandomFloatRange(lo, hi);
        return v;
    }

    public static b3Vec3 RandomUnitVector()
    {
        float u1 = RandomFloatRange(0.0f, 1.0f);
        float u2 = RandomFloatRange(0.0f, 2.0f * B3_PI);
        float u3 = RandomFloatRange(0.0f, 2.0f * B3_PI);
        float sqrt1MinusU1 = MathF.Sqrt(1.0f - u1);
        float sqrtU1 = MathF.Sqrt(u1);
        b3CosSin cs2 = b3ComputeCosSin(u2);
        b3CosSin cs3 = b3ComputeCosSin(u3);
        b3Vec3 v;
        v.x = sqrt1MinusU1 * cs2.sine;
        v.y = sqrt1MinusU1 * cs2.cosine;
        v.z = sqrtU1 * cs3.sine;
        return v;
    }

    public static b3Quat RandomQuat()
    {
        float u1 = RandomFloatRange(0.0f, 1.0f);
        float u2 = RandomFloatRange(0.0f, 2.0f * B3_PI);
        float u3 = RandomFloatRange(0.0f, 2.0f * B3_PI);
        float sqrt1MinusU1 = MathF.Sqrt(1.0f - u1);
        float sqrtU1 = MathF.Sqrt(u1);
        b3CosSin cs2 = b3ComputeCosSin(u2);
        b3CosSin cs3 = b3ComputeCosSin(u3);
        b3Quat q;
        q.v.x = sqrt1MinusU1 * cs2.sine;
        q.v.y = sqrt1MinusU1 * cs2.cosine;
        q.v.z = sqrtU1 * cs3.sine;
        q.s = sqrtU1 * cs3.cosine;
        return q;
    }
}
