// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/shadow.h + shadow.c.
//
// Cascaded-shadow-map infrastructure.
//
// One depth array texture (D32F) holds all cascades, each cascade gets its
// own depth-only view used as the depth attachment for that cascade's
// shadow pass. A single comparison sampler (LESS_EQUAL with linear PCF)
// is shared by every lit shader that reads from the array.
//
// Light-space matrices and split distances are computed by FitShadows
// each frame from the camera frustum and the sun direction.
//
// Coordinate convention inside shadow space:
// - Standard Z (not reverse-Z): 0 at near, 1 at far. The shadow pass
// clears depth to 1.0, fragments closer to the light overwrite with
// smaller values, the sampler compares LESS_EQUAL to determine "this
// fragment is the closest one, so lit".
// - Right-handed orthographic projection, 0..1 clip-Z.

using static Sokol.SG.sg_image_type;
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_wrap;
using static Sokol.SG.sg_border_color;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_store_action;

namespace Box3DSamples;

public static unsafe partial class Shadow
{
    // Must match SHADOW_CASCADE_COUNT in shaders/common/shadow_cascade.glsl,
    // which the renderer static asserts against the generated uniform layout.
    // Four is the ceiling: per-cascade values ride in vec4 lanes and a fifth
    // would need a second vec4 for each of them.
    //
    // More cascades cannot sharpen the last one. It always has to reach the far
    // split, so its texel is pinned near 2 * k * far / resolution with k set by
    // the field of view. What they buy is a finer near cascade and a smaller
    // step at each boundary, both at the cost of another shadow pass.
    public const int SHADOW_CASCADE_COUNT = 4;
#if __IOS__ || __ANDROID__ || WEB
    // 4096^2 x 4 cascades of D32F is ~256 MB: too much for a phone. 2048^2 keeps the cascades sharp enough at phone size.
    public const int SHADOW_RESOLUTION = 2048;
#else
    public const int SHADOW_RESOLUTION = 4096;
#endif

    // Default cascade split range, view-space distance from the camera. Scenes
    // smaller than the far end keep the default range, larger ones widen it.
    //
    // The near end sits nowhere near the camera near plane on purpose. It says
    // where the split distribution starts, not where shadows start: the first
    // cascade's bounding sphere reaches back past the eye whatever this is, so
    // close content is covered either way.
    public const float SHADOW_SPLIT_NEAR = 10.0f;
    public const float SHADOW_SPLIT_FAR = 50.0f;

    // Ceiling on that widening. The last cascade always has to reach the far
    // split, so its texel size is set by this number alone. Letting a scene push
    // it out coarsens the far cascade until its shadows read as blocks.
    public const float SHADOW_SPLIT_FAR_MAX = 80.0f;

    // Cascade fitting parameters. The split range defaults are *view-space*
    // distances from the camera (positive).
    //
    // PSSM_LAMBDA blends the uniform split scheme (each cascade covers an
    // equal slice of view-space distance) and the logarithmic scheme (each
    // cascade covers an equal multiplicative range). 0 = pure uniform,
    // 1 = pure log, 0.5 is the standard sweet spot.
    //
    // CASTER_MARGIN_M expands the orthographic light frustum's near edge
    // toward the sun so casters above the camera frustum slice still cast
    // onto receivers inside the slice.
    // DEPTH_BIAS_TEXELS is what remains of the comparison bias once the lit
    // shaders offset the lookup along the surface normal. It only has to
    // cover depth quantization, so it is measured in texels of the cascade
    // that owns it rather than in a fixed world size.
    private const float PSSM_LAMBDA = 0.5f;
    private const float CASTER_MARGIN_M = 50.0f;
    private const float DEPTH_BIAS_TEXELS = 0.5f;

