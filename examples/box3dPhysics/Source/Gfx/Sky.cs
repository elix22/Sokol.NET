// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/sky.h + sky.c.
//
// Procedural sky
//
// Renders a Preetham analytic daylight skybox into the main lit pass after
// all opaque shapes. Uses a fullscreen triangle drawn at the reverse-Z far
// plane (NDC z = 0) with depth test GREATER_EQUAL and depth-write off, so
// pixels covered by opaque geometry pass through unchanged and untouched
// pixels (still at the cleared depth of 0) receive the sky.
//
// The sun direction is the renderer's single source of truth, the shadow
// caster, direct lighting, and sky all consume the same world-space vector
// (set via SetSun). Below-horizon fade is computed C-side and passed in
// alongside the direction so the FS doesn't need to know the threshold.

using static Sokol.Utils;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_face_winding;
using SkySh = sky_shader_cs.Shaders;

namespace Box3DSamples;

public static unsafe partial class Sky
{
    // Below-horizon fade: the renderer feeds the FS a [0,1] weight derived from
    // the sun's elevation, smoothly stepped between BELOW_HORIZON_FADE_START
    // (~2 deg) and BELOW_HORIZON_FADE_END (~5 deg). Preetham diverges at and below
    // the horizon, so we fade to zero there rather than render garbage. Values
    // in radians via sin so we can compare against dirToSun.y directly.
    private const float BELOW_HORIZON_FADE_START_SIN = 0.0349f; // sin(2 deg)
    private const float BELOW_HORIZON_FADE_END_SIN = 0.0872f;   // sin(5 deg)

    private static class s_sky
    {
        public static sg_shader shader;
        public static sg_pipeline pipeline;
        public static bool ready;
    }

    public static void InitSky( in sg_environment env )
    {
        s_sky.shader = sg_make_shader( SkySh.sky_shader_desc( sg_query_backend() ) );

        sg_pipeline_desc pdesc = default;
        pdesc.shader = s_sky.shader;
        // No vertex attributes, the VS pulls 3 fullscreen-triangle corners from
        // gl_VertexIndex. Leaving layout.attrs zeroed tells sokol the pipeline
        // has no input bindings (D3D11 builds an empty input layout).
        // Color attachment is the HDR scene target (RGBA16F MSAA).
        pdesc.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        pdesc.depth.pixel_format = env.defaults.depth_format;
        // Reverse-Z: depth was cleared to 0 (far). Sky vertices sit at NDC z=0
        // (also far). GREATER_EQUAL passes against the cleared value on
        // untouched pixels and fails on opaque pixels (whose z > 0 means
        // they're closer than the far plane in reverse-Z).
        pdesc.depth.compare = SG_COMPAREFUNC_GREATER_EQUAL;
        pdesc.depth.write_enabled = false;
        // No back-face winding to enforce, but matching the rest of the
        // pipeline's CCW front face means the rasterizer's culling logic
        // never sees a back face on the fullscreen triangle.
        pdesc.cull_mode = SG_CULLMODE_NONE;
        pdesc.face_winding = SG_FACEWINDING_CCW;
        // Must match the scene_hdr MSAA color attachment's sample count.
        pdesc.sample_count = SCENE_SAMPLE_COUNT;
        pdesc.label = "sky_pipeline";
        s_sky.pipeline = sg_make_pipeline( pdesc );

        s_sky.ready = true;
    }

    public static void ShutdownSky()
    {
        if ( !s_sky.ready )
        {
            return;
        }
        sg_destroy_pipeline( s_sky.pipeline );
        sg_destroy_shader( s_sky.shader );
        s_sky.ready = false;
    }

    // Below-horizon fade weight in [0, 1], 1 well above the horizon, 0
    // below it, smoothstep between sin(2 deg) and sin(5 deg). The IBL cubemap
    // renderer reads this so its sky matches the backdrop exactly when the
    // sun is near the horizon. Elevation is sin = dirToSun.y for a y-up sim,
    // dirToSun.z for a z-up sim, selected by zUp.
    public static float SkySunFadeWeight( b3Vec3 dirToSun, bool zUp )
    {
        // dirToSun is assumed unit-length. The rendering side renormalizes
        // before calling. sin(elevation) is the component along the sim up axis.
        float elevSin = zUp ? dirToSun.z : dirToSun.y;
        float t = ( elevSin - BELOW_HORIZON_FADE_START_SIN ) / ( BELOW_HORIZON_FADE_END_SIN - BELOW_HORIZON_FADE_START_SIN );
        t = ( t < 0.0f ) ? 0.0f : ( t > 1.0f ? 1.0f : t );
        return t * t * ( 3.0f - 2.0f * t );
    }

    // Issue the sky draw. Call inside the main lit pass after all opaque
    // shape draws. Parameters:
    //   dirToSun     world-space direction TO the sun, renormalized internally.
    //   turbidity    Preetham T (project spec = 2.2).
    //   cameraPos    world-space camera position, the FS reconstructs view
    //                direction as (world_far_point - cameraPos).
    //   invViewProj  inverse of proj * view for the current frame, the VS
    //                unprojects NDC corners through this to get world rays.
    //   zUp          simulation up axis, reorients the sky model for z-up.
    public static void DrawSky( b3Vec3 dirToSun, float turbidity, b3Vec3 cameraPos, Mat4 invViewProj, bool zUp )
    {
        if ( !s_sky.ready )
        {
            return;
        }

        // Renormalize defensively. Caller is the renderer with sun.dirToSun
        // already normalized, but the FS reads sun_dir_world.xyz expecting unit
        // length and an undetected zero vector here would emit NaNs.
        float lenSq = dirToSun.x * dirToSun.x + dirToSun.y * dirToSun.y + dirToSun.z * dirToSun.z;
        b3Vec3 sun = ( lenSq > 0.0f ) ? b3Normalize( dirToSun ) : b3Vec3_axisY;

        float fade = SkySunFadeWeight( sun, zUp );

        SkySh.sky_ub_frame_t ub = default;
        ub.inv_view_proj = invViewProj;

        // Sun stays in sim space, the FS rotates it into the model's Y-up frame
        // alongside the view ray when zUp is set.
        SkySh.sky_ub_pass_t up = default;
        up.sun_dir_world = MakeVec4( sun.x, sun.y, sun.z, fade );
        up.sky_params = MakeVec4( turbidity, zUp ? 1.0f : 0.0f, 0.0f, 0.0f );
        up.camera_pos = MakeVec4( cameraPos.x, cameraPos.y, cameraPos.z, 0.0f );

        sg_apply_pipeline( s_sky.pipeline );

        // Deliberately no sg_apply_bindings: the pipeline declares no vertex
        // buffers, no textures, and no storage views, so its required_bindings
        // mask is empty. An entirely-empty sg_bindings actually FAILS validation
        // (VALIDATE_ABND_EMPTY_BINDINGS), so the only way to draw a
        // bindings-free pipeline is to skip the call.
        sg_apply_uniforms( SkySh.UB_sky_ub_frame, SG_RANGE( ref ub ) );
        sg_apply_uniforms( SkySh.UB_sky_ub_pass, SG_RANGE( ref up ) );
        sg_draw( 0, 3, 1 );
    }
}
