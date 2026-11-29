// Port of ext/box3d/samples/gfx/utility.h, gfx/projection.h and gfx/draw_overlay.h.
//
// Conventions match the renderer and Box3D:
//   * Column-major storage, multiplied as M * v.
//   * Right-handed, Y-up. The renderer drives reverse-Z by passing near/far
//     swapped into the perspective builder.

using System.Runtime.InteropServices;

namespace Box3DSamples;

using Sokol;
using static Sokol.Box3D;
using static Box3DSamples.B3Math;

[StructLayout( LayoutKind.Sequential )]
public struct Vec4
{
    public float x, y, z, w;
}

// Column-major 4x4. cx / cy / cz are the basis columns and cw the
// translation column, matching b3Matrix3's cx / cy / cz naming.
[StructLayout( LayoutKind.Sequential )]
public struct Mat4
{
    public Vec4 cx, cy, cz, cw;
}

// How a line or point reacts when scene geometry sits in front of it.
public enum OverlayOcclusionMode
{
    // depth tested
    OVERLAY_OCCLUSION_HIDE = 0,

    // reduced alpha
    OVERLAY_OCCLUSION_DIM = 1,

    // screen-space dash pattern
    OVERLAY_OCCLUSION_DASHED = 2,
}

// How to interpret the `thickness` (lines) or `size` (points) argument
public enum OverlayThicknessUnit
{
    // screen-space pixels
    OVERLAY_THICKNESS_PIXELS = 0,

    // world-space meters
    OVERLAY_THICKNESS_WORLD = 1,
}

// Whether a shape draw call participates in the shadow caster pass.
public enum TransparentShadowCast
{
    // regular shadow
    TRANSPARENT_SHADOW_FULL = 0,

    // disable shadow
    TRANSPARENT_SHADOW_NONE = 1,
}

/// Unqualified enum member names as in C (`using static Box3DSamples.OverlayEnums;`).
public static class OverlayEnums
{
    public const OverlayOcclusionMode OVERLAY_OCCLUSION_HIDE = OverlayOcclusionMode.OVERLAY_OCCLUSION_HIDE;
    public const OverlayOcclusionMode OVERLAY_OCCLUSION_DIM = OverlayOcclusionMode.OVERLAY_OCCLUSION_DIM;
    public const OverlayOcclusionMode OVERLAY_OCCLUSION_DASHED = OverlayOcclusionMode.OVERLAY_OCCLUSION_DASHED;

    public const OverlayThicknessUnit OVERLAY_THICKNESS_PIXELS = OverlayThicknessUnit.OVERLAY_THICKNESS_PIXELS;
    public const OverlayThicknessUnit OVERLAY_THICKNESS_WORLD = OverlayThicknessUnit.OVERLAY_THICKNESS_WORLD;

    public const TransparentShadowCast TRANSPARENT_SHADOW_FULL = TransparentShadowCast.TRANSPARENT_SHADOW_FULL;
    public const TransparentShadowCast TRANSPARENT_SHADOW_NONE = TransparentShadowCast.TRANSPARENT_SHADOW_NONE;
}

public static class GfxUtility
{
    public static Vec4 MakeVec4( float x, float y, float z, float w )
    {
        Vec4 v;
        v.x = x;
        v.y = y;
        v.z = z;
        v.w = w;
        return v;
    }

    public static Mat4 MakeIdentity()
    {
        Mat4 m;
        m.cx = MakeVec4( 1.0f, 0.0f, 0.0f, 0.0f );
        m.cy = MakeVec4( 0.0f, 1.0f, 0.0f, 0.0f );
        m.cz = MakeVec4( 0.0f, 0.0f, 1.0f, 0.0f );
        m.cw = MakeVec4( 0.0f, 0.0f, 0.0f, 1.0f );
        return m;
    }

    // Matrix times column-vector.
    public static Vec4 MulMV4( Mat4 m, Vec4 v )
    {
        Vec4 r;
        r.x = m.cx.x * v.x + m.cy.x * v.y + m.cz.x * v.z + m.cw.x * v.w;
        r.y = m.cx.y * v.x + m.cy.y * v.y + m.cz.y * v.z + m.cw.y * v.w;
        r.z = m.cx.z * v.x + m.cy.z * v.y + m.cz.z * v.z + m.cw.z * v.w;
        r.w = m.cx.w * v.x + m.cy.w * v.y + m.cz.w * v.z + m.cw.w * v.w;
        return r;
    }

    // Matrix product: applying the result is equivalent to applying b then a.
    public static Mat4 MulMM4( Mat4 a, Mat4 b )
    {
        Mat4 r;
        r.cx = MulMV4( a, b.cx );
        r.cy = MulMV4( a, b.cy );
        r.cz = MulMV4( a, b.cz );
        r.cw = MulMV4( a, b.cw );
        return r;
    }

