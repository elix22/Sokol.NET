// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/gtao.h + gtao.c.
//
// GTAO (ground truth ambient occlusion):
//   * A full-res depth-only pre-pass color attachment carrying positive
//     linear view-space depth (R32F). Shapes rasterize their analytic
//     surface depth into it, the GTAO compute pipeline samples this as
//     the source for its prefiltered depth chain and for the MainPass
//     normal reconstruction taps.
//   * A D32F depth-stencil attachment that runs alongside the R32F color
//     attachment for early-Z and correct closest-fragment selection. Never
//     sampled, without it, overlapping primitives produce "whoever drew
//     last wins" in the R32F color, which is wrong. Also re-attached as
//     the depth_stencil of the transparent pass (LOAD + GREATER, no
//     depth write).
//   * A 5-mip R32F prefiltered linear-depth chain populated by a compute
//     dispatch over the depth pre-pass. Mip 0 is a verbatim copy of the
//     source, mips 1-4 use the XeGTAO depth-MIP filter (weighted average
//     that biases toward the closer of each 2x2 footprint). Consumed by
//     MainPass for the trace samples.
//   * An R32F `edges` texture written by MainPass alongside the noisy AO
//     term. Encodes 4 packed edge gradients per pixel consumed by the
//     Denoise step. R32F (not Esoterica's R8 UNORM) because sokol-shdc /
//     SPIRV-Cross only allows r32f / r32i / r32ui plus rgba/rg{32,16}
//     variants as storage_image access formats.
//   * Two R32F ping-pong AO targets `noisy0` / `noisy1`. MainPass writes
//     the raw noisy term into `noisy0`. Denoise pass 0 reads `noisy0`,
//     writes `noisy1`. Denoise pass 1 reads `noisy1`, writes `noisy0`.
//     Denoise final pass reads `noisy0` and writes `result` with the
//     XE_GTAO_OCCLUSION_TERM_SCALE rescale.
//   * A full-res R32F `result` AO texture sampled by lit shape shaders
//     via `tex_ao`. Cleared to 1.0 when GTAO is disabled at runtime,
//     written by Denoise final apply.
//
// Sizing: targets follow the main pass's width/height. ResizeGTAO is
// called once per frame with the swapchain or offscreen attachment size,
// reallocates only on actual changes.
//
// Most of the code and shaders for XeGTAO are ported from Esoterica Engine
// https://github.com/BobbyAnguelov/Esoterica
//
// Port addition, backends without compute (sg_query_features().compute ==
// false: WebGL2 / GLES3): no compute shader, pipeline or storage image is
// created. The depth pre-pass targets (prepass D32F + linear-depth R32F) are
// still created because the renderer also uses them outside GTAO (transparent
// pass depth, world text). PrefilterDepth / ComputeNoisyResult / Denoise /
// ClearAmbientOcclusion are no-ops and GetAOResultSampleView returns a 1x1
// RGBA8 white texture view, so lit shaders sample "no occlusion" and the
// renderer binds exactly what it binds on the compute path.

using static Sokol.Utils;
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_wrap;
using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_store_action;
using PrefilterDepthSh = gtao_prefilter_depth_shader_cs_gtao_prefilter_depth.Shaders;
using MainPassSh = gtao_main_pass_shader_cs_gtao_main_pass.Shaders;
using DenoiseSh = gtao_denoise_shader_cs_gtao_denoise.Shaders;

namespace Box3DSamples;

// Selects the slice count and steps-per-slice
public enum AmbientOcclusionQuality
{
    // 2 slices and 2 steps
    AO_QUALITY_MEDIUM = 0,

    // 3 slices and 3 steps
    AO_QUALITY_HIGH = 1,

    // 9 slices and 3 steps
    AO_QUALITY_ULTRA = 2,
}

public struct GtaoTraceParams
{
    public float radius;             // EffectRadius, world-space sample radius
    public float falloff;            // EffectFalloffRange, fraction of radius over which the weight tapers
    public float radiusMul;          // RadiusMultiplier, per-MIP scale
    public float finalValuePow;      // FinalValuePower, non-linear contrast on the final term
    public float denoiseBlurBeta;    // DenoiseBlurBeta, bilateral blur strength
    public float sampleDistPow;      // SampleDistributionPower, exponent on the slice-sampling distribution
    public float thinOcclComp;       // ThinOccluderCompensation, extra weight for thin features
    public float depthMipSampOffset; // DepthMIPSamplingOffset, bias on the prefilter MIP selection
    public AmbientOcclusionQuality quality; // Trace quality tier, picks the slice and step counts internally
    public int denoisePassCount;     // Total denoise dispatches, >=1 (final apply), clamped to GTAO_MAX_DENOISE_PASSES
}

public static unsafe partial class Gtao
{
    // 3 to 4 is the sweet spot
    public const int GTAO_MAX_DENOISE_PASSES = 5;

    // Bare C enum names.
    public const AmbientOcclusionQuality AO_QUALITY_MEDIUM = AmbientOcclusionQuality.AO_QUALITY_MEDIUM;
    public const AmbientOcclusionQuality AO_QUALITY_HIGH = AmbientOcclusionQuality.AO_QUALITY_HIGH;
    public const AmbientOcclusionQuality AO_QUALITY_ULTRA = AmbientOcclusionQuality.AO_QUALITY_ULTRA;