    private sealed class ShadowState
    {
        public b3Vec3 sunDir;                                                   // world-space dir TO sun, normalized
        public float splitNear;                                                 // PSSM split range near (positive view-Z)
        public float splitFar;                                                  // PSSM split range far (positive view-Z)
        public float splitLambda;                                               // uniform/log blend for the split scheme
        public sg_image depthArray;                                             // D32F, cascade layers
        public readonly sg_view[] cascadeAttachmentViews = new sg_view[SHADOW_CASCADE_COUNT]; // depth-stencil view per cascade
        public sg_view sampleView;                                              // full-array texture-sample view
        public sg_sampler sampler;                                              // comparison sampler (LESS_EQUAL, linear PCF)
        public readonly Mat4[] cascadeMatrices = new Mat4[SHADOW_CASCADE_COUNT];   // light-space view-proj per cascade
        public readonly float[] cascadeFarViewZ = new float[SHADOW_CASCADE_COUNT];   // far end (positive view-Z) per cascade
        public readonly float[] cascadeTexelWorld = new float[SHADOW_CASCADE_COUNT]; // one shadow texel in world length units
        public readonly float[] cascadeDepthBias = new float[SHADOW_CASCADE_COUNT];  // residual bias in shadow clip-Z units
        public bool inPass;                                                     // safety against unbalanced begin/end
    }

    private static readonly ShadowState s_shadow = new ShadowState();

    // PSSM split scheme: blend uniform and logarithmic. Returns the *positive*
    // view-space distance at the boundary of cascade `i` (i in [0..N], where
    // split[0] = near and split[N] = far).
    private static float ComputeSplitDistance( int i, int cascadeCount, float nearZ, float farZ )
    {
        float fi = (float)i / (float)cascadeCount;
        float u = nearZ + ( farZ - nearZ ) * fi;
        float l = nearZ * MathF.Pow( farZ / nearZ, fi );
        float lambda = s_shadow.splitLambda;
        return lambda * l + ( 1.0f - lambda ) * u;
    }

    // MakePerspectiveAndInverse puts proj[1][1] = 1/tan(fovY/2) and
    // proj[0][0] = proj[1][1] / aspect. The analytic inverse stores both
    // quantities directly, so callers holding either matrix can recover the
    // frustum shape.
    private static void PerspectiveShape( in Mat4 proj, out float tanHalfFovY, out float aspect )
    {
        tanHalfFovY = ( proj.cy.y != 0.0f ) ? ( 1.0f / proj.cy.y ) : 1.0f;
        aspect = ( proj.cx.x != 0.0f ) ? ( proj.cy.y / proj.cx.x ) : 1.0f;
    }

    private static void PerspectiveShapeFromInverse( in Mat4 projInv, out float tanHalfFovY, out float aspect )
    {
        tanHalfFovY = projInv.cy.y;
        aspect = ( projInv.cy.y != 0.0f ) ? ( projInv.cx.x / projInv.cy.y ) : 1.0f;
    }

    // Fill cornersOut with the 8 world-space corners of the camera frustum
    // slice between view-space distances nearZ and farZ (both positive, the
    // camera looks down its own -Z axis in view space).
    //
    // Camera basis comes straight from `viewInv` (the camera's world matrix
    // produced by mat4ViewAndInverse): column 0 is right, column 1 is up,
    // column 2 is back (i.e., -forward), column 3 is eye, no inversion.
    private static void FrustumSliceCornersWorld( in Mat4 viewInv, float tanHalfFovY, float aspect, float nearZ, float farZ,
                                                  b3Vec3* cornersOut )
    {
        b3Vec3 eye = V3( viewInv.cw.x, viewInv.cw.y, viewInv.cw.z );
        b3Vec3 right = V3( viewInv.cx.x, viewInv.cx.y, viewInv.cx.z );
        b3Vec3 up = V3( viewInv.cy.x, viewInv.cy.y, viewInv.cy.z );
        b3Vec3 forward = V3( -viewInv.cz.x, -viewInv.cz.y, -viewInv.cz.z );

        for ( int s = 0; s < 2; ++s )
        {
            float d = s == 0 ? nearZ : farZ;
            float h = d * tanHalfFovY;
            float w = h * aspect;
            b3Vec3 center = b3MulAdd( eye, d, forward );
            for ( int j = 0; j < 4; ++j )
            {
                float sx = ( j & 1 ) != 0 ? +w : -w;
                float sy = ( j & 2 ) != 0 ? +h : -h;
                b3Vec3 c = b3MulAdd( center, sx, right );
                c = b3MulAdd( c, sy, up );
                cornersOut[s * 4 + j] = c;
            }
        }
    }

