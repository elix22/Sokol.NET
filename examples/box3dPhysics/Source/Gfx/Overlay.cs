// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/overlay.h / overlay.c.
// Overlay pipeline for lines and points, submitted in the post-tone map pass.
// The overlay enums (OverlayOcclusionMode, OverlayThicknessUnit, TransparentShadowCast) live in GfxUtility.cs.
//
// Owns two pipelines (overlay_line, overlay_point), two per-frame instance
// arenas, and the upload-side storage buffers. The renderer wires the
// per-frame reset and the draw call.
//
// Pass placement: the renderer calls OverlaySubmit in the post-tone map
// pass, the same swap chain (or offscreen test) pass that AgX tone map and
// the highlight outline write to, after both and before sg_end_pass. So
// overlay fragments are display-referred: a submitted color reaches the
// screen verbatim, NOT run through exposure + AgX. This keeps debug
// overlays consistent with the text labels (also post-tone map) and
// makes their colors WYSIWYG. The target is single-sample, the line/point
// shaders carry their own SDF coverage AA, so MSAA isn't needed.
//
// Depth-test = ALWAYS (depth-write off), the fragment shader samples the
// GTAO linear-depth pre-pass for the DIM / DASHED / HIDE occlusion-mode
// branches. Pipelines are created lazily per output format pair (the
// post-tone map target's format isn't known until submit).

using static Sokol.SG.sg_blend_factor;
using static Sokol.SG.sg_blend_op;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_index_type;
using LineSh = line_shader_cs_overlay_line.Shaders;
using PointSh = point_shader_cs_overlay_point.Shaders;
#if WEB || __ANDROID__
using static Box3DSamples.WebInstancing;
using static Sokol.SG.sg_vertex_format;
using LineWebSh = line_web_shader_cs_overlay_line.Shaders;
using PointWebSh = point_web_shader_cs_overlay_point.Shaders;
#endif

namespace Box3DSamples;

public static unsafe partial class Overlay
{
    private const int MAX_LINES = 65536;
    private const int MAX_POINTS = 65536;

    // The overlay draws into the post-tone map target (swap chain or the offscreen
    // test target). Two slots cover both. The swap chain (has a depth
    // attachment) and the color-only offscreen target. Mirrors tonemap.c's
    // cache. Hitting the cap means a third color/depth pair appeared.
    private const int OVERLAY_MAX_PIPELINES = 2;

    // C: the alignment of the instance structs (all float4 / uint4 members).
    private const nuint INSTANCE_ALIGN = 16;

    private struct PipelineSlot
    {
        public sg_pixel_format colorFormat;
        public sg_pixel_format depthFormat;
        public sg_pipeline linePipeline;
        public sg_pipeline pointPipeline;
    }

    private struct OverlayState
    {
        public Arena lineArena;
        public Arena pointArena;

        public LineSh.overlay_line_line_instance_t* lineBase;
        public PointSh.overlay_point_point_instance_t* pointBase;
        public int lineCount;
        public int pointCount;

        public sg_shader lineShader;
        public sg_shader pointShader;

        // Pipelines are created lazily per (color, depth) output-format pair.
        // The post-tone map target's format isn't known at init time.
        public int pipelineCount;

        public sg_buffer lineInstBuf;
        public sg_buffer pointInstBuf;
        public sg_view lineInstView;
        public sg_view pointInstView;
#if WEB || __ANDROID__
        // the R32F linear depth is not filterable on WebGL2 (without OES_texture_float_linear): read at texel centers
        public sg_sampler depthSampler;
#endif

        public bool ready;
    }

    private static OverlayState s_overlay;
    private static readonly PipelineSlot[] s_overlayPipelines = new PipelineSlot[OVERLAY_MAX_PIPELINES];

    // The generated instance structs keep `flags` (uint4) as a private fixed
    // array, it is always the last 16 bytes of the struct.
    private static uint* LineFlags(LineSh.overlay_line_line_instance_t* inst)
    {
        return (uint*)((byte*)inst + sizeof(LineSh.overlay_line_line_instance_t) - 4 * sizeof(uint));
    }