    // Owned targets for the GTAO pipeline:
    //
    //   * Depth pre-pass D32F image (`prepassDepthImage`), rasterizer /
    //     early-Z attachment, never sampled as a texture but re-attached as
    //     the depth_stencil of the transparent pass (LOAD + GREATER test,
    //     no depth write).
    //   * Linear-depth R32F image (`linearDepthImage`), color attachment +
    //     sample. Filled by the depth_only_* pipelines with positive linear
    //     view-space depth. Source for the prefiltered-depth chain and
    //     MainPass's in-place normal reconstruction taps.
    //   * Prefiltered-depth R32F mip chain (`prefilterDepthImage`, 5 mips,
    //     storage_image), populated by `PrefilterDepth`. Each mip has
    //     its own writeonly storage_image view, a single full-chain texture
    //     view feeds the MainPass trace samples.
    //   * Edges R32F image (`edgesImage`, storage_image), written by
    //     MainPass alongside the noisy AO.
    //   * Two ping-pong R32F AO targets (`noisy0Image`, `noisy1Image`,
    //     storage_image + texture).
    //   * `result` R32F image, full-res AO output sampled by lit shaders.
    //     Has BOTH color_attachment (for the clear-to-1.0 fallback path) and
    //     storage_image (so the Denoise final apply can imageStore into it).
    //
    // All targets are single-sample. MSAA-resolved depth would be per-pixel
    // filtered and break the GTAO trace's expectation of analytic surface
    // samples at each pixel, re-rendering the depth pre-pass single-sample
    // costs one extra vertex pass which is acceptable for a debug renderer.
    private const int GTAO_PREFILTER_MIP_COUNT = 5;

    private static class s_gtao
    {
        public static int width;
        public static int height;

        // Port addition: false on backends without compute (WebGL2 / GLES3).
        public static bool computeSupported;

        public static sg_image prepassDepthImage;
        public static sg_view prepassDepthAttachView;

        public static sg_image linearDepthImage;
        public static sg_view linearDepthAttachView;
        public static sg_view linearDepthSampleView;

        public static sg_image prefilterDepthImage; // R32F, 5 mips, storage_image
        public static readonly sg_view[] prefilterMipStorageView = new sg_view[GTAO_PREFILTER_MIP_COUNT];
        public static sg_view prefilterChainSampleView;

        public static sg_image edgesImage; // R32F, storage_image
        public static sg_view edgesStorageView;
        public static sg_view edgesSampleView;

        // Ping-pong noisy AO targets. R32F + storage_image + texture.
        // MainPass writes noisy0 directly. Denoise then bounces noisy0 <-> noisy1
        // and the final apply lands in result.
        public static sg_image noisy0Image;
        public static sg_view noisy0StorageView;
        public static sg_view noisy0SampleView;
        public static sg_image noisy1Image;
        public static sg_view noisy1StorageView;
        public static sg_view noisy1SampleView;

        public static sg_image resultImage;      // R32F
        public static sg_view resultAttachView;  // color attach (clear-to-1 fallback)
        public static sg_view resultStorageView; // storage_image (Denoise final apply writes via imageStore)
        public static sg_view resultSampleView;

        // Port addition: 1x1 RGBA8 white "no occlusion" texture returned by
        // GetAOResultSampleView when compute is unavailable. RGBA8 (not R32F)
        // so it is filterable with linearSampler on every backend.
        public static sg_image whiteImage;
        public static sg_view whiteSampleView;

        public static sg_sampler linearSampler; // linear-filter, clamp, lit shaders sample tex_ao with this
        public static sg_sampler pointSampler;  // point-clamp, bound by every GTAO compute (texelFetch doesn't filter, textureLod on
                                                // the prefilter chain needs point so neighbouring mip texels don't bilerp)

        public static sg_shader prefilterShader;
        public static sg_pipeline prefilterPipeline;

        public static sg_shader mainPassShader;
        public static sg_pipeline mainPassPipeline;

        public static sg_shader denoiseShader;
        public static sg_pipeline denoisePipeline;

        public static GtaoTraceParams params_; // XeGTAO trace knobs
    }

    // XeGTAO continuous-knob defaults from XeGTAO_Types.esh:107-114, mirrored
    // here so a "reset" button in the panel can restore them without
    // recompiling. Quality defaults to High (3 x 3 slices/steps), not XeGTAO's
    // Ultra (9 x 3), High is the ship default. Ultra is one combo step away.
    private static readonly GtaoTraceParams k_gtao_default_params = new GtaoTraceParams
    {
        radius = 0.5f,
        falloff = 0.615f,
        radiusMul = 1.457f,
        finalValuePow = 2.2f,
        denoiseBlurBeta = 1.2f,
        sampleDistPow = 2.0f,
        thinOcclComp = 0.0f,
        depthMipSampOffset = 3.30f,
        quality = AO_QUALITY_HIGH,
        denoisePassCount = 3,
    };

    private static readonly string[] k_intermediateLabels =
    {
        "gtao_denoise_pass0", "gtao_denoise_pass1", "gtao_denoise_pass2",
        "gtao_denoise_pass3", "gtao_denoise_pass4",
    };

    // Slice and step counts per quality tier. Internal, the public knob is quality.
    private static void GtaoQualityToCounts( AmbientOcclusionQuality quality, out int sliceCount, out int stepsPerSlice )
    {
        switch ( quality )
        {
            case AO_QUALITY_MEDIUM:
                sliceCount = 2;
                stepsPerSlice = 2;
                break;
            case AO_QUALITY_ULTRA:
                sliceCount = 9;
                stepsPerSlice = 3;
                break;
            case AO_QUALITY_HIGH:
            default:
                sliceCount = 3;
                stepsPerSlice = 3;
                break;
        }
    }