    public static Mat4 Transpose4( Mat4 m )
    {
        Mat4 r;
        r.cx = MakeVec4( m.cx.x, m.cy.x, m.cz.x, m.cw.x );
        r.cy = MakeVec4( m.cx.y, m.cy.y, m.cz.y, m.cw.y );
        r.cz = MakeVec4( m.cx.z, m.cy.z, m.cz.z, m.cw.z );
        r.cw = MakeVec4( m.cx.w, m.cy.w, m.cz.w, m.cw.w );
        return r;
    }

    // Right-handed perspective with a 0..1 clip-Z. The renderer drives reverse-Z by passing
    // nearPlane / farPlane swapped, which puts clip-Z = 1 at the near plane and 0 at the far.
    public static Mat4 MakePerspective( float fovY, float aspect, float nearPlane, float farPlane )
    {
        Mat4 m = default;

        float cotangent = 1.0f / MathF.Tan( fovY / 2.0f );
        m.cx.x = cotangent / aspect;
        m.cy.y = cotangent;
        m.cz.w = -1.0f;
        m.cz.z = farPlane / ( nearPlane - farPlane );
        m.cw.z = ( nearPlane * farPlane ) / ( nearPlane - farPlane );
        return m;
    }

    // Same perspective as MakePerspective, but also fills the closed-form
    // inverse from the same parameters.
    public static void MakePerspectiveAndInverse( out Mat4 outProj, out Mat4 outProjInv, float fovY, float aspect, float nearPlane,
                                                  float farPlane )
    {
        float tanHalf = MathF.Tan( fovY / 2.0f );
        float cotangent = 1.0f / tanHalf;

        // c, d are the two non-trivial slots of the forward matrix.
        float c = farPlane / ( nearPlane - farPlane );
        float d = ( nearPlane * farPlane ) / ( nearPlane - farPlane );

        Mat4 p = default;
        p.cx.x = cotangent / aspect;
        p.cy.y = cotangent;
        p.cz.z = c;
        p.cz.w = -1.0f;
        p.cw.z = d;
        outProj = p;

        Mat4 pi = default;
        pi.cx.x = aspect * tanHalf;
        pi.cy.y = tanHalf;
        pi.cz.w = 1.0f / d;
        pi.cw.z = -1.0f;
        pi.cw.w = c / d;
        outProjInv = pi;
    }

    // Right-handed orthographic projection with a 0..1 clip-Z. Used for the shadow cascade light matrices.
    public static Mat4 MakeOrthographic( float left, float right, float bottom, float top, float nearPlane, float farPlane )
    {
        Mat4 m = default;
        m.cx.x = 2.0f / ( right - left );
        m.cy.y = 2.0f / ( top - bottom );
        m.cz.z = 1.0f / ( nearPlane - farPlane );
        m.cw.w = 1.0f;
        m.cw.x = ( left + right ) / ( left - right );
        m.cw.y = ( bottom + top ) / ( bottom - top );
        m.cw.z = nearPlane / ( nearPlane - farPlane );
        return m;
    }

    // Right-handed look-at.
    public static Mat4 MakeLookAt( b3Vec3 eye, b3Vec3 center, b3Vec3 up )
    {
        b3Vec3 f = b3Normalize( b3Sub( center, eye ) );
        b3Vec3 s = b3Normalize( b3Cross( f, up ) );
        b3Vec3 u = b3Cross( s, f );

        Mat4 m;
        m.cx = MakeVec4( s.x, u.x, -f.x, 0.0f );
        m.cy = MakeVec4( s.y, u.y, -f.y, 0.0f );
        m.cz = MakeVec4( s.z, u.z, -f.z, 0.0f );
        m.cw = MakeVec4( -b3Dot( s, eye ), -b3Dot( u, eye ), b3Dot( f, eye ), 1.0f );
        return m;
    }