    // Bound a frustum slice by a world-space sphere: centroid of the 8
    // corners, plus the max distance from it to any of them. The sphere is
    // rotation-invariant. Rotating the camera around its eye doesn't change
    // the radius, which is the key property that lets the texel-snap
    // stabilization avoid swimming edges.
    private static void SliceBoundingSphere( in Mat4 viewInv, float tanHalfFovY, float aspect, float nearZ, float farZ,
                                             out b3Vec3 centerOut, out float radiusOut )
    {
        b3Vec3* corners = stackalloc b3Vec3[8];
        FrustumSliceCornersWorld( viewInv, tanHalfFovY, aspect, nearZ, farZ, corners );

        b3Vec3 center = b3Vec3_zero;
        for ( int i = 0; i < 8; ++i )
        {
            center = b3Add( center, corners[i] );
        }
        center = b3MulSV( 1.0f / 8.0f, center );

        float radius = 0.0f;
        for ( int i = 0; i < 8; ++i )
        {
            b3Vec3 d = b3Sub( corners[i], center );
            float r = MathF.Sqrt( d.x * d.x + d.y * d.y + d.z * d.z );
            if ( r > radius )
            {
                radius = r;
            }
        }
        if ( radius < 0.01f )
        {
            radius = 0.01f;
        }

        centerOut = center;
        radiusOut = radius;
    }

    // Fit one cascade's light-space view-projection matrix to the camera
    // frustum slice [nearZ, farZ] for the configured sun direction.
    //
    // Light view: orthonormal frame whose -Z axis points toward the sun.
    // Light proj: orthographic, sized to enclose the sphere. The near plane
    // is pushed back along +sun by CASTER_MARGIN_M so casters between the
    // slice and the sun are not clipped.
    //
    // Texel-snap: quantize the sphere center onto a world-anchored lattice
    // aligned with the light's own axes, one texel of world per step, then
    // build the light matrices around the snapped center. Camera motion now
    // slides the cascade in whole texels, so shadow edges step instead of
    // crawling.
    //
    // It has to happen here, on the center, and not by projecting the center
    // through the finished lightVP: the center is the look-at target, so it
    // lands on clip (0, 0) by construction and rounding it is a no-op.
    private static Mat4 FitCascade( in Mat4 viewInv, float tanHalfFovY, float aspect, b3Vec3 dirToSun, float nearZ, float farZ,
                                    out float radiusOut )
    {
        SliceBoundingSphere( viewInv, tanHalfFovY, aspect, nearZ, farZ, out b3Vec3 center, out float radius );

        // Avoid a degenerate up vector when the sun is straight up/down.
        b3Vec3 up = b3Vec3_axisY;
        if ( MathF.Abs( dirToSun.y ) > 0.999f )
        {
            up = b3Vec3_axisZ;
        }

        // Light axes, matching the basis MakeLookAt derives below. The eye sits
        // along +sun from the target, so the light looks along -sun. These
        // depend only on the sun and the up choice, never on the camera, which
        // is what makes the lattice hold still.
        b3Vec3 forward = V3( -dirToSun.x, -dirToSun.y, -dirToSun.z );
        b3Vec3 lightRight = b3Normalize( b3Cross( forward, up ) );
        b3Vec3 lightUp = b3Cross( lightRight, forward );

        // Radius is fixed for a given split, field of view and aspect, so the
        // lattice step is fixed too and the same world points keep landing on
        // the same texels frame to frame.
        float texelWorld = 2.0f * radius / (float)SHADOW_RESOLUTION;

        // Geometry reaches the GPU shifted against the draw origin, which
        // tracks the camera, so the eye sits at this frame's origin and the
        // frame slides whenever the camera does. Anchoring the lattice here
        // would drag it along and quantize against a moving reference, which
        // is the crawl the snap exists to remove. Fold the draw origin back in
        // and snap the absolute coordinate, in double so the fractional part
        // within a texel survives far from the origin.
        b3Pos drawOrigin = GetDrawOrigin();
        double ox = (double)lightRight.x * (double)drawOrigin.x + (double)lightRight.y * (double)drawOrigin.y +
                    (double)lightRight.z * (double)drawOrigin.z;
        double oy = (double)lightUp.x * (double)drawOrigin.x + (double)lightUp.y * (double)drawOrigin.y +
                    (double)lightUp.z * (double)drawOrigin.z;

        double step = (double)texelWorld;
        double ax = ox + (double)b3Dot( lightRight, center );
        double ay = oy + (double)b3Dot( lightUp, center );
        // C round() is half away from zero, C# Math.Round defaults to half to even.
        center = b3MulAdd( center, (float)( Math.Round( ax / step, MidpointRounding.AwayFromZero ) * step - ax ), lightRight );
        center = b3MulAdd( center, (float)( Math.Round( ay / step, MidpointRounding.AwayFromZero ) * step - ay ), lightUp );

        // Place the light eye behind the sphere along +sun. Far clip extends
        // past the sphere's back face. Near clip pulls forward by
        // CASTER_MARGIN_M to admit casters above the slice.
        b3Vec3 eyeWorld = b3MulAdd( center, radius + CASTER_MARGIN_M, dirToSun );
        Mat4 lightView = MakeLookAt( eyeWorld, center, up );
        Mat4 lightProj = MakeOrthographic( -radius, radius, -radius, radius, 0.0f, 2.0f * radius + CASTER_MARGIN_M );

        radiusOut = radius;
        return MulMM4( lightProj, lightView );
    }