    public static void InitAmbientOcclusion()
    {
        s_gtao.width = 0;
        s_gtao.height = 0;
        s_gtao.params_ = k_gtao_default_params;
        s_gtao.computeSupported = sg_query_features().compute;

        sg_sampler_desc linDesc = default;
        linDesc.min_filter = SG_FILTER_LINEAR;
        linDesc.mag_filter = SG_FILTER_LINEAR;
        linDesc.mipmap_filter = SG_FILTER_NEAREST;
        linDesc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
        linDesc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
        linDesc.wrap_w = SG_WRAP_CLAMP_TO_EDGE;
        linDesc.label = "gtao_linear_sampler";
        s_gtao.linearSampler = sg_make_sampler( linDesc );

        // Point-clamp sampler bound by the prefilter compute. The shader
        // only ever reads via texelFetch (which ignores the sampler's
        // filter mode), but sokol-gfx requires a sampler binding for every
        // texture binding, point/clamp is the safe default.
        sg_sampler_desc pointDesc = default;
        pointDesc.min_filter = SG_FILTER_NEAREST;
        pointDesc.mag_filter = SG_FILTER_NEAREST;
        pointDesc.mipmap_filter = SG_FILTER_NEAREST;
        pointDesc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
        pointDesc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
        pointDesc.wrap_w = SG_WRAP_CLAMP_TO_EDGE;
        pointDesc.label = "gtao_point_sampler";
        s_gtao.pointSampler = sg_make_sampler( pointDesc );

        if ( !s_gtao.computeSupported )
        {
            // No compute: the lit shaders still sample tex_ao, so hand them a
            // constant 1.0 (no occlusion) texture instead of the trace result.
            uint* white = stackalloc uint[1];
            white[0] = 0xFFFFFFFFu;
            sg_image_desc wdesc = default;
            wdesc.width = 1;
            wdesc.height = 1;
            wdesc.pixel_format = SG_PIXELFORMAT_RGBA8;
            wdesc.data.mip_levels[0] = new sg_range { ptr = white, size = (nuint)sizeof( uint ) };
            wdesc.label = "gtao_white_fallback";
            s_gtao.whiteImage = sg_make_image( wdesc );

            sg_view_desc wvdesc = default;
            wvdesc.texture.image = s_gtao.whiteImage;
            wvdesc.label = "gtao_white_fallback_sample";
            s_gtao.whiteSampleView = sg_make_view( wvdesc );
            return;
        }

        // PrefilterDepth compute pipeline. Built once at init, its bindings
        // are all view-driven and resize without needing a new shader/pipeline.
        s_gtao.prefilterShader = sg_make_shader( PrefilterDepthSh.gtao_prefilter_depth_prog_shader_desc( sg_query_backend() ) );

        sg_pipeline_desc ppdesc = default;
        ppdesc.compute = true;
        ppdesc.shader = s_gtao.prefilterShader;
        ppdesc.label = "gtao_prefilter_pipeline";
        s_gtao.prefilterPipeline = sg_make_pipeline( ppdesc );

        // MainPass compute pipeline. Same view-driven bindings idiom.
        s_gtao.mainPassShader = sg_make_shader( MainPassSh.gtao_main_pass_prog_shader_desc( sg_query_backend() ) );

        sg_pipeline_desc mpdesc = default;
        mpdesc.compute = true;
        mpdesc.shader = s_gtao.mainPassShader;
        mpdesc.label = "gtao_main_pass_pipeline";
        s_gtao.mainPassPipeline = sg_make_pipeline( mpdesc );

        // Denoise compute pipeline. One pipeline drives all three
        // dispatches, the per-dispatch finalApply flag is delivered through
        // the dedicated ub_denoise UBO (binding=1). Source/destination images
        // are swapped between dispatches via sg_apply_bindings.
        s_gtao.denoiseShader = sg_make_shader( DenoiseSh.gtao_denoise_prog_shader_desc( sg_query_backend() ) );

        sg_pipeline_desc dndesc = default;
        dndesc.compute = true;
        dndesc.shader = s_gtao.denoiseShader;
        dndesc.label = "gtao_denoise_pipeline";
        s_gtao.denoisePipeline = sg_make_pipeline( dndesc );
    }

    private static void DestroyView( ref sg_view view )
    {
        if ( view.id != 0 )
        {
            sg_destroy_view( view );
            view.id = 0;
        }
    }

    private static void DestroyImage( ref sg_image image )
    {
        if ( image.id != 0 )
        {
            sg_destroy_image( image );
            image.id = 0;
        }
    }

    private static void destroyTargets()
    {
        DestroyView( ref s_gtao.resultSampleView );
        DestroyView( ref s_gtao.resultStorageView );
        DestroyView( ref s_gtao.resultAttachView );
        DestroyImage( ref s_gtao.resultImage );
        DestroyView( ref s_gtao.noisy1SampleView );
        DestroyView( ref s_gtao.noisy1StorageView );
        DestroyImage( ref s_gtao.noisy1Image );
        DestroyView( ref s_gtao.noisy0SampleView );
        DestroyView( ref s_gtao.noisy0StorageView );
        DestroyImage( ref s_gtao.noisy0Image );
        DestroyView( ref s_gtao.edgesSampleView );
        DestroyView( ref s_gtao.edgesStorageView );
        DestroyImage( ref s_gtao.edgesImage );
        DestroyView( ref s_gtao.prefilterChainSampleView );
        for ( int i = 0; i < GTAO_PREFILTER_MIP_COUNT; ++i )
        {
            DestroyView( ref s_gtao.prefilterMipStorageView[i] );
        }
        DestroyImage( ref s_gtao.prefilterDepthImage );
        DestroyView( ref s_gtao.linearDepthSampleView );
        DestroyView( ref s_gtao.linearDepthAttachView );
        DestroyImage( ref s_gtao.linearDepthImage );
        DestroyView( ref s_gtao.prepassDepthAttachView );
        DestroyImage( ref s_gtao.prepassDepthImage );
    }

