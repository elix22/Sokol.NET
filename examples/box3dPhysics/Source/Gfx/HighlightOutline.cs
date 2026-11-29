// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/highlight_outline.h / highlight_outline.c.
// Fullscreen pass that composites hover/select silhouette outlines from the R8 mask.

using static Sokol.SG.sg_blend_factor;
using static Sokol.SG.sg_blend_op;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_face_winding;
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_wrap;
using OutlineSh = highlight_outline_shader_cs_highlight_outline.Shaders;

namespace Box3DSamples;

public struct HighlightParams
{
    public bool enabled;
    public float hoverThicknessPx;
    public float selectThicknessPx;
    // straight (non-premultiplied) linear RGBA, premultiplied inside
    public Vec4 hoverColor;
    public Vec4 selectColor;
}

public static unsafe partial class HighlightOutline
{
    private const int HIGHLIGHT_OUTLINE_MAX_PIPELINES = 2;

    private struct PipelineSlot
    {
        public sg_pixel_format colorFormat;
        public sg_pixel_format depthFormat;
        public sg_pipeline pipeline;
    }

    private struct HighlightOutlineState
    {
        public sg_shader shader;
        public sg_sampler sampler;
        public int pipelineCount;
        public bool ready;
    }

    private static HighlightOutlineState s_ho;
    private static readonly PipelineSlot[] s_hoPipelines = new PipelineSlot[HIGHLIGHT_OUTLINE_MAX_PIPELINES];

    public static HighlightParams GetDefaultHighlightParams()
    {
        HighlightParams p;
        p.enabled = true;
        p.hoverThicknessPx = 1.0f;
        p.selectThicknessPx = 2.0f;
        // Cool cyan for hover at moderate alpha. Warm orange-yellow for select
        // at full alpha. Authored as straight RGBA. Premultiplied in the
        // submit step.
        p.hoverColor = MakeVec4(0.35f, 0.85f, 1.0f, 0.75f);
        p.selectColor = MakeVec4(1.0f, 0.78f, 0.20f, 1.0f);
        return p;
    }

    private static sg_pipeline ensurePipeline(sg_pixel_format colorFormat, sg_pixel_format depthFormat)
    {
        for (int i = 0; i < s_ho.pipelineCount; ++i)
        {
            if (s_hoPipelines[i].colorFormat == colorFormat && s_hoPipelines[i].depthFormat == depthFormat)
            {
                return s_hoPipelines[i].pipeline;
            }
        }
        if (s_ho.pipelineCount >= HIGHLIGHT_OUTLINE_MAX_PIPELINES)
        {
            SLog.Error(CFormat.Format("highlight_outline: pipeline cache exhausted (max %d format pairs)", HIGHLIGHT_OUTLINE_MAX_PIPELINES),
                "box3d");
            sg_pipeline empty = default;
            return empty;
        }

        sg_pipeline_desc pdesc = default;
        pdesc.shader = s_ho.shader;
        pdesc.colors[0].pixel_format = colorFormat;
        pdesc.color_count = 1;
        // Premultiplied-alpha blend over the resolved scene color. ub_pass
        // colors are premultiplied by the C side.
        pdesc.colors[0].blend.enabled = true;
        pdesc.colors[0].blend.src_factor_rgb = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_rgb = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_rgb = SG_BLENDOP_ADD;
        pdesc.colors[0].blend.src_factor_alpha = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_alpha = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_alpha = SG_BLENDOP_ADD;
        pdesc.depth.pixel_format = depthFormat;
        pdesc.depth.write_enabled = false;
        pdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        pdesc.cull_mode = SG_CULLMODE_NONE;
        pdesc.face_winding = SG_FACEWINDING_CCW;
        pdesc.sample_count = 1;
        pdesc.label = "highlight_outline_pipeline";

        sg_pipeline pip = sg_make_pipeline(pdesc);
        s_hoPipelines[s_ho.pipelineCount].colorFormat = colorFormat;
        s_hoPipelines[s_ho.pipelineCount].depthFormat = depthFormat;
        s_hoPipelines[s_ho.pipelineCount].pipeline = pip;
        ++s_ho.pipelineCount;
        return pip;
    }

    public static void InitHighlightOutline()
    {
        if (s_ho.ready)
            return;
        s_ho.shader = sg_make_shader(OutlineSh.highlight_outline_prog_shader_desc(sg_query_backend()));

        // texelFetch reads ignore sampler state, but sokol-gfx still requires a
        // sampler binding for any texture binding. Nearest + clamp. Nothing
        // exotic.
        sg_sampler_desc sdesc = default;
        sdesc.min_filter = SG_FILTER_NEAREST;
        sdesc.mag_filter = SG_FILTER_NEAREST;
        sdesc.mipmap_filter = SG_FILTER_NEAREST;
        sdesc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
        sdesc.label = "highlight_outline_sampler";
        s_ho.sampler = sg_make_sampler(sdesc);

        s_ho.ready = true;
    }

    public static void ShutdownHighlightOutline()
    {
        if (!s_ho.ready)
            return;
        for (int i = 0; i < s_ho.pipelineCount; ++i)
        {
            sg_destroy_pipeline(s_hoPipelines[i].pipeline);
            s_hoPipelines[i].pipeline.id = 0;
            s_hoPipelines[i].colorFormat = SG_PIXELFORMAT_NONE;
            s_hoPipelines[i].depthFormat = SG_PIXELFORMAT_NONE;
        }
        s_ho.pipelineCount = 0;
        sg_destroy_sampler(s_ho.sampler);
        s_ho.sampler.id = 0;
        sg_destroy_shader(s_ho.shader);
        s_ho.shader.id = 0;
        s_ho.ready = false;
    }

    private static Vec4 Premultiply(Vec4 c)
    {
        return MakeVec4(c.x * c.w, c.y * c.w, c.z * c.w, c.w);
    }

    // Submit the outline post-pass against the currently-open render pass (LOAD on color).
    public static void SubmitHighlightOutline(sg_view maskSampleView, sg_pixel_format colorFormat, sg_pixel_format depthFormat,
        in HighlightParams @params)
    {
        if (!s_ho.ready || !@params.enabled)
            return;

        sg_pipeline pip = ensurePipeline(colorFormat, depthFormat);
        if (pip.id == 0)
            return;

        sg_apply_pipeline(pip);

        sg_bindings b = default;
        b.views[OutlineSh.VIEW_highlight_outline_tex_mask] = maskSampleView;
        b.samplers[OutlineSh.SMP_highlight_outline_smp_mask] = s_ho.sampler;
        sg_apply_bindings(b);

        OutlineSh.highlight_outline_ub_pass_t up = default;
        up.hover_color = Premultiply(@params.hoverColor);
        up.select_color = Premultiply(@params.selectColor);
        up.thickness_px = MakeVec4(@params.hoverThicknessPx, @params.selectThicknessPx, 0.0f, 0.0f);
        sg_apply_uniforms(OutlineSh.UB_highlight_outline_ub_pass,
            new sg_range { ptr = &up, size = (nuint)sizeof(OutlineSh.highlight_outline_ub_pass_t) });

        sg_draw(0, 3, 1);
    }
}