    public static void InitShadows()
    {
        s_shadow.sunDir = b3Normalize( V3( 0.5f, 0.8f, 0.4f ) );
        s_shadow.splitNear = SHADOW_SPLIT_NEAR;
        s_shadow.splitFar = SHADOW_SPLIT_FAR;
        s_shadow.splitLambda = PSSM_LAMBDA;

        // The lit shaders divide by the texel size to scale the filter against
        // cascade zero, so leaving these zero until the first FitShadows would
        // render a frame of NaN. This is what a unit cascade radius works out to,
        // which makes every ratio one.
        for ( int i = 0; i < SHADOW_CASCADE_COUNT; ++i )
        {
            s_shadow.cascadeTexelWorld[i] = 2.0f / (float)SHADOW_RESOLUTION;
        }

        sg_image_desc desc = default;
        desc.type = SG_IMAGETYPE_ARRAY;
        desc.usage.depth_stencil_attachment = true;
        desc.width = SHADOW_RESOLUTION;
        desc.height = SHADOW_RESOLUTION;
        desc.num_slices = SHADOW_CASCADE_COUNT;
        desc.pixel_format = SG_PIXELFORMAT_DEPTH;
        desc.sample_count = 1;
        desc.label = "shadow_depth_array";
        s_shadow.depthArray = sg_make_image( desc );

        // Per-cascade depth attachment view (slice = cascade index).
        for ( int i = 0; i < SHADOW_CASCADE_COUNT; ++i )
        {
            sg_view_desc vdesc = default;
            vdesc.depth_stencil_attachment.image = s_shadow.depthArray;
            vdesc.depth_stencil_attachment.slice = i;
            vdesc.label = "shadow_cascade_attachment";
            s_shadow.cascadeAttachmentViews[i] = sg_make_view( vdesc );
        }

        // Whole-array texture sample view: layer index becomes the .z arg in
        // the shader's sampler2DArrayShadow lookup. Explicitly range over all
        // cascade slices so the view binds the full array
        // (careful: sokol's "count = 0 means all remaining" default).
        sg_view_desc svdesc = default;
        svdesc.texture.image = s_shadow.depthArray;
        svdesc.texture.slices._base = 0;
        svdesc.texture.slices.count = SHADOW_CASCADE_COUNT;
        svdesc.label = "shadow_sample_view";
        s_shadow.sampleView = sg_make_view( svdesc );

        // Comparison sampler: LESS_EQUAL means the test returns 1.0 (lit) when
        // the receiver's reference depth is <= the stored depth, i.e., the
        // receiver is the closest surface to the light. Linear PCF: each
        // texture call returns a 2x2 weighted compare-result mix.
        //
        // White border means taps past a cascade edge compare against the far
        // plane and come back lit, which dissolves the boundary across the
        // filter kernel. That is what lets the lit shaders drop their hard
        // bounds test. Clamping to edge instead would smear the border texel
        // outward and streak shadows across everything past the cascade.
        sg_sampler_desc sdesc = default;
        sdesc.min_filter = SG_FILTER_LINEAR;
        sdesc.mag_filter = SG_FILTER_LINEAR;
        sdesc.mipmap_filter = SG_FILTER_NEAREST;
        sdesc.wrap_u = SG_WRAP_CLAMP_TO_BORDER;
        sdesc.wrap_v = SG_WRAP_CLAMP_TO_BORDER;
        sdesc.wrap_w = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.border_color = SG_BORDERCOLOR_OPAQUE_WHITE;
        sdesc.compare = SG_COMPAREFUNC_LESS_EQUAL;
        sdesc.label = "shadow_compare_sampler";
        s_shadow.sampler = sg_make_sampler( sdesc );

        s_shadow.inPass = false;
    }