    public static void ShutdownAmbientOcclusion()
    {
        destroyTargets();
        if ( s_gtao.denoisePipeline.id != 0 )
        {
            sg_destroy_pipeline( s_gtao.denoisePipeline );
            s_gtao.denoisePipeline.id = 0;
        }
        if ( s_gtao.denoiseShader.id != 0 )
        {
            sg_destroy_shader( s_gtao.denoiseShader );
            s_gtao.denoiseShader.id = 0;
        }
        if ( s_gtao.mainPassPipeline.id != 0 )
        {
            sg_destroy_pipeline( s_gtao.mainPassPipeline );
            s_gtao.mainPassPipeline.id = 0;
        }
        if ( s_gtao.mainPassShader.id != 0 )
        {
            sg_destroy_shader( s_gtao.mainPassShader );
            s_gtao.mainPassShader.id = 0;
        }
        if ( s_gtao.prefilterPipeline.id != 0 )
        {
            sg_destroy_pipeline( s_gtao.prefilterPipeline );
            s_gtao.prefilterPipeline.id = 0;
        }
        if ( s_gtao.prefilterShader.id != 0 )
        {
            sg_destroy_shader( s_gtao.prefilterShader );
            s_gtao.prefilterShader.id = 0;
        }
        DestroyView( ref s_gtao.whiteSampleView );
        DestroyImage( ref s_gtao.whiteImage );
        if ( s_gtao.pointSampler.id != 0 )
        {
            sg_destroy_sampler( s_gtao.pointSampler );
            s_gtao.pointSampler.id = 0;
        }
        if ( s_gtao.linearSampler.id != 0 )
        {
            sg_destroy_sampler( s_gtao.linearSampler );
            s_gtao.linearSampler.id = 0;
        }
        s_gtao.width = 0;
        s_gtao.height = 0;
    }

