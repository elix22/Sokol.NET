// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/edges.h / edges.c.
//
// Renders per-shape edges for hulls, meshes, and heightfields registered in
// the geometry registry. Same shader / batching for both arenas. Split
// into two submission paths to match the silhouette quality of the
// rest of the scene:
//
// Opaque path (RenderEdgesInMSAA): opaque-arena batches (meshes, heightfields, opaque hulls). Draws inside the caller's
// currently-open MSAA scene pass, picking up the same 4x MSAA as the opaque shapes. Pipeline tracks scene_target's
// color/depth formats and sample_count.
//
// Transparent path (RenderEdgesPostTransparent): transparent-arena batches (just hulls). Opens its own single-sample
// pass against the resolved scene color + GTAO prepass depth, so edges sit on top of the transparent draws that have
// already blended into the resolve. MSAA isn't available here (the resolve already happened), the FS's fwidth-based AA
// does what it can.

using static Sokol.SG.sg_blend_factor;
using static Sokol.SG.sg_blend_op;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_index_type;
using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_store_action;
using EdgeSh = edge_shader_cs_edge.Shaders;
#if WEB || __ANDROID__
using static Box3DSamples.WebInstancing;
using EdgeWebSh = edge_web_shader_cs_edge.Shaders;
#endif

namespace Box3DSamples;

public struct EdgeOverlayParams
{
    public bool enabled;
    public bool showHulls;
    public bool showMeshes;
    public bool showHeightfields;
    public bool showEdgeConvexity;
    public float thicknessPx;
    public float zBias;       // reverse-Z nudge toward camera, ~5e-5 is a good start
    public Vec4 convexColor;  // straight (non-premultiplied) linear RGBA, premultiplied inside
    public Vec4 concaveColor;
    public Vec4 flatColor;
    public float alphaScale;  // multiplies the alpha of every edge color, clamped to 1
}

public static unsafe partial class Edges
{
    // Two pipelines off the same shader:

    // pipelineMsaa: sample_count=SCENE_SAMPLE_COUNT, scene_target color+depth,
    // for the opaque path (drawn inside the open MSAA scene pass).

    // pipelineTransparent: sample_count=1, RGBA16F + SG_PIXELFORMAT_DEPTH, for
    // the transparent path (own pass against resolve + GTAO prepass depth).
    // Note: the edges are not transparent, they are being drawn after transparent
    // shapes, which looks good on transparent hulls.

    // Both share blend (premultiplied alpha) and depth state (GREATER_EQUAL,
    // no write, reverse-Z, the VS adds zBias toward camera).
    private struct EdgesState
    {
        public sg_shader shader;
        public sg_pipeline pipelineMsaa;
        public sg_pipeline pipelineTransparent;
        public bool ready;
#if WEB || __ANDROID__
        // texelFetch sampler for the endpoint data textures
        public sg_sampler endpointSampler;
#endif
    }

    private static EdgesState s_edges;

    public static EdgeOverlayParams GetDefaultEdgeParams()
    {
        EdgeOverlayParams p;
        p.enabled = true;
        p.showHulls = true;
        p.showMeshes = true;
        p.showHeightfields = true;
        p.showEdgeConvexity = false;
        p.thicknessPx = 1.5f;
        p.zBias = 1.0e-6f;
        p.convexColor = MakeVec4(0.1f, 0.8f, 0.1f, 0.75f);
        p.concaveColor = MakeVec4(0.8f, 0.10f, 0.10f, 0.75f);
        p.flatColor = MakeVec4(0.6f, 0.6f, 0.6f, 0.2f);
        p.alphaScale = 1.0f;
        return p;
    }

