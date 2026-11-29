// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/arena.h + arena.c.
// The module class is ArenaApi, not Arena: the struct already owns that name.

using System.Diagnostics;

namespace Box3DSamples;

public unsafe struct Arena
{
    public byte* @base; // owned heap allocation, capacity bytes (C field `base`, a C# keyword)
    public nuint capacity;
    public nuint used;
}

public static unsafe partial class ArenaApi
{
    // Returns 0 on success, -1 on allocation failure. capacity must be > 0.
    public static int ArenaInit(ref Arena a, nuint capacity)
    {
        Debug.Assert(capacity > 0);
        a.@base = (byte*)NativeMemory.Alloc(capacity);
        if (a.@base == null)
        {
            a.capacity = 0;
            a.used = 0;
            return -1;
        }
        a.capacity = capacity;
        a.used = 0;
        return 0;
    }

    // Free backing storage. Safe on a zero-initialized arena.
    public static void ArenaShutdown(ref Arena a)
    {
        NativeMemory.Free(a.@base);
        a.@base = null;
        a.capacity = 0;
        a.used = 0;
    }

    // Bump-allocate `size` bytes with `align` alignment (must be power-of-two).
    // Returns null if the request would overflow the arena.
    public static void* ArenaAlloc(ref Arena a, nuint size, nuint align)
    {
        Debug.Assert(align > 0 && (align & (align - 1)) == 0); // power of two
        // Align the absolute address, malloc's base is only guaranteed to be
        // alignof(max_align_t)-aligned (16 on x64 MSVC), so aligning the offset
        // alone breaks for align > 16.
        nuint mask = align - 1;
        nuint cur = (nuint)a.@base + a.used;
        nuint aligned = (cur + mask) & ~mask;
        nuint alignedUsed = aligned - (nuint)a.@base;
        if (alignedUsed > a.capacity || size > a.capacity - alignedUsed)
        {
            SLog.Error(CFormat.Format("[arena/error] out of space: used=%zu cap=%zu req=%zu align=%zu", (ulong)a.used,
                (ulong)a.capacity, (ulong)size, (ulong)align), "box3d");
            return null;
        }
        a.used = alignedUsed + size;
        return (void*)aligned;
    }

    // Reset to empty without freeing backing storage.
    public static void ArenaReset(ref Arena a)
    {
        a.used = 0;
    }
}