    // Ensure the owned targets are sized to match (width, height). No-op if
    // the size hasn't changed, destroys + recreates on resize. Must be called
    // before any gtao*View accessor each frame.
    public static void ResizeGTAO( int width, int height )
    {
        if ( width <= 0 || height <= 0 )
        {
            return;
        }
        if ( width == s_gtao.width && height == s_gtao.height && s_gtao.linearDepthImage.id != 0 )
        {
            return;
        }

        destroyTargets();

        s_gtao.width = width;
        s_gtao.height = height;

        // Transient D32F depth-stencil attachment (rasterizer-only)
        sg_image_desc didesc = default;
        didesc.usage.depth_stencil_attachment = true;
        didesc.width = width;
        didesc.height = height;
        didesc.pixel_format = SG_PIXELFORMAT_DEPTH;
        didesc.sample_count = 1;
        didesc.label = "gtao_prepass_depth";
        s_gtao.prepassDepthImage = sg_make_image( didesc );

        sg_view_desc davdesc = default;
        davdesc.depth_stencil_attachment.image = s_gtao.prepassDepthImage;
        davdesc.label = "gtao_prepass_depth_attach";
        s_gtao.prepassDepthAttachView = sg_make_view( davdesc );

        // R32F linear-depth color attachment
        sg_image_desc ldesc = default;
        ldesc.usage.color_attachment = true;
        ldesc.width = width;
        ldesc.height = height;
        ldesc.pixel_format = SG_PIXELFORMAT_R32F;
        ldesc.sample_count = 1;
        ldesc.label = "gtao_linear_depth";
        s_gtao.linearDepthImage = sg_make_image( ldesc );

        sg_view_desc lavdesc = default;
        lavdesc.color_attachment.image = s_gtao.linearDepthImage;
        lavdesc.label = "gtao_linear_depth_attach";
        s_gtao.linearDepthAttachView = sg_make_view( lavdesc );

        sg_view_desc lsvdesc = default;
        lsvdesc.texture.image = s_gtao.linearDepthImage;
        lsvdesc.label = "gtao_linear_depth_sample";
        s_gtao.linearDepthSampleView = sg_make_view( lsvdesc );

        // Port addition: everything below is a storage image only the compute
        // passes touch.
        if ( !s_gtao.computeSupported )
        {
            return;
        }

        // R32F prefiltered linear-depth chain (5 mips, storage_image)
        // The chain dimensions cover only the in-bounds region: mip N is
        // `max(1, w >> N)` x `max(1, h >> N)`. The shader's per-thread early-
        // out skips writes past the viewport bound, so mips don't need
        // padding to a multiple of 16 for correctness, sokol-gfx sizes the
        // sub-mips itself from num_mipmaps.
        sg_image_desc pdesc = default;
        pdesc.usage.storage_image = true;
        pdesc.width = width;
        pdesc.height = height;
        pdesc.num_mipmaps = GTAO_PREFILTER_MIP_COUNT;
        pdesc.pixel_format = SG_PIXELFORMAT_R32F;
        pdesc.sample_count = 1;
        pdesc.label = "gtao_prefilter_depth";
        s_gtao.prefilterDepthImage = sg_make_image( pdesc );

        for ( int i = 0; i < GTAO_PREFILTER_MIP_COUNT; ++i )
        {
            sg_view_desc msvdesc = default;
            msvdesc.storage_image.image = s_gtao.prefilterDepthImage;
            msvdesc.storage_image.mip_level = i;
            msvdesc.label = "gtao_prefilter_mip_storage";
            s_gtao.prefilterMipStorageView[i] = sg_make_view( msvdesc );
        }

        sg_view_desc pcsvdesc = default;
        pcsvdesc.texture.image = s_gtao.prefilterDepthImage;

        // mip_levels.count == 0 means "all remaining mips" (sokol-gfx
        // convention), leaving the rest zero-initialized gives a view over
        // the full chain that MainPass can textureLod into.
        pcsvdesc.label = "gtao_prefilter_chain_sample";
        s_gtao.prefilterChainSampleView = sg_make_view( pcsvdesc );

        // R32F edges target
        // storage_image so MainPass can imageStore the packed edge gradients
        // per pixel, texture sample view is the Denoise read path.
        //
        // Format deviation from Esoterica's R8 UNORM: sokol-shdc / SPIRV-
        // Cross only allow r32f/r32i/r32ui plus rgba/rg{32,16} variants for
        // storage_image access formats (D3D11 typed-UAV constraint). R32F
        // is the cheapest single-channel fp format that survives cross-
        // compilation, the packed-edges value range stays in [0,1] so
        // XeGTAO_UnpackEdges is unchanged.
        sg_image_desc edesc = default;
        edesc.usage.storage_image = true;
        edesc.width = width;
        edesc.height = height;
        edesc.pixel_format = SG_PIXELFORMAT_R32F;
        edesc.sample_count = 1;
        edesc.label = "gtao_edges";
        s_gtao.edgesImage = sg_make_image( edesc );

        sg_view_desc esvdesc = default;
        esvdesc.storage_image.image = s_gtao.edgesImage;
        esvdesc.label = "gtao_edges_storage";
        s_gtao.edgesStorageView = sg_make_view( esvdesc );

        sg_view_desc etxvdesc = default;
        etxvdesc.texture.image = s_gtao.edgesImage;
        etxvdesc.label = "gtao_edges_sample";
        s_gtao.edgesSampleView = sg_make_view( etxvdesc );

        // R32F noisy AO ping-pong targets
        // Two textures with identical descriptors. MainPass writes noisy0,
        // the Denoise dispatches bounce noisy0 -> noisy1 -> noisy0
        // and then -> result. Format deviation same rationale as
        // edges + result (sokol-shdc storage_image access-format restriction).
        sg_image_desc ndesc = default;
        ndesc.usage.storage_image = true;
        ndesc.width = width;
        ndesc.height = height;
        ndesc.pixel_format = SG_PIXELFORMAT_R32F;
        ndesc.sample_count = 1;

        ndesc.label = "gtao_noisy0";
        s_gtao.noisy0Image = sg_make_image( ndesc );
        ndesc.label = "gtao_noisy1";
        s_gtao.noisy1Image = sg_make_image( ndesc );

        sg_view_desc n0stvdesc = default;
        n0stvdesc.storage_image.image = s_gtao.noisy0Image;
        n0stvdesc.label = "gtao_noisy0_storage";
        s_gtao.noisy0StorageView = sg_make_view( n0stvdesc );

        sg_view_desc n0txvdesc = default;
        n0txvdesc.texture.image = s_gtao.noisy0Image;
        n0txvdesc.label = "gtao_noisy0_sample";
        s_gtao.noisy0SampleView = sg_make_view( n0txvdesc );

        sg_view_desc n1stvdesc = default;
        n1stvdesc.storage_image.image = s_gtao.noisy1Image;
        n1stvdesc.label = "gtao_noisy1_storage";
        s_gtao.noisy1StorageView = sg_make_view( n1stvdesc );

        sg_view_desc n1txvdesc = default;
        n1txvdesc.texture.image = s_gtao.noisy1Image;
        n1txvdesc.label = "gtao_noisy1_sample";
        s_gtao.noisy1SampleView = sg_make_view( n1txvdesc );

        // R32F `result` AO target
        // Dual usage: color_attachment for the ClearAmbientOcclusion path
        // (sg_begin_pass with SG_LOADACTION_CLEAR), storage_image for
        // the Denoise final apply's imageStore output. sokol-gfx is OK with
        // both flags on the same image, each consumer binds via its own sg_view.
        //
        // Format deviation from Esoterica's R16F: same sokol-shdc storage_
        // image access-format restriction as `edges` above. R32F doubles the
        // storage cost but is a transparent drop-in for the float visibility
        // term. Lit shaders sampling tex_ao read .x as a float either way.
        sg_image_desc rdesc = default;
        rdesc.usage.color_attachment = true;
        rdesc.usage.storage_image = true;
        rdesc.width = width;
        rdesc.height = height;
        rdesc.pixel_format = SG_PIXELFORMAT_R32F;
        rdesc.sample_count = 1;
        rdesc.label = "gtao_result";
        s_gtao.resultImage = sg_make_image( rdesc );

        sg_view_desc ravdesc = default;
        ravdesc.color_attachment.image = s_gtao.resultImage;
        ravdesc.label = "gtao_result_attach";
        s_gtao.resultAttachView = sg_make_view( ravdesc );

        sg_view_desc rstvdesc = default;
        rstvdesc.storage_image.image = s_gtao.resultImage;
        rstvdesc.label = "gtao_result_storage";
        s_gtao.resultStorageView = sg_make_view( rstvdesc );

        sg_view_desc rsvdesc = default;
        rsvdesc.texture.image = s_gtao.resultImage;
        rsvdesc.label = "gtao_result_sample";
        s_gtao.resultSampleView = sg_make_view( rsvdesc );
    }

    // Depth pre-pass attachment views. Bind as pass.attachments.colors[0]
    // (linear-depth R32F) and pass.attachments.depth_stencil (transient D32F,
    // rasterizer-only). The renderer's DepthPrepass writes both.
    public static sg_view GetLinearDepthAttachmentView()
    {
        return s_gtao.linearDepthAttachView;
    }

    public static sg_view GetPrepassDepthAttachmentView()
    {
        return s_gtao.prepassDepthAttachView;
    }

    // Texture view of the R32F linear-depth target. Consumed by the GTAO
    // PrefilterDepth compute.
    public static sg_view GetLinearDepthSampleView()
    {
        return s_gtao.linearDepthSampleView;
    }

    // Texture view of the full prefiltered linear-depth mip chain (R32F,
    // 5 mips). Consumed by MainPass. Invalid (id 0) without compute.
    public static sg_view GetPrefilterDepthSampleView()
    {
        return s_gtao.prefilterChainSampleView;
    }

    // Texture view of the full-res `result` AO output (R32F). Lit shape
    // shaders bind this and sample at gl_FragCoord.xy * viewport.zw to look
    // up their per-pixel AO term. After the Denoise final apply this is the
    // rescaled [0, 1.5] visibility term (XE_GTAO_OCCLUSION_TERM_SCALE).
    // Without compute this is the 1x1 white (no occlusion) fallback.
    public static sg_view GetAOResultSampleView()
    {
        return s_gtao.computeSupported ? s_gtao.resultSampleView : s_gtao.whiteSampleView;
    }

