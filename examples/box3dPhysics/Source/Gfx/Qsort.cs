// SPDX-FileCopyrightText: 2013, 2017 Alexey Tourbin (original C macro, MIT)
// SPDX-License-Identifier: MIT
// C# stand-in for samples/gfx/qsort.h. The C header is the svpv/qsort inline macro
// QSORT(N, LESS, SWAP) over array indices. In C# the call sites sort a contiguous array of
// structs, so this takes the array + a LESS predicate and swaps elements itself.
// Not a stub: implemented with Span<T>.Sort (introsort, unstable like the C quicksort; the
// order of equal elements may differ from the C build).
//
// C:  #define LESS(i, j) refs[i].viewZ > refs[j].viewZ ... QSORT(n, LESS, SWAP);
// C#: QSORT(refs, n, static (a, b) => a.viewZ > b.viewZ);

namespace Box3DSamples;

public static unsafe class Qsort
{
    public static void QSORT<T>(T* items, int count, Func<T, T, bool> less) where T : unmanaged
    {
        if (count > 1)
        {
            new Span<T>(items, count).Sort((a, b) => less(a, b) ? -1 : (less(b, a) ? 1 : 0));
        }
    }
}