    private static void ApplyCommonPipelineState(ref sg_pipeline_desc p)
    {
        p.shader = s_edges.shader;
#if WEB || __ANDROID__
        // the geom instance stream is the only vertex buffer (slot 0), the VS expands 6 vertices per edge
        AddInstanceAttrs(ref p, 0, sizeof(EdgeSh.edge_geom_instance_t), EdgeWebSh.ATTR_edge_edge_overlay_inst_xform_row0, 6);
#endif
        p.index_type = SG_INDEXTYPE_NONE;
        p.cull_mode = SG_CULLMODE_NONE;
        p.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        p.color_count = 1;
        p.colors[0].blend.enabled = true;
        p.colors[0].blend.src_factor_rgb = SG_BLENDFACTOR_ONE;
        p.colors[0].blend.dst_factor_rgb = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        p.colors[0].blend.op_rgb = SG_BLENDOP_ADD;
        p.colors[0].blend.src_factor_alpha = SG_BLENDFACTOR_ONE;
        p.colors[0].blend.dst_factor_alpha = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        p.colors[0].blend.op_alpha = SG_BLENDOP_ADD;
        p.depth.compare = SG_COMPAREFUNC_GREATER_EQUAL;
        p.depth.write_enabled = false;
    }

    public static void InitEdges()
    {
        if (s_edges.ready)
        {
            return;
        }
#if WEB || __ANDROID__
        s_edges.shader = sg_make_shader(EdgeWebSh.edge_edge_overlay_shader_desc(sg_query_backend()));
        s_edges.endpointSampler = MakeNearestSampler("edge_endpoint_sampler");
#else
        s_edges.shader = sg_make_shader(EdgeSh.edge_edge_overlay_shader_desc(sg_query_backend()));
#endif

        // MSAA pipeline, depth format mirrors the scene target's MSAA depth
        // attachment (env.defaults.depth_format).
        sg_pipeline_desc msaaPdesc = default;
        ApplyCommonPipelineState(ref msaaPdesc);
        msaaPdesc.depth.pixel_format = GetSceneTargetDepthFormat();
        msaaPdesc.sample_count = SceneTarget.SCENE_SAMPLE_COUNT;
        msaaPdesc.label = "edge_overlay_pipeline_msaa";
        s_edges.pipelineMsaa = sg_make_pipeline(msaaPdesc);

        // Transparent pipeline, single-sample, depth matches the GTAO prepass attachment
        // (SG_PIXELFORMAT_DEPTH) that the post-resolve pass binds.
        sg_pipeline_desc xpPdesc = default;
        ApplyCommonPipelineState(ref xpPdesc);
        xpPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        xpPdesc.sample_count = 1;
        xpPdesc.label = "edge_overlay_pipeline_transparent";
        s_edges.pipelineTransparent = sg_make_pipeline(xpPdesc);

        s_edges.ready = true;
    }

    public static void ShutdownEdges()
    {
        if (!s_edges.ready)
        {
            return;
        }
        sg_destroy_pipeline(s_edges.pipelineTransparent);
        s_edges.pipelineTransparent.id = 0;
        sg_destroy_pipeline(s_edges.pipelineMsaa);
        s_edges.pipelineMsaa.id = 0;
        sg_destroy_shader(s_edges.shader);
        s_edges.shader.id = 0;
#if WEB || __ANDROID__
        sg_destroy_sampler(s_edges.endpointSampler);
        s_edges.endpointSampler.id = 0;
#endif
        s_edges.ready = false;
    }

    private static Vec4 Premultiply(Vec4 c, float alphaScale)
    {
        float a = c.w * alphaScale;
        a = a < 1.0f ? a : 1.0f;
        return MakeVec4(c.x * a, c.y * a, c.z * a, a);
    }

    // Per-batch policy: does the toggle want this batch drawn at all?
    private static bool IsBatchEnabled(in MeshEdgeBatch b, in EdgeOverlayParams p)
    {
        switch (b.kind)
        {
            case MESH_KIND_HULL:
                // Hull edges on every hull, opaque and transparent. Opaque hulls
                // pick up MSAA in the scene pass, transparent ones draw post-resolve.
                return p.showHulls;
            case MESH_KIND_MESH:
                return p.showMeshes;
            case MESH_KIND_HEIGHTFIELD:
                return p.showHeightfields;
            case MESH_KIND_UNKNOWN:
            default:
                return false;
        }
    }

