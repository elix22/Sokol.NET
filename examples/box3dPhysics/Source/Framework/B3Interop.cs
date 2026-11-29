// SPDX-License-Identifier: MIT
// Interop helpers for the few Box3D bindings that take a raw pointer to a struct holding a marshalled string.
// b3ShapeDef has `name` as a C# string on desktop/mobile (non-blittable), so `&shapeDef` would hand Box3D a bad
// pointer. These overloads copy the def into native memory with the string marshalled, call, and free.

namespace Box3DSamples;

public static unsafe class B3Interop
{
    /// <summary>b3CreateBakedCompoundShape(bodyId, &amp;shapeDef, compound) with a correctly marshalled def.</summary>
    public static b3ShapeId b3CreateBakedCompoundShape(b3BodyId bodyId, in b3ShapeDef def, in b3CompoundData compound)
    {
#if WEB
        // on the web build b3ShapeDef is blittable (the name is an IntPtr)
        fixed (b3ShapeDef* p = &def) return Sokol.Box3D.b3CreateBakedCompoundShape(bodyId, p, compound);
#else
        int size = Marshal.SizeOf<b3ShapeDef>();
        IntPtr native = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(def, native, false);
            b3ShapeId id = Sokol.Box3D.b3CreateBakedCompoundShape(bodyId, (b3ShapeDef*)native, compound);
            Marshal.DestroyStructure<b3ShapeDef>(native);
            return id;
        }
        finally
        {
            Marshal.FreeHGlobal(native);
        }
#endif
    }
}