    private static uint* PointFlags(PointSh.overlay_point_point_instance_t* inst)
    {
        return (uint*)((byte*)inst + sizeof(PointSh.overlay_point_point_instance_t) - 4 * sizeof(uint));
    }

    private static uint PackThicknessFlag(OverlayThicknessUnit unit)
    {
        return (unit == OVERLAY_THICKNESS_WORLD) ? 1u : 0u;
    }

    private static uint PackOcclusionFlag(OverlayOcclusionMode mode)
    {
        switch (mode)
        {
            case OVERLAY_OCCLUSION_DIM:
                return 1u;
            case OVERLAY_OCCLUSION_DASHED:
                return 2u;
            case OVERLAY_OCCLUSION_HIDE: /* fallthrough */
            default:
                return 0u;
        }
    }

    private static Vec4 Premultiply(Vec4 c)
    {
        return MakeVec4(c.x * c.w, c.y * c.w, c.z * c.w, c.w);
    }

    private static void ApplyPremultipliedBlend(ref sg_pipeline_desc pdesc)
    {
        pdesc.colors[0].blend.enabled = true;
        pdesc.colors[0].blend.src_factor_rgb = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_rgb = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_rgb = SG_BLENDOP_ADD;
        pdesc.colors[0].blend.src_factor_alpha = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_alpha = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_alpha = SG_BLENDOP_ADD;
    }

    // Lazily create (and cache) the line + point pipelines for one output
    // format pair. Mirrors tonemap.c::ensurePipeline. The overlay draws
    // post-tonemap into the swapchain or an offscreen test target, both
    // single-sample, so sample_count is fixed at 1. The line/point shaders
    // carry their own SDF coverage AA. Returns false (and logs) if the cache
    // is full.
    private static bool EnsurePipelines(sg_pixel_format colorFormat, sg_pixel_format depthFormat, out sg_pipeline outLine,
        out sg_pipeline outPoint)
    {
        for (int i = 0; i < s_overlay.pipelineCount; ++i)
        {
            if (s_overlayPipelines[i].colorFormat == colorFormat && s_overlayPipelines[i].depthFormat == depthFormat)
            {
                outLine = s_overlayPipelines[i].linePipeline;
                outPoint = s_overlayPipelines[i].pointPipeline;
                return true;
            }
        }
        if (s_overlay.pipelineCount >= OVERLAY_MAX_PIPELINES)
        {
            SLog.Error(CFormat.Format("[overlay] pipeline cache exhausted (max %d format pairs)", OVERLAY_MAX_PIPELINES), "box3d");
            outLine = default;
            outPoint = default;
            return false;
        }

        // Line pipeline
        sg_pipeline_desc linePdesc = default;
        linePdesc.shader = s_overlay.lineShader;
        // No VBO / no IBO, VS expands six vertices per instance from
        // gl_VertexIndex. Default layout (no attrs declared) is correct.
        linePdesc.index_type = SG_INDEXTYPE_NONE;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref linePdesc, 0, sizeof(LineSh.overlay_line_line_instance_t), LineWebSh.ATTR_overlay_line_prog_inst_a, 4);
        linePdesc.layout.attrs[LineWebSh.ATTR_overlay_line_prog_inst_flags].format = SG_VERTEXFORMAT_UINT4;
#endif
        linePdesc.cull_mode = SG_CULLMODE_NONE;
        linePdesc.colors[0].pixel_format = colorFormat;
        linePdesc.color_count = 1;
        // Premultiplied-alpha blend. CPU side premultiplies color.rgb by .a.
        ApplyPremultipliedBlend(ref linePdesc);
        // Depth-blind: compare ALWAYS, write off. pixel_format still has to
        // match the target's depth attachment (or NONE) for sokol's validation.
        linePdesc.depth.pixel_format = depthFormat;
        linePdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        linePdesc.depth.write_enabled = false;
        linePdesc.sample_count = 1;
        linePdesc.label = "overlay_line_pipeline";
        sg_pipeline linePip = sg_make_pipeline(linePdesc);

