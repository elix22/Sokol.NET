// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/tone_map.h + tone_map.c.
// AgX tonemap pass: resolved HDR scene color -> display-encoded LDR target.

using static Sokol.SG.sg_backend;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_face_winding;
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_wrap;
using static tonemap_shader_cs_tonemap.Shaders;

namespace Box3DSamples;

public static unsafe partial class ToneMap
{
    // Two slots cover the only realistic divergence, the swapchain target
    // (has depth attachment from sokol_app's default) and the offscreen test
    // target (color only, no depth). Hitting this cap means a third
    // color/depth pair showed up. Raise it (and probably ask why).
    private const int TONEMAP_MAX_PIPELINES = 2;

    private struct ToneMapPipeline
    {
        public sg_pixel_format colorFormat;
        public sg_pixel_format depthFormat;
        public sg_pipeline pipeline;
    }

    private struct ToneMapState
    {
        public sg_shader shader;
        public sg_sampler sampler;
        public int pipelineCount;
        public bool ready;
    }

    private static ToneMapState s_tm;
    private static readonly ToneMapPipeline[] s_tmPipelines = new ToneMapPipeline[TONEMAP_MAX_PIPELINES];

    private static sg_pipeline ensurePipeline(sg_pixel_format colorFormat, sg_pixel_format depthFormat)
    {
        for (int i = 0; i < s_tm.pipelineCount; ++i)
        {
            if (s_tmPipelines[i].colorFormat == colorFormat && s_tmPipelines[i].depthFormat == depthFormat)
            {
                return s_tmPipelines[i].pipeline;
            }
        }
        if (s_tm.pipelineCount >= TONEMAP_MAX_PIPELINES)
        {
            SLog.Error(CFormat.Format("tonemap: pipeline cache exhausted (max %d format pairs)", TONEMAP_MAX_PIPELINES), "box3d");
            sg_pipeline empty = default;
            return empty;
        }

        sg_pipeline_desc pdesc = default;
        pdesc.shader = s_tm.shader;
        pdesc.colors[0].pixel_format = colorFormat;
        // color_count isn't inferred from a single non-NONE entry, has to be
        // explicit (cf. MEMORY note on MRT color_count gotcha).
        pdesc.color_count = 1;
        // Depth format mirrors the target's depth attachment (or NONE) so
        // sokol's pipeline-vs-attachment validation is happy. Write/compare
        // are off either way, the tonemap is depth-blind.
        pdesc.depth.pixel_format = depthFormat;
        pdesc.depth.write_enabled = false;
        pdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        pdesc.cull_mode = SG_CULLMODE_NONE;
        pdesc.face_winding = SG_FACEWINDING_CCW;
        pdesc.sample_count = 1;
        pdesc.label = "tonemap_pipeline";

        sg_pipeline pip = sg_make_pipeline(in pdesc);
        s_tmPipelines[s_tm.pipelineCount].colorFormat = colorFormat;
        s_tmPipelines[s_tm.pipelineCount].depthFormat = depthFormat;
        s_tmPipelines[s_tm.pipelineCount].pipeline = pip;
        ++s_tm.pipelineCount;
        return pip;
    }

    public static void InitToneMap()
    {
        s_tm.shader = sg_make_shader(tonemap_prog_shader_desc(sg_query_backend()));

        sg_sampler_desc sdesc = default;
        sdesc.min_filter = SG_FILTER_LINEAR;
        sdesc.mag_filter = SG_FILTER_LINEAR;
        sdesc.mipmap_filter = SG_FILTER_NEAREST;
        sdesc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.wrap_w = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.label = "tonemap_sampler";
        s_tm.sampler = sg_make_sampler(in sdesc);

        s_tm.ready = true;
    }

    public static void ShutdownToneMap()
    {
        if (!s_tm.ready)
        {
            return;
        }
        for (int i = 0; i < s_tm.pipelineCount; ++i)
        {
            sg_destroy_pipeline(s_tmPipelines[i].pipeline);
            s_tmPipelines[i].pipeline.id = 0;
            s_tmPipelines[i].colorFormat = SG_PIXELFORMAT_NONE;
            s_tmPipelines[i].depthFormat = SG_PIXELFORMAT_NONE;
        }
        s_tm.pipelineCount = 0;
        sg_destroy_sampler(s_tm.sampler);
        sg_destroy_shader(s_tm.shader);
        s_tm.ready = false;
    }

    // Encodes one fullscreen AgX pass into the currently-open render pass.
    public static void SubmitToneMap(sg_view sceneColorView, sg_pixel_format outputColorFormat, sg_pixel_format outputDepthFormat,
        float ev, float saturation)
    {
        if (!s_tm.ready)
        {
            return;
        }
        sg_pipeline pip = ensurePipeline(outputColorFormat, outputDepthFormat);
        if (pip.id == 0)
        {
            return;
        }

        sg_apply_pipeline(pip);

        sg_bindings bindings = default;
        bindings.views[VIEW_tonemap_tex_scene] = sceneColorView;
        bindings.samplers[SMP_tonemap_smp_scene] = s_tm.sampler;
        sg_apply_bindings(in bindings);

        sg_backend backend = sg_query_backend();
        float uvYSign = (backend == SG_BACKEND_GLCORE || backend == SG_BACKEND_GLES3) ? 1.0f : -1.0f;

        tonemap_ub_tonemap_t ub = default;
        ub.prms = MakeVec4(ev, uvYSign, saturation, 0.0f);
        sg_apply_uniforms(UB_tonemap_ub_tonemap, new sg_range { ptr = &ub, size = (nuint)sizeof(tonemap_ub_tonemap_t) });

        sg_draw(0, 3, 1);
    }
}