    public static void ShutdownShadows()
    {
        sg_destroy_sampler( s_shadow.sampler );
        sg_destroy_view( s_shadow.sampleView );
        for ( int i = 0; i < SHADOW_CASCADE_COUNT; ++i )
        {
            sg_destroy_view( s_shadow.cascadeAttachmentViews[i] );
        }
        sg_destroy_image( s_shadow.depthArray );
    }

    // Override the view-space distance range PSSM splits over. Defaults to
    // (SHADOW_SPLIT_NEAR, SHADOW_SPLIT_FAR). Pass (0, 0) to restore defaults.
    public static void SetShadowSplits( float nearViewZ, float farViewZ )
    {
        if ( nearViewZ <= 0.0f || farViewZ <= nearViewZ )
        {
            // Restore defaults on (0, 0) or any nonsense input.
            nearViewZ = SHADOW_SPLIT_NEAR;
            farViewZ = SHADOW_SPLIT_FAR;
        }

        s_shadow.splitNear = nearViewZ;
        s_shadow.splitFar = farViewZ;
    }

    // Fit the cascade far split to a scene of this view-space depth, keeping the current near.
    public static void SetShadowSplitFar( float farViewZ )
    {
        SetShadowSplits( s_shadow.splitNear, farViewZ );
    }

    public static float GetShadowSplitNear()
    {
        return s_shadow.splitNear;
    }

    public static float GetShadowSplitFar()
    {
        return s_shadow.splitFar;
    }

    // Blend between the two PSSM split schemes. 0 puts every boundary at an
    // equal slice of distance, 1 at an equal multiplicative step.
    public static void SetShadowSplitLambda( float lambda )
    {
        s_shadow.splitLambda = b3ClampFloat( lambda, 0.0f, 1.0f );
    }

    public static float GetShadowSplitLambda()
    {
        return s_shadow.splitLambda;
    }

    // Set the world-space direction TO the sun
    public static void SetShadowSunDir( b3Vec3 dirToSun )
    {
        float lenSq = dirToSun.x * dirToSun.x + dirToSun.y * dirToSun.y + dirToSun.z * dirToSun.z;
        if ( lenSq > 0.0f )
        {
            s_shadow.sunDir = b3Normalize( dirToSun );
        }
    }