    // Pack ub_frame + ub_pass + select pipeline + iterate batches. When
    // `ArenaFilter` is ARENA_FILTER_BOTH, iterates every surviving batch
    // and picks the matching instance view per batch (used by the MSAA path
    // during the "transparent edges in MSAA pass" experiment). Otherwise restricts to
    // the matching arena.
    private enum ArenaFilter
    {
        ARENA_FILTER_OPAQUE_ONLY = 0,
        ARENA_FILTER_TRANSPARENT_ONLY,
        ARENA_FILTER_BOTH,
    }

    private static void SubmitBatches(int width, int height, in Mat4 view, in Mat4 proj, sg_pipeline pip, sg_view opaqueInstanceView,
        sg_view transparentInstanceView, ArenaFilter arenaFilter, in EdgeOverlayParams @params)
    {
        sg_apply_pipeline(pip);

        EdgeSh.edge_ub_frame_t uf = default;
        uf.view_proj = MulMM4(proj, view);
        uf.viewport =
            MakeVec4((float)width, (float)height, width > 0 ? 1.0f / (float)width : 0.0f, height > 0 ? 1.0f / (float)height : 0.0f);
        sg_apply_uniforms(EdgeSh.UB_edge_ub_frame, new sg_range { ptr = &uf, size = (nuint)sizeof(EdgeSh.edge_ub_frame_t) });

        // Mesh and heightfield edges color by convexity (or collapse to flat when
        // convexity coloring is off). Hull edges ignore convexity and always draw
        // in the hard-coded hull color, so every class maps to it. Pass colors are
        // shared across a draw, so select per batch kind inside the loop.
        EdgeSh.edge_ub_pass_t passMesh = default;
        if (@params.showEdgeConvexity)
        {
            passMesh.convex_color = Premultiply(@params.convexColor, @params.alphaScale);
            passMesh.concave_color = Premultiply(@params.concaveColor, @params.alphaScale);
            passMesh.flat_color = Premultiply(@params.flatColor, @params.alphaScale);
        }
        else
        {
            Vec4 flat = Premultiply(@params.flatColor, @params.alphaScale);
            passMesh.convex_color = flat;
            passMesh.concave_color = flat;
            passMesh.flat_color = flat;
        }

        EdgeSh.edge_ub_pass_t passHull = default;

        Vec4 hullEdgeColor = MakeVec4(0.5f, 0.5f, 0.5f, 0.5f);
        Vec4 hull = Premultiply(hullEdgeColor, @params.alphaScale);
        passHull.convex_color = hull;
        passHull.concave_color = hull;
        passHull.flat_color = hull;

        sg_view currentEdgeView = new sg_view { id = SG_INVALID_ID };
        sg_view currentInstView = new sg_view { id = SG_INVALID_ID };
        int currentPassKind = -1; // -1 none, 0 mesh colors, 1 hull color

        int batchCount = GetMeshEdgeBatchCount();
        for (int i = 0; i < batchCount; ++i)
        {
            MeshEdgeBatch b = GetMeshEdgeBatch(i);
            if (arenaFilter == ArenaFilter.ARENA_FILTER_OPAQUE_ONLY && b.isTransparent)
            {
                continue;
            }
            if (arenaFilter == ArenaFilter.ARENA_FILTER_TRANSPARENT_ONLY && b.isTransparent == false)
            {
                continue;
            }
            if (b.instanceCount <= 0)
            {
                continue;
            }
            if (b.edgeCount <= 0)
            {
                continue;
            }
            if (IsBatchEnabled(b, @params) == false)
            {
                continue;
            }

            int passKind = (b.kind == MESH_KIND_HULL) ? 1 : 0;
            if (passKind != currentPassKind)
            {
                if (passKind == 1)
                {
                    sg_apply_uniforms(EdgeSh.UB_edge_ub_pass, new sg_range { ptr = &passHull, size = (nuint)sizeof(EdgeSh.edge_ub_pass_t) });
                }
                else
                {
                    sg_apply_uniforms(EdgeSh.UB_edge_ub_pass, new sg_range { ptr = &passMesh, size = (nuint)sizeof(EdgeSh.edge_ub_pass_t) });
                }
                currentPassKind = passKind;
            }

#if WEB || __ANDROID__
            // the batch's first instance is a vertex buffer offset, so every batch rebinds
            {
                sg_bindings bnd = default;
                bnd.vertex_buffers[0] = b.isTransparent ? GetTransparentMeshInstanceBuffer() : GetMeshInstanceBuffer();
                bnd.vertex_buffer_offsets[0] = b.firstInstance * sizeof(EdgeSh.edge_geom_instance_t);
                bnd.views[EdgeWebSh.VIEW_edge_edge_endpoints] = b.edgeStorageView;
                bnd.samplers[EdgeWebSh.SMP_edge_smp_endpoints] = s_edges.endpointSampler;
                sg_apply_bindings(bnd);
            }
#else
            sg_view instView = b.isTransparent ? transparentInstanceView : opaqueInstanceView;
            if (instView.id != currentInstView.id || b.edgeStorageView.id != currentEdgeView.id)
            {
                sg_bindings bnd = default;
                bnd.views[EdgeSh.VIEW_edge_geom_instances] = instView;
                bnd.views[EdgeSh.VIEW_edge_edge_endpoints] = b.edgeStorageView;
                sg_apply_bindings(bnd);
                currentInstView = instView;
                currentEdgeView = b.edgeStorageView;
            }
#endif

            EdgeSh.edge_ub_draw_t ud = default;
            ud.inst_base[0] = b.firstInstance;
            ud.edge_params = MakeVec4(@params.thicknessPx, @params.zBias, 0.0f, 0.0f);
            sg_apply_uniforms(EdgeSh.UB_edge_ub_draw, new sg_range { ptr = &ud, size = (nuint)sizeof(EdgeSh.edge_ub_draw_t) });

            sg_draw(0, (uint)(6 * b.edgeCount), (uint)b.instanceCount);
        }
    }