    // Build a view matrix and its inverse together from the camera basis. `right`,
    // `up` and `forward` are the world-space view-X / view-Y / view-Z directions:
    // forward is +view-Z (pivot -> eye), so the camera looks down -forward. The basis
    // must be orthonormal and right-handed (right = cross(up, forward)).
    public static void MakeViewAndInverse( out Mat4 outView, out Mat4 outViewInv, b3Vec3 right, b3Vec3 up, b3Vec3 forward, b3Vec3 eye )
    {
        Mat4 v;
        v.cx = MakeVec4( right.x, up.x, forward.x, 0.0f );
        v.cy = MakeVec4( right.y, up.y, forward.y, 0.0f );
        v.cz = MakeVec4( right.z, up.z, forward.z, 0.0f );
        v.cw = MakeVec4( -b3Dot( right, eye ), -b3Dot( up, eye ), -b3Dot( forward, eye ), 1.0f );
        outView = v;

        Mat4 vi;
        vi.cx = MakeVec4( right.x, right.y, right.z, 0.0f );
        vi.cy = MakeVec4( up.x, up.y, up.z, 0.0f );
        vi.cz = MakeVec4( forward.x, forward.y, forward.z, 0.0f );
        vi.cw = MakeVec4( eye.x, eye.y, eye.z, 1.0f );
        outViewInv = vi;
    }

    // Build a 4x4 model matrix from a Box3D rigid transform plus a (possibly
    // non-uniform) scale.
    public static Mat4 MakeMat4FromTransform( b3Transform t, b3Vec3 scale )
    {
        b3Matrix3 r = b3MakeMatrixFromQuat( t.q );
        Mat4 m;
        m.cx = MakeVec4( scale.x * r.cx.x, scale.x * r.cx.y, scale.x * r.cx.z, 0.0f );
        m.cy = MakeVec4( scale.y * r.cy.x, scale.y * r.cy.y, scale.y * r.cy.z, 0.0f );
        m.cz = MakeVec4( scale.z * r.cz.x, scale.z * r.cz.y, scale.z * r.cz.z, 0.0f );
        m.cw = MakeVec4( t.p.x, t.p.y, t.p.z, 1.0f );
        return m;
    }

    public static float SrgbToLinear( float c )
    {
        return c <= 0.04045f ? c / 12.92f : MathF.Pow( ( c + 0.055f ) / 1.055f, 2.4f );
    }

    public static Vec4 MakeColor( b3HexColor hexColor )
    {
        uint v = (uint)hexColor;
        float k = 1.0f / 255.0f;
        float r = (float)( ( v >> 16 ) & 0xFFu ) * k;
        float g = (float)( ( v >> 8 ) & 0xFFu ) * k;
        float b = (float)( v & 0xFFu ) * k;
        return MakeVec4( SrgbToLinear( r ), SrgbToLinear( g ), SrgbToLinear( b ), 1.0f );
    }

    public static Vec4 MakeColorAlpha( b3HexColor hexColor, float alpha )
    {
        uint v = (uint)hexColor;
        float k = 1.0f / 255.0f;
        float r = (float)( ( v >> 16 ) & 0xFFu ) * k;
        float g = (float)( ( v >> 8 ) & 0xFFu ) * k;
        float b = (float)( v & 0xFFu ) * k;
        return MakeVec4( SrgbToLinear( r ), SrgbToLinear( g ), SrgbToLinear( b ), alpha );
    }

    // Project a world-space point through `view`/`proj` for a viewport of size
    // `viewportW` x `viewportH` pixels. Writes the screen-pixel position into
    // outScreenX/outScreenY and returns true when the point is visible (in front of
    // the near plane and inside the X/Y frustum). Returns false when the point is
    // behind the camera (clip.w non-positive) or outside the frustum in either axis.
    // C leaves the outputs untouched on false; C# `out` requires a write, so they are 0 then.
    // Screen pixels: (0,0) at the top-left of the viewport, Y growing downward.
    public static bool ProjectWorldToScreen( Mat4 view, Mat4 proj, int viewportW, int viewportH, b3Vec3 worldPos, out float outScreenX,
                                             out float outScreenY )
    {
        outScreenX = 0.0f;
        outScreenY = 0.0f;

        Vec4 world = MakeVec4( worldPos.x, worldPos.y, worldPos.z, 1.0f );
        Vec4 viewP = MulMV4( view, world );
        Vec4 clip = MulMV4( proj, viewP );

        // Reverse-Z still uses a positive w for "in front of camera", w is the
        // view-space depth before the proj divide. Reject behind-camera and
        // numerically degenerate cases together.
        if ( clip.w <= 1e-6f )
        {
            return false;
        }

        float invW = 1.0f / clip.w;
        float ndcX = clip.x * invW;
        float ndcY = clip.y * invW;

        if ( ndcX < -1.0f || ndcX > 1.0f )
        {
            return false;
        }

        if ( ndcY < -1.0f || ndcY > 1.0f )
        {
            return false;
        }

        // NDC (-1..1, Y up) -> screen pixels (0..W, 0..H, Y down).
        outScreenX = ( ndcX * 0.5f + 0.5f ) * (float)viewportW;
        outScreenY = ( 1.0f - ( ndcY * 0.5f + 0.5f ) ) * (float)viewportH;

        return true;
    }
}