    public static sg_sampler GetAOLinearSampler()
    {
        return s_gtao.linearSampler;
    }

    // Clear the full-res `result` AO target to 1.0 (no occlusion). Used when
    // GTAO is disabled at runtime (FrameInput.disable_gtao = true), lit
    // shaders (which always sample tex_ao) see a fully-lit ambient.
    public static void ClearAmbientOcclusion()
    {
        if ( !s_gtao.computeSupported )
        {
            // The white fallback is already "no occlusion".
            return;
        }
        if ( s_gtao.resultImage.id == 0 )
        {
            SLog.Error( "[gtao/error] ClearAmbientOcclusion called before ResizeGTAO succeeded", "box3d" );
            return;
        }
        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_CLEAR;
        pass.action.colors[0].clear_value.r = 1.0f;
        pass.action.colors[0].clear_value.g = 1.0f;
        pass.action.colors[0].clear_value.b = 1.0f;
        pass.action.colors[0].clear_value.a = 1.0f;
        pass.action.colors[0].store_action = SG_STOREACTION_STORE;
        pass.attachments.colors[0] = s_gtao.resultAttachView;
        sg_push_debug_group( "gtao_clear_white" );
        sg_begin_pass( pass );
        sg_end_pass();
        sg_pop_debug_group();
    }

    // Derived inputs that all three GTAO shaders' UBOs are projections of.
    // Computed once per dispatch from the camera + current trace params,
    // each per-shader builder picks the subset it needs.
    //
    // NoiseIndex deliberately absent, the main pass hardcodes 0 at the
    // SpatioTemporalNoise call site (no TAA). Same goes for
    // DepthUnpackConsts and CameraTanHalfFOV: our source depth is already
    // positive linear view-Z so XeGTAO_ScreenSpaceToViewSpaceDepth is the
    // identity and none of the consumed helpers ever touch them.
    private struct GtaoUboInputs
    {
        public int viewportWidth;
        public int viewportHeight;
        public b3Vec2 viewportPixelSize;
        public b3Vec2 ndcToViewMul;
        public b3Vec2 ndcToViewAdd;
        public b3Vec2 ndcToViewMul_x_PixelSize;
        public GtaoTraceParams params_;
    }

    // `proj` is column-major (Mat4 cx/cy/cz/cw), cx.x = 1/tanHalfFOVX and
    // cy.y = 1/tanHalfFOVY for a standard reverse-Z perspective matrix as
    // produced by Camera::Proj. The NDC-to-view factors are Esoterica's
    // post-fix form (no spurious double-0.5).
    private static GtaoUboInputs ComputeUboInputs( in Mat4 proj, int viewportWidth, int viewportHeight )
    {
        GtaoUboInputs inp;
        inp.viewportWidth = viewportWidth;
        inp.viewportHeight = viewportHeight;
        inp.viewportPixelSize = V2( 1.0f / (float)viewportWidth, 1.0f / (float)viewportHeight );

        float tanHalfFOVY = 1.0f / proj.cy.y;
        float tanHalfFOVX = 1.0f / proj.cx.x;
        inp.ndcToViewMul = V2( tanHalfFOVX * 2.0f, tanHalfFOVY * -2.0f );
        inp.ndcToViewAdd = V2( tanHalfFOVX * -1.0f, tanHalfFOVY * 1.0f );
        inp.ndcToViewMul_x_PixelSize = V2(
            inp.ndcToViewMul.x * inp.viewportPixelSize.x,
            inp.ndcToViewMul.y * inp.viewportPixelSize.y );

        inp.params_ = s_gtao.params_;
        return inp;
    }

    private static PrefilterDepthSh.gtao_prefilter_depth_ub_gtao_t buildPrefilterUbo( in GtaoUboInputs inp )
    {
        PrefilterDepthSh.gtao_prefilter_depth_ub_gtao_t c = default;
        c.ViewportSize[0] = inp.viewportWidth;
        c.ViewportSize[1] = inp.viewportHeight;
        c.EffectRadius = inp.params_.radius;
        c.EffectFalloffRange = inp.params_.falloff;
        c.RadiusMultiplier = inp.params_.radiusMul;
        return c;
    }

    private static MainPassSh.gtao_main_pass_ub_gtao_t MakeMainPassUbo( in GtaoUboInputs inp )
    {
        MainPassSh.gtao_main_pass_ub_gtao_t c = default;
        c.ViewportSize[0] = inp.viewportWidth;
        c.ViewportSize[1] = inp.viewportHeight;
        c.ViewportPixelSize = inp.viewportPixelSize;
        c.NDCToViewMul = inp.ndcToViewMul;
        c.NDCToViewAdd = inp.ndcToViewAdd;
        c.NDCToViewMul_x_PixelSize = inp.ndcToViewMul_x_PixelSize;
        c.EffectRadius = inp.params_.radius;
        c.EffectFalloffRange = inp.params_.falloff;
        c.RadiusMultiplier = inp.params_.radiusMul;
        c.FinalValuePower = inp.params_.finalValuePow;
        c.SampleDistributionPower = inp.params_.sampleDistPow;
        c.ThinOccluderCompensation = inp.params_.thinOcclComp;
        c.DepthMIPSamplingOffset = inp.params_.depthMipSampOffset;
        GtaoQualityToCounts( inp.params_.quality, out int sliceCount, out int stepsPerSlice );
        c.SliceCount = (float)sliceCount;
        c.StepsPerSlice = (float)stepsPerSlice;
        return c;
    }