    // Cheap pre-walk to avoid issuing pipeline / bindings / uniforms when no
    // batch survives the filter.
    private static bool DoesAnyBatchSurvive(ArenaFilter arenaFilter, in EdgeOverlayParams @params)
    {
        int batchCount = GetMeshEdgeBatchCount();
        for (int i = 0; i < batchCount; ++i)
        {
            MeshEdgeBatch b = GetMeshEdgeBatch(i);
            if (arenaFilter == ArenaFilter.ARENA_FILTER_OPAQUE_ONLY && b.isTransparent)
                continue;
            if (arenaFilter == ArenaFilter.ARENA_FILTER_TRANSPARENT_ONLY && !b.isTransparent)
                continue;
            if (b.instanceCount <= 0)
                continue;
            if (b.edgeCount <= 0)
                continue;
            if (IsBatchEnabled(b, @params))
                return true;
        }
        return false;
    }

    // When true, the MSAA path draws BOTH opaque AND transparent edge batches, so
    // transparent-hull edges also pick up 4x MSAA at the cost of the translucent body
    // blending over them post-resolve.
    // Result: rendering transparent hulls after their edges yields jaggies
    private const bool EDGES_MSAA_INCLUDES_TRANSPARENT = false;

    // Mirror experiment: route ALL edge batches (opaque-arena meshes /
    // heightfields as well as the transparent-arena hulls) through the
    // post-resolve transparent path and skip the MSAA submission entirely.
    // Edges lose 4x MSAA (they fall back to fwidth-based fragment AA) but
    // they're guaranteed crisp on top of everything, including transparent
    // hulls.
    // Result: rendering edges for opaque meshes after MSAA resolve yields jaggies
    // probably due to inconsistent AA on the edges and the MSAA opaque geometry.
    private const bool EDGES_TRANSPARENT_INCLUDES_OPAQUE = false;