    // Recompute per-cascade light-space matrices and split distances for the
    // camera frustum described by viewInv + proj. viewInv supplies eye + basis
    // directly, proj supplies fovY + aspect via proj[1][1] / proj[0][0].
    public static void FitShadows( in Mat4 viewInv, in Mat4 proj )
    {
        // PSSM splits across [splitNear, splitFar]. split[0] = near,
        // split[N] = far. Cascade i covers (split[i], split[i+1]].
        float* splits = stackalloc float[SHADOW_CASCADE_COUNT + 1];
        for ( int i = 0; i <= SHADOW_CASCADE_COUNT; ++i )
        {
            splits[i] = ComputeSplitDistance( i, SHADOW_CASCADE_COUNT, s_shadow.splitNear, s_shadow.splitFar );
        }

        PerspectiveShape( proj, out float tanHalfFovY, out float aspect );

        for ( int i = 0; i < SHADOW_CASCADE_COUNT; ++i )
        {
            s_shadow.cascadeMatrices[i] =
                FitCascade( viewInv, tanHalfFovY, aspect, s_shadow.sunDir, splits[i], splits[i + 1], out float radius );
            s_shadow.cascadeFarViewZ[i] = splits[i + 1];

            // The ortho half-extent is the sphere radius, so the map covers
            // 2 * radius of world across its resolution.
            float texelWorld = 2.0f * radius / (float)SHADOW_RESOLUTION;
            s_shadow.cascadeTexelWorld[i] = texelWorld;

            // Shadow clip-Z spans the whole orthographic depth range, and the
            // caster margin inflates that range without covering any more
            // receiver. Sizing the bias in world units here decouples it, so
            // the margin costs caster headroom and nothing else.
            float depthRange = 2.0f * radius + CASTER_MARGIN_M;
            s_shadow.cascadeDepthBias[i] = ( DEPTH_BIAS_TEXELS * texelWorld ) / depthRange;
        }
    }

    // World-space AABB enclosing every shape that can cast into the cascades:
    // each slice's bounding sphere swept toward the sun by the caster margin.
    // It reaches well outside the camera frustum, which is the point. A host
    // culling its draw submission to the visible volume drops casters that
    // belong in the shadow map, and their shadows vanish.
    //
    // Derived from the camera alone, so it can be queried before FitShadows
    // runs for the frame. Bounds come back in the same frame viewInv maps into,
    // so a caller working against a shifted draw origin must offset them.
    public static void GetShadowCasterBounds( in Mat4 viewInv, in Mat4 projInv, out b3Vec3 loOut, out b3Vec3 hiOut )
    {
        PerspectiveShapeFromInverse( projInv, out float tanHalfFovY, out float aspect );

        b3Vec3 lo = V3( FLT_MAX, FLT_MAX, FLT_MAX );
        b3Vec3 hi = V3( -FLT_MAX, -FLT_MAX, -FLT_MAX );

        for ( int i = 0; i < SHADOW_CASCADE_COUNT; ++i )
        {
            float nearZ = ComputeSplitDistance( i, SHADOW_CASCADE_COUNT, s_shadow.splitNear, s_shadow.splitFar );
            float farZ = ComputeSplitDistance( i + 1, SHADOW_CASCADE_COUNT, s_shadow.splitNear, s_shadow.splitFar );

            SliceBoundingSphere( viewInv, tanHalfFovY, aspect, nearZ, farZ, out b3Vec3 center, out float radius );

            // A caster can only darken a receiver in this sphere if it sits
            // between the two, so sweep the sphere toward the sun rather than
            // growing it in every direction. Sweeping by the caster margin
            // lands the front face exactly on the cascade's near plane.
            b3Vec3 swept = b3MulAdd( center, CASTER_MARGIN_M, s_shadow.sunDir );

            lo.x = b3MinFloat( lo.x, b3MinFloat( center.x, swept.x ) - radius );
            lo.y = b3MinFloat( lo.y, b3MinFloat( center.y, swept.y ) - radius );
            lo.z = b3MinFloat( lo.z, b3MinFloat( center.z, swept.z ) - radius );
            hi.x = b3MaxFloat( hi.x, b3MaxFloat( center.x, swept.x ) + radius );
            hi.y = b3MaxFloat( hi.y, b3MaxFloat( center.y, swept.y ) + radius );
            hi.z = b3MaxFloat( hi.z, b3MaxFloat( center.z, swept.z ) + radius );
        }

        loOut = lo;
        hiOut = hi;
    }