        // Point pipeline
        sg_pipeline_desc pointPdesc = default;
        pointPdesc.shader = s_overlay.pointShader;
        pointPdesc.index_type = SG_INDEXTYPE_NONE;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref pointPdesc, 0, sizeof(PointSh.overlay_point_point_instance_t), PointWebSh.ATTR_overlay_point_prog_inst_p, 3);
        pointPdesc.layout.attrs[PointWebSh.ATTR_overlay_point_prog_inst_flags].format = SG_VERTEXFORMAT_UINT4;
#endif
        pointPdesc.cull_mode = SG_CULLMODE_NONE;
        pointPdesc.colors[0].pixel_format = colorFormat;
        pointPdesc.color_count = 1;
        ApplyPremultipliedBlend(ref pointPdesc);
        pointPdesc.depth.pixel_format = depthFormat;
        pointPdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        pointPdesc.depth.write_enabled = false;
        pointPdesc.sample_count = 1;
        pointPdesc.label = "overlay_point_pipeline";
        sg_pipeline pointPip = sg_make_pipeline(pointPdesc);

        s_overlayPipelines[s_overlay.pipelineCount].colorFormat = colorFormat;
        s_overlayPipelines[s_overlay.pipelineCount].depthFormat = depthFormat;
        s_overlayPipelines[s_overlay.pipelineCount].linePipeline = linePip;
        s_overlayPipelines[s_overlay.pipelineCount].pointPipeline = pointPip;
        ++s_overlay.pipelineCount;

        outLine = linePip;
        outPoint = pointPip;
        return true;
    }

    public static void OverlayInit()
    {
        if (s_overlay.ready)
        {
            return;
        }

        if (ArenaInit(ref s_overlay.lineArena, (nuint)MAX_LINES * (nuint)sizeof(LineSh.overlay_line_line_instance_t)) != 0)
        {
            SLog.Error("[overlay] failed to init line arena", "box3d");
            return;
        }
        if (ArenaInit(ref s_overlay.pointArena, (nuint)MAX_POINTS * (nuint)sizeof(PointSh.overlay_point_point_instance_t)) != 0)
        {
            SLog.Error("[overlay] failed to init point arena", "box3d");
            ArenaShutdown(ref s_overlay.lineArena);
            return;
        }

        // Line instance buffer + shader
#if WEB || __ANDROID__
        s_overlay.lineInstBuf = MakeInstanceBuffer((nuint)MAX_LINES * (nuint)sizeof(LineSh.overlay_line_line_instance_t), "overlay_line_instances");
#else
        sg_buffer_desc lineBufDesc = default;
        lineBufDesc.usage.storage_buffer = true;
        lineBufDesc.usage.stream_update = true;
        lineBufDesc.size = (nuint)MAX_LINES * (nuint)sizeof(LineSh.overlay_line_line_instance_t);
        lineBufDesc.label = "overlay_line_instances";
        s_overlay.lineInstBuf = sg_make_buffer(lineBufDesc);

        sg_view_desc lineViewDesc = default;
        lineViewDesc.storage_buffer.buffer = s_overlay.lineInstBuf;
        lineViewDesc.label = "overlay_line_instances_view";
        s_overlay.lineInstView = sg_make_view(lineViewDesc);
#endif

#if WEB || __ANDROID__
        s_overlay.lineShader = sg_make_shader(LineWebSh.overlay_line_prog_shader_desc(sg_query_backend()));
#else
        s_overlay.lineShader = sg_make_shader(LineSh.overlay_line_prog_shader_desc(sg_query_backend()));
#endif

        // Point instance buffer + shader
#if WEB || __ANDROID__
        s_overlay.pointInstBuf = MakeInstanceBuffer((nuint)MAX_POINTS * (nuint)sizeof(PointSh.overlay_point_point_instance_t), "overlay_point_instances");
#else
        sg_buffer_desc pointBufDesc = default;
        pointBufDesc.usage.storage_buffer = true;
        pointBufDesc.usage.stream_update = true;
        pointBufDesc.size = (nuint)MAX_POINTS * (nuint)sizeof(PointSh.overlay_point_point_instance_t);
        pointBufDesc.label = "overlay_point_instances";
        s_overlay.pointInstBuf = sg_make_buffer(pointBufDesc);

        sg_view_desc pointViewDesc = default;
        pointViewDesc.storage_buffer.buffer = s_overlay.pointInstBuf;
        pointViewDesc.label = "overlay_point_instances_view";
        s_overlay.pointInstView = sg_make_view(pointViewDesc);
#endif

#if WEB || __ANDROID__
        s_overlay.pointShader = sg_make_shader(PointWebSh.overlay_point_prog_shader_desc(sg_query_backend()));
#else
        s_overlay.pointShader = sg_make_shader(PointSh.overlay_point_prog_shader_desc(sg_query_backend()));
#endif

#if WEB || __ANDROID__
        s_overlay.depthSampler = MakeNearestSampler("overlay_depth_sampler");
#endif
        s_overlay.ready = true;
    }

    public static void OverlayShutdown()
    {
        if (!s_overlay.ready)
        {
            return;
        }
        for (int i = 0; i < s_overlay.pipelineCount; ++i)
        {
            sg_destroy_pipeline(s_overlayPipelines[i].linePipeline);
            sg_destroy_pipeline(s_overlayPipelines[i].pointPipeline);
            s_overlayPipelines[i].linePipeline.id = 0;
            s_overlayPipelines[i].pointPipeline.id = 0;
            s_overlayPipelines[i].colorFormat = SG_PIXELFORMAT_NONE;
            s_overlayPipelines[i].depthFormat = SG_PIXELFORMAT_NONE;
        }
        s_overlay.pipelineCount = 0;
        sg_destroy_shader(s_overlay.lineShader);
        s_overlay.lineShader.id = 0;
        sg_destroy_shader(s_overlay.pointShader);
        s_overlay.pointShader.id = 0;
#if WEB || __ANDROID__
        sg_destroy_sampler(s_overlay.depthSampler);
        s_overlay.depthSampler.id = 0;
#endif
        sg_destroy_view(s_overlay.lineInstView);
        s_overlay.lineInstView.id = 0;
        sg_destroy_view(s_overlay.pointInstView);
        s_overlay.pointInstView.id = 0;
        sg_destroy_buffer(s_overlay.lineInstBuf);
        s_overlay.lineInstBuf.id = 0;
        sg_destroy_buffer(s_overlay.pointInstBuf);
        s_overlay.pointInstBuf.id = 0;
        ArenaShutdown(ref s_overlay.lineArena);
        ArenaShutdown(ref s_overlay.pointArena);
        s_overlay.lineBase = null;
        s_overlay.pointBase = null;
        s_overlay.lineCount = 0;
        s_overlay.pointCount = 0;
        s_overlay.ready = false;
    }

    // Reset both per-primitive instance arenas. Called from
    // ResetFrameArena once per frame before any append.
    public static void OverlayResetFrame()
    {
        ArenaReset(ref s_overlay.lineArena);
        ArenaReset(ref s_overlay.pointArena);
        s_overlay.lineBase = null;
        s_overlay.pointBase = null;
        s_overlay.lineCount = 0;
        s_overlay.pointCount = 0;
    }

    // Append an overlay line. Dropped if the arena overflows.
    public static void OverlayAppendLine(b3Vec3 a, b3Vec3 b, Vec4 linearColor, float thickness, OverlayThicknessUnit thicknessUnit,
        OverlayOcclusionMode occlusionMode)
    {
        if (s_overlay.lineCount >= MAX_LINES)
        {
            return;
        }
        var inst = (LineSh.overlay_line_line_instance_t*)ArenaAlloc(ref s_overlay.lineArena,
            (nuint)sizeof(LineSh.overlay_line_line_instance_t), INSTANCE_ALIGN);
        if (inst == null)
        {
            return;
        }
        if (s_overlay.lineCount == 0)
        {
            s_overlay.lineBase = inst;
        }
        s_overlay.lineCount++;

        Vec4 cpremul = Premultiply(linearColor);
        inst->a = MakeVec4(a.x, a.y, a.z, thickness);
        inst->b = MakeVec4(b.x, b.y, b.z, 0.0f);
        inst->color = cpremul;
        uint* flags = LineFlags(inst);
        flags[0] = PackThicknessFlag(thicknessUnit);
        flags[1] = PackOcclusionFlag(occlusionMode);
        flags[2] = 0;
        flags[3] = 0;
    }

    // Append an overlay point. Dropped if the arena overflows.
    public static void OverlayAppendPoint(b3Vec3 p, Vec4 linearColor, float size, OverlayThicknessUnit sizeUnit,
        OverlayOcclusionMode occlusionMode)
    {
        if (s_overlay.pointCount >= MAX_POINTS)
        {
            return;
        }
        var inst = (PointSh.overlay_point_point_instance_t*)ArenaAlloc(ref s_overlay.pointArena,
            (nuint)sizeof(PointSh.overlay_point_point_instance_t), INSTANCE_ALIGN);
        if (inst == null)
        {
            return;
        }
        if (s_overlay.pointCount == 0)
        {
            s_overlay.pointBase = inst;
        }
        s_overlay.pointCount++;

        Vec4 cpremul = Premultiply(linearColor);
        inst->p = MakeVec4(p.x, p.y, p.z, size);
        inst->color = cpremul;
        uint* flags = PointFlags(inst);
        flags[0] = PackThicknessFlag(sizeUnit);
        flags[1] = PackOcclusionFlag(occlusionMode);
        flags[2] = 0;
        flags[3] = 0;
    }

    // Encode line + point draws into the currently-open render pass. The
    // renderer calls this once per frame in the post-tone map pass, after
    // tone map + the highlight outline. No-op if both arenas are empty.
    //
    // width, height: viewport size in pixels (for ub_frame.viewport).
    // view, viewInv, proj, projInv: camera matrices paired with their inverses
    // (produced by the camera alongside the forward matrices). The overlay
    // shaders read view_proj and inv_view_proj from ub_frame, inv_view_proj is
    // built here as viewInv * projInv, no matrix inversion at runtime.
    // cameraPos: world-space camera position
    // time: seconds since InitRenderer, packed into camera_pos.w.
    // linearDepthView: texture view over the R32F linear-depth pre-pass target.
    // linearDepthSampler: matching sampler (existing GetAOLinearSampler reused).
    // colorFormat: pixel format of the pass's color attachment.
    // depthFormat: pixel format of the pass's depth attachment, or
    // SG_PIXELFORMAT_NONE for a color-only target. Both select/build the cached pipeline pair.
    public static void OverlaySubmit(int width, int height, in Mat4 view, in Mat4 viewInv, in Mat4 proj, in Mat4 projInv,
        b3Vec3 cameraPos, float time, sg_view linearDepthView, sg_sampler linearDepthSampler, sg_pixel_format colorFormat,
        sg_pixel_format depthFormat)
    {
        if (!s_overlay.ready)
        {
            return;
        }
        if (s_overlay.lineCount == 0 && s_overlay.pointCount == 0)
        {
            return;
        }

        if (!EnsurePipelines(colorFormat, depthFormat, out sg_pipeline linePipeline, out sg_pipeline pointPipeline))
        {
            return;
        }

        // Build the shared ub_frame data. Both shaders' reflected ub_frame
        // structs have the same layout (declared identically in both .glsl),
        // so one struct populates both via sg_apply_uniforms.
        Mat4 view_proj = MulMM4(proj, view);
        // inv(P*V) = inv(V)*inv(P). The camera builds both inverses from the
        // same parameters as the forward matrices, so this is a single multiply
        // instead of a general 4x4 inversion.
        Mat4 inv_view_proj = MulMM4(viewInv, projInv);
        float w = (float)width;
        float h = (float)height;
        LineSh.overlay_line_ub_frame_t ub = default;
        ub.view = view;
        ub.proj = proj;
        ub.view_proj = view_proj;
        ub.inv_view_proj = inv_view_proj;
        ub.camera_pos = MakeVec4(cameraPos.x, cameraPos.y, cameraPos.z, time);
        ub.viewport = MakeVec4(w, h, w > 0.0f ? 1.0f / w : 0.0f, h > 0.0f ? 1.0f / h : 0.0f);

        // Lines
        if (s_overlay.lineCount > 0)
        {
            sg_range r;
            r.ptr = s_overlay.lineBase;
            r.size = (nuint)s_overlay.lineCount * (nuint)sizeof(LineSh.overlay_line_line_instance_t);
            sg_update_buffer(s_overlay.lineInstBuf, r);

            sg_apply_pipeline(linePipeline);
            sg_bindings b = default;
#if WEB || __ANDROID__
            b.vertex_buffers[0] = s_overlay.lineInstBuf;
            b.views[LineWebSh.VIEW_overlay_line_tex_depth] = linearDepthView;
            b.samplers[LineWebSh.SMP_overlay_line_smp_depth] = s_overlay.depthSampler;
#else
            b.views[LineSh.VIEW_overlay_line_line_instances] = s_overlay.lineInstView;
            b.views[LineSh.VIEW_overlay_line_tex_depth] = linearDepthView;
            b.samplers[LineSh.SMP_overlay_line_smp_depth] = linearDepthSampler;
#endif
            sg_apply_bindings(b);
            sg_apply_uniforms(LineSh.UB_overlay_line_ub_frame,
                new sg_range { ptr = &ub, size = (nuint)sizeof(LineSh.overlay_line_ub_frame_t) });
            sg_draw(0, 6, (uint)s_overlay.lineCount);
        }

        // Points
        if (s_overlay.pointCount > 0)
        {
            sg_range r;
            r.ptr = s_overlay.pointBase;
            r.size = (nuint)s_overlay.pointCount * (nuint)sizeof(PointSh.overlay_point_point_instance_t);
            sg_update_buffer(s_overlay.pointInstBuf, r);

            // Same ub_frame data. The generated _t names differ but the layout
            // matches byte-for-byte (both glsl files declare identical ub_frame).
            PointSh.overlay_point_ub_frame_t pub = *(PointSh.overlay_point_ub_frame_t*)&ub;

            sg_apply_pipeline(pointPipeline);
            sg_bindings b = default;
#if WEB || __ANDROID__
            b.vertex_buffers[0] = s_overlay.pointInstBuf;
            b.views[PointWebSh.VIEW_overlay_point_tex_depth] = linearDepthView;
            b.samplers[PointWebSh.SMP_overlay_point_smp_depth] = s_overlay.depthSampler;
#else
            b.views[PointSh.VIEW_overlay_point_point_instances] = s_overlay.pointInstView;
            b.views[PointSh.VIEW_overlay_point_tex_depth] = linearDepthView;
            b.samplers[PointSh.SMP_overlay_point_smp_depth] = linearDepthSampler;
#endif
            sg_apply_bindings(b);
            sg_apply_uniforms(PointSh.UB_overlay_point_ub_frame,
                new sg_range { ptr = &pub, size = (nuint)sizeof(PointSh.overlay_point_ub_frame_t) });
            sg_draw(0, 6, (uint)s_overlay.pointCount);
        }
    }

    // Per-frame primitive counts
    public static int OverlayLineCount()
    {
        return s_overlay.lineCount;
    }

    public static int OverlayPointCount()
    {
        return s_overlay.pointCount;
    }
}