    // Conclusion: the split edge rendering is worth it. Must keep.
    // (C: #error when both experiments are on; they are mutually exclusive.)

    // Draw edge batches into the caller's currently-open render pass. The pass
    // must be the MSAA scene pass (sceneTargetAttachments), the pipeline
    // matches its color format (RGBA16F), depth format (sceneTargetDepthFormat),
    // and sample_count (4).
    public static void RenderEdgesInMSAA(int width, int height, in Mat4 view, in Mat4 proj, sg_view opaqueInstanceView,
        sg_view transparentInstanceView, in EdgeOverlayParams @params)
    {
        if (!s_edges.ready || !@params.enabled)
        {
            return;
        }

        // Experiment drawing all edges after transparent shapes with no MSAA
#pragma warning disable CS0162 // unreachable code: compile-time experiment switches, as in C
        if (EDGES_TRANSPARENT_INCLUDES_OPAQUE)
        {
            return;
        }

        ArenaFilter filter = EDGES_MSAA_INCLUDES_TRANSPARENT ? ArenaFilter.ARENA_FILTER_BOTH : ArenaFilter.ARENA_FILTER_OPAQUE_ONLY;
#pragma warning restore CS0162
        if (!DoesAnyBatchSurvive(filter, @params))
        {
            return;
        }
        SubmitBatches(width, height, view, proj, s_edges.pipelineMsaa, opaqueInstanceView, transparentInstanceView, filter, @params);
    }

    // Open a single-sample render pass against (colorAttachView, depthAttachView)
    // and draw transparent-arena edge batches. When the
    // EDGES_TRANSPARENT_INCLUDES_OPAQUE experiment is enabled, opaque-arena
    // batches are also drawn here (and the MSAA path becomes a no-op), so the
    // caller must pass a valid opaqueInstanceView too.
    public static void RenderEdgesPostTransparent(int width, int height, in Mat4 view, in Mat4 proj, sg_view colorAttachView,
        sg_view depthAttachView, sg_view opaqueInstanceView, sg_view transparentInstanceView,
        in EdgeOverlayParams @params)
    {
        if (!s_edges.ready || !@params.enabled)
        {
            return;
        }

        // Experiment drawing all edges in the MSAA scene, even for edges on transparent hulls.
#pragma warning disable CS0162 // unreachable code: compile-time experiment switches, as in C
        if (EDGES_MSAA_INCLUDES_TRANSPARENT)
        {
            return;
        }
        ArenaFilter filter = EDGES_TRANSPARENT_INCLUDES_OPAQUE ? ArenaFilter.ARENA_FILTER_BOTH : ArenaFilter.ARENA_FILTER_TRANSPARENT_ONLY;
#pragma warning restore CS0162
        if (!DoesAnyBatchSurvive(filter, @params))
        {
            return;
        }

        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_LOAD;
        pass.action.colors[0].store_action = SG_STOREACTION_STORE;
        pass.action.depth.load_action = SG_LOADACTION_LOAD;
        pass.action.depth.store_action = SG_STOREACTION_DONTCARE;
        pass.attachments.colors[0] = colorAttachView;
        pass.attachments.depth_stencil = depthAttachView;
        pass.label = "edge_overlay_pass_transparent";
        sg_push_debug_group("edges_transparent");
        sg_begin_pass(pass);
        sg_apply_viewport(0, 0, width, height, true);

        SubmitBatches(width, height, view, proj, s_edges.pipelineTransparent, opaqueInstanceView, transparentInstanceView, filter,
            @params);

        sg_end_pass();
        sg_pop_debug_group();
    }
}