    private static DenoiseSh.gtao_denoise_ub_gtao_t MakeDenoiseUbo( in GtaoUboInputs inp )
    {
        DenoiseSh.gtao_denoise_ub_gtao_t c = default;
        c.ViewportSize[0] = inp.viewportWidth;
        c.ViewportSize[1] = inp.viewportHeight;
        c.DenoiseBlurBeta = inp.params_.denoiseBlurBeta;
        return c;
    }

    public static GtaoTraceParams GetGtaoTraceParams()
    {
        return s_gtao.params_;
    }

    public static void SetGtaoTraceParams( GtaoTraceParams p )
    {
        if ( p.denoisePassCount < 1 )
        {
            p.denoisePassCount = 1;
        }
        if ( p.denoisePassCount > GTAO_MAX_DENOISE_PASSES )
        {
            p.denoisePassCount = GTAO_MAX_DENOISE_PASSES;
        }
        s_gtao.params_ = p;
    }

    public static GtaoTraceParams GetDefaultGtaoTraceParams()
    {
        return k_gtao_default_params;
    }

    public static AmbientOcclusionQuality GetAOQualityForPixelScale( float dpiScale )
    {
        // Retina-class panels (DPI scale ~2x) render densely enough that High's
        // per-pixel sample noise stays sub-perceptual.
        const float highMinDpiScale = 2.0f;
        return ( dpiScale >= highMinDpiScale ) ? AO_QUALITY_HIGH : AO_QUALITY_ULTRA;
    }