    // Begin / end the depth-only render pass for a cascade. Bind this as
    // the surrounding pass before issuing caster draws into the cascade.
    public static void BeginShadowPass( int cascade )
    {
        if ( cascade < 0 || cascade >= SHADOW_CASCADE_COUNT )
        {
            SLog.Error( CFormat.Format( "cascade index out of range: %d", cascade ), "box3d" );
            return;
        }
        sg_pass pass = default;
        pass.action.depth.load_action = SG_LOADACTION_CLEAR;
        pass.action.depth.clear_value = 1.0f; // standard Z far
        pass.action.depth.store_action = SG_STOREACTION_STORE;
        pass.attachments.depth_stencil = s_shadow.cascadeAttachmentViews[cascade];
        sg_begin_pass( pass );
        s_shadow.inPass = true;
    }

    public static void EndShadowPass()
    {
        if ( !s_shadow.inPass )
        {
            return;
        }
        sg_end_pass();
        s_shadow.inPass = false;
    }

    // Light-space view-proj matrix for a cascade. Lit shaders multiply a
    // world-space position by this to get shadow-space coordinates.
    public static Mat4 GetCascadeMatrix( int cascade )
    {
        if ( cascade < 0 || cascade >= SHADOW_CASCADE_COUNT )
        {
            return MakeIdentity();
        }
        return s_shadow.cascadeMatrices[cascade];
    }

    // Far view-space Z (positive value, distance from camera) for the end
    // cascade. Lit shaders compare a fragment's view-space depth against
    // these to pick which cascade to sample.
    public static float GetCascadeFarViewZ( int cascade )
    {
        if ( cascade < 0 || cascade >= SHADOW_CASCADE_COUNT )
        {
            return 0.0f;
        }
        return s_shadow.cascadeFarViewZ[cascade];
    }

    // One shadow texel measured in world length units for a cascade. Lit
    // shaders scale the normal offset by this so every cascade biases by the
    // same visual amount regardless of how much world it covers.
    public static float GetCascadeTexelWorld( int cascade )
    {
        if ( cascade < 0 || cascade >= SHADOW_CASCADE_COUNT )
        {
            return 0.0f;
        }
        return s_shadow.cascadeTexelWorld[cascade];
    }

    // Residual comparison bias for a cascade, in shadow clip-Z units. Sized on
    // the CPU because shadow clip-Z spans the whole orthographic range, which
    // differs per cascade.
    public static float GetCascadeDepthBias( int cascade )
    {
        if ( cascade < 0 || cascade >= SHADOW_CASCADE_COUNT )
        {
            return 0.0f;
        }
        return s_shadow.cascadeDepthBias[cascade];
    }

    // Bound by lit pipelines once for sampling across all cascades. The view
    // is the depth array's full-array sampling view. Per-cascade selection
    // happens inside the shader by passing `cascade` as the layer index.
    public static sg_view GetShadowSampleView()
    {
        return s_shadow.sampleView;
    }

    public static sg_sampler GetShadowSampler()
    {
        return s_shadow.sampler;
    }

    // One-texel size in shadow UV space (1 / SHADOW_RESOLUTION). Lit shaders
    // use this to size PCF taps and the cascade-edge reject.
    public static float GetShadowTexelSize()
    {
        return 1.0f / (float)SHADOW_RESOLUTION;
    }
}