    // Dispatch the PrefilterDepth compute. Builds GTAOConstants
    // from `proj` + viewport dims, then runs one ceil(w/16) x ceil(h/16)
    // workgroup over the linear-depth target to populate all 5 mips of the
    // prefiltered chain. Must be called after the depth pre-pass has
    // written `linearDepthImage` and before MainPass tries to read
    // the prefiltered chain. No-op without compute.
    public static void PrefilterDepth( in Mat4 proj, int viewportWidth, int viewportHeight )
    {
        if ( !s_gtao.computeSupported )
        {
            return;
        }
        if ( s_gtao.prefilterDepthImage.id == 0 )
        {
            SLog.Error( "[gtao/error] PrefilterDepth called before ResizeGTAO succeeded", "box3d" );
            return;
        }

        GtaoUboInputs inputs = ComputeUboInputs( proj, viewportWidth, viewportHeight );
        PrefilterDepthSh.gtao_prefilter_depth_ub_gtao_t consts = buildPrefilterUbo( inputs );

        sg_pass pass = default;
        pass.compute = true;
        pass.label = "gtao_prefilter_depth";
        sg_push_debug_group( "gtao_prefilter_depth" );
        sg_begin_pass( pass );

        sg_apply_pipeline( s_gtao.prefilterPipeline );

        sg_bindings bindings = default;
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_out_depth0] = s_gtao.prefilterMipStorageView[0];
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_out_depth1] = s_gtao.prefilterMipStorageView[1];
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_out_depth2] = s_gtao.prefilterMipStorageView[2];
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_out_depth3] = s_gtao.prefilterMipStorageView[3];
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_out_depth4] = s_gtao.prefilterMipStorageView[4];
        bindings.views[PrefilterDepthSh.VIEW_gtao_prefilter_depth_tex_src_depth] = s_gtao.linearDepthSampleView;
        bindings.samplers[PrefilterDepthSh.SMP_gtao_prefilter_depth_smp_src_depth] = s_gtao.pointSampler;
        sg_apply_bindings( bindings );

        sg_apply_uniforms( PrefilterDepthSh.UB_gtao_prefilter_depth_ub_gtao, SG_RANGE( ref consts ) );

        // 16x16 destination pixels per workgroup (8x8 threads x 2x2 per
        // thread). Round up so partially-covered groups still execute.
        int groupsX = ( viewportWidth + 15 ) / 16;
        int groupsY = ( viewportHeight + 15 ) / 16;
        sg_dispatch( groupsX, groupsY, 1 );

        sg_end_pass();
        sg_pop_debug_group();
    }

    // Dispatch the MainPass compute. Per-pixel: reconstructs the
    // view-space normal in-place from depth derivatives, generates Hilbert
    // + R2 spatial noise (NoiseIndex = 0, no TAA), runs the XeGTAO slice
    // trace against the prefiltered depth chain. Writes the noisy AO term to
    // `noisy0Image` and the packed edges to `edgesImage`. Must be called after
    // PrefilterDepth has populated the prefiltered chain. No-op without compute.
    public static void ComputeNoisyResult( in Mat4 proj, int viewportWidth, int viewportHeight )
    {
        if ( !s_gtao.computeSupported )
        {
            return;
        }
        if ( s_gtao.noisy0Image.id == 0 || s_gtao.edgesImage.id == 0 || s_gtao.prefilterDepthImage.id == 0 )
        {
            SLog.Error( "[gtao/error] ComputeNoisyResult called before ResizeGTAO succeeded", "box3d" );
            return;
        }

        GtaoUboInputs inputs = ComputeUboInputs( proj, viewportWidth, viewportHeight );
        MainPassSh.gtao_main_pass_ub_gtao_t consts = MakeMainPassUbo( inputs );

        sg_pass pass = default;
        pass.compute = true;
        pass.label = "gtao_main_pass";
        sg_push_debug_group( "gtao_main_pass" );
        sg_begin_pass( pass );

        sg_apply_pipeline( s_gtao.mainPassPipeline );

        sg_bindings bindings = default;
        // MainPass writes the raw noisy term into noisy0 (the first ping-pong
        // target). The Denoise dispatches that follow chain noisy0 -> noisy1
        // -> noisy0 -> result. tex_raw_depth is the full-res linearDepth.
        bindings.views[MainPassSh.VIEW_gtao_main_pass_out_noisy_ao] = s_gtao.noisy0StorageView;
        bindings.views[MainPassSh.VIEW_gtao_main_pass_out_edges] = s_gtao.edgesStorageView;
        bindings.views[MainPassSh.VIEW_gtao_main_pass_tex_raw_depth] = s_gtao.linearDepthSampleView;
        bindings.views[MainPassSh.VIEW_gtao_main_pass_tex_prefilter_depth] = s_gtao.prefilterChainSampleView;
        bindings.samplers[MainPassSh.SMP_gtao_main_pass_smp_point_clamp] = s_gtao.pointSampler;
        sg_apply_bindings( bindings );

        sg_apply_uniforms( MainPassSh.UB_gtao_main_pass_ub_gtao, SG_RANGE( ref consts ) );

        // 8x8 numthreads, 1 destination pixel per thread. Round up so the
        // partially-covered groups still execute, the shader's
        // bounds-guarded early-out skips OOB threads.
        int groupsX = ( viewportWidth + 7 ) / 8;
        int groupsY = ( viewportHeight + 7 ) / 8;
        sg_dispatch( groupsX, groupsY, 1 );

        sg_end_pass();
        sg_pop_debug_group();
    }

    // Helper for Denoise, one of the near-identical dispatches.
    // `srcSample` is the texture view of the noisy AO source, `dstStorage`
    // is the storage_image view of the destination. `finalApply` controls
    // the XE_GTAO_OCCLUSION_TERM_SCALE rescale on store. Each dispatch
    // opens its own compute pass so sokol can insert the
    // storage_image -> sampled-texture barrier between adjacent passes.
    private static void runDenoiseDispatch( ref DenoiseSh.gtao_denoise_ub_gtao_t consts, sg_view srcSample, sg_view dstStorage,
                                            bool finalApply, string label )
    {
        sg_pass pass = default;
        pass.compute = true;
        pass.label = label;
        sg_push_debug_group( label );
        sg_begin_pass( pass );

        sg_apply_pipeline( s_gtao.denoisePipeline );

        sg_bindings bindings = default;
        bindings.views[DenoiseSh.VIEW_gtao_denoise_out_ao] = dstStorage;
        bindings.views[DenoiseSh.VIEW_gtao_denoise_tex_edges] = s_gtao.edgesSampleView;
        bindings.views[DenoiseSh.VIEW_gtao_denoise_tex_noisy_ao] = srcSample;
        bindings.samplers[DenoiseSh.SMP_gtao_denoise_smp_point_clamp] = s_gtao.pointSampler;
        sg_apply_bindings( bindings );

        sg_apply_uniforms( DenoiseSh.UB_gtao_denoise_ub_gtao, SG_RANGE( ref consts ) );

        DenoiseSh.gtao_denoise_ub_denoise_t apply = default;
        apply.FinalApply = finalApply ? 1 : 0;
        sg_apply_uniforms( DenoiseSh.UB_gtao_denoise_ub_denoise, SG_RANGE( ref apply ) );

        // 8x8 numthreads, 2 horizontal pixels per thread -> 16x8 destination
        // pixels per workgroup. Deviates from Esoterica's (W+7)/8 dispatch
        // sizing (which over-covers by 2x, the surplus threads write OOB,
        // silent no-op in D3D11/Vulkan/Metal compute). The visible output
        // is the same.
        int groupsX = ( s_gtao.width + 15 ) / 16;
        int groupsY = ( s_gtao.height + 7 ) / 8;
        sg_dispatch( groupsX, groupsY, 1 );

        sg_end_pass();
        sg_pop_debug_group();
    }

    // Dispatch the cross-bilateral denoise. Runs N = params.denoisePassCount
    // dispatches total: (N - 1) intermediates that ping-pong noisy0 <-> noisy1
    // with finalApply = 0, then one final dispatch with finalApply = 1 that
    // rescales by XE_GTAO_OCCLUSION_TERM_SCALE (1.5) and writes `result`. At
    // N = 1 only the final dispatch runs and reads noisy0 directly.
    //
    // Must be called after ComputeNoisyResult(). This is the last GTAO
    // dispatch and lit shaders can sample `result` via GetAOResultSampleView
    // right after. No-op without compute.
    public static void Denoise( in Mat4 proj, int viewportWidth, int viewportHeight )
    {
        if ( !s_gtao.computeSupported )
        {
            return;
        }
        if ( s_gtao.noisy0Image.id == 0 || s_gtao.noisy1Image.id == 0 || s_gtao.resultImage.id == 0 || s_gtao.edgesImage.id == 0 )
        {
            SLog.Error( "[gtao/error] Denoise called before ResizeGTAO succeeded", "box3d" );
            return;
        }

        GtaoUboInputs inputs = ComputeUboInputs( proj, viewportWidth, viewportHeight );
        DenoiseSh.gtao_denoise_ub_gtao_t consts = MakeDenoiseUbo( inputs );

        int passCount = s_gtao.params_.denoisePassCount;
        if ( passCount < 1 )
        {
            passCount = 1;
        }
        if ( passCount > GTAO_MAX_DENOISE_PASSES )
        {
            passCount = GTAO_MAX_DENOISE_PASSES;
        }

        sg_view src = s_gtao.noisy0SampleView;
        sg_view dst = s_gtao.noisy1StorageView;
        sg_view srcAlt = s_gtao.noisy1SampleView;
        sg_view dstAlt = s_gtao.noisy0StorageView;

        for ( int i = 0; i < passCount - 1; ++i )
        {
            runDenoiseDispatch( ref consts, src, dst, false, k_intermediateLabels[i] );
            sg_view tmpS = src;
            src = srcAlt;
            srcAlt = tmpS;
            sg_view tmpD = dst;
            dst = dstAlt;
            dstAlt = tmpD;
        }
        runDenoiseDispatch( ref consts, src, s_gtao.resultStorageView, true, "gtao_denoise_final" );
    }
}
